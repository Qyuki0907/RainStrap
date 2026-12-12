using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;

namespace RainStrap
{
    internal static class RobloxPerformance
    {
        private const string GpuPreferences = @"Software\Microsoft\DirectX\UserGpuPreferences";
        private const string GpuPreference = "GpuPreference";
        private const string HighPerformanceGpu = "GpuPreference=2;";
        private const int ProcessPowerThrottling = 4;
        private const uint ExecutionSpeed = 1;
        private static readonly bool Supported = Environment.OSVersion.Version.Major >= 10;

        internal static void ApplyInstalled()
        {
            if (!Supported || Program.Verification) return;
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AddInstalledPath(paths, NativeClientDiscovery.FindInstalledPlayer);
            AddInstalledPath(paths, ClientInstallStore.ActivePlayer);
            foreach (var path in paths) PreferHighPerformanceGpu(path);
            if (paths.Count == 0) return;

            int session;
            using (var current = Process.GetCurrentProcess()) session = current.SessionId;
            foreach (var process in Process.GetProcessesByName("RobloxPlayerBeta")) using (process) {
                try {
                    if (process.SessionId == session && paths.Contains(process.MainModule.FileName))
                        PreferHighPerformancePower(process);
                }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { }
            }
        }

        private static void AddInstalledPath(HashSet<string> paths, Func<string> discover)
        {
            try {
                string path = discover();
                if (path != null) paths.Add(path);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
        }

        internal static void PreferHighPerformanceGpu(string player)
        {
            if (!Supported || Program.Verification || String.IsNullOrWhiteSpace(player)) return;
            try {
                if (!Path.IsPathRooted(player) || !File.Exists(player) ||
                    !String.Equals(Path.GetFileName(player), "RobloxPlayerBeta.exe", StringComparison.OrdinalIgnoreCase)) return;
                string fullPath = Path.GetFullPath(player);
                using (var key = Registry.CurrentUser.CreateSubKey(GpuPreferences)) {
                    if (key == null) return;
                    string current = key.GetValue(fullPath) as string;
                    string updated = WithHighPerformanceGpu(current);
                    if (current != updated) key.SetValue(fullPath, updated, RegistryValueKind.String);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
            catch (ArgumentException) { }
        }

        internal static string WithHighPerformanceGpu(string current)
        {
            var settings = (current ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            var preserved = settings.Where(value => {
                int separator = value.IndexOf('=');
                return separator < 0 || !String.Equals(value.Substring(0, separator).Trim(), GpuPreference, StringComparison.OrdinalIgnoreCase);
            }).ToArray();
            return (preserved.Length == 0 ? "" : String.Join(";", preserved) + ";") + HighPerformanceGpu;
        }

        internal static bool PreferHighPerformancePower(Process process)
        {
            if (!Supported || Program.Verification) return false;
            try {
                // HighQoS: explicitly disable execution-speed power throttling for this process.
                var state = new PowerThrottlingState { Version = 1, ControlMask = ExecutionSpeed };
                return SetProcessInformation(process.Handle, ProcessPowerThrottling, ref state,
                    (uint)Marshal.SizeOf(typeof(PowerThrottlingState)));
            }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { }
            catch (EntryPointNotFoundException) { }
            return false;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PowerThrottlingState
        {
            internal uint Version, ControlMask, StateMask;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetProcessInformation(IntPtr process, int informationClass,
            ref PowerThrottlingState information, uint informationSize);
    }
}
