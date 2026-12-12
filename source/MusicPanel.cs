using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Windows.Markup;
using Microsoft.Win32;

namespace RainStrap
{
    internal sealed partial class MusicPanel : Grid
    {
        internal event Action BackRequested;
        internal event Action StandaloneRequested;
        internal event Action ShortcutChanged;
        internal event Action<bool> ShortcutEditingChanged;
        internal readonly MusicPlayer Player;
        private readonly string folder;
        private readonly Window owner;
        private readonly TextBlock title, artist, status, elapsed, total, queueCount;
        private readonly Button play, mode;
        private readonly Button back;
        private readonly Slider progress, volume;
        private readonly Grid coverHost;
        private readonly Image cover;
        private readonly Viewbox coverFallback;
        private readonly Grid vinylDisc;
        private readonly RotateTransform vinylRotation = new RotateTransform();
        private bool vinylMoving;
        private readonly TextBlock[] lyricRows = new TextBlock[7];
        private readonly MusicLyricStage lyricStage;
        private readonly Border drawer;
        private readonly StackPanel drawerContent;
        private readonly ListBox list;
        private readonly DispatcherTimer timer, saveTimer, checkpointTimer, noticeTimer;
        private readonly Border musicNotice;
        private CancellationTokenSource searchCancellation, coverCancellation;
        private string coverKey = "";
        private MusicTrack lyricTrack;
        private int lyricIndex = Int32.MinValue;
        private bool active, disposed, updating, seeking, showingQueue = true, storeBlocked;
        private readonly Style buttonStyle;

        internal MusicPanel(Window parent, string dataFolder, MusicPreferences fixture)
        {
            Name = "MusicPage"; owner = parent; folder = dataFolder;
            MusicPreferences prefs;
            string loadError = "";
            try { prefs = fixture ?? MusicStore.Load(folder); }
            catch (Exception error) { prefs = new MusicPreferences(); loadError = "音乐设置未载入：" + error.Message + " 原文件已保留，本次不会覆盖。"; storeBlocked = true; }
            prefs.Cookies = new MusicCookieStore(folder);
            prefs.KugouAccount = new MusicKugou(folder);
            Player = new MusicPlayer(prefs);
            buttonStyle = MakeButtonStyle();
            var sliderStyle = MakeSliderStyle();
            Resources[typeof(TextBlock)] = new Style(typeof(TextBlock));
            // Share the launcher's existing glass, image/video and theme background layers.
            Background = Brushes.Transparent;
            ClipToBounds = true;
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(66) });
            RowDefinitions.Add(new RowDefinition());
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(108) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(232) });
            ColumnDefinitions.Add(new ColumnDefinition());
            back = Action("返回", "MusicBack", delegate { if (BackRequested != null) BackRequested(); });
            musicHeader = BuildMusicHeader();
            Children.Add(musicHeader);
            Grid.SetColumnSpan(musicHeader, 2);
            musicSidebar = BuildMusicSidebar();
            Children.Add(musicSidebar);
            Grid.SetRow(musicSidebar, 1);

            var body = new Grid { Margin = new Thickness(24, 14, 22, 14) };
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.95, GridUnitType.Star) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.05, GridUnitType.Star) });
            playerStage = body;
            var album = new Grid { Margin = new Thickness(8, 6, 28, 4) };
            var artwork = new Grid { Name = "MusicAlbumArt", Width = 352, Height = 284 };
            var disc = new Grid { Name = "MusicVinyl", Width = 256, Height = 256, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(88, 14, 0, 0) };
            vinylDisc = disc; disc.RenderTransformOrigin = new Point(0.5, 0.5); disc.RenderTransform = vinylRotation;
            disc.Children.Add(new Ellipse { Fill = new RadialGradientBrush(Color.FromRgb(43, 44, 47), Color.FromRgb(15, 16, 18)), Stroke = Brush("#55565A"), StrokeThickness = 1 });
            for (int i = 0; i < 32; i++) disc.Children.Add(new Ellipse { Width = 246 - i * 4.6, Height = 246 - i * 4.6, Stroke = Brush(i % 3 == 0 ? "#414246" : "#292A2D"), StrokeThickness = 0.6 });
            var sheen = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            sheen.GradientStops.Add(new GradientStop(Colors.Transparent, 0.22)); sheen.GradientStops.Add(new GradientStop(Color.FromArgb(46, 245, 245, 245), 0.42)); sheen.GradientStops.Add(new GradientStop(Colors.Transparent, 0.56)); sheen.GradientStops.Add(new GradientStop(Color.FromArgb(24, 245, 245, 245), 0.81)); sheen.Freeze();
            disc.Children.Add(new Ellipse { Fill = sheen });
            var recordLabel = new Ellipse { Width = 76, Height = 76 }; recordLabel.SetResourceReference(Shape.FillProperty, "PanelAccent"); disc.Children.Add(recordLabel);
            disc.Children.Add(new Ellipse { Width = 9, Height = 9, Fill = Brush("#18191B"), Stroke = Brush("#9A9B9D"), StrokeThickness = 1 });
            artwork.Children.Add(disc);
            coverHost = new Grid { Name = "MusicCoverHost", Width = 264, Height = 264, ClipToBounds = true, UseLayoutRounding = true, SnapsToDevicePixels = true };
            var coverMask = new DrawingBrush(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(0, 0, 264, 264), 7, 7))) { Stretch = Stretch.Fill };
            coverMask.Freeze(); coverHost.OpacityMask = coverMask;
            coverHost.SetResourceReference(Panel.BackgroundProperty, "PanelAccent");
            coverFallback = new Viewbox { Child = DefaultArt(), Stretch = Stretch.Uniform }; coverHost.Children.Add(coverFallback);
            cover = new Image { Name = "MusicCoverImage", Width = 264, Height = 264, Stretch = Stretch.UniformToFill, SnapsToDevicePixels = true }; RenderOptions.SetBitmapScalingMode(cover, BitmapScalingMode.HighQuality); coverHost.Children.Add(cover);
            var coverShadow = new Border { Width = 264, Height = 264, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(4, 10, 0, 0), CornerRadius = new CornerRadius(7), Background = Brush("#28344A"), IsHitTestVisible = false,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 13, ShadowDepth = 4, Opacity = 0.16, Color = Colors.Black, RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance } };
            artwork.Children.Add(coverShadow);
            var coverPlate = new Border { Name = "MusicCoverPlate", Width = 264, Height = 264, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(4, 10, 0, 0), CornerRadius = new CornerRadius(7), Child = coverHost };
            Panel.SetZIndex(coverPlate, 1); artwork.Children.Add(coverPlate);
            albumView = new Viewbox { Child = artwork, Stretch = Stretch.Uniform, MaxWidth = 352, MaxHeight = 284, Margin = new Thickness(0, 6, 0, 14) };
            album.Children.Add(albumView);
            var lyrics = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var metadata = new StackPanel { Margin = new Thickness(14, 10, 10, 10) };
            title = Text("暂无歌曲", 24, "PanelInk"); title.Name = "MusicTitle"; title.FontWeight = FontWeights.SemiBold; title.TextTrimming = TextTrimming.CharacterEllipsis;
            artist = Text("导入歌曲，或在音乐库寻找喜欢的声音", 12, "PanelMuted"); artist.Margin = new Thickness(0, 9, 0, 0); artist.TextTrimming = TextTrimming.CharacterEllipsis;
            metadata.Children.Add(title); metadata.Children.Add(artist);
            DockPanel.SetDock(metadata, Dock.Top); lyrics.Children.Add(metadata); body.Children.Add(album);

            lyricStage = new MusicLyricStage();
            for (int i = 0; i < lyricRows.Length; i++) lyricRows[i] = lyricStage.Rows[i];
            lyricStage.SeekRequested += delegate(double time) { Player.Seek(time - prefs.LyricOffset); UpdateTime(true); };
            lyricStage.BrowseEnded += delegate { UpdateTime(true); };
            lyrics.Children.Add(lyricStage); body.Children.Add(lyrics); Grid.SetColumn(lyrics, 1);
            Children.Add(body); Grid.SetRow(body, 1); Grid.SetColumn(body, 1);
            BuildListeningView();

            var footer = new Grid { Margin = new Thickness(20, 0, 20, 18) };
            footer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
            footer.RowDefinitions.Add(new RowDefinition());
            var seekRow = new Grid(); seekRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) }); seekRow.ColumnDefinitions.Add(new ColumnDefinition()); seekRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
            elapsed = Text("00:00", 10, "PanelMuted"); elapsed.VerticalAlignment = VerticalAlignment.Center;
            total = Text("00:00", 10, "PanelMuted"); total.TextAlignment = TextAlignment.Right; total.VerticalAlignment = VerticalAlignment.Center;
            progress = new LocalizedSlider { Name = "MusicProgress", Minimum = 0, Maximum = 1, Value = 0, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0), IsMoveToPointEnabled = true, ToolTip = "播放进度", Style = sliderStyle };
            progress.PreviewMouseLeftButtonDown += delegate { seeking = true; };
            progress.PreviewMouseLeftButtonUp += delegate { if (seeking) { Player.Seek(progress.Value); seeking = false; UpdateTime(true); } };
            progress.LostMouseCapture += delegate { if (seeking) { Player.Seek(progress.Value); seeking = false; } };
            progress.ValueChanged += delegate { if (!updating && !seeking) { Player.Seek(progress.Value); UpdateTime(true); } };
            seekRow.Children.Add(elapsed); seekRow.Children.Add(progress); seekRow.Children.Add(total); Grid.SetColumn(progress, 1); Grid.SetColumn(total, 2); footer.Children.Add(seekRow);
            var controls = new Grid(); controls.ColumnDefinitions.Add(new ColumnDefinition()); controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); controls.ColumnDefinitions.Add(new ColumnDefinition());
            var left = new DockPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch };
            left.Children.Add(BuildTrackBadge());
            mode = Action(prefs.Mode, "MusicMode", delegate { string[] modes = { "顺序", "单曲循环", "随机" }; prefs.Mode = modes[(System.Array.IndexOf(modes, prefs.Mode) + 1) % 3]; mode.Content = prefs.Mode; ScheduleSave(); });
            queueCount = Text("0 首", 11, "PanelMuted"); controls.Children.Add(left);
            var transport = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            transport.Children.Add(Glyph("\uE892", "上一首", "MusicPrevious", async delegate { await Player.Move(-1); }));
            play = Glyph("\uE768", "播放 / 暂停", "MusicPlay", async delegate { await Player.Toggle(); }); play.Width = 52; play.Height = 44; play.SetResourceReference(Control.BackgroundProperty, "PanelPrimary"); play.SetResourceReference(Control.ForegroundProperty, "PanelAccentInk"); play.Margin = new Thickness(16, 0, 16, 0); transport.Children.Add(play);
            transport.Children.Add(Glyph("\uE893", "下一首", "MusicNext", async delegate { await Player.Move(1); })); controls.Children.Add(transport); Grid.SetColumn(transport, 1);
            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            right.Children.Add(mode);
            right.Children.Add(Action("歌词", "MusicDesktopLyrics", ShowDesktopLyrics));
            right.Children.Add(Action("列表", "MusicQueue", ShowQueue));
            volume = new LocalizedSlider { Name = "MusicVolume", Width = 106, Minimum = 0, Maximum = 100, Value = prefs.Volume,
                SmallChange = 1, LargeChange = 5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), Style = sliderStyle, ToolTip = "音量" };
            volume.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs args) {
                volume.Focus();
                volume.CaptureMouse();
                SetVolumeFromPointer(args.GetPosition(volume).X);
                args.Handled = true;
            };
            volume.PreviewMouseMove += delegate(object sender, MouseEventArgs args) {
                if (volume.IsMouseCaptured && args.LeftButton == MouseButtonState.Pressed) SetVolumeFromPointer(args.GetPosition(volume).X);
            };
            volume.PreviewMouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs args) {
                if (!volume.IsMouseCaptured) return;
                SetVolumeFromPointer(args.GetPosition(volume).X);
                volume.ReleaseMouseCapture();
                args.Handled = true;
            };
            volume.ValueChanged += delegate { Player.Volume(volume.Value); volume.ToolTip = "音量 " + (int)volume.Value + "%"; ScheduleSave(); }; right.Children.Add(volume); controls.Children.Add(right); Grid.SetColumn(right, 2); footer.Children.Add(controls); Grid.SetRow(controls, 1);
            AddMusicFooter(footer);
            status = Text("", 12, "PanelInk");
            status.Name = "MusicStatus";
            status.TextWrapping = TextWrapping.Wrap;
            musicNotice = new Border { Child = status, CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 9, 14, 9),
                Margin = new Thickness(18, 0, 18, 10), MaxWidth = 480, VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Center, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            musicNotice.SetResourceReference(Border.BackgroundProperty, "PanelPopup");
            Children.Add(musicNotice);
            Grid.SetRow(musicNotice, 1);
            Grid.SetColumnSpan(musicNotice, 2);
            Panel.SetZIndex(musicNotice, 19);
            noticeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            noticeTimer.Tick += delegate { noticeTimer.Stop(); musicNotice.Visibility = Visibility.Collapsed; };

            drawerContent = new StackPanel();
            var drawerScroll = new ScrollViewer { Content = drawerContent, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            SmoothScroll.Attach(drawerScroll); DropDownScrollGuard.Attach(drawerScroll, owner);
            drawer = new Border { Name = "MusicDrawer", BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Width = 490, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12, 64, 12, 12), Padding = new Thickness(22), Visibility = Visibility.Collapsed, Child = drawerScroll };
            drawer.SetResourceReference(Border.BackgroundProperty, "PanelPopup"); drawer.SetResourceReference(Border.BorderBrushProperty, "PanelLine");
            Children.Add(drawer); Grid.SetColumn(drawer, 1); Grid.SetRow(drawer, 1); drawer.Margin = new Thickness(12, 4, 20, 8); Panel.SetZIndex(drawer, 10);
            list = new ListBox { Name = "MusicTrackList", Height = 230, Background = Brushes.Transparent, BorderThickness = new Thickness(0), FontSize = 13, Margin = new Thickness(0, 12, 0, 8), HorizontalContentAlignment = HorizontalAlignment.Stretch, Style = null };
            list.SetResourceReference(Control.ForegroundProperty, "PanelInk"); list.ItemContainerStyle = MakeListItemStyle();
            ScrollViewer.SetCanContentScroll(list, false); SmoothScroll.Attach(list);
            var itemTemplate = new DataTemplate(typeof(MusicTrack)); var itemStack = new FrameworkElementFactory(typeof(StackPanel));
            var nameText = new FrameworkElementFactory(typeof(TextBlock)); nameText.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Title")); nameText.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis); nameText.SetResourceReference(TextBlock.ForegroundProperty, "PanelInk"); itemStack.AppendChild(nameText);
            var artistText = new FrameworkElementFactory(typeof(LocalizedTextBlock)); artistText.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("SourceCaption")); artistText.SetResourceReference(TextBlock.ForegroundProperty, "PanelMuted"); artistText.SetValue(TextBlock.FontSizeProperty, 11.0); artistText.SetValue(TextBlock.MarginProperty, new Thickness(0, 5, 0, 0)); itemStack.AppendChild(artistText); itemTemplate.VisualTree = itemStack; list.ItemTemplate = itemTemplate;
            list.MouseDoubleClick += async delegate { var track = list.SelectedItem as MusicTrack; if (track == null) return; int index = Add(track); if (index >= 0) { HideDrawer(); await Player.Play(index); } };
            BuildMusicResults();
            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) }; timer.Tick += delegate { UpdateTime(false); };
            saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) }; saveTimer.Tick += delegate { saveTimer.Stop(); Save(); };
            checkpointTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(10) }; checkpointTimer.Tick += delegate { if (Player.Playing && Player.Preferences.RememberPlayback) Save(); };
            Player.Changed += PlayerChanged;
            Player.Message += delegate(string message) {
                if (message.StartsWith("正在播放 · ", StringComparison.Ordinal) || message == "已暂停" ||
                    message == "正在获取歌曲与歌词…" || message == "队列播放完毕") return;
                SetStatus(message);
            };
            Desktop = new DesktopLyricController(owner, Player, ScheduleSave, fixture != null);
            PlayerChanged(); UpdateTime(true);
            if (loadError.Length > 0) SetStatus(loadError);
        }

        private static Brush Brush(string value) { var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(value); brush.Freeze(); return brush; }
        private void SetVolumeFromPointer(double horizontal)
        {
            var track = volume.Template.FindName("PART_Track", volume) as Track;
            if (track == null || track.ActualWidth <= 0) return;
            double thumb = track.Thumb == null ? 0 : track.Thumb.ActualWidth / 2;
            double length = track.ActualWidth - 2 * thumb;
            if (length <= 0) return;
            var origin = track.TranslatePoint(new Point(), volume);
            volume.Value = Math.Round(Math.Max(0, Math.Min(1, (horizontal - origin.X - thumb) / length)) * volume.Maximum);
        }
        private TextBlock Text(string value, double size, string color)
        { var text = new LocalizedTextBlock { Text = value, FontSize = size }; text.SetResourceReference(TextBlock.ForegroundProperty, color); return text; }
        private static Style MakeSliderStyle()
        {
            return (Style)XamlReader.Parse(@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type Slider}'>
              <Setter Property='Height' Value='24'/><Setter Property='Cursor' Value='Hand'/>
              <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='{x:Type Slider}'><Grid Background='Transparent'>
                <Track x:Name='PART_Track' Minimum='{TemplateBinding Minimum}' Maximum='{TemplateBinding Maximum}' Value='{TemplateBinding Value}' Orientation='Horizontal'>
                  <Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Height='3' Background='{DynamicResource PanelAccent}' CornerRadius='2'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
                  <Track.Thumb><Thumb Width='10' Height='10'><Thumb.Template><ControlTemplate TargetType='Thumb'><Ellipse Fill='{DynamicResource PanelPrimary}'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
                  <Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Height='3' Background='{DynamicResource PanelLine}' CornerRadius='2'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
                </Track>
              </Grid><ControlTemplate.Triggers><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.35'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
            </Style>");
        }
        private Style MakeButtonStyle()
        {
            var style = new Style(typeof(Button)); style.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("PanelButtonInk"))); style.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("PanelButton"))); style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0))); style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(12, 8, 12, 8))); style.Setters.Add(new Setter(Control.FontSizeProperty, 12.0)); style.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            var template = new ControlTemplate(typeof(Button)); var border = new FrameworkElementFactory(typeof(Border)); border.Name = "Surface"; border.SetResourceReference(Border.CornerRadiusProperty, "ControlRadius"); border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            var content = new FrameworkElementFactory(typeof(ContentPresenter)); content.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty)); content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center); content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center); border.AppendChild(content); template.VisualTree = border;
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true }; hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.80)); template.Triggers.Add(hover);
            var pressed = new Trigger { Property = Button.IsPressedProperty, Value = true }; pressed.Setters.Add(new Setter(UIElement.OpacityProperty, 0.65)); template.Triggers.Add(pressed); style.Setters.Add(new Setter(Control.TemplateProperty, template)); return style;
        }
        private Button Action(string text, string name, Action action) { var button = new LocalizedButton { Name = name, Content = text, Style = buttonStyle, Margin = new Thickness(2), VerticalAlignment = VerticalAlignment.Center }; button.Click += delegate { action(); }; return button; }
        private Button Glyph(string glyph, string tooltip, string name, Action action) { var button = Action(glyph, name, action); button.FontFamily = new FontFamily("Segoe MDL2 Assets"); button.FontSize = 18; button.ToolTip = tooltip; return button; }
        private TextBox Input(string value, string name)
        {
            var box = new LocalizedTextBox { Name = name, Text = value, MaxLength = 8192, Height = 40, Padding = new Thickness(11, 0, 11, 0), BorderThickness = new Thickness(1), FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 0, 12), Style = null };
            box.SetResourceReference(Control.BackgroundProperty, "PanelInput"); box.SetResourceReference(Control.ForegroundProperty, "PanelInk"); box.SetResourceReference(TextBox.CaretBrushProperty, "PanelInk"); box.SetResourceReference(Control.BorderBrushProperty, "PanelLine");
            box.Template = (ControlTemplate)XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='TextBox'><Border CornerRadius='{DynamicResource ControlRadius}' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' Padding='{TemplateBinding Padding}'><ScrollViewer x:Name='PART_ContentHost' VerticalAlignment='Center'/></Border></ControlTemplate>");
            return box;
        }
        private static Style MakeComboStyle()
        {
            return (Style)XamlReader.Parse(@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ComboBox'>
              <Setter Property='Foreground' Value='{DynamicResource PanelInk}'/><Setter Property='Background' Value='{DynamicResource PanelInput}'/>
              <Setter Property='ItemContainerStyle'><Setter.Value><Style TargetType='ComboBoxItem'><Setter Property='Foreground' Value='{DynamicResource PanelInk}'/><Setter Property='Padding' Value='12,9'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBoxItem'><Border x:Name='Row' CornerRadius='7' Background='Transparent' Padding='{TemplateBinding Padding}'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Row' Property='Background' Value='{DynamicResource PanelHover}'/></Trigger><Trigger Property='IsSelected' Value='True'><Setter TargetName='Row' Property='Background' Value='{DynamicResource PanelSelected}'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style></Setter.Value></Setter>
              <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBox'><Grid>
                <ToggleButton Focusable='False' IsChecked='{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}'><ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border CornerRadius='{DynamicResource ControlRadius}' Background='{DynamicResource PanelInput}' BorderBrush='{DynamicResource PanelLine}' BorderThickness='1'/></ControlTemplate></ToggleButton.Template></ToggleButton>
                <ContentPresenter Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}' IsHitTestVisible='False' Margin='12,0,32,0' VerticalAlignment='Center'/>
                <TextBlock Text='⌄' Foreground='{DynamicResource PanelMuted}' HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,13,0' IsHitTestVisible='False'/>
                <Popup x:Name='PART_Popup' Placement='Bottom' IsOpen='{TemplateBinding IsDropDownOpen}' AllowsTransparency='True' Focusable='False'><Border Background='{DynamicResource PanelPopup}' BorderBrush='{DynamicResource PanelLine}' BorderThickness='1' CornerRadius='{DynamicResource ControlRadius}' Padding='5' MinWidth='{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}' Margin='0,5,0,0'><ScrollViewer MaxHeight='240'><ItemsPresenter/></ScrollViewer></Border></Popup>
              </Grid></ControlTemplate></Setter.Value></Setter>
            </Style>");
        }
        private static Style MakeListItemStyle()
        {
            return (Style)XamlReader.Parse(@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ListBoxItem'>
              <Setter Property='Foreground' Value='{DynamicResource PanelInk}'/><Setter Property='Padding' Value='10,12,8,12'/><Setter Property='HorizontalContentAlignment' Value='Stretch'/>
              <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'><Border x:Name='Row' Background='Transparent' CornerRadius='{DynamicResource ControlRadius}' Padding='{TemplateBinding Padding}'><ContentPresenter Content='{TemplateBinding Content}' ContentTemplate='{TemplateBinding ContentTemplate}'/></Border><ControlTemplate.Triggers>
                <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Row' Property='Background' Value='{DynamicResource PanelHover}'/></Trigger>
                <Trigger Property='IsSelected' Value='True'><Setter TargetName='Row' Property='Background' Value='{DynamicResource PanelSelected}'/></Trigger>
              </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
            </Style>");
        }
        private UIElement DefaultArt()
        {
            var canvas = new Canvas { Width = 208, Height = 208 };
            var cloud = new System.Windows.Shapes.Path { Data = Geometry.Parse("M 46,110 C 21,110 21,76 48,73 C 50,40 99,34 113,63 C 145,48 176,75 161,99 C 183,112 167,139 146,133 L 63,133 C 48,133 39,121 46,110 Z"), Opacity = 0.9 }; cloud.SetResourceReference(Shape.FillProperty, "PanelAccentInk"); canvas.Children.Add(cloud);
            for (int i = 0; i < 3; i++) { var rain = new System.Windows.Shapes.Path { Data = Geometry.Parse("M " + (73 + i * 28) + ",146 l -9,20"), Opacity = 0.6, StrokeThickness = 5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round }; rain.SetResourceReference(Shape.StrokeProperty, "PanelAccentInk"); canvas.Children.Add(rain); }
            return canvas;
        }
        private void SetStatus(string value)
        {
            if (disposed) return;
            status.Text = value;
            noticeTimer.Stop();
            musicNotice.Visibility = String.IsNullOrWhiteSpace(value) ? Visibility.Collapsed : Visibility.Visible;
            if (musicNotice.Visibility == Visibility.Visible) noticeTimer.Start();
        }
        private Window HostWindow { get { return Window.GetWindow(this) ?? owner; } }
        internal Action BeginGameDrag;
        internal IntPtr GameWindowHandle;
        private sealed class MusicDialogOwner : System.Windows.Forms.IWin32Window { internal IntPtr Window; public IntPtr Handle { get { return Window; } } }
        private string[] ChooseMusicFiles(OpenFileDialog dialog)
        {
            if (GameWindowHandle == IntPtr.Zero) return dialog.ShowDialog(HostWindow) == true ? dialog.FileNames : new string[0];
            using (var picker = new System.Windows.Forms.OpenFileDialog { Filter = dialog.Filter, Title = dialog.Title, Multiselect = dialog.Multiselect, CheckFileExists = true }) {
                return picker.ShowDialog(new MusicDialogOwner { Window = GameWindowHandle }) == System.Windows.Forms.DialogResult.OK ? picker.FileNames : new string[0];
            }
        }
        internal void SetStandalone(bool standalone) { HideDrawer(); back.Visibility = standalone ? Visibility.Collapsed : Visibility.Visible; }
        internal void SetActive(bool value) { active = value && !disposed; if (active) { UpdateTime(true); if (Player.Playing) timer.Start(); } else { ClearCookieDraft(); timer.Stop(); lyricStage.StopMotion(); DropDownScrollGuard.Close(drawer); workspaceProvider.IsDropDownOpen = false; } UpdateVinylMotion(); UpdateListeningCaption(); }
        internal bool VisualUpdatesActive { get { return timer.IsEnabled; } }
        private void PlayerChanged()
        {
            if (disposed) return;
            var track = Player.Current; L10n.SetPreserve(title, track != null); L10n.SetPreserve(artist, track != null); title.Text = track == null ? "暂无歌曲" : track.Title; artist.Text = track == null ? "" : track.Artist + (String.IsNullOrEmpty(track.Album) ? "" : " / " + track.Album);
            if (!ReferenceEquals(lyricTrack, track) || Player.Loading) lyricStage.EndBrowse(false);
            lyricTrack = track;
            UpdateTrackBadge(track);
            play.Content = Player.Loading ? "\uE895" : Player.Playing ? "\uE769" : "\uE768";
            queueCount.Text = Player.Preferences.Queue.Count + " 首";
            if (active && Player.Playing) timer.Start(); else timer.Stop();
            UpdateVinylMotion();
            if (Player.Playing && Player.Preferences.RememberPlayback) checkpointTimer.Start(); else checkpointTimer.Stop();
            lyricIndex = Int32.MinValue; UpdateTime(true); LoadCover(track); if (showingQueue && drawer.Visibility == Visibility.Visible) RefreshQueue(); ScheduleSave();
        }
        private async void LoadCover(MusicTrack track)
        {
            string key = track == null ? "" : !String.IsNullOrWhiteSpace(track.CoverFile) ? track.CoverFile : track.Cover;
            if (coverKey == key) return; coverKey = key;
            if (coverCancellation != null) { coverCancellation.Cancel(); coverCancellation = null; }
            cover.Source = badgeCover.Source = null; coverFallback.Visibility = Visibility.Visible;
            RefreshListeningPalette();
            if (String.IsNullOrWhiteSpace(key)) return;
            var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15)); coverCancellation = cancellation;
            try {
                byte[] data;
                if (File.Exists(key)) { if (new FileInfo(key).Length > 5242880) return; data = File.ReadAllBytes(key); }
                else data = await MusicNetwork.Bytes(MusicAddress.Media(key), cancellation.Token, 5242880);
                if (disposed || cancellation.IsCancellationRequested || coverKey != key) return;
                using (var memory = new MemoryStream(data)) { var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.DecodePixelWidth = 420; image.StreamSource = memory; image.EndInit(); image.Freeze(); cover.Source = badgeCover.Source = image; coverFallback.Visibility = Visibility.Collapsed; }
                RefreshListeningPalette();
            } catch (Exception) { /* Optional cover failures must not stop the audio. */ }
            finally { if (coverCancellation == cancellation) coverCancellation = null; cancellation.Dispose(); }
        }
        private static string Clock(double value) { var time = TimeSpan.FromSeconds(Math.Max(0, value)); return (int)time.TotalMinutes + ":" + time.Seconds.ToString("00"); }
        internal void UpdateTime(bool force)
        {
            if (disposed) return;
            if (force && Desktop != null) Desktop.Refresh(false);
            double duration = Player.Duration, position = Player.Position;
            updating = true; progress.Maximum = duration > 0 ? duration : 1; progress.IsEnabled = duration > 0;
            if (!seeking) progress.Value = Math.Min(progress.Maximum, position); elapsed.Text = Clock(seeking ? progress.Value : position); total.Text = Clock(duration); updating = false;
            int index = MusicLyrics.Find(Player.Lyrics, position + Player.Preferences.LyricOffset);
            if (index == lyricIndex && !force) { lyricStage.UpdateWords(position + Player.Preferences.LyricOffset, Player.Duration); return; }
            bool animate = lyricIndex != Int32.MinValue && active && Player.Playing && !force; lyricIndex = index;
            lyricStage.ShowLines(Player.Lyrics, index, position + Player.Preferences.LyricOffset, Player.Duration, animate);
            if (Player.Lyrics.Count == 0) { lyricRows[3].Text = Player.Loading ? "正在寻找这一首的歌词…" : Player.Current == null ? "搜索歌曲，或打开左侧歌单" : "暂时没有同步歌词"; lyricRows[4].Text = Player.Current == null ? "" : "可在播放列表导入 LRC 歌词"; }
            else if (index < 0) { lyricRows[2].Text = "前奏 · 等待歌词"; }
            if (Player.Lyrics.Count == 0) lyricStage.Recenter(false, 0);
        }
        private void UpdateVinylMotion()
        {
            bool moving = active && !disposed && Player.Playing;
            if (vinylMoving == moving) return;
            double angle = vinylRotation.Angle % 360;
            vinylRotation.BeginAnimation(RotateTransform.AngleProperty, null); vinylRotation.Angle = angle; vinylMoving = moving;
            if (!moving) { vinylDisc.CacheMode = null; return; }
            vinylDisc.CacheMode = new BitmapCache { EnableClearType = false };
            var spin = new DoubleAnimation(angle, angle + 360, TimeSpan.FromSeconds(24)) { RepeatBehavior = RepeatBehavior.Forever };
            Timeline.SetDesiredFrameRate(spin, 30); vinylRotation.BeginAnimation(RotateTransform.AngleProperty, spin);
        }
        private void ScheduleSave() { if (disposed || saveTimer == null || storeBlocked) return; saveTimer.Stop(); saveTimer.Start(); }
        private bool Save() { if (storeBlocked) return false; try { Player.CaptureMemory(); MusicStore.Save(Player.Preferences, folder); return true; } catch (Exception error) { SetStatus("音乐设置未保存：" + error.Message); return false; } }
        internal int Add(MusicTrack track)
        {
            int existing = Player.Preferences.Queue.FindIndex(song => song.Key.Equals(track.Key, StringComparison.OrdinalIgnoreCase)); if (existing >= 0) return existing;
            if (Player.Preferences.Queue.Count >= 500) { SetStatus("队列最多保存 500 首，请先移除部分歌曲。"); return -1; }
            Player.Preferences.Queue.Add(track); PlayerChanged(); return Player.Preferences.Queue.Count - 1;
        }
        private void Import()
        {
            var dialog = new OpenFileDialog { Filter = L10n.T("音频文件|*.mp3;*.flac;*.wav;*.m4a;*.aac;*.wma"), Multiselect = true, Title = "导入本地音乐（自动寻找同名 LRC 和封面）" };
            string[] files = ChooseMusicFiles(dialog); if (files.Length == 0) return;
            int added = 0; foreach (string path in files) { try { if (Add(MusicTrack.Local(path)) >= 0) added++; } catch (Exception error) { SetStatus(error.Message); } }
            SetStatus("已导入 " + added + " 首，点击播放或在列表双击歌曲。解码能力取决于 Windows 媒体组件。"); ShowQueue();
        }
        private void OpenDrawer(string heading)
        {
            ClearCookieDraft(); cookieDraft = null;
            DropDownScrollGuard.Close(drawer);
            if (searchCancellation != null) { searchCancellation.Cancel(); searchCancellation = null; }
            // Detach shared list from its previous drawer before rebuilding it.
            var oldParent = list.Parent as Panel; if (oldParent != null) oldParent.Children.Remove(list);
            drawerContent.Children.Clear();
            var scroll = drawer.Child as ScrollViewer; if (scroll != null) { SmoothScroll.Stop(scroll); scroll.ScrollToTop(); }
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var close = Action("×", "MusicDrawerClose", HideDrawer); DockPanel.SetDock(close, Dock.Right); header.Children.Add(close);
            var caption = Text(heading, 22, "PanelInk"); caption.VerticalAlignment = VerticalAlignment.Center; header.Children.Add(caption); drawerContent.Children.Add(header);
            drawer.Visibility = Visibility.Visible;
            drawer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
            var transform = new TranslateTransform(); drawer.RenderTransform = transform; transform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(18, 0, TimeSpan.FromMilliseconds(230)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
        private void HideDrawer() { ClearCookieDraft(); if (ShortcutEditingChanged != null) ShortcutEditingChanged(false); DropDownScrollGuard.Close(drawer); drawer.Visibility = Visibility.Collapsed; if (searchCancellation != null) { searchCancellation.Cancel(); searchCancellation = null; } }
        private void RefreshQueue() { var selected = list.SelectedItem; list.ItemsSource = null; list.ItemsSource = Player.Preferences.Queue.ToList(); list.SelectedItem = selected; queueCount.Text = Player.Preferences.Queue.Count + " 首"; }
        private void ShowQueue()
        {
            OpenDrawer("播放队列"); showingQueue = true;
            list.Height = 230;
            drawerContent.Children.Add(Text("双击播放 · 队列保存在本机 · 不自动开始播放", 11, "PanelMuted"));
            drawerContent.Children.Add(list); RefreshQueue();
            var actions = new WrapPanel(); actions.Children.Add(Action("导入歌曲", "MusicQueueImport", Import));
            actions.Children.Add(Action("移除选中", "MusicRemove", delegate { var track = list.SelectedItem as MusicTrack; if (track != null) { Player.Remove(Player.Preferences.Queue.IndexOf(track)); RefreshQueue(); } }));
            actions.Children.Add(Action("导入歌词", "MusicImportLyrics", ImportLyrics)); actions.Children.Add(Action("导入封面", "MusicImportCover", ImportCover)); drawerContent.Children.Add(actions);
            var offsetRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) }; var label = Text("歌词偏移 " + Player.Preferences.LyricOffset.ToString("0.0") + " s", 11, "PanelMuted"); label.Width = 125; label.VerticalAlignment = VerticalAlignment.Center;
            var offset = new LocalizedSlider { Name = "MusicLyricOffset", Width = 230, Minimum = -10, Maximum = 10, TickFrequency = 0.1, IsSnapToTickEnabled = true, Value = Player.Preferences.LyricOffset, Style = MakeSliderStyle() };
            offset.ValueChanged += delegate { Player.Preferences.LyricOffset = offset.Value; label.Text = "歌词偏移 " + offset.Value.ToString("0.0") + " s"; UpdateTime(true); ScheduleSave(); }; offsetRow.Children.Add(label); offsetRow.Children.Add(offset); drawerContent.Children.Add(offsetRow);
        }
        private void ShowLibrary()
        {
            OpenDrawer("发现你的音乐"); showingQueue = false;
            var provider = new LocalizedComboBox { Name = "MusicProvider", Height = 36, Margin = new Thickness(0, 4, 0, 8), Style = MakeComboStyle() };
            provider.Items.Add("网易云音乐"); provider.Items.Add("QQ 音乐"); provider.Items.Add("酷狗音乐"); provider.SelectedIndex = 0; drawerContent.Children.Add(provider);
            var query = Input("", "MusicSearchInput"); query.ToolTip = "歌曲名或歌手名"; drawerContent.Children.Add(query);
            var feedback = Text("选择平台并搜索歌曲。可在“音乐源 → 登录 Cookie”导入自己的网页登录信息，播放权限以平台账号为准。", 11, "PanelMuted"); feedback.Name = "MusicSearchFeedback"; feedback.TextWrapping = TextWrapping.Wrap;
            provider.SelectionChanged += delegate { feedback.Text = "已选择" + Convert.ToString(provider.SelectedItem) + "。会员歌曲需要该平台账号拥有对应权限；Cookie 过期后请重新导入。"; };
            var search = Action("搜索歌曲", "MusicSearch", async delegate {
                if (searchCancellation != null) searchCancellation.Cancel(); var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(20)); searchCancellation = cancellation;
                string service = provider.SelectedIndex == 0 ? "Netease" : provider.SelectedIndex == 1 ? "QQ" : "Kugou";
                feedback.Text = "搜索中…"; list.ItemsSource = null;
                try {
                    MusicSearchResult batch = service == "Preferred" ? await MusicNetwork.SearchPreferred(query.Text, Player.Preferences, cancellation.Token) : null;
                    var songs = batch == null ? await MusicNetwork.Search(service, query.Text, Player.Preferences, cancellation.Token) : batch.Tracks;
                    if (!disposed && searchCancellation == cancellation && !cancellation.IsCancellationRequested) {
                        list.ItemsSource = songs;
                        feedback.Text = (batch == null ? "找到 " + songs.Count + " 首" : batch.Summary) + (songs.Count == 0 ? "；暂无结果，请检查音乐源。" : " · 双击加入队列并播放");
                    }
                }
                catch (OperationCanceledException) { if (!disposed && searchCancellation == cancellation) feedback.Text = "搜索超时，请检查网络或音乐源。"; } catch (Exception error) { if (!disposed && searchCancellation == cancellation) feedback.Text = error.Message; }
                finally { if (searchCancellation == cancellation) searchCancellation = null; cancellation.Dispose(); }
            });
            query.KeyDown += delegate(object sender, KeyEventArgs args) { if (args.Key == Key.Enter) search.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); };
            drawerContent.Children.Add(search); drawerContent.Children.Add(feedback); list.Height = 190; drawerContent.Children.Add(list);
            var link = Input("", "MusicShareInput"); link.ToolTip = "完整单曲分享链接 / 音频直链"; drawerContent.Children.Add(link);
            var actions = new WrapPanel(); actions.Children.Add(Action("链接加入队列", "MusicAddLink", delegate { try { var track = MusicAddress.Share(link.Text); if (Add(track) >= 0) { feedback.Text = "已加入队列，点击下方播放或前往列表。"; link.Text = ""; } } catch (Exception error) { feedback.Text = error.Message; } }));
            actions.Children.Add(Action("官方页面", "MusicOfficial", delegate { try { var track = list.SelectedItem as MusicTrack ?? Player.Current; if (track == null) { feedback.Text = "先选择歌曲，再打开它的官方页面。"; return; } string page = MusicAddress.Page(track); if (page.Length > 0) Process.Start(new ProcessStartInfo(page) { UseShellExecute = true }); else feedback.Text = "本地音频没有平台官方页面。"; } catch (Exception error) { feedback.Text = "无法打开官方页面：" + error.Message; } })); drawerContent.Children.Add(actions);
        }
        private void ShowSources()
        {
            OpenDrawer("连接音乐源"); showingQueue = false;
            var help = Text("网易云 · QQ · 酷狗。登录 Cookie 由你手动导入，只用于对应平台官方接口；账号原有会员权限由平台判断。", 12, "PanelMuted"); help.TextWrapping = TextWrapping.Wrap; help.Margin = new Thickness(0, 0, 0, 8); drawerContent.Children.Add(help);
            drawerContent.Children.Add(Action("登录 Cookie", "MusicCookiePage", ShowCookies));
            drawerContent.Children.Add(Text("高级接口（可选，留空使用官方接口）", 12, "PanelInk"));
            drawerContent.Children.Add(Text("酷狗 · KuGouMusicApi", 12, "PanelInk")); var kugou = Input(Player.Preferences.KugouApi, "MusicKugouApi"); kugou.ToolTip = "可选兼容 API 根地址。导入的 Cookie 不会发送到该服务。"; drawerContent.Children.Add(kugou);
            drawerContent.Children.Add(Text("网易云 · NeteaseCloudMusicApiEnhanced", 12, "PanelInk")); var netease = Input(Player.Preferences.NeteaseApi, "MusicNeteaseApi"); drawerContent.Children.Add(netease);
            drawerContent.Children.Add(Text("QQ 音乐 · Yakult QQ Music API", 12, "PanelInk")); var qq = Input(Player.Preferences.QqApi, "MusicQqApi"); drawerContent.Children.Add(qq);
            var result = Text("填写 HTTPS 地址或本机 http://127.0.0.1:端口", 11, "PanelMuted"); result.TextWrapping = TextWrapping.Wrap;
            drawerContent.Children.Add(Action("保存音乐源", "MusicSaveSources", delegate {
                try { foreach (var box in new[] { netease, qq, kugou }) if (!String.IsNullOrWhiteSpace(box.Text)) MusicAddress.Service(box.Text); Player.Preferences.NeteaseApi = netease.Text.Trim(); Player.Preferences.QqApi = qq.Text.Trim(); Player.Preferences.KugouApi = kugou.Text.Trim(); bool saved = Save(); result.Text = saved ? "音乐源已保存。可返回音乐库搜索歌曲。" : storeBlocked ? "原设置文件异常，接口仅在本次运行有效。" : status.Text; }
                catch (Exception error) { result.Text = error.Message; }
            })); drawerContent.Children.Add(result);
            var privacy = Text("填写高级接口后，搜索词和歌曲 ID 会发送到该服务。已导入 Cookie 的歌曲播放仍直连平台官方接口，不向高级接口发送 Cookie。", 10, "PanelMuted"); privacy.TextWrapping = TextWrapping.Wrap; privacy.Margin = new Thickness(0, 18, 0, 0); drawerContent.Children.Add(privacy);
        }
        private void ImportLyrics()
        {
            if (Player.Current == null) { SetStatus("请先播放一首歌曲，再导入对应歌词。"); return; }
            var dialog = new OpenFileDialog { Filter = L10n.T("同步歌词|*.lrc;*.ttml;*.yrc;*.vtt|所有文件|*.*"), Title = "选择同步歌词（支持逐字 LRC / TTML / YRC）" }; string[] files = ChooseMusicFiles(dialog); if (files.Length == 0) return;
            try { var lines = MusicLyrics.Parse(MusicLyrics.Read(files[0])); if (lines.Count == 0) throw new InvalidDataException("歌词中没有可识别的时间标签。"); Player.Current.LyricFile = files[0]; Player.Lyrics.Clear(); Player.Lyrics.AddRange(lines); UpdateTime(true); ScheduleSave(); SetStatus("同步歌词已载入，点击歌词可跳转；逐字效果需要歌词自带时间标签。"); } catch (Exception error) { SetStatus(error.Message); }
        }
        private void ImportCover()
        {
            if (Player.Current == null) { SetStatus("请先播放一首歌曲，再导入封面。"); return; }
            var dialog = new OpenFileDialog { Filter = L10n.T("封面图片|*.jpg;*.jpeg;*.png"), Title = "选择歌曲封面（最大 5 MB）" }; string[] files = ChooseMusicFiles(dialog); if (files.Length == 0) return;
            if (new FileInfo(files[0]).Length > 5242880) { SetStatus("封面图片上限为 5 MB。"); return; }
            Player.Current.CoverFile = files[0]; LoadCover(Player.Current); ScheduleSave();
        }
        internal void Shutdown()
        {
            if (disposed) return; active = false; UpdateVinylMotion(); ClearCookieDraft(); if (Desktop != null) Desktop.Dispose(); timer.Stop(); checkpointTimer.Stop(); lyricStage.StopMotion(); noticeTimer.Stop(); saveTimer.Stop(); Save(); disposed = true;
            CancelWorkspaceSearch();
            if (neteaseCloud != null) neteaseCloud.Dispose();
            if (qqCloud != null) qqCloud.Dispose();
            if (kugouLogin != null && kugouLogin.IsVisible) kugouLogin.Close();
            if (searchCancellation != null) searchCancellation.Cancel(); if (coverCancellation != null) coverCancellation.Cancel(); Player.Dispose(); cover.Source = null;
        }
    }
}
