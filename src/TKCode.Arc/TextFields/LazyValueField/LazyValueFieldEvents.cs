using System.ComponentModel;
using Avalonia.Interactivity;

namespace TKCode.Arc;

/// <summary>How a <see cref="LazyValueField"/> applies edits when the user finishes editing.</summary>
public enum LazyValueCommitMode
{
    /// <summary>Writes the edited text directly to <see cref="LazyValueField.Value"/> as soon as editing completes.</summary>
    Immediate,

    /// <summary>
    /// Stores the edited text in <see cref="LazyValueField.DraftValue"/> and marks <see cref="LazyValueField.IsDirty"/>
    /// without mutating <see cref="LazyValueField.Value"/> until <see cref="LazyValueField.Commit"/> is called.
    /// </summary>
    Deferred
}

/// <summary>Arguments of <see cref="LazyValueField.ValueChanged"/>.</summary>
public sealed class LazyValueChangedEventArgs : RoutedEventArgs
{
    /// <summary>Creates a new <see cref="LazyValueChangedEventArgs"/>.</summary>
    public LazyValueChangedEventArgs(RoutedEvent routedEvent, string? oldValue, string? newValue)
        : base(routedEvent)
    {
        OldValue = oldValue;
        NewValue = newValue;
    }

    /// <summary>The previous value.</summary>
    public string? OldValue { get; }

    /// <summary>The new value.</summary>
    public string? NewValue { get; }
}

/// <summary>Arguments of <see cref="LazyValueField.ValueCommitted"/>.</summary>
public sealed class LazyValueCommittedEventArgs : RoutedEventArgs
{
    /// <summary>Creates a new <see cref="LazyValueCommittedEventArgs"/>.</summary>
    public LazyValueCommittedEventArgs(RoutedEvent routedEvent, string? oldValue, string? newValue)
        : base(routedEvent)
    {
        OldValue = oldValue;
        NewValue = newValue;
    }

    /// <summary>The value before the commit.</summary>
    public string? OldValue { get; }

    /// <summary>The committed value.</summary>
    public string? NewValue { get; }
}

/// <summary>
/// Data context passed to <see cref="LazyValueField.EditorTemplate"/> when editing begins. Bind custom editor
/// controls to <see cref="Value"/> (or read <see cref="Item"/> for the host's data context) and call
/// <see cref="Commit"/> or <see cref="Cancel"/> if needed.
/// </summary>
public sealed class LazyValueFieldEditContext : INotifyPropertyChanged
{
    private readonly LazyValueField _field;
    private string? _value;

    internal LazyValueFieldEditContext(LazyValueField field, object? item, string? initialValue)
    {
        _field = field;
        Item = item;
        _value = initialValue;
    }

    /// <summary>Raised when <see cref="Value"/> changes.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The <see cref="LazyValueField"/> currently being edited.</summary>
    public LazyValueField Field => _field;

    /// <summary>The <see cref="LazyValueField"/>'s <c>DataContext</c> when editing began.</summary>
    public object? Item { get; }

    internal bool HasValueChanged { get; private set; }

    /// <summary>The editable text draft for the active edit session.</summary>
    public string? Value
    {
        get => _value;
        set
        {
            if (!string.Equals(_value, value, StringComparison.Ordinal))
            {
                _value = value;
                HasValueChanged = true;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }
    }

    /// <summary>Finishes editing and applies the current <see cref="Value"/> according to <see cref="LazyValueField.CommitMode"/>.</summary>
    public bool Commit() => _field.CommitEdit();

    /// <summary>Cancels the active edit session and unmounts the editor.</summary>
    public void Cancel() => _field.CancelEdit();
}
