// 役割: 写真の表示範囲（トリミング）を、枠を固定したまま画像の移動と拡大縮小で調整するダイアログ。
// 枠と画像の位置・拡大率からトリミング範囲を求める計算は、Pmemo.Core の CropMath に集約している。
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Pmemo.Core.Imaging;
using Pmemo.Core.Models;

namespace Pmemo.App;

/// <summary>元画像を保持し、固定サイズの枠でトリミング範囲を編集するウィンドウ。</summary>
public sealed class ImageCropWindow : Window
{
    private const double CanvasMargin = 48;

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
        _frameWidth = Math.Max(BlockDefaults.MinWidth, frameWidth);
        _frameHeight = Math.Max(BlockDefaults.MinHeight, frameHeight);

        // 保存済みのトリミング範囲（なければ左上起点）が枠いっぱいに見える状態から始める
        var crop = CropMath.Normalize(initialCrop?.ToPixelRect() ?? TopLeftCrop(), source.PixelWidth, source.PixelHeight);
        _scale = CropMath.ScaleFor(crop, _frameWidth, _frameHeight);
        var renderedWidth = source.PixelWidth * _scale;
        var renderedHeight = source.PixelHeight * _scale;
        _canvasWidth = Math.Max(_frameWidth, renderedWidth) + CanvasMargin * 2;
        _canvasHeight = Math.Max(_frameHeight, renderedHeight) + CanvasMargin * 2;
        _frameLeft = (_canvasWidth - _frameWidth) / 2;
        _frameTop = (_canvasHeight - _frameHeight) / 2;
        _imageLeft = _frameLeft + _frameWidth / 2 - (crop.X + crop.Width / 2.0) * _scale;
        _imageTop = _frameTop + _frameHeight / 2 - (crop.Y + crop.Height / 2.0) * _scale;

        ConfigureWindow();

        _canvas = new Canvas { Width = _canvasWidth, Height = _canvasHeight, Background = Brushes.Transparent, ClipToBounds = true };
        _image = new Image
        {
            Source = source, Width = renderedWidth, Height = renderedHeight,
            Stretch = Stretch.Fill, IsHitTestVisible = true
        };
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.NearestNeighbor);
        Canvas.SetLeft(_image, _imageLeft);
        Canvas.SetTop(_image, _imageTop);
        _canvas.Children.Add(_image);
        // 画像だけをスクロール領域に置き、白枠と周囲の暗幕は表示領域側に重ねる。
        // これにより画像のドラッグ・拡大縮小・スクロール中も白枠は画面上の中央に固定される。
        _scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = new SolidColorBrush(Color.FromRgb(30, 32, 36)),
            CanContentScroll = false,
            Content = _canvas
        };
        Content = BuildLayout();

        _canvas.PreviewMouseLeftButtonDown += CanvasDown;
        _canvas.PreviewMouseMove += CanvasMove;
        _canvas.PreviewMouseLeftButtonUp += CanvasUp;
        PreviewMouseWheel += Wheel;
        // Loaded直後はスクロールバーの表示状態によってViewportサイズが
        // まだ確定していない場合がある。サイズ確定後に枠の中心へ合わせる。
        Loaded += (_, _) => QueueFrameAlignment();
        _scroll.SizeChanged += (_, _) => QueueFrameAlignment();
    }

    // ---- 画面の組み立て ----

    private void ConfigureWindow()
    {
        Title = "画像トリミング編集";
        FontFamily = new FontFamily("Yu Gothic UI");
        FontSize = 15;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.CanResize;
        MinWidth = 520; MinHeight = 360;
        Width = Math.Min(1200, Math.Max(520, _canvasWidth + 24));
        Height = Math.Min(850, Math.Max(360, _canvasHeight + 100));
        Background = new SolidColorBrush(Color.FromRgb(42, 45, 50));
    }

    private DockPanel BuildLayout()
    {
        var root = new DockPanel();
        root.Children.Add(BuildFooter());
        var editorArea = new Grid();
        editorArea.Children.Add(_scroll);
        editorArea.Children.Add(BuildOverlay());
        root.Children.Add(editorArea);
        return root;
    }

    private DockPanel BuildFooter()
    {
        var footer = new DockPanel { LastChildFill = true, Margin = new Thickness(12), Height = 44 };
        DockPanel.SetDock(footer, Dock.Bottom);

        var reset = new Button { Content = "位置をリセット", MinWidth = 112, Margin = new Thickness(6, 0, 0, 0) };
        reset.Click += (_, _) => ResetImagePosition();
        var cancel = new Button { Content = "キャンセル", MinWidth = 92, Margin = new Thickness(6, 0, 0, 0) };
        cancel.Click += (_, _) => DialogResult = false;
        var ok = new Button
        {
            Content = "OK", MinWidth = 92, IsDefault = true, Margin = new Thickness(6, 0, 0, 0),
            Style = (Style)Application.Current.FindResource("PrimaryButton")
        };
        ok.Click += (_, _) => { SelectedCrop = GetCrop().ToInt32Rect(); DialogResult = true; };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(reset);
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        DockPanel.SetDock(buttons, Dock.Right);
        footer.Children.Add(buttons);
        footer.Children.Add(new TextBlock
        {
            Text = "画像をドラッグして移動、マウスホイールで拡大・縮小します。",
            Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center
        });
        return footer;
    }

    // 中央に白枠（トリミング枠）を置き、その外側を暗くする。マウス操作は下の画像に通す。
    private Grid BuildOverlay()
    {
        var overlay = new Grid { IsHitTestVisible = false };
        overlay.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        overlay.RowDefinitions.Add(new RowDefinition { Height = new GridLength(_frameHeight) });
        overlay.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        overlay.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        overlay.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(_frameWidth) });
        overlay.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        void AddShade(int row, int column)
        {
            var shade = new Border { Background = new SolidColorBrush(Color.FromArgb(155, 0, 0, 0)) };
            Grid.SetRow(shade, row);
            Grid.SetColumn(shade, column);
            overlay.Children.Add(shade);
        }
        for (var row = 0; row < 3; row++)
            for (var column = 0; column < 3; column++)
                if (row != 1 || column != 1) AddShade(row, column);

        var frame = new Border
        {
            BorderBrush = Brushes.White, BorderThickness = new Thickness(2),
            Background = Brushes.Transparent, IsHitTestVisible = false
        };
        Grid.SetRow(frame, 1);
        Grid.SetColumn(frame, 1);
        overlay.Children.Add(frame);
        return overlay;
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

    // ---- 画像の移動と拡大縮小 ----

    private PixelRect TopLeftCrop() =>
        CropMath.TopLeftCrop(_source.PixelWidth, _source.PixelHeight, _frameWidth, _frameHeight);

    private void ResetImagePosition()
    {
        _scale = CropMath.ScaleFor(TopLeftCrop(), _frameWidth, _frameHeight);
        _imageLeft = _frameLeft;
        _imageTop = _frameTop;
        ApplyScale();
        UpdateImage();
    }

    private void ApplyScale()
    {
        _image.Width = _source.PixelWidth * _scale;
        _image.Height = _source.PixelHeight * _scale;
    }

    private void CanvasDown(object sender, MouseButtonEventArgs e)
    {
        _dragging = true;
        _dragPoint = e.GetPosition(_canvas);
        _dragLeft = _imageLeft;
        _dragTop = _imageTop;
        _canvas.CaptureMouse();
        e.Handled = true;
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
        _dragging = false;
        _canvas.ReleaseMouseCapture();
    }

    private void Wheel(object sender, MouseWheelEventArgs e)
    {
        // 拡大縮小の基準はマウス位置ではなく白枠の中心に固定する。
        // これにより、操作中にトリミング対象が枠内で不必要に移動しない。
        var anchor = new Point(_frameLeft + _frameWidth / 2, _frameTop + _frameHeight / 2);
        var min = CropMath.MinScale(_source.PixelWidth, _source.PixelHeight, _frameWidth, _frameHeight);
        var step = e.Delta > 0 ? CropMath.WheelStep : 1 / CropMath.WheelStep;
        var next = Math.Clamp(_scale * step, min, min * CropMath.MaxZoomFactor);
        if (Math.Abs(next - _scale) < 0.000001) return;
        var sx = (anchor.X - _imageLeft) / _scale;
        var sy = (anchor.Y - _imageTop) / _scale;
        _scale = next;
        _imageLeft = anchor.X - sx * _scale;
        _imageTop = anchor.Y - sy * _scale;
        ApplyScale();
        UpdateImage();
        e.Handled = true;
    }

    // トリミング枠が画像の外へ出ないよう、画像位置を制限して反映する。
    private void UpdateImage()
    {
        _imageLeft = CropMath.ClampImagePosition(_imageLeft, _frameLeft, _frameWidth, _image.Width);
        _imageTop = CropMath.ClampImagePosition(_imageTop, _frameTop, _frameHeight, _image.Height);
        Canvas.SetLeft(_image, _imageLeft);
        Canvas.SetTop(_image, _imageTop);
    }

    private PixelRect GetCrop() =>
        CropMath.FromView(_source.PixelWidth, _source.PixelHeight, _frameWidth, _frameHeight,
            _scale, _frameLeft - _imageLeft, _frameTop - _imageTop);
}
