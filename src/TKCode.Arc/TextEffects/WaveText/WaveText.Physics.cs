using TKCode.Arc.Motion;

namespace TKCode.Arc;

public partial class WaveText
{
    /// <summary>Per-letter spring/gravity body state, expressed in em (X, Y), degrees (Rotation), and scalar squash.</summary>
    internal struct LetterBody
    {
        public double X;
        public double Vx;
        public double Y;
        public double Vy;
        public double Rotation;
        public double VRotation;
        public double Squash;
        public double VSquash;
        public bool Active;
    }

    private readonly record struct ScheduledKick(double At, int Index, double Strength, int Direction);

    private const double WaveStiffness = 230.0;
    private const double WaveDamping = 13.0;
    private const double ScatterStiffness = 150.0;
    private const double ScatterDamping = 10.5;
    private const double BounceGravity = 70.0;
    private const double BounceRestitution = 0.34;
    private const double BounceMinImpact = 1.4;
    private const double BounceSquashStiffness = 640.0;
    private const double BounceSquashDamping = 20.0;
    private const double MaxFrameDt = 0.05;
    private const double MaxSubStep = 0.011;

    private LetterBody[] _bodies = Array.Empty<LetterBody>();
    private readonly List<ScheduledKick> _queue = new();
    private double _time;
    private int _kicks;

    /// <summary>Deterministic per-letter pseudo-random hash in [0, 1) matching Arc WaveText's scatter impulse.</summary>
    internal static double Hash(double n)
    {
        var x = Math.Sin(n * 127.1 + 311.7) * 43758.5453;
        return x - Math.Floor(x);
    }

    /// <summary>OKLab color-lift factor in [0, 1] based on displacement from home (in em).</summary>
    internal static double ComputeLift(double xEm, double yEm, double amplitude)
    {
        var distance = Math.Sqrt(xEm * xEm + yEm * yEm);
        var lift = Math.Min(1.0, distance / Math.Max(0.05, amplitude * 0.7));
        return lift < 0.01 ? 0.0 : lift;
    }

    /// <summary>Flight stretch and landing squash scale for <see cref="WaveTextVariant.Bounce"/>.</summary>
    internal static (double ScaleX, double ScaleY) ComputeBounceScale(double vy, double squash)
    {
        var stretch = Math.Min(0.18, Math.Abs(vy) * 0.012);
        var sx = Math.Max(0.2, 1.0 + squash * 0.55 - stretch * 0.5);
        var sy = Math.Max(0.2, 1.0 - squash + stretch);
        return (sx, sy);
    }

    private void Ripple(int from, int reach, double falloff, double initialDelaySeconds)
    {
        if (_bodies.Length == 0 || !ArcMotion.IsFull(this))
        {
            return;
        }
        var staggerSeconds = Stagger > TimeSpan.Zero ? Stagger.TotalSeconds : 0.0;
        var baseTime = _time + Math.Max(0.0, initialDelaySeconds);
        for (var i = 0; i < _bodies.Length; i++)
        {
            var distance = Math.Abs(i - from);
            if (distance > reach)
            {
                continue;
            }
            var strength = Math.Max(0.25, 1.0 - distance * falloff);
            var direction = i == from ? 0 : Math.Sign(i - from);
            _queue.Add(new ScheduledKick(baseTime + distance * staggerSeconds, i, strength, direction));
        }
        if (_queue.Count > 0)
        {
            _loop.Start();
        }
    }

    private bool Step(double dt)
    {
        if (dt <= 0.0 || !double.IsFinite(dt))
        {
            dt = 1.0 / 60.0;
        }
        else if (dt > MaxFrameDt)
        {
            dt = MaxFrameDt;
        }

        _time += dt;

        var variant = Variant;
        var amplitude = Amplitude > 0.0 && double.IsFinite(Amplitude) ? Amplitude : 0.0;

        // Deliver due kicks in-place without allocating temporary arrays.
        if (_queue.Count > 0)
        {
            var write = 0;
            for (var q = 0; q < _queue.Count; q++)
            {
                var kick = _queue[q];
                if (kick.At <= _time)
                {
                    ApplyKick(kick, variant, amplitude);
                }
                else
                {
                    _queue[write++] = kick;
                }
            }
            if (write < _queue.Count)
            {
                _queue.RemoveRange(write, _queue.Count - write);
            }
        }

        var busy = _queue.Count > 0;
        var steps = Math.Max(3, (int)Math.Ceiling(dt / MaxSubStep));
        var h = dt / steps;

        for (var i = 0; i < _bodies.Length; i++)
        {
            ref var body = ref _bodies[i];
            if (!body.Active)
            {
                continue;
            }
            IntegrateBody(ref body, variant, steps, h);
            if (IsBodyStill(in body))
            {
                body = default;
            }
            else
            {
                busy = true;
            }
        }

        if (!busy)
        {
            _time = 0.0;
        }
        InvalidateVisual();
        return busy;
    }

    private void ApplyKick(in ScheduledKick kick, WaveTextVariant variant, double amplitude)
    {
        if ((uint)kick.Index >= (uint)_bodies.Length)
        {
            return;
        }
        ref var body = ref _bodies[kick.Index];
        var k = kick.Strength;
        body.Active = true;

        if (variant == WaveTextVariant.Wave)
        {
            // Set velocity rather than add, so lingering over a letter never pumps it higher and higher.
            body.Vy = Math.Min(body.Vy, -amplitude * 19.0 * k);
            var targetVr = kick.Direction * 90.0 * k;
            if (Math.Abs(body.VRotation) <= Math.Abs(targetVr))
            {
                body.VRotation = targetVr;
            }
        }
        else if (variant == WaveTextVariant.Bounce)
        {
            if (body.Y > -0.04 && body.Vy > -1.0)
            {
                body.Vy = -Math.Sqrt(2.0 * BounceGravity * amplitude * 1.5) * Math.Max(0.45, k);
                body.VSquash -= 4.0 * k;
            }
        }
        else
        {
            var kickNumber = _kicks++;
            var angle = (Hash(kick.Index + (kickNumber % 7) * 13) - 0.5) * Math.PI * 0.9 - Math.PI / 2.0;
            var force = amplitude * 15.0 * k;
            body.Vx = Math.Cos(angle) * force;
            body.Vy = Math.Min(body.Vy, Math.Sin(angle) * force);
            body.VRotation = (Hash(kick.Index * 3.1 + _kicks) - 0.5) * 520.0 * k;
        }
    }

    private static void IntegrateBody(ref LetterBody body, WaveTextVariant variant, int steps, double h)
    {
        if (variant == WaveTextVariant.Bounce)
        {
            for (var n = 0; n < steps; n++)
            {
                // Apply gravity and floor impact only while airborne so resting letters let the squash spring settle cleanly.
                if (body.Y < 0.0 || body.Vy < 0.0)
                {
                    body.Vy += BounceGravity * h;
                    body.Y += body.Vy * h;
                    if (body.Y >= 0.0)
                    {
                        var impact = body.Vy;
                        body.Y = 0.0;
                        body.Vy = impact > BounceMinImpact ? -impact * BounceRestitution : 0.0;
                        body.VSquash += impact * 0.55;
                    }
                }
                body.VSquash += (-BounceSquashStiffness * body.Squash - BounceSquashDamping * body.VSquash) * h;
                body.Squash += body.VSquash * h;
                body.X = 0.0;
                body.Vx = 0.0;
                body.Rotation = 0.0;
                body.VRotation = 0.0;
            }
            return;
        }

        var stiffness = variant == WaveTextVariant.Wave ? WaveStiffness : ScatterStiffness;
        var damping = variant == WaveTextVariant.Wave ? WaveDamping : ScatterDamping;
        for (var n = 0; n < steps; n++)
        {
            body.Vy += (-stiffness * body.Y - damping * body.Vy) * h;
            body.Y += body.Vy * h;
            body.Vx += (-stiffness * body.X - damping * body.Vx) * h;
            body.X += body.Vx * h;
            body.VRotation += (-stiffness * body.Rotation - damping * body.VRotation) * h;
            body.Rotation += body.VRotation * h;
            body.Squash = 0.0;
            body.VSquash = 0.0;
        }
    }

    private static bool IsBodyStill(in LetterBody body) =>
        Math.Abs(body.Y) < 0.0008 && Math.Abs(body.Vy) < 0.01 &&
        Math.Abs(body.X) < 0.0008 && Math.Abs(body.Vx) < 0.01 &&
        Math.Abs(body.Rotation) < 0.02 && Math.Abs(body.VRotation) < 0.5 &&
        Math.Abs(body.Squash) < 0.0008 && Math.Abs(body.VSquash) < 0.01;

    private void ResetMotion(bool stopLoop)
    {
        _queue.Clear();
        _time = 0.0;
        Array.Clear(_bodies);
        if (stopLoop)
        {
            _loop.Stop();
            IsPlaying = false;
        }
        InvalidateVisual();
    }
}
