using Avalonia;

namespace TKCode.Arc;

[ControlDesignToken]
internal sealed class SearchBoxToken : AbstractControlDesignToken
{
    /// <summary>Default gap in px between the search frame and the anchored popup panel.</summary>
    public double PopupOffset { get; set; }

    /// <summary>Default inner padding of the search popup surface.</summary>
    public Thickness PopupPadding { get; set; }

    /// <summary>Default maximum height of the search popup panel before scrolling.</summary>
    public double PopupMaxHeight { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        PopupOffset = 6;
        PopupPadding = new Thickness(14);
        PopupMaxHeight = 420;
    }

    public override void ApplyCompact(bool isDarkMode)
    {
        base.ApplyCompact(isDarkMode);
        PopupOffset = 4;
        PopupPadding = new Thickness(10);
        PopupMaxHeight = 360;
    }
}
