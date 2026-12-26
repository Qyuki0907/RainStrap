using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;

namespace RainStrap
{
    internal static class GraphicsApplyService
    {
        public static async Task<string> ApplyAsync(LauncherPreferences preferences)
        {
            PreferencesStore.Validate(preferences);
            var serializer = new JavaScriptSerializer { MaxJsonLength = 16777216 };
            var snapshot = serializer.Deserialize<LauncherPreferences>(serializer.Serialize(preferences));
            PreferencesStore.Save(snapshot);
            if (!snapshot.Flags.Enabled) return "FFlags 管理已关闭；偏好已保存，未写入客户端。";
            var targets = ResolveTargets(snapshot.Flags.Target, RobloxLocator.FindLatestPlayer, NativeClientDiscovery.FindStudio);
            foreach (string path in targets) GraphicsSettings.EnsureTargetStopped(path);
            var completed = new List<string>();
            try { foreach (string path in targets) { string message = await ApplySingleAsync(path, snapshot); completed.Add(Path.GetFileName(path) + "：" + message); } }
            catch (Exception error) { throw new InvalidOperationException((completed.Count == 0 ? "" : "部分目标已应用：\n" + String.Join("\n", completed) + "\n其余目标未完成：") + error.Message, error); }
            return String.Join("\n\n", completed);
        }

        internal static string[] ResolveTargets(string target, Func<string> player, Func<string> studio)
        {
            var paths = new List<string>();
            if (target == "Player" || target == "Both") { string path = player(); if (path == null) throw new FileNotFoundException("没有检测到 Roblox Player；未开始应用。 "); paths.Add(path); }
            if (target == "Studio" || target == "Both") { string path = studio(); if (path == null) throw new FileNotFoundException("没有检测到 Roblox Studio；未开始应用。请安装 Studio 或选择 Player。"); paths.Add(path); }
            if (paths.Count == 0) throw new InvalidDataException("应用目标无效。");
            return paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        private static async Task<string> ApplySingleAsync(string playerPath, LauncherPreferences snapshot)
        {
            try { return await Task.Run(delegate { return GraphicsSettings.Apply(playerPath, snapshot); }); }
            catch (UnauthorizedAccessException)
            {
                if (IsAdministrator()) throw;
                if (!IsStandardInstallation(playerPath))
                    throw new UnauthorizedAccessException("此安装目录需要写入权限。请为 Roblox 安装目录提供权限，或使用官方标准安装位置。");
            }
            return await ApplyWithElevationAsync(playerPath, snapshot);
        }

        private static async Task<string> ApplyWithElevationAsync(string playerPath, LauncherPreferences preferences)
        {
            Directory.CreateDirectory(AppPaths.RainStrapData);
            string requestPath = Path.Combine(AppPaths.RainStrapData, "apply-" + Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(requestPath, new JavaScriptSerializer { MaxJsonLength = 16777216 }.Serialize(preferences), new UTF8Encoding(false));
            try {
                string executable = AppPaths.LauncherExecutable;
                string arguments = "--apply-graphics " + WindowsArguments.QuoteArgument(playerPath) + " " + WindowsArguments.QuoteArgument(requestPath);
                Process child;
                try
                {
                    child = Process.Start(new ProcessStartInfo {
                        FileName = executable,
                        Arguments = arguments,
                        WorkingDirectory = Path.GetDirectoryName(executable),
                        UseShellExecute = true,
                        Verb = "runas"
                    });
                }
                catch (Win32Exception exception)
                {
                    if (exception.NativeErrorCode == 1223) throw new OperationCanceledException("已取消管理员授权，Roblox 画面设置未应用。");
                    throw;
                }
                if (child == null) throw new InvalidOperationException("未能启动设置应用程序。");
                int code;
                using (child) { await Task.Run(delegate { child.WaitForExit(); }); code = child.ExitCode; }
                if (code != 0) throw new InvalidOperationException("画面设置应用失败，请查看管理员窗口中的错误信息。");
                return "画面设置已应用；若原配置存在，已保留备份。下次启动 Roblox 时读取。\n配置目录：" + Path.Combine(Path.GetDirectoryName(playerPath), "ClientSettings");
            }
            finally { try { File.Delete(requestPath); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }

        public static int RunElevated(string[] args)
        {
            try
            {
                int texture, msaa;
                LauncherPreferences preferences;
                string playerPath;
                if (args.Length == 3)
                {
                    preferences = ReadRequest(args[2]); playerPath = Path.GetFullPath(args[1]);
                }
                else {
                    if (args.Length != 5 || !Int32.TryParse(args[1], out texture) || !Int32.TryParse(args[2], out msaa) || (args[3] != "0" && args[3] != "1")) throw new ArgumentException("画面设置请求格式无效。");
                    preferences = new LauncherPreferences { TextureQuality = texture, MsaaSamples = msaa, DisableDpiScaling = args[3] == "1" };
                    playerPath = Path.GetFullPath(args[4]);
                }
                PreferencesStore.Validate(preferences);
                if (!IsStandardInstallation(playerPath)) throw new InvalidDataException("只允许为标准安装目录的 Roblox 客户端应用设置。");
                GraphicsSettings.Apply(playerPath, preferences);
                return 0;
            }
            catch (Exception exception)
            {
                AppMessage.Show(exception.Message, "Rain Strap · 画面设置", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }

        internal static LauncherPreferences ReadRequest(string path)
        {
            path = Path.GetFullPath(path);
            string parent = Path.GetFullPath(AppPaths.RainStrapData).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!path.StartsWith(parent, StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(path).StartsWith("apply-", StringComparison.Ordinal) || !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("设置请求路径无效。");
            var file = new FileInfo(path);
            if ((file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length > 16777216) throw new InvalidDataException("设置请求文件无效。");
            var preferences = new JavaScriptSerializer { MaxJsonLength = 16777216 }.Deserialize<LauncherPreferences>(File.ReadAllText(path, Encoding.UTF8));
            PreferencesStore.Validate(preferences); return preferences;
        }

        private static bool IsAdministrator()
        {
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }

        internal static bool IsStandardInstallation(string playerPath)
        {
            if (String.IsNullOrWhiteSpace(playerPath)) return false;
            try
            {
                string full = Path.GetFullPath(playerPath);
                if (!File.Exists(full) || (!String.Equals(Path.GetFileName(full), "RobloxPlayerBeta.exe", StringComparison.OrdinalIgnoreCase) && !String.Equals(Path.GetFileName(full), "RobloxStudioBeta.exe", StringComparison.OrdinalIgnoreCase))) return false;
                foreach (string root in new string[] {
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) })
                {
                    if (String.IsNullOrEmpty(root)) continue;
                    string versions = Path.GetFullPath(Path.Combine(root, "Roblox", "Versions")) + Path.DirectorySeparatorChar;
                    if (!full.StartsWith(versions, StringComparison.OrdinalIgnoreCase)) continue;
                    string relative = full.Substring(versions.Length);
                    string[] parts = relative.Split(Path.DirectorySeparatorChar);
                    if (parts.Length != 2 || !parts[0].StartsWith("version-", StringComparison.OrdinalIgnoreCase)) continue;
                    var current = new DirectoryInfo(Path.GetDirectoryName(full));
                    while (current != null)
                    {
                        if ((current.Attributes & FileAttributes.ReparsePoint) != 0) return false;
                        current = current.Parent;
                    }
                    string settings = Path.Combine(Path.GetDirectoryName(full), "ClientSettings");
                    if (Directory.Exists(settings) && (File.GetAttributes(settings) & FileAttributes.ReparsePoint) != 0) return false;
                    string config = Path.Combine(settings, "ClientAppSettings.json");
                    if (File.Exists(config) && (File.GetAttributes(config) & FileAttributes.ReparsePoint) != 0) return false;
                    string lockPath = config + ".rainstrap-lock";
                    if (File.Exists(lockPath) && (File.GetAttributes(lockPath) & FileAttributes.ReparsePoint) != 0) return false;
                    string manifestPath = config + ".rainstrap-flags.json";
                    if (File.Exists(manifestPath) && (File.GetAttributes(manifestPath) & FileAttributes.ReparsePoint) != 0) return false;
                    return true;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            return false;
        }

    }
}
