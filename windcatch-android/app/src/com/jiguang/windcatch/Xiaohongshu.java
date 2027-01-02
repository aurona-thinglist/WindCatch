package com.jiguang.windcatch;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.util.ArrayList;
import java.util.Iterator;
import java.util.List;
import java.util.Locale;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

public final class Xiaohongshu {

    public static final String MOBILE_USER_AGENT = "Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) "
            + "AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1";
    private static final ObjectMapper MAPPER = new ObjectMapper();
    private static final Pattern NOTE_ID = Pattern.compile(
            "/(?:explore|discovery/item)/([0-9a-fA-F]{16,32})(?:[/?#]|$)");

    public static final class Result {
        public String id;
        public String title;
        public boolean videoNote;
        public String videoUrl;
        public List<String> imageUrls = new ArrayList<String>();
        public List<String> imageExtensions = new ArrayList<String>();
        public List<String> liveVideoUrls = new ArrayList<String>();
        public String error;

        public String displayTitle() {
            if (title != null && title.trim().length() > 0) return title.trim();
            return id == null ? "小红书作品" : id;
        }
    }

    private Xiaohongshu() {
    }

    public static boolean isXiaohongshuUrl(String url) {
        try {
            String host = new URL(url).getHost();
            if (host == null) return false;
            host = host.toLowerCase(Locale.US);
            return host.equals("xiaohongshu.com") || host.endsWith(".xiaohongshu.com")
                    || host.equals("xhslink.com") || host.endsWith(".xhslink.com")
                    || host.equals("xhslink.cn") || host.endsWith(".xhslink.cn");
        } catch (Throwable ignored) {
            return false;
        }
    }

    public static String tryGetId(String url) {
        if (url == null) return null;
        Matcher matcher = NOTE_ID.matcher(url);
        return matcher.find() ? matcher.group(1) : null;
    }

    public static Result resolve(String url) {
        Result result = new Result();
        try {
            String pageUrl = url;
            if (tryGetId(pageUrl) == null) {
                pageUrl = followShortLink(pageUrl);
                if (pageUrl == null) {
                    result.error = "小红书短链接解析失败，可能链接已失效。请重新从小红书 App 复制分享。";
                    return result;
                }
            }
            String id = tryGetId(pageUrl);
            if (id == null) {
                result.error = "小红书链接里没有解析出笔记 ID，可能分享链接已失效。请重新复制。";
                return result;
            }
            result.id = id;
            String html = fetchPage(pageUrl, MOBILE_USER_AGENT);
            JsonNode state = extractState(html);
            if (state == null) {
                // Some links hand back a shell page without the note payload.
                String desktop = pageUrl;
                try {
                    html = fetchPage(desktop, "Mozilla/5.0 (Windows NT 10.0; Win64; x64) "
                            + "AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
                    state = extractState(html);
                } catch (Throwable ignored) { }
            }
            if (state == null) {
                result.error = "小红书页面里没有找到笔记数据，可能在登录墙后面或链接已过期。请重新从小红书 App 复制分享。";
                return result;
            }
            JsonNode note = findNote(state, id);
            if (note == null) {
                result.error = "小红书页面里没有找到这篇笔记，可能已删除、仅自己可见或链接已过期。";
                return result;
            }
            result.title = note.path("title").asText("");
            if (result.title.length() == 0) result.title = note.path("desc").asText("");

            JsonNode video = note.path("video");
            JsonNode stream = video.path("media").path("stream");
            String videoUrl = pickVideo(stream);
            if (videoUrl.length() > 0) {
                result.videoNote = true;
                result.videoUrl = videoUrl;
                return result;
            }

            JsonNode images = note.path("imageList");
            if (!images.isArray() || images.size() == 0) {
                result.error = "小红书笔记里没有找到可下载的图片或视频。";
                return result;
            }
            for (JsonNode image : images) {
                String still = image.path("urlDefault").asText("");
                if (still.length() == 0) still = image.path("url").asText("");
                if (still.length() == 0) continue;
                still = originalImageUrl(still);
                String live = liveVideoUrl(image);
                result.imageUrls.add(still);
                result.imageExtensions.add(imageExtension(still));
                result.liveVideoUrls.add(live);
            }
            if (result.imageUrls.isEmpty()) {
                result.error = "小红书笔记里没有找到可下载的图片。";
                return result;
            }
            return result;
        } catch (Throwable error) {
            result.error = "解析小红书链接失败：" + error.getMessage();
            return result;
        }
    }

    private static JsonNode findNote(JsonNode root, String id) {
        JsonNode mobile = root.path("noteData").path("data").path("noteData");
        if (mobile != null && mobile.isObject() && mobile.size() > 0) return mobile;
        JsonNode noteRoot = root.path("note");
        JsonNode detail = noteRoot.path("noteDetailMap").path(id);
        if (detail.isObject() && detail.path("note").isObject()) return detail.path("note");
        JsonNode map = noteRoot.path("noteDetailMap");
        if (map.isObject()) {
            Iterator<JsonNode> it = map.elements();
            while (it.hasNext()) {
                JsonNode value = it.next();
                if (value.path("note").isObject()) return value.path("note");
            }
        }
        JsonNode legacy = noteRoot.path("noteDetailMap").path(noteRoot.path("currentNoteId").asText(""));
        if (legacy.isObject() && legacy.path("note").isObject()) return legacy.path("note");
        return null;
    }

    private static String pickVideo(JsonNode stream) {
        if (stream == null || !stream.isObject()) return "";
        String[] codecs = new String[] { "h265", "h264", "av1" };
        String best = "";
        String first = "";
        long bestRate = -1;
        long bestArea = -1;
        for (String codec : codecs) {
            JsonNode list = stream.path(codec);
            if (!list.isArray()) continue;
            for (JsonNode item : list) {
                String url = item.path("masterUrl").asText("");
                if (url.length() == 0) {
                    JsonNode backups = item.path("backupUrls");
                    if (backups.isArray()) {
                        for (JsonNode backup : backups) {
                            String value = backup.asText("");
                            if (value.length() > 0) { url = value; break; }
                        }
                    }
                }
                if (url.length() == 0) continue;
                if (first.length() == 0) first = url;
                long rate = firstLong(item, "bitrate", "bitRate", "videoBitrate", "avgBitrate");
                int width = item.path("width").asInt(0);
                int height = item.path("height").asInt(0);
                long area = (long) width * height;
                if (rate > bestRate || (rate == bestRate && area > bestArea)) {
                    best = url;
                    bestRate = rate;
                    bestArea = area;
                }
            }
        }
        if (best.length() > 0) return https(best);
        return https(first);
    }

    private static long firstLong(JsonNode node, String... keys) {
        for (String key : keys) {
            JsonNode value = node.path(key);
            if (value.isNumber()) return value.asLong(0);
            if (value.isTextual()) {
                try { return Long.parseLong(value.asText("").trim()); } catch (Throwable ignored) { }
            }
        }
        return 0;
    }

    private static String liveVideoUrl(JsonNode image) {
        JsonNode stream = image.path("stream");
        if (stream.isObject()) {
            String url = pickVideo(stream);
            if (url.length() > 0) return url;
        }
        return "";
    }

    private static String originalImageUrl(String url) {
        if (url == null) return "";
        // Current XHS feeds expose spectrum/<fileId>!h5_1080jpg. That suffix
        // is a short-side-1080 preview, often too soft for text-heavy layouts.
        // The unsigned CDN serves the original object without the suffix.
        if (url.contains("/spectrum/")) {
            String value = url;
            int bang = value.indexOf('!');
            if (bang >= 0) value = value.substring(0, bang);
            int query = value.indexOf('?');
            if (query >= 0) value = value.substring(0, query);
            int marker = value.indexOf("/spectrum/");
            String imageId = value.substring(marker + "/spectrum/".length());
            if (imageId.length() > 0) {
                return "https://sns-webpic.xhscdn.com/spectrum/" + imageId;
            }
        }
        if (!url.contains("notes_pre_post")) return https(url);
        String value = url;
        int bang = value.indexOf('!');
        if (bang >= 0) value = value.substring(0, bang);
        int query = value.indexOf('?');
        if (query >= 0) value = value.substring(0, query);
        int slash = value.lastIndexOf('/');
        String imageId = slash >= 0 ? value.substring(slash + 1) : value;
        if (imageId.length() == 0) return https(url);
        String spectrum = url.contains("spectrum/") ? "spectrum/" : "";
        return "https://ci.xiaohongshu.com/notes_pre_post/" + spectrum + imageId
                + "?imageView2/format/jpg";
    }

    private static String imageExtension(String url) {
        String value = url == null ? "" : url.toLowerCase(Locale.US);
        int query = value.indexOf('?');
        if (query >= 0) value = value.substring(0, query);
        if (value.endsWith(".gif")) return ".gif";
        if (value.endsWith(".png")) return ".png";
        if (value.endsWith(".webp")) return ".webp";
        if (value.endsWith(".jpeg") || value.endsWith(".jpg")) return ".jpg";
        return ".jpg";
    }

    private static String https(String url) {
        if (url == null) return "";
        if (url.startsWith("http://")) return "https://" + url.substring(7);
        return url;
    }

    private static String followShortLink(String url) throws IOException {
        String current = url;
        for (int i = 0; i < 8; i++) {
            HttpURLConnection connection = (HttpURLConnection) new URL(current).openConnection();
            try {
                connection.setInstanceFollowRedirects(false);
                connection.setConnectTimeout(20000);
                connection.setReadTimeout(20000);
                connection.setRequestMethod("GET");
                connection.setRequestProperty("User-Agent", MOBILE_USER_AGENT);
                connection.setRequestProperty("Accept", "text/html,application/xhtml+xml,*/*;q=0.8");
                connection.setRequestProperty("Accept-Language", "zh-CN,zh;q=0.9");
                connection.setRequestProperty("Referer", "https://www.xiaohongshu.com/");
                int code = connection.getResponseCode();
                if (code >= 300 && code < 400) {
                    String location = connection.getHeaderField("Location");
                    if (location != null && location.length() > 0) {
                        current = new URL(new URL(current), location).toString();
                        // Stop at the first hop that already carries the note
                        // id/xsec_token. Further hops often land on a login or
                        // anti-bot page even with a mobile User-Agent.
                        if (tryGetId(current) != null) return current;
                        continue;
                    }
                }
                break;
            } finally {
                connection.disconnect();
            }
        }
        return tryGetId(current) == null ? null : current;
    }

    private static String fetchPage(String url, String userAgent) throws IOException {
        HttpURLConnection connection = (HttpURLConnection) new URL(url).openConnection();
        connection.setInstanceFollowRedirects(true);
        connection.setConnectTimeout(25000);
        connection.setReadTimeout(25000);
        connection.setRequestProperty("User-Agent", userAgent);
        connection.setRequestProperty("Accept", "text/html,application/xhtml+xml,*/*;q=0.8");
        connection.setRequestProperty("Accept-Language", "zh-CN,zh;q=0.9");
        connection.setRequestProperty("Referer", "https://www.xiaohongshu.com/");
        connection.setRequestProperty("Accept-Encoding", "identity");
        try {
            int code = connection.getResponseCode();
            if (code < 200 || code >= 300) throw new IOException("HTTP " + code);
            InputStream input = connection.getInputStream();
            ByteArrayOutputStream output = new ByteArrayOutputStream();
            byte[] buffer = new byte[16384];
            int read;
            while ((read = input.read(buffer)) != -1) output.write(buffer, 0, read);
            input.close();
            return new String(output.toByteArray(), "UTF-8");
        } finally {
            connection.disconnect();
        }
    }

    private static JsonNode extractState(String html) {
        String marker = "window.__INITIAL_STATE__";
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
                if (depth == 0) {
                    String json = html.substring(start, i + 1).replace("undefined", "null");
                    try {
                        return MAPPER.readTree(json);
                    } catch (Throwable ignored) {
                        return null;
                    }
                }
            }
        }
        return null;
    }
}
