package com.jiguang.windcatch;

import java.net.HttpURLConnection;
import java.net.URI;
import java.net.URL;
import java.util.Locale;

/**
 * Small short-link resolver for sites whose links yt-dlp cannot consume directly.
 * Bilibili's b23.tv links redirect to localized URLs such as
 * https://www.bilibili.com/zh-Hans/video/BV...; yt-dlp's Bilibili extractor only
 * accepts /video/{BV|av}..., so we resolve the redirect and strip the locale.
 */
public final class ShortLinks {

    private static final String UA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) "
            + "AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    private ShortLinks() {
    }

    public static boolean isBilibiliUrl(String url) {
        String host = host(url);
        return host.equals("bilibili.com") || host.endsWith(".bilibili.com")
                || host.equals("b23.tv") || host.equals("bili2233.cn");
    }

    private static boolean isShortHost(String host) {
        return host.equals("b23.tv") || host.equals("bili2233.cn");
    }

    public static String resolveBilibili(String url) {
        if (url == null || url.length() == 0) return url;
        try {
            String current = url;
            String host = host(current);
            if (isShortHost(host)) current = follow(current);
            String canonical = canonicalizeBilibili(current);
            return canonical == null ? current : canonical;
        } catch (Throwable ignored) {
            return url;
        }
    }

    private static String follow(String url) throws Exception {
        String current = url;
        for (int i = 0; i < 6; i++) {
            HttpURLConnection connection = (HttpURLConnection) new URL(current).openConnection();
            try {
                connection.setInstanceFollowRedirects(false);
                connection.setConnectTimeout(20000);
                connection.setReadTimeout(20000);
                connection.setRequestMethod("GET");
                connection.setRequestProperty("User-Agent", UA);
                connection.setRequestProperty("Accept", "text/html,application/xhtml+xml,*/*;q=0.8");
                connection.setRequestProperty("Accept-Language", "zh-CN,zh;q=0.9");
                int code = connection.getResponseCode();
                if (code >= 300 && code < 400) {
                    String location = connection.getHeaderField("Location");
                    if (location != null && location.length() > 0) {
                        current = new URL(new URL(current), location).toString();
                        continue;
                    }
                }
                break;
            } finally {
                connection.disconnect();
            }
        }
        return current;
    }

    private static String canonicalizeBilibili(String url) {
        try {
            URI uri = new URI(url);
            String[] parts = uri.getPath().split("/");
            for (int i = 0; i < parts.length; i++) {
                if ("video".equalsIgnoreCase(parts[i]) && i + 1 < parts.length) {
                    String id = parts[i + 1];
                    String lower = id.toLowerCase(Locale.US);
                    if (lower.startsWith("bv") || lower.startsWith("av")) {
                        return "https://www.bilibili.com/video/" + id;
                    }
                }
                if ("bangumi".equalsIgnoreCase(parts[i]) && i + 2 < parts.length
                        && "play".equalsIgnoreCase(parts[i + 1])) {
                    String ep = parts[i + 2];
                    if (ep.toLowerCase(Locale.US).startsWith("ep")) {
                        return "https://www.bilibili.com/bangumi/play/" + ep;
                    }
                }
            }
        } catch (Throwable ignored) { }
        return null;
    }

    private static String host(String url) {
        try {
            String host = new URL(url).getHost();
            return host == null ? "" : host.toLowerCase(Locale.US);
        } catch (Throwable ignored) {
            return "";
        }
    }
}
