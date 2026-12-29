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

    /// <summary>目前所有復原與重做紀錄中的頁面。</summary>
    public IEnumerable<PdfPageModel> Pages => _undoStack.Concat(_redoStack).SelectMany(s => s.Pages);

    /// <summary>以指定函式改寫所有紀錄中的頁面（例如來源檔案改指向備份）。</summary>
    public void Transform(Func<PdfPageModel, PdfPageModel> transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        TransformStack(_undoStack, transform);
        TransformStack(_redoStack, transform);
    }

    private static void TransformStack(Stack<DocumentSnapshot> stack, Func<PdfPageModel, PdfPageModel> transform)
    {
        // ToArray 由頂端開始排列，反向推回即可維持原順序
        var items = stack.ToArray();
        stack.Clear();
        for (var i = items.Length - 1; i >= 0; i--)
        {
            stack.Push(DocumentSnapshot.FromImmutablePages(
                items[i].Pages.Select(transform).ToArray(),
                items[i].SelectedPageIndex));
        }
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
