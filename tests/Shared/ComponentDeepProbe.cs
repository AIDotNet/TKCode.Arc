using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Shouldly;
using TKCode.Arc.Motion;

namespace TKCode.Arc.Tests;

/// <summary>
/// Shared deep-testing probe for controls: lifecycle &amp; extreme-bounds resilience, Light/Dark theme switching,
/// WeakReference leak verification, per-frame steady-state allocation measurement, and multi-cycle memory footprint.
/// </summary>
internal static class ComponentDeepProbe
{
    /// <summary>
    /// Attaches <paramref name="create"/>, exercises default/tiny/normal layout, switches Light -&gt; Dark -&gt; Light,
    /// renders each state, and verifies finite bounds and clean detach.
    /// </summary>
    public static async Task VerifyLifecycleAndThemeAsync(
        Func<Control> create,
        Action<Control>? exercise = null,
        ArcMotionLevel motion = ArcMotionLevel.Off)
    {
        var control = create();
        var window = TestHelpers.Show(control, motion);
        try
        {
            window.Width = 640;
            window.Height = 420;
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            AssertFiniteBounds(control);

            exercise?.Invoke(control);
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();

            // Tiny bounds stress (0x0 / 1x1 must not throw or produce NaN/Infinity).
            window.Width = 1;
            window.Height = 1;
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            AssertFiniteBounds(control);

            // Restore and toggle Dark -> Light.
            window.Width = 640;
            window.Height = 420;
            await TestHelpers.ApplyAsync(TestHelpers.Dark);
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            AssertFiniteBounds(control);

            await TestHelpers.ApplyAsync(null);
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            AssertFiniteBounds(control);
        }
        finally
        {
            window.Content = null;
            window.Close();
            Dispatcher.UIThread.RunJobs();
            await TestHelpers.ApplyAsync(null);
        }
    }

    /// <summary>
    /// Shows a control, runs <paramref name="whileShown"/>, closes its window, and asserts the control is collected.
    /// </summary>
    public static void VerifyCollected<T>(
        Func<T> create,
        Action<T>? whileShown = null,
        ArcMotionLevel level = ArcMotionLevel.Off)
        where T : Control
    {
        var weak = TestHelpers.ShowAndClose(create, whileShown, level);
        TestHelpers.Collect(weak);
        weak.IsAlive.ShouldBeFalse($"{typeof(T).Name} remained rooted after detaching from its window.");
    }

    /// <summary>
    /// Warms up a shown control, then measures average managed bytes allocated on the UI thread per
    /// <c>InvalidateVisual() + ForceRenderTimerTick()</c> frame.
    /// </summary>
    public static (double BytesPerFrame, double MillisecondsPerFrame) MeasureRenderFrame(
        Control control,
        int warmupFrames = 3,
        int measuredFrames = 10)
    {
        for (var i = 0; i < warmupFrames; i++)
        {
            control.InvalidateVisual();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < measuredFrames; i++)
        {
            control.InvalidateVisual();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }
        watch.Stop();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        return ((double)allocated / measuredFrames, watch.Elapsed.TotalMilliseconds / measuredFrames);
    }

    /// <summary>
    /// Runs <paramref name="cycles"/> create-show-render-close rounds and returns the managed heap growth (in bytes)
    /// between the midpoint and the end to catch unbounded static caches or leaks.
    /// </summary>
    public static long MeasureSteadyStateHeapGrowth(Func<Control> create, int cycles = 12)
    {
        var half = Math.Max(2, cycles / 2);
        RunCycles(create, half);
        ForceFullCollect();
        var baseline = GC.GetTotalMemory(forceFullCollection: true);

        RunCycles(create, cycles - half);
        ForceFullCollect();
        var after = GC.GetTotalMemory(forceFullCollection: true);
        return Math.Max(0, after - baseline);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunCycles(Func<Control> create, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var weak = TestHelpers.ShowAndClose(create, static _ =>
            {
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            });
            TestHelpers.Collect(weak);
        }
    }

    private static void ForceFullCollect()
    {
        for (var i = 0; i < 3; i++)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
        }
    }

    private static void AssertFiniteBounds(Control control)
    {
        var bounds = control.Bounds;
        double.IsNaN(bounds.Width).ShouldBeFalse($"{control.GetType().Name}.Bounds.Width was NaN.");
        double.IsNaN(bounds.Height).ShouldBeFalse($"{control.GetType().Name}.Bounds.Height was NaN.");
        double.IsInfinity(bounds.Width).ShouldBeFalse($"{control.GetType().Name}.Bounds.Width was Infinity.");
        double.IsInfinity(bounds.Height).ShouldBeFalse($"{control.GetType().Name}.Bounds.Height was Infinity.");
    }
}
