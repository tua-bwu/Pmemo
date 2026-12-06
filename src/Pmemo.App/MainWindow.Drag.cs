// 役割: メイン画面での、オブジェクトのドラッグ移動・ダブルクリック編集・サイズ変更のつまみ。
// 重なり判定や押し出しの計算は PageLayout（Pmemo.Core）に任せ、ここでは画面の反映だけを行う。
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Pmemo.Core;
using Pmemo.Core.Models;

namespace Pmemo.App;

public partial class MainWindow
{
    private Point _dragStart;
    private Point _blockStart;
    private Dictionary<Guid, PagePoint>? _positionsBeforeDrag;
    private Guid? _dragId;
    private PageSize? _resizeStart;

    private void Block_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement element || element.Tag is not Guid id) return;
        var block = FindBlock(id);
        Select(id);

        if (e.ClickCount == 2)
        {
            if (block.Kind == BlockKind.Text) EditText(block);
            else EditImage(block);
            e.Handled = true;
            return;
        }

        _dragId = id;
        _dragStart = e.GetPosition(PageCanvas);
        _blockStart = new Point(block.X, block.Y);
        _positionsBeforeDrag = _editor.SnapshotPositions();
        element.CaptureMouse();
        e.Handled = true;
    }

    private void Block_MouseMove(object sender, MouseEventArgs e)
    {
        if (_dragId is not Guid id || e.LeftButton != MouseButtonState.Pressed) return;
        var point = e.GetPosition(PageCanvas);
        _editor.Layout.MoveBlock(FindBlock(id),
            _blockStart.X + point.X - _dragStart.X,
            _blockStart.Y + point.Y - _dragStart.Y);

        // 押し出された他のオブジェクトも含めて位置を反映する
        foreach (var item in Document.Blocks)
            if (_views.TryGetValue(item.Id, out var view))
            {
                Canvas.SetLeft(view, item.X);
                Canvas.SetTop(view, item.Y);
            }
    }

    private void Block_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_positionsBeforeDrag is not null) _editor.RecordMove(_positionsBeforeDrag);
        _positionsBeforeDrag = null;
        _dragId = null;
        if (sender is UIElement element) element.ReleaseMouseCapture();
    }

    // 右下のつまみ。他のオブジェクトにぶつかる手前までサイズを変えられる。
    private Thumb CreateResizeHandle(BlockModel block, Border border)
    {
        var handle = new Thumb
        {
            Width = 10, Height = 10, Cursor = Cursors.SizeNWSE,
            Background = Brushes.White, BorderBrush = AccentBrush, BorderThickness = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, -6, -6), ToolTip = "ドラッグしてサイズ変更"
        };
        handle.DragStarted += (_, _) => _resizeStart = new PageSize(block.Width, block.Height);
        handle.DragDelta += (_, args) =>
        {
            _editor.Layout.ResizeBlock(block, block.Width + args.HorizontalChange, block.Height + args.VerticalChange);
            border.Width = block.Width;
            border.Height = block.Height;
        };
        handle.DragCompleted += (_, _) =>
        {
            if (_resizeStart is { } before) _editor.RecordResize(block, before);
            _resizeStart = null;
        };
        return handle;
    }
}
