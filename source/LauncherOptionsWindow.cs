using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RainStrap
{
    internal sealed class CloseChoiceWindow : LocalizedWindow
    {
        internal string Action = "Cancel";
        internal readonly CheckBox Remember;
        internal CloseChoiceWindow(Window owner)
        {
            Owner = owner; Title = "关闭 Rain Strap"; Width = 430; Height = 262;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
            FontFamily = owner.FontFamily; FontSize = 13; Resources.MergedDictionaries.Add(owner.Resources);
            RoundedWindowFrame.Attach(this);
            var body = new StackPanel { Margin = new Thickness(27) };
            var heading = new LocalizedTextBlock { Text = "接下来怎么做？", FontSize = 23, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) };
            heading.SetResourceReference(TextBlock.ForegroundProperty, "PanelInk"); body.Children.Add(heading);
            var note = new LocalizedTextBlock { Text = "隐藏到托盘后音乐和崩溃守护会继续运行。点击托盘图标可恢复窗口，右键可直接退出。", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 18) };
            note.SetResourceReference(TextBlock.ForegroundProperty, "PanelMuted"); body.Children.Add(note);
            Remember = new LocalizedCheckBox { Name = "RememberCloseAction", Content = "不再提示", Margin = new Thickness(0, 0, 0, 18) }; body.Children.Add(Remember);
            var actions = new Grid(); actions.ColumnDefinitions.Add(new ColumnDefinition()); actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) }); actions.ColumnDefinitions.Add(new ColumnDefinition());
            var minimize = MakeButton("隐藏到托盘", false); minimize.Name = "ChooseMinimize"; minimize.Click += delegate { Action = "Minimize"; DialogResult = true; };
            var exit = MakeButton("直接退出", true); exit.Name = "ChooseExit"; exit.Click += delegate { Action = "Exit"; DialogResult = true; };
            actions.Children.Add(minimize); actions.Children.Add(exit); Grid.SetColumn(exit, 2); body.Children.Add(actions);
            var surface = new Border { CornerRadius = new CornerRadius(24), Child = body, BorderThickness = new Thickness(1) };
            surface.SetResourceReference(Border.BackgroundProperty, "PanelPopup"); surface.SetResourceReference(Border.BorderBrushProperty, "PanelLine"); Content = surface;
            PreviewKeyDown += delegate(object sender, KeyEventArgs args) { if (args.Key == Key.Escape) { DialogResult = false; args.Handled = true; } };
            Loaded += delegate { if (SystemParameters.ClientAreaAnimation) PanelMotion.Reveal(body, 180, 5, .985, null); };
        }
        private Button MakeButton(string label, bool primary)
        { return new LocalizedButton { Content = label, Height = 40, Padding = new Thickness(12, 0, 12, 0), Style = (Style)FindResource(primary ? "PrimaryButton" : "QuietButton") }; }
    }

    internal sealed partial class RainStrapWindow
    {
        private static TextBlock AccountDisplayName(string name)
        {
            var text = new LocalizedTextBlock { TextWrapping = TextWrapping.Wrap };
            L10n.SetPreserve(text, true); text.Text = name; return text;
        }
        private ComboBox languageChoice, closeActionChoice;
        private bool loadingGeneral, closeDialogOpen;

        private ComboBox BuildLanguageChoice()
        {
            languageChoice = new LocalizedComboBox { Name = "LauncherLanguage", Width = 102, Height = 32, MinHeight = 32, FontSize = 12, FontWeight = FontWeights.Normal, FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"), Padding = new Thickness(10, 0, 23, 0), Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "界面语言" };
            languageChoice.Items.Add(new ComboBoxItem { Content = "中文", Tag = "zh-CN", FontFamily = new FontFamily("Microsoft YaHei UI"), FontSize = 12, FontWeight = FontWeights.Normal });
            languageChoice.Items.Add(new ComboBoxItem { Content = "English", Tag = "en-US", FontFamily = new FontFamily("Segoe UI"), FontSize = 12, FontWeight = FontWeights.Normal });
            L10n.SetPreserve(languageChoice, true);
            languageChoice.SelectionChanged += delegate {
                if (loadingGeneral || savedPreferences == null) return;
                var choice = languageChoice.SelectedItem as ComboBoxItem; if (choice == null) return;
                string language = (string)choice.Tag;
                try {
                    SaveGeneral(delegate(LauncherPreferences prefs) { prefs.UiLanguage = language; });
                    L10n.SetLanguage(language);
                    Language = System.Windows.Markup.XmlLanguage.GetLanguage(language);
                }
                catch (Exception error) { SetSettingsStatus("语言保存失败：" + error.Message); LoadGeneralChoices(); }
            };
            return languageChoice;
        }

        private FrameworkElement BuildCloseSettings()
        {
            closeActionChoice = Select("LauncherCloseAction", new[] { "每次询问", "隐藏到托盘", "直接退出" }, new[] { 0, 1, 2 });
            closeActionChoice.SelectionChanged += delegate {
                if (loadingGeneral || savedPreferences == null) return;
                string action = new[] { "Ask", "Minimize", "Exit" }[SelectedValue(closeActionChoice, 0)];
                try { SaveGeneral(delegate(LauncherPreferences prefs) { prefs.CloseAction = action; }); }
                catch (Exception error) { SetSettingsStatus("关闭选项保存失败：" + error.Message); LoadGeneralChoices(); }
            };
            return SettingRow("关闭窗口时", "可在这里重新开启关闭提示。", closeActionChoice);
        }

        private void LoadGeneralChoices()
        {
            loadingGeneral = true;
            try {
                SelectValue(closeActionChoice, savedPreferences.CloseAction == "Minimize" ? 1 : savedPreferences.CloseAction == "Exit" ? 2 : 0);
                languageChoice.SelectedIndex = savedPreferences.UiLanguage == "en-US" ? 1 : 0;
            }
            finally { loadingGeneral = false; }
        }

        private void SaveGeneral(Action<LauncherPreferences> change)
        {
            if (preferenceReadFailed) throw new InvalidOperationException("偏好文件无法读取，请先修复或移走原文件。");
            // Save only these immediate options, without committing unrelated page drafts.
            var persisted = PreferencesStore.Load(); change(persisted); PreferencesStore.Save(persisted); change(savedPreferences);
        }

        private bool ConfirmLauncherClose()
        {
            if (trayExitRequested || Program.Verification || Dispatcher.HasShutdownStarted) return true;
            if (closeDialogOpen) return false;
            string action = savedPreferences.CloseAction;
            if (action == "Ask") {
                closeDialogOpen = true;
                try {
                    var dialog = new CloseChoiceWindow(this);
                    if (dialog.ShowDialog() != true) return false;
                    action = dialog.Action;
                    if (dialog.Remember.IsChecked == true) {
                        try { string selected = action; SaveGeneral(prefs => prefs.CloseAction = selected); LoadGeneralChoices(); }
                        catch (Exception error) { SetSettingsStatus("关闭选项保存失败：" + error.Message); }
                    }
                }
                finally { closeDialogOpen = false; }
            }
            return ExecuteCloseAction(action);
        }

        private void ShowAboutLauncher()
        {
            CreateAboutWindow().ShowDialog();
        }
        private const string AfdianUrl = "https://afdian.com/a/Qyuki";
        private void OpenAfdian(TextBlock status)
        {
            if (Program.Verification) return;
            try { using (Process.Start(new ProcessStartInfo(AfdianUrl) { UseShellExecute = true })) { } }
            catch (Exception error) { status.Text = "无法打开爱发电主页：" + error.Message; status.ToolTip = status.Text; }
        }
        internal Window CreateAboutWindow()
        {
            var about = new LocalizedWindow { Owner = this, Title = "关于启动器", Width = 526, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, FontFamily = FontFamily, FontSize = 13 };
            about.Resources.MergedDictionaries.Add(Resources); RoundedWindowFrame.Attach(about);
            var body = new StackPanel { Margin = new Thickness(28) };
            Window greeting = null;
            body.Children.Add(BuildAboutHeader(about, delegate {
                if (greeting != null) { greeting.Activate(); return; }
                greeting = CreateAuthorGreeting(about);
                greeting.Closed += delegate { greeting = null; };
                greeting.Show();
            }));
            body.Children.Add(Hint("本地 Roblox 启动、账号管理、画质设置与音乐播放器。"));
            body.Children.Add(Hint("资料保存在程序旁的 RainStrapData 文件夹。Roblox 启动前会检查官方 LIVE 版本。"));
            var license = Hint("Rain Strap 源码采用 GNU GPL v3 发布。第三方组件适用各自的许可证。");
            license.Name = "AboutOpenSourceNotice";
            body.Children.Add(license);
            body.Children.Add(Hint("Rain Strap 由社区独立开发，与 Roblox Corporation 无隶属关系。音乐内容和播放权限由对应平台提供。"));
            var projectLinks = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            projectLinks.Children.Add(AboutProjectLink("GitHub 源码", "AboutSourceCode", LauncherUpdate.Repository));
            projectLinks.Children.Add(AboutProjectLink("第三方许可", "AboutThirdPartyLicenses", LauncherUpdate.Repository + "/blob/main/THIRD-PARTY-NOTICES.md"));
            body.Children.Add(projectLinks);
            var afdian = Button("我的爱发电主页", false, "AboutAfdian"); afdian.HorizontalAlignment = HorizontalAlignment.Left; afdian.Margin = new Thickness(0, 12, 0, 0); afdian.Tag = AfdianUrl; afdian.ToolTip = AfdianUrl;
            afdian.Click += delegate { OpenAfdian(settingsStatus); }; body.Children.Add(afdian);
            var row = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
            var folder = Button("打开配置文件夹", false, "AboutDataFolder"); folder.Margin = new Thickness(0, 8, 8, 0);
            folder.Click += delegate { try { Process.Start(new ProcessStartInfo("explorer.exe", WindowsArguments.QuoteArgument(AppPaths.DataRoot)) { UseShellExecute = false }); } catch (Exception error) { SetSettingsStatus(error.Message); } };
            var updates = Button("升级启动器", false, "AboutOpenLauncherUpdates"); updates.Margin = new Thickness(0, 8, 8, 0);
            updates.Click += delegate { about.Close(); OpenGeneralSettingsSection(launcherUpdateSection); };
            var done = Button("关闭", true, "AboutClose"); done.Margin = new Thickness(0, 8, 0, 0); done.Click += delegate { about.Close(); };
            row.Children.Add(folder); row.Children.Add(updates); row.Children.Add(done); body.Children.Add(row);
            var surface = new Border { CornerRadius = new CornerRadius(24), Child = body, BorderThickness = new Thickness(1) }; surface.SetResourceReference(Border.BackgroundProperty, "PanelPopup"); surface.SetResourceReference(Border.BorderBrushProperty, "PanelLine"); about.Content = surface;
            about.PreviewKeyDown += delegate(object sender, KeyEventArgs e) { if (e.Key == Key.Escape) about.Close(); };
            surface.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) { try { about.DragMove(); } catch (InvalidOperationException) { } } };
            return about;
        }

        private Button AboutProjectLink(string caption, string name, string address)
        {
            var link = Button(caption, false, name);
            link.Margin = new Thickness(0, 0, 8, 0);
            link.Tag = address;
            link.ToolTip = address;
            link.Click += delegate {
                if (Program.Verification) return;
                try { using (Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })) { } }
                catch (Exception) { AppMessage.Show(Window.GetWindow(link), "无法打开浏览器。可以复制链接后手动访问。", "关于启动器", MessageBoxButton.OK); }
            };
            return link;
        }

        private Window CreateAuthorGreeting(Window owner)
        {
            var window = new LocalizedWindow {
                Name = "AboutGreetingWindow", Owner = owner, Title = "我是小雨", Width = 350,
                SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
                FontFamily = FontFamily, FontSize = 13
            };
            window.Resources.MergedDictionaries.Add(Resources);
            RoundedWindowFrame.Attach(window);
            var body = new StackPanel { Margin = new Thickness(24) };
            var title = Label("我是小雨");
            title.Name = "AboutGreetingTitle";
            title.FontSize = 21;
            body.Children.Add(title);
            var greeting = new LocalizedTextBlock { Name = "AboutAuthorGreeting", Text = "你好我是小雨 谢谢你喜欢我的启动器",
                TextWrapping = TextWrapping.Wrap, LineHeight = 20, Margin = new Thickness(0, 8, 0, 18) };
            greeting.SetResourceReference(TextBlock.ForegroundProperty, "PanelInk");
            body.Children.Add(greeting);
            var allowlist = Switch("仅白名单 FFlags", "AboutAllowlistOnly");
            allowlist.IsChecked = flagOptions.AllowlistOnly;
            body.Children.Add(allowlist);
            var flagNote = Hint("应用 FFlags 时使用此设置。");
            flagNote.Margin = new Thickness(0, 6, 0, 12);
            body.Children.Add(flagNote);
            var flagError = Hint("");
            flagError.Name = "AboutAllowlistError";
            flagError.Visibility = Visibility.Collapsed;
            body.Children.Add(flagError);
            allowlist.Click += delegate {
                bool only = allowlist.IsChecked == true;
                // Keep the committed state visible while either confirmation is open.
                allowlist.IsChecked = flagOptions.AllowlistOnly;
                flagError.Visibility = Visibility.Collapsed;
                if (only == flagOptions.AllowlistOnly) return;
                if (!only && (!ConfirmUnlistedFlags(window, false) || !ConfirmUnlistedFlags(window, true))) return;
                try {
                    SaveGeneral(prefs => prefs.Flags.AllowlistOnly = only);
                    flagOptions.AllowlistOnly = only;
                    allowlist.IsChecked = only;
                    RefreshFlagTable();
                    RefreshInstalledFlags(null);
                }
                catch (Exception error) {
                    flagError.Text = "保存失败：" + error.Message;
                    flagError.Visibility = Visibility.Visible;
                }
            };
            var close = Button("关闭", true, "AboutGreetingClose");
            close.HorizontalAlignment = HorizontalAlignment.Right;
            close.IsDefault = true;
            close.Click += delegate { window.Close(); };
            body.Children.Add(close);
            var surface = new Border { CornerRadius = new CornerRadius(RoundedWindowFrame.Radius), BorderThickness = new Thickness(1), Child = body };
            surface.SetResourceReference(Border.BackgroundProperty, "PanelPopup");
            surface.SetResourceReference(Border.BorderBrushProperty, "PanelLine");
            window.Content = surface;
            window.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Escape) { e.Handled = true; window.Close(); }
            };
            window.Loaded += delegate { close.Focus(); };
            return window;
        }

        private bool ConfirmUnlistedFlags(Window owner, bool final)
        {
            string title = final ? "再次确认关闭白名单限制" : "关闭白名单限制？";
            var window = new LocalizedWindow {
                Name = final ? "AllowlistFinalConfirmation" : "AllowlistFirstConfirmation",
                Owner = owner, Title = title, Width = 474, SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, FontFamily = owner.FontFamily, FontSize = 13
            };
            window.Resources.MergedDictionaries.Add(Resources);
            RoundedWindowFrame.Attach(window);
            var redInk = new SolidColorBrush(Color.FromRgb(135, 27, 41));
            var redButton = new SolidColorBrush(Color.FromRgb(155, 27, 46));
            var body = new StackPanel { Margin = new Thickness(24) };
            body.Children.Add(new LocalizedTextBlock {
                Text = title, Foreground = redInk, FontSize = 21, FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10)
            });
            body.Children.Add(new LocalizedTextBlock {
                Name = "AllowlistDisclaimer",
                Text = final
                    ? "免责声明：关闭后，Rain Strap 可将非白名单 FFlags 写入本地配置。你需自行确认所用配置符合 Roblox 规则，并承担由此产生的账号限制、封禁或运行异常等后果。Rain Strap 作者不负责处理 Roblox 的处罚或解封。"
                    : "免责声明：Roblox 可能忽略非白名单 FFlags。使用不符合 Roblox 规则的配置可能导致游戏异常或账号处罚。继续前请确认你了解这些风险。",
                Foreground = redInk, TextWrapping = TextWrapping.Wrap, LineHeight = 21,
                Margin = new Thickness(0, 0, 0, 18)
            });
            var cancel = Button("取消", true, "CancelAllowlistChange");
            cancel.Background = cancel.BorderBrush = redButton;
            cancel.Foreground = Brushes.White;
            cancel.IsDefault = true;
            cancel.Click += delegate { window.DialogResult = false; };
            var confirm = Button(final ? "确认关闭" : "继续确认", true, "ConfirmAllowlistChange");
            confirm.Background = confirm.BorderBrush = new SolidColorBrush(Color.FromRgb(24, 24, 26));
            confirm.Foreground = Brushes.White;
            confirm.Click += delegate { window.DialogResult = true; };
            var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            cancel.Margin = new Thickness(0, 0, 8, 0);
            actions.Children.Add(cancel);
            actions.Children.Add(confirm);
            body.Children.Add(actions);
            var surface = new Border {
                CornerRadius = new CornerRadius(RoundedWindowFrame.Radius),
                Background = new SolidColorBrush(Color.FromRgb(255, 231, 234)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(222, 156, 164)),
                BorderThickness = new Thickness(1), Child = body
            };
            window.Content = surface;
            window.Loaded += delegate { cancel.Focus(); };
            window.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Escape) { e.Handled = true; window.DialogResult = false; }
            };
            return window.ShowDialog() == true;
        }

        private FrameworkElement BuildAboutHeader(Window about, Action greet)
        {
            var header = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition());
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var product = new StackPanel { Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Bottom };
            product.Children.Add(new Image { Source = Icon, Width = 62, Height = 62, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 12) });
            var title = Label("Rain Strap"); title.FontSize = 26; product.Children.Add(title);
            product.Children.Add(Small("版本 " + LauncherUpdate.DisplayVersion + " · by:Qyuki_QAQ", 12));
            header.Children.Add(product);

            var signature = AboutArtwork.Signature(about);
            Grid.SetColumn(signature, 1);
            header.Children.Add(signature);

            var figure = new Image { Name = "AboutAvatarImage", Source = AboutArtwork.EmbeddedAvatar(), Stretch = Stretch.Uniform, IsHitTestVisible = false };
            var avatar = new LocalizedButton { Name = "AboutAvatarButton", Content = figure,
                Width = 105, Height = 136, MinWidth = 0, Cursor = Cursors.Arrow, Template = AboutAvatarTemplate(),
                Margin = new Thickness(7, 0, 0, 0) };
            SetNavigationAccessibleName(avatar, "听小雨打个招呼");
            avatar.Click += delegate { greet(); };
            Grid.SetColumn(avatar, 2);
            header.Children.Add(avatar);
            AboutArtwork.RefreshAvatar(about, figure);
            return header;
        }

        private static ControlTemplate AboutAvatarTemplate()
        {
            var hitTarget = new FrameworkElementFactory(typeof(Border), "AvatarSurface");
            hitTarget.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            hitTarget.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
            hitTarget.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            hitTarget.SetValue(Border.PaddingProperty, new Thickness(3));
            hitTarget.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            var template = new ControlTemplate(typeof(Button)) { VisualTree = hitTarget };
            var focus = new Trigger { Property = IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("PanelAccent"), "AvatarSurface"));
            template.Triggers.Add(focus);
            return template;
        }

        private async Task CheckClientAtStartup()
        {
            if (Program.Verification) return;
            var performance = Task.Run((Action)RobloxPerformance.ApplyInstalled);
            await RunClientOperation(delegate(CancellationToken cancel, IProgress<ClientProgress> progress) {
                return ClientAutoUpdate.EnsureLatestLocked(cancel, (percent, message) => progress.Report(new ClientProgress { Percent = percent, Text = message })).Message;
            }, false);
            await performance;
        }
    }
}
