using Avalonia.Interactivity;

namespace TKCode.Arc;

/// <summary>Arguments of <see cref="PadlockToggle.LockedChanged"/> and <see cref="PadlockToggle.ValueChanged"/>.</summary>
public sealed class PadlockToggleChangedEventArgs : RoutedEventArgs
{
    /// <summary>Creates event arguments recording a transition of <see cref="PadlockToggle.IsLocked"/>.</summary>
    /// <param name="routedEvent">The routed event being raised.</param>
    /// <param name="oldValue">Whether the padlock was locked before the change.</param>
    /// <param name="newValue">Whether the padlock is locked after the change.</param>
    public PadlockToggleChangedEventArgs(RoutedEvent routedEvent, bool oldValue, bool newValue)
        : base(routedEvent)
    {
        OldValue = oldValue;
        NewValue = newValue;
    }

    /// <summary>Whether the padlock was locked before the change.</summary>
    public bool OldValue { get; }

    /// <summary>Whether the padlock is locked after the change.</summary>
    public bool NewValue { get; }

    /// <summary>Whether the padlock is locked after the change (same as <see cref="NewValue"/>).</summary>
    public bool IsLocked => NewValue;
}

/// <summary>
/// Arguments of <see cref="PadlockToggle.Snapped"/>, raised at the physical moment the shackle lands in the body or
/// strikes its collar on the way out.
/// </summary>
public sealed class PadlockToggleSnapEventArgs : RoutedEventArgs
{
    /// <summary>Creates event arguments for a physical shackle impact.</summary>
    /// <param name="routedEvent">The routed event being raised.</param>
    /// <param name="isLocked">True when the shackle landed in the body; false when it hit its collar while unlocking.</param>
    public PadlockToggleSnapEventArgs(RoutedEvent routedEvent, bool isLocked)
        : base(routedEvent)
    {
        IsLocked = isLocked;
    }

    /// <summary>True when the shackle landed in the body to lock; false when it struck its collar on the way out to unlock.</summary>
    public bool IsLocked { get; }
}
