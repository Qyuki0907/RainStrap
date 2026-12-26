// Asset type IDs and heartbeat transformations reference Voidstrap v1.1.3.7 (MIT).
// Network, routing, cache and lifetime code below are independently implemented.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace RainStrap
{
    internal static class AssetWarpCertificate
    {
        private const string Subject = "CN=Rain Strap Asset Warp";
        private static readonly string Record = Path.Combine(AppPaths.RainStrapData, "assetwarp-certificate.txt");
        internal static X509Certificate2 Create(bool persist)
        {
            using (var rsa = RSA.Create()) {
                rsa.KeySize = 2048;
                var request = new CertificateRequest(Subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                var names = new SubjectAlternativeNameBuilder(); foreach (string host in AssetWarpRouting.Hosts) names.AddDnsName(host);
                request.CertificateExtensions.Add(names.Build());
                request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
                request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, false));
                using (var certificate = request.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddYears(1))) {
                    string password = Guid.NewGuid().ToString("N"); byte[] pfx = certificate.Export(X509ContentType.Pfx, password);
                    try { return new X509Certificate2(pfx, password, X509KeyStorageFlags.UserKeySet | (persist ? X509KeyStorageFlags.PersistKeySet : X509KeyStorageFlags.DefaultKeySet)); }
                    finally { Array.Clear(pfx, 0, pfx.Length); }
                }
            }
        }
        internal static X509Certificate2 GetOrCreate()
        {
            if (File.Exists(Record)) {
                string thumb = File.ReadAllText(Record).Trim();
                if (!Regex.IsMatch(thumb, "^[0-9A-Fa-f]{40}$")) throw new InvalidDataException("代理证书记录无效，请先移除代理证书。");
                using (var store = new X509Store(StoreName.My, StoreLocation.CurrentUser)) {
                    store.Open(OpenFlags.ReadOnly); var matches = store.Certificates.Find(X509FindType.FindByThumbprint, thumb, false);
                    if (matches.Count > 0 && matches[0].HasPrivateKey && matches[0].NotAfter > DateTime.Now.AddDays(1) && matches[0].Subject == Subject) { Trust(matches[0]); return matches[0]; }
                }
                Remove();
            }
            var created = Create(true);
            Directory.CreateDirectory(AppPaths.RainStrapData); File.WriteAllText(Record, created.Thumbprint);
            using (var store = new X509Store(StoreName.My, StoreLocation.CurrentUser)) { store.Open(OpenFlags.ReadWrite); store.Add(created); }
            Trust(created); return created;
        }
        private static void Trust(X509Certificate2 certificate) { using (var store = new X509Store(StoreName.Root, StoreLocation.CurrentUser)) { store.Open(OpenFlags.ReadWrite); store.Add(new X509Certificate2(certificate.RawData)); } }
        internal static void Remove()
        {
            if (!File.Exists(Record)) return; string thumb = File.ReadAllText(Record).Trim(); if (!Regex.IsMatch(thumb, "^[0-9A-Fa-f]{40}$")) throw new InvalidDataException("代理证书标识损坏，未删除任何证书。");
            foreach (var location in new[] { StoreName.Root, StoreName.My }) using (var store = new X509Store(location, StoreLocation.CurrentUser)) { store.Open(OpenFlags.ReadWrite); foreach (var certificate in store.Certificates.Find(X509FindType.FindByThumbprint, thumb, false)) if (certificate.Subject == Subject) store.Remove(certificate); }
            File.Delete(Record);
        }
    }
    internal static class AssetWarpRouting
    {
        [DllImport("dnsapi.dll", SetLastError = true)] private static extern bool DnsFlushResolverCache();
        internal static readonly string[] Hosts = { "assetdelivery.roblox.com", "contentdelivery.roblox.com", "apis.roblox.com" };
        internal const string Marker = "# RainStrap AssetWarp route ";
        internal static string Ready(int pid, long ticks) { return Path.Combine(AppPaths.RainStrapData, "assetwarp-route-" + pid + "-" + ticks + ".txt"); }
        internal static string RemoveOwnLines(string text)
        {
            return RemoveLines(text, line => Regex.IsMatch(line, "^" + Regex.Escape(Marker) + "[0-9]+-[0-9]+$") || Hosts.Any(host => Regex.IsMatch(line, "^127\\.0\\.0\\.1[ \\t]+" + Regex.Escape(host) + "[ \\t]+# RainStrap AssetWarp [0-9]+-[0-9]+[ \\t]*$", RegexOptions.CultureInvariant)));
        }
        private static string RemoveLines(string text, Func<string, bool> remove) { return Regex.Replace(text, "[^\\r\\n]*(?:\\r\\n|\\r|\\n|$)", match => remove(match.Value.TrimEnd('\r', '\n')) ? "" : match.Value); }
        internal static void EditHosts(string path, Func<string, string> transform)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("hosts 不能是链接文件。");
            using (var output = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read)) {
                string original; using (var reader = new StreamReader(output, Encoding.UTF8, true, 1024, true)) original = reader.ReadToEnd();
                byte[] bytes = new UTF8Encoding(false).GetBytes(transform(original)); output.Position = 0; output.Write(bytes, 0, bytes.Length); output.SetLength(bytes.Length); output.Flush(true);
            }
        }
        internal static string RemoveSession(string text, string suffix)
        {
            return RemoveLines(text, line => line == Marker + suffix || Hosts.Any(host => line == "127.0.0.1 " + host + " # RainStrap AssetWarp " + suffix));
        }
        internal static int Helper(string[] args)
        {
            int pid; long ticks;
            if (args.Length != 4 || !Int32.TryParse(args[1], out pid) || !Int64.TryParse(args[2], out ticks) || (args[3] != "0" && args[3] != "1" && args[3] != "restore")) return 1;
            Process parent; try { parent = Process.GetProcessById(pid); if (parent.StartTime.ToUniversalTime().Ticks != ticks || !Path.GetFullPath(parent.MainModule.FileName).Equals(Path.GetFullPath(System.Reflection.Assembly.GetExecutingAssembly().Location), StringComparison.OrdinalIgnoreCase)) { parent.Dispose(); return 1; } } catch { return 1; }
            string ready = Ready(pid, ticks); string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts"); string suffix = pid + "-" + ticks; string eventName = "Local\\RainStrapAssetWarpStop-" + suffix;
            using (parent) using (var gate = new Mutex(false, "Local\\RainStrapAssetWarpRouting")) {
                bool locked; try { locked = gate.WaitOne(0); } catch (AbandonedMutexException) { locked = true; }
                if (!locked) { Directory.CreateDirectory(AppPaths.RainStrapData); File.WriteAllText(ready, "ERROR 另一个资源代理正在管理路由。"); return 1; }
                bool installed = false; string priorText = null, installedText = null;
                try {
                    if (args[3] == "restore") { EditHosts(path, RemoveOwnLines); DnsFlushResolverCache(); Directory.CreateDirectory(AppPaths.RainStrapData); File.WriteAllText(ready, "RESTORED"); return 0; }
                    if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("hosts 不能是链接文件。");
                    string original = File.ReadAllText(path); string cleaned = RemoveOwnLines(original); var hosts = args[3] == "1" ? Hosts : Hosts.Take(2).ToArray();
                    string section = "\n" + Marker + suffix + "\n" + String.Join("\n", hosts.Select(host => "127.0.0.1 " + host + " # RainStrap AssetWarp " + suffix)) + "\n";
                    priorText = cleaned; installedText = cleaned + section;
                    EditHosts(path, delegate(string current) { if (current != original) throw new IOException("hosts 已被其他程序更改，请重试。"); return cleaned + section; });
                    installed = true; DnsFlushResolverCache(); Directory.CreateDirectory(AppPaths.RainStrapData); File.WriteAllText(ready, "READY");
                    using (var stop = EventWaitHandle.OpenExisting(eventName)) { while (!parent.HasExited && !stop.WaitOne(250)) { } }
                    return 0;
                } catch (Exception error) { try { File.WriteAllText(ready, "ERROR " + error.Message); } catch { } return 1; }
                finally {
                    if (installed) {
                        try { EditHosts(path, text => text == installedText ? priorText : RemoveSession(text, suffix)); DnsFlushResolverCache(); File.WriteAllText(ready, "RESTORED"); }
                        catch (Exception error) { try { File.WriteAllText(ready, "RESTORE_ERROR " + error.Message); } catch { } }
                    }
                    gate.ReleaseMutex();
                }
            }
        }
        internal static async Task<string> RestoreAsync()
        {
            using (var parent = Process.GetCurrentProcess()) {
                long ticks = parent.StartTime.ToUniversalTime().Ticks; string ready = Ready(parent.Id, ticks); if (File.Exists(ready)) File.Delete(ready);
                using (var helper = Process.Start(new ProcessStartInfo(AppPaths.LauncherExecutable, "--assetwarp-route " + parent.Id + " " + ticks + " restore") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden })) {
                    if (helper == null) throw new IOException("无法启动路由恢复助手。"); await Task.Run(() => helper.WaitForExit());
                    string status = File.Exists(ready) ? File.ReadAllText(ready) : "未收到恢复结果"; if (helper.ExitCode != 0 || status != "RESTORED") throw new IOException(status);
                    return "已清理 Rain Strap 旧资源路由，并刷新 DNS 缓存。";
                }
            }
        }
    }
    internal sealed class AssetCacheItem
    {
        public string Key { get; set; } public string Hash { get; set; } public string ContentType { get; set; } public long Length { get; set; } public string Place { get; set; }
    }
    internal static class AssetWarpCache
    {
        internal static string Root = Path.Combine(AppPaths.RainStrapData, "AssetWarpCache");
        private static readonly object Gate = new object();
        internal static string Key(string text) { using (var hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "").ToLowerInvariant(); }
        private static string Hash(byte[] bytes) { using (var hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
        private static void Ensure()
        {
            ClientInstallStore.AssertNoLinks(Root); string marker = Path.Combine(Root, ".rainstrap-cache");
            if (!File.Exists(marker)) { if (Directory.Exists(Root) && Directory.EnumerateFileSystemEntries(Root).Any()) throw new IOException("缓存目录已被其他文件占用。"); Directory.CreateDirectory(Root); File.WriteAllText(marker, "RainStrapAssetCache/v1"); }
            if ((File.GetAttributes(marker) & FileAttributes.ReparsePoint) != 0 || File.ReadAllText(marker) != "RainStrapAssetCache/v1") throw new IOException("缓存目录标记无效。");
            ClientInstallStore.AssertNoLinks(Path.Combine(Root, "Data")); Directory.CreateDirectory(Path.Combine(Root, "Data"));
        }
        internal static void Save(string key, byte[] data, string contentType, string place, int limitGB)
        {
            if (!Regex.IsMatch(key, "^[a-f0-9]{64}$") || data.Length > AssetHttp.MaximumBody || contentType.IndexOfAny(new[] { '\r', '\n' }) >= 0) throw new InvalidDataException("缓存内容无效。");
            lock (Gate) {
                Ensure(); string path = Path.Combine(Root, "Data", key); ClientInstallStore.AssertNoLinks(Path.GetDirectoryName(path));
                foreach (string file in new[] { path + ".bin", path + ".json" }) if (File.Exists(file) && (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) throw new IOException("缓存包含链接文件。");
                File.WriteAllBytes(path + ".bin", data); File.WriteAllText(path + ".json", new JavaScriptSerializer().Serialize(new AssetCacheItem { Key = key, Hash = Hash(data), Length = data.Length, ContentType = contentType, Place = Regex.IsMatch(place ?? "", "^[0-9]{1,20}$") ? place : "0" }));
                var files = new DirectoryInfo(Path.Combine(Root, "Data")).GetFiles("*.bin").OrderBy(x => x.LastWriteTimeUtc).ToArray(); long length = files.Sum(x => x.Length), maximum = (long)limitGB * 1073741824;
                foreach (var file in files) { if (length <= maximum) break; if ((file.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("缓存包含链接文件。"); length -= file.Length; File.Delete(file.FullName); string metadata = Path.ChangeExtension(file.FullName, ".json"); if (File.Exists(metadata)) File.Delete(metadata); }
            }
        }
        internal static bool Read(string key, out byte[] data, out string contentType)
        {
            data = null; contentType = "application/octet-stream"; if (!Regex.IsMatch(key, "^[a-f0-9]{64}$")) return false;
            lock (Gate) {
                Ensure(); string path = Path.Combine(Root, "Data", key); if (!File.Exists(path + ".json") || !File.Exists(path + ".bin")) return false;
                foreach (string file in new[] { path + ".json", path + ".bin" }) if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) throw new IOException("缓存包含链接文件。");
                if (new FileInfo(path + ".json").Length > 16384 || new FileInfo(path + ".bin").Length > AssetHttp.MaximumBody) return false;
                var item = new JavaScriptSerializer().Deserialize<AssetCacheItem>(File.ReadAllText(path + ".json")); if (item == null || item.Key != key || item.ContentType == null || item.ContentType.IndexOfAny(new[] { '\r', '\n' }) >= 0) return false;
                data = File.ReadAllBytes(path + ".bin"); if (data.LongLength != item.Length || Hash(data) != item.Hash) { data = null; return false; } contentType = item.ContentType; File.SetLastWriteTimeUtc(path + ".bin", DateTime.UtcNow); return true;
            }
        }
        internal static void Warm(CancellationToken cancel)
        {
            string[] files; lock (Gate) { Ensure(); files = new DirectoryInfo(Path.Combine(Root, "Data")).GetFiles("*.bin").OrderByDescending(x => x.LastWriteTimeUtc).Take(32).Select(x => x.FullName).ToArray(); }
            var buffer = new byte[131072]; long readTotal = 0;
            foreach (string file in files) { cancel.ThrowIfCancellationRequested(); if (readTotal > 268435456) break; if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) continue; using (var input = File.OpenRead(file)) { int read; while ((read = input.Read(buffer, 0, buffer.Length)) > 0) { cancel.ThrowIfCancellationRequested(); readTotal += read; } } }
        }
        internal static void Clear() { lock (Gate) { Ensure(); ClientInstallStore.DeleteOwnedTree(Root, Path.Combine(Root, "Data")); } }
    }
    internal sealed class AssetHttp
    {
        internal const int MaximumBody = 50331648;
        internal string First;
        internal Dictionary<string, string> Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<KeyValuePair<string, string>> extraHeaders = new List<KeyValuePair<string, string>>();
        internal byte[] Body = new byte[0];
        internal string Get(string name) { string value; return Headers.TryGetValue(name, out value) ? value : ""; }
        private static string Line(Stream stream, int maximum)
        {
            var bytes = new List<byte>(); int value;
            while ((value = stream.ReadByte()) >= 0) { bytes.Add((byte)value); if (bytes.Count > maximum) throw new InvalidDataException("HTTP 行超过限制。"); if (value == 10) return Encoding.ASCII.GetString(bytes.ToArray()).TrimEnd('\r', '\n'); }
            if (bytes.Count > 0) throw new EndOfStreamException(); return null;
        }
        private static byte[] Exactly(Stream stream, int count) { byte[] bytes = new byte[count]; int total = 0, read; while (total < count && (read = stream.Read(bytes, total, count - total)) > 0) total += read; if (total != count) throw new EndOfStreamException(); return bytes; }
        internal static AssetHttp Read(Stream stream, bool response) { return Read(stream, response, false); }
        internal static AssetHttp Read(Stream stream, bool response, bool head)
        {
            var message = new AssetHttp(); message.First = Line(stream, 8192); if (message.First == null) return null; int total = message.First.Length;
            while (true) { string line = Line(stream, 8192); if (line == null) throw new EndOfStreamException(); total += line.Length; if (total > 65536) throw new InvalidDataException("HTTP 头超过限制。"); if (line.Length == 0) break; int colon = line.IndexOf(':'); if (colon <= 0) throw new InvalidDataException("HTTP 头无效。"); string name = line.Substring(0, colon), value = line.Substring(colon + 1).Trim(); if (!Regex.IsMatch(name, "^[!#$%&'*+.^_`|~0-9A-Za-z-]+$") || value.Any(x => Char.IsControl(x) && x != '\t')) throw new InvalidDataException("HTTP 头包含无效字符。"); if (message.Headers.ContainsKey(name)) { if (!response || name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase) || name.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("HTTP 分帧头重复。"); if (name.Equals("Set-Cookie", StringComparison.OrdinalIgnoreCase)) message.extraHeaders.Add(new KeyValuePair<string, string>(name, value)); else message.Headers[name] += ", " + value; } else message.Headers[name] = value; }
            if (!response && message.Get("Expect").Equals("100-continue", StringComparison.OrdinalIgnoreCase)) { byte[] interim = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n"); stream.Write(interim, 0, interim.Length); stream.Flush(); }
            if (response && (head || message.First.Contains(" 204 ") || message.First.Contains(" 304 ") || Regex.IsMatch(message.First, "^HTTP/1[.][01] 1[0-9][0-9] "))) return message;
            long length;
            if (message.Get("Transfer-Encoding").Length > 0) {
                if (!message.Get("Transfer-Encoding").Equals("chunked", StringComparison.OrdinalIgnoreCase) || message.Get("Content-Length").Length > 0) throw new InvalidDataException("不支持的 HTTP 编码。");
                using (var body = new MemoryStream()) { while (true) { string line = Line(stream, 8192); int size; if (line == null || !Int32.TryParse(line.Split(';')[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out size) || size < 0 || size > MaximumBody - body.Length) throw new InvalidDataException("HTTP 块无效。"); if (size == 0) { int trailers = 0; while ((line = Line(stream, 8192)) != "") { if (line == null || (trailers += line.Length) > 65536) throw new InvalidDataException("HTTP 尾部无效。"); } break; } byte[] chunk = Exactly(stream, size); body.Write(chunk, 0, chunk.Length); if (Line(stream, 2) != "") throw new InvalidDataException("HTTP 块分隔错误。"); } message.Body = body.ToArray(); }
            } else if (message.Get("Content-Length").Length > 0) { if (!Int64.TryParse(message.Get("Content-Length"), out length) || length < 0 || length > MaximumBody) throw new InvalidDataException("资源响应超过限制。"); message.Body = Exactly(stream, (int)length); }
            else if (response && !message.First.Contains(" 204 ") && !message.First.Contains(" 304 ")) using (var body = new MemoryStream()) { byte[] buffer = new byte[65536]; int read; while ((read = stream.Read(buffer, 0, buffer.Length)) > 0) { if (body.Length + read > MaximumBody) throw new InvalidDataException("资源响应超过限制。"); body.Write(buffer, 0, read); } message.Body = body.ToArray(); }
            message.Headers.Remove("Transfer-Encoding"); return message;
        }
        internal void Write(Stream stream, bool headOnly)
        {
            Headers.Remove("Transfer-Encoding"); Headers.Remove("Expect"); if (!headOnly || Get("Content-Length").Length == 0) Headers["Content-Length"] = Body.Length.ToString(CultureInfo.InvariantCulture); Headers["Connection"] = "close";
            foreach (string header in new[] { "Proxy-Connection", "Keep-Alive", "TE", "Trailer", "Upgrade" }) Headers.Remove(header);
            string head = First + "\r\n" + String.Join("\r\n", Headers.Concat(extraHeaders).Select(x => x.Key + ": " + x.Value)) + "\r\n\r\n"; byte[] bytes = Encoding.ASCII.GetBytes(head); stream.Write(bytes, 0, bytes.Length); if (!headOnly) stream.Write(Body, 0, Body.Length); stream.Flush();
        }
        internal static AssetHttp Json(byte[] body) { var output = new AssetHttp { First = "HTTP/1.1 200 OK", Body = body }; output.Headers["Content-Type"] = "application/json"; output.Headers["Cache-Control"] = "no-store"; return output; }
    }
    internal sealed class AssetWarpRuntime : IDisposable
    {
        private readonly AssetWarpOptions options;
        private readonly CancellationTokenSource cancel = new CancellationTokenSource();
        private readonly Dictionary<string, IPAddress[]> addresses = new Dictionary<string, IPAddress[]>(StringComparer.OrdinalIgnoreCase);
        private readonly SemaphoreSlim slots = new SemaphoreSlim(4);
        private readonly List<TcpClient> clients = new List<TcpClient>();
        private readonly HashSet<string> warming = new HashSet<string>(StringComparer.Ordinal);
        private readonly SemaphoreSlim warmSlots = new SemaphoreSlim(2);
        private TcpListener listener;
        private X509Certificate2 certificate;
        private EventWaitHandle stopEvent;
        private Process routeHelper;
        private string readyPath;
        private bool disposed;
        internal string StopStatus { get; private set; }
        private long requestCount, failureCount;
        private string lastError = "";
        internal string LiveStatus { get { return "代理运行中 · 请求 " + Interlocked.Read(ref requestCount) + " · 失败 " + Interlocked.Read(ref failureCount) + (String.IsNullOrEmpty(lastError) ? "" : " · " + lastError); } }
        internal static string ProbeUpstream()
        {
            using (var runtime = new AssetWarpRuntime(new AssetWarpOptions())) {
                const string host = "assetdelivery.roblox.com"; runtime.addresses[host] = Dns.GetHostAddresses(host).Where(x => !IPAddress.IsLoopback(x)).ToArray();
                var request = new AssetHttp { First = "POST /v1/assets/batch HTTP/1.1", Body = Encoding.UTF8.GetBytes("[]") }; request.Headers["Host"] = host; request.Headers["Content-Type"] = "application/json"; request.Headers["Accept-Encoding"] = "identity";
                var response = runtime.Forward(host, request, false); if (!response.First.StartsWith("HTTP/1.1 ", StringComparison.Ordinal)) throw new IOException("上游返回格式无法处理。"); return response.First + "，响应 " + response.Body.Length + " 字节（空资源请求，无凭据）。";
            }
        }
        internal AssetWarpRuntime(AssetWarpOptions settings) { options = new JavaScriptSerializer().Deserialize<AssetWarpOptions>(new JavaScriptSerializer().Serialize(settings)); options.Validate(); }
        internal void Start()
        {
            if (!options.Enabled) throw new InvalidOperationException("资源代理未启用。");
            foreach (string host in options.Presence == "Off" ? AssetWarpRouting.Hosts.Take(2) : AssetWarpRouting.Hosts) { var found = Dns.GetHostAddresses(host).Where(x => !IPAddress.IsLoopback(x)).ToArray(); if (found.Length == 0) throw new IOException("上游 DNS 无效或存在未恢复的旧路由。"); addresses[host] = found; }
            listener = new TcpListener(IPAddress.Loopback, 443); listener.Server.ExclusiveAddressUse = true; listener.Start(32);
            certificate = AssetWarpCertificate.GetOrCreate();
            var parent = Process.GetCurrentProcess(); long ticks = parent.StartTime.ToUniversalTime().Ticks; string suffix = parent.Id + "-" + ticks; string ready = AssetWarpRouting.Ready(parent.Id, ticks); readyPath = ready;
            stopEvent = new EventWaitHandle(false, EventResetMode.ManualReset, "Local\\RainStrapAssetWarpStop-" + suffix);
            if (File.Exists(ready)) File.Delete(ready);
            routeHelper = Process.Start(new ProcessStartInfo(AppPaths.LauncherExecutable, "--assetwarp-route " + parent.Id + " " + ticks + " " + (options.Presence == "Off" ? "0" : "1")) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
            if (routeHelper == null) throw new IOException("无法启动路由恢复助手。");
            var watch = Stopwatch.StartNew(); while (!File.Exists(ready) && !routeHelper.HasExited && watch.ElapsedMilliseconds < 20000) { cancel.Token.ThrowIfCancellationRequested(); Thread.Sleep(100); }
            string status = File.Exists(ready) ? File.ReadAllText(ready) : "路由助手未能就绪。"; if (status != "READY") throw new IOException(status);
            Task.Run((Action)Accept);
            if (options.Preload && options.PreloadRecent) Task.Run(delegate { try { AssetWarpCache.Warm(cancel.Token); } catch { } });
            if (options.Preload && options.PreloadAvatar && options.AvatarUserId.Length > 0) Task.Run((Action)PreloadAvatar);
        }
        private void Accept()
        {
            while (!cancel.IsCancellationRequested) {
                TcpClient client; try { client = listener.AcceptTcpClient(); } catch { break; }
                if (!slots.Wait(0)) { client.Close(); continue; }
                lock (clients) clients.Add(client);
                Task.Run(delegate { try { Handle(client); Interlocked.Increment(ref requestCount); } catch (Exception error) { if (!cancel.IsCancellationRequested) { Interlocked.Increment(ref failureCount); lastError = error.Message.Length > 180 ? error.Message.Substring(0, 180) : error.Message; } } finally { lock (clients) clients.Remove(client); client.Close(); slots.Release(); } });
            }
        }
        private void Handle(TcpClient client)
        {
            client.ReceiveTimeout = 20000; client.SendTimeout = 20000;
            using (var tls = new SslStream(client.GetStream(), false)) { tls.ReadTimeout = 20000; tls.WriteTimeout = 20000; tls.AuthenticateAsServer(certificate, false, SslProtocols.Tls12, false);
                using (var local = new BufferedStream(tls, 16384)) {
                    var request = AssetHttp.Read(local, false); if (request == null) return; string[] first = request.First.Split(' '); if (first.Length != 3 || (first[0] != "GET" && first[0] != "POST" && first[0] != "HEAD")) throw new InvalidDataException("代理仅允许资源 GET / POST / HEAD。");
                    string host = request.Get("Host").ToLowerInvariant(); if (host.EndsWith(":443", StringComparison.Ordinal)) host = host.Substring(0, host.Length - 4); if (!addresses.ContainsKey(host)) throw new InvalidDataException("代理不接受此主机。"); string path = first[1]; if (!path.StartsWith("/", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal)) throw new InvalidDataException("资源路径无效。");
                    const string cachePrefix = "/rainstrap-cache/";
                    if (path.StartsWith(cachePrefix, StringComparison.Ordinal)) { byte[] data; string type; if (AssetWarpCache.Read(path.Substring(cachePrefix.Length), out data, out type)) { var response = AssetHttp.Json(data); response.Headers["Content-Type"] = type; response.Write(local, first[0] == "HEAD"); return; } throw new IOException("预加载缓存缺失。"); }
                    if (host == "apis.roblox.com" && first[0] == "POST" && options.Presence != "Off") {
                        if (path.Contains("/user-heartbeats-api/action-report") || (options.Presence == "Offline" && path.Contains("/user-heartbeats-api/pulse"))) { AssetHttp.Json(Encoding.UTF8.GetBytes("{}")).Write(local, false); return; }
                        if (path.Contains("/user-heartbeats-api/pulse")) request.Body = TransformPresence(request.Body, options.Presence);
                    }
                    if (host == "assetdelivery.roblox.com" && path.StartsWith("/v1/assets/batch", StringComparison.Ordinal) && first[0] == "POST") request.Body = FilterBatch(request.Body, options);
                    request.Headers["Accept-Encoding"] = "identity"; request.Headers.Remove("Proxy-Authorization"); var upstream = Forward(host, request, first[0] == "HEAD");
                    if (options.Preload && host == "assetdelivery.roblox.com" && path.StartsWith("/v1/assets/batch", StringComparison.Ordinal) && upstream.First.Contains(" 200 ") && upstream.Get("Content-Encoding").Length == 0) {
                        string place = request.Get("Roblox-Place-Id"); upstream.Body = RewriteBatch(upstream.Body, place); upstream.Headers.Remove("ETag"); upstream.Headers.Remove("Content-MD5");
                    }
                    upstream.Write(local, first[0] == "HEAD");
                }
            }
        }
        private AssetHttp Forward(string host, AssetHttp request, bool head)
        {
            Exception failure = null;
            foreach (var address in addresses[host]) {
                cancel.Token.ThrowIfCancellationRequested();
                try {
                    using (var client = new TcpClient(address.AddressFamily)) using (cancel.Token.Register(client.Close)) {
                        var connect = client.ConnectAsync(address, 443); if (!connect.Wait(10000)) throw new IOException("上游连接超时。"); connect.GetAwaiter().GetResult(); client.ReceiveTimeout = 20000; client.SendTimeout = 20000;
                        using (var tls = new SslStream(client.GetStream(), false)) { tls.ReadTimeout = 20000; tls.WriteTimeout = 20000; tls.AuthenticateAsClient(host, null, SslProtocols.Tls12, true); request.Write(tls, false); using (var stream = new BufferedStream(tls, 16384)) { AssetHttp response; do { response = AssetHttp.Read(stream, true, head); if (response == null) throw new EndOfStreamException(); } while (Regex.IsMatch(response.First, "^HTTP/1[.][01] 1[0-9][0-9] ")); return response; } }
                    }
                } catch (Exception error) { failure = error; }
            }
            throw new IOException("无法连接 Roblox 资源上游。", failure);
        }
        internal static byte[] FilterBatch(byte[] body, AssetWarpOptions options)
        {
            try {
            var json = new JavaScriptSerializer { MaxJsonLength = AssetHttp.MaximumBody }; var entries = json.DeserializeObject(Encoding.UTF8.GetString(body)) as object[]; if (entries == null) return body;
            var filtered = entries.Where(item => { var entry = item as IDictionary<string, object>; if (entry == null) return true; object id, name; entry.TryGetValue("assetTypeId", out id); entry.TryGetValue("assetType", out name); return !options.Remove(Convert.ToString(id), Convert.ToString(name)); }).ToArray(); return Encoding.UTF8.GetBytes(json.Serialize(filtered));
            } catch (ArgumentException) { return body; } catch (InvalidOperationException) { return body; }
        }
        internal static byte[] TransformPresence(byte[] body, string mode)
        {
            try {
            var json = new JavaScriptSerializer(); var root = json.DeserializeObject(Encoding.UTF8.GetString(body)) as IDictionary<string, object>; if (root == null) return body;
            string key = root.Keys.FirstOrDefault(x => x.Equals("SessionInfo", StringComparison.OrdinalIgnoreCase)) ?? "SessionInfo"; object raw; var info = root.TryGetValue(key, out raw) ? raw as IDictionary<string, object> : null; if (info == null) { info = new Dictionary<string, object>(); root[key] = info; }
            foreach (var field in new[] { "ClientType", "Location" }) { string existing = info.Keys.FirstOrDefault(x => x.Equals(field, StringComparison.OrdinalIgnoreCase)) ?? (Char.IsLower(key[0]) ? Char.ToLowerInvariant(field[0]) + field.Substring(1) : field); info[existing] = mode == "Studio" ? "Studio" : field == "ClientType" ? "Player" : "Website"; }
            string sessionKey = info.Keys.FirstOrDefault(x => x.Equals("SessionId", StringComparison.OrdinalIgnoreCase)) ?? (Char.IsLower(key[0]) ? "sessionId" : "SessionId"); if (!info.ContainsKey(sessionKey)) info[sessionKey] = Guid.NewGuid().ToString();
            return Encoding.UTF8.GetBytes(json.Serialize(root));
            } catch (ArgumentException) { return body; } catch (InvalidOperationException) { return body; }
        }
        internal static bool PublicCdn(string url)
        {
            Uri uri; return Uri.TryCreate(url, UriKind.Absolute, out uri) && uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0 && uri.Host.EndsWith(".rbxcdn.com", StringComparison.OrdinalIgnoreCase);
        }
        private byte[] RewriteBatch(byte[] body, string place)
        {
            var json = new JavaScriptSerializer { MaxJsonLength = AssetHttp.MaximumBody }; var array = json.DeserializeObject(Encoding.UTF8.GetString(body)) as object[]; if (array == null || array.Length > 200) return body;
            foreach (var item in array) {
                cancel.Token.ThrowIfCancellationRequested(); var entry = item as IDictionary<string, object>; object value; if (entry == null || !entry.TryGetValue("location", out value) || !(value is string) || !PublicCdn((string)value)) continue;
                string url = (string)value, key = AssetWarpCache.Key(url); byte[] data; string type;
                try {
                    if (AssetWarpCache.Read(key, out data, out type)) entry["location"] = "https://assetdelivery.roblox.com/rainstrap-cache/" + key;
                    else QueueWarm(url, key, place);
                } catch (OperationCanceledException) { throw; } catch (Exception) { /* Keep the original CDN URL when warming fails. */ }
            }
            return Encoding.UTF8.GetBytes(json.Serialize(array));
        }
        private void QueueWarm(string url, string key, string place)
        {
            lock (warming) { if (warming.Count >= 32 || !warming.Add(key) || cancel.IsCancellationRequested) return; }
            Task.Run(delegate {
                bool entered = false;
                try {
                    warmSlots.Wait(cancel.Token); entered = true;
                    var request = ClientNetwork.Request(url); request.Proxy = null; request.Timeout = 15000; request.ReadWriteTimeout = 15000; request.AllowAutoRedirect = false;
                    using (cancel.Token.Register(request.Abort)) using (var response = (HttpWebResponse)request.GetResponse()) using (var stream = response.GetResponseStream()) {
                        if (response.StatusCode != HttpStatusCode.OK || response.ContentLength > 16777216 || response.Headers["Set-Cookie"] != null) return;
                        using (var output = new MemoryStream()) { byte[] buffer = new byte[65536]; int read; while ((read = stream.Read(buffer, 0, buffer.Length)) > 0) { cancel.Token.ThrowIfCancellationRequested(); if (output.Length + read > 16777216) return; output.Write(buffer, 0, read); } AssetWarpCache.Save(key, output.ToArray(), response.ContentType, place, options.CacheGB); }
                    }
                } catch (Exception) { }
                finally { if (entered) warmSlots.Release(); lock (warming) warming.Remove(key); }
            });
        }
        private void PreloadAvatar()
        {
            try {
                var json = new JavaScriptSerializer(); var root = json.DeserializeObject(ClientNetwork.Text("https://avatar.roblox.com/v1/users/" + options.AvatarUserId + "/avatar", cancel.Token, 4194304)) as IDictionary<string, object>; object raw;
                if (root == null || !root.TryGetValue("assets", out raw) || !(raw is object[])) return;
                foreach (var item in ((object[])raw).Take(50)) { cancel.Token.ThrowIfCancellationRequested(); var asset = item as IDictionary<string, object>; object id; long number; if (asset == null || !asset.TryGetValue("id", out id) || !Int64.TryParse(Convert.ToString(id), out number) || number <= 0) continue;
                    var request = new AssetHttp { First = "POST /v1/assets/batch HTTP/1.1", Body = Encoding.UTF8.GetBytes("[{\"requestId\":\"rainstrap-avatar\",\"assetId\":\"" + number + "\"}]") }; request.Headers["Host"] = "assetdelivery.roblox.com"; request.Headers["Content-Type"] = "application/json"; request.Headers["Accept-Encoding"] = "identity"; var response = Forward("assetdelivery.roblox.com", request, false); if (response.First.Contains(" 200 ")) RewriteBatch(response.Body, "0");
                }
            } catch (Exception) { }
        }
        public void Dispose()
        {
            if (disposed) return; disposed = true; cancel.Cancel(); if (stopEvent != null) stopEvent.Set(); if (listener != null) listener.Stop(); lock (clients) foreach (var client in clients.ToArray()) client.Close();
            if (routeHelper != null) { try { bool ended = routeHelper.WaitForExit(5000); string status = readyPath != null && File.Exists(readyPath) ? File.ReadAllText(readyPath) : "无恢复结果"; StopStatus = ended && status == "RESTORED" ? "代理已停止，hosts 路由已恢复。" : "代理已停止，但路由恢复未确认：" + status + "。请点击修复残留路由。"; } catch (Exception error) { StopStatus = "代理已停止，路由恢复待确认：" + error.Message; } routeHelper.Dispose(); }
            else StopStatus = "代理未建立路由。";
            if (stopEvent != null) stopEvent.Dispose();
            // Active client tasks own the certificate until their sockets have finished unwinding.
        }
    }
}
