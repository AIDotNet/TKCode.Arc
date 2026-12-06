using Avalonia.Controls;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

public partial class LensRange
{
    /// <summary>Quiet resting lens strength around each thumb.</summary>
    internal const double LensStrengthRest = 0.28;

    /// <summary>Magnified lens strength when a thumb is hovered or keyboard-focused.</summary>
    internal const double LensStrengthHover = 0.68;

    /// <summary>Peak lens strength while a thumb is actively dragged.</summary>
    internal const double LensStrengthDrag = 1.0;

    /// <summary>Horizontal Gaussian spread radius (px) for fisheye tick displacement.</summary>
    internal const double LensSigmaX = 36.0;

    /// <summary>Narrower Gaussian radius (px) for vertical dock tick swell.</summary>
    internal const double LensSigmaY = 22.0;

    /// <summary>Maximum horizontal displacement amplitude (px) at full lens strength.</summary>
    internal const double LensDisplaceAmp = 22.0;

    /// <summary>Gap threshold (px) below which the two value bubbles fuse into a single pill.</summary>
    internal const double FuseGapPx = 8.0;

    /// <summary>Gap threshold (px) above which a fused bubble splits back into two pills (hysteresis).</summary>
    internal const double UnfuseGapPx = 12.0;

    private const double FixedDt = 1.0 / 240.0;
    private const double MaxFrameDt = 0.05;
    private const double PulseDurationSeconds = 0.36;

    // Code-driven springs on a single 240 Hz LiveLoop: ticks, thumbs, trailing bubbles, pill widths, fusion bridge,
    // and magnetic preset pulses are coupled per-frame and drawn directly in Render, which ControlTheme transitions cannot express.
    private static readonly SpringSpec s_thumbSpring = SpringSpec.FromVisual(0.24, 0.08);
    private static readonly SpringSpec s_lensSpring = SpringSpec.FromVisual(0.28, 0.08);
    private static readonly SpringSpec s_bubbleTrailSpring = SpringSpec.FromPhysical(280, 23);
    private static readonly SpringSpec s_bubbleWidthSpring = SpringSpec.FromVisual(0.22, 0.06);
    private static readonly SpringSpec s_fusionSpring = SpringSpec.FromVisual(0.28, 0.05);
    private static readonly SpringSpec s_presetGlowSpring = SpringSpec.FromVisual(0.22, 0.06);

    /// <summary>A scalar spring value stepped analytically via Core's <see cref="SpringSolver"/> without per-frame allocations.</summary>
    internal struct LensSpring
    {
        public double Value;
        public double Velocity;
        public double Target;

        public void Jump(double value)
        {
            Value = value;
            Target = value;
            Velocity = 0.0;
        }

        public bool Step(in SpringSpec spec, double dt, double posEps, double velEps)
        {
            var dx = Value - Target;
            if (Math.Abs(dx) <= posEps && Math.Abs(Velocity) <= velEps)
            {
                Value = Target;
                Velocity = 0.0;
                return false;
            }
            var (x, v) = SpringSolver.Evaluate(spec, dx, Velocity, dt);
            if (Math.Abs(x) <= posEps && Math.Abs(v) <= velEps)
            {
                Value = Target;
                Velocity = 0.0;
                return false;
            }
            Value = Target + x;
            Velocity = v;
            return true;
        }

        public readonly bool IsMoving(double posEps, double velEps)
            => Math.Abs(Value - Target) > posEps || Math.Abs(Velocity) > velEps;
    }

    private readonly LensSpring[] _thumbPos = new LensSpring[2];
    private readonly LensSpring[] _lensStrength = new LensSpring[2];
    private readonly LensSpring[] _bubblePos = new LensSpring[2];
    private readonly LensSpring[] _bubbleWidth = new LensSpring[2];
    private readonly bool[] _thumbGliding = new bool[2];
    private LensSpring _fusedBubbleWidth;
    private LensSpring _fusion;
    private double[] _presetPulseProgress = [];
    private LensSpring[] _presetGlow = [];
    private bool _isFused;

    private bool CanAnimate => IsLoaded && ArcMotion.IsFull(this);

    private void InitializeMotionDefaults()
    {
        var p0 = ToPosition(_values[0]);
        var p1 = ToPosition(_values[1]);
        _thumbPos[0].Jump(p0);
        _thumbPos[1].Jump(p1);
        _bubblePos[0].Jump(p0);
        _bubblePos[1].Jump(p1);
        _lensStrength[0].Jump(LensStrengthRest);
        _lensStrength[1].Jump(LensStrengthRest);
        _bubbleWidth[0].Jump(40.0);
        _bubbleWidth[1].Jump(40.0);
        _fusedBubbleWidth.Jump(84.0);
        _fusion.Jump(0.0);
    }

    private void ResizePresetMotion(int count)
    {
        if (_presetPulseProgress.Length != count)
        {
            _presetPulseProgress = count == 0 ? [] : new double[count];
            _presetGlow = count == 0 ? [] : new LensSpring[count];
        }
        else
        {
            Array.Clear(_presetPulseProgress);
            for (var i = 0; i < count; i++)
            {
                _presetGlow[i].Jump(0.0);
            }
        }
    }

    private void UpdateLensTargets()
    {
        for (var i = 0; i < 2; i++)
        {
            double target;
            if (_dragActive && _dragIndex == i)
            {
                target = LensStrengthDrag;
            }
            else if (_hoveredThumb == i || _thumbFocused[i])
            {
                target = LensStrengthHover;
            }
            else
            {
                target = LensStrengthRest;
            }
            _lensStrength[i].Target = target;
        }
    }

    private void UpdatePresetGlowTargets()
    {
        for (var i = 0; i < _presetGlow.Length; i++)
        {
            _presetGlow[i].Target = IsPresetHeld(i) ? 1.0 : 0.0;
        }
    }

    private void RetargetThumbs(bool animate)
    {
        var p0 = ToPosition(_values[0]);
        var p1 = ToPosition(_values[1]);
        if (!(_dragActive && _dragIndex == 0))
        {
            _thumbPos[0].Target = p0;
            _thumbGliding[0] = animate && CanAnimate && _primed;
            if (!_thumbGliding[0])
            {
                _thumbPos[0].Jump(p0);
                _bubblePos[0].Target = p0;
                if (!CanAnimate || !_primed)
                {
                    _bubblePos[0].Jump(p0);
                }
            }
        }
        if (!(_dragActive && _dragIndex == 1))
        {
            _thumbPos[1].Target = p1;
            _thumbGliding[1] = animate && CanAnimate && _primed;
            if (!_thumbGliding[1])
            {
                _thumbPos[1].Jump(p1);
                _bubblePos[1].Target = p1;
                if (!CanAnimate || !_primed)
                {
                    _bubblePos[1].Jump(p1);
                }
            }
        }
        EvaluateFusionTarget(instant: !CanAnimate || !_primed);
        KickMotion();
    }

    internal void SetBubbleWidthTargets(double minWidth, double maxWidth, double fusedWidth, bool instant)
    {
        _bubbleWidth[0].Target = minWidth;
        _bubbleWidth[1].Target = maxWidth;
        _fusedBubbleWidth.Target = fusedWidth;
        if (instant || !CanAnimate || !_primed)
        {
            _bubbleWidth[0].Jump(minWidth);
            _bubbleWidth[1].Jump(maxWidth);
            _fusedBubbleWidth.Jump(fusedWidth);
        }
        EvaluateFusionTarget(instant: instant || !CanAnimate || !_primed);
        KickMotion();
    }

    private void EvaluateFusionTarget(bool instant)
    {
        if (_surface is not { } surface || surface.Bounds.Width <= 1.0 || surface.TrackWidth <= 1.0)
        {
            return;
        }
        var surfaceWidth = surface.SurfaceWidth;
        var w0 = Math.Max(24.0, _bubbleWidth[0].Target);
        var w1 = Math.Max(24.0, _bubbleWidth[1].Target);
        var c0 = Math.Clamp(surface.ToPixel(_bubblePos[0].Value), w0 * 0.5, Math.Max(w0 * 0.5, surfaceWidth - w0 * 0.5));
        var c1 = Math.Clamp(surface.ToPixel(_bubblePos[1].Value), w1 * 0.5, Math.Max(w1 * 0.5, surfaceWidth - w1 * 0.5));
        var gap = (c1 - w1 * 0.5) - (c0 + w0 * 0.5);
        var shouldFuse = _isFused ? gap < UnfuseGapPx : gap < FuseGapPx;
        if (shouldFuse != _isFused)
        {
            _isFused = shouldFuse;
            PseudoClasses.Set(FusedPseudoClass, shouldFuse);
        }
        _fusion.Target = shouldFuse ? 1.0 : 0.0;
        if (instant)
        {
            _fusion.Jump(_fusion.Target);
        }
    }

    private void PulsePreset(int resolvedIndex)
    {
        if (!CanAnimate || resolvedIndex < 0 || resolvedIndex >= _presetPulseProgress.Length)
        {
            return;
        }
        _presetPulseProgress[resolvedIndex] = 0.0001;
        KickMotion();
    }

    private void KickMotion()
    {
        UpdateLensTargets();
        UpdatePresetGlowTargets();
        if (!CanAnimate)
        {
            SnapMotionToTargets();
            PushVisualStateToSurface();
            return;
        }
        if (IsAnySpringMoving())
        {
            _loop.Start();
        }
        else
        {
            PushVisualStateToSurface();
        }
    }

    private void SnapMotionToTargets()
    {
        UpdateLensTargets();
        UpdatePresetGlowTargets();
        for (var i = 0; i < 2; i++)
        {
            var pos = _dragActive && _dragIndex == i ? _thumbPos[i].Target : ToPosition(_values[i]);
            _thumbPos[i].Jump(pos);
            _thumbGliding[i] = false;
            _bubblePos[i].Jump(pos);
            _lensStrength[i].Jump(_lensStrength[i].Target);
            _bubbleWidth[i].Jump(_bubbleWidth[i].Target);
        }
        _fusedBubbleWidth.Jump(_fusedBubbleWidth.Target);
        EvaluateFusionTarget(instant: true);
        _fusion.Jump(_fusion.Target);
        for (var i = 0; i < _presetGlow.Length; i++)
        {
            _presetGlow[i].Jump(_presetGlow[i].Target);
            _presetPulseProgress[i] = 0.0;
        }
    }

    private void OnLoopRunningChanged(bool running)
    {
        if (!running && !CanAnimate)
        {
            SnapMotionToTargets();
            PushVisualStateToSurface();
        }
    }

    private bool OnMotionFrame(double dt)
    {
        if (!CanAnimate)
        {
            SnapMotionToTargets();
            PushVisualStateToSurface();
            return false;
        }
        var clampedDt = Math.Clamp(dt, 0.0, MaxFrameDt);
        var remaining = clampedDt;
        var stillMoving = false;
        while (remaining > 1e-6)
        {
            var step = Math.Min(remaining, FixedDt);
            remaining -= step;
            stillMoving = StepAllSprings(step);
        }
        if (clampedDt <= 1e-6)
        {
            stillMoving = IsAnySpringMoving();
        }
        PushVisualStateToSurface();
        return stillMoving;
    }

    private bool StepAllSprings(double dt)
    {
        var moving = false;
        for (var i = 0; i < 2; i++)
        {
            var directLocked = _dragActive && _dragIndex == i && !_thumbGliding[i];
            if (!directLocked)
            {
                var thumbMoving = _thumbPos[i].Step(s_thumbSpring, dt, posEps: 0.05, velEps: 0.5);
                if (!thumbMoving && _thumbGliding[i])
                {
                    _thumbGliding[i] = false;
                }
                moving |= thumbMoving;
            }
            moving |= _lensStrength[i].Step(s_lensSpring, dt, posEps: 0.001, velEps: 0.005);
            _bubblePos[i].Target = _thumbPos[i].Value;
            moving |= _bubblePos[i].Step(s_bubbleTrailSpring, dt, posEps: 0.05, velEps: 0.5);
            moving |= _bubbleWidth[i].Step(s_bubbleWidthSpring, dt, posEps: 0.05, velEps: 0.5);
        }
        moving |= _fusedBubbleWidth.Step(s_bubbleWidthSpring, dt, posEps: 0.05, velEps: 0.5);
        EvaluateFusionTarget(instant: false);
        moving |= _fusion.Step(s_fusionSpring, dt, posEps: 0.001, velEps: 0.005);
        for (var i = 0; i < _presetGlow.Length; i++)
        {
            moving |= _presetGlow[i].Step(s_presetGlowSpring, dt, posEps: 0.002, velEps: 0.01);
            var p = _presetPulseProgress[i];
            if (p > 0.0)
            {
                p += dt / PulseDurationSeconds;
                if (p >= 1.0)
                {
                    _presetPulseProgress[i] = 0.0;
                }
                else
                {
                    _presetPulseProgress[i] = p;
                    moving = true;
                }
            }
        }
        return moving;
    }

    private bool IsAnySpringMoving()
    {
        for (var i = 0; i < 2; i++)
        {
            if (_thumbPos[i].IsMoving(0.05, 0.5) ||
                _lensStrength[i].IsMoving(0.001, 0.005) ||
                _bubblePos[i].IsMoving(0.05, 0.5) ||
                _bubbleWidth[i].IsMoving(0.05, 0.5))
            {
                return true;
            }
        }
        if (_fusedBubbleWidth.IsMoving(0.05, 0.5) || _fusion.IsMoving(0.001, 0.005))
        {
            return true;
        }
        for (var i = 0; i < _presetGlow.Length; i++)
        {
            if (_presetGlow[i].IsMoving(0.002, 0.01) || _presetPulseProgress[i] > 0.0)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Gaussian-weighted horizontal fisheye offset (spreads ticks near a thumb and gathers further out).</summary>
    internal static double FisheyeDisplacement(double distancePx, double strength, double ampScale = 1.0)
    {
        if (strength <= 0.0001 || Math.Abs(distancePx) >= LensSigmaX * 5.0)
        {
            return 0.0;
        }
        var u = distancePx / LensSigmaX;
        return LensDisplaceAmp * ampScale * strength * u * Math.Exp(-0.5 * u * u);
    }

    /// <summary>Narrower Gaussian vertical dock swell factor in <c>[0, 1]</c>.</summary>
    internal static double FisheyeSwell(double distancePx, double strength)
    {
        if (strength <= 0.0001 || Math.Abs(distancePx) >= LensSigmaY * 5.0)
        {
            return 0.0;
        }
        var u = distancePx / LensSigmaY;
        return Math.Clamp(strength * Math.Exp(-0.5 * u * u), 0.0, 1.0);
    }

    /// <summary>
    /// Evaluates one tick's displaced screen X, combined smooth dock swell in <c>[0, 1]</c>, and whether its rest
    /// position lies inside the active range between <paramref name="thumb0Px"/> and <paramref name="thumb1Px"/>.
    /// </summary>
    internal static void EvaluateTickLayout(
        double trackLeft,
        double trackWidth,
        int tickCount,
        double thumb0Px,
        double thumb1Px,
        double strength0,
        double strength1,
        int tickIndex,
        out double tickX,
        out double swell,
        out bool isInRange)
    {
        var frac = tickCount > 1 ? (double)tickIndex / (tickCount - 1) : 0.0;
        var restX = frac * trackWidth;
        var t0 = thumb0Px - trackLeft;
        var t1 = thumb1Px - trackLeft;
        var ampScale = Math.Min(1.0, trackWidth / 80.0);
        var dx0 = FisheyeDisplacement(-t0, strength0, ampScale) + FisheyeDisplacement(-t1, strength1, ampScale);
        var dxW = FisheyeDisplacement(trackWidth - t0, strength0, ampScale) + FisheyeDisplacement(trackWidth - t1, strength1, ampScale);
        var rawDx = FisheyeDisplacement(restX - t0, strength0, ampScale) + FisheyeDisplacement(restX - t1, strength1, ampScale);
        var pinnedDx = rawDx - (dx0 + (dxW - dx0) * frac);
        tickX = trackLeft + restX + pinnedDx;

        var w0 = FisheyeSwell(restX - t0, strength0);
        var w1 = FisheyeSwell(restX - t1, strength1);
        swell = w0 + w1 - w0 * w1;

        var lo = Math.Min(t0, t1);
        var hi = Math.Max(t0, t1);
        isInRange = restX >= lo - 0.5 && restX <= hi + 0.5;
    }

    internal double ThumbVisualPosition(int index) => _thumbPos[index].Value;

    internal double BubbleVisualPosition(int index) => _bubblePos[index].Value;

    internal double BubbleVisualWidth(int index) => _bubbleWidth[index].Value;

    internal double FusedBubbleVisualWidth => _fusedBubbleWidth.Value;

    internal double LensStrengthOf(int index) => _lensStrength[index].Value;

    internal double FusionProgress => _fusion.Value;

    internal bool IsFused => _isFused;

    internal bool IsMotionRunning => _loop.IsRunning;

    internal double PresetGlowOf(int index)
        => index >= 0 && index < _presetGlow.Length ? Math.Clamp(_presetGlow[index].Value, 0.0, 1.0) : 0.0;

    internal double PresetPulseScale(int index)
    {
        if (index < 0 || index >= _presetPulseProgress.Length)
        {
            return 1.0;
        }
        var p = _presetPulseProgress[index];
        if (p <= 0.0)
        {
            return 1.0;
        }
        // Quick pop-out on enter ease, smooth return to 1.0.
        return p < 0.4
            ? 1.0 + 0.14 * ArcEasings.Enter.Ease(p / 0.4)
            : 1.14 - 0.14 * ArcEasings.Standard.Ease((p - 0.4) / 0.6);
    }
}
