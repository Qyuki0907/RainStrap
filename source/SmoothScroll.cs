using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace RainStrap
{
    internal sealed class SmoothScroll
    {
        private static readonly DependencyProperty StateProperty = DependencyProperty.RegisterAttached("State", typeof(SmoothScroll), typeof(SmoothScroll));
        private readonly FrameworkElement owner;
        private ScrollViewer viewer;
        private bool active;
        private double target, frameTime;
        private readonly Stopwatch elapsed = new Stopwatch();
        private SmoothScroll(FrameworkElement element)
        {
            owner = element;
            element.PreviewMouseWheel += Wheel;
            element.PreviewMouseDown += delegate { StopNow(); };
            element.PreviewKeyDown += delegate { StopNow(); };
            element.Unloaded += delegate { StopNow(); };
            element.IsVisibleChanged += delegate { if (!element.IsVisible) StopNow(); };
        }
        internal static void Attach(FrameworkElement element)
        {
            if (element.GetValue(StateProperty) != null) return;
            var items = element as ItemsControl ?? element.TemplatedParent as ItemsControl;
            ScrollViewer.SetCanContentScroll(element, items != null && VirtualizingPanel.GetScrollUnit(items) == ScrollUnit.Pixel);
            element.SetValue(StateProperty, new SmoothScroll(element));
        }
        internal static void Stop(FrameworkElement element) { var state = element.GetValue(StateProperty) as SmoothScroll; if (state != null) state.StopNow(); }
        private void Wheel(object sender, MouseWheelEventArgs args)
        {
            viewer = owner as ScrollViewer ?? FindViewer(owner);
            if (viewer == null || args.Delta == 0) return;
            var nearest = AncestorViewer(args.OriginalSource as DependencyObject);
            var sourceVisual = args.OriginalSource as Visual;
            if (sourceVisual != null && PresentationSource.FromVisual(sourceVisual) != PresentationSource.FromVisual(owner)) return;
            if (nearest != null && nearest != viewer && nearest != FindViewer(owner))
            {
                if ((args.Delta > 0 && nearest.VerticalOffset > 0.5) || (args.Delta < 0 && nearest.VerticalOffset < nearest.ScrollableHeight - 0.5)) return;
            }
            if (viewer.ScrollableHeight <= 0) return;
            double currentTarget = active ? target : viewer.VerticalOffset;
            if ((args.Delta > 0 && currentTarget <= 0) || (args.Delta < 0 && currentTarget >= viewer.ScrollableHeight)) return;
            args.Handled = true;
            double lines = SystemParameters.WheelScrollLines;
            double distance = lines < 0 ? viewer.ViewportHeight : Math.Max(1, lines) * 20;
            AnimateBy(-args.Delta / 120.0 * distance, true);
        }
        internal void AnimateBy(double distance, bool limitBacklog = false)
        {
            viewer = owner as ScrollViewer ?? FindViewer(owner);
            if (viewer == null) return;
            double current = viewer.VerticalOffset;
            double previous = active && Math.Sign(target - current) == Math.Sign(distance) ? target : current;
            target = Math.Max(0, Math.Min(viewer.ScrollableHeight, previous + distance));
            if (limitBacklog) target = Math.Max(current - 360, Math.Min(current + 360, target));
            if (!SystemParameters.ClientAreaAnimation) { StopNow(); viewer.ScrollToVerticalOffset(target); return; }
            if (!active) { elapsed.Restart(); frameTime = 0; active = true; viewer.ScrollToVerticalOffset(current + (target - current) * 0.18); CompositionTarget.Rendering += Frame; }
        }
        private void Frame(object sender, EventArgs args)
        {
            if (!owner.IsVisible || viewer == null) { StopNow(); return; }
            double now = elapsed.Elapsed.TotalMilliseconds, delta = Math.Max(1, Math.Min(50, now - frameTime)); frameTime = now;
            target = Math.Max(0, Math.Min(target, viewer.ScrollableHeight));
            double remaining = target - viewer.VerticalOffset;
            if (Math.Abs(remaining) < 0.6) { viewer.ScrollToVerticalOffset(target); StopNow(); return; }
            viewer.ScrollToVerticalOffset(viewer.VerticalOffset + remaining * (1 - Math.Exp(-delta / 34)));
        }
        private void StopNow() { if (active) CompositionTarget.Rendering -= Frame; active = false; elapsed.Stop(); }
        internal static void ScrollBy(FrameworkElement element, double distance) { ((SmoothScroll)element.GetValue(StateProperty)).AnimateBy(distance); }
        internal static bool IsRunning(FrameworkElement element) { return ((SmoothScroll)element.GetValue(StateProperty)).active; }
        private static ScrollViewer AncestorViewer(DependencyObject element)
        {
            while (element != null) { var viewer = element as ScrollViewer; if (viewer != null) return viewer; element = (element is Visual) ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element); }
            return null;
        }
        private static ScrollViewer FindViewer(DependencyObject element)
        {
            var viewer = element as ScrollViewer; if (viewer != null) return viewer;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++) { var found = FindViewer(VisualTreeHelper.GetChild(element, i)); if (found != null) return found; }
            return null;
        }
    }
}
