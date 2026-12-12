using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace RainStrap
{
    internal sealed partial class RainStrapWindow
    {
        private FlagWorkspaceOptions flagOptions = new FlagWorkspaceOptions();
        private bool loadingFlags;
        private StackPanel flagWorkspaceBody, flagRobloxBody, flagEditorBody, flagNvidiaBody, flagAssetBody;
        private TextBox flagSearch, flagEditorSearch, assetUser;
        private ComboBox flagTarget, grassMovement, rendererChoice;
        private FrameworkElement flagSettingsHeader, flagSettingsTabs;
        private TextBlock flagWorkspaceTitle, flagWorkspaceDescription, flagEmpty;
        private bool showPresetFlags = true;
        private CheckBox flagEnabled, meshEnabled;
        private Slider meshSlider;
        private TextBlock flagCount, flagModeNote, allowlistStatus, nvStatus, assetStatus;
        private DataGrid flagTable;
        private ListBox flagHistory;
        private readonly List<string> flagUndo = new List<string>();
        private string lastFlagJson = "{}";
        private readonly Dictionary<string, Action> flagSync = new Dictionary<string, Action>();
        private readonly List<KeyValuePair<FrameworkElement, string>> flagSearchRows = new List<KeyValuePair<FrameworkElement, string>>();
        private readonly Dictionary<string, StackPanel> flagTabPages = new Dictionary<string, StackPanel>();
        private readonly Dictionary<string, Button> flagTabButtons = new Dictionary<string, Button>();
        private readonly Dictionary<uint, ComboBox> nvChoices = new Dictionary<uint, ComboBox>();
        private readonly Dictionary<uint, TextBox> nvNumbers = new Dictionary<uint, TextBox>();
        private AssetWarpRuntime assetRuntime;
        private DispatcherTimer flagEditTimer;
        private DispatcherTimer assetStatusTimer;
        private string currentFlagTab = "Editor", lastFlagSettingsTab = "Roblox";

        private StackPanel BuildFlagWorkspace()
        {
            var root = Page("FastFlagsPage", "FFlag 编辑器", "逐项管理标志，双击条目编辑；预设可在 FFlag 设置中调整。");
            flagWorkspaceTitle = Descendants(root).OfType<TextBlock>().First(x => L10n.OriginalText(x) == "FFlag 编辑器");
            flagWorkspaceDescription = Descendants(root).OfType<TextBlock>().First(x => L10n.OriginalText(x).StartsWith("逐项管理标志"));
            var searchHeader = new StackPanel(); searchHeader.Children.Add(Hint("搜索设置")); flagSettingsHeader = searchHeader;
            flagSearch = new LocalizedTextBox { Name = "FlagWorkspaceSearch", Height = 42, Margin = new Thickness(0, 0, 0, 10), ToolTip = "搜索标志名称、值或设置项目" };
            searchHeader.Children.Add(flagSearch); root.Children.Add(searchHeader);
            var tabs = new WrapPanel { Margin = new Thickness(0, 0, 0, 10), Name = "FlagWorkspaceTabs" };
            flagWorkspaceBody = new StackPanel();
            foreach (var pair in new[] { new[] { "Roblox", "Roblox FFlags" }, new[] { "Nvidia", "NVIDIA FFlags" }, new[] { "Asset", "Asset Warp" } }) {
                string key = pair[0]; var button = Button(pair[1], false, "FlagTab" + key); button.Margin = new Thickness(0, 0, 6, 4); button.Click += delegate { SelectFlagTab(key); }; tabs.Children.Add(button); flagTabButtons[key] = button;
            }
            flagSettingsTabs = tabs; root.Children.Add(tabs); root.Children.Add(flagWorkspaceBody);
            flagRobloxBody = BuildRobloxFlags(); flagEditorBody = BuildFlagTable(); flagNvidiaBody = BuildNvidiaFlags(); flagAssetBody = BuildAssetFlags();
            flagTabPages["Roblox"] = flagRobloxBody; flagTabPages["Editor"] = flagEditorBody; flagTabPages["Nvidia"] = flagNvidiaBody; flagTabPages["Asset"] = flagAssetBody;
            foreach (var page in flagTabPages.Values) flagWorkspaceBody.Children.Add(page);
            flagSearch.TextChanged += delegate { FilterFlagSettings(); };
            flagEditTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            flagEditTimer.Tick += delegate { flagEditTimer.Stop(); RefreshFlagTable(); SyncPresetControls(); };
            flagsInput.TextChanged += delegate {
                if (!loadingFlags && flagsInput.Text != lastFlagJson) { if (lastFlagJson.Length < 65536) { flagUndo.Add(lastFlagJson); if (flagUndo.Count > 30) flagUndo.RemoveAt(0); } lastFlagJson = flagsInput.Text; }
                flagEditTimer.Stop(); flagEditTimer.Start();
            };
            textureInput.SelectionChanged += delegate { StageGraphicsFlags(); }; msaaInput.SelectionChanged += delegate { StageGraphicsFlags(); };
            dpiInput.Checked += delegate { StageGraphicsFlags(); }; dpiInput.Unchecked += delegate { StageGraphicsFlags(); };
            assetStatusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; assetStatusTimer.Tick += delegate { if (assetRuntime != null) assetStatus.Text = assetRuntime.LiveStatus; else assetStatusTimer.Stop(); };
            Closed += delegate { flagEditTimer.Stop(); assetStatusTimer.Stop(); if (assetRuntime != null) { var runtime = assetRuntime; assetRuntime = null; Task.Run(() => runtime.Dispose()); } };
            SelectFlagTab("Editor"); return root;
        }
        internal void SelectFlagTab(string key)
        {
            if (!flagTabPages.ContainsKey(key)) return;
            currentFlagTab = key;
            if (key != "Editor") lastFlagSettingsTab = key;
            flagSettingsHeader.Visibility = flagSettingsTabs.Visibility = key == "Editor" ? Visibility.Collapsed : Visibility.Visible;
            flagWorkspaceTitle.Text = key == "Editor" ? "FFlag 编辑器" : "FFlag 设置";
            flagWorkspaceDescription.Text = key == "Editor" ? "逐项管理标志，双击条目编辑；预设可在 FFlag 设置中调整。" : "Roblox、NVIDIA 与资源代理分区设置。";
            if (flagsNav != null) flagsNav.IsChecked = key == "Editor";
            if (flagSettingsNav != null) flagSettingsNav.IsChecked = key != "Editor";
            foreach (var pair in flagTabPages) pair.Value.Visibility = pair.Key == key ? Visibility.Visible : Visibility.Collapsed;
            foreach (var pair in flagTabButtons) { pair.Value.BorderThickness = new Thickness(pair.Key == key ? 2 : 1); pair.Value.Opacity = pair.Key == key ? 1 : .75; }
            if (key == "Editor") RefreshFlagTable(); if (key == "Roblox") SyncPresetControls();
            if (settingsScroll != null) settingsScroll.ScrollToTop();
            if (applyButton != null && flagsPage != null && flagsPage.Visibility == Visibility.Visible) applyButton.Visibility = key == "Roblox" || key == "Editor" ? Visibility.Visible : Visibility.Collapsed;
        }
        private Border FlagRow(string title, string description, FrameworkElement control, string name)
        {
            var toggle = control as CheckBox; if (toggle != null) { toggle.Content = ""; toggle.HorizontalAlignment = HorizontalAlignment.Right; toggle.ToolTip = title; }
            var row = SettingRow(title, description, control); var labels = row.Children[0] as StackPanel; if (labels != null) ((TextBlock)labels.Children[0]).TextWrapping = TextWrapping.Wrap;
            var card = Card(row); card.Name = name; card.Margin = new Thickness(0, 0, 0, 8);
            flagSearchRows.Add(new KeyValuePair<FrameworkElement, string>(card, title + " " + description)); return card;
        }
        private Expander FlagGroup(string title, UIElement content, string name)
        {
            return new LocalizedExpander { Header = title, Content = content, Name = name, Margin = new Thickness(0, 8, 0, 12), IsExpanded = false };
        }
        private void FilterFlagSettings()
        {
            string query = flagSearch.Text.Trim(); foreach (var row in flagSearchRows) row.Key.Visibility = query.Length == 0 || row.Value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        private void PatchFlags(IDictionary<string, object> values)
        {
            try { flagsInput.Text = FlagCatalog.Set(flagsInput.Text, values); RefreshFlagTable(); SetSettingsStatus("预设已更新到草稿，点击应用 FFlags 后写入。"); } catch (Exception error) { SetSettingsStatus(error.Message); }
        }
        private void PatchFlag(string name, object value) { PatchFlags(new Dictionary<string, object> { { name, value } }); }
        private void StageGraphicsFlags()
        {
            if (loadingFlags) return;
            try {
                int texture = SelectedValue(textureInput, -1), samples = SelectedValue(msaaInput, 0);
                flagsInput.Text = FlagCatalog.Set(flagsInput.Text, new Dictionary<string, object> { { "DFFlagTextureQualityOverrideEnabled", texture >= 0 ? (object)"True" : null }, { "DFIntTextureQualityOverride", texture >= 0 ? (object)texture.ToString() : null }, { "FIntDebugForceMSAASamples", samples > 0 ? (object)samples.ToString() : null }, { "DFFlagDisableDPIScale", dpiInput.IsChecked == true ? (object)"True" : null } });
            } catch (Exception error) { SetSettingsStatus("画质草稿未同步：" + error.Message); }
        }
        private void FlushFlagDraft() { flagEditTimer.Stop(); FastFlagStore.ValidateJson(flagsInput.Text); SyncPresetControls(); }
        private int FlagInt(string name, int fallback) { object value; int parsed; return FastFlagStore.Parse(flagsInput.Text).TryGetValue(name, out value) && Int32.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out parsed) ? parsed : fallback; }
        private StackPanel BuildRobloxFlags()
        {
            var root = new StackPanel { Name = "RobloxFlagsWorkspace" };
            flagEnabled = Switch("允许 Rain Strap 管理 FFlags", "FlagManagerEnabled");
            root.Children.Add(FlagRow("配置管理", "关闭后不写入 FFlags；不会自动撤销此前已应用的配置。", flagEnabled, "FlagManagerRow"));
            flagTarget = Select("FlagApplyTarget", new[] { "Roblox Player", "Roblox Studio", "两者" }, new[] { 0, 1, 2 });
            flagTarget.SelectionChanged += delegate { if (!loadingFlags && flagsPreviewStatus != null) RefreshInstalledFlags(null); };
            root.Children.Add(FlagRow("应用目标", "Player 与 Studio 分别保留原配置备份。", flagTarget, "FlagTargetRow"));
            var reset = Button("重置全部预设", false, "ResetFlagWorkspace"); reset.Click += delegate { if (AppMessage.Show(this, "清空 FFlags 草稿并恢复画质选项默认值？已写入的设置需要再次应用才能撤销。", "Rain Strap", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return; flagsInput.Text = "{}"; SelectValue(textureInput, -1); SelectValue(msaaInput, 0); dpiInput.IsChecked = false; SyncPresetControls(); }; root.Children.Add(reset);
            var allow = new StackPanel(); allowlistStatus = Hint(FlagAllowlist.Status); allow.Children.Add(allowlistStatus);
            var list = new LocalizedTextBox { Name = "OfficialFlagAllowlist", IsReadOnly = true, Height = 200, AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Text = String.Join("\n", FlagAllowlist.Names()) }; allow.Children.Add(list);
            var refresh = Button("更新官方白名单", false, "RefreshOfficialAllowlist"); refresh.Click += async delegate { refresh.IsEnabled = false; try { string message = await Task.Run(() => FlagAllowlist.Refresh(CancellationToken.None)); list.Text = String.Join("\n", FlagAllowlist.Names()); allowlistStatus.Text = FlagAllowlist.Status; SetSettingsStatus(message); RefreshFlagTable(); } catch (Exception error) { SetSettingsStatus("未更新，保留最近白名单：" + error.Message); } finally { refresh.IsEnabled = true; } }; allow.Children.Add(refresh); root.Children.Add(FlagGroup("官方允许的本地 FFlags", allow, "OfficialAllowlistSection"));
            grassMovement = Select("FlagGrassMovement", new[] { "默认摆动", "不摆动", "轻微", "中等", "较强", "很强" }, new[] { 5, 0, 1, 2, 3, 4 });
            grassMovement.SelectionChanged += delegate { if (!loadingFlags) { int value = SelectedValue(grassMovement, 5); PatchFlag("FIntGrassMovementReducedMotionFactor", value == 5 ? null : (object)value.ToString()); } };
            root.Children.Add(FlagRow("草摆动系数", "调整草的摆动幅度。", grassMovement, "GrassFlagRow"));
            meshEnabled = Switch("网格细节覆盖", "FlagMeshEnabled"); meshSlider = new LocalizedSlider { Name = "FlagMeshLevel", Minimum = 1, Maximum = 3, TickFrequency = 1, IsSnapToTickEnabled = true, Width = 180, Value = 3 };
            var mesh = new StackPanel(); mesh.Children.Add(meshEnabled); mesh.Children.Add(meshSlider); root.Children.Add(FlagRow("网格细节", "1～3 级 CSG LOD，独立于贴图质量。", mesh, "MeshFlagRow"));
            Action updateMesh = delegate { if (loadingFlags) return; var changes = new Dictionary<string, object>(); for (int i = 0; i < FlagCatalog.Mesh.Length; i++) changes[FlagCatalog.Mesh[i]] = meshEnabled.IsChecked == true ? (object)Math.Max(0, (int)meshSlider.Value - i).ToString() : null; meshSlider.IsEnabled = meshEnabled.IsChecked == true; PatchFlags(changes); };
            meshEnabled.Checked += delegate { updateMesh(); }; meshEnabled.Unchecked += delegate { updateMesh(); }; meshSlider.ValueChanged += delegate { updateMesh(); };
            var rendering = new StackPanel(); rendererChoice = Select("FlagRenderer", new[] { "跟随 Roblox", "Direct3D 11", "Vulkan", "OpenGL" }, new[] { 0, 1, 2, 3 });
            rendererChoice.SelectionChanged += delegate { if (loadingFlags) return; int value = SelectedValue(rendererChoice, 0); var patch = new Dictionary<string, object>(); for (int i = 0; i < 3; i++) patch[FlagCatalog.Renderers[i]] = value == i + 1 ? (object)"True" : null; PatchFlags(patch); };
            rendering.Children.Add(FlagRow("渲染器", "驱动或当前客户端不支持的后端可能被忽略。", rendererChoice, "FlagRendererRow"));
            var textures = Select("FlagTexturePreset", new[] { "跟随 Roblox", "最低", "低", "中", "高" }, new[] { -1, 0, 1, 2, 3 });
            textures.SelectionChanged += delegate { if (!loadingFlags) SelectValue(textureInput, SelectedValue(textures, -1)); }; flagSync["texture"] = delegate { SelectValue(textures, SelectedValue(textureInput, -1)); };
            rendering.Children.Add(FlagRow("纹理质量", "与画质性能页面同步。", textures, "FlagTextureRow"));
            var aa = Select("FlagMsaaPreset", new[] { "跟随 Roblox", "关闭", "2×", "4×" }, new[] { 0, 1, 2, 4 }); aa.SelectionChanged += delegate { if (!loadingFlags) SelectValue(msaaInput, SelectedValue(aa, 0)); }; flagSync["msaa"] = delegate { SelectValue(aa, SelectedValue(msaaInput, 0)); };
            rendering.Children.Add(FlagRow("抗锯齿", "与画质性能页面同步。", aa, "FlagMsaaRow"));
            var gray = Switch("灰色天空", "FlagGraySky"); gray.Checked += delegate { if (!loadingFlags) PatchFlag("FFlagDebugSkyGray", "True"); }; gray.Unchecked += delegate { if (!loadingFlags) PatchFlag("FFlagDebugSkyGray", null); }; flagSync["sky"] = delegate { object value; gray.IsChecked = FastFlagStore.Parse(flagsInput.Text).TryGetValue("FFlagDebugSkyGray", out value) && String.Equals(Convert.ToString(value), "True", StringComparison.OrdinalIgnoreCase); };
            rendering.Children.Add(FlagRow("天空", "调试灰色天空覆盖。", gray, "FlagSkyRow"));
            foreach (string key in new[] { "FIntFRMMinGrassDistance", "FIntFRMMaxGrassDistance" }) {
                string flag = key; var input = new LocalizedTextBox { Height = 42, Width = 150, ToolTip = "留空恢复默认，输入 0～100000 后按回车" };
                input.KeyDown += delegate(object sender, System.Windows.Input.KeyEventArgs args) { if (args.Key != System.Windows.Input.Key.Enter) return; int number; if (input.Text.Trim().Length == 0) PatchFlag(flag, null); else if (Int32.TryParse(input.Text, out number) && number >= 0 && number <= 100000) PatchFlag(flag, number.ToString()); else SetSettingsStatus("草距离请输入 0～100000 的整数，或留空恢复默认。"); };
                flagSync[flag] = delegate { object value; input.Text = FastFlagStore.Parse(flagsInput.Text).TryGetValue(flag, out value) ? Convert.ToString(value) : ""; };
                rendering.Children.Add(FlagRow(key.Contains("Min") ? "草最小距离" : "草最大距离", "留空恢复默认，回车提交到草稿。", input, key.Contains("Min") ? "GrassMinRow" : "GrassMaxRow"));
            }
            root.Children.Add(FlagGroup("渲染和质量", rendering, "FlagRenderingSection"));
            var display = new StackPanel();
            var fullscreen = Select("FlagAltEnterFullscreen", new[] { "跟随 Roblox", "尝试独占全屏" }, new[] { 0, 1 });
            fullscreen.SelectionChanged += delegate {
                if (!loadingFlags) PatchFlag(FlagCatalog.AltEnterFullscreen, SelectedValue(fullscreen, 0) == 1 ? "False" : null);
            };
            flagSync[FlagCatalog.AltEnterFullscreen] = delegate {
                object value;
                var draft = FastFlagStore.Parse(flagsInput.Text);
                bool exclusive = draft.TryGetValue(FlagCatalog.AltEnterFullscreen, out value) &&
                    String.Equals(Convert.ToString(value, CultureInfo.InvariantCulture), "False", StringComparison.OrdinalIgnoreCase);
                SelectValue(fullscreen, exclusive ? 1 : 0);
            };
            SetNavigationAccessibleName(fullscreen, "Alt+Enter 全屏");
            display.Children.Add(FlagRow("Alt+Enter 全屏", "使用 Direct3D 11 时可尝试独占全屏，具体行为取决于系统和显卡驱动。", fullscreen, "FlagFullscreenRow"));
            var nativeDpi = Switch("原生 DPI 渲染", "FlagNativeDpi");
            nativeDpi.Checked += delegate { if (!loadingFlags) dpiInput.IsChecked = true; };
            nativeDpi.Unchecked += delegate { if (!loadingFlags) dpiInput.IsChecked = false; };
            flagSync["dpi"] = delegate { nativeDpi.IsChecked = dpiInput.IsChecked; };
            display.Children.Add(FlagRow("原生 DPI 渲染", "与画质性能页面同步，可改善 Windows 高缩放下的画面清晰度。", nativeDpi, "FlagNativeDpiRow"));
            root.Children.Add(FlagGroup("窗口与显示", display, "FlagDisplaySection"));
            var profiles = new StackPanel(); var profile = Select("FlagRecommendedProfile", new[] { "均衡 · 推荐", "低负载", "高画质" }, new[] { 0, 1, 2 }); profiles.Children.Add(profile);
            var apply = Button("应用配置到草稿", false, "StageRecommendedFlags"); apply.Click += delegate { int value = SelectedValue(profile, 0); var patch = new Dictionary<string, object> { { "FIntGrassMovementReducedMotionFactor", value == 1 ? (object)"0" : null } };
                for (int i = 0; i < FlagCatalog.Mesh.Length; i++) patch[FlagCatalog.Mesh[i]] = value == 0 ? null : (object)(value == 1 ? "0" : Math.Max(0, 3 - i).ToString()); PatchFlags(patch); SelectValue(textureInput, value == 0 ? -1 : value == 1 ? 0 : 3); SelectValue(msaaInput, value == 2 ? 4 : 0); SyncPresetControls(); }; profiles.Children.Add(apply); root.Children.Add(Card(profiles));
            var advanced = Button("高级资源替换…", false, "OpenAdvancedFlagResources"); advanced.Click += delegate { SelectSettingsPage("mods"); }; root.Children.Add(advanced);
            var license = Button("参考项目与许可", false, "FlagWorkspaceLicense"); license.Margin = new Thickness(0, 8, 0, 0); license.Click += delegate { using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("Voidstrap-MIT.txt")) using (var reader = new StreamReader(stream)) AppMessage.Show(this, "FFlags 布局、预设映射与 NVAPI 接口参考 Voidstrap v1.1.3.7。\nhttps://github.com/KloBraticc/Voidstrap\n\n" + reader.ReadToEnd(), "Rain Strap · 开源许可", MessageBoxButton.OK, MessageBoxImage.Information); }; root.Children.Add(license);
            root.Children.Add(Hint("粒子、studs、地形和水纹理可通过资源模组 ZIP 替换。未知标志可在编辑器中添加；未获允许的本地标志可能被 Roblox 忽略。")); return root;
        }
        private void SyncPresetControls()
        {
            if (meshEnabled == null || loadingFlags) return;
            loadingFlags = true;
            try { var flags = FastFlagStore.Parse(flagsInput.Text);
                int texture = FlagInt("DFIntTextureQualityOverride", -1); object textureEnabled; bool hasTexture = flags.TryGetValue("DFFlagTextureQualityOverrideEnabled", out textureEnabled) && String.Equals(Convert.ToString(textureEnabled), "True", StringComparison.OrdinalIgnoreCase);
                SelectValue(textureInput, hasTexture && texture >= 0 && texture <= 3 ? texture : -1); SelectValue(msaaInput, FlagInt("FIntDebugForceMSAASamples", 0)); object dpi; dpiInput.IsChecked = flags.TryGetValue("DFFlagDisableDPIScale", out dpi) && String.Equals(Convert.ToString(dpi), "True", StringComparison.OrdinalIgnoreCase);
                meshEnabled.IsChecked = flags.ContainsKey(FlagCatalog.Mesh[0]); meshSlider.Value = Math.Max(1, Math.Min(3, FlagInt(FlagCatalog.Mesh[0], 3))); meshSlider.IsEnabled = meshEnabled.IsChecked == true;
                SelectValue(grassMovement, FlagInt("FIntGrassMovementReducedMotionFactor", 5)); int renderer = 0; for (int i = 0; i < 3; i++) { object value; if (flags.TryGetValue(FlagCatalog.Renderers[i], out value) && String.Equals(Convert.ToString(value), "True", StringComparison.OrdinalIgnoreCase)) renderer = i + 1; } SelectValue(rendererChoice, renderer);
                foreach (var sync in flagSync.Values) sync();
            } catch (Exception error) { SetSettingsStatus("草稿尚未解析：" + error.Message); } finally { loadingFlags = false; }
        }
        private StackPanel BuildFlagTable()
        {
            var root = new StackPanel { Name = "FlagEditorWorkspace" };
            var toolbar = new WrapPanel();
            flagModeNote = Hint("");
            flagModeNote.Margin = new Thickness(0, 0, 0, 8);
            root.Children.Add(flagModeNote);
            var add = Button("＋ 添加新的", false, "OpenAddFlagDialog"); add.Click += delegate { CreateFlagDialog(null).ShowDialog(); };
            var remove = Button("删除所选", false, "RemoveSelectedFlags"); remove.Click += delegate { var changes = flagTable.SelectedItems.Cast<FlagTableRow>().ToDictionary(x => x.Name, x => (object)null); PatchFlags(changes); };
            var all = Button("全部删除", false, "DeleteAllFlagRows"); all.Click += delegate { if (AppMessage.Show(this, "清空全部自定义 FFlags 草稿？可以从本次会话历史撤销。", "Rain Strap", MessageBoxButton.YesNo) == MessageBoxResult.Yes) flagsInput.Text = "{}"; };
            var configs = Button("配置文件", false, "OpenFlagProfiles"); configs.Click += delegate { var section = Descendants(root).OfType<Expander>().First(x => x.Name == "FlagJsonSection"); section.IsExpanded = !section.IsExpanded; if (section.IsExpanded) section.BringIntoView(); };
            var presets = Button("隐藏预设 Flags", false, "TogglePresetFlagRows"); presets.Click += delegate { showPresetFlags = !showPresetFlags; presets.Content = showPresetFlags ? "隐藏预设 Flags" : "展示预设 Flags"; RefreshFlagTable(); };
            foreach (var button in new[] { add, remove, all, configs, presets }) { StyleFlagTool(button); toolbar.Children.Add(button); } root.Children.Add(toolbar);
            var searchRow = new Grid { Margin = new Thickness(0, 0, 0, 10) }; searchRow.ColumnDefinitions.Add(new ColumnDefinition()); searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            flagEditorSearch = new LocalizedTextBox { Name = "FlagEditorSearch", Height = 38, ToolTip = "搜索名称、值或标签", Margin = new Thickness(0, 0, 12, 0) }; flagEditorSearch.TextChanged += delegate { RefreshFlagTable(); }; searchRow.Children.Add(flagEditorSearch);
            flagCount = Hint("0 项"); flagCount.Name = "FlagTableCount"; flagCount.VerticalAlignment = VerticalAlignment.Center; flagCount.FontSize = 11; searchRow.Children.Add(flagCount); Grid.SetColumn(flagCount, 1); root.Children.Add(searchRow);
            var copy = Button("复制所选标志", false, "CopyFlagRows"); copy.Click += delegate { try { var flags = FastFlagStore.Parse(flagsInput.Text); var selected = flagTable.SelectedItems.Cast<FlagTableRow>().ToArray(); Clipboard.SetText(FlagCatalog.Pretty(selected.ToDictionary(x => x.Name, x => flags[x.Name]))); SetSettingsStatus("已复制所选标志 JSON。"); } catch (Exception error) { SetSettingsStatus(error.Message); } };
            flagTable = new DataGrid { Name = "FlagEditorTable", Height = 300, AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false, IsReadOnly = true, SelectionMode = DataGridSelectionMode.Extended, RowHeight = 36, HeadersVisibility = DataGridHeadersVisibility.Column, GridLinesVisibility = DataGridGridLinesVisibility.None, EnableRowVirtualization = true, Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
            flagTable.SetResourceReference(Control.ForegroundProperty, "PanelInk"); flagTable.SetResourceReference(Control.BorderBrushProperty, "PanelLine");
            var headerStyle = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader)); headerStyle.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("PanelInput"))); headerStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("PanelInk"))); headerStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8))); flagTable.ColumnHeaderStyle = headerStyle;
            var rowStyle = new Style(typeof(DataGridRow)); rowStyle.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("PanelCard"))); rowStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("PanelInk"))); flagTable.RowStyle = rowStyle;
            var cellStyle = new Style(typeof(DataGridCell)); cellStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6))); cellStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0))); cellStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("PanelInk"))); var selection = new Trigger { Property = DataGridCell.IsSelectedProperty, Value = true }; selection.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("PanelSelected"))); cellStyle.Triggers.Add(selection); flagTable.CellStyle = cellStyle;
            foreach (var column in new[] { new[] { "标签", "Tag", "70" }, new[] { "Preset", "Preset", "58" }, new[] { "名称", "Name", "*" }, new[] { "值", "Value", "105" } }) flagTable.Columns.Add(new LocalizedDataGridTextColumn { Header = column[0], Binding = new System.Windows.Data.Binding(column[1]), Width = column[2] == "*" ? new DataGridLength(1, DataGridLengthUnitType.Star) : new DataGridLength(Double.Parse(column[2])), MinWidth = column[1] == "Name" ? 180 : 45 });
            flagTable.MouseDoubleClick += delegate(object sender, System.Windows.Input.MouseButtonEventArgs args) { var hit = args.OriginalSource as DependencyObject; while (hit != null && !(hit is DataGridRow)) hit = VisualTreeHelper.GetParent(hit); if (hit is DataGridRow) { CreateFlagDialog((FlagTableRow)((DataGridRow)hit).Item).ShowDialog(); args.Handled = true; } };
            var tableArea = new Grid(); tableArea.Children.Add(flagTable);
            flagEmpty = Hint("⚑\n还没有标志\n点击“添加新的”，或前往 FFlag 设置选择预设。"); flagEmpty.Name = "FlagTableEmptyState"; flagEmpty.TextAlignment = TextAlignment.Center; flagEmpty.HorizontalAlignment = HorizontalAlignment.Center; flagEmpty.VerticalAlignment = VerticalAlignment.Center; flagEmpty.IsHitTestVisible = false; tableArea.Children.Add(flagEmpty);
            var tableFrame = new Border { Child = tableArea, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(1), Margin = new Thickness(0, 0, 0, 10) }; tableFrame.SetResourceReference(Border.BackgroundProperty, "PanelCard"); tableFrame.SetResourceReference(Border.BorderBrushProperty, "PanelLine"); root.Children.Add(tableFrame);
            SizeChanged += delegate { UpdateFlagEditorHeight(); }; Loaded += delegate { UpdateFlagEditorHeight(); };
            var bottom = new WrapPanel(); var export = Button("导出 JSON", false, "ExportFlagTable"); export.Click += delegate { Descendants(root).OfType<Button>().First(x => x.Name == "ExportFastFlagsButton").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent)); };
            var find = Button("查找", false, "FindFlagTable"); find.Click += delegate { flagEditorSearch.Focus(); flagEditorSearch.SelectAll(); };
            var edit = Button("编辑所选", false, "EditSelectedFlag"); edit.Click += delegate { var row = flagTable.SelectedItem as FlagTableRow; if (row != null) CreateFlagDialog(row).ShowDialog(); else SetSettingsStatus("请先选择一项标志。"); };
            foreach (var button in new[] { export, find, copy, edit }) { StyleFlagTool(button); bottom.Children.Add(button); } root.Children.Add(bottom);
            flagHistory = new ListBox { Name = "FlagEditHistory", Height = 150 }; var history = new StackPanel(); history.Children.Add(flagHistory);
            var undo = Button("撤销上一步草稿", false, "UndoFlagDraft"); undo.Click += delegate { if (flagUndo.Count == 0) return; string value = flagUndo[flagUndo.Count - 1]; flagUndo.RemoveAt(flagUndo.Count - 1); loadingFlags = true; flagsInput.Text = value; lastFlagJson = value; loadingFlags = false; RefreshFlagTable(); SyncPresetControls(); }; history.Children.Add(undo); root.Children.Add(FlagGroup("FFlag 历史 · 本次会话", history, "FlagHistorySection"));
            var legacy = BuildLegacyFlagsEditor(); legacy.Children.RemoveAt(0); root.Children.Add(FlagGroup("配置文件 / JSON / 已装配预览", legacy, "FlagJsonSection"));
            return root;
        }
        private static void StyleFlagTool(Button button) { button.Height = 34; button.MinWidth = 0; button.FontSize = 11; button.Padding = new Thickness(12, 0, 12, 0); button.Margin = new Thickness(0, 0, 6, 8); }
        private void UpdateFlagEditorHeight() { if (flagTable != null) flagTable.Height = Math.Max(190, ActualHeight - 425); }
        internal FlagEntryDialog CreateFlagDialog(FlagTableRow row)
        {
            return new FlagEntryDialog(this, row, delegate(string input, bool json, bool encoded, string name, string value, string type) {
                string next = json ? FlagDraftEdits.Import(flagsInput.Text, input, encoded) : FlagDraftEdits.Single(flagsInput.Text, name, value, type, row == null ? null : row.Name);
                flagsInput.Text = next; RefreshFlagTable(); SyncPresetControls(); SetSettingsStatus("草稿已更新，点击应用 FFlags 后写入客户端。");
            });
        }
        private void RefreshFlagTable()
        {
            if (flagTable == null) return;
            flagModeNote.Text = flagOptions.AllowlistOnly
                ? "仅白名单 FFlags 已开启。其他标志只保留在 JSON 草稿中。"
                : "仅白名单 FFlags 已关闭。是否生效由 Roblox 客户端决定。";
            try {
                var values = FastFlagStore.Parse(flagsInput.Text);
                var official = new HashSet<string>(FlagAllowlist.Names(), StringComparer.Ordinal);
                string query = flagEditorSearch.Text.Trim();
                var rows = values.OrderBy(x => x.Key).Select(pair => FlagTableRow.From(pair, official.Contains(pair.Key))).ToArray();
                var visible = rows.Where(x => (!flagOptions.AllowlistOnly || x.Tag == "允许") && (showPresetFlags || x.Preset != "✓") && (query.Length == 0 || (x.Name + " " + x.Value + " " + x.Tag).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)).ToArray();
                flagTable.ItemsSource = visible;
                flagCount.Text = "显示 " + visible.Length + " / " + rows.Length + " 项"; flagCount.ToolTip = "未核实 " + rows.Count(x => x.Tag != "允许") + " 项 · JSON " + Encoding.UTF8.GetByteCount(flagsInput.Text) + " 字节";
                flagEmpty.Visibility = visible.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                flagEmpty.Text = rows.Length == 0 ? "⚑\n还没有标志\n点击“添加新的”，或前往 FFlag 设置选择预设。"
                    : flagOptions.AllowlistOnly && rows.All(x => x.Tag != "允许") ? "草稿中的标志均不在白名单内。"
                    : "没有匹配项\n试试其他关键词，或展示预设 Flags。";
                flagHistory.ItemsSource = flagUndo.Select((x, i) => "草稿 " + (i + 1) + " · " + Encoding.UTF8.GetByteCount(x) + " 字节").Reverse().ToArray();
            } catch (Exception error) { flagCount.Text = "JSON 尚未解析：" + error.Message; }
        }
        private FlagWorkspaceOptions ReadFlagWorkspace()
        {
            var options = new JavaScriptSerializer().Deserialize<FlagWorkspaceOptions>(new JavaScriptSerializer().Serialize(flagOptions));
            options.Enabled = flagEnabled.IsChecked == true; int target = SelectedValue(flagTarget, 0); options.Target = target == 1 ? "Studio" : target == 2 ? "Both" : "Player";
            options.AssetWarp.AvatarUserId = assetUser.Text.Trim(); options.Validate(); return options;
        }
        private void LoadFlagWorkspace(FlagWorkspaceOptions options)
        {
            loadingFlags = true;
            try { flagOptions = new JavaScriptSerializer().Deserialize<FlagWorkspaceOptions>(new JavaScriptSerializer().Serialize(options ?? new FlagWorkspaceOptions())); flagEnabled.IsChecked = flagOptions.Enabled; SelectValue(flagTarget, flagOptions.Target == "Studio" ? 1 : flagOptions.Target == "Both" ? 2 : 0); assetUser.Text = flagOptions.AssetWarp.AvatarUserId; foreach (var sync in assetSync) sync(); SyncNvidiaControls(); lastFlagJson = flagsInput.Text; flagUndo.Clear(); }
            finally { loadingFlags = false; } StageGraphicsFlags(); SyncPresetControls(); RefreshFlagTable(); flagUndo.Clear(); lastFlagJson = flagsInput.Text;
        }
    }
}
