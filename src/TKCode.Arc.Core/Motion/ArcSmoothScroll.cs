using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using TKCode.Arc.Gestures;

namespace TKCode.Arc.Motion;

/// <summary>
/// Unified smooth mouse-wheel scrolling for <see cref="ScrollViewer"/> and all controls backed by one
/// (<c>ListBox</c>, <c>TreeView</c>, <c>Table</c>, <c>ScrollArea</c>, ...), independent of whether
/// <see cref="ArcBaseTheme"/>, <c>FluentTheme</c> or <c>SimpleTheme</c> styles the <see cref="ScrollViewer"/>.
/// <para>
/// Enable globally via <see cref="DefaultEnabled"/> (or <c>UseArcSmoothScrolling()</c>), or override for any subtree
/// or individual viewer via <see cref="IsEnabledProperty"/> (<c>True</c> / <c>False</c> / <c>null</c> to inherit the
/// global setting). Trackpad / precision-wheel gestures (detected via <see cref="WheelRouter"/>) pass straight through
/// to native scrolling so OS inertia is preserved; <see cref="ArcMotionLevel.Reduced"/> and <see cref="ArcMotionLevel.Off"/>
/// automatically fall back to immediate scrolling.
/// </para>
/// </summary>
public static class ArcSmoothScroll
{
    /// <summary>Default pixels scrolled per notched mouse wheel unit (matches Avalonia's 50 px default).</summary>
    public const double DefaultStepSize = WheelRouter.DefaultPixelsPerWheelUnit;

    /// <summary>Default critically-damped visual duration (180 ms, zero overshoot).</summary>
    public static readonly TimeSpan DefaultDuration = TimeSpan.FromMilliseconds(180);

    private static bool s_defaultEnabled;

    /// <summary>
    /// Global default for scroll viewers that do not specify <see cref="IsEnabledProperty"/> (default <c>false</c>).
    /// Changing this at runtime takes effect on the next wheel event without restarting.
    /// </summary>
    public static bool DefaultEnabled
    {
        get => s_defaultEnabled;
        set => s_defaultEnabled = value;
    }

    /// <summary>
    /// Inherited per-subtree or per-viewer override: <c>true</c> enables smooth wheel scrolling, <c>false</c> disables
    /// it, and <c>null</c> (the default) follows <see cref="DefaultEnabled"/>.
    /// </summary>
    public static readonly AttachedProperty<bool?> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<AvaloniaObject, bool?>("IsEnabled", typeof(ArcSmoothScroll), null, inherits: true);

    /// <summary>Pixels moved per notched wheel unit (inherited, default 50).</summary>
    public static readonly AttachedProperty<double> StepSizeProperty =
        AvaloniaProperty.RegisterAttached<AvaloniaObject, double>("StepSize", typeof(ArcSmoothScroll), DefaultStepSize, inherits: true);

    /// <summary>Critically-damped settle duration for wheel motion (inherited, default 180 ms).</summary>
    public static readonly AttachedProperty<TimeSpan> DurationProperty =
        AvaloniaProperty.RegisterAttached<AvaloniaObject, TimeSpan>("Duration", typeof(ArcSmoothScroll), DefaultDuration, inherits: true);

    private static readonly ConditionalWeakTable<ScrollContentPresenter, PresenterHook> s_hooks = new();

    static ArcSmoothScroll()
    {
        // Attach PresenterHook lazily on the first wheel event (Tunnel runs before Bubble) when smooth scrolling is
        // enabled, so every disabled or never-scrolled ScrollViewer pays zero hook/router/handler allocations.
        InputElement.PointerWheelChangedEvent.AddClassHandler<ScrollContentPresenter>(OnStaticTunnelWheel, RoutingStrategies.Tunnel);
        Control.UnloadedEvent.AddClassHandler<ScrollContentPresenter>(OnPresenterUnloaded);
        ContentPresenter.ChildProperty.Changed.AddClassHandler<ScrollContentPresenter>(OnPresenterChildChanged);
    }

    /// <summary>Gets <see cref="IsEnabledProperty"/>.</summary>
    public static bool? GetIsEnabled(AvaloniaObject element) => element.GetValue(IsEnabledProperty);

    /// <summary>Sets <see cref="IsEnabledProperty"/>.</summary>
    public static void SetIsEnabled(AvaloniaObject element, bool? value) => element.SetValue(IsEnabledProperty, value);

    /// <summary>Gets <see cref="StepSizeProperty"/>.</summary>
    public static double GetStepSize(AvaloniaObject element) => element.GetValue(StepSizeProperty);

    /// <summary>Sets <see cref="StepSizeProperty"/>.</summary>
    public static void SetStepSize(AvaloniaObject element, double value) => element.SetValue(StepSizeProperty, value);

    /// <summary>Gets <see cref="DurationProperty"/>.</summary>
    public static TimeSpan GetDuration(AvaloniaObject element) => element.GetValue(DurationProperty);

    /// <summary>Sets <see cref="DurationProperty"/>.</summary>
    public static void SetDuration(AvaloniaObject element, TimeSpan value) => element.SetValue(DurationProperty, value);

    /// <summary>
    /// Returns whether smooth wheel scrolling is currently active for <paramref name="element"/>: the resolved
    /// <see cref="IsEnabledProperty"/> (falling back to <see cref="DefaultEnabled"/>) AND
    /// <see cref="ArcMotion.GetEffectiveLevel"/> being <see cref="ArcMotionLevel.Full"/>.
    /// </summary>
    public static bool IsEffectivelyEnabled(AvaloniaObject element)
    {
        var enabled = element.GetValue(IsEnabledProperty) ?? s_defaultEnabled;
        return enabled && ArcMotion.GetEffectiveLevel(element) == ArcMotionLevel.Full;
    }

    /// <summary>Ensures the class handlers are registered (called by <c>UseArcCore()</c> at startup).</summary>
    internal static void EnsureInitialized()
    {
    }

    /// <summary>
    /// Ensures the smooth-scroll hook is attached to <paramref name="presenter"/> (internal helper for tests and
    /// immediate attachment).
    /// </summary>
    internal static void Attach(ScrollContentPresenter presenter)
    {
        var hook = s_hooks.GetValue(presenter, static p => new PresenterHook(p));
        hook.Attach();
    }

    private static void OnStaticTunnelWheel(ScrollContentPresenter presenter, PointerWheelEventArgs e)
    {
        if (s_hooks.TryGetValue(presenter, out var existing))
        {
            existing.Attach();
            return;
        }
        var viewer = presenter.TemplatedParent as ScrollViewer ?? presenter.FindAncestorOfType<ScrollViewer>();
        if (viewer is null)
        {
            return;
        }
        var enabled = viewer.GetValue(IsEnabledProperty) ?? s_defaultEnabled;
        if (!enabled)
        {
            return;
        }
        var hook = s_hooks.GetValue(presenter, static p => new PresenterHook(p));
        hook.Attach();
        hook.HandleInitialTunnelWheel(e);
    }

    private static void OnPresenterUnloaded(ScrollContentPresenter presenter, RoutedEventArgs e)
    {
        if (s_hooks.TryGetValue(presenter, out var hook))
        {
            hook.Detach();
        }
    }

    private static void OnPresenterChildChanged(ScrollContentPresenter presenter, AvaloniaPropertyChangedEventArgs e)
    {
        if (s_hooks.TryGetValue(presenter, out var hook))
        {
            hook.RebindChild(e.OldValue as Control, e.NewValue as Control);
        }
    }

    private sealed class PresenterHook
    {
        private readonly ScrollContentPresenter _presenter;
        private readonly WheelRouter _wheelRouter = new();
        private ScrollViewer? _viewer;
        private Control? _child;
        // Code-driven motion: ScrollViewer.Offset cannot be animated by ControlTheme transitions and requires
        // velocity-preserving critically-damped retargeting across rapid wheel notches.
        private MotionValue<Vector>? _motion;
        private double _cachedSeconds = double.NaN;
        private MotionSpec? _cachedSpec;
        private Vector _lastWritten;
        private bool _writingOffset;
        private bool _attached;

        public PresenterHook(ScrollContentPresenter presenter)
        {
            _presenter = presenter;
        }

        public void Attach()
        {
            if (_attached)
            {
                RebindChild(_child, _presenter.Child);
                return;
            }
            _attached = true;
            _viewer = _presenter.TemplatedParent as ScrollViewer ?? _presenter.FindAncestorOfType<ScrollViewer>();
            _presenter.AddHandler(InputElement.PointerWheelChangedEvent, OnPresenterTunnelWheel, RoutingStrategies.Tunnel);
            if (_viewer is not null)
            {
                _viewer.PropertyChanged += OnViewerPropertyChanged;
                _viewer.AddHandler(Thumb.DragStartedEvent, OnThumbDragStarted, RoutingStrategies.Bubble, handledEventsToo: true);
                _viewer.AddHandler(InputElement.PointerPressedEvent, OnViewerPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
            }
            RebindChild(null, _presenter.Child);
        }

        public void Detach()
        {
            if (!_attached)
            {
                return;
            }
            _attached = false;
            StopAnimation();
            _presenter.RemoveHandler(InputElement.PointerWheelChangedEvent, OnPresenterTunnelWheel);
            if (_child is not null)
            {
                _child.RemoveHandler(InputElement.PointerWheelChangedEvent, OnChildBubbleWheel);
                _child = null;
            }
            if (_viewer is not null)
            {
                _viewer.PropertyChanged -= OnViewerPropertyChanged;
                _viewer.RemoveHandler(Thumb.DragStartedEvent, OnThumbDragStarted);
                _viewer.RemoveHandler(InputElement.PointerPressedEvent, OnViewerPointerPressed);
                _viewer = null;
            }
        }

        public void RebindChild(Control? oldChild, Control? newChild)
        {
            if (ReferenceEquals(_child, newChild))
            {
                return;
            }
            if (_child is not null)
            {
                _child.RemoveHandler(InputElement.PointerWheelChangedEvent, OnChildBubbleWheel);
            }
            else if (oldChild is not null)
            {
                oldChild.RemoveHandler(InputElement.PointerWheelChangedEvent, OnChildBubbleWheel);
            }
            _child = _attached ? newChild : null;
            if (_child is not null)
            {
                _child.AddHandler(InputElement.PointerWheelChangedEvent, OnChildBubbleWheel, RoutingStrategies.Bubble);
            }
        }

        internal void HandleInitialTunnelWheel(PointerWheelEventArgs e)
        {
            if (!e.Handled && ReferenceEquals(e.Source, _presenter))
            {
                TrySmoothWheel(e);
            }
        }

        private void OnPresenterTunnelWheel(object? sender, PointerWheelEventArgs e)
        {
            // Only intercept empty presenter background in Tunnel so inner controls (NumberField, CodeEditor, nested
            // ScrollViewer) always get first chance during Bubble.
            if (!e.Handled && ReferenceEquals(e.Source, _presenter))
            {
                TrySmoothWheel(e);
            }
        }

        private void OnChildBubbleWheel(object? sender, PointerWheelEventArgs e)
        {
            // Runs after inner controls / nested ScrollViewers had their Bubble turn, and before
            // ScrollContentPresenter.OnPointerWheelChanged consumes the event.
            if (!e.Handled)
            {
                TrySmoothWheel(e);
            }
        }

        private void TrySmoothWheel(PointerWheelEventArgs e)
        {
            var viewer = _viewer ??= _presenter.TemplatedParent as ScrollViewer ?? _presenter.FindAncestorOfType<ScrollViewer>();
            if (viewer is null)
            {
                return;
            }
            if (!IsEffectivelyEnabled(viewer))
            {
                StopAnimation();
                return;
            }
            // Leave modifier-zoom (Ctrl/Cmd + wheel) to the application or zoomed surfaces.
            if (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta))
            {
                StopAnimation();
                return;
            }
            var time = TimeSpan.FromMilliseconds(e.Timestamp);
            if (_wheelRouter.ClassifyBurst(e.Delta, time) == WheelDevice.Precise)
            {
                // Trackpad / precision wheel: preserve native OS pixel scrolling and momentum.
                StopAnimation();
                return;
            }
            var max = MaxOffset(viewer);
            var canH = _presenter.CanHorizontallyScroll && max.X > 0.5;
            var canV = _presenter.CanVerticallyScroll && max.Y > 0.5;
            if (!canH && !canV)
            {
                return;
            }

            var step = Math.Max(1.0, GetStepSize(viewer));
            var delta = e.Delta;
            double dx = 0;
            double dy = 0;
            var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            if (shift && canH && Math.Abs(delta.Y) > 0)
            {
                dx = -delta.Y * step;
            }
            else if (canV && Math.Abs(delta.Y) > 0)
            {
                dy = -delta.Y * step;
                if (canH && Math.Abs(delta.X) > 0)
                {
                    dx = -delta.X * step;
                }
            }
            else if (canH && Math.Abs(delta.X) > 0)
            {
                dx = -delta.X * step;
            }

            if (Math.Abs(dx) < 1e-6 && Math.Abs(dy) < 1e-6)
            {
                return;
            }

            var baseOffset = _motion is { IsAnimating: true } active ? active.Target : viewer.Offset;
            var target = new Vector(
                Math.Clamp(baseOffset.X + dx, 0, max.X),
                Math.Clamp(baseOffset.Y + dy, 0, max.Y));

            var moved = Math.Abs(target.X - baseOffset.X) > 0.1 || Math.Abs(target.Y - baseOffset.Y) > 0.1;
            if (!moved)
            {
                // At scroll boundary: leave unhandled when scroll chaining is enabled so an outer ScrollViewer can scroll.
                if (!viewer.IsScrollChainingEnabled)
                {
                    e.Handled = true;
                }
                return;
            }

            e.Handled = true;
            AnimateTo(viewer, target);
        }

        private void AnimateTo(ScrollViewer viewer, Vector target)
        {
            if (_motion is null)
            {
                _motion = new MotionValue<Vector>(viewer, viewer.Offset, MotionVectors.Vector);
                _motion.Changed += OnMotionChanged;
            }
            if (!_motion.IsAnimating)
            {
                _motion.Jump(viewer.Offset);
            }
            var duration = GetDuration(viewer);
            var seconds = Math.Clamp(duration.TotalSeconds, 0.04, 1.0);
            // Critically damped spring (bounce = 0): smooth, velocity-preserving retargeting without overshoot.
            if (!_cachedSeconds.Equals(seconds) || _cachedSpec is null)
            {
                _cachedSeconds = seconds;
                _cachedSpec = MotionSpec.Spring(SpringSpec.FromVisual(seconds, 0));
            }
            _motion.Start(target, _cachedSpec);
        }

        private void OnMotionChanged(Vector value)
        {
            if (_viewer is not { } viewer)
            {
                return;
            }
            var max = MaxOffset(viewer);
            var clamped = new Vector(Math.Clamp(value.X, 0, max.X), Math.Clamp(value.Y, 0, max.Y));
            _writingOffset = true;
            try
            {
                _lastWritten = clamped;
                viewer.Offset = clamped;
            }
            finally
            {
                _writingOffset = false;
            }
        }

        private void OnViewerPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == ScrollViewer.OffsetProperty && !_writingOffset && _motion is { IsAnimating: true })
            {
                var current = e.GetNewValue<Vector>();
                if (Math.Abs(current.X - _lastWritten.X) > 0.5 || Math.Abs(current.Y - _lastWritten.Y) > 0.5)
                {
                    // External offset write (programmatic scroll, touch inertia, keyboard): yield immediately.
                    StopAnimation();
                }
            }
        }

        private void OnThumbDragStarted(object? sender, VectorEventArgs e) => StopAnimation();

        private void OnViewerPointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (e.Pointer.Type == PointerType.Touch)
            {
                StopAnimation();
            }
        }

        private void StopAnimation()
        {
            _motion?.Stop();
        }

        private static Vector MaxOffset(ScrollViewer viewer) => new(
            Math.Max(0, viewer.Extent.Width - viewer.Viewport.Width),
            Math.Max(0, viewer.Extent.Height - viewer.Viewport.Height));
    }
}
