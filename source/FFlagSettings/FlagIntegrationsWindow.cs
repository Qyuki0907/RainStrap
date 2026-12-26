using System;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace RainStrap
{
    internal sealed partial class RainStrapWindow
    {
        private readonly List<Action> assetSync = new List<Action>();
        private bool assetStarting;
        private StackPanel BuildNvidiaFlags()
        {
            var root = new StackPanel { Name = "NvidiaFlagsWorkspace" };
            root.Children.Add(Hint("这些是 NVIDIA 驱动配置，不是 Roblox FFlags。仅应用你修改过的项，目标跟随 Roblox 页的 Player / Studio 选择，不修改全局驱动配置。"));
            var inspector = Button("打开 NVIDIA Profile Inspector…", false, "OpenNvidiaInspector"); inspector.Click += delegate { try { var dialog = new Microsoft.Win32.OpenFileDialog { Filter = L10n.T("NVIDIA Profile Inspector|nvidiaProfileInspector.exe"), Title = "选择已下载的 NVIDIA Profile Inspector", CheckFileExists = true }; if (dialog.ShowDialog(this) == true && String.Equals(Path.GetFileName(dialog.FileName), "nvidiaProfileInspector.exe", StringComparison.OrdinalIgnoreCase)) Process.Start(new ProcessStartInfo(dialog.FileName) { UseShellExecute = true }); } catch (Exception error) { nvStatus.Text = error.Message; } };
            var getInspector = Button("获取高级编辑器", false, "GetNvidiaInspector"); getInspector.Click += delegate { try { Process.Start(new ProcessStartInfo("https://github.com/Orbmu2k/nvidiaProfileInspector/releases") { UseShellExecute = true }); } catch (Exception error) { nvStatus.Text = error.Message; } }; root.Children.Add(Actions(inspector, getInspector));
            nvStatus = Hint("点击检测驱动读取可用状态；此页不会在启动时加载 NVAPI。"); nvStatus.Name = "NvidiaDriverStatus"; root.Children.Add(nvStatus);
            var probe = Button("检测驱动", false, "ProbeNvidiaDriver"); probe.Click += async delegate { probe.IsEnabled = false; try { nvStatus.Text = await Task.Run(() => NvidiaDriver.Probe()); } catch (Exception error) { nvStatus.Text = error.Message; } finally { probe.IsEnabled = true; } };
            var read = Button("读取当前驱动值", false, "ReadNvidiaDriver"); read.Click += async delegate { try { var values = await Task.Run(() => NvidiaDriver.ReadCurrent()); loadingFlags = true; foreach (var pair in nvChoices) { uint value; if (values.TryGetValue(pair.Key.ToString(), out value)) SelectValue(pair.Value, unchecked((int)value)); } foreach (var pair in nvNumbers) { uint value; if (values.TryGetValue(pair.Key.ToString(), out value)) pair.Value.Text = unchecked((int)value).ToString(); } nvStatus.Text = "读取 " + values.Count + " 项当前值；读取不会加入待应用更改。"; } catch (Exception error) { nvStatus.Text = error.Message; } finally { loadingFlags = false; } };
            var apply = Button("应用更改", true, "ApplyNvidiaChanges"); apply.Click += async delegate { apply.IsEnabled = false; try { var options = ReadFlagWorkspace(); nvStatus.Text = await NvidiaDriver.ApplyAsync(options, false); } catch (Exception error) { nvStatus.Text = error.Message; } finally { apply.IsEnabled = true; } };
            var restore = Button("恢复 Rain Strap 的驱动修改", false, "RestoreNvidiaChanges"); restore.Click += async delegate { restore.IsEnabled = false; try { nvStatus.Text = await NvidiaDriver.ApplyAsync(ReadFlagWorkspace(), true); } catch (Exception error) { nvStatus.Text = error.Message; } finally { restore.IsEnabled = true; } };
            root.Children.Add(Actions(probe, read, apply, restore));
            var quality = new StackPanel();
            NvChoice(quality, "MFAA", "仅在游戏及驱动支持时生效。", 10011052, new[] { "不修改", "关闭", "开启" }, new[] { -1, 0, 1 });
            NvChoice(quality, "FXAA", "驱动级抗锯齿覆盖。", 276089202, new[] { "不修改", "关闭", "开启" }, new[] { -1, 0, 1 });
            NvNumber(quality, "前台帧率上限", "0 为不限制，最大 1000 FPS。", 277041154, 0, 1000);
            NvNumber(quality, "后台帧率上限", "窗口在后台时的驱动帧率上限。", 277041157, 0, 1000);
            NvNumber(quality, "纹理 LOD 偏移", "驱动原始值 -32～120；实际支持取决于渲染器。", 7573135, -32, 120);
            root.Children.Add(FlagGroup("游戏详情", quality, "NvidiaQualitySection"));
            var latency = new StackPanel(); NvChoice(latency, "CPL 低延迟模式", "控制 CPU 提前排队的帧。", 390467, new[] { "不修改", "Off", "On", "Ultra" }, new[] { -1, 0, 1, 2 });
            NvChoice(latency, "FRL 低延迟模式", "帧率限制器的低延迟控制。", 277041152, new[] { "不修改", "Off", "On" }, new[] { -1, 0, 1 }); root.Children.Add(FlagGroup("低延迟模式", latency, "NvidiaLatencySection"));
            var hardware = new StackPanel();
            NvChoice(hardware, "Resizable BAR", "仅对支持的显卡、主板与游戏生效。", 549198379, new[] { "不修改", "关闭", "开启" }, new[] { -1, 0, 1 });
            NvChoice(hardware, "DLSS Super Resolution 覆盖", "无法为未集成 DLSS 的游戏添加 DLSS。", 283385345, new[] { "不修改", "关闭", "开启" }, new[] { -1, 0, 1 });
            NvChoice(hardware, "DLSS Frame Generation 覆盖", "需要游戏本身集成帧生成，不能强行启用。", 283385347, new[] { "不修改", "关闭", "开启" }, new[] { -1, 0, 1 });
            NvChoice(hardware, "性能监视叠加层", "驱动支持时显示性能信息。", 2945366, new[] { "不修改", "关闭", "FPS 图", "Present 图", "全部" }, new[] { -1, 0, 1, 2, 511 });
            NvChoice(hardware, "SILK 平滑度", "实验驱动覆盖，可能增加延迟。", 9990737, new[] { "不修改", "Off", "Low", "Medium", "High", "Ultra" }, new[] { -1, 0, 1, 2, 3, 4 });
            NvChoice(hardware, "抗锯齿 Gamma 校正", "驱动支持时启用抗锯齿 Gamma 校正。", 276652957, new[] { "不修改", "关闭", "开启" }, new[] { -1, 1, 0 });
            root.Children.Add(FlagGroup("硬件和驱动覆盖 · 高级编辑器", hardware, "NvidiaAdvancedSection"));
            var clear = Button("清空待应用更改", false, "ClearNvidiaDraft"); clear.Click += delegate { flagOptions.Nvidia.Clear(); QueueAutoSave(PreferenceChange.Flags); loadingFlags = true; SyncNvidiaControls(); loadingFlags = false; nvStatus.Text = "待应用列表已清空；此前驱动修改可用恢复按钮撤销。"; }; root.Children.Add(clear); return root;
        }
        private void NvChoice(StackPanel root, string title, string detail, uint id, string[] names, int[] values)
        {
            var select = Select("NvidiaSetting" + id, names, values); nvChoices[id] = select;
            select.SelectionChanged += delegate { if (loadingFlags) return; int value = SelectedValue(select, -1); if (value < 0) flagOptions.Nvidia.Remove(id.ToString()); else flagOptions.Nvidia[id.ToString()] = (uint)value;
                if (id == 276089202 && value >= 0) flagOptions.Nvidia["276757595"] = (uint)value;
                if (id == 276089202 && value < 0) flagOptions.Nvidia.Remove("276757595");
                if (id == 276652957 && value >= 0) flagOptions.Nvidia["545898348"] = (uint)value;
                if (id == 276652957 && value < 0) flagOptions.Nvidia.Remove("545898348");
                QueueAutoSave(PreferenceChange.Flags); nvStatus.Text = "待应用 " + flagOptions.Nvidia.Count + " 项驱动更改。";
            }; root.Children.Add(FlagRow(title, detail, select, "NvRow" + id));
        }
        private void NvNumber(StackPanel root, string title, string detail, uint id, int minimum, int maximum)
        {
            var panel = new StackPanel(); var input = new LocalizedTextBox { Name = "NvidiaValue" + id, Height = 40, Width = 155, ToolTip = "输入后按提交；留空表示不修改" }; nvNumbers[id] = input; panel.Children.Add(input);
            var commit = Button("提交数值", false, "StageNvidia" + id); commit.Height = 32; commit.Click += delegate { int value; if (input.Text.Trim().Length == 0) flagOptions.Nvidia.Remove(id.ToString()); else if (Int32.TryParse(input.Text, out value) && value >= minimum && value <= maximum) flagOptions.Nvidia[id.ToString()] = unchecked((uint)value); else { nvStatus.Text = "数值范围：" + minimum + "～" + maximum; return; } QueueAutoSave(PreferenceChange.Flags); nvStatus.Text = "待应用 " + flagOptions.Nvidia.Count + " 项驱动更改。"; }; panel.Children.Add(commit); root.Children.Add(FlagRow(title, detail, panel, "NvNumberRow" + id));
        }
        private void SyncNvidiaControls()
        {
            foreach (var pair in nvChoices) { uint value; SelectValue(pair.Value, flagOptions.Nvidia.TryGetValue(pair.Key.ToString(), out value) ? unchecked((int)value) : -1); }
            foreach (var pair in nvNumbers) { uint value; pair.Value.Text = flagOptions.Nvidia.TryGetValue(pair.Key.ToString(), out value) ? unchecked((int)value).ToString() : ""; }
        }
        private void AssetSwitch(StackPanel root, string title, string detail, string name, Func<AssetWarpOptions, bool> get, Action<AssetWarpOptions, bool> set)
        {
            var toggle = Switch(title, name); toggle.Checked += delegate { if (!loadingFlags) { set(flagOptions.AssetWarp, true); QueueAutoSave(PreferenceChange.Flags); } }; toggle.Unchecked += delegate { if (!loadingFlags) { set(flagOptions.AssetWarp, false); QueueAutoSave(PreferenceChange.Flags); } };
            assetSync.Add(delegate { toggle.IsChecked = get(flagOptions.AssetWarp); }); root.Children.Add(FlagRow(title, detail, toggle, name + "Row"));
        }
        private StackPanel BuildAssetFlags()
        {
            var root = new StackPanel { Name = "AssetWarpWorkspace" };
            root.Children.Add(Hint("独立资源代理 · 仅在你主动启动后运行。首次启用需要信任本机证书及管理员 hosts 路由，关闭或启动器退出后恢复路由。不会注入游戏，也不会记录登录 Cookie。"));
            AssetSwitch(root, "Asset Warp", "启用过滤选项；保存开关不会自动开启代理。", "AssetWarpEnabled", x => x.Enabled, (x, v) => x.Enabled = v);
            AssetSwitch(root, "移除所有纹理", "过滤 assetType 63 纹理包请求。", "AssetRemoveTextures", x => x.Textures, (x, v) => x.Textures = v);
            AssetSwitch(root, "移除所有贴花", "过滤 assetType 13 贴花请求。", "AssetRemoveDecals", x => x.Decals, (x, v) => x.Decals = v);
            AssetSwitch(root, "移除所有图像", "图像也用于界面、纹理和贴花，开启后可能缺图。", "AssetRemoveImages", x => x.Images, (x, v) => x.Images = v);
            AssetSwitch(root, "移除所有动画", "部分游戏依赖动画事件，开启后可能无法正常游玩。", "AssetRemoveAnimations", x => x.Animations, (x, v) => x.Animations = v);
            AssetSwitch(root, "移除所有网格", "过滤 Mesh / MeshPart 下载，部分物体会不可见。", "AssetRemoveMeshes", x => x.Meshes, (x, v) => x.Meshes = v);
            var presence = Select("AssetPresenceMode", new[] { "Off", "Online", "Studio", "Offline" }, new[] { 0, 1, 2, 3 });
            presence.SelectionChanged += delegate { if (!loadingFlags) { flagOptions.AssetWarp.Presence = new[] { "Off", "Online", "Studio", "Offline" }[SelectedValue(presence, 0)]; QueueAutoSave(PreferenceChange.Flags); } }; assetSync.Add(delegate { SelectValue(presence, Array.IndexOf(new[] { "Off", "Online", "Studio", "Offline" }, flagOptions.AssetWarp.Presence)); });
            root.Children.Add(FlagRow("状态伪装 · 实验", "转换本机心跳上报；其他设备的在线状态不受控制，服务器可能忽略。", presence, "AssetPresenceRow"));
            var preload = new StackPanel(); AssetSwitch(preload, "预加载资源", "缓存本机经过代理的资源，后续通过本机缓存提供。", "AssetPreloadEnabled", x => x.Preload, (x, v) => x.Preload = v);
            var capacity = new LocalizedSlider { Name = "AssetPreloadCacheGB", Minimum = 1, Maximum = 32, TickFrequency = 1, IsSnapToTickEnabled = true, Value = 2, Width = 180 }; var capacityText = Hint("2 GB"); var capacityPanel = new StackPanel(); capacityPanel.Children.Add(capacity); capacityPanel.Children.Add(capacityText);
            capacity.ValueChanged += delegate { capacityText.Text = ((int)capacity.Value) + " GB"; if (!loadingFlags) { flagOptions.AssetWarp.CacheGB = (int)capacity.Value; QueueAutoSave(PreferenceChange.Flags); } }; assetSync.Add(delegate { capacity.Value = flagOptions.AssetWarp.CacheGB; capacityText.Text = flagOptions.AssetWarp.CacheGB + " GB"; }); preload.Children.Add(FlagRow("预加载缓存上限", "仅限制磁盘缓存，按最近使用时间回收。", capacityPanel, "AssetPreloadCapacityRow"));
            AssetSwitch(preload, "预加载头像", "预取下方公开用户 ID 的可公开头像资源；不读取登录凭据。", "AssetPreloadAvatar", x => x.PreloadAvatar, (x, v) => x.PreloadAvatar = v);
            assetUser = new LocalizedTextBox { Name = "AssetAvatarUserId", Height = 42, Width = 190, ToolTip = "Roblox 数字用户 ID，可留空" }; preload.Children.Add(FlagRow("头像账号 ID", "留空时跳过头像预取。", assetUser, "AssetAvatarUserRow"));
            AssetSwitch(preload, "预加载最近的游戏", "代理启动时预读最近学习到的游戏资源缓存。", "AssetPreloadRecent", x => x.PreloadRecent, (x, v) => x.PreloadRecent = v);
            root.Children.Add(FlagGroup("预加载", preload, "AssetPreloadSection"));
            assetStatus = Hint("代理未运行。修改选项后需停止并重新启动代理。已有客户端不会在开发测试中被关闭。"); assetStatus.Name = "AssetWarpRuntimeStatus"; root.Children.Add(assetStatus);
            var start = Button("启动资源代理", true, "StartAssetWarp");
            start.Click += async delegate {
                if (assetStarting || assetRuntime != null) return;
                try {
                    var options = ReadFlagWorkspace().AssetWarp; if (!options.Enabled) { assetStatus.Text = "请先开启 Asset Warp 开关。"; return; }
                    if (RobloxLocator.RunningCount() > 0) { assetStatus.Text = "请先手动退出 Roblox，再启动代理；之后可从本地或网页启动游戏。"; return; }
                    if (AppMessage.Show(this, "资源代理将为 assetdelivery.roblox.com（状态伪装开启时还包括 apis.roblox.com）安装本机受信证书并临时修改 hosts。需要管理员授权。\n\n关闭代理会恢复路由；证书可用移除按钮删除。确认启用？", "Rain Strap · Asset Warp", MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes) return;
                    assetStarting = true; start.IsEnabled = false; var runtime = new AssetWarpRuntime(options);
                    Exception failure = null;
                    try { await Task.Run(() => runtime.Start()); } catch (Exception error) { failure = error; }
                    if (failure != null || closing) { await Task.Run(() => runtime.Dispose()); if (failure != null) throw new InvalidOperationException(failure.Message + " · " + runtime.StopStatus, failure); return; }
                    assetRuntime = runtime; assetStatus.Text = "代理已启动。过滤与缓存仅对经过该代理的新请求生效。"; assetStatusTimer.Start();
                } catch (Exception error) { assetStatus.Text = "未启动：" + error.Message; } finally { assetStarting = false; start.IsEnabled = true; }
            };
            var stop = Button("停止并恢复路由", false, "StopAssetWarp"); stop.Click += async delegate { if (assetStarting) return; if (assetRuntime != null) { var runtime = assetRuntime; assetRuntime = null; assetStarting = true; try { await Task.Run(() => runtime.Dispose()); assetStatus.Text = runtime.StopStatus; } finally { assetStarting = false; } } };
            var remove = Button("移除代理证书", false, "RemoveAssetCertificate"); remove.Click += delegate { if (assetRuntime != null || assetStarting) { assetStatus.Text = "请先停止资源代理。"; return; } try { AssetWarpCertificate.Remove(); assetStatus.Text = "已移除 Rain Strap 资源代理证书。"; } catch (Exception error) { assetStatus.Text = error.Message; } };
            root.Children.Add(Actions(start, stop, remove));
            var repair = Button("修复残留路由", false, "RepairAssetWarpRoute"); repair.Click += async delegate { if (assetStarting || assetRuntime != null) { assetStatus.Text = "请先停止资源代理。"; return; } assetStarting = true; try { assetStatus.Text = await AssetWarpRouting.RestoreAsync(); } catch (Exception error) { assetStatus.Text = "未恢复：" + error.Message; } finally { assetStarting = false; } }; root.Children.Add(repair);
            var clear = Button("清理预加载缓存", false, "ClearAssetPreloadCache"); clear.Click += async delegate { if (assetRuntime != null || assetStarting) { assetStatus.Text = "请先停止代理再清理缓存。"; return; } try { await Task.Run(() => AssetWarpCache.Clear()); assetStatus.Text = "Rain Strap 预加载缓存已清理。"; } catch (Exception error) { assetStatus.Text = error.Message; } }; root.Children.Add(clear); return root;
        }
    }
}
