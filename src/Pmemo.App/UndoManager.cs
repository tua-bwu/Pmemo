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
    private readonly Stack<IUndoableCommand> _redo = new();
    private long _historyBytes;

    public void Record(IUndoableCommand command)
    {
        _redo.Clear();
        _undo.AddLast(command);
        _historyBytes += command.EstimatedBytes;
        while (_undo.Count > MaxCommands || _historyBytes > MaxHistoryBytes)
        {
            var oldest = _undo.First;
            if (oldest is null) break;
            _historyBytes -= oldest.Value.EstimatedBytes;
            _undo.RemoveFirst();
        }
    }

    public bool Undo()
    {
        if (_undo.Last is null) return false;
        var command = _undo.Last.Value;
        _undo.RemoveLast();
        command.Undo();
        _historyBytes -= command.EstimatedBytes;
        _redo.Push(command);
        return true;
    }

    public bool Redo()
    {
        if (_redo.Count == 0) return false;
        var command = _redo.Pop();
        command.Redo();
        _undo.AddLast(command);
        _historyBytes += command.EstimatedBytes;
        while (_undo.Count > MaxCommands || _historyBytes > MaxHistoryBytes)
        {
            var oldest = _undo.First;
            if (oldest is null) break;
            _historyBytes -= oldest.Value.EstimatedBytes;
            _undo.RemoveFirst();
        }
        return true;
    }

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        _historyBytes = 0;
    }
}
