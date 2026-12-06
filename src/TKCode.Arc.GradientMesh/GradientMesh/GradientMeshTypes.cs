using System.Globalization;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>Display and interaction mode of a <see cref="GradientMesh"/> control.</summary>
public enum GradientMeshMode
{
    /// <summary>
    /// Full interactive mesh gradient editor with draggable point handles, floating frosted-glass inspector,
    /// canvas hint, and CSS/PNG export actions.
    /// </summary>
    Editor,

    /// <summary>
    /// Pure live mesh gradient filling its container edge-to-edge with no handles, inspector, hint, border, or
    /// corner radius; ignores pointer input, is hidden from assistive technology, and smoothly blends changes.
    /// </summary>
    Background
}

/// <summary>Output format emitted by <see cref="GradientMesh.Exported"/>.</summary>
public enum GradientMeshExportFormat
{
    /// <summary>CSS stylesheet snippet matching the rendered mesh gradient, optional drift keyframes, and film grain.</summary>
    Css,

    /// <summary>High-resolution PNG raster image encoded as raw bytes.</summary>
    Png
}

/// <summary>
/// A single color point on a <see cref="GradientMesh"/> canvas. Points paint from bottom to top in list order, so
/// later points layer on top of earlier ones. Coordinates are normalized fractions of the canvas from the top-left.
/// </summary>
public sealed class GradientMeshPoint
{
    private static int s_nextId;
    private string _id;

    /// <summary>Creates a new point with default position and spread.</summary>
    public GradientMeshPoint()
    {
        _id = NextId();
        Color = Color.Parse("#FF5F3A");
        X = 0.5;
        Y = 0.5;
        Spread = 0.65;
    }

    /// <summary>Creates a new point with explicit color, normalized coordinates, spread, and optional metadata.</summary>
    /// <param name="color">Color of the radial gradient lobe.</param>
    /// <param name="x">Horizontal fraction of the canvas (0 at left edge, 1 at right edge).</param>
    /// <param name="y">Vertical fraction of the canvas (0 at top edge, 1 at bottom edge).</param>
    /// <param name="spread">Normalized radial reach of the point (0.15 to 1.2; default 0.65).</param>
    /// <param name="name">Optional accessible name for this color; resolved from the palette when omitted.</param>
    /// <param name="id">Optional stable identifier; generated automatically when omitted.</param>
    public GradientMeshPoint(Color color, double x, double y, double spread = 0.65, string? name = null, string? id = null)
    {
        _id = string.IsNullOrWhiteSpace(id) ? NextId() : id;
        Color = color;
        X = ClampCoordinate(x);
        Y = ClampCoordinate(y);
        Spread = ClampSpread(spread);
        Name = name;
    }

    /// <summary>Stable identifier for this point across edits, animations, and snapshots.</summary>
    public string Id
    {
        get => _id;
        set => _id = string.IsNullOrWhiteSpace(value) ? NextId() : value;
    }

    /// <summary>Optional display and accessible name for the point's color (such as "Vermillion" or "Iris").</summary>
    public string? Name { get; set; }

    /// <summary>Color painted at the center of this point's radial lobe.</summary>
    public Color Color { get; set; }

    /// <summary>Horizontal position as a fraction of canvas width (0 to 1, left to right).</summary>
    public double X { get; set; }

    /// <summary>Vertical position as a fraction of canvas height (0 to 1, top to bottom).</summary>
    public double Y { get; set; }

    /// <summary>Normalized elliptical radius of the color lobe (0.15 to 1.2).</summary>
    public double Spread { get; set; }

    /// <summary>Upper-case CSS hex representation (<c>#RRGGBB</c>) of <see cref="Color"/>.</summary>
    public string Hex => GradientMeshDefaults.ToHex(Color);

    /// <summary>Returns an independent copy of this point with normalized coordinates and spread.</summary>
    public GradientMeshPoint Clone() => new(Color, ClampCoordinate(X), ClampCoordinate(Y), ClampSpread(Spread), Name, Id);

    internal static string NextId() => $"pt-{Interlocked.Increment(ref s_nextId)}";

    internal static double ClampCoordinate(double value) => double.IsFinite(value) ? Math.Clamp(value, 0.0, 1.0) : 0.5;

    internal static double ClampSpread(double value) =>
        double.IsFinite(value) ? Math.Clamp(value, GradientMeshDefaults.MinSpread, GradientMeshDefaults.MaxSpread) : 0.65;
}

/// <summary>A named color swatch offered in the <see cref="GradientMesh"/> floating glass inspector.</summary>
public sealed class GradientMeshSwatch
{
    /// <summary>Creates an empty swatch for XAML initialization.</summary>
    public GradientMeshSwatch()
    {
        Name = string.Empty;
        Color = Colors.White;
    }

    /// <summary>Creates a named color swatch.</summary>
    /// <param name="name">Accessible swatch name (read by screen readers and attached to points that pick it).</param>
    /// <param name="color">Swatch color.</param>
    public GradientMeshSwatch(string name, Color color)
    {
        Name = name ?? string.Empty;
        Color = color;
    }

    /// <summary>Human-readable and accessible name of the swatch.</summary>
    public string Name { get; set; }

    /// <summary>Color applied when this swatch is chosen.</summary>
    public Color Color { get; set; }

    /// <summary>Upper-case CSS hex representation (<c>#RRGGBB</c>) of <see cref="Color"/>.</summary>
    public string Hex => GradientMeshDefaults.ToHex(Color);
}

/// <summary>
/// Immutable snapshot of a <see cref="GradientMesh"/> design emitted by <see cref="GradientMesh.Changed"/> and
/// returned by <see cref="GradientMesh.GetSnapshot"/>.
/// </summary>
public sealed class GradientMeshValue
{
    /// <summary>Creates a snapshot of the mesh gradient configuration.</summary>
    /// <param name="baseColor">Background base color behind all gradient points.</param>
    /// <param name="grain">Film grain amount (0 to 1).</param>
    /// <param name="isAnimated">Whether seamless drift animation is enabled.</param>
    /// <param name="points">Ordered list of gradient points from bottom to top.</param>
    public GradientMeshValue(Color baseColor, double grain, bool isAnimated, IReadOnlyList<GradientMeshPoint> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        BaseColor = baseColor;
        Grain = double.IsFinite(grain) ? Math.Clamp(grain, 0.0, 1.0) : 0.0;
        IsAnimated = isAnimated;
        Points = points;
    }

    /// <summary>Base background color behind every gradient point.</summary>
    public Color BaseColor { get; }

    /// <summary>Upper-case CSS hex representation (<c>#RRGGBB</c>) of <see cref="BaseColor"/>.</summary>
    public string BaseHex => GradientMeshDefaults.ToHex(BaseColor);

    /// <summary>Film grain intensity from 0 (none) to 1 (strongest).</summary>
    public double Grain { get; }

    /// <summary>Whether seamless drift animation is active.</summary>
    public bool IsAnimated { get; }

    /// <summary>Ordered gradient points from bottom layer to top layer.</summary>
    public IReadOnlyList<GradientMeshPoint> Points { get; }
}

/// <summary>Event data for <see cref="GradientMesh.Changed"/>.</summary>
public sealed class GradientMeshChangedEventArgs : RoutedEventArgs
{
    /// <summary>Creates event arguments carrying the updated mesh snapshot.</summary>
    /// <param name="routedEvent">The routed event identifier.</param>
    /// <param name="value">Snapshot of the mesh design after the change.</param>
    public GradientMeshChangedEventArgs(RoutedEvent routedEvent, GradientMeshValue value)
        : base(routedEvent)
    {
        ArgumentNullException.ThrowIfNull(value);
        Value = value;
    }

    /// <summary>Snapshot of the saved design after the change.</summary>
    public GradientMeshValue Value { get; }
}

/// <summary>Event data for <see cref="GradientMesh.Exported"/>.</summary>
public sealed class GradientMeshExportedEventArgs : RoutedEventArgs
{
    /// <summary>Creates event arguments describing a CSS or PNG export.</summary>
    /// <param name="routedEvent">The routed event identifier.</param>
    /// <param name="format">Whether CSS text or PNG image bytes were exported.</param>
    /// <param name="css">Generated CSS text when <paramref name="format"/> is <see cref="GradientMeshExportFormat.Css"/>.</param>
    /// <param name="pngBytes">Encoded PNG bytes when <paramref name="format"/> is <see cref="GradientMeshExportFormat.Png"/>.</param>
    public GradientMeshExportedEventArgs(RoutedEvent routedEvent, GradientMeshExportFormat format, string? css, byte[]? pngBytes)
        : base(routedEvent)
    {
        Format = format;
        Css = css;
        PngBytes = pngBytes;
    }

    /// <summary>Export format that was produced.</summary>
    public GradientMeshExportFormat Format { get; }

    /// <summary>Generated CSS text when <see cref="Format"/> is <see cref="GradientMeshExportFormat.Css"/>; otherwise null.</summary>
    public string? Css { get; }

    /// <summary>Encoded PNG image bytes when <see cref="Format"/> is <see cref="GradientMeshExportFormat.Png"/>; otherwise null.</summary>
    public byte[]? PngBytes { get; }
}

internal static class GradientMeshDefaults
{
    public const int MinPoints = 2;
    public const int DefaultMaxPoints = 8;
    public const double MinSpread = 0.15;
    public const double MaxSpread = 1.2;
    public const double DefaultGrain = 0.3;
    public const double DefaultSpeed = 1.0;
    public const double LoopSeconds = 20.0;
    public const string DefaultHint = "Drag a point to move it. Double click to add one.";
    public const string DefaultLabel = "Gradient mesh";

    public static readonly Color DefaultBaseColor = Color.Parse("#F8EFE4");

    public static readonly IReadOnlyList<GradientMeshSwatch> DefaultPalette =
    [
        new("Vermillion", Color.Parse("#FF5F3A")),
        new("Apricot", Color.Parse("#FFB259")),
        new("Rose", Color.Parse("#F472B6")),
        new("Violet", Color.Parse("#8B5CF6")),
        new("Iris", Color.Parse("#5B6CFF")),
        new("Teal", Color.Parse("#14B8A6")),
        new("Sage", Color.Parse("#6EE7B7")),
        new("Ink", Color.Parse("#1B2150")),
        new("Cream", Color.Parse("#F8EFE4"))
    ];

    public static IReadOnlyList<GradientMeshPoint> CreateDefaultPoints() =>
    [
        new(Color.Parse("#1B2150"), 0.10, 0.92, 0.78, "Ink", "pt-ink"),
        new(Color.Parse("#5B6CFF"), 0.86, 0.16, 0.72, "Iris", "pt-iris"),
        new(Color.Parse("#FF5F3A"), 0.20, 0.20, 0.62, "Vermillion", "pt-vermillion"),
        new(Color.Parse("#FFB259"), 0.60, 0.64, 0.50, "Apricot", "pt-apricot"),
        new(Color.Parse("#F472B6"), 0.82, 0.80, 0.54, "Rose", "pt-rose")
    ];

    public static string ToHex(Color color)
        => string.Create(CultureInfo.InvariantCulture, $"#{color.R:X2}{color.G:X2}{color.B:X2}");

    public static bool SameRgb(Color a, Color b) => a.R == b.R && a.G == b.G && a.B == b.B;

    public static string ResolveName(Color color, IReadOnlyList<GradientMeshSwatch>? palette)
    {
        if (palette is not null)
        {
            for (var i = 0; i < palette.Count; i++)
            {
                if (SameRgb(palette[i].Color, color) && !string.IsNullOrWhiteSpace(palette[i].Name))
                {
                    return palette[i].Name;
                }
            }
        }
        for (var i = 0; i < DefaultPalette.Count; i++)
        {
            if (SameRgb(DefaultPalette[i].Color, color))
            {
                return DefaultPalette[i].Name;
            }
        }
        return ToHex(color);
    }

    public static bool TryParseHex(string? text, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }
        var span = text.AsSpan().Trim();
        if (span.Length > 0 && span[0] == '#')
        {
            span = span[1..];
        }
        if (span.Length == 3)
        {
            if (TryHexNibble(span[0], out var r) && TryHexNibble(span[1], out var g) && TryHexNibble(span[2], out var b))
            {
                color = Color.FromRgb((byte)(r * 17), (byte)(g * 17), (byte)(b * 17));
                return true;
            }
            return false;
        }
        if (span.Length == 6)
        {
            if (byte.TryParse(span[0..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r) &&
                byte.TryParse(span[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g) &&
                byte.TryParse(span[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
            {
                color = Color.FromRgb(r, g, b);
                return true;
            }
        }
        return false;
    }

    private static bool TryHexNibble(char ch, out int value)
    {
        if (ch is >= '0' and <= '9')
        {
            value = ch - '0';
            return true;
        }
        if (ch is >= 'a' and <= 'f')
        {
            value = 10 + (ch - 'a');
            return true;
        }
        if (ch is >= 'A' and <= 'F')
        {
            value = 10 + (ch - 'A');
            return true;
        }
        value = 0;
        return false;
    }

    private readonly record struct RandomScheme(Color Base, Color[] Colors, double MinGrain, double MaxGrain);

    private static readonly RandomScheme[] s_schemes =
    [
        // Warm Editorial (Cream + Ink, Iris, Vermillion, Apricot, Rose)
        new(Color.Parse("#F8EFE4"),
            [Color.Parse("#1B2150"), Color.Parse("#5B6CFF"), Color.Parse("#FF5F3A"), Color.Parse("#FFB259"), Color.Parse("#F472B6")],
            0.20, 0.38),
        // Aurora Midnight (Deep obsidian + electric teal, cobalt, violet, mint)
        new(Color.Parse("#0B1026"),
            [Color.Parse("#1D4ED8"), Color.Parse("#14B8A6"), Color.Parse("#8B5CF6"), Color.Parse("#6EE7B7"), Color.Parse("#38BDF8"), Color.Parse("#F472B6")],
            0.22, 0.44),
        // Kyoto Dawn (Porcelain mist + vermillion, apricot, rose, lilac, indigo)
        new(Color.Parse("#FAF5F0"),
            [Color.Parse("#FF5F3A"), Color.Parse("#F472B6"), Color.Parse("#FFB259"), Color.Parse("#A78BFA"), Color.Parse("#312E81")],
            0.16, 0.34),
        // Botanical Silk (Alabaster + forest emerald, sage, teal, warm gold)
        new(Color.Parse("#F2F7F4"),
            [Color.Parse("#0F766E"), Color.Parse("#34D399"), Color.Parse("#14B8A6"), Color.Parse("#F59E0B"), Color.Parse("#1B2150")],
            0.18, 0.36),
        // Velvet Dusk (Plum charcoal + coral, rose, violet, amber, iris)
        new(Color.Parse("#171123"),
            [Color.Parse("#7C3AED"), Color.Parse("#EC4899"), Color.Parse("#FF5F3A"), Color.Parse("#FFB259"), Color.Parse("#5B6CFF")],
            0.24, 0.46),
        // Nordic Ice (Cool snow + sky, iris, teal, lavender, deep slate)
        new(Color.Parse("#EEF4FA"),
            [Color.Parse("#1E3A8A"), Color.Parse("#5B6CFF"), Color.Parse("#38BDF8"), Color.Parse("#8B5CF6"), Color.Parse("#2DD4BF")],
            0.14, 0.30),
        // Solar Terracotta (Warm sand + rust, vermillion, marigold, rose, espresso)
        new(Color.Parse("#FBF1E6"),
            [Color.Parse("#431407"), Color.Parse("#EA580C"), Color.Parse("#FF5F3A"), Color.Parse("#FBBF24"), Color.Parse("#FB7185")],
            0.25, 0.45),
        // Cobalt Atelier (Deep navy + iris, cyan, violet, coral accent)
        new(Color.Parse("#0F172A"),
            [Color.Parse("#3B82F6"), Color.Parse("#6366F1"), Color.Parse("#06B6D4"), Color.Parse("#F43F5E"), Color.Parse("#A855F7")],
            0.20, 0.40)
    ];

    public static (Color BaseColor, List<GradientMeshPoint> Points, double Grain, int SchemeIndex) GenerateRandomDesign(
        int maxPoints,
        int previousSchemeIndex,
        IReadOnlyList<GradientMeshSwatch>? palette)
    {
        var rng = Random.Shared;
        var schemeIndex = rng.Next(s_schemes.Length);
        if (s_schemes.Length > 1 && schemeIndex == previousSchemeIndex)
        {
            schemeIndex = (schemeIndex + 1 + rng.Next(s_schemes.Length - 1)) % s_schemes.Length;
        }
        var scheme = s_schemes[schemeIndex];

        var clampedMax = Math.Clamp(maxPoints, MinPoints, DefaultMaxPoints);
        var minCount = Math.Min(3, clampedMax);
        var maxCount = Math.Min(6, clampedMax);
        var count = minCount == maxCount ? minCount : rng.Next(minCount, maxCount + 1);

        // Shuffle colors from the chosen scheme with gentle OKLCH hue/lightness variation so repeat visits stay fresh.
        var colorPool = new List<Color>(scheme.Colors);
        for (var i = colorPool.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (colorPool[i], colorPool[j]) = (colorPool[j], colorPool[i]);
        }

        // Stratified angular layout around canvas perimeter/interior so points create rich, non-clumped compositions.
        var angleOffset = rng.NextDouble() * Math.PI * 2.0;
        var points = new List<GradientMeshPoint>(count);
        for (var i = 0; i < count; i++)
        {
            var baseColor = colorPool[i % colorPool.Count];
            var (l, c, h) = Oklch.FromColor(baseColor);
            var jittered = c > 0.02
                ? Oklch.ToColor(
                    Math.Clamp(l + (rng.NextDouble() - 0.5) * 0.06, 0.14, 0.92),
                    Math.Clamp(c + (rng.NextDouble() - 0.5) * 0.03, 0.02, 0.32),
                    (h + (rng.NextDouble() - 0.5) * 14.0 + 360.0) % 360.0)
                : baseColor;

            var angle = angleOffset + (i + (rng.NextDouble() - 0.5) * 0.45) * (Math.PI * 2.0 / count);
            var radial = i == count - 1 && count >= 5
                ? 0.14 + rng.NextDouble() * 0.20
                : 0.30 + rng.NextDouble() * 0.22;
            var x = Math.Clamp(0.5 + Math.Cos(angle) * radial, 0.08, 0.92);
            var y = Math.Clamp(0.5 + Math.Sin(angle) * radial, 0.08, 0.92);
            var spread = Math.Round(0.46 + rng.NextDouble() * 0.38, 2);
            var name = ResolveName(jittered, palette);
            points.Add(new GradientMeshPoint(jittered, Math.Round(x, 3), Math.Round(y, 3), spread, name));
        }

        var grain = Math.Round(scheme.MinGrain + rng.NextDouble() * (scheme.MaxGrain - scheme.MinGrain), 2);
        return (scheme.Base, points, grain, schemeIndex);
    }
}
