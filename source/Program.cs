using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;

namespace RainStrap
{
    internal static class Program
    {
        internal static bool Verification;
        internal static string VerificationDirectory;
        [STAThread]
        private static int Main(string[] args)
        {
            AppDomain.CurrentDomain.AssemblyResolve += MusicWebDependencies.Resolve;
            Verification = args.Length > 0 && (args[0] == "--ui-smoke" || args[0] == "--self-test" || args[0] == "--recovery-network-check");
            VerificationDirectory = Verification ? Path.GetFullPath(args.Length > 1 ? args[1] : "test-output") : null;
            try
            {
                if (args.Length > 0 && args[0] == "--apply-launcher-update") return LauncherUpdate.Apply(args);
                if (args.Length > 0 && args[0] == "--clean-system-memory") {
                    if (args.Length != 1) return 1;
                    try { return SystemMemoryCleaner.RunElevated(); } catch { return 1; }
                }
                if (args.Length == 1 && args[0] == "--updated") args = new string[0];
                if (args.Length == 2 && args[0] == "--portable-probe") {
                    PortableData.Ensure(AppPaths.DataRoot);
                    File.WriteAllText(args[1], AppPaths.DataRoot, new UTF8Encoding(false)); return 0;
                }
                if (args.Length == 2 && args[0] == "--launcher-probe") {
                    PortableData.Ensure(AppPaths.DataRoot);
                    var appStart = NativeLauncher.BuildBootstrapStartInfo(null, true);
                    var gameStart = NativeLauncher.BuildBootstrapStartInfo("123456", false);
                    var report = new { Executable = AppPaths.LauncherExecutable, BaseDirectory = AppPaths.BaseDirectory, DataRoot = AppPaths.DataRoot, Core = LauncherLocation.Core, AppExecutable = appStart.FileName, AppArguments = appStart.Arguments, GameExecutable = gameStart.FileName, GameArguments = gameStart.Arguments, ProtocolCommand = LaunchProtocol.Command(AppPaths.LauncherExecutable) };
                    File.WriteAllText(args[1], new JavaScriptSerializer().Serialize(report), new UTF8Encoding(false)); return 0;
                }
                if (args.Length == 0 || args[0] != "--memory-probe") PortableData.Initialize();
                if (args.Length == 2 && args[0] == "--migrate-data") {
                    File.WriteAllText(args[1], "Migration completed: " + AppPaths.DataRoot, new UTF8Encoding(false)); return 0;
                }
                L10n.Initialize();
                if (args.Length > 0 && (args[0] == "--protocol" || args[0] == "--bootstrap-app" || args[0] == "--bootstrap-game")) return BootstrapWindow.Run(args);
                if (args.Length == 1 && args[0] == "--register-protocols") {
                    try { LaunchProtocol.Register(AppPaths.LauncherExecutable); return 0; }
                    catch { return 1; }
                }
                if (args.Length > 0 && args[0] == "--apply-nvidia") return NvidiaDriver.RunHelper(args);
                if (args.Length > 0 && args[0] == "--assetwarp-route") return AssetWarpRouting.Helper(args);
                if (args.Length == 2 && args[0] == "--music-network-check") return MusicChecks.NetworkCheck(args[1]);
                if (args.Length == 2 && args[0] == "--music-official-check") return MusicCookieChecks.NetworkCheck(args[1]);
                if (args.Length == 2 && args[0] == "--moekoe-network-check") return MusicChecks.MoeKoeNetworkCheck(args[1]);
                if (args.Length == 2 && args[0] == "--free-music-check") return MusicChecks.FreeNetworkCheck(args[1]);
                if (args.Length == 2 && args[0] == "--flag-network-check") return FlagWorkspaceChecks.NetworkCheck(args[1]);
                if (args.Length == 2 && args[0] == "--memory-probe") return MemoryChecks.Probe(args[1]);
                if (args.Length == 2 && args[0] == "--memory-account-check") return ProcessIdentityChecks.LiveCheck(args[1]);
                if (args.Length == 2 && args[0] == "--recovery-network-check") return RecoveryChecks.NetworkCheck(args[1]);
                if (args.Length == 2 && args[0] == "--client-network-check") return ClientDeploymentChecks.NetworkCheck(args[1]);
                if (args.Length > 0 && String.Equals(args[0], "--self-test", StringComparison.OrdinalIgnoreCase))
                    return SelfTest.Run(args.Length > 1 ? args[1] : Path.Combine(AppPaths.BaseDirectory, "test-output"));
                if (args.Length > 0 && args[0] == "--mods") return ModApplyService.RunElevated(args);
                if (args.Length > 0 && String.Equals(args[0], "--launch", StringComparison.OrdinalIgnoreCase))
                    return CommandLineLauncher.Run(args);
                if (args.Length > 0 && String.Equals(args[0], "--ui-smoke", StringComparison.OrdinalIgnoreCase))
                    return UiSmoke.Run(args.Length > 1 ? args[1] : Path.Combine(AppPaths.BaseDirectory, "test-output"));
                if (args.Length > 0 && String.Equals(args[0], "--apply-graphics", StringComparison.OrdinalIgnoreCase))
                    return GraphicsApplyService.RunElevated(args);
                if (args.Length > 0 && String.Equals(args[0], "--open-app", StringComparison.OrdinalIgnoreCase))
                    return CommandLineLauncher.Run(args);
                if (args.Length > 0 && String.Equals(args[0], "--plan", StringComparison.OrdinalIgnoreCase))
                    return CommandLineLauncher.Run(args);
                if (args.Length > 0) throw new ArgumentException("未知命令行参数。");

                var application = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                application.Run(new RainStrapWindow());
                return 0;
            }
            catch (Exception exception)
            {
                string errorPath = Path.Combine(Path.GetTempPath(), "rain-strap-error.txt");
                bool verification = args.Length > 0 && (String.Equals(args[0], "--ui-smoke", StringComparison.OrdinalIgnoreCase) || String.Equals(args[0], "--self-test", StringComparison.OrdinalIgnoreCase));
                try
                {
                    if (verification)
                    {
                        string output = args.Length > 1 ? Path.GetFullPath(args[1]) : Path.Combine(AppPaths.BaseDirectory, "test-output");
                        Directory.CreateDirectory(output);
                        errorPath = Path.Combine(output, "ui-error.txt");
                    }
                    File.WriteAllText(errorPath, exception.ToString(), new UTF8Encoding(false));
                }
                catch (Exception) { errorPath = "无法写入错误记录"; }
                if (!verification) AppMessage.Show("Rain Strap 遇到错误：\n" + exception.Message + "\n\n记录位置：" + errorPath, "Rain Strap", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }
    }

    internal static class AppPaths
    {
        static AppPaths() { }
        public static readonly string BaseDirectory = LauncherLocation.BaseDirectory;
        public static readonly string LauncherExecutable = LauncherLocation.Executable;
        public static readonly string DataRoot = Path.Combine(Program.Verification ? Program.VerificationDirectory : BaseDirectory, "RainStrapData");
        public static readonly string RainStrapData = Path.Combine(DataRoot, "config");
        public static readonly string RainCenterData = Path.Combine(DataRoot, "Account");
        public static readonly string MusicData = Path.Combine(DataRoot, "Music");
        public static readonly string CustomColor = Path.Combine(DataRoot, "Custom Color");
        public static readonly string Resources = Path.Combine(DataRoot, "Resources");
        public static readonly string VersionRoot = Path.Combine(DataRoot, "Version");
        public static readonly string RainCenterSettings = Path.Combine(RainCenterData, "settings.json");
        public static readonly string BrowserProfiles = Path.Combine(RainCenterData, "BrowserProfiles");
        public static readonly string RobloxVersions = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "Versions");

        public static string ProfileDirectory(string id)
        {
            Guid parsed;
            if (!Guid.TryParseExact(id, "N", out parsed)) throw new ArgumentException("账号资料标识无效。");
            return Path.Combine(BrowserProfiles, parsed.ToString("N"));
        }
    }

    public sealed class AccountProfile
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public long PublicUserId { get; set; }
    }

    public sealed class RainCenterSettings
    {
        public List<AccountProfile> Accounts { get; set; }
        public string GameLink { get; set; }
        public int LaunchSpacingSeconds { get; set; }
    }

    internal static class SettingsReader
    {
        public static RainCenterSettings Load()
        {
            if (!File.Exists(AppPaths.RainCenterSettings))
                return new RainCenterSettings { Accounts = new List<AccountProfile>(), GameLink = "", LaunchSpacingSeconds = 5 };

            var settings = new JavaScriptSerializer().Deserialize<RainCenterSettings>(File.ReadAllText(AppPaths.RainCenterSettings, Encoding.UTF8));
            if (settings == null) throw new InvalidDataException("雨中心配置为空。");
            if (settings.Accounts == null) settings.Accounts = new List<AccountProfile>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            settings.Accounts = settings.Accounts.Where(delegate(AccountProfile account) {
                Guid ignored;
                return account != null && Guid.TryParseExact(account.Id, "N", out ignored) && seen.Add(account.Id);
            }).ToList();
            foreach (AccountProfile account in settings.Accounts)
                account.Name = String.IsNullOrWhiteSpace(account.Name) ? "未命名账号" : account.Name.Trim();
            settings.GameLink = settings.GameLink ?? "";
            settings.LaunchSpacingSeconds = Math.Max(2, Math.Min(30, settings.LaunchSpacingSeconds));
            return settings;
        }
    }

    internal static class AccountProfilesStore
    {
        internal static List<AccountProfile> Load()
        {
            return SettingsReader.Load().Accounts;
        }

        internal static AccountProfile Add(string name)
        {
            return Add(name, AppPaths.RainCenterSettings);
        }

        internal static AccountProfile Add(string name, string path)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0) throw new ArgumentException("请输入账号别名。");
            if (name.Length > 40) throw new ArgumentException("账号别名最多 40 个字符。");
            path = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (AtomicJsonFile.AcquireLock(path))
            {
                byte[] expected = File.Exists(path) ? File.ReadAllBytes(path) : null;
                var serializer = new JavaScriptSerializer();
                var document = expected == null ? new Dictionary<string, object>() :
                    serializer.DeserializeObject(new UTF8Encoding(false, true).GetString(expected).TrimStart('\uFEFF')) as IDictionary<string, object>;
                if (document == null) throw new InvalidDataException("账号配置格式无效，原文件未修改。");
                object raw;
                var accounts = new List<object>();
                if (document.TryGetValue("Accounts", out raw) && raw != null)
                {
                    var array = raw as object[];
                    if (array == null) throw new InvalidDataException("账号列表格式无效，原文件未修改。");
                    accounts.AddRange(array);
                }
                foreach (object value in accounts)
                {
                    var account = value as IDictionary<string, object>;
                    object alias;
                    if (account != null && account.TryGetValue("Name", out alias) &&
                        String.Equals((alias as string ?? "").Trim(), name, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("已经存在同名账号别名。");
                }
                var profile = new AccountProfile { Id = Guid.NewGuid().ToString("N"), Name = name };
                accounts.Add(profile);
                document["Accounts"] = accounts;
                AtomicJsonFile.Write(path, serializer.Serialize(document), expected, true);
                return profile;
            }
        }
    }

    internal static class GameAddress
    {
        public static bool TryNativeLink(string input, out string link)
        {
            return NativeGameAddress.TryParse(input, out link);
        }
        public static bool TryNormalize(string input, out string normalized)
        {
            normalized = null;
            input = (input ?? "").Trim();
            ulong placeId;
            if (UInt64.TryParse(input, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out placeId) && placeId > 0)
            {
                normalized = "https://www.roblox.com/games/" + placeId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                return true;
            }

            Uri address;
            if (!Uri.TryCreate(input, UriKind.Absolute, out address) || address.Scheme != "https" || !address.IsDefaultPort || !String.IsNullOrEmpty(address.UserInfo))
                return false;
            if (!String.Equals(address.Host, "www.roblox.com", StringComparison.OrdinalIgnoreCase) && !String.Equals(address.Host, "roblox.com", StringComparison.OrdinalIgnoreCase))
                return false;
            string[] segments = address.AbsolutePath.Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length < 2 || !String.Equals(segments[0], "games", StringComparison.OrdinalIgnoreCase) ||
                !UInt64.TryParse(segments[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out placeId) || placeId == 0)
                return false;
            normalized = "https://www.roblox.com" + address.AbsolutePath + address.Query;
            return true;
        }
    }

    internal static class WindowsArguments
    {
        public static string QuoteArgument(string argument)
        {
            if (argument == null) throw new ArgumentNullException("argument");
            var result = new StringBuilder("\"");
            int slashCount = 0;
            foreach (char character in argument)
            {
                if (character == '\\') { slashCount++; continue; }
                if (character == '"') result.Append('\\', slashCount * 2 + 1).Append('"');
                else result.Append('\\', slashCount).Append(character);
                slashCount = 0;
            }
            return result.Append('\\', slashCount * 2).Append('"').ToString();
        }

    }

    internal static class RobloxLocator
    {
        public static string FindLatestPlayer()
        {
            return NativeClientDiscovery.FindPlayer();
        }

        public static int RunningCount()
        {
            int count = 0;
            foreach (System.Diagnostics.Process process in ProcessStarter.GetProcesses("RobloxPlayerBeta").Concat(ProcessStarter.GetProcesses("RobloxPlayer")))
            {
                try { count++; }
                finally { process.Dispose(); }
            }
            return count;
        }
    }

    internal static class ProcessStarter
    {
        public static void Start(string fileName, string arguments, string workingDirectory)
        {
            using (var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(fileName, arguments) {
                WorkingDirectory = workingDirectory,
                UseShellExecute = false
            })) { }
        }

        public static List<System.Diagnostics.Process> GetProcesses(string processName)
        {
            try { return System.Diagnostics.Process.GetProcessesByName(processName).ToList(); }
            catch { return new List<System.Diagnostics.Process>(); }
        }
    }
}

