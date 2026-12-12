using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RainStrap
{
    internal sealed class PublicServerWindow : LocalizedWindow
    {
        private static readonly string[] RegionNames = {
            "全部区服", "新加坡", "日本", "马来西亚", "印度尼西亚", "印度", "澳大利亚",
            "美国", "英国", "德国", "法国", "荷兰", "巴西"
        };
        private readonly string place;
        private readonly ComboBox regions;
        private readonly ListBox results;
        private readonly TextBlock status;
        private readonly Button refresh, join;
        private readonly Func<string, string, CancellationToken, Task<PublicServerScan>> lookup;
        private readonly Func<string, string> launch;
        private CancellationTokenSource scan;
        private bool opened, closed;

        internal PublicServerWindow(Window owner, PublicExperience game, ImageSource cover, string region, bool preferred,
            Func<string, string, CancellationToken, Task<PublicServerScan>> lookup, Func<string, string> launch,
            Action<string> saveRegion, Action<bool> savePreferred)
        {
            this.lookup = lookup;
            this.launch = launch;
            place = game.PlaceId.ToString(CultureInfo.InvariantCulture);
            Owner = owner;
            Title = "公开服务器";
            Name = "PublicServerWindow";
            Width = 610; Height = 485;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
            UseLayoutRounding = true;
            FontFamily = owner.FontFamily;
            FontSize = 13;
            Resources.MergedDictionaries.Add(owner.Resources);
            SetResourceReference(ForegroundProperty, "PanelInk");
            RoundedWindowFrame.Attach(this);

            var layout = new Grid { Margin = new Thickness(22) };
            for (int index = 0; index < 5; index++)
                layout.RowDefinitions.Add(new RowDefinition { Height = index == 3 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            var header = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 18), Background = Brushes.Transparent };
            var close = ActionButton("关闭", "ClosePublicServerWindow", false);
            DockPanel.SetDock(close, Dock.Right);
            header.Children.Add(close);
            close.Click += delegate { Close(); };
            if (cover != null)
            {
                var icon = new Border { Width = 48, Height = 48, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 12, 0) };
                icon.Background = new ImageBrush(cover) { Stretch = Stretch.UniformToFill };
                DockPanel.SetDock(icon, Dock.Left);
                header.Children.Add(icon);
            }
            var heading = new StackPanel { Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            heading.Children.Add(new TextBlock { Name = "PublicServerGameName", Text = game.Name, FontSize = 21, FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = game.Name });
            heading.Children.Add(new LocalizedTextBlock { Text = "公开服务器", Margin = new Thickness(0, 3, 0, 0) });
            header.Children.Add(heading);
            header.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs args) {
                if (args.ButtonState == MouseButtonState.Pressed && !close.IsMouseOver)
                    try { DragMove(); } catch (InvalidOperationException) { }
            };
            layout.Children.Add(header);

            var tools = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 10) };
            regions = new LocalizedComboBox { Name = "PublicServerRegion", Width = 164, Height = 42,
                HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 8, 0), ToolTip = "区服" };
            foreach (string name in RegionNames) regions.Items.Add(new LocalizedComboBoxItem { Content = name });
            regions.SelectedIndex = Math.Max(0, Array.IndexOf(ServerSelectionService.RegionCodes, region));
            AutomationProperties.SetName(regions, L10n.T("区服"));
            tools.Children.Add(regions);
            refresh = ActionButton("刷新", "RefreshPublicServers", false);
            tools.Children.Add(refresh);
            layout.Children.Add(tools); Grid.SetRow(tools, 1);

            status = new LocalizedTextBlock { Name = "PublicServerStatus", FontSize = 12, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8) };
            layout.Children.Add(status); Grid.SetRow(status, 2);
            results = new ListBox { Name = "PublicServerResults", Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
            ScrollViewer.SetHorizontalScrollBarVisibility(results, ScrollBarVisibility.Disabled);
            ScrollViewer.SetCanContentScroll(results, false);
            SmoothScroll.Attach(results);
            var serverList = new Border { Child = results, BorderThickness = new Thickness(1), Padding = new Thickness(5),
                CornerRadius = new CornerRadius(12) };
            serverList.SetResourceReference(Border.BackgroundProperty, "PanelInput");
            serverList.SetResourceReference(Border.BorderBrushProperty, "PanelLine");
            layout.Children.Add(serverList); Grid.SetRow(serverList, 3);

            var footer = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 14, 0, 0) };
            join = ActionButton("加入所选服务器", "JoinPublicServer", true);
            join.IsEnabled = false;
            DockPanel.SetDock(join, Dock.Right); footer.Children.Add(join);
            var prefer = new LocalizedCheckBox { Name = "PreferThisGame", Content = "小面板启动时优选此游戏",
                IsChecked = preferred, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            prefer.Click += delegate {
                bool enabled = prefer.IsChecked == true;
                try { savePreferred(enabled); }
                catch (Exception) { prefer.IsChecked = !enabled; status.Text = "无法保存启动偏好。"; }
            };
            footer.Children.Add(prefer);
            layout.Children.Add(footer); Grid.SetRow(footer, 4);
            var frame = new Border { CornerRadius = new CornerRadius(24), BorderThickness = new Thickness(1), Child = layout };
            frame.SetResourceReference(Border.BackgroundProperty, "PanelPopup");
            frame.SetResourceReference(Border.BorderBrushProperty, "PanelLine");
            Content = frame;

            refresh.Click += async delegate { await ScanAsync(); };
            regions.SelectionChanged += async delegate {
                if (!opened || closed) return;
                bool saved = true;
                try { saveRegion(SelectedRegion); }
                catch (Exception) { saved = false; }
                string selected = SelectedRegion;
                await ScanAsync();
                if (!saved && !closed && scan == null && SelectedRegion == selected)
                    status.Text += " · 无法保存区服偏好。";
            };
            results.SelectionChanged += delegate { join.IsEnabled = results.SelectedItem is PublicServer; };
            join.Click += delegate {
                var server = results.SelectedItem as PublicServer;
                if (server == null || scan != null) return;
                try { launch(server.Link); Close(); }
                catch (Exception) { status.Text = "无法启动 Roblox，请重试。"; }
            };
            Loaded += async delegate {
                if (opened) return;
                opened = true;
                if (SystemParameters.ClientAreaAnimation && !Program.Verification) PanelMotion.Reveal(frame, 170, 4, .992, null);
                await ScanAsync();
            };
            Closed += delegate { closed = true; if (scan != null) scan.Cancel(); };
            PreviewKeyDown += delegate(object sender, KeyEventArgs args) {
                if (args.Key == Key.Escape && !regions.IsDropDownOpen) { args.Handled = true; Close(); }
            };
        }

        private string SelectedRegion { get { return ServerSelectionService.RegionCodes[Math.Max(0, regions.SelectedIndex)]; } }

        private async Task ScanAsync()
        {
            if (closed) return;
            if (scan != null) scan.Cancel();
            var operation = new CancellationTokenSource();
            scan = operation;
            string region = SelectedRegion;
            results.ItemsSource = null;
            refresh.IsEnabled = false;
            status.Text = region.Length == 0 ? "正在读取官方公开服务器列表…" : "正在查询所选区服…";
            try
            {
                var response = await lookup(place, region, operation.Token);
                if (closed || scan != operation || operation.IsCancellationRequested) return;
                results.ItemsSource = response.Servers;
                if (response.Servers.Count > 0) results.SelectedIndex = 0;
                string summary = response.Servers.Count == 0
                    ? region.Length == 0 ? "扫描范围内没有可加入的公开服务器。" : "地区索引暂无该游戏的候选服务器。"
                    : "找到 " + response.Servers.Count + (region.Length == 0 ? " 个候选 · 空位较多的排在前面。" :
                        response.OfficialListAvailable ? " 个区服候选 · 人数以 Roblox 列表为准。" : " 个区服候选 · Roblox 人数暂不可用。");
                status.Text = response.RouteLabel + " · " + summary;
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (!closed && scan == operation)
                    status.Text = error is ArgumentException || error is IOException || error is InvalidOperationException
                        ? error.Message : "无法查询官方服务器，请稍后重试。";
            }
            finally
            {
                if (scan == operation)
                {
                    scan = null;
                    if (!closed) refresh.IsEnabled = true;
                }
                operation.Dispose();
            }
        }

        private Button ActionButton(string label, string name, bool primary)
        {
            return new LocalizedButton { Name = name, Content = label, Height = 42, Padding = new Thickness(15, 0, 15, 0),
                Style = (Style)FindResource(primary ? "PrimaryButton" : "QuietButton") };
        }
    }
}
