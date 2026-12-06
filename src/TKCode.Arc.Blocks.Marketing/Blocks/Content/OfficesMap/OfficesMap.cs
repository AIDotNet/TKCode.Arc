using System.Collections.Specialized;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

/// <summary>
/// A marketing block showing a company's global offices on a dotted world map shaded by real astronomical solar
/// daylight, with pulsing beacons on open offices, live local clocks, curved arcs between cities, and a detail card
/// that glides on a velocity-preserving spring from office to office.
/// </summary>
[TemplatePart(StagePart, typeof(OfficesMapStagePanel))]
[TemplatePart(CityTabsPart, typeof(GlidingPillBar))]
[TemplatePart(CompactCardPart, typeof(OfficesMapCard))]
[TemplatePart(AnnouncerPart, typeof(SiteAnnouncer))]
[PseudoClasses(CompactPseudoClass, HasSelectionPseudoClass, HasOpenOfficesPseudoClass, DaylightOffPseudoClass)]
public class OfficesMap : TemplatedControl
{
    /// <summary>Name of the map stage template part hosting the dotted canvas, markers, and floating card.</summary>
    public const string StagePart = "PART_Stage";

    /// <summary>Name of the compact-mode city tab bar template part.</summary>
    public const string CityTabsPart = "PART_CityTabs";

    /// <summary>Name of the compact-mode docked detail card template part.</summary>
    public const string CompactCardPart = "PART_CompactCard";

    /// <summary>Name of the polite screen-reader live region template part.</summary>
    public const string AnnouncerPart = "PART_Announcer";

    /// <summary>Set below 620px width: map labels hide, markers shrink, and the card docks under a city-tab bar.</summary>
    public const string CompactPseudoClass = ":compact";

    /// <summary>Set while an office is selected and its detail card is open.</summary>
    public const string HasSelectionPseudoClass = ":has-selection";

    /// <summary>Set while at least one visible office is currently open.</summary>
    public const string HasOpenOfficesPseudoClass = ":has-open";

    /// <summary>Set while <see cref="ShowDaylight"/> is false.</summary>
    public const string DaylightOffPseudoClass = ":daylight-off";

    /// <summary>Width threshold below which the block switches to the compact city-tabs + docked-card layout (620px).</summary>
    internal const double CompactBreakpoint = 620.0;

    private static readonly TimeSpan s_clockInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan s_autoCycleInterval = TimeSpan.FromSeconds(5);

    #region Public properties & events

    /// <summary>The offices plotted on the map. When null, built-in global sample offices are displayed.</summary>
    public static readonly StyledProperty<IList<OfficeLocation>?> OfficesProperty =
        AvaloniaProperty.Register<OfficesMap, IList<OfficeLocation>?>(nameof(Offices));

    /// <summary>Identifier of the currently selected office whose detail card is open (two-way); null closes the card.</summary>
    public static readonly StyledProperty<string?> SelectedOfficeIdProperty =
        AvaloniaProperty.Register<OfficesMap, string?>(nameof(SelectedOfficeId), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Section heading displayed above the map; null or empty hides it.</summary>
    public static readonly StyledProperty<string?> HeadingProperty =
        AvaloniaProperty.Register<OfficesMap, string?>(nameof(Heading), "Six offices, one working day");

    /// <summary>Supporting subtitle displayed beneath <see cref="Heading"/>; null or empty hides it.</summary>
    public static readonly StyledProperty<string?> SubtitleProperty =
        AvaloniaProperty.Register<OfficesMap, string?>(nameof(Subtitle),
            "Shaded by real-time sunlight. Pick any city to see local hours, open status, and who works there.");

    /// <summary>
    /// Optional fixed UTC timestamp used for solar daylight shading, local clocks, and open-hours status.
    /// Leave null to track the live UTC clock.
    /// </summary>
    public static readonly StyledProperty<DateTimeOffset?> ReferenceTimeUtcProperty =
        AvaloniaProperty.Register<OfficesMap, DateTimeOffset?>(nameof(ReferenceTimeUtc));

    /// <summary>Whether land dots are shaded by the real-time solar daylight terminator (default <c>true</c>).</summary>
    public static readonly StyledProperty<bool> ShowDaylightProperty =
        AvaloniaProperty.Register<OfficesMap, bool>(nameof(ShowDaylight), true);

    /// <summary>Whether curved arcs connect the active office to sibling offices and animate between open cities (default <c>true</c>).</summary>
    public static readonly StyledProperty<bool> ShowArcsProperty =
        AvaloniaProperty.Register<OfficesMap, bool>(nameof(ShowArcs), true);

    /// <summary>Whether live local times are shown on desktop markers and the detail card (default <c>true</c>).</summary>
    public static readonly StyledProperty<bool> ShowLocalTimeProperty =
        AvaloniaProperty.Register<OfficesMap, bool>(nameof(ShowLocalTime), true);

    /// <summary>Local weekday hour (0–23, inclusive) when offices open (default <c>9</c>).</summary>
    public static readonly StyledProperty<int> OpenHourStartProperty =
        AvaloniaProperty.Register<OfficesMap, int>(nameof(OpenHourStart), 9);

    /// <summary>Local weekday hour (1–24, exclusive) when offices close (default <c>18</c>).</summary>
    public static readonly StyledProperty<int> OpenHourEndProperty =
        AvaloniaProperty.Register<OfficesMap, int>(nameof(OpenHourEnd), 18);

    /// <summary>Whether the block automatically cycles selection across offices while idle under full motion (default <c>false</c>).</summary>
    public static readonly StyledProperty<bool> AutoCycleProperty =
        AvaloniaProperty.Register<OfficesMap, bool>(nameof(AutoCycle), false);

    /// <summary>The currently selected visible office, or null when no office is selected.</summary>
    public static readonly DirectProperty<OfficesMap, OfficeLocation?> SelectedOfficeProperty =
        AvaloniaProperty.RegisterDirect<OfficesMap, OfficeLocation?>(nameof(SelectedOffice), o => o.SelectedOffice);

    /// <summary>Number of visible offices currently within weekday open hours.</summary>
    public static readonly DirectProperty<OfficesMap, int> OpenOfficeCountProperty =
        AvaloniaProperty.RegisterDirect<OfficesMap, int>(nameof(OpenOfficeCount), o => o.OpenOfficeCount);

    /// <summary>Sum of <see cref="OfficeLocation.Headcount"/> across visible offices.</summary>
    public static readonly DirectProperty<OfficesMap, int> TotalHeadcountProperty =
        AvaloniaProperty.RegisterDirect<OfficesMap, int>(nameof(TotalHeadcount), o => o.TotalHeadcount);

    /// <summary>Formatted live summary of open offices and team headcount shown in the header badge.</summary>
    public static readonly DirectProperty<OfficesMap, string> OpenSummaryTextProperty =
        AvaloniaProperty.RegisterDirect<OfficesMap, string>(nameof(OpenSummaryText), o => o.OpenSummaryText);

    /// <summary>Raised whenever the selected office changes (by user interaction or programmatically).</summary>
    public static readonly RoutedEvent<OfficeSelectionChangedEventArgs> SelectionChangedEvent =
        RoutedEvent.Register<OfficesMap, OfficeSelectionChangedEventArgs>(nameof(SelectionChanged), RoutingStrategies.Bubble);

    /// <summary>Raised when the user activates an office (action link, Enter/Space, or clicking the selected beacon).</summary>
    public static readonly RoutedEvent<OfficeInvokedEventArgs> OfficeInvokedEvent =
        RoutedEvent.Register<OfficesMap, OfficeInvokedEventArgs>(nameof(OfficeInvoked), RoutingStrategies.Bubble);

    /// <inheritdoc cref="OfficesProperty"/>
    public IList<OfficeLocation>? Offices { get => GetValue(OfficesProperty); set => SetValue(OfficesProperty, value); }

    /// <inheritdoc cref="SelectedOfficeIdProperty"/>
    public string? SelectedOfficeId { get => GetValue(SelectedOfficeIdProperty); set => SetValue(SelectedOfficeIdProperty, value); }

    /// <inheritdoc cref="HeadingProperty"/>
    public string? Heading { get => GetValue(HeadingProperty); set => SetValue(HeadingProperty, value); }

    /// <inheritdoc cref="SubtitleProperty"/>
    public string? Subtitle { get => GetValue(SubtitleProperty); set => SetValue(SubtitleProperty, value); }

    /// <inheritdoc cref="ReferenceTimeUtcProperty"/>
    public DateTimeOffset? ReferenceTimeUtc { get => GetValue(ReferenceTimeUtcProperty); set => SetValue(ReferenceTimeUtcProperty, value); }

    /// <inheritdoc cref="ShowDaylightProperty"/>
    public bool ShowDaylight { get => GetValue(ShowDaylightProperty); set => SetValue(ShowDaylightProperty, value); }

    /// <inheritdoc cref="ShowArcsProperty"/>
    public bool ShowArcs { get => GetValue(ShowArcsProperty); set => SetValue(ShowArcsProperty, value); }

    /// <inheritdoc cref="ShowLocalTimeProperty"/>
    public bool ShowLocalTime { get => GetValue(ShowLocalTimeProperty); set => SetValue(ShowLocalTimeProperty, value); }

    /// <inheritdoc cref="OpenHourStartProperty"/>
    public int OpenHourStart { get => GetValue(OpenHourStartProperty); set => SetValue(OpenHourStartProperty, value); }

    /// <inheritdoc cref="OpenHourEndProperty"/>
    public int OpenHourEnd { get => GetValue(OpenHourEndProperty); set => SetValue(OpenHourEndProperty, value); }

    /// <inheritdoc cref="AutoCycleProperty"/>
    public bool AutoCycle { get => GetValue(AutoCycleProperty); set => SetValue(AutoCycleProperty, value); }

    /// <inheritdoc cref="SelectedOfficeProperty"/>
    public OfficeLocation? SelectedOffice
    {
        get => _selectedOffice;
        private set => SetAndRaise(SelectedOfficeProperty, ref _selectedOffice, value);
    }

    /// <inheritdoc cref="OpenOfficeCountProperty"/>
    public int OpenOfficeCount
    {
        get => _openOfficeCount;
        private set => SetAndRaise(OpenOfficeCountProperty, ref _openOfficeCount, value);
    }

    /// <inheritdoc cref="TotalHeadcountProperty"/>
    public int TotalHeadcount
    {
        get => _totalHeadcount;
        private set => SetAndRaise(TotalHeadcountProperty, ref _totalHeadcount, value);
    }

    /// <inheritdoc cref="OpenSummaryTextProperty"/>
    public string OpenSummaryText
    {
        get => _openSummaryText;
        private set => SetAndRaise(OpenSummaryTextProperty, ref _openSummaryText, value);
    }

    /// <inheritdoc cref="SelectionChangedEvent"/>
    public event EventHandler<OfficeSelectionChangedEventArgs>? SelectionChanged
    {
        add => AddHandler(SelectionChangedEvent, value);
        remove => RemoveHandler(SelectionChangedEvent, value);
    }

    /// <inheritdoc cref="OfficeInvokedEvent"/>
    public event EventHandler<OfficeInvokedEventArgs>? OfficeInvoked
    {
        add => AddHandler(OfficeInvokedEvent, value);
        remove => RemoveHandler(OfficeInvokedEvent, value);
    }

    #endregion

    private static readonly IReadOnlyList<OfficeLocation> s_defaultOffices = OfficesMapDefaults.Create();

    private readonly List<OfficeLocation> _visibleOffices = new();
    private readonly List<OfficeClockSnapshot> _clocks = new();
    private readonly List<OfficesMapMarker> _markers = new();
    private readonly List<OfficeLocation> _observedItems = new();

    private OfficesMapStagePanel? _stage;
    private GlidingPillBar? _cityTabs;
    private OfficesMapCard? _compactCard;
    private SiteAnnouncer? _announcer;
    private INotifyCollectionChanged? _observedCollection;
    private DispatcherTimer? _clockTimer;
    private DispatcherTimer? _cycleTimer;

    private OfficeLocation? _selectedOffice;
    private int _openOfficeCount;
    private int _totalHeadcount;
    private string _openSummaryText = string.Empty;
    private SolarState _solarState;
    private int _selectedIndex = -1;
    private int _hoveredIndex = -1;
    private bool _isCompact;
    private bool _isPointerInside;
    private bool _suppressSelectionEvent;
    private bool _initialSelectionApplied;
    private bool _returningFocusOnEscape;

    /// <summary>Creates an <see cref="OfficesMap"/> initialized with the built-in global sample offices.</summary>
    public OfficesMap()
    {
        RebuildOfficesData(rebuildVisuals: false);
    }

    /// <summary>Visible offices currently plotted on the map, ordered west to east by longitude.</summary>
    public IReadOnlyList<OfficeLocation> EffectiveOffices => _visibleOffices;

    /// <summary>The UTC instant currently driving daylight shading and office local times.</summary>
    public DateTimeOffset EffectiveTimeUtc => ReferenceTimeUtc ?? DateTimeOffset.UtcNow;

    internal OfficesMapStagePanel? Stage => _stage;

    internal OfficesMapCanvas? Canvas => _stage?.Canvas;

    internal OfficesMapCard? FloatingCard => _stage?.FloatingCard;

    internal OfficesMapCard? CompactCard => _compactCard;

    internal GlidingPillBar? CityTabs => _cityTabs;

    internal SiteAnnouncer? Announcer => _announcer;

    internal IReadOnlyList<OfficesMapMarker> Markers => _markers;

    internal IReadOnlyList<OfficeClockSnapshot> Clocks => _clocks;

    internal SolarState CurrentSolarState => _solarState;

    /// <summary>
    /// Selects the visible, enabled office matching <paramref name="id"/>, or clears selection when
    /// <paramref name="id"/> is null or empty. Returns <c>true</c> if the selection was accepted.
    /// </summary>
    /// <param name="id">Office identifier to select, or null to close the detail card.</param>
    public bool SelectOffice(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            var hadSelection = SelectedOfficeId is not null;
            SetCurrentValue(SelectedOfficeIdProperty, null);
            return hadSelection;
        }

        var idx = FindOfficeIndexById(id);
        if (idx < 0 || !_visibleOffices[idx].IsEnabled)
        {
            return false;
        }

        SetCurrentValue(SelectedOfficeIdProperty, _visibleOffices[idx].Id);
        return true;
    }

    /// <summary>Advances selection to the next enabled office moving west to east (wrapping around).</summary>
    /// <returns>The newly selected office, or null when no enabled offices exist.</returns>
    public OfficeLocation? NextOffice() => StepSelection(delta: 1);

    /// <summary>Moves selection to the previous enabled office moving east to west (wrapping around).</summary>
    /// <returns>The newly selected office, or null when no enabled offices exist.</returns>
    public OfficeLocation? PreviousOffice() => StepSelection(delta: -1);

    /// <summary>Clears <see cref="SelectedOfficeId"/> and closes the office detail card.</summary>
    public void ClearSelection() => SetCurrentValue(SelectedOfficeIdProperty, null);

    /// <summary>Re-evaluates solar daylight shading, local clocks, and open-hours counts for the current time.</summary>
    internal void RefreshClock()
    {
        EvaluateClocksAndSolar();
        PushSceneToVisuals(animateCardGlide: false, animateCardSwap: false);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        UnhookTemplateParts();

        _stage = e.NameScope.Find<OfficesMapStagePanel>(StagePart);
        _cityTabs = e.NameScope.Find<GlidingPillBar>(CityTabsPart);
        _compactCard = e.NameScope.Find<OfficesMapCard>(CompactCardPart);
        _announcer = e.NameScope.Find<SiteAnnouncer>(AnnouncerPart);

        if (_stage is not null)
        {
            _stage.Canvas.BackgroundClicked += OnCanvasBackgroundClicked;
            _stage.FloatingCard.CloseRequested += OnCardCloseRequested;
            _stage.FloatingCard.ActionRequested += OnCardActionRequested;
        }
        if (_cityTabs is not null)
        {
            _cityTabs.ItemPressed += OnCityTabPressed;
        }
        if (_compactCard is not null)
        {
            _compactCard.CloseRequested += OnCardCloseRequested;
            _compactCard.ActionRequested += OnCardActionRequested;
        }

        RebuildOfficesData(rebuildVisuals: true);

        if (!_initialSelectionApplied)
        {
            _initialSelectionApplied = true;
            if (!IsSet(SelectedOfficeIdProperty))
            {
                var initial = FindDefaultOffice();
                if (initial is not null)
                {
                    _suppressSelectionEvent = true;
                    try
                    {
                        SetCurrentValue(SelectedOfficeIdProperty, initial.Id);
                    }
                    finally
                    {
                        _suppressSelectionEvent = false;
                    }
                }
            }
        }

        UpdateSelectedState(animateGlide: false, animateSwap: false);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ObserveOfficesSource();
        UpdateTimers();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        UnobserveOfficesSource();
        StopTimers();
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        _isPointerInside = true;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _isPointerInside = false;
        if (_hoveredIndex != -1)
        {
            _hoveredIndex = -1;
            _stage?.Canvas.SetHoveredIndex(-1);
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == OfficesProperty)
        {
            ObserveOfficesSource();
            RebuildOfficesData(rebuildVisuals: true);
        }
        else if (change.Property == SelectedOfficeIdProperty)
        {
            var oldId = change.GetOldValue<string?>();
            var newId = change.GetNewValue<string?>();
            OnSelectedOfficeIdChanged(oldId, newId);
        }
        else if (change.Property == ReferenceTimeUtcProperty ||
                 change.Property == OpenHourStartProperty ||
                 change.Property == OpenHourEndProperty)
        {
            RefreshClock();
            UpdateTimers();
        }
        else if (change.Property == ShowDaylightProperty)
        {
            PseudoClasses.Set(DaylightOffPseudoClass, !ShowDaylight);
            PushSceneToVisuals(animateCardGlide: false, animateCardSwap: false);
        }
        else if (change.Property == ShowArcsProperty || change.Property == ShowLocalTimeProperty)
        {
            PushSceneToVisuals(animateCardGlide: false, animateCardSwap: false);
        }
        else if (change.Property == AutoCycleProperty || change.Property == ArcMotion.LevelProperty)
        {
            UpdateTimers();
        }
        else if (change.Property == BoundsProperty)
        {
            var width = Bounds.Width;
            var compact = width > 0 && width < CompactBreakpoint;
            if (compact != _isCompact)
            {
                _isCompact = compact;
                PseudoClasses.Set(CompactPseudoClass, compact);
                PushSceneToVisuals(animateCardGlide: false, animateCardSwap: false);
            }
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (SelectedOffice is not null)
            {
                var returnIndex = _selectedIndex;
                var returnWithKeyboard = IsKeyboardFocusWithin;
                ClearSelection();
                if (returnWithKeyboard && returnIndex >= 0 && returnIndex < _markers.Count && _markers[returnIndex].IsEnabled)
                {
                    _returningFocusOnEscape = true;
                    try
                    {
                        _markers[returnIndex].Focus(NavigationMethod.Tab);
                    }
                    finally
                    {
                        _returningFocusOnEscape = false;
                    }
                }
                e.Handled = true;
            }
            return;
        }

        var fromMarker = e.Source as OfficesMapMarker;
        if (fromMarker is null && !ReferenceEquals(e.Source, this))
        {
            return;
        }

        var targetIndex = e.Key switch
        {
            Key.Right => FindAdjacentEnabledIndex(fromMarker?.Index ?? _selectedIndex, +1),
            Key.Left => FindAdjacentEnabledIndex(fromMarker?.Index ?? _selectedIndex, -1),
            Key.Home => FindEdgeEnabledIndex(first: true),
            Key.End => FindEdgeEnabledIndex(first: false),
            _ => -2
        };

        if (targetIndex == -2)
        {
            return;
        }

        e.Handled = true;
        if (targetIndex >= 0 && targetIndex < _visibleOffices.Count)
        {
            SetCurrentValue(SelectedOfficeIdProperty, _visibleOffices[targetIndex].Id);
            if (targetIndex < _markers.Count)
            {
                _markers[targetIndex].Focus(NavigationMethod.Directional);
            }
        }
    }

    private void OnSelectedOfficeIdChanged(string? oldId, string? newId)
    {
        var previousOffice = _selectedOffice;
        UpdateSelectedState(animateGlide: true, animateSwap: true);

        if (_suppressSelectionEvent || string.Equals(oldId, newId, StringComparison.Ordinal))
        {
            return;
        }

        RaiseEvent(new OfficeSelectionChangedEventArgs(
            SelectionChangedEvent,
            previousOffice,
            _selectedOffice,
            oldId,
            newId));

        if (_selectedOffice is { } selected && _selectedIndex >= 0 && _selectedIndex < _clocks.Count)
        {
            var clock = _clocks[_selectedIndex];
            var timeNote = ShowLocalTime ? $", {clock.FormattedTime}" : string.Empty;
            _announcer?.Announce($"{selected.City}{timeNote}, {(clock.IsOpen ? "open" : "after hours")}");
        }
    }

    private void UpdateSelectedState(bool animateGlide, bool animateSwap)
    {
        var id = SelectedOfficeId;
        var idx = string.IsNullOrWhiteSpace(id) ? -1 : FindOfficeIndexById(id);
        if (idx >= 0 && !_visibleOffices[idx].IsEnabled)
        {
            idx = -1;
        }

        _selectedIndex = idx;
        SelectedOffice = idx >= 0 ? _visibleOffices[idx] : null;
        PseudoClasses.Set(HasSelectionPseudoClass, SelectedOffice is not null);
        PushSceneToVisuals(animateCardGlide: animateGlide, animateCardSwap: animateSwap);
    }

    private void RebuildOfficesData(bool rebuildVisuals)
    {
        _visibleOffices.Clear();
        IEnumerable<OfficeLocation> source = (IEnumerable<OfficeLocation>?)Offices ?? s_defaultOffices;
        var indexed = new List<(OfficeLocation Office, int OriginalIndex)>();
        var order = 0;
        foreach (var office in source)
        {
            if (office is not null && office.IsVisible)
            {
                indexed.Add((office, order));
            }
            order++;
        }

        // West-to-east ordering by longitude (stable tie-breaker on original index).
        indexed.Sort(static (a, b) =>
        {
            var lonCmp = a.Office.Longitude.CompareTo(b.Office.Longitude);
            return lonCmp != 0 ? lonCmp : a.OriginalIndex.CompareTo(b.OriginalIndex);
        });

        for (var i = 0; i < indexed.Count; i++)
        {
            _visibleOffices.Add(indexed[i].Office);
        }

        EvaluateClocksAndSolar();

        if (rebuildVisuals)
        {
            RebuildMarkersAndTabs();
            UpdateSelectedState(animateGlide: false, animateSwap: false);
        }
        else
        {
            var id = SelectedOfficeId;
            var idx = string.IsNullOrWhiteSpace(id) ? -1 : FindOfficeIndexById(id);
            if (idx >= 0 && !_visibleOffices[idx].IsEnabled)
            {
                idx = -1;
            }
            _selectedIndex = idx;
            SelectedOffice = idx >= 0 ? _visibleOffices[idx] : null;
        }
    }

    private void EvaluateClocksAndSolar()
    {
        var utc = EffectiveTimeUtc;
        _solarState = OfficesMapWorldData.ComputeSolarState(utc);
        var openStart = OpenHourStart;
        var openEnd = OpenHourEnd;

        _clocks.Clear();
        var openCount = 0;
        var totalHeadcount = 0;
        for (var i = 0; i < _visibleOffices.Count; i++)
        {
            var office = _visibleOffices[i];
            var snapshot = OfficeClock.Evaluate(office, utc, openStart, openEnd, in _solarState);
            _clocks.Add(snapshot);
            if (snapshot.IsOpen)
            {
                openCount++;
            }
            if (office.Headcount > 0)
            {
                totalHeadcount += office.Headcount;
            }
        }

        var prevOpen = OpenOfficeCount;
        OpenOfficeCount = openCount;
        TotalHeadcount = totalHeadcount;
        PseudoClasses.Set(HasOpenOfficesPseudoClass, openCount > 0);
        OpenSummaryText = FormatOpenSummary(openCount, _visibleOffices.Count, totalHeadcount);

        if (prevOpen != openCount && _visibleOffices.Count > 0 && IsLoaded)
        {
            _announcer?.Announce(OpenSummaryText);
        }
    }

    private void RebuildMarkersAndTabs()
    {
        for (var i = 0; i < _markers.Count; i++)
        {
            UnhookMarker(_markers[i]);
        }
        _markers.Clear();

        for (var i = 0; i < _visibleOffices.Count; i++)
        {
            var marker = new OfficesMapMarker(i, _visibleOffices[i]);
            marker.HoverChanged += OnMarkerHoverChanged;
            marker.Focused += OnMarkerFocused;
            marker.Clicked += OnMarkerClicked;
            marker.KeyInvoked += OnMarkerKeyInvoked;
            _markers.Add(marker);
        }

        _stage?.SetMarkers(_markers);

        if (_cityTabs is not null)
        {
            var labels = new string[_visibleOffices.Count];
            for (var i = 0; i < _visibleOffices.Count; i++)
            {
                labels[i] = _visibleOffices[i].City;
            }
            _cityTabs.SetItems(labels, i =>
            {
                var o = _visibleOffices[i];
                return string.IsNullOrWhiteSpace(o.Country) ? o.City : $"{o.City}, {o.Country}";
            });
            for (var i = 0; i < _cityTabs.Buttons.Count && i < _visibleOffices.Count; i++)
            {
                _cityTabs.Buttons[i].IsEnabled = _visibleOffices[i].IsEnabled;
            }
        }
    }

    private void PushSceneToVisuals(bool animateCardGlide, bool animateCardSwap)
    {
        var firstEnabled = FindEdgeEnabledIndex(first: true);
        var tabStopIndex = _selectedIndex >= 0 ? _selectedIndex : firstEnabled;

        for (var i = 0; i < _markers.Count && i < _clocks.Count; i++)
        {
            var clock = _clocks[i];
            _markers[i].UpdateState(
                in clock,
                isSelected: i == _selectedIndex,
                isTabStop: i == tabStopIndex,
                showLocalTime: ShowLocalTime);
        }

        if (_cityTabs is not null)
        {
            _cityTabs.SelectedIndex = _selectedIndex;
        }

        if (_selectedIndex >= 0 && _selectedIndex < _visibleOffices.Count && _selectedIndex < _clocks.Count)
        {
            var office = _visibleOffices[_selectedIndex];
            var clock = _clocks[_selectedIndex];
            _stage?.FloatingCard.BindOffice(office, in clock, ShowLocalTime, animateSwap: animateCardSwap && !_isCompact);
            _compactCard?.BindOffice(office, in clock, ShowLocalTime, animateSwap: animateCardSwap && _isCompact);
        }

        if (_stage is not null)
        {
            _stage.Canvas.UpdateScene(
                _visibleOffices,
                _clocks,
                in _solarState,
                _selectedIndex,
                _hoveredIndex,
                ShowDaylight,
                ShowArcs,
                ShowLocalTime,
                _isCompact);
            _stage.UpdateSelection(_selectedIndex, _isCompact, animateGlide: animateCardGlide);
        }
    }

    private OfficeLocation? StepSelection(int delta)
    {
        var target = FindAdjacentEnabledIndex(_selectedIndex, delta);
        if (target < 0)
        {
            return null;
        }
        SetCurrentValue(SelectedOfficeIdProperty, _visibleOffices[target].Id);
        return _visibleOffices[target];
    }

    private int FindOfficeIndexById(string id)
    {
        for (var i = 0; i < _visibleOffices.Count; i++)
        {
            if (string.Equals(_visibleOffices[i].Id, id, StringComparison.Ordinal))
            {
                return i;
            }
        }
        return -1;
    }

    private OfficeLocation? FindDefaultOffice()
    {
        for (var i = 0; i < _visibleOffices.Count; i++)
        {
            if (_visibleOffices[i].IsEnabled && _visibleOffices[i].IsHeadquarters)
            {
                return _visibleOffices[i];
            }
        }
        var first = FindEdgeEnabledIndex(first: true);
        return first >= 0 ? _visibleOffices[first] : null;
    }

    private int FindEdgeEnabledIndex(bool first)
    {
        if (first)
        {
            for (var i = 0; i < _visibleOffices.Count; i++)
            {
                if (_visibleOffices[i].IsEnabled)
                {
                    return i;
                }
            }
            return -1;
        }

        for (var i = _visibleOffices.Count - 1; i >= 0; i--)
        {
            if (_visibleOffices[i].IsEnabled)
            {
                return i;
            }
        }
        return -1;
    }

    private int FindAdjacentEnabledIndex(int fromIndex, int delta)
    {
        var count = _visibleOffices.Count;
        if (count == 0)
        {
            return -1;
        }
        if (fromIndex < 0 || fromIndex >= count)
        {
            return FindEdgeEnabledIndex(first: delta >= 0);
        }

        for (var step = 1; step <= count; step++)
        {
            var candidate = ((fromIndex + delta * step) % count + count) % count;
            if (_visibleOffices[candidate].IsEnabled)
            {
                return candidate;
            }
        }
        return -1;
    }

    private void OnMarkerHoverChanged(int index, bool entered)
    {
        var next = entered ? index : (_hoveredIndex == index ? -1 : _hoveredIndex);
        if (_hoveredIndex != next)
        {
            _hoveredIndex = next;
            _stage?.Canvas.SetHoveredIndex(_hoveredIndex);
        }
    }

    private void OnMarkerFocused(int index, NavigationMethod method)
    {
        if (_returningFocusOnEscape || (uint)index >= (uint)_visibleOffices.Count || !_visibleOffices[index].IsEnabled)
        {
            return;
        }
        // Spec: keyboard focusing an office marker opens its card.
        if (method is NavigationMethod.Tab or NavigationMethod.Directional)
        {
            SetCurrentValue(SelectedOfficeIdProperty, _visibleOffices[index].Id);
        }
    }

    private void OnMarkerClicked(int index)
    {
        if ((uint)index >= (uint)_visibleOffices.Count || !_visibleOffices[index].IsEnabled)
        {
            return;
        }
        var office = _visibleOffices[index];
        var wasSelected = _selectedIndex == index;
        SetCurrentValue(SelectedOfficeIdProperty, office.Id);
        if (wasSelected)
        {
            RaiseEvent(new OfficeInvokedEventArgs(OfficeInvokedEvent, office));
        }
    }

    private void OnMarkerKeyInvoked(int index)
    {
        if ((uint)index >= (uint)_visibleOffices.Count || !_visibleOffices[index].IsEnabled)
        {
            return;
        }
        var office = _visibleOffices[index];
        SetCurrentValue(SelectedOfficeIdProperty, office.Id);
        RaiseEvent(new OfficeInvokedEventArgs(OfficeInvokedEvent, office));
    }

    private void OnCityTabPressed(int index)
    {
        if ((uint)index >= (uint)_visibleOffices.Count || !_visibleOffices[index].IsEnabled)
        {
            return;
        }
        SetCurrentValue(SelectedOfficeIdProperty, _visibleOffices[index].Id);
    }

    private void OnCanvasBackgroundClicked(object? sender, EventArgs e) => ClearSelection();

    private void OnCardCloseRequested(object? sender, EventArgs e) => ClearSelection();

    private void OnCardActionRequested(object? sender, EventArgs e)
    {
        if (SelectedOffice is { IsEnabled: true } office)
        {
            RaiseEvent(new OfficeInvokedEventArgs(OfficeInvokedEvent, office));
        }
    }

    private void UnhookTemplateParts()
    {
        if (_stage is not null)
        {
            _stage.Canvas.BackgroundClicked -= OnCanvasBackgroundClicked;
            _stage.FloatingCard.CloseRequested -= OnCardCloseRequested;
            _stage.FloatingCard.ActionRequested -= OnCardActionRequested;
        }
        if (_cityTabs is not null)
        {
            _cityTabs.ItemPressed -= OnCityTabPressed;
        }
        if (_compactCard is not null)
        {
            _compactCard.CloseRequested -= OnCardCloseRequested;
            _compactCard.ActionRequested -= OnCardActionRequested;
        }
        for (var i = 0; i < _markers.Count; i++)
        {
            UnhookMarker(_markers[i]);
        }
        _markers.Clear();
    }

    private void UnhookMarker(OfficesMapMarker marker)
    {
        marker.HoverChanged -= OnMarkerHoverChanged;
        marker.Focused -= OnMarkerFocused;
        marker.Clicked -= OnMarkerClicked;
        marker.KeyInvoked -= OnMarkerKeyInvoked;
    }

    // Observe external collections and items only while attached to the visual tree so detached maps never leak.
    private void ObserveOfficesSource()
    {
        UnobserveOfficesSource();
        if (TopLevel.GetTopLevel(this) is null || Offices is not { } list)
        {
            return;
        }
        if (list is INotifyCollectionChanged observable)
        {
            _observedCollection = observable;
            _observedCollection.CollectionChanged += OnOfficesCollectionChanged;
        }
        foreach (var item in list)
        {
            if (item is not null)
            {
                item.PropertyChanged += OnOfficeItemPropertyChanged;
                _observedItems.Add(item);
            }
        }
    }

    private void UnobserveOfficesSource()
    {
        if (_observedCollection is not null)
        {
            _observedCollection.CollectionChanged -= OnOfficesCollectionChanged;
            _observedCollection = null;
        }
        for (var i = 0; i < _observedItems.Count; i++)
        {
            _observedItems[i].PropertyChanged -= OnOfficeItemPropertyChanged;
        }
        _observedItems.Clear();
    }

    private void OnOfficesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        ObserveOfficesSource();
        RebuildOfficesData(rebuildVisuals: true);
    }

    private void OnOfficeItemPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        => RebuildOfficesData(rebuildVisuals: true);

    private void UpdateTimers()
    {
        var attached = TopLevel.GetTopLevel(this) is not null;

        if (attached && ReferenceTimeUtc is null)
        {
            _clockTimer ??= CreateTimer(s_clockInterval, OnClockTick);
            if (!_clockTimer.IsEnabled)
            {
                _clockTimer.Start();
            }
        }
        else
        {
            _clockTimer?.Stop();
        }

        if (attached && AutoCycle && ArcMotion.IsFull(this))
        {
            _cycleTimer ??= CreateTimer(s_autoCycleInterval, OnAutoCycleTick);
            if (!_cycleTimer.IsEnabled)
            {
                _cycleTimer.Start();
            }
        }
        else
        {
            _cycleTimer?.Stop();
        }
    }

    private void StopTimers()
    {
        _clockTimer?.Stop();
        _cycleTimer?.Stop();
    }

    private static DispatcherTimer CreateTimer(TimeSpan interval, EventHandler handler)
    {
        var timer = new DispatcherTimer { Interval = interval };
        timer.Tick += handler;
        return timer;
    }

    private void OnClockTick(object? sender, EventArgs e)
    {
        if (ReferenceTimeUtc is null)
        {
            RefreshClock();
        }
    }

    private void OnAutoCycleTick(object? sender, EventArgs e)
    {
        if (!AutoCycle || _isPointerInside || IsKeyboardFocusWithin || !IsEffectivelyVisible || !ArcMotion.IsFull(this))
        {
            return;
        }
        NextOffice();
    }

    internal static string FormatOpenSummary(int openCount, int totalCount, int totalHeadcount)
    {
        if (totalCount == 0)
        {
            return "No offices listed";
        }
        string openPart;
        if (openCount == 0)
        {
            openPart = totalCount == 1 ? "Office after hours" : "All offices after hours";
        }
        else if (openCount == totalCount)
        {
            openPart = totalCount == 1 ? "1 office open now" : string.Create(CultureInfo.InvariantCulture, $"All {totalCount} offices open");
        }
        else
        {
            openPart = string.Create(CultureInfo.InvariantCulture, $"{openCount} of {totalCount} offices open");
        }

        if (totalHeadcount > 0)
        {
            var peopleWord = totalHeadcount == 1 ? "person" : "people";
            return string.Create(CultureInfo.InvariantCulture, $"{openPart} · {totalHeadcount} {peopleWord}");
        }
        return openPart;
    }
}
