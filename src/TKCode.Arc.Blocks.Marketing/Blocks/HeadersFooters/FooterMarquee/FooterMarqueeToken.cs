using Avalonia;

namespace TKCode.Arc;

/// <summary>
/// Geometry tokens of the <see cref="FooterMarquee"/> block; colors, radii, borders and fonts come from ArcDesign tokens
/// in the theme.
/// </summary>
[ControlDesignToken]
internal sealed class FooterMarqueeToken : AbstractControlDesignToken
{
    /// <summary>Padding of the top brand-and-columns section on wide viewports (24, 48, 24, 40).</summary>
    public Thickness TopPadding { get; set; }

    /// <summary>Padding of the top section on narrow viewports (20, 36, 20, 28).</summary>
    public Thickness TopPaddingNarrow { get; set; }

    /// <summary>Horizontal gap between the intro and the link columns (48).</summary>
    public double TopGap { get; set; }

    /// <summary>Vertical gap between the intro and the link columns when stacked (36).</summary>
    public double TopGapStacked { get; set; }

    /// <summary>Gap between link columns on wide viewports (24).</summary>
    public double ColumnGap { get; set; }

    /// <summary>Vertical gap between link column rows in the two-column narrow layout (28).</summary>
    public double ColumnRowGapNarrow { get; set; }

    /// <summary>Horizontal gap between link columns in the two-column narrow layout (16).</summary>
    public double ColumnColumnGapNarrow { get; set; }

    /// <summary>Gap between a column title and its link list (12).</summary>
    public double ColumnTitleGap { get; set; }

    /// <summary>Vertical gap between links in a column (8).</summary>
    public double ColumnLinkGap { get; set; }

    /// <summary>Vertical gap between elements of the brand intro stack (12).</summary>
    public double IntroGap { get; set; }

    /// <summary>Gap between the brand star mark and the wordmark heading (8).</summary>
    public double BrandGap { get; set; }

    /// <summary>Size of the small editorial star mark beside the brand heading (16).</summary>
    public double BrandMarkSize { get; set; }

    /// <summary>Maximum width of the tagline paragraph (300).</summary>
    public double TaglineMaxWidth { get; set; }

    /// <summary>Diameter of the live indicator dot beside the headquarters clock (6).</summary>
    public double LocationDotSize { get; set; }

    /// <summary>Gap between the live indicator dot and the location clock text (8).</summary>
    public double LocationGap { get; set; }

    /// <summary>Vertical breathing room around each footer link (0, 2).</summary>
    public Thickness LinkPadding { get; set; }

    /// <summary>Size of the outward arrow glyph on external links (13).</summary>
    public double ExternalArrowSize { get; set; }

    /// <summary>Gap between the link text and the outward arrow (3).</summary>
    public double ExternalArrowGap { get; set; }

    /// <summary>Gap between a link label and its inline badge pill (6).</summary>
    public double BadgeGap { get; set; }

    /// <summary>Padding inside an inline link badge pill (6, 1).</summary>
    public Thickness BadgePadding { get; set; }

    /// <summary>Line height of 14px body text (19.6).</summary>
    public double LineHeightSM { get; set; }

    /// <summary>Line height of 16px brand heading text (22.4).</summary>
    public double LineHeightBase { get; set; }

    /// <summary>Line height of 14px column headings (15.4).</summary>
    public double HeadingLineHeight { get; set; }

    /// <summary>Letter spacing of body text (-0.16).</summary>
    public double BodyLetterSpacing { get; set; }

    /// <summary>Letter spacing of column headings (-0.42).</summary>
    public double HeadingLetterSpacing { get; set; }

    /// <summary>Padding of the bottom legal and utility bar on wide viewports (24, 18, 24, 24).</summary>
    public Thickness BottomPadding { get; set; }

    /// <summary>Padding of the bottom legal and utility bar on narrow viewports (20, 16, 20, 20).</summary>
    public Thickness BottomPaddingNarrow { get; set; }

    /// <summary>Vertical gap when the bottom row wraps onto two lines (12).</summary>
    public double BottomRowGap { get; set; }

    /// <summary>Minimum horizontal gap between start and end groups of the bottom row (24).</summary>
    public double BottomColumnGap { get; set; }

    /// <summary>Line spacing inside the bottom start/end wrap groups (8).</summary>
    public double GroupLineGap { get; set; }

    /// <summary>Item spacing inside the bottom start/end wrap groups (20).</summary>
    public double GroupItemGap { get; set; }

    /// <summary>Line spacing inside the inline legal links group (4).</summary>
    public double InlineLineGap { get; set; }

    /// <summary>Item spacing inside the inline legal links group (16).</summary>
    public double InlineItemGap { get; set; }

    /// <summary>Padding of the Pause and Back to top utility buttons (10, 6).</summary>
    public Thickness UtilityButtonPadding { get; set; }

    /// <summary>Gap between icon and label inside the utility buttons (6).</summary>
    public double UtilityButtonGap { get; set; }

    /// <summary>Glyph size inside the Pause and Back to top utility buttons (14).</summary>
    public double UtilityGlyphSize { get; set; }

    /// <summary>Negative margin placing the keyboard focus ring outside interactive links and buttons (-4).</summary>
    public Thickness FocusRingMargin { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        TopPadding = new Thickness(24, 48, 24, 40);
        TopPaddingNarrow = new Thickness(20, 36, 20, 28);
        TopGap = 48;
        TopGapStacked = 36;
        ColumnGap = 24;
        ColumnRowGapNarrow = 28;
        ColumnColumnGapNarrow = 16;
        ColumnTitleGap = 12;
        ColumnLinkGap = 8;
        IntroGap = 12;
        BrandGap = 8;
        BrandMarkSize = 16;
        TaglineMaxWidth = 300;
        LocationDotSize = 6;
        LocationGap = 8;
        LinkPadding = new Thickness(0, 2);
        ExternalArrowSize = 13;
        ExternalArrowGap = 3;
        BadgeGap = 6;
        BadgePadding = new Thickness(6, 1);
        LineHeightSM = 19.6;
        LineHeightBase = 22.4;
        HeadingLineHeight = 15.4;
        BodyLetterSpacing = -0.16;
        HeadingLetterSpacing = -0.42;
        BottomPadding = new Thickness(24, 18, 24, 24);
        BottomPaddingNarrow = new Thickness(20, 16, 20, 20);
        BottomRowGap = 12;
        BottomColumnGap = 24;
        GroupLineGap = 8;
        GroupItemGap = 20;
        InlineLineGap = 4;
        InlineItemGap = 16;
        UtilityButtonPadding = new Thickness(10, 6);
        UtilityButtonGap = 6;
        UtilityGlyphSize = 14;
        FocusRingMargin = new Thickness(-4);
    }
}
