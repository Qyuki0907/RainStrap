using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace RainStrap
{
    internal static class NativeGameAddress
    {
        public static bool TryParse(string input, out string link)
        {
            link = null;
            input = (input ?? "").Trim();
            if (input.Length == 0 || input.Length > 4096 || input.Any(Char.IsControl)) return false;
            ulong id;
            if (TryId(input, out id)) { link = BaseLink(id); return true; }
            Uri address;
            if (!Uri.TryCreate(input, UriKind.Absolute, out address) || !String.IsNullOrEmpty(address.UserInfo) || !String.IsNullOrEmpty(address.Fragment)) return false;
            if (address.Scheme == "https")
            {
                if (!address.IsDefaultPort || !String.IsNullOrEmpty(address.Query) ||
                    (address.Host != "www.roblox.com" && address.Host != "roblox.com")) return false;
                string[] segments = address.AbsolutePath.Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                if (segments.Length < 2 || segments[0] != "games" || !TryId(segments[1], out id)) return false;
                link = BaseLink(id); return true;
            }
            if (address.Scheme != "roblox" || address.Host != "experiences" || address.AbsolutePath != "/start" || address.Port != -1) return false;
            var query = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                foreach (string part in address.Query.TrimStart('?').Split('&'))
                {
                    int separator = part.IndexOf('=');
                    if (separator < 1) return false;
                    string key = Uri.UnescapeDataString(part.Substring(0, separator));
                    string value = Uri.UnescapeDataString(part.Substring(separator + 1));
                    if (query.ContainsKey(key) || value.Length == 0 || value.Any(Char.IsControl)) return false;
                    if (key != "placeId" && key != "gameInstanceId" && key != "accessCode" && key != "launchData") return false;
                    query.Add(key, value);
                }
            }
            catch (UriFormatException) { return false; }
            string place;
            if (!query.TryGetValue("placeId", out place) || !TryId(place, out id)) return false;
            Guid server;
            if (query.ContainsKey("gameInstanceId") && !Guid.TryParse(query["gameInstanceId"], out server)) return false;
            if (query.ContainsKey("gameInstanceId") && query.ContainsKey("accessCode")) return false;
            link = BaseLink(id);
            foreach (string key in new string[] { "gameInstanceId", "accessCode", "launchData" })
                if (query.ContainsKey(key)) link += "&" + key + "=" + Uri.EscapeDataString(query[key]);
            return true;
        }

        private static bool TryId(string value, out ulong id)
        {
            return UInt64.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0;
        }
        private static string BaseLink(ulong id) { return "roblox://experiences/start?placeId=" + id.ToString(CultureInfo.InvariantCulture); }
    }

    internal static class NativeClientDiscovery
    {
        internal static string FindStudio()
        {
            var candidates = new List<string>();
            foreach (string root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) }) {
                try { string versions = Path.Combine(root, "Roblox", "Versions"); if (!Directory.Exists(versions)) continue; foreach (string directory in Directory.GetDirectories(versions, "version-*")) { string path = Path.Combine(directory, "RobloxStudioBeta.exe"); if (File.Exists(path)) candidates.Add(path); } }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            return candidates.OrderByDescending(SafeWriteTime).FirstOrDefault();
        }
        internal static string ExtractPlayerPath(string command)
        {
            if (String.IsNullOrWhiteSpace(command)) return null;
            command = Environment.ExpandEnvironmentVariables(command.Trim());
            string path;
            if (command[0] == '"')
            {
                int end = command.IndexOf('"', 1);
                if (end < 0) return null;
                path = command.Substring(1, end - 1);
            }
            else
            {
                int end = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                if (end < 0) return null;
                path = command.Substring(0, end + 4);
            }
            try { return Path.IsPathRooted(path) && String.Equals(Path.GetFileName(path), "RobloxPlayerBeta.exe", StringComparison.OrdinalIgnoreCase) ? path : null; }
            catch (ArgumentException) { return null; }
        }

        public static string FindPlayer()
        {
            return ClientInstallStore.ActivePlayer() ?? FindInstalledPlayer();
        }

        internal static string FindInstalledPlayer()
        {
            foreach (RegistryKey root in new RegistryKey[] { Registry.CurrentUser, Registry.ClassesRoot })
                foreach (string protocol in new string[] { "roblox", "roblox-player" })
                {
                    try
                    {
                        string prefix = root == Registry.CurrentUser ? @"Software\Classes\" : "";
                        using (RegistryKey key = root.OpenSubKey(prefix + protocol + @"\shell\open\command"))
                        {
                            string path = key == null ? null : ExtractPlayerPath(key.GetValue("") as string);
                            if (path != null && File.Exists(path)) return path;
                        }
                    }
                    catch (System.Security.SecurityException) { }
                    catch (UnauthorizedAccessException) { }
                }
            var candidates = new List<string>();
            foreach (string root in new string[] {
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
            {
                if (String.IsNullOrEmpty(root)) continue;
                string versions = Path.Combine(root, "Roblox", "Versions");
                try
                {
                    if (!Directory.Exists(versions)) continue;
                    foreach (string directory in Directory.GetDirectories(versions, "version-*"))
                    {
                        string path = Path.Combine(directory, "RobloxPlayerBeta.exe");
                        if (File.Exists(path)) candidates.Add(path);
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return candidates.OrderByDescending(SafeWriteTime).FirstOrDefault();
        }
        private static DateTime SafeWriteTime(string path)
        {
            try { return File.GetLastWriteTimeUtc(path); }
            catch (IOException) { return DateTime.MinValue; }
            catch (UnauthorizedAccessException) { return DateTime.MinValue; }
        }
    }

    internal static class NativeLauncher
    {
        internal static ProcessStartInfo BuildStartInfo(string playerPath, string input, bool appOnly)
        {
            if (String.IsNullOrWhiteSpace(playerPath) || !Path.IsPathRooted(playerPath) ||
                !String.Equals(Path.GetFileName(playerPath), "RobloxPlayerBeta.exe", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("请选择已安装的 Roblox 官方客户端。");
            string link = null;
            if (!appOnly && !GameAddress.TryNativeLink(input, out link))
                throw new ArgumentException("请输入游戏数字 ID、官方游戏链接（不含查询参数）或 roblox://experiences/start 深层链接。网页私服邀请链接需先在官方客户端处理。");
            return new ProcessStartInfo {
                FileName = playerPath,
                Arguments = appOnly ? "" : WindowsArguments.QuoteArgument(link),
                WorkingDirectory = Path.GetDirectoryName(playerPath),
                UseShellExecute = false
            };
        }
        public static string StartGame(string input) { return Start(input, false); }
        public static string OpenApp() { return Start(null, true); }
        internal static void OpenStudio()
        {
            string path = NativeClientDiscovery.FindStudio();
            if (path == null) throw new FileNotFoundException("请先安装官方 Roblox Studio。");
            using (var process = Process.Start(new ProcessStartInfo(path) { WorkingDirectory = Path.GetDirectoryName(path), UseShellExecute = false })) {
                if (process == null) throw new InvalidOperationException("无法启动 Roblox Studio。");
            }
        }
        internal static ProcessStartInfo BuildBootstrapStartInfo(string input, bool appOnly)
        {
            var request = BootstrapRequest.Parse(appOnly ? "--bootstrap-app" : "--bootstrap-game", input);
            return new ProcessStartInfo(AppPaths.LauncherExecutable) {
                UseShellExecute = false,
                Arguments = request.AppOnly ? "--bootstrap-app" : "--bootstrap-game " + WindowsArguments.QuoteArgument(request.Link)
            };
        }
        private static string Start(string input, bool appOnly)
        {
            var info = BuildBootstrapStartInfo(input, appOnly);
            using (Process process = Process.Start(info))
            {
                if (process == null) throw new InvalidOperationException("启动页面未创建进程。");
                return "已打开 Rain Strap 启动页面。登录与进游戏结果请以 Roblox 客户端为准。";
            }
        }
    }
}
