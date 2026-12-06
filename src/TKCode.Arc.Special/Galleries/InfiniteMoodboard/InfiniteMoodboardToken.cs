using Avalonia;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>
/// Geometry and overlay surface colors of <see cref="InfiniteMoodboard"/>. Theme-reactive borders, radii, shadows and
/// typography come from the global ArcDesign tokens; overlay chrome and neutral canvas tints are derived here.
/// </summary>
[ControlDesignToken]
internal sealed class InfiniteMoodboardToken : AbstractControlDesignToken
{
    /// <summary>Default bounding width of each cell in the infinite grid.</summary>
    public double DefaultCellWidth { get; set; }

    /// <summary>Default bounding height of each cell in the infinite grid.</summary>
    public double DefaultCellHeight { get; set; }

    /// <summary>Default minimum gap between adjacent cells.</summary>
    public double DefaultGap { get; set; }

    /// <summary>Padding around the expanded photo inside the moodboard frame.</summary>
    public Thickness ExpandedMargin { get; set; }

    /// <summary>Padding around the expanded photo on compact frames.</summary>
    public Thickness ExpandedMarginCompact { get; set; }

    /// <summary>Margin around the floating overlay buttons (close, previous, next).</summary>
    public Thickness ChromePadding { get; set; }

    /// <summary>Inner padding of the caption pill shown beneath the expanded photo.</summary>
    public Thickness CaptionPadding { get; set; }

    /// <summary>Outer margin of the caption pill from the bottom edge of the frame.</summary>
    public Thickness CaptionMargin { get; set; }

    /// <summary>Negative margin placing the shared keyboard focus ring outside a tile or the board.</summary>
    public Thickness FocusRingMargin { get; set; }

    /// <summary>Maximum blur radius applied to the board layer while a photo is expanded.</summary>
    public double BoardBlurRadius { get; set; }

    /// <summary>Base mat color behind the scattered tiles on the infinite canvas.</summary>
    public Color CanvasSurfaceColor { get; set; }

    /// <summary>Subtle drifting dot color drawn on the infinite canvas to convey spatial pan.</summary>
    public Color CanvasDotColor { get; set; }

    /// <summary>Hairline border around each tile card.</summary>
    public Color TileBorderColor { get; set; }

    /// <summary>Dimmed scrim drawn over the blurred board when a photo is expanded.</summary>
    public Color BackdropColor { get; set; }

    /// <summary>Translucent surface color of the floating caption pill.</summary>
    public Color CaptionSurfaceColor { get; set; }

    /// <summary>Subtle rim color of the floating caption pill.</summary>
    public Color CaptionBorderColor { get; set; }

    /// <summary>Primary text color inside the floating caption pill.</summary>
    public Color CaptionTitleColor { get; set; }

    /// <summary>Secondary text color inside the floating caption pill.</summary>
    public Color CaptionTextColor { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        var neutrals = ArcPalette.Neutrals(isDarkMode);
        DefaultCellWidth = 200;
        DefaultCellHeight = 220;
        DefaultGap = 18;
        ExpandedMargin = new Thickness(56, 48, 56, 76);
        ExpandedMarginCompact = new Thickness(16, 52, 16, 72);
        ChromePadding = new Thickness(14);
        CaptionPadding = new Thickness(16, 10);
        CaptionMargin = new Thickness(20, 0, 20, 14);
        FocusRingMargin = new Thickness(-3);
        BoardBlurRadius = 6;
        CanvasSurfaceColor = neutrals.SurfaceMuted;
        CanvasDotColor = Oklch.WithAlpha(neutrals.Foreground, isDarkMode ? 0.09 : 0.08);
        TileBorderColor = Oklch.WithAlpha(neutrals.Border, isDarkMode ? 0.6 : 0.78);
        BackdropColor = isDarkMode
            ? Color.FromArgb(0xDC, 0x09, 0x09, 0x0C)
            : Color.FromArgb(0xCC, 0x0C, 0x0C, 0x10);
        CaptionSurfaceColor = Color.FromArgb(0xD4, 0x12, 0x12, 0x16);
        CaptionBorderColor = Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF);
        CaptionTitleColor = Color.FromArgb(0xF5, 0xFF, 0xFF, 0xFF);
        CaptionTextColor = Color.FromArgb(0xB8, 0xFF, 0xFF, 0xFF);
    }
}
