using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RainStrap
{
    internal static class MemoryChecks
    {
        internal static void Run(string fixture, List<string> results)
        {
            Check(MemoryController.ParseLimit("1536", 8192) == 1536, "内存 MB 输入精确解析整数", results);
            foreach (string text in new[] { "", "0", "255", "8193", "1.5", "-256", "999999999999" }) {
                bool rejected = false; try { MemoryController.ParseLimit(text, 8192); } catch (ArgumentException) { rejected = true; }
                Check(rejected, "拒绝无效内存上限：" + text, results);
            }
            Check(!new MemoryClient { ProcessId = 123, Started = 1 }.Key.Equals(new MemoryClient { ProcessId = 123, Started = 2 }.Key), "客户端标识包含启动时间，避免 PID 复用串号", results);
            using (var own = Process.GetCurrentProcess()) {
                bool rejected = false;
                try { using (MemoryController.OpenClient(new MemoryClient { ProcessId = own.Id, SessionId = own.SessionId, Started = own.StartTime.ToUniversalTime().ToFileTimeUtc() })) { } }
                catch (InvalidOperationException) { rejected = true; }
                Check(rejected, "内存管理拒绝非 Roblox 进程", results);
            }
            var account = PublicRobloxAccounts.ParseProfile(new Dictionary<string, object> { { "id", 123L }, { "name", "FixtureUser" }, { "displayName", "测试资料" } }, 123);
            Check(account.Id == 123 && account.Username == "FixtureUser" && account.DisplayName == "测试资料", "公开账号名称与 ID 解析", results);
            bool mismatch = false; try { PublicRobloxAccounts.ParseProfile(new Dictionary<string, object> { { "id", 12 }, { "name", "other" } }, 123); } catch (InvalidDataException) { mismatch = true; }
            Check(mismatch && PublicRobloxAccounts.IsAvatarAddress(new Uri("https://tr.rbxcdn.com/avatar.png")) && !PublicRobloxAccounts.IsAvatarAddress(new Uri("https://rbxcdn.com.evil.test/avatar.png")) && !PublicRobloxAccounts.IsAvatarAddress(new Uri("http://tr.rbxcdn.com/avatar.png")), "账号响应 ID 校验与头像地址约束", results);
            ProcessIdentityChecks.Run(fixture, results);
            var steps = new List<int>();
            int partial = SystemMemoryCleaner.ExecuteSteps(() => steps.Add(1),
                delegate { steps.Add(2); throw new System.ComponentModel.Win32Exception(5); }, () => steps.Add(3));
            Check(partial == (SystemMemoryCleaner.ResultMarker | 5) && String.Join(",", steps) == "1,2,3" &&
                SystemMemoryCleaner.Describe(partial, 1024UL * 1048576, 1040UL * 1048576).Contains("变化 +16 MB"),
                "整机清理模拟验证三项独立执行并报告可用内存变化", results);
            Check(SystemMemoryCleaner.Request(delegate { throw new System.ComponentModel.Win32Exception(1223); }, () => 1048576UL).Contains("已取消管理员授权") &&
                SystemMemoryCleaner.Request(() => 1, () => 1048576UL).Contains("无法确认"),
                "整机清理授权取消或助手退出时不误报成功", results);
            RunNative(fixture, results);
        }

        private static void RunNative(string fixture, List<string> results)
        {
            string folder = Path.Combine(fixture, "memory-worker"); Directory.CreateDirectory(folder);
            string executable = System.Reflection.Assembly.GetExecutingAssembly().Location;
            var info = new ProcessStartInfo(executable, "--memory-probe " + WindowsArguments.QuoteArgument(folder)) { UseShellExecute = false, CreateNoWindow = true };
            using (var child = Process.Start(info)) {
                try {
                    WaitFile(Path.Combine(folder, "ready"), child, 10000);
                    var handle = MemoryNative.OpenProcess(0x1100, false, child.Id);
                    if (handle.IsInvalid) { handle.Dispose(); throw MemoryNative.Error("打开隔离内存测试进程失败"); }
                    WorkingSetPolicy original;
                    using (var lease = new WorkingSetLease(handle)) {
                        original = lease.Original;
                        long before = (long)MemoryNative.ReadCounters(handle).WorkingSet.ToUInt64();
                        long decrease = MemoryNative.Trim(handle);
                        Check(decrease > 0 && (long)MemoryNative.ReadCounters(handle).WorkingSet.ToUInt64() < before, "真实测试进程工作集清理产生可测下降", results);
                        lease.Apply(64);
                        var policy = MemoryNative.ReadPolicy(handle);
                        Check(policy.HardMaximum && policy.Maximum.ToUInt64() == 64UL * (ulong)MemoryNative.Megabyte, "Windows 确认 64 MB 常驻内存硬上限", results);
                        File.WriteAllText(Path.Combine(folder, "touch"), "1"); WaitFile(Path.Combine(folder, "touched"), child, 10000);
                        long working = (long)MemoryNative.ReadCounters(handle).WorkingSet.ToUInt64();
                        Check(working <= 80 * MemoryNative.Megabyte, "测试进程触碰 128 MB 分配后仍遵守常驻上限（含采样容差）", results);
                        lease.Apply(96); lease.Restore(); var restored = MemoryNative.ReadPolicy(handle);
                        Check(restored.Minimum == lease.Original.Minimum && restored.Maximum == lease.Original.Maximum && restored.HardMaximum == lease.Original.HardMaximum, "修改上限后解除，恢复原始工作集策略", results);
                        lease.Apply(64); var external = MemoryNative.LimitedPolicy(MemoryNative.ReadPolicy(handle), 100); MemoryNative.WritePolicy(handle, external); lease.Restore();
                        Check(MemoryNative.ReadPolicy(handle).Maximum == external.Maximum, "解除时保留其他程序后续修改的限制", results);
                        MemoryNative.WritePolicy(handle, lease.Original);
                        lease.Apply(64);
                    }
                    using (var verify = MemoryNative.OpenProcess(0x1000, false, child.Id)) {
                        var restored = MemoryNative.ReadPolicy(verify);
                        Check(restored.Minimum == original.Minimum && restored.Maximum == original.Maximum && restored.HardMaximum == original.HardMaximum, "正常释放管理器时恢复仍在运行的限制", results);
                    }
                    Check(!child.HasExited, "解除和释放内存管理句柄不终止目标进程", results);
                    using (var query = MemoryNative.OpenProcess(0x1000, false, child.Id))
                    using (var watch = new NativeRecoveryProcess(new MemoryClient { ProcessId = child.Id, Started = MemoryNative.StartTime(query), ImagePath = MemoryNative.ImagePath(query) })) {
                        Check(watch.Read() == ClientLife.Alive, "崩溃守护保留隔离子进程句柄并确认存活", results);
                        File.WriteAllText(Path.Combine(folder, "stop"), "1");
                        if (!child.WaitForExit(3000)) throw new IOException("隔离测试进程没有正常退出。");
                        Check(watch.Read() == ClientLife.Exited, "子进程正常退出后保留句柄确认真实退出，不依赖快照缺失", results);
                    }
                }
                finally {
                    File.WriteAllText(Path.Combine(folder, "stop"), "1");
                    if (!child.WaitForExit(3000)) { child.Kill(); child.WaitForExit(3000); }
                }
            }
        }
        private static void WaitFile(string path, Process child, int timeout)
        {
            var elapsed = Stopwatch.StartNew();
            while (!File.Exists(path)) {
                if (child.HasExited || elapsed.ElapsedMilliseconds > timeout) throw new IOException("隔离内存测试进程未按时响应：" + Path.GetFileName(path));
                Thread.Sleep(20);
            }
        }
        internal static int Probe(string folder)
        {
            try {
                Directory.CreateDirectory(folder); var allocation = new byte[128 * 1048576];
                for (int offset = 0; offset < allocation.Length; offset += 4096) allocation[offset] = 1;
                File.WriteAllText(Path.Combine(folder, "ready"), "1"); var elapsed = Stopwatch.StartNew();
                while (!File.Exists(Path.Combine(folder, "stop")) && elapsed.ElapsedMilliseconds < 40000) {
                    if (File.Exists(Path.Combine(folder, "touch")) && !File.Exists(Path.Combine(folder, "touched"))) {
                        for (int offset = 0; offset < allocation.Length; offset += 4096) allocation[offset]++;
                        File.WriteAllText(Path.Combine(folder, "touched"), "1");
                    }
                    Thread.Sleep(20);
                }
                GC.KeepAlive(allocation); return 0;
            }
            catch { return 1; }
        }
        private static void Check(bool condition, string message, List<string> results)
        {
            if (!condition) throw new InvalidOperationException("内存检查失败：" + message); results.Add("PASS " + message);
        }
    }

    internal static partial class UiSmoke
    {
        private static void CheckMemoryAndDropDown(RainStrapWindow window, string output, List<string> results)
        {
            window.SelectSettingsPage("appearance"); Refresh(window);
            var scroll = RequireElement<ScrollViewer>(window, "SettingsScroll"); scroll.ScrollToTop(); Refresh(window);
            var font = RequireElement<ComboBox>(window, "LauncherFontInput"); font.IsDropDownOpen = true; PumpDispatcher(100); Refresh(window);
            var popup = font.Template.FindName("PART_Popup", font) as Popup;
            var inside = popup == null ? null : FindScrollViewer(popup.Child);
            if (inside == null) throw new InvalidOperationException("Font dropdown scroll viewer missing.");
            double parentOffset = scroll.VerticalOffset; inside.ScrollToBottom(); PumpDispatcher(100); Refresh(window);
            if (!font.IsDropDownOpen || Math.Abs(scroll.VerticalOffset - parentOffset) > .1) throw new InvalidOperationException("Scrolling a dropdown changed the page or closed the menu.");
            scroll.ScrollToVerticalOffset(120); PumpDispatcher(100); Refresh(window);
            if (font.IsDropDownOpen) throw new InvalidOperationException("Page scroll left a detached dropdown open.");
            font.IsDropDownOpen = true; PumpDispatcher(80); SmoothScroll.ScrollBy(scroll, 120); PumpDispatcher(100);
            if (font.IsDropDownOpen) throw new InvalidOperationException("Animated page scroll did not close dropdown.");
            PumpDispatcher(250); font.IsDropDownOpen = true; PumpDispatcher(80); window.SelectSettingsPage("graphics"); Refresh(window);
            if (font.IsDropDownOpen) throw new InvalidOperationException("Page switch left a dropdown open.");
            results.Add("PASS Dropdown internal scrolling stays local; page scrolling, animated scrolling and page switching close detached menus");
            var section = RequireElement<FrameworkElement>(window, "MemoryOptimizationSection"); section.BringIntoView(); PumpDispatcher(100); Refresh(window);
            var graphics = RequireElement<StackPanel>(window, "GraphicsSettingsPage");
            var presetsSection = RequireElement<FrameworkElement>(window, "GraphicsPresetSection");
            var memoryShortcut = RequireElement<Button>(window, "GraphicsSettingsPageSection1");
            var cleanSystem = RequireElement<Button>(window, "CleanSystemMemory");
            if (graphics.Children.IndexOf(section) != graphics.Children.IndexOf(presetsSection) + 1 ||
                (string)memoryShortcut.Content != L10n.T("内存优化") || !cleanSystem.IsVisible || !cleanSystem.IsEnabled)
                throw new InvalidOperationException("System cleanup must be in Memory optimization directly below the graphics presets.");
            EnsureWithin(cleanSystem, section);
            EnsureWithin(RequireElement<Button>(window, "OpenMemoryPanel"), RequireElement<FrameworkElement>(window, "SettingsPanel"));
            SavePreview(window, Path.Combine(output, "preview-graphics-memory.png"));
            results.Add("PASS System cleanup and client memory manager follow graphics presets; FPS benchmark shortcut is removed");
            {
                var controller = window.memoryController;
                var panel = window.MemoryPage; panel.AutomaticRefresh = false;
                var original = new Rect(window.Left, window.Top, window.Width, window.Height);
                int windowCount = Application.Current.Windows.Count;
                double originalOffset = scroll.VerticalOffset;
                try {
                    RequireElement<Button>(window, "OpenMemoryPanel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window);
                    if (Application.Current.Windows.Count != windowCount || new Rect(window.Left, window.Top, window.Width, window.Height) != original || !panel.IsVisible || RequireElement<FrameworkElement>(window, "SettingsPanel").Visibility != Visibility.Collapsed || RequireElement<Grid>(window, "TransitionLayer").Children.Count != 0) throw new InvalidOperationException("Memory navigation opened another window, moved the window or started expansion animation.");
                    var first = new MemoryClient { ProcessId = 12001, Started = 100, SessionId = 1, WorkingBytes = 900 * MemoryNative.Megabyte, PrivateBytes = 1500 * MemoryNative.Megabyte };
                    var second = new MemoryClient { ProcessId = 12002, Started = 200, SessionId = 1, WorkingBytes = 700 * MemoryNative.Megabyte, PrivateBytes = 1100 * MemoryNative.Megabyte };
                    byte[] picture; var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create((BitmapSource)window.Icon)); using (var stream = new MemoryStream()) { encoder.Save(stream); picture = stream.ToArray(); }
                    controller.Bind(first.Key, new PublicRobloxAccount { Id = 101, Username = "FixtureRain", DisplayName = "测试账号 · Rain", Avatar = picture });
                    controller.BindAutomatic(second.Key, new PublicRobloxAccount { Id = 202, Username = "AutoRain", DisplayName = "自动账号 · Rain", Avatar = picture });
                    panel.ShowClients(new[] { first, second }); Refresh(window);
                    if (RequireElement<Image>(panel, "MemoryAccountAvatar").Source == null || !RequireElement<TextBlock>(panel, "MemoryAccountName").Text.Contains("FixtureRain")) throw new InvalidOperationException("Account identity/avatar missing from memory panel.");
                    var amount = RequireElement<TextBox>(panel, "ClientMemoryAmount"); var slider = RequireElement<Slider>(panel, "ClientMemorySlider");
                    amount.Text = "1536"; Refresh(window); if (slider.Value != 1536) throw new InvalidOperationException("Memory text did not update slider.");
                    slider.Value = 1792; if (amount.Text != "1792") throw new InvalidOperationException("Memory slider did not update text.");
                    var list = RequireElement<ListBox>(panel, "MemoryClientList"); list.SelectedIndex = 1; amount.Text = "1024"; list.SelectedIndex = 0;
                    if (!RequireElement<TextBlock>(panel, "MemoryAccountSource").Text.Contains("手动关联")) throw new InvalidOperationException("Manual account source missing.");
                    list.SelectedIndex = 1;
                    if (!RequireElement<TextBlock>(panel, "MemoryAccountName").Text.Contains("AutoRain") || !RequireElement<TextBlock>(panel, "MemoryAccountSource").Text.Contains("自动识别") || !RequireElement<TextBlock>(panel, "MemoryAccountSource").Text.Contains("202") || RequireElement<Image>(panel, "MemoryAccountAvatar").Source == null) throw new InvalidOperationException("Automatic account name, ID, avatar or source missing.");
                    list.SelectedIndex = 0;
                    results.Add("PASS Automatic PID account shows username, display name, avatar, user ID and distinct manual/automatic source");
                    if (amount.Text != "1792") throw new InvalidOperationException("Per-client memory draft was lost.");
                    panel.ShowClients(new[] { first, second }); if (amount.Text != "1792") throw new InvalidOperationException("Refresh discarded a memory draft.");
                    RequireElement<Button>(panel, "BackFromMemoryPage").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window);
                    if (panel.IsVisible || !RequireElement<FrameworkElement>(window, "GraphicsSettingsPage").IsVisible || Math.Abs(scroll.VerticalOffset - originalOffset) > 1 || new Rect(window.Left, window.Top, window.Width, window.Height) != original) throw new InvalidOperationException("Returning from memory lost the settings page, scroll or window bounds.");
                    RequireElement<Button>(window, "OpenMemoryPanel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window);
                    if (amount.Text != "1792" || controller.AccountFor(first.Key) == null) throw new InvalidOperationException("Memory navigation lost draft or account state.");
                    SavePreview(window, Path.Combine(output, "preview-memory-full-page.png"));
                    Arrange(window, 880, 620); Refresh(window); amount.Text = "256"; Rect text = amount.GetRectFromCharacterIndex(0);
                    if (text.IsEmpty || text.Height < 12 || text.Bottom > amount.ActualHeight) throw new InvalidOperationException("Memory amount text is clipped.");
                    RequireElement<Button>(panel, "ApplyClientMemoryLimit").BringIntoView(); Refresh(window);
                    EnsureWithin(RequireElement<Button>(panel, "ApplyClientMemoryLimit"), panel);
                    EnsureWithin(RequireElement<Button>(panel, "BackFromMemoryPage"), panel);
                    SavePreview(window, Path.Combine(output, "preview-memory-panel-fixture.png"));
                    panel.ShowClients(new[] { new MemoryClient { ProcessId = first.ProcessId, Started = 300, WorkingBytes = 100 * MemoryNative.Megabyte }, second }); list.SelectedIndex = 1; list.SelectedIndex = 0; Refresh(window);
                    if (RequireElement<TextBlock>(panel, "MemoryAccountName").Text.Contains("FixtureRain")) throw new InvalidOperationException("Reused PID inherited an old account binding.");
                    results.Add("PASS Memory panel shows bound name/avatar and process metrics; slider/text sync, per-client drafts, minimum layout and PID reuse isolation pass without changing Roblox");
                    results.Add("PASS Memory page uses the same window without resizing or expansion animation; return preserves graphics settings, scroll, account binding and drafts");
                }
                finally { RequireElement<Button>(panel, "BackFromMemoryPage").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Arrange(window, original.Width, original.Height); }
            }
        }
    }
}
