namespace TKCode.Arc;

[ControlDesignToken]
internal sealed class ChordDiagramToken : AbstractControlDesignToken
{
    /// <summary>Radial thickness of each outer group arc in pixels.</summary>
    public double ArcThickness { get; set; }

    /// <summary>Corner radius of each outer group arc in pixels.</summary>
    public double ArcCornerRadius { get; set; }

    /// <summary>Angular gap between neighbouring outer group arcs in radians.</summary>
    public double PadAngle { get; set; }

    /// <summary>Radial gap between the inner edge of the outer ring and the chord ribbons in pixels.</summary>
    public double RibbonInset { get; set; }

    /// <summary>Radial gap between the outer edge of the ring and the arc labels in pixels.</summary>
    public double LabelGap { get; set; }

    /// <summary>Space between the ring and a legend stacked below it.</summary>
    public double FigureGap { get; set; }

    /// <summary>Space between the ring and a legend beside it.</summary>
    public double LegendGap { get; set; }

    /// <summary>The legend moves below the ring when less than this width is left for it.</summary>
    public double LegendMinWidth { get; set; }

    /// <summary>Widest a legend beside the ring grows.</summary>
    public double LegendMaxWidth { get; set; }

    /// <summary>Height of each interactive legend row.</summary>
    public double LegendRowHeight { get; set; }

    /// <summary>Corner radius of a legend row's hover, active, and focus marks.</summary>
    public double LegendRowRadius { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        ArcThickness = 14;
        ArcCornerRadius = 3;
        PadAngle = 0.04;
        RibbonInset = 3;
        LabelGap = 8;
        FigureGap = 16;
        LegendGap = 24;
        LegendMinWidth = 200;
        LegendMaxWidth = 280;
        LegendRowHeight = 34;
        LegendRowRadius = 8;
    }
}
