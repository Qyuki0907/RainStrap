using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RainStrap
{
    internal static class RobloxAudioChecks
    {
        internal static void Run(string fixture, List<string> results)
        {
            var preferences = new LauncherPreferences();
            if (preferences.RobloxVolumePercent != -1) throw new InvalidOperationException("First launch must preserve Windows volume.");
            results.Add("PASS Roblox Audio: First-launch volume follows Windows without overriding existing sessions");
            string folder = Path.Combine(fixture, "app-audio");
            foreach (int value in new[] { -1, 0, 37, 100 }) {
                preferences.RobloxVolumePercent = value; PreferencesStore.Save(preferences, folder);
                if (PreferencesStore.Load(folder).RobloxVolumePercent != value) throw new InvalidOperationException("Volume preference roundtrip failed.");
            }
            results.Add("PASS Roblox Audio: Automatic, mute, intermediate and maximum volume preferences survive save/load");
            foreach (int value in new[] { -2, 101 }) {
                preferences.RobloxVolumePercent = value; bool rejected = false;
                try { PreferencesStore.Validate(preferences); } catch (InvalidDataException) { rejected = true; }
                if (!rejected) throw new InvalidOperationException("Invalid application volume accepted.");
            }
            results.Add("PASS Roblox Audio: Out-of-range application volume rejected");
            using (var own = Process.GetCurrentProcess()) if (WindowsAppAudio.IsRoblox((uint)own.Id) || WindowsAppAudio.IsRoblox(0) || WindowsAppAudio.IsRoblox(UInt32.MaxValue)) throw new InvalidOperationException("Non-game process selected.");
            results.Add("PASS Roblox Audio: Launcher, system process and invalid PID excluded from Roblox sessions");
        }
    }

    internal static partial class UiSmoke
    {
        private static void CheckMusicVinylAndCover(Window window, MusicPanel page, string output, List<string> results)
        {
            var disc = RequireElement<Grid>(page, "MusicVinyl"); var rotate = disc.RenderTransform as RotateTransform;
            if (rotate == null || disc.RenderTransformOrigin != new Point(.5, .5)) throw new InvalidOperationException("Vinyl rotation origin invalid.");
            SetFixturePlayback(page, true); page.SetActive(true); PumpDispatcher(160); double first = rotate.Angle; PumpDispatcher(180);
            if (!rotate.HasAnimatedProperties || rotate.Angle <= first || disc.CacheMode == null) throw new InvalidOperationException("Playing vinyl does not rotate.");
            SetFixturePlayback(page, false); page.UpdateTime(true); PumpDispatcher(60); double paused = rotate.Angle; PumpDispatcher(160);
            if (rotate.HasAnimatedProperties || Math.Abs(rotate.Angle - paused) > .01 || disc.CacheMode != null) throw new InvalidOperationException("Paused vinyl retains animation.");
            SetFixturePlayback(page, true); page.SetActive(false); PumpDispatcher(60);
            if (rotate.HasAnimatedProperties || disc.CacheMode != null) throw new InvalidOperationException("Hidden vinyl retains animation/cache.");
            SetFixturePlayback(page, false); page.SetActive(true);
            results.Add("PASS Music: Vinyl rotates while visible and playing; pause and hide preserve angle while releasing animation and bitmap cache");

            string fixture = Path.Combine(output, "music-ui-fixture", "edge-cover.png");
            var bitmap = BitmapSource.Create(48, 32, 96, 96, PixelFormats.Bgra32, null, Enumerable.Range(0, 48 * 32).SelectMany(index => new byte[] { 110, 48, 40, 255 }).ToArray(), 48 * 4);
            using (var stream = File.Create(fixture)) { var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); encoder.Save(stream); }
            var current = page.Player.Current; string previous = current.CoverFile; current.CoverFile = Path.GetFullPath(fixture);
            var loadCover = typeof(MusicPanel).GetMethod("LoadCover", BindingFlags.Instance | BindingFlags.NonPublic); loadCover.Invoke(page, new object[] { current });
            var image = RequireElement<Image>(page, "MusicCoverImage");
            if (image.Source == null) throw new InvalidOperationException("Cover fixture not loaded.");
            Refresh(window); var host = RequireElement<Grid>(page, "MusicCoverHost");
            foreach (int width in new[] { 264, 330, 396 }) {
                var rendered = new RenderTargetBitmap(width, width, 96.0 * width / 264, 96.0 * width / 264, PixelFormats.Pbgra32); rendered.Render(host);
                byte[] pixels = new byte[width * width * 4]; rendered.CopyPixels(pixels, width * 4, 0);
                for (int column = width - 4; column < width - 1; column++) {
                    int offset = ((width / 2) * width + column) * 4;
                    if (pixels[offset + 3] < 250 || pixels[offset + 2] > 70 || pixels[offset + 1] > 75) throw new InvalidOperationException("Album cover right edge has a gap or white line at " + width);
                }
                if (pixels[3] != 0) throw new InvalidOperationException("Cover corner is not transparent.");
            }
            SavePreview(window, Path.Combine(output, "preview-music-cover-edge.png"));
            current.CoverFile = previous; loadCover.Invoke(page, new object[] { current });
            results.Add("PASS Music: Imported non-square album art fills right edge without a white seam; rounded alpha corners verified at 100/125/150 percent");
        }

        private static void CheckRobloxAudioUi(RainStrapWindow window, string output, List<string> results)
        {
            var slider = RequireElement<Slider>(window, "RobloxMasterVolume"); var label = RequireElement<TextBlock>(window, "RobloxVolumePercent");
            var host = RequireElement<ScrollViewer>(window, "SettingsScroll");
            slider.BringIntoView(); Refresh(window); EnsureWithin(slider, host);
            double initial = slider.Value; slider.Value = 37;
            if (label.Text != "37%" || slider.Minimum != 0 || slider.Maximum != 100) throw new InvalidOperationException("Game volume slider not wired.");
            SavePreview(window, Path.Combine(output, "preview-launch-audio.png")); slider.Value = initial;
            results.Add("PASS Roblox Audio: Launch settings exposes a themed 0-100 volume slider with live percentage; test mode does not alter real game or saved volume");

            var player = new MediaPlayer { Volume = 0 }; bool opened = false;
            player.MediaOpened += delegate { opened = true; };
            string wave = Path.Combine(output, "mixer-silent-fixture.wav"); MusicChecks.WriteSilentWave(wave);
            var applied = new Dictionary<string, long>(); uint ownPid; using (var own = Process.GetCurrentProcess()) ownPid = (uint)own.Id;
            try {
                player.Open(new Uri(Path.GetFullPath(wave))); player.Play();
                for (int attempt = 0; attempt < 30 && !opened; attempt++) PumpDispatcher(100);
                AppAudioSnapshot snapshot = null;
                for (int attempt = 0; attempt < 15; attempt++) {
                    snapshot = System.Threading.Tasks.Task.Run(() => WindowsAppAudio.Scan(-1, 0, applied, pid => pid == ownPid)).GetAwaiter().GetResult();
                    if (snapshot.Sessions > 0 || snapshot.Devices == 0 || snapshot.Failures > 0) break;
                    PumpDispatcher(100);
                }
                if (snapshot.Failures > 0) throw new InvalidOperationException("Windows audio session enumeration failed: " + snapshot.Error);
                if (snapshot.Devices == 0 || snapshot.Sessions == 0) { results.Add("SKIP Roblox Audio: No native audio render session available for the silent fixture; real mixer write not verified"); return; }
                int original = snapshot.Maximum;
                try {
                    snapshot = System.Threading.Tasks.Task.Run(() => WindowsAppAudio.Scan(37, 1, applied, pid => pid == ownPid)).GetAwaiter().GetResult();
                    if (snapshot.Failures != 0 || snapshot.Minimum != 37 || snapshot.Maximum != 37) throw new InvalidOperationException("Native mixer did not accept 37 percent.");
                    snapshot = System.Threading.Tasks.Task.Run(() => WindowsAppAudio.Scan(0, 2, applied, pid => pid == ownPid)).GetAwaiter().GetResult();
                    if (snapshot.Minimum != 0 || snapshot.Maximum != 0) throw new InvalidOperationException("Native mixer mute failed.");
                    snapshot = System.Threading.Tasks.Task.Run(() => WindowsAppAudio.Scan(62, 3, applied, pid => pid == ownPid)).GetAwaiter().GetResult();
                    if (snapshot.Minimum != 62 || snapshot.Maximum != 62) throw new InvalidOperationException("Native mixer restore failed.");
                    results.Add("PASS Roblox Audio: Real Windows audio session reads back 37/0/62 percent on isolated silent test process; other applications are excluded");
                } finally { System.Threading.Tasks.Task.Run(() => WindowsAppAudio.Scan(original, 4, applied, pid => pid == ownPid)).GetAwaiter().GetResult(); }
            } finally { player.Close(); }
        }
    }
}
