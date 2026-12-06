using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// Stage-space overlay drawn above both the built-in vector screen and custom screen content: renders the radial
/// spotlight vignette dimming surrounding chrome as zoom increases, the animated focus lock frame / reticle around the
/// active target, and the crisp floating callout and magnification chips.
/// </summary>
internal sealed class ZoomIntoUiOverlay : Control
{
    public static readonly StyledProperty<double> CameraZoomProperty =
        AvaloniaProperty.Register<ZoomIntoUiOverlay, double>(nameof(CameraZoom), 1.0);

    public static readonly StyledProperty<double> CameraFocusXProperty =
        AvaloniaProperty.Register<ZoomIntoUiOverlay, double>(nameof(CameraFocusX), 0.5);

    public static readonly StyledProperty<double> CameraFocusYProperty =
        AvaloniaProperty.Register<ZoomIntoUiOverlay, double>(nameof(CameraFocusY), 0.5);

    public static readonly StyledProperty<double> FocusLockProperty =
        AvaloniaProperty.Register<ZoomIntoUiOverlay, double>(nameof(FocusLock), 1.0);

    public static readonly StyledProperty<double> PulsePhaseProperty =
        AvaloniaProperty.Register<ZoomIntoUiOverlay, double>(nameof(PulsePhase));

    public static readonly StyledProperty<string?> ActiveTargetProperty =
        AvaloniaProperty.Register<ZoomIntoUiOverlay, string?>(nameof(ActiveTarget));

    public static readonly StyledProperty<string?> CalloutLabelProperty =
        AvaloniaProperty.Register<ZoomIntoUiOverlay, string?>(nameof(CalloutLabel));

    public static readonly StyledProperty<string?> CalloutValueProperty =
        AvaloniaProperty.Register<ZoomIntoUiOverlay, string?>(nameof(CalloutValue));

    public static readonly StyledProperty<bool> IsCustomScreenProperty =
        AvaloniaProperty.Register<ZoomIntoUiOverlay, bool>(nameof(IsCustomScreen));

    static ZoomIntoUiOverlay()
    {
        AffectsRender<ZoomIntoUiOverlay>(
            CameraZoomProperty,
            CameraFocusXProperty,
            CameraFocusYProperty,
            FocusLockProperty,
            PulsePhaseProperty,
            ActiveTargetProperty,
            CalloutLabelProperty,
            CalloutValueProperty,
            IsCustomScreenProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<ZoomIntoUiOverlay>(false);
    }

    public ZoomIntoUiOverlay()
    {
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        ActualThemeVariantChanged += OnActualThemeVariantChanged;
        ResourcesChanged += OnResourcesChanged;
    }

    public double CameraZoom { get => GetValue(CameraZoomProperty); set => SetValue(CameraZoomProperty, value); }
    public double CameraFocusX { get => GetValue(CameraFocusXProperty); set => SetValue(CameraFocusXProperty, value); }
    public double CameraFocusY { get => GetValue(CameraFocusYProperty); set => SetValue(CameraFocusYProperty, value); }
    public double FocusLock { get => GetValue(FocusLockProperty); set => SetValue(FocusLockProperty, value); }
    public double PulsePhase { get => GetValue(PulsePhaseProperty); set => SetValue(PulsePhaseProperty, value); }
    public string? ActiveTarget { get => GetValue(ActiveTargetProperty); set => SetValue(ActiveTargetProperty, value); }
    public string? CalloutLabel { get => GetValue(CalloutLabelProperty); set => SetValue(CalloutLabelProperty, value); }
    public string? CalloutValue { get => GetValue(CalloutValueProperty); set => SetValue(CalloutValueProperty, value); }
    public bool IsCustomScreen { get => GetValue(IsCustomScreenProperty); set => SetValue(IsCustomScreenProperty, value); }

    private bool _themeValid;
    private IImmutableBrush? _vignetteBrush;
    private IImmutableBrush? _pillSurfaceBrush;
    private IImmutableBrush? _accentBrush;
    private IImmutableBrush? _accentSoftBrush;
    private IImmutableBrush? _fgBrush;
    private IImmutableBrush? _secondaryBrush;
    private ImmutablePen? _pillBorderPen;
    private ImmutablePen? _focusFramePen;
    private ImmutablePen? _reticlePen;
    private Typeface _bodyTypeface;
    private Typeface _monoTypeface;

    private string? _cachedCalloutLabel;
    private string? _cachedCalloutValue;
    private TextLayout? _calloutLabelLayout;
    private TextLayout? _calloutValueLayout;

    private readonly Dictionary<int, TextLayout> _zoomTextCache = new();

    private void OnActualThemeVariantChanged(object? sender, EventArgs e) => InvalidateThemeResources();

    private void OnResourcesChanged(object? sender, ResourcesChangedEventArgs e) => InvalidateThemeResources();

    private void InvalidateThemeResources()
    {
        _themeValid = false;
        DisposeTextCache();
        InvalidateVisual();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        DisposeTextCache();
        _themeValid = false;
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }
        EnsureTheme();

        var zoomStrength = Math.Clamp((CameraZoom - 1.04) / 0.85, 0.0, 1.0);
        if (zoomStrength > 0.005 && _vignetteBrush is not null)
        {
            using (context.PushOpacity(zoomStrength))
            {
                context.FillRectangle(_vignetteBrush, bounds);
            }
        }

        if (zoomStrength > 0.05 && FocusLock > 0.05)
        {
            DrawTargetLock(context, bounds, zoomStrength * FocusLock);
        }

        DrawMagnificationChip(context, bounds);
        DrawCalloutChip(context, bounds);
    }

    private void DrawTargetLock(DrawingContext context, Rect bounds, double opacity)
    {
        if (!IsCustomScreen && string.Equals(ActiveTarget, "chart", StringComparison.OrdinalIgnoreCase))
        {
            DrawProjectedRectLock(context, bounds, ZoomIntoUiStage.ChartCardRect, opacity);
            return;
        }
        if (!IsCustomScreen && string.Equals(ActiveTarget, "insight", StringComparison.OrdinalIgnoreCase))
        {
            DrawProjectedRectLock(context, bounds, ZoomIntoUiStage.InsightCardRect, opacity);
            return;
        }

        // Precision circular lock reticle around the peak point or focused custom target.
        Point center;
        if (!IsCustomScreen && string.Equals(ActiveTarget, "peak", StringComparison.OrdinalIgnoreCase))
        {
            var (scale, tx, ty) = ZoomIntoUiCamera.ComputeFitTransform(
                bounds.Width,
                bounds.Height,
                ZoomIntoUiStage.DesignWidth,
                ZoomIntoUiStage.DesignHeight,
                CameraZoom,
                CameraFocusX,
                CameraFocusY);
            center = new Point(
                ZoomIntoUiStage.PeakDesignPoint.X * scale + tx,
                ZoomIntoUiStage.PeakDesignPoint.Y * scale + ty);
        }
        else
        {
            center = bounds.Center;
        }

        var baseRadius = 26.0 + (1.0 - FocusLock) * 14.0;
        var pulseRadius = baseRadius + PulsePhase * 12.0;
        using (context.PushOpacity(opacity * 0.85))
        {
            context.DrawEllipse(_accentSoftBrush, _reticlePen, center, baseRadius, baseRadius);
        }
        if (PulsePhase > 0)
        {
            using (context.PushOpacity(opacity * 0.4 * (1.0 - PulsePhase)))
            {
                context.DrawEllipse(null, _reticlePen, center, pulseRadius, pulseRadius);
            }
        }
    }

    private void DrawProjectedRectLock(DrawingContext context, Rect bounds, Rect designRect, double opacity)
    {
        var (scale, tx, ty) = ZoomIntoUiCamera.ComputeFitTransform(
            bounds.Width,
            bounds.Height,
            ZoomIntoUiStage.DesignWidth,
            ZoomIntoUiStage.DesignHeight,
            CameraZoom,
            CameraFocusX,
            CameraFocusY);

        var projected = new Rect(
            designRect.X * scale + tx,
            designRect.Y * scale + ty,
            designRect.Width * scale,
            designRect.Height * scale).Inflate(3);

        var radius = Math.Clamp(12 * scale, 6, 20);
        using (context.PushOpacity(opacity * 0.72))
        {
            context.DrawRectangle(null, _focusFramePen, new RoundedRect(projected, radius));
        }
    }

    private void DrawMagnificationChip(DrawingContext context, Rect bounds)
    {
        var tenths = (int)Math.Round(Math.Clamp(CameraZoom, ZoomIntoUiCamera.MinZoom, ZoomIntoUiCamera.MaxZoom) * 10.0, MidpointRounding.AwayFromZero);
        if (!_zoomTextCache.TryGetValue(tenths, out var layout))
        {
            var text = (tenths / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + "×";
            layout = new TextLayout(text, _monoTypeface, 11.5, _fgBrush ?? Brushes.Black);
            _zoomTextCache[tenths] = layout;
        }

        const double padX = 10.0;
        const double h = 26.0;
        var w = layout.Width + padX * 2 + 12;
        var rect = new Rect(bounds.Right - w - 14, bounds.Top + 14, w, h);
        context.DrawRectangle(_pillSurfaceBrush, _pillBorderPen, new RoundedRect(rect, h * 0.5));
        context.DrawEllipse(_accentBrush, null, new Point(rect.X + 12, rect.Center.Y), 3.0, 3.0);
        layout.Draw(context, new Point(rect.X + 20, rect.Center.Y - layout.Height * 0.5));
    }

    private void DrawCalloutChip(DrawingContext context, Rect bounds)
    {
        var label = CalloutLabel;
        var value = CalloutValue;
        if (string.IsNullOrEmpty(label) && string.IsNullOrEmpty(value))
        {
            return;
        }
        EnsureCalloutLayouts(label, value);

        var labelW = _calloutLabelLayout?.Width ?? 0;
        var valueW = _calloutValueLayout?.Width ?? 0;
        var gap = labelW > 0 && valueW > 0 ? 8.0 : 0.0;
        const double h = 30.0;
        var w = 14 + 10 + labelW + gap + valueW + 12;
        var rect = new Rect(bounds.Left + 14, bounds.Bottom - h - 14, w, h);

        using (context.PushOpacity(0.55 + 0.45 * FocusLock))
        {
            context.DrawRectangle(_pillSurfaceBrush, _pillBorderPen, new RoundedRect(rect, h * 0.5));
            context.DrawEllipse(_accentBrush, null, new Point(rect.X + 13, rect.Center.Y), 3.2, 3.2);
            var cursorX = rect.X + 22;
            if (_calloutLabelLayout is not null)
            {
                _calloutLabelLayout.Draw(context, new Point(cursorX, rect.Center.Y - _calloutLabelLayout.Height * 0.5));
                cursorX += labelW + gap;
            }
            if (_calloutValueLayout is not null)
            {
                _calloutValueLayout.Draw(context, new Point(cursorX, rect.Center.Y - _calloutValueLayout.Height * 0.5));
            }
        }
    }

    private void EnsureCalloutLayouts(string? label, string? value)
    {
        if (string.Equals(label, _cachedCalloutLabel, StringComparison.Ordinal) &&
            string.Equals(value, _cachedCalloutValue, StringComparison.Ordinal))
        {
            return;
        }
        _calloutLabelLayout?.Dispose();
        _calloutValueLayout?.Dispose();
        _cachedCalloutLabel = label;
        _cachedCalloutValue = value;
        _calloutLabelLayout = string.IsNullOrEmpty(label) ? null : new TextLayout(label, _bodyTypeface, 11.5, _secondaryBrush ?? Brushes.Gray);
        _calloutValueLayout = string.IsNullOrEmpty(value) ? null : new TextLayout(value, _monoTypeface, 12.0, _fgBrush ?? Brushes.Black);
    }

    private void EnsureTheme()
    {
        if (_themeValid)
        {
            return;
        }
        _themeValid = true;

        var surfaceRaised = ArcTokens.GetColor(this, ArcDesignTokenKind.SurfaceRaised);
        var border = ArcTokens.GetColor(this, ArcDesignTokenKind.Border);
        var foreground = ArcTokens.GetColor(this, ArcDesignTokenKind.Foreground);
        var textSecondary = ArcTokens.GetColor(this, ArcDesignTokenKind.TextSecondary);
        var accent = ArcTokens.GetColor(this, ArcDesignTokenKind.Accent);
        var scrim = ArcTokens.GetColor(this, ArcDesignTokenKind.Scrim);

        _pillSurfaceBrush = new ImmutableSolidColorBrush(Oklch.WithAlpha(surfaceRaised, 0.92));
        _accentBrush = new ImmutableSolidColorBrush(accent);
        _accentSoftBrush = new ImmutableSolidColorBrush(Oklch.WithAlpha(accent, 0.12));
        _fgBrush = new ImmutableSolidColorBrush(foreground);
        _secondaryBrush = new ImmutableSolidColorBrush(textSecondary);
        _pillBorderPen = new ImmutablePen(new ImmutableSolidColorBrush(border), 1.0);
        _focusFramePen = new ImmutablePen(new ImmutableSolidColorBrush(Oklch.WithAlpha(accent, 0.85)), 2.0);
        _reticlePen = new ImmutablePen(new ImmutableSolidColorBrush(Oklch.WithAlpha(accent, 0.85)), 1.5);

        var edgeDim = Oklch.WithAlpha(scrim, 0.46);
        var midDim = Oklch.WithAlpha(scrim, 0.16);
        var clear = Oklch.WithAlpha(scrim, 0.0);
        _vignetteBrush = new RadialGradientBrush
        {
            Center = RelativePoint.Center,
            GradientOrigin = RelativePoint.Center,
            RadiusX = new RelativeScalar(0.68, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(0.68, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(clear, 0.0),
                new GradientStop(clear, 0.44),
                new GradientStop(midDim, 0.76),
                new GradientStop(edgeDim, 1.0)
            }
        }.ToImmutable();

        var bodyFamily = ResolveFont(ArcDesignTokenKind.BodyFontFamily);
        var monoFamily = ResolveFont(ArcDesignTokenKind.MonoFontFamily);
        _bodyTypeface = new Typeface(bodyFamily, FontStyle.Normal, FontWeight.Medium);
        _monoTypeface = new Typeface(monoFamily, FontStyle.Normal, FontWeight.Medium);
    }

    private FontFamily ResolveFont(ArcDesignTokenKind kind)
    {
        if (this.TryFindResource(kind, ActualThemeVariant, out var value) && value is FontFamily font)
        {
            return font;
        }
        return FontFamily.Default;
    }

    private void DisposeTextCache()
    {
        _calloutLabelLayout?.Dispose();
        _calloutValueLayout?.Dispose();
        _calloutLabelLayout = null;
        _calloutValueLayout = null;
        _cachedCalloutLabel = null;
        _cachedCalloutValue = null;
        foreach (var layout in _zoomTextCache.Values)
        {
            layout.Dispose();
        }
        _zoomTextCache.Clear();
    }
}

/// <summary>One clickable zoom-level indicator pill in <see cref="ZoomIntoUi"/>.</summary>
internal sealed class ZoomIntoUiStepPill : ToggleButton
{
    public static readonly StyledProperty<string?> StepNumberProperty =
        AvaloniaProperty.Register<ZoomIntoUiStepPill, string?>(nameof(StepNumber));

    public static readonly StyledProperty<string?> LabelProperty =
        AvaloniaProperty.Register<ZoomIntoUiStepPill, string?>(nameof(Label));

    public static readonly StyledProperty<string?> BadgeProperty =
        AvaloniaProperty.Register<ZoomIntoUiStepPill, string?>(nameof(Badge));

    private LazyFocusRing? _focusRing;

    static ZoomIntoUiStepPill()
    {
        FocusableProperty.OverrideDefaultValue<ZoomIntoUiStepPill>(true);
        ClipToBoundsProperty.OverrideDefaultValue<ZoomIntoUiStepPill>(false);
    }

    public int Index { get; set; }

    public string? StepNumber { get => GetValue(StepNumberProperty); set => SetValue(StepNumberProperty, value); }

    public string? Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    public string? Badge { get => GetValue(BadgeProperty); set => SetValue(BadgeProperty, value); }

    public event Action<int>? Pressed;

    protected override Type StyleKeyOverride => typeof(ZoomIntoUiStepPill);

    protected override void Toggle() => Pressed?.Invoke(Index);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _focusRing?.Attach(null, null);
        if (e.NameScope.Find<Panel>("PART_RingHost") is { } host)
        {
            _focusRing = new LazyFocusRing(this, ArcDesignTokens.Key(ArcDesignTokenKind.FocusEdgeThickness), ArcDesignTokens.Key(ArcDesignTokenKind.RadiusPill));
            _focusRing.Attach(ring =>
            {
                ring.Margin = new Thickness(-2);
                host.Children.Add(ring);
            }, ring => host.Children.Remove(ring));
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _focusRing?.Update();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _focusRing?.Update();
    }
}

/// <summary>
/// Arranges zoom-level step pills horizontally at natural width on wide screens, and stretches them evenly across the
/// full width when <see cref="IsStretched"/> is true (below the compact breakpoint).
/// </summary>
internal sealed class ZoomIntoUiStepBar : Panel
{
    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<ZoomIntoUiStepBar, double>(nameof(Spacing), 6.0);

    public static readonly StyledProperty<bool> IsStretchedProperty =
        AvaloniaProperty.Register<ZoomIntoUiStepBar, bool>(nameof(IsStretched));

    static ZoomIntoUiStepBar()
    {
        AffectsMeasure<ZoomIntoUiStepBar>(SpacingProperty, IsStretchedProperty);
        AffectsArrange<ZoomIntoUiStepBar>(SpacingProperty, IsStretchedProperty);
    }

    public double Spacing { get => GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }

    public bool IsStretched { get => GetValue(IsStretchedProperty); set => SetValue(IsStretchedProperty, value); }

    protected override Size MeasureOverride(Size availableSize)
    {
        var visibleCount = 0;
        for (var i = 0; i < Children.Count; i++)
        {
            if (Children[i].IsVisible)
            {
                visibleCount++;
            }
        }
        if (visibleCount == 0)
        {
            return default;
        }

        var gap = Math.Max(0, Spacing);
        if (IsStretched && !double.IsInfinity(availableSize.Width) && availableSize.Width > 0)
        {
            var cellWidth = Math.Max(0, (availableSize.Width - gap * (visibleCount - 1)) / visibleCount);
            var maxHeight = 0.0;
            for (var i = 0; i < Children.Count; i++)
            {
                var child = Children[i];
                if (!child.IsVisible)
                {
                    continue;
                }
                child.Measure(new Size(cellWidth, availableSize.Height));
                maxHeight = Math.Max(maxHeight, child.DesiredSize.Height);
            }
            return new Size(availableSize.Width, maxHeight);
        }

        var maxWidth = double.IsInfinity(availableSize.Width) ? double.PositiveInfinity : availableSize.Width;
        var rowX = 0.0;
        var rowH = 0.0;
        var totalW = 0.0;
        var totalH = 0.0;
        var infiniteChild = new Size(double.PositiveInfinity, availableSize.Height);

        for (var i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            if (!child.IsVisible)
            {
                continue;
            }
            child.Measure(infiniteChild);
            var w = child.DesiredSize.Width;
            var h = child.DesiredSize.Height;
            if (rowX > 0 && rowX + gap + w > maxWidth)
            {
                totalW = Math.Max(totalW, rowX);
                totalH += rowH + gap;
                rowX = w;
                rowH = h;
            }
            else
            {
                rowX = rowX > 0 ? rowX + gap + w : w;
                rowH = Math.Max(rowH, h);
            }
        }
        totalW = Math.Max(totalW, rowX);
        totalH += rowH;
        return new Size(totalW, totalH);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var visibleCount = 0;
        for (var i = 0; i < Children.Count; i++)
        {
            if (Children[i].IsVisible)
            {
                visibleCount++;
            }
        }
        if (visibleCount == 0)
        {
            return finalSize;
        }

        var gap = Math.Max(0, Spacing);
        if (IsStretched)
        {
            var cellWidth = Math.Max(0, (finalSize.Width - gap * (visibleCount - 1)) / visibleCount);
            var x = 0.0;
            for (var i = 0; i < Children.Count; i++)
            {
                var child = Children[i];
                if (!child.IsVisible)
                {
                    continue;
                }
                child.Arrange(new Rect(x, 0, cellWidth, finalSize.Height));
                x += cellWidth + gap;
            }
            return finalSize;
        }

        var curX = 0.0;
        var curY = 0.0;
        var rowH = 0.0;
        for (var i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            if (!child.IsVisible)
            {
                continue;
            }
            var w = child.DesiredSize.Width;
            var h = child.DesiredSize.Height;
            if (curX > 0 && curX + gap + w > finalSize.Width + 0.5)
            {
                curY += rowH + gap;
                curX = 0;
                rowH = 0;
            }
            if (curX > 0)
            {
                curX += gap;
            }
            child.Arrange(new Rect(curX, curY, w, h));
            curX += w;
            rowH = Math.Max(rowH, h);
        }
        return finalSize;
    }
}

/// <summary>Synchronized caption view swapped inside <see cref="ArcContentSwap"/> for each active stop.</summary>
internal sealed class ZoomIntoUiCaptionView : TemplatedControl
{
    public static readonly StyledProperty<string?> EyebrowProperty =
        AvaloniaProperty.Register<ZoomIntoUiCaptionView, string?>(nameof(Eyebrow));

    public static readonly StyledProperty<string?> BadgeProperty =
        AvaloniaProperty.Register<ZoomIntoUiCaptionView, string?>(nameof(Badge));

    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<ZoomIntoUiCaptionView, string?>(nameof(Title));

    public static readonly StyledProperty<string?> DescriptionProperty =
        AvaloniaProperty.Register<ZoomIntoUiCaptionView, string?>(nameof(Description));

    public string? Eyebrow { get => GetValue(EyebrowProperty); set => SetValue(EyebrowProperty, value); }

    public string? Badge { get => GetValue(BadgeProperty); set => SetValue(BadgeProperty, value); }

    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    public string? Description { get => GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }
}
