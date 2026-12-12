using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace RainStrap
{
    internal sealed class BootstrapRequest
    {
        internal string Link;
        internal bool AppOnly;
        internal static BootstrapRequest Parse(string mode, string input)
        {
            if (mode == "--bootstrap-app" && input == null) return new BootstrapRequest { AppOnly = true };
            string normalized;
            if (mode == "--bootstrap-game" && GameAddress.TryNativeLink(input, out normalized)) return new BootstrapRequest { Link = normalized };
            if (mode == "--protocol" && ValidProtocol(input)) return new BootstrapRequest { Link = input };
            throw new ArgumentException("启动链接无效，请从 Roblox 官方页面重试。");
        }

        internal static bool ValidProtocol(string input)
        {
            if (String.IsNullOrEmpty(input) || input.Length > 30000 || input.Any(Char.IsControl) || input.Any(Char.IsWhiteSpace) || input.IndexOf('"') >= 0) return false;
            if (input.StartsWith("roblox-player:1+", StringComparison.OrdinalIgnoreCase)) {
                var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string field in input.Substring("roblox-player:1+".Length).Split('+')) {
                    if (field.Length == 0) continue;
                    // Roblox's official GameLaunch serializer also emits standalone flags.
                    int colon = field.IndexOf(':'); if (colon == 0) return false;
                    string key = colon < 0 ? field : field.Substring(0, colon), value = colon < 0 ? "" : field.Substring(colon + 1);
                    if (!Regex.IsMatch(key, "^[A-Za-z][A-Za-z0-9_]{0,63}$") || fields.ContainsKey(key)) return false;
                    fields.Add(key, value);
                }
                string mode, ticket, launcher;
                if (!fields.TryGetValue("launchmode", out mode) || mode != "play" || (fields.TryGetValue("gameinfo", out ticket) && ticket.Length == 0) || !fields.TryGetValue("placelauncherurl", out launcher)) return false;
                try {
                    Uri url;
                    if (!Uri.TryCreate(Uri.UnescapeDataString(launcher), UriKind.Absolute, out url) || !url.IsDefaultPort || url.UserInfo.Length != 0 || url.Fragment.Length != 0) return false;
                    // The official site's getPlaceLauncherBaseUrl() still has an HTTP
                    // www.roblox.com/Game/PlaceLauncher.ashx fallback. Do not rewrite the
                    // signed launch payload or require only our synthetic HTTPS fixture.
                    bool legacyHost = url.Host == "assetgame.roblox.com" || url.Host == "www.roblox.com" || url.Host == "roblox.com";
                    return ((url.Scheme == "https" || url.Scheme == "http") && legacyHost && url.AbsolutePath.Equals("/game/PlaceLauncher.ashx", StringComparison.OrdinalIgnoreCase)) ||
                        (url.Scheme == "https" && url.Host == "gamejoin.roblox.com" && (url.AbsolutePath.StartsWith("/v1/", StringComparison.Ordinal) || url.AbsolutePath.StartsWith("/v2/", StringComparison.Ordinal)));
                } catch (UriFormatException) { return false; }
            }
            if (Regex.IsMatch(input, @"^roblox://placeID=[1-9][0-9]*(?:&[A-Za-z][A-Za-z0-9_]*=[^\s""#]*)*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return true;
            Uri uri;
            if (!Uri.TryCreate(input, UriKind.Absolute, out uri) || uri.Scheme != "roblox" || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0 || uri.Port != -1) return false;
            // Roblox owns these navigation parameters; forward them as one quoted argument, never via the shell.
            if (uri.Host == "experiences" && uri.AbsolutePath == "/start" && uri.Query.Length > 1) return true;
            if (uri.Host == "navigation" && uri.AbsolutePath == "/share_links" && uri.Query.Length > 1) return true;
            return false;
        }

        internal ProcessStartInfo BuildStartInfo(string player)
        {
            var info = NativeLauncher.BuildStartInfo(player, null, true);
            info.Arguments = AppOnly ? "" : WindowsArguments.QuoteArgument(Link);
            return info;
        }
    }

    public sealed class ProtocolValueBackup
    {
        public string Path { get; set; }
        public string Name { get; set; }
        public string Kind { get; set; }
        public object Value { get; set; }
        public bool Exists { get; set; }
    }
    public sealed class ProtocolBackup
    {
        public string Executable { get; set; }
        public List<ProtocolValueBackup> Values { get; set; }
        public ProtocolBackup() { Values = new List<ProtocolValueBackup>(); }
    }

    internal static class LaunchProtocol
    {
        internal const string Classes = @"Software\Classes";
        internal static string BackupPath = Path.Combine(AppPaths.RainStrapData, "protocol-association-backup.json");
        private static readonly string[] Schemes = { "roblox", "roblox-player" };
        [DllImport("shell32.dll")] private static extern void SHChangeNotify(uint eventId, uint flags, IntPtr first, IntPtr second);
        internal static string Command(string executable) { return WindowsArguments.QuoteArgument(Path.GetFullPath(executable)) + " --protocol \"%1\""; }

        internal static bool IsRegistered(string executable) { return IsRegistered(Classes, executable); }
        internal static bool IsRegistered(string root, string executable)
        {
            return Schemes.All(scheme => String.Equals(Read(root + "\\" + scheme + @"\shell\open\command", "") as string, Command(executable), StringComparison.OrdinalIgnoreCase));
        }
        private static object Read(string path, string name)
        { using (var key = Registry.CurrentUser.OpenSubKey(path)) return key == null ? null : key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames); }

        internal static void Register(string executable) { Register(Classes, BackupPath, executable); SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); }
        internal static void Register(string root, string backupFile, string executable)
        {
            if (String.IsNullOrWhiteSpace(executable) || !Path.IsPathRooted(executable) || !File.Exists(executable) || !String.Equals(Path.GetFullPath(executable), AppPaths.LauncherExecutable, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("请从当前 Rain Strap 启动器启用接管，并保留它的位置和文件名。");
            Directory.CreateDirectory(Path.GetDirectoryName(backupFile));
            using (AtomicJsonFile.AcquireLock(backupFile)) {
                var original = new ProtocolBackup { Executable = Path.GetFullPath(executable) };
                if (File.Exists(backupFile)) {
                    var saved = new JavaScriptSerializer().Deserialize<ProtocolBackup>(File.ReadAllText(backupFile, Encoding.UTF8));
                    ValidateBackup(root, saved);
                    original = saved;
                }
                var writes = new List<ProtocolValueBackup>();
                foreach (string scheme in Schemes) {
                    var fields = new[] { new[] { "", "", "URL:Rain Strap Roblox" }, new[] { "", "URL Protocol", "" }, new[] { @"\DefaultIcon", "", WindowsArguments.QuoteArgument(executable) + ",0" }, new[] { @"\shell\open\command", "", Command(executable) } };
                    string current = Read(root + "\\" + scheme + @"\shell\open\command", "") as string;
                    bool owned = current != null && current.Equals(Command(original.Executable), StringComparison.OrdinalIgnoreCase);
                    foreach (var field in fields) {
                        string path = root + "\\" + scheme + field[0];
                        var previous = Capture(path, field[1]);
                        if (!owned) { original.Values.RemoveAll(value => value.Path == path && value.Name == field[1]); original.Values.Add(previous); }
                        writes.Add(new ProtocolValueBackup { Path = path, Name = field[1], Exists = true, Kind = "String", Value = field[2] });
                    }
                }
                if (original.Values.Count != 8) throw new InvalidDataException("协议备份不完整，未修改关联。");
                original.Executable = Path.GetFullPath(executable);
                Directory.CreateDirectory(Path.GetDirectoryName(backupFile));
                AtomicJsonFile.Write(backupFile, new JavaScriptSerializer().Serialize(original), File.Exists(backupFile) ? File.ReadAllBytes(backupFile) : null, true);
                var rollback = writes.Select(value => Capture(value.Path, value.Name)).ToArray();
                try { foreach (var value in writes) Set(value); }
                catch { foreach (var value in rollback.Reverse()) Set(value); throw; }
            }
        }

        internal static string Restore() { string result = Restore(Classes, BackupPath); SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); return result; }
        internal static string Restore(string root, string backupFile)
        {
            if (!File.Exists(backupFile)) return "没有 Rain Strap 保存的原关联。";
            using (AtomicJsonFile.AcquireLock(backupFile)) {
                var backup = new JavaScriptSerializer().Deserialize<ProtocolBackup>(File.ReadAllText(backupFile, Encoding.UTF8));
                ValidateBackup(root, backup);
                var owned = Schemes.Where(scheme => String.Equals(Read(root + "\\" + scheme + @"\shell\open\command", "") as string, Command(backup.Executable), StringComparison.OrdinalIgnoreCase)).ToArray();
                var restoring = backup.Values.Where(value => owned.Any(scheme => value.Path == root + "\\" + scheme || value.Path.StartsWith(root + "\\" + scheme + "\\", StringComparison.Ordinal))).ToArray();
                var rollback = restoring.Select(value => Capture(value.Path, value.Name)).ToArray();
                try { foreach (var value in restoring.Reverse()) Set(value); }
                catch { foreach (var value in rollback.Reverse()) Set(value); throw; }
                foreach (string scheme in owned) {
                    string prefix = root + "\\" + scheme;
                    var expected = new[] { prefix, prefix + @"\DefaultIcon", prefix + @"\shell\open\command" };
                    var values = backup.Values.Where(value => expected.Contains(value.Path)).ToArray();
                    if (values.Length != 4 || values.Any(value => value.Name != "" && !(value.Path == prefix && value.Name == "URL Protocol"))) throw new InvalidDataException("原关联备份路径无效。");
                    foreach (string suffix in new[] { @"\shell\open\command", @"\shell\open", @"\shell", @"\DefaultIcon", "" }) {
                        string path = prefix + suffix;
                        bool empty; using (var key = Registry.CurrentUser.OpenSubKey(path)) empty = key != null && key.ValueCount == 0 && key.SubKeyCount == 0;
                        if (empty) Registry.CurrentUser.DeleteSubKey(path, false);
                    }
                }
                return owned.Length == 0 ? "关联已由其他程序修改，Rain Strap 没有覆盖它。" : "已恢复 " + owned.Length + " 项原启动关联。";
            }
        }
        private static void ValidateBackup(string root, ProtocolBackup backup)
        {
            if (backup == null || backup.Values == null || backup.Values.Count != 8 || String.IsNullOrWhiteSpace(backup.Executable) || !Path.IsPathRooted(backup.Executable)) throw new InvalidDataException("原关联备份无效。");
            foreach (string scheme in Schemes) {
                string prefix = root + "\\" + scheme;
                foreach (var field in new[] { new[] { prefix, "" }, new[] { prefix, "URL Protocol" }, new[] { prefix + @"\DefaultIcon", "" }, new[] { prefix + @"\shell\open\command", "" } })
                    if (backup.Values.Count(value => value != null && value.Path == field[0] && value.Name == field[1]) != 1) throw new InvalidDataException("原关联备份路径无效。");
            }
            try { foreach (var value in backup.Values) if (value.Exists) { RegistryValueKind kind; Materialize(value, out kind); } }
            catch (Exception error) { throw new InvalidDataException("原关联备份值无效，未修改关联。", error); }
        }
        private static ProtocolValueBackup Capture(string path, string name)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(path)) {
                bool exists = key != null && key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase);
                return new ProtocolValueBackup { Path = path, Name = name, Exists = exists, Kind = exists ? key.GetValueKind(name).ToString() : "String", Value = exists ? key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) : null };
            }
        }
        private static void Set(ProtocolValueBackup value)
        {
            RegistryValueKind kind = RegistryValueKind.String;
            object data = value.Exists ? Materialize(value, out kind) : null;
            using (var key = Registry.CurrentUser.CreateSubKey(value.Path)) {
                if (!value.Exists) { key.DeleteValue(value.Name, false); return; }
                key.SetValue(value.Name, data, kind);
            }
        }
        private static object Materialize(ProtocolValueBackup value, out RegistryValueKind kind)
        {
            if (!Enum.TryParse(value.Kind, out kind) || !Enum.IsDefined(typeof(RegistryValueKind), kind) || kind == RegistryValueKind.Unknown || value.Value == null) throw new InvalidDataException("协议备份类型无效。");
            object data = value.Value;
            if (kind == RegistryValueKind.DWord) return Convert.ToInt32(data, CultureInfo.InvariantCulture);
            if (kind == RegistryValueKind.QWord) return Convert.ToInt64(data, CultureInfo.InvariantCulture);
            if (kind == RegistryValueKind.MultiString) return ((object[])data).Select(item => { if (!(item is string)) throw new InvalidDataException("协议备份字符串数组无效。"); return (string)item; }).ToArray();
            if (kind == RegistryValueKind.Binary || kind == RegistryValueKind.None) return data is byte[] ? data : data is string ? Convert.FromBase64String((string)data) : ((object[])data).Select(item => Convert.ToByte(item, CultureInfo.InvariantCulture)).ToArray();
            if (!(data is string)) throw new InvalidDataException("协议备份字符串无效。");
            return data;
        }
    }
}
