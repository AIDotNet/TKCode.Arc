using System.Collections.Specialized;
using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Metadata;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;

[assembly: XmlnsDefinition("https://github.com/AIDotNet/TKCode.Arc", "TKCode.Arc")]
[assembly: XmlnsDefinition("https://github.com/AIDotNet/TKCode.Arc", "TKCode.Arc.DesignTokens")]
[assembly: XmlnsPrefix("https://github.com/AIDotNet/TKCode.Arc", "arc")]

namespace TKCode.Arc;

/// <summary>
/// Interactive mesh gradient editor and live background renderer. Color points blend smoothly on a live canvas
/// with film grain and a seamless 20-second Lissajous drift loop. In <see cref="GradientMeshMode.Editor"/> mode,
/// users drag points, double-click to add new points, scroll to adjust spread, recolor points or the base from a
/// floating frosted-glass inspector, randomize with animated morphing, and export matching CSS or a 2400px PNG.
/// In <see cref="GradientMeshMode.Background"/> mode, renders edge-to-edge without chrome, ignores pointer input,
/// hides from assistive technology, and smoothly blends live property updates.
/// </summary>
[TemplatePart(FramePart, typeof(Border))]
[TemplatePart(StagePart, typeof(GradientMeshStagePanel))]
[TemplatePart(CanvasPart, typeof(GradientMeshCanvas))]
[TemplatePart(HandlesPart, typeof(GradientMeshHandlesLayer))]
[TemplatePart(HintPart, typeof(Control))]
[TemplatePart(FloatingInspectorHostPart, typeof(Panel))]
[TemplatePart(DockedInspectorHostPart, typeof(Panel))]
[TemplatePart(LiveRegionPart, typeof(GradientMeshLiveRegion))]
[PseudoClasses(EditorPseudoClass, BackgroundPseudoClass, CompactPseudoClass, DraggingPseudoClass,
    HasEditedPseudoClass, HintHiddenPseudoClass, ReducedMotionPseudoClass)]
public partial class GradientMesh : TemplatedControl
{
    /// <summary>Name of the outer rounded border frame template part.</summary>
    public const string FramePart = "PART_Frame";

    /// <summary>Name of the responsive aspect-ratio stage panel template part.</summary>
    public const string StagePart = "PART_Stage";

    /// <summary>Name of the live gradient pixel canvas template part.</summary>
    public const string CanvasPart = "PART_Canvas";

    /// <summary>Name of the draggable point handles overlay template part.</summary>
    public const string HandlesPart = "PART_Handles";

    /// <summary>Name of the canvas onboarding hint pill template part.</summary>
    public const string HintPart = "PART_Hint";

    /// <summary>Name of the floating glass inspector container template part.</summary>
    public const string FloatingInspectorHostPart = "PART_FloatingInspectorHost";

    /// <summary>Name of the narrow-width docked inspector container template part.</summary>
    public const string DockedInspectorHostPart = "PART_DockedInspectorHost";

    /// <summary>Name of the polite screen-reader live region template part.</summary>
    public const string LiveRegionPart = "PART_LiveRegion";

    /// <summary>Pseudo-class active while <see cref="Mode"/> is <see cref="GradientMeshMode.Editor"/>.</summary>
    public const string EditorPseudoClass = ":editor";

    /// <summary>Pseudo-class active while <see cref="Mode"/> is <see cref="GradientMeshMode.Background"/>.</summary>
    public const string BackgroundPseudoClass = ":background";

    /// <summary>Pseudo-class active when the container is narrower than the compact breakpoint (640px).</summary>
    public const string CompactPseudoClass = ":compact";

    /// <summary>Pseudo-class active while a point handle is being dragged.</summary>
    public const string DraggingPseudoClass = ":dragging";

    /// <summary>Pseudo-class active after the user performs the first edit.</summary>
    public const string HasEditedPseudoClass = ":has-edited";

    /// <summary>Pseudo-class active when the canvas hint pill is hidden.</summary>
    public const string HintHiddenPseudoClass = ":hint-hidden";

    /// <summary>Pseudo-class active when motion is reduced or off.</summary>
    public const string ReducedMotionPseudoClass = ":reduced-motion";

    #region Styled Properties & Events

    /// <summary>Display mode: <see cref="GradientMeshMode.Editor"/> (default) or <see cref="GradientMeshMode.Background"/>.</summary>
    public static readonly StyledProperty<GradientMeshMode> ModeProperty =
        AvaloniaProperty.Register<GradientMesh, GradientMeshMode>(nameof(Mode), GradientMeshMode.Editor);

    /// <summary>
    /// Ordered color points painted from bottom to top. Defaults to five curated points (Ink, Iris, Vermillion,
    /// Apricot, Rose). Each point carries a color, normalized <c>X</c>/<c>Y</c> coordinates (0..1), and <c>Spread</c> (0.15..1.2).
    /// </summary>
    public static readonly StyledProperty<IReadOnlyList<GradientMeshPoint>?> PointsProperty =
        AvaloniaProperty.Register<GradientMesh, IReadOnlyList<GradientMeshPoint>?>(
            nameof(Points),
            defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Base background color painted behind all gradient points (default <c>#F8EFE4</c>).</summary>
    public static readonly StyledProperty<Color> BaseColorProperty =
        AvaloniaProperty.Register<GradientMesh, Color>(
            nameof(BaseColor),
            GradientMeshDefaults.DefaultBaseColor,
            defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Named swatches displayed in the floating glass inspector (defaults to nine swatches from Vermillion to Cream).</summary>
    public static readonly StyledProperty<IReadOnlyList<GradientMeshSwatch>?> PaletteProperty =
        AvaloniaProperty.Register<GradientMesh, IReadOnlyList<GradientMeshSwatch>?>(
            nameof(Palette),
            GradientMeshDefaults.DefaultPalette);

    /// <summary>Film grain intensity from 0 (none) to 1 (strongest; default 0.3).</summary>
    public static readonly StyledProperty<double> GrainProperty =
        AvaloniaProperty.Register<GradientMesh, double>(
            nameof(Grain),
            GradientMeshDefaults.DefaultGrain,
            defaultBindingMode: BindingMode.TwoWay,
            coerce: static (_, v) => double.IsFinite(v) ? Math.Clamp(v, 0.0, 1.0) : GradientMeshDefaults.DefaultGrain);

    /// <summary>Whether the seamless 20-second Lissajous drift loop is enabled (default true).</summary>
    public static readonly StyledProperty<bool> IsAnimatedProperty =
        AvaloniaProperty.Register<GradientMesh, bool>(
            nameof(IsAnimated),
            true,
            defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Multiplier for the drift loop speed (one loop takes 20 seconds at 1; 0 holds still; default 1).</summary>
    public static readonly StyledProperty<double> SpeedProperty =
        AvaloniaProperty.Register<GradientMesh, double>(
            nameof(Speed),
            GradientMeshDefaults.DefaultSpeed,
            coerce: static (_, v) => double.IsFinite(v) ? Math.Max(0.0, v) : GradientMeshDefaults.DefaultSpeed);

    /// <summary>Holds the drift loop on its current frame while keeping editing active (default false).</summary>
    public static readonly StyledProperty<bool> IsPausedProperty =
        AvaloniaProperty.Register<GradientMesh, bool>(
            nameof(IsPaused),
            false,
            defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Maximum number of points allowed in the mesh, clamped between 2 and 8 (default 8).</summary>
    public static readonly StyledProperty<int> MaxPointsProperty =
        AvaloniaProperty.Register<GradientMesh, int>(
            nameof(MaxPoints),
            GradientMeshDefaults.DefaultMaxPoints,
            coerce: static (_, v) => Math.Clamp(v, GradientMeshDefaults.MinPoints, GradientMeshDefaults.DefaultMaxPoints));

    /// <summary>Brush used for the selection ring on active point handles and palette swatches (defaults to the theme accent).</summary>
    public static readonly StyledProperty<IBrush?> AccentBrushProperty =
        AvaloniaProperty.Register<GradientMesh, IBrush?>(nameof(AccentBrush));

    /// <summary>Help text displayed over the canvas until the first edit; set to an empty string to hide it.</summary>
    public static readonly StyledProperty<string> HintProperty =
        AvaloniaProperty.Register<GradientMesh, string>(nameof(Hint), GradientMeshDefaults.DefaultHint);

    /// <summary>Accessible name of the mesh gradient editor group (default <c>"Gradient mesh"</c>).</summary>
    public static readonly StyledProperty<string> LabelProperty =
        AvaloniaProperty.Register<GradientMesh, string>(nameof(Label), GradientMeshDefaults.DefaultLabel);

    /// <summary>
    /// Index of the currently selected point (<c>0..Points.Count-1</c>), or <c>-1</c> when the base color is selected.
    /// </summary>
    public static readonly StyledProperty<int> SelectedPointIndexProperty =
        AvaloniaProperty.Register<GradientMesh, int>(
            nameof(SelectedPointIndex),
            0,
            defaultBindingMode: BindingMode.TwoWay,
            coerce: CoerceSelectedPointIndex);

    /// <summary>Raised after every saved design change (point drop, keyboard edit, color change, add/remove, grain, drift, or randomize).</summary>
    public static readonly RoutedEvent<GradientMeshChangedEventArgs> ChangedEvent =
        RoutedEvent.Register<GradientMesh, GradientMeshChangedEventArgs>(nameof(Changed), RoutingStrategies.Bubble);

    /// <summary>Raised after Copy CSS or Save PNG produces its export payload.</summary>
    public static readonly RoutedEvent<GradientMeshExportedEventArgs> ExportedEvent =
        RoutedEvent.Register<GradientMesh, GradientMeshExportedEventArgs>(nameof(Exported), RoutingStrategies.Bubble);

    /// <summary>Default curated 9-swatch palette from Vermillion to Cream.</summary>
    public static IReadOnlyList<GradientMeshSwatch> DefaultPalette => GradientMeshDefaults.DefaultPalette;

    /// <summary>Creates a fresh copy of the five default mesh points (Ink, Iris, Vermillion, Apricot, Rose).</summary>
    public static IReadOnlyList<GradientMeshPoint> CreateDefaultPoints() => GradientMeshDefaults.CreateDefaultPoints();

    /// <inheritdoc cref="ModeProperty"/>
    public GradientMeshMode Mode { get => GetValue(ModeProperty); set => SetValue(ModeProperty, value); }

    /// <inheritdoc cref="PointsProperty"/>
    public IReadOnlyList<GradientMeshPoint>? Points { get => GetValue(PointsProperty); set => SetValue(PointsProperty, value); }

    /// <inheritdoc cref="BaseColorProperty"/>
    public Color BaseColor { get => GetValue(BaseColorProperty); set => SetValue(BaseColorProperty, value); }

    /// <inheritdoc cref="PaletteProperty"/>
    public IReadOnlyList<GradientMeshSwatch>? Palette { get => GetValue(PaletteProperty); set => SetValue(PaletteProperty, value); }

    /// <inheritdoc cref="GrainProperty"/>
    public double Grain { get => GetValue(GrainProperty); set => SetValue(GrainProperty, value); }

    /// <inheritdoc cref="IsAnimatedProperty"/>
    public bool IsAnimated { get => GetValue(IsAnimatedProperty); set => SetValue(IsAnimatedProperty, value); }

    /// <inheritdoc cref="SpeedProperty"/>
    public double Speed { get => GetValue(SpeedProperty); set => SetValue(SpeedProperty, value); }

    /// <inheritdoc cref="IsPausedProperty"/>
    public bool IsPaused { get => GetValue(IsPausedProperty); set => SetValue(IsPausedProperty, value); }

    /// <inheritdoc cref="MaxPointsProperty"/>
    public int MaxPoints { get => GetValue(MaxPointsProperty); set => SetValue(MaxPointsProperty, value); }

    /// <inheritdoc cref="AccentBrushProperty"/>
    public IBrush? AccentBrush { get => GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }

    /// <inheritdoc cref="HintProperty"/>
    public string Hint { get => GetValue(HintProperty); set => SetValue(HintProperty, value); }

    /// <inheritdoc cref="LabelProperty"/>
    public string Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    /// <inheritdoc cref="SelectedPointIndexProperty"/>
    public int SelectedPointIndex { get => GetValue(SelectedPointIndexProperty); set => SetValue(SelectedPointIndexProperty, value); }

    /// <inheritdoc cref="ChangedEvent"/>
    public event EventHandler<GradientMeshChangedEventArgs>? Changed
    {
        add => AddHandler(ChangedEvent, value);
        remove => RemoveHandler(ChangedEvent, value);
    }

    /// <inheritdoc cref="ExportedEvent"/>
    public event EventHandler<GradientMeshExportedEventArgs>? Exported
    {
        add => AddHandler(ExportedEvent, value);
        remove => RemoveHandler(ExportedEvent, value);
    }

    #endregion

    private readonly List<GradientMeshPoint> _workingPoints = new(8);
    private INotifyCollectionChanged? _observedPoints;
    private bool _syncingPointsProperty;
    private bool _hasEdited;
    private bool _isCompact;
    private int _hoveredPointIndex = -1;
    private int _lastSchemeIndex = -1;

    private GradientMeshStagePanel? _stage;
    private GradientMeshCanvas? _canvas;
    private GradientMeshHandlesLayer? _handlesLayer;
    private Panel? _floatingHost;
    private Panel? _dockedHost;
    private GradientMeshLiveRegion? _liveRegion;
    private GradientMeshInspector? _inspector;

    /// <summary>Initializes a new <see cref="GradientMesh"/> with the default curated palette and points.</summary>
    public GradientMesh()
    {
        LoadWorkingPoints(GradientMeshDefaults.CreateDefaultPoints(), MaxPoints);
        _syncingPointsProperty = true;
        try
        {
            SetCurrentValue(PointsProperty, SnapshotPoints());
        }
        finally
        {
            _syncingPointsProperty = false;
        }
        UpdateModePseudoClasses();
        UpdateHintPseudoClass();
        AutomationProperties.SetName(this, Label);
    }

    internal GradientMeshCanvas? Canvas => _canvas;
    internal GradientMeshHandlesLayer? HandlesLayer => _handlesLayer;
    internal GradientMeshInspector? Inspector => _inspector;
    internal GradientMeshLiveRegion? LiveRegion => _liveRegion;
    internal bool HasEdited => _hasEdited;
    internal bool IsCompact => _isCompact;
    internal int WorkingPointCount => _workingPoints.Count;
    internal GradientMeshPoint GetWorkingPoint(int index) => _workingPoints[index];
    internal IReadOnlyList<GradientMeshSwatch> EffectivePalette =>
        Palette is { Count: > 0 } custom ? custom : GradientMeshDefaults.DefaultPalette;

    #region Public API Methods

    /// <summary>Returns an immutable snapshot of the current mesh design.</summary>
    public GradientMeshValue GetSnapshot()
    {
        var palette = EffectivePalette;
        var list = new List<GradientMeshPoint>(_workingPoints.Count);
        for (var i = 0; i < _workingPoints.Count; i++)
        {
            var pt = _workingPoints[i].Clone();
            if (string.IsNullOrWhiteSpace(pt.Name))
            {
                pt.Name = GradientMeshDefaults.ResolveName(pt.Color, palette);
            }
            list.Add(pt);
        }
        return new GradientMeshValue(BaseColor, Grain, IsAnimated, list);
    }

    /// <summary>
    /// Builds a fresh harmonious design (color scheme, point count, layout, base color, and grain) and glides it
    /// smoothly into place (or jumps immediately when reduced motion is active).
    /// </summary>
    public void Randomize()
    {
        var (nextBase, nextPoints, nextGrain, schemeIndex) =
            GradientMeshDefaults.GenerateRandomDesign(MaxPoints, _lastSchemeIndex, EffectivePalette);
        _lastSchemeIndex = schemeIndex;

        _workingPoints.Clear();
        _workingPoints.AddRange(nextPoints);

        _syncingPointsProperty = true;
        try
        {
            SetCurrentValue(BaseColorProperty, nextBase);
            SetCurrentValue(GrainProperty, nextGrain);
            SetCurrentValue(PointsProperty, SnapshotPoints());
            if (SelectedPointIndex >= _workingPoints.Count)
            {
                SetCurrentValue(SelectedPointIndexProperty, _workingPoints.Count - 1);
            }
        }
        finally
        {
            _syncingPointsProperty = false;
        }

        MarkEdited();
        SyncCanvasTargets(instant: false, morphBySlot: true);
        UpdateHandlesAndAccessibility();
        SyncInspector();
        RaiseChanged();
        Announce(string.Create(CultureInfo.InvariantCulture, $"Randomized mesh with {_workingPoints.Count} points."));
    }

    /// <summary>
    /// Adds a new color point at normalized coordinates (<paramref name="x"/>, <paramref name="y"/>) if the mesh has
    /// fewer than <see cref="MaxPoints"/> points; returns the added point, or null when already at capacity.
    /// </summary>
    /// <param name="x">Horizontal fraction of the canvas (0 to 1).</param>
    /// <param name="y">Vertical fraction of the canvas (0 to 1).</param>
    /// <param name="color">Optional point color; chooses an underused palette swatch when null.</param>
    /// <param name="spread">Normalized radial reach (0.15 to 1.2; default 0.58).</param>
    /// <param name="name">Optional accessible color name; resolved from the palette when omitted.</param>
    public GradientMeshPoint? AddPoint(double x, double y, Color? color = null, double spread = 0.58, string? name = null)
    {
        if (_workingPoints.Count >= MaxPoints)
        {
            Announce(string.Create(CultureInfo.InvariantCulture, $"Maximum of {MaxPoints} points reached."));
            return null;
        }

        var palette = EffectivePalette;
        var resolvedColor = color ?? PickNextSwatchColor(palette);
        var resolvedName = string.IsNullOrWhiteSpace(name)
            ? GradientMeshDefaults.ResolveName(resolvedColor, palette)
            : name;

        var point = new GradientMeshPoint(
            resolvedColor,
            GradientMeshPoint.ClampCoordinate(x),
            GradientMeshPoint.ClampCoordinate(y),
            GradientMeshPoint.ClampSpread(spread),
            resolvedName);

        _workingPoints.Add(point);
        var newIndex = _workingPoints.Count - 1;
        SetCurrentValue(SelectedPointIndexProperty, newIndex);
        MarkEdited();
        CommitWorkingPoints();
        SyncCanvasTargets(instant: false);
        UpdateHandlesAndAccessibility();
        SyncInspector();
        RaiseChanged();

        var xPct = (int)Math.Round(point.X * 100.0);
        var yPct = (int)Math.Round(point.Y * 100.0);
        Announce(string.Create(CultureInfo.InvariantCulture, $"Added point {newIndex + 1}, {resolvedName}, at {xPct}%, {yPct}%."));
        return point.Clone();
    }

    /// <summary>
    /// Removes the point at <paramref name="index"/> when more than two points exist; returns false if out of range
    /// or already at the minimum of two points.
    /// </summary>
    /// <param name="index">Zero-based index of the point to remove.</param>
    public bool RemovePoint(int index)
    {
        if (_workingPoints.Count <= GradientMeshDefaults.MinPoints || (uint)index >= (uint)_workingPoints.Count)
        {
            return false;
        }

        _workingPoints.RemoveAt(index);
        if (_hoveredPointIndex == index)
        {
            _hoveredPointIndex = -1;
        }
        else if (_hoveredPointIndex > index)
        {
            _hoveredPointIndex--;
        }

        var nextSelection = SelectedPointIndex;
        if (nextSelection == index)
        {
            nextSelection = Math.Min(index, _workingPoints.Count - 1);
        }
        else if (nextSelection > index)
        {
            nextSelection--;
        }
        SetCurrentValue(SelectedPointIndexProperty, nextSelection);

        MarkEdited();
        CommitWorkingPoints();
        SyncCanvasTargets(instant: false);
        UpdateHandlesAndAccessibility();
        SyncInspector();
        RaiseChanged();
        Announce(string.Create(CultureInfo.InvariantCulture, $"Removed point {index + 1}. {_workingPoints.Count} points remaining."));
        return true;
    }

    /// <summary>
    /// Removes the point with the matching <see cref="GradientMeshPoint.Id"/> when more than two points exist;
    /// returns false when not found or already at the minimum of two points.
    /// </summary>
    /// <param name="id">Identifier of the point to remove.</param>
    public bool RemovePoint(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }
        for (var i = 0; i < _workingPoints.Count; i++)
        {
            if (string.Equals(_workingPoints[i].Id, id, StringComparison.Ordinal))
            {
                return RemovePoint(i);
            }
        }
        return false;
    }

    #endregion

    #region Template, Layout & Lifecycle

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        DetachTemplateParts();
        base.OnApplyTemplate(e);

        _stage = e.NameScope.Find<GradientMeshStagePanel>(StagePart);
        _canvas = e.NameScope.Find<GradientMeshCanvas>(CanvasPart);
        _handlesLayer = e.NameScope.Find<GradientMeshHandlesLayer>(HandlesPart);
        _floatingHost = e.NameScope.Find<Panel>(FloatingInspectorHostPart);
        _dockedHost = e.NameScope.Find<Panel>(DockedInspectorHostPart);
        _liveRegion = e.NameScope.Find<GradientMeshLiveRegion>(LiveRegionPart);

        if (_canvas is not null)
        {
            _canvas.AttachOwner(this);
            _canvas.PointerPressed += OnCanvasPointerPressed;
            _canvas.SetMotionState(IsAnimated, IsPaused, Speed);
            _canvas.SetSelection(SelectedPointIndex, _hoveredPointIndex);
        }
        _handlesLayer?.AttachOwner(this);

        SyncStageMode();
        UpdateCompactLayout(Bounds.Width);
        EnsureInspectorMounted();
        SyncReachAndThemeBrushes();
        SyncCanvasTargets(instant: true);
        UpdateHandlesAndAccessibility();
        SyncInspector();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        WatchPointsCollection(Points);
        ActualThemeVariantChanged += OnThemeOrResourcesChanged;
        ResourcesChanged += OnResourcesChanged;
        SyncReachAndThemeBrushes();
        OnMotionLevelChanged();
        UpdateHandlesAndAccessibility();
        SyncInspector();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        WatchPointsCollection(null);
        ActualThemeVariantChanged -= OnThemeOrResourcesChanged;
        ResourcesChanged -= OnResourcesChanged;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateCompactLayout(e.NewSize.Width);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        var p = change.Property;

        if (p == ModeProperty)
        {
            UpdateModePseudoClasses();
            UpdateHintPseudoClass();
            SyncStageMode();
            EnsureInspectorMounted();
            UpdateHandlesAndAccessibility();
            _canvas?.SetSelection(SelectedPointIndex, _hoveredPointIndex);
            _canvas?.InvalidateVisual();
        }
        else if (p == PointsProperty && !_syncingPointsProperty)
        {
            WatchPointsCollection(Points);
            var incoming = Points;
            LoadWorkingPoints(incoming is { Count: > 0 } ? incoming : GradientMeshDefaults.CreateDefaultPoints(), MaxPoints);
            CoerceValue(SelectedPointIndexProperty);
            SyncCanvasTargets(instant: false, morphBySlot: Mode == GradientMeshMode.Background);
            UpdateHandlesAndAccessibility();
            SyncInspector();
        }
        else if (p == BaseColorProperty && !_syncingPointsProperty)
        {
            SyncCanvasTargets(instant: false);
            UpdateCanvasAccessibleDescription();
            SyncInspector();
        }
        else if (p == PaletteProperty)
        {
            UpdateHandlesAndAccessibility();
            SyncInspector();
        }
        else if (p == GrainProperty && !_syncingPointsProperty)
        {
            SyncCanvasTargets(instant: false);
            UpdateCanvasAccessibleDescription();
            SyncInspector();
        }
        else if (p == IsAnimatedProperty || p == IsPausedProperty || p == SpeedProperty)
        {
            _canvas?.SetMotionState(IsAnimated, IsPaused, Speed);
            SyncInspector();
        }
        else if (p == MaxPointsProperty)
        {
            if (_workingPoints.Count > MaxPoints)
            {
                _workingPoints.RemoveRange(MaxPoints, _workingPoints.Count - MaxPoints);
                CoerceValue(SelectedPointIndexProperty);
                CommitWorkingPoints();
                SyncCanvasTargets(instant: false);
                UpdateHandlesAndAccessibility();
                SyncInspector();
            }
        }
        else if (p == AccentBrushProperty)
        {
            UpdateHandlesAndAccessibility();
            SyncInspector();
        }
        else if (p == HintProperty)
        {
            UpdateHintPseudoClass();
        }
        else if (p == LabelProperty)
        {
            AutomationProperties.SetName(this, string.IsNullOrWhiteSpace(Label) ? GradientMeshDefaults.DefaultLabel : Label);
        }
        else if (p == SelectedPointIndexProperty)
        {
            _canvas?.SetSelection(SelectedPointIndex, _hoveredPointIndex);
            UpdateHandlesAndAccessibility();
            SyncInspector();
        }
        else if (p == ArcMotion.LevelProperty)
        {
            OnMotionLevelChanged();
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new GradientMeshAutomationPeer(this);

    #endregion

    #region Internal Coordination Helpers

    internal void OnMotionLevelChanged()
    {
        var reduced = !ArcMotion.IsFull(this);
        PseudoClasses.Set(ReducedMotionPseudoClass, reduced);
        _canvas?.SetMotionState(IsAnimated, IsPaused, Speed);
        SyncInspector();
    }

    internal void ApplyColorToTarget(Color color, string? swatchName)
    {
        var palette = EffectivePalette;
        var resolvedName = string.IsNullOrWhiteSpace(swatchName)
            ? GradientMeshDefaults.ResolveName(color, palette)
            : swatchName;

        if (SelectedPointIndex >= 0 && SelectedPointIndex < _workingPoints.Count)
        {
            var pt = _workingPoints[SelectedPointIndex];
            if (GradientMeshDefaults.SameRgb(pt.Color, color))
            {
                return;
            }
            pt.Color = color;
            pt.Name = resolvedName;
            MarkEdited();
            CommitWorkingPoints();
            SyncCanvasTargets(instant: false);
            UpdateHandlesAndAccessibility();
            SyncInspector();
            RaiseChanged();
            Announce(string.Create(CultureInfo.InvariantCulture, $"Point {SelectedPointIndex + 1} color set to {resolvedName}."));
        }
        else
        {
            if (GradientMeshDefaults.SameRgb(BaseColor, color))
            {
                return;
            }
            _syncingPointsProperty = true;
            try
            {
                SetCurrentValue(BaseColorProperty, color);
            }
            finally
            {
                _syncingPointsProperty = false;
            }
            MarkEdited();
            SyncCanvasTargets(instant: false);
            UpdateCanvasAccessibleDescription();
            SyncInspector();
            RaiseChanged();
            Announce($"Base color set to {resolvedName}.");
        }
    }

    internal void ApplyGrainFromInspector(double grain)
    {
        var clamped = Math.Clamp(grain, 0.0, 1.0);
        if (Math.Abs(clamped - Grain) < 1e-4)
        {
            return;
        }
        _syncingPointsProperty = true;
        try
        {
            SetCurrentValue(GrainProperty, clamped);
        }
        finally
        {
            _syncingPointsProperty = false;
        }
        MarkEdited();
        SyncCanvasTargets(instant: false);
        UpdateCanvasAccessibleDescription();
        SyncInspector();
        RaiseChanged();
        Announce(string.Create(CultureInfo.InvariantCulture, $"Grain {(int)Math.Round(clamped * 100.0)}%."));
    }

    internal void ApplyAnimatedFromInspector(bool animated)
    {
        if (!ArcMotion.IsFull(this) || animated == IsAnimated)
        {
            return;
        }
        SetCurrentValue(IsAnimatedProperty, animated);
        MarkEdited();
        RaiseChanged();
        Announce(animated ? "Drift animation enabled." : "Drift animation paused.");
    }

    internal Color ResolveAccentColor()
    {
        if (AccentBrush is ISolidColorBrush solid)
        {
            return solid.Color;
        }
        var token = ArcTokens.GetColor(this, ArcDesignTokenKind.Accent);
        return token.A > 0 ? token : Color.Parse("#5B6CFF");
    }

    internal double ReadTokenDouble(GradientMeshTokenKind kind, double fallback)
        => this.TryFindResource(GradientMeshTokens.Key(kind), ActualThemeVariant, out var value) && value is double d && double.IsFinite(d)
            ? d
            : fallback;

    internal Color ReadTokenColor(GradientMeshTokenKind kind, Color fallback)
    {
        if (this.TryFindResource(GradientMeshTokens.Key(kind), ActualThemeVariant, out var value))
        {
            if (value is ISolidColorBrush solid)
            {
                return solid.Color;
            }
            if (value is Color c)
            {
                return c;
            }
        }
        return fallback;
    }

    internal IBrush? ReadTokenBrush(GradientMeshTokenKind kind)
    {
        if (this.TryFindResource(GradientMeshTokens.Key(kind), ActualThemeVariant, out var value))
        {
            if (value is IBrush brush)
            {
                return brush;
            }
            if (value is Color c)
            {
                return new SolidColorBrush(c);
            }
        }
        return null;
    }

    internal void Announce(string message) => _liveRegion?.Announce(message);

    private void MarkEdited()
    {
        if (_hasEdited)
        {
            return;
        }
        _hasEdited = true;
        PseudoClasses.Set(HasEditedPseudoClass, true);
        UpdateHintPseudoClass();
    }

    private void CommitWorkingPoints()
    {
        _syncingPointsProperty = true;
        try
        {
            SetCurrentValue(PointsProperty, SnapshotPoints());
        }
        finally
        {
            _syncingPointsProperty = false;
        }
    }

    private void RaiseChanged()
    {
        RaiseEvent(new GradientMeshChangedEventArgs(ChangedEvent, GetSnapshot()));
    }

    private void SyncCanvasTargets(bool instant, bool morphBySlot = false)
    {
        _canvas?.SyncTargets(BaseColor, Grain, _workingPoints, instant, morphBySlot);
    }

    private void SyncInspector()
    {
        if (Mode == GradientMeshMode.Editor)
        {
            _inspector?.RefreshFromOwner();
        }
    }

    private void UpdateHandlesAndAccessibility()
    {
        UpdateCanvasAccessibleDescription();
        if (_handlesLayer is null)
        {
            return;
        }
        if (Mode != GradientMeshMode.Editor)
        {
            _handlesLayer.SyncCount(0);
            return;
        }

        _handlesLayer.SyncCount(_workingPoints.Count);
        var palette = EffectivePalette;
        var hitSize = ReadTokenDouble(GradientMeshTokenKind.HandleHitSize, 44);
        var dotDiameter = ReadTokenDouble(GradientMeshTokenKind.HandleDiameter, 22);
        var selectedDiameter = ReadTokenDouble(GradientMeshTokenKind.HandleSelectedDiameter, 26);
        var ringColor = ReadTokenColor(GradientMeshTokenKind.HandleRingColor, Color.FromArgb(245, 255, 255, 255));
        var shadowColor = ReadTokenColor(GradientMeshTokenKind.HandleShadowColor, Color.FromArgb(84, 0, 0, 0));
        var accentColor = ResolveAccentColor();
        var focusRingColor = ArcTokens.GetColor(this, ArcDesignTokenKind.FocusRing);

        for (var i = 0; i < _workingPoints.Count; i++)
        {
            var pt = _workingPoints[i];
            var name = string.IsNullOrWhiteSpace(pt.Name)
                ? GradientMeshDefaults.ResolveName(pt.Color, palette)
                : pt.Name!;
            _handlesLayer.UpdateHandleState(
                i,
                pt,
                name,
                isSelected: i == SelectedPointIndex,
                hitSize,
                dotDiameter,
                selectedDiameter,
                ringColor,
                shadowColor,
                accentColor,
                focusRingColor);
        }

        if (_canvas is not null && _canvas.Bounds.Width > 0 && _canvas.Bounds.Height > 0)
        {
            RefreshHandlePositions(_canvas.Bounds.Size);
        }
    }

    private void UpdateCanvasAccessibleDescription()
    {
        if (_canvas is null)
        {
            return;
        }
        if (Mode != GradientMeshMode.Editor)
        {
            AutomationProperties.SetName(_canvas, string.Empty);
            return;
        }

        var palette = EffectivePalette;
        var sb = new StringBuilder(128);
        sb.Append("Mesh gradient with ");
        sb.Append(_workingPoints.Count.ToString(CultureInfo.InvariantCulture));
        sb.Append(_workingPoints.Count == 1 ? " point: " : " points: ");
        for (var i = 0; i < _workingPoints.Count; i++)
        {
            if (i > 0)
            {
                sb.Append(", ");
            }
            var pt = _workingPoints[i];
            sb.Append(string.IsNullOrWhiteSpace(pt.Name) ? GradientMeshDefaults.ResolveName(pt.Color, palette) : pt.Name);
        }
        sb.Append("; base ");
        sb.Append(GradientMeshDefaults.ResolveName(BaseColor, palette));
        sb.Append("; grain ");
        sb.Append(((int)Math.Round(Math.Clamp(Grain, 0.0, 1.0) * 100.0)).ToString(CultureInfo.InvariantCulture));
        sb.Append('%');
        AutomationProperties.SetName(_canvas, sb.ToString());
    }

    private void UpdateModePseudoClasses()
    {
        var isBackground = Mode == GradientMeshMode.Background;
        PseudoClasses.Set(EditorPseudoClass, !isBackground);
        PseudoClasses.Set(BackgroundPseudoClass, isBackground);
    }

    private void UpdateHintPseudoClass()
    {
        var hidden = Mode == GradientMeshMode.Background || _hasEdited || string.IsNullOrWhiteSpace(Hint);
        PseudoClasses.Set(HintHiddenPseudoClass, hidden);
    }

    private void SyncStageMode()
    {
        if (_stage is not null)
        {
            _stage.IsBackgroundMode = Mode == GradientMeshMode.Background;
            _stage.CompactBreakpoint = ReadTokenDouble(GradientMeshTokenKind.CompactBreakpoint, 640);
            _stage.MinCanvasHeight = ReadTokenDouble(GradientMeshTokenKind.CanvasMinHeight, 280);
        }
        if (_canvas is not null)
        {
            _canvas.IsHitTestVisible = Mode == GradientMeshMode.Editor;
        }
    }

    private void UpdateCompactLayout(double width)
    {
        var breakpoint = ReadTokenDouble(GradientMeshTokenKind.CompactBreakpoint, 640);
        var compact = width > 0 && width < breakpoint;
        if (_isCompact != compact)
        {
            _isCompact = compact;
            PseudoClasses.Set(CompactPseudoClass, compact);
            EnsureInspectorMounted();
        }
    }

    private void EnsureInspectorMounted()
    {
        if (_floatingHost is null || _dockedHost is null)
        {
            return;
        }

        if (Mode == GradientMeshMode.Background)
        {
            if (_inspector is not null)
            {
                _floatingHost.Children.Remove(_inspector);
                _dockedHost.Children.Remove(_inspector);
                _inspector.AttachOwner(null);
            }
            _floatingHost.IsVisible = false;
            _dockedHost.IsVisible = false;
            return;
        }

        if (_inspector is null)
        {
            _inspector = new GradientMeshInspector();
        }
        _inspector.AttachOwner(this);
        _inspector.SetCompact(_isCompact);

        var targetHost = _isCompact ? _dockedHost : _floatingHost;
        var otherHost = _isCompact ? _floatingHost : _dockedHost;
        if (otherHost.Children.Contains(_inspector))
        {
            otherHost.Children.Remove(_inspector);
        }
        if (!targetHost.Children.Contains(_inspector))
        {
            targetHost.Children.Add(_inspector);
        }
        _dockedHost.IsVisible = _isCompact;
        _floatingHost.IsVisible = !_isCompact;
    }

    private void SyncReachAndThemeBrushes()
    {
        _canvas?.SetReachBrushes(
            ReadTokenBrush(GradientMeshTokenKind.ReachRingColor),
            ReadTokenBrush(GradientMeshTokenKind.ReachRingOuterColor));
        SyncStageMode();
    }

    private void DetachTemplateParts()
    {
        if (_canvas is not null)
        {
            _canvas.PointerPressed -= OnCanvasPointerPressed;
            _canvas.AttachOwner(null);
        }
        _handlesLayer?.AttachOwner(null);
        if (_inspector is not null)
        {
            _floatingHost?.Children.Remove(_inspector);
            _dockedHost?.Children.Remove(_inspector);
            _inspector.AttachOwner(null);
        }
    }

    private void LoadWorkingPoints(IReadOnlyList<GradientMeshPoint> source, int maxPoints)
    {
        _workingPoints.Clear();
        var limit = Math.Min(source.Count, Math.Clamp(maxPoints, GradientMeshDefaults.MinPoints, GradientMeshDefaults.DefaultMaxPoints));
        var palette = EffectivePalette;
        for (var i = 0; i < limit; i++)
        {
            var pt = source[i].Clone();
            if (string.IsNullOrWhiteSpace(pt.Name))
            {
                pt.Name = GradientMeshDefaults.ResolveName(pt.Color, palette);
            }
            _workingPoints.Add(pt);
        }
    }

    private IReadOnlyList<GradientMeshPoint> SnapshotPoints()
    {
        var list = new List<GradientMeshPoint>(_workingPoints.Count);
        for (var i = 0; i < _workingPoints.Count; i++)
        {
            list.Add(_workingPoints[i].Clone());
        }
        return list;
    }

    private Color PickNextSwatchColor(IReadOnlyList<GradientMeshSwatch> palette)
    {
        // Prefer a swatch not already present in the current mesh, avoiding the base color when possible.
        for (var i = 0; i < palette.Count; i++)
        {
            var candidate = palette[i].Color;
            if (GradientMeshDefaults.SameRgb(candidate, BaseColor))
            {
                continue;
            }
            var used = false;
            for (var j = 0; j < _workingPoints.Count; j++)
            {
                if (GradientMeshDefaults.SameRgb(_workingPoints[j].Color, candidate))
                {
                    used = true;
                    break;
                }
            }
            if (!used)
            {
                return candidate;
            }
        }
        return palette[_workingPoints.Count % palette.Count].Color;
    }

    private void WatchPointsCollection(IReadOnlyList<GradientMeshPoint>? list)
    {
        var notify = list as INotifyCollectionChanged;
        if (ReferenceEquals(_observedPoints, notify))
        {
            return;
        }
        if (_observedPoints is not null)
        {
            _observedPoints.CollectionChanged -= OnObservedPointsChanged;
        }
        _observedPoints = notify;
        if (_observedPoints is not null && VisualRoot is not null)
        {
            _observedPoints.CollectionChanged += OnObservedPointsChanged;
        }
    }

    private void OnObservedPointsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_syncingPointsProperty || Points is not { Count: > 0 } current)
        {
            return;
        }
        LoadWorkingPoints(current, MaxPoints);
        CoerceValue(SelectedPointIndexProperty);
        SyncCanvasTargets(instant: false, morphBySlot: Mode == GradientMeshMode.Background);
        UpdateHandlesAndAccessibility();
        SyncInspector();
    }

    private void OnThemeOrResourcesChanged(object? sender, EventArgs e)
    {
        SyncReachAndThemeBrushes();
        UpdateHandlesAndAccessibility();
        SyncInspector();
    }

    private void OnResourcesChanged(object? sender, ResourcesChangedEventArgs e)
    {
        SyncReachAndThemeBrushes();
        UpdateHandlesAndAccessibility();
        SyncInspector();
    }

    private static int CoerceSelectedPointIndex(AvaloniaObject target, int value)
    {
        var mesh = (GradientMesh)target;
        if (value < 0 || mesh._workingPoints.Count == 0)
        {
            return -1;
        }
        return Math.Min(value, mesh._workingPoints.Count - 1);
    }

    #endregion

    private sealed class GradientMeshAutomationPeer : ControlAutomationPeer
    {
        private readonly GradientMesh _mesh;

        public GradientMeshAutomationPeer(GradientMesh owner) : base(owner)
        {
            _mesh = owner;
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

        protected override bool IsControlElementCore() => _mesh.Mode == GradientMeshMode.Editor;

        protected override bool IsContentElementCore() => _mesh.Mode == GradientMeshMode.Editor;
    }
}
