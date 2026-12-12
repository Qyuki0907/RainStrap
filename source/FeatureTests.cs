using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace RainStrap
{
    internal static class FeatureTests
    {
        internal static void Run(string fixture, List<string> results)
        {
            string profiles = Path.Combine(fixture, "feature-profiles");
            string json = "{\"DFIntTextureQualityOverride\":2,\"FFlagUnknown\":true}";
            FFlagProfileStore.Save(profiles, "测试配置", json);
            Check(FFlagProfileStore.Load(profiles, "测试配置") == json, "配置档在隔离目录保存和载入", results);
            FFlagProfileStore.Save(profiles, "测试配置", "{}");
            Check(File.ReadAllText(Path.Combine(profiles, "测试配置.json.previous")) == json, "覆盖配置档保留上一份草稿", results);
            int removed;
            string clean = FFlagProfileStore.Clean(json, out removed);
            Check(removed == 1 && FastFlagStore.Parse(clean).Count == 1 && FFlagProfileStore.Unverified(json).SequenceEqual(new[] { "FFlagUnknown" }), "白名单子集检测与清理保留核实项", results);
            bool rejected = false;
            try { FFlagProfileStore.Save(profiles, "../escape", "{}"); } catch (ArgumentException) { rejected = true; }
            Check(rejected, "配置档拒绝越界名称", results);

            string captures = Path.Combine(fixture, "Pictures", "Roblox");
            Directory.CreateDirectory(captures);
            File.WriteAllText(Path.Combine(captures, "existing.png"), "original media");
            CaptureBlocker.SetPathBlocked(captures, true);
            CaptureBlocker.SetPathBlocked(captures, true);
            Check(CaptureBlocker.OwnsMarker(captures) && File.ReadAllText(Path.Combine(captures + " (Rain Strap Backup)", "existing.png")) == "original media", "阻止捕获可重复调用且完整保留已有媒体", results);
            CaptureBlocker.SetPathBlocked(captures, false);
            Check(Directory.Exists(captures) && File.ReadAllText(Path.Combine(captures, "existing.png")) == "original media", "解除捕获阻止恢复原始媒体", results);
            string foreign = Path.Combine(fixture, "foreign-capture-file");
            File.WriteAllText(foreign, "unrelated file"); rejected = false;
            try { CaptureBlocker.SetPathBlocked(foreign, false); } catch (IOException) { rejected = true; }
            Check(rejected && File.ReadAllText(foreign) == "unrelated file", "捕获控制不删除其他程序创建的文件", results);

            Check(AutoRejoinController.IsDisconnect("[FLog::Network] Sending disconnect with reason: 277") &&
                AutoRejoinController.IsDisconnect("[FLog::Network] Sending disconnect with reason: 1") &&
                !AutoRejoinController.IsDisconnect("[FLog::Network] Sending disconnect with reason: 17") &&
                !AutoRejoinController.IsDisconnect("Client closed normally"), "重连只匹配 1 / 277 断线日志", results);
            const string game = "{\"universeId\":383310974,\"rootPlaceId\":920587237,\"name\":\"Adopt Me!\",\"playerCount\":12345}";
            const string bad = "{\"universeId\":1,\"rootPlaceId\":-2,\"name\":\"Invalid\"}";
            var popular = ExperienceCatalog.Parse("{\"sorts\":[{\"sortId\":\"top-playing-now\",\"games\":[" + game + "," + game + "," + bad + "]}]}", true);
            var matches = ExperienceCatalog.Parse("{\"searchResults\":[{\"contentGroupType\":\"User\",\"contents\":[" + game + "]},{\"contentGroupType\":\"Game\",\"contents\":[" + game + "]}]}", false);
            Check(popular.Length == 1 && matches.Length == 1 && popular[0].Players == 12345 && matches[0].PlaceId == 920587237 &&
                ExperienceCatalog.Parse("{\"searchResults\":[{\"contentGroupType\":\"User\",\"contents\":[" + game + "]}]}", false).Length == 0, "游戏列表区分 Universe ID 与 Place ID，过滤非游戏、重复和无效项", results);

            string previousRoot = ModStore.StoreRoot;
            ModStore.StoreRoot = Path.Combine(fixture, "mod-store");
            try
            {
                string zipPath = Path.Combine(fixture, "resources.zip");
                using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                using (var writer = new StreamWriter(zip.CreateEntry("content/textures/test.png").Open())) writer.Write("mod bytes");
                ModPackage package = ModStore.ImportZip(zipPath, "Player");
                Check(ModStore.List().Count == 1 && package.Enabled && package.Target == "Player", "ZIP 模组导入并保留启用状态和客户端分类", results);
                string root = Path.Combine(fixture, "mod-client");
                string resource = Path.Combine(root, "content", "textures", "test.png");
                Directory.CreateDirectory(Path.GetDirectoryName(resource));
                File.WriteAllText(resource, "original bytes");
                ModStore.ApplyTo(root, new List<ModPackage> { package });
                Check(File.ReadAllText(resource) == "mod bytes", "模组真实写入隔离客户端目录", results);
                ModStore.RestoreAt(root);
                Check(File.ReadAllText(resource) == "original bytes", "模组恢复字节相同的原始资源", results);
                ModStore.ApplyTo(root, new List<ModPackage> { package });
                File.WriteAllText(resource, "external edit"); rejected = false;
                try { ModStore.RestoreAt(root); } catch (IOException) { rejected = true; }
                Check(rejected && File.ReadAllText(resource) == "external edit", "资源恢复发现外部修改时保留文件和备份", results);
                string badZip = Path.Combine(fixture, "bad-resources.zip");
                using (var zip = ZipFile.Open(badZip, ZipArchiveMode.Create)) zip.CreateEntry("content/../../escape.exe");
                rejected = false;
                try { ModStore.ImportZip(badZip, "Studio"); } catch (InvalidDataException) { rejected = true; }
                Check(rejected && ModStore.List().Count == 1, "模组导入拒绝目录穿越与可执行文件", results);

                string fontRoot = Path.Combine(fixture, "font-client");
                string familyPath = Path.Combine(fontRoot, "content", "fonts", "families", "BuilderSans.json");
                Directory.CreateDirectory(Path.GetDirectoryName(familyPath));
                const string originalFamily = "{\"name\":\"Builder Sans\",\"faces\":[{\"name\":\"Regular\",\"weight\":400,\"style\":\"normal\",\"assetId\":\"rbxasset://fonts/BuilderSans-Regular.otf\"}]}";
                File.WriteAllText(familyPath, originalFamily, new UTF8Encoding(false));
                ModPackage font = ModStore.ImportFiles("测试字体", "Player", "Font", new Dictionary<string, byte[]> {
                    { "content/fonts/RainCustom.ttf", new byte[] { 0, 1, 0, 0 } }
                });
                ModStore.ApplyTo(fontRoot, new List<ModPackage> { font });
                Check(File.Exists(Path.Combine(fontRoot, "content", "fonts", "RainCustom.ttf")) &&
                    File.ReadAllText(familyPath).Contains("rbxasset://fonts/RainCustom.ttf"), "游戏字体应用同步写入字体资源和 family 映射", results);
                ModStore.RestoreAt(fontRoot);
                Check(File.ReadAllText(familyPath) == originalFamily && !File.Exists(Path.Combine(fontRoot, "content", "fonts", "RainCustom.ttf")), "游戏字体恢复原始 family 映射和字体文件", results);
            }
            finally { ModStore.StoreRoot = previousRoot; }

            string accountsPath = Path.Combine(fixture, "editable-accounts.json");
            AccountProfile account = AccountProfilesStore.Add("before", accountsPath);
            AccountProfileEditor.Update(accountsPath, new[] { account.Id }, "after", false);
            Check(File.ReadAllText(accountsPath).Contains("after"), "账号别名重命名保持独立资料标识", results);
            AccountProfileEditor.Update(accountsPath, new[] { account.Id }, "", true);
            Check(File.ReadAllText(accountsPath).Contains("\"Accounts\":[]"), "移除账号记录仅修改名单，不删除浏览器资料", results);
            var prefs = new LauncherPreferences { AutoRejoin = true, AppearanceTheme = "Dark", LauncherFont = "Segoe UI", GradientAngle = 90 };
            PreferencesStore.Save(prefs, Path.Combine(fixture, "feature-preferences"));
            var loaded = PreferencesStore.Load(Path.Combine(fixture, "feature-preferences"));
            Check(loaded.AutoRejoin && loaded.AppearanceTheme == "Dark" && loaded.LauncherFont == "Segoe UI" && loaded.GradientAngle == 90, "连接与外观偏好保存读取往返", results);
        }

        private static void Check(bool condition, string label, List<string> results)
        {
            if (!condition) throw new InvalidOperationException("新增功能检查失败：" + label);
            results.Add("PASS " + label);
        }
    }
}
