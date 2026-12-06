using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace TKCode.Arc;

public partial class LensRange
{
    /// <summary>Half-width of each thumb's 44px pointer hit target.</summary>
    internal const double ThumbHitHalfWidth = 22.0;

    /// <summary>Fraction of <see cref="MagnetRadius"/> a held thumb bends visually before breaking free.</summary>
    internal const double DetentVisualTravel = 0.35;

    /// <summary>Power curve exponent for magnetic detent linger resistance.</summary>
    internal const double DetentPower = 2.8;

    private const double StackedPickDistance = 2.0;
    private const double LimitBumpVelocity = 160.0;

    private IPointer? _dragPointer;
    private bool _dragActive;
    private int _dragIndex = -1;
    private double _dragGrab;
    private double _dragStartX;
    private int _hoveredThumb = -1;
    private readonly bool[] _thumbFocused = new bool[2];
    private readonly int[] _heldPreset = [-1, -1];

    internal int HeldPresetIndex(int thumbIndex) => _heldPreset[thumbIndex];

    internal bool IsPresetHeld(int resolvedIndex)
        => resolvedIndex >= 0 && (_heldPreset[0] == resolvedIndex || _heldPreset[1] == resolvedIndex);

    private int NearestThumb(double position)
    {
        var p0 = ToPosition(_values[0]);
        var p1 = ToPosition(_values[1]);
        var d0 = Math.Abs(position - p0);
        var d1 = Math.Abs(position - p1);
        if (Math.Abs(d0 - d1) < 1e-9)
        {
            return position <= p0 ? 0 : 1;
        }
        return d0 < d1 ? 0 : 1;
    }

    private bool IsOverThumb(LensRangeSurface surface, int index, Point point)
    {
        if (point.Y < surface.BubbleLaneHeight - 6.0 || point.Y > surface.ScaleBottomY + 12.0)
        {
            return false;
        }
        var thumbX = surface.ToPixel(_thumbPos[index].Value);
        return Math.Abs(point.X - thumbX) <= ThumbHitHalfWidth;
    }

    private int GrabbedThumb(LensRangeSurface surface, Point point)
    {
        var other = 1 - _lastActive;
        if (IsOverThumb(surface, _lastActive, point))
        {
            return _lastActive;
        }
        if (IsOverThumb(surface, other, point))
        {
            return other;
        }
        return -1;
    }

    private void FocusThumbFromPointer(int index)
    {
        if (_surface is { } surface && index >= 0 && index < surface.Thumbs.Count)
        {
            var thumb = surface.Thumbs[index];
            if (!thumb.IsFocused)
            {
                thumb.Focus(NavigationMethod.Pointer);
            }
        }
    }

    private int FindMagneticPreset(LensRangeSurface surface, double clampedPx, double lowValue, double highValue)
    {
        var radius = MagnetRadius;
        if (radius <= 0.0 || !double.IsFinite(radius) || _resolvedPresets.Count == 0)
        {
            return -1;
        }
        var best = -1;
        var bestDist = radius + 1.0;
        for (var i = 0; i < _resolvedPresets.Count; i++)
        {
            var value = _resolvedPresets[i].Value;
            if (value < lowValue || value > highValue)
            {
                continue;
            }
            var presetPx = surface.ToPixel(ToPosition(value));
            var dist = Math.Abs(clampedPx - presetPx);
            if (dist <= radius && dist < bestDist)
            {
                best = i;
                bestDist = dist;
            }
        }
        return best;
    }

    internal void OnSurfacePointerPressed(LensRangeSurface surface, PointerPressedEventArgs e)
    {
        if (!IsEffectivelyEnabled || !e.Pointer.IsPrimary || !e.GetCurrentPoint(surface).Properties.IsLeftButtonPressed)
        {
            return;
        }
        var point = e.GetPosition(surface);
        if (point.Y > surface.ScaleBottomY + 14.0)
        {
            return;
        }
        var at = surface.ToPosition(point.X);
        var grabbed = GrabbedThumb(surface, point);
        e.Pointer.Capture(surface);
        e.Handled = true;
        _dragActive = true;
        _dragPointer = e.Pointer;
        _dragIndex = -1;
        _dragGrab = 0.0;
        _dragStartX = point.X;

        if (grabbed >= 0 && _values[1] - _values[0] <= Gap)
        {
            // Stacked thumbs wait for the first horizontal movement to determine which thumb the user intends to move.
            FocusThumbFromPointer(grabbed);
            return;
        }
        var index = grabbed >= 0 ? grabbed : NearestThumb(at);
        BeginDrag(surface, index, at, pressOnScale: grabbed < 0);
    }

    private void BeginDrag(LensRangeSurface surface, int index, double at, bool pressOnScale)
    {
        _dragIndex = index;
        var from = _thumbPos[index].Value;
        _dragGrab = pressOnScale ? 0.0 : at - from;
        _lastActive = index;
        FocusThumbFromPointer(index);
        PseudoClasses.Set(DraggingPseudoClass, true);
        UpdateThumbMetadata();
        if (pressOnScale)
        {
            _thumbGliding[index] = CanAnimate;
            FollowDrag(surface, at, isInitialScalePress: true);
        }
        else
        {
            _thumbGliding[index] = false;
            KickMotion();
        }
    }

    private void FollowDrag(LensRangeSurface surface, double at, bool isInitialScalePress = false)
    {
        var index = _dragIndex;
        if (index < 0)
        {
            return;
        }
        var rawPos = at - _dragGrab;
        var lowVal = LowOf(index);
        var highVal = HighOf(index);
        var lowPos = ToPosition(lowVal);
        var highPos = ToPosition(highVal);
        var clampedPos = Math.Clamp(rawPos, Math.Min(lowPos, highPos), Math.Max(lowPos, highPos));
        var clampedPx = surface.ToPixel(clampedPos);
        var presetIdx = FindMagneticPreset(surface, clampedPx, lowVal, highVal);

        if (presetIdx >= 0)
        {
            var presetVal = _resolvedPresets[presetIdx].Value;
            var presetPos = ToPosition(presetVal);
            var presetPx = surface.ToPixel(presetPos);
            var distPx = clampedPx - presetPx;
            double visualPos;
            if (CanAnimate)
            {
                var radius = Math.Max(1.0, MagnetRadius);
                var u = Math.Clamp(Math.Abs(distPx) / radius, 0.0, 1.0);
                var visualPx = presetPx + Math.Sign(distPx) * radius * DetentVisualTravel * Math.Pow(u, DetentPower);
                visualPos = surface.ToPosition(visualPx);
            }
            else
            {
                visualPos = presetPos;
            }

            var newlyCaught = _heldPreset[index] != presetIdx;
            _heldPreset[index] = presetIdx;
            if (newlyCaught)
            {
                PulsePreset(presetIdx);
                if (CanAnimate)
                {
                    _thumbGliding[index] = true;
                }
            }

            if ((_thumbGliding[index] || isInitialScalePress) && CanAnimate)
            {
                _thumbPos[index].Target = visualPos;
            }
            else
            {
                _thumbPos[index].Jump(visualPos);
                _thumbGliding[index] = false;
            }
            _bubblePos[index].Target = _thumbPos[index].Value;
            CommitThumb(index, presetVal);
        }
        else
        {
            var brokeFree = _heldPreset[index] >= 0;
            _heldPreset[index] = -1;
            if (brokeFree && CanAnimate)
            {
                _thumbGliding[index] = true;
            }
            if ((_thumbGliding[index] || isInitialScalePress) && CanAnimate)
            {
                _thumbPos[index].Target = clampedPos;
            }
            else
            {
                _thumbPos[index].Jump(clampedPos);
                _thumbGliding[index] = false;
            }
            _bubblePos[index].Target = _thumbPos[index].Value;
            CommitThumb(index, Settle(index, ValueAt(clampedPos)));
        }

        EvaluateFusionTarget(instant: !CanAnimate);
        KickMotion();
    }

    internal void OnSurfacePointerMoved(LensRangeSurface surface, PointerEventArgs e)
    {
        var point = e.GetPosition(surface);
        if (_dragActive && e.Pointer == _dragPointer)
        {
            var at = surface.ToPosition(point.X);
            if (_dragIndex < 0)
            {
                var dx = point.X - _dragStartX;
                if (Math.Abs(dx) < StackedPickDistance)
                {
                    return;
                }
                var chosen = dx < 0.0 ? 0 : 1;
                var startAt = surface.ToPosition(_dragStartX);
                BeginDrag(surface, chosen, startAt, pressOnScale: false);
            }
            FollowDrag(surface, at);
            return;
        }

        if (!IsEffectivelyEnabled || e.Pointer.Type == PointerType.Touch)
        {
            if (_hoveredThumb != -1)
            {
                _hoveredThumb = -1;
                KickMotion();
            }
            return;
        }

        var hovered = GrabbedThumb(surface, point);
        if (hovered != _hoveredThumb)
        {
            _hoveredThumb = hovered;
            KickMotion();
        }
    }

    internal void OnSurfacePointerReleased(LensRangeSurface surface, PointerReleasedEventArgs e)
    {
        if (!_dragActive || e.Pointer != _dragPointer)
        {
            return;
        }
        EndDrag(surface, e.GetPosition(surface));
        e.Pointer.Capture(null);
    }

    internal void OnSurfacePointerCaptureLost(LensRangeSurface surface)
    {
        if (_dragActive)
        {
            EndDrag(surface, null);
        }
    }

    internal void OnSurfacePointerExited()
    {
        if (_hoveredThumb != -1)
        {
            _hoveredThumb = -1;
            KickMotion();
        }
    }

    private void EndDrag(LensRangeSurface surface, Point? releasePoint)
    {
        _dragActive = false;
        _dragPointer = null;
        var index = _dragIndex;
        _dragIndex = -1;
        PseudoClasses.Set(DraggingPseudoClass, false);

        if (releasePoint is { } pt && IsEffectivelyEnabled)
        {
            _hoveredThumb = GrabbedThumb(surface, pt);
        }
        else
        {
            _hoveredThumb = -1;
        }

        if (index < 0)
        {
            KickMotion();
            return;
        }

        _heldPreset[index] = -1;
        var finalPos = ToPosition(_values[index]);
        _thumbPos[index].Target = finalPos;
        _thumbGliding[index] = CanAnimate;
        if (!CanAnimate)
        {
            _thumbPos[index].Jump(finalPos);
            _bubblePos[index].Jump(finalPos);
        }
        else
        {
            _bubblePos[index].Target = _thumbPos[index].Value;
        }
        EvaluateFusionTarget(instant: !CanAnimate);
        KickMotion();
        RaiseCommitted();
    }

    internal void OnThumbFocusChanged(int index, bool focused)
    {
        if (index < 0 || index >= 2)
        {
            return;
        }
        if (_thumbFocused[index] != focused)
        {
            _thumbFocused[index] = focused;
            KickMotion();
        }
    }

    internal void ActivatePreset(int resolvedIndex)
    {
        if (!IsEffectivelyEnabled || resolvedIndex < 0 || resolvedIndex >= _resolvedPresets.Count)
        {
            return;
        }
        var targetValue = Math.Clamp(_resolvedPresets[resolvedIndex].Value, EffectiveMin, EffectiveMax);
        var d0 = Math.Abs(targetValue - _values[0]);
        var d1 = Math.Abs(targetValue - _values[1]);
        int index;
        if (d0 < d1)
        {
            index = targetValue <= HighOf(0) ? 0 : (targetValue >= LowOf(1) ? 1 : 0);
        }
        else if (d1 < d0)
        {
            index = targetValue >= LowOf(1) ? 1 : (targetValue <= HighOf(0) ? 0 : 1);
        }
        else
        {
            index = targetValue <= _values[0] ? 0 : 1;
        }

        var low = LowOf(index);
        var high = HighOf(index);
        var clampedTarget = high < low ? low : Math.Clamp(targetValue, low, high);
        _lastActive = index;
        UpdateThumbMetadata();
        PulsePreset(resolvedIndex);

        if (!CommitThumb(index, clampedTarget))
        {
            return;
        }
        var targetPos = ToPosition(clampedTarget);
        _thumbPos[index].Target = targetPos;
        _thumbGliding[index] = CanAnimate;
        if (!CanAnimate)
        {
            _thumbPos[index].Jump(targetPos);
            _bubblePos[index].Jump(targetPos);
        }
        EvaluateFusionTarget(instant: !CanAnimate);
        KickMotion();
        RaiseCommitted();
    }

    internal void SetThumbValueFromAutomation(int index, double value)
    {
        if (!IsEffectivelyEnabled || index < 0 || index >= 2 || !double.IsFinite(value))
        {
            return;
        }
        var next = Settle(index, value);
        _lastActive = index;
        UpdateThumbMetadata();
        if (!CommitThumb(index, next))
        {
            return;
        }
        var targetPos = ToPosition(next);
        _thumbPos[index].Target = targetPos;
        _thumbGliding[index] = CanAnimate;
        if (!CanAnimate)
        {
            _thumbPos[index].Jump(targetPos);
            _bubblePos[index].Jump(targetPos);
        }
        EvaluateFusionTarget(instant: !CanAnimate);
        KickMotion();
        RaiseCommitted();
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Handled || e.Source is not LensRangeThumb thumb || !IsEffectivelyEnabled)
        {
            base.OnKeyDown(e);
            return;
        }
        var index = thumb.Index;
        var now = _values[index];
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var step = EffectiveStep;
        var large = EffectiveLargeStep;
        double wanted;
        switch (e.Key)
        {
            case Key.Right or Key.Up:
                wanted = now + (shift ? large : step);
                break;
            case Key.Left or Key.Down:
                wanted = now - (shift ? large : step);
                break;
            case Key.PageUp:
                wanted = now + large;
                break;
            case Key.PageDown:
                wanted = now - large;
                break;
            case Key.Home:
                wanted = LowOf(index);
                break;
            case Key.End:
                wanted = HighOf(index);
                break;
            default:
                base.OnKeyDown(e);
                return;
        }

        e.Handled = true;
        _lastActive = index;
        thumb.ShowRing = true;
        UpdateThumbMetadata();
        var next = Settle(index, wanted);
        if (next == now)
        {
            var toward = Math.Sign(wanted - now);
            if (toward != 0 && CanAnimate)
            {
                _thumbPos[index].Velocity += toward * LimitBumpVelocity;
                _thumbGliding[index] = true;
                KickMotion();
            }
            return;
        }
        CommitThumb(index, next);
        var targetPos = ToPosition(next);
        _thumbPos[index].Target = targetPos;
        _thumbGliding[index] = CanAnimate;
        if (!CanAnimate)
        {
            _thumbPos[index].Jump(targetPos);
            _bubblePos[index].Jump(targetPos);
        }
        EvaluateFusionTarget(instant: !CanAnimate);
        KickMotion();
        RaiseCommitted();
    }
}
