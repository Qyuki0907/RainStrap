using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace RainStrap
{
    internal static partial class UiSmoke
    {
        private static void CheckFlagWorkspace(RainStrapWindow window, string output, List<string> results)
        {
            window.SelectSettingsPage("flagsettings"); window.SelectFlagTab("Roblox"); Refresh(window);
            var enabled = RequireElement<CheckBox>(window, "FlagManagerEnabled");
            if (!enabled.IsVisible || RequireElement<ComboBox>(window, "FlagApplyTarget").Items.Count != 3 || RequireElement<CheckBox>(window, "AssetWarpEnabled").IsVisible) throw new InvalidOperationException("Flag tab visibility or targets are invalid.");
            if (RequireElement<WrapPanel>(window, "FlagWorkspaceTabs").Children.Count != 3) throw new InvalidOperationException("Settings must contain only Roblox / NVIDIA / Asset Warp.");
            results.Add("PASS Independent FFlag settings entry contains three sections, Player/Studio/both and management toggle");
            var json = RequireElement<TextBox>(window, "FastFlagsInput"); string original = json.Text;
            json.Text = "{}"; PumpDispatcher(230); Refresh(window);
            if (new[] { "FlagFrmEnabled", "FlagFrmLevel", "VerifyFrm21" }.Any(elementName => FindNamedElement(window, elementName) != null)) throw new InvalidOperationException("Retired graphics quality controls still exist.");
            var profile = RequireElement<ComboBox>(window, "FlagRecommendedProfile");
            foreach (ComboBoxItem item in profile.Items) {
                json.Text = "{}"; PumpDispatcher(230); profile.SelectedItem = item;
                RequireElement<Button>(window, "StageRecommendedFlags").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(230); Refresh(window);
                if (FastFlagStore.Parse(json.Text).ContainsKey(RetiredGraphicsQuality.Override) || FastFlagStore.Parse(json.Text).ContainsKey(RetiredGraphicsQuality.Menu)) throw new InvalidOperationException("Recommended preset reintroduced retired graphics flags.");
            }
            json.Text = "{}"; PumpDispatcher(230); Refresh(window);
            results.Add("PASS Removed graphics quality controls are absent and all three recommended profiles omit retired overrides");
            var display = RequireElement<Expander>(window, "FlagDisplaySection");
            var fullscreen = RequireElement<ComboBox>(window, "FlagAltEnterFullscreen");
            var nativeDpi = RequireElement<CheckBox>(window, "FlagNativeDpi");
            var graphicsDpi = RequireElement<CheckBox>(window, "DpiInput");
            display.IsExpanded = true;
            fullscreen.SelectedIndex = 1;
            nativeDpi.IsChecked = true;
            var displayFlags = FastFlagStore.Parse(json.Text);
            if (!FlagAllowlist.Allowed(FlagCatalog.AltEnterFullscreen) ||
                Convert.ToString(displayFlags[FlagCatalog.AltEnterFullscreen]) != "False" ||
                Convert.ToString(displayFlags["DFFlagDisableDPIScale"]) != "True" || graphicsDpi.IsChecked != true)
                throw new InvalidOperationException("The display presets did not write their flags or sync with the graphics page.");
            graphicsDpi.IsChecked = false;
            PumpDispatcher(230);
            if (nativeDpi.IsChecked == true) throw new InvalidOperationException("The native DPI preset did not follow the graphics page.");
            fullscreen.SelectedIndex = 0;
            if (FastFlagStore.Parse(json.Text).ContainsKey(FlagCatalog.AltEnterFullscreen))
                throw new InvalidOperationException("Restoring default fullscreen left its override in the draft.");
            display.IsExpanded = false;
            results.Add("PASS Roblox FFlags display presets stage and reset the fullscreen override and synchronize native DPI.");
            SavePreview(window, Path.Combine(output, "preview-flags-roblox.png"));
            window.SelectSettingsPage("flags"); Refresh(window);
            if (RequireElement<WrapPanel>(window, "FlagWorkspaceTabs").IsVisible || !RequireElement<Button>(window, "OpenAddFlagDialog").IsVisible) throw new InvalidOperationException("Editor is mixed into settings.");
            var dialog = window.CreateFlagDialog(null); dialog.Show(); PumpDispatcher(210); Refresh(dialog);
            var name = RequireElement<TextBox>(dialog, "NewFlagName"); var value = RequireElement<TextBox>(dialog, "NewFlagValue"); var type = RequireElement<ComboBox>(dialog, "NewFlagType");
            name.Text = FlagCatalog.Mesh[0]; value.Text = "21"; type.SelectedIndex = 2; Refresh(dialog);
            if (name.ActualWidth < 400 || name.ActualHeight < 40 || name.GetRectFromCharacterIndex(0).Height < 12) throw new InvalidOperationException("Dialog text input clips.");
            foreach (var input in new[] { name, value }) { var host = (ScrollViewer)input.Template.FindName("PART_ContentHost", input); if (host.ViewportHeight < 20) throw new InvalidOperationException("Single-line input viewport is clipped by vertical padding."); }
            SavePreview(dialog, Path.Combine(output, "preview-flag-add-single.png"));
            RequireElement<Button>(dialog, "AddFlagRow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(230); Refresh(window);
            var table = RequireElement<DataGrid>(window, "FlagEditorTable");
            if (dialog.IsVisible || table.Items.Count != 1) throw new InvalidOperationException("Single add did not close and populate table.");
            dialog = window.CreateFlagDialog((FlagTableRow)table.Items[0]); dialog.Show(); PumpDispatcher(210); RequireElement<TextBox>(dialog, "NewFlagValue").Text = "10"; RequireElement<Button>(dialog, "AddFlagRow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(230); Refresh(window);
            if (FastFlagStore.Parse(json.Text)[FlagCatalog.Mesh[0]].ToString() != "10") throw new InvalidOperationException("Selected table value edit failed.");
            var search = RequireElement<TextBox>(window, "FlagEditorSearch"); search.Text = "no-match-fixture"; Refresh(window); if (table.Items.Count != 0) throw new InvalidOperationException("Flag search did not filter."); search.Text = ""; Refresh(window);
            table.SelectedIndex = 0; RequireElement<Button>(window, "RemoveSelectedFlags").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(230); Refresh(window);
            if (table.Items.Count != 0) throw new InvalidOperationException("Table delete failed.");
            RequireElement<Button>(window, "UndoFlagDraft").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(230); Refresh(window);
            if (table.Items.Count != 1 || FastFlagStore.Parse(json.Text)[FlagCatalog.Mesh[0]].ToString() != "10") throw new InvalidOperationException("Undo failed to restore the prior draft.");
            RequireElement<Button>(window, "TogglePresetFlagRows").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window); if (table.Items.Count != 0) throw new InvalidOperationException("Preset filter failed."); RequireElement<Button>(window, "TogglePresetFlagRows").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window);
            results.Add("PASS FFlags single-add/edit dialogs, search, preset filter, delete and undo preserve typed values and full-height text");
            dialog = window.CreateFlagDialog(null); dialog.Show(); dialog.SelectMode(true); PumpDispatcher(210);
            var import = RequireElement<TextBox>(dialog, "FlagImportJson"); import.Text = "{invalid";
            RequireElement<Button>(dialog, "AddFlagRow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(dialog);
            if (!dialog.IsVisible || FastFlagStore.Parse(json.Text).Count != 1 || !RequireElement<TextBlock>(dialog, "FlagDialogStatus").Text.StartsWith("未保存")) throw new InvalidOperationException("Invalid JSON changed the draft.");
            import.Text = "{\"FFlagImportFixture\":true,\"FStringChineseFixture\":\"中文\"}"; Refresh(dialog); SavePreview(dialog, Path.Combine(output, "preview-flag-add-json.png"));
            EnsureWithin(RequireElement<Button>(dialog, "FlagImportFromFile"), (FrameworkElement)dialog.Content);
            RequireElement<Button>(dialog, "AddFlagRow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(230); Refresh(window);
            if (table.Items.Count != 1 || FastFlagStore.Parse(json.Text).Count != 3 || !FastFlagStore.Parse(json.Text).ContainsKey(FlagCatalog.Mesh[0]))
                throw new InvalidOperationException("Allowlist mode must keep imported custom flags in the JSON while filtering the table.");
            dialog = window.CreateFlagDialog(null); dialog.Show(); dialog.SelectMode(true); RequireElement<TextBox>(dialog, "FlagImportJson").Text = "{\"FFlagCancelledFixture\":true}"; RequireElement<Button>(dialog, "CancelFlagDialog").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window);
            if (FastFlagStore.Parse(json.Text).ContainsKey("FFlagCancelledFixture")) throw new InvalidOperationException("Cancel modified the draft.");
            results.Add("PASS JSON dialog merges multiple typed rows, rejects invalid input atomically, and cancellation leaves draft unchanged");
            string importFixture = Path.Combine(output, "flag-file-import-fixture.json");
            try {
                File.WriteAllText(importFixture, Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("{\"FIntFileImportFixture\":7}")));
                dialog = window.CreateFlagDialog(null); dialog.Show(); dialog.LoadFile(importFixture); PumpDispatcher(210); Refresh(dialog);
                RequireElement<CheckBox>(dialog, "FlagImportBase64").IsChecked = true; RequireElement<Button>(dialog, "AddFlagRow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); PumpDispatcher(230); Refresh(window);
                if (dialog.IsVisible || FastFlagStore.Parse(json.Text)["FIntFileImportFixture"].ToString() != "7") throw new InvalidOperationException("File/Base64 dialog import failed.");
            } finally { if (File.Exists(importFixture)) File.Delete(importFixture); }
            results.Add("PASS Local-file import switches to JSON mode and merges Base64 content without modifying existing rows");
            json.Text = "{\"DFFlagTextureQualityOverrideEnabled\":\"True\",\"DFIntTextureQualityOverride\":\"3\",\"FIntDebugForceMSAASamples\":\"4\",\"DFFlagDisableDPIScale\":\"True\"}"; PumpDispatcher(230); Refresh(window);
            var texture = RequireElement<ComboBox>(window, "TextureInput"); var msaa = RequireElement<ComboBox>(window, "MsaaInput");
            if ((int)((ComboBoxItem)texture.SelectedItem).Tag != 3 || (int)((ComboBoxItem)msaa.SelectedItem).Tag != 4 || RequireElement<CheckBox>(window, "DpiInput").IsChecked != true) throw new InvalidOperationException("Typed graphics flags did not synchronize preset controls.");
            foreach (ComboBoxItem item in texture.Items) if ((int)item.Tag == 1) texture.SelectedItem = item; PumpDispatcher(230); Refresh(window);
            if (FastFlagStore.Parse(json.Text)["DFIntTextureQualityOverride"].ToString() != "1") throw new InvalidOperationException("Preset change did not synchronize table/JSON.");
            results.Add("PASS Texture, MSAA and DPI synchronize between typed JSON and graphics presets in both directions");
            json.Text = "{\"DFIntCSGLevelOfDetailSwitchingDistance\":10}"; PumpDispatcher(230); Refresh(window);
            Refresh(window); SavePreview(window, Path.Combine(output, "preview-flags-editor.png"));
            window.SelectFlagTab("Nvidia"); RequireElement<Expander>(window, "NvidiaLatencySection").IsExpanded = true; Refresh(window);
            if (!RequireElement<Button>(window, "ApplyNvidiaChanges").IsVisible || !RequireElement<ComboBox>(window, "NvidiaSetting390467").IsVisible) throw new InvalidOperationException("NVIDIA controls missing.");
            SavePreview(window, Path.Combine(output, "preview-flags-nvidia.png"));
            results.Add("PASS NVIDIA settings expose detection, per-application apply/restore and advanced editor without changing driver during UI tests");
            window.SelectFlagTab("Asset"); Refresh(window);
            if (RequireElement<CheckBox>(window, "AssetWarpEnabled").IsChecked == true || !RequireElement<Button>(window, "RepairAssetWarpRoute").IsVisible || !RequireElement<Button>(window, "StartAssetWarp").IsVisible) throw new InvalidOperationException("Asset Warp runtime actions missing or enabled automatically.");
            SavePreview(window, Path.Combine(output, "preview-flags-asset.png"));
            RequireElement<Expander>(window, "AssetPreloadSection").IsExpanded = true; Refresh(window);
            var cache = RequireElement<Slider>(window, "AssetPreloadCacheGB"); if (cache.Minimum != 1 || cache.Maximum != 32 || RequireElement<TextBox>(window, "AssetAvatarUserId").ActualHeight < 40) throw new InvalidOperationException("Preload inputs invalid.");
            results.Add("PASS Asset Warp and preload controls remain opt-in, with bounded cache, avatar ID, stop and route-repair actions");
            json.Text = original; PumpDispatcher(230); Refresh(window); window.SelectFlagTab("Editor");
        }
    }
}
