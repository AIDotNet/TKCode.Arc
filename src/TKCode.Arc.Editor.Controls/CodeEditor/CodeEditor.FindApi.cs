// The find and replace widget as method calls (upstream's trigger("actions.find"), trigger("editor.action.startFindReplace")
// and the find controller's closeFindWidget).

using TKCode.Arc.Editor.Contrib.Find;

namespace TKCode.Arc;

public sealed partial class CodeEditor
{
    /// <summary>
    /// Shows the find widget and focuses its search box, as Ctrl+F (Cmd+F) does: the search box is filled from the
    /// selection when the options say so. Returns false when the editor cannot show it yet (it has not been
    /// attached to a window).
    /// </summary>
    public bool ShowFind()
    {
        if (FindController.Get(this) is not { } controller)
        {
            return false;
        }

        Finish(FindActions.StartFind(controller));
        return true;
    }

    /// <summary>
    /// Shows the find widget with its replace row and focuses the search box, as Ctrl+H (Cmd+Alt+F) does. Returns
    /// false when the editor is read-only or cannot show the widget yet (it has not been attached to a window).
    /// </summary>
    public bool ShowFindReplace()
    {
        if (FindController.Get(this) is not { } controller)
        {
            return false;
        }

        var started = FindActions.StartFindReplace(controller);
        return started.IsCompleted ? started.GetAwaiter().GetResult() : !IsReadOnly;
    }

    /// <summary>Hides the find widget and puts the focus back into the text, as Escape does. Does nothing when it is not shown.</summary>
    public void CloseFind()
    {
        if (FindController.Get(this) is { } controller && controller.State.IsRevealed)
        {
            controller.CloseFindWidget();
        }
    }

    // find starts synchronously unless the clipboard has to be read; a fault of a start that goes on later is not lost
    private static void Finish(Task task)
    {
        if (task.IsCompleted)
        {
            task.GetAwaiter().GetResult();
        }
    }
}
