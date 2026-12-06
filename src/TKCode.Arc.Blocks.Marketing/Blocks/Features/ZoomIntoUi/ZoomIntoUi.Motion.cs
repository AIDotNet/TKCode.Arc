using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

public partial class ZoomIntoUi
{
    // Critically damped spring (visualDuration 0.46s, bounce 0) matching smooth camera inertia without overshoot.
    private static readonly SpringSpec s_cameraSpring = SpringSpec.FromVisual(0.46, 0.0);

    private LiveLoop _cameraLoop = null!;
    private ListKeyboardNavigator _navigator = null!;
    private ScrollViewer? _scrollViewer;
    private double _lastScrollY;
    private double _targetProgress;
    private double _cameraProgress;
    private double _cameraVelocity;
    private double _pulsePhase;
    private ZoomIntoUiCameraState _cameraState = ZoomIntoUiCameraState.Rest;

    internal ZoomIntoUiCameraState CameraState => _cameraState;
    internal double CameraProgress => _cameraProgress;
    internal bool IsCameraRunning => _cameraLoop.IsRunning;

    private void InitializeMotion()
    {
        // Camera inertia runs on a Core LiveLoop because a continuous spring following scroll progress cannot be
        // expressed with a ControlTheme transition; LiveLoop pauses automatically off-screen and under reduced/off motion.
        _cameraLoop = new LiveLoop(this, StepCamera);
        _cameraLoop.RunningChanged += OnCameraLoopRunningChanged;
        _navigator = new ListKeyboardNavigator(
            () => _visibleStops.Count,
            i => i >= 0 && i < _visibleStops.Count && _visibleStops[i].IsEnabled)
        {
            Wrap = false,
            Orientation = NavigationOrientation.Horizontal,
            PageSize = 1
        };
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ObserveStops(Stops);
        SyncScrollSource();
        UpdateCompactState();
        SnapCameraToCurrentState();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        HookScrollViewer(null);
        _cameraLoop.Stop();
        UnhookObservedStops();
    }

    /// <inheritdoc />
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (e.Handled || !TracksScroll || _visibleStops.Count < 2)
        {
            return;
        }
        // When hosted inside a scrollable ancestor ScrollViewer, let normal page scroll drive Progress.
        if (_scrollViewer is not null && _scrollViewer.Extent.Height > _scrollViewer.Viewport.Height + 1.0)
        {
            return;
        }
        var delta = -e.Delta.Y * 0.08;
        if (Math.Abs(delta) < 1e-6)
        {
            return;
        }
        var next = Math.Clamp(Progress + delta, 0.0, 1.0);
        if (Math.Abs(next - Progress) > 1e-6)
        {
            SetCurrentValue(ProgressProperty, next);
            e.Handled = true;
        }
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.KeyModifiers != KeyModifiers.None || _visibleStops.Count == 0)
        {
            return;
        }

        var fromPill = e.Source is ZoomIntoUiStepPill;
        int? target = null;

        if (TryDigitKeyToIndex(e.Key, out var digitIndex))
        {
            if (digitIndex >= 0 && digitIndex < _visibleStops.Count && _visibleStops[digitIndex].IsEnabled)
            {
                target = digitIndex;
            }
            else
            {
                e.Handled = true;
                return;
            }
        }
        else
        {
            var current = Math.Clamp(_activeStopIndex, 0, _visibleStops.Count - 1);
            target = e.Key switch
            {
                Key.Right or Key.Down or Key.PageDown => _navigator.Navigate(current, Key.Right),
                Key.Left or Key.Up or Key.PageUp => _navigator.Navigate(current, Key.Left),
                Key.Home => _navigator.Navigate(current, Key.Home),
                Key.End => _navigator.Navigate(current, Key.End),
                Key.Space when !fromPill => _navigator.Navigate(current, Key.Right),
                _ => null
            };
        }

        if (target is not { } nextIndex)
        {
            return;
        }

        e.Handled = true;
        if (nextIndex >= 0 && nextIndex < _visibleStops.Count && _visibleStops[nextIndex].IsEnabled)
        {
            NavigateToStop(nextIndex, announce: true);
            if (fromPill && nextIndex < _stepPills.Count)
            {
                _stepPills[nextIndex].Focus(NavigationMethod.Directional);
            }
        }
    }

    internal void UpdateScrollViewport(Rect viewport)
    {
        if (!TracksScroll || Bounds.Height <= 0 || double.IsInfinity(viewport.Height) || viewport.Height <= 0)
        {
            return;
        }
        double nextProgress;
        if (Bounds.Height > viewport.Height + 1.0)
        {
            nextProgress = Math.Clamp(viewport.Y / (Bounds.Height - viewport.Height), 0.0, 1.0);
        }
        else
        {
            nextProgress = Math.Clamp((viewport.Y + viewport.Height * 0.5) / Bounds.Height, 0.0, 1.0);
        }
        if (Math.Abs(nextProgress - Progress) > 1e-4)
        {
            SetCurrentValue(ProgressProperty, nextProgress);
        }
    }

    private void OnProgressValueChanged(double newValue)
    {
        _targetProgress = newValue;
        var nearest = ZoomIntoUiCamera.NearestStopIndex(newValue, _visibleStops.Count);
        if (!_syncingSelection && nearest >= 0 && nearest != _activeStopIndex)
        {
            _captionDirection = _activeStopIndex < 0 || nearest >= _activeStopIndex ? 1 : -1;
            CommitActiveStop(nearest, announce: false, syncProgress: false, raiseEvents: true);
        }
        DriveCameraToward(newValue);
    }

    private void DriveCameraToward(double targetProgress)
    {
        _targetProgress = Math.Clamp(targetProgress, 0.0, 1.0);
        var level = ArcMotion.GetEffectiveLevel(this);

        if (level == ArcMotionLevel.Reduced)
        {
            // Reduced motion snaps cleanly between discrete stops without continuous zoom flight.
            _cameraLoop.Stop();
            _cameraVelocity = 0.0;
            _pulsePhase = 0.0;
            _cameraProgress = _activeStopIndex >= 0
                ? ZoomIntoUiCamera.StopProgress(_activeStopIndex, _visibleStops.Count)
                : 0.0;
            ApplyCameraPose();
            return;
        }

        if (level == ArcMotionLevel.Off || TopLevel.GetTopLevel(this) is null)
        {
            _cameraLoop.Stop();
            _cameraVelocity = 0.0;
            _pulsePhase = 0.0;
            _cameraProgress = _targetProgress;
            ApplyCameraPose();
            return;
        }

        if (Math.Abs(_cameraProgress - _targetProgress) < 0.0004 && Math.Abs(_cameraVelocity) < 0.001)
        {
            _cameraLoop.Stop();
            _cameraVelocity = 0.0;
            _pulsePhase = 0.0;
            _cameraProgress = _targetProgress;
            ApplyCameraPose();
            return;
        }

        _cameraLoop.Start();
        if (!_cameraLoop.IsRunning)
        {
            // Gated off-screen or hidden: keep pose up to date without burning frames.
            _cameraProgress = _targetProgress;
            _cameraVelocity = 0.0;
            ApplyCameraPose();
        }
    }

    private void SnapCameraToCurrentState()
    {
        _cameraLoop.Stop();
        _cameraVelocity = 0.0;
        _pulsePhase = 0.0;
        _targetProgress = Progress;
        var level = ArcMotion.GetEffectiveLevel(this);
        if (level == ArcMotionLevel.Reduced && _activeStopIndex >= 0)
        {
            _cameraProgress = ZoomIntoUiCamera.StopProgress(_activeStopIndex, _visibleStops.Count);
        }
        else
        {
            _cameraProgress = _targetProgress;
        }
        ApplyCameraPose();
    }

    private bool StepCamera(double dt)
    {
        var x0 = _cameraProgress - _targetProgress;
        var (x, v) = SpringSolver.Evaluate(s_cameraSpring, x0, _cameraVelocity, dt);
        _cameraProgress = Math.Clamp(_targetProgress + x, 0.0, 1.0);
        _cameraVelocity = v;
        _pulsePhase = (_pulsePhase + dt / 2.2) % 1.0;

        var settled = Math.Abs(x) < 0.0004 && Math.Abs(v) < 0.001;
        if (settled)
        {
            _cameraProgress = _targetProgress;
            _cameraVelocity = 0.0;
            _pulsePhase = 0.0;
            ApplyCameraPose();
            return false;
        }

        ApplyCameraPose();
        return true;
    }

    private void OnCameraLoopRunningChanged(bool running)
    {
        if (!running)
        {
            _pulsePhase = 0.0;
            ApplyCameraPose();
        }
    }

    private void ApplyCameraPose()
    {
        var state = ZoomIntoUiCamera.Sample(_visibleStops, _cameraProgress);
        _cameraState = state;

        var activeStop = _activeStopIndex >= 0 && _activeStopIndex < _visibleStops.Count
            ? _visibleStops[_activeStopIndex]
            : null;

        if (_stage is not null)
        {
            _stage.CameraZoom = state.Zoom;
            _stage.CameraFocusX = state.FocusX;
            _stage.CameraFocusY = state.FocusY;
            _stage.FocusLock = state.FocusLock;
            _stage.PulsePhase = _pulsePhase;
            _stage.ActiveTarget = activeStop?.Target;
        }

        if (_overlay is not null)
        {
            _overlay.CameraZoom = state.Zoom;
            _overlay.CameraFocusX = state.FocusX;
            _overlay.CameraFocusY = state.FocusY;
            _overlay.FocusLock = state.FocusLock;
            _overlay.PulsePhase = _pulsePhase;
            _overlay.ActiveTarget = activeStop?.Target;
            _overlay.CalloutLabel = activeStop?.CalloutLabel;
            _overlay.CalloutValue = activeStop?.CalloutValue;
            _overlay.IsCustomScreen = CustomScreenContent is not null;
        }

        ApplyCustomTransform();
        _progressScale.ScaleX = Math.Clamp(_cameraProgress, 0.0, 1.0);
    }

    private void ApplyCustomTransform()
    {
        if (_customHost is null)
        {
            return;
        }
        var size = _customHost.Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
        {
            _customScale.ScaleX = _cameraState.Zoom;
            _customScale.ScaleY = _cameraState.Zoom;
            _customTranslate.X = 0.0;
            _customTranslate.Y = 0.0;
            return;
        }
        var (scale, tx, ty) = ZoomIntoUiCamera.ComputeCustomTransform(
            size.Width,
            size.Height,
            _cameraState.Zoom,
            _cameraState.FocusX,
            _cameraState.FocusY);
        _customScale.ScaleX = scale;
        _customScale.ScaleY = scale;
        _customTranslate.X = tx;
        _customTranslate.Y = ty;
    }

    private void SyncScrollSource()
    {
        if (!TracksScroll || TopLevel.GetTopLevel(this) is null)
        {
            HookScrollViewer(null);
            return;
        }
        HookScrollViewer(this.FindAncestorOfType<ScrollViewer>());
    }

    private void HookScrollViewer(ScrollViewer? viewer)
    {
        if (ReferenceEquals(_scrollViewer, viewer))
        {
            return;
        }
        if (_scrollViewer is not null)
        {
            _scrollViewer.ScrollChanged -= OnAncestorScrollChanged;
        }
        _scrollViewer = viewer;
        if (_scrollViewer is not null)
        {
            _lastScrollY = _scrollViewer.Offset.Y;
            _scrollViewer.ScrollChanged += OnAncestorScrollChanged;
        }
    }

    private void OnAncestorScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (!TracksScroll || _syncingSelection || _scrollViewer is null)
        {
            return;
        }
        var offsetY = _scrollViewer.Offset.Y;
        if (Math.Abs(offsetY - _lastScrollY) <= 0.5 && Math.Abs(e.OffsetDelta.Y) <= 0.5)
        {
            return;
        }
        _lastScrollY = offsetY;

        var maxScroll = _scrollViewer.Extent.Height - _scrollViewer.Viewport.Height;
        if (maxScroll <= 1.0)
        {
            return;
        }

        double progress;
        var origin = this.TranslatePoint(default, _scrollViewer);
        if (origin is { } pos && Bounds.Height > _scrollViewer.Viewport.Height + 1.0)
        {
            var travel = Bounds.Height - _scrollViewer.Viewport.Height;
            progress = Math.Clamp(-pos.Y / travel, 0.0, 1.0);
        }
        else if (origin is { } topPos)
        {
            var topInExtent = offsetY + topPos.Y;
            var enter = Math.Max(0.0, topInExtent - _scrollViewer.Viewport.Height * 0.35);
            var exit = Math.Min(maxScroll, topInExtent + Bounds.Height - _scrollViewer.Viewport.Height * 0.65);
            if (exit - enter < 24.0)
            {
                enter = Math.Max(0.0, topInExtent - _scrollViewer.Viewport.Height * 0.45);
                exit = Math.Min(maxScroll, Math.Max(enter + 1.0, topInExtent + Bounds.Height * 0.75));
            }
            progress = Math.Clamp((offsetY - enter) / Math.Max(1.0, exit - enter), 0.0, 1.0);
        }
        else
        {
            progress = Math.Clamp(offsetY / maxScroll, 0.0, 1.0);
        }

        if (Math.Abs(progress - Progress) > 1e-4)
        {
            SetCurrentValue(ProgressProperty, progress);
        }
    }

    private void UnhookObservedStops()
    {
        if (_observedCollection is not null)
        {
            _observedCollection.CollectionChanged -= OnStopsCollectionChanged;
            _observedCollection = null;
        }
        for (var i = 0; i < _observedStops.Count; i++)
        {
            _observedStops[i].PropertyChanged -= OnStopItemPropertyChanged;
        }
        _observedStops.Clear();
    }

    private static bool TryDigitKeyToIndex(Key key, out int index)
    {
        if (key >= Key.D1 && key <= Key.D9)
        {
            index = key - Key.D1;
            return true;
        }
        if (key >= Key.NumPad1 && key <= Key.NumPad9)
        {
            index = key - Key.NumPad1;
            return true;
        }
        index = -1;
        return false;
    }
}
