// 役割: 写真の表示範囲（トリミング）を、白枠を固定したまま画像の移動と拡大縮小で調整するダイアログ。
// スクロール領域は使わない。白枠は常に表示領域の中央にあり、画像の位置は「白枠の左上を原点」とした座標で持つ。
// そのため、ウィンドウの大きさに関係なく、画面上の白枠と計算上の枠は必ず一致する。
// 枠と画像の位置・拡大率からトリミング範囲を求める計算は、Pmemo.Core の CropMath に集約している。
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Pmemo.Core.Imaging;
using Pmemo.Core.Models;

namespace Pmemo.App;

/// <summary>元画像を保持し、固定サイズの枠でトリミング範囲を編集するウィンドウ。</summary>
public sealed class ImageCropWindow : Window
{
    private const double WindowMargin = 80;
    private const double FooterHeight = 68;

    private readonly BitmapSource _source;
    private readonly double _frameWidth, _frameHeight;
    private readonly Grid _editorArea;
    private readonly Image _image;
    private double _scale;
    // 画像の左上の位置。白枠の左上を原点とした座標（DIP）。
    private double _imageLeft, _imageTop;
    private Point _dragStart;
    private double _dragLeft, _dragTop;
    private bool _dragging;

    public Int32Rect? SelectedCrop { get; private set; }

    public ImageCropWindow(BitmapSource source, double frameWidth, double frameHeight, Int32Rect? initialCrop = null)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        if (source.PixelWidth < 1 || source.PixelHeight < 1) throw new ArgumentException("画像サイズが不正です。", nameof(source));
        _frameWidth = Math.Max(BlockDefaults.MinWidth, frameWidth);
        _frameHeight = Math.Max(BlockDefaults.MinHeight, frameHeight);

        // 保存済みのトリミング範囲（なければ左上起点）の中心が、枠の中心に来る状態から始める
        var crop = CropMath.Normalize(initialCrop?.ToPixelRect() ?? TopLeftCrop(), source.PixelWidth, source.PixelHeight);
        _scale = CropMath.ScaleFor(crop, _frameWidth, _frameHeight);
        _imageLeft = _frameWidth / 2 - (crop.X + crop.Width / 2.0) * _scale;
        _imageTop = _frameHeight / 2 - (crop.Y + crop.Height / 2.0) * _scale;

        _image = new Image { Source = source, Stretch = Stretch.Fill, IsHitTestVisible = false };
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.NearestNeighbor);
        _editorArea = BuildEditorArea();

        ConfigureWindow();
        var root = new DockPanel();
        root.Children.Add(BuildFooter());
        root.Children.Add(_editorArea);
        Content = root;

        ApplyScale();
        UpdateImage();
        _editorArea.MouseLeftButtonDown += DragStart;
        _editorArea.MouseMove += DragMove;
        _editorArea.MouseLeftButtonUp += DragEnd;
        PreviewMouseWheel += Wheel;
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
        // 白枠が表示領域に収まる大きさで開く（画面の作業領域を超えない）
        var work = SystemParameters.WorkArea;
        Width = Math.Min(work.Width, Math.Max(MinWidth, _frameWidth + WindowMargin * 2 + 16));
        Height = Math.Min(work.Height, Math.Max(MinHeight, _frameHeight + WindowMargin * 2 + FooterHeight + 40));
        Background = new SolidColorBrush(Color.FromRgb(42, 45, 50));
    }

    // 暗い背景の上に、枠と同じ大きさの領域（画像を置く）を中央に置き、その上に暗幕と白枠を重ねる。
    private Grid BuildEditorArea()
    {
        var area = new Grid { Background = new SolidColorBrush(Color.FromRgb(30, 32, 36)), ClipToBounds = true };

        // 原点が白枠の左上。画像はこの領域からはみ出して描かれ、表示領域の端で切られる。
        var frameHost = new Canvas
        {
            Width = _frameWidth, Height = _frameHeight,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            ClipToBounds = false, IsHitTestVisible = false
        };
        frameHost.Children.Add(_image);
        area.Children.Add(frameHost);
        area.Children.Add(BuildOverlay());
        return area;
    }

    // 中央に白枠（トリミング枠）を置き、その外側を暗くする。マウス操作は下に通す。
    private Grid BuildOverlay()
    {
        var overlay = new Grid { IsHitTestVisible = false };
        overlay.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        overlay.RowDefinitions.Add(new RowDefinition { Height = new GridLength(_frameHeight) });
        overlay.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        overlay.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        overlay.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(_frameWidth) });
        overlay.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        for (var row = 0; row < 3; row++)
            for (var column = 0; column < 3; column++)
            {
                if (row == 1 && column == 1) continue;
                var shade = new Border { Background = new SolidColorBrush(Color.FromArgb(155, 0, 0, 0)) };
                Grid.SetRow(shade, row);
                Grid.SetColumn(shade, column);
                overlay.Children.Add(shade);
            }

        var frame = new Border { BorderBrush = Brushes.White, BorderThickness = new Thickness(2) };
        Grid.SetRow(frame, 1);
        Grid.SetColumn(frame, 1);
        overlay.Children.Add(frame);
        return overlay;
    }

    private DockPanel BuildFooter()
    {
        var footer = new DockPanel { LastChildFill = true, Margin = new Thickness(12), Height = 44 };
        DockPanel.SetDock(footer, Dock.Bottom);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(MakeButton("縮小", 72, () => ZoomBy(1 / CropMath.WheelStep)));
        buttons.Children.Add(MakeButton("拡大", 72, () => ZoomBy(CropMath.WheelStep)));
        buttons.Children.Add(MakeButton("位置をリセット", 112, ResetImagePosition));
        buttons.Children.Add(MakeButton("キャンセル", 92, () => DialogResult = false));
        var ok = MakeButton("OK", 92, () => { SelectedCrop = GetCrop().ToInt32Rect(); DialogResult = true; });
        ok.IsDefault = true;
        ok.Style = (Style)Application.Current.FindResource("PrimaryButton");
        buttons.Children.Add(ok);
        DockPanel.SetDock(buttons, Dock.Right);
        footer.Children.Add(buttons);
        footer.Children.Add(new TextBlock
        {
            Text = "画像をドラッグして移動、ホイールまたはボタンで拡大・縮小します。",
            Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        return footer;
    }

    private static Button MakeButton(string text, double minWidth, Action onClick)
    {
        var button = new Button { Content = text, MinWidth = minWidth, Margin = new Thickness(6, 0, 0, 0) };
        button.Click += (_, _) => onClick();
        return button;
    }

    // ---- 画像の移動と拡大縮小 ----

    private PixelRect TopLeftCrop() =>
        CropMath.TopLeftCrop(_source.PixelWidth, _source.PixelHeight, _frameWidth, _frameHeight);

    private void ResetImagePosition()
    {
        _scale = CropMath.ScaleFor(TopLeftCrop(), _frameWidth, _frameHeight);
        _imageLeft = 0;
        _imageTop = 0;
        ApplyScale();
        UpdateImage();
    }

    private void ApplyScale()
    {
        _image.Width = _source.PixelWidth * _scale;
        _image.Height = _source.PixelHeight * _scale;
    }

    private void DragStart(object sender, MouseButtonEventArgs e)
    {
        _dragging = true;
        _dragStart = e.GetPosition(_editorArea);
        _dragLeft = _imageLeft;
        _dragTop = _imageTop;
        _editorArea.CaptureMouse();
        e.Handled = true;
    }

    private void DragMove(object sender, MouseEventArgs e)
    {
        if (!_dragging || e.LeftButton != MouseButtonState.Pressed) return;
        var p = e.GetPosition(_editorArea);
        _imageLeft = _dragLeft + p.X - _dragStart.X;
        _imageTop = _dragTop + p.Y - _dragStart.Y;
        UpdateImage();
    }

    private void DragEnd(object sender, MouseButtonEventArgs e)
    {
        _dragging = false;
        _editorArea.ReleaseMouseCapture();
    }

    private void Wheel(object sender, MouseWheelEventArgs e)
    {
        ZoomBy(e.Delta > 0 ? CropMath.WheelStep : 1 / CropMath.WheelStep);
        e.Handled = true;
    }

    // 拡大縮小の基準は白枠の中心。操作中にトリミング対象が枠内で不必要に動かない。
    private void ZoomBy(double step)
    {
        var min = CropMath.MinScale(_source.PixelWidth, _source.PixelHeight, _frameWidth, _frameHeight);
        var next = Math.Clamp(_scale * step, min, min * CropMath.MaxZoomFactor);
        if (Math.Abs(next - _scale) < 0.000001) return;
        var anchorX = _frameWidth / 2;
        var anchorY = _frameHeight / 2;
        var sx = (anchorX - _imageLeft) / _scale;
        var sy = (anchorY - _imageTop) / _scale;
        _scale = next;
        _imageLeft = anchorX - sx * _scale;
        _imageTop = anchorY - sy * _scale;
        ApplyScale();
        UpdateImage();
    }

    // 白枠が画像の外へ出ないよう、画像位置を制限して反映する。
    private void UpdateImage()
    {
        _imageLeft = CropMath.ClampImagePosition(_imageLeft, 0, _frameWidth, _image.Width);
        _imageTop = CropMath.ClampImagePosition(_imageTop, 0, _frameHeight, _image.Height);
        Canvas.SetLeft(_image, _imageLeft);
        Canvas.SetTop(_image, _imageTop);
    }

    private PixelRect GetCrop() =>
        CropMath.FromView(_source.PixelWidth, _source.PixelHeight, _frameWidth, _frameHeight,
            _scale, -_imageLeft, -_imageTop);
}
