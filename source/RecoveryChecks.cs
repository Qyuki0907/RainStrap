using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Web.Script.Serialization;

namespace RainStrap
{
    internal static class RecoveryChecks
    {
        private sealed class FakeProcess : IRecoveryProcess
        {
            public MemoryClient Client { get; private set; }
            internal ClientLife Life = ClientLife.Alive;
            internal bool Disposed;
            internal FakeProcess(MemoryClient client) { Client = client; }
            public ClientLife Read() { return Life; }
            public void Dispose() { Disposed = true; }
        }

        internal static void Run(string fixture, List<string> results)
        {
            const string token = "00000000000000000000000000000000";
            var target = PrivateServerTarget.Parse("https://www.roblox.com/games/123/Test?privateServerLinkCode=" + token);
            Check(target.PlaceId == "123" && target.LinkCode == token && !target.Shared, "私服链接保留正确 Place ID 与访问码", results);
            Check(PrivateServerTarget.Parse("https://www.roblox.com/share?code=" + token + "&type=Server").Shared, "支持官方 Server 分享链接", results);
            var share = PrivateServerTarget.Parse(" https://www.roblox.com/share?type=Server&code=" + token + " ");
            Check(share.Shared && share.Url == "https://www.roblox.com/share?code=" + token + "&type=Server", "私人服务器设置页生成的分享链接可直接粘贴且保留完整访问码", results);
            Check(share.BrowserUrl == "https://www.roblox.com/share-links?code=" + token + "&type=Server" &&
                AccountBrowser.NormalizeTarget(share.Url.Replace("/share?", "/share/?")) == share.BrowserUrl &&
                PrivateServerTarget.Parse(share.BrowserUrl + "&pid=Server").Url == share.Url &&
                target.BrowserUrl.Contains("/games/123/Test?"), "分享链接直达现行官网入口并移除跟踪参数，旧版带游戏名的链接保留路径", results);
            bool configureRejected = false;
            try { PrivateServerTarget.Parse("https://www.roblox.com/private-server/configure/123"); }
            catch (ArgumentException error) { configureRejected = error.Message.Contains("配置页"); }
            Check(configureRejected, "误贴配置页时明确提示复制下方的私人服务器链接", results);
            foreach (string url in new[] { "https://evil.test/games/123?privateServerLinkCode=" + token, "http://www.roblox.com/games/123?privateServerLinkCode=" + token, "https://www.roblox.com:444/games/123?privateServerLinkCode=" + token, "https://user@www.roblox.com/games/123?privateServerLinkCode=" + token, target.Url + "#x", target.Url + "&privateServerLinkCode=again", "https://www.roblox.com/share?code=" + token + "&type=Experience", "https://www.roblox.com/games/123" }) {
                bool rejected = false; try { PrivateServerTarget.Parse(url); } catch (ArgumentException) { rejected = true; }
                Check(rejected, "重连拒绝非私服、外域或歧义链接（不记录访问码）", results);
            }
            var account = new AccountProfile { Id = Guid.NewGuid().ToString("N"), Name = "测试账号" };
            var prefs = new LauncherPreferences { PreferLowPing = true, MultiPrivateServerLink = share.Url, Recovery = new RecoveryOptions { AccountIds = new[] { account.Id }, PrivateServerLink = target.Url } };
            string data = Path.Combine(fixture, "recovery-preferences"); PreferencesStore.Save(prefs, data); var loaded = PreferencesStore.Load(data);
            Check(loaded.PreferLowPing && loaded.Recovery.AccountIds.Single() == account.Id && loaded.Recovery.PrivateServerLink == target.Url, "服务器优选与守护账号、私服设置保存往返（不保存运行 PID）", results);
            Check(loaded.MultiPrivateServerLink == share.Url && loaded.Recovery.ServerFor(account.Id) == target.Url, "快捷多开私服与每个账号的守护私服可独立保存", results);
            var secondId = Guid.NewGuid().ToString("N");
            Check(loaded.Recovery.ServerFor(account.Id) == target.Url && loaded.Recovery.ServerFor(secondId) == "",
                "旧版共用私服链接只迁移到原先选中的账号", results);
            loaded.Recovery.AccountServers[secondId] = share.Url;
            PreferencesStore.Save(loaded, data);
            var rules = PreferencesStore.Load(data).Recovery;
            Check(rules.ServerFor(account.Id) == target.Url && rules.ServerFor(secondId) == share.Url,
                "两个账号分别读取自己的私人服务器链接", results);
            string script = AccountSession.BuildJoinExpression(target, 100);
            Check(script.Contains("joinPrivateGame(Number(p[2]),null,privateCode)") && script.Contains("wrong-account") && script.Contains("not-found") && !script.Contains("document.cookie"), "账号网页验证私服访问码和身份，单独提示 404", results);
            var launchTime = DateTime.UtcNow;
            var oldClient = Client(1000, launchTime.AddMinutes(-1));
            var wrongUser = Client(1001, launchTime.AddSeconds(1));
            var correctClient = Client(1002, launchTime.AddSeconds(1));
            Check(RecoveryMachine.MatchingClients(new[] { oldClient, wrongUser, correctClient }, new Dictionary<string, long> {
                { oldClient.Key, 100 }, { wrongUser.Key, 200 }, { correctClient.Key, 100 }
            }, 100, new HashSet<string> { oldClient.Key }, launchTime).Single() == correctClient,
                "快捷多开只把该次新启动且账号匹配的客户端用于浏览器关闭确认", results);
            Check(BrowserPage.IsLocalSocket("ws://127.0.0.1:1234/devtools/page/id", 1234) && !BrowserPage.IsLocalSocket("ws://evil.test:1234/devtools/page/id", 1234) && !BrowserPage.IsLocalSocket("ws://127.0.0.1:4567/devtools/page/id", 1234), "自动账号接口仅连接对应本地回环端口", results);
            string loginArgs = AccountBrowser.BuildArguments(account, "https://www.roblox.com/login");
            Check(loginArgs.Contains("--disable-extensions ") && loginArgs.Contains("--disable-background-mode ") && loginArgs.Contains("--user-data-dir=") && !loginArgs.Contains("--incognito"), "新账号登录浏览器禁用扩展及后台驻留，继续保留各自登录资料", results);
            Check(AccountBrowser.NormalizeTarget("https://www.roblox.com/home") == "https://www.roblox.com/home" && AccountBrowser.BuildArguments(account, "https://www.roblox.com/home") == AccountBrowser.BuildArguments(account, ""), "守护自动打开官方首页时不再被误判为无效游戏地址，无需预先手动开网页", results);
            string remembered = Path.Combine(fixture, "known-recovery-accounts");
            RecoveryAccountIdentities.Remember(account.Id, 100, remembered);
            var otherProfile = new AccountProfile { Id = Guid.NewGuid().ToString("N"), Name = account.Name };
            RecoveryAccountIdentities.Remember(otherProfile.Id, 200, remembered);
            var known = RecoveryAccountIdentities.Load(remembered);
            Check(known[account.Id] == 100 && known[otherProfile.Id] == 200, "已确认账号的公开用户 ID 按独立资料标识保存，不根据别名猜测身份", results);
            RecoveryAccountIdentities.Remember(account.Id, 300, remembered);
            Check(RecoveryAccountIdentities.Load(remembered)[account.Id] == 300 && RecoveryAccountIdentities.Load(remembered)[otherProfile.Id] == 200, "重新验证账号后只更新该资料的身份，其他账号映射保持不变", results);
            string brokenRegistry = Path.Combine(remembered, "recovery-identities.json"); File.WriteAllText(brokenRegistry, "{broken}"); bool brokenPreserved = false;
            try { RecoveryAccountIdentities.Remember(account.Id, 100, remembered); } catch (InvalidDataException) { brokenPreserved = File.ReadAllText(brokenRegistry) == "{broken}"; }
            Check(RecoveryAccountIdentities.Load(remembered).Count == 0 && brokenPreserved, "身份缓存损坏时回退到网页确认，保留原文件而不覆盖或误绑账号", results);
            bool badIdentity = false; try { RecoveryAccountIdentities.Remember(account.Id, 0, remembered); } catch (ArgumentException) { badIdentity = true; }
            Check(badIdentity, "零用户 ID 不写入守护账号缓存", results);
            int enableCalls = 0; string waiting;
            Check(RecoveryLaunchPolicy.Prepare(false, false, 0, () => { enableCalls++; return true; }, out waiting) && enableCalls == 1 && waiting == null, "没有游戏时守护自行准备多开服务，无需先到账号多开器启动", results);
            enableCalls = 0;
            Check(RecoveryLaunchPolicy.Prepare(false, true, 2, () => { enableCalls++; return false; }, out waiting) && enableCalls == 0, "已有共享多开服务时直接使用，不要求手动重新启用", results);
            Check(!RecoveryLaunchPolicy.Prepare(false, false, 1, () => { enableCalls++; return true; }, out waiting) && enableCalls == 0 && waiting.Contains("自动"), "已有外部游戏占用启动环境时继续等待并自动准备，不停止所有账号守护", results);
            Check(!RecoveryLaunchPolicy.Prepare(false, false, 0, () => false, out waiting) && waiting.Contains("自动重试"), "启动环境暂不可用时等待自动重试，不要求切到多开器手动启动", results);
            var browserLease = AccountBrowserLease.Parse(fixture, new[] { "1234", "/devtools/browser/0000-aaaa" });
            Check(browserLease != null && browserLease.Matches(AccountBrowserLease.Parse(fixture, new[] { "1234", "/devtools/browser/0000-aaaa" })), "账号浏览器关闭凭据包含资料路径、端口及浏览器实例标识", results);
            Check(!browserLease.Matches(AccountBrowserLease.Parse(fixture, new[] { "1235", "/devtools/browser/0000-aaaa" })) && !browserLease.Matches(AccountBrowserLease.Parse(fixture, new[] { "1234", "/devtools/browser/new-instance" })) && !browserLease.Matches(AccountBrowserLease.Parse(Path.Combine(fixture, "other-account"), new[] { "1234", "/devtools/browser/0000-aaaa" })), "账号资料、端口或浏览器实例已变化时拒绝关闭，避免误关后来打开的窗口", results);
            Check(AccountBrowserLease.Parse(fixture, new[] { "0", "/devtools/browser/abc" }) == null && AccountBrowserLease.Parse(fixture, new[] { "1234", "/devtools/page/abc" }) == null && AccountBrowserLease.Parse(fixture, new[] { "1234", "/devtools/browser/abc?x=1" }) == null && AccountBrowserLease.Parse(fixture, new[] { "1234", "/devtools/browser/" }) == null, "浏览器关闭凭据拒绝无效端口、页面端点和附加查询参数", results);

            var now = DateTime.UtcNow; var old = Client(10, now.AddMinutes(-1)); var newer = Client(10, now.AddSeconds(15));
            var clients = new List<MemoryClient>(); var identities = new Dictionary<string, long>(); FakeProcess lease = null;
            var rememberedId = new Dictionary<string, long> { { account.Id, 100 } };
            Check(RecoveryAccountIdentities.RunningUser(account.Id, rememberedId, new[] { old }, new Dictionary<string, long> { { old.Key, 100 } }) == 100, "账号缓存仅配合当前游戏日志匹配，已有正确 PID 时才跳过网页确认", results);
            Check(RecoveryAccountIdentities.RunningUser(account.Id, rememberedId, clients, identities) == 0 && RecoveryAccountIdentities.RunningUser(account.Id, rememberedId, new[] { old }, new Dictionary<string, long> { { old.Key, 200 } }) == 0, "没有对应游戏或已有游戏属于其他账号时重新自动打开网页验证，不被旧身份缓存卡住", results);
            Func<MemoryClient, IRecoveryProcess> acquire = client => lease = new FakeProcess(client);
            using (var takeover = new RecoveryMachine(account, 100, 5, 2, true, false)) {
                clients.Add(old); identities[old.Key] = 100;
                Check(!takeover.Step(now, clients, identities, acquire, false) && takeover.BoundPid == 10 && !takeover.TakeBrowserCloseRequest() && takeover.BrowserStatus == null, "已知账号已有匹配 PID 时直接守护，不打开或清理浏览器，也不依赖多开开关", results);
                lease.Life = ClientLife.Exited; clients.Clear(); takeover.Step(now, clients, identities, acquire);
                Check(!takeover.Step(now.AddSeconds(5), clients, identities, acquire, false, "等待自动准备") && !takeover.Stopped && takeover.Attempts == 0, "启动环境尚未就绪时保留守护及重试额度", results);
                takeover.Step(now.AddSeconds(6), clients, identities, acquire); takeover.LaunchCompleted(now.AddSeconds(6), true);
                var relaunched = Client(15, now.AddSeconds(7)); clients.Add(relaunched); identities[relaunched.Key] = 100; takeover.Step(now.AddSeconds(8), clients, identities, acquire);
                Check(takeover.BoundPid == 15 && takeover.TakeBrowserCloseRequest(), "直接接管的游戏崩溃后可自动打开网页重连，并在新 PID 确认后清理浏览器", results);
            }
            clients.Clear(); identities.Clear();
            using (var machine = new RecoveryMachine(account, 100, 10, 2, true)) {
                Check(machine.Step(now, clients, identities, acquire) && machine.Attempts == 0, "明确点击启动并守护后，未运行账号可以首次启动且不消耗崩溃重试次数", results);
                machine.LaunchCompleted(now, true);
                Check(!machine.Step(now.AddSeconds(1), clients, identities, acquire) && machine.Awaiting && machine.BoundPid == 0, "网页请求已提交仍只显示等待，不误报已绑定或重复启动", results);
                Check(!machine.TakeBrowserCloseRequest(), "只发出游戏协议时保留浏览器，不提前关闭登录及允许启动提示", results);
                clients.Add(old); identities[old.Key] = 100;
                machine.Step(now.AddSeconds(2), clients, identities, acquire);
                Check(machine.BoundPid == 0, "首次启动也不能误绑定启动前的旧客户端", results);
                clients.Clear(); clients.Add(newer); identities[newer.Key] = 100;
                machine.Step(now.AddSeconds(16), clients, identities, acquire);
                Check(machine.BoundPid == 10 && !machine.Awaiting, "首次启动通过新进程及账号身份确认后进入守护", results);
                Check(machine.TakeBrowserCloseRequest() && !machine.TakeBrowserCloseRequest(), "确认对应账号 PID 后仅发出一次浏览器关闭请求", results);
                machine.BrowserCloseCompleted(false);
                Check(machine.BoundPid == 10 && !machine.Stopped && machine.BrowserStatus.Contains("手动关闭"), "浏览器未能关闭时继续守护游戏并提供可见提示", results);
                lease.Life = ClientLife.Exited; clients.Clear(); machine.Step(now.AddSeconds(17), clients, identities, acquire);
                Check(machine.Step(now.AddSeconds(27), clients, identities, acquire) && machine.Attempts == 1, "首次启动后的真实退出触发第一次崩溃重试", results);
                machine.LaunchCompleted(now.AddSeconds(27), true); var nextClient = Client(20, now.AddSeconds(28)); clients.Add(nextClient); identities[nextClient.Key] = 100;
                machine.Step(now.AddSeconds(29), clients, identities, acquire);
                Check(machine.TakeBrowserCloseRequest(), "崩溃重启绑定新 PID 后再次关闭本次账号浏览器", results);
            }
            clients.Clear();
            clients.Add(old); identities.Remove(old.Key);
            using (var machine = new RecoveryMachine(account, 100, 10, 2, true)) {
                Check(!machine.Step(now, clients, identities, acquire) && machine.BoundPid == 0, "有身份尚未识别的游戏时等待识别，不重复打开可能已存在的账号", results);
                identities[old.Key] = 100;
                Check(!machine.Step(now, clients, identities, acquire) && machine.BoundPid == 10 && machine.Attempts == 0, "启动并守护可以直接接管已运行的匹配账号，无需重新进游戏", results);
            }
            clients.Clear(); identities.Clear();
            using (var machine = new RecoveryMachine(account, 100, 10, 2, true)) {
                machine.Step(now, clients, identities, acquire);
                machine.LaunchCompleted(now.AddSeconds(10), true);
                var beforeReply = Client(19, now.AddSeconds(1)); clients.Add(beforeReply); identities[beforeReply.Key] = 100;
                machine.Step(now.AddSeconds(11), clients, identities, acquire);
                Check(machine.BoundPid == 19, "浏览器较晚返回时，仍能确认请求发出后已经启动的正确客户端", results);
            }
            clients.Clear(); identities.Clear();
            using (var machine = new RecoveryMachine(account, 100, 10, 2, true)) {
                Check(!machine.Step(now, clients, identities, acquire, false) && machine.Attempts == 0 && machine.Step(now, clients, identities, acquire, true), "多个账号首次加入也串行排队，不同时触发协议", results);
                machine.LaunchCompleted(now, false);
                Check(machine.Stopped && !machine.Step(now.AddHours(1), clients, identities, acquire), "首次启动失败后暂停并等待用户处理，不循环弹网页", results);
            }
            using (var machine = new RecoveryMachine(account, 100, 10, 2)) {
                Check(!machine.Step(now, clients, identities, acquire) && !machine.Step(now.AddHours(1), clients, identities, acquire), "从未绑定真实账号 PID 时不凭空自动启动", results);
                clients.Add(old); identities[old.Key] = 200;
                machine.Step(now, clients, identities, acquire); Check(machine.BoundPid == 0, "其他账号 PID 不会被选定账号守护接管", results);
                identities[old.Key] = 100; machine.Step(now, clients, identities, acquire);
                Check(machine.BoundPid == 10, "只绑定已核实账号 ID 的唯一进程", results);
                clients.Clear(); lease.Life = ClientLife.Unknown;
                Check(!machine.Step(now.AddSeconds(2), clients, identities, acquire) && machine.BoundPid == 10, "快照缺失及查询未知不能误判进程退出", results);
                lease.Life = ClientLife.Alive;
                Check(!machine.Step(now.AddSeconds(3), clients, identities, acquire), "仍存活的保留句柄不会重启", results);
                lease.Life = ClientLife.Exited;
                Check(!machine.Step(now.AddSeconds(4), clients, identities, acquire) && lease.Disposed && machine.BoundPid == 0, "真实退出后释放旧句柄并进入冷却", results);
                Check(!machine.Step(now.AddSeconds(13), clients, identities, acquire), "退出等待时间未到不发起启动", results);
                Check(!machine.Step(now.AddSeconds(14), clients, identities, acquire, false) && machine.Attempts == 0, "其他账号启动待确认时串行排队且不消耗重试次数", results);
                Check(machine.Step(now.AddSeconds(14), clients, identities, acquire) && machine.Attempts == 1 && !machine.Step(now.AddSeconds(15), clients, identities, acquire), "一次退出只发出一个启动请求", results);
                machine.LaunchCompleted(now.AddSeconds(14), true); clients.Add(newer); identities[newer.Key] = 200;
                machine.Step(now.AddSeconds(16), clients, identities, acquire); Check(machine.Awaiting && machine.BoundPid == 0, "新 PID 的账号不同则不能报告重连已确认", results);
                identities[newer.Key] = 100; machine.Step(now.AddSeconds(17), clients, identities, acquire);
                Check(!machine.Awaiting && machine.BoundPid == 10 && newer.Key != old.Key, "PID 被复用时按新启动时间和账号重新绑定", results);
                clients.Clear(); lease.Life = ClientLife.Exited; machine.Step(now.AddSeconds(18), clients, identities, acquire);
                Check(machine.Step(now.AddSeconds(28), clients, identities, acquire), "第二次已确认退出可再次重连", results);
                machine.LaunchCompleted(now.AddSeconds(28), true);
                var third = Client(12, now.AddSeconds(29)); clients.Add(third); identities[third.Key] = 100; machine.Step(now.AddSeconds(30), clients, identities, acquire);
                clients.Clear(); lease.Life = ClientLife.Exited; machine.Step(now.AddSeconds(31), clients, identities, acquire);
                Check(!machine.Step(now.AddSeconds(41), clients, identities, acquire) && machine.Stopped && machine.Attempts == 2, "连续快速崩溃达到上限后暂停，防止重启风暴", results);
            }
            clients.Clear(); clients.Add(old); identities[old.Key] = 100;
            using (var machine = new RecoveryMachine(account, 100, 5, 3)) {
                var duplicate = Client(11, now); clients.Add(duplicate); identities[duplicate.Key] = 100; machine.Step(now, clients, identities, acquire);
                Check(machine.BoundPid == 0, "同账号多个进程时不猜测绑定", results);
                clients.Remove(duplicate); machine.Step(now, clients, identities, acquire); clients.Clear(); lease.Life = ClientLife.Exited; machine.Step(now, clients, identities, acquire); machine.Step(now.AddSeconds(5), clients, identities, acquire); machine.LaunchCompleted(now.AddSeconds(5), true);
                Check(!machine.Step(now.AddSeconds(124), clients, identities, acquire) && !machine.Stopped, "新客户端在身份确认时限内不会重复拉起", results);
                Check(!machine.Step(now.AddSeconds(125), clients, identities, acquire) && machine.Stopped, "120 秒没有新账号 PID 确认则暂停，避免重复协议请求", results);
            }
            clients.Add(old);
            using (var machine = new RecoveryMachine(account, 100, 5, 3)) {
                machine.Step(now, clients, identities, acquire); lease.Life = ClientLife.Exited; clients.Clear(); machine.Step(now, clients, identities, acquire); machine.Step(now.AddSeconds(5), clients, identities, acquire); machine.LaunchCompleted(now.AddSeconds(5), true);
                var stable = Client(30, now.AddSeconds(6)); clients.Add(stable); identities[stable.Key] = 100; machine.Step(now.AddSeconds(7), clients, identities, acquire);
                Check(machine.Attempts == 1, "重启后刚确认 PID 不立即清零连续崩溃次数", results);
                machine.Step(now.AddMinutes(6), clients, identities, acquire); Check(machine.Attempts == 0, "稳定存活超过五分钟后恢复重试额度", results);
            }
            clients.Clear(); clients.Add(old);
            using (var machine = new RecoveryMachine(account, 100, 5, 3)) {
                machine.Step(now, clients, identities, acquire); machine.Stop("manual"); lease.Life = ClientLife.Exited;
                Check(!machine.Step(now.AddHours(1), clients, identities, acquire) && lease.Disposed, "手动停止或关闭启动器后不会继续重启", results);
                machine.LaunchCompleted(now, true); Check(!machine.Awaiting, "取消后迟到的网页启动结果不能重新启用守护", results);
                Check(!machine.TakeBrowserCloseRequest(), "停止守护后不会再关闭账号浏览器", results);
            }

            string id1 = "00000000-0000-0000-0000-000000000001", id2 = "00000000-0000-0000-0000-000000000002";
            var page = ServerSelectionService.Parse("{\"data\":[{\"id\":\"" + id1 + "\",\"playing\":1,\"maxPlayers\":20,\"ping\":50},{\"id\":\"" + id2 + "\",\"playing\":20,\"maxPlayers\":20,\"ping\":1},{\"id\":\"00000000-0000-0000-0000-000000000003\",\"playing\":1,\"maxPlayers\":20,\"ping\":0}],\"nextPageCursor\":\"repeat\"}", "123");
            Check(page.Servers.Count == 2 && page.Servers.All(server => server.OpenSlots == 19 && !server.ToString().Contains("ms")), "公开候选排除满员，保留未知延迟且不显示报告 Ping", results);
            var regionRows = new[] {
                new PublicServer { Id = "unverified", PlaceId = "123", City = "Tokyo" },
                new PublicServer { Id = id1, PlaceId = "123", City = "Tokyo" },
                new PublicServer { Id = id2, PlaceId = "123", City = "Tokyo" }
            };
            var regionMatches = ServerSelectionService.MergeRegion(page.Servers.Concat(new[] {
                new PublicServer { Id = id2, PlaceId = "123", Playing = 20, Capacity = 20 }
            }), regionRows);
            Check(regionMatches.Count == 2 && regionMatches[0].Id == id1 && regionMatches[0].City == "Tokyo" &&
                regionMatches[0].OpenSlots == 19 && regionMatches[1].Id == "unverified" && regionMatches[1].Capacity == 0,
                "地区候选核对官方人数，过滤已知满员，未知空位排在后面", results);
            var destination = new Uri("https://games.roblox.com/v1/games/123/servers/Public");
            var proxy = new System.Net.WebProxy("http://127.0.0.1:8080");
            Check(ServerSelectionService.ResolveProxy(destination, proxy).GetProxy(destination).Equals(proxy.Address) &&
                ServerSelectionService.ResolveProxy(destination, new System.Net.WebProxy()) == null &&
                ServerSelectionService.ResolveProxy(destination, new System.Net.WebProxy(proxy.Address, false, new[] { @"^https://games\.roblox\.com" })) == null,
                "服务器查询采用 Windows 代理结果并遵循域名绕过规则", results);
            int calls = 0;
            var selected = ServerSelectionService.CollectAsync(CancellationToken.None, (cursor, ct) => {
                calls++; var response = new PublicServerPage { Next = "repeat" }; response.Servers.Add(page.Servers[0]);
                if (calls > 1) response.Servers.Add(new PublicServer { Id = id2, PlaceId = "123", Playing = 2, Capacity = 30 }); return Task.FromResult(response);
            }).GetAwaiter().GetResult();
            Check(calls == 2 && selected.Count == 2 && selected[0].Id == id2, "服务器分页去重、重复游标中止并按空位数排序", results);
            calls = 0;
            ServerSelectionService.CollectAsync(CancellationToken.None, (cursor, ct) => { calls++; return Task.FromResult(new PublicServerPage { Next = calls.ToString() }); }).GetAwaiter().GetResult();
            Check(calls == 3, "扫描有三页硬上限，不无限占用网络", results);
            using (var cancellation = new CancellationTokenSource()) {
                cancellation.Cancel(); bool canceled = false;
                try { ServerSelectionService.CollectAsync(cancellation.Token, (cursor, ct) => { throw new InvalidOperationException("must not fetch"); }).GetAwaiter().GetResult(); } catch (OperationCanceledException) { canceled = true; }
                Check(canceled, "取消扫描时不继续发出网络请求", results);
            }
            bool privateRejected = false; try { ServerSelectionService.Place(target.Url); } catch (ArgumentException) { privateRejected = true; }
            Check(privateRejected && ServerSelectionService.Place("123") == "123", "私服固定目标不被公开服务器优选替换", results);
            using (var own = Process.GetCurrentProcess()) using (var handle = MemoryNative.OpenProcess(0x1000, false, own.Id)) {
                var client = new MemoryClient { ProcessId = own.Id, Started = MemoryNative.StartTime(handle), ImagePath = MemoryNative.ImagePath(handle) };
                using (var watch = new NativeRecoveryProcess(client)) Check(watch.Read() == ClientLife.Alive, "原生只读保留句柄能准确确认测试进程仍存活", results);
            }
        }

        private static MemoryClient Client(int pid, DateTime now) { return new MemoryClient { ProcessId = pid, Started = now.ToFileTimeUtc(), ImagePath = "fixture\\RobloxPlayerBeta.exe", SessionId = 1 }; }
        internal static int NetworkCheck(string output)
        {
            Directory.CreateDirectory(output); var results = new List<string>();
            try {
                var scan = new ServerSelectionService().SearchAsync("15532962292", CancellationToken.None).GetAwaiter().GetResult();
                var servers = scan.Servers;
                Check(servers.Count > 0 && servers.SequenceEqual(servers.OrderByDescending(server => server.OpenSlots).ThenBy(server => server.Id, StringComparer.Ordinal)), "实时官方服务器列表可读取、过滤并按空位排序（未加入游戏）", results);
                results.Add("INFO " + scan.RouteLabel + " · 候选 " + servers.Count);
                var regional = new ServerSelectionService().SearchRegionAsync("2753915549", "JP", CancellationToken.None).GetAwaiter().GetResult();
                Check(regional.Servers.Count > 0 && regional.Servers.All(server => server.PlaceId == "2753915549" &&
                    server.City.Length > 0 && server.OpenSlots >= 0), "真实 RoValra 日本区服查询返回有效候选", results);
                results.Add("INFO 区服候选 " + regional.Servers.Count + " · 官方人数已核对 " + regional.Servers.Count(server => server.Capacity > 0));
                string browser = AccountBrowser.FindBrowser(); if (browser == null) throw new FileNotFoundException("未找到用于隔离验证的浏览器。");
                string profile = Path.Combine(Path.GetFullPath(output), "isolated-browser-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(profile);
                var arguments = "--headless=new --disable-gpu --disable-extensions --disable-background-mode --no-first-run --no-default-browser-check --remote-debugging-port=0 --remote-debugging-address=127.0.0.1 --user-data-dir=" + WindowsArguments.QuoteArgument(profile) + " about:blank";
                using (var child = Process.Start(new ProcessStartInfo(browser, arguments) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden })) {
                    BrowserPage page = null;
                    try {
                        string active = Path.Combine(profile, "DevToolsActivePort"); var watch = Stopwatch.StartNew();
                        while (!File.Exists(active) && watch.ElapsedMilliseconds < 20000) Thread.Sleep(100);
                        int port = Int32.Parse(File.ReadAllLines(active)[0]);
                        page = BrowserPage.OpenAsync(port, "about:blank", CancellationToken.None).GetAwaiter().GetResult();
                        object value = page.EvaluateAsync("Promise.resolve(6*7)", true, CancellationToken.None).GetAwaiter().GetResult();
                        Check(Convert.ToInt32(value) == 42, "真实 Edge/Chrome 本地 WebSocket 支持异步页面调用；仅使用无登录临时资料", results);
                        var target = PrivateServerTarget.Parse("https://www.roblox.com/games/123?privateServerLinkCode=00000000000000000000000000000000");
                        string expression = AccountSession.BuildJoinExpression(target, 100);
                        const string browserFixture = "');const document={title:'',getElementById:()=>null,querySelector:s=>s.startsWith('meta')?{getAttribute:()=>\"100\"}:null};const Roblox={GameLauncher:{joinPrivateGame:(...a)=>{call=a}}};const window={Roblox};const outcome=eval(";
                        string harness = "(()=>{let call=null;const location=new URL('" + target.Url + browserFixture + new JavaScriptSerializer().Serialize(expression) + ");return {outcome,call};})()";
                        var invoked = page.EvaluateAsync(harness, false, CancellationToken.None).GetAwaiter().GetResult() as IDictionary<string, object>;
                        var parameters = invoked == null ? null : invoked["call"] as object[];
                        Check(invoked != null && (string)invoked["outcome"] == "sent" && parameters != null && Convert.ToInt32(parameters[0]) == 123 && parameters[1] == null && (string)parameters[2] == target.LinkCode, "真实 JavaScript 引擎验证官方私服函数三参数与账号检查（模拟网页，不启动 Roblox）", results);
                        harness = harness.Replace("getAttribute:()=>\"100\"", "getAttribute:()=>\"200\"");
                        invoked = page.EvaluateAsync(harness, false, CancellationToken.None).GetAwaiter().GetResult() as IDictionary<string, object>;
                        Check(invoked != null && (string)invoked["outcome"] == "wrong-account" && invoked["call"] == null, "真实 JavaScript 引擎中账号不符时完全不发起启动", results);
                        var share = PrivateServerTarget.Parse("https://www.roblox.com/share?code=00000000000000000000000000000000&type=Server");
                        expression = AccountSession.BuildJoinExpression(share, 100);
                        harness = "(()=>{let call=null;const location=new URL('" + target.Url + browserFixture + new JavaScriptSerializer().Serialize(expression) + ");return {outcome,call};})()";
                        invoked = page.EvaluateAsync(harness, false, CancellationToken.None).GetAwaiter().GetResult() as IDictionary<string, object>;
                        parameters = invoked == null ? null : invoked["call"] as object[];
                        Check(invoked != null && (string)invoked["outcome"] == "sent" && parameters != null && Convert.ToInt32(parameters[0]) == 123 && (string)parameters[2] == target.LinkCode, "分享链接官方跳转后使用页面的私服访问码加入，不跳转公开服务器", results);
                        invoked = page.EvaluateAsync(harness.Replace("getAttribute:()=>\"100\"", "getAttribute:()=>\"200\""), false, CancellationToken.None).GetAwaiter().GetResult() as IDictionary<string, object>;
                        Check(invoked != null && (string)invoked["outcome"] == "wrong-account" && invoked["call"] == null, "分享链接跳转后的登录身份不符时阻止加入", results);
                        invoked = page.EvaluateAsync(harness.Replace(target.Url, "https://www.roblox.com/games/123"), false, CancellationToken.None).GetAwaiter().GetResult() as IDictionary<string, object>;
                        Check(invoked != null && (string)invoked["outcome"] == "loading" && invoked["call"] == null, "分享链接未解析出私服访问码时保持等待，不点击普通游戏按钮", results);
                        invoked = page.EvaluateAsync(harness.Replace(target.Url, share.BrowserUrl).Replace("getElementById:()=>null", "getElementById:()=>({getAttribute:key=>key==='data-link-type'?'Server':'" + share.LinkCode + "'})"), false, CancellationToken.None).GetAwaiter().GetResult() as IDictionary<string, object>;
                        Check(invoked != null && (string)invoked["outcome"] == "share-page" && invoked["call"] == null, "现行分享页交由官网启动，避免重复发出加入请求", results);
                        invoked = page.EvaluateAsync(harness.Replace("title:''", "title:'404 Not Found'"), false, CancellationToken.None).GetAwaiter().GetResult() as IDictionary<string, object>;
                        Check(invoked != null && (string)invoked["outcome"] == "not-found" && invoked["call"] == null, "可识别无正文的 nginx 404，不执行启动", results);
                        Check(!BrowserPage.CloseBrowserAsync(port, "/devtools/browser/wrong-instance", CancellationToken.None).GetAwaiter().GetResult() && Convert.ToInt32(page.EvaluateAsync("6*7", false, CancellationToken.None).GetAwaiter().GetResult()) == 42, "真实浏览器实例标识不符时不发送关闭命令，窗口仍可用", results);
                        var browserLease = AccountBrowserLease.Read(profile);
                        bool canceledClose = false;
                        using (var canceled = new CancellationTokenSource()) { canceled.Cancel(); try { BrowserPage.CloseBrowserAsync(port, browserLease.BrowserPath, canceled.Token).GetAwaiter().GetResult(); } catch (OperationCanceledException) { canceledClose = true; } catch (System.Net.WebException) { canceledClose = true; } }
                        Check(canceledClose && Convert.ToInt32(page.EvaluateAsync("6*7", false, CancellationToken.None).GetAwaiter().GetResult()) == 42, "取消浏览器清理时不关闭隔离浏览器", results);
                        bool browserClosed = BrowserPage.CloseBrowserAsync(port, browserLease.BrowserPath, CancellationToken.None).GetAwaiter().GetResult();
                        Check(browserClosed && child.WaitForExit(5000), "真实隔离浏览器通过对应实例的 Browser.close 正常退出，无需强制结束进程", results);
                        page.Dispose(); page = null;
                    }
                    finally {
                        if (page != null) {
                            try { page.CommandAsync("Browser.close", new { }, CancellationToken.None).GetAwaiter().GetResult(); } catch { }
                            page.Dispose();
                        }
                        if (child != null && !child.WaitForExit(5000)) { child.Kill(); child.WaitForExit(3000); }
                    }
                }
                CheckColdBrowser(browser, results);
                File.WriteAllLines(Path.Combine(output, "recovery-network-results.txt"), results, new UTF8Encoding(false)); return 0;
            }
            catch (Exception ex) { File.WriteAllText(Path.Combine(output, "recovery-network-error.txt"), ex.ToString()); return 1; }
        }

        private static void CheckColdBrowser(string browser, List<string> results)
        {
            if (!Program.Verification) throw new InvalidOperationException("冷启动检查必须使用隔离验证目录。");
            var account = new AccountProfile { Id = Guid.NewGuid().ToString("N"), Name = "Cold-start fixture" };
            string profile = AppPaths.ProfileDirectory(account.Id); Process child = null; int starts = 0;
            Action<AccountProfile> open = selected => {
                string arguments = "--headless=new --disable-gpu " + AccountBrowser.SessionArguments + AccountBrowser.BuildArguments(selected, "https://www.roblox.com/home");
                starts++; child = Process.Start(new ProcessStartInfo(browser, arguments) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden });
            };
            try {
                using (var canceled = new CancellationTokenSource()) {
                    canceled.Cancel(); bool interrupted = false;
                    try { AccountSession.EnsureAsync(account, canceled.Token, open).GetAwaiter().GetResult(); } catch (OperationCanceledException) { interrupted = true; }
                    Check(interrupted && starts == 0, "守护开始前取消时不打开任何账号网页", results);
                }
                int port = AccountSession.EnsureAsync(account, CancellationToken.None, open).GetAwaiter().GetResult();
                var initial = AccountBrowserLease.Read(profile);
                Check(starts == 1 && initial != null && initial.Port == port, "真实冷启动：无预先浏览器时由守护直接创建独立账号浏览器及本地接口（无登录资料）", results);
                int reused = AccountSession.EnsureAsync(account, CancellationToken.None, selected => { throw new InvalidOperationException("Existing browser must be reused."); }).GetAwaiter().GetResult();
                Check(reused == port && starts == 1, "已有该账号浏览器时复用实例，不再重复打开新窗口", results);
                Directory.CreateDirectory(profile); string marker = Path.Combine(profile, "rainstrap-verification-marker.txt"); File.WriteAllText(marker, "profile survives browser shutdown");
                Check(AccountSession.CloseConfirmedBrowserAsync(account, CancellationToken.None).GetAwaiter().GetResult() && child.WaitForExit(5000) && File.Exists(marker), "真实账号资料路径及实例核对通过后正常关闭浏览器，保留资料目录", results);
                child.Dispose(); child = null;
                int next = AccountSession.EnsureAsync(account, CancellationToken.None, open).GetAwaiter().GetResult();
                var restarted = AccountBrowserLease.Read(profile);
                Check(starts == 2 && restarted != null && restarted.Port == next && !initial.Matches(restarted) && File.Exists(marker), "浏览器关闭后可再次由守护自动打开同一账号资料，不需要手动先开网页", results);
                Check(AccountSession.CloseConfirmedBrowserAsync(account, CancellationToken.None).GetAwaiter().GetResult() && child.WaitForExit(5000), "第二次自动打开的账号浏览器也能正常清理", results);
            }
            finally {
                if (child != null) {
                    try { var lease = AccountBrowserLease.Read(profile); if (lease != null && !child.HasExited) BrowserPage.CloseBrowserAsync(lease.Port, lease.BrowserPath, CancellationToken.None).GetAwaiter().GetResult(); } catch { }
                    if (!child.WaitForExit(5000)) { child.Kill(); child.WaitForExit(3000); }
                    child.Dispose();
                }
            }
        }
        private static void Check(bool condition, string message, List<string> results) { if (!condition) throw new InvalidOperationException("重连检查失败：" + message); results.Add("PASS " + message); }
    }
}
