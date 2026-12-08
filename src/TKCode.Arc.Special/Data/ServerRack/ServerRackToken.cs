using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>
/// Hardware surface colors and geometry constants of <see cref="ServerRack"/>. Activity LEDs, status chips and
/// sparklines take their hues from the theme's <c>Success</c>, <c>Warning</c> and <c>Series1</c> tokens.
/// </summary>
[ControlDesignToken]
internal sealed class ServerRackToken : AbstractControlDesignToken
{
    /// <summary>Top highlight of the powder-coated rack chassis.</summary>
    public Color FrameHighlightColor { get; set; }

    /// <summary>Midtone of the powder-coated rack chassis.</summary>
    public Color FrameColor { get; set; }

    /// <summary>Lower shade and plinth color of the rack chassis.</summary>
    public Color FrameShadowColor { get; set; }

    /// <summary>Dark recessed well behind the rack units.</summary>
    public Color CavityColor { get; set; }

    /// <summary>Upper brushed aluminum tone.</summary>
    public Color MetalHighlightColor { get; set; }

    /// <summary>Midtone brushed aluminum color.</summary>
    public Color MetalColor { get; set; }

    /// <summary>Lower brushed aluminum shade.</summary>
    public Color MetalShadowColor { get; set; }

    /// <summary>Top specular wash on brushed metal.</summary>
    public Color TopSheenColor { get; set; }

    /// <summary>Bottom shade wash on brushed metal.</summary>
    public Color BottomShadeColor { get; set; }

    /// <summary>Bright horizontal environment band on brushed metal.</summary>
    public Color EnvironmentHighlightColor { get; set; }

    /// <summary>Dark horizontal environment band on brushed metal.</summary>
    public Color EnvironmentShadowColor { get; set; }

    /// <summary>Top inset bevel highlight of a faceplate.</summary>
    public Color BevelHighlightColor { get; set; }

    /// <summary>Bottom and trailing inset bevel shadow of a faceplate.</summary>
    public Color BevelShadowColor { get; set; }

    /// <summary>Leading inset bevel highlight of a faceplate.</summary>
    public Color BevelSideColor { get; set; }

    /// <summary>Light side of the ear crease groove.</summary>
    public Color CreaseHighlightColor { get; set; }

    /// <summary>Dark side of the ear crease groove.</summary>
    public Color CreaseShadowColor { get; set; }

    /// <summary>Primary engraved text color on brushed metal.</summary>
    public Color InkColor { get; set; }

    /// <summary>Secondary engraved text color on brushed metal.</summary>
    public Color InkSoftColor { get; set; }

    /// <summary>Embossed text shadow color on brushed metal.</summary>
    public Color EmbossColor { get; set; }

    /// <summary>Vertical pixel offset of the engraved text emboss shadow (+1 light, -1 dark).</summary>
    public double EmbossOffsetY { get; set; }

    /// <summary>Dark interior of 1U vent slots.</summary>
    public Color VentHoleColor { get; set; }

    /// <summary>Bright edge highlight of 1U vent slots.</summary>
    public Color VentEdgeColor { get; set; }

    /// <summary>Peak specular highlight of the moving sheen.</summary>
    public Color SpecularColor { get; set; }

    /// <summary>Soft shoulder of the moving specular sheen.</summary>
    public Color SpecularSoftColor { get; set; }

    /// <summary>Bright metal tone of thumbscrews, handles and power buttons.</summary>
    public Color ScrewHighlightColor { get; set; }

    /// <summary>Midtone metal of thumbscrews, handles and power buttons.</summary>
    public Color ScrewColor { get; set; }

    /// <summary>Dark metal tone of thumbscrews, handles and power buttons.</summary>
    public Color ScrewShadowColor { get; set; }

    /// <summary>Cross-slot recess color of thumbscrews.</summary>
    public Color ScrewSlotColor { get; set; }

    /// <summary>Bezel ring around the faceplate power button.</summary>
    public Color PowerBezelColor { get; set; }

    /// <summary>Drop shadow cast beneath an extended drawer.</summary>
    public Color DropShadowColor { get; set; }

    /// <summary>Dimming veil over inactive units when a drawer is pulled out.</summary>
    public Color VeilColor { get; set; }

    /// <summary>Soft floor shadow under the rack plinth.</summary>
    public Color FloorShadowColor { get; set; }

    /// <summary>Maximum width of the physical rack inside the card.</summary>
    public double RackMaxWidth { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        RackMaxWidth = 640;

        if (isDarkMode)
        {
            FrameHighlightColor = Oklch.ToColor(0.25, 0, 0);
            FrameColor = Oklch.ToColor(0.17, 0, 0);
            FrameShadowColor = Oklch.ToColor(0.125, 0, 0);
            CavityColor = Oklch.ToColor(0.07, 0, 0);
            MetalHighlightColor = Oklch.ToColor(0.52, 0, 0);
            MetalColor = Oklch.ToColor(0.41, 0, 0);
            MetalShadowColor = Oklch.ToColor(0.32, 0, 0);
            TopSheenColor = Oklch.ToColor(1.0, 0, 0, 0.10);
            BottomShadeColor = Oklch.ToColor(0.0, 0, 0, 0.20);
            EnvironmentHighlightColor = Oklch.ToColor(1.0, 0, 0, 0.07);
            EnvironmentShadowColor = Oklch.ToColor(0.0, 0, 0, 0.10);
            BevelHighlightColor = Oklch.ToColor(1.0, 0, 0, 0.22);
            BevelShadowColor = Oklch.ToColor(0.0, 0, 0, 0.55);
            BevelSideColor = Oklch.ToColor(1.0, 0, 0, 0.10);
            CreaseHighlightColor = Oklch.ToColor(1.0, 0, 0, 0.14);
            CreaseShadowColor = Oklch.ToColor(0.0, 0, 0, 0.40);
            InkColor = Oklch.ToColor(0.94, 0, 0);
            InkSoftColor = Oklch.ToColor(0.76, 0, 0);
            EmbossColor = Oklch.ToColor(0.0, 0, 0, 0.50);
            EmbossOffsetY = -1.0;
            VentHoleColor = Oklch.ToColor(0.10, 0, 0);
            VentEdgeColor = Oklch.ToColor(1.0, 0, 0, 0.12);
            SpecularColor = Oklch.ToColor(1.0, 0, 0, 0.24);
            SpecularSoftColor = Oklch.ToColor(1.0, 0, 0, 0.09);
            ScrewHighlightColor = Oklch.ToColor(0.80, 0, 0);
            ScrewColor = Oklch.ToColor(0.55, 0, 0);
            ScrewShadowColor = Oklch.ToColor(0.32, 0, 0);
            ScrewSlotColor = Oklch.ToColor(0.10, 0, 0, 0.85);
            PowerBezelColor = Oklch.ToColor(0.22, 0, 0);
            DropShadowColor = Oklch.ToColor(0.0, 0, 0, 0.62);
            VeilColor = Oklch.ToColor(0.05, 0, 0, 0.52);
            FloorShadowColor = Oklch.ToColor(0.0, 0, 0, 0.55);
        }
        else
        {
            FrameHighlightColor = Oklch.ToColor(0.33, 0, 0);
            FrameColor = Oklch.ToColor(0.25, 0, 0);
            FrameShadowColor = Oklch.ToColor(0.19, 0, 0);
            CavityColor = Oklch.ToColor(0.11, 0, 0);
            MetalHighlightColor = Oklch.ToColor(0.955, 0, 0);
            MetalColor = Oklch.ToColor(0.88, 0, 0);
            MetalShadowColor = Oklch.ToColor(0.785, 0, 0);
            TopSheenColor = Oklch.ToColor(1.0, 0, 0, 0.34);
            BottomShadeColor = Oklch.ToColor(0.0, 0, 0, 0.08);
            EnvironmentHighlightColor = Oklch.ToColor(1.0, 0, 0, 0.18);
            EnvironmentShadowColor = Oklch.ToColor(0.0, 0, 0, 0.05);
            BevelHighlightColor = Oklch.ToColor(1.0, 0, 0, 0.85);
            BevelShadowColor = Oklch.ToColor(0.0, 0, 0, 0.30);
            BevelSideColor = Oklch.ToColor(1.0, 0, 0, 0.40);
            CreaseHighlightColor = Oklch.ToColor(1.0, 0, 0, 0.50);
            CreaseShadowColor = Oklch.ToColor(0.0, 0, 0, 0.16);
            InkColor = Oklch.ToColor(0.29, 0, 0);
            InkSoftColor = Oklch.ToColor(0.46, 0, 0);
            EmbossColor = Oklch.ToColor(1.0, 0, 0, 0.65);
            EmbossOffsetY = 1.0;
            VentHoleColor = Oklch.ToColor(0.19, 0, 0);
            VentEdgeColor = Oklch.ToColor(1.0, 0, 0, 0.45);
            SpecularColor = Oklch.ToColor(1.0, 0, 0, 0.70);
            SpecularSoftColor = Oklch.ToColor(1.0, 0, 0, 0.28);
            ScrewHighlightColor = Oklch.ToColor(0.98, 0, 0);
            ScrewColor = Oklch.ToColor(0.83, 0, 0);
            ScrewShadowColor = Oklch.ToColor(0.60, 0, 0);
            ScrewSlotColor = Oklch.ToColor(0.25, 0, 0, 0.85);
            PowerBezelColor = Oklch.ToColor(0.55, 0, 0);
            DropShadowColor = Oklch.ToColor(0.0, 0, 0, 0.40);
            VeilColor = Oklch.ToColor(0.14, 0, 0, 0.38);
            FloorShadowColor = Oklch.ToColor(0.0, 0, 0, 0.30);
        }
    }
}
