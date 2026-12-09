using Avalonia;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace TKCode.Arc;

internal sealed partial class ServerRackStage
{
    private static readonly Cursor s_handCursor = new(StandardCursorType.Hand);
    private static readonly Cursor s_dragCursor = new(StandardCursorType.SizeNorthSouth);

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pos = e.GetPosition(this);

        // Specular light follows non-touch pointer across the stage
        if (e.Pointer.Type != PointerType.Touch && Bounds.Width > 0)
        {
            _pointerX = ServerRackMath.Clamp(pos.X / Bounds.Width);
            _pointerIn = true;
            EnsureLoop();
        }

        // Active drawer drag (1:1 with rubber-band beyond stops)
        if (_drag is not null && ReferenceEquals(_drag.Pointer, e.Pointer))
        {
            if (_states.TryGetValue(_drag.UnitId, out var st))
            {
                var dy = pos.Y - _drag.StartY;
                if (!_drag.Moved)
                {
                    if (Math.Abs(dy) < 4.0)
                    {
                        return;
                    }
                    _drag.Moved = true;
                    _drag.StartY = pos.Y;
                    _drag.StartS = st.S;
                    _drag.LastY = pos.Y;
                    _drag.LastClock = _clock;
                    st.IsDragging = true;
                    st.V = 0;
                    st.PressTarget = 0;
                    _dragging = true;
                    _interacted = true;
                    Cursor = s_dragCursor;
                    EnsureLoop();
                    return;
                }

                var lid = Math.Max(1.0, _lidDepth);
                var raw = _drag.StartS + (pos.Y - _drag.StartY) / lid;
                st.S = raw > 1.0
                    ? 1.0 + ServerRackMath.RubberBand((raw - 1.0) * lid, 64.0) / lid
                    : raw < 0.0
                        ? -ServerRackMath.RubberBand(-raw * lid, 8.0) / lid
                        : raw;

                var elapsed = _clock - _drag.LastClock;
                if (elapsed > 0.0005)
                {
                    var instV = (pos.Y - _drag.LastY) / elapsed;
                    _drag.Velocity = 0.55 * _drag.Velocity + 0.45 * instV;
                    _drag.LastY = pos.Y;
                    _drag.LastClock = _clock;
                }
                InvalidateVisual();
            }
            return;
        }

        // Update hover states for units, power buttons and lid cycle buttons
        UpdateHoverStates(pos, e.Pointer.Type == PointerType.Mouse);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _pointerIn = false;
        ClearHoverStates();
        EnsureLoop();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var props = e.GetCurrentPoint(this).Properties;
        if (!props.IsLeftButtonPressed || _drag is not null)
        {
            return;
        }

        var pos = e.GetPosition(this);
        var hit = HitTestInteractive(pos);
        if (hit is null)
        {
            return;
        }

        var (st, region) = hit.Value;

        if (region == HitRegion.PowerButton)
        {
            st.PowerPressed = true;
            if (_targets.TryGetValue(st.Id, out var pair))
            {
                pair.Power.Focus(NavigationMethod.Pointer);
            }
            StartPowerCycle(st.Id);
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        if (region == HitRegion.LidCycleButton)
        {
            st.CyclePressed = true;
            if (_targets.TryGetValue(st.Id, out var pair))
            {
                pair.Cycle.Focus(NavigationMethod.Pointer);
            }
            StartPowerCycle(st.Id);
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        // Unit faceplate or open lid: begin potential drag (or click on release if < 4px movement on faceplate)
        var fromFace = region == HitRegion.UnitFace;
        _drag = new DragSession
        {
            UnitId = st.Id,
            Pointer = e.Pointer,
            StartY = pos.Y,
            StartS = st.S,
            LastY = pos.Y,
            LastClock = _clock,
            Velocity = 0.0,
            Moved = false,
            FromFace = fromFace
        };
        if (fromFace)
        {
            st.PressTarget = 1.0;
        }
        e.Pointer.Capture(this);
        e.Handled = true;
        EnsureLoop();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        for (var i = 0; i < _ordered.Count; i++)
        {
            _ordered[i].PowerPressed = false;
            _ordered[i].CyclePressed = false;
        }
        FinishDrag(e.Pointer, cancelled: false);
        EnsureLoop();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        FinishDrag(e.Pointer, cancelled: true);
    }

    private void FinishDrag(IPointer pointer, bool cancelled)
    {
        if (_drag is null || !ReferenceEquals(_drag.Pointer, pointer))
        {
            return;
        }

        var session = _drag;
        _drag = null;
        if (ReferenceEquals(pointer.Captured, this))
        {
            pointer.Capture(null);
        }

        if (!_states.TryGetValue(session.UnitId, out var st))
        {
            _dragging = false;
            Cursor = Cursor.Default;
            return;
        }

        st.PressTarget = 0.0;
        if (!session.Moved)
        {
            // Tap / click toggles the drawer (when originating on faceplate)
            if (!cancelled && session.FromFace && _clock >= _suppressClickUntil)
            {
                if (_targets.TryGetValue(st.Id, out var pair))
                {
                    pair.Unit.Focus(NavigationMethod.Pointer);
                }
                var next = string.Equals(_openTarget, st.Id, StringComparison.Ordinal) ? null : st.Id;
                _owner.RequestOpenUnit(next);
            }
            EnsureLoop();
            return;
        }

        if (session.FromFace)
        {
            _suppressClickUntil = _clock + 0.12;
        }
        st.IsDragging = false;
        _dragging = false;
        Cursor = Cursor.Default;

        var lid = Math.Max(1.0, _lidDepth);
        var stale = (_clock - session.LastClock) > 0.09;
        var overshot = st.S > 1.0 || st.S < 0.0;
        st.V = stale
            ? 0.0
            : ServerRackMath.Clamp(session.Velocity / lid, -9.0, 9.0) * (overshot ? 0.4 : 1.0);

        var projected = st.S + 0.16 * st.V;
        var shouldOpen = Math.Abs(st.V) > 1.4 ? st.V > 0.0 : projected > 0.5;
        if (shouldOpen)
        {
            _owner.RequestOpenUnit(st.Id);
        }
        else if (string.Equals(_openTarget, st.Id, StringComparison.Ordinal))
        {
            _owner.RequestOpenUnit(null);
        }
        EnsureLoop();
    }

    private enum HitRegion
    {
        UnitFace,
        UnitLid,
        PowerButton,
        LidCycleButton
    }

    private void UpdateHoverStates(Point pos, bool isMouse)
    {
        var hit = HitTestInteractive(pos);
        var changed = false;

        for (var i = 0; i < _ordered.Count; i++)
        {
            var st = _ordered[i];
            var isHitUnit = hit is not null && ReferenceEquals(hit.Value.State, st);
            var nextHover = isMouse && isHitUnit && hit!.Value.Region == HitRegion.UnitFace ? 1.0 : 0.0;
            var nextPow = isMouse && isHitUnit && hit!.Value.Region == HitRegion.PowerButton;
            var nextCyc = isMouse && isHitUnit && hit!.Value.Region == HitRegion.LidCycleButton;

            if (Math.Abs(st.HoverTarget - nextHover) > 0.01)
            {
                st.HoverTarget = nextHover;
                changed = true;
            }
            if (st.PowerHovered != nextPow)
            {
                st.PowerHovered = nextPow;
                changed = true;
            }
            if (st.CycleHovered != nextCyc)
            {
                st.CycleHovered = nextCyc;
                changed = true;
            }
        }

        if (hit is { Region: HitRegion.PowerButton or HitRegion.LidCycleButton } h)
        {
            Cursor = h.State.Status == ServerRackUnitStatus.Restarting
                ? Cursor.Default
                : s_handCursor;
        }
        else if (hit is not null)
        {
            Cursor = s_handCursor;
        }
        else
        {
            Cursor = Cursor.Default;
        }

        if (changed)
        {
            EnsureLoop();
            InvalidateVisual();
        }
    }

    private void ClearHoverStates()
    {
        for (var i = 0; i < _ordered.Count; i++)
        {
            _ordered[i].HoverTarget = 0.0;
            _ordered[i].PowerHovered = false;
            _ordered[i].CycleHovered = false;
        }
        if (!_dragging)
        {
            Cursor = Cursor.Default;
        }
        InvalidateVisual();
    }

    private (ServerRackUnitState State, HitRegion Region)? HitTestInteractive(Point pos)
    {
        var camY = _cam + _bump;

        // Check in reverse z-order: z=3 (open drawer) first, then z=2, then z=1
        for (var layer = 3; layer >= 1; layer--)
        {
            for (var i = _ordered.Count - 1; i >= 0; i--)
            {
                var st = _ordered[i];
                if (GetUnitZLayer(st) != layer)
                {
                    continue;
                }

                var faceRect = GetUnitFaceRect(st, camY);

                // 1. Faceplate power button (with generous 8px hit expansion matching CSS ::before inset:-8px)
                var powRect = GetPowerButtonRect(st, faceRect).Inflate(8.0);
                if (powRect.Contains(pos))
                {
                    return (st, HitRegion.PowerButton);
                }

                // 2. Faceplate body
                if (faceRect.Contains(pos))
                {
                    return (st, HitRegion.UnitFace);
                }

                // 3. Open lid & its Power cycle button
                if (st.S > 0.05)
                {
                    var u = ServerRackMath.Clamp(st.S, 0.0, 1.4);
                    var dy = st.S * _lidDepth + 2.2 * st.Hover * (1.0 - 0.6 * u) + 2.0 * st.Pop;
                    var slotTop = _wellTop + st.Top + camY;
                    var lidVisibleRect = new Rect(
                        _wellLeft + _earWidth,
                        slotTop,
                        Math.Max(0, _wellWidth - 2.0 * _earWidth),
                        Math.Max(0, dy));

                    if (lidVisibleRect.Contains(pos))
                    {
                        var cycleRect = GetLidCycleButtonRect(st, camY).Inflate(new Thickness(4, 8));
                        if (cycleRect.Contains(pos))
                        {
                            return (st, HitRegion.LidCycleButton);
                        }
                        return (st, HitRegion.UnitLid);
                    }
                }
            }
        }
        return null;
    }

    internal void OnTargetFocusChanged(ServerRackFocusTarget target, bool focused)
    {
        if (focused)
        {
            _focusedTarget = target;
            _focusedVisible = target.Classes.Contains(":focus-visible");
        }
        else if (ReferenceEquals(_focusedTarget, target))
        {
            _focusedTarget = null;
            _focusedVisible = false;
        }

        if (target.Kind == ServerRackTargetKind.Unit && _states.TryGetValue(target.UnitId, out var st))
        {
            st.FocusTarget = focused && _focusedVisible ? 1.0 : 0.0;
            EnsureLoop();
        }
        InvalidateVisual();
    }

    internal void OnTargetKeyDown(ServerRackFocusTarget target, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_openTarget is not null)
            {
                var prev = _openTarget;
                _owner.RequestOpenUnit(null);
                if (_targets.TryGetValue(prev, out var pair))
                {
                    pair.Unit.Focus(NavigationMethod.Tab);
                }
                e.Handled = true;
            }
            return;
        }

        if (e.Key is Key.Enter or Key.Space)
        {
            if (target.Kind == ServerRackTargetKind.Unit)
            {
                var next = string.Equals(_openTarget, target.UnitId, StringComparison.Ordinal) ? null : target.UnitId;
                _owner.RequestOpenUnit(next);
                e.Handled = true;
            }
            else
            {
                StartPowerCycle(target.UnitId);
                e.Handled = true;
            }
            return;
        }

        if (target.Kind == ServerRackTargetKind.Unit && _ordered.Count > 0)
        {
            var idx = -1;
            for (var i = 0; i < _ordered.Count; i++)
            {
                if (string.Equals(_ordered[i].Id, target.UnitId, StringComparison.Ordinal))
                {
                    idx = i;
                    break;
                }
            }
            if (idx < 0)
            {
                return;
            }

            var nextIdx = e.Key switch
            {
                Key.Down => Math.Min(_ordered.Count - 1, idx + 1),
                Key.Up => Math.Max(0, idx - 1),
                Key.Home => 0,
                Key.End => _ordered.Count - 1,
                _ => -1
            };
            if (nextIdx >= 0 && _targets.TryGetValue(_ordered[nextIdx].Id, out var nextPair))
            {
                nextPair.Unit.Focus(NavigationMethod.Directional);
                e.Handled = true;
            }
        }
    }
}
