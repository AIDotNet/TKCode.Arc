using Avalonia;

namespace TKCode.Arc;

/// <summary>
/// Geometry tokens of <see cref="ZoomIntoUi"/>: section paddings, header constraints, stage heights, caption deck
/// spacing, and step pill geometry. Colors, radii, shadows, and typography come from ArcDesign tokens in the theme.
/// </summary>
[ControlDesignToken]
internal sealed class ZoomIntoUiToken : AbstractControlDesignToken
{
    /// <summary>The section's padding at standard widths (24 64).</summary>
    public Thickness SectionPadding { get; set; }

    /// <summary>The section's padding below the compact width (16 40).</summary>
    public Thickness CompactSectionPadding { get; set; }

    /// <summary>Maximum width of the section's centered column (1120).</summary>
    public double ContentMaxWidth { get; set; }

    /// <summary>Maximum width of the optional section heading block (640).</summary>
    public double HeaderMaxWidth { get; set; }

    /// <summary>Vertical spacing between heading and subtitle (12).</summary>
    public double HeaderGap { get; set; }

    /// <summary>Space between the optional header and the stage card (0 0 0 32).</summary>
    public Thickness HeaderMargin { get; set; }

    /// <summary>Line height of the section heading at standard widths (44).</summary>
    public double TitleLineHeight { get; set; }

    /// <summary>Line height of the section heading below the compact width (34).</summary>
    public double CompactTitleLineHeight { get; set; }

    /// <summary>Preferred height of the interactive product stage viewport (480).</summary>
    public double StageHeight { get; set; }

    /// <summary>Height of the stage viewport below the compact width (300).</summary>
    public double CompactStageHeight { get; set; }

    /// <summary>Padding of the synchronized caption and step controls deck (24 20).</summary>
    public Thickness DeckPadding { get; set; }

    /// <summary>Padding of the caption and controls deck below the compact width (16 14).</summary>
    public Thickness CompactDeckPadding { get; set; }

    /// <summary>Line height of the active stop caption title (28).</summary>
    public double CaptionTitleLineHeight { get; set; }

    /// <summary>Line height of the active stop caption description (22).</summary>
    public double CaptionBodyLineHeight { get; set; }

    /// <summary>Padding inside each clickable zoom-level step pill (12 7).</summary>
    public Thickness PillPadding { get; set; }

    /// <summary>Gap between adjacent zoom-level step pills (6).</summary>
    public double PillGap { get; set; }

    /// <summary>Height of the thin tour progress track across the caption deck (3).</summary>
    public double ProgressTrackHeight { get; set; }

    /// <inheritdoc />
    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        SectionPadding = new Thickness(24, 64);
        CompactSectionPadding = new Thickness(16, 40);
        ContentMaxWidth = 1120;
        HeaderMaxWidth = 640;
        HeaderGap = 12;
        HeaderMargin = new Thickness(0, 0, 0, 32);
        TitleLineHeight = 44;
        CompactTitleLineHeight = 34;
        StageHeight = 480;
        CompactStageHeight = 300;
        DeckPadding = new Thickness(24, 20);
        CompactDeckPadding = new Thickness(16, 14);
        CaptionTitleLineHeight = 28;
        CaptionBodyLineHeight = 22;
        PillPadding = new Thickness(12, 7);
        PillGap = 6;
        ProgressTrackHeight = 3;
    }
}
