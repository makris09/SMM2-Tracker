using System.Text.Json;

namespace Smm2ChallengeTracker.App;

internal sealed partial class CourseLayoutWindow
{
    private sealed record Draft(string Json, string? Preset, string? Selected);

    private readonly List<Draft> _history = [];
    private Draft? _current;

    // A pointer gesture may repaint many times. Only the release commits an edit.
    private void TrackEdit(string signature)
    {
        if (_current != null && _current.Json != signature)
        {
            if (_history.Count == 50) _history.RemoveAt(0);
            _history.Add(_current);
        }
        _current = new(signature, _preset, _selected);
    }

    private void RefreshUndo()
    {
        UndoEdit.IsEnabled = _history.Count > 0 || _undo != null || _fieldsPending || _resolutionPending;
        UndoEdit.ToolTip = _undo != null && _undo != UndoLayout
            ? "프리셋 삭제 취소 (Ctrl+Z)"
            : "실행 취소 (Ctrl+Z)";
    }

    private void Undo()
    {
        var restore = _undo;
        HideNotice();
        if (restore != null) restore();
        else if (_fieldsPending || _resolutionPending)
        {
            SetCanvasSize((int)Surface.Width, (int)Surface.Height);
            FillFields();
            UpdateStatus();
        }
        else UndoLayout();
        RefreshUndo();
        Surface.Focus();
    }

    private void UndoLayout()
    {
        if (_history.Count == 0) return;
        var previous = _history[^1];
        var draft = JsonSerializer.Deserialize<LayoutPreset>(previous.Json)!;
        _history.RemoveAt(_history.Count - 1);
        _current = null;
        Restore(draft, previous.Preset, previous.Selected);
    }
}
