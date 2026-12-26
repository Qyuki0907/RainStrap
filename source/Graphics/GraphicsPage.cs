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
        private StackPanel BuildGraphicsPage()
        {
            var root = Page("GraphicsSettingsPage", "画质与性能", "在画面细节和图形开销之间，找到舒服的平衡。");
            var presets = new Grid { Margin = new Thickness(0, 2, 0, 16) };
            string[] names = { "节能", "均衡", "清晰" }; int[] textures = { 0, 1, 3 }; int[] samples = { 1, 2, 4 };
            for (int index = 0; index < 3; index++)
            {
                presets.ColumnDefinitions.Add(new ColumnDefinition());
                int selected = index; var button = Button(names[index], false, "Preset" + index);
                button.Margin = new Thickness(index == 0 ? 0 : 5, 0, index == 2 ? 0 : 5, 0);
                button.Click += delegate {
                    SelectValue(textureInput, textures[selected]); SelectValue(msaaInput, samples[selected]);
                    SetSettingsStatus("已选择“" + names[selected] + "”，点击应用画质后生效。");
                };
                presets.Children.Add(button); Grid.SetColumn(button, index);
            }
            var quality = new StackPanel(); quality.Children.Add(SettingRow("纹理质量", "较低档位可减轻纹理负载", textureInput));
            quality.Children.Insert(0, presets);
            quality.Children.Add(new Border { Height = 1, Background = Line(), Margin = new Thickness(0, 15, 0, 15) });
            quality.Children.Add(SettingRow("抗锯齿", "MSAA · 平滑边缘", msaaInput));
            var presetCard = Card(quality); presetCard.Name = "GraphicsPresetSection";
            AddSettingsSection(root, "画质预设", presetCard);
            AddSettingsSection(root, "内存优化", BuildMemorySection());
            var dpi = new StackPanel(); dpi.Children.Add(dpiInput); dpi.Children.Add(Hint("更清晰，也可能增加 GPU 负载。"));
            AddSettingsSection(root, "DPI 缩放", Card(dpi));
            AddSettingsSection(root, "帧率上限", BuildFramerateSection());
            var reset = Button("恢复这些选项的默认值", false, "ResetGraphicsButton"); reset.HorizontalAlignment = HorizontalAlignment.Left;
            reset.Click += delegate { SelectValue(textureInput, -1); SelectValue(msaaInput, 0); dpiInput.IsChecked = false; SetSettingsStatus("已选回默认，点击应用后移除这些画质覆盖。"); };
            root.Children.Add(reset); root.Children.Add(Hint("应用前请关闭 Roblox。原配置会保留备份；更新后可重新应用。")); return root;
        }
        private async Task ApplyGraphicsAsync()
        {
            if (applying || closing || closeAnimating || multiCancellation != null) return;
            FlushAutoSave();
            applying = true; SetBusy(true);
            try {
                SavePreferencesCore(); SetSettingsStatus("正在应用，受保护的目录可能需要管理员授权。");
                string result = await GraphicsApplyService.ApplyAsync(ReadPreferences());
                if (!closing) { SetSettingsStatus(result); RefreshInstalledFlags(null); }
            }
            catch (Exception exception) { if (!closing) SetSettingsStatus("未应用：" + exception.Message); }
            finally { applying = false; if (!closing) SetBusy(false); }
        }
    }
}
