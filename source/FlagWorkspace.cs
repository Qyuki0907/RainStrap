using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace RainStrap
{
    public sealed class FlagWorkspaceOptions
    {
        public bool Enabled { get; set; }
        public bool AllowlistOnly { get; set; }
        public string Target { get; set; }
        public Dictionary<string, uint> Nvidia { get; set; }
        public AssetWarpOptions AssetWarp { get; set; }
        public FlagWorkspaceOptions() { Enabled = true; AllowlistOnly = true; Target = "Player"; Nvidia = new Dictionary<string, uint>(); AssetWarp = new AssetWarpOptions(); }
        internal void Validate()
        {
            if (Target != "Player" && Target != "Studio" && Target != "Both") throw new InvalidDataException("FFlags 应用目标无效。");
            if (Nvidia == null || Nvidia.Count > 64 || AssetWarp == null) throw new InvalidDataException("FFlags 工作台配置无效。");
            foreach (var pair in Nvidia) { uint id; if (!UInt32.TryParse(pair.Key, out id) || !NvidiaDriver.ValidValue(id, pair.Value)) throw new InvalidDataException("不支持的 NVIDIA 设置编号或数值。"); }
            AssetWarp.Validate();
        }
    }
    public sealed class AssetWarpOptions
    {
        public bool Enabled { get; set; }
        public bool Textures { get; set; }
        public bool Decals { get; set; }
        public bool Images { get; set; }
        public bool Animations { get; set; }
        public bool Meshes { get; set; }
        public string Presence { get; set; }
        public bool Preload { get; set; }
        public int CacheGB { get; set; }
        public bool PreloadAvatar { get; set; }
        public bool PreloadRecent { get; set; }
        public string AvatarUserId { get; set; }
        public AssetWarpOptions() { Presence = "Off"; CacheGB = 2; PreloadAvatar = true; PreloadRecent = true; AvatarUserId = ""; }
        internal void Validate()
        {
            long id;
            if (!new[] { "Off", "Online", "Studio", "Offline" }.Contains(Presence) || CacheGB < 1 || CacheGB > 32 || AvatarUserId == null || (AvatarUserId.Length > 0 && (!Int64.TryParse(AvatarUserId, out id) || id <= 0))) throw new InvalidDataException("资源代理参数无效（缓存 1～32 GB，头像账号为数字 ID）。");
        }
        internal bool Remove(string typeId, string name)
        {
            int type; if (Int32.TryParse(typeId, out type) && type > 0) return (type == 63 && Textures) || (type == 13 && Decals) || (type == 1 && Images) || (type == 24 && Animations) || ((type == 40 || type == 4) && Meshes);
            name = (name ?? "").ToLowerInvariant(); return (Textures && (name == "texture" || name == "texturepack")) || (Decals && name == "decal") || (Images && name == "image") || (Animations && name == "animation") || (Meshes && (name == "mesh" || name == "meshpart"));
        }
    }
    internal static class FlagCatalog
    {
        internal const string AltEnterFullscreen = "FFlagHandleAltEnterFullscreenManually";
        internal static readonly string[] Mesh = { "DFIntCSGLevelOfDetailSwitchingDistance", "DFIntCSGLevelOfDetailSwitchingDistanceL12", "DFIntCSGLevelOfDetailSwitchingDistanceL23", "DFIntCSGLevelOfDetailSwitchingDistanceL34" };
        internal static readonly string[] Renderers = { "FFlagDebugGraphicsPreferD3D11", "FFlagDebugGraphicsPreferVulkan", "FFlagDebugGraphicsPreferOpenGL" };
        internal static readonly string[] PresetKeys = new[] { "FIntGrassMovementReducedMotionFactor", "FIntFRMMinGrassDistance", "FIntFRMMaxGrassDistance", "FFlagDebugSkyGray", "DFFlagTextureQualityOverrideEnabled", "DFIntTextureQualityOverride", "FIntDebugForceMSAASamples", "DFFlagDisableDPIScale", AltEnterFullscreen }.Concat(Mesh).Concat(Renderers).ToArray();
        internal static string Pretty(IDictionary<string, object> values)
        {
            var json = new JavaScriptSerializer(); return values.Count == 0 ? "{}" : "{\n" + String.Join(",\n", values.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => "  " + json.Serialize(x.Key) + ": " + json.Serialize(x.Value))) + "\n}";
        }
        internal static string Set(string text, IDictionary<string, object> changes)
        {
            var flags = FastFlagStore.Parse(text); foreach (var pair in changes) { if (pair.Value == null) flags.Remove(pair.Key); else flags[pair.Key] = pair.Value; } return Pretty(flags);
        }
        internal static object ParseValue(string text, string type)
        {
            if (type == "字符串") return text;
            bool flag; long integer; double number;
            if (type == "布尔" && Boolean.TryParse(text, out flag)) return flag;
            if (type == "数字" && Int64.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out integer)) return integer;
            if (type == "数字" && Double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && !Double.IsNaN(number) && !Double.IsInfinity(number)) return number;
            throw new InvalidDataException("值与选择的类型不匹配。");
        }
    }
    internal static class FlagAllowlist
    {
        internal const string Url = "https://clientsettingscdn.roblox.com/v2/settings/application/PCDesktopClient";
        private static readonly object Gate = new object();
        private static readonly string CachePath = Path.Combine(AppPaths.RainStrapData, "FastFlagAllowlist.json");
        private static HashSet<string> current;
        internal static string Status = "内置官方快照 · 2026-11-10";
        internal static readonly string[] Snapshot = new[] { "DFFlagDebugPauseVoxelizer", "DFFlagDisableDPIScale", "DFFlagTextureQualityOverrideEnabled", "DFIntTextureQualityOverride", "FFlagDebugSkyGray", "FFlagHandleAltEnterFullscreenManually", "FIntDebugForceMSAASamples", "FIntFRMMaxGrassDistance", "FIntFRMMinGrassDistance", "FIntGrassMovementReducedMotionFactor", RetiredGraphicsQuality.Override }.Concat(FlagCatalog.Mesh).Concat(FlagCatalog.Renderers).ToArray();
        internal static string[] Names()
        {
            lock (Gate) {
                if (current == null) {
                    current = new HashSet<string>(Snapshot, StringComparer.Ordinal);
                    try { if (File.Exists(CachePath) && new FileInfo(CachePath).Length <= 262144) { var saved = new JavaScriptSerializer().Deserialize<string[]>(File.ReadAllText(CachePath)); if (saved != null && saved.Length > 0 && saved.Length < 2000) { current = new HashSet<string>(saved, StringComparer.Ordinal); Status = "本地缓存 · " + File.GetLastWriteTime(CachePath).ToString("yyyy-MM-dd HH:mm"); } } } catch (Exception) { }
                }
                return current.OrderBy(x => x, StringComparer.Ordinal).ToArray();
            }
        }
        internal static bool Allowed(string name) { return Names().Contains(name, StringComparer.Ordinal); }
        internal static HashSet<string> Restriction(bool allowlistOnly)
        {
            return allowlistOnly ? new HashSet<string>(Names(), StringComparer.Ordinal) : null;
        }
        internal static string[] Parse(string text)
        {
            var json = new JavaScriptSerializer { MaxJsonLength = 16777216 }; var root = json.DeserializeObject(text) as IDictionary<string, object>; object settings, encoded, raw;
            if (root == null || !root.TryGetValue("applicationSettings", out settings) || !(settings is IDictionary<string, object>) || !((IDictionary<string, object>)settings).TryGetValue("DFStringAllowedPublicFlags", out encoded) || !(encoded is string)) throw new InvalidDataException("官方白名单响应不完整。");
            var list = json.DeserializeObject(Encoding.UTF8.GetString(Convert.FromBase64String((string)encoded))) as IDictionary<string, object>;
            if (list == null || !list.TryGetValue("Allowed", out raw) || !(raw is object[])) throw new InvalidDataException("官方白名单格式无效。");
            var names = ((object[])raw).Select(x => x as string).ToArray();
            if (names.Length == 0 || names.Length > 2000 || names.Any(x => String.IsNullOrWhiteSpace(x) || x.Length > 256 || x.Any(Char.IsControl))) throw new InvalidDataException("官方白名单为空或包含无效名称。");
            return names.Distinct(StringComparer.Ordinal).ToArray();
        }
        internal static string Refresh(CancellationToken cancel)
        {
            var names = Parse(ClientNetwork.Text(Url, cancel, 8388608)); Directory.CreateDirectory(Path.GetDirectoryName(CachePath));
            using (AtomicJsonFile.AcquireLock(CachePath)) AtomicJsonFile.Write(CachePath, new JavaScriptSerializer().Serialize(names), File.Exists(CachePath) ? File.ReadAllBytes(CachePath) : null, true);
            lock (Gate) { current = new HashSet<string>(names, StringComparer.Ordinal); Status = "官方在线更新 · " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"); }
            return names.Length + " 个官方允许的本地标志；允许写入不代表游戏实际采纳。";
        }
    }
    internal static class FlagDraftEdits
    {
        internal static string Import(string draft, string input, bool encoded)
        {
            if (input == null || input.Length > 1500000) throw new InvalidDataException("导入内容不能超过 1 MB（Base64 编码前）。");
            string json = encoded ? new UTF8Encoding(false, true).GetString(Convert.FromBase64String(input.Trim())) : input;
            if (Encoding.UTF8.GetByteCount(json) > 1048576) throw new InvalidDataException("JSON 不能超过 1 MB。");
            FastFlagStore.ValidateJson(json);
            var patch = FastFlagStore.Parse(json);
            if (patch.Count == 0) throw new InvalidDataException("JSON 中没有标志。");
            string next = FlagCatalog.Set(draft, patch); FastFlagStore.ValidateJson(next);
            if (Encoding.UTF8.GetByteCount(next) > 1048576) throw new InvalidDataException("合并后的配置超过 1 MB，未修改草稿。");
            return next;
        }
        internal static string Single(string draft, string name, string value, string type, string oldName)
        {
            name = (name ?? "").Trim();
            var patch = new Dictionary<string, object>();
            if (!String.IsNullOrEmpty(oldName) && oldName != name) {
                if (FastFlagStore.Parse(draft).ContainsKey(name)) throw new InvalidDataException("新名称已存在，请选择该条目编辑。");
                patch[oldName] = null;
            }
            patch[name] = FlagCatalog.ParseValue(value, type);
            string next = FlagCatalog.Set(draft, patch); FastFlagStore.ValidateJson(next);
            if (Encoding.UTF8.GetByteCount(next) > 1048576) throw new InvalidDataException("配置超过 1 MB。");
            return next;
        }
    }
    internal sealed class FlagTableRow
    {
        public string Tag { get; set; }
        public string Preset { get; set; }
        public string Name { get; set; }
        public string Value { get; set; }
        public string Kind { get; set; }
        internal static FlagTableRow From(KeyValuePair<string, object> pair, bool allowed)
        {
            return new FlagTableRow { Tag = allowed ? "允许" : "未核实", Preset = FlagCatalog.PresetKeys.Contains(pair.Key) ? "✓" : "✕", Name = pair.Key, Kind = pair.Value is string ? "字符串" : pair.Value is bool ? "布尔" : "数字", Value = pair.Value is bool ? pair.Value.ToString().ToLowerInvariant() : Convert.ToString(pair.Value, CultureInfo.InvariantCulture) };
        }
    }
}
