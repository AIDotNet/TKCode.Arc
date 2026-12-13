using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;

namespace TKCode.Arc;

/// <summary>
/// A virtualized, responsive multi-column wrap panel that arranges uniform-width cards into equal columns and
/// realizes only the rows intersecting the effective viewport plus <see cref="OverscanRows"/>, recycling off-screen
/// containers through a pool. Designed as an <see cref="ItemsControl.ItemsPanel"/> for dense parameter and
/// diagnostics grids inside a <see cref="ScrollViewer"/> (including multiple grouped lists sharing one outer
/// scroller), and also supports direct <see cref="Panel.Children"/> when used standalone.
/// </summary>
public class VirtualizingUniformWrapPanel : VirtualizingPanel
{
    private const double DefaultEstimatedItemHeight = 88;
    private const double FallbackViewportHeight = 600;
    private const int MinPoolLimit = 64;

    private static readonly object s_ownContainer = new();

    private static readonly AttachedProperty<object?> RecycleKeyProperty =
        AvaloniaProperty.RegisterAttached<VirtualizingUniformWrapPanel, Control, object?>("RecycleKey");

    /// <summary>Minimum width of each column when <see cref="Columns"/> is 0 and column count adapts to viewport width.</summary>
    public static readonly StyledProperty<double> MinItemWidthProperty =
        AvaloniaProperty.Register<VirtualizingUniformWrapPanel, double>(nameof(MinItemWidth), 220, coerce: CoerceNonNegative);

    /// <summary>Fixed number of columns when greater than 0; 0 computes columns responsively from <see cref="MinItemWidth"/>.</summary>
    public static readonly StyledProperty<int> ColumnsProperty =
        AvaloniaProperty.Register<VirtualizingUniformWrapPanel, int>(nameof(Columns), 0, coerce: CoerceNonNegativeInt);

    /// <summary>Minimum number of columns when computing columns responsively (at least 1).</summary>
    public static readonly StyledProperty<int> MinColumnsProperty =
        AvaloniaProperty.Register<VirtualizingUniformWrapPanel, int>(nameof(MinColumns), 1, coerce: CoerceMinColumns);

    /// <summary>Maximum number of columns when computing columns responsively; 0 means no upper limit.</summary>
    public static readonly StyledProperty<int> MaxColumnsProperty =
        AvaloniaProperty.Register<VirtualizingUniformWrapPanel, int>(nameof(MaxColumns), 0, coerce: CoerceNonNegativeInt);

    /// <summary>
    /// Uniform height of each item row. When <see cref="double.NaN"/> (the default), the height is measured from
    /// realized items and kept uniform across rows.
    /// </summary>
    public static readonly StyledProperty<double> ItemHeightProperty =
        AvaloniaProperty.Register<VirtualizingUniformWrapPanel, double>(nameof(ItemHeight), double.NaN, coerce: CoerceItemHeight);

    /// <summary>Horizontal spacing between adjacent columns.</summary>
    public static readonly StyledProperty<double> ColumnSpacingProperty =
        AvaloniaProperty.Register<VirtualizingUniformWrapPanel, double>(nameof(ColumnSpacing), 12, coerce: CoerceNonNegative);

    /// <summary>Vertical spacing between adjacent rows.</summary>
    public static readonly StyledProperty<double> RowSpacingProperty =
        AvaloniaProperty.Register<VirtualizingUniformWrapPanel, double>(nameof(RowSpacing), 12, coerce: CoerceNonNegative);

    /// <summary>Number of extra rows realized above and below the effective viewport to keep scrolling smooth.</summary>
    public static readonly StyledProperty<int> OverscanRowsProperty =
        AvaloniaProperty.Register<VirtualizingUniformWrapPanel, int>(nameof(OverscanRows), 2, coerce: CoerceNonNegativeInt);

    private readonly SortedDictionary<int, Control> _realized = new();
    private readonly List<int> _scratchIndices = new();
    private readonly List<(int OldIndex, int NewIndex, Control Container)> _shiftScratch = new();
    private Dictionary<object, Stack<Control>>? _pool;

    private Rect _viewport;
    private bool _hasViewport;
    private bool _hasArranged;
    private int _columnCount = 1;
    private int _rowCount;
    private int _firstRealizedRow;
    private int _lastRealizedRow = -1;
    private double _measuredColumnWidth;
    private double _measuredRowHeight = DefaultEstimatedItemHeight;
    private double _estimatedItemHeight;
    private double _estimatedForWidth = double.NaN;

    static VirtualizingUniformWrapPanel()
    {
        AffectsMeasure<VirtualizingUniformWrapPanel>(
            MinItemWidthProperty,
            ColumnsProperty,
            MinColumnsProperty,
            MaxColumnsProperty,
            ItemHeightProperty,
            ColumnSpacingProperty,
            RowSpacingProperty,
            OverscanRowsProperty);
    }

    /// <summary>Initializes a new <see cref="VirtualizingUniformWrapPanel"/>.</summary>
    public VirtualizingUniformWrapPanel()
    {
        EffectiveViewportChanged += OnEffectiveViewportChanged;
    }

    /// <inheritdoc cref="MinItemWidthProperty"/>
    public double MinItemWidth
    {
        get => GetValue(MinItemWidthProperty);
        set => SetValue(MinItemWidthProperty, value);
    }

    /// <inheritdoc cref="ColumnsProperty"/>
    public int Columns
    {
        get => GetValue(ColumnsProperty);
        set => SetValue(ColumnsProperty, value);
    }

    /// <inheritdoc cref="MinColumnsProperty"/>
    public int MinColumns
    {
        get => GetValue(MinColumnsProperty);
        set => SetValue(MinColumnsProperty, value);
    }

    /// <inheritdoc cref="MaxColumnsProperty"/>
    public int MaxColumns
    {
        get => GetValue(MaxColumnsProperty);
        set => SetValue(MaxColumnsProperty, value);
    }

    /// <inheritdoc cref="ItemHeightProperty"/>
    public double ItemHeight
    {
        get => GetValue(ItemHeightProperty);
        set => SetValue(ItemHeightProperty, value);
    }

    /// <inheritdoc cref="ColumnSpacingProperty"/>
    public double ColumnSpacing
    {
        get => GetValue(ColumnSpacingProperty);
        set => SetValue(ColumnSpacingProperty, value);
    }

    /// <inheritdoc cref="RowSpacingProperty"/>
    public double RowSpacing
    {
        get => GetValue(RowSpacingProperty);
        set => SetValue(RowSpacingProperty, value);
    }

    /// <inheritdoc cref="OverscanRowsProperty"/>
    public int OverscanRows
    {
        get => GetValue(OverscanRowsProperty);
        set => SetValue(OverscanRowsProperty, value);
    }

    /// <summary>The resolved number of columns from the last layout pass.</summary>
    public int ColumnCount => _columnCount;

    /// <summary>The total number of rows from the last layout pass.</summary>
    public int RowCount => _rowCount;

    /// <summary>The number of item containers currently realized in the panel.</summary>
    public int RealizedCount => _realized.Count;

    /// <summary>The number of containers currently held in the recycle pool (internal diagnostics).</summary>
    internal int PooledCount
    {
        get
        {
            if (_pool is null)
            {
                return 0;
            }
            var total = 0;
            foreach (var stack in _pool.Values)
            {
                total += stack.Count;
            }
            return total;
        }
    }

    private static double CoerceNonNegative(AvaloniaObject sender, double value)
        => double.IsNaN(value) || double.IsInfinity(value) ? 0 : Math.Max(0, value);

    private static double CoerceItemHeight(AvaloniaObject sender, double value)
    {
        if (double.IsNaN(value))
        {
            return double.NaN;
        }
        if (double.IsInfinity(value) || value <= 0)
        {
            return double.NaN;
        }
        return value;
    }

    private static int CoerceNonNegativeInt(AvaloniaObject sender, int value) => Math.Max(0, value);

    private static int CoerceMinColumns(AvaloniaObject sender, int value) => Math.Max(1, value);

    private int ResolveColumns(double availableWidth, double colSpacing)
    {
        var fixedColumns = Columns;
        if (fixedColumns > 0)
        {
            return fixedColumns;
        }
        var minCols = Math.Max(1, MinColumns);
        var maxCols = MaxColumns;
        if (!double.IsFinite(availableWidth) || MinItemWidth <= 0)
        {
            var fallback = minCols;
            if (maxCols > 0)
            {
                fallback = Math.Min(fallback, maxCols);
            }
            return Math.Max(1, fallback);
        }
        var fit = (int)Math.Floor((availableWidth + colSpacing) / (MinItemWidth + colSpacing));
        var columns = Math.Max(minCols, fit);
        if (maxCols > 0)
        {
            columns = Math.Min(columns, maxCols);
        }
        return Math.Max(1, columns);
    }

    private double ResolveColumnWidth(double availableWidth, int columns, double colSpacing)
    {
        if (double.IsFinite(availableWidth))
        {
            return Math.Max(0, (availableWidth - (columns - 1) * colSpacing) / columns);
        }
        return MinItemWidth > 0 ? MinItemWidth : 220;
    }

    private double ResolveRowHeight()
    {
        var explicitHeight = ItemHeight;
        if (double.IsFinite(explicitHeight) && explicitHeight > 0)
        {
            return explicitHeight;
        }
        return _estimatedItemHeight > 0 ? _estimatedItemHeight : DefaultEstimatedItemHeight;
    }

    private (int FirstRow, int LastRow) ComputeRowRange(int rowCount, double rowHeight, double rowSpacing, double availableHeight)
    {
        if (rowCount <= 0)
        {
            return (0, -1);
        }
        var stride = rowHeight + rowSpacing;
        if (stride <= 0)
        {
            return (0, rowCount - 1);
        }

        double top;
        double bottom;
        if (_hasViewport)
        {
            if (_viewport.Width <= 0 || _viewport.Height <= 0)
            {
                if (_hasArranged && Bounds.Height > 0)
                {
                    return (0, -1);
                }
                top = 0;
                bottom = EstimateInitialViewportHeight(availableHeight);
            }
            else
            {
                top = _viewport.Top;
                bottom = _viewport.Bottom;
            }
        }
        else
        {
            top = 0;
            bottom = EstimateInitialViewportHeight(availableHeight);
        }

        var overscan = OverscanRows;
        var rawFirst = (int)Math.Floor(top / stride) - overscan;
        var rawLast = (int)Math.Floor(Math.Max(0, bottom - 1e-6) / stride) + overscan;
        if (bottom <= 0 || rawLast < 0 || rawFirst >= rowCount)
        {
            return (0, -1);
        }
        return (Math.Max(0, rawFirst), Math.Min(rowCount - 1, rawLast));
    }

    private double EstimateInitialViewportHeight(double availableHeight)
    {
        if (double.IsFinite(availableHeight) && availableHeight > 0)
        {
            return availableHeight;
        }
        for (Visual? current = this.GetVisualParent(); current is not null; current = current.GetVisualParent())
        {
            if (current is ScrollViewer sv)
            {
                if (sv.Viewport.Height > 0)
                {
                    return sv.Viewport.Height;
                }
                if (sv.Bounds.Height > 0)
                {
                    return sv.Bounds.Height;
                }
                if (double.IsFinite(sv.Height) && sv.Height > 0)
                {
                    return sv.Height;
                }
            }
        }
        return FallbackViewportHeight;
    }

    private void OnEffectiveViewportChanged(object? sender, EffectiveViewportChangedEventArgs e)
    {
        var viewport = e.EffectiveViewport;
        if (double.IsNaN(viewport.X) || double.IsNaN(viewport.Y) ||
            double.IsNaN(viewport.Width) || double.IsNaN(viewport.Height) ||
            double.IsInfinity(viewport.Width) || double.IsInfinity(viewport.Height))
        {
            return;
        }

        _viewport = viewport;
        _hasViewport = true;

        if (ItemsControl is null || _rowCount <= 0)
        {
            return;
        }

        var (firstRow, lastRow) = ComputeRowRange(_rowCount, _measuredRowHeight, RowSpacing, double.PositiveInfinity);
        if (firstRow != _firstRealizedRow || lastRow != _lastRealizedRow ||
            (firstRow <= lastRow && _realized.Count == 0) ||
            (firstRow > lastRow && _realized.Count > 0))
        {
            InvalidateMeasure();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var colSpacing = ColumnSpacing;
        var rowSpacing = RowSpacing;
        var columns = ResolveColumns(availableSize.Width, colSpacing);
        var colWidth = ResolveColumnWidth(availableSize.Width, columns, colSpacing);

        if (ItemsControl is null)
        {
            return MeasureDirectChildren(availableSize, columns, colWidth, colSpacing, rowSpacing);
        }

        var items = Items;
        var itemCount = items.Count;
        var rowCount = itemCount > 0 ? (itemCount + columns - 1) / columns : 0;

        var hasExplicitHeight = double.IsFinite(ItemHeight) && ItemHeight > 0;
        if (!hasExplicitHeight && (!double.IsFinite(_estimatedForWidth) || Math.Abs(colWidth - _estimatedForWidth) > 0.5))
        {
            _estimatedItemHeight = 0;
            _estimatedForWidth = colWidth;
        }

        if (itemCount == 0)
        {
            RecycleAll(removingFromItems: false);
            _columnCount = columns;
            _rowCount = 0;
            _firstRealizedRow = 0;
            _lastRealizedRow = -1;
            _measuredColumnWidth = colWidth;
            _measuredRowHeight = ResolveRowHeight();
            return new Size(double.IsFinite(availableSize.Width) ? availableSize.Width : 0, 0);
        }

        // Seed auto-height from item 0 once so row range math uses the true card height even on first measure.
        if (!hasExplicitHeight && _estimatedItemHeight <= 0)
        {
            var probe = Realize(0);
            if (probe is not null)
            {
                probe.Measure(new Size(colWidth, double.PositiveInfinity));
                if (probe.DesiredSize.Height > 0)
                {
                    _estimatedItemHeight = probe.DesiredSize.Height;
                }
            }
        }

        var rowHeight = ResolveRowHeight();
        var (firstRow, lastRow) = ComputeRowRange(rowCount, rowHeight, rowSpacing, availableSize.Height);
        var firstIndex = firstRow <= lastRow ? firstRow * columns : 0;
        var lastIndex = firstRow <= lastRow ? Math.Min(itemCount - 1, (lastRow + 1) * columns - 1) : -1;

        // Recycle out-of-range containers first so newly entering rows immediately reuse them from the pool.
        _scratchIndices.Clear();
        foreach (var pair in _realized)
        {
            var idx = pair.Key;
            if (idx >= itemCount)
            {
                _scratchIndices.Add(idx);
            }
            else if (idx < firstIndex || idx > lastIndex)
            {
                if (!pair.Value.IsKeyboardFocusWithin)
                {
                    _scratchIndices.Add(idx);
                }
            }
        }
        foreach (var idx in _scratchIndices)
        {
            Recycle(idx, removingFromItems: false);
        }

        var itemConstraint = hasExplicitHeight
            ? new Size(colWidth, rowHeight)
            : new Size(colWidth, double.PositiveInfinity);

        var maxMeasuredHeight = _estimatedItemHeight;
        for (var i = firstIndex; i <= lastIndex; i++)
        {
            var container = Realize(i);
            if (container is null)
            {
                continue;
            }
            container.Measure(itemConstraint);
            if (!hasExplicitHeight && container.DesiredSize.Height > maxMeasuredHeight)
            {
                maxMeasuredHeight = container.DesiredSize.Height;
            }
        }

        // Measure any pinned focused containers that stayed realized outside the visible window.
        foreach (var pair in _realized)
        {
            if (pair.Key < firstIndex || pair.Key > lastIndex)
            {
                pair.Value.Measure(itemConstraint);
            }
        }

        if (!hasExplicitHeight && maxMeasuredHeight > 0)
        {
            _estimatedItemHeight = maxMeasuredHeight;
            rowHeight = maxMeasuredHeight;
        }

        TrimPool();

        _columnCount = columns;
        _rowCount = rowCount;
        _firstRealizedRow = firstRow;
        _lastRealizedRow = lastRow;
        _measuredColumnWidth = colWidth;
        _measuredRowHeight = rowHeight;

        var totalWidth = double.IsFinite(availableSize.Width)
            ? availableSize.Width
            : columns * colWidth + (columns - 1) * colSpacing;
        var totalHeight = rowCount * rowHeight + Math.Max(0, rowCount - 1) * rowSpacing;
        return new Size(Math.Max(0, totalWidth), Math.Max(0, totalHeight));
    }

    private Size MeasureDirectChildren(Size availableSize, int columns, double colWidth, double colSpacing, double rowSpacing)
    {
        var children = Children;
        var visibleCount = 0;
        var hasExplicitHeight = double.IsFinite(ItemHeight) && ItemHeight > 0;
        var rowHeight = hasExplicitHeight ? ItemHeight : 0.0;
        var constraint = hasExplicitHeight ? new Size(colWidth, rowHeight) : new Size(colWidth, double.PositiveInfinity);

        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            if (!child.IsVisible)
            {
                continue;
            }
            visibleCount++;
            child.Measure(constraint);
            if (!hasExplicitHeight)
            {
                rowHeight = Math.Max(rowHeight, child.DesiredSize.Height);
            }
        }

        var rowCount = visibleCount > 0 ? (visibleCount + columns - 1) / columns : 0;
        _columnCount = columns;
        _rowCount = rowCount;
        _measuredColumnWidth = colWidth;
        _measuredRowHeight = rowHeight > 0 ? rowHeight : DefaultEstimatedItemHeight;

        var totalWidth = double.IsFinite(availableSize.Width)
            ? availableSize.Width
            : columns * colWidth + (columns - 1) * colSpacing;
        var totalHeight = rowCount > 0 ? rowCount * rowHeight + (rowCount - 1) * rowSpacing : 0;
        return new Size(Math.Max(0, totalWidth), Math.Max(0, totalHeight));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _hasArranged = true;
        var columns = Math.Max(1, _columnCount);
        var colSpacing = ColumnSpacing;
        var rowSpacing = RowSpacing;
        var colWidth = double.IsFinite(finalSize.Width)
            ? Math.Max(0, (finalSize.Width - (columns - 1) * colSpacing) / columns)
            : _measuredColumnWidth;
        var rowHeight = _measuredRowHeight;

        if (ItemsControl is null)
        {
            var visibleIndex = 0;
            for (var i = 0; i < Children.Count; i++)
            {
                var child = Children[i];
                if (!child.IsVisible)
                {
                    child.Arrange(default);
                    continue;
                }
                var row = visibleIndex / columns;
                var col = visibleIndex % columns;
                child.Arrange(new Rect(
                    col * (colWidth + colSpacing),
                    row * (rowHeight + rowSpacing),
                    colWidth,
                    rowHeight));
                visibleIndex++;
            }
            return finalSize;
        }

        foreach (var pair in _realized)
        {
            var index = pair.Key;
            var row = index / columns;
            var col = index % columns;
            pair.Value.Arrange(new Rect(
                col * (colWidth + colSpacing),
                row * (rowHeight + rowSpacing),
                colWidth,
                rowHeight));
        }

        return finalSize;
    }

    private Control? Realize(int index)
    {
        if (_realized.TryGetValue(index, out var existing))
        {
            return existing;
        }
        var generator = ItemContainerGenerator;
        var items = Items;
        if (generator is null || index < 0 || index >= items.Count)
        {
            return null;
        }
        var item = items[index];
        Control control;
        if (!generator.NeedsContainer(item, index, out var recycleKey))
        {
            control = (Control)item!;
            if (!control.IsSet(RecycleKeyProperty))
            {
                generator.PrepareItemContainer(control, control, index);
                AddInternalChild(control);
                control.SetValue(RecycleKeyProperty, s_ownContainer);
                generator.ItemContainerPrepared(control, item, index);
            }
            control.IsVisible = true;
        }
        else if (recycleKey is not null &&
                 _pool is not null &&
                 _pool.TryGetValue(recycleKey, out var stack) &&
                 stack.Count > 0)
        {
            control = stack.Pop();
            control.IsVisible = true;
            generator.PrepareItemContainer(control, item, index);
            generator.ItemContainerPrepared(control, item, index);
        }
        else
        {
            control = generator.CreateContainer(item, index, recycleKey);
            control.SetValue(RecycleKeyProperty, recycleKey);
            generator.PrepareItemContainer(control, item, index);
            AddInternalChild(control);
            generator.ItemContainerPrepared(control, item, index);
        }
        _realized[index] = control;
        return control;
    }

    private void Recycle(int index, bool removingFromItems)
    {
        if (!_realized.Remove(index, out var control))
        {
            return;
        }
        control.IsVisible = false;
        var key = control.GetValue(RecycleKeyProperty);
        if (ReferenceEquals(key, s_ownContainer))
        {
            if (removingFromItems)
            {
                control.ClearValue(RecycleKeyProperty);
                RemoveInternalChild(control);
            }
            return;
        }
        ItemContainerGenerator?.ClearItemContainer(control);
        if (key is null)
        {
            RemoveInternalChild(control);
            return;
        }
        _pool ??= new Dictionary<object, Stack<Control>>();
        if (!_pool.TryGetValue(key, out var stack))
        {
            stack = new Stack<Control>();
            _pool.Add(key, stack);
        }
        stack.Push(control);
    }

    private void RecycleAll(bool removingFromItems)
    {
        _scratchIndices.Clear();
        _scratchIndices.AddRange(_realized.Keys);
        foreach (var index in _scratchIndices)
        {
            Recycle(index, removingFromItems);
        }
    }

    private void TrimPool()
    {
        if (_pool is null)
        {
            return;
        }
        var limit = Math.Max(MinPoolLimit, _realized.Count * 2);
        var pooled = PooledCount;
        if (pooled <= limit)
        {
            return;
        }
        var toDrop = pooled - limit;
        foreach (var stack in _pool.Values)
        {
            while (toDrop > 0 && stack.Count > 0)
            {
                var control = stack.Pop();
                control.ClearValue(RecycleKeyProperty);
                RemoveInternalChild(control);
                toDrop--;
            }
            if (toDrop <= 0)
            {
                break;
            }
        }
    }

    protected override void OnItemsChanged(IReadOnlyList<object?> items, NotifyCollectionChangedEventArgs e)
    {
        base.OnItemsChanged(items, e);

        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add when e.NewItems is { Count: > 0 } && e.NewStartingIndex >= 0:
            {
                var start = e.NewStartingIndex;
                var delta = e.NewItems.Count;
                ShiftRealizedKeys(start, delta);
                break;
            }
            case NotifyCollectionChangedAction.Remove when e.OldItems is { Count: > 0 } && e.OldStartingIndex >= 0:
            {
                var start = e.OldStartingIndex;
                var count = e.OldItems.Count;
                for (var i = start; i < start + count; i++)
                {
                    Recycle(i, removingFromItems: true);
                }
                ShiftRealizedKeys(start + count, -count);
                break;
            }
            case NotifyCollectionChangedAction.Replace when e.OldItems is { Count: > 0 } && e.OldStartingIndex >= 0:
            {
                var start = e.OldStartingIndex;
                var count = e.OldItems.Count;
                for (var i = start; i < start + count; i++)
                {
                    Recycle(i, removingFromItems: true);
                }
                break;
            }
            default:
            {
                RecycleAll(removingFromItems: true);
                break;
            }
        }

        InvalidateMeasure();
    }

    private void ShiftRealizedKeys(int fromIndex, int delta)
    {
        if (delta == 0 || _realized.Count == 0)
        {
            return;
        }
        var generator = ItemContainerGenerator;
        _shiftScratch.Clear();
        foreach (var pair in _realized)
        {
            if (pair.Key >= fromIndex)
            {
                _shiftScratch.Add((pair.Key, pair.Key + delta, pair.Value));
            }
        }
        if (_shiftScratch.Count == 0)
        {
            return;
        }
        foreach (var entry in _shiftScratch)
        {
            _realized.Remove(entry.OldIndex);
        }
        foreach (var entry in _shiftScratch)
        {
            _realized[entry.NewIndex] = entry.Container;
            generator?.ItemContainerIndexChanged(entry.Container, entry.OldIndex, entry.NewIndex);
        }
    }

    protected override Control? ScrollIntoView(int index)
    {
        var items = Items;
        if (index < 0 || index >= items.Count)
        {
            return null;
        }
        var container = Realize(index);
        if (container is null)
        {
            return null;
        }
        var columns = Math.Max(1, _columnCount);
        var colSpacing = ColumnSpacing;
        var rowSpacing = RowSpacing;
        var colWidth = _measuredColumnWidth > 0 ? _measuredColumnWidth : ResolveColumnWidth(Bounds.Width, columns, colSpacing);
        var rowHeight = _measuredRowHeight > 0 ? _measuredRowHeight : ResolveRowHeight();
        var row = index / columns;
        var col = index % columns;
        container.Measure(new Size(colWidth, rowHeight));
        container.Arrange(new Rect(
            col * (colWidth + colSpacing),
            row * (rowHeight + rowSpacing),
            colWidth,
            rowHeight));
        container.BringIntoView();
        return container;
    }

    protected override Control? ContainerFromIndex(int index)
        => _realized.TryGetValue(index, out var control) ? control : null;

    protected override int IndexFromContainer(Control container)
    {
        foreach (var pair in _realized)
        {
            if (ReferenceEquals(pair.Value, container))
            {
                return pair.Key;
            }
        }
        return -1;
    }

    protected override IEnumerable<Control>? GetRealizedContainers() => _realized.Values;

    protected override IInputElement? GetControl(NavigationDirection direction, IInputElement? from, bool wrap)
    {
        var count = Items.Count;
        if (count == 0)
        {
            return null;
        }
        var columns = Math.Max(1, _columnCount);
        var fromIndex = from is Control control ? IndexFromContainer(control) : -1;
        int target;

        switch (direction)
        {
            case NavigationDirection.First:
                target = 0;
                break;
            case NavigationDirection.Last:
                target = count - 1;
                break;
            case NavigationDirection.Next:
            case NavigationDirection.Right:
                if (fromIndex < 0)
                {
                    target = 0;
                }
                else if (fromIndex + 1 < count)
                {
                    target = fromIndex + 1;
                }
                else
                {
                    target = wrap ? 0 : -1;
                }
                break;
            case NavigationDirection.Previous:
            case NavigationDirection.Left:
                if (fromIndex < 0)
                {
                    target = count - 1;
                }
                else if (fromIndex - 1 >= 0)
                {
                    target = fromIndex - 1;
                }
                else
                {
                    target = wrap ? count - 1 : -1;
                }
                break;
            case NavigationDirection.Down:
                if (fromIndex < 0)
                {
                    target = 0;
                }
                else if (fromIndex + columns < count)
                {
                    target = fromIndex + columns;
                }
                else
                {
                    target = wrap ? fromIndex % columns : -1;
                }
                break;
            case NavigationDirection.Up:
                if (fromIndex < 0)
                {
                    target = count - 1;
                }
                else if (fromIndex - columns >= 0)
                {
                    target = fromIndex - columns;
                }
                else if (wrap)
                {
                    var col = fromIndex % columns;
                    var lastRowStart = ((count - 1) / columns) * columns;
                    target = Math.Min(count - 1, lastRowStart + col);
                }
                else
                {
                    target = -1;
                }
                break;
            case NavigationDirection.PageDown:
            {
                var pageRows = Math.Max(1, _lastRealizedRow - _firstRealizedRow + 1 - OverscanRows * 2);
                target = fromIndex < 0 ? 0 : Math.Min(count - 1, fromIndex + pageRows * columns);
                break;
            }
            case NavigationDirection.PageUp:
            {
                var pageRows = Math.Max(1, _lastRealizedRow - _firstRealizedRow + 1 - OverscanRows * 2);
                target = fromIndex < 0 ? 0 : Math.Max(0, fromIndex - pageRows * columns);
                break;
            }
            default:
                return null;
        }

        if (target < 0 || target >= count)
        {
            return null;
        }
        return ScrollIntoView(target);
    }
}
