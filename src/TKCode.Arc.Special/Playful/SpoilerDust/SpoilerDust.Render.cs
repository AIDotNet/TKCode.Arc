using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Avalonia.Styling;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// Unclipped particle-dust drawing layer placed above the spoiler's content and frosted veil. Draws grains as tiny
/// crisp squares in eight pre-cached immutable alpha buckets across three subtle luminance tones, allocating nothing
/// per frame.
/// </summary>
internal sealed class SpoilerDustOverlay : Control
{
    private const int AlphaBuckets = 8;
    private const int ToneCount = 3;
    private const double HintPadX = 8;
    private const double HintPadY = 3;

    private readonly IImmutableBrush[] _brushes = new IImmutableBrush[ToneCount * AlphaBuckets];
    private TextLayout? _hintLayout;
    private string? _hintText;
    private FontFamily? _hintFontFamily;
    private FontWeight _hintFontWeight;
    private double _hintFontSize = 12;
    private Color _hintForegroundColor;
    private IImmutableBrush? _hintFill;
    private IPen? _hintBorderPen;

    public SpoilerDustOverlay()
    {
        IsHitTestVisible = false;
        ClipToBounds = false;
        BuildPalette(Colors.Gray, Colors.LightGray, Colors.DarkGray);
    }

    internal SpoilerDust? Owner { get; set; }

    /// <summary>Rebuilds the 24 cached immutable grain brushes when theme, mode or brush properties change.</summary>
    public void UpdatePalette(
        IBrush? particleBrush,
        IBrush? fallbackForeground,
        Color mediaDefaultColor,
        bool isMedia,
        bool isDark)
    {
        Color baseColor;
        Color sparkleColor;
        Color depthColor;

        if (particleBrush is IGradientBrush gradient && gradient.GradientStops.Count > 0)
        {
            var stops = gradient.GradientStops;
            baseColor = stops[stops.Count / 2].Color;
            sparkleColor = stops[0].Color;
            depthColor = stops[stops.Count - 1].Color;
        }
        else
        {
            if (particleBrush is ISolidColorBrush customSolid)
            {
                baseColor = customSolid.Color;
            }
            else if (isMedia)
            {
                baseColor = mediaDefaultColor;
            }
            else if (fallbackForeground is ISolidColorBrush fgSolid)
            {
                baseColor = fgSolid.Color;
            }
            else
            {
                baseColor = isDark ? Color.FromRgb(0xEB, 0xEB, 0xEB) : Color.FromRgb(0x22, 0x22, 0x22);
            }

            if (isMedia)
            {
                sparkleColor = ArcColor.Lerp(baseColor, Colors.White, 0.45);
                depthColor = ArcColor.Lerp(baseColor, Color.FromRgb(0x9A, 0xA2, 0xB2), 0.38);
            }
            else if (isDark)
            {
                sparkleColor = ArcColor.Lerp(baseColor, Colors.White, 0.35);
                depthColor = ArcColor.Lerp(baseColor, Colors.Black, 0.25);
            }
            else
            {
                sparkleColor = ArcColor.Lerp(baseColor, Colors.Black, 0.20);
                depthColor = ArcColor.Lerp(baseColor, Colors.White, 0.34);
            }
        }

        BuildPalette(baseColor, sparkleColor, depthColor);
    }

    /// <summary>Updates or clears the cached optional hint pill layout.</summary>
    public void UpdateHint(
        string? hint,
        FontFamily fontFamily,
        FontWeight fontWeight,
        Color fillColor,
        Color borderColor,
        Color foregroundColor,
        double fontSize)
    {
        if (string.IsNullOrWhiteSpace(hint))
        {
            DisposeHint();
            return;
        }

        var trimmed = hint.Trim();
        var clampedSize = fontSize > 0 ? fontSize : 12;
        _hintFill = new ImmutableSolidColorBrush(fillColor);
        _hintBorderPen = new ImmutablePen(new ImmutableSolidColorBrush(borderColor), 1);

        if (_hintLayout is not null
            && string.Equals(_hintText, trimmed, StringComparison.Ordinal)
            && Equals(_hintFontFamily, fontFamily)
            && _hintFontWeight == fontWeight
            && Math.Abs(_hintFontSize - clampedSize) < 0.01
            && _hintForegroundColor == foregroundColor)
        {
            return;
        }

        _hintLayout?.Dispose();
        _hintText = trimmed;
        _hintFontFamily = fontFamily;
        _hintFontWeight = fontWeight;
        _hintFontSize = clampedSize;
        _hintForegroundColor = foregroundColor;
        _hintLayout = new TextLayout(
            trimmed,
            new Typeface(fontFamily, FontStyle.Normal, fontWeight),
            clampedSize,
            new ImmutableSolidColorBrush(foregroundColor),
            maxLines: 1);
    }

    /// <summary>Releases cached text resources when the control detaches or changes template.</summary>
    public void DisposeResources() => DisposeHint();

    public override void Render(DrawingContext context)
    {
        if (Owner is not { } owner)
        {
            return;
        }

        var bounds = new Rect(Bounds.Size);
        if (bounds.Width < 1 || bounds.Height < 1)
        {
            return;
        }

        var field = owner.Field;
        var grains = field.Grains;
        if (grains.Length > 0)
        {
            // Resting dust stays crisp inside rounded corners; bursting/settling dust can scatter slightly past edges.
            var clipResting = field.Phase == SpoilerDustPhase.Concealed;
            using (clipResting ? context.PushClip(new RoundedRect(bounds, owner.CornerRadius)) : default(DrawingContext.PushedState?))
            {
                for (var i = 0; i < grains.Length; i++)
                {
                    ref readonly var g = ref grains[i];
                    if (g.State == DustGrain.Gone || g.CurrentAlpha < 0.03f)
                    {
                        continue;
                    }
                    var bucket = Math.Clamp((int)(g.CurrentAlpha * AlphaBuckets), 0, AlphaBuckets - 1);
                    var brush = _brushes[g.Tone * AlphaBuckets + bucket];
                    var half = g.Size * 0.5;
                    context.FillRectangle(brush, new Rect(g.X - half, g.Y - half, g.Size, g.Size));
                }
            }
        }

        if (_hintLayout is { } layout && _hintFill is not null && field.VeilOpacity > 0.02)
        {
            var pillWidth = layout.Width + HintPadX * 2;
            var pillHeight = layout.Height + HintPadY * 2;
            if (pillWidth <= bounds.Width - 6 && pillHeight <= bounds.Height - 4)
            {
                using (context.PushOpacity(field.VeilOpacity))
                {
                    var pillRect = new Rect(
                        (bounds.Width - pillWidth) * 0.5,
                        (bounds.Height - pillHeight) * 0.5,
                        pillWidth,
                        pillHeight);
                    var radius = owner.CornerRadius == default ? 0 : pillHeight * 0.5;
                    context.DrawRectangle(_hintFill, _hintBorderPen, new RoundedRect(pillRect, radius));
                    layout.Draw(context, new Point(pillRect.X + HintPadX, pillRect.Y + HintPadY));
                }
            }
        }
    }

    private void BuildPalette(Color baseColor, Color sparkleColor, Color depthColor)
    {
        FillToneRow(0, baseColor);
        FillToneRow(1, sparkleColor);
        FillToneRow(2, depthColor);
    }

    private void FillToneRow(int row, Color color)
    {
        var offset = row * AlphaBuckets;
        for (var b = 0; b < AlphaBuckets; b++)
        {
            var alpha = (b + 1) / (double)AlphaBuckets;
            _brushes[offset + b] = new ImmutableSolidColorBrush(ArcColor.WithOpacity(color, alpha));
        }
    }

    private void DisposeHint()
    {
        _hintLayout?.Dispose();
        _hintLayout = null;
        _hintText = null;
        _hintFill = null;
        _hintBorderPen = null;
    }
}

public partial class SpoilerDust
{
    private readonly SpoilerDustField _field = new();
    private readonly LiveLoop _loop;
    private ImmutableBlurEffect? _customBlurEffect;
    private double _customBlurRadius;
    private RadialGradientBrush? _contentRadialMask;
    private RadialGradientBrush? _veilRadialMask;

    internal SpoilerDustField Field => _field;

    internal LiveLoop Loop => _loop;

    /// <summary>Advances one simulation frame (invoked by <see cref="LiveLoop"/> and deterministic tests).</summary>
    internal bool Step(double dt)
    {
        var active = _field.Step(dt);
        SyncVisuals();
        _dust?.InvalidateVisual();
        return active;
    }

    private bool CanAnimate()
        => ArcMotion.IsFull(this) && VisualRoot is not null && Bounds.Width >= 1 && Bounds.Height >= 1;

    private void EnsureLoop()
    {
        if (ArcMotion.IsFull(this) && _field.NeedsLoop)
        {
            _loop.Start();
        }
        else
        {
            _loop.Stop();
        }
    }

    private IEffect? GetBlurEffect(double radius)
    {
        if (!(radius > 0.0))
        {
            return null;
        }
        if (radius <= ArcBlur.MaxRadius)
        {
            return ArcBlur.Get(radius);
        }
        if (_customBlurEffect is null || Math.Abs(_customBlurRadius - radius) > 0.01)
        {
            _customBlurRadius = radius;
            _customBlurEffect = new ImmutableBlurEffect(radius);
        }
        return _customBlurEffect;
    }

    /// <summary>Applies the field's current opacity, blur and radial masks to the template parts.</summary>
    private void SyncVisuals()
    {
        PseudoClasses.Set(AnimatingPseudoClass, _field.IsTransitioning);

        var w = _field.Width;
        var h = _field.Height;
        var concealedInteractive = _field.Phase is SpoilerDustPhase.Concealed or SpoilerDustPhase.Hiding;

        if (_contentHost is not null)
        {
            _contentHost.Opacity = _field.ContentOpacity;

            var rawBlur = BlurRadius;
            var maxBlur = double.IsFinite(rawBlur) ? Math.Clamp(rawBlur, 0.0, 128.0) : 0.0;
            var targetBlur = Mode == SpoilerDustMode.Media
                ? maxBlur * _field.ContentBlurFraction
                : Math.Min(maxBlur, ArcBlur.MaxRadius) * _field.ContentBlurFraction;
            var effect = _field.ContentOpacity > 0.01 ? GetBlurEffect(targetBlur) : null;
            if (!ReferenceEquals(_contentHost.Effect, effect))
            {
                _contentHost.Effect = effect;
            }

            if (_field.HasRadialContentMask && w >= 1f && h >= 1f)
            {
                var mask = UpdateRadialMask(
                    ref _contentRadialMask,
                    _field.WaveOriginX, _field.WaveOriginY, _field.WaveRadius, _field.WaveFeather,
                    w, h, invertHole: false);
                if (!ReferenceEquals(_contentHost.OpacityMask, mask))
                {
                    _contentHost.OpacityMask = mask;
                }
                else
                {
                    _contentHost.InvalidateVisual();
                }
            }
            else if (_contentHost.OpacityMask is not null)
            {
                _contentHost.OpacityMask = null;
            }

            ApplyContentProtection(_contentHost, concealedInteractive);
        }

        if (_veil is not null)
        {
            var showVeil = _field.VeilOpacity > 0.001;
            _veil.IsVisible = showVeil;
            _veil.Opacity = _field.VeilOpacity;

            if (showVeil && _field.HasRadialVeilMask && w >= 1f && h >= 1f)
            {
                var openingHole = _field.Phase == SpoilerDustPhase.Revealing;
                var mask = UpdateRadialMask(
                    ref _veilRadialMask,
                    _field.WaveOriginX, _field.WaveOriginY, _field.WaveRadius, _field.WaveFeather,
                    w, h, invertHole: openingHole);
                if (!ReferenceEquals(_veil.OpacityMask, mask))
                {
                    _veil.OpacityMask = mask;
                }
                else
                {
                    _veil.InvalidateVisual();
                }
            }
            else if (_veil.OpacityMask is not null)
            {
                _veil.OpacityMask = null;
            }
        }
    }

    private static RadialGradientBrush UpdateRadialMask(
        ref RadialGradientBrush? cached,
        float originX,
        float originY,
        float outerRadius,
        float feather,
        float width,
        float height,
        bool invertHole)
    {
        var safeRadius = MathF.Max(1f, outerRadius);
        var innerStop = Math.Clamp((safeRadius - feather) / safeRadius, 0f, 0.99f);
        var innerColor = invertHole ? Colors.Transparent : Colors.Black;
        var outerColor = invertHole ? Colors.Black : Colors.Transparent;
        var center = new RelativePoint(originX / width, originY / height, RelativeUnit.Relative);
        var rx = new RelativeScalar(safeRadius / width, RelativeUnit.Relative);
        var ry = new RelativeScalar(safeRadius / height, RelativeUnit.Relative);

        if (cached is null)
        {
            cached = new RadialGradientBrush
            {
                SpreadMethod = GradientSpreadMethod.Pad,
                Center = center,
                GradientOrigin = center,
                RadiusX = rx,
                RadiusY = ry,
                GradientStops =
                {
                    new GradientStop(innerColor, 0),
                    new GradientStop(innerColor, innerStop),
                    new GradientStop(outerColor, 1)
                }
            };
            return cached;
        }

        cached.Center = center;
        cached.GradientOrigin = center;
        cached.RadiusX = rx;
        cached.RadiusY = ry;
        var stops = cached.GradientStops;
        if (stops[0].Color != innerColor)
        {
            stops[0].Color = innerColor;
        }
        if (stops[1].Color != innerColor)
        {
            stops[1].Color = innerColor;
        }
        stops[1].Offset = innerStop;
        if (stops[2].Color != outerColor)
        {
            stops[2].Color = outerColor;
        }
        return cached;
    }

    private void RefreshAppearance()
    {
        SyncVeilTint();

        if (_dust is null)
        {
            return;
        }

        var isDark = ActualThemeVariant == ThemeVariant.Dark;
        var isMedia = Mode == SpoilerDustMode.Media;
        var mediaDefault = ReadTokenColor(SpoilerDustTokenKind.MediaParticleColor,
            isDark ? Color.FromRgb(0xF5, 0xF5, 0xF5) : Colors.White);

        _dust.UpdatePalette(ParticleColor, Foreground, mediaDefault, isMedia, isDark);

        var hintFill = ReadTokenColor(SpoilerDustTokenKind.HintBackgroundColor,
            isDark ? Color.FromArgb(0xC8, 0x14, 0x14, 0x14) : Color.FromArgb(0xD6, 0xFF, 0xFF, 0xFF));
        var hintBorder = ReadTokenColor(SpoilerDustTokenKind.HintBorderColor,
            isDark ? Color.FromArgb(0x73, 0x48, 0x48, 0x48) : Color.FromArgb(0x59, 0xC4, 0xC4, 0xC4));
        var hintFg = ReadTokenColor(SpoilerDustTokenKind.HintForegroundColor,
            isDark ? Color.FromRgb(0xF2, 0xF2, 0xF2) : Color.FromRgb(0x0B, 0x0B, 0x0B));
        var hintSize = ReadTokenDouble(SpoilerDustTokenKind.HintFontSize, 12);

        _dust.UpdateHint(Hint, FontFamily, FontWeight.Medium, hintFill, hintBorder, hintFg, hintSize);
        _dust.InvalidateVisual();
    }

    private void SyncVeilTint()
    {
        if (_veil is null)
        {
            return;
        }

        if (MaskTint is { } tint)
        {
            _veil.Background = tint;
        }
        else
        {
            _veil.ClearValue(Border.BackgroundProperty);
        }
    }

    private Color ReadTokenColor(SpoilerDustTokenKind kind, Color fallback)
    {
        if (this.TryFindResource(SpoilerDustTokens.Key(kind), ActualThemeVariant, out var value))
        {
            return value switch
            {
                ISolidColorBrush solid => solid.Color,
                Color color => color,
                _ => fallback
            };
        }
        return fallback;
    }

    private double ReadTokenDouble(SpoilerDustTokenKind kind, double fallback)
    {
        if (this.TryFindResource(SpoilerDustTokens.Key(kind), ActualThemeVariant, out var value) && value is double number)
        {
            return number;
        }
        return fallback;
    }
}
