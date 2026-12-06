using Avalonia;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>
/// Geometry and accent-independent brushed-steel inks of <see cref="PadlockToggle"/> (Arc Padlock toggle, design
/// reference): default padlock width, caption typography and spacing, keyboard focus ring geometry, metallic light/dark
/// palettes for the brushed body, hardened chrome shackle, machined collar, recessed sockets and keyhole, plus the clear
/// blue fallback keyhole light used when the theme's accent is neutral.
/// </summary>
[ControlDesignToken]
internal sealed class PadlockToggleToken : AbstractControlDesignToken
{
    /// <summary>Default padlock body width in pixels (132).</summary>
    public double DefaultSize { get; set; }

    /// <summary>Gap between the padlock body's bottom edge and the rolling state word (14).</summary>
    public double CaptionGap { get; set; }

    /// <summary>Gap between the state word and the description line underneath it (4).</summary>
    public double DescriptionGap { get; set; }

    /// <summary>Font size of the rolling state word (15).</summary>
    public double LabelFontSize { get; set; }

    /// <summary>Font size of the description line (13).</summary>
    public double DescriptionFontSize { get; set; }

    /// <summary>Maximum wrapping width of the description text (260).</summary>
    public double DescriptionMaxWidth { get; set; }

    /// <summary>Opacity applied to the whole padlock when disabled (0.52).</summary>
    public double DisabledOpacity { get; set; }

    /// <summary>Strength of the horizontal brushed-steel grain overlay (0.24 dark, 0.32 light).</summary>
    public double BrushOpacity { get; set; }

    /// <summary>Outset margin of the keyboard focus ring (-6).</summary>
    public Thickness FocusRingMargin { get; set; }

    /// <summary>Corner radius of the keyboard focus ring (24).</summary>
    public CornerRadius FocusRingRadius { get; set; }

    /// <summary>Brushed-steel body gradient stops: bright crown, satin midtone and lower roll-off.</summary>
    public Color BodyLight { get; set; }

    /// <summary>Satin steel body midtone.</summary>
    public Color BodyMid { get; set; }

    /// <summary>Lower machined steel body shadow tone.</summary>
    public Color BodyDark { get; set; }

    /// <summary>1 px metallic contour around the padlock body.</summary>
    public Color BodyEdge { get; set; }

    /// <summary>Top catch-light bevel along the body shoulder.</summary>
    public Color BevelHighlight { get; set; }

    /// <summary>Bottom grounding bevel along the body base.</summary>
    public Color BevelShadow { get; set; }

    /// <summary>Diagonal studio chamfer highlight across the body.</summary>
    public Color ChamferLight { get; set; }

    /// <summary>Diagonal bottom-right shade across the body.</summary>
    public Color ChamferShadow { get; set; }

    /// <summary>Wandering / pointer-following light streak across the brushed grain.</summary>
    public Color Streak { get; set; }

    /// <summary>Brightened light streak shown across the body under keyboard focus.</summary>
    public Color StreakFocus { get; set; }

    /// <summary>Specular metallic glint sweeping across the body on lock impact.</summary>
    public Color Glint { get; set; }

    /// <summary>Tight ground contact shadow beneath the padlock base.</summary>
    public Color ContactShadow { get; set; }

    /// <summary>Hardened steel shackle highlight, midtone, lower shade, outer contour and specular ridge.</summary>
    public Color ShackleHigh { get; set; }

    /// <summary>Shackle cylindrical midtone.</summary>
    public Color ShackleMid { get; set; }

    /// <summary>Shackle underside tone.</summary>
    public Color ShackleLow { get; set; }

    /// <summary>Dark steel outer contour around the shackle rod.</summary>
    public Color ShackleEdge { get; set; }

    /// <summary>Bright specular chrome ridge along the shackle.</summary>
    public Color ShackleSpecular { get; set; }

    /// <summary>Machined collar / sleeve highlight around the long leg.</summary>
    public Color CollarLight { get; set; }

    /// <summary>Machined collar / sleeve shadow tone.</summary>
    public Color CollarDark { get; set; }

    /// <summary>Recessed dark socket opening where the short leg enters.</summary>
    public Color SocketWell { get; set; }

    /// <summary>Bright metallic bevel lip around the socket opening.</summary>
    public Color SocketRim { get; set; }

    /// <summary>Top depth gradient color inside the unlit keyhole cut-out.</summary>
    public Color KeyholeRecessTop { get; set; }

    /// <summary>Bottom depth gradient color inside the unlit keyhole cut-out.</summary>
    public Color KeyholeRecessBottom { get; set; }

    /// <summary>Upper inner milled shadow around the keyhole.</summary>
    public Color KeyholeRimShadow { get; set; }

    /// <summary>Lower outer catch-light bevel around the keyhole.</summary>
    public Color KeyholeRimHighlight { get; set; }

    /// <summary>Clear sapphire blue keyhole light used when the theme's accent is neutral.</summary>
    public Color DefaultKeyholeAccent { get; set; }

    /// <summary>Ambient and contact drop shadows cast by the padlock body.</summary>
    public BoxShadows BodyShadow { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        var neutrals = ArcPalette.Neutrals(isDarkMode);

        DefaultSize = 132;
        CaptionGap = 14;
        DescriptionGap = 4;
        LabelFontSize = 15;
        DescriptionFontSize = 13;
        DescriptionMaxWidth = 260;
        DisabledOpacity = 0.52;
        FocusRingMargin = new Thickness(-6);
        FocusRingRadius = new CornerRadius(24);

        if (isDarkMode)
        {
            BrushOpacity = 0.24;
            BodyLight = Oklch.ToColor(0.465, 0.005, 250);
            BodyMid = Oklch.ToColor(0.365, 0.005, 250);
            BodyDark = Oklch.ToColor(0.275, 0.006, 250);
            BodyEdge = Oklch.ToColor(1, 0, 0, 0.14);
            BevelHighlight = Oklch.ToColor(1, 0, 0, 0.30);
            BevelShadow = Oklch.ToColor(0, 0, 0, 0.60);
            ChamferLight = Oklch.ToColor(1, 0, 0, 0.26);
            ChamferShadow = Oklch.ToColor(0, 0, 0, 0.48);
            Streak = Oklch.ToColor(1, 0, 0, 0.20);
            StreakFocus = Oklch.ToColor(1, 0, 0, 0.42);
            Glint = Oklch.ToColor(1, 0, 0, 0.58);
            ContactShadow = Oklch.WithAlpha(neutrals.Scrim, 0.72);
            ShackleHigh = Oklch.ToColor(0.89, 0.003, 250);
            ShackleMid = Oklch.ToColor(0.60, 0.005, 250);
            ShackleLow = Oklch.ToColor(0.33, 0.006, 250);
            ShackleEdge = Oklch.ToColor(0.14, 0.005, 250, 0.85);
            ShackleSpecular = Oklch.ToColor(1, 0, 0, 0.68);
            CollarLight = Oklch.ToColor(0.68, 0.004, 250);
            CollarDark = Oklch.ToColor(0.24, 0.005, 250);
            SocketWell = Oklch.ToColor(0.09, 0.004, 250);
            SocketRim = Oklch.ToColor(1, 0, 0, 0.17);
            KeyholeRecessTop = Oklch.ToColor(0.10, 0.004, 250);
            KeyholeRecessBottom = Oklch.ToColor(0.18, 0.005, 250);
            KeyholeRimShadow = Oklch.ToColor(0, 0, 0, 0.72);
            KeyholeRimHighlight = Oklch.ToColor(1, 0, 0, 0.19);
            DefaultKeyholeAccent = Oklch.ToColor(0.71, 0.18, 252);
            BodyShadow = BoxShadows.Parse("0 12 28 -4 #99000000, 0 3 8 -1 #7A000000");
        }
        else
        {
            BrushOpacity = 0.32;
            BodyLight = Oklch.ToColor(0.955, 0.003, 250);
            BodyMid = Oklch.ToColor(0.885, 0.004, 250);
            BodyDark = Oklch.ToColor(0.795, 0.005, 250);
            BodyEdge = Oklch.ToColor(0.30, 0.009, 250, 0.22);
            BevelHighlight = Oklch.ToColor(1, 0, 0, 0.94);
            BevelShadow = Oklch.ToColor(0.24, 0.01, 250, 0.24);
            ChamferLight = Oklch.ToColor(1, 0, 0, 0.80);
            ChamferShadow = Oklch.ToColor(0.42, 0.007, 250, 0.28);
            Streak = Oklch.ToColor(1, 0, 0, 0.62);
            StreakFocus = Oklch.ToColor(1, 0, 0, 0.90);
            Glint = Oklch.ToColor(1, 0, 0, 0.94);
            ContactShadow = Oklch.WithAlpha(neutrals.Foreground, 0.22);
            ShackleHigh = Oklch.ToColor(0.992, 0.001, 250);
            ShackleMid = Oklch.ToColor(0.81, 0.004, 250);
            ShackleLow = Oklch.ToColor(0.54, 0.006, 250);
            ShackleEdge = Oklch.ToColor(0.32, 0.008, 250, 0.52);
            ShackleSpecular = Oklch.ToColor(1, 0, 0, 0.92);
            CollarLight = Oklch.ToColor(0.95, 0.002, 250);
            CollarDark = Oklch.ToColor(0.55, 0.006, 250);
            SocketWell = Oklch.ToColor(0.20, 0.008, 250);
            SocketRim = Oklch.ToColor(1, 0, 0, 0.76);
            KeyholeRecessTop = Oklch.ToColor(0.20, 0.007, 250);
            KeyholeRecessBottom = Oklch.ToColor(0.33, 0.008, 250);
            KeyholeRimShadow = Oklch.ToColor(0.16, 0.01, 250, 0.44);
            KeyholeRimHighlight = Oklch.ToColor(1, 0, 0, 0.88);
            DefaultKeyholeAccent = Oklch.ToColor(0.58, 0.21, 256);
            BodyShadow = BoxShadows.Parse("0 10 24 -4 #33101520, 0 2 7 -1 #24101520");
        }
    }
}
