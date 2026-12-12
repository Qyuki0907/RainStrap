using System;
using System.IO;
using System.Threading;

namespace RainStrap
{
    internal sealed class ClientUpdateResult
    {
        internal string Player, Message;
        internal bool Updated, Current, Offline;
    }

    // Downloads into a separate version directory. Activation is the last step;
    // a failed or cancelled update never replaces the working client.
    internal static class ClientAutoUpdate
    {
        internal static ClientUpdateResult EnsureLatest(CancellationToken cancel, Action<double, string> report)
        {
            if (Program.Verification) throw new InvalidOperationException("Automatic updates are disabled in verification mode.");
            using (Acquire(cancel, report)) return EnsureLatestLocked(cancel, report);
        }

        internal static IDisposable Acquire(CancellationToken cancel, Action<double, string> report)
        {
            DateTime limit = DateTime.UtcNow.AddMinutes(10);
            while (true) {
                cancel.ThrowIfCancellationRequested();
                try { return ClientInstallStore.AcquireOperation(); }
                catch (IOException) {
                    if (DateTime.UtcNow >= limit) throw;
                    report(0, "正在等待另一个客户端更新任务…");
                    if (cancel.WaitHandle.WaitOne(500)) cancel.ThrowIfCancellationRequested();
                }
            }
        }

        internal static ClientUpdateResult EnsureLatestLocked(CancellationToken cancel, Action<double, string> report)
        {
            var result = Execute(cancel, report, ClientNetwork.Latest, NativeClientDiscovery.FindPlayer,
                delegate { return ClientInstallStore.Load(); },
                delegate(ClientRelease release, ManagedClientState state) {
                    ClientInstaller.Install(release, state.Root, cancel, report, ClientSignature.Verify);
                }, ClientInstallStore.Save, ClientSignature.Verify);
            RobloxPerformance.PreferHighPerformanceGpu(result.Player);
            return result;
        }

        // Injectable boundaries keep regression tests completely offline.
        internal static ClientUpdateResult Execute(CancellationToken cancel, Action<double, string> report,
            Func<CancellationToken, ClientRelease> latest, Func<string> find,
            Func<ManagedClientState> load, Action<ClientRelease, ManagedClientState> install,
            Action<ManagedClientState> save, Action<string> verify)
        {
            string fallback = null;
            try {
                cancel.ThrowIfCancellationRequested(); fallback = find();
                report(0, "正在检查 Roblox 最新版本…");
                ClientRelease release = latest(cancel); cancel.ThrowIfCancellationRequested();
                if (IsLatest(fallback, release)) {
                    verify(fallback);
                    return new ClientUpdateResult { Player = fallback, Current = true, Message = "Roblox 已是最新版本。" };
                }
                var state = load();
                report(0, "发现新版 Roblox，正在自动下载…");
                install(release, state); cancel.ThrowIfCancellationRequested();
                string player = Path.Combine(state.Root, "Versions", release.Hash, "RobloxPlayerBeta.exe");
                verify(player); cancel.ThrowIfCancellationRequested();
                // Keep the loaded state untouched until every installation check succeeds.
                save(new ManagedClientState { Root = state.Root, Active = release.Hash });
                return new ClientUpdateResult { Player = player, Updated = true, Current = true, Message = "Roblox 已自动更新到最新版本。" };
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception error) {
                if (!(error is IOException || error is System.Net.WebException || error is System.Security.SecurityException || error is UnauthorizedAccessException || error is ArgumentException || error is InvalidOperationException)) throw;
                if (fallback == null) throw new IOException("无法检查或下载 Roblox 最新版本，请检查网络后重试。", error);
                verify(fallback);
                return new ClientUpdateResult { Player = fallback, Offline = true, Message = "更新暂未完成，保留现有客户端；下次启动将重试。" };
            }
        }

        internal static bool IsLatest(string player, ClientRelease release)
        {
            return player != null && release != null && ClientNetwork.ValidHash(release.Hash) &&
                String.Equals(new DirectoryInfo(Path.GetDirectoryName(player)).Name, release.Hash, StringComparison.OrdinalIgnoreCase);
        }
    }
}
