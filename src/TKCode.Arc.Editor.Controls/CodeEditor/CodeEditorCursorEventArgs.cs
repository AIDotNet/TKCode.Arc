using TKCode.Arc.Editor;
using TKCode.Arc.Editor.Cursor;

namespace TKCode.Arc;

/// <summary>Why the cursor of a <see cref="CodeEditor"/> moved (upstream's CursorChangeReason).</summary>
public enum CodeEditorCursorChangeReason
{
    /// <summary>Unknown, or not set by whoever moved it (the keyboard and mouse use <see cref="Explicit"/>).</summary>
    NotSet = 0,

    /// <summary>The whole text was replaced (<see cref="CodeEditor.Text"/> was set).</summary>
    ContentFlush = 1,

    /// <summary>The text changed elsewhere and the cursor recovered its place from its markers.</summary>
    RecoverFromMarkers = 2,

    /// <summary>An explicit user gesture.</summary>
    Explicit = 3,

    /// <summary>A paste.</summary>
    Paste = 4,

    /// <summary>An undo.</summary>
    Undo = 5,

    /// <summary>A redo.</summary>
    Redo = 6,
}

/// <summary>Data of <see cref="CodeEditor.CursorPositionChanged"/> (upstream's ICursorPositionChangedEvent).</summary>
public sealed class CodeEditorCursorPositionChangedEventArgs : EventArgs
{
    internal CodeEditorCursorPositionChangedEventArgs(TextPosition position, IReadOnlyList<TextPosition> secondaryPositions, string source, CodeEditorCursorChangeReason reason)
    {
        Position = position;
        SecondaryPositions = secondaryPositions;
        Source = source;
        Reason = reason;
    }

    /// <summary>The position of the primary cursor (1-based line and column).</summary>
    public TextPosition Position { get; }

    /// <summary>The positions of the other cursors, if the editor has several.</summary>
    public IReadOnlyList<TextPosition> SecondaryPositions { get; }

    /// <summary>What moved the cursor: <c>keyboard</c>, <c>mouse</c>, <c>api</c> (<see cref="CodeEditor.SetPosition"/>) and so on.</summary>
    public string Source { get; }

    /// <summary>Why the cursor moved.</summary>
    public CodeEditorCursorChangeReason Reason { get; }

    internal static CodeEditorCursorChangeReason Convert(CursorChangeReason reason) => (CodeEditorCursorChangeReason)(int)reason;
}

/// <summary>Data of <see cref="CodeEditor.CursorSelectionChanged"/> (upstream's ICursorSelectionChangedEvent).</summary>
public sealed class CodeEditorCursorSelectionChangedEventArgs : EventArgs
{
    internal CodeEditorCursorSelectionChangedEventArgs(
        TextSelection selection,
        IReadOnlyList<TextSelection> secondarySelections,
        IReadOnlyList<TextSelection>? oldSelections,
        string source,
        CodeEditorCursorChangeReason reason)
    {
        Selection = selection;
        SecondarySelections = secondarySelections;
        OldSelections = oldSelections;
        Source = source;
        Reason = reason;
    }

    /// <summary>The primary selection.</summary>
    public TextSelection Selection { get; }

    /// <summary>The other selections, if the editor has several cursors.</summary>
    public IReadOnlyList<TextSelection> SecondarySelections { get; }

    /// <summary>The selections before the change (primary first), or null when not known.</summary>
    public IReadOnlyList<TextSelection>? OldSelections { get; }

    /// <summary>What changed the selection: <c>keyboard</c>, <c>mouse</c>, <c>api</c> (<see cref="CodeEditor.SetSelection"/>) and so on.</summary>
    public string Source { get; }

    /// <summary>Why the selection changed.</summary>
    public CodeEditorCursorChangeReason Reason { get; }
}
