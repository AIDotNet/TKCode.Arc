using Avalonia;
using Avalonia.Interactivity;

namespace TKCode.Arc;

/// <summary>
/// One narrative stop of a <see cref="ZoomIntoUi"/> tour: the copy shown in the caption deck, the camera's target
/// magnification and normalized focus point, and an optional live callout badge pinned near the target.
/// </summary>
public sealed class ZoomIntoUiStop : AvaloniaObject
{
    /// <summary>Stable identifier of the stop (for example <c>"overview"</c>, <c>"chart"</c>, <c>"peak"</c>, or <c>"insight"</c>).</summary>
    public static readonly StyledProperty<string> IdProperty =
        AvaloniaProperty.Register<ZoomIntoUiStop, string>(nameof(Id), string.Empty);

    /// <summary>
    /// Optional semantic target zone on the built-in product screen (<c>"screen"</c>, <c>"chart"</c>, <c>"peak"</c>,
    /// or <c>"insight"</c>) used to frame and highlight the matching panel or data point.
    /// </summary>
    public static readonly StyledProperty<string?> TargetProperty =
        AvaloniaProperty.Register<ZoomIntoUiStop, string?>(nameof(Target));

    /// <summary>Short kicker line displayed above the caption title (for example <c>"01 · Overview"</c>).</summary>
    public static readonly StyledProperty<string?> EyebrowProperty =
        AvaloniaProperty.Register<ZoomIntoUiStop, string?>(nameof(Eyebrow));

    /// <summary>Optional compact pill badge shown beside the eyebrow (for example <c>"2.1×"</c> or <c>"Live"</c>).</summary>
    public static readonly StyledProperty<string?> BadgeProperty =
        AvaloniaProperty.Register<ZoomIntoUiStop, string?>(nameof(Badge));

    /// <summary>Headline of the zoom stop shown in the synchronized caption card and on its step pill.</summary>
    public static readonly StyledProperty<string> TitleProperty =
        AvaloniaProperty.Register<ZoomIntoUiStop, string>(nameof(Title), string.Empty);

    /// <summary>Supporting sentence explaining what the camera is highlighting at this zoom level.</summary>
    public static readonly StyledProperty<string?> DescriptionProperty =
        AvaloniaProperty.Register<ZoomIntoUiStop, string?>(nameof(Description));

    /// <summary>Target camera magnification factor at this stop (1.0 shows the whole screen; values above 1.0 zoom in).</summary>
    public static readonly StyledProperty<double> ZoomProperty =
        AvaloniaProperty.Register<ZoomIntoUiStop, double>(nameof(Zoom), 1.0);

    /// <summary>Horizontal normalized focus coordinate in the screen (<c>0</c> left edge to <c>1</c> right edge; default <c>0.5</c>).</summary>
    public static readonly StyledProperty<double> FocusXProperty =
        AvaloniaProperty.Register<ZoomIntoUiStop, double>(nameof(FocusX), 0.5);

    /// <summary>Vertical normalized focus coordinate in the screen (<c>0</c> top edge to <c>1</c> bottom edge; default <c>0.5</c>).</summary>
    public static readonly StyledProperty<double> FocusYProperty =
        AvaloniaProperty.Register<ZoomIntoUiStop, double>(nameof(FocusY), 0.5);

    /// <summary>Optional label shown in the stage's floating callout chip while this stop is in focus.</summary>
    public static readonly StyledProperty<string?> CalloutLabelProperty =
        AvaloniaProperty.Register<ZoomIntoUiStop, string?>(nameof(CalloutLabel));

    /// <summary>Optional metric value shown in the stage's floating callout chip while this stop is in focus.</summary>
    public static readonly StyledProperty<string?> CalloutValueProperty =
        AvaloniaProperty.Register<ZoomIntoUiStop, string?>(nameof(CalloutValue));

    /// <summary>Whether the user can navigate to this stop via its pill or keyboard shortcuts (default <c>true</c>).</summary>
    public static readonly StyledProperty<bool> IsEnabledProperty =
        AvaloniaProperty.Register<ZoomIntoUiStop, bool>(nameof(IsEnabled), true);

    /// <summary>Whether this stop participates in the tour and appears in the step controls (default <c>true</c>).</summary>
    public static readonly StyledProperty<bool> IsVisibleProperty =
        AvaloniaProperty.Register<ZoomIntoUiStop, bool>(nameof(IsVisible), true);

    /// <inheritdoc cref="IdProperty"/>
    public string Id
    {
        get => GetValue(IdProperty);
        set => SetValue(IdProperty, value);
    }

    /// <inheritdoc cref="TargetProperty"/>
    public string? Target
    {
        get => GetValue(TargetProperty);
        set => SetValue(TargetProperty, value);
    }

    /// <inheritdoc cref="EyebrowProperty"/>
    public string? Eyebrow
    {
        get => GetValue(EyebrowProperty);
        set => SetValue(EyebrowProperty, value);
    }

    /// <inheritdoc cref="BadgeProperty"/>
    public string? Badge
    {
        get => GetValue(BadgeProperty);
        set => SetValue(BadgeProperty, value);
    }

    /// <inheritdoc cref="TitleProperty"/>
    public string Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <inheritdoc cref="DescriptionProperty"/>
    public string? Description
    {
        get => GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    /// <inheritdoc cref="ZoomProperty"/>
    public double Zoom
    {
        get => GetValue(ZoomProperty);
        set => SetValue(ZoomProperty, value);
    }

    /// <inheritdoc cref="FocusXProperty"/>
    public double FocusX
    {
        get => GetValue(FocusXProperty);
        set => SetValue(FocusXProperty, value);
    }

    /// <inheritdoc cref="FocusYProperty"/>
    public double FocusY
    {
        get => GetValue(FocusYProperty);
        set => SetValue(FocusYProperty, value);
    }

    /// <inheritdoc cref="CalloutLabelProperty"/>
    public string? CalloutLabel
    {
        get => GetValue(CalloutLabelProperty);
        set => SetValue(CalloutLabelProperty, value);
    }

    /// <inheritdoc cref="CalloutValueProperty"/>
    public string? CalloutValue
    {
        get => GetValue(CalloutValueProperty);
        set => SetValue(CalloutValueProperty, value);
    }

    /// <inheritdoc cref="IsEnabledProperty"/>
    public bool IsEnabled
    {
        get => GetValue(IsEnabledProperty);
        set => SetValue(IsEnabledProperty, value);
    }

    /// <inheritdoc cref="IsVisibleProperty"/>
    public bool IsVisible
    {
        get => GetValue(IsVisibleProperty);
        set => SetValue(IsVisibleProperty, value);
    }
}

/// <summary>Event arguments raised when <see cref="ZoomIntoUi"/> switches to a different zoom stop.</summary>
public sealed class ZoomIntoUiStopChangedEventArgs : RoutedEventArgs
{
    /// <summary>Creates event arguments describing a transition between zoom stops.</summary>
    /// <param name="routedEvent">The routed event being raised.</param>
    /// <param name="oldIndex">The previously active visible stop index, or <c>-1</c> if none.</param>
    /// <param name="newIndex">The newly active visible stop index, or <c>-1</c> if none.</param>
    /// <param name="oldStop">The previously active stop, or <c>null</c>.</param>
    /// <param name="newStop">The newly active stop, or <c>null</c>.</param>
    /// <param name="progress">The current normalized tour progress in <c>[0, 1]</c>.</param>
    public ZoomIntoUiStopChangedEventArgs(
        RoutedEvent routedEvent,
        int oldIndex,
        int newIndex,
        ZoomIntoUiStop? oldStop,
        ZoomIntoUiStop? newStop,
        double progress)
        : base(routedEvent)
    {
        OldIndex = oldIndex;
        NewIndex = newIndex;
        OldStop = oldStop;
        NewStop = newStop;
        Progress = progress;
    }

    /// <summary>The previously active visible stop index, or <c>-1</c> when there was none.</summary>
    public int OldIndex { get; }

    /// <summary>The newly active visible stop index, or <c>-1</c> when the stop list is empty.</summary>
    public int NewIndex { get; }

    /// <summary>The stop that was active before the change, or <c>null</c>.</summary>
    public ZoomIntoUiStop? OldStop { get; }

    /// <summary>The stop that is active now, or <c>null</c>.</summary>
    public ZoomIntoUiStop? NewStop { get; }

    /// <summary>The normalized tour progress (<c>0</c> to <c>1</c>) at the time of the change.</summary>
    public double Progress { get; }
}

/// <summary>Sampled camera pose for a given progress along the zoom tour.</summary>
internal readonly record struct ZoomIntoUiCameraState(
    double Zoom,
    double FocusX,
    double FocusY,
    int ActiveIndex,
    double SegmentProgress,
    double FocusLock)
{
    /// <summary>Resting overview camera pose (1.0× centered).</summary>
    public static ZoomIntoUiCameraState Rest => new(1.0, 0.5, 0.5, 0, 0.0, 1.0);
}

/// <summary>
/// Pure camera interpolation math for <see cref="ZoomIntoUi"/>: brief dwell holds around each stop, logarithmic zoom
/// (<c>exp(lerp(ln(z0), ln(z1), t))</c>) so fractional magnification speed feels uniform, and inverse-scale weighted
/// focus interpolation (<c>(1/z0 - 1/z) / (1/z0 - 1/z1)</c>) so zoomed targets travel straight to the frame center
/// without drifting sideways.
/// </summary>
internal static class ZoomIntoUiCamera
{
    /// <summary>Fraction of each segment held at both ends so every stop rests briefly before the camera departs.</summary>
    public const double HoldMargin = 0.14;

    /// <summary>Minimum allowed magnification factor to keep logarithmic interpolation finite.</summary>
    public const double MinZoom = 0.25;

    /// <summary>Maximum allowed magnification factor.</summary>
    public const double MaxZoom = 8.0;

    /// <summary>Returns the canonical progress in <c>[0, 1]</c> that lands directly on visible stop <paramref name="index"/>.</summary>
    public static double StopProgress(int index, int count)
    {
        if (count <= 1)
        {
            return 0.0;
        }
        return Math.Clamp((double)index / (count - 1), 0.0, 1.0);
    }

    /// <summary>Returns the visible stop index closest to <paramref name="progress"/>.</summary>
    public static int NearestStopIndex(double progress, int count)
    {
        if (count <= 0)
        {
            return -1;
        }
        if (count == 1)
        {
            return 0;
        }
        var clamped = SanitizeUnit(progress);
        return Math.Clamp((int)Math.Round(clamped * (count - 1), MidpointRounding.AwayFromZero), 0, count - 1);
    }

    /// <summary>Samples the camera pose along <paramref name="stops"/> at normalized <paramref name="progress"/>.</summary>
    public static ZoomIntoUiCameraState Sample(IReadOnlyList<ZoomIntoUiStop> stops, double progress)
    {
        var count = stops.Count;
        if (count == 0)
        {
            return ZoomIntoUiCameraState.Rest;
        }
        if (count == 1)
        {
            var only = stops[0];
            return new ZoomIntoUiCameraState(
                ClampZoom(only.Zoom),
                SanitizeUnit(only.FocusX),
                SanitizeUnit(only.FocusY),
                0,
                0.0,
                1.0);
        }

        var clamped = SanitizeUnit(progress);
        var scaled = clamped * (count - 1);
        var segment = Math.Min((int)Math.Floor(scaled), count - 2);
        var local = Math.Clamp(scaled - segment, 0.0, 1.0);

        var from = stops[segment];
        var to = stops[segment + 1];

        var z0 = ClampZoom(from.Zoom);
        var z1 = ClampZoom(to.Zoom);
        var fx0 = SanitizeUnit(from.FocusX);
        var fy0 = SanitizeUnit(from.FocusY);
        var fx1 = SanitizeUnit(to.FocusX);
        var fy1 = SanitizeUnit(to.FocusY);

        var flight = ApplyHoldAndEase(local);
        var zoom = InterpolateLogZoom(z0, z1, flight);
        var weight = InverseScaleWeight(z0, z1, zoom, flight);

        var focusX = fx0 + (fx1 - fx0) * weight;
        var focusY = fy0 + (fy1 - fy0) * weight;
        var active = NearestStopIndex(clamped, count);

        // FocusLock is 1.0 when resting inside either stop's dwell band and softens during mid-flight transit.
        var distanceFromFlightCenter = Math.Abs(flight - 0.5) * 2.0;
        var focusLock = SmoothStep(Math.Clamp((distanceFromFlightCenter - 0.2) / 0.8, 0.0, 1.0));

        return new ZoomIntoUiCameraState(zoom, focusX, focusY, active, flight, focusLock);
    }

    /// <summary>
    /// Computes the uniform scale and translation that maps <c>(focusX * contentWidth, focusY * contentHeight)</c>
    /// onto the center of the viewport at magnification <paramref name="zoom"/>.
    /// </summary>
    public static (double Scale, double TranslateX, double TranslateY) ComputeFitTransform(
        double viewportWidth,
        double viewportHeight,
        double contentWidth,
        double contentHeight,
        double zoom,
        double focusX,
        double focusY)
    {
        if (viewportWidth <= 0 || viewportHeight <= 0 || contentWidth <= 0 || contentHeight <= 0)
        {
            return (1.0, 0.0, 0.0);
        }
        var baseScale = Math.Min(viewportWidth / contentWidth, viewportHeight / contentHeight);
        var scale = baseScale * ClampZoom(zoom);
        var tx = viewportWidth * 0.5 - SanitizeUnit(focusX) * contentWidth * scale;
        var ty = viewportHeight * 0.5 - SanitizeUnit(focusY) * contentHeight * scale;
        return (scale, tx, ty);
    }

    /// <summary>
    /// Computes the scale and translation for a custom screen filling the viewport so
    /// <c>(focusX * viewportWidth, focusY * viewportHeight)</c> sits centered at magnification <paramref name="zoom"/>.
    /// </summary>
    public static (double Scale, double TranslateX, double TranslateY) ComputeCustomTransform(
        double viewportWidth,
        double viewportHeight,
        double zoom,
        double focusX,
        double focusY)
    {
        var scale = ClampZoom(zoom);
        var tx = viewportWidth * 0.5 - SanitizeUnit(focusX) * viewportWidth * scale;
        var ty = viewportHeight * 0.5 - SanitizeUnit(focusY) * viewportHeight * scale;
        return (scale, tx, ty);
    }

    internal static double InterpolateLogZoom(double z0, double z1, double t)
    {
        var clamped = SanitizeUnit(t);
        var log0 = Math.Log(ClampZoom(z0));
        var log1 = Math.Log(ClampZoom(z1));
        return Math.Exp(log0 + (log1 - log0) * clamped);
    }

    internal static double InverseScaleWeight(double z0, double z1, double zoom, double t)
    {
        if (Math.Abs(z1 - z0) < 1e-6)
        {
            return SanitizeUnit(t);
        }
        var inv0 = 1.0 / ClampZoom(z0);
        var inv1 = 1.0 / ClampZoom(z1);
        var inv = 1.0 / ClampZoom(zoom);
        return Math.Clamp((inv0 - inv) / (inv0 - inv1), 0.0, 1.0);
    }

    private static double ApplyHoldAndEase(double local)
    {
        var span = 1.0 - 2.0 * HoldMargin;
        if (span <= 1e-6)
        {
            return SmoothStep(local);
        }
        var raw = Math.Clamp((local - HoldMargin) / span, 0.0, 1.0);
        return SmoothStep(raw);
    }

    private static double SmoothStep(double t)
    {
        var c = Math.Clamp(t, 0.0, 1.0);
        return c * c * (3.0 - 2.0 * c);
    }

    private static double ClampZoom(double zoom)
    {
        if (double.IsNaN(zoom) || double.IsInfinity(zoom))
        {
            return 1.0;
        }
        return Math.Clamp(zoom, MinZoom, MaxZoom);
    }

    private static double SanitizeUnit(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return 0.0;
        }
        return Math.Clamp(value, 0.0, 1.0);
    }
}
