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
    private readonly UndoManager _history = new();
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
            var bytes = File.ReadAllBytes(dialog.FileName);
            var block = new BlockModel
            {
                Kind = "Image", X = 30, Y = 30, Width = 260, Height = 190,
                ImageBase64 = Convert.ToBase64String(bytes), Text = ""
            };
            _document.Blocks.Add(block);
            _history.Record(new DelegateCommand("写真を追加", () => _document.Blocks.Remove(block), () => _document.Blocks.Add(block),
                (block.ImageBase64?.Length ?? 0) * sizeof(char)));
            Select(block.Id);
            RenderBlocks();
        }
        catch (Exception ex) { MessageBox.Show($"写真を読み込めませんでした。\n{ex.Message}", "読み込みエラー", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void AddText_Click(object sender, RoutedEventArgs e)
    {
        var block = new BlockModel { X = 40, Y = 40, Width = 260, Height = 110, Text = "", FontSize = 10.5 * 96.0 / 72.0 };
        _document.Blocks.Add(block);
        _history.Record(new DelegateCommand("テキストを追加", () => _document.Blocks.Remove(block), () => _document.Blocks.Add(block)));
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
        // 旧来のワープロ標準（ＭＳ 明朝 10.5pt、段落間の余白なし）
        var document = new FlowDocument
        {
            PagePadding = new Thickness(0), ColumnWidth = double.PositiveInfinity,
            FontFamily = new FontFamily("MS Mincho"), FontSize = 10.5 * 96.0 / 72.0
        };
        var paragraphStyle = new Style(typeof(Paragraph));
        paragraphStyle.Setters.Add(new Setter(System.Windows.Documents.Block.MarginProperty, new Thickness(0)));
        document.Resources.Add(typeof(Paragraph), paragraphStyle);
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
                var bitmap = LoadImage(block);
                BitmapSource displaySource = bitmap;
                var hasCrop = block.CropX.HasValue && block.CropY.HasValue &&
                              block.CropWidth.HasValue && block.CropHeight.HasValue &&
                              block.CropWidth.Value > 0 && block.CropHeight.Value > 0;
                if (hasCrop)
                {
                    var crop = new Int32Rect(block.CropX!.Value, block.CropY!.Value,
                        block.CropWidth!.Value, block.CropHeight!.Value);
                    if (crop.X >= 0 && crop.Y >= 0 && crop.X + crop.Width <= bitmap.PixelWidth && crop.Y + crop.Height <= bitmap.PixelHeight)
                    {
                        var cropped = new CroppedBitmap(bitmap, crop);
                        cropped.Freeze();
                        displaySource = cropped;
                    }
                }
                grid.Children.Add(new Image { Stretch = hasCrop ? Stretch.Fill : Stretch.UniformToFill, Source = displaySource });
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
        resize.DragStarted += (_, _) => _resizeStart = (block.Width, block.Height);
        resize.DragDelta += (_, args) =>
        {
            block.Width = Math.Max(45, block.Width + args.HorizontalChange);
            block.Height = Math.Max(35, block.Height + args.VerticalChange);
            border.Width = block.Width;
            border.Height = block.Height;
        };
        resize.DragCompleted += (_, _) =>
        {
            if (_resizeStart is { } before)
            {
                var after = (block.Width, block.Height);
                if (before != after)
                    _history.Record(new DelegateCommand("サイズ変更",
                        () => SetBlockSize(block, before.Width, before.Height),
                        () => SetBlockSize(block, after.Width, after.Height)));
                _resizeStart = null;
            }
        };
        grid.Children.Add(resize);
        return border;
    }

    private Point _dragStart;
    private Point _blockStart;
    private Guid? _dragId;
    private (double Width, double Height)? _resizeStart;

    private void Block_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement element || element.Tag is not Guid id) return;
        if (e.ClickCount == 2)
        {
            var clickedBlock = FindBlock(id);
            if (clickedBlock.Kind == "Text")
            {
                Select(id);
                EditText(clickedBlock);
                e.Handled = true;
                return;
            }
            if (clickedBlock.Kind == "Image")
            {
                Select(id);
                EditImage(clickedBlock);
                e.Handled = true;
                return;
            }
        }
        Select(id);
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
        if (_dragId is Guid id)
        {
            var block = FindBlock(id);
            var before = _blockStart;
            var after = new Point(block.X, block.Y);
            if (before != after)
                _history.Record(new DelegateCommand("配置を移動",
                    () => SetBlockPosition(block, before.X, before.Y),
                    () => SetBlockPosition(block, after.X, after.Y)));
        }
        _dragId = null;
        if (sender is UIElement element) element.ReleaseMouseCapture();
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

    private static BitmapImage LoadImage(BlockModel block)
    {
        if (string.IsNullOrWhiteSpace(block.ImageBase64))
            throw new InvalidDataException("画像データがありません。");
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = new MemoryStream(Convert.FromBase64String(block.ImageBase64));
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private void EditImage(BlockModel block)
    {
        try
        {
            var bitmap = LoadImage(block);
            Int32Rect? initialCrop = null;
            if (block.CropX.HasValue && block.CropY.HasValue &&
                block.CropWidth.HasValue && block.CropHeight.HasValue &&
                block.CropWidth.Value > 0 && block.CropHeight.Value > 0)
                initialCrop = new Int32Rect(block.CropX.Value, block.CropY.Value, block.CropWidth.Value, block.CropHeight.Value);

            var editor = new ImageCropWindow(bitmap, block.Width, block.Height, initialCrop) { Owner = this };
            if (editor.ShowDialog() != true || editor.SelectedCrop is not Int32Rect crop) return;

            var before = (block.CropX, block.CropY, block.CropWidth, block.CropHeight);
            block.CropX = crop.X;
            block.CropY = crop.Y;
            block.CropWidth = crop.Width;
            block.CropHeight = crop.Height;
            var after = (block.CropX, block.CropY, block.CropWidth, block.CropHeight);
            _history.Record(new DelegateCommand("画像をトリミング",
                () => SetCrop(block, before), () => SetCrop(block, after)));
            RenderBlocks();
            Select(block.Id);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"画像トリミング編集を開けませんでした。\\n{ex.Message}",
                "画像編集エラー", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void EditText(BlockModel block)
    {
        var beforeXaml = block.RichTextXaml;
        var beforeText = block.Text;
        var editor = new TextEditorWindow(CreateFlowDocument(block)) { Owner = this };
        if (editor.ShowDialog() != true) return;

        var afterXaml = editor.RichTextXaml;
        var afterText = editor.PlainText;
        if (beforeXaml != afterXaml || beforeText != afterText)
        {
            block.RichTextXaml = afterXaml;
            block.Text = afterText;
            _history.Record(new DelegateCommand("テキストを編集",
                () => SetBlockText(block, beforeXaml, beforeText),
                () => SetBlockText(block, afterXaml, afterText),
                (beforeXaml.Length + afterXaml.Length) * 2L));
        }
        RenderBlocks();
    }

    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (_history.Undo()) RenderBlocks();
    }

    private void Redo_Click(object sender, RoutedEventArgs e)
    {
        if (_history.Redo()) RenderBlocks();
    }

    private void SetBlockPosition(BlockModel block, double x, double y)
    {
        block.X = x; block.Y = y;
        if (_views.TryGetValue(block.Id, out var view)) { Canvas.SetLeft(view, x); Canvas.SetTop(view, y); }
    }

    private void SetBlockSize(BlockModel block, double width, double height)
    {
        block.Width = width; block.Height = height;
        RenderBlocks();
    }

    private void SetBlockText(BlockModel block, string xaml, string text)
    {
        block.RichTextXaml = xaml; block.Text = text;
        RenderBlocks();
    }

    private static void SetCrop(BlockModel block, (int? X, int? Y, int? Width, int? Height) crop)
    {
        block.CropX = crop.X; block.CropY = crop.Y; block.CropWidth = crop.Width; block.CropHeight = crop.Height;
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
        try { Restore(File.ReadAllText(dialog.FileName)); _history.Clear(); StatusText.Text = "読み込みました"; }
        catch (Exception ex) { MessageBox.Show($"開けませんでした。\n{ex.Message}", "読み込みエラー", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void Portrait_Click(object sender, RoutedEventArgs e) => ChangeOrientation("Portrait");
    private void Landscape_Click(object sender, RoutedEventArgs e) => ChangeOrientation("Landscape");
    private void ChangeOrientation(string orientation)
    {
        if (_document.Orientation == orientation) return;
        var beforeOrientation = _document.Orientation;
        var beforePositions = _document.Blocks.ToDictionary(b => b.Id, b => (b.X, b.Y));
        _document.Orientation = orientation;
        SetPageSize();
        foreach (var block in _document.Blocks)
        {
            block.X = Math.Min(block.X, PageCanvas.Width - block.Width);
            block.Y = Math.Min(block.Y, PageCanvas.Height - block.Height);
        }
        var afterPositions = _document.Blocks.ToDictionary(b => b.Id, b => (b.X, b.Y));
        _history.Record(new DelegateCommand("用紙方向を変更",
            () => ApplyPageLayout(beforeOrientation, beforePositions),
            () => ApplyPageLayout(orientation, afterPositions)));
        RenderBlocks();
    }

    private void ApplyPageLayout(string orientation, Dictionary<Guid, (double X, double Y)> positions)
    {
        _document.Orientation = orientation;
        foreach (var block in _document.Blocks)
            if (positions.TryGetValue(block.Id, out var p)) { block.X = p.X; block.Y = p.Y; }
        SetPageSize();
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
            var block = FindBlock(id);
            var index = _document.Blocks.IndexOf(block);
            _document.Blocks.Remove(block); _selectedId = null;
            _history.Record(new DelegateCommand("オブジェクトを削除",
                () => _document.Blocks.Insert(Math.Clamp(index, 0, _document.Blocks.Count), block),
                () => _document.Blocks.Remove(block),
                (block.ImageBase64?.Length ?? 0) * sizeof(char) + (block.RichTextXaml?.Length ?? 0) * sizeof(char)));
            RenderBlocks(); e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    private bool IsTextEditing() => Keyboard.FocusedElement is TextBoxBase;
}
