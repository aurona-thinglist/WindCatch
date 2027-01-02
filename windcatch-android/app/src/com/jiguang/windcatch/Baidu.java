package com.jiguang.windcatch;

import com.fasterxml.jackson.core.JsonParser;
import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.CookieManager;
import java.net.CookiePolicy;
import java.net.CookieStore;
import java.net.HttpCookie;
import java.net.HttpURLConnection;
import java.net.URI;
import java.net.URL;
import java.net.URLEncoder;
import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.Collections;
import java.util.Comparator;
import java.util.HashMap;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Set;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

public final class Baidu {

    public static final int MODE_SINGLE_FILE = 0;
    public static final int MODE_FOLDER = 1;
    public static final int MODE_BATCH = 2;

    private static final String PAN = "https://pan.baidu.com";
    private static final String PAN_PCS = "https://d.pcs.baidu.com";
    private static final String BROWSER_UA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) "
            + "AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
    public static final String PAN_UA = "pan.baidu.com";
    private static final String COMMON = "channel=chunlei&clienttype=0&web=1&app_id=250528";
    private static final Pattern SHARE_URL = Pattern.compile(
            "https?://(?:pan|yun)\\.baidu\\.com/(?:s/[A-Za-z0-9_\\-]+|share/init\\?surl=[A-Za-z0-9_\\-]+)",
            Pattern.CASE_INSENSITIVE);
    private static final ObjectMapper MAPPER = new ObjectMapper();
    private static final ObjectMapper LOOSE_MAPPER = new ObjectMapper()
            .configure(JsonParser.Feature.ALLOW_SINGLE_QUOTES, true)
            .configure(JsonParser.Feature.ALLOW_UNQUOTED_FIELD_NAMES, true)
            .configure(JsonParser.Feature.ALLOW_COMMENTS, true)
            .configure(JsonParser.Feature.ALLOW_UNQUOTED_CONTROL_CHARS, true);
    private static volatile CookieManager qrCookies;

    private Baidu() {
    }

    public static final class QrInfo {
        public String sign;
        public String imageUrl;
        public long serverTime;
        public String error;
    }

    public static final class QrPoll {
        public boolean scanned;
        public String token;
        public String error;
    }

    public static final class QrLoginResult {
        public String bduss;
        public String stoken;
        public String error;
    }

    public static final class Session {
        public String bduss;
        public String stoken;
        public String bdstoken;
        public String username;
        public String cookie;
    }

    public static final class Item {
        public String name;
        public String remotePath;
        public String relativePath;
        public long fsId;
        public long size;
        public String dlink;
    }

    public static final class Result {
        public int mode;
        public String title;
        public String folderName;
        public String error;
        public List<Item> items = new ArrayList<Item>();
        public List<String> targetPaths = new ArrayList<String>();
        public Session session;
    }

    public static boolean isBaiduShareText(String text) {
        return text != null && SHARE_URL.matcher(text).find();
    }

    public static String normalizeShareText(String text) {
        if (text == null) return "";
        return text.replace('\r', ' ').replace('\n', ' ').replaceAll("\\s+", " ").trim();
    }

    public static String normalizeCard(String card) {
        String value = card == null ? "" : card.trim();
        if (value.length() == 0) return "";
        int idx = value.toLowerCase(Locale.US).indexOf("card=");
        if (idx >= 0) {
            value = value.substring(idx + 5);
            for (int i = 0; i < value.length(); i++) {
                char c = value.charAt(i);
                if (c == '&' || c == ' ' || c == '\t' || c == '\r' || c == '\n'
                        || c == '#' || c == '?' || c == '"' || c == '\'') {
                    value = value.substring(0, i);
                    break;
                }
            }
            try { value = java.net.URLDecoder.decode(value, "UTF-8"); } catch (Throwable ignored) { }
            value = value.trim();
        }
        return value;
    }

    public static String normalizeServer(String server) {
        String value = server == null ? "" : server.trim();
        while (value.endsWith("/")) value = value.substring(0, value.length() - 1);
        return value;
    }

    public static Session parseSession(String cookieText) {
        Session session = new Session();
        session.cookie = cookieText == null ? "" : cookieText.trim();
        List<String> bdussValues = cookieValues(session.cookie, "BDUSS");
        List<String> stokenValues = cookieValues(session.cookie, "STOKEN");
        if (bdussValues.isEmpty()) throw new IllegalStateException("未填写百度登录 Cookie（需要 BDUSS）。");
        if (stokenValues.isEmpty()) throw new IllegalStateException("未填写百度登录 Cookie（需要 STOKEN）。");
        String chosenBduss = null;
        String chosenStoken = null;
        String chosenUsername = "";
        String bdstoken = null;
        for (String bduss : bdussValues) {
            for (String stoken : stokenValues) {
                try {
                    AuthInfo info = getAuthInfo(bduss, stoken);
                    if (info != null && info.bdstoken != null && info.bdstoken.length() > 0) {
                        chosenBduss = bduss;
                        chosenStoken = stoken;
                        chosenUsername = info.username == null ? "" : info.username;
                        bdstoken = info.bdstoken;
                        break;
                    }
                } catch (Throwable ignored) { }
            }
            if (bdstoken != null) break;
        }
        if (chosenBduss == null) {
            throw new IllegalStateException("百度登录 Cookie 无效：BDUSS 与 STOKEN 不匹配、已过期，或当前网络无法验证。请重新授权百度网盘。");
        }
        session.bduss = chosenBduss;
        session.stoken = chosenStoken;
        session.bdstoken = bdstoken;
        session.username = chosenUsername;
        session.cookie = "BDUSS=" + chosenBduss + "; STOKEN=" + chosenStoken;
        return session;
    }

    private static List<String> cookieValues(String cookie, String name) {
        List<String> values = new ArrayList<String>();
        Set<String> seen = new HashSet<String>();
        Pattern pattern = Pattern.compile("(?i)(?:^|[;\\s])" + name + "\\s*=\\s*([^;\\s]+)");
        Matcher matcher = pattern.matcher(cookie == null ? "" : cookie);
        while (matcher.find()) {
            String value = matcher.group(1).trim();
            if (value.length() > 0 && seen.add(value)) values.add(value);
        }
        return values;
    }

    public static QrInfo requestQrLogin() {
        QrInfo info = new QrInfo();
        try {
            qrCookies = new CookieManager(null, CookiePolicy.ACCEPT_ALL);
            String body = qrGet("https://passport.baidu.com/v2/api/getqrcode?lp=pc&tpl=netdisk",
                    BROWSER_UA, "https://pan.baidu.com/", 30000);
            JsonNode root = looseJson(body);
            if (root == null) throw new IllegalStateException("百度登录服务返回了无法识别的内容。");
            int errno = root.path("errno").asInt(-1);
            if (errno != 0) {
                String msg = root.path("msg").asText("");
                throw new IllegalStateException(msg.length() == 0 ? "获取百度登录二维码失败（errno " + errno + "）。" : msg);
            }
            String sign = root.path("sign").asText("");
            String image = root.path("imgurl").asText("");
            if (sign.length() == 0 || image.length() == 0) throw new IllegalStateException("百度登录服务没有返回二维码。");
            if (image.startsWith("//")) image = "https:" + image;
            else if (!image.startsWith("http://") && !image.startsWith("https://")) image = "https://" + image;
            info.sign = sign;
            info.imageUrl = image;
            info.serverTime = root.path("time").asLong(System.currentTimeMillis() / 1000L);
        } catch (Throwable error) {
            info.error = error.getMessage() == null ? error.getClass().getSimpleName() : error.getMessage();
        }
        return info;
    }

    public static String buildQrLoginUrl(QrInfo qr) {
        if (qr == null || qr.sign == null || qr.sign.length() == 0) return "";
        long time = qr.serverTime > 0 ? qr.serverTime : System.currentTimeMillis() / 1000L;
        return "https://wappass.baidu.com/wp/?qrlogin&t=" + time
                + "&error=0&sign=" + encode(qr.sign)
                + "&cmd=login&lp=pc&tpl=netdisk&adapter=3&qrloginfrom=pc";
    }

    public static byte[] downloadQrImage(String imageUrl) throws IOException {
        HttpURLConnection connection = (HttpURLConnection) new URL(imageUrl).openConnection();
        connection.setConnectTimeout(30000);
        connection.setReadTimeout(30000);
        connection.setRequestProperty("User-Agent", BROWSER_UA);
        connection.setRequestProperty("Referer", "https://pan.baidu.com/");
        connection.setRequestProperty("Accept", "image/png,image/*;q=0.8,*/*;q=0.5");
        try {
            if (connection.getResponseCode() < 200 || connection.getResponseCode() >= 300) {
                throw new IOException("下载二维码图片失败（HTTP " + connection.getResponseCode() + "）。");
            }
            ByteArrayOutputStream output = new ByteArrayOutputStream();
            byte[] buffer = new byte[16384];
            InputStream input = connection.getInputStream();
            int read;
            while ((read = input.read(buffer)) != -1) output.write(buffer, 0, read);
            input.close();
            return output.toByteArray();
        } finally {
            connection.disconnect();
        }
    }

    public static QrPoll pollQrLogin(String sign) {
        QrPoll result = new QrPoll();
        try {
            if (qrCookies == null) qrCookies = new CookieManager(null, CookiePolicy.ACCEPT_ALL);
            String url = "https://passport.baidu.com/channel/unicast?channel_id=" + encode(sign)
                    + "&callback=mygo&tpl=netdisk&apiver=v3&tt=" + System.currentTimeMillis();
            JsonNode root = looseJson(qrGet(url, BROWSER_UA, "https://pan.baidu.com/", 30000));
            if (root == null || root.path("errno").asInt(-1) != 0) return result;
            JsonNode channel = root.path("channel_v");
            if (channel.isTextual()) channel = looseJson(channel.asText());
            if (channel == null || !channel.isObject()) return result;
            String token = channel.path("v").asText("");
            if (token.length() > 0) {
                result.token = token;
                return result;
            }
            int status = channel.path("status").asInt(-1);
            if (status == 1 || status == 2) result.scanned = true;
        } catch (Throwable error) {
            result.error = error.getMessage();
        }
        return result;
    }

    public static QrLoginResult completeQrLogin(String token) {
        QrLoginResult result = new QrLoginResult();
        try {
            if (qrCookies == null) qrCookies = new CookieManager(null, CookiePolicy.ACCEPT_ALL);
            String url = "https://passport.baidu.com/v3/login/main/qrbdusslogin?bduss=" + encode(token)
                    + "&u=" + encode("https://pan.baidu.com/disk/home");
            String body = qrGet(url, BROWSER_UA, "https://pan.baidu.com/", 60000);
            JsonNode root = looseJson(body);
            String bduss = "";
            String stoken = "";
            if (root != null) {
                JsonNode session = root.path("data").path("session");
                if (session.isObject()) {
                    bduss = session.path("bduss").asText("");
                    stoken = session.path("stoken").asText("");
                    String list = session.path("stokenList").asText("");
                    if (list.length() > 0) {
                        list = java.net.URLDecoder.decode(list.replace("\\&", "&"), "UTF-8");
                        Matcher match = Pattern.compile("netdisk#([^\"'&\\\\]+)").matcher(list);
                        if (match.find()) stoken = match.group(1);
                    }
                }
            }
            try {
                qrGet(PAN + "/disk/home", BROWSER_UA, "https://pan.baidu.com/", 30000);
            } catch (Throwable ignored) { }
            List<String> bdussValues = cookieCandidates(qrCookies.getCookieStore(), "BDUSS");
            List<String> stokenValues = cookieCandidates(qrCookies.getCookieStore(), "STOKEN");
            addUnique(bdussValues, bduss);
            addUnique(stokenValues, stoken);
            String chosenBduss = null;
            String chosenStoken = null;
            boolean writeReady = false;
            for (String candidateBduss : bdussValues) {
                if (candidateBduss.length() == 0) continue;
                for (String candidateStoken : stokenValues) {
                    if (candidateStoken.length() == 0) continue;
                    try {
                        if (getBdstoken(candidateBduss, candidateStoken) != null) {
                            chosenBduss = candidateBduss;
                            chosenStoken = candidateStoken;
                            writeReady = true;
                            break;
                        }
                    } catch (Throwable ignored) { }
                }
                if (writeReady) break;
            }
            if (!writeReady) {
                if (!bdussValues.isEmpty()) chosenBduss = bdussValues.get(0);
                if (!stokenValues.isEmpty()) chosenStoken = stokenValues.get(0);
            }
            if (chosenBduss == null || chosenBduss.length() == 0) {
                throw new IllegalStateException("百度登录未完成，请重试。");
            }
            if (chosenStoken == null || chosenStoken.length() == 0) {
                throw new IllegalStateException("登录完成，但没有获取到百度网盘 STOKEN，请重试。");
            }
            result.bduss = chosenBduss;
            result.stoken = chosenStoken;
        } catch (Throwable error) {
            result.error = error.getMessage() == null ? error.getClass().getSimpleName() : error.getMessage();
        }
        return result;
    }

    private static String qrGet(String url, String userAgent, String referer, int timeoutMs) throws IOException {
        if (qrCookies == null) qrCookies = new CookieManager(null, CookiePolicy.ACCEPT_ALL);
        String current = url;
        for (int hop = 0; hop < 6; hop++) {
            HttpURLConnection connection = (HttpURLConnection) new URL(current).openConnection();
            try {
                URI uri = new URI(current);
                Map<String, List<String>> requestHeaders = new HashMap<String, List<String>>();
                qrCookies.get(uri, requestHeaders);
                connection.setInstanceFollowRedirects(false);
                connection.setConnectTimeout(Math.min(timeoutMs, 30000));
                connection.setReadTimeout(timeoutMs);
                connection.setRequestProperty("User-Agent", userAgent);
                if (referer != null) connection.setRequestProperty("Referer", referer);
                connection.setRequestProperty("Accept", "application/json, text/plain, */*");
                connection.setRequestProperty("Accept-Encoding", "identity");
                List<String> cookieHeaders = requestHeaders.get("Cookie");
                if (cookieHeaders != null && !cookieHeaders.isEmpty()) {
                    connection.setRequestProperty("Cookie", join(cookieHeaders, "; "));
                }
                int code = connection.getResponseCode();
                qrCookies.put(uri, connection.getHeaderFields());
                if (code >= 300 && code < 400) {
                    String location = connection.getHeaderField("Location");
                    if (location != null && location.length() > 0) {
                        current = new URL(new URL(current), location).toString();
                        continue;
                    }
                }
                InputStream input = code >= 400 ? connection.getErrorStream() : connection.getInputStream();
                if (input == null) throw new IOException("HTTP " + code);
                ByteArrayOutputStream output = new ByteArrayOutputStream();
                byte[] buffer = new byte[16384];
                int read;
                while ((read = input.read(buffer)) != -1) output.write(buffer, 0, read);
                input.close();
                String text = new String(output.toByteArray(), "UTF-8");
                if (code >= 400) throw new IOException("HTTP " + code + "：" + text);
                return text;
            } catch (java.net.URISyntaxException error) {
                throw new IOException(error.getMessage());
            } finally {
                connection.disconnect();
            }
        }
        throw new IOException("登录请求重定向次数过多。");
    }

    private static JsonNode looseJson(String body) {
        if (body == null) return null;
        String text = body.trim();
        int open = text.indexOf('{');
        int close = text.lastIndexOf('}');
        if (open < 0 || close <= open) return null;
        text = text.substring(open, close + 1);
        try {
            return LOOSE_MAPPER.readTree(text);
        } catch (Throwable ignored) {
            return null;
        }
    }

    private static List<String> cookieCandidates(CookieStore store, String name) {
        List<HttpCookie> values = new ArrayList<HttpCookie>();
        if (store != null) {
            for (HttpCookie cookie : store.getCookies()) {
                if (cookie == null || cookie.getName() == null) continue;
                if (name.equalsIgnoreCase(cookie.getName())
                        && cookie.getValue() != null && cookie.getValue().length() > 0) {
                    values.add(cookie);
                }
            }
        }
        Collections.sort(values, new Comparator<HttpCookie>() {
            @Override
            public int compare(HttpCookie a, HttpCookie b) {
                return cookieScore(a.getDomain()) - cookieScore(b.getDomain());
            }
        });
        List<String> result = new ArrayList<String>();
        Set<String> seen = new HashSet<String>();
        for (HttpCookie cookie : values) {
            if (seen.add(cookie.getValue())) result.add(cookie.getValue());
        }
        return result;
    }

    private static int cookieScore(String domain) {
        String value = domain == null ? "" : domain.toLowerCase(Locale.US);
        if (value.equals("pan.baidu.com") || value.endsWith(".pan.baidu.com")) return 0;
        if (value.equals("baidu.com") || value.equals(".baidu.com")) return 1;
        if (value.equals("passport.baidu.com") || value.endsWith(".passport.baidu.com")) return 2;
        return 3;
    }

    private static void addUnique(List<String> values, String value) {
        if (value != null && value.length() > 0 && !values.contains(value)) values.add(value);
    }

    // Used by DownloadEngine (which has the cookie text from settings).
    public static Result resolve(String rawText, String serverText, String cardText, String cookieText) {
        Result result = new Result();
        try {
            String text = normalizeShareText(rawText);
            if (!isBaiduShareText(text)) throw new IllegalStateException("没有找到百度网盘分享链接。");
            String server = normalizeServer(serverText);
            if (server.length() == 0) throw new IllegalStateException("未填写转换卡服务器地址（设置 → 百度网盘）。");
            if (!server.toLowerCase(Locale.US).startsWith("http://")
                    && !server.toLowerCase(Locale.US).startsWith("https://")) {
                throw new IllegalStateException("转换卡服务器地址需要以 http:// 或 https:// 开头。");
            }
            String card = normalizeCard(cardText);
            if (card.length() == 0) throw new IllegalStateException("未填写百度转换卡（设置 → 百度网盘）。");
            Session session = parseSession(cookieText);
            result.session = session;
            String targetText = convert(text, card, server);
            result.targetPaths = splitTargetPaths(targetText);
            if (result.targetPaths.isEmpty()) throw new IllegalStateException("转换服务没有返回网盘路径。");
            if (result.targetPaths.size() == 1) {
                String target = result.targetPaths.get(0);
                JsonNode info = tryGetTargetInfo(target, session);
                if (isDir(info)) {
                    String folderName = info.path("server_filename").asText("");
                    if (folderName.length() == 0) folderName = basename(target);
                    String folderRoot = info.path("path").asText("");
                    if (folderRoot.length() == 0) folderRoot = target;
                    List<Item> items = listFolder(folderRoot, session);
                    if (items.isEmpty()) throw new IllegalStateException("转换结果是空文件夹「" + folderName + "」，没有可下载的文件。");
                    result.mode = MODE_FOLDER;
                    result.title = folderName;
                    result.folderName = folderName;
                    result.items = items;
                } else {
                    Item item = itemFromInfo(info, target, basename(target));
                    if (item == null) {
                        item = new Item();
                        item.name = basename(target);
                        item.remotePath = target;
                        item.relativePath = item.name;
                    }
                    result.mode = MODE_SINGLE_FILE;
                    result.title = item.name;
                    result.items.add(item);
                }
            } else {
                result.mode = MODE_BATCH;
                Set<String> seen = new HashSet<String>();
                for (String target : result.targetPaths) {
                    JsonNode info = tryGetTargetInfo(target, session);
                    if (isDir(info)) {
                        String folderName = info.path("server_filename").asText("");
                        if (folderName.length() == 0) folderName = basename(target);
                        List<Item> items = listFolder(target, session);
                        for (Item item : items) {
                            if (seen.add(item.remotePath)) {
                                item.relativePath = folderName + "/" + item.relativePath;
                                result.items.add(item);
                            }
                        }
                    } else {
                        Item item = itemFromInfo(info, target, basename(target));
                        if (item == null) {
                            item = new Item();
                            item.name = basename(target);
                            item.remotePath = target;
                            item.relativePath = item.name;
                        }
                        if (seen.add(item.remotePath)) result.items.add(item);
                    }
                }
                if (result.items.isEmpty()) throw new IllegalStateException("转换结果里没有可下载的文件。");
                Collections.sort(result.items, new Comparator<Item>() {
                    @Override
                    public int compare(Item a, Item b) {
                        return a.relativePath.compareToIgnoreCase(b.relativePath);
                    }
                });
                result.title = "百度网盘 · " + result.items.size() + " 个文件";
            }
        } catch (Throwable error) {
            result.error = error.getMessage() == null ? error.getClass().getSimpleName() : error.getMessage();
        }
        return result;
    }

    private static String convert(String rawText, String card, String server) throws IOException {
        Map<String, String> payload = new LinkedHashMap<String, String>();
        payload.put("link", rawText);
        payload.put("card", card);
        String json = MAPPER.writeValueAsString(payload);
        String body = requestText(server + "/api/convertUrl", "POST", json, "application/json",
                null, BROWSER_UA, server + "/convert", 600000);
        JsonNode root;
        try { root = MAPPER.readTree(body); } catch (Throwable ignored) { root = null; }
        if (root == null) throw new IllegalStateException("转换服务返回了无法识别的内容。");
        int error = root.path("error").asInt(-1);
        String msg = root.path("msg").asText("");
        if (error != 0) throw new IllegalStateException(msg.length() == 0 ? "转换失败（error " + error + "）。" : msg);
        String target = root.path("targetPath").asText("");
        if (target.length() == 0) throw new IllegalStateException("转换完成但没有返回网盘路径。");
        return target;
    }

    private static List<String> splitTargetPaths(String targetText) {
        List<String> paths = new ArrayList<String>();
        if (targetText == null) return paths;
        String[] parts = targetText.split("(?i)<br\\s*/?>|\\r?\\n|\\r");
        Set<String> seen = new HashSet<String>();
        for (String part : parts) {
            String path = normalizeTargetPath(part);
            if (path.length() > 0 && seen.add(path)) paths.add(path);
        }
        return paths;
    }

    private static String normalizeTargetPath(String value) {
        String path = value == null ? "" : value.trim().replace('\\', '/');
        if (path.length() == 0) return "";
        if (!path.startsWith("/")) path = "/" + path;
        while (path.length() > 1 && path.endsWith("/")) path = path.substring(0, path.length() - 1);
        return path.length() == 1 ? "" : path;
    }

    private static String basename(String path) {
        String value = normalizeTargetPath(path);
        int slash = value.lastIndexOf('/');
        return slash >= 0 ? value.substring(slash + 1) : value;
    }

    private static JsonNode tryGetTargetInfo(String targetPath, Session session) {
        try {
            String targetJson = MAPPER.writeValueAsString(new String[] { targetPath });
            String url = panApiUrl("/api/filemetas?target=" + encode(targetJson) + "&dlink=1", session.bdstoken);
            JsonNode root = MAPPER.readTree(apiGet(url, session));
            if (root.path("errno").asInt(-1) != 0) return null;
            JsonNode info = root.path("info");
            return info.isArray() && info.size() > 0 ? info.get(0) : null;
        } catch (Throwable ignored) {
            return null;
        }
    }

    private static boolean isDir(JsonNode info) {
        if (info == null) return false;
        JsonNode value = info.path("isdir");
        return value.asInt(0) != 0 || value.asBoolean(false);
    }

    private static Item itemFromInfo(JsonNode info, String targetPath, String fallbackName) {
        if (info == null || isDir(info)) return null;
        Item item = new Item();
        item.name = info.path("server_filename").asText("");
        if (item.name.length() == 0) item.name = fallbackName;
        item.remotePath = info.path("path").asText("");
        if (item.remotePath.length() == 0) item.remotePath = targetPath;
        item.relativePath = item.name;
        item.fsId = info.path("fs_id").asLong(0);
        item.size = info.path("size").asLong(0);
        item.dlink = ensureSecureDlink(info.path("dlink").asText(""));
        return item;
    }

    private static List<Item> listFolder(String rootPath, Session session) throws IOException {
        List<Item> result = new ArrayList<Item>();
        String root = normalizeTargetPath(rootPath);
        if (root.length() == 0) root = "/";
        ArrayDeque<String[]> pending = new ArrayDeque<String[]>();
        Set<String> seen = new HashSet<String>();
        pending.add(new String[] { root, "" });
        while (!pending.isEmpty()) {
            String[] current = pending.removeFirst();
            if (!seen.add(current[0])) continue;
            for (int page = 1; page <= 1000; page++) {
                String url = panApiUrl("/api/list?dir=" + encode(current[0])
                        + "&order=name&num=200&page=" + page, session.bdstoken);
                JsonNode rootNode = MAPPER.readTree(apiGet(url, session));
                int errno = rootNode.path("errno").asInt(-1);
                if (errno != 0) {
                    throw new IOException("读取你的百度网盘文件夹失败（errno " + errno + "）："
                            + rootNode.path("errmsg").asText(""));
                }
                JsonNode list = rootNode.path("list");
                if (!list.isArray() || list.size() == 0) break;
                for (JsonNode entry : list) {
                    String name = entry.path("server_filename").asText("");
                    if (name.length() == 0 || ".".equals(name) || "..".equals(name)) continue;
                    String remote = entry.path("path").asText("");
                    if (remote.length() == 0) remote = current[0].replaceAll("/+$", "") + "/" + name;
                    String relative = current[1].length() > 0 ? current[1] + "/" + name : name;
                    if (isDir(entry)) {
                        pending.add(new String[] { remote, relative });
                    } else {
                        Item item = new Item();
                        item.name = name;
                        item.relativePath = relative;
                        item.remotePath = remote;
                        item.fsId = entry.path("fs_id").asLong(0);
                        item.size = entry.path("size").asLong(0);
                        result.add(item);
                    }
                }
                if (list.size() < 200) break;
            }
        }
        Collections.sort(result, new Comparator<Item>() {
            @Override
            public int compare(Item a, Item b) {
                return a.relativePath.compareToIgnoreCase(b.relativePath);
            }
        });
        return result;
    }

    public static String getDlink(Item item, Session session) {
        if (item == null) throw new IllegalStateException("缺少要下载的百度网盘文件。");
        if (item.dlink != null && item.dlink.length() > 0) return item.dlink;

        // The web api/filemetas?dlink=1 links now come back with a signature
        // that Baidu rejects as 31362 sign error when used outside the browser.
        // The legacy PCS endpoint accepts the web session cookie and streams
        // the file directly, so use it as the primary download URL for own-pan
        // files. The existing filemetas fallbacks below remain only for the
        // metadata-less edge cases.
        String remotePath = normalizeTargetPath(item.remotePath);
        if (remotePath.length() > 0) {
            item.dlink = PAN_PCS + "/rest/2.0/pcs/file?method=download&app_id=250528&path="
                    + encode(remotePath).replace("+", "%20");
            return item.dlink;
        }

        List<String> candidates = new ArrayList<String>();
        addUnique(candidates, item.remotePath);
        addUnique(candidates, decodeTargetPath(item.remotePath));

        // Some converted files (especially split archives such as .zip.001)
        // are not returned by filemetas?target=...&dlink=1 even though they
        // exist. Try fs_id and then the parent folder listing like the
        // desktop version does.
        for (String candidate : candidates) {
            try {
                JsonNode info = tryGetTargetInfo(candidate, session);
                if (info != null) {
                    String dlink = info.path("dlink").asText("");
                    if (dlink.length() > 0) {
                        item.dlink = ensureSecureDlink(dlink);
                        item.fsId = info.path("fs_id").asLong(item.fsId);
                        item.size = info.path("size").asLong(item.size);
                        return item.dlink;
                    }
                }
            } catch (Throwable ignored) { }
        }

        if (item.fsId > 0) {
            try {
                String url = panApiUrl("/api/filemetas?fsids=" + encode("[" + item.fsId + "]") + "&dlink=1", session.bdstoken);
                JsonNode root = MAPPER.readTree(apiGet(url, session));
                if (root.path("errno").asInt(-1) == 0) {
                    JsonNode list = root.path("info");
                    if (list.isArray() && list.size() > 0) {
                        String dlink = list.get(0).path("dlink").asText("");
                        if (dlink.length() > 0) {
                            item.dlink = ensureSecureDlink(dlink);
                            return item.dlink;
                        }
                    }
                }
            } catch (Throwable ignored) { }
        }

        for (String candidate : candidates) {
            try {
                if (tryDlinkByParentList(item, candidate, session)) return item.dlink;
            } catch (Throwable ignored) { }
        }

        // The conversion service can make the target visible a moment before
        // Baidu indexes it for filemetas/list. Give it one short retry.
        try { Thread.sleep(700); } catch (InterruptedException ignored) { }
        for (String candidate : candidates) {
            try {
                if (tryDlinkByParentList(item, candidate, session)) return item.dlink;
            } catch (Throwable ignored) { }
        }

        throw new IllegalStateException("百度网盘没有返回下载地址：" + item.name
                + "。请确认转换卡绑定的百度账号与当前登录账号一致，或稍后重试。");
    }

    private static boolean tryDlinkByParentList(Item item, String targetPath, Session session) throws IOException {
        String path = normalizeTargetPath(targetPath);
        if (path.length() == 0) return false;
        int slash = path.lastIndexOf('/');
        String parent = slash <= 0 ? "/" : path.substring(0, slash);
        String name = path.substring(slash + 1);
        if (name.length() == 0) return false;
        long fsId = 0;
        boolean isDir = false;
        long size = 0;
        for (int page = 1; page <= 50; page++) {
            String url = panApiUrl("/api/list?dir=" + encode(parent)
                    + "&order=name&num=200&page=" + page, session.bdstoken);
            JsonNode root = MAPPER.readTree(apiGet(url, session));
            int errno = root.path("errno").asInt(-1);
            if (errno != 0) {
                throw new IOException("读取你的百度网盘目录失败（errno " + errno + "）："
                        + root.path("errmsg").asText(""));
            }
            JsonNode list = root.path("list");
            if (!list.isArray() || list.size() == 0) break;
            for (JsonNode entry : list) {
                if (!name.equals(entry.path("server_filename").asText(""))) continue;
                fsId = entry.path("fs_id").asLong(0);
                isDir = isDir(entry);
                size = entry.path("size").asLong(0);
                break;
            }
            if (fsId > 0 || list.size() < 200) break;
        }
        if (fsId <= 0 || isDir) return false;

        String metaUrl = panApiUrl("/api/filemetas?fsids=" + encode("[" + fsId + "]") + "&dlink=1", session.bdstoken);
        JsonNode metaRoot = MAPPER.readTree(apiGet(metaUrl, session));
        if (metaRoot.path("errno").asInt(-1) != 0) return false;
        JsonNode info = metaRoot.path("info");
        if (!info.isArray() || info.size() == 0) return false;
        JsonNode meta = info.get(0);
        String dlink = meta.path("dlink").asText("");
        if (dlink.length() == 0) return false;
        item.dlink = ensureSecureDlink(dlink);
        item.fsId = fsId;
        item.size = meta.path("size").asLong(size);
        String realName = meta.path("server_filename").asText("");
        if (realName.length() > 0) item.name = realName;
        return true;
    }

    private static String decodeTargetPath(String value) {
        if (value == null || value.length() == 0 || value.indexOf('%') < 0) return value;
        try { return java.net.URLDecoder.decode(value.replace("+", "%2B"), "UTF-8"); }
        catch (Throwable ignored) { return value; }
    }

    public static String deleteTargets(List<String> targetPaths, Session session) {
        if (targetPaths == null || targetPaths.isEmpty()) return null;
        if (session == null || session.bdstoken == null || session.bdstoken.length() == 0) {
            return "无法获取百度网盘写权限（bdstoken）；请在设置里重新扫码登录。";
        }
        List<String> failures = new ArrayList<String>();
        for (String targetPath : targetPaths) {
            try {
                String path = normalizeTargetPath(targetPath);
                if (path.length() == 0) continue;
                String fileList = MAPPER.writeValueAsString(new String[] { path });
                String body = "filelist=" + encode(fileList);
                String url = PAN + "/api/filemanager?async=2&onnest=fail&opera=delete&bdstoken="
                        + encode(session.bdstoken)
                        + "&newVerify=1&clienttype=0&app_id=250528&web=1&channel=chunlei";
                String response = requestText(url, "POST", body, "application/x-www-form-urlencoded",
                        session.cookie, PAN_UA, "https://pan.baidu.com/", 30000);
                JsonNode root = MAPPER.readTree(response);
                int errno = root.path("errno").asInt(-1);
                if (errno != 0) {
                    String message = root.path("errmsg").asText("");
                    if (errno == -6) message = "百度登录状态已失效，请在设置里重新扫码登录。";
                    else if (errno == 132) message = "百度要求安全验证（errno 132），请先在浏览器或百度网盘中完成验证后再试。";
                    else if (message.length() == 0) message = "errno " + errno;
                    failures.add(targetPath + "：" + message);
                }
            } catch (Throwable error) {
                failures.add(targetPath + "：" + error.getMessage());
            }
        }
        if (failures.isEmpty()) return null;
        return join(failures, "\n");
    }

    private static final class AuthInfo {
        String bdstoken;
        String username;
    }

    private static String getBdstoken(String bduss, String stoken) {
        AuthInfo info = getAuthInfo(bduss, stoken);
        return info == null ? null : info.bdstoken;
    }

    private static AuthInfo getAuthInfo(String bduss, String stoken) {
        String fields = encode("[\"bdstoken\",\"userID\",\"username\"]");
        String[] urls = {
                PAN + "/api/gettemplatevariable?fields=" + fields + "&" + COMMON,
                PAN + "/api/gettemplatevariable?" + COMMON
        };
        for (String url : urls) {
            try {
                String body = requestText(url, "GET", null, null,
                        "BDUSS=" + bduss + "; STOKEN=" + stoken, PAN_UA, "https://pan.baidu.com/", 30000);
                JsonNode root = MAPPER.readTree(body);
                if (root.path("errno").asInt(-1) != 0) continue;
                JsonNode result = root.path("result");
                AuthInfo info = new AuthInfo();
                if (result.isObject()) {
                    info.bdstoken = result.path("bdstoken").asText("");
                    info.username = result.path("username").asText("");
                    if (info.bdstoken.length() > 0) return info;
                } else if (result.isTextual()) {
                    info.bdstoken = result.asText("");
                    if (info.bdstoken.length() > 0) return info;
                } else if (result.isArray()) {
                    for (JsonNode node : result) {
                        if (node.isTextual() && node.asText("").length() > 0) {
                            info.bdstoken = node.asText("");
                            return info;
                        }
                    }
                }
                String top = root.path("bdstoken").asText("");
                if (top.length() > 0) {
                    info.bdstoken = top;
                    info.username = root.path("username").asText("");
                    return info;
                }
            } catch (Throwable ignored) { }
        }
        return null;
    }

    private static String panApiUrl(String pathAndQuery, String bdstoken) {
        String sep = pathAndQuery.indexOf('?') >= 0 ? "&" : "?";
        String url = PAN + pathAndQuery + sep + COMMON;
        if (bdstoken != null && bdstoken.length() > 0) {
            url += "&bdstoken=" + encode(bdstoken);
        }
        return url;
    }

    private static String apiGet(String url, Session session) throws IOException {
        return requestText(url, "GET", null, null, session.cookie, PAN_UA, "https://pan.baidu.com/", 30000);
    }

    private static String requestText(String url, String method, String body, String contentType,
                                      String cookie, String userAgent, String referer, int timeoutMs) throws IOException {
        HttpURLConnection connection = (HttpURLConnection) new URL(url).openConnection();
        connection.setConnectTimeout(Math.min(timeoutMs, 30000));
        connection.setReadTimeout(timeoutMs);
        connection.setRequestMethod(method);
        connection.setInstanceFollowRedirects(true);
        connection.setRequestProperty("User-Agent", userAgent);
        if (referer != null) connection.setRequestProperty("Referer", referer);
        connection.setRequestProperty("Accept", "application/json, text/plain, */*");
        connection.setRequestProperty("Accept-Encoding", "identity");
        if (cookie != null && cookie.length() > 0) connection.setRequestProperty("Cookie", cookie);
        if (contentType != null) connection.setRequestProperty("Content-Type", contentType);
        try {
            if ("POST".equalsIgnoreCase(method)) {
                byte[] data = (body == null ? "" : body).getBytes("UTF-8");
                connection.setDoOutput(true);
                connection.setFixedLengthStreamingMode(data.length);
                OutputStream output = connection.getOutputStream();
                output.write(data);
                output.close();
            }
            int code = connection.getResponseCode();
            InputStream stream = code >= 400 ? connection.getErrorStream() : connection.getInputStream();
            if (stream == null) throw new IOException("HTTP " + code);
            ByteArrayOutputStream output = new ByteArrayOutputStream();
            byte[] buffer = new byte[16384];
            int read;
            while ((read = stream.read(buffer)) != -1) output.write(buffer, 0, read);
            stream.close();
            String text = new String(output.toByteArray(), "UTF-8");
            if (code >= 400) throw new IOException("HTTP " + code + "：" + text);
            return text;
        } finally {
            connection.disconnect();
        }
    }

    private static String ensureSecureDlink(String dlink) {
        if (dlink == null || !dlink.startsWith("http://")) return dlink;
        try {
            String host = new URL(dlink).getHost();
            if (host != null && (host.endsWith("baidu.com") || host.endsWith("baidupcs.com")
                    || host.endsWith("bcebos.com"))) {
                return "https://" + dlink.substring(7);
            }
        } catch (Throwable ignored) { }
        return dlink;
    }

    private static String join(List<String> values, String separator) {
        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < values.size(); i++) {
            if (i > 0) builder.append(separator);
            builder.append(values.get(i));
        }
        return builder.toString();
    }

    private static String encode(String value) {
        try {
            return URLEncoder.encode(value == null ? "" : value, "UTF-8");
        } catch (Throwable ignored) {
            return value == null ? "" : value;
        }
    }

    public static String safeFileName(String name, String fallback) {
        String value = name == null ? "" : name.trim();
        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < value.length(); i++) {
            char c = value.charAt(i);
            if (c < 32 || c == '<' || c == '>' || c == ':' || c == '"' || c == '/'
                    || c == '\\' || c == '|' || c == '?' || c == '*') c = ' ';
            builder.append(c);
        }
        value = builder.toString().replaceAll("\\s+", " ").trim();
        while (value.endsWith(".") || value.endsWith(" ")) value = value.substring(0, value.length() - 1);
        if (value.length() == 0) value = fallback == null ? "baidu_file" : fallback;
        int dot = value.lastIndexOf('.');
        String stem = dot > 0 ? value.substring(0, dot) : value;
        String ext = dot > 0 ? value.substring(dot) : "";
        if (stem.length() > 80) stem = stem.substring(0, 80).trim();
        if (ext.length() > 16) ext = ext.substring(0, 16);
        if (stem.length() == 0) stem = fallback == null ? "baidu_file" : fallback;
        return stem + ext;
    }

    public static String safeRelativePath(String relativePath) {
        String value = (relativePath == null ? "" : relativePath).replace('\\', '/');
        String[] parts = value.split("/");
        StringBuilder builder = new StringBuilder();
        for (String part : parts) {
            if (part == null || part.length() == 0 || ".".equals(part) || "..".equals(part)) continue;
            String safe = safeFileName(part, "file");
            if (safe.length() == 0) continue;
            if (builder.length() > 0) builder.append('/');
            builder.append(safe);
        }
        return builder.toString();
    }
}
