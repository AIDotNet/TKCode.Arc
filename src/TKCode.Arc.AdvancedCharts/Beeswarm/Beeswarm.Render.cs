using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;

namespace TKCode.Arc;

public partial class Beeswarm
{
    private const double BrushDimOpacity = 0.22;
    private const double IsolatedDimOpacity = 0.14;
    private const double ReferenceCaptionTopPadding = 2;
    private const double BadgePadX = 7;
    private const double BadgePadY = 2;

    private readonly List<TextLayout> _tickLayouts = new();
    private readonly List<TextLayout?> _rowLayouts = new();
    private readonly List<TextLayout?> _rowCountLayouts = new();
    private TextLayout? _summaryLayout;
    private TextLayout? _clearPillLayout;
    private TextLayout? _referenceLayout;
    private TextLayout? _brushBadgeLayout;
    private TextLayout? _emptyLayout;
    private IPen? _referencePen;
    private int _textVersion = -1;
    private bool _textDirty = true;
    private bool _summaryDirty = true;
    private bool _brushBadgeDirty = true;
    private Rect _clearPillRect;
    private bool _clearPillHovered;
    private string _cachedSummaryText = string.Empty;

    private TextLayout MakeText(
        string text,
        double size,
        Color color,
        FontWeight weight = FontWeight.Normal,
        double maxWidth = double.PositiveInfinity,
        bool tabular = false)
        => new(
            text,
            _palette.Body(weight),
            size,
            _palette.Brush(color),
            TextAlignment.Left,
            TextWrapping.NoWrap,
            double.IsInfinity(maxWidth) ? null : TextTrimming.CharacterEllipsis,
            textDecorations: null,
            FlowDirection.LeftToRight,
            Math.Max(1, maxWidth),
            double.PositiveInfinity,
            double.NaN,
            0,
            1,
            tabular ? AdvancedChartTypography.TabularNumbers : null);

    private void DisposeText()
    {
        for (var i = 0; i < _tickLayouts.Count; i++)
        {
            _tickLayouts[i].Dispose();
        }
        _tickLayouts.Clear();

        for (var i = 0; i < _rowLayouts.Count; i++)
        {
            _rowLayouts[i]?.Dispose();
        }
        _rowLayouts.Clear();

        for (var i = 0; i < _rowCountLayouts.Count; i++)
        {
            _rowCountLayouts[i]?.Dispose();
        }
        _rowCountLayouts.Clear();

        _summaryLayout?.Dispose();
        _summaryLayout = null;
        _clearPillLayout?.Dispose();
        _clearPillLayout = null;
        _referenceLayout?.Dispose();
        _referenceLayout = null;
        _brushBadgeLayout?.Dispose();
        _brushBadgeLayout = null;
        _emptyLayout?.Dispose();
        _emptyLayout = null;
        _referencePen = null;
        _textVersion = -1;
        _textDirty = true;
        _summaryDirty = true;
        _brushBadgeDirty = true;
    }

    private void EnsureText()
    {
        var p = _palette;
        var paletteChanged = _textVersion != p.Version;
        if (paletteChanged)
        {
            _textVersion = p.Version;
            _textDirty = true;
            _summaryDirty = true;
            _brushBadgeDirty = true;
            _referencePen = new ImmutablePen(
                p.Brush(p.TextMuted, 0.55),
                1,
                new ImmutableDashStyle([3, 3], 0),
                PenLineCap.Flat,
                PenLineJoin.Miter);
            _clearPillLayout?.Dispose();
            _clearPillLayout = MakeText("Clear", p.TypeXS, p.TextSecondary, FontWeight.Medium);
        }

        if (_textDirty)
        {
            _textDirty = false;
            RebuildStaticText();
        }

        if (_summaryDirty)
        {
            _summaryDirty = false;
            RebuildSummaryText();
        }

        if (_brushBadgeDirty)
        {
            _brushBadgeDirty = false;
            RebuildBrushBadgeText();
        }
    }

    private void RebuildStaticText()
    {
        var p = _palette;
        for (var i = 0; i < _tickLayouts.Count; i++)
        {
            _tickLayouts[i].Dispose();
        }
        _tickLayouts.Clear();

        for (var i = 0; i < _rowLayouts.Count; i++)
        {
            _rowLayouts[i]?.Dispose();
        }
        _rowLayouts.Clear();

        for (var i = 0; i < _rowCountLayouts.Count; i++)
        {
            _rowCountLayouts[i]?.Dispose();
        }
        _rowCountLayouts.Clear();

        _emptyLayout?.Dispose();
        _emptyLayout = MakeText(EmptyLabel, p.TypeSM, p.TextMuted);

        _referenceLayout?.Dispose();
        _referenceLayout = null;

        if (_placement is not { } placement || placement.IsEmpty)
        {
            return;
        }

        for (var i = 0; i < placement.Ticks.Length; i++)
        {
            var text = FormatTick(placement.Ticks[i].Value);
            _tickLayouts.Add(MakeText(text, p.TypeXS, p.TextMuted, tabular: true));
        }

        if (placement.IsGrouped)
        {
            var maxLabel = placement.CompactRowHeaders
                ? Math.Max(48, placement.PlotRight - placement.PlotLeft - 48)
                : Math.Max(32, placement.RowLabelWidth - 14);
            for (var i = 0; i < placement.Rows.Length; i++)
            {
                var row = placement.Rows[i];
                _rowLayouts.Add(MakeText(row.Label, p.TypeXS, p.TextSecondary, FontWeight.Medium, maxLabel));
                _rowCountLayouts.Add(MakeText(row.Count.ToString(ChartsBMath.EnUs), p.TypeXS, p.TextMuted, tabular: true));
            }
        }

        if (ShowReferenceLine && TryGetReferenceValue(placement, out var refVal, out var refCaption))
        {
            _referenceLayout = MakeText($"{refCaption} {FormatValue(refVal)}", p.TypeXS, p.TextMuted, tabular: true);
        }
    }

    private void RebuildSummaryText()
    {
        var p = _palette;
        _cachedSummaryText = BuildSummaryText();
        _summaryLayout?.Dispose();
        var clearReserve = _activeBrush is not null ? 64.0 : 0.0;
        var maxWidth = Math.Max(80, (Bounds.Width > 0 ? Bounds.Width : _placedSize.Width) - clearReserve);
        _summaryLayout = MakeText(_cachedSummaryText, p.TypeSM, p.Foreground, FontWeight.Medium, maxWidth, tabular: true);
    }

    private void RebuildBrushBadgeText()
    {
        _brushBadgeLayout?.Dispose();
        _brushBadgeLayout = null;
        if (_activeBrush is not { } range || _placement is not { } placement || placement.IsEmpty)
        {
            return;
        }
        var stats = placement.ComputeStats(range);
        var share = placement.Stats.Count > 0 ? (double)stats.Count / placement.Stats.Count : 0;
        var text = $"{stats.Count} · {ChartsBMath.Percent(share, 0)}";
        _brushBadgeLayout = MakeText(text, _palette.TypeXS, _palette.Foreground, FontWeight.Medium, tabular: true);
    }

    private bool TryGetReferenceValue(BeeswarmPlacement placement, out double value, out string caption)
    {
        if (ReferenceValue is { } explicitVal && double.IsFinite(explicitVal))
        {
            if (placement.Scale == BeeswarmScale.Log && explicitVal <= 0)
            {
                value = double.NaN;
                caption = string.Empty;
                return false;
            }
            value = explicitVal;
            caption = string.IsNullOrEmpty(ReferenceLabel) ? "Ref" : ReferenceLabel;
            return true;
        }
        if (double.IsFinite(placement.Stats.Median))
        {
            value = placement.Stats.Median;
            caption = string.IsNullOrEmpty(ReferenceLabel) ? "Median" : ReferenceLabel;
            return true;
        }
        value = double.NaN;
        caption = string.Empty;
        return false;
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

    public override void Render(DrawingContext context)
    {
        var width = Bounds.Width;
        if (width <= 0 || _placement is not { } placement)
        {
            return;
        }
        EnsureText();

        DrawSummaryHeader(context, width);

        if (placement.IsEmpty && _dots.Count == 0)
        {
            DrawEmptyState(context, placement, width);
            return;
        }

        using var revealFade = _reveal.Fade < 0.995 ? context.PushOpacity(_reveal.Fade) : default(DrawingContext.PushedState?);

        DrawGridAndAxis(context, placement, width);
        DrawRows(context, placement);

        Rect brushBand = default;
        Rect brushBadgeRect = default;
        var hasBrush = false;
        if (_activeBrush is { } activeRange && !placement.IsEmpty)
        {
            hasBrush = true;
            brushBand = ComputeBrushRect(placement, activeRange);
            brushBadgeRect = ComputeBrushBadgeRect(placement, brushBand);
        }

        if (ShowReferenceLine && !placement.IsEmpty)
        {
            DrawReferenceLine(context, placement, brushBadgeRect);
        }

        if (hasBrush)
        {
            DrawBrushBackdrop(context, brushBand);
        }

        if (_reveal.IsRevealed)
        {
            DrawDots(context, placement, hasBrush);
        }

        if (hasBrush)
        {
            DrawBrushHandlesAndBadge(context, brushBand, brushBadgeRect);
        }
    }

    private void DrawSummaryHeader(DrawingContext context, double width)
    {
        _clearPillRect = default;
        if (!IsSummaryVisible || _summaryLayout is null)
        {
            return;
        }
        var rowHeight = Math.Max(22, _summaryLayout.Height);
        using (_summaryFade.Value < 0.995 ? context.PushOpacity(_summaryFade.Value) : default(DrawingContext.PushedState?))
        {
            _summaryLayout.Draw(context, new Point(0, (rowHeight - _summaryLayout.Height) * 0.5));
        }

        if (_activeBrush is not null && _clearPillLayout is not null)
        {
            var pillW = Math.Ceiling(_clearPillLayout.WidthIncludingTrailingWhitespace + 16);
            var pillH = Math.Max(22, Math.Ceiling(_clearPillLayout.Height + 6));
            var pillRect = new Rect(Math.Max(0, width - pillW), (rowHeight - pillH) * 0.5, pillW, pillH);
            _clearPillRect = pillRect;

            var bg = _palette.Brush(_palette.Foreground, _clearPillHovered ? 0.09 : 0.045);
            context.DrawRectangle(bg, _palette.Pen(_palette.BorderSubtle, 1), new RoundedRect(pillRect.Deflate(0.5), 6));
            _clearPillLayout.Draw(
                context,
                new Point(
                    pillRect.X + (pillRect.Width - _clearPillLayout.WidthIncludingTrailingWhitespace) * 0.5,
                    pillRect.Y + (pillRect.Height - _clearPillLayout.Height) * 0.5));
        }
    }

    private void DrawEmptyState(DrawingContext context, BeeswarmPlacement placement, double width)
    {
        var baselineY = Math.Floor(placement.PlotBottom) + 0.5;
        context.DrawLine(_palette.Pen(_palette.BorderSubtle, 1), new Point(0, baselineY), new Point(width, baselineY));
        if (_emptyLayout is not null)
        {
            var x = (width - _emptyLayout.WidthIncludingTrailingWhitespace) * 0.5;
            var y = placement.PlotTop + (placement.PlotBottom - placement.PlotTop - _emptyLayout.Height) * 0.5;
            _emptyLayout.Draw(context, new Point(x, y));
        }
    }

    private void DrawGridAndAxis(DrawingContext context, BeeswarmPlacement placement, double width)
    {
        var p = _palette;
        var gridPen = p.Pen(p.BorderSubtle, 1, 0.65);
        var axisPen = p.Pen(p.Border, 1);
        var axisY = Math.Floor(placement.PlotBottom) + 0.5;

        var lastLabelRight = double.NegativeInfinity;
        for (var i = 0; i < placement.Ticks.Length; i++)
        {
            var tick = placement.Ticks[i];
            var tx = Math.Floor(tick.X) + 0.5;
            context.DrawLine(gridPen, new Point(tx, placement.PlotTop), new Point(tx, axisY));
            context.DrawLine(axisPen, new Point(tx, axisY), new Point(tx, axisY + 4));

            if (i < _tickLayouts.Count)
            {
                var label = _tickLayouts[i];
                var lw = label.WidthIncludingTrailingWhitespace;
                var lx = ChartsBMath.Clamp(tick.X - lw * 0.5, 0, Math.Max(0, width - lw));
                if (lx >= lastLabelRight + 8)
                {
                    label.Draw(context, new Point(Math.Round(lx), axisY + 6));
                    lastLabelRight = lx + lw;
                }
            }
        }

        context.DrawLine(axisPen, new Point(placement.PlotLeft, axisY), new Point(placement.PlotRight, axisY));
    }

    private void DrawRows(DrawingContext context, BeeswarmPlacement placement)
    {
        var p = _palette;
        var centerPen = p.Pen(p.BorderSubtle, 1, 0.7);
        var dividerPen = p.Pen(p.BorderSubtle, 1, 0.45);

        for (var r = 0; r < placement.Rows.Length; r++)
        {
            var row = placement.Rows[r];
            if (placement.IsGrouped && r > 0)
            {
                var divY = Math.Floor(row.Top - RowGap * 0.5) + 0.5;
                context.DrawLine(dividerPen, new Point(0, divY), new Point(placement.PlotRight, divY));
            }

            var cy = Math.Floor(row.CenterY) + 0.5;
            context.DrawLine(centerPen, new Point(placement.PlotLeft, cy), new Point(placement.PlotRight, cy));

            if (placement.IsGrouped && r < _rowLayouts.Count && _rowLayouts[r] is { } label)
            {
                var countLayout = r < _rowCountLayouts.Count ? _rowCountLayouts[r] : null;
                if (placement.CompactRowHeaders)
                {
                    var lx = placement.PlotLeft;
                    var ly = row.Top + 1;
                    label.Draw(context, new Point(lx, ly));
                    if (countLayout is not null)
                    {
                        countLayout.Draw(context, new Point(lx + label.WidthIncludingTrailingWhitespace + 6, ly));
                    }
                }
                else
                {
                    var ly = row.CenterY - label.Height * 0.5;
                    label.Draw(context, new Point(0, ly));
                }
            }
        }
    }

    private void DrawReferenceLine(DrawingContext context, BeeswarmPlacement placement, Rect brushBadgeRect)
    {
        if (!TryGetReferenceValue(placement, out var refVal, out _))
        {
            return;
        }
        var rawX = placement.ValueToX(refVal);
        if (rawX < placement.PlotLeft - 1 || rawX > placement.PlotRight + 1)
        {
            return;
        }
        var rx = Math.Floor(rawX) + 0.5;
        var lineTop = placement.PlotTop;

        if (_referenceLayout is { } caption)
        {
            var cw = caption.WidthIncludingTrailingWhitespace;
            var ch = caption.Height;
            var cx = ChartsBMath.Clamp(rawX - cw * 0.5, placement.PlotLeft, Math.Max(placement.PlotLeft, placement.PlotRight - cw));
            var captionRect = new Rect(cx - 4, placement.PlotTop + ReferenceCaptionTopPadding, cw + 8, ch + 2);
            if (brushBadgeRect == default || !captionRect.Intersects(brushBadgeRect.Inflate(4)))
            {
                context.DrawRectangle(_palette.Brush(_palette.Surface, 0.85), null, new RoundedRect(captionRect, 4));
                caption.Draw(context, new Point(cx, placement.PlotTop + ReferenceCaptionTopPadding + 1));
                lineTop = captionRect.Bottom + 2;
            }
        }

        if (_referencePen is not null && lineTop < placement.PlotBottom)
        {
            context.DrawLine(_referencePen, new Point(rx, lineTop), new Point(rx, placement.PlotBottom));
        }
    }

    private Rect ComputeBrushRect(BeeswarmPlacement placement, BeeswarmRange range)
    {
        var x0 = ChartsBMath.Clamp(placement.ValueToX(range.Start), placement.PlotLeft, placement.PlotRight);
        var x1 = ChartsBMath.Clamp(placement.ValueToX(range.End), placement.PlotLeft, placement.PlotRight);
        var left = Math.Min(x0, x1);
        var right = Math.Max(x0, x1);
        return new Rect(left, placement.PlotTop, Math.Max(2, right - left), Math.Max(1, placement.PlotBottom - placement.PlotTop));
    }

    private Rect ComputeBrushBadgeRect(BeeswarmPlacement placement, Rect brushBand)
    {
        if (_brushBadgeLayout is null)
        {
            return default;
        }
        var bw = Math.Ceiling(_brushBadgeLayout.WidthIncludingTrailingWhitespace + BadgePadX * 2);
        var bh = Math.Ceiling(_brushBadgeLayout.Height + BadgePadY * 2);
        var bx = ChartsBMath.Clamp(brushBand.Center.X - bw * 0.5, placement.PlotLeft + 2, Math.Max(placement.PlotLeft + 2, placement.PlotRight - bw - 2));
        return new Rect(bx, placement.PlotTop + 4, bw, bh);
    }

    private void DrawBrushBackdrop(DrawingContext context, Rect band)
    {
        var p = _palette;
        context.DrawRectangle(p.Brush(p.Accent, 0.1), null, new RoundedRect(band, 4));
        var railPen = p.Pen(p.Accent, 1.5, 0.72);
        var leftX = Math.Floor(band.Left) + 0.5;
        var rightX = Math.Floor(band.Right) + 0.5;
        context.DrawLine(railPen, new Point(leftX, band.Top), new Point(leftX, band.Bottom));
        context.DrawLine(railPen, new Point(rightX, band.Top), new Point(rightX, band.Bottom));
    }

    private void DrawBrushHandlesAndBadge(DrawingContext context, Rect band, Rect badgeRect)
    {
        var p = _palette;
        var handleW = Math.Max(4, BrushHandleWidth);
        var handleH = ChartsBMath.Clamp(band.Height * 0.28, 18, 30);
        var handleY = band.Center.Y - handleH * 0.5;
        var radius = handleW * 0.5;

        DrawBrushHandle(context, new Rect(band.Left - handleW * 0.5, handleY, handleW, handleH), radius, _hoverPart == BrushHitPart.StartHandle || _dragMode == BrushDragMode.ResizeStart);
        DrawBrushHandle(context, new Rect(band.Right - handleW * 0.5, handleY, handleW, handleH), radius, _hoverPart == BrushHitPart.EndHandle || _dragMode == BrushDragMode.ResizeEnd);

        if (_brushBadgeLayout is not null && badgeRect.Width > 0)
        {
            context.DrawRectangle(p.Brush(p.SurfaceRaised), p.Pen(p.Border, 1), new RoundedRect(badgeRect.Deflate(0.5), 6));
            _brushBadgeLayout.Draw(context, new Point(badgeRect.X + BadgePadX, badgeRect.Y + BadgePadY));
        }
    }

    private void DrawBrushHandle(DrawingContext context, Rect rect, double radius, bool hot)
    {
        var p = _palette;
        var fill = hot ? p.Brush(p.Accent) : p.Brush(p.SurfaceRaised);
        var stroke = p.Pen(p.Accent, 1.5);
        context.DrawRectangle(fill, stroke, new RoundedRect(rect, radius));
    }

    private void DrawDots(DrawingContext context, BeeswarmPlacement placement, bool hasBrush)
    {
        var p = _palette;
        var activeIndex = EffectiveActiveIndex;
        var isolated = _isolatedCategory;
        var brush = _activeBrush.GetValueOrDefault();
        var separatorPen = p.Pen(p.Surface, 0.75, 0.7);
        var isolatedCategoryIndex = -1;
        if (isolated is not null)
        {
            for (var c = 0; c < placement.Categories.Length; c++)
            {
                if (string.Equals(placement.Categories[c].Key, isolated, StringComparison.Ordinal))
                {
                    isolatedCategoryIndex = c;
                    break;
                }
            }
        }

        var series0 = p.Brush(p.Series(0));
        var series1 = p.Brush(p.Series(1));
        var series2 = p.Brush(p.Series(2));
        var series3 = p.Brush(p.Series(3));
        var dimFactor = isolated is not null ? QuantizeOpacity(IsolatedDimOpacity) : hasBrush ? QuantizeOpacity(BrushDimOpacity) : 1.0;
        IBrush? dim0 = null;
        IBrush? dim1 = null;
        IBrush? dim2 = null;
        IBrush? dim3 = null;
        if (dimFactor < 1.0)
        {
            dim0 = p.Brush(p.Series(0), dimFactor);
            dim1 = p.Brush(p.Series(1), dimFactor);
            dim2 = p.Brush(p.Series(2), dimFactor);
            dim3 = p.Brush(p.Series(3), dimFactor);
        }

        DotVisual? activeVisual = null;

        for (var i = 0; i < _dots.Count; i++)
        {
            var dot = _dots[i];
            if (dot.R <= 0.1 || dot.Alpha <= 0.01)
            {
                continue;
            }
            if (dot.PlacementIndex == activeIndex && activeIndex >= 0)
            {
                activeVisual = dot;
                continue;
            }

            var opacity = dot.Alpha;
            var isDimmed = false;
            if (isolated is not null)
            {
                if (dot.CategoryIndex != isolatedCategoryIndex)
                {
                    opacity *= IsolatedDimOpacity;
                    isDimmed = true;
                }
            }
            else if (hasBrush && dot.PlacementIndex >= 0 && dot.PlacementIndex < placement.Dots.Length)
            {
                if (!brush.Contains(placement.Dots[dot.PlacementIndex].Value))
                {
                    opacity *= BrushDimOpacity;
                    isDimmed = true;
                }
            }

            var q = QuantizeOpacity(opacity);
            if (q <= 0)
            {
                continue;
            }

            IBrush fill;
            if (dot.FixedColor is { } fixedColor)
            {
                fill = q >= 1.0 ? p.Brush(fixedColor) : p.Brush(fixedColor, q);
            }
            else if (q >= 1.0)
            {
                fill = (dot.CategoryIndex & 3) switch
                {
                    0 => series0,
                    1 => series1,
                    2 => series2,
                    _ => series3
                };
            }
            else if (isDimmed && dot.Alpha >= 0.995 && q == dimFactor)
            {
                fill = (dot.CategoryIndex & 3) switch
                {
                    0 => dim0!,
                    1 => dim1!,
                    2 => dim2!,
                    _ => dim3!
                };
            }
            else
            {
                fill = p.Brush(p.Series(dot.CategoryIndex & 3), q);
            }

            var pen = dot.R >= 3.2 && q >= 0.85 ? separatorPen : null;
            context.DrawEllipse(fill, pen, new Point(dot.X, dot.Y), dot.R, dot.R);
        }

        // Draw the hovered or keyboard-focused dot last, with a ring in its own category hue.
        if (activeVisual is not null)
        {
            var hue = activeVisual.FixedColor ?? p.Series(activeVisual.CategoryIndex % 4);
            var center = new Point(activeVisual.X, activeVisual.Y);
            var r = Math.Max(activeVisual.R, 2.5);
            context.DrawEllipse(p.Brush(hue, 0.16), null, center, r + 5.5, r + 5.5);
            context.DrawEllipse(null, p.Pen(hue, 2), center, r + 3.2, r + 3.2);
            if (_focusVisible && IsFocused)
            {
                context.DrawEllipse(null, p.Pen(p.FocusRing, 1.5), center, r + 6.2, r + 6.2);
            }
            context.DrawEllipse(p.Brush(hue), p.Pen(p.Surface, 1.25), center, r, r);
        }
    }

    private void PaintOverlay(DrawingContext context)
    {
        _tooltip.Draw(context, _palette);
    }
}
