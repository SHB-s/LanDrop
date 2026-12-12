using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace LanDrop
{
    /// <summary>请求上下文：一条完整的 HTTP 请求。</summary>
    internal sealed class HttpRequest
    {
        public string Method = "GET";
        public string RawTarget = "/";
        public string Path = "/";
        public string RawQuery = "";
        public string Version = "HTTP/1.1";
        public string RemoteAddress = "";
        public Dictionary<string, string> Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> Query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public long ContentLength;
        public Stream Body;
        public bool KeepAlive = true;

        public string Header(string name)
        {
            string value;
            return Headers.TryGetValue(name, out value) ? value : null;
        }

        public string Param(string name)
        {
            string value;
            return Query.TryGetValue(name, out value) ? value : null;
        }
    }

    /// <summary>响应：由 Body 回调在发送阶段写数据，避免一次性占内存。</summary>
    internal sealed class HttpResponse
    {
        public int Status = 200;
        public string ContentType = "application/json; charset=utf-8";
        public long ContentLength;
        public Action<Stream> Body;
        public List<KeyValuePair<string, string>> ExtraHeaders = new List<KeyValuePair<string, string>>();

        public void AddHeader(string name, string value)
        {
            ExtraHeaders.Add(new KeyValuePair<string, string>(name, value));
        }

        public static HttpResponse Json(int status, string json)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            HttpResponse r = new HttpResponse();
            r.Status = status;
            r.ContentType = "application/json; charset=utf-8";
            r.ContentLength = bytes.Length;
            r.Body = delegate(Stream s) { s.Write(bytes, 0, bytes.Length); };
            return r;
        }

        public static HttpResponse Text(int status, string text, string contentType)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            HttpResponse r = new HttpResponse();
            r.Status = status;
            r.ContentType = contentType;
            r.ContentLength = bytes.Length;
            r.Body = delegate(Stream s) { s.Write(bytes, 0, bytes.Length); };
            return r;
        }
    }

    /// <summary>只允许读取 Content-Length 范围内字节的流包装。</summary>
    internal sealed class LimitedStream : Stream
    {
        private readonly Stream _inner;
        private long _remaining;

        public LimitedStream(Stream inner, long length)
        {
            _inner = inner;
            _remaining = length;
        }

        public long Remaining { get { return _remaining; } }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_remaining <= 0) return 0;
            if (count > _remaining) count = (int)_remaining;
            int n = _inner.Read(buffer, offset, count);
            if (n > 0) _remaining -= n;
            return n;
        }

        public void Drain()
        {
            byte[] buf = new byte[16384];
            while (_remaining > 0)
            {
                int n = Read(buf, 0, buf.Length);
                if (n <= 0) break;
            }
        }

        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return false; } }
        public override long Length { get { throw new NotSupportedException(); } }
        public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
        public override void SetLength(long value) { throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
    }

    /// <summary>极简 HTTP/1.1 服务器（TCP 实现，无需管理员权限绑定端口）。</summary>
    internal sealed class HttpServer : IDisposable
    {
        private readonly int _port;
        private readonly Func<HttpRequest, HttpResponse> _handler;
        private readonly Action<string> _log;
        private readonly Semaphore _slots = new Semaphore(24, 24);
        private TcpListener _listener;
        private volatile bool _running;
        private Thread _acceptThread;

        public HttpServer(int port, Func<HttpRequest, HttpResponse> handler, Action<string> log)
        {
            _port = port;
            _handler = handler;
            _log = log;
        }

        public void Start()
        {
            _listener = new TcpListener(IPAddress.Any, _port);
            _listener.Start(128);
            _running = true;
            _acceptThread = new Thread(AcceptLoop);
            _acceptThread.IsBackground = true;
            _acceptThread.Name = "LanDropHttpAccept";
            _acceptThread.Start();
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                TcpClient client = null;
                try
                {
                    client = _listener.AcceptTcpClient();
                }
                catch (Exception)
                {
                    if (!_running) break;
                    Thread.Sleep(50);
                    continue;
                }

                _slots.WaitOne();
                ThreadPool.QueueUserWorkItem(delegate(object state)
                {
                    try
                    {
                        HandleClient((TcpClient)state);
                    }
                    catch (Exception ex)
                    {
                        _log("连接异常: " + ex.Message);
                    }
                    finally
                    {
                        try { _slots.Release(); }
                        catch (Exception) { }
                    }
                }, client);
            }
        }

        private void HandleClient(TcpClient client)
        {
            using (client)
            {
                client.NoDelay = true;
                client.ReceiveTimeout = 60000;
                client.SendTimeout = 120000;
                NetworkStream net = client.GetStream();
                BufferedStream input = new BufferedStream(net, 32768);

                while (_running)
                {
                    string line = ReadLine(input);
                    if (line == null) break;
                    if (line.Length == 0) continue; // 容忍请求前的空行

                    string[] parts = line.Split(' ');
                    if (parts.Length < 2)
                    {
                        WritePlain(net, 400, "Bad Request");
                        break;
                    }

                    HttpRequest req = new HttpRequest();
                    req.Method = parts[0].ToUpperInvariant();
                    req.RawTarget = parts[1];
                    req.Version = parts.Length > 2 ? parts[2] : "HTTP/1.1";
                    IPEndPoint remote = client.Client.RemoteEndPoint as IPEndPoint;
                    req.RemoteAddress = remote == null ? "?" : remote.Address.ToString();

                    string headerLine;
                    while ((headerLine = ReadLine(input)) != null && headerLine.Length > 0)
                    {
                        int idx = headerLine.IndexOf(':');
                        if (idx > 0)
                        {
                            req.Headers[headerLine.Substring(0, idx).Trim()] = headerLine.Substring(idx + 1).Trim();
                        }
                    }

                    long contentLength = 0;
                    string cl = req.Header("Content-Length");
                    if (cl != null) long.TryParse(cl, NumberStyles.Integer, CultureInfo.InvariantCulture, out contentLength);
                    req.ContentLength = contentLength;

                    string connection = req.Header("Connection");
                    req.KeepAlive = req.Version == "HTTP/1.0"
                        ? string.Equals(connection, "keep-alive", StringComparison.OrdinalIgnoreCase)
                        : !string.Equals(connection, "close", StringComparison.OrdinalIgnoreCase);

                    // 解析目标地址：/path?query
                    string target = req.RawTarget;
                    if (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                        target.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    {
                        int slash = target.IndexOf('/', target.IndexOf("://", StringComparison.Ordinal) + 3);
                        target = slash >= 0 ? target.Substring(slash) : "/";
                    }
                    int qmark = target.IndexOf('?');
                    string pathPart = qmark >= 0 ? target.Substring(0, qmark) : target;
                    req.RawQuery = qmark >= 0 ? target.Substring(qmark + 1) : "";
                    req.Path = HttpUtil.Unescape(pathPart, false);
                    if (req.Path.Length == 0) req.Path = "/";
                    foreach (KeyValuePair<string, string> kv in HttpUtil.ParseQuery(req.RawQuery))
                    {
                        req.Query[kv.Key] = kv.Value;
                    }

                    if (string.Equals(req.Header("Expect"), "100-continue", StringComparison.OrdinalIgnoreCase))
                    {
                        byte[] cont = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                        net.Write(cont, 0, cont.Length);
                        net.Flush();
                    }

                    LimitedStream body = new LimitedStream(input, contentLength);
                    req.Body = body;

                    HttpResponse resp;
                    try
                    {
                        resp = _handler(req);
                    }
                    catch (Exception ex)
                    {
                        _log("处理请求出错 " + req.Method + " " + req.Path + ": " + ex.Message);
                        resp = HttpResponse.Json(500, "{\"error\":\"" + HttpUtil.JsonEscape(ex.Message) + "\"}");
                    }

                    try
                    {
                        body.Drain();
                    }
                    catch (Exception)
                    {
                        break;
                    }

                    bool keepAlive = req.KeepAlive && resp.Status != 500 && _running;
                    WriteResponse(net, req, resp, keepAlive);
                    if (!keepAlive) break;
                }
            }
        }

        private static void WriteResponse(Stream net, HttpRequest req, HttpResponse resp, bool keepAlive)
        {
            StringBuilder sb = new StringBuilder(256);
            sb.Append("HTTP/1.1 ").Append(resp.Status).Append(' ').Append(HttpUtil.StatusText(resp.Status)).Append("\r\n");
            sb.Append("Server: LanDrop/1.0\r\n");
            sb.Append("Date: ").Append(DateTime.UtcNow.ToString("r", CultureInfo.InvariantCulture)).Append("\r\n");
            sb.Append("Content-Type: ").Append(resp.ContentType).Append("\r\n");
            sb.Append("Content-Length: ").Append(resp.ContentLength.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            sb.Append("Connection: ").Append(keepAlive ? "keep-alive" : "close").Append("\r\n");
            sb.Append("Cache-Control: no-store\r\n");
            sb.Append("Access-Control-Allow-Origin: *\r\n");
            sb.Append("Access-Control-Allow-Headers: X-Auth, Content-Type\r\n");
            foreach (KeyValuePair<string, string> h in resp.ExtraHeaders)
            {
                sb.Append(h.Key).Append(": ").Append(h.Value).Append("\r\n");
            }
            sb.Append("\r\n");

            byte[] head = Encoding.UTF8.GetBytes(sb.ToString());
            net.Write(head, 0, head.Length);
            if (!string.Equals(req.Method, "HEAD", StringComparison.OrdinalIgnoreCase) && resp.Body != null)
            {
                resp.Body(net);
            }
            net.Flush();
        }

        private static void WritePlain(Stream net, int status, string message)
        {
            byte[] body = Encoding.UTF8.GetBytes(message);
            string head = "HTTP/1.1 " + status + " " + HttpUtil.StatusText(status) + "\r\n" +
                          "Content-Type: text/plain; charset=utf-8\r\n" +
                          "Content-Length: " + body.Length + "\r\n" +
                          "Connection: close\r\n\r\n";
            byte[] headBytes = Encoding.UTF8.GetBytes(head);
            net.Write(headBytes, 0, headBytes.Length);
            net.Write(body, 0, body.Length);
            net.Flush();
        }

        private static string ReadLine(Stream stream)
        {
            List<byte> bytes = new List<byte>(128);
            while (true)
            {
                int b = stream.ReadByte();
                if (b < 0) return bytes.Count == 0 ? null : Encoding.UTF8.GetString(bytes.ToArray());
                if (b == '\n')
                {
                    if (bytes.Count > 0 && bytes[bytes.Count - 1] == (byte)'\r') bytes.RemoveAt(bytes.Count - 1);
                    return Encoding.UTF8.GetString(bytes.ToArray());
                }
                bytes.Add((byte)b);
                if (bytes.Count > 16384) throw new IOException("请求头过长");
            }
        }

        public void Dispose()
        {
            _running = false;
            try
            {
                if (_listener != null) _listener.Stop();
            }
            catch (Exception) { }
            _listener = null;
        }
    }

    internal static class HttpUtil
    {
        public static readonly Encoding Latin1 = Encoding.GetEncoding(28591);

        public static string Unescape(string value, bool plusAsSpace)
        {
            if (string.IsNullOrEmpty(value)) return "";
            List<byte> bytes = new List<byte>(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '%' && i + 2 < value.Length)
                {
                    int hi = HexValue(value[i + 1]);
                    int lo = HexValue(value[i + 2]);
                    if (hi >= 0 && lo >= 0)
                    {
                        bytes.Add((byte)((hi << 4) | lo));
                        i += 2;
                        continue;
                    }
                }
                if (c == '+' && plusAsSpace)
                {
                    bytes.Add(0x20);
                    continue;
                }
                byte[] encoded = Encoding.UTF8.GetBytes(c.ToString());
                bytes.AddRange(encoded);
            }
            return Encoding.UTF8.GetString(bytes.ToArray());
        }

        private static int HexValue(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        public static IEnumerable<KeyValuePair<string, string>> ParseQuery(string query)
        {
            List<KeyValuePair<string, string>> result = new List<KeyValuePair<string, string>>();
            if (string.IsNullOrEmpty(query)) return result;
            string[] pairs = query.Split('&');
            foreach (string pair in pairs)
            {
                if (pair.Length == 0) continue;
                int eq = pair.IndexOf('=');
                string key = eq >= 0 ? pair.Substring(0, eq) : pair;
                string val = eq >= 0 ? pair.Substring(eq + 1) : "";
                result.Add(new KeyValuePair<string, string>(Unescape(key, true), Unescape(val, true)));
            }
            return result;
        }

        public static string JsonEscape(string value)
        {
            if (value == null) return "";
            StringBuilder sb = new StringBuilder(value.Length + 8);
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ' || c == '\u2028' || c == '\u2029')
                        {
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            return sb.ToString();
        }

        public static string StatusText(int status)
        {
            switch (status)
            {
                case 200: return "OK";
                case 201: return "Created";
                case 204: return "No Content";
                case 206: return "Partial Content";
                case 400: return "Bad Request";
                case 401: return "Unauthorized";
                case 403: return "Forbidden";
                case 404: return "Not Found";
                case 405: return "Method Not Allowed";
                case 409: return "Conflict";
                case 411: return "Length Required";
                case 413: return "Payload Too Large";
                case 416: return "Range Not Satisfiable";
                case 500: return "Internal Server Error";
                default: return "OK";
            }
        }

        public static string HumanSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            double v = bytes / 1024.0;
            if (v < 1024) return v.ToString("0.0", CultureInfo.InvariantCulture) + " KB";
            v /= 1024.0;
            if (v < 1024) return v.ToString("0.0", CultureInfo.InvariantCulture) + " MB";
            v /= 1024.0;
            if (v < 1024) return v.ToString("0.00", CultureInfo.InvariantCulture) + " GB";
            return (v / 1024.0).ToString("0.00", CultureInfo.InvariantCulture) + " TB";
        }

        public static string EncodeFileName(string name)
        {
            // RFC 5987：filename*=UTF-8''...
            StringBuilder sb = new StringBuilder();
            byte[] bytes = Encoding.UTF8.GetBytes(name);
            foreach (byte b in bytes)
            {
                char c = (char)b;
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') ||
                    c == '-' || c == '.' || c == '_' || c == '~')
                {
                    sb.Append(c);
                }
                else
                {
                    sb.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
                }
            }
            return sb.ToString();
        }
    }
}