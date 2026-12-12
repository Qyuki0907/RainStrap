using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RainStrap
{
    internal sealed partial class RainStrapWindow
    {
        private Border headerModeSurface;
        private Grid headerModeContent;

        private FrameworkElement BuildHeaderMode()
        {
            var language = BuildLanguageChoice();
            language.Margin = new Thickness(0); language.Background = Brushes.Transparent;
            language.BorderThickness = new Thickness(0);
            language.SetResourceReference(Control.ForegroundProperty, "PanelButtonInk");
            backButton.Width = 102; backButton.Height = 32; backButton.MinHeight = 32;
            backButton.Margin = new Thickness(0); backButton.Padding = new Thickness(10, 0, 10, 0);
            backButton.VerticalAlignment = VerticalAlignment.Center;
            backButton.FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            backButton.FontSize = 12; backButton.FontWeight = FontWeights.Normal;
            backButton.Background = Brushes.Transparent; backButton.BorderThickness = new Thickness(0);
            backButton.Visibility = Visibility.Collapsed;
            headerModeContent = new Grid { Name = "HeaderModeContent" };
            headerModeContent.Children.Add(language); headerModeContent.Children.Add(backButton);
            headerModeSurface = new Border {
                Name = "HeaderModeSurface", Child = headerModeContent,
                Width = 102, Height = 32, CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 5, 0)
            };
            headerModeSurface.SetResourceReference(Border.BackgroundProperty, "PanelButton");
            headerModeSurface.SetResourceReference(Border.BorderBrushProperty, "PanelLine");
            return headerModeSurface;
        }

        private void PrepareHeaderMode(bool expanded)
        {
            languageChoice.IsDropDownOpen = false;
            headerModeSurface.Visibility = Visibility.Visible; headerModeContent.IsHitTestVisible = false;
            languageChoice.Visibility = Visibility.Visible; backButton.Visibility = Visibility.Visible;
            UpdateHeaderModeTransition(expanded, 0);
        }

        private void UpdateHeaderModeTransition(bool expanded, double progress)
        {
            double outgoing = 1 - HeaderEase(progress / .55);
            double incoming = HeaderEase((progress - .35) / .65);
            languageChoice.Opacity = expanded ? outgoing : incoming;
            backButton.Opacity = expanded ? incoming : outgoing;
        }

        private static double HeaderEase(double value)
        {
            value = Math.Max(0, Math.Min(1, value)); return value * value * (3 - 2 * value);
        }

        private void SettleHeaderMode(bool expanded)
        {
            languageChoice.Opacity = 1; backButton.Opacity = 1;
            languageChoice.Visibility = expanded ? Visibility.Collapsed : Visibility.Visible;
            backButton.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            headerModeContent.IsHitTestVisible = true; UpdateHeaderModeVisibility();
        }

        private void UpdateHeaderModeVisibility()
        {
            if (headerModeSurface == null) return;
            headerModeSurface.Visibility = transitioning || compactPanel.Visibility == Visibility.Visible ||
                settingsPanel.Visibility == Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
