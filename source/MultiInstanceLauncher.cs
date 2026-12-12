using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace RainStrap
{
    internal sealed class MultiInstanceGate : IDisposable
    {
        private readonly string name;
        private readonly bool inspectClients;
        private Thread owner;
        private ManualResetEvent release;
        private volatile bool active;
        private static string SharedName { get { using (var current = System.Diagnostics.Process.GetCurrentProcess()) return @"Local\RainStrap.MultiInstance.Active." + current.SessionId; } }
        internal static bool IsSharedActive()
        {
            try { using (var signal = EventWaitHandle.OpenExisting(SharedName)) return signal.WaitOne(0); }
            catch (WaitHandleCannotBeOpenedException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
        public bool IsActive { get { return active; } }
        public string LastError { get; private set; }
        public MultiInstanceGate() : this("ROBLOX_singletonMutex", true) { }
        internal MultiInstanceGate(string mutexName, bool checkClients) { name = mutexName; inspectClients = checkClients; }
        public bool Start()
        {
            if (active) return true;
            LastError = "";
            if (inspectClients && RobloxLocator.RunningCount() > 0)
            { LastError = "请先自行退出 Roblox 和其他多开工具，再启用多开。"; return false; }
            if (release != null) release.Dispose();
            release = new ManualResetEvent(false);
            using (var ready = new ManualResetEvent(false))
            {
                owner = new Thread(delegate() {
                    Mutex mutex = null;
                    EventWaitHandle marker = null;
                    bool owned = false;
                    try {
                        bool created;
                        mutex = new Mutex(true, name, out created);
                        if (!created) LastError = "多开互斥体已被占用，请先退出其他多开工具或 Roblox。";
                        else {
                            owned = true;
                            if (inspectClients && name == "ROBLOX_singletonMutex") marker = new EventWaitHandle(true, EventResetMode.ManualReset, SharedName);
                            active = true;
                        }
                    }
                    catch (Exception exception) { LastError = "无法启用多开：" + exception.Message; }
                    finally { ready.Set(); }
                    try { if (active) release.WaitOne(); }
                    finally {
                        if (marker != null) { marker.Reset(); marker.Dispose(); }
                        if (owned && mutex != null) mutex.ReleaseMutex();
                        if (mutex != null) mutex.Dispose();
                        active = false;
                    }
                });
                owner.IsBackground = true; owner.Name = "Rain Strap multi-instance"; owner.Start(); ready.WaitOne();
            }
            if (!active && owner != null) { owner.Join(); owner = null; }
            return active;
        }
        public void Stop()
        {
            if (release != null) release.Set();
            if (owner != null) { owner.Join(); owner = null; }
            active = false;
        }
        public void Dispose() { Stop(); if (release != null) { release.Dispose(); release = null; } }
    }

    internal static class MultiInstanceLauncher
    {
        internal static TimeSpan LaunchInterval(int seconds)
        {
            if (seconds < 0 || seconds > 30) throw new ArgumentOutOfRangeException("seconds");
            return seconds == 0 ? TimeSpan.FromMilliseconds(350) : TimeSpan.FromSeconds(seconds);
        }

        internal static Task<string> LaunchAsync(string gameInput, AccountProfile[] accounts, int spacingSeconds, Action<string> report, CancellationToken cancellationToken)
        {
            var browser = InstalledBrowsers.Selected(false);
            return LaunchAsync(gameInput, accounts, spacingSeconds, report, cancellationToken, (account, target) => AccountBrowser.Open(account, target, browser), delegate(TimeSpan delay, CancellationToken token) { return Task.Delay(delay, token); });
        }
        internal static async Task<string> LaunchAsync(string gameInput, AccountProfile[] accounts, int spacingSeconds, Action<string> report, CancellationToken cancellationToken, Func<AccountProfile, string, int> start, Func<TimeSpan, CancellationToken, Task> wait)
        {
            var snapshot = ValidateAccounts(accounts, gameInput);
            var interval = LaunchInterval(spacingSeconds);
            int started = 0;
            for (int index = 0; index < snapshot.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                start(snapshot[index], gameInput);
                started++;
                if (report != null) report("已打开 " + snapshot[index].Name + " 的独立账号页面（" + started + "/" + snapshot.Length + "），请确认登录账号并点击 Play。");
                if (index + 1 < snapshot.Length) await wait(interval, cancellationToken);
            }
            return "已打开 " + started + " 个选定账号页面。请在各页面手动登录并点击 Play；页面打开不代表游戏已经启动。";
        }

        internal static async Task<string> LaunchPrivateAsync(PrivateServerTarget target, AccountProfile[] accounts, int spacingSeconds, Action<string> report, CancellationToken token)
        {
            var snapshot = ValidateAccounts(accounts, target.Url);
            var interval = LaunchInterval(spacingSeconds);
            var browser = InstalledBrowsers.Selected(false);
            if (!browser.Chromium) throw new InvalidOperationException("私服快捷启动需要 Edge、Chrome 或其他 Chromium 浏览器。请在启动设置切换浏览器，并在对应账号资料登录。");
            var tracker = new PrivateLaunchClients(token);
            var users = new HashSet<long>();
            var launches = new List<Task<string>>();
            try {
                foreach (var account in snapshot) {
                    token.ThrowIfCancellationRequested();
                    if (launches.Count > 0) await Task.Delay(interval, token);
                    token.ThrowIfCancellationRequested();
                    launches.Add(LaunchPrivateAccountAsync(account, target, browser, tracker, users, report, token));
                }
            }
            catch (OperationCanceledException) { }
            var results = await Task.WhenAll(launches);
            token.ThrowIfCancellationRequested();
            return String.Join("\n", results);
        }

        private static async Task<string> LaunchPrivateAccountAsync(AccountProfile account, PrivateServerTarget target, InstalledBrowser browser,
            PrivateLaunchClients tracker, HashSet<long> users, Action<string> report, CancellationToken token)
        {
            string label = account.Name + " · ";
            try {
                if (report != null) report(label + "正在打开账号网页 · 如有提示，请登录或允许打开 Roblox。");
                long user = await AccountSession.IdentifyAsync(account, browser, token);
                lock (users) if (!users.Add(user)) return label + "此资料登录了重复账号 · 已跳过";
                var baseline = await Task.Run(() => new HashSet<string>(MemoryController.Enumerate().Select(client => client.Key)), token);
                DateTime requested = DateTime.UtcNow;
                if (report != null) report(label + "正在启动私人服务器…");
                await AccountSession.LaunchAsync(account, user, target, browser, token);
                if (report != null) report(label + "等待新客户端与账号确认…");
                if (!await tracker.WaitAsync(user, baseline, requested))
                    return label + "未确认此账号进入游戏，网页已保留。";
                bool closed;
                try { closed = await AccountSession.CloseConfirmedBrowserAsync(account, token); }
                catch (OperationCanceledException) { token.ThrowIfCancellationRequested(); closed = false; }
                catch (Exception) { closed = false; }
                return label + (closed ? "已进入游戏，账号浏览器已关闭。" : "已进入游戏，账号网页可手动关闭。");
            }
            catch (OperationCanceledException) {
                token.ThrowIfCancellationRequested();
                return label + "浏览器响应超时，请检查账号网页。";
            }
            catch (Exception error) {
                return label + (error is ArgumentException || error is InvalidOperationException ? error.Message : "账号网页或客户端暂不可用，请检查后重试。");
            }
        }

        private static AccountProfile[] ValidateAccounts(AccountProfile[] accounts, string target)
        {
            if (accounts == null || accounts.Length == 0) throw new ArgumentException("请先勾选至少一个账号。");
            AccountBrowser.NormalizeTarget(target);
            var seen = new HashSet<Guid>();
            return accounts.Select(account => {
                Guid id;
                if (account == null || !Guid.TryParseExact(account.Id, "N", out id)) throw new ArgumentException("账号资料无效。");
                if (!seen.Add(id)) throw new ArgumentException("选择中包含重复账号。");
                return new AccountProfile { Id = id.ToString("N"), Name = account.Name };
            }).ToArray();
        }

        private sealed class PrivateLaunchClients
        {
            private readonly CancellationToken token;
            private readonly RobloxProcessIdentity identity = new RobloxProcessIdentity();
            private readonly object sync = new object();
            private Task<Snapshot> scan;
            private DateTime lastScan;

            private sealed class Snapshot
            {
                internal List<MemoryClient> Clients;
                internal Dictionary<string, long> Users;
            }

            internal PrivateLaunchClients(CancellationToken token) { this.token = token; }

            private Task<Snapshot> ReadAsync()
            {
                lock (sync) {
                    DateTime now = DateTime.UtcNow;
                    if (scan == null || (scan.IsCompleted && now - lastScan >= TimeSpan.FromSeconds(2))) {
                        lastScan = now;
                        scan = Task.Run(() => {
                            var clients = MemoryController.Enumerate();
                            var users = identity.Discover(clients, token).Where(record => record.UserId > 0).ToDictionary(record => record.Key, record => record.UserId);
                            return new Snapshot { Clients = clients, Users = users };
                        }, token);
                    }
                    return scan;
                }
            }

            internal async Task<bool> WaitAsync(long user, HashSet<string> baseline, DateTime requested)
            {
                var waiting = Stopwatch.StartNew();
                while (waiting.Elapsed < TimeSpan.FromSeconds(120)) {
                    token.ThrowIfCancellationRequested();
                    var current = await ReadAsync().ConfigureAwait(false);
                    var matches = RecoveryMachine.MatchingClients(current.Clients, current.Users, user, baseline, requested);
                    if (matches.Length == 1) {
                        try { using (var process = new NativeRecoveryProcess(matches[0])) if (process.Read() == ClientLife.Alive) return true; }
                        catch (Win32Exception) { }
                        catch (InvalidOperationException) { }
                    }
                    await Task.Delay(2000, token).ConfigureAwait(false);
                }
                return false;
            }
        }
    }
}
