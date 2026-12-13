namespace TKCode.Arc;

/// <summary>Default geometry of <see cref="VirtualizingUniformWrapPanel"/>.</summary>
[ControlDesignToken]
internal sealed class VirtualizingUniformWrapPanelToken : AbstractControlDesignToken
{
    /// <summary>Default minimum width of each column when columns are computed responsively.</summary>
    public double MinItemWidth { get; set; }

    /// <summary>Default horizontal gap between columns (<c>--space-3</c>).</summary>
    public double ColumnSpacing { get; set; }

    /// <summary>Default vertical gap between rows (<c>--space-3</c>).</summary>
    public double RowSpacing { get; set; }

    /// <summary>Default number of overscan rows realized above and below the viewport.</summary>
    public int OverscanRows { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        MinItemWidth = 220;
        ColumnSpacing = 12;
        RowSpacing = 12;
        OverscanRows = 2;
    }
}
