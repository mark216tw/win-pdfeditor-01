using Com.Mark.SimplePdfEditor.Models;

namespace Com.Mark.SimplePdfEditor.Services;

public sealed class UndoRedoManager
{
    private readonly Stack<DocumentSnapshot> _undoStack = new();
    private readonly Stack<DocumentSnapshot> _redoStack = new();
    private readonly int _maxHistoryDepth;

    public UndoRedoManager(int maxHistoryDepth = 50)
    {
        _maxHistoryDepth = Math.Max(1, maxHistoryDepth);
    }

    public bool CanUndo => _undoStack.Count > 0;

    public bool CanRedo => _redoStack.Count > 0;

    public void Record(DocumentSnapshot beforeState)
    {
        _undoStack.Push(beforeState);
        _redoStack.Clear();

        if (_undoStack.Count > _maxHistoryDepth)
        {
            TrimUndoStack();
        }
    }

    public DocumentSnapshot? Undo(DocumentSnapshot currentState)
    {
        if (!CanUndo)
        {
            return null;
        }

        _redoStack.Push(currentState);
        return _undoStack.Pop();
    }

    public DocumentSnapshot? Redo(DocumentSnapshot currentState)
    {
        if (!CanRedo)
        {
            return null;
        }

        _undoStack.Push(currentState);
        return _redoStack.Pop();
    }

    public void Clear()
    {
        _undoStack.Clear();
        _redoStack.Clear();
    }

    private void TrimUndoStack()
    {
        var items = _undoStack.ToArray();
        _undoStack.Clear();
        for (var i = Math.Min(items.Length, _maxHistoryDepth) - 1; i >= 0; i--)
        {
            _undoStack.Push(items[i]);
        }
    }
}
