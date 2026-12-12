using System;
using System.Windows;
using System.Windows.Controls;

namespace RainStrap
{
    internal sealed partial class MusicPanel
    {
        internal DesktopLyricController Desktop;
        private void ShowDesktopLyrics()
        {
            OpenDrawer("桌面歌词与弹幕"); showingQueue = false;
            var options = Player.Preferences.DesktopLyrics;
            CookieNote("透明悬浮在游戏和桌面上，原文 / 翻译随播放进度同步。锁定后点击直接穿过歌词落到游戏。", "DesktopLyricDescription", 12);
            var enabled = new LocalizedCheckBox { Name = "DesktopLyricEnabled", Content = "开启桌面歌词", IsChecked = options.Enabled, FontSize = 14, Margin = new Thickness(0, 8, 0, 12) }; enabled.SetResourceReference(Control.ForegroundProperty, "PanelInk"); drawerContent.Children.Add(enabled);
            var actions = new WrapPanel();
            var locked = Action(options.Locked ? "解锁并调整位置" : "锁定 · 鼠标穿透", "DesktopLyricToggleLock", delegate { Desktop.SetLocked(!options.Locked); }); actions.Children.Add(locked);
            actions.Children.Add(Action("重置歌词位置", "DesktopLyricResetPosition", delegate {
                options.HasPosition = false; options.Left = SystemParameters.WorkArea.Left + 48; options.Top = SystemParameters.WorkArea.Top + 64;
                if (Desktop.Window != null) { Desktop.Window.Left = options.Left; Desktop.Window.Top = options.Top; }
                Desktop.Configure();
            })); drawerContent.Children.Add(actions);
            var state = Text("", 11, "PanelMuted"); state.Name = "DesktopLyricLockState"; state.TextWrapping = TextWrapping.Wrap; state.Margin = new Thickness(0, 8, 0, 12); drawerContent.Children.Add(state);
            Action sync = delegate {
                locked.Content = options.Locked ? "解锁并调整位置" : "锁定 · 鼠标穿透";
                enabled.IsChecked = options.Enabled;
                state.Text = options.Locked ? "已锁定：不接收鼠标，游戏操作不会点到歌词。" : "未锁定：拖动桌面歌词调整位置，完成后点击锁定。";
                state.Text += Desktop.Window != null && Desktop.Window.HotkeyAvailable ? " Ctrl + Alt + L 可切换锁定。" : " 可随时回到此处解锁。";
            };
            enabled.Checked += delegate { if (!options.Enabled) Desktop.SetEnabled(true); sync(); };
            enabled.Unchecked += delegate { if (options.Enabled) Desktop.SetEnabled(false); sync(); };
            Desktop.StateChanged += sync;
            state.Unloaded += delegate { Desktop.StateChanged -= sync; };
            sync();
            drawerContent.Children.Add(Text("弹幕样式", 12, "PanelInk"));
            var style = new LocalizedComboBox { Name = "DesktopLyricStyle", Height = 36, Margin = new Thickness(0, 6, 0, 8), Style = MakeComboStyle() };
            string[] styles = { "Subtitle", "Float", "Carousel", "Danmaku" };
            foreach (string name in new[] { "双行字幕", "轻盈浮现", "纵向轮播", "横向弹幕" }) style.Items.Add(name);
            style.SelectedIndex = Array.IndexOf(styles, options.Style); drawerContent.Children.Add(style);
            style.SelectionChanged += delegate { options.Style = styles[style.SelectedIndex]; Desktop.Configure(); };
            var translations = new LocalizedCheckBox { Name = "DesktopLyricTranslation", Content = "显示翻译（歌词中有翻译时）", IsChecked = options.Translation, FontSize = 12, Margin = new Thickness(0, 5, 0, 8) }; translations.SetResourceReference(Control.ForegroundProperty, "PanelInk"); drawerContent.Children.Add(translations);
            translations.Checked += delegate { options.Translation = true; Desktop.Configure(); }; translations.Unchecked += delegate { options.Translation = false; Desktop.Configure(); };
            var words = new LocalizedCheckBox { Name = "DesktopLyricWords", Content = "逐字高亮（需要自带逐字时间）", IsChecked = options.WordHighlight, FontSize = 12, Margin = new Thickness(0, 0, 0, 12) }; words.SetResourceReference(Control.ForegroundProperty, "PanelInk"); drawerContent.Children.Add(words);
            words.Checked += delegate { options.WordHighlight = true; Desktop.Configure(); }; words.Unchecked += delegate { options.WordHighlight = false; Desktop.Configure(); };
            drawerContent.Children.Add(Text("歌词颜色", 12, "PanelInk"));
            var color = new LocalizedComboBox { Name = "DesktopLyricColor", Height = 36, Margin = new Thickness(0, 6, 0, 12), Style = MakeComboStyle() };
            string[] colors = { "Peach", "Ice", "White", "Theme", "Custom" }; foreach (string name in new[] { "蜜桃粉", "冰蓝", "纯白", "跟随启动器主题", "自定义" }) color.Items.Add(name); color.SelectedIndex = Array.IndexOf(colors, options.Color); drawerContent.Children.Add(color);
            var custom = new ColorEditor("自定义歌词颜色", "DesktopLyricCustomColor", options.CustomColor) { Visibility = options.Color == "Custom" ? Visibility.Visible : Visibility.Collapsed };
            drawerContent.Children.Add(custom);
            custom.ColorChanged += delegate { options.CustomColor = custom.Hex; Desktop.Configure(); };
            color.SelectionChanged += delegate { if (color.SelectedIndex < 0) return; options.Color = colors[color.SelectedIndex]; custom.Visibility = options.Color == "Custom" ? Visibility.Visible : Visibility.Collapsed; Desktop.Configure(); };
            DesktopSlider("字号", "DesktopLyricFont", 18, 56, options.FontSize, delegate(double value) { options.FontSize = value; });
            DesktopSlider("文字透明度", "DesktopLyricOpacity", 35, 100, options.Opacity, delegate(double value) { options.Opacity = value; });
            DesktopSlider("显示宽度", "DesktopLyricWidth", 420, 1200, options.Width, delegate(double value) { options.Width = value; });
            drawerContent.Children.Add(Text("动画刷新", 12, "PanelInk"));
            var performance = new LocalizedComboBox { Name = "DesktopLyricRefresh", Height = 36, Margin = new Thickness(0, 6, 0, 8), Style = MakeComboStyle() }; performance.Items.Add("省电 · 15 帧 / 秒（默认）"); performance.Items.Add("平衡 · 30 帧 / 秒"); performance.SelectedIndex = options.FramesPerSecond == 15 ? 0 : 1; drawerContent.Children.Add(performance);
            performance.SelectionChanged += delegate { options.FramesPerSecond = performance.SelectedIndex == 0 ? 15 : 30; Desktop.Configure(); };
            CookieNote("与音乐播放器共用同一进程和时间轴。普通字幕只在切句时重绘；逐字与弹幕按所选帧率刷新，暂停、关闭及无歌词时停表。设置自动保存。", "DesktopLyricEfficiency", 10);
        }
        private void DesktopSlider(string caption, string name, double minimum, double maximum, double initial, Action<double> write)
        {
            var label = Text(caption + "  " + initial.ToString("0"), 12, "PanelInk"); label.Margin = new Thickness(0, 6, 0, 2); drawerContent.Children.Add(label);
            var slider = new LocalizedSlider { Name = name, Minimum = minimum, Maximum = maximum, Value = initial, IsSnapToTickEnabled = true, TickFrequency = 1, Height = 26, Style = MakeSliderStyle(), Margin = new Thickness(0, 4, 0, 8) }; drawerContent.Children.Add(slider);
            slider.ValueChanged += delegate { write(slider.Value); label.Text = caption + "  " + slider.Value.ToString("0"); Desktop.Configure(); };
        }
    }
}
