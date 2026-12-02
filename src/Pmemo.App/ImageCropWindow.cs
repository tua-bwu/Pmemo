using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Pmemo.App;

/// <summary>元画像を保持し、固定サイズの枠でトリミング範囲を編集するウィンドウ。</summary>
public sealed class ImageCropWindow : Window
{
    private readonly BitmapSource _source;
    private readonly double _frameWidth, _frameHeight;
    private readonly Canvas _canvas;
    private readonly Image _image;
    private readonly ScrollViewer _scroll;
    private readonly double _canvasWidth, _canvasHeight, _frameLeft, _frameTop;
    private double _scale, _imageLeft, _imageTop;
    private Point _dragPoint;
    private double _dragLeft, _dragTop;
    private bool _dragging;

    public Int32Rect? SelectedCrop { get; private set; }

    public ImageCropWindow(BitmapSource source, double frameWidth, double frameHeight, Int32Rect? initialCrop = null)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        if (source.PixelWidth < 1 || source.PixelHeight < 1) throw new ArgumentException("画像サイズが不正です。", nameof(source));
        _frameWidth = Math.Max(45, frameWidth);
        _frameHeight = Math.Max(35, frameHeight);

        var crop = Normalize(initialCrop ?? TopLeftCrop(), source.PixelWidth, source.PixelHeight);
        _scale = Math.Max(_frameWidth / crop.Width, _frameHeight / crop.Height);
        var renderedW = source.PixelWidth * _scale;
        var renderedH = source.PixelHeight * _scale;
        const double margin = 48;
        _canvasWidth = Math.Max(_frameWidth, renderedW) + margin * 2;
        _canvasHeight = Math.Max(_frameHeight, renderedH) + margin * 2;
        _frameLeft = (_canvasWidth - _frameWidth) / 2;
        _frameTop = (_canvasHeight - _frameHeight) / 2;
        _imageLeft = _frameLeft + _frameWidth / 2 - (crop.X + crop.Width / 2.0) * _scale;
        _imageTop = _frameTop + _frameHeight / 2 - (crop.Y + crop.Height / 2.0) * _scale;

        Title = "画像トリミング編集";
        FontFamily = new FontFamily("Yu Gothic UI");
        FontSize = 15;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.CanResize;
        MinWidth = 520; MinHeight = 360;
        Width = Math.Min(1200, Math.Max(520, _canvasWidth + 24));
        Height = Math.Min(850, Math.Max(360, _canvasHeight + 100));
        Background = new SolidColorBrush(Color.FromRgb(42, 45, 50));

        var root = new DockPanel();
        var footer = new DockPanel { LastChildFill = true, Margin = new Thickness(12), Height = 44 };
        DockPanel.SetDock(footer, Dock.Bottom);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "キャンセル", MinWidth = 92, Margin = new Thickness(6, 0, 0, 0) };
        cancel.Click += (_, _) => DialogResult = false;
        var ok = new Button { Content = "OK", MinWidth = 92, IsDefault = true, Margin = new Thickness(6, 0, 0, 0), Style = (Style)Application.Current.FindResource("PrimaryButton") };
        ok.Click += (_, _) => { SelectedCrop = GetCrop(); DialogResult = SelectedCrop.HasValue; };
        var reset = new Button { Content = "位置をリセット", MinWidth = 112, Margin = new Thickness(6, 0, 0, 0) };
        reset.Click += (_, _) => ResetImagePosition();
        buttons.Children.Add(reset); buttons.Children.Add(cancel); buttons.Children.Add(ok);
        DockPanel.SetDock(buttons, Dock.Right);
        footer.Children.Add(buttons);
        footer.Children.Add(new TextBlock
        {
            Text = "画像をドラッグして移動、マウスホイールで拡大・縮小します。",
            Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center
        });
        root.Children.Add(footer);

        _scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = new SolidColorBrush(Color.FromRgb(30, 32, 36)),
            CanContentScroll = false
        };
        _canvas = new Canvas { Width = _canvasWidth, Height = _canvasHeight, Background = Brushes.Transparent, ClipToBounds = true };
        _image = new Image
        {
            Source = source, Width = renderedW, Height = renderedH,
            Stretch = Stretch.Fill, IsHitTestVisible = true
        };
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.NearestNeighbor);
        Canvas.SetLeft(_image, _imageLeft); Canvas.SetTop(_image, _imageTop);
        _canvas.Children.Add(_image);
        // 画像だけをスクロール領域に置き、白枠と周囲の暗幕は表示領域側に重ねる。
        // これにより画像のドラッグ・拡大縮小・スクロール中も白枠は画面上の中央に固定される。
        _scroll.Content = _canvas;

        var editorArea = new Grid();
        editorArea.Children.Add(_scroll);

        var overlay = new Grid { IsHitTestVisible = false };
        overlay.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        overlay.RowDefinitions.Add(new RowDefinition { Height = new GridLength(_frameHeight) });
        overlay.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        overlay.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        overlay.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(_frameWidth) });
        overlay.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        void AddOverlayShade(int row, int column)
        {
            var shade = new Border { Background = new SolidColorBrush(Color.FromArgb(155, 0, 0, 0)) };
            Grid.SetRow(shade, row);
            Grid.SetColumn(shade, column);
            overlay.Children.Add(shade);
        }
        AddOverlayShade(0, 0); AddOverlayShade(0, 1); AddOverlayShade(0, 2);
        AddOverlayShade(1, 0); AddOverlayShade(1, 2);
        AddOverlayShade(2, 0); AddOverlayShade(2, 1); AddOverlayShade(2, 2);

        var frame = new Border
        {
            BorderBrush = Brushes.White, BorderThickness = new Thickness(2),
            Background = Brushes.Transparent, IsHitTestVisible = false
        };
        Grid.SetRow(frame, 1);
        Grid.SetColumn(frame, 1);
        overlay.Children.Add(frame);

        editorArea.Children.Add(overlay);
        root.Children.Add(editorArea);
        Content = root;

        _canvas.PreviewMouseLeftButtonDown += CanvasDown;
        _canvas.PreviewMouseMove += CanvasMove;
        _canvas.PreviewMouseLeftButtonUp += CanvasUp;
        PreviewMouseWheel += Wheel;
        // Loaded直後はスクロールバーの表示状態によってViewportサイズが
        // まだ確定していない場合がある。サイズ確定後に枠の中心へ合わせる。
        Loaded += (_, _) => QueueFrameAlignment();
        _scroll.SizeChanged += (_, _) => QueueFrameAlignment();
    }

    private void QueueFrameAlignment()
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (!_scroll.IsLoaded) return;
            _scroll.UpdateLayout();
            var horizontal = Math.Max(0, _frameLeft + _frameWidth / 2 - _scroll.ViewportWidth / 2);
            var vertical = Math.Max(0, _frameTop + _frameHeight / 2 - _scroll.ViewportHeight / 2);
            _scroll.ScrollToHorizontalOffset(horizontal);
            _scroll.ScrollToVerticalOffset(vertical);
        }));
    }

    private Int32Rect TopLeftCrop()
    {
        var ratio = _frameWidth / _frameHeight;
        var sourceRatio = (double)_source.PixelWidth / _source.PixelHeight;
        if (sourceRatio > ratio)
        {
            var width = Math.Max(1, (int)Math.Round(_source.PixelHeight * ratio));
            return new Int32Rect(0, 0, width, _source.PixelHeight);
        }
        var height = Math.Max(1, (int)Math.Round(_source.PixelWidth / ratio));
        return new Int32Rect(0, 0, _source.PixelWidth, height);
    }

    private void ResetImagePosition()
    {
        var crop = TopLeftCrop();
        _scale = Math.Max(_frameWidth / crop.Width, _frameHeight / crop.Height);
        _imageLeft = _frameLeft;
        _imageTop = _frameTop;
        _image.Width = _source.PixelWidth * _scale;
        _image.Height = _source.PixelHeight * _scale;
        UpdateImage();
    }

    private static Int32Rect Normalize(Int32Rect r, int w, int h)
    {
        var x = Math.Clamp(r.X, 0, w - 1);
        var y = Math.Clamp(r.Y, 0, h - 1);
        return new Int32Rect(x, y, Math.Clamp(r.Width, 1, w - x), Math.Clamp(r.Height, 1, h - y));
    }

    private void AddShade(double left, double top, double width, double height)
    {
        if (width <= 0 || height <= 0) return;
        var rect = new Rectangle
        {
            Width = width, Height = height,
            Fill = new SolidColorBrush(Color.FromArgb(155, 0, 0, 0)),
            IsHitTestVisible = false
        };
        Canvas.SetLeft(rect, left); Canvas.SetTop(rect, top);
        Panel.SetZIndex(rect, 10); _canvas.Children.Add(rect);
    }

    private void CanvasDown(object sender, MouseButtonEventArgs e)
    {
        _dragging = true; _dragPoint = e.GetPosition(_canvas);
        _dragLeft = _imageLeft; _dragTop = _imageTop;
        _canvas.CaptureMouse(); e.Handled = true;
    }

    private void CanvasMove(object sender, MouseEventArgs e)
    {
        if (!_dragging || e.LeftButton != MouseButtonState.Pressed) return;
        var p = e.GetPosition(_canvas);
        _imageLeft = _dragLeft + p.X - _dragPoint.X;
        _imageTop = _dragTop + p.Y - _dragPoint.Y;
        UpdateImage();
    }

    private void CanvasUp(object sender, MouseButtonEventArgs e)
    {
        _dragging = false; _canvas.ReleaseMouseCapture();
    }

    private void Wheel(object sender, MouseWheelEventArgs e)
    {
        // 拡大縮小の基準はマウス位置ではなく白枠の中心に固定する。
        // これにより、操作中にトリミング対象が枠内で不必要に移動しない。
        var anchor = new Point(_frameLeft + _frameWidth / 2, _frameTop + _frameHeight / 2);
        var min = Math.Max(_frameWidth / _source.PixelWidth, _frameHeight / _source.PixelHeight);
        var next = Math.Clamp(_scale * (e.Delta > 0 ? 1.12 : 1 / 1.12), min, min * 30);
        if (Math.Abs(next - _scale) < 0.000001) return;
        var sx = (anchor.X - _imageLeft) / _scale;
        var sy = (anchor.Y - _imageTop) / _scale;
        _scale = next;
        _imageLeft = anchor.X - sx * _scale;
        _imageTop = anchor.Y - sy * _scale;
        _image.Width = _source.PixelWidth * _scale;
        _image.Height = _source.PixelHeight * _scale;
        UpdateImage(); e.Handled = true;
    }

    private void UpdateImage()
    {
        // トリミング枠が画像の外へ出ないよう、画像位置を制限する。
        // 浮動小数点の丸め誤差で画像寸法が枠より極小量小さくなる場合がある。
        // その場合も Clamp の最小値が最大値を超えないよう、境界を正規化する。
        var minLeft = Math.Min(_frameLeft, _frameLeft + _frameWidth - _image.Width);
        var maxLeft = _frameLeft;
        var minTop = Math.Min(_frameTop, _frameTop + _frameHeight - _image.Height);
        var maxTop = _frameTop;
        _imageLeft = Math.Clamp(_imageLeft, minLeft, maxLeft);
        _imageTop = Math.Clamp(_imageTop, minTop, maxTop);
        Canvas.SetLeft(_image, _imageLeft);
        Canvas.SetTop(_image, _imageTop);
    }

    private Int32Rect? GetCrop()
    {
        var x = (_frameLeft - _imageLeft) / _scale;
        var y = (_frameTop - _imageTop) / _scale;
        var w = _frameWidth / _scale;
        var h = _frameHeight / _scale;
        var left = Math.Clamp((int)Math.Floor(x), 0, _source.PixelWidth - 1);
        var top = Math.Clamp((int)Math.Floor(y), 0, _source.PixelHeight - 1);
        var right = Math.Clamp((int)Math.Ceiling(x + w), left + 1, _source.PixelWidth);
        var bottom = Math.Clamp((int)Math.Ceiling(y + h), top + 1, _source.PixelHeight);
        var cw = right - left; var ch = bottom - top;
        var ratio = _frameWidth / _frameHeight;
        if ((double)cw / ch > ratio) cw = Math.Max(1, (int)Math.Floor(ch * ratio));
        else ch = Math.Max(1, (int)Math.Floor(cw / ratio));
        cw = Math.Min(cw, _source.PixelWidth - left);
        ch = Math.Min(ch, _source.PixelHeight - top);
        return new Int32Rect(left, top, Math.Max(1, cw), Math.Max(1, ch));
    }
}
