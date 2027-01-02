package com.jiguang.windcatch;

import android.app.Activity;
import android.content.DialogInterface;
import android.content.Intent;
import android.content.res.ColorStateList;
import android.os.Bundle;
import android.os.Handler;
import android.text.TextUtils;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.PopupMenu;
import android.widget.ProgressBar;
import android.widget.ScrollView;
import android.widget.TextView;
import android.widget.Toast;

import java.util.List;

public class MainActivity extends Activity {

    private EditText input;
    private LinearLayout taskContainer;
    private TextView emptyView;
    private TextView countText;
    private TextView initStatus;
    private Handler handler;
    private boolean darkAtCreate;
    private boolean refreshScheduled;

    private final DownloadEngine.Listener taskListener = new DownloadEngine.Listener() {
        @Override
        public void onTasksChanged() {
            runOnUiThread(new Runnable() {
                @Override
                public void run() {
                    scheduleTaskRefresh();
                }
            });
        }
    };

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        darkAtCreate = Prefs.isDark(this);
        handler = new Handler();
        DownloadEngine.INSTANCE.init(this);
        buildUi();
    }

    @Override
    protected void onResume() {
        super.onResume();
        if (Prefs.isDark(this) != darkAtCreate) {
            recreate();
            return;
        }
        DownloadEngine.INSTANCE.setListener(taskListener);
        refreshTasks();
        pollInit();
    }

    @Override
    protected void onPause() {
        DownloadEngine.INSTANCE.setListener(null);
        if (handler != null) handler.removeCallbacksAndMessages(null);
        super.onPause();
    }

    private int margin(int value) {
        return Ui.dp(this, value);
    }

    private void buildUi() {
        Ui.applyWindow(this);
        ScrollView scroll = new ScrollView(this);
        scroll.setBackgroundColor(Ui.background(this));
        scroll.setFillViewport(true);
        LinearLayout root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setPadding(margin(22), margin(18), margin(22), margin(22));
        scroll.addView(root);

        LinearLayout header = new LinearLayout(this);
        header.setOrientation(LinearLayout.HORIZONTAL);
        TextView brand = Ui.textView(this, 25, Ui.text(this), true);
        brand.setText("捕风");
        header.addView(brand, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT));
        TextView english = Ui.textView(this, 12, Ui.muted(this), false);
        english.setText(" WindCatch");
        english.setPadding(0, margin(9), 0, 0);
        header.addView(english, new LinearLayout.LayoutParams(
                0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));
        Button more = Ui.button(this, "⋯", false);
        more.setTextSize(18);
        more.setPadding(0, 0, 0, margin(2));
        header.addView(more, new LinearLayout.LayoutParams(margin(44), margin(38)));
        root.addView(header);

        TextView intro = Ui.textView(this, 12, Ui.muted(this), false);
        intro.setText("粘贴链接或整段分享文字，自动识别下载方式");
        intro.setPadding(0, margin(2), 0, margin(14));
        root.addView(intro);

        input = new EditText(this);
        input.setHint("粘贴链接或分享文字");
        input.setTextSize(15);
        input.setTextColor(Ui.text(this));
        input.setHintTextColor(Ui.muted(this));
        input.setBackground(Ui.rounded(Ui.field(this), Ui.line(this), margin(13), margin(1)));
        input.setPadding(margin(13), margin(11), margin(13), margin(11));
        input.setMinLines(2);
        input.setGravity(Gravity.TOP);
        input.setInputType(android.text.InputType.TYPE_CLASS_TEXT
                | android.text.InputType.TYPE_TEXT_FLAG_MULTI_LINE
                | android.text.InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        root.addView(input, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT));

        Button download = Ui.button(this, "下载", true);
        LinearLayout.LayoutParams downloadParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, margin(46));
        downloadParams.topMargin = margin(10);
        root.addView(download, downloadParams);

        LinearLayout sectionRow = new LinearLayout(this);
        sectionRow.setOrientation(LinearLayout.HORIZONTAL);
        sectionRow.setPadding(0, margin(22), 0, margin(6));
        TextView sectionTitle = Ui.textView(this, 15, Ui.text(this), true);
        sectionTitle.setText("下载记录");
        sectionRow.addView(sectionTitle, new LinearLayout.LayoutParams(
                0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));
        Button clear = Ui.button(this, "清除记录", false);
        clear.setTextSize(12);
        clear.setPadding(margin(10), 0, margin(10), 0);
        sectionRow.addView(clear, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WRAP_CONTENT, margin(32)));
        root.addView(sectionRow);

        taskContainer = new LinearLayout(this);
        taskContainer.setOrientation(LinearLayout.VERTICAL);
        root.addView(taskContainer, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT));

        emptyView = Ui.textView(this, 13, Ui.muted(this), false);
        emptyView.setText("还没有下载任务");
        emptyView.setGravity(Gravity.CENTER);
        emptyView.setPadding(0, margin(22), 0, margin(22));
        root.addView(emptyView);

        countText = Ui.textView(this, 12, Ui.muted(this), false);
        countText.setPadding(0, margin(4), 0, 0);
        root.addView(countText);

        initStatus = Ui.textView(this, 12, Ui.muted(this), false);
        initStatus.setPadding(0, margin(12), 0, 0);
        root.addView(initStatus);

        download.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                String raw = input.getText().toString().trim();
                if (raw.length() == 0) {
                    Toast.makeText(MainActivity.this, "请先粘贴链接或分享文字。", Toast.LENGTH_SHORT).show();
                    return;
                }
                if (!ensureStorageAccess()) return;
                input.setText("");
                DownloadEngine.INSTANCE.start(raw);
                scheduleTaskRefresh();
            }
        });
        clear.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                DownloadEngine.INSTANCE.clearFinished();
                refreshTasks();
            }
        });
        more.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                showMoreMenu(v);
            }
        });

        setContentView(scroll);
    }

    private void showMoreMenu(View anchor) {
        PopupMenu popup = new PopupMenu(this, anchor);
        popup.getMenu().add(Prefs.isDark(this) ? "浅色模式" : "深色模式");
        popup.getMenu().add("设置…");
        popup.getMenu().add("关于…");
        popup.setOnMenuItemClickListener(new PopupMenu.OnMenuItemClickListener() {
            @Override
            public boolean onMenuItemClick(android.view.MenuItem item) {
                String title = item.getTitle().toString();
                if ("设置…".equals(title)) {
                    startActivity(new Intent(MainActivity.this, SettingsActivity.class));
                    return true;
                }
                if ("关于…".equals(title)) {
                    showAbout();
                    return true;
                }
                Prefs.setDark(MainActivity.this, !Prefs.isDark(MainActivity.this));
                recreate();
                return true;
            }
        });
        popup.show();
    }

    private boolean ensureStorageAccess() {
        String folder = Prefs.getFolder(this);
        if (!StorageAccess.requiresAccess(this, folder)) return true;
        if (StorageAccess.hasAccess(this)) return true;
        Ui.dialogBuilder(this)
                .setTitle("需要存储权限")
                .setMessage("默认下载目录是内置存储的 Download。请允许访问所有文件，WindCatch 才能保存和浏览下载文件。授权后回到这里，再点一次下载。")
                .setPositiveButton("去授权", new DialogInterface.OnClickListener() {
                    @Override
                    public void onClick(DialogInterface dialog, int which) {
                        StorageAccess.requestAccess(MainActivity.this);
                    }
                })
                .setNegativeButton("取消", null)
                .show();
        return false;
    }

    private void showAbout() {
        String version = "?";
        try {
            version = getPackageManager().getPackageInfo(getPackageName(), 0).versionName;
        } catch (Throwable ignored) { }
        Ui.dialogBuilder(this)
                .setTitle("捕风 WindCatch")
                .setMessage("版本 " + version + "\n\n本软件仅供交流学习，请于下载后24h内删除。\n\n作者：极光")
                .setPositiveButton("确定", null)
                .show();
    }

    private void pollInit() {
        if (isFinishing()) return;
        if (WindCatchApp.isLibraryReady()) {
            initStatus.setText("下载组件已就绪");
            initStatus.setTextColor(Ui.accent());
            return;
        }
        final String error = WindCatchApp.getLibraryError();
        if (error != null) {
            initStatus.setText("下载组件初始化失败：" + error);
            initStatus.setTextColor(Ui.danger());
            return;
        }
        initStatus.setText("下载组件初始化中…");
        initStatus.setTextColor(Ui.muted(this));
        handler.postDelayed(new Runnable() {
            @Override
            public void run() { pollInit(); }
        }, 500);
    }

    private void scheduleTaskRefresh() {
        if (refreshScheduled) return;
        refreshScheduled = true;
        handler.postDelayed(new Runnable() {
            @Override
            public void run() {
                refreshScheduled = false;
                refreshTasks();
            }
        }, 120);
    }

    private void refreshTasks() {
        List<DownloadEngine.Task> tasks = DownloadEngine.INSTANCE.snapshot();
        taskContainer.removeAllViews();
        int running = 0;
        for (int i = tasks.size() - 1; i >= 0; i--) {
            DownloadEngine.Task task = tasks.get(i);
            if (!task.finished) running++;
            taskContainer.addView(buildTaskCard(task));
        }
        emptyView.setVisibility(tasks.isEmpty() ? View.VISIBLE : View.GONE);
        countText.setText("共 " + tasks.size() + " 个任务，正在下载 " + running + " 个");
    }

    private View buildTaskCard(final DownloadEngine.Task task) {
        LinearLayout card = new LinearLayout(this);
        card.setOrientation(LinearLayout.VERTICAL);
        card.setBackground(Ui.rounded(Ui.card(this), Ui.line(this), margin(14), margin(1)));
        int pad = margin(14);
        card.setPadding(pad, pad, pad, pad);
        LinearLayout.LayoutParams cardParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        cardParams.bottomMargin = margin(10);
        card.setLayoutParams(cardParams);

        TextView title = Ui.textView(this, 15, Ui.text(this), true);
        title.setText(task.title == null ? "下载" : task.title);
        title.setSingleLine(true);
        title.setEllipsize(TextUtils.TruncateAt.END);
        card.addView(title);

        if (task.subtitle != null && task.subtitle.length() > 0) {
            TextView subtitle = Ui.textView(this, 11, Ui.muted(this), false);
            subtitle.setText(task.subtitle);
            subtitle.setSingleLine(true);
            subtitle.setEllipsize(TextUtils.TruncateAt.MIDDLE);
            subtitle.setPadding(0, margin(3), 0, 0);
            card.addView(subtitle);
        }

        ProgressBar progress = new ProgressBar(this, null, android.R.attr.progressBarStyleHorizontal);
        progress.setMax(100);
        progress.setProgressTintList(ColorStateList.valueOf(task.finished && !task.success
                ? Ui.danger() : Ui.accent()));
        if (!task.finished && task.progress < 0) {
            progress.setIndeterminate(true);
        } else {
            progress.setIndeterminate(false);
            int value = task.progress;
            if (task.finished && !task.success) value = 0;
            progress.setProgress(Math.max(0, Math.min(100, value)));
        }
        LinearLayout.LayoutParams progressParams = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, margin(8));
        progressParams.topMargin = margin(10);
        card.addView(progress, progressParams);

        LinearLayout statusRow = new LinearLayout(this);
        statusRow.setOrientation(LinearLayout.HORIZONTAL);
        statusRow.setPadding(0, margin(6), 0, 0);
        TextView status = Ui.textView(this, 12, task.finished && task.success ? Ui.accent() : Ui.muted(this), false);
        String statusText = task.statusText == null ? "" : task.statusText;
        status.setText(statusText);
        statusRow.addView(status, new LinearLayout.LayoutParams(
                0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));
        if (task.speedText != null && task.speedText.length() > 0) {
            TextView speed = Ui.textView(this, 12, Ui.muted(this), false);
            speed.setText(task.speedText);
            statusRow.addView(speed, new LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT));
        }
        if (!task.finished) {
            Button cancel = Ui.button(this, "取消", false);
            cancel.setTextSize(11);
            cancel.setPadding(margin(7), 0, margin(7), 0);
            cancel.setOnClickListener(new View.OnClickListener() {
                @Override
                public void onClick(View v) {
                    DownloadEngine.INSTANCE.cancel(task.id);
                }
            });
            LinearLayout.LayoutParams cancelParams = new LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT);
            cancelParams.leftMargin = margin(8);
            statusRow.addView(cancel, cancelParams);
        }
        card.addView(statusRow);

        if (task.error != null && task.error.length() > 0) {
            TextView error = Ui.textView(this, 11, Ui.danger(), false);
            error.setText(task.error);
            error.setPadding(0, margin(4), 0, 0);
            card.addView(error);
        }
        return card;
    }
}
