using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>
/// Geometry and accent-independent neutral tokens for <see cref="LensRange"/>. Semantic colors, accents, shadows,
/// radii and fonts come from <c>ArcDesignTokenResource</c> in <c>LensRangeTheme.axaml</c>.
/// </summary>
[ControlDesignToken]
internal sealed class LensRangeToken : AbstractControlDesignToken
{
    /// <summary>Vertical gap between the visible label and the bubble/scale surface.</summary>
    public double HeaderGap { get; set; }

    /// <summary>Line height of the visible label above the scale.</summary>
    public double LabelLineHeight { get; set; }

    /// <summary>Height of the floating value bubble pills.</summary>
    public double BubbleHeight { get; set; }

    /// <summary>Vertical space reserved above the tick scale for the floating value bubbles and their pointer tails.</summary>
    public double BubbleLaneHeight { get; set; }

    /// <summary>Horizontal padding inside each value bubble around its formatted text.</summary>
    public double BubbleHorizontalPadding { get; set; }

    /// <summary>Font size of the value bubble text.</summary>
    public double BubbleFontSize { get; set; }

    /// <summary>Subtle border around each floating value bubble: <c>color-mix(in oklab, var(--background) 14%, var(--foreground))</c>.</summary>
    public Color BubbleBorderColor { get; set; }

    /// <summary>Height of the interactive magnifying tick scale row (touch-friendly 44px hit lane).</summary>
    public double ScaleHeight { get; set; }

    /// <summary>Resting height of minor ticks outside the magnifying lens.</summary>
    public double MinorTickHeight { get; set; }

    /// <summary>Resting height of major ticks (every fifth tick and both ends) outside the lens.</summary>
    public double MajorTickHeight { get; set; }

    /// <summary>Peak height a tick swells to right under a dragged thumb's lens.</summary>
    public double MagnifiedTickHeight { get; set; }

    /// <summary>Resting stroke width of each scale tick.</summary>
    public double TickWidth { get; set; }

    /// <summary>Minor ticks outside the selected range: <c>color-mix(in oklab, var(--foreground) 22%, transparent)</c>.</summary>
    public Color TickColor { get; set; }

    /// <summary>Major ticks outside the selected range: <c>color-mix(in oklab, var(--foreground) 36%, transparent)</c>.</summary>
    public Color MajorTickColor { get; set; }

    /// <summary>Resting width of each vertical capsule thumb.</summary>
    public double ThumbWidth { get; set; }

    /// <summary>Resting height of each vertical capsule thumb.</summary>
    public double ThumbRestHeight { get; set; }

    /// <summary>Full height of a vertical capsule thumb while dragged.</summary>
    public double ThumbDragHeight { get; set; }

    /// <summary>Crisp hairline border around each thumb capsule.</summary>
    public Color ThumbBorderColor { get; set; }

    /// <summary>Resting diameter of each magnetic preset stop dot under the tick baseline.</summary>
    public double PresetStopDiameter { get; set; }

    /// <summary>Resting color of preset stop dots outside the range.</summary>
    public Color PresetDotColor { get; set; }

    /// <summary>Gap between the scale lane and the clickable preset label row below it.</summary>
    public double PresetRowTopGap { get; set; }

    /// <summary>Height of the clickable preset label row.</summary>
    public double PresetRowHeight { get; set; }

    /// <summary>Opacity applied to the whole control when disabled.</summary>
    public double DisabledOpacity { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        var n = ArcPalette.Neutrals(isDarkMode);
        HeaderGap = 10;
        LabelLineHeight = 19.6;
        BubbleHeight = 26;
        BubbleLaneHeight = 36;
        BubbleHorizontalPadding = 9;
        BubbleFontSize = 12;
        BubbleBorderColor = Oklch.MixOklab(n.Foreground, n.Background, 0.14);
        ScaleHeight = 44;
        MinorTickHeight = 11;
        MajorTickHeight = 16;
        MagnifiedTickHeight = 36;
        TickWidth = 1.5;
        TickColor = Oklch.WithAlpha(n.Foreground, 0.22);
        MajorTickColor = Oklch.WithAlpha(n.Foreground, 0.36);
        ThumbWidth = 7;
        ThumbRestHeight = 28;
        ThumbDragHeight = 38;
        ThumbBorderColor = Oklch.WithAlpha(n.Foreground, isDarkMode ? 0.18 : 0.14);
        PresetStopDiameter = 5;
        PresetDotColor = Oklch.WithAlpha(n.Foreground, 0.30);
        PresetRowTopGap = 10;
        PresetRowHeight = 24;
        DisabledOpacity = 0.5;
    }
}
