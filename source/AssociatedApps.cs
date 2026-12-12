using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace RainStrap
{
    internal static class AssociatedApps
    {
        internal static string NormalizePath(string path)
        {
            if (String.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path) || Path.GetPathRoot(path).Length < 3 ||
                !String.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("请选择有效的 EXE 程序。");
            return Path.GetFullPath(path);
        }

        internal static void Validate(string[] paths)
        {
            if (paths == null) throw new InvalidDataException("关联软件名单无效。");
            var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in paths)
                if (!unique.Add(NormalizePath(path))) throw new InvalidDataException("关联软件名单有重复程序。");
        }

        internal static ProcessStartInfo StartInfo(string path)
        {
            return new ProcessStartInfo(path) { WorkingDirectory = Path.GetDirectoryName(path), UseShellExecute = false };
        }

        internal static string[] Start(string[] paths, CancellationToken token)
        {
            var failed = new List<string>();
            if (paths.Length == 0) return failed.ToArray();
            int session;
            using (var current = Process.GetCurrentProcess()) session = current.SessionId;
            using (var gate = new Mutex(false, @"Local\RainStrap.AssociatedApps"))
            {
                bool acquired;
                try { acquired = gate.WaitOne(TimeSpan.FromSeconds(5)); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired) return Array.ConvertAll(paths, Path.GetFileName);
                try
                {
                    foreach (string path in paths)
                    {
                        token.ThrowIfCancellationRequested();
                        try
                        {
                            string executable = NormalizePath(path);
                            if (IsRunning(executable, session)) continue;
                            using (var process = Process.Start(StartInfo(executable)))
                                if (process == null) failed.Add(Path.GetFileName(executable));
                        }
                        catch (Exception error)
                        {
                            if (!(error is Win32Exception) && !(error is IOException) && !(error is InvalidOperationException) &&
                                !(error is UnauthorizedAccessException) && !(error is System.Security.SecurityException)) throw;
                            failed.Add(Path.GetFileName(path));
                        }
                    }
                }
                finally { gate.ReleaseMutex(); }
            }
            return failed.ToArray();
        }

        private static bool IsRunning(string path, int session)
        {
            bool running = false;
            foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path))) using (process)
            {
                if (running) continue;
                try
                {
                    if (process.SessionId != session) continue;
                    using (var handle = MemoryNative.OpenProcess(0x1000, false, process.Id))
                        running = !handle.IsInvalid && String.Equals(MemoryNative.ImagePath(handle), path, StringComparison.OrdinalIgnoreCase);
                }
                catch (Win32Exception) { }
                catch (InvalidOperationException) { }
            }
            return running;
        }
    }
}
