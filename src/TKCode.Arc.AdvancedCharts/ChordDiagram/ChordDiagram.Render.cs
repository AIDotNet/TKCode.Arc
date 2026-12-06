using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace TKCode.Arc;

public partial class ChordDiagram
{
    private const double RibbonRestOpacity = 0.36;
    private const double RibbonActiveOpacity = 0.68;
    private const double RibbonFocusedOpacity = 0.80;
    private const double RibbonSiblingOpacity = 0.24;
    private const double RibbonDimmedOpacity = 0.07;
    private const double ArcPartnerOpacity = 0.92;
    private const double ArcDimmedOpacity = 0.35;

    private ChartsBRun? _emptyRun;
    private double _emptyRoom;
    private int _emptyVersion = -1;
    private StreamGeometry? _emptyTrack;
    private (double Cx, double Cy, double OuterR, double InnerR) _emptyTrackKey;
    private StreamGeometry? _focusArcGeometry;
    private (double Cx, double Cy, double OuterR, double InnerR, double Start, double End, double Corner) _focusArcKey;

    internal Color CategoryColor(int categoryIndex)
        => categoryIndex >= 0 && categoryIndex < 4
            ? _palette.Series(categoryIndex)
            : ChartsBMath.MixIn(_palette.Foreground, 0.42, _palette.Surface);

    internal Color GroupColor(int categoryIndex, int colorSlot)
    {
        if (_model.HasCategories)
        {
            return categoryIndex >= 0
                ? CategoryColor(categoryIndex)
                : ChartsBMath.MixIn(_palette.Foreground, 0.42, _palette.Surface);
        }
        var baseHue = _palette.Series(colorSlot % 4);
        return colorSlot < 4 ? baseHue : ChartsBMath.MixIn(baseHue, 0.68, _palette.Surface);
    }

    internal Color GroupColor(int groupIndex)
    {
        if (groupIndex >= 0 && groupIndex < _model.Groups.Count)
        {
            var group = _model.Groups[groupIndex];
            return GroupColor(group.CategoryIndex, group.Index);
        }
        return _palette.Series(0);
    }

    private ChartsBRun EnsureArcLabel(ArcDrawItem arc)
    {
        var p = _palette;
        if (arc.LabelRun is null || arc.LabelVersion != p.Version)
        {
            arc.LabelRun?.Dispose();
            arc.LabelRun = ChartsBText.Run(arc.Label, p, p.TypeXS, p.Foreground, FontWeight.Medium);
            arc.LabelVersion = p.Version;
        }
        return arc.LabelRun;
    }

    private void RefreshLabelFits()
    {
        var liveCount = Math.Min(_arcItems.Count, _model.Groups.Count);
        for (var i = 0; i < liveCount; i++)
        {
            var item = _arcItems[i];
            var group = _model.Groups[i];
            if (_outerRadius <= 0 || string.IsNullOrEmpty(item.Label) || group.SweepAngle <= 1e-6)
            {
                item.LabelFits = false;
                continue;
            }
            var run = EnsureArcLabel(item);
            var labelRadius = _outerRadius + LabelGap + run.Height * 0.5;
            item.LabelFits = ChordLayoutModel.DoesLabelFit(run.Width, group.SweepAngle, labelRadius);
        }
    }

    private void DisposeEmptyRun()
    {
        _emptyRun?.Dispose();
        _emptyRun = null;
        _emptyVersion = -1;
    }

    private void DisposeAllText()
    {
        DisposeEmptyRun();
        foreach (var arc in _arcItems)
        {
            arc.LabelRun?.Dispose();
            arc.LabelRun = null;
            arc.LabelVersion = -1;
        }
    }

    public override void Render(DrawingContext context)
    {
        if (_outerRadius <= 0)
        {
            return;
        }

        if (_model.IsEmpty)
        {
            DrawEmpty(context);
            return;
        }

        if (!_reveal.IsRevealed)
        {
            return;
        }

        using var revealFade = _reveal.Fade < 0.999 ? context.PushOpacity(_reveal.Fade) : default(DrawingContext.PushedState?);

        var values = _springs.Values;
        var arcCount = _arcItems.Count;
        var arcBase = arcCount * ChordLayoutModel.ArcSlots;
        var dim = ChartsBMath.Clamp(_dim.Value, 0, 1);
        var ringReveal = ChartsBMath.Clamp(_ringReveal.Value, 0, 1);
        var ribbonReveal = ChartsBMath.Clamp(_ribbonReveal.Value, 0, 1);

        ResolveVisualIsolation(out var isolatedGroup, out var focusedRibbon);

        if (ribbonReveal > 0.001)
        {
            DrawRibbons(context, values, arcBase, isolatedGroup, focusedRibbon, dim, ribbonReveal);
        }

        if (ringReveal > 0.001)
        {
            DrawArcs(context, values, isolatedGroup, focusedRibbon, dim, ringReveal);
            DrawArcLabels(context, values, isolatedGroup, focusedRibbon, dim, ringReveal);
        }

        DrawFocusRing(context, values);
    }

    private void DrawEmpty(DrawingContext context)
    {
        var p = _palette;
        var key = (_ringCenter.X, _ringCenter.Y, _outerRadius, _innerRadius);
        if (_emptyTrack is null || _emptyTrackKey != key)
        {
            _emptyTrackKey = key;
            _emptyTrack = ChartGeometry.Sector(_ringCenter, _outerRadius, _innerRadius, 0, 1, 0, 0);
        }
        if (_emptyTrack is not null)
        {
            context.DrawGeometry(p.Brush(ChartsBMath.MixIn(p.Foreground, 0.06, p.Surface)), null, _emptyTrack);
        }

        var room = Math.Max(16, _innerRadius * 1.72);
        if (_emptyRun is null || _emptyVersion != p.Version || Math.Abs(_emptyRoom - room) > 0.5)
        {
            _emptyRun?.Dispose();
            _emptyRun = ChartsBText.TrimmedRun(EmptyLabel, p, p.TypeSM, p.TextMuted, room);
            _emptyVersion = p.Version;
            _emptyRoom = room;
        }
        _emptyRun.Draw(context, new Point(_ringCenter.X - _emptyRun.Width * 0.5, _ringCenter.Y - _emptyRun.Height * 0.5));
    }

    private void DrawRibbons(
        DrawingContext context,
        ReadOnlySpan<double> values,
        int arcBase,
        int isolatedGroup,
        int focusedRibbon,
        double dim,
        double ribbonReveal)
    {
        var ribbonCount = _ribbonItems.Count;
        var revealOpacity = ChartsBMath.Clamp(ribbonReveal * 1.4, 0, 1);
        var hasIsolation = dim > 0.001 && (isolatedGroup >= 0 || focusedRibbon >= 0);

        // Pass 0: background / dimmed ribbons; Pass 1: isolated group's ribbons; Pass 2: focused ribbon on top.
        for (var pass = 0; pass < 3; pass++)
        {
            if (pass > 0 && !hasIsolation)
            {
                break;
            }

            for (var i = 0; i < ribbonCount; i++)
            {
                var item = _ribbonItems[i];
                var at = arcBase + i * ChordLayoutModel.RibbonSlots;
                if (at + 4 >= values.Length)
                {
                    continue;
                }
                var alpha = ChartsBMath.Clamp(values[at + 4], 0, 1);
                if (alpha <= 0.005)
                {
                    continue;
                }

                var isFocused = item.RibbonIndex >= 0 && item.RibbonIndex == focusedRibbon;
                var isConnected = isolatedGroup >= 0 && item.RibbonIndex >= 0 &&
                                  (item.GroupA == isolatedGroup || item.GroupB == isolatedGroup);

                var targetPass = !hasIsolation ? 0 : isFocused ? 2 : isConnected ? 1 : 0;
                if (targetPass != pass)
                {
                    continue;
                }

                var sa0 = values[at];
                var sa1 = values[at + 1];
                var ta0 = values[at + 2];
                var ta1 = values[at + 3];

                if (ribbonReveal < 0.999)
                {
                    var midA = (sa0 + sa1) * 0.5;
                    var midB = (ta0 + ta1) * 0.5;
                    sa0 = ChartsBMath.Mix(midA, sa0, ribbonReveal);
                    sa1 = ChartsBMath.Mix(midA, sa1, ribbonReveal);
                    ta0 = ChartsBMath.Mix(midB, ta0, ribbonReveal);
                    ta1 = ChartsBMath.Mix(midB, ta1, ribbonReveal);
                }

                var geometry = RibbonGeometryOf(item, sa0, sa1, ta0, ta1);
                if (geometry is null)
                {
                    continue;
                }

                double baseOpacity;
                if (!hasIsolation)
                {
                    baseOpacity = RibbonRestOpacity;
                }
                else if (isFocused)
                {
                    baseOpacity = ChartsBMath.Mix(RibbonRestOpacity, RibbonFocusedOpacity, dim);
                }
                else if (isConnected)
                {
                    var target = focusedRibbon >= 0 ? RibbonSiblingOpacity : RibbonActiveOpacity;
                    baseOpacity = ChartsBMath.Mix(RibbonRestOpacity, target, dim);
                }
                else
                {
                    baseOpacity = ChartsBMath.Mix(RibbonRestOpacity, RibbonDimmedOpacity, dim);
                }

                var hue = GroupColor(item.ColorCategoryIndex, item.ColorSlot);
                var fillOpacity = QuantizeOpacity(alpha * revealOpacity * baseOpacity);
                if (fillOpacity > 0)
                {
                    context.DrawGeometry(_palette.Brush(hue, fillOpacity), null, geometry);
                }

                if (isFocused && dim > 0.05)
                {
                    var strokeOpacity = QuantizeOpacity(alpha * revealOpacity * dim * 0.85);
                    if (strokeOpacity > 0)
                    {
                        context.DrawGeometry(null, _palette.Pen(hue, 1.25, strokeOpacity), geometry);
                    }
                }
            }
        }
    }

    private StreamGeometry? RibbonGeometryOf(RibbonDrawItem item, double sa0, double sa1, double ta0, double ta1)
    {
        var key = (_ringCenter.X, _ringCenter.Y, _ribbonRadius, sa0, sa1, ta0, ta1);
        if (item.GeometryKey != key)
        {
            item.GeometryKey = key;
            item.Geometry = ChordLayoutModel.BuildRibbonGeometry(_ringCenter, _ribbonRadius, sa0, sa1, ta0, ta1);
        }
        return item.Geometry;
    }

    private void DrawArcs(
        DrawingContext context,
        ReadOnlySpan<double> values,
        int isolatedGroup,
        int focusedRibbon,
        double dim,
        double ringReveal)
    {
        var corner = ArcCornerRadius;
        var frontier = ringReveal * ChordLayoutModel.Tau;
        var hasIsolation = dim > 0.001 && (isolatedGroup >= 0 || focusedRibbon >= 0);

        for (var i = 0; i < _arcItems.Count; i++)
        {
            var at = i * ChordLayoutModel.ArcSlots;
            if (at + 2 >= values.Length)
            {
                continue;
            }
            var alpha = ChartsBMath.Clamp(values[at + 2], 0, 1);
            if (alpha <= 0.005)
            {
                continue;
            }

            var start = values[at];
            var end = values[at + 1];
            if (ringReveal < 0.999)
            {
                if (frontier <= start)
                {
                    continue;
                }
                end = Math.Min(end, frontier);
            }
            if (end - start <= 1e-5)
            {
                continue;
            }

            var item = _arcItems[i];
            var geometry = ArcGeometryFor(item, start, end, corner);
            if (geometry is null)
            {
                continue;
            }

            var opacity = ComputeArcOpacity(item.GroupIndex, isolatedGroup, focusedRibbon, dim, hasIsolation);
            var hue = GroupColor(item.CategoryIndex, item.ColorSlot);

            var arcOpacity = QuantizeOpacity(alpha * opacity);
            if (arcOpacity > 0)
            {
                context.DrawGeometry(_palette.Brush(hue, arcOpacity), null, geometry);
            }

            if (hasIsolation && item.GroupIndex >= 0 && item.GroupIndex == isolatedGroup && focusedRibbon < 0)
            {
                var rimOpacity = QuantizeOpacity(alpha * dim * 0.5);
                if (rimOpacity > 0)
                {
                    context.DrawGeometry(null, _palette.Pen(_palette.Foreground, 1.5, rimOpacity), geometry);
                }
            }
        }
    }

    private static double QuantizeOpacity(double opacity)
    {
        if (opacity >= 0.995)
        {
            return 1.0;
        }
        if (opacity <= 0.005)
        {
            return 0.0;
        }
        return Math.Round(opacity * 32.0) / 32.0;
    }

    private double ComputeArcOpacity(int groupIndex, int isolatedGroup, int focusedRibbon, double dim, bool hasIsolation)
    {
        if (!hasIsolation || groupIndex < 0)
        {
            return 1;
        }
        if (focusedRibbon >= 0 && focusedRibbon < _model.Ribbons.Count)
        {
            var ribbon = _model.Ribbons[focusedRibbon];
            return ribbon.Connects(groupIndex) ? 1 : ChartsBMath.Mix(1, ArcDimmedOpacity, dim);
        }
        if (isolatedGroup < 0)
        {
            return 1;
        }
        if (groupIndex == isolatedGroup)
        {
            return 1;
        }
        if (groupIndex < _model.Groups.Count && isolatedGroup < _model.Groups.Count &&
            (_model.Flows[isolatedGroup, groupIndex] > 0 || _model.Flows[groupIndex, isolatedGroup] > 0))
        {
            return ChartsBMath.Mix(1, ArcPartnerOpacity, dim);
        }
        return ChartsBMath.Mix(1, ArcDimmedOpacity, dim);
    }

    private StreamGeometry? ArcGeometryFor(ArcDrawItem item, double start, double end, double corner)
    {
        var key = (_ringCenter.X, _ringCenter.Y, _outerRadius, _innerRadius, start, end, corner);
        if (item.GeometryKey != key)
        {
            item.GeometryKey = key;
            item.Geometry = ChartGeometry.Sector(
                _ringCenter,
                _outerRadius,
                _innerRadius,
                start / ChordLayoutModel.Tau,
                end / ChordLayoutModel.Tau,
                0,
                corner);
        }
        return item.Geometry;
    }

    private void DrawArcLabels(
        DrawingContext context,
        ReadOnlySpan<double> values,
        int isolatedGroup,
        int focusedRibbon,
        double dim,
        double ringReveal)
    {
        var frontier = ringReveal * ChordLayoutModel.Tau;
        var hasIsolation = dim > 0.001 && (isolatedGroup >= 0 || focusedRibbon >= 0);
        var liveCount = Math.Min(_arcItems.Count, _model.Groups.Count);

        for (var i = 0; i < liveCount; i++)
        {
            var item = _arcItems[i];
            if (!item.LabelFits)
            {
                continue;
            }
            var at = i * ChordLayoutModel.ArcSlots;
            if (at + 2 >= values.Length)
            {
                continue;
            }
            var alpha = ChartsBMath.Clamp(values[at + 2], 0, 1);
            if (alpha <= 0.5)
            {
                continue;
            }
            var start = values[at];
            var end = values[at + 1];
            var mid = (start + end) * 0.5;
            var revealAlpha = ringReveal >= 0.999 ? 1 : ChartsBMath.Clamp((frontier - mid) / 0.35, 0, 1);
            if (revealAlpha <= 0.01)
            {
                continue;
            }

            var run = EnsureArcLabel(item);
            var labelRadius = _outerRadius + LabelGap + run.Height * 0.5;
            var pos = ChordLayoutModel.Polar(_ringCenter, labelRadius, mid);
            // Tangent to the ring, flipped on the bottom half so labels never read upside down.
            var rotation = Math.Cos(mid) >= 0 ? mid : mid + Math.PI;
            var opacity = ComputeArcOpacity(item.GroupIndex, isolatedGroup, focusedRibbon, dim, hasIsolation);

            using (context.PushOpacity(alpha * revealAlpha * opacity))
            using (context.PushTransform(Avalonia.Matrix.CreateRotation(rotation) * Avalonia.Matrix.CreateTranslation(pos.X, pos.Y)))
            {
                run.Draw(context, new Point(-run.Width * 0.5, -run.Height * 0.5));
            }
        }
    }

    private void DrawFocusRing(DrawingContext context, ReadOnlySpan<double> values)
    {
        if (!_focusVisible || !IsFocused)
        {
            return;
        }
        var pen = _palette.Pen(_palette.FocusRing, 2);
        if (_keyRibbon >= 0 && _keyRibbon < _ribbonItems.Count && _ribbonItems[_keyRibbon].Geometry is { } ribbonGeo)
        {
            context.DrawGeometry(null, pen, ribbonGeo);
            return;
        }
        if (_keyGroup >= 0 && _keyGroup < _arcItems.Count)
        {
            var at = _keyGroup * ChordLayoutModel.ArcSlots;
            if (at + 2 < values.Length && values[at + 1] - values[at] > 1e-5)
            {
                var outer = _outerRadius + 3;
                var inner = Math.Max(2, _innerRadius - 3);
                var corner = ArcCornerRadius + 2;
                var key = (_ringCenter.X, _ringCenter.Y, outer, inner, values[at], values[at + 1], corner);
                if (_focusArcKey != key)
                {
                    _focusArcKey = key;
                    _focusArcGeometry = ChartGeometry.Sector(
                        _ringCenter,
                        outer,
                        inner,
                        values[at] / ChordLayoutModel.Tau,
                        values[at + 1] / ChordLayoutModel.Tau,
                        0,
                        corner);
                }
                if (_focusArcGeometry is not null)
                {
                    context.DrawGeometry(null, pen, _focusArcGeometry);
                    return;
                }
            }
        }
        context.DrawEllipse(null, pen, _ringCenter, _outerRadius + 4, _outerRadius + 4);
    }

    private void PaintOverlay(DrawingContext context) => _tooltip.Draw(context, _palette);

    // ---- legend panel, category strip, and interactive rows ---------------------------------------------------

    /// <summary>
    /// Holds the optional category legend strip and the group rows; arranges rows in a single column beside the ring
    /// and switches to a two-column grid beneath the ring on narrow widths.
    /// </summary>
    internal sealed class ChordLegendPanel : Panel
    {
        private const double ColumnGap = 8;
        private const double RowGap = 2;
        private const double CategoryBottomGap = 8;

        private readonly ChordDiagram _owner;
        private readonly ChordCategoryStrip _categoryStrip;
        private readonly List<ChordLegendRow> _rows = new();
        private int _visibleCount;

        public ChordLegendPanel(ChordDiagram owner)
        {
            _owner = owner;
            _categoryStrip = new ChordCategoryStrip(owner);
            Children.Add(_categoryStrip);
        }

        public int Columns { get; set; } = 1;

        public double RowHeight { get; set; } = 34;

        public bool IsCategoryStripVisible => _categoryStrip.IsVisible;

        public IEnumerable<ChordLegendRow> VisibleRows
        {
            get
            {
                for (var i = 0; i < _visibleCount; i++)
                {
                    yield return _rows[i];
                }
            }
        }

        public void Sync()
        {
            var model = _owner.Model;
            _categoryStrip.IsVisible = model.HasCategories && model.Categories.Count > 0;
            _categoryStrip.Sync();

            var count = model.IsEmpty ? 0 : model.Groups.Count;
            _visibleCount = count;
            for (var i = 0; i < count; i++)
            {
                ChordLegendRow row;
                if (i < _rows.Count)
                {
                    row = _rows[i];
                }
                else
                {
                    row = new ChordLegendRow(_owner);
                    _rows.Add(row);
                    Children.Add(row);
                }
                row.Configure(model.Groups[i]);
                row.IsVisible = true;
            }
            for (var i = count; i < _rows.Count; i++)
            {
                _rows[i].IsVisible = false;
            }
            InvalidateMeasure();
        }

        public void RefreshAll()
        {
            _categoryStrip.InvalidateVisual();
            for (var i = 0; i < _visibleCount; i++)
            {
                _rows[i].RefreshState();
            }
        }

        public void OnPaletteChanged()
        {
            _categoryStrip.OnPaletteChanged();
            for (var i = 0; i < _rows.Count; i++)
            {
                _rows[i].OnPaletteChanged();
            }
            InvalidateMeasure();
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            var width = double.IsInfinity(availableSize.Width) ? _owner.LegendMaxWidth : availableSize.Width;
            var y = 0.0;
            if (_categoryStrip.IsVisible)
            {
                _categoryStrip.Measure(new Size(width, double.PositiveInfinity));
                y += _categoryStrip.DesiredSize.Height + CategoryBottomGap;
            }

            if (_visibleCount == 0)
            {
                return new Size(width, Math.Max(0, y - CategoryBottomGap));
            }

            var cols = Math.Max(1, Columns);
            var colWidth = cols > 1 ? Math.Max(1, (width - ColumnGap * (cols - 1)) / cols) : width;
            var rowH = Math.Max(24, RowHeight);
            for (var i = 0; i < _visibleCount; i++)
            {
                _rows[i].Measure(new Size(colWidth, rowH));
            }
            var rowCount = (_visibleCount + cols - 1) / cols;
            var height = y + rowCount * rowH + Math.Max(0, rowCount - 1) * RowGap;
            return new Size(width, height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var width = finalSize.Width;
            var y = 0.0;
            if (_categoryStrip.IsVisible)
            {
                var h = _categoryStrip.DesiredSize.Height;
                _categoryStrip.Arrange(new Rect(0, 0, width, h));
                y += h + CategoryBottomGap;
            }

            var cols = Math.Max(1, Columns);
            var colWidth = cols > 1 ? Math.Max(0, (width - ColumnGap * (cols - 1)) / cols) : width;
            var rowH = Math.Max(24, RowHeight);
            for (var i = 0; i < _visibleCount; i++)
            {
                var row = i / cols;
                var col = i % cols;
                var x = col * (colWidth + ColumnGap);
                var top = y + row * (rowH + RowGap);
                _rows[i].Arrange(new Rect(x, top, colWidth, rowH));
            }
            return finalSize;
        }
    }

    /// <summary>Compact wrapping strip naming the declared categories and their series hues.</summary>
    internal sealed class ChordCategoryStrip : Control
    {
        private const double SwatchSize = 8;
        private const double SwatchGap = 5;
        private const double ItemGap = 12;
        private const double LineGap = 4;

        private readonly ChordDiagram _owner;
        private readonly List<ChartsBRun> _runs = new();
        private int _version = -1;

        public ChordCategoryStrip(ChordDiagram owner)
        {
            _owner = owner;
            IsHitTestVisible = false;
        }

        public void Sync()
        {
            DisposeRuns();
            _version = -1;
            InvalidateMeasure();
            InvalidateVisual();
        }

        public void OnPaletteChanged()
        {
            DisposeRuns();
            _version = -1;
            InvalidateMeasure();
            InvalidateVisual();
        }

        private void EnsureRuns()
        {
            var p = _owner.Palette;
            var categories = _owner.Model.Categories;
            if (_version == p.Version && _runs.Count == categories.Count)
            {
                return;
            }
            DisposeRuns();
            _version = p.Version;
            for (var i = 0; i < categories.Count; i++)
            {
                _runs.Add(ChartsBText.Run(categories[i].Label, p, p.TypeXS, p.TextSecondary));
            }
        }

        private void DisposeRuns()
        {
            foreach (var run in _runs)
            {
                run.Dispose();
            }
            _runs.Clear();
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            DisposeRuns();
            _version = -1;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            EnsureRuns();
            if (_runs.Count == 0)
            {
                return default;
            }
            var maxWidth = double.IsInfinity(availableSize.Width) ? _owner.LegendMaxWidth : availableSize.Width;
            var x = 0.0;
            var y = 0.0;
            var lineH = 0.0;
            var usedW = 0.0;

            for (var i = 0; i < _runs.Count; i++)
            {
                var itemW = SwatchSize + SwatchGap + _runs[i].Width;
                var itemH = Math.Max(SwatchSize, _runs[i].Height);
                if (x > 0 && x + itemW > maxWidth)
                {
                    y += lineH + LineGap;
                    x = 0;
                    lineH = 0;
                }
                x += itemW;
                usedW = Math.Max(usedW, x);
                lineH = Math.Max(lineH, itemH);
                if (i + 1 < _runs.Count)
                {
                    x += ItemGap;
                }
            }
            return new Size(Math.Min(maxWidth, usedW), y + lineH);
        }

        public override void Render(DrawingContext context)
        {
            EnsureRuns();
            if (_runs.Count == 0)
            {
                return;
            }
            var p = _owner.Palette;
            var maxWidth = Bounds.Width;
            var x = 0.0;
            var y = 0.0;
            var lineH = 0.0;

            for (var i = 0; i < _runs.Count; i++)
            {
                var run = _runs[i];
                var itemW = SwatchSize + SwatchGap + run.Width;
                var itemH = Math.Max(SwatchSize, run.Height);
                if (x > 0 && x + itemW > maxWidth)
                {
                    y += lineH + LineGap;
                    x = 0;
                    lineH = 0;
                }
                var swatchRect = new Rect(x, y + (itemH - SwatchSize) * 0.5, SwatchSize, SwatchSize);
                ChartsBTooltip.DrawSwatch(context, p, swatchRect, _owner.CategoryColor(i), ChartsBSwatchShape.Square);
                run.Draw(context, new Point(x + SwatchSize + SwatchGap, y + (itemH - run.Height) * 0.5));
                x += itemW + ItemGap;
                lineH = Math.Max(lineH, itemH);
            }
        }
    }

    /// <summary>
    /// One interactive group row of a <see cref="ChordDiagram"/> legend: swatch, group name, and outbound flow total.
    /// Exposed to assistive technology as a toggle button (<c>aria-pressed</c>) for isolating that group's chords.
    /// </summary>
    internal sealed class ChordLegendRow : Control, Avalonia.Rendering.ICustomHitTest
    {
        bool Avalonia.Rendering.ICustomHitTest.HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

        private const double Inset = 8;
        private const double SwatchSize = 10;
        private const double SwatchGap = 8;
        private const double ValueGap = 8;

        private readonly ChordDiagram _owner;
        private ChordModelGroup? _group;
        private ChartsBRun? _labelRun;
        private TextLayout? _valueLayout;
        private int _textVersion = -1;
        private double _textWidth = -1;
        private bool _textEmphasized;
        private string? _textValue;
        private bool _hover;
        private bool _pressed;

        public ChordLegendRow(ChordDiagram owner)
        {
            _owner = owner;
            Focusable = true;
            FocusAdorner = null;
            Cursor = ChartsBMath.HandCursor;
        }

        internal ChordModelGroup? Group => _group;

        internal string AccessibleName => AutomationProperties.GetName(this) ?? string.Empty;

        internal bool IsIsolated => _group is { } g && string.Equals(_owner.ActiveGroupId, g.Id, StringComparison.Ordinal);

        public void Configure(ChordModelGroup group)
        {
            _group = group;
            _textVersion = -1;
            UpdateAccessibleName();
            InvalidateVisual();
        }

        public void RefreshState()
        {
            UpdateAccessibleName();
            InvalidateVisual();
        }

        public void OnPaletteChanged()
        {
            DisposeText();
            _textVersion = -1;
            InvalidateVisual();
        }

        private void UpdateAccessibleName()
        {
            if (_group is not { } g)
            {
                return;
            }
            AutomationProperties.SetName(this, $"{g.Label}, sends {_owner.Format(g.Sent)}, receives {_owner.Format(g.Received)}");
        }

        internal void Toggle()
        {
            if (_group is { } g)
            {
                _owner.ToggleFromLegend(g.Index);
            }
        }

        private void DisposeText()
        {
            _labelRun?.Dispose();
            _labelRun = null;
            _valueLayout?.Dispose();
            _valueLayout = null;
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            DisposeText();
            _textVersion = -1;
        }

        protected override Size MeasureOverride(Size availableSize)
            => new(double.IsInfinity(availableSize.Width) ? _owner.LegendMinWidth : availableSize.Width, _owner.LegendRowHeight);

        protected override void OnPointerEntered(PointerEventArgs e)
        {
            base.OnPointerEntered(e);
            if (e.Pointer.Type == PointerType.Mouse && _group is { } g)
            {
                _hover = true;
                _owner.SetLegendHover(g.Index, entered: true);
                InvalidateVisual();
            }
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            base.OnPointerExited(e);
            _hover = false;
            if (_group is { } g)
            {
                _owner.SetLegendHover(g.Index, entered: false);
            }
            InvalidateVisual();
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                _pressed = true;
                e.Handled = true;
            }
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            if (_pressed && new Rect(Bounds.Size).Contains(e.GetPosition(this)))
            {
                e.Handled = true;
                Toggle();
            }
            _pressed = false;
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            _pressed = false;
        }

        protected override void OnGotFocus(FocusChangedEventArgs e)
        {
            base.OnGotFocus(e);
            if (_group is { } g && e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional)
            {
                _owner.SetLegendFocus(g.Index, focused: true);
            }
            InvalidateVisual();
        }

        protected override void OnLostFocus(FocusChangedEventArgs e)
        {
            base.OnLostFocus(e);
            if (_group is { } g)
            {
                _owner.SetLegendFocus(g.Index, focused: false);
            }
            InvalidateVisual();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled)
            {
                return;
            }
            if (e.Key is Key.Enter or Key.Space)
            {
                e.Handled = true;
                Toggle();
            }
            else if (e.Key == Key.Escape && _owner.ActiveGroupId is not null)
            {
                e.Handled = true;
                _owner.ClearIsolationFromKeyboard();
            }
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new RowPeer(this);

        public override void Render(DrawingContext context)
        {
            if (_group is not { } group)
            {
                return;
            }
            var p = _owner.Palette;
            var size = Bounds.Size;
            var radius = _owner.LegendRowRadius;
            var box = new Rect(size);
            var hue = _owner.GroupColor(group.Index);
            var isolated = IsIsolated;
            var effectiveGroup = _owner.EffectiveHighlightedGroup;
            var dimmed = effectiveGroup >= 0 && effectiveGroup != group.Index;
            var emphasized = isolated || _hover || effectiveGroup == group.Index;

            if (isolated)
            {
                context.DrawRectangle(p.Brush(ChartsBMath.Alpha(hue, 0.12)), p.Pen(ChartsBMath.Alpha(hue, 0.35), 1), new RoundedRect(box.Deflate(0.5), radius));
            }
            else if (_hover)
            {
                context.DrawRectangle(p.Brush(ChartsBMath.Alpha(p.Foreground, 0.05)), null, new RoundedRect(box, radius));
            }

            var valueText = _owner.Format(group.Sent);
            if (_textVersion != p.Version || Math.Abs(_textWidth - size.Width) > 0.5 ||
                _textEmphasized != emphasized || !string.Equals(_textValue, valueText, StringComparison.Ordinal))
            {
                DisposeText();
                _textVersion = p.Version;
                _textWidth = size.Width;
                _textEmphasized = emphasized;
                _textValue = valueText;

                var valueColor = emphasized ? p.Foreground : p.TextSecondary;
                _valueLayout = new TextLayout(
                    valueText,
                    p.Body(emphasized ? FontWeight.Medium : FontWeight.Normal),
                    p.TypeSM,
                    p.Brush(valueColor),
                    TextAlignment.Left,
                    TextWrapping.NoWrap,
                    textTrimming: null,
                    textDecorations: null,
                    FlowDirection.LeftToRight,
                    double.PositiveInfinity,
                    double.PositiveInfinity,
                    double.NaN,
                    0,
                    1,
                    AdvancedChartTypography.TabularNumbers);

                var xText = Inset + SwatchSize + SwatchGap;
                var room = Math.Max(10, size.Width - xText - Inset - ValueGap - _valueLayout.WidthIncludingTrailingWhitespace);
                _labelRun = ChartsBText.TrimmedRun(group.Label, p, p.TypeSM, p.Foreground, room, emphasized ? FontWeight.Medium : FontWeight.Normal);
            }

            using (context.PushOpacity(dimmed ? 0.55 : 1))
            {
                var x = Inset;
                ChartsBTooltip.DrawSwatch(context, p, new Rect(x, (size.Height - SwatchSize) * 0.5, SwatchSize, SwatchSize), hue, ChartsBSwatchShape.Round);
                x += SwatchSize + SwatchGap;
                _labelRun!.Draw(context, new Point(x, (size.Height - _labelRun.Height) * 0.5));
                _valueLayout!.Draw(context, new Point(size.Width - Inset - _valueLayout.WidthIncludingTrailingWhitespace, (size.Height - _valueLayout.Height) * 0.5));
            }

            if (IsFocused && Classes.Contains(":focus-visible"))
            {
                context.DrawRectangle(null, p.Pen(p.FocusRing, 2), new RoundedRect(box.Deflate(1), Math.Max(0, radius - 1)));
            }
        }

        private sealed class RowPeer(ChordLegendRow owner) : ControlAutomationPeer(owner), IToggleProvider
        {
            private ChordLegendRow Row => (ChordLegendRow)Owner;

            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

            protected override string? GetHelpTextCore() => "Isolates this group's flows";

            ToggleState IToggleProvider.ToggleState => Row.IsIsolated ? ToggleState.On : ToggleState.Off;

            void IToggleProvider.Toggle() => Row.Toggle();
        }
    }
}
