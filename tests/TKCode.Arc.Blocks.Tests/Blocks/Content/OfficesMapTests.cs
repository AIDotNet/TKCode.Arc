using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using TKCode.Arc.Motion;

namespace TKCode.Arc.Tests.Blocks.Content;

public class OfficesMapTests
{
    // Monday 2026-11-09 15:00 UTC:
    //   SF (-8) = 7:00 AM (closed), NY (-5) = 10:00 AM (open), London (0) = 3:00 PM (open),
    //   Berlin (+1) = 4:00 PM (open), Tokyo (+9) = 12:00 AM Tue (closed), Sydney (+11 AEDT) = 2:00 AM Tue (closed).
    private static readonly DateTimeOffset s_monday15Utc = new(2026, 11, 9, 15, 0, 0, TimeSpan.Zero);

    // Monday 2026-11-09 02:00 UTC:
    //   Tokyo (+9) = 11:00 AM (open), Sydney (+11) = 1:00 PM (open); SF/NY/London/Berlin closed.
    private static readonly DateTimeOffset s_monday02Utc = new(2026, 11, 9, 2, 0, 0, TimeSpan.Zero);

    // Saturday 2026-11-14 15:00 UTC: all offices closed on weekends.
    private static readonly DateTimeOffset s_saturday15Utc = new(2026, 11, 14, 15, 0, 0, TimeSpan.Zero);

    private static Window Show(Control control, double width = 1120, double height = 840, ArcMotionLevel level = ArcMotionLevel.Off)
    {
        var window = TestHelpers.Show(control, level);
        window.Width = width;
        window.Height = height;
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    #region World geometry, solar daylight & clock math

    [Fact]
    public void WorldData_LandMask_Recognizes_Major_Continents_And_Oceans()
    {
        // Major cities lie on land.
        OfficesMapWorldData.IsLand(37.7749, -122.4194).ShouldBeTrue();  // San Francisco
        OfficesMapWorldData.IsLand(40.7128, -74.0060).ShouldBeTrue();   // New York
        OfficesMapWorldData.IsLand(51.5074, -0.1278).ShouldBeTrue();    // London
        OfficesMapWorldData.IsLand(52.5200, 13.4050).ShouldBeTrue();    // Berlin
        OfficesMapWorldData.IsLand(35.6762, 139.6503).ShouldBeTrue();   // Tokyo
        OfficesMapWorldData.IsLand(-33.8688, 151.2093).ShouldBeTrue();  // Sydney
        OfficesMapWorldData.IsLand(-23.5505, -46.6333).ShouldBeTrue();  // São Paulo

        // Open ocean points are water.
        OfficesMapWorldData.IsLand(0.0, -150.0).ShouldBeFalse();        // Central Pacific
        OfficesMapWorldData.IsLand(28.0, -42.0).ShouldBeFalse();        // Mid-Atlantic
        OfficesMapWorldData.IsLand(-20.0, 80.0).ShouldBeFalse();        // Indian Ocean
        OfficesMapWorldData.IsLand(-75.0, 0.0).ShouldBeFalse();         // Below map crop
    }

    [Fact]
    public void WorldData_Robinson_Projection_RoundTrips_And_Builds_Dot_Grids()
    {
        var samples = new (double Lat, double Lon)[]
        {
            (0.0, 0.0),
            (37.77, -122.42),
            (51.51, -0.13),
            (-33.87, 151.21),
            (64.15, -21.94)
        };

        foreach (var (lat, lon) in samples)
        {
            var (u, v) = OfficesMapWorldData.Project(lat, lon);
            u.ShouldBeInRange(0.0, 1.0);
            v.ShouldBeInRange(0.0, 1.0);
            OfficesMapWorldData.TryUnproject(u, v, out var backLat, out var backLon).ShouldBeTrue();
            Math.Abs(backLat - lat).ShouldBeLessThan(0.05);
            Math.Abs(backLon - lon).ShouldBeLessThan(0.05);
        }

        OfficesMapWorldData.DesktopDots.Length.ShouldBeGreaterThan(1000);
        OfficesMapWorldData.CompactDots.Length.ShouldBeGreaterThan(400);
        OfficesMapWorldData.DesktopDots.Length.ShouldBeGreaterThan(OfficesMapWorldData.CompactDots.Length);
    }

    [Fact]
    public void WorldData_SolarState_Matches_Solstices_Equinoxes_And_Daylight_Hemispheres()
    {
        var juneSolstice = OfficesMapWorldData.ComputeSolarState(new DateTimeOffset(2026, 6, 21, 12, 0, 0, TimeSpan.Zero));
        juneSolstice.DeclinationDeg.ShouldBeInRange(23.2, 23.6);
        juneSolstice.SubsolarLongitudeDeg.ShouldBeInRange(-2.0, 2.0);

        var decSolstice = OfficesMapWorldData.ComputeSolarState(new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero));
        decSolstice.DeclinationDeg.ShouldBeInRange(-23.6, -23.2);

        var vernalEquinox = OfficesMapWorldData.ComputeSolarState(new DateTimeOffset(2026, 3, 20, 12, 0, 0, TimeSpan.Zero));
        Math.Abs(vernalEquinox.DeclinationDeg).ShouldBeLessThan(0.5);

        // At 12:00 UTC (equinox), London is near solar noon (daylight bucket 5) while Sydney is midnight (bucket 0).
        var londonSin = OfficesMapWorldData.SolarAltitudeSin(51.5074, -0.1278, in vernalEquinox);
        var sydneySin = OfficesMapWorldData.SolarAltitudeSin(-33.8688, 151.2093, in vernalEquinox);
        londonSin.ShouldBeGreaterThan(0.5);
        sydneySin.ShouldBeLessThan(-0.5);
        OfficesMapWorldData.DaylightBucket(londonSin).ShouldBe(OfficesMapWorldData.DaylightBuckets - 1);
        OfficesMapWorldData.DaylightBucket(sydneySin).ShouldBe(0);

        // At 02:00 UTC, Tokyo and Sydney are in daylight while London is in night.
        var at02 = OfficesMapWorldData.ComputeSolarState(s_monday02Utc);
        OfficesMapWorldData.SolarAltitudeSin(35.6762, 139.6503, in at02).ShouldBeGreaterThan(0.3);
        OfficesMapWorldData.SolarAltitudeSin(-33.8688, 151.2093, in at02).ShouldBeGreaterThan(0.3);
        OfficesMapWorldData.SolarAltitudeSin(51.5074, -0.1278, in at02).ShouldBeLessThan(-0.3);
    }

    [Fact]
    public void OfficeClock_Evaluates_Open_AfterHours_Weekend_And_Offset_Fallback()
    {
        var sun = OfficesMapWorldData.ComputeSolarState(s_monday15Utc);

        var london = new OfficeLocation { Id = "lon", City = "London", Latitude = 51.51, Longitude = -0.13, TimeZoneId = "UTC" };
        var openState = OfficeClock.Evaluate(london, s_monday15Utc, 9, 18, in sun);
        openState.IsOpen.ShouldBeTrue();
        openState.IsWeekend.ShouldBeFalse();
        openState.FormattedTime.ShouldBe("3:00 PM");
        openState.UtcOffsetLabel.ShouldBe("UTC");
        openState.StatusText.ShouldBe("Open · until 6pm");

        // Same office after hours (20:00 UTC).
        var afterHours = OfficeClock.Evaluate(london, new DateTimeOffset(2026, 11, 9, 20, 0, 0, TimeSpan.Zero), 9, 18, in sun);
        afterHours.IsOpen.ShouldBeFalse();
        afterHours.StatusText.ShouldContain("After hours");

        // Weekend counts as closed even during 9-18 local time.
        var weekend = OfficeClock.Evaluate(london, s_saturday15Utc, 9, 18, in sun);
        weekend.IsOpen.ShouldBeFalse();
        weekend.IsWeekend.ShouldBeTrue();

        // Unknown TimeZoneId falls back cleanly to UtcOffset.
        var offsetFallback = new OfficeLocation
        {
            Id = "fb",
            City = "Fallback",
            TimeZoneId = "Invalid/Zone",
            UtcOffset = TimeSpan.FromHours(-5)
        };
        var fallbackState = OfficeClock.Evaluate(offsetFallback, s_monday15Utc, 9, 18, in sun);
        fallbackState.FormattedTime.ShouldBe("10:00 AM");
        fallbackState.UtcOffsetLabel.ShouldBe("UTC-5");
        fallbackState.IsOpen.ShouldBeTrue();

        // Neither TimeZoneId nor UtcOffset produces graceful unavailable text.
        var unknown = new OfficeLocation { Id = "u", City = "Unknown", TimeZoneId = "Invalid/Zone" };
        var unknownState = OfficeClock.Evaluate(unknown, s_monday15Utc, 9, 18, in sun);
        unknownState.FormattedTime.ShouldBe("--:--");
        unknownState.IsOpen.ShouldBeFalse();
    }

    [Fact]
    public void FloatingCardRect_Clamps_Inside_Stage_At_All_Edges_And_Corners()
    {
        var stage = new Size(960, 440);
        var card = new Size(316, 220);
        const double margin = 12;

        var anchors = new[]
        {
            new Point(10, 10),
            new Point(950, 10),
            new Point(10, 430),
            new Point(950, 430),
            new Point(480, 220)
        };

        foreach (var anchor in anchors)
        {
            var rect = OfficesMapStagePanel.ComputeFloatingCardRect(anchor, stage, card, margin);
            rect.Left.ShouldBeGreaterThanOrEqualTo(margin);
            rect.Top.ShouldBeGreaterThanOrEqualTo(margin);
            rect.Right.ShouldBeLessThanOrEqualTo(stage.Width - margin + 0.001);
            rect.Bottom.ShouldBeLessThanOrEqualTo(stage.Height - margin + 0.001);
        }

        // Eastern anchor flips card to the left of the anchor.
        var eastAnchor = new Point(780, 220);
        var eastRect = OfficesMapStagePanel.ComputeFloatingCardRect(eastAnchor, stage, card, margin);
        eastRect.Right.ShouldBeLessThan(eastAnchor.X);

        // Western anchor places card to the right of the anchor.
        var westAnchor = new Point(140, 220);
        var westRect = OfficesMapStagePanel.ComputeFloatingCardRect(westAnchor, stage, card, margin);
        westRect.Left.ShouldBeGreaterThan(westAnchor.X);
    }

    [Fact]
    public void FormatOpenSummary_Covers_All_States()
    {
        OfficesMap.FormatOpenSummary(0, 0, 0).ShouldBe("No offices listed");
        OfficesMap.FormatOpenSummary(0, 6, 158).ShouldBe("All offices after hours · 158 people");
        OfficesMap.FormatOpenSummary(3, 6, 158).ShouldBe("3 of 6 offices open · 158 people");
        OfficesMap.FormatOpenSummary(6, 6, 158).ShouldBe("All 6 offices open · 158 people");
        OfficesMap.FormatOpenSummary(1, 1, 1).ShouldBe("1 office open now · 1 person");
    }

    #endregion

    #region Control behavior, selection & deterministic clock

    [AvaloniaFact]
    public void Defaults_Show_Six_Global_Offices_Ordered_West_To_East_And_Select_Headquarters()
    {
        var selectionEvents = 0;
        var map = new OfficesMap { ReferenceTimeUtc = s_monday15Utc };
        map.SelectionChanged += (_, _) => selectionEvents++;

        var window = Show(map);
        try
        {
            map.EffectiveOffices.Select(o => o.Id).ShouldBe(
                ["san-francisco", "new-york", "london", "berlin", "tokyo", "sydney"]);
            map.SelectedOfficeId.ShouldBe("san-francisco");
            map.SelectedOffice.ShouldNotBeNull();
            map.SelectedOffice!.IsHeadquarters.ShouldBeTrue();
            selectionEvents.ShouldBe(0);

            map.TotalHeadcount.ShouldBe(158);
            map.Markers.Count.ShouldBe(6);
            map.Stage!.IsFloatingCardVisible.ShouldBeTrue();
            map.FloatingCard!.City.ShouldBe("San Francisco");
            map.FloatingCard.IsHeadquarters.ShouldBeTrue();
            map.FloatingCard.TeamAvatars.ShouldNotBeNull();
            map.Canvas!.DotCount.ShouldBeGreaterThan(1000);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Explicit_Null_SelectedOfficeId_Starts_With_Card_Closed()
    {
        var map = new OfficesMap
        {
            ReferenceTimeUtc = s_monday15Utc,
            SelectedOfficeId = null
        };

        var window = Show(map);
        try
        {
            map.SelectedOfficeId.ShouldBeNull();
            map.SelectedOffice.ShouldBeNull();
            map.Stage!.IsFloatingCardVisible.ShouldBeFalse();
            map.Classes.Contains(OfficesMap.HasSelectionPseudoClass).ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ReferenceTimeUtc_And_OpenHours_Deterministically_Update_Open_Count_And_Card()
    {
        var map = new OfficesMap { ReferenceTimeUtc = s_monday15Utc };
        var window = Show(map);
        try
        {
            // At Monday 15:00 UTC: NY (10am), London (3pm), Berlin (4pm) are open = 3 offices.
            map.OpenOfficeCount.ShouldBe(3);
            map.Classes.Contains(OfficesMap.HasOpenOfficesPseudoClass).ShouldBeTrue();
            map.OpenSummaryText.ShouldContain("3 of 6 offices open");

            // Shift to Monday 02:00 UTC: Tokyo (11am) and Sydney (1pm) are open = 2 offices.
            map.ReferenceTimeUtc = s_monday02Utc;
            Dispatcher.UIThread.RunJobs();
            map.OpenOfficeCount.ShouldBe(2);
            map.SelectOffice("tokyo").ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            map.FloatingCard!.IsOpen.ShouldBeTrue();
            map.FloatingCard.LocalTime.ShouldBe("11:00 AM");

            // Narrow open hours so 11:00 AM is outside [12, 18).
            map.OpenHourStart = 12;
            Dispatcher.UIThread.RunJobs();
            map.FloatingCard.IsOpen.ShouldBeFalse();

            // Weekend: 0 offices open.
            map.OpenHourStart = 9;
            map.ReferenceTimeUtc = s_saturday15Utc;
            Dispatcher.UIThread.RunJobs();
            map.OpenOfficeCount.ShouldBe(0);
            map.Classes.Contains(OfficesMap.HasOpenOfficesPseudoClass).ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Selection_Methods_Update_State_Wrap_And_Raise_SelectionChanged()
    {
        var map = new OfficesMap { ReferenceTimeUtc = s_monday15Utc };
        var changes = new List<OfficeSelectionChangedEventArgs>();
        map.SelectionChanged += (_, e) => changes.Add(e);

        var window = Show(map);
        try
        {
            map.SelectedOfficeId.ShouldBe("san-francisco");

            map.NextOffice()!.Id.ShouldBe("new-york");
            Dispatcher.UIThread.RunJobs();
            changes.Count.ShouldBe(1);
            changes[^1].OldOfficeId.ShouldBe("san-francisco");
            changes[^1].NewOfficeId.ShouldBe("new-york");
            changes[^1].OldOffice!.City.ShouldBe("San Francisco");
            changes[^1].NewOffice!.City.ShouldBe("New York");

            map.SelectOffice("sydney").ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            map.SelectedOffice!.City.ShouldBe("Sydney");
            map.Announcer!.Announcement.ShouldNotBeNull();
            map.Announcer.Announcement!.ShouldContain("Sydney");

            // NextOffice wraps from easternmost (Sydney) back to westernmost (San Francisco).
            map.NextOffice()!.Id.ShouldBe("san-francisco");
            Dispatcher.UIThread.RunJobs();

            // PreviousOffice wraps from westernmost (San Francisco) to easternmost (Sydney).
            map.PreviousOffice()!.Id.ShouldBe("sydney");
            Dispatcher.UIThread.RunJobs();

            // Unknown id is rejected without clearing selection.
            map.SelectOffice("atlantis").ShouldBeFalse();
            map.SelectedOfficeId.ShouldBe("sydney");

            map.ClearSelection();
            Dispatcher.UIThread.RunJobs();
            map.SelectedOfficeId.ShouldBeNull();
            map.SelectedOffice.ShouldBeNull();
            map.Stage!.IsFloatingCardVisible.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Hidden_And_Disabled_Offices_Are_Filtered_And_Skipped()
    {
        var offices = new ObservableCollection<OfficeLocation>
        {
            new() { Id = "west", City = "West", Longitude = -100, Latitude = 35, UtcOffset = TimeSpan.FromHours(-6) },
            new() { Id = "hidden", City = "Hidden", Longitude = -20, Latitude = 40, IsVisible = false },
            new() { Id = "disabled", City = "Disabled", Longitude = 10, Latitude = 45, IsEnabled = false },
            new() { Id = "east", City = "East", Longitude = 120, Latitude = 30, UtcOffset = TimeSpan.FromHours(8) }
        };

        var map = new OfficesMap
        {
            Offices = offices,
            ReferenceTimeUtc = s_monday15Utc
        };

        var window = Show(map);
        try
        {
            // Hidden office is excluded from plotted offices; disabled office stays plotted but unselectable.
            map.EffectiveOffices.Select(o => o.Id).ShouldBe(["west", "disabled", "east"]);
            map.SelectedOfficeId.ShouldBe("west");

            map.SelectOffice("hidden").ShouldBeFalse();
            map.SelectOffice("disabled").ShouldBeFalse();

            // NextOffice skips the disabled office and lands on east.
            map.NextOffice()!.Id.ShouldBe("east");
            map.PreviousOffice()!.Id.ShouldBe("west");
        }
        finally
        {
            window.Close();
        }
    }

    #endregion

    #region Keyboard, invocation, compact layout & accessibility

    [AvaloniaFact]
    public void Keyboard_Navigation_Arrows_Home_End_Enter_Space_Escape_And_FocusRing()
    {
        var map = new OfficesMap { ReferenceTimeUtc = s_monday15Utc };
        var invoked = new List<string>();
        map.OfficeInvoked += (_, e) => invoked.Add(e.Office.Id);

        var window = Show(map);
        try
        {
            var first = map.Markers[0];
            first.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            TestHelpers.IsFocusRingVisible(first).ShouldBeTrue();
            map.SelectedOfficeId.ShouldBe("san-francisco");

            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            map.SelectedOfficeId.ShouldBe("new-york");
            map.Markers[1].IsFocused.ShouldBeTrue();

            window.KeyPressQwerty(PhysicalKey.End, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            map.SelectedOfficeId.ShouldBe("sydney");
            map.Markers[5].IsFocused.ShouldBeTrue();

            window.KeyPressQwerty(PhysicalKey.Home, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            map.SelectedOfficeId.ShouldBe("san-francisco");
            map.Markers[0].IsFocused.ShouldBeTrue();

            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            invoked.ShouldBe(["san-francisco"]);

            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            invoked.ShouldBe(["san-francisco", "new-york"]);

            // Escape closes the detail card without re-opening it when focus stays on the marker.
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            map.SelectedOfficeId.ShouldBeNull();
            map.Stage!.IsFloatingCardVisible.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Card_Action_Button_Invokes_Office_And_Close_Button_Clears_Selection()
    {
        var map = new OfficesMap { ReferenceTimeUtc = s_monday15Utc };
        OfficeLocation? invoked = null;
        map.OfficeInvoked += (_, e) => invoked = e.Office;

        var window = Show(map);
        try
        {
            var action = map.FloatingCard!.ActionButton!;
            action.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            invoked.ShouldNotBeNull();
            invoked!.Id.ShouldBe("san-francisco");

            var close = map.FloatingCard.CloseButton!;
            close.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            map.SelectedOfficeId.ShouldBeNull();
            map.Stage!.IsFloatingCardVisible.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Compact_Width_Below_620_Docks_Card_And_Wires_City_Tabs()
    {
        var map = new OfficesMap { ReferenceTimeUtc = s_monday15Utc };
        var window = Show(map, width: 1120);
        try
        {
            map.Classes.Contains(OfficesMap.CompactPseudoClass).ShouldBeFalse();
            map.Stage!.IsFloatingCardVisible.ShouldBeTrue();

            window.Width = 480;
            Dispatcher.UIThread.RunJobs();

            map.Classes.Contains(OfficesMap.CompactPseudoClass).ShouldBeTrue();
            map.Stage.IsFloatingCardVisible.ShouldBeFalse();
            map.CityTabs!.Buttons.Count.ShouldBe(6);
            map.CityTabs.SelectedIndex.ShouldBe(0);
            map.CompactCard!.City.ShouldBe("San Francisco");

            // Selecting a city tab updates SelectedOfficeId and the docked compact card.
            var tokyoTab = map.CityTabs.Buttons[4];
            tokyoTab.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            map.SelectedOfficeId.ShouldBe("tokyo");
            map.CompactCard.City.ShouldBe("Tokyo");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Feature_Toggles_And_Accessibility_Names_Work_Cleanly()
    {
        var map = new OfficesMap
        {
            Heading = "Where we build",
            ReferenceTimeUtc = s_monday15Utc
        };

        var window = Show(map);
        try
        {
            AutomationProperties.GetName(map).ShouldBe("Where we build");
            var londonName = AutomationProperties.GetName(map.Markers[2]);
            londonName.ShouldNotBeNull();
            londonName!.ShouldContain("London");
            londonName.ShouldContain("United Kingdom");
            londonName.ShouldContain("open");
            londonName.ShouldContain("34 people");

            map.ShowDaylight = false;
            Dispatcher.UIThread.RunJobs();
            map.Classes.Contains(OfficesMap.DaylightOffPseudoClass).ShouldBeTrue();

            map.ShowLocalTime = false;
            Dispatcher.UIThread.RunJobs();
            map.FloatingCard!.Classes.Contains(OfficesMapCard.ShowTimePseudoClass).ShouldBeFalse();
            AutomationProperties.GetName(map.Markers[2])!.ShouldNotContain("3:00 PM");

            map.ShowArcs = false;
            Dispatcher.UIThread.RunJobs();
            map.ShowArcs.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    #endregion

    #region Motion levels, theming & memory safety

    [AvaloniaFact]
    public void Motion_Levels_Gate_LiveLoop_And_Card_Spring_Glide()
    {
        var clock = new ManualFrameClock();
        using var _ = clock.Install();

        var map = new OfficesMap { ReferenceTimeUtc = s_monday15Utc };
        var window = Show(map, width: 1120, level: ArcMotionLevel.Off);
        try
        {
            // Motion Off: loop stays idle and card jumps immediately on city change.
            map.Canvas!.IsLoopRunning.ShouldBeFalse();
            var sfPos = map.Stage!.CurrentCardPosition;
            map.SelectOffice("tokyo").ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            map.Stage.CurrentCardPosition.ShouldBe(map.Stage.TargetCardPosition);
            map.Stage.CurrentCardPosition.ShouldNotBe(sfPos);

            // Motion Reduced: decorative loop remains off and card still jumps immediately.
            ArcMotion.SetLevel(window, ArcMotionLevel.Reduced);
            Dispatcher.UIThread.RunJobs();
            map.Canvas.IsLoopRunning.ShouldBeFalse();
            map.SelectOffice("san-francisco").ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            map.Stage.CurrentCardPosition.ShouldBe(map.Stage.TargetCardPosition);

            // Motion Full: loop runs and switching cities glides smoothly across frames.
            ArcMotion.SetLevel(window, ArcMotionLevel.Full);
            Dispatcher.UIThread.RunJobs();
            map.Canvas.IsLoopRunning.ShouldBeTrue();

            var startPos = map.Stage.CurrentCardPosition;
            map.SelectOffice("sydney").ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            var targetPos = map.Stage.TargetCardPosition;
            targetPos.ShouldNotBe(startPos);

            clock.Advance(TimeSpan.FromMilliseconds(100));
            Dispatcher.UIThread.RunJobs();
            var midPos = map.Stage.CurrentCardPosition;
            midPos.ShouldNotBe(startPos);

            clock.Advance(TimeSpan.FromSeconds(1.5));
            Dispatcher.UIThread.RunJobs();
            Math.Abs(map.Stage.CurrentCardPosition.X - targetPos.X).ShouldBeLessThan(1.0);
            Math.Abs(map.Stage.CurrentCardPosition.Y - targetPos.Y).ShouldBeLessThan(1.0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Dark_And_Light_Theme_Switch_Without_Error()
    {
        var map = new OfficesMap { ReferenceTimeUtc = s_monday15Utc };
        var window = Show(map);
        try
        {
            await TestHelpers.ApplyAsync(TestHelpers.Dark);
            map.Canvas!.InvalidateVisual();
            Dispatcher.UIThread.RunJobs();
            map.SelectedOfficeId.ShouldBe("san-francisco");
        }
        finally
        {
            await TestHelpers.ApplyAsync(null);
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Detached_OfficesMap_Does_Not_Leak_Via_External_ObservableCollection()
    {
        var external = new ObservableCollection<OfficeLocation>
        {
            new() { Id = "zurich", City = "Zurich", Country = "Switzerland", Latitude = 47.37, Longitude = 8.54, UtcOffset = TimeSpan.FromHours(1) },
            new() { Id = "osaka", City = "Osaka", Country = "Japan", Latitude = 34.69, Longitude = 135.50, UtcOffset = TimeSpan.FromHours(9) }
        };

        var weak = TestHelpers.ShowAndClose(() => new OfficesMap
        {
            Offices = external,
            ReferenceTimeUtc = s_monday15Utc
        });

        TestHelpers.Collect(weak);
        weak.IsAlive.ShouldBeFalse();
        external.Count.ShouldBe(2);
    }

    #endregion
}
