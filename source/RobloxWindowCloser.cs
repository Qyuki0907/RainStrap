using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace RainStrap
{
    internal static class RobloxWindowCloser
    {
        internal static bool IsTarget(string name, int session, int currentSession)
        {
            return session == currentSession && (String.Equals(name, "RobloxPlayerBeta", StringComparison.OrdinalIgnoreCase) || String.Equals(name, "RobloxPlayer", StringComparison.OrdinalIgnoreCase));
        }
        internal static Task<string> CloseAllAsync()
        {
            return Task.Run(delegate {
                int session;
                using (var own = Process.GetCurrentProcess()) session = own.SessionId;
                int closed = 0, failed = 0;
                foreach (string name in new string[] { "RobloxPlayerBeta", "RobloxPlayer" })
                    foreach (var process in ProcessStarter.GetProcesses(name))
                        using (process)
                        {
                            try {
                                if (!IsTarget(process.ProcessName, process.SessionId, session)) continue;
                                if (process.HasExited) continue;
                                if (process.CloseMainWindow() && process.WaitForExit(1500)) { closed++; continue; }
                                if (!process.HasExited) process.Kill();
                                if (process.WaitForExit(2000)) closed++; else failed++;
                            }
                            catch (InvalidOperationException) { }
                            catch (System.ComponentModel.Win32Exception) { failed++; }
                        }
                return "已关闭 " + closed + " 个 Roblox 游戏进程" + (failed > 0 ? "，" + failed + " 个未能退出。" : "。");
            });
        }
    }
}
