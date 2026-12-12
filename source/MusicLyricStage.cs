using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace RainStrap
{
    // Original native renderer: seven reusable rows, no web view or continuous window blur.
    internal sealed class MusicLyricStage : Grid
    {
        internal readonly TextBlock[] Rows = new TextBlock[7];
        internal event Action<double> SeekRequested;
        private readonly StackPanel stack = new StackPanel();
        private readonly TranslateTransform motion = new TranslateTransform();
        private readonly List<LinearGradientBrush> wordBrushes = new List<LinearGradientBrush>();
        private readonly List<LyricWord> words = new List<LyricWord>();
        private IList<LyricLine> lines;
        private int current = -1;
        private bool focusMode;
        private int browseIndex = -1, playingIndex = -1, wheelRemainder;
        private readonly Button jump;
        private readonly DispatcherTimer browseTimeout;
        internal event Action BrowseEnded;
        private double lastPosition, lastDuration;
        private static readonly DependencyProperty ActiveBrushProperty = DependencyProperty.Register("ActiveBrush", typeof(Brush), typeof(MusicLyricStage), new PropertyMetadata(Brushes.White, ThemeChanged));
        private static readonly DependencyProperty IdleBrushProperty = DependencyProperty.Register("IdleBrush", typeof(Brush), typeof(MusicLyricStage), new PropertyMetadata(Brushes.Gray, ThemeChanged));
        private static void ThemeChanged(DependencyObject value, DependencyPropertyChangedEventArgs args) { var stage = (MusicLyricStage)value; stage.UpdateWords(stage.lastPosition, stage.lastDuration); }
        internal bool FocusMode { get { return focusMode; } set { focusMode = value; } }
        internal int HighlightedWords { get; private set; }
        internal MusicLyricStage()
        {
            Name = "MusicLyricStage"; ClipToBounds = true; Margin = new Thickness(18, 8, 8, 8); Background = Brushes.Transparent;
            SetResourceReference(ActiveBrushProperty, "PanelInk"); SetResourceReference(IdleBrushProperty, "PanelMuted");
            stack.RenderTransform = motion; stack.VerticalAlignment = VerticalAlignment.Top;
            Children.Add(stack);
            OpacityMask = new LinearGradientBrush(new GradientStopCollection {
                new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.Black, 0.13),
                new GradientStop(Colors.Black, 0.87), new GradientStop(Colors.Transparent, 1) }, new Point(0, 0), new Point(0, 1));
            for (int i = 0; i < Rows.Length; i++) {
                int row = i;
                var item = new LocalizedTextBlock { Name = "MusicLyric" + i, TextWrapping = TextWrapping.Wrap, FontSize = 23,
                    Margin = new Thickness(6, 17, 10, 17), MaxHeight = 120, TextTrimming = TextTrimming.CharacterEllipsis,
                    Cursor = Cursors.Hand, RenderTransformOrigin = new Point(0, 0.5), RenderTransform = new ScaleTransform(1, 1) };
                item.SetResourceReference(TextBlock.ForegroundProperty, "PanelInk");
                item.MouseLeftButtonDown += delegate { JumpToLine(current + row - 3); };
                Rows[i] = item; stack.Children.Add(item);
            }
            jump = new Button { Name = "MusicLyricJump", Height = 23, MinHeight = 0, MinWidth = 62, Padding = new Thickness(6, 0, 6, 0), FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0),
                Visibility = Visibility.Collapsed, Cursor = Cursors.Hand, Style = null };
            jump.SetResourceReference(Control.ForegroundProperty, "PanelInk");
            jump.SetResourceReference(Control.BorderBrushProperty, "PanelInk");
            jump.Background = Brushes.Transparent;
            jump.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Border CornerRadius='12' BorderThickness='1' BorderBrush='{TemplateBinding BorderBrush}' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border></ControlTemplate>");
            System.Windows.Automation.AutomationProperties.SetName(jump, L10n.T("从选中歌词播放"));
            jump.Click += delegate { JumpToLine(browseIndex); };
            Children.Add(jump);
            browseTimeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            browseTimeout.Tick += delegate { EndBrowse(true); };
            PreviewMouseWheel += delegate(object sender, MouseWheelEventArgs args) {
                if (lines == null || lines.Count == 0) return;
                args.Handled = true;
                wheelRemainder += args.Delta;
                int steps = wheelRemainder / 120;
                if (steps == 0) return;
                wheelRemainder %= 120;
                BrowseBy(-steps);
            };
            IsVisibleChanged += delegate { if (!IsVisible) EndBrowse(false); };
            SizeChanged += delegate { Recenter(false, 0); };
        }
        internal void ShowLines(IList<LyricLine> value, int index, double position, double duration, bool animate)
        {
            playingIndex = index;
            lastPosition = position;
            lastDuration = duration;
            if (browseIndex >= 0 && ReferenceEquals(lines, value) && browseIndex < value.Count) return;
            EndBrowse(false);
            RenderLines(value, index, position, duration, animate);
        }

        internal void EndBrowse(bool resume)
        {
            browseTimeout.Stop();
            if (browseIndex < 0) return;
            browseIndex = -1;
            wheelRemainder = 0;
            jump.Visibility = Visibility.Collapsed;
            foreach (var row in Rows) row.Margin = new Thickness(6, 17, 10, 17);
            if (resume && BrowseEnded != null) BrowseEnded();
        }

        private void JumpToLine(int index)
        {
            if (lines == null || index < 0 || index >= lines.Count || SeekRequested == null) return;
            double time = lines[index].Time;
            EndBrowse(false);
            SeekRequested(time);
        }

        internal void BrowseBy(int steps)
        {
            if (lines == null || lines.Count == 0) return;
            int start = browseIndex < 0 ? Math.Max(playingIndex, 0) : browseIndex;
            browseIndex = Math.Max(0, Math.Min(lines.Count - 1, start + steps));
            Rows[3].Margin = new Thickness(6, 17, 90, 17);
            var time = TimeSpan.FromSeconds(Math.Max(0, lines[browseIndex].Time));
            jump.Content = "▶ " + ((int)time.TotalMinutes).ToString("00") + ":" + time.Seconds.ToString("00");
            jump.Visibility = Visibility.Visible;
            browseTimeout.Stop();
            browseTimeout.Start();
            RenderLines(lines, browseIndex, lastPosition, lastDuration, true);
        }

        private void RenderLines(IList<LyricLine> value, int index, double position, double duration, bool animate)
        {
            int previous = current; lines = value; current = index; wordBrushes.Clear(); words.Clear();
            L10n.SetPreserve(this, lines.Count > 0);
            for (int i = 0; i < Rows.Length; i++) {
                int at = index + i - 3, distance = Math.Abs(i - 3);
                var item = Rows[i]; item.Inlines.Clear(); item.Text = "";
                if (at >= 0 && at < lines.Count) { var text = new LocalizedRun(lines[at].Text); text.SetResourceReference(TextElement.ForegroundProperty, "PanelInk"); item.Inlines.Add(text); }
                item.FontSize = focusMode ? 32 : 23; item.FontWeight = i == 3 ? FontWeights.SemiBold : FontWeights.Normal;
                item.MaxHeight = focusMode ? 150 : 120;
                item.BeginAnimation(OpacityProperty, null); item.Opacity = distance == 0 ? 1 : distance == 1 ? 0.48 : distance == 2 ? 0.23 : 0.08;
                var scale = (ScaleTransform)item.RenderTransform; double target = distance == 0 ? 1 : 0.85;
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, null); scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                scale.ScaleX = scale.ScaleY = target;
                if (animate && SystemParameters.ClientAreaAnimation) {
                    var sizing = new DoubleAnimation(distance == 0 ? 0.91 : target, target, TimeSpan.FromMilliseconds(460)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop };
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty, sizing); scale.BeginAnimation(ScaleTransform.ScaleYProperty, sizing);
                }
                item.Effect = distance <= 1 ? null : new BlurEffect { Radius = distance == 2 ? 0.7 : 1.3, RenderingBias = RenderingBias.Performance };
            }
            if (browseIndex < 0 && index >= 0 && index < lines.Count && lines[index].Words.Count > 0 && lines[index].Words.Count <= 512) {
                Rows[3].Inlines.Clear();
                string concatenated = String.Concat(lines[index].Words.Select(word => word.Text));
                // Preserve prefix text and translations rather than dropping them for karaoke.
                int wordStart = lines[index].Text.IndexOf(concatenated, StringComparison.Ordinal);
                if (wordStart >= 0) {
                    if (wordStart > 0) Rows[3].Inlines.Add(new LocalizedRun(lines[index].Text.Substring(0, wordStart)));
                    foreach (var word in lines[index].Words) {
                        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
                        brush.GradientStops.Add(new GradientStop(Colors.Black, 0)); brush.GradientStops.Add(new GradientStop(Colors.Black, 0));
                        brush.GradientStops.Add(new GradientStop(Colors.Transparent, 0)); brush.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
                        Rows[3].Inlines.Add(new LocalizedRun(word.Text) { Foreground = brush }); words.Add(word); wordBrushes.Add(brush);
                    }
                    int tail = wordStart + concatenated.Length;
                    if (tail < lines[index].Text.Length) { var translation = new LocalizedRun(lines[index].Text.Substring(tail)) { FontSize = focusMode ? 19 : 15 }; translation.SetResourceReference(TextElement.ForegroundProperty, "PanelMuted"); Rows[3].Inlines.Add(translation); }
                } else Rows[3].Text = lines[index].Text;
            }
            UpdateWords(position, duration);
            UpdateLayout(); Recenter(animate, previous >= 0 ? index - previous : 0);
        }
        internal void Recenter(bool animate, int direction)
        {
            if (ActualHeight <= 0) return;
            double middle = Rows[3].TranslatePoint(new Point(0, Rows[3].ActualHeight / 2), stack).Y;
            double target = ActualHeight / 2 - middle;
            motion.BeginAnimation(TranslateTransform.YProperty, null); motion.Y = target;
            if (animate && Math.Abs(direction) == 1 && SystemParameters.ClientAreaAnimation) {
                double step = Math.Max(45, Rows[3].ActualHeight + 34);
                motion.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(target + Math.Sign(direction) * step, target, TimeSpan.FromMilliseconds(520)) {
                    EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
            }
        }
        internal void UpdateWords(double position, double duration)
        {
            lastPosition = position; lastDuration = duration;
            HighlightedWords = 0; if (words.Count == 0) return;
            var active = GetValue(ActiveBrushProperty) as SolidColorBrush; var idle = GetValue(IdleBrushProperty) as SolidColorBrush;
            Color activeColor = active == null ? Colors.White : active.Color, idleColor = idle == null ? Colors.Gray : idle.Color;
            double lineEnd = current + 1 < lines.Count ? lines[current + 1].Time : duration;
            for (int i = 0; i < words.Count; i++) {
                double end = words[i].End > words[i].Time ? words[i].End : i + 1 < words.Count ? words[i + 1].Time : lineEnd;
                if (end <= words[i].Time) end = words[i].Time + 0.4;
                double fraction = Math.Max(0, Math.Min(1, (position - words[i].Time) / (end - words[i].Time)));
                if (fraction > 0) HighlightedWords++;
                var stops = wordBrushes[i].GradientStops;
                stops[0].Color = stops[1].Color = activeColor; stops[2].Color = stops[3].Color = idleColor;
                stops[1].Offset = fraction; stops[2].Offset = Math.Min(1, fraction + 0.04);
            }
        }
        internal void StopMotion()
        {
            motion.BeginAnimation(TranslateTransform.YProperty, null);
            foreach (var item in Rows) { var scale = (ScaleTransform)item.RenderTransform; scale.BeginAnimation(ScaleTransform.ScaleXProperty, null); scale.BeginAnimation(ScaleTransform.ScaleYProperty, null); }
        }
    }
}
