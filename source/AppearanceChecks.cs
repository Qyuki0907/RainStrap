using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RainStrap
{
    internal static class AppearanceChecks
    {
        internal static void Run(string fixture, List<string> results)
        {
            var defaults = new AppearanceOptions(); defaults.Validate();
            Check(defaults.Volume == 0 && defaults.PauseMinimized && defaults.Speed == 100 && defaults.BackgroundKind == "None", "视频默认关闭、静音、正常速度且最小化暂停", results);
            foreach (Action<AppearanceOptions> invalidate in new Action<AppearanceOptions>[] {
                value => value.PrimaryButtonColor = "#Z12345", value => value.PrimaryButtonOpacity = -1, value => value.TextOpacity = Double.NaN, value => value.AccentTextOpacity = 101,
                value => value.Speed = 0, value => value.Volume = 101, value => value.TintOpacity = Double.NaN,
                value => value.Blur = Double.PositiveInfinity, value => value.Hue = 181, value => value.StartColor = "invalid",
                value => value.Fit = "invalid", value => value.BackgroundKind = "Web" }) {
                var invalid = defaults.Clone(); invalidate(invalid); bool rejected = false;
                try { invalid.Validate(); } catch (InvalidDataException) { rejected = true; }
                Check(rejected, "拒绝无效颜色、播放或透明参数", results);
            }
            foreach (string theme in new[] { "Rain", "Acrylic", "Mica", "Dark", "Ocean", "Lavender", "Custom" }) {
                var palette = AppearancePalette.Create(theme, defaults);
                Check(AppearancePalette.ContrastRatio(palette.Accent, palette.AccentInk) >= 4.5 &&
                    AppearancePalette.ContrastRatio(palette.Input, palette.Ink) >= 4.5 &&
                    AppearancePalette.ContrastRatio(palette.Surface, palette.Muted) >= 4.5,
                    theme + " 主按钮、输入文字和说明文字对比度达到 4.5", results);
            }
            var settings = new AppearanceOptions { StartColor = "#112233", EndColor = "#334455", AccentColor = "#66AADD", TintOpacity = 49, CardOpacity = 67,
                BackgroundKind = "Video", VideoPath = Path.Combine(fixture, "sample.mp4"), Volume = 23, Speed = 135, Fit = "Contain", Flip = true,
                Filter = L10n.T("Cool"), Brightness = 61, Contrast = 65, Saturation = 73, Hue = -31, MediaOpacity = 81, Zoom = 125, OffsetX = -12,
                OffsetY = 34, Blur = 6, Dim = 28, PauseMinimized = false, PauseInGame = true };
            var preferences = new LauncherPreferences { AppearanceTheme = "Custom", Appearance = settings };
            string folder = Path.Combine(fixture, "appearance-preferences"); PreferencesStore.Save(preferences, folder);
            var json = new JavaScriptSerializer();
            var detailed = settings.Clone(); detailed.OverrideSurfaces = true; detailed.GradientEnabled = false; detailed.NativeGlass = false;
            detailed.FrontColor = "#203040"; detailed.TextColor = "#EEDDCC"; detailed.ButtonColor = "#305070"; detailed.GlassOpacity = 32; detailed.ButtonOpacity = 65; detailed.ControlRadius = 21;
            detailed.PrimaryButtonColor = "#8255BB"; detailed.PrimaryButtonOpacity = 63; detailed.TextOpacity = 93; detailed.AccentOpacity = 81;
            detailed.Validate(); var detailedPalette = AppearancePalette.Create("Custom", detailed);
            Check(detailedPalette.Start == detailedPalette.End && detailedPalette.Ink == AppearancePalette.Parse(detailed.TextColor) && detailedPalette.Surface == AppearancePalette.Parse(detailed.FrontColor), "自定义前置层、文字和关闭渐变准确应用", results);
            string detailedFolder = Path.Combine(fixture, "surface-options"); PreferencesStore.Save(new LauncherPreferences { Appearance = detailed, AppearanceTheme = "Custom" }, detailedFolder);
            Check(json.Serialize(PreferencesStore.Load(detailedFolder).Appearance) == json.Serialize(detailed), "全部客制化颜色、材质、透明度和圆角保存往返一致", results);
            var legacy = json.Deserialize<AppearanceOptions>("{\"StartColor\":\"#102030\",\"CardOpacity\":70}"); legacy.Validate();
            Check(!legacy.OverrideSurfaces && legacy.GradientEnabled && legacy.NativeGlass && legacy.ButtonOpacity == 100 && legacy.PrimaryButtonColor == legacy.AccentColor && legacy.PrimaryButtonOpacity == 100 && legacy.TextOpacity == 100, "旧主题缺少新增字段时保留自动配色与默认材质", results);
            var bounded = ThemeDockWindow.DockBounds(new Rect(1400, 600, 500, 500), new Rect(0, 0, 1920, 1080), 370, 720);
            var leftMonitor = ThemeDockWindow.DockBounds(new Rect(-1700, 100, 900, 720), new Rect(-1920, 0, 1920, 1080), 370, 720);
            Check(bounded.Right <= 1920 && bounded.Bottom <= 1080 && leftMonitor.Left == -790, "侧面板屏幕边界与负坐标副屏定位", results);
            foreach (Action<AppearanceOptions> invalidSurface in new Action<AppearanceOptions>[] { value => value.FrontColor = "invalid", value => value.ButtonOpacity = 101, value => value.ControlRadius = -1 }) {
                var candidate = detailed.Clone(); invalidSurface(candidate); bool rejected = false; try { candidate.Validate(); } catch (InvalidDataException) { rejected = true; }
                Check(rejected, "客制化参数拒绝无效颜色或越界数值", results);
            }
            Check(json.Serialize(PreferencesStore.Load(folder).Appearance) == json.Serialize(settings), "全部颜色、视频、调色及暂停参数保存读取一致", results);
            string old = Path.Combine(fixture, "appearance-legacy"); Directory.CreateDirectory(old);
            File.WriteAllText(Path.Combine(old, "preferences.json"), "{\"BackgroundImage\":\"C:\\\\legacy.png\",\"AppearanceTheme\":\"Dark\"}");
            var migrated = PreferencesStore.Load(old);
            Check(migrated.Appearance.BackgroundKind == "Image" && migrated.Appearance.Volume == 0 && migrated.AppearanceTheme == "Dark", "旧版图片背景与主题自动迁移", results);
            string previous = AppearancePresetStore.Root; AppearancePresetStore.Root = Path.Combine(fixture, "appearance-presets");
            try {
                var preset = new AppearancePreset { Theme = "Custom", Font = "Segoe UI", Angle = 90, Image = "", Options = settings };
                AppearancePresetStore.Save("测试外观", preset);
                Check(AppearancePresetStore.Names().Length == 1 && json.Serialize(AppearancePresetStore.Load("测试外观")) == json.Serialize(preset), "命名外观方案保存、枚举和载入一致", results);
                preset.Options.Volume = 8; AppearancePresetStore.Save("测试外观", preset);
                Check(AppearancePresetStore.Load("测试外观").Options.Volume == 8 && Directory.GetFiles(AppearancePresetStore.Root).Length >= 2, "覆盖外观方案采用原子替换并保留备份", results);
                bool rejected = false; try { AppearancePresetStore.Save("../escape", preset); } catch (ArgumentException) { rejected = true; }
                Check(rejected, "方案名称拒绝目录穿越", results);
            }
            finally { AppearancePresetStore.Root = previous; }
        }

        private static void Check(bool condition, string message, List<string> results)
        {
            if (!condition) throw new InvalidOperationException("外观检查失败：" + message);
            results.Add("PASS " + message);
        }
    }

    internal static partial class UiSmoke
    {
        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendDockMotionMessage(IntPtr handle, int message, IntPtr first, IntPtr second);
        private static void CheckColorPickers(RainStrapWindow window, ThemeDockWindow dock, string output, List<string> results)
        {
            var scroll = RequireElement<ScrollViewer>(dock, "ThemeDockScroll"); scroll.ScrollToTop(); Refresh(dock);
            var editor = RequireElement<ColorEditor>(dock, "CustomStartColor");
            if (editor.IsPickerOpen || editor.ActualHeight > 45) throw new InvalidOperationException("Color row is not initially compact.");
            SavePreview(dock, Path.Combine(output, "preview-color-rows.png"));
            RequireElement<Button>(dock, "CustomStartColorToggle").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(180); Refresh(dock);
            var square = RequireElement<Grid>(dock, "CustomStartColorPlane");
            if (!editor.IsPickerOpen || square.ActualWidth < 180 || square.ActualHeight != 136) throw new InvalidOperationException("Color plane did not expand within the picker.");
            editor.PickPlane(new Point(square.ActualWidth, square.ActualHeight / 2));
            RequireElement<Slider>(dock, "CustomStartColorHue").Value = 0;
            if (editor.Hex != "#FF0000") throw new InvalidOperationException("Plane/hue selection did not synchronize RGB and hex.");
            var red = RequireElement<TextBox>(dock, "CustomStartColorRed"); red.Text = "128";
            red.RaiseEvent(new System.Windows.Input.KeyboardFocusChangedEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, Environment.TickCount, red, null) { RoutedEvent = UIElement.LostKeyboardFocusEvent });
            if (editor.Hex != "#800000" || RequireElement<TextBox>(dock, "CustomStartColorHex").Text != "#800000") throw new InvalidOperationException("RGB input did not synchronize the color.");
            red.Text = "999"; red.RaiseEvent(new System.Windows.Input.KeyboardFocusChangedEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, Environment.TickCount, red, null) { RoutedEvent = UIElement.LostKeyboardFocusEvent });
            if (editor.Hex != "#800000" || red.Text != "128") throw new InvalidOperationException("Invalid RGB input changed valid color.");
            var hex = RequireElement<TextBox>(dock, "CustomStartColorHex"); hex.Text = "#4A8FCE"; hex.RaiseEvent(new System.Windows.Input.KeyboardFocusChangedEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, Environment.TickCount, red, null) { RoutedEvent = UIElement.LostKeyboardFocusEvent });
            RequireElement<Slider>(dock, "TintOpacity").Value = 63; PumpDispatcher(100); Refresh(dock);
            if (RequireElement<Slider>(dock, "CustomEndTintOpacity").Value != 63 || ((AppearanceOptions)AppearanceCall(window, "ReadAppearanceOptions")).StartColor != "#4A8FCE") throw new InvalidOperationException("Picker did not preview hex/opacity changes.");
            EnsureWithin(red, (FrameworkElement)dock.Content); EnsureWithin(hex, (FrameworkElement)dock.Content);
            SavePreview(dock, Path.Combine(output, "preview-color-picker.png"));
            RequireElement<Button>(dock, "CustomStartColorToggle").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(dock);
            if (editor.IsPickerOpen || editor.ActualHeight > 45) throw new InvalidOperationException("Picker did not collapse back to one row.");
            results.Add("PASS Compact color rows expand to a bounded RGB/color plane with synchronized hex/HSL/opacity and reject invalid input");
            var options = (AppearanceOptions)AppearanceCall(window, "ReadAppearanceOptions");
            options.OverrideSurfaces = true; options.PrimaryButtonColor = "#8A51C0"; options.PrimaryButtonOpacity = 67;
            options.ButtonColor = "#CDEADB"; options.ButtonOpacity = 83; options.AccentColor = "#1566BB";
            AppearanceCall(window, "LoadAppearanceOptions", options); AppearanceCall(window, "ApplyAppearance"); Refresh(window);
            var primary = RequireElement<Button>(window, "LaunchGameButton"); var secondary = RequireElement<Button>(window, "OpenSettingsButton");
            var blue = ((SolidColorBrush)primary.Background).Color; var white = ((SolidColorBrush)secondary.Background).Color;
            if (blue.R != 138 || blue.A != (byte)Math.Round(67 * 2.55) || white.R != 205 || white.A != (byte)Math.Round(83 * 2.55) || ((SolidColorBrush)window.Resources["PanelAccent"]).Color.R != 21) throw new InvalidOperationException("Primary/secondary buttons are not independent from accent and each other.");
            var primaryHex = RequireElement<TextBox>(dock, "DockPrimaryButtonColorHex"); primaryHex.Text = "#387AAB"; primaryHex.RaiseEvent(new System.Windows.Input.KeyboardFocusChangedEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, Environment.TickCount, red, null) { RoutedEvent = UIElement.LostKeyboardFocusEvent });
            RequireElement<Slider>(dock, "DockPrimaryButtonOpacity").Value = 72; PumpDispatcher(100);
            if (((SolidColorBrush)primary.Background).Color.R != 56 || ((SolidColorBrush)secondary.Background).Color != white || ((SolidColorBrush)RequireElement<Button>(dock, "DockSaveCurrent").Background).Color != white) throw new InvalidOperationException("Editing primary also changed secondary, or dock actions did not share secondary colors.");
            results.Add("PASS Primary and secondary button backgrounds and opacity preview independently while the accent is preserved");
            AssertPrimarySliderThumb(RequireElement<Slider>(dock, "CustomStartColorHue"), window.Resources["PanelPrimary"]);
            AssertPrimarySliderThumb(RequireElement<Slider>(window, "BackgroundBrightness"), window.Resources["PanelPrimary"]);
            results.Add("PASS Launcher and detached color-picker slider thumbs follow primary-button color and opacity independently from the accent");
        }

        private static void AssertPrimarySliderThumb(Slider slider, object expected)
        {
            slider.ApplyTemplate(); var track = slider.Template.FindName("PART_Track", slider) as Track;
            if (track == null || track.Thumb == null) throw new InvalidOperationException("Slider thumb missing.");
            track.Thumb.ApplyTemplate();
            var ink = Descendants(track.Thumb).OfType<Border>().Select(border => border.Background)
                .Concat(Descendants(track.Thumb).OfType<System.Windows.Shapes.Shape>().Select(shape => shape.Fill)).OfType<SolidColorBrush>().FirstOrDefault();
            var wanted = expected as SolidColorBrush;
            if (ink == null || wanted == null || ink.Color != wanted.Color) throw new InvalidOperationException("Slider thumb does not use primary-button color/opacity: " + slider.Name);
        }

        private static void CheckThemeDock(RainStrapWindow window, ThemeDockWindow dock, string output, List<string> results)
        {
            CheckColorPickers(window, dock, output, results);
            var options = (AppearanceOptions)AppearanceCall(window, "ReadAppearanceOptions");
            options.OverrideSurfaces = true; options.ButtonColor = "#314768"; options.ButtonTextColor = "#FAEEDD"; options.TextColor = "#E8EFF8"; options.FrontColor = "#243348";
            options.GlassColor = "#92ACDD"; options.GlassOpacity = 24; options.ButtonOpacity = 74; options.InputOpacity = 85; options.BorderOpacity = 48; options.ControlRadius = 20; options.GradientEnabled = false; options.NativeGlass = true; options.BackgroundKind = "None";
            AppearanceCall(window, "LoadAppearanceOptions", options); AppearanceCall(window, "ApplyAppearance"); Refresh(window); Refresh(dock);
            var background = (SolidColorBrush)window.Resources["PanelButton"]; var ink = (SolidColorBrush)window.Resources["PanelButtonInk"];
            var button = RequireElement<Button>(window, "ChooseBackgroundVideo");
            if (background.Color.R != 49 || background.Color.A != (byte)Math.Round(74 * 2.55) || ink.Color != AppearancePalette.Parse("#FAEEDD") || ((SolidColorBrush)button.Foreground).Color != ink.Color || ((CornerRadius)window.Resources["ControlRadius"]).TopLeft != 20)
                throw new InvalidOperationException("Custom layer colors, alpha or button text failed to bind.");
            RequireElement<Slider>(dock, "DockGlassOpacity").Value = 38; PumpDispatcher(100);
            if (((AppearanceOptions)AppearanceCall(window, "ReadAppearanceOptions")).GlassOpacity != 38) throw new InvalidOperationException("Dock slider failed to preview.");
            var scroll = RequireElement<ScrollViewer>(dock, "ThemeDockScroll"); scroll.ScrollToVerticalOffset(650); PumpDispatcher(100); Refresh(dock);
            SavePreview(dock, Path.Combine(output, "preview-theme-dock-layers.png"));
            EnsureWithin(RequireElement<Button>(dock, "DockSaveCurrent"), (FrameworkElement)dock.Content);
            double oldLeft = window.Left, oldTop = window.Top;
            try {
                window.Left = 60; window.Top = 60; PumpDispatcher(100); double firstLeft = dock.Left;
                window.Left += 20; PumpDispatcher(100);
                if (Math.Abs(dock.Left - firstLeft - 20) > 1) throw new InvalidOperationException("Dock failed to follow its owner.");
                var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                int sizeChanges = 0; SizeChangedEventHandler countSize = delegate { sizeChanges++; }; dock.SizeChanged += countSize;
                var times = new List<double>();
                var font = RequireElement<ComboBox>(window, "LauncherFontInput"); font.IsDropDownOpen = true; PumpDispatcher(80);
                SendDockMotionMessage(handle, 0x0231, IntPtr.Zero, IntPtr.Zero);
                try {
                    if (font.IsDropDownOpen) throw new InvalidOperationException("Entering native drag did not close dropdown.");
                    if (!window.NativeDragActive || !window.DragMaterialSuspended || !(((Panel)window.Content).Background is LinearGradientBrush)) throw new InvalidOperationException("Native drag did not suspend costly glass rendering.");
                    for (int step = 0; step < 80; step++) {
                        var elapsed = System.Diagnostics.Stopwatch.StartNew();
                        window.Left = 80 + step % 20; window.Top = 60 + step % 10;
                        elapsed.Stop(); times.Add(elapsed.Elapsed.TotalMilliseconds);
                        if (Math.Abs(dock.Left - firstLeft - (window.Left - 60)) > 1 || Math.Abs(dock.Top - window.Top) > 1)
                            throw new InvalidOperationException("Dock did not follow synchronously inside the native drag loop.");
                    }
                }
                finally { SendDockMotionMessage(handle, 0x0232, IntPtr.Zero, IntPtr.Zero); dock.SizeChanged -= countSize; }
                if (window.NativeDragActive || window.DragMaterialSuspended) throw new InvalidOperationException("Release left suspended material.");
                var released = CaptureNativeRect(dock); var ownerReleased = CaptureNativeRect(window);
                PumpDispatcher(350);
                if (!released.Equals(CaptureNativeRect(dock)) || !ownerReleased.Equals(CaptureNativeRect(window))) throw new InvalidOperationException("Windows continued moving after release.");
                if (!((AppearanceOptions)AppearanceCall(window, "ReadAppearanceOptions")).NativeGlass) throw new InvalidOperationException("Drag altered saved glass preference.");
                PumpDispatcher(80);
                if (sizeChanges != 0 || Math.Abs(dock.Top - window.Top) > 1) throw new InvalidOperationException("Pure drag caused dock resize or lost alignment.");
                times.Sort(); File.WriteAllText(Path.Combine(output, "dock-motion-timing.txt"), "80 synthetic native-drag position pairs; no resize events. Median ms: " + times[40].ToString("0.000") + "; p95 ms: " + times[76].ToString("0.000") + ". Includes synchronous window movement, not measured mouse-to-display latency.");
                results.Add("PASS Native drag suspends glass; all 80 position pairs follow synchronously without pumping a dispatcher timer; release restores material with no subsequent movement");
                window.WindowState = WindowState.Minimized; PumpDispatcher(100); if (dock.IsVisible) throw new InvalidOperationException("Dock remained visible when owner minimized.");
                window.WindowState = WindowState.Normal; PumpDispatcher(400); if (!dock.IsVisible) throw new InvalidOperationException("Dock did not restore with owner.");
            }
            finally { window.WindowState = WindowState.Normal; window.Left = oldLeft; window.Top = oldTop; }
            dock.HideAnimated(); dock.Open(); PumpDispatcher(380);
            if (!dock.IsVisible || Math.Abs(dock.Opacity - 1) > .001 || !((FrameworkElement)dock.Content).RenderTransform.Value.IsIdentity) throw new InvalidOperationException("Rapid dock reopen left animation residue.");
            dock.HideAnimated(); PumpDispatcher(260); if (dock.IsVisible) throw new InvalidOperationException("Dock failed to close after its transition.");
            dock.Open(); PumpDispatcher(360);
            var theme = RequireElement<ComboBox>(window, "AppearanceInput"); theme.SelectedIndex = 0; PumpDispatcher(260);
            if (dock.IsVisible) throw new InvalidOperationException("Preset theme left the custom editor open.");
            theme.SelectedIndex = 6; PumpDispatcher(360);
            if (!dock.IsVisible) throw new InvalidOperationException("Selecting custom did not reopen its editor.");
            results.Add("PASS Theme dock previews layer colors/alpha/button text/radius, follows owner, hides/restores with minimize, and handles interrupted transitions without residue");
            CheckLaunchPanelAppearance(window, dock, output, results);
        }

        private static void CheckLaunchPanelAppearance(RainStrapWindow window, ThemeDockWindow dock, string output, List<string> results)
        {
            var theme = RequireElement<ComboBox>(window, "AppearanceInput");
            var expander = RequireElement<Expander>(dock, "DockLaunchPanelSection");
            var preview = RequireElement<LaunchPanelView>(dock, "LaunchPanelPreview");
            var compact = RequireElement<LaunchPanelView>(window, "CompactPanel");
            var settingsRain = RequireElement<RainGlass>(window, "SettingsRainGlass");
            var navigationDivider = RequireElement<Border>(window, "SettingsNavigationDivider");
            var backgroundRain = RequireElement<CheckBox>(dock, "DockBackgroundRain");
            var initial = (AppearanceOptions)AppearanceCall(window, "ReadAppearanceOptions");
            var saved = PreferencesStore.Load();
            try {
                if (expander.IsExpanded || preview.Rain.IsAnimating || compact.Rain.IsAnimating)
                    throw new InvalidOperationException("Hidden launch panel rain kept running.");
                if (backgroundRain.IsChecked == true || settingsRain.IsVisible || settingsRain.IsAnimating || !navigationDivider.IsVisible)
                    throw new InvalidOperationException("Background rain should default to off.");
                theme.SelectedIndex = 3; AppearanceCall(window, "ApplyAppearance");
                var darkSurface = (LinearGradientBrush)compact.Background;
                if (darkSurface.GradientStops[0].Color != AppearancePalette.Parse("#131C2E"))
                    throw new InvalidOperationException("The dark preset did not reach the launch panel.");
                theme.SelectedIndex = 0; AppearanceCall(window, "ApplyAppearance");
                dock.Open(); expander.IsExpanded = true; Refresh(dock); PumpDispatcher(460);
                RequireElement<ScrollViewer>(dock, "ThemeDockScroll").ScrollToTop(); Refresh(dock); PumpDispatcher(80);
                var rainSurface = (LinearGradientBrush)preview.Background;
                if (rainSurface.GradientStops[0].Color != AppearancePalette.Parse("#E5EDF8") ||
                    ((SolidColorBrush)preview.LaunchButton.Background).Color != AppearancePalette.Parse("#5B81D3"))
                    throw new InvalidOperationException("The thumbnail did not use the Rain Strap preset.");
                if (SystemParameters.ClientAreaAnimation && (!preview.Rain.IsAnimating || preview.Rain.Elapsed <= 0 || compact.Rain.IsAnimating))
                    throw new InvalidOperationException("Only the visible preview should advance.");
                SavePreview(dock, Path.Combine(output, "preview-launch-panel-editor.png"));
                backgroundRain.IsChecked = true; Refresh(window);
                if (!settingsRain.IsVisible || navigationDivider.IsVisible || settingsRain.IsHitTestVisible)
                    throw new InvalidOperationException("Background rain did not appear behind the settings navigation.");
                double elapsed = settingsRain.Elapsed;
                PumpDispatcher(120);
                if (SystemParameters.ClientAreaAnimation && (!settingsRain.IsAnimating || settingsRain.Elapsed <= elapsed))
                    throw new InvalidOperationException("The settings background rain did not animate.");
                Arrange(window, RainStrapWindow.ExpandedWidth, RainStrapWindow.ExpandedHeight);
                window.SelectSettingsPage("extensions"); Refresh(window);
                SavePreview(window, Path.Combine(output, "preview-settings-background-rain.png"));
                window.SelectSettingsPage("appearance"); Arrange(window, RainStrapWindow.ExpandedWidth, RainStrapWindow.ExpandedHeight);
                window.WindowState = WindowState.Minimized; PumpDispatcher(100);
                if (preview.Rain.IsAnimating || settingsRain.IsAnimating) throw new InvalidOperationException("Rain kept running while minimized.");
                window.WindowState = WindowState.Normal; PumpDispatcher(360);
                RequireElement<Slider>(dock, "DockLaunchPanelRainSize").Value = 144;
                RequireElement<Slider>(dock, "DockLaunchPanelRainSpeed").Value = 65;
                var fonts = RequireElement<ComboBox>(dock, "DockLaunchPanelFont");
                var selected = fonts.Items.OfType<LauncherFontChoice>().First(item => item.Id == "Consolas");
                fonts.SelectedItem = selected;
                AppearanceCall(window, "EditSurface", "LaunchPanelButtonColor", "#8A51C0");
                Refresh(dock);
                if (theme.SelectedIndex != 0 || ((SolidColorBrush)preview.LaunchButton.Background).Color != AppearancePalette.Parse("#8A51C0") ||
                    ((SolidColorBrush)compact.Resources["PanelPrimary"]).Color != AppearancePalette.Parse("#8A51C0") ||
                    !Object.ReferenceEquals(System.Windows.Documents.TextElement.GetFontFamily(preview),
                        System.Windows.Documents.TextElement.GetFontFamily(compact)))
                    throw new InvalidOperationException("Launch panel edits did not apply live to both views.");
                var updated = (AppearanceOptions)AppearanceCall(window, "ReadAppearanceOptions");
                if (updated.LaunchPanelFont != "Consolas" || updated.LaunchPanelRainSize != 144 || updated.LaunchPanelRainSpeed != 65)
                    throw new InvalidOperationException("Launch panel controls did not update their draft.");
                AppearanceCall(window, "SaveAppearanceOnly");
                var restored = PreferencesStore.Load().Appearance;
                if (!restored.BackgroundRain || !restored.LaunchPanelCustomColors || restored.LaunchPanelFont != "Consolas" ||
                    restored.LaunchPanelRainSize != 144 || restored.LaunchPanelRainSpeed != 65 || restored.LaunchPanelButtonColor != "#8A51C0")
                    throw new InvalidOperationException("Launch panel preferences did not round-trip.");
                backgroundRain.IsChecked = false; Refresh(window);
                if (settingsRain.IsVisible || settingsRain.IsAnimating || !navigationDivider.IsVisible)
                    throw new InvalidOperationException("The original sidebar did not return after turning rain off.");
                expander.IsExpanded = false; Refresh(dock);
                if (preview.Rain.IsAnimating) throw new InvalidOperationException("Preview rain kept running after collapse.");
            }
            finally {
                window.WindowState = WindowState.Normal;
                expander.IsExpanded = false;
                PreferencesStore.Save(saved);
                theme.SelectedIndex = 6;
                AppearanceCall(window, "LoadAppearanceOptions", initial);
                AppearanceCall(window, "ApplyAppearance");
            }
            results.Add("PASS Launch panel previews Rain and Dark palettes, shares custom colors/font, persists motion settings and pauses collapsed rain");
            results.Add("PASS Sidebar rain toggles live, keeps navigation interactive, pauses when minimized, and saves with the appearance");
        }
        private static object AppearanceCall(RainStrapWindow window, string method, params object[] args)
        {
            return typeof(RainStrapWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(window, args);
        }

        private static void CheckAppearance(RainStrapWindow window, string output, List<string> results)
        {
            var theme = RequireElement<ComboBox>(window, "AppearanceInput");
            var font = RequireElement<ComboBox>(window, "LauncherFontInput"); AppearanceCall(window, "SelectLauncherFont", LauncherFonts.DefaultId);
            var scroll = RequireElement<ScrollViewer>(window, "SettingsScroll");
            Arrange(window, 960, 720);
            foreach (int index in new[] { 3, 1 }) {
                theme.SelectedIndex = index; PumpDispatcher(100); Refresh(window); scroll.ScrollToTop(); Refresh(window);
                var button = RequireElement<Button>(window, "ChooseBackgroundImage");
                var foreground = button.Foreground as SolidColorBrush; var background = button.Background as SolidColorBrush;
                if (foreground == null || background == null || AppearancePalette.ContrastRatio(foreground.Color, background.Color) < 4.5)
                    throw new InvalidOperationException("Theme button contrast failed.");
                if (index == 3) {
                    theme.IsDropDownOpen = true; PumpDispatcher(100); Refresh(window);
                    var popup = theme.Template.FindName("PART_Popup", theme) as Popup;
                    var popupBorder = popup == null || popup.Child == null ? null : FindFirstBorder(popup.Child);
                    if (popupBorder == null || AppearancePalette.Luminance(((SolidColorBrush)popupBorder.Background).Color) > .2)
                        throw new InvalidOperationException("Dark dropdown still uses a bright surface.");
                    theme.IsDropDownOpen = false;
                }
                SavePreview(window, Path.Combine(output, index == 3 ? "preview-appearance-dark.png" : "preview-appearance-acrylic.png"));
            }
            results.Add("PASS Dark and Acrylic buttons retain readable contrast; dark dropdown uses matching surface");
            theme.SelectedIndex = 6; PumpDispatcher(360); Refresh(window);
            var dock = window.ThemeDock;
            if (dock == null || !dock.IsVisible || dock.Owner != window) throw new InvalidOperationException("Custom theme did not open its owned color panel.");
            var custom = RequireElement<Expander>(dock, "CustomThemeSection");
            if (!custom.IsExpanded) throw new InvalidOperationException("Custom theme did not reveal color controls.");
            var hue = RequireElement<Slider>(dock, "CustomStartColorHue");
            hue.Value = 220; RequireElement<Slider>(dock, "TintOpacity").Value = 58;
            RequireElement<Slider>(dock, "CardOpacity").Value = 76; PumpDispatcher(120); Refresh(window);
            string color = RequireElement<TextBox>(dock, "CustomStartColorHex").Text;
            if (color.Length != 7 || (int)((ComboBoxItem)theme.SelectedItem).Tag != 6)
                throw new InvalidOperationException("Color slider failed to update custom hex.");
            var options = (AppearanceOptions)AppearanceCall(window, "ReadAppearanceOptions");
            if (options.TintOpacity != 58 || options.CardOpacity != 76 || options.StartColor != color)
                throw new InvalidOperationException("Custom slider values were not captured.");
            custom.BringIntoView(); PumpDispatcher(100); Refresh(window);
            SavePreview(window, Path.Combine(output, "preview-appearance-custom.png"));
            SavePreview(dock, Path.Combine(output, "preview-theme-dock.png"));
            string previous = AppearancePresetStore.Root; AppearancePresetStore.Root = Path.Combine(output, "appearance-ui-presets");
            try {
                RequireElement<TextBox>(window, "AppearancePresetName").Text = "UI fixture";
                RequireElement<Button>(window, "SaveAppearancePreset").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                hue.Value = 30; RequireElement<Slider>(dock, "TintOpacity").Value = 24; PumpDispatcher(80);
                RequireElement<Button>(window, "LoadAppearancePreset").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(100); Refresh(window);
                if (RequireElement<TextBox>(dock, "CustomStartColorHex").Text != color || RequireElement<Slider>(dock, "TintOpacity").Value != 58)
                    throw new InvalidOperationException("Saved appearance did not restore color and opacity.");
            }
            finally { AppearancePresetStore.Root = previous; }
            results.Add("PASS Custom color/opacity sliders preview and named preset buttons restore values in isolated storage");
            var darkOptions = new AppearanceOptions { StartColor = "#102033", EndColor = "#243749", AccentColor = "#B2D5F1", CardOpacity = 68 };
            AppearanceCall(window, "LoadAppearanceOptions", darkOptions); AppearanceCall(window, "ApplyAppearance"); Refresh(window);
            var customButton = RequireElement<Button>(window, "ChooseBackgroundVideo");
            if (AppearancePalette.ContrastRatio(((SolidColorBrush)customButton.Foreground).Color, ((SolidColorBrush)customButton.Background).Color) < 4.5)
                throw new InvalidOperationException("Dark custom colors did not switch control foregrounds.");
            var header = custom.Template.FindName("HeaderToggle", custom) as ToggleButton;
            if (header == null || AppearancePalette.Luminance(((SolidColorBrush)header.Foreground).Color) > .5)
                throw new InvalidOperationException("Custom dark expander header is not readable.");
            results.Add("PASS Custom dark colors adapt main controls while the detached editor retains readable fixed colors");
            CheckThemeDock(window, dock, output, results);
            AppearanceCall(window, "LoadAppearanceOptions", options); AppearanceCall(window, "ApplyAppearance"); Refresh(window);
            custom.IsExpanded = false; var controls = RequireElement<Expander>(window, "BackgroundAdjustments"); controls.IsExpanded = true;
            dock.HideAnimated(); PumpDispatcher(240);
            controls.BringIntoView(); PumpDispatcher(100); Refresh(window);
            SavePreview(window, Path.Combine(output, "preview-appearance-media-controls.png"));
            var shader = new BackgroundColorEffect(); shader.Configure(new AppearanceOptions { Brightness = 70, Hue = 30, Filter = L10n.T("Cool") });
            var testSurface = new Border { Width = 32, Height = 32, Background = Brushes.Red, Effect = shader };
            testSurface.Measure(new Size(32, 32)); testSurface.Arrange(new Rect(0, 0, 32, 32)); testSurface.UpdateLayout();
            var rendered = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32); rendered.Render(testSurface);
            byte[] pixel = new byte[4]; rendered.CopyPixels(new Int32Rect(16, 16, 1, 1), pixel, 4, 0);
            if (pixel[3] == 0 || pixel[0] == 0 && pixel[1] == 0 && pixel[2] == 255)
                throw new InvalidOperationException("Background color shader did not change the rendered pixel.");
            results.Add("PASS Embedded color shader renders an adjusted pixel with brightness, hue and cool filter");
            CheckBackgroundVideo(window, output, results);
            controls.IsExpanded = false; custom.IsExpanded = false;
            theme.SelectedIndex = 0; PumpDispatcher(100); scroll.ScrollToTop(); Refresh(window);
            CheckFontsAndFrame(window, output, results);
        }

        private static Border FindFirstBorder(DependencyObject element)
        {
            var border = element as Border; if (border != null) return border;
            for (int index = 0; index < VisualTreeHelper.GetChildrenCount(element); index++) {
                var found = FindFirstBorder(VisualTreeHelper.GetChild(element, index)); if (found != null) return found;
            }
            return null;
        }

        private static void CheckBackgroundVideo(RainStrapWindow window, string output, List<string> results)
        {
            string path = Path.Combine(output, "appearance-fixture.mp4");
            if (!File.Exists(path)) { results.Add("INFO Video playback fixture absent; actual decoding check skipped."); return; }
            var options = new AppearanceOptions { BackgroundKind = "Video", VideoPath = path, Speed = 150 };
            AppearanceCall(window, "LoadAppearanceOptions", options); AppearanceCall(window, "ApplyAppearance");
            var video = RequireElement<MediaElement>(window, "BackgroundVideoLayer");
            for (int attempt = 0; attempt < 50 && (!video.NaturalDuration.HasTimeSpan || video.NaturalVideoWidth == 0); attempt++) PumpDispatcher(200);
            if (!video.NaturalDuration.HasTimeSpan || video.NaturalVideoWidth == 0)
                throw new InvalidOperationException("Video fixture could not be decoded: " + RequireElement<TextBlock>(window, "AppearanceStatus").Text);
            TimeSpan first = video.Position; PumpDispatcher(600);
            if (video.Position <= first || video.Volume != 0 || Math.Abs(video.SpeedRatio - 1.5) > .01)
                throw new InvalidOperationException("Video playback did not advance or honor speed/mute settings.");
            SavePreview(window, Path.Combine(output, "preview-appearance-video.png"));
            RequireElement<Button>(window, "ToggleBackgroundPlayback").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(200);
            TimeSpan paused = video.Position; PumpDispatcher(400);
            if (Math.Abs((video.Position - paused).TotalMilliseconds) > 100) throw new InvalidOperationException("Manual video pause failed.");
            RequireElement<Button>(window, "ToggleBackgroundPlayback").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(300);
            window.WindowState = WindowState.Minimized; PumpDispatcher(300); paused = video.Position; PumpDispatcher(400);
            if (Math.Abs((video.Position - paused).TotalMilliseconds) > 100) throw new InvalidOperationException("Minimized video did not pause.");
            window.WindowState = WindowState.Normal; PumpDispatcher(300);
            video.Position = video.NaturalDuration.TimeSpan - TimeSpan.FromMilliseconds(250); PumpDispatcher(1100);
            if (video.Position.TotalSeconds > 3) throw new InvalidOperationException("Video failed to loop after reaching the end.");
            options.Filter = L10n.T("Grayscale"); options.Flip = true; options.Zoom = 125; options.Volume = 12;
            AppearanceCall(window, "LoadAppearanceOptions", options); AppearanceCall(window, "ApplyAppearance"); PumpDispatcher(100);
            var visual = RequireElement<Grid>(window, "BackgroundMediaVisual");
            if (visual.Effect == null || visual.RenderTransform.Value.M11 >= 0 || Math.Abs(video.Volume - .12) > .01)
                throw new InvalidOperationException("Background filter, flip or volume were not applied.");
            options.BackgroundKind = "None"; AppearanceCall(window, "LoadAppearanceOptions", options); AppearanceCall(window, "ApplyAppearance"); PumpDispatcher(100);
            if (video.Source != null || visual.Effect != null) throw new InvalidOperationException("Removing video failed to release decoder/effect.");
            results.Add("PASS Actual MP4 decode, muted playback, speed, manual/minimized pause, looping, filter/flip/volume and media release");
        }
    }
}
