package com.jiguang.windcatch;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Context;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.view.Gravity;
import android.view.View;
import android.view.Window;
import android.widget.Button;
import android.widget.TextView;

public final class Ui {

    private Ui() {
    }

    public static int dp(Context context, int value) {
        return Math.round(value * context.getResources().getDisplayMetrics().density);
    }

    public static int background(Context context) {
        return Prefs.isDark(context) ? 0xFF1B1F27 : 0xFFF4F5F7;
    }

    public static int card(Context context) {
        return Prefs.isDark(context) ? 0xFF212630 : 0xFFFFFFFF;
    }

    public static int field(Context context) {
        return Prefs.isDark(context) ? 0xFF232833 : 0xFFFFFFFF;
    }

    public static int line(Context context) {
        return Prefs.isDark(context) ? 0xFF343B48 : 0xFFE3E6EB;
    }

    public static int text(Context context) {
        return Prefs.isDark(context) ? 0xFFE8EAF0 : 0xFF202124;
    }

    public static int muted(Context context) {
        return Prefs.isDark(context) ? 0xFF9AA4B2 : 0xFF6B7280;
    }

    public static int accent() {
        return 0xFF2DBE6C;
    }

    public static int danger() {
        return 0xFFD93025;
    }

    public static GradientDrawable rounded(int fillColor, int strokeColor, float radius, int strokeWidth) {
        GradientDrawable drawable = new GradientDrawable();
        drawable.setColor(fillColor);
        drawable.setCornerRadius(radius);
        if (strokeWidth > 0) drawable.setStroke(strokeWidth, strokeColor);
        return drawable;
    }

    public static TextView textView(Context context, float size, int color, boolean bold) {
        TextView view = new TextView(context);
        view.setTextSize(size);
        view.setTextColor(color);
        if (bold) view.setTypeface(Typeface.DEFAULT_BOLD);
        return view;
    }

    public static Button button(Context context, String label, boolean primary) {
        Button button = new Button(context);
        button.setText(label);
        button.setTextSize(14);
        button.setAllCaps(false);
        button.setGravity(Gravity.CENTER);
        button.setIncludeFontPadding(false);
        button.setMinHeight(0);
        button.setMinWidth(0);
        button.setMinimumHeight(0);
        button.setMinimumWidth(0);
        button.setPadding(dp(context, 12), dp(context, 8), dp(context, 12), dp(context, 8));
        button.setStateListAnimator(null);
        button.setElevation(0);
        if (primary) {
            button.setTextColor(Color.WHITE);
            button.setBackground(rounded(accent(), accent(), dp(context, 10), 0));
        } else {
            button.setTextColor(text(context));
            button.setBackground(rounded(field(context), line(context), dp(context, 10), dp(context, 1)));
        }
        return button;
    }

    public static AlertDialog.Builder dialogBuilder(Context context) {
        int theme = Prefs.isDark(context)
                ? android.R.style.Theme_Material_Dialog_Alert
                : android.R.style.Theme_Material_Light_Dialog_Alert;
        return new AlertDialog.Builder(context, theme);
    }

    public static void applyWindow(Activity activity) {
        Window window = activity.getWindow();
        boolean dark = Prefs.isDark(activity);
        int bg = background(activity);
        window.setStatusBarColor(bg);
        window.setNavigationBarColor(bg);
        View decor = window.getDecorView();
        int flags = decor.getSystemUiVisibility();
        int lightStatus = 0x00002000;
        int lightNavigation = 0x00000010;
        if (dark) {
            flags &= ~lightStatus;
            flags &= ~lightNavigation;
        } else {
            flags |= lightStatus;
            flags |= lightNavigation;
        }
        decor.setSystemUiVisibility(flags);
    }
}
