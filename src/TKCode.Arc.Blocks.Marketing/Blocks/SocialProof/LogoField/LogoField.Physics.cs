using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

public partial class LogoField
{
    /// <summary>Damped spring physics state for one logo tile in the magnetic field.</summary>
    internal struct LogoFieldBody
    {
        public double X;
        public double Y;
        public double Vx;
        public double Vy;
        public double Scale;
        public double VScale;
        public double TargetX;
        public double TargetY;
        public double TargetScale;

        public static LogoFieldBody Rest => new() { Scale = 1.0, TargetScale = 1.0 };
    }

    // Damped harmonic spring constants: slightly underdamped (~0.76 damping ratio) for an organic return overshoot
    // and calm zero-jitter settling in ~0.45 s.
    private const double PositionStiffness = 210.0;
    private const double PositionDamping = 22.0;
    private const double ScaleStiffness = 320.0;
    private const double ScaleDamping = 28.0;

    // Max integration step (120 Hz sub-step) guarantees unconditional spring stability at any refresh rate.
    private const double MaxFrameDelta = 0.05;
    private const double MaxSubStep = 1.0 / 120.0;

    // Settle thresholds eliminate sub-pixel jitter and let LiveLoop auto-sleep at zero frame cost.
    private const double PositionEpsilon = 0.05;
    private const double VelocityEpsilon = 0.15;
    private const double ScaleEpsilon = 0.001;
    private const double ScaleVelocityEpsilon = 0.005;

    // Visual scale targets: hovered/focused logo elevates slightly; parted neighbors recede subtly.
    private const double ActiveScale = 1.08;
    private const double MaxRecedeScaleDelta = 0.04;

    // Fast pointer sweeps amplify repulsion up to 2.0× and decay calmly back to 1.0×.
    private const double MaxSpeedBoost = 2.0;
    private const double SpeedBoostReferencePxPerSec = 1400.0;
    private const double SpeedBoostDecayRate = 7.5;

    private LogoFieldBody[] _bodies = [];
    private LiveLoop? _physicsLoop;
    private bool _pointerActive;
    private bool _pointerIsTouch;
    private Point _pointerPosition;
    private Point _lastPointerSample;
    private long _lastPointerTimestamp;
    private double _pointerSpeedBoost = 1.0;
    private int _hoveredIndex = -1;
    private int _focusedIndex = -1;

    /// <summary>True while the magnetic spring physics loop is actively stepping frames (internal for tests).</summary>
    internal bool IsPhysicsRunning => _physicsLoop?.IsRunning == true;

    /// <summary>Returns the current physics body state for tile <paramref name="index"/> (internal for tests).</summary>
    internal LogoFieldBody GetBodyState(int index) =>
        index >= 0 && index < _bodies.Length ? _bodies[index] : LogoFieldBody.Rest;

    /// <summary>Simulates a pointer move inside the field canvas for deterministic unit tests.</summary>
    internal void SimulatePointerMove(Point position, double speedBoost = 1.0, PointerType pointerType = PointerType.Mouse)
    {
        _pointerActive = true;
        _pointerIsTouch = pointerType == PointerType.Touch;
        _pointerPosition = position;
        _pointerSpeedBoost = Math.Clamp(speedBoost, 1.0, MaxSpeedBoost);
        _hoveredIndex = pointerType == PointerType.Touch ? -1 : HitTestTileSlot(position);
        SyncActiveTileStates();
        UpdateFieldTargets();
        StartPhysicsIfFullMotion();
    }

    /// <summary>Simulates the pointer leaving the field canvas for deterministic unit tests.</summary>
    internal void SimulatePointerExit()
    {
        OnFieldPointerExited();
    }

    private void EnsurePhysicsLoop()
    {
        if (_physicsLoop is null)
        {
            _physicsLoop = new LiveLoop(this, StepPhysics);
        }
    }

    private void ResizePhysicsBodies(int count)
    {
        var previous = _bodies;
        _bodies = new LogoFieldBody[count];
        var keep = Math.Min(previous.Length, count);
        for (var i = 0; i < keep; i++)
        {
            _bodies[i] = previous[i];
        }
        for (var i = keep; i < count; i++)
        {
            _bodies[i] = LogoFieldBody.Rest;
        }
        if (_hoveredIndex >= count)
        {
            _hoveredIndex = -1;
        }
        if (_focusedIndex >= count)
        {
            _focusedIndex = -1;
        }
        ApplyAllBodyTransforms();
    }

    private void OnFieldPointerEntered(Point position, PointerType pointerType)
    {
        _pointerActive = true;
        _pointerIsTouch = pointerType == PointerType.Touch;
        _pointerPosition = position;
        _lastPointerSample = position;
        _lastPointerTimestamp = Stopwatch.GetTimestamp();
        _pointerSpeedBoost = 1.0;
        _hoveredIndex = _pointerIsTouch ? -1 : HitTestTileSlot(position);
        SyncActiveTileStates();
        UpdateFieldTargets();
        StartPhysicsIfFullMotion();
    }

    private void OnFieldPointerMoved(Point position, PointerType pointerType)
    {
        var now = Stopwatch.GetTimestamp();
        if (_pointerActive && _lastPointerTimestamp > 0)
        {
            var dt = (double)(now - _lastPointerTimestamp) / Stopwatch.Frequency;
            if (dt > 0.0005 && dt < 0.25)
            {
                var dx = position.X - _lastPointerSample.X;
                var dy = position.Y - _lastPointerSample.Y;
                var speed = Math.Sqrt(dx * dx + dy * dy) / dt;
                var sampleBoost = 1.0 + Math.Clamp(speed / SpeedBoostReferencePxPerSec, 0.0, 1.0) * (MaxSpeedBoost - 1.0);
                // Smooth rise toward fast swipes without jarring single-sample spikes.
                _pointerSpeedBoost = Math.Max(_pointerSpeedBoost, _pointerSpeedBoost + (sampleBoost - _pointerSpeedBoost) * 0.45);
            }
        }
        _pointerActive = true;
        _pointerIsTouch = pointerType == PointerType.Touch;
        _pointerPosition = position;
        _lastPointerSample = position;
        _lastPointerTimestamp = now;
        _hoveredIndex = _pointerIsTouch ? -1 : HitTestTileSlot(position);
        SyncActiveTileStates();
        UpdateFieldTargets();
        StartPhysicsIfFullMotion();
    }

    private void OnFieldPointerExited()
    {
        _pointerActive = false;
        _pointerIsTouch = false;
        _hoveredIndex = -1;
        _lastPointerTimestamp = 0;
        _pointerSpeedBoost = 1.0;
        SyncActiveTileStates();
        UpdateFieldTargets();
        StartPhysicsIfFullMotion();
    }

    private void OnTileFocusChanged(int index, bool focused)
    {
        if (focused)
        {
            _focusedIndex = index;
            UpdateTabStops(index);
        }
        else if (_focusedIndex == index)
        {
            _focusedIndex = -1;
        }
        SyncActiveTileStates();
        UpdateFieldTargets();
        StartPhysicsIfFullMotion();
    }

    private void UpdatePhysicsMotionLevel()
    {
        var isFull = ArcMotion.IsFull(this);
        PseudoClasses.Set(StaticPseudoClass, !isFull);
        if (!isFull)
        {
            ResetPhysicsInstant();
        }
        else
        {
            UpdateFieldTargets();
            StartPhysicsIfFullMotion();
        }
    }

    private void StartPhysicsIfFullMotion()
    {
        if (!ArcMotion.IsFull(this))
        {
            ResetPhysicsInstant();
            return;
        }
        EnsurePhysicsLoop();
        if (HasUnsettledBodies() || _pointerSpeedBoost > 1.005)
        {
            _physicsLoop!.Start();
        }
    }

    private void ResetPhysicsInstant()
    {
        _physicsLoop?.Stop();
        _pointerSpeedBoost = 1.0;
        for (var i = 0; i < _bodies.Length; i++)
        {
            _bodies[i] = LogoFieldBody.Rest;
        }
        ApplyAllBodyTransforms();
    }

    private void UpdateFieldTargets()
    {
        if (_field is null)
        {
            return;
        }
        var tiles = _field.Tiles;
        var count = Math.Min(tiles.Count, _bodies.Length);
        if (count == 0)
        {
            return;
        }
        var isFullMotion = ArcMotion.IsFull(this);
        if (!isFullMotion || IsCaseStudyOpen)
        {
            for (var i = 0; i < count; i++)
            {
                ref var body = ref _bodies[i];
                body.TargetX = 0.0;
                body.TargetY = 0.0;
                body.TargetScale = 1.0;
            }
            if (!isFullMotion)
            {
                ResetPhysicsInstant();
            }
            return;
        }

        // Determine the active magnetic center: pointer takes precedence, else keyboard-focused tile center.
        var hasFieldCenter = false;
        Point fieldCenter = default;
        var activeIndex = -1;
        var effectiveBoost = 1.0;

        if (_pointerActive)
        {
            hasFieldCenter = true;
            fieldCenter = _pointerPosition;
            activeIndex = _hoveredIndex;
            effectiveBoost = _pointerSpeedBoost;
        }
        else if (_focusedIndex >= 0 && _focusedIndex < count)
        {
            var focusedSlot = tiles[_focusedIndex].Slot;
            if (focusedSlot.Width > 0 && focusedSlot.Height > 0)
            {
                hasFieldCenter = true;
                fieldCenter = focusedSlot.Center;
                activeIndex = _focusedIndex;
                effectiveBoost = 1.0;
            }
        }

        var radius = RepelRadius;
        var strength = RepelStrength * effectiveBoost;

        for (var i = 0; i < count; i++)
        {
            ref var body = ref _bodies[i];
            if (!hasFieldCenter)
            {
                body.TargetX = 0.0;
                body.TargetY = 0.0;
                body.TargetScale = 1.0;
                continue;
            }

            // Directly hovered or focused tile stays anchored at (0, 0) and elevates with crisp brand-color pop.
            if (i == activeIndex)
            {
                body.TargetX = 0.0;
                body.TargetY = 0.0;
                body.TargetScale = tiles[i].Item.IsEnabled ? ActiveScale : 1.0;
                continue;
            }

            if (radius <= 0.0 || strength <= 0.0)
            {
                body.TargetX = 0.0;
                body.TargetY = 0.0;
                body.TargetScale = 1.0;
                continue;
            }

            var slot = tiles[i].Slot;
            if (slot.Width <= 0 || slot.Height <= 0)
            {
                body.TargetX = 0.0;
                body.TargetY = 0.0;
                body.TargetScale = 1.0;
                continue;
            }

            var center = slot.Center;
            var rx = center.X - fieldCenter.X;
            var ry = center.Y - fieldCenter.Y;
            var distSq = rx * rx + ry * ry;
            var radiusSq = radius * radius;
            if (distSq >= radiusSq)
            {
                body.TargetX = 0.0;
                body.TargetY = 0.0;
                body.TargetScale = 1.0;
                continue;
            }

            var dist = Math.Sqrt(distSq);
            if (dist < 0.001)
            {
                body.TargetX = 0.0;
                body.TargetY = 0.0;
                body.TargetScale = 1.0;
                continue;
            }

            // Smooth inverse-distance falloff with zero slope at the radius boundary (no sudden snap on entry/exit).
            var u = 1.0 - (dist / radius);
            var falloff = u * u * (2.0 - u);
            var push = strength * falloff;
            var invDist = 1.0 / dist;

            body.TargetX = rx * invDist * push;
            body.TargetY = ry * invDist * push;
            body.TargetScale = 1.0 - MaxRecedeScaleDelta * falloff;
        }
    }

    /// <summary>
    /// Advances the spring-physics simulation by <paramref name="seconds"/>. Returns <see langword="true"/> while any body
    /// is still moving, or <see langword="false"/> once all logos settle cleanly so <see cref="LiveLoop"/> stops.
    /// Zero heap allocations per frame.
    /// </summary>
    internal bool StepPhysics(double seconds)
    {
        if (!ArcMotion.IsFull(this))
        {
            ResetPhysicsInstant();
            return false;
        }
        if (_field is null || _bodies.Length == 0)
        {
            return false;
        }

        var dt = double.IsNaN(seconds) || seconds <= 0 ? 0.0 : Math.Min(seconds, MaxFrameDelta);
        if (dt <= 0.0)
        {
            return HasUnsettledBodies();
        }

        // Decay fast-swipe speed boost smoothly back to baseline 1.0× when the pointer slows or stops.
        var boostDecaying = false;
        if (_pointerSpeedBoost > 1.0005)
        {
            _pointerSpeedBoost = 1.0 + (_pointerSpeedBoost - 1.0) * Math.Exp(-SpeedBoostDecayRate * dt);
            if (_pointerSpeedBoost <= 1.002)
            {
                _pointerSpeedBoost = 1.0;
            }
            else
            {
                boostDecaying = true;
            }
            UpdateFieldTargets();
        }

        var count = Math.Min(_field.Tiles.Count, _bodies.Length);
        var remaining = dt;
        while (remaining > 1e-9)
        {
            var h = remaining > MaxSubStep ? MaxSubStep : remaining;
            remaining -= h;
            for (var i = 0; i < count; i++)
            {
                ref var body = ref _bodies[i];
                var ax = PositionStiffness * (body.TargetX - body.X) - PositionDamping * body.Vx;
                var ay = PositionStiffness * (body.TargetY - body.Y) - PositionDamping * body.Vy;
                body.Vx += ax * h;
                body.Vy += ay * h;
                body.X += body.Vx * h;
                body.Y += body.Vy * h;

                var aScale = ScaleStiffness * (body.TargetScale - body.Scale) - ScaleDamping * body.VScale;
                body.VScale += aScale * h;
                body.Scale += body.VScale * h;
            }
        }

        var tiles = _field.Tiles;
        var anyMoving = boostDecaying;
        for (var i = 0; i < count; i++)
        {
            ref var body = ref _bodies[i];
            var settled = Math.Abs(body.TargetX - body.X) < PositionEpsilon
                          && Math.Abs(body.TargetY - body.Y) < PositionEpsilon
                          && Math.Abs(body.Vx) < VelocityEpsilon
                          && Math.Abs(body.Vy) < VelocityEpsilon
                          && Math.Abs(body.TargetScale - body.Scale) < ScaleEpsilon
                          && Math.Abs(body.VScale) < ScaleVelocityEpsilon;
            if (settled)
            {
                body.X = body.TargetX;
                body.Y = body.TargetY;
                body.Vx = 0.0;
                body.Vy = 0.0;
                body.Scale = body.TargetScale;
                body.VScale = 0.0;
            }
            else
            {
                anyMoving = true;
            }
            tiles[i].ApplyPhysicsTransform(body.X, body.Y, body.Scale);
        }

        if (!anyMoving)
        {
            _physicsLoop?.Stop();
        }
        return anyMoving;
    }

    private bool HasUnsettledBodies()
    {
        for (var i = 0; i < _bodies.Length; i++)
        {
            ref readonly var body = ref _bodies[i];
            if (Math.Abs(body.TargetX - body.X) >= PositionEpsilon
                || Math.Abs(body.TargetY - body.Y) >= PositionEpsilon
                || Math.Abs(body.Vx) >= VelocityEpsilon
                || Math.Abs(body.Vy) >= VelocityEpsilon
                || Math.Abs(body.TargetScale - body.Scale) >= ScaleEpsilon
                || Math.Abs(body.VScale) >= ScaleVelocityEpsilon)
            {
                return true;
            }
        }
        return false;
    }

    private void ApplyAllBodyTransforms()
    {
        if (_field is null)
        {
            return;
        }
        var tiles = _field.Tiles;
        var count = Math.Min(tiles.Count, _bodies.Length);
        for (var i = 0; i < count; i++)
        {
            ref readonly var body = ref _bodies[i];
            tiles[i].ApplyPhysicsTransform(body.X, body.Y, body.Scale);
        }
    }

    private int HitTestTileSlot(Point position)
    {
        if (_field is null)
        {
            return -1;
        }
        var tiles = _field.Tiles;
        for (var i = 0; i < tiles.Count; i++)
        {
            if (tiles[i].Slot.Contains(position))
            {
                return i;
            }
        }
        return -1;
    }

    private void SyncActiveTileStates()
    {
        if (_field is null)
        {
            return;
        }
        var active = _pointerActive ? _hoveredIndex : _focusedIndex;
        var tiles = _field.Tiles;
        for (var i = 0; i < tiles.Count; i++)
        {
            tiles[i].SetActiveState(i == active && !IsCaseStudyOpen);
        }
    }
}
