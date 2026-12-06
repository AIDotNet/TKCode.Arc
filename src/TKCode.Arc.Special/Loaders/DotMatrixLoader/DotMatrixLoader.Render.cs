using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

public partial class DotMatrixLoader
{
    private const int AlphaLutSteps = 32;

    private IImmutableBrush _cachedInkBrush = new ImmutableSolidColorBrush(Colors.Black);
    private Color _cachedInkBrushColor = Colors.Black;
    private readonly IImmutableBrush?[] _inkAlphaLut = new IImmutableBrush?[AlphaLutSteps + 1];
    private IImmutableBrush? _cachedInactiveBrush;
    private IBrush? _cachedInactiveSource;
    private Color _cachedInactiveColor;
    private bool _cachedInactiveIsSolid;
    private readonly IImmutableBrush?[] _inactiveAlphaLut = new IImmutableBrush?[AlphaLutSteps + 1];
    private StreamGeometry? _staticTrackGeometry;
    private int _staticTrackGridSize;
    private double _staticTrackRadius;

    private TextLayout? _labelLayout;
    private bool _labelDirty = true;

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        var bounds = Bounds;
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        var showLabel = ShowLabel;
        if (showLabel)
        {
            EnsureLabelLayout();
        }

        var hasLabel = showLabel && _labelLayout is not null && _labelLayout.Width > 0;
        double side;
        double gridX;
        double gridY;
        Point labelOrigin = default;

        if (!hasLabel)
        {
            side = Math.Min(bounds.Width, bounds.Height);
            gridX = (bounds.Width - side) / 2.0;
            gridY = (bounds.Height - side) / 2.0;
        }
        else
        {
            var gap = Math.Max(0, LabelGap);
            var targetSide = EffectiveGridSize;
            var labelWidth = _labelLayout!.Width;
            var labelHeight = _labelLayout.Height;
            if (LabelPlacement == DotMatrixLabelPlacement.Right)
            {
                side = Math.Min(targetSide, Math.Min(bounds.Width, bounds.Height));
                var totalWidth = side + gap + labelWidth;
                var startX = Math.Max(0, (bounds.Width - totalWidth) / 2.0);
                gridX = startX;
                gridY = (bounds.Height - side) / 2.0;
                labelOrigin = new Point(startX + side + gap, (bounds.Height - labelHeight) / 2.0);
            }
            else
            {
                side = Math.Min(targetSide, Math.Min(bounds.Width, bounds.Height));
                var totalHeight = side + gap + labelHeight;
                var startY = Math.Max(0, (bounds.Height - totalHeight) / 2.0);
                gridX = (bounds.Width - side) / 2.0;
                gridY = startY;
                labelOrigin = new Point((bounds.Width - labelWidth) / 2.0, startY + side + gap);
            }
        }

        if (side > 0)
        {
            var brush = ActiveInkBrush;
            if (brush is not null)
            {
                RenderMatrix(context, brush, gridX, gridY, side);
            }
        }

        if (hasLabel)
        {
            _labelLayout!.Draw(context, labelOrigin);
        }
    }

    private void RenderMatrix(DrawingContext context, IBrush brush, double gridX, double gridY, double side)
    {
        var n = _engine.GridSize;
        var cellStep = _engine.CellStep;
        var unit = side / DotMatrixPatterns.ViewBox;
        var shakePx = _engine.ShakeOffset * unit;
        var matrix = Matrix.CreateScale(unit, unit) * Matrix.CreateTranslation(gridX + shakePx, gridY);

        var radii = _engine.Radii;
        var opacities = _engine.Opacities;
        var glows = _engine.Glows;
        var resultMix = _engine.ResultMix;
        var inactiveBrush = _cachedInactiveBrush;
        var baseTrackRadius = cellStep * Math.Clamp(MinDotRadiusRatio, 0.02, 0.45);
        var maxHaloRadius = cellStep * 0.49;

        var pulseOpacity = PulseOpacity;
        var inkIsSolid = ReferenceEquals(brush, _cachedInkBrush);
        var drawStaticTrackOnce = inactiveBrush is not null && !_engine.HasAnyResultMix;

        using (pulseOpacity < 0.999 ? context.PushOpacity(pulseOpacity) : default(DrawingContext.PushedState?))
        {
            using (context.PushTransform(matrix))
            {
                if (drawStaticTrackOnce)
                {
                    EnsureStaticTrackGeometry(n, cellStep, baseTrackRadius);
                    if (_staticTrackGeometry is not null)
                    {
                        context.DrawGeometry(inactiveBrush, null, _staticTrackGeometry);
                    }
                }

                for (var r = 0; r < n; r++)
                {
                    var cy = (r + 0.5) * cellStep;
                    var rowOffset = r * n;
                    for (var c = 0; c < n; c++)
                    {
                        var i = rowOffset + c;
                        var cx = (c + 0.5) * cellStep;
                        var center = new Point(cx, cy);

                        if (!drawStaticTrackOnce && inactiveBrush is not null)
                        {
                            var trackWeight = 1.0 - Math.Clamp(resultMix[i], 0, 1);
                            if (trackWeight > 0.01)
                            {
                                if (trackWeight >= 0.999)
                                {
                                    context.DrawEllipse(inactiveBrush, null, center, baseTrackRadius, baseTrackRadius);
                                }
                                else if (_cachedInactiveIsSolid)
                                {
                                    var trackBrush = GetAlphaBrush(_inactiveAlphaLut, _cachedInactiveColor, trackWeight);
                                    context.DrawEllipse(trackBrush, null, center, baseTrackRadius, baseTrackRadius);
                                }
                                else
                                {
                                    using (context.PushOpacity(trackWeight))
                                    {
                                        context.DrawEllipse(inactiveBrush, null, center, baseTrackRadius, baseTrackRadius);
                                    }
                                }
                            }
                        }

                        var radius = radii[i];
                        var opacity = opacities[i];
                        if (radius <= 0.01 || opacity <= 0.002)
                        {
                            continue;
                        }

                        var glow = glows[i];
                        if (glow > 0.04)
                        {
                            var haloOpacity = glow * opacity * 0.16;
                            if (haloOpacity > 0.004)
                            {
                                var haloRadius = Math.Min(radius * 1.48, maxHaloRadius);
                                if (inkIsSolid)
                                {
                                    var haloBrush = GetAlphaBrush(_inkAlphaLut, _cachedInkBrushColor, haloOpacity);
                                    context.DrawEllipse(haloBrush, null, center, haloRadius, haloRadius);
                                }
                                else
                                {
                                    using (context.PushOpacity(haloOpacity))
                                    {
                                        context.DrawEllipse(brush, null, center, haloRadius, haloRadius);
                                    }
                                }
                            }
                        }

                        if (opacity >= 0.999)
                        {
                            context.DrawEllipse(brush, null, center, radius, radius);
                        }
                        else if (inkIsSolid)
                        {
                            var dotBrush = GetAlphaBrush(_inkAlphaLut, _cachedInkBrushColor, opacity);
                            context.DrawEllipse(dotBrush, null, center, radius, radius);
                        }
                        else
                        {
                            using (context.PushOpacity(opacity))
                            {
                                context.DrawEllipse(brush, null, center, radius, radius);
                            }
                        }
                    }
                }
            }
        }
    }

    private void EnsureStaticTrackGeometry(int gridSize, double cellStep, double radius)
    {
        if (_staticTrackGeometry is not null &&
            _staticTrackGridSize == gridSize &&
            Math.Abs(_staticTrackRadius - radius) < 1e-4)
        {
            return;
        }
        _staticTrackGridSize = gridSize;
        _staticTrackRadius = radius;
        var geom = new StreamGeometry();
        if (radius > 0.01)
        {
            var arcSize = new Size(radius, radius);
            using var ctx = geom.Open();
            for (var r = 0; r < gridSize; r++)
            {
                var cy = (r + 0.5) * cellStep;
                for (var c = 0; c < gridSize; c++)
                {
                    var cx = (c + 0.5) * cellStep;
                    var left = new Point(cx - radius, cy);
                    var right = new Point(cx + radius, cy);
                    ctx.BeginFigure(left, isFilled: true);
                    ctx.ArcTo(right, arcSize, 0, isLargeArc: false, SweepDirection.Clockwise);
                    ctx.ArcTo(left, arcSize, 0, isLargeArc: false, SweepDirection.Clockwise);
                    ctx.EndFigure(isClosed: true);
                }
            }
        }
        _staticTrackGeometry = geom;
    }

    private static IImmutableBrush GetAlphaBrush(IImmutableBrush?[] lut, Color baseColor, double opacity)
    {
        var bucket = Math.Clamp((int)Math.Round(opacity * AlphaLutSteps), 1, AlphaLutSteps);
        var cached = lut[bucket];
        if (cached is null)
        {
            var alpha = bucket / (double)AlphaLutSteps;
            cached = new ImmutableSolidColorBrush(ArcColor.WithOpacity(baseColor, alpha));
            lut[bucket] = cached;
        }
        return cached;
    }

    private IBrush? ActiveInkBrush
    {
        get
        {
            if (!_toneTweening &&
                Status is DotMatrixLoaderStatus.Loading or DotMatrixLoaderStatus.Idle &&
                AccentBrush is { } accent &&
                accent is not ISolidColorBrush)
            {
                return accent;
            }
            return _cachedInkBrush;
        }
    }

    private Color TargetColor
    {
        get
        {
            var brush = Status switch
            {
                DotMatrixLoaderStatus.Success => SuccessBrush ?? AccentBrush ?? Foreground,
                DotMatrixLoaderStatus.Error => ErrorBrush ?? AccentBrush ?? Foreground,
                _ => AccentBrush ?? Foreground
            };
            var fallback = Status switch
            {
                DotMatrixLoaderStatus.Success => Colors.ForestGreen,
                DotMatrixLoaderStatus.Error => Colors.Crimson,
                _ => Colors.Black
            };
            return ExtractColor(brush, fallback);
        }
    }

    private void UpdateInk()
    {
        var target = TargetColor;
        if (_toneTweening)
        {
            var age = _engine.StatusAge;
            if (double.IsPositiveInfinity(age) || age >= DotMatrixPatterns.ToneDuration)
            {
                _toneTweening = false;
                _inkColor = target;
            }
            else
            {
                _inkColor = ArcColor.LerpOklab(_toneFrom, target, ArcEasings.Standard.Ease(age / DotMatrixPatterns.ToneDuration));
            }
        }
        else
        {
            _inkColor = target;
        }

        if (_inkColor != _cachedInkBrushColor)
        {
            _cachedInkBrushColor = _inkColor;
            _cachedInkBrush = new ImmutableSolidColorBrush(_inkColor);
            Array.Clear(_inkAlphaLut);
        }

        var inactive = InactiveBrush;
        if (!ReferenceEquals(inactive, _cachedInactiveSource))
        {
            _cachedInactiveSource = inactive;
            _cachedInactiveBrush = FreezeBrush(inactive);
            Array.Clear(_inactiveAlphaLut);
            if (_cachedInactiveBrush is ISolidColorBrush solidInactive)
            {
                _cachedInactiveIsSolid = true;
                _cachedInactiveColor = solidInactive.Opacity >= 1
                    ? solidInactive.Color
                    : ArcColor.WithOpacity(solidInactive.Color, solidInactive.Opacity);
            }
            else
            {
                _cachedInactiveIsSolid = false;
            }
        }
    }

    private void InvalidateLabelLayout()
    {
        _labelDirty = true;
    }

    private void EnsureLabelLayout()
    {
        if (!_labelDirty && _labelLayout is not null)
        {
            return;
        }
        _labelDirty = false;
        _labelLayout?.Dispose();
        _labelLayout = null;

        var text = CurrentStatusText;
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var labelBrush = Status switch
        {
            DotMatrixLoaderStatus.Success => SuccessBrush ?? Foreground,
            DotMatrixLoaderStatus.Error => ErrorBrush ?? Foreground,
            _ => Foreground
        };
        var fontSize = FontSize > 0 && double.IsFinite(FontSize) ? FontSize : 13.0;
        var typeface = new Typeface(FontFamily, FontStyle.Normal, FontWeight);
        _labelLayout = new TextLayout(
            text,
            typeface,
            fontSize,
            labelBrush ?? Brushes.Gray,
            TextAlignment.Left,
            TextWrapping.NoWrap,
            TextTrimming.None,
            null,
            FlowDirection.LeftToRight,
            double.PositiveInfinity,
            double.PositiveInfinity,
            double.NaN,
            -0.01 * fontSize,
            1);
    }

    private void DisposeLabelLayout()
    {
        _labelLayout?.Dispose();
        _labelLayout = null;
        _labelDirty = true;
    }

    private static Color ExtractColor(IBrush? brush, Color fallback)
    {
        if (brush is ISolidColorBrush solid)
        {
            var color = solid.Color;
            return solid.Opacity >= 1 ? color : ArcColor.WithOpacity(color, solid.Opacity);
        }
        return fallback;
    }

    private static IImmutableBrush? FreezeBrush(IBrush? brush)
    {
        if (brush is null)
        {
            return null;
        }
        if (brush is IImmutableBrush immutable)
        {
            return immutable;
        }
        if (brush is ISolidColorBrush solid)
        {
            return new ImmutableSolidColorBrush(solid.Color, solid.Opacity);
        }
        return brush.ToImmutable();
    }
}
