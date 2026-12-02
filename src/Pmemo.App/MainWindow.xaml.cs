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
    private readonly Dictionary<Guid, int> _caretOffsets = new();
    private readonly Dictionary<Guid, UndoManager> _textHistories = new();
    private Guid? _selectedId;

    public MainWindow()
    {
        InitializeComponent();
        SetPageSize();
        StatusText.Text = "配置オブジェクトを選択して移動・編集できます";
        RenderBlocks();
    }

    private void SetPageSize()
    {
        var portrait = _document.Orientation == "Portrait";
        var width = portrait ? A4Width : A4Height;
        var height = portrait ? A4Height : A4Width;
        PortraitButton.IsChecked = portrait;
        LandscapeButton.IsChecked = !portrait;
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
            var bitmap = LoadImageBytes(bytes);
            var scale = Math.Min(260 / (double)bitmap.PixelWidth, 190 / (double)bitmap.PixelHeight);
            var block = new BlockModel
            {
                Kind = "Image", Width = bitmap.PixelWidth * scale, Height = bitmap.PixelHeight * scale,
                ImageBase64 = Convert.ToBase64String(bytes), Text = ""
            };
            if (!TryPlace(block, 30, 30)) return;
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
        var block = new BlockModel { Width = 260, Height = 110, Text = "", FontSize = 10.5 * 96.0 / 72.0 };
        if (!TryPlace(block, 40, 40)) return;
        _document.Blocks.Add(block);
        _history.Record(new DelegateCommand("テキストを追加", () => _document.Blocks.Remove(block), () => _document.Blocks.Add(block)));
        RenderBlocks();
        Select(block.Id);
        EditText(block);
    }

    // 重ならない位置を探して配置する。空きがなければ案内を出して false を返す。
    private bool TryPlace(BlockModel block, double wantedX, double wantedY)
    {
        try
        {
            var position = FindNearestFreePosition(block, wantedX, wantedY);
            block.X = position.X;
            block.Y = position.Y;
            return true;
        }
        catch (InvalidOperationException)
        {
            MessageBox.Show("紙面に配置できる空き領域がありません。", "配置できません", MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }
    }

    private void RenderBlocks()
    {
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
        InfoText.Text = $"{(_document.Orientation == "Portrait" ? "A4 縦" : "A4 横")}　{_document.Blocks.Count}個のオブジェクト";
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
                var stretch = Stretch.UniformToFill;
                if (GetCrop(block) is { } crop &&
                    crop.X >= 0 && crop.Y >= 0 &&
                    crop.X + crop.Width <= bitmap.PixelWidth && crop.Y + crop.Height <= bitmap.PixelHeight)
                {
                    var cropped = new CroppedBitmap(bitmap, crop);
                    cropped.Freeze();
                    displaySource = cropped;
                }
                imageAspectRatio = displaySource.PixelWidth / (double)displaySource.PixelHeight;
                grid.Children.Add(new Image { Stretch = stretch, Source = displaySource });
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

        double? imageAspectRatio = null;
        var resize = new Thumb
        {
            Width = 10, Height = 10, Cursor = Cursors.SizeNWSE,
            Background = Brushes.White, BorderBrush = AccentBrush, BorderThickness = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, -6, -6), ToolTip = "ドラッグしてサイズ変更"
        };
        resize.DragStarted += (_, _) => _resizeStart = (block.Width, block.Height);
        resize.DragDelta += (_, args) =>
        {
            double wantedWidth;
            double wantedHeight;
            if (imageAspectRatio is double ratio && ratio > 0)
            {
                // 画像は縦横比を維持し、トリミング画像全体が表示される形でサイズ変更する。
                var widthChange = Math.Abs(args.HorizontalChange / Math.Max(1, block.Width));
                var heightChange = Math.Abs(args.VerticalChange / Math.Max(1, block.Height));
                wantedWidth = widthChange >= heightChange
                    ? block.Width + args.HorizontalChange
                    : (block.Height + args.VerticalChange) * ratio;
                wantedWidth = Math.Max(Math.Max(45, 35 * ratio), wantedWidth);
                wantedHeight = wantedWidth / ratio;
            }
            else
            {
                wantedWidth = Math.Max(45, block.Width + args.HorizontalChange);
                wantedHeight = Math.Max(35, block.Height + args.VerticalChange);
            }

            var size = FindLargestFreeSize(block, wantedWidth, wantedHeight);
            block.Width = size.Width;
            block.Height = size.Height;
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
        ApplySelection(border, block.Id == _selectedId);
        return border;
    }

    private static readonly Brush AccentBrush = CreateFrozenBrush(0x25, 0x63, 0xC9);
    private static readonly Brush OutlineBrush = CreateFrozenBrush(145, 155, 168);

    private static Brush CreateFrozenBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    // 選択中のオブジェクトだけ、青い枠とサイズ変更のつまみを表示する。
    private static void ApplySelection(Border border, bool selected)
    {
        border.BorderBrush = selected ? AccentBrush : OutlineBrush;
        border.BorderThickness = new Thickness(selected ? 2 : 1);
        if (border.Child is Grid grid && grid.Children.OfType<Thumb>().FirstOrDefault() is { } handle)
            handle.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
    }

    // 保存されたトリミング範囲。未設定または不正なら null。
    private static Int32Rect? GetCrop(BlockModel block) =>
        block.CropX is int x && block.CropY is int y &&
        block.CropWidth is int width and > 0 && block.CropHeight is int height and > 0
            ? new Int32Rect(x, y, width, height)
            : null;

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
        var wantedX = Math.Clamp(_blockStart.X + point.X - _dragStart.X, 0, Math.Max(0, PageCanvas.Width - block.Width));
        var wantedY = Math.Clamp(_blockStart.Y + point.Y - _dragStart.Y, 0, Math.Max(0, PageCanvas.Height - block.Height));
        var dx = wantedX - block.X;
        var dy = wantedY - block.Y;
        if (Math.Abs(dx) < 0.01 && Math.Abs(dy) < 0.01) return;

        var original = _document.Blocks.ToDictionary(b => b.Id, b => new Point(b.X, b.Y));
        var moved = true;
        if (Math.Abs(dx) >= 0.01)
        {
            block.X += dx;
            moved = PushOverlappingBlocks(block, dx, horizontal: true, new HashSet<Guid> { block.Id });
        }
        if (moved && Math.Abs(dy) >= 0.01)
        {
            block.Y += dy;
            moved = PushOverlappingBlocks(block, dy, horizontal: false, new HashSet<Guid> { block.Id });
        }
        if (!moved)
        {
            foreach (var item in _document.Blocks)
            {
                var position = original[item.Id];
                item.X = position.X;
                item.Y = position.Y;
            }
        }

        foreach (var item in _document.Blocks)
            if (_views.TryGetValue(item.Id, out var itemView))
            {
                Canvas.SetLeft(itemView, item.X);
                Canvas.SetTop(itemView, item.Y);
            }
    }

    // 1軸ずつ処理し、押し出し対象を同じ軸・同じ方向に限定する。
    // 斜めドラッグでも横移動と縦移動を分離するため、別方向への飛びを防ぐ。
    private bool PushOverlappingBlocks(BlockModel moving, double delta, bool horizontal, HashSet<Guid> visited)
    {
        if (Math.Abs(delta) < 0.01) return true;
        var direction = Math.Sign(delta);
        var blockers = _document.Blocks
            .Where(other => other.Id != moving.Id && RectanglesOverlap(moving, other))
            .OrderBy(other => horizontal
                ? direction > 0 ? other.X : -other.X
                : direction > 0 ? other.Y : -other.Y)
            .ToList();

        foreach (var other in blockers)
        {
            if (!visited.Add(other.Id)) return false;
            var push = horizontal
                ? direction > 0 ? moving.X + moving.Width - other.X : moving.X - (other.X + other.Width)
                : direction > 0 ? moving.Y + moving.Height - other.Y : moving.Y - (other.Y + other.Height);
            if (horizontal) other.X += push;
            else other.Y += push;

            if (other.X < 0 || other.Y < 0 ||
                other.X + other.Width > PageCanvas.Width ||
                other.Y + other.Height > PageCanvas.Height)
                return false;

            if (!PushOverlappingBlocks(other, push, horizontal, visited))
                return false;
        }
        return true;
    }

    private static bool RectanglesOverlap(BlockModel a, BlockModel b) =>
        a.X < b.X + b.Width - 0.01 &&
        a.X + a.Width > b.X + 0.01 &&
        a.Y < b.Y + b.Height - 0.01 &&
        a.Y + a.Height > b.Y + 0.01;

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
                ApplySelection(border, block.Id == id);
        var selected = _document.Blocks.FirstOrDefault(b => b.Id == id);
        StatusText.Text = selected is null ? "" : selected.Kind == "Image" ? "画像オブジェクトを選択中" : "テキストオブジェクトを選択中（ダブルクリックで編集）";
    }

    private BlockModel FindBlock(Guid id) => _document.Blocks.First(b => b.Id == id);

    private static BitmapImage LoadImageBytes(byte[] bytes)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = new MemoryStream(bytes);
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private static BitmapImage LoadImage(BlockModel block)
    {
        if (string.IsNullOrWhiteSpace(block.ImageBase64))
            throw new InvalidDataException("画像データがありません。");
        return LoadImageBytes(Convert.FromBase64String(block.ImageBase64));
    }

    private void EditImage(BlockModel block)
    {
        try
        {
            var bitmap = LoadImage(block);
            var editor = new ImageCropWindow(bitmap, block.Width, block.Height, GetCrop(block)) { Owner = this };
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
            MessageBox.Show($"画像トリミング編集を開けませんでした。\n{ex.Message}",
                "画像編集エラー", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void EditText(BlockModel block)
    {
        if (!_textHistories.TryGetValue(block.Id, out var textHistory))
            _textHistories[block.Id] = textHistory = new UndoManager();
        var editor = new TextEditorWindow(CreateFlowDocument(block), block, textHistory,
            _caretOffsets.GetValueOrDefault(block.Id, int.MaxValue)) { Owner = this };
        var accepted = editor.ShowDialog() == true;
        _caretOffsets[block.Id] = editor.CaretOffset;
        if (!accepted) return;
        block.RichTextXaml = editor.RichTextXaml;
        block.Text = editor.PlainText;
        RenderBlocks();
    }

    private void Undo_Click(object sender, RoutedEventArgs e) => StepHistory(undo: true);
    private void Redo_Click(object sender, RoutedEventArgs e) => StepHistory(undo: false);

    private void StepHistory(bool undo)
    {
        if (undo ? _history.Undo() : _history.Redo()) RenderBlocks();
    }

    private void ArrangeBlocksWithoutOverlap()
    {
        var blocks = _document.Blocks.ToList();
        _document.Blocks.Clear();
        foreach (var block in blocks)
        {
            block.Width = Math.Clamp(block.Width, 45, PageCanvas.Width);
            block.Height = Math.Clamp(block.Height, 35, PageCanvas.Height);
            var position = FindNearestFreePosition(block, block.X, block.Y);
            block.X = position.X;
            block.Y = position.Y;
            _document.Blocks.Add(block);
        }
    }

    private bool IsRectFree(BlockModel block, double x, double y, double width, double height)
    {
        const double epsilon = 0.01;
        if (x < -epsilon || y < -epsilon || x + width > PageCanvas.Width + epsilon || y + height > PageCanvas.Height + epsilon)
            return false;
        return _document.Blocks.Where(other => other.Id != block.Id).All(other =>
            x + width <= other.X + epsilon || other.X + other.Width <= x + epsilon ||
            y + height <= other.Y + epsilon || other.Y + other.Height <= y + epsilon);
    }

    private Point FindNearestFreePosition(BlockModel block, double wantedX, double wantedY)
    {
        var xs = new HashSet<double> { 0, Math.Max(0, PageCanvas.Width - block.Width),
            Math.Clamp(wantedX, 0, Math.Max(0, PageCanvas.Width - block.Width)) };
        var ys = new HashSet<double> { 0, Math.Max(0, PageCanvas.Height - block.Height),
            Math.Clamp(wantedY, 0, Math.Max(0, PageCanvas.Height - block.Height)) };
        foreach (var other in _document.Blocks.Where(other => other.Id != block.Id))
        {
            xs.Add(Math.Clamp(other.X - block.Width, 0, Math.Max(0, PageCanvas.Width - block.Width)));
            xs.Add(Math.Clamp(other.X + other.Width, 0, Math.Max(0, PageCanvas.Width - block.Width)));
            ys.Add(Math.Clamp(other.Y - block.Height, 0, Math.Max(0, PageCanvas.Height - block.Height)));
            ys.Add(Math.Clamp(other.Y + other.Height, 0, Math.Max(0, PageCanvas.Height - block.Height)));
        }

        var candidates = from x in xs from y in ys
                         where IsRectFree(block, x, y, block.Width, block.Height)
                         orderby Math.Pow(x - wantedX, 2) + Math.Pow(y - wantedY, 2)
                         select new Point(x, y);
        var nearest = candidates.Select(point => (Point?)point).FirstOrDefault();
        if (nearest.HasValue) return nearest.Value;
        if (IsRectFree(block, block.X, block.Y, block.Width, block.Height))
            return new Point(block.X, block.Y);
        throw new InvalidOperationException("紙面に重ならず配置できる空き領域がありません。");
    }

    private (double Width, double Height) FindLargestFreeSize(BlockModel block, double wantedWidth, double wantedHeight)
    {
        if (IsRectFree(block, block.X, block.Y, wantedWidth, wantedHeight))
            return (wantedWidth, wantedHeight);

        var low = 0.0;
        var high = 1.0;
        for (var i = 0; i < 24; i++)
        {
            var factor = (low + high) / 2;
            var width = block.Width + (wantedWidth - block.Width) * factor;
            var height = block.Height + (wantedHeight - block.Height) * factor;
            if (IsRectFree(block, block.X, block.Y, width, height)) low = factor;
            else high = factor;
        }
        return (Math.Max(45, block.Width + (wantedWidth - block.Width) * low),
                Math.Max(35, block.Height + (wantedHeight - block.Height) * low));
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
        _textHistories.Clear();
        _caretOffsets.Clear();
        _selectedId = null;
        SetPageSize();
        ArrangeBlocksWithoutOverlap();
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
        ArrangeBlocksWithoutOverlap();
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
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Z) { StepHistory(undo: true); e.Handled = true; }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Y) { StepHistory(undo: false); e.Handled = true; }
        else if (e.Key == Key.Delete && _selectedId is Guid id)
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
