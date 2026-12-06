using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Avalonia.Rendering;

namespace TKCode.Arc;

public partial class LensRange
{
    internal void OnSurfaceArranged(LensRangeSurface surface)
    {
        var hasWidth = surface.SurfaceWidth > 1.0 && surface.TrackWidth > 1.0;
        var firstPrime = !_primed && hasWidth;
        if (firstPrime)
        {
            _primed = true;
            SyncSurfaceTexts(instant: true);
            SnapMotionToTargets();
        }
        else if (hasWidth)
        {
            EvaluateFusionTarget(instant: !CanAnimate);
            if (CanAnimate && IsAnySpringMoving())
            {
                _loop.Start();
            }
        }
        PushVisualStateToSurface();
    }

    private void PushVisualStateToSurface()
    {
        if (_surface is not { } surface)
        {
            return;
        }
        var restH = surface.ThumbRestHeight;
        var dragH = surface.ThumbDragHeight;
        var baseW = surface.ThumbWidth;
        var range = Math.Max(0.001, LensStrengthDrag - LensStrengthRest);
        if (surface.Thumbs.Count >= 2)
        {
            for (var i = 0; i < 2; i++)
            {
                var t = Math.Clamp((_lensStrength[i].Value - LensStrengthRest) / range, 0.0, 1.0);
                var w = baseW + 1.5 * t;
                var h = restH + (dragH - restH) * t;
                var px = surface.ToPixel(_thumbPos[i].Value);
                surface.Thumbs[i].UpdateVisual(px - LensRangeSurface.ThumbSlotWidth * 0.5, w, h);
            }
        }
        surface.UpdatePresetVisualStates(this);
        surface.InvalidateVisual();
    }

    private void SyncSurfaceTexts(bool instant)
    {
        if (_surface is not { } surface)
        {
            return;
        }
        surface.UpdateBubbleTexts(FormatValue(_values[0]), FormatValue(_values[1]), FormatFusedRange(), instant);
    }

    private void SyncSurfacePresets()
    {
        if (_surface is not { } surface)
        {
            return;
        }
        surface.RebuildPresets(_resolvedPresets);
        PushVisualStateToSurface();
    }
}

/// <summary>
/// The custom-drawn scale, floating fusing value bubbles, magnetic preset stop dots, focusable thumbs, and clickable
/// preset buttons of a <see cref="LensRange"/>. All per-frame drawing uses cached brush lookup tables, cached
/// <see cref="TextLayout"/> instances, and a static sheared pointer geometry so dragging allocates zero heap memory.
/// </summary>
internal sealed class LensRangeSurface : Control, ICustomHitTest
{
    /// <summary>Fixed layout slot width for each <see cref="LensRangeThumb"/> so hover/drag swelling never relayouts.</summary>
    internal const double ThumbSlotWidth = 14.0;

    private const double TrackInset = 10.0;
    private const double BubbleTopY = 2.0;
    private const double TailHalfWidth = 4.5;
    private const double TailHeight = 5.0;
    private const double MaxTailLean = 14.0;
    private const double PresetLabelMinGap = 8.0;
    private const double TargetTickSpacingPx = 7.0;
    private const int LutSteps = 16;

    // One cached unit pointer tail per surface, sheared via Matrix per frame for zero-allocation leaning tails.
    private StreamGeometry? _tailGeometry;

    public static readonly StyledProperty<IBrush?> DefaultAccentBrushProperty =
        AvaloniaProperty.Register<LensRangeSurface, IBrush?>(nameof(DefaultAccentBrush));

    public static readonly StyledProperty<IBrush?> AccentBrushProperty =
        AvaloniaProperty.Register<LensRangeSurface, IBrush?>(nameof(AccentBrush));

    public static readonly StyledProperty<IBrush?> TickBrushProperty =
        AvaloniaProperty.Register<LensRangeSurface, IBrush?>(nameof(TickBrush));

    public static readonly StyledProperty<IBrush?> MajorTickBrushProperty =
        AvaloniaProperty.Register<LensRangeSurface, IBrush?>(nameof(MajorTickBrush));

    public static readonly StyledProperty<IBrush?> ThumbBrushProperty =
        AvaloniaProperty.Register<LensRangeSurface, IBrush?>(nameof(ThumbBrush));

    public static readonly StyledProperty<IBrush?> ThumbBorderBrushProperty =
        AvaloniaProperty.Register<LensRangeSurface, IBrush?>(nameof(ThumbBorderBrush));

    public static readonly StyledProperty<BoxShadows> ThumbShadowProperty =
        AvaloniaProperty.Register<LensRangeSurface, BoxShadows>(nameof(ThumbShadow));

    public static readonly StyledProperty<IBrush?> RingBrushProperty =
        AvaloniaProperty.Register<LensRangeSurface, IBrush?>(nameof(RingBrush));

    public static readonly StyledProperty<IBrush?> BubbleBackgroundProperty =
        AvaloniaProperty.Register<LensRangeSurface, IBrush?>(nameof(BubbleBackground));

    public static readonly StyledProperty<IBrush?> BubbleForegroundProperty =
        AvaloniaProperty.Register<LensRangeSurface, IBrush?>(nameof(BubbleForeground));

    public static readonly StyledProperty<IBrush?> BubbleBorderBrushProperty =
        AvaloniaProperty.Register<LensRangeSurface, IBrush?>(nameof(BubbleBorderBrush));

    public static readonly StyledProperty<BoxShadows> BubbleShadowProperty =
        AvaloniaProperty.Register<LensRangeSurface, BoxShadows>(nameof(BubbleShadow));

    public static readonly StyledProperty<IBrush?> PresetDotBrushProperty =
        AvaloniaProperty.Register<LensRangeSurface, IBrush?>(nameof(PresetDotBrush));

    public static readonly StyledProperty<IBrush?> PresetLabelBrushProperty =
        AvaloniaProperty.Register<LensRangeSurface, IBrush?>(nameof(PresetLabelBrush));

    public static readonly StyledProperty<IBrush?> PresetLabelHoverBrushProperty =
        AvaloniaProperty.Register<LensRangeSurface, IBrush?>(nameof(PresetLabelHoverBrush));

    public static readonly StyledProperty<IBrush?> PresetLabelActiveBrushProperty =
        AvaloniaProperty.Register<LensRangeSurface, IBrush?>(nameof(PresetLabelActiveBrush));

    public static readonly StyledProperty<CornerRadius> PillRadiusProperty =
        AvaloniaProperty.Register<LensRangeSurface, CornerRadius>(nameof(PillRadius));

    public static readonly StyledProperty<CornerRadius> FocusRingRadiusProperty =
        AvaloniaProperty.Register<LensRangeSurface, CornerRadius>(nameof(FocusRingRadius));

    public static readonly StyledProperty<FontFamily> BubbleFontFamilyProperty =
        AvaloniaProperty.Register<LensRangeSurface, FontFamily>(nameof(BubbleFontFamily), FontFamily.Default);

    public static readonly StyledProperty<double> BubbleFontSizeProperty =
        AvaloniaProperty.Register<LensRangeSurface, double>(nameof(BubbleFontSize), 12.0);

    public static readonly StyledProperty<double> PresetFontSizeProperty =
        AvaloniaProperty.Register<LensRangeSurface, double>(nameof(PresetFontSize), 12.0);

    public static readonly StyledProperty<double> BubbleHeightProperty =
        AvaloniaProperty.Register<LensRangeSurface, double>(nameof(BubbleHeight), 26.0);

    public static readonly StyledProperty<double> BubbleLaneHeightProperty =
        AvaloniaProperty.Register<LensRangeSurface, double>(nameof(BubbleLaneHeight), 36.0);

    public static readonly StyledProperty<double> BubbleHorizontalPaddingProperty =
        AvaloniaProperty.Register<LensRangeSurface, double>(nameof(BubbleHorizontalPadding), 9.0);

    public static readonly StyledProperty<double> ScaleHeightProperty =
        AvaloniaProperty.Register<LensRangeSurface, double>(nameof(ScaleHeight), 44.0);

    public static readonly StyledProperty<double> MinorTickHeightProperty =
        AvaloniaProperty.Register<LensRangeSurface, double>(nameof(MinorTickHeight), 11.0);

    public static readonly StyledProperty<double> MajorTickHeightProperty =
        AvaloniaProperty.Register<LensRangeSurface, double>(nameof(MajorTickHeight), 16.0);

    public static readonly StyledProperty<double> MagnifiedTickHeightProperty =
        AvaloniaProperty.Register<LensRangeSurface, double>(nameof(MagnifiedTickHeight), 36.0);

    public static readonly StyledProperty<double> TickWidthProperty =
        AvaloniaProperty.Register<LensRangeSurface, double>(nameof(TickWidth), 1.5);

    public static readonly StyledProperty<double> ThumbWidthProperty =
        AvaloniaProperty.Register<LensRangeSurface, double>(nameof(ThumbWidth), 7.0);

    public static readonly StyledProperty<double> ThumbRestHeightProperty =
        AvaloniaProperty.Register<LensRangeSurface, double>(nameof(ThumbRestHeight), 28.0);

    public static readonly StyledProperty<double> ThumbDragHeightProperty =
        AvaloniaProperty.Register<LensRangeSurface, double>(nameof(ThumbDragHeight), 38.0);

    public static readonly StyledProperty<double> PresetStopDiameterProperty =
        AvaloniaProperty.Register<LensRangeSurface, double>(nameof(PresetStopDiameter), 5.0);

    public static readonly StyledProperty<double> PresetRowHeightProperty =
        AvaloniaProperty.Register<LensRangeSurface, double>(nameof(PresetRowHeight), 24.0);

    public static readonly StyledProperty<double> PresetRowTopGapProperty =
        AvaloniaProperty.Register<LensRangeSurface, double>(nameof(PresetRowTopGap), 10.0);

    public IBrush? DefaultAccentBrush { get => GetValue(DefaultAccentBrushProperty); set => SetValue(DefaultAccentBrushProperty, value); }
    public IBrush? AccentBrush { get => GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }
    public IBrush? TickBrush { get => GetValue(TickBrushProperty); set => SetValue(TickBrushProperty, value); }
    public IBrush? MajorTickBrush { get => GetValue(MajorTickBrushProperty); set => SetValue(MajorTickBrushProperty, value); }
    public IBrush? ThumbBrush { get => GetValue(ThumbBrushProperty); set => SetValue(ThumbBrushProperty, value); }
    public IBrush? ThumbBorderBrush { get => GetValue(ThumbBorderBrushProperty); set => SetValue(ThumbBorderBrushProperty, value); }
    public BoxShadows ThumbShadow { get => GetValue(ThumbShadowProperty); set => SetValue(ThumbShadowProperty, value); }
    public IBrush? RingBrush { get => GetValue(RingBrushProperty); set => SetValue(RingBrushProperty, value); }
    public IBrush? BubbleBackground { get => GetValue(BubbleBackgroundProperty); set => SetValue(BubbleBackgroundProperty, value); }
    public IBrush? BubbleForeground { get => GetValue(BubbleForegroundProperty); set => SetValue(BubbleForegroundProperty, value); }
    public IBrush? BubbleBorderBrush { get => GetValue(BubbleBorderBrushProperty); set => SetValue(BubbleBorderBrushProperty, value); }
    public BoxShadows BubbleShadow { get => GetValue(BubbleShadowProperty); set => SetValue(BubbleShadowProperty, value); }
    public IBrush? PresetDotBrush { get => GetValue(PresetDotBrushProperty); set => SetValue(PresetDotBrushProperty, value); }
    public IBrush? PresetLabelBrush { get => GetValue(PresetLabelBrushProperty); set => SetValue(PresetLabelBrushProperty, value); }
    public IBrush? PresetLabelHoverBrush { get => GetValue(PresetLabelHoverBrushProperty); set => SetValue(PresetLabelHoverBrushProperty, value); }
    public IBrush? PresetLabelActiveBrush { get => GetValue(PresetLabelActiveBrushProperty); set => SetValue(PresetLabelActiveBrushProperty, value); }
    public CornerRadius PillRadius { get => GetValue(PillRadiusProperty); set => SetValue(PillRadiusProperty, value); }
    public CornerRadius FocusRingRadius { get => GetValue(FocusRingRadiusProperty); set => SetValue(FocusRingRadiusProperty, value); }
    public FontFamily BubbleFontFamily { get => GetValue(BubbleFontFamilyProperty); set => SetValue(BubbleFontFamilyProperty, value); }
    public double BubbleFontSize { get => GetValue(BubbleFontSizeProperty); set => SetValue(BubbleFontSizeProperty, value); }
    public double PresetFontSize { get => GetValue(PresetFontSizeProperty); set => SetValue(PresetFontSizeProperty, value); }
    public double BubbleHeight { get => GetValue(BubbleHeightProperty); set => SetValue(BubbleHeightProperty, value); }
    public double BubbleLaneHeight { get => GetValue(BubbleLaneHeightProperty); set => SetValue(BubbleLaneHeightProperty, value); }
    public double BubbleHorizontalPadding { get => GetValue(BubbleHorizontalPaddingProperty); set => SetValue(BubbleHorizontalPaddingProperty, value); }
    public double ScaleHeight { get => GetValue(ScaleHeightProperty); set => SetValue(ScaleHeightProperty, value); }
    public double MinorTickHeight { get => GetValue(MinorTickHeightProperty); set => SetValue(MinorTickHeightProperty, value); }
    public double MajorTickHeight { get => GetValue(MajorTickHeightProperty); set => SetValue(MajorTickHeightProperty, value); }
    public double MagnifiedTickHeight { get => GetValue(MagnifiedTickHeightProperty); set => SetValue(MagnifiedTickHeightProperty, value); }
    public double TickWidth { get => GetValue(TickWidthProperty); set => SetValue(TickWidthProperty, value); }
    public double ThumbWidth { get => GetValue(ThumbWidthProperty); set => SetValue(ThumbWidthProperty, value); }
    public double ThumbRestHeight { get => GetValue(ThumbRestHeightProperty); set => SetValue(ThumbRestHeightProperty, value); }
    public double ThumbDragHeight { get => GetValue(ThumbDragHeightProperty); set => SetValue(ThumbDragHeightProperty, value); }
    public double PresetStopDiameter { get => GetValue(PresetStopDiameterProperty); set => SetValue(PresetStopDiameterProperty, value); }
    public double PresetRowHeight { get => GetValue(PresetRowHeightProperty); set => SetValue(PresetRowHeightProperty, value); }
    public double PresetRowTopGap { get => GetValue(PresetRowTopGapProperty); set => SetValue(PresetRowTopGapProperty, value); }

    private readonly List<LensRangeThumb> _thumbs = new(2);
    private readonly List<LensRangePresetButton> _presetButtons = new();
    private readonly IBrush?[] _minorNeutralLut = new IBrush?[LutSteps];
    private readonly IBrush?[] _majorNeutralLut = new IBrush?[LutSteps];
    private readonly IBrush?[] _accentLut = new IBrush?[LutSteps];
    private LensRange? _owner;
    private Size _size;
    private bool _brushesDirty = true;
    private IBrush? _accentHaloBrush;
    private IBrush? _presetInRangeBrush;
    private IPen? _bubbleBorderPen;
    private string _minText = string.Empty;
    private string _maxText = string.Empty;
    private string _fusedText = string.Empty;
    private TextLayout? _minLayout;
    private TextLayout? _maxLayout;
    private TextLayout? _fusedLayout;
    private bool _bubbleLayoutsDirty = true;

    static LensRangeSurface()
    {
        ClipToBoundsProperty.OverrideDefaultValue<LensRangeSurface>(false);
        AffectsMeasure<LensRangeSurface>(BubbleLaneHeightProperty, ScaleHeightProperty, PresetRowHeightProperty, PresetRowTopGapProperty);
        AffectsRender<LensRangeSurface>(
            DefaultAccentBrushProperty, AccentBrushProperty, TickBrushProperty, MajorTickBrushProperty,
            BubbleBackgroundProperty, BubbleForegroundProperty, BubbleBorderBrushProperty, BubbleShadowProperty,
            PresetDotBrushProperty, PillRadiusProperty, BubbleHeightProperty, BubbleHorizontalPaddingProperty,
            MinorTickHeightProperty, MajorTickHeightProperty, MagnifiedTickHeightProperty, TickWidthProperty,
            PresetStopDiameterProperty);
    }

    private static StreamGeometry BuildTailGeometry()
    {
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(-TailHalfWidth, -1.0), true);
            ctx.LineTo(new Point(TailHalfWidth, -1.0));
            ctx.LineTo(new Point(0.0, TailHeight));
            ctx.EndFigure(true);
        }
        return geometry;
    }

    internal IReadOnlyList<LensRangeThumb> Thumbs => _thumbs;

    internal IReadOnlyList<LensRangePresetButton> PresetButtons => _presetButtons;

    internal IBrush? EffectiveAccentBrush => AccentBrush ?? DefaultAccentBrush;

    internal double SurfaceWidth => _size.Width > 0.0 ? _size.Width : Bounds.Width;

    internal double TrackLeft => TrackInset;

    internal double TrackWidth => Math.Max(1.0, _size.Width - 2.0 * TrackInset);

    internal double ScaleBottomY => BubbleLaneHeight + ScaleHeight - 4.0;

    internal double PresetStopCenterY => ScaleBottomY + 7.0;

    internal int TickCount => _size.Width <= 2.0 ? 0 : Math.Max(15, (int)Math.Round(TrackWidth / TargetTickSpacingPx) + 1);

    internal double ToPixel(double position) => TrackLeft + (position / SliderMath.Span) * TrackWidth;

    internal double ToPosition(double pixelX) => ((pixelX - TrackLeft) / TrackWidth) * SliderMath.Span;

    internal void Attach(LensRange owner)
    {
        _owner = owner;
        if (_thumbs.Count == 0)
        {
            for (var i = 0; i < 2; i++)
            {
                var thumb = new LensRangeThumb(owner, i);
                _thumbs.Add(thumb);
                LogicalChildren.Add(thumb);
                VisualChildren.Add(thumb);
            }
        }
        ApplyChildStyles();
        InvalidateMeasure();
        InvalidateVisual();
    }

    internal void Detach()
    {
        ReleaseCachedTextLayouts();
        for (var i = 0; i < _presetButtons.Count; i++)
        {
            var btn = _presetButtons[i];
            btn.ReleaseCachedLayouts();
            VisualChildren.Remove(btn);
            LogicalChildren.Remove(btn);
        }
        _presetButtons.Clear();
        for (var i = 0; i < _thumbs.Count; i++)
        {
            VisualChildren.Remove(_thumbs[i]);
            LogicalChildren.Remove(_thumbs[i]);
        }
        _thumbs.Clear();
        _owner = null;
    }

    internal void ReleaseCachedTextLayouts()
    {
        _minLayout?.Dispose();
        _minLayout = null;
        _maxLayout?.Dispose();
        _maxLayout = null;
        _fusedLayout?.Dispose();
        _fusedLayout = null;
        _bubbleLayoutsDirty = true;
        for (var i = 0; i < _presetButtons.Count; i++)
        {
            _presetButtons[i].ReleaseCachedLayouts();
        }
    }

    internal void UpdateBubbleTexts(string minText, string maxText, string fusedText, bool instant)
    {
        var changed = false;
        if (!string.Equals(_minText, minText, StringComparison.Ordinal))
        {
            _minText = minText;
            _minLayout?.Dispose();
            _minLayout = null;
            changed = true;
        }
        if (!string.Equals(_maxText, maxText, StringComparison.Ordinal))
        {
            _maxText = maxText;
            _maxLayout?.Dispose();
            _maxLayout = null;
            changed = true;
        }
        if (!string.Equals(_fusedText, fusedText, StringComparison.Ordinal))
        {
            _fusedText = fusedText;
            _fusedLayout?.Dispose();
            _fusedLayout = null;
            changed = true;
        }
        if (changed || _bubbleLayoutsDirty)
        {
            EnsureBubbleLayouts();
            var pad = BubbleHorizontalPadding * 2.0;
            var minW = Math.Max(BubbleHeight, (_minLayout?.WidthIncludingTrailingWhitespace ?? 0.0) + pad);
            var maxW = Math.Max(BubbleHeight, (_maxLayout?.WidthIncludingTrailingWhitespace ?? 0.0) + pad);
            var fusedW = Math.Max(BubbleHeight + 16.0, (_fusedLayout?.WidthIncludingTrailingWhitespace ?? 0.0) + pad);
            _owner?.SetBubbleWidthTargets(minW, maxW, fusedW, instant);
            InvalidateVisual();
        }
    }

    internal void RebuildPresets(IReadOnlyList<LensRangePreset> presets)
    {
        for (var i = 0; i < _presetButtons.Count; i++)
        {
            var old = _presetButtons[i];
            old.ReleaseCachedLayouts();
            VisualChildren.Remove(old);
            LogicalChildren.Remove(old);
        }
        _presetButtons.Clear();

        if (_owner is { } owner)
        {
            var enabled = owner.IsEffectivelyEnabled;
            for (var i = 0; i < presets.Count; i++)
            {
                var preset = presets[i];
                if (string.IsNullOrEmpty(preset.Label))
                {
                    continue;
                }
                var btn = new LensRangePresetButton(owner, i, preset.Label, preset.Value)
                {
                    IsTabStop = enabled
                };
                btn.UpdateEnabledCursor(enabled);
                AutomationProperties.SetName(btn, $"{preset.Label}, {owner.FormatValue(preset.Value)}");
                ApplyPresetButtonStyle(btn);
                _presetButtons.Add(btn);
                LogicalChildren.Add(btn);
                VisualChildren.Add(btn);
            }
        }
        InvalidateMeasure();
        InvalidateArrange();
        InvalidateVisual();
    }

    internal void UpdatePresetNames()
    {
        if (_owner is not { } owner)
        {
            return;
        }
        var presets = owner.ResolvedPresets;
        for (var i = 0; i < _presetButtons.Count; i++)
        {
            var btn = _presetButtons[i];
            if (btn.ResolvedIndex >= 0 && btn.ResolvedIndex < presets.Count)
            {
                var preset = presets[btn.ResolvedIndex];
                AutomationProperties.SetName(btn, $"{preset.Label}, {owner.FormatValue(preset.Value)}");
            }
        }
    }

    internal void SetPresetsEnabled(bool enabled)
    {
        for (var i = 0; i < _presetButtons.Count; i++)
        {
            var btn = _presetButtons[i];
            btn.IsTabStop = enabled;
            btn.UpdateEnabledCursor(enabled);
        }
    }

    internal void UpdatePresetVisualStates(LensRange owner)
    {
        var lo = owner.ValueOf(0);
        var hi = owner.ValueOf(1);
        for (var i = 0; i < _presetButtons.Count; i++)
        {
            var btn = _presetButtons[i];
            var idx = btn.ResolvedIndex;
            var held = owner.IsPresetHeld(idx);
            var inRange = btn.PresetValue >= lo - 1e-9 && btn.PresetValue <= hi + 1e-9;
            btn.SetVisualState(held, inRange, owner.PresetPulseScale(idx));
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TickBrushProperty || change.Property == MajorTickBrushProperty ||
            change.Property == DefaultAccentBrushProperty || change.Property == AccentBrushProperty ||
            change.Property == BubbleBorderBrushProperty)
        {
            _brushesDirty = true;
            ApplyPresetAccentStyle();
        }
        if (change.Property == BubbleFontFamilyProperty || change.Property == BubbleFontSizeProperty ||
            change.Property == BubbleForegroundProperty)
        {
            _minLayout?.Dispose();
            _minLayout = null;
            _maxLayout?.Dispose();
            _maxLayout = null;
            _fusedLayout?.Dispose();
            _fusedLayout = null;
            _bubbleLayoutsDirty = true;
            if (_owner is not null)
            {
                UpdateBubbleTexts(_minText, _maxText, _fusedText, instant: true);
            }
        }
        if (change.Property == BubbleHorizontalPaddingProperty || change.Property == BubbleHeightProperty)
        {
            if (_owner is not null && !_bubbleLayoutsDirty)
            {
                var pad = BubbleHorizontalPadding * 2.0;
                var minW = Math.Max(BubbleHeight, (_minLayout?.WidthIncludingTrailingWhitespace ?? 0.0) + pad);
                var maxW = Math.Max(BubbleHeight, (_maxLayout?.WidthIncludingTrailingWhitespace ?? 0.0) + pad);
                var fusedW = Math.Max(BubbleHeight + 16.0, (_fusedLayout?.WidthIncludingTrailingWhitespace ?? 0.0) + pad);
                _owner.SetBubbleWidthTargets(minW, maxW, fusedW, instant: true);
            }
        }
        if (change.Property == ThumbBrushProperty || change.Property == ThumbBorderBrushProperty ||
            change.Property == ThumbShadowProperty || change.Property == RingBrushProperty ||
            change.Property == PillRadiusProperty || change.Property == FocusRingRadiusProperty ||
            change.Property == PresetLabelBrushProperty || change.Property == PresetLabelHoverBrushProperty ||
            change.Property == PresetLabelActiveBrushProperty || change.Property == PresetFontSizeProperty ||
            change.Property == BubbleFontFamilyProperty)
        {
            ApplyChildStyles();
        }
    }

    private void ApplyChildStyles()
    {
        for (var i = 0; i < _thumbs.Count; i++)
        {
            var thumb = _thumbs[i];
            thumb.Fill = ThumbBrush;
            thumb.BorderBrush = ThumbBorderBrush;
            thumb.Shadow = ThumbShadow;
            thumb.RingBrush = RingBrush;
            thumb.PillRadius = PillRadius;
        }
        for (var i = 0; i < _presetButtons.Count; i++)
        {
            ApplyPresetButtonStyle(_presetButtons[i]);
        }
    }

    private void ApplyPresetAccentStyle()
    {
        var accent = EffectiveAccentBrush;
        for (var i = 0; i < _presetButtons.Count; i++)
        {
            _presetButtons[i].HeldForeground = accent;
        }
    }

    private void ApplyPresetButtonStyle(LensRangePresetButton button)
    {
        button.RestForeground = PresetLabelBrush;
        button.HoverForeground = PresetLabelHoverBrush;
        button.ActiveForeground = PresetLabelActiveBrush;
        button.HeldForeground = EffectiveAccentBrush;
        button.RingBrush = RingBrush;
        button.RingRadius = FocusRingRadius;
        button.LabelFontFamily = BubbleFontFamily;
        button.LabelFontSize = PresetFontSize;
    }

    private void EnsureBrushCaches()
    {
        if (!_brushesDirty)
        {
            return;
        }
        _brushesDirty = false;
        BuildNeutralLut(_minorNeutralLut, TickBrush, peakAlpha: 0.68);
        BuildNeutralLut(_majorNeutralLut, MajorTickBrush, peakAlpha: 0.78);
        BuildAccentCaches(EffectiveAccentBrush);
        _bubbleBorderPen = BubbleBorderBrush is { } border ? new ImmutablePen(border.ToImmutable(), 1.0) : null;
    }

    private static void BuildNeutralLut(IBrush?[] lut, IBrush? source, double peakAlpha)
    {
        if (source is ISolidColorBrush solid)
        {
            var c = solid.Color;
            var rgb = Color.FromRgb(c.R, c.G, c.B);
            var baseAlpha = (c.A / 255.0) * solid.Opacity;
            var topAlpha = Math.Max(baseAlpha, peakAlpha);
            for (var i = 0; i < LutSteps; i++)
            {
                var t = (double)i / (LutSteps - 1);
                var alpha = baseAlpha + (topAlpha - baseAlpha) * t;
                lut[i] = new ImmutableSolidColorBrush(ArcColor.WithOpacity(rgb, alpha));
            }
        }
        else
        {
            for (var i = 0; i < LutSteps; i++)
            {
                lut[i] = source;
            }
        }
    }

    private void BuildAccentCaches(IBrush? accent)
    {
        if (accent is ISolidColorBrush solid)
        {
            var c = solid.Color;
            var rgb = Color.FromRgb(c.R, c.G, c.B);
            var baseAlpha = (c.A / 255.0) * solid.Opacity;
            for (var i = 0; i < LutSteps; i++)
            {
                var t = (double)i / (LutSteps - 1);
                var alpha = baseAlpha * (0.72 + 0.28 * t);
                _accentLut[i] = new ImmutableSolidColorBrush(ArcColor.WithOpacity(rgb, alpha));
            }
            _accentHaloBrush = new ImmutableSolidColorBrush(ArcColor.WithOpacity(rgb, baseAlpha * 0.24));
            _presetInRangeBrush = new ImmutableSolidColorBrush(ArcColor.WithOpacity(rgb, baseAlpha * 0.58));
        }
        else
        {
            for (var i = 0; i < LutSteps; i++)
            {
                _accentLut[i] = accent;
            }
            _accentHaloBrush = null;
            _presetInRangeBrush = accent;
        }
    }

    private void EnsureBubbleLayouts()
    {
        if (!_bubbleLayoutsDirty && _minLayout is not null && _maxLayout is not null && _fusedLayout is not null)
        {
            return;
        }
        _bubbleLayoutsDirty = false;
        var typeface = new Typeface(BubbleFontFamily, FontStyle.Normal, FontWeight.Medium);
        var size = BubbleFontSize;
        var fg = BubbleForeground;
        _minLayout ??= CreateBubbleLayout(_minText, typeface, size, fg);
        _maxLayout ??= CreateBubbleLayout(_maxText, typeface, size, fg);
        _fusedLayout ??= CreateBubbleLayout(_fusedText, typeface, size, fg);
    }

    private static TextLayout CreateBubbleLayout(string text, Typeface typeface, double fontSize, IBrush? foreground)
        => new(text, typeface, fontSize, foreground, TextAlignment.Left, TextWrapping.NoWrap, TextTrimming.None,
            textDecorations: null, FlowDirection.LeftToRight, double.PositiveInfinity, double.PositiveInfinity,
            double.NaN, 0, 1, LensRangeText.Tabular, null);

    public bool HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

    protected override Size MeasureOverride(Size availableSize)
    {
        for (var i = 0; i < _thumbs.Count; i++)
        {
            _thumbs[i].Measure(Size.Infinity);
        }
        for (var i = 0; i < _presetButtons.Count; i++)
        {
            _presetButtons[i].Measure(Size.Infinity);
        }
        var height = BubbleLaneHeight + ScaleHeight + (_presetButtons.Count > 0 ? PresetRowTopGap + PresetRowHeight : 0.0);
        return new Size(0.0, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _size = finalSize;
        var thumbTop = ScaleBottomY + 1.0 - ThumbDragHeight;
        for (var i = 0; i < _thumbs.Count; i++)
        {
            _thumbs[i].Arrange(new Rect(0.0, thumbTop, ThumbSlotWidth, ThumbDragHeight));
        }
        ArrangePresetButtons(finalSize);
        _owner?.OnSurfaceArranged(this);
        return finalSize;
    }

    private void ArrangePresetButtons(Size finalSize)
    {
        var count = _presetButtons.Count;
        if (count == 0 || _owner is null)
        {
            return;
        }
        var width = finalSize.Width;
        var rowY = BubbleLaneHeight + ScaleHeight + PresetRowTopGap;
        var rowH = PresetRowHeight;
        Span<double> widths = count <= 32 ? stackalloc double[count] : new double[count];
        Span<double> lefts = count <= 32 ? stackalloc double[count] : new double[count];

        double totalWidth = 0.0;
        for (var i = 0; i < count; i++)
        {
            widths[i] = _presetButtons[i].DesiredSize.Width;
            totalWidth += widths[i];
        }

        var gap = PresetLabelMinGap;
        if (count > 1)
        {
            gap = Math.Clamp((width - totalWidth) / (count - 1), 2.0, PresetLabelMinGap);
        }

        // Two-pass anti-overlap nudging so preset labels never collide at narrow widths while stop dots stay exact.
        for (var i = 0; i < count; i++)
        {
            var centerX = ToPixel(_owner.ToPosition(_presetButtons[i].PresetValue));
            var x = centerX - widths[i] * 0.5;
            if (i > 0)
            {
                x = Math.Max(x, lefts[i - 1] + widths[i - 1] + gap);
            }
            lefts[i] = Math.Max(0.0, x);
        }
        for (var i = count - 1; i >= 0; i--)
        {
            var limit = i == count - 1 ? width - widths[i] : lefts[i + 1] - gap - widths[i];
            lefts[i] = Math.Min(lefts[i], limit);
        }
        for (var i = 0; i < count; i++)
        {
            var floor = i == 0 ? 0.0 : lefts[i - 1] + widths[i - 1] + gap;
            lefts[i] = Math.Max(lefts[i], floor);
            var h = Math.Min(rowH, Math.Max(16.0, _presetButtons[i].DesiredSize.Height));
            var y = rowY + (rowH - h) * 0.5;
            _presetButtons[i].Arrange(new Rect(lefts[i], y, widths[i], h));
        }
    }

    public override void Render(DrawingContext context)
    {
        if (_owner is not { } owner || Bounds.Width <= 2.0 || TrackWidth <= 2.0)
        {
            return;
        }
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        EnsureBrushCaches();
        EnsureBubbleLayouts();
        DrawTicks(context, owner);
        DrawPresetStops(context, owner);
        DrawBubbles(context, owner);
    }

    private void DrawTicks(DrawingContext context, LensRange owner)
    {
        var count = TickCount;
        if (count <= 0)
        {
            return;
        }
        var trackLeft = TrackLeft;
        var trackWidth = TrackWidth;
        var scaleBottom = ScaleBottomY;
        var minorH = MinorTickHeight;
        var majorH = MajorTickHeight;
        var maxH = MagnifiedTickHeight;
        var baseW = TickWidth;
        var pillR = PillRadius.TopLeft;

        var t0 = ToPixel(owner.ThumbVisualPosition(0)) - trackLeft;
        var t1 = ToPixel(owner.ThumbVisualPosition(1)) - trackLeft;
        var lo = Math.Min(t0, t1);
        var hi = Math.Max(t0, t1);
        var s0 = owner.LensStrengthOf(0);
        var s1 = owner.LensStrengthOf(1);
        var ampScale = Math.Min(1.0, trackWidth / 80.0);
        var dx0 = LensRange.FisheyeDisplacement(-t0, s0, ampScale) + LensRange.FisheyeDisplacement(-t1, s1, ampScale);
        var dxW = LensRange.FisheyeDisplacement(trackWidth - t0, s0, ampScale) + LensRange.FisheyeDisplacement(trackWidth - t1, s1, ampScale);
        var invCountMinusOne = count > 1 ? 1.0 / (count - 1) : 0.0;

        for (var i = 0; i < count; i++)
        {
            var frac = i * invCountMinusOne;
            var restX = frac * trackWidth;
            var rawDx = LensRange.FisheyeDisplacement(restX - t0, s0, ampScale) + LensRange.FisheyeDisplacement(restX - t1, s1, ampScale);
            var tickX = trackLeft + restX + (rawDx - (dx0 + (dxW - dx0) * frac));

            var w0 = LensRange.FisheyeSwell(restX - t0, s0);
            var w1 = LensRange.FisheyeSwell(restX - t1, s1);
            var swell = w0 + w1 - w0 * w1;

            var isMajor = i % 5 == 0 || i == count - 1;
            var baseH = isMajor ? majorH : minorH;
            var h = baseH + swell * (maxH - baseH);
            var w = baseW + swell * 0.65;
            var r = Math.Min(pillR, w * 0.5);
            var inRange = restX >= lo - 0.5 && restX <= hi + 0.5;
            var lutIdx = Math.Clamp((int)Math.Round(swell * (LutSteps - 1)), 0, LutSteps - 1);
            var brush = inRange
                ? _accentLut[lutIdx]
                : (isMajor ? _majorNeutralLut[lutIdx] : _minorNeutralLut[lutIdx]);
            if (brush is null)
            {
                continue;
            }
            var rect = new Rect(tickX - w * 0.5, scaleBottom - h, w, h);
            if (r > 0.05)
            {
                context.DrawRectangle(brush, null, rect, r, r);
            }
            else
            {
                context.FillRectangle(brush, rect);
            }
        }
    }

    private void DrawPresetStops(DrawingContext context, LensRange owner)
    {
        var presets = owner.ResolvedPresets;
        if (presets.Count == 0)
        {
            return;
        }
        var cy = PresetStopCenterY;
        var baseRadius = PresetStopDiameter * 0.5;
        var lo = owner.ValueOf(0);
        var hi = owner.ValueOf(1);
        var accent = EffectiveAccentBrush;

        for (var i = 0; i < presets.Count; i++)
        {
            var val = presets[i].Value;
            var cx = ToPixel(owner.ToPosition(val));
            var glow = owner.PresetGlowOf(i);
            var pulse = owner.PresetPulseScale(i);
            var inRange = val >= lo - 1e-9 && val <= hi + 1e-9;

            if (glow > 0.01 && _accentHaloBrush is { } halo)
            {
                var haloR = (baseRadius + 4.5) * (0.65 + 0.35 * glow) * pulse;
                using (context.PushOpacity(glow))
                {
                    context.DrawEllipse(halo, null, new Point(cx, cy), haloR, haloR);
                }
            }

            var dotR = (baseRadius + 1.25 * glow) * pulse;
            var dotBrush = glow > 0.35 ? accent : (inRange ? _presetInRangeBrush : PresetDotBrush);
            if (dotBrush is not null)
            {
                context.DrawEllipse(dotBrush, null, new Point(cx, cy), dotR, dotR);
            }
        }
    }

    private void DrawBubbles(DrawingContext context, LensRange owner)
    {
        if (BubbleBackground is not { } bg)
        {
            return;
        }
        var width = Bounds.Width;
        var bubbleH = BubbleHeight;
        var bubbleY = BubbleTopY;
        var bubbleBottom = bubbleY + bubbleH;
        var radius = Math.Min(PillRadius.TopLeft, bubbleH * 0.5);
        var shadow = BubbleShadow;

        var thumb0X = ToPixel(owner.ThumbVisualPosition(0));
        var thumb1X = ToPixel(owner.ThumbVisualPosition(1));
        var w0 = Math.Max(bubbleH, owner.BubbleVisualWidth(0));
        var w1 = Math.Max(bubbleH, owner.BubbleVisualWidth(1));
        var wf = Math.Max(bubbleH + 16.0, owner.FusedBubbleVisualWidth);

        var c0 = Math.Clamp(ToPixel(owner.BubbleVisualPosition(0)), w0 * 0.5, Math.Max(w0 * 0.5, width - w0 * 0.5));
        var c1 = Math.Clamp(ToPixel(owner.BubbleVisualPosition(1)), w1 * 0.5, Math.Max(w1 * 0.5, width - w1 * 0.5));
        if (c0 > c1)
        {
            var midC = (c0 + c1) * 0.5;
            c0 = midC;
            c1 = midC;
        }

        var fusion = Math.Clamp(owner.FusionProgress, 0.0, 1.0);
        var fusedCenter = Math.Clamp((c0 + c1) * 0.5, wf * 0.5, Math.Max(wf * 0.5, width - wf * 0.5));

        var l0 = (c0 - w0 * 0.5) + ((fusedCenter - wf * 0.5) - (c0 - w0 * 0.5)) * fusion;
        var r0 = (c0 + w0 * 0.5) + (fusedCenter - (c0 + w0 * 0.5)) * fusion;
        var l1 = (c1 - w1 * 0.5) + (fusedCenter - (c1 - w1 * 0.5)) * fusion;
        var r1 = (c1 + w1 * 0.5) + ((fusedCenter + wf * 0.5) - (c1 + w1 * 0.5)) * fusion;

        if (fusion <= 0.005)
        {
            DrawPill(context, bg, shadow, new Rect(l0, bubbleY, Math.Max(bubbleH, r0 - l0), bubbleH), radius);
            DrawPill(context, bg, shadow, new Rect(l1, bubbleY, Math.Max(bubbleH, r1 - l1), bubbleH), radius);
            DrawTail(context, bg, l0, r0, bubbleBottom, radius, thumb0X);
            DrawTail(context, bg, l1, r1, bubbleBottom, radius, thumb1X);
            DrawCenteredText(context, _minLayout, l0, r0, bubbleY, bubbleH);
            DrawCenteredText(context, _maxLayout, l1, r1, bubbleY, bubbleH);
            return;
        }

        var mergedPill = r0 >= l1 - 1.0;
        if (mergedPill)
        {
            var unionRect = new Rect(l0, bubbleY, Math.Max(bubbleH, r1 - l0), bubbleH);
            DrawPill(context, bg, shadow, unionRect, radius);
        }
        else
        {
            DrawPill(context, bg, shadow, new Rect(l0, bubbleY, Math.Max(bubbleH, r0 - l0), bubbleH), radius);
            DrawPill(context, bg, shadow, new Rect(l1, bubbleY, Math.Max(bubbleH, r1 - l1), bubbleH), radius);
            // Center bridge grows outward from the midpoint between the two pills as they slide together.
            var bridgeProgress = SmoothStep(0.0, 0.65, fusion);
            var mid = (r0 + l1) * 0.5;
            var bridgeHalfW = ((l1 - r0) * 0.5 + Math.Min(radius, 8.0)) * bridgeProgress;
            var bridgeH = bubbleH * (0.48 + 0.52 * bridgeProgress);
            var bridgeRect = new Rect(mid - bridgeHalfW, bubbleY + (bubbleH - bridgeH) * 0.5, bridgeHalfW * 2.0, bridgeH);
            context.DrawRectangle(bg, null, bridgeRect, 2.0, 2.0);
        }

        if (Math.Abs(thumb1X - thumb0X) < 10.0)
        {
            DrawTail(context, bg, l0, r1, bubbleBottom, radius, (thumb0X + thumb1X) * 0.5);
        }
        else if (mergedPill)
        {
            DrawTail(context, bg, l0, r1, bubbleBottom, radius, thumb0X);
            DrawTail(context, bg, l0, r1, bubbleBottom, radius, thumb1X);
        }
        else
        {
            DrawTail(context, bg, l0, r0, bubbleBottom, radius, thumb0X);
            DrawTail(context, bg, l1, r1, bubbleBottom, radius, thumb1X);
        }

        var singleOpacity = Math.Clamp(1.0 - fusion * 2.1, 0.0, 1.0);
        var fusedOpacity = Math.Clamp((fusion - 0.35) / 0.65, 0.0, 1.0);
        if (singleOpacity > 0.01)
        {
            using (context.PushOpacity(singleOpacity))
            {
                DrawCenteredText(context, _minLayout, l0, r0, bubbleY, bubbleH);
                DrawCenteredText(context, _maxLayout, l1, r1, bubbleY, bubbleH);
            }
        }
        if (fusedOpacity > 0.01)
        {
            using (context.PushOpacity(fusedOpacity))
            {
                DrawCenteredText(context, _fusedLayout, l0, r1, bubbleY, bubbleH);
            }
        }
    }

    private void DrawPill(DrawingContext context, IBrush background, BoxShadows shadow, Rect rect, double radius)
    {
        var r = Math.Min(radius, Math.Min(rect.Width, rect.Height) * 0.5);
        context.DrawRectangle(background, _bubbleBorderPen, new RoundedRect(rect, r), shadow);
    }

    private void DrawTail(DrawingContext context, IBrush background, double pillLeft, double pillRight,
                          double bubbleBottom, double pillRadius, double tipTargetX)
    {
        var pillW = pillRight - pillLeft;
        var capPad = Math.Max(TailHalfWidth + 1.5, Math.Min(pillRadius, pillW * 0.5));
        double baseX;
        if (pillW <= capPad * 2.0)
        {
            baseX = (pillLeft + pillRight) * 0.5;
        }
        else
        {
            baseX = Math.Clamp(tipTargetX, pillLeft + capPad, pillRight - capPad);
        }
        var lean = Math.Clamp(tipTargetX - baseX, -MaxTailLean, MaxTailLean);
        var skew = lean / TailHeight;
        var tailGeometry = _tailGeometry ??= BuildTailGeometry();
        using (context.PushTransform(new Matrix(1.0, 0.0, skew, 1.0, baseX, bubbleBottom)))
        {
            context.DrawGeometry(background, null, tailGeometry);
        }
    }

    private static void DrawCenteredText(DrawingContext context, TextLayout? layout, double left, double right, double top, double height)
    {
        if (layout is null)
        {
            return;
        }
        var x = left + (right - left - layout.WidthIncludingTrailingWhitespace) * 0.5;
        var y = top + (height - layout.Height) * 0.5;
        layout.Draw(context, new Point(x, y));
    }

    private static double SmoothStep(double edge0, double edge1, double x)
    {
        var t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.Handled)
        {
            _owner?.OnSurfacePointerPressed(this, e);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _owner?.OnSurfacePointerMoved(this, e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _owner?.OnSurfacePointerReleased(this, e);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _owner?.OnSurfacePointerCaptureLost(this);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _owner?.OnSurfacePointerExited();
    }
}
