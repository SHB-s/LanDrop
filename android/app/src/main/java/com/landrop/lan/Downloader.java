package com.landrop.lan;

import android.content.ContentResolver;
import android.content.ContentValues;
import android.database.Cursor;
import android.net.Uri;
import android.os.Environment;
import android.provider.MediaStore;
import android.webkit.MimeTypeMap;

import java.util.HashSet;
import java.util.Set;

/** 把下载的文件存进系统「下载/LanDrop」目录（Android 10+ 的 MediaStore，不需要存储权限）。 */
public final class Downloader {
    public static final String RELATIVE_DIR = Environment.DIRECTORY_DOWNLOADS + "/LanDrop";

    private Downloader() {
    }

    public static String mimeOf(String name) {
        int dot = name.lastIndexOf('.');
        if (dot >= 0 && dot < name.length() - 1) {
            String mime = MimeTypeMap.getSingleton().getMimeTypeFromExtension(name.substring(dot + 1).toLowerCase());
            if (mime != null) return mime;
        }
        return "application/octet-stream";
    }

    /** 避免覆盖：如果同名文件已存在，就加 “(1)” 这样的后缀。 */
    public static String uniqueName(ContentResolver resolver, String name) {
        Set<String> existing = new HashSet<>();
        try (Cursor cursor = resolver.query(MediaStore.Downloads.EXTERNAL_CONTENT_URI,
                new String[]{MediaStore.MediaColumns.DISPLAY_NAME},
                MediaStore.MediaColumns.RELATIVE_PATH + " LIKE ?",
                new String[]{RELATIVE_DIR + "%"}, null)) {
            if (cursor != null) {
                while (cursor.moveToNext()) {
                    String value = cursor.getString(0);
                    if (value != null) existing.add(value);
                }
            }
        } catch (Exception ignored) {
        }

        if (!existing.contains(name)) return name;
        int dot = name.lastIndexOf('.');
        String base = dot > 0 ? name.substring(0, dot) : name;
        String ext = dot > 0 ? name.substring(dot) : "";
        for (int i = 1; i < 10000; i++) {
            String candidate = base + " (" + i + ")" + ext;
            if (!existing.contains(candidate)) return candidate;
        }
        return base + " (" + System.currentTimeMillis() + ")" + ext;
    }

    public static Uri createPending(ContentResolver resolver, String displayName, String mime) {
        ContentValues values = new ContentValues();
        values.put(MediaStore.MediaColumns.DISPLAY_NAME, sanitize(displayName));
        values.put(MediaStore.MediaColumns.MIME_TYPE, mime);
        values.put(MediaStore.MediaColumns.RELATIVE_PATH, RELATIVE_DIR);
        values.put(MediaStore.MediaColumns.IS_PENDING, 1);
        return resolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, values);
    }

    /** MediaStore 不接受文件名里的路径分隔符等字符。 */
    private static String sanitize(String name) {
        if (name == null || name.isEmpty()) return "file-" + System.currentTimeMillis();
        String cleaned = name.replace('/', '_').replace('\\', '_').replace(':', '_')
                .replace('*', '_').replace('?', '_').replace('"', '_')
                .replace('<', '_').replace('>', '_').replace('|', '_');
        if (cleaned.length() > 180) {
            int dot = cleaned.lastIndexOf('.');
            String ext = dot > 0 && cleaned.length() - dot <= 12 ? cleaned.substring(dot) : "";
            cleaned = cleaned.substring(0, 160) + ext;
        }
        return cleaned;
    }

    public static void finish(ContentResolver resolver, Uri uri) {
        ContentValues values = new ContentValues();
        values.put(MediaStore.MediaColumns.IS_PENDING, 0);
        resolver.update(uri, values, null, null);
    }

    public static void delete(ContentResolver resolver, Uri uri) {
        try {
            resolver.delete(uri, null, null);
        } catch (Exception ignored) {
        }
    }
}