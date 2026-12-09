using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>Resolved category metadata kept in declaration order so colors never depend on rank or visibility.</summary>
internal sealed class BeeswarmResolvedCategory
{
    public required string Key { get; init; }
    public required string Label { get; init; }
    public required Color? FixedColor { get; init; }
    public required int PaletteIndex { get; init; }
    public int TotalCount { get; set; }
    public int VisibleCount { get; set; }
    public bool IsHidden { get; set; }
}

/// <summary>One packed dot in a <see cref="BeeswarmPlacement"/>.</summary>
internal sealed class BeeswarmDotPlacement
{
    public required string StableKey { get; init; }
    public required BeeswarmItem Item { get; init; }
    public required double Value { get; init; }
    public required double X { get; init; }
    public double Y { get; set; }
    public double OffsetY { get; set; }
    public double Radius { get; set; }
    public required int CategoryIndex { get; init; }
    public required int RowIndex { get; init; }
    public int OrderIndex { get; set; }
}

/// <summary>One horizontal band of dots (a single ungrouped swarm or one group row).</summary>
internal sealed class BeeswarmRowPlacement
{
    public required string Key { get; init; }
    public required string Label { get; init; }
    public required int Index { get; init; }
    public required double Top { get; init; }
    public required double Bottom { get; init; }
    public required double CenterY { get; init; }
    public required int Count { get; init; }
    public required double Median { get; init; }
    public required int[] DotIndices { get; init; }
}

/// <summary>One x-axis tick mark and its mapped horizontal pixel coordinate.</summary>
internal readonly record struct BeeswarmTick(double Value, double X);

/// <summary>Summary statistics for a set of beeswarm items.</summary>
internal readonly record struct BeeswarmStats(int Count, double Sum, double Mean, double Median, double Min, double Max)
{
    public static readonly BeeswarmStats Empty = new(0, 0, double.NaN, double.NaN, double.NaN, double.NaN);
}

/// <summary>Inputs to <see cref="BeeswarmLayout.Arrange"/>.</summary>
internal readonly record struct BeeswarmLayoutOptions(
    double Width,
    double PlotTop,
    double PlotHeight,
    double MaxDotRadius,
    double MinDotRadius,
    double DotGap,
    double RowGap,
    double RowLabelWidth,
    bool CompactRowHeaders,
    string? MetricKey,
    BeeswarmScale Scale,
    string? GroupBy,
    IDictionary<string, IReadOnlyList<string>>? GroupOrder);

/// <summary>Deterministic, collision-free packed placement of a <see cref="Beeswarm"/> chart.</summary>
internal sealed class BeeswarmPlacement
{
    public required BeeswarmDotPlacement[] Dots { get; init; }
    public required BeeswarmRowPlacement[] Rows { get; init; }
    public required BeeswarmResolvedCategory[] Categories { get; init; }
    public required BeeswarmTick[] Ticks { get; init; }
    public required BeeswarmScale Scale { get; init; }
    public required double DomainMin { get; init; }
    public required double DomainMax { get; init; }
    public required double LogMin { get; init; }
    public required double LogMax { get; init; }
    public required double PlotLeft { get; init; }
    public required double PlotRight { get; init; }
    public required double PlotTop { get; init; }
    public required double PlotBottom { get; init; }
    public required double RowLabelWidth { get; init; }
    public required bool CompactRowHeaders { get; init; }
    public required double BaseRadius { get; init; }
    public required double EffectiveGap { get; init; }
    public required bool HasSizeEncoding { get; init; }
    public required BeeswarmStats Stats { get; init; }
    public required bool IsGrouped { get; init; }

    public bool IsEmpty => Dots.Length == 0;

    /// <summary>Maps a value in active metric units onto the horizontal pixel range [<see cref="PlotLeft"/>, <see cref="PlotRight"/>].</summary>
    public double ValueToX(double value)
    {
        var spanPx = PlotRight - PlotLeft;
        if (spanPx <= 0 || !double.IsFinite(value))
        {
            return PlotLeft;
        }
        if (Scale == BeeswarmScale.Log)
        {
            if (value <= 0)
            {
                return PlotLeft;
            }
            var logSpan = LogMax - LogMin;
            if (Math.Abs(logSpan) < 1e-12)
            {
                return PlotLeft + spanPx * 0.5;
            }
            var t = (Math.Log10(value) - LogMin) / logSpan;
            return PlotLeft + t * spanPx;
        }
        var span = DomainMax - DomainMin;
        if (Math.Abs(span) < 1e-12)
        {
            return PlotLeft + spanPx * 0.5;
        }
        return PlotLeft + (value - DomainMin) / span * spanPx;
    }

    /// <summary>Inverts a horizontal pixel coordinate back into active metric units.</summary>
    public double XToValue(double x)
    {
        var spanPx = PlotRight - PlotLeft;
        var t = spanPx > 1e-9 ? ChartsBMath.Clamp((x - PlotLeft) / spanPx, 0, 1) : 0;
        if (Scale == BeeswarmScale.Log)
        {
            return Math.Pow(10, LogMin + t * (LogMax - LogMin));
        }
        return DomainMin + t * (DomainMax - DomainMin);
    }

    /// <summary>Computes summary statistics for visible dots inside <paramref name="range"/>, or all visible dots when null.</summary>
    public BeeswarmStats ComputeStats(BeeswarmRange? range)
    {
        if (range is null)
        {
            return Stats;
        }
        if (Dots.Length == 0)
        {
            return BeeswarmStats.Empty;
        }
        var r = range.Value;
        var first = -1;
        var last = -1;
        var sum = 0.0;
        for (var i = 0; i < Dots.Length; i++)
        {
            var v = Dots[i].Value;
            if (v >= r.Start && v <= r.End)
            {
                if (first < 0)
                {
                    first = i;
                }
                last = i;
                sum += v;
            }
        }
        if (first < 0)
        {
            return BeeswarmStats.Empty;
        }
        var count = last - first + 1;
        var mid = first + count / 2;
        var median = (count & 1) == 1 ? Dots[mid].Value : (Dots[mid - 1].Value + Dots[mid].Value) * 0.5;
        return new BeeswarmStats(count, sum, sum / count, median, Dots[first].Value, Dots[last].Value);
    }

    /// <summary>Returns visible items falling inside <paramref name="range"/> in ascending value order.</summary>
    public List<BeeswarmItem> ItemsInRange(BeeswarmRange? range)
    {
        var result = new List<BeeswarmItem>();
        if (range is not { } r || Dots.Length == 0)
        {
            return result;
        }
        for (var i = 0; i < Dots.Length; i++)
        {
            var dot = Dots[i];
            if (dot.Value >= r.Start && dot.Value <= r.End)
            {
                result.Add(dot.Item);
            }
        }
        return result;
    }

    /// <summary>Returns all visible items in ascending value order.</summary>
    public List<BeeswarmItem> AllVisibleItems()
    {
        var result = new List<BeeswarmItem>(Dots.Length);
        for (var i = 0; i < Dots.Length; i++)
        {
            result.Add(Dots[i].Item);
        }
        return result;
    }
}

/// <summary>
/// Fast, deterministic, zero-overlap circle-packing layout for <see cref="Beeswarm"/>.
/// Dots keep their exact scaled x coordinate and pack symmetrically around each row's centerline,
/// shrinking responsively until the densest row fits its band.
/// </summary>
internal static class BeeswarmLayout
{
    private const double CompactRowHeaderHeight = 18;
    private const double EdgeMargin = 8;
    private const double BandVerticalPadding = 4;
    private const double TangentEpsilon = 1e-4;

    private static readonly double[] s_niceFactors = [1, 2, 2.5, 5, 10];
    private static readonly double[] s_logMultipliers = [1, 2, 5];

    private readonly struct BlockedInterval(double lo, double hi) : IComparable<BlockedInterval>
    {
        public readonly double Lo = lo;
        public readonly double Hi = hi;

        public int CompareTo(BlockedInterval other) => Lo.CompareTo(other.Lo);
    }

    private sealed class CandidateItem
    {
        public required string StableKey;
        public required BeeswarmItem Item;
        public required double Value;
        public required int CategoryIndex;
        public required int RowIndex;
        public required double SizeFactor;
    }

    /// <summary>Resolves categories, grouping rows, scale, ticks, and non-overlapping dot coordinates.</summary>
    public static BeeswarmPlacement Arrange(
        IReadOnlyList<BeeswarmItem> items,
        IReadOnlyList<BeeswarmCategory>? explicitCategories,
        IReadOnlySet<string> hiddenCategories,
        in BeeswarmLayoutOptions options)
    {
        var categories = ResolveCategories(items, explicitCategories, hiddenCategories, out var categoryLookup);

        // Determine whether grouping into multiple rows is active.
        var explicitGroupBy = options.GroupBy;
        var hasDirectGroup = false;
        if (explicitGroupBy is null)
        {
            for (var i = 0; i < items.Count; i++)
            {
                if (!string.IsNullOrEmpty(items[i].Group))
                {
                    hasDirectGroup = true;
                    break;
                }
            }
        }
        var isGrouped = !string.IsNullOrEmpty(explicitGroupBy) || (explicitGroupBy is null && hasDirectGroup);

        // Collect all items with finite, scale-valid metric values (for stable category counts and row ordering).
        var validEntries = new List<(string StableKey, BeeswarmItem Item, double Value, int CategoryIndex, string RowKey)>(items.Count);
        var seenIds = new Dictionary<string, int>(StringComparer.Ordinal);
        var rowAppearance = new List<string>();
        var rowSeen = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item is null)
            {
                continue;
            }
            var val = item.ValueOf(options.MetricKey);
            if (!double.IsFinite(val) || (options.Scale == BeeswarmScale.Log && val <= 0))
            {
                continue;
            }
            var catKey = item.Category ?? string.Empty;
            if (!categoryLookup.TryGetValue(catKey, out var catIndex))
            {
                catIndex = categories.Count;
                categoryLookup[catKey] = catIndex;
                categories.Add(new BeeswarmResolvedCategory
                {
                    Key = catKey,
                    Label = string.IsNullOrEmpty(catKey) ? "Other" : catKey,
                    FixedColor = null,
                    PaletteIndex = catIndex,
                    IsHidden = hiddenCategories.Contains(catKey)
                });
            }
            categories[catIndex].TotalCount++;

            var baseId = string.IsNullOrEmpty(item.Id) ? $"__item_{i}" : item.Id;
            if (seenIds.TryGetValue(baseId, out var dup))
            {
                dup++;
                seenIds[baseId] = dup;
                baseId = $"{baseId}#{dup}";
            }
            else
            {
                seenIds[baseId] = 1;
            }

            var rowKey = string.Empty;
            if (isGrouped)
            {
                rowKey = item.GroupOf(explicitGroupBy) ?? string.Empty;
                if (string.IsNullOrEmpty(rowKey))
                {
                    rowKey = "Other";
                }
                if (rowSeen.Add(rowKey))
                {
                    rowAppearance.Add(rowKey);
                }
            }

            validEntries.Add((baseId, item, val, catIndex, rowKey));
        }

        // Order rows per GroupOrder (unlisted values follow in order of appearance).
        var rowKeys = ResolveRowOrder(isGrouped, explicitGroupBy, options.GroupOrder, rowAppearance);
        var rowLookup = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < rowKeys.Count; i++)
        {
            rowLookup[rowKeys[i]] = i;
        }

        // Filter out hidden categories and inspect optional Size encoding.
        var minSize = double.PositiveInfinity;
        var maxSize = double.NegativeInfinity;
        var hasSize = false;
        for (var i = 0; i < validEntries.Count; i++)
        {
            var entry = validEntries[i];
            if (categories[entry.CategoryIndex].IsHidden)
            {
                continue;
            }
            categories[entry.CategoryIndex].VisibleCount++;
            if (entry.Item.Size is { } sz && double.IsFinite(sz) && sz > 0)
            {
                hasSize = true;
                if (sz < minSize)
                {
                    minSize = sz;
                }
                if (sz > maxSize)
                {
                    maxSize = sz;
                }
            }
        }

        var visibleCandidates = new List<CandidateItem>(validEntries.Count);
        var sizeSpan = maxSize - minSize;
        for (var i = 0; i < validEntries.Count; i++)
        {
            var entry = validEntries[i];
            if (categories[entry.CategoryIndex].IsHidden)
            {
                continue;
            }
            var factor = 1.0;
            if (hasSize && entry.Item.Size is { } sz && double.IsFinite(sz) && sz > 0)
            {
                var norm = sizeSpan > 1e-12 ? (sz - minSize) / sizeSpan : 0.5;
                // Area scales linearly with Size -> radius scales with sqrt.
                factor = 0.6 + 0.8 * Math.Sqrt(ChartsBMath.Clamp(norm, 0, 1));
            }
            var rowIndex = isGrouped ? rowLookup[entry.RowKey] : 0;
            visibleCandidates.Add(new CandidateItem
            {
                StableKey = entry.StableKey,
                Item = entry.Item,
                Value = entry.Value,
                CategoryIndex = entry.CategoryIndex,
                RowIndex = rowIndex,
                SizeFactor = factor
            });
        }

        // Sort visible candidates globally in ascending value order (with deterministic tie-breakers).
        visibleCandidates.Sort(static (a, b) =>
        {
            var cmp = a.Value.CompareTo(b.Value);
            if (cmp != 0)
            {
                return cmp;
            }
            cmp = a.RowIndex.CompareTo(b.RowIndex);
            if (cmp != 0)
            {
                return cmp;
            }
            return string.CompareOrdinal(a.StableKey, b.StableKey);
        });

        var rowLabelWidth = isGrouped && !options.CompactRowHeaders ? options.RowLabelWidth : 0;
        var plotTop = options.PlotTop;
        var plotHeight = Math.Max(40, options.PlotHeight);
        var plotBottom = plotTop + plotHeight;
        var maxRadius = Math.Max(options.MinDotRadius, options.MaxDotRadius);
        var minRadius = Math.Max(0.8, Math.Min(options.MinDotRadius, maxRadius));
        var edgePad = Math.Max(EdgeMargin, maxRadius * (hasSize ? 1.45 : 1.0) + 2);
        var plotLeft = rowLabelWidth + edgePad;
        var plotRight = Math.Max(plotLeft + 24, options.Width - edgePad);
        var plotWidth = Math.Max(1, plotRight - plotLeft);

        // Compute scale domain and nice ticks.
        ComputeScaleAndTicks(
            visibleCandidates,
            options.Scale,
            plotLeft,
            plotRight,
            out var domainMin,
            out var domainMax,
            out var logMin,
            out var logMax,
            out var ticks);

        // Compute vertical row bands.
        var rowCount = Math.Max(1, rowKeys.Count);
        var rowGap = rowCount > 1 ? options.RowGap : 0;
        var bandHeight = Math.Max(20, (plotHeight - rowGap * (rowCount - 1)) / rowCount);
        var compactHeaderReserve = isGrouped && options.CompactRowHeaders ? CompactRowHeaderHeight : 0;
        var usableBandHeight = Math.Max(12, bandHeight - compactHeaderReserve - BandVerticalPadding * 2);
        var maxHalfBand = usableBandHeight * 0.5;

        // Build per-row index lists.
        var rowBuckets = new List<int>[rowCount];
        for (var r = 0; r < rowCount; r++)
        {
            rowBuckets[r] = new List<int>();
        }
        var dots = new BeeswarmDotPlacement[visibleCandidates.Count];
        for (var i = 0; i < visibleCandidates.Count; i++)
        {
            var c = visibleCandidates[i];
            var x = MapValue(c.Value, options.Scale, domainMin, domainMax, logMin, logMax, plotLeft, plotRight);
            dots[i] = new BeeswarmDotPlacement
            {
                StableKey = c.StableKey,
                Item = c.Item,
                Value = c.Value,
                X = x,
                CategoryIndex = c.CategoryIndex,
                RowIndex = c.RowIndex,
                OrderIndex = i
            };
            rowBuckets[c.RowIndex].Add(i);
        }

        // Choose width-responsive base radius, then shrink iteratively until the densest row fits its band.
        var widthFactor = ChartsBMath.Clamp(plotWidth / 480.0, 0.55, 1.0);
        var baseRadius = Math.Max(minRadius, maxRadius * widthFactor);
        var effectiveGap = options.DotGap;

        if (dots.Length > 0)
        {
            // Pre-sort each row's dot order once (X, SizeFactor, StableKey never change across radius iterations).
            var sortedRowOrders = new int[rowCount][];
            var dotComparer = Comparer<int>.Create((ia, ib) =>
            {
                var cmp = dots[ia].X.CompareTo(dots[ib].X);
                if (cmp != 0)
                {
                    return cmp;
                }
                cmp = visibleCandidates[ib].SizeFactor.CompareTo(visibleCandidates[ia].SizeFactor);
                if (cmp != 0)
                {
                    return cmp;
                }
                return string.CompareOrdinal(dots[ia].StableKey, dots[ib].StableKey);
            });
            for (var r = 0; r < rowCount; r++)
            {
                var bucket = rowBuckets[r];
                var order = new int[bucket.Count];
                for (var i = 0; i < bucket.Count; i++)
                {
                    order[i] = bucket[i];
                }
                if (order.Length > 1)
                {
                    Array.Sort(order, dotComparer);
                }
                sortedRowOrders[r] = order;
            }

            var blockedIntervals = new BlockedInterval[dots.Length];
            var placedX = new double[dots.Length];
            var placedY = new double[dots.Length];
            var placedR = new double[dots.Length];

            for (var attempt = 0; attempt < 8; attempt++)
            {
                effectiveGap = Math.Max(0.5, options.DotGap * (baseRadius / Math.Max(1, maxRadius)));
                var peakExtent = 0.0;

                for (var r = 0; r < rowCount; r++)
                {
                    var order = sortedRowOrders[r];
                    if (order.Length == 0)
                    {
                        continue;
                    }
                    var rowPeak = PackRow(
                        dots,
                        visibleCandidates,
                        order,
                        baseRadius,
                        minRadius,
                        effectiveGap,
                        placedX,
                        placedY,
                        placedR,
                        blockedIntervals);
                    if (rowPeak > peakExtent)
                    {
                        peakExtent = rowPeak;
                    }
                }

                if (peakExtent <= maxHalfBand + 0.5 || baseRadius <= minRadius + 1e-3)
                {
                    break;
                }

                var ratio = ChartsBMath.Clamp(maxHalfBand / Math.Max(1e-6, peakExtent) * 0.94, 0.45, 0.9);
                baseRadius = Math.Max(minRadius, baseRadius * ratio);
            }
        }

        // Convert row-local offsets into absolute Y coordinates and compute per-row summaries.
        var rows = new BeeswarmRowPlacement[rowCount];
        for (var r = 0; r < rowCount; r++)
        {
            var top = plotTop + r * (bandHeight + rowGap);
            var bottom = top + bandHeight;
            var centerY = top + compactHeaderReserve + (bandHeight - compactHeaderReserve) * 0.5;
            var bucket = rowBuckets[r];
            var dotIndices = bucket.ToArray();
            for (var j = 0; j < dotIndices.Length; j++)
            {
                var dot = dots[dotIndices[j]];
                dot.Y = centerY + dot.OffsetY;
            }
            var rowMedian = double.NaN;
            if (dotIndices.Length > 0)
            {
                var mid = dotIndices.Length / 2;
                rowMedian = (dotIndices.Length & 1) == 1
                    ? dots[dotIndices[mid]].Value
                    : (dots[dotIndices[mid - 1]].Value + dots[dotIndices[mid]].Value) * 0.5;
            }
            rows[r] = new BeeswarmRowPlacement
            {
                Key = rowKeys[r],
                Label = isGrouped ? rowKeys[r] : string.Empty,
                Index = r,
                Top = top,
                Bottom = bottom,
                CenterY = centerY,
                Count = dotIndices.Length,
                Median = rowMedian,
                DotIndices = dotIndices
            };
        }

        // Overall visible statistics (dots are already sorted ascending by Value).
        var stats = BeeswarmStats.Empty;
        if (dots.Length > 0)
        {
            var sum = 0.0;
            for (var i = 0; i < dots.Length; i++)
            {
                sum += dots[i].Value;
            }
            var mid = dots.Length / 2;
            var median = (dots.Length & 1) == 1
                ? dots[mid].Value
                : (dots[mid - 1].Value + dots[mid].Value) * 0.5;
            stats = new BeeswarmStats(dots.Length, sum, sum / dots.Length, median, dots[0].Value, dots[^1].Value);
        }

        return new BeeswarmPlacement
        {
            Dots = dots,
            Rows = rows,
            Categories = categories.ToArray(),
            Ticks = ticks,
            Scale = options.Scale,
            DomainMin = domainMin,
            DomainMax = domainMax,
            LogMin = logMin,
            LogMax = logMax,
            PlotLeft = plotLeft,
            PlotRight = plotRight,
            PlotTop = plotTop,
            PlotBottom = plotBottom,
            RowLabelWidth = rowLabelWidth,
            CompactRowHeaders = isGrouped && options.CompactRowHeaders,
            BaseRadius = baseRadius,
            EffectiveGap = effectiveGap,
            HasSizeEncoding = hasSize,
            Stats = stats,
            IsGrouped = isGrouped
        };
    }

    private static List<BeeswarmResolvedCategory> ResolveCategories(
        IReadOnlyList<BeeswarmItem> items,
        IReadOnlyList<BeeswarmCategory>? explicitCategories,
        IReadOnlySet<string> hiddenCategories,
        out Dictionary<string, int> lookup)
    {
        var result = new List<BeeswarmResolvedCategory>();
        lookup = new Dictionary<string, int>(StringComparer.Ordinal);
        if (explicitCategories is not null)
        {
            for (var i = 0; i < explicitCategories.Count; i++)
            {
                var cat = explicitCategories[i];
                if (cat is null || lookup.ContainsKey(cat.Key))
                {
                    continue;
                }
                var index = result.Count;
                lookup[cat.Key] = index;
                result.Add(new BeeswarmResolvedCategory
                {
                    Key = cat.Key,
                    Label = string.IsNullOrEmpty(cat.Label) ? cat.Key : cat.Label,
                    FixedColor = cat.Color,
                    PaletteIndex = index,
                    IsHidden = hiddenCategories.Contains(cat.Key)
                });
            }
        }
        // Infer any unlisted categories in order of appearance across items so color identity stays stable.
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item is null)
            {
                continue;
            }
            var key = item.Category ?? string.Empty;
            if (lookup.ContainsKey(key))
            {
                continue;
            }
            var index = result.Count;
            lookup[key] = index;
            result.Add(new BeeswarmResolvedCategory
            {
                Key = key,
                Label = string.IsNullOrEmpty(key) ? "Other" : key,
                FixedColor = null,
                PaletteIndex = index,
                IsHidden = hiddenCategories.Contains(key)
            });
        }
        return result;
    }

    private static List<string> ResolveRowOrder(
        bool isGrouped,
        string? groupBy,
        IDictionary<string, IReadOnlyList<string>>? groupOrder,
        List<string> appeared)
    {
        if (!isGrouped)
        {
            return [string.Empty];
        }
        if (appeared.Count == 0)
        {
            return [string.Empty];
        }
        var appearedSet = new HashSet<string>(appeared, StringComparer.Ordinal);
        var ordered = new List<string>(appeared.Count);
        var added = new HashSet<string>(StringComparer.Ordinal);
        if (!string.IsNullOrEmpty(groupBy) && groupOrder is not null && groupOrder.TryGetValue(groupBy, out var preferred) && preferred is not null)
        {
            for (var i = 0; i < preferred.Count; i++)
            {
                var name = preferred[i];
                if (!string.IsNullOrEmpty(name) && appearedSet.Contains(name) && added.Add(name))
                {
                    ordered.Add(name);
                }
            }
        }
        for (var i = 0; i < appeared.Count; i++)
        {
            var name = appeared[i];
            if (added.Add(name))
            {
                ordered.Add(name);
            }
        }
        return ordered;
    }

    /// <summary>
    /// Exact circle-circle non-overlapping packing for one row.
    /// Every dot keeps its exact X coordinate and takes the valid Y closest to 0 with symmetric tie-breaking.
    /// Uses 1D vertical forbidden-interval merging per dot (O(K log K) instead of O(K^2)).
    /// </summary>
    private static double PackRow(
        BeeswarmDotPlacement[] dots,
        List<CandidateItem> candidates,
        int[] order,
        double baseRadius,
        double minRadius,
        double pad,
        double[] placedX,
        double[] placedY,
        double[] placedR,
        BlockedInterval[] intervals)
    {
        const double MergeTolerance = TangentEpsilon + 1e-9;
        var count = order.Length;
        var maxPlacedRadius = 0.0;
        var balance = 0;
        var peakExtent = 0.0;

        for (var i = 0; i < count; i++)
        {
            var dotIndex = order[i];
            var x = dots[dotIndex].X;
            var r = Math.Max(minRadius, baseRadius * candidates[dotIndex].SizeFactor);

            // Scan backwards only through previously placed dots within one diameter of x,
            // projecting each horizontally overlapping circle onto its forbidden vertical interval.
            var intervalCount = 0;
            var zeroBlocked = false;
            var cutoff = r + maxPlacedRadius + pad;
            for (var j = i - 1; j >= 0; j--)
            {
                var dx = x - placedX[j];
                if (dx >= cutoff)
                {
                    break;
                }
                var minDist = r + placedR[j] + pad;
                if (dx < minDist)
                {
                    var dySq = minDist * minDist - dx * dx;
                    var halfSpan = dySq > 0 ? Math.Sqrt(dySq) : 0;
                    var py = placedY[j];
                    var lo = py - halfSpan;
                    var hi = py + halfSpan;
                    intervals[intervalCount++] = new BlockedInterval(lo, hi);
                    if (lo < 0.0 && hi > 0.0)
                    {
                        zeroBlocked = true;
                    }
                }
            }

            var chosenY = 0.0;
            if (zeroBlocked)
            {
                // Sort forbidden intervals by lower bound (insertion sort for tiny K, Array.Sort otherwise).
                if (intervalCount <= 16)
                {
                    for (var a = 1; a < intervalCount; a++)
                    {
                        var key = intervals[a];
                        var b = a - 1;
                        while (b >= 0 && intervals[b].Lo > key.Lo)
                        {
                            intervals[b + 1] = intervals[b];
                            b--;
                        }
                        intervals[b + 1] = key;
                    }
                }
                else
                {
                    Array.Sort(intervals, 0, intervalCount);
                }

                // Merge overlapping/touching forbidden intervals on the fly to locate the merged block covering 0.
                var blockLo = intervals[0].Lo;
                var blockHi = intervals[0].Hi;
                for (var n = 1; n < intervalCount; n++)
                {
                    var iv = intervals[n];
                    if (iv.Lo <= blockHi + MergeTolerance)
                    {
                        if (iv.Hi > blockHi)
                        {
                            blockHi = iv.Hi;
                        }
                    }
                    else
                    {
                        if (blockLo <= 0.0 && blockHi >= 0.0)
                        {
                            break;
                        }
                        blockLo = iv.Lo;
                        blockHi = iv.Hi;
                    }
                }

                var candNeg = blockLo - TangentEpsilon;
                var candPos = blockHi + TangentEpsilon;
                var absNeg = -candNeg;
                var absPos = candPos;
                if (absNeg < absPos - 1e-3)
                {
                    chosenY = candNeg;
                }
                else if (absPos < absNeg - 1e-3)
                {
                    chosenY = candPos;
                }
                else
                {
                    var preferNegative = balance > 0 || (balance == 0 && (i & 1) == 0);
                    chosenY = preferNegative ? candNeg : candPos;
                }
            }

            placedX[i] = x;
            placedY[i] = chosenY;
            placedR[i] = r;
            if (r > maxPlacedRadius)
            {
                maxPlacedRadius = r;
            }
            if (chosenY > TangentEpsilon)
            {
                balance++;
            }
            else if (chosenY < -TangentEpsilon)
            {
                balance--;
            }

            dots[dotIndex].OffsetY = chosenY;
            dots[dotIndex].Radius = r;
            var extent = Math.Abs(chosenY) + r;
            if (extent > peakExtent)
            {
                peakExtent = extent;
            }
        }

        return peakExtent;
    }

    private static double MapValue(
        double value,
        BeeswarmScale scale,
        double domainMin,
        double domainMax,
        double logMin,
        double logMax,
        double plotLeft,
        double plotRight)
    {
        var spanPx = plotRight - plotLeft;
        if (scale == BeeswarmScale.Log)
        {
            var logSpan = logMax - logMin;
            return Math.Abs(logSpan) < 1e-12
                ? plotLeft + spanPx * 0.5
                : plotLeft + (Math.Log10(value) - logMin) / logSpan * spanPx;
        }
        var span = domainMax - domainMin;
        return Math.Abs(span) < 1e-12
            ? plotLeft + spanPx * 0.5
            : plotLeft + (value - domainMin) / span * spanPx;
    }

    private static void ComputeScaleAndTicks(
        List<CandidateItem> visible,
        BeeswarmScale scale,
        double plotLeft,
        double plotRight,
        out double domainMin,
        out double domainMax,
        out double logMin,
        out double logMax,
        out BeeswarmTick[] ticks)
    {
        var plotWidth = Math.Max(1, plotRight - plotLeft);
        var desiredTicks = Math.Clamp((int)Math.Floor(plotWidth / 88.0), 3, 7);

        if (visible.Count == 0)
        {
            domainMin = scale == BeeswarmScale.Log ? 1 : 0;
            domainMax = 100;
            logMin = 0;
            logMax = 2;
            ticks = [];
            return;
        }

        var dataMin = visible[0].Value;
        var dataMax = visible[^1].Value;

        if (scale == BeeswarmScale.Log)
        {
            var lo = Math.Log10(dataMin);
            var hi = Math.Log10(dataMax);
            if (hi - lo < 1e-6)
            {
                lo -= 0.5;
                hi += 0.5;
            }
            else
            {
                var margin = (hi - lo) * 0.03;
                lo -= margin;
                hi += margin;
            }
            logMin = lo;
            logMax = hi;
            domainMin = Math.Pow(10, lo);
            domainMax = Math.Pow(10, hi);
            ticks = BuildLogTicks(lo, hi, plotLeft, plotRight, desiredTicks);
            return;
        }

        logMin = 0;
        logMax = 1;
        if (Math.Abs(dataMax - dataMin) < 1e-12)
        {
            var pad = Math.Abs(dataMin) > 1e-6 ? Math.Abs(dataMin) * 0.1 : 1.0;
            dataMin -= pad;
            dataMax += pad;
        }

        var rawSpan = dataMax - dataMin;
        var targetSteps = Math.Max(2, desiredTicks - 1);
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(rawSpan / targetSteps)));
        var step = rawSpan / targetSteps;
        var niceMin = dataMin;
        var niceMax = dataMax;
        for (var i = 0; i < s_niceFactors.Length; i++)
        {
            var candidateStep = s_niceFactors[i] * magnitude;
            var lo = Math.Floor(dataMin / candidateStep) * candidateStep;
            var hi = Math.Ceiling(dataMax / candidateStep) * candidateStep;
            var steps = (hi - lo) / candidateStep;
            if (steps <= targetSteps + 2 + 1e-9)
            {
                step = candidateStep;
                niceMin = ChartTicks.Clean(lo);
                niceMax = ChartTicks.Clean(hi);
                break;
            }
        }

        domainMin = niceMin;
        domainMax = niceMax;
        var tickCount = Math.Clamp((int)Math.Round((domainMax - domainMin) / Math.Max(1e-12, step)) + 1, 2, 10);
        var list = new List<BeeswarmTick>(tickCount);
        for (var i = 0; i < tickCount; i++)
        {
            var v = ChartTicks.Clean(domainMin + i * step);
            if (v > domainMax + step * 0.001)
            {
                break;
            }
            var x = MapValue(v, BeeswarmScale.Linear, domainMin, domainMax, 0, 1, plotLeft, plotRight);
            list.Add(new BeeswarmTick(v, x));
        }
        ticks = list.ToArray();
    }

    private static BeeswarmTick[] BuildLogTicks(double logMin, double logMax, double plotLeft, double plotRight, int desiredTicks)
    {
        var minDecade = (int)Math.Floor(logMin);
        var maxDecade = (int)Math.Ceiling(logMax);
        var decadeCount = Math.Max(1, maxDecade - minDecade);
        var values = new List<double>();

        if (decadeCount <= desiredTicks)
        {
            // Powers of 10 first; if sparse, enrich with 1-2-5 cadence.
            for (var d = minDecade; d <= maxDecade; d++)
            {
                var v = Math.Pow(10, d);
                var lv = (double)d;
                if (lv >= logMin - 1e-9 && lv <= logMax + 1e-9)
                {
                    values.Add(v);
                }
            }
            if (values.Count < Math.Min(4, desiredTicks))
            {
                values.Clear();
                for (var d = minDecade; d <= maxDecade; d++)
                {
                    var p10 = Math.Pow(10, d);
                    for (var m = 0; m < s_logMultipliers.Length; m++)
                    {
                        var v = ChartTicks.Clean(s_logMultipliers[m] * p10);
                        var lv = Math.Log10(v);
                        if (lv >= logMin - 1e-9 && lv <= logMax + 1e-9)
                        {
                            values.Add(v);
                        }
                    }
                }
            }
        }
        else
        {
            var stride = Math.Max(1, (int)Math.Ceiling((double)decadeCount / Math.Max(2, desiredTicks - 1)));
            for (var d = minDecade; d <= maxDecade; d += stride)
            {
                var lv = (double)d;
                if (lv >= logMin - 1e-9 && lv <= logMax + 1e-9)
                {
                    values.Add(Math.Pow(10, d));
                }
            }
        }

        if (values.Count < 2)
        {
            values.Clear();
            var steps = Math.Max(2, Math.Min(4, desiredTicks));
            for (var i = 0; i < steps; i++)
            {
                var lv = logMin + (logMax - logMin) * i / (steps - 1);
                values.Add(ChartTicks.Clean(Math.Pow(10, lv)));
            }
        }

        // Filter out ticks closer than 48px so labels stay legible.
        var filtered = new List<BeeswarmTick>(values.Count);
        var lastX = double.NegativeInfinity;
        for (var i = 0; i < values.Count; i++)
        {
            var v = values[i];
            var x = MapValue(v, BeeswarmScale.Log, 0, 1, logMin, logMax, plotLeft, plotRight);
            if (x - lastX >= 48 || filtered.Count == 0)
            {
                filtered.Add(new BeeswarmTick(v, x));
                lastX = x;
            }
        }
        return filtered.ToArray();
    }
}
