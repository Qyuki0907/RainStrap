using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace RainStrap
{
    internal sealed class PanelReveal : Canvas
    {
        private const double EdgeWidth = 26;
        private readonly RectangleGeometry sharpClip = new RectangleGeometry();
        private readonly TranslateTransform edgePosition = new TranslateTransform();
        private readonly TranslateTransform softenedOffset = new TranslateTransform();
        private readonly Canvas edge;

        internal PanelReveal(Image incoming)
        {
            Width = incoming.Width;
            Height = incoming.Height;
            ClipToBounds = true;
            IsHitTestVisible = false;
            incoming.Clip = sharpClip;
            Children.Add(incoming);

            var bitmap = (BitmapSource)incoming.Source;
            var softened = new TransformedBitmap(bitmap, new ScaleTransform(.58, .78));
            softened.Freeze();
            var image = new Image {
                Source = softened, Width = Width, Height = Height, Stretch = Stretch.Fill,
                RenderTransform = softenedOffset
            };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.Linear);
            var feather = new LinearGradientBrush { StartPoint = new Point(0, .5), EndPoint = new Point(1, .5) };
            feather.GradientStops.Add(new GradientStop(Colors.White, 0));
            feather.GradientStops.Add(new GradientStop(Color.FromArgb(240, 255, 255, 255), .25));
            feather.GradientStops.Add(new GradientStop(Color.FromArgb(64, 255, 255, 255), .75));
            feather.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
            feather.Freeze();
            edge = new Canvas {
                Name = "SettingsRevealEdge", Width = EdgeWidth, Height = Height, ClipToBounds = true,
                OpacityMask = feather, RenderTransform = edgePosition
            };
            edge.Children.Add(image);
            Children.Add(edge);
            SetProgress(0);
        }

        internal void SetProgress(double progress)
        {
            double edgeLeft = (Width + EdgeWidth) * progress - EdgeWidth;
            sharpClip.Rect = new Rect(0, 0, Math.Max(0, Math.Min(Width, edgeLeft)), Height);
            edge.Visibility = progress > 0 && progress < 1 ? Visibility.Visible : Visibility.Collapsed;
            edgePosition.X = edgeLeft;
            softenedOffset.X = -edgeLeft;
        }
    }

    internal static class PanelMotion
    {
        private static readonly DependencyProperty MotionStateProperty = DependencyProperty.RegisterAttached(
            "MotionState", typeof(MotionState), typeof(PanelMotion), new PropertyMetadata(null));

        private sealed class MotionState
        {
            internal Effect PreviousEffect;
            internal Transform PreviousTransform;
            internal Point PreviousOrigin;
            internal CacheMode PreviousCache;
            internal double PreviousOpacity;
            internal BlurEffect Blur;
            internal ScaleTransform Scale;
        }

        internal static Image Snapshot(FrameworkElement element, Size size)
        {
            if (element == null) throw new ArgumentNullException("element");
            if (Double.IsNaN(size.Width) || Double.IsInfinity(size.Width) || size.Width <= 0 ||
                Double.IsNaN(size.Height) || Double.IsInfinity(size.Height) || size.Height <= 0)
                throw new ArgumentOutOfRangeException("size");
            double scaleX = 1, scaleY = 1;
            PresentationSource source = PresentationSource.FromVisual(element);
            if (source != null && source.CompositionTarget != null)
            {
                Matrix device = source.CompositionTarget.TransformToDevice;
                scaleX = Math.Max(0.1, device.M11); scaleY = Math.Max(0.1, device.M22);
            }
            int width = Math.Max(1, (int)Math.Ceiling(size.Width * scaleX));
            int height = Math.Max(1, (int)Math.Ceiling(size.Height * scaleY));
            var bitmap = new RenderTargetBitmap(width, height, 96 * scaleX, 96 * scaleY, PixelFormats.Pbgra32);
            bitmap.Render(element);
            bitmap.Freeze();
            return new Image {
                Source = bitmap, Width = size.Width, Height = size.Height, Stretch = Stretch.Fill,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false, SnapsToDevicePixels = true
            };
        }

        internal static void Reveal(FrameworkElement element, int milliseconds, double blurRadius, double fromScale, Action completed)
        {
            Animate(element, milliseconds, 0, 1, blurRadius, 0, fromScale, 1, 0, completed);
        }

        internal static void Stop(FrameworkElement element)
        {
            if (element == null) return;
            var state = element.GetValue(MotionStateProperty) as MotionState;
            if (state != null) Restore(element, state);
        }

        internal static void Dissolve(FrameworkElement element, int milliseconds, double toOpacity, double targetBlur,
            double fromScale, double toScale, int beginDelay, Action completed)
        {
            var effect = element == null ? null : element.Effect as BlurEffect;
            Dissolve(element, milliseconds, toOpacity, effect == null ? 0 : effect.Radius, targetBlur,
                fromScale, toScale, beginDelay, completed);
        }

        internal static void Dissolve(FrameworkElement element, int milliseconds, double toOpacity, double fromBlur,
            double targetBlur, double fromScale, double toScale, int beginDelay, Action completed)
        {
            if (element == null) throw new ArgumentNullException("element");
            Animate(element, milliseconds, element.Opacity, toOpacity, fromBlur, targetBlur,
                fromScale, toScale, beginDelay, completed);
        }

        private static void Animate(FrameworkElement element, int milliseconds, double fromOpacity, double toOpacity,
            double fromBlur, double toBlur, double fromScale, double toScale, int delay, Action completed)
        {
            if (element == null) throw new ArgumentNullException("element");
            var existing = element.GetValue(MotionStateProperty) as MotionState;
            if (existing != null) Restore(element, existing);
            if (milliseconds <= 0)
            {
                element.Opacity = toOpacity;
                if (completed != null) completed();
                return;
            }
            var state = new MotionState {
                PreviousEffect = element.Effect, PreviousTransform = element.RenderTransform,
                PreviousOrigin = element.RenderTransformOrigin, PreviousCache = element.CacheMode,
                PreviousOpacity = element.Opacity,
                Blur = new BlurEffect { Radius = Math.Max(0, fromBlur), RenderingBias = RenderingBias.Performance },
                Scale = new ScaleTransform(fromScale, fromScale)
            };
            element.SetValue(MotionStateProperty, state);
            element.Effect = state.Blur;
            element.RenderTransform = state.Scale;
            element.RenderTransformOrigin = new Point(0.5, 0.5);
            element.CacheMode = new BitmapCache { EnableClearType = false };
            element.Opacity = fromOpacity;
            var opacity = Tween(fromOpacity, toOpacity, milliseconds, delay);
            opacity.Completed += delegate {
                if (!Object.ReferenceEquals(element.GetValue(MotionStateProperty), state)) return;
                Restore(element, state);
                element.Opacity = toOpacity;
                if (completed != null) completed();
            };
            var blur = Tween(Math.Max(0, fromBlur), Math.Max(0, toBlur), milliseconds, delay);
            blur.EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut };
            state.Blur.BeginAnimation(BlurEffect.RadiusProperty, blur);
            state.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, Tween(fromScale, toScale, milliseconds, delay));
            state.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, Tween(fromScale, toScale, milliseconds, delay));
            element.BeginAnimation(UIElement.OpacityProperty, opacity);
        }

        private static DoubleAnimation Tween(double from, double to, int milliseconds, int delay)
        {
            return new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(milliseconds)) {
                BeginTime = TimeSpan.FromMilliseconds(Math.Max(0, delay)),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.HoldEnd
            };
        }

        private static void Restore(FrameworkElement element, MotionState state)
        {
            if (Object.ReferenceEquals(element.GetValue(MotionStateProperty), state)) element.ClearValue(MotionStateProperty);
            element.BeginAnimation(UIElement.OpacityProperty, null);
            state.Blur.BeginAnimation(BlurEffect.RadiusProperty, null);
            state.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            state.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            if (Object.ReferenceEquals(element.Effect, state.Blur)) element.Effect = state.PreviousEffect;
            if (Object.ReferenceEquals(element.RenderTransform, state.Scale))
            {
                element.RenderTransform = state.PreviousTransform;
                element.RenderTransformOrigin = state.PreviousOrigin;
            }
            element.CacheMode = state.PreviousCache;
            element.Opacity = state.PreviousOpacity;
        }
    }
}
