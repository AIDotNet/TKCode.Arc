using System.Collections.Specialized;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// A customer logo wall in crisp brand colors that responds to the pointer like a magnetic field:
/// logos smoothly part around the pointer (or keyboard focus) on damped springs, spring organically back into
/// alignment when the pointer leaves, and open an inline overlay case study card from any selected logo.
/// </summary>
[TemplatePart(FieldPart, typeof(LogoFieldCanvas))]
[TemplatePart(FieldSurfacePart, typeof(Border))]
[TemplatePart(OverlayRootPart, typeof(Panel))]
[TemplatePart(BackdropPart, typeof(Border))]
[TemplatePart(CaseStudyHostPart, typeof(PresenceHost))]
[TemplatePart(CaseStudyCardPart, typeof(Border))]
[TemplatePart(CloseButtonPart, typeof(Button))]
[TemplatePart(PreviousButtonPart, typeof(Button))]
[TemplatePart(NextButtonPart, typeof(Button))]
[TemplatePart(AnnouncerPart, typeof(SiteAnnouncer))]
[PseudoClasses(CompactPseudoClass, NarrowPseudoClass, CaseStudyOpenPseudoClass, MonochromePseudoClass, NoHeaderPseudoClass, StaticPseudoClass)]
public partial class LogoField : TemplatedControl
{
    /// <summary>Template part name for the interactive magnetic grid canvas.</summary>
    public const string FieldPart = "PART_Field";

    /// <summary>Template part name for the framed surface containing the magnetic grid.</summary>
    public const string FieldSurfacePart = "PART_FieldSurface";

    /// <summary>Template part name for the overlay container hosting the backdrop and case study card.</summary>
    public const string OverlayRootPart = "PART_OverlayRoot";

    /// <summary>Template part name for the clickable backdrop behind the case study card.</summary>
    public const string BackdropPart = "PART_Backdrop";

    /// <summary>Template part name for the <see cref="PresenceHost"/> animating the case study card.</summary>
    public const string CaseStudyHostPart = "PART_CaseStudyHost";

    /// <summary>Template part name for the case study card surface.</summary>
    public const string CaseStudyCardPart = "PART_CaseStudyCard";

    /// <summary>Template part name for the case study close button.</summary>
    public const string CloseButtonPart = "PART_CloseButton";

    /// <summary>Template part name for the previous case study button.</summary>
    public const string PreviousButtonPart = "PART_PreviousButton";

    /// <summary>Template part name for the next case study button.</summary>
    public const string NextButtonPart = "PART_NextButton";

    /// <summary>Template part name for the live-region screen reader announcer.</summary>
    public const string AnnouncerPart = "PART_Announcer";

    /// <summary>Set while the block is narrower than 760 px (four-column layout, tighter paddings).</summary>
    public const string CompactPseudoClass = ":compact";

    /// <summary>Set while the block is narrower than 480 px (three-column layout, compact typography).</summary>
    public const string NarrowPseudoClass = ":narrow";

    /// <summary>Set while a case study card is open.</summary>
    public const string CaseStudyOpenPseudoClass = ":case-study-open";

    /// <summary>Set when <see cref="ShowBrandColors"/> is <see langword="false"/>.</summary>
    public const string MonochromePseudoClass = ":monochrome";

    /// <summary>Set when both <see cref="Heading"/> and <see cref="Subtitle"/> are empty.</summary>
    public const string NoHeaderPseudoClass = ":no-header";

    /// <summary>Set below full motion (<see cref="ArcMotionLevel.Reduced"/> or <see cref="ArcMotionLevel.Off"/>).</summary>
    public const string StaticPseudoClass = ":static";

    /// <summary>
    /// The customer logos to display. When <see langword="null"/>, a curated set of fictional sample companies is shown.
    /// </summary>
    public static readonly StyledProperty<IList<LogoFieldItem>?> ItemsProperty =
        AvaloniaProperty.Register<LogoField, IList<LogoFieldItem>?>(nameof(Items));

    /// <summary>
    /// The currently selected brand whose case study card is open (two-way). Set to <see langword="null"/> to close.
    /// </summary>
    public static readonly StyledProperty<LogoFieldItem?> SelectedItemProperty =
        AvaloniaProperty.Register<LogoField, LogoFieldItem?>(nameof(SelectedItem), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Section display heading shown above the logo wall; <see langword="null"/> hides it.</summary>
    public static readonly StyledProperty<string?> HeadingProperty =
        AvaloniaProperty.Register<LogoField, string?>(nameof(Heading), "Loved by 24,000+ product teams");

    /// <summary>Supporting subtitle shown beneath <see cref="Heading"/>; <see langword="null"/> hides it.</summary>
    public static readonly StyledProperty<string?> SubtitleProperty =
        AvaloniaProperty.Register<LogoField, string?>(
            nameof(Subtitle),
            "Move across the field to explore, or select any team to read how they ship faster.");

    /// <summary>Radius in pixels around the pointer within which neighboring logos magnetically part (default 220).</summary>
    public static readonly StyledProperty<double> RepelRadiusProperty =
        AvaloniaProperty.Register<LogoField, double>(
            nameof(RepelRadius),
            220.0,
            coerce: static (_, value) => double.IsNaN(value) || value < 0 ? 0.0 : value);

    /// <summary>Maximum radial push distance in pixels at full proximity before pointer speed boost (default 34).</summary>
    public static readonly StyledProperty<double> RepelStrengthProperty =
        AvaloniaProperty.Register<LogoField, double>(
            nameof(RepelStrength),
            34.0,
            coerce: static (_, value) => double.IsNaN(value) || value < 0 ? 0.0 : value);

    /// <summary>
    /// Fixed column count override, or <see langword="null"/> for responsive columns
    /// (6 on wide viewports, 4 below 760 px, 3 below 480 px).
    /// </summary>
    public static readonly StyledProperty<int?> ColumnsProperty =
        AvaloniaProperty.Register<LogoField, int?>(
            nameof(Columns),
            null,
            coerce: static (_, value) => value is int n && n < 1 ? 1 : value);

    /// <summary>
    /// Whether each logo renders in its own <see cref="LogoFieldItem.BrandColor"/> (default <see langword="true"/>)
    /// or adapts to monochrome theme ink (<see langword="false"/>).
    /// </summary>
    public static readonly StyledProperty<bool> ShowBrandColorsProperty =
        AvaloniaProperty.Register<LogoField, bool>(nameof(ShowBrandColors), true);

    /// <summary>Accessible region name announced for the logo wall (default <c>"Customer logos"</c>).</summary>
    public static readonly StyledProperty<string?> LabelProperty =
        AvaloniaProperty.Register<LogoField, string?>(nameof(Label), "Customer logos");

    /// <summary>Whether a case study card is currently open (read-only).</summary>
    public static readonly DirectProperty<LogoField, bool> IsCaseStudyOpenProperty =
        AvaloniaProperty.RegisterDirect<LogoField, bool>(nameof(IsCaseStudyOpen), o => o.IsCaseStudyOpen);

    /// <summary>Raised whenever <see cref="SelectedItem"/> changes (through user interaction or code).</summary>
    public static readonly RoutedEvent<LogoFieldSelectionChangedEventArgs> SelectionChangedEvent =
        RoutedEvent.Register<LogoField, LogoFieldSelectionChangedEventArgs>(nameof(SelectionChanged), RoutingStrategies.Bubble);

    /// <summary>
    /// Raised when a user activates a logo tile (click, tap, Enter or Space). Set
    /// <see cref="LogoFieldItemInvokedEventArgs.Cancel"/> to <see langword="true"/> to suppress opening the built-in card.
    /// </summary>
    public static readonly RoutedEvent<LogoFieldItemInvokedEventArgs> ItemInvokedEvent =
        RoutedEvent.Register<LogoField, LogoFieldItemInvokedEventArgs>(nameof(ItemInvoked), RoutingStrategies.Bubble);

    /// <summary>Raised when an open case study card closes.</summary>
    public static readonly RoutedEvent<LogoFieldCaseStudyClosedEventArgs> CaseStudyClosedEvent =
        RoutedEvent.Register<LogoField, LogoFieldCaseStudyClosedEventArgs>(nameof(CaseStudyClosed), RoutingStrategies.Bubble);

    private static readonly IReadOnlyList<LogoFieldItem> s_defaults = LogoFieldDefaults.Create();

    private readonly List<LogoFieldItem> _visibleItems = new();
    private readonly HashSet<LogoFieldItem> _observedItems = new(ReferenceEqualityComparer.Instance);
    private INotifyCollectionChanged? _observedCollection;
    private bool _isAttached;
    private bool _isCaseStudyOpen;
    private int _effectiveColumns = 6;
    private int _tabStopIndex;
    private LogoFieldItem? _returnFocusItem;

    static LogoField()
    {
        FocusableProperty.OverrideDefaultValue<LogoField>(false);
        ClipToBoundsProperty.OverrideDefaultValue<LogoField>(false);
        AutomationProperties.LandmarkTypeProperty.OverrideDefaultValue<LogoField>(AutomationLandmarkType.Region);
    }

    /// <summary>Creates a new <see cref="LogoField"/> block.</summary>
    public LogoField()
    {
        BlockFocusModality.Watch();
        SyncVisibleItems();
    }

    /// <inheritdoc cref="ItemsProperty"/>
    public IList<LogoFieldItem>? Items
    {
        get => GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    /// <inheritdoc cref="SelectedItemProperty"/>
    public LogoFieldItem? SelectedItem
    {
        get => GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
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

    /// <inheritdoc cref="RepelRadiusProperty"/>
    public double RepelRadius
    {
        get => GetValue(RepelRadiusProperty);
        set => SetValue(RepelRadiusProperty, value);
    }

    /// <inheritdoc cref="RepelStrengthProperty"/>
    public double RepelStrength
    {
        get => GetValue(RepelStrengthProperty);
        set => SetValue(RepelStrengthProperty, value);
    }

    /// <inheritdoc cref="ColumnsProperty"/>
    public int? Columns
    {
        get => GetValue(ColumnsProperty);
        set => SetValue(ColumnsProperty, value);
    }

    /// <inheritdoc cref="ShowBrandColorsProperty"/>
    public bool ShowBrandColors
    {
        get => GetValue(ShowBrandColorsProperty);
        set => SetValue(ShowBrandColorsProperty, value);
    }

    /// <inheritdoc cref="LabelProperty"/>
    public string? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <inheritdoc cref="IsCaseStudyOpenProperty"/>
    public bool IsCaseStudyOpen
    {
        get => _isCaseStudyOpen;
        private set => SetAndRaise(IsCaseStudyOpenProperty, ref _isCaseStudyOpen, value);
    }

    /// <inheritdoc cref="SelectionChangedEvent"/>
    public event EventHandler<LogoFieldSelectionChangedEventArgs>? SelectionChanged
    {
        add => AddHandler(SelectionChangedEvent, value);
        remove => RemoveHandler(SelectionChangedEvent, value);
    }

    /// <inheritdoc cref="ItemInvokedEvent"/>
    public event EventHandler<LogoFieldItemInvokedEventArgs>? ItemInvoked
    {
        add => AddHandler(ItemInvokedEvent, value);
        remove => RemoveHandler(ItemInvokedEvent, value);
    }

    /// <inheritdoc cref="CaseStudyClosedEvent"/>
    public event EventHandler<LogoFieldCaseStudyClosedEventArgs>? CaseStudyClosed
    {
        add => AddHandler(CaseStudyClosedEvent, value);
        remove => RemoveHandler(CaseStudyClosedEvent, value);
    }

    /// <summary>The visible items currently displayed in the grid (internal for tests).</summary>
    internal IReadOnlyList<LogoFieldItem> EffectiveItems => _visibleItems;

    /// <summary>The resolved column count for the current width and configuration (internal for tests).</summary>
    internal int EffectiveColumns => _effectiveColumns;

    /// <summary>Opens the case study card for <paramref name="item"/> if it is visible and enabled.</summary>
    /// <param name="item">The brand item to open.</param>
    public void OpenCaseStudy(LogoFieldItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!item.IsEnabled || !item.IsVisible)
        {
            return;
        }
        _returnFocusItem = item;
        SetCurrentValue(SelectedItemProperty, item);
    }

    /// <summary>Closes the currently open case study card and restores focus to its logo tile.</summary>
    public void CloseCaseStudy()
    {
        if (SelectedItem is null)
        {
            return;
        }
        SetCurrentValue(SelectedItemProperty, null);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        ApplyTemplateParts(e.NameScope);
        UpdateHeaderPseudoClass();
        UpdateAccessibleRegionName();
        UpdateResponsiveLayout(Bounds.Width);
        PseudoClasses.Set(MonochromePseudoClass, !ShowBrandColors);
        EnsurePhysicsLoop();
        RebuildTiles();
        UpdatePhysicsMotionLevel();
        UpdateCaseStudyPresentation(null, SelectedItem, isInitial: true);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isAttached = true;
        ResourcesChanged += OnLogoFieldResourcesChanged;
        ActualThemeVariantChanged += OnLogoFieldThemeVariantChanged;
        ObserveItemsSource(Items);
        SyncVisibleItems();
        UpdateAccessibleRegionName();
        UpdateResponsiveLayout(Bounds.Width);
        EnsurePhysicsLoop();
        RebuildTiles();
        UpdatePhysicsMotionLevel();
        UpdateCaseStudyPresentation(null, SelectedItem, isInitial: true);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _isAttached = false;
        ResourcesChanged -= OnLogoFieldResourcesChanged;
        ActualThemeVariantChanged -= OnLogoFieldThemeVariantChanged;
        ObserveItemsSource(null);
        ResetPhysicsInstant();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateResponsiveLayout(e.NewSize.Width);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        var property = change.Property;
        if (property == ItemsProperty)
        {
            if (_isAttached)
            {
                ObserveItemsSource(Items);
            }
            HandleItemsChanged();
        }
        else if (property == SelectedItemProperty)
        {
            var oldItem = change.GetOldValue<LogoFieldItem?>();
            var newItem = change.GetNewValue<LogoFieldItem?>();
            if (newItem is not null)
            {
                _returnFocusItem = newItem;
            }
            UpdateCaseStudyPresentation(oldItem, newItem, isInitial: false);
            RaiseEvent(new LogoFieldSelectionChangedEventArgs(SelectionChangedEvent, oldItem, newItem));
            if (oldItem is not null && newItem is null)
            {
                RaiseEvent(new LogoFieldCaseStudyClosedEventArgs(CaseStudyClosedEvent, oldItem));
            }
        }
        else if (property == HeadingProperty || property == SubtitleProperty)
        {
            UpdateHeaderPseudoClass();
            UpdateAccessibleRegionName();
        }
        else if (property == LabelProperty)
        {
            UpdateAccessibleRegionName();
        }
        else if (property == ShowBrandColorsProperty)
        {
            PseudoClasses.Set(MonochromePseudoClass, !ShowBrandColors);
            RefreshTileAppearances();
            RefreshCaseStudyContent();
        }
        else if (property == ColumnsProperty)
        {
            UpdateResponsiveLayout(Bounds.Width);
        }
        else if (property == RepelRadiusProperty || property == RepelStrengthProperty)
        {
            UpdateFieldTargets();
        }
        else if (property == ArcMotion.LevelProperty)
        {
            UpdatePhysicsMotionLevel();
            UpdateFieldBackdropVisuals();
        }
    }

    private void OnLogoFieldThemeVariantChanged(object? sender, EventArgs e)
    {
        RefreshTileAppearances();
        RefreshCaseStudyContent();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
        {
            return;
        }
        if (IsCaseStudyOpen)
        {
            if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
            {
                CloseCaseStudy();
                e.Handled = true;
            }
            else if (e.Key == Key.Left && e.KeyModifiers == KeyModifiers.None)
            {
                NavigateCaseStudy(-1);
                e.Handled = true;
            }
            else if (e.Key == Key.Right && e.KeyModifiers == KeyModifiers.None)
            {
                NavigateCaseStudy(1);
                e.Handled = true;
            }
            return;
        }
        if (e.KeyModifiers != KeyModifiers.None || _field is null)
        {
            return;
        }
        if (FindTileIndex(e.Source) is var currentIndex and >= 0)
        {
            if (TryHandleGridNavigation(currentIndex, e.Key))
            {
                e.Handled = true;
            }
        }
    }

    private void HandleItemsChanged()
    {
        SyncVisibleItems();
        UpdateResponsiveLayout(Bounds.Width);
        RebuildTiles();
        if (SelectedItem is { } selected && (!selected.IsVisible || !selected.IsEnabled || !_visibleItems.Contains(selected)))
        {
            SetCurrentValue(SelectedItemProperty, null);
        }
        else if (SelectedItem is not null)
        {
            RefreshCaseStudyContent();
        }
    }

    private void SyncVisibleItems()
    {
        _visibleItems.Clear();
        IEnumerable<LogoFieldItem> source = Items is not null ? Items : s_defaults;
        foreach (var item in source)
        {
            if (item is not null && item.IsVisible)
            {
                _visibleItems.Add(item);
            }
        }
    }

    private void ObserveItemsSource(IList<LogoFieldItem>? source)
    {
        var notifier = source as INotifyCollectionChanged;
        if (!ReferenceEquals(notifier, _observedCollection))
        {
            if (_observedCollection is not null)
            {
                _observedCollection.CollectionChanged -= OnItemsCollectionChanged;
            }
            _observedCollection = notifier;
            if (_observedCollection is not null)
            {
                _observedCollection.CollectionChanged += OnItemsCollectionChanged;
            }
        }
        ResyncObservedItems(source);
    }

    private void ResyncObservedItems(IList<LogoFieldItem>? source)
    {
        var next = new HashSet<LogoFieldItem>(ReferenceEqualityComparer.Instance);
        if (source is not null)
        {
            foreach (var item in source)
            {
                if (item is not null)
                {
                    next.Add(item);
                }
            }
        }
        foreach (var oldItem in _observedItems)
        {
            if (!next.Contains(oldItem))
            {
                oldItem.PropertyChanged -= OnItemPropertyChanged;
            }
        }
        foreach (var item in next)
        {
            if (!_observedItems.Contains(item))
            {
                item.PropertyChanged += OnItemPropertyChanged;
            }
        }
        _observedItems.Clear();
        foreach (var item in next)
        {
            _observedItems.Add(item);
        }
    }

    private void OnItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        ResyncObservedItems(Items);
        HandleItemsChanged();
    }

    private void OnItemPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == LogoFieldItem.IsVisibleProperty)
        {
            HandleItemsChanged();
            return;
        }
        if (sender is LogoFieldItem changedItem)
        {
            RefreshTileForItem(changedItem);
            if (ReferenceEquals(changedItem, SelectedItem))
            {
                if (!changedItem.IsEnabled)
                {
                    SetCurrentValue(SelectedItemProperty, null);
                }
                else
                {
                    RefreshCaseStudyContent();
                }
            }
        }
    }

    private void OnLogoFieldResourcesChanged(object? sender, ResourcesChangedEventArgs e)
    {
        UpdatePhysicsMotionLevel();
        UpdateFieldBackdropVisuals();
        RefreshTileAppearances();
        RefreshCaseStudyContent();
    }

    private void UpdateHeaderPseudoClass()
    {
        PseudoClasses.Set(NoHeaderPseudoClass, string.IsNullOrWhiteSpace(Heading) && string.IsNullOrWhiteSpace(Subtitle));
    }

    private void UpdateAccessibleRegionName()
    {
        var name = !string.IsNullOrWhiteSpace(Label)
            ? Label
            : !string.IsNullOrWhiteSpace(Heading)
                ? Heading
                : "Customer logos";
        AutomationProperties.SetName(this, name);
    }

    private void UpdateResponsiveLayout(double width)
    {
        var compact = width > 0 && width < 760;
        var narrow = width > 0 && width < 480;
        PseudoClasses.Set(CompactPseudoClass, compact);
        PseudoClasses.Set(NarrowPseudoClass, narrow);

        int resolved;
        if (Columns is int explicitColumns)
        {
            resolved = Math.Max(1, explicitColumns);
        }
        else
        {
            var responsive = narrow ? 3 : compact ? 4 : 6;
            resolved = _visibleItems.Count > 0 ? Math.Min(responsive, _visibleItems.Count) : responsive;
        }
        _effectiveColumns = Math.Max(1, resolved);
        if (_field is not null)
        {
            _field.Columns = _effectiveColumns;
        }
    }

    private bool TryHandleGridNavigation(int currentIndex, Key key)
    {
        if (_field is null)
        {
            return false;
        }
        var tiles = _field.Tiles;
        var count = tiles.Count;
        if (count == 0)
        {
            return false;
        }
        var columns = Math.Max(1, _effectiveColumns);
        int target = key switch
        {
            Key.Right => FindNextFocusableIndex(tiles, currentIndex, step: 1),
            Key.Left => FindNextFocusableIndex(tiles, currentIndex, step: -1),
            Key.Down => FindNextFocusableIndex(tiles, currentIndex, step: columns),
            Key.Up => FindNextFocusableIndex(tiles, currentIndex, step: -columns),
            Key.Home => FindFirstFocusableIndex(tiles),
            Key.End => FindLastFocusableIndex(tiles),
            _ => -2
        };
        if (target == -2)
        {
            return false;
        }
        if (target >= 0 && target < count && target != currentIndex)
        {
            UpdateTabStops(target);
            tiles[target].Focus(NavigationMethod.Directional);
        }
        return true;
    }

    private static int FindNextFocusableIndex(IReadOnlyList<LogoFieldTile> tiles, int startIndex, int step)
    {
        var index = startIndex + step;
        while (index >= 0 && index < tiles.Count)
        {
            if (tiles[index].IsFocusableTile)
            {
                return index;
            }
            index += step;
        }
        return -1;
    }

    private static int FindFirstFocusableIndex(IReadOnlyList<LogoFieldTile> tiles)
    {
        for (var i = 0; i < tiles.Count; i++)
        {
            if (tiles[i].IsFocusableTile)
            {
                return i;
            }
        }
        return -1;
    }

    private static int FindLastFocusableIndex(IReadOnlyList<LogoFieldTile> tiles)
    {
        for (var i = tiles.Count - 1; i >= 0; i--)
        {
            if (tiles[i].IsFocusableTile)
            {
                return i;
            }
        }
        return -1;
    }

    private int FindTileIndex(object? source)
    {
        if (_field is null || source is not Visual visual)
        {
            return -1;
        }
        var tiles = _field.Tiles;
        for (Visual? cursor = visual; cursor is not null && !ReferenceEquals(cursor, this); cursor = cursor.GetVisualParent())
        {
            if (cursor is LogoFieldTile tile)
            {
                for (var i = 0; i < tiles.Count; i++)
                {
                    if (ReferenceEquals(tiles[i], tile))
                    {
                        return i;
                    }
                }
            }
        }
        return -1;
    }

    internal void InvokeTile(LogoFieldTile tile)
    {
        var item = tile.Item;
        if (!item.IsEnabled || !item.IsVisible || !item.HasCaseStudy)
        {
            return;
        }
        var index = _visibleItems.IndexOf(item);
        if (index < 0)
        {
            return;
        }
        _returnFocusItem = item;
        UpdateTabStops(index);
        var args = new LogoFieldItemInvokedEventArgs(ItemInvokedEvent, item, index);
        RaiseEvent(args);
        if (!args.Cancel)
        {
            OpenCaseStudy(item);
        }
    }
}
