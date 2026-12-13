using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;
using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace TKCode.Arc.Primitives;

/// <summary>
/// S8 modal presence (P11): mounts a panel with a scrim on the window's overlay layer, plays the enter, traps focus
/// and returns it to the opener, dismisses on Escape or a scrim press (both cancellable through
/// <see cref="Dismissing"/>), stacks with other modals (only the topmost answers Escape) and plays the exit before
/// removing the layer. Reopening while the exit plays reverses from wherever the panel is (springs keep velocity),
/// and a leaving layer lets clicks through so the trigger can reopen it.
/// <para>
/// Motion is code-driven (<see cref="MotionValue{T}"/>) rather than ControlTheme transitions because the panel lives in a
/// layer outside any theme, the removal must wait for the exit, a reversed exit must keep spring velocity, and drags and
/// flings hand their velocity to the slide.
/// </para>
/// <para>
/// The panel keeps its logical parent (declare it as a logical child of your control so styles, resources and
/// DataContext flow); when it has none, <see cref="Anchor"/> becomes its logical parent while open.
/// </para>
/// <code>
/// var modal = new ModalPresence(surface, anchor: this) { Entrance = ModalEntrance.Rise, BackdropBlur = 7 };
/// modal.Dismissing += (_, e) =&gt; e.Cancel = HasUnsavedChanges;
/// modal.Open();
/// modal.Close();
/// </code>
/// </summary>
public sealed class ModalPresence : IDisposable
{
    private static int s_zIndex;

    // The host (scrim, panel host, its token binding) and the four motion values are built on first use: a dialog or
    // drawer that is declared but never opened keeps nothing mounted-only around.
    private ModalHost? _host;
    private MotionValue<double>? _scrim;
    private MotionValue<double>? _fade;
    private MotionValue<double>? _rise;
    private MotionValue<double>? _offset;
    private Panel? _layer;
    private TopLevel? _topLevel;
    private Visual? _anchorInUse;
    private IInputElement? _restoreFocus;
    private bool _restoreFocusVisible;
    private bool _parentedPanel;
    private int _generation;
    private DismissReason _closeReason;
    private double _manualScrim;
    private IBrush? _scrimBrush;
    private ModalEntrance _activeEntrance;

    /// <param name="panel">The surface to show. It is aligned inside the window by its own alignment and margin.</param>
    /// <param name="anchor">Visual that locates the window (and the motion level); defaults to the panel's logical parent.</param>
    public ModalPresence(Control panel, Visual? anchor = null)
    {
        FocusModality.Watch();
        Panel = panel ?? throw new ArgumentNullException(nameof(panel));
        Anchor = anchor;
    }

    /// <summary>The host, built on first use (see the fields).</summary>
    private ModalHost HostCore
    {
        get
        {
            if (_host is null)
            {
                var host = new ModalHost(this);
                host.PanelHostCore.Panel = Panel;
                if (_scrimBrush is { } brush)
                {
                    host.Scrim.Background = brush;
                }
                var scrim = new MotionValue<double>(host, 0, MotionVectors.Double);
                var fade = new MotionValue<double>(host, 1, MotionVectors.Double);
                var rise = new MotionValue<double>(host, 1, MotionVectors.Double);
                var offset = new MotionValue<double>(host, 0, MotionVectors.Double);
                scrim.Changed += _ => ApplyScrim();
                fade.Changed += _ => ApplyPanel();
                rise.Changed += _ => ApplyPanel();
                offset.Changed += _ => ApplyPanel();
                _scrim = scrim;
                _fade = fade;
                _rise = rise;
                _offset = offset;
                _host = host;
            }
            return _host;
        }
    }

    private MotionValue<double> ScrimMotion
    {
        get
        {
            _ = HostCore;
            return _scrim!;
        }
    }

    private MotionValue<double> FadeMotion
    {
        get
        {
            _ = HostCore;
            return _fade!;
        }
    }

    private MotionValue<double> RiseMotion
    {
        get
        {
            _ = HostCore;
            return _rise!;
        }
    }

    private MotionValue<double> OffsetMotion
    {
        get
        {
            _ = HostCore;
            return _offset!;
        }
    }

    #region Configuration

    /// <summary>The surface shown above the scrim.</summary>
    public Control Panel { get; }

    /// <summary>Locates the window and the inherited motion level; defaults to the panel's logical parent.</summary>
    public Visual? Anchor { get; set; }

    public ModalEntrance Entrance { get; set; } = ModalEntrance.Rise;

    /// <summary>Edge for <see cref="ModalEntrance.Slide"/> (and the travel axis of <see cref="PanelOffset"/>).</summary>
    public ModalSide Side { get; set; } = ModalSide.Right;

    /// <summary>Scrim brush; null uses the ArcDesign <c>Scrim</c> token.</summary>
    public IBrush? ScrimBrush
    {
        get => _scrimBrush;
        set
        {
            _scrimBrush = value;
            if (_host is null)
            {
                // Applied when the host is built.
                return;
            }
            if (value is null)
            {
                HostCore.Scrim.ClearValue(Border.BackgroundProperty);
            }
            else
            {
                HostCore.Scrim.Background = value;
            }
        }
    }

    /// <summary>
    /// Backdrop blur radius in px applied to the window content while the scrim is shown (Arc: dialog 7, drawer 4;
    /// tokens <c>BackdropBlurDialog</c> / <c>BackdropBlurDrawer</c>). Ignored when the <c>ReduceTransparency</c>
    /// token is on, and inside an <see cref="ArcOverlayHost"/>. The blur is a snapshot of the content taken when the
    /// modal opens (and again when the content is resized), so the content behind it does not update while it is shown.
    /// </summary>
    public double BackdropBlur { get; set; }

    /// <summary>Escape requests dismissal (default true). Only the topmost modal answers.</summary>
    public bool DismissOnEscape { get; set; } = true;

    /// <summary>A press on the scrim requests dismissal (default true).</summary>
    public bool DismissOnScrimPress { get; set; } = true;

    /// <summary>Keeps keyboard focus inside the panel while this is the topmost modal (default true).</summary>
    public bool TrapFocus { get; set; } = true;

    /// <summary>Returns focus to the element focused before opening (default true).</summary>
    public bool RestoreFocus { get; set; } = true;

    /// <summary>Element focused on open; null focuses the first focusable element of the panel (or the panel host).</summary>
    public IInputElement? InitialFocus { get; set; }

    /// <summary>
    /// Logical root whose descendants count as inside the modal for the focus trap (popups opened from its content, for
    /// example). Defaults to the panel; a declarative owner such as a dialog control sets itself.
    /// </summary>
    public StyledElement? ContainmentRoot { get; set; }

    /// <summary>
    /// For <see cref="ModalEntrance.Custom"/>: plays the panel's enter (<c>true</c>) or exit (<c>false</c>) and returns
    /// a task that completes with true when it arrived (false when interrupted). The exit task gates removal.
    /// </summary>
    public Func<ModalPresence, bool, Task<bool>>? CustomMotion { get; set; }

    #endregion

    #region State

    public ModalState State { get; private set; }

    /// <summary>Opening or open (a leaving modal is not open).</summary>
    public bool IsOpen => State is ModalState.Opening or ModalState.Open;

    /// <summary>The host (scrim + panel host); built on first access or open, mounted while the modal is on its layer.</summary>
    public ModalHost Host => HostCore;

    /// <summary>Why the last close happened.</summary>
    public DismissReason CloseReason => _closeReason;

    /// <summary>True when this is the topmost open modal of its window.</summary>
    public bool IsTopmost => _topLevel is { } top && ModalStack.Find(top)?.Topmost == this;

    /// <summary>Size of the overlay layer the modal is mounted on (the viewport for sizing rules).</summary>
    public Size LayerSize => _host?.LayerSize ?? default;

    /// <summary>Raised when the layer size changes while mounted (window resize).</summary>
    public event EventHandler? LayerSizeChanged;

    /// <summary>Escape, scrim press, close button or gesture asked to close; cancel to stay open.</summary>
    public event EventHandler<ModalDismissingEventArgs>? Dismissing;

    /// <summary>The modal mounted and started entering.</summary>
    public event EventHandler? Opened;

    /// <summary>The exit finished and the layer was removed.</summary>
    public event EventHandler<ModalClosedEventArgs>? Closed;

    /// <summary><see cref="State"/> changed.</summary>
    public event EventHandler? StateChanged;

    /// <summary>The modals mounted on <paramref name="topLevel"/>, bottom to top (leaving ones included).</summary>
    public static IReadOnlyList<ModalPresence> GetModals(TopLevel topLevel)
        => ModalStack.Find(topLevel)?.Items ?? Array.Empty<ModalPresence>();

    #endregion

    #region Scrim and panel motion values

    /// <summary>
    /// Scrim opacity 0–1. Driven by the presence for built-in entrances; for <see cref="ModalEntrance.Custom"/> the owner
    /// sets it (for example as a function of the panel position, like Arc's bottom sheet).
    /// </summary>
    public double ScrimOpacity
    {
        get => _activeEntrance == ModalEntrance.Custom ? _manualScrim : _scrim?.Value ?? 0;
        set
        {
            _manualScrim = Math.Clamp(value, 0, 1);
            if (_activeEntrance == ModalEntrance.Custom || Entrance == ModalEntrance.Custom)
            {
                ApplyScrim();
            }
        }
    }

    /// <summary>Panel size along the <see cref="Side"/> axis (px).</summary>
    public double PanelExtent => Side is ModalSide.Left or ModalSide.Right ? Panel.Bounds.Width : Panel.Bounds.Height;

    /// <summary>Slide offset toward <see cref="Side"/> in px (0 = resting, <see cref="PanelExtent"/> = off-screen).</summary>
    public double PanelOffset => _offset?.Value ?? 0;

    /// <summary>Velocity of the slide offset (px/s).</summary>
    public double PanelVelocity => _offset?.Velocity ?? 0;

    /// <summary>Moves the panel along its slide axis immediately (a drag), stopping any running slide motion.</summary>
    public void SetPanelOffset(double offset) => OffsetMotion.Jump(offset);

    /// <summary>Animates the slide offset back to rest (or <paramref name="target"/>), starting with <paramref name="velocity"/> px/s.</summary>
    public Task<bool> SettlePanelAsync(MotionSpec spec, double velocity = 0, double target = 0)
        => OffsetMotion.AnimateTo(target, spec, velocity);

    #endregion

    #region Open / close

    /// <summary>
    /// Mounts and enters (or reverses a running exit). Returns false when no window can host it yet (the anchor is not
    /// attached); call again once it is.
    /// </summary>
    public bool Open()
    {
        if (IsOpen)
        {
            return true;
        }
        var anchor = Anchor ?? Panel.Parent as Visual;
        if (anchor is null || TopLevel.GetTopLevel(anchor) is not { } topLevel)
        {
            return false;
        }
        if (State == ModalState.Closing && _layer is not null && ReferenceEquals(_topLevel, topLevel))
        {
            // Caught mid-exit: reverse from the current values.
            _generation++;
            SetState(ModalState.Opening);
            HostCore.IsHitTestVisible = true;
            HostCore.ZIndex = ++s_zIndex;
            ModalStack.For(topLevel).Add(this);
            CaptureFocusOrigin(topLevel);
            _ = RunEnter(fresh: false);
            MoveFocusIn();
            Opened?.Invoke(this, EventArgs.Empty);
            return true;
        }
        if (State != ModalState.Closed)
        {
            Unmount(raise: false);
        }
        var layer = ResolveLayer(anchor);
        if (layer is null)
        {
            return false;
        }
        _generation++;
        _layer = layer;
        _topLevel = topLevel;
        _anchorInUse = anchor;
        _reduceTransparency = null;
        _blurTargetCache = null;
        _activeEntrance = Entrance;
        CaptureFocusOrigin(topLevel);
        if (Panel.Parent is null && anchor is StyledElement logicalAnchor)
        {
            ((ISetLogicalParent)Panel).SetParent(logicalAnchor);
            _parentedPanel = true;
        }
        HostCore.SetValue(ArcMotion.LevelProperty, ArcMotion.GetLevel(anchor));
        HostCore.IsHitTestVisible = true;
        HostCore.ZIndex = ++s_zIndex;
        UpdateLayerSize();
        layer.Children.Add(HostCore);
        layer.SizeChanged += OnLayerSizeChanged;
        anchor.DetachedFromVisualTree += OnAnchorDetached;
        // Lay out now so the first frame (and the slide distance) uses the real panel size.
        var size = HostCore.LayerSize;
        HostCore.Measure(size);
        HostCore.Arrange(new Rect(size));
        SetState(ModalState.Opening);
        ModalStack.For(topLevel).Add(this);
        _ = RunEnter(fresh: true);
        MoveFocusIn();
        Opened?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>
    /// Asks to close for <paramref name="reason"/>: raises <see cref="Dismissing"/> and closes unless cancelled.
    /// <paramref name="velocity"/> (px/s toward <see cref="Side"/>) makes a slide exit keep a fling's speed.
    /// </summary>
    public bool Dismiss(DismissReason reason, double velocity = 0)
    {
        if (!IsOpen)
        {
            return false;
        }
        var args = new ModalDismissingEventArgs(reason);
        Dismissing?.Invoke(this, args);
        if (args.Cancel)
        {
            return false;
        }
        Close(reason, velocity);
        return true;
    }

    /// <summary>Plays the exit and removes the layer (no <see cref="Dismissing"/> event).</summary>
    public void Close(DismissReason reason = DismissReason.Programmatic, double velocity = 0)
    {
        if (!IsOpen)
        {
            return;
        }
        _generation++;
        _closeReason = reason;
        SetState(ModalState.Closing);
        // A leaving layer lets clicks through, so the trigger can reopen it mid-exit.
        HostCore.IsHitTestVisible = false;
        ReturnFocus(reason);
        _ = RunExit(velocity);
    }

    internal void OnScrimPressed()
    {
        if (DismissOnScrimPress && IsTopmost)
        {
            Dismiss(DismissReason.PressOutside);
        }
    }

    private void SetState(ModalState state)
    {
        if (State == state)
        {
            return;
        }
        State = state;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task RunEnter(bool fresh)
    {
        var generation = _generation;
        var level = ArcMotion.GetEffectiveLevel(HostCore);
        var full = level == ArcMotionLevel.Full;
        var reduced = level == ArcMotionLevel.Reduced;
        var fadeIn = reduced
            ? MotionSpec.Tween(ArcMotionPresets.Instant, ArcEasings.Standard)
            : MotionSpec.Tween(ArcMotionPresets.Fast, ArcEasings.Enter);
        var scrimIn = reduced
            ? MotionSpec.Tween(ArcMotionPresets.Instant, ArcEasings.Standard)
            : MotionSpec.Tween(ArcMotionPresets.Standard, ArcEasings.Enter);
        Task<bool> panel;
        Task<bool> scrim = Task.FromResult(true);
        switch (_activeEntrance)
        {
            case ModalEntrance.Custom:
                if (fresh)
                {
                    FadeMotion.Jump(1);
                    RiseMotion.Jump(1);
                    OffsetMotion.Jump(0);
                }
                panel = CustomMotion?.Invoke(this, true) ?? Task.FromResult(true);
                break;
            case ModalEntrance.Slide:
            {
                if (fresh)
                {
                    RiseMotion.Jump(1);
                    OffsetMotion.Jump(full ? PanelExtent : 0);
                    FadeMotion.Jump(full ? 1 : 0);
                    ScrimMotion.Jump(0);
                }
                var slide = full ? OffsetMotion.AnimateTo(0, MotionSpec.Spring(ArcSpring.Smooth)) : Jump(OffsetMotion,0);
                var fade = FadeMotion.AnimateTo(1, fadeIn);
                scrim = ScrimMotion.AnimateTo(1, scrimIn);
                panel = Both(slide, fade);
                break;
            }
            default:
            {
                if (fresh)
                {
                    OffsetMotion.Jump(0);
                    FadeMotion.Jump(0);
                    RiseMotion.Jump(full && _activeEntrance == ModalEntrance.Rise ? 0 : 1);
                    ScrimMotion.Jump(0);
                }
                var rise = _activeEntrance == ModalEntrance.Rise ? RiseMotion.AnimateTo(1, MotionSpec.Spring(ArcSpring.Smooth)) : Jump(RiseMotion,1);
                var fade = FadeMotion.AnimateTo(1, fadeIn);
                scrim = ScrimMotion.AnimateTo(1, scrimIn);
                panel = Both(rise, fade);
                break;
            }
        }
        ApplyPanel();
        ApplyScrim();
        var arrived = await Both(panel, scrim);
        if (arrived && generation == _generation && State == ModalState.Opening)
        {
            SetState(ModalState.Open);
        }
    }

    private async Task RunExit(double velocity)
    {
        var generation = _generation;
        var level = ArcMotion.GetEffectiveLevel(HostCore);
        var full = level == ArcMotionLevel.Full;
        var reduced = level == ArcMotionLevel.Reduced;
        var quick = reduced
            ? MotionSpec.Tween(ArcMotionPresets.Instant, ArcEasings.Standard)
            : MotionSpec.Tween(ArcMotionPresets.Fast, ArcEasings.Standard);
        Task<bool> panel;
        var scrim = _activeEntrance == ModalEntrance.Custom ? Task.FromResult(true) : ScrimMotion.AnimateTo(0, quick);
        switch (_activeEntrance)
        {
            case ModalEntrance.Custom:
                panel = CustomMotion?.Invoke(this, false) ?? Task.FromResult(true);
                break;
            case ModalEntrance.Slide when full:
            {
                // A click or Escape returns the panel with a standard tween; a drag or fling keeps its velocity in a spring of
                // the same length. The shadow fades over the last 35% so it leaves with the panel.
                var extent = Math.Max(PanelExtent, 1);
                var slide = velocity > 0 || _closeReason == DismissReason.Gesture
                    ? OffsetMotion.AnimateTo(extent, MotionSpec.Spring(SpringSpec.FromVisual(ArcMotionPresets.Standard.TotalSeconds, 0)), Math.Max(velocity, 0))
                    : OffsetMotion.AnimateTo(extent, MotionSpec.Tween(ArcMotionPresets.Standard, ArcEasings.Standard));
                var lateFade = MotionSpec.Tween(TimeSpan.FromMilliseconds(ArcMotionPresets.Standard.TotalMilliseconds * 0.35),
                    s_linear, TimeSpan.FromMilliseconds(ArcMotionPresets.Standard.TotalMilliseconds * 0.65));
                panel = Both(slide, FadeMotion.AnimateTo(0, lateFade));
                break;
            }
            case ModalEntrance.Rise when full:
                panel = Both(RiseMotion.AnimateTo(0.5, quick), FadeMotion.AnimateTo(0, quick));
                break;
            default:
                panel = FadeMotion.AnimateTo(0, quick);
                break;
        }
        var done = await Both(panel, scrim);
        if (done && generation == _generation && State == ModalState.Closing)
        {
            Unmount(raise: true);
        }
    }

    private static readonly Easing s_linear = new LinearEasing();

    private static Task<bool> Jump(MotionValue<double> value, double target)
    {
        value.Jump(target);
        return Task.FromResult(true);
    }

    private static async Task<bool> Both(Task<bool> a, Task<bool> b)
    {
        var first = await a;
        var second = await b;
        return first && second;
    }

    private void Unmount(bool raise)
    {
        var reason = _closeReason;
        if (_layer is { } layer)
        {
            layer.SizeChanged -= OnLayerSizeChanged;
            if (_host is { } host)
            {
                layer.Children.Remove(host);
            }
        }
        if (_anchorInUse is { } anchor)
        {
            anchor.DetachedFromVisualTree -= OnAnchorDetached;
        }
        if (_topLevel is { } topLevel)
        {
            ModalStack.Find(topLevel)?.Remove(this);
        }
        if (_parentedPanel)
        {
            _parentedPanel = false;
            ((ISetLogicalParent)Panel).SetParent(null);
        }
        _layer = null;
        _blurTargetCache = null;
        _topLevel = null;
        _anchorInUse = null;
        _restoreFocus = null;
        _generation++;
        SetState(ModalState.Closed);
        if (raise)
        {
            Closed?.Invoke(this, new ModalClosedEventArgs(reason));
        }
    }

    private void OnAnchorDetached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (State == ModalState.Closed)
        {
            return;
        }
        // The owner left the window (page navigated away): remove at once.
        if (IsOpen)
        {
            _closeReason = DismissReason.Programmatic;
        }
        Unmount(raise: true);
    }

    #endregion

    #region Layer

    private static Panel? ResolveLayer(Visual anchor) => ArcOverlayLayer.Find(anchor);

    private void OnLayerSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        UpdateLayerSize();
        LayerSizeChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateLayerSize()
    {
        var size = _layer?.Bounds.Size ?? default;
        if ((size.Width <= 0 || size.Height <= 0) && _layer is ArcOverlayLayer { Host: { } host })
        {
            size = host.Bounds.Size;
        }
        if ((size.Width <= 0 || size.Height <= 0) && _topLevel is not null)
        {
            size = _topLevel.ClientSize;
        }
        var modalHost = HostCore;
        modalHost.LayerSize = size;
        modalHost.Width = size.Width;
        modalHost.Height = size.Height;
        Canvas.SetLeft(modalHost, 0);
        Canvas.SetTop(modalHost, 0);
    }

    #endregion

    #region Visual application

    private bool? _reduceTransparency;

    /// <summary>Clears cached theme-dependent values (such as ReduceTransparency) so the next read reflects the new theme.</summary>
    internal void InvalidateThemeCache() => _reduceTransparency = null;

    /// <summary>Current backdrop blur radius (blur × scrim progress; zero under ReduceTransparency).</summary>
    internal double CurrentBackdropBlur
    {
        get
        {
            if (BackdropBlur <= 0 || _layer is null || BlurTarget is null)
            {
                return 0;
            }
            // Read once per opening (invalidated on theme changes): this runs on every frame of the scrim tween.
            _reduceTransparency ??= _anchorInUse is StyledElement styled
                && styled.TryFindResource(ArcDesignTokens.Key(ArcDesignTokenKind.ReduceTransparency), styled.ActualThemeVariant, out var reduce)
                && reduce is true;
            if (_reduceTransparency is true)
            {
                return 0;
            }
            return BackdropBlur * Math.Clamp(ScrimOpacity, 0, 1);
        }
    }

    /// <summary>Window content under the overlay layer (null inside an <see cref="ArcOverlayHost"/> without a blur target).</summary>
    internal Visual? BlurTarget => _blurTargetCache ??= _layer is ArcOverlayLayer overlayLayer
        ? overlayLayer.Host.BlurTarget
        : _layer is null ? null : ModalStack.FindBlurTarget(_layer);

    private Visual? _blurTargetCache;

    /// <summary>The layer the modal is mounted on (the blurred backdrop goes at its bottom); null when not mounted.</summary>
    internal Panel? MountLayer => _layer;

    private void ApplyScrim()
    {
        var opacity = _activeEntrance == ModalEntrance.Custom ? _manualScrim : ScrimMotion.Value;
        HostCore.Scrim.Opacity = Math.Clamp(opacity, 0, 1);
        if (_topLevel is { } topLevel)
        {
            ModalStack.Find(topLevel)?.UpdateBlur();
        }
    }

    private void ApplyPanel()
    {
        var host = HostCore.PanelHostCore;
        host.Opacity = Math.Clamp(FadeMotion.Value, 0, 1);
        switch (_activeEntrance)
        {
            case ModalEntrance.Rise:
            {
                // Dialog: y 8 → 0 and scale 0.96 → 1 (exit stops at half: y 4, scale 0.98).
                var p = RiseMotion.Value;
                host.SetTransform(new Vector(0, 8 * (1 - p)), 0.96 + 0.04 * p);
                break;
            }
            case ModalEntrance.Slide:
            {
                var d = OffsetMotion.Value;
                var offset = Side switch
                {
                    ModalSide.Left => new Vector(-d, 0),
                    ModalSide.Top => new Vector(0, -d),
                    ModalSide.Bottom => new Vector(0, d),
                    _ => new Vector(d, 0)
                };
                host.SetTransform(offset, 1);
                break;
            }
            default:
                host.SetTransform(default, 1);
                break;
        }
    }

    #endregion

    #region Focus

    /// <summary>True when <paramref name="element"/> is inside this modal (panel or popups opened from it).</summary>
    public bool Contains(IInputElement element)
        => (_host is { } host && ModalStack.IsWithin(host, element)) || ModalStack.IsWithin(Panel, element) ||
           (ContainmentRoot is Visual root && ModalStack.IsWithin(root, element));

    /// <summary>The element initial focus (and the focus trap) sends focus to.</summary>
    public IInputElement? FindFocusTarget()
    {
        if (InitialFocus is { } initial && initial is Visual { IsEffectivelyVisible: true })
        {
            return initial;
        }
        return FocusManager.FindFirstFocusableElement(Panel) ?? (Panel.Focusable ? Panel : HostCore.PanelHostCore);
    }

    private void CaptureFocusOrigin(TopLevel topLevel)
    {
        var focused = topLevel.FocusManager?.GetFocusedElement();
        if (focused is not null && Contains(focused))
        {
            return;
        }
        _restoreFocus = focused;
        _restoreFocusVisible = focused is StyledElement styled && styled.Classes.Contains(":focus-visible");
    }

    private void MoveFocusIn()
    {
        if (FindFocusTarget() is InputElement target)
        {
            target.Focus(KeyboardCaused(target) ? NavigationMethod.Tab : NavigationMethod.Unspecified);
        }
    }

    /// <summary>
    /// Whether the input that opens or closes the modal was a key: the last press or key the window saw, or (before any)
    /// whether the opener showed the keyboard ring. A pointer click never lights the ring up, even on an opener that
    /// had it from earlier keyboard use.
    /// </summary>
    private bool KeyboardCaused(Visual target) => FocusModality.LastWasPointer(target) is { } pointer ? !pointer : _restoreFocusVisible;

    private void ReturnFocus(DismissReason reason)
    {
        if (!RestoreFocus || _restoreFocus is not InputElement target || _topLevel is not { } topLevel)
        {
            return;
        }
        var current = topLevel.FocusManager?.GetFocusedElement();
        if (current is not null && !Contains(current))
        {
            return;
        }
        if (TopLevel.GetTopLevel(target) is not null && target.IsEffectivelyVisible && target.IsEffectivelyEnabled)
        {
            var keyboard = reason == DismissReason.Escape || KeyboardCaused(target);
            target.Focus(keyboard ? NavigationMethod.Tab : NavigationMethod.Unspecified);
        }
    }

    #endregion

    /// <summary>Removes the modal at once (no exit) and releases its resources.</summary>
    public void Dispose()
    {
        if (State != ModalState.Closed)
        {
            Unmount(raise: false);
        }
        _scrim?.Dispose();
        _fade?.Dispose();
        _rise?.Dispose();
        _offset?.Dispose();
    }
}
