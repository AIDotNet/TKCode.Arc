using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using static TKCode.Arc.Tests.Buttons.ButtonsTestSupport;

namespace TKCode.Arc.Tests.Buttons;

public class ThemeSwitcherTests
{
    private static Button InnerButton(ThemeSwitcher switcher) => Part<Button>(switcher, ThemeSwitcher.ButtonPart);

    [AvaloniaFact]
    public void Defaults_To_A_Small_Secondary_Button_Naming_The_Next_Theme()
    {
        var switcher = new ThemeSwitcher();
        var window = TestHelpers.Show(switcher);
        try
        {
            var button = InnerButton(switcher);
            button.Variant.ShouldBe(ButtonVariant.Secondary);
            button.Size.ShouldBe(ControlSize.Small);
            button.Bounds.Height.ShouldBe(36, 0.5);
            switcher.Variant.ShouldBe(ThemeSwitcherVariant.Reveal);
            switcher.EffectiveAppearance.ShouldBe(ThemeSwitcherAppearance.Light);
            AutomationProperties.GetName(button).ShouldBe("Switch to dark mode");
            Part<TextBlock>(switcher, "PART_Text").Text.ShouldBe("Switch theme");
            var toggle = Peer(button).GetProvider<IToggleProvider>();
            toggle.ShouldNotBeNull();
            toggle!.ToggleState.ShouldBe(ToggleState.Off);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Icon_Only_Is_A_38px_Square()
    {
        var switcher = new ThemeSwitcher { IsIconOnly = true, Appearance = ThemeSwitcherAppearance.Dark };
        var window = TestHelpers.Show(switcher);
        try
        {
            var button = InnerButton(switcher);
            button.Bounds.Width.ShouldBe(38, 0.5);
            button.Bounds.Height.ShouldBe(38, 0.5);
            Part<TextBlock>(switcher, "PART_Text").IsVisible.ShouldBeFalse();
            switcher.Classes.ShouldContain(":dark");
            AutomationProperties.GetName(button).ShouldBe("Switch to light mode");
            Peer(button).GetProvider<IToggleProvider>()!.ToggleState.ShouldBe(ToggleState.On);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_Handled_Request_Leaves_The_Theme_To_The_App()
    {
        ThemeSwitcherChangeRequestedEventArgs? request = null;
        var switcher = new ThemeSwitcher { Appearance = ThemeSwitcherAppearance.Light, Variant = ThemeSwitcherVariant.Split };
        switcher.ThemeChangeRequested += (_, e) =>
        {
            request = e;
            e.Handled = true;
        };
        var window = TestHelpers.Show(switcher);
        try
        {
            InnerButton(switcher).Focus();
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            request.ShouldNotBeNull();
            request!.Next.ShouldBe(ThemeSwitcherAppearance.Dark);
            request.Variant.ShouldBe(ThemeSwitcherVariant.Split);
            request.Trigger.ShouldBe(InnerButton(switcher));
            request.Origin.X.ShouldBeGreaterThan(0);
            switcher.Appearance.ShouldBe(ThemeSwitcherAppearance.Light);
            window.ActualThemeVariant.ShouldBe(ThemeVariant.Light);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task An_Unhandled_Request_Switches_The_App_Through_The_Theme_Manager()
    {
        var switcher = new ThemeSwitcher();
        var window = TestHelpers.Show(switcher);
        try
        {
            InnerButton(switcher).Focus();
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            for (var i = 0; i < 200 && switcher.ActualThemeVariant != ThemeVariant.Dark; i++)
            {
                await Task.Delay(10);
                Dispatcher.UIThread.RunJobs();
            }
            switcher.ActualThemeVariant.ShouldBe(ThemeVariant.Dark);
            switcher.EffectiveAppearance.ShouldBe(ThemeSwitcherAppearance.Dark);
            AutomationProperties.GetName(InnerButton(switcher)).ShouldBe("Switch to light mode");
        }
        finally
        {
            window.Close();
            await TestHelpers.ApplyAsync(null);
        }
    }

    [AvaloniaTheory]
    [InlineData(1.0, 320, 200)]
    [InlineData(2.0, 640, 400)]
    [InlineData(1.5, 480, 300)]
    public void The_Snapshot_Draws_The_Whole_Bitmap_On_Scaled_Displays(double scaling, int pixelWidth, int pixelHeight)
    {
        // The snapshot is taken at the top level's render scaling, so its DIP size (320x200) is smaller than its pixel
        // size on a scaled display; the draw source must be the pixels or only the top-left part of the window shows.
        using var bitmap = new RenderTargetBitmap(new PixelSize(pixelWidth, pixelHeight), new Vector(96 * scaling, 96 * scaling));
        bitmap.Size.ShouldBe(new Size(320, 200));
        var source = ThemeSwitcherSnapshot.SourceRect(bitmap);
        source.ShouldBe(new Rect(0, 0, pixelWidth, pixelHeight));
    }

    [AvaloniaFact]
    public void The_Reveal_Runs_In_A_Plain_Window()
    {
        // No layer manager of the test's own: the overlay layer comes from Arc's base Window theme.
        var trigger = new Border { Width = 40, Height = 20 };
        var window = new Window { Content = trigger, Width = 400, Height = 300 };
        Motion.ArcMotion.SetLevel(window, Motion.ArcMotionLevel.Full);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var layer = Avalonia.Controls.Primitives.OverlayLayer.GetOverlayLayer(trigger);
            layer.ShouldNotBeNull();
            var snapshotShown = false;
            var run = ThemeSwitcherTransition.RunAsync(trigger, ThemeSwitcherVariant.Reveal, () =>
            {
                snapshotShown = layer.Children.OfType<ThemeSwitcherSnapshot>().Any();
                return Task.CompletedTask;
            });
            snapshotShown.ShouldBeTrue();
            TestHelpers.PumpUntil(() => run.IsCompleted).ShouldBeTrue();
            layer.Children.OfType<ThemeSwitcherSnapshot>().ShouldBeEmpty();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(ThemeSwitcherVariant.Reveal)]
    [InlineData(ThemeSwitcherVariant.Eclipse)]
    [InlineData(ThemeSwitcherVariant.Split)]
    [InlineData(ThemeSwitcherVariant.Rise)]
    public void The_Snapshot_Covers_The_Window_While_The_Theme_Applies(ThemeSwitcherVariant variant)
    {
        // Issue #74: with an empty clip until the reveal started, the new theme showed before the old one came back.
        var trigger = new Border { Width = 40, Height = 20 };
        var window = new Window { Content = trigger, Width = 400, Height = 300 };
        Motion.ArcMotion.SetLevel(window, Motion.ArcMotionLevel.Full);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var layer = Avalonia.Controls.Primitives.OverlayLayer.GetOverlayLayer(trigger);
            layer.ShouldNotBeNull();
            Rect? drawn = null;
            var run = ThemeSwitcherTransition.RunAsync(trigger, variant, () =>
            {
                drawn = layer.Children.OfType<ThemeSwitcherSnapshot>().Single().DrawnArea;
                return Task.CompletedTask;
            });
            drawn.ShouldBe(new Rect(layer.Bounds.Size));
            TestHelpers.PumpUntil(() => run.IsCompleted).ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Theme_Change_Keeps_The_Rest_Of_The_Theme_And_Toggles_Dark()
    {
        var host = new Border();
        var window = TestHelpers.Show(host);
        try
        {
            await TestHelpers.ApplyAsync(t => t.Accent(ArcAccentPreset.Violet).Token("RadiusControl", "3"));
            await ThemeSwitcherThemeApplier.ApplyAsync(host, dark: true);
            ArcTheme.State.Appearance.ShouldBe(ArcAppearance.Dark);
            ArcTheme.State.Accent.ShouldBe(ArcPalette.GetSeed(ArcAccentPreset.Violet));
            ArcTheme.State.TokenOverrides[ArcThemeState.GlobalIdentity]["RadiusControl"].ShouldBe("3");
            host.ActualThemeVariant.ShouldBe(Avalonia.Styling.ThemeVariant.Dark);

            await ThemeSwitcherThemeApplier.ApplyAsync(host, dark: false);
            ArcTheme.State.Appearance.ShouldBe(ArcAppearance.Light);
            ArcTheme.State.Accent.ShouldBe(ArcPalette.GetSeed(ArcAccentPreset.Violet));
        }
        finally
        {
            window.Close();
            await TestHelpers.ApplyAsync(null);
        }
    }

    [AvaloniaTheory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    public void CaptureSnapshot_Keeps_96_Dpi_At_Physical_Pixel_Size_On_Scaled_Displays(double scaling)
    {
        // Issue #232: non-96 DPI RenderTargetBitmap triggers Avalonia.Skia's _postTransform double-scaling after
        // RestoreCanvas() (e.g. BoxShadow on the hovered button). CaptureSnapshot keeps 96 DPI and scales via VisualBrush.
        var switcher = new ThemeSwitcher();
        var window = TestHelpers.Show(switcher);
        window.Width = 401;
        window.Height = 300;
        window.UpdateLayout();
        try
        {
            using var snapshot = ThemeSwitcherTransition.CaptureSnapshot(window, scaling, out var sourceRect);
            snapshot.Dpi.ShouldBe(new Vector(96, 96));
            snapshot.PixelSize.Width.ShouldBe((int)Math.Ceiling(window.Bounds.Width * scaling));
            snapshot.PixelSize.Height.ShouldBe((int)Math.Ceiling(window.Bounds.Height * scaling));
            sourceRect.X.ShouldBe(0);
            sourceRect.Y.ShouldBe(0);
            sourceRect.Width.ShouldBe(window.Bounds.Width * scaling, 0.01);
            sourceRect.Height.ShouldBe(window.Bounds.Height * scaling, 0.01);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task ThemeSwitcher_Refreshes_Open_Dialog_Backdrop_Before_Reveal_And_Sits_Above_Modal()
    {
        // Issue #266: when switching theme via ThemeSwitcherTransition while a Dialog is open, the blurred backdrop
        // must be recaptured in the new theme before the reveal starts, and the transition snapshot must sit above
        // any open modal host on the overlay layer.
        var trigger = new Border { Width = 40, Height = 20 };
        var dialog = new Dialog { Title = "Confirm", Content = new TextBlock { Text = "Body" } };
        var window = new Window { Content = new StackPanel { Children = { trigger, dialog } }, Width = 400, Height = 300 };
        Motion.ArcMotion.SetLevel(window, Motion.ArcMotionLevel.Full);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            dialog.IsOpen = true;
            TestHelpers.PumpUntil(() => dialog.Presence?.State == TKCode.Arc.Primitives.ModalState.Open).ShouldBeTrue();
            var layer = (Panel)dialog.Presence!.Host.GetVisualParent()!;
            var before = layer.Children.OfType<TKCode.Arc.Primitives.ModalBackdrop>().Single();

            var snapshotAboveModal = false;
            var replacedBeforeSnapshotRemoved = false;
            var run = ThemeSwitcherTransition.RunAsync(trigger, ThemeSwitcherVariant.Reveal, async () =>
            {
                var snapshot = layer.Children.OfType<ThemeSwitcherSnapshot>().Single();
                snapshotAboveModal = snapshot.ZIndex > dialog.Presence.Host.ZIndex;
                await ThemeSwitcherThemeApplier.ApplyAsync(trigger, dark: true);
            });
            TestHelpers.PumpUntil(() =>
            {
                if (layer.Children.OfType<ThemeSwitcherSnapshot>().Any()
                    && layer.Children.OfType<TKCode.Arc.Primitives.ModalBackdrop>().FirstOrDefault() is { } current
                    && !ReferenceEquals(current, before))
                {
                    replacedBeforeSnapshotRemoved = true;
                }
                return run.IsCompleted;
            }).ShouldBeTrue();
            await run;

            snapshotAboveModal.ShouldBeTrue();
            replacedBeforeSnapshotRemoved.ShouldBeTrue();
            var after = layer.Children.OfType<TKCode.Arc.Primitives.ModalBackdrop>().Single();
            after.ShouldNotBeSameAs(before);
            after.Opacity.ShouldBe(1, 0.01);

            dialog.IsOpen = false;
            TestHelpers.PumpUntil(() => dialog.Presence.State == TKCode.Arc.Primitives.ModalState.Closed).ShouldBeTrue();
        }
        finally
        {
            window.Close();
            await TestHelpers.ApplyAsync(null);
        }
    }

    [AvaloniaFact]
    public async Task ThemeSwitcher_In_ArcWindow_TitleBar_Updates_Open_Dialog_Backdrop_With_Custom_Apply()
    {
        // Issue #266: ThemeSwitcher in ArcWindow.TitleBar remains interactive while a Dialog is open in
        // PART_ContentOverlayHost. Even with a custom apply callback that mutates window background directly,
        // the backdrop must be refreshed before the reveal starts.
        var switcher = new ThemeSwitcher { IsIconOnly = true };
        var dialog = new Dialog { Title = "Details", Content = new TextBlock { Text = "Body" } };
        var window = new ArcWindow
        {
            Width = 520,
            Height = 360,
            TitleBar = new TitleBar { RightContent = switcher },
            Content = new StackPanel { Children = { new TextBlock { Text = "Page" }, dialog } }
        };
        Motion.ArcMotion.SetLevel(window, Motion.ArcMotionLevel.Full);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            dialog.IsOpen = true;
            TestHelpers.PumpUntil(() => dialog.Presence?.State == TKCode.Arc.Primitives.ModalState.Open).ShouldBeTrue();
            var layer = (Panel)dialog.Presence!.Host.GetVisualParent()!;
            var before = layer.Children.OfType<TKCode.Arc.Primitives.ModalBackdrop>().Single();

            var customBrush = Avalonia.Media.Brushes.MidnightBlue;
            var run = ThemeSwitcherTransition.RunAsync(switcher, ThemeSwitcherVariant.Reveal, () =>
            {
                window.Background = customBrush;
                return Task.CompletedTask;
            });
            TestHelpers.PumpUntil(() => run.IsCompleted).ShouldBeTrue();
            await run;

            var after = layer.Children.OfType<TKCode.Arc.Primitives.ModalBackdrop>().Single();
            after.ShouldNotBeSameAs(before);
            after.BackdropFills.ShouldContain(customBrush);

            dialog.IsOpen = false;
            TestHelpers.PumpUntil(() => dialog.Presence.State == TKCode.Arc.Primitives.ModalState.Closed).ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }
}
