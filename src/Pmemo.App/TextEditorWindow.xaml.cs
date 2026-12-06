// 役割: 文章オブジェクトの編集ダイアログ（書式ツールバー付きのリッチテキスト編集）。
// 編集履歴はオブジェクトごとの UndoManager に記録し、キャンセル時は開いた時点まで巻き戻す。
// フォント一覧は FontCatalog、保存形式との変換は RichTextCodec が担当する。
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Pmemo.Core;
using Pmemo.Core.History;
using Pmemo.Core.Models;
using Pmemo.Core.Text;

namespace Pmemo.App;

public partial class TextEditorWindow : Window
{
    // Word 2003 と同じ並びの標準色パレット（8列×5行）
    private static readonly (string Name, string Hex)[] Palette =
    [
        ("黒", "#000000"), ("茶", "#993300"), ("オリーブ", "#333300"), ("濃い緑", "#003300"),
        ("濃い青緑", "#003366"), ("濃い青", "#000080"), ("インディゴ", "#333399"), ("灰色-80%", "#333333"),
        ("濃い赤", "#800000"), ("オレンジ", "#FF6600"), ("濃い黄", "#808000"), ("緑", "#008000"),
        ("青緑", "#008080"), ("青", "#0000FF"), ("青灰色", "#666699"), ("灰色-50%", "#808080"),
        ("赤", "#FF0000"), ("薄いオレンジ", "#FF9900"), ("ライム", "#99CC00"), ("海緑", "#339966"),
        ("水色", "#33CCCC"), ("薄い青", "#3366FF"), ("紫", "#800080"), ("灰色-40%", "#969696"),
        ("ピンク", "#FF00FF"), ("ゴールド", "#FFCC00"), ("黄", "#FFFF00"), ("明るい緑", "#00FF00"),
        ("ターコイズ", "#00FFFF"), ("スカイブルー", "#00CCFF"), ("暗い赤紫", "#993366"), ("灰色-25%", "#C0C0C0"),
        ("ローズ", "#FF99CC"), ("黄褐色", "#FFCC99"), ("薄い黄", "#FFFF99"), ("薄い緑", "#CCFFCC"),
        ("薄いターコイズ", "#CCFFFF"), ("淡い青", "#99CCFF"), ("ラベンダー", "#CC99FF"), ("白", "#FFFFFF")
    ];

    private readonly IReadOnlyList<FontItem> _fonts = FontCatalog.All;
    private readonly UndoManager _history;
    private readonly BlockModel _block;
    private readonly int _initialHistoryCount;
    private readonly int _initialCaretOffset;
    private Brush _textColor = Brushes.Black;
    private Popup? _palette;
    // 選択範囲がない状態で書式を指定したとき、その位置を覚える。
    // その間は、ツールバーの表示をカーソル位置の現在の書式で上書きしない（これから入力する文字の書式を表示し続ける）。
    private TextPointer? _pendingAt;
    // 上記の間に指定した書式。次の入力の直前に、カーソル位置へ改めて設定する。
    private readonly Dictionary<DependencyProperty, object?> _pending = new();
    private bool _restoring;
    private bool _syncing; // ツールバーの表示を更新中（利用者の操作と区別する）
    // 連続した文字入力は、Word と同じく1回の「元に戻す」にまとめる
    private static readonly TimeSpan TypingMergeWindow = TimeSpan.FromSeconds(1);
    private TextEditCommand? _lastTyping;
    private DateTime _lastTypingAt;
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
        SizePicker.ItemsSource = FontSizeSteps.Standard.Select(size => size.ToString("0.##")).ToList();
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
        // 名前欄をクリックしただけで、▼ボタンと同じく一覧を開く
        FontPicker.AddHandler(PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(OpenFontListOnClick), true);
        HookCombo(SizePicker, ApplyTypedSize);
        GrowButton.Click += (_, _) => StepSize(true);
        ShrinkButton.Click += (_, _) => StepSize(false);
    }

    private void WireStyleButtons()
    {
        BoldButton.Click += (_, _) => ToggleStyle(StyleKind.Bold);
        ItalicButton.Click += (_, _) => ToggleStyle(StyleKind.Italic);
        UnderlineButton.Click += (_, _) => ToggleStyle(StyleKind.Underline);
    }

    private void WireColorControls()
    {
        ColorButton.Click += (_, _) => Apply(TextElement.ForegroundProperty, _textColor);
        ColorMenuButton.Click += (_, _) => ShowColorPalette();
    }

    private void WireEditor()
    {
        Editor.PreviewKeyDown += Editor_PreviewKeyDown;
        // マウスでカーソルを動かしたら、連続入力のまとめを区切る
        Editor.PreviewMouseDown += (_, _) => _lastTyping = null;
        // カーソル位置の書式をツールバーに反映し、編集内容を履歴に記録する
        Editor.SelectionChanged += (_, _) => { SyncToolbar(); UpdateCaretOffset(); };
        Editor.TextChanged += (_, _) => { CaptureEditStep(); SyncToolbar(); UpdateCaretOffset(); };
        UndoTextButton.Click += (_, _) => StepHistory(undo: true);
        RedoTextButton.Click += (_, _) => StepHistory(undo: false);
    }

    private void Editor_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.Z: StepHistory(undo: true); e.Handled = true; return;
                case Key.Y: StepHistory(undo: false); e.Handled = true; return;
                // 太字・斜体・下線はボタンと同じ処理にそろえる（ボタンの表示がずれないように）
                case Key.B: ToggleStyle(StyleKind.Bold); e.Handled = true; return;
                case Key.I: ToggleStyle(StyleKind.Italic); e.Handled = true; return;
                case Key.U: ToggleStyle(StyleKind.Underline); e.Handled = true; return;
            }
        }
        if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown)
            _lastTyping = null;
        ReapplyPendingFormat();
    }

    private void RestoreCaret()
    {
        Editor.CaretPosition = _initialCaretOffset == int.MaxValue
            ? Editor.Document.ContentEnd
            : PositionAtTextOffset(_initialCaretOffset);
        Editor.Focus();
        SyncToolbar();
        UpdateCaretOffset();
    }

    // 一覧から選んだとき、または Enter で確定する。
    // 一覧を開いて何も選ばずに閉じたときや、表示の更新だけでは、文章に何も適用しない。
    private void HookCombo(ComboBox combo, Action apply)
    {
        var picked = false;
        combo.SelectionChanged += (_, _) => { if (!_syncing && combo.IsDropDownOpen) picked = true; };
        combo.DropDownClosed += (_, _) =>
        {
            if (!picked) return;
            picked = false;
            apply();
        };
        combo.PreviewKeyDown += (_, e) =>
        {
            if (combo.IsDropDownOpen) return;
            if (e.Key == Key.Enter)
            {
                apply();
                e.Handled = true; // OKボタンが反応しないようにする
            }
            else if (e.Key == Key.Escape)
            {
                // 入力を取りやめて文章に戻る（ダイアログごと閉じない）
                Editor.Focus();
                SyncToolbar();
                e.Handled = true;
            }
        };
    }

    // 文字数（段落の区切りは UpdateCaretOffset と同じ数え方）から、文書内の位置を求める。
    private TextPointer PositionAtTextOffset(int offset)
    {
        var document = Editor.Document;
        var position = document.ContentStart;
        while (new TextRange(document.ContentStart, position).Text.Length < offset)
        {
            var next = position.GetNextInsertionPosition(LogicalDirection.Forward);
            if (next is null) return document.ContentEnd;
            position = next;
        }
        return position;
    }

    // ---- 編集履歴 ----

    private void CaptureEditStep()
    {
        if (_restoring) return;
        var afterXaml = RichTextXaml;
        var afterText = PlainText;
        if (afterXaml == _lastXaml && afterText == _lastText) return;

        var typing = afterText != _lastText;
        var now = DateTime.UtcNow;
        var merge = typing && _lastTyping is not null
            && ReferenceEquals(_history.LastCommand, _lastTyping)
            && now - _lastTypingAt < TypingMergeWindow;
        var command = merge
            ? new TextEditCommand(_lastTyping!.BeforeXaml, _lastTyping.BeforeText, afterXaml, afterText, SetBlockText)
            : new TextEditCommand(_lastXaml, _lastText, afterXaml, afterText, SetBlockText);
        if (merge) _history.ReplaceLast(command);
        else _history.Record(command);

        // 書式の変更は連続入力のまとめを区切る
        _lastTyping = typing ? command : null;
        _lastTypingAt = now;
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
        _lastTyping = null;
        var beforeText = RawText();
        if (!(undo ? _history.Undo() : _history.Redo())) return;
        LoadBlockTextIntoEditor();
        // 文書を読み直すとカーソルが先頭に飛ぶため、変更された箇所の直後に戻す
        Editor.CaretPosition = PositionAtTextOffset(TextDiff.ChangedRegionEnd(beforeText, RawText()));
        Editor.Focus();
        UpdateCaretOffset();
        SyncToolbar();
    }

    private string RawText() => new TextRange(Editor.Document.ContentStart, Editor.Document.ContentEnd).Text;

    private void LoadBlockTextIntoEditor()
    {
        _restoring = true;
        try
        {
            RichTextCodec.LoadXaml(Editor.Document, _block.RichTextXaml);
            _lastXaml = RichTextXaml;
            _lastText = PlainText;
            // 文書を読み直したので、カーソルの位置に紐づく「次の入力の書式」は無効にする
            _pendingAt = null;
            _pending.Clear();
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

    private enum StyleKind { Bold, Italic, Underline }

    private void Apply(DependencyProperty property, object? value)
    {
        Editor.Focus();
        var collapsed = Editor.Selection.IsEmpty;
        Editor.Selection.ApplyPropertyValue(property, value);
        if (collapsed) _pending[property] = value;
        CaptureEditStep();
        AfterFormatting();
    }

    // 太字・斜体・下線の切り替え。ボタンとキー操作（Ctrl+B/I/U）で共通。
    // 選択範囲の一部だけが該当しているときは、全体を「オン」にする（Word と同じ）。
    private void ToggleStyle(StyleKind kind)
    {
        var (property, button, on, off) = kind switch
        {
            StyleKind.Bold => (TextElement.FontWeightProperty, BoldButton, (object)FontWeights.Bold, (object)FontWeights.Normal),
            StyleKind.Italic => (TextElement.FontStyleProperty, ItalicButton, (object)FontStyles.Italic, (object)FontStyles.Normal),
            _ => (Inline.TextDecorationsProperty, UnderlineButton, (object)TextDecorations.Underline, (object)new TextDecorationCollection())
        };
        var turnOn = !IsStyleOn(kind);
        Apply(property, turnOn ? on : off);
        button.IsChecked = turnOn; // 選択範囲なしのときは Sync が行われないので、ここで表示を合わせる
    }

    private bool IsStyleOn(StyleKind kind)
    {
        var property = kind switch
        {
            StyleKind.Bold => TextElement.FontWeightProperty,
            StyleKind.Italic => TextElement.FontStyleProperty,
            _ => Inline.TextDecorationsProperty
        };
        var value = Editor.Selection.IsEmpty && _pending.TryGetValue(property, out var pending)
            ? pending
            : Editor.Selection.GetPropertyValue(property);
        return kind switch
        {
            StyleKind.Bold => Equals(value, FontWeights.Bold),
            StyleKind.Italic => Equals(value, FontStyles.Italic),
            _ => value is TextDecorationCollection decorations && decorations.Any(d => d.Location == TextDecorationLocation.Underline)
        };
    }

    // 選択範囲なしで指定した書式は、WPF内部の「次の入力用の書式」に頼ると失われることがあるため、
    // 次のキー入力（日本語入力の開始を含む）の直前に、カーソル位置へ改めて設定する。
    private void ReapplyPendingFormat()
    {
        if (_pendingAt is null || _pending.Count == 0 || !Editor.Selection.IsEmpty) return;
        if (Editor.CaretPosition.CompareTo(_pendingAt) != 0) return;
        foreach (var (property, value) in _pending)
            Editor.Selection.ApplyPropertyValue(property, value);
    }

    // 書式を指定した後の表示更新。選択範囲がなければ、これから入力する文字の書式として扱う。
    private void AfterFormatting()
    {
        _pendingAt = Editor.Selection.IsEmpty ? Editor.CaretPosition : null;
        if (_pendingAt is null) _pending.Clear();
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
        if (FontSizeSteps.TryParse(SizePicker.Text, out var points)) ApplySize(points);
    }

    private void ApplySize(double points)
    {
        Apply(TextElement.FontSizeProperty, Units.PointsToDip(points));
        SizePicker.Text = points.ToString("0.##");
    }

    // 拡大・縮小ボタン。選択範囲の中に大きさの違う文字があっても、それぞれ現在の大きさから1段階ずつ変える
    // （全体を同じ大きさにそろえない）。選択範囲がなければ、これから入力する文字の大きさを変える。
    private void StepSize(bool larger)
    {
        if (Editor.Selection.IsEmpty)
        {
            var current = _pending.TryGetValue(TextElement.FontSizeProperty, out var pending) && pending is double pendingDip
                ? Units.DipToPoints(pendingDip)
                : PointsOf(Editor.Selection);
            ApplySize(FontSizeSteps.Next(current, larger));
            return;
        }

        Editor.Focus();
        foreach (var run in SelectionRuns())
            run.ApplyPropertyValue(TextElement.FontSizeProperty,
                Units.PointsToDip(FontSizeSteps.Next(PointsOf(run), larger)));
        CaptureEditStep();
        AfterFormatting();
    }

    private static double PointsOf(TextRange range) =>
        range.GetPropertyValue(TextElement.FontSizeProperty) is double dip ? Units.DipToPoints(dip) : Units.DefaultFontPoints;

    // 選択範囲を、文字の並び（Run）ごとの範囲に分ける。
    private List<TextRange> SelectionRuns()
    {
        var runs = new List<TextRange>();
        var end = Editor.Selection.End;
        TextPointer? position = Editor.Selection.Start;
        while (position is not null && position.CompareTo(end) < 0)
        {
            if (position.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.Text)
            {
                var next = position.GetPositionAtOffset(position.GetTextRunLength(LogicalDirection.Forward), LogicalDirection.Forward);
                if (next is null || next.CompareTo(end) > 0) next = end;
                runs.Add(new TextRange(position, next));
                position = next;
            }
            else position = position.GetNextContextPosition(LogicalDirection.Forward);
        }
        return runs;
    }

    // 名前欄（文字入力部分）をクリックしたとき、一覧を開く。▼ボタンは通常の動作に任せる。
    private void OpenFontListOnClick(object sender, MouseButtonEventArgs e)
    {
        if (FontPicker.IsDropDownOpen || e.OriginalSource is not DependencyObject source) return;
        for (var node = source; node is not null && !ReferenceEquals(node, FontPicker); node = VisualTreeHelper.GetParent(node))
            if (node is ToggleButton) return;
        FontPicker.IsDropDownOpen = true;
    }

    // 色の選択。ポップアップはフォーカスを奪わないので、文章の選択範囲はそのまま保たれる。
    private void ShowColorPalette()
    {
        _palette ??= BuildPalette();
        _palette.IsOpen = true;
    }

    private Popup BuildPalette()
    {
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 8 };
        foreach (var (name, hex) in Palette)
            grid.Children.Add(CreateSwatch(name, (Color)ColorConverter.ConvertFromString(hex)));

        var automatic = new Border
        {
            Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(1, 1, 1, 4), Cursor = Cursors.Hand,
            Background = Brushes.Transparent, BorderThickness = new Thickness(1), BorderBrush = Brushes.Transparent,
            Child = new TextBlock { Text = "自動（黒）" }
        };
        automatic.MouseEnter += (_, _) => automatic.BorderBrush = Brushes.DimGray;
        automatic.MouseLeave += (_, _) => automatic.BorderBrush = Brushes.Transparent;
        automatic.MouseLeftButtonUp += (_, _) => ChooseColor(Brushes.Black);

        var panel = new StackPanel();
        panel.Children.Add(automatic);
        panel.Children.Add(grid);
        var popup = new Popup
        {
            PlacementTarget = ColorMenuButton,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            Child = new Border
            {
                Background = Brushes.White, Padding = new Thickness(6),
                BorderBrush = (Brush)FindResource("LineBrush"), BorderThickness = new Thickness(1),
                Child = panel
            }
        };
        return popup;
    }

    private Border CreateSwatch(string name, Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        var swatch = new Border
        {
            Width = 22, Height = 22, Margin = new Thickness(1), Background = brush, ToolTip = name,
            BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1), Cursor = Cursors.Hand
        };
        swatch.MouseEnter += (_, _) => swatch.BorderBrush = Brushes.Black;
        swatch.MouseLeave += (_, _) => swatch.BorderBrush = Brushes.Gray;
        swatch.MouseLeftButtonUp += (_, _) => ChooseColor(brush);
        return swatch;
    }

    private void ChooseColor(Brush brush)
    {
        if (_palette is not null) _palette.IsOpen = false;
        // ボタンの色表示は「最後に選んだ色」。カーソル位置の文字の色には連動しない（Word と同じ）
        _textColor = brush;
        ColorBar.Fill = brush;
        Apply(TextElement.ForegroundProperty, brush);
    }

    // カーソル位置・選択範囲の書式を、ツールバーの表示に反映する
    private void SyncToolbar()
    {
        var selection = Editor.Selection;
        if (_pendingAt is not null)
        {
            if (selection.IsEmpty && Editor.CaretPosition.CompareTo(_pendingAt) == 0) return;
            _pendingAt = null;
            _pending.Clear();
        }

        _syncing = true;
        try
        {
            var family = selection.GetPropertyValue(TextElement.FontFamilyProperty) as FontFamily;
            var item = FontCatalog.Find(_fonts, family);
            FontPicker.SelectedItem = item;
            FontPicker.Text = item?.Name ?? family?.Source ?? "";

            SizePicker.Text = selection.GetPropertyValue(TextElement.FontSizeProperty) is double dip
                ? Units.DipToPoints(dip).ToString("0.##") : "";
        }
        finally { _syncing = false; }

        BoldButton.IsChecked = Equals(selection.GetPropertyValue(TextElement.FontWeightProperty), FontWeights.Bold);
        ItalicButton.IsChecked = Equals(selection.GetPropertyValue(TextElement.FontStyleProperty), FontStyles.Italic);
        UnderlineButton.IsChecked =
            selection.GetPropertyValue(Inline.TextDecorationsProperty) is TextDecorationCollection decorations
            && decorations.Any(d => d.Location == TextDecorationLocation.Underline);
    }

    // 文章の編集1回分（前後の文書全体を保持）。連続入力のまとめ直しにも使う。
    private sealed class TextEditCommand : IUndoableCommand
    {
        private readonly Action<string, string> _apply;

        public TextEditCommand(string beforeXaml, string beforeText, string afterXaml, string afterText, Action<string, string> apply)
        {
            BeforeXaml = beforeXaml; BeforeText = beforeText;
            AfterXaml = afterXaml; AfterText = afterText;
            _apply = apply;
            EstimatedBytes = (beforeXaml.Length + afterXaml.Length) * sizeof(char);
        }

        public string BeforeXaml { get; }
        public string BeforeText { get; }
        public string AfterXaml { get; }
        public string AfterText { get; }
        public string Name => "テキスト編集";
        public long EstimatedBytes { get; }
        public void Undo() => _apply(BeforeXaml, BeforeText);
        public void Redo() => _apply(AfterXaml, AfterText);
    }
}
