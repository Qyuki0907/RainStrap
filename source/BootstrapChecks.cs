using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace RainStrap
{
    internal static class BootstrapChecks
    {
        internal static void Run(string fixture, List<string> results)
        {
            const string web = "roblox-player:1+launchmode:play+gameinfo:FAKE_TICKET+launchtime:123+placelauncherurl:https%3A%2F%2Fassetgame.roblox.com%2Fgame%2FPlaceLauncher.ashx%3Frequest%3DRequestGame%26placeId%3D123+browsertrackerid:0+robloxLocale:en_us+gameLocale:en_us+channel:";
            var request = BootstrapRequest.Parse("--protocol", web);
            Check(request.Link == web && !request.AppOnly, "网页启动协议保留原始票据字符串，不执行 URI 重编码", results);
            string player = Path.Combine(fixture, "RobloxPlayerBeta.exe");
            var plan = request.BuildStartInfo(player);
            Check(plan.FileName == player && !plan.UseShellExecute && plan.Arguments == WindowsArguments.QuoteArgument(web), "网页协议作为一个带引号参数直接传给官方 Player，不回调 Shell", results);
            Check(BootstrapRequest.Parse("--bootstrap-game", "123").Link == "roblox://experiences/start?placeId=123" && BootstrapRequest.Parse("--bootstrap-app", null).BuildStartInfo(player).Arguments == "", "本地游戏和应用首页共享独立启动页请求", results);
            Check(BootstrapRequest.ValidProtocol("roblox://experiences/start?placeId=123&accessCode=TEST") && BootstrapRequest.ValidProtocol("roblox://navigation/share_links?code=TEST&type=Server"), "兼容官方游戏与分享协议入口", results);
            Check(BootstrapRequest.ValidProtocol("roblox://placeID=123&linkCode=TEST"), "兼容旧版官方 placeID 私服协议", results);
            foreach (string host in new[] { "www.roblox.com", "roblox.com", "assetgame.roblox.com" }) foreach (string scheme in new[] { "http", "https" }) {
                string actual = web.Replace("https%3A%2F%2Fassetgame.roblox.com%2Fgame%2FPlaceLauncher.ashx", Uri.EscapeDataString(scheme + "://" + host + "/Game/PlaceLauncher.ashx"));
                Check(BootstrapRequest.ValidProtocol(actual) && BootstrapRequest.Parse("--protocol", actual).BuildStartInfo(player).Arguments == WindowsArguments.QuoteArgument(actual), "官方网页 " + scheme + " " + host + " PlaceLauncher 格式原样兼容", results);
            }
            Check(BootstrapRequest.ValidProtocol(web + "+avatar+LaunchExp:InApp") && !BootstrapRequest.ValidProtocol(web + "+avatar+avatar"), "官方独立参数可传递，同名独立参数仍拒绝", results);
            Check(BootstrapRequest.ValidProtocol(web.Replace("+gameinfo:FAKE_TICKET", "")), "官方未提供 gameinfo 时仍由 Roblox 自身处理登录，不伪造票据", results);
            foreach (string invalid in new[] { web.Replace("assetgame.roblox.com", "evil.test"), web.Replace("assetgame.roblox.com", "www.roblox.com.evil.test"), web.Replace("https%3A", "file%3A"), web.Replace("assetgame.roblox.com", "user%40www.roblox.com"), web.Replace("PlaceLauncher.ashx", "Other.ashx"), web.Replace("assetgame.roblox.com", "www.roblox.com%3A444"), web + "+launchmode:play", web.Replace("launchmode:play", "launchmode:install"), web.Replace("gameinfo:FAKE_TICKET", "gameinfo:"), web + "\" --bad", web + "\n", "https://www.roblox.com/games/123", "roblox://evil/start?placeId=123", "roblox://experiences/start?placeId=123#fragment" })
                Check(!BootstrapRequest.ValidProtocol(invalid), "拒绝外域、歧义、非游戏协议或命令参数（不记录票据）", results);
            DateTime now = DateTime.UtcNow; var baseline = new HashSet<int> { 10 };
            int session; using (var current = Process.GetCurrentProcess()) session = current.SessionId;
            Check(BootstrapProcesses.Matches(player, baseline, now, session, 11, player, now, true), "启动检测接受同路径、同会话的新建窗口", results);
            Check(!BootstrapProcesses.Matches(player, baseline, now, session, 10, player, now, true) && !BootstrapProcesses.Matches(player, baseline, now, session, 11, player, now.AddMinutes(-1), true), "已有 PID 与历史游戏窗口不被误报为启动成功", results);
            Check(!BootstrapProcesses.Matches(player, baseline, now, session + 1, 11, player, now, true) && !BootstrapProcesses.Matches(player, baseline, now, session, 11, "C:\\Other\\RobloxPlayerBeta.exe", now, true) && !BootstrapProcesses.Matches(player, baseline, now, session, 11, player, now, false), "其他登录会话、其他版本及无窗口进程不能完成启动页", results);
            string app = Path.Combine(fixture, "App with spaces.exe");
            string options = Path.Combine(fixture, "associated-apps");
            PreferencesStore.Save(new LauncherPreferences { AssociatedAppPaths = new[] { app } }, options);
            var savedApps = PreferencesStore.Load(options).AssociatedAppPaths;
            var appPlan = AssociatedApps.StartInfo(savedApps[0]);
            Check(savedApps.Length == 1 && appPlan.FileName == app && appPlan.WorkingDirectory == fixture &&
                !appPlan.UseShellExecute && appPlan.Arguments.Length == 0, "关联软件保存完整路径，并直接从程序目录启动", results);
            bool badApp = false;
            try { AssociatedApps.Validate(new[] { "relative.exe" }); } catch (ArgumentException) { badApp = true; }
            bool duplicateApp = false;
            try { AssociatedApps.Validate(new[] { app, app.ToUpperInvariant() }); } catch (InvalidDataException) { duplicateApp = true; }
            Check(badApp && duplicateApp, "关联软件拒绝相对路径和重复项", results);

            string root = @"Software\RainStrap.ProtocolChecks." + Guid.NewGuid().ToString("N");
            string backup = Path.Combine(fixture, "protocol", "association.json");
            string executable = AppPaths.LauncherExecutable;
            try {
                foreach (string scheme in new[] { "roblox", "roblox-player" }) {
                    using (var key = Registry.CurrentUser.CreateSubKey(root + "\\" + scheme)) { key.SetValue("", new[] { "old", "description" }, RegistryValueKind.MultiString); key.SetValue("URL Protocol", "", RegistryValueKind.String); key.SetValue("Unrelated", "keep"); }
                    using (var key = Registry.CurrentUser.CreateSubKey(root + "\\" + scheme + @"\DefaultIcon")) key.SetValue("", new byte[] { 1, 3, 5 }, RegistryValueKind.Binary);
                    using (var key = Registry.CurrentUser.CreateSubKey(root + "\\" + scheme + @"\shell\open\command")) key.SetValue("", @"%LOCALAPPDATA%\Previous.exe ""%1""", RegistryValueKind.ExpandString);
                }
                LaunchProtocol.Register(root, backup, executable);
                Check(LaunchProtocol.IsRegistered(root, executable) && File.Exists(backup), "隔离注册表：两种协议完成接管并先写入原关联备份", results);
                string first = File.ReadAllText(backup, Encoding.UTF8); LaunchProtocol.Register(root, backup, executable);
                Check(File.ReadAllText(backup, Encoding.UTF8) == first, "重复接管不会将原启动器备份覆盖为 Rain Strap 自身", results);
                LaunchProtocol.Restore(root, backup);
                using (var key = Registry.CurrentUser.OpenSubKey(root + @"\roblox")) Check(key.GetValueKind("") == RegistryValueKind.MultiString && ((string[])key.GetValue(""))[0] == "old" && (string)key.GetValue("Unrelated") == "keep", "恢复原值类型并保留未管理的注册表值", results);
                using (var key = Registry.CurrentUser.OpenSubKey(root + @"\roblox\DefaultIcon")) Check(key.GetValueKind("") == RegistryValueKind.Binary && ((byte[])key.GetValue(""))[2] == 5, "二进制图标值经过 JSON 备份后正确恢复", results);
                using (var key = Registry.CurrentUser.OpenSubKey(root + @"\roblox\shell\open\command")) Check(key.GetValueKind("") == RegistryValueKind.ExpandString, "恢复启动命令的环境变量字符串类型", results);
                LaunchProtocol.Register(root, backup, executable);
                using (var key = Registry.CurrentUser.CreateSubKey(root + @"\roblox\shell\open\command")) key.SetValue("", "OtherLauncher.exe");
                LaunchProtocol.Restore(root, backup);
                using (var key = Registry.CurrentUser.OpenSubKey(root + @"\roblox\shell\open\command")) Check((string)key.GetValue("") == "OtherLauncher.exe", "恢复时不覆盖其他程序后来接管的协议", results);
                File.WriteAllText(backup, first.Replace("\"Kind\":\"MultiString\"", "\"Kind\":\"InvalidType\""));
                bool invalidType = false; try { LaunchProtocol.Restore(root, backup); } catch (InvalidDataException) { invalidType = true; }
                Check(invalidType, "恢复前校验所有备份值类型，无效类型不能造成部分恢复", results);
                File.WriteAllText(backup, "{\"Executable\":\"C:\\\\RainStrap.exe\",\"Values\":[]}");
                bool rejected = false; try { LaunchProtocol.Register(root, backup, executable); } catch (InvalidDataException) { rejected = true; }
                Check(rejected, "备份损坏时拒绝修改协议关联", results);
            }
            finally {
                // Only the GUID test subtree created above is removed; never real Classes keys.
                if (root.StartsWith(@"Software\RainStrap.ProtocolChecks.", StringComparison.Ordinal)) Registry.CurrentUser.DeleteSubKeyTree(root, false);
            }
        }
        private static void Check(bool condition, string message, List<string> results)
        { if (!condition) throw new InvalidOperationException(message); results.Add("PASS " + message); }
    }

    internal static partial class UiSmoke
    {
        private static void CheckAssociatedAppsUi(RainStrapWindow window, string output, List<string> results)
        {
            var section = RequireElement<Expander>(window, "AssociatedAppsSection");
            var list = RequireElement<ListBox>(window, "AssociatedAppsList");
            var remove = RequireElement<Button>(window, "RemoveAssociatedApps");
            if (!section.IsVisible || section.IsExpanded || remove.IsEnabled)
                throw new InvalidOperationException("Linked apps must start collapsed with no removable selection.");
            var original = PreferencesStore.Load().AssociatedAppPaths;
            string language = L10n.Current;
            try {
                section.IsExpanded = true;
                var apps = new[] { Path.Combine(output, "Test software.exe"), Path.Combine(output, "另一个测试软件.exe") };
                window.SaveAssociatedApps(apps);
                section.BringIntoView(); Refresh(window);
                L10n.SetLanguage("en-US"); Refresh(window);
                if ((string)section.Header != "Launch linked apps" || list.Items.Count != 2 || !list.IsVisible)
                    throw new InvalidOperationException("Linked apps list or English label is missing.");
                L10n.SetLanguage(language); Refresh(window);
                SavePreview(window, Path.Combine(output, "preview-associated-apps.png"));
                list.SelectedIndex = 0;
                if (!remove.IsEnabled) throw new InvalidOperationException("Selecting a linked app must enable removal.");
                remove.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (list.Items.Count != 1 || PreferencesStore.Load().AssociatedAppPaths.Length != 1 ||
                    PreferencesStore.Load().AssociatedAppPaths[0] != apps[1])
                    throw new InvalidOperationException("Selected linked app removal was not persisted.");
                results.Add("PASS Linked apps is accessible from Home with localized controls, persistent selection and removal");
            }
            finally { window.SaveAssociatedApps(original); L10n.SetLanguage(language); section.IsExpanded = false; }
        }

        private static void CheckBootstrapUi(RainStrapWindow main, string output, List<string> results)
        {
            RequireElement<System.Windows.Controls.Button>(main, "RegisterLaunchProtocols");
            RequireElement<System.Windows.Controls.Button>(main, "RestoreLaunchProtocols");
            results.Add("PASS Client settings exposes protocol take-over and original-association restore actions (not invoked)");
            var before = PreferencesStore.Load();
            try {
                var serializer = new System.Web.Script.Serialization.JavaScriptSerializer(); var customized = serializer.Deserialize<LauncherPreferences>(serializer.Serialize(before)); customized.AppearanceTheme = "Custom"; customized.Appearance.OverrideSurfaces = true;
                customized.Appearance.PrimaryButtonColor = "#7347A8"; customized.Appearance.PrimaryButtonOpacity = 69; customized.Appearance.ButtonColor = "#CEE9DE"; customized.Appearance.ButtonOpacity = 81;
                PreferencesStore.Save(customized);
                var custom = new BootstrapWindow(new BootstrapRequest { AppOnly = true }, true);
                try {
                    var primary = ((System.Windows.Media.SolidColorBrush)custom.Resources["PanelPrimary"]).Color;
                    var secondary = ((System.Windows.Media.SolidColorBrush)custom.Resources["PanelButton"]).Color;
                    if (primary.R != 115 || primary.A != (byte)Math.Round(69 * 2.55) || secondary.R != 206 || secondary.A != (byte)Math.Round(81 * 2.55)) throw new InvalidOperationException("Bootstrap failed to use saved primary/secondary colors.");
                } finally { custom.Close(); }
                results.Add("PASS Independent Roblox bootstrap uses persisted primary and secondary button colors and alpha");
            } finally { PreferencesStore.Save(before); }
            var window = new BootstrapWindow(new BootstrapRequest { AppOnly = true }, true) { WindowStartupLocation = System.Windows.WindowStartupLocation.Manual, Left = -30000, Top = -30000, ShowActivated = false };
            try {
                window.Show(); Refresh(window);
                if (window.Width != 490 || window.Height != 326 || window.Icon == null || window.Dispatched || !window.Progress.IsIndeterminate) throw new InvalidOperationException("Bootstrap initial state invalid.");
                EnsureWithin(window.Cancel, (System.Windows.FrameworkElement)window.Content); EnsureWithin(window.Detail, (System.Windows.FrameworkElement)window.Content);
                SavePreview(window, Path.Combine(output, "preview-bootstrap.png"));
                results.Add("PASS Independent rounded startup page displays cloud-rain icon, real-stage text, progress and cancel without starting a game");
                window.ShowConfirmation(); Refresh(window);
                if (window.Continue.Visibility != System.Windows.Visibility.Visible || window.Progress.Visibility != System.Windows.Visibility.Collapsed) throw new InvalidOperationException("Existing-game confirmation state invalid.");
                EnsureWithin(window.Continue, (System.Windows.FrameworkElement)window.Content);
                SavePreview(window, Path.Combine(output, "preview-bootstrap-confirm.png"));
                results.Add("PASS Existing-game confirmation offers Continue and Cancel and fits inside the startup page");
                window.ShowDispatched(); Refresh(window);
                if ((string)window.Cancel.Content != "停止等待" || !window.Dispatched || window.Continue.Visibility != System.Windows.Visibility.Collapsed) throw new InvalidOperationException("Dispatched cancellation state invalid.");
                window.ShowFailure("暂未检测到新的游戏窗口。请检查客户端版本或网络后重试。"); Refresh(window);
                if ((string)window.Cancel.Content != "关闭" || window.Progress.Visibility != System.Windows.Visibility.Collapsed) throw new InvalidOperationException("Failure must not display success progress.");
                results.Add("PASS After dispatch cancellation becomes Stop waiting; failures hide progress and never report success");
            }
            finally { window.Close(); }
        }
    }
}
