using Avalonia;
using Avalonia.Data;

namespace TKCode.Arc;

/// <summary>
/// One rack-mounted device in a <see cref="ServerRack"/> (a 1U or 2U server, top-of-rack switch, or storage shelf).
/// </summary>
public sealed class ServerRackUnit : AvaloniaObject
{
    /// <summary>Unique identifier of the unit within the rack. Falls back to <see cref="Name"/> when empty.</summary>
    public static readonly StyledProperty<string> IdProperty =
        AvaloniaProperty.Register<ServerRackUnit, string>(nameof(Id), string.Empty);

    /// <summary>Short hostname displayed on the faceplate, such as <c>api-03</c>.</summary>
    public static readonly StyledProperty<string> NameProperty =
        AvaloniaProperty.Register<ServerRackUnit, string>(nameof(Name), string.Empty);

    /// <summary>Short description of the unit's job, shown under <see cref="Name"/>.</summary>
    public static readonly StyledProperty<string?> RoleProperty =
        AvaloniaProperty.Register<ServerRackUnit, string?>(nameof(Role));

    /// <summary>Hardware faceplate layout: server, switch or storage shelf. Default <see cref="ServerRackUnitKind.Server"/>.</summary>
    public static readonly StyledProperty<ServerRackUnitKind> KindProperty =
        AvaloniaProperty.Register<ServerRackUnit, ServerRackUnitKind>(nameof(Kind), ServerRackUnitKind.Server);

    /// <summary>Rack height in U: <c>1</c> (1U) or <c>2</c> (2U). Default <c>1</c>.</summary>
    public static readonly StyledProperty<int> SizeProperty =
        AvaloniaProperty.Register<ServerRackUnit, int>(nameof(Size), 1, coerce: static (_, v) => v == 2 ? 2 : 1);

    /// <summary>Typical CPU load from 0 to 1. Default 0.4.</summary>
    public static readonly StyledProperty<double> LoadProperty =
        AvaloniaProperty.Register<ServerRackUnit, double>(nameof(Load), 0.4,
            coerce: static (_, v) => double.IsNaN(v) ? 0.4 : Math.Clamp(v, 0.02, 0.96));

    /// <summary>Typical memory utilization from 0 to 1. Default 0.5.</summary>
    public static readonly StyledProperty<double> MemoryProperty =
        AvaloniaProperty.Register<ServerRackUnit, double>(nameof(Memory), 0.5,
            coerce: static (_, v) => double.IsNaN(v) ? 0.5 : Math.Clamp(v, 0.05, 0.95));

    /// <summary>Typical network throughput in Gb/s. Default 2.0.</summary>
    public static readonly StyledProperty<double> NetworkProperty =
        AvaloniaProperty.Register<ServerRackUnit, double>(nameof(Network), 2.0,
            coerce: static (_, v) => double.IsNaN(v) ? 2.0 : Math.Max(0.05, v));

    /// <summary>Current reported status of the unit. Set to <see cref="ServerRackUnitStatus.Error"/> to raise a fault.</summary>
    public static readonly StyledProperty<ServerRackUnitStatus> StatusProperty =
        AvaloniaProperty.Register<ServerRackUnit, ServerRackUnitStatus>(nameof(Status), ServerRackUnitStatus.Healthy,
            defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Fault summary displayed on the lid when <see cref="Status"/> is <see cref="ServerRackUnitStatus.Error"/>.</summary>
    public static readonly StyledProperty<string?> IssueProperty =
        AvaloniaProperty.Register<ServerRackUnit, string?>(nameof(Issue));

    /// <summary>Initial uptime in days when the rack first mounts. Default 30.</summary>
    public static readonly StyledProperty<double> UptimeDaysProperty =
        AvaloniaProperty.Register<ServerRackUnit, double>(nameof(UptimeDays), 30.0,
            coerce: static (_, v) => double.IsNaN(v) ? 30.0 : Math.Max(0, v));

    /// <inheritdoc cref="IdProperty"/>
    public string Id
    {
        get => GetValue(IdProperty);
        set => SetValue(IdProperty, value);
    }

    /// <inheritdoc cref="NameProperty"/>
    public string Name
    {
        get => GetValue(NameProperty);
        set => SetValue(NameProperty, value);
    }

    /// <inheritdoc cref="RoleProperty"/>
    public string? Role
    {
        get => GetValue(RoleProperty);
        set => SetValue(RoleProperty, value);
    }

    /// <inheritdoc cref="KindProperty"/>
    public ServerRackUnitKind Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    /// <inheritdoc cref="SizeProperty"/>
    public int Size
    {
        get => GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    /// <inheritdoc cref="LoadProperty"/>
    public double Load
    {
        get => GetValue(LoadProperty);
        set => SetValue(LoadProperty, value);
    }

    /// <inheritdoc cref="MemoryProperty"/>
    public double Memory
    {
        get => GetValue(MemoryProperty);
        set => SetValue(MemoryProperty, value);
    }

    /// <inheritdoc cref="NetworkProperty"/>
    public double Network
    {
        get => GetValue(NetworkProperty);
        set => SetValue(NetworkProperty, value);
    }

    /// <inheritdoc cref="StatusProperty"/>
    public ServerRackUnitStatus Status
    {
        get => GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    /// <inheritdoc cref="IssueProperty"/>
    public string? Issue
    {
        get => GetValue(IssueProperty);
        set => SetValue(IssueProperty, value);
    }

    /// <inheritdoc cref="UptimeDaysProperty"/>
    public double UptimeDays
    {
        get => GetValue(UptimeDaysProperty);
        set => SetValue(UptimeDaysProperty, value);
    }

    internal string EffectiveId => !string.IsNullOrEmpty(Id) ? Id : Name;
}
