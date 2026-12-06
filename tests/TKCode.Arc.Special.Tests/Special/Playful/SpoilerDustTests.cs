using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using TKCode.Arc.Motion;

namespace TKCode.Arc.Tests.Special;

/// <summary>
/// The spoiler dust: the struct-array dust simulation (drift, twinkle, pointer stirring, radial reveal and hide waves)
/// and the control's text/media modes, input, focus ring, reduced motion and accessibility.
/// </summary>
public class SpoilerDustTests
{
    private static SpoilerDustField Field(double width = 200, double height = 36, bool media = false, double radius = 6)
    {
        var field = new SpoilerDustField { IsMedia = media };
        field.Configure(width, height, new CornerRadius(radius));
        return field;
    }

    private static void Run(SpoilerDustField field, double seconds)
    {
        for (var t = 0.0; t < seconds; t += 1.0 / 60.0)
        {
            field.Step(1.0 / 60.0);
        }
    }

    // --- particle physics --------------------------------------------------------------------------------------

    [Fact]
    public void Grain_count_scales_with_density_and_caps_by_area()
    {
        var low = SpoilerDustField.ComputeGrainCount(180, 28, 0.4, isMedia: false);
        var mid = SpoilerDustField.ComputeGrainCount(180, 28, 1.0, isMedia: false);
        var high = SpoilerDustField.ComputeGrainCount(180, 28, 1.6, isMedia: false);
        low.ShouldBeGreaterThan(0);
        mid.ShouldBeGreaterThan(low);
        high.ShouldBeGreaterThan(mid);

        var huge = SpoilerDustField.ComputeGrainCount(4000, 3000, 2.0, isMedia: true);
        huge.ShouldBeLessThanOrEqualTo(SpoilerDustField.HardMaxGrains);
        SpoilerDustField.ComputeGrainCount(0, 24, 1.0, isMedia: false).ShouldBe(0);
    }

    [Fact]
    public void Concealed_grains_drift_twinkle_and_stay_inside_rounded_bounds()
    {
        var field = Field(220, 44, media: false, radius: 10);
        field.Count.ShouldBeGreaterThan(50);
        var initialX = field.Grains[0].X;
        var initialAlpha = field.Grains[0].CurrentAlpha;

        Run(field, 1.2);

        field.Phase.ShouldBe(SpoilerDustPhase.Concealed);
        var moved = false;
        var twinkled = false;
        foreach (ref readonly var g in field.Grains)
        {
            g.X.ShouldBeInRange(0f, 220f);
            g.Y.ShouldBeInRange(0f, 44f);
            g.CurrentAlpha.ShouldBeInRange(0f, 1f);
        }
        moved = MathF.Abs(field.Grains[0].X - initialX) > 0.1f;
        twinkled = MathF.Abs(field.Grains[0].CurrentAlpha - initialAlpha) > 0.01f;
        moved.ShouldBeTrue();
        twinkled.ShouldBeTrue();
    }

    [Fact]
    public void Pointer_stirring_parts_grains_and_springs_them_back_to_rest()
    {
        var field = Field(200, 120, media: true, radius: 14);
        field.IsPaused = true;
        field.NeedsLoop.ShouldBeFalse();

        field.Stir(100f, 60f, 300f, -120f);
        field.HasStir.ShouldBeTrue();
        field.NeedsLoop.ShouldBeTrue();

        field.Step(1.0 / 60.0);
        var maxDisplacement = 0f;
        foreach (ref readonly var g in field.Grains)
        {
            var disp = MathF.Sqrt(g.StirX * g.StirX + g.StirY * g.StirY);
            if (disp > maxDisplacement)
            {
                maxDisplacement = disp;
            }
        }
        maxDisplacement.ShouldBeGreaterThan(0.5f);

        Run(field, 2.0);
        field.HasStir.ShouldBeFalse();
        field.NeedsLoop.ShouldBeFalse();
    }

    [Fact]
    public void Paused_freezes_idle_drift_but_still_runs_reveal_and_hide_waves()
    {
        var field = Field(160, 32);
        field.IsPaused = true;
        var before = field.Grains[0];

        field.Step(0.5);
        field.Grains[0].HomeX.ShouldBe(before.HomeX);
        field.Grains[0].HomeY.ShouldBe(before.HomeY);
        field.Grains[0].Phase.ShouldBe(before.Phase);
        field.NeedsLoop.ShouldBeFalse();

        field.TriggerReveal(80f, 16f, animate: true);
        field.Phase.ShouldBe(SpoilerDustPhase.Revealing);
        field.NeedsLoop.ShouldBeTrue();

        Run(field, 1.2);
        field.Phase.ShouldBe(SpoilerDustPhase.Revealed);
        field.NeedsLoop.ShouldBeFalse();
    }

    [Fact]
    public void Reveal_shockwave_propagates_radially_from_origin_and_settles_idle()
    {
        var field = Field(220, 40, media: false);
        field.TriggerReveal(10f, 20f, animate: true);
        field.Phase.ShouldBe(SpoilerDustPhase.Revealing);
        field.WaveOriginX.ShouldBe(10f);
        field.WaveOriginY.ShouldBe(20f);

        // Grains near the tap point should break loose earlier than grains at the far end.
        var nearDelaySum = 0f;
        var nearCount = 0;
        var farDelaySum = 0f;
        var farCount = 0;
        foreach (ref readonly var g in field.Grains)
        {
            if (g.X < 45f)
            {
                nearDelaySum += g.WaveDelay;
                nearCount++;
            }
            else if (g.X > 175f)
            {
                farDelaySum += g.WaveDelay;
                farCount++;
            }
        }
        nearCount.ShouldBeGreaterThan(0);
        farCount.ShouldBeGreaterThan(0);
        (nearDelaySum / nearCount).ShouldBeLessThan(farDelaySum / farCount);

        // Mid-wave: radial masks are active and grains are bursting outward.
        Run(field, 0.14);
        field.Phase.ShouldBe(SpoilerDustPhase.Revealing);
        field.HasRadialVeilMask.ShouldBeTrue();
        field.HasRadialContentMask.ShouldBeTrue();

        Run(field, 1.2);
        field.Phase.ShouldBe(SpoilerDustPhase.Revealed);
        field.Count.ShouldBe(0);
        field.ContentOpacity.ShouldBe(1.0);
        field.VeilOpacity.ShouldBe(0.0);
        field.ContentBlurFraction.ShouldBe(0.0);
        field.HasRadialVeilMask.ShouldBeFalse();
        field.NeedsLoop.ShouldBeFalse();
    }

    [Fact]
    public void Hide_wave_settles_fresh_dust_from_origin_and_closes_media_veil()
    {
        var field = Field(240, 160, media: true, radius: 18);
        field.Snap(revealed: true);
        field.Phase.ShouldBe(SpoilerDustPhase.Revealed);

        field.TriggerHide(60f, 50f, animate: true);
        field.Phase.ShouldBe(SpoilerDustPhase.Hiding);
        field.Count.ShouldBeGreaterThan(100);

        Run(field, 0.12);
        field.Phase.ShouldBe(SpoilerDustPhase.Hiding);
        field.HasRadialVeilMask.ShouldBeTrue();
        field.ContentBlurFraction.ShouldBeGreaterThan(0.0);

        Run(field, 1.2);
        field.Phase.ShouldBe(SpoilerDustPhase.Concealed);
        field.VeilOpacity.ShouldBe(1.0);
        field.ContentOpacity.ShouldBe(1.0);
        field.ContentBlurFraction.ShouldBe(1.0);
        field.HasRadialVeilMask.ShouldBeFalse();
    }

    [Fact]
    public void Mid_reveal_interruption_reverses_cleanly_to_concealed()
    {
        var field = Field(200, 48);
        field.TriggerReveal(100f, 24f, animate: true);
        Run(field, 0.12);
        field.Phase.ShouldBe(SpoilerDustPhase.Revealing);

        field.TriggerHide(40f, 24f, animate: true);
        field.Phase.ShouldBe(SpoilerDustPhase.Hiding);
        Run(field, 1.2);
        field.Phase.ShouldBe(SpoilerDustPhase.Concealed);
        field.ContentOpacity.ShouldBe(0.0);
        field.VeilOpacity.ShouldBe(1.0);
    }

    // --- control behavior --------------------------------------------------------------------------------------

    private static SpoilerDust TextSpoiler(string text = "4821", string label = "door code") => new()
    {
        Content = text,
        Label = label,
        Width = 180,
        Height = 32
    };

    private static SpoilerDust MediaSpoiler(string alt = "Venue photo")
    {
        var card = new Border
        {
            Background = Brushes.SteelBlue,
            Child = new TextBlock { Text = alt }
        };
        AutomationProperties.SetName(card, alt);
        return new SpoilerDust
        {
            Mode = SpoilerDustMode.Media,
            Label = "venue photo",
            Width = 220,
            Height = 140,
            Content = card
        };
    }

    [AvaloniaFact]
    public void Default_text_spoiler_conceals_content_and_shields_hit_testing()
    {
        var spoiler = TextSpoiler("the lighthouse keeper");
        var window = TestHelpers.Show(spoiler);
        try
        {
            spoiler.IsRevealed.ShouldBeFalse();
            spoiler.Classes.Contains(SpoilerDust.ConcealedPseudoClass).ShouldBeTrue();
            spoiler.Classes.Contains(SpoilerDust.RevealedPseudoClass).ShouldBeFalse();
            spoiler.Field.Count.ShouldBeGreaterThan(0);

            var host = TestHelpers.Descendant<Border>(spoiler, SpoilerDust.ContentHostPart);
            var veil = TestHelpers.Descendant<Border>(spoiler, SpoilerDust.VeilPart);
            host.Opacity.ShouldBe(0.0);
            host.IsHitTestVisible.ShouldBeFalse();
            veil.IsVisible.ShouldBeTrue();
            veil.Opacity.ShouldBe(1.0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Media_mode_blurs_content_under_frosted_veil_and_clears_blur_on_reveal()
    {
        var spoiler = MediaSpoiler();
        var window = TestHelpers.Show(spoiler);
        try
        {
            spoiler.Classes.Contains(SpoilerDust.MediaPseudoClass).ShouldBeTrue();
            var host = TestHelpers.Descendant<Border>(spoiler, SpoilerDust.ContentHostPart);
            var veil = TestHelpers.Descendant<Border>(spoiler, SpoilerDust.VeilPart);

            host.Opacity.ShouldBe(1.0);
            host.Effect.ShouldNotBeNull();
            host.IsHitTestVisible.ShouldBeFalse();
            veil.IsVisible.ShouldBeTrue();

            spoiler.Reveal();
            Dispatcher.UIThread.RunJobs();

            spoiler.IsRevealed.ShouldBeTrue();
            host.Effect.ShouldBeNull();
            host.IsHitTestVisible.ShouldBeTrue();
            veil.IsVisible.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Pointer_click_reveals_from_click_point_and_second_click_hides_again()
    {
        var spoiler = TextSpoiler("surprise ending", "ending");
        var seen = new List<SpoilerDustRevealedChangedEventArgs>();
        spoiler.RevealedChanged += (_, e) => seen.Add(e);

        var window = TestHelpers.Show(spoiler);
        try
        {
            var localTap = new Point(36, 14);
            var windowTap = spoiler.TranslatePoint(localTap, window)!.Value;
            FocusRingInput.Click(window, spoiler, windowTap);

            spoiler.IsRevealed.ShouldBeTrue();
            seen.Count.ShouldBe(1);
            seen[0].IsRevealed.ShouldBeTrue();
            seen[0].Origin.ShouldNotBeNull();
            seen[0].Origin!.Value.X.ShouldBe(localTap.X, 1.5);
            seen[0].Origin!.Value.Y.ShouldBe(localTap.Y, 1.5);

            var secondLocal = new Point(120, 16);
            var secondWindow = spoiler.TranslatePoint(secondLocal, window)!.Value;
            FocusRingInput.Click(window, spoiler, secondWindow);

            spoiler.IsRevealed.ShouldBeFalse();
            seen.Count.ShouldBe(2);
            seen[1].IsRevealed.ShouldBeFalse();
            seen[1].Origin.ShouldNotBeNull();
            seen[1].Origin!.Value.X.ShouldBe(secondLocal.X, 1.5);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Non_toggleable_spoiler_ignores_second_user_activation_while_Hide_still_conceals()
    {
        var spoiler = TextSpoiler("secret link");
        spoiler.IsToggleable = false;
        var window = TestHelpers.Show(spoiler);
        try
        {
            FocusRingInput.Click(window, spoiler);
            spoiler.IsRevealed.ShouldBeTrue();
            var host = TestHelpers.Descendant<Border>(spoiler, SpoilerDust.ContentHostPart);
            host.IsHitTestVisible.ShouldBeTrue();

            // Clicking or pressing Space while revealed does not re-hide when IsToggleable is false.
            FocusRingInput.Click(window, spoiler);
            spoiler.IsRevealed.ShouldBeTrue();

            spoiler.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            spoiler.IsRevealed.ShouldBeTrue();

            // Programmatic Hide still conceals it.
            spoiler.Hide();
            Dispatcher.UIThread.RunJobs();
            spoiler.IsRevealed.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Keyboard_Space_and_Enter_toggle_from_center()
    {
        var spoiler = TextSpoiler("vault code", "vault code");
        var events = new List<SpoilerDustRevealedChangedEventArgs>();
        spoiler.RevealedChanged += (_, e) => events.Add(e);

        var window = TestHelpers.Show(spoiler);
        try
        {
            spoiler.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            spoiler.IsRevealed.ShouldBeTrue();
            events.Count.ShouldBe(1);
            events[0].Origin.ShouldBeNull();

            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            spoiler.IsRevealed.ShouldBeFalse();
            events.Count.ShouldBe(2);
            events[1].Origin.ShouldBeNull();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Keyboard_focus_shows_focus_ring_while_pointer_click_does_not()
    {
        var first = TextSpoiler("first");
        var second = TextSpoiler("second");
        var stack = new StackPanel { Spacing = 8, Children = { first, second } };
        var window = TestHelpers.Show(stack);
        try
        {
            FocusRingInput.Click(window, first);
            first.ShouldBeFocusedWithoutRing();
            TestHelpers.IsFocusRingVisible(first).ShouldBeFalse();

            // Move focus away then focus back via keyboard Tab to verify :focus-visible ring creation.
            second.Focus(NavigationMethod.Pointer);
            Dispatcher.UIThread.RunJobs();
            first.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            first.ShouldBeFocusedWithRing();
            TestHelpers.IsFocusRingVisible(first).ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Automation_peer_shields_hidden_content_exposes_toggle_and_announces_state()
    {
        var spoiler = TextSpoiler("4821", "door code");
        spoiler.Hint = "Tap to reveal";
        var window = TestHelpers.Show(spoiler);
        try
        {
            var peer = ControlAutomationPeer.CreatePeerForElement(spoiler);
            peer.GetAutomationControlType().ShouldBe(AutomationControlType.Button);
            peer.GetName().ShouldBe("Reveal door code");
            peer.GetName()!.ShouldNotContain("4821");
            peer.GetChildren().ShouldBeEmpty();
            peer.GetHelpText().ShouldBe("Tap to reveal");

            var toggle = peer.GetProvider<IToggleProvider>().ShouldNotBeNull();
            toggle.ToggleState.ShouldBe(ToggleState.Off);

            toggle.Toggle();
            Dispatcher.UIThread.RunJobs();

            spoiler.IsRevealed.ShouldBeTrue();
            toggle.ToggleState.ShouldBe(ToggleState.On);
            peer.GetName().ShouldBe("4821");
            spoiler.StatusPartElement!.Text!.Trim().ShouldBe("Door code revealed");

            toggle.Toggle();
            Dispatcher.UIThread.RunJobs();

            spoiler.IsRevealed.ShouldBeFalse();
            toggle.ToggleState.ShouldBe(ToggleState.Off);
            peer.GetName().ShouldBe("Reveal door code");
            spoiler.StatusPartElement.Text!.Trim().ShouldBe("Door code hidden");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Media_automation_peer_uses_image_alt_name_only_after_reveal()
    {
        var spoiler = MediaSpoiler("Harbor sunset");
        var window = TestHelpers.Show(spoiler);
        try
        {
            var peer = ControlAutomationPeer.CreatePeerForElement(spoiler);
            peer.GetName().ShouldBe("Reveal venue photo");
            peer.GetChildren().ShouldBeEmpty();

            spoiler.Reveal();
            Dispatcher.UIThread.RunJobs();

            peer.GetName().ShouldBe("Harbor sunset");
            peer.GetChildren().ShouldNotBeEmpty();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Reduced_motion_and_motion_off_keep_loop_stopped_and_toggle_instantly()
    {
        foreach (var level in new[] { ArcMotionLevel.Reduced, ArcMotionLevel.Off })
        {
            var spoiler = TextSpoiler("plot twist");
            var window = TestHelpers.Show(spoiler, level);
            try
            {
                spoiler.Field.Count.ShouldBeGreaterThan(0);
                spoiler.Loop.IsRunning.ShouldBeFalse();

                spoiler.Reveal(new Point(20, 10));
                Dispatcher.UIThread.RunJobs();
                spoiler.Field.Phase.ShouldBe(SpoilerDustPhase.Revealed);
                spoiler.Loop.IsRunning.ShouldBeFalse();

                var host = TestHelpers.Descendant<Border>(spoiler, SpoilerDust.ContentHostPart);
                host.Opacity.ShouldBe(1.0);

                spoiler.Hide();
                Dispatcher.UIThread.RunJobs();
                spoiler.Field.Phase.ShouldBe(SpoilerDustPhase.Concealed);
                spoiler.Loop.IsRunning.ShouldBeFalse();
                host.Opacity.ShouldBe(0.0);
            }
            finally
            {
                window.Close();
            }
        }
    }

    [AvaloniaFact]
    public void Full_motion_animates_wave_and_sleeps_when_revealed_or_paused()
    {
        var spoiler = MediaSpoiler();
        var window = TestHelpers.Show(spoiler, ArcMotionLevel.Full);
        try
        {
            spoiler.Loop.IsActive.ShouldBeTrue();

            spoiler.IsPaused = true;
            Dispatcher.UIThread.RunJobs();
            spoiler.Loop.IsActive.ShouldBeFalse();

            spoiler.IsPaused = false;
            Dispatcher.UIThread.RunJobs();
            spoiler.Loop.IsActive.ShouldBeTrue();

            spoiler.Reveal(new Point(40, 40));
            Dispatcher.UIThread.RunJobs();
            spoiler.Field.Phase.ShouldBe(SpoilerDustPhase.Revealing);
            spoiler.Classes.Contains(SpoilerDust.AnimatingPseudoClass).ShouldBeTrue();

            // Step into the radial wave and verify the veil mask is active.
            for (var i = 0; i < 8; i++)
            {
                spoiler.Step(1.0 / 60.0);
            }
            var veil = TestHelpers.Descendant<Border>(spoiler, SpoilerDust.VeilPart);
            veil.OpacityMask.ShouldNotBeNull();

            // Step to completion: loop sleeps cleanly once fully revealed.
            for (var i = 0; i < 90; i++)
            {
                if (!spoiler.Step(1.0 / 60.0))
                {
                    break;
                }
            }
            spoiler.Field.Phase.ShouldBe(SpoilerDustPhase.Revealed);
            spoiler.Classes.Contains(SpoilerDust.AnimatingPseudoClass).ShouldBeFalse();
            veil.OpacityMask.ShouldBeNull();
            veil.IsVisible.ShouldBeFalse();
            spoiler.Field.NeedsLoop.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Custom_brushes_density_and_theme_switches_apply_cleanly()
    {
        var customTint = new SolidColorBrush(Color.FromArgb(140, 20, 30, 50));
        var spoiler = new SpoilerDust
        {
            Content = "secret code",
            Width = 200,
            Height = 36,
            Density = 1.4,
            ParticleColor = Brushes.Gold,
            MaskTint = customTint,
            Hint = "Tap to peek"
        };
        var window = TestHelpers.Show(spoiler);
        try
        {
            var veil = TestHelpers.Descendant<Border>(spoiler, SpoilerDust.VeilPart);
            veil.Background.ShouldBeSameAs(customTint);
            var denseCount = spoiler.Field.Count;

            spoiler.Density = 0.5;
            Dispatcher.UIThread.RunJobs();
            spoiler.Field.Count.ShouldBeLessThan(denseCount);

            // Clearing MaskTint returns control to the theme's dynamic tokens across dark/light changes.
            spoiler.MaskTint = null;
            await TestHelpers.ApplyAsync(TestHelpers.Dark);
            veil.Background.ShouldNotBeNull();
            veil.Background.ShouldNotBeSameAs(customTint);

            await TestHelpers.ApplyAsync(null);
            veil.Background.ShouldNotBeNull();
        }
        finally
        {
            window.Close();
            await TestHelpers.ApplyAsync(null);
        }
    }

    [AvaloniaFact]
    public void Detaching_and_closing_releases_spoiler_for_collection()
    {
        var reference = TestHelpers.ShowAndClose(
            static () => new SpoilerDust { Content = "disposable secret", Hint = "Peek", Width = 180, Height = 32 },
            static s => s.Toggle(),
            ArcMotionLevel.Full);

        TestHelpers.Collect(reference);
        reference.IsAlive.ShouldBeFalse();
    }
}
