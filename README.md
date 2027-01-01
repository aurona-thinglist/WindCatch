# 捕风 WindCatch

Windows 视频下载器：Rust 内核 + WPF 界面。粘贴链接或整段分享文字，软件自动提取 URL 并选择合适的下载方式。

![主界面](docs/screenshots/WindCatch-screenshot.png)

## 功能

- **直链媒体**：用 curl 下载常见音视频文件。
- **HLS（`.m3u8`）**：用 FFmpeg 读取，采用流复制，不重新编码。
- **普通网页**：用 yt-dlp 解析和下载；支持哪些站点取决于 yt-dlp。
- **抖音**：解析分享页，支持视频和图文。
- **百度网盘**：转换卡转存后用 BDUSS/STOKEN 下载；支持扫码登录、文件夹队列、保留目录结构和下载后删除网盘内容。
- **任务管理**：并行下载、实时速度、取消任务、下载记录。
- **设置**：默认下载目录、自动打开文件夹、深色模式、转换卡服务器地址可配置。
- **自带安装器**：创建桌面/开始菜单快捷方式，登记控制面板卸载；安装完成页可勾选立即运行。

![百度网盘设置](docs/screenshots/WindCatch-settings-baidu.png)

## 下载与安装

- 安装包：见 [Releases](https://github.com/aurona-thinglist/WindCatch/releases/latest) 里的 `WindCatch-1.6.5-Setup.exe`。
- 便携版：见同一 Releases 里的 `WindCatch-1.6.5-win64.zip`。
- 安装包默认装到 `%LOCALAPPDATA%\Programs\WindCatch`，也可以改目录；不需要管理员权限。
- 安装程序会在桌面和开始菜单创建「捕风 WindCatch」快捷方式，并在 Windows 设置 → 应用中登记卸载。
- 安装包和程序目前未做代码签名；从浏览器或聊天软件下载后，Windows SmartScreen 可能提示一次。确认来源后选择「更多信息 → 仍要运行」，或者在文件属性里解除锁定。

## 使用

1. 粘贴链接或整段分享文字，点击「下载」或按回车。
2. 文件保存到设置里的默认下载目录。
3. 百度网盘功能需要先到「⋯ → 设置… → 百度网盘」填写转换卡服务器地址、转换卡，并登录百度网盘（扫码或粘贴 Cookie）后保存。
4. 百度分享是文件夹时会递归列出文件，按队列下载到本地同名文件夹并保留目录结构。

更多说明见 [用户手册](windcatch-gui/PACKAGE-README.txt) 和 [更新日志](windcatch-gui/CHANGELOG.txt)。

## 技术说明

- GUI：WPF，.NET Framework 4.8，无 XAML，界面由 C# 构建。
- 内核：Rust，负责按类型调度 curl / FFmpeg / yt-dlp。
- 抖音和百度：GUI 自身做分享页/接口解析与任务编排，再用 curl 下载。
- 百度 Cookie 使用 DPAPI（CurrentUser）加密保存在 `%APPDATA%\WindCatch\settings.txt`；不会上传到本项目的服务器。安装包和便携包都不包含转换卡、Cookie 或登录状态。
- 转换卡服务地址在设置里填写，可接入任何兼容 `/api/convertUrl` 契约的服务。
- **本软件仅供交流学习，请于下载后24h内删除。**

## 项目结构

```text
windcatch-gui/    WPF GUI、安装器源码、构建脚本、图标与用户文档
windcatch-core/   Rust 内核源码
docs/screenshots/ 界面截图
```

- `windcatch-gui/src`：GUI 源码
- `windcatch-gui/installer`：自写安装器与卸载器源码
- `windcatch-gui/build.ps1`：编译 GUI
- `windcatch-gui/build-installer.ps1`：编译安装器
- `windcatch-core`：Rust 内核 Cargo 工程
- 构建产物、ffmpeg/yt-dlp/curl 二进制和 `dist` 压缩包不放在源码仓库中。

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

便携包还需要把生成的内核可执行文件改名为 `WindCatch-core.exe`，以及 `tools\curl.exe`、`tools\ffmpeg.exe`、`tools\yt-dlp.exe` 放到对应位置。安装器构建脚本会基于已有的便携 zip 打包安装器，因此压缩包不作为源码提交。

## 已知限制

- 网页站点能否下载主要取决于 yt-dlp 的支持和站点接口；不保证所有网站。
- 百度网盘功能需要自行准备转换卡和百度登录 Cookie；转换卡服务由用户自行提供。
- 内容平台接口随时可能变化；如果解析失败，需要等待相关解析逻辑更新。
- 目前只支持 Windows。

## 第三方工具

- [curl](https://curl.se/) — HTTP/HTTPS 传输
- [FFmpeg](https://ffmpeg.org/) — HLS 读取与流处理
- [yt-dlp](https://github.com/yt-dlp/yt-dlp) — 网页视频解析

本软件仅供交流学习，请于下载后24h内删除。作者：极光。
