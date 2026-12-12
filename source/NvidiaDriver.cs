// NVAPI DRS layout and setting IDs referenced from Voidstrap (MIT, Bratic 2026).
// This implementation uses the installed NVIDIA driver, never the global/base profile.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace RainStrap
{
    public sealed class NvidiaOwned { public uint? Original { get; set; } public uint Applied { get; set; } public uint? PreviousApplied { get; set; } }
    internal static class NvidiaDriver
    {
        internal static readonly uint[] KnownIds = { 390467, 277041152, 277041154, 277041157, 2945366, 549198379, 283385345, 283385347, 10011052, 276089202, 276757595, 276652957, 545898348, 7573135, 9990737 };
        internal static bool ValidValue(uint id, uint value)
        {
            if (!KnownIds.Contains(id)) return false;
            if (id == 7573135) { int signed = unchecked((int)value); return signed >= -32 && signed <= 120; }
            if (id == 277041154 || id == 277041157) return value <= 1000;
            if (id == 390467) return value <= 2;
            if (id == 9990737) return value <= 4;
            if (id == 2945366) return new uint[] { 0, 1, 2, 4, 8, 16, 511 }.Contains(value);
            return value <= 1;
        }
        private static readonly object Gate = new object();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr LoadLibrary(string file);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] private static extern IntPtr GetProcAddress(IntPtr library, string name);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr Query(uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int NoArgs();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int CreateSession(out IntPtr session);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SessionCall(IntPtr session);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int FindProfile(IntPtr session, IntPtr name, out IntPtr profile);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int FindApp(IntPtr session, IntPtr name, out IntPtr profile, IntPtr app);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int CreateProfile(IntPtr session, IntPtr info, out IntPtr profile);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int BufferCall(IntPtr session, IntPtr profile, IntPtr buffer);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetSetting(IntPtr session, IntPtr profile, uint id, IntPtr buffer);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DeleteSetting(IntPtr session, IntPtr profile, uint id);
        private static Query query;
        private static IntPtr library;
        private static T Api<T>(uint id) where T : class
        {
            if (query == null) {
                library = LoadLibrary(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), Environment.Is64BitProcess ? "nvapi64.dll" : "nvapi.dll"));
                if (library == IntPtr.Zero) throw new NotSupportedException("未找到 NVIDIA 驱动；此分区仅支持 NVIDIA 显卡。");
                IntPtr pointer = GetProcAddress(library, "nvapi_QueryInterface"); if (pointer == IntPtr.Zero) throw new NotSupportedException("驱动未提供 NVAPI。");
                query = (Query)Marshal.GetDelegateForFunctionPointer(pointer, typeof(Query));
                Check(((NoArgs)Marshal.GetDelegateForFunctionPointer(query(0x0150E828), typeof(NoArgs)))(), "初始化 NVIDIA");
            }
            IntPtr function = query(id); if (function == IntPtr.Zero) throw new NotSupportedException("NVIDIA 驱动不支持此设置接口。");
            return Marshal.GetDelegateForFunctionPointer(function, typeof(T)) as T;
        }
        private static void Check(int code, string action) { if (code == -137) throw new UnauthorizedAccessException("NVIDIA 驱动要求管理员权限。"); if (code != 0) throw new InvalidOperationException(action + "失败，NVAPI " + code + "；尚未保存本次更改。"); }
        private sealed class Buffer : IDisposable
        {
            internal IntPtr Ptr; internal Buffer(int size) { Ptr = Marshal.AllocHGlobal(size); Marshal.Copy(new byte[size], 0, Ptr, size); Marshal.WriteInt32(Ptr, size | (1 << 16)); }
            internal void Text(int offset, string text) { var bytes = Encoding.Unicode.GetBytes(text); if (bytes.Length > 4094) throw new ArgumentException("NVIDIA 名称过长。"); Marshal.Copy(bytes, 0, IntPtr.Add(Ptr, offset), bytes.Length); }
            public void Dispose() { Marshal.FreeHGlobal(Ptr); }
        }
        private sealed class Session : IDisposable
        {
            internal IntPtr Ptr;
            internal Session() { Check(Api<CreateSession>(0x0694D52E)(out Ptr), "创建驱动会话"); try { Check(Api<SessionCall>(0x375DBD6B)(Ptr), "读取驱动设置"); } catch { Dispose(); throw; } }
            public void Dispose() { if (Ptr != IntPtr.Zero) { Api<SessionCall>(0xDAD9CFF8)(Ptr); Ptr = IntPtr.Zero; } }
        }
        private static IntPtr Profile(IntPtr session, string executable, bool create)
        {
            IntPtr profile; using (var name = new Buffer(4100)) using (var app = new Buffer(12296)) {
                name.Text(0, executable); int status = Api<FindApp>(0xEEE566B2)(session, name.Ptr, out profile, app.Ptr);
                if (status == 0) return profile; if (status != -166 && status != -163) Check(status, "查找游戏配置");
            }
            if (!create) return IntPtr.Zero;
            string title = "Rain Strap " + executable;
            using (var name = new Buffer(4100)) { name.Text(0, title); int status = Api<FindProfile>(0x7E4A9A0B)(session, name.Ptr, out profile); if (status != 0 && status != -163) Check(status, "查找配置档"); if (status != 0) using (var info = new Buffer(4116)) { info.Text(4, title); Check(Api<CreateProfile>(0xCC176068)(session, info.Ptr, out profile), "创建游戏配置档"); } }
            using (var app = new Buffer(12296)) { app.Text(8, executable); app.Text(4104, "Rain Strap"); Check(Api<BufferCall>(0x4347A9DE)(session, profile, app.Ptr), "关联游戏程序"); }
            return profile;
        }
        private static uint? Read(IntPtr session, IntPtr profile, uint id) { return Read(session, profile, id, false); }
        private static uint? Read(IntPtr session, IntPtr profile, uint id, bool localOnly)
        {
            if (profile == IntPtr.Zero) return null;
            using (var setting = new Buffer(12320)) { int status = Api<GetSetting>(0x73BF8338)(session, profile, id, setting.Ptr); if (status == -160) return null; Check(status, "读取设置"); if (Marshal.ReadInt32(setting.Ptr, 4104) != 0) throw new InvalidDataException("NVIDIA 设置并非 DWORD。"); if (localOnly && (Marshal.ReadInt32(setting.Ptr, 4108) != 0 || Marshal.ReadInt32(setting.Ptr, 4112) != 0)) return null; return unchecked((uint)Marshal.ReadInt32(setting.Ptr, 8220)); }
        }
        private static void Write(IntPtr session, IntPtr profile, uint id, uint? value)
        {
            if (!value.HasValue) { int status = Api<DeleteSetting>(0xE4A26362)(session, profile, id); if (status != -160) Check(status, "恢复设置"); return; }
            using (var setting = new Buffer(12320)) { Marshal.WriteInt32(setting.Ptr, 4100, unchecked((int)id)); Marshal.WriteInt32(setting.Ptr, 8220, unchecked((int)value.Value)); Check(Api<BufferCall>(0x577DD202)(session, profile, setting.Ptr), "修改驱动设置"); }
        }
        internal static string Probe()
        {
            lock (Gate) { using (var session = new Session()) { var profile = Profile(session.Ptr, "RobloxPlayerBeta.exe", false); return profile == IntPtr.Zero ? "已连接 NVIDIA 驱动 · 尚无 Roblox 专用配置" : "已连接 NVIDIA 驱动 · Roblox 专用配置可用"; } }
        }
        internal static Dictionary<string, uint> ReadCurrent()
        {
            lock (Gate) { using (var session = new Session()) { var profile = Profile(session.Ptr, "RobloxPlayerBeta.exe", false); var output = new Dictionary<string, uint>(); foreach (uint id in KnownIds) { var value = Read(session.Ptr, profile, id); if (value.HasValue) output[id.ToString(CultureInfo.InvariantCulture)] = value.Value; } return output; } }
        }
        internal static string Apply(FlagWorkspaceOptions options, bool restore)
        {
            options.Validate();
            var path = Path.Combine(AppPaths.RainStrapData, "nvidia-owned.json"); Directory.CreateDirectory(AppPaths.RainStrapData);
            lock (Gate) using (AtomicJsonFile.AcquireLock(path)) using (var session = new Session()) {
                var json = new JavaScriptSerializer();
                if (File.Exists(path) && new FileInfo(path).Length > 1048576) throw new InvalidDataException("驱动备份过大，未修改设置。");
                var owned = File.Exists(path) ? json.Deserialize<Dictionary<string, Dictionary<string, NvidiaOwned>>>(File.ReadAllText(path)) : new Dictionary<string, Dictionary<string, NvidiaOwned>>();
                if (owned == null) throw new InvalidDataException("驱动备份损坏，未改动驱动。");
                var apps = options.Target == "Studio" ? new[] { "RobloxStudioBeta.exe" } : options.Target == "Both" ? new[] { "RobloxPlayerBeta.exe", "RobloxStudioBeta.exe" } : new[] { "RobloxPlayerBeta.exe" }; int changed = 0;
                foreach (string app in apps) {
                    Dictionary<string, NvidiaOwned> previous; if (!owned.TryGetValue(app, out previous)) previous = new Dictionary<string, NvidiaOwned>();
                    IntPtr profile = Profile(session.Ptr, app, !restore && options.Nvidia.Count > 0); if (profile == IntPtr.Zero) continue;
                    if (restore) {
                        foreach (var pair in previous.ToArray()) { uint id = UInt32.Parse(pair.Key, CultureInfo.InvariantCulture); if (!KnownIds.Contains(id) || pair.Value == null) throw new InvalidDataException("驱动备份条目无效。"); var current = Read(session.Ptr, profile, id, true); if (current == pair.Value.Applied || (pair.Value.PreviousApplied.HasValue && current == pair.Value.PreviousApplied)) { Write(session.Ptr, profile, id, pair.Value.Original); changed++; } }
                    } else foreach (var pair in options.Nvidia) {
                        uint id = UInt32.Parse(pair.Key, CultureInfo.InvariantCulture); var original = Read(session.Ptr, profile, id, true); if (original == pair.Value) continue;
                        NvidiaOwned entry; if (!previous.TryGetValue(pair.Key, out entry) || entry == null || (original != entry.Applied && original != entry.PreviousApplied && original != entry.Original)) entry = new NvidiaOwned { Original = original };
                        entry.PreviousApplied = original;
                        entry.Applied = pair.Value; previous[pair.Key] = entry; Write(session.Ptr, profile, id, pair.Value); changed++;
                    }
                    owned[app] = previous;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                AtomicJsonFile.Write(path, json.Serialize(owned), File.Exists(path) ? File.ReadAllBytes(path) : null, true);
                Check(Api<SessionCall>(0xFCBC7E14)(session.Ptr), "保存驱动配置");
                if (restore) { foreach (string app in apps) owned.Remove(app); AtomicJsonFile.Write(path, json.Serialize(owned), File.ReadAllBytes(path), true); }
                return (restore ? "已恢复 " : "已应用 ") + changed + " 项 NVIDIA 专用设置；保留其他程序的后续修改。驱动覆盖不保证游戏支持 DLSS 等原生功能。";
            }
        }
        internal static async Task<string> ApplyAsync(FlagWorkspaceOptions options, bool restore)
        {
            try { return await Task.Run(() => Apply(options, restore)); }
            catch (UnauthorizedAccessException) { }
            {
                string path = Path.Combine(AppPaths.RainStrapData, "nv-request-" + Guid.NewGuid().ToString("N") + ".json"); Directory.CreateDirectory(AppPaths.RainStrapData); File.WriteAllText(path, new JavaScriptSerializer().Serialize(options));
                try {
                    var start = new ProcessStartInfo(AppPaths.LauncherExecutable, "--apply-nvidia " + WindowsArguments.QuoteArgument(path) + (restore ? " restore" : " apply")) { UseShellExecute = true, Verb = "runas" };
                    using (var child = Process.Start(start)) { if (child == null) throw new IOException("无法启动驱动助手。"); await Task.Run(() => child.WaitForExit()); if (child.ExitCode != 0) throw new IOException("驱动应用未完成；原生助手报告错误或授权被取消。"); }
                    return restore ? "驱动助手已完成恢复。" : "驱动助手已完成应用。";
                } finally { File.Delete(path); }
            }
        }
        internal static int RunHelper(string[] args)
        {
            if (args.Length != 3 || (args[2] != "apply" && args[2] != "restore")) return 1;
            string path = Path.GetFullPath(args[1]); if (!Path.GetDirectoryName(path).Equals(Path.GetFullPath(AppPaths.RainStrapData), StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(path).StartsWith("nv-request-", StringComparison.Ordinal) || !path.EndsWith(".json", StringComparison.Ordinal) || new FileInfo(path).Length > 65536 || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return 1;
            try { Apply(new JavaScriptSerializer().Deserialize<FlagWorkspaceOptions>(File.ReadAllText(path)), args[2] == "restore"); return 0; } catch (Exception error) { AppMessage.Show(error.Message, "Rain Strap · NVIDIA"); return 1; }
        }
    }
}
