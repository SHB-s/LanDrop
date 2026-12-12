# 局域网快传 · LanDrop

手机和电脑连同一个局域网，直接互传文件：**不用数据线、不用登录、不经过互联网、不需要装任何服务端软件**。

- 电脑端：一个约 **70 KB** 的单文件 exe，双击即用（.NET Framework 4.8，Windows 自带，无需安装运行时）
- 手机端：一个约 **70 KB** 的 Android App（Android 16+，纯 Framework 实现，不依赖 AndroidX）
- 额外：电脑端内置一个网页版，手机不装 App 也能用浏览器传文件

![license](https://img.shields.io/badge/license-MIT-blue.svg)
![platform](https://img.shields.io/badge/platform-Windows%2010%2F11-0078D6.svg)
![android](https://img.shields.io/badge/Android-16%2B-3DDC84.svg)

<table>
  <tr>
    <td width="60%"><img src="docs/screenshots/pc-app.png" alt="Windows 端"></td>
    <td width="40%"><img src="docs/screenshots/android-connected.png" alt="Android 端"></td>
  </tr>
  <tr>
    <td align="center">Windows 端：启动即用，地址一目了然</td>
    <td align="center">Android 端：浏览共享文件夹</td>
  </tr>
</table>

---

## 功能

- **双向传输**：手机下载电脑文件；手机上传（可多选）到电脑
- **自动发现**：电脑每 2.5 秒广播一次，手机点「扫描局域网」自动出现；**手机开热点、电脑连热点也能发现**
- **文件管理**：进入文件夹、新建文件夹、删除、刷新、上一级
- **进度与取消**：上传/下载都有进度条，可随时取消
- **访问码（可选）**：留空则同一局域网直接访问，设置后手机需输入
- **浏览器兜底**：手机/平板用浏览器打开电脑地址，可上传、下载、打包下载文件夹
- **零依赖**：电脑端不装 .NET SDK / Python / Node；手机端不引第三方库
- **中文文件名安全**：两端统一 UTF-8，Windows 非法字符自动替换

## 快速开始

### 1. 电脑端

1. 到 [Releases](../../releases) 下载 `LanDrop.exe`（或自行编译，见下），双击运行。
2. 首次使用点一次「**防火墙放行**」并在系统弹窗里点「是」——否则手机连不进来。
3. 窗口顶部会显示 `http://192.168.x.x:8848/`，默认共享文件夹是 `下载\LanDrop`。

> 把文件拖进窗口 = 直接放进共享文件夹，手机上刷新即可看到。\n>\n> 更详细的图文说明（含打不开、连不上等排查）见 [使用说明.md](使用说明.md)。

### 2. 手机端

1. 安装 `LanDrop.apk`（允许「安装未知应用」）。
2. 打开 App，点「**扫描局域网**」，出现电脑名字后点它；或手动填 `电脑IP:8848`。
3. 点文件 = 下载到 `Download/LanDrop`；点文件夹 = 进入；长按 = 删除/下载；「上传文件」可多选。

### 网络场景

| 场景 | 说明 |
| --- | --- |
| 同一路由器 / 同一 Wi-Fi | 自动发现，最常用 |
| 手机开热点，电脑连手机热点 | 电脑主动广播，手机端自动出现；也可手动输入电脑在热点网段的地址 |
| 电脑开移动热点，手机连电脑 | 同普通 Wi-Fi |
| 路由器开了 AP 隔离 / 访客网络 | 设备间互相不可达，任何工具都连不上，换网络 |

## 工作原理

```
┌──────────── 电脑（Windows）────────────┐          ┌──────── 手机（Android）────────┐
│  LanDrop.exe                            │          │  局域网快传 App                 │
│  ├─ TcpListener :8848  HTTP/1.1 服务端  │◀──HTTP──▶│  ├─ HttpURLConnection 客户端    │
│  ├─ UdpClient  :8849  广播 + 应答发现   │          │  ├─ DatagramSocket 监听广播      │
│  └─ 内置网页版（GET /）                 │          │  └─ MediaStore 保存到 Downloads │
└─────────────────────────────────────────┘          └────────────────────────────────┘
```

- **发现**：电脑每 2.5 秒向 `255.255.255.255:8849` 和各网卡子网广播地址发送公告；手机监听该端口，也可主动发 `LANDROP_DISCOVER_V1` 询问。手机开热点时手机是网关、广播发不出去，靠的正是电脑的主动公告。
- **传输**：普通 HTTP/1.1。电脑端没有用 `HttpListener`（绑定非 localhost 需要管理员权限），而是自己用 `TcpListener` 实现了一个够用的迷你服务器：定长上传、`Range` 下载、keep-alive、路径越界防护。
- **权限**：电脑端以普通权限运行；手机端只申请 `INTERNET`，下载走 `MediaStore`，**不需要存储权限**。

接口清单和请求示例见 [docs/PROTOCOL.md](docs/PROTOCOL.md)。

## 从源码构建

### 电脑端（Windows）

只需要 Windows 自带的 .NET Framework 4.x 编译器，**不需要 Visual Studio / .NET SDK**：

```powershell
powershell -ExecutionPolicy Bypass -File .\windows\build.ps1
# 输出 dist\LanDrop.exe
```

源码在 `windows/src`；网页版界面在 `windows/web/index.html`，编译时嵌入 exe。

### 手机端（Android）

用 Android Studio 打开 `android` 目录，或命令行：

```powershell
cd android
.\gradlew.bat assembleRelease
# 输出 app\build\outputs\apk\release\app-release.apk
```

已验证环境：JDK 17、Android SDK Platform 37、Build-Tools 37.0.0、Gradle 8.14.3、AGP 8.13.2、minSdk 36 / targetSdk 37。

> `android/debug.keystore` 是公开的 Android 调试签名（口令 `android`），仅用于让 Release 也能直接安装。
> 正式发布请换成自己的 keystore，并**不要**把它提交进仓库。

### CI

- `.github/workflows/android.yml`：构建 debug APK 作为 artifact
- `.github/workflows/windows.yml`：构建 exe 作为 artifact
- `.github/workflows/release.yml`：推送 `v*` 标签时自动构建并发布到 GitHub Releases

## 目录结构

```
LanDrop/
├─ windows/                 电脑端（C#，WinForms + 自写 HTTP 服务）
│  ├─ build.ps1             一键编译为单文件 exe
│  ├─ src/                  Program / MainForm / Http / LanDropServer
│  ├─ web/index.html        内置网页版（嵌入 exe）
│  └─ tools/make-icon.ps1   生成图标
├─ android/                 手机端（Java，无 AndroidX）
│  └─ app/src/main/java/com/landrop/lan/
│     ├─ MainActivity.java  界面与交互
│     ├─ LanApi.java        HTTP 客户端
│     ├─ ServerFinder.java  UDP 自动发现
│     ├─ Downloader.java    MediaStore 落盘
│     ├─ CrashHandler.java  崩溃兜底
│     └─ UiKit.java         纯代码 UI 工具
├─ docs/
│  ├─ PROTOCOL.md           HTTP/UDP 协议说明
│  └─ screenshots/          README 截图
├─ 使用说明.md               面向普通用户的中文手册
└─ LICENSE                  MIT
```

## 已知问题 / 限制

- **没有断点续传**：大文件中断后重新下载会从头开始。
- **手机端不支持整文件夹打包下载**（网页版支持 `GET /api/zip`）。
- **没有 TLS**：设计前提是可信局域网；不加密，不要暴露到公网。
- **删除是直接删除**，不经过回收站（两端都有二次确认）。
- 部分定制 Android 系统的「纯净模式 / 应用管控」会拦截非应用商店安装的应用，表现为点了图标没反应或闪退；请把本应用加入白名单。
- 电脑端为保证高 DPI 下布局正确，采用系统缩放（150% 下文字会略柔）。
- 本项目与 GitHub 上同名的其他项目无关。

## 路线图

- [ ] 断点续传（`Range` 已就绪，客户端待接）
- [ ] 手机端多选批量下载 / 整文件夹 zip
- [ ] 从相册/文件管理器「分享到局域网快传」
- [ ] 扫码连接（电脑端显示二维码）
- [ ] 深色模式
- [ ] 剪贴板互传

## 贡献

欢迎 Issue / PR，先看一眼 [CONTRIBUTING.md](CONTRIBUTING.md)。安全问题请按 [SECURITY.md](SECURITY.md) 私下报告。

## License

[MIT](LICENSE)

---

### English

**LanDrop** is a tiny LAN file-transfer tool: a 70 KB single-file Windows app (WinForms + hand-written HTTP/1.1 server, no admin rights needed) and a 70 KB Android app (Android 16+, no AndroidX, no storage permission). It supports bidirectional transfers, automatic discovery including phone-hotspot scenarios, an optional access code, and a built-in web UI. Everything stays on your local network. Build with `windows/build.ps1` and `gradlew assembleRelease`. MIT licensed.