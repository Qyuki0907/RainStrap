using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace RainStrap
{
    internal static class SelfTest
    {
        public static int Run(string output)
        {
            output = Path.GetFullPath(output);
            Directory.CreateDirectory(output);
            var results = new List<string>();
            string native;
            Check(GameAddress.TryNativeLink("123456789", out native) && native == "roblox://experiences/start?placeId=123456789", "数字 ID 转换为原生深层链接", results);
            Check(GameAddress.TryNativeLink("https://www.roblox.com/games/123456789/Test", out native) && native == "roblox://experiences/start?placeId=123456789", "普通官方链接转换为原生深层链接", results);
            Check(GameAddress.TryNativeLink("roblox://experiences/start?placeId=123", out native), "接受官方原生深层链接", results);
            Check(GameAddress.TryNativeLink("roblox://experiences/start?placeId=123&gameInstanceId=01234567-89ab-cdef-0123-456789abcdef", out native) && native.Contains("gameInstanceId="), "保留游戏服务器实例", results);
            Check(GameAddress.TryNativeLink("roblox://experiences/start?placeId=123&accessCode=abc123&launchData=hello%20world", out native) && native.Contains("accessCode=abc123") && native.Contains("launchData="), "保留受支持的私服与启动数据参数", results);
            string[] rejected = {
                "https://evil.test/games/123", "http://www.roblox.com/games/123", "https://user@www.roblox.com/games/123",
                "https://www.roblox.com:444/games/123", "https://www.roblox.com.evil.test/games/123", "--user-data-dir=C:\\other",
                "https://www.roblox.com/foo/games/123", "https://www.roblox.com/games/123?privateServerLinkCode=abc", "0", "-1",
                "roblox://experiences/start?placeId=123&placeId=456", "roblox://experiences/start?placeId=123&evil=true",
                "roblox://evil/start?placeId=123", "roblox://experiences/start?placeId=0", "roblox://experiences/start?placeId=123#x"
            };
            foreach (string input in rejected) Check(!GameAddress.TryNativeLink(input, out native), "拒绝不支持的启动地址：" + input, results);
            Check(WindowsArguments.QuoteArgument("a\\b\"c") == "\"a\\b\\\"c\"", "Windows 参数中的引号转义", results);
            Check(WindowsArguments.QuoteArgument("C:\\temp\\") == "\"C:\\temp\\\\\"", "Windows 参数尾部反斜杠转义", results);
            Check(WindowsArguments.QuoteArgument("") == "\"\"", "Windows 空参数转义", results);
            LaunchCommand command; string error;
            Check(CommandLineLauncher.TryParse(new string[] { "--launch", "--game", "123" }, out command, out error) && !command.PlanOnly, "原生启动 CLI 解析", results);
            Check(CommandLineLauncher.TryParse(new string[] { "--open-app" }, out command, out error) && command.OpenApp, "本地首页 CLI 解析", results);
            Check(CommandLineLauncher.TryParse(new string[] { "--plan", "--game", "123", "--output", Path.Combine(output, "launch-plan.json") }, out command, out error) && command.PlanOnly, "无副作用启动计划 CLI 解析", results);
            Check(!CommandLineLauncher.TryParse(new string[] { "--launch", "--profile", "0123456789abcdef0123456789abcdef", "--game", "123" }, out command, out error) && error.Contains("不能切换"), "旧账号参数明确拒绝，避免伪装切换桌面身份", results);
            Check(!CommandLineLauncher.TryParse(new string[] { "--launch", "--game", "123", "--game", "456" }, out command, out error), "拒绝重复启动参数", results);
            Check(!CommandLineLauncher.TryParse(new string[] { "--launch", "--game" }, out command, out error), "拒绝缺失启动参数", results);
            Check(!CommandLineLauncher.TryParse(new string[] { "--open-app", "--game", "123" }, out command, out error), "首页启动拒绝游戏参数", results);

            string fixture = Path.Combine(output, "fixture-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(fixture);
            string playerPath = Path.Combine(fixture, "RobloxPlayerBeta.exe");
            File.WriteAllBytes(playerPath, new byte[0]);
            ProcessStartInfo plan = NativeLauncher.BuildStartInfo(playerPath, "123", false);
            Check(String.Equals(plan.FileName, playerPath, StringComparison.OrdinalIgnoreCase) && !plan.UseShellExecute, "启动计划直接指定本地 EXE，不经 Shell 或浏览器", results);
            Check(plan.Arguments.Contains("roblox://experiences/start?placeId=123") && plan.WorkingDirectory == fixture, "启动计划使用原生游戏 URI 与客户端工作目录", results);
            ProcessStartInfo appPlan = NativeLauncher.BuildStartInfo(playerPath, null, true);
            Check(appPlan.FileName == playerPath && String.IsNullOrWhiteSpace(appPlan.Arguments), "本地首页启动计划无游戏参数", results);
            string gpu = RobloxPerformance.WithHighPerformanceGpu("GpuPreference=1;AutoHDREnable=0;gpuPreference=0;");
            Check(gpu == "AutoHDREnable=0;GpuPreference=2;" && RobloxPerformance.WithHighPerformanceGpu(gpu) == gpu &&
                RobloxPerformance.WithHighPerformanceGpu(null) == "GpuPreference=2;", "高性能显卡偏好覆盖旧值、保留其他图形设置且可重复应用", results);

            Check(NativeClientDiscovery.ExtractPlayerPath("\"C:\\Program Files\\Roblox\\Versions\\version-test\\RobloxPlayerBeta.exe\" %1") == @"C:\Program Files\Roblox\Versions\version-test\RobloxPlayerBeta.exe", "解析含空格的已注册客户端路径", results);
            Check(NativeClientDiscovery.ExtractPlayerPath("\"C:\\Other\\browser.exe\" %1") == null && NativeClientDiscovery.ExtractPlayerPath("RobloxPlayerBeta.exe %1") == null, "拒绝非客户端或相对路径协议处理器", results);
            var defaults = new LauncherPreferences();
            Check(defaults.TextureQuality == -1 && defaults.MsaaSamples == 0 && defaults.PollSeconds == 10 && MultiInstanceLauncher.LaunchInterval(defaults.MultiLaunchSpacingSeconds).TotalMilliseconds == 350, "默认设置跟随 Roblox 且账号队列使用 350 毫秒快速档", results);
            var existing = new Dictionary<string, object> { { "CustomFlag", "preserve" }, { "DFFlagTextureQualityOverrideEnabled", "False" }, { "DFIntTextureQualityOverride", "3" }, { "FIntDebugForceMSAASamples", "4" }, { "DFFlagDisableDPIScale", "True" } };
            IDictionary<string, object> reset = GraphicsSettings.Merge(existing, defaults);
            Check(reset.Count == 1 && reset.ContainsKey("CustomFlag") && (string)reset["CustomFlag"] == "preserve", "恢复默认只删除四个受控键并保留未知键", results);
            Check(existing.Count == 5 && (string)existing["DFIntTextureQualityOverride"] == "3", "设置合并不修改输入字典", results);
            var settings = new LauncherPreferences { TextureQuality = 0, MsaaSamples = 1, DisableDpiScaling = true, PollSeconds = 20, MinimizeOnLaunch = true, GameInput = "1537690962", MultiLaunchSpacingSeconds = 15 };
            IDictionary<string, object> merged = GraphicsSettings.Merge(existing, settings);
            Check((string)merged["DFFlagTextureQualityOverrideEnabled"] == "True" && (string)merged["DFIntTextureQualityOverride"] == "0" && (string)merged["FIntDebugForceMSAASamples"] == "1" && (string)merged["DFFlagDisableDPIScale"] == "True" && (string)merged["CustomFlag"] == "preserve", "画质设置只更新受控键，格式为官方预期字符串", results);
            PreferencesStore.Save(settings, fixture);
            LauncherPreferences loaded = PreferencesStore.Load(fixture);
            Check(loaded.TextureQuality == 0 && loaded.MsaaSamples == 1 && loaded.DisableDpiScaling && loaded.MinimizeOnLaunch && loaded.PollSeconds == 20 && loaded.GameInput == "1537690962", "隔离临时目录中的设置保存读取往返", results);
            Check(loaded.MultiLaunchSpacingSeconds == 15, "账号开启间隔随偏好保存读取", results);
            settings.PollSeconds = 30; PreferencesStore.Save(settings, fixture);
            Check(Directory.GetFiles(fixture, "preferences.json.rainstrap-backup-*").Length > 0, "设置原子替换保留上一次备份", results);
            string preferencesPath = Path.Combine(fixture, "preferences.json");
            const string badJson = "{broken";
            File.WriteAllText(preferencesPath, badJson, new UTF8Encoding(false));
            bool loadRejected = false, saveRejected = false;
            try { PreferencesStore.Load(fixture); } catch (InvalidDataException) { loadRejected = true; }
            try { PreferencesStore.Save(defaults, fixture); } catch (InvalidDataException) { saveRejected = true; }
            Check(loadRejected && saveRejected && File.ReadAllText(preferencesPath, Encoding.UTF8) == badJson, "损坏 JSON 被拒绝且原文件不被覆盖", results);
            bool invalidRejected = false;
            try { GraphicsSettings.Merge(existing, new LauncherPreferences { TextureQuality = 9 }); } catch (InvalidDataException) { invalidRejected = true; }
            Check(invalidRejected, "拒绝超出范围的画质设置", results);
            var accountA = new AccountProfile { Id = Guid.NewGuid().ToString("N"), Name = "Alpha" };
            var accountB = new AccountProfile { Id = Guid.NewGuid().ToString("N"), Name = "Beta" };
            var accountC = new AccountProfile { Id = Guid.NewGuid().ToString("N"), Name = "Gamma" };
            string accountArgs = AccountBrowser.BuildArguments(accountA, "123");
            Check(accountArgs.Contains("--user-data-dir=") && accountArgs.Contains("roblox.com/games/123"), "选定账号使用独立浏览器资料与官方游戏地址", results);
            Check(AccountBrowser.BuildArguments(accountA, "123") != AccountBrowser.BuildArguments(accountB, "123") &&
                AccountBrowser.NormalizeTarget("https://www.roblox.com/login") == "https://www.roblox.com/login", "不同账号使用不同资料目录，登录入口保持官方地址", results);
            Check(AccountBrowser.NormalizeTarget("roblox://experiences/start?placeId=123") == "https://www.roblox.com/games/123", "普通原生游戏链接可转换到选定账号游戏页", results);
            var queuePids = new List<int>(); var queueUpdates = new List<string>(); var delays = new List<double>();
            string queueResult = MultiInstanceLauncher.LaunchAsync("123", new AccountProfile[] { accountA, accountB, accountC }, 2, delegate(string update) { queueUpdates.Add(update); }, CancellationToken.None,
                delegate(AccountProfile account, string target) { queuePids.Add(queuePids.Count + 100); return queuePids[queuePids.Count - 1]; },
                delegate(TimeSpan delay, CancellationToken token) { delays.Add(delay.TotalSeconds); return Task.FromResult(0); }).GetAwaiter().GetResult();
            Check(queuePids.Count == 3 && queueUpdates.Count == 3 && delays.Count == 2 && delays.TrueForAll(delegate(double delay) { return delay == 2; }) && queueResult.Contains("3 个选定账号页面"), "选定账号按间隔顺序打开独立资料页面", results);
            var openedIds = new List<string>();
            MultiInstanceLauncher.LaunchAsync("123", new AccountProfile[] { accountB }, 2, null, CancellationToken.None,
                delegate(AccountProfile account, string target) { openedIds.Add(account.Id); return 100; }, delegate(TimeSpan delay, CancellationToken token) { return Task.FromResult(0); }).GetAwaiter().GetResult();
            Check(openedIds.Count == 1 && openedIds[0] == accountB.Id, "只为传入的选定账号打开页面，未选择账号不被打开", results);
            bool badProfileRejected = false;
            try {
                MultiInstanceLauncher.LaunchAsync("123", new AccountProfile[] { accountA, new AccountProfile { Id = "../invalid", Name = "invalid" } }, 2, null, CancellationToken.None,
                    delegate(AccountProfile account, string target) { openedIds.Add(account.Id); return 100; }, delegate(TimeSpan delay, CancellationToken token) { return Task.FromResult(0); }).GetAwaiter().GetResult();
            } catch (ArgumentException) { badProfileRejected = true; }
            Check(badProfileRejected && openedIds.Count == 1, "全部账号路径预检完成后才打开页面，无效资料不会部分启动", results);
            int invalidStarts = 0;
            bool invalidQueueRejected = false;
            try {
                MultiInstanceLauncher.LaunchAsync("https://evil.test/games/123", new AccountProfile[] { accountA, accountB }, 2, null, CancellationToken.None,
                    delegate(AccountProfile account, string target) { invalidStarts++; return 100; }, delegate(TimeSpan delay, CancellationToken token) { return Task.FromResult(0); }).GetAwaiter().GetResult();
            } catch (ArgumentException) { invalidQueueRejected = true; }
            Check(invalidQueueRejected && invalidStarts == 0, "多开目标无效时拒绝整个队列且不启动进程", results);
            bool failedQueueStopped = false;
            try {
                MultiInstanceLauncher.LaunchAsync("123", new AccountProfile[] { accountA, accountB, accountC }, 2, null, CancellationToken.None,
                    delegate(AccountProfile account, string target) { invalidStarts++; throw new IOException("fixture launch failure"); }, delegate(TimeSpan delay, CancellationToken token) { return Task.FromResult(0); }).GetAwaiter().GetResult();
            } catch (IOException) { failedQueueStopped = true; }
            Check(failedQueueStopped && invalidStarts == 1, "客户端启动失败后停止剩余多开队列", results);
            bool homeTarget = false;
            MultiInstanceLauncher.LaunchAsync("", new AccountProfile[] { accountA }, 2, null, CancellationToken.None,
                delegate(AccountProfile account, string target) { homeTarget = target == ""; return 100; }, delegate(TimeSpan delay, CancellationToken token) { throw new InvalidOperationException("Single request must not delay"); }).GetAwaiter().GetResult();
            Check(homeTarget && AccountBrowser.NormalizeTarget("") == "https://www.roblox.com/home", "空游戏目标打开本地首页，单个请求没有多余等待", results);
            int cancellationsStarted = 0;
            using (var cancel = new CancellationTokenSource())
            {
                bool cancelled = false;
                try {
                    MultiInstanceLauncher.LaunchAsync("123", new AccountProfile[] { accountA, accountB, accountC }, 2, null, cancel.Token,
                        delegate(AccountProfile account, string target) { cancellationsStarted++; return 100; },
                        delegate(TimeSpan delay, CancellationToken token) { cancel.Cancel(); token.ThrowIfCancellationRequested(); return Task.FromResult(0); }).GetAwaiter().GetResult();
                } catch (OperationCanceledException) { cancelled = true; }
                Check(cancelled && cancellationsStarted == 1, "取消队列后不再提交后续客户端启动请求", results);
            }
            string isolatedMutex = "RainStrap-test-" + Guid.NewGuid().ToString("N");
            using (var gate = new MultiInstanceGate(isolatedMutex, false))
            using (var secondGate = new MultiInstanceGate(isolatedMutex, false))
            {
                Check(gate.Start() && gate.IsActive && !secondGate.Start(), "隔离互斥体启用成功，重复持有被拒绝", results);
                gate.Stop();
                Check(!gate.IsActive && secondGate.Start(), "关闭多开服务释放互斥体，可由新服务重新启用", results);
            }
            string legacyDirectory = Path.Combine(fixture, "legacy"); Directory.CreateDirectory(legacyDirectory);
            File.WriteAllText(Path.Combine(legacyDirectory, "preferences.json"), "{\"TextureQuality\":-1,\"MsaaSamples\":0,\"PollSeconds\":10,\"GameInput\":\"\"}", new UTF8Encoding(false));
            LauncherPreferences migrated = PreferencesStore.Load(legacyDirectory);
            Check(migrated.MultiLaunchSpacingSeconds == 0, "旧偏好缺少账号间隔字段时自动使用快速档", results);
            migrated.MultiLaunchSpacingSeconds = 5;
            PreferencesStore.Save(migrated, legacyDirectory);
            Check(PreferencesStore.Load(legacyDirectory).MultiLaunchSpacingSeconds == 5, "新版保存后保留明确选定的五秒间隔", results);
            string accountsFixture = Path.Combine(fixture, "rain-center-settings.json");
            File.WriteAllText(accountsFixture, "{\"Accounts\":[{\"Id\":\"" + accountA.Id + "\",\"Name\":\"Existing\"}],\"GameLink\":\"123\",\"LaunchSpacingSeconds\":5,\"CustomFlag\":\"keep\"}", new UTF8Encoding(false));
            AccountProfile added = AccountProfilesStore.Add("New account", accountsFixture);
            var accountDocument = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(accountsFixture, Encoding.UTF8));
            bool duplicateRejected = false;
            try { AccountProfilesStore.Add("Existing", accountsFixture); } catch (InvalidOperationException) { duplicateRejected = true; }
            var accountArray = accountDocument["Accounts"] as System.Collections.IList;
            Check(added != null && accountDocument.ContainsKey("CustomFlag") && accountArray != null && accountArray.Count == 2 && duplicateRejected, "选定账号别名安全追加并拒绝同名资料", results);
            File.WriteAllText(accountsFixture, badJson, new UTF8Encoding(false));
            bool badAccountsRejected = false;
            try { AccountProfilesStore.Add("Another", accountsFixture); } catch (ArgumentException) { badAccountsRejected = true; }
            Check(badAccountsRejected && File.ReadAllText(accountsFixture, Encoding.UTF8) == badJson, "账号资料损坏时拒绝追加并保留原文件", results);
            string fixtureConfig = Path.Combine(fixture, "ClientSettings", "ClientAppSettings.json");
            GraphicsSettings.ApplyConfiguration(fixtureConfig, defaults, delegate { });
            Check(!File.Exists(fixtureConfig), "默认画质且原配置不存在时不创建文件", results);
            GraphicsSettings.ApplyConfiguration(fixtureConfig, settings, delegate { });
            var json = new System.Web.Script.Serialization.JavaScriptSerializer();
            var written = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(fixtureConfig, Encoding.UTF8));
            Check((string)written["DFIntTextureQualityOverride"] == "0" && (string)written["FIntDebugForceMSAASamples"] == "1", "隔离配置文件实际写入纹理与抗锯齿设置", results);
            string previousConfig = File.ReadAllText(fixtureConfig, Encoding.UTF8);
            GraphicsSettings.ApplyConfiguration(fixtureConfig, defaults, delegate { });
            string[] configBackups = Directory.GetFiles(Path.GetDirectoryName(fixtureConfig), "ClientAppSettings.json.rainstrap-backup-*");
            Check(configBackups.Length == 1 && File.ReadAllText(configBackups[0], Encoding.UTF8) == previousConfig, "画质配置原子替换保留字节相同的原始备份", results);
            Check(json.Deserialize<Dictionary<string, object>>(File.ReadAllText(fixtureConfig, Encoding.UTF8)).Count == 0, "配置文件恢复默认仅删除受控覆盖", results);
            File.WriteAllText(fixtureConfig, badJson, new UTF8Encoding(false));
            bool configRejected = false;
            try { GraphicsSettings.ApplyConfiguration(fixtureConfig, settings, delegate { }); } catch (InvalidDataException) { configRejected = true; }
            Check(configRejected && File.ReadAllText(fixtureConfig, Encoding.UTF8) == badJson, "损坏的 Roblox 配置在实际写入流程中保持不变", results);
            string flagsConfig = Path.Combine(fixture, "flags", "ClientAppSettings.json"); Directory.CreateDirectory(Path.GetDirectoryName(flagsConfig));
            string previewPlayer = Path.Combine(fixture, "preview", "RobloxPlayerBeta.exe");
            InstalledFlagsSnapshot emptyPreview = GraphicsSettings.ReadInstalledFlags(previewPlayer);
            Check(emptyPreview.Json == "{}" && !File.Exists(emptyPreview.Path) && GraphicsSettings.ReadInstalledFlags(null).Json == "", "已装配预览处理客户端缺失和空配置且不创建文件", results);
            Directory.CreateDirectory(Path.GetDirectoryName(emptyPreview.Path)); File.WriteAllText(emptyPreview.Path, "{\"FFlagDebugSkyGray\":true,\"FIntPreview\":12}");
            InstalledFlagsSnapshot installedPreview = GraphicsSettings.ReadInstalledFlags(previewPlayer);
            var parsedPreview = json.Deserialize<Dictionary<string, object>>(installedPreview.Json);
            Check(parsedPreview.Count == 1 && (bool)parsedPreview["FFlagDebugSkyGray"] && installedPreview.Status.Contains("已跳过 1 项") &&
                FastFlagStore.Parse(GraphicsSettings.ReadInstalledFlags(previewPlayer, false).Json).Count == 2,
                "已装配预览默认过滤非白名单项，关闭限制后显示完整配置", results);
            File.WriteAllText(emptyPreview.Path, badJson); bool previewRejected = false;
            try { GraphicsSettings.ReadInstalledFlags(previewPlayer); } catch (InvalidDataException) { previewRejected = true; }
            Check(previewRejected && File.ReadAllText(emptyPreview.Path) == badJson, "损坏的已装配配置只报告读取错误，不覆盖原文件", results);
            File.WriteAllText(flagsConfig, "{\"FFlagExisting\":\"old\",\"ThirdParty\":\"keep\"}");
            var flagsPreferences = new LauncherPreferences { FastFlagsJson = "{\"FFlagExisting\":\"new\",\"FFlagCustom\":true,\"FIntCustom\":123}" };
            string filteredResult = GraphicsSettings.ApplyConfiguration(flagsConfig, flagsPreferences, delegate { });
            var filtered = FastFlagStore.Parse(File.ReadAllText(flagsConfig));
            Check(filtered.Count == 2 && (string)filtered["FFlagExisting"] == "old" && filteredResult.Contains("已跳过 3 项"),
                "默认应用跳过所有非白名单草稿，保留外部配置", results);
            flagsPreferences.Flags.AllowlistOnly = false;
            GraphicsSettings.ApplyConfiguration(flagsConfig, flagsPreferences, delegate { });
            var flagsWritten = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(flagsConfig));
            Check((string)flagsWritten["FFlagExisting"] == "new" && (bool)flagsWritten["FFlagCustom"] && (int)flagsWritten["FIntCustom"] == 123 && (string)flagsWritten["ThirdParty"] == "keep", "自定义 FFlags 合并写入且保留其他程序设置", results);
            GraphicsSettings.ApplyConfiguration(flagsConfig, defaults, delegate { });
            flagsWritten = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(flagsConfig));
            Check(flagsWritten.Count == 2 && (string)flagsWritten["FFlagExisting"] == "old" && flagsWritten.ContainsKey("ThirdParty"), "清空自定义项恢复原值，仅撤销 Rain Strap 管理的键", results);
            GraphicsSettings.ApplyConfiguration(flagsConfig, flagsPreferences, delegate { });
            flagsWritten = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(flagsConfig)); flagsWritten["FFlagExisting"] = "external"; File.WriteAllText(flagsConfig, json.Serialize(flagsWritten));
            GraphicsSettings.ApplyConfiguration(flagsConfig, defaults, delegate { });
            Check((string)json.Deserialize<Dictionary<string, object>>(File.ReadAllText(flagsConfig))["FFlagExisting"] == "external", "撤销时保留应用后被其他程序修改的键", results);
            string beforeInvalidFlags = File.ReadAllText(flagsConfig);
            bool invalidFlags = false;
            try { GraphicsSettings.ApplyConfiguration(flagsConfig, new LauncherPreferences { FastFlagsJson = "{\"FFlagBad\":{}}" }, delegate { }); } catch (InvalidDataException) { invalidFlags = true; }
            Check(invalidFlags && File.ReadAllText(flagsConfig) == beforeInvalidFlags, "无效嵌套 FFlags 不写入客户端文件", results);
            foreach (string invalidFlagJson in new string[] { "[]", "{broken", "{\"FFlagBad\":null}", "{\"FFlagBad\":[]}" }) {
                bool flagJsonRejected = false; try { FastFlagStore.Parse(invalidFlagJson); } catch (InvalidDataException) { flagJsonRejected = true; } Check(flagJsonRejected, "拒绝无效 FFlags：" + invalidFlagJson, results);
            }
            string flagsPreferencesDirectory = Path.Combine(fixture, "flags-preferences"); PreferencesStore.Save(flagsPreferences, flagsPreferencesDirectory);
            Check(PreferencesStore.Load(flagsPreferencesDirectory).FastFlagsJson == flagsPreferences.FastFlagsJson &&
                !PreferencesStore.Load(flagsPreferencesDirectory).Flags.AllowlistOnly && migrated.FastFlagsJson == "{}" && migrated.Flags.AllowlistOnly,
                "FFlags 草稿和白名单模式可保存，旧配置默认开启限制", results);
            Check(RobloxWindowCloser.IsTarget("RobloxPlayerBeta", 3, 3) && RobloxWindowCloser.IsTarget("RobloxPlayer", 3, 3) && !RobloxWindowCloser.IsTarget("RobloxStudioBeta", 3, 3) && !RobloxWindowCloser.IsTarget("RobloxPlayerBeta", 4, 3) && !RobloxWindowCloser.IsTarget("msedge", 3, 3), "关闭目标筛选仅允许当前会话 Roblox 游戏，不实际关闭进程", results);
            LauncherGeneralChecks.Run(fixture, results);
            BrowserChecks.Run(fixture, results);
            PortableDataChecks.Run(fixture, results);
            LauncherLocationChecks.Run(fixture, results);
            LauncherUpdateChecks.Run(fixture, results);
            FeatureTests.Run(fixture, results);
            MusicChecks.Run(fixture, results);
            MusicCookieChecks.Run(fixture, results);
            DesktopLyricChecks.Run(fixture, results);
            MusicLibraryChecks.Run(fixture, results);
            RobloxAudioChecks.Run(fixture, results);
            BootstrapChecks.Run(fixture, results);
            RecoveryChecks.Run(fixture, results);
            AppearanceChecks.Run(fixture, results);
            MemoryChecks.Run(fixture, results);
            ClientDeploymentChecks.Run(fixture, results);
            FlagWorkspaceChecks.Run(fixture, results);
            results.Add("INFO 官方客户端检测：" + (RobloxLocator.FindLatestPlayer() ?? "未安装或未找到"));
            results.Add("INFO 测试使用临时 fixture、启动计划和独立内存测试进程；没有启动 Roblox、打开浏览器或写入真实 Roblox 配置。");
            File.WriteAllLines(Path.Combine(output, "self-test-results.txt"), results, new UTF8Encoding(false));
            Console.WriteLine(String.Join(Environment.NewLine, results));
            return 0;
        }

        private static void Check(bool condition, string message, List<string> results)
        {
            if (!condition) throw new InvalidOperationException("检查失败：" + message);
            results.Add("PASS " + message);
        }
    }
}
