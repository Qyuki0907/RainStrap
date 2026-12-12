using System;
using System.Windows;
using System.Windows.Controls;

namespace RainStrap
{
    internal sealed partial class RainStrapWindow
    {
        private MusicPanel musicPage;
        private MusicOverlayWindow musicOverlay;
        private MusicGameHost musicGameHost;
        private MusicHotkeyController musicHotkey;
        private IntPtr musicReturnWindow;
        internal MusicOverlayWindow MusicOverlay { get { return musicOverlay; } }
        internal MusicGameHost MusicGameHost { get { return musicGameHost; } }
        internal void SetListeningCaption(bool listening)
        {
            foreach (var button in new[] { minimizeButton, closeButton })
            {
                if (listening) button.Foreground = System.Windows.Media.Brushes.White;
                else button.ClearValue(Control.ForegroundProperty);
            }
        }
        private void InitializeMusicOverlay()
        {
            MusicOverlayShortcut shortcut;
            try { shortcut = Program.Verification ? new MusicOverlayShortcut() : MusicStore.Load(AppPaths.MusicData).OverlayShortcut; } catch (Exception) { shortcut = new MusicOverlayShortcut(); }
            musicHotkey = new MusicHotkeyController(this, shortcut, ToggleMusicOverlay, Program.Verification);
        }
        private void EnsureMusicPage(string dataFolder, MusicPreferences fixture)
        {
            if (musicPage != null) return;
            musicPage = new MusicPanel(this, dataFolder, fixture) { Visibility = Visibility.Collapsed };
            musicPage.BackRequested += ReturnFromMusicPage;
            musicPage.StandaloneRequested += ShowMusicOverlay;
            musicPage.ShortcutChanged += delegate { if (musicHotkey != null) musicHotkey.Configure(musicPage.Player.Preferences.OverlayShortcut); };
            musicPage.ShortcutEditingChanged += delegate(bool editing) { if (musicHotkey != null) musicHotkey.Suspend(editing); };
            musicPage.HotkeyStatus = delegate { return musicHotkey == null ? "快捷键尚未初始化。" : musicHotkey.Status; };
            var root = (Grid)Content; root.Children.Insert(root.Children.Count - 1, musicPage);
            if (musicHotkey != null) musicHotkey.Configure(musicPage.Player.Preferences.OverlayShortcut);
        }
        internal void OpenMusicPage()
        { OpenMusicPage(AppPaths.MusicData, null); }
        internal void OpenMusicPage(string dataFolder, MusicPreferences fixture)
        {
            if (!IsSettingsExpanded || transitioning || closing || closeAnimating) return;
            HideMusicOverlay();
            ReturnFromMemoryPage(); ReturnFromMultiPage(); DropDownScrollGuard.Close(settingsScroll); SmoothScroll.Stop(settingsScroll);
            EnsureMusicPage(dataFolder, fixture);
            PanelMotion.Stop(pages); PanelMotion.Stop(settingsPanel); settingsPanel.Visibility = Visibility.Collapsed;
            musicPage.Visibility = Visibility.Visible; musicPage.SetActive(WindowState != WindowState.Minimized);
            UpdateHeaderModeVisibility();
            if (CanAnimate) PanelMotion.Reveal(musicPage, 230, 5, 0.996, null);
        }
        private void ReturnFromMusicPage()
        {
            if (musicPage == null || musicPage.Visibility != Visibility.Visible) return;
            if ((musicOverlay != null || musicGameHost != null) && musicPage.Parent != Content) return;
            PanelMotion.Stop(musicPage); musicPage.SetActive(false); musicPage.Visibility = Visibility.Collapsed; settingsPanel.Visibility = Visibility.Visible;
            UpdateHeaderModeVisibility();
        }
        internal void ToggleMusicOverlay()
        {
            var foreground = MusicHotkeyController.GetForegroundWindow();
            if (musicGameHost != null && MusicHotkeyController.RobloxWindow(foreground) && musicGameHost.Game != foreground) { HideMusicOverlay(); ShowMusicOverlay(); return; }
            if (musicGameHost != null || musicOverlay != null && musicOverlay.IsVisible) HideMusicOverlay(); else ShowMusicOverlay();
        }
        private void ShowMusicOverlay()
        {
            if (closing || closeAnimating) return;
            if (musicGameHost != null) return;
            if (!Program.Verification) { var foreground = MusicHotkeyController.GetForegroundWindow(); musicReturnWindow = MusicHotkeyController.RobloxWindow(foreground) ? foreground : IntPtr.Zero; }
            EnsureMusicPage(AppPaths.MusicData, null);
            if (musicOverlay != null && musicOverlay.IsVisible) { if (!Program.Verification) musicOverlay.Activate(); return; }
            ReturnFromMusicPage(); musicPage.SetActive(false); PanelMotion.Stop(musicPage);
            var root = musicPage.Parent as Panel; if (root != null) root.Children.Remove(musicPage);
            musicPage.SetStandalone(true); musicPage.Visibility = Visibility.Visible;
            if (musicReturnWindow != IntPtr.Zero) {
                try { musicGameHost = new MusicGameHost(this, musicReturnWindow, musicPage, HideMusicOverlay); }
                catch (Exception) { RestoreMusicPage(); if (Program.Verification) throw; AppMessage.Show("无法附加游戏内播放器，请确认 Roblox 与 Rain Strap 使用相同的运行权限后重试。", "Rain Strap", MessageBoxButton.OK, MessageBoxImage.Information); }
                return;
            }
            if (musicOverlay == null) { musicOverlay = new MusicOverlayWindow(this, Program.Verification); musicOverlay.HideRequested += HideMusicOverlay; }
            musicOverlay.Attach(musicPage);
            musicOverlay.ShowPlayer(); musicPage.SetActive(true); if (!Program.Verification) musicOverlay.Activate();
        }
        internal void HideMusicOverlay()
        {
            if (musicPage == null || musicPage.Parent == Content) return;
            if (musicGameHost != null) { var host = musicGameHost; musicGameHost = null; host.Dispose(); RestoreMusicPage(); return; }
            if (musicOverlay == null) return;
            bool returnToGame = !Program.Verification && MusicHotkeyController.GetForegroundWindow() == new System.Windows.Interop.WindowInteropHelper(musicOverlay).Handle && MusicHotkeyController.RobloxWindow(musicReturnWindow);
            musicPage.SetActive(false); musicOverlay.HidePlayer(); musicOverlay.Detach(musicPage); musicPage.Visibility = Visibility.Collapsed; musicPage.SetStandalone(false);
            RestoreMusicPage();
            if (returnToGame) MusicHotkeyController.SetForegroundWindow(musicReturnWindow);
        }
        private void RestoreMusicPage() { musicPage.SetActive(false); musicPage.Visibility = Visibility.Collapsed; musicPage.SetStandalone(false); var root = (Grid)Content; if (musicPage.Parent == null) root.Children.Insert(root.Children.Count - 1, musicPage); }
        internal void ShowMusicInGameForVerification(IntPtr target) { if (!Program.Verification) throw new InvalidOperationException(); HideMusicOverlay(); musicReturnWindow = target; ShowMusicOverlay(); }
        private void UpdateMusicVisibility() { if (musicPage != null) musicPage.SetActive(musicGameHost != null ? musicGameHost.EffectiveVisible : musicOverlay != null && musicOverlay.IsVisible || musicPage.IsVisible && WindowState != WindowState.Minimized); }
        private void ShutdownMusic() { if (musicHotkey != null) musicHotkey.Dispose(); if (musicGameHost != null) { musicGameHost.Dispose(); musicGameHost = null; } if (musicPage != null) musicPage.Shutdown(); if (musicOverlay != null) musicOverlay.DisposeWindow(); }
    }
}
