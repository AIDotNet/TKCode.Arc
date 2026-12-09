using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace TKCode.Arc;

/// <summary>
/// One loop of an illustration's story: actions at times in seconds, built once. The clock passes over them in order;
/// at the end of the loop it wraps and the next loop starts.
/// </summary>
internal sealed class IllustrationScript
{
    private readonly List<(double At, Action Act)> _beats = new();
    private int _next;

    /// <summary>Length of one loop in seconds (at least the last beat).</summary>
    public double Length { get; set; }

    /// <summary>Called when a loop ends, before the next one starts.</summary>
    public Action? Looped { get; set; }

    public void Clear()
    {
        _beats.Clear();
        _next = 0;
        Length = 0;
        Looped = null;
    }

    public void At(double seconds, Action act)
    {
        var index = _beats.FindLastIndex(b => b.At <= seconds) + 1;
        _beats.Insert(index, (seconds, act));
        Length = Math.Max(Length, seconds);
    }

    public void Rewind() => _next = 0;

    /// <summary>Moves <paramref name="time"/> on by <paramref name="seconds"/> and runs the beats it passes.</summary>
    public void Advance(ref double time, double seconds)
    {
        var end = time + seconds;
        while (true)
        {
            while (_next < _beats.Count && _beats[_next].At <= end)
            {
                _beats[_next++].Act();
            }
            if (Length <= 0 || end < Length)
            {
                break;
            }
            // Wrap: the loop is over; carry the remainder into the next loop.
            end -= Length;
            _next = 0;
            Looped?.Invoke();
            if (end <= 0)
            {
                end = 0;
                while (_next < _beats.Count && _beats[_next].At <= 0)
                {
                    _beats[_next++].Act();
                }
                break;
            }
        }
        time = end;
    }
}

/// <summary>
/// Draws an <see cref="Illustration"/>'s scene, scaled uniformly to the width it is given (never above 1) and centred.
/// Hovering reports the scene point under the pointer so the owner can light up a node and its connections.
/// </summary>
internal sealed class IllustrationCanvas : Control
{
    private readonly IllustrationMotionLayer _motion;
    private Illustration? _owner;

    public IllustrationCanvas()
    {
        _motion = new IllustrationMotionLayer(this);
        VisualChildren.Add(_motion);
    }

    /// <summary>Redraws the travelling parts only (packets, busy rings, meters).</summary>
    public void InvalidateMotion() => _motion.InvalidateVisual();

    public Illustration? Owner
    {
        get => _owner;
        set
        {
            _owner = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>The current scale from scene to control coordinates.</summary>
    public double Scale { get; private set; } = 1;

    private Vector _offset;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_owner is null)
        {
            return default;
        }
        var scene = _owner.SceneSize;
        var scale = double.IsInfinity(availableSize.Width) ? 1 : Math.Min(1, availableSize.Width / scene.Width);
        var size = new Size(scene.Width * scale, scene.Height * scale);
        _motion.Measure(size);
        return size;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (_owner is not null)
        {
            var scene = _owner.SceneSize;
            Scale = Math.Max(0.01, Math.Min(1, Math.Min(finalSize.Width / scene.Width, finalSize.Height / scene.Height)));
            _offset = new Vector((finalSize.Width - scene.Width * Scale) / 2, (finalSize.Height - scene.Height * Scale) / 2);
        }
        _motion.Arrange(new Rect(finalSize));
        return finalSize;
    }

    public override void Render(DrawingContext context)
    {
        if (_owner is null)
        {
            return;
        }
        using (context.PushTransform(SceneTransform))
        {
            _owner.RenderStatic(context, Scale);
        }
    }

    public Matrix SceneTransform => Matrix.CreateScale(Scale, Scale) * Matrix.CreateTranslation(_offset.X, _offset.Y);

    /// <summary>
    /// The parts that move every frame, in their own visual: a frame where only packets travel re-records this layer
    /// alone, not the cards, text and lines underneath.
    /// </summary>
    private sealed class IllustrationMotionLayer : Control
    {
        private readonly IllustrationCanvas _canvas;

        public IllustrationMotionLayer(IllustrationCanvas canvas)
        {
            _canvas = canvas;
            IsHitTestVisible = false;
        }

        public override void Render(DrawingContext context)
        {
            if (_canvas._owner is not { } owner)
            {
                return;
            }
            using (context.PushTransform(_canvas.SceneTransform))
            {
                owner.RenderMotion(context, _canvas.Scale);
            }
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (e.Pointer.Type == PointerType.Mouse)
        {
            _owner?.SetHover(ToScene(e.GetPosition(this)));
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _owner?.SetHover(null);
    }

    /// <summary>A point in control coordinates mapped into scene coordinates.</summary>
    public Point ToScene(Point point) => new((point.X - _offset.X) / Scale, (point.Y - _offset.Y) / Scale);
}

/// <summary>The dotted backdrop of an illustration frame (drawn as a single cached tiled brush).</summary>
internal sealed class IllustrationDots : Control
{
    private const double DotRadius = 0.9;
    private const int TileScale = 2;

    public static readonly StyledProperty<IBrush?> DotBrushProperty =
        AvaloniaProperty.Register<IllustrationDots, IBrush?>(nameof(DotBrush));

    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<IllustrationDots, double>(nameof(Spacing), 16);

    public IBrush? DotBrush { get => GetValue(DotBrushProperty); set => SetValue(DotBrushProperty, value); }

    public double Spacing { get => GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }

    private Bitmap? _tileBitmap;
    private ImageBrush? _tileBrush;
    private double _tileSpacing;
    private Color _tileColor;
    private double _tileOpacity;
    private IBrush? _tileNonSolidBrush;

    static IllustrationDots()
    {
        AffectsRender<IllustrationDots>(DotBrushProperty, SpacingProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<IllustrationDots>(false);
    }

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        var spacing = Spacing;
        if (DotBrush is not { } brush || spacing < 4 || size.Width <= 0 || size.Height <= 0)
        {
            return;
        }
        if (brush is ISolidColorBrush solid)
        {
            var opacity = Math.Clamp(solid.Opacity, 0, 1);
            if (solid.Color.A == 0 || opacity <= 0.001)
            {
                return;
            }
            if (_tileBrush is null || _tileNonSolidBrush is not null || _tileSpacing != spacing || _tileColor != solid.Color || _tileOpacity != opacity)
            {
                ClearTile();
                _tileBitmap = CreateSolidTile(spacing, solid.Color, opacity);
                _tileBrush = CreateTileBrush(_tileBitmap, spacing);
                _tileSpacing = spacing;
                _tileColor = solid.Color;
                _tileOpacity = opacity;
                _tileNonSolidBrush = null;
            }
        }
        else if (_tileBrush is null || !ReferenceEquals(_tileNonSolidBrush, brush) || _tileSpacing != spacing)
        {
            ClearTile();
            _tileBitmap = CreateBrushTile(spacing, brush);
            _tileBrush = CreateTileBrush(_tileBitmap, spacing);
            _tileSpacing = spacing;
            _tileNonSolidBrush = brush;
        }
        var startX = (size.Width % spacing) / 2;
        var startY = (size.Height % spacing) / 2;
        var tx = startX - spacing / 2;
        var ty = startY - spacing / 2;
        using (context.PushTransform(Matrix.CreateTranslation(tx, ty)))
        {
            context.FillRectangle(_tileBrush!, new Rect(-tx, -ty, size.Width, size.Height));
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ClearTile();
    }

    private void ClearTile()
    {
        _tileBrush = null;
        _tileBitmap?.Dispose();
        _tileBitmap = null;
        _tileNonSolidBrush = null;
    }

    private static ImageBrush CreateTileBrush(Bitmap bitmap, double spacing) => new(bitmap)
    {
        TileMode = TileMode.Tile,
        Stretch = Stretch.Fill,
        DestinationRect = new RelativeRect(0, 0, spacing, spacing, RelativeUnit.Absolute)
    };

    private static WriteableBitmap CreateSolidTile(double spacing, Color color, double opacity)
    {
        var pixels = Math.Max(1, (int)Math.Ceiling(spacing * TileScale));
        var scale = pixels / spacing;
        var cx = pixels / 2.0;
        var cy = pixels / 2.0;
        var r = DotRadius * scale;
        var baseAlpha = color.A * opacity / 255.0;
        var data = new int[pixels * pixels];
        var minX = Math.Max(0, (int)Math.Floor(cx - r - 1));
        var maxX = Math.Min(pixels - 1, (int)Math.Ceiling(cx + r + 1));
        var minY = Math.Max(0, (int)Math.Floor(cy - r - 1));
        var maxY = Math.Min(pixels - 1, (int)Math.Ceiling(cy + r + 1));
        for (var py = minY; py <= maxY; py++)
        {
            var dy = py + 0.5 - cy;
            var rowOffset = py * pixels;
            for (var px = minX; px <= maxX; px++)
            {
                var dx = px + 0.5 - cx;
                var coverage = Math.Clamp(r + 0.5 - Math.Sqrt(dx * dx + dy * dy), 0, 1);
                if (coverage <= 0)
                {
                    continue;
                }
                var a = (int)Math.Round(baseAlpha * coverage * 255);
                if (a <= 0)
                {
                    continue;
                }
                var af = a / 255.0;
                var pr = (int)Math.Round(color.R * af);
                var pg = (int)Math.Round(color.G * af);
                var pb = (int)Math.Round(color.B * af);
                data[rowOffset + px] = (a << 24) | (pr << 16) | (pg << 8) | pb;
            }
        }
        var bitmap = new WriteableBitmap(new PixelSize(pixels, pixels), new Vector(96 * TileScale, 96 * TileScale),
            PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (var buffer = bitmap.Lock())
        {
            for (var y = 0; y < pixels; y++)
            {
                Marshal.Copy(data, y * pixels, buffer.Address + y * buffer.RowBytes, pixels);
            }
        }
        return bitmap;
    }

    private static RenderTargetBitmap CreateBrushTile(double spacing, IBrush brush)
    {
        var pixels = Math.Max(1, (int)Math.Ceiling(spacing * TileScale));
        var bitmap = new RenderTargetBitmap(new PixelSize(pixels, pixels), new Vector(96 * TileScale, 96 * TileScale));
        using (var context = bitmap.CreateDrawingContext())
        {
            var middle = pixels / (double)TileScale / 2;
            context.DrawEllipse(brush, null, new Point(middle, middle), DotRadius, DotRadius);
        }
        return bitmap;
    }
}

/// <summary>The round play / pause button of an illustration.</summary>
internal sealed class IllustrationPlayButton : Avalonia.Controls.Button
{
    protected override Type StyleKeyOverride => typeof(IllustrationPlayButton);

    private TKCode.Arc.Primitives.LazyFocusRing? _focusRing;

    protected override void OnApplyTemplate(Avalonia.Controls.Primitives.TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _focusRing ??= LiteralFocusRing.Create(this, TKCode.Arc.DesignTokens.ArcDesignTokens.Key(TKCode.Arc.DesignTokens.ArcDesignTokenKind.RadiusPill));
        LiteralFocusRing.Attach(_focusRing, e.NameScope.Find<Control>("PART_Frame")?.Parent as Panel, new Thickness(-2));
    }

    protected override void OnGotFocus(Avalonia.Input.FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _focusRing?.Update();
    }

    protected override void OnLostFocus(Avalonia.Input.FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _focusRing?.Update();
    }
}
