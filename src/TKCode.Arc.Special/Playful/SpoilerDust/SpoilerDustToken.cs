using Avalonia;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>
/// Geometry and veil colors of <see cref="SpoilerDust"/>. Radii, edge thickness, focus ring color and text foreground
/// come from the ArcDesign tokens in the theme.
/// </summary>
[ControlDesignToken]
internal sealed class SpoilerDustToken : AbstractControlDesignToken
{
    /// <summary>Padding around inline or block text content in <see cref="SpoilerDustMode.Text"/> mode.</summary>
    public Thickness TextPadding { get; set; }

    /// <summary>Padding around media content in <see cref="SpoilerDustMode.Media"/> mode.</summary>
    public Thickness MediaPadding { get; set; }

    /// <summary>Outward margin of the keyboard focus ring around the spoiler box.</summary>
    public Thickness FocusRingMargin { get; set; }

    /// <summary>Subtle backdrop tint behind drifting dust in <see cref="SpoilerDustMode.Text"/> mode.</summary>
    public Color TextMaskTintColor { get; set; }

    /// <summary>Stronger backdrop tint in <see cref="SpoilerDustMode.Text"/> mode while keyboard focused.</summary>
    public Color TextFocusedMaskTintColor { get; set; }

    /// <summary>Frosted translucent veil covering blurred content in <see cref="SpoilerDustMode.Media"/> mode.</summary>
    public Color MediaMaskTintColor { get; set; }

    /// <summary>Darkened frosted veil in <see cref="SpoilerDustMode.Media"/> mode while keyboard focused.</summary>
    public Color MediaFocusedMaskTintColor { get; set; }

    /// <summary>Subtle hairline inner border of the frosted veil in <see cref="SpoilerDustMode.Media"/> mode.</summary>
    public Color MediaVeilBorderColor { get; set; }

    /// <summary>Default luminous dust grain color over the frosted veil in <see cref="SpoilerDustMode.Media"/> mode.</summary>
    public Color MediaParticleColor { get; set; }

    /// <summary>Frosted pill backdrop color for an optional <see cref="SpoilerDust.Hint"/> caption.</summary>
    public Color HintBackgroundColor { get; set; }

    /// <summary>Border color for an optional <see cref="SpoilerDust.Hint"/> caption pill.</summary>
    public Color HintBorderColor { get; set; }

    /// <summary>Text color for an optional <see cref="SpoilerDust.Hint"/> caption.</summary>
    public Color HintForegroundColor { get; set; }

    /// <summary>Font size of an optional <see cref="SpoilerDust.Hint"/> caption.</summary>
    public double HintFontSize { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        var neutrals = ArcPalette.Neutrals(isDarkMode);
        TextPadding = new Thickness(4, 1);
        MediaPadding = new Thickness(0);
        FocusRingMargin = new Thickness(-3);
        TextMaskTintColor = Oklch.WithAlpha(neutrals.Foreground, isDarkMode ? 0.11 : 0.065);
        TextFocusedMaskTintColor = Oklch.WithAlpha(neutrals.Foreground, isDarkMode ? 0.19 : 0.13);
        MediaMaskTintColor = isDarkMode
            ? Oklch.WithAlpha(Oklch.MixOklab(neutrals.Background, neutrals.SurfaceMuted, 0.35), 0.50)
            : Oklch.WithAlpha(Oklch.MixOklab(neutrals.Foreground, neutrals.Background, 0.25), 0.38);
        MediaFocusedMaskTintColor = isDarkMode
            ? Oklch.WithAlpha(neutrals.Background, 0.62)
            : Oklch.WithAlpha(Oklch.MixOklab(neutrals.Foreground, neutrals.Background, 0.18), 0.48);
        MediaVeilBorderColor = Oklch.WithAlpha(Colors.White, isDarkMode ? 0.14 : 0.22);
        MediaParticleColor = isDarkMode
            ? Color.FromRgb(0xF5, 0xF5, 0xF5)
            : Colors.White;
        HintBackgroundColor = Oklch.WithAlpha(neutrals.Background, isDarkMode ? 0.78 : 0.84);
        HintBorderColor = Oklch.WithAlpha(neutrals.BorderStrong, isDarkMode ? 0.45 : 0.35);
        HintForegroundColor = neutrals.Foreground;
        HintFontSize = 12;
    }
}
