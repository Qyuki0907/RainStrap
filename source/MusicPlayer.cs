using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Threading;

namespace RainStrap
{
    internal sealed class MusicPlayer : IDisposable
    {
        internal readonly MusicPreferences Preferences;
        internal readonly List<LyricLine> Lyrics = new List<LyricLine>();
        internal event Action Changed;
        internal event Action<string> Message;
        internal MediaPlayer Media;
        internal int Index = -1;
        internal bool Playing, Loading, Opened;
        private bool disposed;
        private int generation;
        private CancellationTokenSource cancellation;
        private readonly Random random = new Random();
        private DispatcherTimer openingTimer;
        private MusicStreamRelay relay;
        private double pendingPosition, pendingDuration;
        internal MusicPlayer(MusicPreferences preferences) {
            Preferences = preferences;
            if (preferences.RememberPlayback && preferences.LastTrackKey.Length > 0) {
                Index = preferences.Queue.FindIndex(track => track.Key.Equals(preferences.LastTrackKey, StringComparison.OrdinalIgnoreCase));
                if (Index >= 0) { pendingPosition = preferences.LastPosition; pendingDuration = preferences.LastDuration; }
            }
            if (preferences.RememberPlayback && Index < 0 && preferences.Queue.Count > 0) Index = 0;
        }
        internal MusicTrack Current { get { return Index >= 0 && Index < Preferences.Queue.Count ? Preferences.Queue[Index] : null; } }
        internal double Duration { get { return Opened && Media != null && Media.NaturalDuration.HasTimeSpan ? Media.NaturalDuration.TimeSpan.TotalSeconds : pendingDuration; } }
        internal double Position { get { return Opened && Media != null ? Media.Position.TotalSeconds : pendingPosition; } }
        private void Notify() { if (Changed != null) Changed(); }
        private void Say(string value) { if (Message != null) Message(value); }
        internal Task Play(int index) { return PlayAt(index, 0); }
        internal Task PlayAll(IEnumerable<MusicTrack> tracks)
        {
            var queue = tracks.Take(501).Select(MusicLibrary.Copy).ToList();
            if (disposed || queue.Count == 0) return Task.FromResult(0);
            if (queue.Count > 500) throw new InvalidOperationException(L10n.T("播放队列最多 500 首。"));
            Preferences.Queue = queue;
            Preferences.Mode = "顺序";
            return Play(0);
        }
        private async Task PlayAt(int index, double resume)
        {
            if (disposed || index < 0 || index >= Preferences.Queue.Count) return;
            StopRequest(); int version = ++generation;
            var source = new CancellationTokenSource(TimeSpan.FromSeconds(45)); cancellation = source;
            Index = index; pendingPosition = resume; pendingDuration = 0; Playing = false; Loading = true; Opened = false; Lyrics.Clear(); CaptureMemory(); Notify(); Say("正在获取歌曲与歌词…");
            try {
                var resolved = await MusicNetwork.Resolve(Current, Preferences, source.Token);
                if (disposed || version != generation) { if (resolved.Relay != null) resolved.Relay.Dispose(); return; }
                relay = resolved.Relay;
                Lyrics.AddRange(MusicLyrics.Parse(resolved.Lyrics));
                var media = new MediaPlayer(); Media = media; media.Volume = Preferences.Volume / 100;
                media.MediaOpened += delegate {
                    if (disposed || Media != media) return;
                    StopOpeningTimer();
                    Loading = false; Opened = true; Playing = true;
                    double length = Duration;
                    if (resume > 0 && length > 0) media.Position = TimeSpan.FromSeconds(resume < length - 1 ? resume : 0);
                    media.Play(); CaptureMemory(); Notify(); Say("正在播放 · " + MusicAddress.Name(Current.Provider));
                };
                media.MediaEnded += async delegate {
                    if (disposed || Media != media) return;
                    Playing = false; int next = MusicOrder.Next(Preferences.Queue.Count, Index, Preferences.Mode, true, random);
                    if (next >= 0) await Play(next); else { pendingPosition = 0; pendingDuration = Duration; CaptureMemory(); media.Close(); Media = null; Opened = false; StopRelay(); Notify(); Say("队列播放完毕"); }
                };
                media.MediaFailed += delegate {
                    if (disposed || Media != media) return;
                    StopOpeningTimer();
                    Loading = false; Playing = false; Opened = false; media.Close(); Media = null; StopRelay(); Notify();
                    Say("无法播放：地址已失效、平台限制或系统不支持此编码。可导入本地歌曲，或打开官方页面。");
                };
                openingTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
                openingTimer.Tick += delegate { StopOpeningTimer(); if (Media != media || Opened || disposed) return; Media = null; media.Close(); StopRelay(); Loading = Playing = false; Notify(); Say("音频加载超时，请更换歌曲或检查音乐源。"); };
                openingTimer.Start(); media.Open(resolved.Audio); Notify();
            } catch (OperationCanceledException) { if (!disposed && version == generation) { Loading = false; Notify(); Say("获取歌曲超时，请检查网络或更换音乐源。"); } }
            catch (Exception error) { if (!disposed && version == generation) { StopOpeningTimer(); StopRelay(); if (Media != null) { var failed = Media; Media = null; failed.Close(); } Loading = Opened = Playing = false; Notify(); Say(error.Message); } }
            finally { if (cancellation == source) cancellation = null; source.Dispose(); }
        }
        internal async Task Toggle()
        {
            if (disposed) return;
            if (Media == null || !Opened) { if (!Loading && Preferences.Queue.Count > 0) await PlayAt(Index < 0 ? 0 : Index, pendingPosition); return; }
            Playing = !Playing; if (Playing) Media.Play(); else Media.Pause(); CaptureMemory(); Notify(); Say(Playing ? "正在播放 · " + MusicAddress.Name(Current.Provider) : "已暂停");
        }
        internal async Task Move(int direction)
        {
            int count = Preferences.Queue.Count; if (count == 0) return;
            int next = direction < 0 ? (Index <= 0 ? count - 1 : Index - 1) : MusicOrder.Next(count, Index, Preferences.Mode, false, random);
            await Play(next);
        }
        internal void Seek(double position) { if (Current == null || !DesktopLyricOptions.Finite(position)) return; pendingPosition = Math.Max(0, Math.Min(Duration > 0 ? Duration : position, position)); if (Opened && Media != null && Duration > 0) Media.Position = TimeSpan.FromSeconds(pendingPosition); CaptureMemory(); }
        internal void CaptureMemory()
        {
            if (!Preferences.RememberPlayback) { Preferences.LastTrackKey = ""; Preferences.LastPosition = Preferences.LastDuration = 0; return; }
            Preferences.LastTrackKey = Current == null ? "" : Current.Key;
            Preferences.LastPosition = Current == null ? 0 : Math.Min(604800, Math.Max(0, Position));
            Preferences.LastDuration = Current == null ? 0 : Math.Min(604800, Math.Max(0, Duration));
        }
        internal void Volume(double value) { Preferences.Volume = Math.Max(0, Math.Min(100, value)); if (Media != null) Media.Volume = Preferences.Volume / 100; }
        internal void Remove(int index)
        {
            if (index < 0 || index >= Preferences.Queue.Count) return;
            if (index == Index) { StopRequest(); generation++; Index = -1; pendingPosition = pendingDuration = 0; Lyrics.Clear(); }
            else if (index < Index) Index--;
            Preferences.Queue.RemoveAt(index); CaptureMemory(); Notify();
        }
        private void StopRequest()
        {
            StopOpeningTimer();
            if (cancellation != null) { cancellation.Cancel(); cancellation = null; }
            if (Media != null) { var previous = Media; Media = null; previous.Close(); }
            StopRelay();
            Playing = Opened = Loading = false;
        }
        private void StopOpeningTimer() { if (openingTimer != null) { openingTimer.Stop(); openingTimer = null; } }
        private void StopRelay() { if (relay != null) { relay.Dispose(); relay = null; } }
        public void Dispose() { if (disposed) return; disposed = true; generation++; StopRequest(); Changed = null; Message = null; }
    }
}
