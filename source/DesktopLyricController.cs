using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace RainStrap
{
    internal sealed class DesktopLyricController : IDisposable
    {
        private readonly Window parent;
        private readonly MusicPlayer player;
        private readonly Action saved;
        private readonly bool verification;
        private readonly DispatcherTimer timer;
        private bool disposed, closingWindow;
        private double lastPosition;
        private int lastIndex = -1;
        internal event Action StateChanged;
        internal DesktopLyricWindow Window { get; private set; }
        internal bool Running { get { return timer.IsEnabled; } }
        internal int Ticks { get; private set; }
        internal double Interval { get { return timer.Interval.TotalMilliseconds; } }
        internal DesktopLyricController(Window owner, MusicPlayer music, Action save, bool isVerification)
        {
            parent = owner; player = music; saved = save; verification = isVerification;
            timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
            timer.Tick += delegate { Ticks++; Refresh(true); };
            player.Changed += PlayerChanged;
            if (player.Preferences.DesktopLyrics.Enabled) Refresh(false);
        }
        private void PlayerChanged() { Refresh(false); }
        internal void Configure()
        {
            if (disposed) return;
            player.Preferences.DesktopLyrics.Validate();
            if (Window != null) { Window.ApplyAppearance(); Window.FitToScreen(); Window.UpdateLayout(); Window.Ink.ResetLayout(); }
            Refresh(false); saved(); Notify();
        }
        internal void SetEnabled(bool enabled)
        { player.Preferences.DesktopLyrics.Enabled = enabled; Configure(); }
        internal void SetLocked(bool locked)
        {
            if (Window != null) Window.SetLocked(locked);
            else { player.Preferences.DesktopLyrics.Locked = locked; saved(); Notify(); }
        }
        private void Notify() { if (StateChanged != null) StateChanged(); }
        private void OnWindowChanged() { saved(); Notify(); }
        internal void Refresh(bool animate)
        {
            if (disposed) return;
            var options = player.Preferences.DesktopLyrics;
            if (!options.Enabled) { timer.Stop(); CloseWindow(); return; }
            if (Window == null) {
                Window = new DesktopLyricWindow(parent, options, OnWindowChanged, verification);
                Window.Dismissed += delegate { SetEnabled(false); };
                Window.Closed += delegate {
                    if (closingWindow || disposed) return;
                    Window = null; options.Enabled = false; timer.Stop(); saved(); Notify();
                };
                Window.Show();
                Window.UpdateLayout();
            }
            double position = player.Position + player.Preferences.LyricOffset;
            int index = MusicLyrics.Find(player.Lyrics, position);
            var accent = parent.TryFindResource("PanelAccent") as SolidColorBrush;
            bool move = animate && player.Playing && Math.Abs(position - lastPosition) < 1.2 && index - lastIndex == 1;
            Window.Frame(player.Lyrics, index, position, player.Duration, accent == null ? Color.FromRgb(152, 193, 255) : accent.Color, parent.FontFamily, move);
            lastPosition = position; lastIndex = index;
            if (player.Playing && player.Lyrics.Count > 0) {
                double interval = Window.Ink.HasTimedWords || Window.Ink.Moving ? 1000.0 / options.FramesPerSecond :
                    index >= 0 ? Math.Max(50, Math.Min(1000, (DesktopLyricText.LineEnd(player.Lyrics, index, player.Duration) - position) * 1000)) : 250;
                timer.Interval = TimeSpan.FromMilliseconds(interval); if (!timer.IsEnabled) timer.Start();
            } else { timer.Stop(); Window.Ink.StopMotion(); }
        }
        private void CloseWindow()
        {
            if (Window == null) return;
            closingWindow = true; var view = Window; Window = null;
            try { view.Close(); } finally { closingWindow = false; }
        }
        public void Dispose()
        {
            if (disposed) return; disposed = true; timer.Stop(); player.Changed -= PlayerChanged; CloseWindow(); StateChanged = null;
        }
    }
}
