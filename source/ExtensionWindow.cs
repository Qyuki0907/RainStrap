using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RainStrap
{
    internal sealed partial class RainStrapWindow
    {
        private StackPanel extensionsPage;
        private RadioButton extensionsNav;
        private Button riShadeInstall, riShadeToggle;
        private TextBlock riShadeState, riShadeFeedback;
        private Process riShadeProcess;
        private string riShadeStopFile;
        private bool riShadeBusy, riShadeStopping;
        private const string RiShadePackageHash = "B48579CA9E6F8BDD5F06A4256035DDB7343F92B923A36A91F05FDD0A7FE602AD";
        private const string RiShadeFilename = "RiShade-zh-r3.exe";

        private static string RiShadeFolder { get { return Path.Combine(AppPaths.DataRoot, "Extensions", "RiShade"); } }
        private static string RiShadeInstalled { get { return Path.Combine(RiShadeFolder, RiShadeFilename); } }
        private static string RiShadePackage { get { return Path.Combine(AppPaths.BaseDirectory, RiShadeFilename); } }

        private void InitializeExtensionsPage()
        {
            extensionsNav = Navigation("扩展", "extensions", "extensions");
            extensionsPage = Page("ExtensionsPage", "扩展", "安装和管理 Rain Strap 的附加工具。");

            var content = new StackPanel();
            var heading = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 12) };
            riShadeState = Small("", 12); riShadeState.Name = "RiShadeState";
            riShadeState.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(riShadeState, Dock.Right);
            heading.Children.Add(riShadeState);
            heading.Children.Add(new TextBlock { Text = "RiShade", FontSize = 18, FontWeight = FontWeights.SemiBold });
            content.Children.Add(heading);
            content.Children.Add(Hint("游戏画面滤镜 · v1.0.0.5 · 简体中文"));
            content.Children.Add(Hint("独立屏幕滤镜，包含调色、锐化、泛光和景深预设。进入 Roblox 后启用，按 F8 显示或隐藏设置。"));
            riShadeInstall = Button("安装", true, "InstallRiShade");
            riShadeToggle = Button("启用", true, "ToggleRiShade");
            var upstream = Button("项目主页", false, "RiShadeProject");
            foreach (var button in new[] { riShadeInstall, riShadeToggle, upstream }) button.Margin = new Thickness(0, 0, 8, 8);
            riShadeInstall.Click += async delegate { await InstallRiShadeAsync(); };
            riShadeToggle.Click += async delegate { if (riShadeProcess == null) await StartRiShadeAsync(); else StopRiShade(); };
            upstream.Click += delegate {
                if (Program.Verification) return;
                try { Process.Start(new ProcessStartInfo("https://github.com/KloBraticc/RiShade-old") { UseShellExecute = true }); }
                catch (Exception error) { riShadeFeedback.Text = error.Message; }
            };
            var actions = Actions(riShadeInstall, riShadeToggle, upstream);
            actions.Margin = new Thickness(0, 10, 0, 0);
            content.Children.Add(actions);
            riShadeFeedback = Hint(""); riShadeFeedback.Name = "RiShadeFeedback"; content.Children.Add(riShadeFeedback);
            extensionsPage.Children.Add(Card(content));
            pages.Children.Add(extensionsPage);
            RefreshRiShadeControls();
        }

        private void RefreshRiShadeControls()
        {
            bool installed = File.Exists(RiShadeInstalled);
            bool package = File.Exists(RiShadePackage);
            bool running = riShadeProcess != null;
            riShadeState.Text = riShadeStopping ? "正在停用…" : running ? "运行中" : installed ? "已安装" : "未安装";
            riShadeInstall.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;
            riShadeInstall.IsEnabled = package && !riShadeBusy && !Program.Verification;
            riShadeToggle.Visibility = installed || running ? Visibility.Visible : Visibility.Collapsed;
            riShadeToggle.Content = running ? "停用" : "启用";
            riShadeToggle.IsEnabled = !riShadeBusy && !riShadeStopping && !Program.Verification;
            if (!installed && !package && String.IsNullOrEmpty(riShadeFeedback.Text))
                riShadeFeedback.Text = "将 RiShade-zh-r3.exe 放到 Rain Strap 同一目录后，即可安装。";
            RefreshModOverlayStatus();
        }

        private static void VerifyRiShadePackage(string path)
        {
            using (var input = File.OpenRead(path))
            using (var sha = SHA256.Create()) {
                var hash = BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "");
                if (!String.Equals(hash, RiShadePackageHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("RiShade 安装包校验失败，请使用本版配套的中文扩展。");
            }
        }

        private async Task InstallRiShadeAsync()
        {
            if (Program.Verification || riShadeBusy || File.Exists(RiShadeInstalled)) return;
            riShadeBusy = true; RefreshRiShadeControls();
            riShadeFeedback.Text = "正在校验并安装 RiShade…";
            try {
                await Task.Run(delegate {
                    Directory.CreateDirectory(RiShadeFolder);
                    string pending = Path.Combine(RiShadeFolder, Guid.NewGuid().ToString("N") + ".tmp");
                    try {
                        File.Copy(RiShadePackage, pending);
                        VerifyRiShadePackage(pending);
                        if (!File.Exists(RiShadeInstalled)) {
                            try { File.Move(pending, RiShadeInstalled); }
                            catch (IOException) { if (!File.Exists(RiShadeInstalled)) throw; VerifyRiShadePackage(RiShadeInstalled); }
                        }
                        else VerifyRiShadePackage(RiShadeInstalled);
                    }
                    finally { if (File.Exists(pending)) File.Delete(pending); }
                });
                riShadeFeedback.Text = "RiShade 中文版已安装。";
            }
            catch (Exception error) { riShadeFeedback.Text = "安装失败：" + error.Message; }
            finally { riShadeBusy = false; RefreshRiShadeControls(); }
        }

        private async Task StartRiShadeAsync(bool hidePanel = false)
        {
            if (Program.Verification || riShadeBusy || riShadeProcess != null) return;
            if (RobloxLocator.RunningCount() == 0) { riShadeFeedback.Text = "请先打开 Roblox 游戏，再启用 RiShade。"; RefreshModOverlayStatus(); return; }
            riShadeBusy = true; RefreshRiShadeControls();
            try {
                await Task.Run(delegate { VerifyRiShadePackage(RiShadeInstalled); });
                if (closing || closeAnimating) return;
                WriteModFilters(savedPreferences.ModOverlay);
                string stop = Path.Combine(RiShadeFolder, ".stop-" + Guid.NewGuid().ToString("N"));
                var info = new ProcessStartInfo(RiShadeInstalled) { UseShellExecute = false, WorkingDirectory = RiShadeFolder };
                info.EnvironmentVariables["RAINSTRAP_RISHADE_STOP_FILE"] = stop;
                info.EnvironmentVariables["RAINSTRAP_RISHADE_DATA"] = Path.Combine(RiShadeFolder, "Settings");
                info.EnvironmentVariables["RAINSTRAP_RISHADE_FILTERS"] = ModFilterPath;
                if (hidePanel) info.EnvironmentVariables["RAINSTRAP_RISHADE_HIDE_PANEL"] = "1";
                var session = new Process { StartInfo = info };
                session.Exited += delegate {
                    if (Dispatcher.HasShutdownStarted) { DeleteRiShadeStopFile(stop); session.Dispose(); return; }
                    Dispatcher.BeginInvoke(new Action(delegate {
                        DeleteRiShadeStopFile(stop);
                        if (riShadeProcess == session) {
                            bool failed = session.ExitCode != 0;
                            riShadeProcess = null; riShadeStopFile = null; riShadeStopping = false;
                            if (!closing) {
                                riShadeFeedback.Text = failed ? "RiShade 提前退出，请确认游戏窗口已打开。" : "RiShade 已停用。";
                                RefreshRiShadeControls();
                            }
                        }
                        session.Dispose();
                    }));
                };
                try {
                    if (!session.Start()) throw new InvalidOperationException("无法启动 RiShade。");
                    riShadeProcess = session; riShadeStopFile = stop;
                    session.EnableRaisingEvents = true;
                    riShadeFeedback.Text = "按 F8 显示或隐藏滤镜设置。";
                }
                catch {
                    riShadeProcess = null; riShadeStopFile = null;
                    session.Dispose();
                    throw;
                }
            }
            catch (Exception error) { if (!closing) riShadeFeedback.Text = "启用失败：" + error.Message; }
            finally { riShadeBusy = false; if (!closing) RefreshRiShadeControls(); }
        }

        private void StopRiShade()
        {
            if (riShadeProcess == null || riShadeStopping) return;
            try {
                File.WriteAllText(riShadeStopFile, "");
                riShadeStopping = true;
                if (!closing) RefreshRiShadeControls();
            }
            catch (IOException error) { if (!closing) riShadeFeedback.Text = "停用失败：" + error.Message; }
            catch (UnauthorizedAccessException error) { if (!closing) riShadeFeedback.Text = "停用失败：" + error.Message; }
        }

        private static void DeleteRiShadeStopFile(string path)
        {
            try { File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
