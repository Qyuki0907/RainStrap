using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RainStrap
{
    internal static partial class UiSmoke
    {
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr first, IntPtr second);

        private static void CheckFontsAndFrame(RainStrapWindow window, string output, List<string> results)
        {
            string previous = LauncherFonts.Root; LauncherFonts.Root = Path.Combine(output, "font-fixtures-" + Guid.NewGuid().ToString("N"));
            try {
                var choices = LauncherFonts.List();
                if (choices.Count != 10) throw new InvalidOperationException("Expected exactly ten curated fonts.");
                foreach (var choice in choices) CheckTextGlyphs(choice.Family);
                results.Add("PASS Ten curated font families render Chinese and Latin text without symbol glyphs or missing glyph indices");
                string systemFonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
                var imported = LauncherFonts.Import(Path.Combine(systemFonts, "consola.ttf"));
                CheckTextGlyphs(imported[0].Family);
                var importedText = new FormattedText("Rain Strap", CultureInfo.GetCultureInfo("en-US"), FlowDirection.LeftToRight, new Typeface(imported[0].Family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 16, Brushes.Black, 1);
                var importedDrawing = new DrawingGroup(); using (var context = importedDrawing.Open()) context.DrawText(importedText, new Point());
                if (!UsesImportedFont(importedDrawing, LauncherFonts.Root)) throw new InvalidOperationException("Imported typeface did not resolve to the copied font file.");
                if (!LauncherFonts.List().Any(choice => choice.Id == imported[0].Id)) throw new InvalidOperationException("Imported font not persisted.");
                string id = imported[0].Id;
                string preferenceFolder = Path.Combine(LauncherFonts.Root, "preferences-fixture");
                PreferencesStore.Save(new LauncherPreferences { LauncherFont = id }, preferenceFolder);
                if (PreferencesStore.Load(preferenceFolder).LauncherFont != id) throw new InvalidOperationException("Imported font preference failed to persist.");
                AppearanceCall(window, "RefreshLauncherFonts", id); AppearanceCall(window, "ApplyAppearance"); Refresh(window);
                var selected = RequireElement<ComboBox>(window, "LauncherFontInput").SelectedItem as LauncherFontChoice;
                if (selected == null || selected.Id != id) throw new InvalidOperationException("Imported font was not selected.");
                CheckTextGlyphs(window.FontFamily);
                bool rejected = false;
                try { LauncherFonts.Import(Path.Combine(systemFonts, "wingding.ttf")); } catch (InvalidDataException) { rejected = true; }
                if (!rejected) throw new InvalidOperationException("Symbol font import was not rejected.");
                string invalid = Path.Combine(LauncherFonts.Root, "broken.ttf"); File.WriteAllText(invalid, "not a font");
                rejected = false; try { LauncherFonts.Import(invalid); } catch { rejected = true; }
                if (!rejected) throw new InvalidOperationException("Broken font accepted.");
                results.Add("PASS Real TTF imported into isolated storage, survives re-enumeration and applies with Chinese fallback; symbol and broken fonts rejected");
                AppearanceCall(window, "SelectLauncherFont", "Wingdings"); AppearanceCall(window, "ApplyAppearance");
                if (((LauncherFontChoice)RequireElement<ComboBox>(window, "LauncherFontInput").SelectedItem).Id != LauncherFonts.DefaultId)
                    throw new InvalidOperationException("Legacy symbol font did not fall back to Microsoft YaHei UI.");
                var theme = RequireElement<ComboBox>(window, "AppearanceInput"); theme.SelectedIndex = 6;
                var slider = RequireElement<Slider>(window, "BackgroundBrightness"); slider.Value = 83;
                RequireElement<Slider>(window.ThemeDock, "TintOpacity").Value = 12;
                RequireElement<Button>(window, "ResetAllAppearance").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(100); Refresh(window);
                var reset = (AppearanceOptions)AppearanceCall(window, "ReadAppearanceOptions");
                var defaults = new AppearanceOptions(); defaults.Validate();
                if (theme.SelectedIndex != 0 || ((LauncherFontChoice)RequireElement<ComboBox>(window, "LauncherFontInput").SelectedItem).Id != LauncherFonts.DefaultId ||
                    new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(reset) != new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(defaults))
                    throw new InvalidOperationException("Reset-all did not restore all appearance defaults.");
                var scroll = RequireElement<ScrollViewer>(window, "SettingsScroll"); scroll.ScrollToTop(); Refresh(window);
                EnsureWithin(RequireElement<Button>(window, "ResetAllAppearance"), RequireElement<FrameworkElement>(window, "SettingsPanel"));
                SavePreview(window, Path.Combine(output, "preview-appearance-reset-fonts.png"));
                results.Add("PASS Legacy symbol selection falls back to Microsoft YaHei UI; upper-right reset restores Rain Strap, font, colors, media and all background parameters");
                var border = RequireElement<Border>(window, "ShellSurface");
                if (border.Margin != new Thickness(0) || border.CornerRadius.TopLeft != 24) throw new InvalidOperationException("Shell does not align with rounded window edge.");
                IntPtr handle = new WindowInteropHelper(window).Handle;
                if (!window.AllowsTransparency || ((FrameworkElement)window.Content).OpacityMask == null || window.Background != Brushes.Transparent) throw new InvalidOperationException("Per-pixel transparent rounded frame is missing.");
                CheckAntialiasedCorners(window); if (window.ThemeDock != null) CheckAntialiasedCorners(window.ThemeDock);
                results.Add("PASS Main and theme-dock corners have transparent outside pixels and fractional alpha at 100%, 125% and 150% rendering scale");
                double width = window.ActualWidth, height = window.ActualHeight;
                var positions = new[] { new Point(2, height / 2), new Point(width - 2, height / 2), new Point(width / 2, 2), new Point(width / 2, height - 2),
                    new Point(8, 8), new Point(width - 8, 8), new Point(8, height - 8), new Point(width - 8, height - 8) };
                int[] expected = { 10, 11, 12, 15, 13, 14, 16, 17 };
                NativeWindowRect rectangle = CaptureNativeRect(window); var source = HwndSource.FromHwnd(handle); double scale = source.CompositionTarget.TransformToDevice.M11;
                for (int index = 0; index < positions.Length; index++) {
                    var point = positions[index];
                    int x = rectangle.Left + (int)Math.Round(point.X * scale), y = rectangle.Top + (int)Math.Round(point.Y * scale);
                    var packed = new IntPtr((y << 16) | (x & 0xFFFF));
                    int actual = SendMessage(handle, 0x0084, IntPtr.Zero, packed).ToInt32();
                    int expectedNative = expected[index] == 12 ? 1 : expected[index];
                    if (RoundedWindowFrame.HitTest(point, new Size(width, height)) != expected[index] || actual != expectedNative)
                        throw new InvalidOperationException("Rounded resize hit test failed at " + index + ": " + actual);
                }
                if (RoundedWindowFrame.HitTest(new Point(0, 0), new Size(width, height)) != 0 || RoundedWindowFrame.HitTest(new Point(50, 50), new Size(width, height)) != 0)
                    throw new InvalidOperationException("Resize hit zones intrude into corners or content.");
                results.Add("PASS Rounded frame routes the top edge to client dragging and retains side, bottom and corner resizing");
            }
            finally { LauncherFonts.Root = previous; AppearanceCall(window, "RefreshLauncherFonts", LauncherFonts.DefaultId); AppearanceCall(window, "ApplyAppearance"); }
        }

        private static void CheckAntialiasedCorners(Window window)
        {
            var root = (FrameworkElement)window.Content;
            if (root.ActualWidth <= 0 || root.ActualHeight <= 0) throw new InvalidOperationException("Frame not arranged.");
            foreach (double scale in new[] { 1.0, 1.25, 1.5 }) {
                int width = (int)Math.Ceiling(root.ActualWidth * scale), height = (int)Math.Ceiling(root.ActualHeight * scale);
                var bitmap = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32); bitmap.Render(root);
                int edge = (int)Math.Ceiling(24 * scale); byte[] pixels = new byte[edge * edge * 4]; bitmap.CopyPixels(new Int32Rect(0, 0, edge, edge), pixels, edge * 4, 0);
                if (pixels[3] != 0) throw new InvalidOperationException("Outer corner is opaque.");
                int fractions = 0; for (int index = 3; index < pixels.Length; index += 4) if (pixels[index] > 0 && pixels[index] < 255) fractions++;
                if (fractions < 8) throw new InvalidOperationException("Curved edge lacks anti-aliased coverage at " + scale);
            }
        }

        private static void CheckTextGlyphs(FontFamily family)
        {
            var text = new FormattedText("Rain Strap 设置 外观主题 微软字体 雨中心 保存偏好 0123456789", CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight, new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 16, Brushes.Black, 1);
            var drawing = new DrawingGroup(); using (var context = drawing.Open()) context.DrawText(text, new Point());
            int count = 0; CheckGlyphDrawing(drawing, ref count);
            if (count == 0) throw new InvalidOperationException("Font produced no glyphs.");
        }

        private static void CheckGlyphDrawing(Drawing drawing, ref int count)
        {
            var glyph = drawing as GlyphRunDrawing;
            if (glyph != null) {
                if (glyph.GlyphRun.GlyphTypeface.Symbol || glyph.GlyphRun.GlyphIndices.Any(index => index == 0))
                    throw new InvalidOperationException("Missing or symbolic text glyph.");
                count += glyph.GlyphRun.GlyphIndices.Count;
            }
            var group = drawing as DrawingGroup; if (group != null) foreach (Drawing child in group.Children) CheckGlyphDrawing(child, ref count);
        }

        private static bool UsesImportedFont(Drawing drawing, string root)
        {
            var glyph = drawing as GlyphRunDrawing;
            if (glyph != null && glyph.GlyphRun.GlyphTypeface.FontUri.IsFile && glyph.GlyphRun.GlyphTypeface.FontUri.LocalPath.StartsWith(Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase)) return true;
            var group = drawing as DrawingGroup;
            return group != null && group.Children.Any(child => UsesImportedFont(child, root));
        }
    }
}
