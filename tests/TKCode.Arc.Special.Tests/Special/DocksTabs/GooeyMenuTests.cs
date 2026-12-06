using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using TKCode.Arc.Motion;

namespace TKCode.Arc.Tests.Special.DocksTabs;

/// <summary>
/// The gooey menu: analytical metaball bridge geometry, footprint and directional layout, pointer hit-testing and
/// outside dismissal, visibility/disabled rules, keyboard navigation and focus rings, staggered liquid springs,
/// reduced/off motion, automation peers, and clean collection cleanup.
/// </summary>
public class GooeyMenuTests
{
    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(1000.0 / 60.0);

    private static GooeyMenu Menu(GooeyMenuDirection direction = GooeyMenuDirection.Up)
    {
        var menu = new GooeyMenu { Direction = direction, Label = "Create" };
        menu.Items.Add(new GooeyMenuItem { Id = "note", Label = "Note", Glyph = ArcIcons.FileText, Shortcut = "n" });
        menu.Items.Add(new GooeyMenuItem { Id = "photo", Label = "Photo", Glyph = ArcIcons.Camera, Shortcut = "p" });
        menu.Items.Add(new GooeyMenuItem { Id = "voice", Label = "Voice memo", Glyph = ArcIcons.Mic, Shortcut = "v" });
        return menu;
    }

    private static Window Show(GooeyMenu menu, ArcMotionLevel level = ArcMotionLevel.Off)
    {
        var host = new Panel { Children = { menu } };
        var window = TestHelpers.Show(host, level);
        window.Width = 600;
        window.Height = 600;
        Dispatcher.UIThread.RunJobs();
        Render();
        return window;
    }

    private static void Render()
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static Point InWindow(GooeyMenu menu, Window window, Point localPoint) =>
        menu.TranslatePoint(localPoint, window)!.Value;

    private static Point TriggerInWindow(GooeyMenu menu, Window window) =>
        InWindow(menu, window, new Point(menu.Bounds.Width / 2.0, menu.Bounds.Height / 2.0));

    private static Point BubbleInWindow(GooeyMenu menu, Window window, int visibleIndex) =>
        InWindow(menu, window, menu.BubbleCenter(visibleIndex));

    // --- analytical metaball math ----------------------------------------------------------------------------------

    [Fact]
    public void Metaball_bridge_narrows_smoothly_and_pinches_off_cleanly_at_the_threshold()
    {
        const double r1 = 28.0;
        const double r2 = 22.4;
        const double gap = 14.0;
        var reach = GooeyMenuMetaball.BridgeReach(r1, r2, gap);
        // Cleanly separated at the 14 px rest gap, yet reachable when a hovered bubble swells 12% (~11.3 px gap).
        reach.ShouldBeLessThan(gap);
        reach.ShouldBeGreaterThan(11.35);

        // Concentric / contained circle produces no bridge.
        GooeyMenuMetaball.TryComputeBridge(new Point(0, 0), r1, new Point(3, 0), r2, reach, out _).ShouldBeFalse();

        // Overlapping circles produce a smooth thick liquid fillet.
        GooeyMenuMetaball.TryComputeBridge(new Point(0, 0), r1, new Point(30, 0), r2, reach, out var overlap).ShouldBeTrue();
        overlap.WaistHalfWidth.ShouldBeGreaterThan(10.0);
        overlap.SeparationRatio.ShouldBe(0.0);

        // As the circles pull apart from touching to just before snap-off, the waist thins monotonically without crossing 0.
        var previousWaist = double.PositiveInfinity;
        var sumR = r1 + r2;
        for (var step = 0; step <= 18; step++)
        {
            var frac = step / 20.0;
            var dist = sumR + reach * frac;
            GooeyMenuMetaball.TryComputeBridge(new Point(0, 0), r1, new Point(dist, 0), r2, reach, out var bridge).ShouldBeTrue();
            bridge.WaistHalfWidth.ShouldBeGreaterThan(0.0);
            bridge.WaistHalfWidth.ShouldBeLessThan(previousWaist);
            previousWaist = bridge.WaistHalfWidth;
        }

        // Right before snap-off, the neck has pinched very thin; at or past threshold, it snaps cleanly.
        GooeyMenuMetaball.TryComputeBridge(new Point(0, 0), r1, new Point(sumR + reach * 0.96, 0), r2, reach, out var nearSnap).ShouldBeTrue();
        nearSnap.WaistHalfWidth.ShouldBeLessThan(1.5);
        GooeyMenuMetaball.TryComputeBridge(new Point(0, 0), r1, new Point(sumR + reach, 0), r2, reach, out _).ShouldBeFalse();
        GooeyMenuMetaball.TryComputeBridge(new Point(0, 0), r1, new Point(sumR + gap, 0), r2, reach, out _).ShouldBeFalse();
    }

    [Fact]
    public void Metaball_bridge_is_rotationally_invariant_in_all_four_directions()
    {
        const double r1 = 28.0;
        const double r2 = 22.4;
        const double d = 55.0;
        const double reach = 12.8;

        GooeyMenuMetaball.TryComputeBridge(new Point(0, 0), r1, new Point(0, -d), r2, reach, out var up).ShouldBeTrue();
        GooeyMenuMetaball.TryComputeBridge(new Point(0, 0), r1, new Point(0, d), r2, reach, out var down).ShouldBeTrue();
        GooeyMenuMetaball.TryComputeBridge(new Point(0, 0), r1, new Point(-d, 0), r2, reach, out var left).ShouldBeTrue();
        GooeyMenuMetaball.TryComputeBridge(new Point(0, 0), r1, new Point(d, 0), r2, reach, out var right).ShouldBeTrue();

        down.WaistHalfWidth.ShouldBe(up.WaistHalfWidth, 1e-9);
        left.WaistHalfWidth.ShouldBe(up.WaistHalfWidth, 1e-9);
        right.WaistHalfWidth.ShouldBe(up.WaistHalfWidth, 1e-9);
    }

    // --- footprint, state and directional geometry -----------------------------------------------------------------

    [AvaloniaFact]
    public void Root_takes_only_the_trigger_footprint_and_toggles_open_state_and_events()
    {
        var menu = Menu();
        var events = new List<bool>();
        menu.IsOpenChanged += (_, e) => events.Add(e.IsOpen);
        var window = Show(menu);
        try
        {
            menu.Bounds.Size.ShouldBe(new Size(56, 56));
            menu.IsOpen.ShouldBeFalse();
            menu.TriggerRotation.ShouldBe(0.0);
            menu.Classes.Contains(GooeyMenu.OpenPseudoClass).ShouldBeFalse();
            // Closed actions are inert and cannot be hit-tested.
            menu.HitTestAt(new Point(28, -36)).ShouldBe(GooeyMenu.HitNone);
            menu.HitTestAt(new Point(28, 28)).ShouldBe(GooeyMenu.HitTrigger);

            menu.Open();
            Dispatcher.UIThread.RunJobs();
            menu.IsOpen.ShouldBeTrue();
            menu.Bounds.Size.ShouldBe(new Size(56, 56));
            menu.TriggerRotation.ShouldBe(45.0);
            menu.Classes.Contains(GooeyMenu.OpenPseudoClass).ShouldBeTrue();
            menu.HitTestAt(menu.BubbleCenter(0)).ShouldBe(0);
            menu.HitTestAt(menu.BubbleCenter(2)).ShouldBe(2);

            menu.Toggle();
            Dispatcher.UIThread.RunJobs();
            menu.IsOpen.ShouldBeFalse();
            menu.TriggerRotation.ShouldBe(0.0);
            menu.HitTestAt(new Point(28, -36)).ShouldBe(GooeyMenu.HitNone);
            events.ShouldBe([true, false]);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Directions_place_the_first_bubble_nearest_the_trigger_at_80_percent_size()
    {
        var menu = Menu();
        var window = Show(menu);
        try
        {
            menu.Open();
            Dispatcher.UIThread.RunJobs();

            // Default Up: first bubble is at triggerY - (28 + 14 + 22.4) = 28 - 64.4 = -36.4, radius = 22.4.
            menu.BubbleRadius(0).ShouldBe(22.4, 0.05);
            menu.BubbleCenter(0).X.ShouldBe(28.0, 0.01);
            menu.BubbleCenter(0).Y.ShouldBe(28.0 - 64.4, 0.05);
            menu.BubbleCenter(1).Y.ShouldBeLessThan(menu.BubbleCenter(0).Y);
            menu.BubbleCenter(2).Y.ShouldBeLessThan(menu.BubbleCenter(1).Y);

            menu.Direction = GooeyMenuDirection.Down;
            Dispatcher.UIThread.RunJobs();
            menu.BubbleCenter(0).Y.ShouldBe(28.0 + 64.4, 0.05);
            menu.BubbleCenter(2).Y.ShouldBeGreaterThan(menu.BubbleCenter(1).Y);

            menu.Direction = GooeyMenuDirection.Left;
            Dispatcher.UIThread.RunJobs();
            menu.BubbleCenter(0).X.ShouldBe(28.0 - 64.4, 0.05);
            menu.BubbleCenter(0).Y.ShouldBe(28.0, 0.01);
            menu.BubbleCenter(2).X.ShouldBeLessThan(menu.BubbleCenter(1).X);

            menu.Direction = GooeyMenuDirection.Right;
            Dispatcher.UIThread.RunJobs();
            menu.BubbleCenter(0).X.ShouldBe(28.0 + 64.4, 0.05);
            menu.BubbleCenter(2).X.ShouldBeGreaterThan(menu.BubbleCenter(1).X);
        }
        finally
        {
            window.Close();
        }
    }

    // --- pointer interaction, commands and outside dismissal -------------------------------------------------------

    [AvaloniaFact]
    public void Clicking_the_trigger_opens_and_clicking_a_bubble_invokes_its_event_and_command()
    {
        var menu = Menu();
        object? commandParam = null;
        var photoItem = menu.Items[1];
        photoItem.CommandParameter = "cam-1";
        photoItem.Command = new RelayCommandProbe(p => commandParam = p);

        GooeyMenuItemInvokedEventArgs? invoked = null;
        menu.ItemInvoked += (_, e) => invoked = e;

        var window = Show(menu);
        try
        {
            var trigger = TriggerInWindow(menu, window);
            window.MouseDown(trigger, MouseButton.Left);
            window.MouseUp(trigger, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Render();
            menu.IsOpen.ShouldBeTrue();

            var photoCenter = BubbleInWindow(menu, window, 1);
            window.MouseDown(photoCenter, MouseButton.Left);
            window.MouseUp(photoCenter, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            invoked.ShouldNotBeNull();
            invoked!.Item.ShouldBeSameAs(photoItem);
            invoked.Index.ShouldBe(1);
            commandParam.ShouldBe("cam-1");
            menu.IsOpen.ShouldBeFalse();
            // Pointer activation should not show the keyboard focus ring.
            TestHelpers.IsFocusRingVisible(menu).ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Clicking_outside_closes_when_configured_and_stays_open_when_disabled()
    {
        var menu = Menu();
        var window = Show(menu);
        try
        {
            menu.Open();
            Dispatcher.UIThread.RunJobs();
            Render();

            window.MouseDown(new Point(20, 20), MouseButton.Left);
            window.MouseUp(new Point(20, 20), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            menu.IsOpen.ShouldBeFalse();

            menu.CloseOnOutsideClick = false;
            menu.Open();
            Dispatcher.UIThread.RunJobs();
            Render();

            window.MouseDown(new Point(20, 20), MouseButton.Left);
            window.MouseUp(new Point(20, 20), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            menu.IsOpen.ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    // --- visibility and disabled items -----------------------------------------------------------------------------

    [AvaloniaFact]
    public void Hidden_items_take_no_slot_and_disabled_items_are_inert_and_skipped_by_keyboard()
    {
        var menu = Menu();
        menu.Items.Add(new GooeyMenuItem { Id = "delete", Label = "Delete", Glyph = ArcIcons.Trash2, IsDanger = true });
        menu.Items[1].IsVisible = false; // Photo hidden -> takes no slot.
        menu.Items[2].IsEnabled = false; // Voice disabled -> keeps slot 1, skipped by keyboard and clicks.

        var invoked = new List<GooeyMenuItem>();
        menu.ItemInvoked += (_, e) => invoked.Add(e.Item);

        var window = Show(menu);
        try
        {
            menu.VisibleCount.ShouldBe(3);
            menu.Open();
            Dispatcher.UIThread.RunJobs();
            Render();

            // Clicking disabled Voice (visible index 1) does nothing and leaves menu open.
            var disabledCenter = BubbleInWindow(menu, window, 1);
            window.MouseDown(disabledCenter, MouseButton.Left);
            window.MouseUp(disabledCenter, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            invoked.ShouldBeEmpty();
            menu.IsOpen.ShouldBeTrue();

            menu.Close();
            Dispatcher.UIThread.RunJobs();

            // Keyboard navigation starts at visible 0 (Note), ArrowUp skips disabled visible 1 (Voice) to visible 2 (Delete).
            menu.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            menu.FocusedVisibleIndex.ShouldBe(0);

            window.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            menu.FocusedVisibleIndex.ShouldBe(2);

            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            invoked.Count.ShouldBe(1);
            invoked[0].Id.ShouldBe("delete");
        }
        finally
        {
            window.Close();
        }
    }

    // --- keyboard navigation, shortcuts and focus rings ------------------------------------------------------------

    [AvaloniaFact]
    public void Keyboard_opens_wraps_supports_home_end_shortcuts_escape_and_tab()
    {
        var menu = Menu();
        var nextButton = new Avalonia.Controls.Button { Content = "Next" };
        var panel = new StackPanel { Children = { menu, nextButton } };
        var window = TestHelpers.Show(panel);
        window.Width = 600;
        window.Height = 600;
        Dispatcher.UIThread.RunJobs();
        try
        {
            var invoked = new List<string?>();
            menu.ItemInvoked += (_, e) => invoked.Add(e.Item.Id);

            // ArrowUp on closed trigger opens onto first action.
            menu.Focus(NavigationMethod.Tab);
            TestHelpers.IsFocusRingVisible(menu).ShouldBeTrue();
            window.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            menu.IsOpen.ShouldBeTrue();
            menu.FocusedVisibleIndex.ShouldBe(0);
            // Trigger focus ring yields while a satellite action carries keyboard focus.
            TestHelpers.IsFocusRingVisible(menu).ShouldBeFalse();

            // ArrowUp walks outward (0 -> 1 -> 2 -> wraps to 0).
            window.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
            menu.FocusedVisibleIndex.ShouldBe(1);
            window.KeyPressQwerty(PhysicalKey.End, RawInputModifiers.None);
            menu.FocusedVisibleIndex.ShouldBe(2);
            window.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
            menu.FocusedVisibleIndex.ShouldBe(0);
            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            menu.FocusedVisibleIndex.ShouldBe(2);
            window.KeyPressQwerty(PhysicalKey.Home, RawInputModifiers.None);
            menu.FocusedVisibleIndex.ShouldBe(0);

            // Escape closes and returns keyboard focus (with focus ring) to the trigger.
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            menu.IsOpen.ShouldBeFalse();
            menu.FocusedVisibleIndex.ShouldBe(-1);
            window.FocusManager!.GetFocusedElement().ShouldBeSameAs(menu);
            TestHelpers.IsFocusRingVisible(menu).ShouldBeTrue();

            // Space opens, shortcut "p" invokes Photo directly.
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            menu.IsOpen.ShouldBeTrue();
            window.KeyPressQwerty(PhysicalKey.P, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            invoked.ShouldBe(["photo"]);
            menu.IsOpen.ShouldBeFalse();

            // Tab while open closes the menu and moves focus on.
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            menu.IsOpen.ShouldBeTrue();
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            menu.IsOpen.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    // --- label visibility rules ------------------------------------------------------------------------------------

    [AvaloniaFact]
    public void Vertical_menus_show_all_labels_and_horizontal_menus_show_only_hovered_or_focused_label()
    {
        var menu = Menu(GooeyMenuDirection.Up);
        var window = Show(menu);
        try
        {
            menu.Open();
            Dispatcher.UIThread.RunJobs();
            menu.LabelOpacity(0).ShouldBe(1.0);
            menu.LabelOpacity(1).ShouldBe(1.0);
            menu.LabelOpacity(2).ShouldBe(1.0);

            // Switch to horizontal: labels hide until hovered or keyboard focused.
            menu.Direction = GooeyMenuDirection.Right;
            Dispatcher.UIThread.RunJobs();
            Render();
            menu.LabelOpacity(0).ShouldBe(0.0);
            menu.LabelOpacity(1).ShouldBe(0.0);
            menu.LabelOpacity(2).ShouldBe(0.0);

            window.MouseMove(BubbleInWindow(menu, window, 1), RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            menu.LabelOpacity(0).ShouldBe(0.0);
            menu.LabelOpacity(1).ShouldBe(1.0);
            menu.LabelOpacity(2).ShouldBe(0.0);
        }
        finally
        {
            window.Close();
        }
    }

    // --- full, reduced and off motion ------------------------------------------------------------------------------

    [AvaloniaFact]
    public void Full_motion_buds_out_with_stagger_overshoot_liquid_bridges_hover_swell_and_reverse_close()
    {
        var clock = new ManualFrameClock();
        using var _ = clock.Install();
        var menu = Menu();
        var window = Show(menu, ArcMotionLevel.Full);
        try
        {
            menu.Open();
            Dispatcher.UIThread.RunJobs();

            // Mid-bud-out at 70 ms: staggered travel (0 > 1 > 2) and active metaball neck connecting budding bubbles.
            clock.Advance(TimeSpan.FromMilliseconds(70), Frame);
            Dispatcher.UIThread.RunJobs();
            menu.BubbleTravel(0).ShouldBeGreaterThan(menu.BubbleTravel(1));
            menu.BubbleTravel(1).ShouldBeGreaterThanOrEqualTo(menu.BubbleTravel(2));
            menu.HasActiveBridge.ShouldBeTrue();
            menu.TriggerRotation.ShouldBeGreaterThan(0.0);
            menu.TriggerRotation.ShouldBeLessThan(45.0);

            // Sample peak overshoot of the bounce-0.32 spring on bubble 0.
            var peakTravel = menu.BubbleTravel(0);
            for (var step = 0; step < 30; step++)
            {
                clock.Advance(Frame, Frame);
                peakTravel = Math.Max(peakTravel, menu.BubbleTravel(0));
            }
            peakTravel.ShouldBeGreaterThan(1.01);

            // Fully settled: cleanly pinched off (no bridge), rotation at 45 deg, loop asleep.
            clock.Advance(TimeSpan.FromSeconds(2), Frame);
            Dispatcher.UIThread.RunJobs();
            menu.BubbleTravel(2).ShouldBe(1.0, 0.01);
            menu.TriggerRotation.ShouldBe(45.0, 0.05);
            menu.HasActiveBridge.ShouldBeFalse();
            menu.IsMotionRunning.ShouldBeFalse();
            Render();

            // Hovering bubble 1 swells it 12% and creates an organic liquid bulge toward its neighbours.
            var b1 = BubbleInWindow(menu, window, 1);
            window.MouseMove(b1, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            clock.Advance(TimeSpan.FromMilliseconds(600), Frame);
            Dispatcher.UIThread.RunJobs();
            menu.BubbleRadius(1).ShouldBe(22.4 * 1.12, 0.15);
            menu.HasActiveBridge.ShouldBeTrue();

            // Pressing bubble 1 dips its scale below 1.0.
            window.MouseDown(b1, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            clock.Advance(TimeSpan.FromMilliseconds(300), Frame);
            Dispatcher.UIThread.RunJobs();
            menu.BubbleRadius(1).ShouldBeLessThan(22.4);
            // Release off-target so menu stays open before testing reverse close.
            window.MouseUp(new Point(20, 20), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            clock.Advance(TimeSpan.FromSeconds(1), Frame);

            // Closing pulls bubbles back in reverse order (outermost bubble 2 starts before bubble 0) without negative overshoot.
            menu.Close();
            Dispatcher.UIThread.RunJobs();
            clock.Advance(TimeSpan.FromMilliseconds(55), Frame);
            Dispatcher.UIThread.RunJobs();
            menu.BubbleTravel(2).ShouldBeLessThan(menu.BubbleTravel(0));

            clock.Advance(TimeSpan.FromMilliseconds(120), Frame);
            Dispatcher.UIThread.RunJobs();
            menu.HasActiveBridge.ShouldBeTrue();

            clock.Advance(TimeSpan.FromSeconds(2), Frame);
            Dispatcher.UIThread.RunJobs();
            menu.BubbleTravel(0).ShouldBe(0.0, 0.005);
            menu.TriggerRotation.ShouldBe(0.0, 0.05);
            menu.HasActiveBridge.ShouldBeFalse();
            menu.IsMotionRunning.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Reduced_motion_fades_in_place_without_metaball_bridges_or_travel()
    {
        var clock = new ManualFrameClock();
        using var _ = clock.Install();
        var menu = Menu();
        var window = Show(menu, ArcMotionLevel.Reduced);
        try
        {
            menu.Open();
            Dispatcher.UIThread.RunJobs();
            clock.Advance(TimeSpan.FromMilliseconds(60), Frame);
            Dispatcher.UIThread.RunJobs();

            menu.BubbleTravel(0).ShouldBe(1.0);
            menu.BubbleTravel(2).ShouldBe(1.0);
            menu.BubbleOpacity(0).ShouldBeGreaterThan(0.0);
            menu.BubbleOpacity(0).ShouldBeLessThan(1.0);
            menu.HasActiveBridge.ShouldBeFalse();
            menu.TriggerRotation.ShouldBe(45.0);

            clock.Advance(TimeSpan.FromMilliseconds(400), Frame);
            Dispatcher.UIThread.RunJobs();
            menu.BubbleOpacity(2).ShouldBe(1.0);
        }
        finally
        {
            window.Close();
        }
    }

    // --- accessibility and dynamic ItemsSource cleanup -------------------------------------------------------------

    [AvaloniaFact]
    public void Automation_exposes_expand_collapse_and_only_lists_menu_items_while_open()
    {
        var menu = Menu();
        var window = Show(menu);
        try
        {
            AutomationProperties.GetName(menu).ShouldBe("Create");
            var peer = ControlAutomationPeer.CreatePeerForElement(menu);
            var expand = peer.GetProvider<IExpandCollapseProvider>().ShouldNotBeNull();
            expand.ShowsMenu.ShouldBeTrue();
            expand.ExpandCollapseState.ShouldBe(ExpandCollapseState.Collapsed);
            peer.GetChildren().ShouldBeEmpty();

            expand.Expand();
            Dispatcher.UIThread.RunJobs();
            menu.IsOpen.ShouldBeTrue();
            expand.ExpandCollapseState.ShouldBe(ExpandCollapseState.Expanded);

            var children = peer.GetChildren();
            children.Count.ShouldBe(3);
            children[0].GetName().ShouldBe("Note");
            children[0].GetAutomationControlType().ShouldBe(AutomationControlType.MenuItem);

            GooeyMenuItem? invoked = null;
            menu.ItemInvoked += (_, e) => invoked = e.Item;
            var invokeProvider = children[2].GetProvider<IInvokeProvider>().ShouldNotBeNull();
            invokeProvider.Invoke();
            Dispatcher.UIThread.RunJobs();
            invoked.ShouldBeSameAs(menu.Items[2]);
            menu.IsOpen.ShouldBeFalse();
            peer.GetChildren().ShouldBeEmpty();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ItemsSource_updates_live_and_detaching_releases_collection_subscriptions()
    {
        var source = new AvaloniaList<GooeyMenuItem>
        {
            new() { Id = "a", Label = "Alpha", Glyph = ArcIcons.FileText },
            new() { Id = "b", Label = "Beta", Glyph = ArcIcons.Camera }
        };

        var weak = TestHelpers.ShowAndClose(
            () => new GooeyMenu { ItemsSource = source },
            whileShown: menu =>
            {
                menu.VisibleCount.ShouldBe(2);
                source.Add(new GooeyMenuItem { Id = "c", Label = "Gamma", Glyph = ArcIcons.Mic });
                menu.VisibleCount.ShouldBe(3);
                source[0].IsVisible = false;
                menu.VisibleCount.ShouldBe(2);
            });

        TestHelpers.Collect(weak);
        weak.IsAlive.ShouldBeFalse();
    }

    private sealed class RelayCommandProbe : System.Windows.Input.ICommand
    {
        private readonly Action<object?> _run;

        public RelayCommandProbe(Action<object?> run) => _run = run;

        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => _run(parameter);
    }
}
