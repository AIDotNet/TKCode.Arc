using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Shouldly;
using TKCode.Arc.Motion;

namespace TKCode.Arc.Tests.CorePrimitives;

/// <summary>
/// Verifies that <see cref="MotionValue{T}"/>'s C# 12 <c>[InlineArray]</c> buffer and <see cref="MotionScheduler"/>'s
/// cached frame callback advance without allocating managed objects on the hot path.
/// </summary>
public class MotionValueAllocationTests
{
    [AvaloniaFact]
    public void MotionValue_Double_Advances_Without_Managed_Allocations()
    {
        var clock = new ManualFrameClock();
        using var scope = clock.Install();
        var host = new Border { Width = 100, Height = 100 };
        var window = TestHelpers.Show(host, ArcMotionLevel.Full);
        try
        {
            double latest = 0;
            var mv = new MotionValue<double>(host, 0, MotionVectors.Double);
            mv.Changed += v => latest = v;

            // Idle Jump & Velocity reads use the inline buffer with zero allocations.
            mv.Jump(10);
            var idleBefore = GC.GetAllocatedBytesForCurrentThread();
            mv.Jump(20);
            var v0 = mv.Velocity;
            var idleAlloc = GC.GetAllocatedBytesForCurrentThread() - idleBefore;
            v0.ShouldBe(0);
            idleAlloc.ShouldBe(0);

            // Start a spring animation and warm up one step.
            var task = mv.AnimateTo(100, MotionSpec.Spring(ArcSpring.Snappy));
            clock.Advance(TimeSpan.FromMilliseconds(16));
            latest.ShouldBeGreaterThan(20);

            // Measure direct IMotionDriver.Advance calls on the hot path (strict 0 bytes).
            var driver = (IMotionDriver)mv;
            var stepBefore = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 10; i++)
            {
                driver.Advance(1.0 / 60.0);
            }
            var stepAlloc = GC.GetAllocatedBytesForCurrentThread() - stepBefore;
            stepAlloc.ShouldBe(0);

            // Finish and verify arrival.
            clock.Advance(TimeSpan.FromSeconds(2));
            Dispatcher.UIThread.RunJobs();
            mv.Value.ShouldBe(100);
            mv.IsAnimating.ShouldBeFalse();
            task.IsCompletedSuccessfully.ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void MotionValue_Point_And_Rect_Are_Zero_Alloc_Idle_And_On_Advance()
    {
        var clock = new ManualFrameClock();
        using var scope = clock.Install();
        var host = new Border { Width = 100, Height = 100 };
        var window = TestHelpers.Show(host, ArcMotionLevel.Full);
        try
        {
            Point latestPoint = default;
            Rect latestRect = default;
            var pt = new MotionValue<Point>(host, new Point(0, 0), MotionVectors.Point);
            var rect = new MotionValue<Rect>(host, new Rect(0, 0, 10, 10), MotionVectors.Rect);
            pt.Changed += p => latestPoint = p;
            rect.Changed += r => latestRect = r;

            // Idle Jump and Velocity read must NOT grow the overflow buffer.
            var idleBefore = GC.GetAllocatedBytesForCurrentThread();
            pt.Jump(new Point(5, 6));
            rect.Jump(new Rect(1, 2, 30, 40));
            _ = pt.Velocity;
            _ = rect.Velocity;
            var idleAlloc = GC.GetAllocatedBytesForCurrentThread() - idleBefore;
            idleAlloc.ShouldBe(0);

            // Animate both, warm up one frame, then verify 0 bytes per Advance step.
            _ = pt.AnimateTo(new Point(100, 80), MotionSpec.Tween(TimeSpan.FromMilliseconds(400), new Avalonia.Animation.Easings.LinearEasing()));
            _ = rect.AnimateTo(new Rect(10, 20, 200, 150), MotionSpec.Spring(ArcSpring.Smooth));
            var ptDriver = (IMotionDriver)pt;
            var rectDriver = (IMotionDriver)rect;
            ptDriver.Advance(1.0 / 60.0);
            rectDriver.Advance(1.0 / 60.0);

            var stepBefore = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 8; i++)
            {
                ptDriver.Advance(1.0 / 60.0);
                rectDriver.Advance(1.0 / 60.0);
            }
            var stepAlloc = GC.GetAllocatedBytesForCurrentThread() - stepBefore;
            stepAlloc.ShouldBe(0);
            latestPoint.X.ShouldBeGreaterThan(5);
            latestRect.Width.ShouldBeGreaterThan(30);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void MotionValue_Color_Retargets_And_Settles_Cleanly()
    {
        var clock = new ManualFrameClock();
        using var scope = clock.Install();
        var host = new Border { Width = 50, Height = 50 };
        var window = TestHelpers.Show(host, ArcMotionLevel.Full);
        try
        {
            var mv = new MotionValue<Color>(host, Colors.Red, MotionVectors.Color);
            _ = mv.AnimateTo(Colors.Blue, MotionSpec.Tween(TimeSpan.FromMilliseconds(200), new Avalonia.Animation.Easings.LinearEasing()));
            clock.Advance(TimeSpan.FromMilliseconds(100));
            mv.Value.R.ShouldBeLessThan((byte)255);
            mv.Value.B.ShouldBeGreaterThan((byte)0);

            _ = mv.AnimateTo(Colors.Green, MotionSpec.Tween(TimeSpan.FromMilliseconds(200), new Avalonia.Animation.Easings.LinearEasing()));
            clock.Advance(TimeSpan.FromMilliseconds(300));
            mv.Value.ShouldBe(Colors.Green);
            mv.IsAnimating.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }
}
