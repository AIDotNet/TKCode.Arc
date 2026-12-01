using Avalonia.Media;

namespace TKCode.Arc;

[ControlDesignToken]
internal sealed class WindowCaptionButtonsToken : AbstractControlDesignToken
{
    /// <summary>Width and height of minimize, maximize and close.</summary>
    public double ButtonSize { get; set; }

    /// <summary>Between two buttons.</summary>
    public double ButtonSpacing { get; set; }

    /// <summary>The minimize and close glyphs.</summary>
    public double GlyphSize { get; set; }

    /// <summary>The maximize square is drawn smaller than the other glyphs so it reads at the same weight.</summary>
    public double MaximizeGlyphSize { get; set; }

    /// <summary>The restore glyph (two squares).</summary>
    public double RestoreGlyphSize { get; set; }

    /// <summary>Width of a button in the Rectangle shape (its height is its bar's).</summary>
    public double RectangleButtonWidth { get; set; }

    /// <summary>The glyph of the close button under the pointer in the Rectangle shape, on the solid danger fill: white in light mode, the dark background color in dark mode.</summary>
    public Color RectangleCloseHoverForeground { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        ButtonSize = 30;
        ButtonSpacing = 4;
        GlyphSize = 15;
        MaximizeGlyphSize = 13;
        RestoreGlyphSize = 14;
        RectangleButtonWidth = 46;
        // Light danger is a deep red (white reads on it); dark danger is a light salmon, so the glyph goes dark there.
        RectangleCloseHoverForeground = isDarkMode ? ArcPalette.Neutrals(true).Background : Colors.White;
    }
}
