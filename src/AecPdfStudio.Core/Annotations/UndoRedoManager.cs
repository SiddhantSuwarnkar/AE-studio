using AecPdfStudio.Core.Models;

namespace AecPdfStudio.Core.Annotations;

public interface IUndoableCommand
{
    string Description { get; }
    void Execute();
    void Undo();
}

/// <summary>
/// Manages per-document Undo/Redo stacks for annotation and layer operations.
/// </summary>
public sealed class UndoRedoManager
{
    private readonly Stack<IUndoableCommand> _undoStack = new();
    private readonly Stack<IUndoableCommand> _redoStack = new();

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;
    public int UndoCount => _undoStack.Count;
    public int RedoCount => _redoStack.Count;

    public event Action? StateChanged;

    public void Execute(IUndoableCommand command)
    {
        command.Execute();
        _undoStack.Push(command);
        _redoStack.Clear();
        StateChanged?.Invoke();
    }

    public void Undo()
    {
        if (_undoStack.Count == 0) return;
        var cmd = _undoStack.Pop();
        cmd.Undo();
        _redoStack.Push(cmd);
        StateChanged?.Invoke();
    }

    public void Redo()
    {
        if (_redoStack.Count == 0) return;
        var cmd = _redoStack.Pop();
        cmd.Execute();
        _undoStack.Push(cmd);
        StateChanged?.Invoke();
    }

    public void Clear()
    {
        _undoStack.Clear();
        _redoStack.Clear();
        StateChanged?.Invoke();
    }
}

public sealed class AddAnnotationCommand(IList<AnnotationModel> targetCollection, AnnotationModel annotation) : IUndoableCommand
{
    public string Description => $"Add {annotation.Subtype}";
    public void Execute()
    {
        if (!targetCollection.Contains(annotation))
            targetCollection.Add(annotation);
    }
    public void Undo() => targetCollection.Remove(annotation);
}

public sealed class RemoveAnnotationsCommand(IList<AnnotationModel> targetCollection, IReadOnlyList<AnnotationModel> removed) : IUndoableCommand
{
    public string Description => $"Delete {removed.Count} markup(s)";
    public void Execute()
    {
        foreach (var item in removed)
            targetCollection.Remove(item);
    }
    public void Undo()
    {
        foreach (var item in removed)
        {
            if (!targetCollection.Contains(item))
                targetCollection.Add(item);
        }
    }
}

public sealed class AnnotationGeometrySnapshot
{
    public required AnnotationModel Target { get; init; }
    public required PdfRect Bounds { get; init; }
    public required List<PdfPoint> Vertices { get; init; }
    public required List<List<PdfPoint>> InkStrokes { get; init; }
    public required List<PdfPoint> CalloutPoints { get; init; }
    public required double Rotation { get; init; }

    public static AnnotationGeometrySnapshot Capture(AnnotationModel m) => new()
    {
        Target = m,
        Bounds = m.BoundsPdf,
        Vertices = [.. m.VerticesPdf],
        InkStrokes = [.. m.InkStrokesPdf.Select(s => s.ToList())],
        CalloutPoints = [.. m.CalloutPointsPdf],
        Rotation = m.RotationDegrees
    };

    public void Restore()
    {
        Target.BoundsPdf = Bounds;
        Target.VerticesPdf = [.. Vertices];
        Target.InkStrokesPdf = [.. InkStrokes.Select(s => s.ToList())];
        Target.CalloutPointsPdf = [.. CalloutPoints];
        Target.RotationDegrees = Rotation;
        Target.ModifiedUtc = DateTimeOffset.UtcNow;
    }
}

public sealed class TransformAnnotationsCommand(
    IReadOnlyList<AnnotationGeometrySnapshot> before,
    IReadOnlyList<AnnotationGeometrySnapshot> after,
    string description = "Transform markup(s)") : IUndoableCommand
{
    public string Description => description;
    public void Execute()
    {
        foreach (var snap in after) snap.Restore();
    }
    public void Undo()
    {
        foreach (var snap in before) snap.Restore();
    }
}

public sealed class UpdateAnnotationStyleCommand(
    AnnotationModel target,
    AnnotationStyle oldStyle,
    AnnotationStyle newStyle,
    string? oldContents = null,
    string? newContents = null,
    string? oldSubject = null,
    string? newSubject = null,
    string? oldStatus = null,
    string? newStatus = null,
    string? oldLayerId = null,
    string? newLayerId = null,
    string? oldLayerName = null,
    string? newLayerName = null) : IUndoableCommand
{
    public string Description => $"Update {target.Subtype} properties";

    public void Execute()
    {
        target.Style = newStyle.Clone();
        if (newContents is not null) target.Contents = newContents;
        if (newSubject is not null) target.Subject = newSubject;
        if (newStatus is not null) target.Status = newStatus;
        if (newLayerId is not null || oldLayerId is not null) target.LayerId = newLayerId;
        if (newLayerName is not null) target.LayerName = newLayerName;
        target.ModifiedUtc = DateTimeOffset.UtcNow;
    }

    public void Undo()
    {
        target.Style = oldStyle.Clone();
        if (oldContents is not null) target.Contents = oldContents;
        if (oldSubject is not null) target.Subject = oldSubject;
        if (oldStatus is not null) target.Status = oldStatus;
        if (oldLayerId is not null || newLayerId is not null) target.LayerId = oldLayerId;
        if (oldLayerName is not null) target.LayerName = oldLayerName;
        target.ModifiedUtc = DateTimeOffset.UtcNow;
    }
}

public sealed class GroupAnnotationsCommand(IReadOnlyList<AnnotationModel> items, string groupId) : IUndoableCommand
{
    private readonly Dictionary<AnnotationModel, string?> _previous = items.ToDictionary(i => i, i => i.GroupId);
    public string Description => "Group markups";
    public void Execute()
    {
        foreach (var item in items) item.GroupId = groupId;
    }
    public void Undo()
    {
        foreach (var (item, prev) in _previous) item.GroupId = prev;
    }
}

public sealed class UngroupAnnotationsCommand(IReadOnlyList<AnnotationModel> items) : IUndoableCommand
{
    private readonly Dictionary<AnnotationModel, string?> _previous = items.ToDictionary(i => i, i => i.GroupId);
    public string Description => "Ungroup markups";
    public void Execute()
    {
        foreach (var item in items) item.GroupId = null;
    }
    public void Undo()
    {
        foreach (var (item, prev) in _previous) item.GroupId = prev;
    }
}
