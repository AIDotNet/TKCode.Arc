using System.Text;
using Avalonia;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>A resolved group on the outer ring of a <see cref="ChordDiagram"/>.</summary>
internal sealed class ChordModelGroup
{
    public required int Index { get; init; }
    public required string Id { get; init; }
    public required string Label { get; init; }
    public required ChordGroup Source { get; init; }
    public string? CategoryId { get; init; }
    public int CategoryIndex { get; init; } = -1;

    /// <summary>Total outbound flow (row sum of the matrix, excluding the diagonal).</summary>
    public double Sent { get; init; }

    /// <summary>Total inbound flow (column sum of the matrix, excluding the diagonal).</summary>
    public double Received { get; init; }

    /// <summary>Share of all flows that leave this group (0 to 1).</summary>
    public double SentShare { get; init; }

    /// <summary>Share of all flows that arrive at this group (0 to 1).</summary>
    public double ReceivedShare { get; init; }

    /// <summary>Start angle in clockwise radians from 12 o'clock.</summary>
    public double StartAngle { get; init; }

    /// <summary>End angle in clockwise radians from 12 o'clock.</summary>
    public double EndAngle { get; init; }

    /// <summary>Midpoint angle in clockwise radians from 12 o'clock.</summary>
    public double MidAngle => (StartAngle + EndAngle) * 0.5;

    /// <summary>Angular width of the arc in radians.</summary>
    public double SweepAngle => Math.Max(0, EndAngle - StartAngle);

    /// <summary>Connected ribbon indices ordered largest total flow first, then outbound descending, then partner index.</summary>
    public int[] RibbonIndices { get; init; } = [];
}

/// <summary>A resolved category entry for series coloring and the category legend.</summary>
internal sealed class ChordModelCategory
{
    public required int Index { get; init; }
    public required string Id { get; init; }
    public required string Label { get; init; }
}

/// <summary>One bilateral chord ribbon connecting an unordered pair of groups (<see cref="GroupA"/> &lt; <see cref="GroupB"/>).</summary>
internal sealed class ChordModelRibbon
{
    public required int Index { get; init; }

    /// <summary>Order-independent canonical pair key for matching across datasets.</summary>
    public required string Key { get; init; }

    public required int GroupA { get; init; }
    public required int GroupB { get; init; }
    public required string GroupAId { get; init; }
    public required string GroupBId { get; init; }

    /// <summary>Directed flow from <see cref="GroupA"/> to <see cref="GroupB"/>.</summary>
    public double ValueAB { get; init; }

    /// <summary>Directed flow from <see cref="GroupB"/> to <see cref="GroupA"/>.</summary>
    public double ValueBA { get; init; }

    /// <summary>Combined bidirectional flow carried by this ribbon.</summary>
    public double Total => ValueAB + ValueBA;

    /// <summary>Index of the group sending the larger share (ties favor <see cref="GroupA"/>).</summary>
    public int DominantGroup => ValueAB >= ValueBA ? GroupA : GroupB;

    /// <summary>Sub-arc start on <see cref="GroupA"/> in clockwise radians from 12 o'clock.</summary>
    public double SourceStartAngle { get; init; }

    /// <summary>Sub-arc end on <see cref="GroupA"/> in clockwise radians from 12 o'clock.</summary>
    public double SourceEndAngle { get; init; }

    /// <summary>Sub-arc start on <see cref="GroupB"/> in clockwise radians from 12 o'clock.</summary>
    public double TargetStartAngle { get; init; }

    /// <summary>Sub-arc end on <see cref="GroupB"/> in clockwise radians from 12 o'clock.</summary>
    public double TargetEndAngle { get; init; }

    public bool Connects(int groupIndex) => GroupA == groupIndex || GroupB == groupIndex;

    public int Other(int groupIndex) => GroupA == groupIndex ? GroupB : GroupA;

    public double OutboundFrom(int groupIndex) => GroupA == groupIndex ? ValueAB : ValueBA;

    public double InboundTo(int groupIndex) => GroupA == groupIndex ? ValueBA : ValueAB;
}

/// <summary>
/// Pure, deterministic chord matrix layout: computes outer arc spans from outbound totals, non-crossing bilateral
/// ribbon sub-arcs, stable pair keys for morphing across datasets, ribbon geometries, and zero-allocation hit testing.
/// </summary>
internal sealed class ChordLayoutModel
{
    public const double Tau = Math.PI * 2;
    public const int ArcSlots = 3;
    public const int RibbonSlots = 5;

    private ChordLayoutModel(
        List<ChordModelGroup> groups,
        List<ChordModelCategory> categories,
        List<ChordModelRibbon> ribbons,
        Dictionary<string, int> groupById,
        Dictionary<string, int> ribbonByKey,
        double total,
        bool hasCategories,
        double[,] flows)
    {
        Groups = groups;
        Categories = categories;
        Ribbons = ribbons;
        GroupById = groupById;
        RibbonByKey = ribbonByKey;
        Total = total;
        HasCategories = hasCategories;
        Flows = flows;
    }

    public IReadOnlyList<ChordModelGroup> Groups { get; }
    public IReadOnlyList<ChordModelCategory> Categories { get; }
    public IReadOnlyList<ChordModelRibbon> Ribbons { get; }
    public Dictionary<string, int> GroupById { get; }
    public Dictionary<string, int> RibbonByKey { get; }
    public double Total { get; }
    public bool HasCategories { get; }
    public double[,] Flows { get; }

    public bool IsEmpty => Ribbons.Count == 0 || Total <= 0;

    public static string CanonicalKey(string idA, string idB)
        => string.CompareOrdinal(idA, idB) <= 0 ? idA + "\u0001" + idB : idB + "\u0001" + idA;

    /// <summary>Builds a complete chord layout from groups, a flow matrix, optional categories, and pad angle.</summary>
    public static ChordLayoutModel Build(
        IEnumerable<ChordGroup>? groups,
        IReadOnlyList<IReadOnlyList<double>>? matrix,
        IEnumerable<ChordCategory>? categories,
        double padAngle)
    {
        var rawGroups = new List<ChordGroup>();
        var groupById = new Dictionary<string, int>(StringComparer.Ordinal);
        if (groups is not null)
        {
            foreach (var group in groups)
            {
                if (group is null || string.IsNullOrEmpty(group.Id) || groupById.ContainsKey(group.Id))
                {
                    continue;
                }
                groupById[group.Id] = rawGroups.Count;
                rawGroups.Add(group);
            }
        }

        var resolvedCategories = new List<ChordModelCategory>();
        var categoryById = new Dictionary<string, int>(StringComparer.Ordinal);
        if (categories is not null)
        {
            foreach (var category in categories)
            {
                if (category is null || string.IsNullOrEmpty(category.Id) || categoryById.ContainsKey(category.Id))
                {
                    continue;
                }
                categoryById[category.Id] = resolvedCategories.Count;
                resolvedCategories.Add(new ChordModelCategory
                {
                    Index = resolvedCategories.Count,
                    Id = category.Id,
                    Label = string.IsNullOrEmpty(category.Label) ? category.Id : category.Label
                });
            }
        }

        var hasCategories = resolvedCategories.Count > 0;
        foreach (var group in rawGroups)
        {
            if (string.IsNullOrEmpty(group.Category))
            {
                continue;
            }
            hasCategories = true;
            if (!categoryById.ContainsKey(group.Category))
            {
                categoryById[group.Category] = resolvedCategories.Count;
                resolvedCategories.Add(new ChordModelCategory
                {
                    Index = resolvedCategories.Count,
                    Id = group.Category,
                    Label = group.Category
                });
            }
        }

        var n = rawGroups.Count;
        var flows = new double[n, n];
        var sent = new double[n];
        var received = new double[n];
        var total = 0.0;

        if (n > 0 && matrix is not null)
        {
            var rowLimit = Math.Min(n, matrix.Count);
            for (var i = 0; i < rowLimit; i++)
            {
                var row = matrix[i];
                if (row is null)
                {
                    continue;
                }
                var colLimit = Math.Min(n, row.Count);
                for (var j = 0; j < colLimit; j++)
                {
                    if (i == j)
                    {
                        continue;
                    }
                    var value = row[j];
                    if (double.IsFinite(value) && value > 0)
                    {
                        flows[i, j] = value;
                        sent[i] += value;
                        received[j] += value;
                        total += value;
                    }
                }
            }
        }

        if (n == 0 || total <= 0)
        {
            var emptyGroups = new List<ChordModelGroup>(n);
            for (var i = 0; i < n; i++)
            {
                var g = rawGroups[i];
                var catIndex = !string.IsNullOrEmpty(g.Category) && categoryById.TryGetValue(g.Category, out var ci) ? ci : -1;
                emptyGroups.Add(new ChordModelGroup
                {
                    Index = i,
                    Id = g.Id,
                    Label = string.IsNullOrEmpty(g.Label) ? g.Id : g.Label,
                    Source = g,
                    CategoryId = g.Category,
                    CategoryIndex = catIndex
                });
            }
            return new ChordLayoutModel(emptyGroups, resolvedCategories, [], groupById, new Dictionary<string, int>(StringComparer.Ordinal), 0, hasCategories, flows);
        }

        var activeCount = 0;
        for (var i = 0; i < n; i++)
        {
            if (sent[i] > 0 || received[i] > 0)
            {
                activeCount++;
            }
        }

        var effectivePad = activeCount <= 1
            ? 0
            : Math.Min(Math.Max(0, double.IsFinite(padAngle) ? padAngle : 0), Tau * 0.35 / activeCount);
        var availableAngle = Tau - effectivePad * activeCount;
        var scale = availableAngle / total;

        var startAngle = new double[n];
        var endAngle = new double[n];
        var cursor = effectivePad * 0.5;
        for (var i = 0; i < n; i++)
        {
            if (sent[i] <= 0 && received[i] <= 0)
            {
                startAngle[i] = cursor;
                endAngle[i] = cursor;
                continue;
            }
            startAngle[i] = cursor;
            endAngle[i] = cursor + sent[i] * scale;
            cursor = endAngle[i] + effectivePad;
        }

        // Order each group's outbound sub-arcs in reverse-cyclic order so ribbons sharing a group never cross.
        var subStart = new double[n, n];
        var subEnd = new double[n, n];
        for (var i = 0; i < n; i++)
        {
            var subCursor = startAngle[i];
            for (var step = 1; step < n; step++)
            {
                var j = (i - step + n) % n;
                var span = flows[i, j] * scale;
                subStart[i, j] = subCursor;
                subEnd[i, j] = subCursor + span;
                subCursor += span;
            }
        }

        var ribbons = new List<ChordModelRibbon>();
        var ribbonByKey = new Dictionary<string, int>(StringComparer.Ordinal);
        var perGroupRibbons = new List<int>[n];
        for (var i = 0; i < n; i++)
        {
            perGroupRibbons[i] = new List<int>();
        }

        for (var a = 0; a < n; a++)
        {
            for (var b = a + 1; b < n; b++)
            {
                var ab = flows[a, b];
                var ba = flows[b, a];
                if (ab <= 0 && ba <= 0)
                {
                    continue;
                }
                var index = ribbons.Count;
                var idA = rawGroups[a].Id;
                var idB = rawGroups[b].Id;
                var key = CanonicalKey(idA, idB);
                var ribbon = new ChordModelRibbon
                {
                    Index = index,
                    Key = key,
                    GroupA = a,
                    GroupB = b,
                    GroupAId = idA,
                    GroupBId = idB,
                    ValueAB = ab,
                    ValueBA = ba,
                    SourceStartAngle = subStart[a, b],
                    SourceEndAngle = subEnd[a, b],
                    TargetStartAngle = subStart[b, a],
                    TargetEndAngle = subEnd[b, a]
                };
                ribbons.Add(ribbon);
                ribbonByKey[key] = index;
                perGroupRibbons[a].Add(index);
                perGroupRibbons[b].Add(index);
            }
        }

        var resolvedGroups = new List<ChordModelGroup>(n);
        for (var i = 0; i < n; i++)
        {
            var g = rawGroups[i];
            var catIndex = !string.IsNullOrEmpty(g.Category) && categoryById.TryGetValue(g.Category, out var ci) ? ci : -1;
            var groupIdx = i;
            perGroupRibbons[i].Sort((left, right) =>
            {
                var rl = ribbons[left];
                var rr = ribbons[right];
                var cmp = rr.Total.CompareTo(rl.Total);
                if (cmp != 0)
                {
                    return cmp;
                }
                cmp = rr.OutboundFrom(groupIdx).CompareTo(rl.OutboundFrom(groupIdx));
                if (cmp != 0)
                {
                    return cmp;
                }
                return rl.Other(groupIdx).CompareTo(rr.Other(groupIdx));
            });
            resolvedGroups.Add(new ChordModelGroup
            {
                Index = i,
                Id = g.Id,
                Label = string.IsNullOrEmpty(g.Label) ? g.Id : g.Label,
                Source = g,
                CategoryId = g.Category,
                CategoryIndex = catIndex,
                Sent = sent[i],
                Received = received[i],
                SentShare = sent[i] / total,
                ReceivedShare = received[i] / total,
                StartAngle = startAngle[i],
                EndAngle = endAngle[i],
                RibbonIndices = perGroupRibbons[i].ToArray()
            });
        }

        return new ChordLayoutModel(resolvedGroups, resolvedCategories, ribbons, groupById, ribbonByKey, total, hasCategories, flows);
    }

    // ---- geometry helpers --------------------------------------------------------------------------------------

    /// <summary>Converts a clockwise angle from 12 o'clock and radius into Cartesian coordinates.</summary>
    public static Point Polar(Point center, double radius, double angle)
        => new(center.X + radius * Math.Sin(angle), center.Y - radius * Math.Cos(angle));

    /// <summary>Evaluates a quadratic Bezier curve at parameter <paramref name="t"/> in [0, 1].</summary>
    public static Point EvalQuad(Point p0, Point p1, Point p2, double t)
    {
        var u = 1 - t;
        return new Point(
            u * u * p0.X + 2 * u * t * p1.X + t * t * p2.X,
            u * u * p0.Y + 2 * u * t * p1.Y + t * t * p2.Y);
    }

    /// <summary>Visual center of a chord ribbon along its centerline quadratic Bezier.</summary>
    public static Point RibbonMidpoint(Point center, double radius, double sa0, double sa1, double ta0, double ta1)
        => EvalQuad(Polar(center, radius, (sa0 + sa1) * 0.5), center, Polar(center, radius, (ta0 + ta1) * 0.5), 0.5);

    /// <summary>Whether a tangential label of <paramref name="textWidth"/> fits comfortably along an arc of <paramref name="sweepAngle"/> radians.</summary>
    public static bool DoesLabelFit(double textWidth, double sweepAngle, double labelRadius)
    {
        if (textWidth <= 0 || sweepAngle < 0.12 || labelRadius <= 0)
        {
            return false;
        }
        return sweepAngle * labelRadius >= textWidth + 6;
    }

    /// <summary>Builds a closed chord ribbon geometry connecting two sub-arcs through quadratic center pull.</summary>
    public static StreamGeometry? BuildRibbonGeometry(Point center, double radius, double sa0, double sa1, double ta0, double ta1)
    {
        if (radius <= 0.5)
        {
            return null;
        }
        var spanA = sa1 - sa0;
        var spanB = ta1 - ta0;
        if (spanA <= 1e-6 && spanB <= 1e-6)
        {
            return null;
        }

        var p0 = Polar(center, radius, sa0);
        var p1 = Polar(center, radius, sa1);
        var q0 = Polar(center, radius, ta0);
        var q1 = Polar(center, radius, ta1);
        var arcSize = new Size(radius, radius);

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(p0, isFilled: true);
            if (spanA > 1e-6)
            {
                if (spanA >= Tau - 1e-5)
                {
                    var mid = Polar(center, radius, sa0 + spanA * 0.5);
                    ctx.ArcTo(mid, arcSize, 0, isLargeArc: false, SweepDirection.Clockwise);
                    ctx.ArcTo(p1, arcSize, 0, isLargeArc: false, SweepDirection.Clockwise);
                }
                else
                {
                    ctx.ArcTo(p1, arcSize, 0, isLargeArc: spanA > Math.PI, SweepDirection.Clockwise);
                }
            }

            QuadTo(ctx, p1, center, q0);

            if (spanB > 1e-6)
            {
                if (spanB >= Tau - 1e-5)
                {
                    var mid = Polar(center, radius, ta0 + spanB * 0.5);
                    ctx.ArcTo(mid, arcSize, 0, isLargeArc: false, SweepDirection.Clockwise);
                    ctx.ArcTo(q1, arcSize, 0, isLargeArc: false, SweepDirection.Clockwise);
                }
                else
                {
                    ctx.ArcTo(q1, arcSize, 0, isLargeArc: spanB > Math.PI, SweepDirection.Clockwise);
                }
            }

            QuadTo(ctx, q1, center, p0);
            ctx.EndFigure(isClosed: true);
        }
        return geometry;
    }

    private static void QuadTo(StreamGeometryContext ctx, Point start, Point control, Point end)
    {
        // Exact degree elevation of the quadratic Bezier (start, control, end) to a cubic Bezier.
        const double TwoThirds = 2.0 / 3.0;
        var c1 = new Point(start.X + (control.X - start.X) * TwoThirds, start.Y + (control.Y - start.Y) * TwoThirds);
        var c2 = new Point(end.X + (control.X - end.X) * TwoThirds, end.Y + (control.Y - end.Y) * TwoThirds);
        ctx.CubicBezierTo(c1, c2, end);
    }

    /// <summary>Zero-allocation point-in-ribbon hit test matching <see cref="BuildRibbonGeometry"/> plus thin-ribbon tolerance.</summary>
    public static bool ContainsRibbonPoint(Point point, Point center, double radius, double sa0, double sa1, double ta0, double ta1)
    {
        if (radius <= 0.5)
        {
            return false;
        }
        var spanA = sa1 - sa0;
        var spanB = ta1 - ta0;
        if (spanA <= 1e-6 && spanB <= 1e-6)
        {
            return false;
        }

        Span<double> px = stackalloc double[64];
        Span<double> py = stackalloc double[64];
        var count = 0;

        var p0 = Polar(center, radius, sa0);
        var p1 = Polar(center, radius, sa1);
        if (spanA > 1e-6)
        {
            var arcSteps = Math.Clamp((int)Math.Ceiling(spanA / 0.35), 4, 16);
            for (var i = 0; i <= arcSteps; i++)
            {
                var pt = Polar(center, radius, sa0 + spanA * i / arcSteps);
                px[count] = pt.X;
                py[count] = pt.Y;
                count++;
            }
        }
        else
        {
            px[count] = p0.X;
            py[count] = p0.Y;
            count++;
        }

        var q0 = Polar(center, radius, ta0);
        var q1 = Polar(center, radius, ta1);
        const int CurveSteps = 10;
        for (var i = 1; i < CurveSteps; i++)
        {
            var pt = EvalQuad(p1, center, q0, i / (double)CurveSteps);
            px[count] = pt.X;
            py[count] = pt.Y;
            count++;
        }

        if (spanB > 1e-6)
        {
            var arcSteps = Math.Clamp((int)Math.Ceiling(spanB / 0.35), 4, 16);
            for (var i = 0; i <= arcSteps; i++)
            {
                var pt = Polar(center, radius, ta0 + spanB * i / arcSteps);
                px[count] = pt.X;
                py[count] = pt.Y;
                count++;
            }
        }
        else
        {
            px[count] = q0.X;
            py[count] = q0.Y;
            count++;
        }

        for (var i = 1; i < CurveSteps; i++)
        {
            var pt = EvalQuad(q1, center, p0, i / (double)CurveSteps);
            px[count] = pt.X;
            py[count] = pt.Y;
            count++;
        }

        if (PointInPolygon(point.X, point.Y, px[..count], py[..count]))
        {
            return true;
        }

        // Hairline tolerance so narrow ribbons remain easy to hover and click.
        var midA = Polar(center, radius, (sa0 + sa1) * 0.5);
        var midB = Polar(center, radius, (ta0 + ta1) * 0.5);
        var prev = midA;
        const double MaxDistSq = 3.5 * 3.5;
        for (var i = 1; i <= 12; i++)
        {
            var curr = EvalQuad(midA, center, midB, i / 12.0);
            if (DistanceToSegmentSquared(point, prev, curr) <= MaxDistSq)
            {
                return true;
            }
            prev = curr;
        }
        return false;
    }

    private static bool PointInPolygon(double x, double y, ReadOnlySpan<double> px, ReadOnlySpan<double> py)
    {
        var inside = false;
        var n = px.Length;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            var yi = py[i];
            var yj = py[j];
            if (((yi > y) != (yj > y)) && (x < (px[j] - px[i]) * (y - yi) / (yj - yi) + px[i]))
            {
                inside = !inside;
            }
        }
        return inside;
    }

    private static double DistanceToSegmentSquared(Point p, Point a, Point b)
    {
        var vx = b.X - a.X;
        var vy = b.Y - a.Y;
        var lenSq = vx * vx + vy * vy;
        if (lenSq <= 1e-12)
        {
            var dx0 = p.X - a.X;
            var dy0 = p.Y - a.Y;
            return dx0 * dx0 + dy0 * dy0;
        }
        var t = ChartsBMath.Clamp(((p.X - a.X) * vx + (p.Y - a.Y) * vy) / lenSq, 0, 1);
        var projX = a.X + t * vx;
        var projY = a.Y + t * vy;
        var dx = p.X - projX;
        var dy = p.Y - projY;
        return dx * dx + dy * dy;
    }

    /// <summary>Tab-separated flow matrix from each row group to each column group, for assistive technology.</summary>
    public static string BuildFlowTable(ChordLayoutModel model, Func<double, string> format)
    {
        if (model.IsEmpty)
        {
            return string.Empty;
        }
        var builder = new StringBuilder("From \\ To");
        for (var j = 0; j < model.Groups.Count; j++)
        {
            builder.Append('\t').Append(model.Groups[j].Label);
        }
        for (var i = 0; i < model.Groups.Count; i++)
        {
            builder.Append('\n').Append(model.Groups[i].Label);
            for (var j = 0; j < model.Groups.Count; j++)
            {
                builder.Append('\t').Append(i == j ? "—" : format(model.Flows[i, j]));
            }
        }
        return builder.ToString();
    }
}
