using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace RainStrap
{
    public sealed class LauncherPreferences
    {
        public int TextureQuality { get; set; }
        public int MsaaSamples { get; set; }
        public bool DisableDpiScaling { get; set; }
        public bool MinimizeOnLaunch { get; set; }
        public string UiLanguage { get; set; }
        public string CloseAction { get; set; }
        public int PollSeconds { get; set; }
        public int RobloxVolumePercent { get; set; }
        public string RobloxDisplayMode { get; set; }
        public bool RobloxCustomResolution { get; set; }
        public bool RobloxAutoResolution { get; set; }
        public string GameInput { get; set; }
        public string PublicServerRegion { get; set; }
        public FavoriteExperience[] FavoriteExperiences { get; set; }
        public string BrowserChoice { get; set; }
        public string[] AssociatedAppPaths { get; set; }
        public int MultiLaunchSpacingSeconds { get; set; }
        public string MultiPrivateServerLink { get; set; }
        public string FastFlagsJson { get; set; }
        public int GraphicsQualityMigrationVersion { get; set; }
        public FlagWorkspaceOptions Flags { get; set; }
        public bool AutoRejoin { get; set; }
        public bool PreferLowPing { get; set; }
        public RecoveryOptions Recovery { get; set; }
        public bool DisableRobloxScreenshots { get; set; }
        public bool DisableRobloxRecording { get; set; }
        public string AppearanceTheme { get; set; }
        public string LauncherFont { get; set; }
        public string BackgroundImage { get; set; }
        public int GradientAngle { get; set; }
        public AppearanceOptions Appearance { get; set; }
        public ModOverlayOptions ModOverlay { get; set; }

        public LauncherPreferences()
        {
            TextureQuality = -1;
            UiLanguage = "zh-CN";
            CloseAction = "Ask";
            MsaaSamples = 0;
            PollSeconds = 10;
            RobloxVolumePercent = -1;
            RobloxDisplayMode = "";
            GameInput = "";
            PublicServerRegion = "";
            FavoriteExperiences = new FavoriteExperience[0];
            BrowserChoice = "auto";
            AssociatedAppPaths = new string[0];
            MultiLaunchSpacingSeconds = 0;
            MultiPrivateServerLink = "";
            FastFlagsJson = "{}";
            GraphicsQualityMigrationVersion = 1;
            Flags = new FlagWorkspaceOptions();
            Recovery = new RecoveryOptions();
            AppearanceTheme = "Rain";
            LauncherFont = "Microsoft YaHei UI"; BackgroundImage = ""; GradientAngle = 35;
            Appearance = new AppearanceOptions();
            ModOverlay = new ModOverlayOptions();
        }
    }

    internal static class PreferencesStore
    {
        private static readonly object Sync = new object();

        public static LauncherPreferences Load() { return Load(AppPaths.RainStrapData); }

        public static LauncherPreferences Load(string dataDirectory)
        {
            string path = PreferencesPath(dataDirectory);
            lock (Sync)
            {
                if (!File.Exists(path)) return new LauncherPreferences();
                return Deserialize(PortableData.ResourceJson(new UTF8Encoding(false, true).GetString(File.ReadAllBytes(path)).TrimStart('\uFEFF'), false));
            }
        }

        public static void Save(LauncherPreferences preferences) { Save(preferences, AppPaths.RainStrapData); }

        public static void Save(LauncherPreferences preferences, string dataDirectory)
        {
            Validate(preferences);
            string path = PreferencesPath(dataDirectory);
            lock (Sync)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (AtomicJsonFile.AcquireLock(path))
                {
                    byte[] expected = File.Exists(path) ? File.ReadAllBytes(path) : null;
                    if (expected != null) Deserialize(new UTF8Encoding(false, true).GetString(expected).TrimStart('\uFEFF'));
                    string json = PortableData.ResourceJson(new JavaScriptSerializer { MaxJsonLength = 16777216 }.Serialize(preferences), true);
                    AtomicJsonFile.Write(path, json, expected, true);
                }
            }
        }

        public static void Validate(LauncherPreferences preferences)
        {
            if (preferences == null) throw new ArgumentNullException("preferences");
            if (!InstalledBrowsers.ValidChoice(preferences.BrowserChoice)) throw new InvalidDataException("浏览器选择无效。");
            AssociatedApps.Validate(preferences.AssociatedAppPaths);
            if (preferences.UiLanguage != "zh-CN" && preferences.UiLanguage != "en-US") throw new InvalidDataException("界面语言无效。");
            if (preferences.CloseAction != "Ask" && preferences.CloseAction != "Minimize" && preferences.CloseAction != "Exit") throw new InvalidDataException("关闭行为无效。");
            if (preferences.TextureQuality < -1 || preferences.TextureQuality > 3)
                throw new InvalidDataException("纹理质量必须为默认或 0～3。");
            if (preferences.MsaaSamples != 0 && preferences.MsaaSamples != 1 && preferences.MsaaSamples != 2 && preferences.MsaaSamples != 4)
                throw new InvalidDataException("抗锯齿必须为默认、1、2 或 4。");
            if (preferences.PollSeconds < 2 || preferences.PollSeconds > 60)
                throw new InvalidDataException("状态刷新间隔必须为 2～60 秒。");
            if (preferences.RobloxVolumePercent < -1 || preferences.RobloxVolumePercent > 100)
                throw new InvalidDataException("Roblox 音量必须为默认或 0～100%。");
            if (preferences.RobloxDisplayMode == null || preferences.RobloxDisplayMode.Length > 40)
                throw new InvalidDataException("分辨率偏好无效。");
            if (preferences.GameInput == null || preferences.GameInput.Length > 4096)
                throw new InvalidDataException("游戏地址不能为空值或超过 4096 个字符。");
            if (!ServerSelectionService.RegionCodes.Contains(preferences.PublicServerRegion))
                throw new InvalidDataException("请选择有效区服。");
            if (preferences.FavoriteExperiences == null || preferences.FavoriteExperiences.Any(game => game == null ||
                game.UniverseId <= 0 || game.PlaceId <= 0 || String.IsNullOrWhiteSpace(game.Name) || game.Name.Length > 256) ||
                preferences.FavoriteExperiences.Select(game => game.UniverseId).Distinct().Count() != preferences.FavoriteExperiences.Length)
                throw new InvalidDataException("收藏夹数据无效。");
            if (preferences.MultiLaunchSpacingSeconds < 0 || preferences.MultiLaunchSpacingSeconds > 30)
                throw new InvalidDataException("多开启动间隔必须为快速档或 1～30 秒。");
            if (preferences.MultiPrivateServerLink == null) throw new InvalidDataException("多开私服链接设置无效。");
            if (preferences.MultiPrivateServerLink.Length > 0) PrivateServerTarget.Parse(preferences.MultiPrivateServerLink);
            FastFlagStore.ValidateJson(preferences.FastFlagsJson);
            if (preferences.Flags == null) throw new InvalidDataException("FFlags 工作台参数为空。");
            preferences.Flags.Validate();
            if (preferences.Recovery == null) throw new InvalidDataException("崩溃重启参数为空。");
            preferences.Recovery.Validate();
            if (preferences.AppearanceTheme == null || preferences.AppearanceTheme.Length > 24) throw new InvalidDataException("外观主题设置无效。");
            if (preferences.Appearance == null) throw new InvalidDataException("外观参数为空。");
            preferences.Appearance.Validate();
            if (preferences.ModOverlay == null) throw new InvalidDataException("叠加层设置无效。");
            preferences.ModOverlay.Validate();
        }

        private static LauncherPreferences Deserialize(string json)
        {
            try
            {
                object parsed = new JavaScriptSerializer { MaxJsonLength = 16777216 }.DeserializeObject(json);
                if (!(parsed is IDictionary<string, object>)) throw new InvalidDataException("启动器设置必须是 JSON 对象。");
                var preferences = new JavaScriptSerializer { MaxJsonLength = 16777216 }.Deserialize<LauncherPreferences>(json);
                var fields = (IDictionary<string, object>)parsed;
                if (!fields.ContainsKey("MultiPrivateServerLink") && preferences.MultiLaunchSpacingSeconds == 5) preferences.MultiLaunchSpacingSeconds = 0;
                if (!fields.ContainsKey("Flags")) preferences.Flags = new FlagWorkspaceOptions();
                if (!fields.ContainsKey("Appearance")) {
                    preferences.Appearance = new AppearanceOptions();
                    if (!String.IsNullOrWhiteSpace(preferences.BackgroundImage)) preferences.Appearance.BackgroundKind = "Image";
                }
                Validate(preferences);
                if (!fields.ContainsKey("GraphicsQualityMigrationVersion") || preferences.GraphicsQualityMigrationVersion < 1) {
                    preferences.FastFlagsJson = RetiredGraphicsQuality.Remove(preferences.FastFlagsJson);
                    preferences.GraphicsQualityMigrationVersion = 1;
                }
                return preferences;
            }
            catch (InvalidDataException) { throw; }
            catch (ArgumentException exception) { throw new InvalidDataException("启动器设置 JSON 无效，原文件未覆盖。", exception); }
            catch (InvalidOperationException exception) { throw new InvalidDataException("启动器设置格式无效，原文件未覆盖。", exception); }
        }

        private static string PreferencesPath(string dataDirectory)
        {
            if (String.IsNullOrWhiteSpace(dataDirectory)) throw new ArgumentException("设置目录为空。", "dataDirectory");
            return Path.Combine(Path.GetFullPath(dataDirectory), "preferences.json");
        }
    }

    internal static class RetiredGraphicsQuality
    {
        internal const string Override = "DFIntDebugFRMQualityLevelOverride";
        internal const string Menu = "FFlagFixGraphicsQuality";
        internal static string Remove(string text)
        {
            var flags = FastFlagStore.Parse(text);
            if (!flags.ContainsKey(Override) && !flags.ContainsKey(Menu)) return text;
            flags.Remove(Override); flags.Remove(Menu); return FlagCatalog.Pretty(flags);
        }
    }

    internal static class GraphicsSettings
    {
        public const string AllowlistSource = "https://devforum.roblox.com/t/allowlist-for-local-client-configuration-via-fast-flags/3966569";
        public const string AllowlistJsonSource = "https://devforum.roblox.com/t/allowlist-for-local-client-configuration-via-fast-flags/3966569.json";
        public const string BloxstrapSource = "https://github.com/bloxstraplabs/bloxstrap/blob/main/Bloxstrap/FastFlagManager.cs";
        public const string AllowlistVerifiedOn = "2026-11-08";
        public const string AllowlistEvidence = "The official post lists DFFlagTextureQualityOverrideEnabled, DFIntTextureQualityOverride, FIntDebugForceMSAASamples and DFFlagDisableDPIScale. Roblox reserves the right to change this list.";
        private const string TextureEnabled = "DFFlagTextureQualityOverrideEnabled";
        private const string TextureLevel = "DFIntTextureQualityOverride";
        private const string Msaa = "FIntDebugForceMSAASamples";
        private const string DisableDpi = "DFFlagDisableDPIScale";
        private static readonly object Sync = new object();

        public static IDictionary<string, object> ParseFastFlags(string json)
        {
            return FastFlagStore.Parse(json);
        }

        public static IDictionary<string, object> Merge(IDictionary<string, object> existing, LauncherPreferences preferences)
        {
            PreferencesStore.Validate(preferences);
            if (existing == null) throw new ArgumentNullException("existing");
            var allowed = FlagAllowlist.Restriction(preferences.Flags.AllowlistOnly);
            var draft = FastFlagStore.Parse(preferences.FastFlagsJson);
            return MergeAllowed(existing, preferences, draft.Where(pair => allowed == null || allowed.Contains(pair.Key)), allowed);
        }

        private static IDictionary<string, object> MergeAllowed(IDictionary<string, object> existing, LauncherPreferences preferences,
            IEnumerable<KeyValuePair<string, object>> draft, HashSet<string> allowed)
        {
            var result = new Dictionary<string, object>(existing, StringComparer.Ordinal);
            foreach (var flag in draft) result[flag.Key] = flag.Value;
            result.Remove(TextureEnabled); result.Remove(TextureLevel); result.Remove(Msaa); result.Remove(DisableDpi);
            if (preferences.TextureQuality >= 0)
            {
                if (allowed == null || (allowed.Contains(TextureEnabled) && allowed.Contains(TextureLevel))) {
                    result[TextureEnabled] = "True";
                    result[TextureLevel] = preferences.TextureQuality.ToString(CultureInfo.InvariantCulture);
                }
            }
            if (preferences.MsaaSamples != 0 && (allowed == null || allowed.Contains(Msaa)))
                result[Msaa] = preferences.MsaaSamples.ToString(CultureInfo.InvariantCulture);
            if (preferences.DisableDpiScaling && (allowed == null || allowed.Contains(DisableDpi)))
                result[DisableDpi] = "True";
            return result;
        }

        public static string Apply(string playerPath, LauncherPreferences preferences)
        {
            PreferencesStore.Validate(preferences);
            if (!preferences.Flags.Enabled) return "FFlags 管理已关闭，未写入客户端。此前配置保持原状。";
            if (String.IsNullOrWhiteSpace(playerPath)) throw new ArgumentException("未找到 Roblox 客户端。", "playerPath");
            playerPath = Path.GetFullPath(playerPath);
            if ((!String.Equals(Path.GetFileName(playerPath), "RobloxPlayerBeta.exe", StringComparison.OrdinalIgnoreCase) && !String.Equals(Path.GetFileName(playerPath), "RobloxStudioBeta.exe", StringComparison.OrdinalIgnoreCase)) || !File.Exists(playerPath))
                throw new FileNotFoundException("目标必须是已安装的 Roblox Player 或 Studio。", playerPath);
            EnsureTargetStopped(playerPath);
            string path = Path.Combine(Path.GetDirectoryName(playerPath), "ClientSettings", "ClientAppSettings.json");
            return ApplyConfiguration(path, preferences, delegate { EnsureTargetStopped(playerPath); });
        }

        internal static InstalledFlagsSnapshot ReadInstalledFlags(string playerPath, bool allowlistOnly = true)
        {
            if (String.IsNullOrWhiteSpace(playerPath)) return new InstalledFlagsSnapshot { Json = "", Status = "未检测到 Roblox 客户端。", Path = "" };
            string path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(playerPath)), "ClientSettings", "ClientAppSettings.json");
            if (!File.Exists(path)) return new InstalledFlagsSnapshot { Json = "{}", Status = "当前版本尚未装配 FFlags。", Path = path };
            if (new FileInfo(path).Length > 16777216) throw new InvalidDataException("配置文件超过 16 MB，无法预览。");
            IDictionary<string, object> values = ParseConfiguration(File.ReadAllBytes(path));
            var allowed = FlagAllowlist.Restriction(allowlistOnly);
            var visible = values.Where(pair => allowed == null || allowed.Contains(pair.Key)).ToArray();
            var serializer = new JavaScriptSerializer { MaxJsonLength = 16777216 };
            string pretty = "{\n" + String.Join(",\n", visible.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => "  " + serializer.Serialize(pair.Key) + ": " + serializer.Serialize(pair.Value))) + "\n}";
            string status = visible.Length + " 项已写入 · 当前客户端版本" + SkippedFlags(values.Count - visible.Length);
            return new InstalledFlagsSnapshot { Json = visible.Length == 0 ? "{}" : pretty, Status = status, Path = path };
        }

        internal static string ApplyConfiguration(string path, LauncherPreferences preferences, Action ensureStopped)
        {
            PreferencesStore.Validate(preferences);
            if (!preferences.Flags.Enabled) return "FFlags 管理已关闭，未写入客户端。";
            ensureStopped();
            var allowed = FlagAllowlist.Restriction(preferences.Flags.AllowlistOnly);
            var draft = FastFlagStore.Parse(preferences.FastFlagsJson);
            var selected = draft.Where(pair => allowed == null || allowed.Contains(pair.Key)).ToArray();
            string skipped = SkippedFlags(draft.Count - selected.Length);
            lock (Sync)
            {
                var empty = new Dictionary<string, object>();
                if (!File.Exists(path) && MergeAllowed(empty, preferences, selected, allowed).Count == 0)
                    return "已使用 Roblox 默认画面设置；没有创建配置文件。" + skipped + "\n配置位置：" + path;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (AtomicJsonFile.AcquireLock(path))
                {
                    byte[] expected = File.Exists(path) ? File.ReadAllBytes(path) : null;
                    IDictionary<string, object> existing = expected == null ? new Dictionary<string, object>() : ParseConfiguration(expected);
                    string manifestPath = path + ".rainstrap-flags.json";
                    byte[] manifestBytes = File.Exists(manifestPath) ? File.ReadAllBytes(manifestPath) : null;
                    var serializer = new JavaScriptSerializer { MaxJsonLength = 16777216 };
                    var previous = new Dictionary<string, ManagedFastFlag>();
                    if (manifestBytes != null)
                    {
                        var transaction = serializer.Deserialize<FlagTransaction>(Encoding.UTF8.GetString(manifestBytes));
                        if (transaction == null || transaction.Before == null || transaction.After == null) throw new InvalidDataException("FFlags 管理记录损坏，原配置未覆盖。");
                        previous = transaction.BeforeHash == ConfigHash(expected) ? transaction.Before : transaction.After;
                    }
                    var restored = new Dictionary<string, object>(existing, StringComparer.Ordinal);
                    foreach (var pair in previous)
                    {
                        object current;
                        if (pair.Value == null) throw new InvalidDataException("FFlags 管理记录损坏。");
                        if (!restored.TryGetValue(pair.Key, out current) || serializer.Serialize(current) != serializer.Serialize(pair.Value.Applied)) continue;
                        if (pair.Value.Existed) restored[pair.Key] = pair.Value.Original;
                        else restored.Remove(pair.Key);
                    }
                    var next = new Dictionary<string, ManagedFastFlag>();
                    foreach (var flag in selected)
                    {
                        if (flag.Key == TextureEnabled || flag.Key == TextureLevel || flag.Key == Msaa || flag.Key == DisableDpi) continue;
                        object original; bool existed = restored.TryGetValue(flag.Key, out original);
                        next[flag.Key] = new ManagedFastFlag { Existed = existed, Original = original, Applied = flag.Value };
                    }
                    string json = serializer.Serialize(MergeAllowed(restored, preferences, selected, allowed));
                    ensureStopped();
                    // Persist recovery information first; if config replacement fails, its old hash selects Before.
                    if (previous.Count > 0 || next.Count > 0 || manifestBytes != null)
                        AtomicJsonFile.Write(manifestPath, serializer.Serialize(new FlagTransaction { BeforeHash = ConfigHash(expected), Before = previous, After = next }), manifestBytes, false);
                    string backupPath = AtomicJsonFile.Write(path, json, expected, true);
                    return "设置已写入，下次启动 Roblox 时读取。" + skipped + "\n配置位置：" + path +
                        (backupPath == null ? "\n原配置不存在，无需备份。" : "\n备份位置：" + backupPath);
                }
            }
        }

        // A retirement cleanup changes only these two disk overrides. The running game is not accessed.
        internal static bool RemoveRetiredQualityConfiguration(string path)
        {
            lock (Sync) {
                if (!File.Exists(path)) return false;
                using (AtomicJsonFile.AcquireLock(path)) {
                    byte[] expected = File.ReadAllBytes(path);
                    var existing = ParseConfiguration(expected);
                    if (!existing.ContainsKey(RetiredGraphicsQuality.Override) && !existing.ContainsKey(RetiredGraphicsQuality.Menu)) return false;
                    existing.Remove(RetiredGraphicsQuality.Override); existing.Remove(RetiredGraphicsQuality.Menu);
                    var serializer = new JavaScriptSerializer { MaxJsonLength = 16777216 };
                    string manifestPath = path + ".rainstrap-flags.json";
                    if (File.Exists(manifestPath)) {
                        byte[] manifestBytes = File.ReadAllBytes(manifestPath);
                        var transaction = serializer.Deserialize<FlagTransaction>(Encoding.UTF8.GetString(manifestBytes));
                        if (transaction == null || transaction.Before == null || transaction.After == null) throw new InvalidDataException("FFlags 管理记录损坏，未清理旧画质配置。");
                        var current = transaction.BeforeHash == ConfigHash(expected) ? transaction.Before : transaction.After;
                        var next = current.Where(pair => pair.Key != RetiredGraphicsQuality.Override && pair.Key != RetiredGraphicsQuality.Menu).ToDictionary(pair => pair.Key, pair => pair.Value);
                        AtomicJsonFile.Write(manifestPath, serializer.Serialize(new FlagTransaction { BeforeHash = ConfigHash(expected), Before = current, After = next }), manifestBytes, true);
                    }
                    AtomicJsonFile.Write(path, serializer.Serialize(existing), expected, true); return true;
                }
            }
        }

        private static string ConfigHash(byte[] bytes)
        {
            if (bytes == null) return "missing";
            using (var sha = System.Security.Cryptography.SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(bytes));
        }

        private static string SkippedFlags(int count)
        {
            return count == 0 ? "" : " · 已跳过 " + count + " 项非白名单 FFlags";
        }

        private static IDictionary<string, object> ParseConfiguration(byte[] bytes)
        {
            try
            {
                string json = new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
                object parsed = new JavaScriptSerializer { MaxJsonLength = 16777216 }.DeserializeObject(json);
                var result = parsed as IDictionary<string, object>;
                if (result == null) throw new InvalidDataException("Roblox 配置必须是 JSON 对象，原文件未覆盖。");
                return result;
            }
            catch (InvalidDataException) { throw; }
            catch (ArgumentException exception) { throw new InvalidDataException("Roblox 配置 JSON 无效，原文件未覆盖。", exception); }
            catch (InvalidOperationException exception) { throw new InvalidDataException("Roblox 配置格式无效，原文件未覆盖。", exception); }
        }

        internal static void EnsureTargetStopped(string path)
        {
            bool running = false;
            bool studio = String.Equals(Path.GetFileName(path), "RobloxStudioBeta.exe", StringComparison.OrdinalIgnoreCase);
            foreach (string name in studio ? new[] { "RobloxStudioBeta", "RobloxStudio" } : new[] { "RobloxPlayerBeta", "RobloxPlayer" })
                foreach (Process process in ProcessStarter.GetProcesses(name)) { running = true; process.Dispose(); }
            if (running) throw new InvalidOperationException("请先关闭所有 Roblox " + (studio ? "Studio" : "Player") + "，再应用设置。");
        }
    }

    internal sealed class InstalledFlagsSnapshot
    {
        public string Json { get; set; }
        public string Status { get; set; }
        public string Path { get; set; }
    }

    public sealed class ManagedFastFlag
    {
        public bool Existed { get; set; }
        public object Original { get; set; }
        public object Applied { get; set; }
    }
    public sealed class FlagTransaction
    {
        public string BeforeHash { get; set; }
        public Dictionary<string, ManagedFastFlag> Before { get; set; }
        public Dictionary<string, ManagedFastFlag> After { get; set; }
    }

    internal static class FastFlagStore
    {
        public static IDictionary<string, object> Parse(string json)
        {
            if (json != null && json.Length > 1048576) throw new InvalidDataException("FFlags JSON 不得超过 1 MB 字符。");
            if (String.IsNullOrWhiteSpace(json)) return new Dictionary<string, object>(StringComparer.Ordinal);
            try
            {
                object parsed = new JavaScriptSerializer { MaxJsonLength = 1024 * 1024 }.DeserializeObject(json);
                var source = parsed as IDictionary<string, object>;
                if (source == null) throw new InvalidDataException("FFlags 必须是 JSON 对象。");
                var result = new Dictionary<string, object>(StringComparer.Ordinal);
                foreach (var pair in source)
                {
                    if (String.IsNullOrWhiteSpace(pair.Key) || pair.Key.Length > 256 || pair.Key.Any(Char.IsControl)) throw new InvalidDataException("FFlag 名称无效。");
                    if (!(pair.Value is string) && !(pair.Value is bool) && !(pair.Value is int) && !(pair.Value is long) && !(pair.Value is decimal) && !(pair.Value is double))
                        throw new InvalidDataException("FFlags 只支持字符串、数字和布尔值。");
                    result[pair.Key] = pair.Value;
                }
                return result;
            }
            catch (InvalidDataException) { throw; }
            catch (Exception exception) { throw new InvalidDataException("FFlags JSON 无效，原配置未覆盖。", exception); }
        }

        public static void ValidateJson(string json) { Parse(json); }
    }

    internal static class AtomicJsonFile
    {
        public static FileStream AcquireLock(string path)
        {
            try { return new FileStream(path + ".rainstrap-lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException exception) { throw new IOException("此设置正由另一个 Rain Strap 操作，请稍后再试。", exception); }
        }

        public static string Write(string path, string json, byte[] expected, bool backup)
        {
            string temporary = path + ".rainstrap-temp-" + Guid.NewGuid().ToString("N");
            string backupPath = expected != null && backup ? path + ".rainstrap-backup-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N") : null;
            try
            {
                byte[] content = new UTF8Encoding(false).GetBytes(json);
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(content, 0, content.Length);
                    stream.Flush(true);
                }
                bool existsNow = File.Exists(path);
                if ((expected == null && existsNow) || (expected != null && (!existsNow || !File.ReadAllBytes(path).SequenceEqual(expected))))
                    throw new IOException("设置文件已被其他程序更改，本次没有覆盖，请重新读取后重试。");
                if (expected == null) File.Move(temporary, path);
                else File.Replace(temporary, path, backupPath);
                return backupPath;
            }
            finally
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}

