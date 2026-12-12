using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RainStrap
{
    internal sealed partial class RainStrapWindow
    {
        private CancellationTokenSource accountAvatars;
        private readonly ProcessAccountProfiles accountAvatarCache = new ProcessAccountProfiles();
        private ScrollViewer multiActionScroll;
        private TextBox multiPrivateServer;

        private Grid BuildMultiPage()
        {
            var page = new Grid { Name = "MultiInstancePage", Visibility = Visibility.Collapsed };
            page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            page.RowDefinitions.Add(new RowDefinition());

            var header = new DockPanel { Margin = new Thickness(0, 0, 147, 20) };
            var back = Button("‹  返回", false, "MultiBack");
            back.Height = 38;
            back.Margin = new Thickness(0, 0, 18, 0);
            back.Click += delegate { ReturnFromMultiPage(); };
            header.Children.Add(back);
            var title = new StackPanel();
            title.Children.Add(new LocalizedTextBlock { Text = "账号多开", FontSize = 26, FontWeight = FontWeights.Bold });
            title.Children.Add(Hint("选择账号，用各自的浏览器资料登录或进入 Roblox。"));
            header.Children.Add(title);
            page.Children.Add(header);

            var columns = new Grid();
            columns.ColumnDefinitions.Add(new ColumnDefinition());
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(288) });
            page.Children.Add(columns);
            Grid.SetRow(columns, 1);

            var left = new Grid();
            left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            left.RowDefinitions.Add(new RowDefinition());
            left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            left.Children.Add(Label("账号管理"));

            var addRow = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            addRow.ColumnDefinitions.Add(new ColumnDefinition());
            addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            accountName = AccountTextInput("AccountAliasInput", 40, "为新的独立账号资料填写别名");
            accountName.Margin = new Thickness(0, 0, 8, 0);
            accountName.KeyDown += delegate(object sender, KeyEventArgs args) {
                if (args.Key == Key.Enter && accountAdd.IsEnabled) { AddAccount(); args.Handled = true; }
            };
            accountAdd = Button("添加账号", false, "AccountAddButton");
            accountRefresh = Button("刷新", false, "AccountRefreshButton");
            accountRefresh.Margin = new Thickness(8, 0, 0, 0);
            accountAdd.Click += delegate { AddAccount(); };
            accountRefresh.Click += delegate { LoadSharedAccounts(); RefreshMultiSummary(); };
            addRow.Children.Add(accountName);
            addRow.Children.Add(accountAdd); Grid.SetColumn(accountAdd, 1);
            addRow.Children.Add(accountRefresh); Grid.SetColumn(accountRefresh, 2);
            left.Children.Add(addRow); Grid.SetRow(addRow, 1);
            left.Children.Add(accountList); Grid.SetRow(accountList, 2);

            var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0), LastChildFill = true };
            accountRemove = Button("移除选中资料", false, "RemoveAccountButton");
            accountRemove.Height = 36;
            accountRemove.Margin = new Thickness(8, 0, 0, 0);
            accountRemove.Click += delegate { RemoveAccountProfiles(SelectedAccounts()); };
            DockPanel.SetDock(accountRemove, Dock.Right);
            footer.Children.Add(accountRemove);
            compatibilityStatus.VerticalAlignment = VerticalAlignment.Center;
            footer.Children.Add(compatibilityStatus);
            left.Children.Add(footer); Grid.SetRow(footer, 3);
            var roster = Card(left); roster.Margin = new Thickness(0);
            columns.Children.Add(roster);

            var actions = new StackPanel();
            actions.Children.Add(Label("多开服务"));
            actions.Children.Add(multiEnabled);
            multiStatus.Margin = new Thickness(0, 8, 0, 12);
            actions.Children.Add(multiStatus);
            actions.Children.Add(Hint("开启间隔"));
            multiSpacing.Margin = new Thickness(0, 5, 0, 12);
            actions.Children.Add(multiSpacing);

            actions.Children.Add(Hint("私服链接（可选）"));
            multiPrivateServer = AccountTextInput("MultiPrivateServerLink", 4096, "粘贴 Roblox 生成的私人服务器链接");
            multiPrivateServer.Margin = new Thickness(0, 5, 0, 4);
            actions.Children.Add(multiPrivateServer);
            actions.Children.Add(Hint("填入后，勾选的账号将尝试进入同一私服。"));
            multiSummary.Margin = new Thickness(0, 6, 0, 14);
            actions.Children.Add(multiSummary);
            multiLaunch.Content = "开启选定账号";
            actions.Children.Add(multiLaunch);
            accountLogin.Margin = new Thickness(0, 8, 0, 0);
            actions.Children.Add(accountLogin);
            var secondary = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            multiCancel.Margin = new Thickness(0, 0, 8, 8);
            secondary.Children.Add(multiCancel);
            var save = Button("保存偏好", false, "SaveMultiPreferences");
            save.Margin = new Thickness(0, 0, 0, 8);
            save.Click += delegate {
                try { SavePreferencesCore(); multiStatus.Text = "偏好已保存。"; }
                catch (Exception error) { multiStatus.Text = "保存失败：" + error.Message; }
            };
            secondary.Children.Add(save);
            actions.Children.Add(secondary);
            actions.Children.Add(Hint("新账号请先用「登录选定账号」完成官网登录。"));
            actions.Children.Add(BuildCrashRecoverySection());
            multiActionScroll = new ScrollViewer {
                Name = "MultiActionScroll", Content = actions, Padding = new Thickness(0, 0, 4, 0),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            SmoothScroll.Attach(multiActionScroll);
            DropDownScrollGuard.Attach(multiActionScroll, this);
            var controls = Card(multiActionScroll); controls.Margin = new Thickness(0);
            columns.Children.Add(controls); Grid.SetColumn(controls, 2);
            return page;
        }

        private static TextBox AccountTextInput(string name, int maxLength, string hint)
        {
            return new LocalizedTextBox {
                Name = name, Height = 44, MaxLength = maxLength, Padding = new Thickness(12, 0, 12, 0),
                VerticalContentAlignment = VerticalAlignment.Center, ToolTip = hint
            };
        }

        internal void OpenMultiPage()
        {
            if (!IsSettingsExpanded || transitioning || closing || closeAnimating || applying || multiPage.IsVisible) return;
            ReturnFromMemoryPage(); ReturnFromMusicPage();
            DropDownScrollGuard.Close(settingsScroll); SmoothScroll.Stop(settingsScroll);
            PanelMotion.Stop(pages); PanelMotion.Stop(settingsPanel);
            settingsPanel.Visibility = Visibility.Collapsed;
            multiPage.Visibility = Visibility.Visible;
            LoadSharedAccounts();
            RefreshMultiSummary();
            UpdateHeaderModeVisibility();
            if (CanAnimate) PanelMotion.Reveal(multiPage, 230, 5, .996, null);
        }

        internal void ReturnFromMultiPage()
        {
            if (!multiPage.IsVisible) return;
            if (accountAvatars != null) accountAvatars.Cancel();
            DropDownScrollGuard.Close(multiActionScroll); SmoothScroll.Stop(multiActionScroll); SmoothScroll.Stop(accountList);
            PanelMotion.Stop(multiPage); multiPage.Visibility = Visibility.Collapsed;
            settingsPanel.Visibility = Visibility.Visible;
            UpdateHeaderModeVisibility();
        }

        private sealed class AccountRow : Grid
        {
            internal readonly AccountProfile Profile;
            internal readonly CheckBox Check;
            internal readonly Border Avatar;
            internal readonly TextBlock Identity;

            internal AccountRow(AccountProfile profile, CheckBox check, Border avatar, TextBlock identity)
            { Profile = profile; Check = check; Avatar = avatar; Identity = identity; }
        }

        private ListBoxItem CreateAccountItem(AccountProfile profile, bool selected)
        {
            var check = new LocalizedCheckBox { Name = "MultiAccountSelected", IsChecked = selected, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            check.SetResourceReference(StyleProperty, "AccountCheck");
            System.Windows.Automation.AutomationProperties.SetName(check, profile.Name);
            check.Checked += delegate { RefreshMultiSummary(); UpdateMultiLaunchState(); };
            check.Unchecked += delegate { RefreshMultiSummary(); UpdateMultiLaunchState(); };
            var glyph = new System.Windows.Shapes.Path {
                Data = Geometry.Parse(NavigationIcon("accounts")), Width = 19, Height = 19, StrokeThickness = 1.4,
                Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            glyph.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "PanelMuted");
            var avatar = new Border { Name = "MultiAccountAvatar", Width = 44, Height = 44, CornerRadius = new CornerRadius(11), Child = glyph };
            avatar.SetResourceReference(Border.BackgroundProperty, "PanelButton");
            var alias = AccountDisplayName(profile.Name); alias.Name = "MultiAccountAlias";
            alias.SetResourceReference(TextBlock.ForegroundProperty, "PanelInk");
            alias.TextTrimming = TextTrimming.CharacterEllipsis; alias.FontWeight = FontWeights.SemiBold; alias.FontSize = 14;
            alias.ToolTip = profile.Name;
            var identity = Small("独立浏览器账号", 11); identity.Name = "MultiAccountIdentity"; identity.TextTrimming = TextTrimming.CharacterEllipsis; identity.TextWrapping = TextWrapping.NoWrap;
            var names = new StackPanel { Margin = new Thickness(12, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            names.Children.Add(alias); names.Children.Add(identity);
            var settings = Button("设置", false, "MultiAccountSettings"); settings.Height = 34; settings.MinHeight = 34; settings.Padding = new Thickness(14, 0, 14, 0);
            settings.Click += delegate { EditAccountRow(profile); };
            var row = new AccountRow(profile, check, avatar, identity) { Margin = new Thickness(0, 0, 4, 0), MinHeight = 64 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(check);
            row.Children.Add(avatar); Grid.SetColumn(avatar, 1);
            row.Children.Add(names); Grid.SetColumn(names, 2);
            row.Children.Add(settings); Grid.SetColumn(settings, 3);
            return new LocalizedListBoxItem { Content = row, Padding = new Thickness(4, 2, 6, 2), HorizontalContentAlignment = HorizontalAlignment.Stretch };
        }

        private AccountRow[] AccountRows()
        {
            return accountList.Items.OfType<ListBoxItem>().Select(item => item.Content as AccountRow).Where(row => row != null).ToArray();
        }

        private async void LoadAccountAvatars()
        {
            if (accountAvatars != null) accountAvatars.Cancel();
            if (Program.Verification || !multiPage.IsVisible || closing) return;
            var request = new CancellationTokenSource();
            accountAvatars = request;
            try {
                var known = RecoveryAccountIdentities.Load();
                foreach (var row in AccountRows()) {
                    long id = row.Profile.PublicUserId;
                    if (id <= 0 && !known.TryGetValue(row.Profile.Id, out id)) continue;
                    var profile = await accountAvatarCache.GetAsync(id, request.Token);
                    if (request.IsCancellationRequested) return;
                    if (profile == null) continue;
                    row.Identity.Text = "@" + profile.Username;
                    if (profile.Avatar == null) continue;
                    try {
                        using (var stream = new MemoryStream(profile.Avatar)) {
                            var bitmap = new BitmapImage();
                            bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad;
                            bitmap.DecodePixelWidth = 96; bitmap.StreamSource = stream; bitmap.EndInit(); bitmap.Freeze();
                            row.Avatar.Child = null;
                            row.Avatar.Background = new ImageBrush(bitmap) { Stretch = Stretch.UniformToFill };
                        }
                    }
                    catch (NotSupportedException) { }
                    catch (IOException) { }
                }
            }
            catch (OperationCanceledException) { }
            finally { if (accountAvatars == request) accountAvatars = null; request.Dispose(); }
        }

        private void EditAccountRow(AccountProfile profile)
        {
            if (multiCancellation != null) return;
            using (var request = new CancellationTokenSource())
                BuildAccountDialog(profile, request).ShowDialog();
        }

        internal Window BuildAccountDialog(AccountProfile profile, CancellationTokenSource request)
        {
            var dialog = new LocalizedWindow {
                Owner = this, Title = "账号设置", Width = 440, SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
                FontFamily = FontFamily, FontSize = FontSize
            };
            dialog.Resources.MergedDictionaries.Add(Resources);
            dialog.SetResourceReference(BackgroundProperty, "PanelPopup");
            dialog.SetResourceReference(ForegroundProperty, "PanelInk");
            var form = new StackPanel { Margin = new Thickness(22) };
            form.Children.Add(Label("备注名称"));
            var alias = AccountTextInput("EditAccountAlias", 40, "备注名称");
            alias.Text = profile.Name; form.Children.Add(alias);
            var identityLabel = Label("Roblox 用户名或用户 ID"); identityLabel.Margin = new Thickness(0, 16, 0, 8);
            form.Children.Add(identityLabel);
            var identity = AccountTextInput("EditAccountPublicId", 24, "Roblox 用户名或用户 ID");
            if (profile.PublicUserId > 0) identity.Text = profile.PublicUserId.ToString(CultureInfo.InvariantCulture);
            form.Children.Add(identity);
            form.Children.Add(Hint("用于显示公开头像和用户名。留空时优先使用已确认的账号身份。"));
            var rule = savedPreferences.Recovery.ServerFor(profile.Id);
            var restart = Switch("开启自重启", "EditAccountRestart");
            restart.Margin = new Thickness(0, 12, 0, 10);
            restart.IsChecked = rule.Length > 0;
            restart.IsEnabled = !RecoveryActive && !recoveryPreparing && !recoveryBusy;
            form.Children.Add(restart);
            var privateLink = AccountTextInput("EditAccountPrivateLink", 4096, "粘贴 Roblox 生成的私人服务器链接");
            privateLink.Text = rule;
            var linkPanel = new StackPanel();
            linkPanel.Children.Add(Hint("私人服务器链接"));
            linkPanel.Children.Add(privateLink);
            linkPanel.Children.Add(Hint("保存后，在多开服务里点击「启动自重启」。"));
            linkPanel.IsEnabled = restart.IsEnabled;
            linkPanel.SetBinding(VisibilityProperty, new System.Windows.Data.Binding("IsChecked") {
                Source = restart, Converter = new BooleanToVisibilityConverter()
            });
            form.Children.Add(linkPanel);
            var status = Hint(""); form.Children.Add(status);
            privateLink.TextChanged += delegate { status.Text = ""; };
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            var remove = Button("移除资料", false, "RemoveSingleAccount");
            var cancel = Button("取消", false, "CancelAccountSettings"); cancel.IsCancel = true; cancel.Margin = new Thickness(8, 0, 0, 0);
            var save = Button("保存", true, "SaveAccountSettings"); save.IsDefault = true; save.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(remove); actions.Children.Add(cancel); actions.Children.Add(save);
            form.Children.Add(actions);
            dialog.Content = form;
            {
                dialog.Closed += delegate { request.Cancel(); };
                remove.Click += delegate { if (RemoveAccountProfiles(new[] { profile }, dialog)) dialog.Close(); };
                save.Click += async delegate {
                    save.IsEnabled = false; remove.IsEnabled = false;
                    try {
                        string server = !restart.IsEnabled ? rule : restart.IsChecked == true ? PrivateServerTarget.Parse(privateLink.Text).Url : "";
                        string value = identity.Text.Trim();
                        long user = 0;
                        if (value.Length > 0 && value != profile.PublicUserId.ToString(CultureInfo.InvariantCulture)) {
                            status.Text = "正在读取 Roblox 公开资料…";
                            user = (await PublicRobloxAccounts.LookupAsync(value, request.Token)).Id;
                        }
                        else if (value.Length > 0) user = profile.PublicUserId;
                        if (request.IsCancellationRequested) return;
                        AccountProfileEditor.Update(AppPaths.RainCenterSettings, new[] { profile.Id }, alias.Text, false, user);
                        if (restart.IsEnabled && (rule != server || savedPreferences.Recovery.AccountIds.Contains(profile.Id)))
                            SaveAccountRecovery(profile.Id, server);
                        LoadSharedAccounts(); RefreshMultiSummary();
                        dialog.Close();
                    }
                    catch (Exception error) { if (!request.IsCancellationRequested) status.Text = "未保存：" + error.Message; }
                    finally { save.IsEnabled = true; remove.IsEnabled = true; }
                };
                dialog.Loaded += delegate { alias.Focus(); alias.SelectAll(); };
            }
            return dialog;
        }

        private void SaveAccountRecovery(string account, string server)
        {
            var persisted = PreferencesStore.Load();
            var options = persisted.Recovery;
            if (server.Length == 0) options.AccountServers.Remove(account.ToLowerInvariant());
            else options.AccountServers[account.ToLowerInvariant()] = server;
            options.AccountIds = options.AccountIds.Where(id => !String.Equals(id, account, StringComparison.OrdinalIgnoreCase)).ToArray();
            PreferencesStore.Save(persisted);
            savedPreferences.Recovery = options;
        }

        private bool RemoveAccountProfiles(AccountProfile[] profiles, Window owner = null)
        {
            if (profiles.Length == 0 || multiCancellation != null) return false;
            if (AppMessage.Show(owner ?? this, "移除选中的账号资料？浏览器登录资料会保留。", "移除资料", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return false;
            try {
                AccountProfileEditor.Update(profiles.Select(account => account.Id).ToArray(), "", true);
                LoadSharedAccounts(); RefreshMultiSummary();
                multiStatus.Text = "已移除账号别名，浏览器登录资料仍保留。";
                return true;
            }
            catch (Exception error) { AppMessage.Show(owner ?? this, error.Message, "账号设置", MessageBoxButton.OK, MessageBoxImage.Information); return false; }
        }
    }
}
