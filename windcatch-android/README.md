# 捕风 WindCatch Android

Windows 版「捕风 WindCatch」的 Android 版，包名 `com.jiguang.windcatch`，版本 `1.7.5`。

## 当前进度

- 原生 Android UI：输入框、任务卡、并行下载、进度/速度、取消、清除记录；失败或取消后进度条停止转圈。
- 桌面显示名「捕风」；自适应图标（全铺满蓝绿渐变 + 白色下载箭头，无白边），旧版 24/25 用同款全出血 PNG 兜底。
- 直接链接：默认下载到内置存储 `Download`（需授予所有文件访问权限）；目录可直接编辑或恢复默认，文件用系统自带文件管理查看。
- 网页 / HLS：接入 `youtubedl-android 0.18.1`（Python 3.12 / yt-dlp 2025.11.12）与 FFmpeg；`b23.tv` 短链会先解析并转成 yt-dlp 认识的 `bilibili.com/video/BV...`。B 站请求强制 `bestvideo+bestaudio/best`；设置页可填 Bilibili Cookie（至少 `SESSDATA`），不填最高只能下 480P，登录后 1080P，会员账号才可能 4K/高码率。
- 设置：默认目录（可编辑/恢复系统 Downloads/浏览内置存储文件夹）、转换卡服务器/转换卡/Cookie、自动删除开关；默认转换卡服务器地址留空。深色模式在主界面右上角菜单切换，设置页不再放勾选框。Bilibili 栏支持扫码登录（本地 ZXing 生成二维码，轮询 `passport.bilibili.com`，成功保存 SESSDATA 等 Cookie），也保留手动粘贴。
- 抖音：分享页解析，视频（首选+备选）和图文逐张下载；实况图通过详情接口补全对应 MP4，再和静态图合成单文件原生 Live Photo（Motion Photo 1.0 JPEG，文件名 `MVIMG_...MP.jpg`），不再单独留下照片和视频。视频优先用详情接口的 `bit_rate` 阶梯，先按分辨率（像素面积）选最高，同分辨率再比码率，完整 MP4（跳过无音轨的 DASH）；详情拿不到时把分享页 720p play 地址升级为 `ratio=4k`（实测返 1080p 完整 MP4）再试。4K 流公开详情即可拿，不需要抖音登录。
- 小红书：视频、图文图集、`xhslink` 短链；实况图同样合成单文件原生 Live Photo。普通图片仍优先选择 GIF/WebP 候选并保留动图格式。`spectrum/<fileId>` 现在去掉 `!h5_1080jpg` 后缀，直接取 `sns-webpic.xhscdn.com` 原始尺寸，不再限制短边 1080；视频按 stream 的码率/尺寸选最高档。抖音图文的 `urlDefault` 最高只有 1080px 的 q75 WebP，没有更高公开源。
- OPPO / 一加 / realme：实况图额外写入 ColorOS 需要的 EXIF UserComment `Oplus_8388608`、Oplus XMP（OpCamera）和 MPF APP2 段，并清掉源文件里可能干扰识别的旧 XMP/MPF；不写旧 MicroVideo。其它机型走 Google Motion Photo（带 vivo VCamera 标签）。
- 媒体扫描：下载完成的图片/视频会用 `MediaScannerConnection.scanFile` 登记 MediaStore（yt-dlp 则扫描本次新文件），系统相册/图库可见。
- 百度网盘：用 WebView 打开百度 Passport 移动授权页，自动点页面里的“登录百度网盘”并跳转百度网盘确认授权；返回后在 WebView 里读 BDUSS/STOKEN。按钮文案为「去授权百度网盘」，另保留「改用二维码」和手动 Cookie；设置页显示当前账号与 Cookie 验证状态。自有网盘文件的下载改用经典 PCS 端点 `d.pcs.baidu.com/rest/2.0/pcs/file?method=download...`，不再依赖会签错的 `api/filemetas` dlink；若 `filemetas?target` 不返回信息，仍会按父目录列表取 fs_id 辅助。
- 关于窗口显示当前 APK 的 versionName。

## 构建

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

产物：`dist\WindCatch-Android-1.7.5.apk`。

- 使用 JDK 17（`C:\Program Files\Microsoft\jdk-17.0.16.8-hotspot`）。
- 使用 `app147\sdk`：Android build-tools 34.0.0、platform android-35。
- 只打包 `arm64-v8a`，含 Python（`libpython.zip.so`）、QuickJS、FFmpeg（`libffmpeg.zip.so`）。
- 签名密钥在 `keystore\release.jks`，构建前设置环境变量 `WINDCATCH_KS_PASS`（不要把密钥或密码提交进仓库）。
- 本机没有 adb 设备或模拟器，目前只能做编译、打包、签名和静态验证，未做真机运行验证。
- 百度授权页已改为带 `clientfrom=native` 的 Passport 授权入口，避免被降级为普通网页登录；需要本机百度网盘。若页面没有出现授权按钮，可在授权页里直接登录，或返回改用二维码。设置页会在授权后校验 Cookie 并显示当前百度账号；`BDUSS` 是 base64，中段出现连续的 `A` 属于正常结构，不要手工删。
- 注意：升级后旧的无效 Cookie 不会自动修复，需要重新点一次「去授权百度网盘」。
- 授权返回后同步网盘会话：每次授权前清空 WebView Cookie/local 数据，避免旧账号混入；返回时等待 Passport 页面完成 SSO（1.5 秒），再把 BDUSS 补到 pan 域，取 **pan 域 STOKEN**（Passport 的 STOKEN 不能用）；没有 pan STOKEN 时打开 `pan.baidu.com/disk/home`，6 秒后仍没有则再走一次 Passport 授权接口补全；只有 `gettemplatevariable` 验证通过才保存，超时或 Cookie 无效会提示重试，不再把无效 Cookie 当成功。
- Android 11+ 使用内置存储公共目录依赖 `MANAGE_EXTERNAL_STORAGE`（所有文件访问权限）；首次下载时会弹窗引导去系统设置授权。

## 目录

- `app/`：Android 工程（Manifest、资源、Java 源码）
- `libs/`：youtubedl-android / FFmpeg 的编译产物和运行依赖
- `tools/add_apk_files.py`：把 dex 与 arm64 原生库加入 APK
- `build.ps1`：aapt2 + javac + d8 + zipalign + apksigner 手工构建
