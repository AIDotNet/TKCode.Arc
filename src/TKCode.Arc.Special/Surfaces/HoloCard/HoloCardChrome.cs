using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;

namespace TKCode.Arc;

/// <summary>
/// The floating shadow under a <see cref="HoloCard"/>: a box inset 5 % / 3 % from the card with a 42 px blur and a
/// −14 px spread, offset against the tilt and drawn through the same tilt projection as the card (but not the flip,
/// so it keeps its full size while the card spins). Like a CSS outer shadow it is not painted under its own box.
/// </summary>
internal sealed class HoloCardShadow : Control
{
    private const int OpacitySteps = 16;
    private const double ShadowScale = 0.5;

    private Vector _offset = new(0, HoloCardMath.ShadowRestOffsetY);
    private double _alpha = HoloCardMath.ShadowRestAlpha;
    private Vector _renderedOffset = new(double.NaN, double.NaN);
    private double _renderedAlpha = double.NaN;
    private RenderTargetBitmap? _shadowLayer;
    private IImmutableBrush[]? _shadowSteps;
    private ShadowCacheKey _shadowKey;
    private Rect _shadowLocalBounds;
    private bool _rtbUnsupported;

    private readonly record struct ShadowCacheKey(int WidthKey, int HeightKey, int RadiusKey);

    public HoloCardShadow()
    {
        IsHitTestVisible = false;
        ClipToBounds = false;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.LowQuality);
    }

    /// <summary>The shadow's offset in px.</summary>
    public Vector Offset => _offset;

    /// <summary>The shadow's opacity.</summary>
    public double Alpha => _alpha;

    /// <summary>The corner radius of the shadow's box.</summary>
    public double CornerRadius { get; set; } = 22;

    public void Update(Vector offset, double alpha)
    {
        if (offset == _offset && alpha == _alpha)
        {
            return;
        }
        _offset = offset;
        _alpha = alpha;
        if (double.IsNaN(_renderedAlpha)
            || Math.Abs(offset.X - _renderedOffset.X) >= 0.05
            || Math.Abs(offset.Y - _renderedOffset.Y) >= 0.05
            || Math.Abs(alpha - _renderedAlpha) >= 0.002)
        {
            InvalidateVisual();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _shadowLayer?.Dispose();
        _shadowLayer = null;
        _shadowSteps = null;
    }

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        _renderedOffset = _offset;
        _renderedAlpha = _alpha;
        if (size.Width <= 0 || size.Height <= 0 || _alpha <= 0)
        {
            return;
        }
        var box = new Rect(size).Deflate(new Thickness(size.Width * HoloCardMath.ShadowInsetX, size.Height * HoloCardMath.ShadowInsetY));
        var step = Math.Clamp((int)Math.Round(Math.Clamp(_alpha, 0, 1) * OpacitySteps), 0, OpacitySteps);
        if (step <= 0)
        {
            return;
        }
        if (EnsureShadowLayer(box, CornerRadius) is not null && _shadowSteps is not null)
        {
            var dst = new Rect(
                _shadowLocalBounds.X + _offset.X,
                _shadowLocalBounds.Y + _offset.Y,
                _shadowLocalBounds.Width,
                _shadowLocalBounds.Height);
            using (context.PushTransform(Matrix.CreateTranslation(dst.X, dst.Y)))
            {
                context.FillRectangle(_shadowSteps[step], new Rect(0, 0, dst.Width, dst.Height));
            }
            return;
        }
        var shadow = new BoxShadow
        {
            OffsetX = _offset.X,
            OffsetY = _offset.Y,
            Blur = HoloCardMath.ShadowBlur,
            Spread = HoloCardMath.ShadowSpread,
            Color = Color.FromArgb((byte)Math.Round(Math.Clamp(_alpha, 0, 1) * 255), 0, 0, 0),
        };
        context.DrawRectangle(null, null, new RoundedRect(box, CornerRadius), new BoxShadows(shadow));
    }

    private RenderTargetBitmap? EnsureShadowLayer(Rect box, double radius)
    {
        if (_rtbUnsupported || box.Width <= 0 || box.Height <= 0)
        {
            return null;
        }
        var key = new ShadowCacheKey(
            (int)Math.Round(box.Width * 2.0),
            (int)Math.Round(box.Height * 2.0),
            (int)Math.Round(radius * 2.0));
        if (_shadowLayer is not null && _shadowKey == key)
        {
            return _shadowLayer;
        }
        var pad = Math.Ceiling(HoloCardMath.ShadowBlur * 1.5 + Math.Max(0, HoloCardMath.ShadowSpread)) + 4;
        var farOffset = box.Width + (pad * 2) + 16;
        var unitShadow = new BoxShadows(new BoxShadow
        {
            OffsetX = farOffset,
            OffsetY = 0,
            Blur = HoloCardMath.ShadowBlur,
            Spread = HoloCardMath.ShadowSpread,
            Color = Colors.Black,
        });
        var localBounds = new Rect(box.X - pad, box.Y - pad, box.Width + (pad * 2), box.Height + (pad * 2));
        var pixelW = Math.Max(1, (int)Math.Ceiling(localBounds.Width * ShadowScale));
        var pixelH = Math.Max(1, (int)Math.Ceiling(localBounds.Height * ShadowScale));
        RenderTargetBitmap bitmap;
        try
        {
            bitmap = new RenderTargetBitmap(new PixelSize(pixelW, pixelH), new Vector(96, 96));
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or NotImplementedException)
        {
            _rtbUnsupported = true;
            return null;
        }
        using (var ctx = bitmap.CreateDrawingContext())
        using (ctx.PushTransform(Matrix.CreateTranslation(-(localBounds.X + farOffset), -localBounds.Y) * Matrix.CreateScale(ShadowScale, ShadowScale)))
        {
            ctx.DrawRectangle(null, null, new RoundedRect(box, radius), unitShadow);
        }
        var steps = new IImmutableBrush[OpacitySteps + 1];
        var src = new RelativeRect(0, 0, pixelW, pixelH, RelativeUnit.Absolute);
        for (var i = 0; i <= OpacitySteps; i++)
        {
            steps[i] = new ImageBrush(bitmap)
            {
                TileMode = TileMode.None,
                Stretch = Stretch.Fill,
                SourceRect = src,
                DestinationRect = RelativeRect.Fill,
                Opacity = i / (double)OpacitySteps,
            }.ToImmutable();
        }
        _shadowLayer?.Dispose();
        _shadowLayer = bitmap;
        _shadowSteps = steps;
        _shadowKey = key;
        _shadowLocalBounds = localBounds;
        return bitmap;
    }
}

/// <summary>
/// The keyboard focus ring of a <see cref="HoloCard"/>: 2 px, 2 px outside the card, its corners following the card's,
/// drawn through the tilt projection so it leans with the card (an outline on the tilted element in Arc).
/// </summary>
internal sealed class HoloCardFocusRing : Control
{
    /// <summary>The ring's colour.</summary>
    public static readonly StyledProperty<IBrush?> BrushProperty =
        AvaloniaProperty.Register<HoloCardFocusRing, IBrush?>(nameof(Brush));

    private Pen? _pen;

    static HoloCardFocusRing()
    {
        AffectsRender<HoloCardFocusRing>(BrushProperty);
    }

    public HoloCardFocusRing()
    {
        IsHitTestVisible = false;
        ClipToBounds = false;
    }

    public IBrush? Brush
    {
        get => GetValue(BrushProperty);
        set => SetValue(BrushProperty, value);
    }

    /// <summary>The corner radius of the card the ring surrounds.</summary>
    public double CornerRadius { get; set; } = 22;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BrushProperty)
        {
            _pen = Brush is { } brush ? new Pen(brush, 2) : null;
        }
    }

    public override void Render(DrawingContext context)
    {
        if (_pen is null || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }
        // Offset 2, width 2: the stroke's centre line is 3 px outside the card.
        context.DrawRectangle(null, _pen, new RoundedRect(new Rect(Bounds.Size).Inflate(3), CornerRadius + 3));
    }
}
