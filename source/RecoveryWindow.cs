using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace RainStrap
{
    internal sealed partial class RainStrapWindow
    {
        private ComboBox recoveryDelay, recoveryAttempts;
        private Button recoveryStart, recoveryStop;
        private TextBlock recoveryStatus;
        private StackPanel recoveryMonitor;
        private readonly Dictionary<string, TextBlock> recoveryAccountStates = new Dictionary<string, TextBlock>();
        private CancellationTokenSource recoveryCancellation, bestCancellation;
        private DispatcherTimer recoveryTimer;
        private bool recoveryBusy, recoveryPreparing;
        private int recoveryPendingAccounts;
        private List<RecoveryMachine> recoveryMachines = new List<RecoveryMachine>();
        private RobloxProcessIdentity recoveryIdentity = new RobloxProcessIdentity();
        private readonly ServerSelectionService bestService = new ServerSelectionService();
        private bool RecoveryActive { get { return recoveryCancellation != null; } }

        private FrameworkElement BuildCrashRecoverySection()
        {
            var panel = new StackPanel { Name = "CrashRecoverySection" };
            var advanced = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            recoveryDelay = Select("RecoveryDelay", new[] { "5 秒", "10 秒", "20 秒", "30 秒", "60 秒" }, new[] { 5, 10, 20, 30, 60 });
            recoveryAttempts = Select("RecoveryAttempts", new[] { "1 次", "2 次", "3 次", "5 次" }, new[] { 1, 2, 3, 5 });
            advanced.Children.Add(Hint("退出后等待")); advanced.Children.Add(recoveryDelay);
            advanced.Children.Add(Hint("连续重启上限")); advanced.Children.Add(recoveryAttempts);
            panel.Children.Add(new LocalizedExpander { Name = "RecoveryAdvanced", Header = "高级设置", Content = advanced });
            recoveryStart = Button("启动自重启", true, "StartCrashRecovery");
            recoveryStop = Button("停止守护", false, "StopCrashRecovery");
            recoveryStart.Margin = new Thickness(0, 0, 8, 6); recoveryStop.Margin = new Thickness(0, 0, 0, 6);
            recoveryStart.Click += async delegate { await StartCrashRecoveryAsync(); };
            recoveryStop.Click += delegate { StopCrashRecovery("已停止守护，现有游戏保持运行。"); };
            panel.Children.Add(Actions(recoveryStart, recoveryStop));
            panel.Children.Add(Hint("守护会在账号的 Roblox 进程退出后重新连接私服。手动退出游戏前，先停止守护。"));
            recoveryStatus = Small("在各账号的设置里开启自重启并填写私服链接。", 12);
            recoveryStatus.Name = "CrashRecoveryStatus"; panel.Children.Add(recoveryStatus);
            recoveryMonitor = new StackPanel { Name = "RecoveryAccountMonitor", Visibility = Visibility.Collapsed };
            panel.Children.Add(recoveryMonitor);
            var section = new LocalizedExpander {
                Name = "AccountRecoverySettings", Header = "崩溃自重启", Content = panel, Margin = new Thickness(0, 8, 0, 0)
            };
            SetRecoveryControls(false);
            return section;
        }

        private void LoadRecoveryPreferences(LauncherPreferences prefs)
        {
            var options = prefs.Recovery;
            SelectValue(recoveryDelay, options.DelaySeconds); SelectValue(recoveryAttempts, options.MaximumAttempts);
        }

        private RecoveryOptions ReadRecoveryPreferences()
        {
            var previous = savedPreferences.Recovery;
            return new RecoveryOptions {
                PrivateServerLink = previous.PrivateServerLink, AccountIds = previous.AccountIds,
                AccountServers = previous.AccountServers, DelaySeconds = SelectedValue(recoveryDelay, 10),
                MaximumAttempts = SelectedValue(recoveryAttempts, 3)
            };
        }

        private void RefreshRecoveryProfiles(IList<AccountProfile> profiles)
        {
            if (RecoveryActive && recoveryMachines.Any(machine => !profiles.Any(profile => profile.Id == machine.Account.Id)))
                StopCrashRecovery("守护账号已移除，请重新选择。");
            SetRecoveryControls(RecoveryActive);
        }

        internal void CreateRecoveryMonitor(AccountProfile[] accounts)
        {
            recoveryMonitor.Children.Clear(); recoveryAccountStates.Clear();
            foreach (var account in accounts) {
                var row = new StackPanel { Margin = new Thickness(12, 9, 12, 9) };
                var name = AccountDisplayName(account.Name); name.FontWeight = FontWeights.SemiBold; row.Children.Add(name);
                var state = Small("正在检测游戏进程与对应账号…", 11); row.Children.Add(state); recoveryAccountStates[account.Id] = state;
                var border = new Border { Child = row, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Margin = new Thickness(0, 6, 0, 0) };
                border.SetResourceReference(Border.BackgroundProperty, "PanelInput"); border.SetResourceReference(Border.BorderBrushProperty, "PanelLine"); recoveryMonitor.Children.Add(border);
            }
            recoveryMonitor.Visibility = accounts.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ShowRecoveryState(AccountProfile account, string state)
        { TextBlock text; if (recoveryAccountStates.TryGetValue(account.Id, out text)) text.Text = state; }

        internal void UpdateRecoveryMonitor(IList<RecoveryMachine> machines)
        {
            foreach (var machine in machines) ShowRecoveryState(machine.Account, machine.State + (machine.BoundPid > 0 && !String.IsNullOrEmpty(machine.BrowserStatus) ? " · " + machine.BrowserStatus : "") + " · 连续重启 " + machine.Attempts + " 次");
            recoveryStatus.Text = "已绑定 " + machines.Count(machine => machine.BoundPid > 0) + " / " + recoveryAccountStates.Count + " 个账号 · 其余状态见下方" + (recoveryPendingAccounts > 0 ? " · 等待登录 " + recoveryPendingAccounts + " 个" : "");
        }

        private void SetRecoveryControls(bool active)
        {
            recoveryStop.IsEnabled = active;
            recoveryDelay.IsEnabled = !active;
            recoveryAttempts.IsEnabled = !active;
            recoveryStart.IsEnabled = !active && !recoveryPreparing && !recoveryBusy &&
                multiCancellation == null && savedPreferences != null &&
                AccountRows().Any(row => savedPreferences.Recovery.ServerFor(row.Profile.Id).Length > 0);
        }

        private async Task StartCrashRecoveryAsync()
        {
            if (RecoveryActive || recoveryPreparing || recoveryBusy || closing || closeAnimating || applying || multiCancellation != null) return;
            CancellationTokenSource operation = null;
            var machines = new List<RecoveryMachine>();
            try {
                var options = ReadRecoveryPreferences();
                options.Validate();
                var accounts = AccountRows().Select(row => row.Profile).Where(account => options.ServerFor(account.Id).Length > 0).ToArray();
                if (accounts.Length == 0) throw new InvalidOperationException("请先在账号设置中开启自重启。");
                var targets = accounts.ToDictionary(account => account.Id, account => PrivateServerTarget.Parse(options.ServerFor(account.Id)));
                if (preferenceReadFailed) throw new InvalidOperationException("偏好文件无法读取，请先修复或移走原文件。");
                var persisted = PreferencesStore.Load(); persisted.Recovery = options; PreferencesStore.Save(persisted); savedPreferences.Recovery = options;
                operation = new CancellationTokenSource(); recoveryCancellation = operation; recoveryPreparing = true; SetRecoveryControls(true);
                CreateRecoveryMonitor(accounts);
                recoveryMachines = machines; recoveryIdentity = new RobloxProcessIdentity(); recoveryPendingAccounts = accounts.Length;
                var existing = await Task.Run(delegate {
                    var clients = MemoryController.Enumerate();
                    var identities = recoveryIdentity.Discover(clients, operation.Token).Where(identity => identity.UserId > 0).ToDictionary(identity => identity.Key, identity => identity.UserId);
                    return new { Clients = clients, Identities = identities, Known = RecoveryAccountIdentities.Load() };
                }, operation.Token);
                operation.Token.ThrowIfCancellationRequested();
                if (recoveryCancellation != operation || closing || closeAnimating) return;
                var seen = new HashSet<long>(); var unidentified = new List<AccountProfile>();
                foreach (var account in accounts) {
                    long user = RecoveryAccountIdentities.RunningUser(account.Id, existing.Known, existing.Clients, existing.Identities);
                    if (user <= 0) { unidentified.Add(account); continue; }
                    if (!seen.Add(user)) { ShowRecoveryState(account, "此资料登录了重复账号 · 已跳过"); continue; }
                    var machine = new RecoveryMachine(account, user, options.DelaySeconds, options.MaximumAttempts, true, false);
                    machine.Step(DateTime.UtcNow, existing.Clients, existing.Identities, client => new NativeRecoveryProcess(client), false);
                    machines.Add(machine); ShowRecoveryState(account, machine.State);
                }
                recoveryPendingAccounts = unidentified.Count;
                recoveryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                recoveryTimer.Tick += async delegate { await TickCrashRecoveryAsync(targets, operation); }; recoveryTimer.Start();
                await Task.WhenAll(unidentified.Select(account => PrepareRecoveryAccountAsync(account, options, operation, machines, seen)).ToArray());
                if (recoveryCancellation != operation || closing || closeAnimating) return;
                if (machines.Count == 0) { StopCrashRecovery("未能确认所选账号，请查看下方提示，完成登录后重试。"); return; }
                recoveryPreparing = false;
                await TickCrashRecoveryAsync(targets, operation);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (!closing && (operation == null || recoveryCancellation == operation)) StopCrashRecovery("未开启守护：" + RecoveryError(ex)); }
            finally {
                recoveryPreparing = false;
                if (recoveryCancellation != operation && !recoveryBusy) foreach (var machine in machines) machine.Dispose();
                if (!closing) SetRecoveryControls(RecoveryActive);
            }
        }

        private async Task PrepareRecoveryAccountAsync(AccountProfile account, RecoveryOptions options, CancellationTokenSource operation, List<RecoveryMachine> machines, HashSet<long> seen)
        {
            try {
                ShowRecoveryState(account, "正在自动打开账号网页 · 请完成登录（最多 5 分钟）");
                long user = await AccountSession.IdentifyAsync(account, operation.Token);
                operation.Token.ThrowIfCancellationRequested();
                if (recoveryCancellation != operation || closing || closeAnimating) return;
                if (!seen.Add(user)) { ShowRecoveryState(account, "此资料登录了重复账号 · 已跳过"); return; }
                machines.Add(new RecoveryMachine(account, user, options.DelaySeconds, options.MaximumAttempts, true));
                ShowRecoveryState(account, "登录已确认 · ID " + user + " · 正在准备守护");
            }
            catch (OperationCanceledException) { if (!operation.IsCancellationRequested && recoveryCancellation == operation) ShowRecoveryState(account, "未启动：账号网页响应超时，请检查浏览器后重试。"); }
            catch (Exception error) { if (recoveryCancellation == operation && !closing) ShowRecoveryState(account, "未启动：" + RecoveryError(error)); }
            finally { if (recoveryCancellation == operation && !closing) { recoveryPendingAccounts--; UpdateRecoveryMonitor(machines); } }
        }

        private static string RecoveryError(Exception ex)
        {
            // Network exception messages can contain private server URLs; never display those.
            return ex is ArgumentException || ex is InvalidOperationException || ex is System.IO.FileNotFoundException ? ex.Message : "账号网页或本地接口暂不可用，请完成登录或更新浏览器后重试。";
        }

        private bool PrepareRecoveryLaunch(out string waiting)
        {
            waiting = null; if (Program.Verification) return true;
            bool ready = RecoveryLaunchPolicy.Prepare(multiGate.IsActive, MultiInstanceGate.IsSharedActive(), RobloxLocator.RunningCount(), () => multiGate.Start(), out waiting);
            if (multiGate.IsActive && multiEnabled.IsChecked != true) {
                updatingMultiSwitch = true; try { multiEnabled.IsChecked = true; } finally { updatingMultiSwitch = false; }
                multiStatus.Text = "崩溃守护已自动准备多开 · 无需手动启动账号"; RefreshMultiSummary();
            }
            return ready;
        }

        private async Task TickCrashRecoveryAsync(IDictionary<string, PrivateServerTarget> targets, CancellationTokenSource operation)
        {
            if (recoveryBusy || recoveryCancellation != operation || closing || closeAnimating) return;
            recoveryBusy = true;
            var ownerMachines = recoveryMachines; var machines = ownerMachines.ToArray();
            try {
                if (machines.Length == 0) return;
                string launchWaiting = null;
                bool launchReady = !machines.Any(machine => !machine.Stopped && machine.BoundPid == 0 && !machine.Awaiting) || PrepareRecoveryLaunch(out launchWaiting);
                var pending = await Task.Run(delegate {
                    var clients = machines.Any(machine => !machine.Stopped && machine.BoundPid == 0) ? MemoryController.Enumerate() : new List<MemoryClient>();
                    var identities = recoveryIdentity.Discover(clients, operation.Token).Where(identity => identity.UserId > 0).ToDictionary(identity => identity.Key, identity => identity.UserId);
                    operation.Token.ThrowIfCancellationRequested(); var launches = new List<RecoveryMachine>();
                    bool canLaunch = launchReady && !machines.Any(machine => machine.Awaiting);
                    foreach (var machine in machines) if (machine.Step(DateTime.UtcNow, clients, identities, client => new NativeRecoveryProcess(client), canLaunch, launchWaiting)) { launches.Add(machine); canLaunch = false; }
                    return launches;
                }, operation.Token);
                if (recoveryCancellation == operation && !closing) UpdateRecoveryMonitor(recoveryMachines);
                foreach (var machine in machines) if (machine.TakeBrowserCloseRequest()) {
                    if (closing || closeAnimating || recoveryCancellation != operation) return;
                    bool closedBrowser = false;
                    try { closedBrowser = await AccountSession.CloseConfirmedBrowserAsync(machine.Account, operation.Token); }
                    catch (OperationCanceledException) { operation.Token.ThrowIfCancellationRequested(); }
                    catch (Exception) { }
                    machine.BrowserCloseCompleted(closedBrowser);
                    if (recoveryCancellation == operation && !closing) UpdateRecoveryMonitor(recoveryMachines);
                }
                foreach (var machine in pending) {
                    if (closing || closeAnimating || recoveryCancellation != operation) return;
                    operation.Token.ThrowIfCancellationRequested();
                    try {
                        if (!AccountProfilesStore.Load().Any(profile => profile.Id == machine.Account.Id)) { machine.Stop("账号资料已移除 · 已停止守护"); continue; }
                        ShowRecoveryState(machine.Account, "正在打开私人服务器 · 请允许浏览器启动 Roblox");
                        await AccountSession.LaunchAsync(machine.Account, machine.UserId, targets[machine.Account.Id], operation.Token); machine.LaunchCompleted(DateTime.UtcNow, true);
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception error) { machine.Stop("未启动：" + RecoveryError(error)); }
                    // A second account must not issue another protocol request while the first is still unconfirmed.
                    break;
                }
                if (recoveryCancellation == operation && !closing) {
                    UpdateRecoveryMonitor(recoveryMachines);
                    if (recoveryPendingAccounts == 0 && recoveryMachines.All(machine => machine.Stopped)) StopCrashRecovery("所有账号均已暂停，请查看下方原因后重新开启。");
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception) { if (recoveryCancellation == operation && !closing) recoveryStatus.Text = "暂时无法读取进程或账号日志 · 保留守护并稍后重试"; }
            finally { recoveryBusy = false; if (recoveryCancellation != operation) foreach (var machine in ownerMachines) machine.Dispose(); if (!closing) SetRecoveryControls(RecoveryActive); }
        }

        private void StopCrashRecovery(string reason)
        {
            var operation = recoveryCancellation; recoveryCancellation = null;
            if (operation != null) operation.Cancel(); // Do not dispose while an asynchronous browser call still uses its token.
            if (recoveryTimer != null) { recoveryTimer.Stop(); recoveryTimer = null; }
            if (!recoveryBusy) foreach (var machine in recoveryMachines) machine.Dispose();
            foreach (var machine in recoveryMachines.Where(machine => !machine.Stopped)) ShowRecoveryState(machine.Account, "守护已停止 · 现有游戏保持运行");
            recoveryMachines = new List<RecoveryMachine>();
            recoveryPendingAccounts = 0;
            if (recoveryStatus != null) { recoveryStatus.Text = reason; SetRecoveryControls(false); }
            autoRejoinController.Reset();
        }

        private Border BuildBestServerSection()
        {
            var panel = new StackPanel { Name = "BestServerSection" };
            panel.Children.Add(Label("公开服务器优选"));
            panel.Children.Add(BuildExperienceCatalog());
            return Card(panel);
        }
    }
}
