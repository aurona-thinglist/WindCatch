package com.jiguang.windcatch;

import android.Manifest;
import android.app.Activity;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.net.Uri;
import android.os.Build;
import android.os.Environment;
import android.provider.Settings;

import java.io.File;

public final class StorageAccess {

    public static final int REQUEST_CODE = 9001;

    private StorageAccess() {
    }

    public static boolean hasAccess(Context context) {
        if (Build.VERSION.SDK_INT >= 30) return Environment.isExternalStorageManager();
        if (Build.VERSION.SDK_INT >= 23) {
            return context.checkSelfPermission(Manifest.permission.WRITE_EXTERNAL_STORAGE)
                    == PackageManager.PERMISSION_GRANTED;
        }
        return true;
    }

    public static boolean requiresAccess(Context context, String folder) {
        if (folder == null || folder.trim().length() == 0) return false;
        String path = new File(folder).getAbsolutePath();
        String files = context.getFilesDir().getAbsolutePath();
        File external = context.getExternalFilesDir(null);
        String externalFiles = external == null ? null : external.getAbsolutePath();
        if (path.equals(files) || path.startsWith(files + File.separator)) return false;
        if (externalFiles != null && (path.equals(externalFiles)
                || path.startsWith(externalFiles + File.separator))) return false;
        String root = Environment.getExternalStorageDirectory().getAbsolutePath();
        return path.equals(root) || path.startsWith(root + File.separator);
    }

    public static void requestAccess(Activity activity) {
        if (Build.VERSION.SDK_INT >= 30) {
            try {
                Intent intent = new Intent(Settings.ACTION_MANAGE_APP_ALL_FILES_ACCESS_PERMISSION);
                intent.setData(Uri.parse("package:" + activity.getPackageName()));
                activity.startActivity(intent);
                return;
            } catch (Throwable ignored) { }
            try {
                activity.startActivity(new Intent(Settings.ACTION_MANAGE_ALL_FILES_ACCESS_PERMISSION));
                return;
            } catch (Throwable ignored) { }
        }
        if (Build.VERSION.SDK_INT >= 23) {
            activity.requestPermissions(new String[] { Manifest.permission.WRITE_EXTERNAL_STORAGE }, REQUEST_CODE);
        }
    }

    public static String storageRoot() {
        return Environment.getExternalStorageDirectory().getAbsolutePath();
    }
}
