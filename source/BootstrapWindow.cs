using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Markup;

namespace RainStrap
{
    // This window replaces the external bootstrapper, not the in-game loading screen.
    internal sealed class BootstrapWindow : LocalizedWindow
    {
        private readonly BootstrapRequest request;
        private readonly CancellationTokenSource cancellation = new CancellationTokenSource();
        private readonly bool preview;
        private readonly string[] associatedAppPaths;
        private readonly StackPanel body;
        internal readonly TextBlock Heading, Detail;
        internal readonly ProgressBar Progress;
        internal readonly Button Cancel, Continue;
        private readonly TaskCompletionSource<bool> confirmation = new TaskCompletionSource<bool>();
        private bool dispatched, closing;
        internal bool Dispatched { get { return dispatched; } }

        internal BootstrapWindow(BootstrapRequest value, bool previewOnly)
        {
            request = value; preview = previewOnly;
            Title = "Rain Strap · 启动 Roblox"; Width = 490; Height = 326;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
            FontFamily = new FontFamily("Microsoft YaHei UI"); FontSize = 13;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            RoundedWindowFrame.Attach(this); PanelTheme.Install(Resources);
            LauncherPreferences prefs;
            try { prefs = PreferencesStore.Load(); } catch { prefs = new LauncherPreferences(); }
            associatedAppPaths = prefs.AssociatedAppPaths;
            var palette = AppearancePalette.Create(prefs.AppearanceTheme, prefs.Appearance);
            foreach (var pair in new Dictionary<string, Color> {
                { "PanelInk", palette.Ink }, { "PanelMuted", palette.Muted }, { "PanelAccent", palette.Accent },
                { "PanelAccentInk", palette.AccentInk }, { "PanelLine", palette.Line }, { "PanelButton", palette.Input },
                { "PanelButtonInk", palette.Ink }, { "PanelHover", palette.Hover }, { "PanelSelected", palette.Selected }, { "PanelInput", palette.Input } })
                Resources[pair.Key] = new SolidColorBrush(pair.Value);
            var options = prefs.Appearance; bool detailed = prefs.AppearanceTheme == "Custom" && options.OverrideSurfaces;
            Resources["PanelPrimary"] = BootstrapBrush(detailed && !String.IsNullOrEmpty(options.PrimaryButtonColor) ? AppearancePalette.Parse(options.PrimaryButtonColor) : palette.Accent, detailed ? options.PrimaryButtonOpacity : 100);
            if (detailed) {
                Resources["PanelButton"] = BootstrapBrush(AppearancePalette.Parse(options.ButtonColor), options.ButtonOpacity);
                Resources["PanelButtonInk"] = BootstrapBrush(AppearancePalette.Parse(options.ButtonTextColor), options.ButtonTextOpacity);
                Resources["PanelAccentInk"] = BootstrapBrush(palette.AccentInk, options.AccentTextOpacity);
            }
            Foreground = new SolidColorBrush(palette.Ink);
            var root = new Grid { Background = new LinearGradientBrush(palette.Start, palette.End, 35) };
            root.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) { if (e.OriginalSource == root && e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            body = new StackPanel { Margin = new Thickness(32, 24, 32, 24) };
            var brand = new Grid { Margin = new Thickness(0, 0, 0, 22), Height = 46, Background = Brushes.Transparent };
            brand.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("rainstrap.ico")) {
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                Icon = decoder.Frames.OrderByDescending(frame => frame.PixelWidth).First();
            }
            brand.Children.Add(new Image { Source = Icon, Width = 46, Height = 46, HorizontalAlignment = HorizontalAlignment.Left });
            brand.Children.Add(new LocalizedTextBlock { Text = "Rain Strap", FontFamily = new FontFamily("Segoe UI"), FontSize = 20, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(60, 0, 0, 0) });
            body.Children.Add(brand);
            Heading = new LocalizedTextBlock { Name = "BootstrapHeading", Text = "正在启动 Roblox", FontSize = 22, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 9) }; body.Children.Add(Heading);
            Detail = new LocalizedTextBlock { Name = "BootstrapDetail", Text = "正在查找本地客户端…", Foreground = new SolidColorBrush(palette.Muted), TextWrapping = TextWrapping.Wrap, Height = 46, LineHeight = 22 }; body.Children.Add(Detail);
            Progress = new ProgressBar { Name = "BootstrapProgress", Height = 4, IsIndeterminate = true, Foreground = new SolidColorBrush(palette.Accent), Background = new SolidColorBrush(palette.Line), Margin = new Thickness(0, 15, 0, 20) }; body.Children.Add(Progress);
            Progress.Template = (ControlTemplate)XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type ProgressBar}'>
                <Grid><Border x:Name='PART_Track' Background='{TemplateBinding Background}' CornerRadius='2'/>
                <Border x:Name='PART_Indicator' Background='{TemplateBinding Foreground}' CornerRadius='2' HorizontalAlignment='Left'/></Grid>
                <ControlTemplate.Triggers><Trigger Property='IsIndeterminate' Value='True'>
                <Trigger.EnterActions><BeginStoryboard x:Name='Pulse'><Storyboard RepeatBehavior='Forever' AutoReverse='True'><DoubleAnimation Storyboard.TargetName='PART_Indicator' Storyboard.TargetProperty='Opacity' From='.3' To='1' Duration='0:0:0.9'/></Storyboard></BeginStoryboard></Trigger.EnterActions>
                <Trigger.ExitActions><RemoveStoryboard BeginStoryboardName='Pulse'/></Trigger.ExitActions>
                </Trigger></ControlTemplate.Triggers></ControlTemplate>");
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Continue = MakeButton("继续启动", true); Continue.Name = "BootstrapContinue"; Continue.Visibility = Visibility.Collapsed;
            Continue.Click += delegate { Continue.IsEnabled = false; confirmation.TrySetResult(true); };
            Cancel = MakeButton("取消", false); Cancel.Name = "BootstrapCancel"; Cancel.Margin = new Thickness(10, 0, 0, 0);
            Cancel.Click += delegate { Close(); };
            actions.Children.Add(Continue); actions.Children.Add(Cancel); body.Children.Add(actions);
            root.Children.Add(body); Content = root;
            Closed += delegate { closing = true; cancellation.Cancel(); confirmation.TrySetResult(false); };
            Loaded += async delegate {
                if (preview) return;
                Opacity = 0; BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
                await LaunchAsync();
            };
        }

        private static Brush BootstrapBrush(Color color, double opacity) { color.A = (byte)Math.Round(opacity * 2.55); return new SolidColorBrush(color); }
        private Button MakeButton(string text, bool primary)
        { return new LocalizedButton { Content = text, Height = 38, MinWidth = 94, Padding = new Thickness(16, 0, 16, 0), Foreground = (Brush)Resources[primary ? "PanelAccentInk" : "PanelButtonInk"], Style = (Style)Resources[primary ? "PrimaryButton" : "QuietButton"] }; }

        internal void ShowConfirmation()
        {
            Heading.Text = "Roblox 已在运行";
            Detail.Text = "继续启动可能导致现有 Roblox 会话退出。需要多账号同时运行时，请先在设置中启用多开。";
            Progress.Visibility = Visibility.Collapsed; Continue.Visibility = Visibility.Visible;
        }
        internal void ShowStage(string message)
        { Heading.Text = "正在启动 Roblox"; Detail.Text = message; Continue.Visibility = Visibility.Collapsed; Progress.Visibility = Visibility.Visible; }
        internal void ShowDispatched()
        { dispatched = true; ShowStage("已提交启动请求，正在等待游戏窗口…"); Cancel.Content = "停止等待"; }
        internal void ShowFailure(string message)
        { Heading.Text = "启动未完成"; Detail.Text = message; Progress.Visibility = Visibility.Collapsed; Continue.Visibility = Visibility.Collapsed; Cancel.Content = "关闭"; }

        private async Task LaunchAsync()
        {
            try {
                ShowStage("正在检查 Roblox 最新版本…");
                var progress = new Progress<Tuple<double, string>>(value => {
                    if (closing) return;
                    Detail.Text = value.Item2;
                    Progress.IsIndeterminate = value.Item1 <= 0;
                    Progress.Value = Math.Max(0, Math.Min(100, value.Item1));
                });
                var update = await Task.Run(() => ClientAutoUpdate.EnsureLatest(cancellation.Token,
                    (percent, message) => ((IProgress<Tuple<double, string>>)progress).Report(Tuple.Create(percent, message))));
                string player = update.Player;
                cancellation.Token.ThrowIfCancellationRequested();
                if (player == null) {
                    ShowFailure("尚未安装 Roblox。请在 Rain Strap 的启动设置 → 本地客户端中下载客户端。");
                    Continue.Content = "打开启动器"; Continue.Visibility = Visibility.Visible;
                    Continue.Click += delegate { Process.Start(new ProcessStartInfo(AppPaths.LauncherExecutable) { UseShellExecute = false }); Close(); };
                    return;
                }
                if (RobloxLocator.RunningCount() > 0 && !MultiInstanceGate.IsSharedActive()) {
                    ShowConfirmation();
                    if (!await confirmation.Task) return;
                }
                cancellation.Token.ThrowIfCancellationRequested();
                ShowStage("正在校验 Roblox 官方客户端签名…");
                await Task.Run(() => ClientSignature.Verify(player));
                cancellation.Token.ThrowIfCancellationRequested();
                var baseline = BootstrapProcesses.Snapshot();
                DateTime started = DateTime.UtcNow;
                ShowStage("正在打开本地 Roblox 客户端…");
                using (var process = Process.Start(request.BuildStartInfo(player))) {
                    if (process == null) throw new InvalidOperationException();
                    RobloxPerformance.PreferHighPerformancePower(process);
                    ShowDispatched();
                    // A launcher can hand off to a new player process. Only accept a new,
                    // same-path process from this session, never an existing game window.
                    var timer = Stopwatch.StartNew();
                    while (timer.Elapsed < TimeSpan.FromSeconds(60)) {
                        cancellation.Token.ThrowIfCancellationRequested();
                        bool visible = await Task.Run(() => BootstrapProcesses.HasNewWindow(player, baseline, started));
                        cancellation.Token.ThrowIfCancellationRequested();
                        if (visible) {
                            Detail.Text = "Roblox 窗口已打开"; Progress.IsIndeterminate = false; Progress.Value = 100;
                            if (associatedAppPaths.Length > 0) {
                                Detail.Text = "Roblox 窗口已打开 · 正在打开关联软件…";
                                string[] failed = await Task.Run(() => AssociatedApps.Start(associatedAppPaths, cancellation.Token));
                                cancellation.Token.ThrowIfCancellationRequested();
                                if (failed.Length > 0) {
                                    Detail.Text = "Roblox 已启动。以下关联软件未能打开：" + String.Join("、", failed);
                                    Detail.ToolTip = Detail.Text;
                                    Cancel.Content = "关闭";
                                    return;
                                }
                            }
                            var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(180)); fade.Completed += delegate { Close(); }; BeginAnimation(OpacityProperty, fade); return;
                        }
                        await Task.Delay(250, cancellation.Token);
                    }
                }
                ShowFailure("暂未检测到新的游戏窗口。若 Roblox 已打开可关闭此页；否则请检查客户端版本或网络后重试。");
            }
            catch (OperationCanceledException) { }
            catch (Exception) {
                // Never log protocol arguments or exception details: web launch URLs contain tickets.
                if (!closing) ShowFailure(dispatched ? "Roblox 启动请求已发送，但等待窗口时发生错误。请检查游戏窗口。" : "无法启动 Roblox，请检查客户端是否完整、签名是否有效以及文件访问权限。");
            }
        }

        internal static int Run(string[] args)
        {
            BootstrapRequest value;
            try {
                if (args.Length < 1 || args.Length > 2) throw new ArgumentException();
                value = BootstrapRequest.Parse(args[0], args.Length == 2 ? args[1] : null);
            }
            catch (ArgumentException) {
                AppMessage.Show("无法识别这个 Roblox 启动链接（RS-LINK）。请重新点击官方网页的 Play。", "Rain Strap", MessageBoxButton.OK, MessageBoxImage.Warning); return 1;
            }
            try {
                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                app.Run(new BootstrapWindow(value, false)); return 0;
            }
            catch (Exception error) {
                // Only an exception type/code is shown: its message may contain launch data.
                AppMessage.Show("Rain Strap 启动页面无法打开（RS-UI：" + error.GetType().Name + " / " + error.HResult.ToString("X8") + "）。请重开 Rain Strap 后重试。", "Rain Strap", MessageBoxButton.OK, MessageBoxImage.Warning); return 1;
            }
        }
    }

    internal static class BootstrapProcesses
    {
        private static readonly int CurrentSession = ReadSession();
        private static int ReadSession() { using (var current = Process.GetCurrentProcess()) return current.SessionId; }
        internal static HashSet<int> Snapshot()
        {
            var ids = new HashSet<int>();
            foreach (var process in Process.GetProcessesByName("RobloxPlayerBeta")) using (process) { ids.Add(process.Id); }
            return ids;
        }
        internal static bool Matches(string expected, HashSet<int> baseline, DateTime launched, int session, int id, string path, DateTime created, bool hasWindow)
        { return !baseline.Contains(id) && session == CurrentSession && created >= launched.AddSeconds(-1) && String.Equals(expected, path, StringComparison.OrdinalIgnoreCase) && hasWindow; }
        internal static bool HasNewWindow(string expected, HashSet<int> baseline, DateTime launched)
        {
            foreach (var process in Process.GetProcessesByName("RobloxPlayerBeta")) using (process) {
                try {
                    if (!Matches(expected, baseline, launched, process.SessionId, process.Id, process.MainModule.FileName,
                        process.StartTime.ToUniversalTime(), process.MainWindowHandle != IntPtr.Zero)) continue;
                    RobloxPerformance.PreferHighPerformancePower(process);
                    return true;
                }
                catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
            }
            return false;
        }
    }
}
