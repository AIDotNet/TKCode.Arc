using Avalonia;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>
/// Geometry, typography, timing and accent-independent neutral surface tokens for <see cref="GestureOnboarding"/>.
/// Colors that follow the accent (prompt badge, touch ripples, motion trail, hold ring, archive action, heart burst and
/// completion checkmarks) come from <see cref="ArcDesignToken"/> in the theme or <see cref="GestureOnboarding.AccentBrush"/>.
/// </summary>
[ControlDesignToken]
internal sealed class GestureOnboardingToken : AbstractControlDesignToken
{
    /// <summary>Outer card padding on wide layouts (16).</summary>
    public Thickness CardPadding { get; set; }

    /// <summary>Outer card padding on compact layouts below <see cref="CompactWidth"/> (12).</summary>
    public Thickness CardPaddingCompact { get; set; }

    /// <summary>Gap between the stage and copy column on wide layouts (24).</summary>
    public double ContentGap { get; set; }

    /// <summary>Vertical gap between the stage and copy stack on compact layouts (16).</summary>
    public double ContentGapCompact { get; set; }

    /// <summary>Below this content width the carousel stacks vertically with dot tabs (600).</summary>
    public double CompactWidth { get; set; }

    /// <summary>Stage aspect ratio width / height (10:9).</summary>
    public double StageAspect { get; set; }

    /// <summary>Step counter eyebrow size (12).</summary>
    public double EyebrowFontSize { get; set; }

    /// <summary>Slide heading size on wide layouts (22).</summary>
    public double TitleFontSize { get; set; }

    /// <summary>Slide heading size on compact layouts (18).</summary>
    public double TitleFontSizeCompact { get; set; }

    /// <summary>Heading letter spacing (-0.45).</summary>
    public double TitleLetterSpacing { get; set; }

    /// <summary>Slide description font size (14).</summary>
    public double DescriptionFontSize { get; set; }

    /// <summary>Prompt pill and completion badge font size (13).</summary>
    public double PromptFontSize { get; set; }

    /// <summary>Step tab label font size (13).</summary>
    public double StepLabelFontSize { get; set; }

    /// <summary>Step row padding in the wide step list (10, 8).</summary>
    public Thickness StepRowPadding { get; set; }

    /// <summary>Circular step number / check badge diameter (22).</summary>
    public double StepBadgeSize { get; set; }

    /// <summary>Compact dot tab diameter (8).</summary>
    public double DotSize { get; set; }

    /// <summary>Compact active dot pill width (22).</summary>
    public double ActiveDotWidth { get; set; }

    /// <summary>Floating done check pill padding inside the stage (12, 6).</summary>
    public Thickness DonePillPadding { get; set; }

    /// <summary>Footer action button height (36).</summary>
    public double ActionButtonHeight { get; set; }

    /// <summary>Glyph icon size inside buttons and badges (16).</summary>
    public double IconSize { get; set; }

    /// <summary>Glyph stroke thickness (1.75).</summary>
    public double IconStroke { get; set; }

    /// <summary>Delay after completing a gesture before auto-advancing to the next slide (1.3 s).</summary>
    public TimeSpan AutoAdvanceDelay { get; set; }

    /// <summary>Stage backdrop surface derived from neutrals.</summary>
    public Color StageBackground { get; set; }

    /// <summary>Subtle inset top highlight of the stage well.</summary>
    public BoxShadows StageHighlight { get; set; }

    /// <summary>Mini-interface card fill inside the stage.</summary>
    public Color StageCardBackground { get; set; }

    /// <summary>Floating elevation shadow for lifted stage cards.</summary>
    public BoxShadows StageCardShadow { get; set; }

    /// <summary>Translucent glassy hand coach fill.</summary>
    public Color CoachSurface { get; set; }

    /// <summary>Glassy hand coach rim stroke.</summary>
    public Color CoachBorder { get; set; }

    /// <summary>Hover fill for inactive step tabs.</summary>
    public Color StepHoverBackground { get; set; }

    /// <summary>Selected fill for the current step tab.</summary>
    public Color StepActiveBackground { get; set; }

    /// <summary>Translucent floating done pill background.</summary>
    public Color DonePillBackground { get; set; }

    /// <summary>Floating done pill shadow.</summary>
    public BoxShadows DonePillShadow { get; set; }

    /// <summary>Outward focus ring margin for <see cref="Primitives.LazyFocusRing"/> (-3).</summary>
    public Thickness FocusRingMargin { get; set; }

    /// <summary>Opacity for disabled controls and steps (0.45).</summary>
    public double DisabledOpacity { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        var n = ArcPalette.Neutrals(isDarkMode);

        CardPadding = new Thickness(16);
        CardPaddingCompact = new Thickness(12);
        ContentGap = 24;
        ContentGapCompact = 16;
        CompactWidth = 600;
        StageAspect = 10.0 / 9.0;
        EyebrowFontSize = 12;
        TitleFontSize = 22;
        TitleFontSizeCompact = 18;
        TitleLetterSpacing = -0.45;
        DescriptionFontSize = 14;
        PromptFontSize = 13;
        StepLabelFontSize = 13;
        StepRowPadding = new Thickness(10, 8);
        StepBadgeSize = 22;
        DotSize = 8;
        ActiveDotWidth = 22;
        DonePillPadding = new Thickness(12, 6);
        ActionButtonHeight = 36;
        IconSize = 16;
        IconStroke = 1.75;
        AutoAdvanceDelay = TimeSpan.FromMilliseconds(1300);

        StageBackground = isDarkMode
            ? Oklch.MixOklab(n.Surface, n.Background, 0.32)
            : Oklch.MixOklab(n.Surface, n.SurfaceMuted, 0.65);

        StageHighlight = new BoxShadows(new BoxShadow
        {
            IsInset = true,
            OffsetY = 1,
            Color = isDarkMode ? Oklch.WithAlpha(n.Foreground, 0.05) : Oklch.WithAlpha(Colors.White, 0.78)
        });

        StageCardBackground = isDarkMode ? n.SurfaceRaised : n.Surface;

        var ring = new BoxShadow { Spread = 1, Color = n.Border };
        StageCardShadow = isDarkMode
            ? new BoxShadows(ring, [new BoxShadow { OffsetY = 12, Blur = 28, Color = Color.FromArgb(92, 0, 0, 0) }])
            : new BoxShadows(ring,
            [
                new BoxShadow { OffsetY = 10, Blur = 26, Color = Color.FromArgb(24, 0, 0, 0) },
                new BoxShadow { OffsetY = 2, Blur = 6, Color = Color.FromArgb(14, 0, 0, 0) }
            ]);

        CoachSurface = isDarkMode
            ? Oklch.WithAlpha(n.Foreground, 0.22)
            : Oklch.WithAlpha(Colors.White, 0.84);

        CoachBorder = isDarkMode
            ? Oklch.WithAlpha(n.Foreground, 0.56)
            : Oklch.WithAlpha(n.Foreground, 0.28);

        StepHoverBackground = Oklch.WithAlpha(n.Foreground, 0.05);
        StepActiveBackground = Oklch.WithAlpha(n.Foreground, isDarkMode ? 0.09 : 0.06);

        DonePillBackground = isDarkMode
            ? Oklch.WithAlpha(n.SurfaceRaised, 0.88)
            : Oklch.WithAlpha(n.Surface, 0.92);

        DonePillShadow = isDarkMode
            ? new BoxShadows(ring, [new BoxShadow { OffsetY = 10, Blur = 26, Color = Color.FromArgb(95, 0, 0, 0) }])
            : new BoxShadows(ring,
            [
                new BoxShadow { OffsetY = 8, Blur = 24, Color = Color.FromArgb(26, 0, 0, 0) },
                new BoxShadow { OffsetY = 2, Blur = 6, Color = Color.FromArgb(12, 0, 0, 0) }
            ]);

        FocusRingMargin = new Thickness(-3);
        DisabledOpacity = 0.45;
    }
}
