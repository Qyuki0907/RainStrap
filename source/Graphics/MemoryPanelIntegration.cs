using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace RainStrap
{
    internal sealed partial class RainStrapWindow
    {
        internal readonly MemoryController memoryController = new MemoryController();
        private MemoryPanel memoryPage;
        internal MemoryPanel MemoryPage
        {
            get {
                if (memoryPage == null) {
                    memoryPage = new MemoryPanel(this, memoryController) { Name = "FullMemoryPage", Visibility = Visibility.Collapsed, Margin = SettingsInset };
                    memoryPage.BackRequested += delegate { ReturnFromMemoryPage(); };
                    panelHost.Children.Insert(panelHost.Children.Count - 1, memoryPage);
                }
                return memoryPage;
            }
        }

        private void OpenMemoryPage()
        {
            if (!IsSettingsExpanded || transitioning || closing || closeAnimating) return;
            DropDownScrollGuard.Close(settingsScroll); SmoothScroll.Stop(settingsScroll);
            PanelMotion.Stop(pages); PanelMotion.Stop(settingsPanel);
            settingsPanel.Visibility = Visibility.Collapsed;
            MemoryPage.Visibility = Visibility.Visible; MemoryPage.SetActive(true);
            UpdateHeaderModeVisibility();
        }

        private void ReturnFromMemoryPage()
        {
            if (memoryPage == null || memoryPage.Visibility != Visibility.Visible) return;
            memoryPage.SetActive(false); memoryPage.Visibility = Visibility.Collapsed;
            settingsPanel.Visibility = Visibility.Visible;
            UpdateHeaderModeVisibility();
        }
        private Border BuildMemorySection()
        {
            var panel = new StackPanel(); panel.Children.Add(Label("内存优化"));
            panel.Children.Add(Hint("清理 Windows 的进程工作集、文件缓存和待机缓存，需要管理员授权。"));
            var clean = Button("清理整机运存", false, "CleanSystemMemory");
            clean.Margin = new Thickness(0, 0, 8, 4);
            var open = Button("打开内存管理", false, "OpenMemoryPanel");
            open.Margin = new Thickness(0, 0, 0, 4);
            var result = Small("", 12);
            result.Name = "SystemMemoryResult"; result.Visibility = Visibility.Collapsed;
            result.Margin = new Thickness(0, 6, 0, 0);
            result.SetResourceReference(TextBlock.ForegroundProperty, "PanelInk");
            clean.Click += async delegate {
                if (!clean.IsEnabled || closing) return;
                clean.IsEnabled = false;
                result.Visibility = Visibility.Visible;
                result.Text = "等待管理员授权并清理整机运存…";
                try { result.Text = await Task.Run((Func<string>)SystemMemoryCleaner.Request); }
                catch (Exception error) { result.Text = "清理未完成：" + error.Message; }
                finally { clean.IsEnabled = true; }
            };
            open.Click += delegate { OpenMemoryPage(); };
            panel.Children.Add(Actions(clean, open));
            panel.Children.Add(result);
            Closed += delegate { if (memoryPage != null) memoryPage.Shutdown(); memoryController.Dispose(); };
            var card = Card(panel); card.Name = "MemoryOptimizationSection"; return card;
        }
    }
}
