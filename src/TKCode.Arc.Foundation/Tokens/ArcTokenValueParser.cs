using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace TKCode.Arc;

/// <summary>
/// Parsers and value conversions used by the generated token writers and override parsers. Every parser is culture
/// invariant, never throws, and uses no reflection. Enums are parsed by generated switches, not here.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class ArcTokenValueParser
{
    // One brush per color: a theme computes thousands of color tokens per apply and most keep their color, so the
    // published value is the same instance and the publisher's comparison is a reference check. Bounded so a stream of
    // unique colors (an accent picker dragged) cannot grow it without end; colors past the bound get a brush of their own.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<uint, ImmutableSolidColorBrush> s_brushes = new();
    private static int s_brushCount;
    private const int MaxCachedBrushes = 4096;

    // Stateless built-in easings shared across theme parses instead of allocating per override.
    private static readonly Easing s_linearEasing = new LinearEasing();
    private static readonly Easing s_quadraticEaseIn = new QuadraticEaseIn();
    private static readonly Easing s_quadraticEaseOut = new QuadraticEaseOut();
    private static readonly Easing s_quadraticEaseInOut = new QuadraticEaseInOut();
    private static readonly Easing s_cubicEaseIn = new CubicEaseIn();
    private static readonly Easing s_cubicEaseOut = new CubicEaseOut();
    private static readonly Easing s_cubicEaseInOut = new CubicEaseInOut();
    private static readonly Easing s_quarticEaseIn = new QuarticEaseIn();
    private static readonly Easing s_quarticEaseOut = new QuarticEaseOut();
    private static readonly Easing s_quarticEaseInOut = new QuarticEaseInOut();
    private static readonly Easing s_sineEaseIn = new SineEaseIn();
    private static readonly Easing s_sineEaseOut = new SineEaseOut();
    private static readonly Easing s_sineEaseInOut = new SineEaseInOut();
    private static readonly Easing s_exponentialEaseIn = new ExponentialEaseIn();
    private static readonly Easing s_exponentialEaseOut = new ExponentialEaseOut();
    private static readonly Easing s_exponentialEaseInOut = new ExponentialEaseInOut();

    /// <summary>Converts a color token to the resource value it is published as (an immutable solid color brush).</summary>
    /// <param name="color">The color.</param>
    public static object Brush(Color color)
    {
        var key = color.ToUInt32();
        if (s_brushes.TryGetValue(key, out var brush))
        {
            return brush;
        }
        brush = new ImmutableSolidColorBrush(color);
        if (Volatile.Read(ref s_brushCount) < MaxCachedBrushes)
        {
            if (s_brushes.TryAdd(key, brush))
            {
                Interlocked.Increment(ref s_brushCount);
                return brush;
            }
            if (s_brushes.TryGetValue(key, out var existing))
            {
                return existing;
            }
        }
        return brush;
    }

    /// <summary>Parses <c>#RGB</c>, <c>#ARGB</c>, <c>#RRGGBB</c>, <c>#AARRGGBB</c> or a known color name.</summary>
    public static bool TryParseColor(string text, out Color value) => Color.TryParse(text.AsSpan().Trim(), out value);

    /// <summary>Parses an invariant-culture number.</summary>
    public static bool TryParseDouble(string text, out double value)
        => double.TryParse(text.AsSpan().Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    /// <summary>Parses an invariant-culture integer.</summary>
    public static bool TryParseInt32(string text, out int value)
        => int.TryParse(text.AsSpan().Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);

    /// <summary>Parses <c>true</c> or <c>false</c> (any case).</summary>
    public static bool TryParseBoolean(string text, out bool value) => bool.TryParse(text.AsSpan().Trim(), out value);

    /// <summary>Parses a thickness: one, two or four numbers (<c>8</c>, <c>12,0</c>, <c>1,2,3,4</c>).</summary>
    public static bool TryParseThickness(string text, out Thickness value)
    {
        try
        {
            value = Thickness.Parse(text.Trim());
            return true;
        }
        catch (FormatException)
        {
        }
        catch (ArgumentException)
        {
        }
        value = default;
        return false;
    }

    /// <summary>Parses a corner radius: one or four numbers.</summary>
    public static bool TryParseCornerRadius(string text, out CornerRadius value)
    {
        try
        {
            value = CornerRadius.Parse(text.Trim());
            return true;
        }
        catch (FormatException)
        {
        }
        catch (ArgumentException)
        {
        }
        value = default;
        return false;
    }

    /// <summary>Parses box shadows in Avalonia syntax (<c>0 4 12 0 #20000000, inset 0 1 0 0 #10FFFFFF</c>), or <c>none</c>.</summary>
    public static bool TryParseBoxShadows(string text, out BoxShadows value)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0 || string.Equals(trimmed, "none", StringComparison.OrdinalIgnoreCase))
        {
            value = default;
            return true;
        }
        try
        {
            value = BoxShadows.Parse(trimmed);
            return true;
        }
        catch (FormatException)
        {
        }
        catch (ArgumentException)
        {
        }
        catch (IndexOutOfRangeException)
        {
        }
        value = default;
        return false;
    }

    /// <summary>Parses a font family list (<c>Inter, Segoe UI</c>) or a resource font (<c>avares://…#Name</c>).</summary>
    public static bool TryParseFontFamily(string text, out FontFamily value)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0)
        {
            value = FontFamily.Default;
            return false;
        }
        try
        {
            value = FontFamily.Parse(trimmed);
            return true;
        }
        catch (FormatException)
        {
        }
        catch (ArgumentException)
        {
        }
        value = FontFamily.Default;
        return false;
    }

    /// <summary>
    /// Parses a duration: <c>120ms</c>, <c>0.2s</c>, a bare number of milliseconds (<c>120</c>), or a
    /// <see cref="TimeSpan"/> in invariant format (<c>00:00:00.120</c>).
    /// </summary>
    public static bool TryParseTimeSpan(string text, out TimeSpan value)
    {
        var trimmed = text.AsSpan().Trim();
        if (trimmed.EndsWith("ms", StringComparison.OrdinalIgnoreCase))
        {
            if (double.TryParse(trimmed[..^2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var ms) && ms >= 0)
            {
                value = TimeSpan.FromMilliseconds(ms);
                return true;
            }
        }
        else if (trimmed.EndsWith("s", StringComparison.OrdinalIgnoreCase))
        {
            if (double.TryParse(trimmed[..^1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && s >= 0)
            {
                value = TimeSpan.FromSeconds(s);
                return true;
            }
        }
        else if (trimmed.IndexOf(':') < 0)
        {
            if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var bare) && bare >= 0)
            {
                value = TimeSpan.FromMilliseconds(bare);
                return true;
            }
        }
        else if (TimeSpan.TryParse(trimmed, CultureInfo.InvariantCulture, out value))
        {
            return true;
        }
        value = default;
        return false;
    }

    /// <summary>
    /// Parses an easing: a cubic bezier <c>x1,y1,x2,y2</c> (CSS <c>cubic-bezier</c> numbers) or the name of an Avalonia
    /// easing (<c>Linear</c>, <c>CubicEaseOut</c>, … with or without the <c>Easing</c> suffix).
    /// </summary>
    public static bool TryParseEasing(string text, out Easing value)
    {
        var trimmed = text.AsSpan().Trim();
        if (trimmed.IndexOf(',') >= 0)
        {
            Span<Range> ranges = stackalloc Range[5];
            var count = trimmed.Split(ranges, ',');
            if (count == 4
                && double.TryParse(trimmed[ranges[0]].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x1)
                && double.TryParse(trimmed[ranges[1]].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var y1)
                && double.TryParse(trimmed[ranges[2]].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x2)
                && double.TryParse(trimmed[ranges[3]].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var y2)
                && x1 is >= 0 and <= 1 && x2 is >= 0 and <= 1)
            {
                value = new SplineEasing(new KeySpline(x1, y1, x2, y2));
                return true;
            }
            value = s_linearEasing;
            return false;
        }
        var name = trimmed.EndsWith("Easing", StringComparison.OrdinalIgnoreCase)
            ? trimmed[..^"Easing".Length]
            : trimmed;
        Easing? easing = null;
        if (name.Equals("Linear", StringComparison.OrdinalIgnoreCase)) easing = s_linearEasing;
        else if (name.Equals("QuadraticEaseIn", StringComparison.OrdinalIgnoreCase)) easing = s_quadraticEaseIn;
        else if (name.Equals("QuadraticEaseOut", StringComparison.OrdinalIgnoreCase)) easing = s_quadraticEaseOut;
        else if (name.Equals("QuadraticEaseInOut", StringComparison.OrdinalIgnoreCase)) easing = s_quadraticEaseInOut;
        else if (name.Equals("CubicEaseIn", StringComparison.OrdinalIgnoreCase)) easing = s_cubicEaseIn;
        else if (name.Equals("CubicEaseOut", StringComparison.OrdinalIgnoreCase)) easing = s_cubicEaseOut;
        else if (name.Equals("CubicEaseInOut", StringComparison.OrdinalIgnoreCase)) easing = s_cubicEaseInOut;
        else if (name.Equals("QuarticEaseIn", StringComparison.OrdinalIgnoreCase)) easing = s_quarticEaseIn;
        else if (name.Equals("QuarticEaseOut", StringComparison.OrdinalIgnoreCase)) easing = s_quarticEaseOut;
        else if (name.Equals("QuarticEaseInOut", StringComparison.OrdinalIgnoreCase)) easing = s_quarticEaseInOut;
        else if (name.Equals("SineEaseIn", StringComparison.OrdinalIgnoreCase)) easing = s_sineEaseIn;
        else if (name.Equals("SineEaseOut", StringComparison.OrdinalIgnoreCase)) easing = s_sineEaseOut;
        else if (name.Equals("SineEaseInOut", StringComparison.OrdinalIgnoreCase)) easing = s_sineEaseInOut;
        else if (name.Equals("ExponentialEaseIn", StringComparison.OrdinalIgnoreCase)) easing = s_exponentialEaseIn;
        else if (name.Equals("ExponentialEaseOut", StringComparison.OrdinalIgnoreCase)) easing = s_exponentialEaseOut;
        else if (name.Equals("ExponentialEaseInOut", StringComparison.OrdinalIgnoreCase)) easing = s_exponentialEaseInOut;
        value = easing ?? s_linearEasing;
        return easing is not null;
    }
}
