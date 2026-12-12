using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Media;

namespace RainStrap
{
    public sealed class AppearanceOptions
    {
        public string StartColor { get; set; }
        public string EndColor { get; set; }
        public string AccentColor { get; set; }
        public double TintOpacity { get; set; }
        public double CardOpacity { get; set; }
        public bool OverrideSurfaces { get; set; }
        public bool GradientEnabled { get; set; }
        public bool NativeGlass { get; set; }
        public string GlassColor { get; set; }
        public string FrontColor { get; set; }
        public string ButtonColor { get; set; }
        public string PrimaryButtonColor { get; set; }
        public double PrimaryButtonOpacity { get; set; }
        public double AccentOpacity { get; set; }
        public double TextOpacity { get; set; }
        public double MutedOpacity { get; set; }
        public double ButtonTextOpacity { get; set; }
        public double AccentTextOpacity { get; set; }
        public string InputColor { get; set; }
        public string TextColor { get; set; }
        public string MutedColor { get; set; }
        public string BorderColor { get; set; }
        public string ButtonTextColor { get; set; }
        public string AccentTextColor { get; set; }
        public double GlassOpacity { get; set; }
        public double ButtonOpacity { get; set; }
        public double InputOpacity { get; set; }
        public double BorderOpacity { get; set; }
        public double ControlRadius { get; set; }
        public string BackgroundKind { get; set; }
        public string VideoPath { get; set; }
        public double Volume { get; set; }
        public double Speed { get; set; }
        public string Fit { get; set; }
        public bool Flip { get; set; }
        public string Filter { get; set; }
        public double Brightness { get; set; }
        public double Contrast { get; set; }
        public double Saturation { get; set; }
        public double Hue { get; set; }
        public double MediaOpacity { get; set; }
        public double Zoom { get; set; }
        public double OffsetX { get; set; }
        public double OffsetY { get; set; }
        public double Blur { get; set; }
        public double Dim { get; set; }
        public bool PauseMinimized { get; set; }
        public bool PauseInGame { get; set; }
        public bool BackgroundRain { get; set; }
        public bool LaunchPanelCustomColors { get; set; }
        public string LaunchPanelStartColor { get; set; }
        public string LaunchPanelEndColor { get; set; }
        public string LaunchPanelRainTint { get; set; }
        public string LaunchPanelButtonColor { get; set; }
        public string LaunchPanelTextColor { get; set; }
        public double LaunchPanelRainSize { get; set; }
        public double LaunchPanelRainSpeed { get; set; }
        public string LaunchPanelFont { get; set; }

        public AppearanceOptions()
        {
            StartColor = "#CFDEEF"; EndColor = "#EBDFEF"; AccentColor = "#6287D9";
            PrimaryButtonColor = ""; PrimaryButtonOpacity = AccentOpacity = TextOpacity = MutedOpacity = ButtonTextOpacity = AccentTextOpacity = 100;
            TintOpacity = 72; CardOpacity = 88; BackgroundKind = "None"; VideoPath = "";
            GradientEnabled = true; NativeGlass = true;
            GlassColor = "#DCE8FA"; FrontColor = "#FAFCFF"; ButtonColor = "#FFFFFF"; InputColor = "#FFFFFF";
            TextColor = "#24344D"; MutedColor = "#586D89"; BorderColor = "#CFDCEC"; ButtonTextColor = "#24344D"; AccentTextColor = "#FFFFFF";
            GlassOpacity = 9; ButtonOpacity = 100; InputOpacity = 100; BorderOpacity = 100; ControlRadius = 14;
            Volume = 0; Speed = 100; Fit = "Cover"; Filter = L10n.T("None");
            Brightness = 50; Contrast = 50; Saturation = 50; MediaOpacity = 100;
            Zoom = 100; Dim = 15; PauseMinimized = true;
            LaunchPanelStartColor = "#E5EDF8"; LaunchPanelEndColor = "#F1EBF7"; LaunchPanelRainTint = "#5B81D3";
            LaunchPanelButtonColor = "#5B81D3"; LaunchPanelTextColor = "#24344D";
            LaunchPanelRainSize = LaunchPanelRainSpeed = 100;
            LaunchPanelFont = "";
        }

        internal AppearanceOptions Clone()
        {
            return (AppearanceOptions)MemberwiseClone();
        }

        internal void Validate()
        {
            AppearancePalette.Parse(StartColor); AppearancePalette.Parse(EndColor); AppearancePalette.Parse(AccentColor);
            // Resolve legacy themes once so subsequent accent edits do not recolor primary buttons.
            if (String.IsNullOrEmpty(PrimaryButtonColor)) PrimaryButtonColor = AccentColor;
            AppearancePalette.Parse(PrimaryButtonColor);
            foreach (double opacity in new[] { PrimaryButtonOpacity, AccentOpacity, TextOpacity, MutedOpacity, ButtonTextOpacity, AccentTextOpacity }) Range(opacity, 0, 100);
            foreach (string color in new[] { GlassColor, FrontColor, ButtonColor, InputColor, TextColor, MutedColor, BorderColor, ButtonTextColor, AccentTextColor }) AppearancePalette.Parse(color);
            Range(GlassOpacity, 0, 100); Range(ButtonOpacity, 0, 100); Range(InputOpacity, 0, 100); Range(BorderOpacity, 0, 100); Range(ControlRadius, 0, 24);
            Range(TintOpacity, 0, 100); Range(CardOpacity, 0, 100); Range(Volume, 0, 100); Range(Speed, 25, 200);
            Range(Brightness, 0, 100); Range(Contrast, 0, 100); Range(Saturation, 0, 100); Range(Hue, -180, 180);
            Range(MediaOpacity, 0, 100); Range(Zoom, 100, 200); Range(OffsetX, -100, 100); Range(OffsetY, -100, 100);
            Range(Blur, 0, 20); Range(Dim, 0, 85);
            foreach (string color in new[] { LaunchPanelStartColor, LaunchPanelEndColor, LaunchPanelRainTint, LaunchPanelButtonColor, LaunchPanelTextColor })
                AppearancePalette.Parse(color);
            Range(LaunchPanelRainSize, 25, 200); Range(LaunchPanelRainSpeed, 0, 200);
            if (LaunchPanelFont == null || LaunchPanelFont.Length > 2048) throw new InvalidDataException("启动面板字体无效。");
            if (!new[] { "None", "Image", "Video" }.Contains(BackgroundKind) ||
                !new[] { "Cover", "Contain", "Stretch", "Center" }.Contains(Fit) ||
                !new[] { "None", "Grayscale", "Sepia", "Cool", "Warm" }.Contains(Filter) ||
                VideoPath == null || VideoPath.Length > 4096) throw new InvalidDataException("背景参数无效。");
        }

        private static void Range(double value, double min, double max)
        {
            if (Double.IsNaN(value) || Double.IsInfinity(value) || value < min || value > max)
                throw new InvalidDataException("外观参数超出允许范围。");
        }
    }

    internal sealed class AppearancePalette
    {
        internal Color Start, End, Ink, Muted, Surface, Input, Line, Accent, AccentInk, Selected, Hover;
        internal bool Dark;

        internal static Color Parse(string hex)
        {
            if (hex == null || hex.Length != 7 || hex[0] != '#') throw new InvalidDataException("颜色需要 #RRGGBB 格式。");
            int rgb;
            if (!Int32.TryParse(hex.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb)) throw new InvalidDataException("颜色格式无效。");
            return Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        }

        internal static double Luminance(Color color)
        {
            return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
        }

        private static double Channel(byte channel)
        {
            double value = channel / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        internal static double ContrastRatio(Color left, Color right)
        {
            double a = Luminance(left), b = Luminance(right);
            return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
        }

        internal static Color Blend(Color a, Color b, double amount)
        {
            return Color.FromRgb((byte)Math.Round(a.R * (1 - amount) + b.R * amount),
                (byte)Math.Round(a.G * (1 - amount) + b.G * amount), (byte)Math.Round(a.B * (1 - amount) + b.B * amount));
        }

        internal static AppearancePalette Create(string theme, AppearanceOptions options)
        {
            Color start = Parse("#E5EDF8"), end = Parse("#F1EBF7"), accent = Parse("#5B81D3");
            switch (theme)
            {
                case "Acrylic": start = Parse("#D5E3F2"); end = Parse("#E9DFEE"); break;
                case "Mica": start = Parse("#DCE4EF"); end = Parse("#EAE9F3"); break;
                case "Dark": start = Parse("#131C2E"); end = Parse("#263247"); accent = Parse("#89ACF4"); break;
                case "Ocean": start = Parse("#CBE6E8"); end = Parse("#E3EEEB"); accent = Parse("#357F91"); break;
                case "Lavender": start = Parse("#DCD9EF"); end = Parse("#EFE0E8"); accent = Parse("#8163BC"); break;
                case "Custom": start = Parse(options.StartColor); end = Parse(options.EndColor); accent = Parse(options.AccentColor); break;
            }
            if (theme == "Custom" && !options.GradientEnabled) end = start;
            bool dark = Luminance(Blend(start, end, 0.5)) < 0.24;
            Color surface = dark ? Parse("#263349") : Parse("#FAFCFF");
            Color input = dark ? Parse("#314159") : Parse("#FFFFFF");
            var palette = new AppearancePalette {
                Start = start, End = end, Accent = accent, Dark = dark, Surface = surface, Input = input,
                Ink = dark ? Parse("#EAF0FC") : Parse("#24344D"), Muted = dark ? Parse("#B0BFD5") : Parse("#586D89"),
                Line = dark ? Parse("#4A5C76") : Parse("#CFDCEC"),
                AccentInk = ContrastRatio(accent, Colors.White) >= ContrastRatio(accent, Colors.Black) ? Colors.White : Colors.Black,
                Selected = Blend(input, accent, dark ? 0.30 : 0.16), Hover = Blend(input, accent, dark ? 0.18 : 0.09)
            };
            if (theme == "Custom" && options.OverrideSurfaces) {
                palette.Surface = Parse(options.FrontColor); palette.Input = Parse(options.InputColor);
                palette.Ink = Parse(options.TextColor); palette.Muted = Parse(options.MutedColor); palette.Line = Parse(options.BorderColor);
                palette.AccentInk = Parse(options.AccentTextColor);
                palette.Selected = Blend(palette.Input, accent, .22); palette.Hover = Blend(palette.Input, accent, .12);
            }
            return palette;
        }
    }

    public sealed class AppearancePreset
    {
        public string Theme { get; set; }
        public string Font { get; set; }
        public int Angle { get; set; }
        public string Image { get; set; }
        public AppearanceOptions Options { get; set; }

        internal void Validate()
        {
            if (!new[] { "Rain", "Acrylic", "Mica", "Dark", "Ocean", "Lavender", "Custom" }.Contains(Theme) ||
                String.IsNullOrWhiteSpace(Font) || Font.Length > 2048 || Image == null || Image.Length > 4096 ||
                (Angle != 0 && Angle != 35 && Angle != 90) || Options == null) throw new InvalidDataException("外观配置格式无效。");
            Options.Validate();
        }
    }

    internal static class AppearancePresetStore
    {
        internal static string Root = AppPaths.CustomColor;
        internal static string[] Names() { return Directory.Exists(Root) ? Directory.GetFiles(Root, "*.json").Select(Path.GetFileNameWithoutExtension).OrderBy(x => x).ToArray() : new string[0]; }
        private static string FilePath(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0 || name.Length > 48 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.EndsWith(".")) throw new ArgumentException("外观方案名称需要 1～48 个有效字符。");
            return Path.Combine(Root, name + ".json");
        }
        internal static void Save(string name, AppearancePreset preset)
        {
            preset.Validate(); string path = FilePath(name); Directory.CreateDirectory(Root);
            using (AtomicJsonFile.AcquireLock(path)) {
                byte[] before = File.Exists(path) ? File.ReadAllBytes(path) : null;
                AtomicJsonFile.Write(path, PortableData.ResourceJson(new JavaScriptSerializer().Serialize(preset), true), before, true);
            }
        }
        internal static AppearancePreset Load(string name)
        {
            string path = FilePath(name);
            if (new FileInfo(path).Length > 1048576) throw new InvalidDataException("外观方案文件过大。");
            var value = new JavaScriptSerializer().Deserialize<AppearancePreset>(PortableData.ResourceJson(File.ReadAllText(path, Encoding.UTF8), false));
            if (value == null) throw new InvalidDataException("外观方案为空。"); value.Validate(); return value;
        }
    }
}
