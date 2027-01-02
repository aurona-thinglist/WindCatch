package com.jiguang.windcatch;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.net.CookieManager;
import java.net.CookiePolicy;
import java.net.HttpCookie;
import java.net.HttpURLConnection;
import java.net.URI;
import java.net.URL;
import java.net.URLDecoder;
import java.net.URLEncoder;
import java.util.HashMap;
import java.util.List;
import java.util.Map;

public final class BilibiliAuth {

    private static final ObjectMapper MAPPER = new ObjectMapper();
    private static final String UA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) "
            + "AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
    private static final String[] NAMES = new String[] {
            "SESSDATA", "bili_jct", "DedeUserID", "DedeUserID__ckMd5",
            "buvid3", "buvid4", "b_nut", "sid"
    };
    private static volatile CookieManager cookies;

    private BilibiliAuth() {
    }

    public static final class QrInfo {
        public String url;
        public String key;
        public String error;
    }

    public static final class PollResult {
        public boolean scanned;
        public boolean expired;
        public String cookie;
        public String username;
        public String error;
    }

    public static QrInfo requestQrLogin() {
        QrInfo info = new QrInfo();
        try {
            cookies = new CookieManager(null, CookiePolicy.ACCEPT_ALL);
            String go = URLEncoder.encode("https://www.bilibili.com/", "UTF-8");
            String body = get("https://passport.bilibili.com/x/passport-login/web/qrcode/generate?source=main-fe-header&go_url=" + go);
            JsonNode root = MAPPER.readTree(body);
            if (root.path("code").asInt(-1) != 0) {
                throw new IllegalStateException(root.path("message").asText("B 站获取二维码失败。"));
            }
            JsonNode data = root.path("data");
            info.url = data.path("url").asText("");
            info.key = data.path("qrcode_key").asText("");
            if (info.url.length() == 0 || info.key.length() == 0) {
                throw new IllegalStateException("B 站没有返回有效的二维码。");
            }
        } catch (Throwable error) {
            info.error = error.getMessage() == null ? error.getClass().getSimpleName() : error.getMessage();
        }
        return info;
    }

    public static PollResult pollQrLogin(String qrcodeKey) {
        PollResult result = new PollResult();
        try {
            if (cookies == null) cookies = new CookieManager(null, CookiePolicy.ACCEPT_ALL);
            String url = "https://passport.bilibili.com/x/passport-login/web/qrcode/poll?qrcode_key="
                    + URLEncoder.encode(qrcodeKey, "UTF-8") + "&source=main-fe-header";
            String body = get(url);
            JsonNode root = MAPPER.readTree(body);
            if (root.path("code").asInt(-1) != 0) {
                throw new IllegalStateException(root.path("message").asText("B 站扫码状态查询失败。"));
            }
            JsonNode data = root.path("data");
            int state = data.path("code").asInt(0);
            if (state == 86101) return result;
            if (state == 86090) {
                result.scanned = true;
                return result;
            }
            if (state == 86038) {
                result.expired = true;
                return result;
            }
            if (state != 0) {
                throw new IllegalStateException("B 站扫码状态异常（" + state + "）。");
            }

            String loginUrl = data.path("url").asText("");
            addQueryCookies(loginUrl);
            if (findCookie("SESSDATA").length() == 0 && loginUrl.length() > 0) {
                try { get(loginUrl); } catch (Throwable ignored) { }
                addQueryCookies(loginUrl);
            }
            String cookie = cookieString();
            if (!cookie.contains("SESSDATA=")) {
                throw new IllegalStateException("B 站登录完成，但没有收到 SESSDATA，请重新扫码。");
            }
            String nav = get("https://api.bilibili.com/x/web-interface/nav");
            JsonNode navRoot = MAPPER.readTree(nav);
            JsonNode navData = navRoot.path("data");
            if (!navData.path("isLogin").asBoolean(false)) {
                throw new IllegalStateException("B 站 Cookie 未通过登录校验，请重新扫码。");
            }
            result.cookie = cookie;
            result.username = navData.path("uname").asText("");
        } catch (Throwable error) {
            result.error = error.getMessage() == null ? error.getClass().getSimpleName() : error.getMessage();
        }
        return result;
    }

    public static String qrErrorText(Throwable error) {
        return error == null ? "" : (error.getMessage() == null ? error.getClass().getSimpleName() : error.getMessage());
    }

    private static String get(String url) throws IOException {
        if (cookies == null) cookies = new CookieManager(null, CookiePolicy.ACCEPT_ALL);
        HttpURLConnection connection = (HttpURLConnection) new URL(url).openConnection();
        try {
            connection.setInstanceFollowRedirects(true);
            connection.setConnectTimeout(20000);
            connection.setReadTimeout(25000);
            connection.setRequestProperty("User-Agent", UA);
            connection.setRequestProperty("Referer", "https://www.bilibili.com/");
            connection.setRequestProperty("Accept", "application/json, text/plain, */*");
            connection.setRequestProperty("Accept-Encoding", "identity");
            try {
                Map<String, List<String>> cookieHeaders = cookies.get(new URI(url),
                        new HashMap<String, List<String>>());
                if (cookieHeaders != null && !cookieHeaders.isEmpty()) {
                    StringBuilder joined = new StringBuilder();
                    for (List<String> values : cookieHeaders.values()) {
                        if (values == null) continue;
                        for (String value : values) {
                            if (value == null) continue;
                            if (joined.length() > 0) joined.append("; ");
                            joined.append(value);
                        }
                    }
                    if (joined.length() > 0) connection.setRequestProperty("Cookie", joined.toString());
                }
            } catch (Throwable ignored) { }
            int code = connection.getResponseCode();
            InputStream input = code >= 200 && code < 300 ? connection.getInputStream()
                    : connection.getErrorStream();
            ByteArrayOutputStream output = new ByteArrayOutputStream();
            if (input != null) {
                byte[] buffer = new byte[8192];
                int read;
                while ((read = input.read(buffer)) >= 0) output.write(buffer, 0, read);
                input.close();
            }
            try { cookies.put(new URI(url), connection.getHeaderFields()); } catch (Throwable ignored) { }
            if (code < 200 || code >= 300) throw new IOException("B 站接口返回 HTTP " + code);
            return new String(output.toByteArray(), "UTF-8");
        } finally {
            connection.disconnect();
        }
    }

    private static void addQueryCookies(String url) {
        if (url == null || url.length() == 0) return;
        try {
            URI uri = new URI(url);
            String query = uri.getRawQuery();
            if (query == null || query.length() == 0) return;
            for (String part : query.split("&")) {
                int eq = part.indexOf('=');
                if (eq <= 0) continue;
                String name = URLDecoder.decode(part.substring(0, eq), "UTF-8");
                String value = URLDecoder.decode(part.substring(eq + 1), "UTF-8");
                if (value.length() == 0 || !isKnownName(name)) continue;
                HttpCookie cookie = new HttpCookie(name, value);
                cookie.setDomain(".bilibili.com");
                cookie.setPath("/");
                cookie.setVersion(0);
                try {
                    cookies.getCookieStore().add(new URI("https://www.bilibili.com/"), cookie);
                } catch (Throwable ignored) { }
            }
        } catch (Throwable ignored) { }
    }

    private static boolean isKnownName(String name) {
        for (String candidate : NAMES) if (candidate.equals(name)) return true;
        return false;
    }

    private static String findCookie(String name) {
        if (cookies == null) return "";
        for (HttpCookie cookie : cookies.getCookieStore().getCookies()) {
            if (name.equals(cookie.getName())) return cookie.getValue();
        }
        return "";
    }

    private static String cookieString() {
        if (cookies == null) return "";
        StringBuilder builder = new StringBuilder();
        for (HttpCookie cookie : cookies.getCookieStore().getCookies()) {
            if (!isKnownName(cookie.getName())) continue;
            if (builder.length() > 0) builder.append("; ");
            builder.append(cookie.getName()).append('=').append(cookie.getValue());
        }
        if (builder.length() > 0) return builder.toString();
        for (HttpCookie cookie : cookies.getCookieStore().getCookies()) {
            if (cookie.getName() == null || cookie.getName().length() == 0) continue;
            if (builder.length() > 0) builder.append("; ");
            builder.append(cookie.getName()).append('=').append(cookie.getValue());
        }
        return builder.toString();
    }
}
