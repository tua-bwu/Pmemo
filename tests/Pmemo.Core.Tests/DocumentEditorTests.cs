using Pmemo.Core;
using Pmemo.Core.Editing;
using Pmemo.Core.Imaging;
using Pmemo.Core.Layout;
using Pmemo.Core.Models;
using Xunit;

namespace Pmemo.Core.Tests;

public class DocumentEditorTests
{
    private static BlockModel Block(double x, double y, double width = 100, double height = 100) =>
        new() { X = x, Y = y, Width = width, Height = height };

    [Fact]
    public void AddBlock_UndoRemovesAndRedoRestores()
    {
        var editor = new DocumentEditor();
        var block = Block(0, 0);
        editor.AddBlock(block);
        Assert.Single(editor.Document.Blocks);

        Assert.True(editor.Undo());
        Assert.Empty(editor.Document.Blocks);
        Assert.True(editor.Redo());
        Assert.Single(editor.Document.Blocks);
    }

    [Fact]
    public void RemoveBlock_UndoRestoresAtOriginalIndex()
    {
        var editor = new DocumentEditor();
        BlockModel[] blocks = [Block(0, 0), Block(200, 0), Block(400, 0)];
        foreach (var block in blocks) editor.Document.Blocks.Add(block);

        editor.RemoveBlock(blocks[1]);
        Assert.Equal(2, editor.Document.Blocks.Count);
        editor.Undo();
        Assert.Equal(blocks, editor.Document.Blocks);
    }

    [Fact]
    public void RecordMove_IsIgnoredWhenBlockDidNotMove()
    {
        var editor = new DocumentEditor();
        editor.Document.Blocks.Add(Block(10, 10));
        editor.RecordMove(editor.SnapshotPositions());
        Assert.Equal(0, editor.History.UndoCount);
    }

    [Fact]
    public void RecordMove_UndoReturnsToPreviousPosition()
    {
        var editor = new DocumentEditor();
        var block = Block(10, 10);
        var neighbor = Block(200, 10);
        editor.Document.Blocks.Add(block);
        editor.Document.Blocks.Add(neighbor);
        var before = editor.SnapshotPositions();
        neighbor.X = 260; // 押し出された相手も一緒に元へ戻る
        block.X = 50;
        editor.RecordMove(before);
        editor.Undo();
        Assert.Equal(10, block.X);
        Assert.Equal(200, neighbor.X);
        editor.Redo();
        Assert.Equal(50, block.X);
        Assert.Equal(260, neighbor.X);
    }

    [Fact]
    public void RecordResize_UndoReturnsToPreviousSize()
    {
        var editor = new DocumentEditor();
        var block = Block(0, 0);
        block.Width = 300;
        editor.RecordResize(block, new PageSize(100, 100));
        editor.Undo();
        Assert.Equal(100, block.Width);
    }

    [Fact]
    public void SetCrop_UndoRestoresPreviousCrop()
    {
        var editor = new DocumentEditor();
        var block = Block(0, 0);
        editor.SetCrop(block, new PixelRect(1, 2, 3, 4));
        Assert.Equal(new PixelRect(1, 2, 3, 4), block.Crop);
        editor.Undo();
        Assert.Null(block.Crop);
    }

    [Fact]
    public void ChangeOrientation_UndoRestoresOrientationAndPositions()
    {
        var editor = new DocumentEditor();
        var block = Block(600, 1000);
        editor.AddBlock(block);

        editor.ChangeOrientation(PageOrientation.Landscape);
        Assert.Equal(PageOrientation.Landscape, editor.Document.Orientation);
        Assert.True(block.Y + block.Height <= Units.A4Width + 0.01);

        editor.Undo();
        Assert.Equal(PageOrientation.Portrait, editor.Document.Orientation);
        Assert.Equal(600, block.X);
        Assert.Equal(1000, block.Y);

        editor.Redo();
        Assert.Equal(PageOrientation.Landscape, editor.Document.Orientation);
    }

    [Fact]
    public void Load_ClearsHistoryAndResolvesOverlap()
    {
        var editor = new DocumentEditor();
        editor.AddBlock(Block(0, 0));

        var loaded = new DocumentModel { Blocks = [Block(0, 0), Block(0, 0)] };
        editor.Load(loaded);

        Assert.Equal(0, editor.History.UndoCount);
        Assert.False(PageLayout.Overlap(loaded.Blocks[0], loaded.Blocks[1]));
    }
}
