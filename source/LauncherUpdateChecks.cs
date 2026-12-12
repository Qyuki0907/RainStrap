using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace RainStrap
{
    internal static class LauncherUpdateChecks
    {
        private static string Document(string tag, string hash, long size)
        {
            return new JavaScriptSerializer().Serialize(new LauncherReleaseDocument {
                tag_name = tag, assets = new List<LauncherReleaseAsset> { new LauncherReleaseAsset {
                    name = "RainStrap-" + tag + ".exe", digest = "sha256:" + hash, size = size,
                    browser_download_url = LauncherUpdate.Repository + "/releases/download/" + tag + "/RainStrap-" + tag + ".exe"
                } }
            });
        }

        internal static void Run(string fixture, List<string> results)
        {
            string json = Document("v1.0.2", new string('a', 64), 2048);
            var release = LauncherUpdate.Parse(json);
            Check(release.Version == new Version(1,0,2,0) && release.Tag == "v1.0.2" && release.Hash == new string('a', 64), "Updater parses the exact GitHub release asset, version, size and SHA-256", results);
            var current = LauncherUpdate.Parse(Document(LauncherUpdate.DisplayVersion, new string('a', 64), 2048));
            Check(LauncherUpdate.ParseVersion("v1.0.10") > LauncherUpdate.ParseVersion("v1.0.2") &&
                current.Version == LauncherUpdate.CurrentVersion && LauncherUpdate.ParseVersion("v1.2") == LauncherUpdate.ParseVersion("v1.2.0") &&
                Rejected(() => LauncherUpdate.ParseVersion("v1.2T")), "Updater compares numeric release tags with optional patch versions and rejects development suffixes", results);
            foreach (string bad in new[] { json.Replace("v1.0.2", "v1.0.2-beta"), json.Replace("\"draft\":false", "\"draft\":true"), json.Replace("\"prerelease\":false", "\"prerelease\":true"), json.Replace(new string('a',64), "bad"), json.Replace("github.com/Qyuki0907", "evil.test/Qyuki0907"), json.Replace("\"size\":2048", "\"size\":999999999"), "{}" })
                Check(Rejected(() => LauncherUpdate.Parse(bad)), "Updater rejects malformed, prerelease, unverified or foreign release metadata", results);
            Check(LauncherUpdate.AllowedDownload(new Uri(release.Url)) && LauncherUpdate.AllowedDownload(new Uri("https://release-assets.githubusercontent.com/test?sig=example")) && !LauncherUpdate.AllowedDownload(new Uri("https://github.com.evil.test/Qyuki0907/RainStrap/releases/download/v1.0.2/test.exe")) && !LauncherUpdate.AllowedDownload(new Uri("http://github.com/Qyuki0907/RainStrap/releases/download/test")) && !LauncherUpdate.AllowedDownload(new Uri("https://github.com/other/repository/releases/download/test")), "Updater only follows HTTPS redirects to the fixed GitHub repository and GitHub release CDN", results);
            using (var input = new MemoryStream(Encoding.UTF8.GetBytes("12345"))) using (var output = new MemoryStream()) {
                Check(Rejected(() => LauncherUpdate.Copy(input, output, 4, CancellationToken.None, null)), "Updater aborts a download exceeding the expected byte limit", results);
            }
            using (var cancel = new CancellationTokenSource()) using (var input = new MemoryStream(new byte[8])) using (var output = new MemoryStream()) {
                cancel.Cancel(); bool cancelled = false;
                try { LauncherUpdate.Copy(input, output, 8, cancel.Token, null); } catch (OperationCanceledException) { cancelled = true; }
                Check(cancelled && output.Length == 0, "Updater cancellation writes no partial bytes after cancellation", results);
            }
            string root = Path.Combine(fixture, "updater 中文 & spaces");
            string target = Path.Combine(root, "RainStrap renamed.exe");
            string stage = Path.Combine(root, "RainStrapData", "config", "updates", Guid.NewGuid().ToString("N"), "RainStrap.update.exe");
            string core = Path.Combine(root, "RainStrapData", "config", "runtime", new string('a',64), "RainStrap.Core.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(stage));
            Check(LauncherUpdate.ValidPaths(core, stage, target) && !LauncherUpdate.ValidPaths(core, stage, Path.Combine(root, "other", "target.exe")) && !LauncherUpdate.ValidPaths(core, Path.Combine(root, "evil.exe"), target), "Updater confines replacement to the selected outer EXE and a GUID staging folder beside its data", results);
            File.WriteAllText(target, "old executable"); File.WriteAllText(stage, "new executable");
            string original = LauncherUpdate.Hash(target), next = LauncherUpdate.Hash(stage), restarted = null;
            string data = Path.Combine(root, "RainStrapData", "config", "preferences.json"); File.WriteAllText(data, "private fixture"); string dataHash = LauncherUpdate.Hash(data);
            LauncherUpdate.Replace(stage, target, original, path => restarted = path);
            Check(LauncherUpdate.Hash(target) == next && restarted == target && LauncherUpdate.Hash(data) == dataHash && Directory.GetFiles(root, "*.bak").Length == 1, "Updater atomically replaces only the EXE, retains a backup and preserves personal data", results);
            File.WriteAllText(stage, "failed new executable");
            bool failed = false; try { LauncherUpdate.Replace(stage, target, next, path => { throw new InvalidOperationException("restart fixture"); }); } catch (InvalidOperationException) { failed = true; }
            Check(failed && LauncherUpdate.Hash(target) == next && File.Exists(stage) && LauncherUpdate.Hash(data) == dataHash, "Updater restores the previous EXE when restarting the replacement fails", results);
            File.WriteAllText(target, "concurrent change");
            Check(Rejected(() => LauncherUpdate.Replace(stage, target, next, path => { })) && File.ReadAllText(target) == "concurrent change", "Updater refuses to overwrite an EXE changed by another task", results);
            var command = LauncherUpdate.HelperStartInfo(stage, target, release, 1234, 1000, original);
            Check(!command.UseShellExecute && command.FileName == LauncherLocation.Core && command.Arguments.Contains("--apply-launcher-update") && command.Arguments.Contains(WindowsArguments.QuoteArgument(target)), "Updater helper uses the current managed core and quotes renamed Unicode paths without a shell", results);
            Check(LauncherUpdate.Apply(new[] { "--apply-launcher-update" }) == 1, "Invalid helper invocation exits without touching installed files", results);
            string actual = LauncherLocation.Core;
            var actualRelease = new LauncherUpdateRelease { Size = new FileInfo(actual).Length, Hash = LauncherUpdate.Hash(actual), Tag = LauncherUpdate.DisplayVersion, Version = LauncherUpdate.CurrentVersion };
            LauncherUpdate.ValidateFile(actual, actualRelease);
            actualRelease.Hash = new string('0',64);
            Check(Rejected(() => LauncherUpdate.ValidateFile(actual, actualRelease)), "Updater verifies real PE product metadata and rejects modified payload hashes", results);
        }

        private static bool Rejected(Action action)
        { try { action(); return false; } catch (InvalidDataException) { return true; } catch (IOException) { return true; } catch (ArgumentException) { return true; } }
        private static void Check(bool condition, string label, List<string> results)
        { if (!condition) throw new InvalidOperationException(label); results.Add("PASS " + label); }
    }
}
