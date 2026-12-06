using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using TKCode.Arc.Gestures;

namespace TKCode.Arc;

public partial class Beeswarm
{
    private enum BrushHitPart
    {
        None,
        StartHandle,
        EndHandle,
        Body
    }

    private enum BrushDragMode
    {
        None,
        Create,
        Move,
        ResizeStart,
        ResizeEnd
    }

    private static readonly Cursor s_resizeCursor = new(StandardCursorType.SizeWestEast);
    private static readonly Cursor s_moveCursor = new(StandardCursorType.SizeAll);
    private static readonly Cursor s_crossCursor = new(StandardCursorType.Cross);

    private int _hoverIndex = -1;
    private int _keyIndex = -1;
    private int _emittedActiveIndex = -1;
    private string? _isolatedCategory;
    private bool _focusVisible;
    private BrushHitPart _hoverPart;
    private BrushDragMode _dragMode;
    private BrushDragMode _pendingDragMode;
    private Point _pressLocal;
    private PointerType _pressPointerType;
    private double _dragAnchorX;
    private double _dragStartX0;
    private double _dragStartX1;
    private int _brushKeyAnchorIndex = -1;
    private double _brushKeyAnchorValue = double.NaN;
    private string? _tipSignature;
    private ChartsBAutomationPeer? _peer;

    private int EffectiveActiveIndex => _dragMode != BrushDragMode.None ? -1 : (_hoverIndex >= 0 ? _hoverIndex : _keyIndex);

    /// <summary>Index of the currently active (hovered or keyboard-focused) dot in value order, or -1.</summary>
    internal int ActiveIndex => EffectiveActiveIndex;

    /// <summary>Index of the dot currently holding keyboard focus in value order, or -1.</summary>
    internal int KeyIndex => _keyIndex;

    /// <summary>Category key currently isolated by hovering or focusing a legend toggle, or null.</summary>
    internal string? IsolatedCategory => _isolatedCategory;

    /// <summary>Spoken reading of the active dot, or null at rest.</summary>
    internal string? Reading
    {
        get
        {
            var idx = EffectiveActiveIndex;
            if (idx < 0 || _placement is not { } p || idx >= p.Dots.Length)
            {
                return null;
            }
            return DescribeDot(p, idx);
        }
    }

    private string? ActiveDotStableKey
    {
        get
        {
            var idx = _keyIndex >= 0 ? _keyIndex : _hoverIndex;
            if (idx >= 0 && _placement is { } p && idx < p.Dots.Length)
            {
                return p.Dots[idx].StableKey;
            }
            return null;
        }
    }

    private void RestoreActiveSelection(string? stableKey)
    {
        _hoverIndex = -1;
        _keyIndex = -1;
        _brushKeyAnchorIndex = -1;
        _brushKeyAnchorValue = double.NaN;
        if (stableKey is not null && _placement is { } p)
        {
            for (var i = 0; i < p.Dots.Length; i++)
            {
                if (string.Equals(p.Dots[i].StableKey, stableKey, StringComparison.Ordinal))
                {
                    if (IsFocused)
                    {
                        _keyIndex = i;
                    }
                    break;
                }
            }
        }
        NotifyActiveChanged();
    }

    internal void IsolateCategory(string categoryKey, bool isolate)
    {
        var next = isolate ? categoryKey : (string.Equals(_isolatedCategory, categoryKey, StringComparison.Ordinal) ? null : _isolatedCategory);
        if (string.Equals(_isolatedCategory, next, StringComparison.Ordinal))
        {
            return;
        }
        _isolatedCategory = next;
        Repaint();
    }

    internal bool IsCategoryIsolated(string categoryKey)
        => _isolatedCategory is not null && string.Equals(_isolatedCategory, categoryKey, StringComparison.Ordinal);

    private void SetHoverIndex(int index)
    {
        if (_hoverIndex == index)
        {
            return;
        }
        _hoverIndex = index;
        NotifyActiveChanged();
        SyncTooltip();
        UpdateAccessibility();
        Repaint();
    }

    private void SetKeyIndex(int index)
    {
        if (_keyIndex == index)
        {
            return;
        }
        _keyIndex = index;
        NotifyActiveChanged();
        SyncTooltip();
        UpdateAccessibility();
        Repaint();
    }

    private void NotifyActiveChanged()
    {
        var next = EffectiveActiveIndex;
        if (next == _emittedActiveIndex)
        {
            return;
        }
        _emittedActiveIndex = next;
        if (next >= 0 && _placement is { } p && next < p.Dots.Length)
        {
            ActiveItemChanged?.Invoke(this, CreateItemEventArgs(p, next));
        }
        else
        {
            ActiveItemChanged?.Invoke(this, new BeeswarmItemEventArgs(null, double.NaN, null, null));
        }
    }

    private void RaiseItemInvoked(BeeswarmPlacement placement, int index)
    {
        if (index >= 0 && index < placement.Dots.Length)
        {
            ItemInvoked?.Invoke(this, CreateItemEventArgs(placement, index));
        }
    }

    private static BeeswarmItemEventArgs CreateItemEventArgs(BeeswarmPlacement placement, int index)
    {
        var dot = placement.Dots[index];
        var catLabel = dot.CategoryIndex >= 0 && dot.CategoryIndex < placement.Categories.Length
            ? placement.Categories[dot.CategoryIndex].Label
            : dot.Item.Category;
        var rowLabel = placement.IsGrouped && dot.RowIndex >= 0 && dot.RowIndex < placement.Rows.Length
            ? placement.Rows[dot.RowIndex].Label
            : null;
        return new BeeswarmItemEventArgs(dot.Item, dot.Value, catLabel, rowLabel);
    }

    // ---- hit testing ------------------------------------------------------------------------------------------

    /// <summary>Returns the placement index of the nearest visible dot within <see cref="HitRadius"/> of <paramref name="point"/>, or -1.</summary>
    internal int PickDot(Point point)
    {
        if (_placement is not { IsEmpty: false } placement)
        {
            return -1;
        }
        var maxDist = Math.Max(4, HitRadius);
        var best = -1;
        var bestDistSq = maxDist * maxDist;

        for (var i = 0; i < _dots.Count; i++)
        {
            var dot = _dots[i];
            if (dot.PlacementIndex < 0 || dot.PlacementIndex >= placement.Dots.Length || dot.R <= 0.1 || dot.Alpha <= 0.05)
            {
                continue;
            }
            var dx = point.X - dot.X;
            var dy = point.Y - dot.Y;
            var distSq = dx * dx + dy * dy;
            var limit = Math.Max(maxDist, dot.R + 4);
            var limitSq = limit * limit;
            if (distSq <= limitSq && distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = dot.PlacementIndex;
            }
        }
        return best;
    }

    private static bool IsInPlotArea(BeeswarmPlacement placement, Point point)
        => point.Y >= placement.PlotTop - 6 &&
           point.Y <= placement.PlotBottom + 6 &&
           point.X >= placement.PlotLeft - 14 &&
           point.X <= placement.PlotRight + 14;

    private BrushHitPart HitTestBrush(Point point)
    {
        if (_activeBrush is not { } range || _placement is not { IsEmpty: false } p)
        {
            return BrushHitPart.None;
        }
        if (point.Y < p.PlotTop - 4 || point.Y > p.PlotBottom + 4)
        {
            return BrushHitPart.None;
        }
        var band = ComputeBrushRect(p, range);
        var tol = Math.Max(10, BrushHandleWidth + 4);
        var distStart = Math.Abs(point.X - band.Left);
        var distEnd = Math.Abs(point.X - band.Right);
        if (distStart <= tol && distStart <= distEnd)
        {
            return BrushHitPart.StartHandle;
        }
        if (distEnd <= tol)
        {
            return BrushHitPart.EndHandle;
        }
        if (point.X > band.Left && point.X < band.Right)
        {
            return BrushHitPart.Body;
        }
        return BrushHitPart.None;
    }

    // ---- pointer & drag brush ---------------------------------------------------------------------------------

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_drag.IsDragging || e.Pointer.Type != PointerType.Mouse)
        {
            return;
        }
        var pos = e.GetPosition(this);
        var clearHover = _clearPillRect != default && _clearPillRect.Contains(pos);
        if (clearHover != _clearPillHovered)
        {
            _clearPillHovered = clearHover;
            InvalidateVisual();
        }
        if (clearHover)
        {
            Cursor = ChartsBMath.HandCursor;
            SetHoverPart(BrushHitPart.None);
            SetHoverIndex(-1);
            return;
        }

        if (_placement is not { IsEmpty: false } placement)
        {
            Cursor = null;
            SetHoverPart(BrushHitPart.None);
            SetHoverIndex(-1);
            return;
        }

        var part = HitTestBrush(pos);
        SetHoverPart(part);
        if (part is BrushHitPart.StartHandle or BrushHitPart.EndHandle)
        {
            Cursor = s_resizeCursor;
            SetHoverIndex(-1);
            return;
        }

        var inPlotY = pos.Y >= placement.PlotTop - HitRadius && pos.Y <= placement.PlotBottom + HitRadius;
        var picked = inPlotY ? PickDot(pos) : -1;
        SetHoverIndex(picked);

        if (picked >= 0)
        {
            Cursor = ChartsBMath.HandCursor;
        }
        else if (part == BrushHitPart.Body)
        {
            Cursor = s_moveCursor;
        }
        else if (IsInPlotArea(placement, pos))
        {
            Cursor = s_crossCursor;
        }
        else
        {
            Cursor = null;
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (e.Pointer.Type != PointerType.Mouse)
        {
            return;
        }
        if (_clearPillHovered)
        {
            _clearPillHovered = false;
            InvalidateVisual();
        }
        if (!_drag.IsDragging)
        {
            Cursor = null;
            SetHoverPart(BrushHitPart.None);
            SetHoverIndex(-1);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.Handled)
        {
            return;
        }
        if (e.Pointer.Type == PointerType.Mouse && !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        var pos = e.GetPosition(this);
        if (_clearPillRect != default && _clearPillRect.Contains(pos))
        {
            ClearBrush();
            e.Handled = true;
            return;
        }
        if (e.ClickCount >= 2 && _placement is { IsEmpty: false } placement && IsInPlotArea(placement, pos) && _activeBrush is not null)
        {
            _drag.Cancel();
            ClearBrush();
            e.Handled = true;
        }
    }

    private void SetHoverPart(BrushHitPart part)
    {
        if (_hoverPart != part)
        {
            _hoverPart = part;
            InvalidateVisual();
        }
    }

    private Point ToLocal(Point topLevelPoint)
    {
        var root = TopLevel.GetTopLevel(this);
        if (root is not null && root.TranslatePoint(topLevelPoint, this) is { } local)
        {
            return local;
        }
        return topLevelPoint;
    }

    private bool CanBeginPlotDrag(PointerPressedEventArgs e)
    {
        if (e.ClickCount >= 2 || _placement is not { IsEmpty: false } placement)
        {
            return false;
        }
        if (e.Source is BeeswarmLegendItem)
        {
            return false;
        }
        var pos = e.GetPosition(this);
        if (_clearPillRect != default && _clearPillRect.Contains(pos))
        {
            return false;
        }
        return IsInPlotArea(placement, pos);
    }

    private void OnDragPressed(object? sender, DragGestureEventArgs e)
    {
        if (_placement is not { IsEmpty: false } placement)
        {
            _pendingDragMode = BrushDragMode.None;
            return;
        }
        _pressLocal = ToLocal(e.Start);
        _pressPointerType = e.PointerType;
        _dragAnchorX = ChartsBMath.Clamp(_pressLocal.X, placement.PlotLeft, placement.PlotRight);
        var part = HitTestBrush(_pressLocal);
        _pendingDragMode = part switch
        {
            BrushHitPart.StartHandle => BrushDragMode.ResizeStart,
            BrushHitPart.EndHandle => BrushDragMode.ResizeEnd,
            BrushHitPart.Body => BrushDragMode.Move,
            _ => BrushDragMode.Create
        };
        if (_activeBrush is { } range)
        {
            var band = ComputeBrushRect(placement, range);
            _dragStartX0 = band.Left;
            _dragStartX1 = band.Right;
        }
        else
        {
            _dragStartX0 = _dragAnchorX;
            _dragStartX1 = _dragAnchorX;
        }
    }

    private void OnDragStarted(object? sender, DragGestureEventArgs e)
    {
        _dragMode = _pendingDragMode;
        _hoverIndex = -1;
        NotifyActiveChanged();
        SyncTooltip();
        Cursor = _dragMode switch
        {
            BrushDragMode.ResizeStart or BrushDragMode.ResizeEnd => s_resizeCursor,
            BrushDragMode.Move => s_moveCursor,
            _ => s_crossCursor
        };
        Repaint();
    }

    private void OnDragMoved(object? sender, DragGestureEventArgs e)
    {
        if (_dragMode == BrushDragMode.None || _placement is not { IsEmpty: false } placement)
        {
            return;
        }
        var local = ToLocal(e.Position);
        var curX = ChartsBMath.Clamp(local.X, placement.PlotLeft, placement.PlotRight);

        double x0;
        double x1;
        switch (_dragMode)
        {
            case BrushDragMode.ResizeStart:
                x0 = Math.Min(curX, _dragStartX1);
                x1 = Math.Max(curX, _dragStartX1);
                break;
            case BrushDragMode.ResizeEnd:
                x0 = Math.Min(_dragStartX0, curX);
                x1 = Math.Max(_dragStartX0, curX);
                break;
            case BrushDragMode.Move:
            {
                var span = Math.Max(2, _dragStartX1 - _dragStartX0);
                var delta = curX - _dragAnchorX;
                x0 = ChartsBMath.Clamp(_dragStartX0 + delta, placement.PlotLeft, Math.Max(placement.PlotLeft, placement.PlotRight - span));
                x1 = x0 + span;
                break;
            }
            default:
                x0 = Math.Min(_dragAnchorX, curX);
                x1 = Math.Max(_dragAnchorX, curX);
                break;
        }

        var v0 = placement.XToValue(x0);
        var v1 = placement.XToValue(x1);
        ApplyBrush(new BeeswarmRange(v0, v1), raiseEvent: true);
    }

    private void OnDragCompleted(object? sender, DragGestureEventArgs e)
    {
        _dragMode = BrushDragMode.None;
        _pendingDragMode = BrushDragMode.None;
        Cursor = null;
        Repaint();
    }

    private void OnDragCancelled(object? sender, DragGestureEventArgs e)
    {
        _dragMode = BrushDragMode.None;
        _pendingDragMode = BrushDragMode.None;
        Cursor = null;
        Repaint();
    }

    private void OnDragReleased(object? sender, DragGestureEventArgs e)
    {
        _dragMode = BrushDragMode.None;
        _pendingDragMode = BrushDragMode.None;
        if (_placement is not { IsEmpty: false } placement)
        {
            return;
        }
        var picked = PickDot(_pressLocal);
        if (_pressPointerType == PointerType.Touch)
        {
            Tap(_pressLocal);
            return;
        }
        if (picked >= 0)
        {
            _focusVisible = false;
            SetKeyIndex(picked);
            RaiseItemInvoked(placement, picked);
        }
        else if (_activeBrush is not null && HitTestBrush(_pressLocal) == BrushHitPart.None)
        {
            ClearBrush();
        }
    }

    /// <summary>Touch tap on the plot: selects the nearest dot, or clears when tapping the same dot or empty space.</summary>
    internal void Tap(Point point)
    {
        var picked = PickDot(point);
        SetHoverIndex(picked == _hoverIndex ? -1 : picked);
    }

    // ---- keyboard ---------------------------------------------------------------------------------------------

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        if (e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional)
        {
            _focusVisible = true;
            if (_keyIndex < 0 && _placement is { IsEmpty: false })
            {
                SetKeyIndex(0);
            }
            Repaint();
        }
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _focusVisible = false;
        _brushKeyAnchorIndex = -1;
        _brushKeyAnchorValue = double.NaN;
        SetKeyIndex(-1);
        Repaint();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || _placement is not { IsEmpty: false } placement)
        {
            return;
        }
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        switch (e.Key)
        {
            case Key.Left:
                e.Handled = true;
                _focusVisible = true;
                StepValueOrder(placement, -1, shift);
                break;
            case Key.Right:
                e.Handled = true;
                _focusVisible = true;
                StepValueOrder(placement, 1, shift);
                break;
            case Key.Up:
                e.Handled = true;
                _focusVisible = true;
                StepRow(placement, -1);
                break;
            case Key.Down:
                e.Handled = true;
                _focusVisible = true;
                StepRow(placement, 1);
                break;
            case Key.Home:
                e.Handled = true;
                _focusVisible = true;
                JumpValueOrder(placement, 0, shift);
                break;
            case Key.End:
                e.Handled = true;
                _focusVisible = true;
                JumpValueOrder(placement, placement.Dots.Length - 1, shift);
                break;
            case Key.Enter:
            case Key.Space:
            {
                var idx = EffectiveActiveIndex;
                if (idx >= 0)
                {
                    e.Handled = true;
                    RaiseItemInvoked(placement, idx);
                }
                break;
            }
            case Key.Escape when _keyIndex >= 0 || _hoverIndex >= 0 || _activeBrush is not null:
                e.Handled = true;
                _hoverIndex = -1;
                _keyIndex = -1;
                NotifyActiveChanged();
                SyncTooltip();
                ClearBrush();
                UpdateAccessibility();
                Repaint();
                break;
        }
    }

    private void StepValueOrder(BeeswarmPlacement placement, int delta, bool extendBrush)
    {
        var count = placement.Dots.Length;
        if (count == 0)
        {
            return;
        }
        if (_keyIndex < 0)
        {
            var start = delta > 0 ? 0 : count - 1;
            if (extendBrush)
            {
                _brushKeyAnchorIndex = start;
                _brushKeyAnchorValue = placement.Dots[start].Value;
                var next = Math.Clamp(start + delta, 0, count - 1);
                SetKeyIndex(next);
                ApplyBrush(new BeeswarmRange(_brushKeyAnchorValue, placement.Dots[next].Value), raiseEvent: true);
            }
            else
            {
                SetKeyIndex(start);
            }
            return;
        }

        var target = Math.Clamp(_keyIndex + delta, 0, count - 1);
        if (extendBrush)
        {
            if (_brushKeyAnchorIndex < 0 || !double.IsFinite(_brushKeyAnchorValue))
            {
                _brushKeyAnchorIndex = _keyIndex;
                _brushKeyAnchorValue = placement.Dots[_keyIndex].Value;
            }
            SetKeyIndex(target);
            ApplyBrush(new BeeswarmRange(_brushKeyAnchorValue, placement.Dots[target].Value), raiseEvent: true);
        }
        else
        {
            _brushKeyAnchorIndex = -1;
            _brushKeyAnchorValue = double.NaN;
            SetKeyIndex(target);
        }
    }

    private void JumpValueOrder(BeeswarmPlacement placement, int target, bool extendBrush)
    {
        var count = placement.Dots.Length;
        if (count == 0)
        {
            return;
        }
        target = Math.Clamp(target, 0, count - 1);
        if (extendBrush)
        {
            if (_brushKeyAnchorIndex < 0 || !double.IsFinite(_brushKeyAnchorValue))
            {
                var anchor = _keyIndex >= 0 ? _keyIndex : (target == 0 ? count - 1 : 0);
                _brushKeyAnchorIndex = anchor;
                _brushKeyAnchorValue = placement.Dots[anchor].Value;
            }
            SetKeyIndex(target);
            ApplyBrush(new BeeswarmRange(_brushKeyAnchorValue, placement.Dots[target].Value), raiseEvent: true);
        }
        else
        {
            _brushKeyAnchorIndex = -1;
            _brushKeyAnchorValue = double.NaN;
            SetKeyIndex(target);
        }
    }

    private void StepRow(BeeswarmPlacement placement, int rowDelta)
    {
        if (placement.Dots.Length == 0)
        {
            return;
        }
        if (_keyIndex < 0)
        {
            SetKeyIndex(0);
            return;
        }
        var current = placement.Dots[_keyIndex];
        if (placement.Rows.Length > 1)
        {
            for (var r = current.RowIndex + rowDelta; r >= 0 && r < placement.Rows.Length; r += rowDelta)
            {
                var indices = placement.Rows[r].DotIndices;
                if (indices.Length == 0)
                {
                    continue;
                }
                var best = indices[0];
                var bestDx = Math.Abs(placement.Dots[best].X - current.X);
                for (var j = 1; j < indices.Length; j++)
                {
                    var candidate = indices[j];
                    var dx = Math.Abs(placement.Dots[candidate].X - current.X);
                    if (dx < bestDx)
                    {
                        bestDx = dx;
                        best = candidate;
                    }
                }
                _brushKeyAnchorIndex = -1;
                _brushKeyAnchorValue = double.NaN;
                SetKeyIndex(best);
                return;
            }
            return;
        }

        // Single ungrouped row: move vertically to the closest dot above or below in Y near the same X.
        var bestVert = -1;
        var bestScore = double.PositiveInfinity;
        for (var i = 0; i < placement.Dots.Length; i++)
        {
            if (i == _keyIndex)
            {
                continue;
            }
            var candidate = placement.Dots[i];
            var dy = candidate.Y - current.Y;
            if ((rowDelta < 0 && dy >= -0.5) || (rowDelta > 0 && dy <= 0.5))
            {
                continue;
            }
            var score = Math.Abs(candidate.X - current.X) * 2.5 + Math.Abs(dy);
            if (score < bestScore)
            {
                bestScore = score;
                bestVert = i;
            }
        }
        if (bestVert >= 0)
        {
            _brushKeyAnchorIndex = -1;
            _brushKeyAnchorValue = double.NaN;
            SetKeyIndex(bestVert);
        }
    }

    // ---- summary, tooltip & accessibility ---------------------------------------------------------------------

    private IReadOnlyList<BeeswarmItem> GetBrushedItems()
    {
        if (_activeBrush is not { } range)
        {
            return Array.Empty<BeeswarmItem>();
        }
        EnsurePlacementForSummary();
        return _placement is null ? Array.Empty<BeeswarmItem>() : _placement.ItemsInRange(range);
    }

    private string BuildSummaryText()
    {
        if (_placement is not { } placement || placement.IsEmpty)
        {
            return EmptyLabel;
        }
        var isBrushed = _activeBrush is not null;
        if (Summarize is { } summarize)
        {
            var subset = isBrushed ? placement.ItemsInRange(_activeBrush) : placement.AllVisibleItems();
            return summarize(subset, isBrushed);
        }
        var total = placement.Stats.Count;
        if (_activeBrush is { } range)
        {
            var stats = placement.ComputeStats(range);
            var share = total > 0 ? (double)stats.Count / total : 0;
            return $"{stats.Count} of {total} selected · {FormatValue(range.Start)} – {FormatValue(range.End)} ({ChartsBMath.Percent(share, 0)})";
        }
        var itemWord = total == 1 ? "item" : "items";
        return $"{total} {itemWord} · Median {FormatValue(placement.Stats.Median)}";
    }

    internal string DescribeDot(BeeswarmPlacement placement, int index)
    {
        var dot = placement.Dots[index];
        var sb = new StringBuilder();
        var name = string.IsNullOrEmpty(dot.Item.Label) ? dot.StableKey : dot.Item.Label;
        var cat = dot.CategoryIndex >= 0 && dot.CategoryIndex < placement.Categories.Length
            ? placement.Categories[dot.CategoryIndex].Label
            : dot.Item.Category;
        sb.Append(name).Append(": ").Append(FormatValue(dot.Value));
        if (!string.IsNullOrEmpty(cat))
        {
            sb.Append(", ").Append(cat);
        }
        if (placement.IsGrouped && dot.RowIndex >= 0 && dot.RowIndex < placement.Rows.Length)
        {
            sb.Append(", ").Append(placement.Rows[dot.RowIndex].Label);
        }
        if (_activeBrush is { } range && range.Contains(dot.Value))
        {
            sb.Append(", in selected range");
        }
        return sb.ToString();
    }

    /// <summary>Builds an accessible tabular text listing of visible items in ascending value order across all metrics.</summary>
    internal string BuildAccessibleTable()
    {
        EnsurePlacementForSummary();
        if (_placement is not { IsEmpty: false } placement)
        {
            return EmptyLabel;
        }
        var metrics = Metrics;
        var sb = new StringBuilder();
        var limit = Math.Min(placement.Dots.Length, 48);
        for (var i = 0; i < limit; i++)
        {
            if (i > 0)
            {
                sb.Append("; ");
            }
            var dot = placement.Dots[i];
            sb.Append(string.IsNullOrEmpty(dot.Item.Label) ? dot.StableKey : dot.Item.Label);
            if (metrics is { Count: > 0 })
            {
                for (var m = 0; m < metrics.Count; m++)
                {
                    var metric = metrics[m];
                    var val = dot.Item.ValueOf(metric.Key);
                    if (double.IsFinite(val))
                    {
                        var formatted = metric.ValueFormatter is { } f
                            ? f(val)
                            : ChartsBMath.Grouped(val).Replace("-", "−") + (metric.Unit ?? string.Empty);
                        sb.Append(' ').Append(metric.Label).Append(' ').Append(formatted);
                    }
                }
            }
            else
            {
                sb.Append(' ').Append(FormatValue(dot.Value));
            }
        }
        if (placement.Dots.Length > limit)
        {
            sb.Append("; and ").Append(placement.Dots.Length - limit).Append(" more");
        }
        return sb.ToString();
    }

    private void UpdateAccessibility()
    {
        var label = Label ?? string.Empty;
        var reading = Reading;
        var summary = _placement is null ? label : BuildSummaryText();
        if (reading is not null)
        {
            AutomationProperties.SetName(this, reading);
        }
        else if (_activeBrush is not null && !string.IsNullOrEmpty(summary))
        {
            AutomationProperties.SetName(this, string.IsNullOrEmpty(label) ? summary : $"{label}. {summary}");
        }
        else
        {
            AutomationProperties.SetName(this, label);
        }
        _peer?.Announce();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => _peer = new ChartsBAutomationPeer(this, this);

    string IChartsBAccessible.ChartRoleDescription => "beeswarm chart";

    string IChartsBAccessible.ChartName => Reading ?? Label ?? string.Empty;

    string IChartsBAccessible.ChartHelp
    {
        get
        {
            var head = Reading ?? Summary;
            return $"{head}. Arrow left and right move in value order, arrow up and down switch rows, Shift with arrows extends a brush, Home and End jump to extremes, Escape clears.";
        }
    }

    private void SyncTooltip()
    {
        var idx = EffectiveActiveIndex;
        if (idx < 0 || _placement is not { IsEmpty: false } placement || idx >= placement.Dots.Length || Bounds.Width <= 0)
        {
            _tooltip.Hide();
            return;
        }
        var dot = placement.Dots[idx];
        var metric = ResolveActiveMetric();
        var metricLabel = !string.IsNullOrEmpty(metric?.Label) ? metric.Label : "Value";
        var catLabel = dot.CategoryIndex >= 0 && dot.CategoryIndex < placement.Categories.Length
            ? placement.Categories[dot.CategoryIndex].Label
            : dot.Item.Category;
        var rowLabel = placement.IsGrouped && dot.RowIndex >= 0 && dot.RowIndex < placement.Rows.Length
            ? placement.Rows[dot.RowIndex].Label
            : null;
        var valText = FormatValue(dot.Value);
        var signature = $"{dot.StableKey}|{ActiveMetricKey}|{valText}|{catLabel}|{rowLabel}|{_palette.Version}";

        if (signature != _tipSignature)
        {
            _tipSignature = signature;
            var p = _palette;
            var xs = p.TypeXS;
            var hue = CategoryColor(dot.CategoryIndex);
            var title = string.IsNullOrEmpty(dot.Item.Label) ? dot.StableKey : dot.Item.Label;
            var rows = new List<ChartsBTipRow>(5)
            {
                new()
                {
                    Swatch = hue,
                    Shape = ChartsBSwatchShape.Round,
                    Left = ChartsBText.Run(title, p, xs, p.Foreground, FontWeight.Medium),
                    MinHeight = xs * 1.5
                },
                new()
                {
                    MarginTop = 3,
                    MinHeight = p.TypeSM * 1.4,
                    Left = ChartsBText.Run(metricLabel, p, xs, p.TextMuted),
                    Right = ChartsBText.Run(valText, p, p.TypeSM, p.Foreground, FontWeight.Medium)
                }
            };

            var meta = string.IsNullOrEmpty(rowLabel) ? catLabel : string.IsNullOrEmpty(catLabel) ? rowLabel : $"{catLabel} · {rowLabel}";
            if (!string.IsNullOrEmpty(meta))
            {
                rows.Add(new ChartsBTipRow
                {
                    MinHeight = xs * 1.4,
                    Left = ChartsBText.Run(meta, p, xs, p.TextSecondary)
                });
            }

            // Include up to 2 secondary metrics when present so switching lenses previews related values.
            if (Metrics is { Count: > 1 } allMetrics)
            {
                var added = 0;
                for (var m = 0; m < allMetrics.Count && added < 2; m++)
                {
                    var other = allMetrics[m];
                    if (other is null || string.Equals(other.Key, metric?.Key, StringComparison.Ordinal))
                    {
                        continue;
                    }
                    var otherVal = dot.Item.ValueOf(other.Key);
                    if (!double.IsFinite(otherVal))
                    {
                        continue;
                    }
                    var otherText = other.ValueFormatter is { } of
                        ? of(otherVal)
                        : ChartsBMath.Grouped(otherVal).Replace("-", "−") + (other.Unit ?? string.Empty);
                    rows.Add(new ChartsBTipRow
                    {
                        MarginTop = added == 0 ? 3 : 0,
                        MinHeight = xs * 1.4,
                        Left = ChartsBText.Run(other.Label, p, xs, p.TextMuted),
                        Right = ChartsBText.Run(otherText, p, xs, p.TextSecondary)
                    });
                    added++;
                }
            }
            else if (placement.HasSizeEncoding && dot.Item.Size is { } sz && double.IsFinite(sz))
            {
                rows.Add(new ChartsBTipRow
                {
                    MarginTop = 2,
                    MinHeight = xs * 1.4,
                    Left = ChartsBText.Run("Size", p, xs, p.TextMuted),
                    Right = ChartsBText.Run(ChartsBMath.Grouped(sz), p, xs, p.TextSecondary)
                });
            }

            _tooltip.SetRows(rows);
        }

        SyncTooltipPositionOnly();
    }

    private void SyncTooltipPositionOnly()
    {
        var idx = EffectiveActiveIndex;
        if (idx < 0 || _placement is not { IsEmpty: false } placement || idx >= placement.Dots.Length || Bounds.Width <= 0)
        {
            return;
        }
        Point anchor;
        double dotRadius;
        if (idx < _dots.Count && _dots[idx].PlacementIndex == idx)
        {
            anchor = new Point(_dots[idx].X, _dots[idx].Y);
            dotRadius = _dots[idx].R;
        }
        else
        {
            var d = placement.Dots[idx];
            anchor = new Point(d.X, d.Y);
            dotRadius = d.Radius;
        }

        var tipSize = _tooltip.Size;
        var gap = TooltipGap + dotRadius;
        var left = anchor.X - tipSize.Width * 0.5;
        var top = anchor.Y - tipSize.Height - gap;
        if (top < 0)
        {
            top = anchor.Y + gap;
        }
        left = ChartsBMath.Clamp(left, 2, Math.Max(2, Bounds.Width - tipSize.Width - 2));
        top = ChartsBMath.Clamp(top, 2, Math.Max(2, Bounds.Height - tipSize.Height - 2));
        _tooltip.Show(new Point(left, top));
    }
}
