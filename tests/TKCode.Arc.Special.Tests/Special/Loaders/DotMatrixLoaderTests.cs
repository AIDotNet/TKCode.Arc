using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;

namespace TKCode.Arc.Tests.Special.Loaders;

/// <summary>
/// Pure math, engine and control tests for <see cref="DotMatrixLoader"/>: all six animated dot-grid patterns and their
/// progress fill orderings, pixel-art check and cross glyphs, per-dot stagger/overshoot and error shake, custom grid
/// sizing, size presets, optional visible label, theme tones, reduced/off motion, viewport/detach lifecycle and
/// accessibility.
/// </summary>
public class DotMatrixLoaderTests
{
    private const double FrameSeconds = 1.0 / 60.0;
    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(1000.0 / 60.0);

    private static void Pump()
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Run(ManualFrameClock clock, double milliseconds)
    {
        var frames = (int)Math.Round(milliseconds / Frame.TotalMilliseconds);
        for (var i = 0; i < frames; i++)
        {
            clock.Advance(Frame, Frame);
            Pump();
        }
    }

    private static void StepEngine(DotMatrixLoaderEngine engine, double seconds)
    {
        for (var t = 0.0; t < seconds - 1e-9; t += FrameSeconds)
        {
            engine.Step(FrameSeconds);
        }
    }

    // ---- Pure pattern, fill-order, glyph and engine tests ----

    [Fact]
    public void All_six_variants_produce_distinct_animated_patterns_in_unit_range()
    {
        const int n = DotMatrixPatterns.DefaultGridSize;
        var count = n * n;
        var ringIndex = new int[count];
        var ringPos = new int[count];
        var ringLen = new int[count];
        DotMatrixPatterns.ComputeRingTable(n, ringIndex, ringPos, ringLen);

        var variants = Enum.GetValues<DotMatrixLoaderVariant>();
        variants.Length.ShouldBe(6);

        var samples = new Dictionary<DotMatrixLoaderVariant, double[]>();
        foreach (var variant in variants)
        {
            var t0 = new double[count];
            var t1 = new double[count];
            for (var r = 0; r < n; r++)
            {
                for (var c = 0; c < n; c++)
                {
                    var idx = r * n + c;
                    var a = DotMatrixPatterns.PatternAt(variant, r, c, n, 0.4, ringIndex[idx], ringPos[idx], ringLen[idx]);
                    var b = DotMatrixPatterns.PatternAt(variant, r, c, n, 0.9, ringIndex[idx], ringPos[idx], ringLen[idx]);
                    double.IsFinite(a).ShouldBeTrue();
                    double.IsFinite(b).ShouldBeTrue();
                    a.ShouldBeInRange(0.0, 1.0);
                    b.ShouldBeInRange(0.0, 1.0);
                    t0[idx] = a;
                    t1[idx] = b;
                }
            }
            // Pattern has visible spatial contrast and changes over time.
            (t0.Max() - t0.Min()).ShouldBeGreaterThan(0.4);
            var delta = t0.Zip(t1, (a, b) => Math.Abs(a - b)).Sum();
            delta.ShouldBeGreaterThan(1.0);
            samples[variant] = t0;
        }

        // Every pair of variants produces a distinct pattern.
        for (var i = 0; i < variants.Length; i++)
        {
            for (var j = i + 1; j < variants.Length; j++)
            {
                var diff = samples[variants[i]].Zip(samples[variants[j]], (a, b) => Math.Abs(a - b)).Sum();
                diff.ShouldBeGreaterThan(1.0);
            }
        }
    }

    [Fact]
    public void All_six_variants_fill_strictly_in_their_specified_order()
    {
        const int n = 7;
        const int count = n * n;
        var ranks = new int[count];

        foreach (var variant in Enum.GetValues<DotMatrixLoaderVariant>())
        {
            DotMatrixPatterns.BuildFillOrder(variant, n, ranks);
            ranks.Distinct().Count().ShouldBe(count);
            ranks.Min().ShouldBe(0);
            ranks.Max().ShouldBe(count - 1);
        }

        // Wave: left to right (column 0 completes before column 1, ..., column 6 last).
        DotMatrixPatterns.BuildFillOrder(DotMatrixLoaderVariant.Wave, n, ranks);
        for (var r = 0; r < n; r++)
        {
            ranks[r * n + 0].ShouldBeLessThan(ranks[r * n + 1]);
            ranks[r * n + 5].ShouldBeLessThan(ranks[r * n + 6]);
        }

        // Spiral: clock hand sweeping clockwise from twelve (center first, then 12 -> 3 -> 6 -> 9).
        DotMatrixPatterns.BuildFillOrder(DotMatrixLoaderVariant.Spiral, n, ranks);
        ranks[3 * n + 3].ShouldBe(0);
        ranks[0 * n + 3].ShouldBeLessThan(ranks[3 * n + 6]);
        ranks[3 * n + 6].ShouldBeLessThan(ranks[6 * n + 3]);
        ranks[6 * n + 3].ShouldBeLessThan(ranks[3 * n + 0]);

        // Rain: bottom to top like a tank.
        DotMatrixPatterns.BuildFillOrder(DotMatrixLoaderVariant.Rain, n, ranks);
        for (var c = 0; c < n; c++)
        {
            ranks[6 * n + c].ShouldBeInRange(0, n - 1);
            ranks[0 * n + c].ShouldBeInRange(count - n, count - 1);
        }

        // Ripple: growing disc from center outward.
        DotMatrixPatterns.BuildFillOrder(DotMatrixLoaderVariant.Ripple, n, ranks);
        ranks[3 * n + 3].ShouldBe(0);
        ranks[3 * n + 4].ShouldBeLessThan(ranks[2 * n + 2]);
        ranks[2 * n + 2].ShouldBeLessThan(ranks[0 * n + 0]);

        // Snake: ring by ring from the outside in.
        DotMatrixPatterns.BuildFillOrder(DotMatrixLoaderVariant.Snake, n, ranks);
        ranks[0 * n + 0].ShouldBe(0);
        ranks[0 * n + 6].ShouldBeLessThan(24);
        ranks[1 * n + 1].ShouldBe(24);
        ranks[2 * n + 2].ShouldBe(40);
        ranks[3 * n + 3].ShouldBe(48);

        // Scan: row by row like a printer.
        DotMatrixPatterns.BuildFillOrder(DotMatrixLoaderVariant.Scan, n, ranks);
        ranks[0 * n + 0].ShouldBe(0);
        ranks[0 * n + 6].ShouldBe(6);
        ranks[1 * n + 0].ShouldBe(7);
        ranks[6 * n + 6].ShouldBe(48);
    }

    [Fact]
    public void Check_and_cross_glyphs_have_crisp_geometry_across_grid_sizes()
    {
        var check7 = new int[49];
        var cross7 = new int[49];
        var checkCount = DotMatrixPatterns.BuildCheckGlyph(7, check7);
        var crossCount = DotMatrixPatterns.BuildCrossGlyph(7, cross7);

        checkCount.ShouldBe(7);
        crossCount.ShouldBe(9);
        // Canonical 7x7 checkmark drawn strictly along its stroke.
        check7[3 * 7 + 0].ShouldBe(0);
        check7[4 * 7 + 1].ShouldBe(1);
        check7[5 * 7 + 2].ShouldBe(2);
        check7[4 * 7 + 3].ShouldBe(3);
        check7[3 * 7 + 4].ShouldBe(4);
        check7[2 * 7 + 5].ShouldBe(5);
        check7[1 * 7 + 6].ShouldBe(6);

        // Canonical 7x7 cross across rows/cols 1..5.
        cross7[1 * 7 + 1].ShouldBe(0);
        cross7[3 * 7 + 3].ShouldBe(2);
        cross7[5 * 7 + 5].ShouldBe(4);
        cross7[1 * 7 + 5].ShouldBe(5);
        cross7[5 * 7 + 1].ShouldBe(8);

        // Custom grid sizes produce valid glyphs inside bounds.
        foreach (var size in new[] { 5, 6, 9, 11, 15 })
        {
            var check = new int[size * size];
            var cross = new int[size * size];
            var expectedCheckDots = size >= 10 ? size - 2 : size;
            DotMatrixPatterns.BuildCheckGlyph(size, check).ShouldBe(expectedCheckDots);
            DotMatrixPatterns.BuildCrossGlyph(size, cross).ShouldBeGreaterThanOrEqualTo(5);
        }
    }

    [Fact]
    public void Determinate_progress_springs_through_fill_order_with_leading_dot_and_unfilled_trace()
    {
        var engine = new DotMatrixLoaderEngine();
        engine.TransitionTo(DotMatrixLoaderVariant.Scan, DotMatrixLoaderStatus.Loading, 0.2);
        StepEngine(engine, 1.2);
        engine.DisplayedProgress.ShouldBe(0.2, 0.01);
        engine.ProgressMix.ShouldBe(1.0, 0.01);

        // Jumping 20% -> 80% sweeps through intermediate progress instead of snapping.
        engine.TransitionTo(DotMatrixLoaderVariant.Scan, DotMatrixLoaderStatus.Loading, 0.8);
        StepEngine(engine, 0.12);
        engine.DisplayedProgress.ShouldBeGreaterThan(0.25);
        engine.DisplayedProgress.ShouldBeLessThan(0.75);

        StepEngine(engine, 1.5);
        engine.DisplayedProgress.ShouldBe(0.8, 0.01);

        // Filled dots rest slightly below full, leading dot is brightest, unfilled dots retain a faint trace.
        var leadingRank = (int)Math.Floor(0.8 * 49);
        var filledIntensity = engine.Intensities[0];
        var leadingIntensity = engine.Intensities[leadingRank];
        leadingIntensity.ShouldBeGreaterThan(filledIntensity);
        filledIntensity.ShouldBeLessThan(0.95);
        filledIntensity.ShouldBeGreaterThan(0.65);

        // Unfilled dots stay faintly alive (non-zero opacity above track floor across the unfilled region).
        var unfilledMax = 0.0;
        for (var i = leadingRank + 2; i < 49; i++)
        {
            unfilledMax = Math.Max(unfilledMax, engine.Intensities[i]);
        }
        unfilledMax.ShouldBeGreaterThan(0.01);
    }

    [Fact]
    public void Success_staggers_check_dots_45ms_apart_with_overshoot_and_fades_others_out()
    {
        var engine = new DotMatrixLoaderEngine();
        StepEngine(engine, 0.4);

        engine.TransitionTo(DotMatrixLoaderVariant.Wave, DotMatrixLoaderStatus.Success, null);
        // After 50 ms dot 0 has already started growing while dot 4 (180 ms delay) is still waiting.
        StepEngine(engine, 0.05);
        engine.IsSettling.ShouldBeTrue();

        var restingGlyphR = engine.CellStep * 0.36;
        var peakDot0Radius = 0.0;
        for (var i = 0; i < 120; i++)
        {
            engine.Step(FrameSeconds);
            peakDot0Radius = Math.Max(peakDot0Radius, engine.Radii[3 * 7 + 0]);
        }

        // Glyph dots overshoot slightly past resting radius as they land, then settle cleanly.
        peakDot0Radius.ShouldBeGreaterThan(restingGlyphR * 1.03);
        engine.IsSettling.ShouldBeFalse();
        engine.NeedsFrames.ShouldBeFalse();

        // Settled: check dots are opaque at glyph radius, all non-check dots have faded completely out.
        for (var i = 0; i < 49; i++)
        {
            if (engine.CheckStroke[i] >= 0)
            {
                engine.Radii[i].ShouldBe(restingGlyphR, 1e-2);
                engine.Opacities[i].ShouldBe(1.0, 1e-2);
            }
            else
            {
                engine.Radii[i].ShouldBe(0.0, 1e-2);
                engine.Opacities[i].ShouldBe(0.0, 1e-2);
            }
        }
    }

    [Fact]
    public void Error_draws_cross_with_damped_horizontal_shake_and_settles()
    {
        var engine = new DotMatrixLoaderEngine();
        StepEngine(engine, 0.3);
        engine.TransitionTo(DotMatrixLoaderVariant.Rain, DotMatrixLoaderStatus.Error, null);

        var maxPosShake = 0.0;
        var minNegShake = 0.0;
        for (var i = 0; i < 120; i++)
        {
            engine.Step(FrameSeconds);
            maxPosShake = Math.Max(maxPosShake, engine.ShakeOffset);
            minNegShake = Math.Min(minNegShake, engine.ShakeOffset);
        }

        maxPosShake.ShouldBeGreaterThan(1.0);
        minNegShake.ShouldBeLessThan(-0.5);
        engine.ShakeOffset.ShouldBe(0.0);
        engine.IsSettling.ShouldBeFalse();
        engine.NeedsFrames.ShouldBeFalse();

        for (var i = 0; i < 49; i++)
        {
            if (engine.CrossStroke[i] >= 0)
            {
                engine.Opacities[i].ShouldBe(1.0, 1e-2);
            }
            else
            {
                engine.Opacities[i].ShouldBe(0.0, 1e-2);
            }
        }
    }

    [Fact]
    public void Variant_switch_and_idle_transition_blend_continuously_and_idle_stops_frames()
    {
        var engine = new DotMatrixLoaderEngine();
        StepEngine(engine, 0.5);
        var before = engine.Intensities.ToArray();

        engine.TransitionTo(DotMatrixLoaderVariant.Spiral, DotMatrixLoaderStatus.Loading, null);
        // On the transition frame itself the blend starts from the current dots without jumping.
        for (var i = 0; i < 49; i++)
        {
            engine.Intensities[i].ShouldBe(before[i], 1e-6);
        }

        // Transitioning to Idle settles dots down and stops requesting frames.
        engine.TransitionTo(DotMatrixLoaderVariant.Spiral, DotMatrixLoaderStatus.Idle, null);
        engine.NeedsFrames.ShouldBeTrue();
        StepEngine(engine, 1.5);
        engine.IsSettling.ShouldBeFalse();
        engine.NeedsFrames.ShouldBeFalse();
        for (var i = 0; i < 49; i++)
        {
            engine.Intensities[i].ShouldBe(0.0, 1e-2);
        }
    }

    // ---- Avalonia headless control tests ----

    [AvaloniaFact]
    public void Default_is_48px_7x7_wave_loader_with_token_geometry()
    {
        var loader = new DotMatrixLoader();
        var window = TestHelpers.Show(new Border { Child = loader, HorizontalAlignment = HorizontalAlignment.Center });
        try
        {
            loader.Variant.ShouldBe(DotMatrixLoaderVariant.Wave);
            loader.Status.ShouldBe(DotMatrixLoaderStatus.Loading);
            loader.Progress.ShouldBeNull();
            loader.GridSize.ShouldBe(7);
            loader.SizePreset.ShouldBe(DotMatrixLoaderSize.Medium);
            loader.Size.ShouldBe(48);
            loader.Bounds.Size.ShouldBe(new Size(48, 48));
            loader.Classes.Contains(":loading").ShouldBeTrue();
            loader.Focusable.ShouldBeFalse();
            loader.IsHitTestVisible.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Size_presets_and_explicit_size_keep_fixed_square_footprint_across_states()
    {
        var loader = new DotMatrixLoader { SizePreset = DotMatrixLoaderSize.Large };
        var window = TestHelpers.Show(new Border { Child = loader, HorizontalAlignment = HorizontalAlignment.Center });
        try
        {
            loader.Size.ShouldBe(64);
            loader.Bounds.Size.ShouldBe(new Size(64, 64));

            loader.SizePreset = DotMatrixLoaderSize.Small;
            Pump();
            loader.Bounds.Size.ShouldBe(new Size(32, 32));

            loader.SizePreset = DotMatrixLoaderSize.ExtraLarge;
            Pump();
            loader.Bounds.Size.ShouldBe(new Size(96, 96));

            // Explicit Size overrides SizePreset and never shifts between states.
            loader.Size = 72;
            Pump();
            loader.Bounds.Size.ShouldBe(new Size(72, 72));

            loader.Status = DotMatrixLoaderStatus.Success;
            Pump();
            loader.Bounds.Size.ShouldBe(new Size(72, 72));
            loader.Classes.Contains(":success").ShouldBeTrue();

            loader.Status = DotMatrixLoaderStatus.Error;
            Pump();
            loader.Bounds.Size.ShouldBe(new Size(72, 72));
            loader.Classes.Contains(":error").ShouldBeTrue();

            loader.Status = DotMatrixLoaderStatus.Idle;
            Pump();
            loader.Bounds.Size.ShouldBe(new Size(72, 72));
            loader.Classes.Contains(":idle").ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ShowLabel_expands_layout_below_or_beside_without_error()
    {
        var loader = new DotMatrixLoader
        {
            Size = 48,
            ShowLabel = true,
            Label = "Syncing files",
            LabelPlacement = DotMatrixLabelPlacement.Bottom
        };
        var window = TestHelpers.Show(new Border { Child = loader, HorizontalAlignment = HorizontalAlignment.Center });
        try
        {
            loader.Bounds.Height.ShouldBeGreaterThan(48);

            loader.LabelPlacement = DotMatrixLabelPlacement.Right;
            Pump();
            loader.Bounds.Width.ShouldBeGreaterThan(48);

            loader.Status = DotMatrixLoaderStatus.Success;
            Pump();
            loader.ShowLabel = false;
            Pump();
            loader.Bounds.Size.ShouldBe(new Size(48, 48));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Full_motion_loops_while_loading_and_stops_once_resolved_or_idle()
    {
        var clock = new ManualFrameClock();
        using var _ = clock.Install();
        var loader = new DotMatrixLoader { Size = 64 };
        var window = TestHelpers.Show(loader, ArcMotionLevel.Full);
        try
        {
            Pump();
            loader.IsLooping.ShouldBeTrue();
            var settled = new List<DotMatrixLoaderStatus>();
            var changes = new List<(DotMatrixLoaderStatus Old, DotMatrixLoaderStatus New)>();
            loader.Settled += (_, e) => settled.Add(e.Status);
            loader.StatusChanged += (_, e) => changes.Add((e.OldStatus, e.NewStatus));

            Run(clock, 400);
            loader.Engine.LoopTime.ShouldBeGreaterThan(0.3);

            loader.Status = DotMatrixLoaderStatus.Success;
            Run(clock, 180);
            settled.ShouldBeEmpty();
            loader.Engine.IsSettling.ShouldBeTrue();

            Run(clock, 1600);
            settled.ShouldBe([DotMatrixLoaderStatus.Success]);
            loader.IsLooping.ShouldBeFalse();

            // Returning to Loading resumes the loop.
            loader.Status = DotMatrixLoaderStatus.Loading;
            Pump();
            loader.IsLooping.ShouldBeTrue();

            // Entering Idle settles and stops the loop.
            loader.Status = DotMatrixLoaderStatus.Idle;
            Run(clock, 1500);
            loader.IsLooping.ShouldBeFalse();
            changes.Count.ShouldBe(3);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Status_crossfades_accent_to_success_and_danger_tokens_over_240ms()
    {
        var clock = new ManualFrameClock();
        using var _ = clock.Install();
        var loader = new DotMatrixLoader();
        var window = TestHelpers.Show(loader, ArcMotionLevel.Full);
        try
        {
            Pump();
            var accent = ArcTokens.GetColor(loader, ArcDesignTokenKind.Accent);
            var success = ArcTokens.GetColor(loader, ArcDesignTokenKind.Success);
            var danger = ArcTokens.GetColor(loader, ArcDesignTokenKind.Danger);

            loader.InkColor.ShouldBe(accent);

            loader.Status = DotMatrixLoaderStatus.Success;
            Run(clock, 100);
            loader.InkColor.ShouldNotBe(accent);
            loader.InkColor.ShouldNotBe(success);

            Run(clock, 220);
            loader.InkColor.ShouldBe(success);

            loader.Status = DotMatrixLoaderStatus.Error;
            Run(clock, 320);
            loader.InkColor.ShouldBe(danger);

            loader.Status = DotMatrixLoaderStatus.Loading;
            Run(clock, 320);
            loader.InkColor.ShouldBe(accent);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Reduced_motion_freezes_pose_breathes_opacity_and_resolves_instantly_without_shake()
    {
        var clock = new ManualFrameClock();
        using var installed = clock.Install();
        var loader = new DotMatrixLoader { Variant = DotMatrixLoaderVariant.Ripple };
        var window = TestHelpers.Show(loader, ArcMotionLevel.Reduced);
        try
        {
            Pump();
            loader.IsLooping.ShouldBeFalse();
            loader.IsPulsing.ShouldBeTrue();
            var frozenRadii = loader.Engine.Radii.ToArray();

            Run(clock, 900);
            loader.PulseOpacity.ShouldBeLessThan(0.5);
            loader.PulseOpacity.ShouldBeGreaterThanOrEqualTo(ArcBusyPulse.MinOpacity - 1e-9);
            loader.Engine.Radii.ToArray().ShouldBe(frozenRadii);

            // Progress updates immediately without spring lag.
            loader.Progress = 0.5;
            loader.Engine.DisplayedProgress.ShouldBe(0.5);

            // Resolution snaps immediately without overshoot or shake and stops breathing.
            var settled = 0;
            loader.Settled += (_, _) => settled++;
            loader.Status = DotMatrixLoaderStatus.Error;
            settled.ShouldBe(1);
            loader.IsPulsing.ShouldBeFalse();
            loader.PulseOpacity.ShouldBe(1.0);
            loader.Engine.ShakeOffset.ShouldBe(0.0);
            loader.InkColor.ShouldBe(ArcTokens.GetColor(loader, ArcDesignTokenKind.Danger));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Motion_off_keeps_loader_completely_still_and_opaque()
    {
        var clock = new ManualFrameClock();
        using var installed = clock.Install();
        var loader = new DotMatrixLoader { Variant = DotMatrixLoaderVariant.Snake };
        var window = TestHelpers.Show(loader, ArcMotionLevel.Off);
        try
        {
            Pump();
            Run(clock, 900);
            loader.IsLooping.ShouldBeFalse();
            loader.IsPulsing.ShouldBeFalse();
            loader.PulseOpacity.ShouldBe(1.0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Accessibility_exposes_progress_bar_while_loading_and_polite_image_on_resolution()
    {
        var loader = new DotMatrixLoader
        {
            Label = "Uploading archive",
            SuccessLabel = "Upload complete",
            ErrorLabel = "Upload failed"
        };
        var window = TestHelpers.Show(loader);
        try
        {
            AutomationProperties.GetControlTypeOverride(loader).ShouldBe(AutomationControlType.ProgressBar);
            AutomationProperties.GetName(loader).ShouldBe("Uploading archive");
            AutomationProperties.GetLiveSetting(loader).ShouldBe(AutomationLiveSetting.Off);
            AutomationProperties.GetHelpText(loader).ShouldBe(string.Empty);

            loader.Progress = 0.624;
            AutomationProperties.GetHelpText(loader).ShouldBe("62%");
            var peer = ControlAutomationPeer.CreatePeerForElement(loader);
            peer.GetAutomationControlType().ShouldBe(AutomationControlType.ProgressBar);
            peer.IsKeyboardFocusable().ShouldBeFalse();
            var range = peer.GetProvider<IRangeValueProvider>().ShouldNotBeNull();
            range.IsReadOnly.ShouldBeTrue();
            range.Minimum.ShouldBe(0);
            range.Maximum.ShouldBe(100);
            range.Value.ShouldBe(62);

            loader.Status = DotMatrixLoaderStatus.Success;
            AutomationProperties.GetControlTypeOverride(loader).ShouldBe(AutomationControlType.Image);
            AutomationProperties.GetLiveSetting(loader).ShouldBe(AutomationLiveSetting.Polite);
            AutomationProperties.GetName(loader).ShouldBe("Upload complete");
            peer.GetAutomationControlType().ShouldBe(AutomationControlType.Image);

            loader.Status = DotMatrixLoaderStatus.Error;
            AutomationProperties.GetName(loader).ShouldBe("Upload failed");
            AutomationProperties.GetLiveSetting(loader).ShouldBe(AutomationLiveSetting.Polite);

            // Decorative hides the loader completely from assistive technology.
            loader.IsDecorative = true;
            AutomationProperties.GetAccessibilityView(loader).ShouldBe(AccessibilityView.Raw);
            AutomationProperties.GetLiveSetting(loader).ShouldBe(AutomationLiveSetting.Off);
            AutomationProperties.GetName(loader).ShouldBe(string.Empty);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Detached_loader_pauses_loop_and_resumes_when_reattached()
    {
        var clock = new ManualFrameClock();
        using var _ = clock.Install();
        var loader = new DotMatrixLoader { Variant = DotMatrixLoaderVariant.Scan };
        var host = new Border { Child = loader };
        var window = TestHelpers.Show(host, ArcMotionLevel.Full);
        try
        {
            Run(clock, 200);
            loader.IsLooping.ShouldBeTrue();

            host.Child = null;
            Pump();
            loader.IsLooping.ShouldBeFalse();

            host.Child = loader;
            Pump();
            loader.IsLooping.ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Renders_all_variants_progress_custom_grids_and_states_without_errors()
    {
        var clock = new ManualFrameClock();
        using var _ = clock.Install();
        var loader = new DotMatrixLoader
        {
            Size = 56,
            InactiveBrush = new SolidColorBrush(Color.FromArgb(40, 128, 128, 128))
        };
        var window = TestHelpers.Show(loader, ArcMotionLevel.Full);
        try
        {
            foreach (var variant in Enum.GetValues<DotMatrixLoaderVariant>())
            {
                loader.Variant = variant;
                loader.Progress = null;
                Run(clock, 100);
                loader.Progress = 0.55;
                Run(clock, 100);
            }

            loader.GridSize = 5;
            Run(clock, 60);
            loader.GridSize = 9;
            Run(clock, 60);
            loader.GridSize = 7;

            loader.Status = DotMatrixLoaderStatus.Error;
            Run(clock, 120);
            loader.Status = DotMatrixLoaderStatus.Success;
            Run(clock, 120);
            loader.Status = DotMatrixLoaderStatus.Idle;
            Run(clock, 120);
            loader.Status = DotMatrixLoaderStatus.Loading;
            Run(clock, 80);

            loader.Bounds.Size.ShouldBe(new Size(56, 56));
        }
        finally
        {
            window.Close();
        }
    }
}
