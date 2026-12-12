using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace RainStrap {
internal sealed partial class RainStrapWindow {
 private StackPanel modsPage,appearancePage;
 private RadioButton modsNav,appearanceNav;
 private ComboBox fontInput,gradientInput,profilePicker;
 private TextBlock appearanceStatus;
 private string backgroundImage="";
 private bool loadingFeatures;
 private static TextBox Input(string name){return new LocalizedTextBox{Name=name,Height=44,Padding=new Thickness(13,0,13,0),VerticalContentAlignment=VerticalAlignment.Center};}
 private Button ActionButton(string label,string name,Action action){var b=Button(label,false,name);b.Margin=new Thickness(0,0,8,8);b.Click+=delegate{try{action();}catch(Exception ex){SetSettingsStatus(ex.Message);}};return b;}
 private static WrapPanel Actions(params UIElement[] controls){var p=new WrapPanel{Margin=new Thickness(0,12,0,0)};foreach(var c in controls)p.Children.Add(c);return p;}
 private void InitializeExtraPages(){
 modsNav=Navigation("资源模组","mods","mods");appearanceNav=Navigation("外观主题","appearance","appearance");
 modsPage=BuildModsPage();appearancePage=BuildAppearancePage();pages.Children.Add(modsPage);pages.Children.Add(appearancePage);
 InitializeUtilityPages();
 Closed+=delegate{if(modCancellation!=null)modCancellation.Cancel();if(catalogCancellation!=null)catalogCancellation.Cancel();};
 }
 private StackPanel BuildFeaturesPage(){
 var root=Page("ConnectionSettingsPage","连接与隐私","浏览游戏、优选公开服务器，管理断线恢复与截图录像。");
 AddSettingsSection(root, "公开服务器优选", BuildBestServerSection());
 var rejoin=new StackPanel();rejoin.Children.Add(Label("自动重连"));rejoin.Children.Add(autoRejoinInput);rejoin.Children.Add(Hint("只响应断线日志（1 / 277）；优先重进监测到的服务器，缺少记录时使用启动目标。手动退出不会触发。最小化时继续监测，退出启动器后停止；多个客户端运行时跳过。"));AddSettingsSection(root, "自动重连", Card(rejoin));
 var privacy=new StackPanel();privacy.Children.Add(Label("Roblox 截图 / 录像"));privacy.Children.Add(screenshotsInput);recordingInput.Margin=new Thickness(0,14,0,0);privacy.Children.Add(recordingInput);
 privacy.Children.Add(Hint("阻止 Roblox 默认图片和视频目录写入；已有媒体移到同位置的 Rain Strap Backup，关闭开关后恢复。此项不能阻止系统或第三方录屏。"));
 screenshotsInput.Click+=delegate{SetCapture("Screenshots",screenshotsInput);};recordingInput.Click+=delegate{SetCapture("Videos",recordingInput);};AddSettingsSection(root, "截图与录像", Card(privacy));root.Children.Add(featureStatus);return root;
 }
 private void SetCapture(string kind,CheckBox box){if(loadingFeatures)return;try{ModStore.EnsureStopped();CaptureBlocker.SetBlocked(kind,box.IsChecked==true);if(savedPreferences!=null){savedPreferences.DisableRobloxScreenshots=CaptureBlocker.IsBlocked("Screenshots");savedPreferences.DisableRobloxRecording=CaptureBlocker.IsBlocked("Videos");PreferencesStore.Save(savedPreferences);}SetFeatureStatus(box.IsChecked==true?"已阻止默认目录；现有媒体已保留。":"已解除目录阻止并恢复原媒体目录。");}catch(Exception ex){SetFeatureStatus("未完成："+ex.Message);}finally{box.IsChecked=CaptureBlocker.IsBlocked(kind);}}
 private void SetFeatureStatus(string text){featureStatus.Text=text;featureStatus.ToolTip=text;SetSettingsStatus(text);}
 private void ObserveRejoin(){if(closing||closeAnimating||applying||multiCancellation!=null||RecoveryActive)return;try{autoRejoinController.Observe(savedPreferences.AutoRejoin,savedPreferences.GameInput,SetFeatureStatus);}catch(Exception ex){SetFeatureStatus("重连监测："+ex.Message);}}
 private Border BuildFlagProfiles(){
 var p=new StackPanel();p.Children.Add(Label("配置档与白名单"));p.Children.Add(profileNameInput);profilePicker=new LocalizedComboBox{Name="FFlagProfilePicker",Height=42,Margin=new Thickness(0,10,0,0)};RefreshProfiles();profilePicker.SelectionChanged+=delegate{if(profilePicker.SelectedItem!=null)profileNameInput.Text=profilePicker.SelectedItem.ToString();};p.Children.Add(profilePicker);
 p.Children.Add(Actions(ActionButton("保存当前草稿","SaveFFlagProfile",delegate{FFlagProfileStore.Save(profileNameInput.Text,flagsInput.Text);RefreshProfiles();SetSettingsStatus("配置档已保存。");}),ActionButton("载入配置档","LoadFFlagProfile",delegate{flagsInput.Text=FFlagProfileStore.Load(profileNameInput.Text);SetSettingsStatus("配置档已载入添加区，应用后生效。");}),ActionButton("白名单检测","CheckFFlagAllowlist",delegate{string[] unknown=FFlagProfileStore.Unverified(flagsInput.Text);SetSettingsStatus(unknown.Length==0?"全部匹配内置已核实子集。":"未核实 "+unknown.Length+" 项："+String.Join("、",unknown.Take(8)));}),ActionButton("清理未核实项","CleanFFlagAllowlist",delegate{int removed;string result=FFlagProfileStore.Clean(flagsInput.Text,out removed);if(removed==0){SetSettingsStatus("无需清理。");return;}FFlagProfileStore.Save("清理前-"+DateTime.Now.ToString("yyyyMMdd-HHmmss"),flagsInput.Text);flagsInput.Text=result;RefreshProfiles();SetSettingsStatus("已备份草稿，移除 "+removed+" 个未核实项；点击应用后写入。");})));
 p.Children.Add(Hint("白名单采用官方接口快照，可在 Roblox FFlags 页在线更新；未核实不等于官方禁止。清理仅修改草稿并自动留档。"));return Card(p);
 }
 private void RefreshProfiles(){if(profilePicker==null)return;profilePicker.Items.Clear();foreach(string n in FFlagProfileStore.Names())profilePicker.Items.Add(n);}
 private void LoadFeaturePreferences(){loadingFeatures=true;try{autoRejoinInput.IsChecked=savedPreferences.AutoRejoin;screenshotsInput.IsChecked=CaptureBlocker.IsBlocked("Screenshots");recordingInput.IsChecked=CaptureBlocker.IsBlocked("Videos");SelectValue(appearanceInput,ThemeIndex(savedPreferences.AppearanceTheme));SelectLauncherFont(savedPreferences.LauncherFont);SelectValue(gradientInput,savedPreferences.GradientAngle);backgroundImage=savedPreferences.BackgroundImage??"";LoadAppearanceOptions(savedPreferences.Appearance);}finally{loadingFeatures=false;}}
 private static readonly string[] ThemeNames={"Rain","Acrylic","Mica","Dark","Ocean","Lavender","Custom"};
 private static int ThemeIndex(string theme){int i=Array.IndexOf(ThemeNames,theme);return i<0?0:i;}
 private void ReadFeaturePreferences(LauncherPreferences p){p.AutoRejoin=autoRejoinInput.IsChecked==true;p.DisableRobloxScreenshots=screenshotsInput.IsChecked==true;p.DisableRobloxRecording=recordingInput.IsChecked==true;p.AppearanceTheme=ThemeNames[SelectedValue(appearanceInput,0)];p.LauncherFont=SelectedLauncherFont;p.BackgroundImage=backgroundImage;p.GradientAngle=SelectedValue(gradientInput,35);p.Appearance=ReadAppearanceOptions();}
 private void PreviewAppearance(){ApplyAppearance();}
 private static IEnumerable<DependencyObject> Descendants(DependencyObject obj){var seen=new HashSet<DependencyObject>();var queue=new Queue<DependencyObject>();queue.Enqueue(obj);while(queue.Count>0){var n=queue.Dequeue();if(!seen.Add(n))continue;yield return n;foreach(object c in LogicalTreeHelper.GetChildren(n))if(c is DependencyObject)queue.Enqueue((DependencyObject)c);if(n is Visual)for(int i=0;i<VisualTreeHelper.GetChildrenCount(n);i++)queue.Enqueue(VisualTreeHelper.GetChild(n,i));}}
}
}

