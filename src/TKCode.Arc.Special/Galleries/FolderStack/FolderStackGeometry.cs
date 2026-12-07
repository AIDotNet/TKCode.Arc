using Avalonia;

namespace TKCode.Arc;

/// <summary>
/// Pure, zero-allocation geometry and projection math for <see cref="FolderStack"/>. Every formula matches
/// <c>uiarc.dev/components/folder-stack</c>: responsive fan scale, arc fan poses, hover lift &amp; neighbor nudge,
/// tucked peek poses, preview fit scaling, 2D card affine matrices, and exact 3×3 perspective projection for the
/// bottom-hinged front glass flap.
/// </summary>
internal static class FolderStackGeometry
{
    public const double DefaultStageWidth = 440;
    public const double DefaultStageHeight = 400;
    public const double LabelZoneHeight = 52;
    public const double FrontWidth = 196;
    public const double FrontHeight = 108;
    public const double BackWidth = 188;
    public const double BackLipHeight = 26;
    public const double BackHeight = BackLipHeight + FrontHeight; // 134
    public const double CardWidth = 200;
    public const double CardHeight = 250;
    public const double FlapOpenAngleDegrees = -34;
    public const double BackOpenScaleY = 1.04;
    public const double FlapPerspective = 520;
    public const double TriggerWidth = 200;
    public const double TriggerTopOffset = -18;
    public const double TriggerHeight = 126;

    /// <summary>Responsive fan scale factor: 1.0 at >=460px wide, down to 0.55 on narrow stages.</summary>
    public static double FanScale(double stageWidth)
    {
        var w = stageWidth > 0 && double.IsFinite(stageWidth) ? stageWidth : DefaultStageWidth;
        return Math.Clamp(w / 460.0, 0.55, 1.0);
    }

    /// <summary>Vertical anchor coordinate (top edge of the front flap) in stage space.</summary>
    public static double AnchorY(double stageHeight)
    {
        var h = stageHeight > 0 && double.IsFinite(stageHeight) ? stageHeight : DefaultStageHeight;
        return h - LabelZoneHeight - FrontHeight;
    }

    /// <summary>Uniform scale that fits the 200×250 preview card inside the stage with room for caption and margins.</summary>
    public static double PreviewScale(double stageWidth, double stageHeight)
    {
        var w = stageWidth > 0 && double.IsFinite(stageWidth) ? stageWidth : DefaultStageWidth;
        var h = stageHeight > 0 && double.IsFinite(stageHeight) ? stageHeight : DefaultStageHeight;
        var scale = Math.Min(1.0, Math.Min((h - 96.0) / CardHeight, (w - 40.0) / CardWidth));
        return Math.Max(0.2, scale);
    }

    /// <summary>Top Y coordinate of the preview caption directly below the previewed card.</summary>
    public static double PreviewTitleTop(double stageHeight, double previewScale)
    {
        var h = stageHeight > 0 && double.IsFinite(stageHeight) ? stageHeight : DefaultStageHeight;
        return h / 2.0 - 14.0 + CardHeight * previewScale / 2.0 + 14.0;
    }

    /// <summary>Computes the target pose for card <paramref name="index"/> out of <paramref name="count"/> visible cards.</summary>
    public static FolderCardPose ComputeCardPose(
        int index,
        int count,
        bool isOpen,
        int activeIndex,
        int previewIndex,
        double stageWidth,
        double stageHeight)
    {
        if (previewIndex == index)
        {
            var scale = PreviewScale(stageWidth, stageHeight);
            var anchorY = AnchorY(stageHeight);
            var h = stageHeight > 0 && double.IsFinite(stageHeight) ? stageHeight : DefaultStageHeight;
            return new FolderCardPose(0, h / 2.0 - 14.0 - anchorY, 0, scale);
        }

        var centerOffset = index - (count - 1) / 2.0;

        if (isOpen && previewIndex < 0)
        {
            var fanScale = FanScale(stageWidth);
            var stepDeg = Math.Min(13.0, 56.0 / Math.Max(1, count - 1));
            var nudgeDeg = activeIndex < 0 || activeIndex == index ? 0.0 : 3.5 * Math.Sign(index - activeIndex);
            var angleDeg = centerOffset * stepDeg + nudgeDeg;
            var angleRad = angleDeg * (Math.PI / 180.0);
            var radius = 320.0 * fanScale;
            var (sin, cos) = Math.SinCos(angleRad);
            var isHovered = activeIndex == index;
            var x = sin * radius;
            var y = -(146.0 * fanScale) + radius * (1.0 - cos) - (isHovered ? 16.0 : 0.0);
            var scale = 0.5 * fanScale * (isHovered ? 1.06 : 1.0);
            return new FolderCardPose(x, y, angleDeg, scale);
        }

        // Closed / tucked behind the glass flap (or settled back while another card is in preview).
        var lift = 20.0 - 4.0 * Math.Abs(centerOffset);
        return new FolderCardPose(
            12.0 * centerOffset,
            55.0 - lift,
            4.0 * centerOffset,
            0.44);
    }

    /// <summary>
    /// Computes the stagger delay in seconds for card <paramref name="index"/> when opening into the fan (35ms per step
    /// from center outward) or closing back into the folder (20ms per step from edges inward).
    /// </summary>
    public static double StaggerDelaySeconds(int index, int count, bool fanningOpen)
    {
        var dist = Math.Abs(index - (count - 1) / 2.0);
        return fanningOpen ? 0.035 * dist : Math.Max(0, count / 2.0 - dist) * 0.02;
    }

    /// <summary>
    /// 2D affine matrix placing a <see cref="CardWidth"/>×<see cref="CardHeight"/> card (arranged at local 0,0) with its
    /// center at <c>(anchorX + x, anchorY + y)</c>, scaled by <paramref name="scale"/> and rotated by
    /// <paramref name="rotateDegrees"/>.
    /// </summary>
    public static Matrix CardMatrix(double anchorX, double anchorY, double x, double y, double rotateDegrees, double scale)
    {
        var rad = rotateDegrees * (Math.PI / 180.0);
        var (sin, cos) = Math.SinCos(rad);
        var m11 = scale * cos;
        var m12 = scale * sin;
        var m21 = -scale * sin;
        var m22 = scale * cos;
        const double cx = CardWidth * 0.5;
        const double cy = CardHeight * 0.5;
        var tx = anchorX + x - (cx * m11 + cy * m21);
        var ty = anchorY + y - (cx * m12 + cy * m22);
        return new Matrix(m11, m12, m21, m22, tx, ty);
    }

    /// <summary>
    /// 2D affine matrix placing the folder back plate (arranged at local 0,0 with size <paramref name="width"/>×<paramref name="totalHeight"/>
    /// including tab overhang) anchored at its bottom center and scaled vertically by <paramref name="scaleY"/>.
    /// </summary>
    public static Matrix BackMatrix(double anchorX, double anchorY, double width, double totalHeight, double scaleY)
    {
        // Bottom edge sits at anchorY + FrontHeight; left edge at anchorX - width/2.
        var left = anchorX - width * 0.5;
        var bottom = anchorY + FrontHeight;
        var ty = bottom - totalHeight * scaleY;
        return new Matrix(1, 0, 0, scaleY, left, ty);
    }

    /// <summary>
    /// Exact 3×3 projective matrix matching CSS <c>perspective(d) rotateX(angleDegrees)</c> with
    /// <c>transform-origin: 50% 100%</c> (bottom hinge), then translated to <c>(anchorX - width/2, anchorY)</c>.
    /// A negative angle tilts the top rim forward toward the viewer so it flares outward as the flap falls open.
    /// </summary>
    public static Matrix FlapPerspectiveMatrix(
        double anchorX,
        double anchorY,
        double width,
        double height,
        double angleDegrees,
        double perspective)
    {
        var left = anchorX - width * 0.5;
        var top = anchorY;
        if (Math.Abs(angleDegrees) < 1e-4)
        {
            return new Matrix(1, 0, 0, 1, left, top);
        }

        var d = perspective > 1 && double.IsFinite(perspective) ? perspective : FlapPerspective;
        var rad = angleDegrees * (Math.PI / 180.0);
        var (sin, cos) = Math.SinCos(rad);
        var cx = width * 0.5;
        var cy = height;

        // Local hinge transform before translation by (left, top):
        // W = (d + cy*sin) - v*sin
        // X_local = (d*u - cx*sin*v + cx*cy*sin) / W
        // Y_local = ((d*cos - cy*sin)*v + cy*(d + cy*sin - d*cos)) / W
        // Translating projected (X_local, Y_local) by (left, top) adds left*W to X_h and top*W to Y_h.
        var w0 = d + cy * sin;
        if (Math.Abs(w0) < 1e-6)
        {
            w0 = 1e-6;
        }
        var invW0 = 1.0 / w0;
        var wv = -sin;

        var m11 = d * invW0;
        var m21 = (-cx * sin + left * wv) * invW0;
        var m31 = (cx * cy * sin + left * w0) * invW0;

        var m22 = (d * cos - cy * sin + top * wv) * invW0;
        var m32 = (cy * (w0 - d * cos) + top * w0) * invW0;

        var m23 = wv * invW0;

        return new Matrix(
            m11, 0, 0,
            m21, m22, m23,
            m31, m32, 1);
    }
}
