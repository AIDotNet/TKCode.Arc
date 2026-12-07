using Avalonia;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>
/// Geometry, perspective, blur and theme-neutral surface tokens for <see cref="FolderStack"/>. Accent-reactive colors
/// (such as the folder back plate) are mixed at runtime from the active <c>Accent</c> design token.
/// </summary>
[ControlDesignToken]
internal sealed class FolderStackToken : AbstractControlDesignToken
{
    /// <summary>Default height of the folder stack stage (400px).</summary>
    public double StageHeight { get; set; }

    /// <summary>Height reserved below the front flap for the folder name and file count (52px).</summary>
    public double LabelZoneHeight { get; set; }

    /// <summary>Width of the folder back plate (188px).</summary>
    public double BackWidth { get; set; }

    /// <summary>Visible height of the folder back plate above the front flap rim (26px).</summary>
    public double BackLipHeight { get; set; }

    /// <summary>Width of the folder back tab (74px).</summary>
    public double BackTabWidth { get; set; }

    /// <summary>Height of the folder back tab above the back plate top edge (12px).</summary>
    public double BackTabHeight { get; set; }

    /// <summary>Width of the frosted glass front flap (196px).</summary>
    public double FrontWidth { get; set; }

    /// <summary>Height of the frosted glass front flap (108px).</summary>
    public double FrontHeight { get; set; }

    /// <summary>3D perspective distance for the hinged front flap (520px).</summary>
    public double FlapPerspective { get; set; }

    /// <summary>Natural width of each photo card before scale (200px).</summary>
    public double CardWidth { get; set; }

    /// <summary>Natural height of each photo card before scale (250px).</summary>
    public double CardHeight { get; set; }

    /// <summary>Backdrop blur radius of the frosted glass front flap (14px).</summary>
    public double FlapBlurRadius { get; set; }

    /// <summary>Backdrop blur radius of the preview scrim (8px).</summary>
    public double ScrimBlurRadius { get; set; }

    /// <summary>Negative margin placing the keyboard focus ring outside interactive elements.</summary>
    public Thickness FocusRingMargin { get; set; }

    /// <summary>Neutral base color mixed in OKLab with Accent for the folder back plate.</summary>
    public Color BackBaseColor { get; set; }

    /// <summary>Subtle inner edge color of the folder back plate and tab.</summary>
    public Color BackEdgeColor { get; set; }

    /// <summary>Translucent fill color of the frosted glass front flap.</summary>
    public Color GlassFillColor { get; set; }

    /// <summary>Subtle inner rim color of the frosted glass front flap.</summary>
    public Color GlassEdgeColor { get; set; }

    /// <summary>Top highlight color of the frosted glass front flap and gloss sheen.</summary>
    public Color GlassHighlightColor { get; set; }

    /// <summary>Drop shadow cast by the frosted glass front flap.</summary>
    public BoxShadows FlapShadow { get; set; }

    /// <summary>Subtle hairline rim around each photo card.</summary>
    public Color CardEdgeColor { get; set; }

    /// <summary>Drop shadow cast by each photo card.</summary>
    public BoxShadows CardShadow { get; set; }

    /// <summary>Scrim tint drawn behind a previewed card when transparency is enabled.</summary>
    public Color ScrimColor { get; set; }

    /// <summary>Scrim tint drawn behind a previewed card when reduced transparency is active.</summary>
    public Color ScrimSolidColor { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        var neutrals = ArcPalette.Neutrals(isDarkMode);

        StageHeight = 400;
        LabelZoneHeight = 52;
        BackWidth = 188;
        BackLipHeight = 26;
        BackTabWidth = 74;
        BackTabHeight = 12;
        FrontWidth = 196;
        FrontHeight = 108;
        FlapPerspective = 520;
        CardWidth = 200;
        CardHeight = 250;
        FlapBlurRadius = 14;
        ScrimBlurRadius = 8;
        FocusRingMargin = new Thickness(-3);

        // Matches uiarc.dev CSS tokens:
        // Light: oklch(97% 0 0) base mixed 22% with Accent; Dark: oklch(26% 0 0) base mixed 44% with Accent.
        BackBaseColor = isDarkMode
            ? Oklch.ToColor(0.26, 0, 0)
            : Oklch.ToColor(0.97, 0, 0);
        BackEdgeColor = isDarkMode
            ? Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF)   // oklch(100% 0 0 / 0.07)
            : Color.FromArgb(0x12, 0x00, 0x00, 0x00);  // oklch(0% 0 0 / 0.07)

        GlassFillColor = isDarkMode
            ? Oklch.ToColor(0.22, 0, 0, 0.58)
            : Color.FromArgb(0x9E, 0xFF, 0xFF, 0xFF);  // oklch(100% 0 0 / 0.62)
        GlassEdgeColor = isDarkMode
            ? Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)   // oklch(100% 0 0 / 0.10)
            : Color.FromArgb(0x14, 0x00, 0x00, 0x00);  // oklch(0% 0 0 / 0.08)
        GlassHighlightColor = isDarkMode
            ? Color.FromArgb(0x29, 0xFF, 0xFF, 0xFF)   // oklch(100% 0 0 / 0.16)
            : Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF);  // oklch(100% 0 0 / 0.95)

        FlapShadow = isDarkMode
            ? new BoxShadows(
                new BoxShadow { OffsetY = 12, Blur = 30, Color = Color.FromArgb(0x73, 0x00, 0x00, 0x00) },
                [new BoxShadow { OffsetY = 1, Blur = 3, Color = Color.FromArgb(0x4D, 0x00, 0x00, 0x00) }])
            : new BoxShadows(
                new BoxShadow { OffsetY = 10, Blur = 28, Color = Color.FromArgb(0x14, 0x00, 0x00, 0x00) },
                [new BoxShadow { OffsetY = 1, Blur = 3, Color = Color.FromArgb(0x0D, 0x00, 0x00, 0x00) }]);

        CardEdgeColor = isDarkMode
            ? Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)   // oklch(100% 0 0 / 0.08)
            : Color.FromArgb(0x0F, 0x00, 0x00, 0x00);  // oklch(0 0 0 / 0.06)

        CardShadow = isDarkMode
            ? new BoxShadows(new BoxShadow { OffsetY = 12, Blur = 32, Color = Color.FromArgb(0x73, 0x00, 0x00, 0x00) })
            : new BoxShadows(new BoxShadow { OffsetY = 10, Blur = 30, Color = Color.FromArgb(0x24, 0x00, 0x00, 0x00) });

        ScrimColor = Oklch.WithAlpha(neutrals.Background, 0.62);
        ScrimSolidColor = Oklch.WithAlpha(neutrals.Background, 0.92);
    }
}
