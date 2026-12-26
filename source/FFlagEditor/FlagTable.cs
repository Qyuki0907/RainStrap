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
                ? "列表显示 Roblox 允许的本地标志，其他标志保留在 JSON 草稿中。"
                : "标志是否生效由 Roblox 客户端决定。";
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
    }
}
