using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RainStrap
{
    internal sealed partial class MusicPanel
    {
        private async Task ShowKugouAccount(bool rescan)
        {
            CancelWorkspaceSearch();
            workspacePlaylists.SelectedItem = null;
            L10n.SetPreserve(workspaceHeading, false);
            ShowMusicResults("酷狗音乐歌单", "正在确认登录…");
            trackColumns.Visibility = resultPlay.Visibility = resultQueue.Visibility = resultSave.Visibility = Visibility.Collapsed;
            int revision = workspaceRevision;
            musicAccount.IsEnabled = false;
            var connection = Player.Preferences.KugouAccount;
            var session = connection.SavedSession();
            try
            {
                if (rescan || session == null)
                {
                    var signedIn = await SignInKugou();
                    if (disposed) return;
                    if (signedIn == null)
                    {
                        if (workspaceRevision == revision)
                        {
                            if (session != null) ShowAccountPlaylists(kugouPlaylists);
                            else workspaceMessage.Text = "扫码登录后可查看酷狗歌单。";
                        }
                        return;
                    }
                    connection.SaveSession(signedIn);
                    session = signedIn;
                    kugouPlaylists = new MusicPlaylist[0];
                }
                kugouAccount = Tuple.Create(session.Id, session.Name);
                UpdateAccountCaption();
                UpdateMusicSidebar();
                if (workspaceRevision == revision) workspaceMessage.Text = "正在读取歌单…";
                using (var request = new CancellationTokenSource(TimeSpan.FromSeconds(45)))
                    kugouPlaylists = await connection.Playlists(session, request.Token);
                if (disposed) return;
                UpdateMusicSidebar();
                if (workspaceRevision == revision) ShowAccountPlaylists(kugouPlaylists);
            }
            catch (Exception)
            {
                if (!disposed && workspaceRevision == revision) workspaceMessage.Text = "无法读取酷狗音乐账号或歌单，请重试或重新扫码。";
            }
            finally
            {
                if (!disposed)
                {
                    musicAccount.IsEnabled = true;
                    if (session != null && workspaceRevision == revision) kugouRelogin.Visibility = Visibility.Visible;
                }
            }
        }

        private async Task<MusicKugou.Session> SignInKugou()
        {
            var lifetime = new CancellationTokenSource();
            var completed = new TaskCompletionSource<MusicKugou.Session>(TaskCreationOptions.RunContinuationsAsynchronously);
            var heading = Text(L10n.T("用酷狗音乐扫码"), 22, "PanelInk");
            heading.FontWeight = FontWeights.SemiBold;
            heading.HorizontalAlignment = HorizontalAlignment.Center;
            var image = new Image { Width = 192, Height = 192, Stretch = Stretch.Uniform, SnapsToDevicePixels = true };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
            var tile = new Border { Width = 216, Height = 216, Background = Brushes.White, CornerRadius = new CornerRadius(12),
                Margin = new Thickness(0, 16, 0, 14), Child = image };
            var state = Text("", 13, "PanelMuted");
            state.TextWrapping = TextWrapping.Wrap;
            state.TextAlignment = TextAlignment.Center;
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
            var refresh = new LocalizedButton { Name = "MusicKugouQrRefresh", Style = buttonStyle, Margin = new Thickness(2) };
            refresh.Content = L10n.T("刷新二维码");
            var cancel = new LocalizedButton { Name = "MusicKugouQrCancel", Style = buttonStyle, Margin = new Thickness(2) };
            cancel.Content = L10n.T("取消");
            cancel.IsCancel = true;
            actions.Children.Add(refresh);
            actions.Children.Add(cancel);
            var content = new StackPanel { Margin = new Thickness(23) };
            content.Children.Add(heading);
            content.Children.Add(tile);
            content.Children.Add(state);
            content.Children.Add(actions);
            var dialog = new Window { Title = L10n.T("酷狗音乐扫码登录"), Owner = owner, Width = 354,
                SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, Content = content,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false };
            foreach (string key in new[] { "PanelInk", "PanelMuted", "PanelLine", "PanelButton", "PanelButtonInk" })
            {
                var brush = TryFindResource(key);
                if (brush != null) dialog.Resources[key] = brush;
            }
            dialog.Background = TryFindResource("PanelButton") as Brush ?? Brushes.WhiteSmoke;
            kugouLogin = dialog;
            cancel.Click += delegate { dialog.Close(); };
            dialog.Closed += delegate { kugouLogin = null; lifetime.Cancel(); completed.TrySetResult(null); };
            Task running = null;
            refresh.Click += delegate { running = RunKugouQr(dialog, image, state, refresh, completed, lifetime.Token); };
            dialog.Show();
            running = RunKugouQr(dialog, image, state, refresh, completed, lifetime.Token);
            try
            {
                var session = await completed.Task;
                if (dialog.IsVisible) dialog.Close();
                await running;
                return session;
            }
            finally
            {
                if (dialog.IsVisible) dialog.Close();
                lifetime.Dispose();
            }
        }

        private static async Task RunKugouQr(Window dialog, Image image, TextBlock state, Button refresh,
            TaskCompletionSource<MusicKugou.Session> completed, CancellationToken lifetime)
        {
            refresh.IsEnabled = false;
            image.Source = null;
            state.Text = L10n.T("正在获取二维码…");
            using (var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime))
            {
                request.CancelAfter(TimeSpan.FromMinutes(4));
                try
                {
                    var qr = await MusicKugou.CreateQr(request.Token);
                    request.Token.ThrowIfCancellationRequested();
                    using (var stream = new MemoryStream(qr.Image))
                        image.Source = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    state.Text = L10n.T("请用酷狗音乐 App 扫描二维码");
                    while (true)
                    {
                        await Task.Delay(3000, request.Token);
                        var result = await MusicKugou.PollQr(qr, request.Token);
                        request.Token.ThrowIfCancellationRequested();
                        if (result.Item2 != null) { completed.TrySetResult(result.Item2); return; }
                        if (result.Item1 == "0") break;
                        if (result.Item1 == "2") state.Text = L10n.T("已扫码，请在手机上确认登录");
                    }
                    image.Source = null;
                    state.Text = L10n.T("二维码已过期，请刷新。");
                }
                catch (OperationCanceledException)
                {
                    if (!lifetime.IsCancellationRequested) { image.Source = null; state.Text = L10n.T("二维码已过期，请刷新。"); }
                }
                catch (Exception)
                {
                    if (!lifetime.IsCancellationRequested) { image.Source = null; state.Text = L10n.T("酷狗扫码请求失败，请刷新重试。"); }
                }
                finally { if (dialog.IsVisible) refresh.IsEnabled = true; }
            }
        }
    }
}
