namespace Pmemo.App;

internal interface IUndoableCommand
{
    string Name { get; }
    long EstimatedBytes { get; }
    void Undo();
    void Redo();
}

internal sealed class DelegateCommand : IUndoableCommand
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

internal sealed class UndoManager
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
            var oldest = _undo.First ?? _redo.First;
            if (oldest is null) break;
            _historyBytes -= oldest.Value.EstimatedBytes;
            if (ReferenceEquals(oldest.List, _undo)) _undo.RemoveFirst();
            else _redo.RemoveFirst();
        }
    }
}
