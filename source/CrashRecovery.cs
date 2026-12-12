using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace RainStrap
{
    public sealed class RecoveryOptions
    {
        public string PrivateServerLink { get; set; }
        public string[] AccountIds { get; set; }
        public Dictionary<string, string> AccountServers { get; set; }
        public int DelaySeconds { get; set; }
        public int MaximumAttempts { get; set; }
        public RecoveryOptions() { PrivateServerLink = ""; AccountIds = new string[0]; AccountServers = new Dictionary<string, string>(); DelaySeconds = 10; MaximumAttempts = 3; }
        internal string ServerFor(string accountId)
        {
            string link;
            if (AccountServers.TryGetValue(accountId.ToLowerInvariant(), out link)) return link;
            return AccountIds.Contains(accountId, StringComparer.OrdinalIgnoreCase) ? PrivateServerLink : "";
        }
        internal void Validate()
        {
            if (PrivateServerLink == null || PrivateServerLink.Length > 4096 || AccountIds == null || AccountIds.Length > 32 || AccountIds.Distinct().Count() != AccountIds.Length || DelaySeconds < 5 || DelaySeconds > 120 || MaximumAttempts < 1 || MaximumAttempts > 5) throw new InvalidDataException("崩溃重启设置无效。");
            foreach (string id in AccountIds) { Guid guid; if (!Guid.TryParseExact(id, "N", out guid)) throw new InvalidDataException("重启账号资料标识无效。"); }
            if (PrivateServerLink.Length > 0) PrivateServerTarget.Parse(PrivateServerLink);
            if (AccountServers == null || AccountServers.Count > 1024) throw new InvalidDataException("崩溃重启设置无效。");
            foreach (var entry in AccountServers) {
                Guid id;
                if (!Guid.TryParseExact(entry.Key, "N", out id) || entry.Value == null) throw new InvalidDataException("崩溃重启设置无效。");
                if (entry.Value.Length != 0) PrivateServerTarget.Parse(entry.Value);
            }
        }
    }

    internal sealed class PrivateServerTarget
    {
        internal string Url, PlaceId, LinkCode;
        internal bool Shared;
        internal string BrowserUrl { get { return Shared ? "https://www.roblox.com/share-links" + new Uri(Url).Query : Url; } }

        internal static PrivateServerTarget Parse(string input)
        {
            Uri uri; input = (input ?? "").Trim();
            if (input.Length == 0 || input.Length > 4096 || input.Any(Char.IsControl) || !Uri.TryCreate(input, UriKind.Absolute, out uri) || uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length > 0 || uri.Fragment.Length > 0 || (uri.Host != "www.roblox.com" && uri.Host != "roblox.com")) throw new ArgumentException("请填写官方 HTTPS 私服链接。");
            if (uri.AbsolutePath.StartsWith("/private-server/configure/", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("这是私人服务器配置页，请复制页面下方的「私人服务器链接」。");
            var query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string part in uri.Query.TrimStart('?').Split('&')) {
                int equals = part.IndexOf('='); if (equals < 1) throw new ArgumentException("私服链接参数无效。");
                string key = Uri.UnescapeDataString(part.Substring(0, equals)), value = Uri.UnescapeDataString(part.Substring(equals + 1));
                if (query.ContainsKey(key) || value.Length == 0 || value.Any(Char.IsControl)) throw new ArgumentException("私服链接含重复或无效参数。"); query.Add(key, value);
            }
            string code, type; long place;
            string[] segments = uri.AbsolutePath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length >= 2 && segments[0] == "games" && Int64.TryParse(segments[1], out place) && place > 0 && query.TryGetValue("privateServerLinkCode", out code) && ValidCode(code) && query.Count == 1)
                return new PrivateServerTarget { PlaceId = place.ToString(System.Globalization.CultureInfo.InvariantCulture), LinkCode = code, Url = "https://www.roblox.com" + uri.AbsolutePath + "?privateServerLinkCode=" + Uri.EscapeDataString(code) };
            var route = uri.AbsolutePath.TrimEnd('/');
            if ((route == "/share" || route == "/share-links") && query.TryGetValue("code", out code) && ValidCode(code) &&
                query.TryGetValue("type", out type) && String.Equals(type, "Server", StringComparison.OrdinalIgnoreCase)) {
                string version;
                if (!query.TryGetValue("v", out version) || version == "v2")
                    return new PrivateServerTarget { Shared = true, LinkCode = code, Url = "https://www.roblox.com/share?code=" + Uri.EscapeDataString(code) + "&type=Server" + (version == "v2" ? "&v=v2" : "") };
            }
            throw new ArgumentException("请粘贴 Roblox 生成的私人服务器链接（share?code=…&type=Server）。");
        }
        private static bool ValidCode(string code) { return code.Length >= 16 && code.Length <= 256 && code.All(c => Char.IsLetterOrDigit(c) && c <= 127 || c == '-' || c == '_'); }
    }

    internal enum ClientLife { Unknown, Alive, Exited }

    internal static class RecoveryAccountIdentities
    {
        private static string FilePath(string directory) { return Path.Combine(directory, "recovery-identities.json"); }
        private static Dictionary<string, long> Read(string path)
        {
            var result = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(path)) return result;
            try {
                var parsed = new JavaScriptSerializer().Deserialize<Dictionary<string, long>>(File.ReadAllText(path, Encoding.UTF8));
                if (parsed == null || parsed.Count > 1024) throw new InvalidDataException("守护账号记录无效。");
                foreach (var item in parsed) {
                    Guid id;
                    if (!Guid.TryParseExact(item.Key, "N", out id) || item.Value <= 0 || result.ContainsKey(id.ToString("N"))) throw new InvalidDataException("守护账号记录无效。");
                    result.Add(id.ToString("N"), item.Value);
                }
                return result;
            }
            catch (ArgumentException) { throw new InvalidDataException("守护账号记录无效。"); }
            catch (InvalidOperationException) { throw new InvalidDataException("守护账号记录无效。"); }
        }
        internal static Dictionary<string, long> Load() { return Load(AppPaths.RainStrapData); }
        internal static Dictionary<string, long> Load(string directory)
        { try { return Read(FilePath(directory)); } catch (InvalidDataException) { return new Dictionary<string, long>(); } catch (IOException) { return new Dictionary<string, long>(); } catch (UnauthorizedAccessException) { return new Dictionary<string, long>(); } }
        internal static long RunningUser(string profile, IDictionary<string, long> known, IList<MemoryClient> clients, IDictionary<string, long> identities)
        {
            long user;
            return known.TryGetValue(profile, out user) && clients.Any(client => { long actual; return identities.TryGetValue(client.Key, out actual) && actual == user; }) ? user : 0;
        }
        internal static void Remember(string profile, long user) { Remember(profile, user, AppPaths.RainStrapData); }
        internal static void Remember(string profile, long user, string directory)
        {
            Guid id; if (!Guid.TryParseExact(profile, "N", out id) || user <= 0) throw new ArgumentException("守护账号身份无效。");
            Directory.CreateDirectory(directory); string path = FilePath(directory);
            using (AtomicJsonFile.AcquireLock(path)) {
                byte[] before = File.Exists(path) ? File.ReadAllBytes(path) : null;
                var identities = Read(path); identities[id.ToString("N")] = user;
                if (identities.Count > 1024) throw new InvalidDataException("守护账号记录已满。");
                AtomicJsonFile.Write(path, new JavaScriptSerializer().Serialize(identities), before, true);
            }
        }
    }

    internal static class RecoveryLaunchPolicy
    {
        internal static bool Prepare(bool active, bool shared, int running, Func<bool> enable, out string waiting)
        {
            waiting = null;
            if (active || shared) return true;
            if (running > 0) { waiting = "等待已有游戏退出 · 随后自动准备多开并启动此账号"; return false; }
            if (enable()) return true;
            waiting = "正在等待启动环境就绪 · 将自动重试"; return false;
        }
    }
    internal interface IRecoveryProcess : IDisposable { MemoryClient Client { get; } ClientLife Read(); }
    internal sealed class NativeRecoveryProcess : IRecoveryProcess
    {
        [DllImport("kernel32.dll", SetLastError = true)] private static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);
        private SafeProcessHandle handle;
        public MemoryClient Client { get; private set; }
        internal NativeRecoveryProcess(MemoryClient client)
        {
            handle = MemoryNative.OpenProcess(0x101000, false, client.ProcessId);
            try {
                if (handle.IsInvalid || MemoryNative.StartTime(handle) != client.Started || !String.Equals(MemoryNative.ImagePath(handle), client.ImagePath, StringComparison.OrdinalIgnoreCase) || WaitForSingleObject(handle, 0) != 258) throw new InvalidOperationException("此客户端已退出或无法绑定。");
                Client = client;
            } catch { handle.Dispose(); throw; }
        }
        public ClientLife Read() { if (handle == null || handle.IsInvalid || handle.IsClosed) return ClientLife.Unknown; uint result = WaitForSingleObject(handle, 0); return result == 0 ? ClientLife.Exited : result == 258 ? ClientLife.Alive : ClientLife.Unknown; }
        public void Dispose() { if (handle != null) { handle.Dispose(); handle = null; } }
    }

    internal sealed class RecoveryMachine : IDisposable
    {
        internal readonly AccountProfile Account;
        internal readonly long UserId;
        private readonly int delay, maximum;
        private IRecoveryProcess process;
        private DateTime due, requested, stableSince, confirmationSince;
        private HashSet<string> baseline = new HashSet<string>();
        internal string State { get; private set; }
        internal int Attempts { get; private set; }
        internal bool Stopped { get; private set; }
        internal int BoundPid { get { return process == null ? 0 : process.Client.ProcessId; } }
        internal bool Awaiting { get; private set; }
        internal string BrowserStatus { get; private set; }
        private bool browserClosePending;
        private bool closeBrowserOnBind;
        private bool launchPending;
        private bool startIfMissing;
        internal RecoveryMachine(AccountProfile account, long userId, int delaySeconds, int maximumAttempts, bool launchIfMissing = false, bool browserOpened = true)
        { Account = account; UserId = userId; delay = delaySeconds; maximum = maximumAttempts; startIfMissing = launchIfMissing; closeBrowserOnBind = browserOpened; State = launchIfMissing ? "准备启动或接管已运行的游戏" : "等待此账号首次进入游戏 · 尚未绑定 PID"; }

        internal bool Step(DateTime now, IList<MemoryClient> clients, IDictionary<string, long> identities, Func<MemoryClient, IRecoveryProcess> acquire, bool allowLaunch = true, string launchWaiting = null)
        {
            if (Stopped || launchPending) return false;
            if (process != null) {
                ClientLife life = process.Read();
                if (life == ClientLife.Unknown) { State = "无法确认进程状态 · 保持监控"; return false; }
                if (life == ClientLife.Alive) {
                    if (now - stableSince >= TimeSpan.FromMinutes(5)) Attempts = 0;
                    State = "守护中 · PID " + process.Client.ProcessId + " · ID " + UserId; return false;
                }
                process.Dispose(); process = null; browserClosePending = false; BrowserStatus = null; due = now.AddSeconds(delay); State = "已确认 PID 退出 · " + delay + " 秒后重连";
            }
            var matches = MatchingClients(clients, identities, UserId, Awaiting ? baseline : null, requested);
            if (matches.Length == 1) {
                try { process = acquire(matches[0]); } catch (Exception ex) { if (!(ex is Win32Exception) && !(ex is InvalidOperationException)) throw; State = "正在等待可绑定的客户端"; return false; }
                Awaiting = false; startIfMissing = false; due = DateTime.MinValue; stableSince = now; browserClosePending = closeBrowserOnBind; BrowserStatus = closeBrowserOnBind ? "正在关闭账号浏览器" : null; State = "守护中 · PID " + matches[0].ProcessId + " · ID " + UserId; return false;
            }
            if (matches.Length > 1) { State = "此账号有多个进程 · 无法确定绑定，暂停操作"; return false; }
            if (Awaiting) {
                if (now - confirmationSince < TimeSpan.FromSeconds(120)) { State = "已发起启动 · 等待新 PID 和账号日志确认（最多 120 秒）"; return false; }
                Stop("未确认新客户端账号 · 已暂停，请检查浏览器提示或登录状态"); return false;
            }
            if (startIfMissing) {
                if (clients.Any(client => { long id; return !identities.TryGetValue(client.Key, out id) || id <= 0; })) {
                    State = "正在识别已运行的游戏账号 · 暂不重复启动"; return false;
                }
                if (!allowLaunch) { State = launchWaiting ?? "排队中 · 等待前一个账号确认启动"; return false; }
                baseline = new HashSet<string>(clients.Select(client => client.Key)); requested = now;
                startIfMissing = false; launchPending = true; State = "正在首次启动 · 不计入崩溃重试次数"; return true;
            }
            if (due == DateTime.MinValue) return false;
            if (now < due) { State = "游戏已退出 · " + Math.Ceiling((due - now).TotalSeconds) + " 秒后重新加入"; return false; }
            if (!allowLaunch) { State = launchWaiting ?? "等待前一个账号的启动结果"; return false; }
            if (Attempts >= maximum) { Stop("达到连续重启上限 · 已暂停"); return false; }
            baseline = new HashSet<string>(clients.Select(client => client.Key)); requested = now; Attempts++; launchPending = true; State = "正在使用选定账号请求重连 · 第 " + Attempts + " 次"; return true;
        }
        internal void LaunchCompleted(DateTime now, bool success)
        {
            if (Stopped) return; launchPending = false;
            if (success) { closeBrowserOnBind = true; confirmationSince = now; Awaiting = true; State = "已发起启动 · 等待新 PID 确认"; }
            else Stop("自动启动未完成 · 已暂停，请检查该账号浏览器或手动重试");
        }
        internal static MemoryClient[] MatchingClients(IList<MemoryClient> clients, IDictionary<string, long> identities, long user, HashSet<string> baseline, DateTime requested)
        {
            long earliest = baseline == null ? 0 : requested.AddSeconds(-2).ToFileTimeUtc();
            return clients.Where(client => {
                long id;
                return identities.TryGetValue(client.Key, out id) && id == user &&
                    (baseline == null || (!baseline.Contains(client.Key) && client.Started >= earliest));
            }).ToArray();
        }
        internal bool TakeBrowserCloseRequest()
        { if (Stopped || process == null || !browserClosePending) return false; browserClosePending = false; return true; }
        internal void BrowserCloseCompleted(bool closed)
        { if (!Stopped && process != null) BrowserStatus = closed ? "账号浏览器已关闭" : "浏览器未关闭 · 可手动关闭"; }
        internal void Stop(string reason) { Stopped = true; State = reason; launchPending = false; Awaiting = false; browserClosePending = false; Dispose(); }
        public void Dispose() { if (process != null) { process.Dispose(); process = null; } }
    }
}
