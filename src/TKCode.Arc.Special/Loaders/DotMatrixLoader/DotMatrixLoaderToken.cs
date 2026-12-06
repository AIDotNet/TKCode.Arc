namespace TKCode.Arc;

/// <summary>
/// Geometry and track-opacity tokens of <see cref="DotMatrixLoader"/> (Arc dot matrix loader, design reference):
/// a 48 px square by default (with 32 / 64 / 96 px presets), drawn on a 70 unit viewBox whose dots scale proportionally
/// to the cell pitch. Accent, Success, Danger and text colors come from ArcDesign tokens in the theme.
/// </summary>
[ControlDesignToken]
internal sealed class DotMatrixLoaderToken : AbstractControlDesignToken
{
    /// <summary>Side length in px for <see cref="DotMatrixLoaderSize.Small"/> (32).</summary>
    public double SmallSize { get; set; }

    /// <summary>Default side length in px for <see cref="DotMatrixLoaderSize.Medium"/> (48).</summary>
    public double DefaultSize { get; set; }

    /// <summary>Side length in px for <see cref="DotMatrixLoaderSize.Large"/> (64).</summary>
    public double LargeSize { get; set; }

    /// <summary>Side length in px for <see cref="DotMatrixLoaderSize.ExtraLarge"/> (96).</summary>
    public double ExtraLargeSize { get; set; }

    /// <summary>Minimum (inactive track) dot radius as a fraction of one cell pitch (0.15).</summary>
    public double MinDotRadiusRatio { get; set; }

    /// <summary>Maximum (full active loading) dot radius as a fraction of one cell pitch (0.34).</summary>
    public double MaxDotRadiusRatio { get; set; }

    /// <summary>Resting dot radius of a resolved check or cross glyph dot as a fraction of one cell pitch (0.36).</summary>
    public double GlyphDotRadiusRatio { get; set; }

    /// <summary>Subtle base opacity of inactive loading dots so the grid reads as an LED matrix without noise.</summary>
    public double TrackOpacity { get; set; }

    /// <summary>Gap in px between the dot grid and the optional visible label (8).</summary>
    public double LabelGap { get; set; }

    /// <summary>Font size in px of the optional visible label (13).</summary>
    public double LabelFontSize { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        SmallSize = 32;
        DefaultSize = 48;
        LargeSize = 64;
        ExtraLargeSize = 96;
        MinDotRadiusRatio = 0.15;
        MaxDotRadiusRatio = 0.34;
        GlyphDotRadiusRatio = 0.36;
        TrackOpacity = isDarkMode ? 0.16 : 0.13;
        LabelGap = 8;
        LabelFontSize = 13;
    }
}
