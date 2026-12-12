using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Shell;

namespace RainStrap
{
    internal sealed partial class RainStrapWindow : LocalizedWindow
    {
        internal const double CompactWidth = 632, CompactHeight = 378, ExpandedWidth = 1120, ExpandedHeight = 840;
        private static readonly Thickness SettingsInset = new Thickness(30);
        private const double CaptionDragHeight = 66;
        private readonly LaunchPanelView compactPanel;
        private readonly Grid settingsPanel;
        private RainGlass settingsRain;
        private Border settingsNavigationDivider;
        private readonly Grid transitionLayer;
        private readonly Grid panelHost;
        private readonly Button minimizeButton;
        private readonly Button closeButton;

        private readonly ComboBox textureInput;
        private readonly ComboBox msaaInput;
        private readonly ComboBox pollingInput;
        private readonly CheckBox dpiInput;
        private readonly CheckBox minimizeInput;
        private readonly ListBox accountList;
        private readonly TextBlock compactStatus;
        private readonly TextBlock pathStatus;
        private readonly TextBlock settingsStatus;
        private readonly TextBlock compatibilityStatus;
        private readonly Button launchButton;
        private readonly Button openSettingsButton;
        private readonly Button backButton;
        private readonly Button saveButton;
        private readonly Button applyButton;
        private readonly ScrollViewer settingsScroll;
        private readonly Grid pages;
        private readonly StackPanel launchPage;
        private readonly StackPanel graphicsPage;
        private readonly StackPanel flagsPage;
        private readonly StackPanel featuresPage;
        private readonly RadioButton flagsNav;
        private readonly RadioButton flagSettingsNav;
        private readonly RadioButton featuresNav;
        private readonly TextBox flagsInput;
        private readonly TextBox flagsPreview;
        private TextBlock flagsPreviewStatus;
        private readonly CheckBox autoRejoinInput;
        private readonly CheckBox screenshotsInput;
        private readonly CheckBox recordingInput;
        private readonly ComboBox appearanceInput;
        private readonly TextBox profileNameInput;
        private readonly TextBlock featureStatus;
        private readonly AutoRejoinController autoRejoinController = new AutoRejoinController();
        private readonly RadioButton launchNav;
        private readonly RadioButton graphicsNav;
        private readonly Grid multiPage;
        private readonly ComboBox multiSpacing;
        private readonly CheckBox multiEnabled;
        private readonly TextBlock multiStatus;
        private readonly TextBlock multiSummary;

        private readonly Button multiLaunch;
        private readonly Button multiCancel;
        private readonly Button accountLogin;
        private Button accountRefresh;
        private Button accountAdd;
        private TextBox accountName;
        private Button accountRemove;
        private readonly MultiInstanceGate multiGate = new MultiInstanceGate();
        private CancellationTokenSource multiCancellation;
        private bool updatingMultiSwitch;
        private readonly DispatcherTimer refreshTimer;
        private LauncherPreferences savedPreferences;
        private bool preferenceReadFailed;
        private bool closing;
        private bool transitioning;
        private bool applying;
        private bool selectingPage;
        private bool closeAnimating;
        private bool allowClose;
        internal bool AnimateOnLoad { get; set; }
        internal bool IsSettingsExpanded { get; private set; }
        internal bool IsTransitioning { get { return transitioning; } }
        internal string TransitionFallbackReason { get; private set; }

        public RainStrapWindow()
        {
            Title = "Rain Strap";
            Width = CompactWidth; Height = CompactHeight; MinWidth = CompactWidth; MinHeight = CompactHeight;
            WindowStyle = WindowStyle.None;
            RoundedWindowFrame.Attach(this, dragFromTopEdge: true);
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = LauncherFonts.SafeFamily(LauncherFonts.DefaultId);
            Language = System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN");
            FontSize = 13; Foreground = Ink(); UseLayoutRounding = true;
            AnimateOnLoad = true;
            PanelTheme.Install(Resources);
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("rainstrap.ico"))
            {
                if (stream != null)
                {
                    var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    Icon = decoder.Frames.OrderByDescending(frame => frame.PixelWidth * frame.PixelHeight).First();
                }
            }

            flagsInput = new LocalizedTextBox { Name = "FastFlagsInput", Height = 240, MaxLength = 1048576, AcceptsReturn = true, AcceptsTab = true, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(13, 12, 13, 12), FontFamily = new FontFamily("Consolas"), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.NoWrap };
            flagsInput.Height = 220;
            flagsPreview = new LocalizedTextBox { Name = "FastFlagsPreview", Height = 220, IsReadOnly = true, AcceptsReturn = true, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(13, 12, 13, 12), FontFamily = new FontFamily("Consolas"), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.NoWrap };
            autoRejoinInput = Switch("断线后自动重新连接当前目标", "AutoRejoinInput");
            screenshotsInput = Switch("阻止 Roblox 截图目录", "DisableRobloxScreenshots");
            recordingInput = Switch("阻止 Roblox 录像目录", "DisableRobloxRecording");
            appearanceInput = Select("AppearanceInput", new string[] { "Rain Strap", "Acrylic", "Mica", "深色" }, new int[] { 0, 1, 2, 3 });
            profileNameInput = new LocalizedTextBox { Name = "FFlagProfileName", Height = 42, Padding = new Thickness(13, 0, 13, 0), VerticalContentAlignment = VerticalAlignment.Center, MinWidth = 140, Text = "默认配置" };
            featureStatus = Small("增强功能尚未应用。", 11); featureStatus.Name = "FeatureStatus";
            textureInput = Select("TextureInput", new string[] { "跟随 Roblox", "0 · 低纹理", "1 · 中低纹理", "2 · 中高纹理", "3 · 高纹理" }, new int[] { -1, 0, 1, 2, 3 });
            msaaInput = Select("MsaaInput", new string[] { "跟随 Roblox", "1x · 较低开销", "2x · 均衡", "4x · 更平滑" }, new int[] { 0, 1, 2, 4 });
            pollingInput = Select("PollingInput", new string[] { "5 秒", "10 秒", "20 秒", "30 秒", "60 秒" }, new int[] { 5, 10, 20, 30, 60 });
            dpiInput = Switch("原生 DPI 渲染", "DpiInput");
            minimizeInput = Switch("开始游戏后最小化", "MinimizeInput");
            compactStatus = Small("准备就绪", 11);
            compactStatus.MaxHeight = 32;
            pathStatus = Small("", 11);
            compatibilityStatus = Small("", 12);
            settingsStatus = Small("偏好保存后用于小面板；画质需要单独应用。", 11);
            settingsStatus.MaxHeight = 42;
            accountList = new ListBox { Name = "AccountList", Background = Brushes.Transparent, BorderThickness = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            ScrollViewer.SetVerticalScrollBarVisibility(accountList, ScrollBarVisibility.Auto);
            ScrollViewer.SetHorizontalScrollBarVisibility(accountList, ScrollBarVisibility.Disabled);
            ScrollViewer.SetCanContentScroll(accountList, false);
            SmoothScroll.Attach(accountList);
            backButton = Button("‹  返回", false, "BackToCompactButton");
            backButton.Height = 34; backButton.Width = 86;
            saveButton = Button("保存偏好", false, "SettingsSaveButton");
            saveButton.MinWidth = 112;
            applyButton = Button("应用画质", true, "ApplyGraphicsButton");
            applyButton.MinWidth = 112;
            applyButton.Visibility = Visibility.Collapsed;
            backButton.Click += delegate { SetSettingsExpanded(false, true); };
            saveButton.Click += delegate { if (modOverlayPage.Visibility == Visibility.Visible) SaveModOverlay(); else SavePreferences(); };
            applyButton.Click += async delegate { await ApplyGraphicsAsync(); };

            multiSpacing = Select("MultiLaunchSpacing", new string[] { "快速（0.35 秒）", "1 秒", "2 秒", "3 秒", "5 秒", "10 秒", "15 秒", "20 秒", "30 秒" }, new int[] { 0, 1, 2, 3, 5, 10, 15, 20, 30 });
            multiEnabled = Switch("启用账号多开", "MultiInstanceEnabled");
            multiStatus = Small("尚未启用 · 请先退出已有 Roblox，再打开开关。", 12); multiStatus.Name = "MultiInstanceStatus";
            multiSummary = Small("", 12); multiSummary.Name = "MultiInstanceSummary";

            multiLaunch = Button("开始分批启动", true, "MultiInstanceLaunch"); multiLaunch.IsEnabled = false;
            multiCancel = Button("取消队列", false, "MultiInstanceCancel"); multiCancel.IsEnabled = false;
            accountLogin = Button("登录选定账号", false, "AccountLoginButton"); accountLogin.IsEnabled = false;
            multiEnabled.Checked += delegate { SetMultiEnabled(true); };
            multiEnabled.Unchecked += delegate { SetMultiEnabled(false); };
            multiLaunch.Click += async delegate { await StartMultiAsync(); };
            accountLogin.Click += async delegate { await StartAccountQueueAsync(true); };
            multiCancel.Click += delegate { if (multiCancellation != null) multiCancellation.Cancel(); };
            multiSpacing.SelectionChanged += delegate { RefreshMultiSummary(); };


            compactPanel = BuildCompactPanel(false);
            launchButton = compactPanel.LaunchButton; openSettingsButton = compactPanel.SettingsButton;
            launchButton.Click += delegate { StartGame(); };
            openSettingsButton.Click += delegate { SetSettingsExpanded(true, true); };
            launchPage = BuildLaunchPage();
            graphicsPage = BuildGraphicsPage();
            flagsPage = BuildFlagsPage();
            featuresPage = BuildFeaturesPage();
            multiPage = BuildMultiPage(); multiPage.Margin = SettingsInset;
            pages = new Grid(); pages.Children.Add(launchPage); pages.Children.Add(graphicsPage); pages.Children.Add(flagsPage); pages.Children.Add(featuresPage);
            settingsScroll = new ScrollViewer { Name = "SettingsScroll", Content = pages, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 8, 0) };
            SmoothScroll.Attach(settingsScroll);
            DropDownScrollGuard.Attach(settingsScroll, this);
            launchNav = Navigation("主页", "home", "launch");
            graphicsNav = Navigation("画质性能", "graphics", "graphics");

            flagsNav = Navigation("FFlag 编辑器", "editor", "flags");
            flagSettingsNav = Navigation("FFlag 设置", "flags", "flagsettings");
            featuresNav = Navigation("连接与隐私", "connection", "features");
            InitializeExtraPages();
            settingsPanel = BuildSettingsPanel(); settingsPanel.Margin = SettingsInset;
            settingsPanel.Visibility = Visibility.Collapsed;
            transitionLayer = new Grid { Name = "TransitionLayer", IsHitTestVisible = false, Visibility = Visibility.Collapsed, ClipToBounds = true };
            panelHost = new Grid { ClipToBounds = true };
            panelHost.Children.Add(compactPanel); panelHost.Children.Add(settingsPanel); panelHost.Children.Add(multiPage); panelHost.Children.Add(transitionLayer);
            var shell = new Grid { Name = "LauncherShell" };
            InitializeBackgroundLayers(shell);
            shell.Children.Add(new Border {
                Name = "ShellSurface",
                Margin = new Thickness(0), CornerRadius = new CornerRadius(24),
                Background = Glass(), BorderBrush = Brushes.White, BorderThickness = new Thickness(1), Child = panelHost
            });
            var windowActions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 23, 23, 0) };
            minimizeButton = WindowAction("\uE921", "最小化", "WindowMinimizeButton");
            closeButton = WindowAction("\uE8BB", "关闭", "WindowCloseButton");
            minimizeButton.Click += delegate { WindowState = WindowState.Minimized; };
            closeButton.Click += delegate { Close(); };
            windowActions.Children.Add(BuildHeaderMode()); windowActions.Children.Add(minimizeButton); windowActions.Children.Add(closeButton); shell.Children.Add(windowActions);
            shell.MouseLeftButtonDown += DragShellCaption;
            Content = shell;
            InitializeMusicOverlay();
            RoundedWindowFrame.SetBackground(this, new LinearGradientBrush(Color.FromRgb(234, 242, 255), Color.FromRgb(244, 240, 252), 35));
            SelectSettingsPage("launch");
            LoadPreferences(); InitializeRobloxAudio(); LoadSharedAccounts(); RefreshStatus();
            refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(savedPreferences.PollSeconds) };
            refreshTimer.Tick += delegate { RefreshStatus(); ObserveRejoin(); };
            refreshTimer.Start();
            StateChanged += delegate {
                if (closing) return;
                if (WindowState == WindowState.Minimized) WindowBoundsMotion.Complete(this);
                UpdateMusicVisibility();
                if (WindowState == WindowState.Minimized && !savedPreferences.AutoRejoin) refreshTimer.Stop();
                else { RefreshStatus(); refreshTimer.Start(); }
            };
            Closed += delegate { DisposeLauncherTray(); ShutdownRobloxAudio(); ShutdownMusic(); closing = true; if (accountAvatars != null) accountAvatars.Cancel(); StopRiShade(); if (launcherUpdateCancellation != null) launcherUpdateCancellation.Cancel(); StopCrashRecovery("启动器已关闭"); if (bestCancellation != null) bestCancellation.Cancel(); if (multiCancellation != null) multiCancellation.Cancel(); multiGate.Dispose(); refreshTimer.Stop(); WindowBoundsMotion.Stop(this); };
            Closing += delegate(object sender, System.ComponentModel.CancelEventArgs eventArgs) {
                if (allowClose) return;
                if (closeAnimating) { eventArgs.Cancel = true; return; }
                if (!ConfirmLauncherClose()) { eventArgs.Cancel = true; return; }
                if (!CanAnimate || hiddenInTray) return;
                WindowBoundsMotion.Complete(this);
                eventArgs.Cancel = true;
                if (closeAnimating) return;
                closeAnimating = true; refreshTimer.Stop(); WindowBoundsMotion.Stop(this);
                StopCrashRecovery("启动器正在关闭"); if (bestCancellation != null) bestCancellation.Cancel();
                if (multiCancellation != null) multiCancellation.Cancel();
                PanelMotion.Stop(shell);
                PanelMotion.Dissolve(shell, 150, 0, 0, 9, 1, 0.985, 0, delegate { allowClose = true; Close(); });
            };
            Loaded += async delegate { ApplyAppearance(); if (CanAnimate) PanelMotion.Reveal(compactPanel, 240, 7, 0.985, null); await Task.WhenAll(CheckClientAtStartup(), CheckLauncherUpdateAsync(false)); };
        }

        private LaunchPanelView BuildCompactPanel(bool preview)
        {
            string prefix = preview ? "Preview" : "";
            var launch = CompactAction("启动 Roblox", true, prefix + "LaunchGameButton",
                "F0 M3,0 L16,3 13,16 0,13 Z M6.5,5.5 L10.5,6.5 9.5,10.5 5.5,9.5 Z", filled: true);
            var settings = CompactAction("设置", false, prefix + "OpenSettingsButton",
                "M6.6,1.4 H9.4 L9.8,3.5 11.3,4.4 13.3,3.7 14.7,6.1 13.1,7.5 V8.5 L14.7,9.9 13.3,12.3 11.3,11.6 9.8,12.5 9.4,14.6 H6.6 L6.2,12.5 4.7,11.6 2.7,12.3 1.3,9.9 2.9,8.5 V7.5 L1.3,6.1 2.7,3.7 4.7,4.4 6.2,3.5 Z M8,6 A2,2 0 1 1 8,10 A2,2 0 1 1 8,6 Z");
            var studio = CompactAction("Studio", false, prefix + "OpenStudioButton",
                "M1.5,2.8 H14.5 V13.2 H1.5 Z M1.5,5.4 H14.5 M6.3,7.5 L4.4,9.3 6.3,11.1 M9.7,7.5 L11.6,9.3 9.7,11.1");
            var donation = CompactAction("捐赠", false, prefix + "CompactDonation",
                "M8,14 C7.3,13.4 1.4,9.4 1.4,5.7 C1.4,2.5 5.6,1.2 8,4.1 C10.4,1.2 14.6,2.5 14.6,5.7 C14.6,9.4 8.7,13.4 8,14 Z",
                filled: true, iconSize: 13, chevron: false);
            var panel = new LaunchPanelView(Icon, launch, studio, settings, donation,
                preview ? Small("本地客户端已就绪", 11) : compactStatus, preview);
            if (preview) {
                foreach (var action in new[] { launch, studio, settings, donation }) { action.Focusable = false; action.IsTabStop = false; }
                var chrome = new LocalizedTextBlock { Text = "中文   ﹀     −     ×", FontSize = 12, HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 25, 27, 0) };
                chrome.SetResourceReference(TextBlock.ForegroundProperty, "PanelMuted");
                panel.Children.Add(chrome); Grid.SetColumn(chrome, 1);
            }
            else {
                panel.BrandRegion.MouseLeftButtonDown += DragHeader;
                studio.Click += delegate { OpenStudio(); };
                donation.Tag = AfdianUrl; donation.ToolTip = AfdianUrl;
                donation.Click += delegate { OpenAfdian(compactStatus); };
            }
            return panel;
        }

        private Button CompactAction(string text, bool primary, string name, string geometry, bool filled = false, double iconSize = 16, bool chevron = true)
        {
            var button = Button("", primary, name);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Padding = new Thickness(13, 0, 13, 0);
            var icon = new System.Windows.Shapes.Path {
                Data = Geometry.Parse(geometry), Width = iconSize, Height = iconSize,
                Margin = new Thickness(0, 0, 7, 0), Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center,
                StrokeThickness = 1.35, StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
            };
            icon.SetBinding(filled ? System.Windows.Shapes.Shape.FillProperty : System.Windows.Shapes.Shape.StrokeProperty,
                new Binding("Foreground") { Source = button });
            var label = new LocalizedTextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };
            var row = new DockPanel { IsHitTestVisible = false };
            DockPanel.SetDock(icon, Dock.Left); row.Children.Add(icon);
            if (chevron) {
                var arrow = new System.Windows.Shapes.Path { Data = Geometry.Parse("M2,1 L7,6 2,11"), Width = 6, Height = 11,
                    StrokeThickness = 1.2, Margin = new Thickness(12, 0, 0, 0), Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center };
                arrow.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new Binding("Foreground") { Source = button });
                DockPanel.SetDock(arrow, Dock.Right); row.Children.Add(arrow);
            }
            row.Children.Add(label);
            button.Content = row;
            button.SetBinding(AutomationProperties.NameProperty, new Binding("Text") { Source = label });
            return button;
        }

        private void OpenStudio()
        {
            if (Program.Verification || closing || closeAnimating || applying) return;
            try {
                NativeLauncher.OpenStudio();
                compactStatus.Text = "已请求打开 Roblox Studio。";
            }
            catch (Exception error) { compactStatus.Text = "打开 Studio 失败：" + error.Message; }
            compactStatus.ToolTip = compactStatus.Text;
        }

        private Grid BuildSettingsPanel()
        {
            const double navigationWidth = 170, navigationGap = 22;
            var root = new Grid { Name = "SettingsPanel" };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());
            settingsRain = new RainGlass(SettingsInset.Left + navigationWidth + navigationGap / 2) {
                Name = "SettingsRainGlass", Visibility = Visibility.Collapsed, Opacity = .74,
                Margin = new Thickness(-SettingsInset.Left, -SettingsInset.Top, 0, -SettingsInset.Bottom)
            };
            root.Children.Add(settingsRain); Grid.SetRowSpan(settingsRain, 2);
            var header = new Grid { Margin = new Thickness(0, 0, 0, 18) };
            header.ColumnDefinitions.Add(new ColumnDefinition()); header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var brand = new StackPanel { Name = "SettingsDragRegion", Orientation = Orientation.Horizontal, Background = Brushes.Transparent };
            brand.MouseLeftButtonDown += DragHeader;
            brand.Children.Add(new Image { Source = Icon, Width = 38, Height = 38, Margin = new Thickness(0, 0, 12, 0) });
            brand.Children.Add(new LocalizedTextBlock { Text = "Rain Strap", FontSize = 21, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            header.Children.Add(brand);
            root.Children.Add(header);
            var body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(navigationWidth) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(navigationGap) });
            body.ColumnDefinitions.Add(new ColumnDefinition());
            body.RowDefinitions.Add(new RowDefinition());
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var sidebar = BuildSettingsNavigation();
            body.Children.Add(sidebar); Grid.SetRowSpan(sidebar, 2);
            settingsNavigationDivider = new Border { Name = "SettingsNavigationDivider", Width = 1, HorizontalAlignment = HorizontalAlignment.Center, Opacity = .65 };
            settingsNavigationDivider.SetResourceReference(Border.BackgroundProperty, "PanelLine");
            body.Children.Add(settingsNavigationDivider); Grid.SetColumn(settingsNavigationDivider, 1); Grid.SetRowSpan(settingsNavigationDivider, 2);
            var pageArea = new Grid();
            pageArea.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            pageArea.RowDefinitions.Add(new RowDefinition());
            pageArea.Children.Add(BuildPinnedSettingsHeaders());
            pageArea.Children.Add(settingsScroll); Grid.SetRow(settingsScroll, 1);
            body.Children.Add(pageArea); Grid.SetColumn(pageArea, 2);
            root.Children.Add(body); Grid.SetRow(body, 1);
            var footer = new Grid { Margin = new Thickness(0, 14, 8, 0) };
            footer.ColumnDefinitions.Add(new ColumnDefinition()); footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            settingsStatus.VerticalAlignment = VerticalAlignment.Center; settingsStatus.Margin = new Thickness(0, 0, 16, 0);
            footer.Children.Add(settingsStatus);
            var actions = new StackPanel { Orientation = Orientation.Horizontal }; saveButton.Margin = new Thickness(0, 0, 10, 0);
            actions.Children.Add(saveButton); actions.Children.Add(applyButton); actions.Children.Add(modApplyActions); footer.Children.Add(actions); Grid.SetColumn(actions, 1);
            body.Children.Add(footer); Grid.SetColumn(footer, 2); Grid.SetRow(footer, 1); return root;
        }

        private StackPanel BuildLaunchPage()
        {
            var root = Page("LaunchSettingsPage", "主页", "管理分辨率、浏览器、关联软件与 Roblox 音量。");
            var heading = (FrameworkElement)root.Children[0]; root.Children.RemoveAt(0);
            var titleRow = new Grid(); titleRow.ColumnDefinitions.Add(new ColumnDefinition()); titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var closeAll = Button("关闭所有 Roblox 窗口", false, "CloseAllRobloxButton"); closeAll.Height = 36; closeAll.FontSize = 11; closeAll.Padding = new Thickness(12, 0, 12, 0);
            closeAll.Click += async delegate {
                if (applying || multiCancellation != null) { SetSettingsStatus("请先等待应用完成或取消账号队列。"); return; }
                if (AppMessage.Show(this, "将退出当前 Windows 会话中所有 Roblox 游戏，未保存的游戏进度可能丢失。是否继续？", "关闭 Roblox", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                closeAll.IsEnabled = false;
                StopCrashRecovery("已停止崩溃守护，正在主动关闭游戏。");
                autoRejoinInput.IsChecked = false; savedPreferences.AutoRejoin = false; autoRejoinController.Reset();
                try { SetSettingsStatus(await RobloxWindowCloser.CloseAllAsync()); RefreshStatus(); RefreshMultiSummary(); }
                catch (Exception exception) { SetSettingsStatus("关闭失败：" + exception.Message); }
                finally { closeAll.IsEnabled = true; }
            };
            titleRow.Children.Add(heading); titleRow.Children.Add(closeAll); Grid.SetColumn(closeAll, 1); root.Children.Insert(0, titleRow);
            AddSettingsSection(root, "分辨率", BuildResolutionSection());
            AddSettingsSection(root, "浏览器选择", BuildBrowserSettings());
            AddSettingsSection(root, "关联软件启动", BuildAssociatedAppsSection());
            AddSettingsSection(root, "Roblox 音量", BuildRobloxAudioSection());

            return root;
        }

        private StackPanel BuildGraphicsPage()
        {
            var root = Page("GraphicsSettingsPage", "画质与性能", "在画面细节和图形开销之间，找到舒服的平衡。");
            var presets = new Grid { Margin = new Thickness(0, 2, 0, 16) };
            string[] names = { "节能", "均衡", "清晰" }; int[] textures = { 0, 1, 3 }; int[] samples = { 1, 2, 4 };
            for (int index = 0; index < 3; index++)
            {
                presets.ColumnDefinitions.Add(new ColumnDefinition());
                int selected = index; var button = Button(names[index], false, "Preset" + index);
                button.Margin = new Thickness(index == 0 ? 0 : 5, 0, index == 2 ? 0 : 5, 0);
                button.Click += delegate {
                    SelectValue(textureInput, textures[selected]); SelectValue(msaaInput, samples[selected]);
                    SetSettingsStatus("已选择“" + names[selected] + "”，点击应用画质后生效。");
                };
                presets.Children.Add(button); Grid.SetColumn(button, index);
            }
            var quality = new StackPanel(); quality.Children.Add(SettingRow("纹理质量", "较低档位可减轻纹理负载", textureInput));
            quality.Children.Insert(0, presets);
            quality.Children.Add(new Border { Height = 1, Background = Line(), Margin = new Thickness(0, 15, 0, 15) });
            quality.Children.Add(SettingRow("抗锯齿", "MSAA · 平滑边缘", msaaInput));
            var presetCard = Card(quality); presetCard.Name = "GraphicsPresetSection";
            AddSettingsSection(root, "画质预设", presetCard);
            AddSettingsSection(root, "内存优化", BuildMemorySection());
            var dpi = new StackPanel(); dpi.Children.Add(dpiInput); dpi.Children.Add(Hint("更清晰，也可能增加 GPU 负载。"));
            AddSettingsSection(root, "DPI 缩放", Card(dpi));
            AddSettingsSection(root, "帧率上限", BuildFramerateSection());
            var reset = Button("恢复这些选项的默认值", false, "ResetGraphicsButton"); reset.HorizontalAlignment = HorizontalAlignment.Left;
            reset.Click += delegate { SelectValue(textureInput, -1); SelectValue(msaaInput, 0); dpiInput.IsChecked = false; SetSettingsStatus("已选回默认，点击应用后移除这些画质覆盖。"); };
            root.Children.Add(reset); root.Children.Add(Hint("应用前请关闭 Roblox。原配置会保留备份；更新后可重新应用。")); return root;
        }

        private StackPanel BuildFlagsPage()
        {
            return BuildFlagWorkspace();
        }

        private StackPanel BuildLegacyFlagsEditor()
        {
            var root = Page("FastFlagsJsonPage", "FFlags", "左侧编写，右侧查看当前客户端已写入的配置。");
            var sections = new Grid { Name = "FastFlagsSections" };
            sections.ColumnDefinitions.Add(new ColumnDefinition()); sections.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) }); sections.ColumnDefinitions.Add(new ColumnDefinition());
            var editor = new StackPanel(); editor.Children.Add(Label("添加区")); editor.Children.Add(flagsInput);
            editor.Children.Add(Hint("编写或导入自定义 JSON，点击下方应用后写入。"));
            var actions = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Rows = 2, Margin = new Thickness(-4, 10, -4, 0), Name = "FastFlagsEditorActions" };
            var validate = Button("校验", false, "ValidateFastFlagsButton");
            validate.Click += delegate { try { SetSettingsStatus("JSON 有效，共 " + FastFlagStore.Parse(flagsInput.Text).Count + " 项。官方可能忽略未列入白名单的标志。"); } catch (Exception exception) { SetSettingsStatus(exception.Message); } };
            var import = Button("导入 JSON", false, "ImportFastFlagsButton"); import.Margin = new Thickness(8, 0, 0, 8);
            import.Click += delegate { var dialog = new Microsoft.Win32.OpenFileDialog { Filter = L10n.T("JSON 文件|*.json"), CheckFileExists = true }; if (dialog.ShowDialog(this) != true) return; try { if (new FileInfo(dialog.FileName).Length > 1048576) throw new InvalidDataException("文件不得超过 1 MB。"); string value = File.ReadAllText(dialog.FileName, System.Text.Encoding.UTF8); FastFlagStore.ValidateJson(value); flagsInput.Text = value; SetSettingsStatus("已导入编辑区，点击应用后生效。"); } catch (Exception exception) { SetSettingsStatus("导入失败：" + exception.Message); } };
            var export = Button("导出 JSON", false, "ExportFastFlagsButton"); export.Margin = new Thickness(8, 0, 0, 8);
            export.Click += delegate { try { FastFlagStore.ValidateJson(flagsInput.Text); var dialog = new Microsoft.Win32.SaveFileDialog { Filter = L10n.T("JSON 文件|*.json"), FileName = "RainStrap-FFlags.json" }; if (dialog.ShowDialog(this) == true) { File.WriteAllText(dialog.FileName, flagsInput.Text, new System.Text.UTF8Encoding(false)); SetSettingsStatus("FFlags 已导出。"); } } catch (Exception exception) { SetSettingsStatus("导出失败：" + exception.Message); } };
            var clear = Button("清空自定义项", false, "ClearFastFlagsButton"); clear.Margin = new Thickness(8, 0, 0, 8);
            clear.Click += delegate { flagsInput.Text = "{}"; SetSettingsStatus("编辑区已清空，点击应用后撤销 Rain Strap 管理的自定义项。"); };
            foreach (Button action in new Button[] { validate, import, export, clear }) { action.Margin = new Thickness(4, 0, 4, 8); action.Height = 36; action.Padding = new Thickness(6, 0, 6, 0); action.FontSize = 12; action.VerticalAlignment = VerticalAlignment.Top; actions.Children.Add(action); }
            editor.Children.Add(actions);
            var editorCard = Card(editor); editorCard.Name = "FastFlagsEditorSection"; sections.Children.Add(editorCard);
            var installed = new StackPanel(); installed.Children.Add(Label("已装配区")); installed.Children.Add(flagsPreview);
            flagsPreviewStatus = Hint("尚未读取客户端配置。"); flagsPreviewStatus.Name = "FastFlagsPreviewStatus"; installed.Children.Add(flagsPreviewStatus);
            var refresh = Button("刷新已装配", false, "RefreshFastFlagsButton"); refresh.Height = 36; refresh.Margin = new Thickness(0, 10, 0, 8); refresh.Click += delegate { RefreshInstalledFlags(null); }; installed.Children.Add(refresh);
            installed.Children.Add(Hint("只读预览，可选中文字复制。编写和校验不会更改这里。"));
            var installedCard = Card(installed); installedCard.Name = "FastFlagsInstalledSection"; sections.Children.Add(installedCard); Grid.SetColumn(installedCard, 2); root.Children.Add(sections);
            root.Children.Add(Hint("支持字符串、数字、布尔值。先关闭 Roblox 再应用；网页启动同一客户端版本也读取此配置，更新版本后需重新应用。"));
            root.Children.Add(Hint("预览显示磁盘配置，不代表游戏已读取或采纳。FFlags 受官方白名单限制；纹理、抗锯齿和 DPI 与画质性能页面同步。"));
            root.Children.Add(BuildFlagProfiles());
            return root;
        }

        internal void RefreshInstalledFlags(string playerPath)
        {
            try {
                int target = flagTarget == null ? 0 : SelectedValue(flagTarget, 0);
                InstalledFlagsSnapshot snapshot = GraphicsSettings.ReadInstalledFlags(
                    playerPath ?? (target == 1 ? NativeClientDiscovery.FindStudio() : RobloxLocator.FindLatestPlayer()), flagOptions.AllowlistOnly);
                flagsPreview.Text = snapshot.Json;
                flagsPreviewStatus.Text = (target == 1 ? "Studio · " : target == 2 ? "Player 预览（应用目标含 Studio）· " : "Player · ") + snapshot.Status;
                flagsPreviewStatus.ToolTip = snapshot.Path;
                flagsPreview.ToolTip = snapshot.Path;
            }
            catch (Exception exception) { flagsPreview.Text = ""; flagsPreviewStatus.Text = "读取失败：" + exception.Message; flagsPreviewStatus.ToolTip = exception.Message; flagsPreview.ToolTip = null; }
        }

        internal void SelectSettingsPage(string key)
        {
            if (selectingPage || transitioning || closeAnimating) return;
            if (key == "multi") { OpenMultiPage(); return; }
            if (key != "launch" && key != "graphics" && key != "flags" && key != "flagsettings" && key != "features" && key != "mods" && key != "modoverlay" && key != "appearance" && key != "general" && key != "help" && key != "extensions") return;
            ReturnFromMemoryPage(); ReturnFromMusicPage(); ReturnFromMultiPage();
            DropDownScrollGuard.Close(settingsScroll);
            selectingPage = true;
            launchPage.Visibility = key == "launch" ? Visibility.Visible : Visibility.Collapsed;
            graphicsPage.Visibility = key == "graphics" ? Visibility.Visible : Visibility.Collapsed;
            bool flagPage = key == "flags" || key == "flagsettings";
            flagsPage.Visibility = flagPage ? Visibility.Visible : Visibility.Collapsed;
            flagsNav.IsChecked = key == "flags";
            flagSettingsNav.IsChecked = key == "flagsettings";
            if (flagPage) SelectFlagTab(key == "flags" ? "Editor" : lastFlagSettingsTab);
            featuresPage.Visibility = key == "features" ? Visibility.Visible : Visibility.Collapsed; featuresNav.IsChecked = key == "features";
            modsPage.Visibility = key == "mods" ? Visibility.Visible : Visibility.Collapsed; modsNav.IsChecked = key == "mods" || key == "modoverlay";
            modOverlayPage.Visibility = key == "modoverlay" ? Visibility.Visible : Visibility.Collapsed;
            if (key == "modoverlay") RefreshModOverlayStatus();
            modApplyActions.Visibility = modsPage.Visibility;
            saveButton.Visibility = key == "mods" ? Visibility.Collapsed : Visibility.Visible;
            appearancePage.Visibility = key == "appearance" ? Visibility.Visible : Visibility.Collapsed; appearanceNav.IsChecked = key == "appearance";
            generalPage.Visibility = key == "general" ? Visibility.Visible : Visibility.Collapsed; generalNav.IsChecked = key == "general";
            helpPage.Visibility = key == "help" ? Visibility.Visible : Visibility.Collapsed; helpNav.IsChecked = key == "help";
            if (flagPage) RefreshInstalledFlags(null);
            extensionsPage.Visibility = key == "extensions" ? Visibility.Visible : Visibility.Collapsed; extensionsNav.IsChecked = key == "extensions";
            if (key == "extensions") RefreshRiShadeControls();
            launchNav.IsChecked = key == "launch"; graphicsNav.IsChecked = key == "graphics";
            applyButton.Visibility = key == "graphics" || (flagPage && (currentFlagTab == "Roblox" || currentFlagTab == "Editor")) ? Visibility.Visible : Visibility.Collapsed;
            applyButton.Content = flagPage ? "应用 FFlags" : "应用画质";
            SmoothScroll.Stop(settingsScroll);
            settingsScroll.ScrollToHome(); selectingPage = false;
            if (IsSettingsExpanded && CanAnimate) PanelMotion.Reveal(pages, 230, 7, 0.992, null);
        }

        internal void SetSettingsExpanded(bool expanded, bool animate)
        {
            if (closing || closeAnimating || applying || transitioning || expanded == IsSettingsExpanded) return;
            ReturnFromMemoryPage(); ReturnFromMusicPage(); ReturnFromMultiPage();
            DropDownScrollGuard.Close(settingsScroll);
            transitioning = true;
            PrepareHeaderMode(expanded);
            if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal;
            FrameworkElement oldPanel = IsSettingsExpanded ? settingsPanel : compactPanel;
            FrameworkElement nextPanel = expanded ? settingsPanel : compactPanel;
            Rect targetBounds = WindowBoundsMotion.CenteredTarget(this, expanded ? ExpandedWidth : CompactWidth, expanded ? ExpandedHeight : CompactHeight,
                expanded ? 880 : CompactWidth, expanded ? 620 : CompactHeight);
            double targetWidth = targetBounds.Width, targetHeight = targetBounds.Height;
            double targetLeft = targetBounds.Left;
            double targetTop = targetBounds.Top;
            MinWidth = CompactWidth; MinHeight = CompactHeight;
            bool play = animate && CanAnimate;
            TransitionFallbackReason = null;
            PanelMotion.Stop(oldPanel); PanelMotion.Stop(nextPanel); PanelMotion.Stop(pages);
            Action finish = delegate {
                if (closing || closeAnimating) return;
                WindowBoundsMotion.Stop(this);
                if (Math.Abs(Width - targetWidth) > .5) Width = targetWidth;
                if (Math.Abs(Height - targetHeight) > .5) Height = targetHeight;
                if (Math.Abs(Left - targetLeft) > .5) Left = targetLeft;
                if (Math.Abs(Top - targetTop) > .5) Top = targetTop;
                oldPanel.BeginAnimation(OpacityProperty, null); oldPanel.Opacity = 1; oldPanel.Effect = null; oldPanel.Visibility = Visibility.Collapsed;
                nextPanel.Visibility = Visibility.Visible; nextPanel.Opacity = 1;
                foreach (FrameworkElement snapshot in transitionLayer.Children) PanelMotion.Stop(snapshot);
                transitionLayer.Children.Clear(); transitionLayer.Visibility = Visibility.Collapsed;
                SettleHeaderMode(expanded);
                IsSettingsExpanded = expanded; ResizeMode = expanded ? ResizeMode.CanResize : ResizeMode.NoResize;
                MinWidth = expanded ? 880 : CompactWidth; MinHeight = expanded ? 620 : CompactHeight;
                panelHost.IsHitTestVisible = true;
                transitioning = false;
            };
            if (!play) { finish(); return; }
            Image outgoing = null;
            Image incoming = null;
            PanelReveal reveal = null;
            var initialBounds = new Rect(Left, Top, ActualWidth, ActualHeight);
            try {
                Size previousViewport = panelHost.RenderSize;
                var nextViewport = new Size(
                    Math.Max(1, previousViewport.Width + targetWidth - initialBounds.Width),
                    Math.Max(1, previousViewport.Height + targetHeight - initialBounds.Height));
                outgoing = PanelMotion.Snapshot(oldPanel, previousViewport);
                nextPanel.Visibility = Visibility.Visible;
                nextPanel.Measure(nextViewport);
                nextPanel.Arrange(new Rect(new Point(), nextViewport));
                incoming = PanelMotion.Snapshot(nextPanel, nextViewport);
                if (expanded) reveal = new PanelReveal(incoming);
            }
            catch (Exception exception) { TransitionFallbackReason = exception.ToString(); finish(); return; }
            outgoing.Name = "OutgoingSnapshot"; incoming.Name = "IncomingSnapshot";
            FrameworkElement incomingLayer = reveal == null ? (FrameworkElement)incoming : reveal;
            if (!expanded) incoming.Opacity = 0;
            var snapshotCanvas = new Canvas();
            snapshotCanvas.Children.Add(outgoing); snapshotCanvas.Children.Add(incomingLayer);
            var outgoingOffset = new TranslateTransform();
            var incomingOffset = new TranslateTransform();
            Matrix deviceScale = Matrix.Identity;
            var presentation = PresentationSource.FromVisual(panelHost);
            if (presentation != null && presentation.CompositionTarget != null)
                deviceScale = presentation.CompositionTarget.TransformToDevice;
            outgoing.RenderTransform = outgoingOffset;
            incoming.RenderTransform = incomingOffset;
            transitionLayer.Children.Add(snapshotCanvas);
            transitionLayer.Visibility = Visibility.Visible;
            oldPanel.Visibility = Visibility.Collapsed; nextPanel.Visibility = Visibility.Collapsed;
            panelHost.IsHitTestVisible = false;
            try {
                WindowBoundsMotion.Animate(this, initialBounds, targetBounds, expanded ? 420 : 390, delegate(double progress, Rect frame) {
                    UpdateHeaderModeTransition(expanded, progress);
                    if (expanded) {
                        outgoing.Opacity = 1 - HeaderEase((progress - .03) / .30);
                        outgoingOffset.X = (frame.Width - initialBounds.Width) * .5;
                        outgoingOffset.Y = (frame.Height - initialBounds.Height) * .5;
                        reveal.SetProgress(HeaderEase((progress - .18) / .77));
                    }
                    else {
                        outgoing.Opacity = 1 - HeaderEase((progress - .08) / .35);
                        incoming.Opacity = HeaderEase((progress - .41) / .40);
                        if (outgoing.Opacity > 0) {
                            outgoingOffset.X = CenteredPixelOffset(frame.Width, initialBounds.Width, deviceScale.M11);
                            outgoingOffset.Y = CenteredPixelOffset(frame.Height, initialBounds.Height, deviceScale.M22);
                        }
                        incomingOffset.X = CenteredPixelOffset(frame.Width, targetWidth, deviceScale.M11);
                        incomingOffset.Y = CenteredPixelOffset(frame.Height, targetHeight, deviceScale.M22);
                    }
                }, finish);
            }
            catch (Exception exception) { TransitionFallbackReason = exception.ToString(); finish(); }
        }

        private static double CenteredPixelOffset(double viewport, double snapshot, double scale)
        {
            return Math.Round((viewport - snapshot) * scale * .5) / scale;
        }

        private bool CanAnimate { get { return AnimateOnLoad && SystemParameters.ClientAreaAnimation; } }
        private void DragShellCaption(object sender, MouseButtonEventArgs args)
        {
            if (args.GetPosition((IInputElement)sender).Y > CaptionDragHeight) return;
            for (var node = args.OriginalSource as DependencyObject; node != null && node != sender; ) {
                if (node is System.Windows.Controls.Primitives.ButtonBase || node is ComboBox || node is TextBox) return;
                node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
            }
            DragHeader(sender, args);
        }
        private void DragHeader(object sender, MouseButtonEventArgs eventArgs)
        {
            if (transitioning || closing || closeAnimating || eventArgs.ChangedButton != MouseButton.Left) return;
            if (eventArgs.ClickCount == 2 && IsSettingsExpanded) {
                WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            }
            else if (eventArgs.ButtonState == MouseButtonState.Pressed) {
                try { DragMove(); } catch (InvalidOperationException) { }
            }
            eventArgs.Handled = true;
        }
        private Button WindowAction(string glyph, string title, string name)
        {
            var button = new LocalizedButton {
                Name = name, Content = new LocalizedTextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 10 },
                Width = 28, Height = 28, MinHeight = 28, MinWidth = 28, Padding = new Thickness(0),
                Margin = new Thickness(3, 0, 0, 0), ToolTip = title, Style = (Style)Resources["QuietButton"],
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), Opacity = 0.7
            };
            System.Windows.Automation.AutomationProperties.SetName(button, title);
            WindowChrome.SetIsHitTestVisibleInChrome(button, true);
            return button;
        }

        private void LoadPreferences()
        {
            try { savedPreferences = PreferencesStore.Load(); }
            catch (Exception exception) { savedPreferences = new LauncherPreferences(); preferenceReadFailed = true; SetSettingsStatus("偏好读取失败，原文件未修改：" + exception.Message); }

            LoadBrowserChoices(); LoadAssociatedApps();
            SelectValue(textureInput, savedPreferences.TextureQuality); SelectValue(msaaInput, savedPreferences.MsaaSamples);
            SelectValue(pollingInput, savedPreferences.PollSeconds);
            SelectValue(multiSpacing, savedPreferences.MultiLaunchSpacingSeconds);
            multiPrivateServer.Text = savedPreferences.MultiPrivateServerLink;
            dpiInput.IsChecked = savedPreferences.DisableDpiScaling; minimizeInput.IsChecked = savedPreferences.MinimizeOnLaunch;
            flagsInput.Text = savedPreferences.FastFlagsJson ?? "{}";
            LoadFlagWorkspace(savedPreferences.Flags);
            LoadFeaturePreferences();
            LoadRecoveryPreferences(savedPreferences);
            LoadResolutionPreference(savedPreferences);
            LoadModOverlayOptions(savedPreferences.ModOverlay);
            if (!Program.Verification) gameHud.Configure(savedPreferences.ModOverlay);
            LoadRobloxVolume(savedPreferences.RobloxVolumePercent);
            LoadGeneralChoices();
        }
        private LauncherPreferences ReadPreferences()
        {
            FlushFlagDraft();
            var preferences = new LauncherPreferences { GameInput = savedPreferences.GameInput, TextureQuality = SelectedValue(textureInput, -1), MsaaSamples = SelectedValue(msaaInput, 0), DisableDpiScaling = dpiInput.IsChecked == true, MinimizeOnLaunch = minimizeInput.IsChecked == true, PollSeconds = SelectedValue(pollingInput, 10), MultiLaunchSpacingSeconds = SelectedValue(multiSpacing, 0), MultiPrivateServerLink = multiPrivateServer.Text.Trim(), FastFlagsJson = flagsInput.Text };
            preferences.AssociatedAppPaths = savedPreferences.AssociatedAppPaths;
            preferences.FavoriteExperiences = savedPreferences.FavoriteExperiences;
            preferences.PublicServerRegion = savedPreferences.PublicServerRegion;
            preferences.Flags = ReadFlagWorkspace();
            preferences.UiLanguage = savedPreferences.UiLanguage; preferences.CloseAction = savedPreferences.CloseAction;
            preferences.BrowserChoice = savedPreferences.BrowserChoice;
            preferences.RobloxVolumePercent = robloxVolumeChoice;
            ReadResolutionPreference(preferences);
            preferences.ModOverlay = savedPreferences.ModOverlay;
            ReadFeaturePreferences(preferences); preferences.Recovery = ReadRecoveryPreferences(); preferences.PreferLowPing = savedPreferences.PreferLowPing; return preferences;
        }
        private void SavePreferencesCore()
        {
            if (modApplying) throw new InvalidOperationException("请等待资源处理完成。");
            if (preferenceReadFailed) throw new InvalidOperationException("偏好文件无法读取，请先修复或移走原文件。");
            LauncherPreferences preferences = ReadPreferences();
            string normalized;
            if (preferences.PreferLowPing && !String.IsNullOrWhiteSpace(preferences.GameInput) && !GameAddress.TryNativeLink(preferences.GameInput, out normalized))
                throw new ArgumentException("游戏地址无效，请填写数字 ID、普通官方游戏链接或 Roblox 深层链接。");
            PreferencesStore.Save(preferences); savedPreferences = preferences;
            ApplyAppearance();
            refreshTimer.Interval = TimeSpan.FromSeconds(preferences.PollSeconds); RefreshStatus(); RefreshMultiSummary();
        }
        private void SavePreferences()
        {
            try { SavePreferencesCore(); SetSettingsStatus("偏好已保存，回到小面板即可开始。"); }
            catch (Exception exception) { SetSettingsStatus("保存失败：" + exception.Message); }
        }
        private async Task ApplyGraphicsAsync()
        {
            if (applying || closing || closeAnimating || multiCancellation != null) return;
            applying = true; SetBusy(true);
            try {
                SavePreferencesCore(); SetSettingsStatus("正在应用，受保护的目录可能需要管理员授权。");
                string result = await GraphicsApplyService.ApplyAsync(ReadPreferences());
                if (!closing) { SetSettingsStatus(result); RefreshInstalledFlags(null); }
            }
            catch (Exception exception) { if (!closing) SetSettingsStatus("未应用：" + exception.Message); }
            finally { applying = false; if (!closing) SetBusy(false); }
        }
        private void SetBusy(bool busy)
        {
            modApplyActions.IsEnabled = !busy;
            applyButton.IsEnabled = !busy; saveButton.IsEnabled = !busy; backButton.IsEnabled = !busy;
            launchButton.IsEnabled = !busy; openSettingsButton.IsEnabled = !busy; pages.IsEnabled = !busy; multiPage.IsEnabled = !busy;
        }

        private void SetMultiEnabled(bool enabled)
        {
            if (updatingMultiSwitch || closing || closeAnimating) return;
            if (enabled)
            {
                if (multiGate.Start())
                {
                    multiStatus.Text = "多开服务已启用 · 可以开始分批启动。";
                    multiLaunch.IsEnabled = multiCancellation == null && SelectedAccounts().Length > 0;
                    RefreshMultiSummary();
                    return;
                }
                updatingMultiSwitch = true; multiEnabled.IsChecked = false; updatingMultiSwitch = false;
                multiStatus.Text = multiGate.LastError;
                multiLaunch.IsEnabled = false;
                return;
            }
            if (multiCancellation != null) multiCancellation.Cancel();
            if (RecoveryActive) StopCrashRecovery("多开服务已关闭，崩溃守护同步停止。");
            multiGate.Stop();
            multiLaunch.IsEnabled = false;
            multiCancel.IsEnabled = false;
            multiStatus.Text = "多开服务已关闭。已打开的 Roblox 不会被关闭。";
        }

        private async Task StartMultiAsync()
        {
            await StartAccountQueueAsync(false);
        }

        private async Task StartAccountQueueAsync(bool login)
        {
            if (RecoveryActive || recoveryPreparing || recoveryBusy) { multiStatus.Text = "崩溃守护正在自动管理账号启动，请先停止守护再使用手动队列。"; return; }
            if ((!login && !multiGate.IsActive) || multiCancellation != null || closing || closeAnimating || applying) return;
            PrivateServerTarget privateTarget = null;
            int spacing = SelectedValue(multiSpacing, 0);
            AccountProfile[] accounts = SelectedAccounts();
            if (accounts.Length == 0) { multiStatus.Text = "请先勾选要开启的账号。"; return; }
            try {
                if (!login && !String.IsNullOrWhiteSpace(multiPrivateServer.Text)) privateTarget = PrivateServerTarget.Parse(multiPrivateServer.Text);
            }
            catch (Exception exception) { multiStatus.Text = "无法启动：" + exception.Message; return; }
            multiCancellation = new CancellationTokenSource();
            launchButton.IsEnabled = false; applyButton.IsEnabled = false;
            accountList.IsEnabled = false; accountAdd.IsEnabled = false; accountRefresh.IsEnabled = false; accountRemove.IsEnabled = false;
            accountLogin.IsEnabled = false; multiSpacing.IsEnabled = false; multiPrivateServer.IsEnabled = false;
            multiLaunch.IsEnabled = false; multiCancel.IsEnabled = true;
            SetRecoveryControls(RecoveryActive);
            multiStatus.Text = "正在准备多开队列…";
            try
            {
                Action<string> report = text => { if (!closing) multiStatus.Text = text; };
                string result = privateTarget == null
                    ? await MultiInstanceLauncher.LaunchAsync(login ? "https://www.roblox.com/login" : "", accounts, spacing, report, multiCancellation.Token)
                    : await MultiInstanceLauncher.LaunchPrivateAsync(privateTarget, accounts, spacing, report, multiCancellation.Token);
                if (!closing) multiStatus.Text = result;
            }
            catch (OperationCanceledException) { if (!closing) multiStatus.Text = "已取消剩余账号队列，已打开的页面和游戏保持运行。"; }
            catch (Exception exception) { if (!closing) multiStatus.Text = "账号页面开启失败：" + exception.Message; }
            finally
            {
                if (multiCancellation != null) { multiCancellation.Dispose(); multiCancellation = null; }
                if (!closing) {
                    accountList.IsEnabled = true; accountAdd.IsEnabled = true; accountRefresh.IsEnabled = true; multiSpacing.IsEnabled = true; multiPrivateServer.IsEnabled = true;
                    multiCancel.IsEnabled = false; launchButton.IsEnabled = true; applyButton.IsEnabled = true;
                    UpdateMultiLaunchState(); RefreshMultiSummary(); SetRecoveryControls(RecoveryActive);
                }
            }
        }

        private AccountProfile[] SelectedAccounts()
        {
            return AccountRows().Where(row => row.Check.IsChecked == true).Select(row => row.Profile).ToArray();
        }

        private void RefreshMultiSummary()
        {
            if (multiSummary == null || savedPreferences == null) return;
            int running = RobloxLocator.RunningCount();
            string seconds = MultiInstanceLauncher.LaunchInterval(SelectedValue(multiSpacing, 0)).TotalSeconds.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            multiSummary.Text = "已选 " + SelectedAccounts().Length + " 个账号 · 间隔 " + seconds + " 秒 · 检测到 " + running + " 个 Roblox 进程";
        }
        private void LoadSharedAccounts()
        {
            string[] selected = SelectedAccounts().Select(account => account.Id).ToArray();
            accountList.Items.Clear();
            try {
                var profiles = AccountProfilesStore.Load();

                foreach (AccountProfile profile in profiles)
                {
                    accountList.Items.Add(CreateAccountItem(profile, selected.Contains(profile.Id)));
                }
                RefreshRecoveryProfiles(profiles);
                compatibilityStatus.Text = profiles.Count + " 个账号资料 · 勾选后开启";
                if (profiles.Count == 0)
                {
                    accountList.Items.Add(new LocalizedListBoxItem { Content = "还没有账号，在上方输入别名并点击添加。", IsEnabled = false });
                }
            }
            catch (Exception exception) { compatibilityStatus.Text = "读取失败：" + exception.Message; }
            UpdateMultiLaunchState();
            LoadAccountAvatars();
        }

        private void AddAccount()
        {
            if (multiCancellation != null) return;
            try {
                AccountProfile profile = AccountProfilesStore.Add(accountName.Text);
                accountName.Clear(); LoadSharedAccounts();
                var added = AccountRows().FirstOrDefault(row => row.Profile.Id == profile.Id);
                if (added != null) {
                    added.Check.IsChecked = true;
                    added.BringIntoView();
                }
                multiStatus.Text = "已添加账号别名。点击“登录选定账号”在官方页面手动登录；别名不代表已验证的 Roblox 身份。";
            }
            catch (Exception exception) { multiStatus.Text = "添加失败：" + exception.Message; }
        }

        private void UpdateMultiLaunchState()
        {
            if (multiLaunch == null || multiCancellation != null) return;
            bool selected = SelectedAccounts().Length > 0;
            multiLaunch.IsEnabled = multiGate.IsActive && selected;
            accountLogin.IsEnabled = selected;
            accountRemove.IsEnabled = selected;
        }
        private void RefreshStatus()
        {
            if (multiPage.IsVisible) RefreshMultiSummary();
            try {
                string path = RobloxLocator.FindLatestPlayer(); pathStatus.Text = path ?? "未检测到 Roblox，请先安装官方客户端。";
                clientRootSummary.Text = "Rain Strap 资源位置：" + ClientInstallStore.Load().Root;
                if (!applying && !clientBusy) {
                    compactStatus.Text = path == null ? "等待安装本地 Roblox" :
                        !savedPreferences.PreferLowPing || String.IsNullOrWhiteSpace(savedPreferences.GameInput) ? "本地客户端已就绪" : "已准备好 · 使用保存的游戏目标";
                    compactStatus.ToolTip = compactStatus.Text;
                }
            }
            catch (Exception) { compactStatus.Text = "客户端状态暂不可用"; }
        }
        private async void StartGame()
        {
            if (applying || transitioning || closing || closeAnimating || multiCancellation != null) return;
            launchButton.IsEnabled = false;
            var operation = new CancellationTokenSource();
            try {
                string target = savedPreferences.PreferLowPing ? savedPreferences.GameInput : "";
                string plainPlace = null;
                if (savedPreferences.PreferLowPing && !String.IsNullOrWhiteSpace(target)) { try { plainPlace = ServerSelectionService.Place(target); } catch (ArgumentException) { } }
                if (plainPlace != null) {
                    if (bestCancellation != null) throw new InvalidOperationException("请先完成或取消服务器扫描。");
                    bestCancellation = operation; compactStatus.Text = "正在优选公开服务器…";
                    var scan = await bestService.SearchRegionAsync(plainPlace, savedPreferences.PublicServerRegion, operation.Token);
                    if (scan.Servers.Count == 0) throw new InvalidOperationException("没有有效候选，请稍后重试或关闭公开服务器优选。");
                    target = scan.Servers[0].Link;
                }
                if (closing || closeAnimating) return;
                operation.Token.ThrowIfCancellationRequested();
                compactStatus.Text = String.IsNullOrWhiteSpace(target) ? NativeLauncher.OpenApp() : NativeLauncher.StartGame(target);
                compactStatus.ToolTip = compactStatus.Text;
                if (savedPreferences.MinimizeOnLaunch) WindowState = WindowState.Minimized;
            }
            catch (Exception exception) { compactStatus.Text = "启动失败：" + exception.Message; compactStatus.ToolTip = compactStatus.Text; }
            finally { if (bestCancellation == operation) bestCancellation = null; operation.Dispose(); launchButton.IsEnabled = true; }
        }
        private void SetSettingsStatus(string text) { settingsStatus.Text = text; settingsStatus.ToolTip = text; }

        private Button Button(string text, bool primary, string name)
        {
            return new LocalizedButton { Name = name, Content = text, Height = 40, Padding = new Thickness(16, 0, 16, 0), Style = (Style)Resources[primary ? "PrimaryButton" : "QuietButton"] };
        }
        private RadioButton Navigation(string label, string icon, string key)
        {
            var radio = new LocalizedRadioButton {
                Name = "Nav" + key, GroupName = "settingsNavigation", Content = NavigationContent(label, icon),
                Style = (Style)Resources["NavRadio"]
            };
            SetNavigationAccessibleName(radio, label);
            radio.Checked += delegate { AnimateNavigationSelection(radio, true); };
            radio.Unchecked += delegate { AnimateNavigationSelection(radio, false); };
            radio.Click += delegate { SelectSettingsPage(key); };
            return radio;
        }
        private static ComboBox Select(string name, string[] labels, int[] values)
        {
            var combo = new LocalizedComboBox { Name = name, Height = 40, MinWidth = 160, HorizontalContentAlignment = HorizontalAlignment.Left };
            for (int index = 0; index < labels.Length; index++) combo.Items.Add(new LocalizedComboBoxItem { Content = labels[index], Tag = values[index] });
            combo.SelectedIndex = 0; return combo;
        }
        private static int SelectedValue(ComboBox combo, int fallback) { var item = combo.SelectedItem as ComboBoxItem; return item == null ? fallback : (int)item.Tag; }
        private static void SelectValue(ComboBox combo, int value) { foreach (ComboBoxItem item in combo.Items) if ((int)item.Tag == value) { combo.SelectedItem = item; return; } combo.SelectedIndex = 0; }
        private static CheckBox Switch(string text, string name) { return new LocalizedCheckBox { Name = name, Content = text, VerticalContentAlignment = VerticalAlignment.Center }; }
        private static StackPanel Page(string name, string title, string description)
        {
            var page = new StackPanel { Name = name };
            page.Children.Add(new LocalizedTextBlock { Text = title, FontSize = 26, FontWeight = FontWeights.SemiBold, Foreground = Ink(), Margin = new Thickness(0, 0, 0, 5) });
            var note = Small(description, 12); note.Margin = new Thickness(0, 0, 0, 22); page.Children.Add(note); return page;
        }
        private static Grid SettingRow(string title, string detail, UIElement input)
        {
            var row = new Grid(); row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
            var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0) };
            labels.Children.Add(new LocalizedTextBlock { Text = title, FontWeight = FontWeights.SemiBold, Foreground = Ink() });
            var text = Small(detail, 11); text.Margin = new Thickness(0, 5, 0, 0); labels.Children.Add(text);
            row.Children.Add(labels); row.Children.Add(input); Grid.SetColumn(input, 1); return row;
        }
        private static Border Card(UIElement child) { var card = new Border { Child = child, Padding = new Thickness(18), CornerRadius = new CornerRadius(17), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 14) }; card.SetResourceReference(Border.BackgroundProperty, "PanelCard"); card.SetResourceReference(Border.BorderBrushProperty, "PanelLine"); return card; }
        private static TextBlock Label(string text) { return new LocalizedTextBlock { Text = text, Foreground = Ink(), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) }; }
        private static TextBlock Hint(string text) { var block = Small(text, 11); block.Margin = new Thickness(0, 10, 0, 0); return block; }
        private static TextBlock Small(string text, double size) { return new LocalizedTextBlock { Text = text, FontSize = size, Foreground = new SolidColorBrush(Color.FromRgb(117, 134, 158)), TextWrapping = TextWrapping.Wrap }; }
        private static Brush Ink() { return new SolidColorBrush(Color.FromRgb(36, 53, 80)); }
        private static Brush Line() { return new SolidColorBrush(Color.FromRgb(232, 238, 247)); }
        private static Brush Glass() { return new LinearGradientBrush(Color.FromArgb(230, 255, 255, 255), Color.FromArgb(175, 249, 252, 255), 65); }
    }
}

