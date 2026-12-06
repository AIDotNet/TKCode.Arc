namespace TKCode.Arc;

/// <summary>
/// The animated pattern a <see cref="DotMatrixLoader"/> plays while indeterminate, and the order its dots fill in once
/// determinate <see cref="DotMatrixLoader.Progress"/> arrives.
/// </summary>
public enum DotMatrixLoaderVariant
{
    /// <summary>Sends a diagonal swell across the grid and fills left to right.</summary>
    Wave,

    /// <summary>Turns two arms around the center and fills like a clock hand sweeping from twelve.</summary>
    Spiral,

    /// <summary>Drops a column of light down each column at its own pace and fills from the bottom like a tank.</summary>
    Rain,

    /// <summary>Sends concentric rings out from the center and fills as a growing disc.</summary>
    Ripple,

    /// <summary>Runs nested snakes around the concentric rings in alternating directions and fills ring by ring from the outside in.</summary>
    Snake,

    /// <summary>Sweeps a horizontal line up and down with a phosphor afterglow and fills like a printer, row by row.</summary>
    Scan
}

/// <summary>What a <see cref="DotMatrixLoader"/> currently displays: loading, resolved check, resolved cross or idle.</summary>
public enum DotMatrixLoaderStatus
{
    /// <summary>Work is running: plays the <see cref="DotMatrixLoader.Variant"/> pattern or fills along its order as progress arrives.</summary>
    Loading,

    /// <summary>Work succeeded: fades non-glyph dots out from the center and draws a check in dots along its stroke.</summary>
    Success,

    /// <summary>Work failed: draws a cross in dots and gives the grid a short damped horizontal shake.</summary>
    Error,

    /// <summary>Resting idle state: shows a calm, uniform dot matrix without running the animation loop.</summary>
    Idle
}

/// <summary>Named pixel size presets for a <see cref="DotMatrixLoader"/> (32 to 96 px read best for a 7 by 7 grid).</summary>
public enum DotMatrixLoaderSize
{
    /// <summary>Compact 32 px square dot grid.</summary>
    Small,

    /// <summary>Default 48 px square dot grid.</summary>
    Medium,

    /// <summary>Large 64 px square dot grid.</summary>
    Large,

    /// <summary>Extra-large 96 px square dot grid.</summary>
    ExtraLarge
}

/// <summary>Where the optional visible status label is placed relative to the dot grid when <see cref="DotMatrixLoader.ShowLabel"/> is true.</summary>
public enum DotMatrixLabelPlacement
{
    /// <summary>Centers the label below the dot grid.</summary>
    Bottom,

    /// <summary>Places the label vertically centered to the right of the dot grid.</summary>
    Right
}

/// <summary>Event data for <see cref="DotMatrixLoader.Settled"/>.</summary>
public sealed class DotMatrixLoaderSettledEventArgs : EventArgs
{
    /// <summary>Creates event data for a loader that came to rest in <paramref name="status"/>.</summary>
    /// <param name="status">The resolved status now at rest (<see cref="DotMatrixLoaderStatus.Success"/> or <see cref="DotMatrixLoaderStatus.Error"/>).</param>
    public DotMatrixLoaderSettledEventArgs(DotMatrixLoaderStatus status)
    {
        Status = status;
    }

    /// <summary>The resolved status the loader now shows at rest.</summary>
    public DotMatrixLoaderStatus Status { get; }
}

/// <summary>Event data for <see cref="DotMatrixLoader.StatusChanged"/>.</summary>
public sealed class DotMatrixLoaderStatusChangedEventArgs : EventArgs
{
    /// <summary>Creates event data describing a status transition.</summary>
    /// <param name="oldStatus">The status before the change.</param>
    /// <param name="newStatus">The status after the change.</param>
    public DotMatrixLoaderStatusChangedEventArgs(DotMatrixLoaderStatus oldStatus, DotMatrixLoaderStatus newStatus)
    {
        OldStatus = oldStatus;
        NewStatus = newStatus;
    }

    /// <summary>The status before the change.</summary>
    public DotMatrixLoaderStatus OldStatus { get; }

    /// <summary>The status after the change.</summary>
    public DotMatrixLoaderStatus NewStatus { get; }
}
