using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace RainStrap
{
    internal sealed partial class MusicPanel
    {
        private void ShowPlaylists()
        {
            UpdateMusicSidebar();
            OpenDrawer("我的歌单"); showingQueue = false;
            var prefs = Player.Preferences;
            CookieNote("歌单和播放队列保存在本机，重启后继续保留。", "MusicPlaylistHint", 11);
            var selection = new LocalizedComboBox { Name = "MusicPlaylistSelection", Height = 38, Style = MakeComboStyle(), Margin = new Thickness(0, 4, 0, 10) };
            L10n.SetPreserve(selection, true);
            foreach (var playlist in prefs.Playlists) selection.Items.Add(playlist);
            selection.SelectedItem = prefs.Playlists.FirstOrDefault(item => item.Id == prefs.ActivePlaylistId) ?? prefs.Playlists.FirstOrDefault(); drawerContent.Children.Add(selection);
            drawerContent.Children.Add(Text("歌单名称", 12, "PanelInk"));
            var name = Input("", "MusicPlaylistName"); name.MaxLength = 40; name.ToolTip = "输入新歌单名称，或给当前歌单改名"; drawerContent.Children.Add(name);
            var feedback = Text("选择歌单后双击歌曲播放；收藏歌曲不会自动切换当前播放。", 11, "PanelMuted"); feedback.TextWrapping = TextWrapping.Wrap;
            var songs = new ListBox { Name = "MusicPlaylistTracks", Height = 210, BorderThickness = new Thickness(0), Background = System.Windows.Media.Brushes.Transparent, HorizontalContentAlignment = HorizontalAlignment.Stretch, Style = null, ItemContainerStyle = MakeListItemStyle(), ItemTemplate = list.ItemTemplate };
            songs.SetResourceReference(Control.ForegroundProperty, "PanelInk"); ScrollViewer.SetCanContentScroll(songs, false); SmoothScroll.Attach(songs);
            Action refresh = delegate { var value = selection.SelectedItem as MusicPlaylist; songs.ItemsSource = null; songs.ItemsSource = value == null ? null : value.Tracks.ToList(); };
            selection.SelectionChanged += delegate { var value = selection.SelectedItem as MusicPlaylist; prefs.ActivePlaylistId = value == null ? "" : value.Id; refresh(); ScheduleSave(); };
            Func<MusicPlaylist> chosen = delegate { var value = selection.SelectedItem as MusicPlaylist; if (value == null) throw new InvalidOperationException("请先创建或选择一个歌单。"); return value; };
            Action<Action> attempt = delegate(Action action) { try { action(); Save(); } catch (Exception error) { feedback.Text = error.Message; } };
            var edits = new WrapPanel();
            edits.Children.Add(Action("新建歌单", "MusicPlaylistCreate", delegate { attempt(delegate { MusicLibrary.Create(prefs, name.Text); Save(); ShowPlaylists(); }); }));
            edits.Children.Add(Action("重命名", "MusicPlaylistRename", delegate { attempt(delegate { MusicLibrary.Rename(prefs, chosen(), name.Text); Save(); ShowPlaylists(); }); }));
            edits.Children.Add(Action("更换封面", "MusicPlaylistCover", delegate { attempt(delegate {
                var playlist = chosen();
                var picker = new OpenFileDialog { Title = L10n.T("选择歌单封面"), Filter = "PNG / JPEG|*.png;*.jpg;*.jpeg" };
                string[] files = ChooseMusicFiles(picker);
                if (files.Length == 0) return;
                PlaylistThumbnail.Import(folder, playlist.Id, files[0]);
                UpdateMusicSidebar();
                feedback.Text = "歌单封面已更新。";
            }); }));
            drawerContent.Children.Add(edits); drawerContent.Children.Add(songs); refresh();
            var actions = new WrapPanel();
            actions.Children.Add(Action("收藏当前歌曲", "MusicPlaylistAddCurrent", delegate { attempt(delegate { if (Player.Current == null) throw new InvalidOperationException("先选择或播放一首歌曲。"); int count = MusicLibrary.Add(prefs, chosen(), new[] { Player.Current }); refresh(); feedback.Text = count == 0 ? "这首歌已经在歌单里。" : "已收藏到「" + chosen().Name + "」。"; }); }));
            actions.Children.Add(Action("保存当前队列", "MusicPlaylistSaveQueue", delegate { attempt(delegate { int count = MusicLibrary.Add(prefs, chosen(), prefs.Queue); refresh(); feedback.Text = "已新增 " + count + " 首，原有歌曲保留。"; }); }));
            actions.Children.Add(Action("播放全部", "MusicPlaylistPlay", async delegate { try { var value = chosen(); if (value.Tracks.Count == 0) { feedback.Text = "歌单还是空的。"; return; } await PlayPlaylist(value.Tracks); } catch (Exception error) { feedback.Text = error.Message; } }));
            actions.Children.Add(Action("加入队列", "MusicPlaylistEnqueue", delegate { attempt(delegate { var value = chosen(); if (prefs.Queue.Count + value.Tracks.Count(track => !prefs.Queue.Any(item => item.Key.Equals(track.Key, StringComparison.OrdinalIgnoreCase))) > 500) throw new InvalidOperationException("播放队列最多 500 首。"); foreach (var track in value.Tracks) Add(MusicLibrary.Copy(track)); feedback.Text = "歌单已加入播放队列。"; }); }));
            actions.Children.Add(Action("移除选中歌曲", "MusicPlaylistRemove", delegate { attempt(delegate { var track = songs.SelectedItem as MusicTrack; if (track == null) throw new InvalidOperationException("先选中歌单中的一首歌曲。"); chosen().Tracks.Remove(track); refresh(); feedback.Text = "已从歌单移除，播放队列不受影响。"; }); }));
            bool confirming = false; Button remove = null;
            remove = Action("删除歌单", "MusicPlaylistDelete", delegate { attempt(delegate { if (!confirming) { chosen(); confirming = true; remove.Content = "再次点击确认删除"; return; } prefs.Playlists.Remove(chosen()); prefs.ActivePlaylistId = ""; Save(); ShowPlaylists(); }); }); actions.Children.Add(remove);
            songs.MouseDoubleClick += async delegate { var track = songs.SelectedItem as MusicTrack; if (track == null) return; int index = Add(MusicLibrary.Copy(track)); if (index >= 0) { await Player.Play(index); HideDrawer(); } };
            drawerContent.Children.Add(actions); drawerContent.Children.Add(feedback);
        }
        private Task PlayPlaylist(IEnumerable<MusicTrack> tracks)
        {
            var starting = Player.PlayAll(tracks);
            mode.Content = Player.Preferences.Mode;
            HideDrawer();
            Save();
            return starting;
        }
        private void ShowPlayerSettings()
        {
            OpenDrawer("播放器设置"); showingQueue = false;
            var libraryActions = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            libraryActions.Children.Add(Action("导入音乐", "MusicImport", Import));
            libraryActions.Children.Add(Action("音乐源", "MusicSources", ShowSources));
            drawerContent.Children.Add(libraryActions);
            drawerContent.Children.Add(Action("打开独立置顶面板", "MusicOpenStandalone", delegate { if (StandaloneRequested != null) StandaloneRequested(); }));
            CookieNote("在 Roblox 中按快捷键呼出游戏内播放器：跟随游戏窗口移动，超出游戏边界会裁切，游戏最小化或隐藏时一起隐藏。收起面板仍继续播放。", "MusicOverlayHint", 12);
            var prefs = Player.Preferences; var shortcut = prefs.OverlayShortcut;
            var enabled = new LocalizedCheckBox { Name = "MusicHotkeyEnabled", Content = "启用游戏内播放器快捷键", IsChecked = shortcut.Enabled, Margin = new Thickness(0, 10, 0, 10) }; enabled.SetResourceReference(Control.ForegroundProperty, "PanelInk"); drawerContent.Children.Add(enabled);
            var capture = Input(shortcut.Caption, "MusicHotkeyCapture"); capture.IsReadOnly = true; capture.ToolTip = "点击后直接按下新按键或组合键；Escape 取消"; drawerContent.Children.Add(capture);
            capture.GotKeyboardFocus += delegate { if (ShortcutEditingChanged != null) ShortcutEditingChanged(true); };
            capture.LostKeyboardFocus += delegate { if (ShortcutEditingChanged != null) ShortcutEditingChanged(false); };
            var note = Text("点击输入框后直接按新快捷键，支持 Ctrl / Alt / Shift 组合。", 11, "PanelMuted"); note.Name = "MusicHotkeyStatus"; note.TextWrapping = TextWrapping.Wrap; drawerContent.Children.Add(note);
            Action update = delegate { shortcut.Enabled = enabled.IsChecked == true; prefs.OverlayShortcut.Validate(); if (ShortcutChanged != null) ShortcutChanged(); Save(); capture.Text = shortcut.Caption; note.Text = HotkeyStatus == null ? "已保存，下一次启动继续使用。" : HotkeyStatus(); };
            enabled.Checked += delegate { update(); }; enabled.Unchecked += delegate { update(); };
            capture.PreviewKeyDown += delegate(object sender, KeyEventArgs args) {
                args.Handled = true; Key key = args.Key == Key.System ? args.SystemKey : args.Key;
                if (key == Key.Escape) { capture.Text = shortcut.Caption; Keyboard.ClearFocus(); return; }
                if (!MusicOverlayShortcut.Accepts(key)) return;
                shortcut.KeyName = key.ToString(); shortcut.Modifiers = (int)Keyboard.Modifiers; update(); Keyboard.ClearFocus();
            };
            drawerContent.Children.Add(Action("恢复 Insert", "MusicHotkeyReset", delegate { shortcut.KeyName = "Insert"; shortcut.Modifiers = 0; enabled.IsChecked = true; update(); }));
            var remember = new LocalizedCheckBox { Name = "MusicRememberPlayback", Content = "记住上次歌曲与播放进度", IsChecked = prefs.RememberPlayback, Margin = new Thickness(0, 20, 0, 10) }; remember.SetResourceReference(Control.ForegroundProperty, "PanelInk"); drawerContent.Children.Add(remember);
            remember.Checked += delegate { prefs.RememberPlayback = true; PlayerChanged(); Save(); };
            remember.Unchecked += delegate { prefs.RememberPlayback = false; PlayerChanged(); Save(); };
            CookieNote("默认开启。重启后保留队列、歌单、音量、模式及上次进度，点击播放继续；不会突然自动发声。播放中每 10 秒保存一次进度，正常退出时立即保存。", "MusicRememberHint", 11);
        }
        internal Func<string> HotkeyStatus;
    }
}
