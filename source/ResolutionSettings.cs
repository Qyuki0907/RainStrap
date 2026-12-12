using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace RainStrap
{
    internal sealed partial class RainStrapWindow
    {
        private ComboBox resolutionChoice;
        private CheckBox resolutionOnGame, resolutionCustom;
        private Grid resolutionFields;
        private TextBox resolutionWidth, resolutionHeight, resolutionRefresh;
        private DisplayMode[] resolutionPresets = new DisplayMode[0];
        private TextBlock resolutionStatus;
        private Button resolutionTest, resolutionKeep, resolutionRestore;
        private DispatcherTimer resolutionTimer;
        private DisplayMode? originalResolution, appliedResolution;
        private DateTime resolutionDeadline;
        private bool resolutionWaitForGame, resolutionReady = true;

        private FrameworkElement BuildResolutionSection()
        {
            var panel = new StackPanel { Name = "ResolutionSection" };
            panel.Children.Add(Label("分辨率"));
            panel.Children.Add(Hint("切换 Windows 主显示器的分辨率。画面是否拉伸由显卡或显示器的缩放设置决定。"));
            var pickerRow = new DockPanel { Margin = new Thickness(0, 6, 0, 8) };
            resolutionChoice = new LocalizedComboBox { Name = "ResolutionMode", Height = 40, ToolTip = "最高刷新率预设" };
            SetNavigationAccessibleName(resolutionChoice, "最高刷新率预设");
            resolutionCustom = Switch("自定义分辨率和刷新率", "ResolutionCustom");
            resolutionCustom.Margin = new Thickness(14, 0, 0, 0);
            resolutionCustom.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(resolutionCustom, Dock.Right);
            pickerRow.Children.Add(resolutionCustom);
            pickerRow.Children.Add(resolutionChoice);
            panel.Children.Add(pickerRow);
            resolutionFields = new Grid { Name = "ResolutionCustomFields", Margin = new Thickness(0, 2, 0, 12), Visibility = Visibility.Collapsed };
            resolutionWidth = AddResolutionField("宽度（最低 800）", "ResolutionWidth");
            resolutionHeight = AddResolutionField("高度（最低 600）", "ResolutionHeight");
            resolutionRefresh = AddResolutionField("刷新率 Hz（最低 10）", "ResolutionRefresh");
            panel.Children.Add(resolutionFields);
            resolutionOnGame = Switch("运行 Roblox 时自动切换", "ResolutionOnGame");
            panel.Children.Add(resolutionOnGame);
            resolutionTest = Button("试用分辨率", false, "TestResolution");
            resolutionKeep = Button("保留分辨率", true, "ConfirmResolution");
            resolutionRestore = Button("恢复原分辨率", false, "RestoreResolution");
            foreach (var button in new[] { resolutionTest, resolutionKeep, resolutionRestore }) button.Margin = new Thickness(0, 0, 8, 0);
            panel.Children.Add(Actions(resolutionTest, resolutionKeep, resolutionRestore));
            resolutionStatus = Hint(""); resolutionStatus.Name = "ResolutionStatus"; panel.Children.Add(resolutionStatus);
            resolutionTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            resolutionTimer.Tick += delegate { WatchResolution(); };
            resolutionTest.Click += delegate { TryChangeResolution(false); };
            resolutionChoice.SelectionChanged += delegate { if (resolutionCustom.IsChecked != true) ResolutionTargetChanged(); };
            resolutionCustom.Checked += delegate { ResolutionTargetChanged(); };
            resolutionCustom.Unchecked += delegate { ResolutionTargetChanged(); };
            foreach (var field in new[] { resolutionWidth, resolutionHeight, resolutionRefresh })
                field.TextChanged += delegate { if (resolutionCustom.IsChecked == true) ResolutionTargetChanged(); };
            resolutionKeep.Click += delegate {
                resolutionDeadline = DateTime.MinValue;
                resolutionStatus.Text = resolutionWaitForGame ? "已切换分辨率，所有 Roblox 窗口关闭后恢复。" : "已保留分辨率，退出 Rain Strap 时恢复。";
                RefreshResolutionButtons();
            };
            resolutionRestore.Click += delegate {
                resolutionOnGame.IsChecked = false;
                RestoreResolution();
            };
            resolutionOnGame.Click += delegate {
                if (resolutionOnGame.IsChecked == true) {
                    resolutionReady = true; resolutionTimer.Start(); WatchResolution();
                }
                else if (resolutionWaitForGame) RestoreResolution();
            };
            Closed += delegate { RestoreResolution(); resolutionTimer.Stop(); };
            LoadResolutionModes();
            RefreshResolutionButtons();
            return Card(panel);
        }

        private TextBox AddResolutionField(string label, string name)
        {
            int column = resolutionFields.ColumnDefinitions.Count;
            resolutionFields.ColumnDefinitions.Add(new ColumnDefinition());
            var field = new StackPanel { Margin = new Thickness(column == 0 ? 0 : 12, 0, 0, 0) };
            field.Children.Add(Small(label, 11));
            var input = new LocalizedTextBox {
                Name = name, Height = 40, MaxLength = 10, VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 5, 0, 0)
            };
            SetNavigationAccessibleName(input, label);
            field.Children.Add(input); resolutionFields.Children.Add(field); Grid.SetColumn(field, column);
            return input;
        }

        private bool TryGetResolution(out DisplayMode target)
        {
            target = default(DisplayMode);
            if (resolutionCustom.IsChecked == true)
                return DisplayMode.TryCreate(resolutionWidth.Text.Trim(), resolutionHeight.Text.Trim(), resolutionRefresh.Text.Trim(), out target);
            if (!(resolutionChoice.SelectedItem is DisplayMode)) return false;
            target = (DisplayMode)resolutionChoice.SelectedItem;
            return true;
        }

        private void PopulateResolutionFields(DisplayMode mode)
        {
            resolutionWidth.Text = mode.Width.ToString(CultureInfo.InvariantCulture);
            resolutionHeight.Text = mode.Height.ToString(CultureInfo.InvariantCulture);
            resolutionRefresh.Text = mode.Refresh.ToString(CultureInfo.InvariantCulture);
        }

        private void ResolutionTargetChanged()
        {
            resolutionReady = true;
            RefreshResolutionButtons();
            if (originalResolution.HasValue) return;
            DisplayMode target;
            if (resolutionCustom.IsChecked == true && !TryGetResolution(out target))
                resolutionStatus.Text = "请输入有效整数，最低为 800 × 600、10 Hz。";
            else
                ShowCurrentResolution();
        }

        private void LoadResolutionPreference(LauncherPreferences preferences)
        {
            DisplayMode saved;
            if (!DisplayMode.TryParse(preferences.RobloxDisplayMode, out saved)) return;
            int index = Array.FindIndex(resolutionPresets, mode => mode.Key == saved.Key);
            if (index >= 0) resolutionChoice.SelectedIndex = index;
            PopulateResolutionFields(saved);
            resolutionCustom.IsChecked = preferences.RobloxCustomResolution || index < 0;
            if (preferences.RobloxAutoResolution && !Program.Verification) {
                resolutionOnGame.IsChecked = true;
                resolutionTimer.Start();
            }
        }

        private void ReadResolutionPreference(LauncherPreferences preferences)
        {
            DisplayMode target;
            if (!TryGetResolution(out target)) {
                if (resolutionCustom.IsChecked == true)
                    throw new InvalidOperationException("请输入有效整数，最低为 800 × 600、10 Hz。");
                return;
            }
            preferences.RobloxDisplayMode = target.Key;
            preferences.RobloxCustomResolution = resolutionCustom.IsChecked == true;
            preferences.RobloxAutoResolution = resolutionOnGame.IsChecked == true;
        }

        private void LoadResolutionModes()
        {
            try {
                var current = DisplayMode.Current();
                resolutionPresets = DisplayMode.HighestRefreshPresets(DisplayMode.Available(current));
                resolutionChoice.ItemsSource = resolutionPresets;
                int index = Array.FindIndex(resolutionPresets, mode => mode.Width == current.Width && mode.Height == current.Height);
                resolutionChoice.SelectedIndex = index >= 0 ? index : resolutionPresets.Length == 0 ? -1 : 0;
                PopulateResolutionFields(current);
                resolutionStatus.Text = "当前分辨率 " + current;
            }
            catch (InvalidOperationException error) { resolutionStatus.Text = error.Message; }
        }

        private void ShowCurrentResolution()
        {
            try { resolutionStatus.Text = "当前分辨率 " + DisplayMode.Current(); }
            catch (InvalidOperationException error) { resolutionStatus.Text = error.Message; }
        }

        private void TryChangeResolution(bool forGame)
        {
            DisplayMode requested;
            if (Program.Verification || originalResolution.HasValue || !TryGetResolution(out requested)) return;
            try {
                var current = DisplayMode.Current();
                var target = requested.WithDisplayFormat(current);
                if (DisplayMode.Same(current, target)) { resolutionStatus.Text = "当前已使用所选分辨率。"; return; }
                var listed = resolutionCustom.IsChecked != true || DisplayMode.Available(current).Any(mode => DisplayMode.Same(mode, target));
                target.Apply();
                originalResolution = current;
                appliedResolution = target;
                resolutionWaitForGame = forGame;
                resolutionDeadline = forGame && listed ? DateTime.MinValue : DateTime.UtcNow.AddSeconds(15);
                resolutionStatus.Text = resolutionDeadline == DateTime.MinValue ? "已切换分辨率，所有 Roblox 窗口关闭后恢复。" : "请在 15 秒内确认，超时将恢复原分辨率。";
                resolutionTimer.Start();
                RefreshResolutionButtons();
                appliedResolution = DisplayMode.Current();
            }
            catch (InvalidOperationException error) { resolutionStatus.Text = error.Message; }
        }

        private void WatchResolution()
        {
            if (Program.Verification) return;
            if (resolutionDeadline != DateTime.MinValue && DateTime.UtcNow >= resolutionDeadline) {
                resolutionReady = false;
                RestoreResolution();
                return;
            }
            if (resolutionOnGame.IsChecked != true) return;
            bool game = RobloxLocator.RunningCount() > 0;
            if (!game) {
                resolutionReady = true;
                if (resolutionWaitForGame) RestoreResolution();
            }
            else if (resolutionReady && !originalResolution.HasValue) {
                resolutionReady = false;
                TryChangeResolution(true);
            }
        }

        private void RestoreResolution()
        {
            if (originalResolution.HasValue) {
                try {
                    if (DisplayMode.Same(DisplayMode.Current(), appliedResolution.Value)) originalResolution.Value.Apply();
                    resolutionStatus.Text = "已结束分辨率切换。";
                    originalResolution = null; appliedResolution = null;
                    resolutionWaitForGame = false;
                }
                catch (InvalidOperationException error) { resolutionStatus.Text = error.Message; }
            }
            resolutionDeadline = DateTime.MinValue;
            if (resolutionOnGame.IsChecked != true) resolutionTimer.Stop();
            RefreshResolutionButtons();
        }

        private void RefreshResolutionButtons()
        {
            bool active = originalResolution.HasValue;
            bool custom = resolutionCustom.IsChecked == true;
            DisplayMode target;
            resolutionTest.IsEnabled = !active && TryGetResolution(out target);
            resolutionChoice.IsEnabled = !active && !custom && resolutionPresets.Length != 0;
            resolutionCustom.IsEnabled = !active;
            resolutionFields.IsEnabled = !active;
            resolutionFields.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
            resolutionKeep.Visibility = resolutionDeadline != DateTime.MinValue ? Visibility.Visible : Visibility.Collapsed;
            resolutionRestore.IsEnabled = active;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct DisplayMode
    {
        private const uint MinimumWidth = 800, MinimumHeight = 600, MinimumRefresh = 10;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] private string device;
        private ushort specVersion, driverVersion, size, driverExtra;
        private uint fields;
        private int monitorX, monitorY;
        private uint orientation, fixedOutput;
        private short color, duplex, yResolution, ttOption, collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] private string form;
        private ushort logicalPixels;
        private uint bits, width, height, flags, refresh, icmMethod, icmIntent, media, dither, reserved1, reserved2, panningWidth, panningHeight;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplaySettings(string deviceName, int index, ref DisplayMode mode);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int ChangeDisplaySettings(ref DisplayMode mode, uint options);

        private static DisplayMode Empty() { return new DisplayMode { size = (ushort)Marshal.SizeOf(typeof(DisplayMode)) }; }

        internal static DisplayMode Current()
        {
            var mode = Empty();
            if (!EnumDisplaySettings(null, -1, ref mode)) throw new InvalidOperationException("无法读取主显示器分辨率。");
            return mode;
        }

        internal static DisplayMode[] Available(DisplayMode current)
        {
            var modes = new List<DisplayMode>();
            for (int index = 0; ; index++) {
                var mode = Empty();
                if (!EnumDisplaySettings(null, index, ref mode)) break;
                if (mode.bits == current.bits && mode.orientation == current.orientation &&
                    mode.width >= MinimumWidth && mode.height >= MinimumHeight && mode.refresh >= MinimumRefresh) modes.Add(mode);
            }
            return modes.GroupBy(mode => new { mode.width, mode.height, mode.refresh }).Select(group => group.First())
                .OrderByDescending(mode => mode.width).ThenByDescending(mode => mode.height).ThenByDescending(mode => mode.refresh).ToArray();
        }

        internal static DisplayMode[] HighestRefreshPresets(DisplayMode[] modes)
        {
            if (modes.Length == 0) return modes;
            uint maximum = modes.Max(mode => mode.refresh);
            return modes.Where(mode => mode.refresh == maximum).ToArray();
        }

        internal static bool TryCreate(string width, string height, string refresh, out DisplayMode mode)
        {
            mode = Empty();
            return UInt32.TryParse(width, NumberStyles.None, CultureInfo.InvariantCulture, out mode.width) &&
                UInt32.TryParse(height, NumberStyles.None, CultureInfo.InvariantCulture, out mode.height) &&
                UInt32.TryParse(refresh, NumberStyles.None, CultureInfo.InvariantCulture, out mode.refresh) &&
                mode.width >= MinimumWidth && mode.height >= MinimumHeight && mode.refresh >= MinimumRefresh;
        }

        internal static bool TryParse(string key, out DisplayMode mode)
        {
            mode = default(DisplayMode);
            if (String.IsNullOrEmpty(key)) return false;
            int dimensions = key.IndexOf('x');
            int frequency = key.IndexOf('@');
            return dimensions > 0 && frequency > dimensions + 1 &&
                TryCreate(key.Substring(0, dimensions), key.Substring(dimensions + 1, frequency - dimensions - 1),
                    key.Substring(frequency + 1), out mode);
        }

        internal DisplayMode WithDisplayFormat(DisplayMode current)
        {
            current.width = width; current.height = height; current.refresh = refresh;
            return current;
        }

        internal static bool Same(DisplayMode first, DisplayMode second)
        {
            return first.width == second.width && first.height == second.height && first.refresh == second.refresh && first.bits == second.bits &&
                first.orientation == second.orientation;
        }

        internal void Apply()
        {
            if (!CanApply()) throw new InvalidOperationException("显示驱动不支持所选分辨率和刷新率。");
            if (ApplyWithFlags(0) != 0)
                throw new InvalidOperationException("Windows 无法切换到所选分辨率。");
        }

        internal bool CanApply() { return ApplyWithFlags(2) == 0; }

        private int ApplyWithFlags(uint options)
        {
            var mode = this;
            mode.fields = 0x00040000 | 0x00080000 | 0x00100000 | 0x00400000;
            return ChangeDisplaySettings(ref mode, options);
        }

        internal string Key { get { return String.Format(CultureInfo.InvariantCulture, "{0}x{1}@{2}", width, height, refresh); } }
        internal uint Width { get { return width; } }
        internal uint Height { get { return height; } }
        internal uint Refresh { get { return refresh; } }

        public override string ToString() { return width + " × " + height + "  ·  " + refresh + " Hz"; }
    }
}
