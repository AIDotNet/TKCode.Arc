// Ported from Arc's free hero-section block (MIT, Copyright (c) 2026 Elia Kuratli): hero-mesh.tsx and the dot canvas of
// hero-relay.module.css. Arc paints the mesh with a WebGL shader; here each point is a smoothstep radial brush that a transform moves.

using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

/// <summary>One point of a mesh: a position as a fraction of the box and a reach.</summary>
internal readonly record struct HeroMeshPoint(double X, double Y, double Spread);

/// <summary>
/// A mesh gradient: each point composites over the last with a smoothstep falloff, drifting on a seamless 20 second loop with a
/// fine grain over it. Draws at thirty frames a second while on screen, and one still frame below full motion.
/// </summary>
/// <remarks>The drift is a <see cref="LiveLoop"/>: a continuous per-frame loop that a ControlTheme cannot express.</remarks>
internal sealed class HeroMeshView : Control
{
    public static readonly StyledProperty<IBrush?> MeshBaseProperty = AvaloniaProperty.Register<HeroMeshView, IBrush?>(nameof(MeshBase));
    public static readonly StyledProperty<IBrush?> Mesh1Property = AvaloniaProperty.Register<HeroMeshView, IBrush?>(nameof(Mesh1));
    public static readonly StyledProperty<IBrush?> Mesh2Property = AvaloniaProperty.Register<HeroMeshView, IBrush?>(nameof(Mesh2));
    public static readonly StyledProperty<IBrush?> Mesh3Property = AvaloniaProperty.Register<HeroMeshView, IBrush?>(nameof(Mesh3));
    public static readonly StyledProperty<IBrush?> Mesh4Property = AvaloniaProperty.Register<HeroMeshView, IBrush?>(nameof(Mesh4));
    public static readonly StyledProperty<IBrush?> Mesh5Property = AvaloniaProperty.Register<HeroMeshView, IBrush?>(nameof(Mesh5));
    public static readonly StyledProperty<IBrush?> Mesh6Property = AvaloniaProperty.Register<HeroMeshView, IBrush?>(nameof(Mesh6));
    public static readonly StyledProperty<double> GrainProperty = AvaloniaProperty.Register<HeroMeshView, double>(nameof(Grain), 0.35);
    public static readonly StyledProperty<double> SpeedProperty = AvaloniaProperty.Register<HeroMeshView, double>(nameof(Speed), 1);

    private const double Period = 20;
    private const double Travel = 0.075;
    private const double Breath = 0.08;
    private const double FrameSeconds = 1d / 24;
    private const int BufferWidth = 192;
    private const int BufferHeight = 120;

    private static readonly Rect s_unitRect = new(0, 0, 1, 1);
    private static readonly Rect s_bufferRect = new(0, 0, BufferWidth, BufferHeight);
    private static readonly RenderOptions s_lowQuality = new() { BitmapInterpolationMode = BitmapInterpolationMode.LowQuality };

    private readonly LiveLoop _loop;
    private HeroMeshPoint[] _points = [];
    private (double Phase1, double Phase2, int K1, int K2)[] _drift = [];
    private IImmutableBrush?[] _brushes = [];
    private IImmutableBrush? _base;
    private RenderTargetBitmap? _meshBuffer;
    private bool _bufferFailed;
    private bool _bufferDirty = true;
    private double _time;
    private double _sinceDraw;

    public HeroMeshView()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        _loop = new LiveLoop(this, Step);
    }

    public IBrush? MeshBase { get => GetValue(MeshBaseProperty); set => SetValue(MeshBaseProperty, value); }

    public IBrush? Mesh1 { get => GetValue(Mesh1Property); set => SetValue(Mesh1Property, value); }

    public IBrush? Mesh2 { get => GetValue(Mesh2Property); set => SetValue(Mesh2Property, value); }

    public IBrush? Mesh3 { get => GetValue(Mesh3Property); set => SetValue(Mesh3Property, value); }

    public IBrush? Mesh4 { get => GetValue(Mesh4Property); set => SetValue(Mesh4Property, value); }

    public IBrush? Mesh5 { get => GetValue(Mesh5Property); set => SetValue(Mesh5Property, value); }

    public IBrush? Mesh6 { get => GetValue(Mesh6Property); set => SetValue(Mesh6Property, value); }

    /// <summary>Film grain, 0 to 1.</summary>
    public double Grain { get => GetValue(GrainProperty); set => SetValue(GrainProperty, value); }

    /// <summary>Drift speed: 1 loops every 20 seconds, 0 holds the mesh still.</summary>
    public double Speed { get => GetValue(SpeedProperty); set => SetValue(SpeedProperty, value); }

    /// <summary>The loop that drifts the mesh (tests read it).</summary>
    internal LiveLoop Loop => _loop;

    internal int PointCount => _points.Length;

    /// <summary>Sets the points. The drift phases come from each index, so a mesh always starts the same way.</summary>
    public void SetPoints(IReadOnlyList<HeroMeshPoint> points)
    {
        _points = points.ToArray();
        _drift = new (double, double, int, int)[_points.Length];
        for (var i = 0; i < _points.Length; i++)
        {
            var hash = Hash($"mesh-{i}");
            _drift[i] = ((hash % 628) / 100d, ((hash >> 10) % 628) / 100d, 1 + (int)((hash >> 20) % 2), 1 + (int)((hash >> 22) % 2));
        }
        _time = Hash(string.Join(",", _points)) % (uint)Period;
        _brushes = new IImmutableBrush?[_points.Length];
        _bufferDirty = true;
        InvalidateVisual();
    }

    private static uint Hash(string text)
    {
        var h = 2166136261u;
        foreach (var c in text)
        {
            h ^= c;
            h = unchecked(h * 16777619u);
        }
        return h;
    }

    private bool Step(double seconds)
    {
        _sinceDraw += seconds;
        if (_sinceDraw < FrameSeconds)
        {
            return true;
        }
        _time = (_time + Math.Min(0.1, _sinceDraw) * Speed) % Period;
        _sinceDraw = 0;
        _bufferDirty = true;
        InvalidateVisual();
        return true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        UpdateLoop();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _meshBuffer?.Dispose();
        _meshBuffer = null;
        _bufferDirty = true;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SpeedProperty)
        {
            UpdateLoop();
        }
        else if (change.Property == GrainProperty)
        {
            InvalidateVisual();
        }
        else if (change.Property == MeshBaseProperty || change.Property == Mesh1Property || change.Property == Mesh2Property
                 || change.Property == Mesh3Property || change.Property == Mesh4Property || change.Property == Mesh5Property
                 || change.Property == Mesh6Property)
        {
            _base = null;
            Array.Clear(_brushes);
            _bufferDirty = true;
            InvalidateVisual();
        }
    }

    private void UpdateLoop()
    {
        if (Speed > 0)
        {
            _loop.Start();
        }
        else
        {
            _loop.Stop();
        }
    }

    private IBrush? BrushAt(int index) => index switch
    {
        0 => Mesh1,
        1 => Mesh2,
        2 => Mesh3,
        3 => Mesh4,
        4 => Mesh5,
        _ => Mesh6
    };

    private static IImmutableBrush? Radial(IBrush? brush)
    {
        if (brush is not ISolidColorBrush solid)
        {
            return null;
        }
        // The shader's falloff, 1 - smoothstep(0, 1, d), as stops along the radius.
        var stops = new List<ImmutableGradientStop>(9);
        for (var i = 0; i <= 8; i++)
        {
            var t = i / 8d;
            var alpha = 1 - t * t * (3 - 2 * t);
            stops.Add(new ImmutableGradientStop(t, Color.FromArgb((byte)Math.Round(alpha * 255), solid.Color.R, solid.Color.G, solid.Color.B)));
        }
        return new ImmutableRadialGradientBrush(stops, 1, null, null, GradientSpreadMethod.Pad,
            RelativePoint.Center, RelativePoint.Center,
            new RelativeScalar(0.5, RelativeUnit.Relative), new RelativeScalar(0.5, RelativeUnit.Relative));
    }

    private void DrawMesh(DrawingContext context, Rect bounds)
    {
        _base ??= MeshBase is ISolidColorBrush solid ? new ImmutableSolidColorBrush(solid.Color) : null;
        if (_base is not null)
        {
            context.FillRectangle(_base, bounds);
        }
        var angle = 2 * Math.PI * _time / Period;
        for (var i = 0; i < _points.Length; i++)
        {
            var brush = _brushes[i] ??= Radial(BrushAt(i));
            if (brush is null)
            {
                continue;
            }
            var point = _points[i];
            var drift = _drift[i];
            var x = point.X + Travel * Math.Sin(angle * drift.K1 + drift.Phase1);
            var y = point.Y + Travel * Math.Cos(angle * drift.K2 + drift.Phase2);
            var spread = point.Spread * (1 + Breath * Math.Sin(angle + drift.Phase1 * 0.7));
            // A unit square with the brush at its center, moved and stretched into the point's ellipse, so a frame builds no brush.
            var rx = spread * bounds.Width;
            var ry = spread * bounds.Height;
            using (context.PushTransform(Matrix.CreateScale(rx * 2, ry * 2) * Matrix.CreateTranslation(x * bounds.Width - rx, y * bounds.Height - ry)))
            {
                context.FillRectangle(brush, s_unitRect);
            }
        }
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }
        if (!_bufferFailed)
        {
            try
            {
                if (_meshBuffer is null)
                {
                    _meshBuffer = new RenderTargetBitmap(new PixelSize(BufferWidth, BufferHeight), new Vector(96, 96));
                    _bufferDirty = true;
                }
                if (_bufferDirty)
                {
                    using (var bufferContext = _meshBuffer.CreateDrawingContext())
                    {
                        DrawMesh(bufferContext, s_bufferRect);
                    }
                    _bufferDirty = false;
                }
                using (context.PushRenderOptions(s_lowQuality))
                {
                    context.DrawImage(_meshBuffer, s_bufferRect, bounds);
                }
            }
            catch (Exception)
            {
                _meshBuffer?.Dispose();
                _meshBuffer = null;
                _bufferFailed = true;
                DrawMesh(context, bounds);
            }
        }
        else
        {
            DrawMesh(context, bounds);
        }
        HeroGrain.Draw(context, bounds, Grain);
    }
}

/// <summary>A small tile of the mesh's still grain: black or white pixels with the shader's noise as their alpha.</summary>
internal static class HeroGrain
{
    public const int Size = 320;
    private const int MaxCachedTiles = 16;
    private static readonly RenderOptions s_lowQuality = new() { BitmapInterpolationMode = BitmapInterpolationMode.LowQuality };
    private static readonly Dictionary<int, Bitmap?> s_cache = new();

    public static Bitmap? Tile(double grain)
    {
        var key = (int)Math.Round(grain * 100);
        if (key <= 0)
        {
            return null;
        }
        if (!s_cache.TryGetValue(key, out var tile))
        {
            tile = Create(grain);
            if (s_cache.Count < MaxCachedTiles)
            {
                s_cache[key] = tile;
            }
        }
        return tile;
    }

    /// <summary>
    /// Tiles the cached grain bitmap directly via <see cref="DrawingContext.DrawImage(IImage, Rect, Rect)"/>
    /// to avoid Avalonia's per-frame <see cref="TileBrush"/> intermediate offscreen surface allocation.
    /// </summary>
    public static void Draw(DrawingContext context, Rect bounds, double grain)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }
        var tile = Tile(grain);
        if (tile is null)
        {
            return;
        }
        var right = bounds.Right;
        var bottom = bounds.Bottom;
        using (context.PushRenderOptions(s_lowQuality))
        {
            for (var y = bounds.Top; y < bottom; y += Size)
            {
                var h = Math.Min(Size, bottom - y);
                for (var x = bounds.Left; x < right; x += Size)
                {
                    var w = Math.Min(Size, right - x);
                    context.DrawImage(tile, new Rect(0, 0, w, h), new Rect(x, y, w, h));
                }
            }
        }
    }

    private static double Noise(int x, int y, uint seed)
    {
        var h = unchecked((uint)x * 374761393u + (uint)y * 668265263u + seed * 2246822519u);
        h = (h ^ (h >> 13)) * 1274126177u;
        h ^= h >> 16;
        return (h & 0x00FFFFFFu) * (1.0 / 16777216.0);
    }

    private static Bitmap? Create(double grain)
    {
        // The shader's amplitude at a middling luminance: grain * .1 * (.55 + 1.8 * .25) + .6 / 255.
        var amplitude = grain * 0.1 + 0.6 / 255;
        var row = new int[Size];
        var bitmap = new WriteableBitmap(new PixelSize(Size, Size), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (var buffer = bitmap.Lock())
        {
            for (var y = 0; y < Size; y++)
            {
                for (var x = 0; x < Size; x++)
                {
                    var n = Noise(x, y, 1u) + Noise(x, y, 2u) - 1;
                    var alpha = (int)Math.Clamp(Math.Round(Math.Abs(n) * amplitude * 255), 0, 255);
                    var channel = n > 0 ? alpha : 0;
                    row[x] = (alpha << 24) | (channel << 16) | (channel << 8) | channel;
                }
                Marshal.Copy(row, 0, buffer.Address + y * buffer.RowBytes, Size);
            }
        }
        return bitmap;
    }
}

/// <summary>The workflow hero's canvas: a dot grid over the whole screen, strongest behind the graph.</summary>
internal sealed class HeroDotField : Control
{
    public static readonly StyledProperty<IBrush?> DotBrushProperty =
        AvaloniaProperty.Register<HeroDotField, IBrush?>(nameof(DotBrush));

    private const double Pitch = 22;
    private static readonly RenderOptions s_lowQuality = new() { BitmapInterpolationMode = BitmapInterpolationMode.LowQuality };

    private WriteableBitmap? _bitmap;
    private int[] _pixels = [];
    private PixelSize _bitmapSize;
    private Color _builtColor;
    private bool _builtStacked;
    private bool _bitmapDirty = true;
    private bool _isStacked;

    static HeroDotField()
    {
        AffectsRender<HeroDotField>(DotBrushProperty);
    }

    public HeroDotField()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
    }

    public IBrush? DotBrush { get => GetValue(DotBrushProperty); set => SetValue(DotBrushProperty, value); }

    /// <summary>In one column the bright part follows the graph, low in the middle.</summary>
    public bool IsStacked
    {
        get => _isStacked;
        set
        {
            if (_isStacked != value)
            {
                _isStacked = value;
                _bitmapDirty = true;
                InvalidateVisual();
            }
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _bitmap?.Dispose();
        _bitmap = null;
        _pixels = [];
        _bitmapDirty = true;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DotBrushProperty)
        {
            _bitmapDirty = true;
        }
    }

    private void RebuildBitmap(Size size, Color dotColor)
    {
        var w = Math.Max(1, (int)Math.Ceiling(size.Width));
        var h = Math.Max(1, (int)Math.Ceiling(size.Height));
        var pixelSize = new PixelSize(w, h);
        var count = w * h;
        if (_pixels.Length < count)
        {
            _pixels = new int[count];
        }
        else
        {
            Array.Clear(_pixels, 0, count);
        }

        // Bake the radial mask directly into dot alphas: radial-gradient(70% 80% at 72% 52%, #000 30%, transparent 85%),
        // or 90% 60% at 50% 78% in one column — eliminates full-screen OpacityMask SaveLayer and thousands of ArcTo paths.
        var cx = (_isStacked ? 0.5 : 0.72) * size.Width;
        var cy = (_isStacked ? 0.78 : 0.52) * size.Height;
        var invRx = 1.0 / Math.Max(1.0, (_isStacked ? 0.9 : 0.7) * size.Width);
        var invRy = 1.0 / Math.Max(1.0, (_isStacked ? 0.6 : 0.8) * size.Height);
        var baseA = dotColor.A / 255.0;
        var cr = dotColor.R;
        var cg = dotColor.G;
        var cb = dotColor.B;

        for (var y = 1.0; y < size.Height; y += Pitch)
        {
            var dy = (y - cy) * invRy;
            var dy2 = dy * dy;
            if (dy2 >= 0.85 * 0.85)
            {
                continue;
            }
            for (var x = 1.0; x < size.Width; x += Pitch)
            {
                var dx = (x - cx) * invRx;
                var d = Math.Sqrt(dx * dx + dy2);
                if (d >= 0.85)
                {
                    continue;
                }
                var maskAlpha = d <= 0.30 ? 1.0 : (0.85 - d) / 0.55;
                var dotAlpha = baseA * maskAlpha;
                if (dotAlpha <= 0.004)
                {
                    continue;
                }

                // 1px radius anti-aliased disc centered at (x, y).
                var minX = Math.Max(0, (int)Math.Floor(x - 1.5));
                var maxX = Math.Min(w - 1, (int)Math.Ceiling(x + 1.5));
                var minY = Math.Max(0, (int)Math.Floor(y - 1.5));
                var maxY = Math.Min(h - 1, (int)Math.Ceiling(y + 1.5));
                for (var py = minY; py <= maxY; py++)
                {
                    var pdy = py + 0.5 - y;
                    var rowOffset = py * w;
                    for (var px = minX; px <= maxX; px++)
                    {
                        var pdx = px + 0.5 - x;
                        var dist = Math.Sqrt(pdx * pdx + pdy * pdy);
                        var cov = Math.Clamp(1.5 - dist, 0.0, 1.0);
                        if (cov <= 0)
                        {
                            continue;
                        }
                        var a = (int)Math.Round(dotAlpha * cov * 255.0);
                        if (a <= 0)
                        {
                            continue;
                        }
                        var r = (cr * a + 127) / 255;
                        var g = (cg * a + 127) / 255;
                        var b = (cb * a + 127) / 255;
                        _pixels[rowOffset + px] = (a << 24) | (r << 16) | (g << 8) | b;
                    }
                }
            }
        }

        if (_bitmap is null || _bitmapSize != pixelSize)
        {
            _bitmap?.Dispose();
            _bitmap = new WriteableBitmap(pixelSize, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            _bitmapSize = pixelSize;
        }
        using (var fb = _bitmap.Lock())
        {
            if (fb.RowBytes == w * 4)
            {
                Marshal.Copy(_pixels, 0, fb.Address, count);
            }
            else
            {
                for (var py = 0; py < h; py++)
                {
                    Marshal.Copy(_pixels, py * w, fb.Address + py * fb.RowBytes, w);
                }
            }
        }
        _builtColor = dotColor;
        _builtStacked = _isStacked;
        _bitmapDirty = false;
    }

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        if (DotBrush is not ISolidColorBrush solid || solid.Color.A == 0 || size.Width <= 0 || size.Height <= 0)
        {
            return;
        }
        var targetSize = new PixelSize(Math.Max(1, (int)Math.Ceiling(size.Width)), Math.Max(1, (int)Math.Ceiling(size.Height)));
        if (_bitmapDirty || _bitmap is null || _bitmapSize != targetSize || _builtColor != solid.Color || _builtStacked != _isStacked)
        {
            RebuildBitmap(size, solid.Color);
        }
        if (_bitmap is not null)
        {
            using (context.PushRenderOptions(s_lowQuality))
            {
                context.DrawImage(_bitmap, new Rect(0, 0, _bitmapSize.Width, _bitmapSize.Height), new Rect(size));
            }
        }
    }
}

/// <summary>
/// Scrim for the minimal editorial hero: draws a single cached linear gradient (transparent to 22% background)
/// instead of using a <see cref="Visual.OpacityMask"/> SaveLayer.
/// </summary>
internal sealed class HeroEditorialScrim : Control
{
    public static readonly StyledProperty<IBrush?> ScrimBrushProperty =
        AvaloniaProperty.Register<HeroEditorialScrim, IBrush?>(nameof(ScrimBrush));

    private IImmutableBrush? _cachedBrush;
    private Color _cachedColor;

    static HeroEditorialScrim()
    {
        IsHitTestVisibleProperty.OverrideDefaultValue<HeroEditorialScrim>(false);
        AffectsRender<HeroEditorialScrim>(ScrimBrushProperty);
    }

    public HeroEditorialScrim()
    {
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
    }

    public IBrush? ScrimBrush { get => GetValue(ScrimBrushProperty); set => SetValue(ScrimBrushProperty, value); }

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0 || ScrimBrush is not ISolidColorBrush solid || solid.Color.A == 0)
        {
            return;
        }
        var color = solid.Color;
        if (_cachedBrush is null || _cachedColor != color)
        {
            _cachedColor = color;
            var endColor = Color.FromArgb((byte)Math.Round(color.A * 0.22), color.R, color.G, color.B);
            _cachedBrush = new ImmutableLinearGradientBrush(
            [
                new ImmutableGradientStop(0.4, Color.FromArgb(0, color.R, color.G, color.B)),
                new ImmutableGradientStop(1.0, endColor)
            ],
                1, null, null, GradientSpreadMethod.Pad,
                new RelativePoint(0, 0, RelativeUnit.Relative),
                new RelativePoint(0, 1, RelativeUnit.Relative));
        }
        context.FillRectangle(_cachedBrush, new Rect(size));
    }
}
