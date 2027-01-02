using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Web.Script.Serialization;
using QRCoder;

namespace WindCatch
{
    public class BilibiliQrInfo
    {
        public string Url;
        public string Key;
        public CookieContainer Cookies;
        public string Error;
    }

    public class BilibiliQrPoll
    {
        public bool Scanned;
        public bool Expired;
        public string Cookie;
        public string Username;
        public string Error;
    }

    public static partial class Engine
    {
        private static readonly string[] BilibiliCookieNames = new[] {
            "SESSDATA", "bili_jct", "DedeUserID", "DedeUserID__ckMd5",
            "buvid3", "buvid4", "b_nut", "sid"
        };

        public static BilibiliQrInfo RequestBilibiliQrLogin()
        {
            var info = new BilibiliQrInfo();
            try
            {
                var handler = new HttpClientHandler();
                handler.CookieContainer = new CookieContainer();
                handler.UseCookies = true;
                handler.AllowAutoRedirect = true;
                handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                info.Cookies = handler.CookieContainer;
                using (var client = new HttpClient(handler))
                {
                    client.Timeout = TimeSpan.FromSeconds(30);
                    string url = "https://passport.bilibili.com/x/passport-login/web/qrcode/generate?source=main-fe-header&go_url="
                        + Uri.EscapeDataString("https://www.bilibili.com/");
                    string body = GetBilibiliText(client, url, "https://www.bilibili.com/");
                    var root = new JavaScriptSerializer().DeserializeObject(body) as Dictionary<string, object>;
                    if (root == null) throw new InvalidOperationException("B 站没有返回二维码数据。");
                    int code = (int)DGetLong(root, "code");
                    if (code != 0)
                    {
                        string message = DGetString(root, "message") ?? "";
                        throw new InvalidOperationException(string.IsNullOrEmpty(message)
                            ? "B 站获取二维码失败（" + code + "）。" : message);
                    }
                    var data = DGetDict(root, "data");
                    if (data == null) throw new InvalidOperationException("B 站没有返回二维码。");
                    info.Url = DGetString(data, "url") ?? "";
                    info.Key = DGetString(data, "qrcode_key") ?? "";
                    if (string.IsNullOrEmpty(info.Url) || string.IsNullOrEmpty(info.Key))
                        throw new InvalidOperationException("B 站没有返回有效的二维码。");
                }
            }
            catch (Exception ex)
            {
                info.Error = ex.Message;
            }
            return info;
        }

        public static BilibiliQrPoll PollBilibiliQrLogin(BilibiliQrInfo info)
        {
            var result = new BilibiliQrPoll();
            if (info == null || string.IsNullOrEmpty(info.Key) || info.Cookies == null)
            {
                result.Error = "B 站登录会话无效，请刷新二维码。";
                return result;
            }
            try
            {
                var handler = new HttpClientHandler();
                handler.CookieContainer = info.Cookies;
                handler.UseCookies = true;
                handler.AllowAutoRedirect = true;
                handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                using (var client = new HttpClient(handler))
                {
                    client.Timeout = TimeSpan.FromSeconds(25);
                    string url = "https://passport.bilibili.com/x/passport-login/web/qrcode/poll?qrcode_key="
                        + Uri.EscapeDataString(info.Key) + "&source=main-fe-header";
                    string body = GetBilibiliText(client, url, "https://www.bilibili.com/");
                    var root = new JavaScriptSerializer().DeserializeObject(body) as Dictionary<string, object>;
                    if (root == null) throw new InvalidOperationException("B 站没有返回扫码状态。");
                    int topCode = (int)DGetLong(root, "code");
                    if (topCode != 0)
                    {
                        string message = DGetString(root, "message") ?? "";
                        throw new InvalidOperationException(string.IsNullOrEmpty(message)
                            ? "B 站扫码状态查询失败（" + topCode + "）。" : message);
                    }
                    var data = DGetDict(root, "data");
                    int state = data == null ? 0 : (int)DGetLong(data, "code");
                    if (state == 86101) return result;
                    if (state == 86090)
                    {
                        result.Scanned = true;
                        return result;
                    }
                    if (state == 86038)
                    {
                        result.Expired = true;
                        return result;
                    }
                    if (state != 0) throw new InvalidOperationException("B 站扫码状态异常（" + state + "）。");

                    string loginUrl = DGetString(data, "url") ?? "";
                    AddBilibiliCookiesFromQuery(info.Cookies, loginUrl);
                    if (string.IsNullOrEmpty(BilibiliCookie(info.Cookies, "SESSDATA")) && !string.IsNullOrEmpty(loginUrl))
                    {
                        // Newer passport responses hand out a cross-domain ticket URL;
                        // following it lets the shared cookie jar receive Set-Cookie.
                        try { GetBilibiliText(client, loginUrl, "https://www.bilibili.com/"); } catch { }
                        AddBilibiliCookiesFromQuery(info.Cookies, loginUrl);
                    }
                    string cookie = BilibiliCookieHeader(info.Cookies);
                    if (string.IsNullOrEmpty(cookie) || !cookie.Contains("SESSDATA="))
                        throw new InvalidOperationException("B 站登录完成，但没有收到 SESSDATA，请重新扫码。");
                    string nav = GetBilibiliText(client, "https://api.bilibili.com/x/web-interface/nav", "https://www.bilibili.com/");
                    var navRoot = new JavaScriptSerializer().DeserializeObject(nav) as Dictionary<string, object>;
                    var navData = navRoot == null ? null : DGetDict(navRoot, "data");
                    if (navData == null || !(DGet(navData, "isLogin") is bool && (bool)DGet(navData, "isLogin")))
                        throw new InvalidOperationException("B 站 Cookie 未通过登录校验，请重新扫码。");
                    result.Cookie = cookie;
                    result.Username = DGetString(navData, "uname") ?? "";
                    return result;
                }
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
            }
            return result;
        }

        public static byte[] CreateBilibiliQrPng(string text)
        {
            QRCodeGenerator generator = new QRCodeGenerator();
            QRCodeData data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.L);
            PngByteQRCode png = new PngByteQRCode(data);
            return png.GetGraphic(20);
        }

        private static string GetBilibiliText(HttpClient client, string url, string referer)
        {
            using (var request = new HttpRequestMessage(HttpMethod.Get, url))
            {
                request.Headers.TryAddWithoutValidation("User-Agent",
                    "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
                request.Headers.TryAddWithoutValidation("Referer", referer);
                request.Headers.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
                using (var response = client.SendAsync(request).Result)
                {
                    string body = response.Content.ReadAsStringAsync().Result;
                    if (!response.IsSuccessStatusCode)
                        throw new InvalidOperationException("B 站接口返回 HTTP " + (int)response.StatusCode);
                    return body;
                }
            }
        }

        private static void AddBilibiliCookiesFromQuery(CookieContainer cookies, string url)
        {
            if (cookies == null || string.IsNullOrEmpty(url)) return;
            try
            {
                var uri = new Uri(url);
                string query = uri.Query;
                if (string.IsNullOrEmpty(query)) return;
                if (query.StartsWith("?")) query = query.Substring(1);
                foreach (string part in query.Split('&'))
                {
                    int eq = part.IndexOf('=');
                    if (eq <= 0) continue;
                    string name = Uri.UnescapeDataString(part.Substring(0, eq));
                    string value = Uri.UnescapeDataString(part.Substring(eq + 1));
                    bool known = false;
                    foreach (string candidate in BilibiliCookieNames)
                    {
                        if (string.Equals(candidate, name, StringComparison.Ordinal)) { known = true; break; }
                    }
                    if (!known || value.Length == 0) continue;
                    cookies.Add(new Uri("https://www.bilibili.com/"), new Cookie(name, value, "/", ".bilibili.com"));
                }
            }
            catch { }
        }

        private static string BilibiliCookie(CookieContainer cookies, string name)
        {
            try
            {
                foreach (Cookie cookie in cookies.GetCookies(new Uri("https://www.bilibili.com/")))
                {
                    if (string.Equals(cookie.Name, name, StringComparison.Ordinal)) return cookie.Value;
                }
            }
            catch { }
            return "";
        }

        private static string BilibiliCookieHeader(CookieContainer cookies)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                foreach (Cookie cookie in cookies.GetCookies(new Uri("https://www.bilibili.com/")))
                {
                    if (!string.IsNullOrEmpty(cookie.Name) && !values.ContainsKey(cookie.Name))
                        values[cookie.Name] = cookie.Value;
                }
            }
            catch { }
            var builder = new StringBuilder();
            foreach (string name in BilibiliCookieNames)
            {
                string value;
                if (!values.TryGetValue(name, out value)) continue;
                if (builder.Length > 0) builder.Append("; ");
                builder.Append(name).Append('=').Append(value);
            }
            if (builder.Length == 0)
            {
                foreach (KeyValuePair<string, string> pair in values)
                {
                    if (builder.Length > 0) builder.Append("; ");
                    builder.Append(pair.Key).Append('=').Append(pair.Value);
                }
            }
            return builder.ToString();
        }
    }
}
