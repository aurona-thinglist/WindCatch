using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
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
        public List<string> LiveVideoUrls;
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
                var imageItems = FindDouyinImageArray(item);
                if (imageItems != null && imageItems.Length > 0)
                {
                    // The mobile share page omits per-image Live Photo videos.
                    // Fetch the web detail payload without signing a_bogus; a
                    // visitor ttwid + generated UIFID + secsdk signature is
                    // enough and works without a Douyin login.
                    Dictionary<string, object> detail = FetchDouyinDetail(id);
                    if (detail != null)
                    {
                        var detailImages = FindDouyinImageArray(detail);
                        if (detailImages != null && detailImages.Length > 0)
                        {
                            item = detail;
                            imageItems = detailImages;
                            string detailTitle = DGetString(detail, "desc");
                            if (!string.IsNullOrEmpty(detailTitle)) result.Title = detailTitle;
                        }
                    }
                    var imageUrls = new List<string>();
                    var imageExtensions = new List<string>();
                    var liveVideos = new List<string>();
                    foreach (object imageEntry in imageItems)
                    {
                        var image = imageEntry as Dictionary<string, object>;
                        if (image == null) continue;
                        string imageUrl;
                        string imageExtension;
                        if (!TryPickDouyinImageUrl(image, out imageUrl, out imageExtension)) continue;
                        imageUrls.Add(imageUrl);
                        imageExtensions.Add(imageExtension);
                        liveVideos.Add(FindDouyinLiveVideo(image) ?? "");
                    }
                    if (imageUrls.Count == 0)
                    {
                        result.Error = "这是抖音图文作品，但没有找到可下载的图片地址。";
                        return result;
                    }
                    result.IsImagePost = true;
                    result.ImageUrls = imageUrls;
                    result.ImageExtensions = imageExtensions;
                    result.LiveVideoUrls = liveVideos;
                    return result;
                }
                // Fetch the web detail payload for videos too: the share page
                // only carries the default 720p play URL, while detail has the
                // complete 1080p/4K bit_rate ladder.
                Dictionary<string, object> videoDetail = FetchDouyinDetail(id);
                if (videoDetail != null && DGetDict(videoDetail, "video") != null)
                {
                    item = videoDetail;
                    string videoDetailTitle = DGetString(videoDetail, "desc");
                    if (!string.IsNullOrEmpty(videoDetailTitle)) result.Title = videoDetailTitle;
                }
                var video = DGetDict(item, "video");
                string rawFallback = PickRawDouyinPlayUrl(video);
                string bestUrl = PickBestDouyinVideoUrl(video);
                string upgradedFallback = UpgradeDouyinFallbackUrl(rawFallback);
                if (string.IsNullOrEmpty(bestUrl)) bestUrl = upgradedFallback;
                if (string.IsNullOrEmpty(bestUrl))
                {
                    result.Error = "抖音作品里没有找到可下载的视频地址，可能作品已删除、私密或受限。";
                    return result;
                }
                result.MediaUrl = CleanDouyinPlayUrl(bestUrl);
                result.AlternativeMediaUrl = CleanDouyinPlayUrl(
                    string.IsNullOrEmpty(rawFallback) ? upgradedFallback : rawFallback);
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
            var liveOutputs = new List<string>();
            var allUrls = new List<string>();
            int liveCount = 0;
            for (int i = 0; i < resolved.ImageUrls.Count; i++)
            {
                allUrls.Add(resolved.ImageUrls[i]);
                string live = resolved.LiveVideoUrls != null && i < resolved.LiveVideoUrls.Count
                    ? resolved.LiveVideoUrls[i] : "";
                if (!string.IsNullOrEmpty(live))
                {
                    liveOutputs.Add(UniquePath(Path.Combine(folder, prefix + "_" + (i + 1).ToString("00") + "_live.mp4")));
                    allUrls.Add(live);
                    liveCount++;
                }
            }
            plan.ImageOutputPaths = outputs.ToArray();
            plan.LiveVideoOutputPaths = liveOutputs.ToArray();
            plan.LiveVideoCount = liveCount;
            plan.OutputPath = outputs[0];
            plan.CustomCurlArguments = BuildDouyinImageCurlArguments(outputs, liveOutputs, allUrls);
            plan.DisplaySubtitle = "抖音图文 · " + resolved.ImageUrls.Count + " 张"
                + (liveCount > 0 ? "（含 " + liveCount + " 个实况）" : "");
            return plan;
        }

        private static string BuildDouyinImageCurlArguments(List<string> imageOutputs, List<string> liveOutputs, List<string> imageUrls)
        {
            var args = new StringBuilder();
            args.Append("--location --fail --show-error --progress-bar");
            args.Append(" --user-agent ").Append(Quote(DouyinMobileUserAgent));
            args.Append(" --referer ").Append(Quote("https://www.douyin.com/"));
            for (int i = 0; i < imageUrls.Count; i++)
            {
                string output = i < imageOutputs.Count ? imageOutputs[i]
                    : liveOutputs[i - imageOutputs.Count];
                args.Append(" --output ").Append(Quote(Path.GetFileName(output)))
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
            string best = null;
            string bestExtension = null;
            int bestScore = -1;
            foreach (string candidate in candidates)
            {
                string candidateExtension = DouyinImageExtension(candidate);
                // Prefer GIF/animated WebP candidates over a static JPEG.
                int score = 0;
                if (candidateExtension == ".gif") score = 5;
                else if (candidateExtension == ".webp") score = 4;
                else if (candidateExtension == ".png") score = 3;
                else if (candidateExtension == ".jpg") score = 1;
                if (score > bestScore)
                {
                    best = candidate;
                    bestExtension = candidateExtension;
                    bestScore = score;
                }
            }
            imageUrl = best;
            extension = string.IsNullOrEmpty(bestExtension) ? ".jpg" : bestExtension;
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

        private static object[] FindDouyinImageArray(Dictionary<string, object> item)
        {
            if (item == null) return null;
            var images = DGet(item, "images") as object[];
            if (images != null && images.Length > 0) return images;
            var info = DGetDict(item, "image_post_info");
            images = DGet(info, "images") as object[];
            if (images != null && images.Length > 0) return images;
            return images;
        }

        private static Dictionary<string, object> FetchDouyinDetail(string id)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                string ttwid = FetchDouyinTtwid();
                if (string.IsNullOrEmpty(ttwid)) continue;
                string uifid = RandomHex(56);
                string query = DouyinDetailQuery(id);
                long timestamp = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
                string signed = DouyinSecsdkSign(query, uifid, timestamp);
                string url = "https://www.douyin.com/aweme/v1/web/aweme/detail/?" + signed;
                string body = CurlGetDetail(url, ttwid, uifid);
                if (string.IsNullOrEmpty(body)) continue;
                try
                {
                    var serializer = new JavaScriptSerializer();
                    serializer.MaxJsonLength = int.MaxValue;
                    var root = serializer.DeserializeObject(body) as Dictionary<string, object>;
                    var detail = DGetDict(root, "aweme_detail");
                    if (detail != null && detail.Count > 0) return detail;
                }
                catch { }
            }
            return null;
        }

        private static string FetchDouyinTtwid()
        {
            try
            {
                using (var handler = new HttpClientHandler())
                using (var client = new HttpClient(handler))
                {
                    client.Timeout = TimeSpan.FromSeconds(20);
                    string body = "{\"region\":\"cn\",\"aid\":6383,\"need_t\":1,"
                        + "\"service\":\"www.douyin.com\",\"migrate_priority\":0,"
                        + "\"cb_url_protocol\":\"https\",\"domain\":\".douyin.com\"}";
                    using (var content = new StringContent(body, Encoding.UTF8, "application/json"))
                    using (var response = client.PostAsync("https://ttwid.bytedance.com/ttwid/union/register/", content).Result)
                    {
                        if (!response.IsSuccessStatusCode) return null;
                        IEnumerable<string> cookies;
                        if (response.Headers.TryGetValues("Set-Cookie", out cookies))
                        {
                            foreach (string cookie in cookies)
                            {
                                int start = cookie.IndexOf("ttwid=", StringComparison.OrdinalIgnoreCase);
                                if (start < 0) continue;
                                int valueStart = start + "ttwid=".Length;
                                int end = cookie.IndexOf(';', valueStart);
                                if (end < 0) end = cookie.Length;
                                string value = cookie.Substring(valueStart, end - valueStart).Trim();
                                if (value.Length > 0) return value;
                            }
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private static string DouyinSecsdkSign(string query, string uifid, long timestamp)
        {
            try
            {
                string signed = query + "&uifid=" + Uri.EscapeDataString(uifid) + "&timestamp=" + timestamp;
                string plain = uifid + "_" + timestamp + "_A96D855A08C0A9707F8BEF0D9A527E4E_" + signed;
                using (MD5 md5 = MD5.Create())
                {
                    byte[] hash = md5.ComputeHash(Encoding.UTF8.GetBytes(plain));
                    var builder = new StringBuilder();
                    foreach (byte value in hash) builder.Append(value.ToString("x2"));
                    return signed + "&x-secsdk-web-signature=" + builder;
                }
            }
            catch
            {
                return query;
            }
        }

        private static string DouyinDetailQuery(string id)
        {
            var pairs = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("device_platform", "webapp"),
                new KeyValuePair<string, string>("aid", "6383"),
                new KeyValuePair<string, string>("channel", "channel_pc_web"),
                new KeyValuePair<string, string>("pc_client_type", "1"),
                new KeyValuePair<string, string>("version_code", "290100"),
                new KeyValuePair<string, string>("version_name", "29.1.0"),
                new KeyValuePair<string, string>("cookie_enabled", "true"),
                new KeyValuePair<string, string>("screen_width", "1920"),
                new KeyValuePair<string, string>("screen_height", "1080"),
                new KeyValuePair<string, string>("browser_language", "zh-CN"),
                new KeyValuePair<string, string>("browser_platform", "Win32"),
                new KeyValuePair<string, string>("browser_name", "Chrome"),
                new KeyValuePair<string, string>("browser_version", "130.0.0.0"),
                new KeyValuePair<string, string>("browser_online", "true"),
                new KeyValuePair<string, string>("engine_name", "Blink"),
                new KeyValuePair<string, string>("engine_version", "130.0.0.0"),
                new KeyValuePair<string, string>("os_name", "Windows"),
                new KeyValuePair<string, string>("os_version", "10"),
                new KeyValuePair<string, string>("cpu_core_num", "12"),
                new KeyValuePair<string, string>("device_memory", "8"),
                new KeyValuePair<string, string>("platform", "PC"),
                new KeyValuePair<string, string>("downlink", "10"),
                new KeyValuePair<string, string>("effective_type", "4g"),
                new KeyValuePair<string, string>("from_user_page", "1"),
                new KeyValuePair<string, string>("locate_query", "false"),
                new KeyValuePair<string, string>("need_time_list", "1"),
                new KeyValuePair<string, string>("pc_libra_divert", "Windows"),
                new KeyValuePair<string, string>("publish_video_strategy_type", "2"),
                new KeyValuePair<string, string>("round_trip_time", "0"),
                new KeyValuePair<string, string>("show_live_replay_strategy", "1"),
                new KeyValuePair<string, string>("time_list_query", "0"),
                new KeyValuePair<string, string>("whale_cut_token", ""),
                new KeyValuePair<string, string>("update_version_code", "170400"),
                new KeyValuePair<string, string>("msToken", ""),
                new KeyValuePair<string, string>("aweme_id", id)
            };
            var builder = new StringBuilder();
            foreach (KeyValuePair<string, string> pair in pairs)
            {
                if (builder.Length > 0) builder.Append('&');
                builder.Append(pair.Key).Append('=').Append(Uri.EscapeDataString(pair.Value));
            }
            return builder.ToString();
        }

        private static string CurlGetDetail(string url, string ttwid, string uifid)
        {
            string tempFile = Path.Combine(Path.GetTempPath(), "windcatch-douyin-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                string curl = ToolPath("curl.exe");
                if (!File.Exists(curl)) return null;
                string arguments = "--silent --show-error --location --max-time 30"
                    + " --output " + Quote(tempFile)
                    + " --write-out %{http_code}"
                    + " --header " + Quote("User-Agent: " + DouyinDesktopUserAgent)
                    + " --header " + Quote("Referer: https://www.douyin.com/")
                    + " --header " + Quote("Accept-Language: zh-CN,zh;q=0.9")
                    + " --header " + Quote("Accept: */*")
                    + " --header " + Quote("uifid: " + uifid)
                    + " --header " + Quote("Cookie: ttwid=" + ttwid + "; UIFID=" + uifid)
                    + " " + Quote(url);
                var info = new ProcessStartInfo
                {
                    FileName = curl,
                    Arguments = arguments,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (var process = Process.Start(info))
                {
                    if (process == null) return null;
                    string status = process.StandardOutput.ReadToEnd().Trim();
                    string error = process.StandardError.ReadToEnd();
                    if (!process.WaitForExit(35000))
                    {
                        try { process.Kill(); } catch { }
                        return null;
                    }
                    if (process.ExitCode != 0 || status != "200") return null;
                    if (!File.Exists(tempFile)) return null;
                    if (error.Length > 0 && new FileInfo(tempFile).Length == 0) return null;
                    return File.ReadAllText(tempFile, Encoding.UTF8);
                }
            }
            catch
            {
                return null;
            }
            finally
            {
                try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
            }
        }

        private static string RandomHex(int length)
        {
            string value = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
            if (value.Length > length) value = value.Substring(0, length);
            return value;
        }

        private static string FindDouyinLiveVideo(Dictionary<string, object> image)
        {
            if (image == null) return null;
            var video = DGetDict(image, "video");
            if (video != null)
            {
                string best = PickBestDouyinVideoUrl(video);
                if (!string.IsNullOrEmpty(best)) return CleanDouyinPlayUrl(best);
            }
            string direct = DGetString(image, "live_photo_url");
            return string.IsNullOrEmpty(direct) ? null : CleanDouyinPlayUrl(direct);
        }

        private static string PickBestDouyinVideoUrl(Dictionary<string, object> video)
        {
            if (video == null) return null;
            var bitRates = DGet(video, "bit_rate") as object[];
            if (bitRates == null) return null;
            string best = null;
            long bestRate = -1;
            long bestArea = -1;
            foreach (object entry in bitRates)
            {
                var bitRate = entry as Dictionary<string, object>;
                if (bitRate == null) continue;
                // DASH entries are video-only adaptation streams; a plain
                // HTTP download of their play_addr loses the audio track.
                string format = DGetString(bitRate, "format") ?? "";
                if (string.Equals(format, "dash", StringComparison.OrdinalIgnoreCase)) continue;
                var play = DGetDict(bitRate, "play_addr");
                string url = FirstDouyinUrl(DGet(play, "url_list"));
                if (string.IsNullOrEmpty(url)) continue;
                long rate = DGetLong(bitRate, "bit_rate");
                long width = DGetLong(play, "width");
                long height = DGetLong(play, "height");
                if (width == 0) width = DGetLong(bitRate, "width");
                if (height == 0) height = DGetLong(bitRate, "height");
                long area = width * height;
                if (area > bestArea || (area == bestArea && rate > bestRate))
                {
                    best = url;
                    bestArea = area;
                    bestRate = rate;
                }
            }
            return best;
        }

        private static string PickRawDouyinPlayUrl(Dictionary<string, object> video)
        {
            if (video == null) return null;
            string url = FirstDouyinUrl(DGet(DGetDict(video, "play_addr"), "url_list"));
            if (string.IsNullOrEmpty(url))
                url = FirstDouyinUrl(DGet(DGetDict(video, "download_addr"), "url_list"));
            return url;
        }

        private static string UpgradeDouyinFallbackUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return url;
            if (url.IndexOf("ratio=720p", StringComparison.OrdinalIgnoreCase) >= 0)
                return url.Replace("ratio=720p", "ratio=4k");
            return url;
        }

        private static string CleanDouyinPlayUrl(string url)
        {
            return url == null ? null : url.Replace("/playwm/", "/play/");
        }

        private static string FirstDouyinUrl(object urlsObj)
        {
            var urls = urlsObj as object[];
            if (urls == null) return null;
            foreach (object value in urls)
            {
                string text = value as string;
                if (!string.IsNullOrEmpty(text)) return text;
            }
            return null;
        }

        private static long DGetLong(Dictionary<string, object> dict, string key)
        {
            object value = DGet(dict, key);
            if (value == null) return 0;
            if (value is long) return (long)value;
            if (value is int) return (int)value;
            if (value is double) return (long)(double)value;
            long parsed;
            if (value is string && long.TryParse((string)value, out parsed)) return parsed;
            return 0;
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
