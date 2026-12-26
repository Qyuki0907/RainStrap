using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace RainStrap
{
    internal static class SystemMemoryCleaner
    {
        internal const int ResultMarker = 0x5200;
        private static readonly string[] StepNames = { "进程工作集", "系统文件缓存", "待机缓存" };

        internal static string Request()
        {
            return Request(StartHelper, () => MemoryNative.SystemStatus().AvailablePhysical);
        }

        private static int StartHelper()
        {
            var info = new ProcessStartInfo(AppPaths.LauncherExecutable, "--clean-system-memory") {
                UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden
            };
            using (var helper = Process.Start(info)) {
                if (helper == null) throw new InvalidOperationException("未能启动系统清理助手。");
                helper.WaitForExit(); return helper.ExitCode;
            }
        }

        internal static string Request(Func<int> launch, Func<ulong> available)
        {
            ulong before = available();
            try {
                int result = launch();
                if ((result & ~7) != ResultMarker) return "整机清理未返回有效结果，无法确认完成情况。";
                try { return Describe(result, before, available()); }
                catch (Win32Exception) { return DescribeSteps(result) + "；系统内存采样失败，无法计算变化。"; }
            }
            catch (Win32Exception exception) {
                if (exception.NativeErrorCode == 1223) return "已取消管理员授权，未执行整机清理。";
                throw;
            }
        }

        internal static int RunElevated()
        {
            using (var identity = WindowsIdentity.GetCurrent())
                if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) return 1;
            return ExecuteSteps(SystemMemoryNative.EmptyWorkingSets, SystemMemoryNative.EmptyFileCache, SystemMemoryNative.PurgeStandby);
        }

        internal static int ExecuteSteps(Action workingSets, Action fileCache, Action standby)
        {
            var actions = new[] { workingSets, fileCache, standby }; int result = ResultMarker;
            for (int index = 0; index < actions.Length; index++) {
                try { actions[index](); result |= 1 << index; }
                catch (Win32Exception) { }
                catch (NotSupportedException) { }
                catch (EntryPointNotFoundException) { }
                catch (DllNotFoundException) { }
            }
            return result;
        }

        internal static string DescribeSteps(int result)
        {
            if ((result & ~7) != ResultMarker) throw new ArgumentException("系统清理结果无效。");
            var steps = new string[StepNames.Length];
            for (int index = 0; index < steps.Length; index++) steps[index] = StepNames[index] + ((result & (1 << index)) != 0 ? "：完成" : "：未完成（权限不足或系统不支持）");
            return String.Join("；", steps);
        }

        internal static string Describe(int result, ulong before, ulong after)
        {
            double change = ((double)after - before) / MemoryNative.Megabyte;
            return DescribeSteps(result) + "。系统可用内存 " + (before / (double)MemoryNative.Megabyte / 1024).ToString("0.00", CultureInfo.InvariantCulture) + " → " + (after / (double)MemoryNative.Megabyte / 1024).ToString("0.00", CultureInfo.InvariantCulture) + " GB（变化 " + change.ToString("+0;-0;0", CultureInfo.InvariantCulture) + " MB）。待机缓存原本属于可用内存；占用会随使用回升。";
        }
    }

    internal static class SystemMemoryNative
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Luid { internal uint Low; internal int High; }
        [StructLayout(LayoutKind.Sequential)]
        private struct TokenPrivileges { internal uint Count; internal Luid Luid; internal uint Attributes; }
        [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr process, uint access, out SafeAccessTokenHandle token);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool LookupPrivilegeValue(string system, string name, out Luid luid);
        [DllImport("advapi32.dll", SetLastError = true)] private static extern bool AdjustTokenPrivileges(SafeAccessTokenHandle token, bool disableAll, ref TokenPrivileges state, uint length, out TokenPrivileges previous, out uint returned);
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetSystemFileCacheSize(UIntPtr minimum, UIntPtr maximum, uint flags);
        [DllImport("ntdll.dll")] private static extern int NtSetSystemInformation(int informationClass, ref int information, uint length);
        [DllImport("ntdll.dll")] private static extern uint RtlNtStatusToDosError(int status);

        private sealed class Privilege : IDisposable
        {
            private SafeAccessTokenHandle token;
            private TokenPrivileges previous;
            private bool adjusted;
            internal Privilege(string name)
            {
                try {
                    if (!OpenProcessToken(GetCurrentProcess(), 0x28, out token)) throw new Win32Exception(Marshal.GetLastWin32Error());
                    Luid luid; if (!LookupPrivilegeValue(null, name, out luid)) throw new Win32Exception(Marshal.GetLastWin32Error());
                    var requested = new TokenPrivileges { Count = 1, Luid = luid, Attributes = 2 }; uint returned;
                    bool success = AdjustTokenPrivileges(token, false, ref requested, (uint)Marshal.SizeOf(typeof(TokenPrivileges)), out previous, out returned);
                    int error = Marshal.GetLastWin32Error();
                    if (!success || error != 0) throw new Win32Exception(error);
                    adjusted = true;
                }
                catch { Dispose(); throw; }
            }
            public void Dispose()
            {
                if (token == null) return;
                if (adjusted) { TokenPrivileges ignored; uint returned; AdjustTokenPrivileges(token, false, ref previous, (uint)Marshal.SizeOf(typeof(TokenPrivileges)), out ignored, out returned); }
                token.Dispose(); token = null;
            }
        }

        internal static void EmptyWorkingSets() { MemoryListCommand(2); }
        internal static void PurgeStandby() { MemoryListCommand(4); }
        private static void MemoryListCommand(int command)
        {
            using (var privilege = new Privilege("SeProfileSingleProcessPrivilege")) {
                int status = NtSetSystemInformation(80, ref command, sizeof(int));
                if (status < 0) throw new Win32Exception((int)RtlNtStatusToDosError(status));
            }
        }
        internal static void EmptyFileCache()
        {
            using (var privilege = new Privilege("SeIncreaseQuotaPrivilege")) {
                var trim = UIntPtr.Size == 8 ? new UIntPtr(UInt64.MaxValue) : new UIntPtr(UInt32.MaxValue);
                if (!SetSystemFileCacheSize(trim, trim, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
            }
        }
    }
}
