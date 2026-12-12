using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace RainStrap
{
    internal static class BrowserChecks
    {
        internal static void Run(string fixture, List<string> results)
        {
            var edge = new InstalledBrowser("edge", "Microsoft Edge", @"C:\Browser Test\Edge\msedge.exe");
            var firefox = new InstalledBrowser("firefox", "Mozilla Firefox", @"C:\Browser Test\Firefox\firefox.exe");
            var chrome = new InstalledBrowser("chrome", "Google Chrome", @"C:\Browser Test\Chrome\chrome.exe");
            var installed = new[] { edge, chrome, firefox };
            Check(InstalledBrowsers.Resolve("firefox", installed, false) == firefox && InstalledBrowsers.Resolve("chrome", installed, true) == chrome, "Browser selection is respected for account pages and compatible recovery", results);
            Check(InstalledBrowsers.Resolve("firefox", installed, true) == edge && InstalledBrowsers.Resolve("auto", installed, false) == edge && InstalledBrowsers.Resolve("brave", installed, false) == edge, "Automatic, uninstalled and Firefox recovery choices fall back to a detected compatible browser", results);
            Check(InstalledBrowsers.Resolve("auto", new InstalledBrowser[0], false) == null && InstalledBrowsers.Resolve("firefox", new[] { firefox }, true) == null, "Missing browsers and Firefox-only recovery return no unsupported launch plan", results);
            string registryCommand = "\"C:\\Browser Test\\Chrome\\chrome.exe\" -- \"%1\"";
            Check(InstalledBrowsers.ExecutablePath(registryCommand) == chrome.Executable && InstalledBrowsers.ExecutablePath(@"C:\Browser Test\Chrome\chrome.exe -- %1") == chrome.Executable && InstalledBrowsers.ExecutablePath("chrome.exe %1") == null && InstalledBrowsers.ExecutablePath("powershell -Command test") == null, "Browser registry parsing extracts only an absolute executable and discards registered command arguments", results);
            var account = new AccountProfile { Id = Guid.NewGuid().ToString("N"), Name = "Browser fixture" };
            var edgePlan = AccountBrowser.BuildStartInfo(account, "123456", edge);
            var chromePlan = AccountBrowser.BuildStartInfo(account, "123456", chrome);
            var firefoxPlan = AccountBrowser.BuildStartInfo(account, "123456", firefox);
            var loginPlan = AccountBrowser.BuildStartInfo(account, "https://www.roblox.com/login", edge);
            var recoveryPlan = AccountBrowser.BuildStartInfo(account, "https://www.roblox.com/home", edge, true);
            var chromiumArgs = LaunchArguments(chromePlan);
            var firefoxArgs = LaunchArguments(firefoxPlan);
            Check(!edgePlan.UseShellExecute && !chromePlan.UseShellExecute && !firefoxPlan.UseShellExecute && chromePlan.FileName == chrome.Executable && firefoxPlan.FileName == firefox.Executable, "Browser plans launch the selected executable directly without a shell", results);
            Check(chromiumArgs.Contains("--user-data-dir=" + AccountBrowser.ProfileDirectory(account, chrome)) && chromiumArgs.Contains("--disable-extensions") && chromiumArgs.Last() == "https://www.roblox.com/games/123456", "Manual Chromium game launch keeps isolated profiles and disabled extensions", results);
            var loginArgs = LaunchArguments(loginPlan);
            Check(loginArgs.Last() == "https://www.roblox.com/login" && !new[] { loginPlan, edgePlan, chromePlan }.Any(plan => plan.Arguments.Contains("--remote-debugging")), "Manual login and game pages use regular Chromium windows without remote debugging", results);
            var recoveryArgs = LaunchArguments(recoveryPlan);
            string edgeProfile = "--user-data-dir=" + AccountBrowser.ProfileDirectory(account, edge);
            Check(loginArgs.Contains(edgeProfile) && recoveryArgs.Contains(edgeProfile) &&
                recoveryArgs.Contains("--remote-debugging-port=0") && recoveryArgs.Contains("--remote-debugging-address=127.0.0.1") &&
                recoveryArgs.Last() == "https://www.roblox.com/home", "Recovery uses its loopback debugging endpoint with the same isolated profile as manual login", results);
            Check(firefoxArgs.Contains("-no-remote") && firefoxArgs.Contains(AccountBrowser.ProfileDirectory(account, firefox)) && !firefoxPlan.Arguments.Contains("remote-debugging") && firefoxArgs.Last() == "https://www.roblox.com/games/123456", "Firefox launch uses its native isolated profile arguments without Chromium switches", results);
            Check(AccountBrowser.UsesFirefoxProfile(firefoxPlan.Arguments, AccountBrowser.ProfileDirectory(account, firefox)) && !AccountBrowser.UsesFirefoxProfile(firefoxPlan.Arguments, AccountBrowser.ProfileDirectory(account, chrome)) && !AccountBrowser.UsesFirefoxProfile(null, AccountBrowser.ProfileDirectory(account, firefox)), "Firefox profile-lock detection matches only the same isolated account profile", results);
            Check(AccountBrowser.ProfileDirectory(account, edge) == AppPaths.ProfileDirectory(account.Id) && AccountBrowser.ProfileDirectory(account, chrome) != AccountBrowser.ProfileDirectory(account, edge) && AccountBrowser.ProfileDirectory(account, firefox) != AccountBrowser.ProfileDirectory(account, chrome), "Legacy Edge profiles are retained and other browser profiles stay separate", results);
            string folder = Path.Combine(fixture, "browser-preferences");
            Directory.CreateDirectory(folder); File.WriteAllText(Path.Combine(folder, "preferences.json"), "{\"GameInput\":\"123\"}");
            var preferences = PreferencesStore.Load(folder);
            Check(preferences.BrowserChoice == "auto" && preferences.GameInput == "123", "Legacy preferences acquire automatic browser selection without losing the target game", results);
            preferences.BrowserChoice = "firefox"; PreferencesStore.Save(preferences, folder);
            Check(PreferencesStore.Load(folder).BrowserChoice == "firefox", "Browser choice survives preference save and reload", results);
            preferences.BrowserChoice = "../unexpected"; bool rejected = false;
            try { PreferencesStore.Validate(preferences); } catch (InvalidDataException) { rejected = true; }
            Check(rejected && !Directory.Exists(AccountBrowser.ProfileDirectory(account, firefox)), "Invalid browser identifiers are rejected and launch planning creates no profile or process", results);
            string legacy = AppPaths.ProfileDirectory(account.Id); Directory.CreateDirectory(legacy);
            File.WriteAllText(Path.Combine(legacy, "rainstrap-browser.txt"), "chrome");
            Check(AccountBrowser.ProfileDirectory(account, chrome) == legacy && AccountBrowser.ProfileDirectory(account, edge) != legacy, "Recorded legacy Chrome profiles retain their login directory without sharing it with Edge", results);
            var actual = InstalledBrowsers.Detect();
            Check(actual.Select(browser => browser.Id).Distinct().Count() == actual.Count && actual.All(browser => File.Exists(browser.Executable)), "Installed browser detection deduplicates executable paths and excludes missing installations", results);
            results.Add("INFO Detected browsers: " + String.Join(", ", actual.Select(browser => browser.Name)));
        }

        private static string[] LaunchArguments(ProcessStartInfo plan)
        { return RobloxProcessIdentity.Arguments(WindowsArguments.QuoteArgument(plan.FileName) + " " + plan.Arguments); }

        private static void Check(bool condition, string text, List<string> results)
        { if (!condition) throw new InvalidOperationException(text); results.Add("PASS " + text); }
    }

    internal static partial class UiSmoke
    {
        private static void CheckBrowserUi(RainStrapWindow window, string output, List<string> results)
        {
            var section = RequireElement<Expander>(window, "BrowserSelectionSection");
            var selector = RequireElement<ComboBox>(window, "BrowserChoice");
            var game = RequireElement<TextBox>(window, "ExperienceSearchInput");
            var status = RequireElement<TextBlock>(window, "BrowserSelectionStatus");
            if (section.IsExpanded || selector.IsVisible || !section.IsVisible || section.TranslatePoint(new Point(), window).Y <= RequireElement<FrameworkElement>(window, "ResolutionSection").TranslatePoint(new Point(), window).Y) throw new InvalidOperationException("Browser section must start collapsed below resolution.");
            section.IsExpanded = true; Refresh(window);
            if (!selector.IsVisible || selector.ActualHeight < 36 || selector.ActualWidth < 200 || selector.Items.Count != InstalledBrowsers.Detect().Count + 1) throw new InvalidOperationException("Browser chooser does not display all detected installations.");
            string original = (string)((ComboBoxItem)selector.SelectedItem).Tag;
            string draft = game.Text; game.Text = "Browser UI unsaved target";
            try {
                if (selector.Items.Count > 1) {
                    var option = (ComboBoxItem)selector.Items[1]; selector.SelectedItem = option; Refresh(window);
                    if (PreferencesStore.Load().BrowserChoice != (string)option.Tag || game.Text != "Browser UI unsaved target") throw new InvalidOperationException("Immediate browser saving lost selection or changed the game draft.");
                }
                RequireElement<Button>(window, "RefreshBrowsers").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window);
                SavePreview(window, Path.Combine(output, "preview-browser-selection.png"));
                string language = L10n.Current;
                try { L10n.SetLanguage("en-US"); Refresh(window); CheckEnglishText(window, "browser selection"); SavePreview(window, Path.Combine(output, "preview-browser-selection-english.png")); }
                finally { L10n.SetLanguage(language); }
                Arrange(window, 880, 620); Refresh(window);
                EnsureWithin(selector, (FrameworkElement)window.Content);
                if (status.ActualHeight < 12 || selector.ActualWidth < 200) throw new InvalidOperationException("Browser selection is clipped at minimum window size.");
                results.Add("PASS Collapsible browser selection sits below resolution, detects installed browsers and fits minimum window size");
                results.Add("PASS Browser changes persist immediately, preserve unsaved target input, refresh installations and translate to English");
            }
            finally {
                selector.SelectedItem = selector.Items.Cast<ComboBoxItem>().First(item => (string)item.Tag == original); game.Text = draft;
                section.IsExpanded = false; Arrange(window, 960, 720); Refresh(window);
            }
        }
    }
}
