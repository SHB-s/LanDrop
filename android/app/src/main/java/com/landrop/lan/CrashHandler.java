package com.landrop.lan;

import android.content.ContentResolver;
import android.content.ContentValues;
import android.content.Context;
import android.net.Uri;
import android.os.Build;
import android.os.Environment;
import android.provider.MediaStore;
import android.util.Log;

import java.io.File;
import java.io.FileOutputStream;
import java.io.OutputStream;
import java.io.PrintWriter;
import java.io.StringWriter;
import java.text.SimpleDateFormat;
import java.util.Date;
import java.util.Locale;

/** 崩溃兜底：把堆栈写到文件，方便排查（手机没连电脑时也能拿到）。 */
public final class CrashHandler implements Thread.UncaughtExceptionHandler {
    public static final String VERSION = "1.0.1";
    private static final String TAG = "LanDrop";
    private static final String DIR = Environment.DIRECTORY_DOWNLOADS + "/LanDrop";

    private final Context app;
    private final Thread.UncaughtExceptionHandler previous;

    private CrashHandler(Context app, Thread.UncaughtExceptionHandler previous) {
        this.app = app;
        this.previous = previous;
    }

    public static void install(Context context) {
        try {
            Thread.UncaughtExceptionHandler previous = Thread.getDefaultUncaughtExceptionHandler();
            Thread.setDefaultUncaughtExceptionHandler(
                    new CrashHandler(context.getApplicationContext(), previous));
        } catch (Throwable ignored) {
        }
    }

    @Override
    public void uncaughtException(Thread thread, Throwable error) {
        try {
            Log.e(TAG, "崩溃: " + thread.getName(), error);
            save(app, "线程 " + thread.getName(), error);
        } catch (Throwable ignored) {
        }
        if (previous != null) {
            previous.uncaughtException(thread, error);
        }
    }

    public static String describe(Throwable error) {
        StringBuilder info = new StringBuilder();
        info.append("应用版本: ").append(VERSION).append('\n');
        info.append("设备: ").append(Build.MANUFACTURER).append(' ').append(Build.MODEL)
                .append(" (").append(Build.DEVICE).append(")\n");
        info.append("系统: Android ").append(Build.VERSION.RELEASE)
                .append(" / API ").append(Build.VERSION.SDK_INT).append('\n');
        info.append("指纹: ").append(Build.FINGERPRINT).append("\n\n");
        StringWriter buffer = new StringWriter();
        error.printStackTrace(new PrintWriter(buffer));
        info.append(buffer);
        return info.toString();
    }

    /** 返回写成功的位置描述（用于显示在错误界面）。 */
    public static String save(Context context, String tag, Throwable error) {
        String text = "[" + new SimpleDateFormat("yyyy-MM-dd HH:mm:ss", Locale.US).format(new Date()) + "] "
                + tag + "\n" + describe(error);
        String fileName = "crash-" + new SimpleDateFormat("yyyyMMdd-HHmmss", Locale.US).format(new Date()) + ".txt";
        String saved = "";

        try {
            File dir = context.getExternalFilesDir(null);
            if (dir != null) {
                if (!dir.exists()) dir.mkdirs();
                File file = new File(dir, fileName);
                FileOutputStream out = new FileOutputStream(file);
                try {
                    out.write(text.getBytes("UTF-8"));
                } finally {
                    out.close();
                }
                saved = file.getAbsolutePath();
            }
        } catch (Throwable ignored) {
        }

        try {
            ContentResolver resolver = context.getContentResolver();
            ContentValues values = new ContentValues();
            values.put(MediaStore.MediaColumns.DISPLAY_NAME, fileName);
            values.put(MediaStore.MediaColumns.MIME_TYPE, "text/plain");
            values.put(MediaStore.MediaColumns.RELATIVE_PATH, DIR);
            Uri uri = resolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, values);
            if (uri != null) {
                OutputStream out = resolver.openOutputStream(uri);
                if (out != null) {
                    try {
                        out.write(text.getBytes("UTF-8"));
                    } finally {
                        out.close();
                    }
                    saved = DIR + "/" + fileName;
                }
            }
        } catch (Throwable ignored) {
        }
        return saved;
    }
}