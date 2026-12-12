using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace RainStrap
{
    internal sealed partial class RainStrapWindow
    {
        private AppearanceOptions appearanceDraft = new AppearanceOptions();
        private ColorEditor startColor, endColor, accentColor;
        private readonly Dictionary<string, Slider> appearanceSliders = new Dictionary<string, Slider>();
        private ComboBox backgroundFit, backgroundFilter, appearancePresets;
        private TextBox appearancePresetName;
        private CheckBox videoFlip, pauseMinimized, pauseInGame;
        private Expander customThemeSection, backgroundAdjustments;
        private TextBlock backgroundDescription;
        private DispatcherTimer appearancePreviewTimer;
        private bool appearanceReady;
        private ThemeDockWindow themeDock;

        private StackPanel BuildAppearancePage()
        {
            var root = Page("AppearanceSettingsPage", "外观主题", "细调颜色与玻璃层次，让背景、视频和界面保持清晰。所有参数均可保存。");
            var title = root.Children[0]; root.Children.RemoveAt(0);
            var heading = new Grid(); heading.ColumnDefinitions.Add(new ColumnDefinition()); heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            heading.Children.Add(title);
            var resetAll = ActionButton("重置所有选项", "ResetAllAppearance", ResetAllAppearance); resetAll.Margin = new Thickness(12, 0, 0, 5);
            heading.Children.Add(resetAll); Grid.SetColumn(resetAll, 1); root.Children.Insert(0, heading);
            appearanceInput.Items.Add(new LocalizedComboBoxItem { Content = "海盐渐变", Tag = 4 });
            appearanceInput.Items.Add(new LocalizedComboBoxItem { Content = "暮色渐变", Tag = 5 });
            appearanceInput.Items.Add(new LocalizedComboBoxItem { Content = "自定义", Tag = 6 });
            var theme = new StackPanel(); theme.Children.Add(SettingRow("主题与材质", "Acrylic · 冰蓝雾玻璃 / 深色 · 午夜蓝灰", appearanceInput));
            fontInput = new LocalizedComboBox { Name = "LauncherFontInput", Height = 44 };
            fontInput.FontFamily = LauncherFonts.SafeFamily(LauncherFonts.DefaultId);
            RefreshLauncherFonts(LauncherFonts.DefaultId);
            var fontControls = new StackPanel(); fontControls.Children.Add(fontInput);
            var importFont = ActionButton("导入字体…", "ImportLauncherFont", ImportLauncherFont); importFont.Margin = new Thickness(0, 8, 0, 0); importFont.MinHeight = 34; importFont.Padding = new Thickness(12, 5, 12, 5);
            fontControls.Children.Add(importFont);
            theme.Children.Add(new Border { Height = 18 }); theme.Children.Add(SettingRow("启动器字体", "精选 10 款文字字体；默认微软雅黑 UI。导入字体缺少中文时自动回退。", fontControls));
            gradientInput = Select("GradientDirection", new[] { "斜向渐变", "水平渐变", "垂直渐变" }, new[] { 35, 0, 90 });
            theme.Children.Add(new Border { Height = 18 }); theme.Children.Add(SettingRow("渐变方向", "预设与自定义配色均支持", gradientInput)); AddSettingsSection(root, "主题与字体", Card(theme));

            var custom = new StackPanel();
            startColor = new ColorEditor("后置板 / 起点", "CustomStartColor", appearanceDraft.StartColor);
            endColor = new ColorEditor("后置板 / 终点", "CustomEndColor", appearanceDraft.EndColor);
            accentColor = new ColorEditor("强调色", "CustomAccentColor", appearanceDraft.AccentColor);
            custom.Children.Add(startColor); custom.Children.Add(endColor); custom.Children.Add(accentColor);
            var tint = ColorOpacity("TintOpacity", 72); startColor.AttachOpacity(tint);
            var endTint = new LocalizedSlider { Name = "CustomEndTintOpacity", Minimum = 0, Maximum = 100, Value = 72, Height = 28 };
            endColor.AttachOpacity(endTint);
            tint.ValueChanged += delegate { if (endTint.Value != tint.Value) endTint.Value = tint.Value; };
            endTint.ValueChanged += delegate { if (tint.Value != endTint.Value) tint.Value = endTint.Value; };
            accentColor.AttachOpacity(ColorOpacity("AccentOpacity", 100));
            ColorOpacity("CardOpacity", 88);
            custom.Children.Add(Hint("点击色块展开调色器。后置板起点与终点共用不透明度。"));
            customThemeSection = new LocalizedExpander { Name = "CustomThemeSection", Header = "底板与主题色", Content = custom, IsExpanded = true };
            var studio = new StackPanel(); studio.Children.Add(Label("外观工作台"));
            studio.Children.Add(Hint("在启动器右侧打开随行面板，实时调整底板、液态玻璃、卡片、按钮、文字与边框。"));
            studio.Children.Add(Actions(ActionButton("自定义主题…", "OpenThemeDock", OpenThemeDock)));
            AddSettingsSection(root, "自定义主题", Card(studio));

            var media = new StackPanel(); media.Children.Add(Label("图片 / 视频背景"));
            backgroundDescription = Hint("尚未选择背景，使用当前主题渐变。"); backgroundDescription.Name = "BackgroundDescription";
            media.Children.Add(Actions(ActionButton("选择图片", "ChooseBackgroundImage", delegate { ChooseBackground(false); }),
                ActionButton("选择视频", "ChooseBackgroundVideo", delegate { ChooseBackground(true); }),
                ActionButton("移除背景", "RemoveBackgroundImage", delegate { backgroundImage = ""; appearanceDraft.VideoPath = ""; appearanceDraft.BackgroundKind = "None"; QueueAppearancePreview(); }),
                ActionButton("暂停 / 播放", "ToggleBackgroundPlayback", ToggleBackgroundPlayback)));
            media.Children.Add(backgroundDescription); media.Children.Add(Hint("本地 MP4（H.264）或 WMV 循环播放。文件复制到资料目录，默认静音；播放能力取决于 Windows 媒体组件。"));
            var adjustments = new StackPanel();
            adjustments.Children.Add(AppearanceSlider("音量", "VideoVolume", 0, 100, 0, "%", false));
            adjustments.Children.Add(AppearanceSlider("播放速度", "VideoSpeed", 25, 200, 100, "%", false));
            backgroundFit = Select("BackgroundFit", new[] { "覆盖", "适应", "拉伸", "居中" }, new[] { 0, 1, 2, 3 });
            adjustments.Children.Add(SettingRow("对齐方式", "覆盖会裁切边缘；适应保留完整画面", backgroundFit));
            videoFlip = Switch("水平翻转", "BackgroundFlip"); adjustments.Children.Add(videoFlip);
            backgroundFilter = Select("BackgroundFilter", new[] { "无", "黑白", "复古", "冷调", "暖调" }, new[] { 0, 1, 2, 3, 4 });
            adjustments.Children.Add(SettingRow("图片 / 视频滤镜", "仅处理背景，界面文字保持原色", backgroundFilter));
            adjustments.Children.Add(new Border { Height = 12 });
            adjustments.Children.Add(AppearanceSlider("亮度", "BackgroundBrightness", 0, 100, 50, "", false));
            adjustments.Children.Add(AppearanceSlider("对比度", "BackgroundContrast", 0, 100, 50, "", false));
            adjustments.Children.Add(AppearanceSlider("饱和度", "BackgroundSaturation", 0, 100, 50, "", false));
            adjustments.Children.Add(AppearanceSlider("色调偏移", "BackgroundHue", -180, 180, 0, "°", false));
            adjustments.Children.Add(AppearanceSlider("背景不透明度", "BackgroundOpacity", 0, 100, 100, "%", false));
            adjustments.Children.Add(AppearanceSlider("背景缩放", "BackgroundZoom", 100, 200, 100, "%", false));
            adjustments.Children.Add(AppearanceSlider("水平位置", "BackgroundOffsetX", -100, 100, 0, "%", false));
            adjustments.Children.Add(AppearanceSlider("垂直位置", "BackgroundOffsetY", -100, 100, 0, "%", false));
            adjustments.Children.Add(AppearanceSlider("背景模糊", "BackgroundBlur", 0, 20, 0, " px", false));
            adjustments.Children.Add(AppearanceSlider("暗化遮罩", "BackgroundDim", 0, 85, 15, "%", false));
            pauseMinimized = Switch("最小化时暂停视频", "PauseVideoMinimized"); pauseMinimized.IsChecked = true;
            pauseInGame = Switch("游戏运行时暂停视频", "PauseVideoInGame"); adjustments.Children.Add(pauseMinimized); adjustments.Children.Add(pauseInGame);
            adjustments.Children.Add(Actions(ActionButton("重置背景参数", "ResetBackgroundSettings", ResetBackgroundSettings)));
            backgroundAdjustments = new LocalizedExpander { Name = "BackgroundAdjustments", Header = "背景属性 · 播放与画面", IsExpanded = false, Content = adjustments, Margin = new Thickness(0, 18, 0, 0) };
            media.Children.Add(backgroundAdjustments); AddSettingsSection(root, "图片 / 视频背景", Card(media));

            var presets = new StackPanel(); presets.Children.Add(Label("我的外观方案"));
            appearancePresetName = Input("AppearancePresetName"); appearancePresetName.MaxLength = 48; appearancePresetName.Text = "我的玻璃主题";
            appearancePresets = new LocalizedComboBox { Name = "AppearancePresetPicker", Height = 44, Margin = new Thickness(0, 10, 0, 0) };
            L10n.SetPreserve(appearancePresets, true);
            presets.Children.Add(appearancePresetName); presets.Children.Add(appearancePresets);
            presets.Children.Add(Actions(ActionButton("保存方案", "SaveAppearancePreset", SaveAppearancePreset), ActionButton("载入方案", "LoadAppearancePreset", LoadAppearancePreset)));
            presets.Children.Add(Hint("方案保存当前主题、颜色、透明度、字体和背景参数；底部“保存偏好”用于下次启动自动恢复。")); AddSettingsSection(root, "我的外观方案", Card(presets));
            root.Children.Add(Actions(ActionButton("预览外观", "PreviewAppearance", PreviewAppearance)));
            appearanceStatus = Hint("调整滑杆实时预览，保存偏好后保留。默认不开启视频背景。"); appearanceStatus.Name = "AppearanceStatus"; root.Children.Add(appearanceStatus);

            appearancePreviewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
            appearancePreviewTimer.Tick += delegate { appearancePreviewTimer.Stop(); ApplyAppearance(); };
            appearanceInput.SelectionChanged += delegate {
                if (!loadingFeatures && appearanceReady) {
                    if (SelectedValue(appearanceInput, 0) == 6) { customThemeSection.IsExpanded = true; OpenThemeDock(); }
                    else if (themeDock != null) themeDock.HideAnimated();
                }
                QueueAppearancePreview();
            };
            gradientInput.SelectionChanged += delegate { QueueAppearancePreview(); }; fontInput.SelectionChanged += delegate { QueueAppearancePreview(); };
            backgroundFit.SelectionChanged += delegate { QueueAppearancePreview(); }; backgroundFilter.SelectionChanged += delegate { QueueAppearancePreview(); };
            startColor.ColorChanged += CustomColorChanged; endColor.ColorChanged += CustomColorChanged; accentColor.ColorChanged += CustomColorChanged;
            foreach (var box in new[] { videoFlip, pauseMinimized, pauseInGame }) box.Click += delegate { QueueAppearancePreview(); };
            appearancePresets.SelectionChanged += delegate { if (appearancePresets.SelectedItem != null) appearancePresetName.Text = appearancePresets.SelectedItem.ToString(); };
            RefreshAppearancePresets(); return root;
        }

        private Grid AppearanceSlider(string title, string name, double min, double max, double value, string unit, bool custom)
        {
            var row = new Grid { Margin = new Thickness(0, 4, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(142) }); row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            var label = new LocalizedTextBlock { Text = title, FontSize = 12, VerticalAlignment = VerticalAlignment.Center }; label.SetResourceReference(TextBlock.ForegroundProperty, "PanelInk");
            var slider = new LocalizedSlider { Name = name, Minimum = min, Maximum = max, Value = value, Height = 30, VerticalAlignment = VerticalAlignment.Center, SmallChange = 1, LargeChange = 10, TickFrequency = 1, IsSnapToTickEnabled = true };
            System.Windows.Automation.AutomationProperties.SetName(slider, title);
            var output = new LocalizedTextBlock { Text = value.ToString("0") + unit, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 }; output.SetResourceReference(TextBlock.ForegroundProperty, "PanelMuted");
            slider.ValueChanged += delegate { output.Text = slider.Value.ToString("0") + unit; if (custom && appearanceReady && !loadingFeatures) SelectValue(appearanceInput, 6); QueueAppearancePreview(); };
            appearanceSliders.Add(name, slider); row.Children.Add(label); row.Children.Add(slider); row.Children.Add(output); Grid.SetColumn(slider, 1); Grid.SetColumn(output, 2);
            if (custom) {
                row.ColumnDefinitions.Clear(); row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetColumn(output, 1); Grid.SetColumn(slider, 0); Grid.SetRow(slider, 1); Grid.SetColumnSpan(slider, 2);
            }
            return row;
        }

        private Slider ColorOpacity(string name, double initial)
        {
            var slider = new LocalizedSlider { Name = name, Minimum = 0, Maximum = 100, Value = initial, Height = 28, SmallChange = 1, LargeChange = 10 };
            appearanceSliders.Add(name, slider);
            slider.ValueChanged += delegate { if (appearanceReady && !loadingFeatures) { SelectValue(appearanceInput, 6); QueueAppearancePreview(); } };
            return slider;
        }

        private void CustomColorChanged(object sender, EventArgs args) { if (loadingFeatures) return; SelectValue(appearanceInput, 6); QueueAppearancePreview(); }
        private string SelectedLauncherFont { get { var choice = fontInput.SelectedItem as LauncherFontChoice; return choice == null ? LauncherFonts.DefaultId : choice.Id; } }
        private void RefreshLauncherFonts(string selected)
        {
            bool wasLoading = loadingFeatures; loadingFeatures = true;
            try {
                fontInput.Items.Clear(); foreach (var choice in LauncherFonts.List()) fontInput.Items.Add(choice);
                SelectLauncherFont(selected);
            }
            finally { loadingFeatures = wasLoading; }
        }
        private void SelectLauncherFont(string id)
        {
            fontInput.SelectedItem = fontInput.Items.Cast<LauncherFontChoice>().FirstOrDefault(choice => choice.Id == id);
            if (fontInput.SelectedItem == null) fontInput.SelectedIndex = 0;
        }
        private void ImportLauncherFont()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = L10n.T("字体文件|*.ttf;*.otf;*.ttc"), CheckFileExists = true };
            if (dialog.ShowDialog(this) != true) return;
            var choices = LauncherFonts.Import(dialog.FileName); RefreshLauncherFonts(choices[0].Id); ApplyAppearance();
            if (themeDock != null) themeDock.LoadOptions(ReadAppearanceOptions());
            SetSettingsStatus("字体已导入并预览；缺少的中文自动回退微软雅黑。保存偏好后下次恢复。");
        }
        private void ResetAllAppearance()
        {
            bool wasLoading = loadingFeatures; loadingFeatures = true;
            try {
                SelectValue(appearanceInput, 0); SelectLauncherFont(LauncherFonts.DefaultId); SelectValue(gradientInput, 35);
                backgroundImage = ""; LoadAppearanceOptions(new AppearanceOptions());
                customThemeSection.IsExpanded = false; backgroundAdjustments.IsExpanded = false;
            }
            finally { loadingFeatures = wasLoading; }
            ApplyAppearance(); if (themeDock != null) themeDock.HideAnimated(); SetSettingsStatus("外观已重置：Rain Strap、微软雅黑 UI、默认参数及无背景。保存偏好后保留。");
        }
        private void QueueAppearancePreview() { if (!appearanceReady || loadingFeatures || closing || NativeDragActive) return; appearancePreviewTimer.Start(); }
        private double SliderValue(string name) { return appearanceSliders[name].Value; }
        private void SetSlider(string name, double value) { appearanceSliders[name].Value = value; }

        private AppearanceOptions ReadAppearanceOptions()
        {
            var value = appearanceDraft.Clone();
            value.StartColor = startColor.Hex; value.EndColor = endColor.Hex; value.AccentColor = accentColor.Hex;
            value.TintOpacity = SliderValue("TintOpacity"); value.CardOpacity = SliderValue("CardOpacity"); value.AccentOpacity = SliderValue("AccentOpacity");
            value.Volume = SliderValue("VideoVolume"); value.Speed = SliderValue("VideoSpeed");
            value.Fit = new[] { "Cover", "Contain", "Stretch", "Center" }[SelectedValue(backgroundFit, 0)];
            value.Filter = new[] { "None", "Grayscale", "Sepia", "Cool", "Warm" }[SelectedValue(backgroundFilter, 0)]; value.Flip = videoFlip.IsChecked == true;
            value.Brightness = SliderValue("BackgroundBrightness"); value.Contrast = SliderValue("BackgroundContrast"); value.Saturation = SliderValue("BackgroundSaturation"); value.Hue = SliderValue("BackgroundHue");
            value.MediaOpacity = SliderValue("BackgroundOpacity"); value.Zoom = SliderValue("BackgroundZoom"); value.OffsetX = SliderValue("BackgroundOffsetX"); value.OffsetY = SliderValue("BackgroundOffsetY");
            value.Blur = SliderValue("BackgroundBlur"); value.Dim = SliderValue("BackgroundDim"); value.PauseMinimized = pauseMinimized.IsChecked == true; value.PauseInGame = pauseInGame.IsChecked == true;
            value.Validate(); return value;
        }

        private void LoadAppearanceOptions(AppearanceOptions value)
        {
            bool wasLoading = loadingFeatures; loadingFeatures = true;
            try {
                appearanceDraft = (value ?? new AppearanceOptions()).Clone(); value = appearanceDraft; value.Validate();
                startColor.SetColor(AppearancePalette.Parse(value.StartColor)); endColor.SetColor(AppearancePalette.Parse(value.EndColor)); accentColor.SetColor(AppearancePalette.Parse(value.AccentColor));
                SetSlider("TintOpacity", value.TintOpacity); SetSlider("CardOpacity", value.CardOpacity); SetSlider("AccentOpacity", value.AccentOpacity); SetSlider("VideoVolume", value.Volume); SetSlider("VideoSpeed", value.Speed);
                SelectValue(backgroundFit, Array.IndexOf(new[] { "Cover", "Contain", "Stretch", "Center" }, value.Fit));
                SelectValue(backgroundFilter, Array.IndexOf(new[] { "None", "Grayscale", "Sepia", "Cool", "Warm" }, value.Filter)); videoFlip.IsChecked = value.Flip;
                SetSlider("BackgroundBrightness", value.Brightness); SetSlider("BackgroundContrast", value.Contrast); SetSlider("BackgroundSaturation", value.Saturation); SetSlider("BackgroundHue", value.Hue);
                SetSlider("BackgroundOpacity", value.MediaOpacity); SetSlider("BackgroundZoom", value.Zoom); SetSlider("BackgroundOffsetX", value.OffsetX); SetSlider("BackgroundOffsetY", value.OffsetY);
                SetSlider("BackgroundBlur", value.Blur); SetSlider("BackgroundDim", value.Dim); pauseMinimized.IsChecked = value.PauseMinimized; pauseInGame.IsChecked = value.PauseInGame;
                customThemeSection.IsExpanded = SelectedValue(appearanceInput, 0) == 6; appearanceReady = true;
                if (themeDock != null) { themeDock.LoadOptions(value); themeDock.SetAngle(SelectedValue(gradientInput, 35)); }
            }
            finally { loadingFeatures = wasLoading; }
        }

        private void ResetBackgroundSettings()
        {
            var current = ReadAppearanceOptions(); var reset = new AppearanceOptions(); reset.StartColor = current.StartColor; reset.EndColor = current.EndColor; reset.AccentColor = current.AccentColor;
            reset.TintOpacity = current.TintOpacity; reset.CardOpacity = current.CardOpacity; reset.AccentOpacity = current.AccentOpacity; reset.BackgroundKind = current.BackgroundKind; reset.VideoPath = current.VideoPath;
            CopySurfaceOptions(current, reset);
            LoadAppearanceOptions(reset); QueueAppearancePreview();
        }

        private void ChooseBackground(bool video)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = video ? "视频（推荐 H.264 MP4）|*.mp4;*.wmv;*.m4v;*.avi" : "图片|*.png;*.jpg;*.jpeg", CheckFileExists = true };
            if (dialog.ShowDialog(this) != true) return;
            var file = new FileInfo(dialog.FileName);
            if (file.Length > (video ? 536870912 : 16777216)) throw new InvalidDataException(video ? "视频不得超过 512 MB，建议使用 1080p 短片。" : "图片不得超过 16 MB。");
            if (!video) using (var stream = File.OpenRead(file.FullName)) {
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                if (decoder.Frames[0].PixelWidth > 8192 || decoder.Frames[0].PixelHeight > 8192) throw new InvalidDataException("图片边长不得超过 8192。");
            }
            string folder = AppPaths.Resources; Directory.CreateDirectory(folder);
            string destination = Path.Combine(folder, Guid.NewGuid().ToString("N") + file.Extension.ToLowerInvariant()); File.Copy(file.FullName, destination);
            if (video) { appearanceDraft.VideoPath = destination; appearanceDraft.BackgroundKind = "Video"; }
            else { backgroundImage = destination; appearanceDraft.BackgroundKind = "Image"; }
            backgroundAdjustments.IsExpanded = true; QueueAppearancePreview();
        }

        private AppearancePreset CaptureAppearancePreset()
        {
            return new AppearancePreset { Theme = ThemeNames[SelectedValue(appearanceInput, 0)], Font = SelectedLauncherFont, Angle = SelectedValue(gradientInput, 35), Image = backgroundImage, Options = ReadAppearanceOptions() };
        }
        private void SaveAppearancePreset() { AppearancePresetStore.Save(appearancePresetName.Text, CaptureAppearancePreset()); RefreshAppearancePresets(); SetSettingsStatus("外观方案已保存，包含颜色、透明度与背景参数。"); }
        private void LoadAppearancePreset()
        {
            var preset = AppearancePresetStore.Load(appearancePresetName.Text); loadingFeatures = true;
            try { SelectValue(appearanceInput, ThemeIndex(preset.Theme)); SelectLauncherFont(preset.Font); SelectValue(gradientInput, preset.Angle); backgroundImage = preset.Image; LoadAppearanceOptions(preset.Options); }
            finally { loadingFeatures = false; }
            ApplyAppearance(); SetSettingsStatus("方案已载入；保存偏好后下次启动自动恢复。");
        }
        private void RefreshAppearancePresets() { appearancePresets.Items.Clear(); foreach (string name in AppearancePresetStore.Names()) appearancePresets.Items.Add(name); }

        private static Brush Solid(Color color) { return new SolidColorBrush(color); }
        private void ApplyAppearance()
        {
            if (!appearanceReady || appearancePage == null || Content == null || closing) return;
            try {
                var options = ReadAppearanceOptions(); string theme = ThemeNames[SelectedValue(appearanceInput, 0)]; var palette = AppearancePalette.Create(theme, options);
                SetThemeBrush("PanelInk", palette.Ink); SetThemeBrush("PanelMuted", palette.Muted); SetThemeBrush("PanelAccent", palette.Accent); SetThemeBrush("PanelLine", palette.Line);
                bool detailed = theme == "Custom" && options.OverrideSurfaces;
                SetThemeBrush("PanelInput", palette.Input); SetThemeBrush("PanelPopup", palette.Surface); SetThemeBrush("PanelButton", palette.Input);
                SetThemeBrush("PanelButtonInk", detailed ? AppearancePalette.Parse(options.ButtonTextColor) : palette.Ink);
                Resources["ControlRadius"] = new CornerRadius(theme == "Custom" ? options.ControlRadius : 14);
                if (detailed) {
                    Resources["PanelInput"] = AlphaBrush(palette.Input, options.InputOpacity);
                    Resources["PanelButton"] = AlphaBrush(AppearancePalette.Parse(options.ButtonColor), options.ButtonOpacity);
                    Resources["PanelLine"] = AlphaBrush(palette.Line, options.BorderOpacity);
                }
                Resources["PanelPrimary"] = AlphaBrush(detailed && !String.IsNullOrEmpty(options.PrimaryButtonColor) ? AppearancePalette.Parse(options.PrimaryButtonColor) : palette.Accent, detailed ? options.PrimaryButtonOpacity : 100);
                if (theme == "Custom") Resources["PanelAccent"] = AlphaBrush(palette.Accent, options.AccentOpacity);
                if (detailed) {
                    Resources["PanelInk"] = AlphaBrush(palette.Ink, options.TextOpacity); Resources["PanelMuted"] = AlphaBrush(palette.Muted, options.MutedOpacity);
                    Resources["PanelButtonInk"] = AlphaBrush(AppearancePalette.Parse(options.ButtonTextColor), options.ButtonTextOpacity);
                }
                SetThemeBrush("PanelAccentInk", palette.AccentInk); SetThemeBrush("PanelSelected", palette.Selected); SetThemeBrush("PanelHover", palette.Hover);
                SetThemeBrush("PanelNavActive", AppearancePalette.Blend(palette.Surface, palette.Accent, palette.Dark ? .30 : .40));
                if (detailed) Resources["PanelAccentInk"] = AlphaBrush(palette.AccentInk, options.AccentTextOpacity);
                Color card = palette.Surface; card.A = (byte)Math.Round((theme == "Custom" ? options.CardOpacity : 91) * 2.55); Resources["PanelCard"] = Solid(card);
                SetResourceReference(Control.ForegroundProperty, "PanelInk"); FontFamily = ((LauncherFontChoice)fontInput.SelectedItem).Family;
                foreach (var obj in Descendants(this)) {
                    var text = obj as TextBlock;
                    if (text != null) {
                        object local = text.ReadLocalValue(TextBlock.ForegroundProperty);
                        if (local is SolidColorBrush) {
                            Color original = ((SolidColorBrush)local).Color;
                            text.SetResourceReference(TextBlock.ForegroundProperty, original == Color.FromRgb(117, 134, 158) ? "PanelMuted" : "PanelInk");
                        }
                    }
                    var border = obj as Border;
                    if (border != null && border.Name == "ShellSurface") {
                        Color shell = palette.Surface;
                        shell.A = (byte)(options.BackgroundKind != "None" ? 18 : theme == "Acrylic" || theme == "Mica" || theme == "Custom" ? 22 : palette.Dark ? 42 : 88);
                        if (theme == "Custom") { shell = AppearancePalette.Parse(options.GlassColor); shell.A = (byte)Math.Round(options.GlassOpacity * 2.55); }
                        border.Background = Solid(shell); border.SetResourceReference(Border.BorderBrushProperty, "PanelLine");
                    }
                }
                ApplyBackground(options, palette, theme); appearanceDraft = options;
                if (themeDock != null) themeDock.SyncButtons(Resources);
                ApplyLaunchPanelAppearance(options, palette, detailed);
            }
            catch (Exception exception) { appearanceStatus.Text = "外观应用失败：" + exception.Message; }
        }

        private void SetThemeBrush(string name, Color color) { Resources[name] = Solid(color); }
        private void RefreshLaunchPanelAppearance()
        {
            var options = ReadAppearanceOptions();
            string theme = ThemeNames[SelectedValue(appearanceInput, 0)];
            ApplyLaunchPanelAppearance(options, AppearancePalette.Create(theme, options), theme == "Custom" && options.OverrideSurfaces);
        }
        private void ApplyLaunchPanelAppearance(AppearanceOptions options, AppearancePalette palette, bool detailed)
        {
            var choice = fontInput.Items.OfType<LauncherFontChoice>().FirstOrDefault(item => item.Id == options.LaunchPanelFont);
            FontFamily font = choice == null ? FontFamily : choice.Family;
            compactPanel.Apply(options, palette, Resources, font, detailed);
            if (options.BackgroundRain) {
                Color start = options.LaunchPanelCustomColors ? AppearancePalette.Parse(options.LaunchPanelStartColor) : palette.Start;
                Color end = options.LaunchPanelCustomColors ? AppearancePalette.Parse(options.LaunchPanelEndColor) : palette.End;
                Color tint = options.LaunchPanelCustomColors ? AppearancePalette.Parse(options.LaunchPanelRainTint) : palette.Accent;
                bool dark = AppearancePalette.Luminance(AppearancePalette.Blend(start, end, .5)) < .24;
                settingsRain.Configure(start, end, tint, dark, options.LaunchPanelRainSize, options.LaunchPanelRainSpeed);
            }
            settingsRain.Visibility = options.BackgroundRain ? Visibility.Visible : Visibility.Collapsed;
            settingsNavigationDivider.Visibility = options.BackgroundRain ? Visibility.Collapsed : Visibility.Visible;
            if (themeDock != null) themeDock.UpdateLaunchPreview(options, palette, Resources, font, detailed);
        }
        private static Brush AlphaBrush(Color color, double percent) { color.A = (byte)Math.Round(percent * 2.55); return Solid(color); }
    }
}
