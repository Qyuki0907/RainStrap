using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace RainStrap
{
    internal static class ClientDeploymentChecks
    {
        private static void Check(bool result, string message, List<string> results) { if (!result) throw new InvalidOperationException("客户端下载检查失败：" + message); results.Add("PASS " + message); }
        internal static void Run(string fixture, List<string> results)
        {
            string folder = Path.Combine(fixture, "client-deployment"); Directory.CreateDirectory(folder);
            string oldState = ClientInstallStore.StatePath; ClientInstallStore.StatePath = Path.Combine(folder, "client-install.json");
            try {
                var latest = new ClientRelease { Hash = "version-1111111111111111", Version = "0.10.0.10" };
                var history = new Dictionary<string, string> { { "0.9.0.9", "version-2222222222222222" }, { "0.8.0.8", "version-3333333333333333" }, { "0.7.0.7", "version-4444444444444444" }, { "0.11.0.11", "version-5555555555555555" }, { "0.6.0.6", "version-6666666666666666" }, { "bad", "../invalid" } };
                var previous = ClientNetwork.Previous(history, latest);
                Check(previous.Count == 3 && previous[0].Version == "0.9.0.9" && previous[2].Version == "0.7.0.7", "历史版本只取低于 LIVE 的最近三版，排除未来构建与无效记录", results);
                string app = Path.Combine(folder, "app.zip");
                using (var zip = ZipFile.Open(app, ZipArchiveMode.Create)) {
                    zip.CreateEntry("\\"); zip.CreateEntry("\\content\\");
                    Write(zip, "RobloxPlayerBeta.exe", "fixture-player"); Write(zip, "content/config.txt", "fixture-resource");
                }
                long unpacked = Encoding.UTF8.GetByteCount("fixture-playerfixture-resource");
                string hash; using (var input = File.OpenRead(app)) using (var md5 = MD5.Create()) hash = BitConverter.ToString(md5.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
                string manifest = "v0\nRobloxApp.zip\n" + hash + "\n" + new FileInfo(app).Length + "\n" + unpacked + "\nRobloxPlayerInstaller.exe\n" + hash + "\n100\n100\n";
                var packages = ClientInstaller.ParseManifest(manifest);
                Check(packages.Count == 1 && packages[0].Directory == "", "官方 v0 清单解析并跳过独立安装程序，按映射展开资源", results);
                foreach (string bad in new[] { "v1\n", manifest.Replace("RobloxApp.zip", "Unknown.zip"), manifest.Replace(hash, "bad"), manifest.Replace("RobloxApp.zip", "RobloxStudio.zip") }) {
                    bool rejected = false; try { ClientInstaller.ParseManifest(bad); } catch (InvalidDataException) { rejected = true; }
                    Check(rejected, "拒绝损坏、未知资源包或非 Player 下载清单", results);
                }
                foreach (string bad in new[] { "../escape", "/escape", "C:/escape", "safe/../../escape", "name:stream", "NUL.txt", "trailing. ", "safe/../escape" }) {
                    bool rejected = false; try { ClientInstaller.EntryPath(folder, bad); } catch (InvalidDataException) { rejected = true; }
                    Check(rejected, "解压拒绝不安全路径：" + bad, results);
                }
                string root = Path.Combine(folder, "Client"); ClientInstallStore.Save(new ManagedClientState { Root = root });
                int fetched = 0, verified = 0;
                Action<ClientPackage, string, Action<long>> download = delegate(ClientPackage package, string output, Action<long> progress) { fetched++; File.Copy(app, output, true); progress(package.Packed); };
                Action<string> verifier = delegate(string file) { if (!File.Exists(file)) throw new InvalidDataException("fixture player missing"); verified++; };
                string installed = ClientInstaller.InstallPackages(latest, root, packages, CancellationToken.None, delegate { }, download, verifier);
                Check(File.Exists(Path.Combine(installed, ".rainstrap-complete")) && File.Exists(Path.Combine(installed, "AppSettings.xml")) && File.ReadAllText(Path.Combine(installed, "content/config.txt")) == "fixture-resource" && fetched == 1 && verified == 1, "隔离资源包完成校验、解压、签名验证调用及完整目录提交", results);
                Check(ClientInstallStore.ActivePlayer() == null, "安装完成前或尚未选用时不覆盖已有客户端发现", results);
                ClientInstallStore.Save(new ManagedClientState { Root = root, Active = latest.Hash });
                Check(ClientInstallStore.ActivePlayer() == Path.Combine(installed, "RobloxPlayerBeta.exe") && NativeClientDiscovery.FindPlayer() == ClientInstallStore.ActivePlayer(), "选用后的托管客户端接入统一启动与画质发现路径", results);
                var second = new ClientRelease { Hash = "version-2222222222222222", Version = "0.9.0.9" };
                ClientInstaller.InstallPackages(second, root, packages, CancellationToken.None, delegate { }, download, verifier);
                Check(fetched == 1, "相同已校验资源包在另一个版本安装时复用，不重复下载", results);
                string damagedRoot = Path.Combine(folder, "Damaged"); bool damagedRejected = false;
                try { ClientInstaller.InstallPackages(second, damagedRoot, packages, CancellationToken.None, delegate { }, delegate(ClientPackage package, string output, Action<long> progress) { File.WriteAllText(output, "damaged-download"); }, verifier); } catch (InvalidDataException) { damagedRejected = true; }
                Check(damagedRejected && !Directory.Exists(Path.Combine(damagedRoot, "Versions", second.Hash)) && Directory.GetDirectories(Path.Combine(damagedRoot, "Versions")).Length == 0 && ClientInstallStore.Load().Active == latest.Hash, "损坏下载包不能解压提交，清理暂存并保留原选用版本", results);
                bool signatureRejected = false;
                try { ClientSignature.Verify(Path.Combine(installed, "RobloxPlayerBeta.exe")); } catch (InvalidDataException) { signatureRejected = true; }
                Check(signatureRejected, "真实 Authenticode 验证拒绝未签名假客户端", results);
                var failed = new ClientRelease { Hash = "version-3333333333333333", Version = "0.8.0.8" }; bool rejectedSignature = false;
                try { ClientInstaller.InstallPackages(failed, root, packages, CancellationToken.None, delegate { }, download, delegate { throw new InvalidDataException("signature fixture"); }); } catch (InvalidDataException) { rejectedSignature = true; }
                Check(rejectedSignature && !Directory.Exists(Path.Combine(root, "Versions", failed.Hash)) && ClientInstallStore.Load().Active == latest.Hash && Directory.GetDirectories(Path.Combine(root, "Versions"), ".partial-*").Length == 0, "签名失败清理暂存且保持原选用版本", results);
                using (var cancel = new CancellationTokenSource()) {
                    bool canceled = false;
                    try { ClientInstaller.InstallPackages(failed, root, packages, cancel.Token, delegate { cancel.Cancel(); }, download, verifier); } catch (OperationCanceledException) { canceled = true; }
                    Check(canceled && !Directory.Exists(Path.Combine(root, "Versions", failed.Hash)) && ClientInstallStore.Load().Active == latest.Hash, "取消安装不提交半成品且保留当前客户端", results);
                }
                using (var operation = ClientInstallStore.AcquireOperation()) {
                    bool locked = false; try { using (ClientInstallStore.AcquireOperation()) { } } catch (IOException) { locked = true; }
                    Check(locked, "多个启动器不能同时写客户端下载状态", results);
                }
                string moved = Path.Combine(folder, "Moved"); int migrationChecks = 0; bool migrationFailed = false;
                try { ClientInstallStore.Relocate(moved, CancellationToken.None, delegate(string file) { verifier(file); if (++migrationChecks == 2) throw new InvalidDataException("migration failure fixture"); }); } catch (InvalidDataException) { migrationFailed = true; }
                Check(migrationFailed && ClientInstallStore.Load().Root == root && Directory.GetDirectories(Path.Combine(moved, "Versions")).Length == 0, "迁移中途失败回滚本次复制版本，旧配置保留且可在相同目标重试", results);
                ClientInstallStore.Relocate(moved, CancellationToken.None, verifier);
                Check(ClientInstallStore.Load().Root == moved && File.Exists(Path.Combine(moved, "Versions", latest.Hash, "content/config.txt")) && File.Exists(Path.Combine(installed, "RobloxPlayerBeta.exe")), "更改资源位置完整复制后切换，原目录和账号外部资料保留", results);
                Directory.CreateDirectory(Path.Combine(moved, "Downloads")); File.WriteAllText(Path.Combine(moved, "Downloads", "cache"), "cache");
                ClientInstallStore.ClearCache(); Check(!Directory.Exists(Path.Combine(moved, "Downloads")) && File.Exists(ClientInstallStore.ActivePlayer()), "缓存清理只删除托管下载缓存，已安装客户端保持可用", results);
                string external = Path.Combine(folder, "external"); Directory.CreateDirectory(external); File.WriteAllText(Path.Combine(external, "keep"), "keep");
                bool outside = false; try { ClientInstallStore.DeleteOwnedTree(moved, external); } catch (IOException) { outside = true; }
                Check(outside && File.Exists(Path.Combine(external, "keep")), "缓存删除目标越界时拒绝并保留外部文件", results);
                bool occupied = false; try { ClientInstallStore.Relocate(external, CancellationToken.None, verifier); } catch (IOException) { occupied = true; }
                Check(occupied && ClientInstallStore.Load().Root == moved && File.ReadAllText(Path.Combine(external, "keep")) == "keep", "迁移拒绝占用目录，原配置与目标现有文件保持不变", results);
            }
            finally { ClientInstallStore.StatePath = oldState; }
        }
        private static void Write(ZipArchive zip, string name, string value) { using (var output = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false))) output.Write(value); }

        internal static int NetworkCheck(string output)
        {
            string original = ClientInstallStore.StatePath; Directory.CreateDirectory(output);
            ClientInstallStore.StatePath = Path.Combine(output, "network-client-state.json");
            try {
                var results = new List<string>(); var catalog = ClientNetwork.Catalog(CancellationToken.None);
                results.Add("LIVE " + catalog.Latest); foreach (var previous in catalog.Previous) results.Add("PREVIOUS " + previous);
                results.Add("HISTORY " + catalog.HistoryStatus);
                string target = ClientInstaller.Install(catalog.Latest, Path.Combine(output, "Client"), CancellationToken.None, delegate(double percent, string message) { File.WriteAllText(Path.Combine(output, "network-progress.txt"), percent.ToString("0.0") + "% " + message); }, ClientSignature.Verify);
                Check(File.Exists(Path.Combine(target, "RobloxPlayerBeta.exe")) && File.Exists(Path.Combine(target, "AppSettings.xml")), "完整 LIVE 官方下载、资源哈希与 Roblox 签名真实验证；未启动客户端", results);
                results.Add("PATH " + target); File.WriteAllLines(Path.Combine(output, "client-network-results.txt"), results, new UTF8Encoding(false)); return 0;
            }
            catch (Exception exception) { File.WriteAllText(Path.Combine(output, "client-network-error.txt"), exception.ToString()); return 1; }
            finally { ClientInstallStore.StatePath = original; }
        }
    }

    internal static partial class UiSmoke
    {
        private static void CheckClientManagement(RainStrapWindow window, string output, List<string> results)
        {
            window.SelectSettingsPage("general"); Refresh(window);
            var section = RequireElement<FrameworkElement>(window, "ClientManagementSection"); section.BringIntoView(); PumpDispatcher(100); Refresh(window);
            foreach (string name in new[] { "DownloadClient", "ChangeClientResourceLocation", "ClearClientCache", "OpenClientLocation" }) EnsureWithin(RequireElement<Button>(window, name), section);
            var panel = RequireElement<StackPanel>(window, "ClientDownloadPanel");
            if (panel.Visibility != Visibility.Collapsed || RequireElement<RadioButton>(window, "DownloadLatestClient").IsChecked != true || RequireElement<Expander>(window, "PreviousClientVersionsSection").IsExpanded) throw new InvalidOperationException("Download defaults must hide old versions and select LIVE.");
            panel.Visibility = Visibility.Visible;
            var catalog = new ClientCatalog { Latest = new ClientRelease { Version = "0.746.0.7461267", Hash = "version-1111111111111111" }, HistoryStatus = "测试版本资料，不发起下载" };
            for (int index = 0; index < 3; index++) catalog.Previous.Add(new ClientRelease { Version = "0.745.0." + (7451137 - index), Hash = "version-" + (index + 2).ToString().PadLeft(16, '0') });
            window.ShowClientCatalog(catalog); var previous = RequireElement<ComboBox>(window, "PreviousClientVersion");
            if (previous.Items.Count != 3 || previous.IsEnabled) throw new InvalidOperationException("Old versions must be separately selected.");
            RequireElement<Expander>(window, "PreviousClientVersionsSection").IsExpanded = true;
            RequireElement<RadioButton>(window, "DownloadOldClient").IsChecked = true; if (!previous.IsEnabled) throw new InvalidOperationException("Explicit old-version choice did not enable picker.");
            Arrange(window, 880, 620); section.BringIntoView(); PumpDispatcher(120); Refresh(window);
            RequireElement<Button>(window, "InstallSelectedClient").BringIntoView(); PumpDispatcher(100); Refresh(window); EnsureWithin(RequireElement<Button>(window, "InstallSelectedClient"), RequireElement<FrameworkElement>(window, "SettingsPanel"));
            SavePreview(window, Path.Combine(output, "preview-client-download.png"));
            window.ShowClientCatalog(catalog); if (RequireElement<RadioButton>(window, "DownloadLatestClient").IsChecked != true || previous.IsEnabled) throw new InvalidOperationException("Refresh did not restore latest default.");
            panel.Visibility = Visibility.Collapsed; Arrange(window, 960, 720);
            window.SelectSettingsPage("launch");
            RequireElement<ScrollViewer>(window, "SettingsScroll").ScrollToTop(); PumpDispatcher(350); Refresh(window);
            results.Add("PASS Client management shows four actions, defaults to LIVE, requires explicit old-version choice, lists three versions and keeps download controls reachable at minimum size without network or installation");
        }
    }
}
