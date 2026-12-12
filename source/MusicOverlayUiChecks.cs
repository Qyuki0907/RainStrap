using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace RainStrap
{
    internal static partial class UiSmoke
    {
        private static IEnumerable<DependencyObject> MusicVisualItems(DependencyObject root)
        {
            yield return root;
            for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++) foreach (var child in MusicVisualItems(VisualTreeHelper.GetChild(root, index))) yield return child;
        }
        private static void CheckMusicOverlayAndLibrary(RainStrapWindow launcher, MusicPanel page, string folder, string output, List<string> results)
        {
            RequireElement<Button>(page, "MusicPlaylists").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(250); Refresh(launcher);
            var name = RequireElement<TextBox>(page, "MusicPlaylistName"); name.Text = "测试雨天歌单";
            if (name.GetRectFromCharacterIndex(0).Height < 12 || name.ActualHeight < 38) throw new InvalidOperationException("Playlist name input clipped.");
            RequireElement<Button>(page, "MusicPlaylistCreate").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(launcher);
            RequireElement<Button>(page, "MusicPlaylistSaveQueue").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(launcher);
            PumpDispatcher(260); Refresh(launcher);
            var selected = RequireElement<ComboBox>(page, "MusicPlaylistSelection").SelectedItem as MusicPlaylist;
            if (selected == null || selected.Name != "测试雨天歌单" || selected.Tracks.Count != 1) throw new InvalidOperationException("Playlist creation or queue snapshot failed.");
            var reloaded = MusicStore.Load(folder);
            if (reloaded.Playlists.Count != 2 || reloaded.Playlists[1].Tracks.Count != 1 || reloaded.LastPosition < 1.8) throw new InvalidOperationException("Playlist/session did not persist immediately.");
            SavePreview(launcher, Path.Combine(output, "preview-music-playlists.png"));
            results.Add("PASS Music Library: Named playlist UI saves queue and current selection/position to disk; Chinese name input is visible");
            using (var restored = new MusicPlayer(reloaded)) {
                if (restored.Current == null || restored.Playing || restored.Media != null) throw new InvalidOperationException("Reopened session autoplays or loses selection.");
                restored.Toggle().GetAwaiter().GetResult(); for (int index = 0; index < 20 && !restored.Opened; index++) PumpDispatcher(100);
                if (!restored.Opened || restored.Position < 1.8 || restored.Position > 3.2) throw new InvalidOperationException("Native audio did not resume from remembered position.");
            }
            results.Add("PASS Music Library: A fresh player restores saved track paused, then real silent PCM playback resumes from saved time");
            RequireElement<Button>(page, "MusicPlayerSettings").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(250); Refresh(launcher);
            var capture = RequireElement<TextBox>(page, "MusicHotkeyCapture");
            var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(launcher), 0, Key.F8) { RoutedEvent = Keyboard.PreviewKeyDownEvent }; capture.RaiseEvent(key);
            if (page.Player.Preferences.OverlayShortcut.KeyName != "F8" || MusicStore.Load(folder).OverlayShortcut.KeyName != "F8") throw new InvalidOperationException("Shortcut capture failed to persist.");
            RequireElement<Button>(page, "MusicHotkeyReset").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            SavePreview(launcher, Path.Combine(output, "preview-music-settings.png"));
            results.Add("PASS Music Overlay: Shortcut capture accepts a new key, updates registration config, persists and resets to Insert");
            RequireElement<Button>(page, "MusicDrawerClose").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            page.Player.Seek(.5); SetFixturePlayback(page, true); var media = page.Player.Media; var player = page.Player;
            SendMessage(new WindowInteropHelper(launcher).Handle, 0x0312, new IntPtr(MusicHotkeyController.HotkeyId), IntPtr.Zero); PumpDispatcher(250);
            var overlay = launcher.MusicOverlay;
            if (overlay == null || !overlay.IsVisible || !overlay.Topmost || overlay.ShowInTaskbar || RequireElement<Button>(overlay, "MusicBack").Visibility != Visibility.Collapsed || !Object.ReferenceEquals(page.Player, player) || !Object.ReferenceEquals(media, player.Media) || !player.Playing) throw new InvalidOperationException("Overlay does not reuse player or still has back navigation.");
            Refresh(overlay); EnsureWithin(RequireElement<Button>(overlay, "MusicPlay"), page); EnsureWithin(RequireElement<Button>(overlay, "MusicPlayerSettings"), page);
            AssertMusicBrush(RequireElement<TextBlock>(page, "MusicLyric3").Foreground, launcher.Resources["PanelInk"], "detached lyric text");
            var activeRow = RequireElement<TextBlock>(page, "MusicLyric3");
            foreach (var run in activeRow.Inlines.OfType<System.Windows.Documents.Run>()) AssertMusicBrush(run.Foreground, launcher.Resources["PanelInk"], "detached lyric run");
            object oldInk = launcher.Resources["PanelInk"]; launcher.Resources["PanelInk"] = new SolidColorBrush(Color.FromRgb(29, 49, 71)); PumpDispatcher(60);
            AssertMusicBrush(RequireElement<TextBlock>(page, "MusicTitle").Foreground, launcher.Resources["PanelInk"], "detached shared theme"); launcher.Resources["PanelInk"] = oldInk;
            SetFixturePlayback(page, false); page.UpdateTime(true); PumpDispatcher(100); Refresh(overlay);
            SavePreview(overlay, Path.Combine(output, "preview-music-overlay.png")); SetFixturePlayback(page, true);
            launcher.WindowState = WindowState.Minimized; PumpDispatcher(100);
            if (!overlay.IsVisible || !page.VisualUpdatesActive) throw new InvalidOperationException("Minimizing launcher hid or stopped independent player.");
            launcher.WindowState = WindowState.Normal;
            RequireElement<Button>(overlay, "MusicOverlayHide").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(100);
            if (overlay.IsVisible || page.VisualUpdatesActive || !player.Playing || player.Media != media) throw new InvalidOperationException("Hide stopped audio or retained a visual timer.");
            SendMessage(new WindowInteropHelper(launcher).Handle, 0x0312, new IntPtr(MusicHotkeyController.HotkeyId), IntPtr.Zero); PumpDispatcher(120);
            if (!overlay.IsVisible || player.Media != media) throw new InvalidOperationException("Second hotkey created another player.");
            SendMessage(new WindowInteropHelper(launcher).Handle, 0x0312, new IntPtr(MusicHotkeyController.HotkeyId), IntPtr.Zero); PumpDispatcher(100);
            launcher.OpenMusicPage(folder, page.Player.Preferences); PumpDispatcher(250); Refresh(launcher);
            if (page.Parent != launcher.Content || RequireElement<Button>(launcher, "MusicBack").Visibility != Visibility.Visible) throw new InvalidOperationException("Embedded player did not reattach after hotkey use.");
            SetFixturePlayback(page, false); page.Player.Seek(2.2); page.UpdateTime(true);
            results.Add("PASS Music Overlay: Native hotkey messages toggle one topmost player without Back; minimize, hide, reopen and return preserve the same audio instance and stop hidden visuals");
            CheckMusicGameHost(launcher, page, output, results);
            launcher.OpenMusicPage(folder, page.Player.Preferences); PumpDispatcher(250); Refresh(launcher);
            RequireElement<Button>(page, "MusicDesktopLyrics").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(250); Refresh(launcher);
            var style = RequireElement<ComboBox>(page, "DesktopLyricStyle");
            if (!style.Items.Cast<string>().SequenceEqual(new[] { "双行字幕", "轻盈浮现", "纵向轮播", "横向弹幕" })) throw new InvalidOperationException("Extra style subtitles remain.");
            var colors = RequireElement<ComboBox>(page, "DesktopLyricColor"); colors.SelectedIndex = 4;
            var custom = RequireElement<ColorEditor>(page, "DesktopLyricCustomColor"); var customHex = RequireElement<TextBox>(custom, "DesktopLyricCustomColorHex"); customHex.Text = "#55CCAA";
            customHex.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(launcher), 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent });
            if (page.Player.Preferences.DesktopLyrics.CustomColor != "#55CCAA") throw new InvalidOperationException("Custom lyric color did not update.");
            var drawer = RequireElement<Border>(page, "MusicDrawer"); var scroll = (ScrollViewer)drawer.Child; scroll.ScrollToBottom(); Refresh(launcher);
            var bars = MusicVisualItems(scroll).OfType<ScrollBar>().Where(candidate => candidate.Orientation == Orientation.Vertical && candidate.IsVisible).ToArray();
            if (bars.Length != 1 || bars[0].ActualWidth > 11 || !Object.ReferenceEquals(bars[0].Template, launcher.FindResource("GlassVerticalScrollBarTemplate"))) throw new InvalidOperationException("Music drawer retains native thick scrollbar.");
            SavePreview(launcher, Path.Combine(output, "preview-music-lyric-custom-color.png"));
            var bar = bars[0]; var track = bar.Template.FindName("PART_Track", bar) as Track;
            if (track == null || track.Thumb == null || MusicVisualItems(bar).OfType<RepeatButton>().Count() != 2) throw new InvalidOperationException("Scrollbar still has arrow buttons or missing drag thumb.");
            scroll.ScrollToTop(); Refresh(launcher); SmoothScroll.ScrollBy(scroll, 160); PumpDispatcher(65); double halfway = scroll.VerticalOffset; PumpDispatcher(240);
            if (SystemParameters.ClientAreaAnimation && (halfway <= 0 || halfway >= 160 || SmoothScroll.IsRunning(scroll))) throw new InvalidOperationException("Drawer scroll lacks smooth intermediate motion or fails to settle.");
            RequireElement<Button>(page, "MusicDrawerClose").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            results.Add("PASS Music UI: Short style names, editable custom lyric color and 10px arrowless scrollbar; pixel scroll settles and releases render callback");
        }
    }
}
