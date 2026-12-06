using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

public partial class InfiniteMoodboard
{
    private readonly Dictionary<MoodboardCellKey, MoodboardTile> _activeSlots = new();
    private readonly Stack<MoodboardTile> _freePool = new();
    private readonly List<MoodboardCellKey> _recycleScratch = new();
    private readonly List<MoodboardTile> _allPooledTiles = new();
    private Size _viewportSize;
    private int _lastMinCx = int.MaxValue;
    private int _lastMaxCx = int.MinValue;
    private int _lastMinCy = int.MaxValue;
    private int _lastMaxCy = int.MinValue;
    private bool _poolDirty = true;

    /// <summary>Total tile controls allocated in the reusable pool (active + free).</summary>
    internal int PooledSlotCount => _allPooledTiles.Count;

    /// <summary>Number of tile controls currently visible on the board.</summary>
    internal int ActiveSlotCount => _activeSlots.Count;

    /// <summary>Currently active visible tiles, indexed by their integer cell coordinate.</summary>
    internal IReadOnlyDictionary<MoodboardCellKey, MoodboardTile> ActiveSlots => _activeSlots;

    /// <summary>Toroidal wrapping period of the infinite board in pixels.</summary>
    internal (double PeriodW, double PeriodH) ToroidalPeriod
    {
        get
        {
            var pitchX = CellWidth + Gap;
            var pitchY = CellHeight + Gap;
            var (px, py) = InfiniteMoodboardTiling.PeriodCells(_visibleItems.Count);
            return (px * pitchX, py * pitchY);
        }
    }

    internal void InvalidatePool()
    {
        _poolDirty = true;
        UpdateTilePool();
    }

    internal void OnBoardViewportChanged(Size size)
    {
        if (Math.Abs(size.Width - _viewportSize.Width) < 0.5 && Math.Abs(size.Height - _viewportSize.Height) < 0.5 && !_poolDirty)
        {
            return;
        }
        _viewportSize = size;
        _poolDirty = true;
        UpdateTilePool();
        ApplyExpansionVisuals();
    }

    internal double ResolveItemAspectRatio(MoodboardItem item, int visibleIndex)
    {
        if (item.AspectRatio > 0 && double.IsFinite(item.AspectRatio))
        {
            return Math.Clamp(item.AspectRatio, 0.45, 2.25);
        }
        if (_discoveredRatios.TryGetValue(item, out var loaded) && loaded > 0 && double.IsFinite(loaded))
        {
            return Math.Clamp(loaded, 0.45, 2.25);
        }
        return InfiniteMoodboardTiling.DefaultAspectRatio(item.StableSeed(visibleIndex));
    }

    internal void OnItemRatioDiscovered(MoodboardItem item, double ratio)
    {
        if (!double.IsFinite(ratio) || ratio <= 0)
        {
            return;
        }
        var clamped = Math.Clamp(ratio, 0.45, 2.25);
        if (_discoveredRatios.TryGetValue(item, out var existing) && Math.Abs(existing - clamped) < 0.01)
        {
            return;
        }
        _discoveredRatios[item] = clamped;
        if (_ratioRefreshPending)
        {
            return;
        }
        _ratioRefreshPending = true;
        Dispatcher.UIThread.Post(() =>
        {
            _ratioRefreshPending = false;
            InvalidatePool();
            _overlayHost?.InvalidateMeasure();
        }, DispatcherPriority.Background);
    }

    internal void UpdateTilePool()
    {
        if (_boardLayer is null)
        {
            return;
        }

        var count = _visibleItems.Count;
        var viewportW = _viewportSize.Width > 0 ? _viewportSize.Width : _boardLayer.Bounds.Width;
        var viewportH = _viewportSize.Height > 0 ? _viewportSize.Height : _boardLayer.Bounds.Height;
        if (count == 0 || viewportW <= 0 || viewportH <= 0)
        {
            RecycleAllSlots();
            _lastMinCx = int.MaxValue;
            _lastMaxCx = int.MinValue;
            _lastMinCy = int.MaxValue;
            _lastMaxCy = int.MinValue;
            _poolDirty = false;
            _boardLayer.InvalidateVisual();
            return;
        }

        var cellW = CellWidth;
        var cellH = CellHeight;
        var gap = Gap;
        var pitchX = cellW + gap;
        var pitchY = cellH + gap;

        var overscanX = pitchX * 1.1;
        var overscanY = pitchY * 1.35;
        var minCx = (int)Math.Floor((-_panOffset.X - overscanX) / pitchX);
        var maxCx = (int)Math.Ceiling((viewportW - _panOffset.X + overscanX) / pitchX);
        var minCy = (int)Math.Floor((-_panOffset.Y - overscanY) / pitchY);
        var maxCy = (int)Math.Ceiling((viewportH - _panOffset.Y + overscanY) / pitchY);

        var rangeChanged = _poolDirty || minCx != _lastMinCx || maxCx != _lastMaxCx || minCy != _lastMinCy || maxCy != _lastMaxCy;
        if (rangeChanged)
        {
            _lastMinCx = minCx;
            _lastMaxCx = maxCx;
            _lastMinCy = minCy;
            _lastMaxCy = maxCy;
            _poolDirty = false;

            // Recycle tiles that left the visible + overscan window back into _freePool.
            _recycleScratch.Clear();
            foreach (var pair in _activeSlots)
            {
                var key = pair.Key;
                if (key.X < minCx || key.X > maxCx || key.Y < minCy || key.Y > maxCy)
                {
                    _recycleScratch.Add(key);
                }
            }
            for (var i = 0; i < _recycleScratch.Count; i++)
            {
                var key = _recycleScratch[i];
                var tile = _activeSlots[key];
                _activeSlots.Remove(key);
                tile.Deactivate();
                _freePool.Push(tile);
            }

            var layoutNeeded = false;
            for (var cy = minCy; cy <= maxCy; cy++)
            {
                for (var cx = minCx; cx <= maxCx; cx++)
                {
                    var key = new MoodboardCellKey(cx, cy);
                    var visibleIndex = InfiniteMoodboardTiling.ItemIndexForCell(cx, cy, count, _rowStride);
                    var item = _visibleItems[visibleIndex];
                    var ratio = ResolveItemAspectRatio(item, visibleIndex);
                    var geometry = InfiniteMoodboardTiling.ComputeCell(cx, cy, count, _rowStride, cellW, cellH, gap, ratio);

                    if (!_activeSlots.TryGetValue(key, out var tile))
                    {
                        tile = RentTile();
                        _activeSlots[key] = tile;
                        layoutNeeded = true;
                    }
                    else if (Math.Abs(tile.SlotSize.Width - geometry.WorldRect.Width) > 0.25
                             || Math.Abs(tile.SlotSize.Height - geometry.WorldRect.Height) > 0.25)
                    {
                        layoutNeeded = true;
                    }

                    tile.BindCell(geometry, item, visibleIndex);
                }
            }

            // Gently trim excess unused tiles if the viewport shrank drastically.
            var maxFree = Math.Max(12, _activeSlots.Count / 2);
            while (_freePool.Count > maxFree)
            {
                var extra = _freePool.Pop();
                _allPooledTiles.Remove(extra);
                _boardLayer.RemoveTile(extra);
            }

            UpdateExpandedSourceTileVisibility();
            if (layoutNeeded)
            {
                _boardLayer.InvalidateMeasure();
                _boardLayer.InvalidateArrange();
            }
        }

        UpdateTileTransforms();
    }

    internal void UpdateTileTransforms()
    {
        if (_boardLayer is null)
        {
            return;
        }

        var fullMotion = ArcMotion.IsFull(this);
        var trail = fullMotion ? _trailOffset : default;
        var baseTilt = fullMotion ? _tiltRadians : 0d;
        var speedScale = fullMotion ? 1.0 - Math.Min(0.025, _velocity.Length * 0.00001) : 1.0;

        foreach (var pair in _activeSlots)
        {
            var tile = pair.Value;
            var geom = tile.Geometry;
            var parallax = (geom.Depth - 1.0) * trail;
            var screenX = geom.WorldRect.X + _panOffset.X + parallax.X;
            var screenY = geom.WorldRect.Y + _panOffset.Y + parallax.Y;
            var w = geom.WorldRect.Width;
            var h = geom.WorldRect.Height;
            tile.ScreenRect = new Rect(screenX, screenY, w, h);

            var hoverScale = fullMotion && tile.IsTileHovered && !_isDraggingBoard && SelectedItem is null ? 1.022 : 1.0;
            var scale = speedScale * hoverScale;
            var tilt = baseTilt * (0.65 + 0.55 * geom.Depth);

            if (Math.Abs(scale - 1.0) < 0.0005 && Math.Abs(tilt) < 0.0003)
            {
                tile.Transform.Matrix = Matrix.CreateTranslation(screenX, screenY);
            }
            else
            {
                var cx = w * 0.5;
                var cy = h * 0.5;
                var matrix = Matrix.CreateTranslation(-cx, -cy)
                             * Matrix.CreateScale(scale, scale)
                             * Matrix.CreateRotation(tilt)
                             * Matrix.CreateTranslation(screenX + cx, screenY + cy);
                tile.Transform.Matrix = matrix;
            }
        }

        _boardLayer.SetPanOffset(_panOffset);
        _boardLayer.InvalidateVisual();
    }

    private MoodboardTile RentTile()
    {
        if (_freePool.Count > 0)
        {
            return _freePool.Pop();
        }
        var tile = new MoodboardTile(this);
        _allPooledTiles.Add(tile);
        _boardLayer!.AddTile(tile);
        return tile;
    }

    private void RecycleAllSlots()
    {
        if (_activeSlots.Count == 0)
        {
            return;
        }
        foreach (var pair in _activeSlots)
        {
            pair.Value.Deactivate();
            _freePool.Push(pair.Value);
        }
        _activeSlots.Clear();
    }

    private void RefreshActiveSlotsForItem(MoodboardItem item)
    {
        var visibleIndex = _visibleItems.IndexOf(item);
        if (visibleIndex < 0)
        {
            return;
        }
        foreach (var pair in _activeSlots)
        {
            if (ReferenceEquals(pair.Value.Item, item))
            {
                pair.Value.BindCell(pair.Value.Geometry, item, visibleIndex);
            }
        }
    }

    internal void UpdateExpandedSourceTileVisibility()
    {
        var hideHome = _fliesOnExpansion && _shownExpandedItem is not null && _expansionValue > 0.001;
        var expandedCell = _expandedCell;
        foreach (var pair in _activeSlots)
        {
            var isHome = hideHome && expandedCell.HasValue && pair.Key == expandedCell.Value;
            pair.Value.SetHiddenAsExpandedSource(isHome);
        }
    }

    internal MoodboardTile? HitTestSlot(Point framePoint)
    {
        MoodboardTile? hit = null;
        var bestZ = int.MinValue;
        foreach (var pair in _activeSlots)
        {
            var tile = pair.Value;
            if (!tile.IsVisible || tile.Item is null)
            {
                continue;
            }
            if (tile.ScreenRect.Contains(framePoint) && tile.ZIndex >= bestZ)
            {
                hit = tile;
                bestZ = tile.ZIndex;
            }
        }
        return hit;
    }

    internal MoodboardTile? FindBestTileToFocus()
    {
        var viewportW = _viewportSize.Width > 0 ? _viewportSize.Width : (_boardLayer?.Bounds.Width ?? 400);
        var viewportH = _viewportSize.Height > 0 ? _viewportSize.Height : (_boardLayer?.Bounds.Height ?? 300);
        var center = new Point(viewportW * 0.5, viewportH * 0.5);
        MoodboardTile? best = null;
        var bestDist = double.PositiveInfinity;
        foreach (var pair in _activeSlots)
        {
            var tile = pair.Value;
            if (!tile.IsVisible || tile.Item is not { IsEnabled: true })
            {
                continue;
            }
            var d = tile.ScreenRect.Center - center;
            var dist = d.X * d.X + d.Y * d.Y;
            if (dist < bestDist)
            {
                bestDist = dist;
                best = tile;
            }
        }
        return best;
    }

    internal MoodboardCellKey FindBestCellForItem(MoodboardItem item)
    {
        var visibleIndex = _visibleItems.IndexOf(item);
        if (visibleIndex < 0)
        {
            return new MoodboardCellKey(0, 0);
        }

        var viewportW = _viewportSize.Width > 0 ? _viewportSize.Width : (_boardLayer?.Bounds.Width ?? 400);
        var viewportH = _viewportSize.Height > 0 ? _viewportSize.Height : (_boardLayer?.Bounds.Height ?? 300);
        var viewportCenter = new Point(viewportW * 0.5, viewportH * 0.5);

        MoodboardCellKey? bestActive = null;
        var bestActiveDist = double.PositiveInfinity;
        foreach (var pair in _activeSlots)
        {
            var tile = pair.Value;
            if (!ReferenceEquals(tile.Item, item))
            {
                continue;
            }
            var delta = tile.ScreenRect.Center - viewportCenter;
            var dist = delta.X * delta.X + delta.Y * delta.Y;
            if (dist < bestActiveDist)
            {
                bestActiveDist = dist;
                bestActive = pair.Key;
            }
        }
        if (bestActive.HasValue)
        {
            return bestActive.Value;
        }

        return InfiniteMoodboardTiling.FindNearestCell(
            visibleIndex,
            _visibleItems.Count,
            _rowStride,
            _panOffset,
            new Size(viewportW, viewportH),
            CellWidth,
            CellHeight,
            Gap);
    }

    internal Rect GetLiveHomeRect()
    {
        var viewportW = _viewportSize.Width > 0 ? _viewportSize.Width : (_boardLayer?.Bounds.Width ?? 400);
        var viewportH = _viewportSize.Height > 0 ? _viewportSize.Height : (_boardLayer?.Bounds.Height ?? 300);

        if (_shownExpandedItem is null || _visibleItems.Count == 0)
        {
            return new Rect(viewportW * 0.5, viewportH * 0.5, 1, 1);
        }

        var cell = _expandedCell ?? FindBestCellForItem(_shownExpandedItem);
        if (_activeSlots.TryGetValue(cell, out var activeTile) && activeTile.SlotSize.Width > 0)
        {
            var rect = activeTile.Geometry.WorldRect;
            return new Rect(rect.X + _panOffset.X, rect.Y + _panOffset.Y, rect.Width, rect.Height);
        }

        var visibleIndex = Math.Max(0, _visibleItems.IndexOf(_shownExpandedItem));
        var ratio = ResolveItemAspectRatio(_shownExpandedItem, visibleIndex);
        var geom = InfiniteMoodboardTiling.ComputeCell(cell.X, cell.Y, _visibleItems.Count, _rowStride, CellWidth, CellHeight, Gap, ratio);
        return new Rect(geom.WorldRect.X + _panOffset.X, geom.WorldRect.Y + _panOffset.Y, geom.WorldRect.Width, geom.WorldRect.Height);
    }

    internal void EnsureTileInView(MoodboardTile tile)
    {
        var viewportW = _viewportSize.Width > 0 ? _viewportSize.Width : (_boardLayer?.Bounds.Width ?? 0);
        var viewportH = _viewportSize.Height > 0 ? _viewportSize.Height : (_boardLayer?.Bounds.Height ?? 0);
        if (viewportW <= 0 || viewportH <= 0)
        {
            return;
        }
        var rect = tile.ScreenRect;
        const double pad = 20d;
        double dx = 0;
        double dy = 0;
        if (rect.Left < pad)
        {
            dx = pad - rect.Left;
        }
        else if (rect.Right > viewportW - pad)
        {
            dx = (viewportW - pad) - rect.Right;
        }
        if (rect.Top < pad)
        {
            dy = pad - rect.Top;
        }
        else if (rect.Bottom > viewportH - pad)
        {
            dy = (viewportH - pad) - rect.Bottom;
        }
        if (Math.Abs(dx) > 0.5 || Math.Abs(dy) > 0.5)
        {
            StartGlideTo(_panOffset + new Vector(dx, dy));
        }
    }

    internal Rect ComputeExpandedTargetRect(Size frameSize)
    {
        if (frameSize.Width <= 0 || frameSize.Height <= 0)
        {
            return default;
        }
        var compact = frameSize.Width < 520;
        var margin = compact
            ? ReadTokenThickness(InfiniteMoodboardTokenKind.ExpandedMarginCompact, new Thickness(16, 52, 16, 72))
            : ReadTokenThickness(InfiniteMoodboardTokenKind.ExpandedMargin, new Thickness(56, 48, 56, 76));

        var hasCaption = ShowCaptions
                         && _shownExpandedItem is not null
                         && (!string.IsNullOrWhiteSpace(_shownExpandedItem.Title) || !string.IsNullOrWhiteSpace(_shownExpandedItem.Caption));
        var bottomMargin = hasCaption ? margin.Bottom : Math.Min(margin.Top, margin.Bottom);
        var available = new Rect(
            margin.Left,
            margin.Top,
            Math.Max(32, frameSize.Width - margin.Left - margin.Right),
            Math.Max(32, frameSize.Height - margin.Top - bottomMargin));

        var ratio = 1.0;
        if (_shownExpandedItem is { } item)
        {
            var idx = Math.Max(0, _visibleItems.IndexOf(item));
            ratio = ResolveItemAspectRatio(item, idx);
        }
        return InfiniteMoodboardTiling.FitInside(available, ratio);
    }

    internal void UpdateExpandedTargetRect(Rect targetRect)
    {
        _expandedTargetRect = targetRect;
        ApplyExpansionVisuals();
    }
}

/// <summary>
/// Pure deterministic toroidal grid tiling math for <see cref="InfiniteMoodboard"/>: guaranteed zero overlap across the
/// entire infinite plane, non-repeating neighbor spacing, organic scatter and exact aspect-ratio fitting.
/// </summary>
internal static class InfiniteMoodboardTiling
{
    private static readonly double[] s_editorialRatios = [0.78, 1.32, 1.0, 0.72, 1.44, 0.85, 1.22, 0.68];

    /// <summary>Deterministic editorial aspect ratio when an item specifies neither explicit nor loaded dimensions.</summary>
    public static double DefaultAspectRatio(int seed) => s_editorialRatios[Mod(seed, s_editorialRatios.Length)];

    /// <summary>Non-negative modulo in <c>[0, modulus)</c>, safe for arbitrarily large positive or negative coordinates.</summary>
    public static int Mod(long value, int modulus)
    {
        if (modulus <= 0)
        {
            return 0;
        }
        var r = value % modulus;
        return (int)(r < 0 ? r + modulus : r);
    }

    /// <summary>
    /// Selects a row stride <c>s</c> for <c>index(cx, cy) = Mod(cx + s * cy, count)</c> that maximizes minimum Euclidean
    /// separation between identical copies so adjacent and diagonal neighbors never repeat when <paramref name="count"/> &gt;= 4.
    /// </summary>
    public static int ChooseRowStride(int count)
    {
        if (count <= 1)
        {
            return 0;
        }
        if (count == 2)
        {
            return 1;
        }
        if (count == 3)
        {
            return 1;
        }
        if (count == 4)
        {
            return 2;
        }
        if (count > 200)
        {
            return Math.Clamp((int)Math.Round(count * 0.38196601125), 2, count - 2);
        }

        var bestStride = 2;
        var bestMinDistSq = -1;
        var maxRowSpan = Math.Min(count, 10);
        for (var s = 2; s <= count - 2; s++)
        {
            var minDistSq = count * count;
            for (var dy = 1; dy <= maxRowSpan; dy++)
            {
                var raw = Mod(-(long)s * dy, count);
                var dx = raw <= count / 2 ? raw : raw - count;
                var distSq = dx * dx + dy * dy;
                if (distSq < minDistSq)
                {
                    minDistSq = distSq;
                }
            }
            if (minDistSq > bestMinDistSq)
            {
                bestMinDistSq = minDistSq;
                bestStride = s;
            }
        }
        return bestStride;
    }

    /// <summary>Period of the toroidal tiling in cells along X and Y.</summary>
    public static (int PeriodX, int PeriodY) PeriodCells(int count)
    {
        if (count <= 0)
        {
            return (1, 1);
        }
        if (count >= 6)
        {
            return (count, count);
        }
        var mult = (6 + count - 1) / count;
        var period = count * mult;
        return (period, period);
    }

    /// <summary>Maps any integer grid cell <c>(cx, cy)</c> to a visible item index in <c>[0, count)</c>.</summary>
    public static int ItemIndexForCell(int cx, int cy, int count, int stride)
    {
        if (count <= 0)
        {
            return 0;
        }
        return Mod((long)cx + (long)stride * cy, count);
    }

    /// <summary>Deterministic periodic vertical column stagger in pixels.</summary>
    public static double ColumnStagger(int cx, int periodX, double pitchY)
    {
        var col = Mod(cx, Math.Max(1, periodX));
        var h = HashCell(col, 97);
        var jitter = (h & 0xFF) / 255.0;
        double fraction;
        if ((periodX & 1) == 1 && col == periodX - 1)
        {
            fraction = 0.16 + jitter * 0.06;
        }
        else if ((col & 1) == 1)
        {
            fraction = 0.24 + jitter * 0.14;
        }
        else
        {
            fraction = jitter * 0.11;
        }
        return fraction * pitchY;
    }

    /// <summary>Computes the exact non-overlapping world rectangle and parallax depth of cell <c>(cx, cy)</c>.</summary>
    public static MoodboardCellGeometry ComputeCell(
        int cx,
        int cy,
        int visibleCount,
        int stride,
        double cellWidth,
        double cellHeight,
        double gap,
        double aspectRatio)
    {
        var pitchX = cellWidth + gap;
        var pitchY = cellHeight + gap;
        var (periodX, periodY) = PeriodCells(visibleCount);
        var tileX = Mod(cx, periodX);
        var tileY = Mod(cy, periodY);
        var visibleIndex = ItemIndexForCell(cx, cy, visibleCount, stride);
        var hash = HashCell(tileX, tileY);

        var scaleFactor = 0.85 + (hash & 0xFF) / 255.0 * 0.13;
        var clampedRatio = Math.Clamp(aspectRatio > 0 && double.IsFinite(aspectRatio) ? aspectRatio : 1.0, 0.45, 2.25);

        var maxW = cellWidth * scaleFactor;
        var maxH = cellHeight * scaleFactor;
        double photoW;
        double photoH;
        if (maxW / maxH > clampedRatio)
        {
            photoH = maxH;
            photoW = maxH * clampedRatio;
        }
        else
        {
            photoW = maxW;
            photoH = maxW / clampedRatio;
        }

        var jx = 0.18 + ((hash >> 8) & 0xFF) / 255.0 * 0.64;
        var jy = 0.18 + ((hash >> 16) & 0xFF) / 255.0 * 0.64;
        var cellLeft = cx * pitchX;
        var cellTop = cy * pitchY + ColumnStagger(cx, periodX, pitchY);
        var worldRect = new Rect(
            cellLeft + jx * (cellWidth - photoW),
            cellTop + jy * (cellHeight - photoH),
            photoW,
            photoH);
        var depth = 0.72 + ((hash >> 24) & 0xFF) / 255.0 * 0.56;
        return new MoodboardCellGeometry(new MoodboardCellKey(cx, cy), visibleIndex, worldRect, depth, clampedRatio);
    }

    /// <summary>Finds the infinite-grid cell showing <paramref name="visibleIndex"/> closest to the current viewport center.</summary>
    public static MoodboardCellKey FindNearestCell(
        int visibleIndex,
        int count,
        int stride,
        Vector panOffset,
        Size viewport,
        double cellWidth,
        double cellHeight,
        double gap)
    {
        if (count <= 0)
        {
            return new MoodboardCellKey(0, 0);
        }
        var pitchX = Math.Max(1, cellWidth + gap);
        var pitchY = Math.Max(1, cellHeight + gap);
        var worldCenterX = viewport.Width * 0.5 - panOffset.X;
        var worldCenterY = viewport.Height * 0.5 - panOffset.Y;
        var centerCx = (int)Math.Round(worldCenterX / pitchX);
        var centerCy = (int)Math.Round(worldCenterY / pitchY);
        var (periodX, _) = PeriodCells(count);

        var best = new MoodboardCellKey(centerCx, centerCy);
        var bestDistSq = double.PositiveInfinity;
        var searchRows = Math.Min(count, 12);
        for (var dy = -searchRows; dy <= searchRows; dy++)
        {
            var cy = centerCy + dy;
            var needX = Mod(visibleIndex - (long)stride * cy, count);
            var diff = Mod(needX - Mod(centerCx, count), count);
            var cxRight = centerCx + diff;
            var cxLeft = cxRight - count;

            Evaluate(cxRight, cy);
            Evaluate(cxLeft, cy);
        }
        return best;

        void Evaluate(int cx, int cy)
        {
            var midX = cx * pitchX + cellWidth * 0.5;
            var midY = cy * pitchY + ColumnStagger(cx, periodX, pitchY) + cellHeight * 0.5;
            var dx = midX - worldCenterX;
            var dy = midY - worldCenterY;
            var distSq = dx * dx + dy * dy;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = new MoodboardCellKey(cx, cy);
            }
        }
    }

    /// <summary>Centers the largest rectangle of proportions <paramref name="aspectRatio"/> inside <paramref name="bounds"/>.</summary>
    public static Rect FitInside(Rect bounds, double aspectRatio)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return bounds;
        }
        var ratio = Math.Clamp(aspectRatio > 0 && double.IsFinite(aspectRatio) ? aspectRatio : 1.0, 0.45, 2.25);
        double w;
        double h;
        if (bounds.Width / bounds.Height > ratio)
        {
            h = bounds.Height;
            w = h * ratio;
        }
        else
        {
            w = bounds.Width;
            h = w / ratio;
        }
        return new Rect(bounds.X + (bounds.Width - w) * 0.5, bounds.Y + (bounds.Height - h) * 0.5, w, h);
    }

    /// <summary>Deterministic avalanche hash of two periodic cell coordinates.</summary>
    private static uint HashCell(int x, int y)
    {
        unchecked
        {
            var h = (uint)x * 374761393u + (uint)y * 668265263u + 0x9E3779B9u;
            h = (h ^ (h >> 13)) * 1274126177u;
            return h ^ (h >> 16);
        }
    }
}
