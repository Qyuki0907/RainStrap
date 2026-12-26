using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RainStrap
{
    internal static class ModAssets
    {
        private const string CursorRoot = @"content\textures\Cursors\KeyboardMouse\";
        internal static readonly string[] SkyPaths = new[] {"bk", "dn", "ft", "lf", "rt", "up"}
            .Select(face => @"PlatformContent\pc\textures\sky\sky512_" + face + ".tex").ToArray();
        internal static readonly string[] CursorKinds = { "Cursor", "Drag", "ShiftLock" };

        internal static Dictionary<string, byte[]> Cursors(int kind, byte[] data)
        {
            string[] paths;
            switch (kind) {
                case 0: paths = new[] { CursorRoot + "ArrowCursor.png", CursorRoot + "ArrowFarCursor.png", CursorRoot + "IBeamCursor.png" }; break;
                case 1: paths = new[] { CursorRoot + "ArrowCursorDecalDrag.png", @"content\textures\ArrowCursorDecalDrag.png" }; break;
                default: paths = new[] { @"content\textures\MouseLockedCursor.png" }; break;
            }
            return paths.ToDictionary(path => path, path => data, StringComparer.OrdinalIgnoreCase);
        }

        internal static byte[] ReadPng(string file, bool sky)
        {
            if (new FileInfo(file).Length > 16 * 1024 * 1024) throw new InvalidDataException("图片超过 16 MB。");
            using (var stream = File.OpenRead(file)) {
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                var image = decoder.Frames[0];
                int largest = sky ? 4096 : 512;
                if (image.PixelWidth > largest || image.PixelHeight > largest)
                    throw new InvalidDataException(sky ? "天空盒图片宽高不能超过 4096 像素。" : "光标尺寸不得超过 512 像素。");
                if (!sky && !(decoder is PngBitmapDecoder)) throw new InvalidDataException("光标需要 PNG 图片。");
                if (!sky) return File.ReadAllBytes(file);
                double scale = 512d / Math.Min(image.PixelHeight, image.PixelWidth);
                var visual = new DrawingVisual();
                using (var drawing = visual.RenderOpen()) {
                    double width = image.PixelWidth * scale, height = image.PixelHeight * scale;
                    drawing.DrawImage(image, new Rect((512 - width) / 2, (512 - height) / 2, width, height));
                }
                var square = new RenderTargetBitmap(512, 512, 96, 96, PixelFormats.Pbgra32);
                square.Render(visual);
                return Encode(square);
            }
        }

        internal static byte[] CursorPreset(bool dot)
        {
            var visual = new DrawingVisual();
            using (var drawing = visual.RenderOpen()) {
                var edge = new Pen(Brushes.Black, 1.4);
                if (dot) drawing.DrawEllipse(Brushes.White, edge, new Point(16, 16), 3.2, 3.2);
                else {
                    drawing.DrawGeometry(Brushes.White, edge, Geometry.Parse("M3,3 L3,24 9,18 14,27 18,25 13,16 21,16 Z"));
                }
            }
            var bitmap = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            return Encode(bitmap);
        }

        private static byte[] Encode(BitmapSource image)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var stream = new MemoryStream()) { encoder.Save(stream); return stream.ToArray(); }
        }

        internal static byte[] ReadFont(string path)
        {
            if (new FileInfo(path).Length > 16 * 1024 * 1024) throw new InvalidDataException("字体超过 16 MB。");
            return CheckFont(File.ReadAllBytes(path));
        }

        internal static byte[] DownloadFont(string url, CancellationToken token)
        {
            var request = ClientNetwork.Request(url);
            using (token.Register(request.Abort))
            using (var response = request.GetResponse())
            using (var input = response.GetResponseStream())
            using (var output = new MemoryStream()) {
                byte[] buffer = new byte[32768];
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0) {
                    token.ThrowIfCancellationRequested();
                    if (output.Length + read > 16 * 1024 * 1024) throw new InvalidDataException("字体超过 16 MB。");
                    output.Write(buffer, 0, read);
                }
                return CheckFont(output.ToArray());
            }
        }

        private static byte[] CheckFont(byte[] data)
        {
            if (data.Length < 12 || !(data.Take(4).SequenceEqual(new byte[] { 0, 1, 0, 0 }) ||
                data.Take(4).SequenceEqual(new byte[] { 79, 84, 84, 79 }))) throw new InvalidDataException("字体文件头无效。");
            return data;
        }
    }
}
