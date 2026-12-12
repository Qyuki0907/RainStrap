using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace RainStrap
{
    // Translate display properties only. Their original local/bound values are
    // retained by WPF, so changing language does not rebuild pages or playback.
    internal static class L10n
    {
        private static readonly Dictionary<string, string> English = Load();
        private static readonly Dictionary<char, KeyValuePair<string, string>[]> Fragments = English
            .Where(pair => HasChinese(pair.Key) && pair.Key.Length >= 2)
            .GroupBy(pair => pair.Key[0]).ToDictionary(group => group.Key, group => group.OrderByDescending(pair => pair.Key.Length).ToArray());
        private static readonly List<Tuple<WeakReference, DependencyProperty>> Targets = new List<Tuple<WeakReference, DependencyProperty>>();
        private static readonly ConditionalWeakTable<DependencyObject, HashSet<DependencyProperty>> Tracked = new ConditionalWeakTable<DependencyObject, HashSet<DependencyProperty>>();
        private static bool installed;
        internal static string Current = "zh-CN";
        internal static readonly DependencyProperty PreserveProperty = DependencyProperty.RegisterAttached("Preserve", typeof(bool), typeof(L10n), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits, delegate(DependencyObject target, DependencyPropertyChangedEventArgs args) {
            HashSet<DependencyProperty> properties;
            if (Tracked.TryGetValue(target, out properties)) foreach (var property in properties.ToArray()) target.CoerceValue(property);
        }));
        internal static void SetPreserve(DependencyObject target, bool value) { target.SetValue(PreserveProperty, value); }
        internal static bool GetPreserve(DependencyObject target) { return (bool)target.GetValue(PreserveProperty); }

        internal static void Initialize()
        {
            if (installed) return;
            installed = true;
            try { Current = PreferencesStore.Load().UiLanguage; } catch { Current = "zh-CN"; }
        }

        internal static void Metadata(Type type, DependencyProperty property, object defaultValue)
        { property.OverrideMetadata(type, new FrameworkPropertyMetadata(defaultValue, null, (o, v) => Display(o, property, v))); }

        private static object Display(DependencyObject target, DependencyProperty property, object value)
        {
            if (target is LocalizedComboBoxItem && property == ContentControl.ContentProperty && value != null && !(value is string) && !(value is DependencyObject)) value = value.ToString();
            string text = value as string;
            if (text == null || !HasChinese(text) || GetPreserve(target)) return value;
            var properties = Tracked.GetOrCreateValue(target);
            if (properties.Add(property)) {
                Targets.Add(Tuple.Create(new WeakReference(target), property));
                if (Targets.Count % 512 == 0) Targets.RemoveAll(entry => !entry.Item1.IsAlive);
            }
            return T(text);
        }

        internal static void SetLanguage(string language)
        {
            if (language != "zh-CN" && language != "en-US") throw new ArgumentException("Invalid language.");
            Current = language;
            // No timer and no retained windows. Refresh registered display properties once.
            foreach (var entry in Targets.ToArray()) {
                var target = entry.Item1.Target as DependencyObject;
                if (target != null && !target.Dispatcher.HasShutdownStarted) target.CoerceValue(entry.Item2);
            }
            Targets.RemoveAll(entry => !entry.Item1.IsAlive);
        }

        internal static string OriginalText(TextBlock target)
        { var text = target.ReadLocalValue(TextBlock.TextProperty) as string; return text ?? target.Text; }

        internal static bool HasChinese(string text)
        { return text != null && text.Any(c => c >= '\u4e00' && c <= '\u9fff'); }

        internal static string T(string source)
        {
            if (Current != "en-US" || String.IsNullOrEmpty(source)) return source;
            string exact; if (English.TryGetValue(source, out exact)) return exact;
            if (!HasChinese(source)) return source;
            var result = new StringBuilder();
            for (int index = 0; index < source.Length;) {
                KeyValuePair<string, string>[] candidates; bool matched = false;
                if (Fragments.TryGetValue(source[index], out candidates)) foreach (var candidate in candidates) {
                    if (index + candidate.Key.Length > source.Length || String.CompareOrdinal(source, index, candidate.Key, 0, candidate.Key.Length) != 0) continue;
                    result.Append(candidate.Value); index += candidate.Key.Length; matched = true; break;
                }
                if (!matched) result.Append(source[index++]);
            }
            return result.ToString();
        }

        private static Dictionary<string, string> Load()
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Localization.en.tsv")) {
                if (stream == null) return result;
                using (var reader = new StreamReader(stream, Encoding.UTF8)) {
                    string line;
                    while ((line = reader.ReadLine()) != null) {
                        if (line.Length == 0 || line[0] == '#') continue;
                        int split = line.IndexOf('\t'); if (split < 0) throw new InvalidDataException("Invalid translation resource.");
                        result[Unescape(line.Substring(0, split))] = Unescape(line.Substring(split + 1));
                    }
                }
            }
            return result;
        }
        private static string Unescape(string text) { return text.Replace("\\n", "\n").Replace("\\r", "\r").Replace("\\t", "\t"); }
    }

    internal class LocalizedWindow : Window
    { static LocalizedWindow() { L10n.Metadata(typeof(LocalizedWindow), TitleProperty, ""); } }
    internal class LocalizedTextBlock : TextBlock
    {
        static LocalizedTextBlock() { L10n.Metadata(typeof(LocalizedTextBlock), TextProperty, ""); L10n.Metadata(typeof(LocalizedTextBlock), ToolTipService.ToolTipProperty, null); }
        public LocalizedTextBlock() { SetResourceReference(StyleProperty, typeof(TextBlock)); }
    }
    internal class LocalizedRun : Run
    { static LocalizedRun() { L10n.Metadata(typeof(LocalizedRun), TextProperty, ""); } public LocalizedRun(string value) { L10n.SetPreserve(this, true); Text = value; } public LocalizedRun() { } }
    internal class LocalizedButton : Button
    { static LocalizedButton() { L10n.Metadata(typeof(LocalizedButton), ContentProperty, null); L10n.Metadata(typeof(LocalizedButton), ToolTipService.ToolTipProperty, null); } public LocalizedButton() { SetResourceReference(StyleProperty, typeof(Button)); } }
    internal class LocalizedCheckBox : CheckBox
    { static LocalizedCheckBox() { L10n.Metadata(typeof(LocalizedCheckBox), ContentProperty, null); L10n.Metadata(typeof(LocalizedCheckBox), ToolTipService.ToolTipProperty, null); } public LocalizedCheckBox() { SetResourceReference(StyleProperty, typeof(CheckBox)); } }
    internal class LocalizedRadioButton : RadioButton
    { static LocalizedRadioButton() { L10n.Metadata(typeof(LocalizedRadioButton), ContentProperty, null); L10n.Metadata(typeof(LocalizedRadioButton), ToolTipService.ToolTipProperty, null); } public LocalizedRadioButton() { SetResourceReference(StyleProperty, typeof(RadioButton)); } }
    internal class LocalizedToggleButton : System.Windows.Controls.Primitives.ToggleButton
    { static LocalizedToggleButton() { L10n.Metadata(typeof(LocalizedToggleButton), ContentProperty, null); L10n.Metadata(typeof(LocalizedToggleButton), ToolTipService.ToolTipProperty, null); } }
    internal class LocalizedComboBoxItem : ComboBoxItem
    { static LocalizedComboBoxItem() { L10n.Metadata(typeof(LocalizedComboBoxItem), ContentProperty, null); } public LocalizedComboBoxItem() { SetResourceReference(StyleProperty, typeof(ComboBoxItem)); } }
    internal class LocalizedComboBox : ComboBox
    {
        static LocalizedComboBox() { L10n.Metadata(typeof(LocalizedComboBox), ToolTipService.ToolTipProperty, null); }
        public LocalizedComboBox()
        {
            SetResourceReference(StyleProperty, typeof(ComboBox));
            // SelectionBoxItem uses the original model, rather than the item's
            // coerced Content. A display template translates both views while
            // SelectedItem and the model's ToString remain unchanged.
            var text = new FrameworkElementFactory(typeof(LocalizedTextBlock));
            text.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding());
            text.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            ItemTemplate = new DataTemplate { VisualTree = text };
        }
        protected override DependencyObject GetContainerForItemOverride() { return new LocalizedComboBoxItem(); }
    }
    internal class LocalizedListBoxItem : ListBoxItem
    { static LocalizedListBoxItem() { L10n.Metadata(typeof(LocalizedListBoxItem), ContentProperty, null); L10n.Metadata(typeof(LocalizedListBoxItem), ToolTipService.ToolTipProperty, null); } public LocalizedListBoxItem() { SetResourceReference(StyleProperty, typeof(ListBoxItem)); } }
    internal class LocalizedExpander : Expander
    { static LocalizedExpander() { L10n.Metadata(typeof(LocalizedExpander), HeaderProperty, null); } public LocalizedExpander() { SetResourceReference(StyleProperty, typeof(Expander)); } }
    internal class LocalizedTextBox : TextBox
    { static LocalizedTextBox() { L10n.Metadata(typeof(LocalizedTextBox), ToolTipService.ToolTipProperty, null); } public LocalizedTextBox() { SetResourceReference(StyleProperty, typeof(TextBox)); } }
    internal class LocalizedSlider : Slider
    { static LocalizedSlider() { L10n.Metadata(typeof(LocalizedSlider), ToolTipService.ToolTipProperty, null); } public LocalizedSlider() { SetResourceReference(StyleProperty, typeof(Slider)); } }
    internal class LocalizedDataGridTextColumn : DataGridTextColumn
    {
        static LocalizedDataGridTextColumn() { L10n.Metadata(typeof(LocalizedDataGridTextColumn), HeaderProperty, null); }
        protected override FrameworkElement GenerateElement(DataGridCell cell, object item)
        {
            var binding = Binding as System.Windows.Data.Binding;
            if (binding == null || binding.Path == null || binding.Path.Path != "Tag") return base.GenerateElement(cell, item);
            var text = new LocalizedTextBlock { Margin = new Thickness(2, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center };
            if (ElementStyle != null) text.Style = ElementStyle;
            System.Windows.Data.BindingOperations.SetBinding(text, TextBlock.TextProperty, Binding); return text;
        }
    }

    internal static class AppMessage
    {
        internal static MessageBoxResult Show(string message) { return MessageBox.Show(L10n.T(message)); }
        internal static MessageBoxResult Show(string message, string title) { return MessageBox.Show(L10n.T(message), L10n.T(title)); }
        internal static MessageBoxResult Show(string message, string title, MessageBoxButton buttons) { return MessageBox.Show(L10n.T(message), L10n.T(title), buttons); }
        internal static MessageBoxResult Show(string message, string title, MessageBoxButton buttons, MessageBoxImage icon) { return MessageBox.Show(L10n.T(message), L10n.T(title), buttons, icon); }
        internal static MessageBoxResult Show(Window owner, string message, string title, MessageBoxButton buttons, MessageBoxImage icon) { return MessageBox.Show(owner, L10n.T(message), L10n.T(title), buttons, icon); }
        internal static MessageBoxResult Show(Window owner, string message, string title, MessageBoxButton buttons) { return MessageBox.Show(owner, L10n.T(message), L10n.T(title), buttons); }
    }
}
