using TKCode.Arc.Motion;

namespace TKCode.Arc;

// 240 Hz sub-stepped spring physics and frame loop. Why code and not ControlTheme: locking is choreographed by physical
// constraints (the shackle hovers while its short leg swivels into alignment with the hole, then the latch pulls it down
// into the floor stop, whose impact impulse dips and squashes the steel body, nods the lock, ignites the keyhole past full,
// radiates a ring, sweeps a glint, and rolls the label); unlocking pops the shackle against its collar stop with bounce
// before swiveling open with wobble; dragging preserves release velocity; and idle life runs at 30 fps when settled.
public partial class PadlockToggle
{
    /// <summary>Resting swivel angle (degrees) of the unlocked shackle around its long leg.</summary>
    internal const double OpenSwivelAngle = 148.0;

    /// <summary>Maximum swivel angle (degrees) at which the short leg aligns with the body's latch socket.</summary>
    internal const double AlignmentAngle = 18.0;

    /// <summary>Normalized shackle height where a misaligned short leg rests on the top shoulder of the body.</summary>
    internal const double RestOnBodyTravel = 0.42;

    private const double OpenLeanAngle = -2.6;
    private const double RingDuration = 0.72;
    private const double GlintDuration = 0.65;
    private const double RattleDuration = 0.36;
    private const double LabelRollDuration = 0.28;

    private enum ShackleMode
    {
        Rest,
        Locking,
        Unlocking,
        Dragging,
        SettlingLocked
    }

    private readonly LiveLoop _loop;

    // Shackle travel (0 = seated locked in body, 1 = popped up at collar) and swivel around long leg (0°..148°).
    private ShackleMode _shackleMode = ShackleMode.Rest;
    private double _shackleTravel = 1.0;
    private double _shackleTravelVel;
    private double _swivel = OpenSwivelAngle;
    private double _swivelVel;
    private double _dragTargetTravel = 1.0;
    private double _dragTargetSwivel = OpenSwivelAngle;
    private bool _unlockCollarHit;

    // Physical snap tracking: fires Snapped once at the exact floor / collar impact.
    private bool _snapPending;
    private bool _snapTargetLocked;

    // Body dip (in padlock widths W), squash (dimensionless), roll/lean (degrees), hover tilt (degrees), press (0..1).
    private double _bodyY;
    private double _bodyYVel;
    private double _squash;
    private double _squashVel;
    private double _lean = OpenLeanAngle;
    private double _leanVel;
    private double _tiltX;
    private double _tiltXVel;
    private double _tiltY;
    private double _tiltYVel;
    private double _tiltXGoal;
    private double _tiltYGoal;
    private double _press;
    private double _pressVel;
    private double _pressTarget;

    // Keyhole accent glow (0..1, overshoots past 1.0 on impact ignition) and impact effect clocks.
    private double _glow;
    private double _glowVel;
    private double _ringClock = -1;
    private double _glintClock = -1;
    private double _rattleClock = -1;

    // Rolling state label progress (0..1; 1 = settled) and direction (+1 = rolls down to Private, -1 = rolls up to Public).
    private double _labelProgress = 1.0;
    private bool _labelFromLocked;
    private bool _labelToLocked;
    private int _labelRollDirection = 1;

    // Light streak across the brushed grain (0..1 normalized across body width) and keyboard focus boost (0..1).
    private bool _hovered;
    private double _streakX = 0.32;
    private double _streakXVel;
    private double _streakGoalX = 0.32;
    private double _streakBoost;
    private double _streakBoostVel;

    // Ambient idle timer and 30 fps throttle when settled.
    private double _ambient;
    private double _ambientSinceDraw;

    private bool IsFullMotion => _attached && _dataContextUpdateDepth == 0 && ArcMotion.IsFull(this);

    private void InitMotion()
    {
        _loop.RunningChanged += running =>
        {
            if (!running)
            {
                InvalidateVisual();
            }
        };
    }

    /// <summary>When set, only <see cref="AdvanceFrames"/> moves time (deterministic tests and snapshots).</summary>
    internal bool IsManualClock { get; set; }

    internal double ShackleTravel => _shackleTravel;

    internal double SwivelAngle => _swivel;

    internal double BodyBounceOffset => _bodyY;

    internal double BodySquash => _squash;

    internal double GlowLevel => _glow;

    internal double LabelRollProgress => _labelProgress;

    internal double RingProgress => _ringClock < 0 ? 0 : Math.Clamp(_ringClock / RingDuration, 0, 1);

    internal double GlintProgress => _glintClock < 0 ? 0 : Math.Clamp(_glintClock / GlintDuration, 0, 1);

    internal bool IsLoopRunning => _loop.IsRunning;

    internal bool IsRattling => _rattleClock >= 0;

    /// <summary>Steps the physics by <paramref name="ms"/> milliseconds in fixed frames (used by tests and snapshots).</summary>
    internal void AdvanceFrames(double ms, double frameMs = 1000.0 / 60)
    {
        while (ms > 1e-6)
        {
            var step = Math.Min(frameMs, ms);
            StepFrame(step / 1000.0);
            ms -= step;
        }
    }

    /// <summary>Puts every physical part at the exact resting pose of <see cref="IsLocked"/> immediately.</summary>
    private void SnapToState(bool fireSnap)
    {
        var locked = IsLocked;
        _shackleMode = ShackleMode.Rest;
        _shackleTravel = locked ? 0.0 : 1.0;
        _shackleTravelVel = 0;
        _swivel = locked ? 0.0 : OpenSwivelAngle;
        _swivelVel = 0;
        _dragTargetTravel = _shackleTravel;
        _dragTargetSwivel = _swivel;
        _unlockCollarHit = !locked;
        _snapPending = false;
        _bodyY = 0;
        _bodyYVel = 0;
        _squash = 0;
        _squashVel = 0;
        _lean = locked ? 0.0 : OpenLeanAngle;
        _leanVel = 0;
        _tiltX = _tiltXGoal = 0;
        _tiltY = _tiltYGoal = 0;
        _tiltXVel = _tiltYVel = 0;
        _press = _pressTarget = 0;
        _pressVel = 0;
        _glow = locked ? 1.0 : 0.0;
        _glowVel = 0;
        _ringClock = -1;
        _glintClock = -1;
        _rattleClock = -1;
        _labelProgress = 1.0;
        _labelFromLocked = locked;
        _labelToLocked = locked;
        _streakBoost = IsFocusVisible ? 1.0 : 0.0;
        _streakBoostVel = 0;
        InvalidateVisual();
        if (fireSnap)
        {
            RaiseSnapped(locked);
        }
    }

    private void OnLockedStateChanged(bool locked, bool fromUser)
    {
        if (!IsFullMotion)
        {
            SnapToState(fireSnap: _attached || fromUser);
            return;
        }

        _snapPending = true;
        _snapTargetLocked = locked;
        if (locked)
        {
            _shackleMode = ShackleMode.Locking;
            // If already aligned and down near the floor from a push drag, pull briskly into the stop.
            if (Math.Abs(_swivel) <= AlignmentAngle && _shackleTravelVel > -2.0)
            {
                _shackleTravelVel = Math.Min(_shackleTravelVel, -2.5);
            }
        }
        else
        {
            _shackleMode = ShackleMode.Unlocking;
            _unlockCollarHit = false;
            // Spring pops the shackle briskly upward and recoils the steel body softly.
            _shackleTravelVel = Math.Max(_shackleTravelVel, 6.4);
            _bodyYVel += 0.48;
            _squashVel -= 1.45;
            _tiltXVel -= 5.0;
            StartLabelRoll(toLocked: false);
        }

        Kick();
    }

    private void StartLabelRoll(bool toLocked)
    {
        if (_labelToLocked == toLocked && _labelProgress < 1.0)
        {
            return;
        }
        _labelFromLocked = _labelProgress >= 0.5 ? _labelToLocked : _labelFromLocked;
        _labelToLocked = toLocked;
        _labelRollDirection = toLocked ? 1 : -1;
        _labelProgress = 0.0;
    }

    private void PlayRattle()
    {
        if (!IsFullMotion)
        {
            return;
        }
        _rattleClock = 0;
        _shackleTravelVel += IsLocked ? 0.9 : -0.9;
        Kick();
    }

    private void BeginDragMotion()
    {
        _shackleMode = ShackleMode.Dragging;
        _dragTargetTravel = _shackleTravel;
        _dragTargetSwivel = _swivel;
        Kick();
    }

    private void UpdateDragMotion(double targetTravel, double targetSwivel)
    {
        _dragTargetTravel = targetTravel;
        _dragTargetSwivel = targetSwivel;
        if (!IsFullMotion)
        {
            _shackleTravel = targetTravel;
            _swivel = targetSwivel;
            InvalidateVisual();
            return;
        }
        Kick();
    }

    private void EndDragMotion(bool commit, bool targetLocked, double travelVel)
    {
        _shackleTravelVel = Math.Clamp(travelVel, -14.0, 14.0);
        if (commit)
        {
            CommitToggleFromUser(targetLocked);
            return;
        }

        if (!IsFullMotion)
        {
            SnapToState(fireSnap: false);
            return;
        }

        _snapPending = false;
        if (IsLocked)
        {
            _shackleMode = ShackleMode.SettlingLocked;
        }
        else
        {
            _shackleMode = ShackleMode.Unlocking;
            _unlockCollarHit = true;
        }
        Kick();
    }

    private void SetPressTarget(double target)
    {
        _pressTarget = target;
        if (!IsFullMotion)
        {
            _press = target;
            _pressVel = 0;
            InvalidateVisual();
            return;
        }
        Kick();
    }

    private void SetHoverTarget(bool hovered, double nx, double ny, bool entered)
    {
        _hovered = hovered;
        if (hovered)
        {
            _tiltXGoal = 5.0 * (0.5 - ny);
            _tiltYGoal = 6.0 * (nx - 0.5);
            _streakGoalX = nx;
            if (entered && IsFullMotion)
            {
                // Glide the light streak in smoothly from the side the pointer entered.
                _streakX = nx < 0.5 ? -0.15 : 1.15;
                _streakXVel = 0;
            }
        }
        else
        {
            _tiltXGoal = 0;
            _tiltYGoal = 0;
        }
        if (IsFullMotion)
        {
            Kick();
        }
        else
        {
            InvalidateVisual();
        }
    }

    private void OnFocusVisualChanged()
    {
        if (!IsFullMotion)
        {
            _streakBoost = IsFocusVisible ? 1.0 : 0.0;
            _streakBoostVel = 0;
            InvalidateVisual();
            return;
        }
        Kick();
    }

    private void Kick()
    {
        if (!IsFullMotion)
        {
            return;
        }
        _loop.Start();
        InvalidateVisual();
    }

    private bool OnFrame(double seconds) => IsManualClock || StepFrame(seconds);

    private bool StepFrame(double seconds)
    {
        if (!IsFullMotion)
        {
            SnapToState(fireSnap: false);
            return false;
        }

        var dt = Math.Min(seconds, 0.05);
        var ambient = IsVisible && _attached;

        // Fast idle path: when all springs and impact clocks are completely settled, skip 240 Hz sub-stepping
        // on skipped 30 fps ticks and only integrate the gentle wandering light streak at draw cadence.
        if (IsSettledForIdle())
        {
            _ambient += dt;
            if (ambient)
            {
                _ambientSinceDraw += dt;
                if (_ambientSinceDraw >= 1.0 / 30.0)
                {
                    var idleDt = Math.Min(_ambientSinceDraw, 0.05);
                    _ambientSinceDraw = 0;
                    var streakGoal = 0.5 + (0.28 * Math.Sin(_ambient * 0.42));
                    StepSpring(ref _streakX, ref _streakXVel, streakGoal, 18, 8.5, idleDt * 0.5);
                    StepSpring(ref _streakX, ref _streakXVel, streakGoal, 18, 8.5, idleDt * 0.5);
                    InvalidateVisual();
                }
            }
            return ambient;
        }

        var steps = Math.Max(1, (int)Math.Ceiling(dt * 240));
        var h = dt / steps;
        var moving = false;
        bool? snapToFire = null;

        for (var i = 0; i < steps; i++)
        {
            moving |= IntegrateSubstep(h, ref snapToFire);
        }

        moving |= AdvanceClocks(dt);

        if (snapToFire is { } snappedLocked)
        {
            RaiseSnapped(snappedLocked);
        }

        if (moving)
        {
            _ambientSinceDraw = 0;
            InvalidateVisual();
        }
        else if (ambient)
        {
            // Idle life (open shackle sway, lit keyhole breath, subtle drift, wandering streak) at 30 fps.
            _ambientSinceDraw += dt;
            if (_ambientSinceDraw >= 1.0 / 30.0)
            {
                _ambientSinceDraw = 0;
                InvalidateVisual();
            }
        }

        return moving || ambient;
    }

    private bool IsSettledForIdle()
    {
        if (_shackleMode != ShackleMode.Rest || _hovered || _snapPending)
        {
            return false;
        }
        if (_ringClock >= 0 || _glintClock >= 0 || _rattleClock >= 0 || _labelProgress < 1.0)
        {
            return false;
        }
        var locked = IsLocked;
        var restTravel = locked ? 0.0 : 1.0;
        var restSwivel = locked ? 0.0 : OpenSwivelAngle;
        var leanGoal = locked ? 0.0 : OpenLeanAngle;
        var glowGoal = locked ? 1.0 : 0.0;
        var boostGoal = IsFocusVisible ? 1.0 : 0.0;

        return Math.Abs(_shackleTravel - restTravel) <= 0.001 && Math.Abs(_shackleTravelVel) <= 0.04
               && Math.Abs(_swivel - restSwivel) <= 0.05 && Math.Abs(_swivelVel) <= 0.4
               && Math.Abs(_bodyY) <= 0.0004 && Math.Abs(_bodyYVel) <= 0.004
               && Math.Abs(_squash) <= 0.0006 && Math.Abs(_squashVel) <= 0.006
               && Math.Abs(_lean - leanGoal) <= 0.01 && Math.Abs(_leanVel) <= 0.08
               && Math.Abs(_tiltX - _tiltXGoal) <= 0.01 && Math.Abs(_tiltXVel) <= 0.08
               && Math.Abs(_tiltY - _tiltYGoal) <= 0.01 && Math.Abs(_tiltYVel) <= 0.08
               && Math.Abs(_press - _pressTarget) <= 0.001 && Math.Abs(_pressVel) <= 0.01
               && Math.Abs(_glow - glowGoal) <= 0.002 && Math.Abs(_glowVel) <= 0.01
               && Math.Abs(_streakBoost - boostGoal) <= 0.002 && Math.Abs(_streakBoostVel) <= 0.01;
    }

    private static void StepSpring(ref double x, ref double v, double goal, double k, double c, double h)
    {
        var a = (k * (goal - x)) - (c * v);
        v += a * h;
        x += v * h;
    }

    private static void StepStop(ref double x, ref double v, double k, double c, double drive, double stop, double restitution, bool up, double h)
    {
        var a = (k * (drive - x)) - (c * v);
        v += a * h;
        x += v * h;
        if (up && x > stop)
        {
            x = stop;
            v = -Math.Abs(v) * restitution;
        }
        else if (!up && x < stop)
        {
            x = stop;
            v = Math.Abs(v) * restitution;
        }
    }

    private bool IntegrateSubstep(double h, ref bool? snapToFire)
    {
        var moving = false;
        var locked = IsLocked;

        // 1. Shackle travel and swivel choreography.
        switch (_shackleMode)
        {
            case ShackleMode.Locking:
            {
                if (Math.Abs(_swivel) > AlignmentAngle)
                {
                    // Phase 1: short leg swings briskly back into alignment while hovering above the hole.
                    StepSpring(ref _swivel, ref _swivelVel, 0.0, 270, 26, h);
                    var hoverGoal = Math.Max(RestOnBodyTravel, 0.86);
                    StepSpring(ref _shackleTravel, ref _shackleTravelVel, hoverGoal, 125, 22, h);
                    if (_shackleTravel < RestOnBodyTravel)
                    {
                        _shackleTravel = RestOnBodyTravel;
                        _shackleTravelVel = Math.Max(0, _shackleTravelVel);
                    }
                }
                else
                {
                    // Phase 2: aligned over the socket — latch catches and slams the shackle into the body floor.
                    StepSpring(ref _swivel, ref _swivelVel, 0.0, 320, 34, h);
                    var wasAbove = _shackleTravel > 0.002;
                    var preVel = _shackleTravelVel;
                    StepStop(ref _shackleTravel, ref _shackleTravelVel, 540, 18, -0.09, 0.0, 0.16, up: false, h);
                    if ((wasAbove && _shackleTravel <= 0.001) || (_snapPending && _snapTargetLocked && _shackleTravel <= 0.001))
                    {
                        TriggerLockImpact(preVel, ref snapToFire);
                    }
                    if (_shackleTravel <= 0.001 && Math.Abs(_shackleTravelVel) < 0.06
                        && Math.Abs(_swivel) < 0.08 && Math.Abs(_swivelVel) < 0.6)
                    {
                        if (_snapPending && _snapTargetLocked)
                        {
                            TriggerLockImpact(3.5, ref snapToFire);
                        }
                        _shackleTravel = 0.0;
                        _shackleTravelVel = 0;
                        _swivel = 0.0;
                        _swivelVel = 0;
                        _shackleMode = ShackleMode.Rest;
                    }
                }
                moving = true;
                break;
            }
            case ShackleMode.Unlocking:
            {
                var wasBelow = _shackleTravel < 0.998;
                StepStop(ref _shackleTravel, ref _shackleTravelVel, 350, 16.5, 1.14, 1.0, 0.28, up: true, h);
                if (wasBelow && _shackleTravel >= 0.999)
                {
                    _unlockCollarHit = true;
                    if (_snapPending && !_snapTargetLocked)
                    {
                        _snapPending = false;
                        snapToFire = false;
                        _bodyYVel -= 0.14;
                    }
                }
                // Swivel follows a beat behind once the short leg clears the socket.
                if (_unlockCollarHit || _shackleTravel >= 0.74)
                {
                    StepSpring(ref _swivel, ref _swivelVel, OpenSwivelAngle, 148, 13.5, h);
                }
                else
                {
                    StepSpring(ref _swivel, ref _swivelVel, 0.0, 260, 32, h);
                }
                if (Math.Abs(_shackleTravel - 1.0) < 0.002 && Math.Abs(_shackleTravelVel) < 0.06
                    && Math.Abs(_swivel - OpenSwivelAngle) < 0.1 && Math.Abs(_swivelVel) < 0.6)
                {
                    if (_snapPending && !_snapTargetLocked)
                    {
                        _snapPending = false;
                        snapToFire = false;
                    }
                    _shackleTravel = 1.0;
                    _shackleTravelVel = 0;
                    _swivel = OpenSwivelAngle;
                    _swivelVel = 0;
                    _shackleMode = ShackleMode.Rest;
                }
                moving = true;
                break;
            }
            case ShackleMode.Dragging:
            {
                StepSpring(ref _shackleTravel, ref _shackleTravelVel, _dragTargetTravel, 2400, 98, h);
                StepSpring(ref _swivel, ref _swivelVel, _dragTargetSwivel, 260, 28, h);
                if (!locked && Math.Abs(_swivel) > AlignmentAngle && _shackleTravel < RestOnBodyTravel - 0.06)
                {
                    _shackleTravel = RestOnBodyTravel - 0.06;
                    _shackleTravelVel = Math.Max(0, _shackleTravelVel);
                }
                moving = true;
                break;
            }
            case ShackleMode.SettlingLocked:
            {
                StepStop(ref _shackleTravel, ref _shackleTravelVel, 380, 30, -0.02, 0.0, 0.10, up: false, h);
                StepSpring(ref _swivel, ref _swivelVel, 0.0, 300, 34, h);
                if (_shackleTravel <= 0.001 && Math.Abs(_shackleTravelVel) < 0.04 && Math.Abs(_swivel) < 0.08)
                {
                    _shackleTravel = 0.0;
                    _shackleTravelVel = 0;
                    _swivel = 0.0;
                    _swivelVel = 0;
                    _shackleMode = ShackleMode.Rest;
                }
                moving = true;
                break;
            }
            default:
            {
                var restTravel = locked ? 0.0 : 1.0;
                var restSwivel = locked ? 0.0 : OpenSwivelAngle;
                if (Math.Abs(_shackleTravel - restTravel) > 0.001 || Math.Abs(_shackleTravelVel) > 0.04)
                {
                    StepSpring(ref _shackleTravel, ref _shackleTravelVel, restTravel, 300, 28, h);
                    moving = true;
                }
                else
                {
                    _shackleTravel = restTravel;
                    _shackleTravelVel = 0;
                }
                if (Math.Abs(_swivel - restSwivel) > 0.05 || Math.Abs(_swivelVel) > 0.4)
                {
                    StepSpring(ref _swivel, ref _swivelVel, restSwivel, 220, 24, h);
                    moving = true;
                }
                else
                {
                    _swivel = restSwivel;
                    _swivelVel = 0;
                }
                break;
            }
        }

        // 2. Body vertical bounce and impact squash.
        StepSpring(ref _bodyY, ref _bodyYVel, 0.0, 380, 19.5, h);
        StepSpring(ref _squash, ref _squashVel, 0.0, 460, 21.5, h);
        moving |= Math.Abs(_bodyY) > 0.0004 || Math.Abs(_bodyYVel) > 0.004
                  || Math.Abs(_squash) > 0.0006 || Math.Abs(_squashVel) > 0.006;

        // 3. Whole-lock lean (follows open shackle swivel), hover tilt, and press scale.
        var leanGoal = OpenLeanAngle * Math.Clamp(_swivel / OpenSwivelAngle, 0, 1);
        StepSpring(ref _lean, ref _leanVel, leanGoal, 110, 13.5, h);
        StepSpring(ref _tiltX, ref _tiltXVel, _tiltXGoal, 72, 13.5, h);
        StepSpring(ref _tiltY, ref _tiltYVel, _tiltYGoal, 72, 13.5, h);
        StepSpring(ref _press, ref _pressVel, _pressTarget, 680, 36, h);
        moving |= Math.Abs(_lean - leanGoal) > 0.01 || Math.Abs(_leanVel) > 0.08
                  || Math.Abs(_tiltX - _tiltXGoal) > 0.01 || Math.Abs(_tiltXVel) > 0.08
                  || Math.Abs(_tiltY - _tiltYGoal) > 0.01 || Math.Abs(_tiltYVel) > 0.08
                  || Math.Abs(_press - _pressTarget) > 0.001 || Math.Abs(_pressVel) > 0.01;

        // 4. Keyhole glow (ignites past full on lock impact; stays dark until impact lands).
        var waitingForLockImpact = locked && _shackleMode == ShackleMode.Locking && _snapPending;
        var glowGoal = locked && !waitingForLockImpact ? 1.0 : 0.0;
        if (glowGoal > 0.5)
        {
            StepSpring(ref _glow, ref _glowVel, glowGoal, 135, 12.5, h);
        }
        else
        {
            StepSpring(ref _glow, ref _glowVel, 0.0, 95, 19.5, h);
        }
        if (_glow < 0)
        {
            _glow = 0;
            if (_glowVel < 0)
            {
                _glowVel = 0;
            }
        }
        moving |= Math.Abs(_glow - glowGoal) > 0.002 || Math.Abs(_glowVel) > 0.01;

        // 5. Light streak position and keyboard focus brightness boost.
        var streakGoal = _hovered ? _streakGoalX : (0.5 + (0.28 * Math.Sin(_ambient * 0.42)));
        StepSpring(ref _streakX, ref _streakXVel, streakGoal, _hovered ? 56 : 18, _hovered ? 12.5 : 8.5, h);
        var boostGoal = IsFocusVisible ? 1.0 : 0.0;
        StepSpring(ref _streakBoost, ref _streakBoostVel, boostGoal, 180, 24, h);
        moving |= (_hovered && (Math.Abs(_streakX - streakGoal) > 0.002 || Math.Abs(_streakXVel) > 0.01))
                  || Math.Abs(_streakBoost - boostGoal) > 0.002 || Math.Abs(_streakBoostVel) > 0.01;

        return moving;
    }

    private void TriggerLockImpact(double preImpactVelocity, ref bool? snapToFire)
    {
        if (!_snapPending || !_snapTargetLocked)
        {
            return;
        }
        _snapPending = false;
        snapToFire = true;

        var impact = Math.Max(3.2, Math.Abs(preImpactVelocity));
        _bodyYVel += Math.Clamp(impact * 0.14, 0.40, 1.35);
        _squashVel += Math.Clamp(impact * 0.46, 1.35, 4.10);
        _tiltXVel += Math.Clamp(impact * 2.1, 5.0, 16.0);
        _glow = Math.Max(_glow, 0.30);
        _glowVel += 12.8;
        _ringClock = 0;
        _glintClock = 0;
        StartLabelRoll(toLocked: true);
    }

    private bool AdvanceClocks(double dt)
    {
        var moving = false;
        _ambient += dt;

        TickClock(ref _ringClock, dt, RingDuration, ref moving);
        TickClock(ref _glintClock, dt, GlintDuration, ref moving);
        TickClock(ref _rattleClock, dt, RattleDuration, ref moving);

        if (_labelProgress < 1.0)
        {
            _labelProgress = Math.Min(1.0, _labelProgress + (dt / LabelRollDuration));
            moving = true;
        }

        return moving;
    }

    private static void TickClock(ref double clock, double dt, double duration, ref bool moving)
    {
        if (clock < 0)
        {
            return;
        }
        clock += dt;
        if (clock >= duration)
        {
            clock = -1;
        }
        else
        {
            moving = true;
        }
    }

    private double EffectiveGlow()
    {
        var g = _glow;
        if (g <= 0.002)
        {
            return 0;
        }
        if (IsFullMotion && IsLocked && _shackleMode == ShackleMode.Rest && Math.Abs(g - 1.0) < 0.04)
        {
            // Subtle calm breathing while locked and settled.
            return g * (0.94 + (0.06 * Math.Sin(_ambient * 2.05)));
        }
        return g;
    }

    private double EffectiveSwivel()
    {
        var angle = _swivel;
        if (IsFullMotion && !IsLocked && _shackleMode == ShackleMode.Rest)
        {
            // Gentle idle sway of the open shackle on its long leg.
            angle += 1.65 * Math.Sin(_ambient * 1.15);
        }
        return angle;
    }

    private double EffectiveRoll()
    {
        var roll = _lean + (_tiltY * 0.45);
        if (IsFullMotion)
        {
            roll += 0.32 * Math.Sin(_ambient * 0.65);
            if (_rattleClock >= 0)
            {
                roll += 3.4 * Math.Sin(_rattleClock * 46.0) * Math.Exp(-_rattleClock * 8.5);
            }
        }
        return roll;
    }
}
