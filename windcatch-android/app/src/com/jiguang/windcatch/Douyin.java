package com.jiguang.windcatch;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.net.URLEncoder;
import java.security.MessageDigest;
import java.security.SecureRandom;
import java.util.ArrayList;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.regex.Matcher;
import java.util.regex.Pattern;
import java.util.zip.GZIPInputStream;

public final class Douyin {

    public static final String MOBILE_USER_AGENT = "Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) "
            + "AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1";
    private static final String DESKTOP_USER_AGENT = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) "
            + "AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
    private static final Pattern VIDEO_ID = Pattern.compile("/(?:share/)?(?:video|note)/(\\d{8,})", Pattern.CASE_INSENSITIVE);
    private static final Pattern QUERY_ID = Pattern.compile("[?&](?:modal_id|aweme_id|vid)=(\\d{8,})", Pattern.CASE_INSENSITIVE);
    private static final ObjectMapper MAPPER = new ObjectMapper();

    public static final class Result {
        public String id;
        public String title;
        public String mediaUrl;
        public String alternativeMediaUrl;
        public boolean imagePost;
        public List<String> imageUrls = new ArrayList<String>();
        public List<String> imageExtensions = new ArrayList<String>();
        public List<String> imageVideoUrls = new ArrayList<String>();
        public String error;

        public String displayTitle() {
            if (title != null && title.trim().length() > 0) return title.trim();
            return id == null ? "抖音作品" : id;
        }
    }

    private Douyin() {
    }

    public static boolean isDouyinUrl(String url) {
        try {
            String host = new URL(url).getHost();
            if (host == null) return false;
            host = host.toLowerCase(Locale.US);
            return host.equals("douyin.com") || host.endsWith(".douyin.com")
                    || host.equals("iesdouyin.com") || host.endsWith(".iesdouyin.com");
        } catch (Throwable ignored) {
            return false;
        }
    }

    public static String tryGetId(String url) {
        if (url == null) return null;
        Matcher matcher = VIDEO_ID.matcher(url);
        if (matcher.find()) return matcher.group(1);
        matcher = QUERY_ID.matcher(url);
        if (matcher.find()) return matcher.group(1);
        return null;
    }

    public static Result resolve(String url) {
        Result result = new Result();
        try {
            String id = tryGetId(url);
            if (id == null) {
                String resolved = resolveShortLink(url);
                if (resolved == null) {
                    result.error = "抖音短链接解析失败，可能链接已失效。";
                    return result;
                }
                id = tryGetId(resolved);
                if (id == null) {
                    result.error = "抖音链接里没有解析出视频 ID，可能短链接已失效。";
                    return result;
                }
            }
            result.id = id;
            String shareUrl = "https://www.iesdouyin.com/share/video/" + id + "/";
            String html = fetchText(shareUrl, MOBILE_USER_AGENT, true);
            String json = extractRouterData(html);
            if (json == null) {
                result.error = "抖音分享页里没有找到作品数据，可能作品已删除或受限。";
                return result;
            }
            JsonNode root = MAPPER.readTree(json);
            JsonNode item = findItem(root);
            if (item == null) {
                result.error = "抖音分享页里没有找到作品数据，可能作品已删除或受限。";
                return result;
            }
            result.title = item.path("desc").asText("");
            JsonNode images = imageList(item);
            if (images.isArray() && images.size() > 0) {
                // The mobile share page omits per-image Live Photo videos. The
                // web detail API carries them; it needs a visitor cookie pair,
                // but no login. Use it opportunistically and fall back to the
                // share-page images.
                JsonNode detail = fetchDetail(id);
                if (detail != null) {
                    JsonNode detailImages = imageList(detail);
                    if (detailImages.isArray() && detailImages.size() > 0) {
                        item = detail;
                        images = detailImages;
                        String detailTitle = detail.path("desc").asText("");
                        if (detailTitle.length() > 0) result.title = detailTitle;
                    }
                }
                for (JsonNode image : images) {
                    String[] picked = pickImageUrl(image);
                    if (picked == null) continue;
                    result.imageUrls.add(picked[0]);
                    result.imageExtensions.add(picked[1]);
                    result.imageVideoUrls.add(pickImageVideo(image));
                }
                if (result.imageUrls.isEmpty()) {
                    result.error = "这是抖音图文作品，但没有找到可下载的图片地址。";
                    return result;
                }
                result.imagePost = true;
                return result;
            }
            // The mobile share page only carries the default 720p play URL.
            // The web detail response contains the full bit_rate ladder
            // (1080p/1440p/4K, H.264/H.265); use it so the download picks the
            // highest-resolution complete MP4 (then highest bitrate) while
            // keeping its audio.
            JsonNode detail = fetchDetail(id);
            if (detail != null) {
                JsonNode detailVideo = detail.path("video");
                if (detailVideo.isObject() && detailVideo.size() > 0) {
                    item = detail;
                    String detailTitle = detail.path("desc").asText("");
                    if (detailTitle.length() > 0) result.title = detailTitle;
                }
            }
            JsonNode video = item.path("video");
            String best = pickBestVideoUrl(video);
            String originalFallback = pickRawPlayUrl(video);
            String upgradedFallback = pickFallbackVideoUrl(video);
            if (best.length() == 0) best = upgradedFallback;
            if (best.length() == 0) {
                result.error = "抖音作品里没有找到可下载的视频地址，可能作品已删除、私密或受限。";
                return result;
            }
            result.mediaUrl = cleanPlayUrl(best);
            result.alternativeMediaUrl = cleanPlayUrl(originalFallback.length() > 0
                    ? originalFallback : upgradedFallback);
            return result;
        } catch (Throwable error) {
            result.error = "解析抖音链接失败：" + error.getMessage();
            return result;
        }
    }

    private static JsonNode imageList(JsonNode item) {
        JsonNode images = item.path("images");
        if (images.isArray() && images.size() > 0) return images;
        images = item.path("image_post_info").path("images");
        if (images.isArray() && images.size() > 0) return images;
        return item.path("images");
    }

    private static JsonNode fetchDetail(String id) {
        for (int attempt = 0; attempt < 2; attempt++) {
            String ttwid = fetchTtwid();
            if (ttwid == null || ttwid.length() == 0) continue;
            String uifid = randomHex(56);
            HttpURLConnection connection = null;
            try {
                String query = signSecsdk(detailQuery(id), uifid,
                        System.currentTimeMillis() / 1000L);
                connection = (HttpURLConnection) new URL(
                        "https://www.douyin.com/aweme/v1/web/aweme/detail/?" + query).openConnection();
                connection.setInstanceFollowRedirects(true);
                connection.setConnectTimeout(25000);
                connection.setReadTimeout(25000);
                connection.setRequestProperty("User-Agent", DESKTOP_USER_AGENT);
                connection.setRequestProperty("Referer", "https://www.douyin.com/");
                connection.setRequestProperty("Accept-Language", "zh-CN,zh;q=0.9");
                connection.setRequestProperty("Accept", "application/json, text/plain, */*");
                connection.setRequestProperty("Accept-Encoding", "identity");
                connection.setRequestProperty("uifid", uifid);
                connection.setRequestProperty("Cookie", "ttwid=" + ttwid + "; UIFID=" + uifid);
                int code = connection.getResponseCode();
                if (code != 200) continue;
                InputStream input = connection.getInputStream();
                ByteArrayOutputStream output = new ByteArrayOutputStream();
                byte[] buffer = new byte[16384];
                int read;
                while ((read = input.read(buffer)) != -1) output.write(buffer, 0, read);
                input.close();
                JsonNode root = MAPPER.readTree(new String(output.toByteArray(), "UTF-8"));
                JsonNode detail = root.path("aweme_detail");
                if (detail.isObject() && detail.size() > 0) return detail;
            } catch (Throwable ignored) {
            } finally {
                if (connection != null) connection.disconnect();
            }
        }
        return null;
    }

    private static String fetchTtwid() {
        HttpURLConnection connection = null;
        try {
            connection = (HttpURLConnection) new URL(
                    "https://ttwid.bytedance.com/ttwid/union/register/").openConnection();
            connection.setConnectTimeout(15000);
            connection.setReadTimeout(15000);
            connection.setRequestMethod("POST");
            connection.setDoOutput(true);
            connection.setRequestProperty("Content-Type", "application/json");
            connection.setRequestProperty("Accept", "application/json, text/plain, */*");
            connection.setRequestProperty("User-Agent", DESKTOP_USER_AGENT);
            String body = "{\"region\":\"cn\",\"aid\":6383,\"need_t\":1,"
                    + "\"service\":\"www.douyin.com\",\"migrate_priority\":0,"
                    + "\"cb_url_protocol\":\"https\",\"domain\":\".douyin.com\"}";
            OutputStream out = connection.getOutputStream();
            out.write(body.getBytes("UTF-8"));
            out.close();
            int code = connection.getResponseCode();
            InputStream input = code >= 200 && code < 300 ? connection.getInputStream()
                    : connection.getErrorStream();
            if (input != null) {
                ByteArrayOutputStream sink = new ByteArrayOutputStream();
                byte[] buffer = new byte[4096];
                int read;
                while ((read = input.read(buffer)) != -1) sink.write(buffer, 0, read);
                input.close();
            }
            Map<String, List<String>> headers = connection.getHeaderFields();
            if (headers != null) {
                for (Map.Entry<String, List<String>> entry : headers.entrySet()) {
                    if (entry.getKey() == null || !"set-cookie".equalsIgnoreCase(entry.getKey())) continue;
                    for (String cookie : entry.getValue()) {
                        String value = cookieValue(cookie, "ttwid");
                        if (value != null && value.length() > 0) return value;
                    }
                }
            }
        } catch (Throwable ignored) {
        } finally {
            if (connection != null) connection.disconnect();
        }
        return null;
    }

    private static String cookieValue(String header, String name) {
        if (header == null) return null;
        String prefix = name + "=";
        int start = header.indexOf(prefix);
        if (start < 0) return null;
        int valueStart = start + prefix.length();
        int end = header.indexOf(';', valueStart);
        if (end < 0) end = header.length();
        return header.substring(valueStart, end).trim();
    }

    private static String detailQuery(String id) throws IOException {
        String[][] params = new String[][] {
                { "device_platform", "webapp" }, { "aid", "6383" },
                { "channel", "channel_pc_web" }, { "pc_client_type", "1" },
                { "version_code", "290100" }, { "version_name", "29.1.0" },
                { "cookie_enabled", "true" }, { "screen_width", "1920" },
                { "screen_height", "1080" }, { "browser_language", "zh-CN" },
                { "browser_platform", "Win32" }, { "browser_name", "Chrome" },
                { "browser_version", "130.0.0.0" }, { "browser_online", "true" },
                { "engine_name", "Blink" }, { "engine_version", "130.0.0.0" },
                { "os_name", "Windows" }, { "os_version", "10" },
                { "cpu_core_num", "12" }, { "device_memory", "8" },
                { "platform", "PC" }, { "downlink", "10" }, { "effective_type", "4g" },
                { "from_user_page", "1" }, { "locate_query", "false" },
                { "need_time_list", "1" }, { "pc_libra_divert", "Windows" },
                { "publish_video_strategy_type", "2" }, { "round_trip_time", "0" },
                { "show_live_replay_strategy", "1" }, { "time_list_query", "0" },
                { "whale_cut_token", "" }, { "update_version_code", "170400" },
                { "msToken", "" }, { "aweme_id", id }
        };
        StringBuilder builder = new StringBuilder();
        for (String[] pair : params) {
            if (builder.length() > 0) builder.append('&');
            builder.append(URLEncoder.encode(pair[0], "UTF-8"));
            builder.append('=');
            builder.append(URLEncoder.encode(pair[1], "UTF-8"));
        }
        return builder.toString();
    }

    private static String signSecsdk(String query, String uifid, long timestamp) {
        try {
            String signed = query + "&uifid=" + URLEncoder.encode(uifid, "UTF-8")
                    + "&timestamp=" + timestamp;
            String plain = uifid + "_" + timestamp
                    + "_A96D855A08C0A9707F8BEF0D9A527E4E_" + signed;
            byte[] digest = MessageDigest.getInstance("MD5")
                    .digest(plain.getBytes("UTF-8"));
            StringBuilder hex = new StringBuilder();
            for (byte value : digest) hex.append(String.format(Locale.US, "%02x", value & 0xff));
            return signed + "&x-secsdk-web-signature=" + hex;
        } catch (Throwable ignored) {
            return query;
        }
    }

    private static String randomHex(int length) {
        byte[] bytes = new byte[(length + 1) / 2];
        new SecureRandom().nextBytes(bytes);
        StringBuilder builder = new StringBuilder();
        for (byte value : bytes) builder.append(String.format(Locale.US, "%02x", value & 0xff));
        return builder.substring(0, length);
    }

    private static String pickImageVideo(JsonNode image) {
        JsonNode video = image.path("video");
        if (video.isObject()) {
            String best = pickBestVideoUrl(video);
            if (best.length() > 0) return cleanPlayUrl(best);
        }
        String direct = image.path("live_photo_url").asText("");
        return cleanPlayUrl(direct);
    }

    private static String pickBestVideoUrl(JsonNode video) {
        if (video == null || !video.isObject()) return "";
        JsonNode bitRates = video.path("bit_rate");
        if (!bitRates.isArray()) return "";
        String bestUrl = "";
        long bestRate = -1;
        long bestArea = -1;
        for (JsonNode bitRate : bitRates) {
            // DASH entries here are video-only adaptation streams; a plain
            // HTTP download of their play_addr loses the audio track.
            String format = bitRate.path("format").asText("").toLowerCase(Locale.US);
            if (format.equals("dash")) continue;
            JsonNode play = bitRate.path("play_addr");
            String url = firstUrl(play.path("url_list"));
            if (url.length() == 0) continue;
            long rate = bitRate.path("bit_rate").asLong(0);
            int width = play.path("width").asInt(bitRate.path("width").asInt(0));
            int height = play.path("height").asInt(bitRate.path("height").asInt(0));
            long area = (long) width * height;
            if (area > bestArea || (area == bestArea && rate > bestRate)) {
                bestUrl = url;
                bestArea = area;
                bestRate = rate;
            }
        }
        return bestUrl;
    }

    private static String pickFallbackVideoUrl(JsonNode video) {
        String url = pickRawPlayUrl(video);
        // Even without the signed web detail response, the share-page play
        // endpoint accepts ratio=4k (it serves the 1080p complete MP4 for
        // ordinary posts). Keep 720p as the last resort.
        if (!url.isEmpty() && url.contains("ratio=720p")) {
            url = url.replace("ratio=720p", "ratio=4k");
        }
        return url;
    }

    private static String pickRawPlayUrl(JsonNode video) {
        if (video == null || !video.isObject()) return "";
        String url = firstUrl(video.path("play_addr").path("url_list"));
        if (url.length() == 0) url = firstUrl(video.path("download_addr").path("url_list"));
        return url;
    }

    private static String firstUrl(JsonNode node) {
        if (node == null || !node.isArray()) return "";
        for (JsonNode value : node) {
            if (value.isTextual()) {
                String text = value.asText("");
                if (text.length() > 0) return text;
            }
        }
        return "";
    }

    private static String cleanPlayUrl(String url) {
        return url == null ? "" : url.replace("/playwm/", "/play/");
    }

    private static JsonNode findItem(JsonNode root) {
        JsonNode loader = root.path("loaderData");
        if (!loader.isObject()) return null;
        java.util.Iterator<JsonNode> pages = loader.elements();
        while (pages.hasNext()) {
            JsonNode page = pages.next();
            JsonNode list = page.path("videoInfoRes").path("item_list");
            if (list.isArray() && list.size() > 0) {
                JsonNode item = list.get(0);
                if (item != null && item.isObject()) return item;
            }
        }
        return null;
    }

    private static void addUrlList(List<String> out, JsonNode node) {
        if (!node.isArray()) return;
        for (JsonNode value : node) {
            if (value.isTextual()) {
                String text = value.asText("");
                if (text.length() > 0) out.add(text);
            }
        }
    }

    private static String[] pickImageUrl(JsonNode image) {
        JsonNode candidates = image.path("url_list");
        if (!candidates.isArray() || candidates.size() == 0) candidates = image.path("download_url_list");
        if (!candidates.isArray() || candidates.size() == 0) return null;
        String best = null;
        String bestExt = null;
        int bestScore = -1;
        for (JsonNode value : candidates) {
            if (!value.isTextual()) continue;
            String url = value.asText("");
            if (url.length() == 0) continue;
            String ext = imageExtension(url);
            // Prefer GIF/animated WebP candidates over a static JPEG. Douyin
            // exposes the same image in several formats; picking JPEG first
            // silently turned animated image posts into stills.
            int score = 0;
            if (".gif".equals(ext)) score = 5;
            else if (".webp".equals(ext)) score = 4;
            else if (".png".equals(ext)) score = 3;
            else if (".jpg".equals(ext)) score = 1;
            if (score > bestScore) {
                best = url;
                bestExt = ext;
                bestScore = score;
            }
        }
        if (best == null) return null;
        return new String[] { best, bestExt == null ? ".jpg" : bestExt };
    }

    private static String imageExtension(String url) {
        int cut = url.indexOf('?');
        int hash = url.indexOf('#');
        if (hash >= 0 && (cut < 0 || hash < cut)) cut = hash;
        String path = cut >= 0 ? url.substring(0, cut) : url;
        path = path.toLowerCase(Locale.US);
        if (path.endsWith(".jpeg") || path.endsWith(".jpg")) return ".jpg";
        if (path.endsWith(".webp")) return ".webp";
        if (path.endsWith(".png")) return ".png";
        if (path.endsWith(".gif")) return ".gif";
        return null;
    }

    private static String resolveShortLink(String url) {
        try {
            String current = url;
            for (int i = 0; i < 6; i++) {
                if (tryGetId(current) != null) return current;
                HttpURLConnection connection = (HttpURLConnection) new URL(current).openConnection();
                try {
                    connection.setInstanceFollowRedirects(false);
                    connection.setConnectTimeout(20000);
                    connection.setReadTimeout(20000);
                    connection.setRequestProperty("User-Agent", DESKTOP_USER_AGENT);
                    connection.setRequestProperty("Accept", "*/*");
                    int code = connection.getResponseCode();
                    if (code >= 300 && code < 400) {
                        String location = connection.getHeaderField("Location");
                        if (location != null && location.length() > 0) {
                            current = new URL(new URL(current), location).toString();
                            continue;
                        }
                    }
                } finally {
                    connection.disconnect();
                }
                break;
            }
            return tryGetId(current) == null ? null : current;
        } catch (Throwable ignored) {
            return null;
        }
    }

    private static String fetchText(String url, String userAgent, boolean mobile) throws IOException {
        HttpURLConnection connection = (HttpURLConnection) new URL(url).openConnection();
        connection.setInstanceFollowRedirects(true);
        connection.setConnectTimeout(25000);
        connection.setReadTimeout(25000);
        connection.setRequestProperty("User-Agent", userAgent);
        connection.setRequestProperty("Referer", "https://www.douyin.com/");
        connection.setRequestProperty("Accept-Language", "zh-CN,zh;q=0.9");
        connection.setRequestProperty("Accept-Encoding", "gzip");
        try {
            int code = connection.getResponseCode();
            if (code < 200 || code >= 300) throw new IOException("HTTP " + code);
            InputStream stream = connection.getInputStream();
            String encoding = connection.getContentEncoding();
            if (encoding != null && encoding.toLowerCase(Locale.US).contains("gzip")) {
                stream = new GZIPInputStream(stream);
            }
            ByteArrayOutputStream output = new ByteArrayOutputStream();
            byte[] buffer = new byte[16384];
            int read;
            while ((read = stream.read(buffer)) != -1) output.write(buffer, 0, read);
            stream.close();
            return new String(output.toByteArray(), "UTF-8");
        } finally {
            connection.disconnect();
        }
    }

    private static String extractRouterData(String html) {
        String marker = "window._ROUTER_DATA";
        int markerIndex = html.indexOf(marker);
        if (markerIndex < 0) return null;
        int start = html.indexOf('{', markerIndex + marker.length());
        if (start < 0) return null;
        int depth = 0;
        boolean inString = false;
        boolean escape = false;
        for (int i = start; i < html.length(); i++) {
            char c = html.charAt(i);
            if (inString) {
                if (escape) { escape = false; continue; }
                if (c == '\\') { escape = true; continue; }
                if (c == '"') inString = false;
                continue;
            }
            if (c == '"') { inString = true; continue; }
            if (c == '{') depth++;
            else if (c == '}') {
                depth--;
                if (depth == 0) return html.substring(start, i + 1);
            }
        }
        return null;
    }

    public static String safeFileName(String title, String fallback) {
        StringBuilder builder = new StringBuilder();
        String source = title == null ? "" : title;
        for (int i = 0; i < source.length(); i++) {
            char c = source.charAt(i);
            if (c == '<' || c == '>' || c == ':' || c == '"' || c == '/' || c == '\\'
                    || c == '|' || c == '?' || c == '*' || c < 32) c = ' ';
            builder.append(c);
        }
        String name = builder.toString().replaceAll("\\s+", " ").trim();
        while (name.startsWith(" ") || name.startsWith(".")) name = name.substring(1);
        while (name.endsWith(" ") || name.endsWith(".")) name = name.substring(0, name.length() - 1);
        if (name.length() > 80) name = name.substring(0, 80).trim();
        if (name.length() == 0) name = "douyin_" + (fallback == null ? "video" : fallback);
        return name;
    }
}
