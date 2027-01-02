package com.jiguang.windcatch;

import android.app.Activity;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;
import android.os.Handler;
import android.view.View;
import android.view.ViewGroup;
import android.webkit.CookieManager;
import android.webkit.WebResourceError;
import android.webkit.WebResourceRequest;
import android.webkit.WebResourceResponse;
import android.webkit.WebSettings;
import android.webkit.WebStorage;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.webkit.ValueCallback;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.TextView;
import android.widget.Toast;

import java.util.ArrayList;
import java.util.List;
import java.util.Locale;

/**
 * Baidu Passport mobile web-to-app authorization. The page runs in our
 * WebView, exposes its "login with Baidu Netdisk" button, and hands the
 * resulting grantweb URL to the installed Netdisk app. When the app returns,
 * the page's own channel polling posts the session back to this WebView; we
 * read its cookies and finish with BDUSS/STOKEN.
 */
public class BaiduAuthActivity extends Activity {

    public static final String EXTRA_COOKIE = "cookie";
    public static final String EXTRA_USERNAME = "username";
    public static final int RESULT_USE_QR = RESULT_FIRST_USER;

    private static final String AUTH_URL =
            "https://wappass.baidu.com/passport/?login&tpl=netdisk"
                    + "&u=https%3A%2F%2Fpan.baidu.com%2Fdisk%2Fhome"
                    + "&authApp=netDisk&appScheme=bdnetdisk&clientfrom=native";
    private static final String PAN_HOME_URL = "https://pan.baidu.com/disk/home";
    private static final String PAN_AUTH_URL =
            "https://passport.baidu.com/v3/login/api/auth?return_type=3&tpl=netdisk"
                    + "&u=https%3A%2F%2Fpan.baidu.com%2Fdisk%2Fhome";
    private static final String MOBILE_UA =
            "Mozilla/5.0 (Linux; Android 14; Pixel 7) AppleWebKit/537.36 "
                    + "(KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36";

    private WebView webView;
    private TextView status;
    private Handler handler;
    private int syncStep;
    private long syncStepAt;
    private long lastFinishAttemptAt;
    private boolean finishing;
    private boolean resumed;
    private boolean sawPause;
    private long resumedAt;
    private long startedAt;

    private final Runnable poll = new Runnable() {
        @Override
        public void run() {
            if (finishing || isFinishing()) return;
            try {
                if (resumed) inspectCookies();
            } catch (Throwable ignored) { }
            handler.postDelayed(this, 1000);
        }
    };

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        Ui.applyWindow(this);
        handler = new Handler();
        startedAt = System.currentTimeMillis();

        LinearLayout root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setBackgroundColor(Ui.background(this));
        int pad = Ui.dp(this, 14);
        root.setPadding(pad, Ui.dp(this, 10), pad, 0);

        LinearLayout header = new LinearLayout(this);
        header.setOrientation(LinearLayout.HORIZONTAL);
        Button cancel = Ui.button(this, "返回", false);
        header.addView(cancel, new LinearLayout.LayoutParams(Ui.dp(this, 60), Ui.dp(this, 36)));
        TextView title = Ui.textView(this, 18, Ui.text(this), true);
        title.setText("百度网盘授权");
        title.setPadding(Ui.dp(this, 12), Ui.dp(this, 4), 0, 0);
        header.addView(title, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));
        Button qr = Ui.button(this, "改用二维码", false);
        qr.setTextSize(12);
        header.addView(qr, new LinearLayout.LayoutParams(Ui.dp(this, 96), Ui.dp(this, 36)));
        root.addView(header);

        status = Ui.textView(this, 12, Ui.muted(this), false);
        status.setPadding(0, Ui.dp(this, 6), 0, Ui.dp(this, 6));
        status.setText("正在打开百度网盘授权页…");
        root.addView(status);

        webView = new WebView(this);
        root.addView(webView, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f));
        setContentView(root);

        WebSettings settings = webView.getSettings();
        settings.setJavaScriptEnabled(true);
        settings.setDomStorageEnabled(true);
        settings.setDatabaseEnabled(true);
        settings.setUserAgentString(MOBILE_UA);
        settings.setLoadsImagesAutomatically(true);
        CookieManager cookies = CookieManager.getInstance();
        cookies.setAcceptCookie(true);
        cookies.setAcceptThirdPartyCookies(webView, true);

        webView.setWebViewClient(new WebViewClient() {
            @Override
            public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
                return handleUrl(request.getUrl() == null ? "" : request.getUrl().toString());
            }

            @Override
            public boolean shouldOverrideUrlLoading(WebView view, String url) {
                return handleUrl(url);
            }

            @Override
            public void onPageFinished(WebView view, String url) {
                super.onPageFinished(view, url);
                injectAppButton();
                inspectCookies();
            }

            @Override
            public void onReceivedError(WebView view, WebResourceRequest request, WebResourceError error) {
                super.onReceivedError(view, request, error);
                if (request != null && request.isForMainFrame()) {
                    setStatus("加载百度授权页失败：" + (error == null ? "" : error.getDescription()));
                }
            }

            @Override
            public void onReceivedHttpError(WebView view, WebResourceRequest request, WebResourceResponse errorResponse) {
                super.onReceivedHttpError(view, request, errorResponse);
                if (request != null && request.isForMainFrame()) {
                    setStatus("加载百度授权页失败：HTTP " + (errorResponse == null ? "" : errorResponse.getStatusCode()));
                }
            }
        });

        cancel.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                finish();
            }
        });
        qr.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                setResult(RESULT_USE_QR);
                finish();
            }
        });

        // A previous login may still be sitting in the WebView cookie jar.
        // Starting authorization on top of that makes the old BDUSS/STOKEN
        // look like a successful login and can bind the task to the wrong
        // Baidu account. Always start from a clean Baidu session.
        try { WebStorage.getInstance().deleteAllData(); } catch (Throwable ignored) { }
        webView.clearCache(true);
        cookies.removeAllCookies(new ValueCallback<Boolean>() {
            @Override
            public void onReceiveValue(Boolean value) {
                cookies.flush();
                if (webView != null) webView.loadUrl(AUTH_URL);
            }
        });
        cookies.flush();
        handler.postDelayed(poll, 1000);
    }

    @Override
    protected void onResume() {
        super.onResume();
        resumed = true;
        resumedAt = System.currentTimeMillis();
        if (webView != null) {
            webView.onResume();
            webView.resumeTimers();
        }
        handler.postDelayed(new Runnable() {
            @Override
            public void run() {
                if (webView == null || finishing) return;
                webView.evaluateJavascript(
                        "try{document.dispatchEvent(new Event('visibilitychange'));"
                                + "window.dispatchEvent(new Event('focus'));"
                                + "window.dispatchEvent(new Event('pageshow'));}catch(e){}", null);
                injectAppButton();
                inspectCookies();
            }
        }, 500);
    }

    @Override
    protected void onPause() {
        resumed = false;
        sawPause = true;
        if (webView != null) webView.onPause();
        super.onPause();
    }

    @Override
    protected void onDestroy() {
        if (handler != null) handler.removeCallbacksAndMessages(null);
        if (webView != null) {
            webView.stopLoading();
            webView.setWebViewClient(new WebViewClient());
            webView.destroy();
            webView = null;
        }
        super.onDestroy();
    }

    private void injectAppButton() {
        if (webView == null) return;
        String js = "(function(){"
                + "if(location.hostname!=='wappass.baidu.com')return;"
                + "if(window.__wcBaiduJumpTried)return;"
                + "var tries=0;"
                + "var timer=setInterval(function(){"
                + "tries++;"
                + "var nodes=document.querySelectorAll('.normal-button,.other-button');"
                + "var best=null,bestScore=0;"
                + "for(var i=0;i<nodes.length;i++){"
                + "var n=nodes[i];"
                + "if(!n||n.offsetParent===null)continue;"
                + "var t=String(n.innerText||n.textContent||'');"
                + "var score=0;"
                + "if(t.indexOf('百度网盘')!==-1||t.indexOf('网盘')!==-1||t.indexOf('網盤')!==-1)score+=4;"
                + "if(t.indexOf('授权')!==-1||t.indexOf('授權')!==-1)score+=4;"
                + "if(t.indexOf('APP')!==-1||t.indexOf('App')!==-1)score+=2;"
                + "if(score>bestScore){best=n;bestScore=score;}"
                + "}"
                + "if(best&&bestScore>=4&&tries<=80){"
                + "window.__wcBaiduJumpTried=true;clearInterval(timer);"
                + "setTimeout(function(){best.click();},120);return;"
                + "}"
                + "if(tries>=80)clearInterval(timer);"
                + "},250);"
                + "})();";
        webView.evaluateJavascript(js, null);
    }

    private boolean handleUrl(String url) {
        if (url == null || url.length() == 0) return false;
        try {
            String scheme = Uri.parse(url).getScheme();
            if (scheme == null) return false;
            scheme = scheme.toLowerCase(Locale.US);
            if ("openapp".equals(scheme) || "bdnetdisk".equals(scheme)
                    || "baiduyun".equals(scheme) || "baiduyunipad".equals(scheme)
                    || "baiduboxapp".equals(scheme) || "baiduboxlite".equals(scheme)) {
                openNetdiskApp(url);
                return true;
            }
        } catch (Throwable ignored) { }
        return false;
    }

    private void openNetdiskApp(String rawUrl) {
        Uri uri = Uri.parse(rawUrl);
        String scheme = uri.getScheme() == null ? "" : uri.getScheme().toLowerCase(Locale.US);
        String host = uri.getHost() == null ? "" : uri.getHost().toLowerCase(Locale.US);
        String query = uri.getEncodedQuery();
        List<String> targets = new ArrayList<String>();
        List<String> packages = new ArrayList<String>();

        if ("openapp".equals(scheme) && "bdnetdisk".equals(host)) {
            targets.add(rawUrl);
            if (query != null) {
                targets.add("bdnetdisk://com.baidu.passport/grantweb?" + query);
            }
            packages.add("com.baidu.netdisk");
        } else if ("openapp".equals(scheme) && "baidu".equals(host)) {
            targets.add(rawUrl);
            packages.add("com.baidu.searchbox");
        } else if ("baiduboxapp".equals(scheme) || "baiduboxlite".equals(scheme)) {
            targets.add(rawUrl);
            packages.add("com.baidu.searchbox");
        } else {
            targets.add(rawUrl);
            packages.add("com.baidu.netdisk");
        }
        // The Android page emits openapp://<appScheme>/...; iOS-style
        // bdnetdisk://com.baidu.passport/grantweb is also accepted by the client.
        if (!"bdnetdisk".equals(scheme) && "bdnetdisk".equals(host) && query != null) {
            targets.add("bdnetdisk://com.baidu.passport/grantweb?" + query);
        }

        for (String target : targets) {
            for (String pkg : packages) {
                try {
                    Intent intent = new Intent(Intent.ACTION_VIEW, Uri.parse(target));
                    intent.setPackage(pkg);
                    startActivity(intent);
                    setStatus("已打开百度网盘，请在网盘中确认授权后返回。");
                    return;
                } catch (ActivityNotFoundException | SecurityException ignored) {
                } catch (Throwable ignored) {
                }
            }
        }
        setStatus("无法打开百度网盘，请确认已安装或更新。");
    }

    private void inspectCookies() {
        if (finishing || webView == null || !resumed) return;
        CookieManager manager = CookieManager.getInstance();
        // Query the real pan home URL, not the site root: some Baidu cookies
        // are scoped to a path and would be omitted by a root-only lookup.
        String pan = manager.getCookie("https://pan.baidu.com/disk/home");
        String passport = manager.getCookie("https://passport.baidu.com");
        String wap = manager.getCookie("https://wappass.baidu.com");
        String base = manager.getCookie("https://www.baidu.com");
        String all = joinCookies(pan, passport, wap, base);
        if (!all.contains("BDUSS=")) return;

        // Baidu issues different STOKEN values for the Passport host and the
        // pan host, and the pan APIs only accept the pan one. Presence of a
        // STOKEN on Passport is not enough. Wait until the pan domain has one
        // (loading /disk/home normally mints it), and save the pan-domain
        // BDUSS/STOKEN pair instead of whichever value happened to be first.
        long now = System.currentTimeMillis();
        String panStoken = cookieValue(pan, "STOKEN");
        if (panStoken != null) {
            String panBduss = cookieValue(pan, "BDUSS");
            if (panBduss == null) panBduss = cookieValue(all, "BDUSS");
            if (panBduss != null) {
                if (now - lastFinishAttemptAt >= 2000) {
                    lastFinishAttemptAt = now;
                    finishWithCookies("BDUSS=" + panBduss + "; STOKEN=" + panStoken);
                }
                return;
            }
        }

        if (syncStep == 0) {
            // Give the Passport page's own na2wapssologin flow time to finish
            // after the Netdisk app returns before we navigate away to pan.
            if (!sawPause || now - resumedAt < 1500) return;
            // App authorization may leave BDUSS only on the Passport host.
            // Copy the current Passport/www BDUSS to pan only now, when we are
            // actually about to open the disk page; mirroring it earlier can
            // leave a stale pan cookie if the login session is replaced when
            // the Netdisk app returns.
            String freshBduss = cookieValue(joinCookies(passport, wap, base), "BDUSS");
            if (freshBduss == null) freshBduss = cookieValue(all, "BDUSS");
            String panBduss = cookieValue(pan, "BDUSS");
            if (freshBduss != null && (panBduss == null || !panBduss.equals(freshBduss))) {
                manager.setCookie("https://pan.baidu.com", "BDUSS=" + freshBduss + "; Path=/");
                pan = manager.getCookie("https://pan.baidu.com/disk/home");
                all = joinCookies(pan, passport, wap, base);
            }
            syncStep = 1;
            syncStepAt = now;
            setStatus("正在同步百度网盘会话…");
            webView.loadUrl(PAN_HOME_URL);
            return;
        }
        if (syncStep == 1 && now - syncStepAt > 6000) {
            syncStep = 2;
            syncStepAt = now;
            setStatus("正在补全百度网盘会话…");
            webView.loadUrl(PAN_AUTH_URL);
            return;
        }
        if (syncStep == 2 && now - syncStepAt > 6000) {
            syncStep = 3;
            setStatus("未获取到百度网盘登录态，请返回重试或改用二维码。");
        }
    }

    private static String cookieValue(String cookies, String name) {
        if (cookies == null || name == null) return null;
        String prefix = name + "=";
        int start = cookies.indexOf(prefix);
        if (start < 0) return null;
        int valueStart = start + prefix.length();
        int end = cookies.indexOf(';', valueStart);
        if (end < 0) end = cookies.length();
        String value = cookies.substring(valueStart, end).trim();
        return value.length() == 0 ? null : value;
    }

    private void finishWithCookies(final String all) {
        if (finishing) return;
        finishing = true;
        setStatus("正在保存百度登录状态…");
        new Thread(new Runnable() {
            @Override
            public void run() {
                try {
                    final Baidu.Session session = Baidu.parseSession(all);
                    runOnUiThread(new Runnable() {
                        @Override
                        public void run() {
                            Intent result = new Intent();
                            result.putExtra(EXTRA_COOKIE, "BDUSS=" + session.bduss + "; STOKEN=" + session.stoken);
                            result.putExtra(EXTRA_USERNAME, session.username == null ? "" : session.username);
                            setResult(RESULT_OK, result);
                            finish();
                        }
                    });
                } catch (final Throwable error) {
                    runOnUiThread(new Runnable() {
                        @Override
                        public void run() {
                            finishing = false;
                            setStatus("登录状态保存失败：" + error.getMessage());
                        }
                    });
                }
            }
        }).start();
    }

    private static String joinCookies(String... values) {
        StringBuilder builder = new StringBuilder();
        for (String value : values) {
            if (value == null || value.length() == 0) continue;
            if (builder.length() > 0) builder.append("; ");
            builder.append(value);
        }
        return builder.toString();
    }

    private void setStatus(final String text) {
        runOnUiThread(new Runnable() {
            @Override
            public void run() {
                if (status != null) status.setText(text);
            }
        });
    }
}
