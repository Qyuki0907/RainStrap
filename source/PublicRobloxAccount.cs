using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace RainStrap
{
    internal sealed class PublicRobloxAccount
    {
        internal long Id;
        internal string Username, DisplayName;
        internal byte[] Avatar;
    }

    internal static class PublicRobloxAccounts
    {
        internal static Task<PublicRobloxAccount> LookupAsync(string input, CancellationToken cancellation)
        {
            input = (input ?? "").Trim();
            if (input.Length == 0 || input.Length > 24 || !Regex.IsMatch(input, "^[A-Za-z0-9_]+$")) throw new ArgumentException("请输入 Roblox 用户名或数字用户 ID，不是显示名称。");
            return Task.Run(delegate {
                cancellation.ThrowIfCancellationRequested(); long userId;
                var json = new JavaScriptSerializer { MaxJsonLength = 1048576 };
                if (!Int64.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out userId)) {
                    var names = ReadJson("https://users.roblox.com/v1/usernames/users", json.Serialize(new { usernames = new[] { input }, excludeBannedUsers = false }), cancellation);
                    object data; var rows = names.TryGetValue("data", out data) ? data as object[] : null;
                    if (rows == null || rows.Length == 0) throw new InvalidDataException("没有找到这个 Roblox 用户名。");
                    var item = rows[0] as Dictionary<string, object>;
                    if (item == null || !TryId(item, "id", out userId)) throw new InvalidDataException("账号查询返回了无效用户 ID。");
                }
                if (userId <= 0) throw new ArgumentException("用户 ID 必须大于 0。");
                string id = userId.ToString(CultureInfo.InvariantCulture);
                var profile = ReadJson("https://users.roblox.com/v1/users/" + id, null, cancellation);
                var account = ParseProfile(profile, userId);
                try {
                    account.Avatar = ReadAvatar(userId, false, cancellation);
                }
                catch (WebException) { }
                catch (IOException) { }
                cancellation.ThrowIfCancellationRequested(); return account;
            }, cancellation);
        }

        internal static byte[] ReadAvatar(long userId, bool fullBody, CancellationToken cancellation)
        {
            string id = userId.ToString(CultureInfo.InvariantCulture);
            string endpoint = fullBody ? "avatar?userIds=" + id + "&size=420x420" : "avatar-headshot?userIds=" + id + "&size=150x150";
            var thumbnail = ReadJson("https://thumbnails.roblox.com/v1/users/" + endpoint + "&format=Png&isCircular=false", null, cancellation);
            object data;
            var rows = thumbnail.TryGetValue("data", out data) ? data as object[] : null;
            var item = rows != null && rows.Length > 0 ? rows[0] as Dictionary<string, object> : null;
            long target;
            Uri image;
            if (item == null || !TryId(item, "targetId", out target) || target != userId || ReadString(item, "state") != "Completed" ||
                !Uri.TryCreate(ReadString(item, "imageUrl"), UriKind.Absolute, out image) || !IsAvatarAddress(image)) return null;
            return Request(image.AbsoluteUri, null, cancellation, 2097152);
        }

        internal static PublicRobloxAccount ParseProfile(Dictionary<string, object> document, long expected)
        {
            long id; string username = ReadString(document, "name"), display = ReadString(document, "displayName");
            if (!TryId(document, "id", out id) || id != expected || username.Length == 0 || username.Length > 40 || display.Length > 80)
                throw new InvalidDataException("官方接口返回的账号信息无效。");
            return new PublicRobloxAccount { Id = id, Username = username, DisplayName = display.Length == 0 ? username : display };
        }
        internal static bool IsAvatarAddress(Uri uri) { return uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo.Length == 0 && (uri.Host == "rbxcdn.com" || uri.Host.EndsWith(".rbxcdn.com", StringComparison.OrdinalIgnoreCase)); }
        private static bool TryId(Dictionary<string, object> values, string key, out long value)
        {
            object raw; value = 0; return values.TryGetValue(key, out raw) && Int64.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), out value) && value > 0;
        }
        private static string ReadString(Dictionary<string, object> values, string key) { object raw; return values.TryGetValue(key, out raw) ? raw as string ?? "" : ""; }
        private static Dictionary<string, object> ReadJson(string url, string body, CancellationToken cancellation)
        {
            var document = new JavaScriptSerializer { MaxJsonLength = 1048576 }.DeserializeObject(Encoding.UTF8.GetString(Request(url, body, cancellation, 1048576))) as Dictionary<string, object>;
            if (document == null) throw new InvalidDataException("账号接口返回格式无效。"); return document;
        }
        private static byte[] Request(string url, string body, CancellationToken cancellation, int maximum)
        {
            cancellation.ThrowIfCancellationRequested();
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(url); request.Method = body == null ? "GET" : "POST";
            request.Timeout = 10000; request.ReadWriteTimeout = 10000; request.AllowAutoRedirect = false; request.UserAgent = "RainStrap/2.2"; request.UseDefaultCredentials = false;
            using (cancellation.Register(request.Abort)) {
                if (body != null) {
                    byte[] content = Encoding.UTF8.GetBytes(body); request.ContentType = "application/json"; request.ContentLength = content.Length;
                    using (var stream = request.GetRequestStream()) stream.Write(content, 0, content.Length);
                }
                using (var response = (HttpWebResponse)request.GetResponse()) {
                    if (response.StatusCode != HttpStatusCode.OK || response.ContentLength > maximum) throw new InvalidDataException("账号接口响应无效或过大。");
                    using (var source = response.GetResponseStream()) using (var memory = new MemoryStream()) {
                        byte[] buffer = new byte[8192]; int read;
                        while ((read = source.Read(buffer, 0, buffer.Length)) > 0) {
                            cancellation.ThrowIfCancellationRequested();
                            if (memory.Length + read > maximum) throw new InvalidDataException("账号接口响应过大。"); memory.Write(buffer, 0, read);
                        }
                        return memory.ToArray();
                    }
                }
            }
        }
    }
}
