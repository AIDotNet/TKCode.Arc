using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using TKCode.Arc.Motion;

namespace TKCode.Arc.Tests.TextEffects;

public class WaveTextTests
{
    private static void Advance(ManualFrameClock clock, double seconds)
    {
        clock.Advance(TimeSpan.FromSeconds(seconds));
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public void Grapheme_Segmentation_Keeps_Combining_Marks_And_Emoji_Intact()
    {
        WaveText.SegmentGraphemes("Hi \U0001F680e\u0301").ShouldBe(["H", "i", " ", "\U0001F680", "e\u0301"]);
        WaveText.SegmentGraphemes(string.Empty).ShouldBeEmpty();
    }

    [Fact]
    public void Pure_Math_Helpers_Match_Arc_Curves()
    {
        var h0 = WaveText.Hash(0);
        h0.ShouldBeGreaterThanOrEqualTo(0);
        h0.ShouldBeLessThan(1);
        WaveText.Hash(0).ShouldBe(h0);
        WaveText.Hash(1).ShouldNotBe(WaveText.Hash(2));

        WaveText.ComputeLift(0, 0, 0.4).ShouldBe(0);
        WaveText.ComputeLift(0, -0.001, 0.4).ShouldBe(0);
        WaveText.ComputeLift(0, -0.28, 0.4).ShouldBe(1, 1e-9);
        WaveText.ComputeLift(0, -1.0, 0.4).ShouldBe(1, 1e-9);
        WaveText.ComputeLift(0, -0.05, 0).ShouldBe(1, 1e-9);

        var (restX, restY) = WaveText.ComputeBounceScale(0, 0);
        restX.ShouldBe(1, 1e-9);
        restY.ShouldBe(1, 1e-9);

        var (flightX, flightY) = WaveText.ComputeBounceScale(-8.0, 0);
        flightX.ShouldBeLessThan(1);
        flightY.ShouldBeGreaterThan(1);

        var (squashX, squashY) = WaveText.ComputeBounceScale(0, 0.2);
        squashX.ShouldBeGreaterThan(1);
        squashY.ShouldBeLessThan(1);
    }

    [AvaloniaFact]
    public void Static_Rest_And_Accessibility_Without_Motion()
    {
        var wave = new WaveText { Text = "Ride the wave\nnow" };
        var window = TestHelpers.Show(wave);
        window.Width = 800;
        Dispatcher.UIThread.RunJobs();
        try
        {
            wave.IsPlaying.ShouldBeFalse();
            wave.LetterCount.ShouldBe(14);
            wave.LineCount.ShouldBe(2);

            var peer = ControlAutomationPeer.CreatePeerForElement(wave);
            peer.GetAutomationControlType().ShouldBe(AutomationControlType.Text);
            peer.GetName().ShouldBe("Ride the wave now");
            AutomationProperties.GetName(wave).ShouldBe("Ride the wave now");
            AutomationProperties.GetHeadingLevel(wave).ShouldBe(2);

            wave.Play();
            wave.IsPlaying.ShouldBeFalse();

            wave.Level = TextLevel.Paragraph;
            Dispatcher.UIThread.RunJobs();
            AutomationProperties.GetHeadingLevel(wave).ShouldBe(0);

            wave.Level = TextLevel.H1;
            Dispatcher.UIThread.RunJobs();
            AutomationProperties.GetHeadingLevel(wave).ShouldBe(1);

            wave.Level = TextLevel.H3;
            Dispatcher.UIThread.RunJobs();
            AutomationProperties.GetHeadingLevel(wave).ShouldBe(3);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Reduced_Motion_Disables_InView_Hover_And_Play()
    {
        var clock = new ManualFrameClock();
        using var _ = clock.Install();
        var wave = new WaveText { Text = "Quiet motion", Trigger = WaveTextTrigger.Both };
        var window = TestHelpers.Show(wave, ArcMotionLevel.Reduced);
        try
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();

            wave.IsPlaying.ShouldBeFalse();

            wave.Play();
            wave.IsPlaying.ShouldBeFalse();

            var pt = wave.TranslatePoint(wave.LetterBounds(0).Center, window)!.Value;
            window.MouseMove(pt);
            Dispatcher.UIThread.RunJobs();
            wave.IsPlaying.ShouldBeFalse();

            for (var i = 0; i < wave.LetterCount; i++)
            {
                var state = wave.LetterState(i);
                state.Active.ShouldBeFalse();
                state.X.ShouldBe(0);
                state.Y.ShouldBe(0);
                state.Rotation.ShouldBe(0);
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Wave_Variant_Travels_Outward_With_Tilt_And_Settles()
    {
        var clock = new ManualFrameClock();
        using var _ = clock.Install();
        var wave = new WaveText { Text = "ABCDE", Variant = WaveTextVariant.Wave, Trigger = WaveTextTrigger.Manual };
        var window = TestHelpers.Show(wave, ArcMotionLevel.Full);
        try
        {
            wave.IsPlaying.ShouldBeFalse();
            wave.Play(2);
            wave.IsPlaying.ShouldBeTrue();

            // After one frame (~17ms): origin letter 2 has lifted with zero tilt; outer letters (at 64ms) still rest.
            Advance(clock, 0.02);
            wave.LetterState(2).Y.ShouldBeLessThan(0);
            wave.LetterState(2).Rotation.ShouldBe(0, 1e-9);
            wave.LetterState(0).Y.ShouldBe(0);
            wave.LetterState(4).Y.ShouldBe(0);

            // Past 64ms: all five letters are in motion, and neighbours tilt symmetrically in opposite directions.
            Advance(clock, 0.06);
            wave.LetterState(0).Active.ShouldBeTrue();
            wave.LetterState(4).Active.ShouldBeTrue();
            wave.LetterState(1).Rotation.ShouldBeLessThan(0);
            wave.LetterState(3).Rotation.ShouldBeGreaterThan(0);
            wave.LetterState(1).Y.ShouldBe(wave.LetterState(3).Y, 1e-6);

            // Eventually every spring settles to exact rest and stops the loop.
            Advance(clock, 2.0);
            wave.IsPlaying.ShouldBeFalse();
            for (var i = 0; i < wave.LetterCount; i++)
            {
                var state = wave.LetterState(i);
                state.Active.ShouldBeFalse();
                state.Y.ShouldBe(0);
                state.Rotation.ShouldBe(0);
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Bounce_Variant_Hops_Squashes_On_Landing_And_Settles()
    {
        var clock = new ManualFrameClock();
        using var _ = clock.Install();
        var wave = new WaveText { Text = "Hop", Variant = WaveTextVariant.Bounce, Trigger = WaveTextTrigger.Manual };
        var window = TestHelpers.Show(wave, ArcMotionLevel.Full);
        try
        {
            wave.Play();
            wave.IsPlaying.ShouldBeTrue();

            var minY = 0.0;
            var maxSquash = 0.0;
            var sawFlightStretch = false;
            var sawLandingSquash = false;

            for (var frame = 0; frame < 90; frame++)
            {
                Advance(clock, 1.0 / 60.0);
                var state = wave.LetterState(0);
                state.X.ShouldBe(0);
                state.Rotation.ShouldBe(0);
                if (state.Y < minY)
                {
                    minY = state.Y;
                }
                if (state.Squash > maxSquash)
                {
                    maxSquash = state.Squash;
                }
                var (sx, sy) = WaveText.ComputeBounceScale(state.Vy, state.Squash);
                if (state.Y < -0.1 && state.Vy < -2.0 && sy > 1.0)
                {
                    sawFlightStretch = true;
                }
                if (state.Squash > 0.05 && sx > 1.0 && sy < 1.0)
                {
                    sawLandingSquash = true;
                }
            }

            minY.ShouldBeLessThan(-0.3);
            maxSquash.ShouldBeGreaterThan(0.05);
            sawFlightStretch.ShouldBeTrue();
            sawLandingSquash.ShouldBeTrue();

            Advance(clock, 1.5);
            wave.IsPlaying.ShouldBeFalse();
            for (var i = 0; i < wave.LetterCount; i++)
            {
                var state = wave.LetterState(i);
                state.Active.ShouldBeFalse();
                state.Y.ShouldBe(0);
                state.Squash.ShouldBe(0);
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Scatter_Variant_Displaces_In_Two_Dimensions_And_Springs_Home()
    {
        var clock = new ManualFrameClock();
        using var _ = clock.Install();
        var wave = new WaveText { Text = "Scatter", Variant = WaveTextVariant.Scatter, Trigger = WaveTextTrigger.Manual };
        var window = TestHelpers.Show(wave, ArcMotionLevel.Full);
        try
        {
            wave.Play();
            Advance(clock, 0.25);

            var anyHorizontal = false;
            var anyVertical = false;
            var anyRotated = false;
            for (var i = 0; i < wave.LetterCount; i++)
            {
                var state = wave.LetterState(i);
                if (Math.Abs(state.X) > 0.01)
                {
                    anyHorizontal = true;
                }
                if (state.Y < -0.05)
                {
                    anyVertical = true;
                }
                if (Math.Abs(state.Rotation) > 1.0)
                {
                    anyRotated = true;
                }
            }

            anyHorizontal.ShouldBeTrue();
            anyVertical.ShouldBeTrue();
            anyRotated.ShouldBeTrue();

            Advance(clock, 2.5);
            wave.IsPlaying.ShouldBeFalse();
            for (var i = 0; i < wave.LetterCount; i++)
            {
                var state = wave.LetterState(i);
                state.Active.ShouldBeFalse();
                state.X.ShouldBe(0);
                state.Y.ShouldBe(0);
                state.Rotation.ShouldBe(0);
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Hover_Trigger_Sends_Entry_Ripple_Then_Localized_Swell()
    {
        var clock = new ManualFrameClock();
        using var _ = clock.Install();
        var wave = new WaveText { Text = "ABCDEFGH", Trigger = WaveTextTrigger.Hover };
        var window = TestHelpers.Show(wave, ArcMotionLevel.Full);
        try
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();

            // Hover-only does not sweep automatically on mount.
            wave.IsPlaying.ShouldBeFalse();

            // Entering on letter 0 ripples across the entire line, reaching letter 7.
            var pt0 = wave.TranslatePoint(wave.LetterBounds(0).Center, window)!.Value;
            window.MouseMove(pt0);
            Dispatcher.UIThread.RunJobs();
            wave.HoveredLetterIndex.ShouldBe(0);
            wave.IsPlaying.ShouldBeTrue();

            Advance(clock, 0.25);
            wave.LetterState(7).Active.ShouldBeTrue();

            Advance(clock, 2.0);
            wave.IsPlaying.ShouldBeFalse();

            // Moving directly to letter 1 without leaving sends only a localized swell (reach = 2).
            var pt1 = wave.TranslatePoint(wave.LetterBounds(1).Center, window)!.Value;
            window.MouseMove(pt1);
            Dispatcher.UIThread.RunJobs();
            wave.HoveredLetterIndex.ShouldBe(1);
            wave.IsPlaying.ShouldBeTrue();

            Advance(clock, 0.15);
            wave.LetterState(1).Active.ShouldBeTrue();
            wave.LetterState(3).Active.ShouldBeTrue();
            wave.LetterState(7).Active.ShouldBeFalse();
            wave.LetterState(7).Y.ShouldBe(0);

            // Leaving the control resets hover state.
            window.MouseMove(new Point(390, 290));
            Dispatcher.UIThread.RunJobs();
            wave.HoveredLetterIndex.ShouldBe(-1);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void InView_Trigger_Respects_Viewport_And_Delay()
    {
        var clock = new ManualFrameClock();
        using var _ = clock.Install();
        var top = new WaveText
        {
            Text = "Top",
            Trigger = WaveTextTrigger.InView,
            Delay = TimeSpan.FromMilliseconds(150)
        };
        var below = new WaveText { Text = "Below", Trigger = WaveTextTrigger.InView };
        var scroller = new ScrollViewer
        {
            Height = 200,
            Content = new StackPanel { Children = { top, new Border { Height = 600 }, below } }
        };
        var window = TestHelpers.Show(scroller, ArcMotionLevel.Full);
        try
        {
            top.IsPlaying.ShouldBeTrue();
            below.IsPlaying.ShouldBeFalse();

            // Still inside the 150ms delay: letter 0 has not moved yet.
            Advance(clock, 0.10);
            top.LetterState(0).Y.ShouldBe(0);

            // Past the 150ms delay: letter 0 lifts.
            Advance(clock, 0.10);
            top.LetterState(0).Y.ShouldBeLessThan(0);

            // Scroll the lower headline into view.
            scroller.Offset = new Vector(0, 600);
            Dispatcher.UIThread.RunJobs();
            below.IsPlaying.ShouldBeTrue();

            Advance(clock, 0.05);
            below.LetterState(0).Y.ShouldBeLessThan(0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Manual_Trigger_Ignores_InView_And_Hover_Until_Play()
    {
        var clock = new ManualFrameClock();
        using var _ = clock.Install();
        var wave = new WaveText { Text = "Celebrate", Trigger = WaveTextTrigger.Manual };
        var window = TestHelpers.Show(wave, ArcMotionLevel.Full);
        try
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();

            wave.IsPlaying.ShouldBeFalse();

            var pt = wave.TranslatePoint(wave.LetterBounds(0).Center, window)!.Value;
            window.MouseMove(pt);
            Dispatcher.UIThread.RunJobs();
            wave.IsPlaying.ShouldBeFalse();

            wave.Play();
            wave.IsPlaying.ShouldBeTrue();
            Advance(clock, 0.05);
            wave.LetterState(0).Y.ShouldBeLessThan(0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Wrapping_Preserves_Whole_Words_And_Respects_MaxWidthInChars()
    {
        var wave = new WaveText
        {
            Text = "Ride the springy travelling wave",
            MaxWidthInChars = 12
        };
        var window = TestHelpers.Show(wave);
        try
        {
            wave.LineCount.ShouldBeGreaterThan(1);

            // "springy" starts at letter index 7 (R-i-d-e t-h-e = 7 letters) and must stay on one line.
            var wordY = wave.LetterBounds(7).Y;
            for (var i = 8; i < 14; i++)
            {
                wave.LetterBounds(i).Y.ShouldBe(wordY, 1e-6);
            }

            using var zero = new TextLayout("0", new Typeface(wave.FontFamily, FontStyle.Normal, wave.FontWeight),
                wave.FontSize, Brushes.Black);
            var ch = zero.WidthIncludingTrailingWhitespace;
            wave.Bounds.Width.ShouldBeLessThanOrEqualTo(12 * ch + 1);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Dropping_Motion_To_Reduced_Mid_Wave_Snaps_To_Rest()
    {
        var clock = new ManualFrameClock();
        using var _ = clock.Install();
        var wave = new WaveText { Text = "Wave", Trigger = WaveTextTrigger.Manual };
        var window = TestHelpers.Show(wave, ArcMotionLevel.Full);
        try
        {
            wave.Play();
            Advance(clock, 0.05);
            wave.IsPlaying.ShouldBeTrue();
            wave.LetterState(0).Y.ShouldBeLessThan(0);

            ArcMotion.SetLevel(window, ArcMotionLevel.Reduced);
            Dispatcher.UIThread.RunJobs();

            wave.IsPlaying.ShouldBeFalse();
            wave.LetterState(0).Active.ShouldBeFalse();
            wave.LetterState(0).Y.ShouldBe(0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Changing_Text_Or_Variant_Resets_Active_Wave_Cleanly()
    {
        var clock = new ManualFrameClock();
        using var _ = clock.Install();
        var wave = new WaveText { Text = "Hello world", Trigger = WaveTextTrigger.Manual };
        var window = TestHelpers.Show(wave, ArcMotionLevel.Full);
        try
        {
            wave.Play();
            Advance(clock, 0.05);
            wave.IsPlaying.ShouldBeTrue();

            wave.Variant = WaveTextVariant.Bounce;
            Dispatcher.UIThread.RunJobs();
            wave.IsPlaying.ShouldBeFalse();
            wave.LetterState(0).Y.ShouldBe(0);

            wave.Play();
            Advance(clock, 0.05);
            wave.IsPlaying.ShouldBeTrue();

            wave.Text = "Go \U0001F680";
            Dispatcher.UIThread.RunJobs();
            wave.UpdateLayout();
            wave.IsPlaying.ShouldBeFalse();
            wave.LetterCount.ShouldBe(3);
            wave.LetterText(0).ShouldBe("G");
            wave.LetterText(1).ShouldBe("o");
            wave.LetterText(2).ShouldBe("\U0001F680");
        }
        finally
        {
            window.Close();
        }
    }
}
