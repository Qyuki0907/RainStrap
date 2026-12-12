using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace RainStrap
{
    internal static class MusicCookieChecks
    {
        private static void Check(bool condition, string message, List<string> results) { if (!condition) throw new InvalidOperationException(message); results.Add("PASS Music Cookie: " + message); }
        private static bool Reject(Action action) { try { action(); return false; } catch (Exception) { return true; } }
        internal static void Run(string fixture, List<string> results)
        {
            string folder = Path.Combine(fixture, "cookie-fixture"); var store = new MusicCookieStore(folder);
            const string sample = "MUSIC_U=fixture_only_not_a_real_credential; __csrf=fixture";
            Check(MusicCookieStore.Normalize(" a=123== ; b=abc ") == "a=123==; b=abc" && MusicCookieStore.Value("a=123==", "a") == "123==", "Header String preserves equals signs and trims field spacing", results);
            foreach (string value in new[] { "", "[{}]", "{\"a\":1}", "a=b\r\nx=y", "bad", "a=1; a=2", "a=\"123\"", new string('x', 32769) }) Check(Reject(() => MusicCookieStore.Normalize(value)), "Malformed or header-injecting export rejected", results);
            store.Save("Netease", sample); byte[] saved = File.ReadAllBytes(Path.Combine(folder, "music-cookie-Netease.bin"));
            Check(store.Exists("Netease") && store.Read("Netease") == sample && !Encoding.UTF8.GetString(saved).Contains("fixture_only"), "DPAPI current-user encrypted file round-trips without plaintext", results);
            Check(!store.Exists("QQ") && store.Read("QQ") == "", "Provider stores are separate", results);
            File.WriteAllBytes(Path.Combine(folder, "music-cookie-QQ.bin"), saved);
            Check(Reject(() => store.Read("QQ")), "Encrypted login is bound to its provider and cannot be relabeled for another service", results);
            store.Clear("QQ");
            store.Save("QQ", "qqmusic_uin=12345; qqmusic_key=fixture_key"); store.Clear("Netease");
            Check(!store.Exists("Netease") && store.Exists("QQ"), "Clear removes only selected provider", results);
            Check(Reject(() => store.Save("../outside", sample)) && Reject(() => store.Save("QQ", "broken")) && store.Read("QQ").Contains("fixture_key"), "Invalid save cannot replace existing login or escape storage", results);
            var preferences = new MusicPreferences { Cookies = store }; string json = new JavaScriptSerializer().Serialize(preferences);
            Check(!json.Contains("Cookie") && !json.Contains("fixture_key"), "Music queue JSON excludes login storage and values", results);
            var allowed = new Uri("https://music.163.com/api/song/enhance/player/url?ids=1");
            var request = MusicOfficialTransport.Create("Netease", allowed, sample, null);
            Check(request.Headers[HttpRequestHeader.Cookie] == sample && !request.AllowAutoRedirect && !request.RequestUri.Query.Contains("MUSIC_U"), "Official request uses Cookie header and forbids redirects", results);
            foreach (string url in new[] { "https://music.163.com.evil.test/api", "http://music.163.com/api", "https://music.163.com:444/api", "https://user@music.163.com/api", "https://u.y.qq.com/api", "https://cdn.example.org/a.mp3", "http://127.0.0.1:3200/" })
                Check(!MusicOfficialTransport.Allowed("Netease", new Uri(url)), "Foreign, custom API or insecure endpoint receives no credentials", results);
            Check(MusicOfficialTransport.Allowed("QQ", new Uri("https://u.y.qq.com/cgi-bin/musicu.fcg")) && MusicOfficialTransport.Allowed("Kugou", new Uri("https://wwwapi.kugou.com/yy/index.php")), "Each selected service has its own explicit official hosts", results);
            File.WriteAllText(Path.Combine(folder, "music-cookie-QQ.bin"), "broken_fixture");
            Check(Reject(() => store.Read("QQ")) && File.ReadAllText(Path.Combine(folder, "music-cookie-QQ.bin")) == "broken_fixture", "Corrupt login file is preserved and reported without its value", results);
            store.Clear("QQ");
            var parser = new JavaScriptSerializer();
            string valid = "{\"code\":0,\"req_0\":{\"code\":0,\"data\":{\"sip\":[\"https://example.org/\"],\"midurlinfo\":[{\"purl\":\"song.mp3?vkey=fixture\"}]}}}";
            Check(MusicOfficial.QqAudio(parser.DeserializeObject(valid)) == "https://example.org/song.mp3?vkey=fixture" && MusicOfficial.QqAudio(parser.DeserializeObject(valid.Replace("song.mp3?vkey=fixture", ""))) == "", "QQ adapter uses authorized returned URL and rejects empty playback grant", results);
            CheckRedirect(results);
        }
        private static void CheckRedirect(List<string> results)
        {
            var probe = new TcpListener(IPAddress.Loopback, 0); probe.Start(); int port = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
            using (var listener = new HttpListener()) {
                listener.Prefixes.Add("http://127.0.0.1:" + port + "/"); listener.Start(); int requests = 0;
                var server = Task.Run(() => {
                    var incoming = listener.GetContext(); Interlocked.Increment(ref requests);
                    incoming.Response.StatusCode = 302; incoming.Response.RedirectLocation = "http://127.0.0.1:" + port + "/unexpected"; incoming.Response.Close();
                });
                var request = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + "/fixture"); request.AllowAutoRedirect = false; request.Timeout = 3000; request.Headers[HttpRequestHeader.Cookie] = "fixture_only=yes";
                bool rejected = Reject(() => MusicOfficialTransport.Read(request, null, CancellationToken.None)); server.Wait(4000);
                Check(rejected && requests == 1, "Real HTTP redirect is stopped before a second request can leak login", results);
            }
        }
        internal static int NetworkCheck(string output)
        {
            Directory.CreateDirectory(output); var results = new List<string>(); var prefs = new MusicPreferences();
            foreach (string provider in new[] { "Netease", "QQ", "Kugou" }) {
                using (var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(20))) {
                    try {
                        var tracks = MusicNetwork.Search(provider, "rain", prefs, cancellation.Token).GetAwaiter().GetResult();
                        if (tracks.Count == 0) throw new InvalidOperationException("Official public search returned no tracks.");
                        results.Add("PASS Official public search: " + provider + " returned " + tracks.Count + " tracks without login, browser or custom API");
                    } catch (Exception error) { results.Add("UNAVAILABLE Official public search: " + provider + ": " + error.Message); }
                }
            }
            using (var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(25))) {
                try {
                    var track = new MusicTrack { Provider = "Netease", Id = "1963654951", Title = "public-network-probe", Artist = "" };
                    var resolved = MusicOfficial.Resolve(track, "", cancellation.Token).GetAwaiter().GetResult();
                    string lyrics = MusicNetwork.NeteaseLyrics("186016", prefs, cancellation.Token).GetAwaiter().GetResult();
                    Check(resolved.Audio != null && MusicLyrics.Parse(lyrics).Count > 0, "Official Netease playback adapter and synchronized lyrics remain available without credentials", results);
                } catch (Exception error) { results.Add("UNAVAILABLE Netease public playback: " + error.Message); }
            }
            results.Add("INFO No real cookies were read or provided. Paid membership playback is not verified by this public network check.");
            File.WriteAllLines(Path.Combine(output, "music-official-network-results.txt"), results, Encoding.UTF8);
            return results.Any(line => line.StartsWith("UNAVAILABLE")) ? 2 : 0;
        }
    }
}
