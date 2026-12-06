namespace TKCode.Arc;

/// <summary>Curated default tour stops shown by <see cref="ZoomIntoUi"/> when no custom stops are supplied.</summary>
internal static class ZoomIntoUiDefaults
{
    /// <summary>Creates the four-stop product narrative walking from workspace overview down to a single peak and its linked thread.</summary>
    public static ZoomIntoUiStop[] CreateStops() =>
    [
        new()
        {
            Id = "overview",
            Target = "screen",
            Eyebrow = "01 · Overview",
            Badge = "1.0×",
            Title = "Everything in one live frame",
            Description = "Start with the full Tidal workspace: navigation, top-line KPIs, expansion trajectory, and live customer upgrades moving together.",
            Zoom = 1.0,
            FocusX = 0.50,
            FocusY = 0.50,
            CalloutLabel = "Net MRR",
            CalloutValue = "$184.2K"
        },
        new()
        {
            Id = "chart",
            Target = "chart",
            Eyebrow = "02 · Trend panel",
            Badge = "1.9×",
            Title = "Glide straight into the revenue curve",
            Description = "Fly into the daily expansion chart to compare current velocity against baseline while keeping the rest of the workspace softly framed.",
            Zoom = 1.85,
            FocusX = ZoomIntoUiStage.ChartFocusX,
            FocusY = ZoomIntoUiStage.ChartFocusY,
            CalloutLabel = "14-day growth",
            CalloutValue = "+18.4%"
        },
        new()
        {
            Id = "peak",
            Target = "peak",
            Eyebrow = "03 · Breakout signal",
            Badge = "3.8×",
            Title = "Lock onto a single data point",
            Description = "Every axis, curve, and metric stays razor-sharp as the camera magnifies the May 11 breakout peak at $14,820.",
            Zoom = 3.8,
            FocusX = ZoomIntoUiStage.PeakFocusX,
            FocusY = ZoomIntoUiStage.PeakFocusY,
            CalloutLabel = "May 11 peak",
            CalloutValue = "$14,820"
        },
        new()
        {
            Id = "insight",
            Target = "insight",
            Eyebrow = "04 · Linked thread",
            Badge = "2.2×",
            Title = "Read the team context beside the spike",
            Description = "Pan from the breakout point straight to the pinned thread so revenue anomalies and product decisions never separate.",
            Zoom = 2.15,
            FocusX = ZoomIntoUiStage.InsightFocusX,
            FocusY = ZoomIntoUiStage.InsightFocusY,
            CalloutLabel = "Enterprise lift",
            CalloutValue = "+$4.2K MRR"
        }
    ];
}
