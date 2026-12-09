using System.Collections.Specialized;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Metadata;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// An infrastructure status view drawn as a rack of brushed metal 1U and 2U units: servers with vents or spinning fans
/// behind hex grilles, a top-of-rack switch with port lights, and a storage shelf with drive lights.
/// </summary>
/// <remarks>
/// Every activity light blinks at a rate that follows its unit's live load and a faulty unit pulses amber. Click a unit
/// or drag it down and it slides out like a drawer on telescopic rails, revealing live CPU, memory and network
/// sparklines on a display set into its lid. The power button on each faceplate, or Power cycle on the lid, runs a full
/// restart: lights die, fans coast down, a lamp test, boot, and a light sweep with a wave through the rack when the
/// unit is back online.
/// </remarks>
[TemplatePart(CardPart, typeof(Border))]
[TemplatePart(LayoutPart, typeof(StackPanel))]
[TemplatePart(TitlePart, typeof(TextBlock))]
[TemplatePart(LocationPart, typeof(TextBlock))]
[TemplatePart(ChipPart, typeof(ServerRackStatusChip))]
[TemplatePart(DrawPart, typeof(TextBlock))]
[TemplatePart(StageHostPart, typeof(Decorator))]
[TemplatePart(HintPart, typeof(TextBlock))]
[TemplatePart(LivePart, typeof(ExplainerAnnouncer))]
public class ServerRack : TemplatedControl
{
    internal const string CardPart = "PART_Card";
    internal const string LayoutPart = "PART_Layout";
    internal const string TitlePart = "PART_Title";
    internal const string LocationPart = "PART_Location";
    internal const string ChipPart = "PART_Chip";
    internal const string DrawPart = "PART_Draw";
    internal const string StageHostPart = "PART_StageHost";
    internal const string HintPart = "PART_Hint";
    internal const string LivePart = "PART_Live";

    /// <summary>Optional enumerable source of rack units. When null and <see cref="Units"/> is empty, eight sample units are shown.</summary>
    public static readonly StyledProperty<IEnumerable<ServerRackUnit>?> ItemsSourceProperty =
        AvaloniaProperty.Register<ServerRack, IEnumerable<ServerRackUnit>?>(nameof(ItemsSource));

    /// <summary>Rack name shown as the card heading. Default <c>"Rack B4"</c>.</summary>
    public static readonly StyledProperty<string> TitleProperty =
        AvaloniaProperty.Register<ServerRack, string>(nameof(Title), "Rack B4");

    /// <summary>Site line shown under <see cref="Title"/>; the total rack height in U is appended automatically. Set empty or null to hide.</summary>
    public static readonly StyledProperty<string?> LocationProperty =
        AvaloniaProperty.Register<ServerRack, string?>(nameof(Location), "Frankfurt, hall 2, row C");

    /// <summary>Identifier of the currently open drawer, or null when all units are closed.</summary>
    public static readonly StyledProperty<string?> OpenUnitIdProperty =
        AvaloniaProperty.Register<ServerRack, string?>(nameof(OpenUnitId), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>
    /// Identifier of the unit that slides out automatically shortly after the rack enters view when <see cref="OpenUnitId"/>
    /// has not been set. When null and <see cref="AutoOpenFault"/> is true, the first unit in error opens automatically.
    /// </summary>
    public static readonly StyledProperty<string?> DefaultOpenUnitIdProperty =
        AvaloniaProperty.Register<ServerRack, string?>(nameof(DefaultOpenUnitId));

    /// <summary>When true and neither <see cref="OpenUnitId"/> nor <see cref="DefaultOpenUnitId"/> is set, automatically opens the first faulty unit on entrance. Default true.</summary>
    public static readonly StyledProperty<bool> AutoOpenFaultProperty =
        AvaloniaProperty.Register<ServerRack, bool>(nameof(AutoOpenFault), true);

    /// <summary>Length of the simulated power cycle: shutdown, off, lamp test and boot. Default 2800 ms.</summary>
    public static readonly StyledProperty<TimeSpan> RestartDurationProperty =
        AvaloniaProperty.Register<ServerRack, TimeSpan>(nameof(RestartDuration), TimeSpan.FromMilliseconds(2800),
            coerce: static (_, v) => v < TimeSpan.FromMilliseconds(800) ? TimeSpan.FromMilliseconds(800) : v);

    /// <summary>Multiplies the simulated telemetry: blink rates, fan speed and sparkline scroll. Drawers and restarts keep their own pace. Default 1.</summary>
    public static readonly StyledProperty<double> SpeedProperty =
        AvaloniaProperty.Register<ServerRack, double>(nameof(Speed), 1.0,
            coerce: static (_, v) => double.IsNaN(v) ? 1.0 : Math.Max(0.0, v));

    /// <summary>Freezes the telemetry on its current frame while drawers, drags and power cycles remain interactive. Default false.</summary>
    public static readonly StyledProperty<bool> IsPausedProperty =
        AvaloniaProperty.Register<ServerRack, bool>(nameof(IsPaused));

    /// <summary>Optional brush overriding the color of activity lights, LCD readouts and sparklines. Defaults to the theme's first chart series color.</summary>
    public static readonly StyledProperty<IBrush?> AccentBrushProperty =
        AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(AccentBrush));

    /// <summary>Accessible name of the rack group. Defaults to <see cref="Title"/>.</summary>
    public static readonly StyledProperty<string?> LabelProperty =
        AvaloniaProperty.Register<ServerRack, string?>(nameof(Label));

    /// <summary>Instructional caption shown below the rack stage. Set empty or null to hide.</summary>
    public static readonly StyledProperty<string?> HintTextProperty =
        AvaloniaProperty.Register<ServerRack, string?>(
            nameof(HintText),
            "Click a unit or drag it down to slide it out. Its power button restarts it.");

    /// <summary>Raised when a unit drawer opens, switches, or closes.</summary>
    public static readonly RoutedEvent<ServerRackOpenUnitChangedEventArgs> OpenUnitChangedEvent =
        RoutedEvent.Register<ServerRack, ServerRackOpenUnitChangedEventArgs>(nameof(OpenUnitChanged), RoutingStrategies.Bubble);

    /// <summary>Raised when a power cycle starts from a faceplate button, lid button, or <see cref="PowerCycle(string)"/>.</summary>
    public static readonly RoutedEvent<ServerRackPowerCycleEventArgs> PowerCycleRequestedEvent =
        RoutedEvent.Register<ServerRack, ServerRackPowerCycleEventArgs>(nameof(PowerCycleRequested), RoutingStrategies.Bubble);

    /// <summary>Raised when a unit starts restarting or comes back online.</summary>
    public static readonly RoutedEvent<ServerRackUnitStatusChangedEventArgs> UnitStatusChangedEvent =
        RoutedEvent.Register<ServerRack, ServerRackUnitStatusChangedEventArgs>(nameof(UnitStatusChanged), RoutingStrategies.Bubble);

    // Internal theme token bridge properties (Color tokens are published as ImmutableSolidColorBrush resources)
    internal static readonly StyledProperty<IBrush?> FrameHighlightBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(FrameHighlightBrush));
    internal static readonly StyledProperty<IBrush?> FrameBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(FrameBrush));
    internal static readonly StyledProperty<IBrush?> FrameShadowBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(FrameShadowBrush));
    internal static readonly StyledProperty<IBrush?> CavityBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(CavityBrush));
    internal static readonly StyledProperty<IBrush?> MetalHighlightBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(MetalHighlightBrush));
    internal static readonly StyledProperty<IBrush?> MetalBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(MetalBrush));
    internal static readonly StyledProperty<IBrush?> MetalShadowBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(MetalShadowBrush));
    internal static readonly StyledProperty<IBrush?> TopSheenBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(TopSheenBrush));
    internal static readonly StyledProperty<IBrush?> BottomShadeBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(BottomShadeBrush));
    internal static readonly StyledProperty<IBrush?> EnvironmentHighlightBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(EnvironmentHighlightBrush));
    internal static readonly StyledProperty<IBrush?> EnvironmentShadowBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(EnvironmentShadowBrush));
    internal static readonly StyledProperty<IBrush?> BevelHighlightBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(BevelHighlightBrush));
    internal static readonly StyledProperty<IBrush?> BevelShadowBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(BevelShadowBrush));
    internal static readonly StyledProperty<IBrush?> BevelSideBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(BevelSideBrush));
    internal static readonly StyledProperty<IBrush?> CreaseHighlightBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(CreaseHighlightBrush));
    internal static readonly StyledProperty<IBrush?> CreaseShadowBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(CreaseShadowBrush));
    internal static readonly StyledProperty<IBrush?> InkBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(InkBrush));
    internal static readonly StyledProperty<IBrush?> InkSoftBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(InkSoftBrush));
    internal static readonly StyledProperty<IBrush?> EmbossBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(EmbossBrush));
    internal static readonly StyledProperty<double> EmbossOffsetYProperty = AvaloniaProperty.Register<ServerRack, double>(nameof(EmbossOffsetY), 1.0);
    internal static readonly StyledProperty<IBrush?> VentHoleBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(VentHoleBrush));
    internal static readonly StyledProperty<IBrush?> VentEdgeBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(VentEdgeBrush));
    internal static readonly StyledProperty<IBrush?> SpecularBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(SpecularBrush));
    internal static readonly StyledProperty<IBrush?> SpecularSoftBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(SpecularSoftBrush));
    internal static readonly StyledProperty<IBrush?> ScrewHighlightBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(ScrewHighlightBrush));
    internal static readonly StyledProperty<IBrush?> ScrewBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(ScrewBrush));
    internal static readonly StyledProperty<IBrush?> ScrewShadowBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(ScrewShadowBrush));
    internal static readonly StyledProperty<IBrush?> ScrewSlotBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(ScrewSlotBrush));
    internal static readonly StyledProperty<IBrush?> PowerBezelBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(PowerBezelBrush));
    internal static readonly StyledProperty<IBrush?> DropShadowBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(DropShadowBrush));
    internal static readonly StyledProperty<IBrush?> VeilBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(VeilBrush));
    internal static readonly StyledProperty<IBrush?> FloorShadowBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(FloorShadowBrush));
    internal static readonly StyledProperty<double> RackMaxWidthProperty = AvaloniaProperty.Register<ServerRack, double>(nameof(RackMaxWidth), 640.0);
    internal static readonly StyledProperty<IBrush?> Series1BrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(Series1Brush));
    internal static readonly StyledProperty<IBrush?> SuccessBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(SuccessBrush));
    internal static readonly StyledProperty<IBrush?> WarningBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(WarningBrush));
    internal static readonly StyledProperty<IBrush?> FocusRingBrushProperty = AvaloniaProperty.Register<ServerRack, IBrush?>(nameof(FocusRingBrush));
    internal static readonly StyledProperty<double> TypeXSProperty = AvaloniaProperty.Register<ServerRack, double>(nameof(TypeXS), 12.0);
    internal static readonly StyledProperty<double> TypeSMProperty = AvaloniaProperty.Register<ServerRack, double>(nameof(TypeSM), 14.0);
    internal static readonly StyledProperty<double> TypeBaseProperty = AvaloniaProperty.Register<ServerRack, double>(nameof(TypeBase), 16.0);

    private readonly ServerRackStage _stage;
    private readonly List<ServerRackUnit> _activeUnits = [];
    private IReadOnlyList<ServerRackUnit>? _defaultUnits;
    private INotifyCollectionChanged? _observedSource;
    private bool _updatingModelStatus;
    private int _lastDrawCentiKw = int.MinValue;

    private Border? _card;
    private StackPanel? _layout;
    private TextBlock? _titleBlock;
    private TextBlock? _locationBlock;
    private ServerRackStatusChip? _chip;
    private TextBlock? _drawBlock;
    private Decorator? _stageHost;
    private TextBlock? _hintBlock;
    private ExplainerAnnouncer? _live;

    static ServerRack()
    {
        AutomationProperties.ControlTypeOverrideProperty.OverrideDefaultValue<ServerRack>(AutomationControlType.Group);
    }

    public ServerRack()
    {
        _stage = new ServerRackStage(this);
        Units.CollectionChanged += OnUnitsCollectionChanged;
    }

    /// <summary>Devices from top of the rack to bottom (XAML content). While empty and <see cref="ItemsSource"/> is null, eight default units are shown.</summary>
    [Content]
    public AvaloniaList<ServerRackUnit> Units { get; } = [];

    /// <inheritdoc cref="ItemsSourceProperty"/>
    public IEnumerable<ServerRackUnit>? ItemsSource
    {
        get => GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    /// <inheritdoc cref="TitleProperty"/>
    public string Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <inheritdoc cref="LocationProperty"/>
    public string? Location
    {
        get => GetValue(LocationProperty);
        set => SetValue(LocationProperty, value);
    }

    /// <inheritdoc cref="OpenUnitIdProperty"/>
    public string? OpenUnitId
    {
        get => GetValue(OpenUnitIdProperty);
        set => SetValue(OpenUnitIdProperty, value);
    }

    /// <inheritdoc cref="DefaultOpenUnitIdProperty"/>
    public string? DefaultOpenUnitId
    {
        get => GetValue(DefaultOpenUnitIdProperty);
        set => SetValue(DefaultOpenUnitIdProperty, value);
    }

    /// <inheritdoc cref="AutoOpenFaultProperty"/>
    public bool AutoOpenFault
    {
        get => GetValue(AutoOpenFaultProperty);
        set => SetValue(AutoOpenFaultProperty, value);
    }

    /// <inheritdoc cref="RestartDurationProperty"/>
    public TimeSpan RestartDuration
    {
        get => GetValue(RestartDurationProperty);
        set => SetValue(RestartDurationProperty, value);
    }

    /// <inheritdoc cref="SpeedProperty"/>
    public double Speed
    {
        get => GetValue(SpeedProperty);
        set => SetValue(SpeedProperty, value);
    }

    /// <inheritdoc cref="IsPausedProperty"/>
    public bool IsPaused
    {
        get => GetValue(IsPausedProperty);
        set => SetValue(IsPausedProperty, value);
    }

    /// <inheritdoc cref="AccentBrushProperty"/>
    public IBrush? AccentBrush
    {
        get => GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    /// <inheritdoc cref="LabelProperty"/>
    public string? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <inheritdoc cref="HintTextProperty"/>
    public string? HintText
    {
        get => GetValue(HintTextProperty);
        set => SetValue(HintTextProperty, value);
    }

    /// <summary>Raised when a unit drawer opens, switches, or closes.</summary>
    public event EventHandler<ServerRackOpenUnitChangedEventArgs>? OpenUnitChanged
    {
        add => AddHandler(OpenUnitChangedEvent, value);
        remove => RemoveHandler(OpenUnitChangedEvent, value);
    }

    /// <summary>Raised when a power cycle starts from a faceplate button, lid button, or <see cref="PowerCycle(string)"/>.</summary>
    public event EventHandler<ServerRackPowerCycleEventArgs>? PowerCycleRequested
    {
        add => AddHandler(PowerCycleRequestedEvent, value);
        remove => RemoveHandler(PowerCycleRequestedEvent, value);
    }

    /// <summary>Raised when a unit starts restarting or comes back online.</summary>
    public event EventHandler<ServerRackUnitStatusChangedEventArgs>? UnitStatusChanged
    {
        add => AddHandler(UnitStatusChangedEvent, value);
        remove => RemoveHandler(UnitStatusChangedEvent, value);
    }

    internal IBrush? FrameHighlightBrush => GetValue(FrameHighlightBrushProperty);
    internal IBrush? FrameBrush => GetValue(FrameBrushProperty);
    internal IBrush? FrameShadowBrush => GetValue(FrameShadowBrushProperty);
    internal IBrush? CavityBrush => GetValue(CavityBrushProperty);
    internal IBrush? MetalHighlightBrush => GetValue(MetalHighlightBrushProperty);
    internal IBrush? MetalBrush => GetValue(MetalBrushProperty);
    internal IBrush? MetalShadowBrush => GetValue(MetalShadowBrushProperty);
    internal IBrush? TopSheenBrush => GetValue(TopSheenBrushProperty);
    internal IBrush? BottomShadeBrush => GetValue(BottomShadeBrushProperty);
    internal IBrush? EnvironmentHighlightBrush => GetValue(EnvironmentHighlightBrushProperty);
    internal IBrush? EnvironmentShadowBrush => GetValue(EnvironmentShadowBrushProperty);
    internal IBrush? BevelHighlightBrush => GetValue(BevelHighlightBrushProperty);
    internal IBrush? BevelShadowBrush => GetValue(BevelShadowBrushProperty);
    internal IBrush? BevelSideBrush => GetValue(BevelSideBrushProperty);
    internal IBrush? CreaseHighlightBrush => GetValue(CreaseHighlightBrushProperty);
    internal IBrush? CreaseShadowBrush => GetValue(CreaseShadowBrushProperty);
    internal IBrush? InkBrush => GetValue(InkBrushProperty);
    internal IBrush? InkSoftBrush => GetValue(InkSoftBrushProperty);
    internal IBrush? EmbossBrush => GetValue(EmbossBrushProperty);
    internal double EmbossOffsetY => GetValue(EmbossOffsetYProperty);
    internal IBrush? VentHoleBrush => GetValue(VentHoleBrushProperty);
    internal IBrush? VentEdgeBrush => GetValue(VentEdgeBrushProperty);
    internal IBrush? SpecularBrush => GetValue(SpecularBrushProperty);
    internal IBrush? SpecularSoftBrush => GetValue(SpecularSoftBrushProperty);
    internal IBrush? ScrewHighlightBrush => GetValue(ScrewHighlightBrushProperty);
    internal IBrush? ScrewBrush => GetValue(ScrewBrushProperty);
    internal IBrush? ScrewShadowBrush => GetValue(ScrewShadowBrushProperty);
    internal IBrush? ScrewSlotBrush => GetValue(ScrewSlotBrushProperty);
    internal IBrush? PowerBezelBrush => GetValue(PowerBezelBrushProperty);
    internal IBrush? DropShadowBrush => GetValue(DropShadowBrushProperty);
    internal IBrush? VeilBrush => GetValue(VeilBrushProperty);
    internal IBrush? FloorShadowBrush => GetValue(FloorShadowBrushProperty);
    internal double RackMaxWidth => GetValue(RackMaxWidthProperty);
    internal IBrush? Series1Brush => GetValue(Series1BrushProperty);
    internal IBrush? SuccessBrush => GetValue(SuccessBrushProperty);
    internal IBrush? WarningBrush => GetValue(WarningBrushProperty);
    internal IBrush? FocusRingBrush => GetValue(FocusRingBrushProperty);
    internal double TypeXS => GetValue(TypeXSProperty);
    internal double TypeSM => GetValue(TypeSMProperty);
    internal double TypeBase => GetValue(TypeBaseProperty);

    internal ServerRackStage Stage => _stage;
    internal string? Announcement => _live?.Announcement;

    /// <summary>Creates a fresh copy of the eight default rack units (with <c>api-03</c> in error).</summary>
    public static IReadOnlyList<ServerRackUnit> CreateDefaultUnits() =>
    [
        new() { Id = "tor-01", Name = "tor-01", Role = "Top of rack switch", Kind = ServerRackUnitKind.Switch, Size = 1, Load = 0.34, Memory = 0.31, Network = 18.4, UptimeDays = 212, Issue = "Uplink 2 flapping, 14 link resets in 5 min" },
        new() { Id = "web-01", Name = "web-01", Role = "Web frontend", Size = 1, Load = 0.38, Memory = 0.52, Network = 2.1, UptimeDays = 41, Issue = "Disk latency above 400 ms on /var" },
        new() { Id = "web-02", Name = "web-02", Role = "Web frontend", Size = 1, Load = 0.47, Memory = 0.56, Network = 2.4, UptimeDays = 41, Issue = "Worker pool exhausted, 502s on 12% of requests" },
        new() { Id = "api-03", Name = "api-03", Role = "API server", Size = 1, Load = 0.44, Memory = 0.48, Network = 1.6, UptimeDays = 9, Status = ServerRackUnitStatus.Error, Issue = "Health check failing, 5xx rate at 38%" },
        new() { Id = "db-01", Name = "db-01", Role = "Postgres primary", Size = 2, Load = 0.63, Memory = 0.78, Network = 3.8, UptimeDays = 118, Issue = "Checkpoint stalled, WAL at 91% of disk" },
        new() { Id = "db-02", Name = "db-02", Role = "Postgres replica", Size = 2, Load = 0.29, Memory = 0.74, Network = 2.2, UptimeDays = 118, Issue = "Replication lag at 42 s and climbing" },
        new() { Id = "cache-01", Name = "cache-01", Role = "Redis cache", Size = 1, Load = 0.21, Memory = 0.83, Network = 4.6, UptimeDays = 63, Issue = "Evictions spiking, memory at 98%" },
        new() { Id = "nas-01", Name = "nas-01", Role = "Backup storage", Kind = ServerRackUnitKind.Storage, Size = 2, Load = 0.14, Memory = 0.41, Network = 1.1, UptimeDays = 305, Issue = "Drive 7 degraded, array rebuilding" }
    ];

    /// <summary>Slides open the unit with <paramref name="unitId"/>, or closes all units when null.</summary>
    public void OpenUnit(string? unitId) => RequestOpenUnit(unitId);

    /// <summary>Slides any open unit back into the rack.</summary>
    public void CloseUnit() => RequestOpenUnit(null);

    /// <summary>Starts a full power cycle on the unit with <paramref name="unitId"/>.</summary>
    public bool PowerCycle(string unitId)
    {
        ArgumentException.ThrowIfNullOrEmpty(unitId);
        return _stage.StartPowerCycle(unitId);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (_stageHost is not null)
        {
            _stageHost.Child = null;
        }

        _card = e.NameScope.Find<Border>(CardPart);
        _layout = e.NameScope.Find<StackPanel>(LayoutPart);
        _titleBlock = e.NameScope.Find<TextBlock>(TitlePart);
        _locationBlock = e.NameScope.Find<TextBlock>(LocationPart);
        _chip = e.NameScope.Find<ServerRackStatusChip>(ChipPart);
        _drawBlock = e.NameScope.Find<TextBlock>(DrawPart);
        _stageHost = e.NameScope.Find<Decorator>(StageHostPart);
        _hintBlock = e.NameScope.Find<TextBlock>(HintPart);
        _live = e.NameScope.Find<ExplainerAnnouncer>(LivePart);

        if (_stageHost is not null)
        {
            _stageHost.Child = _stage;
        }

        PushPaletteToStage();
        RebuildActiveUnits();
        UpdateHeaderAndHint(animateChip: false);
        _stage.SetOpenTarget(OpenUnitId, markInteracted: OpenUnitId is not null);
        UpdateResponsiveCard(Bounds.Width);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        UpdateResponsiveCard(finalSize.Width);
        return base.ArrangeOverride(finalSize);
    }

    private void UpdateResponsiveCard(double width)
    {
        if (double.IsNaN(width) || width <= 0)
        {
            return;
        }
        _stage.SetContainerWidth(width);
        if (_card is not null)
        {
            var pad = width >= 640.0 ? 32.0 : width <= 480.0 ? 16.0 : 24.0;
            var target = new Thickness(pad);
            if (_card.Padding != target)
            {
                _card.Padding = target;
            }
        }
        if (_layout is not null)
        {
            var spacing = width >= 640.0 ? 20.0 : 16.0;
            if (Math.Abs(_layout.Spacing - spacing) > 0.1)
            {
                _layout.Spacing = spacing;
            }
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ItemsSourceProperty)
        {
            ObserveItemsSource(change.GetNewValue<IEnumerable<ServerRackUnit>?>());
            RebuildActiveUnits();
            UpdateHeaderAndHint(animateChip: false);
        }
        else if (change.Property == OpenUnitIdProperty)
        {
            var oldId = change.GetOldValue<string?>();
            var newId = change.GetNewValue<string?>();
            _stage.SetOpenTarget(newId, markInteracted: true);
            RaiseEvent(new ServerRackOpenUnitChangedEventArgs(OpenUnitChangedEvent, oldId, newId));
        }
        else if (change.Property == TitleProperty || change.Property == LocationProperty ||
                 change.Property == HintTextProperty || change.Property == LabelProperty)
        {
            UpdateHeaderAndHint(animateChip: false);
        }
        else if (change.Property == IsPausedProperty || change.Property == SpeedProperty)
        {
            _stage.EnsureLoop();
        }
        else if (change.Property == FontFamilyProperty ||
                 change.Property == ForegroundProperty ||
                 change.Property == BackgroundProperty ||
                 change.Property == AccentBrushProperty ||
                 change.Property == Series1BrushProperty ||
                 change.Property == SuccessBrushProperty ||
                 change.Property == WarningBrushProperty ||
                 change.Property == FocusRingBrushProperty ||
                 change.Property == TypeXSProperty ||
                 change.Property == TypeSMProperty ||
                 change.Property == TypeBaseProperty ||
                 (change.Property.OwnerType == typeof(ServerRack) &&
                  (change.Property.PropertyType == typeof(IBrush) || change.Property == EmbossOffsetYProperty || change.Property == RackMaxWidthProperty)))
        {
            PushPaletteToStage();
            UpdateHeaderAndHint(animateChip: false);
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        UnsubscribeUnits();
        ObserveItemsSource(null);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ObserveItemsSource(ItemsSource);
        RebuildActiveUnits();
        PushPaletteToStage();
        UpdateHeaderAndHint(animateChip: false);
    }

    private void ObserveItemsSource(IEnumerable<ServerRackUnit>? source)
    {
        if (_observedSource is not null)
        {
            _observedSource.CollectionChanged -= OnUnitsCollectionChanged;
            _observedSource = null;
        }
        if (source is INotifyCollectionChanged notify)
        {
            _observedSource = notify;
            _observedSource.CollectionChanged += OnUnitsCollectionChanged;
        }
    }

    private void OnUnitsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        RebuildActiveUnits();
        UpdateHeaderAndHint(animateChip: true);
    }

    private void UnsubscribeUnits()
    {
        for (var i = 0; i < _activeUnits.Count; i++)
        {
            _activeUnits[i].PropertyChanged -= OnUnitPropertyChanged;
        }
        _activeUnits.Clear();
    }

    private void RebuildActiveUnits()
    {
        UnsubscribeUnits();

        IEnumerable<ServerRackUnit> source;
        if (ItemsSource is not null)
        {
            source = ItemsSource;
        }
        else if (Units.Count > 0)
        {
            source = Units;
        }
        else
        {
            _defaultUnits ??= CreateDefaultUnits();
            source = _defaultUnits;
        }

        foreach (var unit in source)
        {
            if (unit is null)
            {
                continue;
            }
            unit.PropertyChanged += OnUnitPropertyChanged;
            _activeUnits.Add(unit);
        }

        _stage.SyncUnits(_activeUnits);
    }

    private void OnUnitPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (sender is not ServerRackUnit unit)
        {
            return;
        }
        if (e.Property == ServerRackUnit.StatusProperty)
        {
            if (_updatingModelStatus)
            {
                return;
            }
            var oldStatus = e.GetOldValue<ServerRackUnitStatus>();
            var newStatus = e.GetNewValue<ServerRackUnitStatus>();
            _stage.SyncUnitStatus(unit.EffectiveId, newStatus, fromExternalModel: true);
            if (newStatus == ServerRackUnitStatus.Error && oldStatus != ServerRackUnitStatus.Error)
            {
                var issueText = string.IsNullOrWhiteSpace(unit.Issue) ? string.Empty : $" {unit.Issue}";
                _live?.Announce($"{unit.Name} reports a fault.{issueText}");
            }
            UpdateHeaderAndHint(animateChip: true);
        }
        else
        {
            _stage.SyncUnits(_activeUnits);
            UpdateHeaderAndHint(animateChip: false);
        }
    }

    internal void RequestOpenUnit(string? unitId)
    {
        if (string.Equals(OpenUnitId, unitId, StringComparison.Ordinal))
        {
            _stage.SetOpenTarget(unitId, markInteracted: true);
            return;
        }
        SetCurrentValue(OpenUnitIdProperty, unitId);
    }

    internal void OnStageEntranceReady()
    {
        if (OpenUnitId is not null)
        {
            return;
        }
        if (DefaultOpenUnitId is not null)
        {
            if (!string.IsNullOrEmpty(DefaultOpenUnitId))
            {
                RequestOpenUnit(DefaultOpenUnitId);
            }
            return;
        }
        if (AutoOpenFault)
        {
            for (var i = 0; i < _activeUnits.Count; i++)
            {
                if (_activeUnits[i].Status == ServerRackUnitStatus.Error)
                {
                    RequestOpenUnit(_activeUnits[i].EffectiveId);
                    return;
                }
            }
        }
    }

    internal void OnStageRestartStarted(ServerRackUnit unit, ServerRackUnitStatus oldStatus)
    {
        _updatingModelStatus = true;
        try
        {
            unit.SetCurrentValue(ServerRackUnit.StatusProperty, ServerRackUnitStatus.Restarting);
        }
        finally
        {
            _updatingModelStatus = false;
        }

        _live?.Announce($"Restarting {unit.Name}.");
        UpdateHeaderAndHint(animateChip: true);
        RaiseEvent(new ServerRackPowerCycleEventArgs(PowerCycleRequestedEvent, unit));
        RaiseEvent(new ServerRackUnitStatusChangedEventArgs(
            UnitStatusChangedEvent,
            unit.EffectiveId,
            unit,
            oldStatus,
            ServerRackUnitStatus.Restarting));
    }

    internal void OnStageRestartCompleted(ServerRackUnit unit)
    {
        _updatingModelStatus = true;
        try
        {
            unit.SetCurrentValue(ServerRackUnit.StatusProperty, ServerRackUnitStatus.Healthy);
        }
        finally
        {
            _updatingModelStatus = false;
        }

        var total = _activeUnits.Count;
        var healthy = 0;
        for (var i = 0; i < total; i++)
        {
            if (_activeUnits[i].Status == ServerRackUnitStatus.Healthy)
            {
                healthy++;
            }
        }
        var summary = healthy == total ? $"All {total} healthy." : $"{healthy} of {total} healthy.";
        _live?.Announce($"{unit.Name} is back online. {summary}");

        UpdateHeaderAndHint(animateChip: true);
        RaiseEvent(new ServerRackUnitStatusChangedEventArgs(
            UnitStatusChangedEvent,
            unit.EffectiveId,
            unit,
            ServerRackUnitStatus.Restarting,
            ServerRackUnitStatus.Healthy));
    }

    internal void UpdatePowerDrawText(double kw)
    {
        if (_drawBlock is not null && kw >= 0.0)
        {
            var centi = (int)Math.Round(kw * 100.0);
            if (centi != _lastDrawCentiKw)
            {
                _lastDrawCentiKw = centi;
                _drawBlock.Text = string.Create(CultureInfo.InvariantCulture, $"{centi / 100.0:F2} kW");
            }
        }
    }

    private void UpdateHeaderAndHint(bool animateChip)
    {
        AutomationProperties.SetName(this, string.IsNullOrWhiteSpace(Label) ? Title : Label);

        if (_titleBlock is not null)
        {
            _titleBlock.Text = Title;
        }

        var totalU = 0;
        var errCount = 0;
        var busyCount = 0;
        for (var i = 0; i < _activeUnits.Count; i++)
        {
            var u = _activeUnits[i];
            totalU += u.Size == 2 ? 2 : 1;
            if (u.Status == ServerRackUnitStatus.Error)
            {
                errCount++;
            }
            else if (u.Status == ServerRackUnitStatus.Restarting)
            {
                busyCount++;
            }
        }

        if (_locationBlock is not null)
        {
            var hasLocation = !string.IsNullOrWhiteSpace(Location);
            _locationBlock.IsVisible = hasLocation;
            if (hasLocation)
            {
                _locationBlock.Text = string.Create(CultureInfo.InvariantCulture, $"{Location}, {totalU}U");
            }
        }

        if (_chip is not null)
        {
            var total = _activeUnits.Count;
            var healthy = Math.Max(0, total - errCount - busyCount);
            var tone = errCount > 0
                ? ServerRackChipTone.Warn
                : busyCount > 0
                    ? ServerRackChipTone.Busy
                    : ServerRackChipTone.Ok;
            var label = healthy == total
                ? string.Create(CultureInfo.InvariantCulture, $"All {total} healthy")
                : string.Create(CultureInfo.InvariantCulture, $"{healthy} of {total} healthy");

            _chip.Configure(
                tone,
                label,
                ExtractColor(SuccessBrush, Oklch.ToColor(0.62, 0.17, 145)),
                ExtractColor(WarningBrush, Oklch.ToColor(0.75, 0.16, 75)),
                ExtractColor(AccentBrush ?? Series1Brush, Oklch.ToColor(0.60, 0.18, 255)),
                ExtractColor(Foreground, Colors.Black),
                FontFamily,
                TypeSM,
                animateChip);
        }

        if (_hintBlock is not null)
        {
            var hasHint = !string.IsNullOrWhiteSpace(HintText);
            _hintBlock.IsVisible = hasHint;
            _hintBlock.Text = HintText;
        }
    }

    private void PushPaletteToStage()
    {
        var palette = new ServerRackPalette(
            ExtractColor(FrameHighlightBrush, Oklch.ToColor(0.33, 0, 0)),
            ExtractColor(FrameBrush, Oklch.ToColor(0.25, 0, 0)),
            ExtractColor(FrameShadowBrush, Oklch.ToColor(0.19, 0, 0)),
            ExtractColor(CavityBrush, Oklch.ToColor(0.11, 0, 0)),
            ExtractColor(MetalHighlightBrush, Oklch.ToColor(0.955, 0, 0)),
            ExtractColor(MetalBrush, Oklch.ToColor(0.88, 0, 0)),
            ExtractColor(MetalShadowBrush, Oklch.ToColor(0.785, 0, 0)),
            ExtractColor(TopSheenBrush, Oklch.ToColor(1.0, 0, 0, 0.34)),
            ExtractColor(BottomShadeBrush, Oklch.ToColor(0.0, 0, 0, 0.08)),
            ExtractColor(EnvironmentHighlightBrush, Oklch.ToColor(1.0, 0, 0, 0.18)),
            ExtractColor(EnvironmentShadowBrush, Oklch.ToColor(0.0, 0, 0, 0.05)),
            ExtractColor(BevelHighlightBrush, Oklch.ToColor(1.0, 0, 0, 0.85)),
            ExtractColor(BevelShadowBrush, Oklch.ToColor(0.0, 0, 0, 0.30)),
            ExtractColor(BevelSideBrush, Oklch.ToColor(1.0, 0, 0, 0.40)),
            ExtractColor(CreaseHighlightBrush, Oklch.ToColor(1.0, 0, 0, 0.50)),
            ExtractColor(CreaseShadowBrush, Oklch.ToColor(0.0, 0, 0, 0.16)),
            ExtractColor(InkBrush, Oklch.ToColor(0.29, 0, 0)),
            ExtractColor(InkSoftBrush, Oklch.ToColor(0.46, 0, 0)),
            ExtractColor(EmbossBrush, Oklch.ToColor(1.0, 0, 0, 0.65)),
            EmbossOffsetY,
            ExtractColor(VentHoleBrush, Oklch.ToColor(0.19, 0, 0)),
            ExtractColor(VentEdgeBrush, Oklch.ToColor(1.0, 0, 0, 0.45)),
            ExtractColor(SpecularBrush, Oklch.ToColor(1.0, 0, 0, 0.70)),
            ExtractColor(SpecularSoftBrush, Oklch.ToColor(1.0, 0, 0, 0.28)),
            ExtractColor(ScrewHighlightBrush, Oklch.ToColor(0.98, 0, 0)),
            ExtractColor(ScrewBrush, Oklch.ToColor(0.83, 0, 0)),
            ExtractColor(ScrewShadowBrush, Oklch.ToColor(0.60, 0, 0)),
            ExtractColor(ScrewSlotBrush, Oklch.ToColor(0.25, 0, 0, 0.85)),
            ExtractColor(PowerBezelBrush, Oklch.ToColor(0.55, 0, 0)),
            ExtractColor(DropShadowBrush, Oklch.ToColor(0.0, 0, 0, 0.40)),
            ExtractColor(VeilBrush, Oklch.ToColor(0.14, 0, 0, 0.38)),
            ExtractColor(FloorShadowBrush, Oklch.ToColor(0.0, 0, 0, 0.30)),
            ExtractColor(AccentBrush ?? Series1Brush, Oklch.ToColor(0.60, 0.18, 255)),
            ExtractColor(SuccessBrush, Oklch.ToColor(0.62, 0.17, 145)),
            ExtractColor(WarningBrush, Oklch.ToColor(0.75, 0.16, 75)),
            ExtractColor(FocusRingBrush, Oklch.ToColor(0.60, 0.18, 255)),
            ExtractColor(Background, Colors.White));

        _stage.UpdatePalette(palette, FontFamily, TypeXS, TypeSM, TypeBase);
    }

    private static Color ExtractColor(IBrush? brush, Color fallback)
        => brush is ISolidColorBrush solid ? solid.Color : fallback;
}
