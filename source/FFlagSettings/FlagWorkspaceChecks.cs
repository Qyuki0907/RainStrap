using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace RainStrap
{
    internal static class FlagWorkspaceChecks
    {
        private static void Check(bool condition, string message, List<string> results) { if (!condition) throw new InvalidOperationException("FFlags 检查失败：" + message); results.Add("PASS " + message); }
        private static bool Reject(Action action) { try { action(); return false; } catch (Exception) { return true; } }
        private static AssetHttp Http(string text, bool response, bool head) { using (var stream = new MemoryStream(Encoding.ASCII.GetBytes(text))) return AssetHttp.Read(stream, response, head); }
        internal static int NetworkCheck(string output)
        {
            output = Path.GetFullPath(output); Directory.CreateDirectory(output); var results = new List<string>();
            string response = ClientNetwork.Text(FlagAllowlist.Url, CancellationToken.None, 8388608); var names = FlagAllowlist.Parse(response);
            File.WriteAllText(Path.Combine(output, "official-allowlist-live.json"), jsonText(names));
            Check(names.Contains("DFIntTextureQualityOverride"), "真实官方设置接口包含纹理质量标志", results);
            results.Add("INFO 官方实时白名单 " + names.Length + " 项；旧 FFlagFixGraphicsQuality：" + (names.Contains("FFlagFixGraphicsQuality") ? "允许" : "不在白名单"));
            string player = RobloxLocator.FindLatestPlayer(); if (player == null) throw new FileNotFoundException("未找到可只读校验的官方客户端。");
            ClientSignature.Verify(player); results.Add("PASS 当前本地 RobloxPlayerBeta.exe 通过官方 Authenticode 校验（只读）");
            string config = Path.Combine(output, "isolated-client", "ClientSettings", "ClientAppSettings.json");
            var preferences = new LauncherPreferences { TextureQuality = 3, MsaaSamples = 4 };
            GraphicsSettings.ApplyConfiguration(config, preferences, () => { });
            var installed = FastFlagStore.Parse(File.ReadAllText(config));
            Check(installed["DFIntTextureQualityOverride"].ToString() == "3" && installed["FIntDebugForceMSAASamples"].ToString() == "4" && !installed.ContainsKey(RetiredGraphicsQuality.Override), "保留的纹理与抗锯齿覆盖在隔离文件写入，不再生成旧画质覆盖", results);
            try { results.Add("INFO NVIDIA 只读检测：" + NvidiaDriver.Probe()); var driverValues = NvidiaDriver.ReadCurrent(); results.Add("INFO NVIDIA 成功只读读取 " + driverValues.Count + " 项；未调用保存设置接口。"); } catch (Exception error) { results.Add("INFO NVIDIA 只读检测未完成：" + error.Message); }
            results.Add("INFO 官方资源上游真实 TLS 转发：" + AssetWarpRuntime.ProbeUpstream());
            results.Add("INFO 未关闭、启动、注入或修改正在运行的 Roblox；未安装代理证书、修改系统 hosts 或驱动。磁盘覆盖不是游戏实际采纳的证明。");
            File.WriteAllLines(Path.Combine(output, "flag-network-results.txt"), results, new UTF8Encoding(false)); return 0;
        }
        private static string jsonText(string[] names) { return new JavaScriptSerializer().Serialize(names); }
        internal static void Run(string fixture, List<string> results)
        {
            var json = new JavaScriptSerializer();
            string encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(json.Serialize(new { Allowed = FlagAllowlist.Snapshot })));
            var decoded = FlagAllowlist.Parse(json.Serialize(new { applicationSettings = new { DFStringAllowedPublicFlags = encoded } }));
            Check(decoded.Length == 18 && decoded.Contains("DFIntTextureQualityOverride"), "解析官方 Base64 白名单格式，保留真实 18 项快照", results);
            Check(Reject(() => FlagAllowlist.Parse("{}")) && Reject(() => FlagAllowlist.Parse("{\"applicationSettings\":{\"DFStringAllowedPublicFlags\":\"broken\"}}")), "损坏白名单响应被拒绝，不替换已核实列表", results);
            string patched = FlagCatalog.Set("{\"FFlagForeign\":false,\"FStringKeep\":\"中文\"}", new Dictionary<string, object> { { FlagCatalog.Mesh[0], "10" }, { "FFlagForeign", null } });
            var parsed = FastFlagStore.Parse(patched);
            Check(parsed.Count == 2 && parsed[FlagCatalog.Mesh[0]].ToString() == "10" && parsed["FStringKeep"].ToString() == "中文", "预设补丁只增删选中键，保留未知项及中文字符串", results);
            Check((bool)FlagCatalog.ParseValue("true", "布尔") && (long)FlagCatalog.ParseValue("21", "数字") == 21 && Reject(() => FlagCatalog.ParseValue("NaN", "数字")), "表格值类型严格解析并拒绝无效数值", results);
            string merged = FlagDraftEdits.Import("{\"FIntKeep\":1,\"FFlagReplace\":false}", "{\"FFlagReplace\":true,\"FStringChinese\":\"中文\"}", false);
            var imported = FastFlagStore.Parse(merged);
            Check(imported.Count == 3 && imported["FFlagReplace"] is bool && (bool)imported["FFlagReplace"] && imported["FStringChinese"].ToString() == "中文", "JSON 导入原子合并、同名覆盖、保留类型与未选项", results);
            Check(FlagDraftEdits.Import("{}", Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"FIntBase64\":21}")), true).Contains("FIntBase64") && Reject(() => FlagDraftEdits.Import(merged, "{invalid", false)) && Reject(() => FlagDraftEdits.Import(merged, "{\"FFlagObject\":{}}", false)), "Base64 导入有效，错误 JSON 与嵌套对象不改草稿", results);
            string renamed = FlagDraftEdits.Single(merged, "FIntRenamed", "21", "数字", "FIntKeep");
            Check(!FastFlagStore.Parse(renamed).ContainsKey("FIntKeep") && FastFlagStore.Parse(renamed)["FIntRenamed"].ToString() == "21" && Reject(() => FlagDraftEdits.Single(merged, "FFlagReplace", "21", "数字", "FIntKeep")), "单项重命名保留类型并拒绝覆盖另一已有名称", results);
            Check(Reject(() => FlagDraftEdits.Import("{}", new string('a', 1500001), false)) && Reject(() => FlagDraftEdits.Single("{}", "", "true", "布尔", null)), "导入大小与空标志名称验证", results);
            var options = new FlagWorkspaceOptions(); options.Nvidia["7573135"] = unchecked((uint)-32); options.Validate();
            Check(NvidiaDriver.ValidValue(7573135, unchecked((uint)-32)) && !NvidiaDriver.ValidValue(277041154, 1001) && !NvidiaDriver.ValidValue(123, 0), "驱动值验证覆盖负 LOD、FPS 上限及未知设置编号", results);
            options.AssetWarp.CacheGB = 33; Check(Reject(options.Validate), "拒绝越界资源缓存容量", results); options.AssetWarp.CacheGB = 2;
            string directory = Path.Combine(fixture, "flag-workspace"); Directory.CreateDirectory(directory);
            var preferences = new LauncherPreferences { Flags = options, FastFlagsJson = patched }; PreferencesStore.Save(preferences, directory);
            var loaded = PreferencesStore.Load(directory);
            Check(loaded.Flags.Enabled && loaded.Flags.Target == "Player" && loaded.Flags.Nvidia["7573135"] == unchecked((uint)-32) && !loaded.Flags.AssetWarp.Enabled, "新增工作台与驱动参数保存往返，代理默认不启动", results);
            string settingsPath = Path.Combine(directory, "preferences.json"); var legacy = json.DeserializeObject(File.ReadAllText(settingsPath)) as Dictionary<string, object>; legacy.Remove("Flags"); File.WriteAllText(settingsPath, json.Serialize(legacy));
            Check(PreferencesStore.Load(directory).Flags.Enabled && PreferencesStore.Load(directory).Flags.AssetWarp.CacheGB == 2, "2.5 偏好自动补充工作台默认值", results);
            Check(GraphicsApplyService.ResolveTargets("Studio", () => "player", () => "studio").Single() == "studio" && GraphicsApplyService.ResolveTargets("Both", () => "player", () => "studio").Length == 2, "Player / Studio / 两者解析到独立目标", results);
            Check(Reject(() => GraphicsApplyService.ResolveTargets("Both", () => "player", () => null)), "两者模式在 Studio 缺失时预检失败，不开始部分写入", results);
            string config = Path.Combine(directory, "ClientSettings", "ClientAppSettings.json"); Directory.CreateDirectory(Path.GetDirectoryName(config)); const string original = "{\"FFlagForeign\":true}"; File.WriteAllText(config, original);
            preferences.Flags.Enabled = false; GraphicsSettings.ApplyConfiguration(config, preferences, () => { });
            Check(File.ReadAllText(config) == original, "关闭 FFlags 管理后不写文件、不撤销原配置", results);
            preferences.Flags.Enabled = true;
            CheckQualityRetirement(directory, results);

            var message = Http("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n3\r\nabc\r\n2\r\nde\r\n0\r\n\r\n", true, false);
            Check(Encoding.ASCII.GetString(message.Body) == "abcde" && !message.Headers.ContainsKey("Transfer-Encoding"), "资源 HTTP 分块解析并还原有界响应体", results);
            Check(Http("HTTP/1.1 200 OK\r\nContent-Length: 12345\r\n\r\n", true, true).Body.Length == 0 && Http("HTTP/1.1 204 No Content\r\n\r\n", true, false).Body.Length == 0, "HEAD 与 204 响应不等待不存在的内容", results);
            Check(Reject(() => Http("POST / HTTP/1.1\r\nContent-Length: 0\r\nContent-Length: 1\r\n\r\na", false, false)) && Reject(() => Http("HTTP/1.1 200 OK\r\nContent-Length: 50331649\r\n\r\n", true, false)), "拒绝重复分帧头、超大响应和请求走私歧义", results);
            Check(Reject(() => Http("HTTP/1.1 200 OK\r\nContent-Length: 3\r\n\r\na", true, false)), "截断的响应体不会作为完整资源缓存", results);
            message = Http("HTTP/1.1 200 OK\r\nContent-Length: 0\r\nSet-Cookie: a=1\r\nSet-Cookie: b=2\r\n\r\n", true, false);
            using (var stream = new MemoryStream()) { message.Write(stream, false); Check(Encoding.ASCII.GetString(stream.ToArray()).Contains("Set-Cookie: b=2"), "转发合法重复 Set-Cookie，不丢失上游响应头", results); }
            var removal = new AssetWarpOptions { Textures = true, Decals = true, Images = true, Animations = true, Meshes = true };
            string batch = "[{\"assetTypeId\":63},{\"assetTypeId\":13},{\"assetTypeId\":1},{\"assetTypeId\":24},{\"assetTypeId\":40},{\"assetTypeId\":4},{\"assetTypeId\":3,\"requestId\":\"keep\"}]";
            string filtered = Encoding.UTF8.GetString(AssetWarpRuntime.FilterBatch(Encoding.UTF8.GetBytes(batch), removal));
            Check(((object[])json.DeserializeObject(filtered)).Length == 1 && filtered.Contains("keep"), "五类资源过滤仅移除指定类型，保留音频请求", results);
            Check(Encoding.UTF8.GetString(AssetWarpRuntime.TransformPresence(Encoding.UTF8.GetBytes("{\"sessionInfo\":{\"clientType\":\"Player\",\"location\":\"Game\",\"sessionId\":\"keep\"}}"), "Studio")).Contains("\"clientType\":\"Studio\"") && Encoding.UTF8.GetString(AssetWarpRuntime.TransformPresence(Encoding.UTF8.GetBytes("{}"), "Online")).Contains("Website"), "状态转换兼容大小写并保留原会话标识", results);
            Check(AssetWarpRuntime.PublicCdn("https://t1.rbxcdn.com/abc") && !AssetWarpRuntime.PublicCdn("https://rbxcdn.com.evil.test/abc") && !AssetWarpRuntime.PublicCdn("http://t1.rbxcdn.com/abc") && !AssetWarpRuntime.PublicCdn("https://user@t1.rbxcdn.com/abc"), "预取仅接受官方 HTTPS CDN 地址，拒绝伪域名和用户凭据", results);
            string hosts = "# existing\r\n127.0.0.1 localhost\r\n" + AssetWarpRouting.Marker + "1-2\r\n127.0.0.1 assetdelivery.roblox.com # RainStrap AssetWarp 1-2\r\n0.0.0.0 unrelated.example # RainStrap AssetWarp 1-2\r\n";
            string cleaned = AssetWarpRouting.RemoveOwnLines(hosts);
            Check(cleaned == "# existing\r\n127.0.0.1 localhost\r\n0.0.0.0 unrelated.example # RainStrap AssetWarp 1-2\r\n" && AssetWarpRouting.RemoveSession(hosts, "3-4") == hosts, "路由恢复只撤销自身受管域名，保留其他 hosts 行与换行格式", results);
            string fakeHosts = Path.Combine(directory, "hosts-fixture"); File.WriteAllText(fakeHosts, hosts); AssetWarpRouting.EditHosts(fakeHosts, AssetWarpRouting.RemoveOwnLines);
            Check(File.ReadAllText(fakeHosts) == cleaned, "在隔离 hosts 文件验证独占读取、变换和写回", results);
            Check(AssetWarpRouting.Helper(new[] { "--assetwarp-route", "invalid", "0", "0" }) != 0, "路由助手拒绝无效父进程参数，未触碰系统 hosts", results);
            string priorCache = AssetWarpCache.Root; AssetWarpCache.Root = Path.Combine(directory, "asset-cache");
            try {
                byte[] data = Encoding.UTF8.GetBytes("资源 fixture"), read; string type; string key = AssetWarpCache.Key("https://t1.rbxcdn.com/content");
                AssetWarpCache.Save(key, data, "application/octet-stream", "123", 1);
                Check(AssetWarpCache.Read(key, out read, out type) && read.SequenceEqual(data), "隔离缓存真实落盘，读取前校验内容 SHA-256", results);
                File.WriteAllBytes(Path.Combine(AssetWarpCache.Root, "Data", key + ".bin"), new byte[] { 1 });
                Check(!AssetWarpCache.Read(key, out read, out type) && !AssetWarpCache.Read("../outside", out read, out type), "损坏缓存和路径穿越请求被拒绝", results);
                File.WriteAllText(Path.Combine(AssetWarpCache.Root, "keep.txt"), "keep"); AssetWarpCache.Clear();
                Check(File.Exists(Path.Combine(AssetWarpCache.Root, "keep.txt")) && !Directory.Exists(Path.Combine(AssetWarpCache.Root, "Data")), "缓存清理只删除受管 Data 子目录，保留旁边文件", results);
            } finally { AssetWarpCache.Root = priorCache; }
            CheckTls(results);
        }
        private static void CheckQualityRetirement(string directory, List<string> results)
        {
            var json = new JavaScriptSerializer();
            string root = Path.Combine(directory, "retired-quality"); Directory.CreateDirectory(root);
            string oldFlags = FlagCatalog.Pretty(new Dictionary<string, object> { { RetiredGraphicsQuality.Override, "21" }, { RetiredGraphicsQuality.Menu, "True" }, { "FStringKeep", "中文" } });
            var old = new LauncherPreferences { FastFlagsJson = oldFlags, TextureQuality = 2, MsaaSamples = 2 };
            old.Flags.AllowlistOnly = false;
            var fields = json.DeserializeObject(json.Serialize(old)) as Dictionary<string, object>;
            ((Dictionary<string, object>)fields["Flags"]).Remove("AllowlistOnly");
            fields.Remove("GraphicsQualityMigrationVersion");
            string path = Path.Combine(root, "preferences.json"), raw = json.Serialize(fields); File.WriteAllText(path, raw);
            var migrated = PreferencesStore.Load(root); var flags = FastFlagStore.Parse(migrated.FastFlagsJson);
            Check(flags.Count == 1 && flags["FStringKeep"].ToString() == "中文" && migrated.TextureQuality == 2 && migrated.MsaaSamples == 2 && migrated.GraphicsQualityMigrationVersion == 1 && migrated.Flags.AllowlistOnly, "旧偏好默认启用白名单限制，保留其他 FFlags 草稿和画质设置", results);
            Check(File.ReadAllText(path) == raw, "加载迁移仅更新内存草稿，未保存前不覆盖原偏好", results);
            PreferencesStore.Save(migrated, root); var again = PreferencesStore.Load(root);
            Check(again.FastFlagsJson == migrated.FastFlagsJson && Directory.GetFiles(root, "preferences.json.rainstrap-backup-*").Length == 1, "迁移保存有原始备份，重载不重复删除或改写", results);
            Check(!FlagCatalog.PresetKeys.Contains(RetiredGraphicsQuality.Override) && !FlagCatalog.PresetKeys.Contains(RetiredGraphicsQuality.Menu), "已退役画质覆盖从内置预设目录删除", results);
            string config = Path.Combine(root, "ClientAppSettings.json");
            File.WriteAllText(config, FlagCatalog.Pretty(new Dictionary<string, object> { { RetiredGraphicsQuality.Override, "5" }, { "FFlagForeign", true } }));
            GraphicsSettings.ApplyConfiguration(config, old, () => { });
            Check(GraphicsSettings.RemoveRetiredQualityConfiguration(config), "定向清理实际磁盘配置的旧画质键", results);
            flags = FastFlagStore.Parse(File.ReadAllText(config));
            Check(!flags.ContainsKey(RetiredGraphicsQuality.Override) && !flags.ContainsKey(RetiredGraphicsQuality.Menu) && (bool)flags["FFlagForeign"] && flags["FStringKeep"].ToString() == "中文" && flags["DFIntTextureQualityOverride"].ToString() == "2", "定向清理保留外部标志、受管标志与贴图覆盖", results);
            string clean = File.ReadAllText(config);
            Check(!GraphicsSettings.RemoveRetiredQualityConfiguration(config) && File.ReadAllText(config) == clean, "重复清理无变化时不重写配置", results);
            GraphicsSettings.ApplyConfiguration(config, migrated, () => { });
            Check(!FastFlagStore.Parse(File.ReadAllText(config)).ContainsKey(RetiredGraphicsQuality.Override), "后续应用不会从旧事务记录恢复已删除画质覆盖", results);
            File.WriteAllText(config, "{broken");
            Check(Reject(() => GraphicsSettings.RemoveRetiredQualityConfiguration(config)) && File.ReadAllText(config) == "{broken", "配置损坏时拒绝清理并保持原文件", results);
            Check(!GraphicsSettings.RemoveRetiredQualityConfiguration(Path.Combine(root, "missing.json")), "没有配置时不创建空文件", results);
        }

        private static void CheckTls(List<string> results)
        {
            using (var certificate = AssetWarpCertificate.Create(false)) {
                Check(certificate.HasPrivateKey && certificate.SignatureAlgorithm.Value == "1.2.840.113549.1.1.11" && certificate.Extensions.Cast<X509Extension>().Any(x => x.Oid.Value == "2.5.29.17"), "无信任安装生成 SHA-256 服务器证书，包含私钥与限定 SAN", results);
                var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
                try {
                    int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                    var server = Task.Run(delegate { using (var socket = listener.AcceptTcpClient()) using (var tls = new SslStream(socket.GetStream(), false)) { tls.ReadTimeout = 5000; tls.WriteTimeout = 5000; tls.AuthenticateAsServer(certificate, false, SslProtocols.Tls12, false); var request = AssetHttp.Read(tls, false); if (request.Get("Host") != "assetdelivery.roblox.com") throw new InvalidDataException("TLS test host"); var body = AssetWarpRuntime.FilterBatch(request.Body, new AssetWarpOptions { Images = true }); AssetHttp.Json(body).Write(tls, false); } });
                    using (var socket = new TcpClient()) { socket.Connect(IPAddress.Loopback, port); using (var tls = new SslStream(socket.GetStream(), false, (sender, cert, chain, errors) => cert.GetCertHashString() == certificate.Thumbprint)) { tls.ReadTimeout = 5000; tls.WriteTimeout = 5000; tls.AuthenticateAsClient("assetdelivery.roblox.com", null, SslProtocols.Tls12, false); var request = new AssetHttp { First = "POST /v1/assets/batch HTTP/1.1", Body = Encoding.UTF8.GetBytes("[{\"assetTypeId\":1},{\"assetTypeId\":3}]") }; request.Headers["Host"] = "assetdelivery.roblox.com"; request.Write(tls, false); var response = AssetHttp.Read(tls, true); Check(response.First.Contains("200") && !Encoding.UTF8.GetString(response.Body).Contains(":1") && Encoding.UTF8.GetString(response.Body).Contains(":3"), "真实本机 TLS 1.2 往返完成 HTTP 解析与资源过滤，未修改信任库或系统路由", results); } }
                    if (!server.Wait(7000)) throw new IOException("TLS server test timed out"); server.GetAwaiter().GetResult();
                } finally { listener.Stop(); }
            }
        }
    }
}
