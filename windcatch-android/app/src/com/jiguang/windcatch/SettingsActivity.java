package com.jiguang.windcatch;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.DialogInterface;
import android.content.Intent;
import android.content.res.ColorStateList;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.Color;
import android.net.Uri;
import android.os.Bundle;
import android.os.Environment;
import android.provider.DocumentsContract;
import android.text.InputType;
import android.view.View;
import android.view.ViewGroup;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.EditText;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import android.widget.Toast;

import com.google.zxing.BarcodeFormat;
import com.google.zxing.EncodeHintType;
import com.google.zxing.common.BitMatrix;
import com.google.zxing.qrcode.QRCodeWriter;

import java.io.File;
import java.util.HashMap;
import java.util.Map;
import java.util.concurrent.atomic.AtomicBoolean;

public class SettingsActivity extends Activity {

    private static final int REQUEST_FOLDER = 9201;
    private static final int REQUEST_BAIDU_AUTH = 9202;

    private EditText folderBox;
    private CheckBox autoOpenBox;
    private EditText serverBox;
    private EditText cardBox;
    private EditText cookieBox;
    private EditText bilibiliCookieBox;
    private TextView baiduAccount;
    private CheckBox deleteAfterBox;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        Ui.applyWindow(this);
        ScrollView scroll = new ScrollView(this);
        scroll.setBackgroundColor(Ui.background(this));
        scroll.setFillViewport(true);
        LinearLayout root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        int pad = Ui.dp(this, 22);
        root.setPadding(pad, Ui.dp(this, 18), pad, Ui.dp(this, 28));
        scroll.addView(root);

        LinearLayout header = new LinearLayout(this);
        header.setOrientation(LinearLayout.HORIZONTAL);
        Button back = Ui.button(this, "返回", false);
        header.addView(back, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT));
        TextView title = Ui.textView(this, 22, Ui.text(this), true);
        title.setText("设置");
        title.setPadding(Ui.dp(this, 14), Ui.dp(this, 6), 0, 0);
        header.addView(title, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT));
        root.addView(header);

        root.addView(section("通用"));
        root.addView(label("默认下载目录"));
        folderBox = field(Prefs.getFolder(this), false);
        root.addView(folderBox);
        LinearLayout folderButtons = new LinearLayout(this);
        folderButtons.setOrientation(LinearLayout.HORIZONTAL);
        LinearLayout.LayoutParams folderRowParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, Ui.dp(this, 42));
        folderRowParams.topMargin = Ui.dp(this, 4);
        root.addView(folderButtons, folderRowParams);
        Button browseFolder = Ui.button(this, "浏览内置存储文件夹", false);
        browseFolder.setTextSize(12);
        browseFolder.setPadding(Ui.dp(this, 6), 0, Ui.dp(this, 6), 0);
        LinearLayout.LayoutParams browseParams = new LinearLayout.LayoutParams(
                0, ViewGroup.LayoutParams.MATCH_PARENT, 1f);
        folderButtons.addView(browseFolder, browseParams);
        Button resetFolder = Ui.button(this, "恢复系统 Downloads 目录", false);
        resetFolder.setTextSize(12);
        resetFolder.setPadding(Ui.dp(this, 6), 0, Ui.dp(this, 6), 0);
        LinearLayout.LayoutParams resetParams = new LinearLayout.LayoutParams(
                0, ViewGroup.LayoutParams.MATCH_PARENT, 1f);
        resetParams.leftMargin = Ui.dp(this, 8);
        folderButtons.addView(resetFolder, resetParams);
        autoOpenBox = check("下载完成后自动打开文件夹", Prefs.isAutoOpen(this));
        root.addView(autoOpenBox);

        root.addView(section("哔哩哔哩"));
        Button biliQrLogin = Ui.button(this, "扫码登录哔哩哔哩", false);
        root.addView(biliQrLogin, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, Ui.dp(this, 42)));
        biliQrLogin.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { showBilibiliQrLogin(); }
        });
        root.addView(label("哔哩哔哩 Cookie（扫码后自动填入，也可手动粘贴；不填最高 480P）"));
        bilibiliCookieBox = field(Prefs.getBilibiliCookie(this), true);
        bilibiliCookieBox.setHint("SESSDATA=...; bili_jct=...; DedeUserID=...");
        root.addView(bilibiliCookieBox);
        TextView bilibiliHint = Ui.textView(this, 12, Ui.muted(this), false);
        bilibiliHint.setText("B 站 1080P 以上必须登录 Cookie，4K/高码率需要会员。登录网页版后从浏览器复制整段 Cookie；只在本机交给 yt-dlp 使用。");
        bilibiliHint.setPadding(0, Ui.dp(this, 6), 0, 0);
        root.addView(bilibiliHint);

        root.addView(section("百度网盘"));
        root.addView(label("转换卡服务器地址"));
        serverBox = field(Prefs.getBaiduServer(this), false);
        serverBox.setHint("留空则不启用百度网盘下载");
        root.addView(serverBox);
        root.addView(label("转换卡"));
        cardBox = field(Prefs.getBaiduCard(this), false);
        root.addView(cardBox);
        Button qrLogin = Ui.button(this, "去授权百度网盘", false);
        root.addView(qrLogin, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, Ui.dp(this, 42)));
        baiduAccount = Ui.textView(this, 12, Ui.muted(this), false);
        baiduAccount.setPadding(0, Ui.dp(this, 6), 0, 0);
        root.addView(baiduAccount);
        root.addView(label("或手动填写百度登录 Cookie（需含 BDUSS、STOKEN）"));
        cookieBox = field(Prefs.getBaiduCookie(this), true);
        cookieBox.setHint("BDUSS=...; STOKEN=...");
        root.addView(cookieBox);
        deleteAfterBox = check("下载完成后自动从网盘删除文件/文件夹", Prefs.isBaiduDelete(this));
        root.addView(deleteAfterBox);

        Button save = Ui.button(this, "保存", true);
        LinearLayout.LayoutParams saveParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, Ui.dp(this, 46));
        saveParams.topMargin = Ui.dp(this, 22);
        root.addView(save, saveParams);

        back.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { finish(); }
        });
        resetFolder.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                folderBox.setText(Prefs.defaultFolder(SettingsActivity.this));
            }
        });
        browseFolder.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                openSystemFolderPicker();
            }
        });
        qrLogin.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                startBaiduAuth();
            }
        });
        save.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { saveSettings(); }
        });

        setContentView(scroll);
        String savedUser = Prefs.getBaiduUser(this);
        baiduAccount.setText(savedUser.length() > 0 ? "当前账号：" + savedUser : "当前账号：未验证");
        refreshBaiduAccount(Prefs.getBaiduCookie(this));
    }

    private void refreshBaiduAccount(final String cookie) {
        if (cookie == null || cookie.trim().length() == 0) {
            baiduAccount.setText("当前账号：未登录");
            return;
        }
        baiduAccount.setText("当前账号：验证中…");
        new Thread(new Runnable() {
            @Override
            public void run() {
                try {
                    final Baidu.Session session = Baidu.parseSession(cookie);
                    final String name = session.username == null ? "" : session.username;
                    runOnUiThread(new Runnable() {
                        @Override
                        public void run() {
                            if (name.length() > 0) {
                                Prefs.setBaiduUser(SettingsActivity.this, name);
                                baiduAccount.setText("当前账号：" + name + "（Cookie 已验证）");
                            } else {
                                baiduAccount.setText("当前账号：已登录（Cookie 已验证）");
                            }
                        }
                    });
                } catch (final Throwable error) {
                    runOnUiThread(new Runnable() {
                        @Override
                        public void run() {
                            baiduAccount.setText("当前账号：Cookie 无效或已过期，请重新授权");
                        }
                    });
                }
            }
        }).start();
    }

    private TextView section(String text) {
        TextView view = Ui.textView(this, 16, Ui.text(this), true);
        view.setText(text);
        view.setPadding(0, Ui.dp(this, 22), 0, Ui.dp(this, 6));
        return view;
    }

    private TextView label(String text) {
        TextView view = Ui.textView(this, 13, Ui.muted(this), false);
        view.setText(text);
        view.setPadding(0, Ui.dp(this, 10), 0, Ui.dp(this, 4));
        return view;
    }

    private EditText field(String value, boolean multiline) {
        EditText edit = new EditText(this);
        edit.setTextSize(14);
        edit.setTextColor(Ui.text(this));
        edit.setHintTextColor(Ui.muted(this));
        edit.setBackground(Ui.rounded(Ui.field(this), Ui.line(this), Ui.dp(this, 10), Ui.dp(this, 1)));
        int p = Ui.dp(this, 12);
        edit.setPadding(p, p, p, p);
        edit.setText(value == null ? "" : value);
        if (multiline) {
            edit.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_MULTI_LINE);
            edit.setMinLines(3);
            edit.setGravity(android.view.Gravity.TOP);
        } else {
            edit.setSingleLine(true);
        }
        return edit;
    }

    private CheckBox check(String label, boolean checked) {
        CheckBox box = new CheckBox(this);
        box.setText(label);
        box.setTextSize(14);
        box.setTextColor(Ui.text(this));
        int[][] states = new int[][] { { android.R.attr.state_checked }, {} };
        box.setButtonTintList(new ColorStateList(states, new int[] { Ui.accent(), Ui.muted(this) }));
        box.setChecked(checked);
        box.setPadding(0, Ui.dp(this, 8), 0, Ui.dp(this, 8));
        return box;
    }

    private void startBaiduAuth() {
        if (!isPackageInstalled("com.baidu.netdisk") && !isPackageInstalled("com.baidu.searchbox")) {
            Toast.makeText(this, "未检测到百度网盘，改用二维码登录。", Toast.LENGTH_LONG).show();
            showQrLogin();
            return;
        }
        startActivityForResult(new Intent(this, BaiduAuthActivity.class), REQUEST_BAIDU_AUTH);
    }

    private boolean isPackageInstalled(String packageName) {
        try {
            getPackageManager().getPackageInfo(packageName, 0);
            return true;
        } catch (Throwable ignored) {
            return false;
        }
    }

    private void showQrLogin() {
        LinearLayout content = new LinearLayout(this);
        content.setOrientation(LinearLayout.VERTICAL);
        int pad = Ui.dp(this, 20);
        content.setPadding(pad, pad, pad, Ui.dp(this, 8));
        final ImageView image = new ImageView(this);
        image.setAdjustViewBounds(true);
        image.setScaleType(ImageView.ScaleType.FIT_CENTER);
        image.setBackgroundColor(0xFFFFFFFF);
        content.addView(image, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, Ui.dp(this, 260)));
        final TextView status = Ui.textView(this, 13, Ui.muted(this), false);
        status.setGravity(android.view.Gravity.CENTER);
        status.setText("正在获取二维码…");
        status.setPadding(0, Ui.dp(this, 12), 0, 0);
        content.addView(status);

        final AlertDialog dialog = Ui.dialogBuilder(this)
                .setTitle("登录百度网盘")
                .setView(content)
                .setNegativeButton("取消", null)
                .setCancelable(true)
                .create();
        final AtomicBoolean cancelled = new AtomicBoolean(false);
        dialog.setOnCancelListener(new DialogInterface.OnCancelListener() {
            @Override
            public void onCancel(DialogInterface d) { cancelled.set(true); }
        });
        dialog.setOnDismissListener(new DialogInterface.OnDismissListener() {
            @Override
            public void onDismiss(DialogInterface d) { cancelled.set(true); }
        });
        dialog.show();

        new Thread(new Runnable() {
            @Override
            public void run() {
                try {
                    final Baidu.QrInfo qr = Baidu.requestQrLogin();
                    if (qr.error != null && qr.error.length() > 0) {
                        setQrStatus(status, "获取二维码失败：" + qr.error);
                        return;
                    }
                    final Bitmap bitmap;
                    try {
                        byte[] bytes = Baidu.downloadQrImage(qr.imageUrl);
                        bitmap = BitmapFactory.decodeByteArray(bytes, 0, bytes.length);
                    } catch (Throwable error) {
                        setQrStatus(status, "下载二维码图片失败：" + error.getMessage());
                        return;
                    }
                    if (bitmap == null) {
                        setQrStatus(status, "二维码图片无法识别。");
                        return;
                    }
                    runOnUiThread(new Runnable() {
                        @Override
                        public void run() {
                            if (cancelled.get()) return;
                            image.setImageBitmap(bitmap);
                            status.setText("请用百度网盘扫描二维码");
                        }
                    });
                    long deadline = System.currentTimeMillis() + 4L * 60L * 1000L;
                    boolean scanned = false;
                    while (System.currentTimeMillis() < deadline) {
                        if (cancelled.get()) return;
                        Baidu.QrPoll poll = Baidu.pollQrLogin(qr.sign);
                        if (poll.error == null && poll.scanned && !scanned) {
                            scanned = true;
                            setQrStatus(status, "已扫码，请在手机上确认登录");
                        }
                        if (poll.token != null && poll.token.length() > 0) {
                            setQrStatus(status, "已扫码，正在完成登录…");
                            final Baidu.QrLoginResult login = Baidu.completeQrLogin(poll.token);
                            if (login.error != null && login.error.length() > 0) {
                                setQrStatus(status, "登录失败：" + login.error);
                                return;
                            }
                            final String cookie = "BDUSS=" + login.bduss + "; STOKEN=" + login.stoken;
                            runOnUiThread(new Runnable() {
                                @Override
                                public void run() {
                                    if (cancelled.get()) return;
                                    cookieBox.setText(cookie);
                                    Prefs.setBaiduCookie(SettingsActivity.this, cookie);
                                    Toast.makeText(SettingsActivity.this, "百度登录成功，Cookie 已保存", Toast.LENGTH_LONG).show();
                                    dialog.dismiss();
                                }
                            });
                            return;
                        }
                        try { Thread.sleep(1500); } catch (InterruptedException interrupted) { return; }
                    }
                    setQrStatus(status, "二维码已过期，请关闭后重新打开扫码登录。");
                } catch (Throwable error) {
                    setQrStatus(status, "登录失败：" + error.getMessage());
                }
            }
        }).start();
    }

    private void showBilibiliQrLogin() {
        LinearLayout content = new LinearLayout(this);
        content.setOrientation(LinearLayout.VERTICAL);
        int pad = Ui.dp(this, 20);
        content.setPadding(pad, pad, pad, Ui.dp(this, 8));
        final ImageView image = new ImageView(this);
        image.setAdjustViewBounds(true);
        image.setScaleType(ImageView.ScaleType.FIT_CENTER);
        image.setBackgroundColor(0xFFFFFFFF);
        content.addView(image, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, Ui.dp(this, 260)));
        final TextView status = Ui.textView(this, 13, Ui.muted(this), false);
        status.setGravity(android.view.Gravity.CENTER);
        status.setText("正在获取二维码…");
        status.setPadding(0, Ui.dp(this, 12), 0, 0);
        content.addView(status);
        TextView hint = Ui.textView(this, 12, Ui.muted(this), false);
        hint.setText("用另一台设备的哔哩哔哩 App 扫一扫；同一台手机不能扫自己屏幕。登录成功后 Cookie 会自动保存。");
        hint.setPadding(0, Ui.dp(this, 6), 0, 0);
        content.addView(hint);

        final AlertDialog dialog = Ui.dialogBuilder(this)
                .setTitle("哔哩哔哩扫码登录")
                .setView(content)
                .setNegativeButton("取消", null)
                .setCancelable(true)
                .create();
        final AtomicBoolean cancelled = new AtomicBoolean(false);
        dialog.setOnCancelListener(new DialogInterface.OnCancelListener() {
            @Override
            public void onCancel(DialogInterface d) { cancelled.set(true); }
        });
        dialog.setOnDismissListener(new DialogInterface.OnDismissListener() {
            @Override
            public void onDismiss(DialogInterface d) { cancelled.set(true); }
        });
        dialog.show();

        new Thread(new Runnable() {
            @Override
            public void run() {
                try {
                    final BilibiliAuth.QrInfo qr = BilibiliAuth.requestQrLogin();
                    if (qr.error != null && qr.error.length() > 0) {
                        setQrStatus(status, "获取二维码失败：" + qr.error);
                        return;
                    }
                    final Bitmap bitmap;
                    try {
                        bitmap = createQrBitmap(qr.url, 640);
                    } catch (Throwable error) {
                        setQrStatus(status, "生成二维码失败：" + error.getMessage());
                        return;
                    }
                    if (bitmap == null) {
                        setQrStatus(status, "生成二维码失败。");
                        return;
                    }
                    runOnUiThread(new Runnable() {
                        @Override
                        public void run() {
                            if (cancelled.get()) return;
                            image.setImageBitmap(bitmap);
                            status.setText("请用哔哩哔哩 App 扫码");
                        }
                    });
                    long deadline = System.currentTimeMillis() + 3L * 60L * 1000L;
                    boolean scanned = false;
                    while (System.currentTimeMillis() < deadline) {
                        if (cancelled.get()) return;
                        BilibiliAuth.PollResult poll = BilibiliAuth.pollQrLogin(qr.key);
                        if (poll.error != null && poll.error.length() > 0) {
                            setQrStatus(status, "登录失败：" + poll.error);
                            return;
                        }
                        if (poll.scanned && !scanned) {
                            scanned = true;
                            setQrStatus(status, "已扫码，请在手机上确认登录");
                        }
                        if (poll.expired) {
                            setQrStatus(status, "二维码已过期，请关闭后重新打开扫码登录。");
                            return;
                        }
                        if (poll.cookie != null && poll.cookie.length() > 0) {
                            final String cookie = poll.cookie;
                            final String username = poll.username;
                            runOnUiThread(new Runnable() {
                                @Override
                                public void run() {
                                    if (cancelled.get()) return;
                                    bilibiliCookieBox.setText(cookie);
                                    Prefs.setBilibiliCookie(SettingsActivity.this, cookie);
                                    if (username != null && username.length() > 0) {
                                        Toast.makeText(SettingsActivity.this,
                                                "哔哩哔哩登录成功：" + username, Toast.LENGTH_LONG).show();
                                    } else {
                                        Toast.makeText(SettingsActivity.this,
                                                "哔哩哔哩登录成功，Cookie 已保存", Toast.LENGTH_LONG).show();
                                    }
                                    dialog.dismiss();
                                }
                            });
                            return;
                        }
                        try { Thread.sleep(2000); } catch (InterruptedException interrupted) { return; }
                    }
                    setQrStatus(status, "二维码已过期，请关闭后重新打开扫码登录。");
                } catch (Throwable error) {
                    setQrStatus(status, "登录失败：" + error.getMessage());
                }
            }
        }).start();
    }

    private Bitmap createQrBitmap(String text, int size) throws Exception {
        Map<EncodeHintType, Object> hints = new HashMap<EncodeHintType, Object>();
        hints.put(EncodeHintType.MARGIN, 2);
        hints.put(EncodeHintType.CHARACTER_SET, "UTF-8");
        BitMatrix matrix = new QRCodeWriter().encode(text, BarcodeFormat.QR_CODE, size, size, hints);
        int width = matrix.getWidth();
        int height = matrix.getHeight();
        int[] pixels = new int[width * height];
        for (int y = 0; y < height; y++) {
            int offset = y * width;
            for (int x = 0; x < width; x++) {
                pixels[offset + x] = matrix.get(x, y) ? Color.BLACK : Color.WHITE;
            }
        }
        Bitmap bitmap = Bitmap.createBitmap(width, height, Bitmap.Config.ARGB_8888);
        bitmap.setPixels(pixels, 0, width, 0, 0, width, height);
        return bitmap;
    }

    private void setQrStatus(final TextView status, final String text) {
        runOnUiThread(new Runnable() {
            @Override
            public void run() {
                status.setText(text);
            }
        });
    }

    private void openSystemFolderPicker() {
        Intent intent = new Intent(Intent.ACTION_OPEN_DOCUMENT_TREE);
        intent.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION
                | Intent.FLAG_GRANT_WRITE_URI_PERMISSION
                | Intent.FLAG_GRANT_PERSISTABLE_URI_PERMISSION);
        try {
            startActivityForResult(intent, REQUEST_FOLDER);
        } catch (Throwable error) {
            Toast.makeText(this, "无法打开系统文件管理：" + error.getMessage(), Toast.LENGTH_LONG).show();
        }
    }

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode == REQUEST_BAIDU_AUTH) {
            if (resultCode == RESULT_OK && data != null) {
                String cookie = data.getStringExtra(BaiduAuthActivity.EXTRA_COOKIE);
                if (cookie != null && cookie.length() > 0) {
                    cookieBox.setText(cookie);
                    Prefs.setBaiduCookie(this, cookie);
                    String username = data.getStringExtra(BaiduAuthActivity.EXTRA_USERNAME);
                    if (username != null && username.length() > 0) {
                        Prefs.setBaiduUser(this, username);
                        baiduAccount.setText("当前账号：" + username + "（Cookie 已验证）");
                        Toast.makeText(this, "百度登录成功：" + username, Toast.LENGTH_LONG).show();
                    } else {
                        refreshBaiduAccount(cookie);
                        Toast.makeText(this, "百度登录成功，Cookie 已保存", Toast.LENGTH_LONG).show();
                    }
                }
            } else if (resultCode == BaiduAuthActivity.RESULT_USE_QR) {
                showQrLogin();
            }
            return;
        }
        if (requestCode != REQUEST_FOLDER || resultCode != RESULT_OK || data == null) return;
        Uri uri = data.getData();
        if (uri == null) return;
        try {
            getContentResolver().takePersistableUriPermission(uri,
                    Intent.FLAG_GRANT_READ_URI_PERMISSION | Intent.FLAG_GRANT_WRITE_URI_PERMISSION);
        } catch (Throwable ignored) { }
        String path = treeUriToPath(uri);
        if (path == null || path.length() == 0) {
            Toast.makeText(this, "无法把这个系统文件夹转换为可写路径，请选择内置存储或 SD 卡目录。", Toast.LENGTH_LONG).show();
            return;
        }
        folderBox.setText(path);
    }

    private String treeUriToPath(Uri treeUri) {
        try {
            String docId = DocumentsContract.getTreeDocumentId(treeUri);
            int colon = docId.indexOf(':');
            if (colon < 0) return null;
            String volume = docId.substring(0, colon);
            String relative = docId.substring(colon + 1);
            File base;
            if ("primary".equalsIgnoreCase(volume)) {
                base = Environment.getExternalStorageDirectory();
            } else {
                base = new File("/storage", volume);
            }
            if (!base.exists()) return null;
            File result = relative.length() == 0 ? base : new File(base, relative);
            String path = result.getCanonicalPath();
            String basePath = base.getCanonicalPath();
            if (!path.equals(basePath) && !path.startsWith(basePath + File.separator)) return null;
            return path;
        } catch (Throwable ignored) {
            return null;
        }
    }

    private void saveSettings() {
        String folder = folderBox.getText().toString().trim();
        if (folder.length() == 0) folder = Prefs.defaultFolder(this);
        String server = serverBox.getText().toString().trim();
        if (server.length() > 0 && !server.toLowerCase().startsWith("http://")
                && !server.toLowerCase().startsWith("https://")) {
            Toast.makeText(this, "转换卡服务器地址需要以 http:// 或 https:// 开头。", Toast.LENGTH_LONG).show();
            return;
        }
        while (server.endsWith("/")) server = server.substring(0, server.length() - 1);
        String cookie = cookieBox.getText().toString().trim();
        if (cookie.length() > 0 && (!cookie.toUpperCase().contains("BDUSS=")
                || !cookie.toUpperCase().contains("STOKEN="))) {
            Toast.makeText(this, "百度登录 Cookie 需要同时包含 BDUSS 和 STOKEN。", Toast.LENGTH_LONG).show();
            return;
        }
        Prefs.setFolder(this, folder);
        Prefs.setAutoOpen(this, autoOpenBox.isChecked());
        Prefs.setBilibiliCookie(this, bilibiliCookieBox.getText().toString().trim());
        Prefs.setBaiduServer(this, server);
        Prefs.setBaiduCard(this, cardBox.getText().toString().trim());
        Prefs.setBaiduCookie(this, cookie);
        Prefs.setBaiduDelete(this, deleteAfterBox.isChecked());
        Toast.makeText(this, "设置已保存", Toast.LENGTH_SHORT).show();
        finish();
    }
}
