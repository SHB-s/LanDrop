package com.landrop.lan;

import org.json.JSONObject;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.io.UnsupportedEncodingException;
import java.net.HttpURLConnection;
import java.net.URL;
import java.net.URLEncoder;
import java.nio.charset.StandardCharsets;

/** 与电脑端 HTTP 服务通信。所有方法都会阻塞，需在后台线程调用。 */
public final class LanApi {

    public interface Progress {
        void onProgress(long done, long total);
    }

    /** 用于取消传输：disconnect 会把正在读写的 socket 一起断开。 */
    public static final class CancelToken {
        private volatile boolean canceled;
        private volatile HttpURLConnection connection;

        public void cancel() {
            canceled = true;
            HttpURLConnection current = connection;
            if (current != null) {
                try {
                    current.disconnect();
                } catch (Exception ignored) {
                }
            }
        }

        public boolean isCanceled() {
            return canceled;
        }
    }

    public static class ApiException extends Exception {
        public final int status;

        public ApiException(int status, String message) {
            super(message);
            this.status = status;
        }
    }

    private static final int BUFFER = 64 * 1024;
    private static final long REPORT_STEP = 256 * 1024;

    private LanApi() {
    }

    public static String encode(String value) {
        try {
            return URLEncoder.encode(value == null ? "" : value, "UTF-8");
        } catch (UnsupportedEncodingException e) {
            return "";
        }
    }

    private static HttpURLConnection open(String host, int port, String pathAndQuery, String code, String method)
            throws IOException {
        URL url = new URL("http", host, port, pathAndQuery);
        HttpURLConnection connection = (HttpURLConnection) url.openConnection();
        connection.setRequestMethod(method);
        connection.setConnectTimeout(6000);
        connection.setReadTimeout(30000);
        connection.setRequestProperty("User-Agent", "LanDrop-Android/1.0");
        connection.setRequestProperty("Accept", "application/json");
        if (code != null && !code.isEmpty()) {
            connection.setRequestProperty("X-Auth", code);
        }
        return connection;
    }

    public static JSONObject info(String host, int port, String code) throws IOException, ApiException {
        return simpleRequest(host, port, "/api/info?t=" + System.currentTimeMillis(), code, "GET");
    }

    public static JSONObject list(String host, int port, String code, String path)
            throws IOException, ApiException {
        return simpleRequest(host, port, "/api/list?path=" + encode(path), code, "GET");
    }

    public static JSONObject mkdir(String host, int port, String code, String path, String name)
            throws IOException, ApiException {
        return simpleRequest(host, port, "/api/mkdir?path=" + encode(path) + "&name=" + encode(name), code, "POST");
    }

    public static JSONObject delete(String host, int port, String code, String path)
            throws IOException, ApiException {
        return simpleRequest(host, port, "/api/delete?path=" + encode(path), code, "POST");
    }

    private static JSONObject simpleRequest(String host, int port, String pathAndQuery, String code, String method)
            throws IOException, ApiException {
        HttpURLConnection connection = open(host, port, pathAndQuery, code, method);
        try {
            int status = connection.getResponseCode();
            InputStream stream = status >= 400 ? connection.getErrorStream() : connection.getInputStream();
            String body = readAll(stream);
            if (status >= 400) {
                throw new ApiException(status, extractError(body, status));
            }
            return new JSONObject(body);
        } catch (org.json.JSONException e) {
            throw new IOException("电脑端返回的数据无法解析：" + e.getMessage());
        } finally {
            connection.disconnect();
        }
    }

    /** 上传一个文件（已知长度的流）。 */
    public static JSONObject upload(String host, int port, String code, String remoteDir, String name,
                                    InputStream source, long length, Progress progress, CancelToken token)
            throws IOException, ApiException {
        HttpURLConnection connection = open(host, port,
                "/api/upload?path=" + encode(remoteDir) + "&name=" + encode(name), code, "POST");
        if (token != null) token.connection = connection;
        try {
            connection.setDoOutput(true);
            connection.setFixedLengthStreamingMode(length);
            connection.setRequestProperty("Content-Type", "application/octet-stream");

            OutputStream out = connection.getOutputStream();
            byte[] buffer = new byte[BUFFER];
            long done = 0;
            long lastReport = 0;
            while (done < length) {
                if (token != null && token.isCanceled()) throw new IOException("已取消");
                int want = (int) Math.min(buffer.length, length - done);
                int read = source.read(buffer, 0, want);
                if (read < 0) throw new IOException("文件读取提前结束");
                out.write(buffer, 0, read);
                done += read;
                if (progress != null && (done - lastReport >= REPORT_STEP || done == length)) {
                    progress.onProgress(done, length);
                    lastReport = done;
                }
            }
            out.flush();
            out.close();

            int status = connection.getResponseCode();
            String body = readAll(status >= 400 ? connection.getErrorStream() : connection.getInputStream());
            if (status >= 400) throw new ApiException(status, extractError(body, status));
            try {
                return new JSONObject(body);
            } catch (org.json.JSONException e) {
                throw new IOException("上传响应无法解析");
            }
        } finally {
            if (token != null) token.connection = null;
            connection.disconnect();
        }
    }

    /** 把电脑上的文件写入 output。 */
    public static void download(String host, int port, String code, String remotePath, OutputStream output,
                                Progress progress, CancelToken token) throws IOException, ApiException {
        HttpURLConnection connection = open(host, port, "/api/download?path=" + encode(remotePath), code, "GET");
        if (token != null) token.connection = connection;
        try {
            int status = connection.getResponseCode();
            if (status >= 400) {
                throw new ApiException(status, extractError(readAll(connection.getErrorStream()), status));
            }
            long total = connection.getContentLengthLong();
            InputStream in = connection.getInputStream();
            byte[] buffer = new byte[BUFFER];
            long done = 0;
            long lastReport = 0;
            while (true) {
                if (token != null && token.isCanceled()) throw new IOException("已取消");
                int read = in.read(buffer);
                if (read < 0) break;
                output.write(buffer, 0, read);
                done += read;
                if (progress != null && (done - lastReport >= REPORT_STEP || (total > 0 && done >= total))) {
                    progress.onProgress(done, total);
                    lastReport = done;
                }
            }
            output.flush();
        } finally {
            if (token != null) token.connection = null;
            connection.disconnect();
        }
    }

    private static String readAll(InputStream stream) throws IOException {
        if (stream == null) return "";
        ByteArrayOutputStream buffer = new ByteArrayOutputStream();
        byte[] chunk = new byte[8192];
        int read;
        while ((read = stream.read(chunk)) >= 0) {
            buffer.write(chunk, 0, read);
        }
        stream.close();
        return new String(buffer.toByteArray(), StandardCharsets.UTF_8);
    }

    private static String extractError(String body, int status) {
        try {
            JSONObject json = new JSONObject(body);
            String message = json.optString("error");
            if (message != null && !message.isEmpty()) return message;
        } catch (Exception ignored) {
        }
        if (status == 403) return "访问码不正确，或电脑端不允许访问";
        if (status == 404) return "文件或文件夹不存在";
        return "电脑端返回 " + status;
    }
}