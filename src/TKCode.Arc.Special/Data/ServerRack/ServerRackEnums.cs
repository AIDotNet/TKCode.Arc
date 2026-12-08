namespace TKCode.Arc;

/// <summary>
/// Hardware faceplate type of a unit in a <see cref="ServerRack"/>.
/// </summary>
public enum ServerRackUnitKind
{
    /// <summary>A 1U server with horizontal vent slots or a 2U server with spinning fans behind a hex grille.</summary>
    Server,

    /// <summary>A top-of-rack network switch with 24 RJ45 ports and per-port activity lights.</summary>
    Switch,

    /// <summary>A storage shelf with 12 hot-swap drive bays and per-drive activity lights.</summary>
    Storage
}

/// <summary>
/// Operational health state of a unit in a <see cref="ServerRack"/>.
/// </summary>
public enum ServerRackUnitStatus
{
    /// <summary>The unit is operating normally.</summary>
    Healthy,

    /// <summary>The unit reports a fault: its health light pulses amber and its lid displays the issue.</summary>
    Error,

    /// <summary>The unit is mid-power-cycle (shutdown, off, lamp test and boot).</summary>
    Restarting
}
