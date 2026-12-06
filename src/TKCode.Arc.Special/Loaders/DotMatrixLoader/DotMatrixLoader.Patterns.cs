using TKCode.Arc.Motion;

namespace TKCode.Arc;

/// <summary>
/// Pure geometry, pattern math, progress fill orderings, resolution glyphs and error shake curve for
/// <see cref="DotMatrixLoader"/> (Arc dot matrix loader, design reference). Free of Avalonia UI types so every
/// pattern, fill order, glyph and spring frame can be tested deterministically.
/// </summary>
internal static class DotMatrixPatterns
{
    /// <summary>Default dot count along each axis (7 by 7 = 49 dots).</summary>
    public const int DefaultGridSize = 7;

    /// <summary>Minimum supported grid dimension (5 by 5).</summary>
    public const int MinGridSize = 5;

    /// <summary>Maximum supported grid dimension (15 by 15).</summary>
    public const int MaxGridSize = 15;

    /// <summary>Reference square viewBox in logical units (70 by 70).</summary>
    public const double ViewBox = 70.0;

    /// <summary>Delay between successive dots along the success check stroke (45 ms per dot).</summary>
    public const double CheckStagger = 0.045;

    /// <summary>Delay between successive dots along the error cross strokes (30 ms per dot).</summary>
    public const double CrossStagger = 0.030;

    /// <summary>Total center-to-corner spread as non-glyph dots fade out on resolution (130 ms).</summary>
    public const double CenterFadeSpread = 0.13;

    /// <summary>Delay before the error horizontal shake begins after entering Error.</summary>
    public const double ShakeDelay = 0.06;

    /// <summary>Duration of the damped horizontal error shake.</summary>
    public const double ShakeDuration = 0.42;

    /// <summary>Initial horizontal shake amplitude in 70-unit viewBox units.</summary>
    public const double ShakeAmplitude = 3.2;

    /// <summary>Duration of the OKLab color crossfade between loading, success and error tones.</summary>
    public const double ToneDuration = 0.24;

    /// <summary>Longest frame step accepted by the engine so stalled frames never jump the loop.</summary>
    public const double MaxStep = 1.0 / 16.0;

    // Deterministic per-column paces (cycles/s) and phase offsets for the canonical 7-column Rain variant.
    private static readonly double[] s_rainSpeeds = [0.72, 1.02, 0.62, 0.90, 0.68, 1.08, 0.82];
    private static readonly double[] s_rainPhases = [0.00, 0.43, 0.19, 0.71, 0.34, 0.86, 0.57];

    /// <summary>Positive modulo wrapping <paramref name="value"/> into [0, <paramref name="period"/>).</summary>
    public static double Wrap(double value, double period)
    {
        if (period <= 0)
        {
            return 0;
        }
        var result = value - period * Math.Floor(value / period);
        return result >= period ? 0 : result;
    }

    /// <summary>
    /// Representative frozen loop time (in seconds) shown under reduced motion or motion off so every variant
    /// displays its unmistakable signature pose.
    /// </summary>
    public static double RepresentativeTime(DotMatrixLoaderVariant variant) => variant switch
    {
        DotMatrixLoaderVariant.Wave => 0.72,
        DotMatrixLoaderVariant.Spiral => 0.25,
        DotMatrixLoaderVariant.Rain => 0.60,
        DotMatrixLoaderVariant.Ripple => 0.45,
        DotMatrixLoaderVariant.Snake => 0.50,
        DotMatrixLoaderVariant.Scan => 0.42,
        _ => 0.72
    };

    /// <summary>
    /// Clockwise angle in radians measured from 12 o'clock (0, -1), normalized into [0, 2π).
    /// </summary>
    public static double ClockAngle(double dx, double dy)
    {
        var angle = Math.Atan2(dx, -dy);
        if (angle < -1e-12)
        {
            angle += 2.0 * Math.PI;
        }
        return angle < 0 ? 0 : angle;
    }

    /// <summary>
    /// Precomputes nested concentric square ring coordinates for every dot in a <paramref name="gridSize"/> square:
    /// <paramref name="ringIndex"/> is 0 for the outermost ring inward (-1 for an odd grid's center dot),
    /// <paramref name="ringPos"/> is the clockwise index around that ring starting at its top-left corner, and
    /// <paramref name="ringLen"/> is the number of dots in that ring.
    /// </summary>
    public static void ComputeRingTable(int gridSize, int[] ringIndex, int[] ringPos, int[] ringLen)
    {
        var half = gridSize / 2;
        var isOdd = (gridSize & 1) == 1;
        for (var r = 0; r < gridSize; r++)
        {
            for (var c = 0; c < gridSize; c++)
            {
                var idx = r * gridSize + c;
                var k = Math.Min(Math.Min(r, c), Math.Min(gridSize - 1 - r, gridSize - 1 - c));
                if (isOdd && k == half)
                {
                    ringIndex[idx] = -1;
                    ringPos[idx] = 0;
                    ringLen[idx] = 1;
                    continue;
                }
                var hi = gridSize - 1 - k;
                var side = hi - k;
                var len = 4 * side;
                int pos;
                if (r == k && c < hi)
                {
                    pos = c - k;
                }
                else if (c == hi && r < hi)
                {
                    pos = side + (r - k);
                }
                else if (r == hi && c > k)
                {
                    pos = 2 * side + (hi - c);
                }
                else
                {
                    pos = 3 * side + (hi - r);
                }
                ringIndex[idx] = k;
                ringPos[idx] = pos;
                ringLen[idx] = len;
            }
        }
    }

    /// <summary>
    /// Writes a strict bijective fill rank in [0, N*N - 1] for every dot according to <paramref name="variant"/>'s
    /// progress order: Wave left-to-right, Spiral clock-hand from 12, Rain bottom-up tank, Ripple growing disc,
    /// Snake outside-in rings, Scan row-by-row printer.
    /// </summary>
    public static void BuildFillOrder(DotMatrixLoaderVariant variant, int gridSize, int[] ranks)
    {
        var count = gridSize * gridSize;
        switch (variant)
        {
            case DotMatrixLoaderVariant.Wave:
            {
                for (var r = 0; r < gridSize; r++)
                {
                    for (var c = 0; c < gridSize; c++)
                    {
                        ranks[r * gridSize + c] = c * gridSize + r;
                    }
                }
                return;
            }
            case DotMatrixLoaderVariant.Rain:
            {
                for (var r = 0; r < gridSize; r++)
                {
                    var fromBottom = gridSize - 1 - r;
                    for (var c = 0; c < gridSize; c++)
                    {
                        ranks[r * gridSize + c] = fromBottom * gridSize + c;
                    }
                }
                return;
            }
            case DotMatrixLoaderVariant.Scan:
            {
                for (var i = 0; i < count; i++)
                {
                    ranks[i] = i;
                }
                return;
            }
            case DotMatrixLoaderVariant.Spiral:
            {
                var center = (gridSize - 1) / 2.0;
                var entries = new (int Index, double Primary, double Secondary)[count];
                for (var r = 0; r < gridSize; r++)
                {
                    for (var c = 0; c < gridSize; c++)
                    {
                        var idx = r * gridSize + c;
                        var dx = c - center;
                        var dy = r - center;
                        var distSq = dx * dx + dy * dy;
                        if (distSq < 1e-12)
                        {
                            entries[idx] = (idx, -1.0, 0.0);
                        }
                        else
                        {
                            entries[idx] = (idx, ClockAngle(dx, dy), distSq);
                        }
                    }
                }
                Array.Sort(entries, static (a, b) =>
                {
                    var cmp = a.Primary.CompareTo(b.Primary);
                    if (cmp != 0)
                    {
                        return cmp;
                    }
                    cmp = a.Secondary.CompareTo(b.Secondary);
                    return cmp != 0 ? cmp : a.Index.CompareTo(b.Index);
                });
                for (var rank = 0; rank < count; rank++)
                {
                    ranks[entries[rank].Index] = rank;
                }
                return;
            }
            case DotMatrixLoaderVariant.Ripple:
            {
                var center = (gridSize - 1) / 2.0;
                var entries = new (int Index, double DistSq, double Angle)[count];
                for (var r = 0; r < gridSize; r++)
                {
                    for (var c = 0; c < gridSize; c++)
                    {
                        var idx = r * gridSize + c;
                        var dx = c - center;
                        var dy = r - center;
                        var distSq = dx * dx + dy * dy;
                        var angle = distSq < 1e-12 ? 0.0 : ClockAngle(dx, dy);
                        entries[idx] = (idx, distSq, angle);
                    }
                }
                Array.Sort(entries, static (a, b) =>
                {
                    var cmp = a.DistSq.CompareTo(b.DistSq);
                    if (cmp != 0)
                    {
                        return cmp;
                    }
                    cmp = a.Angle.CompareTo(b.Angle);
                    return cmp != 0 ? cmp : a.Index.CompareTo(b.Index);
                });
                for (var rank = 0; rank < count; rank++)
                {
                    ranks[entries[rank].Index] = rank;
                }
                return;
            }
            case DotMatrixLoaderVariant.Snake:
            default:
            {
                var ringCount = gridSize / 2;
                var rank = 0;
                for (var k = 0; k < ringCount; k++)
                {
                    var hi = gridSize - 1 - k;
                    for (var c = k; c < hi; c++)
                    {
                        ranks[k * gridSize + c] = rank++;
                    }
                    for (var r = k; r < hi; r++)
                    {
                        ranks[r * gridSize + hi] = rank++;
                    }
                    for (var c = hi; c > k; c--)
                    {
                        ranks[hi * gridSize + c] = rank++;
                    }
                    for (var r = hi; r > k; r--)
                    {
                        ranks[r * gridSize + k] = rank++;
                    }
                }
                if ((gridSize & 1) == 1)
                {
                    var mid = gridSize / 2;
                    ranks[mid * gridSize + mid] = rank;
                }
                return;
            }
        }
    }

    /// <summary>
    /// Writes stroke step indices (0, 1, 2, ...) for the pixel-art checkmark glyph along its natural pen path
    /// (short downward diagonal to the vertex, then long upward diagonal) and -1 for all non-glyph dots.
    /// On the canonical 7 by 7 grid this produces the 7-dot check: (3,0), (4,1), (5,2), (4,3), (3,4), (2,5), (1,6).
    /// </summary>
    public static int BuildCheckGlyph(int gridSize, int[] strokeIndex)
    {
        Array.Fill(strokeIndex, -1);
        var pad = gridSize >= 10 ? 1 : 0;
        var span = gridSize - 1 - 2 * pad;
        var shortLen = Math.Max(1, span / 3);
        var longLen = span - shortLen;
        var rTop = Math.Max(0, (gridSize - 1 - longLen) / 2);
        var rBot = Math.Min(gridSize - 1, rTop + longLen);
        var cStart = pad;
        var cMid = cStart + shortLen;
        var rStart = rBot - shortLen;

        var step = 0;
        for (var k = 0; k <= shortLen; k++)
        {
            var r = rStart + k;
            var c = cStart + k;
            if (r >= 0 && r < gridSize && c >= 0 && c < gridSize)
            {
                strokeIndex[r * gridSize + c] = step++;
            }
        }
        for (var k = 1; k <= longLen; k++)
        {
            var r = rBot - k;
            var c = cMid + k;
            if (r >= 0 && r < gridSize && c >= 0 && c < gridSize)
            {
                strokeIndex[r * gridSize + c] = step++;
            }
        }
        return step;
    }

    /// <summary>
    /// Writes stroke step indices (0, 1, 2, ...) for the pixel-art cross glyph (top-left to bottom-right diagonal,
    /// then top-right to bottom-left diagonal) and -1 for all non-glyph dots.
    /// On the canonical 7 by 7 grid this produces a centered 5 by 5 cross across rows and columns 1..5 (9 dots).
    /// </summary>
    public static int BuildCrossGlyph(int gridSize, int[] strokeIndex)
    {
        Array.Fill(strokeIndex, -1);
        var inset = gridSize >= 7 ? Math.Max(1, gridSize / 6) : 0;
        var len = gridSize - 2 * inset;
        var step = 0;
        for (var k = 0; k < len; k++)
        {
            var r = inset + k;
            var c = inset + k;
            strokeIndex[r * gridSize + c] = step++;
        }
        for (var k = 0; k < len; k++)
        {
            var r = inset + k;
            var c = gridSize - 1 - inset - k;
            var idx = r * gridSize + c;
            if (strokeIndex[idx] < 0)
            {
                strokeIndex[idx] = step++;
            }
        }
        return step;
    }

    /// <summary>
    /// Evaluates the indeterminate pattern intensity in [0, 1] for a single dot at (<paramref name="row"/>,
    /// <paramref name="col"/>) at loop time <paramref name="time"/> (seconds).
    /// </summary>
    public static double PatternAt(DotMatrixLoaderVariant variant, int row, int col, int gridSize, double time,
        int ringIndex, int ringPos, int ringLen)
    {
        switch (variant)
        {
            case DotMatrixLoaderVariant.Wave:
            {
                var denom = Math.Max(1, 2 * (gridSize - 1));
                var diag = (row + col) / (double)denom;
                var cross = (col - row) / (double)denom;
                var phase = 2.0 * Math.PI * (time / 1.45 - diag * 1.15) + cross * 0.45;
                var swell = 0.5 + 0.5 * Math.Sin(phase);
                return Math.Pow(swell, 1.65);
            }
            case DotMatrixLoaderVariant.Spiral:
            {
                var center = (gridSize - 1) / 2.0;
                var dx = col - center;
                var dy = row - center;
                var dist = Math.Sqrt(dx * dx + dy * dy);
                if (dist < 1e-6)
                {
                    return 0.58 + 0.30 * (0.5 + 0.5 * Math.Sin(2.0 * Math.PI * time / 1.35));
                }
                var theta = ClockAngle(dx, dy);
                var twist = dist * (0.72 * 7.0 / gridSize);
                var armPhase = 2.0 * theta - twist - 2.0 * Math.PI * time / 1.35;
                var arm = 0.5 + 0.5 * Math.Cos(armPhase);
                return Math.Pow(arm, 2.2);
            }
            case DotMatrixLoaderVariant.Rain:
            {
                var colSpeed = col < s_rainSpeeds.Length
                    ? s_rainSpeeds[col]
                    : 0.64 + 0.44 * Wrap(col * 0.61803398875 + 0.17, 1.0);
                var colPhase = col < s_rainPhases.Length
                    ? s_rainPhases[col]
                    : Wrap(col * 0.38196601125 + 0.11, 1.0);
                var travelSpan = gridSize + 3.5;
                var trailLen = Math.Max(2.2, gridSize * 0.48);
                var head = Wrap(time * colSpeed + colPhase, 1.0) * travelSpan - 1.0;
                var dropA = EvalRainDrop(row, head, trailLen);
                var dropB = EvalRainDrop(row, head + travelSpan, trailLen);
                return Math.Clamp(Math.Max(dropA, dropB), 0, 1);
            }
            case DotMatrixLoaderVariant.Ripple:
            {
                var center = (gridSize - 1) / 2.0;
                var dx = col - center;
                var dy = row - center;
                var dist = Math.Sqrt(dx * dx + dy * dy);
                var maxDist = Math.Max(1e-6, Math.Sqrt(2.0) * center);
                var wavelength = Math.Max(2.2, gridSize * 0.52);
                var phase = 2.0 * Math.PI * (time / 1.35 - dist / wavelength);
                var ringWave = 0.5 + 0.5 * Math.Sin(phase);
                var ring = ringWave * ringWave;
                var attenuation = 1.0 - 0.16 * (dist / maxDist);
                return Math.Clamp(ring * attenuation, 0, 1);
            }
            case DotMatrixLoaderVariant.Snake:
            {
                if (ringIndex < 0 || ringLen <= 1)
                {
                    return 0.32 + 0.46 * (0.5 + 0.5 * Math.Sin(2.0 * Math.PI * time / 1.17));
                }
                var dir = (ringIndex & 1) == 0 ? 1.0 : -1.0;
                var period = Math.Max(0.85, 1.85 - ringIndex * 0.34);
                var phaseOffset = ringIndex * 0.31;
                var head = Wrap(dir * (time / period + phaseOffset) * ringLen, ringLen);
                var behind = dir > 0 ? Wrap(head - ringPos, ringLen) : Wrap(ringPos - head, ringLen);
                var bodyLen = Math.Max(2.5, ringLen * 0.44);
                var body = behind < bodyLen ? Math.Pow(1.0 - behind / bodyLen, 1.3) : 0.0;
                var ahead = ringLen - behind;
                var leadIn = ahead < 0.7 ? (1.0 - ahead / 0.7) * 0.75 : 0.0;
                return Math.Clamp(Math.Max(body, leadIn), 0, 1);
            }
            case DotMatrixLoaderVariant.Scan:
            default:
            {
                const double period = 1.6;
                var phase = Wrap(time / period, 1.0);
                double yScan;
                double dir;
                if (phase < 0.5)
                {
                    var u = phase * 2.0;
                    var eased = 0.5 - 0.5 * Math.Cos(Math.PI * u);
                    yScan = eased * (gridSize - 1);
                    dir = 1.0;
                }
                else
                {
                    var u = (phase - 0.5) * 2.0;
                    var eased = 0.5 - 0.5 * Math.Cos(Math.PI * u);
                    yScan = (1.0 - eased) * (gridSize - 1);
                    dir = -1.0;
                }
                var dy = row - yScan;
                var beam = Math.Exp(-(dy * dy) / 0.42);
                var behind = (yScan - row) * dir;
                var decayLen = Math.Max(1.6, gridSize * 0.34);
                var afterglow = behind > 0 ? 0.72 * Math.Exp(-behind / decayLen) : 0.0;
                var uCol = gridSize > 1 ? col / (double)(gridSize - 1) : 0.5;
                var vignette = 0.88 + 0.12 * Math.Cos((uCol - 0.5) * Math.PI);
                return Math.Clamp(Math.Max(beam, afterglow) * vignette, 0, 1);
            }
        }
    }

    /// <summary>
    /// Horizontal damped shake offset in 70-unit viewBox coordinates at <paramref name="elapsed"/> seconds after
    /// entering <see cref="DotMatrixLoaderStatus.Error"/>.
    /// </summary>
    public static double ShakeAt(double elapsed)
    {
        if (double.IsNaN(elapsed) || elapsed <= ShakeDelay)
        {
            return 0;
        }
        var u = elapsed - ShakeDelay;
        if (u >= ShakeDuration)
        {
            return 0;
        }
        return ShakeAmplitude * Math.Exp(-7.5 * u) * Math.Sin(2.0 * Math.PI * 5.5 * u);
    }

    internal static double RainSpeedAt(int col) => s_rainSpeeds[col];
    internal static double RainPhaseAt(int col) => s_rainPhases[col];
    internal static double EvalRainDropFast(int row, double head, double trailLen) => EvalRainDrop(row, head, trailLen);

    private static double EvalRainDrop(int row, double head, double trailLen)
    {
        var behind = head - row;
        if (behind < -0.55)
        {
            return 0;
        }
        if (behind < 0)
        {
            var u = (behind + 0.55) / 0.55;
            return u * u * (3.0 - 2.0 * u) * 0.72;
        }
        if (behind > trailLen * 1.65)
        {
            return 0;
        }
        return Math.Exp(-behind / (trailLen * 0.48));
    }
}

/// <summary>
/// Frame-by-frame motion engine of <see cref="DotMatrixLoader"/>: owns the pattern clock, the critically damped
/// pattern-to-progress and displayed-progress springs, variant cross-blend, per-dot resolution presence and glyph
/// springs (with stroke stagger and landing overshoot), and the error horizontal shake. Allocates zero objects per frame.
/// </summary>
internal sealed class DotMatrixLoaderEngine
{
    /// <summary>Critically damped spring blending indeterminate pattern and determinate progress fill.</summary>
    public static readonly SpringSpec ProgressMixSpring = SpringSpec.FromVisual(0.36, 0);

    /// <summary>Critically damped spring sweeping displayed progress smoothly through the fill order.</summary>
    public static readonly SpringSpec ProgressSpring = SpringSpec.FromVisual(0.45, 0);

    /// <summary>Critically damped spring blending from the previous variant's dots into a newly selected variant.</summary>
    public static readonly SpringSpec VariantSpring = SpringSpec.FromVisual(0.28, 0);

    /// <summary>Critically damped spring blending between Idle and active Loading.</summary>
    public static readonly SpringSpec ActiveWeightSpring = SpringSpec.FromVisual(0.30, 0);

    /// <summary>Critically damped spring fading non-glyph dots out from the center on resolution.</summary>
    public static readonly SpringSpec FadeOutSpring = SpringSpec.FromVisual(0.28, 0);

    /// <summary>Critically damped spring releasing a resolved glyph back into the live pattern.</summary>
    public static readonly SpringSpec ReleaseSpring = SpringSpec.FromVisual(0.34, 0);

    /// <summary>Lightly bouncy spring so check and cross glyph dots overshoot subtly (~8%) as they land.</summary>
    public static readonly SpringSpec GlyphLandSpring = SpringSpec.FromVisual(0.30, 0.38);

    /// <summary>Critically damped spring clearing old glyph dots when switching directly between Success and Error.</summary>
    public static readonly SpringSpec GlyphClearSpring = SpringSpec.FromVisual(0.24, 0);

    private const double RestDelta = 1e-3;
    private const double RestSpeed = 1e-2;

    private int _gridSize;
    private int _dotCount;
    private double _cellStep;
    private double _minRadiusRatio = 0.15;
    private double _maxRadiusRatio = 0.34;
    private double _glyphRadiusRatio = 0.36;
    private double _trackOpacity = 0.13;

    // Precomputed grid tables (reallocated only when GridSize changes).
    private int[] _fillOrder = [];
    private double[] _distNorm = [];
    private double[] _dist = [];
    private double[] _theta = [];
    private double[] _wavePhaseOffset = [];
    private double[] _colRainSpeed = [];
    private double[] _colRainPhase = [];
    private double[] _colScanVignette = [];
    private int[] _ringIndex = [];
    private int[] _ringPos = [];
    private int[] _ringLen = [];
    private int[] _checkStroke = [];
    private int[] _crossStroke = [];
    private bool _hasAnyResultMix;

    // Per-dot spring states (zero allocation per frame).
    private double[] _resultMix = [];
    private double[] _resultMixV = [];
    private double[] _resultMixTarget = [];
    private double[] _resultMixDelay = [];
    private bool[] _resultMixMoving = [];

    private double[] _glyphWeight = [];
    private double[] _glyphWeightV = [];
    private double[] _glyphWeightTarget = [];
    private double[] _glyphWeightDelay = [];
    private bool[] _glyphWeightMoving = [];
    private bool[] _glyphUseBounce = [];

    // Variant transition snapshot.
    private double[] _prevLoadingSnapshot = [];
    private double[] _lastLoadingIntensity = [];

    // Per-dot composed output read directly by Render.
    private double[] _radii = [];
    private double[] _opacities = [];
    private double[] _glows = [];
    private double[] _intensities = [];

    // Scalar springs & clocks.
    private double _loopTime;
    private double _progressMix;
    private double _progressMixV;
    private double _progressMixTarget;
    private bool _progressMixMoving;

    private double _displayedProgress;
    private double _displayedProgressV;
    private double _displayedProgressTarget;
    private bool _displayedProgressMoving;

    private double _variantBlend = 1.0;
    private double _variantBlendV;
    private bool _variantBlendMoving;

    private double _activeWeight = 1.0;
    private double _activeWeightV;
    private double _activeWeightTarget = 1.0;
    private bool _activeWeightMoving;

    private double _shakeTime = double.NaN;
    private double _statusAge = double.PositiveInfinity;
    private bool _animated;

    public DotMatrixLoaderEngine(int gridSize = DotMatrixPatterns.DefaultGridSize)
    {
        AllocateGrid(Math.Clamp(gridSize, DotMatrixPatterns.MinGridSize, DotMatrixPatterns.MaxGridSize));
        Jump(DotMatrixLoaderVariant.Wave, DotMatrixLoaderStatus.Loading, null, true);
    }

    public int GridSize => _gridSize;
    public int DotCount => _dotCount;
    public double CellStep => _cellStep;
    public DotMatrixLoaderVariant Variant { get; private set; }
    public DotMatrixLoaderStatus Status { get; private set; }
    public double? Progress { get; private set; }
    public double DisplayedProgress => _displayedProgress;
    public double ProgressMix => _progressMix;
    public double LoopTime => _loopTime;
    public double StatusAge => _statusAge;
    public double ShakeOffset => _animated ? DotMatrixPatterns.ShakeAt(_shakeTime) : 0.0;

    public ReadOnlySpan<double> Radii => _radii;
    public ReadOnlySpan<double> Opacities => _opacities;
    public ReadOnlySpan<double> Glows => _glows;
    public ReadOnlySpan<double> Intensities => _intensities;
    public ReadOnlySpan<double> ResultMix => _resultMix;
    public bool HasAnyResultMix => _hasAnyResultMix;
    public ReadOnlySpan<int> FillOrder => _fillOrder;
    public ReadOnlySpan<int> CheckStroke => _checkStroke;
    public ReadOnlySpan<int> CrossStroke => _crossStroke;

    /// <summary>True while any spring, stagger delay, error shake or tone crossfade is still in flight.</summary>
    public bool IsSettling
    {
        get
        {
            if (_progressMixMoving || _displayedProgressMoving || _variantBlendMoving || _activeWeightMoving)
            {
                return true;
            }
            if (!double.IsNaN(_shakeTime) || _statusAge < DotMatrixPatterns.ToneDuration)
            {
                return true;
            }
            for (var i = 0; i < _dotCount; i++)
            {
                if (_resultMixMoving[i] || _glyphWeightMoving[i] ||
                    !double.IsNaN(_resultMixDelay[i]) || !double.IsNaN(_glyphWeightDelay[i]))
                {
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>True while the engine needs frames: continuously while loading (under full motion), or while settling.</summary>
    public bool NeedsFrames => _animated && (Status == DotMatrixLoaderStatus.Loading || IsSettling);

    /// <summary>Updates grid dimension and token radius/opacity ratios, recomposing immediately.</summary>
    public void SetGeometry(int gridSize, double minRadiusRatio, double maxRadiusRatio, double glyphRadiusRatio, double trackOpacity)
    {
        var clampedGrid = Math.Clamp(gridSize, DotMatrixPatterns.MinGridSize, DotMatrixPatterns.MaxGridSize);
        _minRadiusRatio = Math.Clamp(minRadiusRatio, 0.02, 0.45);
        _maxRadiusRatio = Math.Clamp(maxRadiusRatio, _minRadiusRatio, 0.48);
        _glyphRadiusRatio = Math.Clamp(glyphRadiusRatio, _minRadiusRatio, 0.48);
        _trackOpacity = Math.Clamp(trackOpacity, 0, 1);

        if (clampedGrid != _gridSize)
        {
            AllocateGrid(clampedGrid);
            Jump(Variant, Status, Progress, _animated);
            return;
        }
        Compose();
    }

    /// <summary>
    /// Places the loader at rest in <paramref name="variant"/>, <paramref name="status"/> and <paramref name="progress"/>
    /// with no transition, stagger, overshoot or shake. With <paramref name="animated"/> false (reduced motion or motion
    /// off) the pattern freezes at its representative pose.
    /// </summary>
    public void Jump(DotMatrixLoaderVariant variant, DotMatrixLoaderStatus status, double? progress, bool animated)
    {
        var variantChanged = variant != Variant;
        Variant = variant;
        Status = status;
        Progress = NormalizeProgress(progress);
        _animated = animated;

        if (variantChanged || _fillOrder.Length != _dotCount)
        {
            DotMatrixPatterns.BuildFillOrder(variant, _gridSize, _fillOrder);
        }

        if (!animated)
        {
            _loopTime = DotMatrixPatterns.RepresentativeTime(variant);
        }

        var hasProgress = Progress.HasValue;
        _progressMix = _progressMixTarget = hasProgress ? 1.0 : 0.0;
        _progressMixV = 0;
        _progressMixMoving = false;

        _displayedProgress = _displayedProgressTarget = Progress ?? 0.0;
        _displayedProgressV = 0;
        _displayedProgressMoving = false;

        _variantBlend = 1.0;
        _variantBlendV = 0;
        _variantBlendMoving = false;

        _activeWeight = _activeWeightTarget = status == DotMatrixLoaderStatus.Idle ? 0.0 : 1.0;
        _activeWeightV = 0;
        _activeWeightMoving = false;

        var isResult = status is DotMatrixLoaderStatus.Success or DotMatrixLoaderStatus.Error;
        var glyphMap = status == DotMatrixLoaderStatus.Success ? _checkStroke : _crossStroke;
        for (var i = 0; i < _dotCount; i++)
        {
            _resultMix[i] = _resultMixTarget[i] = isResult ? 1.0 : 0.0;
            _resultMixV[i] = 0;
            _resultMixDelay[i] = double.NaN;
            _resultMixMoving[i] = false;

            var inGlyph = isResult && glyphMap[i] >= 0;
            _glyphWeight[i] = _glyphWeightTarget[i] = inGlyph ? 1.0 : 0.0;
            _glyphWeightV[i] = 0;
            _glyphWeightDelay[i] = double.NaN;
            _glyphWeightMoving[i] = false;
            _glyphUseBounce[i] = false;
        }

        _shakeTime = double.NaN;
        _statusAge = double.PositiveInfinity;
        Compose();
    }

    /// <summary>
    /// Smoothly transitions toward <paramref name="variant"/>, <paramref name="status"/> and <paramref name="progress"/>
    /// from wherever every dot currently is, preserving velocity across mid-transition interruptions.
    /// </summary>
    public void TransitionTo(DotMatrixLoaderVariant variant, DotMatrixLoaderStatus status, double? progress)
    {
        var normalizedProgress = NormalizeProgress(progress);
        if (!_animated)
        {
            Jump(variant, status, normalizedProgress, false);
            return;
        }

        var previousVariant = Variant;
        var previousStatus = Status;
        var previousProgress = Progress;

        if (variant == previousVariant && status == previousStatus && normalizedProgress == previousProgress)
        {
            return;
        }

        var isAlreadyResolved = previousStatus == status &&
                                status is DotMatrixLoaderStatus.Success or DotMatrixLoaderStatus.Error;

        if (variant != previousVariant)
        {
            Variant = variant;
            DotMatrixPatterns.BuildFillOrder(variant, _gridSize, _fillOrder);
            if (!isAlreadyResolved)
            {
                Array.Copy(_lastLoadingIntensity, _prevLoadingSnapshot, _dotCount);
                _variantBlend = 0.0;
                _variantBlendV = 0.0;
                _variantBlendMoving = true;
            }
        }

        if (normalizedProgress != previousProgress)
        {
            Progress = normalizedProgress;
            if (isAlreadyResolved)
            {
                _progressMix = _progressMixTarget = normalizedProgress.HasValue ? 1.0 : 0.0;
                _progressMixV = 0;
                _progressMixMoving = false;
                _displayedProgress = _displayedProgressTarget = normalizedProgress ?? 0.0;
                _displayedProgressV = 0;
                _displayedProgressMoving = false;
            }
            else if (normalizedProgress.HasValue)
            {
                if (_progressMix < 0.01 && !previousProgress.HasValue)
                {
                    _displayedProgress = 0.0;
                    _displayedProgressV = 0.0;
                }
                _progressMixTarget = 1.0;
                _progressMixMoving = Math.Abs(_progressMix - 1.0) > RestDelta || Math.Abs(_progressMixV) > RestSpeed;
                _displayedProgressTarget = normalizedProgress.Value;
                _displayedProgressMoving = Math.Abs(_displayedProgress - _displayedProgressTarget) > RestDelta ||
                                           Math.Abs(_displayedProgressV) > RestSpeed;
            }
            else
            {
                _progressMixTarget = 0.0;
                _progressMixMoving = Math.Abs(_progressMix) > RestDelta || Math.Abs(_progressMixV) > RestSpeed;
            }
        }

        if (status != previousStatus)
        {
            Status = status;
            _statusAge = 0.0;

            if (status == DotMatrixLoaderStatus.Success || status == DotMatrixLoaderStatus.Error)
            {
                var isSuccess = status == DotMatrixLoaderStatus.Success;
                var glyphMap = isSuccess ? _checkStroke : _crossStroke;
                var stagger = isSuccess ? DotMatrixPatterns.CheckStagger : DotMatrixPatterns.CrossStagger;
                _shakeTime = isSuccess ? double.NaN : 0.0;
                _activeWeightTarget = 1.0;
                _activeWeightMoving = Math.Abs(_activeWeight - 1.0) > RestDelta || Math.Abs(_activeWeightV) > RestSpeed;

                for (var i = 0; i < _dotCount; i++)
                {
                    var strokeStep = glyphMap[i];
                    var inGlyph = strokeStep >= 0;

                    // Non-glyph dots fade out from the center outward; already-moving dots continue smoothly.
                    _resultMixTarget[i] = 1.0;
                    var alreadyFading = _resultMix[i] > 0.01 || Math.Abs(_resultMixV[i]) > RestSpeed;
                    var fadeDelay = inGlyph || alreadyFading
                        ? 0.0
                        : _distNorm[i] * DotMatrixPatterns.CenterFadeSpread;
                    if (fadeDelay > 0)
                    {
                        _resultMixDelay[i] = fadeDelay;
                        _resultMixMoving[i] = false;
                    }
                    else
                    {
                        _resultMixDelay[i] = double.NaN;
                        _resultMixMoving[i] = Math.Abs(_resultMix[i] - 1.0) > RestDelta || Math.Abs(_resultMixV[i]) > RestSpeed;
                    }

                    if (inGlyph)
                    {
                        _glyphWeightTarget[i] = 1.0;
                        _glyphUseBounce[i] = true;
                        var alreadyLit = _glyphWeight[i] > 0.05 || Math.Abs(_glyphWeightV[i]) > RestSpeed;
                        var glyphDelay = alreadyLit ? 0.0 : strokeStep * stagger;
                        if (glyphDelay > 0)
                        {
                            _glyphWeightDelay[i] = glyphDelay;
                            _glyphWeightMoving[i] = false;
                        }
                        else
                        {
                            _glyphWeightDelay[i] = double.NaN;
                            _glyphWeightMoving[i] = Math.Abs(_glyphWeight[i] - 1.0) > RestDelta || Math.Abs(_glyphWeightV[i]) > RestSpeed;
                        }
                    }
                    else
                    {
                        _glyphWeightTarget[i] = 0.0;
                        _glyphWeightDelay[i] = double.NaN;
                        _glyphUseBounce[i] = false;
                        _glyphWeightMoving[i] = Math.Abs(_glyphWeight[i]) > RestDelta || Math.Abs(_glyphWeightV[i]) > RestSpeed;
                    }
                }
            }
            else
            {
                // Returning to Loading or Idle: release glyph dots smoothly back into the grid.
                _shakeTime = double.NaN;
                _activeWeightTarget = status == DotMatrixLoaderStatus.Idle ? 0.0 : 1.0;
                _activeWeightMoving = Math.Abs(_activeWeight - _activeWeightTarget) > RestDelta || Math.Abs(_activeWeightV) > RestSpeed;

                for (var i = 0; i < _dotCount; i++)
                {
                    _resultMixTarget[i] = 0.0;
                    _resultMixDelay[i] = double.NaN;
                    _resultMixMoving[i] = Math.Abs(_resultMix[i]) > RestDelta || Math.Abs(_resultMixV[i]) > RestSpeed;

                    _glyphWeightTarget[i] = 0.0;
                    _glyphWeightDelay[i] = double.NaN;
                    _glyphUseBounce[i] = false;
                    _glyphWeightMoving[i] = Math.Abs(_glyphWeight[i]) > RestDelta || Math.Abs(_glyphWeightV[i]) > RestSpeed;
                }
            }
        }

        Compose();
    }

    /// <summary>Advances all springs, clocks and shake by <paramref name="seconds"/>. Returns <see cref="NeedsFrames"/>.</summary>
    public bool Step(double seconds)
    {
        var dt = Math.Clamp(seconds, 0, DotMatrixPatterns.MaxStep);
        if (!_animated || dt <= 0)
        {
            return NeedsFrames;
        }

        if (Status == DotMatrixLoaderStatus.Loading || _activeWeight > RestDelta)
        {
            _loopTime += dt;
            if (_loopTime >= 36000.0)
            {
                _loopTime -= 36000.0;
            }
        }

        StepScalarSpring(ProgressMixSpring, ref _progressMix, ref _progressMixV, _progressMixTarget, ref _progressMixMoving, dt);
        StepScalarSpring(ProgressSpring, ref _displayedProgress, ref _displayedProgressV, _displayedProgressTarget, ref _displayedProgressMoving, dt);
        StepScalarSpring(VariantSpring, ref _variantBlend, ref _variantBlendV, 1.0, ref _variantBlendMoving, dt);
        StepScalarSpring(ActiveWeightSpring, ref _activeWeight, ref _activeWeightV, _activeWeightTarget, ref _activeWeightMoving, dt);

        var isResult = Status is DotMatrixLoaderStatus.Success or DotMatrixLoaderStatus.Error;
        var resultSpec = isResult ? FadeOutSpring : ReleaseSpring;

        for (var i = 0; i < _dotCount; i++)
        {
            if (!double.IsNaN(_resultMixDelay[i]))
            {
                _resultMixDelay[i] -= dt;
                if (_resultMixDelay[i] <= 1e-9)
                {
                    _resultMixDelay[i] = double.NaN;
                    _resultMixMoving[i] = true;
                }
            }
            if (_resultMixMoving[i])
            {
                var (d, v) = SpringSolver.Evaluate(resultSpec, _resultMix[i] - _resultMixTarget[i], _resultMixV[i], dt);
                _resultMix[i] = _resultMixTarget[i] + d;
                _resultMixV[i] = v;
                if (Math.Abs(d) <= RestDelta && Math.Abs(v) <= RestSpeed)
                {
                    _resultMix[i] = _resultMixTarget[i];
                    _resultMixV[i] = 0;
                    _resultMixMoving[i] = false;
                }
            }

            if (!double.IsNaN(_glyphWeightDelay[i]))
            {
                _glyphWeightDelay[i] -= dt;
                if (_glyphWeightDelay[i] <= 1e-9)
                {
                    _glyphWeightDelay[i] = double.NaN;
                    _glyphWeightMoving[i] = true;
                }
            }
            if (_glyphWeightMoving[i])
            {
                var spec = _glyphUseBounce[i] ? GlyphLandSpring : GlyphClearSpring;
                var (d, v) = SpringSolver.Evaluate(spec, _glyphWeight[i] - _glyphWeightTarget[i], _glyphWeightV[i], dt);
                _glyphWeight[i] = _glyphWeightTarget[i] + d;
                _glyphWeightV[i] = v;
                if (Math.Abs(d) <= RestDelta && Math.Abs(v) <= RestSpeed)
                {
                    _glyphWeight[i] = _glyphWeightTarget[i];
                    _glyphWeightV[i] = 0;
                    _glyphWeightMoving[i] = false;
                }
            }
        }

        if (!double.IsNaN(_shakeTime))
        {
            _shakeTime += dt;
            if (_shakeTime >= DotMatrixPatterns.ShakeDelay + DotMatrixPatterns.ShakeDuration)
            {
                _shakeTime = double.NaN;
            }
        }

        if (!double.IsPositiveInfinity(_statusAge))
        {
            _statusAge += dt;
            if (_statusAge >= DotMatrixPatterns.ToneDuration)
            {
                _statusAge = double.PositiveInfinity;
            }
        }

        Compose();
        return NeedsFrames;
    }

    private void AllocateGrid(int gridSize)
    {
        _gridSize = gridSize;
        _dotCount = gridSize * gridSize;
        _cellStep = DotMatrixPatterns.ViewBox / gridSize;

        _fillOrder = new int[_dotCount];
        _distNorm = new double[_dotCount];
        _dist = new double[_dotCount];
        _theta = new double[_dotCount];
        _wavePhaseOffset = new double[_dotCount];
        _colRainSpeed = new double[gridSize];
        _colRainPhase = new double[gridSize];
        _colScanVignette = new double[gridSize];
        _ringIndex = new int[_dotCount];
        _ringPos = new int[_dotCount];
        _ringLen = new int[_dotCount];
        _checkStroke = new int[_dotCount];
        _crossStroke = new int[_dotCount];

        _resultMix = new double[_dotCount];
        _resultMixV = new double[_dotCount];
        _resultMixTarget = new double[_dotCount];
        _resultMixDelay = new double[_dotCount];
        _resultMixMoving = new bool[_dotCount];

        _glyphWeight = new double[_dotCount];
        _glyphWeightV = new double[_dotCount];
        _glyphWeightTarget = new double[_dotCount];
        _glyphWeightDelay = new double[_dotCount];
        _glyphWeightMoving = new bool[_dotCount];
        _glyphUseBounce = new bool[_dotCount];

        _prevLoadingSnapshot = new double[_dotCount];
        _lastLoadingIntensity = new double[_dotCount];

        _radii = new double[_dotCount];
        _opacities = new double[_dotCount];
        _glows = new double[_dotCount];
        _intensities = new double[_dotCount];

        var center = (gridSize - 1) / 2.0;
        var maxDist = Math.Max(1e-6, Math.Sqrt(2.0) * center);
        var waveDenom = Math.Max(1, 2 * (gridSize - 1));
        for (var c = 0; c < gridSize; c++)
        {
            _colRainSpeed[c] = c < 7
                ? DotMatrixPatterns.RainSpeedAt(c)
                : 0.64 + 0.44 * DotMatrixPatterns.Wrap(c * 0.61803398875 + 0.17, 1.0);
            _colRainPhase[c] = c < 7
                ? DotMatrixPatterns.RainPhaseAt(c)
                : DotMatrixPatterns.Wrap(c * 0.38196601125 + 0.11, 1.0);
            var uCol = gridSize > 1 ? c / (double)(gridSize - 1) : 0.5;
            _colScanVignette[c] = 0.88 + 0.12 * Math.Cos((uCol - 0.5) * Math.PI);
        }
        for (var r = 0; r < gridSize; r++)
        {
            for (var c = 0; c < gridSize; c++)
            {
                var idx = r * gridSize + c;
                var dx = c - center;
                var dy = r - center;
                var dist = Math.Sqrt(dx * dx + dy * dy);
                _dist[idx] = dist;
                _distNorm[idx] = dist / maxDist;
                _theta[idx] = dist < 1e-6 ? 0.0 : DotMatrixPatterns.ClockAngle(dx, dy);
                var diag = (r + c) / (double)waveDenom;
                var cross = (c - r) / (double)waveDenom;
                _wavePhaseOffset[idx] = -2.0 * Math.PI * diag * 1.15 + cross * 0.45;
            }
        }

        DotMatrixPatterns.ComputeRingTable(gridSize, _ringIndex, _ringPos, _ringLen);
        DotMatrixPatterns.BuildCheckGlyph(gridSize, _checkStroke);
        DotMatrixPatterns.BuildCrossGlyph(gridSize, _crossStroke);
        DotMatrixPatterns.BuildFillOrder(Variant, gridSize, _fillOrder);
    }

    private void Compose()
    {
        var n = _gridSize;
        var count = _dotCount;
        var minR = _cellStep * _minRadiusRatio;
        var maxR = _cellStep * _maxRadiusRatio;
        var glyphR = _cellStep * _glyphRadiusRatio;
        var maxAllowedR = _cellStep * 0.46;
        var trackOpacity = _trackOpacity;

        var progressMix = Math.Clamp(_progressMix, 0, 1);
        var displayed = Math.Clamp(_displayedProgress, 0, 1);
        var fillCursor = displayed * count;
        var hasLeadingFrontier = fillCursor > 0.01 && fillCursor < count - 0.01;
        var variantBlend = Math.Clamp(_variantBlend, 0, 1);
        var activeWeight = Math.Clamp(_activeWeight, 0, 1);
        var variant = Variant;
        var time = _loopTime;
        var anyResultMix = false;

        // Hoist variant-level constants outside the N*N loop.
        var waveBasePhase = 2.0 * Math.PI * (time / 1.45);
        var spiralTimePhase = 2.0 * Math.PI * (time / 1.35);
        var spiralTwistScale = 0.72 * 7.0 / n;
        var spiralCenterVal = 0.58 + 0.30 * (0.5 + 0.5 * Math.Sin(spiralTimePhase));
        var rippleInvWavelength = 1.0 / Math.Max(2.2, n * 0.52);
        var rainTravelSpan = n + 3.5;
        var rainTrailLen = Math.Max(2.2, n * 0.48);
        var scanY = 0.0;
        var scanDir = 1.0;
        var scanDecayLen = Math.Max(1.6, n * 0.34);
        if (variant == DotMatrixLoaderVariant.Scan)
        {
            var scanPhase = DotMatrixPatterns.Wrap(time / 1.6, 1.0);
            if (scanPhase < 0.5)
            {
                var eased = 0.5 - 0.5 * Math.Cos(Math.PI * (scanPhase * 2.0));
                scanY = eased * (n - 1);
                scanDir = 1.0;
            }
            else
            {
                var eased = 0.5 - 0.5 * Math.Cos(Math.PI * ((scanPhase - 0.5) * 2.0));
                scanY = (1.0 - eased) * (n - 1);
                scanDir = -1.0;
            }
        }

        for (var r = 0; r < n; r++)
        {
            var rowOffset = r * n;
            var scanRowSignal = 0.0;
            if (variant == DotMatrixLoaderVariant.Scan)
            {
                var dy = r - scanY;
                var beam = Math.Exp(-(dy * dy) / 0.42);
                var behind = (scanY - r) * scanDir;
                var afterglow = behind > 0 ? 0.72 * Math.Exp(-behind / scanDecayLen) : 0.0;
                scanRowSignal = Math.Max(beam, afterglow);
            }

            for (var c = 0; c < n; c++)
            {
                var i = rowOffset + c;
                double pattern;
                switch (variant)
                {
                    case DotMatrixLoaderVariant.Wave:
                    {
                        var swell = 0.5 + 0.5 * Math.Sin(waveBasePhase + _wavePhaseOffset[i]);
                        pattern = Math.Pow(swell, 1.65);
                        break;
                    }
                    case DotMatrixLoaderVariant.Spiral:
                    {
                        var dist = _dist[i];
                        if (dist < 1e-6)
                        {
                            pattern = spiralCenterVal;
                        }
                        else
                        {
                            var armPhase = 2.0 * _theta[i] - dist * spiralTwistScale - spiralTimePhase;
                            var arm = 0.5 + 0.5 * Math.Cos(armPhase);
                            pattern = Math.Pow(arm, 2.2);
                        }
                        break;
                    }
                    case DotMatrixLoaderVariant.Rain:
                    {
                        var head = DotMatrixPatterns.Wrap(time * _colRainSpeed[c] + _colRainPhase[c], 1.0) * rainTravelSpan - 1.0;
                        var dropA = DotMatrixPatterns.EvalRainDropFast(r, head, rainTrailLen);
                        var dropB = DotMatrixPatterns.EvalRainDropFast(r, head + rainTravelSpan, rainTrailLen);
                        pattern = Math.Clamp(Math.Max(dropA, dropB), 0, 1);
                        break;
                    }
                    case DotMatrixLoaderVariant.Ripple:
                    {
                        var dist = _dist[i];
                        var phase = spiralTimePhase - 2.0 * Math.PI * (dist * rippleInvWavelength);
                        var ringWave = 0.5 + 0.5 * Math.Sin(phase);
                        var attenuation = 1.0 - 0.16 * _distNorm[i];
                        pattern = Math.Clamp(ringWave * ringWave * attenuation, 0, 1);
                        break;
                    }
                    case DotMatrixLoaderVariant.Snake:
                    {
                        pattern = DotMatrixPatterns.PatternAt(variant, r, c, n, time, _ringIndex[i], _ringPos[i], _ringLen[i]);
                        break;
                    }
                    default:
                    {
                        pattern = Math.Clamp(scanRowSignal * _colScanVignette[c], 0, 1);
                        break;
                    }
                }

                double rawLoading;
                double leadBoost = 0.0;
                if (progressMix > 1e-4)
                {
                    var rank = _fillOrder[i];
                    var dotFill = Math.Clamp(fillCursor - rank, 0, 1);
                    // Filled dots rest a step below full; unfilled dots retain a faint trace of the live pattern.
                    var filledLevel = displayed >= 0.999 ? 0.88 : 0.72;
                    var unfilledTrace = 0.24 * pattern;
                    var det = LerpDouble(unfilledTrace, filledLevel, dotFill);
                    if (hasLeadingFrontier)
                    {
                        var distFromFront = rank - (fillCursor - 0.5);
                        if (Math.Abs(distFromFront) < 3.5)
                        {
                            var approach = Math.Clamp(fillCursor - rank + 0.85, 0, 1);
                            var lead = Math.Exp(-(distFromFront * distFromFront) / 1.45) * approach;
                            if (lead > 0.01)
                            {
                                det = Math.Max(det, lead);
                                leadBoost = lead * progressMix;
                            }
                        }
                    }
                    rawLoading = LerpDouble(pattern, det, progressMix);
                }
                else
                {
                    rawLoading = pattern;
                }

                var blendedLoading = variantBlend < 0.999
                    ? LerpDouble(_prevLoadingSnapshot[i], rawLoading, variantBlend)
                    : rawLoading;
                blendedLoading *= activeWeight;
                _lastLoadingIntensity[i] = blendedLoading;

                var loadingRadius = LerpDouble(minR, maxR, blendedLoading) * (1.0 + 0.08 * leadBoost);
                var loadingOpacity = LerpDouble(trackOpacity, 1.0, blendedLoading);
                var loadingGlow = Math.Clamp((blendedLoading - 0.55) / 0.45, 0, 1) * 0.65 + leadBoost * 0.35;

                var res = Math.Clamp(_resultMix[i], 0, 1);
                if (res > 0.001)
                {
                    anyResultMix = true;
                }
                var gw = Math.Max(0.0, _glyphWeight[i]);
                var glyphRadius = Math.Min(glyphR * gw, maxAllowedR);
                var glyphOpacity = Math.Clamp(gw, 0, 1);
                var glyphGlow = Math.Clamp(gw, 0, 1) * 0.85;

                _radii[i] = Math.Clamp(LerpDouble(loadingRadius, glyphRadius, res), 0, maxAllowedR);
                _opacities[i] = Math.Clamp(LerpDouble(loadingOpacity, glyphOpacity, res), 0, 1);
                _glows[i] = Math.Clamp(LerpDouble(loadingGlow, glyphGlow, res), 0, 1);
                _intensities[i] = Math.Clamp(LerpDouble(blendedLoading, Math.Min(gw, 1.0), res), 0, 1);
            }
        }
        _hasAnyResultMix = anyResultMix;
    }

    private static void StepScalarSpring(in SpringSpec spec, ref double value, ref double velocity, double target,
        ref bool moving, double dt)
    {
        if (!moving)
        {
            return;
        }
        var (d, v) = SpringSolver.Evaluate(spec, value - target, velocity, dt);
        value = target + d;
        velocity = v;
        if (Math.Abs(d) <= RestDelta && Math.Abs(v) <= RestSpeed)
        {
            value = target;
            velocity = 0;
            moving = false;
        }
    }

    private static double? NormalizeProgress(double? progress) =>
        progress is double d && double.IsFinite(d) ? Math.Clamp(d, 0, 1) : null;

    private static double LerpDouble(double a, double b, double t) => a + (b - a) * t;
}
