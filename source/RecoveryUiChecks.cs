using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace RainStrap
{
    internal static partial class UiSmoke
    {
        private static void CheckRecoveryUi(RainStrapWindow window, string output, List<string> results)
        {
            const string invite = "https://www.roblox.com/share?code=00000000000000000000000000000000&type=Server";
            var account = AccountProfilesStore.Add("演示账号");
            try {
                window.SelectSettingsPage("launch"); Refresh(window);
                if (RequireElement<Expander>(window, "AccountRecoverySettings").IsVisible)
                    throw new InvalidOperationException("Recovery is still visible on the home page.");
                window.OpenMultiPage(); Refresh(window);
                var picker = RequireElement<Expander>(window, "AccountRecoverySettings");
                var start = RequireElement<Button>(window, "StartCrashRecovery");
                if (!picker.IsVisible || start.IsEnabled || picker.IsExpanded)
                    throw new InvalidOperationException("Multi-account recovery should start collapsed and unarmed.");
                using (var request = new CancellationTokenSource()) {
                    var dialog = window.BuildAccountDialog(account, request);
                    dialog.WindowStartupLocation = WindowStartupLocation.Manual;
                    dialog.Left = -30000; dialog.Top = -30000;
                    dialog.ShowActivated = false;
                    try {
                        dialog.Show(); Refresh(dialog);
                        var enable = RequireElement<CheckBox>(dialog, "EditAccountRestart");
                        var link = RequireElement<TextBox>(dialog, "EditAccountPrivateLink");
                        var save = RequireElement<Button>(dialog, "SaveAccountSettings");
                        if (enable.IsChecked == true || link.IsVisible) throw new InvalidOperationException("New profiles should start with recovery off.");
                        enable.IsChecked = true;
                        link.Text = "https://www.roblox.com/private-server/configure/123";
                        save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(dialog);
                        if (!dialog.IsVisible || PreferencesStore.Load().Recovery.ServerFor(account.Id).Length != 0)
                            throw new InvalidOperationException("A private server configuration page was accepted as an invite.");
                        link.Text = invite; Refresh(dialog);
                        if (!link.IsVisible || link.ActualHeight < 40 || link.ActualWidth < 250 || link.GetRectFromCharacterIndex(0).Height < 12)
                            throw new InvalidOperationException("The account private server input is clipped.");
                        SavePreview(dialog, Path.Combine(output, "preview-account-recovery.png"));
                        save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window);
                        if (PreferencesStore.Load().Recovery.ServerFor(account.Id) != invite || !start.IsEnabled)
                            throw new InvalidOperationException("Saving account settings did not arm its recovery rule.");
                    }
                    finally { if (dialog.IsVisible) dialog.Close(); }
                }
                picker.IsExpanded = true;
                start.BringIntoView(); Refresh(window);
                SavePreview(window, Path.Combine(output, "preview-crash-recovery.png"));
                var advanced = RequireElement<Expander>(window, "RecoveryAdvanced");
                advanced.IsExpanded = true; Refresh(window);
                if (!RequireElement<ComboBox>(window, "RecoveryDelay").IsVisible || !RequireElement<ComboBox>(window, "RecoveryAttempts").IsVisible)
                    throw new InvalidOperationException("Recovery delay and attempts controls are missing.");
                advanced.IsExpanded = false;
                window.CreateRecoveryMonitor(new[] { account });
                using (var machine = new RecoveryMachine(account, 100, 10, 3, true)) {
                    machine.Step(DateTime.UtcNow, new List<MemoryClient>(), new Dictionary<string, long>(), client => null);
                    machine.LaunchCompleted(DateTime.UtcNow, true);
                    window.UpdateRecoveryMonitor(new[] { machine }); Refresh(window);
                    if (RequireElement<TextBlock>(window, "CrashRecoveryStatus").Text.Contains("已绑定 1"))
                        throw new InvalidOperationException("A pending request is reported as a bound process.");
                }
                window.CreateRecoveryMonitor(new AccountProfile[0]); picker.IsExpanded = false;
                results.Add("PASS Account settings validate and save an individual private server link, and multi-account recovery can start without the old home section.");
            }
            finally {
                AccountProfileEditor.Update(new[] { account.Id }, "", true);
                var preferences = PreferencesStore.Load();
                preferences.Recovery.AccountServers.Remove(account.Id);
                PreferencesStore.Save(preferences);
            }
            window.SelectSettingsPage("features"); Refresh(window);
            if (!RequireElement<TextBox>(window, "ExperienceSearchInput").IsVisible ||
                FindNamedElement(window, "ScanBestServers") != null || FindNamedElement(window, "BestServerPlace") != null ||
                FindNamedElement(window, "AutoBestServer") != null || FindNamedElement(window, "PublicServerRegion") != null)
                throw new InvalidOperationException("The game catalog must be visible with server controls moved out of the page.");
            if (FindNamedElement(window, "GameRouteSection") != null)
                throw new InvalidOperationException("The removed Roblox game proxy is still present.");
            results.Add("PASS Connection settings retain public server selection after removing the game proxy.");
            window.SelectSettingsPage("launch"); Refresh(window);
        }

        private static void CheckFramerateUi(RainStrapWindow window, string output, List<string> results)
        {
            window.SelectSettingsPage("graphics"); Refresh(window);
            var cap = RequireElement<ComboBox>(window, "RobloxFpsCap");
            var renderQuality = RequireElement<ComboBox>(window, "RobloxRenderQuality");
            if (!cap.Items.Cast<ComboBoxItem>().Select(item => (int)item.Tag).SequenceEqual(RobloxFramerate.Caps) ||
                !cap.Items.Cast<ComboBoxItem>().Any(item => (int)item.Tag == RobloxFramerate.UnlimitedCap && Equals(item.Content, L10n.T("无上限"))) ||
                !Object.Equals(((ComboBoxItem)cap.SelectedItem).Tag, RobloxFramerate.DefaultCap) ||
                renderQuality.Items.Count != 3 || !RequireElement<Button>(window, "ReadRobloxFramerate").IsVisible)
                throw new InvalidOperationException("Roblox frame rate and graphics options are incorrect.");
            var card = RequireElement<FrameworkElement>(window, "RobloxFramerateSection");
            card.BringIntoView(); PumpDispatcher(150); Refresh(window);
            SavePreview(window, Path.Combine(output, "preview-framerate.png"));
            if (FindNamedElement(window, "RobloxFrameCaptureSection") != null ||
                FindNamedElement(window, "GraphicsSettingsPageSection4") != null)
                throw new InvalidOperationException("Graphics retains the retired FPS benchmark or its shortcut.");

            string fixture = Path.Combine(output, "fps-settings-" + Guid.NewGuid().ToString("N") + ".xml");
            const string oldSettings = "<roblox><Item class='UserGameSettings'><Properties><int name='FramerateCap'>2147483647</int><bool name='Other'>true</bool></Properties></Item></roblox>";
            File.WriteAllText(fixture, oldSettings);
            if (RobloxFramerate.SuggestedCap(RobloxFramerate.Read(fixture)) != RobloxFramerate.UnlimitedCap ||
                RobloxFramerate.SuggestedCap(360) != 240)
                throw new InvalidOperationException("The stored unlimited value must map to its own option, while unsupported finite caps map to finite choices.");
            RobloxFramerate.Apply(fixture, 144, RobloxFramerate.GraphicsMode.Lowest, () => false);
            string updated = File.ReadAllText(fixture);
            if (RobloxFramerate.Read(fixture) != 144 || !updated.Contains(">true<") ||
                !updated.Contains("<token name=\"SavedQualityLevel\">1</token>") ||
                !updated.Contains("<int name=\"GraphicsQualityLevel\">1</int>") ||
                !Directory.GetFiles(output, Path.GetFileName(fixture) + ".rainstrap-backup-*").Any(path => File.ReadAllText(path) == oldSettings))
                throw new InvalidOperationException("The FPS writer failed to apply both settings or preserve the original.");
            bool refused = false;
            try { RobloxFramerate.Apply(fixture, 60, RobloxFramerate.GraphicsMode.Keep, () => true); }
            catch (InvalidOperationException) { refused = true; }
            if (!refused || File.ReadAllText(fixture) != updated)
                throw new InvalidOperationException("The FPS writer overwrote settings while the client was running.");
            refused = false;
            try { RobloxFramerate.Apply(fixture, 360, RobloxFramerate.GraphicsMode.Keep, () => false); }
            catch (ArgumentOutOfRangeException) { refused = true; }
            if (!refused || File.ReadAllText(fixture) != updated)
                throw new InvalidOperationException("The FPS writer accepted a cap outside the Roblox menu.");
            RobloxFramerate.Apply(fixture, RobloxFramerate.UnlimitedCap, RobloxFramerate.GraphicsMode.Keep, () => false);
            if (RobloxFramerate.Read(fixture) != RobloxFramerate.UnlimitedCap ||
                File.ReadAllText(fixture) != updated.Replace("<int name=\"FramerateCap\">144</int>", "<int name=\"FramerateCap\">2147483647</int>"))
                throw new InvalidOperationException("Unlimited FPS did not round trip independently of the other game settings.");
            RobloxFramerate.Apply(fixture, RobloxFramerate.DefaultCap, RobloxFramerate.GraphicsMode.Automatic, () => false);
            if (RobloxFramerate.Read(fixture) != RobloxFramerate.DefaultCap ||
                !File.ReadAllText(fixture).Contains("<token name=\"SavedQualityLevel\">0</token>"))
                throw new InvalidOperationException("Default FPS or automatic graphics did not round trip.");
            File.WriteAllText(fixture, oldSettings.Replace("<int name='FramerateCap'>2147483647</int>", ""));
            RobloxFramerate.Apply(fixture, 240, RobloxFramerate.GraphicsMode.Keep, () => false);
            if (RobloxFramerate.Read(fixture) != 240 || File.ReadAllText(fixture).Contains("SavedQualityLevel"))
                throw new InvalidOperationException("Adding the missing FPS field changed graphics settings.");
            results.Add("PASS Unlimited and finite FPS caps, legacy migration, missing cap field, minimum/auto quality, atomic backup and running-client protection.");

            var display = DisplayMode.Current();
            var available = DisplayMode.Available(display);
            var presets = RequireElement<ComboBox>(window, "ResolutionMode");
            if (available.Length == 0 || presets.Items.Count == 0 ||
                presets.Items.Cast<DisplayMode>().Any(mode => mode.Refresh != available.Max(item => item.Refresh)) ||
                !presets.Items.Cast<DisplayMode>().Any(mode => mode.CanApply()) || !DisplayMode.Same(display, DisplayMode.Current()))
                throw new InvalidOperationException("Windows display mode validation failed or changed the active desktop.");
            window.SelectSettingsPage("launch"); Refresh(window);
            var custom = RequireElement<CheckBox>(window, "ResolutionCustom");
            var width = RequireElement<TextBox>(window, "ResolutionWidth");
            var height = RequireElement<TextBox>(window, "ResolutionHeight");
            var refresh = RequireElement<TextBox>(window, "ResolutionRefresh");
            var test = RequireElement<Button>(window, "TestResolution");
            var initial = new[] { width.Text, height.Text, refresh.Text };
            try {
                custom.IsChecked = true; Refresh(window);
                if (presets.IsEnabled || !width.IsVisible) throw new InvalidOperationException("Custom mode should show inputs and disable presets.");
                width.Text = "800"; height.Text = "600"; refresh.Text = "10";
                if (!test.IsEnabled) throw new InvalidOperationException("The minimum custom resolution should be accepted for driver validation.");
                width.Text = "799";
                if (test.IsEnabled) throw new InvalidOperationException("Custom width below 800 was accepted.");
                width.Text = "800"; height.Text = "599";
                if (test.IsEnabled) throw new InvalidOperationException("Custom height below 600 was accepted.");
                height.Text = "600"; refresh.Text = "9";
                if (test.IsEnabled) throw new InvalidOperationException("Refresh below 10 Hz was accepted.");
                refresh.Text = "60.5";
                if (test.IsEnabled) throw new InvalidOperationException("Fractional custom refresh was accepted.");
                refresh.Text = "10";
                var saved = new LauncherPreferences();
                typeof(RainStrapWindow).GetMethod("ReadResolutionPreference", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .Invoke(window, new object[] { saved });
                if (saved.RobloxDisplayMode != "800x600@10" || !saved.RobloxCustomResolution)
                    throw new InvalidOperationException("The custom resolution preference was not saved correctly.");
                custom.IsChecked = false;
                saved.RobloxCustomResolution = false;
                typeof(RainStrapWindow).GetMethod("LoadResolutionPreference", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .Invoke(window, new object[] { saved });
                if (custom.IsChecked != true || width.Text != "800" || height.Text != "600" || refresh.Text != "10")
                    throw new InvalidOperationException("An existing mode outside the preset list did not restore as custom.");
                SavePreview(window, Path.Combine(output, "preview-resolution-custom.png"));
            }
            finally {
                custom.IsChecked = false;
                width.Text = initial[0]; height.Text = initial[1]; refresh.Text = initial[2];
            }
            results.Add("PASS Resolution presets use only maximum driver refresh; custom inputs enforce 800 x 600 at 10 Hz and restore legacy preferences");
        }
    }
}
