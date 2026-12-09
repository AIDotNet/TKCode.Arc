using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>
/// The orb's body as pixels: a small square texture (about one texel per 2 px, smoothed when drawn) of a two-tint fluid
/// marble with a sphere's shading, a fresnel rim, a soft specular spot, the thinking band and the swirl. It is computed on
/// the CPU into a reused buffer (no allocation per frame) and drawn clipped to the outline geometry, which keeps the edge
/// sharp. There is no GPU shader: the repository uses Avalonia's drawing API only.
/// </summary>
internal sealed class VoiceOrbTexture
{
    /// <summary>The texture covers ±<see cref="Extent"/> mean radii around the centre (the swell never passes it).</summary>
    public const double Extent = 1.16;

    private static readonly byte[] s_perm = BuildPermutation();

    private int[] _pixels = [];

    // Per-texel values that depend only on the texel's place (rebuilt when the side changes): its coordinates, the swirl's
    // falloff, the angle around the centre and the base weights of the limb shading, the fresnel rim, the specular spot and
    // the band's radial profile. Each frame then only evaluates the noise and the motion.
    private float[] _ux = [];
    private float[] _uy = [];
    private float[] _falloff = [];
    private float[] _angle = [];
    private float[] _limb = [];
    private float[] _fresnel = [];
    private float[] _specular = [];
    private float[] _bandRadial = [];
    private int[] _insideIndices = [];

    // exp(-(δ/0.63)²) for the band's angular profile, δ in [-π, π].
    private const int BandTableSize = 1024;
    private static readonly float[] s_bandAngular = BuildBandTable();

    /// <summary>The texture's side in texels.</summary>
    public int Side { get; private set; }

    /// <summary>The last frame's pixels (premultiplied BGRA, row-major; texels beyond the outline's reach stay 0).</summary>
    public int[] Pixels => _pixels;

    /// <summary>The texture side for an orb of <paramref name="size"/> DIP: one texel per 2 DIP, 32 to 112.</summary>
    public static int SideFor(double size) => Math.Clamp((int)Math.Ceiling(size * 0.36), 32, 112);

    /// <summary>Resizes the buffers when <paramref name="side"/> changed and precomputes the per-texel values.</summary>
    public void Ensure(int side)
    {
        if (side == Side)
        {
            return;
        }
        Side = side;
        var n = side * side;
        _pixels = new int[n];
        _ux = new float[n];
        _uy = new float[n];
        _falloff = new float[n];
        _angle = new float[n];
        _limb = new float[n];
        _fresnel = new float[n];
        _specular = new float[n];
        _bandRadial = new float[n];
        var insideCount = 0;
        var insideBuffer = new int[n];
        var step = 2 * Extent / side;
        for (var y = 0; y < side; y++)
        {
            var uy = -Extent + (y + 0.5) * step;
            for (var x = 0; x < side; x++)
            {
                var ux = -Extent + (x + 0.5) * step;
                var i = y * side + x;
                var r = Math.Sqrt(ux * ux + uy * uy);
                var rc = Math.Min(r, 1);
                _ux[i] = (float)ux;
                _uy[i] = (float)uy;
                _falloff[i] = (float)((1 - rc) * (1 - rc));
                _angle[i] = (float)Math.Atan2(uy, ux);
                _limb[i] = (float)(rc * rc);
                var fd = (rc - 0.93) / 0.06;
                _fresnel[i] = (float)Math.Exp(-fd * fd);
                var sx = ux + 0.38;
                var sy = uy + 0.42;
                _specular[i] = (float)Math.Exp(-(sx * sx + sy * sy) / 0.16);
                var rd = (rc - 0.86) / 0.17;
                _bandRadial[i] = r > 0.35 ? (float)Math.Exp(-rd * rd) : 0f;
                // The outline never passes the texture's inscribed circle (Extent) and clips everything outside it: those
                // texels are never seen. One texel of margin keeps the bilinear filter at the edge fed.
                if (r <= Extent + step)
                {
                    insideBuffer[insideCount++] = i;
                }
            }
        }
        _insideIndices = insideBuffer[..insideCount];
    }

    /// <summary>Colors and finish for one theme and tint (rebuilt only when they change).</summary>
    public readonly record struct Palette(
        Color Dark,
        Color Light,
        Color Band,
        Color Highlight,
        double Limb,
        double Fresnel,
        double Specular);

    /// <summary>Renders the body for the current <paramref name="model"/>.</summary>
    public void Render(VoiceOrbModel model, in Palette palette)
    {
        var side = Side;
        if (side == 0)
        {
            return;
        }
        var flow = (float)model.Flow;
        var twist = (float)model.Twist;
        var band = (float)model.BandStrength;
        var bandAngle = (float)model.BandAngle;
        var saturation = (float)model.SaturationFactor;
        var glow = 0.12f * band;
        var dr = palette.Dark.R * (1f / 255f);
        var dg = palette.Dark.G * (1f / 255f);
        var db = palette.Dark.B * (1f / 255f);
        var lr = palette.Light.R * (1f / 255f);
        var lg = palette.Light.G * (1f / 255f);
        var lb = palette.Light.B * (1f / 255f);
        var br = palette.Band.R * (1f / 255f);
        var bg = palette.Band.G * (1f / 255f);
        var bb = palette.Band.B * (1f / 255f);
        var hr = palette.Highlight.R * (1f / 255f);
        var hg = palette.Highlight.G * (1f / 255f);
        var hb = palette.Highlight.B * (1f / 255f);
        var limbK = (float)palette.Limb;
        var fresnelK = (float)palette.Fresnel;
        var specularK = (float)palette.Specular;
        // The whole field turns slowly and drifts; the swirl twists it more near the centre.
        var spin = 0.07f * flow;
        var driftX = 0.11f * flow;
        var driftY = -0.07f * flow;
        var w1y = 9.2f + 0.13f * flow;
        var w2x = 8.3f - 0.1f * flow;
        // Without a swirl the turn is the same for every texel: one sine and cosine for the frame.
        var swirl = MathF.Abs(twist) > 0.002f;
        var (ss, cs) = MathF.SinCos(spin);
        var drawBand = band > 0.002f;
        var bandWeight = 0.9f * band;
        const float twoPi = 2f * MathF.PI;
        const float invTwoPi = 1f / twoPi;
        const float tableScale = BandTableSize / twoPi;
        var muted = saturation < 0.999f;
        var dim = 0.9f + 0.1f * saturation;
        var pixels = _pixels;
        var uxArr = _ux;
        var uyArr = _uy;
        var falloffArr = _falloff;
        var angleArr = _angle;
        var limbArr = _limb;
        var fresnelArr = _fresnel;
        var specularArr = _specular;
        var bandRadialArr = _bandRadial;
        var bandAngular = s_bandAngular;
        var perm = s_perm;
        var inside = _insideIndices;
        var dlr = lr - dr;
        var dlg = lg - dg;
        var dlb = lb - db;

        for (var idx = 0; idx < inside.Length; idx++)
        {
            var i = inside[idx];
            var ux = uxArr[i];
            var uy = uyArr[i];
            var ct = cs;
            var st = ss;
            if (swirl)
            {
                (st, ct) = MathF.SinCos(twist * falloffArr[i] + spin);
            }
            var qx = ux * ct - uy * st + driftX;
            var qy = ux * st + uy * ct + driftY;
            // Domain warp: two noise fields displace the third, which gives the soft, folded marble.
            var w1 = NoiseF(perm, qx + 1.7f, qy + w1y);
            var w2 = NoiseF(perm, qx + w2x, qy + 2.8f);
            var m = NoiseF(perm, qx * 1.3f + 1.3f * w1, qy * 1.3f + 1.3f * w2);
            // Broad, soft folds: mostly mid tones, the light tint only on the crests.
            var s = Math.Clamp((m + 0.5f) * (1f / 1.05f), 0f, 1f);
            var stripe = s * s * (3f - 2f * s);
            var t = 0.1f + 0.9f * stripe * stripe * (0.6f + 0.4f * stripe);
            var cr = dr + dlr * t;
            var cg = dg + dlg * t;
            var cb = db + dlb * t;
            // Thinking lifts the whole body toward the light tint.
            cr += (lr - cr) * glow;
            cg += (lg - cg) * glow;
            cb += (lb - cb) * glow;
            // Sphere shading (darker toward the limb) and a fresnel rim just inside the edge.
            var shade = 1f - limbK * limbArr[i];
            cr *= shade;
            cg *= shade;
            cb *= shade;
            var fresnel = fresnelK * fresnelArr[i];
            cr += (lr - cr) * fresnel;
            cg += (lg - cg) * fresnel;
            cb += (lb - cb) * fresnel;
            // A soft specular spot up and to the left.
            var spec = specularK * specularArr[i];
            cr += (hr - cr) * spec;
            cg += (hg - cg) * spec;
            cb += (hb - cb) * spec;
            // The thinking band: a bright arc just inside the rim (half width ≈ 60°).
            if (drawBand)
            {
                var bandR = bandRadialArr[i];
                if (bandR > 0f)
                {
                    var delta = angleArr[i] - bandAngle;
                    delta -= twoPi * MathF.Floor((delta + MathF.PI) * invTwoPi);
                    var slot = (int)((delta + MathF.PI) * tableScale);
                    var weight = bandWeight * bandAngular[Math.Clamp(slot, 0, BandTableSize - 1)] * bandR;
                    cr += (br - cr) * weight;
                    cg += (bg - cg) * weight;
                    cb += (bb - cb) * weight;
                }
            }
            // Muted: color drains toward gray and dims a little.
            if (muted)
            {
                var luma = 0.2126f * cr + 0.7152f * cg + 0.0722f * cb;
                cr = (luma + (cr - luma) * saturation) * dim;
                cg = (luma + (cg - luma) * saturation) * dim;
                cb = (luma + (cb - luma) * saturation) * dim;
            }
            var R = (int)(Math.Clamp(cr, 0f, 1f) * 255f + 0.5f);
            var G = (int)(Math.Clamp(cg, 0f, 1f) * 255f + 0.5f);
            var B = (int)(Math.Clamp(cb, 0f, 1f) * 255f + 0.5f);
            pixels[i] = unchecked((int)(0xFF000000u | ((uint)R << 16) | ((uint)G << 8) | (uint)B));
        }
    }

    private static float NoiseF(byte[] p, float x, float y)
    {
        var xf = MathF.Floor(x);
        var yf = MathF.Floor(y);
        var xi = (int)xf & 255;
        var yi = (int)yf & 255;
        x -= xf;
        y -= yf;
        var u = x * x * x * (x * (x * 6f - 15f) + 10f);
        var v = y * y * y * (y * (y * 6f - 15f) + 10f);
        var pxi = p[xi];
        var pxi1 = p[xi + 1];
        var aa = p[pxi + yi];
        var ab = p[pxi + yi + 1];
        var ba = p[pxi1 + yi];
        var bb = p[pxi1 + yi + 1];
        var x1 = GradF(aa, x, y) + (GradF(ba, x - 1f, y) - GradF(aa, x, y)) * u;
        var x2 = GradF(ab, x, y - 1f) + (GradF(bb, x - 1f, y - 1f) - GradF(ab, x, y - 1f)) * u;
        return x1 + (x2 - x1) * v;
    }

    private static float GradF(int hash, float x, float y) => (hash & 7) switch
    {
        0 => x + y,
        1 => -x + y,
        2 => x - y,
        3 => -x - y,
        4 => x,
        5 => -x,
        6 => y,
        _ => -y
    };

    private static float[] BuildBandTable()
    {
        var table = new float[BandTableSize];
        for (var i = 0; i < BandTableSize; i++)
        {
            var delta = (i + 0.5) / BandTableSize * 2 * Math.PI - Math.PI;
            var ad = delta / 0.63;
            table[i] = (float)Math.Exp(-ad * ad);
        }
        return table;
    }

    /// <summary>2D gradient noise (Perlin), roughly −0.7 to 0.7.</summary>
    internal static double Noise(double x, double y)
    {
        var xf = Math.Floor(x);
        var yf = Math.Floor(y);
        var xi = (int)xf & 255;
        var yi = (int)yf & 255;
        x -= xf;
        y -= yf;
        var u = x * x * x * (x * (x * 6 - 15) + 10);
        var v = y * y * y * (y * (y * 6 - 15) + 10);
        var p = s_perm;
        var aa = p[p[xi] + yi];
        var ab = p[p[xi] + yi + 1];
        var ba = p[p[xi + 1] + yi];
        var bb = p[p[xi + 1] + yi + 1];
        var x1 = Lerp(Grad(aa, x, y), Grad(ba, x - 1, y), u);
        var x2 = Lerp(Grad(ab, x, y - 1), Grad(bb, x - 1, y - 1), u);
        return Lerp(x1, x2, v);
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static double Grad(int hash, double x, double y) => (hash & 7) switch
    {
        0 => x + y,
        1 => -x + y,
        2 => x - y,
        3 => -x - y,
        4 => x,
        5 => -x,
        6 => y,
        _ => -y
    };

    private static byte[] BuildPermutation()
    {
        // A fixed shuffle (xorshift with a constant seed), so every orb shows the same marble for the same time.
        var source = new byte[256];
        for (var i = 0; i < 256; i++)
        {
            source[i] = (byte)i;
        }
        var state = 0x2545F491u;
        for (var i = 255; i > 0; i--)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            var j = (int)(state % (uint)(i + 1));
            (source[i], source[j]) = (source[j], source[i]);
        }
        var perm = new byte[512 + 2];
        for (var i = 0; i < perm.Length; i++)
        {
            perm[i] = source[i & 255];
        }
        return perm;
    }
}
