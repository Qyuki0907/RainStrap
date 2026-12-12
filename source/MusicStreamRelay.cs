using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace RainStrap
{
    // The Windows media stack rejects some long signed URLs. Relay only the selected
    // platform stream over loopback, without storing the song or starting another process.
    internal sealed class MusicStreamRelay : IDisposable
    {
        private readonly TcpListener listener;
        private readonly CancellationTokenSource stop = new CancellationTokenSource();
        private readonly SemaphoreSlim slots = new SemaphoreSlim(4);
        private readonly Uri upstream;
        private readonly string path, referer;
        private int disposed;
        internal readonly Uri Address;
        internal MusicStreamRelay(Uri source, string extension = ".mp3", string referer = null)
        {
            upstream = MusicAddress.Media(source.AbsoluteUri);
            this.referer = referer;
            path = "/" + Guid.NewGuid().ToString("N") + extension;
            listener = new TcpListener(IPAddress.Loopback, 0); listener.Start(8);
            Address = new Uri("http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + path);
            Task.Run((Action)Accept);
        }
        private void Accept()
        {
            try {
                while (!stop.IsCancellationRequested) {
                    var client = listener.AcceptTcpClient();
                    if (!slots.Wait(0)) { client.Close(); continue; }
                    Task.Run(() => { try { Serve(client); } finally { slots.Release(); } });
                }
            } catch (SocketException) { } catch (ObjectDisposedException) { }
        }
        private void Serve(TcpClient client)
        {
            using (client)
            using (stop.Token.Register(client.Close)) {
                try {
                    client.ReceiveTimeout = 5000; client.SendTimeout = 12000;
                    using (var stream = client.GetStream()) {
                        // Read at most 16 KiB before accepting any request headers.
                        var header = new StringBuilder(); int last = 0;
                        while (header.Length < 16384) {
                            int next = stream.ReadByte(); if (next < 0) return; header.Append((char)next);
                            if (last == '\n' && next == '\r') { int final = stream.ReadByte(); if (final == '\n') break; return; } last = next;
                        }
                        if (header.Length >= 16384) return;
                        var rows = header.ToString().Split(new[] { "\r\n" }, StringSplitOptions.None); var first = rows[0].Split(' ');
                        if (first.Length != 3 || (first[0] != "GET" && first[0] != "HEAD") || first[1] != path) { Write(stream, "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"); return; }
                        var request = (HttpWebRequest)WebRequest.Create(upstream); request.Method = first[0]; request.Timeout = 12000; request.ReadWriteTimeout = 12000; request.UserAgent = "RainStrap/2.12"; request.Proxy = WebRequest.DefaultWebProxy;
                        if (referer != null)
                        {
                            request.Referer = referer;
                            request.AllowAutoRedirect = false;
                        }
                        foreach (string row in rows) {
                            if (!row.StartsWith("Range:", StringComparison.OrdinalIgnoreCase)) continue;
                            var match = Regex.Match(row.Substring(6).Trim(), @"^bytes=(\d{0,18})-(\d{0,18})$");
                            if (!match.Success) return; long from, to;
                            if (match.Groups[1].Length == 0) { if (!Int64.TryParse(match.Groups[2].Value, out to) || to <= 0) return; request.AddRange(-to); }
                            else { if (!Int64.TryParse(match.Groups[1].Value, out from)) return; if (match.Groups[2].Length == 0) request.AddRange(from); else { if (!Int64.TryParse(match.Groups[2].Value, out to) || to < from) return; request.AddRange(from, to); } }
                        }
                        using (stop.Token.Register(request.Abort))
                        using (var response = (HttpWebResponse)request.GetResponse()) {
                            string type = (response.ContentType ?? "").Split(';')[0].Trim();
                            if (!Regex.IsMatch(type, @"\Aaudio/[A-Za-z0-9.+_-]+\z", RegexOptions.IgnoreCase) ||
                                (response.StatusCode != HttpStatusCode.OK && response.StatusCode != HttpStatusCode.PartialContent))
                                throw new IOException("Not an audio response");
                            var prefix = new StringBuilder("HTTP/1.1 " + (int)response.StatusCode + " OK\r\nContent-Type: " + type + "\r\nAccept-Ranges: bytes\r\nConnection: close\r\n");
                            if (response.ContentLength >= 0) prefix.Append("Content-Length: " + response.ContentLength + "\r\n");
                            string range = response.Headers["Content-Range"]; if (range != null && Regex.IsMatch(range, @"^bytes \d+-\d+/(?:\d+|\*)$")) prefix.Append("Content-Range: " + range + "\r\n");
                            prefix.Append("\r\n"); Write(stream, prefix.ToString());
                            if (first[0] == "HEAD") return;
                            using (var audio = response.GetResponseStream()) { var block = new byte[32768]; int count; while (!stop.IsCancellationRequested && (count = audio.Read(block, 0, block.Length)) > 0) stream.Write(block, 0, count); }
                        }
                    }
                } catch (IOException) { } catch (WebException) { } catch (SocketException) { } catch (ObjectDisposedException) { }
            }
        }
        private static void Write(Stream stream, string value) { byte[] bytes = Encoding.ASCII.GetBytes(value); stream.Write(bytes, 0, bytes.Length); }
        public void Dispose() { if (Interlocked.Exchange(ref disposed, 1) != 0) return; stop.Cancel(); listener.Stop(); }
    }
}
