using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace WindCatch
{
    public class DownloadPlan
    {
        public string Url;
        public string Folder;
        public string OutputPath;
        public bool IsHls;
        public bool IsDirect;
        public bool IsWebpage;
        public bool DirectYtDlp;
        public string YtDlpArguments;
        public bool IsDouyin;
        public bool CustomCurl;
        public string CustomCurlArguments;
        public string CustomCurlStdin;
        public string FallbackCurlArguments;
        public bool IsBaidu;
        public bool IsBaiduFolder;
        public bool IsBaiduBatch;
        public string LocalFolder;
        public List<BaiduFolderItem> BaiduFolderItems;
        public string BaiduBduss;
        public string BaiduStoken;
        public string BaiduBdstoken;
        public bool IsImagePost;
        public int ImageCount;
        public string[] ImageOutputPaths;
        public string[] LiveVideoOutputPaths;
        public int LiveVideoCount;
        public string DisplayTitle;
        public string DisplaySubtitle;
        public int MaxAttempts;
        public string LogNote;
    }

    public class DownloadProgress
    {
        public string Line;
        public double? Percent;
        public string SavedPath;
        public int BatchIndex;
        public int BatchCount;
    }

    public class DownloadResult
    {
        public bool Success;
        public bool Cancelled;
        public int ExitCode;
        public string SavedPath;
        public string Error;
        public string Output;
    }

    public static partial class Engine
    {
        private static readonly Guid DownloadsFolderId = new Guid("374DE290-123F-4565-9164-39C4925E467B");

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHGetKnownFolderPath(ref Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);

        [DllImport("ole32.dll")]
        private static extern void CoTaskMemFree(IntPtr pv);

        // The real "Downloads" known folder: it may be redirected to another drive (e.g. D:\下载).
        public static string GetSystemDownloadsFolder()
        {
            try
            {
                Guid id = DownloadsFolderId;
                IntPtr pointer = IntPtr.Zero;
                int hr = SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out pointer);
                try
                {
                    if (hr == 0 && pointer != IntPtr.Zero)
                    {
                        string path = Marshal.PtrToStringUni(pointer);
                        if (!string.IsNullOrEmpty(path)) return path;
                    }
                }
                finally
                {
                    if (pointer != IntPtr.Zero) CoTaskMemFree(pointer);
                }
            }
            catch { }
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders"))
                {
                    if (key != null)
                    {
                        string value = key.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") as string;
                        if (!string.IsNullOrEmpty(value))
                        {
                            value = Environment.ExpandEnvironmentVariables(value);
                            if (!string.IsNullOrEmpty(value)) return value;
                        }
                    }
                }
            }
            catch { }
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(home)) return Path.Combine(home, "Downloads");
            return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        }

        public static string Quote(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        private static readonly string[] DirectExtensions = { ".mp4", ".m4v", ".mov", ".mkv", ".webm", ".mp3", ".m4a", ".aac", ".wav", ".flac", ".ogg", ".ts" };

        public static string AppDir { get { return AppDomain.CurrentDomain.BaseDirectory; } }
        public static string CorePath { get { return Path.Combine(AppDir, "WindCatch-core.exe"); } }
        public static string ToolPath(string name) { return Path.Combine(Path.Combine(AppDir, "tools"), name); }

        public static string ValidateUrl(string raw)
        {
            string url = (raw ?? "").Trim();
            Uri uri;
            if (url.Length == 0) return "请先粘贴链接。";
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) return "这不是一个完整的链接。";
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return "只支持 http:// 和 https:// 链接。";
            if (url.IndexOf('"') >= 0) return "链接里不能包含双引号。";
            return null;
        }

        public static string CheckEngineFiles()
        {
            if (!File.Exists(CorePath)) return "缺少核心程序：" + CorePath;
            string[] tools = { "curl.exe", "ffmpeg.exe", "yt-dlp.exe" };
            foreach (string tool in tools)
            {
                string path = ToolPath(tool);
                if (!File.Exists(path)) return "缺少内置工具：" + path;
            }
            return null;
        }

        public static DownloadPlan CreatePlan(string rawUrl, string folder)
        {
            string url = rawUrl.Trim();
            var plan = new DownloadPlan();
            plan.Url = url;
            plan.Folder = folder;
            plan.IsHls = IsHls(url);
            plan.IsDirect = !plan.IsHls && IsDirect(url);
            plan.IsWebpage = !plan.IsHls && !plan.IsDirect;
            if (plan.IsWebpage)
            {
                plan.OutputPath = Path.Combine(folder, "%(title)s.%(ext)s");
            }
            else
            {
                string name = DefaultName(url, plan.IsHls);
                plan.OutputPath = UniquePath(Path.Combine(folder, name));
            }
            return plan;
        }

        private static string PathPart(string url)
        {
            int cut = url.IndexOfAny(new[] { '?', '#' });
            return cut < 0 ? url : url.Substring(0, cut);
        }

        public static bool IsHls(string url)
        {
            return PathPart(url).ToLowerInvariant().EndsWith(".m3u8");
        }

        public static bool IsDirect(string url)
        {
            string lower = PathPart(url).ToLowerInvariant();
            foreach (string ext in DirectExtensions)
            {
                if (lower.EndsWith(ext)) return true;
            }
            return false;
        }

        public static string DefaultName(string url, bool isHls)
        {
            string path = PathPart(url);
            int slash = path.LastIndexOf('/');
            string name = slash < 0 ? path : path.Substring(slash + 1);
            var sb = new StringBuilder();
            foreach (char c in name)
            {
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '-' || c == '_';
                sb.Append(ok ? c : '_');
            }
            string safe = sb.ToString();
            if (safe.Length == 0 || safe == "." || safe == "..")
            {
                return isHls ? "download.mp4" : "download.bin";
            }
            if (isHls)
            {
                if (safe.ToLowerInvariant().EndsWith(".m3u8")) safe = safe.Substring(0, safe.Length - 5);
                if (!safe.ToLowerInvariant().EndsWith(".mp4")) safe += ".mp4";
            }
            return safe;
        }

        private static readonly object OutputPathGate = new object();
        private static readonly HashSet<string> ReservedOutputPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static void ReserveOutputPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                string full = Path.GetFullPath(path);
                lock (OutputPathGate) ReservedOutputPaths.Add(full);
            }
            catch { }
        }

        public static void ReleaseOutputPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                string full = Path.GetFullPath(path);
                lock (OutputPathGate) ReservedOutputPaths.Remove(full);
            }
            catch { }
        }

        private static bool IsOutputPathReserved(string path)
        {
            try
            {
                string full = Path.GetFullPath(path);
                lock (OutputPathGate) return ReservedOutputPaths.Contains(full);
            }
            catch { return false; }
        }

        public static string UniquePath(string path)
        {
            if (!File.Exists(path) && !IsOutputPathReserved(path)) return path;
            string dir = Path.GetDirectoryName(path);
            string name = Path.GetFileNameWithoutExtension(path);
            string ext = Path.GetExtension(path);
            for (int i = 1; i < 1000; i++)
            {
                string candidate = Path.Combine(dir, name + " (" + i + ")" + ext);
                if (!File.Exists(candidate) && !IsOutputPathReserved(candidate)) return candidate;
            }
            throw new IOException("同名文件太多，无法自动命名：" + path);
        }
    }

    public class DownloadRunner
    {
        private static readonly Regex PercentRegex = new Regex(@"(?<![0-9])(100(?:\.0+)?|[0-9]{1,2}(?:\.[0-9]+)?)\s*%", RegexOptions.Compiled);
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private static Encoding fallbackEncoding;
        private readonly object gate = new object();
        private readonly StringBuilder output = new StringBuilder();
        private readonly System.Threading.ManualResetEventSlim readersDone = new System.Threading.ManualResetEventSlim(false);
        private int readersRemaining;
        private Process process;
        private DownloadPlan plan;
        private double? percent;
        private string savedPath;
        private string error;
        private volatile bool cancelling;
        private DateTime startedAt;
        private bool folderMode;
        private int folderCount;
        private int folderCurrentIndex;
        private long folderTotalBytes;
        private long folderCompletedBytes;
        private long folderCurrentSize;
        private double folderCurrentPercent;
        private bool folderUseBytes;

        public event Action<DownloadProgress> Progress;
        public event Action<DownloadResult> Completed;

        public void Start(DownloadPlan p)
        {
            plan = p;
            lock (gate) output.Length = 0;
            percent = null;
            savedPath = null;
            error = null;
            cancelling = false;
            Directory.CreateDirectory(plan.Folder);
            string engineError = plan.CustomCurl
                ? (File.Exists(Engine.ToolPath("curl.exe")) ? null : "缺少内置工具：" + Engine.ToolPath("curl.exe"))
                : Engine.CheckEngineFiles();
            if (engineError != null) throw new FileNotFoundException(engineError);
            startedAt = DateTime.Now;
            folderMode = plan.IsBaiduFolder && plan.BaiduFolderItems != null && plan.BaiduFolderItems.Count > 0;
            folderCount = folderMode ? plan.BaiduFolderItems.Count : 0;
            folderCurrentIndex = 0;
            folderTotalBytes = 0;
            folderCompletedBytes = 0;
            folderCurrentSize = 0;
            folderCurrentPercent = 0;
            if (folderMode)
            {
                foreach (BaiduFolderItem item in plan.BaiduFolderItems)
                {
                    if (item.Size > 0) folderTotalBytes += item.Size;
                }
            }
            folderUseBytes = folderTotalBytes > 0;
            ThreadPool.QueueUserWorkItem(delegate
            {
                if (folderMode) RunBaiduFolder();
                else RunAttempts();
            });
        }

        private ProcessStartInfo BuildProcessStartInfo(int attempt)
        {
            var psi = new ProcessStartInfo();
            if (plan.CustomCurl)
            {
                psi.FileName = Engine.ToolPath("curl.exe");
                string args = plan.CustomCurlArguments;
                if (attempt > 0 && !string.IsNullOrEmpty(plan.FallbackCurlArguments)) args = plan.FallbackCurlArguments;
                psi.Arguments = args;
                if (!string.IsNullOrEmpty(plan.CustomCurlStdin)) psi.RedirectStandardInput = true;
            }
            else if (plan.DirectYtDlp)
            {
                psi.FileName = Engine.ToolPath("yt-dlp.exe");
                psi.Arguments = plan.YtDlpArguments;
            }
            else
            {
                psi.FileName = Engine.CorePath;
                psi.Arguments = BuildArguments(plan);
            }
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.WorkingDirectory = plan.Folder;
            try { psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8"; } catch { }
            return psi;
        }

        private void ReadLoop(Stream stream)
        {
            try
            {
                var buffer = new byte[8192];
                var pending = new MemoryStream(256);
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    for (int i = 0; i < read; i++)
                    {
                        byte b = buffer[i];
                        if (b == 10 || b == 13) FlushLine(pending);
                        else pending.WriteByte(b);
                    }
                }
                FlushLine(pending);
            }
            catch { }
            if (Interlocked.Decrement(ref readersRemaining) == 0) readersDone.Set();
        }

        private void FlushLine(MemoryStream pending)
        {
            if (pending.Length == 0) return;
            byte[] data = pending.ToArray();
            pending.SetLength(0);
            HandleLine(DecodeLine(data));
        }

        private static string DecodeLine(byte[] data)
        {
            try
            {
                return StrictUtf8.GetString(data);
            }
            catch (DecoderFallbackException)
            {
                if (fallbackEncoding == null)
                {
                    try { fallbackEncoding = Encoding.GetEncoding(936); }
                    catch { fallbackEncoding = Encoding.Default; }
                }
                return fallbackEncoding.GetString(data);
            }
        }

        private static string BuildArguments(DownloadPlan p)
        {
            return Engine.Quote(p.Url)
                + " -o " + Engine.Quote(p.OutputPath)
                + " --curl " + Engine.Quote(Engine.ToolPath("curl.exe"))
                + " --ffmpeg " + Engine.Quote(Engine.ToolPath("ffmpeg.exe"))
                + " --yt-dlp " + Engine.Quote(Engine.ToolPath("yt-dlp.exe"));
        }

        public static bool IsBilibiliUrl(string url)
        {
            try
            {
                Uri uri;
                if (!Uri.TryCreate((url ?? "").Trim(), UriKind.Absolute, out uri)) return false;
                string host = uri.Host.ToLowerInvariant();
                return host == "bilibili.com" || host.EndsWith(".bilibili.com")
                    || host == "b23.tv" || host == "bili2233.cn";
            }
            catch { return false; }
        }

        public static string ResolveBilibiliShortLink(string url)
        {
            try
            {
                string current = (url ?? "").Trim();
                for (int i = 0; i < 8; i++)
                {
                    string canonical = CanonicalBilibiliUrl(current);
                    if (!string.IsNullOrEmpty(canonical)) return canonical;
                    if (!IsBilibiliUrl(current)) return current;
                    using (var handler = new HttpClientHandler())
                    {
                        handler.AllowAutoRedirect = false;
                        using (var client = new HttpClient(handler))
                        {
                            client.Timeout = TimeSpan.FromSeconds(20);
                            using (var request = new HttpRequestMessage(HttpMethod.Get, current))
                            {
                                request.Headers.TryAddWithoutValidation("User-Agent",
                                    "Mozilla/5.0 (Linux; Android 13; Pixel 7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Mobile Safari/537.36");
                                using (var response = client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead).Result)
                                {
                                    int code = (int)response.StatusCode;
                                    Uri location = response.Headers.Location;
                                    if (code >= 300 && code < 400 && location != null)
                                    {
                                        current = location.IsAbsoluteUri ? location.ToString() : new Uri(new Uri(current), location).ToString();
                                        continue;
                                    }
                                }
                            }
                        }
                    }
                    break;
                }
                string fallbackCanonical = CanonicalBilibiliUrl(current);
                return string.IsNullOrEmpty(fallbackCanonical) ? current : fallbackCanonical;
            }
            catch { return url; }
        }

        private static string CanonicalBilibiliUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            Match match = Regex.Match(url, @"(?i)(?:/video/|/video/)?(BV[0-9A-Za-z]{10})");
            if (match.Success) return "https://www.bilibili.com/video/" + match.Groups[1].Value;
            return null;
        }

        public static void ConfigureBilibiliDirect(DownloadPlan plan, string cookie)
        {
            if (plan == null) throw new ArgumentNullException("plan");
            if (string.IsNullOrEmpty(cookie)) return;
            string cookieFile = WriteBilibiliCookieFile(cookie);
            plan.DirectYtDlp = true;
            plan.YtDlpArguments =
                "--no-playlist --no-overwrites --newline --format " + Engine.Quote("bestvideo+bestaudio/best")
                + " --ffmpeg-location " + Engine.Quote(Engine.ToolPath("ffmpeg.exe"))
                + " --cookies " + Engine.Quote(cookieFile)
                + " --output " + Engine.Quote(plan.OutputPath)
                + " -- " + Engine.Quote(plan.Url);
        }

        private static string WriteBilibiliCookieFile(string cookie)
        {
            string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WindCatch");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "bilibili.cookies.txt");
            var sb = new StringBuilder();
            sb.AppendLine("# Netscape HTTP Cookie File");
            foreach (string part in cookie.Split(';'))
            {
                string piece = part.Trim();
                if (piece.Length == 0) continue;
                int eq = piece.IndexOf('=');
                if (eq <= 0) continue;
                string name = piece.Substring(0, eq).Trim();
                string value = piece.Substring(eq + 1).Trim();
                if (name.Length == 0) continue;
                sb.Append(".bilibili.com\tTRUE\t/\tTRUE\t2147483647\t")
                    .Append(name).Append('\t').Append(value).Append('\n');
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            return path;
        }

        private void HandleLine(string line)
        {
            lock (gate) output.AppendLine(line);
            string newPath = null;
            const string destination = "[download] Destination: ";
            if (line.StartsWith(destination))
            {
                savedPath = line.Substring(destination.Length).Trim();
                newPath = savedPath;
            }
            else if (line.StartsWith("Download complete: ") && !plan.IsWebpage)
            {
                savedPath = line.Substring("Download complete: ".Length).Trim();
                newPath = savedPath;
            }
            else if (line.StartsWith("[Merger] Merging formats into \""))
            {
                string rest = line.Substring("[Merger] Merging formats into \"".Length);
                int end = rest.LastIndexOf('"');
                if (end > 0)
                {
                    savedPath = rest.Substring(0, end);
                    newPath = savedPath;
                }
            }
            else if (line.StartsWith("[download] ") && line.EndsWith(" has already been downloaded"))
            {
                const string suffix = " has already been downloaded";
                savedPath = line.Substring("[download] ".Length, line.Length - "[download] ".Length - suffix.Length);
                newPath = savedPath;
            }
            if (line.StartsWith("error:") || line.StartsWith("ERROR:")) error = line;

            double? pct = null;
            Match match = PercentRegex.Match(line);
            if (match.Success)
            {
                double value;
                if (double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                {
                    if (value >= 0 && value <= 100)
                    {
                        if (folderMode)
                        {
                            if (value > folderCurrentPercent) folderCurrentPercent = value;
                            percent = ComputeFolderPercent();
                            pct = percent;
                        }
                        else
                        {
                            if (!percent.HasValue || value > percent.Value) percent = value;
                            pct = percent;
                        }
                    }
                }
            }
            Action<DownloadProgress> handler = Progress;
            if (handler != null)
            {
                var update = new DownloadProgress();
                update.Line = line;
                update.Percent = pct;
                update.SavedPath = newPath;
                if (folderMode)
                {
                    update.BatchIndex = folderCurrentIndex;
                    update.BatchCount = folderCount;
                }
                handler(update);
            }
        }

        private void NotifyLine(string line)
        {
            Action<DownloadProgress> handler = Progress;
            if (handler == null) return;
            var update = new DownloadProgress();
            update.Line = line;
            if (folderMode)
            {
                update.BatchIndex = folderCurrentIndex;
                update.BatchCount = folderCount;
            }
            handler(update);
        }

        private ProcessStartInfo BuildFolderProcessStartInfo(string outputPath, string dlink)
        {
            var psi = new ProcessStartInfo();
            psi.FileName = Engine.ToolPath("curl.exe");
            psi.Arguments = Engine.BuildBaiduFolderCurlArguments(outputPath, dlink);
            if (!string.IsNullOrEmpty(plan.CustomCurlStdin)) psi.RedirectStandardInput = true;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.WorkingDirectory = plan.Folder;
            try { psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8"; } catch { }
            return psi;
        }

        private double ComputeFolderPercent()
        {
            if (folderCount <= 0) return 100;
            double current = Math.Max(0, Math.Min(100, folderCurrentPercent));
            if (folderUseBytes && folderTotalBytes > 0)
            {
                double currentBytes = folderCurrentSize > 0 ? folderCurrentSize * current / 100.0 : 0;
                double overall = (folderCompletedBytes + currentBytes) * 100.0 / folderTotalBytes;
                if (overall < 0) overall = 0;
                if (overall > 100) overall = 100;
                return overall;
            }
            double byCount = ((folderCurrentIndex - 1) + current / 100.0) * 100.0 / folderCount;
            if (byCount < 0) byCount = 0;
            if (byCount > 100) byCount = 100;
            return byCount;
        }

        private void NotifyFolderProgress()
        {
            Action<DownloadProgress> handler = Progress;
            if (handler == null) return;
            var update = new DownloadProgress();
            update.Percent = ComputeFolderPercent();
            update.BatchIndex = folderCurrentIndex;
            update.BatchCount = folderCount;
            handler(update);
        }

        private void RunBaiduFolder()
        {
            int exitCode = 0;
            bool success = true;
            int total = folderCount;
            for (int i = 0; i < total; i++)
            {
                if (cancelling) break;
                BaiduFolderItem item = plan.BaiduFolderItems[i];
                folderCurrentIndex = i + 1;
                folderCurrentSize = item.Size;
                folderCurrentPercent = 0;
                error = null;
                percent = ComputeFolderPercent();
                NotifyFolderProgress();
                NotifyLine("正在下载（" + (i + 1) + "/" + total + "）：" + item.RelativePath);

                string dlinkError = null;
                string dlink = null;
                try { dlink = Engine.GetBaiduFolderFileDlink(item.RemotePath, plan.BaiduBduss, plan.BaiduStoken, plan.BaiduBdstoken, out dlinkError); }
                catch (Exception ex) { dlinkError = ex.Message; }
                if (cancelling) break;
                if (string.IsNullOrEmpty(dlink))
                {
                    success = false;
                    error = "第 " + (i + 1) + "/" + total + " 个文件获取下载地址失败：" + (string.IsNullOrEmpty(dlinkError) ? "未知错误" : dlinkError);
                    break;
                }
                try
                {
                    string directory = Path.GetDirectoryName(item.OutputPath);
                    if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                }
                catch (Exception ex)
                {
                    success = false;
                    error = "创建本地文件夹失败：" + ex.Message;
                    break;
                }

                ProcessStartInfo psi = BuildFolderProcessStartInfo(item.OutputPath, dlink);
                Process current = new Process();
                try
                {
                    readersDone.Reset();
                    readersRemaining = 2;
                    current.StartInfo = psi;
                    current.Start();
                    process = current;
                    if (!string.IsNullOrEmpty(plan.CustomCurlStdin))
                    {
                        try
                        {
                            current.StandardInput.Write(plan.CustomCurlStdin);
                            current.StandardInput.Close();
                        }
                        catch { }
                    }
                }
                catch (Exception ex)
                {
                    success = false;
                    error = "启动下载程序时出错：" + ex.Message;
                    current.Dispose();
                    break;
                }
                Stream outStream = current.StandardOutput.BaseStream;
                Stream errStream = current.StandardError.BaseStream;
                ThreadPool.QueueUserWorkItem(delegate { ReadLoop(outStream); });
                ThreadPool.QueueUserWorkItem(delegate { ReadLoop(errStream); });
                try
                {
                    current.WaitForExit();
                    exitCode = current.ExitCode;
                    readersDone.Wait(5000);
                }
                catch (Exception ex)
                {
                    error = "等待下载程序时出错：" + ex.Message;
                    exitCode = -1;
                }
                if (cancelling)
                {
                    try { if (File.Exists(item.OutputPath)) File.Delete(item.OutputPath); } catch { }
                    break;
                }
                long length = 0;
                try { if (File.Exists(item.OutputPath)) length = new FileInfo(item.OutputPath).Length; } catch { }
                if (exitCode == 0 && File.Exists(item.OutputPath) && (length > 0 || item.Size == 0))
                {
                    folderCompletedBytes += length;
                    folderCurrentPercent = 100;
                    percent = ComputeFolderPercent();
                    NotifyFolderProgress();
                    continue;
                }
                success = false;
                string detail = string.IsNullOrEmpty(error) ? "退出码 " + exitCode : error;
                error = "第 " + (i + 1) + "/" + total + " 个文件下载失败：" + item.RelativePath + "（" + detail + "）";
                try { if (File.Exists(item.OutputPath)) File.Delete(item.OutputPath); } catch { }
                break;
            }
            bool wasCancelled = cancelling;
            if (wasCancelled) success = false;
            if (!success && !wasCancelled && folderCompletedBytes > 0)
            {
                error += "；已下载的文件保存在：" + plan.LocalFolder;
            }
            var result = new DownloadResult();
            result.ExitCode = exitCode;
            result.Cancelled = wasCancelled;
            result.Success = success;
            result.SavedPath = success ? plan.LocalFolder : null;
            result.Error = wasCancelled || success ? null : error;
            lock (gate) result.Output = output.ToString();
            Action<DownloadResult> handler = Completed;
            if (handler != null) handler(result);
        }

        private void RunAttempts()
        {
            int attempts = plan.CustomCurl ? Math.Max(1, plan.MaxAttempts) : 1;
            int code = -1;
            bool success = false;
            for (int attempt = 0; attempt < attempts; attempt++)
            {
                if (cancelling) break;
                if (attempt > 0)
                {
                    percent = null;
                    savedPath = null;
                    error = null;
                    NotifyLine("接口返回空结果，正在改用备用地址重试（第 " + (attempt + 1) + " 次）…");
                    Thread.Sleep(700);
                }
                ProcessStartInfo psi = BuildProcessStartInfo(attempt);
                Process current = new Process();
                try
                {
                    readersDone.Reset();
                    readersRemaining = 2;
                    current.StartInfo = psi;
                    current.Start();
                    process = current;
                    if (!string.IsNullOrEmpty(plan.CustomCurlStdin))
                    {
                        try
                        {
                            current.StandardInput.Write(plan.CustomCurlStdin);
                            current.StandardInput.Close();
                        }
                        catch { }
                    }
                }
                catch (Exception ex)
                {
                    error = "启动下载程序时出错：" + ex.Message;
                    code = -1;
                    current.Dispose();
                    if (attempt >= attempts - 1) break;
                    continue;
                }
                Stream outStream = current.StandardOutput.BaseStream;
                Stream errStream = current.StandardError.BaseStream;
                ThreadPool.QueueUserWorkItem(delegate { ReadLoop(outStream); });
                ThreadPool.QueueUserWorkItem(delegate { ReadLoop(errStream); });
                try
                {
                    current.WaitForExit();
                    code = current.ExitCode;
                    readersDone.Wait(5000);
                }
                catch (Exception ex)
                {
                    error = "等待下载程序时出错：" + ex.Message;
                    code = -1;
                }
                if (cancelling) break;
                bool ok = code == 0;
                if (ok && plan.CustomCurl)
                {
                    if (plan.IsImagePost && plan.ImageOutputPaths != null && plan.ImageOutputPaths.Length > 0)
                    {
                        foreach (string imagePath in plan.ImageOutputPaths)
                        {
                            long imageLength = 0;
                            try { if (File.Exists(imagePath)) imageLength = new FileInfo(imagePath).Length; } catch { }
                            if (imageLength <= 0)
                            {
                                ok = false;
                                error = "有图片没有下载完整（可能被接口临时限流）。";
                                break;
                            }
                        }
                        if (ok && plan.LiveVideoOutputPaths != null && plan.LiveVideoOutputPaths.Length > 0)
                        {
                            foreach (string livePath in plan.LiveVideoOutputPaths)
                            {
                                long liveLength = 0;
                                try { if (File.Exists(livePath)) liveLength = new FileInfo(livePath).Length; } catch { }
                                if (liveLength <= 0)
                                {
                                    ok = false;
                                    error = "有实况视频没有下载完整（可能被接口临时限流）。";
                                    break;
                                }
                            }
                        }
                    }
                    else
                    {
                        long length = 0;
                        try { if (File.Exists(plan.OutputPath)) length = new FileInfo(plan.OutputPath).Length; } catch { }
                        if (length <= 0)
                        {
                            ok = false;
                            error = "下载结果为空（可能被接口临时限流）。";
                        }
                    }
                }
                if (ok)
                {
                    success = true;
                    break;
                }
                if (plan.CustomCurl)
                {
                    DeleteOutputFiles(plan);
                }
            }
            bool wasCancelled = cancelling;
            if (wasCancelled && !plan.IsWebpage)
            {
                DeleteOutputFiles(plan);
            }
            if (wasCancelled) success = false;
            string finalPath = savedPath;
            if (success && plan.CustomCurl && File.Exists(plan.OutputPath))
            {
                finalPath = plan.OutputPath;
            }
            if (success && plan.IsWebpage && (string.IsNullOrEmpty(finalPath) || !File.Exists(finalPath)))
            {
                finalPath = FindNewest(plan.Folder, startedAt);
            }
            var result = new DownloadResult();
            result.ExitCode = code;
            result.Cancelled = wasCancelled;
            result.Success = success;
            result.SavedPath = finalPath;
            result.Error = wasCancelled || success ? null : error;
            lock (gate) result.Output = output.ToString();
            Action<DownloadResult> handler = Completed;
            if (handler != null) handler(result);
        }

        private static void DeleteOutputFiles(DownloadPlan plan)
        {
            if (plan == null) return;
            if (plan.IsImagePost && plan.ImageOutputPaths != null)
            {
                foreach (string path in plan.ImageOutputPaths)
                {
                    try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); } catch { }
                }
                if (plan.LiveVideoOutputPaths != null)
                {
                    foreach (string path in plan.LiveVideoOutputPaths)
                    {
                        try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); } catch { }
                    }
                }
                return;
            }
            try { if (!string.IsNullOrEmpty(plan.OutputPath) && File.Exists(plan.OutputPath)) File.Delete(plan.OutputPath); } catch { }
        }

        private static string FindNewest(string folder, DateTime since)
        {
            try
            {
                string best = null;
                DateTime bestTime = since.AddSeconds(-2);
                foreach (string file in Directory.GetFiles(folder))
                {
                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    if (ext == ".part" || ext == ".ytdl") continue;
                    DateTime time = File.GetLastWriteTime(file);
                    if (time >= bestTime)
                    {
                        bestTime = time;
                        best = file;
                    }
                }
                return best;
            }
            catch { return null; }
        }

        public void Cancel()
        {
            cancelling = true;
            Process p = process;
            if (p == null) return;
            try { if (p.HasExited) return; } catch { return; }
            try
            {
                var psi = new ProcessStartInfo("taskkill", "/PID " + p.Id + " /T /F");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                Process killer = Process.Start(psi);
                if (killer != null) killer.WaitForExit(5000);
            }
            catch
            {
                try { p.Kill(); } catch { }
            }
        }
    }
}
