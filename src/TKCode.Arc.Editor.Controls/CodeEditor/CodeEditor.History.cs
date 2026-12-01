// Undo and redo as method calls (upstream's trigger("undo") / the model's undo and redo behind the core commands).

namespace TKCode.Arc;

public sealed partial class CodeEditor
{
    /// <summary>
    /// Undoes the last edit step, as Ctrl+Z does: the text and the cursors go back to before it. Returns false, and
    /// changes nothing, when there is nothing to undo or the editor is read-only.
    /// </summary>
    public bool Undo() => RunHistoryStep(redo: false);

    /// <summary>
    /// Redoes the last undone edit step, as Ctrl+Y does. Returns false, and changes nothing, when there is nothing to
    /// redo or the editor is read-only.
    /// </summary>
    public bool Redo() => RunHistoryStep(redo: true);

    private bool RunHistoryStep(bool redo)
    {
        if (IsReadOnly || !(redo ? Model.CanRedo() : Model.CanUndo()))
        {
            return false;
        }

        var step = redo ? Model.Redo() : Model.Undo();
        if (step.IsCompleted)
        {
            // the model's undo stack runs synchronously: no prompts here, so there is no way to be cancelled
            step.GetAwaiter().GetResult();
        }
        else
        {
            _ = step.AsTask();
        }

        UpdateUndoRedoState();
        return true;
    }
}
