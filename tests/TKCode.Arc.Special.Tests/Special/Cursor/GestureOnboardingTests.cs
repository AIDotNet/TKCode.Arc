using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Shouldly;
using TKCode.Arc;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;
using Xunit;

namespace TKCode.Arc.Tests.Special.Cursor;

/// <summary>
/// GestureOnboarding: curated defaults, navigation and completion lifecycle, all four interactive gesture stages
/// (swipe, press and hold, double tap, pull to refresh), keyboard accessibility, coach loop pause/resume and key poses,
/// responsive wide/compact layout, custom steps, and live-region announcements.
/// </summary>
public class GestureOnboardingTests
{
    private const double Frame = 1.0 / 60.0;

    private static (Window Window, GestureOnboarding Control) ShowOnboarding(
        double width = 760,
        ArcMotionLevel level = ArcMotionLevel.Off,
        bool autoAdvance = false,
        Action<GestureOnboarding>? setup = null)
    {
        var control = new GestureOnboarding
        {
            Width = width,
            AutoAdvance = autoAdvance,
            VerticalAlignment = VerticalAlignment.Top
        };
        setup?.Invoke(control);
        var window = TestHelpers.Show(control, level);
        window.Width = Math.Max(width + 80, 900);
        window.Height = 760;
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        return (window, control);
    }

    private static Point StageAt(GestureOnboarding control, double designX, double designY)
    {
        var stage = control.Stage!;
        var scale = Math.Min(
            stage.Bounds.Width / GestureOnboardingStageSurface.DesignWidth,
            stage.Bounds.Height / GestureOnboardingStageSurface.DesignHeight);
        var ox = (stage.Bounds.Width - (GestureOnboardingStageSurface.DesignWidth * scale)) * 0.5;
        var oy = (stage.Bounds.Height - (GestureOnboardingStageSurface.DesignHeight * scale)) * 0.5;
        var local = new Point(ox + (designX * scale), oy + (designY * scale));
        return stage.TranslatePoint(local, TopLevel.GetTopLevel(control)!) ?? default;
    }

    private static void DragStage(Window window, GestureOnboarding control, Point fromDesign, Point toDesign, int steps = 12)
    {
        var start = StageAt(control, fromDesign.X, fromDesign.Y);
        window.MouseMove(start);
        window.MouseDown(start, MouseButton.Left);
        for (var i = 1; i <= steps; i++)
        {
            var u = i / (double)steps;
            var p = StageAt(
                control,
                fromDesign.X + ((toDesign.X - fromDesign.X) * u),
                fromDesign.Y + ((toDesign.Y - fromDesign.Y) * u));
            window.MouseMove(p, RawInputModifiers.LeftMouseButton);
            control.StepSimulation(Frame);
        }
        var end = StageAt(control, toDesign.X, toDesign.Y);
        window.MouseUp(end, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static T Part<T>(GestureOnboarding control, string name) where T : Control =>
        TestHelpers.Descendant<T>(control, name);

    [AvaloniaFact]
    public void Defaults_Provide_Four_Curated_Gesture_Steps()
    {
        var first = new GestureOnboarding();
        var second = new GestureOnboarding();

        first.Label.ShouldBe("Gesture onboarding");
        first.CurrentIndex.ShouldBe(0);
        first.IsCompleted.ShouldBeFalse();
        first.AutoAdvance.ShouldBeTrue();
        first.ShowSkip.ShouldBeTrue();
        first.ShowProgress.ShouldBeTrue();
        first.CoachDelay.ShouldBe(TimeSpan.FromMilliseconds(2400));
        first.Speed.ShouldBe(1.0);
        first.IsPaused.ShouldBeFalse();
        first.Steps.ShouldBeNull();

        first.EffectiveSteps.Count.ShouldBe(4);
        first.EffectiveSteps.Select(s => s.Gesture).ShouldBe(
        [
            GestureKind.Swipe,
            GestureKind.PressAndHold,
            GestureKind.DoubleTap,
            GestureKind.PullToRefresh
        ]);

        // Completing a step on one instance must not mutate another instance's default steps.
        first.CompleteCurrentStep();
        first.EffectiveSteps[0].IsCompleted.ShouldBeTrue();
        second.EffectiveSteps[0].IsCompleted.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void Navigation_Methods_Update_Index_Raise_SelectionChanged_And_Complete_On_Last_Slide()
    {
        var (window, control) = ShowOnboarding();
        try
        {
            var selections = new List<GestureOnboardingSelectionChangedEventArgs>();
            var completedCount = 0;
            control.SelectionChanged += (_, e) => selections.Add(e);
            control.Completed += (_, _) => completedCount++;

            control.Next();
            control.CurrentIndex.ShouldBe(1);
            selections.Count.ShouldBe(1);
            selections[0].OldIndex.ShouldBe(0);
            selections[0].NewIndex.ShouldBe(1);
            selections[0].OldStep!.Gesture.ShouldBe(GestureKind.Swipe);
            selections[0].NewStep!.Gesture.ShouldBe(GestureKind.PressAndHold);

            control.GoTo(3);
            control.CurrentIndex.ShouldBe(3);

            control.Previous();
            control.CurrentIndex.ShouldBe(2);

            control.GoTo(99);
            control.CurrentIndex.ShouldBe(3);
            control.IsCompleted.ShouldBeFalse();

            // Advancing past the last slide enters the summary celebration state.
            control.Next();
            control.IsCompleted.ShouldBeTrue();
            completedCount.ShouldBe(1);
            control.Classes.Contains(GestureOnboarding.CompletedPseudoClass).ShouldBeTrue();
            Part<Control>(control, GestureOnboarding.ReplayPart).IsVisible.ShouldBeTrue();

            // Previous from summary returns to the last slide.
            control.Previous();
            control.IsCompleted.ShouldBeFalse();
            control.CurrentIndex.ShouldBe(3);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Swipe_Stage_Drag_Left_Past_Threshold_Archives_And_Completes_Step()
    {
        var (window, control) = ShowOnboarding();
        try
        {
            var completed = new List<GestureOnboardingStepCompletedEventArgs>();
            control.StepCompleted += (_, e) => completed.Add(e);

            // Short drag below threshold and flick distance springs back without completing.
            DragStage(window, control, new Point(290, 136), new Point(265, 136), steps: 6);
            control.Stage!.CurrentSwipeArchived.ShouldBeFalse();
            control.EffectiveSteps[0].IsCompleted.ShouldBeFalse();
            completed.ShouldBeEmpty();

            // Full swipe left past threshold archives the unread message and completes step 0.
            DragStage(window, control, new Point(310, 136), new Point(150, 136), steps: 14);
            control.Stage.CurrentSwipeArchived.ShouldBeTrue();
            control.EffectiveSteps[0].IsCompleted.ShouldBeTrue();
            completed.Count.ShouldBe(1);
            completed[0].Index.ShouldBe(0);
            completed[0].Step.Gesture.ShouldBe(GestureKind.Swipe);
            control.Classes.Contains(GestureOnboarding.StepDonePseudoClass).ShouldBeTrue();
            Part<Border>(control, GestureOnboarding.DonePillPart).IsVisible.ShouldBeTrue();
            Part<ArcRing>(control, GestureOnboarding.ProgressRingPart).Value.ShouldBe(0.25, 0.001);
            control.LastAnnouncement.ShouldContain("Archived");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void PressAndHold_Stage_Resets_On_Early_Release_And_Completes_After_600ms()
    {
        var (window, control) = ShowOnboarding();
        try
        {
            control.GoTo(1);
            Dispatcher.UIThread.RunJobs();
            var completed = new List<GestureOnboardingStepCompletedEventArgs>();
            control.StepCompleted += (_, e) => completed.Add(e);

            var pt = StageAt(control, 200, 148);

            // Hold for 250ms then release early: progress resets and step does not complete.
            window.MouseMove(pt);
            window.MouseDown(pt, MouseButton.Left);
            for (var i = 0; i < 15; i++)
            {
                control.StepSimulation(Frame);
            }
            control.Stage!.CurrentHoldProgress.ShouldBeGreaterThan(0.3);
            control.Stage.IsPeekOpen.ShouldBeFalse();

            window.MouseUp(pt, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            control.Stage.CurrentHoldProgress.ShouldBe(0, 0.001);
            control.EffectiveSteps[1].IsCompleted.ShouldBeFalse();
            completed.ShouldBeEmpty();

            // Hold past 600ms: ring fills, peek opens, step completes once.
            window.MouseDown(pt, MouseButton.Left);
            for (var i = 0; i < 42; i++)
            {
                control.StepSimulation(Frame);
            }
            window.MouseUp(pt, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            control.Stage.IsPeekOpen.ShouldBeTrue();
            control.EffectiveSteps[1].IsCompleted.ShouldBeTrue();
            completed.Count.ShouldBe(1);
            completed[0].Index.ShouldBe(1);
            completed[0].Step.Gesture.ShouldBe(GestureKind.PressAndHold);

            // Escape closes the open peek without skipping the slide.
            control.Stage.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            control.Stage.IsPeekOpen.ShouldBeFalse();
            control.CurrentIndex.ShouldBe(1);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void DoubleTap_Stage_Pops_Heart_And_Likes_Post()
    {
        var (window, control) = ShowOnboarding();
        try
        {
            control.GoTo(2);
            Dispatcher.UIThread.RunJobs();
            var completed = new List<GestureOnboardingStepCompletedEventArgs>();
            control.StepCompleted += (_, e) => completed.Add(e);

            var pt = StageAt(control, 212, 172);

            // Single tap does not complete.
            window.MouseMove(pt);
            window.MouseDown(pt, MouseButton.Left);
            window.MouseUp(pt, MouseButton.Left);
            control.StepSimulation(0.6); // let the double-tap window expire
            control.Stage!.CurrentTapLiked.ShouldBeFalse();
            completed.ShouldBeEmpty();

            // Two quick taps complete the double-tap gesture.
            window.MouseDown(pt, MouseButton.Left);
            window.MouseUp(pt, MouseButton.Left);
            control.StepSimulation(0.1);
            window.MouseDown(pt, MouseButton.Left);
            window.MouseUp(pt, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            control.Stage.CurrentTapLiked.ShouldBeTrue();
            control.EffectiveSteps[2].IsCompleted.ShouldBeTrue();
            completed.Count.ShouldBe(1);
            completed[0].Index.ShouldBe(2);
            completed[0].Step.Gesture.ShouldBe(GestureKind.DoubleTap);

            // Repeating double tap does not raise StepCompleted twice.
            control.StepSimulation(0.1);
            window.MouseDown(pt, MouseButton.Left);
            window.MouseUp(pt, MouseButton.Left);
            control.StepSimulation(0.08);
            window.MouseDown(pt, MouseButton.Left);
            window.MouseUp(pt, MouseButton.Left);
            completed.Count.ShouldBe(1);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void PullToRefresh_Stage_Pulls_With_RubberBand_And_Refreshes_Feed()
    {
        var (window, control) = ShowOnboarding();
        try
        {
            control.GoTo(3);
            Dispatcher.UIThread.RunJobs();
            var completed = new List<GestureOnboardingStepCompletedEventArgs>();
            control.StepCompleted += (_, e) => completed.Add(e);

            // Short pull below threshold does not refresh.
            DragStage(window, control, new Point(200, 120), new Point(200, 165), steps: 6);
            control.Stage!.CurrentPullRefreshed.ShouldBeFalse();
            completed.ShouldBeEmpty();

            // Deep pull past threshold refreshes the feed and completes step 3.
            DragStage(window, control, new Point(200, 110), new Point(200, 290), steps: 14);
            control.Stage.CurrentPullRefreshed.ShouldBeTrue();
            control.EffectiveSteps[3].IsCompleted.ShouldBeTrue();
            completed.Count.ShouldBe(1);
            completed[0].Index.ShouldBe(3);
            completed[0].Step.Gesture.ShouldBe(GestureKind.PullToRefresh);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Keyboard_Shortcuts_Complete_Every_Gesture_And_Navigate_Slides()
    {
        var (window, control) = ShowOnboarding();
        try
        {
            var stage = control.Stage!;
            stage.Focus(NavigationMethod.Tab);

            // Slide 0 (Swipe): Left arrow archives.
            window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
            control.EffectiveSteps[0].IsCompleted.ShouldBeTrue();
            stage.CurrentSwipeArchived.ShouldBeTrue();

            // Right arrow advances to Slide 1 (Press and hold).
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            control.CurrentIndex.ShouldBe(1);

            // Space opens peek (instant under motion off), Escape closes it.
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            control.EffectiveSteps[1].IsCompleted.ShouldBeTrue();
            stage.IsPeekOpen.ShouldBeTrue();
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            stage.IsPeekOpen.ShouldBeFalse();

            // Right arrow advances to Slide 2 (Double tap).
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            control.CurrentIndex.ShouldBe(2);

            // Enter twice likes the post.
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            control.EffectiveSteps[2].IsCompleted.ShouldBeFalse();
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            control.EffectiveSteps[2].IsCompleted.ShouldBeTrue();
            stage.CurrentTapLiked.ShouldBeTrue();

            // Right arrow advances to Slide 3 (Pull to refresh).
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            control.CurrentIndex.ShouldBe(3);

            // Down arrow refreshes the activity feed.
            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            control.EffectiveSteps[3].IsCompleted.ShouldBeTrue();
            stage.CurrentPullRefreshed.ShouldBeTrue();

            // Right arrow finishes tour and shows summary.
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            control.IsCompleted.ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Skip_And_ShowSkip_Raise_Skipped_And_Respect_Visibility()
    {
        var (window, control) = ShowOnboarding();
        try
        {
            var skippedCount = 0;
            var completedCount = 0;
            control.Skipped += (_, _) => skippedCount++;
            control.Completed += (_, _) => completedCount++;

            var skipButton = Part<Control>(control, GestureOnboarding.SkipPart);
            skipButton.IsVisible.ShouldBeTrue();

            control.Stage!.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            skippedCount.ShouldBe(1);
            control.CurrentIndex.ShouldBe(1);

            // Hiding skip hides the button and prevents Escape from skipping.
            control.ShowSkip = false;
            Dispatcher.UIThread.RunJobs();
            skipButton.IsVisible.ShouldBeFalse();
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            skippedCount.ShouldBe(1);
            control.CurrentIndex.ShouldBe(1);

            // Re-enabling skip and skipping on the final slide completes the tour.
            control.ShowSkip = true;
            control.GoTo(3);
            Dispatcher.UIThread.RunJobs();
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            skippedCount.ShouldBe(2);
            completedCount.ShouldBe(1);
            control.IsCompleted.ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Reset_Clears_Completion_State_And_All_Stages()
    {
        var (window, control) = ShowOnboarding();
        try
        {
            control.CompleteCurrentStep();
            control.Next();
            control.CompleteCurrentStep();
            control.Next();
            control.CompleteCurrentStep();
            control.Next();
            control.CompleteCurrentStep();
            control.Next();
            control.IsCompleted.ShouldBeTrue();

            control.Reset();
            Dispatcher.UIThread.RunJobs();

            control.IsCompleted.ShouldBeFalse();
            control.CurrentIndex.ShouldBe(0);
            control.EffectiveSteps.ShouldAllBe(s => !s.IsCompleted);
            control.Stage!.CurrentSwipeArchived.ShouldBeFalse();
            Part<ArcRing>(control, GestureOnboarding.ProgressRingPart).Value.ShouldBe(0, 0.001);
            Part<Border>(control, GestureOnboarding.DonePillPart).IsVisible.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Custom_Steps_Skip_Hidden_And_Disabled_Items()
    {
        var steps = new List<GestureOnboardingStep>
        {
            new("s1", GestureKind.DoubleTap, "Like", "Double tap to like", "Double tap", "Liked"),
            new("s2", GestureKind.Swipe, "Hidden", "Hidden step", "Swipe", "Archived") { IsVisible = false },
            new("s3", GestureKind.PressAndHold, "Disabled", "Disabled step", "Hold", "Peeked") { IsEnabled = false },
            new("s4", GestureKind.PullToRefresh, "Refresh", "Pull down", "Pull", "Refreshed")
        };

        var (window, control) = ShowOnboarding(setup: c => c.Steps = steps);
        try
        {
            var listStrip = Part<GestureOnboardingStepStrip>(control, GestureOnboarding.StepListPart);
            listStrip.Children.Count.ShouldBe(3);

            // Disabled step cannot be selected via GoTo or Next.
            control.GoTo(2);
            control.CurrentIndex.ShouldBe(0);

            control.Next();
            control.CurrentIndex.ShouldBe(3);

            control.Previous();
            control.CurrentIndex.ShouldBe(0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Responsive_Layout_Switches_To_Compact_Below_600px_And_Respects_ShowProgress()
    {
        var (wideWindow, wide) = ShowOnboarding(width: 780);
        try
        {
            wide.Classes.Contains(GestureOnboarding.CompactPseudoClass).ShouldBeFalse();
            Part<Control>(wide, GestureOnboarding.StepListPart).IsVisible.ShouldBeTrue();
            Part<Control>(wide, GestureOnboarding.StepDotsPart).IsVisible.ShouldBeFalse();

            var stageSize = wide.Stage!.Bounds.Size;
            (stageSize.Width / stageSize.Height).ShouldBe(10.0 / 9.0, 0.05);
        }
        finally
        {
            wideWindow.Close();
        }

        var (compactWindow, compact) = ShowOnboarding(width: 440);
        try
        {
            compact.Classes.Contains(GestureOnboarding.CompactPseudoClass).ShouldBeTrue();
            Part<Control>(compact, GestureOnboarding.StepListPart).IsVisible.ShouldBeFalse();
            Part<Control>(compact, GestureOnboarding.StepDotsPart).IsVisible.ShouldBeTrue();

            compact.ShowProgress = false;
            Dispatcher.UIThread.RunJobs();
            compact.Classes.Contains(GestureOnboarding.NoProgressPseudoClass).ShouldBeTrue();
            Part<Control>(compact, GestureOnboarding.StepListPart).IsVisible.ShouldBeFalse();
            Part<Control>(compact, GestureOnboarding.StepDotsPart).IsVisible.ShouldBeFalse();
            Part<ArcRing>(compact, GestureOnboarding.ProgressRingPart).IsVisible.ShouldBeFalse();
        }
        finally
        {
            compactWindow.Close();
        }
    }

    [AvaloniaFact]
    public void Coach_Pauses_On_Interaction_And_Resumes_After_CoachDelay()
    {
        var (window, control) = ShowOnboarding(level: ArcMotionLevel.Full, setup: c =>
        {
            c.CoachDelay = TimeSpan.FromMilliseconds(500);
        });
        try
        {
            // Step forward so coach fades in and animates mid-swipe.
            for (var i = 0; i < 45; i++)
            {
                control.StepSimulation(Frame);
            }
            control.Stage!.CoachVisibility.ShouldBeGreaterThan(0.5);
            control.Stage.IsCoachSuppressed.ShouldBeFalse();

            // Pointer press immediately suppresses the coach and fades it out.
            var pt = StageAt(control, 260, 136);
            window.MouseMove(pt);
            window.MouseDown(pt, MouseButton.Left);
            window.MouseUp(pt, MouseButton.Left);
            control.Stage.IsCoachSuppressed.ShouldBeTrue();

            for (var i = 0; i < 15; i++)
            {
                control.StepSimulation(Frame);
            }
            control.Stage.CoachVisibility.ShouldBeLessThan(0.2);

            // After CoachDelay (0.5s) of inactivity, coach resumes smoothly.
            for (var i = 0; i < 45; i++)
            {
                control.StepSimulation(Frame);
            }
            control.Stage.IsCoachSuppressed.ShouldBeFalse();
            control.Stage.CoachVisibility.ShouldBeGreaterThan(0.5);
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void Coach_Timelines_Have_Canonical_Key_Poses_And_Seamless_Rest_Endpoints()
    {
        var swipeKey = GestureOnboardingStageSurface.SampleCoach(GestureKind.Swipe, GestureOnboardingStageSurface.KeyPoseTime(GestureKind.Swipe));
        swipeKey.Opacity.ShouldBeGreaterThan(0.9);
        swipeKey.SwipeOffset.ShouldBeLessThan(-60);
        swipeKey.TrailProgress.ShouldBeGreaterThan(0.5);

        var holdKey = GestureOnboardingStageSurface.SampleCoach(GestureKind.PressAndHold, GestureOnboardingStageSurface.KeyPoseTime(GestureKind.PressAndHold));
        holdKey.Opacity.ShouldBeGreaterThan(0.9);
        holdKey.HoldProgress.ShouldBeGreaterThan(0.5);

        var tapKey = GestureOnboardingStageSurface.SampleCoach(GestureKind.DoubleTap, GestureOnboardingStageSurface.KeyPoseTime(GestureKind.DoubleTap));
        tapKey.Opacity.ShouldBeGreaterThan(0.9);
        tapKey.Ripple1.ShouldBeGreaterThan(0.1);
        tapKey.Ripple2.ShouldBeGreaterThan(0.05);

        var pullKey = GestureOnboardingStageSurface.SampleCoach(GestureKind.PullToRefresh, GestureOnboardingStageSurface.KeyPoseTime(GestureKind.PullToRefresh));
        pullKey.Opacity.ShouldBeGreaterThan(0.9);
        pullKey.PullRaw.ShouldBeGreaterThan(60);

        // Every gesture loop starts and ends at rest so looping is seamless.
        foreach (var kind in Enum.GetValues<GestureKind>())
        {
            var start = GestureOnboardingStageSurface.SampleCoach(kind, 0);
            var end = GestureOnboardingStageSurface.SampleCoach(kind, GestureOnboardingStageSurface.LoopDuration(kind) - 0.01);
            start.Opacity.ShouldBe(0, 0.001);
            end.Opacity.ShouldBe(0, 0.001);
        }
    }

    [AvaloniaFact]
    public void Accessibility_Exposes_Names_HelpText_LiveRegion_And_AutomationInvoke()
    {
        var (window, control) = ShowOnboarding(setup: c =>
        {
            c.Label = "First-run gestures";
            c.AccentBrush = Brushes.MediumPurple;
        });
        try
        {
            AutomationProperties.GetName(control).ShouldBe("First-run gestures");
            ControlAutomationPeer.CreatePeerForElement(control).GetAutomationControlType().ShouldBe(AutomationControlType.Group);

            var status = Part<TextBlock>(control, GestureOnboarding.StatusPart);
            AutomationProperties.GetLiveSetting(status).ShouldBe(AutomationLiveSetting.Polite);

            var stage = control.Stage!;
            AutomationProperties.GetName(stage)!.ShouldContain("Elena Lin");
            AutomationProperties.GetHelpText(stage)!.ShouldContain("Left Arrow");

            // Invoking the stage automation peer completes the current step.
            var stagePeer = ControlAutomationPeer.CreatePeerForElement(stage);
            stagePeer.GetAutomationControlType().ShouldBe(AutomationControlType.Button);
            ((IInvokeProvider)stagePeer).Invoke();
            Dispatcher.UIThread.RunJobs();

            control.EffectiveSteps[0].IsCompleted.ShouldBeTrue();

            var firstTab = Part<GestureOnboardingStepStrip>(control, GestureOnboarding.StepListPart).Children[0];
            AutomationProperties.GetName(firstTab)!.ShouldContain("done");
        }
        finally
        {
            window.Close();
        }
    }
}
