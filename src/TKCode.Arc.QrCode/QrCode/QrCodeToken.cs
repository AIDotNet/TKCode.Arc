using Avalonia;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>
/// Geometry and contrast tokens for <see cref="QrCode"/>. Radii come from <see cref="ArcDesign"/> so global corner
/// presets and the Pixel theme restyle the control without extra registration.
/// </summary>
[ControlDesignToken]
internal sealed class QrCodeToken : AbstractControlDesignToken
{
    /// <summary>Outer width and height of a Small <see cref="QrCode"/>: 128 (compact 104).</summary>
    public double SizeSM { get; set; }

    /// <summary>Outer width and height of a Medium <see cref="QrCode"/>: 180 (compact 144).</summary>
    public double SizeMD { get; set; }

    /// <summary>Outer width and height of a Large <see cref="QrCode"/>: 240 (compact 196).</summary>
    public double SizeLG { get; set; }

    /// <summary>Card padding for Small bordered <see cref="QrCode"/>: 10 (compact 8).</summary>
    public Thickness PaddingSM { get; set; }

    /// <summary>Card padding for Medium bordered <see cref="QrCode"/>: 12 (compact 10).</summary>
    public Thickness PaddingMD { get; set; }

    /// <summary>Card padding for Large bordered <see cref="QrCode"/>: 16 (compact 12).</summary>
    public Thickness PaddingLG { get; set; }

    /// <summary>High-contrast dark module color used in <see cref="QrColorScheme.Scannable"/> mode.</summary>
    public Color ScannableForeground { get; set; }

    /// <summary>High-contrast light surface color used in <see cref="QrColorScheme.Scannable"/> mode (softened slightly in dark themes).</summary>
    public Color ScannableBackground { get; set; }

    /// <summary>Translucent scrim behind the status overlay when transparency is not reduced.</summary>
    public Color OverlayScrim { get; set; }

    /// <summary>Padding inside the status overlay.</summary>
    public Thickness OverlayPadding { get; set; }

    /// <summary>Vertical spacing between icon, text, and button inside the status overlay.</summary>
    public double StatusGap { get; set; }

    /// <summary>Glyph diameter in the status overlay.</summary>
    public double StatusIconSize { get; set; }

    /// <summary>Padding of the refresh button inside the expired/error overlay.</summary>
    public Thickness RefreshButtonPadding { get; set; }

    /// <summary>Outset margin of the keyboard focus ring around the refresh button.</summary>
    public Thickness RefreshButtonFocusRingMargin { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        var light = ArcPalette.Neutrals(false);
        var current = ArcPalette.Neutrals(isDarkMode);

        SizeSM = 128;
        SizeMD = 180;
        SizeLG = 240;
        PaddingSM = new Thickness(10);
        PaddingMD = new Thickness(12);
        PaddingLG = new Thickness(16);

        ScannableForeground = light.Foreground;
        ScannableBackground = isDarkMode ? Color.FromRgb(0xF4, 0xF4, 0xF5) : light.Surface;
        OverlayScrim = Oklch.WithAlpha(current.Surface, isDarkMode ? 0.88 : 0.86);
        OverlayPadding = new Thickness(12);
        StatusGap = 8;
        StatusIconSize = 22;
        RefreshButtonPadding = new Thickness(12, 6);
        RefreshButtonFocusRingMargin = new Thickness(-4);
    }

    public override void ApplyCompact(bool isDarkMode)
    {
        base.ApplyCompact(isDarkMode);
        SizeSM = 104;
        SizeMD = 144;
        SizeLG = 196;
        PaddingSM = new Thickness(8);
        PaddingMD = new Thickness(10);
        PaddingLG = new Thickness(12);
        OverlayPadding = new Thickness(8);
        StatusGap = 6;
        StatusIconSize = 18;
        RefreshButtonPadding = new Thickness(10, 4);
    }
}
