using Avalonia;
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
using Xunit;

namespace TKCode.Arc.Tests.Special.Loaders;

/// <summary>PadlockToggle: defaults, responsive layout, pointer/drag/keyboard interaction, events, themes, accessibility and spring physics.</summary>
public class PadlockToggleTests
{
    private sealed class Fixture
    {
        public PadlockToggle Padlock = null!;
        public Window Window = null!;
        public readonly List<PadlockToggleChangedEventArgs> LockedChanges = new();
        public readonly List<PadlockToggleChangedEventArgs> ValueChanges = new();
        public readonly List<PadlockToggleSnapEventArgs> Snaps = new();
        public readonly List<string> Order = new();

        public static Fixture Create(double? width = null, ArcMotionLevel level = ArcMotionLevel.Off, Action<PadlockToggle>? setup = null)
        {
            var f = new Fixture();
            f.Padlock = new PadlockToggle
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top
            };
            if (width is { } w)
            {
                f.Padlock.Width = w;
            }
            setup?.Invoke(f.Padlock);
            f.Padlock.LockedChanged += (_, e) =>
            {
                f.LockedChanges.Add(e);
                f.Order.Add("locked:" + e.NewValue);
            };
            f.Padlock.ValueChanged += (_, e) =>
            {
                f.ValueChanges.Add(e);
                f.Order.Add("value:" + e.NewValue);
            };
            f.Padlock.Snapped += (_, e) =>
            {
                f.Snaps.Add(e);
                f.Order.Add("snap:" + e.IsLocked);
            };
            f.Window = TestHelpers.Show(f.Padlock, level);
            f.Window.Width = Math.Max(420, (width ?? 320) + 40);
            f.Window.Height = 460;
            f.Pump();
            f.Padlock.IsManualClock = true;
            return f;
        }

        public void Pump()
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }

        public Point Centre() =>
            Padlock.TranslatePoint(new Point(Padlock.Bounds.Width / 2, Padlock.Bounds.Height * 0.4), Window)!.Value;

        public void Click()
        {
            var p = Centre();
            Window.MouseMove(p, RawInputModifiers.None);
            Window.MouseDown(p, MouseButton.Left);
            Window.MouseUp(p, MouseButton.Left);
            Pump();
        }

        public void DragVertical(double dy, int steps = 8, bool advanceMotion = false)
        {
            var start = Centre();
            Window.MouseMove(start, RawInputModifiers.None);
            Window.MouseDown(start, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            for (var i = 1; i <= steps; i++)
            {
                var p = new Point(start.X, start.Y + (dy * i / steps));
                Window.MouseMove(p, RawInputModifiers.LeftMouseButton);
                if (advanceMotion)
                {
                    Padlock.AdvanceFrames(16);
                }
            }
            var end = new Point(start.X, start.Y + dy);
            Window.MouseUp(end, MouseButton.Left);
            Pump();
        }

        public void Key(PhysicalKey key)
        {
            Window.KeyPressQwerty(key, RawInputModifiers.None);
            Window.KeyReleaseQwerty(key, RawInputModifiers.None);
            Pump();
        }
    }

    [AvaloniaFact]
    public void Starts_Unlocked_With_Expected_Defaults()
    {
        var f = Fixture.Create();
        var p = f.Padlock;
        p.IsLocked.ShouldBeFalse();
        p.IsReadOnly.ShouldBeFalse();
        p.LockedLabel.ShouldBe("Private");
        p.UnlockedLabel.ShouldBe("Public");
        p.LockedDescription.ShouldBe("Only you and invited members can open it");
        p.UnlockedDescription.ShouldBe("Anyone with the link can view");
        p.ShowLabel.ShouldBeTrue();
        p.Size.ShouldBe(132);
        p.Focusable.ShouldBeTrue();
        p.Classes.Contains(":unlocked").ShouldBeTrue();
        p.Classes.Contains(":locked").ShouldBeFalse();
        p.ShackleTravel.ShouldBe(1.0);
        p.SwivelAngle.ShouldBe(PadlockToggle.OpenSwivelAngle);
        p.GlowLevel.ShouldBe(0);
    }

    [Fact]
    public void Size_Is_Coerced_Between_48_And_360()
    {
        var p = new PadlockToggle { Size = 12 };
        p.Size.ShouldBe(48);
        p.Size = 900;
        p.Size.ShouldBe(360);
        p.Size = double.NaN;
        p.Size.ShouldBe(132);
    }

    [AvaloniaFact]
    public void Shrinks_To_56_Percent_Of_Narrow_Containers_And_Keeps_Caption_Footprint_Stable()
    {
        var wide = Fixture.Create(width: 360);
        wide.Padlock.LockWidth.ShouldBe(132, 0.1);
        var beforeBounds = wide.Padlock.Bounds.Size;
        wide.Padlock.Lock();
        wide.Pump();
        wide.Padlock.Bounds.Size.Width.ShouldBe(beforeBounds.Width, 0.01);
        wide.Padlock.Bounds.Size.Height.ShouldBe(beforeBounds.Height, 0.01);

        var narrow = Fixture.Create(width: 180);
        narrow.Padlock.LockWidth.ShouldBe(180 * 0.56, 0.1);
    }

    [AvaloniaFact]
    public void ShowLabel_False_Hides_Caption_And_Shortens_Control()
    {
        var withLabel = Fixture.Create(setup: p => p.ShowLabel = true);
        var withoutLabel = Fixture.Create(setup: p => p.ShowLabel = false);
        withoutLabel.Padlock.Bounds.Height.ShouldBeLessThan(withLabel.Padlock.Bounds.Height);
    }

    [AvaloniaFact]
    public void Toggle_Lock_And_Unlock_Methods_Update_State_PseudoClasses_And_Events()
    {
        var f = Fixture.Create();
        f.Padlock.Lock();
        f.Padlock.IsLocked.ShouldBeTrue();
        f.Padlock.Classes.Contains(":locked").ShouldBeTrue();
        f.Padlock.Classes.Contains(":unlocked").ShouldBeFalse();
        f.LockedChanges.Count.ShouldBe(1);
        f.LockedChanges[0].OldValue.ShouldBeFalse();
        f.LockedChanges[0].NewValue.ShouldBeTrue();
        f.LockedChanges[0].IsLocked.ShouldBeTrue();
        f.ValueChanges.Count.ShouldBe(1);
        f.Snaps.Count.ShouldBe(1);
        f.Snaps[0].IsLocked.ShouldBeTrue();
        f.Order.ShouldBe(["locked:True", "value:True", "snap:True"]);
        f.Padlock.Announcer.Announcement.ShouldBe("Private. Only you and invited members can open it");

        // Locking again is a no-op.
        f.Padlock.Lock();
        f.LockedChanges.Count.ShouldBe(1);
        f.Snaps.Count.ShouldBe(1);

        f.Padlock.Unlock();
        f.Padlock.IsLocked.ShouldBeFalse();
        f.LockedChanges.Count.ShouldBe(2);
        f.Snaps.Count.ShouldBe(2);
        f.Snaps[1].IsLocked.ShouldBeFalse();

        f.Padlock.Toggle();
        f.Padlock.IsLocked.ShouldBeTrue();
        f.Padlock.Toggle();
        f.Padlock.IsLocked.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void Clicking_Toggles_And_Pointer_Focus_Shows_No_Focus_Ring()
    {
        var f = Fixture.Create();
        f.Click();
        f.Padlock.IsLocked.ShouldBeTrue();
        f.Padlock.IsFocused.ShouldBeTrue();
        TestHelpers.IsFocusRingVisible(f.Padlock).ShouldBeFalse();

        f.Click();
        f.Padlock.IsLocked.ShouldBeFalse();
        TestHelpers.IsFocusRingVisible(f.Padlock).ShouldBeFalse();
    }

    [AvaloniaFact]
    public void Keyboard_Focus_Shows_Focus_Ring_And_Keys_Operate_Padlock()
    {
        var f = Fixture.Create();
        f.Padlock.Focus(NavigationMethod.Tab);
        f.Pump();
        f.Padlock.IsFocused.ShouldBeTrue();
        TestHelpers.IsFocusRingVisible(f.Padlock).ShouldBeTrue();

        // Enter toggles immediately on key down.
        f.Key(PhysicalKey.Enter);
        f.Padlock.IsLocked.ShouldBeTrue();

        // Space presses while held and toggles on key release.
        f.Window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        f.Pump();
        f.Padlock.Classes.Contains(":pressed").ShouldBeTrue();
        f.Padlock.IsLocked.ShouldBeTrue();

        f.Window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
        f.Pump();
        f.Padlock.Classes.Contains(":pressed").ShouldBeFalse();
        f.Padlock.IsLocked.ShouldBeFalse();

        // ArrowDown locks, ArrowUp unlocks.
        f.Key(PhysicalKey.ArrowDown);
        f.Padlock.IsLocked.ShouldBeTrue();
        f.Key(PhysicalKey.ArrowDown);
        f.Padlock.IsLocked.ShouldBeTrue();
        f.Key(PhysicalKey.ArrowUp);
        f.Padlock.IsLocked.ShouldBeFalse();
        f.Key(PhysicalKey.ArrowUp);
        f.Padlock.IsLocked.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void Dragging_Shackle_Down_Locks_And_Pulling_Up_Unlocks()
    {
        var f = Fixture.Create();

        // Short push below threshold springs back without locking.
        f.DragVertical(10);
        f.Padlock.IsLocked.ShouldBeFalse();

        // Push down past threshold locks.
        f.DragVertical(44);
        f.Padlock.IsLocked.ShouldBeTrue();

        // Short pull below threshold stays locked.
        f.DragVertical(-8);
        f.Padlock.IsLocked.ShouldBeTrue();

        // Pull up past threshold pops free and unlocks.
        f.DragVertical(-44);
        f.Padlock.IsLocked.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void Disabled_And_ReadOnly_Prevent_Toggling()
    {
        var disabled = Fixture.Create(setup: p => p.IsEnabled = false);
        disabled.Click();
        disabled.Padlock.Toggle();
        disabled.Padlock.Lock();
        disabled.Padlock.IsLocked.ShouldBeFalse();
        disabled.LockedChanges.ShouldBeEmpty();

        var ro = Fixture.Create(level: ArcMotionLevel.Full, setup: p => p.IsReadOnly = true);
        ro.Padlock.Classes.Contains(":readonly").ShouldBeTrue();
        ro.Padlock.Focusable.ShouldBeTrue();
        ro.Click();
        ro.Padlock.IsLocked.ShouldBeFalse();
        ro.Padlock.IsRattling.ShouldBeTrue();
        ro.Padlock.Focus(NavigationMethod.Tab);
        ro.Key(PhysicalKey.Enter);
        ro.Key(PhysicalKey.ArrowDown);
        ro.Padlock.Toggle();
        ro.Padlock.IsLocked.ShouldBeFalse();
        ro.LockedChanges.ShouldBeEmpty();
    }

    [AvaloniaFact]
    public void Controlled_Rejection_Springs_Back_Without_Spurious_Snap()
    {
        var f = Fixture.Create();
        f.Padlock.LockedChanged += (_, e) =>
        {
            if (e.NewValue)
            {
                f.Padlock.IsLocked = false;
            }
        };

        f.Click();
        f.Padlock.IsLocked.ShouldBeFalse();
        f.Snaps.ShouldNotContain(s => s.IsLocked);
        f.Padlock.Announcer.Announcement.ShouldBeNull();
    }

    [AvaloniaFact]
    public async Task Neutral_Theme_Accent_Falls_Back_To_Clear_Blue_And_AccentBrush_Overrides()
    {
        try
        {
            var f = Fixture.Create();
            var neutralFallback = f.Padlock.ResolvedKeyholeAccent;
            var (_, chroma, hue) = Oklch.FromColor(neutralFallback);
            chroma.ShouldBeGreaterThan(0.12);
            hue.ShouldBeInRange(235, 275);

            f.Padlock.AccentBrush = Brushes.MediumSeaGreen;
            f.Pump();
            f.Padlock.ResolvedKeyholeAccent.ShouldBe(Colors.MediumSeaGreen);

            // Switching to Dark theme updates metallic look and renders cleanly.
            f.Padlock.AccentBrush = null;
            await TestHelpers.ApplyAsync(TestHelpers.Dark);
            f.Pump();
            var (_, darkChroma, darkHue) = Oklch.FromColor(f.Padlock.ResolvedKeyholeAccent);
            darkChroma.ShouldBeGreaterThan(0.12);
            darkHue.ShouldBeInRange(235, 275);
        }
        finally
        {
            await TestHelpers.ApplyAsync(null);
        }
    }

    [AvaloniaFact]
    public void Automation_Peer_Exposes_Named_Switch_With_Toggle_Pattern_And_Current_Description()
    {
        var f = Fixture.Create();
        var peer = ControlAutomationPeer.CreatePeerForElement(f.Padlock);
        peer.GetAutomationControlType().ShouldBe(AutomationControlType.Button);
        peer.GetLocalizedControlType().ShouldBe("switch");
        peer.GetName().ShouldBe("Private");
        peer.GetHelpText().ShouldBe(f.Padlock.UnlockedDescription);

        var toggle = peer.GetProvider<IToggleProvider>();
        toggle.ShouldNotBeNull();
        toggle!.ToggleState.ShouldBe(ToggleState.Off);

        toggle.Toggle();
        f.Padlock.IsLocked.ShouldBeTrue();
        toggle.ToggleState.ShouldBe(ToggleState.On);
        peer.GetHelpText().ShouldBe(f.Padlock.LockedDescription);

        f.Padlock.Label = "End to end encryption";
        peer.GetName().ShouldBe("End to end encryption");
    }

    [AvaloniaFact]
    public void Full_Motion_Lock_Choreography_Swivels_Then_Slams_Bounces_And_Ignites_Keyhole()
    {
        var f = Fixture.Create(level: ArcMotionLevel.Full);
        f.Padlock.Lock();

        // Phase 1: shackle hovers while swiveling back into alignment; keyhole stays dark until impact.
        f.Padlock.AdvanceFrames(48);
        f.Padlock.SwivelAngle.ShouldBeGreaterThan(PadlockToggle.AlignmentAngle);
        f.Padlock.ShackleTravel.ShouldBeGreaterThan(0.5);
        f.Padlock.GlowLevel.ShouldBeLessThan(0.05);
        f.Snaps.ShouldBeEmpty();

        // Phase 2 & 3: swings into alignment, slams into body floor, fires Snapped(true), bounces, ignites keyhole past full.
        double peakGlow = 0;
        double peakBounce = 0;
        double peakSquash = 0;
        double peakRing = 0;
        double peakGlint = 0;
        for (var i = 0; i < 35; i++)
        {
            f.Padlock.AdvanceFrames(16);
            peakGlow = Math.Max(peakGlow, f.Padlock.GlowLevel);
            peakBounce = Math.Max(peakBounce, f.Padlock.BodyBounceOffset);
            peakSquash = Math.Max(peakSquash, f.Padlock.BodySquash);
            peakRing = Math.Max(peakRing, f.Padlock.RingProgress);
            peakGlint = Math.Max(peakGlint, f.Padlock.GlintProgress);
        }

        f.Snaps.Count.ShouldBe(1);
        f.Snaps[0].IsLocked.ShouldBeTrue();
        peakGlow.ShouldBeGreaterThan(1.05);
        peakBounce.ShouldBeGreaterThan(0.01);
        peakSquash.ShouldBeGreaterThan(0.03);
        peakRing.ShouldBeGreaterThan(0.1);
        peakGlint.ShouldBeGreaterThan(0.1);

        // Settles cleanly at rest.
        f.Padlock.AdvanceFrames(1000);
        f.Padlock.ShackleTravel.ShouldBe(0, 0.01);
        f.Padlock.SwivelAngle.ShouldBe(0, 0.2);
        f.Padlock.GlowLevel.ShouldBe(1.0, 0.05);
        f.Padlock.LabelRollProgress.ShouldBe(1.0, 0.001);
    }

    [AvaloniaFact]
    public void Full_Motion_Unlock_Pops_Against_Collar_Then_Swivels_Open()
    {
        var f = Fixture.Create(level: ArcMotionLevel.Full, setup: p => p.IsLocked = true);
        f.Padlock.ShackleTravel.ShouldBe(0);
        f.Padlock.SwivelAngle.ShouldBe(0);
        f.Padlock.GlowLevel.ShouldBe(1.0);

        f.Padlock.Unlock();

        // Early pop: shackle shoots up while still aligned in the socket.
        f.Padlock.AdvanceFrames(32);
        f.Padlock.ShackleTravel.ShouldBeGreaterThan(0.15);
        f.Padlock.SwivelAngle.ShouldBeLessThan(15);

        // Hits collar (fires Snapped(false)), then swivels open.
        f.Padlock.AdvanceFrames(220);
        f.Snaps.Count.ShouldBe(1);
        f.Snaps[0].IsLocked.ShouldBeFalse();
        f.Padlock.SwivelAngle.ShouldBeGreaterThan(25);

        // Settles cleanly at the open resting pose.
        f.Padlock.AdvanceFrames(1100);
        f.Padlock.ShackleTravel.ShouldBe(1.0, 0.01);
        f.Padlock.SwivelAngle.ShouldBe(PadlockToggle.OpenSwivelAngle, 0.5);
        f.Padlock.GlowLevel.ShouldBe(0, 0.02);
        f.Padlock.LabelRollProgress.ShouldBe(1.0, 0.001);
    }

    [AvaloniaFact]
    public void Reduced_Motion_And_Motion_Off_Jump_Cleanly_Without_Running_Loop()
    {
        foreach (var level in new[] { ArcMotionLevel.Reduced, ArcMotionLevel.Off })
        {
            var f = Fixture.Create(level: level);
            f.Padlock.IsLoopRunning.ShouldBeFalse();

            f.Padlock.Lock();
            f.Padlock.IsLoopRunning.ShouldBeFalse();
            f.Padlock.ShackleTravel.ShouldBe(0);
            f.Padlock.SwivelAngle.ShouldBe(0);
            f.Padlock.GlowLevel.ShouldBe(1.0);
            f.Padlock.BodyBounceOffset.ShouldBe(0);
            f.Padlock.LabelRollProgress.ShouldBe(1.0);
            f.Snaps.Count.ShouldBe(1);
            f.Snaps[0].IsLocked.ShouldBeTrue();

            f.Padlock.Unlock();
            f.Padlock.IsLoopRunning.ShouldBeFalse();
            f.Padlock.ShackleTravel.ShouldBe(1.0);
            f.Padlock.SwivelAngle.ShouldBe(PadlockToggle.OpenSwivelAngle);
            f.Padlock.GlowLevel.ShouldBe(0);
            f.Padlock.LabelRollProgress.ShouldBe(1.0);
            f.Snaps.Count.ShouldBe(2);
            f.Snaps[1].IsLocked.ShouldBeFalse();
        }
    }
}
