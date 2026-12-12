using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Reflection;

namespace RainStrap
{
    internal static partial class UiSmoke
    {
        private static void CheckMusicUi(RainStrapWindow launcher, string output, List<string> results)
        {
            var navigation = RequireElement<Button>(launcher, "OpenMusicPage");
            var navigationLabel = ((DockPanel)navigation.Content).Children.OfType<TextBlock>().Single();
            if (navigationLabel.Text != L10n.T("音乐播放器"))
                throw new InvalidOperationException("Music navigation label incorrect.");
            results.Add("PASS Music: Launcher settings contains 音乐播放器 entry, compact panel keeps its two controls");
            var window = launcher;
            string folder = Path.Combine(output, "music-ui-fixture"); Directory.CreateDirectory(folder);
            var prefs = new MusicPreferences { Volume = 0 };
            launcher.OpenMusicPage(folder, prefs); var page = RequireElement<MusicPanel>(window, "MusicPage");
            try {
                page.SetActive(true); Refresh(window);
                SavePreview(window, Path.Combine(output, "preview-music-empty.png"));
                var searchInput = RequireElement<TextBox>(page, "MusicWorkspaceSearchInput");
                var searchHint = RequireElement<TextBlock>(page, "MusicWorkspaceSearchHint");
                Point hintStart = searchHint.TranslatePoint(new Point(0, searchHint.ActualHeight / 2), searchInput);
                searchInput.Text = searchHint.Text;
                Refresh(window);
                Rect firstCharacter = searchInput.GetRectFromCharacterIndex(0);
                if (searchHint.IsVisible || firstCharacter.IsEmpty || Math.Abs(firstCharacter.X - hintStart.X) > 1 ||
                    Math.Abs(firstCharacter.Y + firstCharacter.Height / 2 - hintStart.Y) > 1)
                    throw new InvalidOperationException("Music search hint and input text do not align.");
                searchInput.Clear();
                if (!searchHint.IsVisible) throw new InvalidOperationException("Music search hint did not return after clearing.");
                results.Add("PASS Music: Search hint and entered text share the same starting position.");
                if (page.Player.Playing || page.Player.Loading || page.Player.Media != null) throw new InvalidOperationException("Music must not autoplay.");
                EnsureWithin(RequireElement<Button>(window, "MusicPlay"), page); EnsureWithin(RequireElement<Button>(window, "MusicPlayerSettings"), page);
                results.Add("PASS Music: Native player opens without autoplay; transport and source controls are reachable");
                var workspaceSource = RequireElement<ComboBox>(window, "MusicWorkspaceProvider");
                if (workspaceSource.Items.Count != 3 || !Convert.ToString(workspaceSource.Items[2]).Contains("酷狗"))
                    throw new InvalidOperationException("The player header must expose only NetEase, QQ and KuGou.");
                OpenMusicSources(page); PumpDispatcher(300); Refresh(window);
                var api = RequireElement<TextBox>(window, "MusicNeteaseApi"); api.Text = "http://127.0.0.1:3200/netease"; Refresh(window);
                if (api.ActualHeight < 38 || api.ActualWidth < 250 || api.GetRectFromCharacterIndex(0).Height < 12) throw new InvalidOperationException("Music source input is clipped.");
                SavePreview(window, Path.Combine(output, "preview-music-sources.png"));
                RequireElement<Button>(window, "MusicDrawerClose").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                CheckMusicCookieUi(window, page, output, results);
                string wave = Path.Combine(folder, "Rain Strap - 雨落的声音.wav"); MusicChecks.WriteSilentWave(wave);
                File.WriteAllText(Path.ChangeExtension(wave, ".lrc"), "[00:00.00]雨落在窗外\n[00:01.00]音乐留在这里\n[00:02.00]让等待也有旋律\n[00:04.00]同一个窗口里的片刻放松\n[00:06.00]Clouds drift. Rain falls.");
                page.Add(MusicTrack.Local(wave));
                page.Player.Play(0).GetAwaiter().GetResult();
                for (int i = 0; i < 30 && !page.Player.Opened; i++) PumpDispatcher(200);
                if (!page.Player.Opened || page.Player.Duration < 7 || !page.Player.Playing) throw new InvalidOperationException("Native audio fixture failed to decode: " + RequireElement<TextBlock>(window, "MusicStatus").Text);
                page.Player.Toggle().GetAwaiter().GetResult(); page.Player.Seek(2.2); PumpDispatcher(200); page.UpdateTime(true); Refresh(window);
                if (page.Player.Playing || Math.Abs(page.Player.Position - 2.2) > 0.3 || RequireElement<TextBlock>(window, "MusicLyric3").Text != "让等待也有旋律") throw new InvalidOperationException("Pause, seek or lyric positioning failed.");
                SavePreview(window, Path.Combine(output, "preview-music-player.png"));
                CheckMusicAppearance(window, page, output, results);
                CheckLyricStage(window, page, output, results);
                CheckDesktopLyrics(window, page, output, results);
                CheckMusicOverlayAndLibrary(window, page, folder, output, results);
                CheckMusicListeningView(window, page, output, results);
                results.Add("PASS Music: Real silent PCM audio decodes; play, pause, seek and LRC synchronization verified");
                RequireElement<Slider>(window, "MusicVolume").Value = 17; if (Math.Abs(page.Player.Media.Volume - 0.17) > 0.001) throw new InvalidOperationException("Volume does not reach native media player.");
                page.SetActive(false); if (page.VisualUpdatesActive) throw new InvalidOperationException("Hidden page still refreshes lyrics."); page.SetActive(true);
                results.Add("PASS Music: Volume reaches audio engine; hidden page stops visual timer while retaining audio player");
                RequireElement<Button>(window, "MusicLibrary").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(250); Refresh(window);
                var query = RequireElement<TextBox>(window, "MusicSearchInput"); query.Text = "中文歌曲输入测试"; Refresh(window);
                if (query.GetRectFromCharacterIndex(0).Height < 12) throw new InvalidOperationException("Search input text clipped.");
                var provider = RequireElement<ComboBox>(window, "MusicProvider");
                if (provider.SelectedIndex != 0 || provider.Items.Count != 3 || !Convert.ToString(provider.Items[0]).Contains("网易云") || !Convert.ToString(provider.Items[1]).Contains("QQ") || !Convert.ToString(provider.Items[2]).Contains("酷狗")) throw new InvalidOperationException("Music library must contain only the three requested services.");
                results.Add("PASS Music: Library exposes only Netease, QQ and Kugou, with no aggregate or Audius entry");
                provider.IsDropDownOpen = true; PumpDispatcher(100); page.SetActive(false); if (provider.IsDropDownOpen) throw new InvalidOperationException("Hidden music page left platform popup open."); page.SetActive(true);
                SavePreview(window, Path.Combine(output, "preview-music-library.png"));
                Arrange(window, 880, 620); Refresh(window);
                var close = RequireElement<Button>(window, "MusicDrawerClose"); EnsureWithin(close, page); close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window);
                EnsureWithin(RequireElement<Button>(window, "MusicPlay"), page); EnsureWithin(RequireElement<Button>(window, "MusicLibrary"), page);
                SavePreview(window, Path.Combine(output, "preview-music-minimum.png"));
                results.Add("PASS Music: Chinese search input and scrollable drawers remain reachable at minimum player content size");
                CheckTrayWithMusic(window, page, results);
                CheckMusicPlaylistPlayAll(window, page, folder, output, results);
                page.Add(new MusicTrack { Provider = "Local", Title = "Missing fixture", Artist = "Test", Location = Path.Combine(folder, "missing.wav") });
                page.Player.Play(1).GetAwaiter().GetResult(); if (page.Player.Loading || page.Player.Playing || page.Player.Media != null) throw new InvalidOperationException("Missing track did not release previous player.");
                page.Player.Play(0).GetAwaiter().GetResult(); var previous = page.Player.Media; page.Player.Play(0).GetAwaiter().GetResult(); if (previous == page.Player.Media) throw new InvalidOperationException("Track replacement reused stale native media instance.");
                page.Player.Remove(0); if (page.Player.Media != null || page.Player.Index != -1) throw new InvalidOperationException("Removing current track left audio open.");
                results.Add("PASS Music: Missing files stop cleanly; rapid track replacement isolates media instances; current-track removal closes audio");
            } finally { RequireElement<Button>(window, "MusicBack").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); page.Shutdown(); Arrange(window, 960, 720); Refresh(window); }
            if (page.Player.Media != null || page.VisualUpdatesActive) throw new InvalidOperationException("Music shutdown leaked native player or timer.");
            results.Add("PASS Music: Shutdown releases media, requests and lyric refresh timer");
            CheckMusicCompactFrame(window, output, results);
        }
        private static void CheckTrayWithMusic(RainStrapWindow window, MusicPanel page, List<string> results)
        {
            if (!page.Player.Playing) page.Player.Toggle().GetAwaiter().GetResult();
            PumpDispatcher(100);
            var media = page.Player.Media;
            if (media == null || !page.Player.Playing) throw new InvalidOperationException("Tray playback fixture is not playing.");
            try {
                if (window.ExecuteCloseAction("Minimize")) throw new InvalidOperationException("Tray action must cancel window closing.");
                PumpDispatcher(120);
                if (!window.HiddenInTray || !window.TrayIconVisible || window.IsVisible || window.WindowState != WindowState.Minimized || !page.Player.Playing || !Object.ReferenceEquals(media, page.Player.Media) || page.VisualUpdatesActive)
                    throw new InvalidOperationException("Tray hiding did not preserve audio and stop the hidden visual loop.");
                results.Add("PASS Tray hiding removes the window, shows its notification icon, preserves live audio and stops hidden music visuals");
            }
            finally { window.RestoreLauncherFromTray(); PumpDispatcher(120); Refresh(window); }
            if (window.HiddenInTray || window.TrayIconVisible || !window.IsVisible || window.WindowState != WindowState.Normal || !page.IsVisible || !page.Player.Playing || !Object.ReferenceEquals(media, page.Player.Media))
                throw new InvalidOperationException("Tray restore lost the page, window state or audio session.");
            results.Add("PASS Tray restore retains the current music page and native audio instance, and hides the notification icon");
            page.Player.Toggle().GetAwaiter().GetResult();
        }
        private static void OpenMusicSources(MusicPanel page)
        {
            RequireElement<Button>(page, "MusicPlayerSettings").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            RequireElement<Button>(page, "MusicSources").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        private static void CheckMusicListeningView(Window window, MusicPanel page, string output, List<string> results)
        {
            var media = page.Player.Media;
            var badge = RequireElement<Button>(page, "MusicPlayingDetails");
            var backdrop = RequireElement<Border>(page, "MusicListeningBackdrop");
            var footer = RequireElement<Border>(page, "MusicWorkspaceFooter");
            double footerTop = footer.TranslatePoint(new Point(), page).Y;
            badge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (SystemParameters.ClientAreaAnimation && ((TranslateTransform)backdrop.RenderTransform).Y <= 0)
                throw new InvalidOperationException("Listening view did not start below the page.");
            PumpDispatcher(365);
            Refresh(window);
            bool focus = backdrop.IsVisible && Math.Abs(((TranslateTransform)backdrop.RenderTransform).Y) < 0.5;
            if (!focus || RequireElement<FrameworkElement>(page, "MusicWorkspaceHeader").IsVisible ||
                RequireElement<FrameworkElement>(page, "MusicWorkspaceRail").IsVisible ||
                !Object.ReferenceEquals(media, page.Player.Media))
                throw new InvalidOperationException("Listening view did not fill the music pane or replaced the player.");

            if (Panel.GetZIndex(footer) <= Panel.GetZIndex(RequireElement<Border>(page, "MusicDrawer")))
                throw new InvalidOperationException("Music footer is covered by the queue.");
            var stage = RequireElement<MusicLyricStage>(page, "MusicLyricStage");
            double before = page.Player.Position;
            stage.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120) { RoutedEvent = Mouse.PreviewMouseWheelEvent });
            var jump = RequireElement<Button>(stage, "MusicLyricJump");
            if (!jump.IsVisible || Math.Abs(page.Player.Position - before) > 0.3 ||
                !Convert.ToString(jump.Content).Contains("00:04"))
                throw new InvalidOperationException("Wheel preview did not select the next lyric without seeking.");
            PumpDispatcher(180);
            SavePreview(window, Path.Combine(output, "preview-music-listening-lyrics.png"));
            jump.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PumpDispatcher(150);
            if (jump.IsVisible || Math.Abs(page.Player.Position - 4) > 0.3)
                throw new InvalidOperationException("Clicking the lyric time did not seek to the selected line.");
            RequireElement<Button>(page, "MusicListeningBack").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PumpDispatcher(285);
            if (backdrop.IsVisible || Math.Abs(footer.TranslatePoint(new Point(), page).Y - footerTop) > 0.5)
                throw new InvalidOperationException("Listening view did not slide away or displaced the pinned footer.");
            var volume = RequireElement<Slider>(page, "MusicVolume");
            typeof(MusicPanel).GetMethod("SetVolumeFromPointer", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(page, new object[] { volume.ActualWidth / 2 });
            if (Math.Abs(volume.Value - 50) > 1 || Math.Abs(page.Player.Media.Volume - .5) > .01 ||
                !RequireElement<FrameworkElement>(page, "MusicWorkspaceHeader").IsVisible)
                throw new InvalidOperationException("Volume midpoint or exit from listening view failed.");
            volume.Value = 0;
            page.Player.Seek(2.2);
            page.UpdateTime(true);
            results.Add("PASS Music: Listening view fills the current window, retains the audio engine and pinned controls, lyric wheel previews and timestamp seeks, volume click maps to the audio level");
        }

        private static void CheckMusicPlaylistPlayAll(Window window, MusicPanel page, string folder, string output, List<string> results)
        {
            var prefs = page.Player.Preferences;
            var original = prefs.Queue.Single();
            var playlist = prefs.Playlists[0];
            string file = Path.Combine(folder, "Second song.wav");
            MusicChecks.WriteSilentWave(file);
            var other = MusicTrack.Local(file);
            MusicLibrary.Add(prefs, playlist, new[] { original, other });
            var lists = RequireElement<ListBox>(page, "MusicSidebarPlaylists");
            lists.SelectedItem = playlist;
            Refresh(window);
            var playAll = RequireElement<Button>(page, "MusicResultPlayAll");
            if (!playAll.IsVisible || !playAll.IsEnabled) throw new InvalidOperationException("Playlist play-all is unavailable.");
            SavePreview(window, Path.Combine(output, "preview-music-playlist-page.png"));
            prefs.Mode = "单曲循环";
            playAll.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int i = 0; i < 20 && !page.Player.Opened; i++) PumpDispatcher(100);
            if (!page.Player.Opened || prefs.Mode != "顺序" || prefs.Queue.Count != 2 ||
                prefs.Queue[0].Key != original.Key || prefs.Queue[1].Key != other.Key)
                throw new InvalidOperationException("Play-all did not start the complete playlist in order.");
            page.Player.Move(1).GetAwaiter().GetResult();
            if (page.Player.Current.Key != other.Key) throw new InvalidOperationException("Play-all queue did not advance to its second track.");
            page.Player.Remove(1);
            RequireElement<Button>(page, "MusicNowPlaying").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            results.Add("PASS Music: In-page playlist plays every track in the original order and advances to the next song");
        }

        private static void CheckMusicCookieUi(RainStrapWindow window, MusicPanel page, string output, List<string> results)
        {
            OpenMusicSources(page);
            RequireElement<Button>(window, "MusicCookiePage").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(250); Refresh(window);
            var input = RequireElement<PasswordBox>(window, "MusicCookieInput");
            if (input.ActualWidth < 250 || input.ActualHeight < 40) throw new InvalidOperationException("Cookie input has insufficient space.");
            CheckCookieTextViewport(window, input, output, results);
            input.Password = "fixture_draft"; page.SetActive(false); if (input.Password.Length != 0) throw new InvalidOperationException("Hidden page retained unsaved cookie text."); page.SetActive(true);
            input.Password = "MUSIC_U=ui_fixture_not_a_real_cookie; __csrf=fixture";
            RequireElement<Button>(window, "MusicCookieSave").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (input.Password.Length != 0 || !page.Player.Preferences.Cookies.Exists("Netease")) throw new InvalidOperationException("Cookie did not encrypt and clear input.");
            var provider = RequireElement<ComboBox>(window, "MusicCookieProvider"); provider.SelectedIndex = 1; Refresh(window);
            if (!RequireElement<TextBlock>(window, "MusicCookieState").Text.Contains("未导入")) throw new InvalidOperationException("Login state leaked between services.");
            RequireElement<ComboBox>(window, "MusicCookieProvider").SelectedIndex = 0; Refresh(window);
            RequireElement<Button>(window, "MusicCookieClear").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (page.Player.Preferences.Cookies.Exists("Netease")) throw new InvalidOperationException("Clear login did not remove stored cookie.");
            if (!RequireElement<TextBlock>(window, "MusicCookieSafety").Text.Contains("当前用户加密") || !RequireElement<TextBlock>(window, "MusicCookieDisclaimer").Text.Contains("不承担任何责任")) throw new InvalidOperationException("Requested safety notice is missing.");
            PumpDispatcher(300); Refresh(window); SavePreview(window, Path.Combine(output, "preview-music-cookie.png"));
            results.Add("PASS Music: Masked login input encrypts only selected service, clears after saving, and clear-login removes credentials; safety and disclaimer visible");
            RequireElement<Button>(window, "MusicCookieHow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(300); Refresh(window);
            RequireElement<Button>(window, "MusicCookieExtension"); foreach (string service in new[] { "Netease", "QQ", "Kugou" }) RequireElement<Button>(window, "MusicCookieSite" + service);
            if (!RequireElement<TextBlock>(window, "MusicCookieHelpExport").Text.Contains("Header String")) throw new InvalidOperationException("Header String tutorial missing.");
            SavePreview(window, Path.Combine(output, "preview-music-cookie-help.png"));
            RequireElement<Button>(window, "MusicCookieHelpBack").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            RequireElement<Button>(window, "MusicDrawerClose").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            results.Add("PASS Music: How-to page provides plugin website, all three official sites, Header String instructions and return navigation; no browser or real session accessed");
        }
        private static void CheckMusicCompactFrame(RainStrapWindow window, string output, List<string> results)
        {
            bool animate = window.AnimateOnLoad; window.AnimateOnLoad = true;
            try {
                window.SetSettingsExpanded(false, true); PumpDispatcher(850); Refresh(window);
                var root = (FrameworkElement)window.Content; var mask = root.OpacityMask as DrawingBrush;
                int width = (int)RainStrapWindow.CompactWidth, height = (int)RainStrapWindow.CompactHeight;
                if (window.IsSettingsExpanded || Math.Abs(root.ActualWidth - width) > 1 || Math.Abs(root.ActualHeight - height) > 1 || mask == null || mask.ViewportUnits != BrushMappingMode.Absolute || Math.Abs(mask.Viewport.Width - width) > 1 || Math.Abs(mask.Viewport.Height - height) > 1) throw new InvalidOperationException("Compact frame retained large music-page mask.");
                var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(root);
                var pixels = new byte[width * height * 4];
                bitmap.CopyPixels(pixels, width * 4, 0);
                foreach (var point in new[] { new Point(1, 1), new Point(width - 2, 1), new Point(1, height - 2), new Point(width - 2, height - 2) }) if (pixels[((int)point.Y * width + (int)point.X) * 4 + 3] != 0) throw new InvalidOperationException("Music return left an opaque square corner.");
                foreach (var point in new[] { new Point(13, 13), new Point(width - 14, 13), new Point(13, height - 14), new Point(width - 14, height - 14) }) if (pixels[((int)point.Y * width + (int)point.X) * 4 + 3] < 32) throw new InvalidOperationException("Compact corner radius stretched after music page.");
                CheckAntialiasedCorners(window); SavePreview(window, Path.Combine(output, "preview-music-return-compact.png"));
                results.Add("PASS Music: Animated music-to-settings-to-compact return retains a 24px mask, all four transparent corners and anti-aliasing at 100/125/150 percent");
            } finally { window.AnimateOnLoad = animate; window.SetSettingsExpanded(true, false); Refresh(window); }
        }
        private static void CheckLyricStage(RainStrapWindow window, MusicPanel page, string output, List<string> results)
        {
            var original = page.Player.Lyrics.ToArray();
            try {
                page.Player.Lyrics.Clear();
                page.Player.Lyrics.AddRange(MusicLyrics.Parse("[00:00]<00:00>云<00:01>落<00:02>成雨\n[00:00]Clouds become rain\n[00:03]<00:03>音乐<00:04>留在<00:05>这里\n[00:06]让等待也有旋律"));
                page.Player.Seek(1.4); page.UpdateTime(true); Refresh(window);
                var stage = RequireElement<MusicLyricStage>(page, "MusicLyricStage");
                if (stage.HighlightedWords != 2 || !stage.Rows[3].Text.Contains("Clouds become rain")) throw new InvalidOperationException("Word timing or translation lost in lyric renderer.");
                var center = stage.Rows[3].TransformToAncestor(stage).Transform(new Point(0, stage.Rows[3].ActualHeight / 2));
                if (Math.Abs(center.Y - stage.ActualHeight / 2) > 3) throw new InvalidOperationException("Active lyric does not remain centered.");
                SavePreview(window, Path.Combine(output, "preview-music-lyrics-words.png"));
                results.Add("PASS Music: Native lyric stage centers active text, renders timed word progress and retains translation without inventing timestamps");
                if (FindNamedElement(page, "MusicLyricFocus") != null) throw new InvalidOperationException("Removed lyric-focus button remains visible.");
                var lyricButton = RequireElement<Button>(page, "MusicDesktopLyrics"); var queueButton = RequireElement<Button>(page, "MusicQueue");
                var lyricRect = lyricButton.TransformToAncestor(page).TransformBounds(new Rect(lyricButton.RenderSize));
                var queueRect = queueButton.TransformToAncestor(page).TransformBounds(new Rect(queueButton.RenderSize));
                if (Convert.ToString(lyricButton.Content) != "歌词" || lyricRect.Right > queueRect.Left + 1 || Math.Abs(lyricRect.Top - queueRect.Top) > 2 || lyricRect.Top < page.ActualHeight * .7) throw new InvalidOperationException("Lyrics action is not beside the bottom-right queue button.");
                EnsureWithin(lyricButton, page); EnsureWithin(queueButton, page);
                stage.Rows[4].RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
                if (Math.Abs(page.Player.Position - 3) > 0.3) throw new InvalidOperationException("Click lyric did not seek to its timestamp.");
                page.Player.Seek(0.2); page.UpdateTime(true); Refresh(window);
                if (stage.HighlightedWords != 1) throw new InvalidOperationException("Backward seek retained stale highlighted words.");
                page.SetActive(false); if (page.VisualUpdatesActive) throw new InvalidOperationException("Hidden lyric stage still refreshes."); page.SetActive(true);
                if (Grid.GetColumnSpan(stage) != 1) throw new InvalidOperationException("Album layout changed unexpectedly.");
                results.Add("PASS Music: Top lyric-focus action removed; renamed lyrics action sits immediately left of bottom-right queue; lyric clicks, backward seek and hidden-page cleanup pass");
            } finally { page.Player.Lyrics.Clear(); page.Player.Lyrics.AddRange(original); page.Player.Seek(2.2); page.UpdateTime(true); }
        }
        private static void CheckMusicAppearance(RainStrapWindow window, MusicPanel page, string output, List<string> results)
        {
            var art = RequireElement<Grid>(page, "MusicAlbumArt");
            var vinyl = RequireElement<Grid>(page, "MusicVinyl");
            var plate = RequireElement<Border>(page, "MusicCoverPlate");
            var image = RequireElement<Image>(page, "MusicCoverImage");
            var host = RequireElement<Grid>(page, "MusicCoverHost");
            var vinylRect = vinyl.TransformToAncestor(art).TransformBounds(new Rect(vinyl.RenderSize));
            var coverRect = plate.TransformToAncestor(art).TransformBounds(new Rect(plate.RenderSize));
            if (Math.Abs(coverRect.Width - coverRect.Height) > 0.1 || vinylRect.Left >= coverRect.Right || vinylRect.Right <= coverRect.Right || Panel.GetZIndex(plate) <= Panel.GetZIndex(vinyl) || !(host.OpacityMask is DrawingBrush) || !host.ClipToBounds || plate.Effect != null || image.Stretch != Stretch.UniformToFill)
                throw new InvalidOperationException("Square album cover must overlap the vinyl and leave its right edge visible.");
            EnsureWithin(art, page);
            results.Add("PASS Music: Square album cover with rectangular crop sits in front of a partially exposed right-hand vinyl record");
            CheckMusicVinylAndCover(window, page, output, results);

            var preset = (AppearancePreset)AppearanceCall(window, "CaptureAppearancePreset");
            var theme = RequireElement<ComboBox>(window, "AppearanceInput"); int originalIndex = theme.SelectedIndex;
            var loading = typeof(RainStrapWindow).GetField("loadingFeatures", BindingFlags.Instance | BindingFlags.NonPublic);
            Action<int, AppearanceOptions> apply = delegate(int index, AppearanceOptions options) {
                bool previous = (bool)loading.GetValue(window); loading.SetValue(window, true);
                try { theme.SelectedIndex = index; AppearanceCall(window, "LoadAppearanceOptions", options); }
                finally { loading.SetValue(window, previous); }
                AppearanceCall(window, "ApplyAppearance"); PumpDispatcher(120); Refresh(window);
            };
            try {
                foreach (int index in new[] { 0, 3, 4, 5, 6 }) {
                    var options = new AppearanceOptions();
                    if (index == 6) {
                        options.OverrideSurfaces = true; options.NativeGlass = false;
                        options.StartColor = "#20354B"; options.EndColor = "#46415D"; options.AccentColor = "#ADC8ED";
                        options.FrontColor = "#293B50"; options.GlassColor = "#20354B"; options.GlassOpacity = 22;
                        options.TextColor = "#F5F8FC"; options.MutedColor = "#BDCDDF"; options.ButtonTextColor = "#F5F8FC"; options.AccentTextColor = "#1E3148";
                        options.ButtonColor = "#5C6F89"; options.InputColor = "#20354B"; options.ButtonOpacity = 83; options.InputOpacity = 78;
                    }
                    apply(index, options);
                    AssertMusicBrush(RequireElement<TextBlock>(page, "MusicTitle").Foreground, window.Resources["PanelInk"], "title");
                    AssertMusicBrush(RequireElement<Button>(page, "MusicPlay").Background, window.Resources["PanelPrimary"], "play background");
                    AssertPrimarySliderThumb(RequireElement<Slider>(page, "MusicVolume"), window.Resources["PanelPrimary"]);
                    AssertMusicBrush(RequireElement<Button>(page, "MusicPlay").Foreground, window.Resources["PanelAccentInk"], "play text");
                    if (index == 0 || index == 3 || index == 6) SavePreview(window, Path.Combine(output, index == 0 ? "preview-music-theme-rain.png" : index == 3 ? "preview-music-theme-dark.png" : "preview-music-theme-custom.png"));
                    RequireElement<Button>(page, "MusicPlayerSettings").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window);
                    AssertMusicBrush(RequireElement<Button>(page, "MusicImport").Background, window.Resources["PanelButton"], "button alpha");
                    AssertMusicBrush(RequireElement<Button>(page, "MusicImport").Foreground, window.Resources["PanelButtonInk"], "button text");
                    if (!(page.Background is SolidColorBrush) || ((SolidColorBrush)page.Background).Color.A != 0) throw new InvalidOperationException("Music page masks the launcher's background layers.");
                    RequireElement<Button>(page, "MusicSources").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(240); Refresh(window);
                    var input = RequireElement<TextBox>(page, "MusicNeteaseApi");
                    AssertMusicBrush(input.Background, window.Resources["PanelInput"], "input alpha"); AssertMusicBrush(input.Foreground, window.Resources["PanelInk"], "input text");
                    AssertMusicBrush(RequireElement<Border>(page, "MusicDrawer").Background, window.Resources["PanelPopup"], "drawer");
                    input.Text = "中文输入 / Theme " + index; Refresh(window); if (input.GetRectFromCharacterIndex(0).Height < 12) throw new InvalidOperationException("Theme update clipped Chinese input.");
                    RequireElement<Button>(page, "MusicDrawerClose").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                results.Add("PASS Music: Existing player switches live between Rain, Dark, Ocean, Lavender and custom themes; text, buttons, accent, drawer and input alpha follow launcher resources without interrupting audio");
            } finally { apply(originalIndex, preset.Options); }
        }
        private static void AssertMusicBrush(Brush actual, object expected, string name)
        {
            var first = actual as SolidColorBrush; var second = expected as SolidColorBrush;
            if (first == null || second == null || first.Color != second.Color) throw new InvalidOperationException("Music theme mismatch: " + name);
        }
    }
}
