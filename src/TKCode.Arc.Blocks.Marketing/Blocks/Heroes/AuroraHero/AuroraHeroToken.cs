using Avalonia;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>
/// Geometry and accent-independent atmospheric night/dawn palettes of the <see cref="AuroraHero"/> block.
/// Accent-dependent tints and series hues are read directly from ArcDesign tokens in the theme and backdrop.
/// </summary>
[ControlDesignToken]
internal sealed class AuroraHeroToken : AbstractControlDesignToken
{
    /// <summary>Outer padding around the hero copy and stage (32 80 0 32).</summary>
    public Thickness SectionPadding { get; set; }

    /// <summary>Outer padding below the compact width (20 64 0 20).</summary>
    public Thickness CompactSectionPadding { get; set; }

    /// <summary>Outer padding below the narrow width (16 48 0 16).</summary>
    public Thickness NarrowSectionPadding { get; set; }

    /// <summary>Maximum width of the centered headline &amp; action copy column (820).</summary>
    public double ContentMaxWidth { get; set; }

    /// <summary>Maximum width of the supporting description line (600).</summary>
    public double DescriptionMaxWidth { get; set; }

    /// <summary>Maximum width of the frosted glass product window stage (1120).</summary>
    public double WindowMaxWidth { get; set; }

    /// <summary>Minimum height of the product window surface (540).</summary>
    public double WindowMinHeight { get; set; }

    /// <summary>Width of the product window's workspace sidebar (204).</summary>
    public double SidebarWidth { get; set; }

    /// <summary>Width of the selected issue detail pane in wide layouts (292).</summary>
    public double DetailPaneWidth { get; set; }

    /// <summary>Minimum height of each triage row (44).</summary>
    public double RowHeight { get; set; }

    /// <summary>Padding of the optional eyebrow badge pill (12 5).</summary>
    public Thickness BadgePadding { get; set; }

    /// <summary>Bezel thickness of the frosted glass device frame around the product window (8).</summary>
    public Thickness GlassBezelPadding { get; set; }

    /// <summary>Keyboard focus ring outer margin on interactive triage rows (-2).</summary>
    public Thickness RowFocusRingMargin { get; set; }

    /// <summary>Keyboard focus ring corner radius on interactive triage rows (10).</summary>
    public CornerRadius RowFocusRingRadius { get; set; }

    /// <summary>Headline letter spacing (-1.2).</summary>
    public double TitleLetterSpacing { get; set; }

    /// <summary>Supporting description line height (27).</summary>
    public double DescriptionLineHeight { get; set; }

    /// <summary>Top color of the atmospheric sky gradient (deep midnight in dark mode, airy dawn sky in light mode).</summary>
    public Color SkyTop { get; set; }

    /// <summary>Middle color of the atmospheric sky gradient behind the headline.</summary>
    public Color SkyMid { get; set; }

    /// <summary>Horizon band color behind the top bezel of the frosted glass window.</summary>
    public Color SkyHorizon { get; set; }

    /// <summary>Primary aurora ribbon base hue (emerald/teal aurora in dark, luminous aqua dawn in light).</summary>
    public Color AuroraPrimary { get; set; }

    /// <summary>Secondary aurora ribbon base hue (electric cyan/indigo in dark, soft periwinkle dawn in light).</summary>
    public Color AuroraSecondary { get; set; }

    /// <summary>Tertiary aurora ribbon base hue (celestial violet in dark, soft rose-lavender dawn in light).</summary>
    public Color AuroraTertiary { get; set; }

    /// <summary>Warm atmospheric accent ribbon hue (deep aurora mint-gold in dark, soft peach-dawn in light).</summary>
    public Color AuroraWarm { get; set; }

    /// <summary>Translucent frosted glass bezel fill around the product window.</summary>
    public Color GlassFrameFill { get; set; }

    /// <summary>Outer hairline border of the frosted glass device bezel.</summary>
    public Color GlassFrameBorder { get; set; }

    /// <summary>Resting luminous specular rim color along the glass top bezel.</summary>
    public Color GlassRimBase { get; set; }

    /// <summary>Peak drifting specular rim highlight catching the rising aurora light.</summary>
    public Color GlassRimPeak { get; set; }

    /// <summary>Translucent product window body surface inside the glass bezel.</summary>
    public Color WindowSurface { get; set; }

    /// <summary>Top chrome bar fill of the product window.</summary>
    public Color WindowChromeFill { get; set; }

    /// <summary>Sidebar fill of the product window.</summary>
    public Color WindowSidebarFill { get; set; }

    /// <summary>Detail pane fill of the product window.</summary>
    public Color WindowDetailFill { get; set; }

    /// <summary>Subtle window traffic light dot color.</summary>
    public Color WindowLight { get; set; }

    /// <summary>Triage row hover background tint.</summary>
    public Color RowHoverFill { get; set; }

    /// <summary>Gliding selection highlight fill behind the selected triage row.</summary>
    public Color RowSelectedFill { get; set; }

    /// <summary>Gliding selection highlight border behind the selected triage row.</summary>
    public Color RowSelectedBorder { get; set; }

    /// <summary>Keycap pill background for the secondary action shortcut hint.</summary>
    public Color KeycapFill { get; set; }

    /// <summary>Keycap pill border for the secondary action shortcut hint.</summary>
    public Color KeycapBorder { get; set; }

    /// <inheritdoc />
    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        var n = ArcPalette.Neutrals(isDarkMode);

        SectionPadding = new Thickness(32, 76, 32, 0);
        CompactSectionPadding = new Thickness(20, 60, 20, 0);
        NarrowSectionPadding = new Thickness(16, 44, 16, 0);
        ContentMaxWidth = 820;
        DescriptionMaxWidth = 580;
        WindowMaxWidth = 1120;
        WindowMinHeight = 520;
        SidebarWidth = 204;
        DetailPaneWidth = 296;
        RowHeight = 46;
        BadgePadding = new Thickness(12, 5);
        GlassBezelPadding = new Thickness(8);
        RowFocusRingMargin = new Thickness(-2);
        RowFocusRingRadius = new CornerRadius(10);
        TitleLetterSpacing = -1.2;
        DescriptionLineHeight = 27;

        // Dark mode: deep cinematic aurora atmosphere; Light mode: refined luminous dawn palette.
        SkyTop = isDarkMode ? Color.Parse("#060812") : Color.Parse("#F5F7FC");
        SkyMid = isDarkMode ? Color.Parse("#090F1E") : Color.Parse("#EEF2FB");
        SkyHorizon = isDarkMode ? Color.Parse("#0B1B2B") : Color.Parse("#F8EFEA");

        AuroraPrimary = isDarkMode ? Color.Parse("#2EE6B8") : Color.Parse("#38BFA7");
        AuroraSecondary = isDarkMode ? Color.Parse("#38BDF8") : Color.Parse("#6E9CF8");
        AuroraTertiary = isDarkMode ? Color.Parse("#8B5CF6") : Color.Parse("#B48BF5");
        AuroraWarm = isDarkMode ? Color.Parse("#34D399") : Color.Parse("#F4A88B");

        GlassFrameFill = isDarkMode
            ? Oklch.WithAlpha(Color.Parse("#D8E8FF"), 0.065)
            : Oklch.WithAlpha(Color.Parse("#FFFFFF"), 0.58);
        GlassFrameBorder = isDarkMode
            ? Oklch.WithAlpha(Color.Parse("#DCEBFF"), 0.16)
            : Oklch.WithAlpha(Color.Parse("#FFFFFF"), 0.85);
        GlassRimBase = isDarkMode
            ? Oklch.WithAlpha(Color.Parse("#E6F4FF"), 0.24)
            : Oklch.WithAlpha(Color.Parse("#FFFFFF"), 0.78);
        GlassRimPeak = isDarkMode
            ? Color.Parse("#E6FFF9")
            : Color.Parse("#FFFFFF");

        WindowSurface = isDarkMode
            ? Oklch.WithAlpha(Oklch.MixOklab(n.Background, n.Surface, 0.72), 0.92)
            : Oklch.WithAlpha(n.Surface, 0.94);
        WindowChromeFill = isDarkMode
            ? Oklch.WithAlpha(Oklch.MixOklab(n.Surface, n.SurfaceMuted, 0.52), 0.94)
            : Oklch.WithAlpha(Oklch.MixOklab(n.Surface, n.SurfaceMuted, 0.55), 0.92);
        WindowSidebarFill = isDarkMode
            ? Oklch.WithAlpha(Oklch.MixOklab(n.Background, n.SurfaceMuted, 0.36), 0.88)
            : Oklch.WithAlpha(Oklch.MixOklab(n.Surface, n.SurfaceMuted, 0.42), 0.88);
        WindowDetailFill = isDarkMode
            ? Oklch.WithAlpha(Oklch.MixOklab(n.Background, n.SurfaceMuted, 0.30), 0.88)
            : Oklch.WithAlpha(Oklch.MixOklab(n.Surface, n.SurfaceMuted, 0.32), 0.90);
        WindowLight = Oklch.WithAlpha(n.Foreground, isDarkMode ? 0.16 : 0.14);

        RowHoverFill = Oklch.WithAlpha(n.Foreground, isDarkMode ? 0.045 : 0.035);
        RowSelectedFill = Oklch.WithAlpha(n.Foreground, isDarkMode ? 0.075 : 0.055);
        RowSelectedBorder = Oklch.WithAlpha(n.Foreground, isDarkMode ? 0.14 : 0.10);
        KeycapFill = Oklch.WithAlpha(n.Foreground, isDarkMode ? 0.08 : 0.06);
        KeycapBorder = Oklch.WithAlpha(n.Foreground, isDarkMode ? 0.18 : 0.14);
    }
}
