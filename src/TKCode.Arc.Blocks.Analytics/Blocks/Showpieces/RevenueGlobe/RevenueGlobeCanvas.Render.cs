using System.Globalization;
using System.Runtime.InteropServices;
using TKCode.Arc.DesignTokens;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Platform;

namespace TKCode.Arc;

internal sealed partial class RevenueGlobeCanvas
{
    /// <summary>The sphere rotation of one frame, inlined (the same formula as <see cref="ShowpieceSphereView"/>).</summary>
    private readonly struct Projector
    {
        private readonly double _cosLon, _sinLon, _cosLat, _sinLat, _cx, _cy, _r;

        public Projector(in ShowpieceSphereView view)
        {
            _cosLon = Math.Cos(view.CenterLongitude);
            _sinLon = Math.Sin(view.CenterLongitude);
            _cosLat = Math.Cos(view.CenterLatitude);
            _sinLat = Math.Sin(view.CenterLatitude);
            _cx = view.Center.X;
            _cy = view.Center.Y;
            _r = view.Radius;
        }

        public double Project(double x, double y, double z, out double sx, out double sy)
        {
            var a = x * _cosLon + y * _sinLon;
            var b = -x * _sinLon + y * _cosLon;
            sx = _cx + _r * b;
            sy = _cy - _r * (z * _cosLat - a * _sinLat);
            return z * _sinLat + a * _cosLat;
        }

        public double Project(in ShowpieceVec3 p, out Point screen)
        {
            var depth = Project(p.X, p.Y, p.Z, out var sx, out var sy);
            screen = new Point(sx, sy);
            return depth;
        }
    }

    private void EnsureColors()
    {
        if (_colorsValid)
        {
            return;
        }
        _colorsValid = true;
        _foreground = ArcTokens.GetColor(this, ArcDesignTokenKind.Foreground);
        _border = ArcTokens.GetColor(this, ArcDesignTokenKind.Border);
        _accent = ArcTokens.GetColor(this, ArcDesignTokenKind.Accent);
        _background = ArcTokens.GetColor(this, ArcDesignTokenKind.Background);
        _textSecondary = ArcTokens.GetColor(this, ArcDesignTokenKind.TextSecondary);
        _brushes.Clear();
        _pens.Clear();
        _labels.Clear();
        FontFamily family;
        try
        {
            family = ArcTokens.Get<FontFamily>(this, ArcDesignTokenKind.BodyFontFamily) ?? FontFamily.Default;
        }
        catch (Exception)
        {
            family = FontFamily.Default;
        }
        _labelTypeface = new Typeface(family);
        _haloPen = new ImmutablePen(new ImmutableSolidColorBrush(_background), 3.5, null, PenLineCap.Round, PenLineJoin.Round);
        _focusPen = null;
    }

    private const int AlphaSteps = 32;
    private const int MaxCachedBrushes = 512;
    private const int MaxCachedPens = 256;
    private static readonly RenderOptions s_lowQuality = new() { BitmapInterpolationMode = BitmapInterpolationMode.LowQuality };

    private static byte QuantizeAlpha(Color color, double alpha)
    {
        var clamped = Math.Clamp(alpha, 0, 1);
        var quantized = Math.Round(clamped * AlphaSteps) / AlphaSteps;
        return (byte)Math.Clamp(Math.Round(color.A * quantized), 0, 255);
    }

    private IImmutableSolidColorBrush Brush(Color color, double alpha)
    {
        var a = QuantizeAlpha(color, alpha);
        var key = ((uint)a << 24) | ((uint)color.R << 16) | ((uint)color.G << 8) | color.B;
        if (!_brushes.TryGetValue(key, out var brush))
        {
            if (_brushes.Count >= MaxCachedBrushes)
            {
                _brushes.Clear();
            }
            brush = new ImmutableSolidColorBrush(Color.FromArgb(a, color.R, color.G, color.B));
            _brushes[key] = brush;
        }
        return brush;
    }

    private IPen Pen(Color color, double alpha, double width)
    {
        var a = QuantizeAlpha(color, alpha);
        var widthKey = (int)Math.Round(width * 8);
        var key = (((uint)a << 24) | ((uint)color.R << 16) | ((uint)color.G << 8) | color.B, widthKey);
        if (!_pens.TryGetValue(key, out var pen))
        {
            if (_pens.Count >= MaxCachedPens)
            {
                _pens.Clear();
            }
            pen = new ImmutablePen(Brush(color, alpha), widthKey / 8.0, null, PenLineCap.Round, PenLineJoin.Round);
            _pens[key] = pen;
        }
        return pen;
    }

    private Geometry? Label(string text)
    {
        if (!_labels.TryGetValue(text, out var geometry))
        {
            var formatted = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, _labelTypeface, 12, Brushes.Black);
            // Origin on the alphabetic baseline, so a label sits at "point + (dx, +4)" like canvas fillText.
            geometry = formatted.BuildGeometry(new Point(0, -formatted.Baseline));
            _labels[text] = geometry;
        }
        return geometry;
    }

    protected override void RenderStage(DrawingContext context)
    {
        var size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }
        EnsureColors();
        var view = View;
        var projector = new Projector(view);
        var r = view.Radius;
        var scale = r / RevenueGlobeMath.ReferenceRadius;
        var center = view.Center;

        // 1. The disc: Foreground at 3% and a 1px Border outline (no gradient, glow or graticule).
        context.DrawEllipse(Brush(_foreground, 0.03), Pen(_border, 1, 1), center, r, r);

        // 2. Land dots and 3. sea squares, rasterized into a reusable cached pixel buffer (1 draw call).
        DrawGlobeDotsLayer(context, in view, in projector, size, scale);

        // 4. Cities.
        DrawCities(context, projector, scale);

        // 5. Arcs, 6. rings.
        if (_stillArcs.Length > 0)
        {
            DrawStillArcs(context, projector, r);
        }
        DrawArcs(context, projector, r);
        DrawRings(context, projector);

        // 7. HQ, 8. hover / selection rings and region labels.
        DrawHeadquarters(context, projector);
        DrawHighlights(context, projector, scale);

        // The globe area is clipped by the block, so its keyboard focus ring hugs the inside of the area.
        if (IsFocused && Classes.Contains(":focus-visible"))
        {
            _focusPen ??= new ImmutablePen(new ImmutableSolidColorBrush(ArcTokens.GetColor(this, ArcDesignTokenKind.FocusRing)), 2);
            context.DrawRectangle(null, _focusPen, new Rect(size).Deflate(1));
        }
    }

    private void DrawGlobeDotsLayer(DrawingContext context, in ShowpieceSphereView view, in Projector projector, Size size, double scale)
    {
        var landSpan = _land.LandPoints.Span;
        var oceanSpan = _land.OceanPoints.Span;
        if (landSpan.Length == 0 && oceanSpan.Length == 0)
        {
            return;
        }

        var center = view.Center;
        var r = view.Radius;
        var left = Math.Max(0, Math.Floor(center.X - r - 4));
        var top = Math.Max(0, Math.Floor(center.Y - r - 4));
        var right = Math.Min(size.Width, Math.Ceiling(center.X + r + 4));
        var bottom = Math.Min(size.Height, Math.Ceiling(center.Y + r + 4));
        var dstW = right - left;
        var dstH = bottom - top;
        if (dstW <= 0 || dstH <= 0)
        {
            return;
        }

        var dstRect = new Rect(left, top, dstW, dstH);
        var renderScale = Math.Clamp(TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0, 1.0, 2.0);
        var w = Math.Max(1, (int)Math.Ceiling(dstW * renderScale));
        var h = Math.Max(1, (int)Math.Ceiling(dstH * renderScale));
        var pixelSize = new PixelSize(w, h);

        var poseMatches = _dotsBitmapValid
            && _dotsBitmap is not null
            && _dotsBitmapSize == pixelSize
            && ReferenceEquals(_cachedLand, _land)
            && _cachedForeground == _foreground
            && Math.Abs(_cachedRenderScale - renderScale) < 0.01
            && _cachedDstRect == dstRect
            && Math.Abs(_cachedCenterLon - view.CenterLongitude) < 1e-6
            && Math.Abs(_cachedCenterLat - view.CenterLatitude) < 1e-6
            && Math.Abs(_cachedRadius - r) < 0.05
            && Math.Abs(_cachedCenter.X - center.X) < 0.05
            && Math.Abs(_cachedCenter.Y - center.Y) < 0.05;

        if (!poseMatches)
        {
            var pixelCount = w * h;
            if (_dotsPixels.Length < pixelCount)
            {
                _dotsPixels = new int[pixelCount];
            }
            else
            {
                Array.Clear(_dotsPixels, 0, pixelCount);
            }

            var scaleX = w / dstW;
            var scaleY = h / dstH;
            RasterizeDots(_dotsPixels, w, h, left, top, scaleX, scaleY, in projector, landSpan, scale, renderScale, land: true);
            RasterizeDots(_dotsPixels, w, h, left, top, scaleX, scaleY, in projector, oceanSpan, scale, renderScale, land: false);

            if (_dotsBitmap is null || _dotsBitmapSize != pixelSize)
            {
                _dotsBitmap?.Dispose();
                _dotsBitmap = new WriteableBitmap(pixelSize, new Vector(96 * renderScale, 96 * renderScale), PixelFormat.Bgra8888, AlphaFormat.Premul);
                _dotsBitmapSize = pixelSize;
            }
            using (var fb = _dotsBitmap.Lock())
            {
                if (fb.RowBytes == w * 4)
                {
                    Marshal.Copy(_dotsPixels, 0, fb.Address, pixelCount);
                }
                else
                {
                    for (var py = 0; py < h; py++)
                    {
                        Marshal.Copy(_dotsPixels, py * w, fb.Address + py * fb.RowBytes, w);
                    }
                }
            }

            _cachedDstRect = dstRect;
            _cachedCenterLon = view.CenterLongitude;
            _cachedCenterLat = view.CenterLatitude;
            _cachedRadius = r;
            _cachedCenter = center;
            _cachedForeground = _foreground;
            _cachedLand = _land;
            _cachedRenderScale = renderScale;
            _dotsBitmapValid = true;
        }

        if (_dotsBitmap is not null)
        {
            using (context.PushRenderOptions(s_lowQuality))
            {
                context.DrawImage(_dotsBitmap, new Rect(0, 0, _dotsBitmapSize.Width, _dotsBitmapSize.Height), dstRect);
            }
        }
    }

    private void RasterizeDots(
        int[] pixels,
        int w,
        int h,
        double offsetX,
        double offsetY,
        double scaleX,
        double scaleY,
        in Projector projector,
        ReadOnlySpan<float> points,
        double scale,
        double renderScale,
        bool land)
    {
        var n = points.Length / 3;
        if (n == 0)
        {
            return;
        }
        if (_dotX.Length < n)
        {
            _dotX = new float[n];
            _dotY = new float[n];
            _order = new int[n];
            _dotBucket = new byte[n];
        }
        Span<int> counts = stackalloc int[RevenueGlobeMath.Buckets];
        counts.Clear();
        var buckets = _dotBucket;
        for (var i = 0; i < n; i++)
        {
            var depth = projector.Project(points[i * 3], points[i * 3 + 1], points[i * 3 + 2], out var sx, out var sy);
            if (depth <= 0)
            {
                buckets[i] = 255;
                continue;
            }
            var b = RevenueGlobeMath.Bucket(depth);
            buckets[i] = (byte)b;
            counts[b]++;
            _dotX[i] = (float)((sx - offsetX) * scaleX);
            _dotY[i] = (float)((sy - offsetY) * scaleY);
        }
        _bucketStart[0] = 0;
        for (var b = 0; b < RevenueGlobeMath.Buckets; b++)
        {
            _bucketStart[b + 1] = _bucketStart[b] + counts[b];
            _bucketFill[b] = _bucketStart[b];
        }
        for (var i = 0; i < n; i++)
        {
            var b = buckets[i];
            if (b != 255)
            {
                _order[_bucketFill[b]++] = i;
            }
        }

        var fgA = _foreground.A * (1.0 / 255.0);
        int cr = _foreground.R;
        int cg = _foreground.G;
        int cb = _foreground.B;

        for (var b = 0; b < RevenueGlobeMath.Buckets; b++)
        {
            var from = _bucketStart[b];
            var to = _bucketStart[b + 1];
            if (from == to)
            {
                continue;
            }
            if (land)
            {
                var aBase = RevenueGlobeMath.LandDotAlpha(b) * fgA;
                if (aBase <= 0.002)
                {
                    continue;
                }
                var rPx = RevenueGlobeMath.LandDotRadius(b) * scale * renderScale;
                var rPlus = rPx + 0.5;
                var rOuterSq = rPlus * rPlus;
                for (var k = from; k < to; k++)
                {
                    var i = _order[k];
                    var cx = _dotX[i];
                    var cy = _dotY[i];
                    var minX = Math.Max(0, (int)Math.Floor(cx - rPlus));
                    var maxX = Math.Min(w - 1, (int)Math.Ceiling(cx + rPlus));
                    var minY = Math.Max(0, (int)Math.Floor(cy - rPlus));
                    var maxY = Math.Min(h - 1, (int)Math.Ceiling(cy + rPlus));
                    for (var py = minY; py <= maxY; py++)
                    {
                        var dy = py + 0.5 - cy;
                        var dy2 = dy * dy;
                        var rowOff = py * w;
                        for (var px = minX; px <= maxX; px++)
                        {
                            var dx = px + 0.5 - cx;
                            var d2 = dx * dx + dy2;
                            if (d2 >= rOuterSq)
                            {
                                continue;
                            }
                            var cov = rPlus - Math.Sqrt(d2);
                            if (cov > 1.0)
                            {
                                cov = 1.0;
                            }
                            var sa = (int)(aBase * cov * 255.0 + 0.5);
                            if (sa <= 0)
                            {
                                continue;
                            }
                            BlendPremulPixel(pixels, rowOff + px, sa, cr, cg, cb);
                        }
                    }
                }
            }
            else
            {
                var aBase = RevenueGlobeMath.OceanDotAlpha(b) * fgA;
                if (aBase <= 0.002)
                {
                    continue;
                }
                var halfPx = RevenueGlobeMath.OceanSquareSize * scale * 0.5 * renderScale;
                var halfPlus = halfPx + 0.5;
                for (var k = from; k < to; k++)
                {
                    var i = _order[k];
                    var cx = _dotX[i];
                    var cy = _dotY[i];
                    var minX = Math.Max(0, (int)Math.Floor(cx - halfPlus));
                    var maxX = Math.Min(w - 1, (int)Math.Ceiling(cx + halfPlus));
                    var minY = Math.Max(0, (int)Math.Floor(cy - halfPlus));
                    var maxY = Math.Min(h - 1, (int)Math.Ceiling(cy + halfPlus));
                    for (var py = minY; py <= maxY; py++)
                    {
                        var covY = halfPlus - Math.Abs(py + 0.5 - cy);
                        if (covY <= 0)
                        {
                            continue;
                        }
                        if (covY > 1.0)
                        {
                            covY = 1.0;
                        }
                        var rowOff = py * w;
                        for (var px = minX; px <= maxX; px++)
                        {
                            var covX = halfPlus - Math.Abs(px + 0.5 - cx);
                            if (covX <= 0)
                            {
                                continue;
                            }
                            if (covX > 1.0)
                            {
                                covX = 1.0;
                            }
                            var sa = (int)(aBase * covX * covY * 255.0 + 0.5);
                            if (sa <= 0)
                            {
                                continue;
                            }
                            BlendPremulPixel(pixels, rowOff + px, sa, cr, cg, cb);
                        }
                    }
                }
            }
        }
    }

    private static void BlendPremulPixel(int[] pixels, int idx, int sa, int cr, int cg, int cb)
    {
        var sr = (cr * sa + 127) / 255;
        var sg = (cg * sa + 127) / 255;
        var sb = (cb * sa + 127) / 255;
        var dst = pixels[idx];
        if (dst == 0)
        {
            pixels[idx] = (sa << 24) | (sr << 16) | (sg << 8) | sb;
        }
        else
        {
            var inv = 255 - sa;
            var da = (dst >> 24) & 0xFF;
            var dr = (dst >> 16) & 0xFF;
            var dg = (dst >> 8) & 0xFF;
            var db = dst & 0xFF;
            var oa = sa + (da * inv + 127) / 255;
            var orr = sr + (dr * inv + 127) / 255;
            var og = sg + (dg * inv + 127) / 255;
            var ob = sb + (db * inv + 127) / 255;
            pixels[idx] = (oa << 24) | (orr << 16) | (og << 8) | ob;
        }
    }

    private double CityDim(int city)
    {
        if (SelectedRegion < 0)
        {
            return 1;
        }
        return _scene.CityRegion[city] == SelectedRegion ? 1 : 0.2;
    }

    private void DrawCities(DrawingContext context, in Projector projector, double scale)
    {
        var points = _scene.CityPoints;
        for (var i = 0; i < points.Length; i++)
        {
            if (i == _scene.HqIndex)
            {
                continue;
            }
            var depth = projector.Project(points[i], out var p);
            if (depth <= 0)
            {
                continue;
            }
            var radius = RevenueGlobeMath.CityDotRadius(_scene.CityRevenue[i], _scene.MaxCityRevenue) * scale;
            context.DrawEllipse(Brush(_foreground, RevenueGlobeMath.CityDotAlpha(depth) * CityDim(i)), null, p, radius, radius);
        }
    }

    private void DrawArcs(DrawingContext context, in Projector projector, double r)
    {
        for (var a = 0; a < _arcCount; a++)
        {
            ref readonly var arc = ref _arcs[a];
            ArcSpan(arc.Age, arc.Duration, out var tail, out var head, out var fade, out var flying);
            var dim = CityDim(arc.City);
            var width = 1 + arc.Weight;
            // Ground line first (front side only), then the lifted arc in back-side tiers.
            DrawPolyline(context, projector, _scene.ArcGround[arc.City], tail, head, _foreground, (0.04 + 0.06 * arc.Weight) * fade * dim, 1, ground: true);
            var headDepth = DrawPolyline(context, projector, _scene.ArcLifted[arc.City], tail, head, _accent, RevenueGlobeMath.ArcAlpha * fade * dim, width,
                ground: false, out var headPoint);
            if (flying)
            {
                var tier = RevenueGlobeMath.ArcTier(headDepth);
                var radius = 2 + 0.9 * arc.Weight;
                context.DrawEllipse(Brush(_accent, RevenueGlobeMath.ArcAlpha * tier / 4 * dim), null, headPoint, radius, radius);
            }
        }
    }

    private void DrawStillArcs(DrawingContext context, in Projector projector, double r)
    {
        const double last = RevenueGlobeMath.ArcPoints - 1;
        foreach (var (city, _) in _stillArcs)
        {
            if (!_scene.HasArc(city))
            {
                continue;
            }
            DrawPolyline(context, projector, _scene.ArcLifted[city], 0, last, _accent, RevenueGlobeMath.StillArcAlpha * CityDim(city),
                RevenueGlobeMath.StillArcWidth, ground: false, out _);
        }
    }

    private void DrawPolyline(DrawingContext context, in Projector projector, float[] points, double tail, double head, Color color,
                              double alpha, double width, bool ground) =>
        DrawPolyline(context, projector, points, tail, head, color, alpha, width, ground, out _);

    /// <summary>
    /// Draws points [tail, head] of an arc (fractional ends interpolated). The ground line keeps only its front side; the
    /// lifted arc is cut into runs of one back-side tier, each stroked with the alpha × tier / 4. Returns the head's depth.
    /// </summary>
    private double DrawPolyline(DrawingContext context, in Projector projector, float[] points, double tail, double head, Color color,
                                double alpha, double width, bool ground, out Point headPoint)
    {
        headPoint = default;
        if (points.Length == 0 || head - tail <= 1e-6 || alpha <= 0.002)
        {
            return 0;
        }
        var first = (int)Math.Floor(tail);
        var lastIndex = (int)Math.Ceiling(head);
        var count = 0;
        var runTier = -1;
        double headDepth = 0;
        for (var k = first; k <= lastIndex; k++)
        {
            // Fractional ends: the tail and the head sit between two points.
            double t = k == first ? tail : k == lastIndex ? head : k;
            var i0 = Math.Min((int)Math.Floor(t), RevenueGlobeMath.ArcPoints - 1);
            var i1 = Math.Min(i0 + 1, RevenueGlobeMath.ArcPoints - 1);
            var f = t - i0;
            var x = points[i0 * 3] + (points[i1 * 3] - points[i0 * 3]) * f;
            var y = points[i0 * 3 + 1] + (points[i1 * 3 + 1] - points[i0 * 3 + 1]) * f;
            var z = points[i0 * 3 + 2] + (points[i1 * 3 + 2] - points[i0 * 3 + 2]) * f;
            var depth = projector.Project(x, y, z, out var sx, out var sy);
            var point = new Point(sx, sy);
            headDepth = depth;
            headPoint = point;
            var tier = ground ? (depth > 0 ? 4 : 0) : RevenueGlobeMath.ArcTier(depth);
            if (tier != runTier)
            {
                if (count > 0)
                {
                    // Close the run at this point so runs join without gaps.
                    _run[count++] = point;
                    StrokeRun(context, count, color, alpha * runTier / 4, width);
                }
                count = 0;
                runTier = tier;
            }
            _run[count++] = point;
        }
        if (count > 0)
        {
            StrokeRun(context, count, color, alpha * runTier / 4, width);
        }
        return headDepth;
    }

    private void StrokeRun(DrawingContext context, int count, Color color, double alpha, double width)
    {
        if (count < 2 || alpha <= 0.002)
        {
            return;
        }
        var pen = Pen(color, alpha, width);
        for (var i = 1; i < count; i++)
        {
            context.DrawLine(pen, _run[i - 1], _run[i]);
        }
    }

    private void DrawRings(DrawingContext context, in Projector projector)
    {
        for (var k = 0; k < _ringCount; k++)
        {
            ref readonly var ring = ref _rings[k];
            if (projector.Project(ring.Center, out _) <= 0)
            {
                continue;
            }
            var t = ring.Age / ring.Duration;
            var angle = ring.Angle * RevenueGlobeMath.EaseOutExpo(t);
            if (angle <= 1e-5)
            {
                continue;
            }
            var alpha = (ring.Arrival ? 0.84 : 0.45) * RevenueGlobeMath.RingFade(t);
            var cos = Math.Cos(angle);
            var sin = Math.Sin(angle);
            for (var j = 0; j <= RingSegments; j++)
            {
                var phi = j * 2 * Math.PI / RingSegments;
                var c = Math.Cos(phi) * sin;
                var s = Math.Sin(phi) * sin;
                var p = ring.Center * cos + ring.U * c + ring.V * s;
                projector.Project(p.X, p.Y, p.Z, out var sx, out var sy);
                _ringPoints[j] = new Point(sx, sy);
            }
            var pen = ring.Arrival ? Pen(_accent, alpha, 1.4) : Pen(_foreground, alpha, 1);
            for (var j = 1; j <= RingSegments; j++)
            {
                context.DrawLine(pen, _ringPoints[j - 1], _ringPoints[j]);
            }
        }
    }

    private void DrawHeadquarters(DrawingContext context, in Projector projector)
    {
        if (!_scene.HasHq)
        {
            return;
        }
        var depth = projector.Project(_scene.HqPoint, out var p);
        if (depth <= 0)
        {
            return;
        }
        var alpha = RevenueGlobeMath.HqAlpha(depth);
        context.DrawEllipse(Brush(_background, alpha), null, p, 5.2, 5.2);
        context.DrawEllipse(Brush(_accent, alpha), null, p, 3.6, 3.6);
        DrawLabel(context, _scene.Headquarters!.Name, new Point(p.X + 10, p.Y + 4), _textSecondary, alpha);
    }

    private void DrawLabel(DrawingContext context, string text, Point baseline, Color color, double alpha)
    {
        var clamped = Math.Clamp(alpha, 0, 1);
        if (clamped <= 0.01 || string.IsNullOrEmpty(text) || Label(text) is not { } geometry)
        {
            return;
        }
        var halo = clamped >= 0.99 ? _haloPen : Pen(_background, clamped, 3.5);
        var fill = Brush(color, clamped);
        using (context.PushTransform(Matrix.CreateTranslation(baseline.X, baseline.Y)))
        {
            context.DrawGeometry(null, halo, geometry);
            context.DrawGeometry(fill, null, geometry);
        }
    }

    private void DrawHighlights(DrawingContext context, in Projector projector, double scale)
    {
        foreach (var city in LabeledCities)
        {
            if ((uint)city >= (uint)_scene.CityPoints.Length)
            {
                continue;
            }
            var depth = projector.Project(_scene.CityPoints[city], out var p);
            if (depth <= 0)
            {
                continue;
            }
            var alpha = RevenueGlobeMath.CityRingAlpha(depth);
            context.DrawEllipse(null, Pen(_foreground, alpha, 1.25), p, RevenueGlobeMath.CityRingRadius, RevenueGlobeMath.CityRingRadius);
            DrawLabel(context, _scene.Cities[city].Name, new Point(p.X + 11, p.Y + 4), _foreground, Math.Clamp(depth * 1.2, 0, 1));
        }
        DrawCityRing(context, projector, SelectedCity);
        var hover = _hoverCity >= 0 ? _hoverCity : _listHoverCity;
        if (hover != SelectedCity)
        {
            DrawCityRing(context, projector, hover);
        }
    }

    private void DrawCityRing(DrawingContext context, in Projector projector, int city)
    {
        if ((uint)city >= (uint)_scene.CityPoints.Length)
        {
            return;
        }
        var depth = projector.Project(_scene.CityPoints[city], out var p);
        if (depth <= 0)
        {
            return;
        }
        context.DrawEllipse(null, Pen(_foreground, RevenueGlobeMath.CityRingAlpha(depth), 1.25), p,
            RevenueGlobeMath.CityRingRadius, RevenueGlobeMath.CityRingRadius);
    }
}
