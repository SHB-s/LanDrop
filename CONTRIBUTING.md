# 参与贡献

感谢愿意一起完善它！这个项目的目标是**保持极小、零依赖、开箱即用**，所以提交前请先看一眼下面几条硬约束。

## 环境

| 部分 | 需要 |
| --- | --- |
| 电脑端 | Windows 10/11；系统自带 .NET Framework 4.x（只需 `csc.exe`，**不需要** Visual Studio 或 .NET SDK） |
| 手机端 | JDK 17、Android SDK Platform 37、Build-Tools 37.0.0、Gradle 8.14.3（仓库自带 wrapper） |

## 构建

```powershell
# 电脑端 → dist\LanDrop.exe
powershell -ExecutionPolicy Bypass -File .\windows\build.ps1

# 手机端 → app\build\outputs\apk\release\app-release.apk
cd android
.\gradlew.bat assembleRelease
```

Android Studio 直接打开 `android` 目录也可以；`local.properties` 属于本机配置，不要提交。

## 硬约束

这些约束是为了保持“小”和“到处能编”：

1. **电脑端只能用 C# 5 语法**。因为用的是 Windows 自带的旧版 `csc.exe`，不支持字符串插值、`?.`、`nameof`、表达式体成员、元组等新语法。
2. **手机端不引入 AndroidX / 第三方库**。整个 APK 目前约 70 KB，请保持这个量级；需要组件时优先用 Framework 自带的，或自己写几十行。
3. **不新增运行时依赖**。不引入 Python、Node、.NET SDK、NuGet 包、Gradle 插件（除了 AGP）。
4. **所有文本文件 UTF-8**，源代码/文档用 LF，`*.ps1` 用 CRLF（`build.ps1` 带 BOM，否则 PowerShell 5.1 会把中文当 ANSI 解析）。
5. **不要提交**：`dist/`、`android/build/`、`local.properties`、日志、崩溃文件、个人路径。
6. 手机端新功能要考虑**没有存储权限**的前提（`MediaStore` / SAF）。

## 代码风格

- C#：4 空格缩进，私有字段 `_camelCase`，注释用中文，事件/异常信息也用中文（面向最终用户）。
- Java：4 空格缩进，纯 Framework API；新界面用 `UiKit` 里的工具方法，避免散落的 dp/颜色计算。
- 提交信息建议：`fix(android): 修复……` / `feat(windows): 支持……` / `docs: ……`。

## 提交前自测

没有自动化测试，请手动过一遍（或用 curl）：

1. 构建电脑端并运行，确认窗口显示地址、日志正常；
2. `curl http://127.0.0.1:8848/api/info` 返回 JSON；
3. 手机端（真机或模拟器）能扫描到电脑并连接；
4. 下载一个 >1 MB 的文件，确认落盘到 `Download/LanDrop` 且大小一致；
5. 上传一个文件，确认电脑共享目录里出现，同名文件被改名为 `xxx (1).ext`；
6. 新建文件夹、删除、刷新正常；
7. 设置访问码后，不带码返回 403，带码正常。

接口细节见 [docs/PROTOCOL.md](docs/PROTOCOL.md)。

## 提交 PR

1. Fork 并开一个语义清晰的分支（`feat/xxx`、`fix/xxx`）；
2. 只改必要的地方，不要把格式化整个文件混进功能改动；
3. 在 PR 描述里写清楚：**改了什么、为什么、怎么验证的**；界面改动请附截图；
4. 如果改了协议或行为，同步更新 `docs/PROTOCOL.md`、`README.md`、`CHANGELOG.md`；
5. CI（GitHub Actions）会构建两端，确保没有编译错误。

## 发布流程（维护者）

1. 更新 `CHANGELOG.md`，把版本号同步到：
   - `windows/src/AssemblyInfo.cs`
   - `windows/src/LanDropServer.cs` 的 `Version`
   - `android/app/build.gradle.kts` 的 `versionCode` / `versionName`
2. 提交并打标签：`git tag v1.0.2 && git push origin v1.0.2`
3. `.github/workflows/release.yml` 会自动构建 exe 与 apk 并发布到 Releases。