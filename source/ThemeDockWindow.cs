using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;

namespace RainStrap
{
    internal sealed class ThemeDockWindow : LocalizedWindow
    {
        private readonly Window launcher;
        private readonly Action<string, object> edit;
        private readonly Dictionary<string, ColorEditor> colors = new Dictionary<string, ColorEditor>();
        private readonly Dictionary<string, Slider> numbers = new Dictionary<string, Slider>();
        private readonly Dictionary<string, CheckBox> switches = new Dictionary<string, CheckBox>();
        private readonly TextBlock status;
        private readonly ComboBox presets;
        private readonly ComboBox launchFont;
        private readonly LaunchPanelView launchPreview;
        private ComboBox gradientDirection;
        private bool loading, requested, disposed;
        private int motion;
        [StructLayout(LayoutKind.Sequential)] private struct NativeRect { internal int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { internal int Size; internal NativeRect Monitor, Work; internal uint Flags; }
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Auto)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int left, int top, int width, int height, uint flags);

        internal ThemeDockWindow(Window owner, Expander basic, Slider cardOpacity, LaunchPanelView preview, Action<string, object> onEdit, Action save, Action reset, Action<string> savePreset, Action<string> loadPreset)
        {
            launcher = owner; Owner = owner; edit = onEdit; Title = "Rain Strap · 外观工作台";
            Width = 370; Height = 720; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; ShowActivated = false; UseLayoutRounding = true; FontFamily = LauncherFonts.SafeFamily(LauncherFonts.DefaultId); FontSize = 12;
            RoundedWindowFrame.Attach(this); InstallEditorTheme();
            var root = new Grid { Margin = new Thickness(18) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); root.RowDefinitions.Add(new RowDefinition()); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var heading = new Grid { Margin = new Thickness(0, 0, 0, 16) }; heading.ColumnDefinitions.Add(new ColumnDefinition()); heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var title = new StackPanel(); title.Children.Add(Text("外观工作台", 21)); title.Children.Add(Text("跟随 Rain Strap · 实时预览", 11)); heading.Children.Add(title);
            var close = MakeButton("收起", "HideThemeDock", HideAnimated); heading.Children.Add(close); Grid.SetColumn(close, 1); root.Children.Add(heading);
            var content = new StackPanel();
            launchPreview = preview;
            var launch = new StackPanel();
            launch.Children.Add(new Viewbox { Child = launchPreview, StretchDirection = StretchDirection.DownOnly,
                MaxHeight = 172, Margin = new Thickness(0, 0, 0, 12), IsHitTestVisible = false });
            var backgroundRain = new LocalizedCheckBox {
                Content = "背景雨（大面板左侧）", Name = "DockBackgroundRain", Margin = new Thickness(0, 8, 0, 12)
            };
            RoutedEventHandler changeRain = delegate { if (!loading) edit("BackgroundRain", backgroundRain.IsChecked == true); };
            backgroundRain.Checked += changeRain;
            backgroundRain.Unchecked += changeRain;
            switches.Add("BackgroundRain", backgroundRain);
            launch.Children.Add(backgroundRain);
            AddNumber(launch, "雨滴大小", "LaunchPanelRainSize", 25, 200, "%");
            AddNumber(launch, "雨滴下落速度", "LaunchPanelRainSpeed", 0, 200, "%");
            launch.Children.Add(Text("启动面板字体", 11));
            launchFont = new LocalizedComboBox { Name = "DockLaunchPanelFont", Height = 40, Margin = new Thickness(0, 0, 0, 6) };
            launchFont.SelectionChanged += delegate {
                if (loading || launchFont.SelectedIndex < 0) return;
                var choice = launchFont.SelectedItem as LauncherFontChoice;
                edit("LaunchPanelFont", choice == null ? "" : choice.Id);
            };
            launch.Children.Add(launchFont);
            AddSwitch(launch, "独立设置启动面板配色", "LaunchPanelCustomColors");
            AddColor(launch, "面板起始色", "LaunchPanelStartColor");
            AddColor(launch, "面板结束色", "LaunchPanelEndColor");
            AddColor(launch, "雨幕光晕", "LaunchPanelRainTint");
            AddColor(launch, "启动按钮颜色", "LaunchPanelButtonColor");
            AddColor(launch, "启动面板文字", "LaunchPanelTextColor");
            content.Children.Add(Section(new LocalizedExpander { Name = "DockLaunchPanelSection", Header = "启动面板", Content = launch, IsExpanded = false }));
            basic.IsExpanded = true; content.Children.Add(Section(basic));
            var surfaces = new StackPanel();
            AddSwitch(surfaces, "独立设置各层颜色", "OverrideSurfaces");
            AddColor(surfaces, "液态玻璃染色", "GlassColor", "GlassOpacity");
            AddColor(surfaces, "前置板 / 卡片", "FrontColor").AttachOpacity(cardOpacity);
            AddColor(surfaces, "输入框底色", "InputColor", "InputOpacity");
            content.Children.Add(Group("玻璃与前置层", surfaces, true));
            var buttons = new StackPanel();
            AddColor(buttons, "主按钮", "PrimaryButtonColor", "PrimaryButtonOpacity");
            AddColor(buttons, "副按钮", "ButtonColor", "ButtonOpacity");
            AddColor(buttons, "主按钮文字", "AccentTextColor", "AccentTextOpacity");
            AddColor(buttons, "副按钮文字", "ButtonTextColor", "ButtonTextOpacity");
            content.Children.Add(Group("按钮", buttons, true));
            var typography = new StackPanel(); AddColor(typography, "主要文字", "TextColor", "TextOpacity"); AddColor(typography, "次要文字", "MutedColor", "MutedOpacity");
            AddColor(typography, "边框与分隔线", "BorderColor", "BorderOpacity");
            content.Children.Add(Group("文字与边框", typography, false));
            var effects = new StackPanel(); AddSwitch(effects, "启用底板渐变", "GradientEnabled"); AddSwitch(effects, "系统玻璃模糊", "NativeGlass");
            effects.Children.Add(Text("系统玻璃由 Windows 控制模糊强度；图片和视频背景可单独调节模糊。", 11));
            AddNumber(effects, "图片 / 视频模糊", "Blur", 0, 20, " px"); AddNumber(effects, "控件圆角", "ControlRadius", 0, 24, " px");
            var angle = new LocalizedComboBox { Name = "DockGradientDirection", Height = 40, Margin = new Thickness(0, 8, 0, 8) }; gradientDirection = angle;
            foreach (string name in new[] { "斜向渐变", "水平渐变", "垂直渐变" }) angle.Items.Add(name);
            angle.SelectedIndex = 0; angle.SelectionChanged += delegate { if (!loading) edit("Angle", new[] { 35, 0, 90 }[Math.Max(0, angle.SelectedIndex)]); }; effects.Children.Add(angle);
            content.Children.Add(Group("渐变与质感", effects, false));
            var plans = new StackPanel(); var nameInput = new LocalizedTextBox { Name = "DockPresetName", Text = "我的客制主题", MaxLength = 48, Height = 42, VerticalContentAlignment = VerticalAlignment.Center };
            presets = new LocalizedComboBox { Name = "DockPresetPicker", Height = 42, Margin = new Thickness(0, 8, 0, 8) };
            L10n.SetPreserve(presets, true);
            presets.SelectionChanged += delegate { if (presets.SelectedItem != null) nameInput.Text = presets.SelectedItem.ToString(); };
            plans.Children.Add(nameInput); plans.Children.Add(presets);
            var planActions = new WrapPanel(); planActions.Children.Add(MakeButton("保存方案", "DockSavePreset", delegate { savePreset(nameInput.Text); RefreshPresets(); }));
            planActions.Children.Add(MakeButton("载入方案", "DockLoadPreset", delegate { loadPreset(nameInput.Text); })); plans.Children.Add(planActions);
            content.Children.Add(Group("我的方案", plans, false)); RefreshPresets();
            var scroll = new ScrollViewer { Name = "ThemeDockScroll", Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 8, 0) };
            SmoothScroll.Attach(scroll); DropDownScrollGuard.Attach(scroll, this); root.Children.Add(scroll); Grid.SetRow(scroll, 1);
            var footer = new StackPanel { Margin = new Thickness(0, 12, 0, 0) }; status = Text("调整后实时预览；点击保存后下次启动保留。", 11); status.Name = "ThemeDockStatus"; footer.Children.Add(status);
            var actions = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) }; actions.Children.Add(MakeButton("保存当前外观", "DockSaveCurrent", save)); actions.Children.Add(MakeButton("恢复默认", "DockReset", reset)); footer.Children.Add(actions);
            root.Children.Add(footer); Grid.SetRow(footer, 2);
            Content = new Border { Background = new SolidColorBrush(Color.FromRgb(240, 245, 253)), BorderBrush = new SolidColorBrush(Color.FromRgb(205, 220, 241)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(24), Child = root };
            owner.LocationChanged += Follow; owner.SizeChanged += Follow; owner.StateChanged += OwnerStateChanged;
            owner.Closed += OwnerClosed;
            Closing += delegate(object sender, System.ComponentModel.CancelEventArgs args) { if (!disposed) { args.Cancel = true; HideAnimated(); } };
        }

        private void InstallEditorTheme()
        {
            PanelTheme.Install(Resources); var palette = AppearancePalette.Create("Rain", new AppearanceOptions());
            Resources["PanelInk"] = new SolidColorBrush(palette.Ink); Resources["PanelMuted"] = new SolidColorBrush(palette.Muted);
            Resources["PanelLine"] = new SolidColorBrush(palette.Line); Resources["PanelAccent"] = new SolidColorBrush(palette.Accent);
            Resources["PanelPrimary"] = new SolidColorBrush(palette.Accent); Resources["PanelAccentInk"] = Brushes.White; Resources["PanelButtonInk"] = new SolidColorBrush(palette.Ink);
            foreach (string key in new[] { "PanelButton", "PanelInput", "PanelPopup", "PanelCard" }) Resources[key] = Brushes.White;
            Resources["PanelSelected"] = new SolidColorBrush(palette.Selected); Resources["PanelHover"] = new SolidColorBrush(palette.Hover);
            Foreground = new SolidColorBrush(palette.Ink);
        }
        private static TextBlock Text(string text, double size) { return new LocalizedTextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 5) }; }
        private Button MakeButton(string text, string name, Action action)
        {
            var button = new LocalizedButton { Name = name, Content = text, Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 6, 0) };
            button.Click += delegate { try { action(); if (status != null) status.Text = "已完成。实时预览与保存的方案可分别保留。"; } catch (Exception exception) { if (status != null) status.Text = "操作未完成：" + exception.Message; } }; return button;
        }
        private static Border Section(UIElement content) { return new Border { Child = content, Padding = new Thickness(12), Background = new SolidColorBrush(Color.FromArgb(170, 255, 255, 255)), CornerRadius = new CornerRadius(16), Margin = new Thickness(0, 0, 0, 12) }; }
        private static Border Group(string title, UIElement content, bool open) { return Section(new LocalizedExpander { Header = title, Content = content, IsExpanded = open }); }
        private ColorEditor AddColor(Panel parent, string label, string key, string opacityKey = null)
        {
            var control = new ColorEditor(label, "Dock" + key, "#FFFFFF"); control.ColorChanged += delegate { if (!loading) edit(key, control.Hex); }; colors.Add(key, control); parent.Children.Add(control);
            if (opacityKey != null) {
                var slider = new LocalizedSlider { Name = "Dock" + opacityKey, Minimum = 0, Maximum = 100, Value = 100, Height = 28, SmallChange = 1, LargeChange = 10 };
                numbers.Add(opacityKey, slider); control.AttachOpacity(slider); slider.ValueChanged += delegate { if (!loading) edit(opacityKey, slider.Value); };
            }
            return control;
        }
        private void AddSwitch(Panel parent, string label, string key)
        {
            var control = new LocalizedCheckBox { Content = label, Name = "Dock" + key, Margin = new Thickness(0, 8, 0, 12) }; control.Click += delegate { if (!loading) edit(key, control.IsChecked == true); }; switches.Add(key, control); parent.Children.Add(control);
        }
        private void AddNumber(Panel parent, string label, string key, double minimum, double maximum, string unit)
        {
            var row = new StackPanel { Margin = new Thickness(0, 0, 0, 14) }; var text = Text(label, 11); row.Children.Add(text);
            var slider = new LocalizedSlider { Name = "Dock" + key, Minimum = minimum, Maximum = maximum, Height = 28, TickFrequency = 1, IsSnapToTickEnabled = true };
            Action update = () => text.Text = label + "  " + slider.Value.ToString("0") + unit;
            slider.ValueChanged += delegate { update(); if (!loading) edit(key, slider.Value); };
            update(); row.Children.Add(slider); numbers.Add(key, slider); parent.Children.Add(row);
        }
        internal void LoadOptions(AppearanceOptions options)
        {
            loading = true;
            try {
                foreach (var pair in colors) {
                    string color = (string)typeof(AppearanceOptions).GetProperty(pair.Key).GetValue(options, null);
                    pair.Value.SetColor(AppearancePalette.Parse(pair.Key == "PrimaryButtonColor" && String.IsNullOrEmpty(color) ? options.AccentColor : color));
                }
                foreach (var pair in numbers) pair.Value.Value = (double)typeof(AppearanceOptions).GetProperty(pair.Key).GetValue(options, null);
                foreach (var pair in switches) pair.Value.IsChecked = (bool)typeof(AppearanceOptions).GetProperty(pair.Key).GetValue(options, null);
                launchFont.Items.Clear();
                launchFont.Items.Add(new LocalizedComboBoxItem { Content = "跟随启动器字体" });
                foreach (var choice in LauncherFonts.List()) launchFont.Items.Add(choice);
                var selected = launchFont.Items.OfType<LauncherFontChoice>().FirstOrDefault(choice => choice.Id == options.LaunchPanelFont);
                if (selected == null) launchFont.SelectedIndex = 0; else launchFont.SelectedItem = selected;
            }
            finally { loading = false; }
        }
        internal void SyncButtons(ResourceDictionary ownerResources)
        {
            foreach (string key in new[] { "PanelPrimary", "PanelButton", "PanelButtonInk", "PanelAccentInk" })
                if (ownerResources.Contains(key)) Resources[key] = ownerResources[key];
        }
        internal void SetAngle(int angle)
        {
            loading = true; gradientDirection.SelectedIndex = angle == 0 ? 1 : angle == 90 ? 2 : 0; loading = false;
        }
        internal void SetOverride(bool enabled) { loading = true; switches["OverrideSurfaces"].IsChecked = enabled; loading = false; }
        internal void EnableLaunchPanelColors() { switches["LaunchPanelCustomColors"].IsChecked = true; }
        internal void UpdateLaunchPreview(AppearanceOptions options, AppearancePalette palette, ResourceDictionary owner, FontFamily font, bool detailed)
        {
            launchPreview.Apply(options, palette, owner, font, detailed);
        }
        internal void Open()
        {
            bool wasRequested = requested; requested = true;
            if (wasRequested && IsVisible && Opacity >= .99) { PositionDock(); return; }
            if (!SystemParameters.ClientAreaAnimation) { ++motion; BeginAnimation(OpacityProperty, null); Opacity = 1; ((FrameworkElement)Content).RenderTransform = Transform.Identity; PositionDock(); Show(); return; }
            int generation = ++motion; PositionDock(); BeginAnimation(OpacityProperty, null); Opacity = 0; Show(); PositionDock();
            var surface = (FrameworkElement)Content; var shift = new TranslateTransform(14, 0); surface.RenderTransform = shift;
            var fade = new DoubleAnimation(1, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            fade.Completed += delegate { if (motion != generation) return; BeginAnimation(OpacityProperty, null); Opacity = 1; surface.RenderTransform = Transform.Identity; };
            BeginAnimation(OpacityProperty, fade); shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(300)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
        internal void HideAnimated()
        {
            requested = false; if (!IsVisible) return; int generation = ++motion;
            if (!SystemParameters.ClientAreaAnimation) { Hide(); BeginAnimation(OpacityProperty, null); Opacity = 1; ((FrameworkElement)Content).RenderTransform = Transform.Identity; return; }
            var surface = (FrameworkElement)Content; var shift = new TranslateTransform(); surface.RenderTransform = shift;
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
            fade.Completed += delegate { if (motion != generation) return; Hide(); BeginAnimation(OpacityProperty, null); Opacity = 1; surface.RenderTransform = Transform.Identity; };
            BeginAnimation(OpacityProperty, fade); shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(10, TimeSpan.FromMilliseconds(180)));
        }
        private void RefreshPresets() { presets.ItemsSource = AppearancePresetStore.Names(); }
        private void Follow(object sender, EventArgs args)
        {
            if (!requested || disposed) return;
            PositionDock();
        }
        private void OwnerStateChanged(object sender, EventArgs args)
        {
            if (!requested || disposed) return;
            if (launcher.WindowState == WindowState.Minimized) { ++motion; BeginAnimation(OpacityProperty, null); Opacity = 1; Hide(); } else Open();
        }
        private void OwnerClosed(object sender, EventArgs args)
        {
            disposed = true;
            launcher.LocationChanged -= Follow; launcher.SizeChanged -= Follow; launcher.StateChanged -= OwnerStateChanged; launcher.Closed -= OwnerClosed; Close();
        }
        internal static Rect DockBounds(Rect owner, Rect work, double width, double height)
        {
            width = Math.Min(width, work.Width); height = Math.Min(height, work.Height);
            return new Rect(Math.Max(work.Left, Math.Min(owner.Right + 10, work.Right - width)), Math.Max(work.Top, Math.Min(owner.Top, work.Bottom - height)), width, height);
        }
        private void PositionDock()
        {
            if (launcher.WindowState == WindowState.Minimized) return;
            var handle = new WindowInteropHelper(launcher).Handle; var source = HwndSource.FromHwnd(handle);
            if (source == null) return;
            var monitor = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) }; NativeRect bounds;
            if (!GetMonitorInfo(MonitorFromWindow(handle, 2), ref monitor) || !GetWindowRect(handle, out bounds)) return;
            double scale = source.CompositionTarget.TransformToDevice.M11;
            var work = new Rect(monitor.Work.Left / scale, monitor.Work.Top / scale, (monitor.Work.Right - monitor.Work.Left) / scale, (monitor.Work.Bottom - monitor.Work.Top) / scale);
            var owner = new Rect(bounds.Left / scale, bounds.Top / scale, (bounds.Right - bounds.Left) / scale, (bounds.Bottom - bounds.Top) / scale);
            var target = DockBounds(owner, work, 370, Math.Max(480, Math.Min(820, owner.Height)));
            var dockHandle = new WindowInteropHelper(this).Handle;
            if (dockHandle == IntPtr.Zero) {
                Left = target.Left; Top = target.Top; Width = target.Width; Height = target.Height; return;
            }
            NativeRect current;
            if (!GetWindowRect(dockHandle, out current)) return;
            int left = (int)Math.Round(target.Left * scale), top = (int)Math.Round(target.Top * scale);
            int width = (int)Math.Round(target.Width * scale), height = (int)Math.Round(target.Height * scale);
            bool samePosition = current.Left == left && current.Top == top;
            bool sameSize = current.Right - current.Left == width && current.Bottom - current.Top == height;
            if (samePosition && sameSize) return;
            uint flags = 0x0004 | 0x0010 | 0x0200;
            if (sameSize) flags |= 0x0001;
            if (samePosition) flags |= 0x0002;
            SetWindowPos(dockHandle, IntPtr.Zero, left, top, width, height, flags);
        }
    }

    internal sealed partial class RainStrapWindow
    {
        internal ThemeDockWindow ThemeDock { get { return themeDock; } }
        private void OpenThemeDock()
        {
            if (themeDock == null) themeDock = new ThemeDockWindow(this, customThemeSection, appearanceSliders["CardOpacity"], BuildCompactPanel(true), EditSurface, SaveAppearanceOnly, ResetAllAppearance,
                delegate(string name) { appearancePresetName.Text = name; SaveAppearancePreset(); }, delegate(string name) { appearancePresetName.Text = name; LoadAppearancePreset(); });
            themeDock.LoadOptions(ReadAppearanceOptions()); themeDock.SyncButtons(Resources); themeDock.SetAngle(SelectedValue(gradientInput, 35));
            RefreshLaunchPanelAppearance(); themeDock.Open();
        }
        private void SaveAppearanceOnly()
        {
            var saved = PreferencesStore.Load(); var preset = CaptureAppearancePreset();
            saved.Appearance = preset.Options; saved.AppearanceTheme = preset.Theme; saved.LauncherFont = preset.Font; saved.GradientAngle = preset.Angle; saved.BackgroundImage = preset.Image;
            PreferencesStore.Save(saved); savedPreferences = saved;
        }
        private void EditSurface(string key, object value)
        {
            if (loadingFeatures) return;
            if (key == "BackgroundRain") {
                appearanceDraft.BackgroundRain = (bool)value;
                RefreshLaunchPanelAppearance();
                return;
            }
            if (key.StartsWith("LaunchPanel", StringComparison.Ordinal)) {
                typeof(AppearanceOptions).GetProperty(key).SetValue(appearanceDraft, value, null);
                if (key.EndsWith("Color", StringComparison.Ordinal) || key == "LaunchPanelRainTint") {
                    appearanceDraft.LaunchPanelCustomColors = true; themeDock.EnableLaunchPanelColors();
                }
                RefreshLaunchPanelAppearance();
                return;
            }
            if (key == "Angle") SelectValue(gradientInput, (int)value);
            else if (key == "Blur") SetSlider("BackgroundBlur", (double)value);
            else typeof(AppearanceOptions).GetProperty(key).SetValue(appearanceDraft, value, null);
            if (new[] { "PrimaryButtonColor", "PrimaryButtonOpacity", "TextOpacity", "MutedOpacity", "ButtonTextOpacity", "AccentTextOpacity", "FrontColor", "ButtonColor", "InputColor", "TextColor", "MutedColor", "BorderColor", "ButtonTextColor", "AccentTextColor", "ButtonOpacity", "InputOpacity", "BorderOpacity" }.Contains(key)) appearanceDraft.OverrideSurfaces = true;
            SelectValue(appearanceInput, 6); QueueAppearancePreview();
            if (themeDock != null) themeDock.SetOverride(appearanceDraft.OverrideSurfaces);
        }
        private static void CopySurfaceOptions(AppearanceOptions source, AppearanceOptions destination)
        {
            destination.BackgroundRain = source.BackgroundRain;
            foreach (var property in typeof(AppearanceOptions).GetProperties().Where(property => property.Name.StartsWith("LaunchPanel", StringComparison.Ordinal)))
                property.SetValue(destination, property.GetValue(source, null), null);
            foreach (string key in new[] { "OverrideSurfaces", "GradientEnabled", "NativeGlass", "GlassColor", "PrimaryButtonColor", "PrimaryButtonOpacity", "TextOpacity", "MutedOpacity", "ButtonTextOpacity", "AccentTextOpacity", "FrontColor", "ButtonColor", "InputColor", "TextColor", "MutedColor", "BorderColor", "ButtonTextColor", "AccentTextColor", "GlassOpacity", "ButtonOpacity", "InputOpacity", "BorderOpacity", "ControlRadius" }) {
                var property = typeof(AppearanceOptions).GetProperty(key); property.SetValue(destination, property.GetValue(source, null), null);
            }
        }
    }
}
