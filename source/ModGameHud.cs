using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace RainStrap
{
    internal sealed class ModGameHud : IDisposable
    {
        private readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        private Window surface;
        private TextBlock clock;
        private Border clockPlate;
        private FrameworkElement crosshair;
        private Grid root;
        private ModOverlayOptions options;
        private TimeZoneInfo clockZone;
        private IntPtr foreground, handle;
        private bool tracking;
        private Rect lastBounds = Rect.Empty;
        private IntPtr lastTarget;

        [StructLayout(LayoutKind.Sequential)] private struct NativePoint { internal int X, Y; }
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr window, ref NativePoint point);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window, int index, int value);
        [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr window, uint value);

        internal ModGameHud() { timer.Tick += delegate { Update(); }; }

        internal void Configure(ModOverlayOptions value)
        {
            options = value;
            if (!value.Clock && value.Crosshair == 0) { timer.Stop(); Hide(); return; }
            EnsureSurface();
            clockZone = TimeZoneInfo.Local;
            if (!String.IsNullOrEmpty(value.TimeZoneId)) {
                try { clockZone = TimeZoneInfo.FindSystemTimeZoneById(value.TimeZoneId); }
                catch (TimeZoneNotFoundException) { }
                catch (InvalidTimeZoneException) { }
            }
            clockPlate.Visibility = value.Clock ? Visibility.Visible : Visibility.Collapsed;
            if (crosshair != null) root.Children.Remove(crosshair);
            crosshair = value.Crosshair == 0 ? null : CreateCrosshair(value);
            if (crosshair != null) root.Children.Add(crosshair);
            Update();
            timer.Start();
        }

        private void EnsureSurface()
        {
            if (surface != null) return;
            root = new Grid { IsHitTestVisible = false, UseLayoutRounding = true };
            clock = new TextBlock { Foreground = Brushes.White, FontFamily = new FontFamily("Segoe UI"), FontSize = 14, FontWeight = FontWeights.SemiBold };
            clockPlate = new Border {
                Child = clock, Background = new SolidColorBrush(Color.FromArgb(176, 19, 25, 39)),
                Padding = new Thickness(9, 4, 9, 4), CornerRadius = new CornerRadius(7), Margin = new Thickness(10),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top
            };
            root.Children.Add(clockPlate);
            surface = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
                ShowActivated = false, AllowsTransparency = true, Background = Brushes.Transparent, Topmost = true, Focusable = false,
                Width = 1, Height = 1, Left = -20000, Top = -20000, Content = root
            };
            surface.SourceInitialized += delegate {
                handle = new WindowInteropHelper(surface).Handle;
                SetWindowLong(handle, -20, GetWindowLong(handle, -20) | 0x08000020);
                SetWindowDisplayAffinity(handle, 0x11);
            };
        }

        private void Update()
        {
            var target = MusicGameHost.GetAncestor(MusicHotkeyController.GetForegroundWindow(), 2);
            if (target != foreground) {
                foreground = target;
                tracking = MusicHotkeyController.RobloxWindow(target);
            }
            if (!tracking || IsIconic(target) || !MusicGameHost.IsWindow(target)) { Hide(); return; }
            MusicGameHost.NativeRect client;
            var point = new NativePoint();
            if (!MusicGameHost.GetClientRect(target, out client) || !ClientToScreen(target, ref point) || client.Right < 100 || client.Bottom < 100) { Hide(); return; }
            var bounds = new Rect(point.X, point.Y, client.Right, client.Bottom);
            if (options.Clock) {
                var time = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, clockZone);
                var text = time.ToString(options.Clock24Hour ? "HH:mm" : "h:mm tt", CultureInfo.CurrentCulture);
                if (clock.Text != text) clock.Text = text;
            }
            if (!surface.IsVisible) surface.Show();
            if (bounds != lastBounds || target != lastTarget) {
                SetWindowPos(handle, new IntPtr(-1), (int)bounds.X, (int)bounds.Y, (int)bounds.Width, (int)bounds.Height, 0x0010 | 0x0040);
                lastBounds = bounds; lastTarget = target;
            }
        }

        private void Hide()
        {
            if (surface != null && surface.IsVisible) surface.Hide();
            lastBounds = Rect.Empty;
            lastTarget = IntPtr.Zero;
        }

        private static FrameworkElement CreateCrosshair(ModOverlayOptions options)
        {
            var colors = new[] { Brushes.White, Brushes.LawnGreen, Brushes.DeepSkyBlue, Brushes.OrangeRed };
            var scale = options.CrosshairSize;
            var canvas = new Canvas { Width = scale + 4, Height = scale + 4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            double center = canvas.Width / 2;
            if (options.Crosshair == 2) {
                double diameter = Math.Max(3, scale / 3.0);
                var dot = new Ellipse { Width = diameter, Height = diameter, Fill = colors[options.CrosshairColor], Stroke = Brushes.Black, StrokeThickness = 1 };
                Canvas.SetLeft(dot, center - diameter / 2); Canvas.SetTop(dot, center - diameter / 2); canvas.Children.Add(dot);
            }
            else {
                var arm = scale / 2.0;
                AddArm(canvas, center - arm, center, center - 2, center, colors[options.CrosshairColor]);
                AddArm(canvas, center + 2, center, center + arm, center, colors[options.CrosshairColor]);
                AddArm(canvas, center, center - arm, center, center - 2, colors[options.CrosshairColor]);
                AddArm(canvas, center, center + 2, center, center + arm, colors[options.CrosshairColor]);
            }
            return canvas;
        }

        private static void AddArm(Canvas canvas, double left, double top, double right, double bottom, Brush brush)
        {
            canvas.Children.Add(new Line { X1 = left, Y1 = top, X2 = right, Y2 = bottom, Stroke = Brushes.Black, StrokeThickness = 3.5 });
            canvas.Children.Add(new Line { X1 = left, Y1 = top, X2 = right, Y2 = bottom, Stroke = brush, StrokeThickness = 1.5 });
        }

        public void Dispose() { timer.Stop(); if (surface != null) surface.Close(); }
    }
}
