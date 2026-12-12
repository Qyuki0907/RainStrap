using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace RainStrap
{
    internal sealed class ColorEditor : StackPanel
    {
        private readonly Slider hue, saturation, lightness;
        private readonly TextBox hex;
        private readonly TextBox[] rgb = new TextBox[3];
        private readonly Border swatch, drawer;
        private readonly StackPanel details;
        private readonly Grid plane;
        private readonly Image planeImage;
        private readonly Ellipse marker;
        private Slider alpha;
        private bool updating, open;
        private double renderedHue = Double.NaN;
        internal event EventHandler ColorChanged;
        internal Color Color { get; private set; }
        internal bool IsPickerOpen { get { return open; } }

        internal ColorEditor(string title, string name, string initial)
        {
            Name = name; Margin = new Thickness(0, 0, 0, 10);
            var heading = new Grid { MinHeight = 38 };
            heading.ColumnDefinitions.Add(new ColumnDefinition()); heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var label = new LocalizedTextBlock { Text = title, FontSize = 12, FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 8, 0) };
            label.SetResourceReference(TextBlock.ForegroundProperty, "PanelInk"); heading.Children.Add(label);
            var entry = new StackPanel { Orientation = Orientation.Horizontal };
            swatch = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(9), BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(40, 50, 65, 90)), BorderThickness = new Thickness(1), IsHitTestVisible = false };
            var toggle = new LocalizedButton { Name = name + "Toggle", Content = swatch, Width = 38, Height = 36, MinHeight = 36, Padding = new Thickness(0), Margin = new Thickness(0, 0, 5, 0), Background = Brushes.Transparent, BorderThickness = new Thickness(0), ToolTip = "打开 / 收起调色器" };
            System.Windows.Automation.AutomationProperties.SetName(toggle, L10n.T(title) + " · " + L10n.T("打开 / 收起调色器"));
            hex = Input(name + "Hex", 7); hex.Width = 88; hex.FontFamily = new FontFamily("Consolas"); hex.FontSize = 12;
            entry.Children.Add(toggle); entry.Children.Add(hex); heading.Children.Add(entry); Grid.SetColumn(entry, 1); Children.Add(heading);
            details = new StackPanel();
            plane = new Grid { Name = name + "Plane", Height = 136, Cursor = Cursors.Cross, ClipToBounds = true, Background = Brushes.Transparent };
            planeImage = new Image { Stretch = Stretch.Fill, IsHitTestVisible = false }; plane.Children.Add(planeImage);
            var markerCanvas = new Canvas { IsHitTestVisible = false }; marker = new Ellipse { Width = 12, Height = 12, Stroke = Brushes.White, StrokeThickness = 2, Fill = Brushes.Transparent, Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 3, ShadowDepth = 0, Color = Colors.Black, Opacity = .7 } };
            markerCanvas.Children.Add(marker); plane.Children.Add(markerCanvas); plane.SizeChanged += delegate { plane.Clip = new RectangleGeometry(new Rect(0, 0, Math.Max(0, plane.ActualWidth), Math.Max(0, plane.ActualHeight)), 8, 8); UpdateMarker(); };
            details.Children.Add(new Border { Child = plane, CornerRadius = new CornerRadius(10), ClipToBounds = true, Margin = new Thickness(0, 0, 0, 10) });
            var channels = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            for (int channel = 0; channel < 3; channel++) {
                channels.ColumnDefinitions.Add(new ColumnDefinition());
                var group = new StackPanel { Margin = new Thickness(channel == 0 ? 0 : 5, 0, channel == 2 ? 0 : 5, 0) };
                group.Children.Add(new TextBlock { Text = new[] { "R", "G", "B" }[channel], FontSize = 10, Margin = new Thickness(2, 0, 0, 3) });
                rgb[channel] = Input(name + new[] { "Red", "Green", "Blue" }[channel], 3); rgb[channel].TextAlignment = TextAlignment.Center;
                int selected = channel;
                rgb[channel].LostKeyboardFocus += delegate { ReadRgb(selected); };
                rgb[channel].KeyDown += delegate(object sender, KeyEventArgs args) { if (args.Key == Key.Enter) { ReadRgb(selected); args.Handled = true; } };
                group.Children.Add(rgb[channel]); channels.Children.Add(group); Grid.SetColumn(group, channel);
            }
            details.Children.Add(channels);
            hue = MakeSlider(name + "Hue", 0, 360); saturation = MakeSlider(name + "Saturation", 0, 100); lightness = MakeSlider(name + "Lightness", 0, 100);
            var spectrum = new LinearGradientBrush { StartPoint = new Point(0, .5), EndPoint = new Point(1, .5) };
            for (int step = 0; step <= 6; step++) spectrum.GradientStops.Add(new GradientStop(FromHsl(step * 60, 1, .5), step / 6.0)); spectrum.Freeze(); hue.Background = spectrum;
            details.Children.Add(Row("色相", hue)); details.Children.Add(Row("饱和度", saturation)); details.Children.Add(Row("明度", lightness));
            drawer = new Border { Name = name + "Picker", Child = details, Padding = new Thickness(10), Margin = new Thickness(0, 7, 0, 2), CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(1), Visibility = Visibility.Collapsed };
            drawer.SetResourceReference(Border.BackgroundProperty, "PanelInput"); drawer.SetResourceReference(Border.BorderBrushProperty, "PanelLine"); Children.Add(drawer);
            toggle.Click += delegate { SetPickerOpen(!open); };
            hue.ValueChanged += SlidersChanged; saturation.ValueChanged += SlidersChanged; lightness.ValueChanged += SlidersChanged;
            hex.LostKeyboardFocus += delegate { ReadHex(); };
            hex.KeyDown += delegate(object sender, KeyEventArgs args) { if (args.Key == Key.Enter) { ReadHex(); args.Handled = true; } };
            plane.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs args) { plane.CaptureMouse(); PickPlane(args.GetPosition(plane)); args.Handled = true; };
            plane.MouseMove += delegate(object sender, MouseEventArgs args) { if (plane.IsMouseCaptured && args.LeftButton == MouseButtonState.Pressed) PickPlane(args.GetPosition(plane)); };
            plane.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs args) { if (plane.IsMouseCaptured) { plane.ReleaseMouseCapture(); args.Handled = true; } };
            IsVisibleChanged += delegate { if (!IsVisible) { if (plane.IsMouseCaptured) plane.ReleaseMouseCapture(); SetPickerOpen(false); } };
            SetColor(AppearancePalette.Parse(initial));
        }

        private static TextBox Input(string name, int length)
        {
            var input = new LocalizedTextBox { Name = name, Height = 36, MinHeight = 36, MaxLength = length, Padding = new Thickness(7, 0, 7, 0), VerticalContentAlignment = VerticalAlignment.Center, FontSize = 12 };
            L10n.SetPreserve(input, true); return input;
        }
        internal void AttachOpacity(Slider slider)
        {
            if (alpha != null) throw new InvalidOperationException("Opacity slider already attached.");
            alpha = slider; details.Children.Add(Row("不透明度", slider)); slider.ValueChanged += delegate { UpdateAlpha(); }; UpdateAlpha();
        }
        internal void SetPickerOpen(bool value)
        {
            open = value; drawer.BeginAnimation(OpacityProperty, null);
            drawer.Visibility = value ? Visibility.Visible : Visibility.Collapsed; drawer.Opacity = 1;
            if (!value) { if (plane.IsMouseCaptured) plane.ReleaseMouseCapture(); return; }
            RenderPlane(); UpdateMarker();
            if (SystemParameters.ClientAreaAnimation) drawer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)) { FillBehavior = FillBehavior.Stop });
        }
        private static Slider MakeSlider(string name, double min, double max)
        { return new LocalizedSlider { Name = name, Minimum = min, Maximum = max, Height = 28, VerticalAlignment = VerticalAlignment.Center, SmallChange = 1, LargeChange = 10 }; }
        private static Grid Row(string title, Slider slider)
        {
            var row = new Grid { Margin = new Thickness(0, 3, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(55) }); row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            var label = new LocalizedTextBlock { Text = title, FontSize = 11, VerticalAlignment = VerticalAlignment.Center }; label.SetResourceReference(TextBlock.ForegroundProperty, "PanelMuted");
            var value = new TextBlock { FontSize = 10, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            value.SetResourceReference(TextBlock.ForegroundProperty, "PanelMuted");
            Action update = delegate { value.Text = slider.Value.ToString("0", CultureInfo.InvariantCulture) + (slider.Maximum == 360 ? "°" : "%"); }; update(); slider.ValueChanged += delegate { update(); };
            row.Children.Add(label); row.Children.Add(slider); Grid.SetColumn(slider, 1); row.Children.Add(value); Grid.SetColumn(value, 2); return row;
        }
        internal void SetColor(Color value)
        {
            updating = true; Color = value;
            double r = value.R / 255.0, g = value.G / 255.0, b = value.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), delta = max - min, luminance = (max + min) / 2;
            double angle = hue.Value, sat = 0;
            if (delta > 0) {
                sat = delta / (1 - Math.Abs(2 * luminance - 1));
                angle = max == r ? ((g - b) / delta) % 6 : max == g ? (b - r) / delta + 2 : (r - g) / delta + 4;
                angle *= 60; if (angle < 0) angle += 360;
            }
            hue.Value = angle; saturation.Value = sat * 100; lightness.Value = luminance * 100;
            UpdatePreview(); updating = false;
        }
        private void SlidersChanged(object sender, RoutedPropertyChangedEventArgs<double> args)
        {
            if (updating) return;
            Color = FromHsl(hue.Value, saturation.Value / 100, lightness.Value / 100); UpdatePreview(); Notify();
        }
        private void Notify() { if (ColorChanged != null) ColorChanged(this, EventArgs.Empty); }
        private void ReadHex()
        {
            if (updating) return;
            try { SetColor(AppearancePalette.Parse(hex.Text.Trim().ToUpperInvariant())); hex.ToolTip = null; Notify(); }
            catch (System.IO.InvalidDataException) { UpdatePreview(); hex.ToolTip = L10n.T("请输入 #RRGGBB，例如 #81A7EF。"); }
        }
        private void ReadRgb(int channel)
        {
            if (updating) return; int value;
            if (!Int32.TryParse(rgb[channel].Text, NumberStyles.None, CultureInfo.InvariantCulture, out value) || value < 0 || value > 255) {
                UpdatePreview(); rgb[channel].ToolTip = L10n.T("请输入 0～255 的整数。"); return;
            }
            rgb[channel].ToolTip = null;
            SetColor(System.Windows.Media.Color.FromRgb(channel == 0 ? (byte)value : Color.R, channel == 1 ? (byte)value : Color.G, channel == 2 ? (byte)value : Color.B)); Notify();
        }
        internal void PickPlane(Point position)
        {
            if (plane.ActualWidth <= 0 || plane.ActualHeight <= 0) return;
            updating = true; saturation.Value = Math.Max(0, Math.Min(100, position.X / plane.ActualWidth * 100)); lightness.Value = Math.Max(0, Math.Min(100, 100 - position.Y / plane.ActualHeight * 100)); updating = false;
            Color = FromHsl(hue.Value, saturation.Value / 100, lightness.Value / 100); UpdatePreview(); Notify();
        }
        private void UpdatePreview()
        {
            swatch.Background = new SolidColorBrush(Color); hex.Text = Hex;
            byte[] channels = { Color.R, Color.G, Color.B }; for (int i = 0; i < 3; i++) rgb[i].Text = channels[i].ToString(CultureInfo.InvariantCulture);
            saturation.Background = new LinearGradientBrush(FromHsl(hue.Value, 0, lightness.Value / 100), FromHsl(hue.Value, 1, lightness.Value / 100), 0);
            var ramp = new LinearGradientBrush(Colors.Black, Colors.White, 0); ramp.GradientStops.Add(new GradientStop(FromHsl(hue.Value, saturation.Value / 100, .5), .5)); lightness.Background = ramp;
            UpdateAlpha(); if (open) { RenderPlane(); UpdateMarker(); }
        }
        private void UpdateAlpha()
        {
            if (alpha == null) return;
            swatch.Opacity = Math.Max(.12, alpha.Value / 100);
            var transparent = Color; transparent.A = 0; alpha.Background = new LinearGradientBrush(transparent, Color, 0);
        }
        private void UpdateMarker()
        {
            Canvas.SetLeft(marker, Math.Max(0, Math.Min(plane.ActualWidth - 12, saturation.Value / 100 * plane.ActualWidth - 6)));
            Canvas.SetTop(marker, Math.Max(0, Math.Min(plane.ActualHeight - 12, (1 - lightness.Value / 100) * plane.ActualHeight - 6)));
        }
        private void RenderPlane()
        {
            if (renderedHue == hue.Value && planeImage.Source != null) return;
            const int width = 192, height = 128; var pixels = new byte[width * height * 4];
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++) {
                var color = FromHsl(hue.Value, x / (double)(width - 1), 1 - y / (double)(height - 1)); int offset = (y * width + x) * 4;
                pixels[offset] = color.B; pixels[offset + 1] = color.G; pixels[offset + 2] = color.R; pixels[offset + 3] = 255;
            }
            var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4); bitmap.Freeze(); planeImage.Source = bitmap; renderedHue = hue.Value;
        }
        internal string Hex { get { return "#" + Color.R.ToString("X2", CultureInfo.InvariantCulture) + Color.G.ToString("X2", CultureInfo.InvariantCulture) + Color.B.ToString("X2", CultureInfo.InvariantCulture); } }
        internal static Color FromHsl(double hue, double saturation, double lightness)
        {
            double chroma = (1 - Math.Abs(2 * lightness - 1)) * saturation;
            double middle = chroma * (1 - Math.Abs((hue / 60) % 2 - 1)), offset = lightness - chroma / 2;
            double r = 0, g = 0, b = 0;
            if (hue < 60) { r = chroma; g = middle; } else if (hue < 120) { r = middle; g = chroma; }
            else if (hue < 180) { g = chroma; b = middle; } else if (hue < 240) { g = middle; b = chroma; }
            else if (hue < 300) { r = middle; b = chroma; } else { r = chroma; b = middle; }
            return System.Windows.Media.Color.FromRgb((byte)Math.Round((r + offset) * 255), (byte)Math.Round((g + offset) * 255), (byte)Math.Round((b + offset) * 255));
        }
    }
}
