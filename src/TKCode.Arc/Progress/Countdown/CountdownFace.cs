using System.Globalization;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;

namespace TKCode.Arc;

/// <summary>
/// The running face of a <see cref="Countdown"/>, drawn directly: every digit is a clipped wheel whose window feathers
/// at the top and bottom, turning the short way round (00 → 59 is one step down on a six-digit tens wheel) with a blur
/// that grows with its offset (P14, P29). The first values roll in from zero on a smooth spring, staggered per digit
/// (P18); each later second turns on the snappy spring. Large shows unit names under the digits and colons between
/// groups; compact shows one line with a quiet unit letter after each group.
/// </summary>
internal sealed class CountdownFace : Control
{
    public static readonly StyledProperty<CountdownVariant> VariantProperty =
        AvaloniaProperty.Register<CountdownFace, CountdownVariant>(nameof(Variant));

    public static readonly StyledProperty<FontFamily> DigitFontFamilyProperty =
        AvaloniaProperty.Register<CountdownFace, FontFamily>(nameof(DigitFontFamily), FontFamily.Default);

    public static readonly StyledProperty<double> DigitFontSizeProperty =
        AvaloniaProperty.Register<CountdownFace, double>(nameof(DigitFontSize), 40);

    public static readonly StyledProperty<FontWeight> DigitFontWeightProperty =
        AvaloniaProperty.Register<CountdownFace, FontWeight>(nameof(DigitFontWeight), FontWeight.Medium);

    public static readonly StyledProperty<FontFamily> NameFontFamilyProperty =
        AvaloniaProperty.Register<CountdownFace, FontFamily>(nameof(NameFontFamily), FontFamily.Default);

    public static readonly StyledProperty<double> NameFontSizeProperty =
        AvaloniaProperty.Register<CountdownFace, double>(nameof(NameFontSize), 12);

    public static readonly StyledProperty<FontWeight> NameFontWeightProperty =
        AvaloniaProperty.Register<CountdownFace, FontWeight>(nameof(NameFontWeight), FontWeight.Medium);

    /// <summary>Digit letter spacing in em (display tracking on the large variant).</summary>
    public static readonly StyledProperty<double> TrackingProperty =
        AvaloniaProperty.Register<CountdownFace, double>(nameof(Tracking));

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        AvaloniaProperty.Register<CountdownFace, IBrush?>(nameof(Foreground));

    public static readonly StyledProperty<IBrush?> MutedForegroundProperty =
        AvaloniaProperty.Register<CountdownFace, IBrush?>(nameof(MutedForeground));

    public static readonly StyledProperty<bool> AreUnitLabelsVisibleProperty =
        AvaloniaProperty.Register<CountdownFace, bool>(nameof(AreUnitLabelsVisible), true);

    public static readonly StyledProperty<Func<CountdownUnits, string?>?> UnitLabelFormatterProperty =
        AvaloniaProperty.Register<CountdownFace, Func<CountdownUnits, string?>?>(nameof(UnitLabelFormatter));

    public CountdownVariant Variant { get => GetValue(VariantProperty); set => SetValue(VariantProperty, value); }
    public FontFamily DigitFontFamily { get => GetValue(DigitFontFamilyProperty); set => SetValue(DigitFontFamilyProperty, value); }
    public double DigitFontSize { get => GetValue(DigitFontSizeProperty); set => SetValue(DigitFontSizeProperty, value); }
    public FontWeight DigitFontWeight { get => GetValue(DigitFontWeightProperty); set => SetValue(DigitFontWeightProperty, value); }
    public FontFamily NameFontFamily { get => GetValue(NameFontFamilyProperty); set => SetValue(NameFontFamilyProperty, value); }
    public double NameFontSize { get => GetValue(NameFontSizeProperty); set => SetValue(NameFontSizeProperty, value); }
    public FontWeight NameFontWeight { get => GetValue(NameFontWeightProperty); set => SetValue(NameFontWeightProperty, value); }
    public double Tracking { get => GetValue(TrackingProperty); set => SetValue(TrackingProperty, value); }
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public IBrush? MutedForeground { get => GetValue(MutedForegroundProperty); set => SetValue(MutedForegroundProperty, value); }
    public bool AreUnitLabelsVisible { get => GetValue(AreUnitLabelsVisibleProperty); set => SetValue(AreUnitLabelsVisibleProperty, value); }
    public Func<CountdownUnits, string?>? UnitLabelFormatter { get => GetValue(UnitLabelFormatterProperty); set => SetValue(UnitLabelFormatterProperty, value); }

    private sealed class Wheel
    {
        public required string Key { get; init; }
        public int Base { get; set; } = 10;
        public int Digit { get; set; }
        public double Target { get; set; }
        public bool Revealed { get; set; }
        public MotionValue<double>? Position { get; set; }
        public MotionValue<double>? Presence { get; set; }
    }

    private sealed class Group
    {
        public required CountdownUnits Unit { get; init; }
        public List<Wheel> Wheels { get; } = new();
        public TextLayout? Name { get; set; }
        public bool NameResolved { get; set; }
        public double Width { get; set; }
    }

    private readonly List<Group> _groups = new();
    private readonly Dictionary<string, Wheel> _wheels = new(StringComparer.Ordinal);
    // TextLayout, not FormattedText: a cached FormattedText re-shapes on every Draw, and a rolling face draws ~16 texts a frame.
    private readonly TextLayout?[] _digits = new TextLayout?[10];
    private TextLayout? _colon;
    private double _cell;
    private double _availableWidth = double.PositiveInfinity;
    private IBrush? _feather;
    private double _featherHeight;
    private MotionValue<double>? _pending;

    static CountdownFace()
    {
        AffectsMeasure<CountdownFace>(VariantProperty, DigitFontFamilyProperty, DigitFontSizeProperty, DigitFontWeightProperty,
            NameFontFamilyProperty, NameFontSizeProperty, NameFontWeightProperty, TrackingProperty,
            AreUnitLabelsVisibleProperty, UnitLabelFormatterProperty);
        AffectsRender<CountdownFace>(ForegroundProperty, MutedForegroundProperty,
            AreUnitLabelsVisibleProperty, UnitLabelFormatterProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<CountdownFace>(false);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ForegroundProperty || change.Property == MutedForegroundProperty ||
            change.Property == DigitFontFamilyProperty || change.Property == DigitFontSizeProperty ||
            change.Property == DigitFontWeightProperty || change.Property == NameFontFamilyProperty ||
            change.Property == NameFontSizeProperty || change.Property == NameFontWeightProperty ||
            change.Property == TrackingProperty || change.Property == VariantProperty ||
            change.Property == AreUnitLabelsVisibleProperty || change.Property == UnitLabelFormatterProperty)
        {
            ClearTexts();
        }
    }

    private void ClearTexts()
    {
        for (var d = 0; d < _digits.Length; d++)
        {
            _digits[d]?.Dispose();
            _digits[d] = null;
        }
        _colon?.Dispose();
        _colon = null;
        _feather = null;
        foreach (var group in _groups)
        {
            group.Name?.Dispose();
            group.Name = null;
            group.NameResolved = false;
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ClearTexts();
    }

    /// <summary>Dims the digits to 0.3 until the clock is first read; the dim clears over the considered duration.</summary>
    public void SetPending(bool pending, bool animate)
    {
        var target = pending ? 0.3 : 1;
        _pending ??= CreateValue(target, measure: false);
        if (animate && IsLoaded && ArcMotion.IsFull(this))
        {
            _ = _pending.AnimateTo(target, MotionSpec.Tween(ArcMotionPresets.Considered, ArcEasings.Standard));
        }
        else
        {
            _pending.Jump(target);
        }
    }

    internal double DigitOpacity => _pending?.Value ?? 1;

    /// <summary>Digits currently targeted, left to right (tests and accessibility checks).</summary>
    internal string DisplayedDigits => string.Concat(_groups.SelectMany(g => g.Wheels).Select(w => w.Digit.ToString(CultureInfo.InvariantCulture)));

    /// <summary>Shows new values. The first values (and new wheels) roll in from zero; later changes turn the short way.</summary>
    public void SetParts(IReadOnlyList<CountdownPart> parts, bool animate)
    {
        var level = ArcMotion.GetEffectiveLevel(this);
        var full = animate && IsLoaded && level == ArcMotionLevel.Full;
        var structureChanged = parts.Count != _groups.Count || parts.Where((p, i) => _groups[i].Unit != p.Unit).Any();
        if (structureChanged)
        {
            foreach (var group in _groups)
            {
                group.Name?.Dispose();
            }
            _groups.Clear();
            foreach (var part in parts)
            {
                _groups.Add(new Group { Unit = part.Unit });
            }
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var g = 0; g < parts.Count; g++)
        {
            var part = parts[g];
            var group = _groups[g];
            var text = Math.Max(0, part.Value).ToString("00", CultureInfo.InvariantCulture);
            var wheels = new List<Wheel>(text.Length);
            for (var i = 0; i < text.Length; i++)
            {
                var key = $"{part.Unit}{text.Length - i}";
                seen.Add(key);
                var digit = text[i] - '0';
                var baseSize = CountdownTime.BaseFor(part.Unit, g == 0, text.Length, i);
                if (!_wheels.TryGetValue(key, out var wheel))
                {
                    wheel = new Wheel { Key = key, Base = baseSize };
                    wheel.Position = CreateValue(0, measure: false);
                    wheel.Presence = CreateValue(1, measure: false);
                    _wheels[key] = wheel;
                    if (full && group.Wheels.Count > 0)
                    {
                        // A column that appears later (a group gains a digit) fades in.
                        wheel.Presence.Jump(0);
                        _ = wheel.Presence.AnimateTo(1, MotionSpec.Spring(ArcSpring.Morph));
                    }
                }
                wheel.Base = baseSize;
                Turn(wheel, digit, Math.Min((g * 2 + i) * ArcMotionPresets.StaggerItem.TotalSeconds, 0.3), full, level);
                wheels.Add(wheel);
            }
            if (group.Wheels.Count != wheels.Count)
            {
                InvalidateMeasure();
            }
            group.Wheels.Clear();
            group.Wheels.AddRange(wheels);
        }
        foreach (var key in _wheels.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            _wheels.Remove(key);
        }
        if (structureChanged)
        {
            InvalidateMeasure();
        }
        InvalidateVisual();
    }

    private void Turn(Wheel wheel, int digit, double revealDelay, bool full, ArcMotionLevel level)
    {
        if (wheel.Digit == digit)
        {
            wheel.Revealed = true;
            return;
        }
        wheel.Target += CountdownTime.ShortestTurn(wheel.Digit, digit, wheel.Base);
        wheel.Digit = digit;
        var first = !wheel.Revealed;
        wheel.Revealed = true;
        if (!full || level != ArcMotionLevel.Full)
        {
            wheel.Position?.Jump(wheel.Target);
            return;
        }
        _ = wheel.Position?.AnimateTo(wheel.Target, first
            ? MotionSpec.Spring(ArcSpring.Smooth, TimeSpan.FromSeconds(revealDelay))
            : MotionSpec.Spring(ArcSpring.Snappy));
    }

    private MotionValue<double> CreateValue(double initial, bool measure)
    {
        var value = new MotionValue<double>(this, initial, MotionVectors.Double);
        value.Changed += _ =>
        {
            if (measure)
            {
                InvalidateMeasure();
            }
            InvalidateVisual();
        };
        return value;
    }

    private TextLayout Digit(int d)
    {
        if (_digits[d] is { } cached)
        {
            return cached;
        }
        var text = new TextLayout(d.ToString(CultureInfo.InvariantCulture),
            new Typeface(DigitFontFamily, FontStyle.Normal, DigitFontWeight), DigitFontSize, Foreground ?? Brushes.Black);
        _digits[d] = text;
        return text;
    }

    private TextLayout Colon() => _colon ??= new TextLayout(":",
        new Typeface(DigitFontFamily, FontStyle.Normal, DigitFontWeight), DigitFontSize, MutedForeground ?? Brushes.Gray);

    internal string? LabelText(CountdownUnits unit, bool compact)
    {
        if (!AreUnitLabelsVisible)
        {
            return null;
        }
        if (UnitLabelFormatter is { } formatter)
        {
            var custom = formatter(unit);
            return string.IsNullOrEmpty(custom) ? null : custom;
        }
        return CountdownTime.Name(unit, compact);
    }

    private TextLayout? NameOf(Group group, bool compact)
    {
        if (group.NameResolved)
        {
            return group.Name;
        }
        group.NameResolved = true;
        var text = LabelText(group.Unit, compact);
        if (text is null)
        {
            group.Name = null;
            return null;
        }
        group.Name = new TextLayout(
            text,
            new Typeface(compact ? DigitFontFamily : NameFontFamily, FontStyle.Normal, NameFontWeight), NameFontSize,
            MutedForeground ?? Brushes.Gray);
        return group.Name;
    }

    private bool HasAnyName(bool compact)
    {
        for (var g = 0; g < _groups.Count; g++)
        {
            if (NameOf(_groups[g], compact) is not null)
            {
                return true;
            }
        }
        return false;
    }

    private bool Compact => Variant == CountdownVariant.Compact;

    private double LineHeight => Compact ? DigitFontSize * 1.3 : DigitFontSize;

    private double ColonWidth => Colon().WidthIncludingTrailingWhitespace + 0.24 * DigitFontSize;

    private double CompactColonWidth => Colon().WidthIncludingTrailingWhitespace + 0.16 * DigitFontSize;

    protected override Size MeasureOverride(Size availableSize)
    {
        _availableWidth = availableSize.Width;
        var tracking = Tracking * DigitFontSize;
        var widest = 0.0;
        for (var d = 0; d < 10; d++)
        {
            widest = Math.Max(widest, Digit(d).WidthIncludingTrailingWhitespace);
        }
        _cell = widest + tracking;
        var compact = Compact;
        var anyName = HasAnyName(compact);
        var width = 0.0;
        for (var g = 0; g < _groups.Count; g++)
        {
            var group = _groups[g];
            var digits = group.Wheels.Count * _cell;
            var nameLayout = NameOf(group, compact);
            var name = nameLayout?.WidthIncludingTrailingWhitespace ?? 0;
            if (compact)
            {
                group.Width = digits + (nameLayout is not null ? 1 + name : 0);
                width += group.Width + (g > 0 ? (anyName ? 6 : CompactColonWidth) : 0);
            }
            else if (anyName)
            {
                // On a narrow card the names outgrow the digits; an even column floor keeps the colons evenly spaced.
                var container = double.IsInfinity(availableSize.Width) ? 4 * 60.0 + 1.6 * DigitFontSize : availableSize.Width;
                var floor = Math.Min((container - 1.6 * DigitFontSize) / 4, NameFontSize * 4.2);
                group.Width = Math.Max(Math.Max(digits, name), Math.Max(0, floor));
                width += group.Width + (g > 0 ? ColonWidth : 0);
            }
            else
            {
                group.Width = digits;
                width += group.Width + (g > 0 ? ColonWidth : 0);
            }
        }
        var height = compact ? LineHeight : anyName ? DigitFontSize + 6 + NameFontSize : DigitFontSize;
        return new Size(Math.Ceiling(width), Math.Ceiling(height));
    }

    public override void Render(DrawingContext context)
    {
        var compact = Compact;
        var anyName = HasAnyName(compact);
        var size = DigitFontSize;
        var x = 0.0;
        var digitTop = compact ? (LineHeight - size) / 2 : 0;
        for (var g = 0; g < _groups.Count; g++)
        {
            var group = _groups[g];
            if (g > 0)
            {
                if (compact && anyName)
                {
                    x += 6;
                }
                else
                {
                    var colon = Colon();
                    var pad = compact ? 0.08 * size : 0.12 * size;
                    using (context.PushOpacity(0.6))
                    {
                        colon.Draw(context, new Point(x + pad, digitTop + (size - colon.Height) / 2 - 0.06 * size));
                    }
                    x += compact ? CompactColonWidth : ColonWidth;
                }
            }
            var digitsWidth = group.Wheels.Count * _cell;
            var name = NameOf(group, compact);
            var digitsX = compact ? x : x + (group.Width - digitsWidth) / 2;
            for (var i = 0; i < group.Wheels.Count; i++)
            {
                DrawWheel(context, group.Wheels[i], new Rect(digitsX + i * _cell, digitTop, _cell, size));
            }
            if (name is not null)
            {
                if (compact)
                {
                    var digitBaseline = digitTop + (size - Digit(0).Height) / 2 + Digit(0).Baseline;
                    name.Draw(context, new Point(digitsX + digitsWidth + 1, digitBaseline - name.Baseline));
                }
                else
                {
                    name.Draw(context, new Point(x + (group.Width - name.WidthIncludingTrailingWhitespace) / 2,
                        size + 6 + (NameFontSize - name.Height) / 2));
                }
            }
            x += group.Width;
        }
    }

    private void DrawWheel(DrawingContext context, Wheel wheel, Rect cell)
    {
        var size = DigitFontSize;
        var feather = 0.16 * size;
        var window = new Rect(cell.X, cell.Y - feather, cell.Width, cell.Height + 2 * feather);
        if (_feather is null || Math.Abs(_featherHeight - window.Height) > 0.01)
        {
            _featherHeight = window.Height;
            var edge = Math.Clamp(1.5 * feather / window.Height, 0, 0.5);
            _feather = new ImmutableLinearGradientBrush(
                [
                    new ImmutableGradientStop(0, Colors.Transparent), new ImmutableGradientStop(edge, Colors.Black),
                    new ImmutableGradientStop(1 - edge, Colors.Black), new ImmutableGradientStop(1, Colors.Transparent)
                ],
                startPoint: new RelativePoint(0, 0, RelativeUnit.Relative), endPoint: new RelativePoint(0, 1, RelativeUnit.Relative));
        }
        var position = wheel.Position?.Value ?? wheel.Digit;
        var presence = Math.Clamp(wheel.Presence?.Value ?? 1, 0, 1) * Math.Clamp(DigitOpacity, 0, 1);
        var baseSize = wheel.Base;
        var nearest = Math.Round(position);
        if (presence >= 0.999 && Math.Abs(position - nearest) < 0.0005)
        {
            // At rest the glyph sits inside the mask's opaque band: draw it alone. Most wheels of a ticking face are at
            // rest, so a frame where the seconds roll records one text run per still wheel instead of four layers.
            var still = Digit((int)(((nearest % baseSize) + baseSize) % baseSize));
            still.Draw(context, new Point(cell.X + (cell.Width - still.WidthIncludingTrailingWhitespace) / 2, cell.Y + (size - still.Height) / 2));
            return;
        }
        using (context.PushOpacity(presence))
        using (context.PushClip(window))
        using (context.PushOpacityMask(_feather, window))
        {
            for (var d = 0; d < baseSize; d++)
            {
                var offset = (((d - position) % baseSize + baseSize * 1.5) % baseSize) - baseSize / 2.0;
                var abs = Math.Abs(offset);
                if (abs >= 1)
                {
                    continue;
                }
                var glyph = Digit(d);
                var origin = new Point(cell.X + (cell.Width - glyph.WidthIncludingTrailingWhitespace) / 2,
                    cell.Y + (size - glyph.Height) / 2 + offset * size);
                if (abs < 0.02)
                {
                    glyph.Draw(context, origin);
                    continue;
                }
                using (context.PushOpacity(1 - abs))
                {
                    var effect = ArcBlur.Get(abs * 2);
                    using (effect is null ? default(DrawingContext.PushedState?) : context.PushEffect(effect, cell.Translate(new Vector(0, offset * size))))
                    {
                        glyph.Draw(context, origin);
                    }
                }
            }
        }
    }
}

/// <summary>
/// The live mark of a finished <see cref="Countdown"/>: a success dot with a ring that swells to 2.6× and fades every
/// 2s (P21). It pulses only while attached, visible, on screen and at full motion (<see cref="LiveLoop"/>).
/// </summary>
internal sealed class CountdownPulse : Control
{
    public static readonly StyledProperty<IBrush?> FillProperty =
        AvaloniaProperty.Register<CountdownPulse, IBrush?>(nameof(Fill));

    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }

    private readonly LiveLoop _loop;
    private double _phase;

    static CountdownPulse()
    {
        AffectsRender<CountdownPulse>(FillProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<CountdownPulse>(false);
    }

    public CountdownPulse()
    {
        ClipToBounds = false;
        // P21: the Core loop pauses itself while detached, hidden, off screen or below full motion.
        _loop = new LiveLoop(this, dt =>
        {
            _phase = (_phase + dt / 2.0) % 1;
            InvalidateVisual();
            return true;
        });
        // Stopping redraws the plain dot.
        _loop.RunningChanged += _ => InvalidateVisual();
        _loop.Start();
    }

    internal bool IsPulsing => _loop.IsRunning;

    public override void Render(DrawingContext context)
    {
        var fill = Fill;
        if (fill is null)
        {
            return;
        }
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var r = Math.Min(Bounds.Width, Bounds.Height) / 2;
        context.DrawEllipse(fill, null, center, r, r);
        if (!_loop.IsRunning)
        {
            return;
        }
        // Keyframes: from { opacity .5; scale 1 } 70%, to { opacity 0; scale 2.6 } on the standard curve.
        var p = Math.Min(1, _phase / 0.7);
        var eased = ArcEasings.Standard.Ease(p);
        var opacity = 0.5 * (1 - eased);
        if (opacity <= 0.001)
        {
            return;
        }
        var scale = 1 + 1.6 * eased;
        using (context.PushOpacity(opacity))
        {
            context.DrawEllipse(fill, null, center, r * scale, r * scale);
        }
    }
}
