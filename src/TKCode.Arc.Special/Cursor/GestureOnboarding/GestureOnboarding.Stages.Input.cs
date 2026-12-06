using System.Diagnostics;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Input;
using TKCode.Arc.Gestures;

namespace TKCode.Arc;

internal sealed partial class GestureOnboardingStageSurface
{
    private (double Scale, double OffsetX, double OffsetY) ViewportTransform()
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0)
        {
            return (1, 0, 0);
        }
        var s = Math.Min(w / DesignWidth, h / DesignHeight);
        var ox = (w - (DesignWidth * s)) * 0.5;
        var oy = (h - (DesignHeight * s)) * 0.5;
        return (s, ox, oy);
    }

    private Point ToStage(Point local)
    {
        var (s, ox, oy) = ViewportTransform();
        return s > 0 ? new Point((local.X - ox) / s, (local.Y - oy) / s) : local;
    }

    private bool CanBeginSwipe(PointerPressedEventArgs e) =>
        Owner is { IsEffectivelyEnabled: true, IsCompleted: false } &&
        CurrentSlide() is { Gesture: GestureKind.Swipe, SwipeArchived: false };

    private bool CanBeginPull(PointerPressedEventArgs e) =>
        Owner is { IsEffectivelyEnabled: true, IsCompleted: false } &&
        CurrentSlide() is { Gesture: GestureKind.PullToRefresh, PullRefreshing: false };

    private void OnSwipePressed(object? sender, DragGestureEventArgs e)
    {
        if (CurrentSlide() is not { Gesture: GestureKind.Swipe } slide)
        {
            return;
        }
        Focus(NavigationMethod.Pointer);
        _swipeStartOffset = slide.SwipeX;
        SuppressCoach();
        Kick();
    }

    private void OnSwipeStarted(object? sender, DragGestureEventArgs e)
    {
        _swipeDragging = true;
        SuppressCoach();
        Kick();
    }

    private void OnSwipeMoved(object? sender, DragGestureEventArgs e)
    {
        if (!_swipeDragging || CurrentSlide() is not { Gesture: GestureKind.Swipe, SwipeArchived: false } slide)
        {
            return;
        }
        var (s, _, _) = ViewportTransform();
        var raw = _swipeStartOffset + (e.Offset.X / Math.Max(0.1, s));
        if (raw > 0)
        {
            slide.SwipeX = RubberBand.Apply(raw, 26, RubberBand.DefaultFactor);
        }
        else if (raw < -150)
        {
            slide.SwipeX = -150 + RubberBand.Apply(raw + 150, 62, RubberBand.DefaultFactor);
        }
        else
        {
            slide.SwipeX = raw;
        }
        slide.SwipeVel = 0;
        Kick();
    }

    private void OnSwipeCompleted(object? sender, DragGestureEventArgs e)
    {
        _swipeDragging = false;
        if (CurrentSlide() is not { Gesture: GestureKind.Swipe, SwipeArchived: false } slide)
        {
            return;
        }
        var (s, _, _) = ViewportTransform();
        var velX = e.Velocity.X / Math.Max(0.1, s);
        slide.SwipeVel = velX;
        var flick = velX <= SwipeFlickVelocity && slide.SwipeX <= -36;
        if (slide.SwipeX <= -SwipeThreshold || flick)
        {
            ArchiveSwipeSlide(slide, _targetSlideIndex);
        }
        else
        {
            if (!IsFullMotion)
            {
                slide.SwipeX = 0;
                slide.SwipeVel = 0;
            }
            BeginCoachCooldown();
            Kick();
        }
    }

    private void OnSwipeCancelled(object? sender, DragGestureEventArgs e)
    {
        _swipeDragging = false;
        if (!IsFullMotion && CurrentSlide() is { Gesture: GestureKind.Swipe, SwipeArchived: false } slide)
        {
            slide.SwipeX = 0;
            slide.SwipeVel = 0;
        }
        BeginCoachCooldown();
        Kick();
    }

    private void OnSwipeReleased(object? sender, DragGestureEventArgs e)
    {
        _swipeDragging = false;
        if (!IsFullMotion && CurrentSlide() is { Gesture: GestureKind.Swipe, SwipeArchived: false } slide)
        {
            slide.SwipeX = 0;
            slide.SwipeVel = 0;
        }
        BeginCoachCooldown();
        Kick();
    }

    private void ArchiveSwipeSlide(SlideState slide, int slideIndex)
    {
        slide.SwipeArchived = true;
        if (!IsFullMotion)
        {
            slide.SwipeX = -440;
            slide.SwipeVel = 0;
            slide.SwipeGap = 1;
            slide.SwipeGapVel = 0;
        }
        else
        {
            slide.SwipeVel = Math.Min(slide.SwipeVel, -740);
        }
        SuppressCoach();
        UpdateDragEnablement();
        Owner?.NotifyGestureCompleted(slideIndex);
        Kick();
    }

    private void OnPullPressed(object? sender, DragGestureEventArgs e)
    {
        if (CurrentSlide() is not { Gesture: GestureKind.PullToRefresh, PullRefreshing: false } slide)
        {
            return;
        }
        Focus(NavigationMethod.Pointer);
        _pullStartRaw = RubberBand.Invert(Math.Max(0, slide.PullY), PullRubberDimension, RubberBand.DefaultFactor);
        SuppressCoach();
        Kick();
    }

    private void OnPullStarted(object? sender, DragGestureEventArgs e)
    {
        _pullDragging = true;
        SuppressCoach();
        Kick();
    }

    private void OnPullMoved(object? sender, DragGestureEventArgs e)
    {
        if (!_pullDragging || CurrentSlide() is not { Gesture: GestureKind.PullToRefresh, PullRefreshing: false } slide)
        {
            return;
        }
        var (s, _, _) = ViewportTransform();
        var raw = _pullStartRaw + (e.Offset.Y / Math.Max(0.1, s));
        slide.PullY = raw > 0 ? RubberBand.Apply(raw, PullRubberDimension, RubberBand.DefaultFactor) : 0;
        slide.PullVel = 0;
        UpdateArcGeometries();
        Kick();
    }

    private void OnPullCompleted(object? sender, DragGestureEventArgs e)
    {
        _pullDragging = false;
        if (CurrentSlide() is not { Gesture: GestureKind.PullToRefresh, PullRefreshing: false } slide)
        {
            return;
        }
        var (s, _, _) = ViewportTransform();
        slide.PullVel = e.Velocity.Y / Math.Max(0.1, s);
        if (slide.PullY >= PullThreshold)
        {
            TriggerPullRefresh(slide, _targetSlideIndex);
        }
        else
        {
            if (!IsFullMotion)
            {
                slide.PullY = 0;
                slide.PullVel = 0;
                UpdateArcGeometries();
            }
            BeginCoachCooldown();
            Kick();
        }
    }

    private void OnPullCancelled(object? sender, DragGestureEventArgs e)
    {
        _pullDragging = false;
        if (!IsFullMotion && CurrentSlide() is { Gesture: GestureKind.PullToRefresh, PullRefreshing: false } slide)
        {
            slide.PullY = 0;
            slide.PullVel = 0;
            UpdateArcGeometries();
        }
        BeginCoachCooldown();
        Kick();
    }

    private void OnPullReleased(object? sender, DragGestureEventArgs e)
    {
        _pullDragging = false;
        if (!IsFullMotion && CurrentSlide() is { Gesture: GestureKind.PullToRefresh, PullRefreshing: false } slide)
        {
            slide.PullY = 0;
            slide.PullVel = 0;
            UpdateArcGeometries();
        }
        BeginCoachCooldown();
        Kick();
    }

    private void TriggerPullRefresh(SlideState slide, int slideIndex)
    {
        SuppressCoach();
        if (!IsFullMotion)
        {
            slide.PullRefreshing = false;
            slide.PullRefreshed = true;
            slide.PullY = 0;
            slide.PullVel = 0;
            slide.PullNewRow = 1;
            slide.PullNewRowVel = 0;
            UpdateDragEnablement();
            Owner?.NotifyGestureCompleted(slideIndex);
            Kick();
            return;
        }
        slide.PullRefreshing = true;
        slide.PullRefreshClock = 0;
        slide.PullY = Math.Max(slide.PullY, 52);
        UpdateDragEnablement();
        Kick();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Owner is not { IsEffectivelyEnabled: true, IsCompleted: false } || CurrentSlide() is not { } slide)
        {
            return;
        }
        if (e.Pointer.Type == PointerType.Mouse && !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (slide.Gesture == GestureKind.PressAndHold)
        {
            Focus(NavigationMethod.Pointer);
            SuppressCoach();
            e.Handled = true;
            if (slide.HoldIsPeekOpen)
            {
                ClosePeekIfOpen();
                return;
            }
            _holdPointer = e.Pointer;
            _holdActive = true;
            e.Pointer.Capture(this);
            Kick();
        }
        else if (slide.Gesture == GestureKind.DoubleTap)
        {
            Focus(NavigationMethod.Pointer);
            SuppressCoach();
            e.Handled = true;
            var pt = ClampToPostMedia(ToStage(e.GetPosition(this)));
            var nowTicks = Stopwatch.GetTimestamp();
            var clockElapsed = _hasLastTap ? (_clock - _lastTapClock) : double.PositiveInfinity;
            var elapsed = _hasLastTap
                ? Math.Max(clockElapsed, Stopwatch.GetElapsedTime(_lastTapTicks, nowTicks).TotalSeconds)
                : double.PositiveInfinity;
            var dist = _hasLastTap
                ? Math.Sqrt(((pt.X - _lastTapPoint.X) * (pt.X - _lastTapPoint.X)) + ((pt.Y - _lastTapPoint.Y) * (pt.Y - _lastTapPoint.Y)))
                : double.PositiveInfinity;

            var isDouble = (!_hasLastTap && e.ClickCount >= 2) ||
                           (_hasLastTap && elapsed <= DoubleTapWindowSeconds && dist <= DoubleTapMaxDistance);

            if (isDouble)
            {
                _hasLastTap = false;
                TriggerDoubleTap(slide, _targetSlideIndex, pt);
            }
            else
            {
                _hasLastTap = true;
                _lastTapPoint = pt;
                _lastTapClock = _clock;
                _lastTapTicks = nowTicks;
                slide.TapPoint = pt;
                slide.TapRippleClock = 0;
                slide.TapRipple = 0;
                BeginCoachCooldown();
                Kick();
            }
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_holdPointer is not null && ReferenceEquals(e.Pointer, _holdPointer))
        {
            _holdPointer = null;
            _holdActive = false;
            if (ReferenceEquals(e.Pointer.Captured, this))
            {
                e.Pointer.Capture(null);
            }
            e.Handled = true;
            if (CurrentSlide() is { Gesture: GestureKind.PressAndHold, HoldIsPeekOpen: false } slide)
            {
                if (!IsFullMotion)
                {
                    slide.HoldProgress = 0;
                    slide.HoldPress = 0;
                    slide.HoldPressVel = 0;
                }
                BeginCoachCooldown();
            }
            UpdateArcGeometries();
            Kick();
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_holdPointer is not null && ReferenceEquals(e.Pointer, _holdPointer))
        {
            _holdPointer = null;
            _holdActive = false;
            BeginCoachCooldown();
            Kick();
        }
    }

    private void TriggerDoubleTap(SlideState slide, int slideIndex, Point tapPoint)
    {
        slide.TapLiked = true;
        slide.TapPoint = tapPoint;
        SuppressCoach();
        if (IsFullMotion)
        {
            StartHeartBurst(slide, tapPoint);
        }
        Owner?.NotifyGestureCompleted(slideIndex);
        Kick();
    }

    private static void StartHeartBurst(SlideState slide, Point point)
    {
        slide.TapPoint = point;
        slide.TapHeartScale = 0.25;
        slide.TapHeartScaleVel = 5.2;
        slide.TapHeartOpacity = 1;
        slide.TapHeartFloat = 0;
        slide.TapHeartClock = 0;
        slide.TapRippleClock = 0;
        slide.TapRipple = 0;
        slide.TapPulse = 0;
        slide.TapPulseVel = 6.2;
    }

    private static Point ClampToPostMedia(Point p) => new(
        Math.Clamp(p.X, 74, 326),
        Math.Clamp(p.Y, 108, 240));

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || Owner is not { IsEffectivelyEnabled: true, IsCompleted: false } || CurrentSlide() is not { } slide)
        {
            return;
        }
        if (e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        switch (slide.Gesture)
        {
            case GestureKind.Swipe:
                if (e.Key is Key.Left or Key.Delete or Key.Back)
                {
                    e.Handled = true;
                    if (!slide.SwipeArchived)
                    {
                        ArchiveSwipeSlide(slide, _targetSlideIndex);
                    }
                }
                break;

            case GestureKind.PressAndHold:
                if (e.Key == Key.Escape && slide.HoldIsPeekOpen)
                {
                    e.Handled = true;
                    ClosePeekIfOpen();
                }
                else if (e.Key is Key.Space or Key.Enter)
                {
                    e.Handled = true;
                    if (slide.HoldIsPeekOpen)
                    {
                        ClosePeekIfOpen();
                    }
                    else if (_holdKey is null)
                    {
                        SuppressCoach();
                        if (!IsFullMotion)
                        {
                            slide.HoldProgress = 1;
                            slide.HoldIsPeekOpen = true;
                            slide.HoldCompletedOnce = true;
                            slide.HoldPeek = 1;
                            slide.HoldCheckPop = 1;
                            Owner?.NotifyGestureCompleted(_targetSlideIndex);
                            Kick();
                        }
                        else
                        {
                            _holdKey = e.Key;
                            _holdActive = true;
                            Kick();
                        }
                    }
                }
                break;

            case GestureKind.DoubleTap:
                if (e.Key is Key.Enter or Key.Space)
                {
                    e.Handled = true;
                    var nowTicks = Stopwatch.GetTimestamp();
                    var elapsed = _hasLastKeyTap
                        ? Math.Max(_clock - _lastKeyTapClock, Stopwatch.GetElapsedTime(_lastKeyTapTicks, nowTicks).TotalSeconds)
                        : double.PositiveInfinity;
                    if (elapsed <= DoubleTapKeyboardWindowSeconds)
                    {
                        _hasLastKeyTap = false;
                        TriggerDoubleTap(slide, _targetSlideIndex, new Point(200, 172));
                    }
                    else
                    {
                        _hasLastKeyTap = true;
                        _lastKeyTapClock = _clock;
                        _lastKeyTapTicks = nowTicks;
                        SuppressCoach();
                        slide.TapPoint = new Point(200, 172);
                        slide.TapRippleClock = 0;
                        slide.TapRipple = 0;
                        BeginCoachCooldown();
                        Kick();
                    }
                }
                break;

            case GestureKind.PullToRefresh:
                if (e.Key is Key.Down or Key.Enter or Key.Space)
                {
                    e.Handled = true;
                    if (!slide.PullRefreshing)
                    {
                        TriggerPullRefresh(slide, _targetSlideIndex);
                    }
                }
                break;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (_holdKey is { } key && e.Key == key)
        {
            _holdKey = null;
            _holdActive = false;
            e.Handled = true;
            if (CurrentSlide() is { Gesture: GestureKind.PressAndHold, HoldIsPeekOpen: false })
            {
                BeginCoachCooldown();
            }
            Kick();
        }
    }

    private void AddExtra(Control part)
    {
        LogicalChildren.Add(part);
        VisualChildren.Add(part);
        InvalidateMeasure();
    }

    private void RemoveExtra(Control part)
    {
        LogicalChildren.Remove(part);
        VisualChildren.Remove(part);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var aspect = Aspect > 0.1 ? Aspect : (10.0 / 9.0);
        double w;
        double h;
        if (double.IsFinite(availableSize.Width) && availableSize.Width > 0)
        {
            w = availableSize.Width;
            h = w / aspect;
            if (double.IsFinite(availableSize.Height) && availableSize.Height > 0 && h > availableSize.Height)
            {
                h = availableSize.Height;
                w = h * aspect;
            }
        }
        else if (double.IsFinite(availableSize.Height) && availableSize.Height > 0)
        {
            h = availableSize.Height;
            w = h * aspect;
        }
        else
        {
            w = DesignWidth;
            h = DesignHeight;
        }
        var size = new Size(w, h);
        _focusRing.Ring?.Measure(size);
        return size;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _focusRing.Ring?.Arrange(new Rect(finalSize));
        return finalSize;
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _focusRing.Update();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        if (_holdKey is not null)
        {
            _holdKey = null;
            _holdActive = false;
            BeginCoachCooldown();
            Kick();
        }
        _focusRing.Update();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new StageSurfaceAutomationPeer(this);

    private sealed class StageSurfaceAutomationPeer : ControlAutomationPeer, IInvokeProvider
    {
        public StageSurfaceAutomationPeer(GestureOnboardingStageSurface owner) : base(owner)
        {
        }

        private GestureOnboardingStageSurface Surface => (GestureOnboardingStageSurface)Owner;

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

        protected override bool IsContentElementCore() => true;

        protected override bool IsControlElementCore() => true;

        public void Invoke()
        {
            Surface.Owner?.CompleteCurrentStep();
        }
    }
}
