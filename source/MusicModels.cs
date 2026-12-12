using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace RainStrap
{
    public sealed class MusicTrack
    {
        public string Provider { get; set; }
        public string Id { get; set; }
        public string Title { get; set; }
        public string Artist { get; set; }
        public string Album { get; set; }
        public string AlbumId { get; set; }
        public string AlbumAudioId { get; set; }
        public string Location { get; set; }
        public string Cover { get; set; }
        public string CoverFile { get; set; }
        public string LyricFile { get; set; }
        public string Page { get; set; }
        public MusicTrack() { Provider = "Local"; Id = Title = Artist = Album = AlbumId = AlbumAudioId = Location = Cover = CoverFile = LyricFile = Page = ""; }
        public string SourceCaption { get { return Artist + (Provider == "Local" ? "" : "  ·  " + MusicAddress.Name(Provider)); } }
        internal string Key { get { return Provider + ":" + (Provider == "Local" || Provider == "Stream" ? Location : Id); } }
        public override string ToString() { return Title + "  ·  " + Artist; }
        internal static MusicTrack Local(string path)
        {
            path = Path.GetFullPath(path);
            if (!File.Exists(path) || !Supported(path)) throw new ArgumentException("请选择 MP3、FLAC、WAV、M4A、AAC 或 WMA 音频。");
            string name = Path.GetFileNameWithoutExtension(path), artist = "本地音乐", title = name;
            int split = name.IndexOf(" - ", StringComparison.Ordinal); if (split > 0) { artist = name.Substring(0, split); title = name.Substring(split + 3); }
            string cover = new[] { Path.ChangeExtension(path, ".jpg"), Path.ChangeExtension(path, ".png"), Path.Combine(Path.GetDirectoryName(path), "cover.jpg"), Path.Combine(Path.GetDirectoryName(path), "cover.png") }.FirstOrDefault(File.Exists) ?? "";
            string lyric = new[] { ".lrc", ".ttml", ".yrc", ".vtt" }.Select(extension => Path.ChangeExtension(path, extension)).FirstOrDefault(File.Exists) ?? "";
            return new MusicTrack { Provider = "Local", Title = title, Artist = artist, Location = path, Cover = cover, LyricFile = lyric };
        }
        internal static bool Supported(string path) { return new[] { ".mp3", ".flac", ".wav", ".m4a", ".aac", ".wma" }.Contains(Path.GetExtension(path).ToLowerInvariant()); }
    }

    public sealed class MusicPreferences
    {
        public double Volume { get; set; }
        public string Mode { get; set; }
        public double LyricOffset { get; set; }
        public string NeteaseApi { get; set; }
        public string QqApi { get; set; }
        public string KugouApi { get; set; }
        public List<MusicTrack> Queue { get; set; }
        public DesktopLyricOptions DesktopLyrics { get; set; }
        public List<MusicPlaylist> Playlists { get; set; }
        public string ActivePlaylistId { get; set; }
        public bool RememberPlayback { get; set; }
        public string LastTrackKey { get; set; }
        public double LastPosition { get; set; }
        public double LastDuration { get; set; }
        public MusicOverlayShortcut OverlayShortcut { get; set; }
        internal MusicCookieStore Cookies;
        internal Func<MusicTrack, System.Threading.CancellationToken, System.Threading.Tasks.Task<MusicResolved>> QqWebResolver;
        internal MusicKugou KugouAccount;
        public MusicPreferences() { Volume = 45; Mode = "顺序"; NeteaseApi = QqApi = KugouApi = ""; Queue = new List<MusicTrack>(); DesktopLyrics = new DesktopLyricOptions(); Playlists = new List<MusicPlaylist> { new MusicPlaylist { Id = "favorites", Name = "我喜欢" } }; ActivePlaylistId = "favorites"; RememberPlayback = true; LastTrackKey = ""; OverlayShortcut = new MusicOverlayShortcut(); }
        internal string Api(string provider) { return provider == "Netease" ? NeteaseApi : provider == "QQ" ? QqApi : provider == "Kugou" ? KugouApi : ""; }
        internal void Validate()
        {
            if (DesktopLyrics == null) DesktopLyrics = new DesktopLyricOptions(); DesktopLyrics.Validate();
            MusicLibrary.Validate(this);
            if (OverlayShortcut == null) OverlayShortcut = new MusicOverlayShortcut(); OverlayShortcut.Validate();
            if (Double.IsNaN(Volume) || Volume < 0 || Volume > 100 || Double.IsNaN(LyricOffset) || Math.Abs(LyricOffset) > 30 || !new[] { "顺序", "单曲循环", "随机" }.Contains(Mode) || Queue == null || Queue.Count > 500) throw new InvalidDataException("音乐设置超出范围。");
            foreach (string api in new[] { NeteaseApi, QqApi, KugouApi }) if (!String.IsNullOrWhiteSpace(api)) MusicAddress.Service(api);
            foreach (var track in Queue.Concat(Playlists.SelectMany(playlist => playlist.Tracks))) {
                if (track == null || !new[] { "Local", "Stream", "Netease", "QQ", "Kugou", "Audius" }.Contains(track.Provider) || track.Title == null || track.Title.Length > 1000 || track.Artist == null || track.Artist.Length > 1000 || track.Location == null || track.Location.Length > 8192 || track.Id == null || track.Id.Length > 128 || track.Page == null || track.Page.Length > 8192 || track.Cover == null || track.Cover.Length > 8192 || track.LyricFile == null || track.LyricFile.Length > 8192 || track.Album == null || track.Album.Length > 1000) throw new InvalidDataException("音乐队列格式无效。");
                if (track.Provider == "Local" && !Path.IsPathRooted(track.Location)) throw new InvalidDataException("本地音频路径无效。");
                if (track.CoverFile == null || track.CoverFile.Length > 8192 || (track.CoverFile.Length > 0 && !Path.IsPathRooted(track.CoverFile))) throw new InvalidDataException("封面文件路径无效。");
                if (track.Provider == "Stream") MusicAddress.Media(track.Location);
                foreach (string albumId in new[] { track.AlbumId, track.AlbumAudioId }) if (!String.IsNullOrEmpty(albumId) && !Regex.IsMatch(albumId, "^[0-9]{1,30}$")) throw new InvalidDataException("歌曲专辑标识无效。");
                if (track.Provider != "Local" && track.Provider != "Stream" && !Regex.IsMatch(track.Id, "^[A-Za-z0-9_]{1,128}$")) throw new InvalidDataException("歌曲标识无效。");
            }
        }
    }

    internal static class MusicStore
    {
        internal static MusicPreferences Load(string folder)
        {
            string path = Path.Combine(folder, "music.json"); if (!File.Exists(path)) return new MusicPreferences();
            if (new FileInfo(path).Length > 2097152) throw new InvalidDataException("音乐队列文件过大。");
            string text = File.ReadAllText(path, Encoding.UTF8);
            var json = new JavaScriptSerializer { MaxJsonLength = 2097152 };
            var value = json.Deserialize<MusicPreferences>(text);
            var document = json.DeserializeObject(text) as IDictionary<string, object>; object raw;
            var lyrics = document != null && document.TryGetValue("DesktopLyrics", out raw) ? raw as IDictionary<string, object> : null;
            if (lyrics != null && !lyrics.ContainsKey("ColorVersion") && value != null && value.DesktopLyrics != null && value.DesktopLyrics.Color == "Peach") value.DesktopLyrics.Color = "White";
            if (value == null) throw new InvalidDataException("音乐设置为空。"); value.Validate(); return value;
        }
        internal static void Save(MusicPreferences value, string folder)
        {
            value.Validate(); Directory.CreateDirectory(folder); string path = Path.Combine(folder, "music.json");
            using (AtomicJsonFile.AcquireLock(path)) {
                byte[] original = File.Exists(path) ? File.ReadAllBytes(path) : null;
                if (original != null) Load(folder);
                AtomicJsonFile.Write(path, new JavaScriptSerializer { MaxJsonLength = 2097152 }.Serialize(value), original, true);
            }
        }
    }

    internal static class MusicAddress
    {
        internal static Uri Service(string text)
        {
            Uri uri;
            if (text == null || text.Length > 2048 || !Uri.TryCreate(text.Trim().TrimEnd('/') + "/", UriKind.Absolute, out uri) || (uri.Scheme != "https" && !(uri.Scheme == "http" && uri.IsLoopback)) || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0) throw new ArgumentException("音乐源请填写 HTTPS 接口地址，或本机 http://127.0.0.1:端口 地址，不带查询参数。");
            return uri;
        }
        internal static Uri Media(string text)
        {
            Uri uri;
            if (text == null || text.Length > 8192 || text.Any(Char.IsControl) || !Uri.TryCreate(text, UriKind.Absolute, out uri) || (uri.Scheme != "http" && uri.Scheme != "https") || uri.UserInfo.Length != 0) throw new ArgumentException("音频地址需要 HTTP / HTTPS 直链。");
            return uri;
        }
        internal static MusicTrack Share(string text)
        {
            text = (text ?? "").Trim();
            var match = Regex.Match(text, @"https?://[^\s<>""“”]+", RegexOptions.IgnoreCase);
            if (match.Success) text = match.Value.TrimEnd('。', '，', ')', '）');
            var url = Media(text); string id = null, provider = null;
            string query = url.Query + "&" + url.Fragment.Replace("#/song?", "").Replace("#", "");
            if (url.Host == "music.163.com" || url.Host == "y.music.163.com") { id = Query(query, "id"); provider = "Netease"; }
            if (url.Host == "y.qq.com" || url.Host == "i.y.qq.com") { var mid = Regex.Match(url.AbsolutePath, @"/songDetail/([A-Za-z0-9]+)", RegexOptions.IgnoreCase); id = mid.Success ? mid.Groups[1].Value : Query(query, "songmid"); provider = "QQ"; }
            if (url.Host == "www.kugou.com" || url.Host == "m.kugou.com" || url.Host == "kugou.com") { id = Query(query, "hash"); provider = "Kugou"; }
            if (provider != null && !String.IsNullOrEmpty(id) && Regex.IsMatch(id, "^[A-Za-z0-9_]{1,128}$")) return new MusicTrack { Provider = provider, Id = id, Title = "待获取歌曲 · " + id, Artist = Name(provider), Page = url.AbsoluteUri };
            if (new[] { ".mp3", ".flac", ".wav", ".m4a", ".aac", ".wma" }.Contains(Path.GetExtension(url.AbsolutePath).ToLowerInvariant())) return new MusicTrack { Provider = "Stream", Title = Uri.UnescapeDataString(Path.GetFileNameWithoutExtension(url.AbsolutePath)), Artist = "网络音频", Location = url.AbsoluteUri };
            throw new ArgumentException("请粘贴完整单曲链接：网易云 id、QQ songmid、酷狗 hash，或音频直链。短分享链接请先在浏览器中打开并复制完整地址。");
        }
        private static string Query(string query, string key)
        { foreach (string part in query.TrimStart('?', '&').Split('&')) { int at = part.IndexOf('='); if (at > 0 && part.Substring(0, at).Equals(key, StringComparison.OrdinalIgnoreCase)) return Uri.UnescapeDataString(part.Substring(at + 1)); } return null; }
        internal static string Name(string key) { return key == "Audius" ? "Audius 免费曲库" : key == "Netease" ? "网易云音乐" : key == "QQ" ? "QQ 音乐" : key == "Kugou" ? "酷狗音乐" : key == "Stream" ? "网络音频" : "本地音乐"; }
        internal static string Page(MusicTrack track)
        {
            if (track.Provider == "Audius") { Uri page; return Uri.TryCreate(track.Page, UriKind.Absolute, out page) && page.Scheme == "https" && page.Host == "audius.co" && page.UserInfo.Length == 0 ? page.AbsoluteUri : "https://audius.co/"; }
            return track.Provider == "Netease" ? "https://music.163.com/#/song?id=" + Uri.EscapeDataString(track.Id) : track.Provider == "QQ" ? "https://y.qq.com/n/ryqq/songDetail/" + Uri.EscapeDataString(track.Id) : track.Provider == "Kugou" ? "https://www.kugou.com/song/#hash=" + Uri.EscapeDataString(track.Id) : "";
        }
    }

    internal sealed class LyricLine
    {
        internal double Time;
        internal string Text;
        internal List<LyricWord> Words = new List<LyricWord>();
    }
    internal sealed class LyricWord { internal double Time, End; internal string Text; }
    internal static class MusicLyrics
    {
        private static readonly Regex Stamp = new Regex(@"\[(\d{1,3}):([0-5]\d)(?:[.:](\d{1,3}))?\]", RegexOptions.Compiled);
        private static readonly Regex WordStamp = new Regex(@"<(\d{1,3}):([0-5]\d)(?:[.:](\d{1,3}))?>", RegexOptions.Compiled);
        private static double Time(Match match) { return Int32.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * 60 + Int32.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) + (match.Groups[3].Success ? Double.Parse("0." + match.Groups[3].Value, CultureInfo.InvariantCulture) : 0); }
        internal static List<LyricLine> Parse(string lrc)
        {
            if (lrc == null || lrc.Length > 1048576) throw new InvalidDataException("歌词文件过大。");
            string trimmed = lrc.TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
            if (trimmed.StartsWith("<?xml", StringComparison.Ordinal) || System.Text.RegularExpressions.Regex.IsMatch(trimmed, "^<(?:[A-Za-z]+:)?tt(?:\\s|>)")) return MusicTimedLyrics.Ttml(trimmed);
            if (trimmed.StartsWith("WEBVTT", StringComparison.Ordinal) || trimmed.Contains(" --> ")) return MusicTimedLyrics.Vtt(trimmed);
            if (System.Text.RegularExpressions.Regex.IsMatch(lrc, @"(?m)^\[\d+,\d+\]\(\d+,\d+,\d+\)")) return MusicTimedLyrics.Yrc(lrc);
            var lines = new List<LyricLine>(); double offset = 0;
            var offsetTag = Regex.Match(lrc, @"\[offset:([+-]?\d{1,7})\]", RegexOptions.IgnoreCase); if (offsetTag.Success) offset = Int32.Parse(offsetTag.Groups[1].Value, CultureInfo.InvariantCulture) / 1000.0;
            foreach (string raw in lrc.Split('\n')) {
                var stamps = Stamp.Matches(raw); if (stamps.Count == 0) continue;
                int end = stamps[stamps.Count - 1].Index + stamps[stamps.Count - 1].Length;
                string body = raw.Substring(end).Trim(); if (body.Length == 0) continue;
                foreach (Match stamp in stamps) {
                    var line = new LyricLine { Time = Math.Max(0, Time(stamp) - offset), Text = WordStamp.Replace(body, "") };
                    var words = WordStamp.Matches(body);
                    for (int i = 0; i < words.Count; i++) { int from = words[i].Index + words[i].Length, until = i + 1 < words.Count ? words[i + 1].Index : body.Length; line.Words.Add(new LyricWord { Time = Math.Max(0, Time(words[i]) - offset), Text = body.Substring(from, until - from) }); }
                    lines.Add(line); if (lines.Count > 10000) throw new InvalidDataException("歌词行数过多。");
                }
            }
            return lines.OrderBy(line => line.Time).GroupBy(line => line.Time).Select(group => new LyricLine { Time = group.Key, Text = String.Join("\n", group.Select(line => line.Text).Distinct()), Words = group.First().Words }).ToList();
        }
        internal static int Find(IList<LyricLine> lines, double position)
        { int lo = 0, hi = lines.Count - 1, result = -1; while (lo <= hi) { int mid = lo + (hi - lo) / 2; if (lines[mid].Time <= position) { result = mid; lo = mid + 1; } else hi = mid - 1; } return result; }
        internal static string Read(string path)
        {
            if (new FileInfo(path).Length > 1048576) throw new InvalidDataException("歌词文件上限为 1 MB。");
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length >= 2 && bytes[0] == 255 && bytes[1] == 254) return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            if (bytes.Length >= 2 && bytes[0] == 254 && bytes[1] == 255) return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            try { return new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF'); }
            catch (DecoderFallbackException) { return Encoding.GetEncoding(936).GetString(bytes); }
        }
    }

    internal static class MusicOrder
    {
        internal static int Next(int count, int current, string mode, bool ended, Random random)
        {
            if (count == 0) return -1;
            if (current < 0 || current >= count) return 0;
            if (mode == "单曲循环" && ended) return Math.Max(0, current);
            if (mode == "随机" && count > 1) { int next = random.Next(count - 1); return next >= current ? next + 1 : next; }
            return current + 1 >= count ? ended ? -1 : 0 : current + 1;
        }
    }
}
