using Avalonia;
using Avalonia.Animation.Easings;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

public partial class FolderStack
{
    // Exact springs matching uiarc.dev/components/folder-stack:
    // - Back scaleY: snappy (0.20s, bounce 0)
    // - Flap open: slightly bouncy spring (0.30s, bounce 0.14); flap close: critically damped smooth (0.30s, bounce 0)
    // - Cards fanning open: considered visualDuration (0.36s, bounce 0.06)
    // - Cards tucking closed: critically damped smooth (0.30s, bounce 0)
    // - Hover lift & neighbor nudge: responsive smooth (0.28s, bounce 0)
    // - Preview fly-out & return: morph (0.30s, bounce 0)
    private static readonly SpringSpec s_backSpring = SpringSpec.FromVisual(0.20, 0);
    private static readonly SpringSpec s_flapOpenSpring = SpringSpec.FromVisual(0.30, 0.14);
    private static readonly SpringSpec s_flapCloseSpring = SpringSpec.FromVisual(0.30, 0);
    private static readonly SpringSpec s_fanOpenSpring = SpringSpec.FromVisual(0.36, 0.06);
    private static readonly SpringSpec s_fanCloseSpring = SpringSpec.FromVisual(0.30, 0);
    private static readonly SpringSpec s_hoverSpring = SpringSpec.FromVisual(0.28, 0);
    private static readonly SpringSpec s_morphSpring = SpringSpec.FromVisual(0.30, 0);

    private static readonly TimeSpan s_scrimDurationFull = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan s_scrimDurationReduced = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan s_chromeEnterDelay = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan s_chromeEnterDuration = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan s_chromeExitDuration = TimeSpan.FromMilliseconds(100);

    private struct ScalarSpring
    {
        public double Value;
        public double Velocity;
        public double Target;
        public double StartOffset;
        public double StartVelocity;
        public double Elapsed;
        public double Delay;
        public SpringSpec Spec;
        public double RestDelta;
        public double RestSpeed;
        public bool Active;

        public void Jump(double value)
        {
            Value = value;
            Target = value;
            Velocity = 0;
            StartOffset = 0;
            StartVelocity = 0;
            Elapsed = 0;
            Delay = 0;
            Active = false;
        }

        public void Retarget(double target, SpringSpec spec, double delaySeconds, double restDelta, double restSpeed)
        {
            Target = target;
            RestDelta = restDelta;
            RestSpeed = restSpeed;
            var offset = Value - target;
            if (Math.Abs(offset) <= restDelta && Math.Abs(Velocity) <= restSpeed)
            {
                Jump(target);
                return;
            }
            StartOffset = offset;
            StartVelocity = Velocity;
            Elapsed = 0;
            Delay = Math.Max(0, delaySeconds);
            Spec = spec;
            Active = true;
        }

        public bool Step(double dtSeconds)
        {
            if (!Active)
            {
                return false;
            }
            Elapsed += dtSeconds;
            if (Elapsed < Delay)
            {
                return true;
            }
            var t = Elapsed - Delay;
            var (dx, v) = SpringSolver.Evaluate(in Spec, StartOffset, StartVelocity, t);
            Value = Target + dx;
            Velocity = v;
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
        public double Duration;
        public Easing? Easing;
        public bool Active;

        public void Jump(double value)
        {
            Value = value;
            From = value;
            Target = value;
            Elapsed = 0;
            Delay = 0;
            Duration = 0;
            Active = false;
        }

        public void Start(double target, double durationSeconds, double delaySeconds, Easing easing)
        {
            Target = target;
            if (durationSeconds <= 0 || Math.Abs(Value - target) < 0.0005)
            {
                Jump(target);
                return;
            }
            From = Value;
            Elapsed = 0;
            Delay = Math.Max(0, delaySeconds);
            Duration = durationSeconds;
            Easing = easing;
            Active = true;
        }

        public bool Step(double dtSeconds)
        {
            if (!Active)
            {
                return false;
            }
            Elapsed += dtSeconds;
            if (Elapsed < Delay)
            {
                return true;
            }
            var t = (Elapsed - Delay) / Duration;
            if (t >= 1.0)
            {
                Jump(Target);
                return false;
            }
            var eased = Easing?.Ease(t) ?? t;
            Value = From + (Target - From) * eased;
            return true;
        }
    }

    private struct CardMotionSlot
    {
        public ScalarSpring X;
        public ScalarSpring Y;
        public ScalarSpring Rotate;
        public ScalarSpring Scale;
        public bool Initialized;

        public bool IsActive => X.Active || Y.Active || Rotate.Active || Scale.Active;

        public void Jump(in FolderCardPose pose)
        {
            X.Jump(pose.X);
            Y.Jump(pose.Y);
            Rotate.Jump(pose.RotateDegrees);
            Scale.Jump(pose.Scale);
            Initialized = true;
        }

        public void Retarget(in FolderCardPose pose, SpringSpec spec, double delaySeconds)
        {
            if (!Initialized)
            {
                Jump(in pose);
                return;
            }
            X.Retarget(pose.X, spec, delaySeconds, 0.08, 0.25);
            Y.Retarget(pose.Y, spec, delaySeconds, 0.08, 0.25);
            Rotate.Retarget(pose.RotateDegrees, spec, delaySeconds, 0.04, 0.15);
            Scale.Retarget(pose.Scale, spec, delaySeconds, 0.0008, 0.003);
        }

        public bool Step(double dtSeconds)
        {
            var a = X.Step(dtSeconds);
            var b = Y.Step(dtSeconds);
            var c = Rotate.Step(dtSeconds);
            var d = Scale.Step(dtSeconds);
            return a || b || c || d;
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

    /// <summary>True while any spring or tween is actively running (inspected by performance tests).</summary>
    internal bool IsMotionActive => _isMotionRunning;

    /// <summary>Current animated flap tilt angle in degrees (0 closed, -34 open).</summary>
    internal double CurrentFlapAngle => _flapRotateX.Value;

    /// <summary>Current animated back plate vertical scale (1 closed, 1.04 open).</summary>
    internal double CurrentBackScaleY => _backScaleY.Value;

    /// <summary>Current animated pose of card <paramref name="index"/>.</summary>
    internal FolderCardPose CurrentCardPose(int index)
    {
        if ((uint)index >= (uint)_cardMotion.Length)
        {
            return default;
        }
        ref readonly var slot = ref _cardMotion[index];
        return new FolderCardPose(slot.X.Value, slot.Y.Value, slot.Rotate.Value, slot.Scale.Value);
    }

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

        // 1. Folder back scaleY & front flap rotateX.
        var targetBackScaleY = isOpen ? FolderStackGeometry.BackOpenScaleY : 1.0;
        var targetFlapAngle = isOpen ? FolderStackGeometry.FlapOpenAngleDegrees : 0.0;
        if (animatePoses)
        {
            _backScaleY.Retarget(targetBackScaleY, s_backSpring, 0, 0.0005, 0.002);
            _flapRotateX.Retarget(targetFlapAngle, isOpen ? s_flapOpenSpring : s_flapCloseSpring, 0, 0.04, 0.15);
        }
        else
        {
            _backScaleY.Jump(targetBackScaleY);
            _flapRotateX.Jump(targetFlapAngle);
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
                SpringSpec spec;
                double delay;
                if (isMorphCard)
                {
                    spec = s_morphSpring;
                    delay = 0;
                }
                else if (trigger == MotionTrigger.Hover)
                {
                    spec = s_hoverSpring;
                    delay = 0;
                }
                else if (isOpen && !hasPreview)
                {
                    spec = s_fanOpenSpring;
                    delay = trigger == MotionTrigger.OpenState
                        ? FolderStackGeometry.StaggerDelaySeconds(i, count, fanningOpen: true)
                        : 0;
                }
                else
                {
                    spec = s_fanCloseSpring;
                    delay = trigger == MotionTrigger.OpenState
                        ? FolderStackGeometry.StaggerDelaySeconds(i, count, fanningOpen: false)
                        : 0;
                }

                _cardMotion[i].Retarget(in pose, spec, delay);
            }
            else
            {
                _cardMotion[i].Jump(in pose);
            }
        }

        // 3. Scrim & preview chrome opacity.
        var targetScrim = hasPreview ? 1.0 : 0.0;
        var targetChrome = hasPreview ? 1.0 : 0.0;
        if (animateFades)
        {
            var isFull = level == ArcMotionLevel.Full;
            var scrimDur = (isFull ? s_scrimDurationFull : s_scrimDurationReduced).TotalSeconds;
            _scrimOpacity.Start(targetScrim, scrimDur, 0, ArcEasings.Standard);

            if (hasPreview)
            {
                _chromeOpacity.Start(
                    targetChrome,
                    (isFull ? s_chromeEnterDuration : s_scrimDurationReduced).TotalSeconds,
                    isFull ? s_chromeEnterDelay.TotalSeconds : 0,
                    ArcEasings.Standard);
            }
            else
            {
                _chromeOpacity.Start(
                    targetChrome,
                    s_chromeExitDuration.TotalSeconds,
                    0,
                    ArcEasings.Exit);
            }
        }
        else
        {
            _scrimOpacity.Jump(targetScrim);
            _chromeOpacity.Jump(targetChrome);
        }

        _motionInitialized = true;

        var anyActive = HasAnyActiveMotion(count);
        if (!anyActive && _returningPreviewIndex >= 0)
        {
            _returningPreviewIndex = -1;
            UpdateCardZIndices();
        }

        ApplyMotionFrame();

        if (anyActive)
        {
            StartMotionLoop();
        }
        else
        {
            StopMotionLoop();
        }
    }

    private bool HasAnyActiveMotion(int count)
    {
        if (_backScaleY.Active || _flapRotateX.Active || _scrimOpacity.Active || _chromeOpacity.Active)
        {
            return true;
        }
        for (var i = 0; i < count; i++)
        {
            if (_cardMotion[i].IsActive)
            {
                return true;
            }
        }
        return false;
    }

    private void StartMotionLoop()
    {
        _isMotionRunning = true;
        _flap?.SetAnimating(true);
        _motionLoop ??= new LiveLoop(this, OnMotionTick)
        {
            // Keep fade tweens running in Reduced mode; full-motion springs already snapped when level != Full.
            MinimumLevel = ArcMotionLevel.Reduced
        };
        _motionLoop.Start();
    }

    private void StopMotionLoop()
    {
        if (_isMotionRunning)
        {
            _isMotionRunning = false;
            _flap?.SetAnimating(false);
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

        if (_backScaleY.Step(dt))
        {
            anyActive = true;
        }
        if (_flapRotateX.Step(dt))
        {
            anyActive = true;
        }
        for (var i = 0; i < count; i++)
        {
            if (_cardMotion[i].Step(dt))
            {
                anyActive = true;
            }
        }
        if (_scrimOpacity.Step(dt))
        {
            anyActive = true;
        }
        if (_chromeOpacity.Step(dt))
        {
            anyActive = true;
        }

        // Drop the returning preview card's ZIndex back to its fan slot once its morph spring finishes.
        if (_returningPreviewIndex >= 0 &&
            (_returningPreviewIndex >= count || !_cardMotion[_returningPreviewIndex].IsActive))
        {
            _returningPreviewIndex = -1;
            UpdateCardZIndices();
        }

        ApplyMotionFrame();

        if (!anyActive)
        {
            _isMotionRunning = false;
            _flap?.SetAnimating(false);
            _scrim?.SetVisualState(_scrimOpacity.Value, animating: false);
            return false;
        }

        return true;
    }

    /// <summary>
    /// Writes every visual transform and opacity in-place with zero allocations and zero layout invalidation.
    /// </summary>
    private void ApplyMotionFrame()
    {
        var stageW = _stageSize.Width > 0 ? _stageSize.Width : FolderStackGeometry.DefaultStageWidth;
        var stageH = _stageSize.Height > 0 ? _stageSize.Height : FolderStackGeometry.DefaultStageHeight;
        var anchorX = stageW * 0.5;
        var anchorY = FolderStackGeometry.AnchorY(stageH);

        if (_back is not null)
        {
            _back.Transform.Matrix = FolderStackGeometry.BackMatrix(
                anchorX,
                anchorY,
                FolderStackGeometry.BackWidth,
                FolderStackGeometry.BackHeight + 12,
                _backScaleY.Value);
        }

        if (_flap is not null)
        {
            var perspective = ReadTokenDouble(FolderStackTokenKind.FlapPerspective, FolderStackGeometry.FlapPerspective);
            _flap.Transform.Matrix = FolderStackGeometry.FlapPerspectiveMatrix(
                anchorX,
                anchorY,
                FolderStackGeometry.FrontWidth,
                FolderStackGeometry.FrontHeight,
                _flapRotateX.Value,
                perspective);
        }

        var count = _fannedItems.Count;
        for (var i = 0; i < count && i < _cardPool.Count; i++)
        {
            ref readonly var slot = ref _cardMotion[i];
            _cardPool[i].Transform.Matrix = FolderStackGeometry.CardMatrix(
                anchorX,
                anchorY,
                slot.X.Value,
                slot.Y.Value,
                slot.Rotate.Value,
                slot.Scale.Value);
        }

        _scrim?.SetVisualState(_scrimOpacity.Value, _isMotionRunning);

        if (_previewChrome is not null)
        {
            var chromeOpacity = _chromeOpacity.Value;
            _previewChrome.Opacity = chromeOpacity;
            var chromeVisible = chromeOpacity > 0.001;
            _previewChrome.IsVisible = chromeVisible;
            if (_closeButton is not null)
            {
                _closeButton.IsHitTestVisible = chromeVisible && _previewIndex >= 0;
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
