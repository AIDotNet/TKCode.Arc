using System.Collections;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using TKCode.Arc.Gestures;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

/// <summary>
/// A beeswarm distribution chart: every item plotted as a dot at its exact value along the x axis, packed without
/// overlap around each row's centerline. Switching the metric, grouping rows, or filtering categories sends every dot
/// along its own spring in a left-to-right wave. Drag horizontally on the plot to brush a value range.
/// </summary>
public partial class Beeswarm : Control, IChartsBAccessible, Avalonia.Rendering.ICustomHitTest
{
    /// <summary>The whole box takes pointer input, not only the painted marks.</summary>
    bool Avalonia.Rendering.ICustomHitTest.HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

    /// <summary>The items to plot, one dot per item. Stable <see cref="BeeswarmItem.Id"/> values let dots flow between layouts.</summary>
    public static readonly StyledProperty<IList<BeeswarmItem>?> ItemsProperty =
        AvaloniaProperty.Register<Beeswarm, IList<BeeswarmItem>?>(nameof(Items));

    /// <summary>The measures the x axis can show. Optional when items provide <see cref="BeeswarmItem.Value"/> directly.</summary>
    public static readonly StyledProperty<IList<BeeswarmMetric>?> MetricsProperty =
        AvaloniaProperty.Register<Beeswarm, IList<BeeswarmMetric>?>(nameof(Metrics));

    /// <summary>Key of the active measure in <see cref="Metrics"/> on the x axis. Changing the metric clears any active brush.</summary>
    public static readonly StyledProperty<string?> MetricProperty =
        AvaloniaProperty.Register<Beeswarm, string?>(nameof(Metric));

    /// <summary>Category definitions controlling legend order and dot colors. Colors follow category order, never rank.</summary>
    public static readonly StyledProperty<IList<BeeswarmCategory>?> CategoriesProperty =
        AvaloniaProperty.Register<Beeswarm, IList<BeeswarmCategory>?>(nameof(Categories));

    /// <summary>Attribute key in <see cref="BeeswarmItem.Groups"/> used to split the swarm into horizontal rows, or null for a single row.</summary>
    public static readonly StyledProperty<string?> GroupByProperty =
        AvaloniaProperty.Register<Beeswarm, string?>(nameof(GroupBy));

    /// <summary>Optional row order per <see cref="GroupBy"/> attribute; unlisted row values follow in order of appearance.</summary>
    public static readonly StyledProperty<IDictionary<string, IReadOnlyList<string>>?> GroupOrderProperty =
        AvaloniaProperty.Register<Beeswarm, IDictionary<string, IReadOnlyList<string>>?>(nameof(GroupOrder));

    /// <summary>Fallback x-axis scale used when no <see cref="BeeswarmMetric"/> matches <see cref="Metric"/> (default <see cref="BeeswarmScale.Linear"/>).</summary>
    public static readonly StyledProperty<BeeswarmScale> ScaleProperty =
        AvaloniaProperty.Register<Beeswarm, BeeswarmScale>(nameof(Scale), BeeswarmScale.Linear);

    /// <summary>Names the chart for assistive technology, such as "Customers by MRR".</summary>
    public static readonly StyledProperty<string?> LabelProperty =
        AvaloniaProperty.Register<Beeswarm, string?>(nameof(Label));

    /// <summary>Active brushed range in active metric units (two-way), or null when no range is selected.</summary>
    public static readonly StyledProperty<BeeswarmRange?> BrushProperty =
        AvaloniaProperty.Register<Beeswarm, BeeswarmRange?>(nameof(Brush), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Lower bound of the brushed range in active metric units (two-way), synchronized with <see cref="Brush"/>.</summary>
    public static readonly StyledProperty<double?> BrushStartProperty =
        AvaloniaProperty.Register<Beeswarm, double?>(nameof(BrushStart), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Upper bound of the brushed range in active metric units (two-way), synchronized with <see cref="Brush"/>.</summary>
    public static readonly StyledProperty<double?> BrushEndProperty =
        AvaloniaProperty.Register<Beeswarm, double?>(nameof(BrushEnd), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Category keys currently hidden from the plot (two-way). Hidden dots shrink away while the rest re-pack.</summary>
    public static readonly StyledProperty<IList<string>?> HiddenCategoriesProperty =
        AvaloniaProperty.Register<Beeswarm, IList<string>?>(nameof(HiddenCategories), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Custom formatter for the live summary line above the plot. Receives the brushed items (or all visible items) and whether a brush is active.</summary>
    public static readonly StyledProperty<Func<IReadOnlyList<BeeswarmItem>, bool, string>?> SummarizeProperty =
        AvaloniaProperty.Register<Beeswarm, Func<IReadOnlyList<BeeswarmItem>, bool, string>?>(nameof(Summarize));

    /// <summary>Draws a vertical reference marker line across the plot (default true: shows the visible median unless <see cref="ReferenceValue"/> is set).</summary>
    public static readonly StyledProperty<bool> ShowReferenceLineProperty =
        AvaloniaProperty.Register<Beeswarm, bool>(nameof(ShowReferenceLine), true);

    /// <summary>Explicit value for the vertical reference line in active metric units; null uses the median of visible items.</summary>
    public static readonly StyledProperty<double?> ReferenceValueProperty =
        AvaloniaProperty.Register<Beeswarm, double?>(nameof(ReferenceValue));

    /// <summary>Optional caption for the vertical reference line (defaults to "Median" when displaying the computed median).</summary>
    public static readonly StyledProperty<string?> ReferenceLabelProperty =
        AvaloniaProperty.Register<Beeswarm, string?>(nameof(ReferenceLabel));

    /// <summary>Unit suffix appended when formatting values without a metric-specific formatter (default empty).</summary>
    public static readonly StyledProperty<string> UnitProperty =
        AvaloniaProperty.Register<Beeswarm, string>(nameof(Unit), string.Empty);

    /// <summary>Fallback formatter for tooltip, summary, and accessible values when the active metric defines none.</summary>
    public static readonly StyledProperty<Func<double, string>?> ValueFormatterProperty =
        AvaloniaProperty.Register<Beeswarm, Func<double, string>?>(nameof(ValueFormatter));

    /// <summary>Fallback formatter for x-axis tick labels when the active metric defines none.</summary>
    public static readonly StyledProperty<Func<double, string>?> TickFormatterProperty =
        AvaloniaProperty.Register<Beeswarm, Func<double, string>?>(nameof(TickFormatter));

    /// <summary>Plot height in pixels shared across all rows (default 340).</summary>
    public static readonly StyledProperty<double> PlotHeightProperty =
        AvaloniaProperty.Register<Beeswarm, double>(nameof(PlotHeight), 340);

    /// <summary>Shows the interactive category legend toggles below the x axis (default true).</summary>
    public static readonly StyledProperty<bool> IsLegendVisibleProperty =
        AvaloniaProperty.Register<Beeswarm, bool>(nameof(IsLegendVisible), true);

    /// <summary>Shows the live summary readout above the plot (default true).</summary>
    public static readonly StyledProperty<bool> IsSummaryVisibleProperty =
        AvaloniaProperty.Register<Beeswarm, bool>(nameof(IsSummaryVisible), true);

    /// <summary>Message shown when there are no visible items or every category is hidden (default "Nothing to show").</summary>
    public static readonly StyledProperty<string> EmptyLabelProperty =
        AvaloniaProperty.Register<Beeswarm, string>(nameof(EmptyLabel), "Nothing to show");

    internal static readonly StyledProperty<double> DotRadiusProperty =
        AvaloniaProperty.Register<Beeswarm, double>(nameof(DotRadius), 5);

    internal static readonly StyledProperty<double> MinDotRadiusProperty =
        AvaloniaProperty.Register<Beeswarm, double>(nameof(MinDotRadius), 1.4);

    internal static readonly StyledProperty<double> DotGapProperty =
        AvaloniaProperty.Register<Beeswarm, double>(nameof(DotGap), 1.5);

    internal static readonly StyledProperty<double> HitRadiusProperty =
        AvaloniaProperty.Register<Beeswarm, double>(nameof(HitRadius), 24);

    internal static readonly StyledProperty<double> RowGapProperty =
        AvaloniaProperty.Register<Beeswarm, double>(nameof(RowGap), 12);

    internal static readonly StyledProperty<double> AxisHeightProperty =
        AvaloniaProperty.Register<Beeswarm, double>(nameof(AxisHeight), 28);

    internal static readonly StyledProperty<double> HeaderGapProperty =
        AvaloniaProperty.Register<Beeswarm, double>(nameof(HeaderGap), 10);

    internal static readonly StyledProperty<double> TooltipGapProperty =
        AvaloniaProperty.Register<Beeswarm, double>(nameof(TooltipGap), 12);

    internal static readonly StyledProperty<double> BrushHandleWidthProperty =
        AvaloniaProperty.Register<Beeswarm, double>(nameof(BrushHandleWidth), 6);

    private const double CompactWidth = 420;

    private readonly ChartsBPalette _palette;
    private readonly ChartsBReveal _reveal;
    private readonly ChartsBOverlay _overlay;
    private readonly ChartsBTooltip _tooltip;
    private readonly WrapPanel _legend;
    private readonly ChartsBItemsWatcher _itemsWatcher;
    private readonly ChartsBItemsWatcher _metricsWatcher;
    private readonly ChartsBItemsWatcher _categoriesWatcher;
    private readonly ChartsBItemsWatcher _hiddenWatcher;
    private readonly AvaloniaList<BeeswarmItem> _inlineItems = new();
    private readonly AvaloniaList<BeeswarmMetric> _inlineMetrics = new();
    private readonly AvaloniaList<BeeswarmCategory> _inlineCategories = new();
    private readonly HashSet<string> _hiddenSet = new(StringComparer.Ordinal);
    private readonly List<DotVisual> _dots = new();
    private readonly Dictionary<string, DotVisual> _dotLookup = new(StringComparer.Ordinal);
    private readonly LiveLoop _springLoop;
    private readonly MotionValue<double> _summaryFade;
    private readonly DragTracker _drag;

    private BeeswarmPlacement? _placement;
    private BeeswarmRange? _activeBrush;
    private bool _syncingBrush;
    private bool _syncingHidden;
    private bool _placementDirty = true;
    private bool _dataChanged = true;
    private bool _played;
    private Size _placedSize;
    private SpringSpec _activeSpring = s_flowSpring;

    /// <summary>Creates a beeswarm chart.</summary>
    public Beeswarm()
    {
        Focusable = false;
        ClipToBounds = false;
        _palette = new ChartsBPalette(this, OnPaletteChanged);
        _reveal = new ChartsBReveal(this, 0.25, OnRevealed);
        _legend = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left, ItemSpacing = 6, LineSpacing = 4 };
        _overlay = new ChartsBOverlay(PaintOverlay) { ZIndex = 2 };
        _tooltip = new ChartsBTooltip(this, ArcMotionPresets.Snappy, _overlay.InvalidateVisual) { MinWidth = 176, MaxWidth = 264 };
        _summaryFade = new MotionValue<double>(this, 1, MotionVectors.Double);
        _summaryFade.Changed += _ => InvalidateVisual();
        _springLoop = new LiveLoop(this, StepSprings);

        _itemsWatcher = new ChartsBItemsWatcher(MarkDataDirty);
        _metricsWatcher = new ChartsBItemsWatcher(MarkDataDirty);
        _categoriesWatcher = new ChartsBItemsWatcher(MarkDataDirty);
        _hiddenWatcher = new ChartsBItemsWatcher(OnHiddenCollectionChanged);

        _inlineItems.CollectionChanged += (_, _) =>
        {
            if (!_itemsWatcher.IsSubscribed && ReferenceEquals(_itemsWatcher.Source, _inlineItems))
            {
                MarkDataDirty();
            }
        };
        _inlineMetrics.CollectionChanged += (_, _) =>
        {
            if (!_metricsWatcher.IsSubscribed && ReferenceEquals(_metricsWatcher.Source, _inlineMetrics))
            {
                MarkDataDirty();
            }
        };
        _inlineCategories.CollectionChanged += (_, _) =>
        {
            if (!_categoriesWatcher.IsSubscribed && ReferenceEquals(_categoriesWatcher.Source, _inlineCategories))
            {
                MarkDataDirty();
            }
        };

        _drag = new DragTracker(this, new DragOptions
        {
            Axis = DragAxis.Horizontal,
            RejectCrossAxis = true,
            Threshold = 4,
            CapturePointer = true,
            LeftButtonOnly = true
        });
        _drag.CanBegin = CanBeginPlotDrag;
        _drag.Pressed += OnDragPressed;
        _drag.Started += OnDragStarted;
        _drag.Moved += OnDragMoved;
        _drag.Completed += OnDragCompleted;
        _drag.Cancelled += OnDragCancelled;
        _drag.Released += OnDragReleased;

        VisualChildren.Add(_legend);
        LogicalChildren.Add(_legend);
        VisualChildren.Add(_overlay);

        SetCurrentValue(ItemsProperty, _inlineItems);
        SetCurrentValue(MetricsProperty, _inlineMetrics);
        SetCurrentValue(CategoriesProperty, _inlineCategories);
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        UpdateAccessibility();
    }

    static Beeswarm()
    {
        AffectsMeasure<Beeswarm>(
            PlotHeightProperty,
            AxisHeightProperty,
            HeaderGapProperty,
            IsLegendVisibleProperty,
            IsSummaryVisibleProperty);
        AffectsRender<Beeswarm>(
            ShowReferenceLineProperty,
            ReferenceValueProperty,
            ReferenceLabelProperty,
            BrushHandleWidthProperty);
    }

    /// <inheritdoc cref="ItemsProperty"/>
    public IList<BeeswarmItem>? Items
    {
        get => GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    /// <inheritdoc cref="MetricsProperty"/>
    public IList<BeeswarmMetric>? Metrics
    {
        get => GetValue(MetricsProperty);
        set => SetValue(MetricsProperty, value);
    }

    /// <inheritdoc cref="MetricProperty"/>
    public string? Metric
    {
        get => GetValue(MetricProperty);
        set => SetValue(MetricProperty, value);
    }

    /// <inheritdoc cref="CategoriesProperty"/>
    public IList<BeeswarmCategory>? Categories
    {
        get => GetValue(CategoriesProperty);
        set => SetValue(CategoriesProperty, value);
    }

    /// <inheritdoc cref="GroupByProperty"/>
    public string? GroupBy
    {
        get => GetValue(GroupByProperty);
        set => SetValue(GroupByProperty, value);
    }

    /// <inheritdoc cref="GroupOrderProperty"/>
    public IDictionary<string, IReadOnlyList<string>>? GroupOrder
    {
        get => GetValue(GroupOrderProperty);
        set => SetValue(GroupOrderProperty, value);
    }

    /// <inheritdoc cref="ScaleProperty"/>
    public BeeswarmScale Scale
    {
        get => GetValue(ScaleProperty);
        set => SetValue(ScaleProperty, value);
    }

    /// <inheritdoc cref="LabelProperty"/>
    public string? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <inheritdoc cref="BrushProperty"/>
    public BeeswarmRange? Brush
    {
        get => GetValue(BrushProperty);
        set => SetValue(BrushProperty, value);
    }

    /// <inheritdoc cref="BrushStartProperty"/>
    public double? BrushStart
    {
        get => GetValue(BrushStartProperty);
        set => SetValue(BrushStartProperty, value);
    }

    /// <inheritdoc cref="BrushEndProperty"/>
    public double? BrushEnd
    {
        get => GetValue(BrushEndProperty);
        set => SetValue(BrushEndProperty, value);
    }

    /// <inheritdoc cref="HiddenCategoriesProperty"/>
    public IList<string>? HiddenCategories
    {
        get => GetValue(HiddenCategoriesProperty);
        set => SetValue(HiddenCategoriesProperty, value);
    }

    /// <inheritdoc cref="SummarizeProperty"/>
    public Func<IReadOnlyList<BeeswarmItem>, bool, string>? Summarize
    {
        get => GetValue(SummarizeProperty);
        set => SetValue(SummarizeProperty, value);
    }

    /// <inheritdoc cref="ShowReferenceLineProperty"/>
    public bool ShowReferenceLine
    {
        get => GetValue(ShowReferenceLineProperty);
        set => SetValue(ShowReferenceLineProperty, value);
    }

    /// <inheritdoc cref="ReferenceValueProperty"/>
    public double? ReferenceValue
    {
        get => GetValue(ReferenceValueProperty);
        set => SetValue(ReferenceValueProperty, value);
    }

    /// <inheritdoc cref="ReferenceLabelProperty"/>
    public string? ReferenceLabel
    {
        get => GetValue(ReferenceLabelProperty);
        set => SetValue(ReferenceLabelProperty, value);
    }

    /// <inheritdoc cref="UnitProperty"/>
    public string Unit
    {
        get => GetValue(UnitProperty);
        set => SetValue(UnitProperty, value);
    }

    /// <inheritdoc cref="ValueFormatterProperty"/>
    public Func<double, string>? ValueFormatter
    {
        get => GetValue(ValueFormatterProperty);
        set => SetValue(ValueFormatterProperty, value);
    }

    /// <inheritdoc cref="TickFormatterProperty"/>
    public Func<double, string>? TickFormatter
    {
        get => GetValue(TickFormatterProperty);
        set => SetValue(TickFormatterProperty, value);
    }

    /// <inheritdoc cref="PlotHeightProperty"/>
    public double PlotHeight
    {
        get => GetValue(PlotHeightProperty);
        set => SetValue(PlotHeightProperty, value);
    }

    /// <inheritdoc cref="IsLegendVisibleProperty"/>
    public bool IsLegendVisible
    {
        get => GetValue(IsLegendVisibleProperty);
        set => SetValue(IsLegendVisibleProperty, value);
    }

    /// <inheritdoc cref="IsSummaryVisibleProperty"/>
    public bool IsSummaryVisible
    {
        get => GetValue(IsSummaryVisibleProperty);
        set => SetValue(IsSummaryVisibleProperty, value);
    }

    /// <inheritdoc cref="EmptyLabelProperty"/>
    public string EmptyLabel
    {
        get => GetValue(EmptyLabelProperty);
        set => SetValue(EmptyLabelProperty, value);
    }

    /// <summary>Raised while dragging or changing the horizontal range brush, and with a null range when cleared.</summary>
    public event EventHandler<BeeswarmBrushChangedEventArgs>? BrushChanged;

    /// <summary>Raised when a category is hidden or shown via the legend or <see cref="ToggleCategory"/>.</summary>
    public event EventHandler<BeeswarmHiddenCategoriesChangedEventArgs>? HiddenCategoriesChanged;

    /// <summary>Raised when the active (hovered or keyboard-focused) dot changes, or clears.</summary>
    public event EventHandler<BeeswarmItemEventArgs>? ActiveItemChanged;

    /// <summary>Raised when the user invokes a dot by clicking it or pressing Enter or Space.</summary>
    public event EventHandler<BeeswarmItemEventArgs>? ItemInvoked;

    internal double DotRadius
    {
        get => GetValue(DotRadiusProperty);
        set => SetValue(DotRadiusProperty, value);
    }

    internal double MinDotRadius
    {
        get => GetValue(MinDotRadiusProperty);
        set => SetValue(MinDotRadiusProperty, value);
    }

    internal double DotGap
    {
        get => GetValue(DotGapProperty);
        set => SetValue(DotGapProperty, value);
    }

    internal double HitRadius
    {
        get => GetValue(HitRadiusProperty);
        set => SetValue(HitRadiusProperty, value);
    }

    internal double RowGap
    {
        get => GetValue(RowGapProperty);
        set => SetValue(RowGapProperty, value);
    }

    internal double AxisHeight
    {
        get => GetValue(AxisHeightProperty);
        set => SetValue(AxisHeightProperty, value);
    }

    internal double HeaderGap
    {
        get => GetValue(HeaderGapProperty);
        set => SetValue(HeaderGapProperty, value);
    }

    internal double TooltipGap
    {
        get => GetValue(TooltipGapProperty);
        set => SetValue(TooltipGapProperty, value);
    }

    internal double BrushHandleWidth
    {
        get => GetValue(BrushHandleWidthProperty);
        set => SetValue(BrushHandleWidthProperty, value);
    }

    internal ChartsBPalette Palette => _palette;

    internal WrapPanel Legend => _legend;

    internal BeeswarmPlacement? Placement => _placement;

    internal bool IsSpringAnimating => _springLoop.IsRunning;

    internal bool IsShowingEmptyLabel => _placement is null || _placement.IsEmpty;

    internal int DrawnDotCount => _dots.Count;

    /// <summary>Currently brushed items in ascending value order, or an empty list when no brush is active.</summary>
    public IReadOnlyList<BeeswarmItem> BrushedItems => GetBrushedItems();

    /// <summary>Live summary text shown above the plot and exposed to assistive technology.</summary>
    public string Summary
    {
        get
        {
            EnsurePlacementForSummary();
            return BuildSummaryText();
        }
    }

    /// <summary>Clears any active horizontal range brush.</summary>
    public void ClearBrush()
    {
        _brushKeyAnchorIndex = -1;
        _brushKeyAnchorValue = double.NaN;
        if (_activeBrush is null && BrushStart is null && BrushEnd is null)
        {
            return;
        }
        ApplyBrush(null, raiseEvent: true);
    }

    /// <summary>Toggles visibility of the category with key <paramref name="categoryKey"/>.</summary>
    public void ToggleCategory(string categoryKey)
    {
        if (categoryKey is null)
        {
            return;
        }
        if (!_hiddenSet.Add(categoryKey))
        {
            _hiddenSet.Remove(categoryKey);
        }
        var snapshot = _hiddenSet.OrderBy(static k => k, StringComparer.Ordinal).ToArray();
        _syncingHidden = true;
        try
        {
            SetCurrentValue(HiddenCategoriesProperty, snapshot);
        }
        finally
        {
            _syncingHidden = false;
        }
        MarkDataDirty();
        HiddenCategoriesChanged?.Invoke(this, new BeeswarmHiddenCategoriesChangedEventArgs(snapshot));
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ItemsProperty)
        {
            _itemsWatcher.SetSource(change.GetNewValue<IList<BeeswarmItem>?>() as IEnumerable);
        }
        else if (change.Property == MetricsProperty)
        {
            _metricsWatcher.SetSource(change.GetNewValue<IList<BeeswarmMetric>?>() as IEnumerable);
        }
        else if (change.Property == CategoriesProperty)
        {
            _categoriesWatcher.SetSource(change.GetNewValue<IList<BeeswarmCategory>?>() as IEnumerable);
        }
        else if (change.Property == HiddenCategoriesProperty)
        {
            var next = change.GetNewValue<IList<string>?>();
            _hiddenWatcher.SetSource(next as IEnumerable);
            if (!_syncingHidden)
            {
                SyncHiddenSetFromProperty(next);
            }
        }
        else if (change.Property == MetricProperty || change.Property == ScaleProperty)
        {
            // Changing the metric clears any active brush (values are in the previous metric's units).
            if (_activeBrush is not null || BrushStart is not null || BrushEnd is not null)
            {
                ClearBrush();
            }
            MarkDataDirty();
        }
        else if (change.Property == GroupByProperty || change.Property == GroupOrderProperty)
        {
            MarkDataDirty();
        }
        else if (change.Property == BrushProperty)
        {
            if (!_syncingBrush)
            {
                ApplyBrush(change.GetNewValue<BeeswarmRange?>(), raiseEvent: true);
            }
        }
        else if (change.Property == BrushStartProperty || change.Property == BrushEndProperty)
        {
            if (!_syncingBrush)
            {
                SyncBrushFromBounds();
            }
        }
        else if (change.Property == SummarizeProperty || change.Property == ShowReferenceLineProperty ||
                 change.Property == ReferenceValueProperty || change.Property == ReferenceLabelProperty ||
                 change.Property == UnitProperty || change.Property == ValueFormatterProperty ||
                 change.Property == TickFormatterProperty || change.Property == EmptyLabelProperty)
        {
            _textDirty = true;
            _summaryDirty = true;
            _tipSignature = null;
            SyncTooltip();
            UpdateAccessibility();
            Repaint();
        }
        else if (change.Property == LabelProperty)
        {
            UpdateAccessibility();
        }
        else if (change.Property == DotRadiusProperty || change.Property == MinDotRadiusProperty ||
                 change.Property == DotGapProperty || change.Property == RowGapProperty ||
                 change.Property == PlotHeightProperty || change.Property == AxisHeightProperty ||
                 change.Property == HeaderGapProperty || change.Property == IsSummaryVisibleProperty)
        {
            _placementDirty = true;
            _textDirty = true;
            InvalidateMeasure();
            Repaint();
        }
        else if (change.Property == IsLegendVisibleProperty)
        {
            SyncLegendVisibility();
            InvalidateMeasure();
            Repaint();
        }
        else if (change.Property == ArcMotion.LevelProperty)
        {
            if (!ArcMotion.IsFull(this))
            {
                SnapSpringsToTarget();
            }
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _itemsWatcher.Attach();
        _metricsWatcher.Attach();
        _categoriesWatcher.Attach();
        _hiddenWatcher.Attach();
        _reveal.Attach();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _itemsWatcher.Detach();
        _metricsWatcher.Detach();
        _categoriesWatcher.Detach();
        _hiddenWatcher.Detach();
        _reveal.Detach();
        _springLoop.Stop();
        _drag.Cancel();
        DisposeText();
    }

    private void OnPaletteChanged()
    {
        _textDirty = true;
        _summaryDirty = true;
        _tipSignature = null;
        foreach (var child in _legend.Children)
        {
            if (child is BeeswarmLegendItem item)
            {
                item.InvalidateInk();
            }
        }
        SyncTooltip();
        Repaint();
    }

    private void OnHiddenCollectionChanged()
    {
        if (!_syncingHidden)
        {
            SyncHiddenSetFromProperty(HiddenCategories);
        }
    }

    private void SyncHiddenSetFromProperty(IList<string>? list)
    {
        _hiddenSet.Clear();
        if (list is not null)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if (list[i] is { } key)
                {
                    _hiddenSet.Add(key);
                }
            }
        }
        MarkDataDirty();
    }

    private void SyncBrushFromBounds()
    {
        var start = BrushStart;
        var end = BrushEnd;
        if (start is { } s && end is { } e && double.IsFinite(s) && double.IsFinite(e))
        {
            ApplyBrush(new BeeswarmRange(s, e), raiseEvent: true);
        }
        else if (_activeBrush is not null)
        {
            _activeBrush = null;
            _syncingBrush = true;
            try
            {
                SetCurrentValue(BrushProperty, null);
            }
            finally
            {
                _syncingBrush = false;
            }
            OnBrushVisualChanged();
            BrushChanged?.Invoke(this, new BeeswarmBrushChangedEventArgs(null, Array.Empty<BeeswarmItem>()));
        }
    }

    private void ApplyBrush(BeeswarmRange? next, bool raiseEvent)
    {
        if (next is { } r && (!double.IsFinite(r.Start) || !double.IsFinite(r.End)))
        {
            next = null;
        }
        if (Nullable.Equals(_activeBrush, next) &&
            Nullable.Equals(Brush, next) &&
            Nullable.Equals(BrushStart, next?.Start) &&
            Nullable.Equals(BrushEnd, next?.End))
        {
            return;
        }
        _activeBrush = next;
        _syncingBrush = true;
        try
        {
            SetCurrentValue(BrushProperty, next);
            SetCurrentValue(BrushStartProperty, next?.Start);
            SetCurrentValue(BrushEndProperty, next?.End);
        }
        finally
        {
            _syncingBrush = false;
        }
        OnBrushVisualChanged();
        if (raiseEvent)
        {
            BrushChanged?.Invoke(this, new BeeswarmBrushChangedEventArgs(next, GetBrushedItems()));
        }
    }

    private void OnBrushVisualChanged()
    {
        _summaryDirty = true;
        _brushBadgeDirty = true;
        TriggerReducedSummaryFade();
        UpdateAccessibility();
        Repaint();
    }

    private void TriggerReducedSummaryFade()
    {
        if (ArcMotion.GetEffectiveLevel(this) == ArcMotionLevel.Reduced && IsLoaded)
        {
            _summaryFade.Jump(0.35);
            _ = _summaryFade.AnimateTo(1, MotionSpec.Tween(ArcMotionPresets.Fast, ArcEasings.Standard));
        }
        else
        {
            _summaryFade.Jump(1);
        }
    }

    private void MarkDataDirty()
    {
        _placementDirty = true;
        _dataChanged = true;
        _textDirty = true;
        _summaryDirty = true;
        _brushBadgeDirty = true;
        _tipSignature = null;
        InvalidateMeasure();
        Repaint();
    }

    // ---- metric resolution & formatting -----------------------------------------------------------------------

    internal BeeswarmMetric? ResolveActiveMetric()
    {
        var metrics = Metrics;
        if (metrics is null || metrics.Count == 0)
        {
            return null;
        }
        var key = Metric;
        if (!string.IsNullOrEmpty(key))
        {
            for (var i = 0; i < metrics.Count; i++)
            {
                if (metrics[i] is { } m && string.Equals(m.Key, key, StringComparison.Ordinal))
                {
                    return m;
                }
            }
        }
        return metrics[0];
    }

    internal string? ActiveMetricKey => ResolveActiveMetric()?.Key ?? Metric;

    internal BeeswarmScale ActiveScale => ResolveActiveMetric()?.Scale ?? Scale;

    internal string FormatValue(double value)
    {
        if (!double.IsFinite(value))
        {
            return "—";
        }
        var metric = ResolveActiveMetric();
        if (metric?.ValueFormatter is { } mf)
        {
            return mf(value);
        }
        if (ValueFormatter is { } vf)
        {
            return vf(value);
        }
        var unit = metric?.Unit ?? Unit;
        return ChartsBMath.Grouped(value).Replace("-", "−") + unit;
    }

    internal string FormatTick(double value)
    {
        if (!double.IsFinite(value))
        {
            return string.Empty;
        }
        var metric = ResolveActiveMetric();
        if (metric?.TickFormatter is { } tf)
        {
            return tf(value);
        }
        if (TickFormatter is { } cf)
        {
            return cf(value);
        }
        if (metric?.ValueFormatter is { } mf)
        {
            return mf(value);
        }
        if (ValueFormatter is { } vf)
        {
            return vf(value);
        }
        var unit = metric?.Unit ?? Unit;
        if (Math.Abs(value) >= 1000)
        {
            return Primitives.ArcFormatting.Compact(value, ChartsBMath.EnUs).Replace("-", "−") + unit;
        }
        return ChartsBMath.Grouped(value).Replace("-", "−") + unit;
    }

    internal Color CategoryColor(int categoryIndex)
    {
        if (_placement is { } placement && categoryIndex >= 0 && categoryIndex < placement.Categories.Length)
        {
            var cat = placement.Categories[categoryIndex];
            return cat.FixedColor ?? _palette.Series(cat.PaletteIndex % 4);
        }
        return _palette.Series(Math.Max(0, categoryIndex) % 4);
    }

    // ---- layout -----------------------------------------------------------------------------------------------

    private double SummaryBandHeight => IsSummaryVisible ? Math.Ceiling(Math.Max(_palette.TypeSM * 1.5, 22)) + HeaderGap : 0;

    private double MeasureRowLabelGutter(double availableWidth)
    {
        if (availableWidth < CompactWidth)
        {
            return 0;
        }
        var items = Items;
        if (items is null || items.Count == 0)
        {
            return 0;
        }
        var groupBy = GroupBy;
        var hasGroups = !string.IsNullOrEmpty(groupBy);
        if (!hasGroups && groupBy is null)
        {
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i] is { } item && !string.IsNullOrEmpty(item.Group))
                {
                    hasGroups = true;
                    break;
                }
            }
        }
        if (!hasGroups)
        {
            return 0;
        }
        var maxChars = 0;
        for (var i = 0; i < items.Count; i++)
        {
            var g = items[i]?.GroupOf(groupBy);
            if (!string.IsNullOrEmpty(g) && g.Length > maxChars)
            {
                maxChars = g.Length;
            }
        }
        var estimated = maxChars * (_palette.TypeXS * 0.62) + 18;
        return ChartsBMath.Clamp(estimated, 68, 128);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 600 : Math.Max(120, availableSize.Width);
        EnsurePlacement(new Size(width, Math.Max(80, PlotHeight)));
        SyncLegendChildren();
        _overlay.Measure(availableSize);

        var plotBottom = SummaryBandHeight + Math.Max(80, PlotHeight) + AxisHeight;
        var totalHeight = plotBottom;
        if (IsLegendVisible && _legend.Children.Count > 0)
        {
            _legend.Measure(new Size(width, double.PositiveInfinity));
            totalHeight += HeaderGap + _legend.DesiredSize.Height;
        }
        return new Size(width, totalHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        EnsurePlacement(finalSize);
        SyncLegendChildren();
        _overlay.Arrange(new Rect(finalSize));

        var plotBottom = SummaryBandHeight + Math.Max(80, PlotHeight) + AxisHeight;
        if (IsLegendVisible && _legend.Children.Count > 0)
        {
            var legendSize = _legend.DesiredSize;
            _legend.Arrange(new Rect(0, plotBottom + HeaderGap, finalSize.Width, legendSize.Height));
        }
        else
        {
            _legend.Arrange(default);
        }
        return finalSize;
    }

    private void EnsurePlacementForSummary()
    {
        if (_placement is null || _placementDirty)
        {
            var width = Bounds.Width > 0 ? Bounds.Width : 600;
            EnsurePlacement(new Size(width, Math.Max(80, PlotHeight)));
        }
    }

    private void EnsurePlacement(Size size)
    {
        if (!_placementDirty && Math.Abs(size.Width - _placedSize.Width) < 0.5 && Math.Abs(PlotHeight - _placedSize.Height) < 0.5 && _placement is not null)
        {
            return;
        }
        _placementDirty = false;
        _placedSize = new Size(size.Width, PlotHeight);

        var prevActiveKey = ActiveDotStableKey;
        var items = SnapshotItems();
        var categories = SnapshotCategories();
        var plotTop = SummaryBandHeight;
        var compactHeaders = size.Width < CompactWidth;
        var rowLabelWidth = MeasureRowLabelGutter(size.Width);

        var options = new BeeswarmLayoutOptions(
            Width: Math.Max(120, size.Width),
            PlotTop: plotTop,
            PlotHeight: Math.Max(80, PlotHeight),
            MaxDotRadius: DotRadius,
            MinDotRadius: MinDotRadius,
            DotGap: DotGap,
            RowGap: RowGap,
            RowLabelWidth: rowLabelWidth,
            CompactRowHeaders: compactHeaders,
            MetricKey: ActiveMetricKey,
            Scale: ActiveScale,
            GroupBy: GroupBy,
            GroupOrder: GroupOrder);

        var next = BeeswarmLayout.Arrange(items, categories, _hiddenSet, options);
        _placement = next;
        Focusable = !next.IsEmpty;
        _textDirty = true;
        _summaryDirty = true;
        _brushBadgeDirty = true;

        var dataChanged = _dataChanged;
        _dataChanged = false;

        RestoreActiveSelection(prevActiveKey);
        RetargetSprings(next, dataChanged);
        SyncLegendChildren();
        SyncTooltip();
        UpdateAccessibility();
        Repaint();
    }

    private List<BeeswarmItem> SnapshotItems()
    {
        var result = new List<BeeswarmItem>();
        if (Items is { } items)
        {
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i] is { } item)
                {
                    result.Add(item);
                }
            }
        }
        return result;
    }

    private List<BeeswarmCategory>? SnapshotCategories()
    {
        if (Categories is not { Count: > 0 } categories)
        {
            return null;
        }
        var result = new List<BeeswarmCategory>(categories.Count);
        for (var i = 0; i < categories.Count; i++)
        {
            if (categories[i] is { } cat)
            {
                result.Add(cat);
            }
        }
        return result;
    }

    private void SyncLegendChildren()
    {
        var placement = _placement;
        var categories = placement?.Categories;
        var count = categories?.Length ?? 0;
        var wanted = IsLegendVisible && count > 0;
        _legend.IsVisible = wanted;
        if (!wanted || categories is null)
        {
            return;
        }

        while (_legend.Children.Count > count)
        {
            _legend.Children.RemoveAt(_legend.Children.Count - 1);
        }
        while (_legend.Children.Count < count)
        {
            _legend.Children.Add(new BeeswarmLegendItem(this));
        }
        for (var i = 0; i < count; i++)
        {
            var cat = categories[i];
            var entry = (BeeswarmLegendItem)_legend.Children[i];
            entry.Configure(i, cat.Key, cat.Label, cat.TotalCount, !cat.IsHidden);
        }
    }

    private void SyncLegendVisibility()
    {
        _legend.IsVisible = IsLegendVisible && (_placement?.Categories.Length ?? 0) > 0;
    }

    private void Repaint()
    {
        InvalidateVisual();
        _overlay?.InvalidateVisual();
    }
}
