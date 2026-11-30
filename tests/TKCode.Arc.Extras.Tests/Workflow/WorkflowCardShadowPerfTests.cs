using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Shouldly;

namespace TKCode.Arc.Tests.Workflow;

/// <summary>
/// Verifies that <see cref="WorkflowCardShadow"/> caches its split shadow definitions so steady-state panning/repaints
/// avoid allocating per-frame <see cref="List{T}"/> instances.
/// </summary>
public class WorkflowCardShadowPerfTests
{
    [AvaloniaFact]
    public void WorkflowCardShadow_Renders_Repeated_Frames_With_Minimal_Allocations()
    {
        var shadows = new BoxShadows(
            new BoxShadow { OffsetX = 0, OffsetY = 1, Blur = 0, Spread = 0, IsInset = true, Color = Color.FromArgb(40, 255, 255, 255) },
            [new BoxShadow { OffsetX = 0, OffsetY = 4, Blur = 12, Spread = 0, IsInset = false, Color = Color.FromArgb(30, 0, 0, 0) }]);

        var shadow = new WorkflowCardShadow
        {
            Width = 220,
            Height = 96,
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Shadows = shadows
        };
        var window = TestHelpers.Show(shadow);
        try
        {
            var (bytesPerFrame, msPerFrame) = ComponentDeepProbe.MeasureRenderFrame(shadow, warmupFrames: 3, measuredFrames: 12);
            Console.WriteLine($"PERF WorkflowCardShadow steady frame: {bytesPerFrame:F0} B/frame, {msPerFrame:F2} ms/frame");
            // Headless render pipeline itself allocates a small compositor frame record; splitting shadows per frame used to add extra List/array churn on top.
            bytesPerFrame.ShouldBeLessThan(8192);
        }
        finally
        {
            window.Close();
        }
    }
}
