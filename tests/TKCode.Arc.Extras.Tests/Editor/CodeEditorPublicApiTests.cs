using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Shouldly;
using TKCode.Arc.Editor;
using TKCode.Arc.Editor.Contrib.Find;

namespace TKCode.Arc.Tests.Editor;

/// <summary>
/// The public programmatic surface of <see cref="CodeEditor"/> (#228, #233): cursor and selection, reveal, cursor
/// events, undo and redo, and the find widget.
/// </summary>
public class CodeEditorPublicApiTests
{
    private const string Sample = "hello world\nsay hello\nHello there\nnothing";

    private static (CodeEditor Editor, Window Window) Show(string text = Sample, double height = 200)
    {
        var editor = new CodeEditor { Text = text, Width = 500, Height = height };
        var window = TestHelpers.Show(editor);
        editor.Focus();
        Dispatcher.UIThread.RunJobs();
        window.CaptureRenderedFrame()?.Dispose();
        Dispatcher.UIThread.RunJobs();
        return (editor, window);
    }

    private static void Type(Window window, string text)
    {
        window.KeyTextInput(text);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Position_and_selection_getters_and_setters()
    {
        var (editor, _) = Show();
        editor.SetPosition(new TextPosition(2, 5));
        editor.GetPosition().ShouldBe(new TextPosition(2, 5));
        editor.GetSelection().ShouldBe(new TextSelection(2, 5, 2, 5));

        editor.SetSelection(new TextSelection(1, 1, 1, 6));
        editor.GetSelection().ShouldBe(new TextSelection(1, 1, 1, 6));
        editor.GetPosition().ShouldBe(new TextPosition(1, 6));

        // positions outside the document are clamped into it
        editor.SetPosition(new TextPosition(99, 99));
        editor.GetPosition().ShouldBe(new TextPosition(4, 8));

        editor.SetSelections([new TextSelection(1, 1, 1, 6), new TextSelection(2, 1, 2, 4)]);
        editor.GetSelections().Count.ShouldBe(2);
        editor.GetSelections()[0].ShouldBe(new TextSelection(1, 1, 1, 6));
        editor.GetSelections()[1].ShouldBe(new TextSelection(2, 1, 2, 4));
        editor.GetSelection().ShouldBe(new TextSelection(1, 1, 1, 6));
    }

    [AvaloniaFact]
    public void Reveal_scrolls_the_line_into_view_without_moving_the_cursor()
    {
        var (editor, _) = Show(string.Join('\n', Enumerable.Range(1, 200).Select(i => "line " + i)));
        editor.SmoothScrolling = false;
        editor.SetPosition(new TextPosition(1, 1));
        editor.GetScrolledVisiblePosition(new TextPosition(100, 1)).ShouldBeNull();

        editor.RevealLineInCenter(100);
        Dispatcher.UIThread.RunJobs();
        editor.GetScrolledVisiblePosition(new TextPosition(100, 1)).ShouldNotBeNull();
        editor.GetPosition().ShouldBe(new TextPosition(1, 1));

        editor.RevealPosition(new TextPosition(1, 1));
        Dispatcher.UIThread.RunJobs();
        editor.GetScrolledVisiblePosition(new TextPosition(1, 1)).ShouldNotBeNull();

        editor.RevealRangeInCenter(new TextRange(150, 1, 150, 4));
        Dispatcher.UIThread.RunJobs();
        editor.GetScrolledVisiblePosition(new TextPosition(150, 1)).ShouldNotBeNull();
    }

    [AvaloniaFact]
    public void Cursor_events_fire_once_when_the_code_moves_the_cursor()
    {
        var (editor, _) = Show();
        var positions = new List<CodeEditorCursorPositionChangedEventArgs>();
        var selections = new List<CodeEditorCursorSelectionChangedEventArgs>();
        editor.CursorPositionChanged += (_, e) => positions.Add(e);
        editor.CursorSelectionChanged += (_, e) => selections.Add(e);

        editor.SetPosition(new TextPosition(2, 4));
        Dispatcher.UIThread.RunJobs();

        positions.Count.ShouldBe(1);
        positions[0].Position.ShouldBe(new TextPosition(2, 4));
        positions[0].SecondaryPositions.ShouldBeEmpty();
        positions[0].Source.ShouldBe("api");
        selections.Count.ShouldBe(1);
        selections[0].Selection.ShouldBe(new TextSelection(2, 4, 2, 4));
        selections[0].SecondarySelections.ShouldBeEmpty();
        selections[0].Source.ShouldBe("api");

        // a selection that keeps the position (only the anchor moves) raises the selection event alone
        editor.SetSelection(new TextSelection(2, 1, 2, 4));
        Dispatcher.UIThread.RunJobs();
        positions.Count.ShouldBe(1);
        selections.Count.ShouldBe(2);
        selections[1].Selection.ShouldBe(new TextSelection(2, 1, 2, 4));

        // setting the same position again changes nothing
        editor.SetPosition(new TextPosition(2, 4));
        editor.SetSelection(new TextSelection(2, 4, 2, 4));
        Dispatcher.UIThread.RunJobs();
        var before = selections.Count;
        editor.SetSelection(new TextSelection(2, 4, 2, 4));
        Dispatcher.UIThread.RunJobs();
        selections.Count.ShouldBe(before);
    }

    [AvaloniaFact]
    public void Cursor_events_fire_once_when_the_user_types()
    {
        var (editor, window) = Show("abc");
        editor.SetPosition(new TextPosition(1, 4));
        Dispatcher.UIThread.RunJobs();
        var positions = new List<CodeEditorCursorPositionChangedEventArgs>();
        var selections = new List<CodeEditorCursorSelectionChangedEventArgs>();
        editor.CursorPositionChanged += (_, e) => positions.Add(e);
        editor.CursorSelectionChanged += (_, e) => selections.Add(e);

        Type(window, "X");

        editor.Text.ShouldBe("abcX");
        positions.Count.ShouldBe(1);
        positions[0].Position.ShouldBe(new TextPosition(1, 5));
        positions[0].Source.ShouldNotBe("api");
        selections.Count.ShouldBe(1);
        selections[0].Selection.ShouldBe(new TextSelection(1, 5, 1, 5));
        selections[0].OldSelections.ShouldNotBeNull().Single().ShouldBe(new TextSelection(1, 4, 1, 4));
    }

    [AvaloniaFact]
    public void Undo_and_redo_follow_the_edits()
    {
        var (editor, window) = Show("abc");
        editor.CanUndo.ShouldBeFalse();
        editor.CanRedo.ShouldBeFalse();
        editor.Undo().ShouldBeFalse();
        editor.Redo().ShouldBeFalse();

        var states = 0;
        editor.UndoRedoStateChanged += (_, _) => states++;
        var propertyChanges = new List<string>();
        editor.PropertyChanged += (_, e) =>
        {
            if (e.Property == CodeEditor.CanUndoProperty || e.Property == CodeEditor.CanRedoProperty)
            {
                propertyChanges.Add(e.Property.Name);
            }
        };

        editor.SetPosition(new TextPosition(1, 4));
        Type(window, "X");
        editor.CanUndo.ShouldBeTrue();
        editor.CanRedo.ShouldBeFalse();
        states.ShouldBe(1);

        // typing more raises nothing: both answers are the same
        Type(window, "Y");
        states.ShouldBe(1);

        editor.Undo().ShouldBeTrue();
        editor.Text.ShouldBe("abc");
        editor.CanUndo.ShouldBeFalse();
        editor.CanRedo.ShouldBeTrue();
        states.ShouldBe(2);

        editor.Redo().ShouldBeTrue();
        editor.Text.ShouldBe("abcXY");
        editor.CanUndo.ShouldBeTrue();
        editor.CanRedo.ShouldBeFalse();
        states.ShouldBe(3);
        propertyChanges.ShouldContain("CanUndo");
        propertyChanges.ShouldContain("CanRedo");

        // replacing the text clears the history
        editor.Text = "fresh";
        editor.CanUndo.ShouldBeFalse();
        editor.CanRedo.ShouldBeFalse();
        states.ShouldBe(4);
    }

    [AvaloniaFact]
    public void Undo_restores_the_cursor_and_a_read_only_editor_refuses()
    {
        var (editor, window) = Show("abc");
        editor.SetPosition(new TextPosition(1, 4));
        Type(window, "X");
        editor.GetPosition().ShouldBe(new TextPosition(1, 5));

        editor.IsReadOnly = true;
        editor.Undo().ShouldBeFalse();
        editor.Text.ShouldBe("abcX");
        editor.PushUndoStop().ShouldBeFalse();
        editor.IsReadOnly = false;

        editor.Undo().ShouldBeTrue();
        editor.GetPosition().ShouldBe(new TextPosition(1, 4));
    }

    [AvaloniaFact]
    public void PushUndoStop_splits_the_undo_steps()
    {
        var (editor, window) = Show("abc");
        editor.SetPosition(new TextPosition(1, 4));
        Type(window, "X");
        editor.PushUndoStop().ShouldBeTrue();
        Type(window, "Y");
        editor.Text.ShouldBe("abcXY");

        editor.Undo().ShouldBeTrue();
        editor.Text.ShouldBe("abcX");
        editor.Undo().ShouldBeTrue();
        editor.Text.ShouldBe("abc");
        editor.Undo().ShouldBeFalse();
    }

    [AvaloniaFact]
    public void ShowFind_opens_the_find_widget_and_CloseFind_closes_it()
    {
        var (editor, _) = Show();
        editor.SetPosition(new TextPosition(4, 1));
        var controller = FindController.Get(editor).ShouldNotBeNull();
        controller.State.IsRevealed.ShouldBeFalse();

        editor.ShowFind().ShouldBeTrue();
        Dispatcher.UIThread.RunJobs();
        controller.State.IsRevealed.ShouldBeTrue();
        controller.State.IsReplaceRevealed.ShouldBeFalse();
        controller.Widget.ShouldNotBeNull().IsVisible.ShouldBeTrue();

        editor.CloseFind();
        Dispatcher.UIThread.RunJobs();
        controller.State.IsRevealed.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void ShowFindReplace_opens_the_replace_row()
    {
        var (editor, _) = Show();
        var controller = FindController.Get(editor).ShouldNotBeNull();

        editor.ShowFindReplace().ShouldBeTrue();
        Dispatcher.UIThread.RunJobs();
        controller.State.IsRevealed.ShouldBeTrue();
        controller.State.IsReplaceRevealed.ShouldBeTrue();

        editor.CloseFind();
        editor.IsReadOnly = true;
        editor.ShowFindReplace().ShouldBeFalse();
        editor.ShowFind().ShouldBeTrue();
    }

    [AvaloniaFact]
    public void Find_and_selection_calls_before_the_editor_has_a_view_do_nothing()
    {
        var editor = new CodeEditor { Text = "abc" };
        editor.GetPosition().ShouldBeNull();
        editor.GetSelections().ShouldBeEmpty();
        editor.ShowFind().ShouldBeFalse();
        editor.ShowFindReplace().ShouldBeFalse();
        editor.CloseFind();
        editor.SetPosition(new TextPosition(1, 2));
        editor.RevealLine(1);
        editor.CanUndo.ShouldBeFalse();
    }

    // CodeEditorCursorPositionChangedEventArgs.Convert casts the internal enum, so the two must keep the same members and values.
    [Fact]
    public void Public_cursor_change_reason_mirrors_the_internal_one()
    {
        var internalValues = Enum.GetValues<TKCode.Arc.Editor.Cursor.CursorChangeReason>();
        Enum.GetValues<CodeEditorCursorChangeReason>().Length.ShouldBe(internalValues.Length);
        foreach (var value in internalValues)
        {
            var converted = CodeEditorCursorPositionChangedEventArgs.Convert(value);
            converted.ToString().ShouldBe(value.ToString());
            ((int)converted).ShouldBe((int)value);
        }
    }
}
