# 捕风 WindCatch GUI 外壳

给 `../windcatch-core` 里的 Rust 内核（`WindCatch-core.exe`）套的 WPF 图形界面，编译后与内核、curl、FFmpeg、yt-dlp 一起使用；发布只保留安装包，不保留便携包。

## 结构

- `src/Program.cs` — 入口；`--selftest <url-or-text> <folder> <report>` 为无界面自测，`--extract <text> [out]` 测试链接提取（GUI 子系统的程序，PowerShell 里要用 `Process.Start(UseShellExecute=false)` + `WaitForExit` 等它）。
- `src/MainWindow.cs` — 界面，全部用 C# 搭 WPF 控件（无 XAML 文件）。
- `src/DownloadRunner.cs` — 链接分类、输出路径规划、启动内核/curl、解析进度与日志、抖音空结果重试。
- `src/Douyin.cs` — 链接模糊提取（`ExtractUrl`）、抖音短链解析、iesdouyin 分享页解析、抖音下载计划、实况图详情补全。
- `src/Xiaohongshu.cs` — 小红书短链/移动页解析、视频与图文计划、实况视频配对。
- `src/ProgressStrip.cs` — 自绘进度条（确定进度 / 未知进度的滑动条）。
- `assets/app.ico`、`assets/app.png` — 蓝绿渐变下载图标；`app.manifest` — DPI 感知与 Windows 兼容性。
- `installer/InstallerCore.cs` — 安装/卸载核心：解压嵌入的 payload、创建快捷方式、写 HKCU 卸载项、清理；`InstallerWindow.cs` — WPF 安装界面（目录选择、更新日志、安装完成页勾选运行）；`InstallerProgram.cs`、`UninstallProgram.cs` — 安装器/小卸载器入口。
- `PACKAGE-README.txt` — 用户手册源文件，打包时覆盖安装包里的 `README.txt`。
- `CHANGELOG.txt` — 用户更新日志，打包时安装为 `更新日志.txt`。
- `build-installer.ps1` — 生成 `WindCatch-1.7.5-Setup.exe`。
- `build.ps1` — 用 .NET Framework 4.8 的 csc 编译：

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

编译会在 ASCII 临时目录里 staging，产物拷回 `WindCatch.exe`。

## 运行行为

- 界面（1.0.5 起浅色现代风；1.0.6 起自定义标题栏）：浅色主题（窗口 `#F4F5F7`、白色圆角卡片、绿色 `#2DBE6C` 进度条与主按钮）；当前下载卡片显示标题、来源/大小/进度/状态；完成记录收进下方历史卡片；底部工具栏「N 个下载 / 日志 / 打开文件夹 / 清除记录」；日志默认收起；设置、关于同为浅色。
- 1.0.6：`WindowStyle=None` + `WindowChrome` 自定义标题栏；左上角红黄绿圆灯（悬停显示符号和 ToolTip），顶部/标题区拖动窗口、双击最大化/还原、四边可拉伸；去掉「保存到」行与底部「＋ 新建下载」；输入框提示「粘贴链接到这里」；下载目录只从设置读取（`settings.txt` 的 `default=`），`folderBox` 仅为内部字段、不在界面树里。
- 1.0.7：窗口 880×500（高度从 640 缩到 500，MinHeight 460）；输入框右侧恢复绿色「下载」按钮（`DownloadButton`）；绿灯改为全屏/还原（`MaximizeButton`，点击切最大化/正常），红=关闭、黄=最小化不变。
- 1.0.8：左上三颗圆灯再往边角靠（topStrip 负 margin (-14,-8)：窗口内约 12px/11px）；窗口改圆角矩形（`DwmSetWindowAttribute` 的 `DWMWA_WINDOW_CORNER_PREFERENCE=33`，`DWMWCP_ROUND=2`，Win11 生效）；`⋯` 菜单新增「深色模式」项（勾选态），主题存 `settings.txt` 的 `theme=dark`，切换时 `RestartWindow()` 在相同位置重建窗口（下载中禁止切换）。主/菜单/设置/关于/进度条都有深色板（`WindowBg #1B1F27`、卡片 `#212630`、字段 `#232833`、线 `#343B48`、文字 `#E8EAF0`）。
- 1.0.9 改名：中文名「捕风」、英文名「WindCatch」；界面左上「捕风」+ 小字 WindCatch，`Title=WindCatch`，提示框标题「捕风」，关于显示 捕风/WindCatch 与 WindCatch Core；exe 改 `WindCatch.exe`、内核改 `WindCatch-core.exe`（`Engine.CorePath` 同步）；设置目录改 `%APPDATA%\WindCatch\settings.txt`；设置只读写这个文件。
- 1.0.10：绿灯悬停符号 `+` → `⤢`（U+2922，斜向拉伸箭头）；红黄灯 `×`/`−` 不变；三颗灯的符号字体设为 `Segoe UI Symbol`（Segoe UI 本身没有 U+2922，Segoe UI Symbol 有）。仅符号变化，行为不变。
- 1.0.11：`⤢` 字体字符形状/方向/位置不理想（极光反馈“方向反了、图标错位”），改为矢量图标 `BuildExpandGlyph()`：`System.Windows.Shapes.Path`（14×14，Stroke `#006500`，粗细 1.15，圆头圆角）画 2.4..11.6 的右上/左下双向箭头，由叠在圆灯里的 ContentPresenter 自动居中；`MakeTrafficLight` 增加 `UIElement` 重载（红黄灯仍用文本符号）。
- 1.0.12：按极光反馈，绿灯悬停符号改回原来的 `+`（删掉 1.0.11 的矢量图标和 UIElement 重载）；删除所有 `ToolTip`（红黄绿灯和「⋯」），鼠标悬停不再弹提示框；`AutomationProperties.Name` 仍保留用于无障碍/UIA。
- 1.1.0：设置窗新增「百度网盘」区域（转换卡 + 百度登录 Cookie 输入；对话框 620×590）。主界面粘贴到百度分享文字时保留「链接+提取码」；`Baidu.cs` 走 `/api/convertUrl`（JSON {link,card}）→ `targetPath` → `/api/filemetas?target=[…]&dlink=1`（失败再回退 `/api/list` + `/api/filemetas?fsids=[…]`）→ curl 下载；curl 从 stdin 读取 cookie 配置（`-K -`），Cookie 不进命令行。BDUSS/STOKEN 用 `ProtectedData`（DPAPI、CurrentUser）加密存 settings.txt，键为 `bduss=`/`stoken=`、`baiducard=`；Cookie 输入框可粘贴整段 Cookie 或 `BDUSS=…; STOKEN=…`。限制：只支持单个文件分享（文件夹提示手动下载）、登录仅手动 Cookie（未做扫码）、转换必须和登录 Cookie 同一百度账号。
- 1.2.0：并行下载 + 清除记录修复。去掉单一“当前任务卡 + 历史”的模型，改成活动任务卡片列表 + 历史记录区：每次下载创建 `DownloadTask`（内嵌类：各自 Runner/Card/Progress/Cancel/Stage/ResolveCancelled/LogName）；进行中的卡片放 `activePanel` 顶部，各自独立进度和取消；完成/失败/取消后立刻移入 `historyPanel`（最多 30 条）。空状态 `idleCard` 只在 active=0 且 history=0 时显示。`下载` 按钮不再因有任务而禁用，可随时继续添加任务；`ClearHistory` 不再因有任务而早退——有 active 时保留活动卡、只清历史；无 active 时清历史 + 日志 + 打开文件夹状态并回到空态。日志按任务加 `[抖音]/[百度网盘]/[域名]` 前缀（每条任务各自去重）。`ToggleDarkMode`/退出确认按 activeTasks 判断；每个任务卡有独立 `TaskCancelButtonN`。`Engine` 新增 `ReserveOutputPath/ReleaseOutputPath`，`UniquePath` 检查保留路径；`LaunchTask` 预留、`FinishTask` 释放，解决并行同名文件。`FinishTask` 统一负责成功/失败/取消的历史落盘、错误提示、打开按钮和自动打开。`StartDownload` 移除了 `if (running) return`，Douyin/Baidu 解析改为每个任务带自己的取消标记并行执行。
- 1.2.1：活动任务卡右下角加小号下载速度（`TaskSpeedN`，11px Muted，`MinWidth=78`，右侧对齐；不与标题/取消抢位置）。`DispatcherTimer` 每秒算一次：非网页任务用输出文件字节增长计算；网页任务解析 yt-dlp 行里的 `at X.XXMiB/s`（`SpeedRegex`），任务解析/转存阶段无速度、完成/取消后随活动卡消失；取消时清空。`LaunchTask` 重置采样基线；`Closed` 停 timer。
- 1.2.2：设置窗改为左侧导航 + 右侧页面（720×500）：左侧栏背景 CardBg + 右分隔线，标题「设置」；两个 `MakeSettingsNavButton`（`SettingsNavGeneral` 通用 / `SettingsNavBaidu` 百度网盘），选中项浅绿底 + 成功色文字 + SemiBold，未选中透明；`SettingsNavTemplate` 由 `MakeSettingsNavButton` 解析并带 hover/press。右侧 `content` 三行（页面标题 / 页面面板 / 保存取消），`generalPanel` 与 `baiduPanel` 同格切换，字段仍用原控件名和保存校验（切换 page 用 `showPage("general"|"baidu")` 闭包）。旧的「百度网盘」独立标题并入页面标题。深色下侧栏 CardBg、选中 #1F3528、成功色 #3DD68C。
- 1.3.0：设置 / 关于 / 百度网盘登录三个对话框统一自定义标题栏：`PrepareCustomDialog`（WindowStyle=None + WindowChrome + DWM 圆角）、`BuildDialogTitleStrip`（28px 顶栏、左侧单个红色关闭灯，`SettingsCloseButton` / `AboutCloseButton` / `BaiduLoginCloseButton`，顶栏可拖动）、`WrapDialogContent`（1px 外框）。百度页新增 `BaiduLoginButton`；`BaiduLoginUi.cs`（MainWindow partial）实现 `ShowBaiduLoginDialog`：Engine 依次 `RequestBaiduQrLogin`（getqrcode → sign + imgurl）/`DownloadBaiduQrImage`/`PollBaiduQrLogin`（channel/unicast JSONP，`channel_v.status`/`v`，30s 单次超时循环、总 4 分钟）/`CompleteBaiduQrLogin`（qrbdusslogin，解析 `data.session.bduss` 与 `stokenList` 里 netdisk 的 STOKEN；单引号 JSON 清理）。后台轮询 + Dispatcher；成功自动关闭并把 `BDUSS=…; STOKEN=…` 填回 cookieBox，刷新按钮重启尝试；未引入第三方库。
- 1.3.1：抖音图文按图片下载。`DouyinResult` 增 `IsImagePost/ImageUrls/ImageExtensions`；`ResolveDouyin` 先看 `item.images`（非空就按图文处理，早于 video 占位地址），每张从 `url_list` 优先选 `.jpeg`（去水印版），否则 webp，解析失败才回退 `download_url_list`；`CreateDouyinPlan` 对图文走 `CreateDouyinImagePlan`，产出 `标题_01.jpg` 等 `ImageOutputPaths`，用一条多 `--output/URL` 的 curl 命令下载；`DownloadPlan` 加 `IsImagePost/ImageCount/ImageOutputPaths`，`DownloadRunner` 校验/清理全部图片输出；`MainWindow` 对图文任务进度条用 indeterminate、忽略 curl 的逐文件百分比，速度按 `ImageOutputPaths` 总字节算，成功后记录显示「抖音图文 · N 张 · 总大小」并保留作品标题；`Program --selftest` 增 `ISIMAGE/IMAGES/IMAGE_FILES` 报告。
- 1.4.0：设置保存不关窗 + 登录持久化/退出 + 下载后自动删网盘文件。`MainWindow` 设置窗：Save 改为 `PersistSettings` 后留在当前页，底部 `savedHint` 显示「已保存」并用 `DispatcherTimer` 2.5s 清掉；二维码登录成功自动解析并写回 `baiduBduss/baiduStoken` + `PersistSettings()`，重开显示「已登录（Cookie 已保存）」；新增 `BaiduLogoutButton`（清本机 Cookie、立即持久化、不发网络登出），`refreshBaiduLoginUi()` 按输入框/已保存值切换提示和退出按钮；新增 `BaiduDeleteAfterCheck`（`baidudeleteafter=true|false` 持久化）；`DownloadTask` 记 `BaiduTargetPath/BaiduBduss/BaiduStoken/BaiduCleanup`，成功后 `TaskStage.CleaningUp` + 后台 `Engine.DeleteBaiduOwnFile`，成功日志/失败 MessageBox；`Baidu.cs` 新 `DeleteBaiduOwnFile` 调 `POST https://pan.baidu.com/api/filemanager?async=2&onnest=fail&opera=delete...`，body `filelist=[path]`，bdstoken + BDUSS/STOKEN，errno -6/132 专项提示。
- 1.7.5：Windows 与 Android 版本号统一为 1.7.5；Android 关于窗改成读取 APK `versionName`（原硬编码 1.6.6）；抖音两端改为分辨率优先，同分辨率再比码率（4K H.265 码率略低也保留）。
- 1.7.0：抖音详情 `bit_rate` 按最高分辨率选完整 MP4；1.6.9 增加哔哩哔哩扫码登录页（QRCoder 本地生码，`passport.bilibili.com` 轮询，成功后回填 Cookie）；1.6.8 抖音最高画质、小红书原图和 B 站 Cookie/最高格式。
- 1.6.7：新增小红书视频/图文/短链下载；抖音和小红书实况图同时保存静态图与实况 MP4，图片候选优先 GIF/WebP。`Xiaohongshu.cs` 兼容新版 `noteData.data.noteData` 与旧版 `note.noteDetailMap` 结构；抖音图文通过网页详情接口补齐 `images[].video`，仍以分享页图片作降级。 
- 1.6.6：项目目录统一为 `windcatch-gui`/`windcatch-core`，开发文档与内核帮助文本全部改为 WindCatch 名称，旧版本安装包、便携包和原始源码归档已删除。安装程序默认目录改为 `C:\Program Files\WindCatch`，`InstallerProgram`/`UninstallProgram` 使用 `installer\admin.manifest` 的 `requireAdministrator`；`GetInitialInstallDir` 不再沿用 HKCU 里的旧安装位置，新装默认 Program Files；GUI 本身仍 `asInvoker`。修复百度网盘多文件分享。转换服务返回的 `targetPath` 可能是 `<br>` 分隔的多条网盘路径，之前被当成一个不存在的文件，回退列出父目录后报 errno -7；现在 `SplitBaiduTargetPaths` 拆分并去重，`BaiduResolveResult.TargetPaths` 保存全部目标，多目标走 `ResolveBaiduTargetPaths`/`CreateBaiduBatchPlan`，作为同一任务按队列下载（`plan.IsBaiduBatch`），自动删除改为清理全部目标路径（`task.BaiduTargetPaths`）。
- 1.6.5：转换卡服务器地址默认留空，不再预置 `https://xz.xiayucc.cn`；`Baidu.cs` 移除 `DefaultBaiduConverterBase`，`TryNormalizeBaiduConverterBase` 允许空值且不再回落默认，`NormalizeBaiduConverterBase` 空/非法返回空，`ResolveBaiduShare(..., converterBase)` 与 `ConvertBaiduShare` 对空地址抛错；`MainWindow` 开始百度下载前检查服务器地址，设置页空值照常保存（不写 `baiduserver`）；`HasBaiduConverterBase` 取代 `IsCustomBaiduConverterBase`。
- 1.6.4：设置窗放宽到 760×560；关于窗口文字居中，删掉 DRM 声明行并加“本软件仅供交流学习，请于下载后24h内删除。”；应用图标改为蓝绿渐变（白色下载箭头保留），exe/任务栏/窗口图标同步。安装包：新增自写安装器（`installer/` + `CHANGELOG.txt` + `build-installer.ps1`），安装完成页勾选运行。
- 1.6.3：设置窗高度 500→540；百度页底部自动删除复选框一行不再被裁切（1.6.2 加服务器地址后在部分缩放下只露出上半截）。
- 1.6.2：百度 Cookie 帮助文本——在“百度账号一致。”后换行；“也可以手动粘贴 Cookie：浏览器登录…”同一段、去掉括号。
- 1.6.1：百度页字段顺序调整——服务器地址放上面、转换卡（卡密）放下面。
- 1.6.0：转换卡服务器地址可配置。新增 `TryNormalizeBaiduConverterBase`（必须 http/https、去末尾斜杠）、`ResolveBaiduShare(..., converterBase)` 重载并把 base 传给 `ConvertBaiduShare`（请求 base + `/api/convertUrl`，Referer base + `/convert`）；设置百度页在卡密和 Cookie 之间加 `BaiduServerBox`，保存时校验/规范化，写 `settings.txt` 的 `baiduserver=`，启动读取；`StartBaiduDownload` 捕获服务器地址传给解析，任务日志加「转换服务：…」；设置页高度保持 720×500。1.6.5 起不再有默认服务器。
- 1.5.2：对话框标题栏红灯左边距从 11 再调到 6（设置/百度登录/关于共用 `BuildDialogTitleStrip`），更贴近窗口左缘。
- 1.5.1：设置百度页文案精简：自动删除复选框下方不显示说明文本；Cookie 说明在「也可以手动粘贴 Cookie」后换行，并删掉「只存本机」描述；`BuildDialogTitleStrip` 左侧红灯 margin 从 16 调到 11，让设置/登录/关于窗的红灯位置对齐主窗口。
- 1.5.0：百度网盘文件夹分享按队列下载。`BaiduResolveResult` 增 `IsFolder/Bdstoken/FolderItems`，`BaiduFolderItem` 含 RemotePath/RelativePath/Size；`ResolveBaiduShare` 先 `TryGetBaiduTargetInfo` 判 isdir，文件夹用 `ListBaiduFolderItems` 递归 `/api/list`（200/页）并排序；`CreateBaiduPlan` 走 `CreateBaiduFolderPlan`，在默认目录下 `UniqueDirectory` 建同名本地文件夹、`SafeBaiduRelativePath` 清洗并保留目录结构、为每个文件规划输出路径；`DownloadRunner` 以 `folderMode` 逐个文件下载（每个文件前用 `Engine.GetBaiduFolderFileDlink` 现取 dlink，避免过期），每文件一个 curl 进程，`--fail`、Cookie 仍走 stdin，累计字节进度并上报 `BatchIndex/BatchCount`，取消/失败只删当前半截文件并保留已完成文件，未全部成功时跳过自动删除；`MainWindow` 文件夹进度显示「X%（i/N）」、标题/完成记录用文件夹名和 N 个文件、速度按全部输出合计、`OpenFolder` 支持打开目录；自动删网盘文件夹只在整批成功后执行。

- 粘贴/开始下载时从整段文字里提取第一个 http(s) 链接：只吃 URL 字符（RFC 3986），止于空格、中文和标点；去掉尾部 `.,;:!?'"` 和不成对的右括号。粘贴事件里直接替换输入框；开始下载时再提取一次兜底。
- 链接分类：抖音域名（douyin.com / iesdouyin.com）→ 抖音专用流程；`.m3u8` → ffmpeg；常见音视频后缀 → curl；其余 → yt-dlp（与 Rust 内核一致）。
- 抖音：短链 `v.douyin.com/<code>` 先手动跟 302 找视频 ID；再取 `https://www.iesdouyin.com/share/video/<id>/`（移动 UA，不需要 Cookie），解析其中的 `window._ROUTER_DATA` JSON（`loaderData[*].videoInfoRes.item_list[0].video.play_addr.url_list[0]`），把 `play_addr` 文件交给 `tools\curl.exe` 直接下载（带手机 UA + Referer）。不经过 yt-dlp，因为 yt-dlp 的 Douyin 提取器现在请求网页详情接口会 403。
- 抖音的 `play` 地址常被接口临时返回空 `200 application/json`（Content-Length 0）；所以先试无水印的 `/play/`，空/失败时自动重试（第 2 次起换 `playwm` 原地址，最多 3 次）。curl 退出 0 但输出 0 字节也算失败，删文件重试，不会报「成功」。
- 直链/HLS 输出用「文件夹\文件名」，删除查询串后的文件名只保留字母数字与 `.-_`，重名自动加 ` (n)`。
- 网页链接用 `文件夹\%(title)s.%(ext)s` 模板交给 yt-dlp。
- 找同目录内核和 `tools\curl.exe`、`tools\ffmpeg.exe`、`tools\yt-dlp.exe`，路径显式传给内核。
- 子进程输出按行嗅探编码：先按严格 UTF-8，解码失败回退 GBK（Rust/curl/FFmpeg 输出 UTF-8，yt-dlp 在中文 Windows 输出 GBK）。
- 取消会 `taskkill /T /F` 整个进程树，并删除直链/HLS 的半成品。
- 默认下载目录：`SHGetKnownFolderPath(FOLDERID_Downloads)`（GUID `374DE290-123F-4565-9164-39C4925E467B`）取 Windows 已知文件夹，不拼 `%USERPROFILE%\Downloads`（Downloads 可能被重定向到别的盘，本机是 `D:\下载`）；失败再退回注册表 User Shell Folders。
- 主界面文件夹行在 1.0.6 已移除；`folderBox` 只作为内部隐藏字段保存默认下载路径（默认路径只在「⋯ → 设置…」里改）。
- 右上角低调「⋯」按钮（AutomationId=`MoreMenuButton`，Name=`更多`）切换自绘 Popup（Border + Button，Opened 时把面板右边缘对齐按钮）：深色模式 / 设置… / 关于…。设置窗左侧分「通用 / 百度网盘」两栏：通用页改默认下载路径（浏览、恢复系统默认）和「下载完成后自动打开文件夹」（`settings.txt` 的 `autoopen=true|false`，默认关）；百度网盘页填转换卡/Cookie，并有「登录百度网盘」扫码登录按钮；关于窗显示 `AppVersion`、内核/界面/内置工具版本。设置/关于/登录窗均为自定义标题栏、左侧红灯。`settings.txt` 按 `key=value` 逐行解析成字典（`default=`、`autoopen=`、`theme=dark`、`baiducard=`、`bduss=`、`stoken=`；后两个是 DPAPI 密文），无自定义默认、autoopen=false、非深色且无百度凭据时删除该文件。

## 打包

当前发布只保留安装包，不再保留便携包 zip。
本次工具版本：curl 8.8.0（Win11 自带）、FFmpeg 9.1 essentials、yt-dlp 2026.12.12。
当前版本 1.7.5（2027-01-02）：安装包 `../dist/WindCatch-1.7.5-Setup.exe`；更新日志 `../dist/更新日志.txt`。构建需在 ASCII 临时目录（build.ps1 会 staging）。

## 安装包

`build-installer.ps1` 从当前版本便携 zip 取 `WindCatch-core.exe` 和 `tools`，补上刚编译的 `WindCatch.exe`、`PACKAGE-README.txt` 和 `CHANGELOG.txt`；再生成根目录式 `payload.zip`，编出约 41KB 的独立 `Uninstall.exe`，最后编 Setup 并嵌入 `app.ico`、`payload.zip`、`changelog.txt`、`Uninstall.exe`。构建用的便携底包不再随发布保留：

- 安装器：WPF 640×600，默认 `C:\Program Files\WindCatch`（`requireAdministrator`，安装/卸载都要 UAC），可编辑和浏览；安装页显示完整更新日志；安装完成后单独一页，默认勾选「运行 捕风 WindCatch」。
- 目录自动补全：浏览选中父目录、手动改路径失焦，或 `/dir=` 传父目录时，都会自动追加 `WindCatch`；已经以 `WindCatch` 结尾则不重复。
- 签名：默认**不签名**，和快览一致（自签名证书不会消除 SmartScreen，反而会呈现“签名无效/未知发布者”；之前生成的 CN=极光 自签证书已从当前用户证书库删除）。需要时显式加 `-Sign`，脚本才在 `Cert:\CurrentUser\My` 查找 Subject=`CN=极光` 的 CodeSigningCert 签 `WindCatch.exe`、`Uninstall.exe`、Setup；`-SignSubject` 可改。真正受信任需 CA 代码签名证书；要免 SmartScreen 提示还需下载信誉，单纯签名不保证。
- 安装写入：payload 解压到安装目录；桌面/开始菜单快捷方式「捕风 WindCatch.lnk」；HKCU 卸载项 `Software\Microsoft\Windows\CurrentVersion\Uninstall\WindCatch`；安装目录内有 `Uninstall.exe`。
- 私密数据边界：安装包不含 `settings.txt`；Baidu 转换卡和登录状态在 `%APPDATA%\WindCatch\settings.txt`（本机用户数据，卸载保留）。`build-installer.ps1` 解包后会检查 payload 里是否有 `settings.txt`，有则直接拒绝打包。
- 卸载 `Uninstall.exe`（也支持 `/silent`）会删除其安装的文件、快捷方式和注册表项，保留 `%APPDATA%\WindCatch` 的数据。
- 静默测试参数：`/silent /dir=<路径> /noshortcuts /noregistry /nolaunch`；`/nolaunch` 只影响静默安装，安装器界面仍会在完成页勾选运行（`LaunchAfterInstall` 默认 true）。

## 注意

工作区目录带 Low Mandatory Level，里面的 exe 继承低完整性，运行后无法写 Temp/下载目录，PyInstaller 的 yt-dlp 会报「Could not create temporary directory!」。
测试和打包请在 `%TEMP%` 等普通目录进行；交付的 zip 也要让用户解压到普通目录（桌面等）再运行。详见记忆库 `skills/dsh-windows-env.md`。
