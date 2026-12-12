using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace RainStrap
{
    internal sealed class AppAudioSnapshot
    {
        internal int Devices, Sessions, Failures;
        internal int Minimum = 100, Maximum = -1;
        internal string Error = "";
    }

    internal static class WindowsAppAudio
    {
        private static readonly Guid EventContext = new Guid("A6F8112E-0A48-45F4-9EB2-51A290E128AC");
        internal static bool IsRoblox(uint pid)
        {
            if (pid == 0 || pid > Int32.MaxValue) return false;
            try {
                using (var process = Process.GetProcessById((int)pid))
                using (var own = Process.GetCurrentProcess())
                    return RobloxWindowCloser.IsTarget(process.ProcessName, process.SessionId, own.SessionId);
            } catch (Exception) { return false; }
        }
        private static void Check(int result) { if (result < 0) Marshal.ThrowExceptionForHR(result); }
        private static void Release(object value) { if (value != null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value); }
        internal static AppAudioSnapshot Scan(int desired, long revision, Dictionary<string, long> applied, Func<uint, bool> matches)
        {
            if (desired < -1 || desired > 100) throw new ArgumentOutOfRangeException("desired");
            var snapshot = new AppAudioSnapshot();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var processMatches = new Dictionary<uint, bool>();
            IMMDeviceEnumerator enumerator = null; IMMDeviceCollection devices = null;
            try {
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
                Check(enumerator.EnumAudioEndpoints(0, 1, out devices));
                uint count; Check(devices.GetCount(out count)); snapshot.Devices = (int)count;
                for (uint index = 0; index < count; index++) {
                    IMMDevice device = null; object activated = null; IAudioSessionEnumerator sessions = null;
                    try {
                        Check(devices.Item(index, out device)); Guid id = typeof(IAudioSessionManager2).GUID;
                        Check(device.Activate(ref id, 23, IntPtr.Zero, out activated));
                        Check(((IAudioSessionManager2)activated).GetSessionEnumerator(out sessions));
                        int length; Check(sessions.GetCount(out length));
                        for (int at = 0; at < length; at++) {
                            IAudioSessionControl session = null;
                            try {
                                Check(sessions.GetSession(at, out session));
                                int state; Check(session.GetState(out state)); if (state == 2) continue;
                                var info = (IAudioSessionControl2)session; uint pid; Check(info.GetProcessId(out pid));
                                bool match; if (!processMatches.TryGetValue(pid, out match)) { match = matches(pid); processMatches[pid] = match; }
                                if (!match) continue;
                                string key; Check(info.GetSessionInstanceIdentifier(out key)); seen.Add(key);
                                var volume = (ISimpleAudioVolume)session;
                                long previous;
                                if (desired >= 0 && (!applied.TryGetValue(key, out previous) || previous != revision)) {
                                    Guid context = EventContext; Check(volume.SetMasterVolume(desired / 100f, ref context));
                                    if (desired > 0) Check(volume.SetMute(false, ref context));
                                    applied[key] = revision;
                                }
                                float level; bool muted; Check(volume.GetMasterVolume(out level)); Check(volume.GetMute(out muted));
                                int percent = muted ? 0 : (int)Math.Round(level * 100);
                                snapshot.Minimum = Math.Min(snapshot.Minimum, percent); snapshot.Maximum = Math.Max(snapshot.Maximum, percent); snapshot.Sessions++;
                            } catch (Exception error) { snapshot.Failures++; snapshot.Error = error.Message; }
                            finally { Release(session); }
                        }
                    } catch (Exception error) { snapshot.Failures++; snapshot.Error = error.Message; }
                    finally { Release(sessions); Release(activated); Release(device); }
                }
                foreach (string key in new List<string>(applied.Keys)) if (!seen.Contains(key)) applied.Remove(key);
            } catch (Exception error) { snapshot.Failures++; snapshot.Error = error.Message; }
            finally { Release(devices); Release(enumerator); }
            return snapshot;
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class MMDeviceEnumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator { [PreserveSig] int EnumAudioEndpoints(int flow, uint state, out IMMDeviceCollection devices); }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection { [PreserveSig] int GetCount(out uint count); [PreserveSig] int Item(uint index, out IMMDevice device); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice { [PreserveSig] int Activate(ref Guid id, uint context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result); }
        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionManager2
        {
            [PreserveSig] int GetAudioSessionControl(ref Guid id, uint flags, out IAudioSessionControl control);
            [PreserveSig] int GetSimpleAudioVolume(ref Guid id, uint flags, out ISimpleAudioVolume volume);
            [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
        }
        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionEnumerator { [PreserveSig] int GetCount(out int count); [PreserveSig] int GetSession(int index, out IAudioSessionControl session); }
        [ComImport, Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl { [PreserveSig] int GetState(out int state); }
        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl2
        {
            [PreserveSig] int GetState(out int state);
            [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid context);
            [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
            [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid context);
            [PreserveSig] int GetGroupingParam(out Guid grouping);
            [PreserveSig] int SetGroupingParam(ref Guid grouping, ref Guid context);
            [PreserveSig] int RegisterAudioSessionNotification(IntPtr notification);
            [PreserveSig] int UnregisterAudioSessionNotification(IntPtr notification);
            [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string identifier);
            [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string identifier);
            [PreserveSig] int GetProcessId(out uint pid);
        }
        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISimpleAudioVolume
        {
            [PreserveSig] int SetMasterVolume(float value, ref Guid context);
            [PreserveSig] int GetMasterVolume(out float value);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, ref Guid context);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
        }
    }

    internal sealed class RobloxAudioController : IDisposable
    {
        private readonly Dispatcher dispatcher;
        private readonly DispatcherTimer poll, debounce;
        private readonly Dictionary<string, long> applied = new Dictionary<string, long>(StringComparer.Ordinal);
        private readonly Action<AppAudioSnapshot> updated;
        private int desired;
        private long revision;
        private bool busy, pending, disposed;
        internal RobloxAudioController(Dispatcher ui, int initial, Action<AppAudioSnapshot> onUpdate)
        {
            dispatcher = ui; desired = initial; updated = onUpdate;
            poll = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromSeconds(2) };
            debounce = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromMilliseconds(80) };
            poll.Tick += delegate { Request(); }; debounce.Tick += delegate { debounce.Stop(); Request(); };
            poll.Start(); Request();
        }
        internal void SetVolume(int percent)
        {
            if (percent < 0 || percent > 100) throw new ArgumentOutOfRangeException("percent");
            desired = percent; revision++; if (!debounce.IsEnabled) debounce.Start();
        }
        private void Request()
        {
            if (disposed) return;
            if (busy) { pending = true; return; }
            busy = true; int value = desired; long request = revision;
            Task.Run(() => WindowsAppAudio.Scan(value, request, applied, WindowsAppAudio.IsRoblox)).ContinueWith(task => {
                if (dispatcher.HasShutdownStarted) return;
                dispatcher.BeginInvoke(new Action(delegate {
                    try {
                        if (disposed || request != revision) return;
                        updated(task.IsFaulted ? new AppAudioSnapshot { Failures = 1, Error = task.Exception.GetBaseException().Message } : task.Result);
                    } finally { busy = false; if (pending && !disposed) { pending = false; Request(); } }
                }));
            });
        }
        public void Dispose() { disposed = true; poll.Stop(); debounce.Stop(); }
    }
}
