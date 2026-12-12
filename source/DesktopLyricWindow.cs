using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace RainStrap
{
    internal sealed class DesktopLyricWindow : LocalizedWindow
    {
        private const int LockHotkey = 0x5253;
        private readonly DesktopLyricOptions options;
        private readonly Action changed;
        private readonly bool verification;
        private readonly Border surface;
        private readonly DockPanel tools;
        private readonly TextBlock empty;
        private readonly Button lockButton;
        private HwndSource source;
        private bool hotkey;
        internal readonly DesktopLyricInk Ink;
        internal bool HotkeyAvailable { get { return hotkey; } }
        internal bool Locked { get { return options.Locked; } }
        internal event Action Dismissed;
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong32(IntPtr window, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong32(IntPtr window, int index, int value);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLong64(IntPtr window, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLong64(IntPtr window, int index, IntPtr value);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int left, int top, int width, int height, uint flags);
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr window, int id);
        internal static long NativeStyle(IntPtr window) { return IntPtr.Size == 8 ? GetWindowLong64(window, -20).ToInt64() : GetWindowLong32(window, -20); }
        internal static long LockStyle(long style, bool locked) { return locked ? style | 0x20L | 0x08000000L | 0x80L : (style & ~0x20L) | 0x08000000L | 0x80L; }
        internal DesktopLyricWindow(Window parent, DesktopLyricOptions value, Action onChanged, bool isVerification)
        {
            options = value; changed = onChanged; verification = isVerification;
            Title = "Rain Strap 桌面歌词"; Name = "DesktopLyricWindow";
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent;
            ShowInTaskbar = false; ShowActivated = false; Topmost = true; Width = value.Width; Height = 270;
            WindowStartupLocation = WindowStartupLocation.Manual;
            surface = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Padding = new Thickness(2) };
            var root = new Grid(); root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) }); root.RowDefinitions.Add(new RowDefinition());
            tools = new DockPanel { Margin = new Thickness(12, 0, 5, 0), LastChildFill = true };
            var actions = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(actions, Dock.Right);
            lockButton = Tool("锁定", "DesktopLyricLock", delegate { SetLocked(true); }); actions.Children.Add(lockButton);
            actions.Children.Add(Tool("关闭", "DesktopLyricClose", delegate { if (Dismissed != null) Dismissed(); })); tools.Children.Add(actions);
            var label = new LocalizedTextBlock { Text = "Rain Strap · 拖动调整位置", Foreground = Brushes.White, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
            label.MouseLeftButtonDown += Drag; tools.Children.Add(label); root.Children.Add(tools);
            Ink = new DesktopLyricInk(); root.Children.Add(Ink); Grid.SetRow(Ink, 1);
            empty = new LocalizedTextBlock { Name = "DesktopLyricHint", Text = "播放一首有同步歌词的歌曲\n锁定后鼠标穿透 · Ctrl + Alt + L 切换锁定", Foreground = Brushes.White, Opacity = 0.8, FontSize = 16, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(20) };
            root.Children.Add(empty); Grid.SetRow(empty, 1); surface.Child = root; Content = surface;
            surface.MouseLeftButtonDown += Drag;
            if (verification) { Left = parent.Left; Top = parent.Top; }
            else { Rect area = SystemParameters.WorkArea; Left = value.HasPosition ? value.Left : area.Left + 48; Top = value.HasPosition ? value.Top : area.Top + 64; }
            SourceInitialized += delegate {
                source = (HwndSource)PresentationSource.FromVisual(this); source.AddHook(Hook); ApplyNativeLock();
                if (!verification) hotkey = RegisterHotKey(source.Handle, LockHotkey, 0x4003, 0x4C);
                FitToScreen();
            };
            Closed += delegate { if (source != null) { if (hotkey) UnregisterHotKey(source.Handle, LockHotkey); source.RemoveHook(Hook); } hotkey = false; };
            Loaded += delegate { ApplyAppearance(); };
        }
        private Button Tool(string text, string name, Action clicked)
        {
            var button = new LocalizedButton { Name = name, Content = text, Padding = new Thickness(9, 3, 9, 3), Margin = new Thickness(3, 1, 3, 1), FontSize = 11, Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromArgb(35, 255, 255, 255)), BorderThickness = new Thickness(0), Focusable = false, Cursor = Cursors.Hand, Style = null };
            var template = new ControlTemplate(typeof(Button)); var border = new FrameworkElementFactory(typeof(Border)); border.SetValue(Border.CornerRadiusProperty, new CornerRadius(7)); border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty)); var presenter = new FrameworkElementFactory(typeof(ContentPresenter)); presenter.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty)); border.AppendChild(presenter); template.VisualTree = border; button.Template = template;
            button.Click += delegate { clicked(); }; return button;
        }
        private void Drag(object sender, MouseButtonEventArgs args)
        {
            if (options.Locked || args.Handled || args.OriginalSource is Button) return;
            args.Handled = true;
            try { DragMove(); options.Left = Left; options.Top = Top; options.HasPosition = true; changed(); } catch (InvalidOperationException) { }
        }
        internal void SetLocked(bool value)
        { options.Locked = value; ApplyAppearance(); ApplyNativeLock(); changed(); }
        private void ApplyNativeLock()
        {
            if (source == null) return;
            long style = LockStyle(NativeStyle(source.Handle), options.Locked);
            if (IntPtr.Size == 8) SetWindowLong64(source.Handle, -20, new IntPtr(style)); else SetWindowLong32(source.Handle, -20, (int)style);
            SetWindowPos(source.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0010 | 0x0001 | 0x0002 | 0x0020);
        }
        private IntPtr Hook(IntPtr handle, int message, IntPtr first, IntPtr second, ref bool handled)
        {
            if (message == 0x0312 && first.ToInt32() == LockHotkey) { SetLocked(!options.Locked); handled = true; }
            if (message == 0x0084 && options.Locked) { handled = true; return new IntPtr(-1); }
            if (message == 0x0021) { handled = true; return new IntPtr(3); }
            if (message == 0x007E || message == 0x02E0) Dispatcher.BeginInvoke(new Action(FitToScreen));
            return IntPtr.Zero;
        }
        internal void ApplyAppearance()
        {
            Width = options.Width;
            Height = Math.Max(230, options.FontSize * (options.Style == "Carousel" ? 5.3 : 4.1) + 60);
            surface.Background = options.Locked ? Brushes.Transparent : new SolidColorBrush(Color.FromArgb(45, 18, 23, 38));
            surface.BorderBrush = options.Locked ? Brushes.Transparent : new SolidColorBrush(Color.FromArgb(70, 210, 225, 255));
            tools.Visibility = options.Locked ? Visibility.Hidden : Visibility.Visible;
            empty.Visibility = options.Locked || !String.IsNullOrEmpty(Ink.PrimaryText) ? Visibility.Collapsed : Visibility.Visible;
            lockButton.ToolTip = "锁定并穿透鼠标。可在启动器中解锁，或使用 Ctrl + Alt + L。";
        }
        internal void Frame(IList<LyricLine> lines, int index, double position, double duration, Color theme, FontFamily family, bool animate)
        {
            Ink.Frame(lines, index, position, duration, options, theme, family, animate);
            empty.Visibility = options.Locked || !String.IsNullOrEmpty(Ink.PrimaryText) ? Visibility.Collapsed : Visibility.Visible;
        }
        internal void FitToScreen()
        {
            if (verification || source == null) return;
            var areas = new List<Rect>(); var transform = new MatrixTransform(source.CompositionTarget.TransformFromDevice);
            foreach (var screen in System.Windows.Forms.Screen.AllScreens) { var work = screen.WorkingArea; areas.Add(transform.TransformBounds(new Rect(work.X, work.Y, work.Width, work.Height))); }
            var result = Clamp(new Rect(Left, Top, Width, Height), areas); Left = result.Left; Top = result.Top;
        }
        internal static Rect Clamp(Rect proposed, IEnumerable<Rect> areas)
        {
            Rect selected = SystemParameters.WorkArea; double best = Double.MaxValue;
            foreach (Rect area in areas) {
                double distanceX = Math.Max(area.Left - proposed.Right, Math.Max(0, proposed.Left - area.Right));
                double distanceY = Math.Max(area.Top - proposed.Bottom, Math.Max(0, proposed.Top - area.Bottom)); double distance = distanceX * distanceX + distanceY * distanceY;
                if (distance < best) { best = distance; selected = area; }
            }
            return new Rect(Math.Max(selected.Left, Math.Min(proposed.Left, selected.Right - proposed.Width)), Math.Max(selected.Top, Math.Min(proposed.Top, selected.Bottom - proposed.Height)), proposed.Width, proposed.Height);
        }
    }
}
