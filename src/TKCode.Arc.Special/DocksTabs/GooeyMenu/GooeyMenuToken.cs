using Avalonia;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>
/// Geometry and accent-independent derived colors of <see cref="GooeyMenu"/>: trigger and bubble sizing, glyph sizing,
/// label pill spacing and neutral pill surfaces. Accent colors, shadows, radii and fonts come from the ArcDesign tokens
/// in the theme.
/// </summary>
[ControlDesignToken]
internal sealed class GooeyMenuToken : AbstractControlDesignToken
{
    /// <summary>Default diameter of the round trigger button in px.</summary>
    public double TriggerSize { get; set; }

    /// <summary>Ratio of each action bubble's diameter to the trigger diameter (0.8 by default: 44.8 px for a 56 px trigger).</summary>
    public double BubbleScale { get; set; }

    /// <summary>Default edge-to-edge gap between bubbles at rest in px.</summary>
    public double Gap { get; set; }

    /// <summary>Size of the trigger's 24 × 24 stroked glyph in px.</summary>
    public double TriggerGlyphSize { get; set; }

    /// <summary>Size of an action bubble's 24 × 24 stroked glyph in px.</summary>
    public double ItemGlyphSize { get; set; }

    /// <summary>Stroke thickness of the trigger and action glyphs in 24-unit viewBox coordinates.</summary>
    public double GlyphStrokeThickness { get; set; }

    /// <summary>Space between a bubble's outer edge and its floating label pill in px.</summary>
    public double LabelOffset { get; set; }

    /// <summary>Padding inside a floating label pill.</summary>
    public Thickness LabelPadding { get; set; }

    /// <summary>Minimum height of a floating label pill in px.</summary>
    public double LabelHeight { get; set; }

    /// <summary>Maximum width of a label pill's text before ellipsis in px.</summary>
    public double LabelMaxWidth { get; set; }

    /// <summary>Gap between the label text and its optional shortcut key cap in px.</summary>
    public double ShortcutGap { get; set; }

    /// <summary>Distance between a bubble's outer edge and its keyboard focus ring in px.</summary>
    public double FocusRingOffset { get; set; }

    /// <summary>Stroke thickness of the keyboard focus ring around a focused action bubble in px.</summary>
    public double FocusRingThickness { get; set; }

    /// <summary>Margin of the trigger's <c>LazyFocusRing</c> (negative: sits outside the round trigger).</summary>
    public Thickness TriggerFocusRingMargin { get; set; }

    /// <summary>Fill of the floating label pills (a slightly translucent raised neutral surface).</summary>
    public Color LabelFill { get; set; }

    /// <summary>Hairline border of the floating label pills.</summary>
    public Color LabelBorder { get; set; }

    /// <summary>Fill of the small shortcut key cap inside a label pill.</summary>
    public Color ShortcutFill { get; set; }

    /// <summary>Text color inside a shortcut key cap.</summary>
    public Color ShortcutInk { get; set; }

    /// <summary>Glyph color on a danger-marked action bubble (white in light mode, page background in dark mode).</summary>
    public Color DangerInk { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        var n = ArcPalette.Neutrals(isDarkMode);
        TriggerSize = 56;
        BubbleScale = 0.8;
        Gap = 14;
        TriggerGlyphSize = 22;
        ItemGlyphSize = 18;
        GlyphStrokeThickness = 1.9;
        LabelOffset = 12;
        LabelPadding = new Thickness(11, 5);
        LabelHeight = 28;
        LabelMaxWidth = 160;
        ShortcutGap = 6;
        FocusRingOffset = 3;
        FocusRingThickness = 2;
        TriggerFocusRingMargin = new Thickness(-4);
        LabelFill = Oklch.WithAlpha(n.SurfaceRaised, isDarkMode ? 0.92 : 0.96);
        LabelBorder = Oklch.WithAlpha(n.BorderStrong, isDarkMode ? 0.55 : 0.45);
        ShortcutFill = Oklch.WithAlpha(n.Foreground, isDarkMode ? 0.12 : 0.07);
        ShortcutInk = n.TextMuted;
        DangerInk = n.Background;
    }
}
