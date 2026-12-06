using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using TKCode.Arc.Motion;

namespace TKCode.Arc.Tests.Blocks.Heroes;

public class AuroraHeroTests
{
    private static Window Show(Control control, double width = 1280, double height = 860, ArcMotionLevel level = ArcMotionLevel.Off)
    {
        var window = TestHelpers.Show(control, level);
        window.Width = width;
        window.Height = height;
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static void Press(Window window, Control control)
    {
        control.Focus(NavigationMethod.Tab);
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    private sealed class RecorderCommand : ICommand
    {
        public int Count { get; private set; }

        public event EventHandler? CanExecuteChanged { add { } remove { } }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => Count++;
    }

    [AvaloniaFact]
    public void Zero_Config_Defaults_Render_Aurora_Backdrop_Glass_Rim_And_Initial_Triage()
    {
        var hero = new AuroraHero();
        var window = Show(hero);
        try
        {
            hero.Title.ShouldBe(AuroraHeroDefaults.Title);
            hero.Description.ShouldBe(AuroraHeroDefaults.Description);
            hero.WindowTitle.ShouldBe(AuroraHeroDefaults.WindowTitle);
            hero.RoutedCount.ShouldBe(AuroraHeroDefaults.InitialRoutedToday);
            hero.VisibleItems.Count.ShouldBe(5);
            hero.SelectedItem.ShouldNotBeNull();
            hero.SelectedItem!.IsRouted.ShouldBeTrue();
            hero.Backdrop.ShouldNotBeNull();
            hero.Backdrop!.BeamCount.ShouldBe(7);
            hero.WindowStage.ShouldNotBeNull();
            hero.WindowStage!.RimOverlay.ShouldNotBeNull();
            hero.WindowStage.TiltAngle.ShouldBe(0);
            hero.ProductWindow.ShouldNotBeNull();
            hero.ProductWindow!.VisibleRowCount.ShouldBe(5);
            hero.ProductWindow.RoutedCounter.Value.ShouldBe(AuroraHeroDefaults.InitialRoutedToday);
            AutomationProperties.GetName(hero).ShouldBe(AuroraHeroDefaults.Title);
            AutomationProperties.GetName(hero.ProductWindow).ShouldBe(AuroraHeroDefaults.WindowTitle);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void RouteNextItem_Routes_Deterministically_Increments_Counter_And_Raises_Event()
    {
        var hero = new AuroraHero();
        AuroraHeroRoutedEventArgs? routedArgs = null;
        hero.TriageItemRouted += (_, e) => routedArgs = e;
        var window = Show(hero);
        try
        {
            var initialCount = hero.RoutedCount;
            hero.RouteNextItem();
            Dispatcher.UIThread.RunJobs();

            hero.RoutedCount.ShouldBe(initialCount + 1);
            routedArgs.ShouldNotBeNull();
            routedArgs!.RoutedCount.ShouldBe(initialCount + 1);
            routedArgs.Item.IsRouted.ShouldBeTrue();
            routedArgs.Item.Status.ShouldBe("Routed");
            routedArgs.Item.Key.ShouldBe("WEB-412");
            routedArgs.Item.Team.ShouldBe("Web");
            hero.SelectedItem.ShouldBe(routedArgs.Item);
            hero.VisibleItems[0].ShouldBe(routedArgs.Item);
            hero.ProductWindow!.RoutedCounter.Value.ShouldBe(initialCount + 1);
            hero.Announcer!.Announcement.ShouldNotBeNull();
            hero.Announcer.Announcement!.ShouldContain("WEB-412");
            hero.Announcer.Announcement.ShouldContain("Web");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Visible_Triage_Rows_Are_Capped_At_Nine_And_ResetTriage_Restores_Initial_State()
    {
        var hero = new AuroraHero();
        var window = Show(hero);
        try
        {
            for (var i = 0; i < 14; i++)
            {
                hero.RouteNextItem();
            }
            Dispatcher.UIThread.RunJobs();

            hero.VisibleItems.Count.ShouldBe(AuroraHeroDefaults.MaxVisibleRows);
            hero.ProductWindow!.VisibleRowCount.ShouldBe(AuroraHeroDefaults.MaxVisibleRows);
            hero.RoutedCount.ShouldBe(AuroraHeroDefaults.InitialRoutedToday + 14);

            hero.ResetTriage();
            Dispatcher.UIThread.RunJobs();

            hero.VisibleItems.Count.ShouldBe(5);
            hero.ProductWindow.VisibleRowCount.ShouldBe(5);
            hero.RoutedCount.ShouldBe(AuroraHeroDefaults.InitialRoutedToday);
            hero.IsPrimaryCompleted.ShouldBeFalse();
            hero.PendingItem.ShouldBeNull();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Custom_TriageItems_Route_In_Order_Without_Mutating_Source_Collection()
    {
        var source = new List<AuroraHeroTriageItem>
        {
            new()
            {
                Id = "existing-1",
                Key = "PAY-10",
                Title = "Existing settled invoice issue",
                Team = "Billing",
                Priority = "Low",
                Status = "Routed",
                Timestamp = "5m",
                AssigneeInitials = "AL",
                IsRouted = true
            },
            new()
            {
                Id = "incoming-1",
                Key = "PAY-11",
                Title = "Card capture retry fails on 3DS redirect",
                Team = "Billing",
                Priority = "Urgent",
                Status = "Queued",
                Timestamp = "Just now",
                AssigneeInitials = "MK",
                IsRouted = false
            },
            new()
            {
                Id = "incoming-2",
                Key = string.Empty,
                Title = "Tax rate rounding drift on quarterly invoices",
                Team = "Billing",
                Priority = "High",
                Status = "Queued",
                Timestamp = "Just now",
                AssigneeInitials = "SR",
                IsRouted = false
            }
        };

        var hero = new AuroraHero { TriageItems = source, RoutedToday = 12 };
        var window = Show(hero);
        try
        {
            hero.VisibleItems.Count.ShouldBe(1);
            hero.RoutedCount.ShouldBe(12);

            hero.RouteNextItem();
            hero.VisibleItems.Count.ShouldBe(2);
            hero.VisibleItems[0].Key.ShouldBe("PAY-11");
            hero.VisibleItems[0].IsRouted.ShouldBeTrue();
            source[1].IsRouted.ShouldBeFalse();

            hero.RouteNextItem();
            hero.VisibleItems.Count.ShouldBe(3);
            hero.VisibleItems[0].Key.ShouldBe("PAY-12");
            hero.RoutedCount.ShouldBe(14);

            hero.ResetTriage();
            hero.VisibleItems.Count.ShouldBe(1);
            hero.RoutedCount.ShouldBe(12);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Live_Two_Stage_Routing_Shows_Analyzing_State_Then_Settles_To_Routed()
    {
        var hero = new AuroraHero
        {
            IsTriageLive = false,
            RouteDelay = TimeSpan.FromSeconds(5)
        };
        AuroraHeroRoutedEventArgs? routed = null;
        hero.TriageItemRouted += (_, e) => routed = e;
        var window = Show(hero, level: ArcMotionLevel.Full);
        try
        {
            hero.FileNextReport(immediate: false);
            Dispatcher.UIThread.RunJobs();

            hero.PendingItem.ShouldNotBeNull();
            hero.PendingItem!.IsRouted.ShouldBeFalse();
            hero.PendingItem.Status.ShouldBe("Routing");
            hero.ProductWindow!.Rows[0].IsRouting.ShouldBeTrue();
            routed.ShouldBeNull();
            hero.GetVisualDescendants().OfType<Skeleton>().Any(s => s.IsLoading).ShouldBeTrue();
            hero.GetVisualDescendants().OfType<TextShimmer>().Any(s => s.IsActive).ShouldBeTrue();

            hero.CompletePendingRoute();
            Dispatcher.UIThread.RunJobs();

            hero.PendingItem.ShouldBeNull();
            routed.ShouldNotBeNull();
            routed!.Item.IsRouted.ShouldBeTrue();
            hero.ProductWindow.Rows[0].IsRouting.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Primary_Action_Raises_Event_Executes_Command_And_Confirms_In_Place()
    {
        var command = new RecorderCommand();
        var invoked = 0;
        var hero = new AuroraHero { PrimaryActionCommand = command };
        hero.PrimaryActionInvoked += (_, _) => invoked++;
        var window = Show(hero);
        try
        {
            hero.IsPrimaryCompleted.ShouldBeFalse();
            Press(window, hero.PrimaryButton!);

            invoked.ShouldBe(1);
            command.Count.ShouldBe(1);
            hero.IsPrimaryCompleted.ShouldBeTrue();
            hero.Classes.Contains(AuroraHero.PrimaryDonePseudoClass).ShouldBeTrue();
            AutomationProperties.GetName(hero.PrimaryButton!).ShouldBe(hero.PrimaryDoneLabel);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Handled_Primary_Action_Suppresses_Simulated_Completion()
    {
        var hero = new AuroraHero();
        hero.PrimaryActionInvoked += (_, e) => e.Handled = true;
        var window = Show(hero);
        try
        {
            Press(window, hero.PrimaryButton!);
            hero.IsPrimaryCompleted.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Secondary_Action_And_Shortcut_Key_File_Reports_And_Respect_Modifiers_And_TextFields()
    {
        var command = new RecorderCommand();
        var secondaryCount = 0;
        var hero = new AuroraHero { SecondaryActionCommand = command };
        hero.SecondaryActionInvoked += (_, _) => secondaryCount++;

        var input = new Input { Width = 180 };
        var host = new StackPanel { Children = { input, hero } };
        var window = Show(host);
        try
        {
            // Pressing secondary button triggers event, command and files a report.
            Press(window, hero.SecondaryButton!);
            secondaryCount.ShouldBe(1);
            command.Count.ShouldBe(1);
            hero.RoutedCount.ShouldBe(AuroraHeroDefaults.InitialRoutedToday + 1);

            // Pressing C without modifiers while focus is not in a text input files another report.
            hero.PrimaryButton!.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.C, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            secondaryCount.ShouldBe(2);
            hero.RoutedCount.ShouldBe(AuroraHeroDefaults.InitialRoutedToday + 2);

            // Modifier keys (Ctrl+C) must be ignored.
            window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.Control);
            window.KeyReleaseQwerty(PhysicalKey.C, RawInputModifiers.Control);
            Dispatcher.UIThread.RunJobs();
            secondaryCount.ShouldBe(2);

            // Focus inside an Input field must ignore the single-key shortcut.
            input.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.C, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            secondaryCount.ShouldBe(2);

            // Setting ShortcutKey to null turns off the shortcut.
            hero.ShortcutKey = null;
            hero.PrimaryButton.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.C, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            secondaryCount.ShouldBe(2);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Motion_And_Triage_Flags_Control_Aurora_Loop_And_Live_Pausing()
    {
        var hero = new AuroraHero { AuroraIntensity = 2.5 };
        hero.AuroraIntensity.ShouldBe(1.0);
        hero.AuroraIntensity = -0.5;
        hero.AuroraIntensity.ShouldBe(0.0);
        hero.AuroraIntensity = 0.85;

        // Under Off motion, both aurora loop and automatic live triage pause cleanly.
        var offWindow = Show(hero, level: ArcMotionLevel.Off);
        try
        {
            hero.Backdrop!.Loop.IsRunning.ShouldBeFalse();
            hero.IsTriagePaused.ShouldBeTrue();
        }
        finally
        {
            offWindow.Close();
        }

        // Under Reduced motion, aurora loop freezes and automatic triage pauses cleanly.
        var reducedHero = new AuroraHero();
        var reducedWindow = Show(reducedHero, level: ArcMotionLevel.Reduced);
        try
        {
            reducedHero.Backdrop!.Loop.IsRunning.ShouldBeFalse();
            reducedHero.IsTriagePaused.ShouldBeTrue();
        }
        finally
        {
            reducedWindow.Close();
        }

        // Under Full motion, toggling IsAuroraAnimated and IsTriageLive updates both loops cleanly.
        var liveHero = new AuroraHero();
        var liveWindow = Show(liveHero, level: ArcMotionLevel.Full);
        try
        {
            liveHero.Backdrop!.Loop.IsActive.ShouldBeTrue();
            liveHero.IsTriagePaused.ShouldBeFalse();

            liveHero.IsAuroraAnimated = false;
            liveHero.IsTriageLive = false;
            Dispatcher.UIThread.RunJobs();

            liveHero.Backdrop.Loop.IsActive.ShouldBeFalse();
            liveHero.Backdrop.Loop.IsRunning.ShouldBeFalse();
            liveHero.IsTriagePaused.ShouldBeTrue();
        }
        finally
        {
            liveWindow.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(1280, true, true, false, false, false)]
    [InlineData(720, true, false, true, false, false)]
    [InlineData(520, false, false, true, true, false)]
    [InlineData(340, false, false, true, true, true)]
    public void Responsive_Breakpoints_Adapt_Detail_Pane_Sidebar_And_Stacked_Actions(
        double width,
        bool expectSidebar,
        bool expectDetail,
        bool expectCompact,
        bool expectNarrow,
        bool expectStackActions)
    {
        var hero = new AuroraHero();
        var window = Show(hero, width: width, height: 860);
        try
        {
            hero.ProductWindow!.IsSidebarVisible.ShouldBe(expectSidebar);
            hero.ProductWindow.IsAutoRoutingBadgeVisible.ShouldBe(expectSidebar);
            hero.ProductWindow.IsDetailVisible.ShouldBe(expectDetail);
            hero.Classes.Contains(AuroraHero.CompactPseudoClass).ShouldBe(expectCompact);
            hero.Classes.Contains(AuroraHero.NarrowPseudoClass).ShouldBe(expectNarrow);
            hero.Classes.Contains(AuroraHero.StackActionsPseudoClass).ShouldBe(expectStackActions);
            hero.ProductWindow.Rows[0].IsInteractive.ShouldBe(expectDetail);
            hero.ProductWindow.Rows[0].IsTabStop.ShouldBe(expectDetail);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Keyboard_Arrow_Navigation_Selects_Rows_And_Shows_LazyFocusRing()
    {
        var hero = new AuroraHero();
        var window = Show(hero, width: 1280, height: 860);
        try
        {
            var rows = hero.ProductWindow!.Rows;
            rows.Count.ShouldBeGreaterThanOrEqualTo(3);

            rows[0].Focus(NavigationMethod.Tab);
            FocusRingInput.Pump();
            TestHelpers.IsFocusRingVisible(rows[0]).ShouldBeTrue();

            FocusRingInput.Press(window, PhysicalKey.ArrowDown);
            rows[1].IsFocused.ShouldBeTrue();
            hero.SelectedItem.ShouldBe(rows[1].Item);
            TestHelpers.IsFocusRingVisible(rows[1]).ShouldBeTrue();

            FocusRingInput.Press(window, PhysicalKey.End);
            rows[^1].IsFocused.ShouldBeTrue();
            hero.SelectedItem.ShouldBe(rows[^1].Item);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Renders_In_Light_And_Dark_Themes_And_Cleans_Up_On_Removal()
    {
        try
        {
            var lightRef = TestHelpers.ShowAndClose(() => new AuroraHero(), hero =>
            {
                hero.RouteNextItem();
                Dispatcher.UIThread.RunJobs();
            });
            lightRef.ShouldNotBeNull();

            await TestHelpers.ApplyAsync(TestHelpers.Dark);
            var darkRef = TestHelpers.ShowAndClose(() => new AuroraHero(), hero =>
            {
                hero.RouteNextItem();
                Dispatcher.UIThread.RunJobs();
            });
            darkRef.ShouldNotBeNull();

            TestHelpers.Collect(lightRef, darkRef);
        }
        finally
        {
            await TestHelpers.ApplyAsync(null);
        }
    }
}
