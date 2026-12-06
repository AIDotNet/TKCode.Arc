using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using TKCode.Arc.DesignTokens;

namespace TKCode.Arc;

/// <summary>
/// Frosted-glass backdrop and specular rim behind <see cref="GradientMeshInspector"/>. Uses Avalonia 12's compositor
/// <see cref="Visual.BackdropEffect"/> when floating and transparency is allowed, falling back to an opaque surface
/// when docked or under <see cref="ReduceTransparencyProperty"/>.
/// </summary>
internal sealed class GradientMeshGlassSurface : Control
{
    public static readonly StyledProperty<CornerRadius> CornerRadiusProperty =
        AvaloniaProperty.Register<GradientMeshGlassSurface, CornerRadius>(nameof(CornerRadius));

    public static readonly StyledProperty<double> BlurRadiusProperty =
        AvaloniaProperty.Register<GradientMeshGlassSurface, double>(nameof(BlurRadius), 18);

    public static readonly StyledProperty<bool> ReduceTransparencyProperty =
        AvaloniaProperty.Register<GradientMeshGlassSurface, bool>(nameof(ReduceTransparency));

    public static readonly StyledProperty<bool> IsDockedProperty =
        AvaloniaProperty.Register<GradientMeshGlassSurface, bool>(nameof(IsDocked));

    public static readonly StyledProperty<IBrush?> TintProperty =
        AvaloniaProperty.Register<GradientMeshGlassSurface, IBrush?>(nameof(Tint));

    public static readonly StyledProperty<IBrush?> SolidFillProperty =
        AvaloniaProperty.Register<GradientMeshGlassSurface, IBrush?>(nameof(SolidFill));

    public static readonly StyledProperty<IBrush?> SolidBorderProperty =
        AvaloniaProperty.Register<GradientMeshGlassSurface, IBrush?>(nameof(SolidBorder));

    public static readonly StyledProperty<IBrush?> EdgeLightProperty =
        AvaloniaProperty.Register<GradientMeshGlassSurface, IBrush?>(nameof(EdgeLight));

    public static readonly StyledProperty<IBrush?> EdgeShadeProperty =
        AvaloniaProperty.Register<GradientMeshGlassSurface, IBrush?>(nameof(EdgeShade));

    public static readonly StyledProperty<IBrush?> GlazeProperty =
        AvaloniaProperty.Register<GradientMeshGlassSurface, IBrush?>(nameof(Glaze));

    public static readonly StyledProperty<BoxShadows> BoxShadowProperty =
        AvaloniaProperty.Register<GradientMeshGlassSurface, BoxShadows>(nameof(BoxShadow));

    private static readonly VolatileBackdropEffectCache s_volatile = new();

    private readonly Border _frost;
    private RectangleGeometry? _frostClip;
    private bool _brushesValid;
    private IImmutableBrush? _glazeBrush;
    private ImmutablePen? _edgePen;
    private ImmutablePen? _solidPen;

    static GradientMeshGlassSurface()
    {
        IsHitTestVisibleProperty.OverrideDefaultValue<GradientMeshGlassSurface>(false);
    }

    public GradientMeshGlassSurface()
    {
        _frost = new Border { IsHitTestVisible = false };
        VisualChildren.Add(_frost);
        LogicalChildren.Add(_frost);
    }

    public CornerRadius CornerRadius { get => GetValue(CornerRadiusProperty); set => SetValue(CornerRadiusProperty, value); }
    public double BlurRadius { get => GetValue(BlurRadiusProperty); set => SetValue(BlurRadiusProperty, value); }
    public bool ReduceTransparency { get => GetValue(ReduceTransparencyProperty); set => SetValue(ReduceTransparencyProperty, value); }
    public bool IsDocked { get => GetValue(IsDockedProperty); set => SetValue(IsDockedProperty, value); }
    public IBrush? Tint { get => GetValue(TintProperty); set => SetValue(TintProperty, value); }
    public IBrush? SolidFill { get => GetValue(SolidFillProperty); set => SetValue(SolidFillProperty, value); }
    public IBrush? SolidBorder { get => GetValue(SolidBorderProperty); set => SetValue(SolidBorderProperty, value); }
    public IBrush? EdgeLight { get => GetValue(EdgeLightProperty); set => SetValue(EdgeLightProperty, value); }
    public IBrush? EdgeShade { get => GetValue(EdgeShadeProperty); set => SetValue(EdgeShadeProperty, value); }
    public IBrush? Glaze { get => GetValue(GlazeProperty); set => SetValue(GlazeProperty, value); }
    public BoxShadows BoxShadow { get => GetValue(BoxShadowProperty); set => SetValue(BoxShadowProperty, value); }

    private bool UseFrost => !ReduceTransparency && !IsDocked && BlurRadius > 0.5;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        var p = change.Property;
        if (p == BlurRadiusProperty || p == ReduceTransparencyProperty || p == IsDockedProperty)
        {
            SyncFrost();
            _brushesValid = false;
            InvalidateVisual();
        }
        else if (p == CornerRadiusProperty)
        {
            UpdateFrostClip(Bounds.Size);
            InvalidateVisual();
        }
        else if (p == TintProperty || p == SolidFillProperty || p == SolidBorderProperty ||
                 p == EdgeLightProperty || p == EdgeShadeProperty || p == GlazeProperty || p == BoxShadowProperty)
        {
            _brushesValid = false;
            InvalidateVisual();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        SyncFrost();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _frost.Measure(availableSize);
        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _frost.Arrange(new Rect(finalSize));
        UpdateFrostClip(finalSize);
        return finalSize;
    }

    private void SyncFrost()
    {
        if (UseFrost)
        {
            _frost.IsVisible = true;
            _frost.BackdropEffect = new ImmutableBlurEffect(BlurRadius);
            _frost.BackdropEffectCache = s_volatile;
        }
        else
        {
            _frost.IsVisible = false;
            _frost.BackdropEffect = null;
            _frost.BackdropEffectCache = null;
        }
    }

    private void UpdateFrostClip(Size size)
    {
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }
        var radius = Math.Min(CornerRadius.TopLeft, Math.Min(size.Width, size.Height) * 0.5);
        var rect = new Rect(size);
        if (_frostClip is null)
        {
            _frostClip = new RectangleGeometry(rect, radius, radius);
            _frost.Clip = _frostClip;
        }
        else if (_frostClip.Rect != rect || Math.Abs(_frostClip.RadiusX - radius) > 0.05)
        {
            _frostClip.Rect = rect;
            _frostClip.RadiusX = radius;
            _frostClip.RadiusY = radius;
            _frost.InvalidateVisual();
        }
    }

    private void EnsureBrushes()
    {
        if (_brushesValid)
        {
            return;
        }
        _brushesValid = true;
        var glazeColor = ColorOf(Glaze);
        var edgeLight = ColorOf(EdgeLight);
        var edgeShade = ColorOf(EdgeShade);

        _glazeBrush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(glazeColor, 0),
                new GradientStop(Color.FromArgb(0, glazeColor.R, glazeColor.G, glazeColor.B), 1)
            }
        }.ToImmutable();

        _edgePen = new ImmutablePen(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(edgeLight, 0),
                new GradientStop(ArcColor.WithOpacity(edgeLight, 0.35), 0.45),
                new GradientStop(edgeShade, 1)
            }
        }.ToImmutable(), 1.0);

        _solidPen = SolidBorder is { } border ? new ImmutablePen(border.ToImmutable(), 1.0) : null;
    }

    private static Color ColorOf(IBrush? brush)
        => brush is ISolidColorBrush solid ? ArcColor.WithOpacity(solid.Color, solid.Opacity) : Colors.Transparent;

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }
        EnsureBrushes();
        var radius = CornerRadius;
        var shape = new RoundedRect(bounds, radius);
        if (BoxShadow is { Count: > 0 } shadow)
        {
            context.DrawRectangle(Brushes.Transparent, null, shape, shadow);
        }

        var inner = new RoundedRect(bounds.Deflate(0.5), Deflate(radius, 0.5));
        if (!UseFrost)
        {
            context.DrawRectangle(SolidFill, null, shape);
            if (_solidPen is not null)
            {
                context.DrawRectangle(null, _solidPen, inner);
            }
            return;
        }

        context.DrawRectangle(Tint, null, shape);
        using (context.PushClip(shape))
        {
            var glazeHeight = Math.Min(bounds.Height, Math.Max(18, bounds.Height * 0.55));
            context.FillRectangle(_glazeBrush!, new Rect(0, 0, bounds.Width, glazeHeight));
        }
        if (_edgePen is not null)
        {
            context.DrawRectangle(null, _edgePen, inner);
        }
    }

    private static CornerRadius Deflate(CornerRadius r, double by) => new(
        Math.Max(0, r.TopLeft - by),
        Math.Max(0, r.TopRight - by),
        Math.Max(0, r.BottomRight - by),
        Math.Max(0, r.BottomLeft - by));
}

/// <summary>Compact 2D HSV Saturation-Value pad rendered with crisp resolution-independent gradients.</summary>
internal sealed class GradientMeshColorPad : Control
{
    private static readonly Cursor s_crossCursor = new(StandardCursorType.Cross);
    private static readonly IImmutableBrush s_darkGradient = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.Black, 1) }
    }.ToImmutable();

    private double _hue;
    private double _saturation = 0.8;
    private double _value = 0.9;
    private bool _dragging;
    private IPointer? _pointer;
    private IImmutableBrush? _hueBrush;
    private double _cachedHue = -1;

    static GradientMeshColorPad()
    {
        FocusableProperty.OverrideDefaultValue<GradientMeshColorPad>(true);
        FocusAdornerProperty.OverrideDefaultValue<GradientMeshColorPad>(null);
    }

    public GradientMeshColorPad()
    {
        Cursor = s_crossCursor;
        AutomationProperties.SetName(this, "Color saturation and brightness");
    }

    public event Action<double, double>? SaturationValueChanged;

    internal void SetHsv(double h, double s, double v)
    {
        _hue = ((h % 360.0) + 360.0) % 360.0;
        _saturation = Math.Clamp(s, 0.0, 1.0);
        _value = Math.Clamp(v, 0.0, 1.0);
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        e.Handled = true;
        Focus(NavigationMethod.Pointer);
        _dragging = true;
        _pointer = e.Pointer;
        e.Pointer.Capture(this);
        ApplyPointer(e.GetPosition(this));
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging)
        {
            return;
        }
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            EndDrag();
            return;
        }
        e.Handled = true;
        ApplyPointer(e.GetPosition(this));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragging)
        {
            e.Handled = true;
            EndDrag();
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndDrag();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 0.1 : 0.02;
        var s = _saturation;
        var v = _value;
        switch (e.Key)
        {
            case Key.Left: s = Math.Clamp(s - step, 0.0, 1.0); break;
            case Key.Right: s = Math.Clamp(s + step, 0.0, 1.0); break;
            case Key.Up: v = Math.Clamp(v + step, 0.0, 1.0); break;
            case Key.Down: v = Math.Clamp(v - step, 0.0, 1.0); break;
            default: return;
        }
        _saturation = s;
        _value = v;
        InvalidateVisual();
        SaturationValueChanged?.Invoke(_saturation, _value);
        e.Handled = true;
    }

    private void ApplyPointer(Point pos)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }
        _saturation = Math.Clamp(pos.X / Bounds.Width, 0.0, 1.0);
        _value = 1.0 - Math.Clamp(pos.Y / Bounds.Height, 0.0, 1.0);
        InvalidateVisual();
        SaturationValueChanged?.Invoke(_saturation, _value);
    }

    private void EndDrag()
    {
        _dragging = false;
        if (_pointer is not null && ReferenceEquals(_pointer.Captured, this))
        {
            _pointer.Capture(null);
        }
        _pointer = null;
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }
        if (_hueBrush is null || Math.Abs(_cachedHue - _hue) > 0.1)
        {
            _cachedHue = _hue;
            var pure = GradientMeshHsv.ToColor(_hue, 1.0, 1.0);
            _hueBrush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Colors.White, 0), new GradientStop(pure, 1) }
            }.ToImmutable();
        }
        var corner = ArcTokens.GetCornerRadius(this, ArcDesignTokenKind.RadiusStep8, new CornerRadius(8));
        var shape = new RoundedRect(bounds, corner);
        using (context.PushClip(shape))
        {
            context.FillRectangle(_hueBrush, bounds);
            context.FillRectangle(s_darkGradient, bounds);
        }

        var thumbCenter = new Point(_saturation * bounds.Width, (1.0 - _value) * bounds.Height);
        var current = GradientMeshHsv.ToColor(_hue, _saturation, _value);
        context.DrawEllipse(new ImmutableSolidColorBrush(current), new ImmutablePen(Brushes.White, 2.0), thumbCenter, 7, 7);
    }
}

/// <summary>Compact horizontal HSV hue slider rendered with a 7-stop spectrum gradient.</summary>
internal sealed class GradientMeshHueBar : Control
{
    private static readonly Cursor s_handCursor = new(StandardCursorType.Hand);
    private static readonly IImmutableBrush s_spectrum = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.FromRgb(255, 0, 0), 0.0),
            new GradientStop(Color.FromRgb(255, 255, 0), 1.0 / 6.0),
            new GradientStop(Color.FromRgb(0, 255, 0), 2.0 / 6.0),
            new GradientStop(Color.FromRgb(0, 255, 255), 3.0 / 6.0),
            new GradientStop(Color.FromRgb(0, 0, 255), 4.0 / 6.0),
            new GradientStop(Color.FromRgb(255, 0, 255), 5.0 / 6.0),
            new GradientStop(Color.FromRgb(255, 0, 0), 1.0)
        }
    }.ToImmutable();

    private double _hue;
    private bool _dragging;
    private IPointer? _pointer;

    static GradientMeshHueBar()
    {
        FocusableProperty.OverrideDefaultValue<GradientMeshHueBar>(true);
        FocusAdornerProperty.OverrideDefaultValue<GradientMeshHueBar>(null);
    }

    public GradientMeshHueBar()
    {
        Cursor = s_handCursor;
        AutomationProperties.SetName(this, "Hue");
    }

    public event Action<double>? HueChanged;

    internal void SetHue(double hue)
    {
        _hue = ((hue % 360.0) + 360.0) % 360.0;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        e.Handled = true;
        Focus(NavigationMethod.Pointer);
        _dragging = true;
        _pointer = e.Pointer;
        e.Pointer.Capture(this);
        ApplyPointer(e.GetPosition(this));
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging)
        {
            return;
        }
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            EndDrag();
            return;
        }
        e.Handled = true;
        ApplyPointer(e.GetPosition(this));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragging)
        {
            e.Handled = true;
            EndDrag();
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndDrag();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 15.0 : 3.0;
        if (e.Key == Key.Left || e.Key == Key.Down)
        {
            _hue = (_hue - step + 360.0) % 360.0;
        }
        else if (e.Key == Key.Right || e.Key == Key.Up)
        {
            _hue = (_hue + step) % 360.0;
        }
        else
        {
            return;
        }
        InvalidateVisual();
        HueChanged?.Invoke(_hue);
        e.Handled = true;
    }

    private void ApplyPointer(Point pos)
    {
        if (Bounds.Width <= 0)
        {
            return;
        }
        _hue = Math.Clamp(pos.X / Bounds.Width, 0.0, 1.0) * 360.0;
        InvalidateVisual();
        HueChanged?.Invoke(_hue);
    }

    private void EndDrag()
    {
        _dragging = false;
        if (_pointer is not null && ReferenceEquals(_pointer.Captured, this))
        {
            _pointer.Capture(null);
        }
        _pointer = null;
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }
        var radius = bounds.Height * 0.5;
        var shape = new RoundedRect(bounds, new CornerRadius(radius));
        context.DrawRectangle(s_spectrum, null, shape);

        var x = Math.Clamp(_hue / 360.0, 0.0, 1.0) * bounds.Width;
        x = Math.Clamp(x, radius, Math.Max(radius, bounds.Width - radius));
        var center = new Point(x, bounds.Height * 0.5);
        var pure = GradientMeshHsv.ToColor(_hue, 1.0, 1.0);
        context.DrawEllipse(new ImmutableSolidColorBrush(pure), new ImmutablePen(Brushes.White, 2.0), center, radius - 1, radius - 1);
    }
}

internal static class GradientMeshHsv
{
    public static Color ToColor(double hue, double sat, double val)
    {
        var h = ((hue % 360.0) + 360.0) % 360.0;
        var s = Math.Clamp(sat, 0.0, 1.0);
        var v = Math.Clamp(val, 0.0, 1.0);
        double F(double n)
        {
            var k = (n + h / 60.0) % 6.0;
            return v - v * s * Math.Max(0.0, Math.Min(k, Math.Min(4.0 - k, 1.0)));
        }
        return Color.FromRgb(
            (byte)Math.Clamp(Math.Round(F(5.0) * 255.0), 0, 255),
            (byte)Math.Clamp(Math.Round(F(3.0) * 255.0), 0, 255),
            (byte)Math.Clamp(Math.Round(F(1.0) * 255.0), 0, 255));
    }

    public static (double H, double S, double V) FromColor(Color color, double fallbackHue)
    {
        var r = color.R / 255.0;
        var g = color.G / 255.0;
        var b = color.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;
        var h = fallbackHue;
        if (delta > 1e-6)
        {
            if (Math.Abs(max - r) < 1e-6)
            {
                h = 60.0 * (((g - b) / delta) % 6.0);
            }
            else if (Math.Abs(max - g) < 1e-6)
            {
                h = 60.0 * ((b - r) / delta + 2.0);
            }
            else
            {
                h = 60.0 * ((r - g) / delta + 4.0);
            }
            if (h < 0.0)
            {
                h += 360.0;
            }
        }
        var s = max <= 1e-6 ? 0.0 : delta / max;
        return (h, s, max);
    }
}

/// <summary>
/// Responsive aspect-ratio stage panel for <see cref="GradientMesh"/>: maintains a 16:9 ratio on wide containers and
/// switches to a 1:1 square below <see cref="CompactBreakpoint"/> when height is unconstrained, while filling
/// edge-to-edge in <see cref="GradientMeshMode.Background"/> mode.
/// </summary>
internal sealed class GradientMeshStagePanel : Panel
{
    private bool _isBackgroundMode;
    private double _compactBreakpoint = 640;
    private double _minCanvasHeight = 280;

    internal bool IsBackgroundMode
    {
        get => _isBackgroundMode;
        set
        {
            if (_isBackgroundMode != value)
            {
                _isBackgroundMode = value;
                InvalidateMeasure();
            }
        }
    }

    internal double CompactBreakpoint
    {
        get => _compactBreakpoint;
        set
        {
            if (Math.Abs(_compactBreakpoint - value) > 0.5)
            {
                _compactBreakpoint = value;
                InvalidateMeasure();
            }
        }
    }

    internal double MinCanvasHeight
    {
        get => _minCanvasHeight;
        set
        {
            if (Math.Abs(_minCanvasHeight - value) > 0.5)
            {
                _minCanvasHeight = value;
                InvalidateMeasure();
            }
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var hasFiniteW = !double.IsInfinity(availableSize.Width);
        var hasFiniteH = !double.IsInfinity(availableSize.Height);

        double width;
        double height;
        if (_isBackgroundMode)
        {
            width = hasFiniteW ? availableSize.Width : 0;
            height = hasFiniteH ? availableSize.Height : 0;
        }
        else
        {
            width = hasFiniteW ? availableSize.Width : 640;
            if (hasFiniteH)
            {
                height = availableSize.Height;
            }
            else
            {
                var ratioHeight = width < _compactBreakpoint ? width : width * (9.0 / 16.0);
                height = Math.Max(_minCanvasHeight, ratioHeight);
            }
        }

        var constraint = new Size(Math.Max(0, width), Math.Max(0, height));
        foreach (var child in Children)
        {
            child.Measure(constraint);
        }
        return constraint;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var rect = new Rect(finalSize);
        foreach (var child in Children)
        {
            child.Arrange(rect);
        }
        return finalSize;
    }
}

/// <summary>Visually hidden polite live region announcing edits and exports to assistive technologies.</summary>
internal sealed class GradientMeshLiveRegion : TextBlock
{
    private int _count;

    public GradientMeshLiveRegion()
    {
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        IsHitTestVisible = false;
        Focusable = false;
        Opacity = 0;
        Width = 1;
        Height = 1;
        ClipToBounds = true;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
    }

    internal string Message { get; private set; } = string.Empty;

    internal void Announce(string? message)
    {
        Message = message ?? string.Empty;
        if (Message.Length == 0)
        {
            Text = string.Empty;
            return;
        }
        _count++;
        Text = _count % 2 == 0 ? Message + "\u200B" : Message;
    }
}
