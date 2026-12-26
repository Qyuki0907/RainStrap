using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace RainStrap
{
    internal sealed partial class RainStrapWindow
    {
        private StackPanel BuildFlagsPage()
        {
            return BuildFlagWorkspace();
        }

        private StackPanel BuildLegacyFlagsEditor()
        {
            var root = Page("FastFlagsJsonPage", "FFlags", "左侧编写，右侧查看当前客户端已写入的配置。");
            var sections = new Grid { Name = "FastFlagsSections" };
            sections.ColumnDefinitions.Add(new ColumnDefinition()); sections.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) }); sections.ColumnDefinitions.Add(new ColumnDefinition());
            var editor = new StackPanel(); editor.Children.Add(Label("添加区")); editor.Children.Add(flagsInput);
            editor.Children.Add(Hint("编写或导入自定义 JSON，点击下方应用后写入。"));
            var actions = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Rows = 2, Margin = new Thickness(-4, 10, -4, 0), Name = "FastFlagsEditorActions" };
            var validate = Button("校验", false, "ValidateFastFlagsButton");
            validate.Click += delegate { try { SetSettingsStatus("JSON 有效，共 " + FastFlagStore.Parse(flagsInput.Text).Count + " 项。官方可能忽略未列入白名单的标志。"); } catch (Exception exception) { SetSettingsStatus(exception.Message); } };
            var import = Button("导入 JSON", false, "ImportFastFlagsButton"); import.Margin = new Thickness(8, 0, 0, 8);
            import.Click += delegate { var dialog = new Microsoft.Win32.OpenFileDialog { Filter = L10n.T("JSON 文件|*.json"), CheckFileExists = true }; if (dialog.ShowDialog(this) != true) return; try { if (new FileInfo(dialog.FileName).Length > 1048576) throw new InvalidDataException("文件不得超过 1 MB。"); string value = File.ReadAllText(dialog.FileName, System.Text.Encoding.UTF8); FastFlagStore.ValidateJson(value); flagsInput.Text = value; SetSettingsStatus("已导入编辑区，点击应用后生效。"); } catch (Exception exception) { SetSettingsStatus("导入失败：" + exception.Message); } };
            var export = Button("导出 JSON", false, "ExportFastFlagsButton"); export.Margin = new Thickness(8, 0, 0, 8);
            export.Click += delegate { try { FastFlagStore.ValidateJson(flagsInput.Text); var dialog = new Microsoft.Win32.SaveFileDialog { Filter = L10n.T("JSON 文件|*.json"), FileName = "RainStrap-FFlags.json" }; if (dialog.ShowDialog(this) == true) { File.WriteAllText(dialog.FileName, flagsInput.Text, new System.Text.UTF8Encoding(false)); SetSettingsStatus("FFlags 已导出。"); } } catch (Exception exception) { SetSettingsStatus("导出失败：" + exception.Message); } };
            var clear = Button("清空自定义项", false, "ClearFastFlagsButton"); clear.Margin = new Thickness(8, 0, 0, 8);
            clear.Click += delegate { flagsInput.Text = "{}"; SetSettingsStatus("编辑区已清空，点击应用后撤销 Rain Strap 管理的自定义项。"); };
            foreach (Button action in new Button[] { validate, import, export, clear }) { action.Margin = new Thickness(4, 0, 4, 8); action.Height = 36; action.Padding = new Thickness(6, 0, 6, 0); action.FontSize = 12; action.VerticalAlignment = VerticalAlignment.Top; actions.Children.Add(action); }
            editor.Children.Add(actions);
            var editorCard = Card(editor); editorCard.Name = "FastFlagsEditorSection"; sections.Children.Add(editorCard);
            var installed = new StackPanel(); installed.Children.Add(Label("已装配区")); installed.Children.Add(flagsPreview);
            flagsPreviewStatus = Hint("尚未读取客户端配置。"); flagsPreviewStatus.Name = "FastFlagsPreviewStatus"; installed.Children.Add(flagsPreviewStatus);
            var refresh = Button("刷新已装配", false, "RefreshFastFlagsButton"); refresh.Height = 36; refresh.Margin = new Thickness(0, 10, 0, 8); refresh.Click += delegate { RefreshInstalledFlags(null); }; installed.Children.Add(refresh);
            installed.Children.Add(Hint("只读预览，可选中文字复制。编写和校验不会更改这里。"));
            var installedCard = Card(installed); installedCard.Name = "FastFlagsInstalledSection"; sections.Children.Add(installedCard); Grid.SetColumn(installedCard, 2); root.Children.Add(sections);
            root.Children.Add(Hint("支持字符串、数字、布尔值。先关闭 Roblox 再应用；网页启动同一客户端版本也读取此配置，更新版本后需重新应用。"));
            root.Children.Add(Hint("预览显示磁盘配置，不代表游戏已读取或采纳。FFlags 受官方白名单限制；纹理、抗锯齿和 DPI 与画质性能页面同步。"));
            root.Children.Add(BuildFlagProfiles());
            return root;
        }

        internal void RefreshInstalledFlags(string playerPath)
        {
            try {
                int target = flagTarget == null ? 0 : SelectedValue(flagTarget, 0);
                InstalledFlagsSnapshot snapshot = GraphicsSettings.ReadInstalledFlags(
                    playerPath ?? (target == 1 ? NativeClientDiscovery.FindStudio() : RobloxLocator.FindLatestPlayer()), flagOptions.AllowlistOnly);
                flagsPreview.Text = snapshot.Json;
                flagsPreviewStatus.Text = (target == 1 ? "Studio · " : target == 2 ? "Player 预览（应用目标含 Studio）· " : "Player · ") + snapshot.Status;
                flagsPreviewStatus.ToolTip = snapshot.Path;
                flagsPreview.ToolTip = snapshot.Path;
            }
            catch (Exception exception) { flagsPreview.Text = ""; flagsPreviewStatus.Text = "读取失败：" + exception.Message; flagsPreviewStatus.ToolTip = exception.Message; flagsPreview.ToolTip = null; }
        }
 private Border BuildFlagProfiles(){
 var p=new StackPanel();p.Children.Add(Label("配置档与白名单"));p.Children.Add(profileNameInput);profilePicker=new LocalizedComboBox{Name="FFlagProfilePicker",Height=42,Margin=new Thickness(0,10,0,0)};RefreshProfiles();profilePicker.SelectionChanged+=delegate{if(profilePicker.SelectedItem!=null)profileNameInput.Text=profilePicker.SelectedItem.ToString();};p.Children.Add(profilePicker);
 p.Children.Add(Actions(ActionButton("保存当前草稿","SaveFFlagProfile",delegate{FFlagProfileStore.Save(profileNameInput.Text,flagsInput.Text);RefreshProfiles();SetSettingsStatus("配置档已保存。");}),ActionButton("载入配置档","LoadFFlagProfile",delegate{flagsInput.Text=FFlagProfileStore.Load(profileNameInput.Text);SetSettingsStatus("配置档已载入添加区，应用后生效。");}),ActionButton("白名单检测","CheckFFlagAllowlist",delegate{string[] unknown=FFlagProfileStore.Unverified(flagsInput.Text);SetSettingsStatus(unknown.Length==0?"全部匹配内置已核实子集。":"未核实 "+unknown.Length+" 项："+String.Join("、",unknown.Take(8)));}),ActionButton("清理未核实项","CleanFFlagAllowlist",delegate{int removed;string result=FFlagProfileStore.Clean(flagsInput.Text,out removed);if(removed==0){SetSettingsStatus("无需清理。");return;}FFlagProfileStore.Save("清理前-"+DateTime.Now.ToString("yyyyMMdd-HHmmss"),flagsInput.Text);flagsInput.Text=result;RefreshProfiles();SetSettingsStatus("已备份草稿，移除 "+removed+" 个未核实项；点击应用后写入。");})));
 p.Children.Add(Hint("白名单采用官方接口快照，可在 Roblox FFlags 页在线更新；未核实不等于官方禁止。清理仅修改草稿并自动留档。"));return Card(p);
 }
 private void RefreshProfiles(){if(profilePicker==null)return;profilePicker.Items.Clear();foreach(string n in FFlagProfileStore.Names())profilePicker.Items.Add(n);}
    }
}
