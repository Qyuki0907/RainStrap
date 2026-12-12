using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace RainStrap
{
    internal static class RoundedWindowFrame
    {
        internal const double Radius = 24, ResizeWidth = 10;
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { internal int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out NativeRect rectangle);

        internal static void Attach(Window window, bool dragFromTopEdge = false)
        {
            // Per-pixel alpha preserves fractional coverage around the curve.
            // GDI regions round this coverage to whole pixels and look jagged.
            window.AllowsTransparency = true; window.Background = Brushes.Transparent;
            window.Loaded += delegate {
                var root = window.Content as FrameworkElement;
                if (root != null) { root.ClipToBounds = true; root.SizeChanged += delegate { UpdateMask(window); }; }
                UpdateMask(window);
            };
            window.SourceInitialized += delegate {
                var source = HwndSource.FromHwnd(new WindowInteropHelper(window).Handle);
                if (source == null) return;
                source.CompositionTarget.BackgroundColor = Colors.Transparent;
                source.AddHook(delegate(IntPtr handle, int message, IntPtr first, IntPtr second, ref bool handled) {
                    if (message == 0x02E0) window.Dispatcher.BeginInvoke(new Action(() => UpdateMask(window)));
                    if (message == 0x0084 && window.WindowState == WindowState.Normal) {
                        NativeRect bounds;
                        if (GetWindowRect(handle, out bounds)) {
                            long packed = second.ToInt64();
                            var matrix = source.CompositionTarget.TransformToDevice;
                            var point = new Point(((short)(packed & 0xFFFF) - bounds.Left) / matrix.M11, ((short)((packed >> 16) & 0xFFFF) - bounds.Top) / matrix.M22);
                            var size = new Size((bounds.Right - bounds.Left) / matrix.M11, (bounds.Bottom - bounds.Top) / matrix.M22);
                            if (!Contains(point, size)) { handled = true; return new IntPtr(-1); }
                            int hit = window.ResizeMode == ResizeMode.CanResize ? HitTest(point, size) : 0;
                            if (hit != 0 && (!dragFromTopEdge || hit != 12)) { handled = true; return new IntPtr(hit); }
                        }
                    }
                    return IntPtr.Zero;
                });
            };
        }

        internal static void SetBackground(Window window, Brush brush)
        {
            var panel = window.Content as Panel; if (panel != null) panel.Background = brush;
            window.Background = Brushes.Transparent;
        }
        private static void UpdateMask(Window window)
        {
            var root = window.Content as FrameworkElement;
            if (root == null || root.ActualWidth <= 0 || root.ActualHeight <= 0) return;
            var geometry = new RectangleGeometry(new Rect(0, 0, root.ActualWidth, root.ActualHeight), Radius, Radius);
            var bounds = new Rect(0, 0, root.ActualWidth, root.ActualHeight);
            geometry.Freeze(); var mask = new DrawingBrush(new GeometryDrawing(Brushes.White, null, geometry)) {
                Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute, ViewportUnits = BrushMappingMode.Absolute,
                Viewbox = bounds, Viewport = bounds, TileMode = TileMode.None
            };
            mask.Freeze(); root.OpacityMask = mask; RenderOptions.SetEdgeMode(root, EdgeMode.Unspecified);
        }
        private static bool Contains(Point point, Size size)
        {
            if (point.X < 0 || point.Y < 0 || point.X >= size.Width || point.Y >= size.Height) return false;
            double x = point.X < Radius ? Radius : point.X > size.Width - Radius ? size.Width - Radius : point.X;
            double y = point.Y < Radius ? Radius : point.Y > size.Height - Radius ? size.Height - Radius : point.Y;
            return (point.X - x) * (point.X - x) + (point.Y - y) * (point.Y - y) <= Radius * Radius;
        }

        internal static int HitTest(Point point, Size size)
        {
            if (!Contains(point, size)) return 0;
            bool left = point.X < Radius, right = point.X > size.Width - Radius;
            bool top = point.Y < Radius, bottom = point.Y > size.Height - Radius;
            if ((left || right) && (top || bottom)) {
                double offsetX = point.X - (left ? Radius : size.Width - Radius), offsetY = point.Y - (top ? Radius : size.Height - Radius);
                double distance = Math.Sqrt(offsetX * offsetX + offsetY * offsetY);
                if (distance > Radius || distance < Radius - ResizeWidth) return 0;
                return top ? left ? 13 : 14 : left ? 16 : 17;
            }
            if (point.X < ResizeWidth) return 10;
            if (point.X >= size.Width - ResizeWidth) return 11;
            if (point.Y < ResizeWidth) return 12;
            if (point.Y >= size.Height - ResizeWidth) return 15;
            return 0;
        }
    }
}
