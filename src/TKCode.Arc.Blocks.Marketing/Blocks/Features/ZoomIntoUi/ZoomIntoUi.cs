using System.Collections.Specialized;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Metadata;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// A scroll-driven product tour section that flies a smooth logarithmic camera into a live product screen—from the
/// full workspace overview into a chart panel, down to a single breakout data point, and across to the linked thread—
/// with synchronized directional captions, a spotlight vignette, and clickable zoom-level pills at every stop.
/// <code>
/// &lt;arc:ZoomIntoUi Heading="Zoom from overview to signal" /&gt;
/// </code>
/// </summary>
[TemplatePart(StageRegionPart, typeof(Border))]
[TemplatePart(StageRingHostPart, typeof(Panel))]
[TemplatePart(StagePart, typeof(ZoomIntoUiStage))]
[TemplatePart(CustomHostPart, typeof(ContentPresenter))]
[TemplatePart(OverlayPart, typeof(ZoomIntoUiOverlay))]
[TemplatePart(CaptionSwapPart, typeof(ArcContentSwap))]
[TemplatePart(StepsPart, typeof(ZoomIntoUiStepBar))]
[TemplatePart(ProgressFillPart, typeof(Border))]
[TemplatePart(AnnouncerPart, typeof(SiteAnnouncer))]
[PseudoClasses(CompactPseudoClass, NoHeaderPseudoClass, CustomScreenPseudoClass)]
public partial class ZoomIntoUi : TemplatedControl
{
    /// <summary>Template part name of the focusable stage region.</summary>
    public const string StageRegionPart = "PART_StageRegion";

    /// <summary>Template part name of the panel hosting the stage region's lazy keyboard focus ring.</summary>
    public const string StageRingHostPart = "PART_StageRingHost";

    /// <summary>Template part name of the built-in vector product screen.</summary>
    public const string StagePart = "PART_Stage";

    /// <summary>Template part name of the host displaying <see cref="CustomScreenContent"/>.</summary>
    public const string CustomHostPart = "PART_CustomHost";

    /// <summary>Template part name of the spotlight vignette and callout overlay.</summary>
    public const string OverlayPart = "PART_Overlay";

    /// <summary>Template part name of the directional caption swapper.</summary>
    public const string CaptionSwapPart = "PART_CaptionSwap";

    /// <summary>Template part name of the zoom-level step pill container.</summary>
    public const string StepsPart = "PART_Steps";

    /// <summary>Template part name of the smooth tour progress bar fill.</summary>
    public const string ProgressFillPart = "PART_ProgressFill";

    /// <summary>Template part name of the polite screen-reader announcer.</summary>
    public const string AnnouncerPart = "PART_Announcer";

    /// <summary>Pseudo-class applied below <see cref="CompactWidth"/>, moving step pills above the caption and stretching them across.</summary>
    public const string CompactPseudoClass = ":compact";

    /// <summary>Pseudo-class applied when both <see cref="Heading"/> and <see cref="Subtitle"/> are null or empty.</summary>
    public const string NoHeaderPseudoClass = ":no-header";

    /// <summary>Pseudo-class applied while <see cref="CustomScreenContent"/> replaces the built-in vector dashboard.</summary>
    public const string CustomScreenPseudoClass = ":custom-screen";

    /// <summary>The ordered zoom stops in the tour; when null or empty, curated sample stops are shown.</summary>
    public static readonly StyledProperty<IList<ZoomIntoUiStop>?> StopsProperty =
        AvaloniaProperty.Register<ZoomIntoUi, IList<ZoomIntoUiStop>?>(nameof(Stops));

    /// <summary>Normalized tour progress from <c>0</c> (first stop) to <c>1</c> (last stop), two-way bindable and driven automatically when <see cref="TracksScroll"/> is true.</summary>
    public static readonly StyledProperty<double> ProgressProperty =
        AvaloniaProperty.Register<ZoomIntoUi, double>(
            nameof(Progress),
            0.0,
            defaultBindingMode: BindingMode.TwoWay,
            coerce: static (_, v) => double.IsNaN(v) || double.IsInfinity(v) ? 0.0 : Math.Clamp(v, 0.0, 1.0));

    /// <summary>Whether ancestor <see cref="ScrollViewer"/> scrolling and standalone wheel input automatically drive <see cref="Progress"/> (default <c>true</c>).</summary>
    public static readonly StyledProperty<bool> TracksScrollProperty =
        AvaloniaProperty.Register<ZoomIntoUi, bool>(nameof(TracksScroll), true);

    /// <summary>Two-way index of the currently selected visible zoom stop.</summary>
    public static readonly StyledProperty<int> SelectedIndexProperty =
        AvaloniaProperty.Register<ZoomIntoUi, int>(nameof(SelectedIndex), 0, defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Read-only index of the currently active visible zoom stop.</summary>
    public static readonly DirectProperty<ZoomIntoUi, int> ActiveStopIndexProperty =
        AvaloniaProperty.RegisterDirect<ZoomIntoUi, int>(nameof(ActiveStopIndex), static o => o.ActiveStopIndex);

    /// <summary>Read-only reference to the currently active <see cref="ZoomIntoUiStop"/>, or <c>null</c> when none are visible.</summary>
    public static readonly DirectProperty<ZoomIntoUi, ZoomIntoUiStop?> ActiveStopProperty =
        AvaloniaProperty.RegisterDirect<ZoomIntoUi, ZoomIntoUiStop?>(nameof(ActiveStop), static o => o.ActiveStop);

    /// <summary>Optional section heading displayed above the interactive stage; null or empty hides it.</summary>
    public static readonly StyledProperty<string?> HeadingProperty =
        AvaloniaProperty.Register<ZoomIntoUi, string?>(nameof(Heading), "From full workspace to single signal");

    /// <summary>Optional supporting subtitle displayed beneath <see cref="Heading"/>; null or empty hides it.</summary>
    public static readonly StyledProperty<string?> SubtitleProperty =
        AvaloniaProperty.Register<ZoomIntoUi, string?>(
            nameof(Subtitle),
            "Scroll to glide the camera smoothly from the complete dashboard down to one breakout data point.");

    /// <summary>Whether the clickable zoom-level step pills are shown (default <c>true</c>).</summary>
    public static readonly StyledProperty<bool> ShowStepControlsProperty =
        AvaloniaProperty.Register<ZoomIntoUi, bool>(nameof(ShowStepControls), true);

    /// <summary>Optional custom UI surface to fly into instead of the built-in vector product dashboard.</summary>
    public static readonly StyledProperty<object?> CustomScreenContentProperty =
        AvaloniaProperty.Register<ZoomIntoUi, object?>(nameof(CustomScreenContent));

    /// <summary>Accessible label of the section and its focusable interactive stage region.</summary>
    public static readonly StyledProperty<string> LabelProperty =
        AvaloniaProperty.Register<ZoomIntoUi, string>(nameof(Label), "Tidal product tour");

    /// <summary>Width threshold below which the step pills move above the caption and stretch across (default <c>560</c>).</summary>
    public static readonly StyledProperty<double> CompactWidthProperty =
        AvaloniaProperty.Register<ZoomIntoUi, double>(nameof(CompactWidth), 560.0);

    /// <summary>Raised when the active zoom stop changes.</summary>
    public static readonly RoutedEvent<ZoomIntoUiStopChangedEventArgs> ActiveStopChangedEvent =
        RoutedEvent.Register<ZoomIntoUi, ZoomIntoUiStopChangedEventArgs>(nameof(ActiveStopChanged), RoutingStrategies.Bubble);

    /// <summary>Raised when <see cref="SelectedIndex"/> changes to another zoom stop.</summary>
    public static readonly RoutedEvent<ZoomIntoUiStopChangedEventArgs> SelectionChangedEvent =
        RoutedEvent.Register<ZoomIntoUi, ZoomIntoUiStopChangedEventArgs>(nameof(SelectionChanged), RoutingStrategies.Bubble);

    private ZoomIntoUiStop[]? _defaultStops;
    private INotifyCollectionChanged? _observedCollection;
    private readonly List<ZoomIntoUiStop> _observedStops = new();
    private readonly List<ZoomIntoUiStop> _visibleStops = new();
    private readonly List<ZoomIntoUiStepPill> _stepPills = new();

    private Border? _stageRegion;
    private Panel? _stageRingHost;
    private ZoomIntoUiStage? _stage;
    private ContentPresenter? _customHost;
    private ZoomIntoUiOverlay? _overlay;
    private ArcContentSwap? _captionSwap;
    private ZoomIntoUiStepBar? _stepBar;
    private Border? _progressFill;
    private SiteAnnouncer? _announcer;
    private LazyFocusRing? _stageFocusRing;

    private readonly ScaleTransform _customScale = new(1.0, 1.0);
    private readonly TranslateTransform _customTranslate = new(0.0, 0.0);
    private readonly TransformGroup _customTransform;
    private readonly ScaleTransform _progressScale = new(0.0, 1.0);

    private int _activeStopIndex = -1;
    private ZoomIntoUiStop? _activeStop;
    private int _shownCaptionIndex = -1;
    private ZoomIntoUiStop? _shownCaptionStop;
    private int _captionDirection = 1;
    private bool _syncingSelection;

    /// <summary>Initializes a new <see cref="ZoomIntoUi"/> block.</summary>
    public ZoomIntoUi()
    {
        _customTransform = new TransformGroup { Children = { _customScale, _customTranslate } };
        InitializeMotion();
        RefreshStops(initial: true);
    }

    /// <summary>The ordered zoom stops of the tour. When null or empty, curated sample stops are shown.</summary>
    [Content]
    public IList<ZoomIntoUiStop>? Stops
    {
        get => GetValue(StopsProperty);
        set => SetValue(StopsProperty, value);
    }

    /// <summary>The active stop source: <see cref="Stops"/> when non-empty, otherwise the built-in curated stops.</summary>
    public IReadOnlyList<ZoomIntoUiStop> EffectiveStops
    {
        get
        {
            var stops = Stops;
            if (stops is { Count: > 0 })
            {
                return stops is IReadOnlyList<ZoomIntoUiStop> readOnly ? readOnly : new List<ZoomIntoUiStop>(stops);
            }
            _defaultStops ??= ZoomIntoUiDefaults.CreateStops();
            return _defaultStops;
        }
    }

    /// <inheritdoc cref="ProgressProperty"/>
    public double Progress
    {
        get => GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    /// <inheritdoc cref="TracksScrollProperty"/>
    public bool TracksScroll
    {
        get => GetValue(TracksScrollProperty);
        set => SetValue(TracksScrollProperty, value);
    }

    /// <inheritdoc cref="SelectedIndexProperty"/>
    public int SelectedIndex
    {
        get => GetValue(SelectedIndexProperty);
        set => SetValue(SelectedIndexProperty, value);
    }

    /// <inheritdoc cref="ActiveStopIndexProperty"/>
    public int ActiveStopIndex
    {
        get => _activeStopIndex;
        private set => SetAndRaise(ActiveStopIndexProperty, ref _activeStopIndex, value);
    }

    /// <inheritdoc cref="ActiveStopProperty"/>
    public ZoomIntoUiStop? ActiveStop
    {
        get => _activeStop;
        private set => SetAndRaise(ActiveStopProperty, ref _activeStop, value);
    }

    /// <inheritdoc cref="HeadingProperty"/>
    public string? Heading
    {
        get => GetValue(HeadingProperty);
        set => SetValue(HeadingProperty, value);
    }

    /// <inheritdoc cref="SubtitleProperty"/>
    public string? Subtitle
    {
        get => GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    /// <inheritdoc cref="ShowStepControlsProperty"/>
    public bool ShowStepControls
    {
        get => GetValue(ShowStepControlsProperty);
        set => SetValue(ShowStepControlsProperty, value);
    }

    /// <inheritdoc cref="CustomScreenContentProperty"/>
    public object? CustomScreenContent
    {
        get => GetValue(CustomScreenContentProperty);
        set => SetValue(CustomScreenContentProperty, value);
    }

    /// <inheritdoc cref="LabelProperty"/>
    public string Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <inheritdoc cref="CompactWidthProperty"/>
    public double CompactWidth
    {
        get => GetValue(CompactWidthProperty);
        set => SetValue(CompactWidthProperty, value);
    }

    /// <inheritdoc cref="ActiveStopChangedEvent"/>
    public event EventHandler<ZoomIntoUiStopChangedEventArgs>? ActiveStopChanged
    {
        add => AddHandler(ActiveStopChangedEvent, value);
        remove => RemoveHandler(ActiveStopChangedEvent, value);
    }

    /// <inheritdoc cref="SelectionChangedEvent"/>
    public event EventHandler<ZoomIntoUiStopChangedEventArgs>? SelectionChanged
    {
        add => AddHandler(SelectionChangedEvent, value);
        remove => RemoveHandler(SelectionChangedEvent, value);
    }

    internal IReadOnlyList<ZoomIntoUiStop> VisibleStops => _visibleStops;
    internal IReadOnlyList<ZoomIntoUiStepPill> StepPills => _stepPills;
    internal ZoomIntoUiStage? StageView => _stage;
    internal ContentPresenter? CustomHost => _customHost;
    internal ZoomIntoUiOverlay? OverlayView => _overlay;
    internal ArcContentSwap? CaptionSwap => _captionSwap;
    internal ZoomIntoUiStepBar? StepBar => _stepBar;
    internal Border? StageRegion => _stageRegion;
    internal SiteAnnouncer? Announcer => _announcer;
    internal ScaleTransform CustomScaleTransform => _customScale;
    internal TranslateTransform CustomTranslateTransform => _customTranslate;

    /// <summary>Navigates smoothly to the visible stop at <paramref name="index"/> when it is within range and enabled.</summary>
    /// <param name="index">Zero-based index into the visible stops.</param>
    public void GoToStop(int index) => NavigateToStop(index, announce: true);

    /// <summary>Advances to the next enabled visible stop, if one exists.</summary>
    public void NextStop()
    {
        for (var i = Math.Max(0, _activeStopIndex + 1); i < _visibleStops.Count; i++)
        {
            if (_visibleStops[i].IsEnabled)
            {
                NavigateToStop(i, announce: true);
                return;
            }
        }
    }

    /// <summary>Moves back to the previous enabled visible stop, if one exists.</summary>
    public void PreviousStop()
    {
        for (var i = Math.Min(_visibleStops.Count - 1, _activeStopIndex - 1); i >= 0; i--)
        {
            if (_visibleStops[i].IsEnabled)
            {
                NavigateToStop(i, announce: true);
                return;
            }
        }
    }

    /// <inheritdoc />
    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        DetachTemplateParts();

        _stageRegion = e.NameScope.Find<Border>(StageRegionPart);
        _stageRingHost = e.NameScope.Find<Panel>(StageRingHostPart);
        _stage = e.NameScope.Find<ZoomIntoUiStage>(StagePart);
        _customHost = e.NameScope.Find<ContentPresenter>(CustomHostPart);
        _overlay = e.NameScope.Find<ZoomIntoUiOverlay>(OverlayPart);
        _captionSwap = e.NameScope.Find<ArcContentSwap>(CaptionSwapPart);
        _stepBar = e.NameScope.Find<ZoomIntoUiStepBar>(StepsPart);
        _progressFill = e.NameScope.Find<Border>(ProgressFillPart);
        _announcer = e.NameScope.Find<SiteAnnouncer>(AnnouncerPart);

        if (_stageRegion is not null && _stageRingHost is not null)
        {
            _stageRegion.GotFocus += OnStageRegionFocusChanged;
            _stageRegion.LostFocus += OnStageRegionFocusChanged;
            _stageFocusRing = new LazyFocusRing(
                _stageRegion,
                ArcDesignTokens.Key(ArcDesignTokenKind.FocusEdgeThickness),
                ArcDesignTokens.Key(ArcDesignTokenKind.RadiusPanel));
            _stageFocusRing.Attach(ring =>
            {
                ring.Margin = new Thickness(-3);
                _stageRingHost.Children.Add(ring);
            }, ring => _stageRingHost.Children.Remove(ring));
        }

        if (_customHost is not null)
        {
            _customHost.RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Absolute);
            _customHost.RenderTransform = _customTransform;
            _customHost.PropertyChanged += OnCustomHostPropertyChanged;
        }

        if (_progressFill is not null)
        {
            _progressFill.RenderTransformOrigin = new RelativePoint(0, 0.5, RelativeUnit.Relative);
            _progressFill.RenderTransform = _progressScale;
        }

        _shownCaptionIndex = -1;
        _shownCaptionStop = null;
        UpdateHeaderState();
        UpdateCustomScreenState();
        UpdateAccessibleLabels();
        UpdateCompactState();
        RebuildStepPills();
        SyncCaption(force: true);
        SnapCameraToCurrentState();
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StopsProperty)
        {
            ObserveStops(change.GetNewValue<IList<ZoomIntoUiStop>?>());
            RefreshStops(initial: false);
        }
        else if (change.Property == ProgressProperty)
        {
            OnProgressValueChanged(change.GetNewValue<double>());
        }
        else if (change.Property == SelectedIndexProperty)
        {
            if (!_syncingSelection)
            {
                NavigateToStop(change.GetNewValue<int>(), announce: false);
            }
        }
        else if (change.Property == TracksScrollProperty)
        {
            SyncScrollSource();
        }
        else if (change.Property == HeadingProperty || change.Property == SubtitleProperty)
        {
            UpdateHeaderState();
        }
        else if (change.Property == CustomScreenContentProperty)
        {
            UpdateCustomScreenState();
            ApplyCameraPose();
        }
        else if (change.Property == LabelProperty)
        {
            UpdateAccessibleLabels();
        }
        else if (change.Property == BoundsProperty || change.Property == CompactWidthProperty)
        {
            UpdateCompactState();
        }
    }

    private void DetachTemplateParts()
    {
        if (_stageRegion is not null)
        {
            _stageRegion.GotFocus -= OnStageRegionFocusChanged;
            _stageRegion.LostFocus -= OnStageRegionFocusChanged;
        }
        _stageFocusRing?.Attach(null, null);
        _stageFocusRing = null;

        if (_customHost is not null)
        {
            _customHost.PropertyChanged -= OnCustomHostPropertyChanged;
            _customHost.RenderTransform = null;
        }

        if (_progressFill is not null)
        {
            _progressFill.RenderTransform = null;
        }

        ClearStepPills();
    }

    private void OnStageRegionFocusChanged(object? sender, FocusChangedEventArgs e) => _stageFocusRing?.Update();

    private void OnCustomHostPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == BoundsProperty)
        {
            ApplyCustomTransform();
        }
    }

    private void ObserveStops(IList<ZoomIntoUiStop>? stops)
    {
        if (_observedCollection is not null)
        {
            _observedCollection.CollectionChanged -= OnStopsCollectionChanged;
            _observedCollection = null;
        }
        if (stops is INotifyCollectionChanged observable)
        {
            _observedCollection = observable;
            _observedCollection.CollectionChanged += OnStopsCollectionChanged;
        }
        RehookStopItems();
    }

    private void RehookStopItems()
    {
        for (var i = 0; i < _observedStops.Count; i++)
        {
            _observedStops[i].PropertyChanged -= OnStopItemPropertyChanged;
        }
        _observedStops.Clear();

        var source = EffectiveStops;
        for (var i = 0; i < source.Count; i++)
        {
            var stop = source[i];
            _observedStops.Add(stop);
            stop.PropertyChanged += OnStopItemPropertyChanged;
        }
    }

    private void OnStopsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        RehookStopItems();
        RefreshStops(initial: false);
    }

    private void OnStopItemPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        RefreshStops(initial: false);
    }

    private void RefreshStops(bool initial)
    {
        RehookStopItems();
        _visibleStops.Clear();
        var source = EffectiveStops;
        for (var i = 0; i < source.Count; i++)
        {
            if (source[i].IsVisible)
            {
                _visibleStops.Add(source[i]);
            }
        }

        RebuildStepPills();

        if (_visibleStops.Count == 0)
        {
            var prevIndex = _activeStopIndex;
            var prevStop = _activeStop;
            ActiveStopIndex = -1;
            ActiveStop = null;
            _shownCaptionIndex = -1;
            _shownCaptionStop = null;
            if (_captionSwap is not null)
            {
                _captionSwap.Content = null;
            }
            if (!initial && prevIndex != -1)
            {
                RaiseStopChanged(prevIndex, -1, prevStop, null, Progress);
            }
            SnapCameraToCurrentState();
            return;
        }

        var desiredIndex = _activeStopIndex >= 0
            ? Math.Clamp(SelectedIndex, 0, _visibleStops.Count - 1)
            : ZoomIntoUiCamera.NearestStopIndex(Progress, _visibleStops.Count);

        var syncProgress = !initial && ZoomIntoUiCamera.NearestStopIndex(Progress, _visibleStops.Count) != desiredIndex;
        CommitActiveStop(desiredIndex, announce: false, syncProgress: syncProgress, raiseEvents: !initial);
        SyncCaption(force: true);
        SnapCameraToCurrentState();
    }

    private void ClearStepPills()
    {
        for (var i = 0; i < _stepPills.Count; i++)
        {
            _stepPills[i].Pressed -= OnStepPillPressed;
        }
        _stepPills.Clear();
        _stepBar?.Children.Clear();
    }

    private void RebuildStepPills()
    {
        ClearStepPills();
        if (_stepBar is null)
        {
            return;
        }
        for (var i = 0; i < _visibleStops.Count; i++)
        {
            var stop = _visibleStops[i];
            var number = (i + 1).ToString("00", CultureInfo.CurrentCulture);
            var pillLabel = string.IsNullOrEmpty(stop.Title) ? $"Level {i + 1}" : stop.Title;
            var pill = new ZoomIntoUiStepPill
            {
                Index = i,
                StepNumber = number,
                Label = pillLabel,
                Badge = stop.Badge,
                IsEnabled = stop.IsEnabled,
                IsChecked = i == _activeStopIndex
            };
            AutomationProperties.SetName(pill, pillLabel);
            pill.Pressed += OnStepPillPressed;
            _stepPills.Add(pill);
            _stepBar.Children.Add(pill);
        }
    }

    private void OnStepPillPressed(int index) => NavigateToStop(index, announce: true);

    private void NavigateToStop(int index, bool announce)
    {
        if (index < 0 || index >= _visibleStops.Count)
        {
            return;
        }
        if (!_visibleStops[index].IsEnabled)
        {
            return;
        }
        _captionDirection = _activeStopIndex < 0 || index >= _activeStopIndex ? 1 : -1;
        CommitActiveStop(index, announce: announce, syncProgress: true, raiseEvents: true);
        DriveCameraToward(Progress);
    }

    private void CommitActiveStop(int index, bool announce, bool syncProgress, bool raiseEvents)
    {
        if (index < 0 || index >= _visibleStops.Count)
        {
            return;
        }
        var oldIndex = _activeStopIndex;
        var oldStop = _activeStop;
        var nextStop = _visibleStops[index];
        var stopProgress = ZoomIntoUiCamera.StopProgress(index, _visibleStops.Count);

        _syncingSelection = true;
        try
        {
            ActiveStopIndex = index;
            ActiveStop = nextStop;
            if (SelectedIndex != index)
            {
                SetCurrentValue(SelectedIndexProperty, index);
            }
            if (syncProgress && Math.Abs(Progress - stopProgress) > 1e-6)
            {
                SetCurrentValue(ProgressProperty, stopProgress);
            }
        }
        finally
        {
            _syncingSelection = false;
        }

        UpdateStepPillStates();
        SyncCaption(force: false);

        if (oldIndex != index || !ReferenceEquals(oldStop, nextStop))
        {
            if (announce && !string.IsNullOrEmpty(nextStop.Title))
            {
                var summary = string.IsNullOrEmpty(nextStop.Description)
                    ? nextStop.Title
                    : $"{nextStop.Title}. {nextStop.Description}";
                _announcer?.Announce(summary);
            }
            if (raiseEvents && oldIndex != index)
            {
                RaiseStopChanged(oldIndex, index, oldStop, nextStop, Progress);
            }
        }
    }

    private void RaiseStopChanged(int oldIndex, int newIndex, ZoomIntoUiStop? oldStop, ZoomIntoUiStop? newStop, double progress)
    {
        RaiseEvent(new ZoomIntoUiStopChangedEventArgs(SelectionChangedEvent, oldIndex, newIndex, oldStop, newStop, progress));
        RaiseEvent(new ZoomIntoUiStopChangedEventArgs(ActiveStopChangedEvent, oldIndex, newIndex, oldStop, newStop, progress));
    }

    private void UpdateStepPillStates()
    {
        for (var i = 0; i < _stepPills.Count; i++)
        {
            _stepPills[i].IsChecked = i == _activeStopIndex;
        }
    }

    private void SyncCaption(bool force)
    {
        if (_captionSwap is null)
        {
            return;
        }
        var stop = _activeStop;
        if (stop is null)
        {
            _shownCaptionIndex = -1;
            _shownCaptionStop = null;
            _captionSwap.Content = null;
            return;
        }
        if (!force && _shownCaptionIndex == _activeStopIndex && ReferenceEquals(_shownCaptionStop, stop) && _captionSwap.Content is not null)
        {
            return;
        }
        _shownCaptionIndex = _activeStopIndex;
        _shownCaptionStop = stop;
        _captionSwap.Direction = _captionDirection;
        _captionSwap.Content = new ZoomIntoUiCaptionView
        {
            Eyebrow = stop.Eyebrow,
            Badge = stop.Badge,
            Title = stop.Title,
            Description = stop.Description
        };
    }

    private void UpdateHeaderState()
    {
        var noHeader = string.IsNullOrEmpty(Heading) && string.IsNullOrEmpty(Subtitle);
        PseudoClasses.Set(NoHeaderPseudoClass, noHeader);
    }

    private void UpdateCustomScreenState()
    {
        var hasCustom = CustomScreenContent is not null;
        PseudoClasses.Set(CustomScreenPseudoClass, hasCustom);
        if (_overlay is not null)
        {
            _overlay.IsCustomScreen = hasCustom;
        }
    }

    private void UpdateAccessibleLabels()
    {
        var label = string.IsNullOrEmpty(Label) ? "Product tour" : Label;
        AutomationProperties.SetName(this, label);
        if (_stageRegion is not null)
        {
            AutomationProperties.SetName(_stageRegion, label);
        }
    }

    private void UpdateCompactState()
    {
        var compact = Bounds.Width > 0 && Bounds.Width < CompactWidth;
        PseudoClasses.Set(CompactPseudoClass, compact);
        if (_stepBar is not null)
        {
            _stepBar.IsStretched = compact;
        }
    }
}
