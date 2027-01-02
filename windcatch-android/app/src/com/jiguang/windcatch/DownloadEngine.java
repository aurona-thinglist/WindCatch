package com.jiguang.windcatch;

import android.content.Context;
import android.net.Uri;

import com.yausername.youtubedl_android.YoutubeDL;
import com.yausername.youtubedl_android.YoutubeDLRequest;
import com.yausername.youtubedl_android.YoutubeDLResponse;

import java.io.BufferedInputStream;
import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Set;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

import kotlin.Unit;
import kotlin.jvm.functions.Function3;

public final class DownloadEngine {

    public interface Listener {
        void onTasksChanged();
    }

    public static final class Task {
        public volatile String id;
        public volatile String rawText;
        public volatile String url;
        public volatile String title;
        public volatile String subtitle;
        public volatile String statusText;
        public volatile String speedText;
        public volatile String error;
        public volatile String savedPath;
        public volatile int progress = -1;
        public volatile boolean finished;
        public volatile boolean success;
        public volatile boolean cancelled;

        Task copy() {
            Task copy = new Task();
            copy.id = id;
            copy.rawText = rawText;
            copy.url = url;
            copy.title = title;
            copy.subtitle = subtitle;
            copy.statusText = statusText;
            copy.speedText = speedText;
            copy.error = error;
            copy.savedPath = savedPath;
            copy.progress = progress;
            copy.finished = finished;
            copy.success = success;
            copy.cancelled = cancelled;
            return copy;
        }
    }

    private static final class Running {
        volatile boolean cancelled;
        volatile HttpURLConnection connection;
        volatile String processId;
    }

    private static final Pattern URL_PATTERN = Pattern.compile("https?://[^\\s<>\"'，。；：！？、）】》]+", Pattern.CASE_INSENSITIVE);
    private static final Pattern MEDIA_PATTERN = Pattern.compile(
            "\\.(mp4|mkv|webm|flv|mov|avi|m4v|mp3|m4a|aac|flac|wav|ogg|opus|jpg|jpeg|png|gif|webp|bmp|zip|rar|7z|pdf)(?:$|[?#])",
            Pattern.CASE_INSENSITIVE);
    private static final String USER_AGENT = "Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 "
            + "(KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36";

    public static final DownloadEngine INSTANCE = new DownloadEngine();

    private final Object lock = new Object();
    private final Map<String, Task> tasks = new LinkedHashMap<String, Task>();
    private final Map<String, Running> running = new LinkedHashMap<String, Running>();
    private final java.util.concurrent.ExecutorService pool =
            java.util.concurrent.Executors.newFixedThreadPool(4);
    private Context appContext;
    private volatile Listener listener;
    private int sequence;
    private volatile long lastNotifyAt;

    private DownloadEngine() {
    }

    public void init(Context context) {
        if (appContext == null) appContext = context.getApplicationContext();
    }

    public void setListener(Listener listener) {
        this.listener = listener;
    }

    public List<Task> snapshot() {
        synchronized (lock) {
            List<Task> result = new ArrayList<Task>();
            for (Task task : tasks.values()) result.add(task.copy());
            return result;
        }
    }

    public int runningCount() {
        synchronized (lock) {
            int count = 0;
            for (Task task : tasks.values()) if (!task.finished) count++;
            return count;
        }
    }

    public void clearFinished() {
        synchronized (lock) {
            List<String> remove = new ArrayList<String>();
            for (Task task : tasks.values()) {
                if (task.finished) remove.add(task.id);
            }
            for (String id : remove) tasks.remove(id);
        }
        notifyChanged(true);
    }

    public void cancel(String id) {
        Running run;
        Task task;
        synchronized (lock) {
            run = running.get(id);
            task = tasks.get(id);
        }
        if (run == null) return;
        run.cancelled = true;
        HttpURLConnection connection = run.connection;
        if (connection != null) {
            try { connection.disconnect(); } catch (Throwable ignored) { }
        }
        String processId = run.processId;
        if (processId != null) {
            try { YoutubeDL.getInstance().destroyProcessById(processId); } catch (Throwable ignored) { }
        }
        if (task != null && !task.finished) {
            task.cancelled = true;
            task.success = false;
            task.finished = true;
            task.progress = 0;
            task.speedText = "";
            task.statusText = "已取消";
            task.error = null;
            notifyChanged(true);
        }
    }

    public Task start(String rawText) {
        String url = extractUrl(rawText);
        final Task task = new Task();
        synchronized (lock) {
            task.id = "task-" + (++sequence);
            task.rawText = rawText;
            task.url = url;
            task.title = url == null ? "链接解析" : titleFromUrl(url);
            task.subtitle = url == null ? "未找到链接" : url;
            task.statusText = "准备中…";
            tasks.put(task.id, task);
            if (url != null) running.put(task.id, new Running());
        }
        notifyChanged(true);
        if (url == null) {
            task.statusText = "下载失败";
            task.error = "没有找到 http(s) 链接。";
            task.finished = true;
            notifyChanged(true);
            return task.copy();
        }
        final Running run = running.get(task.id);
        pool.execute(new Runnable() {
            @Override
            public void run() {
                runTask(task, run);
            }
        });
        return task.copy();
    }

    private void runTask(Task task, Running run) {
        try {
            if (Baidu.isBaiduShareText(task.rawText)) {
                downloadBaidu(task, run);
            } else if (Xiaohongshu.isXiaohongshuUrl(task.url)) {
                downloadXiaohongshu(task, run);
            } else if (Douyin.isDouyinUrl(task.url)) {
                downloadDouyin(task, run);
            } else if (isDirect(task.url)) {
                downloadDirect(task, run);
            } else {
                downloadWithYoutubeDL(task, run);
            }
            if (run.cancelled) throw new InterruptedException("cancelled");
        } catch (Throwable error) {
            if (run.cancelled) {
                task.cancelled = true;
                task.success = false;
                task.error = null;
                task.statusText = "已取消";
                task.speedText = "";
            } else {
                task.success = false;
                task.error = cleanError(error);
                task.statusText = "下载失败";
            }
            task.finished = true;
        } finally {
            synchronized (lock) { running.remove(task.id); }
            notifyChanged(true);
        }
    }

    private void downloadBaidu(Task task, Running run) throws Exception {
        String server = Prefs.getBaiduServer(appContext);
        String card = Prefs.getBaiduCard(appContext);
        String cookie = Prefs.getBaiduCookie(appContext);
        if (server.trim().length() == 0) throw new IllegalStateException("未填写转换卡服务器地址（设置 → 百度网盘）。");
        if (card.trim().length() == 0) throw new IllegalStateException("未填写百度转换卡（设置 → 百度网盘）。");
        if (cookie.trim().length() == 0) throw new IllegalStateException("未填写百度登录 Cookie（设置 → 百度网盘）。");
        task.statusText = "正在用转换卡保存到你的网盘…";
        task.progress = -1;
        notifyChanged(true);
        Baidu.Result resolved = Baidu.resolve(task.rawText, server, card, cookie);
        if (resolved == null || (resolved.error != null && resolved.error.length() > 0)) {
            throw new IllegalStateException(resolved != null && resolved.error != null
                    ? resolved.error : "百度网盘解析失败。");
        }
        if (resolved.session == null || resolved.items == null || resolved.items.isEmpty()) {
            throw new IllegalStateException("百度网盘转换结果里没有可下载的文件。");
        }
        if (run.cancelled) throw new InterruptedException("cancelled");
        File base = new File(Prefs.getFolder(appContext));
        if (!base.exists()) base.mkdirs();
        File root = base;
        if (resolved.mode == Baidu.MODE_FOLDER) {
            root = uniqueDirectory(base, Baidu.safeFileName(resolved.folderName, "baidupan"));
        }
        if (!root.exists()) root.mkdirs();
        int count = resolved.items.size();
        task.title = resolved.mode == Baidu.MODE_FOLDER ? resolved.folderName : resolved.title;
        if (resolved.mode == Baidu.MODE_FOLDER) {
            task.subtitle = "百度网盘 · 文件夹 · " + count + " 个文件";
        } else if (resolved.mode == Baidu.MODE_BATCH) {
            task.subtitle = "百度网盘 · 多文件";
        } else {
            task.subtitle = "百度网盘";
        }
        Set<String> used = new HashSet<String>();
        List<File> outputs = new ArrayList<File>();
        for (Baidu.Item item : resolved.items) {
            String relative = resolved.mode == Baidu.MODE_SINGLE_FILE ? item.name : item.relativePath;
            relative = Baidu.safeRelativePath(relative);
            if (relative.length() == 0) relative = Baidu.safeFileName(item.name, "baidu_file");
            outputs.add(uniqueOutputPath(root, relative, used));
        }
        task.progress = 0;
        for (int i = 0; i < count; i++) {
            if (run.cancelled) throw new InterruptedException("cancelled");
            Baidu.Item item = resolved.items.get(i);
            task.statusText = count > 1 ? ("正在下载 " + (i + 1) + "/" + count) : "正在下载…";
            task.speedText = "";
            notifyChanged(true);
            String dlink = Baidu.getDlink(item, resolved.session);
            if (dlink == null || dlink.length() == 0) {
                throw new IllegalStateException("百度网盘没有返回下载地址：" + item.name
                        + "。请确认转换卡绑定的百度账号与当前登录账号一致，或稍后重试。");
            }
            downloadWithHeaders(task, run, dlink, Baidu.PAN_UA, "https://pan.baidu.com/",
                    resolved.session.cookie, outputs.get(i), i * 100 / count, 100 / count);
        }
        task.savedPath = resolved.mode == Baidu.MODE_SINGLE_FILE
                ? outputs.get(0).getAbsolutePath() : root.getAbsolutePath();
        task.progress = 100;
        task.speedText = "";
        task.statusText = "下载完成";
        task.success = true;
        task.finished = true;
        task.error = null;
        if (Prefs.isBaiduDelete(appContext)) {
            String deleteError = Baidu.deleteTargets(resolved.targetPaths, resolved.session);
            if (deleteError != null && deleteError.length() > 0) {
                task.error = "下载完成，但自动删除网盘文件失败：" + deleteError;
            }
        }
    }

    private File uniqueDirectory(File base, String name) {
        File candidate = new File(base, name);
        if (!candidate.exists()) return candidate;
        for (int i = 1; i < 10000; i++) {
            File next = new File(base, name + " (" + i + ")");
            if (!next.exists()) return next;
        }
        return new File(base, name + "-" + System.currentTimeMillis());
    }

    private File uniqueOutputPath(File root, String relative, Set<String> used) {
        String safeRelative = Baidu.safeRelativePath(relative);
        if (safeRelative.length() == 0) safeRelative = "baidu_file";
        String path = safeRelative.replace('/', File.separatorChar);
        File candidate = new File(root, path);
        String key = candidate.getAbsolutePath();
        if (!candidate.exists() && !used.contains(key)) {
            used.add(key);
            return candidate;
        }
        File parent = candidate.getParentFile();
        String name = candidate.getName();
        int dot = name.lastIndexOf('.');
        String stem = dot > 0 ? name.substring(0, dot) : name;
        String ext = dot > 0 ? name.substring(dot) : "";
        for (int i = 1; i < 10000; i++) {
            File next = new File(parent, stem + " (" + i + ")" + ext);
            String nextKey = next.getAbsolutePath();
            if (!next.exists() && !used.contains(nextKey)) {
                used.add(nextKey);
                return next;
            }
        }
        File next = new File(parent, stem + "-" + System.currentTimeMillis() + ext);
        used.add(next.getAbsolutePath());
        return next;
    }

    private void downloadXiaohongshu(Task task, Running run) throws Exception {
        task.statusText = "正在解析…";
        task.progress = -1;
        notifyChanged(true);
        Xiaohongshu.Result resolved = Xiaohongshu.resolve(task.url);
        if (resolved == null || (resolved.error != null && resolved.error.length() > 0)) {
            throw new IllegalStateException(resolved != null && resolved.error != null
                    ? resolved.error : "小红书解析失败。");
        }
        if (run.cancelled) throw new InterruptedException("cancelled");
        File folder = new File(Prefs.getFolder(appContext));
        if (!folder.exists()) folder.mkdirs();
        String title = resolved.displayTitle();
        task.title = title;
        if (resolved.videoNote) {
            if (resolved.videoUrl == null || resolved.videoUrl.length() == 0) {
                throw new IllegalStateException("小红书视频里没有可下载的地址。");
            }
            File output = uniqueFile(folder, Douyin.safeFileName(title, resolved.id) + ".mp4");
            task.subtitle = "小红书视频";
            task.statusText = "正在下载…";
            task.progress = 0;
            notifyChanged(true);
            downloadWithHeaders(task, run, resolved.videoUrl, Xiaohongshu.MOBILE_USER_AGENT,
                    "https://www.xiaohongshu.com/", output, 0, 100);
            task.savedPath = output.getAbsolutePath();
            task.progress = 100;
            task.speedText = "";
            task.statusText = "下载完成";
            task.success = true;
            task.finished = true;
            task.error = null;
            return;
        }
        downloadImagePost(task, run, folder, Douyin.safeFileName(title, resolved.id),
                resolved.imageUrls, resolved.imageExtensions, resolved.liveVideoUrls,
                Xiaohongshu.MOBILE_USER_AGENT, "https://www.xiaohongshu.com/", "小红书图文");
    }

    private void downloadDouyin(Task task, Running run) throws Exception {
        task.statusText = "正在解析…";
        task.progress = -1;
        notifyChanged(true);
        Douyin.Result resolved = Douyin.resolve(task.url);
        if (resolved == null || (resolved.error != null && resolved.error.length() > 0)) {
            throw new IllegalStateException(resolved != null && resolved.error != null
                    ? resolved.error : "抖音解析失败。");
        }
        if (run.cancelled) throw new InterruptedException("cancelled");
        File folder = new File(Prefs.getFolder(appContext));
        if (!folder.exists()) folder.mkdirs();
        String title = resolved.displayTitle();
        task.title = title;
        if (resolved.imagePost) {
            downloadImagePost(task, run, folder, Douyin.safeFileName(title, resolved.id),
                    resolved.imageUrls, resolved.imageExtensions, resolved.imageVideoUrls,
                    Douyin.MOBILE_USER_AGENT, "https://www.douyin.com/", "抖音图文");
            return;
        }
        task.subtitle = "抖音 · " + resolved.id;
        if (resolved.mediaUrl == null || resolved.mediaUrl.length() == 0) {
            throw new IllegalStateException("抖音作品里没有可下载的视频地址。");
        }
        File output = uniqueFile(folder, Douyin.safeFileName(title, resolved.id) + ".mp4");
        task.statusText = "正在下载…";
        task.progress = 0;
        Exception firstError = null;
        try {
            downloadWithHeaders(task, run, resolved.mediaUrl, Douyin.MOBILE_USER_AGENT,
                    "https://www.douyin.com/", output, 0, 100);
        } catch (Exception error) {
            firstError = error;
            if (run.cancelled) throw error;
            if (resolved.alternativeMediaUrl == null || resolved.alternativeMediaUrl.length() == 0
                    || resolved.alternativeMediaUrl.equals(resolved.mediaUrl)) {
                throw error;
            }
            try { output.delete(); } catch (Throwable ignored) { }
        }
        if (firstError != null) {
            downloadWithHeaders(task, run, resolved.alternativeMediaUrl, Douyin.MOBILE_USER_AGENT,
                    "https://www.douyin.com/", output, 0, 100);
        }
        task.savedPath = output.getAbsolutePath();
        task.progress = 100;
        task.speedText = "";
        task.statusText = "下载完成";
        task.success = true;
        task.finished = true;
        task.error = null;
    }

    private void downloadImagePost(Task task, Running run, File folder, String prefix,
                                   List<String> urls, List<String> extensions, List<String> liveByImage,
                                   String userAgent, String referer, String label) throws Exception {
        if (urls == null || urls.isEmpty()) throw new IllegalStateException("图文里没有可下载的图片。");
        int count = urls.size();
        File[] imageJobs = new File[count];
        List<String> liveUrls = new ArrayList<String>();
        List<File> stillTemps = new ArrayList<File>();
        List<File> videoTemps = new ArrayList<File>();
        List<File> liveFinals = new ArrayList<File>();

        for (int i = 0; i < count; i++) {
            String ext = extensions != null && i < extensions.size() && extensions.get(i) != null
                    ? extensions.get(i) : ".jpg";
            String live = liveByImage != null && i < liveByImage.size() ? liveByImage.get(i) : "";
            if (live != null && live.length() > 0) {
                String livePrefix = prefix.length() > 64 ? prefix.substring(0, 64).trim() : prefix;
                File finalFile = uniqueFile(folder, "MVIMG_" + livePrefix + "_"
                        + String.format(Locale.US, "%02d", i + 1) + "MP.jpg");
                File stillTemp = uniqueFile(folder, prefix + "_"
                        + String.format(Locale.US, "%02d", i + 1) + ".still.part");
                File videoTemp = uniqueFile(folder, prefix + "_"
                        + String.format(Locale.US, "%02d", i + 1) + ".live.part");
                imageJobs[i] = stillTemp;
                liveUrls.add(live);
                stillTemps.add(stillTemp);
                videoTemps.add(videoTemp);
                liveFinals.add(finalFile);
            } else {
                imageJobs[i] = uniqueFile(folder, prefix + "_"
                        + String.format(Locale.US, "%02d", i + 1) + ext);
            }
        }

        task.subtitle = label + " · " + count + " 张"
                + (liveUrls.isEmpty() ? "" : "（含 " + liveUrls.size() + " 个实况）");
        int totalJobs = count + liveUrls.size();
        int jobIndex = 0;
        try {
            for (int i = 0; i < count; i++) {
                if (run.cancelled) throw new InterruptedException("cancelled");
                task.statusText = "正在下载图片 " + (i + 1) + "/" + count;
                task.speedText = "";
                downloadWithHeaders(task, run, urls.get(i), userAgent, referer, imageJobs[i],
                        jobIndex * 100 / totalJobs, 100 / totalJobs);
                jobIndex++;
            }
            for (int i = 0; i < liveUrls.size(); i++) {
                if (run.cancelled) throw new InterruptedException("cancelled");
                task.statusText = "正在下载实况 " + (i + 1) + "/" + liveUrls.size();
                task.speedText = "";
                downloadWithHeaders(task, run, liveUrls.get(i), userAgent, referer, videoTemps.get(i),
                        jobIndex * 100 / totalJobs, 100 / totalJobs);
                jobIndex++;
            }
            if (!liveUrls.isEmpty()) task.progress = Math.min(task.progress, 99);
            for (int i = 0; i < liveUrls.size(); i++) {
                if (run.cancelled) throw new InterruptedException("cancelled");
                task.statusText = "正在合成实况 " + (i + 1) + "/" + liveUrls.size();
                task.speedText = "";
                notifyChanged(true);
                File finalFile = liveFinals.get(i);
                try {
                    MotionPhoto.combine(stillTemps.get(i), videoTemps.get(i), finalFile);
                } catch (Exception error) {
                    try { finalFile.delete(); } catch (Throwable ignored) { }
                    throw error;
                }
                MediaScan.scan(appContext, finalFile);
            }
        } finally {
            for (File file : stillTemps) {
                try { file.delete(); } catch (Throwable ignored) { }
            }
            for (File file : videoTemps) {
                try { file.delete(); } catch (Throwable ignored) { }
            }
        }

        task.savedPath = folder.getAbsolutePath();
        task.progress = 100;
        task.speedText = "";
        task.statusText = "下载完成";
        task.success = true;
        task.finished = true;
        task.error = null;
    }

    private void downloadWithHeaders(Task task, Running run, String url, String userAgent,
                                     String referer, File output, int progressBase, int progressSpan) throws Exception {
        downloadWithHeaders(task, run, url, userAgent, referer, null, output, progressBase, progressSpan);
    }

    private void downloadWithHeaders(Task task, Running run, String url, String userAgent,
                                     String referer, String cookieHeader, File output,
                                     int progressBase, int progressSpan) throws Exception {
        File parent = output.getParentFile();
        if (parent != null && !parent.exists()) parent.mkdirs();
        HttpURLConnection connection = (HttpURLConnection) new URL(url).openConnection();
        run.connection = connection;
        connection.setInstanceFollowRedirects(true);
        connection.setConnectTimeout(30000);
        connection.setReadTimeout(60000);
        connection.setRequestProperty("User-Agent", userAgent);
        if (referer != null) connection.setRequestProperty("Referer", referer);
        if (cookieHeader != null) connection.setRequestProperty("Cookie", cookieHeader);
        connection.setRequestProperty("Accept", "*/*");
        connection.setRequestProperty("Accept-Encoding", "identity");
        try {
            int code = connection.getResponseCode();
            if (code < 200 || code >= 300) {
                String detail = "";
                try {
                    InputStream errorStream = connection.getErrorStream();
                    if (errorStream != null) {
                        ByteArrayOutputStream errorOutput = new ByteArrayOutputStream();
                        byte[] errorBuffer = new byte[512];
                        int errorRead;
                        while ((errorRead = errorStream.read(errorBuffer)) >= 0
                                && errorOutput.size() < 1000) {
                            errorOutput.write(errorBuffer, 0, errorRead);
                        }
                        errorStream.close();
                        detail = new String(errorOutput.toByteArray(), "UTF-8").trim();
                        if (detail.length() > 300) detail = detail.substring(0, 300);
                    }
                } catch (Throwable ignored) { }
                throw new IllegalStateException(detail.length() == 0
                        ? "HTTP " + code : "HTTP " + code + "：" + detail);
            }
            long total = connection.getContentLengthLong();
            long downloaded = 0;
            long sampleTime = System.currentTimeMillis();
            long sampleBytes = 0;
            task.progress = progressBase;
            try (InputStream input = new BufferedInputStream(connection.getInputStream());
                 FileOutputStream file = new FileOutputStream(output)) {
                byte[] buffer = new byte[65536];
                int read;
                while ((read = input.read(buffer)) != -1) {
                    if (run.cancelled) throw new InterruptedException("cancelled");
                    file.write(buffer, 0, read);
                    downloaded += read;
                    long now = System.currentTimeMillis();
                    if (now - sampleTime >= 500) {
                        long elapsed = Math.max(1, now - sampleTime);
                        long delta = downloaded - sampleBytes;
                        task.speedText = formatSpeed(delta * 1000.0 / elapsed);
                        sampleBytes = downloaded;
                        sampleTime = now;
                    }
                    if (total > 0) {
                        int percent = progressBase + (int) Math.min(progressSpan, downloaded * progressSpan / total);
                        if (percent != task.progress) {
                            task.progress = percent;
                            notifyChanged(false);
                        }
                    }
                    if (run.cancelled) throw new InterruptedException("cancelled");
                }
            } catch (Exception error) {
                try { output.delete(); } catch (Throwable ignored) { }
                throw error;
            }
            if (run.cancelled) throw new InterruptedException("cancelled");
            MediaScan.scan(appContext, output);
            task.progress = progressBase + progressSpan;
            task.speedText = "";
            notifyChanged(false);
        } finally {
            try { connection.disconnect(); } catch (Throwable ignored) { }
            run.connection = null;
        }
    }

    private void downloadDirect(Task task, Running run) throws Exception {
        task.statusText = "正在下载…";
        task.progress = -1;
        notifyChanged(true);
        HttpURLConnection connection = (HttpURLConnection) new URL(task.url).openConnection();
        run.connection = connection;
        connection.setInstanceFollowRedirects(true);
        connection.setConnectTimeout(30000);
        connection.setReadTimeout(60000);
        connection.setRequestProperty("User-Agent", USER_AGENT);
        connection.setRequestProperty("Accept", "*/*");
        connection.setRequestProperty("Accept-Encoding", "identity");
        int code = connection.getResponseCode();
        if (code < 200 || code >= 300) {
            throw new IllegalStateException("HTTP " + code);
        }
        String fileName = filenameFromHeaders(connection);
        if (fileName == null) fileName = fileNameFromUrl(task.url);
        File folder = new File(Prefs.getFolder(appContext));
        if (!folder.exists()) folder.mkdirs();
        File output = uniqueFile(folder, fileName);
        long total = connection.getContentLengthLong();
        task.title = output.getName();
        task.subtitle = task.url;
        task.progress = total > 0 ? 0 : -1;
        notifyChanged(true);
        File partial = output;
        long downloaded = 0;
        long sampleTime = System.currentTimeMillis();
        long sampleBytes = 0;
        try (InputStream input = new BufferedInputStream(connection.getInputStream());
             FileOutputStream file = new FileOutputStream(output)) {
            byte[] buffer = new byte[65536];
            int read;
            while ((read = input.read(buffer)) != -1) {
                if (run.cancelled) throw new InterruptedException("cancelled");
                file.write(buffer, 0, read);
                downloaded += read;
                long now = System.currentTimeMillis();
                if (now - sampleTime >= 500) {
                    long elapsed = Math.max(1, now - sampleTime);
                    long delta = downloaded - sampleBytes;
                    task.speedText = formatSpeed(delta * 1000.0 / elapsed);
                    sampleBytes = downloaded;
                    sampleTime = now;
                }
                if (total > 0) {
                    int percent = (int) Math.min(100, downloaded * 100 / total);
                    if (percent != task.progress) {
                        task.progress = percent;
                        notifyChanged(false);
                    }
                } else {
                    task.statusText = "正在下载  " + formatBytes(downloaded);
                    notifyChanged(false);
                }
            }
        } catch (Exception error) {
            try { output.delete(); } catch (Throwable ignored) { }
            throw error;
        } finally {
            try { connection.disconnect(); } catch (Throwable ignored) { }
            run.connection = null;
        }
        if (run.cancelled) {
            try { output.delete(); } catch (Throwable ignored) { }
            throw new InterruptedException("cancelled");
        }
        MediaScan.scan(appContext, output);
        task.savedPath = output.getAbsolutePath();
        task.progress = 100;
        task.speedText = "";
        task.statusText = "下载完成";
        task.success = true;
        task.finished = true;
        task.error = null;
    }

    private void downloadWithYoutubeDL(final Task task, Running run) throws Exception {
        if (!WindCatchApp.isLibraryReady()) {
            String error = WindCatchApp.getLibraryError();
            throw new IllegalStateException(error == null ? "下载组件尚未初始化。" : "下载组件初始化失败：" + error);
        }
        task.statusText = "正在解析…";
        task.progress = -1;
        notifyChanged(true);
        File folder = new File(Prefs.getFolder(appContext));
        if (!folder.exists()) folder.mkdirs();
        final long scanSince = System.currentTimeMillis() - 3000L;
        if (ShortLinks.isBilibiliUrl(task.url)) {
            String resolved = ShortLinks.resolveBilibili(task.url);
            if (resolved != null && resolved.length() > 0 && !resolved.equals(task.url)) {
                task.url = resolved;
                task.subtitle = resolved;
                task.title = titleFromUrl(resolved);
                notifyChanged(true);
            }
        }
        YoutubeDLRequest request = new YoutubeDLRequest(task.url);
        request.addOption("--no-playlist");
        request.addOption("--newline");
        request.addOption("-o", new File(folder, "%(title)s.%(ext)s").getAbsolutePath());
        if (ShortLinks.isBilibiliUrl(task.url)) {
            request.addOption("--format", "bestvideo+bestaudio/best");
            String biliCookie = Prefs.getBilibiliCookie(appContext);
            if (biliCookie.length() > 0) {
                File cookieFile = writeBilibiliCookieFile(biliCookie);
                request.addOption("--cookies", cookieFile.getAbsolutePath());
            }
        }
        final String[] savedPath = new String[1];
        Function3<Float, Long, String, Unit> callback = new Function3<Float, Long, String, Unit>() {
            @Override
            public Unit invoke(Float progress, Long eta, String line) {
                if (line == null) return Unit.INSTANCE;
                if (line.startsWith("[download] Destination: ")) {
                    String target = line.substring("[download] Destination: ".length()).trim();
                    savedPath[0] = target;
                    File targetFile = new File(target);
                    if (targetFile.getName().length() > 0) task.title = targetFile.getName();
                    task.subtitle = task.url;
                } else if (line.contains("[Merger] Merging formats into \"")) {
                    int first = line.indexOf('"');
                    int last = line.lastIndexOf('"');
                    if (first >= 0 && last > first) {
                        savedPath[0] = line.substring(first + 1, last);
                        task.title = new File(savedPath[0]).getName();
                    }
                }
                if (progress != null) {
                    int value = (int) Math.max(0, Math.min(100, progress));
                    if (value != task.progress) {
                        task.progress = value;
                        task.statusText = "正在下载 " + value + "%";
                    }
                }
                String speed = parseSpeed(line);
                if (speed != null) task.speedText = speed;
                notifyChanged(false);
                return Unit.INSTANCE;
            }
        };
        run.processId = task.id;
        try {
            YoutubeDLResponse response = YoutubeDL.getInstance().execute(request, task.id, callback);
            if (run.cancelled) throw new InterruptedException("cancelled");
            if (response == null) throw new IllegalStateException("yt-dlp 没有返回结果。");
        } catch (YoutubeDL.CanceledException error) {
            throw new InterruptedException("cancelled");
        } finally {
            run.processId = null;
        }
        task.progress = 100;
        task.speedText = "";
        task.statusText = "下载完成";
        task.success = true;
        task.finished = true;
        task.savedPath = savedPath[0] == null ? folder.getAbsolutePath() : savedPath[0];
        task.error = null;
        if (savedPath[0] != null) MediaScan.scan(appContext, new File(savedPath[0]));
        MediaScan.scanNewFiles(appContext, folder, scanSince);
    }

    private File writeBilibiliCookieFile(String cookie) throws IOException {
        File file = new File(appContext.getCacheDir(), "bilibili.cookies.txt");
        StringBuilder builder = new StringBuilder("# Netscape HTTP Cookie File\n");
        for (String part : cookie.split(";")) {
            String piece = part.trim();
            if (piece.length() == 0) continue;
            int eq = piece.indexOf('=');
            if (eq <= 0) continue;
            String name = piece.substring(0, eq).trim();
            String value = piece.substring(eq + 1).trim();
            if (name.length() == 0) continue;
            builder.append(".bilibili.com\tTRUE\t/\tTRUE\t2147483647\t")
                    .append(name).append('\t').append(value).append('\n');
        }
        FileOutputStream out = new FileOutputStream(file);
        try {
            out.write(builder.toString().getBytes("UTF-8"));
        } finally {
            out.close();
        }
        return file;
    }

    private static boolean isDirect(String url) {
        return MEDIA_PATTERN.matcher(url).find();
    }

    public static String extractUrl(String text) {
        if (text == null) return null;
        Matcher matcher = URL_PATTERN.matcher(text);
        if (!matcher.find()) return null;
        String url = matcher.group();
        while (url.length() > 0) {
            char last = url.charAt(url.length() - 1);
            if (last == '.' || last == ',' || last == ';' || last == ':' || last == '!' || last == '?'
                    || last == ')' || last == ']' || last == '}' || last == '。' || last == '，'
                    || last == '；' || last == '：' || last == '！' || last == '？') {
                url = url.substring(0, url.length() - 1);
            } else {
                break;
            }
        }
        return url.length() == 0 ? null : url;
    }

    private static String titleFromUrl(String url) {
        try {
            String last = Uri.parse(url).getLastPathSegment();
            if (last != null && last.length() > 0) return last;
            String host = Uri.parse(url).getHost();
            if (host != null) return host;
        } catch (Throwable ignored) { }
        return "网页下载";
    }

    private static String filenameFromHeaders(HttpURLConnection connection) {
        String disposition = connection.getHeaderField("Content-Disposition");
        if (disposition == null) return null;
        Matcher star = Pattern.compile("filename\\*=UTF-8''([^;]+)", Pattern.CASE_INSENSITIVE).matcher(disposition);
        if (star.find()) return safeFileName(decodeUrl(star.group(1)));
        Matcher plain = Pattern.compile("filename=\"?([^\";]+)\"?").matcher(disposition);
        if (plain.find()) return safeFileName(decodeUrl(plain.group(1)));
        return null;
    }

    private static String fileNameFromUrl(String url) {
        try {
            String last = Uri.parse(url).getLastPathSegment();
            if (last != null && last.length() > 0) return safeFileName(decodeUrl(last));
        } catch (Throwable ignored) { }
        return "download.bin";
    }

    private static String decodeUrl(String value) {
        try { return java.net.URLDecoder.decode(value, "UTF-8"); } catch (Throwable ignored) { return value; }
    }

    private static String safeFileName(String name) {
        if (name == null) return "download.bin";
        String safe = name.replaceAll("[\\\\/:*?\"<>|\\r\\n]", "_").trim();
        while (safe.endsWith(".")) safe = safe.substring(0, safe.length() - 1);
        if (safe.length() == 0) safe = "download.bin";
        if (safe.length() > 150) {
            int dot = safe.lastIndexOf('.');
            if (dot > 20 && safe.length() - dot < 12) {
                safe = safe.substring(0, 140) + safe.substring(dot);
            } else {
                safe = safe.substring(0, 150);
            }
        }
        return safe;
    }

    private static File uniqueFile(File folder, String name) {
        File file = new File(folder, name);
        if (!file.exists()) return file;
        int dot = name.lastIndexOf('.');
        String stem = dot > 0 ? name.substring(0, dot) : name;
        String ext = dot > 0 ? name.substring(dot) : "";
        for (int i = 1; i < 10000; i++) {
            File candidate = new File(folder, stem + " (" + i + ")" + ext);
            if (!candidate.exists()) return candidate;
        }
        return new File(folder, stem + "-" + System.currentTimeMillis() + ext);
    }

    private static String parseSpeed(String line) {
        Matcher matcher = Pattern.compile("([0-9]+(?:\\.[0-9]+)?)\\s*([KMGT]?i?B/s)", Pattern.CASE_INSENSITIVE).matcher(line);
        if (matcher.find()) return matcher.group(1) + " " + matcher.group(2);
        return null;
    }

    private static String formatSpeed(double bytesPerSecond) {
        if (bytesPerSecond <= 0) return "";
        if (bytesPerSecond < 1024) return Math.round(bytesPerSecond) + " B/s";
        if (bytesPerSecond < 1024 * 1024) return String.format("%.1f KB/s", bytesPerSecond / 1024.0);
        return String.format("%.1f MB/s", bytesPerSecond / (1024.0 * 1024.0));
    }

    private static String formatBytes(long bytes) {
        if (bytes < 1024) return bytes + " B";
        if (bytes < 1024 * 1024) return String.format("%.1f KB", bytes / 1024.0);
        if (bytes < 1024L * 1024L * 1024L) return String.format("%.1f MB", bytes / (1024.0 * 1024.0));
        return String.format("%.2f GB", bytes / (1024.0 * 1024.0 * 1024.0));
    }

    private static String cleanError(Throwable error) {
        String message = error.getMessage();
        if (message == null || message.trim().length() == 0) message = error.getClass().getSimpleName();
        message = message.replace("\r", " ").replace("\n", " ");
        int errorIndex = message.lastIndexOf("ERROR:");
        if (errorIndex >= 0) message = message.substring(errorIndex + 6).trim();
        int advice = message.indexOf("If you believe this is an error");
        if (advice > 0) message = message.substring(0, advice).trim();
        advice = message.indexOf("Confirm you are on the latest version");
        if (advice > 0) message = message.substring(0, advice).trim();
        if (message.length() > 500) message = message.substring(message.length() - 500);
        return message;
    }

    private void notifyChanged(boolean force) {
        long now = System.currentTimeMillis();
        if (!force && now - lastNotifyAt < 150) return;
        lastNotifyAt = now;
        Listener current = listener;
        if (current != null) current.onTasksChanged();
    }
}
