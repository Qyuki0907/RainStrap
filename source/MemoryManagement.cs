using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace RainStrap
{
    internal sealed class MemoryClient
    {
        internal int ProcessId, SessionId;
        internal long Started, WorkingBytes, PrivateBytes;
        internal string ImagePath;
        internal string Key { get { return ProcessId.ToString(CultureInfo.InvariantCulture) + ":" + Started.ToString(CultureInfo.InvariantCulture); } }
    }

    internal struct WorkingSetPolicy
    {
        internal UIntPtr Minimum, Maximum;
        internal uint Flags;
        internal bool HardMaximum { get { return (Flags & 4) != 0; } }
    }

    internal static class MemoryNative
    {
        internal const long Megabyte = 1048576;
        [StructLayout(LayoutKind.Sequential)]
        internal struct MemoryStatus
        {
            internal uint Length, Load;
            internal ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, ExtendedVirtual;
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct Counters
        {
            internal uint Size, PageFaults;
            internal UIntPtr PeakWorkingSet, WorkingSet, QuotaPeakPagedPool, QuotaPagedPool, QuotaPeakNonPagedPool, QuotaNonPagedPool, Pagefile, PeakPagefile, PrivateUsage;
        }
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int processId);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetProcessTimes(SafeProcessHandle process, out long created, out long exited, out long kernel, out long user);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(SafeProcessHandle process, int flags, StringBuilder name, ref int length);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetExitCodeProcess(SafeProcessHandle process, out uint exitCode);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetProcessWorkingSetSizeEx(SafeProcessHandle process, out UIntPtr minimum, out UIntPtr maximum, out uint flags);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetProcessWorkingSetSizeEx(SafeProcessHandle process, UIntPtr minimum, UIntPtr maximum, uint flags);
        [DllImport("psapi.dll", SetLastError = true)] private static extern bool EmptyWorkingSet(SafeProcessHandle process);
        [DllImport("psapi.dll", SetLastError = true)] private static extern bool GetProcessMemoryInfo(SafeProcessHandle process, ref Counters counters, uint size);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

        internal static MemoryStatus SystemStatus()
        {
            var status = new MemoryStatus { Length = (uint)Marshal.SizeOf(typeof(MemoryStatus)) };
            if (!GlobalMemoryStatusEx(ref status)) throw Error("读取系统内存失败"); return status;
        }
        internal static long StartTime(SafeProcessHandle process)
        {
            long created, exited, kernel, user;
            if (!GetProcessTimes(process, out created, out exited, out kernel, out user)) throw Error("读取客户端启动时间失败"); return created;
        }
        internal static string ImagePath(SafeProcessHandle process)
        {
            var path = new StringBuilder(32768); int length = path.Capacity;
            if (!QueryFullProcessImageName(process, 0, path, ref length)) throw Error("读取客户端路径失败"); return path.ToString();
        }
        internal static bool Alive(SafeProcessHandle process) { uint code; return !process.IsClosed && !process.IsInvalid && GetExitCodeProcess(process, out code) && code == 259; }
        internal static WorkingSetPolicy ReadPolicy(SafeProcessHandle process)
        {
            var policy = new WorkingSetPolicy();
            if (!GetProcessWorkingSetSizeEx(process, out policy.Minimum, out policy.Maximum, out policy.Flags)) throw Error("读取内存限制失败"); return policy;
        }
        internal static void WritePolicy(SafeProcessHandle process, WorkingSetPolicy policy)
        {
            uint flags = ((policy.Flags & 1) != 0 ? 1u : 2u) | ((policy.Flags & 4) != 0 ? 4u : 8u);
            if (!SetProcessWorkingSetSizeEx(process, policy.Minimum, policy.Maximum, flags)) throw Error("Windows 未接受内存限制");
        }
        internal static WorkingSetPolicy LimitedPolicy(WorkingSetPolicy current, int megabytes)
        {
            ulong maximum = checked((ulong)megabytes * (ulong)Megabyte);
            return new WorkingSetPolicy { Minimum = new UIntPtr(Math.Min(current.Minimum.ToUInt64(), Math.Min(maximum, 33554432UL))), Maximum = new UIntPtr(maximum), Flags = 6 };
        }
        internal static Counters ReadCounters(SafeProcessHandle process)
        {
            var counters = new Counters { Size = (uint)Marshal.SizeOf(typeof(Counters)) };
            if (!GetProcessMemoryInfo(process, ref counters, counters.Size)) throw Error("读取客户端内存失败"); return counters;
        }
        internal static long Trim(SafeProcessHandle process)
        {
            long before = (long)ReadCounters(process).WorkingSet.ToUInt64();
            if (!EmptyWorkingSet(process)) throw Error("Windows 未允许清理该客户端");
            return Math.Max(0, before - (long)ReadCounters(process).WorkingSet.ToUInt64());
        }
        internal static Win32Exception Error(string operation)
        {
            int code = Marshal.GetLastWin32Error();
            return new Win32Exception(code, operation + (code == 5 ? "：权限不足或客户端禁止此操作" : "") + "（错误 " + code + "）。");
        }
    }

    internal sealed class WorkingSetLease : IDisposable
    {
        internal readonly SafeProcessHandle Handle;
        internal readonly WorkingSetPolicy Original;
        internal int Megabytes { get; private set; }
        internal WorkingSetLease(SafeProcessHandle handle) { Handle = handle; Original = MemoryNative.ReadPolicy(handle); }
        internal void Apply(int megabytes)
        {
            var before = MemoryNative.ReadPolicy(Handle); var target = MemoryNative.LimitedPolicy(before, megabytes);
            MemoryNative.WritePolicy(Handle, target);
            try {
                var actual = MemoryNative.ReadPolicy(Handle);
                if (!actual.HardMaximum || actual.Maximum != target.Maximum) throw new IOException("Windows 没有确认新的常驻内存上限。");
                Megabytes = megabytes;
            }
            catch { MemoryNative.WritePolicy(Handle, before); throw; }
        }
        internal string Restore()
        {
            if (!MemoryNative.Alive(Handle)) { Megabytes = 0; return "客户端已退出。"; }
            if (Megabytes > 0) {
                var current = MemoryNative.ReadPolicy(Handle);
                if (!current.HardMaximum || current.Maximum.ToUInt64() != (ulong)Megabytes * (ulong)MemoryNative.Megabyte) {
                    Megabytes = 0; return "该限制已被其他程序改变，已保留现有设置。";
                }
                MemoryNative.WritePolicy(Handle, Original); Megabytes = 0;
            }
            return "已恢复该客户端原来的内存策略。";
        }
        public void Dispose() { try { Restore(); } finally { Handle.Dispose(); } }
    }

    internal sealed class MemoryController : IDisposable
    {
        private readonly object sync = new object();
        private readonly Dictionary<string, WorkingSetLease> limits = new Dictionary<string, WorkingSetLease>();
        private readonly Dictionary<string, PublicRobloxAccount> accounts = new Dictionary<string, PublicRobloxAccount>();
        private readonly HashSet<string> automaticAccounts = new HashSet<string>();
        private bool disposed;
        internal static List<MemoryClient> Enumerate()
        {
            var clients = new List<MemoryClient>(); int session;
            using (var own = Process.GetCurrentProcess()) session = own.SessionId;
            foreach (string name in new[] { "RobloxPlayerBeta", "RobloxPlayer" }) foreach (var process in Process.GetProcessesByName(name)) using (process) {
                try {
                    if (!RobloxWindowCloser.IsTarget(process.ProcessName, process.SessionId, session) || process.HasExited) continue;
                    using (var handle = MemoryNative.OpenProcess(0x1000, false, process.Id)) {
                        if (handle.IsInvalid) continue;
                        var metrics = MemoryNative.ReadCounters(handle);
                        clients.Add(new MemoryClient { ProcessId = process.Id, SessionId = session, Started = MemoryNative.StartTime(handle), ImagePath = MemoryNative.ImagePath(handle), WorkingBytes = (long)metrics.WorkingSet.ToUInt64(), PrivateBytes = (long)metrics.PrivateUsage.ToUInt64() });
                    }
                }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { }
            }
            return clients.OrderBy(client => client.Started).ToList();
        }
        internal static SafeProcessHandle OpenClient(MemoryClient client)
        {
            if (client == null) throw new InvalidOperationException("请先选择客户端。");
            using (var own = Process.GetCurrentProcess()) using (var target = Process.GetProcessById(client.ProcessId))
                if (own.SessionId != client.SessionId || !RobloxWindowCloser.IsTarget(target.ProcessName, target.SessionId, own.SessionId)) throw new InvalidOperationException("目标不是当前会话的 Roblox 游戏客户端。");
            var handle = MemoryNative.OpenProcess(0x1100, false, client.ProcessId);
            try {
                if (handle.IsInvalid) throw MemoryNative.Error("无法管理该客户端");
                if (!MemoryNative.Alive(handle) || MemoryNative.StartTime(handle) != client.Started) throw new InvalidOperationException("原客户端已退出，请刷新列表重新选择。");
                string name = Path.GetFileNameWithoutExtension(MemoryNative.ImagePath(handle));
                if (name != "RobloxPlayerBeta" && name != "RobloxPlayer") throw new InvalidOperationException("进程路径与 Roblox 客户端不匹配。");
                return handle;
            }
            catch { handle.Dispose(); throw; }
        }
        internal static int MaximumMegabytes()
        {
            ulong total = MemoryNative.SystemStatus().TotalPhysical / (ulong)MemoryNative.Megabyte;
            return (int)Math.Max(256UL, Math.Min(UIntPtr.Size == 4 ? 2048UL : 65536UL, total > 64 ? total - 64 : 256));
        }
        internal static int ParseLimit(string text, int maximum)
        {
            int value;
            if (!Int32.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) || value < 256 || value > maximum) throw new ArgumentException("请输入 256～" + maximum + " 之间的整数 MB。");
            return value;
        }
        internal string Apply(MemoryClient client, int megabytes)
        {
            ParseLimit(megabytes.ToString(CultureInfo.InvariantCulture), MaximumMegabytes());
            lock (sync) {
                if (disposed) throw new ObjectDisposedException("MemoryController");
                WorkingSetLease lease;
                if (!limits.TryGetValue(client.Key, out lease)) {
                    var handle = OpenClient(client);
                    try { lease = new WorkingSetLease(handle); } catch { handle.Dispose(); throw; }
                    limits.Add(client.Key, lease);
                }
                try { lease.Apply(megabytes); }
                catch {
                    if (lease.Megabytes == 0) { limits.Remove(client.Key); lease.Dispose(); }
                    throw;
                }
                return "已设置 PID " + client.ProcessId + " 的常驻物理内存上限：" + megabytes + " MB。";
            }
        }
        internal int LimitFor(string key) { lock (sync) { WorkingSetLease lease; return limits.TryGetValue(key, out lease) ? lease.Megabytes : 0; } }
        internal string Remove(MemoryClient client)
        {
            lock (sync) {
                WorkingSetLease lease; if (!limits.TryGetValue(client.Key, out lease)) return "该客户端没有 Rain Strap 设置的限制。";
                string result = lease.Restore(); limits.Remove(client.Key); lease.Handle.Dispose(); return result;
            }
        }
        internal static string TrimClient(MemoryClient client)
        {
            using (var handle = OpenClient(client)) return "工作集暂时下降 " + (MemoryNative.Trim(handle) / (double)MemoryNative.Megabyte).ToString("0.0") + " MB；游戏继续运行时可能回升。";
        }
        internal static string TrimAll()
        {
            var clients = Enumerate(); if (clients.Count == 0) return "没有找到可读取的 Roblox 客户端。";
            int success = 0, failed = 0; long decrease = 0;
            foreach (var client in clients) {
                try { using (var handle = OpenClient(client)) decrease += MemoryNative.Trim(handle); success++; }
                catch (Win32Exception) { failed++; }
                catch (InvalidOperationException) { failed++; }
                catch (ArgumentException) { failed++; }
            }
            return "已清理 " + success + " 个客户端，工作集暂时下降 " + (decrease / (double)MemoryNative.Megabyte).ToString("0.0") + " MB" + (failed > 0 ? "；" + failed + " 个失败或已退出" : "") + "。占用可能回升。";
        }
        internal PublicRobloxAccount AccountFor(string key) { lock (sync) { PublicRobloxAccount account; return accounts.TryGetValue(key, out account) ? account : null; } }
        internal void Bind(string key, PublicRobloxAccount account) { lock (sync) { if (!disposed) { accounts[key] = account; automaticAccounts.Remove(key); } } }
        internal bool IsAutomatic(string key) { lock (sync) return automaticAccounts.Contains(key); }
        internal bool BindAutomatic(string key, PublicRobloxAccount account)
        {
            lock (sync) {
                if (disposed || (accounts.ContainsKey(key) && !automaticAccounts.Contains(key))) return false;
                accounts[key] = account; automaticAccounts.Add(key); return true;
            }
        }
        internal void ClearAutomatic(string key) { lock (sync) if (automaticAccounts.Remove(key)) accounts.Remove(key); }
        internal void ResumeAutomatic(string key) { lock (sync) { accounts.Remove(key); automaticAccounts.Remove(key); } }
        internal void PruneAccounts(IList<MemoryClient> clients)
        {
            var live = new HashSet<string>(clients.Select(client => client.Key));
            lock (sync) foreach (string key in accounts.Keys.Where(key => !live.Contains(key)).ToArray()) { accounts.Remove(key); automaticAccounts.Remove(key); }
        }
        internal void Prune()
        {
            lock (sync) foreach (string key in limits.Where(pair => !MemoryNative.Alive(pair.Value.Handle)).Select(pair => pair.Key).ToArray()) { limits[key].Handle.Dispose(); limits.Remove(key); accounts.Remove(key); automaticAccounts.Remove(key); }
        }
        public void Dispose()
        {
            lock (sync) {
                if (disposed) return; disposed = true;
                foreach (var lease in limits.Values) {
                    try { lease.Dispose(); } catch (Win32Exception exception) { Trace.WriteLine("恢复内存策略失败：" + exception.Message); }
                }
                limits.Clear(); accounts.Clear(); automaticAccounts.Clear();
            }
        }
    }
}
