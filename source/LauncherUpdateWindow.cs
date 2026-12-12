using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace RainStrap
{
    internal sealed partial class RainStrapWindow
    {
        private bool launcherUpdateBusy;
        private CancellationTokenSource launcherUpdateCancellation;
        private LauncherUpdateRelease launcherUpdateRelease;
        private string launcherUpdateStage;
        private TextBlock launcherUpdateStatus;
        private Button launcherUpdateCheck, launcherUpdateInstall;

        private Border BuildLauncherUpdateSection()
        {
            var body = new StackPanel();
            body.Children.Add(Label("升级启动器"));
            body.Children.Add(Small("版本 " + LauncherUpdate.DisplayVersion, 12));
            launcherUpdateStatus = Hint("启动时自动检查 Rain Strap 新版本。");
            body.Children.Add(launcherUpdateStatus);
            var row = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            launcherUpdateCheck = Button("检查启动器更新", false, "CheckLauncherUpdate");
            launcherUpdateCheck.Margin = new Thickness(0, 0, 10, 0);
            launcherUpdateInstall = Button("安装并重启启动器", true, "InstallLauncherUpdate");
            launcherUpdateInstall.IsEnabled = launcherUpdateStage != null;
            launcherUpdateCheck.IsEnabled = !launcherUpdateBusy;
            launcherUpdateCheck.Click += async delegate { await CheckLauncherUpdateAsync(true); };
            launcherUpdateInstall.Click += delegate { InstallLauncherUpdate(); };
            row.Children.Add(launcherUpdateCheck); row.Children.Add(launcherUpdateInstall); body.Children.Add(row);
            var section = Card(body);
            section.Name = "LauncherUpdateSection";
            return section;
        }

        private async Task CheckLauncherUpdateAsync(bool manual)
        {
            if (Program.Verification || launcherUpdateBusy || closing || closeAnimating) return;
            launcherUpdateBusy = true;
            var cancellation = new CancellationTokenSource(); launcherUpdateCancellation = cancellation;
            if (launcherUpdateCheck != null) launcherUpdateCheck.IsEnabled = false;
            try {
                if (launcherUpdateStatus != null) launcherUpdateStatus.Text = "正在检查启动器更新…";
                var release = await Task.Run(() => LauncherUpdate.Check(cancellation.Token));
                if (closing || closeAnimating) return;
                if (release.Version <= LauncherUpdate.CurrentVersion) {
                    if (launcherUpdateStatus != null) launcherUpdateStatus.Text = "Rain Strap 已是最新版本。";
                    if (manual) SetSettingsStatus("Rain Strap 已是最新版本。");
                    return;
                }
                if (launcherUpdateStage != null && launcherUpdateRelease != null && launcherUpdateRelease.Hash == release.Hash) {
                    LauncherUpdate.ValidateFile(launcherUpdateStage, release);
                    if (launcherUpdateStatus != null) launcherUpdateStatus.Text = "新版已下载，安装时将保留个人资料。";
                    return;
                }
                launcherUpdateStage = null;
                if (launcherUpdateInstall != null) launcherUpdateInstall.IsEnabled = false;
                var progress = new Progress<double>(value => { if (!closing && launcherUpdateStatus != null) launcherUpdateStatus.Text = L10n.T("正在下载启动器更新…") + " " + Math.Round(value) + "%"; });
                launcherUpdateRelease = release;
                launcherUpdateStage = await Task.Run(() => LauncherUpdate.Download(release, cancellation.Token, value => ((IProgress<double>)progress).Report(value)));
                if (closing || closeAnimating) return;
                if (launcherUpdateInstall != null) launcherUpdateInstall.IsEnabled = true;
                if (launcherUpdateStatus != null) launcherUpdateStatus.Text = "新版已下载，安装时将保留个人资料。";
                SetSettingsStatus("新版已下载，可在设置中安装并重启。");
            }
            catch (OperationCanceledException) { }
            catch (Exception) {
                launcherUpdateStage = null; launcherUpdateRelease = null;
                if (!closing) {
                    if (launcherUpdateInstall != null) launcherUpdateInstall.IsEnabled = false;
                    if (launcherUpdateStatus != null) launcherUpdateStatus.Text = "暂时无法检查更新，原程序仍可使用。";
                    if (manual) SetSettingsStatus("暂时无法检查更新，原程序仍可使用。");
                }
            }
            finally {
                launcherUpdateBusy = false; launcherUpdateCancellation = null; cancellation.Dispose();
                if (!closing && launcherUpdateCheck != null) launcherUpdateCheck.IsEnabled = true;
            }
        }

        private void InstallLauncherUpdate()
        {
            if (Program.Verification || launcherUpdateStage == null || launcherUpdateRelease == null || closing || closeAnimating) return;
            if (clientBusy || applying || multiCancellation != null || RecoveryActive || recoveryPreparing || recoveryBusy) {
                launcherUpdateStatus.Text = "请先停止守护、账号队列和客户端任务，再安装更新。"; return;
            }
            try {
                if (AppMessage.Show(this, "安装新版将关闭并重新打开 Rain Strap，保留账号、歌单和设置。是否继续？", "Rain Strap", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                LauncherUpdate.StartHelper(launcherUpdateStage, launcherUpdateRelease);
                foreach (Window window in Application.Current.Windows.Cast<Window>().ToArray()) if (window != this && window.Owner == this) window.Close();
                trayExitRequested = true; allowClose = true; Close();
            }
            catch (Exception error) { if (launcherUpdateStatus != null) launcherUpdateStatus.Text = L10n.T("更新安装未完成：") + error.Message; }
        }
    }
}
