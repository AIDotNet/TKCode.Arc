using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace TKCode.Arc.Tests.Overlays;

public class ModalPresenceTests
{
    [AvaloniaFact]
    public void Exit_Plays_Before_Removal_And_A_Reopen_Reverses_Mid_Exit()
    {
        var anchor = new Border();
        var window = TestHelpers.Show(anchor, ArcMotionLevel.Full);
        var clock = new ManualFrameClock();
        using var _ = clock.Install();
        try
        {
            var panel = new Border { Width = 200, Height = 100, Background = Avalonia.Media.Brushes.White };
            var modal = new ModalPresence(panel, anchor) { Entrance = ModalEntrance.Rise };
            modal.Open().ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            modal.State.ShouldBe(ModalState.Opening);
            modal.Host.Scrim.Opacity.ShouldBe(0, 0.01);
            clock.Advance(TimeSpan.FromSeconds(1));
            Dispatcher.UIThread.RunJobs();
            modal.State.ShouldBe(ModalState.Open);
            modal.Host.Scrim.Opacity.ShouldBe(1, 0.001);

            modal.Close();
            modal.State.ShouldBe(ModalState.Closing);
            modal.Host.IsHitTestVisible.ShouldBeFalse();
            clock.Advance(TimeSpan.FromMilliseconds(64));
            Dispatcher.UIThread.RunJobs();
            modal.Host.GetVisualParent().ShouldNotBeNull();
            var midExit = modal.Host.PanelHost.Opacity;
            midExit.ShouldBeGreaterThan(0);
            midExit.ShouldBeLessThan(1);

            modal.Open().ShouldBeTrue();
            modal.State.ShouldBe(ModalState.Opening);
            modal.Host.IsHitTestVisible.ShouldBeTrue();
            clock.Advance(TimeSpan.FromSeconds(1));
            Dispatcher.UIThread.RunJobs();
            modal.State.ShouldBe(ModalState.Open);
            modal.Host.PanelHost.Opacity.ShouldBe(1, 0.001);

            var closed = 0;
            modal.Closed += (_, _) => closed++;
            modal.Close();
            clock.Advance(TimeSpan.FromSeconds(1));
            Dispatcher.UIThread.RunJobs();
            modal.State.ShouldBe(ModalState.Closed);
            modal.Host.GetVisualParent().ShouldBeNull();
            closed.ShouldBe(1);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Backdrop_Blur_Follows_The_Scrim_And_Respects_Reduce_Transparency()
    {
        var anchor = new Border();
        // A plain window: the blur goes on the content of its layer manager (Arc's base Window theme), under the overlay.
        var window = new Window { Content = anchor, Width = 400, Height = 300 };
        ArcMotion.SetLevel(window, ArcMotionLevel.Off);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var modal = new ModalPresence(new Border { Width = 100, Height = 100 }, anchor) { BackdropBlur = 7 };
            modal.Open();
            Dispatcher.UIThread.RunJobs();
            var layers = window.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.VisualLayerManager>().Single(m => m.Name == "PART_VisualLayerManager");
            layers.Child!.GetVisualDescendants().ShouldContain(anchor);
            // A blurred snapshot at the bottom of the modal's layer, not an Effect on the content.
            layers.Child!.Effect.ShouldBeNull();
            var layer = (Panel)modal.Host.GetVisualParent()!;
            var backdrop = layer.Children[0].ShouldBeOfType<ModalBackdrop>();
            backdrop.Radius.ShouldBe(7, 0.01);
            backdrop.Opacity.ShouldBe(1, 0.01);
            backdrop.IsHitTestVisible.ShouldBeFalse();
            backdrop.ContentSize.ShouldBe(layers.Child.Bounds.Size);
            modal.Close();
            Dispatcher.UIThread.RunJobs();
            layer.Children.OfType<ModalBackdrop>().ShouldBeEmpty();
            layers.Child.Effect.ShouldBeNull();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Backdrop_Is_Taken_Again_When_The_Content_Is_Resized()
    {
        var anchor = new Border();
        var window = new Window { Content = anchor, Width = 400, Height = 300 };
        ArcMotion.SetLevel(window, ArcMotionLevel.Off);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var modal = new ModalPresence(new Border { Width = 100, Height = 100 }, anchor) { BackdropBlur = 7 };
            modal.Open();
            Dispatcher.UIThread.RunJobs();
            var layer = (Panel)modal.Host.GetVisualParent()!;
            var first = layer.Children.OfType<ModalBackdrop>().Single();
            first.ContentSize.Width.ShouldBe(400, 0.5);

            window.Width = 500;
            Dispatcher.UIThread.RunJobs();
            var second = layer.Children.OfType<ModalBackdrop>().Single();
            second.ShouldNotBeSameAs(first);
            second.ContentSize.Width.ShouldBe(500, 0.5);
            second.Width.ShouldBe(500, 0.5);

            modal.Close();
            Dispatcher.UIThread.RunJobs();
            layer.Children.OfType<ModalBackdrop>().ShouldBeEmpty();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Stacked_Modals_Share_One_Backdrop_Blurred_By_The_Strongest()
    {
        var anchor = new Border();
        var window = new Window { Content = anchor, Width = 400, Height = 300 };
        ArcMotion.SetLevel(window, ArcMotionLevel.Off);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var drawer = new ModalPresence(new Border { Width = 100, Height = 100 }, anchor) { BackdropBlur = 4 };
            drawer.Open();
            Dispatcher.UIThread.RunJobs();
            var layer = (Panel)drawer.Host.GetVisualParent()!;
            layer.Children.OfType<ModalBackdrop>().Single().Radius.ShouldBe(4, 0.01);

            var dialog = new ModalPresence(new Border { Width = 50, Height = 50 }, anchor) { BackdropBlur = 7 };
            dialog.Open();
            Dispatcher.UIThread.RunJobs();
            var backdrop = layer.Children.OfType<ModalBackdrop>().Single();
            backdrop.Radius.ShouldBe(7, 0.01);
            layer.Children[0].ShouldBeSameAs(backdrop);

            dialog.Close();
            Dispatcher.UIThread.RunJobs();
            // Still blurred for the drawer: 4 of the 7 the snapshot was blurred with.
            layer.Children.OfType<ModalBackdrop>().Single().Opacity.ShouldBe(4.0 / 7, 0.01);

            drawer.Close();
            Dispatcher.UIThread.RunJobs();
            layer.Children.OfType<ModalBackdrop>().ShouldBeEmpty();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void An_Overlay_Host_Bounds_The_Modal_And_Skips_The_Backdrop_Blur()
    {
        var anchor = new Border();
        var sibling = new TextBlock { Text = "Stage" };
        var host = new ArcOverlayHost { Width = 300, Height = 200, Children = { sibling, anchor } };
        var window = TestHelpers.Show(new StackPanel { Children = { host } });
        try
        {
            ArcOverlayHost.FindHost(anchor).ShouldBe(host);
            ArcOverlayLayer.Find(anchor).ShouldBe(host.Layer);
            ArcOverlayLayer.Find(host).ShouldBe(OverlayLayer.GetOverlayLayer(host));
            host.GetVisualChildren().Last().ShouldBe(host.Layer);

            var modal = new ModalPresence(new Border { Width = 100, Height = 100 }, anchor) { BackdropBlur = 7 };
            modal.Open().ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            modal.Host.GetVisualParent().ShouldBe(host.Layer);
            modal.LayerSize.ShouldBe(new Size(300, 200));
            modal.Host.Bounds.Size.ShouldBe(new Size(300, 200));
            host.Layer.Bounds.ShouldBe(new Rect(0, 0, 300, 200));
            sibling.Effect.ShouldBeNull();
            anchor.Effect.ShouldBeNull();

            // A child added after the layer still renders below it.
            var late = new Border();
            host.Children.Add(late);
            host.GetVisualChildren().Last().ShouldBe(host.Layer);

            modal.Close();
            Dispatcher.UIThread.RunJobs();
            modal.Dispose();
            host.Layer.Children.Count.ShouldBe(0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Focus_Is_Trapped_In_The_Topmost_Modal()
    {
        var outside = new TextBox();
        var window = TestHelpers.Show(new StackPanel { Children = { outside } });
        try
        {
            outside.Focus();
            var inside = new TextBox();
            var modal = new ModalPresence(new StackPanel { Width = 100, Children = { inside } }, outside);
            modal.Open();
            Dispatcher.UIThread.RunJobs();
            inside.IsFocused.ShouldBeTrue();
            outside.Focus();
            outside.IsFocused.ShouldBeFalse();
            inside.IsFocused.ShouldBeTrue();
            modal.Close();
            Dispatcher.UIThread.RunJobs();
            outside.IsFocused.ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Dismiss_Requests_Can_Be_Cancelled()
    {
        var anchor = new Border();
        var window = TestHelpers.Show(anchor);
        try
        {
            var modal = new ModalPresence(new Border { Width = 50, Height = 50 }, anchor);
            modal.Dismissing += (_, e) => e.Cancel = e.Reason == DismissReason.PressOutside;
            modal.Open();
            modal.Dismiss(DismissReason.PressOutside).ShouldBeFalse();
            modal.IsOpen.ShouldBeTrue();
            modal.Dismiss(DismissReason.Escape).ShouldBeTrue();
            modal.IsOpen.ShouldBeFalse();
            modal.CloseReason.ShouldBe(DismissReason.Escape);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Backdrop_Is_Recaptured_When_Theme_Changes_While_Modal_Is_Open()
    {
        // Issue #266: switching Light <-> Dark while a modal with backdrop blur is open must recapture the backdrop.
        var anchor = new Border();
        var window = new Window { Content = anchor, Width = 400, Height = 300 };
        ArcMotion.SetLevel(window, ArcMotionLevel.Off);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var modal = new ModalPresence(new Border { Width = 100, Height = 100 }, anchor) { BackdropBlur = 7 };
            modal.Open().ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            var layer = (Panel)modal.Host.GetVisualParent()!;
            var lightBackdrop = layer.Children.OfType<ModalBackdrop>().Single();

            await TestHelpers.ApplyAsync(t => t.Appearance(ArcAppearance.Dark));
            Dispatcher.UIThread.RunJobs();
            var darkBackdrop = layer.Children.OfType<ModalBackdrop>().Single();
            darkBackdrop.ShouldNotBeSameAs(lightBackdrop);
            darkBackdrop.Opacity.ShouldBe(1, 0.01);

            await TestHelpers.ApplyAsync(t => t.Appearance(ArcAppearance.Light));
            Dispatcher.UIThread.RunJobs();
            var backToLight = layer.Children.OfType<ModalBackdrop>().Single();
            backToLight.ShouldNotBeSameAs(darkBackdrop);

            modal.Close();
            Dispatcher.UIThread.RunJobs();
            layer.Children.OfType<ModalBackdrop>().ShouldBeEmpty();
        }
        finally
        {
            window.Close();
            await TestHelpers.ApplyAsync(null);
        }
    }

    [AvaloniaFact]
    public async Task Backdrop_Is_Recaptured_In_ArcWindow_When_Theme_Changes_While_Dialog_Is_Open()
    {
        // Issue #266: in ArcWindow, dialogs mount inside PART_ContentOverlayHost so the TitleBar stays interactive;
        // switching theme must recapture the backdrop over PART_ContentPresenter.
        var sidebar = new Border { Width = 120 };
        ArcTokens.Bind(sidebar, Border.BackgroundProperty, TKCode.Arc.DesignTokens.ArcDesignTokenKind.SurfaceMuted);
        var dialog = new Dialog { Title = "Settings", Content = new TextBlock { Text = "Body" } };
        var content = new DockPanel { Children = { sidebar, dialog } };
        var window = new ArcWindow { Width = 600, Height = 400, Content = content };
        ArcMotion.SetLevel(window, ArcMotionLevel.Off);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            dialog.IsOpen = true;
            Dispatcher.UIThread.RunJobs();
            var layer = (Panel)dialog.Presence!.Host.GetVisualParent()!;
            var first = layer.Children.OfType<ModalBackdrop>().Single();

            await TestHelpers.ApplyAsync(t => t.Appearance(ArcAppearance.Dark));
            Dispatcher.UIThread.RunJobs();
            var second = layer.Children.OfType<ModalBackdrop>().Single();
            second.ShouldNotBeSameAs(first);
            second.Opacity.ShouldBe(1, 0.01);

            dialog.IsOpen = false;
            Dispatcher.UIThread.RunJobs();
            layer.Children.OfType<ModalBackdrop>().ShouldBeEmpty();
        }
        finally
        {
            window.Close();
            await TestHelpers.ApplyAsync(null);
        }
    }

    [AvaloniaFact]
    public async Task Backdrop_Respects_Reduce_Transparency_Changes_While_Modal_Is_Open()
    {
        // Issue #266: ModalPresence caches ReduceTransparency; theme changes must refresh it.
        var anchor = new Border();
        var window = new Window { Content = anchor, Width = 400, Height = 300 };
        ArcMotion.SetLevel(window, ArcMotionLevel.Off);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var modal = new ModalPresence(new Border { Width = 100, Height = 100 }, anchor) { BackdropBlur = 7 };
            modal.Open().ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            var layer = (Panel)modal.Host.GetVisualParent()!;
            layer.Children.OfType<ModalBackdrop>().Count().ShouldBe(1);

            await TestHelpers.ApplyAsync(t => t.Token("ReduceTransparency", "true"));
            Dispatcher.UIThread.RunJobs();
            layer.Children.OfType<ModalBackdrop>().ShouldBeEmpty();

            await TestHelpers.ApplyAsync(t => t.Token("ReduceTransparency", "false"));
            Dispatcher.UIThread.RunJobs();
            layer.Children.OfType<ModalBackdrop>().Count().ShouldBe(1);

            modal.Close();
            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            window.Close();
            await TestHelpers.ApplyAsync(null);
        }
    }

    [AvaloniaFact]
    public void Backdrop_Is_Recaptured_When_Window_ThemeVariant_Changes_Directly()
    {
        // Issue #266: changing RequestedThemeVariant directly (without ArcThemeManager) must also recapture.
        var anchor = new Border();
        var window = new Window { Content = anchor, Width = 400, Height = 300 };
        ArcMotion.SetLevel(window, ArcMotionLevel.Off);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var modal = new ModalPresence(new Border { Width = 100, Height = 100 }, anchor) { BackdropBlur = 7 };
            modal.Open().ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            var layer = (Panel)modal.Host.GetVisualParent()!;
            var first = layer.Children.OfType<ModalBackdrop>().Single();

            window.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
            Dispatcher.UIThread.RunJobs();
            var second = layer.Children.OfType<ModalBackdrop>().Single();
            second.ShouldNotBeSameAs(first);

            modal.Close();
            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(400, 300)]
    [InlineData(401, 301)]
    public void Backdrop_Snapshot_Uses_96_Dpi_And_Exact_Scaled_SourceRect(int width, int height)
    {
        // Issue #265: non-96 DPI RenderTargetBitmap triggers Avalonia.Skia's _postTransform double-scaling after
        // RestoreCanvas() (clips / BoxShadows), doubling and shifting background text and icons.
        var card = new Border
        {
            Width = 120,
            Height = 60,
            ClipToBounds = true,
            CornerRadius = new CornerRadius(8),
            BoxShadow = Avalonia.Media.BoxShadows.Parse("0 2 8 0 #33000000"),
            Child = new TextBlock { Text = "Hello" }
        };
        var window = new Window { Content = card, Width = width, Height = height };
        ArcMotion.SetLevel(window, ArcMotionLevel.Off);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var layers = window.GetVisualDescendants().OfType<VisualLayerManager>().Single(m => m.Name == "PART_VisualLayerManager");
            var content = layers.Child!;
            var size = content.Bounds.Size;
            var pixelWidth = (int)Math.Ceiling(size.Width * ModalBackdrop.SnapshotScale);
            var pixelHeight = (int)Math.Ceiling(size.Height * ModalBackdrop.SnapshotScale);
            var fills = ModalBackdrop.ResolveBackdropFills(content);

            using var snapshot = ModalBackdrop.CaptureSnapshot(content, size, pixelWidth, pixelHeight, fills);
            snapshot.Dpi.ShouldBe(new Vector(96, 96));
            snapshot.PixelSize.ShouldBe(new PixelSize(pixelWidth, pixelHeight));

            var backdrop = ModalBackdrop.Capture(content, 7);
            backdrop.ShouldNotBeNull();
            try
            {
                backdrop!.BlurredBitmap.Dpi.ShouldBe(new Vector(96, 96));
                backdrop.SourceRect.Width.ShouldBe(size.Width * ModalBackdrop.SnapshotScale, 0.01);
                backdrop.SourceRect.Height.ShouldBe(size.Height * ModalBackdrop.SnapshotScale, 0.01);
                backdrop.BackdropFills.Count.ShouldBeGreaterThan(0);
            }
            finally
            {
                backdrop?.Release();
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Backdrop_Resolves_Opaque_Window_Fill_Skipping_Transparent_Containers_And_Updates_On_Theme_Switch()
    {
        // Issue #265 & #266: PART_ContentPresenter sits inside Window/ArcWindow's background Border and has no
        // background of its own. ModalBackdrop must fill transparent pixels with the opaque ancestor background so
        // sharp underlying text cannot bleed through the blur, and recapture with the new theme's fill on switch.
        var transparentWrap = new Panel { Background = Avalonia.Media.Brushes.Transparent };
        var dialog = new Dialog { Title = "Info", Content = new TextBlock { Text = "Hello" } };
        transparentWrap.Children.Add(new TextBlock { Text = "Background text" });
        transparentWrap.Children.Add(dialog);
        var window = new ArcWindow { Width = 500, Height = 360, Content = transparentWrap };
        ArcMotion.SetLevel(window, ArcMotionLevel.Off);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            dialog.IsOpen = true;
            Dispatcher.UIThread.RunJobs();
            var layer = (Panel)dialog.Presence!.Host.GetVisualParent()!;
            var lightBackdrop = layer.Children.OfType<ModalBackdrop>().Single();
            lightBackdrop.BackdropFills.Count.ShouldBe(1);
            var lightFill = lightBackdrop.BackdropFills[0].ShouldBeAssignableTo<Avalonia.Media.ISolidColorBrush>()!;
            lightFill.Color.A.ShouldBe((byte)255);
            lightFill.Color.ShouldBe(ArcTokens.GetColor(window, TKCode.Arc.DesignTokens.ArcDesignTokenKind.Background));

            await TestHelpers.ApplyAsync(t => t.Appearance(ArcAppearance.Dark));
            Dispatcher.UIThread.RunJobs();
            var darkBackdrop = layer.Children.OfType<ModalBackdrop>().Single();
            darkBackdrop.ShouldNotBeSameAs(lightBackdrop);
            darkBackdrop.BackdropFills.Count.ShouldBe(1);
            var darkFill = darkBackdrop.BackdropFills[0].ShouldBeAssignableTo<Avalonia.Media.ISolidColorBrush>()!;
            darkFill.Color.A.ShouldBe((byte)255);
            darkFill.Color.ShouldBe(ArcTokens.GetColor(window, TKCode.Arc.DesignTokens.ArcDesignTokenKind.Background));
            darkFill.Color.ShouldNotBe(lightFill.Color);

            dialog.IsOpen = false;
            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            window.Close();
            await TestHelpers.ApplyAsync(null);
        }
    }
}
