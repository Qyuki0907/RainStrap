using System;
using System.Collections.Generic;
using System.IO;

namespace RainStrap
{
    internal static class LauncherLocationChecks
    {
        internal static void Run(string fixture, List<string> results)
        {
            string root = Path.Combine(fixture, "renamed 中文 launcher");
            string core = Path.Combine(root, "RainStrapData", "config", "runtime", new string('a', 64), "RainStrap.Core.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(core)); File.WriteAllText(core, "current core");
            string renamed = Path.Combine(root, "RainStrap V1.0.1.exe"); File.WriteAllText(renamed, "new native host");
            string canonical = Path.Combine(root, "RainStrap.exe"); File.WriteAllText(canonical, "old release");
            Check(LauncherLocation.FindBaseDirectory(core) == root, "Renamed launcher resolves the outer portable data directory without requiring RainStrap.exe", results);
            Check(LauncherLocation.Resolve(core, renamed, (host, payload) => host == renamed && payload == core) == renamed, "Video reproduction: renamed v1.0.1 host is selected even beside an old RainStrap.exe", results);
            Check(LauncherLocation.Resolve(core, null, (host, payload) => false) == core, "A mismatched canonical executable is never used; the current managed core is the safe fallback", results);
            Check(LauncherLocation.Resolve(core, renamed, (host, payload) => false) == core && LauncherLocation.Resolve(core, null, (host, payload) => host == canonical) == canonical, "Launcher identity requires the same embedded payload before reusing a native executable", results);
            string outside = Path.Combine(fixture, "outside.exe"); File.WriteAllText(outside, "unrelated");
            Check(LauncherLocation.Resolve(core, outside, (host, payload) => host == outside) == core && LauncherLocation.Resolve(core, "relative.exe", (host, payload) => false) == core, "Inherited host paths outside the portable directory and relative paths are ignored", results);
            string direct = Path.Combine(root, "direct", "RainStrap.Core.exe"); Directory.CreateDirectory(Path.GetDirectoryName(direct)); File.WriteAllText(direct, "direct development core");
            Check(LauncherLocation.Resolve(direct, renamed, (host, payload) => true) == direct && LauncherLocation.FindBaseDirectory(direct) == Path.GetDirectoryName(direct), "Direct managed execution uses the current executable and ignores stale inherited host identity", results);
            var app = NativeLauncher.BuildBootstrapStartInfo(null, true); var game = NativeLauncher.BuildBootstrapStartInfo("123456", false);
            Check(app.FileName == AppPaths.LauncherExecutable && game.FileName == AppPaths.LauncherExecutable && app.Arguments == "--bootstrap-app" && game.Arguments.Contains("--bootstrap-game") && !app.UseShellExecute && !game.UseShellExecute, "Start button home and game requests use the resolved current launcher with supported arguments", results);
            Check(!LauncherLocation.MatchingPayload(canonical, LauncherLocation.Core) && !LauncherLocation.MatchingPayload(outside, LauncherLocation.Core), "Non-Rain-Strap files cannot impersonate the native host by filename alone", results);
        }
        private static void Check(bool value, string text, List<string> results)
        { if (!value) throw new InvalidOperationException(text); results.Add("PASS " + text); }
    }
}
