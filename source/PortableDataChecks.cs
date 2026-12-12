using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace RainStrap
{
    internal static class PortableDataChecks
    {
        private static void Check(bool value, string message, List<string> results)
        { if (!value) throw new InvalidOperationException("便携资料检查失败：" + message); results.Add("PASS " + message); }
        private static void Write(string file, string value)
        { file = PortableData.IoPath(file); Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllText(file, value, new UTF8Encoding(false)); }
        internal static void Run(string fixture, List<string> results)
        {
            string parent = Path.Combine(fixture, "portable 中文 空格"), root = Path.Combine(parent, "RainStrapData"), legacy = Path.Combine(parent, "Old"), accounts = Path.Combine(parent, "OldAccounts");
            PortableData.Ensure(root); PortableData.Ensure(root);
            Check(PortableData.Folders.Length == 6 && PortableData.Folders.All(name => Directory.Exists(Path.Combine(root, name))), "首次运行幂等创建六个资料子目录，包括 Version", results);
            ClientInstallStore.EnsureOwned(Path.Combine(root, "Version"));
            Check(File.Exists(Path.Combine(root, "Version", ".rainstrap-client")), "预创建 Version 不妨碍客户端下载所有权验证", results);
            string background = Path.Combine(legacy, "Appearance", "background.png"), video = Path.Combine(legacy, "Appearance", "background.mp4");
            Write(background, "fixture image"); Write(video, "fixture video");
            var serializer = new JavaScriptSerializer();
            Write(Path.Combine(legacy, "preferences.json"), serializer.Serialize(new LauncherPreferences { BackgroundImage = background, Appearance = new AppearanceOptions { VideoPath = video } }));
            Write(Path.Combine(legacy, "music.json"), "{\"RememberPlayback\":true}");
            Write(Path.Combine(legacy, "music-cookie-Netease.bin"), "encrypted-fixture-only");
            Write(Path.Combine(legacy, "music.json.rainstrap-backup-old"), "do not import backups");
            Write(Path.Combine(legacy, "apply-transient.json"), "do not import requests");
            Write(Path.Combine(legacy, "Appearance", "Presets", "my-theme.json"), serializer.Serialize(new AppearancePreset { Image = background }));
            Write(Path.Combine(legacy, "Appearance", "Fonts", "fixture", "font.ttf"), "fixture-font");
            Write(Path.Combine(legacy, "FFlagProfiles", "test.json"), "{}");
            Write(Path.Combine(legacy, "Mods", "custom.txt"), "custom");
            Write(Path.Combine(accounts, "settings.json"), "{\"Accounts\":[]}");
            Write(Path.Combine(accounts, "BrowserProfiles", "fixture", "Default", "Preferences"), "profile-settings");
            Write(Path.Combine(accounts, "BrowserProfiles", "fixture", "Default", "Cache", "cache"), "skip-cache");
            Write(Path.Combine(accounts, "BrowserProfiles", "fixture", "SingletonLock"), "skip-lock");
            Write(Path.Combine(legacy, "client-install.json"), serializer.Serialize(new ManagedClientState { Root = Path.Combine(parent, "ExternalClient"), Active = "version-1111111111111111" }));
            PortableData.Migrate(root, legacy, accounts);
            Check(File.ReadAllText(Path.Combine(root, "Music", "music-cookie-Netease.bin")) == "encrypted-fixture-only" && File.Exists(Path.Combine(root, "Music", "music.json")), "音乐记忆和加密登录原字节复制到 Music", results);
            Check(File.Exists(Path.Combine(root, "Account", "settings.json")) && File.Exists(Path.Combine(root, "Account", "BrowserProfiles", "fixture", "Default", "Preferences")), "账号列表和独立浏览器资料归入 Account", results);
            Check(!Directory.Exists(Path.Combine(root, "Account", "BrowserProfiles", "fixture", "Default", "Cache")) && !File.Exists(Path.Combine(root, "Account", "BrowserProfiles", "fixture", "SingletonLock")), "浏览器缓存和运行锁不进入迁移", results);
            Check(File.Exists(Path.Combine(root, "Custom Color", "my-theme.json")) && File.Exists(Path.Combine(root, "Resources", "Fonts", "fixture", "font.ttf")) && File.Exists(Path.Combine(root, "Resources", "Mods", "custom.txt")), "主题方案、字体和模组进入各自目录", results);
            string migrated = File.ReadAllText(Path.Combine(root, "config", "preferences.json"));
            Check(migrated.Contains("Resources/background.png") && migrated.Contains("Resources/background.mp4") && File.Exists(Path.Combine(root, "Resources", "background.mp4")), "背景资源迁移并转换为可移动引用", results);
            Check(!File.Exists(Path.Combine(root, "config", "apply-transient.json")) && !File.Exists(Path.Combine(root, "Music", "music.json.rainstrap-backup-old")), "迁移不导入旧临时请求和历史备份", results);
            var external = serializer.Deserialize<ManagedClientState>(File.ReadAllText(Path.Combine(root, "config", "client-install.json")));
            Check(external.Root == Path.Combine(parent, "ExternalClient") && external.Active == "version-1111111111111111", "已有外部客户端位置和选用版本保持有效", results);
            Write(Path.Combine(root, "Music", "music.json"), "new data"); PortableData.Migrate(root, legacy, accounts);
            Check(File.ReadAllText(Path.Combine(root, "Music", "music.json")) == "new data" && File.Exists(background), "重复启动不覆盖新数据，旧资料保持原样", results);
            string copied = Path.Combine(parent, "Moved", "RainStrapData");
            Check(PortableData.ResourcePath("Resources/background.mp4", copied, false) == Path.Combine(copied, "Resources", "background.mp4"), "整个资料文件夹移动后背景路径重定位", results);
            bool rejected = false; try { PortableData.ResourcePath("Resources/../../outside", root, false); } catch (InvalidDataException) { rejected = true; }
            Check(rejected, "可移动背景引用拒绝目录越界", results);
            string oldDefault = Path.Combine(parent, "OldDefault"), newDefault = Path.Combine(parent, "DefaultData");
            Write(Path.Combine(oldDefault, "Client", ".rainstrap-client"), "RainStrapClient/v1");
            Write(Path.Combine(oldDefault, "Client", "Versions", "version-2222222222222222", ".rainstrap-complete"), "complete");
            Write(Path.Combine(oldDefault, "client-install.json"), serializer.Serialize(new ManagedClientState { Root = Path.Combine(oldDefault, "Client"), Active = "version-2222222222222222" }));
            PortableData.Migrate(newDefault, oldDefault, Path.Combine(parent, "absent"));
            var state = serializer.Deserialize<ManagedClientState>(File.ReadAllText(Path.Combine(newDefault, "config", "client-install.json")));
            Check(state.Root == "Version" && File.Exists(Path.Combine(newDefault, "Version", "Versions", state.Active, ".rainstrap-complete")), "旧默认下载目录归入 Version，客户端状态使用可移动引用", results);
            Check(new ManagedClientState().Root == AppPaths.VersionRoot && AppPaths.MusicData == Path.Combine(AppPaths.DataRoot, "Music") && AppPaths.CustomColor == Path.Combine(AppPaths.DataRoot, "Custom Color"), "所有模块默认使用便携布局，Roblox 官方安装路径独立保留", results);
            Check(Program.Verification && AppPaths.DataRoot.StartsWith(Program.VerificationDirectory, StringComparison.OrdinalIgnoreCase), "验证运行资料隔离，不迁移真实账号和音乐配置", results);
            string retry = Path.Combine(parent, "RetryData"), busy = Path.Combine(parent, "BusyLegacy"), busyFile = Path.Combine(busy, "music.json");
            Write(busyFile, "source"); PortableData.Ensure(retry); Write(Path.Combine(retry, "config", "preferences.json"), "{}");
            bool failed = false;
            using (var locked = new FileStream(busyFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
                try { PortableData.Migrate(retry, busy, Path.Combine(parent, "absent")); } catch (IOException) { failed = true; }
            }
            Check(failed && !File.Exists(Path.Combine(retry, "config", "migration-v1.complete")) && File.Exists(Path.Combine(retry, "config", "migration-errors.txt")), "迁移锁定文件失败时保留可重试状态与错误详情", results);
            PortableData.Migrate(retry, busy, Path.Combine(parent, "absent"));
            Check(File.ReadAllText(Path.Combine(retry, "Music", "music.json")) == "source" && File.Exists(Path.Combine(retry, "config", "migration-v1.complete")) && !File.Exists(Path.Combine(retry, "config", "migration-errors.txt")), "解除文件占用后可重试迁移，成功时清除错误状态", results);
            bool legacyPaths, blockLongPaths;
            Check(AppContext.TryGetSwitch("Switch.System.IO.UseLegacyPathHandling", out legacyPaths) && !legacyPaths && AppContext.TryGetSwitch("Switch.System.IO.BlockLongPaths", out blockLongPaths) && !blockLongPaths, "单文件释放的 CLR 配置实际启用现代长路径处理", results);
            string longAccounts = Path.Combine(parent, "LongAccounts"), longData = Path.Combine(parent, "LongData");
            string suffix = Path.Combine("BrowserProfiles", "fixture", "Default", "Extensions");
            while (Path.Combine(longAccounts, suffix).Length < 320) suffix = Path.Combine(suffix, "extension-resources-0123456789abcdef");
            string longFile = Path.Combine(longAccounts, suffix, "googlesyndication-adsbygoogle.js");
            Write(longFile, "long-path-fixture"); PortableData.Migrate(longData, Path.Combine(parent, "absent"), longAccounts);
            string longTarget = Path.Combine(longData, "Account", suffix, "googlesyndication-adsbygoogle.js");
            Check(longFile.Length > 260 && longTarget.Length > 260 && File.ReadAllText(PortableData.IoPath(longTarget)) == "long-path-fixture", "真实超过 260 字符的浏览器扩展路径完整迁移", results);
            Check(File.ReadAllText(PortableData.IoPath(longFile)) == "long-path-fixture" && File.Exists(Path.Combine(longData, "config", "migration-v1.complete")), "长路径迁移完成后写入完成标记且保留原文件", results);
            string edgeAccounts = Path.Combine(parent, "EdgeAccounts"), edgeData = Path.Combine(parent, "EdgeData");
            string targetFolder = Path.Combine(edgeData, "Account", "BrowserProfiles", "fixture");
            int nameLength = Math.Max(20, 248 - targetFolder.Length - 1);
            string boundaryName = new string('x', nameLength - 3) + ".js";
            string edgeFile = Path.Combine(edgeAccounts, "BrowserProfiles", "fixture", boundaryName);
            Write(edgeFile, "boundary-fixture"); PortableData.Migrate(edgeData, Path.Combine(parent, "absent"), edgeAccounts);
            string edgeTarget = Path.Combine(targetFolder, boundaryName);
            Check(edgeTarget.Length < 260 && (edgeTarget + ".migration-" + new string('0', 32)).Length >= 260 && File.ReadAllText(edgeTarget) == "boundary-fixture", "复现并修复最终路径正常但临时后缀超长的迁移失败", results);
        }
    }
}
