using Avalonia;

namespace TKCode.Arc;

/// <summary>
/// Geometry and motion-amplitude tokens of <see cref="ManifestoScroll"/>: editorial paddings, fluid display type bounds,
/// ghost opacity, word reveal offsets, signature dimensions and progress rail sizing. Colors, radii and font families
/// come from ArcDesign tokens in the theme.
/// </summary>
[ControlDesignToken]
internal sealed class ManifestoScrollToken : AbstractControlDesignToken
{
    /// <summary>Padding around the manifesto frame at wide widths (48 56).</summary>
    public Thickness SectionPadding { get; set; }

    /// <summary>Padding around the manifesto frame below <see cref="CompactWidth"/> (20 32).</summary>
    public Thickness CompactSectionPadding { get; set; }

    /// <summary>Maximum width of the editorial content column including rail (920).</summary>
    public double ContentMaxWidth { get; set; }

    /// <summary>Width below which the block switches to <c>:compact</c> spacing and a shorter rail (640).</summary>
    public double CompactWidth { get; set; }

    /// <summary>Minimum height of the manifesto stage frame (480).</summary>
    public double FrameMinHeight { get; set; }

    /// <summary>Preferred maximum height of the default manifesto stage frame (760).</summary>
    public double FrameMaxHeight { get; set; }

    /// <summary>Smallest fluid display font size for manifesto words on narrow containers (30).</summary>
    public double MinDisplayFontSize { get; set; }

    /// <summary>Largest fluid display font size for manifesto words on wide containers (64).</summary>
    public double MaxDisplayFontSize { get; set; }

    /// <summary>Line height multiplier for the editorial display typography (1.18).</summary>
    public double DisplayLineHeightFactor { get; set; }

    /// <summary>Resting opacity of unrevealed upcoming words (0.24).</summary>
    public double GhostOpacity { get; set; }

    /// <summary>Vertical rise distance (px) each word eases from as it illuminates in full motion (14).</summary>
    public double WordOffsetY { get; set; }

    /// <summary>Maximum initial editorial tilt angle (degrees) before a word settles into its slot (2.2).</summary>
    public double WordTiltDegrees { get; set; }

    /// <summary>Maximum drawn width of the handwritten signature curve (220).</summary>
    public double SignatureWidth { get; set; }

    /// <summary>Drawn height of the handwritten signature curve (60).</summary>
    public double SignatureHeight { get; set; }

    /// <summary>Stroke thickness of the handwritten signature ink (2.2).</summary>
    public double SignatureStrokeWidth { get; set; }

    /// <summary>Vertical spacing between the manifesto body and the signature section (36).</summary>
    public double SignatureTopGap { get; set; }

    /// <summary>Width reserved on the trailing edge for the interactive progress rail (44).</summary>
    public double RailWidth { get; set; }

    /// <summary>Maximum track height of the progress rail on wide viewports (220).</summary>
    public double RailMaxHeight { get; set; }

    /// <summary>Maximum track height of the progress rail on narrow viewports (132).</summary>
    public double CompactRailMaxHeight { get; set; }

    /// <summary>Outset margin of the keyboard focus ring (-4).</summary>
    public Thickness FocusRingMargin { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        SectionPadding = new Thickness(48, 56);
        CompactSectionPadding = new Thickness(20, 32);
        ContentMaxWidth = 920;
        CompactWidth = 640;
        FrameMinHeight = 480;
        FrameMaxHeight = 760;
        MinDisplayFontSize = 30;
        MaxDisplayFontSize = 64;
        DisplayLineHeightFactor = 1.18;
        GhostOpacity = 0.24;
        WordOffsetY = 14;
        WordTiltDegrees = 2.2;
        SignatureWidth = 220;
        SignatureHeight = 60;
        SignatureStrokeWidth = 2.2;
        SignatureTopGap = 36;
        RailWidth = 44;
        RailMaxHeight = 220;
        CompactRailMaxHeight = 132;
        FocusRingMargin = new Thickness(-4);
    }
}
