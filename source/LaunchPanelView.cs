using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace RainStrap
{
    internal sealed class LaunchPanelView : Grid
    {
        private const double BrandWidth = 244;
        internal readonly RainGlass Rain;
        internal readonly Grid BrandRegion;
        internal readonly Button LaunchButton, SettingsButton;

        internal LaunchPanelView(ImageSource icon, Button launch, Button studio, Button settings, Button donation, TextBlock status, bool preview)
        {
            Name = preview ? "LaunchPanelPreview" : "CompactPanel";
            LaunchButton = launch; SettingsButton = settings;
            ClipToBounds = true;
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(BrandWidth) });
            ColumnDefinitions.Add(new ColumnDefinition());
            Rain = new RainGlass(BrandWidth) { Name = preview ? "PreviewRainGlass" : "CompactRainGlass" };
            SetColumnSpan(Rain, 2);
            Children.Add(Rain);
            var left = new Grid { Name = preview ? "PreviewBrand" : "BrandDragRegion", Background = Brushes.Transparent, ClipToBounds = true, Focusable = false };
            BrandRegion = left;
            var brand = new StackPanel { Margin = new Thickness(28, 39, 20, 0), VerticalAlignment = VerticalAlignment.Top };
            brand.Children.Add(new Image { Name = preview ? "PreviewBrandIcon" : "BrandIcon", Source = icon, Width = 52, Height = 52,
                Margin = new Thickness(-3, 0, 0, 22), HorizontalAlignment = HorizontalAlignment.Left });
            var title = Text("Rain Strap", 34, "PanelInk");
            title.FontWeight = FontWeights.SemiBold; title.TextWrapping = TextWrapping.NoWrap;
            brand.Children.Add(new Viewbox { Child = title, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left });
            var author = Text("by:Qyuki", 11, "PanelMuted");
            author.Margin = new Thickness(0, 8, 0, 0);
            brand.Children.Add(author);
            left.Children.Add(brand);
            Children.Add(left);

            var right = new Grid { Margin = new Thickness(30, 111, 30, 23) };
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            right.RowDefinitions.Add(new RowDefinition());
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Children.Add(right); SetColumn(right, 1);
            var actions = new StackPanel();
            launch.HorizontalAlignment = HorizontalAlignment.Left; launch.MinWidth = 164;
            launch.Height = 54; launch.FontSize = 14; launch.Margin = new Thickness(0, 0, 0, 13); actions.Children.Add(launch);
            studio.Height = 45; settings.Height = 45;
            studio.BorderThickness = settings.BorderThickness = new Thickness(0);
            actions.Children.Add(studio);
            var divider = new Border { Height = 1 };
            divider.SetResourceReference(Border.BackgroundProperty, "PanelLine"); actions.Children.Add(divider);
            actions.Children.Add(settings); right.Children.Add(actions);

            var footer = new DockPanel { LastChildFill = true };
            donation.Height = 29; donation.MinHeight = 29; donation.Padding = new Thickness(8, 0, 0, 0);
            donation.Background = Brushes.Transparent; donation.BorderThickness = new Thickness(0);
            donation.SetResourceReference(Control.ForegroundProperty, "PanelMuted"); DockPanel.SetDock(donation, Dock.Right); footer.Children.Add(donation);
            var dot = new System.Windows.Shapes.Ellipse { Width = 6, Height = 6, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "LaunchStatusDot");
            footer.Children.Add(dot);
            status.VerticalAlignment = VerticalAlignment.Center; status.TextTrimming = TextTrimming.CharacterEllipsis;
            status.SetResourceReference(TextBlock.ForegroundProperty, "PanelMuted"); footer.Children.Add(status);
            right.Children.Add(footer); SetRow(footer, 2);
            if (preview) {
                Width = RainStrapWindow.CompactWidth; Height = RainStrapWindow.CompactHeight;
                Clip = new RectangleGeometry(new Rect(0, 0, Width, Height), 24, 24);
                IsHitTestVisible = false;
            }
        }

        private static TextBlock Text(string text, double size, string brush)
        {
            var block = new LocalizedTextBlock { Text = text, FontSize = size };
            block.SetResourceReference(TextBlock.ForegroundProperty, brush); return block;
        }

        internal void Apply(AppearanceOptions options, AppearancePalette palette, ResourceDictionary owner, FontFamily font, bool detailed)
        {
            bool custom = options.LaunchPanelCustomColors;
            Color start = custom ? AppearancePalette.Parse(options.LaunchPanelStartColor) : palette.Start;
            Color end = custom ? AppearancePalette.Parse(options.LaunchPanelEndColor) : palette.End;
            bool dark = AppearancePalette.Luminance(AppearancePalette.Blend(start, end, .5)) < .24;
            Color ink = custom ? AppearancePalette.Parse(options.LaunchPanelTextColor) : palette.Ink;
            Background = new LinearGradientBrush(start, end, 18);
            TextElement.SetFontFamily(this, font);
            TextElement.SetForeground(this, new SolidColorBrush(ink));
            Resources["PanelInk"] = custom ? new SolidColorBrush(ink) : owner["PanelInk"];
            Resources["PanelButtonInk"] = custom ? new SolidColorBrush(ink) : owner["PanelButtonInk"];
            Resources["PanelMuted"] = custom ? new SolidColorBrush(ink) : owner["PanelMuted"];
            Resources["PanelLine"] = custom ? new SolidColorBrush(AppearancePalette.Blend(start, ink, .14)) : owner["PanelLine"];
            Resources["PanelButton"] = detailed && !custom ? owner["PanelButton"] : Brushes.Transparent;
            Resources["ControlRadius"] = new CornerRadius(8);
            Resources["LaunchStatusDot"] = new SolidColorBrush(dark ? Color.FromRgb(158, 200, 183) : Color.FromRgb(57, 123, 103));
            Color accent = custom ? AppearancePalette.Parse(options.LaunchPanelButtonColor) : palette.Accent;
            Resources["PanelPrimary"] = custom ? new SolidColorBrush(accent) : owner["PanelPrimary"];
            Resources["PanelAccentInk"] = custom ?
                (AppearancePalette.ContrastRatio(accent, Colors.White) > AppearancePalette.ContrastRatio(accent, Colors.Black) ? Brushes.White : Brushes.Black) :
                owner["PanelAccentInk"];
            Rain.Configure(start, end, custom ? AppearancePalette.Parse(options.LaunchPanelRainTint) : palette.Accent,
                dark, options.LaunchPanelRainSize, options.LaunchPanelRainSpeed);
        }
    }

    internal sealed class RainGlass : FrameworkElement
    {
        private const double SeamRadius = 8;
        private const double BaseFallSpeed = 36, DepthFallSpeed = 16;
        private struct RainDrop { internal double X, Y, Length, Pace; internal int Depth; }
        private readonly double brandWidth;
        private readonly LinearGradientBrush seamMask;
        private readonly RainDrop[] drops = new RainDrop[42];
        private readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(42) };
        private readonly Stopwatch watch = new Stopwatch();
        private readonly DrawingVisual scene = new DrawingVisual();
        private readonly Pen[] shadows = new Pen[3], gleams = new Pen[3];
        private Brush ground, cool, warm, veil;
        private Color lastStart, lastEnd, lastTint;
        private bool lastDark;
        private Window host;
        private double rainSize = 1, rainSpeed = 1, elapsed, travel;
        internal bool IsAnimating { get { return timer.IsEnabled; } }
        internal double Elapsed { get { return elapsed; } }

        internal RainGlass(double brandWidth)
        {
            this.brandWidth = brandWidth;
            Width = brandWidth + SeamRadius;
            HorizontalAlignment = HorizontalAlignment.Left;
            ClipToBounds = true;
            IsHitTestVisible = false;
            seamMask = new LinearGradientBrush {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = new Point(brandWidth - SeamRadius, 0),
                EndPoint = new Point(brandWidth + SeamRadius, 0)
            };
            var opacity = new byte[] { 255, 254, 245, 206, 128, 49, 10, 1, 0 };
            for (int stop = 0; stop < opacity.Length; stop++)
                seamMask.GradientStops.Add(new GradientStop(Color.FromArgb(opacity[stop], 0, 0, 0), stop / 8.0));
            seamMask.Freeze();
            AddVisualChild(scene);
            SizeChanged += delegate { DrawScene(); };
            var random = new Random(269);
            for (int index = 0; index < drops.Length; index++) {
                double length = random.NextDouble();
                drops[index] = new RainDrop { X = random.NextDouble(), Y = random.NextDouble(), Length = 4 + length * length * 31,
                    Pace = .58 + random.NextDouble() * .78, Depth = index % 3 };
            }
            timer.Tick += delegate {
                double delta = Math.Min(.065, watch.Elapsed.TotalSeconds);
                watch.Restart();
                var launcher = host as RainStrapWindow ?? (host == null ? null : host.Owner as RainStrapWindow);
                if (launcher != null && launcher.NativeDragActive) return;
                elapsed += delta; travel += delta * rainSpeed; DrawScene();
            };
            IsVisibleChanged += delegate { UpdateClock(); };
            Loaded += delegate { host = Window.GetWindow(this); if (host != null) host.StateChanged += HostStateChanged; UpdateClock(); };
            Unloaded += delegate { if (host != null) host.StateChanged -= HostStateChanged; host = null; UpdateClock(); };
        }

        private void HostStateChanged(object sender, EventArgs args) { UpdateClock(); }

        private void UpdateClock()
        {
            bool run = IsLoaded && IsVisible && host != null && host.WindowState != WindowState.Minimized && SystemParameters.ClientAreaAnimation;
            if (run && !timer.IsEnabled) { watch.Restart(); timer.Start(); }
            else if (!run) { timer.Stop(); watch.Reset(); }
        }

        internal void Configure(Color start, Color end, Color tint, bool dark, double size, double speed)
        {
            rainSize = size / 100; rainSpeed = speed / 100;
            if (ground != null && lastStart == start && lastEnd == end && lastTint == tint && lastDark == dark) {
                DrawScene(); return;
            }
            lastStart = start; lastEnd = end; lastTint = tint; lastDark = dark;
            var baseStart = AppearancePalette.Blend(start, tint, dark ? .26 : .13);
            var baseEnd = AppearancePalette.Blend(end, tint, dark ? .26 : .21);
            ground = Frozen(new LinearGradientBrush(baseStart, baseEnd, 63));
            cool = Mist(AppearancePalette.Blend(start, tint, dark ? .87 : .64), dark ? (byte)166 : (byte)154);
            warm = Mist(AppearancePalette.Blend(end, tint, dark ? .51 : .36), dark ? (byte)208 : (byte)199);
            var veilColor = start; veilColor.A = dark ? (byte)84 : (byte)115;
            var clear = veilColor; clear.A = 0;
            veil = Frozen(new LinearGradientBrush(veilColor, clear, 90));
            for (int index = 0; index < gleams.Length; index++) {
                var shadow = dark ? tint : AppearancePalette.Blend(tint, Colors.Black, .26);
                shadow.A = (byte)(dark ? 25 + 9 * index : 28 + 17 * index);
                var gleam = Colors.White; gleam.A = (byte)(dark ? 32 + 26 * index : 74 + 28 * index);
                shadows[index] = Frozen(new Pen(Frozen(new SolidColorBrush(shadow)), .52 + index * .11));
                gleams[index] = Frozen(new Pen(Frozen(new SolidColorBrush(gleam)), .36 + index * .08));
            }
            DrawScene();
        }

        private static Brush Mist(Color color, byte opacity)
        {
            color.A = opacity; var edge = color; edge.A = 0;
            return Frozen(new RadialGradientBrush(color, edge));
        }

        private static T Frozen<T>(T brush) where T : Freezable
        {
            brush.Freeze(); return brush;
        }

        protected override int VisualChildrenCount { get { return 1; } }
        protected override Visual GetVisualChild(int index)
        {
            if (index != 0) throw new ArgumentOutOfRangeException("index");
            return scene;
        }

        private void DrawScene()
        {
            if (ground == null || ActualWidth <= 0 || ActualHeight <= 0) return;
            using (var context = scene.RenderOpen()) {
                context.PushOpacityMask(seamMask);
                Paint(context);
                context.Pop();
            }
        }

        private void Paint(DrawingContext context)
        {
            double width = brandWidth, height = ActualHeight;
            context.DrawRectangle(ground, null, new Rect(0, 0, ActualWidth, height));
            context.DrawEllipse(cool, null, new Point(width * (.25 + .24 * Math.Sin(elapsed * .21)), height * (.62 + .16 * Math.Cos(elapsed * .19))), width * .80, height * .52);
            context.DrawEllipse(warm, null, new Point(width * (.78 + .17 * Math.Cos(elapsed * .16)), height * (.80 + .13 * Math.Sin(elapsed * .18))), width * .67, height * .51);
            context.DrawRectangle(veil, null, new Rect(0, 0, ActualWidth, height * .68));
            double rainHeight = height * .78 + 76;
            foreach (RainDrop drop in drops) {
                double distance = drop.Y * rainHeight + travel * (BaseFallSpeed + drop.Depth * DepthFallSpeed) * drop.Pace;
                double y = height * .30 + distance % rainHeight - 40;
                double x = (drop.X * (width + 46) - y * .28 + width * 2) % (width + 46) - 23;
                double length = drop.Length * rainSize;
                context.DrawLine(shadows[drop.Depth], new Point(x, y), new Point(x - length * .28, y + length));
                context.DrawLine(gleams[drop.Depth], new Point(x - length * .12, y + length * .49), new Point(x - length * .24, y + length * .90));
            }
        }
    }
}
