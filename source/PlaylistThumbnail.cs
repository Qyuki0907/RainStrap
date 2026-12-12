using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RainStrap
{
    internal sealed class PlaylistThumbnail : Image
    {
        private static readonly SemaphoreSlim downloads = new SemaphoreSlim(4);
        private static readonly Dictionary<string, BitmapSource> cache = new Dictionary<string, BitmapSource>(StringComparer.Ordinal);
        private CancellationTokenSource pending;

        public PlaylistThumbnail()
        {
            Stretch = Stretch.UniformToFill;
            SizeChanged += delegate { Clip = new RectangleGeometry(new Rect(RenderSize), 6, 6); };
            Loaded += delegate { LoadArtwork(); };
            DataContextChanged += delegate { if (IsLoaded) LoadArtwork(); };
            Unloaded += delegate { if (pending != null) pending.Cancel(); };
        }

        private static string CoverPath(string folder, string id)
        {
            return Path.Combine(folder, "Playlist Covers", id + ".png");
        }

        internal static void Import(string folder, string id, string image)
        {
            var file = new FileInfo(image);
            if (file.Length > 10 * 1024 * 1024) throw new InvalidDataException(L10n.T("封面图片不能超过 10 MB。"));
            BitmapSource thumbnail;
            using (var input = file.OpenRead()) thumbnail = Decode(input, 144);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(thumbnail));
            var path = CoverPath(folder, id);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string staged = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var output = File.Create(staged)) encoder.Save(output);
                if (File.Exists(path)) File.Replace(staged, path, null); else File.Move(staged, path);
            }
            finally { if (File.Exists(staged)) File.Delete(staged); }
        }

        private static BitmapSource Decode(Stream input, int width)
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = width;
            image.StreamSource = input;
            image.EndInit();
            image.Freeze();
            return image;
        }

        private async void LoadArtwork()
        {
            if (pending != null) pending.Cancel();
            Source = null;
            var playlist = DataContext as MusicPlaylist;
            var track = DataContext as MusicTrack;
            if (playlist == null && track == null) return;
            var request = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            pending = request;
            try
            {
                string local = playlist != null && String.IsNullOrWhiteSpace(playlist.RemoteCover) ? CoverPath((string)Tag, playlist.Id) :
                    track == null ? "" : !String.IsNullOrWhiteSpace(track.CoverFile) ? track.CoverFile : track.Cover;
                bool large = Parent is Grid && ((Grid)Parent).Name == "MusicPlaylistArtwork";
                int width = large ? 240 : 80;
                if (File.Exists(local))
                {
                    using (var input = File.OpenRead(local)) Source = Decode(input, width);
                    return;
                }
                string address = playlist != null ? playlist.RemoteCover : track.Cover;
                Uri uri;
                if (!Uri.TryCreate(address, UriKind.Absolute, out uri) || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
                    (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)) return;
                bool netease = uri.Host.EndsWith(".music.126.net", StringComparison.Ordinal);
                if (!netease && uri.Host != "y.gtimg.cn" && !uri.Host.EndsWith(".kugou.com", StringComparison.Ordinal)) return;
                var cover = new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 };
                if (netease) cover.Query = "param=" + width + "y" + width;
                if (uri.Host == "y.gtimg.cn") cover.Path = cover.Path.Replace("T002R500x500", "T002R90x90");
                string key = cover.Uri.AbsoluteUri;
                BitmapSource image;
                if (cache.TryGetValue(key, out image)) { Source = image; return; }
                await downloads.WaitAsync(request.Token);
                try
                {
                    if (!cache.TryGetValue(key, out image))
                    {
                        byte[] data = await MusicNetwork.Bytes(cover.Uri, request.Token, 512 * 1024);
                        using (var input = new MemoryStream(data)) image = Decode(input, width);
                        if (cache.Count >= 128) cache.Clear();
                        cache[key] = image;
                    }
                }
                finally { downloads.Release(); }
                if (!request.IsCancellationRequested && pending == request) Source = image;
            }
            catch (Exception) { }
            finally { if (pending == request) pending = null; request.Dispose(); }
        }
    }
}
