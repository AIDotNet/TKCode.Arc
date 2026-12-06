using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Avalonia.Rendering;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

/// <summary>
/// Zero-footprint layout stage inside <see cref="GooeyMenu"/>: measures children without inflating the menu's own
/// trigger box (<see cref="GooeyMenu.Size"/> × <see cref="GooeyMenu.Size"/>) and arranges the liquid surface over the
/// full reach of the budding bubbles and labels.
/// </summary>
internal sealed class GooeyMenuStage : Panel
{
    internal GooeyMenu? Owner { get; set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        var infinite = new Size(double.PositiveInfinity, double.PositiveInfinity);
        foreach (var child in Children)
        {
            child.Measure(infinite);
        }
        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var owner = Owner;
        var surfaceRect = owner is not null ? owner.ComputeSurfaceBounds(finalSize) : new Rect(finalSize);
        owner?.SetSurfaceBounds(surfaceRect);
        foreach (var child in Children)
        {
            if (child is GooeyMenuSurface)
            {
                child.Arrange(surfaceRect);
            }
            else if (child is TextBlock)
            {
                child.Arrange(new Rect(0, 0, 1, 1));
            }
            else
            {
                // LazyFocusRing Border sits directly around the trigger square.
                child.Arrange(new Rect(finalSize));
            }
        }
        return finalSize;
    }
}

/// <summary>
/// Unclipped rendering and custom hit-testing surface owned by <see cref="GooeyMenu"/>. Only the trigger circle and
/// open action bubbles (plus visible vertical label pills) return true from <see cref="ICustomHitTest.HitTest(Point)"/>, so
/// clicks on empty space around the bubbles pass through and close the menu.
/// </summary>
internal sealed class GooeyMenuSurface : Control, ICustomHitTest
{
    static GooeyMenuSurface()
    {
        ClipToBoundsProperty.OverrideDefaultValue<GooeyMenuSurface>(false);
    }

    internal GooeyMenu? Owner { get; set; }

    public override void Render(DrawingContext context) => Owner?.RenderSurface(context);

    bool ICustomHitTest.HitTest(Point point) => Owner?.HitTestSurface(point) ?? false;
}

public partial class GooeyMenu
{
    private const double GlyphViewBox = 24.0;
    private const double SurfaceShadowPadding = 28.0;
    private const double ShortcutMinWidth = 18.0;
    private const double ShortcutHeight = 18.0;
    private const double ShortcutPaddingX = 5.0;
    private const double ShortcutCornerRadius = 4.0;
    private const double VerticalLabelSlide = 6.0;
    private const double HorizontalLabelSlide = 4.0;

    private StreamGeometry? _liquidGeometry;
    private bool _geometryDirty = true;
    private bool _textLayoutsDirty = true;
    private Rect _surfaceBounds;

    private IPen? _glyphPen;
    private IBrush? _glyphPenBrush;
    private double _glyphPenThickness;

    private IPen? _dangerGlyphPen;
    private IBrush? _dangerGlyphPenBrush;
    private double _dangerGlyphPenThickness;

    private IPen? _labelBorderPen;
    private IBrush? _labelBorderPenBrush;

    private IPen? _focusPen;
    private IBrush? _focusPenBrush;
    private double _focusPenThickness;

    private void MarkGeometryDirty() => _geometryDirty = true;

    private void MarkTextLayoutsDirty() => _textLayoutsDirty = true;

    private void InvalidateSurface() => _surface?.InvalidateVisual();

    internal void SetSurfaceBounds(Rect bounds) => _surfaceBounds = bounds;

    private void DisposeTextLayouts()
    {
        for (var i = 0; i < _slots.Count; i++)
        {
            _slots[i].DisposeLayouts();
        }
        _textLayoutsDirty = true;
    }

    private bool HasActiveBubbles()
    {
        if (IsOpen && _slots.Count > 0)
        {
            return true;
        }
        for (var i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            if (slot.Travel.Value > 0.005 || slot.FadeOpacity > 0.005 || slot.LabelOpacity > 0.005)
            {
                return true;
            }
        }
        return false;
    }

    internal Rect ComputeSurfaceBounds(Size triggerBox)
    {
        var width = triggerBox.Width > 0 ? triggerBox.Width : Size;
        var height = triggerBox.Height > 0 ? triggerBox.Height : Size;
        var pad = SurfaceShadowPadding;

        var minX = -pad;
        var minY = -pad;
        var maxX = width + pad;
        var maxY = height + pad;

        if (!HasActiveBubbles() || _slots.Count == 0)
        {
            return new Rect(minX, minY, maxX - minX, maxY - minY);
        }

        EnsureTextLayouts();

        var center = new Point(width / 2.0, height / 2.0);
        var bubbleR = BubbleBaseRadius * BubbleHoverScale;
        var maxDist = RestDistance(_slots.Count - 1) * 1.18;
        var labelOffset = TokenDouble(GooeyMenuTokenKind.LabelOffset, 12);
        var labelHeight = TokenDouble(GooeyMenuTokenKind.LabelHeight, 28);
        var maxPillWidth = MeasureMaxLabelPillWidth();

        switch (Direction)
        {
            case GooeyMenuDirection.Up:
                minY = Math.Min(minY, center.Y - maxDist - bubbleR - pad);
                ExpandVerticalLabelRoom(center.X, bubbleR, labelOffset, maxPillWidth, pad, ref minX, ref maxX);
                break;
            case GooeyMenuDirection.Down:
                maxY = Math.Max(maxY, center.Y + maxDist + bubbleR + pad);
                ExpandVerticalLabelRoom(center.X, bubbleR, labelOffset, maxPillWidth, pad, ref minX, ref maxX);
                break;
            case GooeyMenuDirection.Left:
                minX = Math.Min(minX, center.X - maxDist - Math.Max(bubbleR, maxPillWidth / 2.0) - pad);
                maxX = Math.Max(maxX, center.X + Math.Max(width / 2.0, maxPillWidth / 2.0) + pad);
                minY = Math.Min(minY, center.Y - bubbleR - labelOffset - labelHeight - pad);
                break;
            case GooeyMenuDirection.Right:
                maxX = Math.Max(maxX, center.X + maxDist + Math.Max(bubbleR, maxPillWidth / 2.0) + pad);
                minX = Math.Min(minX, center.X - Math.Max(width / 2.0, maxPillWidth / 2.0) - pad);
                minY = Math.Min(minY, center.Y - bubbleR - labelOffset - labelHeight - pad);
                break;
        }

        return new Rect(minX, minY, maxX - minX, maxY - minY);
    }

    private void ExpandVerticalLabelRoom(
        double centerX,
        double bubbleR,
        double labelOffset,
        double maxPillWidth,
        double pad,
        ref double minX,
        ref double maxX)
    {
        var placeLeft = PlaceLabelOnLeft();
        var sideExtent = bubbleR + (maxPillWidth > 0 ? labelOffset + maxPillWidth : 0) + pad;
        if (placeLeft)
        {
            minX = Math.Min(minX, centerX - sideExtent);
            maxX = Math.Max(maxX, centerX + bubbleR + pad);
        }
        else
        {
            minX = Math.Min(minX, centerX - bubbleR - pad);
            maxX = Math.Max(maxX, centerX + sideExtent);
        }
    }

    private bool PlaceLabelOnLeft() =>
        (LabelSide == GooeyMenuLabelSide.Start) ^ (FlowDirection == FlowDirection.RightToLeft);

    private double MeasureMaxLabelPillWidth()
    {
        var max = 0.0;
        for (var i = 0; i < _slots.Count; i++)
        {
            var size = MeasureLabelPillSize(_slots[i]);
            if (size.Width > max)
            {
                max = size.Width;
            }
        }
        return max;
    }

    private void EnsureTextLayouts()
    {
        if (!_textLayoutsDirty)
        {
            return;
        }
        _textLayoutsDirty = false;

        var foreground = Foreground ?? Brushes.Black;
        var shortcutForeground = ShortcutForeground ?? foreground;
        var typeface = new Typeface(FontFamily, FontStyle, FontWeight, FontStretch);
        var shortcutTypeface = new Typeface(FontFamily, FontStyle.Normal, FontWeight.Medium, FontStretch);
        var fontSize = FontSize > 0 ? FontSize : 12.0;
        var shortcutSize = Math.Max(10.0, fontSize - 1.0);
        var maxTextWidth = TokenDouble(GooeyMenuTokenKind.LabelMaxWidth, 160);

        for (var i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            slot.DisposeLayouts();

            var label = slot.Item.Label;
            if (!string.IsNullOrWhiteSpace(label))
            {
                slot.LabelLayout = new TextLayout(
                    label,
                    typeface,
                    fontSize,
                    foreground,
                    TextAlignment.Left,
                    TextWrapping.NoWrap,
                    TextTrimming.CharacterEllipsis,
                    null,
                    FlowDirection.LeftToRight,
                    maxTextWidth,
                    double.PositiveInfinity,
                    double.NaN,
                    0,
                    1);
            }

            var shortcut = slot.Item.Shortcut;
            if (!string.IsNullOrWhiteSpace(shortcut))
            {
                slot.ShortcutLayout = new TextLayout(
                    shortcut.Trim().ToUpperInvariant(),
                    shortcutTypeface,
                    shortcutSize,
                    shortcutForeground);
            }
        }
    }

    private Size MeasureLabelPillSize(BubbleSlot slot)
    {
        if (slot.LabelLayout is not { } labelLayout)
        {
            return default;
        }
        var padding = TokenThickness(GooeyMenuTokenKind.LabelPadding, new Thickness(11, 5));
        var minHeight = TokenDouble(GooeyMenuTokenKind.LabelHeight, 28);
        var width = labelLayout.WidthIncludingTrailingWhitespace + padding.Left + padding.Right;
        if (slot.ShortcutLayout is { } shortcutLayout)
        {
            var shortcutGap = TokenDouble(GooeyMenuTokenKind.ShortcutGap, 6);
            var keyWidth = Math.Max(ShortcutMinWidth, shortcutLayout.WidthIncludingTrailingWhitespace + ShortcutPaddingX * 2);
            width += shortcutGap + keyWidth;
        }
        var height = Math.Max(minHeight, labelLayout.Height + padding.Top + padding.Bottom);
        return new Size(Math.Ceiling(width), Math.Ceiling(height));
    }

    private Rect ComputeLabelPillRect(BubbleSlot slot, Point bubbleCenter, double bubbleRadius, bool applySlide)
    {
        var pillSize = MeasureLabelPillSize(slot);
        if (pillSize.Width <= 0 || pillSize.Height <= 0)
        {
            return default;
        }
        var offset = TokenDouble(GooeyMenuTokenKind.LabelOffset, 12);
        var full = applySlide && ArcMotion.IsFull(this);
        var alpha = Math.Clamp(slot.LabelOpacity, 0.0, 1.0);

        if (IsVerticalDirection)
        {
            var slide = full ? (1.0 - alpha) * VerticalLabelSlide : 0.0;
            var y = bubbleCenter.Y - pillSize.Height / 2.0;
            if (PlaceLabelOnLeft())
            {
                var x = bubbleCenter.X - bubbleRadius - offset - pillSize.Width + slide;
                return new Rect(x, y, pillSize.Width, pillSize.Height);
            }
            else
            {
                var x = bubbleCenter.X + bubbleRadius + offset - slide;
                return new Rect(x, y, pillSize.Width, pillSize.Height);
            }
        }
        else
        {
            var slide = full ? (1.0 - alpha) * HorizontalLabelSlide : 0.0;
            var x = bubbleCenter.X - pillSize.Width / 2.0;
            var y = bubbleCenter.Y - bubbleRadius - offset - pillSize.Height + slide;
            return new Rect(x, y, pillSize.Width, pillSize.Height);
        }
    }

    private void EnsureLiquidGeometry()
    {
        if (!_geometryDirty && _liquidGeometry is not null)
        {
            return;
        }
        _geometryDirty = false;
        _hasActiveBridge = false;

        var full = ArcMotion.IsFull(this);
        var triggerCenter = TriggerCenter;
        var triggerRadius = TriggerBaseRadius * _triggerScale.Value;

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.SetFillRule(FillRule.NonZero);
            AddCircle(ctx, triggerCenter, triggerRadius);

            if (full && _slots.Count > 0)
            {
                var count = _slots.Count;
                var gap = Gap;

                // Emit every emerged bubble circle and its metaball bridge to the trigger.
                for (var i = 0; i < count; i++)
                {
                    var slot = _slots[i];
                    if (slot.Travel.Value <= 0.005)
                    {
                        continue;
                    }
                    var ci = ComputeBubbleCenter(i, slot.Travel.Value);
                    var ri = ComputeBubbleRadius(slot);
                    AddCircle(ctx, ci, ri);

                    var triggerReach = GooeyMenuMetaball.BridgeReach(triggerRadius, ri, gap);
                    if (GooeyMenuMetaball.TryComputeBridge(triggerCenter, triggerRadius, ci, ri, triggerReach, out var triggerBridge))
                    {
                        GooeyMenuMetaball.AddTo(ctx, in triggerBridge);
                        _hasActiveBridge = true;
                    }
                }

                // Emit organic metaball bridges between neighbouring bubbles (pull-together fusion & hover bulge).
                for (var i = 0; i < count; i++)
                {
                    var slotA = _slots[i];
                    if (slotA.Travel.Value <= 0.005)
                    {
                        continue;
                    }
                    var ca = ComputeBubbleCenter(i, slotA.Travel.Value);
                    var ra = ComputeBubbleRadius(slotA);
                    for (var j = i + 1; j < count; j++)
                    {
                        var slotB = _slots[j];
                        if (slotB.Travel.Value <= 0.005)
                        {
                            continue;
                        }
                        var cb = ComputeBubbleCenter(j, slotB.Travel.Value);
                        var rb = ComputeBubbleRadius(slotB);
                        var reach = GooeyMenuMetaball.BridgeReach(ra, rb, gap);
                        if (GooeyMenuMetaball.TryComputeBridge(ca, ra, cb, rb, reach, out var pairBridge))
                        {
                            GooeyMenuMetaball.AddTo(ctx, in pairBridge);
                            _hasActiveBridge = true;
                        }
                    }
                }
            }
        }
        _liquidGeometry = geometry;
    }

    private static void AddCircle(StreamGeometryContext ctx, Point center, double radius)
    {
        if (radius <= 0.25)
        {
            return;
        }
        var arcSize = new Size(radius, radius);
        var left = new Point(center.X - radius, center.Y);
        var right = new Point(center.X + radius, center.Y);
        ctx.BeginFigure(left, isFilled: true);
        ctx.ArcTo(right, arcSize, 0, isLargeArc: false, SweepDirection.Clockwise);
        ctx.ArcTo(left, arcSize, 0, isLargeArc: false, SweepDirection.Clockwise);
        ctx.EndFigure(isClosed: true);
    }

    private static bool IsOpaqueBrush(IBrush brush) =>
        brush is not ISolidColorBrush solid || (solid.Color.A == 255 && solid.Opacity >= 0.999);

    internal void RenderSurface(DrawingContext context)
    {
        var liquidBrush = (!IsOpen && _hoveredTarget == HitTrigger && !IsSet(LiquidBrushProperty) && LiquidHoverBrush is { } hoverBrush)
            ? hoverBrush
            : LiquidBrush ?? Brushes.Black;
        var inkBrush = LiquidForeground ?? Brushes.White;
        var dangerBrush = DangerBrush ?? liquidBrush;
        var dangerInkBrush = DangerForeground ?? inkBrush;

        var full = ArcMotion.IsFull(this);
        var triggerCenter = TriggerCenter;
        var triggerRadius = TriggerBaseRadius * _triggerScale.Value;
        var shadow = BubbleShadow;
        var strokeWidth = TokenDouble(GooeyMenuTokenKind.GlyphStrokeThickness, 1.9);

        EnsureTextLayouts();

        using (context.PushTransform(Matrix.CreateTranslation(-_surfaceBounds.X, -_surfaceBounds.Y)))
        {
            // Pass 1: Soft elevation shadows under the trigger and emerged bubbles (only for opaque liquid fills to
            // avoid double-alpha darkening when the unified silhouette paints over them).
            if (shadow.Count > 0 && IsOpaqueBrush(liquidBrush))
            {
                var triggerRect = new Rect(
                    triggerCenter.X - triggerRadius,
                    triggerCenter.Y - triggerRadius,
                    triggerRadius * 2.0,
                    triggerRadius * 2.0);
                context.DrawRectangle(liquidBrush, null, new RoundedRect(triggerRect, triggerRadius), shadow);

                for (var i = 0; i < _slots.Count; i++)
                {
                    var slot = _slots[i];
                    var shadowAlpha = full
                        ? Math.Clamp((slot.Travel.Value - 0.15) / 0.35, 0.0, 1.0)
                        : slot.FadeOpacity;
                    if (shadowAlpha <= 0.01)
                    {
                        continue;
                    }
                    var c = ComputeBubbleCenter(i, slot.Travel.Value);
                    var r = ComputeBubbleRadius(slot);
                    var bubbleRect = new Rect(c.X - r, c.Y - r, r * 2.0, r * 2.0);
                    var fill = (slot.Item.IsDanger && (!full || slot.Travel.Value > 0.65)) ? dangerBrush : liquidBrush;
                    if (shadowAlpha >= 0.999)
                    {
                        context.DrawRectangle(fill, null, new RoundedRect(bubbleRect, r), shadow);
                    }
                    else
                    {
                        using (context.PushOpacity(shadowAlpha))
                        {
                            context.DrawRectangle(fill, null, new RoundedRect(bubbleRect, r), shadow);
                        }
                    }
                }
            }

            // Pass 2: Unified crisp liquid silhouette (analytical metaball union in Full motion; clean circles in Reduced/Off).
            if (full)
            {
                EnsureLiquidGeometry();
                if (_liquidGeometry is not null)
                {
                    context.DrawGeometry(liquidBrush, null, _liquidGeometry);
                }

                // Danger-marked bubbles cross-fade smoothly into the danger fill once clear of the liquid neck.
                for (var i = 0; i < _slots.Count; i++)
                {
                    var slot = _slots[i];
                    if (!slot.Item.IsDanger || slot.Travel.Value <= 0.30)
                    {
                        continue;
                    }
                    var dangerAlpha = Math.Clamp((slot.Travel.Value - 0.30) / 0.45, 0.0, 1.0);
                    var c = ComputeBubbleCenter(i, slot.Travel.Value);
                    var r = ComputeBubbleRadius(slot);
                    if (dangerAlpha >= 0.999)
                    {
                        context.DrawEllipse(dangerBrush, null, c, r, r);
                    }
                    else
                    {
                        using (context.PushOpacity(dangerAlpha))
                        {
                            context.DrawEllipse(dangerBrush, null, c, r, r);
                        }
                    }
                }
            }
            else
            {
                _hasActiveBridge = false;
                context.DrawEllipse(liquidBrush, null, triggerCenter, triggerRadius, triggerRadius);
                for (var i = 0; i < _slots.Count; i++)
                {
                    var slot = _slots[i];
                    if (slot.FadeOpacity <= 0.005)
                    {
                        continue;
                    }
                    var c = ComputeBubbleCenter(i, slot.Travel.Value);
                    var r = ComputeBubbleRadius(slot);
                    var fill = slot.Item.IsDanger ? dangerBrush : liquidBrush;
                    if (slot.FadeOpacity >= 0.999)
                    {
                        context.DrawEllipse(fill, null, c, r, r);
                    }
                    else
                    {
                        using (context.PushOpacity(slot.FadeOpacity))
                        {
                            context.DrawEllipse(fill, null, c, r, r);
                        }
                    }
                }
            }

            // Pass 3: Crisp stroked foreground glyphs above the liquid layer.
            var glyphPen = EnsureGlyphPen(inkBrush, strokeWidth);
            var dangerPen = EnsureDangerGlyphPen(dangerInkBrush, strokeWidth);

            var triggerGlyph = TriggerGlyph ?? ArcIcons.Plus;
            var triggerGlyphSize = TokenDouble(GooeyMenuTokenKind.TriggerGlyphSize, 22) * _triggerScale.Value;
            DrawGlyph(context, triggerGlyph, triggerCenter, triggerGlyphSize, _triggerRotation.Value, glyphPen, opacity: 1.0);

            var itemGlyphSize = TokenDouble(GooeyMenuTokenKind.ItemGlyphSize, 18);
            for (var i = 0; i < _slots.Count; i++)
            {
                var slot = _slots[i];
                if (slot.Item.Glyph is not { } glyph)
                {
                    continue;
                }
                double iconAlpha;
                double iconScale;
                if (full)
                {
                    var emerge = Math.Clamp((slot.Travel.Value - 0.25) / 0.45, 0.0, 1.0);
                    iconAlpha = emerge;
                    iconScale = (0.65 + 0.35 * emerge) * slot.Scale.Value;
                }
                else
                {
                    iconAlpha = slot.FadeOpacity;
                    iconScale = 1.0;
                }
                if (!slot.Item.IsEnabled)
                {
                    iconAlpha *= 0.42;
                }
                if (iconAlpha <= 0.01)
                {
                    continue;
                }
                var c = ComputeBubbleCenter(i, slot.Travel.Value);
                var pen = (slot.Item.IsDanger && (!full || slot.Travel.Value > 0.50)) ? dangerPen : glyphPen;
                DrawGlyph(context, glyph, c, itemGlyphSize * iconScale, rotationDegrees: 0.0, pen, iconAlpha);
            }

            // Pass 4: Keyboard focus ring around the currently focused satellite action bubble.
            if (IsOpen
                && _focusedIndex >= 0
                && _focusedIndex < _slots.Count
                && Classes.Contains(":focus-visible")
                && FocusRingBrush is { } focusBrush)
            {
                var focusSlot = _slots[_focusedIndex];
                var focusCenter = ComputeBubbleCenter(_focusedIndex, focusSlot.Travel.Value);
                var focusThickness = TokenDouble(GooeyMenuTokenKind.FocusRingThickness, 2);
                var focusOffset = TokenDouble(GooeyMenuTokenKind.FocusRingOffset, 3);
                var focusR = ComputeBubbleRadius(focusSlot) + focusOffset + focusThickness / 2.0;
                var focusPen = EnsureFocusPen(focusBrush, focusThickness);
                context.DrawEllipse(null, focusPen, focusCenter, focusR, focusR);
            }

            // Pass 5: Floating label pills.
            DrawLabelPills(context);
        }
    }

    private void DrawLabelPills(DrawingContext context)
    {
        var labelBg = LabelBackground;
        var labelBorder = LabelBorderBrush;
        var labelShadow = LabelShadow;
        var cornerRadius = LabelCornerRadius;
        var padding = TokenThickness(GooeyMenuTokenKind.LabelPadding, new Thickness(11, 5));
        var shortcutGap = TokenDouble(GooeyMenuTokenKind.ShortcutGap, 6);
        var shortcutBg = ShortcutBackground;

        IPen? borderPen = null;
        if (labelBorder is not null)
        {
            if (_labelBorderPen is null || !ReferenceEquals(_labelBorderPenBrush, labelBorder))
            {
                _labelBorderPen = new ImmutablePen(labelBorder.ToImmutable(), 1.0);
                _labelBorderPenBrush = labelBorder;
            }
            borderPen = _labelBorderPen;
        }

        for (var i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            if (slot.LabelOpacity <= 0.01 || slot.LabelLayout is not { } labelLayout)
            {
                continue;
            }
            var c = ComputeBubbleCenter(i, slot.Travel.Value);
            var r = ComputeBubbleRadius(slot);
            var pillRect = ComputeLabelPillRect(slot, c, r, applySlide: true);
            if (pillRect.Width <= 0 || pillRect.Height <= 0)
            {
                continue;
            }
            var radius = Math.Min(cornerRadius.TopLeft, pillRect.Height / 2.0);
            var opacity = slot.LabelOpacity * (slot.Item.IsEnabled ? 1.0 : 0.55);

            using (context.PushOpacity(opacity))
            {
                context.DrawRectangle(labelBg, borderPen, new RoundedRect(pillRect, radius), labelShadow);

                var textX = pillRect.X + padding.Left;
                var textY = pillRect.Y + (pillRect.Height - labelLayout.Height) / 2.0;
                labelLayout.Draw(context, new Point(textX, textY));

                if (slot.ShortcutLayout is { } shortcutLayout)
                {
                    var keyW = Math.Max(ShortcutMinWidth, shortcutLayout.WidthIncludingTrailingWhitespace + ShortcutPaddingX * 2);
                    var keyX = textX + labelLayout.WidthIncludingTrailingWhitespace + shortcutGap;
                    var keyY = pillRect.Y + (pillRect.Height - ShortcutHeight) / 2.0;
                    var keyRect = new Rect(keyX, keyY, keyW, ShortcutHeight);
                    if (shortcutBg is not null)
                    {
                        var keyR = Math.Min(ShortcutCornerRadius, radius);
                        context.DrawRectangle(shortcutBg, null, new RoundedRect(keyRect, keyR));
                    }
                    var scX = keyRect.X + (keyRect.Width - shortcutLayout.WidthIncludingTrailingWhitespace) / 2.0;
                    var scY = keyRect.Y + (keyRect.Height - shortcutLayout.Height) / 2.0;
                    shortcutLayout.Draw(context, new Point(scX, scY));
                }
            }
        }
    }

    private static void DrawGlyph(
        DrawingContext context,
        Geometry glyph,
        Point center,
        double size,
        double rotationDegrees,
        IPen pen,
        double opacity)
    {
        if (size <= 0.5 || opacity <= 0.01)
        {
            return;
        }
        var scale = size / GlyphViewBox;
        var transform = Matrix.CreateTranslation(-GlyphViewBox / 2.0, -GlyphViewBox / 2.0)
                        * Matrix.CreateScale(scale, scale);
        if (Math.Abs(rotationDegrees) > 1e-4)
        {
            transform *= Matrix.CreateRotation(rotationDegrees * Math.PI / 180.0);
        }
        transform *= Matrix.CreateTranslation(center.X, center.Y);

        if (opacity >= 0.999)
        {
            using (context.PushTransform(transform))
            {
                context.DrawGeometry(null, pen, glyph);
            }
            return;
        }
        using (context.PushOpacity(opacity))
        using (context.PushTransform(transform))
        {
            context.DrawGeometry(null, pen, glyph);
        }
    }

    private IPen EnsureGlyphPen(IBrush brush, double thickness)
    {
        if (_glyphPen is null || !ReferenceEquals(_glyphPenBrush, brush) || Math.Abs(_glyphPenThickness - thickness) > 1e-6)
        {
            _glyphPen = new ImmutablePen(brush.ToImmutable(), thickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            _glyphPenBrush = brush;
            _glyphPenThickness = thickness;
        }
        return _glyphPen;
    }

    private IPen EnsureDangerGlyphPen(IBrush brush, double thickness)
    {
        if (_dangerGlyphPen is null || !ReferenceEquals(_dangerGlyphPenBrush, brush) || Math.Abs(_dangerGlyphPenThickness - thickness) > 1e-6)
        {
            _dangerGlyphPen = new ImmutablePen(brush.ToImmutable(), thickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            _dangerGlyphPenBrush = brush;
            _dangerGlyphPenThickness = thickness;
        }
        return _dangerGlyphPen;
    }

    private IPen EnsureFocusPen(IBrush brush, double thickness)
    {
        if (_focusPen is null || !ReferenceEquals(_focusPenBrush, brush) || Math.Abs(_focusPenThickness - thickness) > 1e-6)
        {
            _focusPen = new ImmutablePen(brush.ToImmutable(), thickness);
            _focusPenBrush = brush;
            _focusPenThickness = thickness;
        }
        return _focusPen;
    }
}
