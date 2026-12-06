using Pmemo.Core;
using Pmemo.Core.Layout;
using Pmemo.Core.Models;
using Xunit;

namespace Pmemo.Core.Tests;

public class PageLayoutTests
{
    private static BlockModel Block(double x, double y, double width = 100, double height = 100) =>
        new() { X = x, Y = y, Width = width, Height = height };

    [Fact]
    public void Overlap_TouchingEdgesAreNotOverlap()
    {
        Assert.False(PageLayout.Overlap(Block(0, 0), Block(100, 0)));
        Assert.True(PageLayout.Overlap(Block(0, 0), Block(99, 0)));
    }

    [Fact]
    public void MoveBlock_PushesNeighborInSameDirection()
    {
        var a = Block(0, 0);
        var b = Block(100, 0);
        new PageLayout([a, b], 1000, 1000).MoveBlock(a, 50, 0);
        Assert.Equal(50, a.X);
        Assert.Equal(150, b.X);
    }

    [Fact]
    public void MoveBlock_RollsBackWhenNeighborWouldLeavePage()
    {
        var a = Block(0, 0);
        var b = Block(100, 0);
        new PageLayout([a, b], 200, 1000).MoveBlock(a, 50, 0);
        Assert.Equal(0, a.X);
        Assert.Equal(100, b.X);
    }

    [Fact]
    public void MoveBlock_PushesTwoNeighborsSideBySide()
    {
        var a = Block(0, 0);
        var b = Block(100, 0, 100, 60);
        var c = Block(100, 60, 100, 60);
        new PageLayout([a, b, c], 1000, 1000).MoveBlock(a, 50, 0);
        Assert.Equal(50, a.X);
        Assert.Equal(150, b.X);
        Assert.Equal(150, c.X);
    }

    [Fact]
    public void MoveBlock_PushesChainOfNeighbors()
    {
        var a = Block(0, 0);
        var b = Block(100, 0);
        var c = Block(200, 0);
        new PageLayout([a, b, c], 1000, 1000).MoveBlock(a, 50, 0);
        Assert.Equal(150, b.X);
        Assert.Equal(250, c.X);
    }

    [Fact]
    public void MoveBlock_SlidesAlongWallWhenOneAxisIsBlocked()
    {
        var a = Block(0, 0);
        var b = Block(100, 0);
        // 横は押し出せない（紙面の幅が足りない）が、縦には動ける
        new PageLayout([a, b], 200, 1000).MoveBlock(a, 50, 300);
        Assert.Equal(0, a.X);
        Assert.Equal(300, a.Y);
        Assert.Equal(100, b.X);
    }

    [Fact]
    public void MoveBlock_KeepsBlockInsidePage()
    {
        var a = Block(0, 0);
        new PageLayout([a], 1000, 1000).MoveBlock(a, -50, 5000);
        Assert.Equal(0, a.X);
        Assert.Equal(900, a.Y);
    }

    [Fact]
    public void FindNearestFreePosition_ReturnsClosestFreeSpot()
    {
        var existing = Block(0, 0, 200, 200);
        var moving = Block(0, 0);
        var position = new PageLayout([existing], 500, 500).FindNearestFreePosition(moving, 10, 20);
        Assert.Equal(new PagePoint(10, 200), position);
    }

    [Fact]
    public void FindNearestFreePosition_ReturnsNullWhenPageIsFull()
    {
        var existing = Block(0, 0);
        var moving = Block(0, 0);
        Assert.Null(new PageLayout([existing], 100, 100).FindNearestFreePosition(moving, 0, 0));
    }

    [Fact]
    public void FindLargestFreeSize_StopsAtNeighbor()
    {
        var block = Block(0, 0);
        var neighbor = Block(300, 0);
        var size = new PageLayout([block, neighbor], 1000, 1000).FindLargestFreeSize(block, 500, 100);
        Assert.InRange(size.Width, 299.9, 300.02);
        Assert.Equal(100, size.Height, 6);
    }

    [Fact]
    public void ResizeBlock_EnforcesMinimumSize()
    {
        var block = Block(0, 0);
        new PageLayout([block], 1000, 1000).ResizeBlock(block, 10, 10);
        Assert.Equal(BlockDefaults.MinWidth, block.Width);
        Assert.Equal(BlockDefaults.MinHeight, block.Height);
    }

    [Fact]
    public void ArrangeWithoutOverlap_SeparatesOverlappingBlocks()
    {
        var a = Block(0, 0);
        var b = Block(0, 0);
        new PageLayout([a, b], 500, 500).ArrangeWithoutOverlap();
        Assert.False(PageLayout.Overlap(a, b));
        Assert.True(b.X >= 0 && b.Y >= 0 && b.X + b.Width <= 500 && b.Y + b.Height <= 500);
    }

    [Fact]
    public void ArrangeWithoutOverlap_ShrinksOversizedBlockToPage()
    {
        var block = Block(0, 0, 5000, 5000);
        new PageLayout([block], 400, 300).ArrangeWithoutOverlap();
        Assert.Equal(400, block.Width);
        Assert.Equal(300, block.Height);
    }
}
