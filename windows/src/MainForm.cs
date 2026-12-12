using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Windows.Forms;

namespace LanDrop
{
    public sealed class MainForm : Form
    {
        private static readonly Color Accent = Color.FromArgb(47, 111, 237);
        private static readonly Color AccentDark = Color.FromArgb(27, 79, 192);
        private static readonly Color PageBg = Color.FromArgb(244, 246, 250);
        private static readonly Color Ink = Color.FromArgb(28, 36, 52);
        private static readonly Color Muted = Color.FromArgb(107, 120, 144);
        private static readonly Color LineColor = Color.FromArgb(227, 233, 242);
        private static readonly Color SoftBg = Color.FromArgb(238, 242, 250);
        private static readonly Color SoftHover = Color.FromArgb(226, 234, 247);

        private readonly string _settingsPath;
        private LanDropServer _server;

        private Panel _statusCard;
        private Panel _dot;
        private Label _statusLabel;
        private Label _subLabel;
        private Label _addrLabel;
        private Button _copyButton;
        private Button _browserButton;
        private Button _openFolderButton;

        private TextBox _folderBox;
        private TextBox _portBox;
        private TextBox _authBox;
        private Button _startButton;
        private Button _pickFolderButton;
        private Button _firewallButton;
        private Label _hintLabel;

        private TextBox _logBox;
        private Button _clearButton;
        private Timer _netTimer;
        private string _currentAddress = "";
        private string _displayName = "";

        public MainForm()
        {
            Icon = LoadAppIcon();
            Text = "局域网快传 · Windows 端";
            BackColor = PageBg;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            ClientSize = new Size(860, 690);
            MinimumSize = new Size(720, 590);
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            AllowDrop = true;
            _settingsPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LanDrop", "settings.ini");

            BuildUi();
            LoadSettings();
            FormClosing += OnFormClosing;
            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;
            WriteTrace("[ctor] MainForm 构造完成");
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            WriteTrace("[ui] OnLoad 触发");
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            WriteTrace("[ui] OnShown 触发");
            StartServer(true);
        }

        private static Icon LoadAppIcon()
        {
            try
            {
                return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch (Exception)
            {
                return null;
            }
        }

        // ------------------------------------------------------------ 界面构建

        private void BuildUi()
        {
            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 92;
            header.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (LinearGradientBrush brush = new LinearGradientBrush(
                    header.ClientRectangle, Color.FromArgb(22, 60, 140), Color.FromArgb(58, 124, 245), 0f))
                {
                    e.Graphics.FillRectangle(brush, header.ClientRectangle);
                }
            };

            Label title = new Label();
            title.Text = "局域网快传";
            title.Font = new Font("Microsoft YaHei UI", 19f, FontStyle.Bold);
            title.ForeColor = Color.White;
            title.AutoSize = true;
            title.Location = new Point(24, 18);
            title.BackColor = Color.Transparent;
            header.Controls.Add(title);

            Label subtitle = new Label();
            subtitle.Text = "Windows 端 v1.0.1 · 手机与电脑之间传文件，只走家里的 Wi-Fi / 路由器，不经过互联网";
            subtitle.Font = new Font("Microsoft YaHei UI", 9.5f);
            subtitle.ForeColor = Color.FromArgb(205, 223, 255);
            subtitle.AutoSize = true;
            subtitle.Location = new Point(26, 58);
            subtitle.BackColor = Color.Transparent;
            header.Controls.Add(subtitle);

            Panel body = new Panel();
            body.Dock = DockStyle.Fill;
            body.Padding = new Padding(18, 16, 18, 16);
            body.BackColor = PageBg;

            // 1) 传输记录卡片（Fill，先加入）
            Panel logCard = MakeCard();
            logCard.Dock = DockStyle.Fill;

            Panel logHeader = new Panel();
            logHeader.Dock = DockStyle.Top;
            logHeader.Height = 46;
            logHeader.BackColor = Color.White;

            Label logTitle = new Label();
            logTitle.Text = "传输记录";
            logTitle.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
            logTitle.ForeColor = Ink;
            logTitle.AutoSize = true;
            logTitle.Location = new Point(18, 14);
            logHeader.Controls.Add(logTitle);

            _clearButton = MakeButton("清空", false);
            _clearButton.Size = new Size(64, 28);
            _clearButton.Location = new Point(600, 10);
            _clearButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _clearButton.Click += delegate { _logBox.Clear(); };
            logHeader.Controls.Add(_clearButton);
            logHeader.Resize += delegate
            {
                _clearButton.Location = new Point(logHeader.Width - _clearButton.Width - 18, 10);
            };

            Panel logBody = new Panel();
            logBody.Dock = DockStyle.Fill;
            logBody.Padding = new Padding(18, 0, 18, 14);
            logBody.BackColor = Color.White;

            _logBox = new TextBox();
            _logBox.Multiline = true;
            _logBox.ReadOnly = true;
            _logBox.ScrollBars = ScrollBars.Vertical;
            _logBox.BorderStyle = BorderStyle.None;
            _logBox.BackColor = Color.White;
            _logBox.ForeColor = Color.FromArgb(52, 63, 84);
            _logBox.Font = new Font("Microsoft YaHei UI", 9.5f);
            _logBox.Dock = DockStyle.Fill;
            logBody.Controls.Add(_logBox);

            logCard.Controls.Add(logBody);
            logCard.Controls.Add(logHeader);

            // 2) 设置卡片
            Panel settings = MakeCard();
            settings.Dock = DockStyle.Top;
            settings.Height = 196;

            Label folderLabel = MakeLabel("共享文件夹", Ink, 9.5f);
            folderLabel.Location = new Point(20, 30);
            settings.Controls.Add(folderLabel);

            _folderBox = MakeTextBox();
            _folderBox.Location = new Point(128, 25);
            _folderBox.Height = 28;
            settings.Controls.Add(_folderBox);

            _pickFolderButton = MakeButton("选择", false);
            _pickFolderButton.Size = new Size(62, 30);
            _pickFolderButton.Click += delegate { PickFolder(); };
            settings.Controls.Add(_pickFolderButton);

            _openFolderButton = MakeButton("打开", false);
            _openFolderButton.Size = new Size(62, 30);
            _openFolderButton.Click += delegate { OpenShareFolder(); };
            settings.Controls.Add(_openFolderButton);

            Label portLabel = MakeLabel("端口", Ink, 9.5f);
            portLabel.Location = new Point(20, 78);
            settings.Controls.Add(portLabel);

            _portBox = MakeTextBox();
            _portBox.Location = new Point(128, 73);
            _portBox.Size = new Size(72, 26);
            _portBox.TextAlign = HorizontalAlignment.Center;
            settings.Controls.Add(_portBox);

            Label authLabel = MakeLabel("访问码（可选）", Ink, 9.5f);
            authLabel.AutoSize = true;
            authLabel.Location = new Point(222, 78);
            settings.Controls.Add(authLabel);

            _authBox = MakeTextBox();
            _authBox.Location = new Point(342, 73);
            _authBox.Size = new Size(120, 26);
            settings.Controls.Add(_authBox);

            Label authHint = MakeLabel("留空则同一 Wi-Fi 下可直接访问", Muted, 8.5f);
            authHint.AutoSize = true;
            authHint.Location = new Point(472, 79);
            settings.Controls.Add(authHint);

            _startButton = MakeButton("启动服务", true);
            _startButton.Size = new Size(136, 38);
            _startButton.Location = new Point(128, 126);
            _startButton.Click += delegate { ToggleServer(); };
            settings.Controls.Add(_startButton);

            _firewallButton = MakeButton("防火墙放行", false);
            _firewallButton.Size = new Size(136, 38);
            _firewallButton.Location = new Point(276, 126);
            _firewallButton.Click += delegate { OpenFirewall(); };
            settings.Controls.Add(_firewallButton);

            _hintLabel = MakeLabel("手机连不上？点一次「防火墙放行」；传文件时保持本窗口开启。", Muted, 8.5f);
            _hintLabel.AutoSize = true;
            _hintLabel.Location = new Point(424, 137);
            settings.Controls.Add(_hintLabel);

            settings.Resize += delegate { LayoutSettings(settings); };
            _folderBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _pickFolderButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _openFolderButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            // 3) 状态卡片
            _statusCard = MakeCard();
            _statusCard.Dock = DockStyle.Top;
            _statusCard.Height = 116;

            _dot = new Panel();
            _dot.Size = new Size(12, 12);
            _dot.Location = new Point(20, 26);
            _dot.BackColor = Color.FromArgb(239, 68, 68);
            _dot.Paint += delegate(object sender, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath path = new GraphicsPath())
                {
                    path.AddEllipse(0, 0, _dot.Width - 1, _dot.Height - 1);
                    using (SolidBrush brush = new SolidBrush(_dot.BackColor))
                    {
                        e.Graphics.FillPath(brush, path);
                    }
                }
            };
            _statusCard.Controls.Add(_dot);

            _statusLabel = MakeLabel("服务未启动", Ink, 14f, FontStyle.Bold);
            _statusLabel.AutoSize = true;
            _statusLabel.Location = new Point(42, 18);
            _statusCard.Controls.Add(_statusLabel);

            _subLabel = MakeLabel("同一 Wi-Fi 下，手机打开「局域网快传」即可自动发现本机", Muted, 8.5f);
            _subLabel.AutoSize = true;
            _subLabel.Location = new Point(44, 48);
            _statusCard.Controls.Add(_subLabel);

            _addrLabel = MakeLabel("—", Accent, 12f, FontStyle.Bold);
            _addrLabel.AutoSize = true;
            _addrLabel.Font = new Font("Consolas", 12f, FontStyle.Bold);
            _addrLabel.Location = new Point(44, 74);
            _statusCard.Controls.Add(_addrLabel);

            _copyButton = MakeButton("复制地址", false);
            _copyButton.Size = new Size(94, 32);
            _copyButton.Location = new Point(600, 20);
            _copyButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _copyButton.Click += delegate { CopyAddress(); };
            _statusCard.Controls.Add(_copyButton);

            _browserButton = MakeButton("浏览器打开", false);
            _browserButton.Size = new Size(104, 32);
            _browserButton.Location = new Point(700, 20);
            _browserButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _browserButton.Click += delegate { OpenInBrowser(); };
            _statusCard.Controls.Add(_browserButton);

            Panel gap1 = new Panel { Height = 12, BackColor = PageBg, Dock = DockStyle.Top };
            Panel gap2 = new Panel { Height = 12, BackColor = PageBg, Dock = DockStyle.Top };

            body.Controls.Add(logCard);
            body.Controls.Add(gap2);
            body.Controls.Add(settings);
            body.Controls.Add(gap1);
            body.Controls.Add(_statusCard);
            Controls.Add(body);
            Controls.Add(header);

            _statusCard.Resize += delegate { LayoutStatusButtons(); };
            LayoutStatusButtons();
            Resize += delegate { LayoutSettings(settings); };
            LayoutSettings(settings);
        }

        private void LayoutStatusButtons()
        {
            if (_statusCard == null) return;
            int right = _statusCard.Width - 18;
            _browserButton.Left = right - _browserButton.Width;
            _copyButton.Left = _browserButton.Left - _copyButton.Width - 8;
        }

        private void LayoutSettings(Panel card)
        {
            if (_folderBox == null || _pickFolderButton == null) return;
            int right = card.Width - 20;
            _openFolderButton.Left = right - _openFolderButton.Width;
            _pickFolderButton.Left = _openFolderButton.Left - _pickFolderButton.Width - 8;
            _folderBox.Width = _pickFolderButton.Left - _folderBox.Left - 10;
        }

        private static Panel MakeCard()
        {
            Panel panel = new Panel();
            panel.BackColor = Color.White;
            panel.Paint += delegate(object sender, PaintEventArgs e)
            {
                Panel p = (Panel)sender;
                using (Pen pen = new Pen(LineColor))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
                }
            };
            return panel;
        }

        private static Label MakeLabel(string text, Color color, float size)
        {
            return MakeLabel(text, color, size, FontStyle.Regular);
        }

        private static Label MakeLabel(string text, Color color, float size, FontStyle style)
        {
            Label label = new Label();
            label.Text = text;
            label.ForeColor = color;
            label.Font = new Font("Microsoft YaHei UI", size, style);
            label.AutoSize = true;
            label.BackColor = Color.Transparent;
            return label;
        }

        private static TextBox MakeTextBox()
        {
            TextBox box = new TextBox();
            box.BorderStyle = BorderStyle.FixedSingle;
            box.Font = new Font("Microsoft YaHei UI", 9.5f);
            box.BackColor = Color.White;
            box.ForeColor = Ink;
            return box;
        }

        private static Button MakeButton(string text, bool primary)
        {
            Button button = new Button();
            button.Text = text;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = primary ? AccentDark : SoftHover;
            button.FlatAppearance.MouseDownBackColor = primary ? AccentDark : SoftHover;
            button.BackColor = primary ? Accent : SoftBg;
            button.ForeColor = primary ? Color.White : Color.FromArgb(49, 64, 92);
            button.Font = new Font("Microsoft YaHei UI", 9.5f, primary ? FontStyle.Bold : FontStyle.Regular);
            button.Cursor = Cursors.Hand;
            button.TabStop = false;
            return button;
        }

        // ------------------------------------------------------------ 设置持久化

        private void LoadSettings()
        {
            string defaultRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "LanDrop");
            string root = defaultRoot;
            string port = "8848";
            string auth = "";
            string name = "";

            try
            {
                if (File.Exists(_settingsPath))
                {
                    foreach (string line in File.ReadAllLines(_settingsPath, Encoding.UTF8))
                    {
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string key = line.Substring(0, eq).Trim();
                        string value = line.Substring(eq + 1).Trim();
                        if (key == "root" && value.Length > 0) root = value;
                        else if (key == "port" && value.Length > 0) port = value;
                        else if (key == "auth") auth = value;
                        else if (key == "name") name = value;
                    }
                }
            }
            catch (Exception) { }

            _displayName = name;
            _folderBox.Text = root;
            _portBox.Text = port;
            _authBox.Text = auth;
        }

        private void SaveSettings()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath));
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("root=" + _folderBox.Text.Trim());
                sb.AppendLine("port=" + _portBox.Text.Trim());
                sb.AppendLine("auth=" + _authBox.Text.Trim());
                sb.AppendLine("name=" + _displayName);
                File.WriteAllText(_settingsPath, sb.ToString(), Encoding.UTF8);
            }
            catch (Exception) { }
        }

        // ------------------------------------------------------------ 服务控制

        private void ToggleServer()
        {
            if (_server != null && _server.Running)
            {
                StopServer();
            }
            else
            {
                StartServer(false);
            }
        }

        private void StartServer(bool silent)
        {
            WriteTrace("[start] StartServer silent=" + silent + " port=" + _portBox.Text + " root=" + _folderBox.Text);
            if (_server != null && _server.Running) return;

            int port;
            if (!int.TryParse(_portBox.Text.Trim(), out port) || port < 1024 || port > 65535)
            {
                WriteTrace("[start] 端口无效: " + _portBox.Text);
                if (!silent) MessageBox.Show(this, "端口需要是 1024 到 65535 之间的数字。", "端口不正确",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string root = _folderBox.Text.Trim();
            if (root.Length == 0)
            {
                AppendLog("没有设置共享文件夹，服务未启动");
                if (!silent) MessageBox.Show(this, "请先选择共享文件夹。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                Directory.CreateDirectory(root);
            }
            catch (Exception ex)
            {
                AppendLog("无法创建共享文件夹 " + root + "：" + ex.Message);
                _statusLabel.Text = "服务未启动 · 共享文件夹不可用";
                _subLabel.Text = "无法创建共享文件夹：" + ex.Message;
                if (!silent) MessageBox.Show(this, "无法创建共享文件夹：" + ex.Message, "出错",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            LanDropServer server = new LanDropServer();
            if (!string.IsNullOrEmpty(_displayName)) server.DisplayName = _displayName;
            server.Log += OnServerLog;
            server.Activity += OnServerActivity;
            try
            {
                server.Start(port, root, _authBox.Text.Trim());
            }
            catch (Exception ex)
            {
                server.Dispose();
                string message = "启动失败：" + ex.Message + "\r\n\r\n常见原因：端口被别的程序占用，换一个端口（例如 8850）试试。";
                if (!silent)
                {
                    MessageBox.Show(this, message, "启动失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                AppendLog("启动失败: " + ex.Message);
                SetRunningUi(false);
                _statusLabel.Text = "服务未启动 · 点「启动服务」重试";
                _subLabel.Text = "启动失败：" + ex.Message;
                return;
            }

            _server = server;
            SetRunningUi(true);
            UpdateAddress();
            AppendLog("服务已启动，共享文件夹：" + server.Root);
            AppendLog("端口 " + server.Port + "，自动发现端口 " + LanDropServer.DiscoveryPort);

            _netTimer = new Timer();
            _netTimer.Interval = 5000;
            _netTimer.Tick += delegate { UpdateAddress(); };
            _netTimer.Start();
        }

        private void StopServer()
        {
            if (_netTimer != null)
            {
                _netTimer.Stop();
                _netTimer.Dispose();
                _netTimer = null;
            }
            if (_server != null)
            {
                _server.Dispose();
                _server = null;
            }
            SetRunningUi(false);
            AppendLog("服务已停止");
        }

        private void SetRunningUi(bool running)
        {
            _dot.BackColor = running ? Color.FromArgb(34, 197, 94) : Color.FromArgb(239, 68, 68);
            _dot.Invalidate();
            _statusLabel.Text = running ? "服务已启动 · 手机可以连了" : "服务未启动";
            _startButton.Text = running ? "停止服务" : "启动服务";
            _folderBox.Enabled = !running;
            _portBox.Enabled = !running;
            _authBox.Enabled = !running;
            _pickFolderButton.Enabled = !running;
            _copyButton.Enabled = running;
            _browserButton.Enabled = running;
            if (!running)
            {
                _addrLabel.Text = "—";
                _currentAddress = "";
            }
        }

        private void UpdateAddress()
        {
            if (_server == null || !_server.Running) return;
            string ip = GetPreferredLanAddress();
            if (ip == null)
            {
                _addrLabel.Text = "未检测到局域网地址，请检查 Wi-Fi / 网线";
                _currentAddress = "";
                return;
            }
            string address = "http://" + ip + ":" + _server.Port + "/";
            string display = address;
            if (!string.IsNullOrEmpty(_server.AuthCode)) display += "?key=" + _server.AuthCode;
            if (display != _currentAddress)
            {
                _currentAddress = display;
                _addrLabel.Text = display;
            }
        }

        private string GetPreferredLanAddress()
        {
            List<string> addresses = new List<string>();
            try
            {
                foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (UnicastIPAddressInformation info in nic.GetIPProperties().UnicastAddresses)
                    {
                        if (info.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string ip = info.Address.ToString();
                        if (ip.StartsWith("169.254.", StringComparison.Ordinal)) continue;
                        addresses.Add(ip);
                    }
                }
            }
            catch (Exception) { }

            if (addresses.Count == 0) return null;
            addresses.Sort(delegate(string a, string b) { return Score(a).CompareTo(Score(b)); });
            return addresses[0];
        }

        private static int Score(string ip)
        {
            if (ip.StartsWith("192.168.", StringComparison.Ordinal)) return 0;
            if (ip.StartsWith("10.", StringComparison.Ordinal)) return 1;
            string[] parts = ip.Split('.');
            if (parts.Length == 4)
            {
                int second;
                if (int.TryParse(parts[0], out second) && second == 172)
                {
                    int third;
                    if (int.TryParse(parts[1], out third) && third >= 16 && third <= 31) return 2;
                }
            }
            return 3;
        }

        // ------------------------------------------------------------ 按钮动作

        private void PickFolder()
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择手机可以访问的共享文件夹";
                dialog.ShowNewFolderButton = true;
                if (Directory.Exists(_folderBox.Text)) dialog.SelectedPath = _folderBox.Text;
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    _folderBox.Text = dialog.SelectedPath;
                }
            }
        }

        private void OpenShareFolder()
        {
            try
            {
                string path = _folderBox.Text.Trim();
                Directory.CreateDirectory(path);
                Process.Start("explorer.exe", "\"" + path + "\"");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "打不开文件夹：" + ex.Message, "出错", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void CopyAddress()
        {
            if (string.IsNullOrEmpty(_currentAddress)) return;
            try
            {
                Clipboard.SetText(_currentAddress);
                AppendLog("已复制地址：" + _currentAddress);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "复制失败：" + ex.Message, "出错", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OpenInBrowser()
        {
            if (string.IsNullOrEmpty(_currentAddress)) return;
            try
            {
                Process.Start(_currentAddress);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "打开浏览器失败：" + ex.Message, "出错", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OpenFirewall()
        {
            int port;
            if (!int.TryParse(_portBox.Text.Trim(), out port)) port = 8848;
            string tcpRule = string.Format(
                "advfirewall firewall add rule name=\"LanDrop TCP {0}\" dir=in action=allow protocol=TCP localport={0}", port);
            string udpRule = string.Format(
                "advfirewall firewall add rule name=\"LanDrop UDP {0}\" dir=in action=allow protocol=UDP localport={0}",
                LanDropServer.DiscoveryPort);

            try
            {
                RunElevated("cmd.exe", "/c netsh " + tcpRule + " & netsh " + udpRule);
                AppendLog("已请求放行防火墙端口（TCP " + port + "，UDP " + LanDropServer.DiscoveryPort + "）");
                MessageBox.Show(this,
                    "已在防火墙中放行（如果系统弹出了确认框，请选择「是」）。\r\n\r\n" +
                    "现在用手机连一次试试：手机和电脑要连同一个 Wi-Fi。",
                    "防火墙", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    "自动放行没有成功：" + ex.Message + "\r\n\r\n" +
                    "可以手动放行：以管理员身份打开「命令提示符」，执行：\r\n" +
                    "netsh advfirewall firewall add rule name=\"LanDrop\" dir=in action=allow protocol=TCP localport=" + port,
                    "防火墙", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static void RunElevated(string file, string arguments)
        {
            ProcessStartInfo info = new ProcessStartInfo();
            info.FileName = file;
            info.Arguments = " " + arguments;
            info.Verb = "runas";
            info.UseShellExecute = true;
            info.WindowStyle = ProcessWindowStyle.Hidden;
            Process.Start(info);
        }

        // ------------------------------------------------------------ 拖拽接收

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            string[] paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (paths == null || paths.Length == 0) return;
            string root = _folderBox.Text.Trim();
            if (string.IsNullOrEmpty(root))
            {
                MessageBox.Show(this, "请先选择共享文件夹。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            int copied = 0;
            int failed = 0;
            Cursor = Cursors.WaitCursor;
            try
            {
                Directory.CreateDirectory(root);
                foreach (string path in paths)
                {
                    try
                    {
                        string target = UniqueName(root, Path.GetFileName(path));
                        if (Directory.Exists(path))
                        {
                            CopyDirectory(path, target);
                        }
                        else
                        {
                            File.Copy(path, target, false);
                        }
                        copied++;
                        AppendLog("已放入共享文件夹：" + Path.GetFileName(path));
                    }
                    catch (Exception ex)
                    {
                        failed++;
                        AppendLog("复制失败 " + path + "：" + ex.Message);
                    }
                }
            }
            finally
            {
                Cursor = Cursors.Default;
            }
            AppendLog("拖拽完成：成功 " + copied + " 项" + (failed > 0 ? "，失败 " + failed + " 项" : ""));
        }

        private static string UniqueName(string dir, string name)
        {
            string target = Path.Combine(dir, name);
            if (!File.Exists(target) && !Directory.Exists(target)) return target;
            string baseName = Path.GetFileNameWithoutExtension(name);
            string ext = Path.GetExtension(name);
            for (int i = 1; i < 10000; i++)
            {
                string candidate = Path.Combine(dir, baseName + " (" + i + ")" + ext);
                if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
            }
            return Path.Combine(dir, baseName + " (" + DateTime.Now.Ticks + ")" + ext);
        }

        private static void CopyDirectory(string source, string target)
        {
            Directory.CreateDirectory(target);
            foreach (string file in Directory.GetFiles(source))
            {
                File.Copy(file, Path.Combine(target, Path.GetFileName(file)), false);
            }
            foreach (string dir in Directory.GetDirectories(source))
            {
                CopyDirectory(dir, Path.Combine(target, Path.GetFileName(dir)));
            }
        }

        // ------------------------------------------------------------ 日志

        private void OnServerLog(string message)
        {
            AppendLog(message);
        }

        private void OnServerActivity(string message)
        {
            AppendLog(message);
        }

        private void AppendLog(string message)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action<string>(AppendLog), message);
                }
                catch (Exception) { }
                return;
            }
            string line = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + message;
            WriteTrace(line);
            _logBox.AppendText(line + Environment.NewLine);
            if (_logBox.Lines.Length > 800)
            {
                string[] lines = _logBox.Lines;
                string[] keep = new string[500];
                Array.Copy(lines, lines.Length - 500, keep, 0, 500);
                _logBox.Lines = keep;
            }
            _logBox.SelectionStart = _logBox.TextLength;
            _logBox.ScrollToCaret();
        }

        /// <summary>同时写一份记录到 %APPDATA%\LanDrop\lan-drop.log，方便排查问题。</summary>
        private void WriteTrace(string line)
        {
            string[] candidates = new string[]
            {
                Path.Combine(Path.GetDirectoryName(_settingsPath), "lan-drop.log"),
                Path.Combine(Path.GetTempPath(), "landrop-debug.log")
            };
            foreach (string file in candidates)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    if (File.Exists(file) && new FileInfo(file).Length > 1024 * 1024) File.Delete(file);
                    File.AppendAllText(file, line + Environment.NewLine, Encoding.UTF8);
                    return;
                }
                catch (Exception) { }
            }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            SaveSettings();
            StopServer();
        }
    }
}