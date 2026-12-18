using Avalonia;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;

namespace TKCode.Arc;

/// <summary>Controls when a <see cref="Table"/> displays inline row details (<see cref="Table.RowDetailsTemplate"/>).</summary>
public enum TableRowDetailsVisibilityMode
{
    /// <summary>Row details are never shown.</summary>
    Collapsed,

    /// <summary>Row details are shown only for rows whose key is expanded (the default).</summary>
    VisibleWhenExpanded,

    /// <summary>Row details are shown for every expandable row (virtualized: only realized rows instantiate the template).</summary>
    Visible
}

/// <summary>Event arguments for <see cref="Table.RowDetailsVisibilityChanged"/>.</summary>
public sealed class TableRowDetailsEventArgs : RoutedEventArgs
{
    /// <summary>Initializes a new <see cref="TableRowDetailsEventArgs"/>.</summary>
    public TableRowDetailsEventArgs(RoutedEvent routedEvent, object item, object key, bool isExpanded) : base(routedEvent)
    {
        Item = item;
        Key = key;
        IsExpanded = isExpanded;
    }

    /// <summary>The row item whose details visibility changed.</summary>
    public object Item { get; }

    /// <summary>The row key (from <see cref="Table.RowKeySelector"/>, or the item itself).</summary>
    public object Key { get; }

    /// <summary>True when the row details are now expanded; false when collapsed.</summary>
    public bool IsExpanded { get; }
}

public partial class Table
{
    internal const double ExpanderColumnWidth = 36;
    private const double DefaultEstimatedDetailsHeight = 80;

    /// <summary>
    /// Template rendered inline beneath an expanded row across the full table width, with the row item as its
    /// <c>DataContext</c> (#273). Null (default) disables row details with zero layout overhead.
    /// </summary>
    public static readonly StyledProperty<IDataTemplate?> RowDetailsTemplateProperty =
        AvaloniaProperty.Register<Table, IDataTemplate?>(nameof(RowDetailsTemplate));

    /// <summary>
    /// Controls whether row details are shown only for expanded rows (<see cref="TableRowDetailsVisibilityMode.VisibleWhenExpanded"/>,
    /// the default), for all expandable rows (<see cref="TableRowDetailsVisibilityMode.Visible"/>), or never
    /// (<see cref="TableRowDetailsVisibilityMode.Collapsed"/>).
    /// </summary>
    public static readonly StyledProperty<TableRowDetailsVisibilityMode> RowDetailsVisibilityModeProperty =
        AvaloniaProperty.Register<Table, TableRowDetailsVisibilityMode>(nameof(RowDetailsVisibilityMode),
            TableRowDetailsVisibilityMode.VisibleWhenExpanded);

    /// <summary>
    /// Shows the built-in chevron toggle column before the first data column whenever <see cref="RowDetailsTemplate"/> is
    /// set (default true). Set to false when toggling from a custom button inside a <see cref="DataTableColumn.CellTemplate"/>.
    /// </summary>
    public static readonly StyledProperty<bool> ShowRowExpanderProperty =
        AvaloniaProperty.Register<Table, bool>(nameof(ShowRowExpander), true);

    /// <summary>
    /// Optional predicate deciding whether a row item can expand its details. Null (default) allows every row to expand
    /// when <see cref="RowDetailsTemplate"/> is set.
    /// </summary>
    public static readonly StyledProperty<Func<object, bool>?> CanExpandRowSelectorProperty =
        AvaloniaProperty.Register<Table, Func<object, bool>?>(nameof(CanExpandRowSelector));

    /// <summary>Raised when a row's details expand or collapse.</summary>
    public static readonly RoutedEvent<TableRowDetailsEventArgs> RowDetailsVisibilityChangedEvent =
        RoutedEvent.Register<Table, TableRowDetailsEventArgs>(nameof(RowDetailsVisibilityChanged), RoutingStrategies.Bubble);

    /// <inheritdoc cref="RowDetailsTemplateProperty"/>
    public IDataTemplate? RowDetailsTemplate
    {
        get => GetValue(RowDetailsTemplateProperty);
        set => SetValue(RowDetailsTemplateProperty, value);
    }

    /// <inheritdoc cref="RowDetailsVisibilityModeProperty"/>
    public TableRowDetailsVisibilityMode RowDetailsVisibilityMode
    {
        get => GetValue(RowDetailsVisibilityModeProperty);
        set => SetValue(RowDetailsVisibilityModeProperty, value);
    }

    /// <inheritdoc cref="ShowRowExpanderProperty"/>
    public bool ShowRowExpander
    {
        get => GetValue(ShowRowExpanderProperty);
        set => SetValue(ShowRowExpanderProperty, value);
    }

    /// <inheritdoc cref="CanExpandRowSelectorProperty"/>
    public Func<object, bool>? CanExpandRowSelector
    {
        get => GetValue(CanExpandRowSelectorProperty);
        set => SetValue(CanExpandRowSelectorProperty, value);
    }

    /// <summary>Raised when a row's details expand or collapse.</summary>
    public event EventHandler<TableRowDetailsEventArgs>? RowDetailsVisibilityChanged
    {
        add => AddHandler(RowDetailsVisibilityChangedEvent, value);
        remove => RemoveHandler(RowDetailsVisibilityChangedEvent, value);
    }

    private readonly HashSet<object> _expandedKeys = new();
    private readonly Dictionary<object, double> _detailsHeights = new();
    private double _detailsHeightSum;
    private int _detailsHeightCount;
    private double _detailsMeasuredWidth = double.NaN;

    /// <summary>The keys currently marked expanded (persisted by <see cref="RowKeySelector"/> across sorting and source updates).</summary>
    public IReadOnlyCollection<object> ExpandedRowKeys => _expandedKeys;

    internal bool HasExpanderColumn => RowDetailsTemplate is not null && ShowRowExpander;

    internal bool HasActiveRowDetails =>
        RowDetailsTemplate is not null &&
        RowDetailsVisibilityMode switch
        {
            TableRowDetailsVisibilityMode.Visible => _items.Count > 0,
            TableRowDetailsVisibilityMode.VisibleWhenExpanded => _expandedKeys.Count > 0,
            _ => false
        };

    /// <summary>Returns whether <paramref name="item"/> currently shows row details.</summary>
    public bool IsRowExpanded(object item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (RowDetailsTemplate is null || RowDetailsVisibilityMode == TableRowDetailsVisibilityMode.Collapsed)
        {
            return false;
        }
        if (!CanItemExpand(item))
        {
            return false;
        }
        if (RowDetailsVisibilityMode == TableRowDetailsVisibilityMode.Visible)
        {
            return true;
        }
        var key = KeyOf(item);
        return _expandedKeys.Contains(key);
    }

    /// <summary>Expands inline details for <paramref name="item"/> (keyed by <see cref="RowKeySelector"/>). Returns true if it was collapsed.</summary>
    public bool ExpandRow(object item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (RowDetailsTemplate is null || !CanItemExpand(item))
        {
            return false;
        }
        var key = KeyOf(item);
        if (!_expandedKeys.Add(key))
        {
            return false;
        }
        OnRowExpansionChanged(item, key, isExpanded: true);
        return true;
    }

    /// <summary>Collapses inline details for <paramref name="item"/> (keyed by <see cref="RowKeySelector"/>). Returns true if it was expanded.</summary>
    public bool CollapseRow(object item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var key = KeyOf(item);
        if (!_expandedKeys.Remove(key))
        {
            return false;
        }
        OnRowExpansionChanged(item, key, isExpanded: false);
        return true;
    }

    /// <summary>Toggles inline details for <paramref name="item"/> and returns its new expanded state.</summary>
    public bool ToggleRowDetails(object item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (RowDetailsTemplate is null || !CanItemExpand(item))
        {
            return false;
        }
        var key = KeyOf(item);
        if (_expandedKeys.Contains(key))
        {
            _expandedKeys.Remove(key);
            OnRowExpansionChanged(item, key, isExpanded: false);
            return false;
        }
        _expandedKeys.Add(key);
        OnRowExpansionChanged(item, key, isExpanded: true);
        return true;
    }

    /// <summary>Expands all expandable rows currently in <see cref="ItemsSource"/>.</summary>
    public void ExpandAllRows()
    {
        if (RowDetailsTemplate is null || _items.Count == 0)
        {
            return;
        }
        var added = new List<(object Item, object Key)>();
        for (var i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            if (!CanItemExpand(item))
            {
                continue;
            }
            var key = _keys[i];
            if (_expandedKeys.Add(key))
            {
                added.Add((item, key));
            }
        }
        if (added.Count == 0)
        {
            return;
        }
        RefreshRowDetailsLayout();
        foreach (var (item, key) in added)
        {
            RaiseEvent(new TableRowDetailsEventArgs(RowDetailsVisibilityChangedEvent, item, key, isExpanded: true));
        }
    }

    /// <summary>Collapses all currently expanded rows.</summary>
    public void CollapseAllRows()
    {
        if (_expandedKeys.Count == 0)
        {
            return;
        }
        var removed = new List<(object Item, object Key)>(_expandedKeys.Count);
        foreach (var key in _expandedKeys)
        {
            var item = _indexByKey.TryGetValue(key, out var source) && source >= 0 && source < _items.Count
                ? _items[source]
                : key;
            removed.Add((item, key));
        }
        _expandedKeys.Clear();
        RefreshRowDetailsLayout();
        foreach (var (item, key) in removed)
        {
            RaiseEvent(new TableRowDetailsEventArgs(RowDetailsVisibilityChangedEvent, item, key, isExpanded: false));
        }
    }

    internal bool CanSourceExpand(int sourceIndex)
    {
        if (RowDetailsTemplate is null || sourceIndex < 0 || sourceIndex >= _items.Count)
        {
            return false;
        }
        return CanItemExpand(_items[sourceIndex]);
    }

    internal bool IsSourceExpanded(int sourceIndex)
    {
        if (RowDetailsTemplate is null || RowDetailsVisibilityMode == TableRowDetailsVisibilityMode.Collapsed ||
            sourceIndex < 0 || sourceIndex >= _items.Count)
        {
            return false;
        }
        if (!CanItemExpand(_items[sourceIndex]))
        {
            return false;
        }
        return RowDetailsVisibilityMode == TableRowDetailsVisibilityMode.Visible ||
               _expandedKeys.Contains(_keys[sourceIndex]);
    }

    internal bool ToggleRowDetailsByKey(object key, object item)
    {
        if (RowDetailsTemplate is null || !CanItemExpand(item) || RowDetailsVisibilityMode == TableRowDetailsVisibilityMode.Collapsed)
        {
            return false;
        }
        if (RowDetailsVisibilityMode == TableRowDetailsVisibilityMode.Visible)
        {
            // Explicit mode shows all details; keep state consistent.
            return true;
        }
        var expanded = _expandedKeys.Add(key);
        if (!expanded)
        {
            _expandedKeys.Remove(key);
        }
        OnRowExpansionChanged(item, key, expanded);
        return expanded;
    }

    internal double EstimatedDetailsHeight(object key)
    {
        if (_detailsHeights.TryGetValue(key, out var measured))
        {
            return measured;
        }
        return _detailsHeightCount > 0 ? _detailsHeightSum / _detailsHeightCount : DefaultEstimatedDetailsHeight;
    }

    internal void SyncDetailsWidth(double width)
    {
        if (double.IsFinite(width) && width > 0 &&
            (!double.IsFinite(_detailsMeasuredWidth) || Math.Abs(width - _detailsMeasuredWidth) > 0.5))
        {
            _detailsMeasuredWidth = width;
            _detailsHeights.Clear();
            _detailsHeightSum = 0;
            _detailsHeightCount = 0;
        }
    }

    internal void RecordDetailsHeight(object key, double height)
    {
        var clamped = double.IsFinite(height) && height >= 0 ? height : 0;
        if (_detailsHeights.TryGetValue(key, out var previous))
        {
            _detailsHeightSum += clamped - previous;
            _detailsHeights[key] = clamped;
        }
        else
        {
            _detailsHeights[key] = clamped;
            _detailsHeightSum += clamped;
            _detailsHeightCount++;
        }
    }

    private bool CanItemExpand(object item) => CanExpandRowSelector?.Invoke(item) ?? true;

    private object KeyOf(object item) => RowKeySelector?.Invoke(item) ?? item;

    private void OnRowExpansionChanged(object item, object key, bool isExpanded)
    {
        RefreshRowDetailsLayout();
        RaiseEvent(new TableRowDetailsEventArgs(RowDetailsVisibilityChangedEvent, item, key, isExpanded));
    }

    private void RefreshRowDetailsLayout()
    {
        _topsDirty = true;
        _heightKey = default;
        if (_presenter is not null)
        {
            foreach (var row in _presenter.RealizedRows)
            {
                if (!row.IsStale && row.SourceIndex >= 0 && row.SourceIndex < _items.Count)
                {
                    row.SyncExpansion(IsSourceExpanded(row.SourceIndex), CanSourceExpand(row.SourceIndex));
                }
            }
            _presenter.InvalidateMeasure();
            _presenter.InvalidateVisual();
        }
    }

    private void OnRowDetailsTemplateChanged()
    {
        _detailsHeights.Clear();
        _detailsHeightSum = 0;
        _detailsHeightCount = 0;
        _topsDirty = true;
        _heightKey = default;
        _naturalLocked = false;
        foreach (var state in _states)
        {
            state.Natural = -1;
        }
        _presenter?.Header.Rebuild();
        _presenter?.ResetDetails();
        _presenter?.InvalidateMeasure();
        _presenter?.InvalidateVisual();
    }

    private void OnRowExpanderLayoutChanged()
    {
        _naturalLocked = false;
        foreach (var state in _states)
        {
            state.Natural = -1;
        }
        _presenter?.Header.Rebuild();
        _presenter?.InvalidateRows();
        _presenter?.InvalidateMeasure();
    }
}
