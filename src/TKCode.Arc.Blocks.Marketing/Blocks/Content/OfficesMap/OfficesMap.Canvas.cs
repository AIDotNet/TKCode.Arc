using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Avalonia.Platform;
using Avalonia.Styling;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

/// <summary>Projected display record for one visible office on <see cref="OfficesMapCanvas"/>.</summary>
internal readonly record struct OfficePlotEntry(
    OfficeLocation Office,
    OfficeClockSnapshot Clock,
    Point Normalized,
    Point Screen,
    bool IsSelected,
    bool IsHovered);

/// <summary>
/// Custom-rendered dotted world map shaded by real astronomical daylight, with curved arcs between offices, animated
/// traveling pulses, pulsing concentric beacons on open offices, and cached <see cref="TextLayout"/> city labels.
/// </summary>
/// <remarks>
/// Code-driven motion via <see cref="LiveLoop"/>: concentric beacons, flowing arc pulses, and arrival pings are
/// continuous canvas-drawn scene state that no ControlTheme transition can express. Zero per-frame allocations occur
/// during <see cref="Render"/> or loop stepping.
/// </remarks>
internal sealed class OfficesMapCanvas : Control
{
    private const int ArcSegments = 16;
    private const int MaxAmbientArcs = 3;
    private const int MaxPings = 8;
    private const int RingAlphaSteps = 16;
    private const int TerminatorSamples = 96;
    private const double FrameSeconds = 1d / 24;
    private static readonly RenderOptions s_lowQuality = new() { BitmapInterpolationMode = BitmapInterpolationMode.LowQuality };

    private struct AmbientArcState
    {
        public int FromIndex;
        public int ToIndex;
        public double Age;
        public double Duration;
        public bool Pinged;
        public bool Active;
    }

    private struct PingRingState
    {
        public int OfficeIndex;
        public double Age;
        public double Duration;
        public bool Active;
    }

    private sealed class CachedLabel : IDisposable
    {
        public string City = string.Empty;
        public string Time = string.Empty;
        public bool IsSelected;
        public bool IsOpen;
        public bool IsEnabled;
        public bool ShowTime;
        public TextLayout? CityLayout;
        public TextLayout? TimeLayout;

        public void Dispose()
        {
            CityLayout?.Dispose();
            CityLayout = null;
            TimeLayout?.Dispose();
            TimeLayout = null;
        }
    }

    private readonly LiveLoop _loop;
    private readonly List<OfficePlotEntry> _entries = new();
    private readonly List<CachedLabel> _labels = new();
    private readonly AmbientArcState[] _ambientArcs = new AmbientArcState[MaxAmbientArcs];
    private readonly PingRingState[] _pings = new PingRingState[MaxPings];
    private readonly Point[] _arcScratch = new Point[ArcSegments + 1];

    // Pre-projected dot buffers (resized only when dot density changes; zero per-frame allocations).
    private float[] _dotX = [];
    private float[] _dotY = [];
    private byte[] _dotBucket = [];
    private int _dotCount;
    private double _dotRadius = 1.65;
    private Rect _mapBounds;

    // Pre-baked static dotted world map bitmap (rebuilt only on size, theme, or solar shading change).
    private Size _layoutSize;
    private bool _layoutCompact;
    private bool _dotsLayoutValid;
    private bool _solarShadingValid;
    private bool _dotsBitmapDirty = true;
    private WriteableBitmap? _dotsBitmap;
    private int[] _dotsPixels = [];
    private PixelSize _dotsBitmapSize;
    private double _dotsBitmapScale;
    private StreamGeometry? _terminatorGeometry;

    // Scene state supplied by OfficesMap.
    private SolarState _solarState;
    private bool _showDaylight = true;
    private bool _showArcs = true;
    private bool _showLocalTime = true;
    private bool _isCompact;
    private int _selectedIndex = -1;
    private int _hoveredIndex = -1;
    private double _pulseTime;
    private double _sinceDraw;
    private double _spawnCooldown;
    private int _ambientSeed;

    // Theme-derived brushes, pens, and typefaces (rebuilt only when theme/accent changes).
    private bool _colorsValid;
    private bool _isDark;
    private Color _foreground;
    private Color _textSecondary;
    private Color _textMuted;
    private Color _background;
    private Color _mapSurface;
    private Color _accent;
    private Color _success;
    private Color _border;
    private Typeface _cityTypeface = new(FontFamily.Default, FontStyle.Normal, FontWeight.Medium);
    private Typeface _timeTypeface = new(FontFamily.Default, FontStyle.Normal, FontWeight.Normal);

    private readonly Color[] _daylightColors = new Color[OfficesMapWorldData.DaylightBuckets];
    private Color _uniformDotColor = Colors.Gray;
    private readonly IPen[] _openRingPens = new IPen[RingAlphaSteps];
    private readonly IPen[] _accentPingPens = new IPen[RingAlphaSteps];
    private IImmutableSolidColorBrush _knockoutBrush = new ImmutableSolidColorBrush(Colors.White);
    private IImmutableSolidColorBrush _labelBackdropBrush = new ImmutableSolidColorBrush(Colors.Transparent);
    private IImmutableSolidColorBrush _accentBrush = new ImmutableSolidColorBrush(Colors.Black);
    private IImmutableSolidColorBrush _accentSoftBrush = new ImmutableSolidColorBrush(Colors.Black);
    private IImmutableSolidColorBrush _accentGlowBrush = new ImmutableSolidColorBrush(Colors.Black);
    private IImmutableSolidColorBrush _successBrush = new ImmutableSolidColorBrush(Colors.Green);
    private IImmutableSolidColorBrush _successSoftBrush = new ImmutableSolidColorBrush(Colors.Green);
    private IImmutableSolidColorBrush _closedBrush = new ImmutableSolidColorBrush(Colors.Gray);
    private IImmutableSolidColorBrush _disabledBrush = new ImmutableSolidColorBrush(Colors.Gray);
    private IImmutableSolidColorBrush _hqCoreBrush = new ImmutableSolidColorBrush(Colors.White);
    private IImmutableSolidColorBrush _cityActiveBrush = new ImmutableSolidColorBrush(Colors.Black);
    private IImmutableSolidColorBrush _cityMutedBrush = new ImmutableSolidColorBrush(Colors.Gray);
    private IImmutableSolidColorBrush _timeBrush = new ImmutableSolidColorBrush(Colors.Gray);
    private IPen _terminatorPen = new ImmutablePen(Brushes.Gray, 1);
    private IPen _arcBasePen = new ImmutablePen(Brushes.Gray, 1);
    private IPen _arcActiveTrackPen = new ImmutablePen(Brushes.Gray, 1.2);
    private IPen _arcTailPen = new ImmutablePen(Brushes.Gray, 1.6);
    private IPen _arcMidPen = new ImmutablePen(Brushes.Gray, 2.0);
    private IPen _arcHeadPen = new ImmutablePen(Brushes.Gray, 2.2);
    private IPen _selectionRingPen = new ImmutablePen(Brushes.Gray, 1.4);
    private IPen _hoverRingPen = new ImmutablePen(Brushes.Gray, 1.2);
    private IPen _labelBorderPen = new ImmutablePen(Brushes.Transparent, 1);

    public OfficesMapCanvas()
    {
        ClipToBounds = true;
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        _loop = new LiveLoop(this, Step)
        {
            TracksViewport = true,
            MinimumLevel = ArcMotionLevel.Full
        };
        _loop.RunningChanged += OnLoopRunningChanged;
        _solarState = OfficesMapWorldData.ComputeSolarState(DateTimeOffset.UtcNow);
    }

    /// <summary>Raised when the user clicks empty space on the map canvas (not an office marker).</summary>
    public event EventHandler? BackgroundClicked;

    /// <summary>Current fitted bounding rectangle of the dotted world map inside the canvas.</summary>
    public Rect MapBounds => _mapBounds;

    /// <summary>Whether the continuous beacon/arc animation loop is currently delivering frames.</summary>
    public bool IsLoopRunning => _loop.IsRunning;

    /// <summary>Number of land dots currently prepared for rendering (for tests).</summary>
    public int DotCount => _dotCount;

    /// <summary>Current plotted offices with projected screen coordinates.</summary>
    public IReadOnlyList<OfficePlotEntry> Entries => _entries;

    /// <summary>Updates all scene inputs from <see cref="OfficesMap"/>.</summary>
    public void UpdateScene(
        IReadOnlyList<OfficeLocation> offices,
        IReadOnlyList<OfficeClockSnapshot> clocks,
        in SolarState solarState,
        int selectedIndex,
        int hoveredIndex,
        bool showDaylight,
        bool showArcs,
        bool showLocalTime,
        bool isCompact)
    {
        var solarChanged =
            Math.Abs(_solarState.DeclinationDeg - solarState.DeclinationDeg) > 0.005 ||
            Math.Abs(_solarState.SubsolarLongitudeDeg - solarState.SubsolarLongitudeDeg) > 0.05 ||
            _showDaylight != showDaylight;

        _solarState = solarState;
        _selectedIndex = selectedIndex;
        _hoveredIndex = hoveredIndex;
        _showDaylight = showDaylight;
        _showArcs = showArcs;
        _showLocalTime = showLocalTime;
        _isCompact = isCompact;

        if (_layoutCompact != isCompact)
        {
            _dotsLayoutValid = false;
        }
        if (solarChanged)
        {
            _solarShadingValid = false;
        }

        _entries.Clear();
        var count = Math.Min(offices.Count, clocks.Count);
        for (var i = 0; i < count; i++)
        {
            var office = offices[i];
            var (u, v) = OfficesMapWorldData.Project(office.Latitude, office.Longitude);
            var normalized = new Point(u, v);
            var screen = ToScreen(normalized, _mapBounds);
            _entries.Add(new OfficePlotEntry(
                office,
                clocks[i],
                normalized,
                screen,
                IsSelected: i == selectedIndex,
                IsHovered: i == hoveredIndex));
        }

        SyncLabelCacheCapacity(_entries.Count);
        RefreshLoopState();
        InvalidateVisual();
    }

    /// <summary>Updates just the hovered office index without rebuilding the full scene.</summary>
    public void SetHoveredIndex(int hoveredIndex)
    {
        if (_hoveredIndex == hoveredIndex)
        {
            return;
        }
        _hoveredIndex = hoveredIndex;
        for (var i = 0; i < _entries.Count; i++)
        {
            var entry = _entries[i];
            var hovered = i == hoveredIndex;
            if (entry.IsHovered != hovered)
            {
                _entries[i] = entry with { IsHovered = hovered };
            }
        }
        InvalidateVisual();
    }

    /// <summary>Ensures projected screen coordinates are up to date for <paramref name="size"/>.</summary>
    public void EnsureProjectedLayout(Size size)
    {
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        var boundsChanged = !_dotsLayoutValid ||
            Math.Abs(_layoutSize.Width - size.Width) > 0.5 ||
            Math.Abs(_layoutSize.Height - size.Height) > 0.5 ||
            _layoutCompact != _isCompact;

        if (!boundsChanged)
        {
            return;
        }

        _layoutSize = size;
        _layoutCompact = _isCompact;
        _dotsLayoutValid = true;
        _solarShadingValid = false;

        var padX = _isCompact ? 10.0 : 20.0;
        var padY = _isCompact ? 10.0 : 18.0;
        var innerW = Math.Max(1, size.Width - padX * 2);
        var innerH = Math.Max(1, size.Height - padY * 2);
        var naturalRatio = OfficesMapWorldData.NaturalAspectRatio;

        double mapW;
        double mapH;
        if (innerW / innerH > naturalRatio)
        {
            mapH = innerH;
            mapW = mapH * naturalRatio;
        }
        else
        {
            mapW = innerW;
            mapH = mapW / naturalRatio;
        }

        _mapBounds = new Rect(
            (size.Width - mapW) * 0.5,
            (size.Height - mapH) * 0.5,
            mapW,
            mapH);

        var dots = _isCompact ? OfficesMapWorldData.CompactDots : OfficesMapWorldData.DesktopDots;
        _dotCount = dots.Length;
        _dotRadius = _isCompact
            ? Math.Clamp(mapW / 430.0, 1.0, 1.55)
            : Math.Clamp(mapW / 540.0, 1.25, 2.15);

        if (_dotX.Length < _dotCount)
        {
            _dotX = new float[_dotCount];
            _dotY = new float[_dotCount];
            _dotBucket = new byte[_dotCount];
        }

        for (var i = 0; i < _dotCount; i++)
        {
            _dotX[i] = (float)(_mapBounds.X + dots[i].U * _mapBounds.Width);
            _dotY[i] = (float)(_mapBounds.Y + dots[i].V * _mapBounds.Height);
        }
        _dotsBitmapDirty = true;

        for (var i = 0; i < _entries.Count; i++)
        {
            var entry = _entries[i];
            _entries[i] = entry with { Screen = ToScreen(entry.Normalized, _mapBounds) };
        }
    }

    /// <summary>Returns the projected screen point for office <paramref name="index"/>.</summary>
    public Point GetScreenPoint(int index)
    {
        if ((uint)index >= (uint)_entries.Count)
        {
            return default;
        }
        return _entries[index].Screen;
    }

    /// <summary>Hit-tests plotted offices within <paramref name="hitRadius"/> pixels; returns −1 when none hit.</summary>
    public int HitTestOffice(Point point, double hitRadius = 22)
    {
        var best = -1;
        var bestDistSq = hitRadius * hitRadius;
        for (var i = 0; i < _entries.Count; i++)
        {
            if (!_entries[i].Office.IsEnabled)
            {
                continue;
            }
            var p = _entries[i].Screen;
            var dx = point.X - p.X;
            var dy = point.Y - p.Y;
            var dSq = dx * dx + dy * dy;
            if (dSq <= bestDistSq)
            {
                bestDistSq = dSq;
                best = i;
            }
        }
        return best;
    }

    /// <summary>Forces a fresh reading of theme tokens on the next render.</summary>
    public void InvalidatePalette()
    {
        _colorsValid = false;
        _dotsBitmapDirty = true;
        DisposeLabels();
        InvalidateVisual();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ResourcesChanged += OnResourcesChanged;
        _colorsValid = false;
        _dotsBitmapDirty = true;
        RefreshLoopState();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ResourcesChanged -= OnResourcesChanged;
        _loop.Stop();
        _dotsBitmap?.Dispose();
        _dotsBitmap = null;
        _dotsPixels = [];
        _dotsBitmapDirty = true;
        DisposeLabels();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ThemeVariantScope.ActualThemeVariantProperty)
        {
            InvalidatePalette();
        }
        else if (change.Property == BoundsProperty)
        {
            _dotsLayoutValid = false;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!e.Handled && e.InitialPressMouseButton == MouseButton.Left)
        {
            var pt = e.GetPosition(this);
            if (HitTestOffice(pt) < 0)
            {
                BackgroundClicked?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
            }
        }
    }

    private void OnResourcesChanged(object? sender, ResourcesChangedEventArgs e) => InvalidatePalette();

    private void RefreshLoopState()
    {
        var hasOpen = false;
        for (var i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].Office.IsEnabled && _entries[i].Clock.IsOpen)
            {
                hasOpen = true;
                break;
            }
        }
        var needsLoop = _entries.Count > 0 && (hasOpen || (_showArcs && _entries.Count >= 2));
        if (needsLoop)
        {
            _loop.Start();
        }
        else
        {
            _loop.Stop();
        }
    }

    private void OnLoopRunningChanged(bool running)
    {
        if (!running)
        {
            for (var i = 0; i < _ambientArcs.Length; i++)
            {
                _ambientArcs[i].Active = false;
            }
            for (var i = 0; i < _pings.Length; i++)
            {
                _pings[i].Active = false;
            }
            _pulseTime = 0;
            _sinceDraw = 0;
            InvalidateVisual();
        }
    }

    private bool Step(double dt)
    {
        _sinceDraw += dt;
        if (_sinceDraw < FrameSeconds)
        {
            return true;
        }
        var step = Math.Min(0.1, _sinceDraw);
        _sinceDraw = 0;

        _pulseTime += step;
        if (_pulseTime > 10000.0)
        {
            _pulseTime -= 10000.0;
        }

        if (_showArcs && _entries.Count >= 2)
        {
            AdvanceAmbientArcs(step);
        }
        AdvancePings(step);
        InvalidateVisual();
        return true;
    }

    private void AdvanceAmbientArcs(double dt)
    {
        var activeCount = 0;
        for (var i = 0; i < _ambientArcs.Length; i++)
        {
            ref var arc = ref _ambientArcs[i];
            if (!arc.Active)
            {
                continue;
            }
            arc.Age += dt;
            var progress = arc.Age / arc.Duration;
            if (!arc.Pinged && progress >= 0.56)
            {
                arc.Pinged = true;
                SpawnPing(arc.ToIndex);
            }
            if (progress >= 1.0)
            {
                arc.Active = false;
            }
            else
            {
                activeCount++;
            }
        }

        _spawnCooldown -= dt;
        if (_spawnCooldown <= 0 && activeCount < MaxAmbientArcs)
        {
            TrySpawnAmbientArc();
            _spawnCooldown = 1.15;
        }
    }

    private void TrySpawnAmbientArc()
    {
        var n = _entries.Count;
        if (n < 2)
        {
            return;
        }

        var slot = -1;
        for (var i = 0; i < _ambientArcs.Length; i++)
        {
            if (!_ambientArcs[i].Active)
            {
                slot = i;
                break;
            }
        }
        if (slot < 0)
        {
            return;
        }

        // Prefer open offices; fall back to any pair of visible offices.
        var seed = ++_ambientSeed;
        var from = PickOfficeIndex(seed, preferOpen: true, exclude: -1);
        var to = PickOfficeIndex(seed * 3 + 1, preferOpen: true, exclude: from);
        if (from < 0 || to < 0 || from == to)
        {
            from = seed % n;
            to = (from + 1 + (seed % (n - 1))) % n;
        }

        _ambientArcs[slot] = new AmbientArcState
        {
            FromIndex = from,
            ToIndex = to,
            Age = 0,
            Duration = 2.6 + (seed % 3) * 0.35,
            Pinged = false,
            Active = true
        };
    }

    private int PickOfficeIndex(int seed, bool preferOpen, int exclude)
    {
        var count = 0;
        for (var i = 0; i < _entries.Count; i++)
        {
            if (i == exclude || !_entries[i].Office.IsEnabled)
            {
                continue;
            }
            if (!preferOpen || _entries[i].Clock.IsOpen)
            {
                count++;
            }
        }
        if (count == 0)
        {
            return -1;
        }
        var pick = Math.Abs(seed) % count;
        for (var i = 0; i < _entries.Count; i++)
        {
            if (i == exclude || !_entries[i].Office.IsEnabled)
            {
                continue;
            }
            if (!preferOpen || _entries[i].Clock.IsOpen)
            {
                if (pick == 0)
                {
                    return i;
                }
                pick--;
            }
        }
        return -1;
    }

    private void SpawnPing(int officeIndex)
    {
        if ((uint)officeIndex >= (uint)_entries.Count)
        {
            return;
        }
        for (var i = 0; i < _pings.Length; i++)
        {
            if (!_pings[i].Active)
            {
                _pings[i] = new PingRingState
                {
                    OfficeIndex = officeIndex,
                    Age = 0,
                    Duration = 1.15,
                    Active = true
                };
                return;
            }
        }
    }

    private void AdvancePings(double dt)
    {
        for (var i = 0; i < _pings.Length; i++)
        {
            ref var ping = ref _pings[i];
            if (!ping.Active)
            {
                continue;
            }
            ping.Age += dt;
            if (ping.Age >= ping.Duration)
            {
                ping.Active = false;
            }
        }
    }

    private void EnsureSolarShading()
    {
        if (_solarShadingValid || _dotCount == 0)
        {
            return;
        }
        _solarShadingValid = true;
        _dotsBitmapDirty = true;

        var dots = _isCompact ? OfficesMapWorldData.CompactDots : OfficesMapWorldData.DesktopDots;
        var sx = (float)_solarState.Sx;
        var sy = (float)_solarState.Sy;
        var sz = (float)_solarState.Sz;

        if (_showDaylight)
        {
            for (var i = 0; i < _dotCount; i++)
            {
                var sinAlt = dots[i].Nx * sx + dots[i].Ny * sy + dots[i].Nz * sz;
                _dotBucket[i] = (byte)OfficesMapWorldData.DaylightBucket(sinAlt);
            }
        }

        if (_showDaylight && _mapBounds.Width > 0 && _mapBounds.Height > 0)
        {
            Span<(double U, double V)> curve = stackalloc (double U, double V)[TerminatorSamples];
            var n = OfficesMapWorldData.SampleTerminatorCurve(in _solarState, curve);
            var geom = new StreamGeometry();
            using (var ctx = geom.Open())
            {
                var p0 = ToScreen(new Point(curve[0].U, curve[0].V), _mapBounds);
                ctx.BeginFigure(p0, isFilled: false);
                for (var i = 1; i < n; i++)
                {
                    ctx.LineTo(ToScreen(new Point(curve[i].U, curve[i].V), _mapBounds));
                }
                ctx.EndFigure(isClosed: false);
            }
            _terminatorGeometry = geom;
        }
        else
        {
            _terminatorGeometry = null;
        }
    }

    private void EnsureColors()
    {
        if (_colorsValid)
        {
            return;
        }
        _colorsValid = true;
        _isDark = ActualThemeVariant == ThemeVariant.Dark;

        _foreground = ArcTokens.GetColor(this, ArcDesignTokenKind.Foreground);
        _textSecondary = ArcTokens.GetColor(this, ArcDesignTokenKind.TextSecondary);
        _textMuted = ArcTokens.GetColor(this, ArcDesignTokenKind.TextMuted);
        _background = ArcTokens.GetColor(this, ArcDesignTokenKind.Background);
        _accent = ArcTokens.GetColor(this, ArcDesignTokenKind.Accent);
        _success = ArcTokens.GetColor(this, ArcDesignTokenKind.Success);
        _border = ArcTokens.GetColor(this, ArcDesignTokenKind.Border);

        var surface = ArcTokens.GetColor(this, ArcDesignTokenKind.Surface);
        var surfaceMuted = ArcTokens.GetColor(this, ArcDesignTokenKind.SurfaceMuted);
        _mapSurface = ArcColor.LerpOklab(surface, surfaceMuted, _isDark ? 0.48 : 0.38);

        var nightDot = ArcColor.WithOpacity(ArcColor.LerpOklab(_foreground, _textMuted, 0.35), _isDark ? 0.14 : 0.12);
        var dayDot = ArcColor.WithOpacity(_foreground, _isDark ? 0.48 : 0.38);
        for (var b = 0; b < OfficesMapWorldData.DaylightBuckets; b++)
        {
            var t = b / (double)(OfficesMapWorldData.DaylightBuckets - 1);
            _daylightColors[b] = ArcColor.Lerp(nightDot, dayDot, t);
        }

        _uniformDotColor = ArcColor.WithOpacity(_foreground, _isDark ? 0.34 : 0.28);
        _dotsBitmapDirty = true;
        _knockoutBrush = new ImmutableSolidColorBrush(_mapSurface);
        _labelBackdropBrush = new ImmutableSolidColorBrush(ArcColor.WithOpacity(_mapSurface, _isDark ? 0.86 : 0.88));
        _labelBorderPen = new ImmutablePen(new ImmutableSolidColorBrush(ArcColor.WithOpacity(_border, 0.7)), 1);

        _accentBrush = new ImmutableSolidColorBrush(_accent);
        _accentSoftBrush = new ImmutableSolidColorBrush(ArcColor.WithOpacity(_accent, _isDark ? 0.24 : 0.16));
        _accentGlowBrush = new ImmutableSolidColorBrush(ArcColor.WithOpacity(_accent, _isDark ? 0.34 : 0.24));
        _successBrush = new ImmutableSolidColorBrush(_success);
        _successSoftBrush = new ImmutableSolidColorBrush(ArcColor.WithOpacity(_success, _isDark ? 0.22 : 0.16));
        _closedBrush = new ImmutableSolidColorBrush(_textMuted);
        _disabledBrush = new ImmutableSolidColorBrush(ArcColor.WithOpacity(_textMuted, 0.4));
        _hqCoreBrush = new ImmutableSolidColorBrush(_background);
        _cityActiveBrush = new ImmutableSolidColorBrush(_foreground);
        _cityMutedBrush = new ImmutableSolidColorBrush(_textSecondary);
        _timeBrush = new ImmutableSolidColorBrush(_textMuted);

        _terminatorPen = new ImmutablePen(
            new ImmutableSolidColorBrush(ArcColor.WithOpacity(_foreground, _isDark ? 0.09 : 0.08)),
            1.0,
            new ImmutableDashStyle([4, 4], 0));

        _arcBasePen = new ImmutablePen(new ImmutableSolidColorBrush(ArcColor.WithOpacity(_accent, _isDark ? 0.14 : 0.12)), 1.0, null, PenLineCap.Round, PenLineJoin.Round);
        _arcActiveTrackPen = new ImmutablePen(new ImmutableSolidColorBrush(ArcColor.WithOpacity(_accent, _isDark ? 0.24 : 0.19)), 1.2, null, PenLineCap.Round, PenLineJoin.Round);
        _arcTailPen = new ImmutablePen(new ImmutableSolidColorBrush(ArcColor.WithOpacity(_accent, 0.34)), 1.6, null, PenLineCap.Round, PenLineJoin.Round);
        _arcMidPen = new ImmutablePen(new ImmutableSolidColorBrush(ArcColor.WithOpacity(_accent, 0.66)), 1.9, null, PenLineCap.Round, PenLineJoin.Round);
        _arcHeadPen = new ImmutablePen(new ImmutableSolidColorBrush(ArcColor.WithOpacity(_accent, 0.94)), 2.2, null, PenLineCap.Round, PenLineJoin.Round);

        _selectionRingPen = new ImmutablePen(new ImmutableSolidColorBrush(ArcColor.WithOpacity(_accent, 0.85)), 1.5);
        _hoverRingPen = new ImmutablePen(new ImmutableSolidColorBrush(ArcColor.WithOpacity(_foreground, 0.5)), 1.25);

        for (var step = 0; step < RingAlphaSteps; step++)
        {
            var alpha = (step + 1) / (double)RingAlphaSteps * 0.56;
            _openRingPens[step] = new ImmutablePen(new ImmutableSolidColorBrush(ArcColor.WithOpacity(_success, alpha)), 1.3);
            _accentPingPens[step] = new ImmutablePen(new ImmutableSolidColorBrush(ArcColor.WithOpacity(_accent, alpha * 1.25)), 1.4);
        }

        var bodyFont = TryGetFont(ArcDesignTokenKind.BodyFontFamily);
        var monoFont = TryGetFont(ArcDesignTokenKind.MonoFontFamily);
        _cityTypeface = new Typeface(bodyFont, FontStyle.Normal, FontWeight.Medium);
        _timeTypeface = new Typeface(monoFont, FontStyle.Normal, FontWeight.Normal);
    }

    private FontFamily TryGetFont(ArcDesignTokenKind kind)
    {
        try
        {
            return ArcTokens.Get<FontFamily>(this, kind) ?? FontFamily.Default;
        }
        catch (Exception)
        {
            return FontFamily.Default;
        }
    }

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        // Transparent fill ensures pointer clicks anywhere on empty ocean hit-test cleanly.
        context.FillRectangle(Brushes.Transparent, new Rect(size));

        EnsureColors();
        EnsureProjectedLayout(size);
        EnsureSolarShading();

        DrawWorldDots(context, size);

        if (_showDaylight && _terminatorGeometry is not null)
        {
            context.DrawGeometry(null, _terminatorPen, _terminatorGeometry);
        }

        if (_showArcs && _entries.Count >= 2)
        {
            DrawArcs(context);
        }

        DrawPings(context);
        DrawMarkers(context);

        if (!_isCompact && _entries.Count > 0)
        {
            DrawLabels(context);
        }
    }

    private void EnsureDotsBitmap(Size size)
    {
        if (_dotCount == 0 || _dotRadius <= 0 || size.Width <= 0 || size.Height <= 0)
        {
            return;
        }
        var renderScale = Math.Clamp(TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0, 1.0, 2.0);
        var w = Math.Max(1, (int)Math.Ceiling(size.Width * renderScale));
        var h = Math.Max(1, (int)Math.Ceiling(size.Height * renderScale));
        var pixelSize = new PixelSize(w, h);

        if (!_dotsBitmapDirty && _dotsBitmap is not null && _dotsBitmapSize == pixelSize && Math.Abs(_dotsBitmapScale - renderScale) < 0.01)
        {
            return;
        }

        var pixelCount = w * h;
        if (_dotsPixels.Length < pixelCount)
        {
            _dotsPixels = new int[pixelCount];
        }
        else
        {
            Array.Clear(_dotsPixels, 0, pixelCount);
        }

        var rPx = _dotRadius * renderScale;
        var rPlus = rPx + 0.5;
        var rOuterSq = rPlus * rPlus;
        var showDaylight = _showDaylight;
        var pixels = _dotsPixels;

        for (var i = 0; i < _dotCount; i++)
        {
            var cx = _dotX[i] * renderScale;
            var cy = _dotY[i] * renderScale;
            var color = showDaylight ? _daylightColors[_dotBucket[i]] : _uniformDotColor;
            var aBase = color.A * (1.0 / 255.0);
            if (aBase <= 0.002)
            {
                continue;
            }
            int cr = color.R;
            int cg = color.G;
            int cb = color.B;

            var minX = Math.Max(0, (int)Math.Floor(cx - rPlus));
            var maxX = Math.Min(w - 1, (int)Math.Ceiling(cx + rPlus));
            var minY = Math.Max(0, (int)Math.Floor(cy - rPlus));
            var maxY = Math.Min(h - 1, (int)Math.Ceiling(cy + rPlus));

            for (var py = minY; py <= maxY; py++)
            {
                var dy = py + 0.5 - cy;
                var dy2 = dy * dy;
                var rowOff = py * w;
                for (var px = minX; px <= maxX; px++)
                {
                    var dx = px + 0.5 - cx;
                    var d2 = dx * dx + dy2;
                    if (d2 >= rOuterSq)
                    {
                        continue;
                    }
                    var cov = rPlus - Math.Sqrt(d2);
                    if (cov > 1.0)
                    {
                        cov = 1.0;
                    }
                    var sa = (int)(aBase * cov * 255.0 + 0.5);
                    if (sa <= 0)
                    {
                        continue;
                    }
                    var sr = (cr * sa + 127) / 255;
                    var sg = (cg * sa + 127) / 255;
                    var sb = (cb * sa + 127) / 255;
                    var idx = rowOff + px;
                    var dst = pixels[idx];
                    if (dst == 0)
                    {
                        pixels[idx] = (sa << 24) | (sr << 16) | (sg << 8) | sb;
                    }
                    else
                    {
                        var inv = 255 - sa;
                        var da = (dst >> 24) & 0xFF;
                        var dr = (dst >> 16) & 0xFF;
                        var dg = (dst >> 8) & 0xFF;
                        var db = dst & 0xFF;
                        var oa = sa + (da * inv + 127) / 255;
                        var orr = sr + (dr * inv + 127) / 255;
                        var og = sg + (dg * inv + 127) / 255;
                        var ob = sb + (db * inv + 127) / 255;
                        pixels[idx] = (oa << 24) | (orr << 16) | (og << 8) | ob;
                    }
                }
            }
        }

        if (_dotsBitmap is null || _dotsBitmapSize != pixelSize)
        {
            _dotsBitmap?.Dispose();
            _dotsBitmap = new WriteableBitmap(pixelSize, new Vector(96 * renderScale, 96 * renderScale), PixelFormat.Bgra8888, AlphaFormat.Premul);
            _dotsBitmapSize = pixelSize;
        }
        using (var fb = _dotsBitmap.Lock())
        {
            if (fb.RowBytes == w * 4)
            {
                Marshal.Copy(pixels, 0, fb.Address, pixelCount);
            }
            else
            {
                for (var py = 0; py < h; py++)
                {
                    Marshal.Copy(pixels, py * w, fb.Address + py * fb.RowBytes, w);
                }
            }
        }
        _dotsBitmapScale = renderScale;
        _dotsBitmapDirty = false;
    }

    private void DrawWorldDots(DrawingContext context, Size size)
    {
        if (_dotCount == 0)
        {
            return;
        }

        EnsureDotsBitmap(size);
        if (_dotsBitmap is not null)
        {
            using (context.PushRenderOptions(s_lowQuality))
            {
                context.DrawImage(_dotsBitmap, new Rect(0, 0, _dotsBitmapSize.Width, _dotsBitmapSize.Height), new Rect(size));
            }
        }
    }

    private void DrawArcs(DrawingContext context)
    {
        var focal = _hoveredIndex >= 0 ? _hoveredIndex : _selectedIndex;
        var animated = _loop.IsRunning;

        if (focal >= 0 && focal < _entries.Count)
        {
            var origin = _entries[focal].Screen;
            for (var i = 0; i < _entries.Count; i++)
            {
                if (i == focal || !_entries[i].Office.IsEnabled)
                {
                    continue;
                }
                var dest = _entries[i].Screen;
                var ctrl = QuadraticControlPoint(origin, dest, _mapBounds);
                DrawQuadraticSpan(context, origin, ctrl, dest, 0, 1, _arcActiveTrackPen);

                if (animated)
                {
                    var head = (_pulseTime * 0.42 + i * 0.21) % 1.0;
                    var tail = Math.Max(0.0, head - 0.30);
                    DrawPulseComet(context, origin, ctrl, dest, tail, head);
                }
            }
        }
        else if (!animated)
        {
            // Quiet connecting arcs between open offices when motion is reduced/off and nothing is selected.
            for (var i = 0; i < _entries.Count - 1; i++)
            {
                var a = _entries[i].Screen;
                var b = _entries[i + 1].Screen;
                DrawQuadraticSpan(context, a, QuadraticControlPoint(a, b, _mapBounds), b, 0, 1, _arcBasePen);
            }
        }

        if (animated)
        {
            for (var k = 0; k < _ambientArcs.Length; k++)
            {
                ref readonly var arc = ref _ambientArcs[k];
                if (!arc.Active || arc.FromIndex >= _entries.Count || arc.ToIndex >= _entries.Count)
                {
                    continue;
                }
                var a = _entries[arc.FromIndex].Screen;
                var b = _entries[arc.ToIndex].Screen;
                var ctrl = QuadraticControlPoint(a, b, _mapBounds);
                var p = Math.Clamp(arc.Age / arc.Duration, 0.0, 1.0);
                // First 56% draws out from 0..1; remaining 44% retracts tail from 0..1.
                var head = p <= 0.56 ? EaseOutCubic(p / 0.56) : 1.0;
                var tail = p <= 0.44 ? 0.0 : EaseInOutCubic((p - 0.44) / 0.56);
                if (head - tail > 0.01)
                {
                    DrawPulseComet(context, a, ctrl, b, tail, head);
                }
            }
        }
    }

    private void DrawPulseComet(DrawingContext context, Point p0, Point ctrl, Point p2, double tail, double head)
    {
        var span = head - tail;
        if (span <= 0.01)
        {
            return;
        }
        var mid1 = tail + span * 0.45;
        var mid2 = tail + span * 0.80;
        DrawQuadraticSpan(context, p0, ctrl, p2, tail, mid1, _arcTailPen);
        DrawQuadraticSpan(context, p0, ctrl, p2, mid1, mid2, _arcMidPen);
        DrawQuadraticSpan(context, p0, ctrl, p2, mid2, head, _arcHeadPen);

        if (head < 0.995)
        {
            var tip = EvaluateQuadratic(p0, ctrl, p2, head);
            context.DrawEllipse(_accentGlowBrush, null, tip, 4.6, 4.6);
            context.DrawEllipse(_accentBrush, null, tip, 2.2, 2.2);
        }
    }

    private void DrawQuadraticSpan(DrawingContext context, Point p0, Point ctrl, Point p2, double tStart, double tEnd, IPen pen)
    {
        if (tEnd - tStart <= 1e-4)
        {
            return;
        }
        var steps = Math.Clamp((int)Math.Ceiling((tEnd - tStart) * ArcSegments), 2, ArcSegments);
        for (var i = 0; i <= steps; i++)
        {
            var t = tStart + (tEnd - tStart) * i / steps;
            _arcScratch[i] = EvaluateQuadratic(p0, ctrl, p2, t);
        }
        for (var i = 1; i <= steps; i++)
        {
            context.DrawLine(pen, _arcScratch[i - 1], _arcScratch[i]);
        }
    }

    private void DrawPings(DrawingContext context)
    {
        if (!_loop.IsRunning)
        {
            return;
        }
        for (var i = 0; i < _pings.Length; i++)
        {
            ref readonly var ping = ref _pings[i];
            if (!ping.Active || (uint)ping.OfficeIndex >= (uint)_entries.Count)
            {
                continue;
            }
            var t = Math.Clamp(ping.Age / ping.Duration, 0.0, 1.0);
            var radius = 5.5 + EaseOutCubic(t) * 18.0;
            var step = Math.Clamp((int)Math.Round((1.0 - t) * (RingAlphaSteps - 1)), 0, RingAlphaSteps - 1);
            context.DrawEllipse(null, _accentPingPens[step], _entries[ping.OfficeIndex].Screen, radius, radius);
        }
    }

    private void DrawMarkers(DrawingContext context)
    {
        var animated = _loop.IsRunning;
        var scale = _isCompact ? 0.82 : 1.0;

        for (var i = 0; i < _entries.Count; i++)
        {
            var entry = _entries[i];
            var center = entry.Screen;
            var enabled = entry.Office.IsEnabled;
            var isOpen = entry.Clock.IsOpen;
            var isSelected = entry.IsSelected;
            var isHovered = entry.IsHovered;
            var isHq = entry.Office.IsHeadquarters;

            // Concentric beacon pulse rings on open offices.
            if (enabled && isOpen)
            {
                if (animated)
                {
                    var phase0 = (_pulseTime * 0.42 + i * 0.23) % 1.0;
                    var phase1 = (phase0 + 0.5) % 1.0;
                    DrawPulseRing(context, center, phase0, scale);
                    DrawPulseRing(context, center, phase1, scale);
                }
                else
                {
                    var haloR = 9.5 * scale;
                    context.DrawEllipse(_successSoftBrush, null, center, haloR, haloR);
                }
            }

            if (isSelected)
            {
                var selR = 11.0 * scale;
                context.DrawEllipse(_accentSoftBrush, _selectionRingPen, center, selR, selR);
            }
            else if (isHovered && enabled)
            {
                var hovR = 9.0 * scale;
                context.DrawEllipse(null, _hoverRingPen, center, hovR, hovR);
            }

            var outerR = (isSelected || isHq ? 6.4 : 5.2) * scale;
            var innerR = (isSelected || isHq ? 4.4 : 3.4) * scale;
            context.DrawEllipse(_knockoutBrush, null, center, outerR, outerR);

            var fill = !enabled
                ? _disabledBrush
                : isSelected
                    ? _accentBrush
                    : isOpen
                        ? _successBrush
                        : _closedBrush;
            context.DrawEllipse(fill, null, center, innerR, innerR);

            if (isHq && enabled)
            {
                var pinR = 1.45 * scale;
                context.DrawEllipse(_hqCoreBrush, null, center, pinR, pinR);
            }
        }
    }

    private void DrawPulseRing(DrawingContext context, Point center, double phase, double scale)
    {
        var r = (5.0 + EaseOutCubic(phase) * 16.5) * scale;
        var alphaStep = Math.Clamp((int)Math.Round((1.0 - phase) * (RingAlphaSteps - 1)), 0, RingAlphaSteps - 1);
        context.DrawEllipse(null, _openRingPens[alphaStep], center, r, r);
    }

    private void DrawLabels(DrawingContext context)
    {
        for (var i = 0; i < _entries.Count; i++)
        {
            var entry = _entries[i];
            if (string.IsNullOrWhiteSpace(entry.Office.City))
            {
                continue;
            }
            var cached = EnsureLabel(i, in entry);
            var cityLayout = cached.CityLayout;
            if (cityLayout is null)
            {
                continue;
            }

            var timeLayout = _showLocalTime ? cached.TimeLayout : null;
            var textW = timeLayout is not null
                ? Math.Max(cityLayout.Width, timeLayout.Width)
                : cityLayout.Width;
            var textH = timeLayout is not null
                ? cityLayout.Height + timeLayout.Height - 1
                : cityLayout.Height;

            const double padX = 7;
            const double padY = 3;
            var boxW = textW + padX * 2;
            var boxH = textH + padY * 2;

            var side = entry.Office.LabelSide;
            if (side == OfficeLabelSide.Auto)
            {
                side = entry.Normalized.X > 0.72 ? OfficeLabelSide.Left : OfficeLabelSide.Right;
            }

            var anchor = entry.Screen;
            const double gap = 11;
            var rect = side switch
            {
                OfficeLabelSide.Left => new Rect(anchor.X - gap - boxW, anchor.Y - boxH * 0.5, boxW, boxH),
                OfficeLabelSide.Top => new Rect(anchor.X - boxW * 0.5, anchor.Y - gap - boxH, boxW, boxH),
                OfficeLabelSide.Bottom => new Rect(anchor.X - boxW * 0.5, anchor.Y + gap, boxW, boxH),
                _ => new Rect(anchor.X + gap, anchor.Y - boxH * 0.5, boxW, boxH)
            };

            var clampedX = Math.Clamp(rect.X, 6, Math.Max(6, Bounds.Width - boxW - 6));
            var clampedY = Math.Clamp(rect.Y, 6, Math.Max(6, Bounds.Height - boxH - 6));
            var pill = new Rect(clampedX, clampedY, boxW, boxH);

            context.DrawRectangle(_labelBackdropBrush, entry.IsSelected ? _selectionRingPen : _labelBorderPen, pill, 6, 6);
            cityLayout.Draw(context, new Point(pill.X + padX, pill.Y + padY));
            if (timeLayout is not null)
            {
                timeLayout.Draw(context, new Point(pill.X + padX, pill.Y + padY + cityLayout.Height - 1));
            }
        }
    }

    private CachedLabel EnsureLabel(int index, in OfficePlotEntry entry)
    {
        var slot = _labels[index];
        var city = entry.Office.City;
        var time = _showLocalTime ? entry.Clock.FormattedTime : string.Empty;
        var isSelected = entry.IsSelected;
        var isOpen = entry.Clock.IsOpen;
        var isEnabled = entry.Office.IsEnabled;

        if (slot.CityLayout is not null &&
            string.Equals(slot.City, city, StringComparison.Ordinal) &&
            string.Equals(slot.Time, time, StringComparison.Ordinal) &&
            slot.IsSelected == isSelected &&
            slot.IsOpen == isOpen &&
            slot.IsEnabled == isEnabled &&
            slot.ShowTime == _showLocalTime)
        {
            return slot;
        }

        slot.Dispose();
        slot.City = city;
        slot.Time = time;
        slot.IsSelected = isSelected;
        slot.IsOpen = isOpen;
        slot.IsEnabled = isEnabled;
        slot.ShowTime = _showLocalTime;

        var cityBrush = !isEnabled
            ? _disabledBrush
            : (isSelected || isOpen) ? _cityActiveBrush : _cityMutedBrush;
        slot.CityLayout = new TextLayout(city, _cityTypeface, 11.5, cityBrush, TextAlignment.Left, TextWrapping.NoWrap);
        if (_showLocalTime && !string.IsNullOrEmpty(time))
        {
            slot.TimeLayout = new TextLayout(time, _timeTypeface, 10.0, !isEnabled ? _disabledBrush : _timeBrush, TextAlignment.Left, TextWrapping.NoWrap);
        }
        return slot;
    }

    private void SyncLabelCacheCapacity(int count)
    {
        while (_labels.Count > count)
        {
            var last = _labels.Count - 1;
            _labels[last].Dispose();
            _labels.RemoveAt(last);
        }
        while (_labels.Count < count)
        {
            _labels.Add(new CachedLabel());
        }
    }

    private void DisposeLabels()
    {
        for (var i = 0; i < _labels.Count; i++)
        {
            _labels[i].Dispose();
        }
    }

    private static Point ToScreen(Point normalized, Rect mapBounds)
        => new(mapBounds.X + normalized.X * mapBounds.Width, mapBounds.Y + normalized.Y * mapBounds.Height);

    private static Point QuadraticControlPoint(Point a, Point b, Rect bounds)
    {
        var midX = (a.X + b.X) * 0.5;
        var midY = (a.Y + b.Y) * 0.5;
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var dist = Math.Sqrt(dx * dx + dy * dy);
        var lift = Math.Clamp(dist * 0.22, 16, 86);
        var y = Math.Max(bounds.Top + 6, midY - lift);
        return new Point(midX, y);
    }

    private static Point EvaluateQuadratic(Point p0, Point p1, Point p2, double t)
    {
        var u = 1.0 - t;
        var uu = u * u;
        var tt = t * t;
        var twoUt = 2.0 * u * t;
        return new Point(
            uu * p0.X + twoUt * p1.X + tt * p2.X,
            uu * p0.Y + twoUt * p1.Y + tt * p2.Y);
    }

    private static double EaseOutCubic(double t)
    {
        var u = 1.0 - Math.Clamp(t, 0.0, 1.0);
        return 1.0 - u * u * u;
    }

    private static double EaseInOutCubic(double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return t < 0.5 ? 4.0 * t * t * t : 1.0 - Math.Pow(-2.0 * t + 2.0, 3.0) * 0.5;
    }
}
