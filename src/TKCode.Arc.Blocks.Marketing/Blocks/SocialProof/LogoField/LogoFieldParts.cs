using System.Collections.Concurrent;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// Stationary grid container for <see cref="LogoFieldTile"/> cells. Keeps hit areas locked to grid coordinates
/// while inner tile layers animate via <see cref="Visual.RenderTransform"/>, preventing hover flicker.
/// </summary>
internal sealed class LogoFieldCanvas : Control
{
    public static readonly StyledProperty<int> ColumnsProperty =
        AvaloniaProperty.Register<LogoFieldCanvas, int>(nameof(Columns), 6);

    public static readonly StyledProperty<double> GapProperty =
        AvaloniaProperty.Register<LogoFieldCanvas, double>(nameof(Gap), 14.0);

    public static readonly StyledProperty<double> TileHeightProperty =
        AvaloniaProperty.Register<LogoFieldCanvas, double>(nameof(TileHeight), 96.0);

    public static readonly StyledProperty<double> TileMarkSizeProperty =
        AvaloniaProperty.Register<LogoFieldCanvas, double>(nameof(TileMarkSize), 28.0);

    private readonly List<LogoFieldTile> _tiles = new();

    static LogoFieldCanvas()
    {
        AffectsMeasure<LogoFieldCanvas>(ColumnsProperty, GapProperty, TileHeightProperty);
        ClipToBoundsProperty.OverrideDefaultValue<LogoFieldCanvas>(false);
    }

    public int Columns
    {
        get => GetValue(ColumnsProperty);
        set => SetValue(ColumnsProperty, value);
    }

    public double Gap
    {
        get => GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    public double TileHeight
    {
        get => GetValue(TileHeightProperty);
        set => SetValue(TileHeightProperty, value);
    }

    public double TileMarkSize
    {
        get => GetValue(TileMarkSizeProperty);
        set => SetValue(TileMarkSizeProperty, value);
    }

    public IReadOnlyList<LogoFieldTile> Tiles => _tiles;

    public event Action<Point, PointerType>? FieldPointerEntered;
    public event Action<Point, PointerType>? FieldPointerMoved;
    public event Action? FieldPointerExited;
    public event Action? SlotLayoutChanged;

    public void SetTiles(IEnumerable<LogoFieldTile> tiles)
    {
        for (var i = 0; i < _tiles.Count; i++)
        {
            VisualChildren.Remove(_tiles[i]);
            LogicalChildren.Remove(_tiles[i]);
        }
        _tiles.Clear();
        _tiles.AddRange(tiles);
        var markSize = TileMarkSize;
        for (var i = 0; i < _tiles.Count; i++)
        {
            _tiles[i].MarkSize = markSize;
            LogicalChildren.Add(_tiles[i]);
            VisualChildren.Add(_tiles[i]);
        }
        InvalidateMeasure();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TileMarkSizeProperty)
        {
            var markSize = TileMarkSize;
            for (var i = 0; i < _tiles.Count; i++)
            {
                _tiles[i].MarkSize = markSize;
            }
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var count = _tiles.Count;
        if (count == 0)
        {
            return default;
        }
        var cols = Math.Max(1, Columns);
        var rows = (count + cols - 1) / cols;
        var gap = Math.Max(0, Gap);
        var tileHeight = Math.Max(48, TileHeight);
        var width = double.IsInfinity(availableSize.Width) ? cols * 164 + gap * (cols - 1) : availableSize.Width;
        var cellWidth = Math.Max(0, (width - gap * (cols - 1)) / cols);
        var cellSize = new Size(cellWidth, tileHeight);
        for (var i = 0; i < count; i++)
        {
            _tiles[i].Measure(cellSize);
        }
        var totalHeight = rows * tileHeight + gap * Math.Max(0, rows - 1);
        return new Size(width, totalHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var count = _tiles.Count;
        if (count == 0)
        {
            return finalSize;
        }
        var cols = Math.Max(1, Columns);
        var gap = Math.Max(0, Gap);
        var tileHeight = Math.Max(48, TileHeight);
        var cellWidth = Math.Max(0, (finalSize.Width - gap * (cols - 1)) / cols);

        for (var i = 0; i < count; i++)
        {
            var row = i / cols;
            var col = i % cols;
            var rowCount = Math.Min(cols, count - row * cols);
            var rowWidth = rowCount * cellWidth + gap * Math.Max(0, rowCount - 1);
            var rowStartX = Math.Max(0, (finalSize.Width - rowWidth) * 0.5);
            var rect = new Rect(
                rowStartX + col * (cellWidth + gap),
                row * (tileHeight + gap),
                cellWidth,
                tileHeight);
            _tiles[i].Slot = rect;
            _tiles[i].Arrange(rect);
        }

        SlotLayoutChanged?.Invoke();
        return finalSize;
    }

    public override void Render(DrawingContext context)
    {
        // Fill full bounds transparently so pointer tracking spans gaps between logo cells seamlessly.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        FieldPointerEntered?.Invoke(e.GetPosition(this), e.Pointer.Type);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        FieldPointerMoved?.Invoke(e.GetPosition(this), e.Pointer.Type);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        FieldPointerExited?.Invoke();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        FieldPointerExited?.Invoke();
    }
}

/// <summary>
/// One interactive or decorative brand cell inside <see cref="LogoFieldCanvas"/>.
/// The outer tile stays locked to its grid slot while <c>PART_MotionLayer</c> translates and scales via a pre-allocated
/// <see cref="TransformGroup"/> so per-frame magnetic spring motion allocates nothing and never triggers layout.
/// </summary>
[TemplatePart(MotionLayerPart, typeof(Panel))]
[TemplatePart(SurfacePart, typeof(Border))]
[PseudoClasses(ActivePseudoClass, SelectedPseudoClass, InteractivePseudoClass, MonochromePseudoClass)]
internal sealed class LogoFieldTile : TemplatedControl
{
    public const string MotionLayerPart = "PART_MotionLayer";
    public const string SurfacePart = "PART_TileSurface";
    public const string ActivePseudoClass = ":active-logo";
    public const string SelectedPseudoClass = ":selected";
    public const string InteractivePseudoClass = ":interactive";
    public const string MonochromePseudoClass = ":monochrome";

    public static readonly StyledProperty<string?> BrandNameProperty =
        AvaloniaProperty.Register<LogoFieldTile, string?>(nameof(BrandName));

    public static readonly StyledProperty<string?> IconPathProperty =
        AvaloniaProperty.Register<LogoFieldTile, string?>(nameof(IconPath));

    public static readonly StyledProperty<string?> HintTextProperty =
        AvaloniaProperty.Register<LogoFieldTile, string?>(nameof(HintText));

    public static readonly StyledProperty<IBrush?> MarkBrushProperty =
        AvaloniaProperty.Register<LogoFieldTile, IBrush?>(nameof(MarkBrush));

    public static readonly StyledProperty<double> MarkSizeProperty =
        AvaloniaProperty.Register<LogoFieldTile, double>(nameof(MarkSize), 28.0);

    private static readonly Cursor s_handCursor = new(StandardCursorType.Hand);

    private readonly ScaleTransform _scaleTransform = new(1, 1);
    private readonly TranslateTransform _translateTransform = new(0, 0);
    private readonly TransformGroup _motionTransform;
    private Panel? _motionLayer;
    private Border? _surface;
    private LazyFocusRing? _focusRing;
    private bool _showBrandColors = true;
    private bool _isDark;
    private bool _isActive;
    private bool _isSelected;
    private bool _pointerPressed;
    private Point _pointerPressPoint;
    private Color _cachedBrandColor;
    private bool _cachedBrandDark;
    private bool _brandBrushesBuilt;
    private IImmutableSolidColorBrush? _markBrush;
    private IImmutableSolidColorBrush? _activeBgBrush;
    private IImmutableSolidColorBrush? _activeBorderBrush;
    private IImmutableSolidColorBrush? _selectedBgBrush;
    private IImmutableSolidColorBrush? _selectedBorderBrush;

    static LogoFieldTile()
    {
        ClipToBoundsProperty.OverrideDefaultValue<LogoFieldTile>(false);
        FocusAdornerProperty.OverrideDefaultValue<LogoFieldTile>(null);
    }

    public LogoFieldTile(LogoFieldItem item, int index)
    {
        Item = item;
        Index = index;
        _motionTransform = new TransformGroup
        {
            Children = { _scaleTransform, _translateTransform }
        };
        SyncFromItem(showBrandColors: true, isDark: false, isSelected: false);
    }

    public LogoFieldItem Item { get; }

    public int Index { get; }

    /// <summary>Stationary grid slot assigned by <see cref="LogoFieldCanvas"/>.</summary>
    public Rect Slot { get; set; }

    /// <summary>Current physics translation X in pixels (for tests).</summary>
    public double OffsetX => _translateTransform.X;

    /// <summary>Current physics translation Y in pixels (for tests).</summary>
    public double OffsetY => _translateTransform.Y;

    /// <summary>Current physics scale factor (for tests).</summary>
    public double Scale => _scaleTransform.ScaleX;

    /// <summary>True when this tile can receive keyboard focus and be navigated to.</summary>
    public bool IsFocusableTile => Item.IsEnabled && Item.IsVisible && Item.HasCaseStudy;

    public string? BrandName
    {
        get => GetValue(BrandNameProperty);
        set => SetValue(BrandNameProperty, value);
    }

    public string? IconPath
    {
        get => GetValue(IconPathProperty);
        set => SetValue(IconPathProperty, value);
    }

    public string? HintText
    {
        get => GetValue(HintTextProperty);
        set => SetValue(HintTextProperty, value);
    }

    public IBrush? MarkBrush
    {
        get => GetValue(MarkBrushProperty);
        set => SetValue(MarkBrushProperty, value);
    }

    public double MarkSize
    {
        get => GetValue(MarkSizeProperty);
        set => SetValue(MarkSizeProperty, value);
    }

    public event EventHandler? Activated;
    public event EventHandler<bool>? FocusStateChanged;

    /// <summary>Writes the magnetic spring displacement and scale directly to the pre-allocated transform (zero allocations).</summary>
    public void ApplyPhysicsTransform(double dx, double dy, double scale)
    {
        _translateTransform.X = dx;
        _translateTransform.Y = dy;
        _scaleTransform.ScaleX = scale;
        _scaleTransform.ScaleY = scale;
    }

    public void SetActiveState(bool active)
    {
        if (_isActive == active)
        {
            return;
        }
        _isActive = active;
        PseudoClasses.Set(ActivePseudoClass, active);
        UpdateSurfaceBrushes();
    }

    public void ApplyAppearance(bool showBrandColors, bool isDark, bool isSelected)
    {
        _showBrandColors = showBrandColors;
        _isDark = isDark;
        _isSelected = isSelected;
        PseudoClasses.Set(MonochromePseudoClass, !showBrandColors);
        PseudoClasses.Set(SelectedPseudoClass, isSelected);
        UpdateMarkAndSurfaceBrushes();
    }

    public void SyncFromItem(bool showBrandColors, bool isDark, bool isSelected)
    {
        _showBrandColors = showBrandColors;
        _isDark = isDark;
        _isSelected = isSelected;

        BrandName = Item.Name;
        IconPath = Item.IconPath;
        HintText = !string.IsNullOrWhiteSpace(Item.MetricValue) ? Item.MetricValue : (Item.HasCaseStudy ? "Case study" : null);

        IsEnabled = Item.IsEnabled;
        var interactive = IsFocusableTile;
        Focusable = interactive;
        Cursor = interactive ? s_handCursor : Cursor.Default;

        PseudoClasses.Set(InteractivePseudoClass, interactive);
        PseudoClasses.Set(MonochromePseudoClass, !showBrandColors);
        PseudoClasses.Set(SelectedPseudoClass, isSelected);

        AutomationProperties.SetName(this, interactive ? $"{Item.Name}: read case study" : Item.Name);
        if (!string.IsNullOrWhiteSpace(Item.MetricValue) && !string.IsNullOrWhiteSpace(Item.MetricLabel))
        {
            AutomationProperties.SetHelpText(this, $"{Item.MetricValue} {Item.MetricLabel}");
        }
        else
        {
            AutomationProperties.SetHelpText(this, string.Empty);
        }

        UpdateMarkAndSurfaceBrushes();
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _focusRing?.Attach(null, null);
        _motionLayer = e.NameScope.Find<Panel>(MotionLayerPart);
        _surface = e.NameScope.Find<Border>(SurfacePart);
        if (_motionLayer is { } host)
        {
            host.RenderTransformOrigin = RelativePoint.Center;
            host.RenderTransform = _motionTransform;
            _focusRing = new LazyFocusRing(
                this,
                ArcDesignTokens.Key(ArcDesignTokenKind.FocusEdgeThickness),
                ArcDesignTokens.Key(ArcDesignTokenKind.RadiusStep18));
            _focusRing.Attach(
                ring =>
                {
                    ring.Margin = new Thickness(-3);
                    host.Children.Add(ring);
                },
                ring => host.Children.Remove(ring));
        }
        UpdateMarkAndSurfaceBrushes();
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _focusRing?.Update();
        FocusStateChanged?.Invoke(this, true);
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _focusRing?.Update();
        FocusStateChanged?.Invoke(this, false);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && IsFocusableTile)
        {
            _pointerPressed = true;
            _pointerPressPoint = e.GetPosition(this);
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var wasPressed = _pointerPressed;
        _pointerPressed = false;
        if (e.InitialPressMouseButton != MouseButton.Left || !IsFocusableTile)
        {
            return;
        }
        var releasePoint = e.GetPosition(this);
        if (!new Rect(Bounds.Size).Contains(releasePoint))
        {
            return;
        }
        if (wasPressed)
        {
            var dx = releasePoint.X - _pointerPressPoint.X;
            var dy = releasePoint.Y - _pointerPressPoint.Y;
            if (dx * dx + dy * dy > 100.0)
            {
                // Ignore touch/pointer drags that swept across the magnetic field.
                return;
            }
        }
        Activated?.Invoke(this, EventArgs.Empty);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _pointerPressed = false;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.KeyModifiers == KeyModifiers.None && e.Key is Key.Enter or Key.Space && IsFocusableTile)
        {
            Activated?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
        }
    }

    private void EnsureBrandBrushes()
    {
        var brand = Item.BrandColor;
        if (_brandBrushesBuilt && _cachedBrandColor == brand && _cachedBrandDark == _isDark)
        {
            return;
        }
        _cachedBrandColor = brand;
        _cachedBrandDark = _isDark;
        _brandBrushesBuilt = true;
        _markBrush = new ImmutableSolidColorBrush(brand);
        _activeBgBrush = new ImmutableSolidColorBrush(ArcColor.WithOpacity(brand, _isDark ? 0.13 : 0.07));
        _activeBorderBrush = new ImmutableSolidColorBrush(ArcColor.WithOpacity(brand, _isDark ? 0.42 : 0.28));
        _selectedBgBrush = new ImmutableSolidColorBrush(ArcColor.WithOpacity(brand, _isDark ? 0.18 : 0.11));
        _selectedBorderBrush = new ImmutableSolidColorBrush(ArcColor.WithOpacity(brand, _isDark ? 0.56 : 0.42));
    }

    private void UpdateMarkAndSurfaceBrushes()
    {
        var hasBrandColor = _showBrandColors && Item.BrandColor.A > 0;
        if (hasBrandColor)
        {
            EnsureBrandBrushes();
            MarkBrush = _markBrush;
        }
        else
        {
            ClearValue(MarkBrushProperty);
        }
        UpdateSurfaceBrushes();
    }

    private void UpdateSurfaceBrushes()
    {
        if (_surface is null)
        {
            return;
        }
        var hasBrandColor = _showBrandColors && Item.BrandColor.A > 0;
        if (hasBrandColor && (_isActive || _isSelected))
        {
            EnsureBrandBrushes();
            _surface.Background = _isSelected ? _selectedBgBrush : _activeBgBrush;
            _surface.BorderBrush = _isSelected ? _selectedBorderBrush : _activeBorderBrush;
        }
        else
        {
            _surface.ClearValue(Border.BackgroundProperty);
            _surface.ClearValue(Border.BorderBrushProperty);
        }
    }
}

/// <summary>
/// Crisp cached SVG vector emblem renderer for <see cref="LogoField"/> tiles and case study cards.
/// Parses each SVG path once, scales it uniformly to fit <see cref="MarkSize"/>, and draws with zero per-frame allocations.
/// </summary>
internal sealed class LogoFieldMark : Control
{
    public static readonly StyledProperty<string?> PathDataProperty =
        AvaloniaProperty.Register<LogoFieldMark, string?>(nameof(PathData));

    public static readonly StyledProperty<IBrush?> FillProperty =
        AvaloniaProperty.Register<LogoFieldMark, IBrush?>(nameof(Fill));

    public static readonly StyledProperty<double> MarkSizeProperty =
        AvaloniaProperty.Register<LogoFieldMark, double>(nameof(MarkSize), 28.0);

    private static readonly ConcurrentDictionary<string, Geometry?> s_cache = new(StringComparer.Ordinal);
    private static readonly Geometry s_fallback = StreamGeometry.Parse("M12 2L21 7V17L12 22L3 17V7Z");

    private Geometry? _geometry;
    private Color _cachedFallbackColor;
    private IBrush? _cachedFallbackBrush;

    static LogoFieldMark()
    {
        AffectsMeasure<LogoFieldMark>(MarkSizeProperty);
        AffectsRender<LogoFieldMark>(PathDataProperty, FillProperty, MarkSizeProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<LogoFieldMark>(false);
    }

    public string? PathData
    {
        get => GetValue(PathDataProperty);
        set => SetValue(PathDataProperty, value);
    }

    public IBrush? Fill
    {
        get => GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public double MarkSize
    {
        get => GetValue(MarkSizeProperty);
        set => SetValue(MarkSizeProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PathDataProperty)
        {
            _geometry = ResolveGeometry(PathData);
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = Math.Max(0, MarkSize);
        return new Size(size, size);
    }

    public override void Render(DrawingContext context)
    {
        var geometry = _geometry ?? ResolveGeometry(PathData);
        if (geometry is null)
        {
            return;
        }
        var brush = Fill;
        if (brush is null)
        {
            var fallbackColor = ArcTokens.GetColor(this, ArcDesignTokenKind.Foreground);
            if (fallbackColor.A == 0)
            {
                return;
            }
            if (_cachedFallbackBrush is null || _cachedFallbackColor != fallbackColor)
            {
                _cachedFallbackColor = fallbackColor;
                _cachedFallbackBrush = new ImmutableSolidColorBrush(fallbackColor);
            }
            brush = _cachedFallbackBrush;
        }

        var bounds = geometry.Bounds;
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }
        var size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }
        var scale = Math.Min(size.Width / bounds.Width, size.Height / bounds.Height);
        var x = (size.Width - bounds.Width * scale) * 0.5 - bounds.X * scale;
        var y = (size.Height - bounds.Height * scale) * 0.5 - bounds.Y * scale;
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x, y)))
        {
            context.DrawGeometry(brush, null, geometry);
        }
    }

    private static Geometry? ResolveGeometry(string? pathData)
    {
        if (string.IsNullOrWhiteSpace(pathData))
        {
            return s_fallback;
        }
        return s_cache.GetOrAdd(pathData, static data =>
        {
            try
            {
                return StreamGeometry.Parse(data);
            }
            catch (FormatException)
            {
                return s_fallback;
            }
        });
    }
}
