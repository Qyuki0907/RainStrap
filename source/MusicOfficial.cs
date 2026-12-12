using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace RainStrap
{
    internal static class MusicOfficial
    {
        private static object At(object root, params string[] keys) { return MusicNetwork.At(root, keys); }
        private static string Text(object value) { return MusicNetwork.Text(value); }
        private static string First(params object[] items) { return items.Select(Text).FirstOrDefault(value => !String.IsNullOrWhiteSpace(value)) ?? ""; }
        private static string Encode(object value) { return new JavaScriptSerializer().Serialize(value); }
        private static object Map(params object[] pairs) { var map = new Dictionary<string, object>(); for (int index = 0; index < pairs.Length; index += 2) map[(string)pairs[index]] = pairs[index + 1]; return map; }
        private static Task<object> Get(string provider, string url, string cookie, CancellationToken token)
        { return MusicOfficialTransport.Json(provider, url, cookie, null, token); }
        internal static async Task<List<MusicTrack>> SearchQQ(string query, CancellationToken token)
        {
            var data = await Get("QQ", "https://c.y.qq.com/soso/fcgi-bin/client_search_cp?w=" + Uri.EscapeDataString(query) + "&format=json&p=1&n=20", "", token);
            return MusicNetwork.ParseSearch("QQ", data);
        }
        internal static async Task<MusicResolved> Resolve(MusicTrack track, string cookie, CancellationToken token)
        {
            string id = Uri.EscapeDataString(track.Id), audio = "";
            var result = new MusicResolved { Track = track };
            if (track.Provider == "Netease") {
                var detail = await Get("Netease", "https://music.163.com/api/song/detail/?id=" + id + "&ids=%5B" + id + "%5D", cookie, token);
                var songs = MusicNetwork.ParseSearch("Netease", Map("songs", At(detail, "songs")));
                if (songs.Count > 0) { track.Title = songs[0].Title; track.Artist = songs[0].Artist; track.Album = songs[0].Album; track.Cover = songs[0].Cover; }
                var data = await Get("Netease", "https://music.163.com/api/song/enhance/player/url?ids=%5B" + id + "%5D&br=320000", cookie, token);
                var entries = MusicNetwork.Array(At(data, "data"));
                if (entries.Length > 0) {
                    if (At(entries[0], "freeTrialInfo") != null) throw new InvalidOperationException("网易云当前只授予试听权限。请确认账号会员、单曲购买及地区权限，或前往官方页面播放。");
                    audio = Text(At(entries[0], "url"));
                }
                try { var lyrics = await Get("Netease", "https://music.163.com/api/song/lyric?id=" + id + "&lv=1&kv=1&tv=-1", cookie, token); result.Lyrics = Text(At(lyrics, "lrc", "lyric")) + "\n" + Text(At(lyrics, "tlyric", "lyric")); } catch (Exception) { token.ThrowIfCancellationRequested(); }
            } else if (track.Provider == "QQ") {
                string uin = MusicCookieStore.Value(cookie, "qqmusic_uin", "uin", "wxuin").TrimStart('o');
                if (!Regex.IsMatch(uin, "^[0-9]{1,40}$")) uin = "0";
                string key = MusicCookieStore.Value(cookie, "qqmusic_key", "qm_keyst", "p_skey");
                string guid = DateTime.UtcNow.Ticks.ToString().Substring(3, 10);
                string body = Encode(Map("comm", Map("uin", uin, "authst", key, "format", "json", "ct", 24, "cv", 0), "req_0", Map("module", "vkey.GetVkeyServer", "method", "CgiGetVkey", "param", Map("guid", guid, "songmid", new[] { track.Id }, "songtype", new[] { 0 }, "uin", uin, "loginflag", 1, "platform", "20"))));
                var root = await MusicOfficialTransport.Json("QQ", "https://u.y.qq.com/cgi-bin/musicu.fcg", cookie, body, token);
                audio = QqAudio(root);
                try {
                    var lyrics = await Get("QQ", "https://c.y.qq.com/lyric/fcgi-bin/fcg_query_lyric_new.fcg?songmid=" + id + "&format=json&nobase64=1&g_tk=" + Gtk(key), cookie, token);
                    result.Lyrics = DecodeLyric(Text(At(lyrics, "lyric"))) + "\n" + DecodeLyric(Text(At(lyrics, "trans")));
                } catch (Exception) { token.ThrowIfCancellationRequested(); }
            } else if (track.Provider == "Kugou") {
                string mid = MusicCookieStore.Value(cookie, "kg_mid", "mid");
                if (mid.Length == 0) mid = Guid.NewGuid().ToString("N");
                string album = Regex.IsMatch(track.AlbumId ?? "", "^[0-9]{1,30}$") ? "&album_id=" + track.AlbumId : "";
                var root = await Get("Kugou", "https://wwwapi.kugou.com/yy/index.php?r=play/getdata&hash=" + id + album + "&mid=" + Uri.EscapeDataString(mid), cookie, token);
                audio = First(At(root, "data", "play_url"), At(root, "data", "play_backup_url"));
                if (Text(At(root, "data", "is_free_part")) == "1") throw new InvalidOperationException("酷狗当前只授予试听权限。请检查网页登录是否仍有效，以及账号是否拥有此歌曲的播放权限。");
                track.Cover = First(At(root, "data", "img"), track.Cover);
                result.Lyrics = Text(At(root, "data", "lyrics"));
            } else throw new InvalidOperationException("不支持的登录音乐平台。");
            if (String.IsNullOrWhiteSpace(audio)) throw new InvalidOperationException(MusicAddress.Name(track.Provider) + "未授权返回可播放地址。请检查 Cookie 是否过期、账号会员和歌曲权限；部分歌曲或网页登录接口可能暂不支持，可在官方页面确认。");
            result.Audio = MusicAddress.Media(audio);
            if (!String.IsNullOrWhiteSpace(track.LyricFile) && System.IO.File.Exists(track.LyricFile)) result.Lyrics = MusicLyrics.Read(track.LyricFile);
            token.ThrowIfCancellationRequested(); return result;
        }
        internal static string QqAudio(object root)
        {
            if (Text(At(root, "code")) != "0" || Text(At(root, "req_0", "code")) != "0") return "";
            var entries = MusicNetwork.Array(At(root, "req_0", "data", "midurlinfo"));
            var hosts = MusicNetwork.Array(At(root, "req_0", "data", "sip"));
            if (entries.Length == 0 || hosts.Length == 0) return "";
            string part = Text(At(entries[0], "purl")), host = Text(hosts[0]);
            if (part.Length == 0 || part.StartsWith("http", StringComparison.OrdinalIgnoreCase) || part.StartsWith("//")) return "";
            Uri address; if (!Uri.TryCreate(host, UriKind.Absolute, out address)) return "";
            return new Uri(address, part).AbsoluteUri;
        }
        internal static async Task<string> QqLyrics(MusicTrack track, CancellationToken token)
        {
            try
            {
                var data = await Get("QQ", "https://c.y.qq.com/lyric/fcgi-bin/fcg_query_lyric_new.fcg?songmid=" +
                    Uri.EscapeDataString(track.Id) + "&format=json&nobase64=1", "", token);
                return DecodeLyric(Text(At(data, "lyric"))) + "\n" + DecodeLyric(Text(At(data, "trans")));
            }
            catch (Exception) { token.ThrowIfCancellationRequested(); return ""; }
        }
        private static string DecodeLyric(string value)
        { if (value.Contains("[")) return value; try { return Encoding.UTF8.GetString(Convert.FromBase64String(value)); } catch (FormatException) { return ""; } }
        private static string Gtk(string key) { uint hash = 5381; foreach (char character in key) hash = unchecked(hash + (hash << 5) + character); return (hash & 0x7fffffff).ToString(); }
    }
}
