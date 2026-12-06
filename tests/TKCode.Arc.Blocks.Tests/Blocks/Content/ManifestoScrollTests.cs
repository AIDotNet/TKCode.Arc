using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Shouldly;
using TKCode.Arc.Motion;

namespace TKCode.Arc.Tests.Blocks.Content;

public class ManifestoScrollTests
{
    private static Window Show(
        Control control,
        double width = 1040,
        double height = 760,
        ArcMotionLevel level = ArcMotionLevel.Off)
    {
        var window = TestHelpers.Show(control, level);
        window.Width = width;
        window.Height = height;
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static void Press(Window window, PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Defaults_Load_Sample_Manifesto_Author_And_Signature()
    {
        var manifesto = new ManifestoScroll();
        var window = Show(manifesto);
        try
        {
            manifesto.EffectiveSentences.Count.ShouldBe(4);
            manifesto.WordCount.ShouldBeGreaterThan(20);
            manifesto.Progress.ShouldBe(0.0);
            manifesto.ActiveSentenceIndex.ShouldBe(0);
            manifesto.LockedSentenceCount.ShouldBe(0);
            manifesto.IsSignatureComplete.ShouldBeFalse();
            manifesto.TracksScroll.ShouldBeTrue();
            manifesto.ShowProgressRail.ShouldBeTrue();
            manifesto.Label.ShouldBe("Manifesto");
            manifesto.AuthorName.ShouldNotBeNullOrWhiteSpace();
            manifesto.AuthorRole.ShouldNotBeNullOrWhiteSpace();
            manifesto.SignaturePathLength.ShouldBeGreaterThan(50.0);
            manifesto.Bounds.Width.ShouldBeGreaterThan(0);
            manifesto.Bounds.Height.ShouldBeGreaterThan(0);
            AutomationProperties.GetName(manifesto).ShouldNotBeNull().ShouldContain("Manifesto");
            AutomationProperties.GetHelpText(manifesto).ShouldNotBeNull().ShouldContain("Signed,");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Emphasis_Parsing_Supports_Asterisks_Highlight_And_EmphasisWords()
    {
        var manifesto = new ManifestoScroll
        {
            Sentences =
            [
                new ManifestoSentence("We build for people who *ship fast.*"),
                new ManifestoSentence("Small teams build sharper tools.", highlight: "sharper tools"),
                new ManifestoSentence("Clarity beats noise every time.")
                {
                    EmphasisWords = ["Clarity", "time"]
                }
            ]
        };

        var window = Show(manifesto);
        try
        {
            manifesto.EffectiveSentences.Count.ShouldBe(3);

            var s0 = manifesto.GetSentenceWords(0);
            s0.ShouldBe(["We", "build", "for", "people", "who", "ship", "fast."]);
            manifesto.IsWordEmphasized(0, 4).ShouldBeFalse();
            manifesto.IsWordEmphasized(0, 5).ShouldBeTrue();
            manifesto.IsWordEmphasized(0, 6).ShouldBeTrue();

            var s1 = manifesto.GetSentenceWords(1);
            s1.ShouldBe(["Small", "teams", "build", "sharper", "tools", "."]);
            manifesto.IsWordEmphasized(1, 2).ShouldBeFalse();
            manifesto.IsWordEmphasized(1, 3).ShouldBeTrue();
            manifesto.IsWordEmphasized(1, 4).ShouldBeTrue();
            manifesto.IsWordEmphasized(1, 5).ShouldBeFalse();

            var s2 = manifesto.GetSentenceWords(2);
            s2.ShouldBe(["Clarity", "beats", "noise", "every", "time."]);
            manifesto.IsWordEmphasized(2, 0).ShouldBeTrue();
            manifesto.IsWordEmphasized(2, 1).ShouldBeFalse();
            manifesto.IsWordEmphasized(2, 4).ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Hidden_Sentences_And_Empty_List_Are_Handled_Cleanly()
    {
        var manifesto = new ManifestoScroll
        {
            Sentences =
            [
                new ManifestoSentence("First visible sentence."),
                new ManifestoSentence("Hidden middle sentence.") { IsVisible = false },
                new ManifestoSentence("Second visible sentence.")
            ]
        };

        var window = Show(manifesto);
        try
        {
            manifesto.EffectiveSentences.Count.ShouldBe(2);
            manifesto.EffectiveSentences[0].Text.ShouldBe("First visible sentence.");
            manifesto.EffectiveSentences[1].Text.ShouldBe("Second visible sentence.");
            manifesto.ActiveSentenceIndex.ShouldBe(0);

            manifesto.Sentences = [];
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();

            manifesto.EffectiveSentences.ShouldBeEmpty();
            manifesto.ActiveSentenceIndex.ShouldBe(-1);
            manifesto.LockedSentenceCount.ShouldBe(0);
            manifesto.IsSignatureComplete.ShouldBeFalse();
            manifesto.JumpToSentence(0);
            manifesto.ActiveSentenceIndex.ShouldBe(-1);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Progress_Scrubbing_Advances_ActiveSentence_Locks_Sentences_And_Completes_Signature()
    {
        var manifesto = new ManifestoScroll();
        var sentenceEvents = new List<ManifestoSentenceChangedEventArgs>();
        var signatureEvents = new List<ManifestoSignatureCompletedEventArgs>();
        manifesto.ActiveSentenceChanged += (_, e) => sentenceEvents.Add(e);
        manifesto.SignatureCompleted += (_, e) => signatureEvents.Add(e);

        var window = Show(manifesto);
        try
        {
            manifesto.Progress = 0.30;
            Dispatcher.UIThread.RunJobs();
            manifesto.ActiveSentenceIndex.ShouldBeGreaterThan(0);
            manifesto.LockedSentenceCount.ShouldBeGreaterThan(0);
            manifesto.IsSignatureComplete.ShouldBeFalse();
            manifesto.SignatureDrawProgress.ShouldBe(0.0);

            manifesto.Progress = 0.85;
            Dispatcher.UIThread.RunJobs();
            manifesto.LockedSentenceCount.ShouldBe(4);
            manifesto.SignatureDrawProgress.ShouldBeGreaterThan(0.2);
            manifesto.SignatureDrawProgress.ShouldBeLessThan(0.95);
            manifesto.IsSignatureComplete.ShouldBeFalse();

            manifesto.Progress = 1.0;
            Dispatcher.UIThread.RunJobs();
            manifesto.ActiveSentenceIndex.ShouldBe(3);
            manifesto.LockedSentenceCount.ShouldBe(4);
            manifesto.SignatureDrawProgress.ShouldBe(1.0);
            manifesto.IsSignatureComplete.ShouldBeTrue();
            manifesto.Classes.Contains(ManifestoScroll.CompletePseudoClass).ShouldBeTrue();

            sentenceEvents.ShouldNotBeEmpty();
            sentenceEvents[^1].NewIndex.ShouldBe(3);
            sentenceEvents[^1].Sentence.ShouldBe(manifesto.EffectiveSentences[3]);
            signatureEvents.Count.ShouldBe(1);
            signatureEvents[0].AuthorName.ShouldBe(manifesto.AuthorName);
            signatureEvents[0].AuthorRole.ShouldBe(manifesto.AuthorRole);

            // Re-affirming completed progress must not emit duplicate SignatureCompleted events.
            manifesto.Progress = 0.99;
            manifesto.Progress = 1.0;
            Dispatcher.UIThread.RunJobs();
            signatureEvents.Count.ShouldBe(1);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Scrubbing_Backwards_Unlocks_Sentences_And_Resets_Signature_Completion()
    {
        var manifesto = new ManifestoScroll();
        var window = Show(manifesto);
        try
        {
            manifesto.Progress = 1.0;
            Dispatcher.UIThread.RunJobs();
            manifesto.IsSignatureComplete.ShouldBeTrue();
            manifesto.LockedSentenceCount.ShouldBe(4);

            manifesto.Progress = 0.10;
            Dispatcher.UIThread.RunJobs();
            manifesto.IsSignatureComplete.ShouldBeFalse();
            manifesto.Classes.Contains(ManifestoScroll.CompletePseudoClass).ShouldBeFalse();
            manifesto.ActiveSentenceIndex.ShouldBe(0);
            manifesto.LockedSentenceCount.ShouldBe(0);
            manifesto.SignatureDrawProgress.ShouldBe(0.0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void JumpToSentence_And_Replay_Control_Reading_State()
    {
        var manifesto = new ManifestoScroll();
        var window = Show(manifesto);
        try
        {
            manifesto.JumpToSentence(2);
            Dispatcher.UIThread.RunJobs();
            manifesto.ActiveSentenceIndex.ShouldBe(2);
            manifesto.LockedSentenceCount.ShouldBe(2);
            manifesto.IsSignatureComplete.ShouldBeFalse();

            // Out-of-range indices clamp cleanly.
            manifesto.JumpToSentence(99);
            Dispatcher.UIThread.RunJobs();
            manifesto.ActiveSentenceIndex.ShouldBe(3);

            manifesto.JumpToSentence(-5);
            Dispatcher.UIThread.RunJobs();
            manifesto.ActiveSentenceIndex.ShouldBe(0);

            manifesto.Progress = 1.0;
            Dispatcher.UIThread.RunJobs();
            manifesto.IsSignatureComplete.ShouldBeTrue();

            manifesto.Replay();
            Dispatcher.UIThread.RunJobs();
            manifesto.Progress.ShouldBe(0.0);
            manifesto.DisplayProgress.ShouldBe(0.0);
            manifesto.ActiveSentenceIndex.ShouldBe(0);
            manifesto.LockedSentenceCount.ShouldBe(0);
            manifesto.IsSignatureComplete.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Ancestor_ScrollViewer_Drives_Progress_And_Pins_Tall_Stage()
    {
        var manifesto = new ManifestoScroll { Height = 2000 };
        var viewer = new ScrollViewer { Content = manifesto };
        var window = Show(viewer, width: 1000, height: 600);
        try
        {
            manifesto.Progress.ShouldBe(0.0, 0.01);
            manifesto.PinOffsetY.ShouldBe(0.0, 0.5);

            viewer.Offset = new Vector(0, 700);
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();

            manifesto.Progress.ShouldBe(0.5, 0.05);
            manifesto.PinOffsetY.ShouldBeGreaterThan(500.0);
            manifesto.ActiveSentenceIndex.ShouldBeGreaterThan(0);

            viewer.Offset = new Vector(0, 1400);
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();

            manifesto.Progress.ShouldBe(1.0, 0.02);
            manifesto.IsSignatureComplete.ShouldBeTrue();
            manifesto.LockedSentenceCount.ShouldBe(4);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void TracksScroll_False_Ignores_Ancestor_ScrollViewer()
    {
        var manifesto = new ManifestoScroll { Height = 2000, TracksScroll = false, Progress = 0.25 };
        var viewer = new ScrollViewer { Content = manifesto };
        var window = Show(viewer, width: 1000, height: 600);
        try
        {
            viewer.Offset = new Vector(0, 1200);
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();

            manifesto.Progress.ShouldBe(0.25, 0.001);
            manifesto.PinOffsetY.ShouldBe(0.0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Keyboard_Navigation_Steps_Through_Sentences_And_Shows_Focus_Ring()
    {
        var manifesto = new ManifestoScroll();
        var window = Show(manifesto);
        try
        {
            manifesto.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            TestHelpers.IsFocusRingVisible(manifesto).ShouldBeTrue();

            Press(window, PhysicalKey.ArrowDown);
            manifesto.ActiveSentenceIndex.ShouldBe(1);

            Press(window, PhysicalKey.PageDown);
            manifesto.ActiveSentenceIndex.ShouldBe(2);

            Press(window, PhysicalKey.Space);
            manifesto.ActiveSentenceIndex.ShouldBe(3);

            // Pressing Down on the final sentence completes the signature.
            Press(window, PhysicalKey.ArrowDown);
            manifesto.Progress.ShouldBe(1.0);
            manifesto.IsSignatureComplete.ShouldBeTrue();

            Press(window, PhysicalKey.ArrowUp);
            manifesto.ActiveSentenceIndex.ShouldBe(2);
            manifesto.IsSignatureComplete.ShouldBeFalse();

            Press(window, PhysicalKey.PageUp);
            manifesto.ActiveSentenceIndex.ShouldBe(1);

            Press(window, PhysicalKey.End);
            manifesto.Progress.ShouldBe(1.0);
            manifesto.IsSignatureComplete.ShouldBeTrue();

            Press(window, PhysicalKey.Home);
            manifesto.Progress.ShouldBe(0.0);
            manifesto.ActiveSentenceIndex.ShouldBe(0);
            manifesto.IsSignatureComplete.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Narrow_Width_Activates_Compact_Mode_And_Scales_Typography()
    {
        var manifesto = new ManifestoScroll();
        var window = Show(manifesto, width: 1100, height: 760);
        try
        {
            manifesto.Classes.Contains(ManifestoScroll.CompactPseudoClass).ShouldBeFalse();
            var wideFontSize = manifesto.ComputedDisplayFontSize;

            window.Width = 480;
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();

            manifesto.Classes.Contains(ManifestoScroll.CompactPseudoClass).ShouldBeTrue();
            manifesto.ComputedDisplayFontSize.ShouldBeLessThan(wideFontSize);

            manifesto.ShowProgressRail = false;
            Dispatcher.UIThread.RunJobs();
            manifesto.Classes.Contains(ManifestoScroll.NoRailPseudoClass).ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Full_Motion_Smoothly_Springs_Progress_And_Lock_Press_While_Reduced_And_Off_Snap_Immediately()
    {
        var full = new ManifestoScroll();
        var fullWindow = Show(full, level: ArcMotionLevel.Full);
        try
        {
            // At Full motion, unrevealed words start with subtle vertical rise and editorial tilt.
            var initialWord = full.GetWordVisualState(1, 0);
            initialWord.OffsetY.ShouldBeGreaterThan(0.0);
            Math.Abs(initialWord.TiltDegrees).ShouldBeGreaterThan(0.0);

            // Setting Progress starts the LiveLoop spring instead of jumping instantaneously.
            full.Progress = 1.0;
            full.DisplayProgress.ShouldBeLessThan(0.1);
            full.IsLoopRunning.ShouldBeTrue();

            var sawIntermediate = false;
            var sawLockPress = false;
            for (var frame = 0; frame < 180; frame++)
            {
                var running = full.AdvanceMotion(1.0 / 60.0);
                if (full.DisplayProgress > 0.15 && full.DisplayProgress < 0.85)
                {
                    sawIntermediate = true;
                }
                var firstSentenceWord = full.GetWordVisualState(0, 0);
                if (firstSentenceWord.IsLocked && firstSentenceWord.PressScale < 0.995)
                {
                    sawLockPress = true;
                }
                if (!running)
                {
                    break;
                }
            }

            sawIntermediate.ShouldBeTrue();
            sawLockPress.ShouldBeTrue();
            full.DisplayProgress.ShouldBe(1.0, 0.001);
            full.IsSignatureComplete.ShouldBeTrue();
            full.IsLoopRunning.ShouldBeFalse();
        }
        finally
        {
            fullWindow.Close();
        }

        // Reduced motion removes offsets, tilts, lock press and scroll lag immediately.
        var reduced = new ManifestoScroll();
        var reducedWindow = Show(reduced, level: ArcMotionLevel.Reduced);
        try
        {
            var wordAtStart = reduced.GetWordVisualState(1, 0);
            wordAtStart.OffsetY.ShouldBe(0.0);
            wordAtStart.TiltDegrees.ShouldBe(0.0);
            wordAtStart.PressScale.ShouldBe(1.0);

            reduced.Progress = 1.0;
            reduced.DisplayProgress.ShouldBe(1.0);
            reduced.IsSignatureComplete.ShouldBeTrue();
            reduced.IsLoopRunning.ShouldBeFalse();

            var lockedWord = reduced.GetWordVisualState(0, 0);
            lockedWord.IsLocked.ShouldBeTrue();
            lockedWord.LockSettle.ShouldBe(1.0);
            lockedWord.PressScale.ShouldBe(1.0);
        }
        finally
        {
            reducedWindow.Close();
        }
    }

    [AvaloniaFact]
    public void Invalid_SignaturePath_Fails_Safely_Without_Throwing()
    {
        var manifesto = new ManifestoScroll
        {
            SignaturePath = "NOT_A_VALID_SVG_PATH $$$",
            Progress = 1.0
        };
        var window = Show(manifesto);
        try
        {
            manifesto.SignaturePathLength.ShouldBe(0.0);
            manifesto.LockedSentenceCount.ShouldBe(4);
            manifesto.Bounds.Width.ShouldBeGreaterThan(0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Observable_Sentences_Collection_Updates_Manifesto_And_Collects_Without_Leaks()
    {
        var sentences = new ObservableCollection<ManifestoSentence>
        {
            new("One *sharp* sentence.")
        };

        ComponentDeepProbe.VerifyCollected(
            () => new ManifestoScroll { Sentences = sentences },
            manifesto =>
            {
                manifesto.EffectiveSentences.Count.ShouldBe(1);
                sentences.Add(new ManifestoSentence("A second *clear* sentence."));
                Dispatcher.UIThread.RunJobs();
                manifesto.EffectiveSentences.Count.ShouldBe(2);
                manifesto.Progress = 1.0;
                Dispatcher.UIThread.RunJobs();
                manifesto.IsSignatureComplete.ShouldBeTrue();
            });

        // Keep the external collection alive past VerifyCollected to prove no subscription leaked.
        sentences.Count.ShouldBe(2);
    }

    [AvaloniaFact]
    public async Task Lifecycle_And_Theme_Switching_Maintain_Finite_Bounds()
    {
        await ComponentDeepProbe.VerifyLifecycleAndThemeAsync(
            () => new ManifestoScroll(),
            control =>
            {
                var manifesto = (ManifestoScroll)control;
                manifesto.Progress = 0.45;
                manifesto.Progress = 1.0;
            });
    }
}
