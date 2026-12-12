using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace RainStrap
{
    internal sealed partial class RainStrapWindow
    {
        private ComboBox browserChoice;
        private TextBlock browserStatus;
        private List<InstalledBrowser> installedBrowsers;
        private bool loadingBrowsers;

        private FrameworkElement BuildBrowserSettings()
        {
            browserChoice = new LocalizedComboBox { Name = "BrowserChoice", Height = 40, MinWidth = 200, HorizontalContentAlignment = HorizontalAlignment.Left };
            browserStatus = Hint(""); browserStatus.Name = "BrowserSelectionStatus";
            var refresh = Button("刷新检测", false, "RefreshBrowsers"); refresh.Height = 40; refresh.MinWidth = 92; refresh.Margin = new Thickness(10, 0, 0, 0);
            refresh.Click += delegate { LoadBrowserChoices(); };
            var row = new Grid { Margin = new Thickness(0, 6, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(browserChoice); Grid.SetColumn(refresh, 1); row.Children.Add(refresh);
            var body = new StackPanel(); body.Children.Add(row); body.Children.Add(browserStatus);
            body.Children.Add(Hint("用于账号登录和多开网页；开始游戏仍使用本地客户端。切换浏览器后需要重新登录，原有账号资料会保留。"));
            browserChoice.SelectionChanged += delegate {
                if (loadingBrowsers || savedPreferences == null) return;
                var item = browserChoice.SelectedItem as ComboBoxItem; if (item == null) return;
                string choice = (string)item.Tag;
                if (choice == savedPreferences.BrowserChoice) return;
                if (RecoveryActive || multiCancellation != null) { SetSettingsStatus("请先停止崩溃守护或账号队列，再切换浏览器。"); LoadBrowserChoices(); return; }
                try { SaveGeneral(prefs => prefs.BrowserChoice = choice); UpdateBrowserStatus(); }
                catch (Exception error) { SetSettingsStatus("浏览器保存失败：" + error.Message); LoadBrowserChoices(); }
            };
            return Card(new LocalizedExpander { Name = "BrowserSelectionSection", Header = "浏览器选择", IsExpanded = false, Content = body });
        }

        private void LoadBrowserChoices()
        {
            loadingBrowsers = true;
            try {
                installedBrowsers = InstalledBrowsers.Detect(); browserChoice.Items.Clear();
                browserChoice.Items.Add(new LocalizedComboBoxItem { Content = "自动选择（推荐）", Tag = "auto" });
                foreach (var browser in installedBrowsers) browserChoice.Items.Add(new LocalizedComboBoxItem { Content = browser.Name, Tag = browser.Id, ToolTip = browser.Executable });
                string choice = savedPreferences.BrowserChoice;
                if (choice != "auto" && !installedBrowsers.Any(browser => browser.Id == choice)) browserChoice.Items.Add(new LocalizedComboBoxItem { Content = choice + "（未检测到）", Tag = choice });
                browserChoice.SelectedItem = browserChoice.Items.Cast<ComboBoxItem>().First(item => (string)item.Tag == choice);
                UpdateBrowserStatus();
            }
            finally { loadingBrowsers = false; }
        }

        private void UpdateBrowserStatus()
        {
            var selected = InstalledBrowsers.Resolve(savedPreferences.BrowserChoice, installedBrowsers, false);
            if (selected == null) { browserStatus.Text = "未检测到支持的浏览器，安装后可点击刷新检测。"; return; }
            string text = "当前使用：" + selected.Name;
            if (savedPreferences.BrowserChoice != "auto" && selected.Id != savedPreferences.BrowserChoice) text += " · 所选浏览器未安装，临时自动选择";
            if (!selected.Chromium) {
                var automation = InstalledBrowsers.Resolve(savedPreferences.BrowserChoice, installedBrowsers, true);
                text += automation == null ? "\nFirefox 支持账号网页；崩溃守护需要另外安装 Edge 或 Chrome。" : "\nFirefox 支持账号网页；崩溃守护改用：" + automation.Name + "（需要独立登录）";
            }
            browserStatus.Text = text;
        }
    }
}
