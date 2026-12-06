using Avalonia;

namespace TKCode.Arc;

[ControlDesignToken]
internal sealed class FullScreenPanelToken : AbstractControlDesignToken
{
    /// <summary>Padding applied around the stage while expanded to full screen.</summary>
    public Thickness FullScreenPadding { get; set; }

    /// <summary>Z-index used by the overlay host while expanded.</summary>
    public int OverlayZIndex { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        FullScreenPadding = new Thickness(0);
        OverlayZIndex = 1000;
    }
}
