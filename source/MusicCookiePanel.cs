using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RainStrap
{
    internal sealed partial class MusicPanel
    {
        private static readonly string[] CookieProviders = { "Netease", "QQ", "Kugou" };
        private PasswordBox cookieDraft;
        private void ClearCookieDraft() { if (cookieDraft != null) cookieDraft.Clear(); }
        private void CookieNote(string value, string name, double size)
        {
            var note = Text(value, size, "PanelMuted"); note.Name = name; note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 6, 0, 9); drawerContent.Children.Add(note);
        }
        private void ShowCookies() { ShowCookies(0); }
        private void ShowCookies(int selected)
        {
            OpenDrawer("登录 Cookie"); showingQueue = false;
            var navigation = new WrapPanel();
            navigation.Children.Add(Action("‹ 音乐源", "MusicCookieBack", ShowSources));
            var how = Action("如何获取", "MusicCookieHow", delegate { ShowCookieHelp(selected); }); navigation.Children.Add(how); drawerContent.Children.Add(navigation);
            CookieNote("手动导入自己的网页登录信息，让播放器向官方接口申请该账号可用的播放权限。会员、单曲购买和地区限制由平台判断。", "MusicCookieIntro", 12);
            var platforms = new LocalizedComboBox { Name = "MusicCookieProvider", Height = 36, Margin = new Thickness(0, 2, 0, 8), Style = MakeComboStyle() };
            foreach (string provider in CookieProviders) platforms.Items.Add(MusicAddress.Name(provider));
            platforms.SelectedIndex = selected; drawerContent.Children.Add(platforms);
            string chosen = CookieProviders[selected];
            var state = Text(Player.Preferences.Cookies.Exists(chosen) ? "已加密保存 · 尚未验证有效性" : "未导入 Cookie", 11, "PanelMuted"); state.Name = "MusicCookieState"; state.TextWrapping = TextWrapping.Wrap; state.Margin = new Thickness(0, 4, 0, 12); drawerContent.Children.Add(state);
            drawerContent.Children.Add(Text("粘贴 Header String", 12, "PanelInk"));
            var entry = new PasswordBox { Name = "MusicCookieInput", Height = 50, MaxLength = 32768, FontSize = 15, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 8, 0, 4), VerticalContentAlignment = VerticalAlignment.Center, Style = null };
            cookieDraft = entry;
            entry.SetResourceReference(Control.BackgroundProperty, "PanelInput"); entry.SetResourceReference(Control.ForegroundProperty, "PanelInk"); entry.SetResourceReference(Control.BorderBrushProperty, "PanelLine"); entry.BorderThickness = new Thickness(1);
            var template = new ControlTemplate(typeof(PasswordBox)); var edge = new FrameworkElementFactory(typeof(Border)); edge.SetValue(Border.CornerRadiusProperty, new CornerRadius(10)); edge.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty)); edge.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty)); edge.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty)); edge.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            var host = new FrameworkElementFactory(typeof(ScrollViewer)); host.Name = "PART_ContentHost"; host.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center); host.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden); host.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled); edge.AppendChild(host); template.VisualTree = edge; entry.Template = template; drawerContent.Children.Add(entry);
            CookieNote("输入默认隐藏；保存后立即清空。留空不会覆盖已存信息。只读取你主动粘贴的内容。", "MusicCookieInputHint", 10);
            platforms.SelectionChanged += delegate { entry.Clear(); ShowCookies(platforms.SelectedIndex); };
            how.Click += delegate { entry.Clear(); };
            var actions = new WrapPanel();
            actions.Children.Add(Action("保存 Cookie", "MusicCookieSave", delegate {
                if (entry.Password.Length == 0) { state.Text = "请先粘贴 Cookie，已保存的信息保持不变。"; return; }
                try { Player.Preferences.Cookies.Save(chosen, entry.Password); entry.Clear(); state.Text = "已使用 Windows 当前用户加密保存。下一次播放会使用此登录信息；是否有效以平台返回结果为准。"; }
                catch (Exception) { entry.Clear(); state.Text = "保存失败：请确认导出格式为 Header String，并检查本机存储权限。"; }
            }));
            actions.Children.Add(Action("清除登录", "MusicCookieClear", delegate {
                try { Player.Preferences.Cookies.Clear(chosen); entry.Clear(); state.Text = "本机已移除此平台的登录信息。已获取的音频可能继续播放；重新播放将按未登录状态请求。"; }
                catch (Exception) { state.Text = "无法移除登录文件，请检查本机存储权限。"; }
            })); drawerContent.Children.Add(actions);
            CookieNote("网页登录 Cookie 可能过期，也可能无法用于部分歌曲或接口。播放失败时请先在官网确认账号和歌曲权限，再重新导入。", "MusicCookieCompatibility", 10);
            var notice = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            notice.Children.Add(Text("安全提示与免责声明", 13, "PanelInk"));
            var safety = Text("Rain Strap 的本机登录配置保存了你的音乐平台 Cookie，并使用 Windows 当前用户加密。Cookie 具有账号登录权限，请勿将 Cookie 或相关配置泄露给他人，否则可能导致账号被盗。请勿上传到群聊、网盘或日志反馈中。", 11, "PanelMuted"); safety.Name = "MusicCookieSafety"; safety.TextWrapping = TextWrapping.Wrap; safety.Margin = new Thickness(0, 8, 0, 8); notice.Children.Add(safety);
            var disclaimer = Text("如账号被盗用或被封禁，Rain Strap 不承担任何责任。请务必保护好你的账号安全。仅使用本人账号，并遵守音乐平台的使用条款。", 11, "PanelMuted"); disclaimer.Name = "MusicCookieDisclaimer"; disclaimer.TextWrapping = TextWrapping.Wrap; notice.Children.Add(disclaimer);
            var card = new Border { Padding = new Thickness(14), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Child = notice }; card.SetResourceReference(Border.BackgroundProperty, "PanelCard"); card.SetResourceReference(Border.BorderBrushProperty, "PanelLine"); drawerContent.Children.Add(card);
        }
        private void ShowCookieHelp(int selected)
        {
            OpenDrawer("如何获取 Cookie"); showingQueue = false;
            drawerContent.Children.Add(Action("‹ 返回登录 Cookie", "MusicCookieHelpBack", delegate { ShowCookies(selected); }));
            CookieNote("1  安装 Cookie-Editor", "MusicCookieHelpStep1", 14);
            CookieNote("点击下面的官网按钮，选择你正在使用的浏览器，在浏览器扩展商店中安装 Cookie-Editor。", "MusicCookieHelpBrowser", 12);
            drawerContent.Children.Add(Action("Cookie-Editor 官网 / 安装插件", "MusicCookieExtension", delegate { OpenMusicHelp("https://cookie-editor.com/"); }));
            CookieNote("2  打开音乐官网并登录自己的账号", "MusicCookieHelpStep2", 14);
            var sites = new WrapPanel();
            foreach (string service in CookieProviders) { string provider = service; sites.Children.Add(Action(MusicAddress.Name(provider) + "官网", "MusicCookieSite" + provider, delegate { OpenMusicHelp(MusicOfficialTransport.Home(provider)); })); } drawerContent.Children.Add(sites);
            CookieNote("会员歌曲需该账号本身具备会员或已购权限。导出前请确认网页上显示已登录，并能播放你想听的歌曲。", "MusicCookieHelpRights", 11);
            CookieNote("3  点击扩展 → Export → Header String", "MusicCookieHelpStep3", 14);
            CookieNote("停留在对应平台官方网页，点击浏览器工具栏的 Cookie-Editor 图标，再点击 Export（导出），选择 Header String。复制的是 name=value; name2=value2 这种格式，不要选 JSON 或 Netscape。", "MusicCookieHelpExport", 12);
            CookieNote("4  回到 Rain Strap，选择对应平台并粘贴保存", "MusicCookieHelpStep4", 14);
            CookieNote("在“音乐源 → 登录 Cookie”中选择同一平台，粘贴到隐藏输入框并保存，再播放歌曲。Cookie 仅发送到对应平台的 HTTPS 官方接口，不发往自定义 API、封面或音频 CDN。", "MusicCookieHelpPaste", 12);
            CookieNote("请保护好复制的登录信息，完成后建议清空系统剪贴板。遇到验证或过期，请在官网重新登录后再次导出。", "MusicCookieHelpPrivacy", 11);
            drawerContent.Children.Add(Action("查看参考教程", "MusicCookieReference", delegate { OpenMusicHelp("https://www.mcmod.cn/class/22384.html"); }));
        }
        private void OpenMusicHelp(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception) { SetStatus("无法打开浏览器，请稍后重试。"); }
        }
    }
}
