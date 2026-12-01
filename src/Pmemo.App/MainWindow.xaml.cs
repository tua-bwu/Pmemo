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
            Title = "テキストオブジェクトを編集", Width = 760, Height = 560,
            Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.CanResize
        };
        var panel = new DockPanel { Margin = new Thickness(12) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = "決定", IsDefault = true, MinWidth = 90, Margin = new Thickness(4) };
        var cancel = new Button { Content = "キャンセル", IsCancel = true, MinWidth = 90, Margin = new Thickness(4) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);

        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), VerticalAlignment = VerticalAlignment.Center };
        var fontPicker = new ComboBox { Width = 150, Margin = new Thickness(2), ToolTip = "フォント" };
        foreach (var font in new[] { "Yu Gothic UI", "Meiryo", "MS Gothic", "Arial", "Times New Roman" })
            fontPicker.Items.Add(new ComboBoxItem { Content = font, Tag = font });
        fontPicker.SelectedIndex = 0;

        var sizePicker = new ComboBox { Width = 65, Margin = new Thickness(2), ToolTip = "文字サイズ" };
        foreach (var size in new[] { "8", "9", "10", "11", "12", "14", "16", "18", "20", "24", "28", "32", "36", "48", "72" })
            sizePicker.Items.Add(size);
        sizePicker.SelectedItem = "18";

        var colorPicker = new ComboBox { Width = 105, Margin = new Thickness(2), ToolTip = "文字色" };
        var colors = new (string Name, string Hex)[]
        {
            ("黒", "#000000"), ("濃い灰", "#404040"), ("赤", "#D00000"),
            ("青", "#0057B8"), ("緑", "#008000"), ("オレンジ", "#E07800"),
            ("紫", "#7030A0"), ("白", "#FFFFFF")
        };
        foreach (var color in colors)
            colorPicker.Items.Add(new ComboBoxItem { Content = color.Name, Tag = color.Hex });
        colorPicker.SelectedIndex = 0;

        var bold = new Button { Content = "B", FontWeight = FontWeights.Bold, Width = 32, Margin = new Thickness(2), ToolTip = "太字" };
        var italic = new Button { Content = "I", FontStyle = FontStyles.Italic, Width = 32, Margin = new Thickness(2), ToolTip = "斜体" };
        var underline = new Button { Content = "U", Width = 32, Margin = new Thickness(2), ToolTip = "下線" };
        toolbar.Children.Add(fontPicker);
        toolbar.Children.Add(sizePicker);
        toolbar.Children.Add(colorPicker);
        toolbar.Children.Add(bold);
        toolbar.Children.Add(italic);
        toolbar.Children.Add(underline);
        DockPanel.SetDock(toolbar, Dock.Top);
        panel.Children.Add(toolbar);

        var input = new RichTextBox
        {
            AcceptsTab = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontSize = 18,
            Padding = new Thickness(8),
            Document = CreateFlowDocument(block)
        };
        panel.Children.Add(input);

        void ApplyToSelection(DependencyProperty property, object value)
        {
            input.Focus();
            input.Selection.ApplyPropertyValue(property, value);
        }

        fontPicker.SelectionChanged += (_, _) =>
        {
            if (fontPicker.SelectedItem is ComboBoxItem item && item.Tag is string font)
                ApplyToSelection(TextElement.FontFamilyProperty, new FontFamily(font));
        };
        sizePicker.SelectionChanged += (_, _) =>
        {
            if (double.TryParse(sizePicker.SelectedItem?.ToString(), out var size))
                ApplyToSelection(TextElement.FontSizeProperty, size);
        };
        colorPicker.SelectionChanged += (_, _) =>
        {
            if (colorPicker.SelectedItem is ComboBoxItem item && item.Tag is string color)
                ApplyToSelection(TextElement.ForegroundProperty, CreateBrush(color));
        };
        bold.Click += (_, _) =>
        {
            var current = input.Selection.GetPropertyValue(TextElement.FontWeightProperty);
            ApplyToSelection(TextElement.FontWeightProperty, current is FontWeight weight && weight == FontWeights.Bold ? FontWeights.Normal : FontWeights.Bold);
        };
        italic.Click += (_, _) =>
        {
            var current = input.Selection.GetPropertyValue(TextElement.FontStyleProperty);
            ApplyToSelection(TextElement.FontStyleProperty, current is FontStyle style && style == FontStyles.Italic ? FontStyles.Normal : FontStyles.Italic);
        };
        underline.Click += (_, _) =>
        {
            var current = input.Selection.GetPropertyValue(Inline.TextDecorationsProperty);
            var hasUnderline = current is TextDecorationCollection decorations && decorations.Count > 0;
            ApplyToSelection(Inline.TextDecorationsProperty, hasUnderline ? new TextDecorationCollection() : TextDecorations.Underline);
        };

        ok.Click += (_, _) =>
        {
            PushUndo();
            var range = new TextRange(input.Document.ContentStart, input.Document.ContentEnd);
            using var stream = new MemoryStream();
            range.Save(stream, DataFormats.Xaml);
            block.RichTextXaml = System.Text.Encoding.UTF8.GetString(stream.ToArray());
            block.Text = new TextRange(input.Document.ContentStart, input.Document.ContentEnd).Text.TrimEnd('\r', '\n');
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
