using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace WindCatch
{
    public class BaiduFolderItem
    {
        public string Name;
        public string RelativePath;
        public string RemotePath;
        public long Size;
        public string OutputPath;
    }

    public class BaiduResolveResult
    {
        public string FileName;
        public string Dlink;
        public long Size;
        public string TargetPath;
        public List<string> TargetPaths;
        public bool IsFolder;
        public bool IsBatch;
        public string Bdstoken;
        public List<BaiduFolderItem> FolderItems;
        public string Error;
    }

    public class BaiduQrCodeInfo
    {
        public string Sign;
        public string ImageUrl;
        public string Error;
    }

    public class BaiduQrPollInfo
    {
        public bool Scanned;
        public string Token;
    }

    public class BaiduLoginResult
    {
        public string Bduss;
        public string Stoken;
        public string Error;
    }

    // Baidu Netdisk: a conversion-card transfer through the user-configured
    // converter server, followed by a download from the user's own netdisk.
    public static partial class Engine
    {
        private const string BaiduPanBase = "https://pan.baidu.com";
        private const string BaiduPassportBase = "https://passport.baidu.com";
        private const string BaiduPanUserAgent = "pan.baidu.com";
        private const string BaiduBrowserUserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
        private static readonly object BaiduQrCookieLock = new object();
        private static CookieContainer baiduQrCookies;

        private static readonly Regex BaiduShareRegex = new Regex(
            @"https?://(?:pan|yun)\.baidu\.com/(?:s/[A-Za-z0-9_\-]+|share/init\?surl=[A-Za-z0-9_\-]+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static bool IsBaiduShareText(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return BaiduShareRegex.IsMatch(text);
        }

        public static string NormalizeBaiduShareText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string value = text.Replace("\r", " ").Replace("\n", " ");
            value = Regex.Replace(value, @"\s+", " ").Trim();
            return value;
        }

        public static string NormalizeBaiduCard(string text)
        {
            string value = (text ?? "").Trim();
            if (value.Length == 0) return "";
            int idx = value.IndexOf("card=", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                value = value.Substring(idx + 5);
                int end = value.IndexOfAny(new[] { '&', ' ', '\t', '\r', '\n', '#', '?', '"', '\'' });
                if (end >= 0) value = value.Substring(0, end);
                try { value = Uri.UnescapeDataString(value); } catch { }
            }
            return value.Trim().Trim('"');
        }

        public static bool TryParseBaiduCookie(string text, out string bduss, out string stoken)
        {
            bduss = null;
            stoken = null;
            if (string.IsNullOrEmpty(text)) return false;
            Match m1 = Regex.Match(text, @"(?i)(?:^|[;\s])BDUSS\s*=\s*([^;\s]+)");
            Match m2 = Regex.Match(text, @"(?i)(?:^|[;\s])STOKEN\s*=\s*([^;\s]+)");
            if (!m1.Success || !m2.Success) return false;
            bduss = m1.Groups[1].Value.Trim();
            stoken = m2.Groups[1].Value.Trim();
            return bduss.Length > 0 && stoken.Length > 0;
        }

        public static bool TryNormalizeBaiduConverterBase(string value, out string normalized, out string error)
        {
            normalized = null;
            error = null;
            string text = (value ?? "").Trim();
            if (text.Length == 0)
            {
                normalized = "";
                return true;
            }
            Uri uri;
            if (!Uri.TryCreate(text, UriKind.Absolute, out uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
                || string.IsNullOrEmpty(uri.Host))
            {
                error = "转换卡服务器地址需要是完整的 http:// 或 https:// 地址。";
                return false;
            }
            normalized = text.TrimEnd('/');
            return true;
        }

        public static string NormalizeBaiduConverterBase(string value)
        {
            string normalized;
            string error;
            TryNormalizeBaiduConverterBase(value, out normalized, out error);
            return normalized ?? "";
        }

        public static bool HasBaiduConverterBase(string value)
        {
            return NormalizeBaiduConverterBase(value).Length > 0;
        }

        public static BaiduResolveResult ResolveBaiduShare(string rawText, string card, string bduss, string stoken, string converterBase)
        {
            var result = new BaiduResolveResult();
            try
            {
                string text = NormalizeBaiduShareText(rawText);
                if (!IsBaiduShareText(text)) throw new InvalidOperationException("没有找到百度网盘分享链接。");
                card = NormalizeBaiduCard(card);
                if (card.Length == 0) throw new InvalidOperationException("未填写百度转换卡（⋯ → 设置… → 百度网盘）。");
                if (string.IsNullOrEmpty(bduss) || string.IsNullOrEmpty(stoken)) throw new InvalidOperationException("未填写百度登录 Cookie（⋯ → 设置… → 百度网盘）。");
                if (!HasBaiduConverterBase(converterBase)) throw new InvalidOperationException("未填写转换卡服务器地址（⋯ → 设置… → 百度网盘）。");
                string targetText = ConvertBaiduShare(text, card, converterBase);
                result.TargetPath = targetText;
                List<string> targetPaths = SplitBaiduTargetPaths(targetText);
                result.TargetPaths = targetPaths;
                if (targetPaths.Count == 0) throw new InvalidOperationException("转换服务没有返回网盘路径。");
                string bdstoken = null;
                try { bdstoken = GetBdstoken(bduss, stoken); } catch { }
                result.Bdstoken = bdstoken;
                if (targetPaths.Count > 1)
                {
                    ResolveBaiduTargetPaths(result, targetPaths, bduss, stoken, bdstoken);
                    return result;
                }
                string targetPath = targetPaths[0];
                Dictionary<string, object> targetInfo;
                string targetInfoError;
                if (TryGetBaiduTargetInfo(targetPath, bduss, stoken, bdstoken, out targetInfo, out targetInfoError)
                    && BIsTrue(targetInfo, "isdir"))
                {
                    string folderName = BText(targetInfo, "server_filename");
                    if (string.IsNullOrEmpty(folderName)) folderName = targetPath.TrimEnd('/');
                    int slash = folderName.LastIndexOf('/');
                    if (slash >= 0) folderName = folderName.Substring(slash + 1);
                    string folderRoot = BText(targetInfo, "path");
                    if (string.IsNullOrEmpty(folderRoot)) folderRoot = targetPath;
                    var folderItems = ListBaiduFolderItems(folderRoot, bduss, stoken, bdstoken);
                    if (folderItems.Count == 0) throw new InvalidOperationException("转换结果是空文件夹「" + folderName + "」，没有可下载的文件。");
                    result.IsFolder = true;
                    result.FileName = folderName;
                    result.Size = BLong(targetInfo, "size", 0);
                    result.FolderItems = folderItems;
                }
                else
                {
                    string fileName;
                    long size;
                    string dlink;
                    GetBaiduOwnFileDlink(targetPath, bduss, stoken, out fileName, out size, out dlink);
                    result.FileName = fileName;
                    result.Size = size;
                    result.Dlink = dlink;
                }
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
            }
            return result;
        }

        private static List<string> SplitBaiduTargetPaths(string targetText)
        {
            var paths = new List<string>();
            if (string.IsNullOrEmpty(targetText)) return paths;
            string[] parts = Regex.Split(targetText, @"(?i)<br\s*/?>|\r?\n|\r");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string part in parts)
            {
                string path = NormalizeBaiduTargetPath(part);
                if (path.Length == 0) continue;
                if (seen.Add(path)) paths.Add(path);
            }
            return paths;
        }

        private static string NormalizeBaiduTargetPath(string value)
        {
            string path = (value ?? "").Trim().Replace('\\', '/');
            if (path.Length == 0) return "";
            if (!path.StartsWith("/")) path = "/" + path;
            if (path.Length > 1) path = path.TrimEnd('/');
            return path.Length == 1 ? "" : path;
        }

        private static void ResolveBaiduTargetPaths(BaiduResolveResult result, List<string> targetPaths, string bduss, string stoken, string bdstoken)
        {
            var items = new List<BaiduFolderItem>();
            var seenRemote = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string targetPath in targetPaths)
            {
                Dictionary<string, object> info;
                string infoError;
                bool found = TryGetBaiduTargetInfo(targetPath, bduss, stoken, bdstoken, out info, out infoError);
                if (found && BIsTrue(info, "isdir"))
                {
                    string folderName = BText(info, "server_filename");
                    if (string.IsNullOrEmpty(folderName)) folderName = targetPath.Substring(targetPath.LastIndexOf('/') + 1);
                    var folderItems = ListBaiduFolderItems(targetPath, bduss, stoken, bdstoken);
                    foreach (BaiduFolderItem source in folderItems)
                    {
                        var item = new BaiduFolderItem();
                        item.Name = source.Name;
                        item.RemotePath = source.RemotePath;
                        item.RelativePath = folderName + "/" + source.RelativePath;
                        item.Size = source.Size;
                        if (seenRemote.Add(item.RemotePath)) items.Add(item);
                    }
                    continue;
                }
                string name = found ? BText(info, "server_filename") : "";
                if (string.IsNullOrEmpty(name)) name = targetPath.Substring(targetPath.LastIndexOf('/') + 1);
                var fileItem = new BaiduFolderItem();
                fileItem.Name = name;
                fileItem.RemotePath = targetPath;
                fileItem.RelativePath = name;
                fileItem.Size = found ? BLong(info, "size", 0) : 0;
                if (seenRemote.Add(fileItem.RemotePath)) items.Add(fileItem);
            }
            if (items.Count == 0) throw new InvalidOperationException("转换结果里没有可下载的文件。");
            items.Sort(delegate(BaiduFolderItem a, BaiduFolderItem b)
            {
                return string.Compare(a.RelativePath, b.RelativePath, StringComparison.OrdinalIgnoreCase);
            });
            result.IsBatch = true;
            result.FolderItems = items;
            result.FileName = items.Count + " 个文件";
            long totalSize = 0;
            foreach (BaiduFolderItem item in items) totalSize += item.Size;
            result.Size = totalSize;
        }

        public static DownloadPlan CreateBaiduPlan(BaiduResolveResult resolved, string folder, string bduss, string stoken)
        {
            if (resolved == null) throw new InvalidOperationException("缺少百度下载信息。");
            if (resolved.IsBatch) return CreateBaiduBatchPlan(resolved, folder, bduss, stoken);
            if (resolved.IsFolder) return CreateBaiduFolderPlan(resolved, folder, bduss, stoken);
            if (string.IsNullOrEmpty(resolved.Dlink)) throw new InvalidOperationException("缺少百度下载地址。");
            var plan = new DownloadPlan();
            plan.Url = BaiduPanBase + "/";
            plan.Folder = folder;
            plan.OutputPath = UniquePath(Path.Combine(folder, SafeBaiduFileName(resolved.FileName, "baidu_file")));
            plan.IsDirect = true;
            plan.IsBaidu = true;
            plan.CustomCurl = true;
            plan.MaxAttempts = 1;
            // Keep the cookie out of the process command line: curl reads the config from stdin.
            string config = "cookie = \"BDUSS=" + bduss + "; STOKEN=" + stoken + "\"\n";
            plan.CustomCurlStdin = config;
            plan.CustomCurlArguments = "-L -# -K - -A " + Quote(BaiduPanUserAgent)
                + " -e " + Quote("https://pan.baidu.com/")
                + " -o " + Quote(plan.OutputPath)
                + " " + Quote(resolved.Dlink);
            plan.LogNote = "百度网盘：" + resolved.FileName + "（已用转换卡转存到我的网盘）";
            plan.DisplayTitle = resolved.FileName;
            plan.DisplaySubtitle = "百度网盘 · 从我的网盘下载";
            return plan;
        }

        private static DownloadPlan CreateBaiduFolderPlan(BaiduResolveResult resolved, string folder, string bduss, string stoken)
        {
            if (resolved.FolderItems == null || resolved.FolderItems.Count == 0) throw new InvalidOperationException("百度网盘文件夹里没有文件。");
            string localName = SafeBaiduFileName(resolved.FileName, "baidu_folder");
            string localFolder = UniqueDirectory(Path.Combine(folder, localName));
            Directory.CreateDirectory(localFolder);
            var plan = new DownloadPlan();
            plan.Url = BaiduPanBase + "/";
            plan.Folder = folder;
            plan.OutputPath = localFolder;
            plan.IsBaidu = true;
            plan.IsBaiduFolder = true;
            plan.IsDirect = true;
            plan.CustomCurl = true;
            plan.MaxAttempts = 1;
            plan.CustomCurlStdin = "cookie = \"BDUSS=" + bduss + "; STOKEN=" + stoken + "\"\n";
            plan.BaiduBduss = bduss;
            plan.BaiduStoken = stoken;
            plan.BaiduBdstoken = resolved.Bdstoken;
            plan.LocalFolder = localFolder;
            plan.DisplayTitle = string.IsNullOrEmpty(resolved.FileName) ? localName : resolved.FileName;
            plan.DisplaySubtitle = "百度网盘 · 文件夹 · " + resolved.FolderItems.Count + " 个文件";
            plan.LogNote = "百度网盘：" + plan.DisplayTitle + "（文件夹，" + resolved.FolderItems.Count + " 个文件）";
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var items = new List<BaiduFolderItem>();
            foreach (BaiduFolderItem source in resolved.FolderItems)
            {
                var item = new BaiduFolderItem();
                item.Name = source.Name;
                item.RemotePath = source.RemotePath;
                item.RelativePath = source.RelativePath;
                item.Size = source.Size;
                string relative = SafeBaiduRelativePath(source.RelativePath);
                if (relative.Length == 0) relative = SafeBaiduFileName(source.Name, "file");
                string output = Path.Combine(localFolder, relative.Replace('/', Path.DirectorySeparatorChar));
                item.OutputPath = UniqueLocalOutputPath(output, used);
                items.Add(item);
            }
            plan.BaiduFolderItems = items;
            return plan;
        }

        private static DownloadPlan CreateBaiduBatchPlan(BaiduResolveResult resolved, string folder, string bduss, string stoken)
        {
            if (resolved.FolderItems == null || resolved.FolderItems.Count == 0) throw new InvalidOperationException("转换结果里没有可下载的文件。");
            var plan = new DownloadPlan();
            plan.Url = BaiduPanBase + "/";
            plan.Folder = folder;
            plan.OutputPath = folder;
            plan.IsBaidu = true;
            plan.IsBaiduFolder = true;
            plan.IsBaiduBatch = true;
            plan.IsDirect = true;
            plan.CustomCurl = true;
            plan.MaxAttempts = 1;
            plan.CustomCurlStdin = "cookie = \"BDUSS=" + bduss + "; STOKEN=" + stoken + "\"\n";
            plan.BaiduBduss = bduss;
            plan.BaiduStoken = stoken;
            plan.BaiduBdstoken = resolved.Bdstoken;
            plan.LocalFolder = folder;
            plan.DisplayTitle = "百度网盘 · " + resolved.FolderItems.Count + " 个文件";
            plan.DisplaySubtitle = "百度网盘 · " + resolved.FolderItems.Count + " 个文件";
            plan.LogNote = "百度网盘：" + resolved.FolderItems.Count + " 个文件（已用转换卡转存到我的网盘）";
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var items = new List<BaiduFolderItem>();
            foreach (BaiduFolderItem source in resolved.FolderItems)
            {
                var item = new BaiduFolderItem();
                item.Name = source.Name;
                item.RemotePath = source.RemotePath;
                item.RelativePath = source.RelativePath;
                item.Size = source.Size;
                string relative = SafeBaiduRelativePath(source.RelativePath);
                if (relative.Length == 0) relative = SafeBaiduFileName(source.Name, "file");
                string output = Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar));
                item.OutputPath = UniqueLocalOutputPath(output, used);
                items.Add(item);
            }
            plan.BaiduFolderItems = items;
            return plan;
        }

        private static string UniqueDirectory(string path)
        {
            if (!Directory.Exists(path) && !File.Exists(path)) return path;
            string parent = Path.GetDirectoryName(path);
            string name = Path.GetFileName(path);
            for (int i = 1; i < 1000; i++)
            {
                string candidate = Path.Combine(parent, name + " (" + i + ")");
                if (!Directory.Exists(candidate) && !File.Exists(candidate)) return candidate;
            }
            throw new IOException("同名文件夹太多，无法自动命名：" + path);
        }

        private static string SafeBaiduRelativePath(string relativePath)
        {
            string value = (relativePath ?? "").Replace('\\', '/');
            string[] parts = value.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            var sb = new StringBuilder();
            foreach (string part in parts)
            {
                if (part == "." || part == "..") continue;
                string safe = SafeBaiduFileName(part, "file");
                if (string.IsNullOrEmpty(safe)) continue;
                if (sb.Length > 0) sb.Append('/');
                sb.Append(safe);
            }
            return sb.ToString();
        }

        private static string UniqueLocalOutputPath(string path, HashSet<string> used)
        {
            if (!File.Exists(path) && !used.Contains(path)) { used.Add(path); return path; }
            string dir = Path.GetDirectoryName(path);
            string name = Path.GetFileNameWithoutExtension(path);
            string ext = Path.GetExtension(path);
            for (int i = 1; i < 1000; i++)
            {
                string candidate = Path.Combine(dir, name + " (" + i + ")" + ext);
                if (!File.Exists(candidate) && !used.Contains(candidate)) { used.Add(candidate); return candidate; }
            }
            throw new IOException("同名文件太多，无法自动命名：" + path);
        }

        private static bool TryGetBaiduTargetInfo(string targetPath, string bduss, string stoken, string bdstoken, out Dictionary<string, object> item, out string error)
        {
            item = null;
            error = null;
            string path = (targetPath ?? "").Trim().Replace('\\', '/');
            if (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || path.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                error = "转换服务返回的不是网盘路径。";
                return false;
            }
            if (!path.StartsWith("/")) path = "/" + path;
            if (path.Length > 1) path = path.TrimEnd('/');
            if (path.Length == 0 || path == "/")
            {
                error = "转换结果是网盘根目录。";
                return false;
            }
            string decoded = path;
            try { decoded = Uri.UnescapeDataString(path); } catch { }
            string[] candidates = decoded != path ? new[] { path, decoded } : new[] { path };
            string lastError = null;
            foreach (string candidate in candidates)
            {
                try
                {
                    string targetJson = new JavaScriptSerializer().Serialize(new[] { candidate });
                    string url = BaiduPanApiUrl("/api/filemetas?target=" + Uri.EscapeDataString(targetJson) + "&dlink=1", bdstoken);
                    string body = BaiduApiGet(url, bduss, stoken);
                    Dictionary<string, object> dict = JsonDict(body);
                    int errno = BInt(dict, "errno", -1);
                    if (errno != 0)
                    {
                        lastError = "读取你的百度网盘失败（errno " + errno + "）：" + BText(dict, "errmsg");
                        continue;
                    }
                    Dictionary<string, object> found = FirstInfoItem(dict);
                    if (found != null) { item = found; return true; }
                    lastError = "在你的百度网盘里没有找到转换后的文件：" + path + "。请确认转换卡绑定的百度账号和这里登录的 Cookie 是同一个账号。";
                }
                catch (Exception ex)
                {
                    lastError = ex.Message;
                }
            }
            error = string.IsNullOrEmpty(lastError) ? "读取你的百度网盘失败。" : lastError;
            return false;
        }

        private static List<BaiduFolderItem> ListBaiduFolderItems(string rootPath, string bduss, string stoken, string bdstoken)
        {
            var result = new List<BaiduFolderItem>();
            string root = (rootPath ?? "").Trim().Replace('\\', '/');
            if (!root.StartsWith("/")) root = "/" + root;
            if (root.Length > 1) root = root.TrimEnd('/');
            var pending = new Queue<KeyValuePair<string, string>>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            pending.Enqueue(new KeyValuePair<string, string>(root, ""));
            while (pending.Count > 0)
            {
                KeyValuePair<string, string> current = pending.Dequeue();
                if (!seen.Add(current.Key)) continue;
                for (int page = 1; page <= 1000; page++)
                {
                    string url = BaiduPanApiUrl("/api/list?dir=" + Uri.EscapeDataString(current.Key)
                        + "&order=name&num=200&page=" + page.ToString(CultureInfo.InvariantCulture), bdstoken);
                    string body = BaiduApiGet(url, bduss, stoken);
                    Dictionary<string, object> dict = JsonDict(body);
                    int errno = BInt(dict, "errno", -1);
                    if (errno != 0) throw new InvalidOperationException("读取你的百度网盘文件夹失败（errno " + errno + "）：" + BText(dict, "errmsg"));
                    object[] list = BArray(dict, "list");
                    if (list == null || list.Length == 0) break;
                    foreach (object entry in list)
                    {
                        var info = entry as Dictionary<string, object>;
                        if (info == null) continue;
                        string name = BText(info, "server_filename");
                        if (string.IsNullOrEmpty(name) || name == "." || name == "..") continue;
                        string remote = BText(info, "path");
                        if (string.IsNullOrEmpty(remote)) remote = current.Key.TrimEnd('/') + "/" + name;
                        string relative = current.Value.Length > 0 ? current.Value + "/" + name : name;
                        if (BIsTrue(info, "isdir"))
                        {
                            pending.Enqueue(new KeyValuePair<string, string>(remote, relative));
                        }
                        else
                        {
                            var item = new BaiduFolderItem();
                            item.Name = name;
                            item.RelativePath = relative;
                            item.RemotePath = remote;
                            item.Size = BLong(info, "size", 0);
                            result.Add(item);
                        }
                    }
                    if (list.Length < 200) break;
                }
            }
            result.Sort(delegate(BaiduFolderItem a, BaiduFolderItem b)
            {
                return string.Compare(a.RelativePath, b.RelativePath, StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }

        public static string GetBaiduFolderFileDlink(string targetPath, string bduss, string stoken, string bdstoken, out string error)
        {
            error = null;
            try
            {
                if (string.IsNullOrEmpty(bduss) || string.IsNullOrEmpty(stoken)) throw new InvalidOperationException("未登录百度网盘，无法获取下载地址。");
                string token = bdstoken;
                if (string.IsNullOrEmpty(token)) token = GetBdstoken(bduss, stoken);
                Dictionary<string, object> info;
                string infoError;
                if (TryGetBaiduTargetInfo(targetPath, bduss, stoken, token, out info, out infoError))
                {
                    if (BIsTrue(info, "isdir")) throw new InvalidOperationException("文件夹本身没有下载地址。");
                    string dlink = BText(info, "dlink");
                    if (!string.IsNullOrEmpty(dlink)) return EnsureSecureDlink(dlink);
                }
                string path = (targetPath ?? "").Trim().Replace('\\', '/');
                if (!path.StartsWith("/")) path = "/" + path;
                if (path.Length > 1) path = path.TrimEnd('/');
                string decoded = path;
                try { decoded = Uri.UnescapeDataString(path); } catch { }
                string[] candidates = decoded != path ? new[] { decoded, path } : new[] { path };
                string lastError = infoError;
                foreach (string candidate in candidates)
                {
                    try
                    {
                        string fileName;
                        long size;
                        string dlink;
                        TryGetDlinkByParentList(candidate, bduss, stoken, token, out fileName, out size, out dlink);
                        if (!string.IsNullOrEmpty(dlink)) return dlink;
                    }
                    catch (Exception ex)
                    {
                        lastError = ex.Message;
                    }
                }
                error = string.IsNullOrEmpty(lastError) ? "百度网盘没有返回下载地址。" : lastError;
                return null;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }

        public static string BuildBaiduFolderCurlArguments(string outputPath, string dlink)
        {
            return "-L -# --fail --show-error -K - -A " + Quote(BaiduPanUserAgent)
                + " -e " + Quote("https://pan.baidu.com/")
                + " -o " + Quote(outputPath)
                + " " + Quote(dlink);
        }

        public static bool DeleteBaiduOwnFile(string targetPath, string bduss, string stoken, out string error)
        {
            error = null;
            try
            {
                if (string.IsNullOrEmpty(bduss) || string.IsNullOrEmpty(stoken)) throw new InvalidOperationException("未登录百度网盘，无法删除网盘文件。");
                string path = (targetPath ?? "").Trim().Replace('\\', '/');
                if (string.IsNullOrEmpty(path)) throw new InvalidOperationException("没有要删除的网盘文件路径。");
                if (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || path.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("删除路径无效。");
                if (!path.StartsWith("/")) path = "/" + path;
                if (path.Length > 1) path = path.TrimEnd('/');
                if (path == "/") throw new InvalidOperationException("不能删除网盘根目录。");
                string bdstoken = GetBdstoken(bduss, stoken);
                if (string.IsNullOrEmpty(bdstoken)) throw new InvalidOperationException("无法获取百度网盘写权限（bdstoken）；请在设置里重新扫码登录。");
                string decoded = path;
                try { decoded = Uri.UnescapeDataString(path); } catch { }
                string[] candidates = decoded != path ? new[] { path, decoded } : new[] { path };
                string lastError = null;
                string cookie = "BDUSS=" + bduss + "; STOKEN=" + stoken;
                string url = BaiduPanBase + "/api/filemanager?async=2&onnest=fail&opera=delete&bdstoken=" + Uri.EscapeDataString(bdstoken)
                    + "&newVerify=1&clienttype=0&app_id=250528&web=1&channel=chunlei";
                foreach (string candidate in candidates)
                {
                    string fileList = new JavaScriptSerializer().Serialize(new[] { candidate });
                    string body = "filelist=" + Uri.EscapeDataString(fileList);
                    string response = HttpRequestText(url, "POST", body, "application/x-www-form-urlencoded",
                        cookie, BaiduPanUserAgent, "https://pan.baidu.com/", 30000);
                    Dictionary<string, object> dict = JsonDict(response);
                    int errno = BInt(dict, "errno", -1);
                    if (dict != null && errno == 0) return true;
                    if (errno == -6)
                    {
                        lastError = "删除网盘文件失败：百度登录状态已失效，请在设置里重新登录后再试。";
                        break;
                    }
                    if (errno == 132)
                    {
                        lastError = "删除网盘文件失败：百度要求安全验证（errno 132），请先在浏览器或百度网盘 App 完成验证后再试。";
                        break;
                    }
                    string message = BText(dict, "errmsg");
                    if (string.IsNullOrEmpty(message)) message = BText(dict, "msg");
                    lastError = "删除网盘文件失败（errno " + errno + "）：" + (string.IsNullOrEmpty(message) ? "接口没有返回原因" : message);
                }
                error = string.IsNullOrEmpty(lastError) ? "删除网盘文件失败。" : lastError;
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static CookieContainer GetBaiduQrCookies()
        {
            lock (BaiduQrCookieLock)
            {
                if (baiduQrCookies == null) baiduQrCookies = new CookieContainer();
                return baiduQrCookies;
            }
        }

        private static void ResetBaiduQrCookies(CookieContainer cookies)
        {
            lock (BaiduQrCookieLock) { baiduQrCookies = cookies; }
        }

        private static List<string> GetBaiduCookieValues(CookieContainer cookies, string name)
        {
            var ordered = new List<KeyValuePair<int, string>>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (cookies != null)
            {
                string[] urls = { "https://pan.baidu.com/", "https://passport.baidu.com/", "https://www.baidu.com/" };
                foreach (string url in urls)
                {
                    CookieCollection found;
                    try { found = cookies.GetCookies(new Uri(url)); } catch { continue; }
                    foreach (Cookie cookie in found)
                    {
                        if (!string.Equals(cookie.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                        if (string.IsNullOrEmpty(cookie.Value) || !seen.Add(cookie.Value)) continue;
                        string domain = (cookie.Domain ?? "").ToLowerInvariant();
                        int score = 3;
                        if (domain == "pan.baidu.com" || domain.EndsWith(".pan.baidu.com")) score = 0;
                        else if (domain == "baidu.com" || domain == ".baidu.com") score = 1;
                        else if (domain == "passport.baidu.com" || domain.EndsWith(".passport.baidu.com")) score = 2;
                        ordered.Add(new KeyValuePair<int, string>(score, cookie.Value));
                    }
                }
            }
            ordered.Sort(delegate(KeyValuePair<int, string> a, KeyValuePair<int, string> b) { return a.Key.CompareTo(b.Key); });
            var values = new List<string>();
            foreach (KeyValuePair<int, string> item in ordered) values.Add(item.Value);
            return values;
        }

        private static void AddUnique(List<string> values, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            if (!values.Contains(value)) values.Add(value);
        }

        public static BaiduQrCodeInfo RequestBaiduQrLogin()
        {
            var info = new BaiduQrCodeInfo();
            try
            {
                CookieContainer cookies = new CookieContainer();
                ResetBaiduQrCookies(cookies);
                string body = HttpRequestText(BaiduPassportBase + "/v2/api/getqrcode?lp=pc&tpl=netdisk", "GET", null, null, null, BaiduBrowserUserAgent, "https://pan.baidu.com/", 30000, cookies);
                Dictionary<string, object> dict = JsonDictLoose(body);
                if (dict == null) throw new InvalidOperationException("百度登录服务返回了无法识别的内容。");
                int errno = BInt(dict, "errno", -1);
                if (errno != 0)
                {
                    string msg = BText(dict, "msg");
                    throw new InvalidOperationException(string.IsNullOrEmpty(msg) ? "获取百度登录二维码失败（errno " + errno + "）。" : msg);
                }
                string sign = BText(dict, "sign");
                string imgurl = BText(dict, "imgurl");
                if (string.IsNullOrEmpty(sign) || string.IsNullOrEmpty(imgurl)) throw new InvalidOperationException("百度登录服务没有返回二维码。");
                if (imgurl.StartsWith("//", StringComparison.Ordinal)) imgurl = "https:" + imgurl;
                else if (!imgurl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !imgurl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) imgurl = "https://" + imgurl;
                info.Sign = sign;
                info.ImageUrl = imgurl;
            }
            catch (Exception ex)
            {
                info.Error = ex.Message;
            }
            return info;
        }

        public static byte[] DownloadBaiduQrImage(string url)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "GET";
            request.UserAgent = BaiduBrowserUserAgent;
            request.Referer = "https://pan.baidu.com/";
            request.Accept = "image/png,image/*;q=0.8,*/*;q=0.5";
            request.Timeout = 30000;
            request.ReadWriteTimeout = 30000;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            try { request.ServicePoint.Expect100Continue = false; } catch { }
            try
            {
                using (WebResponse response = request.GetResponse())
                using (Stream stream = response.GetResponseStream())
                using (var memory = new MemoryStream())
                {
                    stream.CopyTo(memory);
                    return memory.ToArray();
                }
            }
            catch (WebException ex)
            {
                throw new InvalidOperationException("下载百度登录二维码失败：" + ex.Message);
            }
        }

        public static BaiduQrPollInfo PollBaiduQrLogin(string sign)
        {
            var result = new BaiduQrPollInfo();
            try
            {
                long ms = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
                string url = BaiduPassportBase + "/channel/unicast?channel_id=" + Uri.EscapeDataString(sign)
                    + "&callback=mygo&tpl=netdisk&apiver=v3&tt=" + ms.ToString(CultureInfo.InvariantCulture);
                string body = HttpRequestText(url, "GET", null, null, null, BaiduBrowserUserAgent, "https://pan.baidu.com/", 30000, GetBaiduQrCookies());
                Dictionary<string, object> dict = JsonDictLoose(body);
                if (dict == null || BInt(dict, "errno", -1) != 0) return result;
                object channelObj;
                if (!dict.TryGetValue("channel_v", out channelObj) || channelObj == null) return result;
                Dictionary<string, object> channel = channelObj as Dictionary<string, object>;
                if (channel == null)
                {
                    string text = channelObj as string;
                    if (!string.IsNullOrEmpty(text)) channel = JsonDictLoose(text);
                }
                if (channel == null) return result;
                string token = BText(channel, "v");
                if (!string.IsNullOrEmpty(token))
                {
                    result.Token = token;
                    return result;
                }
                int status = BInt(channel, "status", -1);
                if (status == 1 || status == 2) result.Scanned = true;
            }
            catch { }
            return result;
        }

        public static BaiduLoginResult CompleteBaiduQrLogin(string token)
        {
            var result = new BaiduLoginResult();
            try
            {
                CookieContainer cookies = GetBaiduQrCookies();
                string url = BaiduPassportBase + "/v3/login/main/qrbdusslogin?bduss=" + Uri.EscapeDataString(token)
                    + "&u=" + Uri.EscapeDataString("https://pan.baidu.com/disk/home");
                string body = HttpRequestText(url, "GET", null, null, null, BaiduBrowserUserAgent, "https://pan.baidu.com/", 60000, cookies);
                Dictionary<string, object> dict = JsonDictLoose(body);
                string bduss = null;
                string stoken = null;
                string message = null;
                if (dict != null)
                {
                    object dataObj;
                    Dictionary<string, object> data = null;
                    if (dict.TryGetValue("data", out dataObj)) data = dataObj as Dictionary<string, object>;
                    Dictionary<string, object> session = null;
                    if (data != null)
                    {
                        object sessionObj;
                        if (data.TryGetValue("session", out sessionObj)) session = sessionObj as Dictionary<string, object>;
                    }
                    if (session != null)
                    {
                        bduss = BText(session, "bduss");
                        stoken = BText(session, "stoken");
                        string list = BText(session, "stokenList");
                        if (!string.IsNullOrEmpty(list))
                        {
                            list = WebUtility.HtmlDecode(list.Replace("\\&", "&"));
                            Match match = Regex.Match(list, @"netdisk#([^""'&\\]+)");
                            if (match.Success) stoken = match.Groups[1].Value;
                        }
                    }
                    object errObj;
                    if (dict.TryGetValue("errInfo", out errObj))
                    {
                        var err = errObj as Dictionary<string, object>;
                        if (err != null) message = BText(err, "msg");
                    }
                    if (string.IsNullOrEmpty(message)) message = BText(dict, "message");
                }
                if (string.IsNullOrEmpty(bduss))
                {
                    Match m = Regex.Match(body ?? "", "\"bduss\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);
                    if (m.Success) bduss = WebUtility.HtmlDecode(m.Groups[1].Value);
                }
                if (string.IsNullOrEmpty(stoken))
                {
                    Match m = Regex.Match(body ?? "", "\"stoken\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);
                    if (m.Success) stoken = WebUtility.HtmlDecode(m.Groups[1].Value);
                }
                if (string.IsNullOrEmpty(stoken))
                {
                    Match m = Regex.Match(WebUtility.HtmlDecode(body ?? ""), @"netdisk#([^""'&\\]+)");
                    if (m.Success) stoken = m.Groups[1].Value;
                }
                if (!string.IsNullOrEmpty(bduss)) bduss = WebUtility.HtmlDecode(bduss);
                if (!string.IsNullOrEmpty(stoken)) stoken = WebUtility.HtmlDecode(stoken);
                if (string.IsNullOrEmpty(bduss))
                {
                    result.Error = string.IsNullOrEmpty(message) ? "百度登录未完成，请重试。" : message;
                    return result;
                }
                if (string.IsNullOrEmpty(stoken))
                {
                    result.Error = "登录完成，但没有获取到百度网盘 STOKEN，请重试。";
                    return result;
                }
                // The drive's STOKEN is issued for the pan.baidu.com session when the
                // drive page is visited. The passport-domain STOKEN can read some APIs
                // (list/filemetas) but gettemplatevariable in /api/gettemplatevariable
                // returns errno -6, so prefer the cookie set by the pan session.
                try
                {
                    HttpRequestText(BaiduPanBase + "/disk/home", "GET", null, null, null, BaiduBrowserUserAgent, "https://pan.baidu.com/", 30000, cookies);
                }
                catch { }
                List<string> bdussValues = GetBaiduCookieValues(cookies, "BDUSS");
                List<string> stokenValues = GetBaiduCookieValues(cookies, "STOKEN");
                AddUnique(bdussValues, bduss);
                AddUnique(stokenValues, stoken);
                string chosenBduss = null;
                string chosenStoken = null;
                bool writeReady = false;
                foreach (string candidateBduss in bdussValues)
                {
                    if (string.IsNullOrEmpty(candidateBduss)) continue;
                    foreach (string candidateStoken in stokenValues)
                    {
                        if (string.IsNullOrEmpty(candidateStoken)) continue;
                        try
                        {
                            if (!string.IsNullOrEmpty(GetBdstoken(candidateBduss, candidateStoken)))
                            {
                                chosenBduss = candidateBduss;
                                chosenStoken = candidateStoken;
                                writeReady = true;
                                break;
                            }
                        }
                        catch { }
                    }
                    if (writeReady) break;
                }
                if (!writeReady)
                {
                    if (bdussValues.Count > 0) chosenBduss = bdussValues[0];
                    if (stokenValues.Count > 0) chosenStoken = stokenValues[0];
                    if (string.IsNullOrEmpty(chosenBduss))
                    {
                        result.Error = string.IsNullOrEmpty(message) ? "百度登录未完成，请重试。" : message;
                        return result;
                    }
                    if (string.IsNullOrEmpty(chosenStoken))
                    {
                        result.Error = "登录完成，但没有获取到百度网盘 STOKEN，请重试。";
                        return result;
                    }
                }
                result.Bduss = chosenBduss;
                result.Stoken = chosenStoken;
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
            }
            return result;
        }

        private static Dictionary<string, object> JsonDictLoose(string body)
        {
            if (string.IsNullOrEmpty(body)) return null;
            int start = body.IndexOf('{');
            int end = body.LastIndexOf('}');
            if (start < 0 || end <= start) return null;
            string json = body.Substring(start, end - start + 1);
            Dictionary<string, object> dict = JsonDict(json);
            if (dict != null) return dict;
            // Passport sometimes returns JavaScript object literals with single-quoted
            // keys/values and trailing commas.
            json = Regex.Replace(json, @"'([^']+)'(\s*:)", "\"$1\"$2");
            json = Regex.Replace(json, @":\s*'([^']*)'", ":\"$1\"");
            json = Regex.Replace(json, @",\s*([}\]])", "$1");
            return JsonDict(json);
        }

        private static string ConvertBaiduShare(string rawText, string card, string converterBase)
        {
            string baseUrl = NormalizeBaiduConverterBase(converterBase);
            if (baseUrl.Length == 0) throw new InvalidOperationException("未填写转换卡服务器地址（⋯ → 设置… → 百度网盘）。");
            var payload = new Dictionary<string, object>();
            payload["link"] = rawText;
            payload["card"] = card;
            string json = new JavaScriptSerializer().Serialize(payload);
            string body = HttpRequestText(baseUrl + "/api/convertUrl", "POST", json, "application/json",
                null, BaiduBrowserUserAgent, baseUrl + "/convert", 600000);
            Dictionary<string, object> dict = JsonDict(body);
            if (dict == null) throw new InvalidOperationException("转换服务返回了无法识别的内容。");
            int err = BInt(dict, "error", -1);
            string msg = BText(dict, "msg");
            if (err != 0) throw new InvalidOperationException(string.IsNullOrEmpty(msg) ? "转换失败（error " + err + "）。" : msg);
            string target = BText(dict, "targetPath");
            if (string.IsNullOrEmpty(target)) throw new InvalidOperationException("转换完成但没有返回网盘路径。");
            return target;
        }

        private static void GetBaiduOwnFileDlink(string targetPath, string bduss, string stoken, out string fileName, out long size, out string dlink)
        {
            fileName = null;
            size = 0;
            dlink = null;
            string path = (targetPath ?? "").Trim().Replace('\\', '/');
            if (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || path.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("转换服务返回的不是网盘路径。");
            if (!path.StartsWith("/")) path = "/" + path;
            if (path.Length > 1) path = path.TrimEnd('/');
            if (path.Length == 0 || path == "/") throw new InvalidOperationException("转换结果是网盘根目录，无法确定要下载的文件。");

            string cookie = "BDUSS=" + bduss + "; STOKEN=" + stoken;
            string bdstoken = null;
            try { bdstoken = GetBdstoken(bduss, stoken); } catch { }
            string decoded = path;
            try { decoded = Uri.UnescapeDataString(path); } catch { }

            string lastError = null;
            string[] candidates = decoded != path ? new[] { path, decoded } : new[] { path };
            foreach (string candidate in candidates)
            {
                try
                {
                    fileName = null; size = 0; dlink = null;
                    TryGetDlinkByTarget(candidate, bduss, stoken, bdstoken, out fileName, out size, out dlink);
                    if (!string.IsNullOrEmpty(dlink))
                    {
                        break;
                    }
                    lastError = "接口没有返回下载地址。";
                }
                catch (Exception ex)
                {
                    lastError = ex.Message;
                }
                if (!string.IsNullOrEmpty(dlink)) break;
            }
            if (!string.IsNullOrEmpty(dlink))
            {
                if (fileName == null) fileName = path.Substring(path.LastIndexOf('/') + 1);
                return;
            }

            // Fallback for endpoints that no longer honour target+dlink: list the parent
            // folder and look up the file's fs_id.
            try
            {
                fileName = null; size = 0; dlink = null;
                TryGetDlinkByParentList(decoded, bduss, stoken, bdstoken, out fileName, out size, out dlink);
                if (!string.IsNullOrEmpty(dlink)) return;
            }
            catch (Exception ex)
            {
                lastError = ex.Message;
            }
            throw new InvalidOperationException(string.IsNullOrEmpty(lastError) ? "在你的百度网盘里没有找到转换后的文件。" : lastError);
        }

        private static void TryGetDlinkByTarget(string path, string bduss, string stoken, string bdstoken, out string fileName, out long size, out string dlink)
        {
            fileName = null;
            size = 0;
            dlink = null;
            string targetJson = new JavaScriptSerializer().Serialize(new[] { path });
            string url = BaiduPanApiUrl("/api/filemetas?target=" + Uri.EscapeDataString(targetJson) + "&dlink=1", bdstoken);
            string body = BaiduApiGet(url, bduss, stoken);
            Dictionary<string, object> dict = JsonDict(body);
            int errno = BInt(dict, "errno", -1);
            if (errno != 0)
            {
                throw new InvalidOperationException("读取你的百度网盘失败（errno " + errno + "）：" + BText(dict, "errmsg"));
            }
            Dictionary<string, object> item = FirstInfoItem(dict);
            if (item == null) throw new InvalidOperationException("在你的百度网盘里没有找到转换后的文件：" + path + "。请确认转换卡绑定的百度账号和这里登录的 Cookie 是同一个账号。");
            if (BIsTrue(item, "isdir")) throw new InvalidOperationException("转换结果是文件夹「" + path.Substring(path.LastIndexOf('/') + 1) + "」；读取文件夹列表失败，请重试。");
            fileName = BText(item, "server_filename");
            if (string.IsNullOrEmpty(fileName)) fileName = path.Substring(path.LastIndexOf('/') + 1);
            size = BLong(item, "size", 0);
            dlink = BText(item, "dlink");
            if (string.IsNullOrEmpty(dlink))
            {
                throw new InvalidOperationException("百度网盘没有返回下载地址（可能登录态已失效，或该文件受限）。");
            }
            dlink = EnsureSecureDlink(dlink);
        }

        private static void TryGetDlinkByParentList(string path, string bduss, string stoken, string bdstoken, out string fileName, out long size, out string dlink)
        {
            fileName = null;
            size = 0;
            dlink = null;
            int slash = path.LastIndexOf('/');
            string parent = slash <= 0 ? "/" : path.Substring(0, slash);
            string name = path.Substring(slash + 1);
            if (name.Length == 0) throw new InvalidOperationException("转换结果是文件夹，无法确定要下载的文件夹。");
            string fsids = null;
            bool isDir = false;
            long fileSize = 0;
            string realName = null;
            for (int page = 1; page <= 50; page++)
            {
                string url = BaiduPanApiUrl("/api/list?dir=" + Uri.EscapeDataString(parent) + "&order=name&num=200&page=" + page.ToString(CultureInfo.InvariantCulture), bdstoken);
                string body = BaiduApiGet(url, bduss, stoken);
                Dictionary<string, object> dict = JsonDict(body);
                int errno = BInt(dict, "errno", -1);
                if (errno != 0) throw new InvalidOperationException("读取你的百度网盘目录失败（errno " + errno + "）：" + BText(dict, "errmsg"));
                object[] list = BArray(dict, "list");
                if (list == null || list.Length == 0) break;
                foreach (object entry in list)
                {
                    var item = entry as Dictionary<string, object>;
                    if (item == null) continue;
                    string itemName = BText(item, "server_filename");
                    if (!string.Equals(itemName, name, StringComparison.Ordinal)) continue;
                    fsids = BText(item, "fs_id");
                    isDir = BIsTrue(item, "isdir");
                    fileSize = BLong(item, "size", 0);
                    realName = itemName;
                    break;
                }
                if (!string.IsNullOrEmpty(fsids)) break;
                if (list.Length < 200) break;
            }
            if (string.IsNullOrEmpty(fsids))
            {
                throw new InvalidOperationException("在你的百度网盘里没有找到转换后的文件：" + path + "。请确认转换卡绑定的百度账号和这里登录的 Cookie 是同一个账号。");
            }
            if (isDir) throw new InvalidOperationException("转换结果是文件夹「" + name + "」；读取文件夹列表失败，请重试。");
            string metaUrl = BaiduPanApiUrl("/api/filemetas?fsids=" + Uri.EscapeDataString("[" + fsids + "]") + "&dlink=1", bdstoken);
            string metaBody = BaiduApiGet(metaUrl, bduss, stoken);
            Dictionary<string, object> metaDict = JsonDict(metaBody);
            int metaErrno = BInt(metaDict, "errno", -1);
            if (metaErrno != 0)
            {
                throw new InvalidOperationException("读取文件信息失败（errno " + metaErrno + "）：" + BText(metaDict, "errmsg"));
            }
            Dictionary<string, object> meta = FirstInfoItem(metaDict);
            if (meta == null) throw new InvalidOperationException("百度网盘没有返回文件信息。");
            dlink = BText(meta, "dlink");
            if (string.IsNullOrEmpty(dlink)) throw new InvalidOperationException("百度网盘没有返回下载地址。");
            fileName = BText(meta, "server_filename");
            if (string.IsNullOrEmpty(fileName)) fileName = realName ?? name;
            size = BLong(meta, "size", fileSize);
            dlink = EnsureSecureDlink(dlink);
        }

        private static string GetBdstoken(string bduss, string stoken)
        {
            string common = "channel=chunlei&clienttype=0&web=1&app_id=250528";
            string[] urls =
            {
                BaiduPanBase + "/api/gettemplatevariable?fields=" + Uri.EscapeDataString("[\"bdstoken\",\"userID\",\"username\"]") + "&" + common,
                BaiduPanBase + "/api/gettemplatevariable?" + common
            };
            foreach (string url in urls)
            {
                try
                {
                    string body = BaiduApiGet(url, bduss, stoken);
                    Dictionary<string, object> dict = JsonDict(body);
                    if (dict == null || BInt(dict, "errno", -1) != 0) continue;
                    object resultObj;
                    if (dict.TryGetValue("result", out resultObj) && resultObj != null)
                    {
                        var result = resultObj as Dictionary<string, object>;
                        if (result != null)
                        {
                            string token = BText(result, "bdstoken");
                            if (!string.IsNullOrEmpty(token)) return token;
                        }
                        else
                        {
                            string token = resultObj as string;
                            if (!string.IsNullOrEmpty(token)) return token;
                        }
                    }
                    string top = BText(dict, "bdstoken");
                    if (!string.IsNullOrEmpty(top)) return top;
                }
                catch { }
            }
            return null;
        }

        private static string BaiduPanApiUrl(string pathAndQuery, string bdstoken)
        {
            string sep = pathAndQuery.IndexOf('?') >= 0 ? "&" : "?";
            string url = BaiduPanBase + pathAndQuery + sep + "channel=chunlei&clienttype=0&web=1&app_id=250528";
            if (!string.IsNullOrEmpty(bdstoken)) url += "&bdstoken=" + Uri.EscapeDataString(bdstoken);
            return url;
        }

        private static string BaiduApiGet(string url, string bduss, string stoken)
        {
            return HttpRequestText(url, "GET", null, null, "BDUSS=" + bduss + "; STOKEN=" + stoken,
                BaiduPanUserAgent, "https://pan.baidu.com/", 30000);
        }

        private static string HttpRequestText(string url, string method, string body, string contentType, string cookie, string userAgent, string referer, int timeoutMs, CookieContainer cookies = null)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = method;
            request.UserAgent = userAgent;
            request.Timeout = timeoutMs;
            request.ReadWriteTimeout = timeoutMs;
            request.Accept = "application/json, text/plain, */*";
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            if (!string.IsNullOrEmpty(referer)) request.Referer = referer;
            if (cookies != null) request.CookieContainer = cookies;
            else if (!string.IsNullOrEmpty(cookie)) request.Headers[HttpRequestHeader.Cookie] = cookie;
            if (!string.IsNullOrEmpty(contentType)) request.ContentType = contentType;
            try { request.ServicePoint.Expect100Continue = false; } catch { }
            if (string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase))
            {
                byte[] data = Encoding.UTF8.GetBytes(body ?? "");
                request.ContentLength = data.Length;
                using (Stream stream = request.GetRequestStream()) stream.Write(data, 0, data.Length);
            }
            try
            {
                using (WebResponse response = request.GetResponse())
                using (Stream stream = response.GetResponseStream())
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    return reader.ReadToEnd();
                }
            }
            catch (WebException ex)
            {
                string detail = null;
                try
                {
                    if (ex.Response != null)
                    {
                        using (Stream es = ex.Response.GetResponseStream())
                        using (var er = new StreamReader(es, Encoding.UTF8))
                        {
                            detail = er.ReadToEnd();
                        }
                    }
                }
                catch { }
                string message = "网络请求失败：" + ex.Message;
                if (!string.IsNullOrEmpty(detail)) message += " " + ShortenText(detail, 300);
                throw new InvalidOperationException(message);
            }
        }

        private static string ShortenText(string value, int limit)
        {
            if (string.IsNullOrEmpty(value)) return "";
            return value.Length <= limit ? value : value.Substring(0, limit) + "…";
        }

        private static Dictionary<string, object> JsonDict(string body)
        {
            try
            {
                var serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = int.MaxValue;
                return serializer.DeserializeObject(body ?? "") as Dictionary<string, object>;
            }
            catch
            {
                return null;
            }
        }

        private static Dictionary<string, object> FirstInfoItem(Dictionary<string, object> dict)
        {
            if (dict == null) return null;
            object infoObj;
            if (!dict.TryGetValue("info", out infoObj) || infoObj == null) return null;
            var infoDict = infoObj as Dictionary<string, object>;
            if (infoDict != null) return infoDict;
            var infoList = infoObj as object[];
            if (infoList == null || infoList.Length == 0) return null;
            return infoList[0] as Dictionary<string, object>;
        }

        private static object[] BArray(Dictionary<string, object> dict, string key)
        {
            if (dict == null) return null;
            object value;
            if (!dict.TryGetValue(key, out value) || value == null) return null;
            return value as object[];
        }

        private static string BText(Dictionary<string, object> dict, string key)
        {
            if (dict == null) return null;
            object value;
            if (!dict.TryGetValue(key, out value) || value == null) return null;
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        private static int BInt(Dictionary<string, object> dict, string key, int fallback)
        {
            if (dict == null) return fallback;
            object value;
            if (!dict.TryGetValue(key, out value) || value == null) return fallback;
            try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private static long BLong(Dictionary<string, object> dict, string key, long fallback)
        {
            if (dict == null) return fallback;
            object value;
            if (!dict.TryGetValue(key, out value) || value == null) return fallback;
            try { return Convert.ToInt64(value, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private static bool BIsTrue(Dictionary<string, object> dict, string key)
        {
            if (dict == null) return false;
            object value;
            if (!dict.TryGetValue(key, out value) || value == null) return false;
            try { return Convert.ToBoolean(value, CultureInfo.InvariantCulture); }
            catch { return false; }
        }

        private static string EnsureSecureDlink(string dlink)
        {
            if (string.IsNullOrEmpty(dlink)) return dlink;
            if (!dlink.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) return dlink;
            try
            {
                Uri uri = new Uri(dlink);
                string host = uri.Host;
                if (host.EndsWith("baidu.com", StringComparison.OrdinalIgnoreCase)
                    || host.EndsWith("baidupcs.com", StringComparison.OrdinalIgnoreCase)
                    || host.EndsWith("bcebos.com", StringComparison.OrdinalIgnoreCase))
                {
                    return "https://" + dlink.Substring(7);
                }
            }
            catch { }
            return dlink;
        }

        private static string SafeBaiduFileName(string name, string fallback)
        {
            string value = (name ?? "").Trim();
            var sb = new StringBuilder();
            foreach (char c in value)
            {
                bool invalid = c < 32 || Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0;
                sb.Append(invalid ? ' ' : c);
            }
            value = Regex.Replace(sb.ToString(), @"\s+", " ").Trim().TrimEnd('.', ' ');
            if (value.Length == 0) value = fallback ?? "baidu_file";
            string ext = Path.GetExtension(value);
            string stem = Path.GetFileNameWithoutExtension(value);
            if (string.IsNullOrEmpty(stem)) stem = fallback ?? "baidu_file";
            if (stem.Length > 80) stem = stem.Substring(0, 80).TrimEnd(' ', '.');
            if (ext.Length > 16) ext = ext.Substring(0, 16);
            value = stem + ext;
            string upper = Path.GetFileNameWithoutExtension(value).ToUpperInvariant();
            string[] reserved = { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };
            foreach (string r in reserved)
            {
                if (upper == r) { value = "_" + value; break; }
            }
            return value;
        }
    }
}
