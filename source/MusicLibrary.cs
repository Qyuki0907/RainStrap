using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace RainStrap
{
    public sealed class MusicPlaylist
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public List<MusicTrack> Tracks { get; set; }
        internal string RemoteCover;
        public MusicPlaylist() { Id = Guid.NewGuid().ToString("N"); Name = "新歌单"; Tracks = new List<MusicTrack>(); }
        public override string ToString() { return Name; }
    }
    internal static class MusicLibrary
    {
        internal static void Validate(MusicPreferences prefs)
        {
            if (prefs.Playlists == null) prefs.Playlists = new List<MusicPlaylist>();
            if (prefs.Playlists.Count > 30 || prefs.LastTrackKey == null || prefs.LastTrackKey.Length > 9000 ||
                !DesktopLyricOptions.Finite(prefs.LastPosition) || prefs.LastPosition < 0 || prefs.LastPosition > 604800 ||
                !DesktopLyricOptions.Finite(prefs.LastDuration) || prefs.LastDuration < 0 || prefs.LastDuration > 604800) throw new InvalidDataException("音乐记忆或歌单设置超出范围。");
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase); int total = 0;
            foreach (var playlist in prefs.Playlists) {
                if (playlist == null || playlist.Id == null || !Regex.IsMatch(playlist.Id, "^[A-Za-z0-9_-]{1,64}$") || !ids.Add(playlist.Id) ||
                    String.IsNullOrWhiteSpace(playlist.Name) || playlist.Name.Length > 40 || !names.Add(playlist.Name.Trim()) || playlist.Tracks == null || playlist.Tracks.Count > 500) throw new InvalidDataException("歌单格式无效。");
                total += playlist.Tracks.Count;
            }
            if (total > 2500) throw new InvalidDataException("歌单总计最多保存 2500 首歌曲。");
            if (prefs.ActivePlaylistId == null || !ids.Contains(prefs.ActivePlaylistId)) prefs.ActivePlaylistId = prefs.Playlists.Count > 0 ? prefs.Playlists[0].Id : "";
        }
        internal static MusicPlaylist Create(MusicPreferences prefs, string name)
        {
            name = CheckName(prefs, name, null);
            if (prefs.Playlists.Count >= 30) throw new InvalidOperationException("最多创建 30 个歌单。");
            var value = new MusicPlaylist { Name = name }; prefs.Playlists.Add(value); prefs.ActivePlaylistId = value.Id; return value;
        }
        internal static void Rename(MusicPreferences prefs, MusicPlaylist playlist, string name) { playlist.Name = CheckName(prefs, name, playlist); }
        private static string CheckName(MusicPreferences prefs, string name, MusicPlaylist ignored)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0 || name.Length > 40 || name.Any(Char.IsControl)) throw new ArgumentException("歌单名称请输入 1–40 个字符。");
            if (prefs.Playlists.Any(item => item != ignored && item.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("已有同名歌单。");
            return name;
        }
        internal static MusicTrack Copy(MusicTrack track)
        {
            return new MusicTrack { Provider = track.Provider, Id = track.Id, Title = track.Title, Artist = track.Artist, Album = track.Album, AlbumId = track.AlbumId,
                AlbumAudioId = track.AlbumAudioId, Location = track.Location, Cover = track.Cover, CoverFile = track.CoverFile, LyricFile = track.LyricFile, Page = track.Page };
        }
        internal static int Add(MusicPreferences prefs, MusicPlaylist playlist, IEnumerable<MusicTrack> tracks)
        {
            var additions = tracks.Where(track => track != null).GroupBy(track => track.Key, StringComparer.OrdinalIgnoreCase).Select(group => group.First())
                .Where(track => !playlist.Tracks.Any(item => item.Key.Equals(track.Key, StringComparison.OrdinalIgnoreCase))).ToList();
            if (playlist.Tracks.Count + additions.Count > 500 || prefs.Playlists.Sum(item => item.Tracks.Count) + additions.Count > 2500) throw new InvalidOperationException("超过歌单容量：单歌单 500 首，总计 2500 首。");
            playlist.Tracks.AddRange(additions.Select(Copy)); return additions.Count;
        }
    }
}
