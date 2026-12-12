using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace RainStrap
{
    internal sealed class RobloxCrashLog
    {
        internal int ProcessId, ParentId, SessionId;
        internal long Started;
        internal string ImagePath, CommandLine;
    }

    internal sealed class ProcessAccountIdentity
    {
        internal string Key, LogPath, Status;
        internal long UserId;
    }

    // Only reads public game telemetry. No authentication data or process memory is read.
    internal sealed class RobloxProcessIdentity
    {
        private sealed class LogCursor
        {
            internal string Path, Pending = "";
            internal long Offset, UserId;
        }
        private readonly Dictionary<string, LogCursor> cursors = new Dictionary<string, LogCursor>();
        private static readonly Regex FileName = new Regex(@"^[0-9.]+_(?<time>\d{8}T\d{6}Z)_Player_[a-fA-F0-9]+_last\.log$", RegexOptions.CultureInvariant);
        private static readonly Regex JoinLine = new Regex(@"^(?<time>\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{3}Z),[0-9.]+,[a-fA-F0-9]+,\d+(?:,(?:Info|Warning|Error))? \[FLog::GameJoinLoadTime\] Report game_join_loadtime: [^\r\n]*\buserid:(?<id>[0-9]+),(?:[^\r\n]*)$", RegexOptions.CultureInvariant);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CommandLineToArgvW(string command, out int count);
        [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr memory);

        internal static string[] Arguments(string command)
        {
            if (String.IsNullOrWhiteSpace(command) || command.Length > 131072) return new string[0];
            int count; IntPtr memory = CommandLineToArgvW(command, out count);
            if (memory == IntPtr.Zero) return new string[0];
            try { var args = new string[count]; for (int i = 0; i < count; i++) args[i] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(memory, i * IntPtr.Size)); return args; }
            finally { LocalFree(memory); }
        }

        internal static string MatchLog(MemoryClient client, RobloxCrashLog crash, string logRoot)
        {
            if (client.Started <= 0 || crash.ParentId != client.ProcessId || crash.SessionId != client.SessionId || crash.Started < client.Started || String.IsNullOrEmpty(client.ImagePath) || String.IsNullOrEmpty(crash.ImagePath)) return null;
            try {
                if (!String.Equals(Path.GetDirectoryName(Path.GetFullPath(client.ImagePath)), Path.GetDirectoryName(Path.GetFullPath(crash.ImagePath)), StringComparison.OrdinalIgnoreCase) || !String.Equals(Path.GetFileName(crash.ImagePath), "RobloxCrashHandler.exe", StringComparison.OrdinalIgnoreCase)) return null;
                var matches = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string arg in Arguments(crash.CommandLine)) {
                    const string prefix = "--attachment=attachment_";
                    if (!arg.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    int separator = arg.IndexOf('=', prefix.Length); if (separator < 0) continue;
                    string name = arg.Substring(prefix.Length, separator - prefix.Length), path = arg.Substring(separator + 1);
                    var match = FileName.Match(name); DateTime timestamp;
                    if (!match.Success || !Path.IsPathRooted(path) || !String.Equals(Path.GetFileName(path), name, StringComparison.OrdinalIgnoreCase) || !DateTime.TryParseExact(match.Groups["time"].Value, "yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out timestamp)) continue;
                    path = Path.GetFullPath(path);
                    if (!String.Equals(Path.GetDirectoryName(path), Path.GetFullPath(logRoot).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)) continue;
                    if (timestamp < DateTime.FromFileTimeUtc(client.Started).AddSeconds(-2) || timestamp > DateTime.FromFileTimeUtc(crash.Started).AddSeconds(120)) continue;
                    matches.Add(path);
                }
                return matches.Count == 1 ? matches.First() : null;
            }
            catch (ArgumentException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (PathTooLongException) { return null; }
        }

        internal static long ParseUserId(string line, long started)
        {
            if (line == null || line.Length > 16384) return 0;
            var match = JoinLine.Match(line); long id; DateTime timestamp;
            if (!match.Success || !Int64.TryParse(match.Groups["id"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out id) || id <= 0 || !DateTime.TryParseExact(match.Groups["time"].Value, "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out timestamp)) return 0;
            if (timestamp < DateTime.FromFileTimeUtc(started).AddSeconds(-2) || timestamp > DateTime.UtcNow.AddMinutes(1)) return 0;
            return id;
        }

        internal static bool IsCurrent(MemoryClient client)
        {
            try { using (var handle = MemoryNative.OpenProcess(0x1000, false, client.ProcessId)) return !handle.IsInvalid && MemoryNative.Alive(handle) && MemoryNative.StartTime(handle) == client.Started && String.Equals(MemoryNative.ImagePath(handle), client.ImagePath, StringComparison.OrdinalIgnoreCase); }
            catch (Win32Exception) { return false; }
        }

        internal List<ProcessAccountIdentity> Discover(IList<MemoryClient> clients, CancellationToken cancellation)
        {
            var crashes = new List<RobloxCrashLog>();
            if (clients.Count > 0) {
                try {
                    using (var search = new ManagementObjectSearcher("root\\CIMV2", "SELECT ProcessId, ParentProcessId, SessionId, CreationDate, ExecutablePath, CommandLine FROM Win32_Process WHERE Name='RobloxCrashHandler.exe'", new EnumerationOptions { ReturnImmediately = true, Timeout = TimeSpan.FromSeconds(3) }))
                    using (var found = search.Get()) foreach (ManagementObject process in found) using (process) {
                        cancellation.ThrowIfCancellationRequested();
                        try {
                            var crash = new RobloxCrashLog { ProcessId = Convert.ToInt32(process["ProcessId"], CultureInfo.InvariantCulture), ParentId = Convert.ToInt32(process["ParentProcessId"], CultureInfo.InvariantCulture), SessionId = Convert.ToInt32(process["SessionId"], CultureInfo.InvariantCulture), ImagePath = process["ExecutablePath"] as string, CommandLine = process["CommandLine"] as string };
                            if (!clients.Any(client => client.ProcessId == crash.ParentId)) continue;
                            using (var handle = MemoryNative.OpenProcess(0x1000, false, crash.ProcessId)) {
                                if (handle.IsInvalid || !MemoryNative.Alive(handle)) continue;
                                crash.Started = MemoryNative.StartTime(handle);
                                var wmiTime = ManagementDateTimeConverter.ToDateTime((string)process["CreationDate"]).ToUniversalTime();
                                if (Math.Abs((DateTime.FromFileTimeUtc(crash.Started) - wmiTime).TotalMilliseconds) > 2 || !String.Equals(MemoryNative.ImagePath(handle), crash.ImagePath, StringComparison.OrdinalIgnoreCase)) continue;
                            }
                            crashes.Add(crash);
                        }
                        catch (Win32Exception) { }
                        catch (ArgumentException) { }
                        catch (InvalidCastException) { }
                    }
                }
                catch (ManagementException) { }
                catch (UnauthorizedAccessException) { }
                catch (COMException) { }
            }
            return ReadLinked(clients, crashes, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "logs"), cancellation);
        }

        internal List<ProcessAccountIdentity> ReadLinked(IList<MemoryClient> clients, IList<RobloxCrashLog> crashes, string logRoot, CancellationToken cancellation)
        {
            var keys = new HashSet<string>(clients.Select(client => client.Key));
            foreach (string key in cursors.Keys.Where(key => !keys.Contains(key)).ToArray()) cursors.Remove(key);
            var links = clients.ToDictionary(client => client.Key, client => crashes.Select(crash => MatchLog(client, crash, logRoot)).Where(path => path != null).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
            var result = new List<ProcessAccountIdentity>();
            foreach (var client in clients) {
                cancellation.ThrowIfCancellationRequested();
                var identity = new ProcessAccountIdentity { Key = client.Key, Status = "等待识别 · 进入游戏后自动读取" }; result.Add(identity);
                string[] paths = links[client.Key];
                if (paths.Length != 1 || links.Any(pair => pair.Key != client.Key && pair.Value.Contains(paths[0], StringComparer.OrdinalIgnoreCase))) { cursors.Remove(client.Key); continue; }
                identity.LogPath = paths[0];
                try {
                    LogCursor cursor;
                    if (!cursors.TryGetValue(client.Key, out cursor) || !String.Equals(cursor.Path, paths[0], StringComparison.OrdinalIgnoreCase)) cursors[client.Key] = cursor = new LogCursor { Path = paths[0] };
                    using (var stream = new FileStream(cursor.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
                        if (stream.Length < cursor.Offset) { cursor.Offset = 0; cursor.UserId = 0; cursor.Pending = ""; }
                        stream.Position = cursor.Offset;
                        byte[] bytes = new byte[(int)Math.Min(524288L, stream.Length - stream.Position)]; int read = stream.Read(bytes, 0, bytes.Length); cursor.Offset += read;
                        string text = cursor.Pending + Encoding.UTF8.GetString(bytes, 0, read); int start = 0, end;
                        while ((end = text.IndexOf('\n', start)) >= 0) {
                            long userId = ParseUserId(text.Substring(start, end - start).TrimEnd('\r'), client.Started);
                            if (userId > 0) cursor.UserId = userId;
                            start = end + 1;
                        }
                        cursor.Pending = text.Length - start <= 16384 ? text.Substring(start) : "";
                        identity.UserId = cursor.UserId;
                        identity.Status = cursor.UserId > 0 ? "已从此进程日志识别 · 正在读取公开资料" : cursor.Offset < stream.Length ? "正在读取此客户端日志…" : "等待进入游戏 · 日志尚无账号 ID";
                    }
                }
                catch (IOException) { identity.Status = "日志暂不可读 · 稍后自动重试"; }
                catch (UnauthorizedAccessException) { identity.Status = "无权读取日志 · 可手动关联"; }
            }
            return result;
        }
    }

    internal sealed class ProcessAccountProfiles
    {
        private sealed class Entry { internal PublicRobloxAccount Account; internal DateTime Retry; }
        private readonly Dictionary<long, Entry> cache = new Dictionary<long, Entry>();
        internal async Task<PublicRobloxAccount> GetAsync(long id, CancellationToken cancellation)
        {
            Entry entry;
            if (cache.TryGetValue(id, out entry) && entry.Retry > DateTime.UtcNow) return entry.Account;
            try {
                var account = await PublicRobloxAccounts.LookupAsync(id.ToString(CultureInfo.InvariantCulture), cancellation);
                cancellation.ThrowIfCancellationRequested();
                if (cache.Count >= 128) cache.Clear(); cache[id] = new Entry { Account = account, Retry = DateTime.UtcNow.AddMinutes(account.Avatar == null ? 1 : 5) }; return account;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception exception) {
                cancellation.ThrowIfCancellationRequested();
                if (!(exception is System.Net.WebException) && !(exception is IOException) && !(exception is ArgumentException) && !(exception is InvalidOperationException)) throw;
                if (cache.Count >= 128) cache.Clear(); cache[id] = new Entry { Retry = DateTime.UtcNow.AddSeconds(30) }; return null;
            }
        }
    }
}
