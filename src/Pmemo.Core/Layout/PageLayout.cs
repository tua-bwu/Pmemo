// 役割: 紙面上のオブジェクトの重なり判定・押し出し・空き位置探索・最大サイズ計算。
// 画面に依存しない。オブジェクトの重なりは常に避ける、という仕様はここで担保する。
using Pmemo.Core.Models;

namespace Pmemo.Core.Layout;

public sealed class PageLayout
{
    private const double Epsilon = 0.01;
    private readonly IReadOnlyList<BlockModel> _blocks;

    public PageLayout(IReadOnlyList<BlockModel> blocks, double pageWidth, double pageHeight)
    {
        _blocks = blocks;
        PageWidth = pageWidth;
        PageHeight = pageHeight;
    }

    public double PageWidth { get; }
    public double PageHeight { get; }

    public static bool Overlap(BlockModel a, BlockModel b) =>
        a.X < b.X + b.Width - Epsilon &&
        a.X + a.Width > b.X + Epsilon &&
        a.Y < b.Y + b.Height - Epsilon &&
        a.Y + a.Height > b.Y + Epsilon;

    /// <summary>指定の矩形が、紙面内で、block 以外のどのオブジェクトとも重ならないか。</summary>
    public bool IsRectFree(BlockModel block, double x, double y, double width, double height)
    {
        if (x < -Epsilon || y < -Epsilon || x + width > PageWidth + Epsilon || y + height > PageHeight + Epsilon)
            return false;
        return _blocks
            .Where(other => other.Id != block.Id)
            .All(other => x + width <= other.X + Epsilon ||
                          other.X + other.Width <= x + Epsilon ||
                          y + height <= other.Y + Epsilon ||
                          other.Y + other.Height <= y + Epsilon);
    }

    /// <summary>希望位置に最も近い、重ならない位置。空きがなければ null。</summary>
    public PagePoint? FindNearestFreePosition(BlockModel block, double wantedX, double wantedY)
    {
        var maxX = Math.Max(0, PageWidth - block.Width);
        var maxY = Math.Max(0, PageHeight - block.Height);
        var xs = new HashSet<double> { 0, maxX, Math.Clamp(wantedX, 0, maxX) };
        var ys = new HashSet<double> { 0, maxY, Math.Clamp(wantedY, 0, maxY) };
        foreach (var other in _blocks.Where(o => o.Id != block.Id))
        {
            xs.Add(Math.Clamp(other.X - block.Width, 0, maxX));
            xs.Add(Math.Clamp(other.X + other.Width, 0, maxX));
            ys.Add(Math.Clamp(other.Y - block.Height, 0, maxY));
            ys.Add(Math.Clamp(other.Y + other.Height, 0, maxY));
        }

        var nearest = (from x in xs
                       from y in ys
                       where IsRectFree(block, x, y, block.Width, block.Height)
                       orderby Math.Pow(x - wantedX, 2) + Math.Pow(y - wantedY, 2)
                       select new PagePoint(x, y))
            .Select(point => (PagePoint?)point)
            .FirstOrDefault();
        if (nearest.HasValue) return nearest;

        return IsRectFree(block, block.X, block.Y, block.Width, block.Height)
            ? new PagePoint(block.X, block.Y)
            : null;
    }

    /// <summary>希望の大きさに最も近い、他のオブジェクトや紙面の外にはみ出さない大きさ。</summary>
    public PageSize FindLargestFreeSize(BlockModel block, double wantedWidth, double wantedHeight)
    {
        if (IsRectFree(block, block.X, block.Y, wantedWidth, wantedHeight))
            return new PageSize(wantedWidth, wantedHeight);

        double low = 0, high = 1;
        for (var i = 0; i < 24; i++)
        {
            var middle = (low + high) / 2;
            var width = block.Width + (wantedWidth - block.Width) * middle;
            var height = block.Height + (wantedHeight - block.Height) * middle;
            if (IsRectFree(block, block.X, block.Y, width, height)) low = middle;
            else high = middle;
        }
        return new PageSize(
            Math.Max(BlockDefaults.MinWidth, block.Width + (wantedWidth - block.Width) * low),
            Math.Max(BlockDefaults.MinHeight, block.Height + (wantedHeight - block.Height) * low));
    }

    /// <summary>サイズ変更。他のオブジェクトにぶつかる手前までに制限する。</summary>
    public void ResizeBlock(BlockModel block, double wantedWidth, double wantedHeight)
    {
        var size = FindLargestFreeSize(block,
            Math.Max(BlockDefaults.MinWidth, wantedWidth),
            Math.Max(BlockDefaults.MinHeight, wantedHeight));
        block.Width = size.Width;
        block.Height = size.Height;
    }

    /// <summary>
    /// ドラッグ中の移動。重なる相手は同じ方向に押し出す（連なっていれば順に押し出す）。
    /// 横と縦は別々に試す。押し出せない方向（紙面の端など）はその軸だけ取りやめ、もう一方の軸は動けるので、
    /// 端に当たっても壁に沿って滑るように動く。
    /// </summary>
    public void MoveBlock(BlockModel block, double wantedX, double wantedY)
    {
        wantedX = Math.Clamp(wantedX, 0, Math.Max(0, PageWidth - block.Width));
        wantedY = Math.Clamp(wantedY, 0, Math.Max(0, PageHeight - block.Height));
        TryMoveAxis(block, wantedX - block.X, horizontal: true);
        TryMoveAxis(block, wantedY - block.Y, horizontal: false);
    }

    // 1軸分の移動。押し出しに失敗したら、その軸の移動だけを元に戻す。
    private void TryMoveAxis(BlockModel block, double delta, bool horizontal)
    {
        if (Math.Abs(delta) < Epsilon) return;
        var original = _blocks.ToDictionary(b => b.Id, b => new PagePoint(b.X, b.Y));
        if (horizontal) block.X += delta;
        else block.Y += delta;
        if (Push(block, Math.Sign(delta), horizontal)) return;

        foreach (var item in _blocks)
        {
            var position = original[item.Id];
            item.X = position.X;
            item.Y = position.Y;
        }
    }

    /// <summary>
    /// 全オブジェクトを紙面内に収め、重ならないように並べ直す（用紙方向の変更や読み込み時）。
    /// 先頭から順に、希望位置に最も近い空きへ置く。空きがなければ位置はそのまま。
    /// </summary>
    public void ArrangeWithoutOverlap()
    {
        var placed = new List<BlockModel>();
        var placedLayout = new PageLayout(placed, PageWidth, PageHeight);
        foreach (var block in _blocks)
        {
            block.Width = Math.Clamp(block.Width, BlockDefaults.MinWidth, Math.Max(BlockDefaults.MinWidth, PageWidth));
            block.Height = Math.Clamp(block.Height, BlockDefaults.MinHeight, Math.Max(BlockDefaults.MinHeight, PageHeight));
            if (placedLayout.FindNearestFreePosition(block, block.X, block.Y) is { } position)
            {
                block.X = position.X;
                block.Y = position.Y;
            }
            placed.Add(block);
        }
    }

    // moving と重なる相手を、移動方向へ重ならなくなるまで押し出す。押し出された相手がさらに別の相手と
    // 重なれば、それも続けて押し出す。押し出しは常に同じ向きに進むので、必ず終わる。
    // 紙面の外へ出る相手がいれば false（呼び出し側で元に戻す）。
    private bool Push(BlockModel mover, int direction, bool horizontal)
    {
        var pending = new Stack<BlockModel>();
        pending.Push(mover);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            var blockers = _blocks
                .Where(other => other.Id != current.Id && other.Id != mover.Id && Overlap(current, other))
                .ToList();
            foreach (var other in blockers)
            {
                if (horizontal)
                    other.X = direction > 0 ? current.X + current.Width : current.X - other.Width;
                else
                    other.Y = direction > 0 ? current.Y + current.Height : current.Y - other.Height;

                if (other.X < -Epsilon || other.Y < -Epsilon ||
                    other.X + other.Width > PageWidth + Epsilon ||
                    other.Y + other.Height > PageHeight + Epsilon)
                    return false;
                pending.Push(other);
            }
        }
        return true;
    }
}
