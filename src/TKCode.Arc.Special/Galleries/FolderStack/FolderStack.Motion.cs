using Avalonia;
using Avalonia.Animation.Easings;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

public partial class FolderStack
{
    /// <summary>
    /// Pre-baked physical spring constants computed once at static initialization. Eliminates all per-retarget and
    /// per-frame <see cref="Math.Sqrt"/> calls and divisions during closed-form evaluation.
    /// </summary>
    private readonly struct BakedSpring
    {
        public readonly double W0;
        public readonly double Decay;       // zeta * w0
        public readonly double Wd;          // w0 * sqrt(1 - zeta^2) for underdamped; 0 for critical
        public readonly double InvWd;       // 1 / Wd
        public readonly bool IsCritical;

        private BakedSpring(double visualDuration, double bounce)
        {
            var spec = SpringSpec.FromVisual(visualDuration, bounce);
            W0 = spec.NaturalFrequency;
            var zeta = spec.DampingRatio;
            Decay = zeta * W0;
            if (Math.Abs(zeta - 1.0) < 1e-6)
            {
                IsCritical = true;
                Wd = 0;
                InvWd = 0;
            }
            else
            {
                IsCritical = false;
                Wd = W0 * Math.Sqrt(Math.Max(1e-12, 1.0 - zeta * zeta));
                InvWd = 1.0 / Wd;
            }
        }

        public static BakedSpring FromVisual(double visualDuration, double bounce) => new(visualDuration, bounce);
    }

    // Exact springs matching uiarc.dev/components/folder-stack, pre-baked once:
    // - Back scaleY: snappy (0.20s, bounce 0) -> critical
    // - Flap open: slightly bouncy spring (0.30s, bounce 0.14) -> underdamped
    // - Flap close: critically damped smooth (0.30s, bounce 0) -> critical
    // - Cards fanning open: considered visualDuration (0.36s, bounce 0.06) -> underdamped
    // - Cards tucking closed: critically damped smooth (0.30s, bounce 0) -> critical
    // - Hover lift & neighbor nudge: responsive smooth (0.28s, bounce 0) -> critical
    // - Preview fly-out & return: morph (0.30s, bounce 0) -> critical
    private static readonly BakedSpring s_backSpring = BakedSpring.FromVisual(0.20, 0);
    private static readonly BakedSpring s_flapOpenSpring = BakedSpring.FromVisual(0.30, 0.14);
    private static readonly BakedSpring s_flapCloseSpring = BakedSpring.FromVisual(0.30, 0);
    private static readonly BakedSpring s_fanOpenSpring = BakedSpring.FromVisual(0.36, 0.06);
    private static readonly BakedSpring s_fanCloseSpring = BakedSpring.FromVisual(0.30, 0);
    private static readonly BakedSpring s_hoverSpring = BakedSpring.FromVisual(0.28, 0);
    private static readonly BakedSpring s_morphSpring = BakedSpring.FromVisual(0.30, 0);

    private const double ScrimDurationFullSeconds = 0.20;
    private const double ScrimDurationReducedSeconds = 0.10;
    private const double ChromeEnterDelaySeconds = 0.10;
    private const double ChromeEnterDurationSeconds = 0.20;
    private const double ChromeExitDurationSeconds = 0.10;

    private struct ScalarSpring
    {
        public double Value;
        public double Velocity;
        public double Target;
        public double X0;
        public double BCoef;
        public double Elapsed;
        public double Delay;
        public BakedSpring Spring;
        public double RestDelta;
        public double RestSpeed;
        public bool Active;

        public bool Jump(double value)
        {
            var changed = Math.Abs(Value - value) > 1e-9 || Active;
            Value = value;
            Target = value;
            Velocity = 0;
            X0 = 0;
            BCoef = 0;
            Elapsed = 0;
            Delay = 0;
            Active = false;
            return changed;
        }

        public bool Retarget(double target, in BakedSpring spring, double delaySeconds, double restDelta, double restSpeed)
        {
            Target = target;
            RestDelta = restDelta;
            RestSpeed = restSpeed;
            var x0 = Value - target;
            if (Math.Abs(x0) <= restDelta && Math.Abs(Velocity) <= restSpeed)
            {
                return Jump(target);
            }
            X0 = x0;
            Spring = spring;
            BCoef = spring.IsCritical
                ? Velocity + spring.W0 * x0
                : (Velocity + spring.Decay * x0) * spring.InvWd;
            Elapsed = 0;
            Delay = delaySeconds > 0 ? delaySeconds : 0;
            Active = true;
            return false;
        }

        /// <summary>Steps the spring; sets <paramref name="changed"/> only when <see cref="Value"/> actually moved.</summary>
        public bool Step(double dtSeconds, out bool changed)
        {
            if (!Active)
            {
                changed = false;
                return false;
            }
            Elapsed += dtSeconds;
            if (Elapsed < Delay)
            {
                changed = false;
                return true;
            }
            var t = Elapsed - Delay;
            double dx;
            double v;
            if (Spring.IsCritical)
            {
                var e = Math.Exp(-Spring.W0 * t);
                var poly = X0 + BCoef * t;
                dx = e * poly;
                v = e * (BCoef - Spring.W0 * poly);
            }
            else
            {
                var e = Math.Exp(-Spring.Decay * t);
                var (sin, cos) = Math.SinCos(Spring.Wd * t);
                dx = e * (X0 * cos + BCoef * sin);
                v = e * ((BCoef * Spring.Wd - Spring.Decay * X0) * cos - (X0 * Spring.Wd + Spring.Decay * BCoef) * sin);
            }
            Value = Target + dx;
            Velocity = v;
            changed = true;
            if (Math.Abs(dx) <= RestDelta && Math.Abs(v) <= RestSpeed)
            {
                Jump(Target);
                return false;
            }
            return true;
        }
    }

    private struct ScalarTween
    {
        public double Value;
        public double From;
        public double Target;
        public double Elapsed;
        public double Delay;
        public double InvDuration;
        public Easing? Easing;
        public bool Active;

        public bool Jump(double value)
        {
            var changed = Math.Abs(Value - value) > 1e-9 || Active;
            Value = value;
            From = value;
            Target = value;
            Elapsed = 0;
            Delay = 0;
            InvDuration = 0;
            Active = false;
            return changed;
        }

        public bool Start(double target, double durationSeconds, double delaySeconds, Easing easing)
        {
            Target = target;
            if (durationSeconds <= 0 || Math.Abs(Value - target) < 0.0005)
            {
                return Jump(target);
            }
            From = Value;
            Elapsed = 0;
            Delay = delaySeconds > 0 ? delaySeconds : 0;
            InvDuration = 1.0 / durationSeconds;
            Easing = easing;
            Active = true;
            return false;
        }

        public bool Step(double dtSeconds, out bool changed)
        {
            if (!Active)
            {
                changed = false;
                return false;
            }
            Elapsed += dtSeconds;
            if (Elapsed < Delay)
            {
                changed = false;
                return true;
            }
            var t = (Elapsed - Delay) * InvDuration;
            if (t >= 1.0)
            {
                Jump(Target);
                changed = true;
                return false;
            }
            var eased = Easing is not null ? Easing.Ease(t) : t;
            Value = From + (Target - From) * eased;
            changed = true;
            return true;
        }
    }

    /// <summary>
    /// Synchronized 4-axis spring slot for one card (<c>X, Y, Rotate, Scale</c>). All four axes share a single
    /// <see cref="BakedSpring"/>, <c>Elapsed</c>, and <c>Delay</c>, so each frame computes <c>Math.Exp</c> and
    /// <c>Math.SinCos</c> only ONCE per card instead of four times (4× less transcendental math and compact cache footprint).
    /// </summary>
    private struct CardMotionSlot
    {
        private const double PosRestDelta = 0.08;
        private const double PosRestSpeed = 0.25;
        private const double RotRestDelta = 0.04;
        private const double RotRestSpeed = 0.15;
        private const double ScaleRestDelta = 0.0008;
        private const double ScaleRestSpeed = 0.003;

        public double X, Vx, TargetX, X0, Bx;
        public double Y, Vy, TargetY, Y0, By;
        public double Rot, Vrot, TargetRot, Rot0, Brot;
        public double Scale, Vscale, TargetScale, Scale0, Bscale;

        public double Elapsed;
        public double Delay;
        public BakedSpring Spring;
        public bool Initialized;
        public bool Active;

        public bool Jump(in FolderCardPose pose)
        {
            var changed = !Initialized
                || Math.Abs(X - pose.X) > 1e-6
                || Math.Abs(Y - pose.Y) > 1e-6
                || Math.Abs(Rot - pose.RotateDegrees) > 1e-6
                || Math.Abs(Scale - pose.Scale) > 1e-6
                || Active;
            X = TargetX = pose.X;
            Y = TargetY = pose.Y;
            Rot = TargetRot = pose.RotateDegrees;
            Scale = TargetScale = pose.Scale;
            Vx = Vy = Vrot = Vscale = 0;
            X0 = Y0 = Rot0 = Scale0 = 0;
            Bx = By = Brot = Bscale = 0;
            Elapsed = 0;
            Delay = 0;
            Active = false;
            Initialized = true;
            return changed;
        }

        public bool Retarget(in FolderCardPose pose, in BakedSpring spring, double delaySeconds)
        {
            if (!Initialized)
            {
                return Jump(in pose);
            }

            var x0 = X - pose.X;
            var y0 = Y - pose.Y;
            var r0 = Rot - pose.RotateDegrees;
            var s0 = Scale - pose.Scale;

            if (Math.Abs(x0) <= PosRestDelta && Math.Abs(Vx) <= PosRestSpeed &&
                Math.Abs(y0) <= PosRestDelta && Math.Abs(Vy) <= PosRestSpeed &&
                Math.Abs(r0) <= RotRestDelta && Math.Abs(Vrot) <= RotRestSpeed &&
                Math.Abs(s0) <= ScaleRestDelta && Math.Abs(Vscale) <= ScaleRestSpeed)
            {
                return Jump(in pose);
            }

            TargetX = pose.X;
            TargetY = pose.Y;
            TargetRot = pose.RotateDegrees;
            TargetScale = pose.Scale;
            X0 = x0;
            Y0 = y0;
            Rot0 = r0;
            Scale0 = s0;
            Spring = spring;

            if (spring.IsCritical)
            {
                var w0 = spring.W0;
                Bx = Vx + w0 * x0;
                By = Vy + w0 * y0;
                Brot = Vrot + w0 * r0;
                Bscale = Vscale + w0 * s0;
            }
            else
            {
                var dec = spring.Decay;
                var invWd = spring.InvWd;
                Bx = (Vx + dec * x0) * invWd;
                By = (Vy + dec * y0) * invWd;
                Brot = (Vrot + dec * r0) * invWd;
                Bscale = (Vscale + dec * s0) * invWd;
            }

            Elapsed = 0;
            Delay = delaySeconds > 0 ? delaySeconds : 0;
            Active = true;
            return false;
        }

        public bool Step(double dtSeconds, out bool changed)
        {
            if (!Active)
            {
                changed = false;
                return false;
            }
            Elapsed += dtSeconds;
            if (Elapsed < Delay)
            {
                changed = false;
                return true;
            }
            var t = Elapsed - Delay;
            double dx, vx, dy, vy, dr, vr, ds, vs;

            if (Spring.IsCritical)
            {
                var w0 = Spring.W0;
                var e = Math.Exp(-w0 * t);

                var px = X0 + Bx * t;
                dx = e * px;
                vx = e * (Bx - w0 * px);

                var py = Y0 + By * t;
                dy = e * py;
                vy = e * (By - w0 * py);

                var pr = Rot0 + Brot * t;
                dr = e * pr;
                vr = e * (Brot - w0 * pr);

                var ps = Scale0 + Bscale * t;
                ds = e * ps;
                vs = e * (Bscale - w0 * ps);
            }
            else
            {
                var dec = Spring.Decay;
                var wd = Spring.Wd;
                var e = Math.Exp(-dec * t);
                var (sin, cos) = Math.SinCos(wd * t);

                dx = e * (X0 * cos + Bx * sin);
                vx = e * ((Bx * wd - dec * X0) * cos - (X0 * wd + dec * Bx) * sin);

                dy = e * (Y0 * cos + By * sin);
                vy = e * ((By * wd - dec * Y0) * cos - (Y0 * wd + dec * By) * sin);

                dr = e * (Rot0 * cos + Brot * sin);
                vr = e * ((Brot * wd - dec * Rot0) * cos - (Rot0 * wd + dec * Brot) * sin);

                ds = e * (Scale0 * cos + Bscale * sin);
                vs = e * ((Bscale * wd - dec * Scale0) * cos - (Scale0 * wd + dec * Bscale) * sin);
            }

            X = TargetX + dx;
            Vx = vx;
            Y = TargetY + dy;
            Vy = vy;
            Rot = TargetRot + dr;
            Vrot = vr;
            Scale = TargetScale + ds;
            Vscale = vs;
            changed = true;

            if (Math.Abs(dx) <= PosRestDelta && Math.Abs(vx) <= PosRestSpeed &&
                Math.Abs(dy) <= PosRestDelta && Math.Abs(vy) <= PosRestSpeed &&
                Math.Abs(dr) <= RotRestDelta && Math.Abs(vr) <= RotRestSpeed &&
                Math.Abs(ds) <= ScaleRestDelta && Math.Abs(vs) <= ScaleRestSpeed)
            {
                X = TargetX;
                Y = TargetY;
                Rot = TargetRot;
                Scale = TargetScale;
                Vx = Vy = Vrot = Vscale = 0;
                Active = false;
                return false;
            }
            return true;
        }
    }

    private CardMotionSlot[] _cardMotion = new CardMotionSlot[8];
    private ScalarSpring _backScaleY;
    private ScalarSpring _flapRotateX;
    private ScalarTween _scrimOpacity;
    private ScalarTween _chromeOpacity;
    private LiveLoop? _motionLoop;
    private bool _motionInitialized;
    private bool _isMotionRunning;
    private bool _flapBackdropVolatile;
    private bool _scrimBackdropVolatile;

    /// <summary>True while any spring or tween is actively running (inspected by performance tests).</summary>
    internal bool IsMotionActive => _isMotionRunning;

    /// <summary>Current animated flap tilt angle in degrees (0 closed, -34 open).</summary>
    internal double CurrentFlapAngle => _flapRotateX.Value;

    /// <summary>Current animated back plate vertical scale (1 closed, 1.04 open).</summary>
    internal double CurrentBackScaleY => _backScaleY.Value;

    /// <summary>True while the frosted front flap has volatile backdrop caching enabled.</summary>
    internal bool IsFlapBackdropVolatile => _flapBackdropVolatile;

    /// <summary>True while the blurred preview scrim has volatile backdrop caching enabled.</summary>
    internal bool IsScrimBackdropVolatile => _scrimBackdropVolatile;

    /// <summary>Current animated pose of card <paramref name="index"/>.</summary>
    internal FolderCardPose CurrentCardPose(int index)
    {
        if ((uint)index >= (uint)_cardMotion.Length)
        {
            return default;
        }
        ref readonly var slot = ref _cardMotion[index];
        return new FolderCardPose(slot.X, slot.Y, slot.Rot, slot.Scale);
    }

    /// <summary>Advances the motion engine by <paramref name="deltaSeconds"/> deterministically in unit/perf tests.</summary>
    internal bool StepMotionForTest(double deltaSeconds) => OnMotionTick(deltaSeconds);

    private void EnsureMotionSlotCapacity(int count)
    {
        if (count > _cardMotion.Length)
        {
            Array.Resize(ref _cardMotion, Math.Max(count, _cardMotion.Length * 2));
        }
    }

    /// <summary>
    /// Updates all animation targets from current state. In <see cref="ArcMotionLevel.Full"/>, retargets velocity-preserving
    /// springs and starts the shared <see cref="LiveLoop"/>; in <see cref="ArcMotionLevel.Reduced"/>, snaps poses instantly
    /// and keeps only the scrim/chrome fade; in <see cref="ArcMotionLevel.Off"/> or while detached, snaps everything at once.
    /// </summary>
    private void UpdateMotionTargets(MotionTrigger trigger, bool immediate = false)
    {
        var level = _attached ? ArcMotion.GetEffectiveLevel(this) : ArcMotionLevel.Off;
        var animatePoses = !immediate && _motionInitialized && level == ArcMotionLevel.Full;
        var animateFades = !immediate && _motionInitialized && level != ArcMotionLevel.Off;

        var count = _fannedItems.Count;
        EnsureMotionSlotCapacity(count);

        var isOpen = IsOpen;
        var previewIndex = _previewIndex;
        var hasPreview = previewIndex >= 0;

        var forceAll = immediate || !_motionInitialized || trigger == MotionTrigger.Layout;
        var backDirty = forceAll;
        var flapDirty = forceAll;
        var scrimDirty = forceAll;
        var chromeDirty = forceAll;
        ulong cardDirtyMask = forceAll ? ulong.MaxValue : 0UL;

        // 1. Folder back scaleY & front flap rotateX.
        var targetBackScaleY = isOpen ? FolderStackGeometry.BackOpenScaleY : 1.0;
        var targetFlapAngle = isOpen ? FolderStackGeometry.FlapOpenAngleDegrees : 0.0;
        if (animatePoses)
        {
            if (_backScaleY.Retarget(targetBackScaleY, in s_backSpring, 0, 0.0005, 0.002))
            {
                backDirty = true;
            }
            ref readonly var flapSpring = ref (isOpen ? ref s_flapOpenSpring : ref s_flapCloseSpring);
            if (_flapRotateX.Retarget(targetFlapAngle, in flapSpring, 0, 0.04, 0.15))
            {
                flapDirty = true;
            }
        }
        else
        {
            if (_backScaleY.Jump(targetBackScaleY))
            {
                backDirty = true;
            }
            if (_flapRotateX.Jump(targetFlapAngle))
            {
                flapDirty = true;
            }
        }

        // 2. Cards.
        for (var i = 0; i < count; i++)
        {
            var pose = FolderStackGeometry.ComputeCardPose(
                i,
                count,
                isOpen,
                _activeIndex,
                previewIndex,
                _stageSize.Width,
                _stageSize.Height);

            if (animatePoses && _cardMotion[i].Initialized)
            {
                var isMorphCard = previewIndex == i || _returningPreviewIndex == i;
                ref readonly BakedSpring spec = ref s_fanCloseSpring;
                double delay;
                if (isMorphCard)
                {
                    spec = ref s_morphSpring;
                    delay = 0;
                }
                else if (trigger == MotionTrigger.Hover)
                {
                    spec = ref s_hoverSpring;
                    delay = 0;
                }
                else if (isOpen && !hasPreview)
                {
                    spec = ref s_fanOpenSpring;
                    delay = trigger == MotionTrigger.OpenState
                        ? FolderStackGeometry.StaggerDelaySeconds(i, count, fanningOpen: true)
                        : 0;
                }
                else
                {
                    delay = trigger == MotionTrigger.OpenState
                        ? FolderStackGeometry.StaggerDelaySeconds(i, count, fanningOpen: false)
                        : 0;
                }

                if (_cardMotion[i].Retarget(in pose, in spec, delay))
                {
                    cardDirtyMask |= 1UL << i;
                }
            }
            else if (_cardMotion[i].Jump(in pose))
            {
                cardDirtyMask |= 1UL << i;
            }
        }

        // 3. Scrim & preview chrome opacity.
        var targetScrim = hasPreview ? 1.0 : 0.0;
        var targetChrome = hasPreview ? 1.0 : 0.0;
        if (animateFades)
        {
            var isFull = level == ArcMotionLevel.Full;
            var scrimDur = isFull ? ScrimDurationFullSeconds : ScrimDurationReducedSeconds;
            if (_scrimOpacity.Start(targetScrim, scrimDur, 0, ArcEasings.Standard))
            {
                scrimDirty = true;
            }

            if (hasPreview)
            {
                if (_chromeOpacity.Start(
                        targetChrome,
                        isFull ? ChromeEnterDurationSeconds : ScrimDurationReducedSeconds,
                        isFull ? ChromeEnterDelaySeconds : 0,
                        ArcEasings.Standard))
                {
                    chromeDirty = true;
                }
            }
            else if (_chromeOpacity.Start(targetChrome, ChromeExitDurationSeconds, 0, ArcEasings.Exit))
            {
                chromeDirty = true;
            }
        }
        else
        {
            if (_scrimOpacity.Jump(targetScrim))
            {
                scrimDirty = true;
            }
            if (_chromeOpacity.Jump(targetChrome))
            {
                chromeDirty = true;
            }
        }

        _motionInitialized = true;

        var anyActive = HasAnyActiveMotion(count);
        if (!anyActive && _returningPreviewIndex >= 0)
        {
            _returningPreviewIndex = -1;
            UpdateCardZIndices();
        }

        if (anyActive)
        {
            ComputeBackdropVolatility(count, out var wantsVolatileFlap, out var wantsVolatileScrim);
            ApplyBackdropVolatility(wantsVolatileFlap, wantsVolatileScrim, ref scrimDirty);
            StartMotionLoop();
        }
        else
        {
            ApplyBackdropVolatility(flapVolatile: false, scrimVolatile: false, ref scrimDirty);
            StopMotionLoop();
        }

        ApplyMotionFrame(backDirty, flapDirty, cardDirtyMask, scrimDirty, chromeDirty);
    }

    private bool HasAnyActiveMotion(int count)
    {
        if (_backScaleY.Active || _flapRotateX.Active || _scrimOpacity.Active || _chromeOpacity.Active)
        {
            return true;
        }
        for (var i = 0; i < count; i++)
        {
            if (_cardMotion[i].Active)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Determines whether the frosted flap (<c>ZIndex 50</c>) and preview scrim (<c>ZIndex 60</c>) actually have
    /// moving visuals behind them. Avoids volatile blur passes during pure hover lifts (150px above the flap),
    /// reduced-motion preview fades (static poses), and tail frames where only above-scrim chrome is still fading.
    /// </summary>
    private void ComputeBackdropVolatility(int count, out bool flapVolatile, out bool scrimVolatile)
    {
        var backOrFlapActive = _flapRotateX.Active || _backScaleY.Active;
        var anyUnderScrimCardActive = false;
        var anyFlapOverlapCardActive = false;

        for (var i = 0; i < count; i++)
        {
            ref readonly var slot = ref _cardMotion[i];
            if (!slot.Active)
            {
                continue;
            }
            // Previewed and returning cards sit at ZIndex 61, above both the flap (50) and the scrim (60).
            if (i == _previewIndex || i == _returningPreviewIndex)
            {
                continue;
            }
            anyUnderScrimCardActive = true;
            if (!anyFlapOverlapCardActive &&
                (slot.Y + 135.0 * slot.Scale > -30.0 || slot.TargetY + 135.0 * slot.TargetScale > -30.0))
            {
                anyFlapOverlapCardActive = true;
            }
        }

        flapVolatile = backOrFlapActive || anyFlapOverlapCardActive;
        scrimVolatile = _scrimOpacity.Active || backOrFlapActive || anyUnderScrimCardActive;
    }

    private void ApplyBackdropVolatility(bool flapVolatile, bool scrimVolatile, ref bool scrimDirty)
    {
        if (_flapBackdropVolatile != flapVolatile)
        {
            _flapBackdropVolatile = flapVolatile;
            _flap?.SetAnimating(flapVolatile);
        }
        if (_scrimBackdropVolatile != scrimVolatile)
        {
            _scrimBackdropVolatile = scrimVolatile;
            scrimDirty = true;
        }
    }

    private void StartMotionLoop()
    {
        _isMotionRunning = true;
        _motionLoop ??= new LiveLoop(this, OnMotionTick)
        {
            // Keep fade tweens running in Reduced mode; full-motion springs already snapped when level != Full.
            MinimumLevel = ArcMotionLevel.Reduced
        };
        _motionLoop.Start();
    }

    private void StopMotionLoop()
    {
        if (_flapBackdropVolatile)
        {
            _flapBackdropVolatile = false;
            _flap?.SetAnimating(false);
        }
        if (_scrimBackdropVolatile)
        {
            _scrimBackdropVolatile = false;
            _scrim?.SetVisualState(_scrimOpacity.Value, animating: false);
        }
        if (_isMotionRunning)
        {
            _isMotionRunning = false;
            _scrim?.SetVisualState(_scrimOpacity.Value, animating: false);
        }
        _motionLoop?.Stop();
    }

    private bool OnMotionTick(double deltaSeconds)
    {
        var dt = Math.Clamp(deltaSeconds, 0.0, 0.05);
        if (dt <= 0)
        {
            return true;
        }

        var count = _fannedItems.Count;
        var anyActive = false;

        if (_backScaleY.Step(dt, out var backDirty))
        {
            anyActive = true;
        }
        if (_flapRotateX.Step(dt, out var flapDirty))
        {
            anyActive = true;
        }

        ulong cardDirtyMask = 0UL;
        for (var i = 0; i < count; i++)
        {
            if (_cardMotion[i].Step(dt, out var cardMoved))
            {
                anyActive = true;
            }
            if (cardMoved)
            {
                cardDirtyMask |= 1UL << i;
            }
        }

        if (_scrimOpacity.Step(dt, out var scrimDirty))
        {
            anyActive = true;
        }
        if (_chromeOpacity.Step(dt, out var chromeDirty))
        {
            anyActive = true;
        }

        // Drop the returning preview card's ZIndex back to its fan slot once its morph spring finishes.
        if (_returningPreviewIndex >= 0 &&
            (_returningPreviewIndex >= count || !_cardMotion[_returningPreviewIndex].Active))
        {
            _returningPreviewIndex = -1;
            UpdateCardZIndices();
        }

        if (!anyActive)
        {
            _isMotionRunning = false;
            ApplyBackdropVolatility(flapVolatile: false, scrimVolatile: false, ref scrimDirty);
        }
        else
        {
            ComputeBackdropVolatility(count, out var wantsVolatileFlap, out var wantsVolatileScrim);
            ApplyBackdropVolatility(wantsVolatileFlap, wantsVolatileScrim, ref scrimDirty);
        }

        ApplyMotionFrame(backDirty, flapDirty, cardDirtyMask, scrimDirty, chromeDirty);
        return anyActive;
    }

    /// <summary>
    /// Writes ONLY changed visual transforms and opacities in-place — zero allocations, zero resource lookups,
    /// zero layout invalidation, and zero redundant compositor dirtying on settled channels.
    /// </summary>
    private void ApplyMotionFrame(bool backDirty, bool flapDirty, ulong cardDirtyMask, bool scrimDirty, bool chromeDirty)
    {
        var stageW = _stageSize.Width > 0 ? _stageSize.Width : FolderStackGeometry.DefaultStageWidth;
        var stageH = _stageSize.Height > 0 ? _stageSize.Height : FolderStackGeometry.DefaultStageHeight;
        var anchorX = stageW * 0.5;
        var anchorY = FolderStackGeometry.AnchorY(stageH);

        if (backDirty && _back is not null)
        {
            var m = FolderStackGeometry.BackMatrix(
                anchorX,
                anchorY,
                FolderStackGeometry.BackWidth,
                FolderStackGeometry.BackHeight + 12,
                _backScaleY.Value);
            _back.SetTransform(in m);
        }

        if (flapDirty && _flap is not null)
        {
            var m = FolderStackGeometry.FlapPerspectiveMatrix(
                anchorX,
                anchorY,
                FolderStackGeometry.FrontWidth,
                FolderStackGeometry.FrontHeight,
                _flapRotateX.Value,
                _cachedFlapPerspective);
            _flap.SetTransform(in m);
        }

        if (cardDirtyMask != 0UL)
        {
            var count = Math.Min(_fannedItems.Count, _cardPool.Count);
            for (var i = 0; i < count; i++)
            {
                if ((cardDirtyMask & (1UL << i)) == 0UL)
                {
                    continue;
                }
                ref readonly var slot = ref _cardMotion[i];
                var m = FolderStackGeometry.CardMatrix(
                    anchorX,
                    anchorY,
                    slot.X,
                    slot.Y,
                    slot.Rot,
                    slot.Scale);
                _cardPool[i].SetTransform(in m);
            }
        }

        if (scrimDirty && _scrim is not null)
        {
            _scrim.SetVisualState(_scrimOpacity.Value, _scrimBackdropVolatile);
        }

        if (chromeDirty && _previewChrome is not null)
        {
            var chromeOpacity = _chromeOpacity.Value;
            var chromeVisible = chromeOpacity > 0.001;
            if (Math.Abs(_previewChrome.Opacity - chromeOpacity) > 0.0005)
            {
                _previewChrome.Opacity = chromeOpacity;
            }
            if (_previewChrome.IsVisible != chromeVisible)
            {
                _previewChrome.IsVisible = chromeVisible;
            }
            if (_closeButton is not null)
            {
                var closeHit = chromeVisible && _previewIndex >= 0;
                if (_closeButton.IsHitTestVisible != closeHit)
                {
                    _closeButton.IsHitTestVisible = closeHit;
                }
            }
        }
    }

    private enum MotionTrigger
    {
        OpenState,
        Hover,
        Preview,
        Layout
    }
}
