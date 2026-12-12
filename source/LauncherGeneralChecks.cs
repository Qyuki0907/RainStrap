using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows.Controls;

namespace RainStrap
{
    internal static class LauncherGeneralChecks
    {
        internal static void Run(string fixture, List<string> results)
        {
            string folder = Path.Combine(fixture, "launcher-general");
            var defaults = PreferencesStore.Load(folder);
            Check(defaults.UiLanguage == "zh-CN" && defaults.CloseAction == "Ask", "New and legacy installs default to Chinese and ask on close", results);
            defaults.UiLanguage = "en-US"; defaults.CloseAction = "Minimize"; defaults.GameInput = "123456";
            PreferencesStore.Save(defaults, folder);
            var restored = PreferencesStore.Load(folder);
            Check(restored.UiLanguage == "en-US" && restored.CloseAction == "Minimize" && restored.GameInput == "123456", "Language and remembered close behavior survive preference round trip", results);
            restored.CloseAction = "Ask"; PreferencesStore.Save(restored, folder);
            Check(PreferencesStore.Load(folder).CloseAction == "Ask", "Remembered close behavior can be reset to ask every time", results);

            var release = new ClientRelease { Hash = "version-1234567890abcdef", Version = "0.700.0.123" };
            var old = new ManagedClientState { Root = Path.Combine(folder, "client"), Active = "version-1111111111111111" };
            string prior = Path.Combine(old.Root, "Versions", old.Active, "RobloxPlayerBeta.exe");
            string current = Path.Combine(old.Root, "Versions", release.Hash, "RobloxPlayerBeta.exe");
            int installations = 0, activations = 0;
            var latest = ClientAutoUpdate.Execute(CancellationToken.None, (p, s) => { }, c => release, () => current, () => old,
                (r, s) => { installations++; }, s => { activations++; }, p => { });
            Check(latest.Current && !latest.Updated && installations == 0 && activations == 0, "Latest client skips downloading and activation", results);
            var updated = ClientAutoUpdate.Execute(CancellationToken.None, (p, s) => { }, c => release, () => prior, () => old,
                (r, s) => { installations++; }, s => { activations++; Check(s.Active == release.Hash, "Only verified latest version is activated", results); }, p => { });
            Check(updated.Current && updated.Updated && updated.Player == current && installations == 1 && activations == 1 && old.Active != release.Hash, "Older client downloads and activates latest without mutating prior state", results);
            var offline = ClientAutoUpdate.Execute(CancellationToken.None, (p, s) => { }, c => { throw new System.Net.WebException(); }, () => prior, () => old,
                (r, s) => { throw new Exception("Must not install while offline"); }, s => { throw new Exception("Must not activate while offline"); }, p => { });
            Check(offline.Offline && !offline.Current && offline.Player == prior, "Network failure reports fallback and preserves existing client", results);
            var broken = ClientAutoUpdate.Execute(CancellationToken.None, (p, s) => { }, c => release, () => prior, () => old,
                (r, s) => { throw new IOException("Partial download"); }, s => { throw new Exception("Must not activate partial install"); }, p => { });
            Check(broken.Offline && broken.Player == prior && old.Active != release.Hash, "Partial installation never activates or changes the old version", results);
            var badSignature = ClientAutoUpdate.Execute(CancellationToken.None, (p, s) => { }, c => release, () => prior, () => old,
                (r, s) => { }, s => { throw new Exception("Must not activate unverified client"); }, p => { if (p == current) throw new System.Security.SecurityException(); });
            Check(badSignature.Offline && badSignature.Player == prior, "Signature failure keeps the verified fallback client", results);
            bool rejected = false;
            try { ClientAutoUpdate.Execute(CancellationToken.None, (p, s) => { }, c => { throw new System.Net.WebException(); }, () => null, () => old, (r, s) => { }, s => { }, p => { }); }
            catch (IOException) { rejected = true; }
            Check(rejected, "Offline first install reports an error instead of inventing a usable client", results);
            using (var cancel = new CancellationTokenSource()) {
                rejected = false;
                try { ClientAutoUpdate.Execute(cancel.Token, (p, s) => { }, c => release, () => prior, () => old,
                    (r, s) => cancel.Cancel(), s => { throw new Exception("Must not activate after cancellation"); }, p => { }); }
                catch (OperationCanceledException) { rejected = true; }
                Check(rejected && old.Active != release.Hash, "Cancellation between install and activation preserves prior version", results);
            }

            string original = L10n.Current;
            try {
                var button = new LocalizedButton { Content = "开始游戏" };
                var text = new LocalizedTextBlock { Text = "音乐播放器" };
                var user = new LocalizedTextBlock(); L10n.SetPreserve(user, true); user.Text = "开始游戏";
                var input = new LocalizedTextBox { Text = "开始游戏" };
                L10n.SetLanguage("en-US");
                Check((string)button.Content == "Start game" && text.Text == "Music player", "Live language switch translates already-created controls", results);
                text.Text = "保存失败：请先选择服务器。";
                Check(text.Text == "Save failed: Select a server first.", "New dynamic status messages use the active language", results);
                Check(!L10n.HasChinese(L10n.T("已选 2 个账号 · 间隔 5 秒 · 检测到 3 个 Roblox 进程")), "Account summary translates numeric labels and dynamic fragments together", results);
                Check(user.Text == "开始游戏" && input.Text == "开始游戏", "Account and song text plus editable input are preserved verbatim", results);
                L10n.SetLanguage("zh-CN");
                Check((string)button.Content == "开始游戏" && text.Text == "保存失败：请先选择服务器。", "Switching back restores original Chinese values without rebuilding controls", results);
            }
            finally { L10n.SetLanguage(original); }
        }
        private static void Check(bool value, string label, List<string> results)
        { if (!value) throw new InvalidOperationException(label); results.Add("PASS " + label); }
    }
}
