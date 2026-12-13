using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace TKCode.Arc.Tests.Layout;

/// <summary>
/// VirtualizingUniformWrapPanel: token defaults, bounded container realization for 500+ items,
/// scrolling and container recycling, responsive column reflow, dynamic ObservableCollection changes,
/// auto row height estimation, and standalone direct-children layout.
/// </summary>
public class VirtualizingUniformWrapPanelTests
{
    private static (ScrollViewer Scroller, ItemsControl List, VirtualizingUniformWrapPanel Panel) CreateVirtualizedGrid(
        IEnumerable<string> items,
        double viewportWidth = 900,
        double viewportHeight = 400,
        double minItemWidth = 200,
        int maxColumns = 0,
        double itemHeight = 80,
        double columnSpacing = 12,
        double rowSpacing = 12,
        int overscanRows = 2)
    {
        VirtualizingUniformWrapPanel? capturedPanel = null;
        var list = new ItemsControl
        {
            ItemsSource = items,
            ItemsPanel = new FuncTemplate<Panel?>(() =>
            {
                capturedPanel = new VirtualizingUniformWrapPanel
                {
                    MinItemWidth = minItemWidth,
                    MaxColumns = maxColumns,
                    ItemHeight = itemHeight,
                    ColumnSpacing = columnSpacing,
                    RowSpacing = rowSpacing,
                    OverscanRows = overscanRows
                };
                return capturedPanel;
            }),
            ItemTemplate = new FuncDataTemplate<string>((value, _) => new Border
            {
                Child = new TextBlock { Text = value }
            })
        };

        var scroller = new ScrollViewer
        {
            Width = viewportWidth,
            Height = viewportHeight,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Content = list
        };

        return (scroller, list, null!);
    }

    private static VirtualizingUniformWrapPanel FindPanel(Control root)
        => root.GetVisualDescendants().OfType<VirtualizingUniformWrapPanel>().First();

    private static Window ShowSized(Control content, double width = 1000, double height = 700)
    {
        var window = TestHelpers.Show(content);
        window.Width = width;
        window.Height = height;
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    [AvaloniaFact]
    public void Theme_Gives_Token_Defaults()
    {
        var panel = new VirtualizingUniformWrapPanel();
        var window = ShowSized(panel);
        try
        {
            panel.MinItemWidth.ShouldBe(220);
            panel.ColumnSpacing.ShouldBe(12);
            panel.RowSpacing.ShouldBe(12);
            panel.OverscanRows.ShouldBe(2);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Five_Hundred_Items_Realize_Only_A_Small_Bounded_Window()
    {
        var items = Enumerable.Range(0, 500).Select(i => $"Param {i}").ToList();
        var (scroller, _, _) = CreateVirtualizedGrid(
            items,
            viewportWidth: 900,
            viewportHeight: 400,
            minItemWidth: 200,
            itemHeight: 80,
            columnSpacing: 12,
            rowSpacing: 12,
            overscanRows: 2);

        var window = ShowSized(scroller, 1000, 600);
        try
        {
            var panel = FindPanel(scroller);
            // 900px width with 200px min width + 12px spacing => floor((900 + 12) / 212) = 4 columns.
            panel.ColumnCount.ShouldBe(4);
            panel.RowCount.ShouldBe(125);

            // Viewport 400px with 92px stride => ~5 visible rows + 2 overscan below = 7 rows => ~28 containers (far below 500!).
            panel.RealizedCount.ShouldBeGreaterThan(0);
            panel.RealizedCount.ShouldBeLessThan(60);

            // Total extent covers all 125 rows: 125 * 80 + 124 * 12 = 11488.
            panel.Bounds.Height.ShouldBe(125 * 80 + 124 * 12, 1.0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Scrolling_Recycles_Containers_And_Realizes_New_Rows()
    {
        var items = Enumerable.Range(0, 500).Select(i => $"Param {i}").ToList();
        var (scroller, list, _) = CreateVirtualizedGrid(
            items,
            viewportWidth: 900,
            viewportHeight: 400,
            minItemWidth: 200,
            itemHeight: 80,
            columnSpacing: 12,
            rowSpacing: 12,
            overscanRows: 2);

        var window = ShowSized(scroller, 1000, 600);
        try
        {
            var panel = FindPanel(scroller);
            var initialRealized = panel.RealizedCount;
            initialRealized.ShouldBeLessThan(60);
            list.ContainerFromIndex(0).ShouldNotBeNull();
            list.ContainerFromIndex(200).ShouldBeNull();

            // Scroll to row 50 (index 200): y = 50 * (80 + 12) = 4600.
            scroller.Offset = new Vector(0, 4600);
            Dispatcher.UIThread.RunJobs();
            // Trigger one more layout tick for EffectiveViewportChanged -> Measure/Arrange.
            Dispatcher.UIThread.RunJobs();

            list.ContainerFromIndex(0).ShouldBeNull();
            var container200 = list.ContainerFromIndex(200);
            container200.ShouldNotBeNull();
            container200!.DataContext.ShouldBe("Param 200");
            container200.Bounds.Y.ShouldBe(4600, 1.0);

            // Realized count stays strictly bounded, and total children created stayed bounded via recycling!
            panel.RealizedCount.ShouldBeLessThan(70);
            panel.Children.Count.ShouldBeLessThan(120);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Responsive_Width_Reflows_Column_Count_Within_MinItemWidth_And_MaxColumns()
    {
        var items = Enumerable.Range(0, 40).Select(i => $"Card {i}").ToList();
        var (scroller, list, _) = CreateVirtualizedGrid(
            items,
            viewportWidth: 440,
            viewportHeight: 400,
            minItemWidth: 200,
            maxColumns: 5,
            itemHeight: 60,
            columnSpacing: 10,
            rowSpacing: 10,
            overscanRows: 1);

        var window = ShowSized(scroller, 1400, 600);
        try
        {
            var panel = FindPanel(scroller);
            // Width 440: floor((440 + 10) / 210) = 2 columns.
            panel.ColumnCount.ShouldBe(2);
            panel.RowCount.ShouldBe(20);

            // Widen to 850: floor((850 + 10) / 210) = 4 columns.
            scroller.Width = 850;
            Dispatcher.UIThread.RunJobs();
            panel.ColumnCount.ShouldBe(4);
            panel.RowCount.ShouldBe(10);

            // Verify cards in row 0 sit side-by-side with uniform width and no overlap.
            var c0 = list.ContainerFromIndex(0)!;
            var c1 = list.ContainerFromIndex(1)!;
            c0.Bounds.Width.ShouldBe(c1.Bounds.Width, 0.5);
            c1.Bounds.X.ShouldBe(c0.Bounds.Right + 10, 0.5);

            // Widen to 1350: floor((1350 + 10) / 210) = 6, capped by MaxColumns = 5.
            scroller.Width = 1350;
            Dispatcher.UIThread.RunJobs();
            panel.ColumnCount.ShouldBe(5);
            panel.RowCount.ShouldBe(8);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Dynamic_ObservableCollection_Add_Remove_Replace_And_Reset_Update_Cleanly()
    {
        var items = new ObservableCollection<string>(Enumerable.Range(0, 20).Select(i => $"Item {i}"));
        var (scroller, list, _) = CreateVirtualizedGrid(
            items,
            viewportWidth: 640,
            viewportHeight: 300,
            minItemWidth: 200,
            itemHeight: 60,
            columnSpacing: 10,
            rowSpacing: 10,
            overscanRows: 1);

        var window = ShowSized(scroller, 800, 500);
        try
        {
            var panel = FindPanel(scroller);
            // 640px => 3 columns, 20 items => 7 rows.
            panel.ColumnCount.ShouldBe(3);
            panel.RowCount.ShouldBe(7);

            // Insert at head.
            items.Insert(0, "Inserted Head");
            Dispatcher.UIThread.RunJobs();
            panel.RowCount.ShouldBe(7); // 21 items / 3 = 7 rows
            list.ContainerFromIndex(0)!.DataContext.ShouldBe("Inserted Head");
            list.ContainerFromIndex(1)!.DataContext.ShouldBe("Item 0");

            // Replace item at index 1.
            items[1] = "Replaced 1";
            Dispatcher.UIThread.RunJobs();
            list.ContainerFromIndex(1)!.DataContext.ShouldBe("Replaced 1");

            // Remove first 3 items (18 items => 6 rows).
            items.RemoveAt(0);
            items.RemoveAt(0);
            items.RemoveAt(0);
            Dispatcher.UIThread.RunJobs();
            panel.RowCount.ShouldBe(6);
            list.ContainerFromIndex(0)!.DataContext.ShouldBe("Item 2");

            // Clear all items (Reset).
            items.Clear();
            Dispatcher.UIThread.RunJobs();
            panel.RowCount.ShouldBe(0);
            panel.RealizedCount.ShouldBe(0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Auto_ItemHeight_Estimates_Uniform_Row_Height_From_Items()
    {
        var items = Enumerable.Range(0, 120).Select(i => $"Auto {i}").ToList();
        var (scroller, list, _) = CreateVirtualizedGrid(
            items,
            viewportWidth: 640,
            viewportHeight: 300,
            minItemWidth: 200,
            itemHeight: double.NaN,
            columnSpacing: 10,
            rowSpacing: 10,
            overscanRows: 1);

        list.ItemTemplate = new FuncDataTemplate<string>((value, _) => new Border
        {
            Height = 72,
            Child = new TextBlock { Text = value }
        });

        var window = ShowSized(scroller, 800, 500);
        try
        {
            var panel = FindPanel(scroller);
            panel.ColumnCount.ShouldBe(3);
            panel.RowCount.ShouldBe(40);
            panel.RealizedCount.ShouldBeLessThan(30);

            var c0 = list.ContainerFromIndex(0)!;
            var c3 = list.ContainerFromIndex(3)!;
            c0.Bounds.Height.ShouldBe(72, 0.5);
            c3.Bounds.Y.ShouldBe(82, 0.5); // 72 + 10 spacing
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ScrollIntoView_Realizes_Offscreen_Item()
    {
        var items = Enumerable.Range(0, 400).Select(i => $"Param {i}").ToList();
        var (scroller, list, _) = CreateVirtualizedGrid(
            items,
            viewportWidth: 860,
            viewportHeight: 320,
            minItemWidth: 200,
            itemHeight: 64,
            columnSpacing: 12,
            rowSpacing: 12,
            overscanRows: 1);

        var window = ShowSized(scroller, 1000, 500);
        try
        {
            list.ContainerFromIndex(300).ShouldBeNull();
            list.ScrollIntoView(300);
            Dispatcher.UIThread.RunJobs();
            Dispatcher.UIThread.RunJobs();

            var target = list.ContainerFromIndex(300);
            target.ShouldNotBeNull();
            target!.DataContext.ShouldBe("Param 300");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Direct_Children_Without_ItemsControl_Arrange_Uniformly()
    {
        var panel = new VirtualizingUniformWrapPanel
        {
            Width = 420,
            MinItemWidth = 120,
            ItemHeight = 50,
            ColumnSpacing = 10,
            RowSpacing = 10,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };
        for (var i = 0; i < 7; i++)
        {
            panel.Children.Add(new Border());
        }

        var window = ShowSized(panel, 600, 400);
        try
        {
            // floor((420 + 10) / 130) = 3 columns; columnWidth = (420 - 20) / 3 = 133.333...
            panel.ColumnCount.ShouldBe(3);
            panel.RowCount.ShouldBe(3);
            panel.Children[0].Bounds.Y.ShouldBe(0, 0.5);
            panel.Children[3].Bounds.Y.ShouldBe(60, 0.5);
            panel.Children[6].Bounds.Y.ShouldBe(120, 0.5);
            panel.Children[0].Bounds.Width.ShouldBe(panel.Children[1].Bounds.Width, 0.5);
        }
        finally
        {
            window.Close();
        }
    }
}
