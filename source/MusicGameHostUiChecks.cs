using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.CSharp;
using System.CodeDom.Compiler;

namespace RainStrap
{
    internal static partial class UiSmoke
    {
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out GameTestRect rectangle);
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(GameTestPoint point);
        [DllImport("user32.dll")] private static extern IntPtr SetFocus(IntPtr window);
        [DllImport("user32.dll", EntryPoint = "PostMessageW", CharSet = CharSet.Unicode)] private static extern bool PostMessage(IntPtr window, int message, IntPtr first, IntPtr second);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GameWindowStyle(IntPtr window, int index);
        [StructLayout(LayoutKind.Sequential)] private struct GameTestRect { internal int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct GameTestPoint { internal int X, Y; internal GameTestPoint(int x, int y) { X = x; Y = y; } }
        private static void CheckMusicGameHost(RainStrapWindow launcher, MusicPanel page, string output, List<string> results)
        {
            string fixture = Path.Combine(output, "game-window-fixture.exe"), marker = Path.Combine(output, "game-window-handle.txt");
            string code = @"using System; using System.IO; using System.Windows.Forms; using System.Runtime.InteropServices;
public static class Fixture { [DllImport(""user32.dll"")] static extern bool SetProcessDPIAware();
[STAThread] public static void Main(string[] args) { SetProcessDPIAware(); using(var form = new Form { Text = ""Rain Strap game window test fixture"", BackColor = System.Drawing.Color.FromArgb(43,126,98), ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Left = -25000, Top = -25000, Width = 1200, Height = 900 }) { form.Shown += delegate { File.WriteAllText(args[0], form.Handle.ToInt64().ToString()); }; Application.Run(form); } } }";
            using (var compiler = new CSharpCodeProvider()) {
                var options = new CompilerParameters(new[] { "System.dll", "System.Drawing.dll", "System.Windows.Forms.dll" }, fixture) { GenerateExecutable = true, CompilerOptions = "/target:winexe" };
                var compiled = compiler.CompileAssemblyFromSource(options, code); if (compiled.Errors.HasErrors) throw new InvalidOperationException("Could not compile isolated game window fixture.");
            }
            if (File.Exists(marker)) File.Delete(marker);
            var info = new ProcessStartInfo(fixture, WindowsArguments.QuoteArgument(marker)) { UseShellExecute = false, CreateNoWindow = true };
            Process target = Process.Start(info); var player = page.Player; var media = player.Media; IntPtr window = IntPtr.Zero;
            try {
                for (int index = 0; index < 100 && !File.Exists(marker); index++) PumpDispatcher(50);
                if (!File.Exists(marker)) throw new InvalidOperationException("Isolated game window did not start.");
                window = new IntPtr(Int64.Parse(File.ReadAllText(marker))); FocusGameFixture(window);
                launcher.ShowMusicInGameForVerification(window); PumpDispatcher(260); var host = launcher.MusicGameHost;
                uint process; MusicGameHost.GetWindowThreadProcessId(window, out process);
                if (host == null || MusicGameHost.GetParent(host.Handle) != window || process == (uint)Process.GetCurrentProcess().Id || !host.EffectiveVisible || Window.GetWindow(page) != null || page.GameWindowHandle != window || !Object.ReferenceEquals(page.Player, player) || player.Media != media) throw new InvalidOperationException("Cross-process child player did not attach or duplicated audio. host=" + (host != null) + ", visible=" + (host != null && host.EffectiveVisible) + ", foreground=" + MusicHotkeyController.GetForegroundWindow() + ", target=" + window);
                if (RequireElement<Button>(host.Root, "MusicBack").Visibility != Visibility.Collapsed || !RequireElement<Button>(host.Root, "MusicGameHide").IsVisible) throw new InvalidOperationException("Game host navigation is incorrect.");
                results.Add("PASS Game Music: Real cross-process HWND child attaches to game fixture, shares the audio engine and has only the player close button");
                RequireElement<Button>(host.Root, "MusicLibrary").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(250); host.Root.UpdateLayout();
                var query = RequireElement<TextBox>(host.Root, "MusicSearchInput"); query.Text = ""; SetFocus(host.Handle); query.Focus();
                PostMessage(host.Handle, 0x0102, new IntPtr('雨'), IntPtr.Zero); PostMessage(host.Handle, 0x0102, new IntPtr('音'), IntPtr.Zero); PumpDispatcher(100);
                if (query.Text != "雨音" || query.GetRectFromCharacterIndex(0).Height < 12) throw new InvalidOperationException("Native child music input does not receive Unicode keyboard characters: text=" + query.Text + ", focus=" + query.IsKeyboardFocused);
                RequireElement<Button>(host.Root, "MusicDrawerClose").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(180);
                results.Add("PASS Game Music: Real HWND character messages reach the embedded Chinese search input without clipping or game hooks");
                GameTestRect before, after; GetWindowRect(host.Handle, out before);
                SetWindowPos(window, IntPtr.Zero, -24900, -24920, 0, 0, 0x0010 | 0x0001 | 0x0004); GetWindowRect(host.Handle, out after);
                if (after.Left - before.Left != 100 || after.Top - before.Top != 80) throw new InvalidOperationException("Child does not follow native parent move synchronously.");
                results.Add("PASS Game Music: Moving parent moves child synchronously through Windows without timers or queued position animations");
                CheckGameMusicCompositor(host, window, page, output, results);
                SetWindowPos(window, IntPtr.Zero, 0, 0, 600, 440, 0x0010 | 0x0004); PumpDispatcher(120); host.Refresh();
                GetWindowRect(host.Handle, out after); MusicGameHost.NativeRect client; MusicGameHost.GetClientRect(window, out client);
                if (after.Right - after.Left < 880 || host.Bounds.Width <= client.Right || host.Bounds.Height <= client.Bottom) throw new InvalidOperationException("Shrinking game resized player instead of clipping.");
                IntPtr inside = WindowFromPoint(new GameTestPoint(after.Left + 200, after.Top + 200));
                IntPtr outside = WindowFromPoint(new GameTestPoint(after.Left + (int)host.Bounds.Width - 30, after.Top + 200));
                if (inside != host.Handle || outside == host.Handle) throw new InvalidOperationException("Native clipping does not match the game client area.");
                SaveGameMusicPreview(host, Path.Combine(output, "preview-music-game.png"));
                results.Add("PASS Game Music: A smaller real game window clips overflowing player pixels and hit targets at the native client boundary");
                ShowWindow(window, 6); PumpDispatcher(160); host.Refresh();
                if (host.EffectiveVisible || MusicGameHost.IsWindowVisible(host.Handle) || page.VisualUpdatesActive || player.Media != media) throw new InvalidOperationException("Game minimize did not hide child or preserve audio.");
                ShowWindow(window, 9); FocusGameFixture(window); host.Refresh();
                if (!host.EffectiveVisible || !MusicGameHost.IsWindowVisible(host.Handle)) throw new InvalidOperationException("Restoring game failed to restore player: foreground=" + MusicHotkeyController.GetForegroundWindow() + ", game=" + window + ", visible=" + MusicGameHost.IsWindowVisible(window) + ", effective=" + host.EffectiveVisible + ", child=" + MusicGameHost.IsWindowVisible(host.Handle));
                ShowWindow(window, 0); PumpDispatcher(120); host.Refresh();
                if (host.EffectiveVisible || MusicGameHost.IsWindowVisible(host.Handle) || page.VisualUpdatesActive) throw new InvalidOperationException("Game hide did not hide player visuals.");
                ShowWindow(window, 5); FocusGameFixture(window); host.Refresh();
                if (!host.EffectiveVisible) throw new InvalidOperationException("Hidden game restore lost player.");
                results.Add("PASS Game Music: Minimize, hide and restore follow game visibility, pause hidden visuals and preserve the same native audio engine");
                MusicHotkeyController.SetForegroundWindow(new WindowInteropHelper(launcher).Handle); PumpDispatcher(160); host.Refresh();
                if (host.EffectiveVisible || MusicGameHost.IsWindowVisible(host.Handle)) throw new InvalidOperationException("Child remains shown while another application is foreground.");
                FocusGameFixture(window); host.Refresh();
                if (!host.EffectiveVisible) throw new InvalidOperationException("Returning to game does not restore its player.");
                results.Add("PASS Game Music: Switching away hides the bound child; returning restores it without putting a player over other applications");
                host.MoveTo(12, 18); GetWindowRect(host.Handle, out before); if (host.Bounds.Left != 12 || host.Bounds.Top != 18) throw new InvalidOperationException("Game player drag position was not applied.");
                var handle = host.Handle; RequireElement<Button>(host.Root, "MusicGameHide").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(120);
                if (launcher.MusicGameHost != null || MusicGameHost.IsWindow(handle) || page.GameWindowHandle != IntPtr.Zero || page.Parent != launcher.Content || player.Media != media) throw new InvalidOperationException("Closing game player left child resources or stopped playback.");
                results.Add("PASS Game Music: Drag uses native child coordinates; close destroys the child, releases hooks and returns the original player to launcher");
                launcher.ShowMusicInGameForVerification(window); PumpDispatcher(160); host = launcher.MusicGameHost; if (host == null) throw new InvalidOperationException("Game player failed to reopen.");
                SendMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero); PumpDispatcher(220);
                if (launcher.MusicGameHost != null || page.Parent != launcher.Content || player.Media != media) throw new InvalidOperationException("Game exit leaves an orphan child or loses the player.");
                results.Add("PASS Game Music: Game process exit removes child and hooks without closing launcher, losing queue or replacing audio");
            }
            finally { launcher.HideMusicOverlay(); if (window != IntPtr.Zero && MusicGameHost.IsWindow(window)) SendMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero); target.WaitForExit(3000); target.Dispose(); }
        }
        private static void FocusGameFixture(IntPtr window)
        {
            for (int index = 0; index < 12; index++) { MusicHotkeyController.SetForegroundWindow(window); PumpDispatcher(80); if (MusicGameHost.GetAncestor(MusicHotkeyController.GetForegroundWindow(), 2) == window) return; }
        }
        private static void CheckGameMusicCompositor(MusicGameHost host, IntPtr window, MusicPanel page, string output, List<string> results)
        {
            if ((GameWindowStyle(host.Handle, -20) & 0x80000) == 0) throw new InvalidOperationException("Child player does not use WS_EX_LAYERED; rounded transparency would paint black.");
            SetWindowPos(window, IntPtr.Zero, 0, 0, 1100, 900, 0x0010 | 0x0004); host.MoveTo(24, 24); FocusGameFixture(window); PumpDispatcher(220); host.Refresh();
            GameTestRect bounds; GetWindowRect(host.Handle, out bounds);
            using (var bitmap = new System.Drawing.Bitmap(bounds.Right - bounds.Left, bounds.Bottom - bounds.Top)) {
                using (var graphics = System.Drawing.Graphics.FromImage(bitmap)) graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bitmap.Size);
                bitmap.Save(Path.Combine(output, "preview-music-game-composited.png"), System.Drawing.Imaging.ImageFormat.Png);
                foreach (var point in new[] { new System.Drawing.Point(1, 1), new System.Drawing.Point(bitmap.Width - 2, 1), new System.Drawing.Point(1, bitmap.Height - 2), new System.Drawing.Point(bitmap.Width - 2, bitmap.Height - 2) }) {
                    var color = bitmap.GetPixel(point.X, point.Y);
                    if (Math.Abs(color.R - 43) + Math.Abs(color.G - 126) + Math.Abs(color.B - 98) > 9) throw new InvalidOperationException("Actual game player corner does not reveal parent background: " + point + "=" + color);
                }
            }
            results.Add("PASS Game Music: Native layered child compositing reveals real parent pixels at all four rounded corners without a black rectangle");
            var media = page.Player.Media; var origin = new Point(200, 200);
            host.BeginDragAt(origin);
            if (!host.Dragging || !host.HasDragPreview || page.Visibility != Visibility.Hidden || page.VisualUpdatesActive || page.Player.Media != media) throw new InvalidOperationException("Dragging must use one static snapshot and suspend live visuals without replacing audio.");
            int startX = (int)host.Bounds.Left, startY = (int)host.Bounds.Top; var frameTimes = new List<double>();
            for (int index = 1; index <= 60; index++) {
                var timer = Stopwatch.StartNew(); host.ApplyDragAt(new Point(origin.X + index * 2, origin.Y + index)); timer.Stop(); frameTimes.Add(timer.Elapsed.TotalMilliseconds);
            }
            host.FinishDrag(); GetWindowRect(host.Handle, out bounds); Rect settled = host.Bounds; PumpDispatcher(180);
            if (host.Dragging || host.HasDragPreview || page.Visibility != Visibility.Visible || host.Bounds != settled || settled.Left != startX + 120 || settled.Top != startY + 60 || page.Player.Media != media) throw new InvalidOperationException("Drag release leaves pending movement, snapshot or hidden live player.");
            frameTimes.Sort();
            File.WriteAllLines(Path.Combine(output, "game-music-drag-performance.txt"), new[] { "Native move samples: " + host.LastDragMoves, "Total native move milliseconds: " + host.LastDragMoveMilliseconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture), "Median move milliseconds: " + frameTimes[frameTimes.Count / 2].ToString("F3", System.Globalization.CultureInfo.InvariantCulture), "Maximum move milliseconds: " + frameTimes[frameTimes.Count - 1].ToString("F3", System.Globalization.CultureInfo.InvariantCulture), "Drag preview released: " + !host.HasDragPreview, "No movement after release: " + (host.Bounds == settled) });
            results.Add("PASS Game Music: Drag caches a static visual, pauses animation work, applies native moves and releases capture/preview with no movement after release");
        }
        private static void SaveGameMusicPreview(MusicGameHost host, string path)
        {
            host.Root.UpdateLayout(); var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(960, 720, 96, 96, PixelFormats.Pbgra32); bitmap.Render(host.Root);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap)); using (var stream = File.Create(path)) encoder.Save(stream);
        }
    }
}
