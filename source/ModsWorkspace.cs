using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RainStrap
{
    internal sealed partial class RainStrapWindow
    {
        private ComboBox modTarget, catalogSource, catalogSort, catalogCategory;
        private ListBox modList;
        private TextBox modFilter, catalogQuery, modUrl;
        private TextBlock modStatus, modEmpty, catalogStatus;
        private StackPanel[] modPages;
        private RadioButton[] modTabs;
        private StackPanel catalogItems;
        private Button catalogMore;
        private StackPanel modApplyActions;
        private int catalogPage;
        private bool catalogHasMore;
        private string loadedCatalogQuery;
        private bool modApplying;
        private CancellationTokenSource modCancellation, catalogCancellation;
        private readonly HashSet<string> catalogSeen = new HashSet<string>();
        private readonly string[] modTargets = { "Player", "Studio", "Both" };

        private string SelectedModTarget { get { return modTargets[Math.Max(0, modTarget.SelectedIndex)]; } }

        private StackPanel BuildModsPage()
        {
            var page = Page("ModsSettingsPage", "资源模组", "自定义游戏资源、浏览社区模组并管理已导入的资源包。");
            modStatus = Small("", 12);
            modStatus.Name = "ModStatus";
            modTarget = Select("ModTarget", new[] { "Roblox Player", "Roblox Studio", "Player 和 Studio" }, new[] { 0, 1, 2 });
            modTarget.Width = 180;

            var header = new StackPanel { Name = "ModsPinnedNavigation", Margin = new Thickness(0, 0, 0, 6) };
            var find = ActionButton("查找模组", "FindCommunityMods", () => SelectModsTab(1));
            var folder = ActionButton("打开模组目录", "OpenModsFolder", () => {
                if (!Program.Verification) FeaturePaths.Open(ModStore.StoreRoot);
            });
            var browser = ActionButton("模组浏览器", "OpenModFileBrowser", ShowModFiles);
            header.Children.Add(new WrapPanel { Children = { find, folder, browser } });
            var tabs = new Grid { Margin = new Thickness(0, 3, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            modTabs = new RadioButton[3];
            var labels = new[] { "自定义", "模组包", "我的模组" };
            for (int index = 0; index < labels.Length; index++) {
                int tab = index;
                tabs.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var button = new LocalizedRadioButton {
                    Name = "ModsTab" + index, GroupName = "ModWorkspace", Content = labels[index],
                    MinWidth = 96, Margin = new Thickness(0, 0, 5, 0), HorizontalContentAlignment = HorizontalAlignment.Center,
                    Style = (Style)Resources["NavRadio"]
                };
                button.Click += delegate { SelectModsTab(tab); };
                tabs.Children.Add(button); Grid.SetColumn(button, index);
                modTabs[index] = button;
            }
            header.Children.Add(tabs);
            var selector = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            DockPanel.SetDock(modTarget, Dock.Right);
            selector.Children.Add(modTarget);
            selector.Children.Add(new LocalizedTextBlock {
                Text = "将模组应用到", VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold
            });
            header.Children.Add(selector);
            page.Children.Add(header);

            modPages = new[] { BuildCustomMods(), BuildModCatalog(), BuildLocalMods() };
            foreach (var body in modPages) page.Children.Add(body);
            var apply = Button("应用到当前版本", true, "ApplyModsButton");
            var restore = Button("恢复原始资源", false, "RestoreModsButton");
            restore.Margin = new Thickness(0, 0, 8, 0);
            apply.Click += async delegate { await ApplyModSelection(false); };
            restore.Click += async delegate { await ApplyModSelection(true); };
            modApplyActions = new StackPanel { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed };
            modApplyActions.Children.Add(restore); modApplyActions.Children.Add(apply);
            page.Children.Add(Hint("请先关闭 Player 和 Studio。Roblox 更新版本后，可重新应用已启用的模组。"));
            page.Children.Add(modStatus);
            modTarget.SelectionChanged += delegate { RefreshMods(); };
            SelectModsTab(0);
            RefreshMods();
            return page;
        }

        private void SelectModsTab(int index)
        {
            for (int tab = 0; tab < modPages.Length; tab++) {
                modPages[tab].Visibility = tab == index ? Visibility.Visible : Visibility.Collapsed;
                modTabs[tab].IsChecked = tab == index;
            }
            if (settingsScroll.IsVisible) {
                DropDownScrollGuard.Close(settingsScroll);
                SmoothScroll.Stop(settingsScroll);
                settingsScroll.ScrollToTop();
            }
            if (index == 1 && catalogPage == 0 && !Program.Verification && catalogCancellation == null)
                ReloadCatalog(false);
            if (index == 2) RefreshMods();
        }

        private StackPanel BuildCustomMods()
        {
            var body = new StackPanel { Name = "CustomModsPage" };
            var overlay = new StackPanel();
            overlay.Children.Add(Label("叠加层"));
            overlay.Children.Add(Hint("设置屏幕颜色、平滑效果、时钟与准星。"));
            overlay.Children.Add(Actions(
                ActionButton("打开叠加层", "OpenModOverlay", () => SelectSettingsPage("modoverlay"))));
            body.Children.Add(Card(overlay));

            var cursor = new StackPanel();
            cursor.Children.Add(Label("光标"));
            var style = Select("ModCursorStyle", new[] { "Roblox 默认光标", "经典箭头", "准星圆点" }, new[] { 0, 1, 2 });
            var chooseStyle = ActionButton("使用光标样式", "UseCursorStyle", delegate {
                if (Program.Verification) return;
                if (style.SelectedIndex > 0)
                    ModStore.ImportFiles((string)((ComboBoxItem)style.SelectedItem).Content, SelectedModTarget, "Cursor", ModAssets.Cursors(0, ModAssets.CursorPreset(style.SelectedIndex == 2)));
                else {
                    var matches = ModStore.List().Where(mod => mod.Enabled && mod.Target == SelectedModTarget &&
                        (mod.Kind == "Cursor" || mod.Kind == "CursorGroup" || mod.Name.StartsWith("Cursor · ", StringComparison.Ordinal)));
                    foreach (var mod in matches) { mod.Enabled = false; ModStore.Save(mod); }
                }
                RefreshMods(); SetModStatus("模组已更改，应用后生效。");
            });
            cursor.Children.Add(ModActionRow(style, chooseStyle));
            cursor.Children.Add(ModActionRow(
                CursorImport("普通光标", "ImportCursor", 0),
                CursorImport("Studio 拖动光标", "ImportDragCursor", 1),
                CursorImport("Shift Lock 光标", "ImportShiftLock", 2),
                ActionButton("新建光标组", "ImportCursorGroup", CreateCursorGroup)));
            cursor.Children.Add(Hint("光标使用透明 PNG。在「我的模组」可以切换已保存的光标组。"));
            body.Children.Add(Card(cursor));

            var sounds = new StackPanel();
            sounds.Children.Add(Label("声音"));
            sounds.Children.Add(Actions(
                ActionButton("经典死亡音效", "UseClassicSound", delegate {
                    if (Program.Verification) return;
                    string client = ModStore.FindClient(SelectedModTarget == "Both" ? "Player" : SelectedModTarget);
                    if (client == null) throw new FileNotFoundException("未找到所选 Roblox 客户端。");
                    AddModFiles("经典死亡音效", "Sound", new Dictionary<string, byte[]> { { "content/sounds/ouch.ogg", ReadModAudio(Path.Combine(Path.GetDirectoryName(client), "content", "sounds", "oof.ogg")) } });
                }),
                ActionButton("自定义死亡音效", "ImportDeathSound", delegate {
                    string file = PickModFile("OGG 音频|*.ogg");
                    if (file != null) AddModFiles(Path.GetFileNameWithoutExtension(file), "Sound", new Dictionary<string, byte[]> { { "content/sounds/ouch.ogg", ReadModAudio(file) } });
                })));
            sounds.Children.Add(Hint("游戏使用自带死亡音效时，替换会在应用后生效。"));
            body.Children.Add(Card(sounds));

            var personal = new StackPanel();
            personal.Children.Add(Label("个性化"));
            var emoji = Select("ModEmojiStyle", new[] { "默认表情（Twemoji）", "Windows 表情", "自定义表情字体" }, new[] { 0, 1, 2 });
            emoji.Width = 180;
            personal.Children.Add(ModActionRow(emoji, ActionButton("使用表情样式", "UseEmojiStyle", delegate {
                if (Program.Verification) return;
                if (emoji.SelectedIndex == 2) { ImportModFont(true); return; }
                if (emoji.SelectedIndex == 1) {
                    var systemEmoji = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "seguiemj.ttf");
                    AddModFiles("Windows Emoji", "Emoji", new Dictionary<string, byte[]> {
                        { "content/fonts/TwemojiMozilla.ttf", ModAssets.ReadFont(systemEmoji) }
                    });
                }
                else {
                    foreach (var mod in ModStore.List().Where(mod => mod.Enabled && mod.Kind == "Emoji" && mod.Target == SelectedModTarget)) {
                        mod.Enabled = false; ModStore.Save(mod);
                    }
                    RefreshMods(); SetModStatus("模组已更改，应用后生效。");
                }
            })));
            personal.Children.Add(Hint("表情字体作用于 Roblox 的 Twemoji 字体资源。"));
            personal.Children.Add(ModActionRow(
                ActionButton("单张图片天空盒", "ImportSingleSky", delegate {
                    string file = PickModFile("PNG 或 JPEG 图片|*.png;*.jpg;*.jpeg");
                    if (file == null) return;
                    var image = ModAssets.ReadPng(file, true);
                    AddModFiles(Path.GetFileNameWithoutExtension(file), "Sky", ModAssets.SkyPaths.ToDictionary(path => path, path => image));
                }),
                ActionButton("六面天空盒", "ImportSixSky", CreateSkybox)));
            personal.Children.Add(Hint("天空盒替换客户端默认天空，游戏自带天空盒时仍以游戏内设置为准。"));
            personal.Children.Add(BuildGameFontOptions());
            body.Children.Add(Card(personal));
            return body;
        }

        private FrameworkElement BuildGameFontOptions()
        {
            var panel = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            panel.Children.Add(Label("游戏字体"));
            const string googleFonts = "https://raw.githubusercontent.com/google/fonts/main/ofl/";
            var presets = new[] {
                new { Name = "Minecraft 像素体（Monocraft）", Url = "https://raw.githubusercontent.com/IdreesInc/Monocraft/v4.2.1/dist/Monocraft-ttf/Monocraft.ttf" },
                new { Name = "平滑中文（思源黑体）", Url = "https://raw.githubusercontent.com/notofonts/noto-cjk/Sans2.004/Sans/OTF/SimplifiedChinese/NotoSansCJKsc-Regular.otf" },
                new { Name = "Anton", Url = googleFonts + "anton/Anton-Regular.ttf" },
                new { Name = "Nunito Sans", Url = googleFonts + "nunitosans/NunitoSans%5BYTLC%2Copsz%2Cwdth%2Cwght%5D.ttf" },
                new { Name = "Oswald", Url = googleFonts + "oswald/Oswald%5Bwght%5D.ttf" }
            };
            var choice = Select("ModGameFontPreset", presets.Select(preset => preset.Name).ToArray(), Enumerable.Range(0, presets.Length).ToArray());
            choice.Width = 236;
            SetNavigationAccessibleName(choice, "游戏字体预设");
            var local = ActionButton("选择本地字体", "ImportGameFont", () => ImportModFont(false));
            var use = Button("使用字体", true, "UseGameFont");
            var online = Button("下载预设字体", false, "DownloadGameFont");
            use.Click += async delegate {
                try {
                    if (choice.SelectedIndex < 0) throw new InvalidOperationException("请先选择游戏字体。");
                    if (!UseGameFontPreset(presets[choice.SelectedIndex].Name)) return;
                    SetModStatus("字体已切换，正在应用到当前 Roblox 版本…");
                    await ApplyModSelection(false);
                }
                catch (Exception error) { SetModStatus("字体切换失败：" + error.Message); }
            };
            online.Click += async delegate {
                if (choice.SelectedIndex < 0) return;
                var preset = presets[choice.SelectedIndex];
                await RunModDownload(online, async (target, token) => {
                    var data = await Task.Run(() => ModAssets.DownloadFont(preset.Url, token), token);
                    token.ThrowIfCancellationRequested();
                    var extension = Path.GetExtension(new Uri(preset.Url).AbsolutePath);
                    ModStore.ImportFiles(preset.Name, target, "Font", new Dictionary<string, byte[]> { { "content/fonts/RainCustom" + extension, data } });
                });
            };
            panel.Children.Add(ModActionRow(choice, use, online, local));
            return panel;
        }

        private bool UseGameFontPreset(string name)
        {
            if (Program.Verification) return false;
            if (String.IsNullOrWhiteSpace(name)) throw new ArgumentException("请先选择游戏字体。");
            var packages = ModStore.List();
            var selected = packages.FirstOrDefault(package =>
                package.Kind == "Font" && String.Equals(package.Name, name, StringComparison.OrdinalIgnoreCase) &&
                (SelectedModTarget == "Both" ? package.Target == "Both" : package.Target == SelectedModTarget || package.Target == "Both"));
            if (selected == null) {
                SetModStatus("尚未下载“" + name + "”，请先点击下载预设字体。");
                return false;
            }
            foreach (var package in packages.Where(package => package.Kind == "Font" &&
                (SelectedModTarget == "Both" ? package.Target == "Both" : package.Target == SelectedModTarget || package.Target == "Both")))
                package.Enabled = package.Id == selected.Id;
            foreach (var package in packages.Where(package => package.Kind == "Font")) ModStore.Save(package);
            RefreshMods();
            if (modList != null) {
                modList.SelectedItem = selected;
                modList.ScrollIntoView(selected);
            }
            SetModStatus("已切换到“" + name + "”。");
            return true;
        }

        private static WrapPanel ModActionRow(params Control[] controls)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            foreach (var control in controls) {
                control.Height = 44;
                control.Margin = new Thickness(0, 0, 8, 8);
                row.Children.Add(control);
            }
            return row;
        }

        private Button CursorImport(string label, string name, int kind)
        {
            return ActionButton(label, name, delegate {
                string file = PickModFile("PNG 图片|*.png");
                if (file != null) AddModFiles(Path.GetFileNameWithoutExtension(file), ModAssets.CursorKinds[kind],
                    ModAssets.Cursors(kind, ModAssets.ReadPng(file, false)));
            });
        }

        private void CreateCursorGroup()
        {
            var files = CollectImages("新建光标组", new[] { "普通光标", "Studio 拖动光标", "Shift Lock 光标" }, false);
            if (files == null) return;
            var data = new Dictionary<string, byte[]>();
            for (int index = 0; index < files.Length; index++)
                if (files[index] != null)
                    foreach (var file in ModAssets.Cursors(index, files[index])) data.Add(file.Key, file.Value);
            AddModFiles("自定义光标组", "CursorGroup", data);
        }

        private void CreateSkybox()
        {
            var images = CollectImages("六面天空盒", new[] { "后", "下", "前", "左", "右", "上" }, true);
            if (images == null) return;
            AddModFiles("自定义天空盒", "Sky", ModAssets.SkyPaths.Select((path, index) => new { path, index }).ToDictionary(face => face.path, face => images[face.index]));
        }

        private byte[][] CollectImages(string title, string[] labels, bool sky)
        {
            if (Program.Verification) return null;
            var dialog = new LocalizedWindow { Owner = this, Title = title, Width = 450, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize };
            dialog.Resources.MergedDictionaries.Add(Resources);
            dialog.SetResourceReference(BackgroundProperty, "PanelPopup");
            var panel = new StackPanel { Margin = new Thickness(18) };
            var selected = new byte[labels.Length][];
            var status = Hint("");
            for (int index = 0; index < labels.Length; index++) {
                int slot = index;
                var choose = Button("选择图片", false, "SelectModImage" + slot);
                choose.Click += delegate {
                    string file = PickModFile(sky ? "PNG 或 JPEG 图片|*.png;*.jpg;*.jpeg" : "PNG 图片|*.png", dialog);
                    if (file == null) return;
                    try { selected[slot] = ModAssets.ReadPng(file, sky); choose.Content = "已选择图片"; status.Text = ""; }
                    catch (Exception error) { status.Text = error.Message; }
                };
                var row = SettingRow(labels[index], "", choose);
                row.Margin = new Thickness(0, 0, 0, 5);
                panel.Children.Add(row);
            }
            var save = Button("添加模组", true, "CreateVisualMod");
            save.Click += delegate {
                if (sky ? selected.Any(image => image == null) : selected.All(image => image == null)) {
                    status.Text = sky ? "请选择全部六张图片。" : "请至少选择一张图片。"; return;
                }
                dialog.DialogResult = true;
            };
            panel.Children.Add(save);
            panel.Children.Add(status);
            dialog.Content = panel;
            return dialog.ShowDialog() == true ? selected : null;
        }

        private void ImportModFont(bool emoji)
        {
            var file = PickModFile("字体|*.ttf;*.otf");
            if (file == null) return;
            string path = emoji ? "content/fonts/TwemojiMozilla.ttf" : "content/fonts/RainCustom" + Path.GetExtension(file).ToLowerInvariant();
            AddModFiles(Path.GetFileNameWithoutExtension(file), emoji ? "Emoji" : "Font", new Dictionary<string, byte[]> { { path, ModAssets.ReadFont(file) } });
        }

        private static byte[] ReadModAudio(string path)
        {
            if (new FileInfo(path).Length > 16 * 1024 * 1024) throw new InvalidDataException("音效超过 16 MB。");
            var data = File.ReadAllBytes(path);
            if (data.Length < 4 || System.Text.Encoding.ASCII.GetString(data, 0, 4) != "OggS") throw new InvalidDataException("OGG 文件头无效。");
            return data;
        }

        private string PickModFile(string filter, Window owner = null)
        {
            if (Program.Verification) return null;
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = L10n.T(filter), CheckFileExists = true };
            return dialog.ShowDialog(owner ?? this) == true ? dialog.FileName : null;
        }

        private void AddModFiles(string name, string kind, IDictionary<string, byte[]> files)
        {
            ModStore.ImportFiles(name, SelectedModTarget, kind, files);
            RefreshMods(); SetModStatus("资源包已导入，点击应用后生效。");
        }

        private StackPanel BuildLocalMods()
        {
            var body = new StackPanel { Name = "LocalModsPage" };
            var manage = new StackPanel();
            manage.Children.Add(Label("我的模组"));
            modFilter = Input("FilterLocalMods");
            modFilter.ToolTip = "搜索已导入的模组";
            modFilter.MaxLength = 100;
            manage.Children.Add(modFilter);
            modList = new ListBox { Name = "ModPackageList", MinHeight = 90, MaxHeight = 240, Margin = new Thickness(0, 10, 0, 0), Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
            ScrollViewer.SetCanContentScroll(modList, false);
            SmoothScroll.Attach(modList);
            modEmpty = Hint("");
            manage.Children.Add(modList); manage.Children.Add(modEmpty);
            var import = ActionButton("导入 ZIP", "ImportModZip", ImportModZip);
            var toggle = ActionButton("启用 / 停用", "ToggleModPackage", delegate {
                var mod = modList.SelectedItem as ModPackage;
                if (mod == null) return;
                mod.Enabled = !mod.Enabled; ModStore.Save(mod); RefreshMods();
                SetModStatus("模组已更改，应用后生效。");
            });
            toggle.IsEnabled = false;
            var open = ActionButton("打开所选模组", "OpenSelectedMod", () => {
                if (modList.SelectedItem is ModPackage && !Program.Verification) FeaturePaths.Open(ModStore.Folder((ModPackage)modList.SelectedItem));
            });
            open.IsEnabled = false;
            modList.SelectionChanged += delegate { toggle.IsEnabled = open.IsEnabled = modList.SelectedItem is ModPackage; };
            modFilter.TextChanged += delegate { RefreshMods(); };
            manage.Children.Add(Actions(import, toggle, open, ActionButton("刷新", "RefreshLocalMods", RefreshMods)));
            body.Children.Add(Card(manage));
            return body;
        }

        private StackPanel BuildModCatalog()
        {
            var body = new StackPanel { Name = "CommunityModsPage" };
            var panel = new StackPanel();
            var choices = new WrapPanel();
            catalogSource = Select("ModCatalogSource", new[] { "GameBanana", "Kliko’s Mods" }, new[] { 0, 1 });
            catalogCategory = Select("ModCatalogCategory", new[] { "所有分类", "游戏文件", "界面模组", "皮肤" }, new[] { 0, 2837, 1670, 8780 });
            catalogSort = Select("ModCatalogSort", new[] { "默认排序", "最新发布", "最近更新" }, new[] { 0, 1, 2 });
            foreach (var choice in new[] { catalogSource, catalogCategory, catalogSort }) {
                choice.Margin = new Thickness(0, 0, 8, 7);
                choices.Children.Add(choice);
            }
            panel.Children.Add(choices);
            catalogQuery = Input("ModCatalogQuery"); catalogQuery.MaxLength = 100;
            SetNavigationAccessibleName(catalogQuery, "搜索社区模组");
            catalogQuery.ToolTip = "搜索社区模组";
            var search = Button("搜索模组", false, "SearchCommunityMods");
            search.Margin = new Thickness(8, 0, 0, 0);
            search.Click += delegate { ReloadCatalog(false); };
            catalogQuery.KeyDown += delegate(object sender, KeyEventArgs args) {
                if (args.Key == Key.Enter) { ReloadCatalog(false); args.Handled = true; }
            };
            var queryRow = new DockPanel { Margin = new Thickness(0, 1, 0, 7), LastChildFill = true };
            DockPanel.SetDock(search, Dock.Right); queryRow.Children.Add(search); queryRow.Children.Add(catalogQuery); panel.Children.Add(queryRow);
            catalogStatus = Hint("");
            catalogStatus.Name = "ModCatalogStatus";
            panel.Children.Add(catalogStatus);
            var sourceSite = ActionButton("打开来源网页", "OpenModCatalogSource", () =>
                OpenModWebPage(catalogSource.SelectedIndex == 1 ? CommunityModCatalog.Kliko : CommunityModCatalog.GameBanana));
            sourceSite.HorizontalAlignment = HorizontalAlignment.Left;
            panel.Children.Add(sourceSite);
            catalogItems = new StackPanel { Name = "ModCatalogResults" };
            panel.Children.Add(catalogItems);
            catalogMore = Button("加载更多", false, "ModCatalogMore");
            catalogMore.HorizontalAlignment = HorizontalAlignment.Center;
            catalogMore.Visibility = Visibility.Collapsed;
            catalogMore.Click += delegate { ReloadCatalog(true); };
            panel.Children.Add(catalogMore);
            catalogSource.SelectionChanged += delegate {
                bool kliko = catalogSource.SelectedIndex == 1;
                catalogCategory.Visibility = kliko ? Visibility.Collapsed : Visibility.Visible;
                catalogSort.Items.Cast<ComboBoxItem>().ElementAt(1).Content = kliko ? "按名称排序" : "最新发布";
                catalogSort.Items.Cast<ComboBoxItem>().ElementAt(2).Visibility = kliko ? Visibility.Collapsed : Visibility.Visible;
                if (kliko && catalogSort.SelectedIndex == 2) catalogSort.SelectedIndex = 0;
                else ReloadCatalog(false);
            };
            catalogCategory.SelectionChanged += delegate { ReloadCatalog(false); };
            catalogSort.SelectionChanged += delegate { ReloadCatalog(false); };
            catalogQuery.TextChanged += delegate {
                if (catalogCancellation != null) catalogCancellation.Cancel();
                catalogMore.Visibility = catalogHasMore && catalogQuery.Text.Trim() == loadedCatalogQuery ? Visibility.Visible : Visibility.Collapsed;
                catalogCategory.IsEnabled = catalogQuery.Text.Trim().Length == 0;
                catalogSort.IsEnabled = catalogSource.SelectedIndex == 1 || catalogCategory.IsEnabled;
            };
            body.Children.Add(Card(panel));

            var direct = new StackPanel();
            direct.Children.Add(Label("从链接导入 ZIP"));
            modUrl = Input("ModDownloadUrl");
            modUrl.MaxLength = 4096;
            modUrl.ToolTip = "填写 HTTPS ZIP 直链";
            direct.Children.Add(modUrl);
            var download = Button("下载并添加", false, "DownloadModButton");
            download.Click += async delegate {
                string url = modUrl.Text.Trim();
                await RunModDownload(download, async (target, token) => { await ModStore.DownloadAsync(url, target, token); });
            };
            direct.Children.Add(Actions(download));
            body.Children.Add(Card(direct));
            return body;
        }

        private async void ReloadCatalog(bool append)
        {
            if (Program.Verification || closing || closeAnimating || (append && (catalogCancellation != null || !catalogHasMore))) return;
            if (catalogCancellation != null) catalogCancellation.Cancel();
            if (!append) { catalogItems.Children.Clear(); catalogSeen.Clear(); catalogPage = 0; catalogHasMore = false; }
            bool kliko = catalogSource.SelectedIndex == 1;
            string query = catalogQuery.Text.Trim();
            int category = SelectedValue(catalogCategory, 0), sort = SelectedValue(catalogSort, 0), next = catalogPage + 1;
            if (!kliko && query.Length == 1) { catalogStatus.Text = "请输入至少两个字符。"; catalogMore.Visibility = Visibility.Collapsed; return; }
            var operation = new CancellationTokenSource();
            catalogCancellation = operation;
            catalogMore.IsEnabled = false;
            catalogStatus.Text = "正在读取社区模组…";
            try {
                var page = await Task.Run(() => CommunityModCatalog.Read(kliko, query, category, sort, next, operation.Token), operation.Token);
                if (catalogCancellation != operation || operation.IsCancellationRequested || closing) return;
                catalogPage = next;
                catalogHasMore = page.HasMore;
                loadedCatalogQuery = query;
                RenderCatalogRecords(page.Records);
            }
            catch (Exception) {
                if (catalogCancellation == operation && !operation.IsCancellationRequested && !closing)
                    catalogStatus.Text = "暂时无法读取社区目录。请重试搜索，或打开来源网页。";
            }
            finally {
                if (catalogCancellation == operation) {
                    catalogCancellation = null;
                    if (!closing) {
                        catalogMore.IsEnabled = true;
                        catalogMore.Visibility = catalogHasMore && catalogQuery.Text.Trim() == loadedCatalogQuery ? Visibility.Visible : Visibility.Collapsed;
                    }
                }
                operation.Dispose();
            }
        }

        internal void RenderCatalogRecords(IEnumerable<CommunityMod> records)
        {
            foreach (var mod in records) {
                if (!catalogSeen.Add(mod.Download ?? mod.Page)) continue;
                var row = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 8, 0, 0) };
                var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(actions, Dock.Right); row.Children.Add(actions);
                var open = Button("原页", false, "OpenCommunityModPage"); open.Margin = new Thickness(0, 0, 6, 0);
                open.Click += delegate { OpenModWebPage(mod.Page); };
                var add = Button("导入 ZIP", false, "AddCommunityMod");
                add.Click += async delegate {
                    await RunModDownload(add, async (target, token) => {
                        var files = await Task.Run(() => CommunityModCatalog.ZipFiles(mod, token), token);
                        token.ThrowIfCancellationRequested();
                        if (files.Length == 0) throw new InvalidDataException("此模组没有可直接导入的 ZIP，请到原页查看。");
                        if (files.Length != 1) throw new InvalidDataException("此模组提供多个 ZIP，请在原页选择版本后再导入。");
                        await ModStore.DownloadAsync(files[0], target, token, mod.Name);
                    });
                };
                actions.Children.Add(open); actions.Children.Add(add);
                var info = new StackPanel();
                var title = Label(mod.Name); L10n.SetPreserve(title, true); title.Text = mod.Name;
                title.TextWrapping = TextWrapping.Wrap; title.Margin = new Thickness(0, 0, 0, 2); info.Children.Add(title);
                var detail = Small(String.Join(" · ", new[] { mod.Author, mod.Category }.Where(value => !String.IsNullOrEmpty(value))), 11);
                L10n.SetPreserve(detail, true); info.Children.Add(detail);
                if (!String.IsNullOrEmpty(mod.Description)) { var description = Hint(mod.Description); L10n.SetPreserve(description, true); info.Children.Add(description); }
                row.Children.Add(info);
                var surface = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Child = row };
                surface.SetResourceReference(Border.BackgroundProperty, "PanelInput");
                catalogItems.Children.Add(surface);
            }
            catalogStatus.Text = catalogItems.Children.Count == 0 ? "没有找到模组。" : "";
        }

        private void OpenModWebPage(string url)
        {
            if (Program.Verification) return;
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception error) { SetModStatus(error.Message); }
        }

        private async Task RunModDownload(Button button, Func<string, CancellationToken, Task> download)
        {
            if (Program.Verification || modApplying) return;
            if (modCancellation != null) { if (Equals(button.Content, L10n.T("取消下载"))) modCancellation.Cancel(); return; }
            var operation = new CancellationTokenSource();
            modCancellation = operation;
            var label = button.ReadLocalValue(ContentControl.ContentProperty);
            button.Content = "取消下载";
            SetModStatus("正在下载模组…");
            try {
                await download(SelectedModTarget, operation.Token);
                if (!closing) { RefreshMods(); SetModStatus("资源包已导入，点击应用后生效。"); }
            }
            catch (Exception error) {
                if (!closing) SetModStatus(operation.IsCancellationRequested ? "已取消下载。" : "下载失败：" + error.Message);
            }
            finally { modCancellation = null; operation.Dispose(); button.Content = label; }
        }

        private void ImportModZip()
        {
            if (Program.Verification) return;
            var picker = new Microsoft.Win32.OpenFileDialog { Filter = L10n.T("资源包 ZIP|*.zip"), Multiselect = true, CheckFileExists = true };
            if (picker.ShowDialog(this) != true) return;
            try { foreach (var file in picker.FileNames) ModStore.ImportZip(file, SelectedModTarget); SetModStatus("资源包已导入，点击应用后生效。"); }
            finally { RefreshMods(); }
        }

        private void RefreshMods()
        {
            if (modList == null) return;
            string selected = modList.SelectedItem is ModPackage ? ((ModPackage)modList.SelectedItem).Id : null;
            modList.Items.Clear();
            try {
                var target = SelectedModTarget;
                var packages = ModStore.List().Where(mod => (target == "Both" || mod.Target == target || mod.Target == "Both") &&
                    (mod.Name ?? "").IndexOf(modFilter.Text.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)
                    .OrderByDescending(mod => mod.ImportedUtc);
                foreach (var mod in packages) {
                    modList.Items.Add(mod);
                    if (mod.Id == selected) modList.SelectedItem = mod;
                }
                modEmpty.Text = modList.Items.Count > 0 ? "" : modFilter.Text.Length > 0 ? "没有匹配的模组。" : "还没有模组。可以导入 ZIP，或到「模组包」查找。";
            }
            catch (Exception error) { SetModStatus("读取模组失败：" + error.Message); }
        }

        private async Task ApplyModSelection(bool restore)
        {
            if (Program.Verification || modApplying || modCancellation != null) return;
            modApplying = true;
            SetBusy(true);
            try {
                string[] targets = SelectedModTarget == "Both" ? new[] { "Player", "Studio" } : new[] { SelectedModTarget };
                foreach (string target in targets)
                    if (ModStore.FindClient(target) == null) throw new FileNotFoundException("未找到所选 Roblox 客户端。 " + target);
                var results = new List<string>();
                foreach (string target in targets) {
                    try { results.Add(target + " · " + await ModApplyService.RunAsync(target, restore)); }
                    catch (Exception error) { results.Add(target + " · " + error.Message); }
                }
                SetModStatus(String.Join(Environment.NewLine, results));
            }
            catch (Exception error) { SetModStatus(error.Message); }
            finally { modApplying = false; SetBusy(false); }
        }

        private void SetModStatus(string text)
        {
            modStatus.Text = text; modStatus.ToolTip = text; SetSettingsStatus(text);
        }

        private void ShowModFiles()
        {
            if (Program.Verification) return;
            string target = SelectedModTarget == "Both" ? "Player" : SelectedModTarget;
            string client = ModStore.FindClient(target);
            if (client == null) throw new FileNotFoundException("未找到所选 Roblox 客户端。");
            FeaturePaths.Open(Path.Combine(Path.GetDirectoryName(client), "content"));
        }
    }
}
