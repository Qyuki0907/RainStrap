using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace RainStrap
{
    internal static class DropDownScrollGuard
    {
        private static readonly HashSet<Window> movingWindows = new HashSet<Window>();
        internal static void Attach(ScrollViewer viewer, Window window)
        {
            viewer.ScrollChanged += delegate(object sender, ScrollChangedEventArgs args) {
                if (Object.ReferenceEquals(args.OriginalSource, viewer) && (args.VerticalChange != 0 || args.HorizontalChange != 0)) Close(viewer);
            };
            window.LocationChanged += delegate { if (movingWindows.Count == 0) Close(viewer); };
            window.SizeChanged += delegate { if (movingWindows.Count == 0) Close(viewer); };
            window.Deactivated += delegate { Close(viewer); };
            Action attachHook = delegate {
                var source = HwndSource.FromHwnd(new WindowInteropHelper(window).Handle);
                if (source == null) return;
                source.AddHook(delegate(IntPtr handle, int message, IntPtr first, IntPtr second, ref bool handled) {
                    if (message == 0x0231) { Close(viewer); movingWindows.Add(window); }
                    if (message == 0x0232) { movingWindows.Remove(window); Close(viewer); }
                    return IntPtr.Zero;
                });
            };
            if (new WindowInteropHelper(window).Handle != IntPtr.Zero) attachHook();
            else window.SourceInitialized += delegate { attachHook(); };
            window.Closed += delegate { movingWindows.Remove(window); };
        }

        internal static void Close(DependencyObject root)
        {
            var combo = root as ComboBox;
            if (combo != null) { if (combo.IsDropDownOpen) combo.IsDropDownOpen = false; return; }
            if (!(root is Visual)) return;
            for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++) Close(VisualTreeHelper.GetChild(root, index));
        }
    }
}
