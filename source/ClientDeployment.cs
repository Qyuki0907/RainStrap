using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace RainStrap
{
    internal sealed class ClientRelease
    {
        public string Hash { get; set; }
        public string Version { get; set; }
        public override string ToString() { return Version + " · " + Hash; }
    }

    internal sealed class ClientCatalog
    {
        internal ClientRelease Latest;
        internal readonly List<ClientRelease> Previous = new List<ClientRelease>();
        internal string HistoryStatus;
    }

    internal sealed class ClientPackage
    {
        internal string Name, Hash, Directory;
        internal long Packed, Unpacked;
    }

    internal static class ClientNetwork
    {
        internal static readonly string[] Cdns = { "https://setup-aws.rbxcdn.com/", "https://setup.rbxcdn.com/" };
        internal const string CurrentUrl = "https://clientsettingscdn.roblox.com/v2/client-version/WindowsPlayer/channel/LIVE";
        internal const string HistoryUrl = "https://raw.githubusercontent.com/setup-rbxcdn/setup-rbxcdn.github.io/main/version-history/Windows/WindowsPlayer.json";
        internal static bool ValidHash(string value) { return value != null && Regex.IsMatch(value, "^version-[0-9a-f]{16}$", RegexOptions.CultureInvariant); }
        internal static HttpWebRequest Request(string address)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(address);
            request.UserAgent = "RainStrap/2.5"; request.Timeout = 20000; request.ReadWriteTimeout = 20000; request.AllowAutoRedirect = false;
            return request;
        }
        internal static string Text(string address, CancellationToken cancel, int maximum)
        {
            return Text(Request(address), cancel, maximum);
        }
        internal static string Text(HttpWebRequest request, CancellationToken cancel, int maximum)
        {
            return new UTF8Encoding(false, true).GetString(Bytes(request, cancel, maximum)).TrimStart('\uFEFF');
        }
        internal static byte[] Bytes(string address, CancellationToken cancel, int maximum)
        {
            return Bytes(Request(address), cancel, maximum);
        }
        private static byte[] Bytes(HttpWebRequest request, CancellationToken cancel, int maximum)
        {
            using (cancel.Register(request.Abort)) {
                try {
                    using (var response = (HttpWebResponse)request.GetResponse())
                    using (var input = response.GetResponseStream())
                    using (var output = new MemoryStream()) {
                        if (response.StatusCode != HttpStatusCode.OK) throw new IOException("版本服务返回异常状态。");
                        var buffer = new byte[16384]; int read;
                        while ((read = input.Read(buffer, 0, buffer.Length)) > 0) { cancel.ThrowIfCancellationRequested(); if (output.Length + read > maximum) throw new InvalidDataException("版本服务响应过大。"); output.Write(buffer, 0, read); }
                        return output.ToArray();
                    }
                }
                catch (WebException) { cancel.ThrowIfCancellationRequested(); throw; }
            }
        }
        internal static string Manifest(string hash, CancellationToken cancel)
        {
            if (!ValidHash(hash)) throw new InvalidDataException("版本编号无效。");
            Exception failure = null;
            foreach (string cdn in Cdns) {
                try { return Text(cdn + hash + "-rbxPkgManifest.txt", cancel, 262144); }
                catch (WebException exception) { failure = exception; }
            }
            throw new IOException("该版本的官方下载清单暂不可用。", failure);
        }
        internal static ClientRelease Latest(CancellationToken cancel)
        {
            var json = new JavaScriptSerializer();
            var current = json.Deserialize<Dictionary<string, object>>(Text(CurrentUrl, cancel, 65536));
            object hash, version;
            if (current == null || !current.TryGetValue("clientVersionUpload", out hash) || !current.TryGetValue("version", out version) || !ValidHash(hash as string)) throw new InvalidDataException("官方版本响应无效。");
            Version number; if (!System.Version.TryParse(version as string, out number)) throw new InvalidDataException("官方版本号无效。");
            return new ClientRelease { Hash = (string)hash, Version = number.ToString() };
        }
        internal static ClientCatalog Catalog(CancellationToken cancel)
        {
            var json = new JavaScriptSerializer();
            var result = new ClientCatalog { Latest = Latest(cancel) };
            try {
                var history = json.Deserialize<Dictionary<string, string>>(Text(HistoryUrl, cancel, 2097152));
                foreach (var candidate in Previous(history, result.Latest)) {
                    try { ClientInstaller.ParseManifest(Manifest(candidate.Hash, cancel)); result.Previous.Add(candidate); }
                    catch (WebException) { }
                    catch (InvalidDataException) { }
                    catch (IOException) { }
                }
                result.HistoryStatus = result.Previous.Count == 3 ? "最近三个较旧 Windows Player 构建；下载前已检查官方包清单。" : "归档仅找到 " + result.Previous.Count + " 个可用旧版本；未补入更早版本。";
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception exception) { result.HistoryStatus = "历史版本暂不可用：" + exception.Message + "；仍可下载最新 LIVE。"; }
            return result;
        }
        internal static List<ClientRelease> Previous(IDictionary<string, string> history, ClientRelease latest)
        {
            Version current; if (!System.Version.TryParse(latest.Version, out current)) throw new InvalidDataException("版本号无效。");
            return history.Where(pair => ValidHash(pair.Value) && pair.Value != latest.Hash)
                .Select(pair => { Version parsed; return new { Pair = pair, Number = System.Version.TryParse(pair.Key, out parsed) ? parsed : null }; })
                .Where(item => item.Number != null && item.Number < current).OrderByDescending(item => item.Number)
                .GroupBy(item => item.Pair.Value).Select(group => new ClientRelease { Hash = group.First().Pair.Value, Version = group.First().Number.ToString() }).Take(3).ToList();
        }
    }

    public sealed class ManagedClientState
    {
        public string Root { get; set; }
        public string Active { get; set; }
        public ManagedClientState() { Root = AppPaths.VersionRoot; Active = ""; }
    }

    internal static class ClientInstallStore
    {
        internal static string StatePath = Path.Combine(AppPaths.RainStrapData, "client-install.json");
        internal static ManagedClientState Load()
        {
            var state = File.Exists(StatePath) ? new JavaScriptSerializer().Deserialize<ManagedClientState>(File.ReadAllText(StatePath, Encoding.UTF8)) : new ManagedClientState();
            if (state != null && state.Root == "Version") state.Root = AppPaths.VersionRoot;
            if (state == null || !Path.IsPathRooted(state.Root ?? "") || (!String.IsNullOrEmpty(state.Active) && !ClientNetwork.ValidHash(state.Active))) throw new InvalidDataException("客户端下载配置损坏，请检查 client-install.json。");
            return state;
        }
        internal static void Save(ManagedClientState state)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StatePath));
            var stored = new ManagedClientState { Root = String.Equals(state.Root, AppPaths.VersionRoot, StringComparison.OrdinalIgnoreCase) ? "Version" : state.Root, Active = state.Active };
            using (AtomicJsonFile.AcquireLock(StatePath)) AtomicJsonFile.Write(StatePath, new JavaScriptSerializer().Serialize(stored), File.Exists(StatePath) ? File.ReadAllBytes(StatePath) : null, true);
        }
        internal static IDisposable AcquireOperation()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StatePath));
            try { return new FileStream(StatePath + ".operation", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException exception) { throw new IOException("另一个 Rain Strap 正在管理客户端，请稍后重试。", exception); }
        }
        internal static string ActivePlayer()
        {
            var state = Load();
            if (String.IsNullOrEmpty(state.Active)) return null;
            string directory = Path.Combine(state.Root, "Versions", state.Active);
            string player = Path.Combine(directory, "RobloxPlayerBeta.exe");
            return File.Exists(Path.Combine(directory, ".rainstrap-complete")) && File.Exists(player) ? player : null;
        }
        internal static void EnsureOwned(string root)
        {
            string full = Path.GetFullPath(root); AssertNoLinks(full);
            string marker = Path.Combine(full, ".rainstrap-client");
            if (!File.Exists(marker)) {
                if (Directory.Exists(full) && Directory.EnumerateFileSystemEntries(full).Any()) throw new IOException("请选择空目录，避免覆盖其他文件。");
                Directory.CreateDirectory(full); File.WriteAllText(marker, "RainStrapClient/v1", Encoding.UTF8);
            }
            if (File.ReadAllText(marker, Encoding.UTF8) != "RainStrapClient/v1") throw new IOException("客户端目录标记无效。");
        }
        internal static void AssertNoLinks(string path)
        {
            var directory = new DirectoryInfo(Path.GetFullPath(path));
            while (directory != null) { if (directory.Exists && (directory.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("客户端资源路径不支持链接目录。"); directory = directory.Parent; }
        }
        internal static void DeleteOwnedTree(string root, string target)
        {
            string full = Path.GetFullPath(target), parent = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!full.StartsWith(parent, StringComparison.OrdinalIgnoreCase)) throw new IOException("清理路径越界。");
            AssertNoLinks(full); if (!Directory.Exists(full)) return;
            foreach (string file in Directory.GetFiles(full)) { if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) throw new IOException("缓存中存在链接文件。"); File.Delete(file); }
            foreach (string child in Directory.GetDirectories(full)) DeleteOwnedTree(root, child);
            Directory.Delete(full);
        }
        internal static string ClearCache()
        {
            var state = Load(); if (!Directory.Exists(state.Root)) return "尚无 Rain Strap 下载缓存。";
            EnsureOwned(state.Root); DeleteOwnedTree(state.Root, Path.Combine(state.Root, "Downloads"));
            return "客户端下载缓存已清理；已安装版本和账号资料保留。";
        }
        internal static void Relocate(string destination, CancellationToken cancel)
        {
            Relocate(destination, cancel, ClientSignature.Verify);
        }
        internal static void Relocate(string destination, CancellationToken cancel, Action<string> verifyExecutable)
        {
            var state = Load(); string old = Path.GetFullPath(state.Root).TrimEnd(Path.DirectorySeparatorChar); string target = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar);
            if (old.Equals(target, StringComparison.OrdinalIgnoreCase)) return;
            if (target.StartsWith(old + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || old.StartsWith(target + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("新旧目录不能相互包含。");
            cancel.ThrowIfCancellationRequested();
            EnsureOwned(target);
            var committed = new List<string>(); bool saved = false;
            try {
            if (Directory.Exists(old)) {
                EnsureOwned(old);
                string versions = Path.Combine(old, "Versions");
                if (Directory.Exists(versions)) foreach (string version in Directory.GetDirectories(versions)) {
                    cancel.ThrowIfCancellationRequested(); string hash = Path.GetFileName(version);
                    if (!ClientNetwork.ValidHash(hash) || !File.Exists(Path.Combine(version, ".rainstrap-complete"))) continue;
                    string parent = Path.Combine(target, "Versions"); AssertNoLinks(parent); Directory.CreateDirectory(parent);
                    string final = Path.Combine(parent, hash); if (Directory.Exists(final)) throw new IOException("目标已有同名版本，请选择空目录。");
                    string stage = Path.Combine(parent, ".moving-" + Guid.NewGuid().ToString("N"));
                    try { CopyDirectory(version, stage, cancel); verifyExecutable(Path.Combine(stage, "RobloxPlayerBeta.exe")); cancel.ThrowIfCancellationRequested(); Directory.Move(stage, final); committed.Add(final); }
                    finally { DeleteOwnedTree(target, stage); }
                }
            }
            if (!String.IsNullOrEmpty(state.Active)) {
                string player = Path.Combine(target, "Versions", state.Active, "RobloxPlayerBeta.exe"); verifyExecutable(player);
            }
            cancel.ThrowIfCancellationRequested(); state.Root = target; Save(state); saved = true;
            }
            finally { if (!saved) foreach (string version in committed) DeleteOwnedTree(target, version); }
        }
        private static void CopyDirectory(string source, string target, CancellationToken cancel)
        {
            AssertNoLinks(source); AssertNoLinks(target); Directory.CreateDirectory(target);
            foreach (string file in Directory.GetFiles(source)) {
                cancel.ThrowIfCancellationRequested(); if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) throw new IOException("资源包含链接文件。");
                string destination = Path.Combine(target, Path.GetFileName(file));
                if (File.Exists(destination)) throw new IOException("目标已有同名资源，请选择空目录。");
                File.Copy(file, destination);
            }
            foreach (string directory in Directory.GetDirectories(source)) CopyDirectory(directory, Path.Combine(target, Path.GetFileName(directory)), cancel);
        }
    }

    internal static class ClientInstaller
    {
        private static readonly Dictionary<string, string> Directories = new Dictionary<string, string>(StringComparer.Ordinal) {
            { "RobloxApp.zip", "" }, { "redist.zip", "" }, { "Libraries.zip", "" }, { "WebView2.zip", "" }, { "WebView2RuntimeInstaller.zip", "WebView2RuntimeInstaller" },
            { "shaders.zip", "shaders" }, { "ssl.zip", "ssl" }, { "content-avatar.zip", "content/avatar" }, { "content-configs.zip", "content/configs" },
            { "content-fonts.zip", "content/fonts" }, { "content-models.zip", "content/models" }, { "content-sky.zip", "content/sky" }, { "content-sounds.zip", "content/sounds" },
            { "content-textures2.zip", "content/textures" }, { "content-textures3.zip", "PlatformContent/pc/textures" }, { "content-terrain.zip", "PlatformContent/pc/terrain" },
            { "content-platform-fonts.zip", "PlatformContent/pc/fonts" }, { "content-platform-dictionaries.zip", "PlatformContent/pc/shared_compression_dictionaries" },
            { "extracontent-places.zip", "ExtraContent/places" }, { "extracontent-luapackages.zip", "ExtraContent/LuaPackages" },
            { "extracontent-translations.zip", "ExtraContent/translations" }, { "extracontent-models.zip", "ExtraContent/models" }, { "extracontent-textures.zip", "ExtraContent/textures" }
        };
        internal static List<ClientPackage> ParseManifest(string text)
        {
            var lines = text.Replace("\r", "").Trim().Split('\n');
            if (lines.Length < 5 || lines[0] != "v0" || (lines.Length - 1) % 4 != 0) throw new InvalidDataException("不支持的 Roblox 下载清单。");
            var result = new List<ClientPackage>(); var names = new HashSet<string>();
            for (int index = 1; index < lines.Length; index += 4) {
                string name = lines[index], hash = lines[index + 1]; long packed, unpacked;
                if (!names.Add(name) || !Regex.IsMatch(hash, "^[0-9a-f]{32}$") || !Int64.TryParse(lines[index + 2], out packed) || !Int64.TryParse(lines[index + 3], out unpacked) || packed <= 0 || packed > 1073741824 || unpacked <= 0 || unpacked > 4294967296L) throw new InvalidDataException("下载清单条目无效。");
                if (name == "RobloxPlayerInstaller.exe" || name == "RobloxPlayerLauncher.exe") continue;
                string directory; if (!Directories.TryGetValue(name, out directory)) throw new InvalidDataException("官方新增资源包尚不支持：" + name + "；请更新启动器。");
                result.Add(new ClientPackage { Name = name, Hash = hash, Packed = packed, Unpacked = unpacked, Directory = directory });
            }
            if (!result.Any(package => package.Name == "RobloxApp.zip") || result.Sum(package => package.Unpacked) > 8589934592L) throw new InvalidDataException("清单不是完整 Windows Player 或资源过大。");
            return result;
        }
        internal static bool VerifyPackage(string file, ClientPackage package)
        {
            if (!File.Exists(file) || new FileInfo(file).Length != package.Packed) return false;
            using (var input = File.OpenRead(file)) using (var md5 = MD5.Create()) return BitConverter.ToString(md5.ComputeHash(input)).Replace("-", "").Equals(package.Hash, StringComparison.OrdinalIgnoreCase);
        }
        internal static string Install(ClientRelease release, string root, CancellationToken cancel, Action<double, string> report, Action<string> verifyExecutable)
        {
            if (!ClientNetwork.ValidHash(release.Hash)) throw new InvalidDataException("版本编号无效。");
            var packages = ParseManifest(ClientNetwork.Manifest(release.Hash, cancel));
            return InstallPackages(release, root, packages, cancel, report, delegate(ClientPackage package, string file, Action<long> progress) { Download(release.Hash, package, file, cancel, progress); }, verifyExecutable);
        }
        internal static string InstallPackages(ClientRelease release, string root, IList<ClientPackage> packages, CancellationToken cancel, Action<double, string> report, Action<ClientPackage, string, Action<long>> download, Action<string> verifyExecutable)
        {
            if (!ClientNetwork.ValidHash(release.Hash)) throw new InvalidDataException("版本编号无效。");
            ClientInstallStore.EnsureOwned(root);
            string versions = Path.Combine(root, "Versions"), cache = Path.Combine(root, "Downloads");
            string destination = Path.Combine(versions, release.Hash);
            if (Directory.Exists(destination)) {
                if (!File.Exists(Path.Combine(destination, ".rainstrap-complete"))) throw new IOException("目标版本目录不完整，请先手动检查该目录。");
                verifyExecutable(Path.Combine(destination, "RobloxPlayerBeta.exe")); return destination;
            }
            var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(root)));
            if (drive.AvailableFreeSpace < packages.Sum(package => package.Packed + package.Unpacked) + 268435456) throw new IOException("目标磁盘空间不足。");
            ClientInstallStore.AssertNoLinks(versions); ClientInstallStore.AssertNoLinks(cache); Directory.CreateDirectory(versions); Directory.CreateDirectory(cache);
            string stage = Path.Combine(versions, ".partial-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(stage);
            try {
                long total = packages.Sum(package => package.Packed), finished = 0;
                foreach (var package in packages) {
                    cancel.ThrowIfCancellationRequested(); string file = Path.Combine(cache, package.Hash + ".zip");
                    if (!VerifyPackage(file, package)) download(package, file, loaded => report((finished + loaded) * 85.0 / total, "下载 " + package.Name + " · " + ((finished + loaded) / 1048576.0).ToString("0.0") + " / " + (total / 1048576.0).ToString("0.0") + " MB"));
                    if (!VerifyPackage(file, package)) throw new InvalidDataException("资源校验失败：" + package.Name);
                    report((finished + package.Packed) * 85.0 / total, "校验并解包 " + package.Name);
                    Extract(file, stage, package, cancel); finished += package.Packed;
                }
                cancel.ThrowIfCancellationRequested(); report(92, "验证 Roblox 官方数字签名…"); verifyExecutable(Path.Combine(stage, "RobloxPlayerBeta.exe"));
                if (!Directory.Exists(Path.Combine(stage, "content"))) throw new InvalidDataException("客户端缺少 content 资源。");
                File.WriteAllText(Path.Combine(stage, "AppSettings.xml"), "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Settings><ContentFolder>content</ContentFolder><BaseUrl>https://www.roblox.com</BaseUrl></Settings>", new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(stage, ".rainstrap-complete"), release.Hash + "\n" + release.Version, Encoding.UTF8);
                cancel.ThrowIfCancellationRequested(); Directory.Move(stage, destination); report(100, "客户端下载与校验完成。"); return destination;
            }
            finally { ClientInstallStore.DeleteOwnedTree(root, stage); }
        }
        private static void Download(string version, ClientPackage package, string file, CancellationToken cancel, Action<long> progress)
        {
            Exception failure = null; string partial = file + ".part";
            for (int attempt = 0; attempt < 3; attempt++) {
                cancel.ThrowIfCancellationRequested(); var request = ClientNetwork.Request(ClientNetwork.Cdns[attempt % ClientNetwork.Cdns.Length] + version + "-" + package.Name);
                try {
                    using (cancel.Register(request.Abort))
                    using (var response = (HttpWebResponse)request.GetResponse())
                    using (var input = response.GetResponseStream())
                    using (var output = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None)) {
                        if (response.StatusCode != HttpStatusCode.OK || (response.ContentLength >= 0 && response.ContentLength != package.Packed)) throw new InvalidDataException("资源长度不匹配。");
                        var buffer = new byte[131072]; int read; long received = 0; var watch = System.Diagnostics.Stopwatch.StartNew();
                        while ((read = input.Read(buffer, 0, buffer.Length)) > 0) {
                            cancel.ThrowIfCancellationRequested(); received += read; if (received > package.Packed) throw new InvalidDataException("资源大小超限。"); output.Write(buffer, 0, read);
                            if (watch.ElapsedMilliseconds > 100) { progress(received); watch.Restart(); }
                        }
                    }
                    if (!VerifyPackage(partial, package)) throw new InvalidDataException("资源校验失败。");
                    if (File.Exists(file)) File.Delete(file); File.Move(partial, file); return;
                }
                catch (WebException exception) { cancel.ThrowIfCancellationRequested(); failure = exception; }
                catch (IOException exception) { failure = exception; }
                finally { if (File.Exists(partial)) File.Delete(partial); }
            }
            throw new IOException("下载失败：" + package.Name + "，请检查网络后重试；已校验资源会复用。", failure);
        }
        internal static string EntryPath(string root, string entry)
        {
            string normalized = entry.Replace('\\', '/');
            if (normalized.StartsWith("/") || normalized.Split('/').Any(part => part == ".." || part == "." || part.EndsWith(".") || part.EndsWith(" ") || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || Regex.IsMatch(part, "^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(\\.|$)", RegexOptions.IgnoreCase))) throw new InvalidDataException("资源包包含不安全路径。");
            string result = Path.GetFullPath(Path.Combine(root, normalized.Replace('/', Path.DirectorySeparatorChar)));
            if (!result.StartsWith(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("资源包路径越界。");
            return result;
        }
        internal static void Extract(string file, string stage, ClientPackage package, CancellationToken cancel)
        {
            string root = Path.Combine(stage, package.Directory.Replace('/', Path.DirectorySeparatorChar)); Directory.CreateDirectory(root); long unpacked = 0;
            using (var zip = ZipFile.OpenRead(file)) {
                if (zip.Entries.Count > 100000) throw new InvalidDataException("资源包文件数量超限。");
                foreach (var entry in zip.Entries) {
                    cancel.ThrowIfCancellationRequested();
                    if (((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000) throw new InvalidDataException("资源包不允许链接。");
                    // Official packages contain labels such as "\\" and "\\abilities\\".
                    // Labels never create directories; file paths below remain strictly relative.
                    if (entry.FullName.EndsWith("/") || entry.FullName.EndsWith("\\")) {
                        string label = entry.FullName.Trim('/', '\\'); if (label.Length > 0) EntryPath(root, label); continue;
                    }
                    unpacked = checked(unpacked + entry.Length); if (unpacked > package.Unpacked) throw new InvalidDataException("资源解压大小超限。");
                    string destination = EntryPath(root, entry.FullName); Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    using (var input = entry.Open()) using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write)) {
                        var buffer = new byte[131072]; int read; long written = 0;
                        while ((read = input.Read(buffer, 0, buffer.Length)) > 0) { cancel.ThrowIfCancellationRequested(); written += read; if (written > entry.Length) throw new InvalidDataException("资源展开大小异常。"); output.Write(buffer, 0, read); }
                        if (written != entry.Length) throw new InvalidDataException("资源文件不完整。");
                    }
                }
            }
        }
    }

    internal static class ClientSignature
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct TrustFile { internal uint Size; [MarshalAs(UnmanagedType.LPWStr)] internal string Path; internal IntPtr File, Subject; }
        [StructLayout(LayoutKind.Sequential)] private struct TrustData { internal uint Size; internal IntPtr Policy, Sip; internal uint Ui, Revocation, Union; internal IntPtr File; internal uint Action; internal IntPtr State, Url; internal uint Flags, Context; }
        [DllImport("wintrust.dll", ExactSpelling = true, CharSet = CharSet.Unicode)] private static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);
        internal static void Verify(string path)
        {
            if (!File.Exists(path)) throw new InvalidDataException("未找到 RobloxPlayerBeta.exe。");
            var file = new TrustFile { Size = (uint)Marshal.SizeOf(typeof(TrustFile)), Path = path };
            IntPtr pointer = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(TrustFile))); Marshal.StructureToPtr(file, pointer, false);
            var data = new TrustData { Size = (uint)Marshal.SizeOf(typeof(TrustData)), Ui = 2, Union = 1, File = pointer, Action = 1, Flags = 0x1000 };
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
            try {
                int status = WinVerifyTrust(new IntPtr(-1), ref action, ref data);
                if (status != 0) throw new InvalidDataException("Roblox 数字签名验证失败（0x" + status.ToString("X8") + "）。");
                using (var certificate = new X509Certificate2(X509Certificate.CreateFromSignedFile(path))) {
                    if (!certificate.GetNameInfo(X509NameType.SimpleName, false).Equals("Roblox Corporation", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("客户端签名发布者不是 Roblox Corporation。");
                }
            }
            finally { data.Action = 2; WinVerifyTrust(new IntPtr(-1), ref action, ref data); Marshal.DestroyStructure(pointer, typeof(TrustFile)); Marshal.FreeHGlobal(pointer); }
        }
    }
}
