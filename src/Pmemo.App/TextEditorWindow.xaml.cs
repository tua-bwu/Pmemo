using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Pmemo.App;

public partial class TextEditorWindow : Window
{
    private sealed record FontItem(string Name, FontFamily Family)
    {
        public override string ToString() => Name;
    }

    private static readonly double[] Sizes =
        [8, 9, 10, 10.5, 11, 12, 14, 16, 18, 20, 22, 24, 26, 28, 36, 48, 72];

    private static readonly (string Name, Brush? Brush)[] TextColors =
    [
        ("自動", Brushes.Black), ("濃い灰", Brushes.DimGray), ("赤", Brushes.Red),
        ("青", Brushes.Blue), ("緑", Brushes.Green), ("紫", Brushes.Purple),
        ("オレンジ", Brushes.Orange), ("白", Brushes.White)
    ];

    private static readonly (string Name, Brush? Brush)[] HighlightColors =
    [
        ("なし", null), ("黄", Brushes.Yellow), ("明るい緑", Brushes.Lime),
        ("水色", Brushes.Aqua), ("ピンク", Brushes.Fuchsia), ("灰", Brushes.Silver)
    ];

    private readonly List<FontItem> _fonts;
    private Brush? _textColor = Brushes.Red;
    private Brush? _highlightColor = Brushes.Yellow;

    public TextEditorWindow(FlowDocument document)
    {
        InitializeComponent();

        // 日本語Windowsでの表示名（ＭＳ 明朝、游ゴシックなど）で並べる
        var japanese = XmlLanguage.GetLanguage("ja-jp");
        _fonts = Fonts.SystemFontFamilies
            .Select(f => new FontItem(f.FamilyNames.TryGetValue(japanese, out var name) ? name : f.Source, f))
            .OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        FontPicker.ItemsSource = _fonts;
        SizePicker.ItemsSource = Sizes.Select(s => s.ToString("0.##")).ToList();
        Editor.Document = document;

        HookCombo(FontPicker, ApplyFont);
        HookCombo(SizePicker, ApplyTypedSize);
        GrowButton.Click += (_, _) => StepSize(true);
        ShrinkButton.Click += (_, _) => StepSize(false);

        BoldButton.Click += (_, _) => Execute(EditingCommands.ToggleBold);
        ItalicButton.Click += (_, _) => Execute(EditingCommands.ToggleItalic);
        UnderlineButton.Click += (_, _) => Execute(EditingCommands.ToggleUnderline);
        StrikeButton.Click += (_, _) => ToggleStrikethrough();
        SubscriptButton.Click += (_, _) => ToggleBaseline(BaselineAlignment.Subscript);
        SuperscriptButton.Click += (_, _) => ToggleBaseline(BaselineAlignment.Superscript);
        LeftButton.Click += (_, _) => Execute(EditingCommands.AlignLeft);
        CenterButton.Click += (_, _) => Execute(EditingCommands.AlignCenter);
        RightButton.Click += (_, _) => Execute(EditingCommands.AlignRight);

        ColorButton.Click += (_, _) => Apply(TextElement.ForegroundProperty, _textColor);
        HighlightButton.Click += (_, _) => Apply(TextElement.BackgroundProperty, _highlightColor);
        ColorMenuButton.Click += (_, _) => ShowColorMenu(ColorMenuButton, TextColors, brush =>
        {
            _textColor = brush;
            ColorBar.Fill = brush;
            Apply(TextElement.ForegroundProperty, brush);
        });
        HighlightMenuButton.Click += (_, _) => ShowColorMenu(HighlightMenuButton, HighlightColors, brush =>
        {
            _highlightColor = brush;
            HighlightBar.Fill = brush ?? Brushes.Transparent;
            Apply(TextElement.BackgroundProperty, brush);
        });

        // カーソル位置の書式をツールバーに反映する
        Editor.SelectionChanged += (_, _) => SyncToolbar();
        Editor.TextChanged += (_, _) => SyncToolbar();
        OkButton.Click += (_, _) => DialogResult = true;
        Loaded += (_, _) =>
        {
            Editor.Focus();
            Editor.CaretPosition = Editor.Document.ContentEnd;
            Editor.ScrollToEnd();
            SyncToolbar();
        };
    }

    public string RichTextXaml
    {
        get
        {
            using var stream = new MemoryStream();
            new TextRange(Editor.Document.ContentStart, Editor.Document.ContentEnd).Save(stream, DataFormats.Xaml);
            return System.Text.Encoding.UTF8.GetString(stream.ToArray());
        }
    }

    public string PlainText =>
        new TextRange(Editor.Document.ContentStart, Editor.Document.ContentEnd).Text.TrimEnd('\r', '\n');

    // 一覧から選んだとき、または Enter で確定する
    private void HookCombo(ComboBox combo, Action apply)
    {
        combo.DropDownClosed += (_, _) => apply();
        combo.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || combo.IsDropDownOpen) return;
            apply();
            e.Handled = true; // OKボタンが反応しないようにする
        };
    }

    private void Apply(DependencyProperty property, object? value)
    {
        Editor.Focus();
        Editor.Selection.ApplyPropertyValue(property, value);
        SyncToolbar();
    }

    private void Execute(RoutedUICommand command)
    {
        Editor.Focus();
        command.Execute(null, Editor);
        SyncToolbar();
    }

    private void ApplyFont()
    {
        var typed = FontPicker.Text.Trim();
        var font = _fonts.FirstOrDefault(f => string.Equals(f.Name, typed, StringComparison.CurrentCultureIgnoreCase));
        if (font is not null) Apply(TextElement.FontFamilyProperty, font.Family);
    }

    private void ApplyTypedSize()
    {
        if (double.TryParse(SizePicker.Text, out var points) && double.IsFinite(points))
            ApplySize(points);
    }

    private void ApplySize(double points) =>
        Apply(TextElement.FontSizeProperty, Math.Clamp(points, 1, 200) * 96.0 / 72.0);

    private void StepSize(bool larger)
    {
        var current = Editor.Selection.GetPropertyValue(TextElement.FontSizeProperty) is double dip
            ? dip * 72.0 / 96.0 : 10.5;
        var next = larger
            ? Sizes.FirstOrDefault(s => s > current + 0.01, current)
            : Sizes.LastOrDefault(s => s < current - 0.01, current);
        ApplySize(next);
    }

    private bool HasStrikethrough() =>
        Editor.Selection.GetPropertyValue(Inline.TextDecorationsProperty) is TextDecorationCollection decorations
        && decorations.Any(d => d.Location == TextDecorationLocation.Strikethrough);

    private void ToggleStrikethrough()
    {
        var current = Editor.Selection.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection;
        var next = new TextDecorationCollection(
            (current ?? new TextDecorationCollection()).Where(d => d.Location != TextDecorationLocation.Strikethrough));
        if (!HasStrikethrough()) next.Add(TextDecorations.Strikethrough[0]);
        Apply(Inline.TextDecorationsProperty, next);
    }

    private void ToggleBaseline(BaselineAlignment alignment)
    {
        var isOn = Equals(Editor.Selection.GetPropertyValue(Inline.BaselineAlignmentProperty), alignment);
        Apply(Inline.BaselineAlignmentProperty, isOn ? BaselineAlignment.Baseline : alignment);
    }

    private void SyncToolbar()
    {
        var selection = Editor.Selection;

        var family = selection.GetPropertyValue(TextElement.FontFamilyProperty) as FontFamily;
        var item = family is null ? null : _fonts.FirstOrDefault(f =>
            f.Family.FamilyNames.Values.Contains(family.Source, StringComparer.OrdinalIgnoreCase)
            || string.Equals(f.Family.Source, family.Source, StringComparison.OrdinalIgnoreCase));
        FontPicker.SelectedItem = item;
        FontPicker.Text = item?.Name ?? family?.Source ?? "";

        SizePicker.Text = selection.GetPropertyValue(TextElement.FontSizeProperty) is double dip
            ? (dip * 72.0 / 96.0).ToString("0.##") : "";

        BoldButton.IsChecked = Equals(selection.GetPropertyValue(TextElement.FontWeightProperty), FontWeights.Bold);
        ItalicButton.IsChecked = Equals(selection.GetPropertyValue(TextElement.FontStyleProperty), FontStyles.Italic);
        UnderlineButton.IsChecked =
            selection.GetPropertyValue(Inline.TextDecorationsProperty) is TextDecorationCollection decorations
            && decorations.Any(d => d.Location == TextDecorationLocation.Underline);
        StrikeButton.IsChecked = HasStrikethrough();

        var baseline = selection.GetPropertyValue(Inline.BaselineAlignmentProperty);
        SubscriptButton.IsChecked = Equals(baseline, BaselineAlignment.Subscript);
        SuperscriptButton.IsChecked = Equals(baseline, BaselineAlignment.Superscript);

        var align = selection.GetPropertyValue(Block.TextAlignmentProperty);
        LeftButton.IsChecked = Equals(align, TextAlignment.Left);
        CenterButton.IsChecked = Equals(align, TextAlignment.Center);
        RightButton.IsChecked = Equals(align, TextAlignment.Right);
    }

    private static void ShowColorMenu(Button owner, (string Name, Brush? Brush)[] colors, Action<Brush?> pick)
    {
        var menu = new ContextMenu
        {
            PlacementTarget = owner,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom
        };
        foreach (var (name, brush) in colors)
        {
            var entry = new MenuItem
            {
                Header = name,
                Icon = new Rectangle
                {
                    Width = 14, Height = 14, Fill = brush ?? Brushes.Transparent,
                    Stroke = Brushes.Gray, StrokeThickness = 1
                }
            };
            entry.Click += (_, _) => pick(brush);
            menu.Items.Add(entry);
        }
        menu.IsOpen = true;
    }
}
