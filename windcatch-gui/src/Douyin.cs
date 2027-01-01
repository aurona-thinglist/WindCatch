using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace WindCatch
{
    public class DouyinResult
    {
        public string Id;
        public string Title;
        public string MediaUrl;
        public string AlternativeMediaUrl;
        public bool IsImagePost;
        public List<string> ImageUrls;
        public List<string> ImageExtensions;
        public string Error;
    }

    public static partial class Engine
    {
        public const string DouyinMobileUserAgent = "Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1";
        private const string DouyinDesktopUserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

        static Engine()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; }
            catch { }
        }

        public static bool IsDouyinUrl(string url)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) return false;
            string host = uri.Host.ToLowerInvariant();
            return host == "douyin.com" || host.EndsWith(".douyin.com") || host == "iesdouyin.com" || host.EndsWith(".iesdouyin.com");
        }

        public static string TryGetDouyinId(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            Match m = Regex.Match(url, @"/(?:share/)?(?:video|note)/(\d{8,})", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value;
            m = Regex.Match(url, @"[?&](?:modal_id|aweme_id|vid)=(\d{8,})", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value;
            return null;
        }

        // Pulls the video URL/title out of the mobile share page (SSR JSON), which does not
        // need Douyin's signed web API (yt-dlp's Douyin extractor currently gets 403 there).
        public static DouyinResult ResolveDouyin(string url)
        {
            var result = new DouyinResult();
            try
            {
                string id = TryGetDouyinId(url);
                if (id == null)
                {
                    string resolvedUrl;
                    string resolveError;
                    if (!TryResolveShortLink(url, out resolvedUrl, out resolveError))
                    {
                        result.Error = resolveError ?? "抖音短链接解析失败。";
                        return result;
                    }
                    id = TryGetDouyinId(resolvedUrl);
                    if (id == null)
                    {
                        result.Error = "抖音链接里没有解析出视频 ID，可能短链接已失效。请重新复制分享内容，或粘贴完整视频链接。";
                        return result;
                    }
                }
                result.Id = id;
                string shareUrl = "https://www.iesdouyin.com/share/video/" + id + "/";
                string html = FetchText(shareUrl, DouyinMobileUserAgent);
                string json = ExtractRouterData(html);
                if (json == null)
                {
                    result.Error = "抖音分享页里没有找到作品数据，可能作品已删除或受限。";
                    return result;
                }
                var serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = int.MaxValue;
                Dictionary<string, object> root = serializer.DeserializeObject(json) as Dictionary<string, object>;
                Dictionary<string, object> item = FindDouyinItem(root);
                if (item == null)
                {
                    result.Error = "抖音分享页里没有找到作品数据，可能作品已删除或受限。";
                    return result;
                }
                result.Title = DGetString(item, "desc");
                var imageItems = DGet(item, "images") as object[];
                if (imageItems != null && imageItems.Length > 0)
                {
                    var imageUrls = new List<string>();
                    var imageExtensions = new List<string>();
                    foreach (object imageEntry in imageItems)
                    {
                        var image = imageEntry as Dictionary<string, object>;
                        if (image == null) continue;
                        string imageUrl;
                        string imageExtension;
                        if (!TryPickDouyinImageUrl(image, out imageUrl, out imageExtension)) continue;
                        imageUrls.Add(imageUrl);
                        imageExtensions.Add(imageExtension);
                    }
                    if (imageUrls.Count == 0)
                    {
                        result.Error = "这是抖音图文作品，但没有找到可下载的图片地址。";
                        return result;
                    }
                    result.IsImagePost = true;
                    result.ImageUrls = imageUrls;
                    result.ImageExtensions = imageExtensions;
                    return result;
                }
                var video = DGetDict(item, "video");
                var urls = new List<string>();
                if (video != null)
                {
                    AddUrlList(urls, DGet(DGetDict(video, "play_addr"), "url_list"));
                    AddUrlList(urls, DGet(DGetDict(video, "download_addr"), "url_list"));
                    var bitRates = DGet(video, "bit_rate") as object[];
                    if (bitRates != null)
                    {
                        foreach (object entry in bitRates)
                        {
                            var bitRate = entry as Dictionary<string, object>;
                            if (bitRate == null) continue;
                            AddUrlList(urls, DGet(DGetDict(bitRate, "play_addr"), "url_list"));
                        }
                    }
                }
                if (urls.Count == 0)
                {
                    result.Error = "抖音作品里没有找到可下载的视频地址，可能作品已删除、私密或受限。";
                    return result;
                }
                string original = urls[0];
                string preferred = original.Replace("/playwm/", "/play/");
                result.MediaUrl = preferred;
                result.AlternativeMediaUrl = original;
                return result;
            }
            catch (Exception ex)
            {
                result.Error = "解析抖音链接失败：" + ex.Message;
                return result;
            }
        }

        public static DownloadPlan CreateDouyinPlan(string originalUrl, string folder, DouyinResult resolved)
        {
            if (resolved == null || !string.IsNullOrEmpty(resolved.Error))
            {
                throw new InvalidOperationException(resolved != null && !string.IsNullOrEmpty(resolved.Error) ? resolved.Error : "抖音解析失败。");
            }
            if (resolved.IsImagePost)
            {
                return CreateDouyinImagePlan(originalUrl, folder, resolved);
            }
            if (string.IsNullOrEmpty(resolved.MediaUrl)) throw new InvalidOperationException("抖音解析失败。");
            var plan = new DownloadPlan();
            plan.Url = originalUrl;
            plan.Folder = folder;
            plan.IsDouyin = true;
            plan.IsDirect = true;
            plan.CustomCurl = true;
            plan.OutputPath = UniquePath(Path.Combine(folder, SafeFileName(resolved.Title, resolved.Id) + ".mp4"));
            plan.LogNote = "抖音作品：" + (string.IsNullOrEmpty(resolved.Title) ? resolved.Id : resolved.Title);
            plan.CustomCurlArguments = BuildDouyinCurlArguments(plan.OutputPath, resolved.MediaUrl);
            plan.MaxAttempts = 1;
            if (!string.IsNullOrEmpty(resolved.AlternativeMediaUrl) && !string.Equals(resolved.MediaUrl, resolved.AlternativeMediaUrl, StringComparison.Ordinal))
            {
                plan.FallbackCurlArguments = BuildDouyinCurlArguments(plan.OutputPath, resolved.AlternativeMediaUrl);
                plan.MaxAttempts = 3;
            }
            return plan;
        }

        private static DownloadPlan CreateDouyinImagePlan(string originalUrl, string folder, DouyinResult resolved)
        {
            if (resolved.ImageUrls == null || resolved.ImageUrls.Count == 0)
            {
                throw new InvalidOperationException("抖音图文里没有可下载的图片。");
            }
            var plan = new DownloadPlan();
            plan.Url = originalUrl;
            plan.Folder = folder;
            plan.IsDouyin = true;
            plan.IsDirect = true;
            plan.CustomCurl = true;
            plan.IsImagePost = true;
            plan.ImageCount = resolved.ImageUrls.Count;
            plan.MaxAttempts = 1;
            string title = string.IsNullOrEmpty(resolved.Title) ? resolved.Id : resolved.Title;
            plan.DisplayTitle = title;
            plan.DisplaySubtitle = "抖音图文 · " + resolved.ImageUrls.Count + " 张";
            plan.LogNote = "抖音图文：" + title + "（" + resolved.ImageUrls.Count + " 张图片）";
            string prefix = SafeFileName(title, resolved.Id);
            var outputs = new List<string>();
            for (int i = 0; i < resolved.ImageUrls.Count; i++)
            {
                string extension = (resolved.ImageExtensions != null && i < resolved.ImageExtensions.Count && !string.IsNullOrEmpty(resolved.ImageExtensions[i]))
                    ? resolved.ImageExtensions[i] : ".jpg";
                string name = prefix + "_" + (i + 1).ToString("00") + extension;
                outputs.Add(UniquePath(Path.Combine(folder, name)));
            }
            plan.ImageOutputPaths = outputs.ToArray();
            plan.OutputPath = outputs[0];
            plan.CustomCurlArguments = BuildDouyinImageCurlArguments(outputs, resolved.ImageUrls);
            return plan;
        }

        private static string BuildDouyinImageCurlArguments(List<string> outputPaths, List<string> imageUrls)
        {
            var args = new StringBuilder();
            args.Append("--location --fail --show-error --progress-bar");
            args.Append(" --user-agent ").Append(Quote(DouyinMobileUserAgent));
            args.Append(" --referer ").Append(Quote("https://www.douyin.com/"));
            for (int i = 0; i < imageUrls.Count; i++)
            {
                args.Append(" --output ").Append(Quote(Path.GetFileName(outputPaths[i])))
                    .Append(" ").Append(Quote(imageUrls[i]));
            }
            return args.ToString();
        }

        private static bool TryPickDouyinImageUrl(Dictionary<string, object> image, out string imageUrl, out string extension)
        {
            imageUrl = null;
            extension = null;
            var candidates = new List<string>();
            AddUrlList(candidates, DGet(image, "url_list"));
            if (candidates.Count == 0) AddUrlList(candidates, DGet(image, "download_url_list"));
            if (candidates.Count == 0) return false;
            string bestNonJpeg = null;
            foreach (string candidate in candidates)
            {
                string candidateExtension = DouyinImageExtension(candidate);
                if (candidateExtension == ".jpg")
                {
                    imageUrl = candidate;
                    extension = ".jpg";
                    return true;
                }
                if (bestNonJpeg == null) bestNonJpeg = candidate;
            }
            imageUrl = bestNonJpeg;
            extension = DouyinImageExtension(imageUrl);
            if (string.IsNullOrEmpty(extension)) extension = ".jpg";
            return !string.IsNullOrEmpty(imageUrl);
        }

        private static string DouyinImageExtension(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            string path = url;
            int cut = path.IndexOfAny(new[] { '?', '#' });
            if (cut >= 0) path = path.Substring(0, cut);
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".jpeg" || ext == ".jpg") return ".jpg";
            if (ext == ".webp" || ext == ".png" || ext == ".gif") return ext;
            return null;
        }

        private static string BuildDouyinCurlArguments(string outputPath, string mediaUrl)
        {
            return "--location --fail --show-error --progress-bar --output " + Quote(outputPath)
                + " --user-agent " + Quote(DouyinMobileUserAgent)
                + " --referer " + Quote("https://www.douyin.com/")
                + " -- " + Quote(mediaUrl);
        }

        private static bool TryResolveShortLink(string url, out string resolved, out string error)
        {
            resolved = null;
            error = null;
            try
            {
                string current = url;
                using (var handler = new HttpClientHandler())
                {
                    handler.AllowAutoRedirect = false;
                    using (var client = new HttpClient(handler))
                    {
                        client.Timeout = TimeSpan.FromSeconds(20);
                        for (int i = 0; i < 6; i++)
                        {
                            if (TryGetDouyinId(current) != null) { resolved = current; return true; }
                            using (var request = new HttpRequestMessage(HttpMethod.Get, current))
                            {
                                request.Headers.TryAddWithoutValidation("User-Agent", DouyinDesktopUserAgent);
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
                            break;
                        }
                    }
                }
                if (TryGetDouyinId(current) != null) { resolved = current; return true; }
                error = "抖音短链接没有跳到视频页（可能已失效）。请重新复制分享内容，或直接粘贴完整视频链接。";
                return false;
            }
            catch (Exception ex)
            {
                error = "解析抖音短链接失败：" + ex.Message;
                return false;
            }
        }

        private static string FetchText(string url, string userAgent)
        {
            using (var handler = new HttpClientHandler())
            {
                handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                using (var client = new HttpClient(handler))
                {
                    client.Timeout = TimeSpan.FromSeconds(25);
                    using (var request = new HttpRequestMessage(HttpMethod.Get, url))
                    {
                        request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
                        request.Headers.TryAddWithoutValidation("Referer", "https://www.douyin.com/");
                        request.Headers.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9");
                        using (var response = client.SendAsync(request).Result)
                        {
                            if (!response.IsSuccessStatusCode)
                            {
                                throw new InvalidOperationException("HTTP " + (int)response.StatusCode + "（抖音分享页）");
                            }
                            return response.Content.ReadAsStringAsync().Result;
                        }
                    }
                }
            }
        }

        private static bool ProbeUrl(string url)
        {
            try
            {
                using (var handler = new HttpClientHandler())
                {
                    handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                    using (var client = new HttpClient(handler))
                    {
                        client.Timeout = TimeSpan.FromSeconds(12);
                        using (var request = new HttpRequestMessage(HttpMethod.Get, url))
                        {
                            request.Headers.TryAddWithoutValidation("User-Agent", DouyinMobileUserAgent);
                            request.Headers.TryAddWithoutValidation("Referer", "https://www.douyin.com/");
                            using (var response = client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead).Result)
                            {
                                return response.IsSuccessStatusCode;
                            }
                        }
                    }
                }
            }
            catch { return false; }
        }

        private static string ExtractRouterData(string html)
        {
            const string marker = "window._ROUTER_DATA";
            int idx = html.IndexOf(marker, StringComparison.Ordinal);
            if (idx < 0) return null;
            int start = html.IndexOf('{', idx + marker.Length);
            if (start < 0) return null;
            int depth = 0;
            bool inString = false;
            bool escape = false;
            for (int i = start; i < html.Length; i++)
            {
                char c = html[i];
                if (inString)
                {
                    if (escape) { escape = false; continue; }
                    if (c == '\\') { escape = true; continue; }
                    if (c == '"') inString = false;
                    continue;
                }
                if (c == '"') { inString = true; continue; }
                if (c == '{') depth++;
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0) return html.Substring(start, i - start + 1);
                }
            }
            return null;
        }

        private static Dictionary<string, object> FindDouyinItem(Dictionary<string, object> root)
        {
            var loader = DGet(root, "loaderData") as Dictionary<string, object>;
            if (loader == null) return null;
            foreach (KeyValuePair<string, object> kv in loader)
            {
                var page = kv.Value as Dictionary<string, object>;
                if (page == null) continue;
                var info = DGet(page, "videoInfoRes") as Dictionary<string, object>;
                var list = info != null ? DGet(info, "item_list") as object[] : null;
                if (list == null || list.Length == 0) continue;
                var item = list[0] as Dictionary<string, object>;
                if (item != null) return item;
            }
            return null;
        }

        private static object DGet(Dictionary<string, object> dict, string key)
        {
            object value;
            if (dict != null && dict.TryGetValue(key, out value)) return value;
            return null;
        }

        private static Dictionary<string, object> DGetDict(Dictionary<string, object> dict, string key)
        {
            return DGet(dict, key) as Dictionary<string, object>;
        }

        private static string DGetString(Dictionary<string, object> dict, string key)
        {
            return DGet(dict, key) as string;
        }

        private static void AddUrlList(List<string> list, object urlsObj)
        {
            var urls = urlsObj as object[];
            if (urls == null) return;
            foreach (object url in urls)
            {
                string text = url as string;
                if (!string.IsNullOrEmpty(text)) list.Add(text);
            }
        }

        public static string ExtractUrl(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            MatchCollection matches = Regex.Matches(text, @"(?i)https?://");
            foreach (Match m in matches)
            {
                if (m.Index > 0)
                {
                    char prev = text[m.Index - 1];
                    if ((prev >= 'a' && prev <= 'z') || (prev >= 'A' && prev <= 'Z') || (prev >= '0' && prev <= '9') || prev == '_') continue;
                }
                int end = m.Index;
                while (end < text.Length && IsUrlChar(text[end])) end++;
                string url = TrimUrl(text.Substring(m.Index, end - m.Index));
                if (url.Length > "https://".Length) return url;
            }
            return null;
        }

        private static bool IsUrlChar(char c)
        {
            if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) return true;
            return "-._~:/?#[]@!$&'()*+,;=%".IndexOf(c) >= 0;
        }

        private static string TrimUrl(string url)
        {
            while (url.Length > 0)
            {
                char c = url[url.Length - 1];
                if (c == '.' || c == ',' || c == ';' || c == ':' || c == '!' || c == '?' || c == '\'' || c == '"')
                {
                    url = url.Substring(0, url.Length - 1);
                    continue;
                }
                if (c == ')' || c == ']' || c == '}')
                {
                    char open = c == ')' ? '(' : (c == ']' ? '[' : '{');
                    int opens = 0;
                    int closes = 0;
                    foreach (char x in url)
                    {
                        if (x == open) opens++;
                        else if (x == c) closes++;
                    }
                    if (closes > opens)
                    {
                        url = url.Substring(0, url.Length - 1);
                        continue;
                    }
                }
                break;
            }
            return url;
        }

        public static string SafeFileName(string title, string fallback)
        {
            var sb = new StringBuilder();
            foreach (char c in (title ?? ""))
            {
                char x = c;
                if (x == '<' || x == '>' || x == ':' || x == '"' || x == '/' || x == '\\' || x == '|' || x == '?' || x == '*' || x < 32) x = ' ';
                sb.Append(x);
            }
            string name = Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
            name = name.TrimStart(' ', '.').TrimEnd(' ', '.');
            if (name.Length > 80)
            {
                int len = 80;
                if (char.IsHighSurrogate(name[len - 1])) len = 79;
                name = name.Substring(0, len).TrimEnd(' ', '.');
            }
            if (name.Length == 0) name = "douyin_" + (fallback ?? "video");
            string upper = name.ToUpperInvariant();
            string[] reserved = { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };
            foreach (string r in reserved)
            {
                if (upper == r) { name = "_" + name; break; }
            }
            return name;
        }
    }
}
