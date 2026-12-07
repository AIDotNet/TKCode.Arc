using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// Shared static resources reused across every <see cref="FolderStack"/> instance to avoid per-instance native cursor
/// handles, duplicate blur effects, and repeated vector geometry builds.
/// </summary>
internal static class FolderStackSharedResources
{
    public static readonly Cursor HandCursor = new(StandardCursorType.Hand);
    public static readonly VolatileBackdropEffectCache VolatileBackdropCache = new();
    public static readonly ImmutableBlurEffect DefaultFlapBlur = new(14);
}

/// <summary>
/// Custom stage panel that owns the folder back plate, pooled photo cards, frosted glass front flap, folder trigger,
/// label, preview scrim, and preview chrome. Every animated part is arranged once at its natural box and positioned
/// exclusively via <see cref="MatrixTransform"/> or <see cref="Visual.Opacity"/>, avoiding layout invalidation during
/// motion.
/// </summary>
internal sealed class FolderStackStage : Panel
{
    private static readonly Size s_cardSize = new(FolderStackGeometry.CardWidth, FolderStackGeometry.CardHeight);
    private static readonly Rect s_cardRect = new(0, 0, FolderStackGeometry.CardWidth, FolderStackGeometry.CardHeight);
    private static readonly Size s_backSize = new(FolderStackGeometry.BackWidth, FolderStackGeometry.BackHeight + 12);
    private static readonly Rect s_backRect = new(0, 0, FolderStackGeometry.BackWidth, FolderStackGeometry.BackHeight + 12);
    private static readonly Size s_flapSize = new(FolderStackGeometry.FrontWidth, FolderStackGeometry.FrontHeight);
    private static readonly Rect s_flapRect = new(0, 0, FolderStackGeometry.FrontWidth, FolderStackGeometry.FrontHeight);
    private static readonly Size s_triggerSize = new(FolderStackGeometry.TriggerWidth, FolderStackGeometry.TriggerHeight);

    internal FolderStack? Owner { get; set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : FolderStackGeometry.DefaultStageWidth;
        var height = double.IsFinite(availableSize.Height) ? availableSize.Height : FolderStackGeometry.DefaultStageHeight;
        var stageSize = new Size(width, height);

        var children = Children;
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            if (child is FolderStackCard)
            {
                if (!child.IsVisible)
                {
                    continue;
                }
                child.Measure(s_cardSize);
            }
            else if (child is FolderStackBack)
            {
                child.Measure(s_backSize);
            }
            else if (child is FolderStackFlap)
            {
                child.Measure(s_flapSize);
            }
            else if (child is FolderStackTrigger)
            {
                child.Measure(s_triggerSize);
            }
            else
            {
                child.Measure(stageSize);
            }
        }

        return stageSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var anchorX = finalSize.Width * 0.5;
        var anchorY = FolderStackGeometry.AnchorY(finalSize.Height);
        var fullRect = new Rect(finalSize);

        var children = Children;
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            if (child is FolderStackCard)
            {
                if (!child.IsVisible)
                {
                    continue;
                }
                child.Arrange(s_cardRect);
            }
            else if (child is FolderStackBack)
            {
                child.Arrange(s_backRect);
            }
            else if (child is FolderStackFlap)
            {
                child.Arrange(s_flapRect);
            }
            else if (child is FolderStackTrigger)
            {
                child.Arrange(new Rect(
                    anchorX - FolderStackGeometry.TriggerWidth * 0.5,
                    anchorY + FolderStackGeometry.TriggerTopOffset,
                    FolderStackGeometry.TriggerWidth,
                    FolderStackGeometry.TriggerHeight));
            }
            else
            {
                child.Arrange(fullRect);
            }
        }

        Owner?.OnStageViewportChanged(finalSize);
        return finalSize;
    }
}

/// <summary>
/// The tinted folder back plate and top-left tab. Draws a single cached rounded silhouette with OKLab accent tint and
/// 1px inset edge; scales vertically from its bottom hinge via <see cref="Transform"/> with zero layout work.
/// </summary>
internal sealed class FolderStackBack : Control
{
    private const double TabWidth = 74;
    private const double TabHeight = 12;
    private static readonly Size s_defaultSize = new(FolderStackGeometry.BackWidth, FolderStackGeometry.BackHeight + TabHeight);
    private static readonly StreamGeometry s_defaultSilhouette = BuildFolderPath(s_defaultSize.Width, s_defaultSize.Height, 0);
    private static readonly StreamGeometry s_defaultEdgeGeometry = BuildFolderPath(s_defaultSize.Width, s_defaultSize.Height, 0.5);

    private IImmutableBrush? _fillBrush;
    private ImmutablePen? _edgePen;
    private StreamGeometry? _silhouette;
    private StreamGeometry? _edgeGeometry;
    private Size _cachedSize;
    private bool _brushesValid;

    static FolderStackBack()
    {
        IsHitTestVisibleProperty.OverrideDefaultValue<FolderStackBack>(false);
        ClipToBoundsProperty.OverrideDefaultValue<FolderStackBack>(false);
    }

    public FolderStackBack()
    {
        RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Absolute);
        RenderTransform = Transform;
        ZIndex = 0;
    }

    private Matrix _lastMatrix = Matrix.Identity;

    internal MatrixTransform Transform { get; } = new();

    internal void SetTransform(in Matrix matrix)
    {
        if (_lastMatrix != matrix)
        {
            _lastMatrix = matrix;
            Transform.Matrix = matrix;
        }
    }

    internal FolderStack? Owner { get; set; }

    internal void InvalidateAppearance()
    {
        _brushesValid = false;
        InvalidateVisual();
    }

    private void EnsureBrushes()
    {
        if (_brushesValid)
        {
            return;
        }
        _brushesValid = true;
        var owner = Owner;
        var isDark = owner?.IsDarkTheme ?? false;
        var baseColor = owner?.ReadTokenColor(FolderStackTokenKind.BackBaseColor,
            isDark ? Oklch.ToColor(0.26, 0, 0) : Oklch.ToColor(0.97, 0, 0))
            ?? (isDark ? Oklch.ToColor(0.26, 0, 0) : Oklch.ToColor(0.97, 0, 0));
        var accent = owner is not null
            ? ArcTokens.GetColor(owner, ArcDesignTokenKind.Accent)
            : Color.FromRgb(0x3B, 0x82, 0xF6);
        var mixWeight = isDark ? 0.44 : 0.22;
        var fillColor = Oklch.MixOklab(baseColor, accent, mixWeight);
        _fillBrush = new ImmutableSolidColorBrush(fillColor);

        var edgeColor = owner?.ReadTokenColor(FolderStackTokenKind.BackEdgeColor,
            isDark ? Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x12, 0x00, 0x00, 0x00))
            ?? Color.FromArgb(0x12, 0x00, 0x00, 0x00);
        _edgePen = edgeColor.A > 0 ? new ImmutablePen(new ImmutableSolidColorBrush(edgeColor), 1.0) : null;
    }

    private void EnsureGeometry(Size size)
    {
        if (_silhouette is not null && _cachedSize == size)
        {
            return;
        }
        _cachedSize = size;
        if (size == s_defaultSize)
        {
            _silhouette = s_defaultSilhouette;
            _edgeGeometry = s_defaultEdgeGeometry;
            return;
        }
        _silhouette = BuildFolderPath(size.Width, size.Height, 0);
        _edgeGeometry = BuildFolderPath(size.Width, size.Height, 0.5);
    }

    /// <summary>
    /// Builds one continuous folder back silhouette matching the CSS back plate (<c>6 18 18 18</c> radii) seamlessly
    /// joined with the top-left tab (<c>74×20</c>, top radii <c>10 12 0 0</c> rising 12px above the body top).
    /// </summary>
    private static StreamGeometry BuildFolderPath(double width, double height, double inset)
    {
        var left = inset;
        var right = Math.Max(left + 1, width - inset);
        var top = inset;
        var bodyTop = TabHeight + inset;
        var bottom = Math.Max(bodyTop + 1, height - inset);
        var tabRight = Math.Min(right - 18, TabWidth - inset);

        const double rTabTl = 10;
        const double rTabTr = 12;
        const double rBodyTr = 18;
        const double rBodyBr = 18;
        const double rBodyBl = 18;

        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            ctx.BeginFigure(new Point(left, top + rTabTl), true);
            ctx.ArcTo(new Point(left + rTabTl, top), new Size(rTabTl, rTabTl), 0, false, SweepDirection.Clockwise);
            ctx.LineTo(new Point(tabRight - rTabTr, top));
            ctx.ArcTo(new Point(tabRight, top + rTabTr), new Size(rTabTr, rTabTr), 0, false, SweepDirection.Clockwise);
            if (top + rTabTr < bodyTop)
            {
                ctx.LineTo(new Point(tabRight, bodyTop));
            }
            ctx.LineTo(new Point(right - rBodyTr, bodyTop));
            ctx.ArcTo(new Point(right, bodyTop + rBodyTr), new Size(rBodyTr, rBodyTr), 0, false, SweepDirection.Clockwise);
            ctx.LineTo(new Point(right, bottom - rBodyBr));
            ctx.ArcTo(new Point(right - rBodyBr, bottom), new Size(rBodyBr, rBodyBr), 0, false, SweepDirection.Clockwise);
            ctx.LineTo(new Point(left + rBodyBl, bottom));
            ctx.ArcTo(new Point(left, bottom - rBodyBl), new Size(rBodyBl, rBodyBl), 0, false, SweepDirection.Clockwise);
            ctx.EndFigure(true);
        }
        return geom;
    }

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }
        EnsureBrushes();
        EnsureGeometry(size);
        if (_silhouette is not null && _fillBrush is not null)
        {
            context.DrawGeometry(_fillBrush, null, _silhouette);
        }
        if (_edgeGeometry is not null && _edgePen is not null)
        {
            context.DrawGeometry(null, _edgePen, _edgeGeometry);
        }
    }
}

/// <summary>
/// The frosted glass front flap (<c>196×108</c>, radii <c>14 14 18 18</c>) that hinges forward in 3D perspective
/// (<c>perspective(520) rotateX(-34deg)</c>). Uses native compositor <see cref="Visual.BackdropEffect"/> clipped to
/// the rounded flap when transparency is allowed, relaxes the backdrop cache when idle for zero resting blur cost,
/// and switches to an opaque <c>SurfaceRaised</c> fill under <c>ReduceTransparency</c>.
/// </summary>
internal sealed class FolderStackFlap : Control
{
    private static readonly CornerRadius s_flapRadius = new(14, 14, 18, 18);
    private static readonly CornerRadius s_flapInnerRadius = new(13.5, 13.5, 17.5, 17.5);
    private static readonly Size s_defaultSize = new(FolderStackGeometry.FrontWidth, FolderStackGeometry.FrontHeight);
    private static readonly StreamGeometry s_defaultClip = BuildRoundedRectGeometry(s_defaultSize, s_flapRadius);

    private readonly FlapFrostLayer _frost;
    private readonly FlapSurfaceLayer _surface;
    private IEffect? _blurEffect;
    private double _cachedBlurRadius = -1;
    private bool _reduceTransparency;
    private bool _isAnimating;

    static FolderStackFlap()
    {
        IsHitTestVisibleProperty.OverrideDefaultValue<FolderStackFlap>(false);
        ClipToBoundsProperty.OverrideDefaultValue<FolderStackFlap>(false);
    }

    public FolderStackFlap()
    {
        RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Absolute);
        RenderTransform = Transform;
        ZIndex = 50;

        _frost = new FlapFrostLayer();
        _surface = new FlapSurfaceLayer(this);

        VisualChildren.Add(_frost);
        VisualChildren.Add(_surface);
        LogicalChildren.Add(_frost);
        LogicalChildren.Add(_surface);
    }

    private Matrix _lastMatrix = Matrix.Identity;

    internal MatrixTransform Transform { get; } = new();

    internal void SetTransform(in Matrix matrix)
    {
        if (_lastMatrix != matrix)
        {
            _lastMatrix = matrix;
            Transform.Matrix = matrix;
        }
    }

    internal FolderStack? Owner { get; set; }

    internal bool ReduceTransparency
    {
        get => _reduceTransparency;
        set
        {
            if (_reduceTransparency == value)
            {
                return;
            }
            _reduceTransparency = value;
            UpdateBackdrop();
            _surface.InvalidateAppearance();
        }
    }

    internal void SetAnimating(bool animating)
    {
        if (_isAnimating == animating)
        {
            return;
        }
        _isAnimating = animating;
        if (!_reduceTransparency && _frost.IsVisible)
        {
            _frost.BackdropEffectCache = animating ? FolderStackSharedResources.VolatileBackdropCache : null;
        }
    }

    internal void InvalidateAppearance()
    {
        UpdateBackdrop();
        _surface.InvalidateAppearance();
    }

    private void UpdateBackdrop()
    {
        if (_reduceTransparency)
        {
            if (_frost.IsVisible)
            {
                _frost.IsVisible = false;
            }
            _frost.BackdropEffect = null;
            _frost.BackdropEffectCache = null;
            return;
        }

        var radius = Owner?.ReadTokenDouble(FolderStackTokenKind.FlapBlurRadius, 14) ?? 14;
        if (Math.Abs(radius - _cachedBlurRadius) > 0.01)
        {
            _cachedBlurRadius = radius;
            _blurEffect = radius <= 0
                ? null
                : Math.Abs(radius - 14.0) < 0.01
                    ? FolderStackSharedResources.DefaultFlapBlur
                    : (radius <= ArcBlur.MaxRadius ? ArcBlur.Get(radius) : new ImmutableBlurEffect(radius));
        }

        var visible = _blurEffect is not null;
        if (_frost.IsVisible != visible)
        {
            _frost.IsVisible = visible;
        }
        if (!ReferenceEquals(_frost.BackdropEffect, _blurEffect))
        {
            _frost.BackdropEffect = _blurEffect;
        }
        var targetCache = _isAnimating ? FolderStackSharedResources.VolatileBackdropCache : null;
        if (!ReferenceEquals(_frost.BackdropEffectCache, targetCache))
        {
            _frost.BackdropEffectCache = targetCache;
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _frost.Measure(availableSize);
        _surface.Measure(availableSize);
        return availableSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var rect = new Rect(finalSize);
        _frost.Arrange(rect);
        _surface.Arrange(rect);
        return finalSize;
    }

    private sealed class FlapFrostLayer : Control
    {
        private Size _cachedSize;

        static FlapFrostLayer()
        {
            IsHitTestVisibleProperty.OverrideDefaultValue<FlapFrostLayer>(false);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            if (_cachedSize != finalSize)
            {
                _cachedSize = finalSize;
                Clip = finalSize == s_defaultSize
                    ? s_defaultClip
                    : BuildRoundedRectGeometry(finalSize, s_flapRadius);
            }
            return finalSize;
        }
    }

    private sealed class FlapSurfaceLayer : Control
    {
        private readonly FolderStackFlap _flap;
        private IImmutableBrush? _glassFill;
        private IImmutableBrush? _solidFill;
        private IImmutableBrush? _sheenBrush;
        private ImmutablePen? _edgePen;
        private ImmutablePen? _topHighlightPen;
        private BoxShadows _shadow;
        private Size _cachedRectSize;
        private RoundedRect _outerShape;
        private RoundedRect _innerShape;
        private Rect _sheenRect;
        private Point _highlightStart;
        private Point _highlightEnd;
        private bool _brushesValid;

        static FlapSurfaceLayer()
        {
            IsHitTestVisibleProperty.OverrideDefaultValue<FlapSurfaceLayer>(false);
            ClipToBoundsProperty.OverrideDefaultValue<FlapSurfaceLayer>(false);
        }

        public FlapSurfaceLayer(FolderStackFlap flap)
        {
            _flap = flap;
        }

        public void InvalidateAppearance()
        {
            _brushesValid = false;
            InvalidateVisual();
        }

        private void EnsureGeometry(Size size)
        {
            if (_cachedRectSize == size)
            {
                return;
            }
            _cachedRectSize = size;
            var bounds = new Rect(size);
            _outerShape = new RoundedRect(bounds, s_flapRadius);
            _innerShape = new RoundedRect(bounds.Deflate(0.5), s_flapInnerRadius);
            _sheenRect = new Rect(0, 0, size.Width, size.Height * 0.55);
            _highlightStart = new Point(s_flapRadius.TopLeft * 0.4, 0.5);
            _highlightEnd = new Point(size.Width - s_flapRadius.TopRight * 0.4, 0.5);
        }

        private void EnsureBrushes()
        {
            if (_brushesValid)
            {
                return;
            }
            _brushesValid = true;
            var owner = _flap.Owner;
            var isDark = owner?.IsDarkTheme ?? false;

            var glassColor = owner?.ReadTokenColor(FolderStackTokenKind.GlassFillColor,
                isDark ? Oklch.ToColor(0.22, 0, 0, 0.58) : Color.FromArgb(0x9E, 0xFF, 0xFF, 0xFF))
                ?? Color.FromArgb(0x9E, 0xFF, 0xFF, 0xFF);
            var edgeColor = owner?.ReadTokenColor(FolderStackTokenKind.GlassEdgeColor,
                isDark ? Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x14, 0x00, 0x00, 0x00))
                ?? Color.FromArgb(0x14, 0x00, 0x00, 0x00);
            var highlightColor = owner?.ReadTokenColor(FolderStackTokenKind.GlassHighlightColor,
                isDark ? Color.FromArgb(0x29, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF))
                ?? Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF);
            var solidColor = owner is not null
                ? ArcTokens.GetColor(owner, ArcDesignTokenKind.SurfaceRaised)
                : (isDark ? Color.FromRgb(0x26, 0x26, 0x26) : Colors.White);

            _glassFill = new ImmutableSolidColorBrush(glassColor);
            _solidFill = new ImmutableSolidColorBrush(solidColor);
            _edgePen = edgeColor.A > 0 ? new ImmutablePen(new ImmutableSolidColorBrush(edgeColor), 1.0) : null;
            _topHighlightPen = highlightColor.A > 0 ? new ImmutablePen(new ImmutableSolidColorBrush(highlightColor), 1.0) : null;

            // Matches `.front:before { inset: 0 0 45%; background: linear-gradient(to bottom, var(--folder-highlight), transparent); opacity: .35; }`
            var sheenTop = Color.FromArgb((byte)Math.Round(highlightColor.A * 0.35), highlightColor.R, highlightColor.G, highlightColor.B);
            var sheenBottom = Color.FromArgb(0, highlightColor.R, highlightColor.G, highlightColor.B);
            _sheenBrush = new ImmutableLinearGradientBrush(
                [new ImmutableGradientStop(0, sheenTop), new ImmutableGradientStop(1, sheenBottom)],
                startPoint: new RelativePoint(0.5, 0, RelativeUnit.Relative),
                endPoint: new RelativePoint(0.5, 1, RelativeUnit.Relative));

            _shadow = owner?.ReadTokenBoxShadows(FolderStackTokenKind.FlapShadow) ?? default;
        }

        public override void Render(DrawingContext context)
        {
            var size = Bounds.Size;
            if (size.Width <= 0 || size.Height <= 0)
            {
                return;
            }
            EnsureBrushes();
            EnsureGeometry(size);
            if (_shadow.Count > 0)
            {
                // Drawn outside the shape only, above the frost so the frost never blurs the flap's own shadow.
                context.DrawRectangle(Brushes.Transparent, null, _outerShape, _shadow);
            }

            if (_flap._reduceTransparency)
            {
                context.DrawRectangle(_solidFill, null, _outerShape);
            }
            else
            {
                context.DrawRectangle(_glassFill, null, _outerShape);
                using (context.PushClip(_outerShape))
                {
                    if (_sheenBrush is not null)
                    {
                        context.FillRectangle(_sheenBrush, _sheenRect);
                    }
                    if (_topHighlightPen is not null)
                    {
                        // Matches `inset 0 1px 0 var(--folder-highlight)`.
                        context.DrawLine(_topHighlightPen, _highlightStart, _highlightEnd);
                    }
                }
            }

            if (_edgePen is not null)
            {
                context.DrawRectangle(null, _edgePen, _innerShape);
            }
        }
    }

    internal static StreamGeometry BuildRoundedRectGeometry(Size size, CornerRadius r)
    {
        var w = Math.Max(0, size.Width);
        var h = Math.Max(0, size.Height);
        var tl = Math.Min(r.TopLeft, Math.Min(w, h) * 0.5);
        var tr = Math.Min(r.TopRight, Math.Min(w, h) * 0.5);
        var br = Math.Min(r.BottomRight, Math.Min(w, h) * 0.5);
        var bl = Math.Min(r.BottomLeft, Math.Min(w, h) * 0.5);

        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            ctx.BeginFigure(new Point(tl, 0), true);
            ctx.LineTo(new Point(w - tr, 0));
            if (tr > 0)
            {
                ctx.ArcTo(new Point(w, tr), new Size(tr, tr), 0, false, SweepDirection.Clockwise);
            }
            ctx.LineTo(new Point(w, h - br));
            if (br > 0)
            {
                ctx.ArcTo(new Point(w - br, h), new Size(br, br), 0, false, SweepDirection.Clockwise);
            }
            ctx.LineTo(new Point(bl, h));
            if (bl > 0)
            {
                ctx.ArcTo(new Point(0, h - bl), new Size(bl, bl), 0, false, SweepDirection.Clockwise);
            }
            ctx.LineTo(new Point(0, tl));
            if (tl > 0)
            {
                ctx.ArcTo(new Point(tl, 0), new Size(tl, tl), 0, false, SweepDirection.Clockwise);
            }
            ctx.EndFigure(true);
        }
        return geom;
    }
}

/// <summary>
/// One pooled photo card inside <see cref="FolderStack"/>. Arranged once at <c>200×250</c>, moved exclusively via
/// <see cref="Transform"/>, shares theme-level shadow and rim resources from its owning <see cref="FolderStack"/>,
/// clips the async-decoded <see cref="ArcImage"/> to <c>RadiusStep22</c>, lazily builds placeholder brushes only when
/// an image is not yet loaded, and attaches a <see cref="LazyFocusRing"/> on first keyboard focus.
/// </summary>
internal sealed class FolderStackCard : Control
{
    private static readonly Color[] s_placeholderPalette =
    [
        Color.FromRgb(0xC9, 0x6A, 0x4B),
        Color.FromRgb(0x3D, 0x7A, 0x68),
        Color.FromRgb(0x5C, 0x8A, 0xA6),
        Color.FromRgb(0xD4, 0x9B, 0x3E),
        Color.FromRgb(0x8C, 0x5A, 0x7A),
        Color.FromRgb(0x6E, 0x7B, 0x6B),
        Color.FromRgb(0xB8, 0x7D, 0x5E)
    ];

    private readonly Border _clipFrame;
    private readonly ArcImage _image;
    private readonly LazyFocusRing _focusRing;
    private FolderStackItem? _item;
    private string? _boundAccessibleName;
    private int _slotIndex;
    private bool _hasFocusRing;
    private Control? _focusRingVisual;
    private IImmutableBrush? _placeholderBrush;
    private IImmutableBrush? _placeholderAccentBrush;
    private bool _placeholderValid;
    private CornerRadius _cornerRadius = new(22);
    private Size _cachedShapeSize;
    private RoundedRect _outerShape;
    private RoundedRect _ringShape;
    private int _cachedSeed;

    static FolderStackCard()
    {
        ClipToBoundsProperty.OverrideDefaultValue<FolderStackCard>(false);
        FocusAdornerProperty.OverrideDefaultValue<FolderStackCard>(null);
        CursorProperty.OverrideDefaultValue<FolderStackCard>(FolderStackSharedResources.HandCursor);
    }

    public FolderStackCard()
    {
        RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Absolute);
        RenderTransform = Transform;

        _image = new ArcImage
        {
            Stretch = Stretch.UniformToFill,
            IsHitTestVisible = false
        };
        _image.PropertyChanged += (_, e) =>
        {
            if (e.Property == ArcImage.IsImageLoadedProperty)
            {
                InvalidateVisual();
            }
        };

        _clipFrame = new Border
        {
            ClipToBounds = true,
            IsHitTestVisible = false,
            Child = _image
        }.BindCornerRadius(ArcDesignTokenKind.RadiusStep22);
        _clipFrame.PropertyChanged += (_, e) =>
        {
            if (e.Property == Border.CornerRadiusProperty)
            {
                _cornerRadius = _clipFrame.CornerRadius;
                _cachedShapeSize = default;
                InvalidateVisual();
            }
        };

        VisualChildren.Add(_clipFrame);
        LogicalChildren.Add(_clipFrame);

        _focusRing = new LazyFocusRing(
            this,
            FolderStackTokens.Key(FolderStackTokenKind.FocusRingMargin),
            ArcDesignTokens.Key(ArcDesignTokenKind.RadiusStep22));
        _focusRing.Attach(
            add: ring =>
            {
                _focusRingVisual = ring;
                _hasFocusRing = true;
                VisualChildren.Add(ring);
                LogicalChildren.Add(ring);
                InvalidateMeasure();
            },
            remove: ring =>
            {
                if (ReferenceEquals(_focusRingVisual, ring))
                {
                    _focusRingVisual = null;
                    _hasFocusRing = false;
                }
                VisualChildren.Remove(ring);
                LogicalChildren.Remove(ring);
            });
    }

    private Matrix _lastMatrix = Matrix.Identity;

    internal MatrixTransform Transform { get; } = new();

    internal void SetTransform(in Matrix matrix)
    {
        if (_lastMatrix != matrix)
        {
            _lastMatrix = matrix;
            Transform.Matrix = matrix;
        }
    }

    internal FolderStack? Owner { get; set; }

    internal FolderStackItem? Item => _item;

    internal int SlotIndex => _slotIndex;

    internal void Bind(FolderStackItem item, int slotIndex, string accessibleName)
    {
        var itemChanged = !ReferenceEquals(_item, item) || _slotIndex != slotIndex;
        _item = item;
        _slotIndex = slotIndex;
        if (_image.Source != item.ImageSource)
        {
            _image.Source = item.ImageSource;
        }
        if (IsEnabled != item.IsEnabled)
        {
            IsEnabled = item.IsEnabled;
        }
        if (!string.Equals(_boundAccessibleName, accessibleName, StringComparison.Ordinal))
        {
            _boundAccessibleName = accessibleName;
            AutomationProperties.SetName(this, accessibleName);
        }
        if (itemChanged)
        {
            _placeholderValid = false;
            _cachedSeed = item.StableSeed(slotIndex);
            InvalidateVisual();
        }
    }

    internal void UpdateAccessibleName(string accessibleName)
    {
        if (!string.Equals(_boundAccessibleName, accessibleName, StringComparison.Ordinal))
        {
            _boundAccessibleName = accessibleName;
            AutomationProperties.SetName(this, accessibleName);
        }
    }

    internal void Unbind()
    {
        _item = null;
        _boundAccessibleName = null;
        _image.Source = null;
        if (IsVisible)
        {
            IsVisible = false;
        }
        if (Focusable)
        {
            Focusable = false;
        }
        if (IsHitTestVisible)
        {
            IsHitTestVisible = false;
        }
    }

    internal void SetInteractive(bool isOpen, bool isPreviewActive, bool isPreviewedCard)
    {
        var enabled = _item?.IsEnabled ?? false;
        var canClick = isOpen && enabled && (!isPreviewActive || isPreviewedCard);
        var focusable = isOpen && !isPreviewActive && enabled;
        if (IsHitTestVisible != canClick)
        {
            IsHitTestVisible = canClick;
        }
        if (Focusable != focusable)
        {
            Focusable = focusable;
        }
        var cursor = (isPreviewedCard || canClick) ? FolderStackSharedResources.HandCursor : Cursor.Default;
        if (!ReferenceEquals(Cursor, cursor))
        {
            Cursor = cursor;
        }
    }

    internal void InvalidateAppearance()
    {
        _placeholderValid = false;
        InvalidateVisual();
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        if (_item is not null && _item.IsEnabled)
        {
            Owner?.OnCardPointerEntered(_slotIndex);
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        Owner?.OnCardPointerExited(_slotIndex);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_item is null || !_item.IsEnabled)
        {
            return;
        }
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            e.Handled = true;
            Owner?.OnCardActivated(_slotIndex, byKeyboard: false);
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _focusRing.Update();
        if (_item is not null && _item.IsEnabled)
        {
            Owner?.OnCardFocused(_slotIndex);
        }
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _focusRing.Update();
        Owner?.OnCardBlurred(_slotIndex);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || _item is null || !_item.IsEnabled)
        {
            return;
        }
        if (e.Key == Key.Enter || e.Key == Key.Space)
        {
            e.Handled = true;
            Owner?.OnCardActivated(_slotIndex, byKeyboard: true);
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _clipFrame.Measure(availableSize);
        if (_hasFocusRing && _focusRingVisual is not null)
        {
            _focusRingVisual.Measure(availableSize);
        }
        return availableSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var rect = new Rect(finalSize);
        _clipFrame.Arrange(rect);
        if (_hasFocusRing && _focusRingVisual is not null)
        {
            _focusRingVisual.Arrange(rect);
        }
        return finalSize;
    }

    private void EnsureShapes(Size size)
    {
        if (_cachedShapeSize == size)
        {
            return;
        }
        _cachedShapeSize = size;
        var bounds = new Rect(size);
        _outerShape = new RoundedRect(bounds, _cornerRadius);
        // 1px outer hairline ring sits 0.5px outside the clipped photo, matching CSS `box-shadow: 0 0 0 1px`.
        _ringShape = new RoundedRect(bounds.Inflate(0.5), new CornerRadius(
            _cornerRadius.TopLeft + 0.5,
            _cornerRadius.TopRight + 0.5,
            _cornerRadius.BottomRight + 0.5,
            _cornerRadius.BottomLeft + 0.5));
    }

    private void EnsurePlaceholderBrushes()
    {
        if (_placeholderValid)
        {
            return;
        }
        _placeholderValid = true;
        var owner = Owner;
        var isDark = owner?.IsDarkTheme ?? false;

        var baseTone = _item?.AccentColor ?? s_placeholderPalette[Math.Abs(_cachedSeed) % s_placeholderPalette.Length];
        var surface = owner?.SharedCardSurfaceColor
            ?? (isDark ? Color.FromRgb(0x28, 0x28, 0x2C) : Color.FromRgb(0xEC, 0xEC, 0xEF));

        var topColor = Oklch.MixOklab(baseTone, surface, isDark ? 0.32 : 0.24);
        var bottomColor = Oklch.MixOklab(baseTone, isDark ? Colors.Black : Colors.White, isDark ? 0.42 : 0.30);
        _placeholderBrush = new ImmutableLinearGradientBrush(
            [new ImmutableGradientStop(0, topColor), new ImmutableGradientStop(1, bottomColor)],
            startPoint: new RelativePoint(0.15, 0, RelativeUnit.Relative),
            endPoint: new RelativePoint(0.85, 1, RelativeUnit.Relative));

        var glowColor = Oklch.WithAlpha(Oklch.MixOklab(baseTone, Colors.White, isDark ? 0.28 : 0.55), isDark ? 0.24 : 0.34);
        _placeholderAccentBrush = new ImmutableSolidColorBrush(glowColor);
    }

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }
        EnsureShapes(size);
        var owner = Owner;
        var shadow = owner?.SharedCardShadow ?? default;
        if (shadow.Count > 0)
        {
            context.DrawRectangle(Brushes.Transparent, null, _outerShape, shadow);
        }

        if (!_image.IsImageLoaded)
        {
            EnsurePlaceholderBrushes();
            if (_placeholderBrush is not null)
            {
                context.DrawRectangle(_placeholderBrush, null, _outerShape);
            }
            if (_placeholderAccentBrush is not null)
            {
                using (context.PushClip(_outerShape))
                {
                    var cx = size.Width * (0.28 + (_cachedSeed % 45) * 0.01);
                    var cy = size.Height * (0.26 + ((_cachedSeed >> 4) % 35) * 0.01);
                    var r = size.Width * 0.52;
                    context.DrawEllipse(_placeholderAccentBrush, null, new Point(cx, cy), r, r);
                }
            }
        }

        var edgePen = owner?.SharedCardEdgePen;
        if (edgePen is not null)
        {
            context.DrawRectangle(null, edgePen, _ringShape);
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FolderStackCardAutomationPeer(this);

    private sealed class FolderStackCardAutomationPeer(FolderStackCard owner)
        : ControlAutomationPeer(owner), IInvokeProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

        public void Invoke() => owner.Owner?.OnCardActivated(owner.SlotIndex, byKeyboard: true);
    }
}

/// <summary>
/// The invisible hit target over the folder (<c>200×126</c>, rounded 18px) that receives mouse hover, click, keyboard
/// Enter/Space, and screen-reader <c>ExpandCollapse</c> commands. Uses <see cref="LazyFocusRing"/> so focus visuals
/// are allocated only on first keyboard focus.
/// </summary>
internal sealed class FolderStackTrigger : Control
{
    private readonly LazyFocusRing _focusRing;
    private Control? _focusRingVisual;
    private bool _hasFocusRing;

    static FolderStackTrigger()
    {
        FocusableProperty.OverrideDefaultValue<FolderStackTrigger>(true);
        ClipToBoundsProperty.OverrideDefaultValue<FolderStackTrigger>(false);
        FocusAdornerProperty.OverrideDefaultValue<FolderStackTrigger>(null);
        CursorProperty.OverrideDefaultValue<FolderStackTrigger>(FolderStackSharedResources.HandCursor);
    }

    public FolderStackTrigger()
    {
        ZIndex = 51;
        _focusRing = new LazyFocusRing(
            this,
            FolderStackTokens.Key(FolderStackTokenKind.FocusRingMargin),
            ArcDesignTokens.Key(ArcDesignTokenKind.RadiusStep18));
        _focusRing.Attach(
            add: ring =>
            {
                _focusRingVisual = ring;
                _hasFocusRing = true;
                VisualChildren.Add(ring);
                LogicalChildren.Add(ring);
                InvalidateMeasure();
            },
            remove: ring =>
            {
                if (ReferenceEquals(_focusRingVisual, ring))
                {
                    _focusRingVisual = null;
                    _hasFocusRing = false;
                }
                VisualChildren.Remove(ring);
                LogicalChildren.Remove(ring);
            });
    }

    internal FolderStack? Owner { get; set; }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        Owner?.OnTriggerPointerEntered(e.Pointer.Type);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            e.Handled = true;
            Focus(NavigationMethod.Pointer);
            Owner?.OnTriggerActivated(byPointer: true);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
        {
            return;
        }
        if (e.Key == Key.Enter || e.Key == Key.Space)
        {
            e.Handled = true;
            Owner?.OnTriggerActivated(byPointer: false);
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _focusRing.Update();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _focusRing.Update();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_hasFocusRing && _focusRingVisual is not null)
        {
            _focusRingVisual.Measure(availableSize);
        }
        return availableSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (_hasFocusRing && _focusRingVisual is not null)
        {
            _focusRingVisual.Arrange(new Rect(finalSize));
        }
        return finalSize;
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width > 0 && bounds.Height > 0)
        {
            context.FillRectangle(Brushes.Transparent, bounds);
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FolderStackTriggerAutomationPeer(this);

    private sealed class FolderStackTriggerAutomationPeer(FolderStackTrigger owner)
        : ControlAutomationPeer(owner), IExpandCollapseProvider, IInvokeProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

        public ExpandCollapseState ExpandCollapseState =>
            owner.Owner?.IsOpen == true ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

        public bool ShowsMenu => false;

        public void Expand() => owner.Owner?.Open();

        public void Collapse() => owner.Owner?.Close();

        public void Invoke() => owner.Owner?.OnTriggerActivated(byPointer: false);
    }
}

/// <summary>
/// Blurred preview scrim drawn behind the previewed card (<c>z-index: 60</c>). Uses native compositor
/// <see cref="Visual.BackdropEffect"/> via Core's shared <see cref="ArcBlur"/> cache when visible and transparency is
/// allowed, disables blur completely while hidden or under <c>ReduceTransparency</c>, and closes the preview on click.
/// </summary>
internal sealed class FolderStackScrim : Control
{
    private IImmutableBrush? _fillBrush;
    private IEffect? _blurEffect;
    private double _cachedBlurRadius = -1;
    private double _lastOpacity;
    private bool _reduceTransparency;
    private bool _isAnimating;
    private bool _wasVisible;
    private bool _brushValid;

    static FolderStackScrim()
    {
        CursorProperty.OverrideDefaultValue<FolderStackScrim>(FolderStackSharedResources.HandCursor);
    }

    public FolderStackScrim()
    {
        ZIndex = 60;
        Opacity = 0;
        IsVisible = false;
        IsHitTestVisible = false;
    }

    internal FolderStack? Owner { get; set; }

    internal bool ReduceTransparency
    {
        get => _reduceTransparency;
        set
        {
            if (_reduceTransparency == value)
            {
                return;
            }
            _reduceTransparency = value;
            _brushValid = false;
            UpdateBackdrop();
            InvalidateVisual();
        }
    }

    internal void SetVisualState(double opacity, bool animating)
    {
        var visible = opacity > 0.001;
        if (Math.Abs(_lastOpacity - opacity) > 0.0005)
        {
            _lastOpacity = opacity;
            Opacity = opacity;
        }
        var hitTest = visible && Owner?.SelectedItem is not null;
        if (IsHitTestVisible != hitTest)
        {
            IsHitTestVisible = hitTest;
        }
        var visibilityChanged = _wasVisible != visible;
        if (visibilityChanged)
        {
            _wasVisible = visible;
            IsVisible = visible;
        }
        var animChanged = _isAnimating != animating;
        if (animChanged)
        {
            _isAnimating = animating;
        }
        // Only touch compositor backdrop state when visibility changes or animating changes while visible.
        if (visibilityChanged || (visible && animChanged))
        {
            UpdateBackdrop();
        }
    }

    internal void InvalidateAppearance()
    {
        _brushValid = false;
        if (_wasVisible)
        {
            UpdateBackdrop();
        }
        InvalidateVisual();
    }

    private void UpdateBackdrop()
    {
        if (!_wasVisible || _reduceTransparency)
        {
            if (BackdropEffect is not null)
            {
                BackdropEffect = null;
            }
            if (BackdropEffectCache is not null)
            {
                BackdropEffectCache = null;
            }
            return;
        }

        var radius = Owner?.ReadTokenDouble(FolderStackTokenKind.ScrimBlurRadius, 8) ?? 8;
        if (Math.Abs(radius - _cachedBlurRadius) > 0.01)
        {
            _cachedBlurRadius = radius;
            _blurEffect = radius <= 0
                ? null
                : (radius <= ArcBlur.MaxRadius ? ArcBlur.Get(radius) : new ImmutableBlurEffect(radius));
        }

        if (!ReferenceEquals(BackdropEffect, _blurEffect))
        {
            BackdropEffect = _blurEffect;
        }
        var targetCache = _isAnimating ? FolderStackSharedResources.VolatileBackdropCache : null;
        if (!ReferenceEquals(BackdropEffectCache, targetCache))
        {
            BackdropEffectCache = targetCache;
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            e.Handled = true;
            Owner?.ClosePreview();
        }
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }
        if (!_brushValid)
        {
            _brushValid = true;
            var owner = Owner;
            var kind = _reduceTransparency ? FolderStackTokenKind.ScrimSolidColor : FolderStackTokenKind.ScrimColor;
            var fallback = _reduceTransparency ? Color.FromArgb(0xEB, 0xFA, 0xFA, 0xFA) : Color.FromArgb(0x9E, 0xFA, 0xFA, 0xFA);
            var color = owner?.ReadTokenColor(kind, fallback) ?? fallback;
            _fillBrush = new ImmutableSolidColorBrush(color);
        }
        if (_fillBrush is not null)
        {
            context.FillRectangle(_fillBrush, bounds);
        }
    }
}
