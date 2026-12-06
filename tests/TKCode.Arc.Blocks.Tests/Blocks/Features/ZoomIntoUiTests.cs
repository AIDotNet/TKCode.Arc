using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using TKCode.Arc.Motion;

namespace TKCode.Arc.Tests.Blocks.Features;

public class ZoomIntoUiTests
{
    private static Window Show(Control content, double width = 1100, double height = 820, ArcMotionLevel level = ArcMotionLevel.Off)
    {
        var window = TestHelpers.Show(content, level);
        window.Width = width;
        window.Height = height;
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    [AvaloniaFact]
    public void Defaults_Load_Four_Stops_With_Overview_Active_And_BuiltIn_Stage_Visible()
    {
        var zoom = new ZoomIntoUi();
        var window = Show(zoom);
        try
        {
            zoom.EffectiveStops.Count.ShouldBe(4);
            zoom.VisibleStops.Count.ShouldBe(4);
            zoom.ActiveStopIndex.ShouldBe(0);
            zoom.SelectedIndex.ShouldBe(0);
            zoom.Progress.ShouldBe(0.0, 1e-6);
            zoom.ActiveStop.ShouldNotBeNull();
            zoom.ActiveStop!.Id.ShouldBe("overview");
            zoom.CameraState.Zoom.ShouldBe(1.0, 1e-4);
            zoom.CameraState.FocusX.ShouldBe(0.5, 1e-4);
            zoom.CameraState.FocusY.ShouldBe(0.5, 1e-4);

            zoom.StageView.ShouldNotBeNull();
            zoom.StageView!.IsVisible.ShouldBeTrue();
            zoom.CustomHost.ShouldNotBeNull();
            zoom.CustomHost!.IsVisible.ShouldBeFalse();
            zoom.OverlayView.ShouldNotBeNull();
            zoom.StepPills.Count.ShouldBe(4);
            zoom.StepPills[0].IsChecked.ShouldBe(true);
            zoom.StepPills[1].IsChecked.ShouldBe(false);
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void Camera_Uses_Logarithmic_Zoom_And_Inverse_Scale_Focus_Without_Target_Drift()
    {
        ZoomIntoUiStop[] stops =
        [
            new() { Id = "wide", Zoom = 1.0, FocusX = 0.50, FocusY = 0.50 },
            new() { Id = "close", Zoom = 4.0, FocusX = 0.80, FocusY = 0.30 }
        ];

        // Dwell band holds cleanly at both ends.
        var atStartHold = ZoomIntoUiCamera.Sample(stops, ZoomIntoUiCamera.HoldMargin * 0.5);
        atStartHold.Zoom.ShouldBe(1.0, 1e-6);
        atStartHold.FocusX.ShouldBe(0.50, 1e-6);
        atStartHold.FocusY.ShouldBe(0.50, 1e-6);

        var atEndHold = ZoomIntoUiCamera.Sample(stops, 1.0 - ZoomIntoUiCamera.HoldMargin * 0.5);
        atEndHold.Zoom.ShouldBe(4.0, 1e-6);
        atEndHold.FocusX.ShouldBe(0.80, 1e-6);
        atEndHold.FocusY.ShouldBe(0.30, 1e-6);

        // Exact midpoint of logarithmic zoom is geometric mean sqrt(1.0 * 4.0) = 2.0 (not linear mean 2.5).
        var mid = ZoomIntoUiCamera.Sample(stops, 0.5);
        mid.Zoom.ShouldBe(2.0, 1e-6);

        // With inverse-scale focus interpolation, (1/1 - 1/2) / (1/1 - 1/4) = 2/3, so focus is already 2/3 toward target.
        mid.FocusX.ShouldBe(0.50 + (0.80 - 0.50) * (2.0 / 3.0), 1e-6);
        mid.FocusY.ShouldBe(0.50 + (0.30 - 0.50) * (2.0 / 3.0), 1e-6);

        // Target screen offset from viewport center shrinks strictly monotonically toward zero (zero outward drift).
        const double viewportW = 1000.0;
        const double viewportH = 600.0;
        var prevDist = double.PositiveInfinity;
        for (var i = 0; i <= 20; i++)
        {
            var p = i / 20.0;
            var s = ZoomIntoUiCamera.Sample(stops, p);
            var (scale, tx, ty) = ZoomIntoUiCamera.ComputeCustomTransform(viewportW, viewportH, s.Zoom, s.FocusX, s.FocusY);
            var targetScreenX = 0.80 * viewportW * scale + tx;
            var targetScreenY = 0.30 * viewportH * scale + ty;
            var dist = double.Hypot(targetScreenX - viewportW * 0.5, targetScreenY - viewportH * 0.5);
            dist.ShouldBeLessThanOrEqualTo(prevDist + 1e-6);
            prevDist = dist;
        }
        prevDist.ShouldBe(0.0, 1e-6);

        // Reversing the stops yields the exact reverse camera trajectory.
        ZoomIntoUiStop[] reversed = [stops[1], stops[0]];
        var forwardSample = ZoomIntoUiCamera.Sample(stops, 0.35);
        var reverseSample = ZoomIntoUiCamera.Sample(reversed, 0.65);
        reverseSample.Zoom.ShouldBe(forwardSample.Zoom, 1e-6);
        reverseSample.FocusX.ShouldBe(forwardSample.FocusX, 1e-6);
        reverseSample.FocusY.ShouldBe(forwardSample.FocusY, 1e-6);
    }

    [AvaloniaFact]
    public void GoToStop_NextStop_PreviousStop_And_SelectedIndex_Sync_Progress_And_Raise_Events()
    {
        var zoom = new ZoomIntoUi();
        var activeEvents = new List<(int Old, int New, string? Id)>();
        var selectionEvents = new List<(int Old, int New)>();
        zoom.ActiveStopChanged += (_, e) => activeEvents.Add((e.OldIndex, e.NewIndex, e.NewStop?.Id));
        zoom.SelectionChanged += (_, e) => selectionEvents.Add((e.OldIndex, e.NewIndex));

        var window = Show(zoom);
        try
        {
            zoom.GoToStop(2);
            Dispatcher.UIThread.RunJobs();
            zoom.ActiveStopIndex.ShouldBe(2);
            zoom.SelectedIndex.ShouldBe(2);
            zoom.ActiveStop!.Id.ShouldBe("peak");
            zoom.Progress.ShouldBe(2.0 / 3.0, 1e-5);
            zoom.CameraState.Zoom.ShouldBe(3.8, 1e-4);
            zoom.StepPills[2].IsChecked.ShouldBe(true);
            activeEvents.Count.ShouldBe(1);
            activeEvents[0].ShouldBe((0, 2, "peak"));
            selectionEvents.Count.ShouldBe(1);
            selectionEvents[0].ShouldBe((0, 2));

            zoom.NextStop();
            Dispatcher.UIThread.RunJobs();
            zoom.ActiveStopIndex.ShouldBe(3);
            zoom.Progress.ShouldBe(1.0, 1e-5);

            // NextStop at the last stop is a no-op.
            zoom.NextStop();
            zoom.ActiveStopIndex.ShouldBe(3);
            activeEvents.Count.ShouldBe(2);

            zoom.PreviousStop();
            Dispatcher.UIThread.RunJobs();
            zoom.ActiveStopIndex.ShouldBe(2);

            // Setting SelectedIndex directly syncs Progress and camera.
            zoom.SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            zoom.ActiveStopIndex.ShouldBe(1);
            zoom.ActiveStop!.Id.ShouldBe("chart");
            zoom.Progress.ShouldBe(1.0 / 3.0, 1e-5);
            zoom.CameraState.Zoom.ShouldBe(1.85, 1e-4);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Progress_Scrubbing_Clamps_And_Updates_ActiveStop_And_Camera()
    {
        var zoom = new ZoomIntoUi();
        var window = Show(zoom);
        try
        {
            zoom.Progress = 1.5;
            zoom.Progress.ShouldBe(1.0, 1e-6);
            zoom.ActiveStopIndex.ShouldBe(3);

            zoom.Progress = -0.4;
            zoom.Progress.ShouldBe(0.0, 1e-6);
            zoom.ActiveStopIndex.ShouldBe(0);

            zoom.Progress = double.NaN;
            zoom.Progress.ShouldBe(0.0, 1e-6);

            zoom.Progress = 0.5;
            Dispatcher.UIThread.RunJobs();
            zoom.ActiveStopIndex.ShouldBe(2);
            zoom.CameraState.Zoom.ShouldBeGreaterThan(1.85);
            zoom.CameraState.Zoom.ShouldBeLessThan(3.8);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Full_Motion_Flies_Camera_On_LiveLoop_Spring_And_Stops_At_Rest()
    {
        var clock = new ManualFrameClock();
        using var installed = clock.Install();
        var zoom = new ZoomIntoUi();
        var window = Show(zoom, level: ArcMotionLevel.Full);
        try
        {
            zoom.IsCameraRunning.ShouldBeFalse();
            zoom.GoToStop(2);
            zoom.IsCameraRunning.ShouldBeTrue();
            zoom.CameraProgress.ShouldBe(0.0, 1e-6);

            clock.Advance(TimeSpan.FromMilliseconds(120));
            Dispatcher.UIThread.RunJobs();
            zoom.CameraProgress.ShouldBeGreaterThan(0.05);
            zoom.CameraProgress.ShouldBeLessThan(2.0 / 3.0);
            zoom.CameraState.Zoom.ShouldBeGreaterThan(1.0);
            zoom.CameraState.Zoom.ShouldBeLessThan(3.8);

            clock.Advance(TimeSpan.FromSeconds(2.5));
            Dispatcher.UIThread.RunJobs();
            zoom.IsCameraRunning.ShouldBeFalse();
            zoom.CameraProgress.ShouldBe(2.0 / 3.0, 1e-3);
            zoom.CameraState.Zoom.ShouldBe(3.8, 1e-2);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Reduced_Motion_Snaps_Discretely_Between_Stops_Without_Continuous_Flight()
    {
        var clock = new ManualFrameClock();
        using var installed = clock.Install();
        var zoom = new ZoomIntoUi();
        var window = Show(zoom, level: ArcMotionLevel.Reduced);
        try
        {
            // Partial scroll within stop 0's neighborhood holds camera cleanly at stop 0 (no continuous zoom).
            zoom.Progress = 0.14;
            Dispatcher.UIThread.RunJobs();
            zoom.IsCameraRunning.ShouldBeFalse();
            zoom.ActiveStopIndex.ShouldBe(0);
            zoom.CameraState.Zoom.ShouldBe(1.0, 1e-6);

            // Crossing into stop 1 jumps directly to stop 1 without running LiveLoop.
            zoom.Progress = 0.34;
            Dispatcher.UIThread.RunJobs();
            zoom.IsCameraRunning.ShouldBeFalse();
            zoom.ActiveStopIndex.ShouldBe(1);
            zoom.CameraState.Zoom.ShouldBe(1.85, 1e-4);

            zoom.GoToStop(2);
            Dispatcher.UIThread.RunJobs();
            zoom.IsCameraRunning.ShouldBeFalse();
            zoom.CameraState.Zoom.ShouldBe(3.8, 1e-4);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Keyboard_Navigation_Walks_Stops_And_Skips_Disabled_And_Hidden_Stops()
    {
        var stops = new AvaloniaList<ZoomIntoUiStop>
        {
            new() { Id = "s0", Title = "Overview", Zoom = 1.0, FocusX = 0.5, FocusY = 0.5 },
            new() { Id = "s1", Title = "Locked", Zoom = 1.8, FocusX = 0.4, FocusY = 0.5, IsEnabled = false },
            new() { Id = "s2", Title = "Hidden", Zoom = 2.4, FocusX = 0.6, FocusY = 0.4, IsVisible = false },
            new() { Id = "s3", Title = "Detail", Zoom = 3.2, FocusX = 0.65, FocusY = 0.45 },
            new() { Id = "s4", Title = "Thread", Zoom = 2.2, FocusX = 0.8, FocusY = 0.5 }
        };
        var zoom = new ZoomIntoUi { Stops = stops };
        var window = Show(zoom);
        try
        {
            // Hidden stop is omitted from visible stops and pills; disabled stop stays visible but disabled.
            zoom.VisibleStops.Select(s => s.Id).ShouldBe(["s0", "s1", "s3", "s4"]);
            zoom.StepPills.Count.ShouldBe(4);
            zoom.StepPills[1].IsEnabled.ShouldBeFalse();

            zoom.StageRegion!.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();

            // ArrowRight from s0 skips disabled s1 and lands directly on s3 (visible index 2).
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            zoom.ActiveStopIndex.ShouldBe(2);
            zoom.ActiveStop!.Id.ShouldBe("s3");

            // PageDown advances to s4 (visible index 3).
            window.KeyPressQwerty(PhysicalKey.PageDown, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            zoom.ActiveStopIndex.ShouldBe(3);

            // Home returns to first enabled stop s0.
            window.KeyPressQwerty(PhysicalKey.Home, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            zoom.ActiveStopIndex.ShouldBe(0);

            // End jumps to last enabled stop s4.
            window.KeyPressQwerty(PhysicalKey.End, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            zoom.ActiveStopIndex.ShouldBe(3);

            // Digit3 jumps directly to visible stop index 2 (s3), while Digit2 (disabled s1) is ignored.
            window.KeyPressQwerty(PhysicalKey.Digit3, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            zoom.ActiveStopIndex.ShouldBe(2);

            window.KeyPressQwerty(PhysicalKey.Digit2, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            zoom.ActiveStopIndex.ShouldBe(2);

            // ArrowLeft skips disabled s1 and returns to s0.
            window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            zoom.ActiveStopIndex.ShouldBe(0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Ancestor_ScrollViewer_And_Standalone_Wheel_Respect_TracksScroll()
    {
        var zoom = new ZoomIntoUi { Height = 1600 };
        var viewer = new ScrollViewer { Content = zoom };
        var window = Show(viewer, width: 1100, height: 700);
        try
        {
            zoom.Progress.ShouldBe(0.0, 1e-4);

            viewer.Offset = new Vector(0, 450);
            Dispatcher.UIThread.RunJobs();
            zoom.Progress.ShouldBe(0.5, 0.05);
            zoom.ActiveStopIndex.ShouldBeGreaterThan(0);

            viewer.Offset = new Vector(0, 900);
            Dispatcher.UIThread.RunJobs();
            zoom.Progress.ShouldBe(1.0, 0.05);
            zoom.ActiveStopIndex.ShouldBe(3);

            // Disabling TracksScroll stops scroll updates from changing Progress.
            zoom.TracksScroll = false;
            zoom.Progress = 0.25;
            viewer.Offset = new Vector(0, 0);
            Dispatcher.UIThread.RunJobs();
            zoom.Progress.ShouldBe(0.25, 1e-4);
        }
        finally
        {
            window.Close();
        }

        // Standalone wheel scrubbing works without a scrollable ancestor when TracksScroll is true.
        var standalone = new ZoomIntoUi();
        var standaloneWindow = Show(standalone, width: 1000, height: 820);
        try
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            var stageBounds = standalone.StageRegion!.Bounds;
            var center = standalone.StageRegion.TranslatePoint(new Point(stageBounds.Width * 0.5, stageBounds.Height * 0.5), standaloneWindow)!.Value;
            standaloneWindow.MouseWheel(center, new Vector(0, -3), RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            standalone.Progress.ShouldBeGreaterThan(0.1);

            standalone.TracksScroll = false;
            var frozen = standalone.Progress;
            standaloneWindow.MouseWheel(center, new Vector(0, -4), RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            standalone.Progress.ShouldBe(frozen, 1e-6);
        }
        finally
        {
            standaloneWindow.Close();
        }
    }

    [AvaloniaFact]
    public void CustomScreenContent_Hides_BuiltIn_Stage_And_Applies_Camera_Transform()
    {
        var customScreen = new Border { Child = new TextBlock { Text = "Custom Product UI" } };
        var zoom = new ZoomIntoUi { CustomScreenContent = customScreen };
        var window = Show(zoom, width: 1100, height: 820);
        try
        {
            zoom.Classes.Contains(ZoomIntoUi.CustomScreenPseudoClass).ShouldBeTrue();
            zoom.StageView!.IsVisible.ShouldBeFalse();
            zoom.CustomHost!.IsVisible.ShouldBeTrue();
            zoom.CustomHost.Content.ShouldBe(customScreen);

            zoom.GoToStop(2);
            Dispatcher.UIThread.RunJobs();

            var hostSize = zoom.CustomHost.Bounds.Size;
            hostSize.Width.ShouldBeGreaterThan(0);
            hostSize.Height.ShouldBeGreaterThan(0);

            var stop = zoom.ActiveStop!;
            zoom.CustomScaleTransform.ScaleX.ShouldBe(stop.Zoom, 1e-4);
            zoom.CustomScaleTransform.ScaleY.ShouldBe(stop.Zoom, 1e-4);

            // Verify the focused normalized coordinate maps right onto the custom host's center.
            var screenX = stop.FocusX * hostSize.Width * zoom.CustomScaleTransform.ScaleX + zoom.CustomTranslateTransform.X;
            var screenY = stop.FocusY * hostSize.Height * zoom.CustomScaleTransform.ScaleY + zoom.CustomTranslateTransform.Y;
            screenX.ShouldBe(hostSize.Width * 0.5, 0.5);
            screenY.ShouldBe(hostSize.Height * 0.5, 0.5);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ShowStepControls_Compact_Layout_And_NoHeader_Apply_Expected_States()
    {
        var zoom = new ZoomIntoUi
        {
            Heading = null,
            Subtitle = null,
            ShowStepControls = false
        };
        var window = Show(zoom, width: 480, height: 760);
        try
        {
            zoom.Classes.Contains(ZoomIntoUi.NoHeaderPseudoClass).ShouldBeTrue();
            zoom.Classes.Contains(ZoomIntoUi.CompactPseudoClass).ShouldBeTrue();
            zoom.StepBar!.IsVisible.ShouldBeFalse();
            zoom.StepBar.IsStretched.ShouldBeTrue();

            zoom.ShowStepControls = true;
            Dispatcher.UIThread.RunJobs();
            zoom.StepBar.IsVisible.ShouldBeTrue();
            Grid.GetRow(zoom.StepBar).ShouldBe(0);
            Grid.GetRow(zoom.CaptionSwap!).ShouldBe(1);

            window.Width = 1000;
            Dispatcher.UIThread.RunJobs();
            zoom.Classes.Contains(ZoomIntoUi.CompactPseudoClass).ShouldBeFalse();
            zoom.StepBar.IsStretched.ShouldBeFalse();
            Grid.GetColumn(zoom.StepBar).ShouldBe(1);
            Grid.GetRow(zoom.CaptionSwap!).ShouldBe(0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Dynamic_Stops_And_Dark_Theme_Switch_Update_Cleanly()
    {
        var stops = new AvaloniaList<ZoomIntoUiStop>
        {
            new() { Id = "a", Title = "First", Zoom = 1.0, FocusX = 0.5, FocusY = 0.5 },
            new() { Id = "b", Title = "Second", Zoom = 2.5, FocusX = 0.7, FocusY = 0.4, CalloutLabel = "Peak", CalloutValue = "99%" }
        };
        var zoom = new ZoomIntoUi { Stops = stops };
        var window = Show(zoom);
        try
        {
            zoom.StepPills.Count.ShouldBe(2);
            stops.Add(new ZoomIntoUiStop { Id = "c", Title = "Third", Zoom = 3.5, FocusX = 0.3, FocusY = 0.6 });
            Dispatcher.UIThread.RunJobs();
            zoom.StepPills.Count.ShouldBe(3);

            zoom.GoToStop(2);
            Dispatcher.UIThread.RunJobs();
            zoom.ActiveStop!.Id.ShouldBe("c");

            await TestHelpers.ApplyAsync(TestHelpers.Dark);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            zoom.CameraState.Zoom.ShouldBe(3.5, 1e-4);
        }
        finally
        {
            window.Close();
            await TestHelpers.ApplyAsync(null);
        }
    }
}
