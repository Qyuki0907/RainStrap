using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace RainStrap
{
    internal sealed class InstalledBrowser
    {
        internal readonly string Id, Name, Executable;
        internal bool Chromium { get { return Id != "firefox"; } }
        internal InstalledBrowser(string id, string name, string executable) { Id = id; Name = name; Executable = executable; }
    }

    internal static class InstalledBrowsers
    {
        private static readonly string[] Ids = { "edge", "chrome", "firefox", "brave", "vivaldi", "opera" };
        private static readonly string[] Names = { "Microsoft Edge", "Google Chrome", "Mozilla Firefox", "Brave", "Vivaldi", "Opera" };
        private static readonly string[] Executables = { "msedge.exe", "chrome.exe", "firefox.exe", "brave.exe", "vivaldi.exe", "opera.exe" };
        private static readonly string[][] Locations = {
            new[] { @"Microsoft\Edge\Application\msedge.exe" },
            new[] { @"Google\Chrome\Application\chrome.exe" },
            new[] { @"Mozilla Firefox\firefox.exe" },
            new[] { @"BraveSoftware\Brave-Browser\Application\brave.exe" },
            new[] { @"Vivaldi\Application\vivaldi.exe" },
            new[] { @"Opera\launcher.exe", @"Programs\Opera\launcher.exe", @"Programs\Opera\opera.exe" }
        };

        internal static bool ValidChoice(string id) { return id == "auto" || Ids.Contains(id); }
        internal static List<InstalledBrowser> Detect()
        {
            var registered = new List<string>();
            foreach (RegistryHive hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 }) {
                try {
                    using (var root = RegistryKey.OpenBaseKey(hive, view)) {
                        foreach (string exe in Executables) using (var key = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\" + exe)) {
                            if (key != null) Add(registered, key.GetValue(null) as string);
                        }
                        using (var clients = root.OpenSubKey(@"Software\Clients\StartMenuInternet")) if (clients != null)
                            foreach (string name in clients.GetSubKeyNames()) using (var command = clients.OpenSubKey(name + @"\shell\open\command")) {
                                if (command != null) Add(registered, command.GetValue(null) as string);
                            }
                    }
                }
                catch (System.Security.SecurityException) { }
                catch (UnauthorizedAccessException) { }
                catch (IOException) { }
            }
            string[] roots = {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetEnvironmentVariable("ProgramW6432"),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            };
            var found = new List<InstalledBrowser>();
            for (int index = 0; index < Ids.Length; index++) {
                string id = Ids[index], exe = Executables[index];
                string candidate = registered.FirstOrDefault(path => MatchesExecutable(id, exe, path));
                if (candidate == null) foreach (string root in roots) {
                    if (String.IsNullOrEmpty(root)) continue;
                    candidate = Locations[index].Select(relative => Path.Combine(root, relative)).FirstOrDefault(File.Exists);
                    if (candidate != null) break;
                }
                if (candidate != null) found.Add(new InstalledBrowser(id, Names[index], candidate));
            }
            return found;
        }

        private static bool MatchesExecutable(string id, string exe, string path)
        { return String.Equals(Path.GetFileName(path), exe, StringComparison.OrdinalIgnoreCase) || id == "opera" && String.Equals(Path.GetFileName(path), "launcher.exe", StringComparison.OrdinalIgnoreCase) && path.IndexOf("Opera", StringComparison.OrdinalIgnoreCase) >= 0; }

        private static void Add(List<string> paths, string value)
        { string path = ExecutablePath(value); if (path != null && File.Exists(path) && !paths.Contains(path, StringComparer.OrdinalIgnoreCase)) paths.Add(path); }

        internal static string ExecutablePath(string value)
        {
            if (String.IsNullOrWhiteSpace(value)) return null;
            value = Environment.ExpandEnvironmentVariables(value.Trim());
            string path;
            if (value[0] == '"') { int end = value.IndexOf('"', 1); if (end < 0) return null; path = value.Substring(1, end - 1); }
            else { int end = value.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); if (end < 0) return null; path = value.Substring(0, end + 4); }
            try { return Path.IsPathRooted(path) && String.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase) ? Path.GetFullPath(path) : null; }
            catch (ArgumentException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (PathTooLongException) { return null; }
        }

        internal static InstalledBrowser Resolve(string choice, IEnumerable<InstalledBrowser> installed, bool automation)
        {
            var available = installed.Where(browser => !automation || browser.Chromium).ToList();
            return available.FirstOrDefault(browser => browser.Id == choice) ?? available.FirstOrDefault(browser => browser.Chromium) ?? available.FirstOrDefault();
        }

        internal static InstalledBrowser Selected(bool automation)
        {
            var browser = Resolve(PreferencesStore.Load().BrowserChoice, Detect(), automation);
            if (browser == null) throw new FileNotFoundException(automation ? "崩溃守护需要 Edge、Chrome 或其他 Chromium 浏览器，请先安装。" : "未找到支持的浏览器，请安装 Edge、Chrome 或 Firefox 后刷新检测。");
            return browser;
        }
    }
}
