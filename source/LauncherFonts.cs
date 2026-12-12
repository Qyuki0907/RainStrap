using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows.Markup;
using System.Windows.Media;

namespace RainStrap
{
    internal sealed class LauncherFontChoice
    {
        internal string Id, Label;
        internal FontFamily Family;
        public override string ToString() { return Label; }
    }

    internal static class LauncherFonts
    {
        internal const string DefaultId = "Microsoft YaHei UI";
        internal static string Root = Path.Combine(AppPaths.Resources, "Fonts");
        private static readonly string[] Families = { DefaultId, "Microsoft YaHei", "DengXian", "SimSun", "NSimSun", "SimHei", "KaiTi", "FangSong", "Segoe UI", "Consolas" };
        private static readonly string[] Labels = { "微软雅黑 UI · 默认", "微软雅黑 · 简洁", "等线 · 轻盈", "宋体 · 书卷", "新宋体 · 经典", "黑体 · 醒目", "楷体 · 手写", "仿宋 · 文艺", "Segoe UI · 现代", "Consolas · 等宽" };

        internal static List<LauncherFontChoice> List()
        {
            var choices = new List<LauncherFontChoice>();
            for (int index = 0; index < Families.Length; index++) choices.Add(new LauncherFontChoice { Id = Families[index], Label = Labels[index], Family = SafeFamily(Families[index]) });
            if (Directory.Exists(Root)) foreach (string folder in Directory.GetDirectories(Root).OrderBy(path => path)) {
                if (!IsHash(Path.GetFileName(folder))) continue;
                try { choices.AddRange(ReadImported(folder)); } catch (Exception exception) {
                    if (!(exception is IOException || exception is ArgumentException || exception is NotSupportedException || exception is UnauthorizedAccessException)) throw;
                }
            }
            return choices;
        }

        internal static FontFamily Resolve(string id)
        {
            var entry = List().FirstOrDefault(choice => choice.Id == id);
            return entry == null ? SafeFamily(DefaultId) : entry.Family;
        }

        internal static FontFamily SafeFamily(string source)
        {
            var family = new FontFamily();
            family.FamilyMaps.Add(new FontFamilyMap { Unicode = "0000-10FFFF", Target = source + ", Microsoft YaHei UI, Microsoft YaHei, Segoe UI, Global User Interface" });
            return family;
        }

        internal static bool IsTextFamily(FontFamily family)
        {
            foreach (Typeface typeface in family.GetTypefaces()) {
                GlyphTypeface glyph;
                if (!typeface.TryGetGlyphTypeface(out glyph) || glyph.Symbol) continue;
                if ("RainStrap0123456789".All(character => glyph.CharacterToGlyphMap.ContainsKey(character))) return true;
            }
            return false;
        }

        internal static List<LauncherFontChoice> Import(string path)
        {
            var file = new FileInfo(path); string extension = file.Extension.ToLowerInvariant();
            if (extension != ".ttf" && extension != ".otf" && extension != ".ttc") throw new InvalidDataException("请选择 TTF、OTF 或 TTC 字体文件。");
            if (!file.Exists || file.Length == 0 || file.Length > 33554432) throw new InvalidDataException("字体文件需要在 1 字节至 32 MB 之间。");
            string hash;
            using (var algorithm = SHA256.Create()) using (var stream = file.OpenRead()) hash = BitConverter.ToString(algorithm.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
            string folder = Path.Combine(Root, hash), destination = Path.Combine(folder, "font" + extension);
            bool created = !Directory.Exists(folder); Directory.CreateDirectory(folder);
            try {
                if (!File.Exists(destination)) { File.Copy(file.FullName, destination); File.SetAttributes(destination, FileAttributes.Normal); }
                var entries = ReadImported(folder);
                if (entries.Count == 0) throw new InvalidDataException("这个文件没有可用于界面的文字字体；符号字体与损坏字体不支持。");
                return entries;
            }
            catch {
                if (created) {
                    try { if (File.Exists(destination)) File.Delete(destination); Directory.Delete(folder); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                throw;
            }
        }

        private static List<LauncherFontChoice> ReadImported(string folder)
        {
            var entries = new List<LauncherFontChoice>(); var uri = new Uri(Path.GetFullPath(folder) + Path.DirectorySeparatorChar);
            foreach (FontFamily family in Fonts.GetFontFamilies(uri)) {
                if (!IsTextFamily(family)) continue;
                string name;
                if (!family.FamilyNames.TryGetValue(XmlLanguage.GetLanguage("en-us"), out name)) name = family.FamilyNames.Values.FirstOrDefault();
                if (String.IsNullOrWhiteSpace(name) || name.Length > 160 || name.Contains(",")) continue;
                string source = uri.AbsoluteUri + "#" + name;
                entries.Add(new LauncherFontChoice { Id = "imported:" + Path.GetFileName(folder) + ":" + Uri.EscapeDataString(name), Label = name + " · 已导入", Family = SafeFamily(source) });
            }
            return entries.OrderBy(entry => entry.Id).ToList();
        }

        private static bool IsHash(string text) { return text.Length == 64 && text.All(character => character >= '0' && character <= '9' || character >= 'a' && character <= 'f'); }
    }
}
