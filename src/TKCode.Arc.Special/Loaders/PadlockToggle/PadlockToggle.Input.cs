using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using TKCode.Arc.Gestures;

namespace TKCode.Arc;

// Pointer drag (via Core DragTracker), click/tap, hover light-streak tracking, focus and keyboard interactions.
public partial class PadlockToggle
{
    private const double LatchCatchTravel = 0.28;
    private const double PullReleaseThreshold = 0.62;

    private DragTracker? _drag;
    private double _grabStartTravel = 1.0;
    private double _grabStartSwivel = OpenSwivelAngle;
    private bool _grabStartLocked;
    private bool _grabCommitted;
    private bool _readOnlyPress;
    private bool _spaceHeld;

    private double TravelPixels => Math.Max(26, _lockW * 0.30);

    private void InitInput()
    {
        _drag = new DragTracker(this, new DragOptions
        {
            Axis = DragAxis.Both,
            Threshold = 4,
            RejectCrossAxis = false,
            CapturePointer = true,
            LeftButtonOnly = true
        });
        _drag.CanBegin = _ => IsEffectivelyEnabled;
        _drag.Pressed += OnDragPressed;
        _drag.Starting += OnDragStarting;
        _drag.Started += OnDragStarted;
        _drag.Moved += OnDragMoved;
        _drag.Completed += OnDragCompleted;
        _drag.Released += OnDragReleased;
        _drag.Cancelled += OnDragCancelled;
    }

    private void CancelInteraction()
    {
        _drag?.Cancel();
        _grabCommitted = false;
        _readOnlyPress = false;
        _spaceHeld = false;
        PseudoClasses.Set(DraggingPseudoClass, false);
        PseudoClasses.Set(PressedPseudoClass, false);
        SetPressTarget(0.0);
    }

    private void OnDragPressed(object? sender, DragGestureEventArgs e)
    {
        Focus(NavigationMethod.Pointer);
        _readOnlyPress = IsReadOnly;
        if (_readOnlyPress)
        {
            PlayRattle();
            return;
        }
        _grabStartTravel = _shackleTravel;
        _grabStartSwivel = _swivel;
        _grabStartLocked = IsLocked;
        _grabCommitted = false;
        PseudoClasses.Set(PressedPseudoClass, true);
        SetPressTarget(1.0);
    }

    private void OnDragStarting(object? sender, DragGestureEventArgs e)
    {
        if (_readOnlyPress || !AcceptsUserInput)
        {
            e.Cancel = true;
        }
    }

    private void OnDragStarted(object? sender, DragGestureEventArgs e)
    {
        PseudoClasses.Set(DraggingPseudoClass, true);
        SetPressTarget(0.0);
        BeginDragMotion();
    }

    private void OnDragMoved(object? sender, DragGestureEventArgs e)
    {
        if (_grabCommitted || !AcceptsUserInput)
        {
            return;
        }

        var travelPx = TravelPixels;
        var dy = e.Offset.Y;

        if (!_grabStartLocked)
        {
            // Pushing an open shackle down: pulls swivel into alignment, rests on the body shoulder until lined up,
            // then drops into the socket and catches the latch.
            var pushFrac = Math.Clamp(dy / travelPx, -0.35, 1.45);
            var swivelFrac = Math.Clamp(pushFrac * 1.45, 0, 1);
            var targetSwivel = _grabStartSwivel * (1 - swivelFrac);
            var rawTravel = _grabStartTravel - (dy / travelPx);

            double targetTravel;
            if (rawTravel > 1.0)
            {
                targetTravel = 1.0 + RubberBand.Apply(rawTravel - 1.0, 0.14, 0.45);
            }
            else if (IsFullMotion && Math.Abs(_swivel) > AlignmentAngle && rawTravel < RestOnBodyTravel)
            {
                targetTravel = RestOnBodyTravel - RubberBand.Apply(RestOnBodyTravel - rawTravel, 0.05, 0.4);
            }
            else
            {
                targetTravel = Math.Clamp(rawTravel, 0.0, 1.0);
            }

            UpdateDragMotion(targetTravel, targetSwivel);

            var caughtFull = IsFullMotion
                             && Math.Abs(_swivel) <= AlignmentAngle
                             && _shackleTravel <= LatchCatchTravel
                             && rawTravel <= 0.34;
            var caughtInstant = !IsFullMotion && dy >= travelPx * 0.56;
            if (caughtFull || caughtInstant)
            {
                _grabCommitted = true;
                var travelVel = -e.Velocity.Y / travelPx;
                PseudoClasses.Set(DraggingPseudoClass, false);
                PseudoClasses.Set(PressedPseudoClass, false);
                EndDragMotion(commit: true, targetLocked: true, travelVel: Math.Min(travelVel, -3.2));
            }
        }
        else
        {
            // Pulling a locked shackle up: gives slightly against the latch with rubber-band tension, then pops free.
            var pull = -dy / travelPx;
            var targetTravel = pull > 0 ? RubberBand.Apply(pull, 0.24, 0.55) : 0.0;
            UpdateDragMotion(targetTravel, 0.0);

            if (pull >= PullReleaseThreshold)
            {
                _grabCommitted = true;
                var travelVel = -e.Velocity.Y / travelPx;
                PseudoClasses.Set(DraggingPseudoClass, false);
                PseudoClasses.Set(PressedPseudoClass, false);
                EndDragMotion(commit: true, targetLocked: false, travelVel: Math.Max(travelVel, 6.2));
            }
        }
    }

    private void OnDragCompleted(object? sender, DragGestureEventArgs e)
    {
        PseudoClasses.Set(DraggingPseudoClass, false);
        PseudoClasses.Set(PressedPseudoClass, false);
        SetPressTarget(0.0);

        if (_grabCommitted || _readOnlyPress || !AcceptsUserInput)
        {
            _readOnlyPress = false;
            return;
        }

        var travelPx = TravelPixels;
        var travelVel = -e.Velocity.Y / travelPx;

        if (!_grabStartLocked)
        {
            var pushedEnough = e.Offset.Y >= travelPx * 0.48;
            var flickDown = IsFullMotion
                            && e.Offset.Y >= 14
                            && (e.Velocity.Y >= 320 || (_shackleTravel + (Math.Clamp(travelVel, -12, 12) * 0.10)) <= 0.42);
            var commit = pushedEnough || flickDown;
            EndDragMotion(commit: commit, targetLocked: true, travelVel: travelVel);
        }
        else
        {
            var pulledEnough = -e.Offset.Y >= travelPx * 0.44;
            var flickUp = IsFullMotion && e.Offset.Y <= -14 && e.Velocity.Y <= -340;
            var commit = pulledEnough || flickUp;
            EndDragMotion(commit: commit, targetLocked: false, travelVel: commit ? Math.Max(travelVel, 6.0) : travelVel);
        }
    }

    private void OnDragReleased(object? sender, DragGestureEventArgs e)
    {
        PseudoClasses.Set(PressedPseudoClass, false);
        SetPressTarget(0.0);

        if (_readOnlyPress)
        {
            _readOnlyPress = false;
            return;
        }
        if (!AcceptsUserInput)
        {
            return;
        }
        CommitToggleFromUser(!IsLocked);
    }

    private void OnDragCancelled(object? sender, DragGestureEventArgs e)
    {
        PseudoClasses.Set(DraggingPseudoClass, false);
        PseudoClasses.Set(PressedPseudoClass, false);
        SetPressTarget(0.0);
        if (!_grabCommitted && !_readOnlyPress)
        {
            EndDragMotion(commit: false, targetLocked: IsLocked, travelVel: 0);
        }
        _readOnlyPress = false;
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        if (e.Pointer.Type != PointerType.Touch && IsEffectivelyEnabled)
        {
            var (nx, ny) = NormalizePointer(e.GetPosition(this));
            SetHoverTarget(true, nx, ny, entered: true);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (e.Pointer.Type != PointerType.Touch && IsEffectivelyEnabled)
        {
            var (nx, ny) = NormalizePointer(e.GetPosition(this));
            SetHoverTarget(true, nx, ny, entered: false);
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        SetHoverTarget(false, 0.5, 0.5, entered: false);
    }

    private (double Nx, double Ny) NormalizePointer(Point p)
    {
        var w = Math.Max(1, Bounds.Width);
        var h = Math.Max(1, Bounds.Height);
        return (Math.Clamp(p.X / w, 0, 1), Math.Clamp(p.Y / h, 0, 1));
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || !IsEffectivelyEnabled)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Space:
                e.Handled = true;
                if (IsReadOnly)
                {
                    PlayRattle();
                    return;
                }
                if (!_spaceHeld)
                {
                    _spaceHeld = true;
                    PseudoClasses.Set(PressedPseudoClass, true);
                    SetPressTarget(1.0);
                }
                break;
            case Key.Enter:
                e.Handled = true;
                Toggle();
                break;
            case Key.Down:
                e.Handled = true;
                Lock();
                break;
            case Key.Up:
                e.Handled = true;
                Unlock();
                break;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (_spaceHeld && e.Key == Key.Space)
        {
            _spaceHeld = false;
            PseudoClasses.Set(PressedPseudoClass, false);
            SetPressTarget(0.0);
            e.Handled = true;
            Toggle();
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _focusRing.Update();
        OnFocusVisualChanged();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        if (_spaceHeld)
        {
            _spaceHeld = false;
            PseudoClasses.Set(PressedPseudoClass, false);
            SetPressTarget(0.0);
        }
        _focusRing.Update();
        OnFocusVisualChanged();
    }
}
