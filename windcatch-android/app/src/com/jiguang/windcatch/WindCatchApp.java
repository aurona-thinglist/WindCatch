package com.jiguang.windcatch;

import android.app.Application;

import com.yausername.ffmpeg.FFmpeg;
import com.yausername.youtubedl_android.YoutubeDL;

public class WindCatchApp extends Application {

    private static volatile boolean libraryReady;
    private static volatile String libraryError;

    public static boolean isLibraryReady() {
        return libraryReady;
    }

    public static String getLibraryError() {
        return libraryError;
    }

    @Override
    public void onCreate() {
        super.onCreate();
        DownloadEngine.INSTANCE.init(this);
        Thread initThread = new Thread(new Runnable() {
            @Override
            public void run() {
                try {
                    YoutubeDL.getInstance().init(getApplicationContext());
                    FFmpeg.getInstance().init(getApplicationContext());
                    libraryReady = true;
                } catch (Throwable error) {
                    libraryError = error.getClass().getSimpleName() + ": " + String.valueOf(error.getMessage());
                }
            }
        }, "windcatch-lib-init");
        initThread.start();
    }
}
