using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shell;

namespace RainStrap
{
    internal static partial class UiSmoke
    {
        private static void CheckModsUi(RainStrapWindow window, string output, List<string> results)
        {
            window.SelectSettingsPage("mods"); Refresh(window);
            if (!RequireElement<FrameworkElement>(window, "ModsSettingsPage").IsVisible ||
                !RequireElement<ComboBox>(window, "ModTarget").IsVisible ||
                !RequireElement<Button>(window, "ImportCursor").IsVisible ||
                !RequireElement<Button>(window, "ImportShiftLock").IsVisible ||
                !RequireElement<Button>(window, "ImportDeathSound").IsVisible ||
                !RequireElement<Button>(window, "ImportGameFont").IsVisible ||
                !RequireElement<Button>(window, "UseGameFont").IsVisible)
                throw new InvalidOperationException("Player/Studio and custom resource mod controls are missing.");
            var scroll = RequireElement<ScrollViewer>(window, "SettingsScroll");
            var cursorPicker = RequireElement<ComboBox>(window, "ModCursorStyle");
            var cursorApply = RequireElement<Button>(window, "UseCursorStyle");
            var group = RequireElement<Button>(window, "ImportCursorGroup");
            var fontPicker = RequireElement<ComboBox>(window, "ModGameFontPreset");
            var fontDownload = RequireElement<Button>(window, "DownloadGameFont");
            if (scroll.FocusVisualStyle != null || Math.Abs(cursorPicker.TranslatePoint(new Point(), scroll).Y - cursorApply.TranslatePoint(new Point(), scroll).Y) > 1 ||
                !Object.ReferenceEquals(group.Parent, RequireElement<Button>(window, "ImportShiftLock").Parent) ||
                fontPicker.Items.Count != 5 || ((ComboBoxItem)fontPicker.Items[0]).Content.ToString().IndexOf("Monocraft", StringComparison.Ordinal) < 0 ||
                ((ComboBoxItem)fontPicker.Items[1]).Content.ToString().IndexOf("思源黑体", StringComparison.Ordinal) < 0 ||
                Math.Abs(fontPicker.TranslatePoint(new Point(), scroll).Y - fontDownload.TranslatePoint(new Point(), scroll).Y) > 1)
                throw new InvalidOperationException("Mod controls are misaligned, a game font is missing, or the scroll focus outline remains.");
            SavePreview(window, Path.Combine(output, "preview-mods-custom.png"));
            fontPicker.BringIntoView(); PumpDispatcher(140); Refresh(window);
            SavePreview(window, Path.Combine(output, "preview-mod-game-fonts.png"));
            results.Add("PASS Mod controls align, game font presets are present, and the settings scroll frame has no dotted focus outline");
            RequireElement<RadioButton>(window, "ModsTab1").RaiseEvent(new RoutedEventArgs(RadioButton.ClickEvent)); Refresh(window);
            window.RenderCatalogRecords(new[] {
                new CommunityMod { Name = "Pink Sky", Author = "TheKliko", Category = "Kliko’s Mods", Page = CommunityModCatalog.Kliko, Description = "Pink skybox for Roblox." },
                new CommunityMod { Name = "White Cursor", Author = "Demo", Category = "GUIs", Page = CommunityModCatalog.GameBanana }
            });
            Refresh(window);
            if (!RequireElement<TextBox>(window, "ModCatalogQuery").IsVisible || !RequireElement<StackPanel>(window, "ModCatalogResults").IsVisible)
                throw new InvalidOperationException("Community mods catalog is not visible.");
            SavePreview(window, Path.Combine(output, "preview-mods-catalog.png"));
            RequireElement<RadioButton>(window, "ModsTab2").RaiseEvent(new RoutedEventArgs(RadioButton.ClickEvent)); Refresh(window);
            if (!RequireElement<ListBox>(window, "ModPackageList").IsVisible || !RequireElement<Button>(window, "ImportModZip").IsVisible ||
                RequireElement<FrameworkElement>(window, "CommunityModsPage").IsVisible)
                throw new InvalidOperationException("Local mods failed to switch from the community catalog.");
            SavePreview(window, Path.Combine(output, "preview-mods-local.png"));
            RequireElement<RadioButton>(window, "ModsTab0").RaiseEvent(new RoutedEventArgs(RadioButton.ClickEvent)); Refresh(window);
            results.Add("PASS Resource mods switch among customization, two-source catalog and searchable local library.");
            Arrange(window, RainStrapWindow.ExpandedWidth, RainStrapWindow.ExpandedHeight);
            window.SelectSettingsPage("modoverlay"); Refresh(window);
            if (!RequireElement<FrameworkElement>(window, "ModOverlayPage").IsVisible ||
                !RequireElement<Slider>(window, "OverlaySaturation").IsVisible ||
                !RequireElement<ComboBox>(window, "OverlayMotionBlur").IsVisible ||
                !RequireElement<CheckBox>(window, "OverlayClock").IsVisible ||
                !RequireElement<ComboBox>(window, "OverlayCrosshair").IsVisible)
                throw new InvalidOperationException("Resource mods overlay did not open its own page.");
            SavePreview(window, Path.Combine(output, "preview-mod-overlay.png"));
            var original = PreferencesStore.Load().ModOverlay;
            var saturation = RequireElement<Slider>(window, "OverlaySaturation");
            var generation = RequireElement<CheckBox>(window, "OverlayFrameGen");
            var counter = RequireElement<CheckBox>(window, "OverlayFrameCounter");
            saturation.Value = 123;
            generation.IsChecked = true;
            counter.IsChecked = true;
            PumpDispatcher(550);
            var saved = PreferencesStore.Load().ModOverlay;
            if (saved.Saturation != 123 || !saved.FrameGeneration || !saved.FrameCounter)
                throw new InvalidOperationException("Overlay controls did not persist to preferences.");
            saturation.Value = original.Saturation;
            generation.IsChecked = original.FrameGeneration;
            counter.IsChecked = original.FrameCounter;
            PumpDispatcher(550);
            RequireElement<Button>(window, "BackToResourceMods").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Refresh(window);
            if (!RequireElement<FrameworkElement>(window, "ModsSettingsPage").IsVisible)
                throw new InvalidOperationException("Overlay Back did not return to resource mods.");
            results.Add("PASS Resource mods overlay opens, saves filter settings and returns to resource mods");
        }

    }
}
