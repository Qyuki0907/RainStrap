using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace RainStrap
{
    public sealed class DesktopLyricOptions
    {
        public bool Enabled { get; set; }
        public bool Locked { get; set; }
        public string Style { get; set; }
        public string Color { get; set; }
        public string CustomColor { get; set; }
        public int ColorVersion { get; set; }
        public bool Translation { get; set; }
        public bool WordHighlight { get; set; }
        public double FontSize { get; set; }
        public double Opacity { get; set; }
        public double Width { get; set; }
        public double Left { get; set; }
        public double Top { get; set; }
        public bool HasPosition { get; set; }
        public int FramesPerSecond { get; set; }
        public DesktopLyricOptions()
        {
            Style = "Subtitle"; Color = "White"; CustomColor = "#FFFFFF"; ColorVersion = 1; Translation = WordHighlight = true;
            FontSize = 32; Opacity = 95; Width = 760; FramesPerSecond = 15;
        }
        internal void Validate()
        {
            if (!new[] { "Subtitle", "Float", "Carousel", "Danmaku" }.Contains(Style) || !new[] { "Peach", "Ice", "White", "Theme", "Custom" }.Contains(Color) ||
                !Finite(FontSize) || FontSize < 18 || FontSize > 56 || !Finite(Opacity) || Opacity < 35 || Opacity > 100 ||
                !Finite(Width) || Width < 420 || Width > 1200 || !Finite(Left) || Math.Abs(Left) > 100000 || !Finite(Top) || Math.Abs(Top) > 100000 ||
                (FramesPerSecond != 15 && FramesPerSecond != 30)) throw new InvalidDataException("桌面歌词设置超出范围。");
            AppearancePalette.Parse(CustomColor);
        }
        internal static bool Finite(double value) { return !Double.IsNaN(value) && !Double.IsInfinity(value); }
    }

    internal static class DesktopLyricText
    {
        internal static string Primary(LyricLine line)
        { string text = line == null ? "" : (line.Text ?? "").Split('\n')[0].Trim(); return text.Substring(0, Math.Min(600, text.Length)); }
        internal static string Secondary(LyricLine line)
        {
            if (line == null || String.IsNullOrEmpty(line.Text)) return "";
            string primary = Primary(line);
            string value = line.Text.Split('\n').Skip(1).Select(text => text.Trim()).FirstOrDefault(text => text.Length > 0 && text != primary) ?? "";
            return value.Substring(0, Math.Min(600, value.Length));
        }
        internal static double LineEnd(IList<LyricLine> lines, int index, double duration)
        { double start = lines[index].Time; return index + 1 < lines.Count ? lines[index + 1].Time : duration > start ? duration : start + 8; }
        internal static double Fraction(double position, double start, double end)
        { return Math.Max(0, Math.Min(1, (position - start) / Math.Max(0.001, end - start))); }
    }
}
