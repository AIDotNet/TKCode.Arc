using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Shouldly;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;

namespace TKCode.Arc.Tests.AdvancedCharts;

public class ChordDiagramTests
{
    private static ChordGroup[] TeamGroups() =>
    [
        new("design", "Design"),
        new("eng", "Engineering"),
        new("qa", "QA")
    ];

    private static double[][] TeamMatrix() =>
    [
        [0, 118, 6],
        [38, 0, 142],
        [4, 126, 0]
    ];

    private static double[][] TeamMatrixQ2() =>
    [
        [0, 84, 34],
        [62, 0, 110],
        [28, 92, 0]
    ];

    private static ChordDiagram Chart(
        ChordGroup[]? groups = null,
        double[][]? matrix = null,
        ChordCategory[]? categories = null,
        double ringSize = 360) => new()
    {
        Label = "Handoffs between teams",
        Groups = groups ?? TeamGroups(),
        Matrix = matrix ?? TeamMatrix(),
        Categories = categories,
        RingSize = ringSize
    };

    private static void Run(
        ChordDiagram chart,
        Action<Window> act,
        double width = 800,
        double height = 600,
        ArcMotionLevel motion = ArcMotionLevel.Off)
    {
        var window = TestHelpers.Show(chart, motion);
        window.Width = width;
        window.Height = height;
        Dispatcher.UIThread.RunJobs();
        try
        {
            act(window);
        }
        finally
        {
            window.Close();
        }
    }

    private static Point WindowPoint(ChordDiagram chart, Window window, Point local)
        => chart.TranslatePoint(local, window)!.Value;

    private static void Click(Window window, Point point)
    {
        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Key(Window window, PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    // ---- layout math ------------------------------------------------------------------------------------------

    [Fact]
    public void Arcs_Are_Sized_By_Outbound_Totals_And_Fill_Circle_With_Pads()
    {
        var model = ChordLayoutModel.Build(TeamGroups(), TeamMatrix(), null, 0.04);
        model.IsEmpty.ShouldBeFalse();
        model.Groups.Count.ShouldBe(3);
        model.Ribbons.Count.ShouldBe(3);
        model.Total.ShouldBe(434, 1e-9);

        var design = model.Groups[0];
        var eng = model.Groups[1];
        var qa = model.Groups[2];

        design.Sent.ShouldBe(124, 1e-9);
        design.Received.ShouldBe(42, 1e-9);
        eng.Sent.ShouldBe(180, 1e-9);
        eng.Received.ShouldBe(244, 1e-9);
        qa.Sent.ShouldBe(130, 1e-9);
        qa.Received.ShouldBe(148, 1e-9);

        var available = ChordLayoutModel.Tau - 3 * 0.04;
        design.SweepAngle.ShouldBe(available * 124 / 434, 1e-9);
        eng.SweepAngle.ShouldBe(available * 180 / 434, 1e-9);
        qa.SweepAngle.ShouldBe(available * 130 / 434, 1e-9);
        (design.SweepAngle + eng.SweepAngle + qa.SweepAngle + 3 * 0.04).ShouldBe(ChordLayoutModel.Tau, 1e-9);

        // Every group's outbound sub-arcs fill its outer arc with no overlap or gap.
        for (var i = 0; i < model.Groups.Count; i++)
        {
            var g = model.Groups[i];
            var subSum = 0.0;
            foreach (var rIndex in g.RibbonIndices)
            {
                var r = model.Ribbons[rIndex];
                var span = r.GroupA == i
                    ? r.SourceEndAngle - r.SourceStartAngle
                    : r.TargetEndAngle - r.TargetStartAngle;
                subSum += span;
            }
            subSum.ShouldBe(g.SweepAngle, 1e-9);
        }
    }

    [Fact]
    public void Diagonal_Negative_NaN_And_Duplicate_Ids_Are_Ignored()
    {
        var groups = new ChordGroup[]
        {
            new("a", "Alpha"),
            new("a", "Duplicate"),
            new("", "Blank"),
            new("b", "Beta")
        };
        var matrix = new double[][]
        {
            [999, 25],
            [double.NaN, -10]
        };

        var model = ChordLayoutModel.Build(groups, matrix, null, 0.04);
        model.Groups.Count.ShouldBe(2);
        model.Groups[0].Label.ShouldBe("Alpha");
        model.Groups[1].Label.ShouldBe("Beta");
        model.Total.ShouldBe(25, 1e-9);
        model.Ribbons.Count.ShouldBe(1);
        model.Ribbons[0].ValueAB.ShouldBe(25);
        model.Ribbons[0].ValueBA.ShouldBe(0);
    }

    [Fact]
    public void Group_Ribbons_Are_Sorted_Largest_Total_Flow_First()
    {
        var model = ChordLayoutModel.Build(TeamGroups(), TeamMatrix(), null, 0.04);
        // Engineering connects to QA (142 + 126 = 268) and Design (38 + 118 = 156).
        var engRibbons = model.Groups[1].RibbonIndices;
        engRibbons.Length.ShouldBe(2);
        model.Ribbons[engRibbons[0]].Total.ShouldBe(268, 1e-9);
        model.Ribbons[engRibbons[1]].Total.ShouldBe(156, 1e-9);

        // Design connects to Engineering (118 + 38 = 156) and QA (6 + 4 = 10).
        var designRibbons = model.Groups[0].RibbonIndices;
        designRibbons.Length.ShouldBe(2);
        model.Ribbons[designRibbons[0]].Total.ShouldBe(156, 1e-9);
        model.Ribbons[designRibbons[1]].Total.ShouldBe(10, 1e-9);
    }

    [Fact]
    public void One_Way_Flow_Builds_Valid_Geometry_And_Hit_Tests()
    {
        var groups = new ChordGroup[] { new("a", "A"), new("b", "B") };
        var matrix = new double[][]
        {
            [0, 100],
            [0, 0]
        };
        var model = ChordLayoutModel.Build(groups, matrix, null, 0.04);
        model.IsEmpty.ShouldBeFalse();
        var r = model.Ribbons[0];
        var center = new Point(180, 180);
        const double radius = 140;

        var geo = ChordLayoutModel.BuildRibbonGeometry(center, radius, r.SourceStartAngle, r.SourceEndAngle, r.TargetStartAngle, r.TargetEndAngle);
        geo.ShouldNotBeNull();

        var mid = ChordLayoutModel.RibbonMidpoint(center, radius, r.SourceStartAngle, r.SourceEndAngle, r.TargetStartAngle, r.TargetEndAngle);
        ChordLayoutModel.ContainsRibbonPoint(mid, center, radius, r.SourceStartAngle, r.SourceEndAngle, r.TargetStartAngle, r.TargetEndAngle).ShouldBeTrue();
        ChordLayoutModel.ContainsRibbonPoint(new Point(0, 0), center, radius, r.SourceStartAngle, r.SourceEndAngle, r.TargetStartAngle, r.TargetEndAngle).ShouldBeFalse();
    }

    // ---- theme and categories ---------------------------------------------------------------------------------

    [AvaloniaFact]
    public void Theme_Supplies_Every_Token()
    {
        var chart = Chart();
        Run(chart, _ =>
        {
            chart.TryFindResource(ChordDiagramTokenKind.ArcThickness, chart.ActualThemeVariant, out var thickness).ShouldBeTrue();
            thickness.ShouldBe(14d);
            foreach (var kind in Enum.GetValues<ChordDiagramTokenKind>())
            {
                chart.TryFindResource(kind, chart.ActualThemeVariant, out var value).ShouldBeTrue(kind.ToString());
                value.ShouldNotBeNull();
            }
            chart.IsSet(ChordDiagram.ArcThicknessProperty).ShouldBeTrue();
            chart.GetValue(ChordDiagram.LegendRowHeightProperty).ShouldBe(34d);
        });
    }

    [AvaloniaFact]
    public void Categories_Color_Families_With_Series_Hues_And_Show_Category_Legend()
    {
        var categories = new ChordCategory[]
        {
            new("product", "Product"),
            new("platform", "Platform"),
            new("ops", "Ops"),
            new("growth", "Growth"),
            new("other", "Other")
        };
        var groups = new ChordGroup[]
        {
            new("design", "Design", "product"),
            new("pm", "PM", "product"),
            new("infra", "Infra", "platform"),
            new("sec", "Security", "ops"),
            new("mkt", "Marketing", "growth"),
            new("legal", "Legal", "other")
        };
        var matrix = new double[][]
        {
            [0, 30, 10, 5, 5, 2],
            [25, 0, 20, 5, 10, 4],
            [5, 15, 0, 25, 4, 2],
            [2, 5, 20, 0, 3, 6],
            [8, 12, 2, 2, 0, 5],
            [1, 3, 2, 8, 4, 0]
        };

        var chart = Chart(groups, matrix, categories);
        Run(chart, _ =>
        {
            var p = chart.Palette;
            chart.IsCategoryLegendVisible.ShouldBeTrue();
            // Groups in the same category share Series1.
            chart.GroupColor(0).ShouldBe(p.Series(0));
            chart.GroupColor(1).ShouldBe(p.Series(0));
            chart.GroupColor(2).ShouldBe(p.Series(1));
            chart.GroupColor(3).ShouldBe(p.Series(2));
            chart.GroupColor(4).ShouldBe(p.Series(3));
            // A fifth category takes a neutral tone instead of reusing a series hue.
            chart.GroupColor(5).ShouldBe(ChartsBMath.MixIn(p.Foreground, 0.42, p.Surface));
        });
    }

    // ---- pointer interaction and gliding in-ring tooltip ------------------------------------------------------

    [AvaloniaFact]
    public void Hovering_Arc_And_Ribbon_Shows_In_Ring_Tooltip_With_Both_Directions()
    {
        var chart = Chart();
        Run(chart, window =>
        {
            // Hover Design arc.
            var arcLocal = chart.ArcMidpoint(0);
            chart.Pick(arcLocal).ShouldBe(new ChordDiagram.ChordHitTarget(0, -1));
            window.MouseMove(WindowPoint(chart, window, arcLocal));
            Dispatcher.UIThread.RunJobs();

            chart.IsTooltipOpen.ShouldBeTrue();
            chart.EffectiveHighlightedGroup.ShouldBe(0);
            chart.TooltipLines.ShouldContain("Design");
            chart.TooltipLines.ShouldContain("Sends: 124");
            chart.TooltipLines.ShouldContain("Receives: 42");
            AssertTooltipInsideRing(chart);

            // Hover Design <-> Engineering ribbon (index 0).
            var ribbonLocal = chart.RibbonCenterPoint(0);
            chart.Pick(ribbonLocal).ShouldBe(new ChordDiagram.ChordHitTarget(-1, 0));
            window.MouseMove(WindowPoint(chart, window, ribbonLocal));
            Dispatcher.UIThread.RunJobs();

            chart.IsTooltipOpen.ShouldBeTrue();
            chart.HoveredRibbon.ShouldBe(0);
            chart.TooltipLines.ShouldContain("Design → Engineering: 118");
            chart.TooltipLines.ShouldContain("Engineering → Design: 38");
            AssertTooltipInsideRing(chart);
        });
    }

    private static void AssertTooltipInsideRing(ChordDiagram chart)
    {
        var tip = chart.TooltipRect;
        var center = chart.RingCenter;
        var r = chart.OuterRadius;
        tip.Left.ShouldBeGreaterThanOrEqualTo(center.X - r - 1);
        tip.Right.ShouldBeLessThanOrEqualTo(center.X + r + 1);
        tip.Top.ShouldBeGreaterThanOrEqualTo(center.Y - r - 1);
        tip.Bottom.ShouldBeLessThanOrEqualTo(center.Y + r + 1);
    }

    [AvaloniaFact]
    public void Clicking_Arc_Toggles_ActiveGroupId_And_Raises_ActiveGroupChanged()
    {
        var chart = Chart();
        var events = new List<ChordActiveGroupChangedEventArgs>();
        chart.ActiveGroupChanged += (_, e) => events.Add(e);
        Run(chart, window =>
        {
            var designPoint = WindowPoint(chart, window, chart.ArcMidpoint(0));
            Click(window, designPoint);
            chart.ActiveGroupId.ShouldBe("design");
            var first = events.ShouldHaveSingleItem();
            first.GroupId.ShouldBe("design");
            first.PreviousGroupId.ShouldBeNull();
            first.Group!.Label.ShouldBe("Design");
            first.ChangeSource.ShouldBe(ChordActiveGroupChangeSource.Arc);

            Click(window, designPoint);
            chart.ActiveGroupId.ShouldBeNull();
            events.Count.ShouldBe(2);
            events[1].GroupId.ShouldBeNull();
            events[1].PreviousGroupId.ShouldBe("design");
            events[1].Group.ShouldBeNull();
            events[1].ChangeSource.ShouldBe(ChordActiveGroupChangeSource.Arc);
        });
    }

    [AvaloniaFact]
    public void TwoWay_Binding_On_ActiveGroupId_Survives_Arc_Clicks()
    {
        var host = new Border { Width = 10 };
        var chart = Chart();
        chart.Bind(ChordDiagram.ActiveGroupIdProperty, new Binding(nameof(Border.Tag)) { Source = host, Mode = BindingMode.TwoWay });
        Run(chart, window =>
        {
            Click(window, WindowPoint(chart, window, chart.ArcMidpoint(1)));
            host.Tag.ShouldBe("eng");
            host.Tag = "qa";
            chart.EffectiveLockedGroupIndex.ShouldBe(2);
        });
    }

    // ---- keyboard interaction ---------------------------------------------------------------------------------

    [AvaloniaFact]
    public void Keyboard_Moves_Groups_Walks_Ribbons_Largest_First_Locks_And_Escapes()
    {
        var chart = Chart();
        var sources = new List<ChordActiveGroupChangeSource>();
        chart.ActiveGroupChanged += (_, e) => sources.Add(e.ChangeSource);
        Run(chart, window =>
        {
            chart.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            chart.KeyGroup.ShouldBe(0);
            chart.KeyRibbon.ShouldBe(-1);
            chart.EffectiveHighlightedGroup.ShouldBe(0);
            chart.IsTooltipOpen.ShouldBeTrue();

            Key(window, PhysicalKey.ArrowRight);
            chart.KeyGroup.ShouldBe(1);
            chart.KeyRibbon.ShouldBe(-1);

            // ArrowDown walks Engineering's ribbons largest first: Eng <-> QA (268), then Eng <-> Design (156).
            Key(window, PhysicalKey.ArrowDown);
            chart.KeyGroup.ShouldBe(1);
            chart.KeyRibbon.ShouldBe(chart.Model.Groups[1].RibbonIndices[0]);
            chart.TooltipLines.ShouldContain("Engineering → QA: 142");
            chart.TooltipLines.ShouldContain("QA → Engineering: 126");

            Key(window, PhysicalKey.ArrowDown);
            chart.KeyRibbon.ShouldBe(chart.Model.Groups[1].RibbonIndices[1]);
            chart.TooltipLines.ShouldContain("Engineering → Design: 38");
            chart.TooltipLines.ShouldContain("Design → Engineering: 118");

            Key(window, PhysicalKey.ArrowUp);
            chart.KeyRibbon.ShouldBe(chart.Model.Groups[1].RibbonIndices[0]);

            // First Escape steps back from the ribbon to its group.
            Key(window, PhysicalKey.Escape);
            chart.KeyRibbon.ShouldBe(-1);
            chart.KeyGroup.ShouldBe(1);

            // Enter locks isolation, Space releases it.
            Key(window, PhysicalKey.Enter);
            chart.ActiveGroupId.ShouldBe("eng");
            Key(window, PhysicalKey.Space);
            chart.ActiveGroupId.ShouldBeNull();

            // Lock again, then Escape clears isolation completely.
            Key(window, PhysicalKey.Enter);
            chart.ActiveGroupId.ShouldBe("eng");
            Key(window, PhysicalKey.Escape);
            chart.ActiveGroupId.ShouldBeNull();
            chart.KeyGroup.ShouldBe(-1);
            chart.EffectiveHighlightedGroup.ShouldBe(-1);

            // Home / End and wrap-around with ArrowLeft.
            Key(window, PhysicalKey.Home);
            chart.KeyGroup.ShouldBe(0);
            Key(window, PhysicalKey.ArrowLeft);
            chart.KeyGroup.ShouldBe(2);
            Key(window, PhysicalKey.End);
            chart.KeyGroup.ShouldBe(2);

            sources.ShouldAllBe(s => s == ChordActiveGroupChangeSource.Keyboard);
        });
    }

    // ---- legend and accessibility -----------------------------------------------------------------------------

    [AvaloniaFact]
    public void Legend_Rows_Are_Toggle_Buttons_With_Aria_Pressed_And_Formatter()
    {
        var chart = Chart();
        chart.ValueFormatter = v => $"{v:0} pts";
        var sources = new List<ChordActiveGroupChangeSource>();
        chart.ActiveGroupChanged += (_, e) => sources.Add(e.ChangeSource);
        Run(chart, _ =>
        {
            var rows = chart.LegendRows.ToList();
            rows.Count.ShouldBe(3);
            rows[0].AccessibleName.ShouldBe("Design, sends 124 pts, receives 42 pts");
            rows[1].AccessibleName.ShouldBe("Engineering, sends 180 pts, receives 244 pts");

            var peer = ControlAutomationPeer.CreatePeerForElement(rows[0]);
            peer.GetAutomationControlType().ShouldBe(AutomationControlType.Button);
            var toggle = (IToggleProvider)peer;
            toggle.ToggleState.ShouldBe(ToggleState.Off);

            toggle.Toggle();
            chart.ActiveGroupId.ShouldBe("design");
            toggle.ToggleState.ShouldBe(ToggleState.On);
            sources.ShouldBe([ChordActiveGroupChangeSource.Legend]);

            toggle.Toggle();
            chart.ActiveGroupId.ShouldBeNull();
            toggle.ToggleState.ShouldBe(ToggleState.Off);
        });
    }

    [AvaloniaFact]
    public void Automation_Announces_Groups_Both_Ribbon_Directions_And_Matrix_Table()
    {
        var chart = Chart();
        Run(chart, window =>
        {
            var peer = ControlAutomationPeer.CreatePeerForElement(chart);
            peer.GetAutomationControlType().ShouldBe(AutomationControlType.Group);
            peer.GetLocalizedControlType().ShouldBe("chord diagram");
            peer.GetName().ShouldContain("Handoffs between teams");
            peer.GetName().ShouldContain("Left and Right");
            peer.GetHelpText().ShouldContain("From \\ To");
            chart.FlowTable.ShouldContain("Design\t—\t118\t6");

            chart.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            peer.GetName().ShouldBe("Design: sends 124, receives 42, 28.6% of all flows");

            Key(window, PhysicalKey.ArrowDown);
            peer.GetName().ShouldBe("Design to Engineering: 118; Engineering to Design: 38");
        });
    }

    // ---- responsive layout and labels -------------------------------------------------------------------------

    [AvaloniaFact]
    public void Legend_Sits_Beside_When_Wide_And_Two_Column_Grid_Under_When_Narrow()
    {
        var chart = Chart();
        var host = new Border { Child = chart, Width = 800 };
        var window = TestHelpers.Show(host);
        window.Width = 900;
        window.Height = 900;
        Dispatcher.UIThread.RunJobs();
        try
        {
            chart.IsLegendBeside.ShouldBeTrue();
            chart.LegendColumns.ShouldBe(1);
            chart.Diameter.ShouldBe(360);

            host.Width = 380;
            Dispatcher.UIThread.RunJobs();
            chart.IsLegendBeside.ShouldBeFalse();
            chart.LegendColumns.ShouldBe(2);

            host.Width = 220;
            Dispatcher.UIThread.RunJobs();
            chart.IsLegendBeside.ShouldBeFalse();
            chart.LegendColumns.ShouldBe(1);
            chart.Diameter.ShouldBe(220);

            chart.IsLegendVisible = false;
            Dispatcher.UIThread.RunJobs();
            chart.IsLegendBeside.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Arc_Labels_Hide_On_Short_Arcs()
    {
        var groups = new ChordGroup[]
        {
            new("major", "Major"),
            new("partner", "Partner"),
            new("tiny", "A very long label on a sliver arc")
        };
        var matrix = new double[][]
        {
            [0, 500, 1],
            [500, 0, 1],
            [1, 1, 0]
        };
        var chart = Chart(groups, matrix);
        Run(chart, _ =>
        {
            chart.IsArcLabelVisible(0).ShouldBeTrue();
            chart.IsArcLabelVisible(1).ShouldBeTrue();
            chart.IsArcLabelVisible(2).ShouldBeFalse();
        });
    }

    // ---- period morphing, motion levels, empty state, and rendering cache ------------------------------------

    [AvaloniaFact]
    public void Switching_Period_Matrix_Preserves_ActiveGroupId_And_Updates_Angles()
    {
        var chart = Chart();
        chart.ActiveGroupId = "eng";
        var events = 0;
        chart.ActiveGroupChanged += (_, _) => events++;
        Run(chart, _ =>
        {
            var before = chart.ArcValuesOf(0);
            chart.Matrix = TeamMatrixQ2();
            Dispatcher.UIThread.RunJobs();

            var after = chart.ArcValuesOf(0);
            (after.End - after.Start).ShouldNotBe(before.End - before.Start);
            chart.ActiveGroupId.ShouldBe("eng");
            chart.EffectiveLockedGroupIndex.ShouldBe(1);
            events.ShouldBe(0);
        });
    }

    [AvaloniaFact]
    public void Reduced_Motion_Places_Final_Geometry_Immediately()
    {
        var chart = Chart();
        Run(chart, _ =>
        {
            chart.IsMorphing.ShouldBeFalse();
            chart.Matrix = TeamMatrixQ2();
            Dispatcher.UIThread.RunJobs();
            chart.IsMorphing.ShouldBeFalse();
            var (start, end, alpha) = chart.ArcValuesOf(0);
            start.ShouldBe(chart.Model.Groups[0].StartAngle, 1e-9);
            end.ShouldBe(chart.Model.Groups[0].EndAngle, 1e-9);
            alpha.ShouldBe(1, 1e-9);
        }, motion: ArcMotionLevel.Reduced);
    }

    [AvaloniaFact]
    public void Full_Motion_Morphs_On_Dataset_Change()
    {
        var chart = Chart();
        Run(chart, _ =>
        {
            chart.Matrix = TeamMatrixQ2();
            chart.IsMorphing.ShouldBeTrue();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }, motion: ArcMotionLevel.Full);
    }

    [AvaloniaFact]
    public void Empty_State_Takes_No_Focus_And_Populates_When_Flows_Arrive()
    {
        var chart = new ChordDiagram
        {
            Label = "Handoffs",
            Groups = TeamGroups(),
            Matrix = new double[][] { [0, 0, 0], [0, 0, 0], [0, 0, 0] }
        };
        chart.EmptyLabel.ShouldBe("No flows yet");
        Run(chart, _ =>
        {
            chart.IsEmpty.ShouldBeTrue();
            chart.Focusable.ShouldBeFalse();
            chart.Summary.ShouldBe("Handoffs. No flows yet.");
            chart.LegendRows.ShouldBeEmpty();
            chart.Pick(chart.RingCenter).ShouldBe(new ChordDiagram.ChordHitTarget(-1, -1));

            chart.Matrix = TeamMatrix();
            Dispatcher.UIThread.RunJobs();

            chart.IsEmpty.ShouldBeFalse();
            chart.Focusable.ShouldBeTrue();
            chart.LegendRows.Count().ShouldBe(3);
            chart.Model.Ribbons.Count.ShouldBe(3);
        });
    }

    [AvaloniaFact]
    public async Task Draws_At_Rest_In_Light_And_Dark_And_Caches_Geometries()
    {
        var chart = Chart();
        var window = TestHelpers.Show(chart);
        window.Width = 800;
        window.Height = 600;
        Dispatcher.UIThread.RunJobs();
        try
        {
            using var bitmap = new RenderTargetBitmap(new PixelSize(800, 600));
            bitmap.Render(chart);
            var firstArc = chart.ArcGeometryOf(0);
            var firstRibbon = chart.RibbonGeometryOf(0);
            firstArc.ShouldNotBeNull();
            firstRibbon.ShouldNotBeNull();

            bitmap.Render(chart);
            chart.ArcGeometryOf(0).ShouldBeSameAs(firstArc);
            chart.RibbonGeometryOf(0).ShouldBeSameAs(firstRibbon);

            await TestHelpers.ApplyAsync(TestHelpers.Dark);
            bitmap.Render(chart);
            await TestHelpers.ApplyAsync(null);
        }
        finally
        {
            window.Close();
        }
    }
}
