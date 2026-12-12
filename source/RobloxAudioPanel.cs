using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace RainStrap
{
    internal sealed partial class RainStrapWindow
    {
        private Slider robloxVolume;
        private TextBlock robloxVolumeLabel, robloxAudioStatus;
        private int robloxVolumeChoice = -1;
        private bool updatingRobloxVolume, draggingRobloxVolume;
        private DispatcherTimer robloxVolumeSave;
        private RobloxAudioController robloxAudio;

        private Border BuildRobloxAudioSection()
        {
            var content = new StackPanel(); content.Children.Add(Label("音量调节"));
            var row = new Grid(); row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(Hint("Roblox 总音量"));
            robloxVolumeLabel = Small("100%", 13); robloxVolumeLabel.Name = "RobloxVolumePercent"; row.Children.Add(robloxVolumeLabel); Grid.SetColumn(robloxVolumeLabel, 1); content.Children.Add(row);
            robloxVolume = new LocalizedSlider { Name = "RobloxMasterVolume", Minimum = 0, Maximum = 100, Value = 100, SmallChange = 1, LargeChange = 5, TickFrequency = 1, IsSnapToTickEnabled = true, Height = 32, Margin = new Thickness(0, 4, 0, 2), ToolTip = "Windows 音量合成器 · 所有 Roblox 游戏窗口" };
            robloxVolume.ValueChanged += delegate {
                robloxVolumeLabel.Text = ((int)robloxVolume.Value) + "%";
                if (updatingRobloxVolume) return;
                robloxVolumeChoice = (int)robloxVolume.Value;
                if (robloxAudio != null) robloxAudio.SetVolume(robloxVolumeChoice);
                if (robloxVolumeSave != null) { robloxVolumeSave.Stop(); robloxVolumeSave.Start(); }
            };
            robloxVolume.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler(delegate { draggingRobloxVolume = true; }));
            robloxVolume.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler(delegate { draggingRobloxVolume = false; }));
            content.Children.Add(robloxVolume);
            robloxAudioStatus = Hint("自动连接 Windows 音量合成器；同步调节多开客户端，新窗口也会跟随。"); robloxAudioStatus.Name = "RobloxAudioStatus"; content.Children.Add(robloxAudioStatus);
            robloxVolumeSave = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
            robloxVolumeSave.Tick += delegate { robloxVolumeSave.Stop(); PersistRobloxVolume(); };
            return Card(content);
        }
        private void LoadRobloxVolume(int value)
        {
            robloxVolumeChoice = value; updatingRobloxVolume = true;
            try { robloxVolume.Value = value < 0 ? 100 : value; }
            finally { updatingRobloxVolume = false; }
        }
        private void InitializeRobloxAudio()
        {
            if (!Program.Verification) robloxAudio = new RobloxAudioController(Dispatcher, robloxVolumeChoice, UpdateRobloxAudio);
        }
        private void UpdateRobloxAudio(AppAudioSnapshot snapshot)
        {
            if (closing) return;
            if (snapshot.Sessions > 0 && !draggingRobloxVolume) {
                updatingRobloxVolume = true;
                try { robloxVolume.Value = snapshot.Maximum; }
                finally { updatingRobloxVolume = false; }
            }
            robloxAudioStatus.Text = snapshot.Sessions > 0
                ? "已连接 " + snapshot.Sessions + " 个 Roblox 音频会话" + (snapshot.Minimum != snapshot.Maximum ? " · 音量不一致，拖动即可统一。" : " · 新客户端自动跟随。")
                : snapshot.Failures > 0 ? "暂时无法连接 Windows 音量合成器，将自动重试。" : "等待 Roblox 音频 · 新客户端发出声音后自动应用。";
            robloxAudioStatus.ToolTip = snapshot.Failures > 0 ? snapshot.Error : "使用 Windows 应用音量，不改变系统总音量和音乐播放器音量。";
        }
        private void PersistRobloxVolume()
        {
            if (Program.Verification || preferenceReadFailed || savedPreferences == null) return;
            try {
                var preferences = PreferencesStore.Load(); preferences.RobloxVolumePercent = robloxVolumeChoice; PreferencesStore.Save(preferences);
                savedPreferences.RobloxVolumePercent = robloxVolumeChoice;
            } catch (Exception error) { robloxAudioStatus.Text = "音量已调整，但偏好未保存：" + error.Message; }
        }
        private void ShutdownRobloxAudio()
        {
            if (robloxAudio != null) robloxAudio.Dispose();
            if (robloxVolumeSave != null && robloxVolumeSave.IsEnabled) { robloxVolumeSave.Stop(); PersistRobloxVolume(); }
        }
    }
}
