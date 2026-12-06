using Avalonia.Media.TextFormatting;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

public partial class GooeyMenu
{
    // Motion constants matching the Arc gooey-menu spec:
    // - Open: bouncy spring (bounce 0.32) with 40 ms stagger from first bubble outward.
    // - Close: critically damped spring (bounce 0) in reverse order so bubbles merge as one liquid pull.
    // - Hover swell +12%, press dip, trigger icon 45 deg spring rotation.
    private const double OpenStaggerSeconds = 0.040;
    private const double CloseStaggerSeconds = 0.025;
    private const double ReducedFadeSeconds = 0.16;
    private const double LabelFadeInSeconds = 0.15;
    private const double LabelFadeOutSeconds = 0.11;
    private const double BubbleHoverScale = 1.12;
    private const double BubblePressScale = 0.91;
    private const double TriggerHoverScale = 1.05;
    private const double TriggerPressScale = 0.93;
    private const double OpenRotationDegrees = 45.0;

    private static readonly SpringSpec s_openTravelSpring = SpringSpec.FromVisual(0.42, 0.32);
    private static readonly SpringSpec s_closeTravelSpring = SpringSpec.FromVisual(0.32, 0.0);
    private static readonly SpringSpec s_bubbleScaleSpring = SpringSpec.FromVisual(0.24, 0.16);
    private static readonly SpringSpec s_triggerScaleSpring = SpringSpec.FromVisual(0.22, 0.12);
    private static readonly SpringSpec s_rotationSpring = SpringSpec.FromVisual(0.34, 0.22);

    private SpringState _triggerScale = new(1.0);
    private SpringState _triggerRotation = new(0.0);
    private bool _reducedFadeActive;

    private struct SpringState
    {
        private const double RestDelta = 0.0008;
        private const double RestSpeed = 0.004;

        public double Value;
        public double Velocity;
        public double Target;
        public double Delay;
        public SpringSpec Spec;

        public SpringState(double initial)
        {
            Value = initial;
            Target = initial;
            Velocity = 0;
            Delay = 0;
            Spec = ArcMotionPresets.Smooth;
        }

        public bool IsMoving =>
            Delay > 0
            || Math.Abs(Value - Target) > RestDelta
            || Math.Abs(Velocity) > RestSpeed;

        public void Jump(double value)
        {
            Value = value;
            Target = value;
            Velocity = 0;
            Delay = 0;
        }

        public void Retarget(double target, SpringSpec spec, double delaySeconds = 0)
        {
            Target = target;
            Spec = spec;
            Delay = Math.Max(0, delaySeconds);
        }

        public bool Step(double dt)
        {
            if (Delay > 0)
            {
                if (dt <= Delay)
                {
                    Delay -= dt;
                    return true;
                }
                dt -= Delay;
                Delay = 0;
            }
            if (Math.Abs(Value - Target) <= RestDelta && Math.Abs(Velocity) <= RestSpeed)
            {
                Value = Target;
                Velocity = 0;
                return false;
            }
            // Closed-form step via Core's SpringSolver: unconditionally stable for any dt and velocity-preserving.
            var (displacement, velocity) = SpringSolver.Evaluate(Spec, Value - Target, Velocity, dt);
            Value = Target + displacement;
            Velocity = velocity;
            if (Math.Abs(displacement) <= RestDelta && Math.Abs(velocity) <= RestSpeed)
            {
                Value = Target;
                Velocity = 0;
                return false;
            }
            return true;
        }
    }

    private sealed class BubbleSlot
    {
        public BubbleSlot(GooeyMenuItem item, int sourceIndex)
        {
            Item = item;
            SourceIndex = sourceIndex;
            Travel = new SpringState(0);
            Scale = new SpringState(1);
        }

        public GooeyMenuItem Item { get; }

        public int SourceIndex { get; set; }

        public SpringState Travel;

        public SpringState Scale;

        public double FadeOpacity { get; set; }

        public double LabelOpacity { get; set; }

        public double TargetLabelOpacity { get; set; }

        public TextLayout? LabelLayout { get; set; }

        public TextLayout? ShortcutLayout { get; set; }

        public void DisposeLayouts()
        {
            LabelLayout?.Dispose();
            LabelLayout = null;
            ShortcutLayout?.Dispose();
            ShortcutLayout = null;
        }
    }

    private void RetargetOpenClose(bool open)
    {
        var level = ArcMotion.GetEffectiveLevel(this);
        if (level == ArcMotionLevel.Off || VisualRoot is null)
        {
            SnapAll(open);
            return;
        }

        if (level == ArcMotionLevel.Reduced)
        {
            // Reduced motion drops liquid travel and metaball bridges: bubbles stay at rest and fade in/out in place.
            _reducedFadeActive = true;
            _triggerScale.Jump(1.0);
            _triggerRotation.Jump(open ? OpenRotationDegrees : 0.0);
            for (var i = 0; i < _slots.Count; i++)
            {
                var slot = _slots[i];
                slot.Scale.Jump(1.0);
                if (open)
                {
                    slot.Travel.Jump(1.0);
                }
                else if (slot.FadeOpacity > 0.001)
                {
                    // Keep bubble at its resting spot while it fades out.
                    slot.Travel.Jump(1.0);
                }
                else
                {
                    slot.Travel.Jump(0.0);
                }
            }
            UpdateLabelTargets();
            MarkGeometryDirty();
            _loop.Start();
            return;
        }

        // Full motion: staggered spring bud-out (bounce 0.32, 40 ms stagger) or reverse-order critically damped merge.
        _reducedFadeActive = false;
        _triggerRotation.Retarget(open ? OpenRotationDegrees : 0.0, s_rotationSpring);
        var count = _slots.Count;
        for (var i = 0; i < count; i++)
        {
            var slot = _slots[i];
            if (open)
            {
                slot.FadeOpacity = 1.0;
                slot.Travel.Retarget(1.0, s_openTravelSpring, delaySeconds: i * OpenStaggerSeconds);
            }
            else
            {
                var reverseOrder = (count - 1) - i;
                slot.Travel.Retarget(0.0, s_closeTravelSpring, delaySeconds: reverseOrder * CloseStaggerSeconds);
            }
        }
        UpdateInteractionSprings();
        UpdateLabelTargets();
        MarkGeometryDirty();
        _loop.Start();
    }

    private void UpdateInteractionSprings()
    {
        var level = ArcMotion.GetEffectiveLevel(this);
        var full = level == ArcMotionLevel.Full;
        var open = IsOpen;

        var triggerTarget = 1.0;
        if (full && IsEffectivelyEnabled)
        {
            if (_pressedTarget == HitTrigger)
            {
                triggerTarget = TriggerPressScale;
            }
            else if (_hoveredTarget == HitTrigger)
            {
                triggerTarget = TriggerHoverScale;
            }
        }

        if (full && VisualRoot is not null)
        {
            _triggerScale.Retarget(triggerTarget, s_triggerScaleSpring);
        }
        else
        {
            _triggerScale.Jump(1.0);
        }

        for (var i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            var targetScale = 1.0;
            if (full && open && slot.Item.IsEnabled && IsEffectivelyEnabled)
            {
                if (_pressedTarget == i)
                {
                    targetScale = BubblePressScale;
                }
                else if (_hoveredTarget == i)
                {
                    targetScale = BubbleHoverScale;
                }
            }

            if (full && VisualRoot is not null)
            {
                slot.Scale.Retarget(targetScale, s_bubbleScaleSpring);
            }
            else
            {
                slot.Scale.Jump(1.0);
            }
        }

        UpdateLabelTargets();

        if (level == ArcMotionLevel.Off || VisualRoot is null)
        {
            for (var i = 0; i < _slots.Count; i++)
            {
                _slots[i].LabelOpacity = _slots[i].TargetLabelOpacity;
            }
            MarkGeometryDirty();
            InvalidateSurface();
            return;
        }

        if (HasPendingMotion())
        {
            _loop.Start();
        }
    }

    private void UpdateLabelTargets()
    {
        var open = IsOpen;
        var vertical = IsVerticalDirection;
        for (var i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            var hasText = !string.IsNullOrWhiteSpace(slot.Item.Label);
            if (!open || !hasText)
            {
                slot.TargetLabelOpacity = 0.0;
            }
            else if (vertical)
            {
                slot.TargetLabelOpacity = 1.0;
            }
            else
            {
                // Horizontal menus show a label above the hovered or keyboard-focused bubble.
                slot.TargetLabelOpacity = (_hoveredTarget == i || _focusedIndex == i) ? 1.0 : 0.0;
            }
        }
    }

    private void OnMotionLevelChanged()
    {
        var level = ArcMotion.GetEffectiveLevel(this);
        if (level == ArcMotionLevel.Off)
        {
            SnapAll(IsOpen);
            return;
        }
        if (level == ArcMotionLevel.Reduced)
        {
            _reducedFadeActive = false;
            _triggerScale.Jump(1.0);
            _triggerRotation.Jump(IsOpen ? OpenRotationDegrees : 0.0);
            for (var i = 0; i < _slots.Count; i++)
            {
                var slot = _slots[i];
                slot.Scale.Jump(1.0);
                slot.Travel.Jump(IsOpen ? 1.0 : 0.0);
                slot.FadeOpacity = IsOpen ? 1.0 : 0.0;
            }
            UpdateLabelTargets();
            for (var i = 0; i < _slots.Count; i++)
            {
                _slots[i].LabelOpacity = _slots[i].TargetLabelOpacity;
            }
            _loop.Stop();
            MarkGeometryDirty();
            _stage?.InvalidateArrange();
            InvalidateSurface();
        }
    }

    private void SnapMotionIfOff()
    {
        if (ArcMotion.GetEffectiveLevel(this) == ArcMotionLevel.Off)
        {
            SnapAll(IsOpen);
        }
    }

    private void SnapAll(bool open)
    {
        _loop.Stop();
        _reducedFadeActive = false;
        _triggerScale.Jump(1.0);
        _triggerRotation.Jump(open ? OpenRotationDegrees : 0.0);
        UpdateLabelTargets();
        for (var i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            slot.Scale.Jump(1.0);
            slot.Travel.Jump(open ? 1.0 : 0.0);
            slot.FadeOpacity = open ? 1.0 : 0.0;
            slot.LabelOpacity = slot.TargetLabelOpacity;
        }
        MarkGeometryDirty();
        _stage?.InvalidateArrange();
        InvalidateSurface();
    }

    private bool HasPendingMotion()
    {
        if (_triggerScale.IsMoving || _triggerRotation.IsMoving)
        {
            return true;
        }
        var targetFade = IsOpen ? 1.0 : 0.0;
        for (var i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            if (slot.Travel.IsMoving
                || slot.Scale.IsMoving
                || Math.Abs(slot.LabelOpacity - slot.TargetLabelOpacity) > 0.001
                || (_reducedFadeActive && Math.Abs(slot.FadeOpacity - targetFade) > 0.001))
            {
                return true;
            }
        }
        return false;
    }

    private bool StepMotion(double dt)
    {
        if (dt <= 0 || !double.IsFinite(dt))
        {
            return HasPendingMotion();
        }

        // Clamp huge frame gaps (e.g. tab resume) while preserving large single-step advances cleanly for closed-form springs.
        var level = ArcMotion.GetEffectiveLevel(this);
        if (level == ArcMotionLevel.Off)
        {
            SnapAll(IsOpen);
            return false;
        }

        var open = IsOpen;
        var moving = false;
        var geometryChanged = false;

        if (level == ArcMotionLevel.Reduced)
        {
            var fadeStep = dt / ReducedFadeSeconds;
            var targetFade = open ? 1.0 : 0.0;
            for (var i = 0; i < _slots.Count; i++)
            {
                var slot = _slots[i];
                if (slot.FadeOpacity != targetFade)
                {
                    slot.FadeOpacity = targetFade > slot.FadeOpacity
                        ? Math.Min(targetFade, slot.FadeOpacity + fadeStep)
                        : Math.Max(targetFade, slot.FadeOpacity - fadeStep);
                    if (slot.FadeOpacity != targetFade)
                    {
                        moving = true;
                    }
                    else if (!open)
                    {
                        slot.Travel.Jump(0.0);
                    }
                    geometryChanged = true;
                }
                if (StepLabelOpacity(slot, dt, allowFadeIn: true))
                {
                    moving = true;
                }
            }
            if (!moving)
            {
                _reducedFadeActive = false;
                if (!open)
                {
                    _stage?.InvalidateArrange();
                }
            }
            if (geometryChanged)
            {
                MarkGeometryDirty();
            }
            InvalidateSurface();
            return moving;
        }

        // Full motion: step all closed-form springs and label fades with zero heap allocations.
        if (_triggerScale.IsMoving)
        {
            moving |= _triggerScale.Step(dt);
            geometryChanged = true;
        }
        if (_triggerRotation.IsMoving)
        {
            moving |= _triggerRotation.Step(dt);
        }

        for (var i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            if (slot.Travel.IsMoving)
            {
                moving |= slot.Travel.Step(dt);
                geometryChanged = true;
            }
            if (slot.Scale.IsMoving)
            {
                moving |= slot.Scale.Step(dt);
                geometryChanged = true;
            }
            slot.FadeOpacity = slot.Travel.Value > 0.005 || open ? 1.0 : 0.0;
            var emergedForLabel = !IsVerticalDirection || slot.Travel.Value >= 0.35;
            if (StepLabelOpacity(slot, dt, allowFadeIn: emergedForLabel))
            {
                moving = true;
            }
        }

        if (geometryChanged)
        {
            MarkGeometryDirty();
        }
        if (!moving && !open)
        {
            _stage?.InvalidateArrange();
        }
        InvalidateSurface();
        return moving;
    }

    private static bool StepLabelOpacity(BubbleSlot slot, double dt, bool allowFadeIn)
    {
        var target = slot.TargetLabelOpacity;
        if (target > slot.LabelOpacity)
        {
            if (!allowFadeIn)
            {
                return true;
            }
            slot.LabelOpacity = Math.Min(target, slot.LabelOpacity + dt / LabelFadeInSeconds);
            return slot.LabelOpacity < target;
        }
        if (target < slot.LabelOpacity)
        {
            slot.LabelOpacity = Math.Max(target, slot.LabelOpacity - dt / LabelFadeOutSeconds);
            return slot.LabelOpacity > target;
        }
        return false;
    }
}
