using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;

namespace RainStrap
{
    internal sealed partial class RainStrapWindow
    {
        private ListBox associatedAppsList;
        private TextBlock associatedAppsStatus;

        private FrameworkElement BuildAssociatedAppsSection()
        {
            var body = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            var description = Hint("Roblox 窗口打开后，自动启动名单里的软件。");
            description.SetResourceReference(TextBlock.ForegroundProperty, "PanelInk");
            body.Children.Add(description);
            associatedAppsList = new ListBox {
                Name = "AssociatedAppsList", MaxHeight = 164, BorderThickness = new Thickness(0),
                Margin = new Thickness(0, 10, 0, 0), SelectionMode = SelectionMode.Extended
            };
            associatedAppsList.SetResourceReference(Control.BackgroundProperty, "PanelInput");
            ScrollViewer.SetHorizontalScrollBarVisibility(associatedAppsList, ScrollBarVisibility.Disabled);
            SmoothScroll.Attach(associatedAppsList);
            body.Children.Add(associatedAppsList);
            associatedAppsStatus = Hint("");
            associatedAppsStatus.Name = "AssociatedAppsStatus";
            associatedAppsStatus.SetResourceReference(TextBlock.ForegroundProperty, "PanelInk");
            body.Children.Add(associatedAppsStatus);

            var add = Button("添加软件…", false, "AddAssociatedApps");
            var remove = Button("移除选中", false, "RemoveAssociatedApps");
            add.Margin = new Thickness(0, 0, 8, 4);
            remove.Margin = new Thickness(0, 0, 0, 4);
            remove.IsEnabled = false;
            associatedAppsList.SelectionChanged += delegate { remove.IsEnabled = associatedAppsList.SelectedItems.Count > 0; };
            add.Click += delegate {
                var picker = new OpenFileDialog {
                    Title = L10n.T("选择关联软件"), Filter = L10n.T("Windows 程序|*.exe"),
                    CheckFileExists = true, Multiselect = true, DereferenceLinks = true
                };
                if (picker.ShowDialog(this) != true) return;
                try {
                    var files = picker.FileNames.Select(AssociatedApps.NormalizePath);
                    SaveAssociatedApps(savedPreferences.AssociatedAppPaths.Concat(files).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
                }
                catch (Exception) { ShowAssociatedAppsError("无法添加软件，请检查所选 EXE 和配置文件。"); }
            };
            remove.Click += delegate {
                var selected = associatedAppsList.SelectedItems.Cast<ListBoxItem>().Select(item => (string)item.Tag).ToArray();
                try { SaveAssociatedApps(savedPreferences.AssociatedAppPaths.Except(selected, StringComparer.OrdinalIgnoreCase).ToArray()); }
                catch (Exception) { ShowAssociatedAppsError("无法保存关联软件名单。"); }
            };
            var actions = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            actions.Children.Add(add);
            actions.Children.Add(remove);
            body.Children.Add(actions);
            return Card(new LocalizedExpander { Name = "AssociatedAppsSection", Header = "关联软件启动", Content = body });
        }

        internal void SaveAssociatedApps(string[] paths)
        {
            SaveGeneral(preferences => preferences.AssociatedAppPaths = paths);
            LoadAssociatedApps();
        }

        private void ShowAssociatedAppsError(string message)
        {
            associatedAppsStatus.Text = message;
            associatedAppsStatus.Visibility = Visibility.Visible;
        }

        private void LoadAssociatedApps()
        {
            associatedAppsList.Items.Clear();
            foreach (string path in savedPreferences.AssociatedAppPaths)
            {
                var name = new TextBlock { Text = Path.GetFileNameWithoutExtension(path), TextTrimming = TextTrimming.CharacterEllipsis };
                var location = new TextBlock { Text = path, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 11 };
                var row = new StackPanel { Margin = new Thickness(6, 4, 6, 4) };
                row.Children.Add(name);
                row.Children.Add(location);
                var item = new ListBoxItem { Content = row, Tag = path, ToolTip = path, HorizontalContentAlignment = HorizontalAlignment.Stretch };
                AutomationProperties.SetName(item, path);
                associatedAppsList.Items.Add(item);
            }
            bool empty = associatedAppsList.Items.Count == 0;
            associatedAppsList.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
            associatedAppsStatus.Text = empty ? "点击「添加软件」选择要一起打开的 EXE。" : "";
            associatedAppsStatus.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
