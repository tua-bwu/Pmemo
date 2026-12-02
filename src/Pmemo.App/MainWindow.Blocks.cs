// 役割: メイン画面の、紙面上のオブジェクト（写真・文章）の表示と選択枠。
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Pmemo.Core.Imaging;
using Pmemo.Core.Models;

namespace Pmemo.App;

public partial class MainWindow
{
    private static readonly Brush AccentBrush = CreateFrozenBrush(0x25, 0x63, 0xC9);
    private static readonly Brush OutlineBrush = CreateFrozenBrush(145, 155, 168);
    private static readonly Brush TextBackground = CreateFrozenBrush(255, 255, 250);

    private void RenderBlocks()
    {
        PageCanvas.Children.Clear();
        _views.Clear();
        foreach (var block in Document.Blocks)
        {
            var view = CreateBlockView(block);
            _views[block.Id] = view;
            PageCanvas.Children.Add(view);
            Canvas.SetLeft(view, block.X);
            Canvas.SetTop(view, block.Y);
        }
        var orientation = Document.Orientation == PageOrientation.Portrait ? "A4 縦" : "A4 横";
        InfoText.Text = $"{orientation}　{Document.Blocks.Count}個のオブジェクト";
        if (_selectedId is Guid id) Select(id);
    }

    private Border CreateBlockView(BlockModel block)
    {
        var content = new Grid();
        content.Children.Add(block.Kind == BlockKind.Image && block.ImageBase64 is not null
            ? CreateImageContent(block)
            : CreateTextContent(block));

        var border = new Border
        {
            Width = block.Width, Height = block.Height,
            Background = block.Kind == BlockKind.Image ? Brushes.WhiteSmoke : TextBackground,
            Tag = block.Id,
            Child = content
        };
        border.MouseLeftButtonDown += Block_MouseLeftButtonDown;
        border.MouseMove += Block_MouseMove;
        border.MouseLeftButtonUp += Block_MouseLeftButtonUp;

        content.Children.Add(CreateResizeHandle(block, border));
        ApplySelection(border, block.Id == _selectedId);
        return border;
    }

    private static UIElement CreateImageContent(BlockModel block)
    {
        try
        {
            var bitmap = ImageLoader.FromBlock(block);
            BitmapSource source = bitmap;
            if (block.Crop is { } crop && CropMath.IsInside(crop, bitmap.PixelWidth, bitmap.PixelHeight))
            {
                var cropped = new CroppedBitmap(bitmap, crop.ToInt32Rect());
                cropped.Freeze();
                source = cropped;
            }
            return new Image { Stretch = Stretch.UniformToFill, Source = source };
        }
        catch
        {
            return new TextBlock
            {
                Text = "画像を表示できません",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }
    }

    private static UIElement CreateTextContent(BlockModel block) =>
        new FlowDocumentScrollViewer
        {
            Document = RichTextCodec.CreateDocument(block.RichTextXaml, block.Text),
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            IsToolBarVisible = false,
            Background = Brushes.Transparent,
            Padding = new Thickness(7),
            Focusable = false
        };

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

    private void Select(Guid id)
    {
        _selectedId = id;
        foreach (var block in Document.Blocks)
            if (_views.TryGetValue(block.Id, out var view) && view is Border border)
                ApplySelection(border, block.Id == id);
        var selected = Document.Blocks.FirstOrDefault(b => b.Id == id);
        StatusText.Text = selected is null ? ""
            : selected.Kind == BlockKind.Image ? "画像オブジェクトを選択中"
            : "テキストオブジェクトを選択中（ダブルクリックで編集）";
    }

    private BlockModel FindBlock(Guid id) => Document.Blocks.First(b => b.Id == id);
}
