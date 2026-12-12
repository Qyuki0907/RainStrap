using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace RainStrap
{
    internal sealed partial class RainStrapWindow
    {
        private StackPanel generalPage, helpPage;
        private RadioButton generalNav, helpNav;
        private Border clientDeploymentSection, launcherUpdateSection;

        private void InitializeUtilityPages()
        {
            generalNav = Navigation("设置", "settings", "general");
            helpNav = Navigation("帮助", "help", "help");

            generalPage = Page("GeneralSettingsPage", "启动器设置", "管理窗口行为、Roblox 客户端和 Rain Strap 更新。");
            var behavior = new StackPanel();
            behavior.Children.Add(Label("窗口行为"));
            behavior.Children.Add(minimizeInput);
            behavior.Children.Add(new Border { Height = 12 });
            behavior.Children.Add(BuildCloseSettings());
            AddSettingsSection(generalPage, "窗口行为", Card(behavior));

            var polling = new StackPanel();
            polling.Children.Add(SettingRow("检测间隔", "普通状态检测；崩溃守护独立运行", pollingInput));
            AddSettingsSection(generalPage, "检测间隔", Card(polling));

            clientDeploymentSection = BuildClientManagement();
            AddSettingsSection(generalPage, "客户端部署", clientDeploymentSection);
            launcherUpdateSection = BuildLauncherUpdateSection();
            AddSettingsSection(generalPage, "升级启动器", launcherUpdateSection);
            pages.Children.Add(generalPage);
            helpPage = BuildSettingsHelp();
            pages.Children.Add(helpPage);
            InitializeExtensionsPage();
            InitializeModOverlayPage();
        }

        private FrameworkElement BuildSettingsNavigation()
        {
            var sidebar = new Grid { Name = "SettingsNavigation" };
            sidebar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            sidebar.RowDefinitions.Add(new RowDefinition());
            sidebar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var launch = BuildNavigationGroup("Launch", "启动资源", launchNav, featuresNav, appearanceNav);
            var top = new Border { Name = "FixedNavigationTop", Child = launch };
            sidebar.Children.Add(top);

            var music = NavigationAction("音乐播放器", "music", "OpenMusicPage");
            music.Click += delegate { OpenMusicPage(); };
            var sections = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            sections.Children.Add(BuildNavigationGroup("Game", "游戏资源", graphicsNav, flagSettingsNav, flagsNav, modsNav));
            var multi = NavigationAction("账号多开", "accounts", "OpenMultiPage");
            multi.Click += delegate { OpenMultiPage(); };
            var extras = BuildNavigationGroup("Extras", "附加资源", multi, music, extensionsNav);
            extras.Margin = new Thickness(0, 0, 2, 0);
            sections.Children.Add(extras);

            var scroll = new ScrollViewer {
                Name = "SettingsNavigationScroll", Content = sections, ClipToBounds = true,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            SmoothScroll.Attach(scroll);
            sidebar.Children.Add(scroll); Grid.SetRow(scroll, 1);

            var fixedArea = new StackPanel { Name = "FixedNavigation", Margin = new Thickness(0, 7, 2, 0) };
            var line = new Border { Height = 1, Margin = new Thickness(8, 0, 8, 8), Opacity = .65 };
            line.SetResourceReference(Border.BackgroundProperty, "PanelLine");
            fixedArea.Children.Add(line);
            fixedArea.Children.Add(NavigationHeading("启动器"));
            fixedArea.Children.Add(generalNav);
            fixedArea.Children.Add(helpNav);
            var about = NavigationAction("关于启动器", "about", "AboutLauncherButton");
            about.Click += delegate { ShowAboutLauncher(); };
            fixedArea.Children.Add(about);

            var signature = Small(LauncherUpdate.DisplayVersion + " · by:Qyuki_QAQ", 10);
            signature.Margin = new Thickness(9, 8, 0, 0);
            fixedArea.Children.Add(signature);
            sidebar.Children.Add(fixedArea);
            Grid.SetRow(fixedArea, 2);
            return sidebar;
        }

        private static StackPanel BuildNavigationGroup(string key, string title, params Control[] entries)
        {
            var group = new StackPanel { Name = "NavigationGroup" + key, Margin = new Thickness(0, 0, 2, 14) };
            group.Children.Add(NavigationHeading(title));
            foreach (var entry in entries) group.Children.Add(entry);
            return group;
        }

        private static TextBlock NavigationHeading(string title)
        {
            var heading = new LocalizedTextBlock {
                Text = title, FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(13, 0, 0, 3)
            };
            heading.SetResourceReference(TextBlock.ForegroundProperty, "PanelMuted");
            return heading;
        }

        private StackPanel BuildSettingsHelp()
        {
            var page = Page("HelpSettingsPage", "帮助", "找到 Rain Strap 常用操作的位置。");
            var guide = new StackPanel();
            guide.Children.Add(Label("第一次启动"));
            guide.Children.Add(Hint("点击小面板的开始游戏，打开本地 Roblox 客户端。"));
            guide.Children.Add(Actions(ActionButton("打开主页", "HelpOpenHome", () => SelectSettingsPage("launch"))));
            guide.Children.Add(Label("登录多个账号"));
            guide.Children.Add(Hint("在账号多开中添加账号，打开各自的登录窗口。登录后可用这些独立的浏览器资料打开 Roblox。"));
            guide.Children.Add(Actions(ActionButton("打开账号多开", "HelpOpenAccounts", () => SelectSettingsPage("multi"))));
            guide.Children.Add(Label("管理 Roblox 客户端"));
            guide.Children.Add(Hint("在设置的客户端部署区可以下载 Roblox、查看安装位置和清理缓存。"));
            guide.Children.Add(Actions(ActionButton("打开客户端部署", "HelpOpenDeployment", () => OpenGeneralSettingsSection(clientDeploymentSection))));
            page.Children.Add(Card(guide));
            return page;
        }

        private Button NavigationAction(string label, string icon, string name)
        {
            var button = new LocalizedButton { Name = name, Content = NavigationContent(label, icon), Style = (Style)Resources["NavAction"] };
            SetNavigationAccessibleName(button, label);
            return button;
        }

        private static void SetNavigationAccessibleName(DependencyObject control, string label)
        {
            AutomationProperties.SetName(control, L10n.T(label));
            var localized = new LocalizedTextBlock { Text = label };
            System.Windows.Data.BindingOperations.SetBinding(control, AutomationProperties.NameProperty,
                new System.Windows.Data.Binding("Text") { Source = localized, Mode = System.Windows.Data.BindingMode.OneWay });
        }

        private static FrameworkElement NavigationContent(string label, string icon)
        {
            var row = new DockPanel { LastChildFill = true };
            var mark = new System.Windows.Shapes.Path {
                Width = 15, Height = 15, Margin = new Thickness(0, 0, 9, 0),
                Stretch = Stretch.Uniform, StrokeThickness = 1.35, StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                Data = Geometry.Parse(NavigationIcon(icon)), VerticalAlignment = VerticalAlignment.Center
            };
            mark.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(ContentControl), 1)
            });
            row.Children.Add(mark);
            row.Children.Add(new LocalizedTextBlock { Text = label, FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            return row;
        }

        private static string NavigationIcon(string key)
        {
            switch (key) {
                case "home": return "M2,8 L8,2 14,8 M4,7 V14 H7 V10 H9 V14 H12 V7";
                case "connection": return "M8,2 A6,6 0 1 1 7.99,2 M2,8 H14 M8,2 C4,5 4,11 8,14 M8,2 C12,5 12,11 8,14";
                case "accounts": return "M6,7 A2.5,2.5 0 1 0 5.99,7 M1.5,13 C1.5,9 10.5,9 10.5,13 M11,3 A2,2 0 0 1 11,7 M12,9 C14,9.5 14.5,11 14.5,12.5";
                case "graphics": return "M2,3 H14 V11 H2 Z M6,14 H10 M8,11 V14 M4,8 L6,6 8,8 11,5";
                case "flags": return "M3,14 V2 M3,3 H13 L11,6 13,9 H3";
                case "editor": return "M2,4 H14 M2,8 H9 M2,12 H7 M9,13 L10,10 13,7 15,9 12,12 Z";
                case "mods": return "M8,2 L14,5.5 14,11 8,14 2,11 2,5.5 Z M2,5.5 L8,9 14,5.5 M8,9 V14";
                case "appearance": return "M8,2 L14,8 8,14 2,8 Z M6,6 L10,10 M10,6 L6,10";
                case "music": return "M6,12 V4 L13,2 V10 M6,12 A2,1.5 0 1 1 4,10.5 H6 M13,10 A2,1.5 0 1 1 11,8.5 H13";
                case "extensions": return "M2,5 H6 V2 H10 V5 H14 V9 H11 V14 H5 V9 H2 Z";
                case "settings": return "M2,4 H14 M2,8 H14 M2,12 H14 M5,2 V6 M11,6 V10 M6,10 V14";
                case "help": return "M8,2 A6,6 0 1 1 7.99,2 M6.3,6.3 A1.7,1.7 0 0 1 9.7,6.3 C9.7,7.6 8,7.6 8,9 M8,11 V11.3";
                default: return "M8,2 A6,6 0 1 1 7.99,2 M8,7 V11 M8,5 V5.3";
            }
        }

        private FrameworkElement BuildPinnedSettingsHeaders()
        {
            var headers = new Grid { Name = "SettingsPinnedHeaders", Margin = new Thickness(0, 0, 0, 10) };
            foreach (StackPanel page in pages.Children) {
                var header = new StackPanel();
                for (int index = 0; index < 2; index++) {
                    var element = page.Children[0];
                    page.Children.RemoveAt(0);
                    header.Children.Add(element);
                }

                var shortcuts = page.Children.Count > 0 ? page.Children[0] as WrapPanel : null;
                if (shortcuts != null && shortcuts.Name == "SettingsSectionLinks") {
                    page.Children.Remove(shortcuts);
                    shortcuts.Margin = new Thickness(0);
                    var sectionBar = new Border {
                        Name = "SettingsSectionBar", Child = shortcuts, Padding = new Thickness(3),
                        CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1),
                        HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 5)
                    };
                    sectionBar.SetResourceReference(Border.BackgroundProperty, "PanelCard");
                    sectionBar.SetResourceReference(Border.BorderBrushProperty, "PanelLine");
                    header.Children.Add(sectionBar);
                }
                else if (page == modsPage) {
                    var modNavigation = page.Children[0];
                    page.Children.RemoveAt(0);
                    header.Children.Add(modNavigation);
                }
                else if (page == flagsPage) {
                    page.Children.Remove(flagSettingsTabs);
                    flagSettingsTabs.Margin = new Thickness(0);
                    header.Children.Add(flagSettingsTabs);
                }

                var surface = new Border {
                    Name = page.Name + "Header", Child = header,
                    Padding = new Thickness(0, 0, 16, 5), BorderThickness = new Thickness(0, 0, 0, 1)
                };
                surface.SetResourceReference(Border.BorderBrushProperty, "PanelLine");
                surface.SetBinding(VisibilityProperty, new Binding("Visibility") { Source = page, Mode = BindingMode.OneWay });
                headers.Children.Add(surface);
            }
            return headers;
        }

        private void AddSettingsSection(StackPanel page, string label, FrameworkElement section)
        {
            var shortcuts = page.Children.Count > 2 ? page.Children[2] as WrapPanel : null;
            if (shortcuts == null || shortcuts.Name != "SettingsSectionLinks") {
                shortcuts = new WrapPanel { Name = "SettingsSectionLinks", Margin = new Thickness(0, 0, 0, 12) };
                page.Children.Insert(2, shortcuts);
            }
            var link = new LocalizedButton {
                Name = page.Name + "Section" + shortcuts.Children.Count, Content = label,
                Style = (Style)Resources["SectionJump"], Margin = new Thickness(1)
            };
            link.Click += delegate { ScrollToSettingsSection(page, section); };
            shortcuts.Children.Add(link);
            page.Children.Add(section);
        }

        private void AnimateNavigationSelection(RadioButton radio, bool selected)
        {
            if (!radio.IsLoaded || !radio.IsVisible) return;
            var surface = radio.Template.FindName("SelectionSurface", radio) as Border;
            if (surface == null) return;
            var offset = (TranslateTransform)surface.RenderTransform;
            if (offset.IsFrozen) {
                if (!CanAnimate) return;
                offset = offset.Clone();
                surface.RenderTransform = offset;
            }
            var opacity = surface.Opacity;
            var position = offset.X;
            surface.BeginAnimation(OpacityProperty, null);
            offset.BeginAnimation(TranslateTransform.XProperty, null);
            if (!CanAnimate) return;
            var duration = TimeSpan.FromMilliseconds(selected ? 150 : 110);
            var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
            surface.BeginAnimation(OpacityProperty, new DoubleAnimation(selected ? (opacity == 1 ? 0 : opacity) : (opacity == 0 ? 1 : opacity), selected ? 1 : 0, duration) {
                EasingFunction = easing, FillBehavior = FillBehavior.Stop
            });
            if (selected) offset.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(position == 0 ? -3 : position, 0, duration) {
                EasingFunction = easing, FillBehavior = FillBehavior.Stop
            });
        }

        private void OpenGeneralSettingsSection(FrameworkElement section)
        {
            SelectSettingsPage("general");
            settingsScroll.UpdateLayout();
            ScrollToSettingsSection(generalPage, section);
        }

        private void ScrollToSettingsSection(StackPanel page, FrameworkElement section)
        {
            DropDownScrollGuard.Close(settingsScroll);
            SmoothScroll.Stop(settingsScroll);
            settingsScroll.ScrollToVerticalOffset(section.TranslatePoint(new Point(), page).Y);
        }
    }
}
