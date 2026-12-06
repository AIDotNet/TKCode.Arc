using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>Numeric scale used along the horizontal axis of a <see cref="Beeswarm"/> chart.</summary>
public enum BeeswarmScale
{
    /// <summary>Linear spacing proportional to raw metric values.</summary>
    Linear,

    /// <summary>Base-10 logarithmic spacing for positive values spanning orders of magnitude.</summary>
    Log
}

/// <summary>A selected horizontal value interval on a <see cref="Beeswarm"/> plot, in the active metric's units.</summary>
public readonly record struct BeeswarmRange
{
    /// <summary>Creates a range, normalizing <paramref name="start"/> and <paramref name="end"/> so <see cref="Start"/> is not greater than <see cref="End"/>.</summary>
    public BeeswarmRange(double start, double end)
    {
        if (start <= end)
        {
            Start = start;
            End = end;
        }
        else
        {
            Start = end;
            End = start;
        }
    }

    /// <summary>Lower inclusive bound of the brushed range in metric units.</summary>
    public double Start { get; }

    /// <summary>Upper inclusive bound of the brushed range in metric units.</summary>
    public double End { get; }

    /// <summary>Width of the range (<c>End - Start</c>).</summary>
    public double Span => End - Start;

    /// <summary>Returns true when <paramref name="value"/> lies within [<see cref="Start"/>, <see cref="End"/>].</summary>
    public bool Contains(double value) => double.IsFinite(value) && value >= Start && value <= End;
}

/// <summary>One measure that a <see cref="Beeswarm"/> chart can display along its x axis.</summary>
public sealed class BeeswarmMetric
{
    /// <summary>Creates an empty metric definition (for XAML).</summary>
    public BeeswarmMetric()
    {
    }

    /// <summary>Creates a metric definition.</summary>
    public BeeswarmMetric(
        string key,
        string label,
        BeeswarmScale scale = BeeswarmScale.Linear,
        Func<double, string>? valueFormatter = null,
        Func<double, string>? tickFormatter = null,
        string? unit = null)
    {
        Key = key;
        Label = label;
        Scale = scale;
        ValueFormatter = valueFormatter;
        TickFormatter = tickFormatter;
        Unit = unit;
    }

    /// <summary>Key looked up in each <see cref="BeeswarmItem.Values"/> dictionary.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Human-readable label shown in tooltips, axis summaries, and screen readers.</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>Axis scale used when this metric is active (linear or log).</summary>
    public BeeswarmScale Scale { get; set; } = BeeswarmScale.Linear;

    /// <summary>Optional unit suffix appended by the default formatter when <see cref="ValueFormatter"/> is null.</summary>
    public string? Unit { get; set; }

    /// <summary>Optional custom formatter for tooltip, summary, and assistive readings.</summary>
    public Func<double, string>? ValueFormatter { get; set; }

    /// <summary>Optional custom formatter for x-axis tick labels; falls back to <see cref="ValueFormatter"/> or compact/grouped numbers.</summary>
    public Func<double, string>? TickFormatter { get; set; }
}

/// <summary>One category of a <see cref="Beeswarm"/> chart, defining a legend toggle and dot color.</summary>
public sealed class BeeswarmCategory
{
    /// <summary>Creates an empty category (for XAML).</summary>
    public BeeswarmCategory()
    {
    }

    /// <summary>Creates a category.</summary>
    public BeeswarmCategory(string key, string label, Color? color = null)
    {
        Key = key;
        Label = label;
        Color = color;
    }

    /// <summary>Key matched against <see cref="BeeswarmItem.Category"/>.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Display name shown in the legend toggle, tooltips, and assistive text.</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>Optional fixed dot color; null uses the category's position in the chart palette (<c>Series1..4</c>).</summary>
    public Color? Color { get; set; }
}

/// <summary>One item plotted as a single dot in a <see cref="Beeswarm"/> chart.</summary>
public sealed class BeeswarmItem
{
    /// <summary>Creates an empty item (for XAML).</summary>
    public BeeswarmItem()
    {
    }

    /// <summary>Creates a single-metric item with an optional row group and size encoding.</summary>
    public BeeswarmItem(string id, string label, string category, double value, string? group = null, double? size = null)
    {
        Id = id;
        Label = label;
        Category = category;
        Value = value;
        Group = group;
        Size = size;
    }

    /// <summary>Creates a multi-metric item with named measure values, optional row groups, and optional size encoding.</summary>
    public BeeswarmItem(
        string id,
        string label,
        string category,
        IEnumerable<KeyValuePair<string, double>> values,
        IEnumerable<KeyValuePair<string, string>>? groups = null,
        double? size = null)
    {
        Id = id;
        Label = label;
        Category = category;
        Size = size;
        if (values is not null)
        {
            foreach (var (k, v) in values)
            {
                Values[k] = v;
            }
        }
        if (groups is not null)
        {
            foreach (var (k, v) in groups)
            {
                Groups[k] = v;
            }
        }
    }

    /// <summary>Stable identity so dots flow along springs when the metric, grouping, or data change.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Display name shown in the tooltip and announced to assistive technology.</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>Category key matching <see cref="BeeswarmCategory.Key"/>.</summary>
    public string Category { get; set; } = string.Empty;

    /// <summary>Direct measure value used when <see cref="Beeswarm.Metric"/> is not specified or absent from <see cref="Values"/>.</summary>
    public double Value { get; set; } = double.NaN;

    /// <summary>Optional positive value encoding dot area; when present on any visible item, dot radii scale without overlap.</summary>
    public double? Size { get; set; }

    /// <summary>Direct row group name used when <see cref="Beeswarm.GroupBy"/> is null.</summary>
    public string? Group { get; set; }

    /// <summary>Measure values keyed by <see cref="BeeswarmMetric.Key"/>.</summary>
    public IDictionary<string, double> Values { get; set; } = new Dictionary<string, double>(StringComparer.Ordinal);

    /// <summary>Row-grouping attributes keyed by <see cref="Beeswarm.GroupBy"/>.</summary>
    public IDictionary<string, string> Groups { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Returns the value for <paramref name="metricKey"/>, falling back to <see cref="Value"/> when appropriate.</summary>
    public double ValueOf(string? metricKey)
    {
        if (!string.IsNullOrEmpty(metricKey) && Values.TryGetValue(metricKey, out var value))
        {
            return value;
        }
        return Value;
    }

    /// <summary>Returns the group value for <paramref name="groupBy"/>, falling back to <see cref="Group"/> when appropriate.</summary>
    public string? GroupOf(string? groupBy)
    {
        if (!string.IsNullOrEmpty(groupBy) && Groups.TryGetValue(groupBy, out var group))
        {
            return group;
        }
        return Group;
    }
}

/// <summary>Arguments of <see cref="Beeswarm.BrushChanged"/>.</summary>
public sealed class BeeswarmBrushChangedEventArgs : EventArgs
{
    internal BeeswarmBrushChangedEventArgs(BeeswarmRange? range, IReadOnlyList<BeeswarmItem> selectedItems)
    {
        Range = range;
        SelectedItems = selectedItems;
    }

    /// <summary>Active brushed range in metric units, or null when the brush was cleared.</summary>
    public BeeswarmRange? Range { get; }

    /// <summary>Visible items whose active metric value falls inside <see cref="Range"/>, in ascending value order.</summary>
    public IReadOnlyList<BeeswarmItem> SelectedItems { get; }
}

/// <summary>Arguments of <see cref="Beeswarm.HiddenCategoriesChanged"/>.</summary>
public sealed class BeeswarmHiddenCategoriesChangedEventArgs : EventArgs
{
    internal BeeswarmHiddenCategoriesChangedEventArgs(IReadOnlyList<string> hiddenCategories)
    {
        HiddenCategories = hiddenCategories;
    }

    /// <summary>Category keys that are currently hidden.</summary>
    public IReadOnlyList<string> HiddenCategories { get; }
}

/// <summary>Arguments of <see cref="Beeswarm.ActiveItemChanged"/> and <see cref="Beeswarm.ItemInvoked"/>.</summary>
public sealed class BeeswarmItemEventArgs : EventArgs
{
    internal BeeswarmItemEventArgs(BeeswarmItem? item, double value, string? category, string? row)
    {
        Item = item;
        Value = value;
        Category = category;
        Row = row;
    }

    /// <summary>The active or invoked item, or null when cleared.</summary>
    public BeeswarmItem? Item { get; }

    /// <summary>The item's value on the active metric, or <see cref="double.NaN"/> when <see cref="Item"/> is null.</summary>
    public double Value { get; }

    /// <summary>Display label of the item's category, or null when <see cref="Item"/> is null.</summary>
    public string? Category { get; }

    /// <summary>Display label of the item's row when grouped, or null.</summary>
    public string? Row { get; }
}
