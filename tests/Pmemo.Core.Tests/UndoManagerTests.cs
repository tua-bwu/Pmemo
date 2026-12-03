using Pmemo.Core.History;
using Xunit;

namespace Pmemo.Core.Tests;

public class UndoManagerTests
{
    [Fact]
    public void UndoAndRedo_RunCommandsInOrder()
    {
        var log = new List<string>();
        var history = new UndoManager();
        history.Record(new DelegateCommand("a", () => log.Add("undo a"), () => log.Add("redo a")));
        history.Record(new DelegateCommand("b", () => log.Add("undo b"), () => log.Add("redo b")));

        history.Undo();
        history.Undo();
        history.Redo();

        Assert.Equal(new[] { "undo b", "undo a", "redo a" }, log);
    }

    [Fact]
    public void Undo_ReturnsFalseWhenNothingToUndo()
    {
        Assert.False(new UndoManager().Undo());
        Assert.False(new UndoManager().Redo());
    }

    [Fact]
    public void Record_DiscardsRedoHistory()
    {
        var history = new UndoManager();
        history.Record(new DelegateCommand("a", () => { }, () => { }));
        history.Undo();
        Assert.Equal(1, history.RedoCount);

        history.Record(new DelegateCommand("b", () => { }, () => { }));
        Assert.Equal(0, history.RedoCount);
        Assert.Equal(1, history.UndoCount);
    }

    [Fact]
    public void Record_DropsOldestCommandsBeyondLimit()
    {
        var history = new UndoManager();
        for (var i = 0; i < 600; i++)
            history.Record(new DelegateCommand("c", () => { }, () => { }));
        Assert.Equal(500, history.UndoCount);
    }

    [Fact]
    public void Clear_RemovesEverything()
    {
        var history = new UndoManager();
        history.Record(new DelegateCommand("a", () => { }, () => { }));
        history.Clear();
        Assert.Equal(0, history.UndoCount);
        Assert.False(history.Undo());
    }
}
