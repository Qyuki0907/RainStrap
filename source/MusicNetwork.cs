using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace RainStrap
{
    internal sealed class MusicResolved
    {
        internal MusicTrack Track;
        internal Uri Audio;
        internal string Lyrics = "";
        internal MusicStreamRelay Relay;
    }

    internal sealed class MusicSearchResult
    {
        internal readonly List<MusicTrack> Tracks = new List<MusicTrack>();
        internal string Summary = "";
    }

    // Native adapters: no upstream implementation or Electron runtime is embedded.
    internal static class MusicNetwork
    {
        internal static Task<byte[]> Bytes(Uri uri, CancellationToken token, int maximum)
        {
            return Task.Run(() => {
                token.ThrowIfCancellationRequested();
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                var request = (HttpWebRequest)WebRequest.Create(MusicAddress.Media(uri.AbsoluteUri));
                request.Timeout = 12000; request.ReadWriteTimeout = 12000;
                request.UserAgent = "Mozilla/5.0 RainStrap/2.11";
                request.Referer = uri.Host.EndsWith("163.com", StringComparison.OrdinalIgnoreCase) ? "https://music.163.com/" : uri.Host.EndsWith("qq.com", StringComparison.OrdinalIgnoreCase) ? "https://y.qq.com/" : "https://www.kugou.com/";
                request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                using (token.Register(request.Abort)) {
                    try {
                        using (var response = (HttpWebResponse)request.GetResponse())
                        using (var stream = response.GetResponseStream())
                        using (var buffer = new MemoryStream()) {
                            if (response.ContentLength > maximum) throw new InvalidDataException("音乐源返回的数据过大。");
                            var block = new byte[16384]; int count;
                            while ((count = stream.Read(block, 0, block.Length)) > 0) {
                                token.ThrowIfCancellationRequested();
                                if (buffer.Length + count > maximum) throw new InvalidDataException("音乐源返回的数据过大。");
                                buffer.Write(block, 0, count);
                            }
                            return buffer.ToArray();
                        }
                    } catch (WebException) { token.ThrowIfCancellationRequested(); throw new IOException("音乐源连接失败或超时，请检查接口与网络。"); }
                }
            }, token);
        }
        private static async Task<object> Json(string url, CancellationToken token)
        {
            var bytes = await Bytes(new Uri(url), token, 2097152);
            return new JavaScriptSerializer { MaxJsonLength = 2097152, RecursionLimit = 64 }.DeserializeObject(Encoding.UTF8.GetString(bytes));
        }
        internal static object At(object value, params string[] keys)
        {
            foreach (string key in keys) { var map = value as IDictionary<string, object>; if (map == null || !map.TryGetValue(key, out value)) return null; }
            return value;
        }
        internal static string Text(object value) { return value == null ? "" : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture); }
        internal static object[] Array(object value) { return value as object[] ?? (value is ArrayList ? ((ArrayList)value).ToArray() : new object[0]); }
        private static string First(params object[] values) { return values.Select(Text).FirstOrDefault(s => !String.IsNullOrWhiteSpace(s)) ?? ""; }
        private static string Endpoint(MusicPreferences prefs, string provider, string route)
        {
            string api = prefs.Api(provider);
            if (String.IsNullOrWhiteSpace(api)) throw new InvalidOperationException("请先在“音乐源”填写" + MusicAddress.Name(provider) + "接口地址。此平台首版通过兼容 API 服务接入。");
            return new Uri(MusicAddress.Service(api), route).AbsoluteUri;
        }
        internal static List<MusicTrack> ParseSearch(string provider, object root)
        {
            if (provider == "Audius") return ParseAudius(root);
            if (provider == "Kugou" && Text(At(root, "status")) == "0") throw new InvalidOperationException("酷狗 / MoeKoe 搜索暂不可用，接口可能要求登录或验证。");
            object raw = provider == "Netease" ? At(root, "result", "songs") ?? At(root, "data", "songs") : provider == "QQ" ? At(root, "data", "list") ?? At(root, "data", "song", "list") ?? At(root, "data", "body", "song", "list") : At(root, "data", "lists") ?? At(root, "data", "info");
            if (raw == null) raw = At(root, "items") ?? At(root, "songs") ?? At(root, "data");
            var result = new List<MusicTrack>();
            foreach (object song in Array(raw).Take(50)) {
                var artists = Array(At(song, "ar") ?? At(song, "artists") ?? At(song, "singer"));
                string id = provider == "Netease" ? Text(At(song, "id")) : provider == "QQ" ? First(At(song, "mid"), At(song, "songmid")) : First(At(song, "FileHash"), At(song, "hash"), At(song, "filehash"));
                if (!System.Text.RegularExpressions.Regex.IsMatch(id, "^[A-Za-z0-9_]{1,128}$")) continue;
                string album = First(At(song, "al", "name"), At(song, "album", "name"), At(song, "albumname"), At(song, "AlbumName"));
                string albumId = First(At(song, "album", "mid"), At(song, "albummid"));
                result.Add(new MusicTrack { Provider = provider, Id = id,
                    Title = Clean(First(At(song, "name"), At(song, "songname"), At(song, "OriSongName"), At(song, "SongName"), At(song, "song_name"), At(song, "FileName"), id)),
                    Artist = Clean(artists.Length > 0 ? String.Join(" / ", artists.Select(a => Text(At(a, "name")))) : First(At(song, "SingerName"), At(song, "singername"), "未知歌手")), Album = Clean(album),
                    AlbumId = Numeric(First(At(song, "AlbumID"), At(song, "album_id"))), AlbumAudioId = Numeric(First(At(song, "MixSongID"), At(song, "album_audio_id"))),
                    Cover = First(At(song, "al", "picUrl"), At(song, "album", "picUrl"), At(song, "Image"), At(song, "img"), albumId.Length > 0 ? "https://y.gtimg.cn/music/photo_new/T002R500x500M000" + Uri.EscapeDataString(albumId) + ".jpg" : "").Replace("{size}", "480") });
            }
            return result;
        }
        internal static List<MusicTrack> ParseAudius(object root)
        {
            var tracks = new List<MusicTrack>();
            foreach (var item in Array(At(root, "data")).Take(100)) {
                string id = Text(At(item, "id"));
                // Anonymous public streaming only. Gated tracks never appear as playable free results.
                if (!Object.Equals(At(item, "is_streamable"), true) || !Object.Equals(At(item, "is_stream_gated"), false) || Object.Equals(At(item, "is_delete"), true) || !System.Text.RegularExpressions.Regex.IsMatch(id, "^[A-Za-z0-9]{1,128}$")) continue;
                tracks.Add(new MusicTrack { Provider = "Audius", Id = id, Title = Clean(Text(At(item, "title"))), Artist = Clean(First(At(item, "user", "name"), "未知创作者")), Album = "Audius",
                    Cover = First(At(item, "artwork", "480x480"), At(item, "artwork", "150x150")), Page = "https://audius.co" + Text(At(item, "permalink")) });
            }
            return tracks;
        }
        private static string Clean(string value) { return WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(value, "<[^>]*>", "")); }
        private static string Numeric(string value) { return System.Text.RegularExpressions.Regex.IsMatch(value, "^[0-9]{1,30}$") ? value : ""; }
        internal static string[] PreferredProviders(MusicPreferences prefs)
        { return String.IsNullOrWhiteSpace(prefs.QqApi) ? new[] { "Audius", "Kugou", "Netease" } : new[] { "Audius", "Kugou", "Netease", "QQ" }; }
        internal static Task<MusicSearchResult> SearchPreferred(string query, MusicPreferences prefs, CancellationToken token)
        { return SearchPreferred(query, prefs, token, Search); }
        internal static async Task<MusicSearchResult> SearchPreferred(string query, MusicPreferences prefs, CancellationToken token, Func<string, string, MusicPreferences, CancellationToken, Task<List<MusicTrack>>> search)
        {
            if (String.IsNullOrWhiteSpace(query) || query.Length > 200) throw new ArgumentException("请输入 1–200 字的歌曲或歌手名。");
            // Launch the preferred source first; aggregate in fixed priority order, independent of response timing.
            var tasks = PreferredProviders(prefs).Select(async provider => {
                var part = new MusicSearchResult();
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token)) {
                    timeout.CancelAfter(TimeSpan.FromSeconds(7));
                    try {
                        var tracks = await search(provider, query, prefs, timeout.Token);
                        token.ThrowIfCancellationRequested(); part.Tracks.AddRange(tracks);
                        part.Summary = MusicAddress.Name(provider) + " " + tracks.Count + " 首";
                    } catch (OperationCanceledException) { token.ThrowIfCancellationRequested(); part.Summary = MusicAddress.Name(provider) + "超时"; }
                    catch (Exception) { token.ThrowIfCancellationRequested(); part.Summary = MusicAddress.Name(provider) + "暂不可用"; }
                }
                return part;
            }).ToArray();
            var parts = await Task.WhenAll(tasks); token.ThrowIfCancellationRequested();
            var result = new MusicSearchResult(); foreach (var part in parts) result.Tracks.AddRange(part.Tracks);
            result.Summary = String.Join(" · ", parts.Select(part => part.Summary)); return result;
        }
        internal static async Task<List<MusicTrack>> Search(string provider, string query, MusicPreferences prefs, CancellationToken token)
        {
            if (String.IsNullOrWhiteSpace(query) || query.Length > (provider == "QQ" ? 60 : 200)) throw new ArgumentException(provider == "QQ" ? "QQ 音乐请输入 1–60 字的歌曲或歌手名。" : "请输入 1–200 字的歌曲或歌手名。");
            string q = Uri.EscapeDataString(query.Trim());
            if (provider == "Audius") return ParseAudius(await Json("https://api.audius.co/v1/tracks/search?query=" + q + "&app_name=RainStrap&limit=30", token));
            if (provider == "QQ" && String.IsNullOrWhiteSpace(prefs.QqApi)) return await MusicOfficial.SearchQQ(query.Trim(), token);
            string url = provider == "Kugou" && String.IsNullOrWhiteSpace(prefs.KugouApi) ? "https://songsearch.kugou.com/song_search_v2?keyword=" + q + "&page=1&pagesize=20&platform=WebFilter" : provider == "Netease" && String.IsNullOrWhiteSpace(prefs.NeteaseApi) ? "https://music.163.com/api/search/get?s=" + q + "&type=1&limit=30&offset=0" : Endpoint(prefs, provider, "search?keywords=" + q + "&keyword=" + q + "&type=" + (provider == "Netease" ? "1" : "song") + "&page=1&limit=20&pagesize=20");
            return ParseSearch(provider, await Json(url, token));
        }
        internal static async Task<string> NeteaseLyrics(string id, MusicPreferences prefs, CancellationToken token)
        {
            string key = Uri.EscapeDataString(id);
            object lyric = await Json(String.IsNullOrWhiteSpace(prefs.NeteaseApi) ? "https://music.163.com/api/song/lyric?id=" + key + "&lv=1&kv=1&tv=-1" : Endpoint(prefs, "Netease", "lyric?id=" + key), token);
            return Text(At(lyric, "lrc", "lyric")) + "\n" + Text(At(lyric, "tlyric", "lyric"));
        }
        internal static async Task FillNeteaseCovers(List<MusicTrack> tracks, CancellationToken token)
        {
            var missing = tracks.Where(track => track.Provider == "Netease" && String.IsNullOrWhiteSpace(track.Cover) &&
                System.Text.RegularExpressions.Regex.IsMatch(track.Id, @"\A[0-9]{1,19}\z")).ToArray();
            if (missing.Length == 0) return;
            using (var request = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                request.CancelAfter(3300);
                try
                {
                    string ids = Uri.EscapeDataString("[" + String.Join(",", missing.Select(track => track.Id).Distinct()) + "]");
                    var result = await Json("https://music.163.com/api/song/detail?ids=" + ids, request.Token);
                    var covers = ParseSearch("Netease", result).GroupBy(track => track.Id).ToDictionary(group => group.Key, group => group.First().Cover);
                    foreach (var track in missing)
                    {
                        string cover;
                        if (covers.TryGetValue(track.Id, out cover)) track.Cover = cover;
                    }
                }
                catch (Exception) { token.ThrowIfCancellationRequested(); }
            }
        }
        internal static async Task<MusicResolved> Resolve(MusicTrack track, MusicPreferences prefs, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (track.Provider == "QQ" && prefs.QqWebResolver != null)
                return await prefs.QqWebResolver(track, token);
            if (track.Provider == "Kugou" && prefs.KugouAccount != null)
            {
                var resolved = await prefs.KugouAccount.Resolve(track, token);
                if (resolved != null) return resolved;
            }
            if (new[] { "Netease", "QQ", "Kugou" }.Contains(track.Provider)) {
                string cookie = prefs.Cookies == null ? "" : prefs.Cookies.Read(track.Provider);
                if (cookie.Length > 0 || ((track.Provider == "QQ" || track.Provider == "Kugou") && String.IsNullOrWhiteSpace(prefs.Api(track.Provider))))
                    return await MusicOfficial.Resolve(track, cookie, token);
            }
            var result = new MusicResolved { Track = track };
            if (track.Provider == "Local") {
                if (!File.Exists(track.Location)) throw new FileNotFoundException("本地歌曲已移动或不存在，请重新导入。");
                result.Audio = new Uri(track.Location);
            } else if (track.Provider == "Stream") result.Audio = MusicAddress.Media(track.Location);
            else {
                string id = Uri.EscapeDataString(track.Id), audio = "";
                if (track.Provider == "Audius") {
                    object detail = await Json("https://api.audius.co/v1/tracks/" + id + "?app_name=RainStrap", token);
                    var songs = ParseAudius(new Dictionary<string, object> { { "data", new[] { At(detail, "data") } } });
                    if (songs.Count != 1) throw new InvalidOperationException("这首 Audius 歌曲当前不可公开播放，请换一首免费歌曲。");
                    track.Title = songs[0].Title; track.Artist = songs[0].Artist; track.Cover = songs[0].Cover; track.Page = songs[0].Page;
                    audio = "https://api.audius.co/v1/tracks/" + id + "/stream?app_name=RainStrap";
                    // Resolve the platform's signed redirect before passing it to the Windows media stack.
                    audio = (await AudiusStream(new Uri(audio), token)).AbsoluteUri;
                    result.Lyrics = await FreeLyrics(track, Text(At(At(detail, "data"), "duration")), token);
                } else if (track.Provider == "Netease") {
                    bool direct = String.IsNullOrWhiteSpace(prefs.NeteaseApi);
                    object detail = await Json(direct ? "https://music.163.com/api/song/detail/?id=" + id + "&ids=%5B" + id + "%5D" : Endpoint(prefs, track.Provider, "song/detail?ids=" + id), token);
                    var songs = ParseSearch("Netease", new Dictionary<string, object> { { "songs", At(detail, "songs") } });
                    if (songs.Count > 0) { track.Title = songs[0].Title; track.Artist = songs[0].Artist; track.Album = songs[0].Album; track.Cover = songs[0].Cover; }
                    var audioData = Array(At(await Json(direct ? "https://music.163.com/api/song/enhance/player/url?ids=%5B" + id + "%5D&br=128000" : Endpoint(prefs, track.Provider, "song/url?id=" + id), token), "data"));
                    if (audioData.Length > 0) audio = Text(At(audioData[0], "url"));
                    try {
                        result.Lyrics = await NeteaseLyrics(track.Id, prefs, token);
                    } catch (Exception) { token.ThrowIfCancellationRequested(); }
                } else if (track.Provider == "QQ") {
                    object data = await Json(Endpoint(prefs, track.Provider, "getMusicPlay?songmid=" + id), token);
                    audio = First(At(data, "data", "playUrl", track.Id, "url"), At(data, "data", "url"), At(data, "url"), At(data, "data", "play_url"));
                    // Yakult QQ Music API also returns an array of {mid,url}.
                    var entries = Array(At(data, "data")); if (audio.Length == 0 && entries.Length > 0) audio = Text(At(entries[0], "url"));
                    try { var lyric = await Json(Endpoint(prefs, track.Provider, "getLyric?songmid=" + id + "&trans=1"), token); result.Lyrics = First(At(lyric, "response", "lyric"), At(lyric, "data", "lyric"), At(lyric, "lyric")); string translated = First(At(lyric, "response", "trans"), At(lyric, "data", "trans")); if (translated.Length > 0) { if (!translated.Contains("[")) { try { translated = Encoding.UTF8.GetString(Convert.FromBase64String(translated)); } catch (FormatException) { translated = ""; } } result.Lyrics += "\n" + translated; } } catch (Exception) { token.ThrowIfCancellationRequested(); }
                } else {
                    if (String.IsNullOrWhiteSpace(prefs.KugouApi)) throw new InvalidOperationException("酷狗公开搜索可用；播放这首歌需要先在“音乐源”配置 MoeKoe / KuGouMusicApi 兼容服务地址。MoeKoe 网站或 GitHub 地址不是 API 地址。");
                    string albumQuery = String.IsNullOrEmpty(track.AlbumId) ? "" : "&album_id=" + Uri.EscapeDataString(track.AlbumId);
                    if (!String.IsNullOrEmpty(track.AlbumAudioId)) albumQuery += "&album_audio_id=" + Uri.EscapeDataString(track.AlbumAudioId);
                    object data = await Json(Endpoint(prefs, track.Provider, "song/url?hash=" + id + albumQuery), token);
                    audio = First(At(data, "url"), At(data, "data", "url"), At(data, "data", "play_url"));
                    var urls = Array(At(data, "url") ?? At(data, "data", "url")); if (urls.Length > 0) audio = Text(urls[0]);
                    track.Cover = First(At(data, "img"), At(data, "data", "img"), track.Cover).Replace("{size}", "480");
                    try {
                        var found = await Json(Endpoint(prefs, track.Provider, "search/lyric?hash=" + id), token);
                        var entries = Array(At(found, "candidates") ?? At(found, "data", "candidates"));
                        if (entries.Length > 0) { var lyric = await Json(Endpoint(prefs, track.Provider, "lyric?id=" + Uri.EscapeDataString(Text(At(entries[0], "id"))) + "&accesskey=" + Uri.EscapeDataString(Text(At(entries[0], "accesskey"))) + "&fmt=lrc"), token); result.Lyrics = Text(At(lyric, "decodeContent")); if (result.Lyrics.Length == 0) { string content = Text(At(lyric, "content")); if (content.Length > 0) result.Lyrics = Encoding.UTF8.GetString(Convert.FromBase64String(content)); } }
                    } catch (Exception) { token.ThrowIfCancellationRequested(); }
                }
                if (String.IsNullOrWhiteSpace(audio)) throw new InvalidOperationException("平台未返回可播放地址。歌曲可能需要登录或会员，请使用官方页面，或检查音乐源接口。不会绕过付费权限。");
                result.Audio = MusicAddress.Media(audio);
            }
            if (!String.IsNullOrWhiteSpace(track.LyricFile) && File.Exists(track.LyricFile)) result.Lyrics = MusicLyrics.Read(track.LyricFile);
            token.ThrowIfCancellationRequested();
            if (track.Provider == "Audius") { result.Relay = new MusicStreamRelay(result.Audio); result.Audio = result.Relay.Address; }
            if (token.IsCancellationRequested) { if (result.Relay != null) result.Relay.Dispose(); token.ThrowIfCancellationRequested(); } return result;
        }
        private static Task<Uri> AudiusStream(Uri entry, CancellationToken token)
        {
            return Task.Run(() => {
                token.ThrowIfCancellationRequested(); ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                var request = (HttpWebRequest)WebRequest.Create(entry); request.Method = "HEAD"; request.Timeout = 12000;
                request.UserAgent = "RainStrap/2.12"; request.MaximumAutomaticRedirections = 8;
                using (token.Register(request.Abort)) {
                    try {
                        using (var response = (HttpWebResponse)request.GetResponse()) {
                            if (response.ResponseUri.Scheme != "https" || !(response.ContentType ?? "").StartsWith("audio/", StringComparison.OrdinalIgnoreCase)) throw new IOException("免费音乐源未返回可用音频，请换一首歌曲。");
                            return MusicAddress.Media(response.ResponseUri.AbsoluteUri);
                        }
                    } catch (WebException) { token.ThrowIfCancellationRequested(); throw new IOException("免费音乐源音频连接失败，请稍后重试或换一首。"); }
                }
            }, token);
        }
        private static async Task<string> FreeLyrics(MusicTrack track, string duration, CancellationToken token)
        {
            if (!String.IsNullOrWhiteSpace(track.LyricFile)) return "";
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token)) {
                timeout.CancelAfter(TimeSpan.FromSeconds(4));
                try {
                    string artist = track.Artist, title = track.Title; int split = title.IndexOf(" - ", StringComparison.Ordinal);
                    if (split > 0) { artist = title.Substring(0, split); title = title.Substring(split + 3); }
                    string url = "https://lrclib.net/api/get?artist_name=" + Uri.EscapeDataString(artist) + "&track_name=" + Uri.EscapeDataString(title);
                    if (Numeric(duration).Length > 0) url += "&duration=" + Uri.EscapeDataString(duration);
                    return Text(At(await Json(url, timeout.Token), "syncedLyrics"));
                } catch (Exception) { token.ThrowIfCancellationRequested(); return ""; }
            }
        }
    }
}
