using Avalonia;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>Default geometry and neutral colors of <see cref="LazyValueField"/>.</summary>
[ControlDesignToken]
internal sealed class LazyValueFieldToken : AbstractControlDesignToken
{
    /// <summary>Inline padding for <see cref="ControlSize.Small"/>.</summary>
    public Thickness PaddingSM { get; set; }

    /// <summary>Inline padding for <see cref="ControlSize.Medium"/>.</summary>
    public Thickness PaddingMD { get; set; }

    /// <summary>Inline padding for <see cref="ControlSize.Large"/>.</summary>
    public Thickness PaddingLG { get; set; }

    /// <summary>Gap between optional label, value, and unit parts (<c>--space-2</c>).</summary>
    public double ItemSpacing { get; set; }

    /// <summary>Outset margin of the lazy keyboard focus ring.</summary>
    public Thickness FocusRingMargin { get; set; }

    /// <summary>Opacity when disabled.</summary>
    public double DisabledOpacity { get; set; }

    /// <summary>Subtle surface tint when <see cref="LazyValueField.IsReadOnly"/> is true.</summary>
    public Color ReadOnlyBackground { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        var n = ArcPalette.Neutrals(isDarkMode);
        PaddingSM = new Thickness(10, 0);
        PaddingMD = new Thickness(12, 0);
        PaddingLG = new Thickness(14, 0);
        ItemSpacing = 8;
        FocusRingMargin = new Thickness(-4);
        DisabledOpacity = 0.5;
        ReadOnlyBackground = Oklch.MixOklab(n.Surface, n.SurfaceMuted, 0.5);
    }
}
