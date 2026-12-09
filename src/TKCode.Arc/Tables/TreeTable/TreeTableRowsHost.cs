using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace TKCode.Arc;

/// <summary>
/// The vertical host of a <see cref="TreeTable"/>'s rows. Virtualizes rows against the effective viewport (with
/// overscan buffer and row pooling) so large trees realize only the visible band, while preserving enter / exit
/// presence springs and sort FLIP slides for visible rows.
/// </summary>
internal sealed class TreeTableRowsHost : Panel
{
    // Same caps as TablesTreeRowMotion: rows of one opened or closed run animate up to AnimatedRunCap, and at most
    // AnimatedUpdateCap rows per reconcile; the rest land at once.
    private const int AnimatedRunCap = 48;
    private const int AnimatedUpdateCap = 96;
    private const int Overscan = 4;
    private const double FallbackViewportHeight = 900.0;
    private const int MaxPoolSize = 64;

    private readonly TreeTable _owner;
    private readonly Dictionary<object, TreeTableRow> _rows = new();
    private readonly List<TreeTableRow> _orderedRows = new();
    private readonly List<TreeTableRow> _pool = new();
    private readonly List<TreeTableRow> _syncScratch = new();
    private readonly Action<TreeTableRow> _removeRow;
    private IReadOnlyList<TreeTableLine> _lines = Array.Empty<TreeTableLine>();
    private List<TreeTableRow>? _removedInReconcile;
    private Dictionary<object, double>? _tops;
    private Rect _viewport;
    private bool _hasViewport;
    private int _realizedFirst;
    private int _realizedLast = -1;
    private object? _pinnedKey;
    private TreeTableRow? _pinnedRow;
    private bool _reconciling;

    public TreeTableRowsHost(TreeTable owner)
    {
        _owner = owner;
        _removeRow = Remove;
        EffectiveViewportChanged += OnEffectiveViewportChanged;
    }

    internal int RowCount => _rows.Count;

    internal object? PinnedKey
    {
        get => _pinnedKey;
        set => _pinnedKey = value;
    }

    internal TreeTableRow? RowFor(object key) => _rows.GetValueOrDefault(key);

    internal IEnumerable<TreeTableRow> Rows => Children.OfType<TreeTableRow>();

    private (int First, int Last) ComputeWindow(int count)
    {
        if (count == 0)
        {
            return (0, -1);
        }
        var rowHeight = Math.Max(1.0, _owner.RowHeight);
        var top = _hasViewport ? _viewport.Top : 0.0;
        var bottom = _hasViewport ? _viewport.Bottom : FallbackViewportHeight;
        if (!double.IsFinite(bottom))
        {
            return (0, count - 1);
        }
        var first = Math.Max(0, (int)Math.Floor(top / rowHeight) - Overscan);
        var last = Math.Min(count - 1, (int)Math.Ceiling(bottom / rowHeight) + Overscan);
        return (first, last);
    }

    private void OnEffectiveViewportChanged(object? sender, EffectiveViewportChangedEventArgs e)
    {
        var viewport = e.EffectiveViewport;
        if (viewport.Width <= 0 || viewport.Height <= 0 || !double.IsFinite(viewport.Y) || !double.IsFinite(viewport.Height))
        {
            return;
        }
        _viewport = viewport;
        _hasViewport = true;
        if (_lines.Count == 0)
        {
            return;
        }
        var rowHeight = Math.Max(1.0, _owner.RowHeight);
        var visFirst = Math.Max(0, (int)Math.Floor(_viewport.Top / rowHeight));
        var visLast = Math.Min(_lines.Count - 1, (int)Math.Ceiling(_viewport.Bottom / rowHeight));
        var (targetFirst, targetLast) = ComputeWindow(_lines.Count);
        if (visFirst < _realizedFirst || visLast > _realizedLast || _realizedLast >= _lines.Count
            || targetFirst > _realizedFirst + Overscan || targetLast < _realizedLast - Overscan)
        {
            RealizeScrollWindow(targetFirst, targetLast);
        }
    }

    /// <summary>Realizes the row for <paramref name="key"/> immediately (keyboard focus moving off-screen).</summary>
    internal TreeTableRow? EnsureRow(object key)
    {
        _pinnedKey = key;
        if (_rows.TryGetValue(key, out var existing) && !existing.IsExiting)
        {
            return existing;
        }
        var line = _owner.LineFor(key);
        if (line is null)
        {
            return null;
        }
        if (_pinnedRow is not null && !Equals(_pinnedRow.Key, key))
        {
            ReleasePinnedRow();
        }
        var row = AcquireRow(line, rebuildCells: false);
        ApplyStripe(row, line);
        _owner.SyncRow(row, animate: false);
        row.Enter(animate: false, takeOver: false, line.Position);
        if (line.Index >= _realizedFirst && line.Index <= _realizedLast)
        {
            var insertAt = Math.Clamp(line.Index - _realizedFirst, 0, _orderedRows.Count);
            _orderedRows.Insert(insertAt, row);
            Children.Insert(Math.Min(insertAt, Children.Count), row);
        }
        else
        {
            _pinnedRow = row;
            Children.Add(row);
        }
        InvalidateMeasure();
        return row;
    }

    private void ReleasePinnedRow()
    {
        if (_pinnedRow is not { } stale)
        {
            return;
        }
        _pinnedRow = null;
        if (_rows.TryGetValue(stale.Key, out var current) && ReferenceEquals(current, stale))
        {
            _rows.Remove(stale.Key);
        }
        Children.Remove(stale);
        Recycle(stale);
    }

    private TreeTableRow AcquireRow(TreeTableLine line, bool rebuildCells)
    {
        TreeTableRow row;
        if (line.Kind == TreeTableLineKind.Row && _pool.Count > 0)
        {
            row = _pool[^1];
            _pool.RemoveAt(_pool.Count - 1);
            row.Reassign(line.Key);
            _rows[line.Key] = row;
            row.Bind(line, rebuildCells || row.LineKind != line.Kind);
        }
        else
        {
            row = new TreeTableRow(_owner, line.Key);
            _rows[line.Key] = row;
            row.Bind(line, rebuild: true);
        }
        return row;
    }

    private void ApplyStripe(TreeTableRow row, TreeTableLine line)
    {
        row.SetStriped(_owner.IsStriped && line.Kind == TreeTableLineKind.Row && (line.RowIndex & 1) == 1);
    }

    public void Reconcile(IReadOnlyList<TreeTableLine> lines, ISet<object> handoff, bool animate, bool flip, bool rebuildCells)
    {
        _lines = lines;
        var previousOrdered = new List<TreeTableRow>(_orderedRows.Count);
        for (var i = 0; i < _orderedRows.Count; i++)
        {
            previousOrdered.Add(_orderedRows[i]);
        }
        var previousAll = new List<TreeTableRow>(Children.Count);
        for (var i = 0; i < Children.Count; i++)
        {
            if (Children[i] is TreeTableRow childRow)
            {
                previousAll.Add(childRow);
            }
        }
        if (flip)
        {
            _tops = new Dictionary<object, double>(previousAll.Count);
            for (var i = 0; i < previousAll.Count; i++)
            {
                var row = previousAll[i];
                if (!row.IsExiting)
                {
                    _tops[row.Key] = row.Bounds.Y;
                }
            }
        }

        var (first, last) = ComputeWindow(lines.Count);
        _realizedFirst = first;
        _realizedLast = last;

        var windowCount = last >= first ? last - first + 1 : 0;
        var wanted = new HashSet<object>(windowCount + 1);
        for (var i = first; i <= last; i++)
        {
            wanted.Add(lines[i].Key);
        }

        TreeTableLine? pinnedLine = null;
        if (_pinnedKey is not null && !wanted.Contains(_pinnedKey))
        {
            pinnedLine = _owner.LineFor(_pinnedKey);
            if (pinnedLine is not null)
            {
                wanted.Add(pinnedLine.Key);
            }
        }

        // Rows without a line leave; rows that merely shifted out of the viewport recycle immediately without animating.
        var budget = AnimatedUpdateCap;
        var run = 0;
        _reconciling = true;
        try
        {
            for (var i = 0; i < previousAll.Count; i++)
            {
                var row = previousAll[i];
                if (wanted.Contains(row.Key))
                {
                    run = 0;
                    continue;
                }
                if (row.IsExiting)
                {
                    continue;
                }
                var stillInTable = _owner.ContainsLineKey(row.Key);
                var instant = stillInTable || (row.Line.Kind != TreeTableLineKind.Row && row.Line.ParentKey is { } parent && handoff.Contains(parent));
                var animated = animate && !instant && run < AnimatedRunCap && budget > 0;
                if (animated)
                {
                    run++;
                    budget--;
                }
                row.Exit(!animated, _removeRow);
            }
        }
        finally
        {
            _reconciling = false;
        }

        var present = new List<TreeTableRow>(windowCount);
        var entering = new List<(TreeTableRow Row, bool TakeOver, int Position, int Index)>();
        for (var index = first; index <= last; index++)
        {
            var line = lines[index];
            if (_rows.TryGetValue(line.Key, out var row))
            {
                var wasExiting = row.IsExiting;
                var kindChanged = row.Line.Kind != line.Kind;
                row.Bind(line, rebuildCells || kindChanged);
                if (wasExiting)
                {
                    row.Revive(animate);
                }
            }
            else
            {
                row = AcquireRow(line, rebuildCells);
                var takeOver = line.Kind == TreeTableLineKind.Row && line.Position == 1 && line.ParentKey is { } parent && handoff.Contains(parent);
                entering.Add((row, takeOver, line.Position, index));
            }
            ApplyStripe(row, line);
            present.Add(row);
        }

        _pinnedRow = null;
        if (pinnedLine is not null)
        {
            if (_rows.TryGetValue(pinnedLine.Key, out var pinned))
            {
                var wasExiting = pinned.IsExiting;
                var kindChanged = pinned.Line.Kind != pinnedLine.Kind;
                pinned.Bind(pinnedLine, rebuildCells || kindChanged);
                if (wasExiting)
                {
                    pinned.Revive(animate: false);
                }
                _pinnedRow = pinned;
            }
            else
            {
                _pinnedRow = AcquireRow(pinnedLine, rebuildCells);
                _pinnedRow.Enter(animate: false, takeOver: false, pinnedLine.Position);
            }
            ApplyStripe(_pinnedRow, pinnedLine);
        }

        // Exiting rows keep their place: each sits after the nearest earlier row of the old order (O(window)).
        var order = BuildOrder(previousOrdered, present);
        _orderedRows.Clear();
        _orderedRows.AddRange(order);

        SyncChildrenFromOrdered();

        if (_removedInReconcile is { Count: > 0 } removed)
        {
            for (var i = 0; i < removed.Count; i++)
            {
                Recycle(removed[i]);
            }
            removed.Clear();
        }

        // Rows start their enter once they are in the tree, where the motion level is known. Consecutive new lines form
        // a run; rows past the caps appear at once.
        run = 0;
        var lastIndex = -2;
        for (var i = 0; i < entering.Count; i++)
        {
            var (row, takeOver, position, index) = entering[i];
            if (index != lastIndex + 1)
            {
                run = 0;
            }
            lastIndex = index;
            var animated = animate && run < AnimatedRunCap && budget > 0;
            if (animated)
            {
                run++;
                budget--;
            }
            row.Enter(animated, takeOver, position);
        }

        if (_tops is not null)
        {
            LayoutUpdated += OnLayoutAfterSort;
        }
        InvalidateMeasure();
    }

    private void RealizeScrollWindow(int first, int last)
    {
        _realizedFirst = first;
        _realizedLast = last;

        var windowCount = last >= first ? last - first + 1 : 0;
        var wanted = new HashSet<object>(windowCount + 1);
        for (var i = first; i <= last; i++)
        {
            wanted.Add(_lines[i].Key);
        }

        TreeTableLine? pinnedLine = null;
        if (_pinnedKey is not null && !wanted.Contains(_pinnedKey))
        {
            pinnedLine = _owner.LineFor(_pinnedKey);
            if (pinnedLine is not null)
            {
                wanted.Add(pinnedLine.Key);
            }
        }

        // Immediately recycle rows that scrolled out of the window (keep actively exiting rows until their spring ends).
        List<TreeTableRow>? toRecycle = null;
        foreach (var pair in _rows)
        {
            var row = pair.Value;
            if (!row.IsExiting && !wanted.Contains(pair.Key))
            {
                toRecycle ??= new List<TreeTableRow>();
                toRecycle.Add(row);
            }
        }
        if (toRecycle is not null)
        {
            for (var i = 0; i < toRecycle.Count; i++)
            {
                _rows.Remove(toRecycle[i].Key);
            }
        }

        var present = new List<TreeTableRow>(windowCount);
        for (var i = first; i <= last; i++)
        {
            var line = _lines[i];
            if (_rows.TryGetValue(line.Key, out var row))
            {
                if (row.IsExiting)
                {
                    row.Bind(line, rebuild: row.Line.Kind != line.Kind);
                    row.Revive(animate: false);
                    ApplyStripe(row, line);
                    _owner.SyncRow(row, animate: false);
                }
            }
            else
            {
                row = AcquireRow(line, rebuildCells: false);
                ApplyStripe(row, line);
                _owner.SyncRow(row, animate: false);
                row.Enter(animate: false, takeOver: false, line.Position);
            }
            present.Add(row);
        }

        _pinnedRow = null;
        if (pinnedLine is not null)
        {
            if (_rows.TryGetValue(pinnedLine.Key, out var pinned))
            {
                _pinnedRow = pinned;
            }
            else
            {
                _pinnedRow = AcquireRow(pinnedLine, rebuildCells: false);
                ApplyStripe(_pinnedRow, pinnedLine);
                _owner.SyncRow(_pinnedRow, animate: false);
                _pinnedRow.Enter(animate: false, takeOver: false, pinnedLine.Position);
            }
        }

        // Preserve any still-exiting rows that remain inside the window.
        var order = BuildOrder(_orderedRows, present);
        _orderedRows.Clear();
        _orderedRows.AddRange(order);

        SyncChildrenFromOrdered();

        if (toRecycle is not null)
        {
            for (var i = 0; i < toRecycle.Count; i++)
            {
                Recycle(toRecycle[i]);
            }
        }
        InvalidateMeasure();
    }

    private void SyncChildrenFromOrdered()
    {
        if (_pinnedRow is null)
        {
            SyncChildren(_orderedRows);
            return;
        }
        _syncScratch.Clear();
        _syncScratch.AddRange(_orderedRows);
        _syncScratch.Add(_pinnedRow);
        SyncChildren(_syncScratch);
        _syncScratch.Clear();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var rowHeight = _owner.RowHeight;
        var measureSize = new Size(availableSize.Width, rowHeight);
        var realizedHeight = 0.0;
        var maxWidth = double.IsFinite(availableSize.Width) ? availableSize.Width : 0.0;
        for (var i = 0; i < _orderedRows.Count; i++)
        {
            var row = _orderedRows[i];
            row.Measure(measureSize);
            realizedHeight += row.DesiredSize.Height;
            if (!double.IsFinite(availableSize.Width))
            {
                maxWidth = Math.Max(maxWidth, row.DesiredSize.Width);
            }
        }
        if (_pinnedRow is not null)
        {
            _pinnedRow.Measure(measureSize);
        }
        var hasWindow = _lines.Count > 0 && _realizedLast >= _realizedFirst;
        var beforeCount = hasWindow ? _realizedFirst : 0;
        var afterCount = hasWindow ? Math.Max(0, _lines.Count - 1 - _realizedLast) : 0;
        var totalHeight = beforeCount * rowHeight + realizedHeight + afterCount * rowHeight;
        return new Size(maxWidth, totalHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var rowHeight = _owner.RowHeight;
        var width = finalSize.Width;
        var hasWindow = _lines.Count > 0 && _realizedLast >= _realizedFirst;
        var y = (hasWindow ? _realizedFirst : 0) * rowHeight;
        for (var i = 0; i < _orderedRows.Count; i++)
        {
            var row = _orderedRows[i];
            var h = row.DesiredSize.Height;
            row.Arrange(new Rect(0, y, width, h));
            y += h;
        }
        if (_pinnedRow is not null)
        {
            _pinnedRow.Arrange(new Rect(0, _pinnedRow.Line.Index * rowHeight, width, _pinnedRow.DesiredSize.Height));
        }
        return finalSize;
    }

    private List<TreeTableRow> BuildOrder(List<TreeTableRow> previous, List<TreeTableRow> present)
    {
        if (previous.Count == 0)
        {
            return present;
        }
        var presentSet = new HashSet<TreeTableRow>(present.Count);
        for (var i = 0; i < present.Count; i++)
        {
            presentSet.Add(present[i]);
        }
        List<TreeTableRow>? leading = null;
        Dictionary<TreeTableRow, List<TreeTableRow>>? after = null;
        TreeTableRow? anchor = null;
        var exitingCount = 0;
        for (var i = 0; i < previous.Count; i++)
        {
            var row = previous[i];
            if (presentSet.Contains(row))
            {
                anchor = row;
                continue;
            }
            if (!_rows.ContainsKey(row.Key) || !row.IsExiting)
            {
                continue;
            }
            exitingCount++;
            if (anchor is null)
            {
                leading ??= new List<TreeTableRow>();
                leading.Add(row);
            }
            else
            {
                after ??= new Dictionary<TreeTableRow, List<TreeTableRow>>();
                if (!after.TryGetValue(anchor, out var bucket))
                {
                    bucket = new List<TreeTableRow>();
                    after[anchor] = bucket;
                }
                bucket.Add(row);
            }
        }
        if (exitingCount == 0)
        {
            return present;
        }
        var order = new List<TreeTableRow>(present.Count + exitingCount);
        if (leading is not null)
        {
            order.AddRange(leading);
        }
        for (var i = 0; i < present.Count; i++)
        {
            var row = present[i];
            order.Add(row);
            if (after is not null && after.TryGetValue(row, out var trailing))
            {
                order.AddRange(trailing);
            }
        }
        return order;
    }

    private void SyncChildren(List<TreeTableRow> order)
    {
        if (Children.Count == order.Count)
        {
            var identical = true;
            for (var i = 0; i < order.Count; i++)
            {
                if (!ReferenceEquals(Children[i], order[i]))
                {
                    identical = false;
                    break;
                }
            }
            if (identical)
            {
                return;
            }
        }

        if (order.Count == 0)
        {
            Children.Clear();
            return;
        }

        // Remove dead rows in contiguous runs (collapse of a subtree becomes a single RemoveRange).
        if (Children.Count > 0)
        {
            var orderSet = new HashSet<Control>(order.Count);
            for (var i = 0; i < order.Count; i++)
            {
                orderSet.Add(order[i]);
            }
            var idx = Children.Count - 1;
            while (idx >= 0)
            {
                if (orderSet.Contains(Children[idx]))
                {
                    idx--;
                    continue;
                }
                var end = idx;
                while (idx > 0 && !orderSet.Contains(Children[idx - 1]))
                {
                    idx--;
                }
                var count = end - idx + 1;
                if (count == 1)
                {
                    Children.RemoveAt(idx);
                }
                else
                {
                    Children.RemoveRange(idx, count);
                }
                idx--;
            }
        }

        if (Children.Count == 0)
        {
            Children.AddRange(order);
            return;
        }

        var inChildren = new HashSet<Control>(Children.Count);
        for (var i = 0; i < Children.Count; i++)
        {
            inChildren.Add(Children[i]);
        }

        var pos = 0;
        while (pos < order.Count)
        {
            if (pos < Children.Count && ReferenceEquals(Children[pos], order[pos]))
            {
                pos++;
                continue;
            }
            if (!inChildren.Contains(order[pos]))
            {
                var start = pos;
                pos++;
                while (pos < order.Count && !inChildren.Contains(order[pos]))
                {
                    pos++;
                }
                var count = pos - start;
                if (count == 1)
                {
                    Children.Insert(start, order[start]);
                }
                else
                {
                    var batch = new List<Control>(count);
                    for (var k = start; k < pos; k++)
                    {
                        batch.Add(order[k]);
                    }
                    if (start == Children.Count)
                    {
                        Children.AddRange(batch);
                    }
                    else
                    {
                        Children.InsertRange(start, batch);
                    }
                }
                continue;
            }
            var target = order[pos];
            var found = -1;
            for (var k = pos + 1; k < Children.Count; k++)
            {
                if (ReferenceEquals(Children[k], target))
                {
                    found = k;
                    break;
                }
            }
            if (found >= 0)
            {
                Children.Move(found, pos);
            }
            pos++;
        }
    }

    /// <summary>Marks every second realized row (loading and retry lines are skipped and not counted).</summary>
    internal void Restripe(IReadOnlyList<TreeTableLine> lines)
    {
        foreach (var row in _rows.Values)
        {
            if (!row.IsExiting)
            {
                ApplyStripe(row, row.Line);
            }
        }
    }

    private void OnLayoutAfterSort(object? sender, EventArgs e)
    {
        LayoutUpdated -= OnLayoutAfterSort;
        var tops = _tops;
        _tops = null;
        if (tops is null)
        {
            return;
        }
        for (var i = 0; i < Children.Count; i++)
        {
            if (Children[i] is TreeTableRow row && !row.IsExiting && tops.TryGetValue(row.Key, out var old))
            {
                row.Slide(old - row.Bounds.Y);
            }
        }
    }

    private void Remove(TreeTableRow row)
    {
        if (_rows.TryGetValue(row.Key, out var current) && ReferenceEquals(current, row) && row.IsExiting)
        {
            _rows.Remove(row.Key);
            if (_reconciling)
            {
                _removedInReconcile ??= new List<TreeTableRow>();
                _removedInReconcile.Add(row);
            }
            else
            {
                _orderedRows.Remove(row);
                if (ReferenceEquals(_pinnedRow, row))
                {
                    _pinnedRow = null;
                }
                Children.Remove(row);
                Recycle(row);
                InvalidateMeasure();
            }
        }
    }

    private void Recycle(TreeTableRow row)
    {
        if (row.LineKind == TreeTableLineKind.Row && _pool.Count < MaxPoolSize)
        {
            row.PrepareForPool();
            _pool.Add(row);
        }
    }

    internal void RefreshPalette()
    {
        for (var i = 0; i < Children.Count; i++)
        {
            if (Children[i] is TreeTableRow row)
            {
                row.RefreshPalette();
            }
        }
    }
}
