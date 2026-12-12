package com.landrop.lan;

import android.content.Context;
import android.content.res.ColorStateList;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.text.InputType;
import android.util.TypedValue;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.TextView;

/** 一些小的界面工具，纯 Framework 实现，不依赖 AndroidX。 */
public final class UiKit {
    public static final int BLUE = Color.rgb(47, 111, 237);
    public static final int BLUE_DARK = Color.rgb(27, 79, 192);
    public static final int INK = Color.rgb(28, 36, 52);
    public static final int MUTED = Color.rgb(107, 120, 144);
    public static final int LINE = Color.rgb(230, 235, 243);
    public static final int BG = Color.rgb(244, 246, 250);
    public static final int SOFT = Color.rgb(238, 242, 250);
    public static final int WHITE = Color.WHITE;

    private UiKit() {
    }

    public static int dp(Context context, float value) {
        return Math.round(TypedValue.applyDimension(TypedValue.COMPLEX_UNIT_DIP, value,
                context.getResources().getDisplayMetrics()));
    }

    public static GradientDrawable rounded(Context context, int color, float radiusDp) {
        GradientDrawable drawable = new GradientDrawable();
        drawable.setColor(color);
        drawable.setCornerRadius(dp(context, radiusDp));
        return drawable;
    }

    public static GradientDrawable roundedWithStroke(Context context, int color, float radiusDp, int strokeColor) {
        GradientDrawable drawable = rounded(context, color, radiusDp);
        drawable.setStroke(dp(context, 1), strokeColor);
        return drawable;
    }

    public static TextView text(Context context, CharSequence value, float sizeSp, int color, boolean bold) {
        TextView view = new TextView(context);
        view.setText(value);
        view.setTextSize(TypedValue.COMPLEX_UNIT_SP, sizeSp);
        view.setTextColor(color);
        if (bold) view.setTypeface(Typeface.DEFAULT_BOLD);
        return view;
    }

    /** 主要按钮：蓝色圆角，白色文字。 */
    public static TextView primaryButton(Context context, String label) {
        return button(context, label, BLUE, WHITE, 0x40FFFFFF);
    }

    /** 次要按钮：浅灰底，深色文字。 */
    public static TextView softButton(Context context, String label) {
        return button(context, label, SOFT, Color.rgb(49, 64, 92), 0x22000000);
    }

    public static TextView button(Context context, String label, int background, int textColor, int rippleColor) {
        TextView view = text(context, label, 14f, textColor, true);
        GradientDrawable shape = rounded(context, background, 12f);
        view.setBackground(new RippleDrawable(ColorStateList.valueOf(rippleColor), shape, null));
        view.setGravity(Gravity.CENTER);
        int padH = dp(context, 16);
        int padV = dp(context, 10);
        view.setPadding(padH, padV, padH, padV);
        view.setClickable(true);
        view.setFocusable(true);
        return view;
    }

    public static EditText input(Context context, String hint) {
        EditText edit = new EditText(context);
        edit.setHint(hint);
        edit.setTextSize(TypedValue.COMPLEX_UNIT_SP, 14f);
        edit.setTextColor(INK);
        edit.setHintTextColor(Color.rgb(154, 165, 184));
        edit.setBackground(roundedWithStroke(context, WHITE, 12f, LINE));
        edit.setInputType(InputType.TYPE_CLASS_TEXT);
        edit.setSingleLine(true);
        int padH = dp(context, 12);
        int padV = dp(context, 8);
        edit.setPadding(padH, padV, padH, padV);
        return edit;
    }

    public static LinearLayout column(Context context) {
        LinearLayout layout = new LinearLayout(context);
        layout.setOrientation(LinearLayout.VERTICAL);
        return layout;
    }

    public static LinearLayout row(Context context) {
        LinearLayout layout = new LinearLayout(context);
        layout.setOrientation(LinearLayout.HORIZONTAL);
        layout.setGravity(Gravity.CENTER_VERTICAL);
        return layout;
    }

    public static LinearLayout card(Context context) {
        LinearLayout card = column(context);
        card.setBackground(rounded(context, WHITE, 16f));
        card.setElevation(dp(context, 2));
        int pad = dp(context, 16);
        card.setPadding(pad, pad, pad, pad);
        return card;
    }

    public static void margins(View view, int leftDp, int topDp, int rightDp, int bottomDp) {
        Context context = view.getContext();
        ViewGroup.MarginLayoutParams params = null;
        if (view.getLayoutParams() instanceof ViewGroup.MarginLayoutParams) {
            params = (ViewGroup.MarginLayoutParams) view.getLayoutParams();
        } else {
            params = new ViewGroup.MarginLayoutParams(
                    ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        }
        params.setMargins(dp(context, leftDp), dp(context, topDp), dp(context, rightDp), dp(context, bottomDp));
        view.setLayoutParams(params);
    }

    /** 文件/文件夹前面的圆形图标。 */
    public static TextView badge(Context context, String emoji, int background, int sizeDp) {
        TextView view = new TextView(context);
        view.setText(emoji);
        view.setTextSize(TypedValue.COMPLEX_UNIT_SP, sizeDp * 0.46f);
        view.setGravity(Gravity.CENTER);
        int size = dp(context, sizeDp);
        view.setLayoutParams(new LinearLayout.LayoutParams(size, size));
        view.setBackground(rounded(context, background, sizeDp / 2f));
        return view;
    }
}