using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace RainStrap
{
    internal sealed class MemoryPanel : UserControl
    {
        private sealed class ClientRow
        {
            internal MemoryClient Client;
            internal ListBoxItem Item;
            internal TextBlock Name, Details;
            internal Image Avatar;
            internal PublicRobloxAccount Account;
            internal long DetectedId;
            internal string IdentityStatus = "等待识别 · 进入游戏后自动读取";
            internal int Draft = 2048;
        }
        private readonly MemoryController controller;
        private readonly ListBox clients;
        private readonly StackPanel editor;
        private readonly TextBlock systemStatus, title, stats, applied, feedback, empty, identityStatus;
        private readonly Image avatar;
        private readonly Slider maximum;
        private readonly TextBox amount, username;
        private readonly Button apply, remove, clean, associate;
        private readonly DispatcherTimer timer;
        private readonly Dictionary<string, ClientRow> rows = new Dictionary<string, ClientRow>();
        private static readonly ImageSource DefaultAvatar = CreateDefaultAvatar();
        private CancellationTokenSource lookup;
        private CancellationTokenSource identityRequest;
        private readonly RobloxProcessIdentity identityReader = new RobloxProcessIdentity();
        private readonly ProcessAccountProfiles profiles = new ProcessAccountProfiles();
        private DateTime nextIdentityCheck;
        private bool identifying;
        private bool refreshing, updating, closed, busy, active;
        internal event EventHandler BackRequested;
        internal bool AutomaticRefresh = true;
        private ClientRow Selected { get { var item = clients.SelectedItem as ListBoxItem; return item == null ? null : item.Tag as ClientRow; } }

        internal MemoryPanel(Window owner, MemoryController manager)
        {
            controller = manager; UseLayoutRounding = true; FontSize = 13;
            SetResourceReference(ForegroundProperty, "PanelInk");
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition()); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var heading = new Grid { Margin = new Thickness(0, 0, 182, 0) }; heading.ColumnDefinitions.Add(new ColumnDefinition()); heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var caption = Text("客户端内存管理", 23, false); caption.FontWeight = FontWeights.SemiBold; caption.MouseLeftButtonDown += delegate { try { owner.DragMove(); } catch (InvalidOperationException) { } }; heading.Children.Add(caption);
            var back = new LocalizedButton { Content = "返回设置", Name = "BackFromMemoryPage", MinWidth = 96 }; back.Click += delegate { if (BackRequested != null) BackRequested(this, EventArgs.Empty); }; heading.Children.Add(back); Grid.SetColumn(back, 1); root.Children.Add(heading);
            var tools = new Grid { Margin = new Thickness(0, 14, 0, 16) }; tools.ColumnDefinitions.Add(new ColumnDefinition()); tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            systemStatus = Text("正在检测客户端…", 12, true); systemStatus.VerticalAlignment = VerticalAlignment.Center; tools.Children.Add(systemStatus);
            var refresh = new LocalizedButton { Content = "刷新客户端", Name = "RefreshMemoryClients", Padding = new Thickness(12, 8, 12, 8) }; refresh.Click += async delegate { await RefreshClientsAsync(); };
            tools.Children.Add(refresh); Grid.SetColumn(refresh, 1); root.Children.Add(tools); Grid.SetRow(tools, 1);
            var body = new Grid(); body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(238) }); body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) }); body.ColumnDefinitions.Add(new ColumnDefinition());
            clients = new ListBox { Name = "MemoryClientList", BorderThickness = new Thickness(0), Padding = new Thickness(4), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            clients.SetResourceReference(Control.BackgroundProperty, "PanelCard"); ScrollViewer.SetHorizontalScrollBarVisibility(clients, ScrollBarVisibility.Disabled); ScrollViewer.SetCanContentScroll(clients, false); SmoothScroll.Attach(clients);
            clients.ItemContainerStyle = (Style)System.Windows.Markup.XamlReader.Parse(@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ListBoxItem'>
                <Setter Property='Background' Value='{DynamicResource PanelCard}'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/>
                <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'>
                <Border x:Name='Surface' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' Background='{TemplateBinding Background}' BorderBrush='{DynamicResource PanelLine}' BorderThickness='1' CornerRadius='14' Padding='{TemplateBinding Padding}'>
                <ContentPresenter/></Border><ControlTemplate.Triggers>
                <Trigger Property='IsSelected' Value='True'><Setter TargetName='Surface' Property='Background' Value='{DynamicResource PanelSelected}'/></Trigger>
                <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Surface' Property='BorderBrush' Value='{DynamicResource PanelAccent}'/></Trigger>
                </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>");
            clients.SelectionChanged += delegate { SelectionChanged(); }; body.Children.Add(clients);
            var content = new Grid(); Grid.SetColumn(content, 2); body.Children.Add(content);
            empty = Text("暂无可管理的客户端\n\n先启动 Roblox，再刷新列表。权限不足或无法读取的进程不会出现在列表中。", 14, true); empty.VerticalAlignment = VerticalAlignment.Center; content.Children.Add(empty);
            editor = new StackPanel { Name = "MemoryClientEditor", Visibility = Visibility.Collapsed };
            var identity = new Grid(); identity.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) }); identity.ColumnDefinitions.Add(new ColumnDefinition());
            avatar = new Image { Name = "MemoryAccountAvatar", Width = 52, Height = 52 }; identity.Children.Add(avatar);
            title = Text("未关联账号", 18, false); title.Name = "MemoryAccountName"; title.FontWeight = FontWeights.SemiBold; identity.Children.Add(title); Grid.SetColumn(title, 1); editor.Children.Add(identity);
            identityStatus = Text("等待自动识别", 11, true); identityStatus.Name = "MemoryAccountSource"; identityStatus.Margin = new Thickness(0, 8, 0, 0); editor.Children.Add(identityStatus);
            stats = Text("", 12, true); stats.Margin = new Thickness(0, 12, 0, 12); stats.Name = "MemoryClientMetrics"; editor.Children.Add(stats);
            var manual = new LocalizedExpander { Header = "手动关联 · 自动识别不可用时使用", IsExpanded = false, Margin = new Thickness(0, 0, 0, 8) };
            var manualBody = new StackPanel(); manual.Content = manualBody; editor.Children.Add(manual);
            manualBody.Children.Add(Text("用户名或用户 ID", 12, true));
            var bind = new Grid { Margin = new Thickness(0, 8, 0, 6) }; bind.ColumnDefinitions.Add(new ColumnDefinition()); bind.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            username = new LocalizedTextBox { Name = "MemoryAccountLookup", Height = 44, MaxLength = 24, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(12, 0, 12, 0) };
            associate = new LocalizedButton { Name = "BindMemoryAccount", Content = "关联", Margin = new Thickness(8, 0, 0, 0), MinWidth = 66 };
            associate.Click += async delegate { await AssociateAsync(); }; bind.Children.Add(username); bind.Children.Add(associate); Grid.SetColumn(associate, 1); manualBody.Children.Add(bind);
            manualBody.Children.Add(Text("手动关联是备注，不验证实际登录身份；自动识别不会覆盖手动备注。", 11, true));
            var resume = new LocalizedButton { Name = "ResumeMemoryAccountDetection", Content = "恢复自动识别", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
            resume.Click += async delegate { var row = Selected; if (row == null) return; if (lookup != null) lookup.Cancel(); controller.ResumeAutomatic(row.Client.Key); row.IdentityStatus = "等待重新识别…"; UpdateIdentity(row); nextIdentityCheck = DateTime.MinValue; await RefreshClientsAsync(); };
            manualBody.Children.Add(resume);
            var limitHeading = Text("常驻物理内存上限", 15, false); limitHeading.Margin = new Thickness(0, 20, 0, 8); limitHeading.FontWeight = FontWeights.SemiBold; editor.Children.Add(limitHeading);
            var value = new Grid(); value.ColumnDefinitions.Add(new ColumnDefinition()); value.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(104) }); value.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            maximum = new LocalizedSlider { Name = "ClientMemorySlider", Minimum = 256, Maximum = MemoryController.MaximumMegabytes(), Value = 2048, TickFrequency = 64, IsSnapToTickEnabled = true, SmallChange = 64, LargeChange = 256, Height = 42, Margin = new Thickness(0, 0, 14, 0) };
            amount = new LocalizedTextBox { Name = "ClientMemoryAmount", Text = "2048", Height = 44, MaxLength = 6, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(10, 0, 10, 0), FontFamily = new FontFamily("Consolas") };
            var unit = Text("MB", 12, true); unit.VerticalAlignment = VerticalAlignment.Center; unit.Margin = new Thickness(6, 0, 0, 0);
            value.Children.Add(maximum); value.Children.Add(amount); value.Children.Add(unit); Grid.SetColumn(amount, 1); Grid.SetColumn(unit, 2); editor.Children.Add(value);
            maximum.ValueChanged += delegate { if (updating) return; updating = true; amount.Text = Math.Round(maximum.Value).ToString(CultureInfo.InvariantCulture); if (Selected != null) Selected.Draft = (int)Math.Round(maximum.Value); updating = false; };
            amount.TextChanged += delegate { if (updating) return; int number; if (Int32.TryParse(amount.Text, out number) && number >= maximum.Minimum && number <= maximum.Maximum) { updating = true; maximum.Value = number; if (Selected != null) Selected.Draft = number; updating = false; } };
            applied = Text("尚未开启限制", 12, true); applied.Name = "ClientMemoryLimitState"; applied.Margin = new Thickness(0, 10, 0, 8); editor.Children.Add(applied);
            var actions = new WrapPanel(); apply = new LocalizedButton { Name = "ApplyClientMemoryLimit", Content = "应用限制", Margin = new Thickness(0, 0, 8, 8) };
            remove = new LocalizedButton { Name = "RemoveClientMemoryLimit", Content = "解除限制", Margin = new Thickness(0, 0, 8, 8) }; clean = new LocalizedButton { Name = "TrimSelectedClientMemory", Content = "清理此客户端", Margin = new Thickness(0, 0, 0, 8) };
            apply.Click += async delegate { var row = Selected; if (row == null) return; try { int limit = MemoryController.ParseLimit(amount.Text, (int)maximum.Maximum); await RunAsync(() => controller.Apply(row.Client, limit)); } catch (Exception exception) { feedback.Text = exception.Message; } };
            remove.Click += async delegate { var row = Selected; if (row != null) await RunAsync(() => controller.Remove(row.Client)); };
            clean.Click += async delegate { var row = Selected; if (row != null) await RunAsync(() => MemoryController.TrimClient(row.Client)); };
            actions.Children.Add(apply); actions.Children.Add(remove); actions.Children.Add(clean); editor.Children.Add(actions);
            editor.Children.Add(Text("上限不包含显存或全部分配量；过低可能增加换页卡顿。返回设置后继续保持限制，正常退出启动器时恢复原策略。", 11, true));
            var scroll = new ScrollViewer { Content = editor, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }; SmoothScroll.Attach(scroll); content.Children.Add(scroll);
            root.Children.Add(body); Grid.SetRow(body, 2);
            feedback = Text("选择一个客户端，拖动滑杆或输入 MB，再点击应用。", 12, true); feedback.Name = "MemoryPanelFeedback"; feedback.Margin = new Thickness(0, 18, 0, 0); root.Children.Add(feedback); Grid.SetRow(feedback, 3);
            Content = root;
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; timer.Tick += async delegate { if (AutomaticRefresh && active && owner.WindowState != WindowState.Minimized) await RefreshClientsAsync(); };
        }

        internal async void SetActive(bool value)
        {
            active = value; timer.Stop();
            if (!active) { if (lookup != null) lookup.Cancel(); if (identityRequest != null) identityRequest.Cancel(); return; }
            nextIdentityCheck = DateTime.MinValue;
            if (AutomaticRefresh && !closed) { await RefreshClientsAsync(); if (active && !closed) timer.Start(); }
        }

        internal void Shutdown()
        {
            closed = true; active = false; timer.Stop(); if (lookup != null) lookup.Cancel(); if (identityRequest != null) identityRequest.Cancel();
        }

        private static TextBlock Text(string text, double size, bool muted)
        {
            var block = new LocalizedTextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap }; block.SetResourceReference(TextBlock.ForegroundProperty, muted ? "PanelMuted" : "PanelInk"); return block;
        }
        private async Task RefreshClientsAsync()
        {
            if (refreshing || closed || !active) return; refreshing = true;
            try {
                var snapshot = await Task.Run(() => MemoryController.Enumerate()); if (closed || !active) return;
                controller.Prune(); controller.PruneAccounts(snapshot); ShowClients(snapshot);
                var physical = MemoryNative.SystemStatus(); systemStatus.Text = snapshot.Count + " 个客户端 · 系统可用 " + (physical.AvailablePhysical / (double)MemoryNative.Megabyte / 1024).ToString("0.0") + " / " + (physical.TotalPhysical / (double)MemoryNative.Megabyte / 1024).ToString("0.0") + " GB";
                if (AutomaticRefresh && !identifying && DateTime.UtcNow >= nextIdentityCheck) IdentifyAccounts(snapshot);
            }
            catch (Exception exception) { if (!closed) feedback.Text = "刷新失败：" + exception.Message; }
            finally { refreshing = false; }
        }
        internal void ShowClients(IList<MemoryClient> snapshot)
        {
            foreach (string key in rows.Keys.Where(key => !snapshot.Any(client => client.Key == key)).ToArray()) { clients.Items.Remove(rows[key].Item); rows.Remove(key); }
            foreach (var client in snapshot) {
                ClientRow row;
                if (!rows.TryGetValue(client.Key, out row)) {
                    row = new ClientRow { Client = client, Draft = Math.Min(Math.Max(2048, (int)Math.Ceiling(client.WorkingBytes / (double)MemoryNative.Megabyte * 1.25 / 128) * 128), (int)maximum.Maximum) };
                    int existing = controller.LimitFor(client.Key); if (existing > 0) row.Draft = existing;
                    var panel = new StackPanel(); row.Avatar = new Image { Width = 38, Height = 38, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
                    row.Name = Text("客户端 " + client.ProcessId, 13, false); row.Details = Text("", 11, true); panel.Children.Add(row.Avatar); panel.Children.Add(row.Name); panel.Children.Add(row.Details);
                    row.Item = new LocalizedListBoxItem { Tag = row, Content = panel, Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 6), HorizontalContentAlignment = HorizontalAlignment.Stretch };
                    rows.Add(client.Key, row); clients.Items.Add(row.Item);
                }
                row.Client = client; UpdateIdentity(row);
            }
            if (clients.SelectedItem == null && clients.Items.Count > 0) clients.SelectedIndex = 0;
            systemStatus.Text = snapshot.Count + " 个客户端";
            empty.Visibility = clients.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed; editor.Visibility = Selected == null ? Visibility.Collapsed : Visibility.Visible; UpdateSelected();
        }
        private void SelectionChanged()
        {
            if (lookup != null) lookup.Cancel(); associate.IsEnabled = true;
            var row = Selected; if (row == null) { editor.Visibility = Visibility.Collapsed; return; }
            updating = true; maximum.Value = row.Draft; amount.Text = row.Draft.ToString(CultureInfo.InvariantCulture); updating = false;
            username.Text = row.Account == null ? "" : row.Account.Username; UpdateSelected();
        }
        private void UpdateSelected()
        {
            var row = Selected; if (row == null) return;
            L10n.SetPreserve(title, row.Account != null);
            title.Text = row.Account == null ? (row.DetectedId > 0 ? "用户 ID " + row.DetectedId : "等待识别账号") : row.Account.DisplayName + "\n@" + row.Account.Username;
            identityStatus.Text = row.Account == null ? row.IdentityStatus : controller.IsAutomatic(row.Client.Key) ? "自动识别 · 此 PID 游戏日志 · 用户 ID " + row.Account.Id : "手动关联 · 未验证实际登录身份";
            avatar.Source = row.Avatar.Source;
            stats.Text = "PID " + row.Client.ProcessId + " · 常驻物理内存 " + (row.Client.WorkingBytes / (double)MemoryNative.Megabyte).ToString("0.0") + " MB\n私有分配 " + (row.Client.PrivateBytes / (double)MemoryNative.Megabyte).ToString("0.0") + " MB";
            int limit = controller.LimitFor(row.Client.Key); applied.Text = limit > 0 ? "已应用：" + limit + " MB 常驻上限" : "Rain Strap 限制未开启";
            remove.IsEnabled = !busy && limit > 0; apply.IsEnabled = !busy; clean.IsEnabled = !busy;
        }
        private async Task RunAsync(Func<string> action)
        {
            if (busy) return; busy = true; UpdateSelected();
            try { string result = await Task.Run(action); if (!closed) { feedback.Text = result; await RefreshClientsAsync(); } }
            catch (Exception exception) { if (!closed) feedback.Text = "操作未完成：" + exception.Message; }
            finally { busy = false; if (!closed) UpdateSelected(); }
        }
        private async Task AssociateAsync()
        {
            var row = Selected; if (row == null) return;
            if (lookup != null) lookup.Cancel(); var request = new CancellationTokenSource(); lookup = request; associate.IsEnabled = false;
            try {
                feedback.Text = "正在读取 Roblox 公开账号资料…";
                var account = await PublicRobloxAccounts.LookupAsync(username.Text, request.Token);
                if (closed || request.IsCancellationRequested || Selected != row || !rows.ContainsKey(row.Client.Key)) return;
                controller.Bind(row.Client.Key, account); UpdateIdentity(row);
                feedback.Text = "已关联公开资料至 PID " + row.Client.ProcessId + (account.Avatar == null ? "，头像暂不可用。" : "。");
            }
            catch (OperationCanceledException) { }
            catch (Exception exception) { if (!closed && !request.IsCancellationRequested) feedback.Text = "关联失败：" + exception.Message; }
            finally { if (Object.ReferenceEquals(lookup, request)) { lookup = null; if (!closed) associate.IsEnabled = true; } request.Dispose(); }
        }
        private void UpdateIdentity(ClientRow row)
        {
            var account = controller.AccountFor(row.Client.Key);
            if (!Object.ReferenceEquals(row.Account, account) || row.Avatar.Source == null) { row.Account = account; row.Avatar.Source = AvatarSource(account); }
            L10n.SetPreserve(row.Name, account != null);
            row.Name.Text = account == null ? (row.DetectedId > 0 ? "用户 ID " + row.DetectedId : "等待识别账号") : account.DisplayName + "\n@" + account.Username;
            row.Details.Text = "PID " + row.Client.ProcessId + " · " + (row.Client.WorkingBytes / (double)MemoryNative.Megabyte).ToString("0") + " MB\n" + (account == null ? row.IdentityStatus : controller.IsAutomatic(row.Client.Key) ? "自动识别" : "手动关联");
            if (Selected == row) UpdateSelected();
        }
        private async void IdentifyAccounts(IList<MemoryClient> snapshot)
        {
            identifying = true; var request = new CancellationTokenSource(); identityRequest = request;
            try {
                var identities = await Task.Run(() => identityReader.Discover(snapshot, request.Token), request.Token);
                if (closed || !active || request.IsCancellationRequested) return;
                foreach (var identity in identities) {
                    ClientRow row; if (!rows.TryGetValue(identity.Key, out row)) continue;
                    if (row.DetectedId != identity.UserId || identity.UserId == 0) controller.ClearAutomatic(identity.Key);
                    row.DetectedId = identity.UserId; row.IdentityStatus = identity.Status; UpdateIdentity(row);
                }
                // One lookup per distinct user, with a short failure backoff and bounded in-memory cache.
                foreach (long id in identities.Where(item => item.UserId > 0).Select(item => item.UserId).Distinct()) {
                    request.Token.ThrowIfCancellationRequested();
                    var targets = identities.Where(item => item.UserId == id).Select(item => rows.ContainsKey(item.Key) ? rows[item.Key] : null).Where(row => row != null).ToArray();
                    if (targets.All(row => row.Account != null && !controller.IsAutomatic(row.Client.Key))) continue;
                    var account = await profiles.GetAsync(id, request.Token);
                    if (closed || !active || request.IsCancellationRequested) return;
                    foreach (var row in targets) {
                        ClientRow current;
                        if (!rows.TryGetValue(row.Client.Key, out current) || !Object.ReferenceEquals(current, row) || row.DetectedId != id) continue;
                        bool alive = await Task.Run(() => RobloxProcessIdentity.IsCurrent(row.Client), request.Token);
                        if (closed || !active || request.IsCancellationRequested || !alive || !rows.TryGetValue(row.Client.Key, out current) || !Object.ReferenceEquals(current, row)) continue;
                        if (account != null) controller.BindAutomatic(row.Client.Key, account);
                        else row.IdentityStatus = "已识别 ID " + id + " · 资料暂不可用，稍后重试";
                        UpdateIdentity(row);
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception) { if (!closed && active && !request.IsCancellationRequested) foreach (var row in rows.Values) { row.IdentityStatus = "自动识别暂不可用 · 可手动关联"; UpdateIdentity(row); } }
            finally { identifying = false; nextIdentityCheck = DateTime.UtcNow.AddSeconds(5); if (Object.ReferenceEquals(identityRequest, request)) identityRequest = null; request.Dispose(); }
        }
        internal static ImageSource AvatarSource(PublicRobloxAccount account)
        {
            if (account == null || account.Avatar == null) return DefaultAvatar;
            try {
                using (var stream = new MemoryStream(account.Avatar)) {
                    var bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.DecodePixelWidth = 150; bitmap.StreamSource = stream; bitmap.EndInit(); bitmap.Freeze(); return bitmap;
                }
            }
            catch (NotSupportedException) { return DefaultAvatar; }
            catch (IOException) { return DefaultAvatar; }
        }
        private static ImageSource CreateDefaultAvatar()
        {
            var drawing = new DrawingGroup(); var brush = new SolidColorBrush(Color.FromRgb(143, 163, 191));
            drawing.Children.Add(new GeometryDrawing(brush, null, new EllipseGeometry(new Point(26, 15), 9, 9)));
            drawing.Children.Add(new GeometryDrawing(brush, null, Geometry.Parse("M 8 46 C 8 23 44 23 44 46 Z")));
            var image = new DrawingImage(drawing); image.Freeze(); return image;
        }
    }
}
