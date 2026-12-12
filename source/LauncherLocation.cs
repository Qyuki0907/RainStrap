using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace RainStrap
{
    internal static class LauncherLocation
    {
        internal const string HostVariable = "RAINSTRAP_HOST_EXECUTABLE";
        internal static readonly string Core = typeof(LauncherLocation).Assembly.Location;
        internal static readonly string BaseDirectory = FindBaseDirectory(Core);
        internal static readonly string Executable = Resolve(Core, Environment.GetEnvironmentVariable(HostVariable), MatchingPayload);

        internal static string FindBaseDirectory(string core)
        {
            var current = new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(core)));
            if (current.Parent != null && current.Parent.Name == "runtime" && current.Parent.Parent != null && current.Parent.Parent.Name == "config") {
                var data = current.Parent.Parent.Parent;
                if (data != null && data.Name == "RainStrapData" && data.Parent != null) return data.Parent.FullName;
            }
            return current.FullName;
        }

        internal static string Resolve(string core, string supplied, Func<string, string, bool> matching)
        {
            core = Path.GetFullPath(core);
            string directory = FindBaseDirectory(core);
            if (String.Equals(directory, Path.GetDirectoryName(core), StringComparison.OrdinalIgnoreCase)) return core;
            string host = HostInDirectory(supplied, directory);
            if (host != null && matching(host, core)) return host;
            string canonical = Path.Combine(directory, "RainStrap.exe");
            return File.Exists(canonical) && matching(canonical, core) ? canonical : core;
        }

        private static string HostInDirectory(string input, string directory)
        {
            if (String.IsNullOrWhiteSpace(input) || !Path.IsPathRooted(input)) return null;
            try {
                string path = Path.GetFullPath(input);
                return String.Equals(Path.GetDirectoryName(path), directory, StringComparison.OrdinalIgnoreCase) && String.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path) ? path : null;
            }
            catch (ArgumentException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (PathTooLongException) { return null; }
        }

        [DllImport("kernel32.dll", EntryPoint = "LoadLibraryExW", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);
        [DllImport("kernel32.dll", EntryPoint = "FindResourceW")] private static extern IntPtr FindResource(IntPtr module, IntPtr name, IntPtr type);
        [DllImport("kernel32.dll")] private static extern uint SizeofResource(IntPtr module, IntPtr resource);
        [DllImport("kernel32.dll")] private static extern IntPtr LoadResource(IntPtr module, IntPtr resource);
        [DllImport("kernel32.dll")] private static extern IntPtr LockResource(IntPtr resource);
        [DllImport("kernel32.dll")] private static extern bool FreeLibrary(IntPtr module);

        internal static bool MatchingPayload(string host, string core)
        {
            IntPtr module = LoadLibraryEx(host, IntPtr.Zero, 0x00000002 | 0x00000020);
            if (module == IntPtr.Zero) return false;
            try {
                IntPtr resource = FindResource(module, new IntPtr(101), new IntPtr(10));
                uint size = resource == IntPtr.Zero ? 0 : SizeofResource(module, resource);
                if (size == 0 || size > 33554432) return false;
                var info = new FileInfo(core); if (!info.Exists || info.Length != size) return false;
                IntPtr bytes = LockResource(LoadResource(module, resource)); if (bytes == IntPtr.Zero) return false;
                byte[] payload = new byte[(int)size]; Marshal.Copy(bytes, payload, 0, payload.Length);
                using (var hash = SHA256.Create()) using (var stream = File.OpenRead(core))
                    return Convert.ToBase64String(hash.ComputeHash(payload)) == Convert.ToBase64String(hash.ComputeHash(stream));
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            finally { FreeLibrary(module); }
        }
    }
}
