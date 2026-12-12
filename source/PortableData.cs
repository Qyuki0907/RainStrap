using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace RainStrap
{
    internal static class PortableData
    {
        internal static readonly string[] Folders = { "config", "Account", "Music", "Custom Color", "Resources", "Version" };
        internal static void Initialize()
        {
            Ensure(AppPaths.DataRoot);
            if (Program.Verification) return;
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            Migrate(AppPaths.DataRoot, Path.Combine(local, "RainStrap"), Path.Combine(local, "RobloxDK"));
        }

        internal static void Ensure(string root)
        {
            foreach (string folder in Folders) Directory.CreateDirectory(Path.Combine(root, folder));
        }

        internal static void Migrate(string root, string legacy, string accounts)
        {
            Ensure(root);
            string config = Path.Combine(root, "config"), marker = Path.Combine(config, "migration-v1.complete");
            if (File.Exists(marker)) return;
            using (var gate = new FileStream(Path.Combine(config, "migration.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)) {
                if (File.Exists(marker)) return;
                var failures = new List<string>();
                if (Directory.Exists(legacy)) {
                    foreach (string source in Directory.GetFiles(legacy)) {
                        string name = Path.GetFileName(source);
                        bool music = name == "music.json" || name.StartsWith("music-cookie-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".bin", StringComparison.OrdinalIgnoreCase);
                        if (music || new[] { "preferences.json", "client-install.json", "FastFlagAllowlist.json", "protocol-association-backup.json", "nvidia-owned.json", "assetwarp-certificate.txt" }.Contains(name))
                            Copy(source, Path.Combine(root, music ? "Music" : "config", name), failures);
                    }
                    Tree(Path.Combine(legacy, "FFlagProfiles"), Path.Combine(config, "FFlagProfiles"), failures);
                    Tree(Path.Combine(legacy, "Mods"), Path.Combine(root, "Resources", "Mods"), failures);
                    Tree(Path.Combine(legacy, "Appearance", "Presets"), Path.Combine(root, "Custom Color"), failures);
                    Tree(Path.Combine(legacy, "Appearance", "Fonts"), Path.Combine(root, "Resources", "Fonts"), failures);
                    string appearance = Path.Combine(legacy, "Appearance");
                    if (Directory.Exists(appearance)) foreach (string file in Directory.GetFiles(appearance)) Copy(file, Path.Combine(root, "Resources", Path.GetFileName(file)), failures);
                    Tree(Path.Combine(legacy, "Client"), Path.Combine(root, "Version"), failures);
                }
                Tree(Path.Combine(accounts, "BrowserProfiles"), Path.Combine(root, "Account", "BrowserProfiles"), failures);
                Copy(Path.Combine(accounts, "settings.json"), Path.Combine(root, "Account", "settings.json"), failures);
                RewriteMigrated(Path.Combine(config, "preferences.json"), root, legacy, failures);
                string presets = Path.Combine(root, "Custom Color");
                foreach (string path in Directory.GetFiles(presets, "*.json")) RewriteMigrated(path, root, legacy, failures);
                RewriteClient(Path.Combine(config, "client-install.json"), root, legacy, failures);
                if (failures.Count != 0) {
                    File.WriteAllLines(Path.Combine(config, "migration-errors.txt"), failures, new UTF8Encoding(false));
                    throw new IOException("旧资料未完全迁移，原资料已保留。请关闭旧版 Rain Strap 和账号浏览器后重试。详情：" + Path.Combine(config, "migration-errors.txt"));
                }
                File.WriteAllText(marker, "RainStrap portable layout v1\r\n", new UTF8Encoding(false));
                string errors = Path.Combine(config, "migration-errors.txt"); if (File.Exists(errors)) File.Delete(errors);
            }
        }

        private static bool Link(string path) { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        internal static string IoPath(string path)
        {
            if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) return path;
            string full = Path.GetFullPath(path);
            return full.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + full.Substring(2) : @"\\?\" + full;
        }
        private static void Tree(string source, string target, List<string> failures)
        {
            source = IoPath(source); target = IoPath(target);
            if (!Directory.Exists(source)) return;
            try {
                if (Link(source)) { failures.Add("未复制链接目录：" + source); return; }
                Directory.CreateDirectory(target);
                foreach (string file in Directory.GetFiles(source)) {
                    string name = Path.GetFileName(file);
                    if (name.StartsWith("Singleton", StringComparison.OrdinalIgnoreCase) || name == "lockfile" || name == "LOCK" || name == "DevToolsActivePort") continue;
                    Copy(file, Path.Combine(target, name), failures);
                }
                foreach (string dir in Directory.GetDirectories(source)) {
                    string name = Path.GetFileName(dir);
                    if (new[] { "Cache", "Code Cache", "GPUCache", "ShaderCache", "GrShaderCache", "DawnCache", "CacheStorage", "Crashpad" }.Contains(name)) continue;
                    Tree(dir, Path.Combine(target, name), failures);
                }
            } catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException)) throw; failures.Add(source + "：" + ex.Message); }
        }
        private static void Copy(string source, string target, List<string> failures)
        {
            source = IoPath(source); target = IoPath(target);
            if (!File.Exists(source) || File.Exists(target)) return;
            string temporary = Path.Combine(Path.GetDirectoryName(target), ".rs-" + Guid.NewGuid().ToString("N") + ".tmp");
            try {
                if (Link(source)) throw new IOException("不能迁移文件链接。");
                Directory.CreateDirectory(Path.GetDirectoryName(target)); File.Copy(source, temporary); File.SetAttributes(temporary, FileAttributes.Normal);
                if (!File.Exists(target)) File.Move(temporary, target);
            } catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException)) throw; failures.Add(source + "：" + ex.Message); }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        private static string RelativeTo(string path, string root)
        {
            if (!Path.IsPathRooted(path ?? "")) return null;
            string prefix = Path.GetFullPath(root).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(path);
            return full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? full.Substring(prefix.Length) : null;
        }
        private static void RewriteMigrated(string path, string root, string legacy, List<string> failures)
        {
            if (!File.Exists(path)) return;
            try {
                byte[] original = File.ReadAllBytes(path);
                string before = Encoding.UTF8.GetString(original).TrimStart('\uFEFF');
                string after = MapJson(before, delegate(string value) {
                    string relative = RelativeTo(value, Path.Combine(legacy, "Appearance"));
                    return relative == null ? value : "Resources/" + relative.Replace('\\', '/');
                });
                if (before != after) using (AtomicJsonFile.AcquireLock(path)) AtomicJsonFile.Write(path, after, original, true);
            } catch (Exception ex) { failures.Add(path + "：" + ex.Message); }
        }
        private static void RewriteClient(string path, string root, string legacy, List<string> failures)
        {
            if (!File.Exists(path)) return;
            try {
                var serializer = new JavaScriptSerializer();
                byte[] before = File.ReadAllBytes(path);
                var value = serializer.Deserialize<ManagedClientState>(Encoding.UTF8.GetString(before).TrimStart('\uFEFF'));
                if (value != null && String.Equals(value.Root, Path.Combine(legacy, "Client"), StringComparison.OrdinalIgnoreCase)) {
                    value.Root = "Version"; using (AtomicJsonFile.AcquireLock(path)) AtomicJsonFile.Write(path, serializer.Serialize(value), before, true);
                }
            } catch (Exception ex) { failures.Add(path + "：" + ex.Message); }
        }
        internal static string ResourcePath(string value, bool store)
        { return ResourcePath(value, AppPaths.DataRoot, store); }
        internal static string ResourcePath(string value, string root, bool store)
        {
            if (String.IsNullOrEmpty(value)) return value;
            if (store) {
                string relative = RelativeTo(value, Path.Combine(root, "Resources"));
                return relative == null ? value : "Resources/" + relative.Replace('\\', '/');
            }
            if (value.StartsWith("Resources/", StringComparison.Ordinal)) {
                string path = Path.GetFullPath(Path.Combine(root, value.Replace('/', Path.DirectorySeparatorChar)));
                if (RelativeTo(path, Path.Combine(root, "Resources")) == null) throw new InvalidDataException("背景资源路径越界。");
                return path;
            }
            return value;
        }
        internal static string ResourceJson(string json, bool store)
        { return MapJson(json, delegate(string value) { return ResourcePath(value, store); }); }
        private static string MapJson(string json, Func<string, string> map)
        {
            try {
                var serializer = new JavaScriptSerializer { MaxJsonLength = 16777216 };
                object document = serializer.DeserializeObject(json); Map(document, map); return serializer.Serialize(document);
            } catch (ArgumentException ex) { throw new InvalidDataException("配置 JSON 无效，原文件未修改。", ex); }
        }
        private static void Map(object value, Func<string, string> map)
        {
            var dictionary = value as IDictionary<string, object>;
            if (dictionary != null) foreach (string key in dictionary.Keys.ToArray()) {
                var text = dictionary[key] as string;
                if (text != null && (key == "BackgroundImage" || key == "Image" || key == "VideoPath")) dictionary[key] = map(text);
                else Map(dictionary[key], map);
            }
            var array = value as object[]; if (array != null) foreach (object item in array) Map(item, map);
        }
    }
}
