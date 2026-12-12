using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace RainStrap
{
    internal sealed partial class RainStrapWindow
    {
        private CancellationTokenSource clientCancellation;
        private bool clientBusy;
        private ClientCatalog clientCatalog;
        private StackPanel clientDownloadPanel;
        private TextBlock clientDownloadStatus, clientVersionSummary, clientRootSummary;
        private ProgressBar clientDownloadProgress;
        private Button clientInstall, clientRefresh, clientRelocate, clientClear, clientCancel;
        private RadioButton clientLatest, clientOld;
        private ComboBox clientPrevious;

        private Border BuildClientManagement()
        {
            var client = new StackPanel(); client.Children.Add(Label("客户端部署")); client.Children.Add(pathStatus);
            clientRootSummary = Hint("下载位置将在首次下载时创建，可随时更改。"); clientRootSummary.Name = "ClientResourceLocation"; client.Children.Add(clientRootSummary);
            var download = Button("下载客户端", false, "DownloadClient");
            download.Click += async delegate {
                if (clientBusy) { clientDownloadPanel.Visibility = Visibility.Visible; return; }
                bool show = clientDownloadPanel.Visibility != Visibility.Visible;
                clientDownloadPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                if (show && !clientBusy) await RefreshClientCatalog();
            };
            clientRelocate = Button("更改客户端资源位置", false, "ChangeClientResourceLocation");
            clientRelocate.Click += async delegate {
                var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = L10n.T("选择资源父目录，将在其中使用 RainStrapClient 子目录。已有 Rain Strap 资源会复制并切换，原目录保留。"), ShowNewFolderButton = true };
                using (dialog) {
                    if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                    string destination = Path.Combine(dialog.SelectedPath, "RainStrapClient");
                    await RunClientOperation(delegate(CancellationToken cancel, IProgress<ClientProgress> progress) {
                        progress.Report(new ClientProgress { Percent = 0, Text = "正在复制并切换客户端资源位置…" });
                        ClientInstallStore.Relocate(destination, cancel); return "已切换到 " + destination + "。原资源目录保留，可确认运行正常后自行处理。";
                    });
                }
            };
            clientClear = Button("清理缓存", false, "ClearClientCache");
            clientClear.Click += async delegate { await RunClientOperation((cancel, progress) => ClientInstallStore.ClearCache()); };
            var open = Button("打开客户端位置", false, "OpenClientLocation");
            open.Click += delegate {
                try {
                    string player = RobloxLocator.FindLatestPlayer(); string directory = player == null ? ClientInstallStore.Load().Root : Path.GetDirectoryName(player);
                    if (!Directory.Exists(directory)) { SetSettingsStatus("尚未下载客户端，请先下载或更改资源位置。"); return; }
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", WindowsArguments.QuoteArgument(directory)) { UseShellExecute = false });
                }
                catch (Exception exception) { SetSettingsStatus("打开失败：" + exception.Message); }
            };
            client.Children.Add(Actions(download, clientRelocate, clientClear, open));
            var protocolStatus = Hint(""); protocolStatus.Name = "LaunchProtocolStatus";
            Action refreshProtocol = delegate {
                bool registered = LaunchProtocol.IsRegistered(AppPaths.LauncherExecutable);
                protocolStatus.Text = registered ? "网页启动已接管 · Play 与私服链接会显示 Rain Strap 启动页。" : "网页启动未接管 · 当前跟随系统关联的启动器。";
            };
            var takeOver = Button("接管网页启动", false, "RegisterLaunchProtocols");
            takeOver.Click += delegate { try { LaunchProtocol.Register(AppPaths.LauncherExecutable); refreshProtocol(); SetSettingsStatus("已接管 Roblox 网页启动，原关联已备份。请保留当前启动器的位置和文件名。"); } catch (Exception ex) { SetSettingsStatus("接管未完成：" + ex.Message); } };
            var restoreProtocol = Button("恢复原启动关联", false, "RestoreLaunchProtocols");
            restoreProtocol.Click += delegate { try { SetSettingsStatus(LaunchProtocol.Restore()); refreshProtocol(); } catch (Exception ex) { SetSettingsStatus("恢复未完成：" + ex.Message); } };
            client.Children.Add(Actions(takeOver, restoreProtocol)); client.Children.Add(protocolStatus); refreshProtocol();
            client.Children.Add(Hint("Rain Strap 启动页用于本地启动与网页 Play，游戏内加载画面仍由 Roblox 控制。若 Windows 仍打开其他启动器，请在默认应用中选择 Rain Strap。"));
            clientDownloadPanel = new StackPanel { Name = "ClientDownloadPanel", Visibility = Visibility.Collapsed, Margin = new Thickness(0, 12, 0, 0) };
            client.Children.Add(Hint("每次打开启动器及启动游戏前检查官方 LIVE 版本；发现新版自动下载。指定旧版在下次启动时也会升级。"));
            clientVersionSummary = Hint("点击刷新获取官方 LIVE 版本。"); clientVersionSummary.Name = "ClientVersionSummary"; clientDownloadPanel.Children.Add(clientVersionSummary);
            clientLatest = new LocalizedRadioButton { Name = "DownloadLatestClient", Content = "最新版本 · 官方 LIVE（默认）", GroupName = "ClientVersion", IsChecked = true, Margin = new Thickness(0, 10, 0, 8) };
            clientDownloadPanel.Children.Add(clientLatest);
            var history = new StackPanel();
            clientOld = new LocalizedRadioButton { Name = "DownloadOldClient", Content = "下载指定旧版本", GroupName = "ClientVersion", Margin = new Thickness(0, 0, 0, 10) };
            history.Children.Add(clientOld); clientPrevious = new LocalizedComboBox { Name = "PreviousClientVersion", Height = 44, IsEnabled = false }; history.Children.Add(clientPrevious);
            clientOld.Checked += delegate { clientLatest.IsChecked = false; clientPrevious.IsEnabled = !clientBusy && clientPrevious.Items.Count > 0; };
            clientLatest.Checked += delegate { if (clientOld != null) clientOld.IsChecked = false; if (clientPrevious != null) clientPrevious.IsEnabled = false; };
            history.Children.Add(Hint("旧版必须单独选中；服务器可能拒绝旧版并提示 280，无法保证旧版仍能进入游戏。"));
            clientDownloadPanel.Children.Add(new LocalizedExpander { Name = "PreviousClientVersionsSection", Header = "最近三个旧版本 · 单独选择", Content = history, Margin = new Thickness(0, 8, 0, 8) });
            clientInstall = Button("下载并使用所选版本", true, "InstallSelectedClient"); clientInstall.IsEnabled = false;
            clientInstall.Click += async delegate {
                if (clientCatalog == null) return;
                var release = clientOld.IsChecked == true ? clientPrevious.SelectedItem as ClientRelease : clientCatalog.Latest;
                if (release == null) { SetSettingsStatus("请选择一个可用旧版本，或选择最新版本。"); return; }
                await RunClientOperation(delegate(CancellationToken cancel, IProgress<ClientProgress> progress) {
                    var state = ClientInstallStore.Load();
                    ClientInstaller.Install(release, state.Root, cancel, (percent, message) => progress.Report(new ClientProgress { Percent = percent, Text = message }), ClientSignature.Verify);
                    cancel.ThrowIfCancellationRequested(); state.Active = release.Hash; ClientInstallStore.Save(state);
                    return "已安装并选用 " + release.Version + " · " + release.Hash + "。本地启动、画质及 FFlags 将使用此版本；接管网页启动后，网页 Play 也使用此版本。";
                });
            };
            clientRefresh = Button("刷新版本", false, "RefreshClientVersions"); clientRefresh.Click += async delegate { await RefreshClientCatalog(); };
            clientCancel = Button("取消", false, "CancelClientDownload"); clientCancel.Visibility = Visibility.Collapsed;
            clientCancel.Click += delegate { if (clientCancellation != null) clientCancellation.Cancel(); };
            clientDownloadPanel.Children.Add(Actions(clientInstall, clientRefresh)); client.Children.Add(clientDownloadPanel);
            clientDownloadProgress = new ProgressBar { Name = "ClientDownloadProgress", Minimum = 0, Maximum = 100, Height = 5, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 10, 0, 0) }; client.Children.Add(clientDownloadProgress);
            clientDownloadStatus = Hint(""); clientDownloadStatus.Name = "ClientDownloadStatus"; client.Children.Add(clientDownloadStatus);
            client.Children.Add(clientCancel);
            client.Children.Add(Hint("使用 Roblox 当前登录账号。资源包来自 Roblox 官方 CDN，校验后安装；缓存清理仅处理下载包。更改位置只管理 Rain Strap 下载的资源。"));
            Closed += delegate { if (clientCancellation != null) clientCancellation.Cancel(); };
            var card = Card(client); card.Name = "ClientManagementSection"; return card;
        }
        private sealed class ClientProgress { internal double Percent; internal string Text; }
        private void SetClientBusy(bool busy)
        {
            clientBusy = busy; clientInstall.IsEnabled = !busy && clientCatalog != null; clientRefresh.IsEnabled = !busy;
            clientRelocate.IsEnabled = !busy; clientClear.IsEnabled = !busy;
            clientLatest.IsEnabled = !busy; clientOld.IsEnabled = !busy && clientPrevious.Items.Count > 0;
            clientPrevious.IsEnabled = !busy && clientOld.IsChecked == true;
            clientCancel.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        }
        private async Task RefreshClientCatalog()
        {
            if (clientBusy) return;
            await RunClientOperation(delegate(CancellationToken cancel, IProgress<ClientProgress> progress) {
                progress.Report(new ClientProgress { Text = "获取官方 LIVE 版本与最近三个旧版…" });
                var catalog = ClientNetwork.Catalog(cancel);
                Dispatcher.Invoke(new Action(delegate { ShowClientCatalog(catalog); })); return "版本列表已更新。";
            });
        }
        internal void ShowClientCatalog(ClientCatalog catalog)
        {
            clientCatalog = catalog; clientPrevious.Items.Clear(); foreach (var release in catalog.Previous) clientPrevious.Items.Add(release);
            if (clientPrevious.Items.Count > 0) clientPrevious.SelectedIndex = 0;
            clientLatest.IsChecked = true; clientVersionSummary.Text = "Windows · LIVE\n" + catalog.Latest.Version + "\n" + catalog.Latest.Hash + "\n" + catalog.HistoryStatus;
            SetClientBusy(clientBusy);
        }
        private async Task RunClientOperation(Func<CancellationToken, IProgress<ClientProgress>, string> work, bool reveal = true)
        {
            if (clientBusy) return;
            if (reveal) clientDownloadPanel.Visibility = Visibility.Visible;
            SetClientBusy(true); clientDownloadProgress.Visibility = Visibility.Visible; clientDownloadProgress.Value = 0;
            var cancellation = new CancellationTokenSource(); clientCancellation = cancellation;
            IProgress<ClientProgress> progress = new Progress<ClientProgress>(value => { if (!closing) { clientDownloadProgress.Value = value.Percent; clientDownloadStatus.Text = value.Text; if (!reveal) compactStatus.Text = value.Text; } });
            try { string result = await Task.Run(delegate { using (reveal ? ClientInstallStore.AcquireOperation() : ClientAutoUpdate.Acquire(cancellation.Token, (percent, message) => progress.Report(new ClientProgress { Percent = percent, Text = message }))) return work(cancellation.Token, progress); }); if (!closing) { clientDownloadStatus.Text = result; if (!reveal) compactStatus.Text = result; SetSettingsStatus(result); RefreshStatus(); } }
            catch (OperationCanceledException) { if (!closing) { clientDownloadStatus.Text = "已取消，原客户端保持可用；已校验下载包供重试复用。"; if (!reveal) compactStatus.Text = clientDownloadStatus.Text; } }
            catch (Exception exception) { if (!closing) { clientDownloadStatus.Text = "操作未完成：" + exception.Message; if (!reveal) compactStatus.Text = "无法检查更新，请在启动设置中重试。"; } }
            finally { clientCancellation = null; cancellation.Dispose(); if (!closing) { clientDownloadProgress.Visibility = Visibility.Collapsed; SetClientBusy(false); } }
        }
    }
}
