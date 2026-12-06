using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using TKCode.Arc.Motion;

namespace TKCode.Arc.Tests.AdvancedCharts;

public class BeeswarmTests
{
    private static BeeswarmMetric[] CustomerMetrics() =>
    [
        new("mrr", "MRR", BeeswarmScale.Log, v => $"${v:#,0}"),
        new("seats", "Seats", BeeswarmScale.Linear)
    ];

    private static BeeswarmCategory[] CustomerCategories() =>
    [
        new("enterprise", "Enterprise"),
        new("mid", "Mid-market"),
        new("self", "Self-serve")
    ];

    private static BeeswarmItem[] CustomerItems() =>
    [
        new("c1", "Northstar", "self", new Dictionary<string, double> { ["mrr"] = 50, ["seats"] = 4 }, new Dictionary<string, string> { ["region"] = "US" }),
        new("c2", "Kestrel", "self", new Dictionary<string, double> { ["mrr"] = 120, ["seats"] = 8 }, new Dictionary<string, string> { ["region"] = "EU" }),
        new("c3", "Beacon", "mid", new Dictionary<string, double> { ["mrr"] = 480, ["seats"] = 25 }, new Dictionary<string, string> { ["region"] = "US" }),
        new("c4", "Solstice", "mid", new Dictionary<string, double> { ["mrr"] = 1200, ["seats"] = 60 }, new Dictionary<string, string> { ["region"] = "EU" }),
        new("c5", "Helios", "enterprise", new Dictionary<string, double> { ["mrr"] = 4500, ["seats"] = 180 }, new Dictionary<string, string> { ["region"] = "APAC" }),
        new("c6", "Atlas", "enterprise", new Dictionary<string, double> { ["mrr"] = 18000, ["seats"] = 420 }, new Dictionary<string, string> { ["region"] = "US" })
    ];

    private static Beeswarm CreateCustomerChart() => new()
    {
        Width = 680,
        Label = "Customers by MRR",
        Items = CustomerItems(),
        Metrics = CustomerMetrics(),
        Metric = "mrr",
        Categories = CustomerCategories()
    };

    private static Window ShowChart(Beeswarm chart, ArcMotionLevel level = ArcMotionLevel.Off, double width = 760, double height = 560)
    {
        var window = TestHelpers.Show(chart, level);
        window.Width = width;
        window.Height = height;
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static Point ToWindow(Beeswarm chart, Window window, Point local)
        => chart.TranslatePoint(local, window)!.Value;

    private static void AssertZeroOverlaps(BeeswarmPlacement placement)
    {
        for (var r = 0; r < placement.Rows.Length; r++)
        {
            var indices = placement.Rows[r].DotIndices;
            for (var i = 0; i < indices.Length; i++)
            {
                var a = placement.Dots[indices[i]];
                a.X.ShouldBe(placement.ValueToX(a.Value), 1e-6);
                for (var j = i + 1; j < indices.Length; j++)
                {
                    var b = placement.Dots[indices[j]];
                    var dx = a.X - b.X;
                    var dy = a.Y - b.Y;
                    var dist = Math.Sqrt(dx * dx + dy * dy);
                    var minDist = a.Radius + b.Radius + placement.EffectiveGap;
                    dist.ShouldBeGreaterThanOrEqualTo(minDist - 1e-3);
                }
            }
        }
    }

    [Fact]
    public void Packing_Has_Zero_Overlap_Exact_X_And_Vertical_Symmetry()
    {
        // Many dots at identical values force a tall vertical column, testing exact packing and symmetry.
        var items = new List<BeeswarmItem>();
        for (var i = 0; i < 24; i++)
        {
            var value = i < 12 ? 50.0 : 50.0 + (i - 12) * 1.5;
            items.Add(new BeeswarmItem($"d{i}", $"Dot {i}", i % 2 == 0 ? "a" : "b", value));
        }

        var options = new BeeswarmLayoutOptions(
            Width: 640,
            PlotTop: 0,
            PlotHeight: 280,
            MaxDotRadius: 5,
            MinDotRadius: 1.4,
            DotGap: 1.5,
            RowGap: 12,
            RowLabelWidth: 0,
            CompactRowHeaders: false,
            MetricKey: null,
            Scale: BeeswarmScale.Linear,
            GroupBy: null,
            GroupOrder: null);

        var placement = BeeswarmLayout.Arrange(items, null, new HashSet<string>(), options);
        placement.Dots.Length.ShouldBe(24);
        AssertZeroOverlaps(placement);

        // Dots with identical X should balance symmetrically above and below the row centerline.
        var above = placement.Dots.Count(d => d.OffsetY < -1e-3);
        var below = placement.Dots.Count(d => d.OffsetY > 1e-3);
        Math.Abs(above - below).ShouldBeLessThanOrEqualTo(2);
    }

    [Fact]
    public void Variable_Size_Encoded_Dots_Pack_Without_Overlap()
    {
        var items = new List<BeeswarmItem>();
        for (var i = 0; i < 36; i++)
        {
            var value = 100 + (i % 6) * 4.0;
            var size = 10 + (i % 5) * 45.0;
            items.Add(new BeeswarmItem($"s{i}", $"Item {i}", "cat", value, size: size));
        }

        var options = new BeeswarmLayoutOptions(
            Width: 640,
            PlotTop: 0,
            PlotHeight: 300,
            MaxDotRadius: 6,
            MinDotRadius: 1.4,
            DotGap: 1.5,
            RowGap: 12,
            RowLabelWidth: 0,
            CompactRowHeaders: false,
            MetricKey: null,
            Scale: BeeswarmScale.Linear,
            GroupBy: null,
            GroupOrder: null);

        var placement = BeeswarmLayout.Arrange(items, null, new HashSet<string>(), options);
        placement.HasSizeEncoding.ShouldBeTrue();
        var minR = placement.Dots.Min(d => d.Radius);
        var maxR = placement.Dots.Max(d => d.Radius);
        maxR.ShouldBeGreaterThan(minR * 1.4);
        AssertZeroOverlaps(placement);
    }

    [Fact]
    public void Dense_Row_Shrinks_Dot_Radius_Responsively_Down_To_MinDotRadius()
    {
        var items = new List<BeeswarmItem>();
        for (var i = 0; i < 60; i++)
        {
            items.Add(new BeeswarmItem($"p{i}", $"P{i}", "a", 100.0));
        }

        var options = new BeeswarmLayoutOptions(
            Width: 500,
            PlotTop: 0,
            PlotHeight: 160,
            MaxDotRadius: 6,
            MinDotRadius: 1.4,
            DotGap: 1.5,
            RowGap: 12,
            RowLabelWidth: 0,
            CompactRowHeaders: false,
            MetricKey: null,
            Scale: BeeswarmScale.Linear,
            GroupBy: null,
            GroupOrder: null);

        var placement = BeeswarmLayout.Arrange(items, null, new HashSet<string>(), options);
        placement.BaseRadius.ShouldBeLessThan(6);
        placement.BaseRadius.ShouldBeGreaterThanOrEqualTo(1.4);
        AssertZeroOverlaps(placement);
    }

    [Fact]
    public void Log_Scale_Spaces_Decades_Evenly_And_Skips_Non_Positive_Values()
    {
        var items = new BeeswarmItem[]
        {
            new("bad0", "Zero", "a", 0),
            new("badNeg", "Neg", "a", -10),
            new("badNan", "NaN", "a", double.NaN),
            new("v10", "Ten", "a", 10),
            new("v100", "Hundred", "a", 100),
            new("v1000", "Thousand", "a", 1000),
            new("v10000", "TenK", "a", 10000)
        };

        var options = new BeeswarmLayoutOptions(
            Width: 640,
            PlotTop: 0,
            PlotHeight: 240,
            MaxDotRadius: 5,
            MinDotRadius: 1.4,
            DotGap: 1.5,
            RowGap: 12,
            RowLabelWidth: 0,
            CompactRowHeaders: false,
            MetricKey: null,
            Scale: BeeswarmScale.Log,
            GroupBy: null,
            GroupOrder: null);

        var placement = BeeswarmLayout.Arrange(items, null, new HashSet<string>(), options);
        placement.Dots.Length.ShouldBe(4);
        placement.Ticks.Length.ShouldBeGreaterThanOrEqualTo(3);

        var d1 = placement.Dots[1].X - placement.Dots[0].X;
        var d2 = placement.Dots[2].X - placement.Dots[1].X;
        var d3 = placement.Dots[3].X - placement.Dots[2].X;
        d2.ShouldBe(d1, 1e-6);
        d3.ShouldBe(d1, 1e-6);

        // Invert round-trips cleanly.
        placement.XToValue(placement.ValueToX(250)).ShouldBe(250, 1e-6);
    }

    [Fact]
    public void Packing_1000_Dots_Is_Fast_Deterministic_And_Collision_Free()
    {
        var random = new Random(42);
        var items = new List<BeeswarmItem>(1000);
        string[] cats = ["enterprise", "mid", "self"];
        string[] regions = ["US", "EU", "APAC"];
        for (var i = 0; i < 1000; i++)
        {
            var value = Math.Exp(random.NextDouble() * 6.0);
            items.Add(new BeeswarmItem($"n{i}", $"Item {i}", cats[i % 3], value, group: regions[i % 3]));
        }

        var options = new BeeswarmLayoutOptions(
            Width: 820,
            PlotTop: 0,
            PlotHeight: 340,
            MaxDotRadius: 5,
            MinDotRadius: 1.4,
            DotGap: 1.2,
            RowGap: 12,
            RowLabelWidth: 80,
            CompactRowHeaders: false,
            MetricKey: null,
            Scale: BeeswarmScale.Log,
            GroupBy: null,
            GroupOrder: null);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var first = BeeswarmLayout.Arrange(items, CustomerCategories(), new HashSet<string>(), options);
        watch.Stop();
        watch.ElapsedMilliseconds.ShouldBeLessThan(1000);

        var second = BeeswarmLayout.Arrange(items, CustomerCategories(), new HashSet<string>(), options);
        first.Dots.Length.ShouldBe(1000);
        for (var i = 0; i < first.Dots.Length; i++)
        {
            second.Dots[i].X.ShouldBe(first.Dots[i].X);
            second.Dots[i].Y.ShouldBe(first.Dots[i].Y);
            second.Dots[i].Radius.ShouldBe(first.Dots[i].Radius);
        }
        AssertZeroOverlaps(first);
    }

    [AvaloniaFact]
    public void Grouping_Honors_GroupOrder_And_Metric_Switch_Clears_Brush()
    {
        var chart = CreateCustomerChart();
        chart.GroupBy = "region";
        chart.GroupOrder = new Dictionary<string, IReadOnlyList<string>>
        {
            ["region"] = ["APAC", "US"]
        };
        var window = ShowChart(chart);
        try
        {
            var placement = chart.Placement!;
            placement.IsGrouped.ShouldBeTrue();
            // APAC and US follow GroupOrder, then unlisted EU follows in appearance order.
            placement.Rows.Select(r => r.Label).ShouldBe(["APAC", "US", "EU"]);

            chart.Brush = new BeeswarmRange(100, 5000);
            chart.BrushStart.ShouldBe(100);
            chart.BrushEnd.ShouldBe(5000);
            chart.BrushedItems.Select(i => i.Id).ShouldBe(["c2", "c3", "c4", "c5"]);

            // Switching metric clears the brush and recomputes coordinates.
            var cleared = false;
            chart.BrushChanged += (_, e) =>
            {
                if (e.Range is null)
                {
                    cleared = true;
                }
            };
            chart.Metric = "seats";
            Dispatcher.UIThread.RunJobs();

            cleared.ShouldBeTrue();
            chart.Brush.ShouldBeNull();
            chart.BrushStart.ShouldBeNull();
            chart.BrushEnd.ShouldBeNull();
            chart.Placement!.Scale.ShouldBe(BeeswarmScale.Linear);
            chart.Placement.Dots[^1].Item.Id.ShouldBe("c6");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Category_Colors_Follow_Declaration_Order_And_Legend_Toggles_Filter_And_Isolate()
    {
        var customColor = Color.FromRgb(220, 38, 38);
        var chart = CreateCustomerChart();
        chart.Categories =
        [
            new("enterprise", "Enterprise", customColor),
            new("mid", "Mid-market"),
            new("self", "Self-serve")
        ];
        var hiddenHistory = new List<IReadOnlyList<string>>();
        chart.HiddenCategoriesChanged += (_, e) => hiddenHistory.Add(e.HiddenCategories);

        var window = ShowChart(chart);
        try
        {
            chart.Legend.IsVisible.ShouldBeTrue();
            chart.Legend.Children.Count.ShouldBe(3);
            chart.CategoryColor(0).ShouldBe(customColor);
            var midColorBefore = chart.CategoryColor(1);

            // Legend items expose Button role and IToggleProvider.
            var firstToggle = (BeeswarmLegendItem)chart.Legend.Children[0];
            var peer = ControlAutomationPeer.CreatePeerForElement(firstToggle);
            peer.GetAutomationControlType().ShouldBe(AutomationControlType.Button);
            var toggleProvider = peer.GetProvider<IToggleProvider>();
            toggleProvider.ShouldNotBeNull();
            toggleProvider!.ToggleState.ShouldBe(ToggleState.On);

            // Focus isolates category dots without hiding them.
            firstToggle.Focus(NavigationMethod.Tab);
            chart.IsolatedCategory.ShouldBe("enterprise");

            // Toggle hides Enterprise; Mid-market keeps its exact color.
            toggleProvider!.Toggle();
            Dispatcher.UIThread.RunJobs();
            toggleProvider!.ToggleState.ShouldBe(ToggleState.Off);
            chart.Placement!.Dots.Length.ShouldBe(4);
            chart.CategoryColor(1).ShouldBe(midColorBefore);
            hiddenHistory.Count.ShouldBe(1);
            hiddenHistory[0].ShouldBe(["enterprise"]);

            // Hide all remaining categories -> EmptyLabel shows, legend stays visible so user can re-enable.
            chart.ToggleCategory("mid");
            chart.ToggleCategory("self");
            Dispatcher.UIThread.RunJobs();
            chart.IsShowingEmptyLabel.ShouldBeTrue();
            chart.Summary.ShouldBe("Nothing to show");
            chart.Legend.IsVisible.ShouldBeTrue();

            // Re-enable one category.
            chart.ToggleCategory("self");
            Dispatcher.UIThread.RunJobs();
            chart.IsShowingEmptyLabel.ShouldBeFalse();
            chart.Placement!.Dots.Length.ShouldBe(2);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Pointer_Drag_Creates_Moves_Resizes_And_Double_Click_Clears_Brush()
    {
        var chart = CreateCustomerChart();
        chart.Metric = "seats";
        var brushEvents = new List<BeeswarmRange?>();
        chart.BrushChanged += (_, e) => brushEvents.Add(e.Range);

        var window = ShowChart(chart);
        try
        {
            var p = chart.Placement!;
            var midY = (p.PlotTop + p.PlotBottom) * 0.5;
            var xStart = p.PlotLeft + (p.PlotRight - p.PlotLeft) * 0.1;
            var xEnd = p.PlotLeft + (p.PlotRight - p.PlotLeft) * 0.55;

            var startPt = ToWindow(chart, window, new Point(xStart, midY));
            var dragPt = ToWindow(chart, window, new Point(xStart + 20, midY));
            var endPt = ToWindow(chart, window, new Point(xEnd, midY));

            window.MouseMove(startPt);
            window.MouseDown(startPt, MouseButton.Left);
            window.MouseMove(dragPt, RawInputModifiers.LeftMouseButton);
            window.MouseMove(endPt, RawInputModifiers.LeftMouseButton);
            window.MouseUp(endPt, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            chart.Brush.ShouldNotBeNull();
            var initialRange = chart.Brush.Value;
            chart.BrushStart.ShouldBe(initialRange.Start);
            chart.BrushEnd.ShouldBe(initialRange.End);
            chart.BrushedItems.Count.ShouldBeGreaterThan(0);
            brushEvents.Count.ShouldBeGreaterThan(0);

            // Drag the right handle further right to widen the brush.
            var rightEdgeX = p.ValueToX(initialRange.End);
            var handlePt = ToWindow(chart, window, new Point(rightEdgeX, midY));
            var widerPt = ToWindow(chart, window, new Point(Math.Min(p.PlotRight - 4, rightEdgeX + 60), midY));
            window.MouseMove(handlePt);
            window.MouseDown(handlePt, MouseButton.Left);
            window.MouseMove(new Point(handlePt.X + 10, handlePt.Y), RawInputModifiers.LeftMouseButton);
            window.MouseMove(widerPt, RawInputModifiers.LeftMouseButton);
            window.MouseUp(widerPt, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            chart.Brush.ShouldNotBeNull();
            chart.Brush.Value.End.ShouldBeGreaterThan(initialRange.End);

            // Drag the shaded body right to pan.
            var beforePan = chart.Brush.Value;
            var bodyCenterX = (p.ValueToX(beforePan.Start) + p.ValueToX(beforePan.End)) * 0.5;
            var bodyPt = ToWindow(chart, window, new Point(bodyCenterX, midY));
            var pannedPt = ToWindow(chart, window, new Point(bodyCenterX + 36, midY));
            window.MouseMove(bodyPt);
            window.MouseDown(bodyPt, MouseButton.Left);
            window.MouseMove(new Point(bodyPt.X + 10, bodyPt.Y), RawInputModifiers.LeftMouseButton);
            window.MouseMove(pannedPt, RawInputModifiers.LeftMouseButton);
            window.MouseUp(pannedPt, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            chart.Brush.ShouldNotBeNull();
            chart.Brush.Value.Start.ShouldBeGreaterThan(beforePan.Start);

            // Double-click inside the brush body clears the brush (while a single click inside keeps it).
            var afterPan = chart.Brush.Value;
            var insideBrushX = (p.ValueToX(afterPan.Start) + p.ValueToX(afterPan.End)) * 0.5;
            var dblPt = ToWindow(chart, window, new Point(insideBrushX, p.PlotTop + 12));
            window.MouseDown(dblPt, MouseButton.Left);
            window.MouseUp(dblPt, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            chart.Brush.ShouldNotBeNull();

            window.MouseDown(dblPt, MouseButton.Left);
            window.MouseUp(dblPt, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            chart.Brush.ShouldBeNull();
            chart.BrushStart.ShouldBeNull();
            chart.BrushEnd.ShouldBeNull();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Controlled_BrushStart_And_BrushEnd_Synchronize_With_Brush()
    {
        var chart = CreateCustomerChart();
        chart.Metric = "seats";
        var window = ShowChart(chart);
        try
        {
            chart.BrushStart = 10;
            chart.Brush.ShouldBeNull();
            chart.BrushEnd = 200;
            chart.Brush.ShouldBe(new BeeswarmRange(10, 200));
            chart.BrushedItems.Select(i => i.Id).ShouldBe(["c3", "c4", "c5"]);

            chart.ClearBrush();
            chart.Brush.ShouldBeNull();
            chart.BrushStart.ShouldBeNull();
            chart.BrushEnd.ShouldBeNull();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Keyboard_Walks_Value_Order_Rows_Shift_Brushes_Invokes_And_Escape_Clears()
    {
        var chart = CreateCustomerChart();
        chart.GroupBy = "region";
        chart.GroupOrder = new Dictionary<string, IReadOnlyList<string>> { ["region"] = ["US", "EU", "APAC"] };
        var invoked = new List<string>();
        chart.ItemInvoked += (_, e) =>
        {
            if (e.Item is not null)
            {
                invoked.Add(e.Item.Id);
            }
        };

        var window = ShowChart(chart);
        try
        {
            chart.Focus(NavigationMethod.Tab);
            chart.KeyIndex.ShouldBe(0);
            chart.Placement!.Dots[chart.KeyIndex].Item.Id.ShouldBe("c1");

            // ArrowRight / ArrowLeft walk dots in value order.
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            chart.KeyIndex.ShouldBe(1);
            chart.Placement.Dots[chart.KeyIndex].Item.Id.ShouldBe("c2");

            window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
            chart.KeyIndex.ShouldBe(0);

            // Shift + ArrowRight extends a brush from the anchor dot.
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.Shift);
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.Shift);
            chart.KeyIndex.ShouldBe(2);
            chart.Brush.ShouldNotBeNull();
            chart.Brush.Value.Start.ShouldBe(50);
            chart.Brush.Value.End.ShouldBe(480);
            chart.BrushedItems.Select(i => i.Id).ShouldBe(["c1", "c2", "c3"]);

            // Enter invokes the active item.
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            invoked.ShouldBe(["c3"]);

            // ArrowDown jumps to the nearest dot in the row below (US -> EU).
            chart.Placement.Dots[chart.KeyIndex].RowIndex.ShouldBe(0);
            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            chart.Placement.Dots[chart.KeyIndex].RowIndex.ShouldBe(1);

            // ArrowUp returns to the row above.
            window.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
            chart.Placement.Dots[chart.KeyIndex].RowIndex.ShouldBe(0);

            // End / Home jump to highest / lowest value.
            window.KeyPressQwerty(PhysicalKey.End, RawInputModifiers.None);
            chart.KeyIndex.ShouldBe(5);
            window.KeyPressQwerty(PhysicalKey.Home, RawInputModifiers.None);
            chart.KeyIndex.ShouldBe(0);

            // Escape clears both the highlighted dot and the brush.
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            chart.KeyIndex.ShouldBe(-1);
            chart.ActiveIndex.ShouldBe(-1);
            chart.Brush.ShouldBeNull();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Hover_Picks_Nearest_Dot_Within_HitRadius_And_Touch_Tap_Toggles()
    {
        var chart = CreateCustomerChart();
        var activeIds = new List<string?>();
        chart.ActiveItemChanged += (_, e) => activeIds.Add(e.Item?.Id);

        var window = ShowChart(chart);
        try
        {
            var dot = chart.Placement!.Dots[2];
            // Within 24px hit radius picks the dot; far away picks nothing.
            chart.PickDot(new Point(dot.X + 10, dot.Y - 8)).ShouldBe(2);
            chart.PickDot(new Point(dot.X, chart.Placement.PlotBottom + 60)).ShouldBe(-1);

            var pt = ToWindow(chart, window, new Point(dot.X, dot.Y));
            window.MouseMove(pt);
            Dispatcher.UIThread.RunJobs();
            chart.ActiveIndex.ShouldBe(2);
            activeIds.ShouldContain(dot.Item.Id);

            // Touch tap toggles selection on and off.
            chart.Tap(new Point(dot.X, dot.Y));
            chart.ActiveIndex.ShouldBe(-1);
            chart.Tap(new Point(dot.X, dot.Y));
            chart.ActiveIndex.ShouldBe(2);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Accessibility_Announces_Name_Value_Category_Row_And_Custom_Summary()
    {
        var chart = CreateCustomerChart();
        chart.GroupBy = "region";
        chart.Summarize = (items, brushed) =>
        {
            var total = items.Sum(i => i.ValueOf("mrr"));
            return brushed ? $"{items.Count} selected · ${total:#,0} MRR" : $"{items.Count} customers · ${total:#,0} MRR";
        };

        var window = ShowChart(chart);
        try
        {
            chart.Summary.ShouldBe("6 customers · $24,350 MRR");
            AutomationProperties.GetName(chart).ShouldBe("Customers by MRR");

            chart.Focus(NavigationMethod.Tab);
            var reading = AutomationProperties.GetName(chart);
            reading.ShouldBe("Northstar: $50, Self-serve, US");

            var table = chart.BuildAccessibleTable();
            table.ShouldContain("Northstar");
            table.ShouldContain("MRR $50");
            table.ShouldContain("Seats 4");
            table.ShouldContain("Atlas");

            chart.Brush = new BeeswarmRange(1000, 20000);
            chart.Summary.ShouldBe("3 selected · $23,700 MRR");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Full_Motion_Flows_Dots_With_Zero_Frame_Allocations_And_Reduced_Motion_Places_Immediately()
    {
        var reduced = CreateCustomerChart();
        var reducedWindow = ShowChart(reduced, ArcMotionLevel.Reduced);
        try
        {
            reduced.IsSpringAnimating.ShouldBeFalse();
            reduced.Metric = "seats";
            Dispatcher.UIThread.RunJobs();
            reduced.IsSpringAnimating.ShouldBeFalse();
            var target = reduced.Placement!.Dots[0];
            var drawn = reduced.DrawnDotCenter(target.StableKey);
            drawn.X.ShouldBe(target.X, 1e-6);
            drawn.Y.ShouldBe(target.Y, 1e-6);
        }
        finally
        {
            reducedWindow.Close();
        }

        var full = CreateCustomerChart();
        var fullWindow = ShowChart(full, ArcMotionLevel.Full);
        try
        {
            // Settle initial entrance frames.
            for (var f = 0; f < 180; f++)
            {
                if (!full.AdvanceSprings(1.0 / 60.0))
                {
                    break;
                }
            }

            // Switch metric so every surviving dot flows to its new coordinates.
            full.Metric = "seats";
            Dispatcher.UIThread.RunJobs();
            full.IsSpringAnimating.ShouldBeTrue();

            // Warm one frame, then verify 60 spring integration steps allocate 0 bytes.
            full.AdvanceSprings(1.0 / 60.0);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var frame = 0; frame < 60; frame++)
            {
                full.AdvanceSprings(1.0 / 60.0);
            }
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            allocated.ShouldBe(0);

            // Continue until every spring settles at exact target.
            var settled = false;
            for (var frame = 0; frame < 240; frame++)
            {
                if (!full.AdvanceSprings(1.0 / 60.0))
                {
                    settled = true;
                    break;
                }
            }
            settled.ShouldBeTrue();
            foreach (var dot in full.Placement!.Dots)
            {
                var pos = full.DrawnDotCenter(dot.StableKey);
                pos.X.ShouldBe(dot.X, 1e-3);
                pos.Y.ShouldBe(dot.Y, 1e-3);
            }
        }
        finally
        {
            fullWindow.Close();
        }
    }

    [AvaloniaFact]
    public void Observable_Collection_Changes_Update_Plot_And_Renders_Cleanly()
    {
        var observable = new ObservableCollection<BeeswarmItem>(CustomerItems());
        var chart = new Beeswarm
        {
            Width = 680,
            Label = "Live swarm",
            Items = observable,
            Metrics = CustomerMetrics(),
            Metric = "mrr",
            Categories = CustomerCategories(),
            GroupBy = "region"
        };

        var window = ShowChart(chart);
        try
        {
            chart.Placement!.Dots.Length.ShouldBe(6);
            observable.Add(new BeeswarmItem("c7", "Polaris", "enterprise", new Dictionary<string, double> { ["mrr"] = 9200, ["seats"] = 240 }, new Dictionary<string, string> { ["region"] = "EU" }));
            Dispatcher.UIThread.RunJobs();
            chart.Placement!.Dots.Length.ShouldBe(7);

            chart.Brush = new BeeswarmRange(300, 10000);
            Dispatcher.UIThread.RunJobs();

            using var bitmap = new RenderTargetBitmap(new PixelSize(720, 520));
            bitmap.Render(chart);
            // Empty state also renders cleanly.
            observable.Clear();
            Dispatcher.UIThread.RunJobs();
            chart.IsShowingEmptyLabel.ShouldBeTrue();
            bitmap.Render(chart);
        }
        finally
        {
            window.Close();
        }
    }
}
