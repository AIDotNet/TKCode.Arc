using System.Collections.ObjectModel;
using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using TKCode.Arc.Motion;

namespace TKCode.Arc.Tests.Blocks.HeadersFooters;

public class FooterMarqueeTests
{
    private static (Window Window, FooterMarquee Footer) Open(
        Action<FooterMarquee>? configure = null,
        double width = 1200,
        ArcMotionLevel level = ArcMotionLevel.Off,
        double height = 900)
    {
        var footer = new FooterMarquee();
        configure?.Invoke(footer);
        var window = TestHelpers.Show(footer, level);
        window.Width = width;
        window.Height = height;
        Dispatcher.UIThread.RunJobs();
        footer.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        return (window, footer);
    }

    private static IEnumerable<T> All<T>(Visual root) where T : Visual =>
        root.GetVisualDescendants().OfType<T>();

    private static IEnumerable<FooterMarqueeLinkButton> VisibleLinks(Visual root) =>
        All<FooterMarqueeLinkButton>(root).Where(b => b.IsEffectivelyVisible);

    [AvaloniaFact]
    public void Defaults_Show_Editorial_Columns_Legal_Location_And_Decorative_Marquee()
    {
        var (window, footer) = Open(level: ArcMotionLevel.Full);
        try
        {
            footer.Wordmark.ShouldBe("Northwind");
            footer.BaseSpeed.ShouldBe(68.0);
            footer.HoverSpeedFactor.ShouldBe(0.18);
            footer.MaxSkewDegrees.ShouldBe(12.0);
            footer.ScrollBoost.ShouldBe(1.8);
            footer.IsDraggable.ShouldBeTrue();
            footer.IsPaused.ShouldBeFalse();
            footer.SeparatorText.ShouldBe("✦");

            All<FooterMarqueeColumnView>(footer).Select(c => c.Title)
                .ShouldBe(["Product", "Solutions", "Resources", "Company"]);

            var labels = VisibleLinks(footer).Select(b => b.Label).ToList();
            labels.ShouldContain("Dispatch");
            labels.ShouldContain("Routes");
            labels.ShouldContain("Careers");
            labels.ShouldContain("Status");
            labels.ShouldContain("Privacy");
            labels.ShouldContain("Cookies");

            VisibleLinks(footer).First(b => b.Label == "Routes").Badge.ShouldBe("New");
            VisibleLinks(footer).First(b => b.Label == "Careers").Badge.ShouldBe("Hiring");
            VisibleLinks(footer).Count(b => b.IsExternal).ShouldBe(2);

            footer.HasLocation.ShouldBeTrue();
            footer.LocationSummary.ShouldStartWith("Zurich · ");
            footer.EffectiveCopyright.ShouldBe($"© {DateTime.Now.Year} Northwind Labs");
            AutomationProperties.GetLandmarkType(footer).ShouldBe(AutomationLandmarkType.ContentInfo);
            AutomationProperties.GetName(footer).ShouldBe("Site footer");

            var strip = footer.Strip.ShouldNotBeNull();
            AutomationProperties.GetAccessibilityView(strip).ShouldBe(AccessibilityView.Raw);
            ControlAutomationPeer.CreatePeerForElement(strip).ShouldBeOfType<NoneAutomationPeer>();
            strip.Focusable.ShouldBeFalse();
            strip.UsesStarSeparator.ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Custom_Data_Badges_Visibility_And_SeparatorText_Update_Footer()
    {
        var (window, footer) = Open(f =>
        {
            f.Wordmark = "ARC STUDIO";
            f.Tagline = null;
            f.Copyright = "© 2030 Arc Studio";
            f.Location = null;
            f.SeparatorText = " — ";
            f.Columns =
            [
                new FooterMarqueeColumn(
                    "Platform",
                    new FooterMarqueeLink("Engine", "/engine", badge: "Beta"),
                    new FooterMarqueeLink("Hidden", "/hidden") { IsVisible = false },
                    new FooterMarqueeLink("Disabled", "/disabled") { IsEnabled = false }),
                new FooterMarqueeColumn("Secret", new FooterMarqueeLink("Internal")) { IsVisible = false }
            ];
            f.LegalLinks = [new FooterMarqueeLink("Imprint", "/imprint")];
        }, level: ArcMotionLevel.Full);
        try
        {
            All<FooterMarqueeColumnView>(footer).Select(c => c.Title).ShouldBe(["Platform"]);
            var visible = VisibleLinks(footer).ToList();
            visible.Select(b => b.Label).ShouldBe(["Engine", "Disabled", "Imprint"]);
            visible.First(b => b.Label == "Engine").Badge.ShouldBe("Beta");
            visible.First(b => b.Label == "Disabled").IsEnabled.ShouldBeFalse();

            footer.HasTagline.ShouldBeFalse();
            footer.HasLocation.ShouldBeFalse();
            footer.EffectiveCopyright.ShouldBe("© 2030 Arc Studio");

            var strip = footer.Strip!;
            strip.UsesStarSeparator.ShouldBeFalse();
            strip.HasSeparatorLayout.ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Observable_Columns_And_Link_Mutations_Update_Live()
    {
        var first = new FooterMarqueeColumn("One", new FooterMarqueeLink("Alpha"));
        var columns = new ObservableCollection<FooterMarqueeColumn> { first };
        var (window, footer) = Open(f => f.Columns = columns);
        try
        {
            All<FooterMarqueeColumnView>(footer).Select(c => c.Title).ShouldBe(["One"]);
            columns.Add(new FooterMarqueeColumn("Two", new FooterMarqueeLink("Beta")));
            first.Links.Add(new FooterMarqueeLink("Gamma"));
            Dispatcher.UIThread.RunJobs();
            footer.UpdateLayout();

            All<FooterMarqueeColumnView>(footer).Select(c => c.Title).ShouldBe(["One", "Two"]);
            VisibleLinks(footer).Select(b => b.Label).ShouldContain("Gamma");
            VisibleLinks(footer).Select(b => b.Label).ShouldContain("Beta");

            columns[1].IsVisible = false;
            Dispatcher.UIThread.RunJobs();
            footer.UpdateLayout();
            All<FooterMarqueeColumnView>(footer).Select(c => c.Title).ShouldBe(["One"]);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Responsive_Breakpoints_Stack_At_880_And_Switch_To_Two_Columns_At_560()
    {
        var (window, footer) = Open(width: 1200, level: ArcMotionLevel.Full);
        try
        {
            var wideFont = footer.Strip!.DisplayFontSize;
            var columnsGrid = All<FooterMarqueeColumnGrid>(footer).First();
            var splitRow = All<FooterMarqueeSplitRow>(footer).First();

            footer.Classes.Contains(FooterMarquee.StackedPseudoClass).ShouldBeFalse();
            footer.Classes.Contains(FooterMarquee.NarrowPseudoClass).ShouldBeFalse();
            columnsGrid.Columns.ShouldBe(4);
            splitRow.IsSingleLine.ShouldBeTrue();

            window.Width = 800;
            Dispatcher.UIThread.RunJobs();
            footer.UpdateLayout();
            footer.Classes.Contains(FooterMarquee.StackedPseudoClass).ShouldBeTrue();
            footer.Classes.Contains(FooterMarquee.NarrowPseudoClass).ShouldBeFalse();
            columnsGrid.Columns.ShouldBe(4);

            var intro = TestHelpers.Descendant<StackPanel>(footer, "PART_Intro");
            columnsGrid.TranslatePoint(default, footer)!.Value.Y
                .ShouldBeGreaterThan(intro.TranslatePoint(default, footer)!.Value.Y + intro.Bounds.Height - 1);

            window.Width = 500;
            Dispatcher.UIThread.RunJobs();
            footer.UpdateLayout();
            footer.Classes.Contains(FooterMarquee.NarrowPseudoClass).ShouldBeTrue();
            columnsGrid.Columns.ShouldBe(2);
            splitRow.IsStacked.ShouldBeTrue();
            splitRow.IsSingleLine.ShouldBeFalse();
            footer.Strip.DisplayFontSize.ShouldBeLessThan(wideFont);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Link_Activation_Raises_LinkInvoked_Runs_Commands_And_Reports_Peer_Types()
    {
        var invoked = new List<(string Label, string? ColumnTitle, FooterMarqueeLinkKind Kind)>();
        object? itemCommandParam = null;
        object? footerCommandArg = null;

        var actionLink = new FooterMarqueeLink("Pricing")
        {
            Command = new RelayCommand(p => itemCommandParam = p),
            CommandParameter = "pricing-param"
        };
        var hrefLink = new FooterMarqueeLink("Docs", "https://docs.northwind.example", isExternal: true);
        var disabledLink = new FooterMarqueeLink("Legacy", "/legacy") { IsEnabled = false };
        var legalLink = new FooterMarqueeLink("Privacy", "/privacy");

        var (window, footer) = Open(f =>
        {
            f.Columns = [new FooterMarqueeColumn("Product", actionLink, hrefLink, disabledLink)];
            f.LegalLinks = [legalLink];
            f.LinkInvoked += (_, e) =>
            {
                invoked.Add((e.Link.Label, e.Column?.Title, e.Kind));
                e.Handled = true;
            };
            f.LinkCommand = new RelayCommand(a => footerCommandArg = a);
        });
        try
        {
            var actionButton = VisibleLinks(footer).First(b => b.Label == "Pricing");
            var hrefButton = VisibleLinks(footer).First(b => b.Label == "Docs");
            var disabledButton = VisibleLinks(footer).First(b => b.Label == "Legacy");
            var legalButton = VisibleLinks(footer).First(b => b.Label == "Privacy");

            ControlAutomationPeer.CreatePeerForElement(hrefButton).GetAutomationControlType()
                .ShouldBe(AutomationControlType.Hyperlink);
            ControlAutomationPeer.CreatePeerForElement(actionButton).GetAutomationControlType()
                .ShouldBe(AutomationControlType.Button);

            actionButton.Focus();
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            legalButton.Focus();
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            // Disabled link cannot be invoked.
            disabledButton.IsEnabled.ShouldBeFalse();
            footer.RaiseLinkInvoked(disabledLink, footer.Columns![0], FooterMarqueeLinkKind.Column);

            invoked.ShouldBe(
            [
                ("Pricing", "Product", FooterMarqueeLinkKind.Column),
                ("Privacy", null, FooterMarqueeLinkKind.Legal)
            ]);
            itemCommandParam.ShouldBe("pricing-param");
            footerCommandArg.ShouldBeOfType<FooterMarqueeLinkInvokedEventArgs>().Link.ShouldBe(legalLink);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Full_Motion_Marquee_Drifts_Continuously_Wraps_Seamlessly_And_Rotates_Stars()
    {
        var (window, footer) = Open(f => f.BaseSpeed = 80.0, width: 1200, level: ArcMotionLevel.Full);
        try
        {
            var strip = footer.Strip!;
            strip.IsStatic.ShouldBeFalse();
            strip.CopyCount.ShouldBeGreaterThanOrEqualTo(3);
            strip.UnitWidth.ShouldBeGreaterThan(0);

            strip.Loop.Stop();
            var startTravel = strip.Travel;
            var startStar = strip.StarAngleRadians;

            strip.Step(1.0);
            (strip.Travel - startTravel).ShouldBe(-80.0, 0.5);
            strip.CurrentVelocity.ShouldBe(-80.0, 0.5);
            strip.CurrentSkewDegrees.ShouldBe(0.0, 0.01);
            strip.RenderTransform.ShouldBeOfType<SkewTransform>().AngleX.ShouldBe(0.0, 0.01);
            strip.StarAngleRadians.ShouldNotBe(startStar);

            // Stepping past several full unit pitches keeps Offset cleanly wrapped inside [0, UnitWidth).
            strip.Step(strip.UnitWidth / 80.0 * 2.5);
            strip.Offset.ShouldBeGreaterThanOrEqualTo(0);
            strip.Offset.ShouldBeLessThan(strip.UnitWidth);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Hover_Smoothly_Slows_Marquee_To_Crawl_And_Resumes_On_Exit()
    {
        var (window, footer) = Open(f =>
        {
            f.BaseSpeed = 100.0;
            f.HoverSpeedFactor = 0.2;
        }, width: 1200, level: ArcMotionLevel.Full);
        try
        {
            var strip = footer.Strip!;
            strip.Loop.Stop();
            FocusRingInput.Pump();

            var center = FocusRingInput.Center(strip, window);
            FocusRingInput.WaitUntilOver(window, strip, center);
            window.MouseMove(center);
            Dispatcher.UIThread.RunJobs();
            strip.IsHovered.ShouldBeTrue();
            strip.Classes.Contains(FooterMarqueeStrip.HoveredPseudoClass).ShouldBeTrue();

            strip.Step(1.5);
            Math.Abs(strip.CurrentVelocity).ShouldBe(20.0, 1.5);

            // Moving pointer out of the strip smoothly restores cruise speed.
            window.MouseMove(new Point(2, 2));
            Dispatcher.UIThread.RunJobs();
            strip.IsHovered.ShouldBeFalse();

            strip.Step(2.0);
            Math.Abs(strip.CurrentVelocity).ShouldBe(100.0, 1.5);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Scroll_Impulse_Accelerates_Skews_Clamps_Flips_Direction_And_Recovers_To_Zero()
    {
        var (window, footer) = Open(f =>
        {
            f.BaseSpeed = 68.0;
            f.MaxSkewDegrees = 10.0;
            f.ScrollBoost = 2.0;
        }, width: 1200, level: ArcMotionLevel.Full);
        try
        {
            var strip = footer.Strip!;
            strip.Loop.Stop();

            // Scrolling down boosts leftward speed and leans negatively.
            footer.ApplyScrollImpulse(150);
            strip.Step(0.12);
            strip.CruiseDirection.ShouldBe(-1.0);
            strip.CurrentVelocity.ShouldBeLessThan(-150.0);
            strip.CurrentSkewDegrees.ShouldBeLessThan(-1.0);
            strip.CurrentSkewDegrees.ShouldBeGreaterThanOrEqualTo(-10.0);
            strip.RenderTransform.ShouldBeOfType<SkewTransform>().AngleX.ShouldBe(strip.CurrentSkewDegrees, 0.001);

            // Huge scroll spike stays strictly clamped within ±MaxSkewDegrees.
            footer.ApplyScrollImpulse(4000);
            strip.Step(0.08);
            Math.Abs(strip.CurrentSkewDegrees).ShouldBeLessThanOrEqualTo(10.001);

            // Springs smoothly back to 0° and steady cruise once scroll ends.
            strip.Step(3.0);
            strip.CurrentSkewDegrees.ShouldBe(0.0, 0.05);
            strip.CurrentVelocity.ShouldBe(-68.0, 1.0);

            // Scrolling up flips cruise direction rightward and leans positively.
            footer.ApplyScrollImpulse(-150);
            strip.Step(0.12);
            strip.CruiseDirection.ShouldBe(1.0);
            strip.CurrentVelocity.ShouldBeGreaterThan(150.0);
            strip.CurrentSkewDegrees.ShouldBeGreaterThan(1.0);
            strip.CurrentSkewDegrees.ShouldBeLessThanOrEqualTo(10.0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Ancestor_ScrollViewer_Drives_Scroll_Velocity_And_Back_To_Top_Scrolls_Up()
    {
        var footer = new FooterMarquee { BaseSpeed = 60.0, ScrollBoost = 2.0 };
        var scroller = new ScrollViewer
        {
            Height = 400,
            Content = new StackPanel
            {
                Children =
                {
                    new Border { Height = 1200 },
                    footer
                }
            }
        };
        var backToTopRaised = 0;
        footer.BackToTopRequested += (_, _) => backToTopRaised++;

        var window = TestHelpers.Show(scroller, ArcMotionLevel.Full);
        window.Width = 1000;
        window.Height = 400;
        Dispatcher.UIThread.RunJobs();
        scroller.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var strip = footer.Strip!;
            strip.Loop.Stop();

            // Scrolling down inside the ancestor ScrollViewer injects scroll velocity into the strip.
            scroller.Offset = new Vector(0, 320);
            scroller.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            strip.Step(0.12);
            strip.CurrentVelocity.ShouldBeLessThan(-120.0);
            strip.CurrentSkewDegrees.ShouldBeLessThan(-0.5);

            // Back to top button raises event and returns ScrollViewer to top (instant under Reduced/Off).
            ArcMotion.SetLevel(window, ArcMotionLevel.Off);
            Dispatcher.UIThread.RunJobs();
            footer.BackToTopButton!.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            backToTopRaised.ShouldBe(1);
            scroller.Offset.Y.ShouldBe(0, 0.5);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Pointer_Drag_Scrubs_1_To_1_And_Fling_Decays_With_Skew()
    {
        var (window, footer) = Open(f =>
        {
            f.BaseSpeed = 68.0;
            f.MaxSkewDegrees = 12.0;
        }, width: 1200, level: ArcMotionLevel.Full);
        try
        {
            var strip = footer.Strip!;
            strip.Loop.Stop();
            FocusRingInput.Pump();

            var start = FocusRingInput.Center(strip, window);
            FocusRingInput.WaitUntilOver(window, strip, start);
            var startTravel = strip.Travel;

            window.MouseMove(start);
            window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
            window.MouseMove(start + new Point(12, 0), RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
            strip.IsDragging.ShouldBeTrue();
            strip.Classes.Contains(FooterMarqueeStrip.DraggingPseudoClass).ShouldBeTrue();

            window.MouseMove(start + new Point(90, 0), RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
            (strip.Travel - startTravel).ShouldBe(90.0, 1.0);

            window.MouseUp(start + new Point(90, 0), MouseButton.Left, RawInputModifiers.None);
            // Move pointer off the strip so hover slowdown does not dampen post-fling cruise recovery.
            window.MouseMove(new Point(2, 2));
            Dispatcher.UIThread.RunJobs();
            strip.IsDragging.ShouldBeFalse();
            strip.IsHovered.ShouldBeFalse();

            // Programmatic Fling throws cleanly, leans within MaxSkewDegrees, and decays back to cruise.
            footer.Fling(1100.0);
            strip.Loop.Stop();
            strip.Step(0.1);
            strip.CurrentVelocity.ShouldBeGreaterThan(500.0);
            strip.CurrentSkewDegrees.ShouldBeGreaterThan(2.0);
            strip.CurrentSkewDegrees.ShouldBeLessThanOrEqualTo(12.0);

            var midVelocity = strip.CurrentVelocity;
            strip.Step(0.6);
            strip.CurrentVelocity.ShouldBeLessThan(midVelocity);

            strip.Step(4.0);
            strip.CurrentSkewDegrees.ShouldBe(0.0, 0.05);
            strip.CurrentVelocity.ShouldBe(-68.0, 1.0);

            // Disabling IsDraggable blocks pointer drags.
            footer.IsDraggable = false;
            Dispatcher.UIThread.RunJobs();
            window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
            window.MouseMove(start + new Point(60, 0), RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
            strip.IsDragging.ShouldBeFalse();
            window.MouseUp(start + new Point(60, 0), MouseButton.Left, RawInputModifiers.None);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Pause_Toggle_Holds_Marquee_Announces_And_Exposes_Toggle_Pattern()
    {
        var (window, footer) = Open(level: ArcMotionLevel.Full);
        try
        {
            var strip = footer.Strip!;
            var pauseButton = footer.PauseButton!;
            var togglePeer = ControlAutomationPeer.CreatePeerForElement(pauseButton)
                .GetProvider<IToggleProvider>()
                .ShouldNotBeNull();

            strip.Loop.Stop();
            strip.Step(0.5);
            var pausedTravel = strip.Travel;

            togglePeer.ToggleState.ShouldBe(ToggleState.Off);
            pauseButton.Label.ShouldBe("Pause");

            footer.TogglePause();
            Dispatcher.UIThread.RunJobs();
            footer.IsPaused.ShouldBeTrue();
            footer.Classes.Contains(FooterMarquee.PausedPseudoClass).ShouldBeTrue();
            togglePeer.ToggleState.ShouldBe(ToggleState.On);
            pauseButton.Label.ShouldBe("Play");
            footer.Announcer!.Announcement.ShouldBe("Motion paused");

            strip.Step(2.0);
            strip.Travel.ShouldBe(pausedTravel, 0.001);
            strip.CurrentSkewDegrees.ShouldBe(0.0, 0.001);

            // Clicking the pause button resumes motion from the held position.
            pauseButton.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            footer.IsPaused.ShouldBeFalse();
            togglePeer.ToggleState.ShouldBe(ToggleState.Off);
            footer.Announcer.Announcement.ShouldBe("Motion resumed");

            strip.Loop.Stop();
            strip.Step(1.0);
            strip.Travel.ShouldBeLessThan(pausedTravel - 10.0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(ArcMotionLevel.Reduced)]
    [InlineData(ArcMotionLevel.Off)]
    public void Reduced_And_Off_Motion_Render_Static_Upright_Wordmark_And_Hide_Pause_Button(ArcMotionLevel level)
    {
        var (window, footer) = Open(level: level);
        try
        {
            var strip = footer.Strip!;
            strip.IsStatic.ShouldBeTrue();
            strip.CopyCount.ShouldBe(1);
            strip.CurrentSkewDegrees.ShouldBe(0.0);
            strip.Loop.IsActive.ShouldBeFalse();
            strip.Loop.IsRunning.ShouldBeFalse();
            footer.Classes.Contains(FooterMarquee.StaticPseudoClass).ShouldBeTrue();
            footer.PauseButton!.IsVisible.ShouldBeFalse();

            footer.ApplyScrollImpulse(250);
            footer.Fling(1000);
            strip.Step(0.5);
            strip.Travel.ShouldBe(0.0);
            strip.CurrentSkewDegrees.ShouldBe(0.0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Footer_Is_Collected_While_Its_Collections_And_ScrollContainer_Live_On()
    {
        var columns = new ObservableCollection<FooterMarqueeColumn>
        {
            new("Docs", new FooterMarqueeLink("Guides", "/guides"))
        };
        var legal = new ObservableCollection<FooterMarqueeLink>
        {
            new("Privacy", "/privacy")
        };
        var externalScroller = new ScrollViewer();

        var withData = CreateAndClose(f =>
        {
            f.Columns = columns;
            f.LegalLinks = legal;
            f.ScrollContainer = externalScroller;
        });
        var withDefaults = CreateAndClose(null);

        TestHelpers.Collect(withData, withDefaults);
        withData.IsAlive.ShouldBeFalse();
        withDefaults.IsAlive.ShouldBeFalse();

        // Keep data alive past GC to ensure subscriptions were released cleanly on detach.
        columns.Add(new FooterMarqueeColumn("More"));
        legal.Add(new FooterMarqueeLink("Terms"));
        externalScroller.Offset = new Vector(0, 50);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference CreateAndClose(Action<FooterMarquee>? configure)
    {
        var (window, footer) = Open(configure, level: ArcMotionLevel.Full);
        window.Content = null;
        window.Close();
        Dispatcher.UIThread.RunJobs();
        return new WeakReference(footer);
    }

    private sealed class RelayCommand(Action<object?> run) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => run(parameter);
    }
}
