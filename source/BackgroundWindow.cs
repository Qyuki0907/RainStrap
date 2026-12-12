using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Interop;

namespace RainStrap
{
    internal sealed partial class RainStrapWindow
    {
        private Grid backgroundLayers, mediaVisual;
        private Border backgroundTint, mediaViewport, backgroundShade;
        private Image backgroundPicture;
        private MediaElement backgroundVideo;
        private BackgroundColorEffect backgroundColorEffect;
        private DispatcherTimer backgroundLifecycleTimer;
        private AppearanceOptions activeBackgroundOptions;
        private string activeMediaKey = "", failedMediaKey = "";
        private string appliedMaterialKey = "", appliedMaterialStatus = "ok";
        private bool videoOpened, videoPlaying, videoManualPause, gameRunning;
        internal bool NativeDragActive { get; private set; }
        internal bool DragMaterialSuspended { get; private set; }
        private string activeNativeTheme = "Rain";
        private AppearancePalette activePalette;

        private void InitializeBackgroundLayers(Grid shell)
        {
            backgroundLayers = new Grid { Name = "BackgroundLayers", IsHitTestVisible = false, Margin = new Thickness(0), ClipToBounds = true };
            backgroundTint = new Border { Name = "BackgroundTint" };
            mediaVisual = new Grid { Name = "BackgroundMediaVisual", ClipToBounds = true, RenderTransformOrigin = new Point(.5, .5) };
            backgroundPicture = new Image { Name = "BackgroundImageLayer", Stretch = Stretch.UniformToFill, Visibility = Visibility.Collapsed };
            backgroundVideo = new MediaElement { Name = "BackgroundVideoLayer", LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, ScrubbingEnabled = true, Volume = 0, Stretch = Stretch.UniformToFill, Visibility = Visibility.Collapsed };
            mediaVisual.Children.Add(backgroundPicture); mediaVisual.Children.Add(backgroundVideo);
            mediaViewport = new Border { Child = mediaVisual, ClipToBounds = true };
            backgroundShade = new Border { Background = Brushes.Black, Opacity = 0 };
            backgroundLayers.Children.Add(mediaViewport); backgroundLayers.Children.Add(backgroundTint); backgroundLayers.Children.Add(backgroundShade); shell.Children.Add(backgroundLayers);
            backgroundLayers.SizeChanged += delegate { backgroundLayers.Clip = new RectangleGeometry(new Rect(0, 0, Math.Max(0, backgroundLayers.ActualWidth), Math.Max(0, backgroundLayers.ActualHeight)), 24, 24); UpdateMediaTransform(); };
            backgroundVideo.MediaOpened += delegate { videoOpened = true; backgroundVideo.SpeedRatio = activeBackgroundOptions == null ? 1 : activeBackgroundOptions.Speed / 100; UpdateVideoPlayback(); };
            backgroundVideo.MediaEnded += delegate { backgroundVideo.Position = TimeSpan.Zero; videoPlaying = false; UpdateVideoPlayback(); };
            backgroundVideo.MediaFailed += delegate(object sender, ExceptionRoutedEventArgs args) {
                failedMediaKey = activeMediaKey; CloseBackgroundVideo(); mediaViewport.Visibility = Visibility.Collapsed; backgroundShade.Opacity = 0;
                appearanceStatus.Text = "视频无法解码，已回退主题背景。请使用 H.264 MP4 或 WMV，并确认 Windows 媒体组件可用。";
            };
            backgroundLifecycleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            backgroundLifecycleTimer.Tick += delegate { if (activeBackgroundOptions != null && activeBackgroundOptions.PauseInGame) gameRunning = RobloxLocator.RunningCount() > 0; UpdateVideoPlayback(); };
            StateChanged += delegate { UpdateVideoPlayback(); };
            SourceInitialized += delegate {
                var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
                if (source == null) return;
                source.AddHook(delegate(IntPtr handle, int message, IntPtr first, IntPtr second, ref bool handled) {
                    if (message == 0x0231) BeginNativeDrag();
                    if (message == 0x0232) EndNativeDrag();
                    return IntPtr.Zero;
                });
            };
            Closed += delegate { backgroundLifecycleTimer.Stop(); if (appearancePreviewTimer != null) appearancePreviewTimer.Stop(); CloseBackgroundVideo(); };
        }

        private void ApplyBackground(AppearanceOptions options, AppearancePalette palette, string theme)
        {
            activeBackgroundOptions = options;
            bool hasMedia = options.BackgroundKind != "None";
            string nativeTheme = !hasMedia && theme == "Custom" ? (options.NativeGlass ? "Acrylic" : "Rain") : hasMedia ? "Rain" : theme;
            activeNativeTheme = nativeTheme; activePalette = palette;
            if (NativeDragActive) nativeTheme = "Rain";
            string materialKey = nativeTheme + ":" + palette.Dark;
            if (materialKey != appliedMaterialKey) {
                appliedMaterialStatus = NativeBackdrop.Apply(this, nativeTheme, palette.Dark); appliedMaterialKey = materialKey;
            }
            string material = appliedMaterialStatus;
            bool native = (nativeTheme == "Acrylic" || nativeTheme == "Mica") && material == "ok" && !hasMedia;
            RoundedWindowFrame.SetBackground(this, native ? (Brush)Brushes.Transparent : new LinearGradientBrush(palette.Start, palette.End, SelectedValue(gradientInput, 35)));
            double tint = theme == "Custom" ? options.TintOpacity / 100 : native ? .60 : hasMedia ? .14 : .18;
            backgroundTint.Background = new LinearGradientBrush(palette.Start, palette.End, SelectedValue(gradientInput, 35)); backgroundTint.Opacity = tint;
            string path = options.BackgroundKind == "Video" ? options.VideoPath : options.BackgroundKind == "Image" ? backgroundImage : "";
            string key = options.BackgroundKind + ":" + path;
            bool changed = key != activeMediaKey;
            if (changed) {
                activeMediaKey = key; failedMediaKey = ""; videoManualPause = false; CloseBackgroundVideo();
                backgroundPicture.Source = null; backgroundPicture.Visibility = Visibility.Collapsed; backgroundVideo.Visibility = Visibility.Collapsed;
                if (hasMedia && File.Exists(path)) {
                    if (options.BackgroundKind == "Video") {
                        backgroundVideo.Visibility = Visibility.Visible; backgroundVideo.Source = new Uri(Path.GetFullPath(path));
                        backgroundVideo.Volume = options.Volume / 100; backgroundVideo.SpeedRatio = options.Speed / 100;
                        backgroundVideo.Play(); backgroundVideo.Pause();
                    }
                    else {
                        var bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.UriSource = new Uri(Path.GetFullPath(path)); bitmap.DecodePixelWidth = 1920; bitmap.EndInit(); bitmap.Freeze();
                        backgroundPicture.Source = bitmap; backgroundPicture.Visibility = Visibility.Visible;
                    }
                }
            }
            bool available = hasMedia && File.Exists(path) && failedMediaKey != key;
            mediaViewport.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
            mediaViewport.Opacity = options.MediaOpacity / 100; backgroundShade.Opacity = available ? options.Dim / 100 : 0;
            Stretch stretch = options.Fit == "Contain" ? Stretch.Uniform : options.Fit == "Stretch" ? Stretch.Fill : options.Fit == "Center" ? Stretch.None : Stretch.UniformToFill;
            backgroundPicture.Stretch = stretch; backgroundVideo.Stretch = stretch; UpdateMediaTransform();
            bool neutral = options.Brightness == 50 && options.Contrast == 50 && options.Saturation == 50 && options.Hue == 0 && options.Filter == "None";
            if (available && !neutral) {
                if (backgroundColorEffect == null) backgroundColorEffect = new BackgroundColorEffect(); backgroundColorEffect.Configure(options); mediaVisual.Effect = backgroundColorEffect;
            }
            else mediaVisual.Effect = null;
            mediaViewport.Effect = available && options.Blur > 0 ? new BlurEffect { Radius = options.Blur, RenderingBias = RenderingBias.Performance } : null;
            backgroundVideo.Volume = options.Volume / 100; if (videoOpened) backgroundVideo.SpeedRatio = options.Speed / 100;
            if (options.BackgroundKind == "Video" && available) { gameRunning = options.PauseInGame && RobloxLocator.RunningCount() > 0; backgroundLifecycleTimer.Start(); }
            else backgroundLifecycleTimer.Stop();
            UpdateVideoPlayback();
            backgroundDescription.Text = hasMedia ? (options.BackgroundKind == "Video" ? "视频 · " : "图片 · ") + Path.GetFileName(path) + (available ? "" : "（不可用，已回退主题背景）") : "尚未选择背景，使用当前主题渐变。";
            if (failedMediaKey != key) appearanceStatus.Text = material == "ok" ? "正在预览，保存偏好后下次启动恢复。" : material;
        }

        private void UpdateMediaTransform()
        {
            if (activeBackgroundOptions == null || mediaVisual == null) return;
            var options = activeBackgroundOptions; double zoom = options.Zoom / 100;
            var transform = new TransformGroup(); transform.Children.Add(new ScaleTransform(options.Flip ? -zoom : zoom, zoom));
            transform.Children.Add(new TranslateTransform(options.OffsetX / 100 * backgroundLayers.ActualWidth / 2, options.OffsetY / 100 * backgroundLayers.ActualHeight / 2)); mediaVisual.RenderTransform = transform;
        }

        private void UpdateVideoPlayback()
        {
            if (backgroundVideo == null || !videoOpened || activeBackgroundOptions == null || backgroundVideo.Source == null) return;
            bool paused = closing || NativeDragActive || videoManualPause || activeBackgroundOptions.PauseMinimized && WindowState == WindowState.Minimized || activeBackgroundOptions.PauseInGame && gameRunning;
            if (paused && videoPlaying) { backgroundVideo.Pause(); videoPlaying = false; }
            else if (!paused && !videoPlaying) { backgroundVideo.Play(); videoPlaying = true; }
        }

        private void ToggleBackgroundPlayback()
        {
            if (activeBackgroundOptions == null || activeBackgroundOptions.BackgroundKind != "Video") { SetSettingsStatus("先选择视频背景，再切换播放状态。"); return; }
            videoManualPause = !videoManualPause; UpdateVideoPlayback(); SetSettingsStatus(videoManualPause ? "视频背景已暂停。" : "视频背景已继续播放。");
        }

        private void CloseBackgroundVideo()
        {
            videoOpened = false; videoPlaying = false;
            if (backgroundVideo != null) { backgroundVideo.Close(); backgroundVideo.Source = null; }
        }

        private void BeginNativeDrag()
        {
            if (NativeDragActive) return;
            NativeDragActive = true;
            if (appearancePreviewTimer != null) appearancePreviewTimer.Stop();
            if (activePalette != null && (activeNativeTheme == "Acrylic" || activeNativeTheme == "Mica")) {
                DragMaterialSuspended = true;
                NativeBackdrop.Apply(this, "Rain", activePalette.Dark);
                appliedMaterialKey = "";
                RoundedWindowFrame.SetBackground(this, new LinearGradientBrush(activePalette.Start, activePalette.End, SelectedValue(gradientInput, 35)));
            }
            UpdateVideoPlayback();
        }

        private void EndNativeDrag()
        {
            if (!NativeDragActive) return;
            NativeDragActive = false; DragMaterialSuspended = false;
            ApplyAppearance(); UpdateVideoPlayback();
        }
    }
}
