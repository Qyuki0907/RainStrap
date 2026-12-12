using System;
using System.Collections.Generic;
using System.Globalization;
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
    internal sealed class MusicKugou
    {
        private const string LoginHost = "https://login-user.kugou.com";
        private const string Gateway = "https://gateway.kugou.com";
        private const string CloudRouter = "cloudlist.service.kugou.com";
        private const string WebSignature = "NVPh5oo715z5DIWAeQlhMDsWXXQV4hwt";
        private const string AppSignature = "OIlwieks28dk2k092lksi2UIkp";
        private const string Provider = "Kugou";
        private const int PageSize = 50;
        private readonly MusicCookieStore sessions;

        internal MusicKugou(string folder)
        {
            sessions = new MusicCookieStore(Path.Combine(folder, "KugouAccount"));
        }

        internal sealed class Session
        {
            internal readonly string Id, Token, Name, Mid;

            internal Session(string id, string token, string name, string mid)
            {
                Id = id;
                Token = token;
                Name = name;
                Mid = mid;
            }
        }

        internal sealed class Qr
        {
            internal readonly string Key, Mid;
            internal readonly byte[] Image;

            internal Qr(string key, string mid, byte[] image)
            {
                Key = key;
                Mid = mid;
                Image = image;
            }
        }

        internal Session SavedSession()
        {
            try
            {
                var values = MusicCookieStore.Parse(sessions.Read(Provider));
                string id, token, mid, name;
                if (!values.TryGetValue("userid", out id) || !values.TryGetValue("token", out token) || !values.TryGetValue("mid", out mid)) return null;
                values.TryGetValue("nickname", out name);
                return MakeSession(id, token, Uri.UnescapeDataString(name ?? ""), mid);
            }
            catch (InvalidDataException) { return null; }
        }

        internal void SaveSession(Session session)
        {
            sessions.Save(Provider, "userid=" + session.Id + "; token=" + session.Token +
                "; mid=" + session.Mid + "; nickname=" + Uri.EscapeDataString(session.Name));
        }

        private static Session MakeSession(string id, string token, string name, string mid)
        {
            if (!Digits(id) || id == "0" || !Digits(mid) || !Regex.IsMatch(token, @"\A[A-Za-z0-9._~%+=/-]{1,4096}\z")) return null;
            return new Session(id, token, Caption(name, 80), mid);
        }

        internal static async Task<Qr> CreateQr(CancellationToken token)
        {
            string mid = BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(), 0).ToString(CultureInfo.InvariantCulture);
            var data = await Call(LoginHost, "/v2/qrcode", mid, null, new Dictionary<string, string> {
                { "appid", "1001" }, { "type", "1" }, { "plat", "4" }, { "srcappid", "2919" },
                { "qrcode_txt", "https://h5.kugou.com/apps/loginQRCode/html/index.html?appid=1005&" }
            }, null, null, token);
            string key = Field(data, "qrcode");
            const string prefix = "data:image/png;base64,";
            string image = Field(data, "qrcode_img");
            if (!Regex.IsMatch(key, @"\A[A-Za-z0-9_-]{1,128}\z") || !image.StartsWith(prefix, StringComparison.Ordinal) || image.Length > 131072)
                throw new IOException("酷狗暂未返回有效二维码。");
            return new Qr(key, mid, Convert.FromBase64String(image.Substring(prefix.Length)));
        }

        internal static async Task<Tuple<string, Session>> PollQr(Qr qr, CancellationToken token)
        {
            var data = await Call(LoginHost, "/v2/get_userinfo_qrcode", qr.Mid, null, new Dictionary<string, string> {
                { "plat", "4" }, { "srcappid", "2919" }, { "qrcode", qr.Key }
            }, null, null, token);
            string status = Field(data, "status");
            if (status != "4") return Tuple.Create(status, (Session)null);
            var session = MakeSession(Field(data, "userid"), Field(data, "token"),
                First(Field(data, "nickname"), Field(data, "nick_name")), qr.Mid);
            if (session == null) throw new IOException("酷狗未返回可用的登录信息。");
            return Tuple.Create(status, session);
        }

        internal async Task<MusicPlaylist[]> Playlists(Session session, CancellationToken token)
        {
            var lists = new List<MusicPlaylist>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int page = 1; page <= 40; page++)
            {
                var data = await Call(Gateway, "/v7/get_all_list", session.Mid, session,
                    new Dictionary<string, string> { { "plat", "1" } },
                    new { userid = session.Id, token = session.Token, total_ver = 979, type = 2, page, pagesize = PageSize }, CloudRouter, token);
                var rows = Rows(data, "info", "data", "list", "lists", "playlist", "playlists", "songlist");
                int previous = lists.Count;
                lists.AddRange(rows.Select(ParsePlaylist).Where(item => item != null && seen.Add(item.Id)));
                if (LastPage(data, rows.Length, page) || previous == lists.Count) break;
            }
            return lists.ToArray();
        }

        internal async Task<List<MusicTrack>> Tracks(string id, CancellationToken token)
        {
            var session = SavedSession();
            if (session == null) throw new IOException("请先扫码登录酷狗音乐。");
            var tracks = new List<MusicTrack>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int page = 1; page <= 200; page++)
            {
                object data;
                if (Digits(id))
                {
                    data = await Call(Gateway, "/v4/get_list_all_file", session.Mid, session, new Dictionary<string, string>(),
                        new { listid = id, userid = session.Id, area_code = 1, show_relate_goods = 0, pagesize = PageSize,
                            allplatform = 1, show_cover = 1, type = 0, token = session.Token, page }, CloudRouter, token);
                }
                else
                {
                    data = await Call(Gateway, "/pubsongs/v2/get_other_list_file_nofilt", session.Mid, session,
                        new Dictionary<string, string> { { "area_code", "1" }, { "begin_idx", Number((page - 1) * PageSize) },
                            { "plat", "1" }, { "type", "1" }, { "mode", "1" }, { "personal_switch", "1" },
                            { "extend_fields", "abtags,hot_cmt,popularization" }, { "pagesize", Number(PageSize) }, { "global_collection_id", id } },
                        null, null, token);
                }
                var rows = Rows(data, "songs", "files", "info", "list", "lists", "songlist", "data");
                tracks.AddRange(rows.Select(ParseTrack).Where(track => track != null && seen.Add(track.Id)));
                if (LastPage(data, rows.Length, page)) break;
            }
            return tracks;
        }

        internal async Task<MusicResolved> Resolve(MusicTrack track, CancellationToken token)
        {
            var session = SavedSession();
            if (session == null) return null;
            var hash = track.Id.ToLowerInvariant();
            if (!Regex.IsMatch(hash, @"\A[0-9a-f]{32}\z")) return null;
            var data = await Call(Gateway, "/v5/url", session.Mid, session, new Dictionary<string, string> {
                { "hash", hash }, { "album_id", Digits(track.AlbumId) ? track.AlbumId : "0" },
                { "album_audio_id", Digits(track.AlbumAudioId) ? track.AlbumAudioId : "0" }, { "area_code", "1" },
                { "ssa_flag", "is_fromtrack" }, { "version", "11430" }, { "page_id", "151369488" }, { "quality", "128" },
                { "behavior", "play" }, { "pid", "2" }, { "cmd", "26" }, { "pidversion", "3001" }, { "IsFreePart", "0" },
                { "ppage_id", "463467626,350369493,788954147" }, { "cdnBackup", "1" }, { "module", "" }, { "clientver", "11430" },
                { "key", Md5(hash + "57ae12eb6890223e355ccfcb74edf70d1005" + session.Mid + session.Id) }
            }, null, "trackercdn.kugou.com", token);
            if (IsPreview(data)) throw new IOException("酷狗当前只授予试听权限。请检查账号是否拥有此歌曲的播放权限。");
            var audio = AudioUri(data);
            if (audio == null) throw new IOException("酷狗未授权播放这首歌，请检查登录状态和歌曲权限。");
            string lyrics = "";
            if (File.Exists(track.LyricFile)) lyrics = MusicLyrics.Read(track.LyricFile);
            else
            {
                using (var lookup = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    lookup.CancelAfter(2200);
                    try
                    {
                        var detail = await MusicOfficialTransport.Json(Provider, "https://wwwapi.kugou.com/yy/index.php?r=play/getdata&hash=" +
                            hash + "&mid=" + session.Mid, "", null, lookup.Token);
                        lyrics = Field(MusicNetwork.At(detail, "data"), "lyrics");
                        if (String.IsNullOrEmpty(track.Cover)) track.Cover = Cover(Field(MusicNetwork.At(detail, "data"), "img"));
                    }
                    catch (IOException) { token.ThrowIfCancellationRequested(); }
                    catch (OperationCanceledException) { token.ThrowIfCancellationRequested(); }
                }
            }
            token.ThrowIfCancellationRequested();
            var relay = new MusicStreamRelay(audio, ".mp3", MusicOfficialTransport.Home(Provider));
            return new MusicResolved { Track = track, Audio = relay.Address, Lyrics = lyrics, Relay = relay };
        }

        private static bool IsPreview(object data)
        {
            return Field(data, "is_free_part") == "1" || String.Equals(Field(data, "is_free_part"), "true", StringComparison.OrdinalIgnoreCase) ||
                Field(data, "isFreePart") == "1" || Field(data, "IsFreePart") == "1" ||
                Field(data, "is_preview") == "1" || Field(data, "is_trial") == "1";
        }

        private static Uri AudioUri(object data)
        {
            foreach (string name in new[] { "url", "play_url", "backupUrl", "backup_url" })
            {
                var value = MusicNetwork.At(data, name);
                IEnumerable<string> addresses = value is string ? new[] { (string)value } : MusicNetwork.Array(value).Select(MusicNetwork.Text);
                foreach (string address in addresses)
                {
                    Uri uri;
                    if (!Uri.TryCreate(address, UriKind.Absolute, out uri) || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
                        !(uri.Host.EndsWith(".kugou.com", StringComparison.Ordinal) || uri.Host.EndsWith(".kgimg.com", StringComparison.Ordinal))) continue;
                    if (uri.Scheme == Uri.UriSchemeHttps) return uri;
                    if (uri.Scheme == Uri.UriSchemeHttp) return new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri;
                }
            }
            return null;
        }

        private static MusicPlaylist ParsePlaylist(object item)
        {
            string globalId = First(Field(item, "global_collection_id"), Field(item, "list_create_gid"));
            string listId = First(Field(item, "listid"), Field(item, "id"));
            bool useGlobal = Regex.IsMatch(globalId, @"\Acollection_[A-Za-z0-9_-]{1,112}\z") &&
                !(Digits(listId) && (Field(item, "is_mine") == "1" || Field(item, "is_pri") == "1"));
            string id = useGlobal ? globalId : listId;
            string name = Caption(First(Field(item, "name"), Field(item, "specialname"), Field(item, "listname"), Field(item, "list_name")), 120);
            if ((!useGlobal && !Digits(id)) || name.Length == 0) return null;
            return new MusicPlaylist { Id = id, Name = name, RemoteCover = Cover(First(Field(item, "pic"), Field(item, "cover"), Field(item, "imgurl"))) };
        }

        private static MusicTrack ParseTrack(object song)
        {
            var audio = MusicNetwork.At(song, "audio_info");
            string hash = First(Field(song, "hash"), Field(audio, "hash"));
            if (!Regex.IsMatch(hash, @"\A[0-9a-fA-F]{32}\z")) return null;
            var artists = MusicNetwork.Array(MusicNetwork.At(song, "singerinfo")).Select(item => Field(item, "name")).Where(name => name.Length != 0);
            string artist = First(String.Join(" / ", artists), Field(song, "singername"), Field(song, "author_name"));
            string title = First(Field(song, "songname"), Field(song, "name"), Field(song, "filename"), Field(audio, "audio_name"), hash);
            int separator = title.IndexOf(" - ", StringComparison.Ordinal);
            if (separator > 0 && (artist.Length == 0 || title.StartsWith(artist + " - ", StringComparison.Ordinal)))
            {
                if (artist.Length == 0) artist = title.Substring(0, separator);
                title = title.Substring(separator + 3);
            }
            string album = First(Field(MusicNetwork.At(song, "albuminfo"), "name"), Field(song, "album_name"));
            string albumId = First(Field(song, "album_id"), Field(MusicNetwork.At(song, "albuminfo"), "id"));
            string albumAudioId = First(Field(song, "mixsongid"), Field(song, "album_audio_id"), Field(song, "add_mixsongid"));
            return new MusicTrack { Provider = Provider, Id = hash, Title = Caption(title, 1000), Artist = Caption(First(artist, "未知歌手"), 1000),
                Album = Caption(album, 1000), AlbumId = Digits(albumId) ? albumId : "", AlbumAudioId = Digits(albumAudioId) ? albumAudioId : "",
                Cover = Cover(First(Field(song, "cover"), Field(song, "pic"), Field(MusicNetwork.At(song, "trans_param"), "union_cover"))) };
        }

        private static object[] Rows(object data, params string[] keys)
        {
            if (data is System.Collections.IList) return MusicNetwork.Array(data);
            foreach (string key in keys)
            {
                var rows = MusicNetwork.At(data, key);
                if (rows is System.Collections.IList) return MusicNetwork.Array(rows);
            }
            if (First(Field(data, "count"), Field(data, "total")) == "0") return new object[0];
            throw new IOException("酷狗暂未返回可读取的歌单数据。");
        }

        private static bool LastPage(object data, int rows, int page)
        {
            int total;
            return rows == 0 || (Int32.TryParse(First(Field(data, "count"), Field(data, "total")), out total)
                ? (page - 1) * PageSize + rows >= total : rows < PageSize);
        }

        private static string Cover(string address)
        {
            address = address.Replace("{size}", "480");
            Uri uri;
            if (address.Length > 8192 || !Uri.TryCreate(address.StartsWith("//") ? "https:" + address : address, UriKind.Absolute, out uri) ||
                uri.UserInfo.Length != 0 || !uri.IsDefaultPort ||
                !(uri.Host.EndsWith(".kugou.com", StringComparison.Ordinal) || uri.Host.EndsWith(".kgimg.com", StringComparison.Ordinal))) return "";
            if (uri.Scheme == "https") return uri.AbsoluteUri;
            return uri.Scheme == "http" ? new UriBuilder(uri) { Scheme = "https", Port = -1 }.Uri.AbsoluteUri : "";
        }

        private static async Task<object> Call(string origin, string route, string mid, Session session, Dictionary<string, string> fields,
            object payload, string router, CancellationToken token)
        {
            var parameters = new Dictionary<string, string> { { "dfid", "-" }, { "uuid", "-" }, { "mid", mid },
                { "appid", "1005" }, { "clientver", "20489" }, { "clienttime", Number(DateTimeOffset.UtcNow.ToUnixTimeSeconds()) } };
            if (session != null) { parameters["userid"] = session.Id; parameters["token"] = session.Token; }
            foreach (var field in fields) parameters[field.Key] = field.Value;
            string body = payload == null ? null : new JavaScriptSerializer().Serialize(payload);
            string salt = origin == LoginHost ? WebSignature : AppSignature;
            string raw = String.Concat(parameters.OrderBy(field => field.Key, StringComparer.Ordinal).Select(field => field.Key + "=" + field.Value));
            parameters["signature"] = Md5(salt + raw + body + salt);
            string query = String.Join("&", parameters.Select(field => field.Key + "=" + Uri.EscapeDataString(field.Value)));
            var uri = new Uri(origin + route + "?" + query);
            var response = await Task.Run(() => {
                token.ThrowIfCancellationRequested();
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var request = MusicOfficialTransport.Create(Provider, uri, "", body);
                request.Headers["dfid"] = parameters["dfid"];
                request.Headers["mid"] = mid;
                request.Headers["clienttime"] = parameters["clienttime"];
                if (router != null) request.Headers["x-router"] = router;
                try { return MusicOfficialTransport.Read(request, body, token); }
                catch (IOException) { throw new IOException("酷狗连接失败，请稍后重试。"); }
            }, token);
            string status = Field(response, "status");
            string code = Field(response, "error_code");
            if (status == "0" || (code.Length != 0 && code != "0"))
                throw new IOException(route == "/v5/url" ? "酷狗未授权播放这首歌，请检查登录状态和歌曲权限。" : "酷狗暂未返回数据，请检查网络或重新扫码。");
            return MusicNetwork.At(response, "data") ?? response;
        }

        private static string Md5(string input)
        {
            using (var hash = MD5.Create())
                return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(input))).Replace("-", "").ToLowerInvariant();
        }

        private static string Field(object data, string name) { return MusicNetwork.Text(MusicNetwork.At(data, name)); }
        private static string First(params string[] values) { return values.FirstOrDefault(value => !String.IsNullOrWhiteSpace(value)) ?? ""; }
        private static string Number(long value) { return value.ToString(CultureInfo.InvariantCulture); }
        private static bool Digits(string value) { return value != null && Regex.IsMatch(value, @"\A[0-9]{1,30}\z"); }
        private static string Caption(string value, int max)
        {
            string text = WebUtility.HtmlDecode(value).Trim();
            return text.Length > max ? text.Substring(0, max) : text;
        }
    }
}
