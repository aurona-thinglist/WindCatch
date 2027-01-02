package com.jiguang.windcatch;

import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.media.ExifInterface;
import android.os.Build;

import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.nio.charset.Charset;
import java.util.Locale;

/**
 * Writes the still and the live video into one Motion Photo JPEG.
 *
 * The format is the Android Motion Photo 1.0 container (Camera XMP plus
 * Container:Directory) and deliberately does not write the old MicroVideo*
 * attributes: ColorOS treats their presence as a legacy file and stops
 * recognising the container. VCamera attributes are harmless on other
 * galleries and are required by vivo's gallery.
 */
public final class MotionPhoto {

    private static final Charset UTF8 = Charset.forName("UTF-8");
    private static final Charset ASCII = Charset.forName("US-ASCII");
    private static final byte[] XMP_PREFIX = "http://ns.adobe.com/xap/1.0/\0".getBytes(ASCII);
    private static final byte[] EXIF_HEADER = "Exif\0\0".getBytes(ASCII);
    private static final byte[] MPF_PREFIX = "MPF\0".getBytes(ASCII);

    private MotionPhoto() {
    }

    public static void combine(File image, File video, File output) throws IOException {
        combine(image, video, output, isOplusDevice());
    }

    static void combine(File image, File video, File output, boolean oplus) throws IOException {
        if (image == null || !image.isFile()) throw new IOException("实况图片不存在。");
        if (video == null || !video.isFile()) throw new IOException("实况视频不存在。");
        if (output == null) throw new IOException("实况照片输出路径为空。");
        File parent = output.getAbsoluteFile().getParentFile();
        if (parent != null && !parent.exists() && !parent.mkdirs()) {
            throw new IOException("无法创建实况照片目录。");
        }

        byte[] movie = readAll(video);
        if (!looksLikeMp4(movie)) throw new IOException("实况视频格式异常。");
        byte[] jpeg = loadJpeg(image);
        if (oplus) jpeg = stripXmpAndMpf(jpeg);

        int leadingEnd = leadingAppEnd(jpeg);
        if (!hasExif(jpeg, leadingEnd)) {
            int[] size = jpegSize(jpeg);
            if (size[0] > 0 && size[1] > 0) {
                byte[] exif = exifSegment(size[0], size[1]);
                jpeg = insert(jpeg, leadingEnd, exif);
                leadingEnd += exif.length;
            }
        }
        if (oplus) {
            // ColorOS/realme UI also checks the OPLUS EXIF marker; just having
            // a Google Motion Photo container is not enough on these devices.
            jpeg = applyOplusExif(jpeg, parent, output);
            leadingEnd = leadingAppEnd(jpeg);
        }

        byte[] xmp = xmpSegment(movie.length, oplus);
        byte[] result;
        if (oplus) {
            // OPLUS additionally requires an MPF (Multi-Picture Format) APP2
            // segment describing the primary JPEG extent. The image size in
            // that segment includes XMP and the MPF segment itself.
            int mpfSize = mpfSegment(0).length;
            long imageSizeLong = (long) jpeg.length + xmp.length + mpfSize;
            if (imageSizeLong > 0xFFFFFFFFL) throw new IOException("实况图片过大。");
            byte[] mpf = mpfSegment((int) imageSizeLong);
            ByteArrayOutputStream tags = new ByteArrayOutputStream();
            tags.write(xmp);
            tags.write(mpf);
            result = insert(jpeg, leadingEnd, tags.toByteArray());
        } else {
            result = insert(jpeg, leadingEnd, xmp);
        }

        File temp = new File(parent, output.getName() + ".part");
        FileOutputStream out = null;
        try {
            out = new FileOutputStream(temp);
            out.write(result);
            out.write(movie);
            out.flush();
            out.close();
            out = null;
            if (output.exists() && !output.delete()) throw new IOException("无法覆盖旧的实况照片。");
            if (!temp.renameTo(output)) throw new IOException("无法写入实况照片。");
        } finally {
            if (out != null) {
                try { out.close(); } catch (Throwable ignored) { }
            }
            if (temp.exists()) temp.delete();
        }
    }

    private static byte[] loadJpeg(File file) throws IOException {
        byte[] data = readAll(file);
        if (data.length >= 2 && (data[0] & 0xFF) == 0xFF && (data[1] & 0xFF) == 0xD8) {
            return trimJpeg(data);
        }
        Bitmap bitmap = BitmapFactory.decodeFile(file.getAbsolutePath());
        if (bitmap == null) throw new IOException("无法读取实况图片。");
        try {
            ByteArrayOutputStream out = new ByteArrayOutputStream();
            if (!bitmap.compress(Bitmap.CompressFormat.JPEG, 100, out)) {
                throw new IOException("无法转换实况图片。");
            }
            return out.toByteArray();
        } finally {
            bitmap.recycle();
        }
    }

    private static byte[] stripXmpAndMpf(byte[] jpeg) throws IOException {
        ByteArrayOutputStream out = new ByteArrayOutputStream();
        out.write(jpeg, 0, 2);
        int pos = 2;
        while (pos + 4 <= jpeg.length && (jpeg[pos] & 0xFF) == 0xFF) {
            int marker = jpeg[pos + 1] & 0xFF;
            if (marker < 0xE0 || marker > 0xEF) break;
            int length = ((jpeg[pos + 2] & 0xFF) << 8) | (jpeg[pos + 3] & 0xFF);
            if (length < 2 || pos + 2 + length > jpeg.length) throw new IOException("JPEG 结构异常。");
            boolean xmp = marker == 0xE1 && containsAt(jpeg, pos + 4, XMP_PREFIX);
            boolean mpf = marker == 0xE2 && containsAt(jpeg, pos + 4, MPF_PREFIX);
            if (!xmp && !mpf) out.write(jpeg, pos, 2 + length);
            pos += 2 + length;
        }
        out.write(jpeg, pos, jpeg.length - pos);
        return out.toByteArray();
    }

    private static byte[] trimJpeg(byte[] data) {
        int end = -1;
        for (int i = data.length - 2; i >= 2; i--) {
            if ((data[i] & 0xFF) == 0xFF && (data[i + 1] & 0xFF) == 0xD9) {
                end = i + 2;
                break;
            }
        }
        if (end <= 0 || end >= data.length) return data;
        byte[] result = new byte[end];
        System.arraycopy(data, 0, result, 0, end);
        return result;
    }

    private static boolean looksLikeMp4(byte[] data) {
        if (data == null || data.length < 12) return false;
        return data[4] == 'f' && data[5] == 't' && data[6] == 'y' && data[7] == 'p';
    }

    private static byte[] readAll(File file) throws IOException {
        FileInputStream in = new FileInputStream(file);
        try {
            long length = file.length();
            if (length > Integer.MAX_VALUE) throw new IOException("文件过大。");
            ByteArrayOutputStream out = new ByteArrayOutputStream((int) Math.max(32, length));
            byte[] buffer = new byte[16384];
            int read;
            while ((read = in.read(buffer)) >= 0) out.write(buffer, 0, read);
            return out.toByteArray();
        } finally {
            try { in.close(); } catch (Throwable ignored) { }
        }
    }

    private static int leadingAppEnd(byte[] jpeg) {
        int pos = 2;
        while (pos + 4 <= jpeg.length && (jpeg[pos] & 0xFF) == 0xFF) {
            int marker = jpeg[pos + 1] & 0xFF;
            if (marker < 0xE0 || marker > 0xEF) break;
            int length = ((jpeg[pos + 2] & 0xFF) << 8) | (jpeg[pos + 3] & 0xFF);
            if (length < 2 || pos + 2 + length > jpeg.length) break;
            pos += 2 + length;
        }
        return Math.max(2, pos);
    }

    private static boolean hasExif(byte[] jpeg, int limit) {
        int pos = 2;
        while (pos + 4 <= limit && (jpeg[pos] & 0xFF) == 0xFF) {
            int marker = jpeg[pos + 1] & 0xFF;
            if (marker < 0xE0 || marker > 0xEF) break;
            int length = ((jpeg[pos + 2] & 0xFF) << 8) | (jpeg[pos + 3] & 0xFF);
            if (length < 2 || pos + 2 + length > limit) break;
            if (marker == 0xE1 && containsAt(jpeg, pos + 4, EXIF_HEADER)) return true;
            pos += 2 + length;
        }
        return false;
    }

    private static boolean containsAt(byte[] source, int offset, byte[] value) {
        if (offset < 0 || offset + value.length > source.length) return false;
        for (int i = 0; i < value.length; i++) {
            if (source[offset + i] != value[i]) return false;
        }
        return true;
    }

    private static int[] jpegSize(byte[] jpeg) {
        int pos = 2;
        while (pos + 4 <= jpeg.length && (jpeg[pos] & 0xFF) == 0xFF) {
            int marker = jpeg[pos + 1] & 0xFF;
            if (marker == 0xFF) { pos++; continue; }
            if (marker == 0xDA || marker == 0xD9) break;
            if (marker == 0xD8 || marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7)) {
                pos += 2;
                continue;
            }
            int length = ((jpeg[pos + 2] & 0xFF) << 8) | (jpeg[pos + 3] & 0xFF);
            if (length < 2 || pos + 2 + length > jpeg.length) break;
            boolean sof = marker >= 0xC0 && marker <= 0xCF
                    && marker != 0xC4 && marker != 0xC8 && marker != 0xCC;
            if (sof && length >= 7) {
                int height = ((jpeg[pos + 5] & 0xFF) << 8) | (jpeg[pos + 6] & 0xFF);
                int width = ((jpeg[pos + 7] & 0xFF) << 8) | (jpeg[pos + 8] & 0xFF);
                return new int[] { width, height };
            }
            pos += 2 + length;
        }
        return new int[] { 0, 0 };
    }

    private static byte[] exifSegment(int width, int height) throws IOException {
        ByteArrayOutputStream tiff = new ByteArrayOutputStream();
        tiff.write(0x4D); // 'M'
        tiff.write(0x4D);
        writeShort(tiff, 0x002A);
        writeInt(tiff, 8);
        writeShort(tiff, 3);
        writeEntry(tiff, 0x0100, 4, width);
        writeEntry(tiff, 0x0101, 4, height);
        writeEntryShort(tiff, 0x0112, 1);
        writeInt(tiff, 0);

        byte[] data = tiff.toByteArray();
        ByteArrayOutputStream out = new ByteArrayOutputStream();
        out.write(0xFF);
        out.write(0xE1);
        int length = 2 + EXIF_HEADER.length + data.length;
        out.write((length >> 8) & 0xFF);
        out.write(length & 0xFF);
        out.write(EXIF_HEADER);
        out.write(data);
        return out.toByteArray();
    }

    private static boolean isOplusDevice() {
        try {
            String manufacturer = Build.MANUFACTURER == null ? "" : Build.MANUFACTURER.toLowerCase(Locale.US);
            String brand = Build.BRAND == null ? "" : Build.BRAND.toLowerCase(Locale.US);
            return manufacturer.contains("oppo") || manufacturer.contains("oneplus")
                    || manufacturer.contains("realme") || brand.contains("oppo")
                    || brand.contains("oneplus") || brand.contains("realme");
        } catch (Throwable ignored) {
            return false;
        }
    }

    private static byte[] applyOplusExif(byte[] jpeg, File parent, File output) throws IOException {
        File temp = new File(parent, output.getName() + ".exif.jpg");
        try {
            FileOutputStream out = new FileOutputStream(temp);
            try {
                out.write(jpeg);
            } finally {
                out.close();
            }
            ExifInterface exif = new ExifInterface(temp.getAbsolutePath());
            exif.setAttribute(ExifInterface.TAG_USER_COMMENT, "Oplus_8388608");
            exif.saveAttributes();
            return readAll(temp);
        } catch (Throwable error) {
            throw new IOException("无法写入 OPPO 实况 EXIF 标记。", error);
        } finally {
            try { temp.delete(); } catch (Throwable ignored) { }
        }
    }

    private static byte[] xmpSegment(int videoLength, boolean oplus) throws IOException {
        String xmp = oplus ? buildOplusXmp(videoLength) : buildXmp(videoLength);
        byte[] body = xmp.getBytes(UTF8);
        int length = 2 + XMP_PREFIX.length + body.length;
        if (length > 0xFFFF) throw new IOException("实况 XMP 过大。");
        ByteArrayOutputStream out = new ByteArrayOutputStream();
        out.write(0xFF);
        out.write(0xE1);
        out.write((length >> 8) & 0xFF);
        out.write(length & 0xFF);
        out.write(XMP_PREFIX);
        out.write(body);
        return out.toByteArray();
    }

    private static String buildOplusXmp(int videoLength) {
        return "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\">\n"
                + " <rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">\n"
                + "  <rdf:Description rdf:about=\"\"\n"
                + "   xmlns:GCamera=\"http://ns.google.com/photos/1.0/camera/\"\n"
                + "   xmlns:Container=\"http://ns.google.com/photos/1.0/container/\"\n"
                + "   xmlns:Item=\"http://ns.google.com/photos/1.0/container/item/\"\n"
                + "   xmlns:OpCamera=\"http://ns.oplus.com/photos/1.0/camera/\"\n"
                + "   GCamera:MotionPhoto=\"1\"\n"
                + "   GCamera:MotionPhotoVersion=\"1\"\n"
                + "   GCamera:MotionPhotoPresentationTimestampUs=\"0\"\n"
                + "   OpCamera:MotionPhotoPrimaryPresentationTimestampUs=\"0\"\n"
                + "   OpCamera:MotionPhotoOwner=\"oplus\"\n"
                + "   OpCamera:OLivePhotoVersion=\"2\"\n"
                + "   OpCamera:MotionPhotoFeatureFlag=\"1\"\n"
                + "   OpCamera:VideoLength=\"" + videoLength + "\">\n"
                + "   <Container:Directory>\n"
                + "    <rdf:Seq>\n"
                + "     <rdf:li rdf:parseType=\"Resource\">\n"
                + "      <Container:Item Item:Mime=\"image/jpeg\" Item:Semantic=\"Primary\""
                + " Item:Length=\"0\" Item:Padding=\"0\"/>\n"
                + "     </rdf:li>\n"
                + "     <rdf:li rdf:parseType=\"Resource\">\n"
                + "      <Container:Item Item:Mime=\"video/mp4\" Item:Semantic=\"MotionPhoto\""
                + " Item:Length=\"" + videoLength + "\" Item:Padding=\"0\"/>\n"
                + "     </rdf:li>\n"
                + "    </rdf:Seq>\n"
                + "   </Container:Directory>\n"
                + "  </rdf:Description>\n"
                + " </rdf:RDF>\n"
                + "</x:xmpmeta>";
    }

    private static byte[] mpfSegment(int imageSize) throws IOException {
        ByteArrayOutputStream payload = new ByteArrayOutputStream();
        payload.write("MPF\0MM".getBytes(ASCII));
        writeShort(payload, 42);
        writeInt(payload, 8);
        writeShort(payload, 3);
        writeShort(payload, 0xB000);
        writeShort(payload, 7);
        writeInt(payload, 4);
        payload.write("0100".getBytes(ASCII));
        writeShort(payload, 0xB001);
        writeShort(payload, 4);
        writeInt(payload, 1);
        writeInt(payload, 1);
        writeShort(payload, 0xB002);
        writeShort(payload, 7);
        writeInt(payload, 16);
        writeInt(payload, 50);
        writeInt(payload, 0);
        writeInt(payload, 0x00030000);
        writeInt(payload, imageSize);
        writeInt(payload, 0);
        writeInt(payload, 0);
        return appSegment(0xE2, payload.toByteArray());
    }

    private static byte[] appSegment(int marker, byte[] payload) throws IOException {
        int length = 2 + payload.length;
        if (length > 0xFFFF) throw new IOException("JPEG 附加段过大。");
        ByteArrayOutputStream out = new ByteArrayOutputStream();
        out.write(0xFF);
        out.write(marker);
        out.write((length >> 8) & 0xFF);
        out.write(length & 0xFF);
        out.write(payload);
        return out.toByteArray();
    }

    private static String buildXmp(int videoLength) {
        return "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\" x:xmptk=\"Adobe XMP Core 5.1.0-jc003\">\n"
                + " <rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">\n"
                + "  <rdf:Description rdf:about=\"\"\n"
                + "   xmlns:GCamera=\"http://ns.google.com/photos/1.0/camera/\"\n"
                + "   xmlns:Container=\"http://ns.google.com/photos/1.0/container/\"\n"
                + "   xmlns:Item=\"http://ns.google.com/photos/1.0/container/item/\"\n"
                + "   xmlns:VCamera=\"http://ns.vivo.com/photos/1.0/camera/\"\n"
                + "   GCamera:MotionPhoto=\"1\"\n"
                + "   GCamera:MotionPhotoVersion=\"1\"\n"
                + "   GCamera:MotionPhotoPresentationTimestampUs=\"0\"\n"
                + "   VCamera:VMotionPhotoVersion=\"1\"\n"
                + "   VCamera:VMotionPhotoSource=\"1\"\n"
                + "   VCamera:VMediaKitVersion=\"1.0.0.5\">\n"
                + "   <Container:Directory>\n"
                + "    <rdf:Seq>\n"
                + "     <rdf:li rdf:parseType=\"Resource\">\n"
                + "      <Container:Item Item:Mime=\"image/jpeg\" Item:Semantic=\"Primary\""
                + " Item:Length=\"0\" Item:Padding=\"0\"/>\n"
                + "     </rdf:li>\n"
                + "     <rdf:li rdf:parseType=\"Resource\">\n"
                + "      <Container:Item Item:Mime=\"video/mp4\" Item:Semantic=\"MotionPhoto\""
                + " Item:Length=\"" + videoLength + "\" Item:Padding=\"0\"/>\n"
                + "     </rdf:li>\n"
                + "    </rdf:Seq>\n"
                + "   </Container:Directory>\n"
                + "  </rdf:Description>\n"
                + " </rdf:RDF>\n"
                + "</x:xmpmeta>";
    }

    private static byte[] insert(byte[] source, int offset, byte[] value) throws IOException {
        if (offset < 0 || offset > source.length) throw new IOException("JPEG 结构异常。");
        byte[] result = new byte[source.length + value.length];
        System.arraycopy(source, 0, result, 0, offset);
        System.arraycopy(value, 0, result, offset, value.length);
        System.arraycopy(source, offset, result, offset + value.length, source.length - offset);
        return result;
    }

    private static void writeShort(ByteArrayOutputStream out, int value) {
        out.write((value >> 8) & 0xFF);
        out.write(value & 0xFF);
    }

    private static void writeInt(ByteArrayOutputStream out, int value) {
        out.write((value >> 24) & 0xFF);
        out.write((value >> 16) & 0xFF);
        out.write((value >> 8) & 0xFF);
        out.write(value & 0xFF);
    }

    private static void writeEntry(ByteArrayOutputStream out, int tag, int type, int value) {
        writeShort(out, tag);
        writeShort(out, type);
        writeInt(out, 1);
        writeInt(out, value);
    }

    private static void writeEntryShort(ByteArrayOutputStream out, int tag, int value) {
        writeShort(out, tag);
        writeShort(out, 3);
        writeInt(out, 1);
        writeShort(out, value);
        writeShort(out, 0);
    }
}
