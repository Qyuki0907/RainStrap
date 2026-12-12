using System;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RainStrap
{
    internal static class AboutArtwork
    {
        private const long AuthorId = 3441502449; // @txb233
        private const int FrameWidth = 240;
        private const int FrameHeight = 136;
        private const int Columns = 10;
        private const int FrameCount = 180;
        private const int FramesPerSecond = 60;
        private static BitmapSource avatar;

        internal static BitmapSource EmbeddedAvatar()
        {
            return avatar ?? (avatar = TrimAvatar(ReadResource("about-avatar.png")));
        }

        internal static void RefreshAvatar(Window window, Image figure)
        {
            if (Program.Verification) return;
            window.Loaded += async delegate {
                using (var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(8))) {
                    EventHandler cancel = delegate { cancellation.Cancel(); };
                    window.Closed += cancel;
                    var token = cancellation.Token;
                    try {
                        var current = await Task.Run(delegate {
                            var bytes = PublicRobloxAccounts.ReadAvatar(AuthorId, true, token);
                            if (bytes == null) return null;
                            using (var stream = new MemoryStream(bytes)) return TrimAvatar(ReadBitmap(stream));
                        }, token);
                        if (!token.IsCancellationRequested && current != null) figure.Source = avatar = current;
                    }
                    catch (OperationCanceledException) { }
                    catch (WebException) { }
                    catch (IOException) { }
                    catch (ArgumentException) { }
                    catch (NotSupportedException) { }
                    catch (InvalidOperationException) { }
                    finally { window.Closed -= cancel; }
                }
            };
        }

        internal static FrameworkElement Signature(Window window)
        {
            var mark = new Border { Name = "AboutSignature", Width = 181, Height = 103,
                Margin = new Thickness(2, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false };
            mark.SetResourceReference(Border.BackgroundProperty, "PanelInk");
            var bitmap = new WriteableBitmap(FrameWidth, FrameHeight, 96, 96, PixelFormats.Pbgra32, null);
            mark.OpacityMask = new ImageBrush(bitmap) { Stretch = Stretch.Uniform };
            var atlas = ReadResource("about-signature.png");
            int stride = Columns * FrameWidth;
            var alpha = new byte[stride * atlas.PixelHeight];
            atlas.CopyPixels(alpha, stride, 0);
            var pixels = new int[FrameWidth * FrameHeight];
            var destination = new Int32Rect(0, 0, FrameWidth, FrameHeight);
            Action<int> draw = frame => {
                int first = frame / Columns * FrameHeight * stride + frame % Columns * FrameWidth;
                for (int y = 0; y < FrameHeight; y++) {
                    int sourceRow = first + y * stride;
                    int destinationRow = y * FrameWidth;
                    for (int x = 0; x < FrameWidth; x++)
                        pixels[destinationRow + x] = alpha[sourceRow + x] << 24;
                }
                bitmap.WritePixels(destination, pixels, FrameWidth * sizeof(int), 0);
            };

            if (!SystemParameters.ClientAreaAnimation) {
                draw(FrameCount - 1);
                return mark;
            }

            TimeSpan? start = null;
            int displayed = 0;
            EventHandler render = null;
            render = delegate(object sender, EventArgs args) {
                TimeSpan now = ((RenderingEventArgs)args).RenderingTime;
                if (!start.HasValue) start = now;
                int frame = Math.Min(FrameCount - 1, (int)Math.Round((now - start.Value).TotalSeconds * FramesPerSecond));
                if (frame != displayed) {
                    draw(frame);
                    displayed = frame;
                }
                if (frame == FrameCount - 1) CompositionTarget.Rendering -= render;
            };
            draw(0);
            window.Loaded += delegate { CompositionTarget.Rendering += render; };
            window.Closed += delegate { CompositionTarget.Rendering -= render; };
            return mark;
        }

        private static BitmapSource ReadResource(string name)
        {
            using (var stream = typeof(AboutArtwork).Assembly.GetManifestResourceStream(name)) return ReadBitmap(stream);
        }

        private static BitmapSource ReadBitmap(Stream stream)
        {
            var image = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            image.Freeze();
            return image;
        }

        private static BitmapSource TrimAvatar(BitmapSource image)
        {
            int width = image.PixelWidth, height = image.PixelHeight;
            if (width > 420 || height > 420) return null;
            var source = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            int stride = width * 4;
            var pixels = new byte[stride * height];
            source.CopyPixels(pixels, stride, 0);
            int left = width, top = height, right = 0, bottom = 0;
            for (int y = 0; y < height; y++) {
                for (int x = 0; x < width; x++) {
                    if (pixels[y * stride + x * 4 + 3] <= 12) continue;
                    left = Math.Min(left, x);
                    right = Math.Max(right, x + 1);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y + 1);
                }
            }
            if (right <= left || bottom <= top) return null;
            var crop = new CroppedBitmap(image, new Int32Rect(left, top, right - left, bottom - top));
            crop.Freeze();
            return crop;
        }
    }
}
