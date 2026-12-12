using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace RainStrap
{
    internal sealed class MusicGameHost : IDisposable
    {
        private readonly IntPtr game;
        private readonly uint gameProcess;
        private readonly Grid root;
        private readonly MusicPanel page;
        private readonly Action dismiss;
        private readonly WinEvent changed;
        private HwndSource source;
        private IntPtr events, foregroundEvents;
        private DispatcherTimer fallback;
        private bool disposed, queued, dragging, effective, dragFrameAttached;
        private Image dragPreview;
        private Visibility previousPageVisibility;
        private int lastDragX, lastDragY;
        private double dragMoveMilliseconds;
        private int dragMoves;
        private Point dragOrigin;
        private int left, top, dragLeft, dragTop;
        private readonly double scale;
        private delegate void WinEvent(IntPtr hook, uint kind, IntPtr window, int objectId, int childId, uint thread, uint time);
        [StructLayout(LayoutKind.Sequential)] internal struct NativeRect { internal int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] internal static extern bool GetClientRect(IntPtr window, out NativeRect rectangle);
        [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] internal static extern IntPtr GetAncestor(IntPtr window, uint flags);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
        [DllImport("user32.dll")] private static extern IntPtr SetFocus(IntPtr window);
        [DllImport("user32.dll")] internal static extern IntPtr GetParent(IntPtr window);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint point);
        [StructLayout(LayoutKind.Sequential)] private struct NativePoint { internal int X, Y; }
        [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, WinEvent callback, uint process, uint thread, uint flags);
        [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
        internal IntPtr Handle { get { return source == null || source.IsDisposed || disposed ? IntPtr.Zero : source.Handle; } }
        internal IntPtr Game { get { return game; } }
        internal bool EffectiveVisible { get { return effective && !disposed; } }
        internal Grid Root { get { return root; } }
        internal Rect Bounds { get { return new Rect(left, top, Math.Round(960 * scale), Math.Round(720 * scale)); } }
        internal bool Dragging { get { return dragging; } }
        internal bool HasDragPreview { get { return dragPreview != null; } }
        internal double LastDragMoveMilliseconds { get; private set; }
        internal int LastDragMoves { get; private set; }

        internal MusicGameHost(Window launcher, IntPtr target, MusicPanel music, Action hide)
        {
            if (!IsWindow(target) || !Program.Verification && !MusicHotkeyController.RobloxWindow(target)) throw new InvalidOperationException("游戏窗口已关闭，请返回 Roblox 后重新打开播放器。");
            game = target; GetWindowThreadProcessId(game, out gameProcess); page = music; dismiss = hide;
            var launcherSource = PresentationSource.FromVisual(launcher); scale = launcherSource == null || launcherSource.CompositionTarget == null ? 1 : launcherSource.CompositionTarget.TransformToDevice.M11;
            NativeRect client; GetClientRect(game, out client);
            left = Math.Max(16, (client.Right - (int)Math.Round(960 * scale)) / 2); top = Math.Max(16, (client.Bottom - (int)Math.Round(720 * scale)) / 2);
            root = new Grid { Width = 960, Height = 720, ClipToBounds = true, Resources = launcher.Resources };
            root.SetResourceReference(Panel.BackgroundProperty, "PanelPopup");
            BindingOperations.SetBinding(root, TextElement.FontFamilyProperty, new Binding("FontFamily") { Source = launcher });
            var mask = new DrawingBrush(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(0, 0, 960, 720), RoundedWindowFrame.Radius, RoundedWindowFrame.Radius))) { Stretch = Stretch.Fill }; mask.Freeze(); root.OpacityMask = mask;
            var close = new LocalizedButton { Name = "MusicGameHide", Content = "×", Width = 34, Height = 32, Padding = new Thickness(0), MinHeight = 0, Style = (Style)launcher.Resources["QuietButton"], HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 14, 17, 0), ToolTip = "收起播放器（继续播放）" };
            close.Click += delegate { dismiss(); }; root.Children.Add(page); root.Children.Add(close); Panel.SetZIndex(close, 20);
            changed = delegate(IntPtr hook, uint kind, IntPtr window, int objectId, int childId, uint thread, uint time) { if (kind == 3 || window == game && objectId == 0 && childId == 0) QueueRefresh(); };
            try {
                var parameters = new HwndSourceParameters("Rain Strap · 游戏内音乐播放器") { ParentWindow = game, WindowStyle = 0x40000000 | 0x04000000, PositionX = left, PositionY = top, Width = (int)Bounds.Width, Height = (int)Bounds.Height, UsesPerPixelTransparency = true };
                source = new HwndSource(parameters); source.CompositionTarget.BackgroundColor = Colors.Transparent; source.RootVisual = root; source.AddHook(Hook);
                page.BeginGameDrag = BeginDrag; page.GameWindowHandle = game;
                root.PreviewMouseMove += MoveDrag; root.PreviewMouseLeftButtonUp += EndDrag; root.LostMouseCapture += LostCapture;
                events = SetWinEventHook(0x8001, 0x800B, IntPtr.Zero, changed, gameProcess, 0, 0);
                foregroundEvents = SetWinEventHook(3, 3, IntPtr.Zero, changed, 0, 0, 0);
                if (events == IntPtr.Zero || foregroundEvents == IntPtr.Zero) { fallback = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) }; fallback.Tick += delegate { Refresh(); }; fallback.Start(); }
                Refresh();
                if (effective && SystemParameters.ClientAreaAnimation) PanelMotion.Reveal(root, 220, 2.5, 0.988, null);
            }
            catch { Dispose(); throw; }
        }
        private void QueueRefresh()
        {
            if (disposed || queued) return; queued = true;
            root.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { queued = false; if (!disposed) Refresh(); }));
        }
        internal void Refresh()
        {
            if (disposed) return;
            uint process; GetWindowThreadProcessId(game, out process);
            if (!IsWindow(game) || process != gameProcess || !IsWindow(Handle)) { dismiss(); return; }
            IntPtr foreground = MusicHotkeyController.GetForegroundWindow();
            bool visible = IsWindowVisible(game) && !IsIconic(game) && GetAncestor(foreground, 2) == game;
            if (visible == effective) return; effective = visible;
            if (!visible) { EndDrag(null, null); DropDownScrollGuard.Close(root); ShowWindow(Handle, 0); }
            else { SetWindowPos(Handle, IntPtr.Zero, left, top, 0, 0, 0x0010 | 0x0001 | 0x0040); }
            page.SetActive(visible);
        }
        private IntPtr Hook(IntPtr window, int message, IntPtr first, IntPtr second, ref bool handled)
        { if (message == 0x0201 || message == 0x0204) SetFocus(window); if (message == 0x0002 || message == 0x0082) QueueRefresh(); return IntPtr.Zero; }
        private void BeginDrag()
        {
            NativePoint cursor; if (!effective || !GetCursorPos(out cursor)) return;
            BeginDragAt(new Point(cursor.X, cursor.Y));
        }
        internal void BeginDragAt(Point cursor)
        {
            if (disposed || !effective || dragging) return;
            PanelMotion.Stop(root); root.UpdateLayout();
            dragOrigin = cursor; dragLeft = left; dragTop = top; lastDragX = left; lastDragY = top;
            previousPageVisibility = page.Visibility;
            page.SetActive(false);
            dragPreview = PanelMotion.Snapshot(page, new Size(960, 720)); dragPreview.Name = "MusicGameDragPreview";
            root.Children.Insert(1, dragPreview); Panel.SetZIndex(dragPreview, 1); page.Visibility = Visibility.Hidden;
            dragging = Mouse.Capture(root);
            if (!dragging) { FinishDrag(); return; }
            dragMoveMilliseconds = 0; dragMoves = 0;
            CompositionTarget.Rendering += DragFrame; dragFrameAttached = true;
        }
        private void DragFrame(object sender, EventArgs args)
        {
            if (!dragging) return;
            NativePoint cursor; if (!GetCursorPos(out cursor)) return;
            ApplyDragAt(new Point(cursor.X, cursor.Y));
        }
        internal void ApplyDragAt(Point cursor)
        {
            if (!dragging) return;
            int x = dragLeft + (int)(cursor.X - dragOrigin.X), y = dragTop + (int)(cursor.Y - dragOrigin.Y);
            if (x == lastDragX && y == lastDragY) return;
            long start = Stopwatch.GetTimestamp(); MoveTo(x, y);
            dragMoveMilliseconds += (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency; dragMoves++;
            lastDragX = x; lastDragY = y;
        }
        private void MoveDrag(object sender, MouseEventArgs args)
        {
            if (!dragging) return; if (args.LeftButton != MouseButtonState.Pressed) { EndDrag(null, null); return; }
            args.Handled = true;
        }
        internal void MoveTo(int x, int y)
        {
            NativeRect client; if (disposed || !GetClientRect(game, out client)) return;
            left = Math.Max(0, Math.Min(x, Math.Max(0, client.Right - 120))); top = Math.Max(0, Math.Min(y, Math.Max(0, client.Bottom - 48)));
            SetWindowPos(Handle, IntPtr.Zero, left, top, 0, 0, 0x0010 | 0x0001 | 0x0004 | 0x2000);
        }
        private void EndDrag(object sender, MouseButtonEventArgs args)
        {
            NativePoint cursor; if (dragging && !disposed && effective && GetCursorPos(out cursor)) ApplyDragAt(new Point(cursor.X, cursor.Y));
            FinishDrag();
        }
        internal void FinishDrag()
        {
            dragging = false;
            if (dragFrameAttached) { CompositionTarget.Rendering -= DragFrame; dragFrameAttached = false; }
            if (Mouse.Captured == root) Mouse.Capture(null);
            if (dragPreview != null) { root.Children.Remove(dragPreview); dragPreview.Source = null; dragPreview = null; page.Visibility = previousPageVisibility; }
            LastDragMoveMilliseconds = dragMoveMilliseconds; LastDragMoves = dragMoves;
            if (!disposed) page.SetActive(effective);
        }
        private void LostCapture(object sender, MouseEventArgs args) { if (dragging) FinishDrag(); }
        public void Dispose()
        {
            if (disposed) return; disposed = true; effective = false;
            if (fallback != null) fallback.Stop(); if (events != IntPtr.Zero) UnhookWinEvent(events); if (foregroundEvents != IntPtr.Zero) UnhookWinEvent(foregroundEvents);
            EndDrag(null, null); PanelMotion.Stop(root); page.SetActive(false); page.BeginGameDrag = null; page.GameWindowHandle = IntPtr.Zero; root.Children.Remove(page);
            if (source != null) { if (!source.IsDisposed) { source.RemoveHook(Hook); source.RootVisual = null; source.Dispose(); } source = null; }
        }
    }
}
