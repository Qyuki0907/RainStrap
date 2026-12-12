using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Web.Script.Serialization;

namespace RainStrap
{
    internal static class DesktopLyricChecks
    {
        private static void Check(bool value, string description, List<string> results) { if (!value) throw new InvalidOperationException(description); results.Add("PASS Desktop Lyrics: " + description); }
        private static bool Rejected(Action action) { try { action(); return false; } catch (InvalidDataException) { return true; } }
        internal static void Run(string fixture, List<string> results)
        {
            var defaults = new DesktopLyricOptions();
            Check(!defaults.Enabled && defaults.Style == "Subtitle" && defaults.FramesPerSecond == 15 && defaults.Translation, "Overlay is opt-in with two-line subtitles and 15fps energy-saving default", results);
            foreach (string style in new[] { "Subtitle", "Float", "Carousel", "Danmaku" }) { defaults.Style = style; defaults.Validate(); }
            Check(true, "All four native rendering styles accepted", results);
            defaults.FontSize = Double.NaN; Check(Rejected(defaults.Validate), "Non-finite font size rejected", results); defaults.FontSize = 32;
            defaults.FramesPerSecond = 240; Check(Rejected(defaults.Validate), "Unbounded refresh rates rejected", results); defaults.FramesPerSecond = 15;
            defaults.Left = Double.PositiveInfinity; Check(Rejected(defaults.Validate), "Invalid stored position rejected", results); defaults.Left = 0;
            var line = new LyricLine { Text = "Clouds become rain\n云落成雨\nClouds become rain" };
            Check(DesktopLyricText.Primary(line) == "Clouds become rain" && DesktopLyricText.Secondary(line) == "云落成雨", "Original and translation remain separate, without duplicate original as translation", results);
            Check(DesktopLyricText.Secondary(new LyricLine { Text = "Rain\nRain" }) == "" && DesktopLyricText.Primary(new LyricLine { Text = new string('x', 5000) }).Length == 600, "Missing translation stays empty and oversized display text is bounded", results);
            var screens = new[] { new Rect(-1920, 0, 1920, 1080), new Rect(0, 0, 1920, 1080) };
            var left = DesktopLyricWindow.Clamp(new Rect(-1800, 200, 760, 270), screens);
            Check(left.Left == -1800 && left.Top == 200, "Valid negative-coordinate monitor placement is preserved", results);
            var outside = DesktopLyricWindow.Clamp(new Rect(50000, 50000, 760, 270), screens);
            Check(outside.Right <= 1920 && outside.Bottom <= 1080 && outside.Left >= 0, "Disconnected monitor placement returns to visible desktop", results);
            long baseStyle = 0x80000L, locked = DesktopLyricWindow.LockStyle(baseStyle, true), unlocked = DesktopLyricWindow.LockStyle(locked, false);
            Check((locked & 0x20L) != 0 && (unlocked & 0x20L) == 0 && (unlocked & 0x08000000L) != 0 && (unlocked & baseStyle) != 0, "Click-through toggles only its flag and keeps no-activate/layered styles", results);
            string folder = Path.Combine(fixture, "desktop-lyric-preferences"); Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "music.json"), "{\"Volume\":20,\"Mode\":\"顺序\",\"LyricOffset\":0,\"Queue\":[]}");
            var old = MusicStore.Load(folder); Check(old.DesktopLyrics != null && !old.DesktopLyrics.Enabled, "Legacy music settings acquire safe defaults without enabling overlay", results);
            old.DesktopLyrics.Style = "Carousel"; old.DesktopLyrics.Locked = true; old.DesktopLyrics.Left = -1300; old.DesktopLyrics.HasPosition = true;
            MusicStore.Save(old, folder); var loaded = MusicStore.Load(folder);
            Check(loaded.DesktopLyrics.Style == "Carousel" && loaded.DesktopLyrics.Locked && loaded.DesktopLyrics.Left == -1300 && loaded.Volume == 20, "Style, lock and monitor position persist without changing music preferences", results);
            var json = new JavaScriptSerializer(); var nullValue = json.Deserialize<MusicPreferences>("{\"DesktopLyrics\":null}"); nullValue.Validate();
            Check(nullValue.DesktopLyrics != null, "Explicit null legacy display options migrate safely", results);
        }
    }
}
