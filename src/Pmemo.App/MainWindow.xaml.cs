using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;
using Pmemo.App.Models;

namespace Pmemo.App;

public partial class MainWindow : Window
{
    private const double Dpi = 96.0 / 25.4;
    private const double A4Width = 210 * Dpi;
    private const double A4Height = 297 * Dpi;
    private readonly DocumentModel _document = new();
    private readonly Stack<string> _undo = new();
    private readonly Stack<string> _redo = new();
    private readonly Dictionary<Guid, FrameworkElement> _views = new();
    private Guid? _selectedId;
    private bool _loading;

    public MainWindow()
    {
        InitializeComponent();
        SetPageSize();
        StatusText.Text = "配置オブジェクトを選択して移動・編集できます";
        RenderBlocks();
    }

    private void SetPageSize()
    {
        var width = _document.Orientation == "Portrait" ? A4Width : A4Height;
        var height = _document.Orientation == "Portrait" ? A4Height : A4Width;
        Paper.Width = width;
        Paper.Height = height;
        PageCanvas.Width = width;
        PageCanvas.Height = height;
        Workspace.Width = width;
        Workspace.Height = height;
    }

    private void AddPhoto_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "写真を選択", Filter = "画像ファイル|*.png;*.jpg;*.jpeg;*.bmp;*.gif|すべてのファイル|*.*" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            PushUndo();
            var bytes = File.ReadAllBytes(dialog.FileName);
            var block = new BlockModel
            {
                Kind = "Image", X = 30, Y = 30, Width = 260, Height = 190,
                ImageBase64 = Convert.ToBase64String(bytes), Text = ""
            };
            _document.Blocks.Add(block);
            Select(block.Id);
            RenderBlocks();
        }
        catch (Exception ex) { MessageBox.Show($"写真を読み込めませんでした。\n{ex.Message}", "読み込みエラー", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void AddText_Click(object sender, RoutedEventArgs e)
    {
        PushUndo();
        var block = new BlockModel { X = 40, Y = 40, Width = 260, Height = 110, Text = "" };
        _document.Blocks.Add(block);
        RenderBlocks();
        Select(block.Id);
        EditText(block);
    }

    private void RenderBlocks()
    {
        _loading = true;
        PageCanvas.Children.Clear();
        _views.Clear();
        foreach (var block in _document.Blocks)
        {
            var view = CreateBlockView(block);
            _views[block.Id] = view;
            PageCanvas.Children.Add(view);
            Canvas.SetLeft(view, block.X);
            Canvas.SetTop(view, block.Y);
        }
        _loading = false;
        if (_selectedId is Guid id) Select(id);
    }

    private FlowDocument CreateFlowDocument(BlockModel block)
    {
        var document = new FlowDocument { PagePadding = new Thickness(0), ColumnWidth = double.PositiveInfinity };
        if (!string.IsNullOrWhiteSpace(block.RichTextXaml))
        {
            try
            {
                using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(block.RichTextXaml));
                new TextRange(document.ContentStart, document.ContentEnd).Load(stream, DataFormats.Xaml);
                return document;
            }
            catch { /* 旧形式・破損データはプレーンテキストで表示 */ }
        }

        var paragraph = new Paragraph(new Run(block.Text ?? ""))
        {
            FontSize = block.FontSize,
            FontWeight = block.Bold ? FontWeights.Bold : FontWeights.Normal,
            Foreground = CreateBrush(block.TextColor),
            TextAlignment = block.Alignment switch
            {
                "Center" => TextAlignment.Center,
                "Right" => TextAlignment.Right,
                _ => TextAlignment.Left
            },
            Margin = new Thickness(0)
        };
        document.Blocks.Add(paragraph);
        return document;
    }

    private static Brush CreateBrush(string color)
    {
        try { return (Brush)new BrushConverter().ConvertFromString(color)!; }
        catch { return Brushes.Black; }
    }

    private FrameworkElement CreateBlockView(BlockModel block)
    {
        var border = new Border
        {
            Width = block.Width, Height = block.Height,
            BorderBrush = block.Id == _selectedId ? Brushes.DodgerBlue : new SolidColorBrush(Color.FromRgb(145, 155, 168)),
            BorderThickness = block.Id == _selectedId ? new Thickness(2) : new Thickness(1),
            Background = block.Kind == "Image" ? Brushes.WhiteSmoke : new SolidColorBrush(Color.FromRgb(255, 255, 250)),
            Tag = block.Id
        };
        var grid = new Grid();
        if (block.Kind == "Image" && block.ImageBase64 is not null)
        {
            try
            {
                var image = new Image { Stretch = Stretch.UniformToFill };
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = new MemoryStream(Convert.FromBase64String(block.ImageBase64));
                bitmap.EndInit();
                bitmap.Freeze();
                image.Source = bitmap;
                grid.Children.Add(image);
            }
            catch { grid.Children.Add(new TextBlock { Text = "画像を表示できません", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }); }
        }
        else
        {
            var preview = new FlowDocumentScrollViewer
            {
                Document = CreateFlowDocument(block),
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                IsToolBarVisible = false,
                Background = Brushes.Transparent,
                Padding = new Thickness(7),
                Focusable = false
            };
            grid.Children.Add(preview);
        }
        border.Child = grid;
        border.MouseLeftButtonDown += Block_MouseLeftButtonDown;
        border.MouseMove += Block_MouseMove;
        border.MouseLeftButtonUp += Block_MouseLeftButtonUp;

        var resize = new Thumb
        {
            Width = 14, Height = 14, Cursor = Cursors.SizeNWSE,
            Background = Brushes.DodgerBlue, HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -2, -2),
            ToolTip = "ドラッグしてサイズ変更"
        };
        resize.DragStarted += (_, _) => _resizeSnapshot = JsonSerializer.Serialize(_document);
        resize.DragDelta += (_, args) =>
        {
            block.Width = Math.Max(45, block.Width + args.HorizontalChange);
            block.Height = Math.Max(35, block.Height + args.VerticalChange);
            border.Width = block.Width;
            border.Height = block.Height;
        };
        resize.DragCompleted += (_, _) =>
        {
            if (_resizeSnapshot is not null)
            {
                _undo.Push(_resizeSnapshot);
                _resizeSnapshot = null;
                _redo.Clear();
            }
        };
        grid.Children.Add(resize);
        return border;
    }

    private Point _dragStart;
    private Point _blockStart;
    private Guid? _dragId;
    private string? _dragSnapshot;
    private string? _resizeSnapshot;

    private void Block_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement element || element.Tag is not Guid id) return;
        if (e.ClickCount == 2 && FindBlock(id).Kind == "Text")
        {
            Select(id);
            EditText(FindBlock(id));
            e.Handled = true;
            return;
        }
        Select(id);
        _dragSnapshot = JsonSerializer.Serialize(_document);
        _dragId = id;
        _dragStart = e.GetPosition(PageCanvas);
        var block = FindBlock(id);
        _blockStart = new Point(block.X, block.Y);
        element.CaptureMouse();
        e.Handled = true;
    }

    private void Block_MouseMove(object sender, MouseEventArgs e)
    {
        if (_dragId is not Guid id || e.LeftButton != MouseButtonState.Pressed) return;
        var point = e.GetPosition(PageCanvas);
        var block = FindBlock(id);
        var view = _views[id];
        block.X = Math.Clamp(_blockStart.X + point.X - _dragStart.X, 0, Math.Max(0, PageCanvas.Width - block.Width));
        block.Y = Math.Clamp(_blockStart.Y + point.Y - _dragStart.Y, 0, Math.Max(0, PageCanvas.Height - block.Height));
        Canvas.SetLeft(view, block.X);
        Canvas.SetTop(view, block.Y);
    }

    private void Block_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragId is not null) PushUndoFromDrag();
        _dragId = null;
        if (sender is UIElement element) element.ReleaseMouseCapture();
    }

    private void PushUndoFromDrag()
    {
        if (_dragSnapshot is not null) { _undo.Push(_dragSnapshot); _dragSnapshot = null; _redo.Clear(); }
    }

    private void Select(Guid id)
    {
        _selectedId = id;
        foreach (var block in _document.Blocks)
            if (_views.TryGetValue(block.Id, out var view) && view is Border border)
            {
                border.BorderBrush = block.Id == id ? Brushes.DodgerBlue : new SolidColorBrush(Color.FromRgb(145, 155, 168));
                border.BorderThickness = block.Id == id ? new Thickness(2) : new Thickness(1);
            }
        var selected = _document.Blocks.FirstOrDefault(b => b.Id == id);
        StatusText.Text = selected is null ? "" : selected.Kind == "Image" ? "画像オブジェクトを選択中" : "テキストオブジェクトを選択中（ダブルクリックで編集）";
    }

    private BlockModel FindBlock(Guid id) => _document.Blocks.First(b => b.Id == id);

    private void EditText(BlockModel block)
    {
        var editor = new Window
        {
            Title = "テキスト編集", Width = 900, Height = 650,
            MinWidth = 720, MinHeight = 500, Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.CanResize,
            FontFamily = new FontFamily("Yu Gothic UI"),
            FontSize = 14
        };

        var panel = new DockPanel { Margin = new Thickness(12) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 100, MinHeight = 40, Margin = new Thickness(5), Padding = new Thickness(16, 7, 16, 7), FontSize = 16 };
        var cancel = new Button { Content = "キャンセル", IsCancel = true, MinWidth = 110, MinHeight = 40, Margin = new Thickness(5), Padding = new Thickness(12, 7, 12, 7), FontSize = 16 };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);

        var toolbar = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        var fontRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        var formatRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 5, 0, 0) };

        var fontPicker = new ComboBox
        {
            Width = 190, Height = 34, IsEditable = true, IsTextSearchEnabled = true,
            StaysOpenOnEdit = true, Margin = new Thickness(2),
            ToolTip = "フォント名"
        };
        var installedFonts = Fonts.SystemFontFamilies
            .OrderBy(font => font.Source, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        foreach (var font in installedFonts) fontPicker.Items.Add(font);
        var defaultFont = installedFonts.FirstOrDefault(font =>
            string.Equals(font.Source, "Yu Gothic UI", StringComparison.CurrentCultureIgnoreCase))
            ?? installedFonts.FirstOrDefault();
        fontPicker.SelectedItem = defaultFont;

        var sizePicker = new ComboBox
        {
            Width = 78, Height = 34, IsEditable = true, IsTextSearchEnabled = true,
            Margin = new Thickness(2), ToolTip = "フォントサイズ（pt）", Text = "10.5"
        };
        foreach (var size in new[] { "6", "7", "8", "9", "9.5", "10", "10.5", "11", "12", "14", "16", "18", "20", "22", "24", "26", "28", "32", "36", "48", "72", "96" })
            sizePicker.Items.Add(size);

        Button ToolButton(string label, string tip, double width = 40)
        {
            return new Button
            {
                Content = label, ToolTip = tip, Width = width, Height = 36,
                Margin = new Thickness(2), Padding = new Thickness(3),
                FontSize = 16, MinHeight = 36, MinWidth = width
            };
        }

        var sizeUp = ToolButton("A▲", "フォントサイズを大きくする", 42);
        var sizeDown = ToolButton("A▼", "フォントサイズを小さくする", 42);
        var fontColor = new ComboBox { Width = 112, Height = 34, Margin = new Thickness(8, 2, 2, 2), ToolTip = "フォントの色" };
        var highlightColor = new ComboBox { Width = 112, Height = 34, Margin = new Thickness(2), ToolTip = "文字の強調表示色" };
        var colors = new (string Name, string Hex)[]
        {
            ("自動／黒", "#000000"), ("濃い灰", "#404040"), ("赤", "#C00000"),
            ("青", "#0070C0"), ("緑", "#008000"), ("紫", "#7030A0"),
            ("オレンジ", "#ED7D31"), ("白", "#FFFFFF")
        };
        foreach (var color in colors)
        {
            fontColor.Items.Add(new ComboBoxItem { Content = color.Name, Tag = color.Hex });
            highlightColor.Items.Add(new ComboBoxItem { Content = color.Name, Tag = color.Hex });
        }
        fontColor.SelectedIndex = 0;
        highlightColor.SelectedIndex = 0;

        var bold = ToolButton("B", "太字"); bold.FontWeight = FontWeights.Bold;
        var italic = ToolButton("I", "斜体"); italic.FontStyle = FontStyles.Italic;
        var underline = ToolButton("U", "下線"); underline.Content = new TextBlock { Text = "U", TextDecorations = TextDecorations.Underline };
        var strike = ToolButton("abc̶", "取り消し線", 48);
        var subscript = ToolButton("x₂", "下付き文字");
        var superscript = ToolButton("x²", "上付き文字");
        var alignLeft = ToolButton("≡", "左揃え");
        var alignCenter = ToolButton("≣", "中央揃え");
        var alignRight = ToolButton("☰", "右揃え");

        fontRow.Children.Add(fontPicker);
        fontRow.Children.Add(sizePicker);
        fontRow.Children.Add(sizeUp);
        fontRow.Children.Add(sizeDown);
        fontRow.Children.Add(fontColor);
        fontRow.Children.Add(highlightColor);
        formatRow.Children.Add(bold);
        formatRow.Children.Add(italic);
        formatRow.Children.Add(underline);
        formatRow.Children.Add(strike);
        formatRow.Children.Add(subscript);
        formatRow.Children.Add(superscript);
        formatRow.Children.Add(alignLeft);
        formatRow.Children.Add(alignCenter);
        formatRow.Children.Add(alignRight);
        toolbar.Children.Add(fontRow);
        toolbar.Children.Add(formatRow);
        DockPanel.SetDock(toolbar, Dock.Top);
        panel.Children.Add(toolbar);

        var input = new RichTextBox
        {
            AcceptsTab = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontSize = 14,
            Padding = new Thickness(10),
            UndoLimit = 100,
            Document = CreateFlowDocument(block)
        };
        panel.Children.Add(input);

        void ApplyToSelection(DependencyProperty property, object value)
        {
            input.Focus();
            input.Selection.ApplyPropertyValue(property, value);
        }

        void ApplyFontSize(double points)
        {
            if (double.IsNaN(points) || double.IsInfinity(points)) return;
            points = Math.Clamp(points, 1, 200);
            sizePicker.Text = points.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);
            ApplyToSelection(TextElement.FontSizeProperty, points * 96.0 / 72.0);
        }

        void ChangeFontSize(double delta)
        {
            var current = input.Selection.GetPropertyValue(TextElement.FontSizeProperty);
            var currentDip = current is double value ? value : 14.0;
            ApplyFontSize(currentDip * 72.0 / 96.0 + delta);
        }

        fontPicker.SelectionChanged += (_, _) =>
        {
            if (fontPicker.SelectedItem is FontFamily font)
                ApplyToSelection(TextElement.FontFamilyProperty, font);
        };
        fontPicker.LostKeyboardFocus += (_, _) =>
        {
            var typedName = fontPicker.Text.Trim();
            var match = installedFonts.FirstOrDefault(font =>
                string.Equals(font.Source, typedName, StringComparison.CurrentCultureIgnoreCase));
            if (match is not null) ApplyToSelection(TextElement.FontFamilyProperty, match);
        };
        sizePicker.SelectionChanged += (_, _) =>
        {
            if (double.TryParse(sizePicker.SelectedItem?.ToString(), out var points))
                ApplyFontSize(points);
        };
        sizePicker.LostKeyboardFocus += (_, _) =>
        {
            if (double.TryParse(sizePicker.Text, System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.CurrentCulture, out var points))
                ApplyFontSize(points);
        };
        sizeUp.Click += (_, _) => ChangeFontSize(1);
        sizeDown.Click += (_, _) => ChangeFontSize(-1);

        fontColor.SelectionChanged += (_, _) =>
        {
            if (fontColor.SelectedItem is ComboBoxItem item && item.Tag is string hex)
                ApplyToSelection(TextElement.ForegroundProperty, CreateBrush(hex));
        };
        highlightColor.SelectionChanged += (_, _) =>
        {
            if (highlightColor.SelectedItem is ComboBoxItem item && item.Tag is string hex)
                ApplyToSelection(TextElement.BackgroundProperty, CreateBrush(hex));
        };
        bold.Click += (_, _) =>
        {
            var current = input.Selection.GetPropertyValue(TextElement.FontWeightProperty);
            ApplyToSelection(TextElement.FontWeightProperty,
                current is FontWeight weight && weight == FontWeights.Bold ? FontWeights.Normal : FontWeights.Bold);
        };
        italic.Click += (_, _) =>
        {
            var current = input.Selection.GetPropertyValue(TextElement.FontStyleProperty);
            ApplyToSelection(TextElement.FontStyleProperty,
                current is FontStyle style && style == FontStyles.Italic ? FontStyles.Normal : FontStyles.Italic);
        };
        underline.Click += (_, _) =>
        {
            var current = input.Selection.GetPropertyValue(Inline.TextDecorationsProperty);
            var hasUnderline = current is TextDecorationCollection decorations && decorations.Count > 0;
            ApplyToSelection(Inline.TextDecorationsProperty,
                hasUnderline ? new TextDecorationCollection() : TextDecorations.Underline);
        };
        strike.Click += (_, _) => ApplyToSelection(Inline.TextDecorationsProperty, TextDecorations.Strikethrough);
        subscript.Click += (_, _) => ApplyToSelection(Inline.BaselineAlignmentProperty, BaselineAlignment.Subscript);
        superscript.Click += (_, _) => ApplyToSelection(Inline.BaselineAlignmentProperty, BaselineAlignment.Superscript);
        alignLeft.Click += (_, _) => ApplyToSelection(Paragraph.TextAlignmentProperty, TextAlignment.Left);
        alignCenter.Click += (_, _) => ApplyToSelection(Paragraph.TextAlignmentProperty, TextAlignment.Center);
        alignRight.Click += (_, _) => ApplyToSelection(Paragraph.TextAlignmentProperty, TextAlignment.Right);

        ok.Click += (_, _) =>
        {
            PushUndo();
            var range = new TextRange(input.Document.ContentStart, input.Document.ContentEnd);
            using var stream = new MemoryStream();
            range.Save(stream, DataFormats.Xaml);
            block.RichTextXaml = System.Text.Encoding.UTF8.GetString(stream.ToArray());
            block.Text = range.Text.TrimEnd('\r', '\n');
            editor.DialogResult = true;
        };

        editor.Content = panel;
        editor.Loaded += (_, _) =>
        {
            input.Focus();
            input.CaretPosition = input.Document.ContentEnd;
            input.ScrollToEnd();
        };
        if (editor.ShowDialog() == true) RenderBlocks();
    }

    private void PushUndo()
    {
        if (_loading) return;
        _undo.Push(JsonSerializer.Serialize(_document));
        _redo.Clear();
    }

    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (_undo.Count == 0) return;
        _redo.Push(JsonSerializer.Serialize(_document));
        Restore(_undo.Pop());
    }

    private void Redo_Click(object sender, RoutedEventArgs e)
    {
        if (_redo.Count == 0) return;
        _undo.Push(JsonSerializer.Serialize(_document));
        Restore(_redo.Pop());
    }

    private void Restore(string json)
    {
        var restored = JsonSerializer.Deserialize<DocumentModel>(json);
        if (restored is null) return;
        _document.Orientation = restored.Orientation;
        _document.Blocks = restored.Blocks;
        _selectedId = null;
        SetPageSize();
        RenderBlocks();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = "Pmemo プロジェクト (*.pmemo)|*.pmemo|JSON ファイル (*.json)|*.json", DefaultExt = ".pmemo", FileName = "新しい紙面.pmemo" };
        if (dialog.ShowDialog() != true) return;
        try { File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(_document, new JsonSerializerOptions { WriteIndented = true })); StatusText.Text = "保存しました"; }
        catch (Exception ex) { MessageBox.Show($"保存できませんでした。\n{ex.Message}", "保存エラー", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Pmemo プロジェクト (*.pmemo;*.json)|*.pmemo;*.json|すべてのファイル|*.*" };
        if (dialog.ShowDialog() != true) return;
        try { Restore(File.ReadAllText(dialog.FileName)); _undo.Clear(); _redo.Clear(); StatusText.Text = "読み込みました"; }
        catch (Exception ex) { MessageBox.Show($"開けませんでした。\n{ex.Message}", "読み込みエラー", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void Portrait_Click(object sender, RoutedEventArgs e) => ChangeOrientation("Portrait");
    private void Landscape_Click(object sender, RoutedEventArgs e) => ChangeOrientation("Landscape");
    private void ChangeOrientation(string orientation)
    {
        if (_document.Orientation == orientation) return;
        PushUndo();
        _document.Orientation = orientation;
        SetPageSize();
        foreach (var block in _document.Blocks)
        {
            block.X = Math.Min(block.X, PageCanvas.Width - block.Width);
            block.Y = Math.Min(block.Y, PageCanvas.Height - block.Height);
        }
        RenderBlocks();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (IsTextEditing())
        {
            base.OnPreviewKeyDown(e);
            return;
        }
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Z) { Undo_Click(this, new RoutedEventArgs()); e.Handled = true; }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Y) { Redo_Click(this, new RoutedEventArgs()); e.Handled = true; }
        else if (e.Key == Key.Delete && _selectedId is Guid id && !IsTextEditing())
        {
            PushUndo(); _document.Blocks.RemoveAll(b => b.Id == id); _selectedId = null; RenderBlocks(); e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    private bool IsTextEditing() => Keyboard.FocusedElement is TextBoxBase;
}
