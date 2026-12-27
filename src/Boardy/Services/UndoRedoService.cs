using System.Text.Json;
using Boardy.Models;

namespace Boardy.Services;

public sealed class UndoRedoService
{
    private readonly Stack<string> _undoStack = new();
    private readonly Stack<string> _redoStack = new();
    private const int MaxDepth = 60;

    public event EventHandler? StateChanged;

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;

    public void Clear()
    {
        _undoStack.Clear();
        _redoStack.Clear();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void PushSnapshot(BoardPage page)
    {
        var json = JsonSerializer.Serialize(page.Elements, BoardElement.CloneJsonOptions);
        if (_undoStack.Count > 0 && _undoStack.Peek() == json) return;
        _undoStack.Push(json);
        if (_undoStack.Count > MaxDepth)
        {
            var trimmed = _undoStack.Take(MaxDepth).Reverse().ToList();
            _undoStack.Clear();
            foreach (var item in trimmed) _undoStack.Push(item);
        }
        _redoStack.Clear();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool TryUndo(BoardPage page)
    {
        if (_undoStack.Count == 0) return false;
        var current = JsonSerializer.Serialize(page.Elements, BoardElement.CloneJsonOptions);
        _redoStack.Push(current);
        var prev = _undoStack.Pop();
        var elements = JsonSerializer.Deserialize<List<BoardElement>>(prev, BoardElement.CloneJsonOptions) ?? [];
        page.Elements = elements;
        page.ModifiedUtc = DateTime.UtcNow;
        StateChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool TryRedo(BoardPage page)
    {
        if (_redoStack.Count == 0) return false;
        var current = JsonSerializer.Serialize(page.Elements, BoardElement.CloneJsonOptions);
        _undoStack.Push(current);
        var next = _redoStack.Pop();
        var elements = JsonSerializer.Deserialize<List<BoardElement>>(next, BoardElement.CloneJsonOptions) ?? [];
        page.Elements = elements;
        page.ModifiedUtc = DateTime.UtcNow;
        StateChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }
}
