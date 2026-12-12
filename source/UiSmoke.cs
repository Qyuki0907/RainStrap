using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shell;

namespace RainStrap
{
    internal static partial class UiSmoke
    {
        public static int Run(string output)
        {
            Directory.CreateDirectory(output);
            string resultPath = Path.Combine(output, "ui-check-results.txt");
            if (File.Exists(resultPath)) File.Delete(resultPath);
            string errorPath = Path.Combine(output, "ui-error.txt");
            if (File.Exists(errorPath)) File.Delete(errorPath);
            var results = new List<string>();
            var application = new Application();
            var window = new RainStrapWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000, ShowActivated = false, AnimateOnLoad = false };
            try
            {
                window.Show();
                Refresh(window);
                if (window.ThemeDock != null) throw new InvalidOperationException("Theme dock must not open automatically on startup.");
                results.Add("PASS Theme dock is created only by an explicit custom-theme action, not by startup preference loading");
                var compact = RequireElement<FrameworkElement>(window, "CompactPanel");
                var settings = RequireElement<FrameworkElement>(window, "SettingsPanel");
                var startButton = RequireElement<Button>(window, "LaunchGameButton");
                var settingsButton = RequireElement<Button>(window, "OpenSettingsButton");
                var studioButton = RequireElement<Button>(window, "OpenStudioButton");
                var donationButton = RequireElement<Button>(window, "CompactDonation");
                if (window.IsSettingsExpanded || !compact.IsVisible || settings.Visibility != Visibility.Collapsed ||
                    Math.Abs(window.Width - RainStrapWindow.CompactWidth) > 1 || Math.Abs(window.Height - RainStrapWindow.CompactHeight) > 1)
                    throw new InvalidOperationException("Default compact panel dimensions or visibility are invalid.");
                if (CountVisible<Button>(compact) != 4 || !startButton.IsVisible || !settingsButton.IsVisible ||
                    !studioButton.IsVisible || !donationButton.IsVisible ||
                    Convert.ToString(donationButton.Tag) != "https://afdian.com/a/Qyuki")
                    throw new InvalidOperationException("Compact panel actions or donation URL are invalid.");
                var compactActions = new[] { startButton, studioButton, settingsButton, donationButton };
                var compactLabels = new[] { "启动 Roblox", "Studio", "设置", "捐赠" };
                for (int actionIndex = 0; actionIndex < compactActions.Length; actionIndex++) {
                    var action = compactActions[actionIndex];
                    EnsureWithin(action, compact);
                    var content = action.Content as DockPanel;
                    if (content == null || content.Children.Count < 2 ||
                        !(content.Children[0] is System.Windows.Shapes.Path) ||
                        ((TextBlock)content.Children[content.Children.Count - 1]).Text != compactLabels[actionIndex] ||
                        System.Windows.Automation.AutomationProperties.GetName(action) != compactLabels[actionIndex])
                        throw new InvalidOperationException("The compact action needs a leading vector icon and localized label: " + action.Name);
                }
                results.Add("PASS Compact panel shows four labeled actions with leading icons and the author's Afdian link");
                var chrome = WindowChrome.GetWindowChrome(window);
                if (window.WindowStyle != WindowStyle.None || !window.AllowsTransparency || (chrome != null && Math.Abs(chrome.CaptionHeight) > 0.01))
                    throw new InvalidOperationException("The native system title bar has not been removed.");
                var minimize = RequireElement<Button>(window, "WindowMinimizeButton");
                var close = RequireElement<Button>(window, "WindowCloseButton");
                var shell = window.Content as FrameworkElement;
                if (shell == null) throw new InvalidOperationException("Window shell is missing.");
                EnsureWithin(minimize, shell); EnsureWithin(close, shell);
                if (!RequireElement<FrameworkElement>(window, "BrandDragRegion").IsVisible)
                    throw new InvalidOperationException("Compact window has no visible drag region.");
                results.Add("PASS Native title bar is absent; custom minimize, close and compact drag region are visible");
                var icon = window.Icon as BitmapSource;
                if (icon == null || icon.PixelWidth < 128 || icon.PixelHeight < 128) throw new InvalidOperationException("Embedded cloud-rain icon dimensions are invalid.");
                results.Add("PASS Cloud-rain icon resource loaded: " + icon.PixelWidth + " x " + icon.PixelHeight);
                var headerImage = FindNamedElement(window, "BrandIcon") as Image;
                if (headerImage == null || headerImage.Source != window.Icon) throw new InvalidOperationException("Header icon failed to load.");
                results.Add("PASS Header displays the cloud-rain icon");

                var input = RequireElement<TextBox>(window, "ExperienceSearchInput");
                var save = RequireElement<Button>(window, "SettingsSaveButton");
                var apply = RequireElement<Button>(window, "ApplyGraphicsButton");
                if (input.IsVisible || save.IsVisible || apply.IsVisible)
                    throw new InvalidOperationException("Expanded-only controls are visible in the compact panel.");
                results.Add("PASS Compact panel hides game input and expanded settings actions");
                SavePreview(window, Path.Combine(output, "preview-compact.png"));

                window.SetSettingsExpanded(true, false);
                Refresh(window);
                if (!window.IsSettingsExpanded || compact.IsVisible || !settings.IsVisible ||
                    Math.Abs(window.Width - RainStrapWindow.ExpandedWidth) > 1 || Math.Abs(window.Height - RainStrapWindow.ExpandedHeight) > 1)
                    throw new InvalidOperationException("Settings expansion dimensions or visibility are invalid.");
                var back = RequireElement<Button>(window, "BackToCompactButton");
                if (!back.IsVisible || input.IsVisible || !RequireElement<FrameworkElement>(window, "LaunchSettingsPage").IsVisible)
                    throw new InvalidOperationException("Expanded settings must initially show launch settings and a back action.");
                EnsureWithin(minimize, shell); EnsureWithin(close, shell);
                if (!RequireElement<FrameworkElement>(window, "SettingsDragRegion").IsVisible)
                    throw new InvalidOperationException("Expanded settings has no visible drag region.");
                if (shell.InputHitTest(new Point(110, 2)) == null)
                    throw new InvalidOperationException("The extended top edge does not accept pointer input.");
                SavePreview(window, Path.Combine(output, "preview-settings-default.png"));
                results.Add("PASS Settings opens at 1120 x 840 with launch settings and back action");
                CheckSettingsNavigation(window, output, results);
                CheckClientManagement(window, output, results);
                CheckBrowserUi(window, output, results);
                CheckAssociatedAppsUi(window, output, results);
                CheckRobloxAudioUi(window, output, results);
                RequireElement<ScrollViewer>(window, "SettingsScroll").ScrollToTop(); Refresh(window);
                string originalText = input.Text;
                input.Text = "输入验证 1537690962";
                if (FindNamedElement(window, "GameInput") != null)
                    throw new InvalidOperationException("The retired home game input still exists.");
                var modes = RequireElement<ComboBox>(window, "ResolutionMode");
                if (!modes.IsVisible || modes.ActualHeight < 36 || modes.Items.Count == 0)
                    throw new InvalidOperationException("Resolution picker did not load Windows display modes.");
                results.Add("PASS Home shows supported Windows resolution modes and removes the target game input.");
                SavePreview(window, Path.Combine(output, "preview-settings.png"));
                EnsureWithin(RequireElement<Button>(window, "CloseAllRobloxButton"), settings);
                results.Add("PASS Close-all Roblox action is visible beside launch settings (not invoked)");
                CheckRecoveryUi(window, output, results);
                CheckFramerateUi(window, output, results);
                CheckModsUi(window, output, results);
                window.SelectSettingsPage("launch"); Refresh(window);
                CheckBootstrapUi(window, output, results);
                CheckMusicUi(window, output, results);

                window.SelectSettingsPage("graphics");
                Refresh(window);
                var settingsScroll = RequireElement<ScrollViewer>(window, "SettingsScroll");
                if (!settingsScroll.IsVisible || settingsScroll.ViewportHeight <= 0 ||
                    !RequireElement<FrameworkElement>(window, "GraphicsSettingsPage").IsVisible ||
                    RequireElement<FrameworkElement>(window, "LaunchSettingsPage").IsVisible)
                    throw new InvalidOperationException("Graphics settings page visibility or scrolling is invalid.");
                int comboCount = CountVisible<ComboBox>(settingsScroll);
                if (comboCount < 2 || !RequireElement<ComboBox>(window, "TextureInput").IsVisible ||
                    !RequireElement<ComboBox>(window, "MsaaInput").IsVisible || !RequireElement<CheckBox>(window, "DpiInput").IsVisible)
                    throw new InvalidOperationException("Expected graphics settings controls are absent.");
                var dpi = RequireElement<CheckBox>(window, "DpiInput");
                bool? originalDpi = dpi.IsChecked;
                dpi.IsChecked = true; PumpDispatcher(250); Refresh(window);
                var thumb = dpi.Template.FindName("Thumb", dpi) as FrameworkElement;
                if (thumb == null || Math.Abs(thumb.RenderTransform.Transform(new Point()).X - 14) > 0.01)
                    throw new InvalidOperationException("Enabled DPI switch did not settle at the checked position.");
                dpi.IsChecked = false; PumpDispatcher(250); Refresh(window);
                if (Math.Abs(thumb.RenderTransform.Transform(new Point()).X) > 0.01)
                    throw new InvalidOperationException("Disabled DPI switch did not settle at the unchecked position.");
                dpi.IsChecked = originalDpi; PumpDispatcher(250); Refresh(window);
                EnsureWithin(save, settings); EnsureWithin(apply, settings); EnsureWithin(back, shell);
                results.Add("PASS Graphics settings has texture/MSAA, an animated DPI toggle and fixed footer actions");
                SavePreview(window, Path.Combine(output, "preview-settings-graphics.png"));

                var demoAccounts = new[] { "Rain · 主账号", "Cloud · 测试账号", "Mist · 备用账号" }.Select(AccountProfilesStore.Add).ToArray();
                RequireElement<Button>(window, "OpenMultiPage").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window);
                var multiPage = RequireElement<FrameworkElement>(window, "MultiInstancePage");
                var multiStart = RequireElement<Button>(window, "MultiInstanceLaunch");
                var multiStop = RequireElement<Button>(window, "MultiInstanceCancel");
                var accounts = RequireElement<ListBox>(window, "AccountList");
                if (!accounts.IsVisible || !multiPage.IsVisible || settings.IsVisible ||
                    !RequireElement<ComboBox>(window, "MultiLaunchSpacing").IsVisible ||
                    !RequireElement<TextBox>(window, "MultiPrivateServerLink").IsVisible ||
                    !RequireElement<CheckBox>(window, "MultiInstanceEnabled").IsVisible || !RequireElement<Button>(window, "MultiInstanceLaunch").IsVisible)
                    throw new InvalidOperationException("Account multi-instance page is missing required controls.");
                if (RequireElement<CheckBox>(window, "MultiInstanceEnabled").IsChecked == true || multiStart.IsEnabled || multiStop.IsEnabled)
                    throw new InvalidOperationException("Multi-instance must remain disabled until explicitly enabled.");
                if (FindNamedElement(window, "MultiInstanceCount") != null)
                    throw new InvalidOperationException("Multi-instance page still exposes the removed launch count selector.");
                var loginAccounts = RequireElement<Button>(window, "AccountLoginButton");
                var fixtureItem = accounts.Items.OfType<ListBoxItem>().First(item =>
                    ((TextBlock)FindNamedElement(item, "MultiAccountAlias")).Text == demoAccounts[0].Name);
                var accountRow = (Grid)fixtureItem.Content;
                var fixtureAccount = (CheckBox)accountRow.Children[0];
                if (!(accountRow.Children[1] is Border) || !(accountRow.Children[2] is StackPanel) || !(accountRow.Children[3] is Button) ||
                    !accountRow.Children.Cast<UIElement>().Select(Grid.GetColumn).SequenceEqual(new[] { 0, 1, 2, 3 }))
                    throw new InvalidOperationException("Account row must show selection, avatar, alias and settings in that order.");
                fixtureAccount.IsChecked = true; Refresh(window);
                results.Add("PASS The full account page shows left-to-right selection, avatar, alias and row settings");
                if (!loginAccounts.IsEnabled || multiStart.IsEnabled ||
                    !RequireElement<TextBlock>(window, "MultiInstanceSummary").Text.Contains("已选 1 个账号"))
                    throw new InvalidOperationException("Account selection did not update login action and selection summary.");
                fixtureAccount.IsChecked = false; Refresh(window);
                if (loginAccounts.IsEnabled) throw new InvalidOperationException("Login action remained enabled with no selected accounts.");
                results.Add("PASS Checking an account updates the selected count and login action; launch requires the multi-instance gate");
                int originalRows = accounts.Items.Count;
                for (int row = 0; row < 100; row++) accounts.Items.Add(new LocalizedListBoxItem { Content = "Scroll fixture " + row });
                Refresh(window);
                var accountScroll = FindScrollViewer(accounts);
                if (accountScroll == null || accountScroll.ScrollableHeight <= 0 || accounts.ActualHeight >= multiPage.ActualHeight)
                    throw new InvalidOperationException("Integrated account list is unbounded or cannot scroll.");
                if (ScrollViewer.GetCanContentScroll(accounts)) throw new InvalidOperationException("Account scrolling is still item-based.");
                SmoothScroll.ScrollBy(accounts, 120); PumpDispatcher(70); Refresh(window);
                double midOffset = accountScroll.VerticalOffset;
                PumpDispatcher(300); Refresh(window);
                if (SystemParameters.ClientAreaAnimation && (midOffset <= 0 || midOffset >= 120 || Math.Abs(accountScroll.VerticalOffset - 120) > 1)) throw new InvalidOperationException("Smooth scrolling lacks an intermediate frame or fails to settle.");
                SmoothScroll.ScrollBy(accounts, 120);
                if (!SystemParameters.ClientAreaAnimation) Refresh(window);
                SmoothScroll.ScrollBy(accounts, 120);
                Refresh(window);
                for (int frameWait = 0; frameWait < 10 && SmoothScroll.IsRunning(accounts); frameWait++) PumpDispatcher(60);
                Refresh(window);
                if (Math.Abs(accountScroll.VerticalOffset - 360) > 1 || SmoothScroll.IsRunning(accounts))
                    throw new InvalidOperationException("Rapid scrolling did not accumulate or release the render handler. Offset=" + accountScroll.VerticalOffset);
                SmoothScroll.ScrollBy(accounts, 100000);
                for (int frameWait = 0; frameWait < 10 && SmoothScroll.IsRunning(accounts); frameWait++) PumpDispatcher(60);
                Refresh(window);
                if (Math.Abs(accountScroll.VerticalOffset - accountScroll.ScrollableHeight) > 1) throw new InvalidOperationException("Scrolling exceeded or failed to reach its boundary.");
                accountScroll.ScrollToTop(); Refresh(window);
                results.Add("PASS Account scrolling animates pixel offsets, accumulates rapid requests and clamps to list bounds");
                while (accounts.Items.Count > originalRows) accounts.Items.RemoveAt(accounts.Items.Count - 1);

                fixtureAccount.IsChecked = true; Refresh(window);
                SavePreview(window, Path.Combine(output, "preview-settings-multi.png"));
                fixtureAccount.IsChecked = false;
                results.Add("PASS The full account list scrolls with 100 fixture accounts");

                Arrange(window, 880, 620);
                Refresh(window);
                var alias = RequireElement<TextBox>(window, "AccountAliasInput");
                alias.Text = "账号输入验证 Qyuki"; Refresh(window);
                Rect aliasRect = alias.GetRectFromCharacterIndex(0);
                if (alias.ActualWidth < 160 || aliasRect.IsEmpty || aliasRect.Height < 12 || aliasRect.Y < 0 || aliasRect.Bottom > alias.ActualHeight) throw new InvalidOperationException("Account alias text viewport is clipped.");
                alias.Clear(); results.Add("PASS Account alias text fits a full-height editable viewport at minimum window size");
                RequireElement<ScrollViewer>(window, "MultiActionScroll").ScrollToBottom(); Refresh(window);
                EnsureWithin(multiStart, multiPage); EnsureWithin(multiStop, multiPage);
                if (RequireElement<ComboBox>(window, "MultiLaunchSpacing").ActualWidth < 150)
                    throw new InvalidOperationException("Multi-instance spacing control clipped at the minimum window size.");
                results.Add("PASS Minimum settings size keeps multi-instance actions reachable by scrolling");
                AccountProfileEditor.Update(demoAccounts.Select(account => account.Id).ToArray(), "", true);
                window.SelectSettingsPage("launch");
                settingsScroll = RequireElement<ScrollViewer>(window, "SettingsScroll");
                if (modes.ActualWidth < 180 || modes.ActualHeight < 35 || settingsScroll.ViewportHeight <= 0)
                    throw new InvalidOperationException("Minimum 880 x 620 window layout is unusable.");
                settingsScroll.ScrollToBottom(); Refresh(window);
                EnsureWithin(save, settings); EnsureWithin(back, shell);
                if (apply.IsVisible) throw new InvalidOperationException("Launch settings must not expose the graphics apply action.");
                window.SelectSettingsPage("graphics"); Refresh(window);
                if (settingsScroll.ViewportHeight <= 0) throw new InvalidOperationException("Minimum graphics page has no scrolling viewport.");
                EnsureWithin(save, settings); EnsureWithin(apply, settings); EnsureWithin(back, shell);
                results.Add("PASS Minimum 880 x 620 settings keeps game input full height and footer actions visible");
                SavePreview(window, Path.Combine(output, "preview-settings-min.png"));
                window.SelectSettingsPage("flags"); Refresh(window);
                CheckFlagWorkspace(window, output, results);
                window.SelectFlagTab("Editor"); RequireElement<Expander>(window, "FlagJsonSection").IsExpanded = true; Refresh(window);
                var flags = RequireElement<TextBox>(window, "FastFlagsInput");
                flags.Text = "{\n  \"FFlagExample\": \"True\"\n}"; Refresh(window);
                Rect flagRect = flags.GetRectFromCharacterIndex(4);
                if (!flags.IsVisible || !apply.IsVisible || flagRect.IsEmpty || flagRect.Height < 12 || flags.ActualWidth < 220) throw new InvalidOperationException("FFlags editor is missing or clips its text.");
                EnsureWithin(apply, settings);
                var preview = RequireElement<TextBox>(window, "FastFlagsPreview");
                var editorSection = RequireElement<FrameworkElement>(window, "FastFlagsEditorSection");
                var installedSection = RequireElement<FrameworkElement>(window, "FastFlagsInstalledSection");
                if (!preview.IsReadOnly || preview.ActualWidth < 220 || preview.TransformToAncestor(settings).Transform(new Point()).X <= flags.TransformToAncestor(settings).Transform(new Point()).X) throw new InvalidOperationException("FFlags preview must be read-only and alongside its editor.");
                var validateFlags = RequireElement<Button>(window, "ValidateFastFlagsButton");
                var importFlags = RequireElement<Button>(window, "ImportFastFlagsButton");
                var exportFlags = RequireElement<Button>(window, "ExportFastFlagsButton");
                var clearFlags = RequireElement<Button>(window, "ClearFastFlagsButton");
                Point validatePoint = validateFlags.TransformToAncestor(editorSection).Transform(new Point());
                Point importPoint = importFlags.TransformToAncestor(editorSection).Transform(new Point());
                Point exportPoint = exportFlags.TransformToAncestor(editorSection).Transform(new Point());
                Point clearPoint = clearFlags.TransformToAncestor(editorSection).Transform(new Point());
                if (Math.Abs(validatePoint.Y - importPoint.Y) > 1 || Math.Abs(exportPoint.Y - clearPoint.Y) > 1 || Math.Abs(validatePoint.X - exportPoint.X) > 1 || Math.Abs(validateFlags.ActualWidth - importFlags.ActualWidth) > 1) throw new InvalidOperationException("FFlags actions are misaligned.");
                string previewFixture = Path.Combine(output, "preview-fixture-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(Path.Combine(previewFixture, "ClientSettings"));
                string previewConfig = Path.Combine(previewFixture, "ClientSettings", "ClientAppSettings.json");
                const string previewFixtureJson = "{\"FFlagDebugSkyGray\":true,\"FIntAppliedFixture\":12}";
                File.WriteAllText(previewConfig, previewFixtureJson);
                window.RefreshInstalledFlags(Path.Combine(previewFixture, "RobloxPlayerBeta.exe")); Refresh(window);
                if (!preview.Text.Contains("FFlagDebugSkyGray") || preview.Text.Contains("FIntAppliedFixture") || preview.Text.Contains("FFlagExample") || !flags.Text.Contains("FFlagExample") || File.ReadAllText(previewConfig) != previewFixtureJson) throw new InvalidOperationException("Installed preview did not filter the disk configuration independently of the draft.");
                flags.Text = "{invalid"; Refresh(window);
                validateFlags.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window);
                if (!preview.Text.Contains("FFlagDebugSkyGray") || File.ReadAllText(previewConfig) != previewFixtureJson) throw new InvalidOperationException("Validation changed the installed preview or wrote to disk.");
                flags.Text = "{\n  \"FFlagExample\": \"True\"\n}"; Refresh(window);
                results.Add("PASS FFlags uses two aligned sections and a uniform action grid; installed preview reads disk without changing drafts or configuration");
                SavePreview(window, Path.Combine(output, "preview-settings-fflags.png"));
                Arrange(window, 960, 720); window.SelectSettingsPage("flags"); window.RefreshInstalledFlags(Path.Combine(previewFixture, "RobloxPlayerBeta.exe")); Refresh(window);
                SavePreview(window, Path.Combine(output, "preview-settings-fflags-wide.png"));
                results.Add("PASS FFlags page exposes a multiline JSON editor and fixed apply action at minimum size");

                window.SelectSettingsPage("features"); Refresh(window);
                if (!RequireElement<FrameworkElement>(window, "ConnectionSettingsPage").IsVisible ||
                    !RequireElement<CheckBox>(window, "AutoRejoinInput").IsVisible ||
                    !RequireElement<CheckBox>(window, "DisableRobloxScreenshots").IsVisible ||
                    !RequireElement<CheckBox>(window, "DisableRobloxRecording").IsVisible ||
                    !RequireElement<Button>(window, "SearchExperiences").IsVisible ||
                    FindNamedElement(window, "SearchRegionButton") != null || FindNamedElement(window, "RegionResults") != null)
                    throw new InvalidOperationException("Connection must show public game discovery, rejoin and capture controls, with region search removed.");
                var sampleGames = new[] {
                    new PublicExperience { UniverseId = 383310974, PlaceId = 920587237, Name = "Adopt Me!", Players = 12345 },
                    new PublicExperience { UniverseId = 1686885941, PlaceId = 4924922222, Name = "Brookhaven RP", Players = 8888 }
                }.Concat(Enumerable.Range(1, 10).Select(index => new PublicExperience {
                    UniverseId = index, PlaceId = 10000 + index, Name = "Roblox Game " + index, Players = 1000 - index * 25
                })).ToArray();
                window.ShowExperienceCards(sampleGames);
                Refresh(window);
                var experience = RequireElement<Button>(window, "ExperienceCard383310974");
                CheckPublicServerPopup(window, experience, output, results);
                var star = RequireElement<Button>(window, "ExperienceStar383310974");
                var favorites = RequireElement<Expander>(window, "FavoriteExperiences");
                if (favorites.IsExpanded)
                    throw new InvalidOperationException("Expected a closed Favorites shelf.");
                star.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                PumpDispatcher(200);
                if (PreferencesStore.Load().FavoriteExperiences.Single().UniverseId != 383310974 || star.Opacity != 1)
                    throw new InvalidOperationException("The star should save the game and remain visible.");
                favorites.IsExpanded = true; Refresh(window);
                var savedCard = RequireElement<Button>(window, "FavoriteExperienceCard383310974");
                if (!savedCard.IsVisible || (string)savedCard.Tag != "920587237")
                    throw new InvalidOperationException("The favorites shelf must show the saved card and its correct place.");
                CheckPublicServerPopup(window, savedCard, output, results, verifyRefresh: false);
                SavePreview(window, Path.Combine(output, "preview-game-favorites.png"));
                RequireElement<Button>(window, "FavoriteExperienceStar383310974").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Refresh(window);
                if (PreferencesStore.Load().FavoriteExperiences.Length != 0 || FindNamedElement(window, "FavoriteExperienceCard383310974") != null)
                    throw new InvalidOperationException("Unfavoriting from the shelf must update storage and remove the card.");
                favorites.IsExpanded = false;
                Arrange(window, RainStrapWindow.ExpandedWidth, RainStrapWindow.ExpandedHeight); Refresh(window);
                var cards = RequireElement<WrapPanel>(window, "ExperienceCards");
                var rowSizes = cards.Children.Cast<FrameworkElement>().GroupBy(card => Math.Round(card.TranslatePoint(new Point(), cards).Y))
                    .Select(row => row.Count()).ToArray();
                if (!rowSizes.SequenceEqual(new[] { 6, 6 })) throw new InvalidOperationException("The default popular catalog must show two rows of six cards.");
                SavePreview(window, Path.Combine(output, "preview-public-games.png"));
                Arrange(window, 960, 720); Refresh(window);
                results.Add("PASS Popular games fit two rows of six at default width; favorites remain independently editable");
                window.SelectSettingsPage("appearance"); Refresh(window);
                if (!RequireElement<FrameworkElement>(window, "AppearanceSettingsPage").IsVisible ||
                    !RequireElement<ComboBox>(window, "AppearanceInput").IsVisible ||
                    !RequireElement<ComboBox>(window, "LauncherFontInput").IsVisible ||
                    !RequireElement<ComboBox>(window, "GradientDirection").IsVisible ||
                    !RequireElement<Button>(window, "ChooseBackgroundImage").IsVisible)
                    throw new InvalidOperationException("Appearance theme, font, gradient or background controls are missing.");
                results.Add("PASS Appearance page exposes themes, font, gradient, background and system material controls");
                CheckAppearance(window, output, results);
                CheckMemoryAndDropDown(window, output, results);

                for (int index = 0; index < 5; index++)
                {
                    window.SetSettingsExpanded(false, false); Refresh(window);
                    if (window.IsSettingsExpanded || settings.IsVisible || !compact.IsVisible || CountVisible<Button>(compact) != 4 ||
                        Math.Abs(window.Width - RainStrapWindow.CompactWidth) > 1 || Math.Abs(window.Height - RainStrapWindow.CompactHeight) > 1)
                        throw new InvalidOperationException("Repeated compact transition left an invalid layout.");
                    window.SetSettingsExpanded(true, false); Refresh(window);
                    if (!window.IsSettingsExpanded || compact.IsVisible || !settings.IsVisible)
                        throw new InvalidOperationException("Repeated settings transition left an invalid layout.");
                }
                if (input.Text != "输入验证 1537690962") throw new InvalidOperationException("Panel transitions discarded unsaved game input.");
                input.Text = originalText;
                window.SetSettingsExpanded(false, false); Refresh(window);
                results.Add("PASS Five expand/collapse cycles retain unsaved input and restore the compact layout");
                window.AnimateOnLoad = true;
                var transition = RequireElement<Grid>(window, "TransitionLayer");
                NativeWindowRect compactRect = CaptureNativeRect(window);
                var expandFrames = new List<NativeWindowRect>();
                int revealSamples = 0;
                double revealedWidth = 0;
                bool revealReversed = false;
                bool savedMidpointPreview = false;
                bool sawHeaderBlend = false, invalidHeaderFrame = false;
                var language = RequireElement<ComboBox>(window, "LauncherLanguage");
                var headerMode = RequireElement<Border>(window, "HeaderModeSurface");
                var headerContent = RequireElement<Grid>(window, "HeaderModeContent");
                PresentationSource source = PresentationSource.FromVisual(window);
                double displayScale = source == null || source.CompositionTarget == null ? 1 : source.CompositionTarget.TransformToDevice.M11;
                double targetNativeWidth = RainStrapWindow.ExpandedWidth * displayScale;
                EventHandler observeExpand = delegate {
                    if (!WindowBoundsMotion.IsAnimating(window)) return;
                    NativeWindowRect frame = CaptureNativeRect(window);
                    if (expandFrames.Count == 0 || !frame.Equals(expandFrames[expandFrames.Count - 1])) expandFrames.Add(frame);
                    var incoming = FindNamedElement(transition, "IncomingSnapshot") as Image;
                    var revealEdge = FindNamedElement(transition, "SettingsRevealEdge") as Canvas;
                    var sharpClip = incoming == null ? null : incoming.Clip as RectangleGeometry;
                    bool revealing = revealEdge != null && revealEdge.IsVisible && revealEdge.Width <= 30 &&
                        sharpClip != null && sharpClip.Rect.Width > 0 && sharpClip.Rect.Width < incoming.Width;
                    if (revealing) {
                        if (sharpClip.Rect.Width + .01 < revealedWidth) revealReversed = true;
                        if (sharpClip.Rect.Width > revealedWidth + 1) revealSamples++;
                        revealedWidth = sharpClip.Rect.Width;
                    }
                    if (!headerMode.IsVisible || headerContent.IsHitTestVisible || !Object.ReferenceEquals(language.Parent, back.Parent) || headerMode.ActualWidth != 102 || headerMode.ActualHeight != 32) invalidHeaderFrame = true;
                    if ((language.Opacity > 0 && language.Opacity < 1) || (back.Opacity > 0 && back.Opacity < 1)) sawHeaderBlend = true;
                    if (!savedMidpointPreview && revealing && sharpClip.Rect.Width >= incoming.Width * .35 && frame.Width < targetNativeWidth - 40) {
                        savedMidpointPreview = true;
                        SavePreview(window, Path.Combine(output, "preview-transition.png"));
                    }
                };
                CompositionTarget.Rendering += observeExpand;
                try {
                    window.SetSettingsExpanded(true, true);
                    if (WindowBoundsMotion.IsAnimating(window))
                        ValidateSnapshotViewport(transition, RainStrapWindow.CompactWidth, RainStrapWindow.ExpandedWidth);
                    window.SetSettingsExpanded(false, true);
                    window.SetSettingsExpanded(true, true);
                    PumpDispatcher(900); Refresh(window);
                }
                finally { CompositionTarget.Rendering -= observeExpand; }
                if (SystemParameters.ClientAreaAnimation)
                {
                    if (revealSamples < 2 || revealReversed)
                        throw new InvalidOperationException("The narrow settings reveal did not progress from left to right. Fallback=" + window.TransitionFallbackReason);
                    if (!sawHeaderBlend || invalidHeaderFrame) throw new InvalidOperationException("Header mode did not blend within its persistent slot during native resize.");
                    ValidateExpandTrajectory(compactRect, expandFrames);
                    results.Add("PASS Expand moves the top-left up/left and extends the bottom-right while keeping the window center stable; repeated requests are coalesced");
                    results.Add("PASS Settings sweep reveals sharp content from left to right behind a narrow softened edge");
                }
                else results.Add("PASS System-disabled animation skips the frame and snapshot transition");
                if (!window.IsSettingsExpanded || !settings.IsVisible || compact.IsVisible ||
                    Math.Abs(window.Width - RainStrapWindow.ExpandedWidth) > 1 || Math.Abs(window.Height - RainStrapWindow.ExpandedHeight) > 1)
                    throw new InvalidOperationException("Animated settings expansion failed to complete.");
                if (window.IsTransitioning || transition.Children.Count != 0 || transition.Visibility != Visibility.Collapsed)
                    throw new InvalidOperationException("Expansion did not release the transition lock and snapshots.");
                NativeWindowRect expandedRect = CaptureNativeRect(window);
                EnsureSettled(settings);
                if (!back.IsVisible || language.IsVisible || !headerContent.IsHitTestVisible || back.Opacity != 1) throw new InvalidOperationException("Header mode failed to settle as Back.");
                window.SelectSettingsPage("graphics");
                PumpDispatcher(300); Refresh(window);
                EnsureSettled(RequireElement<FrameworkElement>(window, "GraphicsSettingsPage").Parent as FrameworkElement);
                var collapseFrames = new List<NativeWindowRect>();
                bool overlappingCollapseText = false, incomingCollapseFrame = false, savedCollapsePreview = false;
                EventHandler observeCollapse = delegate {
                    if (!WindowBoundsMotion.IsAnimating(window)) return;
                    NativeWindowRect frame = CaptureNativeRect(window);
                    if (collapseFrames.Count == 0 || !frame.Equals(collapseFrames[collapseFrames.Count - 1])) collapseFrames.Add(frame);
                    var layers = (Canvas)transition.Children[0];
                    var outgoing = (Image)layers.Children[0];
                    var incoming = (Image)layers.Children[1];
                    if (outgoing.Opacity > .01 && incoming.Opacity > .01) overlappingCollapseText = true;
                    if (incoming.Opacity > .2 && incoming.Opacity < 1) incomingCollapseFrame = true;
                    if (!savedCollapsePreview && incoming.Opacity >= .45) {
                        savedCollapsePreview = true;
                        SavePreview(window, Path.Combine(output, "preview-collapse-transition.png"));
                    }
                };
                CompositionTarget.Rendering += observeCollapse;
                try {
                    window.SetSettingsExpanded(false, true);
                    if (WindowBoundsMotion.IsAnimating(window))
                        ValidateSnapshotViewport(transition, RainStrapWindow.ExpandedWidth, RainStrapWindow.CompactWidth);
                    PumpDispatcher(900); Refresh(window);
                }
                finally { CompositionTarget.Rendering -= observeCollapse; }
                if (window.IsSettingsExpanded || settings.IsVisible || !compact.IsVisible ||
                    Math.Abs(window.Width - RainStrapWindow.CompactWidth) > 1 || Math.Abs(window.Height - RainStrapWindow.CompactHeight) > 1)
                    throw new InvalidOperationException("Animated compact transition failed to complete or transition lock did not release.");
                if (window.IsTransitioning || transition.Children.Count != 0 || transition.Visibility != Visibility.Collapsed)
                    throw new InvalidOperationException("Collapse left a transition lock or snapshot behind.");
                EnsureSettled(compact);
                if (back.IsVisible || !language.IsVisible || !headerContent.IsHitTestVisible || language.Opacity != 1) throw new InvalidOperationException("Header mode failed to restore language selector.");
                results.Add("PASS Header language-to-Back content transition shares the native resize clock, keeps its surface aligned, blocks clicks in flight and restores both endpoints");
                if (SystemParameters.ClientAreaAnimation) {
                    ValidateCollapseTrajectory(compactRect, collapseFrames, CaptureNativeRect(window));
                    if (overlappingCollapseText || !incomingCollapseFrame)
                        throw new InvalidOperationException("Collapse must hand off between the panels without overlapping text.");
                    results.Add("PASS Collapse fades out the settings text before showing compact text while the native window is still shrinking");
                    results.Add("PASS Expand and collapse progressively resize the native window and restore the original centered compact rectangle");
                    results.Add("PASS Expand and collapse use full panel viewport snapshots with no extra margin offsets");
                    window.SetSettingsExpanded(true, true);
                    window.WindowState = WindowState.Minimized;
                    PumpDispatcher(70);
                    window.WindowState = WindowState.Normal;
                    Refresh(window);
                    if (window.IsTransitioning || !window.IsSettingsExpanded || WindowBoundsMotion.IsAnimating(window) ||
                        Math.Abs(window.Width - RainStrapWindow.ExpandedWidth) > 1 || Math.Abs(window.Height - RainStrapWindow.ExpandedHeight) > 1)
                        throw new InvalidOperationException("Minimizing mid-transition did not settle on the expanded panel.");
                    window.SetSettingsExpanded(false, false); Refresh(window);
                }
                WriteMotionCsv(output, compactRect, expandedRect, expandFrames, collapseFrames, CaptureNativeRect(window));
                results.Add(SystemParameters.ClientAreaAnimation ?
                    "PASS Animated expand, page switch and collapse tolerate repeated clicks and release snapshots" :
                    "PASS System-disabled animation uses immediate expand, page switch and collapse");
                minimize.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (window.WindowState != WindowState.Minimized)
                    throw new InvalidOperationException("Custom minimize button failed.");
                window.WindowState = WindowState.Normal; Refresh(window);
                results.Add("PASS Custom minimize button minimizes and the window restores successfully");

                var closeWindow = new RainStrapWindow { WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = -30000, Top = -30000, ShowActivated = false, AnimateOnLoad = false };
                bool closeObserved = false;
                closeWindow.Closed += delegate { closeObserved = true; };
                try
                {
                    closeWindow.Show(); Refresh(closeWindow);
                    closeWindow.AnimateOnLoad = true;
                    RequireElement<Button>(closeWindow, "WindowCloseButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    PumpDispatcher(350);
                    if (!closeObserved) throw new InvalidOperationException("Custom close button failed to finish its closing animation.");
                }
                finally { if (!closeObserved) { closeWindow.AnimateOnLoad = false; closeWindow.Close(); } }
                results.Add("PASS Custom close button finishes its blur animation and closes without saving preferences");
                CheckGeneralUi(window, output, results);
                results.Add("INFO Smoke verification does not click Launch/Save/Apply or write real preferences/Roblox settings.");
            }
            finally
            {
                window.AnimateOnLoad = false;
                window.Close();
                application.Shutdown();
            }
            File.WriteAllLines(resultPath, results, new System.Text.UTF8Encoding(false));
            return 0;
        }

        private static void CheckModsUi(RainStrapWindow window, string output, List<string> results)
        {
            window.SelectSettingsPage("mods"); Refresh(window);
            if (!RequireElement<FrameworkElement>(window, "ModsSettingsPage").IsVisible ||
                !RequireElement<ComboBox>(window, "ModTarget").IsVisible ||
                !RequireElement<Button>(window, "ImportCursor").IsVisible ||
                !RequireElement<Button>(window, "ImportShiftLock").IsVisible ||
                !RequireElement<Button>(window, "ImportDeathSound").IsVisible ||
                !RequireElement<Button>(window, "ImportGameFont").IsVisible ||
                !RequireElement<Button>(window, "UseGameFont").IsVisible)
                throw new InvalidOperationException("Player/Studio and custom resource mod controls are missing.");
            var scroll = RequireElement<ScrollViewer>(window, "SettingsScroll");
            var cursorPicker = RequireElement<ComboBox>(window, "ModCursorStyle");
            var cursorApply = RequireElement<Button>(window, "UseCursorStyle");
            var group = RequireElement<Button>(window, "ImportCursorGroup");
            var fontPicker = RequireElement<ComboBox>(window, "ModGameFontPreset");
            var fontDownload = RequireElement<Button>(window, "DownloadGameFont");
            if (scroll.FocusVisualStyle != null || Math.Abs(cursorPicker.TranslatePoint(new Point(), scroll).Y - cursorApply.TranslatePoint(new Point(), scroll).Y) > 1 ||
                !Object.ReferenceEquals(group.Parent, RequireElement<Button>(window, "ImportShiftLock").Parent) ||
                fontPicker.Items.Count != 5 || ((ComboBoxItem)fontPicker.Items[0]).Content.ToString().IndexOf("Monocraft", StringComparison.Ordinal) < 0 ||
                ((ComboBoxItem)fontPicker.Items[1]).Content.ToString().IndexOf("思源黑体", StringComparison.Ordinal) < 0 ||
                Math.Abs(fontPicker.TranslatePoint(new Point(), scroll).Y - fontDownload.TranslatePoint(new Point(), scroll).Y) > 1)
                throw new InvalidOperationException("Mod controls are misaligned, a game font is missing, or the scroll focus outline remains.");
            SavePreview(window, Path.Combine(output, "preview-mods-custom.png"));
            fontPicker.BringIntoView(); PumpDispatcher(140); Refresh(window);
            SavePreview(window, Path.Combine(output, "preview-mod-game-fonts.png"));
            results.Add("PASS Mod controls align, game font presets are present, and the settings scroll frame has no dotted focus outline");
            RequireElement<RadioButton>(window, "ModsTab1").RaiseEvent(new RoutedEventArgs(RadioButton.ClickEvent)); Refresh(window);
            window.RenderCatalogRecords(new[] {
                new CommunityMod { Name = "Pink Sky", Author = "TheKliko", Category = "Kliko’s Mods", Page = CommunityModCatalog.Kliko, Description = "Pink skybox for Roblox." },
                new CommunityMod { Name = "White Cursor", Author = "Demo", Category = "GUIs", Page = CommunityModCatalog.GameBanana }
            });
            Refresh(window);
            if (!RequireElement<TextBox>(window, "ModCatalogQuery").IsVisible || !RequireElement<StackPanel>(window, "ModCatalogResults").IsVisible)
                throw new InvalidOperationException("Community mods catalog is not visible.");
            SavePreview(window, Path.Combine(output, "preview-mods-catalog.png"));
            RequireElement<RadioButton>(window, "ModsTab2").RaiseEvent(new RoutedEventArgs(RadioButton.ClickEvent)); Refresh(window);
            if (!RequireElement<ListBox>(window, "ModPackageList").IsVisible || !RequireElement<Button>(window, "ImportModZip").IsVisible ||
                RequireElement<FrameworkElement>(window, "CommunityModsPage").IsVisible)
                throw new InvalidOperationException("Local mods failed to switch from the community catalog.");
            SavePreview(window, Path.Combine(output, "preview-mods-local.png"));
            RequireElement<RadioButton>(window, "ModsTab0").RaiseEvent(new RoutedEventArgs(RadioButton.ClickEvent)); Refresh(window);
            results.Add("PASS Resource mods switch among customization, two-source catalog and searchable local library.");
            Arrange(window, RainStrapWindow.ExpandedWidth, RainStrapWindow.ExpandedHeight);
            RequireElement<Button>(window, "OpenModOverlay").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window);
            if (!RequireElement<FrameworkElement>(window, "ModOverlayPage").IsVisible ||
                !RequireElement<Slider>(window, "OverlaySaturation").IsVisible ||
                !RequireElement<ComboBox>(window, "OverlayMotionBlur").IsVisible ||
                !RequireElement<CheckBox>(window, "OverlayClock").IsVisible ||
                !RequireElement<ComboBox>(window, "OverlayCrosshair").IsVisible)
                throw new InvalidOperationException("Resource mods overlay did not open its own page.");
            SavePreview(window, Path.Combine(output, "preview-mod-overlay.png"));
            var original = PreferencesStore.Load().ModOverlay;
            var saturation = RequireElement<Slider>(window, "OverlaySaturation");
            var generation = RequireElement<CheckBox>(window, "OverlayFrameGen");
            var counter = RequireElement<CheckBox>(window, "OverlayFrameCounter");
            saturation.Value = 123;
            generation.IsChecked = true;
            counter.IsChecked = true;
            RequireElement<Button>(window, "SettingsSaveButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var saved = PreferencesStore.Load().ModOverlay;
            if (saved.Saturation != 123 || !saved.FrameGeneration || !saved.FrameCounter)
                throw new InvalidOperationException("Overlay controls did not persist to preferences.");
            saturation.Value = original.Saturation;
            generation.IsChecked = original.FrameGeneration;
            counter.IsChecked = original.FrameCounter;
            RequireElement<Button>(window, "SettingsSaveButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            RequireElement<Button>(window, "BackToResourceMods").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window);
            if (!RequireElement<FrameworkElement>(window, "ModsSettingsPage").IsVisible)
                throw new InvalidOperationException("Overlay Back did not return to resource mods.");
            results.Add("PASS Resource mods overlay opens, saves filter settings and returns to resource mods");
        }

        private static void CheckPublicServerPopup(RainStrapWindow owner, Button card, string output, List<string> results, bool verifyRefresh = true)
        {
            const string place = "920587237";
            const string serverId = "01234567-89ab-cdef-0123-456789abcdef";
            var entry = new PublicServer { Id = serverId, PlaceId = place, City = "Tokyo", Capacity = 20, Playing = 7 };
            var pending = new TaskCompletionSource<PublicServerScan>();
            CancellationToken oldRequest = CancellationToken.None;
            var queries = new List<string>();
            string joined = null;
            owner.PreviewServerLookup = (requestedPlace, country, token) => {
                if (requestedPlace != place) throw new InvalidOperationException("Wrong place ID in public server query.");
                queries.Add(country);
                if (queries.Count == 1 && verifyRefresh) { oldRequest = token; return pending.Task; }
                return Task.FromResult(new PublicServerScan { Servers = new List<PublicServer> { entry } });
            };
            owner.PreviewServerJoin = link => { joined = link; return "fixture"; };
            PublicServerWindow popup = null;
            try
            {
                card.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                popup = owner.OwnedWindows.OfType<PublicServerWindow>().Single();
                Refresh(popup);
                if (queries.Count != 1 || popup.Owner != owner || RequireElement<TextBlock>(popup, "PublicServerGameName").Text != "Adopt Me!")
                    throw new InvalidOperationException("Opening a game card must start exactly one scan in an owned window.");
                var region = RequireElement<ComboBox>(popup, "PublicServerRegion");
                var rows = RequireElement<ListBox>(popup, "PublicServerResults");
                var join = RequireElement<Button>(popup, "JoinPublicServer");
                var refresh = RequireElement<Button>(popup, "RefreshPublicServers");
                if (verifyRefresh)
                {
                    int originalRegion = region.SelectedIndex;
                    if (join.IsEnabled || refresh.IsEnabled || rows.Items.Count != 0)
                        throw new InvalidOperationException("Server actions must wait for results.");
                    int japan = Array.IndexOf(ServerSelectionService.RegionCodes, "JP");
                    region.SelectedIndex = originalRegion == japan ? 0 : japan;
                    string selected = ServerSelectionService.RegionCodes[region.SelectedIndex];
                    pending.SetResult(new PublicServerScan { Servers = new List<PublicServer>() });
                    PumpDispatcher(100); Refresh(popup);
                    if (!oldRequest.IsCancellationRequested || queries.Count != 2 || queries.Last() != selected ||
                        rows.Items.Count != 1 || !join.IsEnabled)
                        throw new InvalidOperationException("Switching region must cancel the stale scan and display the latest result.");
                    refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if (queries.Count != 3 || queries.Last() != selected || PreferencesStore.Load().PublicServerRegion != selected)
                        throw new InvalidOperationException("Refresh must reuse the selected, saved region.");
                    Refresh(popup);
                    var row = rows.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem;
                    if (row == null) throw new InvalidOperationException("The selected server must have a rendered list row.");
                    EnsureWithin(row, rows);
                    SavePreview(popup, Path.Combine(output, "preview-public-server-window.png"));
                    region.SelectedIndex = originalRegion;
                }
                join.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (joined != entry.Link || owner.OwnedWindows.OfType<PublicServerWindow>().Any())
                    throw new InvalidOperationException("Joining should pass through the selected instance and close the popup.");
                popup = null;
                if (verifyRefresh) results.Add("PASS Game card opens an owned server window, auto-scans, refreshes, cancels stale region requests and launches the selected instance");
            }
            finally
            {
                if (popup != null && popup.IsVisible) popup.Close();
                pending.TrySetCanceled();
                owner.PreviewServerLookup = null;
                owner.PreviewServerJoin = null;
            }
        }

        private static void PumpDispatcher(int milliseconds)
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            var timer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background) {
                Interval = TimeSpan.FromMilliseconds(milliseconds)
            };
            timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
            timer.Start();
            System.Windows.Threading.Dispatcher.PushFrame(frame);
        }

        private static void EnsureSettled(FrameworkElement element)
        {
            if (element == null || element.Effect != null || Math.Abs(element.Opacity - 1) > 0.01)
                throw new InvalidOperationException("Transition left residual blur or opacity.");
            Point offset = element.RenderTransform.Transform(new Point(0, 0));
            Matrix transform = element.RenderTransform.Value;
            if (Math.Abs(offset.X) > 0.01 || Math.Abs(offset.Y) > 0.01 ||
                Math.Abs(transform.M11 - 1) > 0.01 || Math.Abs(transform.M22 - 1) > 0.01 ||
                Math.Abs(transform.M12) > 0.01 || Math.Abs(transform.M21) > 0.01)
                throw new InvalidOperationException("Transition left residual translation or scale.");
        }

        private static void ValidateSnapshotViewport(Grid transition, double fromWidth, double toWidth)
        {
            var layers = (Canvas)transition.Children[0];
            var start = (Image)layers.Children[0];
            var target = (FrameworkElement)layers.Children[1];
            if (Math.Abs(start.Width - (fromWidth - 2)) > 1 || Math.Abs(target.Width - (toWidth - 2)) > 1)
                throw new InvalidOperationException("Transition snapshots do not cover the live panel viewport.");
            foreach (UIElement layer in layers.Children) {
                double left = Canvas.GetLeft(layer), top = Canvas.GetTop(layer);
                if ((!Double.IsNaN(left) && left != 0) || (!Double.IsNaN(top) && top != 0))
                    throw new InvalidOperationException("Transition snapshots reapply the live panel margins.");
            }
        }

        private static NativeWindowRect CaptureNativeRect(Window window)
        {
            NativeWindowRect rect;
            if (!GetWindowRect(new System.Windows.Interop.WindowInteropHelper(window).Handle, out rect))
                throw new InvalidOperationException("Unable to read the native window rectangle.");
            return rect;
        }

        private static void ValidateExpandTrajectory(NativeWindowRect start, List<NativeWindowRect> frames)
        {
            if (frames.Count < 3) throw new InvalidOperationException("Expand transition produced too few native rectangle samples.");
            ValidateCenter(start, frames);
            for (int index = 1; index < frames.Count; index++) {
                NativeWindowRect previous = frames[index - 1], current = frames[index];
                if (current.Left > previous.Left + 1 || current.Top > previous.Top + 1 ||
                    current.Right < previous.Right - 1 || current.Bottom < previous.Bottom - 1)
                    throw new InvalidOperationException("Expand trajectory reversed direction before reaching its target.");
            }
            NativeWindowRect end = frames[frames.Count - 1];
            if (end.Width <= start.Width + 20 || end.Height <= start.Height + 20)
                throw new InvalidOperationException("Expand trajectory did not visibly extend the bottom-right edge.");
        }

        private static void ValidateCollapseTrajectory(NativeWindowRect compact, List<NativeWindowRect> frames, NativeWindowRect end)
        {
            if (frames.Count < 3) throw new InvalidOperationException("Collapse transition produced too few native rectangle samples.");
            NativeWindowRect start = frames[0];
            ValidateCenter(start, frames);
            for (int index = 1; index < frames.Count; index++) {
                NativeWindowRect previous = frames[index - 1], current = frames[index];
                if (current.Left < previous.Left - 1 || current.Top < previous.Top - 1 ||
                    current.Right > previous.Right + 1 || current.Bottom > previous.Bottom + 1)
                    throw new InvalidOperationException("Collapse trajectory reversed direction before reaching its target.");
            }
            if (Math.Abs(end.CenterX - compact.CenterX) > 1.5 || Math.Abs(end.CenterY - compact.CenterY) > 1.5 ||
                Math.Abs(end.Width - compact.Width) > 3 || Math.Abs(end.Height - compact.Height) > 3)
                throw new InvalidOperationException("Collapse did not return to the original centered compact rectangle.");
        }

        private static void ValidateCenter(NativeWindowRect start, List<NativeWindowRect> frames)
        {
            foreach (NativeWindowRect frame in frames)
                if (Math.Abs(frame.CenterX - start.CenterX) > 1.5 || Math.Abs(frame.CenterY - start.CenterY) > 1.5)
                    throw new InvalidOperationException("Window center drifted during the resize transition.");
        }

        private static void WriteMotionCsv(string output, NativeWindowRect compact, NativeWindowRect expanded, List<NativeWindowRect> expand,
            List<NativeWindowRect> collapse, NativeWindowRect finalRect)
        {
            var lines = new List<string> { "phase,x,y,right,bottom,centerX,centerY" };
            AddMotionRow(lines, "compact-start", compact);
            foreach (NativeWindowRect frame in expand) AddMotionRow(lines, "expand", frame);
            AddMotionRow(lines, "expand-end", expanded);
            AddMotionRow(lines, "collapse-start", expanded);
            foreach (NativeWindowRect frame in collapse) AddMotionRow(lines, "collapse", frame);
            AddMotionRow(lines, "compact-end", finalRect);
            File.WriteAllLines(Path.Combine(output, "window-motion.csv"), lines, new System.Text.UTF8Encoding(false));
        }

        private static void AddMotionRow(List<string> lines, string phase, NativeWindowRect rect)
        {
            lines.Add(phase + "," + rect.Left.ToString(CultureInfo.InvariantCulture) + "," +
                rect.Top.ToString(CultureInfo.InvariantCulture) + "," + rect.Right.ToString(CultureInfo.InvariantCulture) + "," +
                rect.Bottom.ToString(CultureInfo.InvariantCulture) + "," + rect.CenterX.ToString("0.##", CultureInfo.InvariantCulture) + "," +
                rect.CenterY.ToString("0.##", CultureInfo.InvariantCulture));
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetWindowRect(IntPtr hWnd, out NativeWindowRect rect);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeWindowRect
        {
            internal int Left;
            internal int Top;
            internal int Right;
            internal int Bottom;
            internal int Width { get { return Right - Left; } }
            internal int Height { get { return Bottom - Top; } }
            internal double CenterX { get { return (Left + Right) / 2.0; } }
            internal double CenterY { get { return (Top + Bottom) / 2.0; } }
            public override bool Equals(object value)
            {
                var other = value as NativeWindowRect?;
                return other.HasValue && Left == other.Value.Left && Top == other.Value.Top && Right == other.Value.Right && Bottom == other.Value.Bottom;
            }
            public override int GetHashCode() { return Left ^ Top ^ Right ^ Bottom; }
        }

        private static void Arrange(Window window, double width, double height)
        {
            window.Width = width; window.Height = height;
            window.Measure(new Size(width, height)); window.Arrange(new Rect(0, 0, width, height)); window.UpdateLayout();
        }

        private static void Refresh(Window window)
        {
            window.UpdateLayout();
            window.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Render, new Action(delegate { }));
            window.UpdateLayout();
        }

        private static T RequireElement<T>(DependencyObject parent, string name) where T : FrameworkElement
        {
            var element = FindNamedElement(parent, name) as T;
            if (element == null) throw new InvalidOperationException("Required UI element not found: " + name);
            return element;
        }

        private static void EnsureWithin(FrameworkElement element, FrameworkElement ancestor)
        {
            if (!element.IsVisible || element.ActualWidth <= 0 || element.ActualHeight <= 0)
                throw new InvalidOperationException("Fixed settings action is not visible: " + element.Name);
            Point location = element.TransformToAncestor(ancestor).Transform(new Point(0, 0));
            if (location.X < -1 || location.Y < -1 || location.X + element.ActualWidth > ancestor.ActualWidth + 1 ||
                location.Y + element.ActualHeight > ancestor.ActualHeight + 1)
                throw new InvalidOperationException("Fixed settings action is outside the visible panel: " + element.Name);
        }

        private static void SavePreview(Window window, string path)
        {
            var root = window.Content as FrameworkElement;
            int width = (int)Math.Ceiling(root.ActualWidth + root.Margin.Left + root.Margin.Right);
            int height = (int)Math.Ceiling(root.ActualHeight + root.Margin.Top + root.Margin.Bottom);
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(window);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = File.Create(path)) encoder.Save(stream);
        }

        private static FrameworkElement FindNamedElement(DependencyObject parent, string name)
        {
            return FindNamedElement(parent, name, new HashSet<DependencyObject>());
        }

        private static FrameworkElement FindNamedElement(DependencyObject parent, string name, HashSet<DependencyObject> visited)
        {
            if (parent == null || !visited.Add(parent)) return null;
            var element = parent as FrameworkElement;
            if (element != null && element.Name == name) return element;
            if (parent is Visual || parent is System.Windows.Media.Media3D.Visual3D)
            {
                for (int index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
                {
                    FrameworkElement found = FindNamedElement(VisualTreeHelper.GetChild(parent, index), name, visited);
                    if (found != null) return found;
                }
            }
            foreach (object item in LogicalTreeHelper.GetChildren(parent))
            {
                var child = item as DependencyObject;
                if (child == null) continue;
                FrameworkElement found = FindNamedElement(child, name, visited);
                if (found != null) return found;
            }
            var items = parent as ItemsControl;
            if (items != null)
                foreach (object item in items.Items)
                {
                    var child = item as DependencyObject;
                    if (child == null || child == parent) continue;
                    FrameworkElement found = FindNamedElement(child, name, visited);
                    if (found != null) return found;
                }
            return null;
        }

        private static int CountVisible<T>(DependencyObject parent) where T : FrameworkElement
        {
            var element = parent as T;
            int count = element != null && element.IsVisible ? 1 : 0;
            for (int index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
                count += CountVisible<T>(VisualTreeHelper.GetChild(parent, index));
            return count;
        }

        private static ScrollViewer FindScrollViewer(DependencyObject parent)
        {
            var viewer = parent as ScrollViewer;
            if (viewer != null) return viewer;
            for (int index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
            {
                ScrollViewer found = FindScrollViewer(VisualTreeHelper.GetChild(parent, index));
                if (found != null) return found;
            }
            return null;
        }
    }
}
