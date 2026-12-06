using System.Numerics;
using System.Runtime.CompilerServices;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>Snapshot of one active gradient lobe handed to the pixel renderer and PNG encoder.</summary>
internal readonly record struct GradientMeshRenderPoint(
    float X,
    float Y,
    float Spread,
    float Opacity,
    Color Color,
    float LinR,
    float LinG,
    float LinB)
{
    public static GradientMeshRenderPoint Create(double x, double y, double spread, double opacity, Color color)
        => new(
            (float)x,
            (float)y,
            (float)Math.Max(0.001, spread),
            (float)Math.Clamp(opacity, 0.0, 1.0),
            color,
            GradientMeshMath.ToLinear(color.R),
            GradientMeshMath.ToLinear(color.G),
            GradientMeshMath.ToLinear(color.B));
}

/// <summary>
/// Pure-managed math and pixel rasterizer shared by <see cref="GradientMeshCanvas"/>, CSS export, and PNG export.
/// Uses smoothstep elliptical radial blending in linear light (matching CSS multi-stop radial gradients without
/// dark complementary fringes), integer-frequency Lissajous orbits for seamless 20-second loops, and deterministic
/// triangular-PDF film grain.
/// </summary>
internal static class GradientMeshMath
{
    private const int SrgbLutSize = 4096;
    private const int SrgbLutMax = SrgbLutSize - 1;
    internal const int GrainTileSize = 128;

    private static readonly float[] s_toLinear = BuildLinearLut();
    private static readonly byte[] s_toSrgb = BuildSrgbLut();
    private static readonly float[] s_grainMidtoneScale255 = BuildGrainMidtoneScaleLut();
    private static readonly float[] s_laneOffsets = BuildLaneOffsets();
    internal static readonly int[] GrainTilePixels = BuildGrainTilePixels(GrainTileSize);

    internal readonly record struct OrbitSpec(
        int Fx,
        int Fy,
        int Fs,
        double PhaseX,
        double PhaseY,
        double PhaseS,
        double AmpX,
        double AmpY,
        double AmpS);

    /// <summary>
    /// Integer-frequency Lissajous orbits for up to 8 points so every orbit repeats without a seam over one
    /// 20-second loop while gently breathing its spread.
    /// </summary>
    internal static readonly OrbitSpec[] Orbits =
    [
        new(1, 2, 1, 0.00, 0.70, 0.20, 0.065, 0.055, 0.060),
        new(2, 1, 1, 1.30, 2.40, 1.80, 0.060, 0.068, 0.055),
        new(1, 1, 2, 2.60, 0.40, 3.10, 0.070, 0.058, 0.050),
        new(2, 3, 1, 4.10, 1.90, 4.50, 0.052, 0.048, 0.060),
        new(3, 2, 2, 5.20, 3.60, 0.90, 0.048, 0.055, 0.050),
        new(1, 3, 1, 0.85, 5.00, 2.35, 0.055, 0.045, 0.055),
        new(3, 1, 2, 3.45, 2.85, 5.40, 0.050, 0.060, 0.050),
        new(2, 2, 1, 1.95, 4.45, 3.90, 0.058, 0.052, 0.060)
    ];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ToLinear(byte channel) => s_toLinear[channel];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte ToSrgb(float linear)
    {
        if (linear <= 0f)
        {
            return 0;
        }
        if (linear >= 1f)
        {
            return 255;
        }
        return s_toSrgb[(int)(linear * SrgbLutMax + 0.5f)];
    }

    /// <summary>Evaluates the periodic Lissajous offset and breathing scale at normalized loop <paramref name="phase"/> (0..1).</summary>
    public static void EvaluateOrbit(int orbitIndex, double phase, double driftWeight, out double ox, out double oy, out double scale)
    {
        if (driftWeight <= 1e-6)
        {
            ox = 0.0;
            oy = 0.0;
            scale = 1.0;
            return;
        }
        var spec = Orbits[(orbitIndex & 0x7FFFFFFF) % Orbits.Length];
        var theta = phase * (Math.PI * 2.0);
        ox = spec.AmpX * Math.Sin(spec.Fx * theta + spec.PhaseX) * driftWeight;
        oy = spec.AmpY * Math.Sin(spec.Fy * theta + spec.PhaseY) * driftWeight;
        scale = 1.0 + spec.AmpS * Math.Sin(spec.Fs * theta + spec.PhaseS) * driftWeight;
    }

    /// <summary>
    /// Exact closed-form critically-damped oscillator step (ζ = 1), unconditionally stable at any timestep with zero
    /// allocations.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void CriticallyDampedStep(ref double value, ref double velocity, double target, double omega, double dt)
    {
        var e = Math.Exp(-omega * dt);
        var x0 = value - target;
        var c2 = velocity + omega * x0;
        var next = x0 + c2 * dt;
        value = target + e * next;
        velocity = e * (c2 - omega * next);
    }

    /// <summary>
    /// Renders the smooth multi-point mesh gradient into a reusable BGRA8888 premultiplied pixel buffer (opaque alpha).
    /// Zero allocations per call; uses row-hoisted lobe culling and portable <see cref="Vector{T}"/> SIMD.
    /// </summary>
    public static void RenderMeshBgra32(
        int[] pixels,
        int width,
        int height,
        Color baseColor,
        ReadOnlySpan<GradientMeshRenderPoint> points,
        float grain)
    {
        if (width <= 0 || height <= 0 || pixels.Length < width * height)
        {
            return;
        }

        var baseR = ToLinear(baseColor.R);
        var baseG = ToLinear(baseColor.G);
        var baseB = ToLinear(baseColor.B);
        var invW = 1f / width;
        var invH = 1f / height;
        var count = points.Length;
        var applyGrain = grain > 0.001f;
        var grainAmp = grain * 0.14f;
        var grainUnitScale = grainAmp * (1f / 65535f);

        Span<float> invSpreads = count <= 32 ? stackalloc float[count] : new float[count];
        for (var i = 0; i < count; i++)
        {
            invSpreads[i] = 1f / MathF.Max(0.001f, points[i].Spread);
        }

        // Per-row active lobe scratch buffers (culled vertically once per scanline).
        Span<float> rowX = count <= 32 ? stackalloc float[count] : new float[count];
        Span<float> rowInvS = count <= 32 ? stackalloc float[count] : new float[count];
        Span<float> rowDy2 = count <= 32 ? stackalloc float[count] : new float[count];
        Span<float> rowOp = count <= 32 ? stackalloc float[count] : new float[count];
        Span<float> rowR = count <= 32 ? stackalloc float[count] : new float[count];
        Span<float> rowG = count <= 32 ? stackalloc float[count] : new float[count];
        Span<float> rowB = count <= 32 ? stackalloc float[count] : new float[count];

        var vecCount = Vector<float>.Count;
        var useSimd = Vector.IsHardwareAccelerated && width >= vecCount && vecCount <= 16;
        Span<int> idxR = stackalloc int[16];
        Span<int> idxG = stackalloc int[16];
        Span<int> idxB = stackalloc int[16];

        var vZero = Vector<float>.Zero;
        var vOne = Vector<float>.One;
        var vTwo = new Vector<float>(2f);
        var vThree = new Vector<float>(3f);
        var vHalf = new Vector<float>(0.5f);
        var vLutMax = new Vector<float>(SrgbLutMax);
        var vBaseR = new Vector<float>(baseR);
        var vBaseG = new Vector<float>(baseG);
        var vBaseB = new Vector<float>(baseB);
        var vInvW = new Vector<float>(invW);
        var vLaneOffset = useSimd ? new Vector<float>(s_laneOffsets) : Vector<float>.Zero;
        var vStepU = new Vector<float>(vecCount * invW);

        var lut = s_toSrgb;
        var midtone = s_grainMidtoneScale255;

        for (var y = 0; y < height; y++)
        {
            var v = (y + 0.5f) * invH;
            var rowOffset = y * width;

            // Cull lobes vertically for this scanline.
            var active = 0;
            for (var i = 0; i < count; i++)
            {
                ref readonly var pt = ref points[i];
                var invS = invSpreads[i];
                var dy = (v - pt.Y) * invS;
                var dy2 = dy * dy;
                if (dy2 < 1f)
                {
                    rowX[active] = pt.X;
                    rowInvS[active] = invS;
                    rowDy2[active] = dy2;
                    rowOp[active] = pt.Opacity;
                    rowR[active] = pt.LinR;
                    rowG[active] = pt.LinG;
                    rowB[active] = pt.LinB;
                    active++;
                }
            }

            var x = 0;
            var rowHash = unchecked((uint)(y * 668265263));

            if (useSimd)
            {
                var limit = width - vecCount;
                var vU = (vLaneOffset + vHalf) * vInvW;

                for (; x <= limit; x += vecCount)
                {
                    var vR = vBaseR;
                    var vG = vBaseG;
                    var vB = vBaseB;

                    for (var i = 0; i < active; i++)
                    {
                        var vDx = (vU - new Vector<float>(rowX[i])) * new Vector<float>(rowInvS[i]);
                        var vD2 = vDx * vDx + new Vector<float>(rowDy2[i]);
                        var mask = Vector.LessThan(vD2, vOne);
                        if (mask == Vector<int>.Zero)
                        {
                            continue;
                        }
                        var vD = Vector.SquareRoot(vD2);
                        var vW = (vOne - vD2 * (vThree - vTwo * vD)) * new Vector<float>(rowOp[i]);
                        vW = Vector.ConditionalSelect(mask, vW, vZero);
                        vR += (new Vector<float>(rowR[i]) - vR) * vW;
                        vG += (new Vector<float>(rowG[i]) - vG) * vW;
                        vB += (new Vector<float>(rowB[i]) - vB) * vW;
                    }

                    Vector.ConvertToInt32(Vector.Min(vOne, Vector.Max(vZero, vR)) * vLutMax + vHalf).CopyTo(idxR);
                    Vector.ConvertToInt32(Vector.Min(vOne, Vector.Max(vZero, vG)) * vLutMax + vHalf).CopyTo(idxG);
                    Vector.ConvertToInt32(Vector.Min(vOne, Vector.Max(vZero, vB)) * vLutMax + vHalf).CopyTo(idxB);

                    var dstBase = rowOffset + x;
                    if (!applyGrain)
                    {
                        for (var k = 0; k < vecCount; k++)
                        {
                            var sr = lut[idxR[k]];
                            var sg = lut[idxG[k]];
                            var sb = lut[idxB[k]];
                            pixels[dstBase + k] = unchecked((int)0xFF000000) | (sr << 16) | (sg << 8) | sb;
                        }
                    }
                    else
                    {
                        var hAcc = unchecked(rowHash + (uint)(x * 374761393));
                        for (var k = 0; k < vecCount; k++)
                        {
                            var sr = lut[idxR[k]];
                            var sg = lut[idxG[k]];
                            var sb = lut[idxB[k]];
                            var n = HashGrainPreScaled(hAcc, grainUnitScale, grainAmp);
                            hAcc = unchecked(hAcc + 374761393u);
                            sr = ApplyGrainByteFast(sr, n, midtone);
                            sg = ApplyGrainByteFast(sg, n, midtone);
                            sb = ApplyGrainByteFast(sb, n, midtone);
                            pixels[dstBase + k] = unchecked((int)0xFF000000) | (sr << 16) | (sg << 8) | sb;
                        }
                    }

                    vU += vStepU;
                }
            }

            // Scalar tail for any remaining pixels.
            var tailHash = unchecked(rowHash + (uint)(x * 374761393));
            for (; x < width; x++)
            {
                var u = (x + 0.5f) * invW;
                var r = baseR;
                var g = baseG;
                var b = baseB;

                for (var i = 0; i < active; i++)
                {
                    var dx = (u - rowX[i]) * rowInvS[i];
                    var d2 = dx * dx + rowDy2[i];
                    if (d2 < 1f)
                    {
                        var d = MathF.Sqrt(d2);
                        var w = (1f - d2 * (3f - 2f * d)) * rowOp[i];
                        r += (rowR[i] - r) * w;
                        g += (rowG[i] - g) * w;
                        b += (rowB[i] - b) * w;
                    }
                }

                var sr = lut[ClampLutIndex(r)];
                var sg = lut[ClampLutIndex(g)];
                var sb = lut[ClampLutIndex(b)];

                if (applyGrain)
                {
                    var n = HashGrainPreScaled(tailHash, grainUnitScale, grainAmp);
                    tailHash = unchecked(tailHash + 374761393u);
                    sr = ApplyGrainByteFast(sr, n, midtone);
                    sg = ApplyGrainByteFast(sg, n, midtone);
                    sb = ApplyGrainByteFast(sb, n, midtone);
                }

                pixels[rowOffset + x] = unchecked((int)0xFF000000) | (sr << 16) | (sg << 8) | sb;
            }
        }
    }

    /// <summary>
    /// Renders a single scanline directly into an RGB24 buffer (3 bytes per pixel) for streaming high-resolution PNG
    /// encoding without allocating a full-frame bitmap. Uses row-hoisted lobe culling and <see cref="Vector{T}"/> SIMD.
    /// </summary>
    public static void RenderRowRgb24(
        byte[] rowBuffer,
        int rowOffset,
        int y,
        int width,
        int height,
        float baseLinR,
        float baseLinG,
        float baseLinB,
        ReadOnlySpan<GradientMeshRenderPoint> points,
        ReadOnlySpan<float> invSpreads,
        float grain)
    {
        var invW = 1f / width;
        var v = (y + 0.5f) / height;
        var count = points.Length;
        var applyGrain = grain > 0.001f;
        var grainAmp = grain * 0.14f;
        var grainUnitScale = grainAmp * (1f / 65535f);
        var lut = s_toSrgb;
        var midtone = s_grainMidtoneScale255;
        var dst = rowOffset;

        Span<float> rowX = count <= 32 ? stackalloc float[count] : new float[count];
        Span<float> rowInvS = count <= 32 ? stackalloc float[count] : new float[count];
        Span<float> rowDy2 = count <= 32 ? stackalloc float[count] : new float[count];
        Span<float> rowOp = count <= 32 ? stackalloc float[count] : new float[count];
        Span<float> rowR = count <= 32 ? stackalloc float[count] : new float[count];
        Span<float> rowG = count <= 32 ? stackalloc float[count] : new float[count];
        Span<float> rowB = count <= 32 ? stackalloc float[count] : new float[count];

        var active = 0;
        for (var i = 0; i < count; i++)
        {
            ref readonly var pt = ref points[i];
            var invS = invSpreads[i];
            var dy = (v - pt.Y) * invS;
            var dy2 = dy * dy;
            if (dy2 < 1f)
            {
                rowX[active] = pt.X;
                rowInvS[active] = invS;
                rowDy2[active] = dy2;
                rowOp[active] = pt.Opacity;
                rowR[active] = pt.LinR;
                rowG[active] = pt.LinG;
                rowB[active] = pt.LinB;
                active++;
            }
        }

        var x = 0;
        var rowHash = unchecked((uint)(y * 668265263));
        var vecCount = Vector<float>.Count;

        if (Vector.IsHardwareAccelerated && width >= vecCount && vecCount <= 16)
        {
            Span<int> idxR = stackalloc int[16];
            Span<int> idxG = stackalloc int[16];
            Span<int> idxB = stackalloc int[16];

            var vZero = Vector<float>.Zero;
            var vOne = Vector<float>.One;
            var vTwo = new Vector<float>(2f);
            var vThree = new Vector<float>(3f);
            var vHalf = new Vector<float>(0.5f);
            var vLutMax = new Vector<float>(SrgbLutMax);
            var vBaseR = new Vector<float>(baseLinR);
            var vBaseG = new Vector<float>(baseLinG);
            var vBaseB = new Vector<float>(baseLinB);
            var vInvW = new Vector<float>(invW);
            var vU = (new Vector<float>(s_laneOffsets) + vHalf) * vInvW;
            var vStepU = new Vector<float>(vecCount * invW);
            var limit = width - vecCount;

            for (; x <= limit; x += vecCount)
            {
                var vR = vBaseR;
                var vG = vBaseG;
                var vB = vBaseB;

                for (var i = 0; i < active; i++)
                {
                    var vDx = (vU - new Vector<float>(rowX[i])) * new Vector<float>(rowInvS[i]);
                    var vD2 = vDx * vDx + new Vector<float>(rowDy2[i]);
                    var mask = Vector.LessThan(vD2, vOne);
                    if (mask == Vector<int>.Zero)
                    {
                        continue;
                    }
                    var vD = Vector.SquareRoot(vD2);
                    var vW = (vOne - vD2 * (vThree - vTwo * vD)) * new Vector<float>(rowOp[i]);
                    vW = Vector.ConditionalSelect(mask, vW, vZero);
                    vR += (new Vector<float>(rowR[i]) - vR) * vW;
                    vG += (new Vector<float>(rowG[i]) - vG) * vW;
                    vB += (new Vector<float>(rowB[i]) - vB) * vW;
                }

                Vector.ConvertToInt32(Vector.Min(vOne, Vector.Max(vZero, vR)) * vLutMax + vHalf).CopyTo(idxR);
                Vector.ConvertToInt32(Vector.Min(vOne, Vector.Max(vZero, vG)) * vLutMax + vHalf).CopyTo(idxG);
                Vector.ConvertToInt32(Vector.Min(vOne, Vector.Max(vZero, vB)) * vLutMax + vHalf).CopyTo(idxB);

                if (!applyGrain)
                {
                    for (var k = 0; k < vecCount; k++)
                    {
                        rowBuffer[dst++] = lut[idxR[k]];
                        rowBuffer[dst++] = lut[idxG[k]];
                        rowBuffer[dst++] = lut[idxB[k]];
                    }
                }
                else
                {
                    var hAcc = unchecked(rowHash + (uint)(x * 374761393));
                    for (var k = 0; k < vecCount; k++)
                    {
                        var sr = lut[idxR[k]];
                        var sg = lut[idxG[k]];
                        var sb = lut[idxB[k]];
                        var n = HashGrainPreScaled(hAcc, grainUnitScale, grainAmp);
                        hAcc = unchecked(hAcc + 374761393u);
                        rowBuffer[dst++] = ApplyGrainByteFast(sr, n, midtone);
                        rowBuffer[dst++] = ApplyGrainByteFast(sg, n, midtone);
                        rowBuffer[dst++] = ApplyGrainByteFast(sb, n, midtone);
                    }
                }

                vU += vStepU;
            }
        }

        var tailHash = unchecked(rowHash + (uint)(x * 374761393));
        for (; x < width; x++)
        {
            var u = (x + 0.5f) * invW;
            var r = baseLinR;
            var g = baseLinG;
            var b = baseLinB;

            for (var i = 0; i < active; i++)
            {
                var dx = (u - rowX[i]) * rowInvS[i];
                var d2 = dx * dx + rowDy2[i];
                if (d2 < 1f)
                {
                    var d = MathF.Sqrt(d2);
                    var w = (1f - d2 * (3f - 2f * d)) * rowOp[i];
                    r += (rowR[i] - r) * w;
                    g += (rowG[i] - g) * w;
                    b += (rowB[i] - b) * w;
                }
            }

            var sr = lut[ClampLutIndex(r)];
            var sg = lut[ClampLutIndex(g)];
            var sb = lut[ClampLutIndex(b)];

            if (applyGrain)
            {
                var n = HashGrainPreScaled(tailHash, grainUnitScale, grainAmp);
                tailHash = unchecked(tailHash + 374761393u);
                sr = ApplyGrainByteFast(sr, n, midtone);
                sg = ApplyGrainByteFast(sg, n, midtone);
                sb = ApplyGrainByteFast(sb, n, midtone);
            }

            rowBuffer[dst++] = sr;
            rowBuffer[dst++] = sg;
            rowBuffer[dst++] = sb;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ClampLutIndex(float linear)
    {
        if (linear <= 0f)
        {
            return 0;
        }
        if (linear >= 1f)
        {
            return SrgbLutMax;
        }
        return (int)(linear * SrgbLutMax + 0.5f);
    }

    /// <summary>Deterministic triangular-PDF noise in [-1, 1] for analog film grain without grid artifacts.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static float HashGrain(int x, int y)
    {
        var h = unchecked((uint)(x * 374761393 + y * 668265263));
        h = unchecked((h ^ (h >> 13)) * 1274126177u);
        h ^= h >> 16;
        var a = (h & 0xFFFFu) * (1f / 65535f);
        var b = (h >> 16) * (1f / 65535f);
        return (a + b) - 1f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float HashGrainPreScaled(uint seed, float grainUnitScale, float grainAmp)
    {
        var h = unchecked((seed ^ (seed >> 13)) * 1274126177u);
        h ^= h >> 16;
        return ((h & 0xFFFFu) + (h >> 16)) * grainUnitScale - grainAmp;
    }

    /// <summary>Soft-light / overlay-weighted monochrome grain modulation on one sRGB channel byte using a precomputed LUT.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte ApplyGrainByteFast(byte channel, float signedDelta, float[] midtoneScale255)
    {
        var modulated = channel + signedDelta * midtoneScale255[channel];
        if (modulated <= 0f)
        {
            return 0;
        }
        if (modulated >= 255f)
        {
            return 255;
        }
        return (byte)(modulated + 0.5f);
    }

    private static float[] BuildGrainMidtoneScaleLut()
    {
        var lut = new float[256];
        for (var i = 0; i < 256; i++)
        {
            var c = i * (1f / 255f);
            lut[i] = 255f * (0.55f + 0.45f * (1f - MathF.Abs(2f * c - 1f)));
        }
        return lut;
    }

    private static float[] BuildLaneOffsets()
    {
        var arr = new float[16];
        for (var i = 0; i < arr.Length; i++)
        {
            arr[i] = i;
        }
        return arr;
    }

    private static float[] BuildLinearLut()
    {
        var lut = new float[256];
        for (var i = 0; i < 256; i++)
        {
            var s = i / 255.0;
            lut[i] = (float)(s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4));
        }
        return lut;
    }

    private static byte[] BuildSrgbLut()
    {
        var lut = new byte[SrgbLutSize];
        for (var i = 0; i < SrgbLutSize; i++)
        {
            var l = i / (double)SrgbLutMax;
            var s = l <= 0.0031308 ? 12.92 * l : 1.055 * Math.Pow(l, 1.0 / 2.4) - 0.055;
            lut[i] = (byte)Math.Clamp(Math.Round(s * 255.0), 0, 255);
        }
        return lut;
    }

    private static int[] BuildGrainTilePixels(int size)
    {
        var pixels = new int[size * size];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var n = HashGrain(x + 1013, y + 2029);
                var abs = MathF.Abs(n);
                var alpha = (byte)Math.Clamp((int)(abs * 255f + 0.5f), 0, 255);
                var premul = n >= 0f ? alpha : (byte)0;
                pixels[y * size + x] = (alpha << 24) | (premul << 16) | (premul << 8) | premul;
            }
        }
        return pixels;
    }
}
