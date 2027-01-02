package com.jiguang.windcatch;

import android.content.Context;
import android.media.MediaScannerConnection;

import java.io.File;

/**
 * Files written with FileOutputStream are not automatically indexed by
 * MediaStore. The gallery only reads MediaStore, so each finished media file
 * must be announced with the platform media scanner.
 */
public final class MediaScan {

    private MediaScan() {
    }

    public static void scan(Context context, File file) {
        if (context == null || file == null || !file.exists() || !file.isFile()) return;
        String name = file.getName().toLowerCase(java.util.Locale.US);
        if (name.endsWith(".part") || name.endsWith(".ytdl")
                || name.endsWith(".temp") || name.endsWith(".tmp")) return;
        try {
            MediaScannerConnection.scanFile(context.getApplicationContext(),
                    new String[] { file.getAbsolutePath() }, null, null);
        } catch (Throwable ignored) { }
    }

    public static void scanNewFiles(Context context, File dir, long since) {
        if (context == null || dir == null || !dir.exists()) return;
        if (dir.isFile()) {
            if (dir.lastModified() >= since) scan(context, dir);
            return;
        }
        File[] files = dir.listFiles();
        if (files == null) return;
        for (File file : files) {
            if (file.isFile() && file.lastModified() >= since) scan(context, file);
        }
    }
}
