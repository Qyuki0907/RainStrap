using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.ComponentModel;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace RainStrap
{
    internal static class MusicWebDependencies
    {
        private static readonly Dictionary<string, Assembly> cache = new Dictionary<string, Assembly>(StringComparer.Ordinal);

        internal static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            var name = new AssemblyName(args.Name).Name;
            if (name != "Microsoft.Web.WebView2.Core" && name != "Microsoft.Web.WebView2.Wpf") return null;
            lock (cache)
            {
                Assembly loaded;
                if (!cache.TryGetValue(name, out loaded)) { loaded = Assembly.Load(Resource(name + ".dll")); cache.Add(name, loaded); }
                return loaded;
            }
        }

        private static byte[] Resource(string name)
        {
            using (var file = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (var data = new MemoryStream()) { file.CopyTo(data); return data.ToArray(); }
        }

        internal static string Prepare(string profile)
        {
            string architecture = IntPtr.Size != 8 ? "x86" :
                String.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"), "ARM64", StringComparison.OrdinalIgnoreCase) ? "arm64" : "x64";
            byte[] binary = Resource("WebView2Loader." + architecture + ".dll");
            using (var hash = SHA256.Create())
            {
                string signature = Convert.ToBase64String(hash.ComputeHash(binary));
                string directory = Path.Combine(profile, "rainstrap-runtime", BitConverter.ToString(hash.ComputeHash(binary)).Replace("-", ""));
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, "WebView2Loader.dll");
                using (AtomicJsonFile.AcquireLock(path))
                {
                    if (!File.Exists(path) || Convert.ToBase64String(hash.ComputeHash(File.ReadAllBytes(path))) != signature)
                    {
                        string staged = path + ".new";
                        File.WriteAllBytes(staged, binary);
                        if (File.Exists(path)) File.Replace(staged, path, null); else File.Move(staged, path);
                    }
                }
                return directory;
            }
        }
    }

    internal sealed class MusicCloudWeb : IDisposable
    {
        private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 8388608 };
        private readonly Window dialog;
        private readonly WebView2 view;
        private readonly TextBlock qqStatus;
        private readonly bool qq;
        private readonly string profile;
        private Window loginPopup;
        private Task initialize;
        private bool disposed, signingIn;
        private static bool loaderConfigured;
        private const string Home = "https://music.163.com/";
        private const string QqHome = "https://y.qq.com/n/ryqq_v2/profile";
        internal static readonly string Profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RainStrap Music", "NeteaseWebProfile");
        internal static readonly string QqProfile = Path.Combine(Path.GetDirectoryName(Profile), "QQWebProfile");

        internal MusicCloudWeb(Window owner) : this(owner, false) { }

        internal MusicCloudWeb(Window owner, bool qqMusic)
        {
            qq = qqMusic;
            profile = qq ? QqProfile : Profile;
            dialog = new Window { Title = L10n.T(qq ? "QQ 音乐扫码登录" : "网易云扫码登录"), Width = 1000, Height = 640, MinWidth = 610, MinHeight = 430, Owner = owner,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, ShowActivated = false };
            view = new WebView2();
            if (qq)
            {
                qqStatus = new TextBlock { Margin = new Thickness(14, 9, 14, 9), TextWrapping = TextWrapping.Wrap };
                var content = new DockPanel();
                DockPanel.SetDock(qqStatus, Dock.Top);
                content.Children.Add(qqStatus);
                content.Children.Add(view);
                dialog.Content = content;
            }
            else dialog.Content = view;
            dialog.Closing += delegate(object sender, CancelEventArgs args) {
                if (!disposed) { args.Cancel = true; signingIn = false; if (loginPopup != null) loginPopup.Close(); dialog.Hide(); }
            };
        }

        internal async Task<Tuple<string, string>> SignIn()
        {
            if (signingIn) { dialog.Activate(); return null; }
            signingIn = true;
            if (qq) qqStatus.Text = L10n.T("正在打开 QQ 音乐登录页…");
            dialog.Opacity = 1;
            dialog.Show();
            dialog.Activate();
            try
            {
                var ready = Ready();
                if (qq && await Task.WhenAny(ready, Task.Delay(16000)) != ready)
                    throw new IOException("QQ 音乐连接超时，请重试。");
                await ready;
                if (!signingIn || disposed) return null;
                var account = await ProfileUser();
                if (!signingIn || disposed) return null;
                if (account != null) return account;
                if (qq) qqStatus.Text = L10n.T("请用手机 QQ 扫码并确认登录。");
                for (int attempt = 0; attempt < (qq ? 12 : 40) && signingIn && !disposed; attempt++)
                {
                    if (await OpenSignInControl())
                        break;
                    await Task.Delay(300);
                }
                while (signingIn && !disposed)
                {
                    account = await ProfileUser();
                    if (account != null && signingIn && !disposed) return account;
                    await Task.Delay(1600);
                }
                return null;
            }
            finally
            {
                signingIn = false;
                if (loginPopup != null) loginPopup.Close();
                if (!disposed && dialog.IsVisible) dialog.Hide();
            }
        }

        private async Task<bool> OpenSignInControl()
        {
            if (!qq)
                return await view.CoreWebView2.ExecuteScriptAsync("(function(){var button=document.querySelector('.m-tophead [data-action=login]');if(!button)return false;if(!window.CtWebLogin?.getIsVisible?.())button.click();return true;})()") == "true";
            if (!IsQqMusic(view.CoreWebView2.Source)) return false;
            const string click = "(()=>{const buttons=document.querySelectorAll('.top_login__link,.profile_unlogin__btn');" +
                "const button=Array.from(buttons).find(node=>node.getClientRects().length && /登[录陸]|sign in|log in/i.test(node.textContent));" +
                "if(!button)return false;button.click();return true;})()";
            return Object.Equals(await Evaluate(click, true), true);
        }

        internal async Task<Tuple<string, string>> ProfileUser()
        {
            await Ready();
            if (qq) return await QqUser();
            var page = json.DeserializeObject(await view.CoreWebView2.ExecuteScriptAsync(
                "(function(){var user=window.GUser; var link=document.querySelector('.m-tophead .head a');if(!link||!user?.userId)return null;" +
                "return {id:new URL(link.href).searchParams.get('id'),name:user.nickname};})()"));
            string id = PositiveId(MusicNetwork.At(page, "id"));
            if (id != null) return Tuple.Create(id, MusicNetwork.Text(MusicNetwork.At(page, "name")));
            var info = MusicNetwork.At(await Read("/api/nuser/account/get"), "profile");
            id = PositiveId(MusicNetwork.At(info, "userId"));
            return id == null ? null : Tuple.Create(id, MusicNetwork.Text(MusicNetwork.At(info, "nickname")));
        }

        internal async Task<MusicPlaylist[]> Playlists(string accountId)
        {
            if (qq)
            {
                var data = await QqCall("music.musicasset.PlaylistBaseRead", "GetPlaylistByUin", new { uin = accountId });
                var items = MusicNetwork.At(data, "v_playlist");
                if (items == null) throw new IOException("QQ 音乐未返回账号歌单。");
                return MusicNetwork.Array(items).Select(QqPlaylist).Where(item => item != null)
                    .GroupBy(item => item.Id).Select(group => group.First()).ToArray();
            }
            var result = new List<MusicPlaylist>();
            var seen = new HashSet<string>();
            for (int offset = 0; ; offset += 50)
            {
                var response = await Read("/api/user/playlist?uid=" + accountId + "&limit=50&offset=" + offset);
                int previousCount = result.Count;
                foreach (var item in MusicNetwork.Array(MusicNetwork.At(response, "playlist")))
                {
                    string id = PositiveId(MusicNetwork.At(item, "id"));
                    if (id == null || !seen.Add(id)) continue;
                    var playlist = new MusicPlaylist { Id = id, Name = MusicNetwork.Text(MusicNetwork.At(item, "name")),
                        RemoteCover = MusicNetwork.Text(MusicNetwork.At(item, "coverImgUrl")) };
                    bool liked = MusicNetwork.Text(MusicNetwork.At(item, "specialType")) == "5" &&
                        PositiveId(MusicNetwork.At(item, "userId")) == accountId;
                    if (liked) result.Insert(0, playlist); else result.Add(playlist);
                }
                if (!Object.Equals(MusicNetwork.At(response, "more"), true) || result.Count == previousCount) return result.ToArray();
            }
        }

        internal async Task<List<MusicTrack>> Tracks(string playlistId)
        {
            if (qq) return await QqTracks(playlistId);
            var detail = await Read("/api/v3/playlist/detail?id=" + playlistId + "&n=0");
            var ids = MusicNetwork.Array(MusicNetwork.At(detail, "playlist", "trackIds")).Select(entry => PositiveId(MusicNetwork.At(entry, "id")))
                .Where(id => id != null).Distinct().ToArray();
            var tracks = new List<MusicTrack>();
            for (int offset = 0; offset < ids.Length; offset += 40)
            {
                var batch = ids.Skip(offset).Take(40).ToArray();
                var result = await Read("/api/song/detail?ids=" + Uri.EscapeDataString("[" + String.Join(",", batch) + "]"));
                var byId = MusicNetwork.ParseSearch("Netease", result).GroupBy(track => track.Id).ToDictionary(group => group.Key, group => group.First());
                tracks.AddRange(batch.Where(byId.ContainsKey).Select(id => byId[id]));
            }
            return tracks;
        }

        private static string PositiveId(object value)
        {
            long id;
            return Int64.TryParse(MusicNetwork.Text(value), out id) && id > 0 ? id.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
        }

        private async Task Ready()
        {
            if (disposed) throw new ObjectDisposedException("MusicCloudWeb");
            if (initialize == null) initialize = Initialize();
            await initialize;
        }

        private async Task Initialize()
        {
            if (!loaderConfigured)
            {
                CoreWebView2Environment.SetLoaderDllFolderPath(MusicWebDependencies.Prepare(Path.GetDirectoryName(Profile)));
                loaderConfigured = true;
            }
            var environment = await CoreWebView2Environment.CreateAsync(null, profile);
            if (disposed) return;
            if (!dialog.IsVisible && !qq)
            {
                dialog.Opacity = 0;
                dialog.Show();
            }
            await view.EnsureCoreWebView2Async(environment);
            if (disposed) return;
            var core = view.CoreWebView2;
            Configure(core);
            core.NewWindowRequested += async delegate(object sender, CoreWebView2NewWindowRequestedEventArgs args) {
                if (qq && signingIn && TrustedQqLogin(args.Uri)) await ShowQqPopup(environment, args);
                else args.Handled = true;
            };
            var ready = new TaskCompletionSource<bool>();
            core.DOMContentLoaded += delegate { if (qq ? IsQqMusic(core.Source) : IsNetease(core.Source)) ready.TrySetResult(true); };
            core.Navigate(qq ? QqHome : Home);
            try
            {
                if (await Task.WhenAny(ready.Task, Task.Delay(15000)) != ready.Task)
                    throw new IOException(qq ? "QQ 音乐连接超时，请重试。" : "网易云连接超时，请重试。");
            }
            finally { if (!disposed && !signingIn) dialog.Hide(); }
        }

        private void Configure(CoreWebView2 core)
        {
            core.Settings.IsWebMessageEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.IsMuted = true;
            core.NavigationStarting += delegate(object sender, CoreWebView2NavigationStartingEventArgs args) {
                args.Cancel = qq ? !TrustedQqLogin(args.Uri) : !IsNetease(args.Uri);
            };
            core.PermissionRequested += delegate(object sender, CoreWebView2PermissionRequestedEventArgs args) { args.State = CoreWebView2PermissionState.Deny; };
        }

        private async Task ShowQqPopup(CoreWebView2Environment environment, CoreWebView2NewWindowRequestedEventArgs args)
        {
            var defer = args.GetDeferral();
            var browser = new WebView2();
            var popup = new Window { Owner = dialog, Width = 660, Height = 510, Title = dialog.Title, Content = browser,
                ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            popup.Closed += delegate { browser.Dispose(); if (ReferenceEquals(loginPopup, popup)) loginPopup = null; };
            try
            {
                if (loginPopup != null) loginPopup.Close();
                loginPopup = popup;
                popup.Show();
                await browser.EnsureCoreWebView2Async(environment);
                if (disposed || !signingIn || loginPopup != popup) return;
                Configure(browser.CoreWebView2);
                browser.CoreWebView2.NewWindowRequested += delegate(object sender, CoreWebView2NewWindowRequestedEventArgs request) { request.Handled = true; };
                browser.CoreWebView2.WindowCloseRequested += delegate { if (popup.IsVisible) popup.Close(); };
                args.NewWindow = browser.CoreWebView2;
                args.Handled = true;
            }
            catch (Exception) { if (popup.IsVisible) popup.Close(); }
            finally { args.Handled = true; defer.Complete(); }
        }

        private static bool IsQqMusic(string address)
        {
            Uri uri;
            return Uri.TryCreate(address, UriKind.Absolute, out uri) && uri.Scheme == "https" &&
                uri.IsDefaultPort && uri.UserInfo.Length == 0 && uri.Host == "y.qq.com";
        }

        private static bool TrustedQqLogin(string address)
        {
            if (address == "about:blank" || IsQqMusic(address)) return true;
            Uri uri;
            if (!Uri.TryCreate(address, UriKind.Absolute, out uri) || uri.Scheme != "https" || !uri.IsDefaultPort ||
                uri.UserInfo.Length != 0) return false;
            return uri.Host == "graph.qq.com" || uri.Host == "connect.qq.com" || uri.Host == "open.weixin.qq.com" ||
                uri.Host == "ptlogin2.qq.com" || uri.Host.EndsWith(".ptlogin2.qq.com", StringComparison.Ordinal);
        }

        private const string QqAccountScript =
            "const read=name=>document.cookie.split(';').map(v=>v.trim()).find(v=>v.startsWith(name+'='))?.slice(name.length+1)||'';" +
            "const key=read('qqmusic_key');const uin=(read('qqmusic_uin')||read('uin')).replace(/^o?0*/,'');";

        private async Task<Tuple<string, string>> QqUser()
        {
            if (!IsQqMusic(view.CoreWebView2.Source)) return null;
            var info = await Evaluate("(()=>{" + QqAccountScript +
                "if(!key||!/^\\d{4,19}$/.test(uin))return null;" +
                "const name=document.querySelector('.profile__name,.top_login__name,.profile__tit')?.textContent.trim().slice(0,80)||'';return {id:uin,name};})()");
            string id = PositiveId(MusicNetwork.At(info, "id"));
            return id == null ? null : Tuple.Create(id, MusicNetwork.Text(MusicNetwork.At(info, "name")));
        }

        private async Task<object> Evaluate(string expression, bool userGesture = false)
        {
            var call = view.CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.evaluate",
                json.Serialize(new { expression = expression, awaitPromise = true, returnByValue = true, userGesture = userGesture }));
            if (await Task.WhenAny(call, Task.Delay(12000)) != call) throw new IOException("QQ 音乐连接超时，请重试。");
            var result = json.DeserializeObject(await call);
            if (MusicNetwork.At(result, "exceptionDetails") != null) throw new IOException("QQ 音乐网页请求失败。");
            return MusicNetwork.At(result, "result", "value");
        }

        private async Task<object> QqCall(string module, string method, object parameters, bool whole = false)
        {
            await Ready();
            if (!IsQqMusic(view.CoreWebView2.Source)) throw new IOException("QQ 音乐页面尚未准备好。");
            var request = json.Serialize(new { module = module, method = method, param = parameters });
            var expression = "(async()=>{" + QqAccountScript + "if(!key||!/^\\d{4,19}$/.test(uin))return null;" +
                "const req_0=" + request + ";if(req_0.param.uin==='@account')req_0.param.uin=uin;" +
                "let gtk=5381;for(const ch of key)gtk=((gtk<<5)+gtk+ch.charCodeAt(0))|0;" +
                "const comm={uin,authst:key,ct:24,cv:0,format:'json',g_tk:gtk&0x7fffffff,g_tk_new_20200303:gtk&0x7fffffff};" +
                "const response=await fetch('https://u.y.qq.com/cgi-bin/musicu.fcg',{method:'POST',credentials:'include'," +
                "headers:{'Content-Type':'application/json'},body:JSON.stringify({comm,req_0}),signal:AbortSignal.timeout(10000)});" +
                "return response.ok?await response.text():null;})()";
            var raw = await Evaluate(expression) as string;
            if (String.IsNullOrWhiteSpace(raw)) throw new IOException("QQ 音乐登录已失效或网络暂不可用。");
            var root = json.DeserializeObject(raw);
            if (MusicNetwork.Text(MusicNetwork.At(root, "code")) != "0" ||
                MusicNetwork.Text(MusicNetwork.At(root, "req_0", "code")) != "0")
                throw new IOException("QQ 音乐暂未返回账号数据。");
            return whole ? root : MusicNetwork.At(root, "req_0", "data");
        }

        internal static MusicPlaylist QqPlaylist(object item)
        {
            string id = PositiveId(MusicNetwork.At(item, "tid") ?? MusicNetwork.At(item, "dissid"));
            string name = MusicNetwork.Text(MusicNetwork.At(item, "dirName") ?? MusicNetwork.At(item, "title") ??
                MusicNetwork.At(item, "name") ?? MusicNetwork.At(item, "dissname"));
            if (id == null || String.IsNullOrWhiteSpace(name)) return null;
            return new MusicPlaylist { Id = id, Name = System.Net.WebUtility.HtmlDecode(name),
                RemoteCover = MusicNetwork.Text(MusicNetwork.At(item, "picurl") ?? MusicNetwork.At(item, "picUrl") ??
                    MusicNetwork.At(item, "imgurl") ?? MusicNetwork.At(item, "coverUrl")) };
        }

        private async Task<List<MusicTrack>> QqTracks(string id)
        {
            long playlistId;
            if (!Int64.TryParse(id, out playlistId) || playlistId <= 0) throw new ArgumentException("QQ 音乐歌单编号无效。");
            var songs = new List<MusicTrack>();
            var seen = new HashSet<string>();
            for (int offset = 0; offset < 10000; offset += 50)
            {
                var result = await QqCall("music.srfDissInfo.aiDissInfo", "uniform_get_Dissinfo", new {
                    disstid = playlistId, userinfo = 1, tag = 1, orderlist = 1, song_begin = offset, song_num = 50, onlysonglist = 0, enc_host_uin = ""
                });
                var rows = MusicNetwork.Array(MusicNetwork.At(result, "songlist"));
                var normalized = rows.Select(row => MusicNetwork.At(row, "songInfo") ?? row).ToArray();
                var parsed = MusicNetwork.ParseSearch("QQ", new Dictionary<string, object> { { "songs", normalized } });
                int previous = songs.Count;
                songs.AddRange(parsed.Where(track => seen.Add(track.Key)));
                int total;
                bool hasTotal = Int32.TryParse(MusicNetwork.Text(MusicNetwork.At(result, "total_song_num")), out total);
                if (rows.Length == 0 || songs.Count == previous || (hasTotal ? offset + rows.Length >= total : rows.Length < 50)) break;
            }
            return songs;
        }

        internal async Task<MusicResolved> ResolveQq(MusicTrack track, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var root = await QqCall("vkey.GetVkeyServer", "CgiGetVkey", new { guid = (DateTime.UtcNow.Ticks % 10000000000L).ToString(),
                songmid = new[] { track.Id }, songtype = new[] { 0 }, uin = "@account", loginflag = 1, platform = "20" }, true);
            token.ThrowIfCancellationRequested();
            string address = MusicOfficial.QqAudio(root);
            Uri audio;
            if (!Uri.TryCreate(address, UriKind.Absolute, out audio) || !audio.IsDefaultPort || audio.UserInfo.Length != 0 ||
                !audio.Host.EndsWith(".qq.com", StringComparison.Ordinal))
                throw new IOException("QQ 音乐未授权播放这首歌。");
            if (audio.Scheme == "http") audio = new UriBuilder(audio) { Scheme = "https", Port = -1 }.Uri;
            if (audio.Scheme != "https") throw new IOException("QQ 音乐未授权播放这首歌。");
            string lyrics = await MusicOfficial.QqLyrics(track, token);
            var relay = new MusicStreamRelay(audio, audio.AbsolutePath.EndsWith(".m4a", StringComparison.OrdinalIgnoreCase) ? ".m4a" : ".mp3", QqHome);
            return new MusicResolved { Track = track, Audio = relay.Address, Relay = relay, Lyrics = lyrics };
        }

        private static bool IsNetease(string address)
        {
            Uri uri;
            return Uri.TryCreate(address, UriKind.Absolute, out uri) && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort &&
                uri.UserInfo.Length == 0 && (uri.Host == "music.163.com" || uri.Host == "www.music.163.com");
        }

        private async Task<object> Read(string route)
        {
            var core = view.CoreWebView2;
            if (!IsNetease(core.Source)) throw new IOException("网易云页面尚未准备好。");
            var expression = "(async()=>{const response=await fetch(" + json.Serialize(route) +
                ",{credentials:'same-origin',cache:'no-store',signal:AbortSignal.timeout(10000)});return response.ok?await response.text():null;})()";
            var call = core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", json.Serialize(new { expression = expression, awaitPromise = true, returnByValue = true }));
            if (await Task.WhenAny(call, Task.Delay(12000)) != call) throw new IOException("网易云连接超时，请重试。");
            var raw = MusicNetwork.At(json.DeserializeObject(await call), "result", "value") as string;
            if (String.IsNullOrWhiteSpace(raw)) throw new IOException("无法读取网易云数据。");
            var value = json.DeserializeObject(raw);
            if (MusicNetwork.Text(MusicNetwork.At(value, "code")) != "200") throw new IOException("无法读取网易云数据。");
            return value;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            signingIn = false;
            if (loginPopup != null) loginPopup.Close();
            view.Dispose();
            if (dialog.IsLoaded) dialog.Close();
        }
    }
}
