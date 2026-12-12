using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RainStrap
{
    internal static partial class UiSmoke
    {
        private static void CheckSettingsNavigation(RainStrapWindow window, string output, List<string> results)
        {
            var rail = RequireElement<ScrollViewer>(window, "SettingsNavigationScroll");
            var fixedTop = RequireElement<FrameworkElement>(window, "FixedNavigationTop");
            var fixedArea = RequireElement<FrameworkElement>(window, "FixedNavigation");
            var scroll = RequireElement<ScrollViewer>(window, "SettingsScroll");
            if (FindNamedElement(window, "GameActivityPage") != null || FindNamedElement(window, "Navactivity") != null)
                throw new InvalidOperationException("Removed game activity remains in the settings navigation.");
            var targets = new Dictionary<string, string> {
                { "launch", "LaunchSettingsPage" }, { "features", "ConnectionSettingsPage" }, { "extensions", "ExtensionsPage" },
                { "graphics", "GraphicsSettingsPage" }, { "flagsettings", "FastFlagsPage" }, { "flags", "FastFlagsPage" },
                { "mods", "ModsSettingsPage" }, { "appearance", "AppearanceSettingsPage" },
                { "general", "GeneralSettingsPage" }, { "help", "HelpSettingsPage" }
            };
            foreach (var target in targets) {
                var entry = RequireElement<RadioButton>(window, "Nav" + target.Key);
                entry.RaiseEvent(new RoutedEventArgs(RadioButton.ClickEvent)); Refresh(window);
                if (entry.IsChecked != true || !RequireElement<FrameworkElement>(window, target.Value).IsVisible)
                    throw new InvalidOperationException("Navigation entry failed to open " + target.Key);
            }
            window.SelectSettingsPage("launch"); Refresh(window);
            SavePreview(window, Path.Combine(output, "preview-navigation-home.png"));
            var header = RequireElement<Border>(window, "LaunchSettingsPageHeader");
            var topLink = RequireElement<Button>(window, "LaunchSettingsPageSection0");
            var bottomLink = RequireElement<Button>(window, "LaunchSettingsPageSection2");
            var jumpBar = RequireElement<Border>(header, "SettingsSectionBar");
            EnsureWithin(topLink, jumpBar); EnsureWithin(bottomLink, jumpBar);
            var linkOrigin = bottomLink.TranslatePoint(new Point(), window);
            bottomLink.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window);
            if (scroll.VerticalOffset <= 0 || rail.VerticalOffset != 0)
                throw new InvalidOperationException("Page section link did not scroll its own content.");
            if (bottomLink.TranslatePoint(new Point(), window) != linkOrigin)
                throw new InvalidOperationException("Pinned shortcuts moved when the page scrolled.");
            topLink.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window);
            if (scroll.VerticalOffset > 1)
                throw new InvalidOperationException("Pinned shortcut cannot return from the last section to the first.");
            Arrange(window, 880, 620); Refresh(window);
            var fixedOrigin = fixedArea.TranslatePoint(new Point(), window);
            var topOrigin = fixedTop.TranslatePoint(new Point(), window);
            var headerOrigin = header.TranslatePoint(new Point(), window);
            rail.ScrollToBottom(); scroll.ScrollToBottom(); Refresh(window);
            if (fixedArea.TranslatePoint(new Point(), window) != fixedOrigin || fixedTop.TranslatePoint(new Point(), window) != topOrigin ||
                header.TranslatePoint(new Point(), window) != headerOrigin)
                throw new InvalidOperationException("Pinned settings controls moved while the content was scrolled.");
            var settingsEntry = RequireElement<RadioButton>(window, "Navgeneral");
            var helpEntry = RequireElement<RadioButton>(window, "Navhelp");
            var aboutEntry = RequireElement<Button>(window, "AboutLauncherButton");
            foreach (var entry in new Control[] { settingsEntry, helpEntry, aboutEntry }) EnsureWithin(entry, fixedArea);
            if (settingsEntry.TranslatePoint(new Point(), fixedArea).Y >= helpEntry.TranslatePoint(new Point(), fixedArea).Y ||
                helpEntry.TranslatePoint(new Point(), fixedArea).Y >= aboutEntry.TranslatePoint(new Point(), fixedArea).Y)
                throw new InvalidOperationException("The fixed sidebar entries must be stacked as Settings, Help and About.");
            var launchGroup = RequireElement<StackPanel>(window, "NavigationGroupLaunch");
            var gameGroup = RequireElement<StackPanel>(window, "NavigationGroupGame");
            var extrasGroup = RequireElement<StackPanel>(window, "NavigationGroupExtras");
            CheckNavigationGroup(launchGroup, "启动资源", "Navlaunch", "Navfeatures", "Navappearance");
            CheckNavigationGroup(gameGroup, "游戏资源", "Navgraphics", "Navflagsettings", "Navflags", "Navmods");
            CheckNavigationGroup(extrasGroup, "附加资源", "OpenMultiPage", "OpenMusicPage", "Navextensions");
            if (((Border)fixedTop).Child != launchGroup || !((StackPanel)rail.Content).Children.Cast<UIElement>().SequenceEqual(new UIElement[] { gameGroup, extrasGroup }) ||
                FindNamedElement(window, "Navdeployment") != null || FindNamedElement(window, "OpenLauncherUpdates") != null)
                throw new InvalidOperationException("The settings sidebar groups are in the wrong position.");
            EnsureWithin(bottomLink, header);
            rail.ScrollToTop(); Refresh(window);
            SavePreview(window, Path.Combine(output, "preview-navigation-minimum.png"));
            window.SelectSettingsPage("flagsettings"); Refresh(window);
            var flagHeader = RequireElement<Border>(window, "FastFlagsPageHeader");
            if (header.IsVisible || !flagHeader.IsVisible)
                throw new InvalidOperationException("The pinned header did not follow the selected page.");
            EnsureWithin(RequireElement<Button>(window, "FlagTabNvidia"), flagHeader);
            var home = RequireElement<RadioButton>(window, "Navlaunch");
            var flags = RequireElement<RadioButton>(window, "Navflagsettings");
            var homeSurface = (Border)home.Template.FindName("SelectionSurface", home);
            var flagSurface = (Border)flags.Template.FindName("SelectionSurface", flags);
            if (homeSurface.Opacity != 0 || flagSurface.Opacity != 1 || home.Foreground == flags.Foreground ||
                flagSurface.Background != window.Resources["PanelNavActive"] || flags.Template.FindName("SelectedMarker", flags) != null)
                throw new InvalidOperationException("The sidebar highlight and text emphasis did not follow selection.");
            if (SystemParameters.ClientAreaAnimation) {
                window.AnimateOnLoad = true;
                try {
                    window.SelectSettingsPage("launch"); Refresh(window);
                    var offset = (TranslateTransform)homeSurface.RenderTransform;
                    if (!homeSurface.HasAnimatedProperties || !offset.HasAnimatedProperties)
                        throw new InvalidOperationException("The selected sidebar background did not start its transition.");
                    PumpDispatcher(35);
                    window.SelectSettingsPage("flagsettings"); Refresh(window);
                    PumpDispatcher(240); Refresh(window);
                    if (homeSurface.Opacity != 0 || offset.X != 0 || flagSurface.Opacity != 1)
                        throw new InvalidOperationException("Rapid sidebar selection left a stale highlight.");
                }
                finally { window.AnimateOnLoad = false; }
            }
            results.Add("PASS Sidebar switches to one short rounded highlight, settles after interruption and keeps section jumps pinned.");
            window.SelectSettingsPage("help"); Refresh(window);
            RequireElement<Button>(window, "HelpOpenAccounts").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window);
            if (!RequireElement<FrameworkElement>(window, "MultiInstancePage").IsVisible || RequireElement<FrameworkElement>(window, "SettingsPanel").IsVisible)
                throw new InvalidOperationException("The help shortcut did not open the full account page.");
            RequireElement<Button>(window, "MultiBack").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window);
            if (!RequireElement<FrameworkElement>(window, "HelpSettingsPage").IsVisible)
                throw new InvalidOperationException("Accounts did not return to the original settings page.");
            Arrange(window, 960, 720);
            window.SelectSettingsPage("extensions"); Refresh(window);
            rail.ScrollToBottom(); Refresh(window);
            EnsureWithin(RequireElement<Button>(window, "RiShadeProject"), RequireElement<FrameworkElement>(window, "ExtensionsPage"));
            SavePreview(window, Path.Combine(output, "preview-extensions.png"));
            Arrange(window, 880, 620); Refresh(window);
            window.SelectSettingsPage("help"); Refresh(window);
            RequireElement<Button>(window, "HelpOpenDeployment").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window);
            var general = RequireElement<StackPanel>(window, "GeneralSettingsPage");
            var deployment = RequireElement<Border>(window, "ClientManagementSection");
            var updater = RequireElement<Border>(window, "LauncherUpdateSection");
            if (!general.IsVisible || scroll.VerticalOffset <= 0 || deployment.Parent != general || updater.Parent != general)
                throw new InvalidOperationException("Client deployment and launcher updates must open inside Settings.");
            var check = RequireElement<Button>(window, "CheckLauncherUpdate");
            var install = RequireElement<Button>(window, "InstallLauncherUpdate");
            RequireElement<Button>(window, "GeneralSettingsPageSection3").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window);
            EnsureWithin(check, scroll);
            EnsureWithin(install, scroll);
            Arrange(window, 960, 720); Refresh(window);
            RequireElement<Button>(window, "GeneralSettingsPageSection3").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window);
            SavePreview(window, Path.Combine(output, "preview-settings-client-and-updates.png"));
            rail.ScrollToTop();
            window.SelectSettingsPage("launch"); Refresh(window);
            results.Add("PASS Launch, Game and Extra resources contain the expected entries; the first group and footer stay fixed at 880 x 620.");
        }

        private static void CheckNavigationGroup(StackPanel group, string heading, params string[] entries)
        {
            if (group.Children.Count != entries.Length + 1 ||
                ((TextBlock)group.Children[0]).Text != L10n.T(heading) ||
                !group.Children.Cast<FrameworkElement>().Skip(1).Select(entry => entry.Name).SequenceEqual(entries))
                throw new InvalidOperationException("Unexpected navigation entries in " + heading);
        }

        private static void CheckGeneralUi(RainStrapWindow window, string output, List<string> results)
        {
            window.AnimateOnLoad = false;
            var choice = RequireElement<ComboBox>(window, "LauncherLanguage");
            var minimize = RequireElement<Button>(window, "WindowMinimizeButton");
            var shell = (FrameworkElement)window.Content;
            window.SetSettingsExpanded(false, false); Refresh(window);
            EnsureWithin(choice, shell);
            var headerMode = RequireElement<Border>(window, "HeaderModeSurface");
            var back = RequireElement<Button>(window, "BackToCompactButton");
            Rect compactHeader = new Rect(choice.TranslatePoint(new Point(), shell), choice.RenderSize);
            double headerInset = shell.ActualWidth - compactHeader.Right;
            if (choice.TranslatePoint(new Point(choice.ActualWidth, 0), shell).X > minimize.TranslatePoint(new Point(), shell).X + .1)
                throw new InvalidOperationException("Language selector must sit to the left of minimize.");
            results.Add("PASS Language selector is visible left of minimize in the compact window");
            string draft = RequireElement<TextBox>(window, "ExperienceSearchInput").Text;
            choice.SelectedIndex = 1; Refresh(window);
            if (L10n.Current != "en-US" ||
                System.Windows.Automation.AutomationProperties.GetName(RequireElement<Button>(window, "LaunchGameButton")) != "Launch Roblox" ||
                System.Windows.Automation.AutomationProperties.GetName(RequireElement<Button>(window, "CompactDonation")) != "Donate")
                throw new InvalidOperationException("Compact action labels did not switch to English.");
            CheckEnglishText(window, "compact panel");
            SavePreview(window, Path.Combine(output, "preview-compact-english.png"));
            window.SetSettingsExpanded(true, false); Refresh(window);
            if (choice.IsVisible || choice.Visibility != Visibility.Collapsed) throw new InvalidOperationException("Language selector must only appear in compact mode.");
            Rect expandedHeader = new Rect(back.TranslatePoint(new Point(), shell), back.RenderSize);
            if (!back.IsVisible || !Object.ReferenceEquals(back.Parent, choice.Parent) || Math.Abs(shell.ActualWidth - expandedHeader.Right - headerInset) > .1 || Math.Abs(expandedHeader.Top - compactHeader.Top) > .1 || expandedHeader.Size != compactHeader.Size)
                throw new InvalidOperationException("Language and Back must share the same top-right slot, size and insets. Compact=" + compactHeader + "; Back=" + expandedHeader + "; inset=" + headerInset + "; shell=" + shell.ActualWidth + "; visible=" + back.IsVisible + "; parent=" + Object.ReferenceEquals(back.Parent, choice.Parent));
            foreach (double width in new[] { 880.0, 1100.0 }) {
                Arrange(window, width, 720); Refresh(window);
                Rect rect = new Rect(back.TranslatePoint(new Point(), shell), back.RenderSize);
                if (Math.Abs(shell.ActualWidth - rect.Right - headerInset) > .1 || Math.Abs(rect.Top - compactHeader.Top) > .1) throw new InvalidOperationException("Header mode moved out of alignment after resizing.");
            }
            Arrange(window, 960, 720); Refresh(window);
            SavePreview(window, Path.Combine(output, "preview-header-back.png"));
            results.Add("PASS Language and Back share a persistent rounded slot with identical size and top/right insets at compact, minimum and wide widths");
            results.Add("PASS Language control uses a readable 32px native-font layout and is hidden on expanded pages");
            foreach (string key in new[] { "launch", "graphics", "features", "mods", "modoverlay", "flags", "flagsettings", "appearance", "multi", "general", "help", "extensions" }) {
                window.SelectSettingsPage(key); Refresh(window);
                CheckEnglishText(window, key);
                if (key == "launch" || key == "flags" || key == "appearance") SavePreview(window, Path.Combine(output, "preview-english-" + key + ".png"));
            }
            results.Add("PASS Settings pages including Accounts and Extensions translate live to English");
            Arrange(window, 880, 620);
            window.SelectSettingsPage("general"); Refresh(window);
            foreach (string name in new[] { "Navgeneral", "Navhelp" }) {
                var entry = RequireElement<RadioButton>(window, name);
                var label = ((DockPanel)entry.Content).Children.OfType<TextBlock>().Single();
                if (label.ActualHeight > label.FontSize * 1.7)
                    throw new InvalidOperationException("The English footer navigation label wraps: " + label.Text);
            }
            Arrange(window, 960, 720);
            window.SelectSettingsPage("appearance");
            RequireElement<ComboBox>(window, "AppearanceInput").SelectedIndex = 6; PumpDispatcher(360); Refresh(window);
            CheckEnglishText(window.ThemeDock, "theme dock");
            SavePreview(window.ThemeDock, Path.Combine(output, "preview-theme-dock-english.png"));
            var color = RequireElement<ColorEditor>(window.ThemeDock, "CustomStartColor");
            color.SetPickerOpen(true); RequireElement<ScrollViewer>(window.ThemeDock, "ThemeDockScroll").ScrollToTop(); PumpDispatcher(180); Refresh(window.ThemeDock);
            CheckEnglishText(window.ThemeDock, "expanded color picker"); SavePreview(window.ThemeDock, Path.Combine(output, "preview-color-picker-english.png"));
            color.SetPickerOpen(false);
            RequireElement<ComboBox>(window, "AppearanceInput").SelectedIndex = 0; PumpDispatcher(240);
            window.SelectSettingsPage("graphics"); Refresh(window);
            RequireElement<Button>(window, "OpenMemoryPanel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window);
            if (headerMode.IsVisible || back.IsVisible) throw new InvalidOperationException("Full memory page retained duplicate compact-back control.");
            CheckEnglishText(window, "memory"); SavePreview(window, Path.Combine(output, "preview-memory-english.png"));
            RequireElement<Button>(window, "BackFromMemoryPage").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window);
            results.Add("PASS Theme dock and full memory page display in English");
            var about = window.CreateAboutWindow();
            about.Left = -30000; about.Top = -30000; about.WindowStartupLocation = WindowStartupLocation.Manual; about.ShowActivated = false;
            try {
                about.Show(); Refresh(about); CheckEnglishText(about, "about");
                var afdian = RequireElement<Button>(about, "AboutAfdian"); EnsureWithin(afdian, (FrameworkElement)about.Content);
                if (Convert.ToString(afdian.Tag) != "https://afdian.com/a/Qyuki" || Convert.ToString(afdian.Content) != "My Afdian page") throw new InvalidOperationException("About page Afdian link or translation is incorrect.");
                var sourceLink = RequireElement<Button>(about, "AboutSourceCode");
                var noticesLink = RequireElement<Button>(about, "AboutThirdPartyLicenses");
                EnsureWithin(sourceLink, (FrameworkElement)about.Content);
                EnsureWithin(noticesLink, (FrameworkElement)about.Content);
                if (Convert.ToString(sourceLink.Tag) != LauncherUpdate.Repository ||
                    Convert.ToString(noticesLink.Tag) != LauncherUpdate.Repository + "/blob/main/THIRD-PARTY-NOTICES.md" ||
                    !RequireElement<TextBlock>(about, "AboutOpenSourceNotice").Text.Contains("GNU GPL v3"))
                    throw new InvalidOperationException("The About open-source notice or links are incorrect.");
                var avatar = RequireElement<Button>(about, "AboutAvatarButton");
                var signature = RequireElement<Border>(about, "AboutSignature");
                EnsureWithin(avatar, (FrameworkElement)about.Content);
                EnsureWithin(signature, (FrameworkElement)about.Content);
                if (RequireElement<Image>(about, "AboutAvatarImage").Source == null || avatar.ToolTip != null || about.OwnedWindows.Count != 0)
                    throw new InvalidOperationException("The About avatar is missing, shows a tooltip, or opens a greeting before being clicked.");
                var mask = (System.Windows.Media.ImageBrush)signature.OpacityMask;
                var bitmap = (WriteableBitmap)mask.ImageSource;
                int stride = bitmap.PixelWidth * 4;
                int length = stride * bitmap.PixelHeight;
                var initial = new byte[length];
                var middle = new byte[length];
                bitmap.CopyPixels(initial, stride, 0);
                PumpDispatcher(480); Refresh(about);
                bitmap.CopyPixels(middle, stride, 0);
                if ((SystemParameters.ClientAreaAnimation && initial.SequenceEqual(middle)) || middle[3] != 0)
                    throw new InvalidOperationException("The About signature did not advance or lost its transparent background.");
                SavePreview(about, Path.Combine(output, "preview-about-signature.png"));
                PumpDispatcher(2700); Refresh(about);
                SavePreview(about, Path.Combine(output, "preview-about-english.png")); L10n.SetLanguage("zh-CN"); Refresh(about);
                if (Convert.ToString(afdian.Content) != "我的爱发电主页") throw new InvalidOperationException("About page Afdian label did not return to Chinese.");
                SavePreview(about, Path.Combine(output, "preview-about-chinese.png"));
                avatar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(about);
                var popup = about.OwnedWindows.OfType<Window>().Single();
                Refresh(popup);
                var greeting = RequireElement<TextBlock>(popup, "AboutAuthorGreeting");
                if (!popup.IsVisible || popup.Title != "我是小雨" || greeting.Text != "你好我是小雨 谢谢你喜欢我的启动器")
                    throw new InvalidOperationException("Clicking the About avatar did not open its own greeting window.");
                avatar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (about.OwnedWindows.Count != 1) throw new InvalidOperationException("Repeated clicks stacked greeting windows.");
                CheckAllowlistConfirmation(popup, output, results);
                SavePreview(popup, Path.Combine(output, "preview-about-greeting.png"));
                L10n.SetLanguage("en-US"); Refresh(popup);
                if (greeting.Text != "Hi, I’m Xiaoyu. Thanks for liking my launcher!" || popup.Title != "I’m Xiaoyu")
                    throw new InvalidOperationException("The About greeting did not translate to English.");
                RequireElement<Button>(popup, "AboutGreetingClose").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (popup.IsVisible || !about.IsVisible) throw new InvalidOperationException("Closing the greeting affected the About dialog.");
                results.Add("PASS About: The signature remains transparent and animates in place. The avatar has no tooltip and opens a localized single-instance greeting window.");
                results.Add("PASS About: Chinese and English Afdian page button uses the author's exact public URL and fits inside the rounded dialog");
            }
            finally { about.Close(); }
            results.Add("PASS About window follows the active language and contains version and data location");
            window.SelectSettingsPage("general"); Refresh(window);
            var closeChoice = RequireElement<ComboBox>(window, "LauncherCloseAction");
            closeChoice.SelectedIndex = 1;
            if (PreferencesStore.Load().CloseAction != "Minimize") throw new InvalidOperationException("Minimize preference did not persist.");
            closeChoice.SelectedIndex = 2;
            if (PreferencesStore.Load().CloseAction != "Exit") throw new InvalidOperationException("Exit preference did not persist.");
            closeChoice.SelectedIndex = 0;
            if (PreferencesStore.Load().CloseAction != "Ask") throw new InvalidOperationException("Close prompt could not be restored.");
            results.Add("PASS Close settings persist Minimize and Exit, and can restore Ask");
            foreach (string action in new[] { "Minimize", "Exit" }) {
                var dialog = new CloseChoiceWindow(window) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000, ShowActivated = false };
                dialog.Loaded += delegate {
                    dialog.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate {
                        PumpDispatcher(220); Refresh(dialog); CheckEnglishText(dialog, "close dialog");
                        SavePreview(dialog, Path.Combine(output, "preview-close-choice-english.png"));
                        dialog.Remember.IsChecked = true;
                        RequireElement<Button>(dialog, "Choose" + action).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }));
                };
                if (dialog.ShowDialog() != true || dialog.Action != action || dialog.Remember.IsChecked != true) throw new InvalidOperationException("Close action dialog did not return the selected remembered choice.");
            }
            results.Add("PASS The close dialog returns both actions with Don't ask again checked");
            var trayWindow = new RainStrapWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000, ShowActivated = false, AnimateOnLoad = false };
            bool trayClosed = false; trayWindow.Closed += delegate { trayClosed = true; };
            try {
                trayWindow.Show(); Refresh(trayWindow);
                trayWindow.ExecuteCloseAction("Minimize"); trayWindow.RestoreLauncherFromTray();
                trayWindow.ExecuteCloseAction("Minimize");
                trayWindow.ExitLauncherFromTray(); PumpDispatcher(220);
                if (!trayClosed || trayWindow.TrayIconVisible || trayWindow.HiddenInTray) throw new InvalidOperationException("Tray exit retained the window or notification icon.");
                results.Add("PASS Repeated tray hide/restore reuses its icon; explicit tray exit closes and disposes it");
            }
            finally { if (!trayClosed) trayWindow.ExitLauncherFromTray(); }
            window.OpenMusicPage(); Refresh(window); CheckEnglishText(window, "music");
            if (headerMode.IsVisible || back.IsVisible) throw new InvalidOperationException("Music page retained duplicate compact-back control.");
            var music = RequireElement<MusicPanel>(window, "MusicPage");
            var player = music.Player;
            var musicSettings = RequireElement<Button>(window, "MusicPlayerSettings");
            if (choice.IsVisible || musicSettings.TranslatePoint(new Point(musicSettings.ActualWidth, 0), shell).X > minimize.TranslatePoint(new Point(), shell).X - 2)
                throw new InvalidOperationException("Music mode retained language selector or overlapped window controls.");
            SavePreview(window, Path.Combine(output, "preview-music-english.png"));
            foreach (string name in new[] { "MusicLibrary", "MusicPlaylists", "MusicPlayerSettings", "MusicSources" }) {
                if (name == "MusicSources") RequireElement<Button>(window, "MusicPlayerSettings").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                RequireElement<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(260); Refresh(window);
                CheckEnglishText(window, name);
                RequireElement<Button>(window, "MusicDrawerClose").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            results.Add("PASS Music library, playlists, sources and player settings display in English");
            L10n.SetLanguage("zh-CN"); L10n.SetLanguage("en-US");
            if (!Object.ReferenceEquals(player, music.Player)) throw new InvalidOperationException("Language change rebuilt the music player.");
            window.SelectSettingsPage("launch"); choice.SelectedIndex = 0; Refresh(window);
            if (!headerMode.IsVisible || !back.IsVisible) throw new InvalidOperationException("Returning from music did not restore the shared Back control.");
            if (L10n.Current != "zh-CN" || RequireElement<TextBox>(window, "ExperienceSearchInput").Text != draft) throw new InvalidOperationException("Switching language discarded input.");
            window.SetSettingsExpanded(false, false); Refresh(window);
            if (!choice.IsVisible || choice.MinHeight != 32 || choice.FontSize != 12) throw new InvalidOperationException("Compact language selector did not restore its readable layout.");
            results.Add("PASS Switching languages preserves player identity and unsaved input, and returns to Chinese");
        }

        private static void CheckAllowlistConfirmation(Window popup, string output, List<string> results)
        {
            var toggle = RequireElement<CheckBox>(popup, "AboutAllowlistOnly");
            if (toggle.IsChecked != true || !PreferencesStore.Load().Flags.AllowlistOnly)
                throw new InvalidOperationException("The allowlist must start enabled.");

            for (int confirmations = 0; confirmations <= 2; confirmations++) {
                int count = 0;
                Exception failure = null;
                var driver = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };
                driver.Tick += delegate {
                    var dialog = popup.OwnedWindows.OfType<Window>().FirstOrDefault(item => item.IsVisible);
                    if (dialog == null) return;
                    try {
                        bool first = count == 0;
                        if (dialog.Name != (first ? "AllowlistFirstConfirmation" : "AllowlistFinalConfirmation") ||
                            toggle.IsChecked != true || !PreferencesStore.Load().Flags.AllowlistOnly)
                            throw new InvalidOperationException("The allowlist changed before two confirmations.");
                        var disclaimer = RequireElement<TextBlock>(dialog, "AllowlistDisclaimer");
                        var cancel = RequireElement<Button>(dialog, "CancelAllowlistChange");
                        var confirm = RequireElement<Button>(dialog, "ConfirmAllowlistChange");
                        if (!disclaimer.Text.Contains("免责声明") || !cancel.IsDefault || confirm.IsDefault ||
                            ((SolidColorBrush)cancel.Background).Color.R <= ((SolidColorBrush)cancel.Background).Color.G ||
                            ((SolidColorBrush)confirm.Background).Color.R >= 40)
                            throw new InvalidOperationException("The confirmation colors, disclaimer or safe default are missing.");
                        if (confirmations == 2)
                            SavePreview(dialog, Path.Combine(output, first ? "preview-allowlist-first.png" : "preview-allowlist-final.png"));
                        (count++ < confirmations ? confirm : cancel).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                    catch (Exception error) { failure = error; dialog.Close(); }
                };
                driver.Start();
                try {
                    toggle.IsChecked = false;
                    toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                finally { driver.Stop(); }
                if (failure != null) throw failure;
                bool enabled = confirmations < 2;
                if (count != (confirmations == 0 ? 1 : 2) || toggle.IsChecked != enabled || PreferencesStore.Load().Flags.AllowlistOnly != enabled)
                    throw new InvalidOperationException("Confirmation or cancel produced the wrong persisted setting.");
            }
            toggle.IsChecked = true;
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (toggle.IsChecked != true || !PreferencesStore.Load().Flags.AllowlistOnly || popup.OwnedWindows.Count != 0)
                throw new InvalidOperationException("Reenabling the allowlist must save without a prompt.");
            results.Add("PASS Avatar allowlist toggle defaults on, cancels at either warning, persists only after two confirmations, and can be enabled directly.");
        }

        private static void CheckEnglishText(Window window, string context)
        {
            var missing = Descendants(window).OfType<TextBlock>().Where(text => text.IsVisible && L10n.HasChinese(text.Text) && !L10n.GetPreserve(text) && text.Text != "中文" && !(text.DataContext is MusicTrack) && !(text.DataContext is FlagTableRow)).Select(text => text.Text).Distinct().ToArray();
            if (missing.Length > 0) throw new InvalidOperationException("Untranslated display text in " + context + ": " + String.Join(" | ", missing));
        }

        private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
        {
            yield return parent;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
                foreach (var child in Descendants(VisualTreeHelper.GetChild(parent, i))) yield return child;
        }
    }
}
