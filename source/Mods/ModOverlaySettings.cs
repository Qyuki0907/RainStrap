using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RainStrap
{
    public sealed class ModOverlayOptions
    {
        public int Saturation { get; set; }
        public int Contrast { get; set; }
        public int Temperature { get; set; }
        public int Antialias { get; set; }
        public int MotionBlur { get; set; }
        public int ColorAssist { get; set; }
        public int AssistStrength { get; set; }
        public bool FrameGeneration { get; set; }
        public bool FrameCounter { get; set; }
        public bool Clock { get; set; }
        public bool Clock24Hour { get; set; }
        public string TimeZoneId { get; set; }
        public int Crosshair { get; set; }
        public int CrosshairSize { get; set; }
        public int CrosshairColor { get; set; }

        public ModOverlayOptions()
        {
            Saturation = Contrast = 100;
            AssistStrength = 75;
            Clock24Hour = true;
            TimeZoneId = "";
            CrosshairSize = 16;
        }

        private static bool Within(int value, int minimum, int maximum) { return value >= minimum && value <= maximum; }

        internal void Validate()
        {
            if (!Within(Saturation, 0, 200) || !Within(Contrast, 0, 200) || !Within(Temperature, -100, 100) ||
                !Within(Antialias, 0, 2) || !Within(MotionBlur, 0, 3) || !Within(ColorAssist, 0, 3) || !Within(AssistStrength, 0, 100) ||
                !Within(Crosshair, 0, 2) || !Within(CrosshairSize, 6, 40) || !Within(CrosshairColor, 0, 3) ||
                TimeZoneId == null || TimeZoneId.Length > 128)
                throw new InvalidDataException("叠加层设置无效。");
        }
    }

    internal sealed partial class RainStrapWindow
    {
        private StackPanel modOverlayPage;
        private Slider overlaySaturation, overlayContrast, overlayTemperature, overlayAssistStrength, overlayCrosshairSize;
        private ComboBox overlayAA, overlayMotion, overlayAssist, overlayTimeZone, overlayCrosshair, overlayCrosshairColor;
        private CheckBox overlayClock, overlayClock24, overlayFrameGen, overlayFrameCounter;
        private Button overlayFilterAction;
        private TextBlock overlayFeedback;
        private readonly ModGameHud gameHud = new ModGameHud();

        private static string ModFilterPath { get { return Path.Combine(AppPaths.RainStrapData, "overlay-filters.json"); } }

        private void InitializeModOverlayPage()
        {
            modOverlayPage = Page("ModOverlayPage", "资源模组 › 叠加层", "调节游戏画面，或在游戏窗口上显示时钟和准星。");
            var status = Small("", 11); status.Name = "ModOverlayStatus";
            overlayFeedback = status;

            var session = new StackPanel();
            var tools = Actions(
                ActionButton("返回模组", "BackToResourceMods", () => SelectSettingsPage("mods")),
                ActionButton("桌面歌词", "OverlayOpenLyrics", OpenMusicPage),
                ActionButton("外观主题", "OverlayOpenAppearance", () => SelectSettingsPage("appearance")));
            tools.Margin = new Thickness(0);
            session.Children.Add(tools);
            modOverlayPage.Children.Add(session);

            var colors = new StackPanel();
            colors.Children.Add(Label("屏幕颜色"));
            overlaySaturation = OverlaySlider("OverlaySaturation", 0, 200, 100);
            overlayContrast = OverlaySlider("OverlayContrast", 0, 200, 100);
            overlayTemperature = OverlaySlider("OverlayTemperature", -100, 100, 0);
            colors.Children.Add(OverlayRow("饱和度", "100 为正常。", SliderWithValue(overlaySaturation, "%")));
            colors.Children.Add(OverlayRow("对比度", "100 为正常。", SliderWithValue(overlayContrast, "%")));
            colors.Children.Add(OverlayRow("色温", "负值偏冷，正值偏暖。", SliderWithValue(overlayTemperature, "")));
            AddSettingsSection(modOverlayPage, "屏幕颜色", Card(colors));

            var smoothing = new StackPanel();
            smoothing.Children.Add(Label("平滑和帧"));
            overlayAA = OverlayChoices("OverlayAA", "关闭", "FXAA 轻度", "FXAA 标准");
            overlayMotion = OverlayChoices("OverlayMotionBlur", "关闭", "轻度", "中度", "强");
            overlayFrameGen = Switch("", "OverlayFrameGen");
            overlayFrameCounter = Switch("", "OverlayFrameCounter");
            overlayAssist = OverlayChoices("OverlayColorAssist", "关闭", "红色辨识", "绿色辨识", "蓝色辨识");
            overlayAssistStrength = OverlaySlider("OverlayAssistStrength", 0, 100, 75);
            smoothing.Children.Add(OverlayRow("抗锯齿", "使用画面后处理平滑边缘。", overlayAA));
            smoothing.Children.Add(OverlayRow("动态模糊", "运动区域按所选强度保留短暂残影。", overlayMotion));
            smoothing.Children.Add(OverlayRow("帧生成", "实验性 2× 插帧，会增加一帧采集延迟。", overlayFrameGen));
            smoothing.Children.Add(OverlayRow("显示生成帧", "在游戏画面角落显示实际生成的帧数。", overlayFrameCounter));
            smoothing.Children.Add(OverlayRow("色盲辅助", "调整颜色以加强区分。", overlayAssist));
            smoothing.Children.Add(OverlayRow("辅助强度", "", SliderWithValue(overlayAssistStrength, "%")));
            overlayFrameGen.Checked += delegate { overlayFrameCounter.IsEnabled = true; };
            overlayFrameGen.Unchecked += delegate { overlayFrameCounter.IsEnabled = false; };
            overlayAssist.SelectionChanged += delegate { overlayAssistStrength.IsEnabled = overlayAssist.SelectedIndex > 0; };
            AddSettingsSection(modOverlayPage, "平滑和帧", Card(smoothing));

            var gameTools = new StackPanel();
            gameTools.Children.Add(Label("游戏内工具"));
            overlayClock = Switch("", "OverlayClock");
            overlayClock24 = Switch("", "OverlayClock24Hour");
            overlayTimeZone = new LocalizedComboBox { Name = "OverlayTimeZone", Height = 36 };
            overlayTimeZone.Items.Add(new LocalizedComboBoxItem { Content = "系统时区", Tag = "" });
            overlayTimeZone.Items.Add(new ComboBoxItem { Content = "UTC", Tag = "UTC" });
            foreach (var zone in TimeZoneInfo.GetSystemTimeZones())
                if (zone.Id != "UTC") overlayTimeZone.Items.Add(new ComboBoxItem { Content = zone.DisplayName, Tag = zone.Id });
            overlayCrosshair = OverlayChoices("OverlayCrosshair", "关闭", "十字", "圆点");
            overlayCrosshairColor = OverlayChoices("OverlayCrosshairColor", "白色", "亮绿", "浅蓝", "红色");
            overlayCrosshairSize = OverlaySlider("OverlayCrosshairSize", 6, 40, 16);
            gameTools.Children.Add(OverlayRow("时钟", "在游戏右上角显示时间。", overlayClock));
            gameTools.Children.Add(OverlayRow("时区", "", overlayTimeZone));
            gameTools.Children.Add(OverlayRow("24 小时制", "", overlayClock24));
            gameTools.Children.Add(OverlayRow("准星", "在 Roblox 窗口中心显示。", overlayCrosshair));
            gameTools.Children.Add(OverlayRow("准星尺寸", "", SliderWithValue(overlayCrosshairSize, "")));
            gameTools.Children.Add(OverlayRow("准星颜色", "", overlayCrosshairColor));
            overlayClock.Checked += delegate { overlayTimeZone.IsEnabled = overlayClock24.IsEnabled = true; };
            overlayClock.Unchecked += delegate { overlayTimeZone.IsEnabled = overlayClock24.IsEnabled = false; };
            overlayCrosshair.SelectionChanged += delegate { overlayCrosshairColor.IsEnabled = overlayCrosshairSize.IsEnabled = overlayCrosshair.SelectedIndex > 0; };
            AddSettingsSection(modOverlayPage, "游戏内工具", Card(gameTools));

            overlayFilterAction = Button("启用 RainGlass", true, "OverlayToggleRiShade");
            overlayFilterAction.Click += async delegate {
                if (riShadeProcess != null) StopRiShade();
                else if (!File.Exists(RiShadeInstalled)) {
                    SelectSettingsPage("extensions");
                    SetSettingsStatus("请先安装本版配套的 RainGlass。");
                    return;
                }
                else if (SaveModOverlay()) await StartRiShadeAsync();
                RefreshModOverlayStatus();
            };
            var reset = ActionButton("重置叠加层设置", "ResetModOverlay", () => LoadModOverlayOptions(new ModOverlayOptions()));
            overlayFilterAction.Margin = new Thickness(0, 0, 8, 8);
            modOverlayPage.Children.Add(Actions(overlayFilterAction, reset));
            modOverlayPage.Children.Add(status);
            pages.Children.Add(modOverlayPage);
            Closed += delegate { gameHud.Dispose(); };
        }

        private static Slider OverlaySlider(string name, int min, int max, int initial)
        {
            return new LocalizedSlider { Name = name, Minimum = min, Maximum = max, Value = initial, Height = 32,
                TickFrequency = 1, IsSnapToTickEnabled = true, SmallChange = 1 };
        }

        private ComboBox OverlayChoices(string name, params string[] labels)
        {
            var combo = Select(name, labels, Enumerable.Range(0, labels.Length).ToArray());
            combo.Height = 36;
            return combo;
        }

        private static FrameworkElement SliderWithValue(Slider slider, string unit)
        {
            var row = new DockPanel();
            var value = new TextBlock { Width = 46, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            value.SetResourceReference(TextBlock.ForegroundProperty, "PanelInk");
            Action redraw = () => value.Text = ((int)slider.Value).ToString(CultureInfo.InvariantCulture) + unit;
            slider.ValueChanged += delegate { redraw(); };
            redraw();
            DockPanel.SetDock(value, Dock.Right);
            row.Children.Add(value); row.Children.Add(slider);
            return row;
        }

        private static FrameworkElement OverlayRow(string title, string description, FrameworkElement control)
        {
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3), MinHeight = 36 };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(control is CheckBox ? 54 : 194) });
            var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            var caption = Small(title, 13); caption.SetResourceReference(TextBlock.ForegroundProperty, "PanelInk"); caption.FontWeight = FontWeights.SemiBold;
            labels.Children.Add(caption);
            if (description.Length > 0) labels.Children.Add(Small(description, 11));
            row.Children.Add(labels); row.Children.Add(control); Grid.SetColumn(control, 1);
            var panel = control as DockPanel;
            SetNavigationAccessibleName(panel == null ? control : panel.Children[1], title);
            return row;
        }

        private void LoadModOverlayOptions(ModOverlayOptions options)
        {
            overlaySaturation.Value = options.Saturation; overlayContrast.Value = options.Contrast; overlayTemperature.Value = options.Temperature;
            overlayAA.SelectedIndex = options.Antialias; overlayMotion.SelectedIndex = options.MotionBlur;
            overlayFrameGen.IsChecked = options.FrameGeneration; overlayFrameCounter.IsChecked = options.FrameCounter;
            overlayFrameCounter.IsEnabled = options.FrameGeneration;
            overlayAssist.SelectedIndex = options.ColorAssist; overlayAssistStrength.Value = options.AssistStrength;
            overlayClock.IsChecked = options.Clock; overlayClock24.IsChecked = options.Clock24Hour;
            overlayClock24.IsEnabled = overlayTimeZone.IsEnabled = options.Clock;
            overlayTimeZone.SelectedItem = overlayTimeZone.Items.OfType<ComboBoxItem>().FirstOrDefault(item => (string)item.Tag == options.TimeZoneId);
            if (overlayTimeZone.SelectedIndex < 0) overlayTimeZone.SelectedIndex = 0;
            overlayCrosshair.SelectedIndex = options.Crosshair; overlayCrosshairSize.Value = options.CrosshairSize;
            overlayCrosshairColor.SelectedIndex = options.CrosshairColor;
        }

        private ModOverlayOptions ReadModOverlayOptions()
        {
            return new ModOverlayOptions {
                Saturation = (int)overlaySaturation.Value, Contrast = (int)overlayContrast.Value, Temperature = (int)overlayTemperature.Value,
                Antialias = overlayAA.SelectedIndex, MotionBlur = overlayMotion.SelectedIndex, ColorAssist = overlayAssist.SelectedIndex,
                AssistStrength = (int)overlayAssistStrength.Value, FrameGeneration = overlayFrameGen.IsChecked == true,
                FrameCounter = overlayFrameCounter.IsChecked == true, Clock = overlayClock.IsChecked == true,
                Clock24Hour = overlayClock24.IsChecked == true, TimeZoneId = (string)((ComboBoxItem)overlayTimeZone.SelectedItem).Tag,
                Crosshair = overlayCrosshair.SelectedIndex, CrosshairSize = (int)overlayCrosshairSize.Value,
                CrosshairColor = overlayCrosshairColor.SelectedIndex
            };
        }

        private bool SaveModOverlay()
        {
            try {
                if (preferenceReadFailed) throw new InvalidOperationException("偏好文件无法读取，请先修复或移走原文件。");
                var options = ReadModOverlayOptions();
                options.Validate();
                var preferences = PreferencesStore.Load();
                preferences.ModOverlay = options;
                PreferencesStore.Save(preferences);
                savedPreferences.ModOverlay = options;
                WriteModFilters(options);
                if (!Program.Verification) gameHud.Configure(options);
                SetSettingsStatus("叠加层设置已保存。");
                return true;
            }
            catch (Exception error) { SetSettingsStatus("保存失败：" + error.Message); return false; }
        }

        private static void WriteModFilters(ModOverlayOptions options)
        {
            if (Program.Verification) return;
            Directory.CreateDirectory(AppPaths.RainStrapData);
            var path = ModFilterPath;
            using (AtomicJsonFile.AcquireLock(path))
                AtomicJsonFile.Write(path, new JavaScriptSerializer().Serialize(options), File.Exists(path) ? File.ReadAllBytes(path) : null, false);
        }

        private void RefreshModOverlayStatus()
        {
            if (overlayFilterAction == null || riShadeFeedback == null) return;
            overlayFilterAction.Content = riShadeProcess != null ? "停用 RainGlass" : File.Exists(RiShadeInstalled) ? "启用 RainGlass" : "安装 RainGlass";
            overlayFilterAction.IsEnabled = !riShadeBusy && !riShadeStopping && !Program.Verification;
            var feedback = riShadeFeedback.ReadLocalValue(TextBlock.TextProperty) as string;
            overlayFeedback.Text = String.IsNullOrEmpty(feedback) ? "画面选项由 RainGlass 处理。保存设置后，进入 Roblox 并启用滤镜。" : feedback;
        }
    }
}
