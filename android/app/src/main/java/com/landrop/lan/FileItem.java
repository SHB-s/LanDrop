package com.landrop.lan;

import org.json.JSONArray;
import org.json.JSONObject;

import java.util.ArrayList;
import java.util.List;

/** 电脑上的一个文件或文件夹。 */
public final class FileItem {
    public final String name;
    public final boolean dir;
    public final long size;
    public final long mtime;

    public FileItem(String name, boolean dir, long size, long mtime) {
        this.name = name;
        this.dir = dir;
        this.size = size;
        this.mtime = mtime;
    }

    public static List<FileItem> parseList(JSONObject response) throws Exception {
        List<FileItem> result = new ArrayList<>();
        JSONArray entries = response.optJSONArray("entries");
        if (entries == null) return result;
        for (int i = 0; i < entries.length(); i++) {
            JSONObject item = entries.getJSONObject(i);
            result.add(new FileItem(
                    item.optString("name"),
                    item.optBoolean("dir", false),
                    item.optLong("size", 0),
                    item.optLong("mtime", 0)));
        }
        return result;
    }

    public static String humanSize(long bytes) {
        if (bytes < 1024) return bytes + " B";
        double value = bytes / 1024.0;
        if (value < 1024) return String.format(java.util.Locale.US, "%.1f KB", value);
        value /= 1024.0;
        if (value < 1024) return String.format(java.util.Locale.US, "%.1f MB", value);
        value /= 1024.0;
        if (value < 1024) return String.format(java.util.Locale.US, "%.2f GB", value);
        return String.format(java.util.Locale.US, "%.2f TB", value / 1024.0);
    }

    public static String formatTime(long millis) {
        java.text.SimpleDateFormat format = new java.text.SimpleDateFormat("yyyy-MM-dd HH:mm", java.util.Locale.CHINA);
        return format.format(new java.util.Date(millis));
    }
}