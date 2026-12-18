using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;

namespace TKCode.Arc.Tests.Tables;

// Issue #273: Table inline expandable RowDetails with row virtualization.
public class TableRowDetailsTests
{
    private sealed record DetailItem(string Name, string Value);
    private sealed record RowRecord(string Id, string Title, int Score, IReadOnlyList<DetailItem> Details);

    private static List<RowRecord> SampleRows(int count) => Enumerable.Range(0, count)
        .Select(i => new RowRecord(
            $"r{i:D4}",
            $"Record {i}",
            (count - i) * 10,
            i % 3 == 0
                ? [new DetailItem("Alpha", $"{i}.1"), new DetailItem("Beta", $"{i}.2"), new DetailItem("Gamma", $"{i}.3")]
                : [new DetailItem("Only", $"{i}.0")]))
        .ToList();

    private static Window Show(Table table)
    {
        var window = new Window { Content = table, Width = 800, Height = 500 };
        Motion.ArcMotion.SetLevel(window, Motion.ArcMotionLevel.Off);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    [AvaloniaFact]
    public void Expand_Collapse_And_Toggle_Grow_Row_Height_And_Raise_Events()
    {
        var built = 0;
        var rows = SampleRows(10);
        var table = new Table
        {
            Width = 720,
            Height = 360,
            ItemsSource = rows,
            RowKeySelector = item => ((RowRecord)item).Id,
            RowDetailsTemplate = new FuncDataTemplate<RowRecord>((row, _) =>
            {
                built++;
                return new Border { Height = 84, Child = new TextBlock { Text = $"Details:{row?.Id}" } };
            })
        };
        table.Columns.Add(new DataTableColumn { Header = "Title", Key = "title", ValueSelector = x => ((RowRecord)x).Title });
        table.Columns.Add(new DataTableColumn { Header = "Score", Key = "score", ValueSelector = x => ((RowRecord)x).Score });

        var events = new List<(string Key, bool Expanded)>();
        table.RowDetailsVisibilityChanged += (_, e) => events.Add(((string)e.Key, e.IsExpanded));

        var window = Show(table);
        try
        {
            // Collapsed by default: zero details templates instantiated and uniform row height preserved.
            built.ShouldBe(0);
            table.Layout.Variable.ShouldBeFalse();
            table.IsRowExpanded(rows[1]).ShouldBeFalse();

            // Expand row 1.
            table.ExpandRow(rows[1]).ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();

            table.IsRowExpanded(rows[1]).ShouldBeTrue();
            table.ExpandedRowKeys.ShouldContain("r0001");
            built.ShouldBe(1);
            table.Layout.Variable.ShouldBeTrue();
            table.Layout.RowExtent(0).ShouldBe(table.RowHeight);
            table.Layout.RowExtent(1).ShouldBe(table.RowHeight + 84);
            table.Layout.RowExtent(2).ShouldBe(table.RowHeight);

            var row1 = table.Presenter!.RowAt(1).ShouldNotBeNull();
            row1.DetailsControl.ShouldNotBeNull();
            row1.DetailsControl!.IsVisible.ShouldBeTrue();
            row1.DetailsControl.Bounds.Width.ShouldBe(table.Layout.Width);
            row1.DetailsControl.Bounds.Top.ShouldBe(table.RowHeight);

            // Toggle collapses it back and returns to uniform row heights.
            table.ToggleRowDetails(rows[1]).ShouldBeFalse();
            Dispatcher.UIThread.RunJobs();
            table.IsRowExpanded(rows[1]).ShouldBeFalse();
            table.Layout.Variable.ShouldBeFalse();
            row1.DetailsControl.IsVisible.ShouldBeFalse();

            events.ShouldBe([("r0001", true), ("r0001", false)]);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Expander_Click_Toggles_Details_Without_Selecting_Row()
    {
        var rows = SampleRows(6);
        var table = new Table
        {
            Width = 720,
            Height = 360,
            IsSelectable = true,
            SelectsOnRowClick = false,
            ItemsSource = rows,
            RowKeySelector = item => ((RowRecord)item).Id,
            RowDetailsTemplate = new FuncDataTemplate<RowRecord>((row, _) => new Border { Height = 60 })
        };
        table.Columns.Add(new DataTableColumn { Header = "Title", Key = "title", ValueSelector = x => ((RowRecord)x).Title });

        var window = Show(table);
        try
        {
            var row = table.Presenter!.RowAt(0).ShouldNotBeNull();
            // Expander column sits immediately right of the checkbox column.
            var expanderX = table.Layout.SelectWidth + table.Layout.ExpanderWidth / 2;
            var clickPoint = row.TranslatePoint(new Point(expanderX, table.RowHeight / 2), window)!.Value;
            window.MouseDown(clickPoint, MouseButton.Left);
            window.MouseUp(clickPoint, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            table.IsRowExpanded(rows[0]).ShouldBeTrue();
            table.SelectedItems!.Count.ShouldBe(0);

            // Clicking inside the details area must also leave selection alone even if SelectsOnRowClick is true.
            table.SelectsOnRowClick = true;
            var detailsPoint = row.TranslatePoint(new Point(120, table.RowHeight + 20), window)!.Value;
            window.MouseDown(detailsPoint, MouseButton.Left);
            window.MouseUp(detailsPoint, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            table.SelectedItems!.Count.ShouldBe(0);

            // Clicking the expander again collapses the row without selecting it.
            window.MouseDown(clickPoint, MouseButton.Left);
            window.MouseUp(clickPoint, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            table.IsRowExpanded(rows[0]).ShouldBeFalse();
            table.SelectedItems!.Count.ShouldBe(0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Expansion_Follows_RowKey_Across_Sorting_And_Source_Refresh()
    {
        var rows = SampleRows(8);
        var table = new Table
        {
            Width = 720,
            Height = 360,
            ItemsSource = rows,
            RowKeySelector = item => ((RowRecord)item).Id,
            RowDetailsTemplate = new FuncDataTemplate<RowRecord>((row, _) => new Border { Height = 64 })
        };
        table.Columns.Add(new DataTableColumn { Header = "Title", Key = "title", ValueSelector = x => ((RowRecord)x).Title, IsSortable = true });
        table.Columns.Add(new DataTableColumn { Header = "Score", Key = "score", ValueSelector = x => ((RowRecord)x).Score, IsSortable = true });

        var window = Show(table);
        try
        {
            table.ExpandRow(rows[2]).ShouldBeTrue(); // key = r0002, Score = 60
            Dispatcher.UIThread.RunJobs();
            table.Layout.RowExtent(2).ShouldBe(table.RowHeight + 64);

            // Sort ascending by Score: r0002 (Score 60) moves to display index 5.
            table.SortKey = "score";
            table.SortDirection = DataTableSortDirection.Ascending;
            Dispatcher.UIThread.RunJobs();

            table.IsRowExpanded(rows[2]).ShouldBeTrue();
            table.Layout.RowExtent(5).ShouldBe(table.RowHeight + 64);
            table.Layout.RowExtent(2).ShouldBe(table.RowHeight);

            // Replace ItemsSource with fresh instances sharing the same RowKey.
            var refreshed = SampleRows(8);
            table.ItemsSource = refreshed;
            Dispatcher.UIThread.RunJobs();

            table.IsRowExpanded(refreshed[2]).ShouldBeTrue();
            table.Layout.RowExtent(5).ShouldBe(table.RowHeight + 64);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void CanExpandRowSelector_And_VisibilityModes_Control_Expansion()
    {
        var rows = SampleRows(6);
        var table = new Table
        {
            Width = 720,
            Height = 360,
            ItemsSource = rows,
            RowKeySelector = item => ((RowRecord)item).Id,
            CanExpandRowSelector = item => ((RowRecord)item).Details.Count > 1,
            RowDetailsTemplate = new FuncDataTemplate<RowRecord>((row, _) => new Border { Height = 50 })
        };
        table.Columns.Add(new DataTableColumn { Header = "Title", Key = "title", ValueSelector = x => ((RowRecord)x).Title });

        var window = Show(table);
        try
        {
            // Row 1 has only 1 detail -> cannot expand; Row 0 has 3 details -> can expand.
            table.ExpandRow(rows[1]).ShouldBeFalse();
            table.IsRowExpanded(rows[1]).ShouldBeFalse();
            table.ExpandRow(rows[0]).ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            table.IsRowExpanded(rows[0]).ShouldBeTrue();

            // Collapsed mode hides details even though the key remains remembered.
            table.RowDetailsVisibilityMode = TableRowDetailsVisibilityMode.Collapsed;
            Dispatcher.UIThread.RunJobs();
            table.IsRowExpanded(rows[0]).ShouldBeFalse();
            table.Layout.Variable.ShouldBeFalse();

            // Visible mode expands all expandable rows (rows 0 and 3) but leaves non-expandable rows collapsed.
            table.RowDetailsVisibilityMode = TableRowDetailsVisibilityMode.Visible;
            Dispatcher.UIThread.RunJobs();
            table.IsRowExpanded(rows[0]).ShouldBeTrue();
            table.IsRowExpanded(rows[1]).ShouldBeFalse();
            table.IsRowExpanded(rows[3]).ShouldBeTrue();
            table.Layout.RowExtent(0).ShouldBe(table.RowHeight + 50);
            table.Layout.RowExtent(1).ShouldBe(table.RowHeight);
            table.Layout.RowExtent(3).ShouldBe(table.RowHeight + 50);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Two_Thousand_Rows_Stay_Virtualized_When_Collapsed_And_When_All_Expanded()
    {
        var built = 0;
        var rows = SampleRows(2000);
        var table = new Table
        {
            Width = 720,
            Height = 360,
            ShowRowExpander = false,
            ItemsSource = rows,
            RowKeySelector = item => ((RowRecord)item).Id,
            RowDetailsTemplate = new FuncDataTemplate<RowRecord>((row, _) =>
            {
                built++;
                return new Border { Height = 72, Child = new TextBlock { Text = row?.Id } };
            })
        };
        table.Columns.Add(new DataTableColumn { Header = "Title", Key = "title", ValueSelector = x => ((RowRecord)x).Title });

        var window = Show(table);
        try
        {
            // Collapsed: 0 details built, bounded realized rows.
            built.ShouldBe(0);
            table.Layout.ExpanderWidth.ShouldBe(0);
            table.Presenter!.RealizedCount.ShouldBeLessThan(30);

            // Expand all 2,000 rows: only visible viewport + buffer rows instantiate details controls!
            table.ExpandAllRows();
            Dispatcher.UIThread.RunJobs();

            table.ExpandedRowKeys.Count.ShouldBe(2000);
            table.Presenter.RealizedCount.ShouldBeLessThan(30);
            built.ShouldBeGreaterThan(0);
            built.ShouldBeLessThan(30);

            // Collapse all restores uniform height.
            table.CollapseAllRows();
            Dispatcher.UIThread.RunJobs();
            table.ExpandedRowKeys.Count.ShouldBe(0);
            table.Layout.Variable.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }
}
