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
    public class XiaohongshuResult
    {
        public string Id;
        public string Title;
        public bool IsVideo;
        public string VideoUrl;
        public List<string> ImageUrls = new List<string>();
        public List<string> ImageExtensions = new List<string>();
        public List<string> LiveVideoUrls = new List<string>();
        public string Error;
    }

    public static partial class Engine
    {
        public const string XiaohongshuMobileUserAgent = "Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) "
            + "AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1";
        private const string XiaohongshuDesktopUserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) "
            + "AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
        private static readonly Regex XiaohongshuIdRegex = new Regex(
            @"/(?:explore|discovery/item)/([0-9a-fA-F]{16,32})(?:[/?#]|$)", RegexOptions.IgnoreCase);

        public static bool IsXiaohongshuUrl(string url)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) return false;
            string host = uri.Host.ToLowerInvariant();
            return host == "xiaohongshu.com" || host.EndsWith(".xiaohongshu.com")
                || host == "xhslink.com" || host.EndsWith(".xhslink.com")
                || host == "xhslink.cn" || host.EndsWith(".xhslink.cn");
        }

        public static string TryGetXiaohongshuId(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            Match match = XiaohongshuIdRegex.Match(url);
            return match.Success ? match.Groups[1].Value : null;
        }

        public static XiaohongshuResult ResolveXiaohongshu(string url)
        {
            var result = new XiaohongshuResult();
            try
            {
                string requestedUrl = url;
                if (TryGetXiaohongshuId(requestedUrl) == null)
                {
                    string shortResolved = ResolveXiaohongshuShortLink(url);
                    if (!string.IsNullOrEmpty(shortResolved)) requestedUrl = shortResolved;
                }
                string pageUrl;
                string html;
                FetchXiaohongshuPage(requestedUrl, XiaohongshuMobileUserAgent, out pageUrl, out html);
                string id = TryGetXiaohongshuId(pageUrl);
                if (id == null)
                {
                    FetchXiaohongshuPage(url, XiaohongshuDesktopUserAgent, out pageUrl, out html);
                    id = TryGetXiaohongshuId(pageUrl);
                }
                if (id == null)
                    throw new InvalidOperationException("小红书链接里没有解析出笔记 ID，可能分享链接已过期。请重新从小红书 App 复制分享。");
                result.Id = id;

                Dictionary<string, object> state = ExtractXiaohongshuState(html);
                if (state == null)
                {
                    // Desktop pages are sometimes only a login shell; retry mobile UA.
                    FetchXiaohongshuPage(pageUrl, XiaohongshuMobileUserAgent, out pageUrl, out html);
                    state = ExtractXiaohongshuState(html);
                }
                if (state == null)
                    throw new InvalidOperationException("小红书页面里没有找到笔记数据，可能在登录墙后面或链接已过期。");

                Dictionary<string, object> note = FindXiaohongshuNote(state, id);
                if (note == null)
                    throw new InvalidOperationException("小红书页面里没有找到这篇笔记，可能已删除、仅自己可见或链接已过期。");

                result.Title = DGetString(note, "title");
                if (string.IsNullOrEmpty(result.Title)) result.Title = DGetString(note, "desc");

                Dictionary<string, object> video = DGetDict(note, "video");
                string videoUrl = FindXiaohongshuVideo(video);
                if (!string.IsNullOrEmpty(videoUrl))
                {
                    result.IsVideo = true;
                    result.VideoUrl = videoUrl;
                    return result;
                }

                var images = DGet(note, "imageList") as object[];
                if (images == null || images.Length == 0)
                    throw new InvalidOperationException("小红书笔记里没有找到可下载的图片或视频。");

                foreach (object entry in images)
                {
                    var image = entry as Dictionary<string, object>;
                    if (image == null) continue;
                    string still = DGetString(image, "urlDefault");
                    if (string.IsNullOrEmpty(still)) still = DGetString(image, "url");
                    if (string.IsNullOrEmpty(still)) continue;
                    still = XiaohongshuOriginalImageUrl(still);
                    result.ImageUrls.Add(still);
                    result.ImageExtensions.Add(XiaohongshuImageExtension(still));

                    string live = FindXiaohongshuLiveVideo(image);
                    result.LiveVideoUrls.Add(live ?? "");
                }
                if (result.ImageUrls.Count == 0)
                    throw new InvalidOperationException("小红书笔记里没有找到可下载的图片。");
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
            }
            return result;
        }

        public static DownloadPlan CreateXiaohongshuPlan(string originalUrl, string folder, XiaohongshuResult resolved)
        {
            if (resolved == null || !string.IsNullOrEmpty(resolved.Error))
                throw new InvalidOperationException(resolved != null && !string.IsNullOrEmpty(resolved.Error)
                    ? resolved.Error : "小红书解析失败。");
            if (resolved.IsVideo)
            {
                if (string.IsNullOrEmpty(resolved.VideoUrl)) throw new InvalidOperationException("小红书视频里没有可下载的地址。");
                var plan = new DownloadPlan();
                plan.Url = originalUrl;
                plan.Folder = folder;
                plan.IsDirect = true;
                plan.CustomCurl = true;
                plan.OutputPath = UniquePath(Path.Combine(folder, SafeFileName(resolved.Title, resolved.Id) + ".mp4"));
                plan.DisplayTitle = resolved.Title;
                plan.DisplaySubtitle = "小红书视频";
                plan.LogNote = "小红书视频：" + (string.IsNullOrEmpty(resolved.Title) ? resolved.Id : resolved.Title);
                plan.CustomCurlArguments = BuildXiaohongshuCurlArguments(plan.OutputPath, resolved.VideoUrl);
                plan.MaxAttempts = 1;
                return plan;
            }

            var imagePlan = new DownloadPlan();
            imagePlan.Url = originalUrl;
            imagePlan.Folder = folder;
            imagePlan.IsDirect = true;
            imagePlan.CustomCurl = true;
            imagePlan.IsImagePost = true;
            imagePlan.ImageCount = resolved.ImageUrls.Count;
            imagePlan.DisplayTitle = resolved.Title;
            int liveCount = 0;
            string prefix = SafeFileName(resolved.Title, resolved.Id);
            var imageOutputs = new List<string>();
            var liveOutputs = new List<string>();
            var allUrls = new List<string>();
            for (int i = 0; i < resolved.ImageUrls.Count; i++)
            {
                string ext = i < resolved.ImageExtensions.Count && !string.IsNullOrEmpty(resolved.ImageExtensions[i])
                    ? resolved.ImageExtensions[i] : ".jpg";
                string imagePath = UniquePath(Path.Combine(folder, prefix + "_" + (i + 1).ToString("00") + ext));
                imageOutputs.Add(imagePath);
                allUrls.Add(resolved.ImageUrls[i]);
                string live = i < resolved.LiveVideoUrls.Count ? resolved.LiveVideoUrls[i] : "";
                if (!string.IsNullOrEmpty(live))
                {
                    string livePath = UniquePath(Path.Combine(folder, prefix + "_" + (i + 1).ToString("00") + "_live.mp4"));
                    liveOutputs.Add(livePath);
                    allUrls.Add(live);
                    liveCount++;
                }
            }
            imagePlan.ImageOutputPaths = imageOutputs.ToArray();
            imagePlan.LiveVideoOutputPaths = liveOutputs.ToArray();
            imagePlan.LiveVideoCount = liveCount;
            imagePlan.DisplaySubtitle = "小红书图文 · " + resolved.ImageUrls.Count + " 张"
                + (liveCount > 0 ? "（含 " + liveCount + " 个实况）" : "");
            imagePlan.LogNote = "小红书图文：" + (string.IsNullOrEmpty(resolved.Title) ? resolved.Id : resolved.Title)
                + "（" + resolved.ImageUrls.Count + " 张图片" + (liveCount > 0 ? "，" + liveCount + " 个实况" : "") + "）";
            imagePlan.CustomCurlArguments = BuildXiaohongshuImageCurlArguments(imageOutputs, liveOutputs, allUrls);
            imagePlan.MaxAttempts = 1;
            return imagePlan;
        }

        private static HttpClientHandler CreateXiaohongshuHandler(bool allowRedirect)
        {
            var handler = new HttpClientHandler();
            handler.AllowAutoRedirect = allowRedirect;
            handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            string proxyText = Environment.GetEnvironmentVariable("HTTPS_PROXY");
            if (string.IsNullOrEmpty(proxyText)) proxyText = Environment.GetEnvironmentVariable("https_proxy");
            if (string.IsNullOrEmpty(proxyText)) proxyText = Environment.GetEnvironmentVariable("HTTP_PROXY");
            if (string.IsNullOrEmpty(proxyText)) proxyText = Environment.GetEnvironmentVariable("http_proxy");
            if (!string.IsNullOrEmpty(proxyText))
            {
                if (!proxyText.Contains("://")) proxyText = "http://" + proxyText;
                try { handler.Proxy = new WebProxy(proxyText); handler.UseProxy = true; } catch { }
            }
            return handler;
        }

        private static string ResolveXiaohongshuShortLink(string url)
        {
            try
            {
                using (var handler = CreateXiaohongshuHandler(false))
                using (var client = new HttpClient(handler))
                {
                    client.Timeout = TimeSpan.FromSeconds(20);
                    using (var request = new HttpRequestMessage(HttpMethod.Get, url))
                    {
                        request.Headers.TryAddWithoutValidation("User-Agent", XiaohongshuMobileUserAgent);
                        request.Headers.TryAddWithoutValidation("Referer", "https://www.xiaohongshu.com/");
                        request.Headers.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9");
                        using (var response = client.SendAsync(request).Result)
                        {
                            if (response.Headers.Location != null)
                                return new Uri(new Uri(url), response.Headers.Location).ToString();
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private static void FetchXiaohongshuPage(string url, string userAgent, out string finalUrl, out string html)
        {
            finalUrl = null;
            html = null;
            using (var handler = CreateXiaohongshuHandler(true))
            {
                using (var client = new HttpClient(handler))
                {
                    client.Timeout = TimeSpan.FromSeconds(30);
                    using (var request = new HttpRequestMessage(HttpMethod.Get, url))
                    {
                        request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
                        request.Headers.TryAddWithoutValidation("Referer", "https://www.xiaohongshu.com/");
                        request.Headers.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9");
                        using (var response = client.SendAsync(request).Result)
                        {
                            finalUrl = response.RequestMessage.RequestUri.ToString();
                            html = response.Content.ReadAsStringAsync().Result;
                        }
                    }
                }
            }
        }

        private static Dictionary<string, object> ExtractXiaohongshuState(string html)
        {
            if (string.IsNullOrEmpty(html)) return null;
            string marker = "window.__INITIAL_STATE__";
            int markerIndex = html.IndexOf(marker, StringComparison.Ordinal);
            if (markerIndex < 0) return null;
            int start = html.IndexOf('{', markerIndex + marker.Length);
            if (start < 0) return null;
            int depth = 0;
            bool inString = false;
            bool escape = false;
            int end = -1;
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
                    if (depth == 0) { end = i + 1; break; }
                }
            }
            if (end < 0) return null;
            string json = html.Substring(start, end - start);
            json = Regex.Replace(json, @"\bundefined\b", "null");
            try
            {
                var serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = int.MaxValue;
                return serializer.DeserializeObject(json) as Dictionary<string, object>;
            }
            catch
            {
                return null;
            }
        }

        private static Dictionary<string, object> FindXiaohongshuNote(Dictionary<string, object> root, string id)
        {
            var noteData = DGetDict(DGetDict(DGetDict(root, "noteData"), "data"), "noteData");
            if (noteData != null && noteData.Count > 0) return noteData;

            var noteRoot = DGetDict(root, "note");
            if (noteRoot == null) return null;
            var map = DGetDict(noteRoot, "noteDetailMap");
            if (map != null)
            {
                var entry = DGetDict(map, id);
                if (entry != null)
                {
                    var note = DGetDict(entry, "note");
                    if (note != null) return note;
                }
                foreach (object value in map.Values)
                {
                    var nested = value as Dictionary<string, object>;
                    if (nested == null) continue;
                    var note = DGetDict(nested, "note");
                    if (note != null) return note;
                }
            }
            return null;
        }

        private static string FindXiaohongshuVideo(Dictionary<string, object> video)
        {
            if (video == null) return null;
            var media = DGetDict(video, "media");
            var stream = DGetDict(media, "stream");
            return FindBestXiaohongshuStream(stream, new[] { "h265", "h264", "av1" });
        }

        private static string FindXiaohongshuLiveVideo(Dictionary<string, object> image)
        {
            if (image == null) return null;
            return FindBestXiaohongshuStream(DGetDict(image, "stream"), new[] { "h264", "h265" });
        }

        private static string FindBestXiaohongshuStream(Dictionary<string, object> stream, string[] codecs)
        {
            if (stream == null) return null;
            string best = null;
            string first = null;
            long bestRate = -1;
            long bestArea = -1;
            foreach (string codec in codecs)
            {
                var list = DGet(stream, codec) as object[];
                if (list == null) continue;
                foreach (object entry in list)
                {
                    var item = entry as Dictionary<string, object>;
                    if (item == null) continue;
                    string url = DGetString(item, "masterUrl");
                    if (string.IsNullOrEmpty(url))
                    {
                        var backups = DGet(item, "backupUrls") as object[];
                        if (backups != null)
                        {
                            foreach (object backup in backups)
                            {
                                string candidate = backup as string;
                                if (!string.IsNullOrEmpty(candidate)) { url = candidate; break; }
                            }
                        }
                    }
                    if (string.IsNullOrEmpty(url)) continue;
                    if (string.IsNullOrEmpty(first)) first = url;
                    long rate = DGetFirstLong(item, "bitrate", "bitRate", "videoBitrate", "avgBitrate");
                    long width = DGetFirstLong(item, "width");
                    long height = DGetFirstLong(item, "height");
                    long area = width * height;
                    if (rate > bestRate || (rate == bestRate && area > bestArea))
                    {
                        best = url;
                        bestRate = rate;
                        bestArea = area;
                    }
                }
            }
            string chosen = string.IsNullOrEmpty(best) ? first : best;
            return string.IsNullOrEmpty(chosen) ? null : EnsureHttps(chosen);
        }

        private static long DGetFirstLong(Dictionary<string, object> dict, params string[] keys)
        {
            foreach (string key in keys)
            {
                object value = DGet(dict, key);
                if (value == null) continue;
                if (value is long) return (long)value;
                if (value is int) return (int)value;
                if (value is double) return (long)(double)value;
                long parsed;
                if (value is string && long.TryParse((string)value, out parsed)) return parsed;
            }
            return 0;
        }

        private static string XiaohongshuOriginalImageUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return url;
            // Current XHS feeds expose spectrum/<fileId>!h5_1080jpg, a
            // short-side-1080 preview. The unsigned CDN serves the original
            // object without the suffix.
            int spectrumMarker = url.IndexOf("/spectrum/", StringComparison.OrdinalIgnoreCase);
            if (spectrumMarker >= 0)
            {
                string value = url;
                int bang = value.IndexOf('!');
                if (bang >= 0) value = value.Substring(0, bang);
                int query = value.IndexOf('?');
                if (query >= 0) value = value.Substring(0, query);
                int marker = value.IndexOf("/spectrum/", StringComparison.OrdinalIgnoreCase);
                string imageId = value.Substring(marker + "/spectrum/".Length);
                if (!string.IsNullOrEmpty(imageId))
                    return "https://sns-webpic.xhscdn.com/spectrum/" + imageId;
            }
            if (!url.Contains("notes_pre_post")) return EnsureHttps(url);
            string legacy = url;
            int legacyBang = legacy.IndexOf('!');
            if (legacyBang >= 0) legacy = legacy.Substring(0, legacyBang);
            int legacyQuery = legacy.IndexOf('?');
            if (legacyQuery >= 0) legacy = legacy.Substring(0, legacyQuery);
            int slash = legacy.LastIndexOf('/');
            string legacyId = slash >= 0 ? legacy.Substring(slash + 1) : legacy;
            if (string.IsNullOrEmpty(legacyId)) return EnsureHttps(url);
            return "https://ci.xiaohongshu.com/notes_pre_post/" + legacyId + "?imageView2/format/jpg";
        }

        private static string EnsureHttps(string url)
        {
            if (string.IsNullOrEmpty(url)) return url;
            if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) return "https://" + url.Substring(7);
            return url;
        }

        private static string XiaohongshuImageExtension(string url)
        {
            if (string.IsNullOrEmpty(url)) return ".jpg";
            string value = url.ToLowerInvariant();
            int query = value.IndexOf('?');
            if (query >= 0) value = value.Substring(0, query);
            if (value.EndsWith(".gif")) return ".gif";
            if (value.EndsWith(".png")) return ".png";
            if (value.EndsWith(".webp")) return ".webp";
            if (value.EndsWith(".jpeg") || value.EndsWith(".jpg")) return ".jpg";
            return ".jpg";
        }

        private static string BuildXiaohongshuCurlArguments(string outputPath, string mediaUrl)
        {
            return "--location --fail --show-error --progress-bar --output " + Quote(outputPath)
                + " --user-agent " + Quote(XiaohongshuMobileUserAgent)
                + " --referer " + Quote("https://www.xiaohongshu.com/")
                + " -- " + Quote(mediaUrl);
        }

        private static string BuildXiaohongshuImageCurlArguments(List<string> imageOutputs, List<string> liveOutputs, List<string> urls)
        {
            var args = new StringBuilder();
            args.Append("--location --fail --show-error --progress-bar");
            args.Append(" --user-agent ").Append(Quote(XiaohongshuMobileUserAgent));
            args.Append(" --referer ").Append(Quote("https://www.xiaohongshu.com/"));
            for (int i = 0; i < urls.Count; i++)
            {
                string output = i < imageOutputs.Count ? imageOutputs[i]
                    : liveOutputs[i - imageOutputs.Count];
                args.Append(" --output ").Append(Quote(Path.GetFileName(output)))
                    .Append(" ").Append(Quote(urls[i]));
            }
            return args.ToString();
        }
    }
}
