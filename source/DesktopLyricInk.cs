using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace RainStrap
{
    internal sealed class DesktopLyricInk : FrameworkElement
    {
        private sealed class WordShape
        {
            internal Geometry Region;
            internal Rect Bounds;
            internal double Start, End;
        }
        private sealed class Caption
        {
            internal Geometry Main, Translation, Previous, Next;
            internal double Height, MainHeight, Width;
            internal readonly List<WordShape> Words = new List<WordShape>();
        }
        private Caption caption, outgoing;
        private LyricLine line;
        private string signature = "";
        private double position, lineStart, lineEnd, entered;
        private bool transitioning;
        private DesktopLyricOptions options;
        private Color color;
        private Brush activeBrush, idleBrush, secondaryBrush, previewBrush;
        private readonly Pen outline = new Pen(new SolidColorBrush(Color.FromArgb(170, 14, 17, 28)), 2.2) { LineJoin = PenLineJoin.Round };
        internal int GeometryBuilds { get; private set; }
        internal int RenderCount { get; private set; }
        internal string PrimaryText { get; private set; }
        internal string TranslationText { get; private set; }
        internal bool HasTimedWords { get { return caption != null && caption.Words.Count > 0; } }
        internal bool Transitioning { get { return transitioning; } }
        internal bool Moving { get { return options != null && (options.Style == "Danmaku" || transitioning); } }
        internal DesktopLyricInk() { Name = "DesktopLyricInk"; IsHitTestVisible = false; ClipToBounds = true; outline.Freeze(); }
        internal void ResetLayout() { signature = ""; }
        internal void StopMotion() { transitioning = false; outgoing = null; InvalidateVisual(); }
        private static Brush Solid(Color value, double opacity)
        { var brush = new SolidColorBrush(value) { Opacity = opacity }; brush.Freeze(); return brush; }
        internal void Frame(IList<LyricLine> lines, int index, double time, double duration, DesktopLyricOptions value, Color themeColor, FontFamily family, bool animate)
        {
            options = value; position = time;
            var nextLine = index >= 0 && index < lines.Count ? lines[index] : null;
            string nextSignature = value.Style + "/" + value.FontSize + "/" + value.Translation + "/" + value.WordHighlight + "/" + ActualWidth + "/" + family.Source;
            bool changed = line != nextLine || nextSignature != signature;
            if (changed) {
                outgoing = caption; line = nextLine; signature = nextSignature;
                PrimaryText = DesktopLyricText.Primary(line); TranslationText = value.Translation ? DesktopLyricText.Secondary(line) : "";
                lineStart = line == null ? 0 : line.Time; lineEnd = line == null ? 8 : DesktopLyricText.LineEnd(lines, index, duration);
                caption = Build(lines, index, family); GeometryBuilds++;
                transitioning = animate && outgoing != null && line != null && (value.Style == "Float" || value.Style == "Carousel") && SystemParameters.ClientAreaAnimation;
                entered = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
            }
            Color nextColor = value.Color == "Custom" ? AppearancePalette.Parse(value.CustomColor) : value.Color == "Peach" ? Color.FromRgb(255, 179, 172) : value.Color == "Ice" ? Color.FromRgb(161, 220, 255) : value.Color == "White" ? Colors.White : themeColor;
            bool paletteChanged = activeBrush == null || color != nextColor;
            if (paletteChanged) {
                color = nextColor; activeBrush = Solid(color, 1); idleBrush = Solid(color, 0.56); secondaryBrush = Solid(color, 0.94); previewBrush = Solid(color, 0.40);
            }
            if (transitioning && Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency - entered >= 0.42) { transitioning = false; outgoing = null; }
            if (changed || paletteChanged || HasTimedWords || Moving) InvalidateVisual();
        }
        private FormattedText Format(string text, double size, FontFamily family, bool primary, bool horizontal)
        {
            var formatted = new FormattedText(text, CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight,
                new Typeface(family, FontStyles.Normal, primary ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, Brushes.White, 1);
            formatted.MaxTextWidth = horizontal ? 12000 : Math.Max(100, ActualWidth - 40);
            formatted.MaxLineCount = horizontal ? 1 : primary ? 2 : 1;
            formatted.Trimming = TextTrimming.CharacterEllipsis;
            formatted.TextAlignment = horizontal ? TextAlignment.Left : TextAlignment.Center;
            return formatted;
        }
        private static Geometry GeometryOf(FormattedText formatted, double top)
        { var geometry = formatted.BuildGeometry(new Point(0, top)); if (geometry.CanFreeze) geometry.Freeze(); return geometry; }
        private Caption Build(IList<LyricLine> lines, int index, FontFamily family)
        {
            var result = new Caption(); if (line == null || PrimaryText.Length == 0) return result;
            bool horizontal = options.Style == "Danmaku";
            var main = Format(PrimaryText, options.FontSize, family, true, horizontal);
            result.Main = GeometryOf(main, 0); result.MainHeight = result.Height = main.Height; result.Width = main.WidthIncludingTrailingWhitespace;
            if (TranslationText.Length > 0) {
                var translated = Format(TranslationText, options.FontSize * 0.68, family, false, horizontal);
                result.Translation = GeometryOf(translated, main.Height + 9); result.Height += translated.Height + 9; result.Width = Math.Max(result.Width, translated.WidthIncludingTrailingWhitespace);
            }
            if (options.Style == "Carousel") {
                if (index > 0) result.Previous = GeometryOf(Format(DesktopLyricText.Primary(lines[index - 1]), options.FontSize * 0.55, family, false, false), -options.FontSize * 0.9);
                if (index + 1 < lines.Count) result.Next = GeometryOf(Format(DesktopLyricText.Primary(lines[index + 1]), options.FontSize * 0.55, family, false, false), result.Height + 17);
            }
            if (options.WordHighlight && line.Words.Count > 0 && line.Words.Count <= 512) {
                string combined = String.Concat(line.Words.Select(word => word.Text)); int start = PrimaryText.IndexOf(combined, StringComparison.Ordinal);
                if (start >= 0) for (int indexWord = 0; indexWord < line.Words.Count; indexWord++) {
                    var word = line.Words[indexWord]; int count = word.Text.Length;
                    if (count > 0 && start + count <= PrimaryText.Length) {
                        var region = main.BuildHighlightGeometry(new Point(0, 0), start, count);
                        if (region != null && !region.IsEmpty()) {
                            if (region.CanFreeze) region.Freeze();
                            double end = word.End > word.Time ? word.End : indexWord + 1 < line.Words.Count ? line.Words[indexWord + 1].Time : lineEnd;
                            result.Words.Add(new WordShape { Region = region, Bounds = region.Bounds, Start = word.Time, End = Math.Max(word.Time + 0.01, end) });
                        }
                    }
                    start += count;
                }
            }
            return result;
        }
        protected override void OnRender(DrawingContext drawing)
        {
            base.OnRender(drawing); RenderCount++;
            if (caption == null || options == null || caption.Main == null) return;
            drawing.PushOpacity(options.Opacity / 100);
            double top = Math.Max(5, (ActualHeight - caption.Height) / 2);
            if (options.Style == "Danmaku") {
                double progress = DesktopLyricText.Fraction(position, lineStart, lineEnd);
                double travel = ActualWidth + caption.Width + 40;
                DrawCaption(drawing, caption, ActualWidth + 20 - travel * progress, top, 1, true);
            } else if (transitioning && outgoing != null) {
                double progress = Math.Min(1, (Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency - entered) / 0.42);
                progress = 1 - Math.Pow(1 - progress, 3);
                DrawCaption(drawing, outgoing, 20, top - 14 * progress, 1 - progress, false);
                DrawCaption(drawing, caption, 20, top + 14 * (1 - progress), progress, true);
            } else DrawCaption(drawing, caption, 20, top, 1, true);
            drawing.Pop();
        }
        private void DrawCaption(DrawingContext drawing, Caption item, double left, double top, double opacity, bool highlight)
        {
            drawing.PushOpacity(opacity); drawing.PushTransform(new TranslateTransform(left, top));
            bool karaoke = highlight && item.Words.Count > 0;
            Paint(drawing, item.Main, karaoke ? idleBrush : activeBrush);
            if (karaoke) foreach (var word in item.Words) {
                double progress = DesktopLyricText.Fraction(position, word.Start, word.End); if (progress <= 0) continue;
                drawing.PushClip(word.Region);
                drawing.PushClip(new RectangleGeometry(new Rect(word.Bounds.Left, word.Bounds.Top, word.Bounds.Width * progress, word.Bounds.Height)));
                drawing.DrawGeometry(activeBrush, null, item.Main); drawing.Pop(); drawing.Pop();
            }
            if (item.Translation != null) Paint(drawing, item.Translation, secondaryBrush);
            if (item.Previous != null) Paint(drawing, item.Previous, previewBrush);
            if (item.Next != null) Paint(drawing, item.Next, previewBrush);
            drawing.Pop(); drawing.Pop();
        }
        private void Paint(DrawingContext drawing, Geometry geometry, Brush fill)
        { drawing.DrawGeometry(null, outline, geometry); drawing.DrawGeometry(fill, null, geometry); }
    }
}
