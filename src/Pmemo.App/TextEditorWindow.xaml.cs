using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using Pmemo.App.Models;

namespace Pmemo.App;

public partial class TextEditorWindow : Window
{
    public sealed record TextEditStep(string BeforeXaml, string BeforeText, string AfterXaml, string AfterText);

    private readonly UndoManager _history;
    private readonly BlockModel _block;
    private bool _restoring;
    private readonly int _initialHistoryCount;
    private string _lastXaml = "";
    private string _lastText = "";
    private sealed record FontItem(string Name, FontFamily Family);

    private static readonly double[] Sizes =
        [8, 9, 10, 10.5, 11, 12, 14, 16, 18, 20, 22, 24, 26, 28, 36, 48, 72];

    private static readonly (string Name, Brush? Brush)[] TextColors =
    [
        ("自動", Brushes.Black), ("濃い灰", Brushes.DimGray), ("赤", Brushes.Red),
        ("青", Brushes.Blue), ("緑", Brushes.Green), ("紫", Brushes.Purple),
        ("オレンジ", Brushes.Orange), ("白", Brushes.White)
    ];

    private readonly List<FontItem> _fonts;
    private Brush? _textColor = Brushes.Black;
    private readonly int _initialCaretOffset;

    public int CaretOffset { get; private set; }

    internal TextEditorWindow(FlowDocument document, BlockModel block, UndoManager history, int caretOffset = int.MaxValue)
    {
        InitializeComponent();
        _block = block;
        _history = history;
        _initialHistoryCount = history.UndoCount;
        _initialCaretOffset = caretOffset;

        // 日本語Windowsでの表示名（ＭＳ 明朝、游ゴシックなど）で並べる
        var japanese = XmlLanguage.GetLanguage("ja-jp");
        _fonts = Fonts.SystemFontFamilies
            .Select(f => new FontItem(f.FamilyNames.TryGetValue(japanese, out var name) ? name : f.Source, f))
            .OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        FontPicker.ItemsSource = _fonts;
        SizePicker.ItemsSource = Sizes.Select(s => s.ToString("0.##")).ToList();
        Editor.Document = document;
        _lastXaml = RichTextXaml;
        _lastText = PlainText;

        HookCombo(FontPicker, ApplyFont);
        FontDropButton.Click += (_, _) => FontPicker.IsDropDownOpen = true;
        SizeDropButton.Click += (_, _) => SizePicker.IsDropDownOpen = true;
        HookCombo(SizePicker, ApplyTypedSize);
        GrowButton.Click += (_, _) => StepSize(true);
        ShrinkButton.Click += (_, _) => StepSize(false);

        BoldButton.Click += (_, _) => Execute(EditingCommands.ToggleBold);
        ItalicButton.Click += (_, _) => Execute(EditingCommands.ToggleItalic);
        UnderlineButton.Click += (_, _) => Execute(EditingCommands.ToggleUnderline);


        ColorButton.Click += (_, _) => Apply(TextElement.ForegroundProperty, _textColor);
        ColorMenuButton.Click += (_, _) =>
        {
            // ContextMenuにフォーカスが移る前の選択範囲を保持する
            var selectionStart = Editor.Selection.Start;
            var selectionEnd = Editor.Selection.End;
            var caret = Editor.CaretPosition;
            ShowColorMenu(ColorMenuButton, TextColors, brush =>
            {
                _textColor = brush;
                ColorBar.Fill = brush ?? Brushes.Black;

                Editor.Focus();
                Editor.Selection.Select(selectionStart, selectionEnd);
                if (selectionStart.CompareTo(selectionEnd) == 0)
                {
                    // 選択範囲がない場合は、以後入力する文字の色を変更する
                    Editor.CaretPosition = caret;
                    Editor.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, brush ?? Brushes.Black);
                }
                else
                {
                    new TextRange(selectionStart, selectionEnd)
                        .ApplyPropertyValue(TextElement.ForegroundProperty, brush ?? Brushes.Black);
                }
                CaptureEditStep();
                SyncToolbar();
            });
        };
        // カーソル位置の書式をツールバーに反映する
        Editor.PreviewKeyDown += (_, e) =>
        {
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Z)
            {
                if (_history.Undo()) SyncAfterHistory();
                e.Handled = true;
            }
            else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Y)
            {
                if (_history.Redo()) SyncAfterHistory();
                e.Handled = true;
            }
        };
        Editor.SelectionChanged += (_, _) => { SyncToolbar(); UpdateCaretOffset(); };
        Editor.TextChanged += (_, _) => { CaptureEditStep(); SyncToolbar(); UpdateCaretOffset(); };
        UndoTextButton.Click += (_, _) => { if (_history.Undo()) SyncAfterHistory(); };
        RedoTextButton.Click += (_, _) => { if (_history.Redo()) SyncAfterHistory(); };
        OkButton.Click += (_, _) => DialogResult = true;
        Loaded += (_, _) =>
        {
            var position = _initialCaretOffset == int.MaxValue
                ? Editor.Document.ContentEnd
                : Editor.Document.ContentStart.GetPositionAtOffset(Math.Max(0, _initialCaretOffset), LogicalDirection.Forward)
                    ?? Editor.Document.ContentEnd;
            Editor.CaretPosition = position;
            Editor.Focus();
            Editor.ScrollToVerticalOffset(Editor.VerticalOffset);
            SyncToolbar();
            UpdateCaretOffset();
        };
    }

    private void CaptureEditStep()
    {
        if (_restoring) return;
        var currentXaml = RichTextXaml;
        var currentText = PlainText;
        if (currentXaml == _lastXaml && currentText == _lastText) return;
        var beforeXaml = _lastXaml;
        var beforeText = _lastText;
        var afterXaml = currentXaml;
        var afterText = currentText;
        _history.Record(new DelegateCommand("テキスト編集",
            () => { _block.RichTextXaml = beforeXaml; _block.Text = beforeText; },
            () => { _block.RichTextXaml = afterXaml; _block.Text = afterText; },
            (beforeXaml.Length + afterXaml.Length) * sizeof(char)));
        _block.RichTextXaml = afterXaml;
        _block.Text = afterText;
        _lastXaml = currentXaml;
        _lastText = currentText;
    }

    private void LoadBlockTextIntoEditor()
    {
        _restoring = true;
        try
        {
            using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(_block.RichTextXaml));
            new TextRange(Editor.Document.ContentStart, Editor.Document.ContentEnd).Load(stream, DataFormats.Xaml);
            _lastXaml = RichTextXaml;
            _lastText = PlainText;
            UpdateCaretOffset();
            SyncToolbar();
        }
        finally { _restoring = false; }
    }

    protected override void OnClosed(EventArgs e)
    {
        if (DialogResult != true)
        {
            while (_history.UndoCount > _initialHistoryCount && _history.Undo()) { }
        }
        base.OnClosed(e);
    }

    private void SyncAfterHistory() => LoadBlockTextIntoEditor();

    private void UpdateCaretOffset()
    {
        CaretOffset = new TextRange(Editor.Document.ContentStart, Editor.CaretPosition).Text.Length;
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
        CaptureEditStep();
        SyncToolbar();
    }

    private void Execute(RoutedUICommand command)
    {
        Editor.Focus();
        command.Execute(null, Editor);
        CaptureEditStep();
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

    private void SyncToolbar()
    {
        var selection = Editor.Selection;
        if (selection.GetPropertyValue(TextElement.ForegroundProperty) is Brush selectedBrush)
        {
            _textColor = selectedBrush;
            ColorBar.Fill = selectedBrush;
        }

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
