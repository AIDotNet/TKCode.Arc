using Avalonia;
using Avalonia.Automation;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Shouldly;
using TKCode.Arc.Motion;
using Xunit;

namespace TKCode.Arc.Tests.Special.Data;

/// <summary>ServerRack: default fleet, drawers, drag physics, power cycles, fault raising, keyboard and motion.</summary>
public class ServerRackTests
{
    [Fact]
    public void Spring_and_rubber_band_math_behave_as_specified()
    {
        var x = 0.0;
        var v = 0.0;
        for (var i = 0; i < 120; i++)
        {
            ServerRackMath.StepSpring(ref x, ref v, 1.0, 11.5, 0.62, 1.0 / 60.0);
        }
        x.ShouldBe(1.0, 0.02);

        ServerRackMath.RubberBand(0, 64).ShouldBe(0);
        ServerRackMath.RubberBand(1000, 64).ShouldBeLessThan(64);
        ServerRackMath.RubberBand(64, 64).ShouldBeGreaterThan(20);

        ServerRackMath.FormatPercent(0.444).ShouldBe("44%");
        ServerRackMath.FormatNetwork(1.84).ShouldBe("1.8 Gb/s");
        ServerRackMath.FormatNetwork(18.4).ShouldBe("18 Gb/s");
        ServerRackMath.FormatUptime(12).ShouldBe("Up 12 s");
        ServerRackMath.FormatUptime(300).ShouldBe("Up 5 min");
        ServerRackMath.FormatUptime(7200).ShouldBe("Up 2 h");
        ServerRackMath.FormatUptime(86400).ShouldBe("Up 1 day");
        ServerRackMath.FormatUptime(86400 * 9).ShouldBe("Up 9 days");
    }

    [AvaloniaFact]
    public void Zero_config_rack_loads_eight_default_units_with_api03_in_fault()
    {
        var rack = new ServerRack { Width = 640 };
        var window = TestHelpers.Show(rack);
        try
        {
            rack.Title.ShouldBe("Rack B4");
            rack.Location.ShouldBe("Frankfurt, hall 2, row C");
            rack.Stage.UnitStates.Count.ShouldBe(8);
            rack.Stage.UnitStates[0].Id.ShouldBe("tor-01");
            rack.Stage.UnitStates[0].Kind.ShouldBe(ServerRackUnitKind.Switch);
            rack.Stage.UnitStates[3].Id.ShouldBe("api-03");
            rack.Stage.UnitStates[3].Status.ShouldBe(ServerRackUnitStatus.Error);
            rack.Stage.UnitStates[4].Size.ShouldBe(2);
            rack.Stage.UnitStates[7].Kind.ShouldBe(ServerRackUnitKind.Storage);
            rack.Stage.UnitStates[7].Size.ShouldBe(2);
            rack.Stage.CurrentPowerDraw.ShouldBeGreaterThan(0);
            AutomationProperties.GetName(rack).ShouldBe("Rack B4");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Opening_and_closing_units_updates_state_and_raises_event()
    {
        var rack = new ServerRack { Width = 640 };
        var changes = new List<(string? OldId, string? NewId)>();
        rack.OpenUnitChanged += (_, e) => changes.Add((e.OldUnitId, e.NewUnitId));

        var window = TestHelpers.Show(rack);
        try
        {
            rack.OpenUnit("api-03");
            rack.OpenUnitId.ShouldBe("api-03");
            changes.Count.ShouldBe(1);
            changes[0].ShouldBe((null, "api-03"));

            // Under Off motion (default in headless tests), the drawer snaps immediately to open.
            var apiState = rack.Stage.UnitStates.Single(s => s.Id == "api-03");
            apiState.S.ShouldBe(1.0);
            apiState.Chart.ShouldBe(1.0);

            rack.OpenUnit("db-01");
            rack.OpenUnitId.ShouldBe("db-01");
            apiState.S.ShouldBe(0.0);
            rack.Stage.UnitStates.Single(s => s.Id == "db-01").S.ShouldBe(1.0);

            rack.CloseUnit();
            rack.OpenUnitId.ShouldBeNull();
            rack.Stage.UnitStates.Single(s => s.Id == "db-01").S.ShouldBe(0.0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Power_cycle_transitions_through_restarting_to_healthy_and_announces_recovery()
    {
        var rack = new ServerRack
        {
            Width = 640,
            RestartDuration = TimeSpan.FromMilliseconds(1000)
        };
        var powerEvents = new List<string>();
        var statusEvents = new List<(string Id, ServerRackUnitStatus Old, ServerRackUnitStatus New)>();
        rack.PowerCycleRequested += (_, e) => powerEvents.Add(e.Unit.EffectiveId);
        rack.UnitStatusChanged += (_, e) => statusEvents.Add((e.UnitId, e.OldStatus, e.NewStatus));

        var window = TestHelpers.Show(rack);
        try
        {
            rack.PowerCycle("api-03").ShouldBeTrue();
            // A second trigger while restarting is ignored.
            rack.PowerCycle("api-03").ShouldBeFalse();

            powerEvents.ShouldBe(["api-03"]);
            statusEvents.Count.ShouldBe(1);
            statusEvents[0].ShouldBe(("api-03", ServerRackUnitStatus.Error, ServerRackUnitStatus.Restarting));
            rack.Announcement.ShouldBe("Restarting api-03.");

            // Step through shutdown -> off -> boot -> online
            var state = rack.Stage.UnitStates.Single(s => s.Id == "api-03");
            rack.Stage.StepSimulationForTest(0.05);
            state.GetRestartPhase(1.0).ShouldBe(ServerRackRestartPhase.Shutdown);

            rack.Stage.StepSimulationForTest(0.15);
            state.GetRestartPhase(1.0).ShouldBe(ServerRackRestartPhase.Off);

            rack.Stage.StepSimulationForTest(0.20);
            state.GetRestartPhase(1.0).ShouldBe(ServerRackRestartPhase.Boot);

            rack.Stage.StepSimulationForTest(0.70);
            state.IsRestarting.ShouldBeFalse();
            state.Status.ShouldBe(ServerRackUnitStatus.Healthy);

            statusEvents.Count.ShouldBe(2);
            statusEvents[1].ShouldBe(("api-03", ServerRackUnitStatus.Restarting, ServerRackUnitStatus.Healthy));
            rack.Announcement.ShouldBe("api-03 is back online. All 8 healthy.");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Raising_a_fault_on_a_unit_announces_it_and_jolts_the_led()
    {
        var units = ServerRack.CreateDefaultUnits();
        units[3].Status = ServerRackUnitStatus.Healthy;
        var rack = new ServerRack { Width = 640, ItemsSource = units };

        var window = TestHelpers.Show(rack);
        try
        {
            units[1].Status = ServerRackUnitStatus.Error;
            var web01 = rack.Stage.UnitStates.Single(s => s.Id == "web-01");
            web01.Status.ShouldBe(ServerRackUnitStatus.Error);
            web01.Jolt.ShouldBe(1.0);
            rack.Announcement.ShouldBe("web-01 reports a fault. Disk latency above 400 ms on /var");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Entrance_auto_opens_faulty_unit_unless_disabled()
    {
        var rack = new ServerRack { Width = 640 };
        var window = TestHelpers.Show(rack);
        try
        {
            rack.OpenUnitId.ShouldBeNull();
            rack.Stage.StepSimulationForTest(0.8);
            rack.OpenUnitId.ShouldBe("api-03");
        }
        finally
        {
            window.Close();
        }

        var closedRack = new ServerRack { Width = 640, AutoOpenFault = false };
        var window2 = TestHelpers.Show(closedRack);
        try
        {
            closedRack.Stage.StepSimulationForTest(0.8);
            closedRack.OpenUnitId.ShouldBeNull();
        }
        finally
        {
            window2.Close();
        }
    }

    [AvaloniaFact]
    public void Full_motion_drawer_bounces_on_hard_stop_and_sways_rack()
    {
        var rack = new ServerRack { Width = 640 };
        ArcMotion.SetLevel(rack, ArcMotionLevel.Full);

        var window = TestHelpers.Show(rack);
        try
        {
            rack.OpenUnit("api-03");
            var state = rack.Stage.UnitStates.Single(s => s.Id == "api-03");
            var hitLatch = false;
            for (var i = 0; i < 90; i++)
            {
                rack.Stage.StepSimulationForTest(1.0 / 60.0);
                if (state.Click > 0.05)
                {
                    hitLatch = true;
                }
            }
            hitLatch.ShouldBeTrue();
            state.S.ShouldBe(1.0, 0.03);
            state.Screw.ShouldBeLessThan(-100.0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Keyboard_navigation_moves_between_units_opens_and_escapes()
    {
        var rack = new ServerRack { Width = 640, AutoOpenFault = false };
        var window = TestHelpers.Show(rack);
        try
        {
            var targets = rack.GetVisualDescendants()
                .OfType<ServerRackFocusTarget>()
                .Where(t => t.Kind == ServerRackTargetKind.Unit)
                .ToList();
            targets.Count.ShouldBe(8);

            targets[0].Focus(NavigationMethod.Tab).ShouldBeTrue();
            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            targets[1].IsFocused.ShouldBeTrue();

            window.KeyPressQwerty(PhysicalKey.End, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            targets[^1].IsFocused.ShouldBeTrue();

            window.KeyPressQwerty(PhysicalKey.Home, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            targets[0].IsFocused.ShouldBeTrue();

            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            rack.OpenUnitId.ShouldBe("tor-01");

            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            rack.OpenUnitId.ShouldBeNull();
            targets[0].IsFocused.ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Custom_units_and_dark_theme_render_cleanly()
    {
        var rack = new ServerRack
        {
            Width = 520,
            Title = "Rack A2",
            Location = "Amsterdam, hall 1",
            AccentBrush = Brushes.DeepSkyBlue,
            Units =
            {
                new ServerRackUnit { Id = "edge-sw", Name = "edge-sw", Role = "Top of rack switch", Kind = ServerRackUnitKind.Switch, Load = 0.3, Network = 22 },
                new ServerRackUnit { Id = "app-1", Name = "app-1", Role = "Checkout API", Load = 0.52, Memory = 0.61, Network = 1.8, UptimeDays = 12 },
                new ServerRackUnit { Id = "pg-1", Name = "pg-1", Role = "Postgres primary", Size = 2, Load = 0.66, Memory = 0.8, Network = 3.2 }
            }
        };

        var window = TestHelpers.Show(rack);
        try
        {
            rack.Stage.UnitStates.Count.ShouldBe(3);
            rack.OpenUnit("app-1");
            rack.Stage.StepSimulationForTest(0.6);
            rack.Stage.Bounds.Height.ShouldBeGreaterThan(100);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Selective_registration_enables_ServerRack_token_and_theme()
    {
        var runtime = ArcRuntime.Install(
            new Application(),
            new ArcBuilder().UseArcSpecial(s => s.UseServerRack()));

        runtime.Theme.Descriptors.Any(d => d.Identity == "ServerRack").ShouldBeTrue();
        runtime.Themes.Defines(typeof(ServerRack)).ShouldBeTrue();
    }

    [AvaloniaFact]
    public void Pointer_click_and_drag_toggle_and_slide_drawers()
    {
        var rack = new ServerRack { Width = 640, AutoOpenFault = false };
        var window = TestHelpers.Show(rack);
        try
        {
            window.Width = 720;
            window.Height = 800;
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();

            var stage = rack.Stage;
            var origin = stage.TranslatePoint(new Point(stage.WellLeft + stage.WellWidth * 0.5, stage.WellTop + 16.0), window);
            origin.ShouldNotBeNull();

            // Click first unit faceplate to open it
            window.MouseDown(origin.Value, MouseButton.Left);
            window.MouseUp(origin.Value, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            rack.OpenUnitId.ShouldBe("tor-01");

            // Click again at its slid-out faceplate position to close it
            var slidY = stage.WellTop + 16.0 + stage.LidDepth;
            var slidPoint = stage.TranslatePoint(new Point(stage.WellLeft + stage.WellWidth * 0.5, slidY), window);
            slidPoint.ShouldNotBeNull();
            window.MouseDown(slidPoint.Value, MouseButton.Left);
            window.MouseUp(slidPoint.Value, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            rack.OpenUnitId.ShouldBeNull();

            // Drag first unit faceplate downward past halfway and release to open it
            window.MouseDown(origin.Value, MouseButton.Left);
            window.MouseMove(new Point(origin.Value.X, origin.Value.Y + 12), RawInputModifiers.LeftMouseButton);
            window.MouseMove(new Point(origin.Value.X, origin.Value.Y + stage.LidDepth * 0.75), RawInputModifiers.LeftMouseButton);
            window.MouseUp(new Point(origin.Value.X, origin.Value.Y + stage.LidDepth * 0.75), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            rack.OpenUnitId.ShouldBe("tor-01");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Steady_state_simulation_step_allocates_zero_bytes_and_stage_avoids_opacity_mask()
    {
        var rack = new ServerRack { Width = 640, AutoOpenFault = false };
        ArcMotion.SetLevel(rack, ArcMotionLevel.Full);
        var window = TestHelpers.Show(rack);
        try
        {
            // Stage edge fades are drawn as lightweight top/bottom gradient overlays, never a full-stage OpacityMask SaveLayer.
            rack.Stage.OpacityMask.ShouldBeNull();

            // Warm up simulation & power-draw cache
            for (var i = 0; i < 60; i++)
            {
                rack.Stage.StepSimulationForTest(1.0 / 60.0);
            }

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 60; i++)
            {
                rack.Stage.StepSimulationForTest(1.0 / 60.0);
            }
            var after = GC.GetAllocatedBytesForCurrentThread();
            var bytesPerFrame = (after - before) / 60.0;

            // Simulation tick should be effectively allocation-free (allow tiny noise from occasional kW text tick).
            bytesPerFrame.ShouldBeLessThan(64.0);
        }
        finally
        {
            window.Close();
        }
    }
}
