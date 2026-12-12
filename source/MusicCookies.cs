using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace RainStrap
{
    internal sealed class MusicCookieStore
    {
        private readonly string folder;
        private static byte[] Entropy(string provider) { return Encoding.UTF8.GetBytes("RainStrap.MusicCookie.v1." + provider); }
        internal MusicCookieStore(string dataFolder) { folder = Path.GetFullPath(dataFolder); }
        private string FileFor(string provider)
        {
            if (!new[] { "Netease", "QQ", "Kugou" }.Contains(provider)) throw new ArgumentException("不支持的音乐平台。");
            return Path.Combine(folder, "music-cookie-" + provider + ".bin");
        }
        internal bool Exists(string provider) { return File.Exists(FileFor(provider)); }
        internal static string Normalize(string input)
        {
            input = (input ?? "").Trim();
            if (input.Length == 0 || input.Length > 32768 || input.Any(character => character < 32 || character > 126) || input.StartsWith("[") || input.StartsWith("{"))
                throw new ArgumentException("请粘贴 Cookie-Editor 导出的 Header String（非 JSON），最大 32 KB。");
            var parts = new List<string>(); var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in input.Split(';')) {
                if (String.IsNullOrWhiteSpace(entry)) continue;
                int split = entry.IndexOf('=');
                if (split <= 0) throw new ArgumentException("Cookie 格式应为 name=value; name2=value2，请重新导出 Header String。");
                string name = entry.Substring(0, split).Trim(), value = entry.Substring(split + 1).Trim();
                if (!Regex.IsMatch(name, "^[!#$%&'*+.^_`|~0-9A-Za-z-]+$") || value.IndexOf('"') >= 0 || value.IndexOf('\\') >= 0 || !names.Add(name))
                    throw new ArgumentException("Cookie 格式无效或存在重复字段，请从对应平台重新导出。");
                parts.Add(name + "=" + value);
            }
            if (parts.Count == 0) throw new ArgumentException("Cookie 不能为空。");
            return String.Join("; ", parts);
        }
        internal static Dictionary<string, string> Parse(string input)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!String.IsNullOrEmpty(input)) foreach (string pair in Normalize(input).Split(';')) { int split = pair.IndexOf('='); result[pair.Substring(0, split).Trim()] = pair.Substring(split + 1).Trim(); }
            return result;
        }
        internal static string Value(string input, params string[] names)
        { var fields = Parse(input); foreach (string name in names) { string value; if (fields.TryGetValue(name, out value) && value.Length > 0) return value; } return ""; }
        internal string Read(string provider)
        {
            string path = FileFor(provider); if (!File.Exists(path)) return "";
            byte[] clear = null;
            try {
                if (new FileInfo(path).Length > 131072) throw new InvalidDataException();
                clear = ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy(provider), DataProtectionScope.CurrentUser);
                return Normalize(Encoding.UTF8.GetString(clear));
            } catch (Exception) { throw new InvalidDataException("登录 Cookie 无法由当前 Windows 用户解密，请在“音乐源 → 登录 Cookie”重新导入。原文件已保留。"); }
            finally { if (clear != null) Array.Clear(clear, 0, clear.Length); }
        }
        internal void Save(string provider, string input)
        {
            string path = FileFor(provider), temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            byte[] clear = Encoding.UTF8.GetBytes(Normalize(input));
            try {
                byte[] encrypted = ProtectedData.Protect(clear, Entropy(provider), DataProtectionScope.CurrentUser);
                Directory.CreateDirectory(folder); File.WriteAllBytes(temp, encrypted);
                if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
            } finally { Array.Clear(clear, 0, clear.Length); if (File.Exists(temp)) File.Delete(temp); }
        }
        internal void Clear(string provider) { string path = FileFor(provider); if (File.Exists(path)) File.Delete(path); }
    }

    internal static class MusicOfficialTransport
    {
        internal static bool Allowed(string provider, Uri uri)
        {
            if (uri == null || uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0) return false;
            return provider == "Netease" ? uri.Host == "music.163.com" : provider == "QQ" ? uri.Host == "u.y.qq.com" || uri.Host == "c.y.qq.com" :
                provider == "Kugou" && (uri.Host == "wwwapi.kugou.com" || uri.Host == "www.kugou.com" ||
                    uri.Host == "login-user.kugou.com" || uri.Host == "gateway.kugou.com");
        }
        internal static HttpWebRequest Create(string provider, Uri uri, string cookie, string body)
        {
            if (!Allowed(provider, uri)) throw new InvalidOperationException("登录信息只能发送到对应音乐平台的 HTTPS 官方接口。");
            var request = (HttpWebRequest)WebRequest.Create(uri);
            request.Method = body == null ? "GET" : "POST"; request.ContentType = "application/json; charset=utf-8";
            request.AllowAutoRedirect = false; request.Timeout = 12000; request.ReadWriteTimeout = 12000;
            request.UserAgent = "Mozilla/5.0 RainStrap/2.13";
            request.Referer = Home(provider); request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            request.KeepAlive = false;
            if (!String.IsNullOrEmpty(cookie)) request.Headers[HttpRequestHeader.Cookie] = MusicCookieStore.Normalize(cookie);
            return request;
        }
        internal static string Home(string provider) { return provider == "Netease" ? "https://music.163.com/" : provider == "QQ" ? "https://y.qq.com/" : "https://www.kugou.com/"; }
        internal static Task<object> Json(string provider, string url, string cookie, string body, CancellationToken token)
        {
            return Task.Run(() => {
                token.ThrowIfCancellationRequested(); ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                var request = Create(provider, new Uri(url), cookie, body);
                return Read(request, body, token);
            }, token);
        }
        internal static object Read(HttpWebRequest request, string body, CancellationToken token)
        {
            using (token.Register(request.Abort)) {
                try {
                    if (body != null) { byte[] payload = Encoding.UTF8.GetBytes(body); try { request.ContentLength = payload.Length; using (var stream = request.GetRequestStream()) stream.Write(payload, 0, payload.Length); } finally { Array.Clear(payload, 0, payload.Length); } }
                    using (var response = (HttpWebResponse)request.GetResponse()) {
                        if ((int)response.StatusCode >= 300 && (int)response.StatusCode < 400) throw new IOException("官方登录接口发生重定向，已停止发送登录信息，请重新导入对应平台的 Cookie。");
                        if (response.ContentLength > 2097152) throw new InvalidDataException();
                        using (var stream = response.GetResponseStream()) using (var buffer = new MemoryStream()) {
                            var block = new byte[8192]; int count;
                            while ((count = stream.Read(block, 0, block.Length)) > 0) { token.ThrowIfCancellationRequested(); if (buffer.Length + count > 2097152) throw new InvalidDataException(); buffer.Write(block, 0, count); }
                            return new JavaScriptSerializer { MaxJsonLength = 2097152, RecursionLimit = 64 }.DeserializeObject(Encoding.UTF8.GetString(buffer.ToArray()));
                        }
                    }
                } catch (OperationCanceledException) { throw; }
                catch (Exception) { token.ThrowIfCancellationRequested(); throw new IOException("平台官方接口未返回可用数据，请检查网络、Cookie 有效期及账号权限。登录信息未发送到其他网站。"); }
            }
        }
    }
}
