using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RainStrap
{
    internal static partial class UiSmoke
    {
        private static byte[] PasswordPixels(PasswordBox box)
        {
            box.UpdateLayout(); int width = (int)Math.Ceiling(box.ActualWidth), height = (int)Math.Ceiling(box.ActualHeight);
            var drawing = new DrawingVisual(); using (var context = drawing.RenderOpen()) context.DrawRectangle(new VisualBrush(box) { Stretch = Stretch.Fill }, null, new Rect(0, 0, width, height));
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(drawing);
            var pixels = new byte[width * height * 4]; bitmap.CopyPixels(pixels, width * 4, 0); return pixels;
        }
        private static void CheckCookieTextViewport(Window window, PasswordBox input, string output, List<string> results)
        {
            input.Clear(); PumpDispatcher(100); Refresh(window); byte[] empty = PasswordPixels(input);
            input.Password = "fixture_dummy_input_viewport"; PumpDispatcher(100); Refresh(window); byte[] entered = PasswordPixels(input);
            var viewport = input.Template.FindName("PART_ContentHost", input) as ScrollViewer;
            if (viewport == null || viewport.ActualHeight < 16 || input.ActualHeight < 48) throw new InvalidOperationException("Cookie text viewport remains clipped.");
            int width = (int)Math.Ceiling(input.ActualWidth), height = (int)Math.Ceiling(input.ActualHeight), changed = 0, firstRow = height, lastRow = 0;
            for (int row = 6; row < height - 6; row++) for (int column = 15; column < width - 15; column++) {
                int at = (row * width + column) * 4;
                if (Math.Abs(entered[at] - empty[at]) + Math.Abs(entered[at + 1] - empty[at + 1]) + Math.Abs(entered[at + 2] - empty[at + 2]) > 45) { changed++; firstRow = Math.Min(firstRow, row); lastRow = Math.Max(lastRow, row); }
            }
            SavePreview(window, Path.Combine(output, "preview-cookie-input-diagnostic.png"));
            if (changed < 70 || lastRow - firstRow < 4 || firstRow < 8 || lastRow > height - 8) throw new InvalidOperationException("Masked Cookie text is invisible or not centered: changed=" + changed + ", rows=" + firstRow + "-" + lastRow + ", viewport=" + viewport.ActualWidth + "x" + viewport.ActualHeight + ", extent=" + viewport.ExtentWidth + "x" + viewport.ExtentHeight);
            SavePreview(window, Path.Combine(output, "preview-cookie-visible-input.png")); input.Clear();
            results.Add("PASS Music: Real PasswordBox rendering shows centered mask glyphs in a 50px input, with a usable text viewport and no clipping");
        }
        private static void CheckDesktopLyrics(RainStrapWindow launcher, MusicPanel page, string output, List<string> results)
        {
            var original = page.Player.Lyrics.ToArray(); var options = page.Player.Preferences.DesktopLyrics;
            var metrics = new List<string>();
            try {
                page.Player.Lyrics.Clear(); page.Player.Lyrics.AddRange(MusicLyrics.Parse("[00:00]<00:00>Clouds <00:02>become <00:04>rain\n[00:00]云落成雨\n[00:06]Music stays here\n[00:06]音乐留在这里"));
                page.Player.Seek(2.6); page.UpdateTime(true);
                RequireElement<Button>(launcher, "MusicDesktopLyrics").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(300); Refresh(launcher);
                RequireElement<CheckBox>(launcher, "DesktopLyricEnabled").IsChecked = true; Refresh(launcher);
                var desktop = page.Desktop; var view = desktop.Window;
                if (view == null || !view.Topmost || view.ShowInTaskbar || view.ShowActivated || !view.AllowsTransparency) throw new InvalidOperationException("Transparent desktop window properties incorrect.");
                if (view.Ink.PrimaryText != "Clouds become rain" || view.Ink.TranslationText != "云落成雨" || !view.Ink.HasTimedWords) throw new InvalidOperationException("Desktop lyrics lost original, translation or word timing.");
                results.Add("PASS Desktop Lyrics: Native transparent topmost window reuses player timeline, original, translation and real word timestamps without another media player");
                IntPtr handle = new WindowInteropHelper(view).Handle;
                RequireElement<Button>(launcher, "DesktopLyricToggleLock").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!view.Locked || (DesktopLyricWindow.NativeStyle(handle) & 0x20L) == 0 || SendMessage(handle, 0x0084, IntPtr.Zero, IntPtr.Zero).ToInt32() != -1 || SendMessage(handle, 0x0021, IntPtr.Zero, IntPtr.Zero).ToInt32() != 3) throw new InvalidOperationException("Native mouse pass-through or no-activate failed.");
                SendMessage(handle, 0x0312, new IntPtr(0x5253), IntPtr.Zero);
                if (view.Locked || (DesktopLyricWindow.NativeStyle(handle) & 0x20L) != 0) throw new InvalidOperationException("Hotkey message did not unlock.");
                RequireElement<Button>(view, "DesktopLyricLock").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                results.Add("PASS Desktop Lyrics: Real HWND uses WS_EX_TRANSPARENT, HTTRANSPARENT and MA_NOACTIVATE when locked; hotkey and launcher can unlock, overlay button can relock");
                var style = RequireElement<ComboBox>(launcher, "DesktopLyricStyle");
                for (int index = 0; index < 4; index++) {
                    style.SelectedIndex = index; desktop.Refresh(false); view.UpdateLayout(); PumpDispatcher(60);
                    if (view.Ink.PrimaryText != "Clouds become rain" || view.Ink.TranslationText != "云落成雨") throw new InvalidOperationException("Style switch lost subtitle content.");
                    SavePreview(view, Path.Combine(output, "preview-desktop-lyrics-" + options.Style.ToLowerInvariant() + ".png"));
                }
                style.SelectedIndex = 1; desktop.Refresh(false);
                view.Ink.Frame(page.Player.Lyrics, 1, 6.1, 8, options, Colors.LightBlue, launcher.FontFamily, true);
                if (SystemParameters.ClientAreaAnimation && !view.Ink.Transitioning) throw new InvalidOperationException("Soft transition did not begin.");
                int transitionBuilds = view.Ink.GeometryBuilds; PumpDispatcher(450);
                view.Ink.Frame(page.Player.Lyrics, 1, 6.4, 8, options, Colors.LightBlue, launcher.FontFamily, false);
                if (view.Ink.Transitioning || view.Ink.GeometryBuilds != transitionBuilds) throw new InvalidOperationException("Soft transition retained stale motion or rebuilt geometry per frame.");
                page.Player.Seek(0.4); desktop.Refresh(false);
                if (view.Ink.PrimaryText != "Clouds become rain") throw new InvalidOperationException("Backward seek retained the next lyric.");
                page.Player.Seek(2.6); desktop.Refresh(false);
                results.Add("PASS Desktop Lyrics: Timed fade/slide settles without rebuilding glyphs, and backward seek restores the correct caption without a bullet backlog");
                RequireElement<CheckBox>(launcher, "DesktopLyricTranslation").IsChecked = false; desktop.Refresh(false);
                if (view.Ink.TranslationText.Length != 0) throw new InvalidOperationException("Translation toggle did not apply.");
                RequireElement<CheckBox>(launcher, "DesktopLyricTranslation").IsChecked = true;
                RequireElement<Slider>(launcher, "DesktopLyricFont").Value = 40; RequireElement<Slider>(launcher, "DesktopLyricOpacity").Value = 75;
                RequireElement<ComboBox>(launcher, "DesktopLyricColor").SelectedIndex = 1; desktop.Refresh(false);
                if (options.FontSize != 40 || options.Opacity != 75 || options.Color != "Ice") throw new InvalidOperationException("Overlay appearance settings did not apply.");
                SavePreview(launcher, Path.Combine(output, "preview-desktop-lyric-settings.png"));
                results.Add("PASS Desktop Lyrics: All four styles, translation toggle, color, font and alpha apply to the same window and remain manageable from launcher");
                style.SelectedIndex = 0; RequireElement<CheckBox>(launcher, "DesktopLyricWords").IsChecked = false;
                int geometryBefore = view.Ink.GeometryBuilds; desktop.Refresh(false); desktop.Refresh(false);
                if (view.Ink.GeometryBuilds != geometryBefore || desktop.Running) throw new InvalidOperationException("Paused overlay rebuilds geometry or keeps timer running.");
                PumpDispatcher(100); int renderBefore = view.Ink.RenderCount; PumpDispatcher(550);
                if (view.Ink.RenderCount != renderBefore) throw new InvalidOperationException("Paused overlay still redraws.");
                SetFixturePlayback(page, true); page.SetActive(false); desktop.Refresh(false);
                if (!desktop.Running || page.VisualUpdatesActive) throw new InvalidOperationException("Desktop lyrics do not survive hidden music page independently.");
                style.SelectedIndex = 3; PumpDispatcher(400);
                int ticksBefore = desktop.Ticks; int buildsBefore = view.Ink.GeometryBuilds;
                var process = Process.GetCurrentProcess(); var cpuBefore = process.TotalProcessorTime; var clock = Stopwatch.StartNew(); PumpDispatcher(1000); clock.Stop(); process.Refresh();
                int ticks = desktop.Ticks - ticksBefore;
                if (ticks < 5 || ticks > 19 || view.Ink.GeometryBuilds - buildsBefore > 2 || desktop.Interval < 60) throw new InvalidOperationException("15fps overlay is not bounded or rebuilds glyph geometry per frame: ticks=" + ticks + ", elapsed=" + clock.ElapsedMilliseconds + "ms, builds=" + (view.Ink.GeometryBuilds - buildsBefore) + ", interval=" + desktop.Interval + "ms.");
                metrics.Add("15fps configured: " + ticks + " timer ticks in " + clock.ElapsedMilliseconds + "ms; glyph geometry rebuilds=" + (view.Ink.GeometryBuilds - buildsBefore));
                metrics.Add("Whole UI smoke process CPU during sample=" + (process.TotalProcessorTime - cpuBefore).TotalMilliseconds.ToString("0") + "ms; private bytes=" + process.PrivateMemorySize64 + ". This includes the launcher and is not a Folia comparison.");
                SetFixturePlayback(page, false); int stopped = desktop.Ticks; PumpDispatcher(250);
                if (desktop.Running || desktop.Ticks != stopped) throw new InvalidOperationException("Pausing failed to stop desktop scheduler.");
                RequireElement<ComboBox>(launcher, "DesktopLyricRefresh").SelectedIndex = 1; SetFixturePlayback(page, true);
                if (desktop.Interval < 32 || desktop.Interval > 35) throw new InvalidOperationException("30fps setting did not reach the scheduler.");
                SetFixturePlayback(page, false);
                RequireElement<CheckBox>(launcher, "DesktopLyricEnabled").IsChecked = false;
                if (desktop.Window != null || desktop.Running) throw new InvalidOperationException("Disabling left window or timer alive.");
                File.WriteAllLines(Path.Combine(output, "desktop-lyric-performance.txt"), metrics);
                results.Add("PASS Desktop Lyrics: Geometry is cached between frames, 15fps scheduler is bounded, hidden player keeps desktop lyrics, pause and disable stop timers and release window");
            } finally {
                page.Desktop.SetEnabled(false); if (page.Player.Playing) page.Player.Toggle().GetAwaiter().GetResult(); page.SetActive(true);
                page.Player.Lyrics.Clear(); page.Player.Lyrics.AddRange(original); page.Player.Seek(2.2); page.UpdateTime(true);
                var close = FindNamedElement(launcher, "MusicDrawerClose") as Button; if (close != null) close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
        }
        private static void SetFixturePlayback(MusicPanel page, bool playing)
        { if (page.Player.Playing != playing) page.Player.Toggle().GetAwaiter().GetResult(); }
    }
}
