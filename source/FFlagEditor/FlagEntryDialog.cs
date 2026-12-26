using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RainStrap
{
    internal sealed class FlagEntryDialog : LocalizedWindow
    {
        private readonly TextBox nameInput, valueInput, jsonInput;
        private readonly ComboBox typeInput;
        private readonly CheckBox base64;
        private readonly TextBlock status;
        private readonly StackPanel singleBody, jsonBody;
        private readonly Button singleTab, jsonTab;
        private readonly Action<string, bool, bool, string, string, string> submit;
        private bool jsonMode;
        internal FlagEntryDialog(Window owner, FlagTableRow row, Action<string, bool, bool, string, string, string> commit)
        {
            Owner = owner; submit = commit; Title = row == null ? "添加 FFlag" : "编辑 FFlag";
            Width = 540; Height = 460; MinWidth = 480; MinHeight = 440;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false; FontFamily = owner.FontFamily; FontSize = 13; UseLayoutRounding = true;
            Resources.MergedDictionaries.Add(owner.Resources); SetResourceReference(ForegroundProperty, "PanelInk");
            RoundedWindowFrame.Attach(this);
            var layout = new Grid { Margin = new Thickness(22) };
            foreach (var height in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto }) layout.RowDefinitions.Add(new RowDefinition { Height = height });
            var heading = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 16), Background = Brushes.Transparent };
            var close = MakeButton("", "CloseFlagDialog"); close.Width = 36; close.MinWidth = 0; close.MinHeight = 0; close.Padding = new Thickness(0); close.Content = new LocalizedTextBlock { Text = "\uE8BB", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 11 }; close.ToolTip = "关闭"; close.Click += delegate { Close(); }; DockPanel.SetDock(close, Dock.Right); heading.Children.Add(close);
            heading.Children.Add(new LocalizedTextBlock { Text = Title, FontSize = 21, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            heading.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs args) { if (args.ChangedButton == MouseButton.Left && !(args.OriginalSource is Button)) { try { DragMove(); } catch (InvalidOperationException) { } } }; layout.Children.Add(heading);
            var tabs = new Grid { Margin = new Thickness(0, 0, 0, 12) }; tabs.ColumnDefinitions.Add(new ColumnDefinition()); tabs.ColumnDefinitions.Add(new ColumnDefinition());
            singleTab = MakeButton("＋ 添加单个", "FlagDialogSingleTab"); jsonTab = MakeButton("</> 导入 JSON", "FlagDialogJsonTab"); singleTab.Click += delegate { SelectMode(false); }; jsonTab.Click += delegate { SelectMode(true); };
            tabs.Children.Add(singleTab); tabs.Children.Add(jsonTab); Grid.SetColumn(jsonTab, 1); layout.Children.Add(tabs); Grid.SetRow(tabs, 1);
            var body = new Grid(); singleBody = new StackPanel(); jsonBody = new StackPanel();
            singleBody.Children.Add(new LocalizedTextBlock { Text = "名称", Margin = new Thickness(0, 0, 0, 6) });
            nameInput = new LocalizedTextBox { Name = "NewFlagName", Height = 42, MaxLength = 256, Margin = new Thickness(0, 0, 0, 12), VerticalContentAlignment = VerticalAlignment.Center }; singleBody.Children.Add(nameInput);
            singleBody.Children.Add(new LocalizedTextBlock { Text = "值 / 类型", Margin = new Thickness(0, 0, 0, 6) });
            var values = new Grid(); values.ColumnDefinitions.Add(new ColumnDefinition()); values.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            valueInput = new LocalizedTextBox { Name = "NewFlagValue", Height = 42, MaxLength = 1048576, Margin = new Thickness(0, 0, 10, 0), VerticalContentAlignment = VerticalAlignment.Center };
            typeInput = new LocalizedComboBox { Name = "NewFlagType", Height = 42, ItemsSource = new[] { "字符串", "布尔", "数字" }, SelectedIndex = 0 }; values.Children.Add(valueInput); values.Children.Add(typeInput); Grid.SetColumn(typeInput, 1); singleBody.Children.Add(values);
            base64 = new LocalizedCheckBox { Name = "FlagImportBase64", Content = "Base64 编码的 JSON", Margin = new Thickness(0, 0, 0, 8) }; jsonBody.Children.Add(base64);
            jsonInput = new LocalizedTextBox { Name = "FlagImportJson", Height = 110, MaxLength = 1500000, AcceptsReturn = true, AcceptsTab = true, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(12), FontFamily = new FontFamily("Consolas"), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.NoWrap }; jsonBody.Children.Add(jsonInput);
            var file = MakeButton("从文件导入…", "FlagImportFromFile"); file.Margin = new Thickness(0, 8, 0, 0); file.Click += delegate { var picker = new Microsoft.Win32.OpenFileDialog { Filter = L10n.T("JSON 或文本|*.json;*.txt|所有文件|*.*"), CheckFileExists = true }; if (picker.ShowDialog(this) == true) { try { LoadFile(picker.FileName); } catch (Exception error) { status.Text = error.Message; } } }; jsonBody.Children.Add(file);
            body.Children.Add(singleBody); body.Children.Add(jsonBody); layout.Children.Add(body); Grid.SetRow(body, 2);
            status = new LocalizedTextBlock { Name = "FlagDialogStatus", Text = "导入会合并到草稿；同名标志使用导入值。", FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 12), MaxHeight = 44 }; layout.Children.Add(status); Grid.SetRow(status, 3);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var confirm = MakeButton("确定", "AddFlagRow"); confirm.MinWidth = 92; confirm.IsDefault = true; confirm.Click += delegate { try { submit(jsonInput.Text, jsonMode, base64.IsChecked == true, nameInput.Text, valueInput.Text, Convert.ToString(typeInput.SelectedItem)); Close(); } catch (Exception error) { status.Text = "未保存：" + error.Message; } };
            var cancel = MakeButton("取消", "CancelFlagDialog"); cancel.MinWidth = 92; cancel.Margin = new Thickness(8, 0, 0, 0); cancel.IsCancel = true; cancel.Click += delegate { Close(); }; actions.Children.Add(confirm); actions.Children.Add(cancel); layout.Children.Add(actions); Grid.SetRow(actions, 4);
            var frame = new Border { Padding = new Thickness(0), CornerRadius = new CornerRadius(24), BorderThickness = new Thickness(1), Child = layout }; frame.SetResourceReference(Border.BackgroundProperty, "PanelPopup"); frame.SetResourceReference(Border.BorderBrushProperty, "PanelLine"); Content = frame;
            jsonInput.TextChanged += delegate { status.Text = "导入会合并到草稿；同名标志使用导入值。"; };
            if (row != null) { nameInput.Text = row.Name; valueInput.Text = row.Value; typeInput.SelectedItem = row.Kind; }
            nameInput.TextChanged += delegate { if (row == null) typeInput.SelectedItem = nameInput.Text.Contains("Flag") ? "布尔" : nameInput.Text.Contains("Int") ? "数字" : "字符串"; };
            SelectMode(false); Loaded += delegate { nameInput.Focus(); if (SystemParameters.ClientAreaAnimation) PanelMotion.Reveal(frame, 170, 5, .992, null); };
            PreviewKeyDown += delegate(object sender, KeyEventArgs args) { if (args.Key == Key.Escape) { Close(); args.Handled = true; } };
        }
        private static Button MakeButton(string label, string name) { return new LocalizedButton { Content = label, Name = name, Height = 36, Padding = new Thickness(14, 0, 14, 0) }; }
        internal void SelectMode(bool json) { jsonMode = json; singleBody.Visibility = json ? Visibility.Collapsed : Visibility.Visible; jsonBody.Visibility = json ? Visibility.Visible : Visibility.Collapsed; singleTab.BorderThickness = new Thickness(json ? 1 : 2); jsonTab.BorderThickness = new Thickness(json ? 2 : 1); status.Text = json ? "导入会合并到草稿；同名标志使用导入值。" : "支持字符串、布尔或数字；确定后仍需点击应用 FFlags。"; if (IsLoaded) { if (json) jsonInput.Focus(); else nameInput.Focus(); } }
        internal void LoadFile(string path) { if (new FileInfo(path).Length > 1500000) throw new InvalidDataException("文件过大，JSON 上限为 1 MB。"); jsonInput.Text = File.ReadAllText(path, new UTF8Encoding(false, true)); SelectMode(true); }
    }
}
