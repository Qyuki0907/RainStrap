using System;
using System.Diagnostics;
using System.IO;
using System.Management;

namespace RainStrap
{
    internal static class AccountBrowser
    {
        internal const string SessionArguments = "--remote-debugging-port=0 --remote-debugging-address=127.0.0.1 ";
        internal static string FindBrowser()
        {
            var browser = InstalledBrowsers.Resolve("auto", InstalledBrowsers.Detect(), true);
            return browser == null ? null : browser.Executable;
        }

        internal static string BuildArguments(AccountProfile profile, string target)
        { return BuildArguments(profile, target, new InstalledBrowser("edge", "Microsoft Edge", "")); }

        internal static string ProfileDirectory(AccountProfile profile, InstalledBrowser browser)
        {
            string legacy = AppPaths.ProfileDirectory(profile.Id);
            if (!InstalledBrowsers.ValidChoice(browser.Id) || browser.Id == "auto") throw new ArgumentException("浏览器选择无效。");
            return browser.Id == LegacyBrowser(legacy) ? legacy : Path.Combine(AppPaths.BrowserProfiles, profile.Id + "-" + browser.Id);
        }

        private static string LegacyBrowser(string directory)
        {
            string marker = Path.Combine(directory, "rainstrap-browser.txt");
            if (File.Exists(marker)) {
                string recorded = File.ReadAllText(marker).Trim();
                if (InstalledBrowsers.ValidChoice(recorded) && recorded != "auto") return recorded;
            }
            if (Directory.Exists(Path.Combine(directory, "Default"))) foreach (string root in new[] {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) }) {
                if (String.IsNullOrEmpty(root)) continue;
                if (File.Exists(Path.Combine(root, @"Microsoft\Edge\Application\msedge.exe"))) return "edge";
                if (File.Exists(Path.Combine(root, @"Google\Chrome\Application\chrome.exe"))) return "chrome";
            }
            return "edge";
        }

        internal static string BuildArguments(AccountProfile profile, string target, InstalledBrowser browser)
        {
            if (profile == null) throw new ArgumentNullException("profile");
            string url;
            url = NormalizeTarget(target);
            string profilePath = ProfileDirectory(profile, browser);
            if (!browser.Chromium) return "-no-remote -profile " + WindowsArguments.QuoteArgument(profilePath) + " -new-window " + WindowsArguments.QuoteArgument(url);
            return "--user-data-dir=" + WindowsArguments.QuoteArgument(profilePath) + " --disable-extensions --disable-component-extensions-with-background-pages --disable-background-mode --no-first-run --no-default-browser-check --new-window " + WindowsArguments.QuoteArgument(url);
        }

        internal static int Open(AccountProfile profile, string target)
        { return Open(profile, target, InstalledBrowsers.Selected(false)); }

        internal static int Open(AccountProfile profile, string target, InstalledBrowser browser)
        { return Open(profile, target, browser, false); }

        internal static int OpenForRecovery(AccountProfile profile, InstalledBrowser browser)
        { return Open(profile, "https://www.roblox.com/home", browser, true); }

        private static int Open(AccountProfile profile, string target, InstalledBrowser browser, bool forRecovery)
        {
            var start = BuildStartInfo(profile, target, browser, forRecovery);
            string directory = ProfileDirectory(profile, browser);
            if (!browser.Chromium && FirefoxProfileInUse(directory)) throw new InvalidOperationException("此账号的 Firefox 网页已打开，请在原窗口操作；重新打开目标前，请先关闭该账号的 Firefox 窗口。");
            Directory.CreateDirectory(directory);
            if (directory == AppPaths.ProfileDirectory(profile.Id)) File.WriteAllText(Path.Combine(directory, "rainstrap-browser.txt"), browser.Id);
            if (!browser.Chromium) File.WriteAllText(Path.Combine(directory, "user.js"), "user_pref(\"extensions.enabledScopes\", 0);\r\nuser_pref(\"extensions.autoDisableScopes\", 15);\r\nuser_pref(\"xpinstall.enabled\", false);\r\nuser_pref(\"browser.shell.checkDefaultBrowser\", false);\r\n");
            using (Process process = Process.Start(start))
            {
                if (process == null) throw new InvalidOperationException("独立账号页面未创建进程。");
                return process.Id;
            }
        }

        internal static ProcessStartInfo BuildStartInfo(AccountProfile profile, string target, InstalledBrowser browser, bool forRecovery = false)
        {
            string arguments = BuildArguments(profile, target, browser);
            if (forRecovery && browser.Chromium) arguments = SessionArguments + arguments;
            return new ProcessStartInfo(browser.Executable, arguments) { UseShellExecute = false };
        }

        private static bool FirefoxProfileInUse(string directory)
        {
            using (var search = new ManagementObjectSearcher("root\\CIMV2", "SELECT CommandLine,SessionId FROM Win32_Process WHERE Name='firefox.exe'", new EnumerationOptions { ReturnImmediately = true, Timeout = TimeSpan.FromSeconds(3) }))
            using (var processes = search.Get()) foreach (ManagementObject process in processes) using (process) {
                if (Convert.ToInt32(process["SessionId"]) == Process.GetCurrentProcess().SessionId && UsesFirefoxProfile(process["CommandLine"] as string, directory)) return true;
            }
            return false;
        }

        internal static bool UsesFirefoxProfile(string command, string directory)
        {
            var args = RobloxProcessIdentity.Arguments(command);
            for (int index = 0; index + 1 < args.Length; index++) if (args[index].Equals("-profile", StringComparison.OrdinalIgnoreCase) && args[index + 1].Equals(directory, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        internal static string NormalizeTarget(string target)
        {
            if (String.IsNullOrWhiteSpace(target)) return "https://www.roblox.com/home";
            target = target.Trim();
            if (target == "https://www.roblox.com/login" || target == "https://www.roblox.com/home") return target;
            string serverPage;
            if (TryNormalizeServerPage(target, out serverPage)) return serverPage;
            if (target.IndexOf("/share?", StringComparison.Ordinal) >= 0 || target.IndexOf("/share/", StringComparison.Ordinal) >= 0 ||
                target.IndexOf("/share-links?", StringComparison.Ordinal) >= 0 || target.IndexOf("privateServerLinkCode=", StringComparison.OrdinalIgnoreCase) >= 0)
                return PrivateServerTarget.Parse(target).BrowserUrl;
            string url;
            if (GameAddress.TryNormalize(target, out url)) return url;
            string native;
            if (GameAddress.TryNativeLink(target, out native))
            {
                Uri address = new Uri(native);
                string query = address.Query.TrimStart('?');
                if (query.StartsWith("placeId=", StringComparison.Ordinal) && query.IndexOf('&') < 0)
                    return "https://www.roblox.com/games/" + query.Substring("placeId=".Length);
            }
            throw new ArgumentException("选定账号请使用游戏 ID 或官方游戏网页链接；含服务器/访问码的原生链接不能直接转换为网页。");
        }

        private static bool TryNormalizeServerPage(string input, out string normalized)
        {
            normalized = null;
            Uri address;
            if (!Uri.TryCreate(input, UriKind.Absolute, out address) || address.Scheme != "https" ||
                address.Host != "www.roblox.com" || !address.IsDefaultPort || address.UserInfo.Length > 0 ||
                address.Fragment.Length > 0 || address.AbsolutePath != "/games/start") return false;

            var match = System.Text.RegularExpressions.Regex.Match(address.Query, @"^\?placeId=([0-9]+)&gameInstanceId=([a-fA-F0-9-]{36})$");
            long place;
            Guid server;
            if (!match.Success || !Int64.TryParse(match.Groups[1].Value, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out place) || place <= 0 ||
                !Guid.TryParse(match.Groups[2].Value, out server) || server == Guid.Empty) return false;

            normalized = "https://www.roblox.com/games/start?placeId=" + match.Groups[1].Value + "&gameInstanceId=" + server.ToString();
            return true;
        }
    }
}
