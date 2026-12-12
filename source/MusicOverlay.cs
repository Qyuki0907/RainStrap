using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace RainStrap
{
    public sealed class MusicOverlayShortcut
    {
        public bool Enabled { get; set; }
        public string KeyName { get; set; }
        public int Modifiers { get; set; }
        public MusicOverlayShortcut() { Enabled = true; KeyName = "Insert"; }
        internal static bool Accepts(Key key)
        {
            return key >= Key.Back && key <= Key.OemClear && key != Key.Escape && key != Key.LeftShift && key != Key.RightShift &&
                key != Key.LeftCtrl && key != Key.RightCtrl && key != Key.LeftAlt && key != Key.RightAlt && key != Key.LWin && key != Key.RWin &&
                key != Key.System && key != Key.ImeProcessed && key != Key.DeadCharProcessed;
        }
        internal void Validate()
        {
            Key key; if (KeyName == null || !Enum.TryParse<Key>(KeyName, out key) || !Accepts(key) || Modifiers < 0 || Modifiers > 15) throw new InvalidDataException("播放器快捷键无效。");
        }
        internal int VirtualKey { get { return KeyInterop.VirtualKeyFromKey((Key)Enum.Parse(typeof(Key), KeyName)); } }
        internal string Caption { get { return ((Modifiers & 2) != 0 ? "Ctrl + " : "") + ((Modifiers & 1) != 0 ? "Alt + " : "") + ((Modifiers & 4) != 0 ? "Shift + " : "") + ((Modifiers & 8) != 0 ? "Win + " : "") + (KeyName == "Insert" ? "Insert" : KeyName); } }
    }

    internal sealed class MusicHotkeyController : IDisposable
    {
        internal const int HotkeyId = 0x524D;
        private readonly Window owner;
        private readonly Action toggle;
        private readonly bool verification;
        private readonly ForegroundEvent foregroundChanged;
        private HwndSource source;
        private IntPtr monitor;
        private DispatcherTimer fallback;
        private bool registered, disposed, conflict, suspended;
        private uint lastPid = UInt32.MaxValue;
        private bool lastAllowed;
        private MusicOverlayShortcut shortcut;
        private readonly uint ownPid = (uint)Process.GetCurrentProcess().Id;
        private delegate void ForegroundEvent(IntPtr hook, uint kind, IntPtr window, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, ForegroundEvent callback, uint process, uint thread, uint flags);
        [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr window, int id);
        internal MusicHotkeyController(Window parent, MusicOverlayShortcut value, Action pressed, bool isVerification)
        {
            owner = parent; shortcut = value; toggle = pressed; verification = isVerification;
            foregroundChanged = delegate { if (!disposed) owner.Dispatcher.BeginInvoke(new Action(UpdateRegistration)); };
            if (new WindowInteropHelper(owner).Handle != IntPtr.Zero) Start(); else owner.SourceInitialized += OnSourceInitialized;
        }
        private void OnSourceInitialized(object sender, EventArgs args) { Start(); }
        private void Start()
        {
            if (disposed || source != null) return;
            source = HwndSource.FromHwnd(new WindowInteropHelper(owner).Handle); if (source == null) return; source.AddHook(Hook);
            if (!verification) {
                monitor = SetWinEventHook(3, 3, IntPtr.Zero, foregroundChanged, 0, 0, 0);
                if (monitor == IntPtr.Zero) { fallback = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) }; fallback.Tick += delegate { UpdateRegistration(); }; fallback.Start(); }
            }
            UpdateRegistration();
        }
        internal static bool RobloxProcess(string name) { return String.Equals(name, "RobloxPlayerBeta", StringComparison.OrdinalIgnoreCase) || String.Equals(name, "RobloxPlayer", StringComparison.OrdinalIgnoreCase); }
        internal static bool RobloxWindow(IntPtr window)
        {
            if (window == IntPtr.Zero || !IsWindow(window)) return false;
            uint pid; GetWindowThreadProcessId(window, out pid);
            try { using (var process = Process.GetProcessById((int)pid)) return RobloxProcess(process.ProcessName); } catch (Exception) { return false; }
        }
        private bool InScope()
        {
            if (verification) return true;
            uint pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            if (pid == ownPid) return true;
            if (pid == lastPid) return lastAllowed;
            lastPid = pid; lastAllowed = false;
            try { using (var process = Process.GetProcessById((int)pid)) lastAllowed = RobloxProcess(process.ProcessName); } catch (Exception) { }
            return lastAllowed;
        }
        internal string Status { get { return !shortcut.Enabled ? "快捷键已关闭，仍可点击按钮打开独立面板。" : conflict ? "快捷键被其他程序占用，请换一个按键或组合键。" : "已保存：" + shortcut.Caption + "，Roblox 或 Rain Strap 在前台时呼出 / 收起。"; } }
        internal void Configure(MusicOverlayShortcut value) { value.Validate(); shortcut = value; Unregister(); UpdateRegistration(); }
        internal void Suspend(bool editing) { suspended = editing; UpdateRegistration(); }
        private void UpdateRegistration()
        {
            if (disposed || source == null) return;
            bool needed = shortcut.Enabled && !suspended && InScope();
            if (!needed) { Unregister(); return; }
            if (registered || verification) return;
            registered = RegisterHotKey(source.Handle, HotkeyId, (uint)shortcut.Modifiers | 0x4000, (uint)shortcut.VirtualKey); conflict = !registered;
        }
        private IntPtr Hook(IntPtr window, int message, IntPtr first, IntPtr second, ref bool handled)
        {
            if (message == 0x0312 && first.ToInt32() == HotkeyId && shortcut.Enabled && !suspended && InScope()) { handled = true; toggle(); }
            return IntPtr.Zero;
        }
        private void Unregister() { if (registered && source != null) UnregisterHotKey(source.Handle, HotkeyId); registered = conflict = false; }
        public void Dispose() { if (disposed) return; disposed = true; Unregister(); if (fallback != null) fallback.Stop(); owner.SourceInitialized -= OnSourceInitialized; if (monitor != IntPtr.Zero) UnhookWinEvent(monitor); if (source != null) source.RemoveHook(Hook); }
    }

    internal sealed class MusicOverlayWindow : LocalizedWindow
    {
        private readonly Grid root;
        private bool disposing;
        internal event Action HideRequested;
        internal MusicOverlayWindow(Window parent, bool verification)
        {
            Title = "Rain Strap · 音乐播放器"; Name = "MusicOverlayWindow"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.CanResize;
            Width = 960; Height = 720; MinWidth = 880; MinHeight = 620; ShowInTaskbar = false; Topmost = true; ShowActivated = !verification;
            RoundedWindowFrame.Attach(this); Resources = parent.Resources;
            SetBinding(FontFamilyProperty, new Binding("FontFamily") { Source = parent });
            root = new Grid(); root.SetResourceReference(Panel.BackgroundProperty, "PanelPopup"); Content = root;
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 14, 17, 0) };
            var hide = new LocalizedButton { Name = "MusicOverlayHide", Content = "×", Width = 34, Height = 32, Padding = new Thickness(0), Style = (Style)parent.Resources["QuietButton"], MinHeight = 0, ToolTip = "收起播放器（继续播放）" };
            hide.Click += delegate { RequestHide(); }; actions.Children.Add(hide); root.Children.Add(actions); Panel.SetZIndex(actions, 20);
            Closing += delegate(object sender, System.ComponentModel.CancelEventArgs args) { if (!disposing) { args.Cancel = true; RequestHide(); } };
            StateChanged += delegate { if (WindowState == WindowState.Minimized) { WindowState = WindowState.Normal; RequestHide(); } };
            if (verification) { WindowStartupLocation = WindowStartupLocation.Manual; Left = parent.Left; Top = parent.Top; }
            else { WindowStartupLocation = WindowStartupLocation.CenterScreen; Rect area = SystemParameters.WorkArea; Width = Math.Min(960, area.Width); Height = Math.Min(720, area.Height); }
        }
        internal void Attach(MusicPanel page) { root.Children.Insert(0, page); }
        internal void Detach(MusicPanel page) { root.Children.Remove(page); }
        internal void ShowPlayer()
        {
            PanelMotion.Stop(root);
            bool animate = SystemParameters.ClientAreaAnimation;
            root.Opacity = animate ? 0 : 1;
            Show();
            root.Opacity = 1;
            if (animate) PanelMotion.Reveal(root, 240, 2.5, 0.988, null);
        }
        internal void HidePlayer()
        {
            PanelMotion.Stop(root);
            root.Opacity = 1;
            Hide();
        }
        private void RequestHide() { if (HideRequested != null) HideRequested(); else HidePlayer(); }
        internal void DisposeWindow() { PanelMotion.Stop(root); disposing = true; Close(); }
    }
}
