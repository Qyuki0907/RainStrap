using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace RainStrap
{
    internal sealed class LauncherReleaseAsset
    {
        public string name { get; set; }
        public string browser_download_url { get; set; }
        public string digest { get; set; }
        public long size { get; set; }
    }

    internal sealed class LauncherReleaseDocument
    {
        public string tag_name { get; set; }
        public bool draft { get; set; }
        public bool prerelease { get; set; }
        public List<LauncherReleaseAsset> assets { get; set; }
    }

    internal sealed class LauncherUpdateRelease
    {
        internal string Tag, Url, Hash;
        internal Version Version;
        internal long Size;
    }

    internal static class LauncherUpdate
    {
        internal const string Repository = "https://github.com/Qyuki0907/RainStrap";
        internal const string LatestUrl = "https://api.github.com/repos/Qyuki0907/RainStrap/releases/latest";
        internal const long MaxBytes = 67108864;
        internal static string DisplayVersion { get { return ((AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(typeof(Program).Assembly, typeof(AssemblyInformationalVersionAttribute))).InformationalVersion; } }
        internal static Version CurrentVersion { get { return typeof(Program).Assembly.GetName().Version; } }

        internal static Version ParseVersion(string text)
        {
            var match = Regex.Match(text ?? "", @"^[vV]?(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:\.(0|[1-9][0-9]*))?\z");
            string patch = match.Groups[3].Success ? match.Groups[3].Value : "0";
            Version version;
            if (!match.Success || !Version.TryParse(match.Groups[1].Value + "." + match.Groups[2].Value + "." + patch + ".0", out version))
                throw new InvalidDataException("更新版本号无效。");
            return version;
        }

        internal static LauncherUpdateRelease Parse(string json)
        {
            var document = new JavaScriptSerializer { MaxJsonLength = 1048576 }.Deserialize<LauncherReleaseDocument>(json);
            if (document == null || document.draft || document.prerelease || document.assets == null) throw new InvalidDataException("更新发布信息无效。");
            Version version = ParseVersion(document.tag_name);
            string name = "RainStrap-" + document.tag_name + ".exe";
            var assets = document.assets.Where(asset => asset != null && asset.name == name).ToArray();
            if (assets.Length != 1) throw new InvalidDataException("更新发布缺少唯一的程序文件。");
            var item = assets[0];
            if (item.size < 1024 || item.size > MaxBytes || !Regex.IsMatch(item.digest ?? "", @"^sha256:[a-fA-F0-9]{64}$")) throw new InvalidDataException("更新程序大小或校验信息无效。");
            string expected = Repository + "/releases/download/" + document.tag_name + "/" + name;
            if (item.browser_download_url != expected) throw new InvalidDataException("更新下载地址不属于官方发布仓库。");
            return new LauncherUpdateRelease { Tag = document.tag_name, Version = version, Url = expected, Hash = item.digest.Substring(7).ToLowerInvariant(), Size = item.size };
        }

        internal static bool AllowedDownload(Uri uri)
        {
            if (uri == null || uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0) return false;
            if (uri.Host == "github.com") return uri.AbsolutePath.StartsWith("/Qyuki0907/RainStrap/releases/download/", StringComparison.Ordinal);
            return uri.Host == "release-assets.githubusercontent.com" || uri.Host == "objects.githubusercontent.com";
        }

        private static HttpWebResponse Open(string address, bool metadata, CancellationToken cancel)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            for (int redirects = 0; redirects < 5; redirects++) {
                var uri = new Uri(address);
                if (metadata ? address != LatestUrl : !AllowedDownload(uri)) throw new InvalidDataException("更新请求地址无效。");
                var request = (HttpWebRequest)WebRequest.Create(uri);
                request.UserAgent = "RainStrap/" + DisplayVersion;
                request.Accept = metadata ? "application/vnd.github+json" : "application/octet-stream";
                request.Timeout = 15000; request.ReadWriteTimeout = 15000; request.AllowAutoRedirect = false;
                using (cancel.Register(request.Abort)) {
                    cancel.ThrowIfCancellationRequested();
                    var response = (HttpWebResponse)request.GetResponse();
                    int status = (int)response.StatusCode;
                    if (status >= 300 && status < 400) {
                        string location = response.Headers["Location"]; response.Dispose();
                        if (metadata || String.IsNullOrEmpty(location)) throw new InvalidDataException("更新服务发生无效跳转。");
                        address = new Uri(uri, location).AbsoluteUri; continue;
                    }
                    if (status != 200) { response.Dispose(); throw new IOException("更新服务器未返回程序文件。"); }
                    return response;
                }
            }
            throw new InvalidDataException("更新下载跳转次数过多。");
        }

        internal static LauncherUpdateRelease Check(CancellationToken cancel)
        {
            using (var response = Open(LatestUrl, true, cancel))
            using (var input = response.GetResponseStream())
            using (var bytes = new MemoryStream()) {
                Copy(input, bytes, 1048576, cancel, null);
                return Parse(Encoding.UTF8.GetString(bytes.ToArray()));
            }
        }

        internal static void Copy(Stream input, Stream output, long limit, CancellationToken cancel, Action<long> progress)
        {
            byte[] buffer = new byte[65536]; long total = 0;
            while (true) {
                cancel.ThrowIfCancellationRequested();
                int count = input.Read(buffer, 0, buffer.Length); if (count == 0) return;
                total += count; if (total > limit) throw new InvalidDataException("更新文件超过预期大小。");
                output.Write(buffer, 0, count); if (progress != null) progress(total);
            }
        }

        internal static string Hash(string path)
        {
            using (var hash = SHA256.Create()) using (var input = File.OpenRead(path))
                return BitConverter.ToString(hash.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
        }

        internal static void ValidateFile(string path, LauncherUpdateRelease release)
        {
            if (new FileInfo(path).Length != release.Size || Hash(path) != release.Hash) throw new InvalidDataException("更新文件校验失败，已保留原程序。");
            var info = FileVersionInfo.GetVersionInfo(path);
            Version version;
            if (info.ProductName != "Rain Strap" || !Version.TryParse(info.FileVersion, out version) || version != release.Version || info.ProductVersion != release.Tag)
                throw new InvalidDataException("更新程序的产品或版本不匹配。");
        }

        internal static string Download(LauncherUpdateRelease release, CancellationToken cancel, Action<double> progress)
        {
            string directory = Path.Combine(AppPaths.RainStrapData, "updates", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "RainStrap.update.exe");
            try {
                using (var response = Open(release.Url, false, cancel)) {
                    if (response.ContentLength >= 0 && response.ContentLength != release.Size) throw new InvalidDataException("更新文件长度不匹配。");
                    using (var input = response.GetResponseStream()) using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        Copy(input, output, release.Size, cancel, bytes => { if (progress != null) progress(bytes * 100.0 / release.Size); });
                }
                cancel.ThrowIfCancellationRequested(); ValidateFile(path, release); return path;
            }
            catch { if (File.Exists(path)) File.Delete(path); throw; }
        }

        internal static ProcessStartInfo HelperStartInfo(string stage, string target, LauncherUpdateRelease release, int parent, long started, string originalHash)
        {
            return new ProcessStartInfo(LauncherLocation.Core) { UseShellExecute = false, CreateNoWindow = true,
                Arguments = "--apply-launcher-update " + String.Join(" ", new[] { stage, target, release.Hash, release.Tag, parent.ToString(CultureInfo.InvariantCulture), started.ToString(CultureInfo.InvariantCulture), originalHash }.Select(WindowsArguments.QuoteArgument)) };
        }

        internal static void StartHelper(string stage, LauncherUpdateRelease release)
        {
            ValidateFile(stage, release);
            using (var current = Process.GetCurrentProcess())
            using (var process = Process.Start(HelperStartInfo(stage, AppPaths.LauncherExecutable, release, current.Id, current.StartTime.ToUniversalTime().Ticks, Hash(AppPaths.LauncherExecutable))))
                if (process == null) throw new IOException("无法启动更新安装助手。");
        }

        internal static bool ValidPaths(string core, string stage, string target)
        {
            try {
                string root = LauncherLocation.FindBaseDirectory(core);
                string folder = Path.GetDirectoryName(Path.GetFullPath(stage));
                string updates = Path.Combine(root, "RainStrapData", "config", "updates");
                Guid id;
                return Path.IsPathRooted(stage) && Path.IsPathRooted(target) &&
                    String.Equals(Path.GetDirectoryName(Path.GetFullPath(target)), root, StringComparison.OrdinalIgnoreCase) &&
                    String.Equals(Path.GetExtension(target), ".exe", StringComparison.OrdinalIgnoreCase) &&
                    String.Equals(Path.GetFileName(stage), "RainStrap.update.exe", StringComparison.OrdinalIgnoreCase) &&
                    Guid.TryParseExact(Path.GetFileName(folder), "N", out id) &&
                    String.Equals(Path.GetDirectoryName(folder), updates, StringComparison.OrdinalIgnoreCase);
            }
            catch (ArgumentException) { return false; }
            catch (NotSupportedException) { return false; }
            catch (PathTooLongException) { return false; }
        }

        internal static void Replace(string stage, string target, string originalHash, Action<string> restart)
        {
            if (Hash(target) != originalHash) throw new IOException("原程序已被其他任务更改，请重新检查更新。");
            string backup = target + ".before-update-" + Guid.NewGuid().ToString("N") + ".bak";
            File.Replace(stage, target, backup, true);
            try { restart(target); }
            catch {
                File.Replace(backup, target, stage, true);
                throw;
            }
        }

        internal static int Apply(string[] args)
        {
            string log = null;
            try {
                int parent; long started;
                if (args.Length != 8 || !ValidPaths(LauncherLocation.Core, args[1], args[2]) || !Regex.IsMatch(args[3], @"^[a-f0-9]{64}$") || !Regex.IsMatch(args[7], @"^[a-f0-9]{64}$") ||
                    !Int32.TryParse(args[5], out parent) || parent <= 0 || !Int64.TryParse(args[6], out started)) return 1;
                string stage = args[1], target = args[2];
                log = Path.Combine(Path.GetDirectoryName(stage), "install-result.txt");
                var release = new LauncherUpdateRelease { Version = ParseVersion(args[4]), Tag = args[4], Hash = args[3], Size = new FileInfo(stage).Length };
                if (release.Size > MaxBytes || release.Version <= CurrentVersion) throw new InvalidDataException("更新版本必须高于当前版本。");
                ValidateFile(stage, release);
                if (!LauncherLocation.MatchingPayload(target, LauncherLocation.Core)) throw new InvalidDataException("更新目标与当前启动器不匹配。");
                try {
                    using (var process = Process.GetProcessById(parent)) {
                        if (process.StartTime.ToUniversalTime().Ticks != started || !String.Equals(process.MainModule.FileName, LauncherLocation.Core, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("更新父进程不匹配。");
                        if (!process.WaitForExit(30000)) throw new IOException("启动器尚未退出，取消安装更新。");
                    }
                }
                catch (ArgumentException) { }
                using (var gate = new FileStream(Path.Combine(AppPaths.RainStrapData, "updates", "install.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)) {
                    DateTime deadline = DateTime.UtcNow.AddSeconds(20);
                    while (true) {
                        try {
                            ValidateFile(stage, release);
                            Replace(stage, target, args[7], path => {
                                using (var process = Process.Start(new ProcessStartInfo(path, "--updated") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path) }))
                                    if (process == null) throw new InvalidOperationException("新版启动失败。");
                            });
                            break;
                        }
                        catch (IOException) { if (DateTime.UtcNow >= deadline || !File.Exists(stage)) throw; Thread.Sleep(250); }
                    }
                }
                File.WriteAllText(log, "Updated to " + release.Tag + "; existing data preserved.", new UTF8Encoding(false));
                return 0;
            }
            catch (Exception error) {
                if (log != null) try { File.WriteAllText(log, error.ToString(), new UTF8Encoding(false)); } catch (IOException) { }
                return 1;
            }
        }
    }
}
