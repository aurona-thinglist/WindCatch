# 捕风 WindCatch

Windows + Android 视频下载器：Windows 用 Rust 内核 + WPF 界面，Android 用原生 Java 界面 + youtubedl-android/FFmpeg。粘贴链接或整段分享文字，软件自动提取 URL 并选择合适的下载方式。

![主界面](docs/screenshots/WindCatch-screenshot.png)

## 功能

- **直链媒体**：用 curl 下载常见音视频文件。
- **HLS（`.m3u8`）**：用 FFmpeg 读取，采用流复制，不重新编码。
- **普通网页**：用 yt-dlp 解析和下载；支持哪些站点取决于 yt-dlp。
- **抖音**：解析分享页，支持视频和图文；两端视频按分辨率优先选 4K（同分辨率再比码率），4K 公开详情无需登录。
- **小红书**：视频按码率/分辨率选最高，图文优先取原图；支持实况图。
- **B 站**：b23 短链规范化，登录后可取 1080P/4K/高码率；设置里可扫码登录或粘贴 Cookie。不登录最高 480P。
- **百度网盘**：转换卡转存后用 BDUSS/STOKEN 下载；支持扫码登录、文件夹队列、保留目录结构和下载后删除网盘内容。安卓端另有 WebView App 授权。
- **任务管理**：并行下载、实时速度、取消任务、下载记录。
- **设置**：默认下载目录、自动打开文件夹、深色模式、转换卡服务器地址可配置。
- **自带安装器**：创建桌面/开始菜单快捷方式，登记控制面板卸载；安装完成页可勾选立即运行。
- **Android**：原生 UI、arm64-v8a、内置 Python/yt-dlp/FFmpeg；支持直链、网页/HLS、抖音、小红书、B 站、百度网盘和 OPPO/一加/realme 原生实况图。

![百度网盘设置](docs/screenshots/WindCatch-settings-baidu.png)

## 下载与安装

- 最新版本：[Releases](https://github.com/aurona-thinglist/WindCatch/releases/latest)，Windows 安装包 `WindCatch-1.7.5-Setup.exe`，Android 安装包 `WindCatch-Android-1.7.5.apk`。
- Windows 安装包默认装到 `C:\Program Files\WindCatch`，也可以改目录；安装和卸载需要管理员权限（会弹 UAC）。
- 当前只提供安装包，不再提供便携包。
- 安装程序会在桌面和开始菜单创建「捕风 WindCatch」快捷方式，并在 Windows 设置 → 应用中登记卸载。
- Android 安装 APK 需要允许「安装未知应用」；下载目录和百度授权需要授予对应存储权限。
- 安装包和程序目前未做代码签名；从浏览器或聊天软件下载后，Windows SmartScreen 可能提示一次。确认来源后选择「更多信息 → 仍要运行」，或者在文件属性里解除锁定。Android 也可能提示来自未知来源。

## 使用

1. 粘贴链接或整段分享文字，点击「下载」或按回车。
2. 文件保存到设置里的默认下载目录。
3. 百度网盘功能需要先到「⋯ → 设置… → 百度网盘」填写转换卡服务器地址、转换卡，并登录百度网盘（扫码或粘贴 Cookie）后保存。
4. 百度分享是文件夹时会递归列出文件，按队列下载到本地同名文件夹并保留目录结构。
5. Android 端同样粘贴链接即可下载；在「设置 → 哔哩哔哩」可扫码登录 B 站，默认下载目录、转换卡和百度授权也在设置里配置。

更多说明见 [用户手册](windcatch-gui/PACKAGE-README.txt) 和 [更新日志](windcatch-gui/CHANGELOG.txt)。

## 技术说明

- Windows GUI：WPF，.NET Framework 4.8，无 XAML，界面由 C# 构建。
- Windows 内核：Rust，负责按类型调度 curl / FFmpeg / yt-dlp。
- Android：原生 Java UI，无 Gradle；使用 `aapt2 + javac + d8 + zipalign + apksigner` 手动构建，内置 youtubedl-android 0.18.1、Python、QuickJS、FFmpeg。
- 抖音和百度：GUI 自身做分享页/接口解析与任务编排，再用 curl 或内置下载器下载。
- 百度 Cookie 使用 DPAPI（CurrentUser）加密保存在 `%APPDATA%\WindCatch\settings.txt`；不会上传到本项目的服务器。安装包不包含转换卡、Cookie 或登录状态。Android 的 Cookie 保存在应用私有 SharedPreferences。
- 转换卡服务地址在设置里填写，可接入任何兼容 `/api/convertUrl` 契约的服务。
- **本软件仅供交流学习，请于下载后24h内删除。**

## 项目结构

```text
windcatch-gui/     WPF GUI、安装器源码、构建脚本、图标与用户文档
windcatch-core/    Rust 内核源码
windcatch-android/ Android 原生工程、依赖库与构建脚本
docs/screenshots/  界面截图
```

- `windcatch-gui/src`：GUI 源码
- `windcatch-gui/installer`：自写安装器与卸载器源码
- `windcatch-gui/build.ps1`：编译 GUI
- `windcatch-gui/build-installer.ps1`：编译安装器
- `windcatch-core`：Rust 内核 Cargo 工程
- `windcatch-android`：Android 源码、资源、依赖 jar 与构建脚本
- 构建产物、ffmpeg/yt-dlp/curl 二进制、签名密钥和 `dist` 安装包不放在源码仓库中。

## 构建

GUI 使用系统自带的 .NET Framework 4.8 `csc.exe`：

```powershell
powershell -ExecutionPolicy Bypass -File windcatch-gui\build.ps1
```

Rust 内核使用 Cargo 构建（需本机有 Rust 工具链）：

```powershell
cd windcatch-core
cargo build --release
```

安装器构建需要包含内核可执行文件和 `tools\curl.exe`、`tools\ffmpeg.exe`、`tools\yt-dlp.exe` 的底包；底包和压缩包不作为源码提交，也不作为发布物保留。

Android 需要 JDK 17 和 Android build-tools 34/platform android-35，构建前把签名密码放进环境变量：

```powershell
$env:WINDCATCH_KS_PASS = '<签名密码>'
powershell -ExecutionPolicy Bypass -File windcatch-android\build.ps1
```

签名密钥 `windcatch-android\keystore\release.jks` 不提交到仓库；源码构建时会按环境变量密码生成新的本地签名密钥。

## 已知限制

- 网页站点能否下载主要取决于 yt-dlp 的支持和站点接口；不保证所有网站。
- 百度网盘功能需要自行准备转换卡和百度登录 Cookie；转换卡服务由用户自行提供。
- 内容平台接口随时可能变化；如果解析失败，需要等待相关解析逻辑更新。
- Android 目前只支持 arm64-v8a，真机功能仍可能受系统版本和厂商限制。
- B 站高画质必须登录，抖音 4K 走公开详情接口；8K/特殊档位是否可用取决于视频和账号权限。

## 第三方工具

- [curl](https://curl.se/) — HTTP/HTTPS 传输
- [FFmpeg](https://ffmpeg.org/) — HLS 读取与流处理
- [yt-dlp](https://github.com/yt-dlp/yt-dlp) — 网页视频解析

本软件仅供交流学习，请于下载后24h内删除。作者：极光。
