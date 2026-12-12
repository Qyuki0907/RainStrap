using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Input;

namespace RainStrap
{
    internal static class MusicLibraryChecks
    {
        private static void Check(bool ok, string message, List<string> results) { if (!ok) throw new InvalidOperationException(message); results.Add("PASS Music Library: " + message); }
        internal static void Run(string fixture, List<string> results)
        {
            string folder = Path.Combine(fixture, "music-library"); Directory.CreateDirectory(folder);
            var prefs = new MusicPreferences(); var song = new MusicTrack { Provider = "Netease", Id = "186016", Title = "Fixture Rain", Artist = "Cloud" };
            prefs.Queue.Add(song); var playlist = MusicLibrary.Create(prefs, "夜雨");
            Check(MusicLibrary.Add(prefs, playlist, new[] { song, song }) == 1 && MusicLibrary.Add(prefs, playlist, new[] { song }) == 0, "Playlist additions deduplicate platform IDs", results);
            playlist.Tracks[0].Title = "Playlist copy";
            Check(song.Title == "Fixture Rain", "Playlist metadata is independent of queue entries", results);
            prefs.LastTrackKey = song.Key; prefs.LastPosition = 47.5; prefs.LastDuration = 180; prefs.OverlayShortcut.KeyName = "F8"; prefs.OverlayShortcut.Modifiers = 2;
            prefs.DesktopLyrics.Color = "Custom"; prefs.DesktopLyrics.CustomColor = "#A1B2C3";
            MusicStore.Save(prefs, folder); var loaded = MusicStore.Load(folder);
            Check(loaded.Playlists.Count == 2 && loaded.Playlists[1].Name == "夜雨" && loaded.Playlists[1].Tracks.Count == 1 && loaded.ActivePlaylistId == playlist.Id, "Named playlists, independent track metadata and active playlist survive restart", results);
            using (var player = new MusicPlayer(loaded)) {
                Check(player.Index == 0 && player.Current.Id == song.Id && Math.Abs(player.Position - 47.5) < .01 && player.Duration == 180 && !player.Playing && player.Media == null, "Remembered selection and timeline restore without autoplay or network request", results);
                player.Seek(62); player.CaptureMemory(); MusicStore.Save(loaded, folder);
                Check(MusicStore.Load(folder).LastPosition == 62, "Seeking before playback updates the pending resume position", results);
                loaded.RememberPlayback = false; player.CaptureMemory();
                Check(loaded.LastTrackKey == "" && loaded.LastPosition == 0, "Disabling playback memory clears session memory and keeps playlists", results);
            }
            Check(loaded.OverlayShortcut.KeyName == "F8" && loaded.OverlayShortcut.Modifiers == 2 && loaded.OverlayShortcut.Caption == "Ctrl + F8", "Custom shortcut and modifier survive JSON persistence", results);
            Check(loaded.DesktopLyrics.Color == "Custom" && loaded.DesktopLyrics.CustomColor == "#A1B2C3" && new DesktopLyricOptions().Color == "White", "Custom lyric color persists with white default", results);
            bool duplicate = false; try { MusicLibrary.Create(prefs, " 夜雨 "); } catch (ArgumentException) { duplicate = true; }
            Check(duplicate, "Duplicate or whitespace-equivalent playlist names rejected", results);
            MusicLibrary.Rename(prefs, playlist, "雨后"); prefs.Queue.Clear();
            Check(playlist.Name == "雨后" && playlist.Tracks.Count == 1, "Renaming and clearing queue do not remove saved playlist songs", results);
            bool invalid = false; try { new MusicOverlayShortcut { KeyName = "LeftCtrl" }.Validate(); } catch (InvalidDataException) { invalid = true; }
            Check(invalid && MusicOverlayShortcut.Accepts(Key.Insert) && MusicOverlayShortcut.Accepts(Key.F8) && !MusicOverlayShortcut.Accepts(Key.Escape), "Shortcut capture accepts regular keys and rejects modifier-only or escape bindings", results);
            Check(MusicHotkeyController.RobloxProcess("RobloxPlayerBeta") && !MusicHotkeyController.RobloxProcess("notepad") && !MusicHotkeyController.RobloxProcess("RobloxPlayerBetaFake"), "Hotkey game scope matches the actual Roblox player names", results);
            File.WriteAllText(Path.Combine(folder, "music.json"), "{\"Queue\":[],\"DesktopLyrics\":{\"Color\":\"Peach\"}}");
            var old = MusicStore.Load(folder);
            Check(old.Playlists.Count == 1 && old.OverlayShortcut.KeyName == "Insert" && old.DesktopLyrics.Color == "White", "Legacy settings receive playlists, Insert and the revised white default", results);
            old.DesktopLyrics.Color = "Peach"; MusicStore.Save(old, folder);
            Check(MusicStore.Load(folder).DesktopLyrics.Color == "Peach", "Explicitly selected peach stays selected after the one-time default migration", results);
            old.LastPosition = Double.NaN; bool bounded = false; try { old.Validate(); } catch (InvalidDataException) { bounded = true; }
            Check(bounded, "Non-finite session positions rejected before saving", results);
        }
    }
}
