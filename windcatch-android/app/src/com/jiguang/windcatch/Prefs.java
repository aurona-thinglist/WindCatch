package com.jiguang.windcatch;

import android.content.Context;
import android.content.SharedPreferences;
import android.os.Environment;

import java.io.File;

public final class Prefs {

    private static final String FILE_NAME = "windcatch";

    private static final String KEY_FOLDER = "default_folder";
    private static final String KEY_AUTO_OPEN = "auto_open";
    private static final String KEY_DARK = "dark_mode";
    private static final String KEY_BAIDU_SERVER = "baidu_server";
    private static final String KEY_BAIDU_CARD = "baidu_card";
    private static final String KEY_BAIDU_COOKIE = "baidu_cookie";
    private static final String KEY_BAIDU_USER = "baidu_user";
    private static final String KEY_BILIBILI_COOKIE = "bilibili_cookie";
    private static final String KEY_BAIDU_DELETE = "baidu_delete";

    private Prefs() {
    }

    private static SharedPreferences prefs(Context context) {
        return context.getApplicationContext().getSharedPreferences(FILE_NAME, Context.MODE_PRIVATE);
    }

    public static String defaultFolder(Context context) {
        try {
            File downloads = Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_DOWNLOADS);
            if (downloads != null) {
                if (!downloads.exists()) downloads.mkdirs();
                if (downloads.exists()) return downloads.getAbsolutePath();
            }
        } catch (Throwable ignored) { }
        File fallback = context.getApplicationContext().getExternalFilesDir(Environment.DIRECTORY_DOWNLOADS);
        if (fallback == null) fallback = new File(context.getFilesDir(), "Download");
        if (!fallback.exists()) fallback.mkdirs();
        return fallback.getAbsolutePath();
    }

    public static String getFolder(Context context) {
        String folder = prefs(context).getString(KEY_FOLDER, "");
        if (folder == null || folder.trim().length() == 0) return defaultFolder(context);
        File oldDefault = context.getApplicationContext().getExternalFilesDir(Environment.DIRECTORY_DOWNLOADS);
        if (oldDefault != null && oldDefault.getAbsolutePath().equals(folder)) {
            return defaultFolder(context);
        }
        return folder;
    }

    public static void setFolder(Context context, String folder) {
        prefs(context).edit().putString(KEY_FOLDER, folder == null ? "" : folder.trim()).apply();
    }

    public static boolean isAutoOpen(Context context) {
        return prefs(context).getBoolean(KEY_AUTO_OPEN, false);
    }

    public static void setAutoOpen(Context context, boolean value) {
        prefs(context).edit().putBoolean(KEY_AUTO_OPEN, value).apply();
    }

    public static boolean isDark(Context context) {
        return prefs(context).getBoolean(KEY_DARK, false);
    }

    public static void setDark(Context context, boolean value) {
        prefs(context).edit().putBoolean(KEY_DARK, value).apply();
    }

    public static String getBaiduServer(Context context) {
        return prefs(context).getString(KEY_BAIDU_SERVER, "");
    }

    public static void setBaiduServer(Context context, String value) {
        prefs(context).edit().putString(KEY_BAIDU_SERVER, value == null ? "" : value.trim()).apply();
    }

    public static String getBaiduCard(Context context) {
        return prefs(context).getString(KEY_BAIDU_CARD, "");
    }

    public static void setBaiduCard(Context context, String value) {
        prefs(context).edit().putString(KEY_BAIDU_CARD, value == null ? "" : value.trim()).apply();
    }

    public static String getBaiduCookie(Context context) {
        return prefs(context).getString(KEY_BAIDU_COOKIE, "");
    }

    public static void setBaiduCookie(Context context, String value) {
        prefs(context).edit().putString(KEY_BAIDU_COOKIE, value == null ? "" : value.trim()).apply();
    }

    public static String getBaiduUser(Context context) {
        return prefs(context).getString(KEY_BAIDU_USER, "");
    }

    public static void setBaiduUser(Context context, String value) {
        prefs(context).edit().putString(KEY_BAIDU_USER, value == null ? "" : value.trim()).apply();
    }

    public static boolean isBaiduDelete(Context context) {
        return prefs(context).getBoolean(KEY_BAIDU_DELETE, false);
    }

    public static String getBilibiliCookie(Context context) {
        return prefs(context).getString(KEY_BILIBILI_COOKIE, "");
    }

    public static void setBilibiliCookie(Context context, String value) {
        prefs(context).edit().putString(KEY_BILIBILI_COOKIE, value == null ? "" : value.trim()).apply();
    }

    public static void setBaiduDelete(Context context, boolean value) {
        prefs(context).edit().putBoolean(KEY_BAIDU_DELETE, value).apply();
    }
}
