using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace RainStrap
{
    internal static class MusicChecks
    {
        private static void Check(bool value, string message, List<string> results) { if (!value) throw new InvalidOperationException(message); results.Add("PASS Music: " + message); }
        private static bool Reject(Action action) { try { action(); return false; } catch (ArgumentException) { return true; } catch (InvalidDataException) { return true; } }
        internal static void Run(string fixture, List<string> results)
        {
            Check(MusicAddress.Share("分享歌曲 https://music.163.com/#/song?id=186016").Id == "186016", "完整网易云分享链接识别", results);
            Check(MusicAddress.Share("https://y.qq.com/n/ryqq/songDetail/001ABCdef").Provider == "QQ", "完整 QQ 单曲链接识别", results);
            Check(MusicAddress.Share("https://www.kugou.com/song/#hash=abc123").Provider == "Kugou", "酷狗 Hash 单曲链接识别", results);
            Check(MusicAddress.Share("https://example.org/test.mp3?key=demo").Provider == "Stream", "带签名参数的音频直链识别", results);
            foreach (string input in new[] { "file:///C:/test.mp3", "https://user:pass@example.org/test.mp3", "https://music.163.com.evil.test/song?id=1", "https://y.qq.com/song?songmid=bad%20id", "https://example.org/program.exe" }) Check(Reject(() => MusicAddress.Share(input)), "拒绝非支持分享地址", results);
            Check(MusicAddress.Service("http://127.0.0.1:3200/qq").AbsoluteUri == "http://127.0.0.1:3200/qq/", "本机 API 与路径前缀兼容", results);
            foreach (string api in new[] { "http://example.org", "https://user:pass@example.org", "https://example.org/?token=x", "file:///C:/api" }) Check(Reject(() => MusicAddress.Service(api)), "拒绝不支持的音乐源配置", results);
            var lines = MusicLyrics.Parse("[offset:100]\n[00:01.20]第一行\n[00:01.20]Translation\n[00:03.5][00:06.50]重复歌词\n[00:04.00]<00:04.00>逐字<00:04.50>歌词");
            Check(lines.Count == 4 && lines[0].Text == "第一行\nTranslation", "同时间翻译合并与多时间标签", results);
            Check(Math.Abs(lines[0].Time - 1.1) < 0.001 && lines[2].Words.Count == 2 && lines[2].Text == "逐字歌词", "LRC 毫秒偏移与增强时间标签", results);
            Check(MusicLyrics.Find(lines, 0) == -1 && MusicLyrics.Find(lines, 1.1) == 0 && MusicLyrics.Find(lines, 100) == 3, "歌词定位在前奏、边界与尾奏正确", results);
            Check(MusicLyrics.Parse("[ar:标题]\n无时间标签").Count == 0, "没有同步标签时不伪造时间", results);
            Check(Reject(() => MusicLyrics.Parse(new string('x', 1048577))), "有界歌词输入", results);
            string musicFolder = Path.Combine(fixture, "music"); Directory.CreateDirectory(musicFolder);
            string wave = Path.Combine(musicFolder, "Rain - Silent Fixture.wav"); WriteSilentWave(wave);
            string lrc = Path.ChangeExtension(wave, ".lrc"); File.WriteAllText(lrc, "[00:00]测试歌词\n[00:02]第二行", Encoding.Unicode);
            var track = MusicTrack.Local(wave);
            Check(track.Title == "Silent Fixture" && track.Artist == "Rain" && track.LyricFile == lrc, "本地音频、文件名与同名歌词发现", results);
            Check(MusicLyrics.Read(lrc).Contains("测试歌词"), "UTF16 带 BOM 中文歌词读取", results);
            var prefs = new MusicPreferences { Volume = 12, Mode = "随机", NeteaseApi = "https://example.org/api/" }; prefs.Queue.Add(track); MusicStore.Save(prefs, musicFolder);
            var loaded = MusicStore.Load(musicFolder);
            Check(loaded.Queue.Count == 1 && loaded.Volume == 12 && loaded.Queue[0].Location == wave && loaded.Mode == "随机", "队列与设置原子保存往返", results);
            prefs.Volume = Double.NaN; Check(Reject(prefs.Validate), "拒绝非法音量", results); prefs.Volume = 0;
            var random = new Random(21);
            Check(MusicOrder.Next(3, 2, "顺序", true, random) == -1 && MusicOrder.Next(3, 2, "顺序", false, random) == 0, "顺序播放结束停止、手动下一首回首", results);
            Check(MusicOrder.Next(3, 1, "单曲循环", true, random) == 1 && MusicOrder.Next(0, -1, "顺序", false, random) == -1, "单曲循环与空队列边界", results);
            Check(MusicOrder.Next(3, -1, "随机", false, random) == 0 && Enumerable.Range(0, 30).All(i => MusicOrder.Next(3, 1, "随机", true, random) != 1), "随机播放不会立即重复且未选择时从首曲开始", results);
            var json = new JavaScriptSerializer();
            var net = MusicNetwork.ParseSearch("Netease", json.DeserializeObject("{\"result\":{\"songs\":[{\"id\":1,\"name\":\"Rain\",\"artists\":[{\"name\":\"Cloud\"}],\"album\":{\"name\":\"Sky\",\"picUrl\":\"https://example.org/a.jpg\"}}]}}"));
            var qq = MusicNetwork.ParseSearch("QQ", json.DeserializeObject("{\"data\":{\"list\":[{\"mid\":\"abc123\",\"name\":\"Rain\",\"singer\":[{\"name\":\"Cloud\"}],\"album\":{\"mid\":\"album123\"}}]}}"));
            var kg = MusicNetwork.ParseSearch("Kugou", json.DeserializeObject("{\"data\":{\"lists\":[{\"FileHash\":\"abc123\",\"SongName\":\"Rain\",\"SingerName\":\"Cloud\"}]}}"));
            Check(net.Count == 1 && net[0].Artist == "Cloud" && net[0].Album == "Sky", "网易云原生搜索结构解析", results);
            Check(qq.Count == 1 && qq[0].Cover.Contains("album123") && kg.Count == 1 && kg[0].Title == "Rain", "QQ 与酷狗响应结构解析", results);
            var moe = MusicNetwork.ParseSearch("Kugou", json.DeserializeObject("{\"status\":1,\"data\":{\"lists\":[{\"FileHash\":\"abc123\",\"OriSongName\":\"<em>Rain</em> &amp; Sky\",\"SingerName\":\"Cloud\",\"AlbumID\":\"123\",\"MixSongID\":456,\"Image\":\"https://example.org/{size}/cover.jpg\"}]}}"));
            Check(moe.Count == 1 && moe[0].Title == "Rain & Sky" && moe[0].Cover.Contains("/480/") && moe[0].AlbumId == "123" && moe[0].AlbumAudioId == "456", "MoeKoe 同源搜索字段、封面尺寸与高亮文本兼容", results);
            Check(MusicNetwork.PreferredProviders(new MusicPreferences()).SequenceEqual(new[] { "Audius", "Kugou", "Netease" }) && MusicNetwork.PreferredProviders(prefs = new MusicPreferences { QqApi = "https://example.org/" }).SequenceEqual(new[] { "Audius", "Kugou", "Netease", "QQ" }), "免费源优先、酷狗其次，未配置 QQ 时不发出该源请求", results);
            CheckPriority(results);
            prefs = new MusicPreferences(); prefs.Queue.Add(moe[0]); MusicStore.Save(prefs, musicFolder);
            loaded = MusicStore.Load(musicFolder);
            Check(loaded.Queue[0].AlbumId == "123" && loaded.Queue[0].AlbumAudioId == "456" && loaded.Queue[0].SourceCaption.Contains("酷狗"), "专辑标识保存往返与歌曲来源展示", results);
            var oldPrefs = json.Deserialize<MusicPreferences>("{\"Volume\":45,\"Mode\":\"顺序\",\"Queue\":[{\"Provider\":\"Kugou\",\"Id\":\"abc123\"}]}"); oldPrefs.Validate();
            Check(oldPrefs.Queue[0].AlbumId == "" && oldPrefs.Queue[0].AlbumAudioId == "", "已有音乐队列缺少新增专辑字段时仍兼容", results);
            CheckAdapters(results);
            CheckFreeAndLyrics(json, results);
            using (var cancellation = new CancellationTokenSource()) { cancellation.Cancel(); bool canceled = false; try { MusicNetwork.Bytes(new Uri("https://example.org/never"), cancellation.Token, 100).GetAwaiter().GetResult(); } catch (OperationCanceledException) { canceled = true; } Check(canceled, "取消的请求不会访问远端", results); }
            File.WriteAllText(Path.Combine(musicFolder, "music.json"), "{broken"); bool preserved = false; try { MusicStore.Save(new MusicPreferences(), musicFolder); } catch (Exception) { preserved = File.ReadAllText(Path.Combine(musicFolder, "music.json")) == "{broken"; }
            Check(preserved, "损坏的音乐设置保留原件、不静默覆盖", results);
        }
        private static void CheckPriority(List<string> results)
        {
            var prefs = new MusicPreferences { QqApi = "https://example.org/" };
            Func<string, string, MusicPreferences, CancellationToken, Task<List<MusicTrack>>> delayed = async (provider, query, options, token) => {
                await Task.Delay(provider == "Kugou" ? 45 : 1, token);
                return new List<MusicTrack> { new MusicTrack { Provider = provider, Id = "demo", Title = "Rain" } };
            };
            var ordered = MusicNetwork.SearchPreferred("rain", prefs, CancellationToken.None, delayed).GetAwaiter().GetResult();
            Check(ordered.Tracks.Select(track => track.Provider).SequenceEqual(new[] { "Audius", "Kugou", "Netease", "QQ" }), "返回顺序不受请求完成快慢影响，免费源结果始终排首位", results);
            Func<string, string, MusicPreferences, CancellationToken, Task<List<MusicTrack>>> failure = async (provider, query, options, token) => {
                await Task.Delay(1, token); if (provider == "Kugou") throw new IOException("fixture");
                return provider == "QQ" || provider == "Audius" ? new List<MusicTrack>() : new List<MusicTrack> { new MusicTrack { Provider = provider, Id = "1" } };
            };
            var partial = MusicNetwork.SearchPreferred("rain", prefs, CancellationToken.None, failure).GetAwaiter().GetResult();
            Check(partial.Tracks.Count == 1 && partial.Tracks[0].Provider == "Netease" && partial.Summary.Contains("酷狗音乐暂不可用") && partial.Summary.Contains("QQ 音乐 0 首"), "优先源失败不遮蔽其他结果，并区分失败与零结果", results);
            using (var cancel = new CancellationTokenSource(15)) {
                bool canceled = false;
                try { MusicNetwork.SearchPreferred("rain", prefs, cancel.Token, delayed).GetAwaiter().GetResult(); } catch (OperationCanceledException) { canceled = true; }
                Check(canceled, "聚合搜索取消会中止请求，不发布部分旧结果", results);
            }
            Func<string, string, MusicPreferences, CancellationToken, Task<List<MusicTrack>>> unavailable = async (provider, query, options, token) => { await Task.Delay(1, token); throw new IOException("fixture"); };
            var empty = MusicNetwork.SearchPreferred("rain", prefs, CancellationToken.None, unavailable).GetAwaiter().GetResult();
            Check(empty.Tracks.Count == 0 && empty.Summary.Contains("暂不可用"), "所有源失败仍返回明确的逐源状态，不伪造搜索结果", results);
        }
        private static void CheckAdapters(List<string> results)
        {
            using (var server = new ApiFixture()) {
                var prefs = new MusicPreferences { NeteaseApi = server.Address + "netease", QqApi = server.Address + "qq", KugouApi = server.Address + "kugou" };
                foreach (string provider in new[] { "Netease", "QQ", "Kugou" }) {
                    var songs = MusicNetwork.Search(provider, "中文 & rain", prefs, CancellationToken.None).GetAwaiter().GetResult();
                    Check(songs.Count == 1 && songs[0].Artist == "Cloud", provider + " 经本机 HTTP 服务验证真实路由、搜索参数和结果结构", results);
                    var resolved = MusicNetwork.Resolve(songs[0], prefs, CancellationToken.None).GetAwaiter().GetResult();
                    Check(resolved.Audio.AbsolutePath == "/audio.mp3" && MusicLyrics.Parse(resolved.Lyrics).Count > 0, provider + " 通过端到端适配器读取播放地址及歌词（响应夹具）", results);
                }
                Func<string, string, MusicPreferences, CancellationToken, Task<List<MusicTrack>>> fixtureSearch = (provider, query, options, token) => provider == "Audius" ? Task.FromResult(new List<MusicTrack> { new MusicTrack { Provider = "Audius", Id = "demo" } }) : MusicNetwork.Search(provider, query, options, token);
                var priority = MusicNetwork.SearchPreferred("中文 & rain", prefs, CancellationToken.None, fixtureSearch).GetAwaiter().GetResult();
                Check(priority.Tracks.Select(song => song.Provider).SequenceEqual(new[] { "Audius", "Kugou", "Netease", "QQ" }), "兼容 HTTP 服务端到端搜索聚合顺序正确（免费源隔离夹具）", results);
                var moeTrack = new MusicTrack { Provider = "Kugou", Id = "albumdemo", AlbumId = "123", AlbumAudioId = "456" };
                var moeResolved = MusicNetwork.Resolve(moeTrack, prefs, CancellationToken.None).GetAwaiter().GetResult();
                Check(moeResolved.Audio.AbsolutePath == "/audio.mp3", "MoeKoe 同源播放请求携带专辑与专辑音频标识", results);
                bool cancelled = false;
                try { MusicNetwork.Resolve(moeTrack, new MusicPreferences(), new CancellationToken(true)).GetAwaiter().GetResult(); } catch (OperationCanceledException) { cancelled = true; }
                Check(cancelled, "取消的官方播放请求不访问网络、不把公开搜索当作播放授权", results);
                using (var relay = new MusicStreamRelay(new Uri(server.Address + "relay-audio"))) {
                    string audio = Encoding.UTF8.GetString(MusicNetwork.Bytes(relay.Address, CancellationToken.None, 1024).GetAwaiter().GetResult());
                    Check(audio == "fixture-audio-bytes", "本机音频桥接流式传递数据，不写入歌曲缓存", results);
                    var range = (HttpWebRequest)WebRequest.Create(relay.Address); range.AddRange(2, 5);
                    using (var response = (HttpWebResponse)range.GetResponse()) using (var input = response.GetResponseStream()) using (var reader = new StreamReader(input)) {
                        Check(response.StatusCode == HttpStatusCode.PartialContent && response.Headers["Content-Range"] == "bytes 2-5/19" && reader.ReadToEnd() == "xtur", "本机音频桥接保留范围请求与 206 响应，支持进度跳转", results);
                    }
                    bool denied = false;
                    try { MusicNetwork.Bytes(new Uri(relay.Address, "/invalid.mp3"), CancellationToken.None, 64).GetAwaiter().GetResult(); } catch (IOException) { denied = true; }
                    Check(denied, "本机音频桥接只接受当前随机路径，不提供任意 URL 代理", results);
                }
                var disposable = new MusicStreamRelay(new Uri(server.Address + "relay-audio")); var stoppedAddress = disposable.Address; disposable.Dispose();
                bool closed = false; try { MusicNetwork.Bytes(stoppedAddress, CancellationToken.None, 64).GetAwaiter().GetResult(); } catch (IOException) { closed = true; }
                Check(closed, "切歌或关闭音频桥接后释放监听端口", results);
                bool bounded = false; try { MusicNetwork.Bytes(new Uri(server.Address + "large"), CancellationToken.None, 64).GetAwaiter().GetResult(); } catch (InvalidDataException) { bounded = true; }
                Check(bounded, "HTTP 响应超过上限时中止读取", results);
                using (var cancel = new CancellationTokenSource(80)) {
                    bool canceled = false; try { MusicNetwork.Bytes(new Uri(server.Address + "slow"), cancel.Token, 1024).GetAwaiter().GetResult(); } catch (OperationCanceledException) { canceled = true; }
                    Check(canceled, "已经发出的 HTTP 请求可及时取消", results);
                }
            }
        }
        private static void CheckFreeAndLyrics(JavaScriptSerializer json, List<string> results)
        {
            var free = MusicNetwork.ParseAudius(json.DeserializeObject("{\"data\":[{\"id\":\"abc123\",\"title\":\"Free Rain\",\"is_streamable\":true,\"is_stream_gated\":false,\"user\":{\"name\":\"Rain\"},\"permalink\":\"/rain/free\"},{\"id\":\"paid\",\"is_streamable\":true,\"is_stream_gated\":true},{\"id\":\"blocked\",\"is_streamable\":false,\"is_stream_gated\":false},{\"id\":\"unknown\",\"is_streamable\":true}]}"));
            Check(free.Count == 1 && free[0].Provider == "Audius" && MusicAddress.Page(free[0]) == "https://audius.co/rain/free", "免费曲库只展示明确公开可播放歌曲，过滤付费或未知权限", results);
            var settings = new MusicPreferences(); settings.Queue.Add(free[0]); settings.Validate();
            Check(free[0].SourceCaption.Contains("免费曲库") && json.Deserialize<MusicPreferences>(json.Serialize(settings)).Queue[0].Provider == "Audius", "免费来源可持久化且来源标签清楚", results);
            var ttml = MusicLyrics.Parse("<tt xmlns='http://www.w3.org/ns/ttml'><body><div><p begin='1s' end='3s'><span begin='1s' end='2s'>云</span><span begin='2s' end='3s'>雨</span></p></div></body></tt>");
            Check(ttml.Count == 1 && ttml[0].Text == "云雨" && ttml[0].Words.Count == 2 && ttml[0].Words[1].End == 3, "TTML 原生逐字起止时间与中文内容解析", results);
            var yrc = MusicLyrics.Parse("[1000,2000](1000,500,0)云(1500,1500,0)雨");
            Check(yrc.Count == 1 && yrc[0].Time == 1 && yrc[0].Words[1].Time == 1.5 && yrc[0].Words[1].End == 3 && yrc[0].Text == "云雨", "YRC 毫秒逐字起止时间解析", results);
            var vtt = MusicLyrics.Parse("WEBVTT\n\n00:01.200 --> 00:03.000\nCloud &amp; Rain\n\n00:03.000 --> 00:05.000\n第二行\n");
            Check(vtt.Count == 2 && Math.Abs(vtt[0].Time - 1.2) < 0.001 && vtt[0].Text == "Cloud & Rain", "WebVTT 时间轴和字幕实体解析", results);
            bool blocked = false; try { MusicLyrics.Parse("<?xml version='1.0'?><!DOCTYPE tt [<!ENTITY leak SYSTEM 'file:///nonexistent'>]><tt><p begin='0s'>&leak;</p></tt>"); } catch (System.Xml.XmlException) { blocked = true; }
            Check(blocked, "TTML 禁止 DTD 与外部实体解析", results);
            var translated = MusicLyrics.Parse("[00:01]<00:01>Cloud <00:02>Rain\n[00:01]云雨");
            Check(translated.Count == 1 && translated[0].Text.Contains("云雨") && translated[0].Words.Count == 2, "逐字原文与同时间翻译共同保留", results);
        }
        private sealed class ApiFixture : IDisposable
        {
            private readonly TcpListener listener;
            private readonly Task worker;
            private volatile bool stopped;
            internal readonly string Address;
            internal ApiFixture()
            {
                listener = new TcpListener(IPAddress.Loopback, 0); listener.Start(); Address = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/";
                worker = Task.Run((Action)Serve);
            }
            private void Serve()
            {
                while (!stopped) {
                    try {
                        using (var client = listener.AcceptTcpClient())
                        using (var stream = client.GetStream()) {
                            stream.ReadTimeout = 3000; var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
                            string request = reader.ReadLine() ?? ""; int headerSize = 0; string header; bool partial = false;
                            while (!String.IsNullOrEmpty(header = reader.ReadLine())) { headerSize += header.Length; if (headerSize > 16384) throw new IOException("Fixture headers too large"); if (header.Equals("Range: bytes=2-5", StringComparison.OrdinalIgnoreCase)) partial = true; }
                            string path = request.Split(' ').Length > 1 ? request.Split(' ')[1] : "/";
                            string body = Response(path);
                            if (path == "/slow") Thread.Sleep(250);
                            if (path == "/relay-audio" && partial) body = "xtur";
                            byte[] data = Encoding.UTF8.GetBytes(body); byte[] prefix = Encoding.ASCII.GetBytes((partial && path == "/relay-audio" ? "HTTP/1.1 206 Partial Content\r\nContent-Range: bytes 2-5/19\r\n" : "HTTP/1.1 200 OK\r\n") + "Content-Type: " + (path == "/relay-audio" ? "audio/mpeg" : "application/json; charset=utf-8") + "\r\nConnection: close\r\nContent-Length: " + data.Length + "\r\n\r\n");
                            stream.Write(prefix, 0, prefix.Length); if (!request.StartsWith("HEAD ")) stream.Write(data, 0, data.Length);
                        }
                    } catch (SocketException) { if (!stopped) throw; } catch (IOException) { }
                }
            }
            private string Response(string path)
            {
                string audio = Address + "audio.mp3";
                if (path.StartsWith("/netease/search?")) return "{\"result\":{\"songs\":[{\"id\":1,\"name\":\"Rain\",\"ar\":[{\"name\":\"Cloud\"}]}]}}";
                if (path.StartsWith("/netease/song/detail?")) return "{\"songs\":[{\"id\":1,\"name\":\"Rain\",\"ar\":[{\"name\":\"Cloud\"}]}]}";
                if (path.StartsWith("/netease/song/url?")) return "{\"data\":[{\"url\":\"" + audio + "\"}]}";
                if (path.StartsWith("/netease/lyric?")) return "{\"lrc\":{\"lyric\":\"[00:00]Rain\"}}";
                if (path.StartsWith("/qq/search?") && path.Contains("type=song") && path.Contains("keyword=")) return "{\"code\":200,\"items\":[{\"mid\":\"demo\",\"name\":\"Rain\",\"singer\":[{\"name\":\"Cloud\"}]}]}";
                if (path.StartsWith("/qq/getMusicPlay?")) return "{\"data\":{\"playUrl\":{\"demo\":{\"url\":\"" + audio + "\"}}}}";
                if (path.StartsWith("/qq/getLyric?")) return "{\"response\":{\"lyric\":\"[00:00]Rain\"}}";
                if (path.StartsWith("/kugou/search?") && path.Contains("type=song") && path.Contains("keywords=%E4%B8%AD%E6%96%87%20%26%20rain")) return "{\"status\":1,\"data\":{\"lists\":[{\"FileHash\":\"demo\",\"SongName\":\"Rain\",\"SingerName\":\"Cloud\"}]}}";
                if (path.StartsWith("/kugou/song/url?hash=albumdemo") && !(path.Contains("album_id=123") && path.Contains("album_audio_id=456"))) return "{\"status\":0}";
                if (path.StartsWith("/kugou/song/url?")) return "{\"url\":[\"" + audio + "\"]}";
                if (path.StartsWith("/kugou/search/lyric?")) return "{\"candidates\":[{\"id\":123,\"accesskey\":\"demo\"}]}";
                if (path.StartsWith("/kugou/lyric?")) return "{\"decodeContent\":\"[00:00]Rain\"}";
                if (path == "/large") return new string('x', 1024);
                if (path == "/relay-audio") return "fixture-audio-bytes";
                return "{}";
            }
            public void Dispose() { stopped = true; listener.Stop(); if (!worker.Wait(4000)) throw new IOException("Fixture server did not stop."); }
        }
        internal static void WriteSilentWave(string path)
        {
            // Original silent PCM fixture: validates Windows audio decoding without playing user media.
            const int length = 8000 * 8 * 2;
            using (var writer = new BinaryWriter(File.Create(path))) { writer.Write(Encoding.ASCII.GetBytes("RIFF")); writer.Write(length + 36); writer.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16); writer.Write((short)1); writer.Write((short)1); writer.Write(8000); writer.Write(16000); writer.Write((short)2); writer.Write((short)16); writer.Write(Encoding.ASCII.GetBytes("data")); writer.Write(length); writer.Write(new byte[length]); }
        }
        internal static int NetworkCheck(string folder)
        {
            Directory.CreateDirectory(folder); var results = new List<string>();
            foreach (string name in new[] { "music-network-results.txt", "music-network-error.txt" }) { string file = Path.Combine(folder, name); if (File.Exists(file)) File.Delete(file); }
            try {
                var prefs = new MusicPreferences(); using (var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(45))) {
                    var tracks = MusicNetwork.Search("Netease", "rain", prefs, cancellation.Token).GetAwaiter().GetResult();
                    Check(tracks.Count > 0 && tracks[0].Provider == "Netease", "真实公开网易云搜索返回可识别歌曲", results);
                    var song = MusicAddress.Share("https://music.163.com/song?id=1963654951"); var resolved = MusicNetwork.Resolve(song, prefs, cancellation.Token).GetAwaiter().GetResult();
                    Check(!song.Title.StartsWith("待获取") && resolved.Audio.IsAbsoluteUri, "真实网易云歌曲详情与平台授权播放地址解析", results);
                    string lyrics = MusicNetwork.NeteaseLyrics("186016", prefs, cancellation.Token).GetAwaiter().GetResult();
                    Check(MusicLyrics.Parse(lyrics).Count > 0, "真实网易云同步歌词可解析", results);
                    ProbePlayback(resolved.Audio);
                    Check(true, "网易云平台音频地址通过 Windows 原生解码实测（静音、不保存音频）", results);
                }
                File.WriteAllLines(Path.Combine(folder, "music-network-results.txt"), results, new UTF8Encoding(false)); return 0;
            } catch (Exception error) { File.WriteAllText(Path.Combine(folder, "music-network-error.txt"), error.ToString()); return 1; }
        }
        internal static int MoeKoeNetworkCheck(string folder)
        {
            Directory.CreateDirectory(folder); var results = new List<string>();
            try {
                using (var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(30))) {
                    var tracks = MusicNetwork.Search("Kugou", "rain", new MusicPreferences(), cancel.Token).GetAwaiter().GetResult();
                    Check(tracks.Count > 0 && tracks.All(track => track.Provider == "Kugou"), "真实酷狗公开搜索可用，无需自定义 API 地址", results);
                    Check(tracks.Any(track => track.Cover.Length > 0 && !track.Cover.Contains("{size}")) && tracks.Any(track => track.AlbumId.Length > 0), "真实搜索封面模板与专辑字段可解析", results);
                    var preferred = MusicNetwork.SearchPreferred("rain", new MusicPreferences(), cancel.Token).GetAwaiter().GetResult();
                    Check(preferred.Tracks.Count > 0 && preferred.Tracks.Any(track => track.Provider == "Kugou"), "真实聚合搜索包含酷狗 / MoeKoe 同源结果", results);
                }
                File.WriteAllLines(Path.Combine(folder, "moekoe-network-results.txt"), results, new UTF8Encoding(false)); return 0;
            } catch (Exception error) { File.WriteAllText(Path.Combine(folder, "moekoe-network-error.txt"), error.ToString()); return 1; }
        }
        internal static int FreeNetworkCheck(string folder)
        {
            Directory.CreateDirectory(folder); var results = new List<string>();
            try {
                using (var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60))) {
                    var tracks = MusicNetwork.Search("Audius", "rain", new MusicPreferences(), cancel.Token).GetAwaiter().GetResult();
                    Check(tracks.Count > 0 && tracks.All(track => track.Provider == "Audius"), "真实免费曲库搜索返回公开可播放歌曲", results);
                    var chosen = new MusicTrack { Provider = "Audius", Id = "LKKdO" };
                    var resolved = MusicNetwork.Resolve(chosen, new MusicPreferences(), cancel.Token).GetAwaiter().GetResult();
                    Check(resolved.Audio.IsLoopback && resolved.Relay != null && chosen.Title.Length > 0, "播放前确认公开权限，并为 Windows 原生播放器桥接签名音频地址", results);
                    try { ProbePlayback(resolved.Audio); } finally { if (resolved.Relay != null) resolved.Relay.Dispose(); }
                    Check(true, "Audius 免费音频通过 Windows 原生媒体解码（静音、不保存音频）", results);
                    var preferred = MusicNetwork.SearchPreferred("rain", new MusicPreferences(), cancel.Token).GetAwaiter().GetResult();
                    Check(preferred.Tracks.Count > 0 && preferred.Tracks[0].Provider == "Audius", "真实聚合搜索将可播放免费源排首位", results);
                }
                File.WriteAllLines(Path.Combine(folder, "free-network-results.txt"), results, new UTF8Encoding(false)); return 0;
            } catch (Exception error) { File.WriteAllText(Path.Combine(folder, "free-network-error.txt"), error.ToString()); return 1; }
        }
        private static void ProbePlayback(Uri uri)
        {
            if (System.Windows.Application.Current == null) new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
            var media = new System.Windows.Media.MediaPlayer { Volume = 0 };
            var frame = new System.Windows.Threading.DispatcherFrame(); bool opened = false;
            var timeout = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            timeout.Tick += delegate { frame.Continue = false; };
            media.MediaOpened += delegate { opened = media.NaturalDuration.HasTimeSpan; frame.Continue = false; };
            media.MediaFailed += delegate { frame.Continue = false; };
            try {
                timeout.Start(); media.Open(uri); System.Windows.Threading.Dispatcher.PushFrame(frame); if (!opened) throw new IOException("在线歌曲未能通过原生解码验证。");
                timeout.Stop(); media.Play();
                var playing = new System.Windows.Threading.DispatcherFrame(); var sample = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
                sample.Tick += delegate { sample.Stop(); playing.Continue = false; }; sample.Start(); System.Windows.Threading.Dispatcher.PushFrame(playing);
                if (media.Position.TotalSeconds < 0.1) throw new IOException("在线音频解码后未能推进播放进度。");
                media.Pause(); media.Position = TimeSpan.FromSeconds(Math.Min(2, media.NaturalDuration.TimeSpan.TotalSeconds / 2));
            }
            finally { timeout.Stop(); media.Close(); }
        }
    }
}
