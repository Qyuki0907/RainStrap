using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace RainStrap
{
    // Drives only the selected Rain Strap browser profile, through Chromium's loopback API.
    // Authentication stays inside Roblox's own website. Never reads cookies, passwords or tickets.
    internal static class AccountSession
    {
        private static readonly Dictionary<string, BrowserPage> retained = new Dictionary<string, BrowserPage>();
        private static readonly Dictionary<string, AccountBrowserLease> browsers = new Dictionary<string, AccountBrowserLease>();
        private static async Task<BrowserPage> AccountPageAsync(string account, int port, CancellationToken token)
        {
            BrowserPage previous; lock (retained) { retained.TryGetValue(account, out previous); retained.Remove(account); }
            return await BrowserPage.OpenAccountAsync(port, previous != null && previous.Port == port ? previous.Id : null, token).ConfigureAwait(false);
        }
        private static void Retain(string account, BrowserPage page) { page.Dispose(); lock (retained) retained[account] = page; }
        internal static Task<long> IdentifyAsync(AccountProfile account, CancellationToken token)
        { return IdentifyAsync(account, InstalledBrowsers.Selected(true), token); }

        internal static async Task<long> IdentifyAsync(AccountProfile account, InstalledBrowser browser, CancellationToken token)
        {
            int port = await EnsureAsync(account, browser, token).ConfigureAwait(false);
            var page = await AccountPageAsync(account.Id, port, token).ConfigureAwait(false);
            try {
                long user = await ReadIdentityAsync(page, token).ConfigureAwait(false);
                try { RecoveryAccountIdentities.Remember(account.Id, user); } catch (InvalidDataException) { } catch (IOException) { } catch (UnauthorizedAccessException) { }
                return user;
            }
            finally { Retain(account.Id, page); }
        }

        internal static Task LaunchAsync(AccountProfile account, long expectedUser, PrivateServerTarget target, CancellationToken token)
        { return LaunchAsync(account, expectedUser, target, InstalledBrowsers.Selected(true), token); }

        internal static async Task LaunchAsync(AccountProfile account, long expectedUser, PrivateServerTarget target, InstalledBrowser browser, CancellationToken token)
        {
            int port = await EnsureAsync(account, browser, token).ConfigureAwait(false);
            var page = await AccountPageAsync(account.Id, port, token).ConfigureAwait(false);
            try {
                long actual = await ReadIdentityAsync(page, token).ConfigureAwait(false);
                if (actual != expectedUser) throw new InvalidOperationException("独立浏览器中的登录账号已改变，请重新绑定守护。");
                token.ThrowIfCancellationRequested();
                string joinExpression = BuildJoinExpression(target, expectedUser);
                await page.CommandAsync("Page.enable", new { }, token).ConfigureAwait(false);
                await page.CommandAsync("Page.navigate", new { url = target.BrowserUrl }, token).ConfigureAwait(false);
                bool triedShareRedirect = false;
                int sharePageSeconds = 0;
                for (int attempt = 0; attempt < 30; attempt++) {
                    token.ThrowIfCancellationRequested();
                    if (page.ProtocolRequested) return;
                    object ready = null;
                    try {
                        ready = await page.EvaluateAsync(joinExpression, false, token).ConfigureAwait(false);
                    } catch (IOException) { /* A share-link redirect may replace the page execution context. */ }
                    if (page.ProtocolRequested) return;
                    string status = ready as string;
                    if (status == "sent") return;
                    sharePageSeconds = status == "share-page" ? sharePageSeconds + 1 : 0;
                    if (sharePageSeconds >= 9) return;
                    if (status == "wrong-account") throw new InvalidOperationException("账号身份发生变化，已阻止启动。");
                    if (status == "not-found") {
                        if (!target.Shared || triedShareRedirect)
                            throw new InvalidOperationException("Roblox 私服页面返回 404。请在该账号的网页检查链接是否有效、是否有访问权限。");
                        triedShareRedirect = true;
                        await page.CommandAsync("Page.navigate", new { url = target.Url }, token).ConfigureAwait(false);
                    }
                    if (status == "server-error") throw new InvalidOperationException("Roblox 未能打开该私服。请在该账号的网页检查链接或访问权限。");
                    await Task.Delay(1000, token).ConfigureAwait(false);
                }
                throw new InvalidOperationException("尚未确认网页发出启动请求，请在该账号页面检查私服权限，并允许打开 Roblox。");
            }
            finally {
                Retain(account.Id, page);
            }
        }

        internal static string BuildJoinExpression(PrivateServerTarget target, long expectedUser)
        {
            if (target == null || expectedUser <= 0) throw new ArgumentException("私服启动参数无效。");
            string code = new JavaScriptSerializer().Serialize(target.LinkCode);
            string pageCheck = "(()=>{if(location.hostname!=='www.roblox.com')return 'loading';" +
                "const u=new URL(location.href),p=u.pathname.split('/'),heading=document.querySelector('h1');" +
                "if(/\\b404\\s+Not Found\\b/i.test((document.title||'')+' '+(heading?heading.textContent:''))||(p[1]==='request-error'&&u.searchParams.get('code')==='404'))return 'not-found';" +
                "if(p[1]==='request-error')return 'server-error';" +
                "const m=document.querySelector('meta[name=\"user-data\"]');const id=m?Number(m.getAttribute('data-userid')):0;" +
                "if(id&&id!==" + expectedUser.ToString(CultureInfo.InvariantCulture) + ")return 'wrong-account';if(!id)return 'loading';";
            string checkTarget = target.Shared ?
                "const share=document.getElementById('share-links-container');" +
                "if(share&&share.getAttribute('data-link-id')===" + code + "&&share.getAttribute('data-link-type')==='Server')return 'share-page';" +
                "if(p[1]!=='games'||!/^\\d+$/.test(p[2]))return 'loading';" :
                "if(p[1]!=='games'||p[2]!=='" + target.PlaceId + "')return 'loading';";
            string checkCode = target.Shared ? "!/^[A-Za-z0-9_-]{16,256}$/.test(privateCode||'')" : "privateCode!==" + code;
            return pageCheck + checkTarget + "const privateCode=u.searchParams.get('privateServerLinkCode');if(" + checkCode + ")return 'loading';" +
                "const play=document.querySelector('button.btn-common-play-game-lg');if(play){if(play.disabled)return 'loading';play.click();return 'sent';}" +
                "const launcher=window.Roblox&&Roblox.GameLauncher;if(launcher&&typeof launcher.joinPrivateGame==='function'){launcher.joinPrivateGame(Number(p[2]),null,privateCode);return 'sent';}" +
                "return 'loading';})()";
        }

        private static async Task<long> ReadIdentityAsync(BrowserPage page, CancellationToken token)
        {
            var waiting = Stopwatch.StartNew();
            while (waiting.Elapsed < TimeSpan.FromMinutes(5)) {
                token.ThrowIfCancellationRequested();
                object result = null;
                try { result = await page.EvaluateAsync("(async()=>{if(location.hostname!=='www.roblox.com')return 0;const m=document.querySelector('meta[name=\"user-data\"]');const id=m?Number(m.getAttribute('data-userid')):0;if(id>0)return id;const c=new AbortController(),t=setTimeout(()=>c.abort(),3000);try{const r=await fetch('https://users.roblox.com/v1/users/authenticated',{credentials:'include',signal:c.signal});if(!r.ok)return 0;return Number((await r.json()).id)||0;}catch(e){return 0;}finally{clearTimeout(t);}})()", true, token).ConfigureAwait(false); }
                catch (IOException) { }
                long id; if (result != null && Int64.TryParse(Convert.ToString(result, CultureInfo.InvariantCulture), out id) && id > 0) return id;
                await Task.Delay(1000, token).ConfigureAwait(false);
            }
            throw new InvalidOperationException("等待登录超时，请在该账号浏览器完成登录后重新开启守护。");
        }

        internal static async Task<bool> CloseConfirmedBrowserAsync(AccountProfile account, CancellationToken token)
        {
            AccountBrowserLease lease; lock (browsers) { if (!browsers.TryGetValue(account.Id, out lease)) return false; }
            try {
                return await Task.Run(async delegate {
                    token.ThrowIfCancellationRequested(); bool automation;
                    if (!OwnsProfile(lease.Profile, out automation)) return true;
                    if (!automation || !lease.Matches(AccountBrowserLease.Read(lease.Profile))) return false;
                    return await BrowserPage.CloseBrowserAsync(lease.Port, lease.BrowserPath, token).ConfigureAwait(false);
                }, token).ConfigureAwait(false);
            }
            finally {
                lock (browsers) { AccountBrowserLease current; if (browsers.TryGetValue(account.Id, out current) && Object.ReferenceEquals(current, lease)) browsers.Remove(account.Id); }
                lock (retained) { BrowserPage page; if (retained.TryGetValue(account.Id, out page) && page.Port == lease.Port) retained.Remove(account.Id); }
            }
        }

        private static bool OwnsProfile(string profile, out bool automation)
        {
            bool found = false; automation = false;
            using (var search = new ManagementObjectSearcher("root\\CIMV2", "SELECT CommandLine,SessionId,ExecutablePath FROM Win32_Process WHERE Name='msedge.exe' OR Name='chrome.exe' OR Name='brave.exe' OR Name='vivaldi.exe' OR Name='opera.exe'", new EnumerationOptions { ReturnImmediately = true, Timeout = TimeSpan.FromSeconds(3) }))
            using (var processes = search.Get()) foreach (ManagementObject process in processes) using (process) {
                if (Convert.ToInt32(process["SessionId"], CultureInfo.InvariantCulture) != Process.GetCurrentProcess().SessionId) continue;
                var args = RobloxProcessIdentity.Arguments(process["CommandLine"] as string);
                if (!args.Any(arg => arg.Equals("--user-data-dir=" + profile, StringComparison.OrdinalIgnoreCase))) continue;
                string executable = process["ExecutablePath"] as string;
                if (String.IsNullOrEmpty(executable) || !File.Exists(executable)) continue;
                found = true;
                if (args.Contains("--remote-debugging-port=0") && args.Contains("--remote-debugging-address=127.0.0.1")) automation = true;
            }
            return found;
        }

        private static Task<int> EnsureAsync(AccountProfile account, InstalledBrowser browser, CancellationToken token)
        {
            return EnsureAsync(account, token, selected => AccountBrowser.OpenForRecovery(selected, browser), AccountBrowser.ProfileDirectory(account, browser));
        }

        internal static async Task<int> EnsureAsync(AccountProfile account, CancellationToken token, Action<AccountProfile> openBrowser)
        { return await EnsureAsync(account, token, openBrowser, AppPaths.ProfileDirectory(account.Id)).ConfigureAwait(false); }

        private static async Task<int> EnsureAsync(AccountProfile account, CancellationToken token, Action<AccountProfile> openBrowser, string profile)
        {
            return await Task.Run(async delegate {
                token.ThrowIfCancellationRequested();
                bool automation;
                bool owner = OwnsProfile(profile, out automation);
                if (owner && !automation) throw new InvalidOperationException("此账号网页尚未启用自动启动。请只关闭该账号的浏览器窗口后重试，登录状态会保留。");
                if (!owner) {
                    Directory.CreateDirectory(profile);
                    string active = Path.Combine(profile, "DevToolsActivePort"); if (File.Exists(active)) File.Delete(active);
                    token.ThrowIfCancellationRequested(); openBrowser(account);
                }
                for (int attempt = 0; attempt < 40; attempt++) {
                    token.ThrowIfCancellationRequested();
                    try {
                        var lease = AccountBrowserLease.Read(profile);
                        if (lease != null && OwnsProfile(profile, out automation) && automation) { lock (browsers) browsers[account.Id] = lease; return lease.Port; }
                    } catch (IOException) { }
                    await Task.Delay(250, token).ConfigureAwait(false);
                }
                throw new InvalidOperationException("账号浏览器未提供本地自动启动接口，请更新所选 Chromium 浏览器后重试。");
            }, token).ConfigureAwait(false);
        }
    }

    internal sealed class AccountBrowserLease
    {
        internal readonly string Profile, BrowserPath;
        internal readonly int Port;
        private AccountBrowserLease(string profile, int port, string path) { Profile = Path.GetFullPath(profile); Port = port; BrowserPath = path; }
        internal static AccountBrowserLease Parse(string profile, string[] lines)
        {
            int port;
            if (lines == null || lines.Length != 2 || !Int32.TryParse(lines[0], out port) || port < 1 || port > 65535 || !ValidPath(lines[1])) return null;
            return new AccountBrowserLease(profile, port, lines[1]);
        }
        internal static bool ValidPath(string path)
        { const string prefix = "/devtools/browser/"; return path != null && path.StartsWith(prefix, StringComparison.Ordinal) && path.Length > prefix.Length && path.Length < 256 && path.Substring(prefix.Length).All(c => c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '-'); }
        internal static AccountBrowserLease Read(string profile)
        { try { return Parse(profile, File.ReadAllLines(Path.Combine(profile, "DevToolsActivePort"))); } catch (IOException) { return null; } }
        internal bool Matches(AccountBrowserLease other)
        { return other != null && String.Equals(Profile, other.Profile, StringComparison.OrdinalIgnoreCase) && Port == other.Port && BrowserPath == other.BrowserPath; }
    }

    internal sealed class BrowserPage : IDisposable
    {
        private readonly int port;
        internal int Port { get { return port; } }
        internal string Id { get { return id; } }
        internal bool ProtocolRequested { get; private set; }
        private readonly string id;
        private readonly ClientWebSocket socket;
        private int sequence;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 2097152 };
        private BrowserPage(int browserPort, string targetId, ClientWebSocket webSocket) { port = browserPort; id = targetId; socket = webSocket; }

        internal static bool IsLocalSocket(string input, int port)
        { Uri uri; return Uri.TryCreate(input, UriKind.Absolute, out uri) && uri.Scheme == "ws" && (uri.Host == "127.0.0.1" || uri.Host == "localhost") && uri.Port == port && uri.UserInfo.Length == 0 && uri.AbsolutePath.StartsWith("/devtools/page/", StringComparison.Ordinal); }

        internal static async Task<BrowserPage> OpenAsync(int port, string url, CancellationToken token)
        {
            string text = await RequestAsync(port, "/json/new?" + Uri.EscapeDataString(url), "PUT", token).ConfigureAwait(false);
            var values = new JavaScriptSerializer().DeserializeObject(text) as IDictionary<string, object>; object rawId, rawSocket;
            if (values == null || !values.TryGetValue("id", out rawId) || !values.TryGetValue("webSocketDebuggerUrl", out rawSocket) || !(rawId is string) || !(rawSocket is string) || !IsLocalSocket((string)rawSocket, port)) throw new InvalidDataException("账号浏览器本地接口返回无效。");
            return await ConnectAsync(port, (string)rawId, (string)rawSocket, token).ConfigureAwait(false);
        }

        internal static async Task<BrowserPage> OpenAccountAsync(int port, string preferred, CancellationToken token)
        {
            string text = await RequestAsync(port, "/json/list", "GET", token).ConfigureAwait(false);
            var entries = new JavaScriptSerializer().DeserializeObject(text) as object[];
            var pages = entries == null ? new IDictionary<string, object>[0] : entries.OfType<IDictionary<string, object>>().Where(entry => {
                object type, url; Uri uri;
                return entry.TryGetValue("type", out type) && (string)type == "page" && entry.TryGetValue("url", out url) && url is string && Uri.TryCreate((string)url, UriKind.Absolute, out uri) && uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo.Length == 0 && (uri.Host == "www.roblox.com" || uri.Host == "roblox.com");
            }).ToArray();
            var chosen = pages.FirstOrDefault(entry => entry.ContainsKey("id") && (string)entry["id"] == preferred) ?? pages.FirstOrDefault();
            object rawId, rawSocket;
            if (chosen == null || !chosen.TryGetValue("id", out rawId) || !(rawId is string) || !chosen.TryGetValue("webSocketDebuggerUrl", out rawSocket) || !(rawSocket is string) || !IsLocalSocket((string)rawSocket, port)) return await OpenAsync(port, "https://www.roblox.com/home", token).ConfigureAwait(false);
            var page = await ConnectAsync(port, (string)rawId, (string)rawSocket, token).ConfigureAwait(false);
            try { await page.CommandAsync("Page.bringToFront", new { }, token).ConfigureAwait(false); return page; } catch { page.Dispose(); throw; }
        }

        internal static async Task<bool> CloseBrowserAsync(int port, string browserPath, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!AccountBrowserLease.ValidPath(browserPath)) return false;
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token)) {
                timeout.CancelAfter(5000);
                string text = await RequestAsync(port, "/json/version", "GET", timeout.Token).ConfigureAwait(false);
                var version = new JavaScriptSerializer().DeserializeObject(text) as IDictionary<string, object>; object address; Uri uri;
                if (version == null || !version.TryGetValue("webSocketDebuggerUrl", out address) || !(address is string) || !Uri.TryCreate((string)address, UriKind.Absolute, out uri) || uri.Scheme != "ws" || uri.Host != "127.0.0.1" && uri.Host != "localhost" || uri.Port != port || uri.UserInfo.Length != 0 || uri.AbsolutePath != browserPath || uri.Query.Length != 0 || uri.Fragment.Length != 0) return false;
                using (var connection = await ConnectAsync(port, "", "ws://127.0.0.1:" + port + browserPath, timeout.Token).ConfigureAwait(false)) {
                    token.ThrowIfCancellationRequested();
                    await connection.CommandAsync("Browser.close", new { }, timeout.Token).ConfigureAwait(false); return true;
                }
            }
        }

        private static async Task<BrowserPage> ConnectAsync(int port, string id, string address, CancellationToken token)
        {
            var socket = new ClientWebSocket(); socket.Options.Proxy = null;
            try {
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token)) { timeout.CancelAfter(10000); await socket.ConnectAsync(new Uri(address), timeout.Token).ConfigureAwait(false); }
                return new BrowserPage(port, id, socket);
            } catch { socket.Dispose(); throw; }
        }

        internal async Task<object> EvaluateAsync(string expression, bool promise, CancellationToken token)
        {
            var result = await CommandAsync("Runtime.evaluate", new { expression = expression, returnByValue = true, awaitPromise = promise, userGesture = true }, token).ConfigureAwait(false);
            object raw; if (result.ContainsKey("exceptionDetails") || !result.TryGetValue("result", out raw)) return null;
            var value = raw as IDictionary<string, object>; return value != null && value.TryGetValue("value", out raw) ? raw : null;
        }

        internal async Task<IDictionary<string, object>> CommandAsync(string method, object parameters, CancellationToken token)
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token)) {
                timeout.CancelAfter(15000); int commandId = ++sequence;
                byte[] request = Encoding.UTF8.GetBytes(json.Serialize(new { id = commandId, method = method, @params = parameters }));
                await socket.SendAsync(new ArraySegment<byte>(request), WebSocketMessageType.Text, true, timeout.Token).ConfigureAwait(false);
                for (int message = 0; message < 200; message++) {
                    using (var data = new MemoryStream()) {
                        byte[] buffer = new byte[16384]; WebSocketReceiveResult received;
                        do {
                            received = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token).ConfigureAwait(false);
                            if (received.MessageType != WebSocketMessageType.Text || data.Length + received.Count > 2097152) throw new IOException("浏览器本地接口消息无效。");
                            data.Write(buffer, 0, received.Count);
                        } while (!received.EndOfMessage);
                        var reply = json.DeserializeObject(Encoding.UTF8.GetString(data.ToArray())) as IDictionary<string, object>; object raw;
                        if (reply == null) continue;
                        if (!reply.TryGetValue("id", out raw)) {
                            object eventName, eventParams;
                            if (reply.TryGetValue("method", out eventName) && ((string)eventName == "Page.frameRequestedNavigation" || (string)eventName == "Page.frameScheduledNavigation" ||
                                (string)eventName == "Page.frameStartedNavigating" || (string)eventName == "Page.windowOpen") && reply.TryGetValue("params", out eventParams)) {
                                var fields = eventParams as IDictionary<string, object>; object address;
                                if (fields != null && fields.TryGetValue("url", out address) && address is string && (((string)address).StartsWith("roblox-player:", StringComparison.OrdinalIgnoreCase) || ((string)address).StartsWith("roblox:", StringComparison.OrdinalIgnoreCase))) ProtocolRequested = true;
                            }
                            continue;
                        }
                        if (Convert.ToInt32(raw, CultureInfo.InvariantCulture) != commandId) continue;
                        if (reply.ContainsKey("error")) throw new IOException("浏览器未接受官方网页启动请求。");
                        return reply.TryGetValue("result", out raw) && raw is IDictionary<string, object> ? (IDictionary<string, object>)raw : new Dictionary<string, object>();
                    }
                }
                throw new IOException("浏览器本地接口未返回启动结果。");
            }
        }

        internal async Task CloseAsync()
        {
            Dispose(); using (var timeout = new CancellationTokenSource(3000)) {
                try { await RequestAsync(port, "/json/close/" + Uri.EscapeDataString(id), "GET", timeout.Token).ConfigureAwait(false); } catch (Exception ex) { if (!(ex is WebException) && !(ex is IOException) && !(ex is OperationCanceledException)) throw; }
            }
        }
        private static async Task<string> RequestAsync(int port, string path, string method, CancellationToken token)
        {
            var request = WebRequest.CreateHttp("http://127.0.0.1:" + port + path); request.Method = method; request.Proxy = null; request.AllowAutoRedirect = false; request.Timeout = 10000;
            using (token.Register(request.Abort)) using (var response = await request.GetResponseAsync().ConfigureAwait(false)) using (var source = response.GetResponseStream()) using (var memory = new MemoryStream()) {
                byte[] buffer = new byte[8192]; int read;
                while ((read = await source.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(false)) > 0) { if (memory.Length + read > 2097152) throw new IOException("浏览器接口响应过大。"); memory.Write(buffer, 0, read); }
                return Encoding.UTF8.GetString(memory.ToArray());
            }
        }
        public void Dispose() { socket.Dispose(); }
    }
}
