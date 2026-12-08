using Avalonia.Interactivity;

namespace TKCode.Arc;

/// <summary>
/// Event arguments raised when the open drawer in a <see cref="ServerRack"/> changes.
/// </summary>
public sealed class ServerRackOpenUnitChangedEventArgs : RoutedEventArgs
{
    internal ServerRackOpenUnitChangedEventArgs(RoutedEvent routedEvent, string? oldUnitId, string? newUnitId)
        : base(routedEvent)
    {
        OldUnitId = oldUnitId;
        NewUnitId = newUnitId;
    }

    /// <summary>Identifier of the previously open unit, or null if all drawers were closed.</summary>
    public string? OldUnitId { get; }

    /// <summary>Identifier of the newly open unit, or null if all drawers are now closed.</summary>
    public string? NewUnitId { get; }
}

/// <summary>
/// Event arguments raised when a unit in a <see cref="ServerRack"/> begins a power cycle.
/// </summary>
public sealed class ServerRackPowerCycleEventArgs : RoutedEventArgs
{
    internal ServerRackPowerCycleEventArgs(RoutedEvent routedEvent, ServerRackUnit unit)
        : base(routedEvent)
    {
        Unit = unit;
    }

    /// <summary>The unit that was asked to power cycle.</summary>
    public ServerRackUnit Unit { get; }
}

/// <summary>
/// Event arguments raised when a unit in a <see cref="ServerRack"/> transitions between operational states.
/// </summary>
public sealed class ServerRackUnitStatusChangedEventArgs : RoutedEventArgs
{
    internal ServerRackUnitStatusChangedEventArgs(
        RoutedEvent routedEvent,
        string unitId,
        ServerRackUnit unit,
        ServerRackUnitStatus oldStatus,
        ServerRackUnitStatus newStatus)
        : base(routedEvent)
    {
        UnitId = unitId;
        Unit = unit;
        OldStatus = oldStatus;
        NewStatus = newStatus;
    }

    /// <summary>Identifier of the unit whose status changed.</summary>
    public string UnitId { get; }

    /// <summary>The unit whose status changed.</summary>
    public ServerRackUnit Unit { get; }

    /// <summary>Previous operational status.</summary>
    public ServerRackUnitStatus OldStatus { get; }

    /// <summary>New operational status.</summary>
    public ServerRackUnitStatus NewStatus { get; }
}
