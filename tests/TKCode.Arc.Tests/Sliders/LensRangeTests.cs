using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using TKCode.Arc.Motion;

namespace TKCode.Arc.Tests.Sliders;

public class LensRangeTests
{
    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(1000.0 / 60.0);

    private static (LensRange Range, Window Window) Show(LensRange range, ArcMotionLevel level = ArcMotionLevel.Off)
    {
        range.Width = 320; // track = 300px between the 10px insets (3px per unit on 0..100)
        var window = TestHelpers.Show(new StackPanel { Margin = new Thickness(20), Children = { range } }, level);
        return (range, window);
    }

    private static Point ScalePoint(LensRange range, Window window, double value)
    {
        var surface = range.Surface!;
        var origin = surface.TranslatePoint(default, window)!.Value;
        return new Point(origin.X + surface.ToPixel(range.ToPosition(value)), origin.Y + surface.ScaleBottomY - 12.0);
    }

    private static void Press(Window window, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, modifiers);
        window.KeyReleaseQwerty(key, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Drag(Window window, Point from, Point to)
    {
        window.MouseMove(from, RawInputModifiers.None);
        window.MouseDown(from, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Release(Window window, Point at)
    {
        window.MouseUp(at, MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    private static void RenderFrame()
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public void Defaults_To_Middle_Half_And_Adapts_To_Custom_Bounds()
    {
        var range = new LensRange();
        range.Label.ShouldBe("Range");
        range.Minimum.ShouldBe(0);
        range.Maximum.ShouldBe(100);
        range.Step.ShouldBe(1);
        range.MagnetRadius.ShouldBe(16);
        range.MinStepsBetweenThumbs.ShouldBe(0);
        range.RangeStart.ShouldBe(25);
        range.RangeEnd.ShouldBe(75);

        var salary = new LensRange { Minimum = 40_000, Maximum = 160_000, Step = 1000 };
        salary.RangeStart.ShouldBe(70_000);
        salary.RangeEnd.ShouldBe(130_000);
    }

    [AvaloniaFact]
    public void BeginInit_Allows_Attributes_In_Any_Order()
    {
        var range = new LensRange();
        Should.NotThrow(() =>
        {
            range.BeginInit();
            range.RangeStart = 74_000;
            range.RangeEnd = 96_000;
            range.Minimum = 40_000;
            range.Maximum = 160_000;
            range.Step = 1000;
            range.EndInit();
        });
        var (_, window) = Show(range);
        try
        {
            range.RangeStart.ShouldBe(74_000);
            range.RangeEnd.ShouldBe(96_000);
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void SetRange_And_Clamping_Enforce_Bounds_And_Gap_And_Raise_ValueChanged()
    {
        var changes = new List<(double OldStart, double OldEnd, double NewStart, double NewEnd)>();
        var range = new LensRange { Minimum = 0, Maximum = 100, Step = 5, MinStepsBetweenThumbs = 2 };
        range.ValueChanged += (_, e) => changes.Add((e.OldStart, e.OldEnd, e.NewStart, e.NewEnd));

        range.SetRange(20, 80);
        range.RangeStart.ShouldBe(20);
        range.RangeEnd.ShouldBe(80);
        changes.Count.ShouldBe(1);
        changes[0].ShouldBe((25, 75, 20, 80));

        // Out-of-order and out-of-bounds inputs normalize cleanly.
        range.SetRange(150, -10);
        range.RangeStart.ShouldBe(0);
        range.RangeEnd.ShouldBe(100);

        // Gap of 2 * 5 = 10 is preserved when values are closer than the gap.
        range.SetRange(48, 50);
        (range.RangeEnd - range.RangeStart).ShouldBeGreaterThanOrEqualTo(10);
    }

    [Fact]
    public void Fisheye_Dock_Math_Never_Reorders_Ticks_And_Peaks_Under_Thumbs()
    {
        const double left = 10.0;
        const double width = 300.0;
        const int count = 44;

        // Even with both thumbs stacked at full drag magnification, ticks remain strictly ordered.
        var prevX = double.NegativeInfinity;
        var peakSwell = 0.0;
        var farSwell = 1.0;
        for (var i = 0; i < count; i++)
        {
            LensRange.EvaluateTickLayout(left, width, count, left + 150.0, left + 150.0, 1.0, 1.0, i,
                out var tickX, out var swell, out _);
            tickX.ShouldBeGreaterThan(prevX);
            prevX = tickX;
            peakSwell = Math.Max(peakSwell, swell);
            if (i == 0)
            {
                farSwell = swell;
            }
        }
        peakSwell.ShouldBeGreaterThan(0.95);
        farSwell.ShouldBeLessThan(0.01);

        // Ticks near a thumb spread wider apart than the resting pitch.
        var restPitch = width / (count - 1);
        LensRange.EvaluateTickLayout(left, width, count, left + 150.0, left + 260.0, 1.0, 0.28, 21, out var xA, out _, out _);
        LensRange.EvaluateTickLayout(left, width, count, left + 150.0, left + 260.0, 1.0, 0.28, 22, out var xB, out _, out _);
        (xB - xA).ShouldBeGreaterThan(restPitch);
    }

    [AvaloniaFact]
    public void Keyboard_Arrows_LargeStep_Home_End_And_Limits_Work_For_Both_Thumbs()
    {
        var committed = new List<(double Start, double End)>();
        var range = new LensRange
        {
            Label = "Budget",
            Minimum = 0,
            Maximum = 100,
            Step = 2,
            MinStepsBetweenThumbs = 3,
            RangeStart = 20,
            RangeEnd = 60
        };
        range.ValueCommitted += (_, e) => committed.Add((e.RangeStart, e.RangeEnd));
        var (_, window) = Show(range);
        try
        {
            var thumbs = range.Surface!.Thumbs;
            thumbs[0].Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            // Focused thumb opens its lens.
            range.LensStrengthOf(0).ShouldBe(LensRange.LensStrengthHover, 0.001);
            range.LensStrengthOf(1).ShouldBe(LensRange.LensStrengthRest, 0.001);

            Press(window, PhysicalKey.ArrowRight);
            range.RangeStart.ShouldBe(22);
            Press(window, PhysicalKey.ArrowDown);
            range.RangeStart.ShouldBe(20);
            // Default large step = tenth of span = 10.
            Press(window, PhysicalKey.PageUp);
            range.RangeStart.ShouldBe(30);
            Press(window, PhysicalKey.ArrowRight, RawInputModifiers.Shift);
            range.RangeStart.ShouldBe(40);
            Press(window, PhysicalKey.PageDown);
            range.RangeStart.ShouldBe(30);
            Press(window, PhysicalKey.End);
            // Stops at RangeEnd - MinStepsBetweenThumbs * Step = 60 - 6 = 54.
            range.RangeStart.ShouldBe(54);
            var commitsBeforeLimit = committed.Count;
            Press(window, PhysicalKey.ArrowRight);
            range.RangeStart.ShouldBe(54);
            committed.Count.ShouldBe(commitsBeforeLimit);

            Press(window, PhysicalKey.Home);
            range.RangeStart.ShouldBe(0);

            thumbs[1].Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            range.LargeStep = 20;
            Press(window, PhysicalKey.PageUp);
            range.RangeEnd.ShouldBe(80);
            Press(window, PhysicalKey.End);
            range.RangeEnd.ShouldBe(100);
            Press(window, PhysicalKey.Home);
            range.RangeEnd.ShouldBe(6);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Pointer_Scale_Press_Moves_Nearest_Thumb_And_Grab_Preserves_Offset()
    {
        var committed = new List<(double Start, double End)>();
        var range = new LensRange { Label = "Budget", Minimum = 0, Maximum = 100, RangeStart = 20, RangeEnd = 80 };
        range.ValueCommitted += (_, e) => committed.Add((e.RangeStart, e.RangeEnd));
        var (_, window) = Show(range);
        try
        {
            // Press on scale near upper thumb: moves upper thumb immediately.
            var pressPt = ScalePoint(range, window, 70);
            window.MouseMove(pressPt, RawInputModifiers.None);
            window.MouseDown(pressPt, MouseButton.Left, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            range.RangeEnd.ShouldBe(70);
            range.RangeStart.ShouldBe(20);
            range.Classes.Contains(LensRange.DraggingPseudoClass).ShouldBeTrue();
            range.LensStrengthOf(1).ShouldBe(LensRange.LensStrengthDrag, 0.001);
            Release(window, pressPt);
            range.Classes.Contains(LensRange.DraggingPseudoClass).ShouldBeFalse();
            committed.Count.ShouldBe(1);
            committed[0].ShouldBe((20, 70));

            // Grab lower thumb 6px right of its center (within 44px hit area): moving 30px right shifts value by +10.
            var grabStart = ScalePoint(range, window, 20) + new Point(6, 0);
            Drag(window, grabStart, grabStart + new Point(30, 0));
            range.RangeStart.ShouldBe(30);
            Release(window, grabStart + new Point(30, 0));
            range.RangeStart.ShouldBe(30);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Thumbs_Never_Cross_And_Stacked_Thumbs_Wait_For_First_Move()
    {
        var range = new LensRange
        {
            Label = "Range",
            Minimum = 0,
            Maximum = 100,
            MinStepsBetweenThumbs = 5,
            RangeStart = 30,
            RangeEnd = 50
        };
        var (_, window) = Show(range);
        try
        {
            var from = ScalePoint(range, window, 30);
            var to = ScalePoint(range, window, 90);
            Drag(window, from, to);
            range.RangeStart.ShouldBe(45);
            range.RangeEnd.ShouldBe(50);
            Release(window, to);

            // Stack both thumbs at 50 with gap = 0 and drag left: must move lower thumb.
            range.MinStepsBetweenThumbs = 0;
            range.SetRange(50, 50);
            Dispatcher.UIThread.RunJobs();
            var stacked = ScalePoint(range, window, 50);
            window.MouseMove(stacked, RawInputModifiers.None);
            window.MouseDown(stacked, MouseButton.Left, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            range.Classes.Contains(LensRange.DraggingPseudoClass).ShouldBeFalse();

            var left = stacked - new Point(30, 0);
            window.MouseMove(left, RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
            range.RangeStart.ShouldBeLessThan(50);
            range.RangeEnd.ShouldBe(50);
            Release(window, left);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Magnetic_Presets_Snap_Exactly_Even_Off_Step_And_Respect_MagnetRadius_And_Other_Thumb()
    {
        // Step = 10, but preset sits at 53.5 (between steps!).
        var presets = new AvaloniaList<LensRangePreset>
        {
            new(25, "Entry"),
            new(53.5, "Median"),
            new(80, "Top")
        };
        var range = new LensRange
        {
            Label = "Salary",
            Minimum = 0,
            Maximum = 100,
            Step = 10,
            MagnetRadius = 16,
            RangeStart = 10,
            RangeEnd = 90,
            Presets = presets
        };
        var (_, window) = Show(range);
        try
        {
            range.Classes.Contains(LensRange.PresetsPseudoClass).ShouldBeTrue();
            // 53.5 is at 160.5px; 55 is at 165px (4.5px away, well inside 16px MagnetRadius).
            var from = ScalePoint(range, window, 10);
            var insideMagnet = ScalePoint(range, window, 55);
            Drag(window, from, insideMagnet);
            range.RangeStart.ShouldBe(53.5);
            range.HeldPresetIndex(0).ShouldBe(1);

            // Dragging past MagnetRadius (53.5 + 8 = 61.5 -> 24px away > 16px) breaks free onto step grid (60).
            var outsideMagnet = ScalePoint(range, window, 62);
            window.MouseMove(outsideMagnet, RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
            range.HeldPresetIndex(0).ShouldBe(-1);
            range.RangeStart.ShouldBe(60);
            Release(window, outsideMagnet);

            // MagnetRadius = 0 turns detents off: dragging to 54 (1.5px from preset 53.5) snaps to step 50, not 53.5.
            range.MagnetRadius = 0;
            var dragFrom = ScalePoint(range, window, 60);
            var nearPreset = ScalePoint(range, window, 54);
            Drag(window, dragFrom, nearPreset);
            range.HeldPresetIndex(0).ShouldBe(-1);
            range.RangeStart.ShouldBe(50);
            Release(window, nearPreset);

            // Detent must never pull lower thumb past upper thumb.
            range.MagnetRadius = 16;
            range.SetRange(20, 50);
            Dispatcher.UIThread.RunJobs();
            Drag(window, ScalePoint(range, window, 20), ScalePoint(range, window, 53));
            range.RangeStart.ShouldBe(50);
            range.RangeEnd.ShouldBe(50);
            Release(window, ScalePoint(range, window, 53));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Clicking_Or_Activating_A_Preset_Button_Moves_Nearest_Thumb_Exactly()
    {
        var committed = new List<(double Start, double End)>();
        var presets = new AvaloniaList<LensRangePreset>
        {
            new(22.5, "Entry"),
            new(53.5, "Median"),
            new(82, "Top")
        };
        var range = new LensRange
        {
            Label = "Salary",
            Minimum = 0,
            Maximum = 100,
            Step = 10,
            RangeStart = 10,
            RangeEnd = 90,
            Presets = presets,
            ValueFormatter = v => $"€{v.ToString("0.#", CultureInfo.InvariantCulture)}k"
        };
        range.ValueCommitted += (_, e) => committed.Add((e.RangeStart, e.RangeEnd));
        var (_, window) = Show(range);
        try
        {
            var buttons = range.Surface!.PresetButtons;
            buttons.Count.ShouldBe(3);
            AutomationProperties.GetName(buttons[1]).ShouldBe("Median, €53.5k");

            // Click Entry button -> closer to RangeStart (10) than RangeEnd (90), takes 22.5 exactly!
            FocusRingInput.Click(window, buttons[0]);
            range.RangeStart.ShouldBe(22.5);
            range.RangeEnd.ShouldBe(90);
            committed.Count.ShouldBe(1);

            // Activate Top button via keyboard Enter -> closer to RangeEnd (90).
            buttons[2].Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            Press(window, PhysicalKey.Enter);
            range.RangeEnd.ShouldBe(82);
            committed.Count.ShouldBe(2);

            // Activate Median button via AutomationPeer IInvokeProvider.
            var invoke = ControlAutomationPeer.CreatePeerForElement(buttons[1]).GetProvider<IInvokeProvider>()!;
            invoke.Invoke();
            Dispatcher.UIThread.RunJobs();
            // 53.5 is closer to 82 (28.5) than 22.5 (31).
            range.RangeEnd.ShouldBe(53.5);
            committed.Count.ShouldBe(3);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Value_Bubbles_Fuse_When_Thumbs_Approach_And_Split_When_Separated()
    {
        var range = new LensRange
        {
            Label = "Salary",
            Minimum = 40_000,
            Maximum = 160_000,
            Step = 1000,
            RangeStart = 50_000,
            RangeEnd = 150_000,
            ValueFormatter = v => $"€{Math.Round(v / 1000)}k"
        };
        var (_, window) = Show(range);
        try
        {
            RenderFrame();
            range.IsFused.ShouldBeFalse();
            range.Classes.Contains(LensRange.FusedPseudoClass).ShouldBeFalse();
            range.FusionProgress.ShouldBe(0.0, 0.001);

            // Move thumbs close together so bubbles would touch: must fuse into one pill.
            range.SetRange(76_000, 82_000);
            Dispatcher.UIThread.RunJobs();
            RenderFrame();
            range.IsFused.ShouldBeTrue();
            range.Classes.Contains(LensRange.FusedPseudoClass).ShouldBeTrue();
            range.FusionProgress.ShouldBe(1.0, 0.001);
            range.FormatFusedRange().ShouldBe("€76k – €82k");

            // Separate thumbs again: must split back into two bubbles.
            range.SetRange(50_000, 140_000);
            Dispatcher.UIThread.RunJobs();
            RenderFrame();
            range.IsFused.ShouldBeFalse();
            range.Classes.Contains(LensRange.FusedPseudoClass).ShouldBeFalse();
            range.FusionProgress.ShouldBe(0.0, 0.001);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Full_Motion_Springs_Lens_Bubble_Trail_And_Fusion_Then_Stops_At_Rest()
    {
        var clock = new ManualFrameClock();
        using var install = clock.Install();
        var range = new LensRange
        {
            Label = "Salary",
            Minimum = 0,
            Maximum = 100,
            RangeStart = 20,
            RangeEnd = 80
        };
        var (_, window) = Show(range, ArcMotionLevel.Full);
        try
        {
            clock.Advance(TimeSpan.FromMilliseconds(50), Frame);
            Dispatcher.UIThread.RunJobs();
            range.IsMotionRunning.ShouldBeFalse();

            // Focus thumb 0 -> lens opens smoothly on a spring.
            range.Surface!.Thumbs[0].Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            clock.Advance(TimeSpan.FromMilliseconds(60), Frame);
            Dispatcher.UIThread.RunJobs();
            range.LensStrengthOf(0).ShouldBeGreaterThan(LensRange.LensStrengthRest);
            range.LensStrengthOf(0).ShouldBeLessThan(LensRange.LensStrengthHover);

            // Move range close together -> thumb glides, bubble trails, and fusion animates then stops at rest.
            range.SetRange(48, 52);
            clock.Advance(TimeSpan.FromMilliseconds(80), Frame);
            Dispatcher.UIThread.RunJobs();
            range.ThumbVisualPosition(0).ShouldBeGreaterThan(200);
            range.ThumbVisualPosition(0).ShouldBeLessThan(480);

            clock.Advance(TimeSpan.FromSeconds(1.5), Frame);
            Dispatcher.UIThread.RunJobs();
            range.ThumbVisualPosition(0).ShouldBe(480, 0.5);
            range.BubbleVisualPosition(0).ShouldBe(480, 0.5);
            range.FusionProgress.ShouldBe(1.0, 0.01);
            range.LensStrengthOf(0).ShouldBe(LensRange.LensStrengthHover, 0.01);
            range.IsMotionRunning.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Reduced_Motion_Jumps_Immediately_And_Still_Takes_Exact_Presets()
    {
        var range = new LensRange
        {
            Label = "Salary",
            Minimum = 0,
            Maximum = 100,
            Step = 10,
            RangeStart = 20,
            RangeEnd = 80,
            Presets = [new LensRangePreset(53.5, "Median")]
        };
        var (_, window) = Show(range, ArcMotionLevel.Reduced);
        try
        {
            range.Surface!.Thumbs[0].Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            range.LensStrengthOf(0).ShouldBe(LensRange.LensStrengthHover, 0.001);
            range.IsMotionRunning.ShouldBeFalse();

            Drag(window, ScalePoint(range, window, 20), ScalePoint(range, window, 54));
            range.RangeStart.ShouldBe(53.5);
            range.ThumbVisualPosition(0).ShouldBe(535, 0.01);
            range.BubbleVisualPosition(0).ShouldBe(535, 0.01);
            range.IsMotionRunning.ShouldBeFalse();
            Release(window, ScalePoint(range, window, 54));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Automation_Reports_Group_Slider_Thumbs_And_Preset_Buttons()
    {
        var range = new LensRange
        {
            Label = "Salary range",
            Minimum = 40_000,
            Maximum = 160_000,
            Step = 1000,
            MinStepsBetweenThumbs = 2,
            RangeStart = 74_000,
            RangeEnd = 96_000,
            ValueFormatter = v => $"€{Math.Round(v / 1000)}k",
            Presets = [new LensRangePreset(82_000, "Median")]
        };
        var (_, window) = Show(range);
        try
        {
            var groupPeer = ControlAutomationPeer.CreatePeerForElement(range);
            groupPeer.GetAutomationControlType().ShouldBe(AutomationControlType.Group);
            groupPeer.GetName().ShouldBe("Salary range");

            var thumbs = range.Surface!.Thumbs;
            AutomationProperties.GetName(thumbs[0]).ShouldBe("Salary range, minimum");
            AutomationProperties.GetName(thumbs[1]).ShouldBe("Salary range, maximum");
            AutomationProperties.GetItemStatus(thumbs[0]).ShouldBe("€74k");
            AutomationProperties.GetItemStatus(thumbs[1]).ShouldBe("€96k");

            var minPeer = ControlAutomationPeer.CreatePeerForElement(thumbs[0]);
            minPeer.GetAutomationControlType().ShouldBe(AutomationControlType.Slider);
            var minProvider = minPeer.GetProvider<IRangeValueProvider>()!;
            minProvider.Minimum.ShouldBe(40_000);
            minProvider.Maximum.ShouldBe(94_000);
            minProvider.Value.ShouldBe(74_000);
            minProvider.SetValue(68_000);
            range.RangeStart.ShouldBe(68_000);

            range.MinThumbLabel = "Minimum salary";
            range.MaxThumbLabel = "Maximum salary";
            AutomationProperties.GetName(thumbs[0]).ShouldBe("Minimum salary");
            AutomationProperties.GetName(thumbs[1]).ShouldBe("Maximum salary");

            var presetPeer = ControlAutomationPeer.CreatePeerForElement(range.Surface.PresetButtons[0]);
            presetPeer.GetAutomationControlType().ShouldBe(AutomationControlType.Button);
            AutomationProperties.GetName(range.Surface.PresetButtons[0]).ShouldBe("Median, €82k");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Disabled_Ignores_Pointer_Keys_And_Presets()
    {
        var range = new LensRange
        {
            Label = "Budget",
            Minimum = 0,
            Maximum = 100,
            RangeStart = 20,
            RangeEnd = 80,
            Presets = [new LensRangePreset(50, "Mid")],
            IsEnabled = false
        };
        var (_, window) = Show(range);
        try
        {
            range.Surface!.Thumbs[0].IsTabStop.ShouldBeFalse();
            range.Surface.Thumbs[1].IsTabStop.ShouldBeFalse();
            range.Surface.PresetButtons[0].IsTabStop.ShouldBeFalse();

            var at = ScalePoint(range, window, 50);
            window.MouseDown(at, MouseButton.Left, RawInputModifiers.None);
            window.MouseUp(at, MouseButton.Left, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            range.RangeStart.ShouldBe(20);
            range.RangeEnd.ShouldBe(80);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Lifecycle_Theme_Switching_Tiny_Bounds_And_Collection_Work_Cleanly()
    {
        await ComponentDeepProbe.VerifyLifecycleAndThemeAsync(
            () => new LensRange
            {
                Label = "Salary range",
                Minimum = 40_000,
                Maximum = 160_000,
                Step = 1000,
                RangeStart = 74_000,
                RangeEnd = 96_000,
                AccentBrush = Brushes.CornflowerBlue,
                ValueFormatter = v => $"€{Math.Round(v / 1000)}k",
                Presets =
                [
                    new LensRangePreset(62_000, "Entry"),
                    new LensRangePreset(82_000, "Median"),
                    new LensRangePreset(104_000, "Top quarter")
                ]
            },
            control =>
            {
                var lens = (LensRange)control;
                lens.SetRange(80_000, 84_000);
                lens.AccentBrush = null;
            });

        var sharedPresets = new AvaloniaList<LensRangePreset>
        {
            new(25, "Low"),
            new(50, "Mid"),
            new(75, "High")
        };
        ComponentDeepProbe.VerifyCollected(() => new LensRange { Label = "Leak check", Presets = sharedPresets });
        sharedPresets.Add(new LensRangePreset(90, "Max"));
    }
}
