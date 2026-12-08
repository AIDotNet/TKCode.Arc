using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace TKCode.Arc;

/// <summary>
/// Cached procedural hardware textures for <see cref="ServerRack"/>: brushed aluminum, powder-coat chassis grain,
/// knurled thumbscrew heads, 5-blade cooling fan rotors, and perforated hex-grille metal. Built once per palette
/// key and reused across every faceplate and frame.
/// </summary>
internal sealed class ServerRackTextureSet
{
    public required WriteableBitmap BrushedMetal { get; init; }
    public required WriteableBitmap PowderGrain { get; init; }
    public required WriteableBitmap ScrewHead { get; init; }
    public required WriteableBitmap HexGrilleMask { get; init; }
    public required WriteableBitmap FanRotorBlurred { get; init; }
    public required WriteableBitmap FanRotorCrisp { get; init; }
}

internal static class ServerRackTextures
{
    private readonly record struct PaletteKey(
        Color MetalHi,
        Color Metal,
        Color MetalLo,
        Color Top,
        Color Bottom,
        Color EnvHi,
        Color EnvLo,
        Color ScrewHi,
        Color Screw,
        Color ScrewLo,
        Color Slot);

    private static readonly object s_gate = new();
    private static PaletteKey? s_lastKey;
    private static ServerRackTextureSet? s_lastSet;
    private static WriteableBitmap? s_powderGrain;
    private static WriteableBitmap? s_fanBlurred;
    private static WriteableBitmap? s_fanCrisp;

    public static ServerRackTextureSet Get(ServerRackPalette p)
    {
        var key = new PaletteKey(
            p.MetalHi, p.Metal, p.MetalLo,
            p.Top, p.Bottom, p.EnvHi, p.EnvLo,
            p.ScrewHi, p.Screw, p.ScrewLo, p.Slot);

        lock (s_gate)
        {
            if (s_lastKey == key && s_lastSet is not null)
            {
                return s_lastSet;
            }

            s_powderGrain ??= BuildPowderGrain(160, 160);
            if (s_fanCrisp is null || s_fanBlurred is null)
            {
                s_fanCrisp = BuildFanRotor(96, blur: false);
                s_fanBlurred = BuildFanRotor(96, blur: true);
            }

            var brushed = BuildBrushedMetal(640, 96, p);
            var screw = BuildScrewHead(64, p);
            var hexMesh = BuildHexGrilleMesh(320, 96, p);

            var set = new ServerRackTextureSet
            {
                BrushedMetal = brushed,
                PowderGrain = s_powderGrain,
                ScrewHead = screw,
                HexGrilleMask = hexMesh,
                FanRotorBlurred = s_fanBlurred,
                FanRotorCrisp = s_fanCrisp
            };

            s_lastKey = key;
            s_lastSet = set;
            return set;
        }
    }

    // --- Noise helpers (deterministic tileable fractal value noise matching SVG feTurbulence) ---

    private static double Hash2(int x, int y, int seed)
    {
        uint h = unchecked((uint)(x * 374761393 + y * 668265263 + seed * 1442695041));
        h = unchecked((h ^ (h >> 13)) * 1274126177u);
        h ^= h >> 16;
        return (h & 0xFFFFFFu) / 16777216.0;
    }

    private static double SmoothValueNoise(double x, double y, int periodX, int periodY, int seed)
    {
        var xi = (int)Math.Floor(x);
        var yi = (int)Math.Floor(y);
        var tx = x - xi;
        var ty = y - yi;
        tx = tx * tx * (3.0 - 2.0 * tx);
        ty = ty * ty * (3.0 - 2.0 * ty);

        var x0 = ((xi % periodX) + periodX) % periodX;
        var x1 = (x0 + 1) % periodX;
        var y0 = ((yi % periodY) + periodY) % periodY;
        var y1 = (y0 + 1) % periodY;

        var a = Hash2(x0, y0, seed);
        var b = Hash2(x1, y0, seed);
        var c = Hash2(x0, y1, seed);
        var d = Hash2(x1, y1, seed);

        var top = a + (b - a) * tx;
        var bot = c + (d - c) * tx;
        return top + (bot - top) * ty;
    }

    private static double FractalNoise(double x, double y, double freqX, double freqY, int octaves, int width, int height, int seed)
    {
        double sum = 0;
        double amp = 0.5;
        double norm = 0;
        double fx = freqX;
        double fy = freqY;
        for (var o = 0; o < octaves; o++)
        {
            var px = Math.Max(1, (int)Math.Round(width * fx));
            var py = Math.Max(1, (int)Math.Round(height * fy));
            sum += amp * SmoothValueNoise(x * px / width, y * py / height, px, py, seed + o * 17);
            norm += amp;
            amp *= 0.5;
            fx *= 2.0;
            fy *= 2.0;
        }
        return sum / norm;
    }

    // W3C Compositing soft-light blend for one channel [0..1]
    private static double SoftLight(double b, double s)
    {
        if (s <= 0.5)
        {
            return b - (1.0 - 2.0 * s) * b * (1.0 - b);
        }
        var d = b <= 0.25 ? ((16.0 * b - 12.0) * b + 4.0) * b : Math.Sqrt(b);
        return b + (2.0 * s - 1.0) * (d - b);
    }

    private static double Over(double dst, double src, double srcA)
        => dst * (1.0 - srcA) + src * srcA;

    private static byte ToByte(double v)
        => (byte)Math.Clamp((int)Math.Round(v * 255.0), 0, 255);

    private static (double R, double G, double B) EvalBrushedBase(double u, double v, ServerRackPalette p, double grain)
    {
        // Layer 1 (bottom): vertical metal gradient MetalHi -> Metal (42%) -> MetalLo
        double br, bg, bb;
        if (v <= 0.42)
        {
            var t = v / 0.42;
            br = Lerp(p.MetalHi.R, p.Metal.R, t) / 255.0;
            bg = Lerp(p.MetalHi.G, p.Metal.G, t) / 255.0;
            bb = Lerp(p.MetalHi.B, p.Metal.B, t) / 255.0;
        }
        else
        {
            var t = (v - 0.42) / 0.58;
            br = Lerp(p.Metal.R, p.MetalLo.R, t) / 255.0;
            bg = Lerp(p.Metal.G, p.MetalLo.G, t) / 255.0;
            bb = Lerp(p.Metal.B, p.MetalLo.B, t) / 255.0;
        }

        // Layer 2: soft-light brushed aluminum grain
        br = SoftLight(br, grain);
        bg = SoftLight(bg, grain);
        bb = SoftLight(bb, grain);

        // Layer 3: horizontal environment reflection bands
        // EnvLo 0%, transparent 16%, EnvHi 33%, transparent 50%, EnvLo 68%, EnvHi 85%, EnvLo 100%
        var (er, eg, eb, ea) = EvalHorizontalEnv(u, p);
        br = Over(br, er, ea);
        bg = Over(bg, eg, ea);
        bb = Over(bb, eb, ea);

        // Layer 4: vertical top sheen / bottom shade
        // Top 0%, transparent 38%..70%, Bottom 100%
        if (v < 0.38)
        {
            var a = (1.0 - v / 0.38) * (p.Top.A / 255.0);
            br = Over(br, p.Top.R / 255.0, a);
            bg = Over(bg, p.Top.G / 255.0, a);
            bb = Over(bb, p.Top.B / 255.0, a);
        }
        else if (v > 0.70)
        {
            var a = ((v - 0.70) / 0.30) * (p.Bottom.A / 255.0);
            br = Over(br, p.Bottom.R / 255.0, a);
            bg = Over(bg, p.Bottom.G / 255.0, a);
            bb = Over(bb, p.Bottom.B / 255.0, a);
        }

        return (br, bg, bb);
    }

    private static (double R, double G, double B, double A) EvalHorizontalEnv(double u, ServerRackPalette p)
    {
        Color c0, c1;
        double t;
        var clear = Color.FromArgb(0, 0, 0, 0);
        if (u < 0.16)
        {
            c0 = p.EnvLo; c1 = clear; t = u / 0.16;
        }
        else if (u < 0.33)
        {
            c0 = clear; c1 = p.EnvHi; t = (u - 0.16) / 0.17;
        }
        else if (u < 0.50)
        {
            c0 = p.EnvHi; c1 = clear; t = (u - 0.33) / 0.17;
        }
        else if (u < 0.68)
        {
            c0 = clear; c1 = p.EnvLo; t = (u - 0.50) / 0.18;
        }
        else if (u < 0.85)
        {
            c0 = p.EnvLo; c1 = p.EnvHi; t = (u - 0.68) / 0.17;
        }
        else
        {
            c0 = p.EnvHi; c1 = p.EnvLo; t = (u - 0.85) / 0.15;
        }

        var a = (c0.A + (c1.A - c0.A) * t) / 255.0;
        if (a <= 1e-4)
        {
            return (0, 0, 0, 0);
        }
        // Premultiplied interpolation
        var a0 = c0.A / 255.0;
        var a1 = c1.A / 255.0;
        var pr = (c0.R / 255.0) * a0 * (1.0 - t) + (c1.R / 255.0) * a1 * t;
        var pg = (c0.G / 255.0) * a0 * (1.0 - t) + (c1.G / 255.0) * a1 * t;
        var pb = (c0.B / 255.0) * a0 * (1.0 - t) + (c1.B / 255.0) * a1 * t;
        return (pr / a, pg / a, pb / a, a);
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static WriteableBitmap BuildBrushedMetal(int width, int height, ServerRackPalette p)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            var v = y / (double)(height - 1);
            for (var x = 0; x < width; x++)
            {
                var u = x / (double)(width - 1);
                var n = FractalNoise(x, y, 0.0016, 0.70, 3, width, height, 5);
                var grain = ServerRackMath.Clamp(1.7 * n - 0.35);
                var (r, g, b) = EvalBrushedBase(u, v, p, grain);
                var idx = (y * width + x) * 4;
                pixels[idx + 0] = ToByte(b);
                pixels[idx + 1] = ToByte(g);
                pixels[idx + 2] = ToByte(r);
                pixels[idx + 3] = 255;
            }
        }
        return CreateBitmap(width, height, pixels);
    }

    private static WriteableBitmap BuildHexGrilleMesh(int width, int height, ServerRackPalette p)
    {
        // Matches CSS mask-size: 6px 5.2px, positions (0,0) and (3, 2.6), hole radius 2px -> 2.5px AA edge.
        // Generated at 2x resolution (cell 12 x 10.4, hole radius 4 -> 5) for ultra-crisp honeycomb perforations.
        const double cellW = 12.0;
        const double cellH = 10.4;
        const double holeR = 4.0;
        const double holeOuter = 5.0;

        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            var v = y / (double)(height - 1);
            for (var x = 0; x < width; x++)
            {
                // Distance to nearest hole center in the two staggered grids
                var d1 = GridHoleDistance(x, y, 0.0, 0.0, cellW, cellH);
                var d2 = GridHoleDistance(x, y, cellW * 0.5, cellH * 0.5, cellW, cellH);
                var d = Math.Min(d1, d2);
                var alpha = ServerRackMath.Clamp((d - holeR) / (holeOuter - holeR));
                var idx = (y * width + x) * 4;
                if (alpha <= 0.004)
                {
                    pixels[idx + 0] = 0;
                    pixels[idx + 1] = 0;
                    pixels[idx + 2] = 0;
                    pixels[idx + 3] = 0;
                    continue;
                }

                var u = x / (double)(width - 1);
                var n = FractalNoise(x, y, 0.0032, 0.35, 2, width, height, 5);
                var grain = ServerRackMath.Clamp(1.7 * n - 0.35);
                var (r, g, b) = EvalBrushedBase(u, v, p, grain);
                // Premultiplied BGRA
                pixels[idx + 0] = ToByte(b * alpha);
                pixels[idx + 1] = ToByte(g * alpha);
                pixels[idx + 2] = ToByte(r * alpha);
                pixels[idx + 3] = ToByte(alpha);
            }
        }
        return CreateBitmap(width, height, pixels);
    }

    private static double GridHoleDistance(double x, double y, double ox, double oy, double cw, double ch)
    {
        var gx = ((x - ox) % cw + cw) % cw;
        var gy = ((y - oy) % ch + ch) % ch;
        var dx = gx - cw * 0.5;
        var dy = gy - ch * 0.5;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static WriteableBitmap BuildPowderGrain(int width, int height)
    {
        // Subtle monochrome grain tile drawn over the chassis gradient at low opacity to simulate powder-coat steel.
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var n = FractalNoise(x, y, 0.85, 0.85, 2, width, height, 9);
                var v = ServerRackMath.Clamp(1.3 * n - 0.15);
                // Convert centered soft-light contribution into subtle light/dark micro-speckle
                var delta = v - 0.5;
                var alpha = Math.Abs(delta) * 0.22;
                var lum = delta >= 0 ? 1.0 : 0.0;
                var idx = (y * width + x) * 4;
                pixels[idx + 0] = ToByte(lum * alpha);
                pixels[idx + 1] = ToByte(lum * alpha);
                pixels[idx + 2] = ToByte(lum * alpha);
                pixels[idx + 3] = ToByte(alpha);
            }
        }
        return CreateBitmap(width, height, pixels);
    }

    private static WriteableBitmap BuildScrewHead(int size, ServerRackPalette p)
    {
        var pixels = new byte[size * size * 4];
        var half = (size - 1) * 0.5;
        var radius = size * 0.5;

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var dx = (x - half) / radius;
                var dy = (y - half) / radius;
                var r = Math.Sqrt(dx * dx + dy * dy);
                var edgeAlpha = ServerRackMath.Clamp((1.0 - r) * radius);
                var idx = (y * size + x) * 4;
                if (edgeAlpha <= 0.004)
                {
                    continue;
                }

                // Knurled outer rim: repeating-conic-gradient(ScrewLo 0..9deg, ScrewHi 9..18deg)
                var angleDeg = (Math.Atan2(dy, dx) * 180.0 / Math.PI + 360.0) % 18.0;
                var rimColor = angleDeg < 9.0 ? p.ScrewLo : p.ScrewHi;
                double cr = rimColor.R / 255.0;
                double cg = rimColor.G / 255.0;
                double cb = rimColor.B / 255.0;

                // Inner cap: radial-gradient(Screw 0..58%, ScrewLo 63%, transparent 66%)
                if (r < 0.66)
                {
                    Color cap;
                    double capA;
                    if (r <= 0.58)
                    {
                        cap = p.Screw;
                        capA = 1.0;
                    }
                    else if (r <= 0.63)
                    {
                        var t = (r - 0.58) / 0.05;
                        cap = Color.FromRgb(
                            ToByte(Lerp(p.Screw.R, p.ScrewLo.R, t) / 255.0),
                            ToByte(Lerp(p.Screw.G, p.ScrewLo.G, t) / 255.0),
                            ToByte(Lerp(p.Screw.B, p.ScrewLo.B, t) / 255.0));
                        capA = 1.0;
                    }
                    else
                    {
                        cap = p.ScrewLo;
                        capA = 1.0 - (r - 0.63) / 0.03;
                    }
                    cr = Over(cr, cap.R / 255.0, capA);
                    cg = Over(cg, cap.G / 255.0, capA);
                    cb = Over(cb, cap.B / 255.0, capA);
                }

                // Phillips cross slot: 56% x 15% and 15% x 56%
                var inH = Math.Abs(dx) <= 0.56 && Math.Abs(dy) <= 0.15;
                var inV = Math.Abs(dx) <= 0.15 && Math.Abs(dy) <= 0.56;
                if (inH || inV)
                {
                    var sa = p.Slot.A / 255.0;
                    cr = Over(cr, p.Slot.R / 255.0, sa);
                    cg = Over(cg, p.Slot.G / 255.0, sa);
                    cb = Over(cb, p.Slot.B / 255.0, sa);
                }

                pixels[idx + 0] = ToByte(cb * edgeAlpha);
                pixels[idx + 1] = ToByte(cg * edgeAlpha);
                pixels[idx + 2] = ToByte(cr * edgeAlpha);
                pixels[idx + 3] = ToByte(edgeAlpha);
            }
        }
        return CreateBitmap(size, size, pixels);
    }

    private static WriteableBitmap BuildFanRotor(int size, bool blur)
    {
        // Matches CSS: repeating-conic-gradient 5 blades (72deg): oklch(40%) 0 -> oklch(27%) 20 -> oklch(12%) 34..64 -> oklch(40%) 72
        // plus central hub inset 34% radial-gradient(oklch(32%) 0..40%, oklch(14%) 72%).
        var c40 = Oklch.ToColor(0.40, 0, 0);
        var c27 = Oklch.ToColor(0.27, 0, 0);
        var c12 = Oklch.ToColor(0.12, 0, 0);
        var hubHi = Oklch.ToColor(0.32, 0, 0);
        var hubLo = Oklch.ToColor(0.14, 0, 0);

        var pixels = new byte[size * size * 4];
        var half = (size - 1) * 0.5;
        var radius = size * 0.5 - 1.5;

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var dx = (x - half) / radius;
                var dy = (y - half) / radius;
                var r = Math.Sqrt(dx * dx + dy * dy);
                var edgeAlpha = ServerRackMath.Clamp((1.0 - r) * radius * (blur ? 0.5 : 1.0));
                var idx = (y * size + x) * 4;
                if (edgeAlpha <= 0.004)
                {
                    continue;
                }

                double cr, cg, cb;
                if (r < 0.32)
                {
                    var hr = r / 0.32;
                    var t = hr <= 0.40 ? 0.0 : ServerRackMath.Clamp((hr - 0.40) / 0.32);
                    cr = Lerp(hubHi.R, hubLo.R, t) / 255.0;
                    cg = Lerp(hubHi.G, hubLo.G, t) / 255.0;
                    cb = Lerp(hubHi.B, hubLo.B, t) / 255.0;
                }
                else
                {
                    var deg = (Math.Atan2(dy, dx) * 180.0 / Math.PI + 360.0) % 72.0;
                    Color blade;
                    if (deg < 20.0)
                    {
                        var t = deg / 20.0;
                        blade = Color.FromRgb(ToByte(Lerp(c40.R, c27.R, t) / 255.0), ToByte(Lerp(c40.G, c27.G, t) / 255.0), ToByte(Lerp(c40.B, c27.B, t) / 255.0));
                    }
                    else if (deg < 34.0)
                    {
                        var t = (deg - 20.0) / 14.0;
                        blade = Color.FromRgb(ToByte(Lerp(c27.R, c12.R, t) / 255.0), ToByte(Lerp(c27.G, c12.G, t) / 255.0), ToByte(Lerp(c27.B, c12.B, t) / 255.0));
                    }
                    else if (deg < 64.0)
                    {
                        blade = c12;
                    }
                    else
                    {
                        var t = (deg - 64.0) / 8.0;
                        blade = Color.FromRgb(ToByte(Lerp(c12.R, c40.R, t) / 255.0), ToByte(Lerp(c12.G, c40.G, t) / 255.0), ToByte(Lerp(c12.B, c40.B, t) / 255.0));
                    }
                    cr = blade.R / 255.0;
                    cg = blade.G / 255.0;
                    cb = blade.B / 255.0;
                }

                pixels[idx + 0] = ToByte(cb * edgeAlpha);
                pixels[idx + 1] = ToByte(cg * edgeAlpha);
                pixels[idx + 2] = ToByte(cr * edgeAlpha);
                pixels[idx + 3] = ToByte(edgeAlpha);
            }
        }

        if (blur)
        {
            pixels = BoxBlur3x3(pixels, size, size);
        }
        return CreateBitmap(size, size, pixels);
    }

    private static byte[] BoxBlur3x3(byte[] src, int width, int height)
    {
        var dst = new byte[src.Length];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                int b = 0, g = 0, r = 0, a = 0, count = 0;
                for (var oy = -1; oy <= 1; oy++)
                {
                    var yy = y + oy;
                    if (yy < 0 || yy >= height)
                    {
                        continue;
                    }
                    for (var ox = -1; ox <= 1; ox++)
                    {
                        var xx = x + ox;
                        if (xx < 0 || xx >= width)
                        {
                            continue;
                        }
                        var si = (yy * width + xx) * 4;
                        b += src[si + 0];
                        g += src[si + 1];
                        r += src[si + 2];
                        a += src[si + 3];
                        count++;
                    }
                }
                var di = (y * width + x) * 4;
                dst[di + 0] = (byte)(b / count);
                dst[di + 1] = (byte)(g / count);
                dst[di + 2] = (byte)(r / count);
                dst[di + 3] = (byte)(a / count);
            }
        }
        return dst;
    }

    private static WriteableBitmap CreateBitmap(int width, int height, byte[] bgraPixels)
    {
        var bitmap = new WriteableBitmap(
            new PixelSize(width, height),
            new Vector(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Premul);
        using var fb = bitmap.Lock();
        var rowBytes = width * 4;
        if (fb.RowBytes == rowBytes)
        {
            Marshal.Copy(bgraPixels, 0, fb.Address, bgraPixels.Length);
        }
        else
        {
            for (var y = 0; y < height; y++)
            {
                Marshal.Copy(bgraPixels, y * rowBytes, fb.Address + y * fb.RowBytes, rowBytes);
            }
        }
        return bitmap;
    }
}

internal readonly record struct ServerRackPalette(
    Color FrameHi,
    Color Frame,
    Color FrameLo,
    Color Cavity,
    Color MetalHi,
    Color Metal,
    Color MetalLo,
    Color Top,
    Color Bottom,
    Color EnvHi,
    Color EnvLo,
    Color BevelHi,
    Color BevelLo,
    Color BevelSide,
    Color CreaseHi,
    Color CreaseLo,
    Color Ink,
    Color InkSoft,
    Color Emboss,
    double EmbossOffsetY,
    Color Hole,
    Color SlotEdge,
    Color Spec,
    Color SpecSoft,
    Color ScrewHi,
    Color Screw,
    Color ScrewLo,
    Color Slot,
    Color Bezel,
    Color Drop,
    Color Veil,
    Color Floor,
    Color Accent,
    Color Success,
    Color Warning,
    Color FocusRing)
{
    public Color LedOk => Oklch.MixOklab(Success, Colors.White, 0.30);
    public Color LedWarn => Oklch.MixOklab(Warning, Colors.White, 0.18);
    public Color LedAct => Oklch.MixOklab(Accent, Colors.White, 0.28);
    public Color Spark => Oklch.MixOklab(Accent, Colors.White, 0.22);
    public Color SparkWarn => Oklch.MixOklab(Warning, Colors.White, 0.20);
    public Color LcdOk => Oklch.MixOklab(Accent, Colors.White, 0.48);
    public Color LcdBoot => Oklch.ToColor(0.93, 0, 0);
    public Color GlintTint => Oklch.MixOklab(Oklch.ToColor(1.0, 0, 0, 0.85), LedOk, 0.25);
}
