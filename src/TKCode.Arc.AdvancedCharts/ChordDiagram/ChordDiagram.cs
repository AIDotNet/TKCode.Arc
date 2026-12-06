using System.Collections;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

/// <summary>
/// Flows between groups drawn as bilateral chord ribbons around a ring. Hover or focus a group to isolate its chords,
/// inspect both directions of any ribbon in the gliding in-ring tooltip, and switch periods or datasets to morph every
/// arc and ribbon on a single spring.
/// </summary>
public partial class ChordDiagram : Control, IChartsBAccessible, Avalonia.Rendering.ICustomHitTest
{
    /// <summary>The whole figure takes the pointer, not only the painted marks.</summary>
    bool Avalonia.Rendering.ICustomHitTest.HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

    /// <summary>The groups around the ring, in order. Stable ids keep each arc morphing across datasets.</summary>
    public static readonly StyledProperty<IList<ChordGroup>?> GroupsProperty =
        AvaloniaProperty.Register<ChordDiagram, IList<ChordGroup>?>(nameof(Groups));

    /// <summary>Square matrix of flows: <c>Matrix[i][j]</c> is the flow from <c>Groups[i]</c> to <c>Groups[j]</c>. The diagonal is ignored.</summary>
    public static readonly StyledProperty<IReadOnlyList<IReadOnlyList<double>>?> MatrixProperty =
        AvaloniaProperty.Register<ChordDiagram, IReadOnlyList<IReadOnlyList<double>>?>(nameof(Matrix));

    /// <summary>Names and order of group categories. The first four take <c>Series1..4</c> hues and appear in the category legend.</summary>
    public static readonly StyledProperty<IList<ChordCategory>?> CategoriesProperty =
        AvaloniaProperty.Register<ChordDiagram, IList<ChordCategory>?>(nameof(Categories));

    /// <summary>What flows, such as "Handoffs between teams"; names the chart for assistive technology.</summary>
    public static readonly StyledProperty<string?> LabelProperty =
        AvaloniaProperty.Register<ChordDiagram, string?>(nameof(Label));

    /// <summary>Formats flows and totals in tooltips, the legend, and assistive technology readings.</summary>
    public static readonly StyledProperty<Func<double, string>?> ValueFormatterProperty =
        AvaloniaProperty.Register<ChordDiagram, Func<double, string>?>(nameof(ValueFormatter));

    /// <summary>Largest diameter of the ring in pixels (default 380). Redraws at the rendered width on narrow screens.</summary>
    public static readonly StyledProperty<double> RingSizeProperty =
        AvaloniaProperty.Register<ChordDiagram, double>(nameof(RingSize), 380);

    /// <summary>Id of the isolated group (two-way; null clears isolation). Unknown ids leave all chords visible.</summary>
    public static readonly StyledProperty<string?> ActiveGroupIdProperty =
        AvaloniaProperty.Register<ChordDiagram, string?>(nameof(ActiveGroupId), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Shows the interactive group legend with outbound totals (default true).</summary>
    public static readonly StyledProperty<bool> IsLegendVisibleProperty =
        AvaloniaProperty.Register<ChordDiagram, bool>(nameof(IsLegendVisible), true);

    /// <summary>Message shown when every flow is zero (default "No flows yet").</summary>
    public static readonly StyledProperty<string> EmptyLabelProperty =
        AvaloniaProperty.Register<ChordDiagram, string>(nameof(EmptyLabel), "No flows yet");

    internal static readonly StyledProperty<double> ArcThicknessProperty =
        AvaloniaProperty.Register<ChordDiagram, double>(nameof(ArcThickness), 14);

    internal static readonly StyledProperty<double> ArcCornerRadiusProperty =
        AvaloniaProperty.Register<ChordDiagram, double>(nameof(ArcCornerRadius), 3);

    internal static readonly StyledProperty<double> PadAngleProperty =
        AvaloniaProperty.Register<ChordDiagram, double>(nameof(PadAngle), 0.04);

    internal static readonly StyledProperty<double> RibbonInsetProperty =
        AvaloniaProperty.Register<ChordDiagram, double>(nameof(RibbonInset), 3);

    internal static readonly StyledProperty<double> LabelGapProperty =
        AvaloniaProperty.Register<ChordDiagram, double>(nameof(LabelGap), 8);

    internal static readonly StyledProperty<double> FigureGapProperty =
        AvaloniaProperty.Register<ChordDiagram, double>(nameof(FigureGap), 16);

    internal static readonly StyledProperty<double> LegendGapProperty =
        AvaloniaProperty.Register<ChordDiagram, double>(nameof(LegendGap), 24);

    internal static readonly StyledProperty<double> LegendMinWidthProperty =
        AvaloniaProperty.Register<ChordDiagram, double>(nameof(LegendMinWidth), 200);

    internal static readonly StyledProperty<double> LegendMaxWidthProperty =
        AvaloniaProperty.Register<ChordDiagram, double>(nameof(LegendMaxWidth), 280);

    internal static readonly StyledProperty<double> LegendRowHeightProperty =
        AvaloniaProperty.Register<ChordDiagram, double>(nameof(LegendRowHeight), 34);

    internal static readonly StyledProperty<double> LegendRowRadiusProperty =
        AvaloniaProperty.Register<ChordDiagram, double>(nameof(LegendRowRadius), 8);

    private const double MinRing = 140;
    private const double TwoColumnMinWidth = 260;

    private static readonly SpringSpec s_ringRevealSpring = ChartsBMath.Physical(0.65, 0);
    private static readonly SpringSpec s_ribbonRevealSpring = ChartsBMath.Physical(0.75, 0);
    private static readonly SpringSpec s_morphSpring = ChartsBMath.Physical(0.68, 0.06);
    private static readonly TimeSpan s_ribbonRevealDelay = TimeSpan.FromMilliseconds(140);

    private readonly ChartsBPalette _palette;
    private readonly ChartsBReveal _reveal;
    private readonly ChartsBTooltip _tooltip;
    private readonly ChartsBOverlay _overlay;
    private readonly ChartsBItemsWatcher _groupsWatcher;
    private readonly ChartsBItemsWatcher _categoriesWatcher;
    private readonly ChartsBItemsWatcher _matrixWatcher;
    private readonly AvaloniaList<ChordGroup> _inlineGroups = new();
    private readonly AvaloniaList<ChordCategory> _inlineCategories = new();
    private readonly ChordLegendPanel _legendPanel;
    private readonly ScrollViewer _legendScroll;
    private readonly ChartSpringArray _springs;
    private readonly MotionValue<double> _ringReveal;
    private readonly MotionValue<double> _ribbonReveal;
    private readonly MotionValue<double> _dim;

    private ChordLayoutModel _model = ChordLayoutModel.Build(null, null, null, 0.04);
    private readonly List<ArcDrawItem> _arcItems = new();
    private readonly List<RibbonDrawItem> _ribbonItems = new();
    private double[] _target = [];
    private bool _suppressWatcher;
    private bool _played;
    private bool _wide;
    private int _legendColumns = 1;
    private double _diameter;
    private Rect _ringRect;
    private Point _ringCenter;
    private double _outerRadius;
    private double _innerRadius;
    private double _ribbonRadius;
    private ChordActiveGroupChangeSource _changeSource;

    /// <summary>An outer ring arc with its cached geometry and tangential label.</summary>
    internal sealed class ArcDrawItem
    {
        public required string Id;
        public required string Label;
        public int GroupIndex;
        public int CategoryIndex;
        public int ColorSlot;
        public StreamGeometry? Geometry;
        public (double Cx, double Cy, double OuterR, double InnerR, double Start, double End, double Corner) GeometryKey;
        public ChartsBRun? LabelRun;
        public int LabelVersion = -1;
        public bool LabelFits;
    }

    /// <summary>A chord ribbon with its cached geometry and stable pair metadata.</summary>
    internal sealed class RibbonDrawItem
    {
        public required string Key;
        public required string GroupAId;
        public required string GroupBId;
        public int RibbonIndex;
        public int GroupA;
        public int GroupB;
        public int DominantGroup;
        public int ColorCategoryIndex;
        public int ColorSlot;
        public StreamGeometry? Geometry;
        public (double Cx, double Cy, double Radius, double SA0, double SA1, double TA0, double TA1) GeometryKey;
    }

    /// <summary>Creates a chord diagram.</summary>
    public ChordDiagram()
    {
        Focusable = false;
        ClipToBounds = false;
        _palette = new ChartsBPalette(this, OnPaletteChanged);
        _reveal = new ChartsBReveal(this, 0.25, OnRevealed);
        _overlay = new ChartsBOverlay(PaintOverlay) { ZIndex = 3 };
        _tooltip = new ChartsBTooltip(this, ArcMotionPresets.Snappy, _overlay.InvalidateVisual) { MinWidth = 170, MaxWidth = 250 };
        _legendPanel = new ChordLegendPanel(this);
        _legendScroll = new ScrollViewer
        {
            Content = _legendPanel,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalAlignment = VerticalAlignment.Top,
            ZIndex = 1
        };
        _springs = new ChartSpringArray(this);
        _springs.Changed += OnSpringsChanged;
        _springs.Settled += OnSpringsSettled;
        _ringReveal = Painted(1);
        _ribbonReveal = Painted(1);
        _dim = Painted(0);

        _groupsWatcher = new ChartsBItemsWatcher(OnCollectionChanged);
        _categoriesWatcher = new ChartsBItemsWatcher(OnCollectionChanged);
        _matrixWatcher = new ChartsBItemsWatcher(OnCollectionChanged);

        _inlineGroups.CollectionChanged += (_, _) =>
        {
            if (!_groupsWatcher.IsSubscribed && ReferenceEquals(_groupsWatcher.Source, _inlineGroups))
            {
                Rebuild();
            }
        };
        _inlineCategories.CollectionChanged += (_, _) =>
        {
            if (!_categoriesWatcher.IsSubscribed && ReferenceEquals(_categoriesWatcher.Source, _inlineCategories))
            {
                Rebuild();
            }
        };

        VisualChildren.Add(_legendScroll);
        LogicalChildren.Add(_legendScroll);
        VisualChildren.Add(_overlay);

        _suppressWatcher = true;
        _groupsWatcher.SetSource(_inlineGroups);
        _categoriesWatcher.SetSource(_inlineCategories);
        _suppressWatcher = false;

        SetCurrentValue(GroupsProperty, _inlineGroups);
        SetCurrentValue(CategoriesProperty, _inlineCategories);
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        Rebuild();
    }

    static ChordDiagram()
    {
        AffectsMeasure<ChordDiagram>(
            RingSizeProperty,
            IsLegendVisibleProperty,
            FigureGapProperty,
            LegendGapProperty,
            LegendMinWidthProperty,
            LegendMaxWidthProperty,
            LegendRowHeightProperty,
            LabelGapProperty);
        AffectsRender<ChordDiagram>(ArcThicknessProperty, ArcCornerRadiusProperty, RibbonInsetProperty, LegendRowRadiusProperty);
    }

    private MotionValue<double> Painted(double initial)
    {
        var value = new MotionValue<double>(this, initial, MotionVectors.Double);
        value.Changed += _ => InvalidateVisual();
        return value;
    }

    /// <inheritdoc cref="GroupsProperty"/>
    public IList<ChordGroup>? Groups
    {
        get => GetValue(GroupsProperty);
        set => SetValue(GroupsProperty, value);
    }

    /// <inheritdoc cref="MatrixProperty"/>
    public IReadOnlyList<IReadOnlyList<double>>? Matrix
    {
        get => GetValue(MatrixProperty);
        set => SetValue(MatrixProperty, value);
    }

    /// <inheritdoc cref="CategoriesProperty"/>
    public IList<ChordCategory>? Categories
    {
        get => GetValue(CategoriesProperty);
        set => SetValue(CategoriesProperty, value);
    }

    /// <inheritdoc cref="LabelProperty"/>
    public string? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <inheritdoc cref="ValueFormatterProperty"/>
    public Func<double, string>? ValueFormatter
    {
        get => GetValue(ValueFormatterProperty);
        set => SetValue(ValueFormatterProperty, value);
    }

    /// <inheritdoc cref="RingSizeProperty"/>
    public double RingSize
    {
        get => GetValue(RingSizeProperty);
        set => SetValue(RingSizeProperty, value);
    }

    /// <inheritdoc cref="ActiveGroupIdProperty"/>
    public string? ActiveGroupId
    {
        get => GetValue(ActiveGroupIdProperty);
        set => SetValue(ActiveGroupIdProperty, value);
    }

    /// <inheritdoc cref="IsLegendVisibleProperty"/>
    public bool IsLegendVisible
    {
        get => GetValue(IsLegendVisibleProperty);
        set => SetValue(IsLegendVisibleProperty, value);
    }

    /// <inheritdoc cref="EmptyLabelProperty"/>
    public string EmptyLabel
    {
        get => GetValue(EmptyLabelProperty);
        set => SetValue(EmptyLabelProperty, value);
    }

    /// <summary>Raised when <see cref="ActiveGroupId"/> changes from an arc, ribbon, legend row, keyboard, or code.</summary>
    public event EventHandler<ChordActiveGroupChangedEventArgs>? ActiveGroupChanged;

    internal double ArcThickness
    {
        get => GetValue(ArcThicknessProperty);
        set => SetValue(ArcThicknessProperty, value);
    }

    internal double ArcCornerRadius
    {
        get => GetValue(ArcCornerRadiusProperty);
        set => SetValue(ArcCornerRadiusProperty, value);
    }

    internal double PadAngle
    {
        get => GetValue(PadAngleProperty);
        set => SetValue(PadAngleProperty, value);
    }

    internal double RibbonInset
    {
        get => GetValue(RibbonInsetProperty);
        set => SetValue(RibbonInsetProperty, value);
    }

    internal double LabelGap
    {
        get => GetValue(LabelGapProperty);
        set => SetValue(LabelGapProperty, value);
    }

    internal double FigureGap
    {
        get => GetValue(FigureGapProperty);
        set => SetValue(FigureGapProperty, value);
    }

    internal double LegendGap
    {
        get => GetValue(LegendGapProperty);
        set => SetValue(LegendGapProperty, value);
    }

    internal double LegendMinWidth
    {
        get => GetValue(LegendMinWidthProperty);
        set => SetValue(LegendMinWidthProperty, value);
    }

    internal double LegendMaxWidth
    {
        get => GetValue(LegendMaxWidthProperty);
        set => SetValue(LegendMaxWidthProperty, value);
    }

    internal double LegendRowHeight
    {
        get => GetValue(LegendRowHeightProperty);
        set => SetValue(LegendRowHeightProperty, value);
    }

    internal double LegendRowRadius
    {
        get => GetValue(LegendRowRadiusProperty);
        set => SetValue(LegendRowRadiusProperty, value);
    }

    internal ChartsBPalette Palette => _palette;
    internal ChordLayoutModel Model => _model;
    internal bool IsEmpty => _model.IsEmpty;
    internal bool IsRevealed => _reveal.IsRevealed;
    internal bool IsMorphing => _springs.IsAnimating || _ringReveal.IsAnimating || _ribbonReveal.IsAnimating;
    internal bool IsLegendBeside => _wide;
    internal int LegendColumns => _legendColumns;
    internal double Diameter => _diameter;
    internal Point RingCenter => _ringCenter;
    internal double OuterRadius => _outerRadius;
    internal double InnerRadius => _innerRadius;
    internal double RibbonRadius => _ribbonRadius;
    internal IEnumerable<ChordLegendRow> LegendRows => _legendPanel.VisibleRows;
    internal bool IsCategoryLegendVisible => _legendPanel.IsCategoryStripVisible;

    /// <summary>Current on-screen angles and opacity of a group arc.</summary>
    internal (double Start, double End, double Alpha) ArcValuesOf(int groupIndex)
    {
        var values = _springs.Values;
        var at = groupIndex * ChordLayoutModel.ArcSlots;
        if (at + 2 >= values.Length)
        {
            return (0, 0, 0);
        }
        return (values[at], values[at + 1], values[at + 2]);
    }

    /// <summary>Current on-screen sub-arc angles and opacity of a ribbon.</summary>
    internal (double SA0, double SA1, double TA0, double TA1, double Alpha) RibbonValuesOf(int ribbonIndex)
    {
        var values = _springs.Values;
        var at = _arcItems.Count * ChordLayoutModel.ArcSlots + ribbonIndex * ChordLayoutModel.RibbonSlots;
        if (at + 4 >= values.Length)
        {
            return (0, 0, 0, 0, 0);
        }
        return (values[at], values[at + 1], values[at + 2], values[at + 3], values[at + 4]);
    }

    /// <summary>Whether the group's outer arc label fits at the current rendered ring size.</summary>
    internal bool IsArcLabelVisible(int groupIndex)
        => groupIndex >= 0 && groupIndex < _arcItems.Count && _arcItems[groupIndex].LabelFits;

    /// <summary>Cached geometry of a group arc (for cache-stability tests).</summary>
    internal StreamGeometry? ArcGeometryOf(int groupIndex)
        => groupIndex >= 0 && groupIndex < _arcItems.Count ? _arcItems[groupIndex].Geometry : null;

    /// <summary>Cached geometry of a ribbon (for cache-stability tests).</summary>
    internal StreamGeometry? RibbonGeometryOf(int ribbonIndex)
        => ribbonIndex >= 0 && ribbonIndex < _ribbonItems.Count ? _ribbonItems[ribbonIndex].Geometry : null;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == GroupsProperty)
        {
            SetSource(_groupsWatcher, change.GetNewValue<IList<ChordGroup>?>() as IEnumerable ?? _inlineGroups);
        }
        else if (change.Property == CategoriesProperty)
        {
            SetSource(_categoriesWatcher, change.GetNewValue<IList<ChordCategory>?>() as IEnumerable ?? _inlineCategories);
        }
        else if (change.Property == MatrixProperty)
        {
            SetSource(_matrixWatcher, change.GetNewValue<IReadOnlyList<IReadOnlyList<double>>?>() as IEnumerable);
        }
        else if (change.Property == PadAngleProperty)
        {
            Rebuild();
        }
        else if (change.Property == ActiveGroupIdProperty)
        {
            OnActiveGroupIdChanged(change.GetOldValue<string?>(), change.GetNewValue<string?>());
        }
        else if (change.Property == ValueFormatterProperty)
        {
            _tipSignature = null;
            _legendPanel.RefreshAll();
            SyncTooltip();
            UpdateAccessibility();
            InvalidateVisual();
        }
        else if (change.Property == EmptyLabelProperty)
        {
            DisposeEmptyRun();
            UpdateAccessibility();
            InvalidateVisual();
        }
        else if (change.Property == LabelProperty)
        {
            UpdateAccessibility();
        }
        else if (change.Property == IsLegendVisibleProperty)
        {
            UpdateLegendVisibility();
            InvalidateMeasure();
        }
        else if (change.Property == ArcThicknessProperty || change.Property == ArcCornerRadiusProperty ||
                 change.Property == RibbonInsetProperty || change.Property == LabelGapProperty)
        {
            ComputeRingMetrics(_ringRect);
            InvalidateGeometries();
            RefreshLabelFits();
            InvalidateVisual();
        }
        else if (change.Property == LegendRowHeightProperty || change.Property == LegendRowRadiusProperty)
        {
            _legendPanel.RowHeight = LegendRowHeight;
            _legendPanel.RefreshAll();
            InvalidateMeasure();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _groupsWatcher.Attach();
        _categoriesWatcher.Attach();
        _matrixWatcher.Attach();
        _reveal.Attach();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _groupsWatcher.Detach();
        _categoriesWatcher.Detach();
        _matrixWatcher.Detach();
        _reveal.Detach();
        DisposeAllText();
    }

    private void SetSource(ChartsBItemsWatcher watcher, IEnumerable? source)
    {
        _suppressWatcher = true;
        watcher.SetSource(source);
        _suppressWatcher = false;
        Rebuild();
    }

    private void OnCollectionChanged()
    {
        if (!_suppressWatcher)
        {
            Rebuild();
        }
    }

    private void OnPaletteChanged()
    {
        DisposeEmptyRun();
        _tipSignature = null;
        foreach (var arc in _arcItems)
        {
            arc.LabelVersion = -1;
        }
        RefreshLabelFits();
        _legendPanel.OnPaletteChanged();
        SyncTooltip();
        InvalidateMeasure();
        InvalidateVisual();
        _overlay.InvalidateVisual();
    }

    // ---- model and morphing -----------------------------------------------------------------------------------

    private void Rebuild()
    {
        var previousGroups = new Dictionary<string, (double Start, double End, double Alpha, double VStart, double VEnd, double VAlpha, ArcDrawItem Item)>(StringComparer.Ordinal);
        var previousRibbons = new Dictionary<string, (double SA0, double SA1, double TA0, double TA1, double Alpha, double VSA0, double VSA1, double VTA0, double VTA1, double VAlpha, RibbonDrawItem Item)>(StringComparer.Ordinal);

        var oldValues = _springs.Values;
        var oldVelocities = _springs.Velocities;
        var oldArcBase = _arcItems.Count * ChordLayoutModel.ArcSlots;

        for (var i = 0; i < _arcItems.Count; i++)
        {
            var at = i * ChordLayoutModel.ArcSlots;
            if (at + 2 < oldValues.Length)
            {
                var item = _arcItems[i];
                if (item.GroupIndex >= 0 || oldValues[at + 2] > 0.01)
                {
                    previousGroups[item.Id] = (oldValues[at], oldValues[at + 1], oldValues[at + 2],
                        oldVelocities[at], oldVelocities[at + 1], oldVelocities[at + 2], item);
                }
            }
        }

        for (var i = 0; i < _ribbonItems.Count; i++)
        {
            var at = oldArcBase + i * ChordLayoutModel.RibbonSlots;
            if (at + 4 < oldValues.Length)
            {
                var item = _ribbonItems[i];
                if (item.RibbonIndex >= 0 || oldValues[at + 4] > 0.01)
                {
                    previousRibbons[item.Key] = (oldValues[at], oldValues[at + 1], oldValues[at + 2], oldValues[at + 3], oldValues[at + 4],
                        oldVelocities[at], oldVelocities[at + 1], oldVelocities[at + 2], oldVelocities[at + 3], oldVelocities[at + 4], item);
                }
            }
        }

        var keyGroupId = _keyGroup >= 0 && _keyGroup < _model.Groups.Count ? _model.Groups[_keyGroup].Id : null;
        var keyRibbonKey = _keyRibbon >= 0 && _keyRibbon < _model.Ribbons.Count ? _model.Ribbons[_keyRibbon].Key : null;

        _model = ChordLayoutModel.Build(Groups ?? _inlineGroups, Matrix, Categories ?? _inlineCategories, PadAngle);
        Focusable = !_model.IsEmpty;

        var animate = _reveal.IsRevealed && _played && ArcMotion.IsFull(this) && IsLoaded;

        // Build new live arc items + leaving ghosts (when morphing under Full motion).
        var newArcs = new List<ArcDrawItem>(_model.Groups.Count);
        var survivingGroupIds = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < _model.Groups.Count; i++)
        {
            var group = _model.Groups[i];
            survivingGroupIds.Add(group.Id);
            if (previousGroups.TryGetValue(group.Id, out var prev))
            {
                var reused = prev.Item;
                if (reused.Label != group.Label)
                {
                    reused.Label = group.Label;
                    reused.LabelVersion = -1;
                }
                reused.GroupIndex = i;
                reused.CategoryIndex = group.CategoryIndex;
                reused.ColorSlot = i;
                newArcs.Add(reused);
            }
            else
            {
                newArcs.Add(new ArcDrawItem
                {
                    Id = group.Id,
                    Label = group.Label,
                    GroupIndex = i,
                    CategoryIndex = group.CategoryIndex,
                    ColorSlot = i
                });
            }
        }

        if (animate)
        {
            foreach (var (id, prev) in previousGroups)
            {
                if (!survivingGroupIds.Contains(id) && prev.Alpha > 0.01)
                {
                    prev.Item.GroupIndex = -1;
                    newArcs.Add(prev.Item);
                }
                else if (!survivingGroupIds.Contains(id))
                {
                    prev.Item.LabelRun?.Dispose();
                    prev.Item.LabelRun = null;
                }
            }
        }
        else
        {
            foreach (var (id, prev) in previousGroups)
            {
                if (!survivingGroupIds.Contains(id))
                {
                    prev.Item.LabelRun?.Dispose();
                    prev.Item.LabelRun = null;
                }
            }
        }

        // Build new live ribbon items + leaving ghosts (when morphing under Full motion).
        var newRibbons = new List<RibbonDrawItem>(_model.Ribbons.Count);
        var survivingRibbonKeys = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < _model.Ribbons.Count; i++)
        {
            var ribbon = _model.Ribbons[i];
            var dominant = _model.Groups[ribbon.DominantGroup];
            survivingRibbonKeys.Add(ribbon.Key);
            if (previousRibbons.TryGetValue(ribbon.Key, out var prev))
            {
                var reused = prev.Item;
                reused.GroupAId = ribbon.GroupAId;
                reused.GroupBId = ribbon.GroupBId;
                reused.RibbonIndex = i;
                reused.GroupA = ribbon.GroupA;
                reused.GroupB = ribbon.GroupB;
                reused.DominantGroup = ribbon.DominantGroup;
                reused.ColorCategoryIndex = dominant.CategoryIndex;
                reused.ColorSlot = dominant.Index;
                newRibbons.Add(reused);
            }
            else
            {
                newRibbons.Add(new RibbonDrawItem
                {
                    Key = ribbon.Key,
                    GroupAId = ribbon.GroupAId,
                    GroupBId = ribbon.GroupBId,
                    RibbonIndex = i,
                    GroupA = ribbon.GroupA,
                    GroupB = ribbon.GroupB,
                    DominantGroup = ribbon.DominantGroup,
                    ColorCategoryIndex = dominant.CategoryIndex,
                    ColorSlot = dominant.Index
                });
            }
        }

        if (animate)
        {
            foreach (var (key, prev) in previousRibbons)
            {
                if (!survivingRibbonKeys.Contains(key) && prev.Alpha > 0.01)
                {
                    prev.Item.RibbonIndex = -1;
                    prev.Item.GroupA = -1;
                    prev.Item.GroupB = -1;
                    newRibbons.Add(prev.Item);
                }
            }
        }

        _arcItems.Clear();
        _arcItems.AddRange(newArcs);
        _ribbonItems.Clear();
        _ribbonItems.AddRange(newRibbons);

        var arcCount = _arcItems.Count;
        var ribbonCount = _ribbonItems.Count;
        var newArcBase = arcCount * ChordLayoutModel.ArcSlots;
        var totalSlots = newArcBase + ribbonCount * ChordLayoutModel.RibbonSlots;
        _target = new double[totalSlots];

        for (var i = 0; i < arcCount; i++)
        {
            var at = i * ChordLayoutModel.ArcSlots;
            var item = _arcItems[i];
            if (item.GroupIndex >= 0)
            {
                var group = _model.Groups[item.GroupIndex];
                _target[at] = group.StartAngle;
                _target[at + 1] = group.EndAngle;
                _target[at + 2] = group.SweepAngle > 1e-6 ? 1 : 0;
            }
            else if (previousGroups.TryGetValue(item.Id, out var prev))
            {
                var mid = (prev.Start + prev.End) * 0.5;
                _target[at] = mid;
                _target[at + 1] = mid;
                _target[at + 2] = 0;
            }
        }

        for (var i = 0; i < ribbonCount; i++)
        {
            var at = newArcBase + i * ChordLayoutModel.RibbonSlots;
            var item = _ribbonItems[i];
            if (item.RibbonIndex >= 0)
            {
                var ribbon = _model.Ribbons[item.RibbonIndex];
                _target[at] = ribbon.SourceStartAngle;
                _target[at + 1] = ribbon.SourceEndAngle;
                _target[at + 2] = ribbon.TargetStartAngle;
                _target[at + 3] = ribbon.TargetEndAngle;
                _target[at + 4] = 1;
            }
            else if (previousRibbons.TryGetValue(item.Key, out var prev))
            {
                var midA = (prev.SA0 + prev.SA1) * 0.5;
                var midB = (prev.TA0 + prev.TA1) * 0.5;
                _target[at] = midA;
                _target[at + 1] = midA;
                _target[at + 2] = midB;
                _target[at + 3] = midB;
                _target[at + 4] = 0;
            }
        }

        var target = _target;
        _springs.Reshape(totalSlots, (_, _, values, velocities) =>
        {
            for (var i = 0; i < arcCount; i++)
            {
                var at = i * ChordLayoutModel.ArcSlots;
                var item = _arcItems[i];
                if (animate && previousGroups.TryGetValue(item.Id, out var prev))
                {
                    values[at] = prev.Start;
                    values[at + 1] = prev.End;
                    values[at + 2] = prev.Alpha;
                    velocities[at] = prev.VStart;
                    velocities[at + 1] = prev.VEnd;
                    velocities[at + 2] = prev.VAlpha;
                }
                else if (animate)
                {
                    var mid = (target[at] + target[at + 1]) * 0.5;
                    values[at] = mid;
                    values[at + 1] = mid;
                    values[at + 2] = 0;
                }
                else
                {
                    values[at] = target[at];
                    values[at + 1] = target[at + 1];
                    values[at + 2] = target[at + 2];
                }
            }

            for (var i = 0; i < ribbonCount; i++)
            {
                var at = newArcBase + i * ChordLayoutModel.RibbonSlots;
                var item = _ribbonItems[i];
                if (animate && previousRibbons.TryGetValue(item.Key, out var prev))
                {
                    var sameOrder = string.Equals(prev.Item.GroupAId, item.GroupAId, StringComparison.Ordinal);
                    if (sameOrder)
                    {
                        values[at] = prev.SA0;
                        values[at + 1] = prev.SA1;
                        values[at + 2] = prev.TA0;
                        values[at + 3] = prev.TA1;
                        velocities[at] = prev.VSA0;
                        velocities[at + 1] = prev.VSA1;
                        velocities[at + 2] = prev.VTA0;
                        velocities[at + 3] = prev.VTA1;
                    }
                    else
                    {
                        values[at] = prev.TA0;
                        values[at + 1] = prev.TA1;
                        values[at + 2] = prev.SA0;
                        values[at + 3] = prev.SA1;
                        velocities[at] = prev.VTA0;
                        velocities[at + 1] = prev.VTA1;
                        velocities[at + 2] = prev.VSA0;
                        velocities[at + 3] = prev.VSA1;
                    }
                    values[at + 4] = prev.Alpha;
                    velocities[at + 4] = prev.VAlpha;
                }
                else if (animate)
                {
                    var midA = (target[at] + target[at + 1]) * 0.5;
                    var midB = (target[at + 2] + target[at + 3]) * 0.5;
                    values[at] = midA;
                    values[at + 1] = midA;
                    values[at + 2] = midB;
                    values[at + 3] = midB;
                    values[at + 4] = 0;
                }
                else
                {
                    values[at] = target[at];
                    values[at + 1] = target[at + 1];
                    values[at + 2] = target[at + 2];
                    values[at + 3] = target[at + 3];
                    values[at + 4] = target[at + 4];
                }
            }
        });

        // Reconcile interactive targets across data changes.
        _hoverGroup = -1;
        _hoverRibbon = -1;
        _legendHoverGroup = -1;
        _legendFocusGroup = -1;
        _keyGroup = keyGroupId is not null && _model.GroupById.TryGetValue(keyGroupId, out var kg) ? kg : -1;
        _keyRibbon = _keyGroup >= 0 && keyRibbonKey is not null && _model.RibbonByKey.TryGetValue(keyRibbonKey, out var kr) &&
                     _model.Ribbons[kr].Connects(_keyGroup)
            ? kr
            : -1;

        _tipSignature = null;
        _legendPanel.Sync();
        UpdateLegendVisibility();
        RefreshLabelFits();

        if (_reveal.IsRevealed)
        {
            if (!_played && !_model.IsEmpty)
            {
                PlayReveal(ArcMotion.IsFull(this) && IsLoaded);
            }
            else if (animate)
            {
                _ringReveal.Jump(1);
                _ribbonReveal.Jump(1);
                _springs.AnimateTo(_target, s_morphSpring);
            }
            else
            {
                _ringReveal.Jump(1);
                _ribbonReveal.Jump(1);
                _springs.Jump(_target);
                PruneGhosts();
            }
        }

        SyncDim();
        SyncTooltip();
        UpdateAccessibility();
        InvalidateMeasure();
        InvalidateVisual();
        _overlay.InvalidateVisual();
    }

    private void OnRevealed(bool animate)
    {
        if (_model.IsEmpty)
        {
            _ringReveal.Jump(1);
            _ribbonReveal.Jump(1);
            InvalidateVisual();
            return;
        }
        PlayReveal(animate);
    }

    /// <summary>First-reveal choreography: draws the outer ring around the circle, then pours the ribbons in a beat later.</summary>
    private void PlayReveal(bool animate)
    {
        _played = true;
        _springs.Jump(_target);
        if (!animate)
        {
            _ringReveal.Jump(1);
            _ribbonReveal.Jump(1);
            InvalidateVisual();
            return;
        }
        _ringReveal.Jump(0);
        _ribbonReveal.Jump(0);
        _ = _ringReveal.AnimateTo(1, MotionSpec.Spring(s_ringRevealSpring));
        _ = _ribbonReveal.AnimateTo(1, MotionSpec.Spring(s_ribbonRevealSpring, s_ribbonRevealDelay));
        InvalidateVisual();
    }

    private void OnSpringsChanged()
    {
        InvalidateVisual();
    }

    private void OnSpringsSettled()
    {
        PruneGhosts();
        RefreshLabelFits();
        InvalidateVisual();
    }

    private void PruneGhosts()
    {
        var liveArcs = _model.Groups.Count;
        var liveRibbons = _model.Ribbons.Count;
        if (_arcItems.Count <= liveArcs && _ribbonItems.Count <= liveRibbons)
        {
            return;
        }

        for (var i = liveArcs; i < _arcItems.Count; i++)
        {
            _arcItems[i].LabelRun?.Dispose();
            _arcItems[i].LabelRun = null;
        }
        if (_arcItems.Count > liveArcs)
        {
            _arcItems.RemoveRange(liveArcs, _arcItems.Count - liveArcs);
        }
        if (_ribbonItems.Count > liveRibbons)
        {
            _ribbonItems.RemoveRange(liveRibbons, _ribbonItems.Count - liveRibbons);
        }

        var newArcBase = liveArcs * ChordLayoutModel.ArcSlots;
        var compact = new double[newArcBase + liveRibbons * ChordLayoutModel.RibbonSlots];
        for (var i = 0; i < liveArcs; i++)
        {
            var at = i * ChordLayoutModel.ArcSlots;
            var group = _model.Groups[i];
            compact[at] = group.StartAngle;
            compact[at + 1] = group.EndAngle;
            compact[at + 2] = group.SweepAngle > 1e-6 ? 1 : 0;
        }
        for (var i = 0; i < liveRibbons; i++)
        {
            var at = newArcBase + i * ChordLayoutModel.RibbonSlots;
            var ribbon = _model.Ribbons[i];
            compact[at] = ribbon.SourceStartAngle;
            compact[at + 1] = ribbon.SourceEndAngle;
            compact[at + 2] = ribbon.TargetStartAngle;
            compact[at + 3] = ribbon.TargetEndAngle;
            compact[at + 4] = 1;
        }
        _target = compact;
        _springs.Jump(compact);
    }

    private void UpdateLegendVisibility()
    {
        _legendScroll.IsVisible = IsLegendVisible && !_model.IsEmpty;
    }

    // ---- responsive layout ------------------------------------------------------------------------------------

    protected override Size MeasureOverride(Size availableSize)
    {
        var maxSize = Math.Max(MinRing, double.IsFinite(RingSize) ? RingSize : MinRing);
        var showLegend = IsLegendVisible && !_model.IsEmpty;
        _legendScroll.IsVisible = showLegend;
        _legendPanel.RowHeight = LegendRowHeight;

        var width = double.IsInfinity(availableSize.Width)
            ? maxSize + (showLegend ? LegendGap + LegendMaxWidth : 0)
            : availableSize.Width;

        if (!showLegend)
        {
            _wide = false;
            _legendColumns = 1;
            var heightLimit = double.IsInfinity(availableSize.Height) ? maxSize : availableSize.Height;
            _diameter = Math.Max(0, Math.Min(Math.Min(maxSize, width), heightLimit));
            _overlay.Measure(new Size(width, _diameter));
            return new Size(double.IsInfinity(availableSize.Width) ? _diameter : availableSize.Width, _diameter);
        }

        var gapAcross = LegendGap + LegendMinWidth;
        _wide = width >= Math.Min(maxSize, 240) + gapAcross;

        double totalHeight;
        if (_wide)
        {
            _legendColumns = 1;
            _legendPanel.Columns = 1;
            var heightLimit = double.IsInfinity(availableSize.Height) ? maxSize : availableSize.Height;
            _diameter = Math.Max(0, Math.Min(Math.Min(maxSize, width - gapAcross), heightLimit));
            var legendWidth = Math.Min(LegendMaxWidth, Math.Max(0, width - _diameter - LegendGap));
            _legendScroll.Measure(new Size(legendWidth, Math.Max(_diameter, LegendRowHeight)));
            totalHeight = Math.Max(_diameter, _legendScroll.DesiredSize.Height);
        }
        else
        {
            _legendColumns = width >= TwoColumnMinWidth ? 2 : 1;
            _legendPanel.Columns = _legendColumns;
            _legendScroll.Measure(new Size(width, double.PositiveInfinity));
            var legendNatural = _legendScroll.DesiredSize.Height;
            var room = double.IsInfinity(availableSize.Height)
                ? double.PositiveInfinity
                : Math.Max(Math.Min(MinRing, availableSize.Height), availableSize.Height - FigureGap - legendNatural);
            _diameter = Math.Max(0, Math.Min(Math.Min(maxSize, width), room));
            var legendMaxH = double.IsInfinity(availableSize.Height)
                ? double.PositiveInfinity
                : Math.Max(0, availableSize.Height - _diameter - FigureGap);
            _legendScroll.Measure(new Size(width, legendMaxH));
            totalHeight = _diameter + FigureGap + _legendScroll.DesiredSize.Height;
        }

        _overlay.Measure(new Size(width, totalHeight));
        return new Size(double.IsInfinity(availableSize.Width) ? width : availableSize.Width, totalHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var width = finalSize.Width;
        var showLegend = _legendScroll.IsVisible;
        var ringDiameter = _wide && showLegend
            ? Math.Max(0, Math.Min(_diameter, Math.Min(Math.Max(0, width - LegendGap - LegendMinWidth), finalSize.Height)))
            : Math.Max(0, Math.Min(_diameter, Math.Min(width, finalSize.Height)));
        double ringX;
        double ringY = 0;

        if (_wide && showLegend)
        {
            var legendWidth = Math.Min(LegendMaxWidth, Math.Max(LegendMinWidth, _legendScroll.DesiredSize.Width));
            legendWidth = Math.Min(legendWidth, Math.Max(0, width - ringDiameter - LegendGap));
            var groupWidth = ringDiameter + LegendGap + legendWidth;
            ringX = Math.Max(0, (width - groupWidth) * 0.5);
            var legendHeight = Math.Min(finalSize.Height, _legendScroll.DesiredSize.Height);
            var legendY = Math.Max(0, (ringDiameter - legendHeight) * 0.5);
            _legendScroll.Arrange(new Rect(ringX + ringDiameter + LegendGap, legendY, legendWidth, legendHeight));
        }
        else
        {
            ringX = Math.Max(0, (width - ringDiameter) * 0.5);
            if (showLegend)
            {
                var legendTop = ringDiameter + FigureGap;
                var legendHeight = Math.Max(0, Math.Min(_legendScroll.DesiredSize.Height, finalSize.Height - legendTop));
                _legendScroll.Arrange(new Rect(0, legendTop, width, legendHeight));
            }
        }

        var nextRing = new Rect(ringX, ringY, ringDiameter, ringDiameter);
        if (nextRing != _ringRect)
        {
            ComputeRingMetrics(nextRing);
            RefreshLabelFits();
            SyncTooltip();
        }

        _overlay.Arrange(new Rect(finalSize));
        return finalSize;
    }

    private void ComputeRingMetrics(Rect ringRect)
    {
        _ringRect = ringRect;
        _ringCenter = ringRect.Center;
        var half = Math.Min(ringRect.Width, ringRect.Height) * 0.5;
        if (half <= 0)
        {
            _outerRadius = 0;
            _innerRadius = 0;
            _ribbonRadius = 0;
            return;
        }
        var desiredMargin = Math.Ceiling(_palette.TypeXS * 1.4) + LabelGap + 4;
        var margin = Math.Min(desiredMargin, half * 0.28);
        _outerRadius = Math.Max(8, half - margin);
        var thickness = Math.Min(Math.Max(4, ArcThickness), _outerRadius * 0.35);
        _innerRadius = Math.Max(4, _outerRadius - thickness);
        var inset = Math.Min(Math.Max(0, RibbonInset), _innerRadius * 0.2);
        _ribbonRadius = Math.Max(2, _innerRadius - inset);
    }

    private void InvalidateGeometries()
    {
        foreach (var arc in _arcItems)
        {
            arc.GeometryKey = default;
        }
        foreach (var ribbon in _ribbonItems)
        {
            ribbon.GeometryKey = default;
        }
    }
}
