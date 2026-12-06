using Avalonia;

namespace TKCode.Arc;

/// <summary>
/// Geometry and spacing tokens of <see cref="LogoField"/>; colors, radii, shadows and fonts come from ArcDesign tokens.
/// </summary>
[ControlDesignToken]
internal sealed class LogoFieldToken : AbstractControlDesignToken
{
    /// <summary>Outer section padding on wide viewports (24 64).</summary>
    public Thickness SectionPadding { get; set; }

    /// <summary>Outer section padding below 760 wide (16 44).</summary>
    public Thickness CompactSectionPadding { get; set; }

    /// <summary>Maximum width of the centered block column (1120).</summary>
    public double ContentMaxWidth { get; set; }

    /// <summary>Maximum width of the centered header copy (600).</summary>
    public double HeaderMaxWidth { get; set; }

    /// <summary>Space between the header and the magnetic logo wall (0 0 0 40).</summary>
    public Thickness HeaderMargin { get; set; }

    /// <summary>Spacing between the heading and subtitle (12).</summary>
    public double HeaderGap { get; set; }

    /// <summary>Inner padding of the magnetic field surface (28 32).</summary>
    public Thickness FieldPadding { get; set; }

    /// <summary>Inner padding of the magnetic field surface in compact mode (16 20).</summary>
    public Thickness CompactFieldPadding { get; set; }

    /// <summary>Gap between adjacent logo cells in the grid (14).</summary>
    public double GridGap { get; set; }

    /// <summary>Gap between adjacent logo cells in compact mode (10).</summary>
    public double CompactGridGap { get; set; }

    /// <summary>Height of each logo cell on wide viewports (96).</summary>
    public double TileHeight { get; set; }

    /// <summary>Height of each logo cell on compact viewports (84).</summary>
    public double CompactTileHeight { get; set; }

    /// <summary>Vector brand mark box size in logo tiles (28).</summary>
    public double MarkSize { get; set; }

    /// <summary>Vector brand mark box size in compact viewports (24).</summary>
    public double CompactMarkSize { get; set; }

    /// <summary>Maximum width of the expanded case study card (560).</summary>
    public double CaseStudyMaxWidth { get; set; }

    /// <summary>Inner padding of the case study card (28 26).</summary>
    public Thickness CaseStudyPadding { get; set; }

    /// <summary>Inner padding of the case study card on narrow viewports (20 20).</summary>
    public Thickness CompactCaseStudyPadding { get; set; }

    /// <summary>Display heading line height at wide width (42).</summary>
    public double TitleLineHeight { get; set; }

    /// <summary>Display heading line height at compact width (34).</summary>
    public double CompactTitleLineHeight { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        SectionPadding = new Thickness(24, 64);
        CompactSectionPadding = new Thickness(16, 44);
        ContentMaxWidth = 1120;
        HeaderMaxWidth = 600;
        HeaderMargin = new Thickness(0, 0, 0, 40);
        HeaderGap = 12;
        FieldPadding = new Thickness(28, 32);
        CompactFieldPadding = new Thickness(16, 20);
        GridGap = 14;
        CompactGridGap = 10;
        TileHeight = 96;
        CompactTileHeight = 84;
        MarkSize = 28;
        CompactMarkSize = 24;
        CaseStudyMaxWidth = 560;
        CaseStudyPadding = new Thickness(28, 26);
        CompactCaseStudyPadding = new Thickness(20, 20);
        TitleLineHeight = 42;
        CompactTitleLineHeight = 34;
    }
}
