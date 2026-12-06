using Avalonia;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>
/// Geometry and accent-independent neutral surface colors for <see cref="OfficesMap"/>. Accent colors, status colors,
/// typography, and radii come directly from ArcDesign tokens.
/// </summary>
[ControlDesignToken]
internal sealed class OfficesMapToken : AbstractControlDesignToken
{
    /// <summary>The section's outer padding on desktop (24 72).</summary>
    public Thickness SectionPadding { get; set; }

    /// <summary>The section's outer padding below 620px width (16 40).</summary>
    public Thickness CompactSectionPadding { get; set; }

    /// <summary>Maximum content width of the block (1120).</summary>
    public double ContentMaxWidth { get; set; }

    /// <summary>Maximum width of the heading and subtitle column (640).</summary>
    public double HeaderMaxWidth { get; set; }

    /// <summary>Vertical spacing between heading and subtitle (10).</summary>
    public double HeaderGap { get; set; }

    /// <summary>Heading line height on desktop (44).</summary>
    public double TitleLineHeight { get; set; }

    /// <summary>Heading line height below 620px width (34).</summary>
    public double CompactTitleLineHeight { get; set; }

    /// <summary>Inset padding around the dotted world map inside its frame (16).</summary>
    public Thickness MapPadding { get; set; }

    /// <summary>Width-to-height aspect ratio of the world map stage (2.15).</summary>
    public double MapAspectRatio { get; set; }

    /// <summary>Minimum height of the world map stage (240).</summary>
    public double MapMinHeight { get; set; }

    /// <summary>Width of the floating detail card on desktop (316).</summary>
    public double CardWidth { get; set; }

    /// <summary>Inner padding of the floating and docked office detail card (18).</summary>
    public Thickness CardPadding { get; set; }

    /// <summary>Translucent raised card surface over the dotted map (96% raised neutral).</summary>
    public Color CardBackground { get; set; }

    /// <summary>Quiet neutral surface tint behind the dotted world map.</summary>
    public Color MapSurfaceBackground { get; set; }

    /// <summary>Diameter of the open/closed status dot in the summary pill and card (7).</summary>
    public double StatusDotSize { get; set; }

    /// <summary>Hit-test radius around each office beacon in pixels (22).</summary>
    public double MarkerHitRadius { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        var n = ArcPalette.Neutrals(isDarkMode);
        SectionPadding = new Thickness(24, 72);
        CompactSectionPadding = new Thickness(16, 40);
        ContentMaxWidth = 1120;
        HeaderMaxWidth = 640;
        HeaderGap = 10;
        TitleLineHeight = 44;
        CompactTitleLineHeight = 34;
        MapPadding = new Thickness(16);
        MapAspectRatio = 2.15;
        MapMinHeight = 240;
        CardWidth = 316;
        CardPadding = new Thickness(18);
        CardBackground = Oklch.WithAlpha(n.SurfaceRaised, isDarkMode ? 0.96 : 0.97);
        MapSurfaceBackground = Oklch.MixOklab(n.Surface, n.SurfaceMuted, isDarkMode ? 0.48 : 0.38);
        StatusDotSize = 7;
        MarkerHitRadius = 22;
    }
}
