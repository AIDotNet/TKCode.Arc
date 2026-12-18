using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace TKCode.Arc;

/// <summary>
/// Smooth-stroked <see cref="Decorator"/> used as <c>PART_Border</c> in <see cref="FieldFrame"/> (#274).
/// Avalonia's stock <see cref="Border"/> renders rounded borders by filling an outer-minus-inner path sliver,
/// which produces uneven subpixel thickness along large radii (such as <c>RadiusControl = 18</c>) on 1px strokes.
/// For uniform rounded borders this control strokes an analytic <see cref="RoundedRect"/> with a centered
/// <see cref="IPen"/> and optionally paints a soft low-opacity outer focus halo when <see cref="IsFocusHaloActive"/>
/// is set, matching the smooth visual edge of CSS rounded inputs without adding visual-tree nodes or SaveLayers.
/// Square corners (such as <c>ArcCornerStyle.Square</c> or Pixel theme) and non-uniform borders draw crisp edges.
/// </summary>
internal sealed class FieldFrameBorder : Decorator
{
    private const double FocusHaloWidth = 2.5;
    private const double FocusHaloAlphaScale = 0.12;

    public static readonly StyledProperty<IBrush?> BackgroundProperty =
        Border.BackgroundProperty.AddOwner<FieldFrameBorder>();

    public static readonly StyledProperty<IBrush?> BorderBrushProperty =
        Border.BorderBrushProperty.AddOwner<FieldFrameBorder>();

    public static readonly StyledProperty<Thickness> BorderThicknessProperty =
        Border.BorderThicknessProperty.AddOwner<FieldFrameBorder>();

    public static readonly StyledProperty<CornerRadius> CornerRadiusProperty =
        Border.CornerRadiusProperty.AddOwner<FieldFrameBorder>();

    public static readonly StyledProperty<bool> IsFocusHaloActiveProperty =
        AvaloniaProperty.Register<FieldFrameBorder, bool>(nameof(IsFocusHaloActive));

    public IBrush? Background { get => GetValue(BackgroundProperty); set => SetValue(BackgroundProperty, value); }
    public IBrush? BorderBrush { get => GetValue(BorderBrushProperty); set => SetValue(BorderBrushProperty, value); }
    public Thickness BorderThickness { get => GetValue(BorderThicknessProperty); set => SetValue(BorderThicknessProperty, value); }
    public CornerRadius CornerRadius { get => GetValue(CornerRadiusProperty); set => SetValue(CornerRadiusProperty, value); }
    public bool IsFocusHaloActive { get => GetValue(IsFocusHaloActiveProperty); set => SetValue(IsFocusHaloActiveProperty, value); }

    private IBrush? _cachedBrush;
    private Color _cachedBrushColor;
    private double _cachedBrushOpacity = double.NaN;
    private double _cachedThickness = double.NaN;
    private IPen? _cachedPen;
    private Color _cachedHaloColor;
    private IPen? _cachedHaloPen;

    static FieldFrameBorder()
    {
        AffectsMeasure<FieldFrameBorder>(BorderThicknessProperty);
        AffectsRender<FieldFrameBorder>(
            BackgroundProperty,
            BorderBrushProperty,
            BorderThicknessProperty,
            CornerRadiusProperty,
            IsFocusHaloActiveProperty);
    }

    internal static bool UsesSmoothStroke(Thickness thickness, CornerRadius corners, BoxShadows shadows) =>
        shadows == default &&
        thickness.IsUniform &&
        thickness.Left > 0 &&
        (corners.TopLeft > 0 || corners.TopRight > 0 || corners.BottomRight > 0 || corners.BottomLeft > 0);

    internal static RoundedRect BuildStrokeRect(Size bounds, double thickness, CornerRadius corners)
    {
        var half = thickness * 0.5;
        var rect = new Rect(bounds).Deflate(half);
        var maxR = Math.Max(0, Math.Min(rect.Width, rect.Height) * 0.5);
        static double Inset(double r, double delta, double max) => r <= 0 ? 0 : Math.Clamp(r - delta, 0, max);
        return new RoundedRect(
            rect,
            Inset(corners.TopLeft, half, maxR),
            Inset(corners.TopRight, half, maxR),
            Inset(corners.BottomRight, half, maxR),
            Inset(corners.BottomLeft, half, maxR));
    }

    internal static RoundedRect BuildFocusHaloRect(Size bounds, double haloWidth, CornerRadius corners)
    {
        var expand = haloWidth * 0.5;
        var rect = new Rect(bounds).Inflate(expand);
        var maxR = Math.Max(0, Math.Min(rect.Width, rect.Height) * 0.5);
        static double Expand(double r, double delta, double max) => r <= 0 ? 0 : Math.Clamp(r + delta, 0, max);
        return new RoundedRect(
            rect,
            Expand(corners.TopLeft, expand, maxR),
            Expand(corners.TopRight, expand, maxR),
            Expand(corners.BottomRight, expand, maxR),
            Expand(corners.BottomLeft, expand, maxR));
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var inset = BorderThickness + Padding;
        if (Child is { } child)
        {
            child.Measure(availableSize.Deflate(inset));
            return child.DesiredSize.Inflate(inset);
        }
        return new Size(inset.Left + inset.Right, inset.Top + inset.Bottom);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Child is { } child)
        {
            child.Arrange(new Rect(finalSize).Deflate(BorderThickness + Padding));
        }
        return finalSize;
    }

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        var thickness = BorderThickness;
        var corners = CornerRadius;
        var background = Background;
        var borderBrush = BorderBrush;

        if (UsesSmoothStroke(thickness, corners, default))
        {
            var strokeThickness = thickness.Left;
            var strokeRect = BuildStrokeRect(size, strokeThickness, corners);

            if (IsFocusHaloActive && borderBrush is ISolidColorBrush solid && solid.Color.A > 0)
            {
                var haloColor = Color.FromArgb(
                    (byte)Math.Clamp(Math.Round(solid.Color.A * FocusHaloAlphaScale), 1, 255),
                    solid.Color.R,
                    solid.Color.G,
                    solid.Color.B);
                if (_cachedHaloPen is null || _cachedHaloColor != haloColor)
                {
                    _cachedHaloColor = haloColor;
                    _cachedHaloPen = new ImmutablePen(new ImmutableSolidColorBrush(haloColor), FocusHaloWidth);
                }
                var haloRect = BuildFocusHaloRect(size, FocusHaloWidth, corners);
                context.DrawRectangle(null, _cachedHaloPen, haloRect);
            }

            if (background is not null)
            {
                // Fill to the stroke centerline so the surface never bleeds past the outer half of the antialiased arc.
                context.DrawRectangle(background, null, strokeRect);
            }

            if (borderBrush is not null)
            {
                context.DrawRectangle(null, GetStrokePen(borderBrush, strokeThickness), strokeRect);
            }
            return;
        }

        // Square corners, zero-thickness borders, or non-uniform edges: crisp sharp geometry.
        var fullRect = new Rect(size);
        if (background is not null)
        {
            if (corners == default)
            {
                context.FillRectangle(background, fullRect);
            }
            else
            {
                var maxR = Math.Max(0, Math.Min(size.Width, size.Height) * 0.5);
                context.DrawRectangle(background, null, new RoundedRect(
                    fullRect,
                    Math.Clamp(corners.TopLeft, 0, maxR),
                    Math.Clamp(corners.TopRight, 0, maxR),
                    Math.Clamp(corners.BottomRight, 0, maxR),
                    Math.Clamp(corners.BottomLeft, 0, maxR)));
            }
        }

        if (borderBrush is not null)
        {
            if (thickness.IsUniform && thickness.Left > 0)
            {
                var half = thickness.Left * 0.5;
                context.DrawRectangle(null, GetStrokePen(borderBrush, thickness.Left), fullRect.Deflate(half));
            }
            else
            {
                if (thickness.Top > 0)
                {
                    context.FillRectangle(borderBrush, new Rect(0, 0, size.Width, thickness.Top));
                }
                if (thickness.Bottom > 0)
                {
                    context.FillRectangle(borderBrush, new Rect(0, Math.Max(0, size.Height - thickness.Bottom), size.Width, thickness.Bottom));
                }
                if (thickness.Left > 0)
                {
                    context.FillRectangle(borderBrush, new Rect(0, 0, thickness.Left, size.Height));
                }
                if (thickness.Right > 0)
                {
                    context.FillRectangle(borderBrush, new Rect(Math.Max(0, size.Width - thickness.Right), 0, thickness.Right, size.Height));
                }
            }
        }
    }

    private IPen GetStrokePen(IBrush borderBrush, double strokeThickness)
    {
        var isSolid = borderBrush is ISolidColorBrush;
        var solidColor = isSolid ? ((ISolidColorBrush)borderBrush).Color : default;
        var solidOpacity = isSolid ? borderBrush.Opacity : double.NaN;
        if (_cachedPen is null ||
            !ReferenceEquals(_cachedBrush, borderBrush) ||
            Math.Abs(_cachedThickness - strokeThickness) > 0.001 ||
            (isSolid && (_cachedBrushColor != solidColor || Math.Abs(_cachedBrushOpacity - solidOpacity) > 0.001)))
        {
            _cachedBrush = borderBrush;
            _cachedBrushColor = solidColor;
            _cachedBrushOpacity = solidOpacity;
            _cachedThickness = strokeThickness;
            _cachedPen = isSolid
                ? new ImmutablePen(new ImmutableSolidColorBrush(solidColor, solidOpacity), strokeThickness)
                : new Pen(borderBrush, strokeThickness);
        }
        return _cachedPen;
    }
}
