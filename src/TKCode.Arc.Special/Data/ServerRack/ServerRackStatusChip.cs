using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

internal enum ServerRackChipTone
{
    Ok,
    Warn,
    Busy
}

/// <summary>
/// Header status pill of <see cref="ServerRack"/>: pairs a tone-colored Lucide icon with a tabular status count,
/// animates its width on text changes, pops with an expanding ring when all units recover, and shakes when a fault
/// is raised.
/// </summary>
internal sealed class ServerRackStatusChip : Control
{
    private const double PillHeight = 28.0;
    private const double PadLeft = 8.0;
    private const double PadRight = 12.0;
    private const double IconSize = 16.0;
    private const double Gap = 6.0;

    private static readonly Geometry s_okGlyph = ArcIcons.CircleCheck;
    private static readonly Geometry s_warnGlyph = ArcIcons.TriangleAlert;
    private static readonly Geometry s_busyGlyph = ArcIcons.RotateCw;

    private readonly LiveLoop _loop;
    private ServerRackChipTone _tone = ServerRackChipTone.Ok;
    private string _text = "All 8 healthy";
    private Color _successColor = Oklch.ToColor(0.62, 0.17, 145);
    private Color _warningColor = Oklch.ToColor(0.75, 0.16, 75);
    private Color _accentColor = Oklch.ToColor(0.60, 0.18, 255);
    private Color _foregroundColor = Colors.Black;
    private FontFamily _fontFamily = FontFamily.Default;
    private double _fontSize = 14.0;

    // Live animation state
    private Color _currentToneColor;
    private bool _toneInitialized;
    private double _currentTextWidth;
    private double _targetTextWidth;
    private double _widthStart;
    private double _widthElapsed = 1.0;
    private double _textEnterElapsed = 1.0;
    private double _popElapsed = -1.0;
    private double _ringElapsed = -1.0;
    private double _shakeElapsed = -1.0;
    private double _spinAngle;

    private TextLayout? _textLayout;
    private Color _cachedBrushColor;
    private ImmutableSolidColorBrush? _cachedBgBrush;
    private ImmutablePen? _cachedIconPen;
    private readonly ImmutablePen?[] _cachedRingPens = new ImmutablePen?[ServerRackRenderCache.OpacitySteps + 1];

    public ServerRackStatusChip()
    {
        ClipToBounds = false;
        _loop = new LiveLoop(this, OnTick)
        {
            MinimumLevel = ArcMotionLevel.Full,
            TracksViewport = true
        };
    }

    public void Configure(
        ServerRackChipTone tone,
        string text,
        Color successColor,
        Color warningColor,
        Color accentColor,
        Color foregroundColor,
        FontFamily fontFamily,
        double fontSize,
        bool animate)
    {
        var toneChanged = _toneInitialized && tone != _tone;
        var textChanged = !string.Equals(_text, text, StringComparison.Ordinal);
        var styleChanged = _foregroundColor != foregroundColor || !Equals(_fontFamily, fontFamily) || Math.Abs(_fontSize - fontSize) > 0.01;

        _successColor = successColor;
        _warningColor = warningColor;
        _accentColor = accentColor;
        _foregroundColor = foregroundColor;
        _fontFamily = fontFamily;
        _fontSize = fontSize;
        _tone = tone;
        _text = text;

        var fullMotion = animate && ArcMotion.IsFull(this);

        if (!_toneInitialized)
        {
            _currentToneColor = TargetToneColor();
            _toneInitialized = true;
        }
        else if (!fullMotion)
        {
            _currentToneColor = TargetToneColor();
        }

        if (textChanged || styleChanged || _textLayout is null)
        {
            RebuildTextLayout();
            var newW = _textLayout?.WidthIncludingTrailingWhitespace ?? 0.0;
            if (_currentTextWidth <= 0 || !fullMotion || !textChanged)
            {
                _currentTextWidth = newW;
                _targetTextWidth = newW;
                _widthElapsed = 1.0;
                _textEnterElapsed = 1.0;
            }
            else if (Math.Abs(newW - _currentTextWidth) > 0.5)
            {
                _widthStart = _currentTextWidth;
                _targetTextWidth = newW;
                _widthElapsed = 0.0;
                _textEnterElapsed = 0.0;
            }
            else
            {
                _textEnterElapsed = 0.0;
            }
            InvalidateMeasure();
        }

        if (toneChanged && fullMotion)
        {
            if (tone == ServerRackChipTone.Ok)
            {
                _popElapsed = 0.0;
                _ringElapsed = 0.0;
                _shakeElapsed = -1.0;
            }
            else if (tone == ServerRackChipTone.Warn)
            {
                _shakeElapsed = 0.0;
                _popElapsed = -1.0;
                _ringElapsed = -1.0;
            }
        }
        else if (!fullMotion)
        {
            _popElapsed = -1.0;
            _ringElapsed = -1.0;
            _shakeElapsed = -1.0;
        }

        UpdateLoopState();
        InvalidateVisual();
    }

    private Color TargetToneColor() => _tone switch
    {
        ServerRackChipTone.Warn => _warningColor,
        ServerRackChipTone.Busy => _accentColor,
        _ => _successColor
    };

    private void RebuildTextLayout()
    {
        _textLayout?.Dispose();
        var typeface = new Typeface(_fontFamily, FontStyle.Normal, FontWeight.Medium);
        _textLayout = new TextLayout(
            _text,
            typeface,
            _fontSize,
            new SolidColorBrush(_foregroundColor),
            TextAlignment.Left,
            TextWrapping.NoWrap,
            TextTrimming.None,
            fontFeatures: s_tabularNums);
    }

    private static readonly FontFeatureCollection s_tabularNums =
    [
        new FontFeature { Tag = "tnum", Value = 1 }
    ];

    private void UpdateLoopState()
    {
        var needsLoop = ArcMotion.IsFull(this) &&
            (_tone == ServerRackChipTone.Busy ||
             _popElapsed >= 0 ||
             _ringElapsed >= 0 ||
             _shakeElapsed >= 0 ||
             _widthElapsed < 1.0 ||
             _textEnterElapsed < 1.0 ||
             _currentToneColor != TargetToneColor());

        if (needsLoop)
        {
            _loop.Start();
        }
        else
        {
            _loop.Stop();
        }
    }

    private bool OnTick(double dt)
    {
        dt = Math.Min(0.05, Math.Max(0, dt));
        var active = false;

        // Smooth tone color transition (240ms standard)
        var target = TargetToneColor();
        if (_currentToneColor != target)
        {
            var alpha = 1.0 - Math.Exp(-dt / 0.08);
            _currentToneColor = Oklch.MixOklab(_currentToneColor, target, alpha);
            if (Math.Abs(_currentToneColor.R - target.R) <= 1 &&
                Math.Abs(_currentToneColor.G - target.G) <= 1 &&
                Math.Abs(_currentToneColor.B - target.B) <= 1)
            {
                _currentToneColor = target;
            }
            else
            {
                active = true;
            }
        }

        // Width spring animation (580ms CSS spring ease)
        if (_widthElapsed < 1.0)
        {
            _widthElapsed = Math.Min(1.0, _widthElapsed + dt / 0.58);
            var eased = ServerRackMath.CubicBezier(0.22, 1.0, 0.36, 1.0, _widthElapsed);
            _currentTextWidth = _widthStart + (_targetTextWidth - _widthStart) * eased;
            InvalidateMeasure();
            active = true;
        }
        else
        {
            _currentTextWidth = _targetTextWidth;
        }

        // Text enter animation (480ms ease-enter: translateY 5->0, opacity 0->1)
        if (_textEnterElapsed < 1.0)
        {
            _textEnterElapsed = Math.Min(1.0, _textEnterElapsed + dt / 0.48);
            active = true;
        }

        // Recovery pop (560ms: 1 -> 1.07 at 0.3 -> 1)
        if (_popElapsed >= 0)
        {
            _popElapsed += dt;
            if (_popElapsed >= 0.56)
            {
                _popElapsed = -1.0;
            }
            else
            {
                active = true;
            }
        }

        // Recovery ring bloom (800ms: scale 1 -> (1.35, 1.8), opacity 0.7 -> 0)
        if (_ringElapsed >= 0)
        {
            _ringElapsed += dt;
            if (_ringElapsed >= 0.80)
            {
                _ringElapsed = -1.0;
            }
            else
            {
                active = true;
            }
        }

        // Fault shake (420ms: 0, -3, 3, -2, 1, 0)
        if (_shakeElapsed >= 0)
        {
            _shakeElapsed += dt;
            if (_shakeElapsed >= 0.42)
            {
                _shakeElapsed = -1.0;
            }
            else
            {
                active = true;
            }
        }

        // Busy icon spin (1 turn per second)
        if (_tone == ServerRackChipTone.Busy)
        {
            _spinAngle = (_spinAngle + 360.0 * dt) % 360.0;
            active = true;
        }

        InvalidateVisual();
        return active;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_textLayout is null)
        {
            RebuildTextLayout();
            _currentTextWidth = _targetTextWidth = _textLayout?.WidthIncludingTrailingWhitespace ?? 0.0;
        }
        var w = PadLeft + IconSize + Gap + Math.Ceiling(_currentTextWidth) + PadRight;
        return new Size(w, PillHeight);
    }

    public override void Render(DrawingContext context)
    {
        var rect = new Rect(0, 0, Bounds.Width, PillHeight);
        if (rect.Width <= 0)
        {
            return;
        }

        var radius = PillHeight * 0.5;
        var toneColor = _toneInitialized ? _currentToneColor : TargetToneColor();

        // Compute chip-level transform (pop or shake)
        var chipMatrix = Matrix.Identity;
        if (_popElapsed >= 0)
        {
            var p = ServerRackMath.Clamp(_popElapsed / 0.56);
            double scale;
            if (p <= 0.3)
            {
                var e = ServerRackMath.CubicBezier(0.22, 1.0, 0.36, 1.0, p / 0.3);
                scale = 1.0 + 0.07 * e;
            }
            else
            {
                var e = ServerRackMath.CubicBezier(0.22, 1.0, 0.36, 1.0, (p - 0.3) / 0.7);
                scale = 1.07 - 0.07 * e;
            }
            var cx = rect.Width * 0.5;
            var cy = rect.Height * 0.5;
            chipMatrix = Matrix.CreateTranslation(-cx, -cy) * Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(cx, cy);
        }
        else if (_shakeElapsed >= 0)
        {
            var p = ServerRackMath.Clamp(_shakeElapsed / 0.42);
            double[] keys = [0, -3, 3, -2, 1, 0];
            var seg = p * (keys.Length - 1);
            var idx = Math.Min(keys.Length - 2, (int)seg);
            var frac = seg - idx;
            var eased = ServerRackMath.CubicBezier(0.22, 1.0, 0.36, 1.0, frac);
            var dx = keys[idx] + (keys[idx + 1] - keys[idx]) * eased;
            chipMatrix = Matrix.CreateTranslation(dx, 0);
        }

        using (context.PushTransform(chipMatrix))
        {
            var iconScale = IconSize / 24.0;
            if (_cachedBgBrush is null || _cachedBrushColor != toneColor)
            {
                _cachedBrushColor = toneColor;
                _cachedBgBrush = new ImmutableSolidColorBrush(Oklch.WithAlpha(toneColor, 0.11));
                var solidTone = new ImmutableSolidColorBrush(toneColor);
                _cachedIconPen = new ImmutablePen(solidTone, 1.75 / iconScale, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
                Array.Clear(_cachedRingPens);
            }

            // Expanding recovery ring
            if (_ringElapsed >= 0)
            {
                var rp = ServerRackMath.CubicBezier(0.16, 1.0, 0.3, 1.0, _ringElapsed / 0.80);
                var sx = 1.0 + 0.35 * rp;
                var sy = 1.0 + 0.80 * rp;
                var ringAlpha = 0.7 * (1.0 - rp);
                var ringStep = ServerRackRenderCache.QuantizeOpacity(ringAlpha);
                if (ringStep > 0)
                {
                    var ringPen = _cachedRingPens[ringStep] ??= new ImmutablePen(
                        new ImmutableSolidColorBrush(toneColor, ringStep / (double)ServerRackRenderCache.OpacitySteps),
                        1.5);
                    var cx = rect.Width * 0.5;
                    var cy = rect.Height * 0.5;
                    var ringMatrix = Matrix.CreateTranslation(-cx, -cy) * Matrix.CreateScale(sx, sy) * Matrix.CreateTranslation(cx, cy);
                    using (context.PushTransform(ringMatrix))
                    {
                        context.DrawRectangle(null, ringPen, rect, radius, radius);
                    }
                }
            }

            // Pill background (11% tint)
            context.DrawRectangle(_cachedBgBrush, null, rect, radius, radius);

            // Lucide status icon (16x16, strokeWidth 1.75 in 24x24 viewBox)
            var iconX = PadLeft;
            var iconY = (PillHeight - IconSize) * 0.5;
            var glyph = _tone switch
            {
                ServerRackChipTone.Warn => s_warnGlyph,
                ServerRackChipTone.Busy => s_busyGlyph,
                _ => s_okGlyph
            };
            var iconMatrix = Matrix.CreateScale(iconScale, iconScale) * Matrix.CreateTranslation(iconX, iconY);
            if (_tone == ServerRackChipTone.Busy && ArcMotion.IsFull(this))
            {
                var cx = iconX + IconSize * 0.5;
                var cy = iconY + IconSize * 0.5;
                iconMatrix *= Matrix.CreateTranslation(-cx, -cy) * Matrix.CreateRotation(_spinAngle * Math.PI / 180.0) * Matrix.CreateTranslation(cx, cy);
            }
            using (context.PushTransform(iconMatrix))
            {
                context.DrawGeometry(null, _cachedIconPen, glyph);
            }

            // Clipped text slot with rise + fade enter
            if (_textLayout is not null)
            {
                var slotX = PadLeft + IconSize + Gap;
                var slotW = Math.Max(0, rect.Width - slotX - PadRight);
                var clipRect = new Rect(slotX - 1, 0, slotW + 2, PillHeight);
                using (context.PushClip(clipRect))
                {
                    var enterEased = _textEnterElapsed >= 1.0
                        ? 1.0
                        : ServerRackMath.CubicBezier(0.16, 1.0, 0.3, 1.0, _textEnterElapsed);
                    var offsetY = (1.0 - enterEased) * 5.0;
                    var textY = (PillHeight - _textLayout.Height) * 0.5 + offsetY;
                    using var op = enterEased < 0.995 ? context.PushOpacity(enterEased) : default;
                    _textLayout.Draw(context, new Point(slotX, textY));
                }
            }
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _loop.Stop();
        _textLayout?.Dispose();
        _textLayout = null;
    }
}
