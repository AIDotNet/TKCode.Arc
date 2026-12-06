namespace TKCode.Arc;

[ControlDesignToken]
internal sealed class BeeswarmToken : AbstractControlDesignToken
{
    /// <summary>Maximum dot radius in pixels; shrinks responsively until the densest row fits its band.</summary>
    public double DotRadius { get; set; }

    /// <summary>Smallest dot radius in pixels when packing dense populations.</summary>
    public double MinDotRadius { get; set; }

    /// <summary>Minimum clearance in pixels between neighbouring packed dots.</summary>
    public double DotGap { get; set; }

    /// <summary>Maximum distance in pixels from the pointer to pick the nearest dot.</summary>
    public double HitRadius { get; set; }

    /// <summary>Vertical space in pixels between grouped rows.</summary>
    public double RowGap { get; set; }

    /// <summary>Height in pixels reserved below the plot for the x axis and tick labels.</summary>
    public double AxisHeight { get; set; }

    /// <summary>Space in pixels between the summary line and the plot, and between the axis and the legend.</summary>
    public double HeaderGap { get; set; }

    /// <summary>Space in pixels between the active dot and its floating tooltip.</summary>
    public double TooltipGap { get; set; }

    /// <summary>Visual width in pixels of the left and right range brush resize grips.</summary>
    public double BrushHandleWidth { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        DotRadius = 5;
        MinDotRadius = 1.4;
        DotGap = 1.5;
        HitRadius = 24;
        RowGap = 12;
        AxisHeight = 28;
        HeaderGap = 10;
        TooltipGap = 12;
        BrushHandleWidth = 6;
    }
}
