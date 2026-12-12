using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;

namespace LanDrop
{
    /// <summary>局域网文件服务：HTTP 接口 + UDP 自动发现。</summary>
    public sealed class LanDropServer : IDisposable
    {
        public const int DiscoveryPort = 8849;
        public const string Version = "1.0.1";

        private HttpServer _http;
        private UdpClient _udp;
        private Thread _discoveryThread;
        private volatile bool _running;
        private string _indexHtml;

        public int Port { get; private set; }
        public string Root { get; private set; }
        public string AuthCode { get; private set; }
        public string DisplayName { get; set; }

        /// <summary>诊断日志。</summary>
        public event Action<string> Log;
        /// <summary>用户可见的传输记录，例如“手机 上传 照片.jpg · 2.1 MB”。</summary>
        public event Action<string> Activity;

        public bool Running { get { return _running; } }

        public LanDropServer()
        {
            DisplayName = Environment.MachineName;
            _indexHtml = LoadIndexHtml();
        }

        private static string LoadIndexHtml()
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream("LanDrop.index.html"))
                {
                    if (s == null) return "<h3>内置页面缺失</h3>";
                    using (StreamReader reader = new StreamReader(s, Encoding.UTF8))
                    {
                        return reader.ReadToEnd();
                    }
                }
            }
            catch (Exception ex)
            {
                return "<h3>内置页面读取失败: " + ex.Message + "</h3>";
            }
        }

        public void Start(int port, string root, string authCode)
        {
            if (_running) throw new InvalidOperationException("服务已在运行");
            if (string.IsNullOrEmpty(root)) throw new ArgumentException("共享文件夹不能为空");
            Directory.CreateDirectory(root);

            Port = port;
            Root = Path.GetFullPath(root);
            AuthCode = (authCode ?? "").Trim();

            HttpServer http = new HttpServer(port, Handle, LogLine);
            http.Start();
            _http = http;
            _running = true;

            try
            {
                UdpClient udp = new UdpClient();
                udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                udp.Client.Bind(new IPEndPoint(IPAddress.Any, DiscoveryPort));
                _udp = udp;
                _discoveryThread = new Thread(DiscoveryLoop);
                _discoveryThread.IsBackground = true;
                _discoveryThread.Name = "LanDropDiscovery";
                _discoveryThread.Start();

                Thread announceThread = new Thread(AnnounceLoop);
                announceThread.IsBackground = true;
                announceThread.Name = "LanDropAnnounce";
                announceThread.Start();
            }
            catch (Exception ex)
            {
                LogLine("自动发现端口不可用（不影响手动输入 IP）: " + ex.Message);
            }
        }

        public void Stop()
        {
            _running = false;
            if (_http != null)
            {
                _http.Dispose();
                _http = null;
            }
            try
            {
                if (_udp != null) _udp.Close();
            }
            catch (Exception) { }
            _udp = null;
        }

        public void Dispose()
        {
            Stop();
        }

        private void LogLine(string message)
        {
            Action<string> handler = Log;
            if (handler != null) handler(message);
        }

        private void RaiseActivity(string message)
        {
            Action<string> handler = Activity;
            if (handler != null) handler(message);
        }

        private void DiscoveryLoop()
        {
            UdpClient udp = _udp;
            IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
            while (_running && udp != null)
            {
                try
                {
                    byte[] data = udp.Receive(ref remote);
                    string text = Encoding.UTF8.GetString(data);
                    if (text.StartsWith("LANDROP_DISCOVER", StringComparison.Ordinal))
                    {
                        byte[] reply = Encoding.UTF8.GetBytes(AnnounceJson());
                        udp.Send(reply, reply.Length, remote);
                    }
                }
                catch (Exception)
                {
                    if (!_running) break;
                    Thread.Sleep(100);
                }
            }
        }

        /// <summary>主动广播“我在这里”，手机开热点、电脑当客户端时也能被自动发现。</summary>
        private void AnnounceLoop()
        {
            UdpClient udp = _udp;
            while (_running && udp != null)
            {
                try
                {
                    byte[] data = Encoding.UTF8.GetBytes(AnnounceJson());
                    SendBroadcast(udp, data);
                }
                catch (Exception) { }
                Thread.Sleep(2500);
            }
        }

        private string AnnounceJson()
        {
            return "{\"app\":\"LanDrop\",\"type\":\"announce\",\"version\":\"" + Version + "\",\"name\":\"" +
                   HttpUtil.JsonEscape(DisplayName) + "\",\"platform\":\"windows\",\"port\":" + Port +
                   ",\"auth\":" + (HasAuth() ? "true" : "false") + "}";
        }

        private static void SendBroadcast(UdpClient udp, byte[] data)
        {
            udp.EnableBroadcast = true;
            try
            {
                udp.Send(data, data.Length, new IPEndPoint(IPAddress.Broadcast, DiscoveryPort));
            }
            catch (Exception) { }

            try
            {
                foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (UnicastIPAddressInformation info in nic.GetIPProperties().UnicastAddresses)
                    {
                        if (info.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        IPAddress mask;
                        if (!TryGetMask(nic, info.Address, out mask)) continue;
                        IPAddress broadcast = GetBroadcast(info.Address, mask);
                        if (broadcast == null) continue;
                        try
                        {
                            udp.Send(data, data.Length, new IPEndPoint(broadcast, DiscoveryPort));
                        }
                        catch (Exception) { }
                    }
                }
            }
            catch (Exception) { }
        }

        private static bool TryGetMask(NetworkInterface nic, IPAddress address, out IPAddress mask)
        {
            mask = null;
            foreach (UnicastIPAddressInformation info in nic.GetIPProperties().UnicastAddresses)
            {
                if (!info.Address.Equals(address)) continue;
                if (info.IPv4Mask == null) continue;
                mask = info.IPv4Mask;
                return true;
            }
            return false;
        }

        private static IPAddress GetBroadcast(IPAddress address, IPAddress mask)
        {
            byte[] a = address.GetAddressBytes();
            byte[] m = mask.GetAddressBytes();
            if (a.Length != 4 || m.Length != 4) return null;
            byte[] result = new byte[4];
            for (int i = 0; i < 4; i++)
            {
                result[i] = (byte)(a[i] | (m[i] ^ 0xFF));
            }
            return new IPAddress(result);
        }

        private bool HasAuth()
        {
            return !string.IsNullOrEmpty(AuthCode);
        }

        // ---------------------------------------------------------------- 路由

        private HttpResponse Handle(HttpRequest req)
        {
            try
            {
                if (req.Method == "OPTIONS")
                {
                    HttpResponse options = new HttpResponse();
                    options.Status = 204;
                    options.ContentLength = 0;
                    options.AddHeader("Allow", "GET, HEAD, POST, OPTIONS");
                    return options;
                }

                if (req.Path == "/favicon.ico") return new HttpResponse { Status = 204, ContentLength = 0 };

                if (!Authorized(req))
                {
                    return HttpResponse.Text(403,
                        "<!doctype html><meta charset=utf-8><title>需要访问码</title>" +
                        "<body style='font-family:sans-serif;padding:40px;color:#333'>" +
                        "<h2>需要访问码</h2><p>请在电脑端「局域网快传」查看访问码，然后在地址后加上 <code>?key=访问码</code>。</p>",
                        "text/html; charset=utf-8");
                }

                if (req.Path == "/" || req.Path == "/index.html") return ServeIndex();

                switch (req.Path)
                {
                    case "/api/info": return HandleInfo();
                    case "/api/list": return HandleList(req);
                    case "/api/download": return HandleDownload(req);
                    case "/api/upload": return HandleUpload(req);
                    case "/api/mkdir": return HandleMkdir(req);
                    case "/api/delete": return HandleDelete(req);
                    case "/api/zip": return HandleZip(req);
                    default: return Error(404, "接口不存在: " + req.Path);
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                return Error(403, ex.Message);
            }
            catch (FileNotFoundException)
            {
                return Error(404, "文件不存在");
            }
            catch (DirectoryNotFoundException)
            {
                return Error(404, "文件夹不存在");
            }
            catch (IOException ex)
            {
                LogLine("IO 错误: " + ex.Message);
                return Error(500, "读写失败: " + ex.Message);
            }
            catch (Exception ex)
            {
                LogLine("服务器错误: " + ex);
                return Error(500, ex.Message);
            }
        }

        private bool Authorized(HttpRequest req)
        {
            if (!HasAuth()) return true;
            string key = req.Param("key");
            if (key == null) key = req.Header("X-Auth");
            return string.Equals(key, AuthCode, StringComparison.Ordinal);
        }

        private HttpResponse ServeIndex()
        {
            string html = _indexHtml
                .Replace("__SERVER_NAME__", HttpUtil.JsonEscape(DisplayName))
                .Replace("__AUTH_KEY__", HttpUtil.JsonEscape(AuthCode ?? ""))
                .Replace("__PORT__", Port.ToString());
            return HttpResponse.Text(200, html, "text/html; charset=utf-8");
        }

        private HttpResponse HandleInfo()
        {
            long free = 0;
            try
            {
                free = new DriveInfo(Path.GetPathRoot(Root)).AvailableFreeSpace;
            }
            catch (Exception) { }

            string json = "{\"app\":\"LanDrop\",\"version\":\"" + Version + "\",\"name\":\"" +
                          HttpUtil.JsonEscape(DisplayName) + "\",\"platform\":\"windows\",\"port\":" + Port +
                          ",\"auth\":" + (HasAuth() ? "true" : "false") + ",\"root\":\"" +
                          HttpUtil.JsonEscape(Root) + "\",\"free\":" + free + "}";
            return HttpResponse.Json(200, json);
        }

        private HttpResponse HandleList(HttpRequest req)
        {
            string rel = req.Param("path") ?? "";
            string abs = ResolvePath(rel);
            if (!Directory.Exists(abs)) return Error(404, "文件夹不存在");

            DirectoryInfo dir = new DirectoryInfo(abs);
            List<FileSystemInfo> items = new List<FileSystemInfo>();
            foreach (FileSystemInfo info in dir.EnumerateFileSystemInfos())
            {
                if ((info.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                if (string.Equals(info.Name, ".landrop-tmp", StringComparison.OrdinalIgnoreCase)) continue;
                items.Add(info);
            }
            items.Sort(delegate(FileSystemInfo a, FileSystemInfo b)
            {
                bool aDir = (a.Attributes & FileAttributes.Directory) != 0;
                bool bDir = (b.Attributes & FileAttributes.Directory) != 0;
                if (aDir != bDir) return aDir ? -1 : 1;
                return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });

            StringBuilder sb = new StringBuilder();
            sb.Append("{\"path\":\"").Append(HttpUtil.JsonEscape(NormalizeRel(rel))).Append("\",\"parent\":\"")
              .Append(HttpUtil.JsonEscape(ParentRel(rel))).Append("\",\"entries\":[");
            bool first = true;
            foreach (FileSystemInfo info in items)
            {
                bool isDir = (info.Attributes & FileAttributes.Directory) != 0;
                long size = 0;
                if (!isDir)
                {
                    try { size = ((FileInfo)info).Length; }
                    catch (Exception) { size = 0; }
                }
                if (!first) sb.Append(',');
                first = false;
                sb.Append("{\"name\":\"").Append(HttpUtil.JsonEscape(info.Name)).Append("\",\"dir\":")
                  .Append(isDir ? "true" : "false").Append(",\"size\":").Append(size)
                  .Append(",\"mtime\":").Append(ToUnixMs(info.LastWriteTimeUtc)).Append('}');
            }
            sb.Append("]}");
            return HttpResponse.Json(200, sb.ToString());
        }

        private HttpResponse HandleDownload(HttpRequest req)
        {
            string rel = req.Param("path") ?? "";
            string abs = ResolvePath(rel);
            FileInfo file = new FileInfo(abs);
            if (!file.Exists) return Error(404, "文件不存在");

            long total = file.Length;
            long start = 0;
            long end = total - 1;
            int status = 200;
            string range = req.Header("Range");
            if (!string.IsNullOrEmpty(range) && range.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
            {
                string spec = range.Substring(6).Split(',')[0].Trim();
                int dash = spec.IndexOf('-');
                if (dash >= 0)
                {
                    string from = spec.Substring(0, dash).Trim();
                    string to = spec.Substring(dash + 1).Trim();
                    if (from.Length == 0)
                    {
                        // bytes=-500：最后 500 字节
                        long suffix;
                        if (long.TryParse(to, out suffix) && suffix > 0)
                        {
                            start = Math.Max(0, total - suffix);
                            end = total - 1;
                        }
                    }
                    else
                    {
                        long.TryParse(from, out start);
                        if (to.Length > 0) long.TryParse(to, out end);
                        if (end >= total) end = total - 1;
                    }
                    if (start < 0 || start >= total || end < start)
                    {
                        HttpResponse bad = Error(416, "请求范围无效");
                        bad.AddHeader("Content-Range", "bytes */" + total);
                        return bad;
                    }
                    status = 206;
                }
            }

            long length = end - start + 1;
            string name = file.Name;
            string ascii = ToAsciiName(name);
            string encoded = HttpUtil.EncodeFileName(name);

            HttpResponse resp = new HttpResponse();
            resp.Status = status;
            resp.ContentType = "application/octet-stream";
            resp.ContentLength = length;
            resp.AddHeader("Content-Disposition", "attachment; filename=\"" + ascii + "\"; filename*=UTF-8''" + encoded);
            resp.AddHeader("Accept-Ranges", "bytes");
            if (status == 206) resp.AddHeader("Content-Range", "bytes " + start + "-" + end + "/" + total);
            resp.Body = delegate(Stream output)
            {
                using (FileStream fs = new FileStream(abs, FileMode.Open, FileAccess.Read, FileShare.Read, 131072))
                {
                    fs.Seek(start, SeekOrigin.Begin);
                    CopyExactly(fs, output, length);
                }
            };

            RaiseActivity(DescribeClient(req) + " (" + req.RemoteAddress + ") 下载 " + name + " · " + HttpUtil.HumanSize(length));
            return resp;
        }

        private HttpResponse HandleUpload(HttpRequest req)
        {
            if (req.Method != "POST") return Error(405, "请使用 POST 上传");
            if (req.Header("Content-Length") == null) return Error(411, "缺少 Content-Length");

            string relDir = req.Param("path") ?? "";
            string name = req.Param("name");
            if (string.IsNullOrEmpty(name)) return Error(400, "缺少文件名");
            name = Path.GetFileName(name);
            if (string.IsNullOrEmpty(name) || name == "." || name == ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                return Error(400, "文件名不合法");
            }

            string dir = ResolvePath(relDir);
            if (!Directory.Exists(dir)) return Error(404, "目标文件夹不存在");

            string target = UniquePath(Path.Combine(dir, name));
            long total = req.ContentLength;
            long written = 0;
            bool ok = false;
            try
            {
                using (FileStream fs = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072))
                {
                    byte[] buffer = new byte[131072];
                    while (written < total)
                    {
                        int want = (int)Math.Min(buffer.Length, total - written);
                        int n = req.Body.Read(buffer, 0, want);
                        if (n <= 0) break;
                        fs.Write(buffer, 0, n);
                        written += n;
                    }
                    fs.Flush();
                }
                ok = written == total;
            }
            finally
            {
                if (!ok)
                {
                    try { File.Delete(target); }
                    catch (Exception) { }
                }
            }

            if (!ok) return Error(400, "上传中断，已丢弃残缺文件");

            string saved = Path.GetFileName(target);
            RaiseActivity(DescribeClient(req) + " (" + req.RemoteAddress + ") 上传 " + saved + " · " + HttpUtil.HumanSize(written));
            return HttpResponse.Json(200, "{\"ok\":true,\"name\":\"" + HttpUtil.JsonEscape(saved) +
                                         "\",\"size\":" + written + "}");
        }

        private HttpResponse HandleMkdir(HttpRequest req)
        {
            if (req.Method != "POST") return Error(405, "请使用 POST");
            string rel = req.Param("path") ?? "";
            string name = req.Param("name");
            if (string.IsNullOrEmpty(name)) return Error(400, "缺少文件夹名");
            name = Path.GetFileName(name);
            if (string.IsNullOrEmpty(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return Error(400, "名称不合法");

            string dir = ResolvePath(rel);
            if (!Directory.Exists(dir)) return Error(404, "目标文件夹不存在");
            string target = Path.Combine(dir, name);
            if (Directory.Exists(target) || File.Exists(target)) return Error(409, "同名文件或文件夹已存在");
            Directory.CreateDirectory(target);
            RaiseActivity("新建文件夹 " + name);
            return HttpResponse.Json(200, "{\"ok\":true,\"name\":\"" + HttpUtil.JsonEscape(name) + "\"}");
        }

        private HttpResponse HandleDelete(HttpRequest req)
        {
            if (req.Method != "POST") return Error(405, "请使用 POST");
            string rel = req.Param("path");
            if (string.IsNullOrEmpty(rel)) return Error(400, "不能删除根目录");
            string abs = ResolvePath(rel);
            if (string.Equals(abs.TrimEnd('\\'), Root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                return Error(400, "不能删除根目录");
            }
            if (Directory.Exists(abs))
            {
                Directory.Delete(abs, true);
                RaiseActivity("删除文件夹 " + Path.GetFileName(abs));
            }
            else if (File.Exists(abs))
            {
                File.Delete(abs);
                RaiseActivity("删除文件 " + Path.GetFileName(abs));
            }
            else
            {
                return Error(404, "目标不存在");
            }
            return HttpResponse.Json(200, "{\"ok\":true}");
        }

        private HttpResponse HandleZip(HttpRequest req)
        {
            string rel = req.Param("path") ?? "";
            string abs = ResolvePath(rel);
            if (!Directory.Exists(abs)) return Error(404, "文件夹不存在");

            string folderName = new DirectoryInfo(abs).Name;
            if (string.IsNullOrEmpty(folderName)) folderName = "共享文件夹";
            string temp = CreateZipTempPath(abs);
            try
            {
                ZipFile.CreateFromDirectory(abs, temp, CompressionLevel.Fastest, false, Encoding.UTF8);
            }
            catch (Exception)
            {
                try { File.Delete(temp); }
                catch (Exception) { }
                throw;
            }

            FileInfo tempFile = new FileInfo(temp);
            long length = tempFile.Length;
            string zipName = folderName + ".zip";
            HttpResponse resp = new HttpResponse();
            resp.ContentType = "application/zip";
            resp.ContentLength = length;
            resp.AddHeader("Content-Disposition", "attachment; filename=\"" + ToAsciiName(zipName) +
                                                  "\"; filename*=UTF-8''" + HttpUtil.EncodeFileName(zipName));
            resp.Body = delegate(Stream output)
            {
                try
                {
                    using (FileStream fs = new FileStream(temp, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        CopyExactly(fs, output, length);
                    }
                }
                finally
                {
                    try { File.Delete(temp); }
                    catch (Exception) { }
                }
            };
            RaiseActivity(DescribeClient(req) + " 下载文件夹 " + folderName + " · " + HttpUtil.HumanSize(length));
            return resp;
        }

        // ---------------------------------------------------------------- 工具

        private static void CopyExactly(Stream source, Stream target, long count)
        {
            byte[] buffer = new byte[131072];
            long remaining = count;
            while (remaining > 0)
            {
                int want = (int)Math.Min(buffer.Length, remaining);
                int n = source.Read(buffer, 0, want);
                if (n <= 0) throw new IOException("读取源文件失败");
                target.Write(buffer, 0, n);
                remaining -= n;
            }
        }

        private static long ToUnixMs(DateTime utc)
        {
            DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            return (long)(utc - epoch).TotalMilliseconds;
        }

        private static string ToAsciiName(string name)
        {
            StringBuilder sb = new StringBuilder(name.Length);
            foreach (char c in name)
            {
                sb.Append(c < 128 && c > 31 ? c : '_');
            }
            return sb.ToString().Replace('"', '_').Replace('\\', '_');
        }

        private string DescribeClient(HttpRequest req)
        {
            string ua = req.Header("User-Agent") ?? "";
            if (ua.IndexOf("LanDrop-Android", StringComparison.OrdinalIgnoreCase) >= 0) return "手机";
            if (ua.IndexOf("Windows", StringComparison.OrdinalIgnoreCase) >= 0) return "电脑";
            if (ua.IndexOf("Mozilla", StringComparison.OrdinalIgnoreCase) >= 0) return "浏览器";
            return "客户端";
        }

        private string NormalizeRel(string rel)
        {
            if (string.IsNullOrEmpty(rel)) return "";
            string normalized = rel.Replace('\\', '/').Trim('/');
            while (normalized.StartsWith("./", StringComparison.Ordinal)) normalized = normalized.Substring(2);
            return normalized;
        }

        private string ParentRel(string rel)
        {
            string normalized = NormalizeRel(rel);
            int slash = normalized.LastIndexOf('/');
            return slash < 0 ? "" : normalized.Substring(0, slash);
        }

        /// <summary>把相对路径解析为共享目录下的绝对路径，拒绝跳出共享目录。</summary>
        public string ResolvePath(string rel)
        {
            string normalized = NormalizeRel(rel);
            string rootFull = Root.TrimEnd(Path.DirectorySeparatorChar);
            string combined = normalized.Length == 0
                ? rootFull
                : Path.Combine(rootFull, normalized.Replace('/', Path.DirectorySeparatorChar));
            string full = Path.GetFullPath(combined);
            string guard = rootFull + Path.DirectorySeparatorChar;
            if (!full.Equals(rootFull, StringComparison.OrdinalIgnoreCase) &&
                !full.StartsWith(guard, StringComparison.OrdinalIgnoreCase))
            {
                throw new UnauthorizedAccessException("路径超出共享文件夹范围");
            }
            return full;
        }

        private static string UniquePath(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return path;
            string dir = Path.GetDirectoryName(path);
            string baseName = Path.GetFileNameWithoutExtension(path);
            string ext = Path.GetExtension(path);
            for (int i = 1; i < 10000; i++)
            {
                string candidate = Path.Combine(dir, baseName + " (" + i + ")" + ext);
                if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
            }
            return Path.Combine(dir, baseName + " (" + DateTime.Now.Ticks + ")" + ext);
        }

        private string CreateZipTempPath(string zipTarget)
        {
            string root = Root.TrimEnd(Path.DirectorySeparatorChar);
            string target = Path.GetFullPath(zipTarget).TrimEnd(Path.DirectorySeparatorChar);
            bool zippingRoot = string.Equals(target, root, StringComparison.OrdinalIgnoreCase);
            List<string> candidates = new List<string>();
            if (!zippingRoot) candidates.Add(Path.Combine(root, ".landrop-tmp"));
            candidates.Add(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LanDrop", "cache"));
            candidates.Add(Path.Combine(Path.GetTempPath(), "LanDrop"));

            foreach (string dir in candidates)
            {
                try
                {
                    Directory.CreateDirectory(dir);
                    return Path.Combine(dir, "zip-" + Guid.NewGuid().ToString("N") + ".zip");
                }
                catch (Exception) { }
            }
            throw new IOException("没有可用的临时目录，无法打包文件夹");
        }

        private static HttpResponse Error(int status, string message)
        {
            return HttpResponse.Json(status, "{\"error\":\"" + HttpUtil.JsonEscape(message) + "\"}");
        }
    }
}