using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

/// <summary>Static geometric &amp; motion descriptor of one rising aurora curtain beam.</summary>
internal readonly record struct AuroraBeamSpec(
    double AnchorX,
    double WidthFraction,
    double HeightFraction,
    double BaseAngleDeg,
    double SwayDeg,
    double PeriodSeconds,
    double PhaseOffset,
    double DriftFraction,
    double Opacity,
    int PaletteSlot);

/// <summary>
/// Atmospheric rising aurora borealis curtain canvas behind <see cref="AuroraHero"/>.
/// Seven translucent vertical light beams anchored along the horizon sway on long, offset loops
/// driven by a single <see cref="LiveLoop"/> (30 fps cap, zero per-frame allocations) and pause
/// automatically when off-screen, hidden, detached, disabled, or below full motion.
/// Light mode swaps smoothly to a luminous dawn palette.
/// </summary>
/// <remarks>
/// Uses <see cref="LiveLoop"/> because seven continuous offset swaying aurora curtains and their
/// phase-locked rim reflection cannot be expressed with ControlTheme transitions.
/// </remarks>
internal sealed class AuroraHeroBackdrop : Control
{
    public static readonly StyledProperty<IBrush?> SkyTopProperty =
        AvaloniaProperty.Register<AuroraHeroBackdrop, IBrush?>(nameof(SkyTop));

    public static readonly StyledProperty<IBrush?> SkyMidProperty =
        AvaloniaProperty.Register<AuroraHeroBackdrop, IBrush?>(nameof(SkyMid));

    public static readonly StyledProperty<IBrush?> SkyHorizonProperty =
        AvaloniaProperty.Register<AuroraHeroBackdrop, IBrush?>(nameof(SkyHorizon));

    public static readonly StyledProperty<IBrush?> AuroraPrimaryProperty =
        AvaloniaProperty.Register<AuroraHeroBackdrop, IBrush?>(nameof(AuroraPrimary));

    public static readonly StyledProperty<IBrush?> AuroraSecondaryProperty =
        AvaloniaProperty.Register<AuroraHeroBackdrop, IBrush?>(nameof(AuroraSecondary));

    public static readonly StyledProperty<IBrush?> AuroraTertiaryProperty =
        AvaloniaProperty.Register<AuroraHeroBackdrop, IBrush?>(nameof(AuroraTertiary));

    public static readonly StyledProperty<IBrush?> AuroraWarmProperty =
        AvaloniaProperty.Register<AuroraHeroBackdrop, IBrush?>(nameof(AuroraWarm));

    public static readonly StyledProperty<IBrush?> AccentBrushProperty =
        AvaloniaProperty.Register<AuroraHeroBackdrop, IBrush?>(nameof(AccentBrush));

    public static readonly StyledProperty<IBrush?> Series1BrushProperty =
        AvaloniaProperty.Register<AuroraHeroBackdrop, IBrush?>(nameof(Series1Brush));

    public static readonly StyledProperty<IBrush?> Series2BrushProperty =
        AvaloniaProperty.Register<AuroraHeroBackdrop, IBrush?>(nameof(Series2Brush));

    public static readonly StyledProperty<IBrush?> Series3BrushProperty =
        AvaloniaProperty.Register<AuroraHeroBackdrop, IBrush?>(nameof(Series3Brush));

    public static readonly StyledProperty<IBrush?> Series4BrushProperty =
        AvaloniaProperty.Register<AuroraHeroBackdrop, IBrush?>(nameof(Series4Brush));

    public static readonly StyledProperty<bool> IsAnimatedProperty =
        AvaloniaProperty.Register<AuroraHeroBackdrop, bool>(nameof(IsAnimated), true);

    public static readonly StyledProperty<double> IntensityProperty =
        AvaloniaProperty.Register<AuroraHeroBackdrop, double>(nameof(Intensity), 0.85,
            coerce: static (_, v) => double.IsNaN(v) ? 0.85 : Math.Clamp(v, 0, 1));

    /// <summary>Seven rising aurora light beams on long, offset sway periods.</summary>
    internal static readonly AuroraBeamSpec[] Beams =
    [
        new(0.13, 0.24, 0.78, -16.5, 5.2, 23.0, 0.40, 0.032, 0.44, 2),
        new(0.25, 0.22, 0.90, -10.5, 6.4, 19.0, 1.35, 0.036, 0.56, 1),
        new(0.38, 0.26, 0.98,  -4.5, 7.2, 16.5, 2.25, 0.040, 0.64, 0),
        new(0.50, 0.28, 1.04,   0.0, 6.0, 21.0, 3.10, 0.030, 0.68, 0),
        new(0.63, 0.25, 0.96,   5.2, 7.4, 17.5, 4.15, 0.038, 0.60, 1),
        new(0.76, 0.23, 0.88,  11.0, 6.0, 24.5, 5.05, 0.034, 0.52, 2),
        new(0.88, 0.22, 0.76,  16.0, 4.8, 20.5, 5.85, 0.028, 0.42, 3)
    ];

    private const double FrameSeconds = 1d / 24;
    private const int BufferWidth = 192;
    private const int BufferHeight = 120;
    private const int OpacityBuckets = 32;
    private static readonly Rect s_unitRect = new(0, 0, 1, 1);
    private static readonly Size s_bufferSize = new(BufferWidth, BufferHeight);
    private static readonly Rect s_bufferRect = new(0, 0, BufferWidth, BufferHeight);
    private static readonly RenderOptions s_lowQuality = new() { BitmapInterpolationMode = BitmapInterpolationMode.LowQuality };
    private static readonly RelativePoint s_curtainCenter = new(0.5, 0.56, RelativeUnit.Relative);
    private static readonly RelativePoint s_curtainOrigin = new(0.5, 0.62, RelativeUnit.Relative);
    private static readonly RelativeScalar s_halfRadius = new(0.5, RelativeUnit.Relative);

    private readonly LiveLoop _loop;
    private readonly ImmutableGradientStop[]?[] _veilStops = new ImmutableGradientStop[]?[4];
    private readonly ImmutableGradientStop[]?[] _coreStops = new ImmutableGradientStop[]?[4];
    private readonly IImmutableBrush?[,] _veilBuckets = new IImmutableBrush?[4, OpacityBuckets + 1];
    private readonly IImmutableBrush?[,] _coreBuckets = new IImmutableBrush?[4, OpacityBuckets + 1];
    private readonly IImmutableBrush?[] _bloomBuckets = new IImmutableBrush?[OpacityBuckets + 1];
    private ImmutableGradientStop[]? _horizonBloomStops;
    private IImmutableBrush? _skyBrush;
    private IImmutableBrush? _vignetteBrush;
    private RenderTargetBitmap? _auroraBuffer;
    private bool _bufferFailed;
    private bool _bufferDirty = true;
    private bool _renderedCompact;
    private bool _paletteBuilt;
    private bool _paletteDark;
    private double _time;
    private double _sinceDraw;
    private double _riseProgress = 1;
    private double _horizonRatio = 0.66;
    private Action<double>? _phaseListener;

    static AuroraHeroBackdrop()
    {
        IsHitTestVisibleProperty.OverrideDefaultValue<AuroraHeroBackdrop>(false);
        ClipToBoundsProperty.OverrideDefaultValue<AuroraHeroBackdrop>(true);
    }

    public AuroraHeroBackdrop()
    {
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        _loop = new LiveLoop(this, Step);
        _loop.RunningChanged += OnRunningChanged;
        ActualThemeVariantChanged += (_, _) => InvalidatePalette();
    }

    public IBrush? SkyTop { get => GetValue(SkyTopProperty); set => SetValue(SkyTopProperty, value); }
    public IBrush? SkyMid { get => GetValue(SkyMidProperty); set => SetValue(SkyMidProperty, value); }
    public IBrush? SkyHorizon { get => GetValue(SkyHorizonProperty); set => SetValue(SkyHorizonProperty, value); }
    public IBrush? AuroraPrimary { get => GetValue(AuroraPrimaryProperty); set => SetValue(AuroraPrimaryProperty, value); }
    public IBrush? AuroraSecondary { get => GetValue(AuroraSecondaryProperty); set => SetValue(AuroraSecondaryProperty, value); }
    public IBrush? AuroraTertiary { get => GetValue(AuroraTertiaryProperty); set => SetValue(AuroraTertiaryProperty, value); }
    public IBrush? AuroraWarm { get => GetValue(AuroraWarmProperty); set => SetValue(AuroraWarmProperty, value); }
    public IBrush? AccentBrush { get => GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }
    public IBrush? Series1Brush { get => GetValue(Series1BrushProperty); set => SetValue(Series1BrushProperty, value); }
    public IBrush? Series2Brush { get => GetValue(Series2BrushProperty); set => SetValue(Series2BrushProperty, value); }
    public IBrush? Series3Brush { get => GetValue(Series3BrushProperty); set => SetValue(Series3BrushProperty, value); }
    public IBrush? Series4Brush { get => GetValue(Series4BrushProperty); set => SetValue(Series4BrushProperty, value); }
    public bool IsAnimated { get => GetValue(IsAnimatedProperty); set => SetValue(IsAnimatedProperty, value); }
    public double Intensity { get => GetValue(IntensityProperty); set => SetValue(IntensityProperty, value); }

    /// <summary>The live loop driving the swaying beams (tests read it).</summary>
    internal LiveLoop Loop => _loop;

    /// <summary>Number of aurora light beams rendered.</summary>
    internal int BeamCount => Beams.Length;

    /// <summary>Current elapsed phase in seconds.</summary>
    internal double Phase => _time;

    /// <summary>Registers a phase callback so the glass rim overlay drifts in sync without a second loop.</summary>
    internal void SetPhaseListener(Action<double>? listener)
    {
        _phaseListener = listener;
        listener?.Invoke(_time);
    }

    /// <summary>Sets the entrance growth from the horizon (0 at start, 1 at full resting height).</summary>
    internal void SetRiseProgress(double progress)
    {
        var clamped = Math.Clamp(progress, 0, 1);
        if (Math.Abs(_riseProgress - clamped) > 0.01 || ((clamped == 0 || clamped == 1) && _riseProgress != clamped))
        {
            _riseProgress = clamped;
            _bufferDirty = true;
            InvalidateVisual();
        }
    }

    /// <summary>Sets the normalized vertical horizon anchor (where the glass product window meets the sky).</summary>
    internal void SetHorizonRatio(double ratio)
    {
        var clamped = Math.Clamp(ratio, 0.42, 0.86);
        if (Math.Abs(_horizonRatio - clamped) > 0.005)
        {
            _horizonRatio = clamped;
            _bufferDirty = true;
            InvalidateVisual();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        UpdateLoop();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _loop.Stop();
        _auroraBuffer?.Dispose();
        _auroraBuffer = null;
        _bufferDirty = true;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsAnimatedProperty || change.Property == IntensityProperty)
        {
            UpdateLoop();
            _bufferDirty = true;
            InvalidateVisual();
        }
        else if (change.Property == SkyTopProperty || change.Property == SkyMidProperty || change.Property == SkyHorizonProperty
                 || change.Property == AuroraPrimaryProperty || change.Property == AuroraSecondaryProperty
                 || change.Property == AuroraTertiaryProperty || change.Property == AuroraWarmProperty
                 || change.Property == AccentBrushProperty || change.Property == Series1BrushProperty
                 || change.Property == Series2BrushProperty || change.Property == Series3BrushProperty
                 || change.Property == Series4BrushProperty)
        {
            InvalidatePalette();
        }
    }

    private void UpdateLoop()
    {
        if (IsAnimated && Intensity > 0.001)
        {
            _loop.Start();
        }
        else
        {
            _loop.Stop();
        }
    }

    private void OnRunningChanged(bool running)
    {
        if (!running && ArcMotion.GetEffectiveLevel(this) != ArcMotionLevel.Full)
        {
            // Reduced/off motion freezes the seven beams at their resting angles.
            _time = 0;
            _bufferDirty = true;
            _phaseListener?.Invoke(0);
            InvalidateVisual();
        }
    }

    private bool Step(double seconds)
    {
        _sinceDraw += seconds;
        if (_sinceDraw < FrameSeconds)
        {
            return true;
        }
        _time += Math.Min(0.1, _sinceDraw);
        _sinceDraw = 0;
        _bufferDirty = true;
        _phaseListener?.Invoke(_time);
        InvalidateVisual();
        return true;
    }

    private void InvalidatePalette()
    {
        _paletteBuilt = false;
        _bufferDirty = true;
        _skyBrush = null;
        _horizonBloomStops = null;
        _vignetteBrush = null;
        Array.Clear(_veilStops);
        Array.Clear(_coreStops);
        Array.Clear(_veilBuckets);
        Array.Clear(_coreBuckets);
        Array.Clear(_bloomBuckets);
        InvalidateVisual();
    }

    private static Color ColorOf(IBrush? brush, Color fallback)
        => brush is ISolidColorBrush solid ? solid.Color : fallback;

    private void EnsurePalette()
    {
        var isDark = ActualThemeVariant == ThemeVariant.Dark;
        if (_paletteBuilt && _paletteDark == isDark)
        {
            return;
        }
        _paletteBuilt = true;
        _paletteDark = isDark;
        _bufferDirty = true;
        Array.Clear(_veilBuckets);
        Array.Clear(_coreBuckets);
        Array.Clear(_bloomBuckets);

        var skyTop = ColorOf(SkyTop, isDark ? Color.Parse("#060812") : Color.Parse("#F5F7FC"));
        var skyMid = ColorOf(SkyMid, isDark ? Color.Parse("#090F1E") : Color.Parse("#EEF2FB"));
        var skyHorizon = ColorOf(SkyHorizon, isDark ? Color.Parse("#0B1B2B") : Color.Parse("#F8EFEA"));

        _skyBrush = new ImmutableLinearGradientBrush(
        [
            new ImmutableGradientStop(0.0, skyTop),
            new ImmutableGradientStop(0.46, skyMid),
            new ImmutableGradientStop(0.76, skyHorizon),
            new ImmutableGradientStop(1.0, skyTop)
        ],
            1, null, null, GradientSpreadMethod.Pad,
            new RelativePoint(0.5, 0, RelativeUnit.Relative),
            new RelativePoint(0.5, 1, RelativeUnit.Relative));

        var accent = ColorOf(AccentBrush, isDark ? Color.Parse("#6BA3FF") : Color.Parse("#3B82F6"));
        var s1 = ColorOf(Series1Brush, isDark ? Color.Parse("#55ADFF") : Color.Parse("#1F7DCF"));
        var s2 = ColorOf(Series2Brush, isDark ? Color.Parse("#9C37BE") : Color.Parse("#7128A5"));
        var s3 = ColorOf(Series3Brush, isDark ? Color.Parse("#E66E00") : Color.Parse("#E58F00"));
        var s4 = ColorOf(Series4Brush, isDark ? Color.Parse("#00A861") : Color.Parse("#009E84"));

        // Blend authored dark-aurora / light-dawn hues with the active theme accent and series palette.
        var c0 = ArcColor.LerpOklab(ColorOf(AuroraPrimary, Color.Parse("#2EE6B8")), s4, isDark ? 0.34 : 0.28);
        var c1 = ArcColor.LerpOklab(ColorOf(AuroraSecondary, Color.Parse("#38BDF8")), ArcColor.LerpOklab(accent, s1, 0.5), isDark ? 0.42 : 0.36);
        var c2 = ArcColor.LerpOklab(ColorOf(AuroraTertiary, Color.Parse("#8B5CF6")), s2, isDark ? 0.38 : 0.32);
        var c3 = ArcColor.LerpOklab(ColorOf(AuroraWarm, isDark ? Color.Parse("#34D399") : Color.Parse("#F4A88B")), isDark ? accent : s3, isDark ? 0.26 : 0.24);

        Color[] slots = [c0, c1, c2, c3];
        for (var i = 0; i < 4; i++)
        {
            _veilStops[i] = BuildCurtainStops(slots[i], isDark ? 0.56 : 0.34);
            var coreTint = ArcColor.LerpOklab(slots[i], Colors.White, isDark ? 0.28 : 0.16);
            _coreStops[i] = BuildCurtainStops(coreTint, isDark ? 0.44 : 0.24);
        }

        var bloomCore = ArcColor.LerpOklab(c0, c1, 0.55);
        _horizonBloomStops =
        [
            new ImmutableGradientStop(0.0, ArcColor.WithOpacity(bloomCore, isDark ? 0.38 : 0.26)),
            new ImmutableGradientStop(0.38, ArcColor.WithOpacity(c1, isDark ? 0.22 : 0.15)),
            new ImmutableGradientStop(0.72, ArcColor.WithOpacity(c2, isDark ? 0.08 : 0.06)),
            new ImmutableGradientStop(1.0, ArcColor.WithOpacity(bloomCore, 0))
        ];

        var edgeColor = isDark ? Color.Parse("#04060E") : Color.Parse("#F5F7FC");
        _vignetteBrush = new ImmutableLinearGradientBrush(
        [
            new ImmutableGradientStop(0.0, ArcColor.WithOpacity(edgeColor, isDark ? 0.42 : 0.18)),
            new ImmutableGradientStop(0.24, ArcColor.WithOpacity(edgeColor, 0)),
            new ImmutableGradientStop(0.82, ArcColor.WithOpacity(edgeColor, 0)),
            new ImmutableGradientStop(1.0, ArcColor.WithOpacity(edgeColor, isDark ? 0.55 : 0.24))
        ],
            1, null, null, GradientSpreadMethod.Pad,
            new RelativePoint(0.5, 0, RelativeUnit.Relative),
            new RelativePoint(0.5, 1, RelativeUnit.Relative));
    }

    private static ImmutableGradientStop[] BuildCurtainStops(Color color, double peakAlpha)
    {
        // Smoothstep radial falloff stretched vertically into a luminous feathered aurora curtain.
        var stops = new ImmutableGradientStop[8];
        for (var i = 0; i < stops.Length; i++)
        {
            var t = i / (double)(stops.Length - 1);
            var falloff = 1.0 - t * t * (3.0 - 2.0 * t);
            stops[i] = new ImmutableGradientStop(t, ArcColor.WithOpacity(color, peakAlpha * falloff));
        }
        return stops;
    }

    private static int QuantizeOpacity(double opacity)
        => Math.Clamp((int)Math.Round(opacity * OpacityBuckets), 0, OpacityBuckets);

    private IImmutableBrush? GetBloomBrush(double opacity)
    {
        if (_horizonBloomStops is null)
        {
            return null;
        }
        var bucket = QuantizeOpacity(opacity);
        if (bucket == 0)
        {
            return null;
        }
        return _bloomBuckets[bucket] ??= new ImmutableRadialGradientBrush(
            _horizonBloomStops,
            bucket / (double)OpacityBuckets,
            null,
            null,
            GradientSpreadMethod.Pad,
            RelativePoint.Center,
            RelativePoint.Center,
            s_halfRadius,
            s_halfRadius);
    }

    private static IImmutableBrush? GetCurtainBrush(
        ImmutableGradientStop[]?[] stopsBySlot,
        IImmutableBrush?[,] buckets,
        int slot,
        double opacity)
    {
        var stops = stopsBySlot[slot];
        if (stops is null)
        {
            return null;
        }
        var bucket = QuantizeOpacity(opacity);
        if (bucket == 0)
        {
            return null;
        }
        return buckets[slot, bucket] ??= new ImmutableRadialGradientBrush(
            stops,
            bucket / (double)OpacityBuckets,
            null,
            null,
            GradientSpreadMethod.Pad,
            s_curtainCenter,
            s_curtainOrigin,
            s_halfRadius,
            s_halfRadius);
    }

    private void DrawAurora(DrawingContext context, Size size, bool isCompact)
    {
        var bounds = new Rect(size);
        if (_skyBrush is not null)
        {
            context.FillRectangle(_skyBrush, bounds);
        }

        var intensity = Math.Clamp(Intensity, 0, 1);
        var rise = Math.Clamp(_riseProgress, 0, 1);
        if (intensity > 0.001 && rise > 0.001)
        {
            var horizonY = size.Height * _horizonRatio;
            var heightScale = 0.32 + 0.68 * rise;
            var beamHeightBase = size.Height * (isCompact ? 0.68 : 0.84) * heightScale;
            var groupOpacity = intensity * rise;

            // Horizon atmospheric pool behind the headline and above the glass product window.
            if (GetBloomBrush(groupOpacity) is { } bloomBrush)
            {
                var bloomW = size.Width * 1.15;
                var bloomH = size.Height * (0.48 * heightScale);
                var bloomDrift = Math.Sin(_time * 0.24) * size.Width * 0.04;
                var bloomMatrix = Matrix.CreateScale(bloomW, bloomH)
                    * Matrix.CreateTranslation((size.Width - bloomW) * 0.5 + bloomDrift, horizonY - bloomH * 0.56);
                using (context.PushTransform(bloomMatrix))
                {
                    context.FillRectangle(bloomBrush, s_unitRect);
                }
            }

            // Seven swaying aurora light curtains rising from the horizon (opacity baked into cached brushes, zero SaveLayers).
            for (var i = 0; i < Beams.Length; i++)
            {
                var beam = Beams[i];
                var omega = 2.0 * Math.PI / beam.PeriodSeconds;
                var sway = Math.Sin(_time * omega + beam.PhaseOffset);
                var breath = Math.Cos(_time * omega * 0.68 + beam.PhaseOffset * 1.3);
                var angleRad = (beam.BaseAngleDeg + beam.SwayDeg * sway) * (Math.PI / 180.0);
                var cx = size.Width * (beam.AnchorX + beam.DriftFraction * sway);
                var baseY = horizonY + size.Height * 0.14 - size.Height * 0.03 * breath;
                var beamW = size.Width * beam.WidthFraction * (1.0 + 0.12 * breath);
                var beamH = beamHeightBase * beam.HeightFraction * (1.0 + 0.08 * breath);
                var alpha = Math.Clamp(beam.Opacity * (0.86 + 0.14 * breath), 0, 1) * groupOpacity;

                if (GetCurtainBrush(_veilStops, _veilBuckets, beam.PaletteSlot, alpha) is { } veil)
                {
                    // Pivot at bottom-center (0.5, 1.0) on the horizon, scale into curtain, sway, then place.
                    var veilMatrix = Matrix.CreateTranslation(-0.5, -1.0)
                        * Matrix.CreateScale(beamW, beamH)
                        * Matrix.CreateRotation(angleRad)
                        * Matrix.CreateTranslation(cx, baseY);
                    using (context.PushTransform(veilMatrix))
                    {
                        context.FillRectangle(veil, s_unitRect);
                    }
                }

                if (GetCurtainBrush(_coreStops, _coreBuckets, beam.PaletteSlot, alpha * 0.85) is { } core)
                {
                    var coreMatrix = Matrix.CreateTranslation(-0.5, -1.0)
                        * Matrix.CreateScale(beamW * 0.36, beamH * 0.90)
                        * Matrix.CreateRotation(angleRad * 0.92)
                        * Matrix.CreateTranslation(cx + beamW * 0.04 * sway, baseY);
                    using (context.PushTransform(coreMatrix))
                    {
                        context.FillRectangle(core, s_unitRect);
                    }
                }
            }
        }

        if (_vignetteBrush is not null)
        {
            context.FillRectangle(_vignetteBrush, bounds);
        }
    }

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }
        EnsurePalette();
        var bounds = new Rect(size);
        var isCompact = size.Width < 760;

        if (!_bufferFailed)
        {
            try
            {
                if (_auroraBuffer is null)
                {
                    _auroraBuffer = new RenderTargetBitmap(new PixelSize(BufferWidth, BufferHeight), new Vector(96, 96));
                    _bufferDirty = true;
                }
                if (_bufferDirty || _renderedCompact != isCompact)
                {
                    using (var bufferContext = _auroraBuffer.CreateDrawingContext())
                    {
                        DrawAurora(bufferContext, s_bufferSize, isCompact);
                    }
                    _bufferDirty = false;
                    _renderedCompact = isCompact;
                }
                using (context.PushRenderOptions(s_lowQuality))
                {
                    context.DrawImage(_auroraBuffer, s_bufferRect, bounds);
                }
            }
            catch (Exception)
            {
                _auroraBuffer?.Dispose();
                _auroraBuffer = null;
                _bufferFailed = true;
                DrawAurora(context, size, isCompact);
            }
        }
        else
        {
            DrawAurora(context, size, isCompact);
        }

        // Subtle atmospheric film grain (direct DrawImage tiling: zero TileBrush offscreen surface allocation).
        var grainAmount = _paletteDark ? 0.16 : 0.09;
        HeroGrain.Draw(context, bounds, grainAmount);
    }
}

/// <summary>
/// Specular rim-light catch overlaid on the frosted glass bezel of the <see cref="AuroraHero"/> product window.
/// Draws a crisp drifting highlight along the top rounded rim, soft aurora glass caustics falling onto the top chrome,
/// and subtle vertical edge highlights — phase-locked to <see cref="AuroraHeroBackdrop"/> with zero per-frame allocations.
/// </summary>
internal sealed class AuroraGlassRimOverlay : Control
{
    public static readonly StyledProperty<IBrush?> RimBaseBrushProperty =
        AvaloniaProperty.Register<AuroraGlassRimOverlay, IBrush?>(nameof(RimBaseBrush));

    public static readonly StyledProperty<IBrush?> RimPeakBrushProperty =
        AvaloniaProperty.Register<AuroraGlassRimOverlay, IBrush?>(nameof(RimPeakBrush));

    public static readonly StyledProperty<IBrush?> AccentBrushProperty =
        AvaloniaProperty.Register<AuroraGlassRimOverlay, IBrush?>(nameof(AccentBrush));

    public static readonly StyledProperty<IBrush?> Series1BrushProperty =
        AvaloniaProperty.Register<AuroraGlassRimOverlay, IBrush?>(nameof(Series1Brush));

    public static readonly StyledProperty<CornerRadius> CornerRadiusProperty =
        AvaloniaProperty.Register<AuroraGlassRimOverlay, CornerRadius>(nameof(CornerRadius), new CornerRadius(20));

    public static readonly StyledProperty<double> IntensityProperty =
        AvaloniaProperty.Register<AuroraGlassRimOverlay, double>(nameof(Intensity), 0.85);

    private static readonly Rect s_unitRect = new(0, 0, 1, 1);

    private IImmutableBrush? _rimBaseLine;
    private IImmutableBrush? _rimPeakLine;
    private IImmutableBrush? _topCaustic;
    private IImmutableBrush? _sideEdgeBrush;
    private bool _brushesBuilt;
    private bool _brushesDark;
    private double _phase;

    static AuroraGlassRimOverlay()
    {
        IsHitTestVisibleProperty.OverrideDefaultValue<AuroraGlassRimOverlay>(false);
        AffectsRender<AuroraGlassRimOverlay>(CornerRadiusProperty, IntensityProperty);
    }

    public AuroraGlassRimOverlay()
    {
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        ActualThemeVariantChanged += (_, _) => InvalidateBrushes();
    }

    public IBrush? RimBaseBrush { get => GetValue(RimBaseBrushProperty); set => SetValue(RimBaseBrushProperty, value); }
    public IBrush? RimPeakBrush { get => GetValue(RimPeakBrushProperty); set => SetValue(RimPeakBrushProperty, value); }
    public IBrush? AccentBrush { get => GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }
    public IBrush? Series1Brush { get => GetValue(Series1BrushProperty); set => SetValue(Series1BrushProperty, value); }
    public CornerRadius CornerRadius { get => GetValue(CornerRadiusProperty); set => SetValue(CornerRadiusProperty, value); }
    public double Intensity { get => GetValue(IntensityProperty); set => SetValue(IntensityProperty, value); }

    /// <summary>Updates the rim drift phase from the backdrop's shared <see cref="LiveLoop"/>.</summary>
    internal void SetPhase(double seconds)
    {
        _phase = seconds;
        InvalidateVisual();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == RimBaseBrushProperty || change.Property == RimPeakBrushProperty
            || change.Property == AccentBrushProperty || change.Property == Series1BrushProperty
            || change.Property == IntensityProperty)
        {
            InvalidateBrushes();
        }
    }

    private void InvalidateBrushes()
    {
        _brushesBuilt = false;
        _rimBaseLine = null;
        _rimPeakLine = null;
        _topCaustic = null;
        _sideEdgeBrush = null;
        InvalidateVisual();
    }

    private static Color ColorOf(IBrush? brush, Color fallback)
        => brush is ISolidColorBrush solid ? solid.Color : fallback;

    private void EnsureBrushes()
    {
        var isDark = ActualThemeVariant == ThemeVariant.Dark;
        if (_brushesBuilt && _brushesDark == isDark)
        {
            return;
        }
        _brushesBuilt = true;
        _brushesDark = isDark;

        var rimBase = ColorOf(RimBaseBrush, isDark ? Oklch.WithAlpha(Colors.White, 0.25) : Oklch.WithAlpha(Colors.White, 0.8));
        var rimPeak = ColorOf(RimPeakBrush, Colors.White);
        var accent = ColorOf(AccentBrush, isDark ? Color.Parse("#6BA3FF") : Color.Parse("#3B82F6"));
        var series1 = ColorOf(Series1Brush, isDark ? Color.Parse("#55ADFF") : Color.Parse("#1F7DCF"));
        var auroraRim = ArcColor.LerpOklab(rimPeak, ArcColor.LerpOklab(accent, series1, 0.5), isDark ? 0.38 : 0.26);

        _rimBaseLine = new ImmutableLinearGradientBrush(
        [
            new ImmutableGradientStop(0.0, ArcColor.WithOpacity(rimBase, 0)),
            new ImmutableGradientStop(0.14, rimBase),
            new ImmutableGradientStop(0.50, ArcColor.WithOpacity(rimPeak, isDark ? 0.52 : 0.88)),
            new ImmutableGradientStop(0.86, rimBase),
            new ImmutableGradientStop(1.0, ArcColor.WithOpacity(rimBase, 0))
        ],
            1, null, null, GradientSpreadMethod.Pad,
            new RelativePoint(0, 0.5, RelativeUnit.Relative),
            new RelativePoint(1, 0.5, RelativeUnit.Relative));

        var causticOpacity = 0.45 + 0.55 * Math.Clamp(Intensity, 0, 1);

        _rimPeakLine = new ImmutableLinearGradientBrush(
        [
            new ImmutableGradientStop(0.0, ArcColor.WithOpacity(auroraRim, 0)),
            new ImmutableGradientStop(0.28, ArcColor.WithOpacity(auroraRim, isDark ? 0.62 : 0.50)),
            new ImmutableGradientStop(0.50, ArcColor.WithOpacity(rimPeak, isDark ? 0.96 : 0.95)),
            new ImmutableGradientStop(0.72, ArcColor.WithOpacity(auroraRim, isDark ? 0.62 : 0.50)),
            new ImmutableGradientStop(1.0, ArcColor.WithOpacity(auroraRim, 0))
        ],
            causticOpacity, null, null, GradientSpreadMethod.Pad,
            new RelativePoint(0, 0.5, RelativeUnit.Relative),
            new RelativePoint(1, 0.5, RelativeUnit.Relative));

        _topCaustic = new ImmutableRadialGradientBrush(
        [
            new ImmutableGradientStop(0.0, ArcColor.WithOpacity(auroraRim, isDark ? 0.24 : 0.18)),
            new ImmutableGradientStop(0.45, ArcColor.WithOpacity(accent, isDark ? 0.10 : 0.08)),
            new ImmutableGradientStop(1.0, ArcColor.WithOpacity(auroraRim, 0))
        ],
            causticOpacity, null, null, GradientSpreadMethod.Pad,
            new RelativePoint(0.5, 0.0, RelativeUnit.Relative),
            new RelativePoint(0.5, 0.0, RelativeUnit.Relative),
            new RelativeScalar(0.5, RelativeUnit.Relative),
            new RelativeScalar(0.95, RelativeUnit.Relative));

        _sideEdgeBrush = new ImmutableLinearGradientBrush(
        [
            new ImmutableGradientStop(0.0, ArcColor.WithOpacity(auroraRim, isDark ? 0.42 : 0.55)),
            new ImmutableGradientStop(0.32, ArcColor.WithOpacity(rimBase, isDark ? 0.20 : 0.30)),
            new ImmutableGradientStop(0.75, ArcColor.WithOpacity(rimBase, 0))
        ],
            1, null, null, GradientSpreadMethod.Pad,
            new RelativePoint(0.5, 0, RelativeUnit.Relative),
            new RelativePoint(0.5, 1, RelativeUnit.Relative));
    }

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        if (size.Width <= 4 || size.Height <= 4)
        {
            return;
        }
        EnsureBrushes();
        var intensity = Math.Clamp(Intensity, 0, 1);
        var clipBounds = new Rect(0, 0, size.Width, Math.Min(size.Height, 264));
        var radius = CornerRadius;

        using (context.PushClip(new RoundedRect(clipBounds, radius.TopLeft, radius.TopRight, 0, 0)))
        {
            // Resting hairline luminous catch across the top bezel edge.
            if (_rimBaseLine is not null)
            {
                context.FillRectangle(_rimBaseLine, new Rect(0, 0, size.Width, 1.5));
            }

            // Left and right subtle glass bevel rim reflections fading downward.
            if (_sideEdgeBrush is not null)
            {
                var sideHeight = Math.Min(size.Height, 260);
                context.FillRectangle(_sideEdgeBrush, new Rect(0, 0, 1.25, sideHeight));
                context.FillRectangle(_sideEdgeBrush, new Rect(size.Width - 1.25, 0, 1.25, sideHeight));
            }

            if (intensity <= 0.001)
            {
                return;
            }

            // Drifting specular rim highlight + soft downward glass caustic catching the aurora above.
            var drift = Math.Sin(_phase * 0.31) * 0.24 + Math.Sin(_phase * 0.17 + 1.1) * 0.08;
            var centerX = size.Width * (0.5 + drift);

            if (_topCaustic is not null)
            {
                var causticW = Math.Max(220, size.Width * 0.56);
                var causticH = 44.0;
                var causticMatrix = Matrix.CreateScale(causticW, causticH)
                    * Matrix.CreateTranslation(centerX - causticW * 0.5, 0);
                using (context.PushTransform(causticMatrix))
                {
                    context.FillRectangle(_topCaustic, s_unitRect);
                }
            }

            if (_rimPeakLine is not null)
            {
                var peakW = Math.Max(180, size.Width * 0.44);
                var peakMatrix = Matrix.CreateScale(peakW, 2.0)
                    * Matrix.CreateTranslation(centerX - peakW * 0.5, 0);
                using (context.PushTransform(peakMatrix))
                {
                    context.FillRectangle(_rimPeakLine, s_unitRect);
                }
            }
        }
    }
}
