// 役割: 操作履歴（元に戻す／やり直し）。画面に依存しない。
namespace Pmemo.Core.History;

public interface IUndoableCommand
{
    string Name { get; }
    long EstimatedBytes { get; }
    void Undo();
    void Redo();
}

public sealed class DelegateCommand : IUndoableCommand
{
    private readonly Action _undo;
    private readonly Action _redo;

    public DelegateCommand(string name, Action undo, Action redo, long estimatedBytes = 128)
    {
        Name = name;
        _undo = undo;
        _redo = redo;
        EstimatedBytes = Math.Max(0, estimatedBytes);
    }

    public string Name { get; }
    public long EstimatedBytes { get; }
    public void Undo() => _undo();
    public void Redo() => _redo();
}

public sealed class UndoManager
{
    private const int MaxCommands = 500;
    private const long MaxHistoryBytes = 32 * 1024 * 1024;
    private readonly LinkedList<IUndoableCommand> _undo = new();
    private readonly LinkedList<IUndoableCommand> _redo = new();
    private long _historyBytes;

    public void Record(IUndoableCommand command)
    {
        foreach (var redoCommand in _redo) _historyBytes -= redoCommand.EstimatedBytes;
        _redo.Clear();
        _undo.AddLast(command);
        _historyBytes += command.EstimatedBytes;
        TrimHistory();
    }

    /// <summary>直近に記録した（まだ元に戻していない）操作。</summary>
    public IUndoableCommand? LastCommand => _undo.Last?.Value;

    /// <summary>直近の操作を、まとめ直した操作に置き換える（連続入力を1回の操作にするため）。</summary>
    public void ReplaceLast(IUndoableCommand command)
    {
        if (_undo.Last is null) { Record(command); return; }
        _historyBytes -= _undo.Last.Value.EstimatedBytes;
        _undo.RemoveLast();
        _undo.AddLast(command);
        _historyBytes += command.EstimatedBytes;
        TrimHistory();
    }

    public int UndoCount => _undo.Count;
    public int RedoCount => _redo.Count;

    public bool Undo()
    {
        if (_undo.Last is null) return false;
        var command = _undo.Last.Value;
        _undo.RemoveLast();
        command.Undo();
        _redo.AddLast(command);
        return true;
    }

    public bool Redo()
    {
        if (_redo.Last is null) return false;
        var command = _redo.Last.Value;
        _redo.RemoveLast();
        command.Redo();
        _undo.AddLast(command);
        return true;
    }

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        _historyBytes = 0;
    }

    private void TrimHistory()
    {
        while (_undo.Count + _redo.Count > MaxCommands || _historyBytes > MaxHistoryBytes)
        {
            if (_undo.First is { } oldestUndo)
            {
                _historyBytes -= oldestUndo.Value.EstimatedBytes;
                _undo.RemoveFirst();
            }
            else
            {
                // Undo側が空ならRedo履歴は連続した操作列なので、一部だけ残すと順序が壊れる。
                _redo.Clear();
                _historyBytes = 0;
            }
        }
    }
}
