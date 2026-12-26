using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Xml;

namespace RainStrap
{
    internal static class RobloxFramerate
    {
        internal const int DefaultCap = -1;
        internal const int UnlimitedCap = Int32.MaxValue;
        internal static readonly int[] Caps = { DefaultCap, 60, 120, 144, 160, 165, 180, 200, 240, UnlimitedCap };
        internal enum GraphicsMode { Keep, Lowest, Automatic }

        internal static string SettingsPath
        {
            get { return Path.Combine(Path.GetDirectoryName(AppPaths.RobloxVersions), "GlobalBasicSettings_13.xml"); }
        }

        internal static int Read(string path)
        {
            return ReadCap(ReadProperties(path, ReadSettings(path)));
        }

        internal static int SuggestedCap(int saved)
        {
            if (Caps.Contains(saved)) return saved;
            if (saved <= 0) return DefaultCap;
            return Caps.Where(value => value > 0 && value != UnlimitedCap)
                .OrderBy(value => Math.Abs((long)value - saved)).First();
        }

        internal static void Apply(string path, int cap, GraphicsMode graphics, Func<bool> isRunning)
        {
            if (!Caps.Contains(cap)) throw new ArgumentOutOfRangeException("cap");
            if (!Enum.IsDefined(typeof(GraphicsMode), graphics)) throw new ArgumentOutOfRangeException("graphics");
            EnsureStopped(isRunning);
            if (!File.Exists(path)) ReadSettings(path);
            using (AtomicJsonFile.AcquireLock(path)) {
                byte[] expected = ReadSettings(path);
                XmlElement properties = ReadProperties(path, expected);
                bool changed = SetProperty(properties, "int", "FramerateCap", cap);
                int quality = graphics == GraphicsMode.Lowest ? 1 : 0;
                if (graphics != GraphicsMode.Keep) {
                    changed |= SetProperty(properties, "token", "SavedQualityLevel", quality);
                    changed |= SetProperty(properties, "int", "GraphicsQualityLevel", quality);
                }
                if (!changed) return;

                EnsureStopped(isRunning);
                AtomicJsonFile.Write(path, properties.OwnerDocument.OuterXml, expected, true);
                var saved = ReadProperties(path, ReadSettings(path));
                string qualityValue = quality.ToString(CultureInfo.InvariantCulture);
                if (ReadCap(saved) != cap || (graphics != GraphicsMode.Keep &&
                    (!PropertyEquals(saved, "token", "SavedQualityLevel", qualityValue) ||
                    !PropertyEquals(saved, "int", "GraphicsQualityLevel", qualityValue))))
                    throw new IOException("Roblox 设置写入后发生变化，请重新读取。");
            }
        }

        private static void EnsureStopped(Func<bool> isRunning)
        {
            if (isRunning()) throw new InvalidOperationException("请先关闭所有 Roblox Player 窗口，再应用设置。");
        }

        private static byte[] ReadSettings(string path)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("请先打开 Roblox Player 一次并正常退出，以生成游戏设置。");
            if (new FileInfo(path).Length > 2 * 1024 * 1024) throw new InvalidDataException("Roblox 设置文件过大。");
            return File.ReadAllBytes(path);
        }

        private static XmlElement ReadProperties(string path, byte[] content)
        {
            var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
            using (var stream = new MemoryStream(content))
            using (var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 2 * 1024 * 1024 }))
                document.Load(reader);
            var properties = document.SelectNodes("/roblox/Item[@class='UserGameSettings']/Properties");
            if (properties.Count != 1) throw new InvalidDataException("无法识别 Roblox Player 设置文件。" + Environment.NewLine + Path.GetFileName(path));
            var declaration = document.FirstChild as XmlDeclaration;
            if (declaration != null) declaration.Encoding = "utf-8";
            return (XmlElement)properties[0];
        }

        private static XmlElement FindProperty(XmlElement properties, string type, string name)
        {
            var matches = properties.SelectNodes("*[@name='" + name + "']");
            if (matches.Count == 0) return null;
            XmlElement element = matches[0] as XmlElement;
            if (matches.Count != 1 || element == null || element.Name != type)
                throw new InvalidDataException("Roblox 设置字段格式异常 · " + name);
            return element;
        }

        private static int ReadCap(XmlElement properties)
        {
            var element = FindProperty(properties, "int", "FramerateCap");
            if (element == null) return DefaultCap;
            int value;
            if (!Int32.TryParse(element.InnerText, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                throw new InvalidDataException("Roblox 帧率设置无效。");
            return value;
        }

        private static bool PropertyEquals(XmlElement properties, string type, string name, string value)
        {
            var element = FindProperty(properties, type, name);
            return element != null && element.InnerText == value;
        }

        private static bool SetProperty(XmlElement properties, string type, string name, int value)
        {
            var element = FindProperty(properties, type, name);
            if (element == null) {
                element = properties.OwnerDocument.CreateElement(type);
                element.SetAttribute("name", name);
                properties.AppendChild(element);
            }
            string text = value.ToString(CultureInfo.InvariantCulture);
            if (element.InnerText == text) return false;
            element.InnerText = text;
            return true;
        }
    }

    internal sealed partial class RainStrapWindow
    {
        private FrameworkElement BuildFramerateSection()
        {
            var panel = new StackPanel { Name = "RobloxFramerateSection" };
            panel.Children.Add(Label("Roblox 帧率与画质"));
            var caps = RobloxFramerate.Caps;
            string[] labels = caps.Select(value => {
                if (value == RobloxFramerate.DefaultCap) return "Roblox 默认";
                if (value == RobloxFramerate.UnlimitedCap) return "无上限";
                return value.ToString(CultureInfo.InvariantCulture) + " FPS";
            }).ToArray();
            var cap = Select("RobloxFpsCap", labels, caps);
            SetNavigationAccessibleName(cap, "帧率上限");
            var graphics = Select("RobloxRenderQuality", new[] { "保持现有画质", "最低画质（1 格）", "自动画质" },
                new[] { (int)RobloxFramerate.GraphicsMode.Keep, (int)RobloxFramerate.GraphicsMode.Lowest, (int)RobloxFramerate.GraphicsMode.Automatic });
            SetNavigationAccessibleName(graphics, "游戏内画质");
            panel.Children.Add(SettingRow("最大帧率", "「无上限」写入本地设置，Roblox 仍可能限制为 240 FPS。", cap));
            panel.Children.Add(new Border { Height = 1, Margin = new Thickness(0, 10, 0, 10), Background = Line() });
            panel.Children.Add(SettingRow("游戏内画质", "最低档可减轻渲染负载，适合低配置或多开。", graphics));

            var status = Hint("");
            status.Name = "RobloxFramerateStatus";
            status.SetResourceReference(TextBlock.ForegroundProperty, "PanelMuted");
            var apply = Button("应用帧率与画质", true, "ApplyRobloxFramerate");
            var reload = Button("读取游戏设置", false, "ReadRobloxFramerate");
            apply.Margin = new Thickness(0, 0, 8, 6);
            reload.Margin = new Thickness(0, 0, 0, 6);
            panel.Children.Add(Actions(apply, reload));
            panel.Children.Add(status);

            Action<bool> read = select => {
                if (Program.Verification) return;
                try {
                    int saved = RobloxFramerate.Read(RobloxFramerate.SettingsPath);
                    int recommended = RobloxFramerate.SuggestedCap(saved);
                    if (select) SelectValue(cap, recommended);
                    status.Text = saved != recommended
                        ? String.Format(CultureInfo.CurrentCulture, L10n.T("检测到旧版帧率值 {0}。选择支持的档位并点击应用以修复。"), saved)
                        : String.Format(CultureInfo.CurrentCulture, L10n.T("文件中的帧率上限为 {0}。"), L10n.T(labels[Array.IndexOf(caps, saved)]));
                }
                catch (Exception error) { status.Text = error.Message; }
            };
            bool initialized = false;
            panel.IsVisibleChanged += delegate {
                if (!panel.IsVisible) return;
                read(!initialized);
                initialized = true;
            };
            reload.Click += delegate { read(true); };
            apply.Click += delegate {
                if (Program.Verification) return;
                try {
                    int selected = SelectedValue(cap, RobloxFramerate.DefaultCap);
                    var mode = (RobloxFramerate.GraphicsMode)SelectedValue(graphics, 0);
                    RobloxFramerate.Apply(RobloxFramerate.SettingsPath, selected, mode, () => RobloxLocator.RunningCount() > 0);
                    status.Text = String.Format(CultureInfo.CurrentCulture, L10n.T("已保存 {0}。重新启动 Roblox 后测帧。"),
                        L10n.T(labels[Array.IndexOf(caps, selected)]));
                    graphics.SelectedIndex = 0;
                }
                catch (Exception error) { status.Text = error.Message; }
            };
            return Card(panel);
        }
    }
}
