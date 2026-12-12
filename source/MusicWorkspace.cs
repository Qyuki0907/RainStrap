using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace RainStrap
{
    internal sealed partial class MusicPanel
    {
        private static readonly string[] WorkspaceProviders = { "Netease", "QQ", "Kugou" };
        private Grid playerStage, resultsStage;
        private FrameworkElement musicHeader, musicSidebar;
        private Viewbox albumView;
        private Border listeningBackdrop, playerFooter;
        private Button listeningBack, trackBadge;
        private bool listeningView, listeningLayout, restoreResults;
        private int listeningRevision;
        private readonly TranslateTransform listeningMotion = new TranslateTransform();
        private Image listeningPreview;
        private static readonly Thickness PlayingMargin = new Thickness(24, 14, 22, 14);
        private TextBox workspaceInput;
        private ComboBox workspaceProvider;
        private ListBox workspacePlaylists, workspaceTracks;
        private TextBlock workspaceHeading, workspaceMessage, badgeTitle, badgeArtist;
        private Image badgeCover;
        private Button nowPlayingAction, resultPlay, resultPlayAll, resultQueue, resultSave, kugouRelogin, musicAccount;
        private FrameworkElement trackColumns;
        private Grid playlistArtwork;
        private MusicPlaylist displayedPlaylist;
        private DataTemplate workspaceTrackTemplate;
        private DataTemplate workspacePlaylistTemplate;
        private CancellationTokenSource workspaceSearch;
        private bool rebuildingMusicSidebar;
        private MusicCloudWeb neteaseCloud, qqCloud;
        private Window kugouLogin;
        private Tuple<string, string> neteaseAccount, qqAccount, kugouAccount;
        private MusicPlaylist[] neteasePlaylists = new MusicPlaylist[0];
        private MusicPlaylist[] qqPlaylists = new MusicPlaylist[0];
        private MusicPlaylist[] kugouPlaylists = new MusicPlaylist[0];
        private int workspaceRevision;

        private Grid BuildMusicHeader()
        {
            var header = new Grid { Name = "MusicWorkspaceHeader", Margin = new Thickness(14, 8, 118, 4), Background = Brushes.Transparent };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(218) });
            header.ColumnDefinitions.Add(new ColumnDefinition());
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var identity = new DockPanel { VerticalAlignment = VerticalAlignment.Center, LastChildFill = true };
            back.Margin = new Thickness(0, 0, 7, 0);
            identity.Children.Add(back);
            var brand = Text("音乐播放器", 16, "PanelInk");
            brand.FontWeight = FontWeights.SemiBold;
            brand.VerticalAlignment = VerticalAlignment.Center;
            brand.TextTrimming = TextTrimming.CharacterEllipsis;
            identity.Children.Add(brand);
            header.Children.Add(identity);
            brand.MouseLeftButtonDown += delegate {
                if (BeginGameDrag != null) BeginGameDrag();
                else { try { HostWindow.DragMove(); } catch (InvalidOperationException) { } }
            };

            var searchField = new Border { Margin = new Thickness(0, 0, 12, 0), Height = 40, BorderThickness = new Thickness(1) };
            searchField.SetResourceReference(Border.CornerRadiusProperty, "ControlRadius");
            searchField.SetResourceReference(Border.BackgroundProperty, "PanelInput");
            searchField.SetResourceReference(Border.BorderBrushProperty, "PanelLine");
            var searchLayout = new DockPanel();
            var submit = Glyph("\uE721", "搜索歌曲或歌手", "MusicWorkspaceSearch", async delegate { await SearchMusicWorkspace(); });
            submit.Width = 40;
            submit.Height = 34;
            submit.Padding = new Thickness(0);
            submit.Background = Brushes.Transparent;
            AutomationProperties.SetName(submit, L10n.T("搜索"));
            DockPanel.SetDock(submit, Dock.Right);
            searchLayout.Children.Add(submit);
            const double textInset = 12;
            const double textBoxViewInset = 2;
            workspaceInput = Input("", "MusicWorkspaceSearchInput");
            workspaceInput.MaxLength = 200;
            workspaceInput.Margin = new Thickness(0);
            workspaceInput.Height = 36;
            workspaceInput.Padding = new Thickness(textInset - textBoxViewInset, 0, textInset, 0);
            workspaceInput.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(@"
                <ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='TextBox'>
                    <Grid Background='Transparent'>
                        <ScrollViewer x:Name='PART_ContentHost' VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/>
                    </Grid>
                </ControlTemplate>");
            AutomationProperties.SetName(workspaceInput, L10n.T("搜索歌曲或歌手"));
            var fieldContent = new Grid();
            var placeholder = Text("搜索歌曲或歌手", 13, "PanelMuted");
            placeholder.Name = "MusicWorkspaceSearchHint";
            placeholder.Margin = new Thickness(textInset, 0, textInset, 0);
            placeholder.TextTrimming = TextTrimming.CharacterEllipsis;
            placeholder.VerticalAlignment = VerticalAlignment.Center;
            placeholder.IsHitTestVisible = false;
            fieldContent.Children.Add(placeholder);
            fieldContent.Children.Add(workspaceInput);
            workspaceInput.TextChanged += delegate { placeholder.Visibility = workspaceInput.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };
            workspaceInput.KeyDown += async delegate(object sender, KeyEventArgs args) {
                if (args.Key == Key.Enter) { args.Handled = true; await SearchMusicWorkspace(); }
            };
            searchLayout.Children.Add(fieldContent);
            searchField.Child = searchLayout;
            header.Children.Add(searchField);
            Grid.SetColumn(searchField, 1);

            var account = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            workspaceProvider = new LocalizedComboBox { Name = "MusicWorkspaceProvider", Width = 126, Height = 36, Style = MakeComboStyle(), Margin = new Thickness(0, 0, 4, 0) };
            foreach (string provider in WorkspaceProviders) workspaceProvider.Items.Add(MusicAddress.Name(provider));
            workspaceProvider.SelectedIndex = 0;
            AutomationProperties.SetName(workspaceProvider, L10n.T("音乐源"));
            workspaceProvider.SelectionChanged += async delegate {
                if (resultsStage == null) return;
                UpdateAccountCaption();
                UpdateMusicSidebar();
                if (workspaceInput.Text.Trim().Length > 0) await SearchMusicWorkspace();
                else ShowPlayingStage();
            };
            account.Children.Add(workspaceProvider);
            musicAccount = Action("账号", "MusicAccount", async delegate { await ShowMusicAccount(); });
            musicAccount.MaxWidth = 108;
            account.Children.Add(musicAccount);
            account.Children.Add(Glyph("\uE713", "播放器设置", "MusicPlayerSettings", ShowPlayerSettings));
            header.Children.Add(account);
            Grid.SetColumn(account, 2);
            return header;
        }

        private Border BuildMusicSidebar()
        {
            var rail = new Grid { Name = "MusicWorkspaceSidebar", Margin = new Thickness(14, 0, 12, 10) };
            rail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rail.RowDefinitions.Add(new RowDefinition());
            var navigation = new StackPanel { Margin = new Thickness(0, 7, 0, 8) };
            nowPlayingAction = Action("正在播放", "MusicNowPlaying", ShowPlayingStage);
            nowPlayingAction.HorizontalContentAlignment = HorizontalAlignment.Left;
            nowPlayingAction.SetResourceReference(Control.BackgroundProperty, "PanelSelected");
            navigation.Children.Add(nowPlayingAction);
            navigation.Children.Add(Action("音乐库", "MusicLibrary", ShowLibrary));
            var divider = new Border { Height = 1, Margin = new Thickness(6, 12, 6, 12) };
            divider.SetResourceReference(Border.BackgroundProperty, "PanelLine");
            navigation.Children.Add(divider);
            var heading = new DockPanel { Margin = new Thickness(10, 0, 0, 5) };
            var manage = Action("管理", "MusicPlaylists", ShowPlaylists);
            DockPanel.SetDock(manage, Dock.Right);
            heading.Children.Add(manage);
            var label = Text("我的歌单", 12, "PanelMuted");
            label.FontWeight = FontWeights.SemiBold;
            label.VerticalAlignment = VerticalAlignment.Center;
            heading.Children.Add(label);
            navigation.Children.Add(heading);
            rail.Children.Add(navigation);

            workspacePlaylistTemplate = MakePlaylistTemplate();
            workspacePlaylists = new ListBox { Name = "MusicSidebarPlaylists", Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                ItemTemplate = workspacePlaylistTemplate, Style = null, ItemContainerStyle = MakeWorkspaceRowStyle(44) };
            L10n.SetPreserve(workspacePlaylists, true);
            ScrollViewer.SetHorizontalScrollBarVisibility(workspacePlaylists, ScrollBarVisibility.Disabled);
            ScrollViewer.SetCanContentScroll(workspacePlaylists, false);
            SmoothScroll.Attach(workspacePlaylists);
            workspacePlaylists.SelectionChanged += async delegate {
                var playlist = workspacePlaylists.SelectedItem as MusicPlaylist;
                if (rebuildingMusicSidebar || playlist == null) return;
                if (neteasePlaylists.Contains(playlist) || qqPlaylists.Contains(playlist) || kugouPlaylists.Contains(playlist)) await OpenCloudPlaylist(playlist);
                else OpenLocalPlaylist(playlist);
            };
            rail.Children.Add(workspacePlaylists);
            Grid.SetRow(workspacePlaylists, 1);
            var edge = new Border { Name = "MusicWorkspaceRail", BorderThickness = new Thickness(0, 0, 1, 0), Child = rail };
            edge.SetResourceReference(Border.BorderBrushProperty, "PanelLine");
            UpdateMusicSidebar();
            return edge;
        }

        private void UpdateMusicSidebar()
        {
            var selected = workspacePlaylists.SelectedItem as MusicPlaylist;
            rebuildingMusicSidebar = true;
            var lists = Player.Preferences.Playlists.AsEnumerable();
            if (workspaceProvider.SelectedIndex == 0) lists = lists.Concat(neteasePlaylists);
            if (workspaceProvider.SelectedIndex == 1) lists = lists.Concat(qqPlaylists);
            if (workspaceProvider.SelectedIndex == 2) lists = lists.Concat(kugouPlaylists);
            workspacePlaylists.ItemsSource = lists.ToList();
            workspacePlaylists.SelectedItem = selected;
            rebuildingMusicSidebar = false;
        }

        private FrameworkElement BuildTrackBadge()
        {
            var details = new DockPanel();
            var thumb = new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(9), ClipToBounds = true, Margin = new Thickness(0, 0, 10, 0) };
            thumb.SetResourceReference(Border.BackgroundProperty, "PanelAccent");
            var images = new Grid();
            images.Children.Add(new Viewbox { Margin = new Thickness(5), Child = DefaultArt() });
            badgeCover = new Image { Stretch = Stretch.UniformToFill };
            images.Children.Add(badgeCover);
            thumb.Child = images;
            details.Children.Add(thumb);
            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            badgeTitle = Text("暂无歌曲", 13, "PanelInk");
            badgeTitle.FontWeight = FontWeights.SemiBold;
            badgeTitle.TextTrimming = TextTrimming.CharacterEllipsis;
            badgeArtist = Text("", 11, "PanelMuted");
            badgeArtist.TextTrimming = TextTrimming.CharacterEllipsis;
            names.Children.Add(badgeTitle);
            names.Children.Add(badgeArtist);
            details.Children.Add(names);
            var button = Action("", "MusicPlayingDetails", delegate { SetListeningView(!listeningView); });
            button.Content = details;
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.HorizontalAlignment = HorizontalAlignment.Left;
            button.Background = Brushes.Transparent;
            button.Padding = new Thickness(0, 0, 12, 0);
            button.ToolTip = L10n.T("展开播放页");
            AutomationProperties.SetName(button, L10n.T("展开播放页"));
            trackBadge = button;
            return button;
        }

        private void BuildListeningView()
        {
            listeningBackdrop = new Border { Name = "MusicListeningBackdrop", Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            Children.Insert(0, listeningBackdrop);
            Grid.SetRowSpan(listeningBackdrop, 2);
            Grid.SetColumnSpan(listeningBackdrop, 2);
            Panel.SetZIndex(listeningBackdrop, 5);
            listeningBackdrop.RenderTransform = listeningMotion;
            listeningBack = Glyph("\uE972", "收起播放页", "MusicListeningBack", delegate { SetListeningView(false); trackBadge.Focus(); });
            listeningBack.HorizontalAlignment = HorizontalAlignment.Left;
            listeningBack.Margin = new Thickness(30, 14, 0, 0);
            listeningBack.Width = 40;
            listeningBack.Height = 38;
            listeningBack.Padding = new Thickness(0);
            listeningBack.Background = Brush("#3BFFFFFF");
            listeningBack.Foreground = Brush("#FFF7F5");
            listeningBack.Visibility = Visibility.Collapsed;
            listeningBack.RenderTransform = listeningMotion;
            AutomationProperties.SetName(listeningBack, L10n.T("收起播放页"));
            Children.Add(listeningBack);
            Panel.SetZIndex(listeningBack, 18);
            PreviewKeyDown += delegate(object sender, KeyEventArgs args) {
                if (args.Key != Key.Escape || !listeningView || workspaceProvider.IsDropDownOpen) return;
                if (drawer.Visibility == Visibility.Visible) HideDrawer();
                else { SetListeningView(false); trackBadge.Focus(); }
                args.Handled = true;
            };
        }

        private void SetListeningView(bool value)
        {
            if (listeningView == value) return;
            HideDrawer();
            double distance = Math.Max(0, ActualHeight - RowDefinitions[2].ActualHeight);
            bool animate = SystemParameters.ClientAreaAnimation && IsVisible && distance > 0;
            int revision = ++listeningRevision;
            if (value && !listeningLayout)
            {
                restoreResults = resultsStage.Visibility == Visibility.Visible;
                if (animate && !restoreResults && playerStage.ActualWidth > 0 && playerStage.ActualHeight > 0)
                {
                    listeningPreview = PanelMotion.Snapshot(playerStage, playerStage.RenderSize);
                    listeningPreview.Margin = PlayingMargin;
                    Grid.SetRow(listeningPreview, 1);
                    Grid.SetColumn(listeningPreview, 1);
                    Children.Add(listeningPreview);
                }
                listeningMotion.Y = animate ? distance : 0;
                ApplyListeningLayout(true);
            }
            listeningView = value;
            musicHeader.Visibility = musicSidebar.Visibility = Visibility.Visible;
            resultsStage.Visibility = restoreResults ? Visibility.Visible : Visibility.Collapsed;
            musicHeader.IsHitTestVisible = musicSidebar.IsHitTestVisible = resultsStage.IsHitTestVisible = !value;
            musicHeader.IsEnabled = musicSidebar.IsEnabled = resultsStage.IsEnabled = !value;
            trackBadge.ToolTip = L10n.T(value ? "收起播放页" : "展开播放页");
            AutomationProperties.SetName(trackBadge, (string)trackBadge.ToolTip);
            UpdateListeningCaption();

            double end = value ? 0 : distance;
            double start = listeningMotion.Y;
            if (!animate || Math.Abs(end - start) < 1) { FinishListeningTransition(revision); return; }
            var slide = new DoubleAnimation(start, end, TimeSpan.FromMilliseconds(value ? 310 : 235)) {
                EasingFunction = new CubicEase { EasingMode = value ? EasingMode.EaseOut : EasingMode.EaseIn }
            };
            slide.Completed += delegate { FinishListeningTransition(revision); };
            listeningMotion.BeginAnimation(TranslateTransform.YProperty, slide);
        }

        private void FinishListeningTransition(int revision)
        {
            if (disposed || listeningRevision != revision) return;
            if (!listeningView) ApplyListeningLayout(false);
            musicHeader.Visibility = musicSidebar.Visibility = listeningView ? Visibility.Collapsed : Visibility.Visible;
            resultsStage.Visibility = !listeningView && restoreResults ? Visibility.Visible : Visibility.Collapsed;
            if (listeningPreview != null) { Children.Remove(listeningPreview); listeningPreview = null; }
            listeningMotion.BeginAnimation(TranslateTransform.YProperty, null);
            listeningMotion.Y = 0;
        }

        private void ApplyListeningLayout(bool value)
        {
            listeningLayout = value;
            listeningBackdrop.Visibility = listeningBack.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            playerStage.Visibility = value || !restoreResults ? Visibility.Visible : Visibility.Collapsed;
            playerStage.RenderTransform = value ? listeningMotion : Transform.Identity;
            Panel.SetZIndex(playerStage, value ? 6 : 0);
            Grid.SetColumn(playerStage, value ? 0 : 1);
            Grid.SetColumnSpan(playerStage, value ? 2 : 1);
            playerStage.Margin = value ? new Thickness(66, 22, 58, 18) : PlayingMargin;
            albumView.MaxWidth = value ? 430 : 352;
            albumView.MaxHeight = value ? 338 : 284;
            title.FontSize = value ? 30 : 24;
            lyricStage.FocusMode = value;
            lyricStage.EndBrowse(false);
            RefreshListeningPalette();
            UpdateTime(true);
        }

        private void UpdateListeningCaption()
        {
            var launcher = owner as RainStrapWindow;
            if (launcher != null) launcher.SetListeningCaption(active && listeningView && ReferenceEquals(Parent, owner.Content));
        }

        private void RefreshListeningPalette()
        {
            foreach (var scope in new FrameworkElement[] { playerStage, playerFooter })
            {
                foreach (var key in new[] { "PanelInk", "PanelMuted", "PanelLine", "PanelButton", "PanelButtonInk", "PanelPrimary", "PanelAccentInk", "PanelAccent" })
                    if (!listeningLayout) scope.Resources.Remove(key);
            }
            if (!listeningLayout) return;
            Color tint = CoverTone(cover.Source as BitmapSource);
            var background = new LinearGradientBrush(tint, Color.FromRgb(23, 27, 39), new Point(0.19, 0), new Point(0.81, 1));
            background.Freeze();
            listeningBackdrop.Background = background;
            var light = Brush("#FFF7F5");
            var muted = Brush("#D0D6E0");
            foreach (var scope in new FrameworkElement[] { playerStage, playerFooter })
            {
                scope.Resources["PanelInk"] = light;
                scope.Resources["PanelMuted"] = muted;
            }
            playerFooter.Resources["PanelButton"] = Brush("#242834");
            playerFooter.Resources["PanelLine"] = Brush("#686F80");
            playerFooter.Resources["PanelButtonInk"] = light;
            playerFooter.Resources["PanelAccent"] = Brush("#D8DFF0");
            playerFooter.Resources["PanelPrimary"] = Brush("#E6EBF5");
            playerFooter.Resources["PanelAccentInk"] = Brush("#243044");
        }

        private static Color CoverTone(BitmapSource source)
        {
            if (source == null || source.PixelWidth == 0 || source.PixelHeight == 0) return Color.FromRgb(44, 64, 98);
            try
            {
                var scaled = new TransformedBitmap(source, new ScaleTransform(12.0 / source.PixelWidth, 12.0 / source.PixelHeight));
                var sample = new FormatConvertedBitmap(scaled, PixelFormats.Bgra32, null, 0);
                var data = new byte[sample.PixelWidth * sample.PixelHeight * 4];
                sample.CopyPixels(data, sample.PixelWidth * 4, 0);
                double red = 0, green = 0, blue = 0, total = 0;
                for (int index = 0; index < data.Length; index += 4)
                {
                    int spread = Math.Max(data[index], Math.Max(data[index + 1], data[index + 2])) -
                        Math.Min(data[index], Math.Min(data[index + 1], data[index + 2]));
                    double weight = (data[index + 3] / 255.0) * (spread + 12);
                    red += data[index + 2] * weight;
                    green += data[index + 1] * weight;
                    blue += data[index] * weight;
                    total += weight;
                }
                if (total > 0) return Color.FromRgb((byte)(24 + red / total * .29), (byte)(26 + green / total * .29), (byte)(32 + blue / total * .29));
            }
            catch (InvalidOperationException) { }
            catch (ArgumentException) { }
            return Color.FromRgb(44, 64, 98);
        }

        private DataTemplate MakePlaylistTemplate()
        {
            var row = new FrameworkElementFactory(typeof(DockPanel));
            var tile = new FrameworkElementFactory(typeof(Border));
            tile.SetValue(DockPanel.DockProperty, Dock.Left);
            tile.SetValue(FrameworkElement.WidthProperty, 32.0);
            tile.SetValue(FrameworkElement.HeightProperty, 32.0);
            tile.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 9, 0));
            tile.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            tile.SetResourceReference(Border.BackgroundProperty, "PanelSelected");
            var layers = new FrameworkElementFactory(typeof(Grid));
            var fallback = new FrameworkElementFactory(typeof(TextBlock));
            fallback.SetValue(TextBlock.TextProperty, "\uE93C");
            fallback.SetValue(TextBlock.FontFamilyProperty, new FontFamily("Segoe MDL2 Assets"));
            fallback.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            fallback.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            fallback.SetResourceReference(TextBlock.ForegroundProperty, "PanelInk");
            layers.AppendChild(fallback);
            var thumbnail = new FrameworkElementFactory(typeof(PlaylistThumbnail));
            thumbnail.SetValue(FrameworkElement.TagProperty, folder);
            layers.AppendChild(thumbnail);
            tile.AppendChild(layers);
            row.AppendChild(tile);
            var text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty, new Binding("Name"));
            text.SetBinding(FrameworkElement.ToolTipProperty, new Binding("Name"));
            text.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            text.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            text.SetResourceReference(TextBlock.ForegroundProperty, "PanelInk");
            row.AppendChild(text);
            return new DataTemplate(typeof(MusicPlaylist)) { VisualTree = row };
        }

        private void UpdateTrackBadge(MusicTrack track)
        {
            L10n.SetPreserve(badgeTitle, track != null);
            L10n.SetPreserve(badgeArtist, true);
            badgeTitle.Text = track == null ? "暂无歌曲" : track.Title;
            badgeArtist.Text = track == null ? "" : track.Artist;
        }

        private void AddMusicFooter(Grid controls)
        {
            var footer = new Border { Name = "MusicWorkspaceFooter", BorderThickness = new Thickness(0, 1, 0, 0), Child = controls };
            footer.SetResourceReference(Border.BorderBrushProperty, "PanelLine");
            footer.SetResourceReference(Border.BackgroundProperty, "PanelButton");
            playerFooter = footer;
            Children.Add(footer);
            Panel.SetZIndex(footer, 20);
            Grid.SetColumnSpan(footer, 2);
            Grid.SetRow(footer, 2);
        }

        private void BuildMusicResults()
        {
            workspaceTrackTemplate = MakeWorkspaceTrackTemplate();
            resultsStage = new Grid { Name = "MusicWorkspaceResults", Margin = new Thickness(28, 18, 28, 12), Visibility = Visibility.Collapsed };
            resultsStage.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            resultsStage.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            resultsStage.RowDefinitions.Add(new RowDefinition());
            var headline = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 14) };
            playlistArtwork = new Grid { Name = "MusicPlaylistArtwork", Width = 106, Height = 106, Margin = new Thickness(0, 0, 18, 0), Visibility = Visibility.Collapsed };
            var plate = new Border { CornerRadius = new CornerRadius(12) };
            plate.SetResourceReference(Border.BackgroundProperty, "PanelSelected");
            playlistArtwork.Children.Add(plate);
            playlistArtwork.Children.Add(new Viewbox { Margin = new Thickness(22), Child = DefaultArt() });
            playlistArtwork.Children.Add(new PlaylistThumbnail { Tag = folder });
            DockPanel.SetDock(playlistArtwork, Dock.Left);
            headline.Children.Add(playlistArtwork);
            var summary = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var commands = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) };
            resultPlay = Action("播放", "MusicResultPlay", async delegate { await PlayWorkspaceTrack(); });
            resultPlayAll = Action("播放全部", "MusicResultPlayAll", async delegate { await PlayDisplayedPlaylist(); });
            foreach (var primary in new[] { resultPlay, resultPlayAll })
            {
                primary.SetResourceReference(Control.BackgroundProperty, "PanelPrimary");
                primary.SetResourceReference(Control.ForegroundProperty, "PanelAccentInk");
            }
            resultQueue = Action("加入队列", "MusicResultQueue", delegate { AddWorkspaceTrack(); });
            resultSave = Action("收藏", "MusicResultSave", SaveWorkspaceTrack);
            kugouRelogin = Action("重新扫码", "MusicKugouRelogin", async delegate { await ShowKugouAccount(true); });
            foreach (var button in new[] { resultPlayAll, resultPlay, resultQueue, resultSave, kugouRelogin }) commands.Children.Add(button);
            workspaceHeading = Text("", 26, "PanelInk");
            workspaceHeading.TextTrimming = TextTrimming.CharacterEllipsis;
            workspaceHeading.FontWeight = FontWeights.SemiBold;
            workspaceHeading.VerticalAlignment = VerticalAlignment.Center;
            summary.Children.Add(workspaceHeading);
            workspaceMessage = Text("", 12, "PanelMuted");
            workspaceMessage.Margin = new Thickness(0, 6, 0, 0);
            workspaceMessage.TextWrapping = TextWrapping.Wrap;
            summary.Children.Add(workspaceMessage);
            summary.Children.Add(commands);
            headline.Children.Add(summary);
            resultsStage.Children.Add(headline);

            var columns = new DockPanel { Margin = new Thickness(12, 0, 14, 0) };
            foreach (var column in new[] { Text("专辑", 12, "PanelMuted"), Text("歌手", 12, "PanelMuted") })
            {
                column.Width = 132;
                DockPanel.SetDock(column, Dock.Right);
                columns.Children.Add(column);
            }
            var songColumn = Text("歌曲", 12, "PanelMuted");
            songColumn.Margin = new Thickness(42, 0, 0, 0);
            columns.Children.Add(songColumn);
            var rule = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 6, 0, 9), Child = columns };
            rule.SetResourceReference(Border.BorderBrushProperty, "PanelLine");
            trackColumns = rule;
            resultsStage.Children.Add(rule);
            Grid.SetRow(rule, 1);
            workspaceTracks = new ListBox { Name = "MusicWorkspaceTracks", Background = Brushes.Transparent, BorderThickness = new Thickness(0), 
                Style = null, ItemContainerStyle = MakeWorkspaceRowStyle(48), ItemTemplate = workspaceTrackTemplate,
                Margin = new Thickness(0, 4, 0, 0) };
            ScrollViewer.SetHorizontalScrollBarVisibility(workspaceTracks, ScrollBarVisibility.Disabled);
            VirtualizingPanel.SetScrollUnit(workspaceTracks, ScrollUnit.Pixel);
            VirtualizingPanel.SetVirtualizationMode(workspaceTracks, VirtualizationMode.Recycling);
            SmoothScroll.Attach(workspaceTracks);
            workspaceTracks.SelectionChanged += delegate { UpdateResultActions(); };
            workspaceTracks.MouseDoubleClick += async delegate(object sender, MouseButtonEventArgs args) {
                if (ItemsControl.ContainerFromElement(workspaceTracks, args.OriginalSource as DependencyObject) != null) await OpenWorkspaceRow();
            };
            workspaceTracks.KeyDown += async delegate(object sender, KeyEventArgs args) {
                if (args.Key == Key.Enter) { args.Handled = true; await OpenWorkspaceRow(); }
            };
            resultsStage.Children.Add(workspaceTracks);
            Grid.SetRow(workspaceTracks, 2);
            Grid.SetColumn(resultsStage, 1);
            Grid.SetRow(resultsStage, 1);
            Children.Add(resultsStage);
            UpdateResultActions();
        }

        private static Style MakeWorkspaceRowStyle(double height)
        {
            var style = new Style(typeof(ListBoxItem), MakeListItemStyle());
            style.Setters.Add(new Setter(MinHeightProperty, height));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(12, 6, 6, 6)));
            return style;
        }

        private static DataTemplate MakeWorkspaceTrackTemplate()
        {
            var row = new FrameworkElementFactory(typeof(DockPanel));
            var artwork = new FrameworkElementFactory(typeof(Border));
            artwork.SetValue(DockPanel.DockProperty, Dock.Left);
            artwork.SetValue(FrameworkElement.WidthProperty, 32.0);
            artwork.SetValue(FrameworkElement.HeightProperty, 32.0);
            artwork.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 10, 0));
            artwork.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            artwork.SetResourceReference(Border.BackgroundProperty, "PanelSelected");
            var layers = new FrameworkElementFactory(typeof(Grid));
            var icon = new FrameworkElementFactory(typeof(TextBlock));
            icon.SetValue(TextBlock.TextProperty, "\uE8D6");
            icon.SetValue(TextBlock.FontFamilyProperty, new FontFamily("Segoe MDL2 Assets"));
            icon.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            icon.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            icon.SetResourceReference(TextBlock.ForegroundProperty, "PanelMuted");
            layers.AppendChild(icon);
            var thumbnail = new FrameworkElementFactory(typeof(PlaylistThumbnail));
            thumbnail.Name = "MusicSongThumbnail";
            layers.AppendChild(thumbnail);
            artwork.AppendChild(layers);
            row.AppendChild(artwork);
            foreach (string name in new[] { "Album", "Artist", "Title" })
            {
                var field = new FrameworkElementFactory(typeof(TextBlock));
                if (name != "Title")
                {
                    field.SetValue(FrameworkElement.WidthProperty, 124.0);
                    field.SetValue(DockPanel.DockProperty, Dock.Right);
                }
                else field.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
                field.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 8, 0));
                field.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
                field.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
                field.SetBinding(TextBlock.TextProperty, new Binding(name));
                field.SetBinding(FrameworkElement.ToolTipProperty, new Binding(name));
                field.SetResourceReference(TextBlock.ForegroundProperty, name == "Title" ? "PanelInk" : "PanelMuted");
                row.AppendChild(field);
            }
            return new DataTemplate(typeof(MusicTrack)) { VisualTree = row };
        }

        private void ShowPlayingStage()
        {
            CancelWorkspaceSearch();
            HideDrawer();
            workspaceRevision++;
            resultsStage.Visibility = Visibility.Collapsed;
            playerStage.Visibility = Visibility.Visible;
            workspacePlaylists.SelectedItem = null;
            nowPlayingAction.SetResourceReference(Control.BackgroundProperty, "PanelSelected");
        }

        private void ShowMusicResults(string heading, string message, MusicPlaylist playlist = null)
        {
            HideDrawer();
            workspaceRevision++;
            playerStage.Visibility = Visibility.Collapsed;
            resultsStage.Visibility = Visibility.Visible;
            nowPlayingAction.ClearValue(Control.BackgroundProperty);
            workspaceHeading.Text = heading;
            workspaceMessage.Text = message;
            displayedPlaylist = playlist;
            playlistArtwork.DataContext = playlist;
            playlistArtwork.Visibility = playlist != null ? Visibility.Visible : Visibility.Collapsed;
            trackColumns.Visibility = Visibility.Visible;
            workspaceTracks.ItemsSource = null;
            workspaceTracks.DisplayMemberPath = "";
            workspaceTracks.ItemTemplate = workspaceTrackTemplate;
            kugouRelogin.Visibility = Visibility.Collapsed;
            resultPlay.Visibility = playlist != null ? Visibility.Collapsed : Visibility.Visible;
            resultPlayAll.Visibility = playlist != null ? Visibility.Visible : Visibility.Collapsed;
            resultQueue.Visibility = resultSave.Visibility = Visibility.Visible;
            UpdateResultActions();
        }

        private void OpenLocalPlaylist(MusicPlaylist playlist)
        {
            CancelWorkspaceSearch();
            Player.Preferences.ActivePlaylistId = playlist.Id;
            ScheduleSave();
            L10n.SetPreserve(workspaceHeading, true);
            ShowMusicResults(playlist.Name, playlist.Tracks.Count == 0 ? "歌单还是空的。" : playlist.Tracks.Count + " 首", playlist: playlist);
            SetWorkspaceTracks(playlist.Tracks.ToList());
        }

        private async Task SearchMusicWorkspace()
        {
            CancelWorkspaceSearch();
            workspacePlaylists.SelectedItem = null;
            L10n.SetPreserve(workspaceHeading, false);
            string query = workspaceInput.Text.Trim();
            if (query.Length == 0) { workspaceInput.Focus(); return; }
            ShowMusicResults("搜索结果", "正在搜索…");
            var request = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            workspaceSearch = request;
            try
            {
                var tracks = await MusicNetwork.Search(WorkspaceProviders[workspaceProvider.SelectedIndex], query, Player.Preferences, request.Token);
                await MusicNetwork.FillNeteaseCovers(tracks, request.Token);
                if (!disposed && workspaceSearch == request)
                {
                    SetWorkspaceTracks(tracks);
                    workspaceMessage.Text = tracks.Count == 0 ? "没有找到匹配的歌曲" : tracks.Count + " 首";
                    if (tracks.Count > 0) workspaceTracks.SelectedIndex = 0;
                }
            }
            catch (OperationCanceledException) { if (!disposed && workspaceSearch == request) workspaceMessage.Text = "搜索超时，请重试。"; }
            catch (Exception error) { if (!disposed && workspaceSearch == request) workspaceMessage.Text = error.Message; }
            finally { if (workspaceSearch == request) workspaceSearch = null; request.Dispose(); }
        }

        private void CancelWorkspaceSearch()
        {
            if (workspaceSearch == null) return;
            var request = workspaceSearch;
            workspaceSearch = null;
            request.Cancel();
        }

        private void UpdateResultActions()
        {
            resultPlay.IsEnabled = resultQueue.IsEnabled = resultSave.IsEnabled = workspaceTracks.SelectedItem is MusicTrack;
            resultPlayAll.IsEnabled = displayedPlaylist != null && workspaceTracks.Items.Count > 0;
        }

        private void SetWorkspaceTracks(System.Collections.Generic.IList<MusicTrack> tracks)
        {
            workspaceTracks.ItemsSource = tracks;
            UpdateResultActions();
        }

        private async Task PlayDisplayedPlaylist()
        {
            if (displayedPlaylist == null) return;
            var tracks = workspaceTracks.Items.OfType<MusicTrack>().ToArray();
            if (tracks.Length == 0) return;
            try { await PlayPlaylist(tracks); }
            catch (Exception error) { SetStatus(error.Message); }
        }

        private async Task OpenWorkspaceRow()
        {
            var playlist = workspaceTracks.SelectedItem as MusicPlaylist;
            if (playlist == null) { await PlayWorkspaceTrack(); return; }
            if (ReferenceEquals(workspacePlaylists.SelectedItem, playlist)) await OpenCloudPlaylist(playlist);
            else workspacePlaylists.SelectedItem = playlist;
        }

        private async Task OpenCloudPlaylist(MusicPlaylist playlist)
        {
            bool qq = qqPlaylists.Contains(playlist);
            bool kugou = kugouPlaylists.Contains(playlist);
            CancelWorkspaceSearch();
            L10n.SetPreserve(workspaceHeading, true);
            ShowMusicResults(playlist.Name, "正在读取歌单…", playlist: playlist);
            int revision = workspaceRevision;
            try
            {
                System.Collections.Generic.List<MusicTrack> tracks;
                if (kugou)
                {
                    using (var request = new CancellationTokenSource(TimeSpan.FromSeconds(45)))
                        tracks = await Player.Preferences.KugouAccount.Tracks(playlist.Id, request.Token);
                }
                else tracks = await (qq ? qqCloud : neteaseCloud).Tracks(playlist.Id);
                if (disposed || revision != workspaceRevision) return;
                SetWorkspaceTracks(tracks);
                workspaceMessage.Text = tracks.Count == 0 ? "歌单还是空的。" : tracks.Count + " 首";
                if (tracks.Count > 0) workspaceTracks.SelectedIndex = 0;
            }
            catch (Exception) { if (!disposed && revision == workspaceRevision) workspaceMessage.Text = kugou ? "无法读取酷狗歌单，请检查登录状态后重试。" : qq ? "无法读取 QQ 音乐歌单。" : "无法读取网易云数据。"; }
        }

        private int AddWorkspaceTrack()
        {
            var track = workspaceTracks.SelectedItem as MusicTrack;
            if (track == null) return -1;
            return Add(MusicLibrary.Copy(track));
        }

        private async Task PlayWorkspaceTrack()
        {
            int index = AddWorkspaceTrack();
            if (index < 0) return;
            SetListeningView(true);
            await Player.Play(index);
        }

        private void SaveWorkspaceTrack()
        {
            var track = workspaceTracks.SelectedItem as MusicTrack;
            if (track == null) return;
            var playlist = Player.Preferences.Playlists.FirstOrDefault(item => item.Id == "favorites") ?? Player.Preferences.Playlists.FirstOrDefault();
            try
            {
                if (playlist == null) playlist = MusicLibrary.Create(Player.Preferences, "我喜欢");
                int added = MusicLibrary.Add(Player.Preferences, playlist, new[] { track });
                if (Save()) workspaceMessage.Text = added == 0 ? "这首歌已经在歌单里。" : "已收藏到「" + playlist.Name + "」。";
                UpdateMusicSidebar();
            }
            catch (Exception error) { workspaceMessage.Text = error.Message; }
        }

        private async Task ShowMusicAccount()
        {
            int provider = workspaceProvider.SelectedIndex;
            if (provider == 2) { await ShowKugouAccount(false); return; }
            bool qq = provider == 1;
            CancelWorkspaceSearch();
            workspacePlaylists.SelectedItem = null;
            L10n.SetPreserve(workspaceHeading, false);
            ShowMusicResults(qq ? "QQ 音乐歌单" : "网易云歌单", qq ? "正在打开 QQ 音乐登录页…" : "正在确认登录…");
            if (qq) trackColumns.Visibility = resultPlay.Visibility = resultQueue.Visibility = resultSave.Visibility = Visibility.Collapsed;
            int revision = workspaceRevision;
            musicAccount.IsEnabled = false;
            bool loadingPlaylists = false;
            try
            {
                if (qq && qqCloud == null) qqCloud = new MusicCloudWeb(Window.GetWindow(this) ?? owner, true);
                if (!qq && neteaseCloud == null) neteaseCloud = new MusicCloudWeb(owner);
                var connection = qq ? qqCloud : neteaseCloud;
                Tuple<string, string> account = null;
                if (qq)
                {
                    account = await connection.SignIn();
                }
                else
                {
                    for (int attempt = 0; attempt < 4 && !disposed; attempt++)
                    {
                        account = await connection.ProfileUser();
                        if (account != null || attempt == 3) break;
                        await Task.Delay(700);
                    }
                    if (!disposed && account == null) account = await connection.SignIn();
                }
                if (disposed) return;
                if (account == null)
                {
                    if (qq) { qqAccount = null; Player.Preferences.QqWebResolver = null; qqPlaylists = new MusicPlaylist[0]; }
                    else { neteaseAccount = null; neteasePlaylists = new MusicPlaylist[0]; }
                    UpdateAccountCaption();
                    UpdateMusicSidebar();
                    if (workspaceRevision == revision) workspaceMessage.Text = qq ? "点击「账号」可重新打开 QQ 音乐登录页。" : "扫码登录后可查看网易云歌单。";
                    return;
                }
                loadingPlaylists = true;
                if (workspaceRevision == revision) workspaceMessage.Text = "正在读取歌单…";
                var playlists = await connection.Playlists(account.Item1);
                if (disposed) return;
                if (qq)
                {
                    qqAccount = account;
                    qqPlaylists = playlists;
                    Player.Preferences.QqWebResolver = connection.ResolveQq;
                }
                else
                {
                    neteaseAccount = account;
                    neteasePlaylists = playlists;
                }
                UpdateAccountCaption();
                UpdateMusicSidebar();
                if (workspaceProvider.SelectedIndex != provider || workspaceRevision != revision) return;
                ShowAccountPlaylists(playlists);
            }
            catch (Exception error)
            {
                if (disposed) return;
                if (qq)
                {
                    if (qqCloud != null) { qqCloud.Dispose(); qqCloud = null; }
                    qqAccount = null;
                    qqPlaylists = new MusicPlaylist[0];
                    Player.Preferences.QqWebResolver = null;
                    UpdateMusicSidebar();
                    UpdateAccountCaption();
                }
                else if (neteaseCloud != null) { neteaseCloud.Dispose(); neteaseCloud = null; }
                if (workspaceRevision == revision)
                {
                    if (!qq) workspaceMessage.Text = "无法读取网易云数据。请确认已安装 Microsoft Edge WebView2 运行时。";
                    else if (error is Microsoft.Web.WebView2.Core.WebView2RuntimeNotFoundException)
                        workspaceMessage.Text = "请安装 Microsoft Edge WebView2 运行时后重试 QQ 音乐登录。";
                    else workspaceMessage.Text = loadingPlaylists ? "无法读取 QQ 音乐歌单。" : "无法打开 QQ 音乐登录页，请检查网络后重试。";
                }
            }
            finally { if (!disposed) musicAccount.IsEnabled = true; }
        }

        private void ShowAccountPlaylists(MusicPlaylist[] playlists)
        {
            workspaceTracks.ItemTemplate = workspacePlaylistTemplate;
            trackColumns.Visibility = Visibility.Collapsed;
            L10n.SetPreserve(workspaceTracks, true);
            workspaceTracks.ItemsSource = playlists;
            workspaceMessage.Text = playlists.Length > 0 ? "双击歌单查看歌曲" : "这个账号还没有歌单";
            resultPlay.Visibility = resultQueue.Visibility = resultSave.Visibility = Visibility.Collapsed;
        }

        private void UpdateAccountCaption()
        {
            if (workspaceProvider.SelectedIndex == 2 && kugouAccount == null)
            {
                var session = Player.Preferences.KugouAccount.SavedSession();
                if (session != null) kugouAccount = Tuple.Create(session.Id, session.Name);
            }
            var account = workspaceProvider.SelectedIndex == 0 ? neteaseAccount : workspaceProvider.SelectedIndex == 1 ? qqAccount : kugouAccount;
            string nickname = account == null ? "" : account.Item2;
            if (nickname.Length > 10) nickname = nickname.Substring(0, 9) + "…";
            L10n.SetPreserve(musicAccount, nickname.Length != 0);
            musicAccount.Content = nickname.Length != 0 ? nickname : account != null ? "已登录" : "账号";
        }

    }
}
