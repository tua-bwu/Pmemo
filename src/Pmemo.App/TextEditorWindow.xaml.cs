// 役割: 文章オブジェクトの編集ダイアログ（書式ツールバー付きのリッチテキスト編集）。
// 編集履歴はオブジェクトごとの UndoManager に記録し、キャンセル時は開いた時点まで巻き戻す。
// フォント一覧は FontCatalog、保存形式との変換は RichTextCodec が担当する。
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Pmemo.Core;
using Pmemo.Core.History;
using Pmemo.Core.Models;

namespace Pmemo.App;

public partial class TextEditorWindow : Window
{
    private static readonly double[] Sizes =
        [8, 9, 10, 10.5, 11, 12, 14, 16, 18, 20, 22, 24, 26, 28, 36, 48, 72];

    private static readonly (string Name, Brush Brush)[] TextColors =
    [
        ("自動", Brushes.Black), ("濃い灰", Brushes.DimGray), ("赤", Brushes.Red),
        ("青", Brushes.Blue), ("緑", Brushes.Green), ("紫", Brushes.Purple),
        ("オレンジ", Brushes.Orange), ("白", Brushes.White)
    ];

    private readonly IReadOnlyList<FontItem> _fonts = FontCatalog.All;
    private readonly UndoManager _history;
    private readonly BlockModel _block;
    private readonly int _initialHistoryCount;
    private readonly int _initialCaretOffset;
    private Brush _textColor = Brushes.Black;
    private bool _restoring;
    private string _lastXaml;
    private string _lastText;

    public int CaretOffset { get; private set; }

    public string RichTextXaml => RichTextCodec.ToXaml(Editor.Document);

    public string PlainText => RichTextCodec.ToPlainText(Editor.Document);

    internal TextEditorWindow(FlowDocument document, BlockModel block, UndoManager history, int caretOffset = int.MaxValue)
    {
        InitializeComponent();
        _block = block;
        _history = history;
        _initialHistoryCount = history.UndoCount;
        _initialCaretOffset = caretOffset;

        FontPicker.ItemsSource = _fonts;
        SizePicker.ItemsSource = Sizes.Select(s => s.ToString("0.##")).ToList();
        Editor.Document = document;
        _lastXaml = RichTextXaml;
        _lastText = PlainText;

        WireFontControls();
        WireStyleButtons();
        WireColorControls();
        WireEditor();
        OkButton.Click += (_, _) => DialogResult = true;
        Loaded += (_, _) => RestoreCaret();
    }

    // ---- ツールバーの配線 ----

    private void WireFontControls()
    {
        HookCombo(FontPicker, ApplyFont);
        HookCombo(SizePicker, ApplyTypedSize);
        GrowButton.Click += (_, _) => StepSize(true);
        ShrinkButton.Click += (_, _) => StepSize(false);
    }

    private void WireStyleButtons()
    {
        BoldButton.Click += (_, _) => Execute(EditingCommands.ToggleBold);
        ItalicButton.Click += (_, _) => Execute(EditingCommands.ToggleItalic);
        UnderlineButton.Click += (_, _) => Execute(EditingCommands.ToggleUnderline);
    }

    private void WireColorControls()
    {
        ColorButton.Click += (_, _) => Apply(TextElement.ForegroundProperty, _textColor);
        ColorMenuButton.Click += (_, _) => ShowColorMenu();
    }

    private void WireEditor()
    {
        Editor.PreviewKeyDown += (_, e) =>
        {
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.Z or Key.Y)
            {
                StepHistory(undo: e.Key == Key.Z);
                e.Handled = true;
            }
        };
        // カーソル位置の書式をツールバーに反映し、編集内容を履歴に記録する
        Editor.SelectionChanged += (_, _) => { SyncToolbar(); UpdateCaretOffset(); };
        Editor.TextChanged += (_, _) => { CaptureEditStep(); SyncToolbar(); UpdateCaretOffset(); };
        UndoTextButton.Click += (_, _) => StepHistory(undo: true);
        RedoTextButton.Click += (_, _) => StepHistory(undo: false);
    }

    private void RestoreCaret()
    {
        var position = _initialCaretOffset == int.MaxValue
            ? Editor.Document.ContentEnd
            : Editor.Document.ContentStart.GetPositionAtOffset(Math.Max(0, _initialCaretOffset), LogicalDirection.Forward)
                ?? Editor.Document.ContentEnd;
        Editor.CaretPosition = position;
        Editor.Focus();
        SyncToolbar();
        UpdateCaretOffset();
    }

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

    // ---- 編集履歴 ----

    private void CaptureEditStep()
    {
        if (_restoring) return;
        var afterXaml = RichTextXaml;
        var afterText = PlainText;
        if (afterXaml == _lastXaml && afterText == _lastText) return;
        var beforeXaml = _lastXaml;
        var beforeText = _lastText;
        _history.Record(new DelegateCommand("テキスト編集",
            () => SetBlockText(beforeXaml, beforeText),
            () => SetBlockText(afterXaml, afterText),
            (beforeXaml.Length + afterXaml.Length) * sizeof(char)));
        SetBlockText(afterXaml, afterText);
        _lastXaml = afterXaml;
        _lastText = afterText;
    }

    private void SetBlockText(string xaml, string text)
    {
        _block.RichTextXaml = xaml;
        _block.Text = text;
    }

    private void StepHistory(bool undo)
    {
        if (undo ? _history.Undo() : _history.Redo()) LoadBlockTextIntoEditor();
    }

    private void LoadBlockTextIntoEditor()
    {
        _restoring = true;
        try
        {
            RichTextCodec.LoadXaml(Editor.Document, _block.RichTextXaml);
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

    private void UpdateCaretOffset()
    {
        CaretOffset = new TextRange(Editor.Document.ContentStart, Editor.CaretPosition).Text.Length;
    }

    // ---- 書式の適用 ----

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
        Apply(TextElement.FontSizeProperty, Units.PointsToDip(Math.Clamp(points, 1, 200)));

    private void StepSize(bool larger)
    {
        var current = Editor.Selection.GetPropertyValue(TextElement.FontSizeProperty) is double dip
            ? Units.DipToPoints(dip) : Units.DefaultFontPoints;
        var next = larger
            ? Sizes.FirstOrDefault(s => s > current + 0.01, current)
            : Sizes.LastOrDefault(s => s < current - 0.01, current);
        ApplySize(next);
    }

    private void ShowColorMenu()
    {
        // ContextMenuにフォーカスが移る前の選択範囲を保持する
        var selectionStart = Editor.Selection.Start;
        var selectionEnd = Editor.Selection.End;
        var caret = Editor.CaretPosition;
        var menu = new ContextMenu
        {
            PlacementTarget = ColorMenuButton,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom
        };
        foreach (var (name, brush) in TextColors)
        {
            var entry = new MenuItem
            {
                Header = name,
                Icon = new Rectangle { Width = 14, Height = 14, Fill = brush, Stroke = Brushes.Gray, StrokeThickness = 1 }
            };
            entry.Click += (_, _) => ApplyTextColor(brush, selectionStart, selectionEnd, caret);
            menu.Items.Add(entry);
        }
        menu.IsOpen = true;
    }

    private void ApplyTextColor(Brush brush, TextPointer selectionStart, TextPointer selectionEnd, TextPointer caret)
    {
        _textColor = brush;
        ColorBar.Fill = brush;

        Editor.Focus();
        Editor.Selection.Select(selectionStart, selectionEnd);
        if (selectionStart.CompareTo(selectionEnd) == 0)
        {
            // 選択範囲がない場合は、以後入力する文字の色を変更する
            Editor.CaretPosition = caret;
            Editor.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, brush);
        }
        else
        {
            new TextRange(selectionStart, selectionEnd).ApplyPropertyValue(TextElement.ForegroundProperty, brush);
        }
        CaptureEditStep();
        SyncToolbar();
    }

    // カーソル位置・選択範囲の書式を、ツールバーの表示に反映する
    private void SyncToolbar()
    {
        var selection = Editor.Selection;
        if (selection.GetPropertyValue(TextElement.ForegroundProperty) is Brush selectedBrush)
        {
            _textColor = selectedBrush;
            ColorBar.Fill = selectedBrush;
        }

        var family = selection.GetPropertyValue(TextElement.FontFamilyProperty) as FontFamily;
        var item = FontCatalog.Find(_fonts, family);
        FontPicker.SelectedItem = item;
        FontPicker.Text = item?.Name ?? family?.Source ?? "";

        SizePicker.Text = selection.GetPropertyValue(TextElement.FontSizeProperty) is double dip
            ? Units.DipToPoints(dip).ToString("0.##") : "";

        BoldButton.IsChecked = Equals(selection.GetPropertyValue(TextElement.FontWeightProperty), FontWeights.Bold);
        ItalicButton.IsChecked = Equals(selection.GetPropertyValue(TextElement.FontStyleProperty), FontStyles.Italic);
        UnderlineButton.IsChecked =
            selection.GetPropertyValue(Inline.TextDecorationsProperty) is TextDecorationCollection decorations
            && decorations.Any(d => d.Location == TextDecorationLocation.Underline);
    }
}
