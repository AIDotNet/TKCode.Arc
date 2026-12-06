using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>How a <see cref="SpoilerDust"/> conceals its content.</summary>
public enum SpoilerDustMode
{
    /// <summary>
    /// Conceals inline or block text behind a subtle tinted surface and drifting shimmering dust grains without
    /// reflowing layout; tapping blows the dust away while the words fade and unblur in a wave from the touch point.
    /// </summary>
    Text,

    /// <summary>
    /// Conceals an image, card or rich block beneath a static blur, a frosted translucent veil and luminous drifting
    /// dust; tapping opens the veil as a soft-edged circle from the touch point and tapping again closes it back.
    /// </summary>
    Media
}

/// <summary>Data of <see cref="SpoilerDust.RevealedChangedEvent"/>.</summary>
public sealed class SpoilerDustRevealedChangedEventArgs : RoutedEventArgs
{
    internal SpoilerDustRevealedChangedEventArgs(RoutedEvent routedEvent, object source, bool isRevealed, Point? origin)
        : base(routedEvent, source)
    {
        IsRevealed = isRevealed;
        Origin = origin;
    }

    /// <summary>Whether the spoiler is now revealed (<c>true</c>) or concealed (<c>false</c>).</summary>
    public bool IsRevealed { get; }

    /// <summary>
    /// The point in control coordinates from which the reveal or hide wave expanded, or <c>null</c> when triggered
    /// from the center (for example by keyboard activation or a programmatic change without an origin).
    /// </summary>
    public Point? Origin { get; }
}

/// <summary>
/// Shimmering, drifting particle dust that conceals text or media until tapped or activated (Arc Spoiler dust, design
/// reference). While concealed, hundreds of fine motes drift and twinkle inside the rounded bounds and part around a
/// mouse or pen pointer like sand. Tapping launches a radial shockwave from the touch point that blows the dust away as
/// the content uncovers; tapping again settles fresh dust back over it.
/// </summary>
/// <remarks>
/// <see cref="ContentControl.Content"/> keeps its layout size in both states so hiding and revealing never reflows
/// surrounding text or cards. Use <see cref="SpoilerDustMode.Text"/> (the default) for hidden phrases and
/// <see cref="SpoilerDustMode.Media"/> for photos and cards under a frosted veil. Under reduced motion or motion-off
/// the dust remains still and reveals or hides immediately without running a per-frame loop.
/// </remarks>
[TemplatePart(RootPart, typeof(Panel))]
[TemplatePart(ClipPart, typeof(Border))]
[TemplatePart(ContentHostPart, typeof(Border))]
[TemplatePart(ContentPresenterPart, typeof(ContentPresenter))]
[TemplatePart(VeilPart, typeof(Border))]
[TemplatePart(DustPart, typeof(SpoilerDustOverlay))]
[TemplatePart(StatusPart, typeof(TextBlock))]
[PseudoClasses(RevealedPseudoClass, ConcealedPseudoClass, MediaPseudoClass, AnimatingPseudoClass, PausedPseudoClass, ToggleablePseudoClass)]
public partial class SpoilerDust : ContentControl
{
    /// <summary>Name of the outer template panel hosting the clipped content, dust overlay and focus ring.</summary>
    public const string RootPart = "PART_Root";

    /// <summary>Name of the rounded clipping border around the content and frosted veil.</summary>
    public const string ClipPart = "PART_Clip";

    /// <summary>Name of the border wrapping the content presenter for opacity, blur and hit-test shielding.</summary>
    public const string ContentHostPart = "PART_ContentHost";

    /// <summary>Name of the content presenter inside the spoiler.</summary>
    public const string ContentPresenterPart = "PART_ContentPresenter";

    /// <summary>Name of the tinted backdrop or frosted veil drawn over concealed content.</summary>
    public const string VeilPart = "PART_Veil";

    /// <summary>Name of the unclipped dust particle overlay drawn above the veil.</summary>
    public const string DustPart = "PART_Dust";

    /// <summary>Name of the visually hidden polite live region announcing state changes.</summary>
    public const string StatusPart = "PART_Status";

    /// <summary>Pseudo-class active while <see cref="IsRevealed"/> is <c>true</c>.</summary>
    public const string RevealedPseudoClass = ":revealed";

    /// <summary>Pseudo-class active while <see cref="IsRevealed"/> is <c>false</c>.</summary>
    public const string ConcealedPseudoClass = ":concealed";

    /// <summary>Pseudo-class active while <see cref="Mode"/> is <see cref="SpoilerDustMode.Media"/>.</summary>
    public const string MediaPseudoClass = ":media";

    /// <summary>Pseudo-class active while a radial reveal or hide wave is in progress.</summary>
    public const string AnimatingPseudoClass = ":animating";

    /// <summary>Pseudo-class active while <see cref="IsPaused"/> is <c>true</c>.</summary>
    public const string PausedPseudoClass = ":paused";

    /// <summary>Pseudo-class active while <see cref="IsToggleable"/> is <c>true</c>.</summary>
    public const string ToggleablePseudoClass = ":toggleable";

    private const double TapMoveTolerance = 8.0;
    private const ulong PointerVelocityWindowMs = 120;

    /// <summary>
    /// Whether the spoiler content is revealed (<c>true</c>) or concealed under shimmering dust (<c>false</c>). Changing
    /// it from code plays the reveal or hide wave from the center under full motion. Two-way.
    /// </summary>
    public static readonly StyledProperty<bool> IsRevealedProperty =
        AvaloniaProperty.Register<SpoilerDust, bool>(nameof(IsRevealed), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>
    /// Whether clicking, tapping or pressing Enter/Space on a revealed spoiler hides it again (<c>true</c> by default).
    /// When <c>false</c>, user activation only reveals the spoiler and leaves revealed content interactive; calling
    /// <see cref="Hide"/> still conceals it programmatically.
    /// </summary>
    public static readonly StyledProperty<bool> IsToggleableProperty =
        AvaloniaProperty.Register<SpoilerDust, bool>(nameof(IsToggleable), true);

    /// <summary>
    /// How the spoiler conceals its content: <see cref="SpoilerDustMode.Text"/> for inline or block words, or
    /// <see cref="SpoilerDustMode.Media"/> for photos and cards under a frosted veil.
    /// </summary>
    public static readonly StyledProperty<SpoilerDustMode> ModeProperty =
        AvaloniaProperty.Register<SpoilerDust, SpoilerDustMode>(nameof(Mode), SpoilerDustMode.Text);

    /// <summary>
    /// Multiplies how many dust grains cover the spoiler (effective range 0.25 to 2.0, about 0.4 to 1.6 recommended;
    /// 1.0 by default).
    /// </summary>
    public static readonly StyledProperty<double> DensityProperty =
        AvaloniaProperty.Register<SpoilerDust, double>(nameof(Density), 1.0);

    /// <summary>
    /// Multiplies how fast the dust drifts and twinkles while concealed (0 freezes idle motion; 1.0 by default).
    /// </summary>
    public static readonly StyledProperty<double> SpeedProperty =
        AvaloniaProperty.Register<SpoilerDust, double>(nameof(Speed), 1.0);

    /// <summary>
    /// Freezes idle drift and twinkle while concealed (<c>false</c> by default). Reveals, hides and mouse/pen pointer
    /// stirring still animate the dust.
    /// </summary>
    public static readonly StyledProperty<bool> IsPausedProperty =
        AvaloniaProperty.Register<SpoilerDust, bool>(nameof(IsPaused));

    /// <summary>
    /// Brush of the shimmering dust grains. When <c>null</c>, <see cref="SpoilerDustMode.Text"/> follows
    /// <see cref="TemplatedControl.Foreground"/> and <see cref="SpoilerDustMode.Media"/> uses luminous frost-contrast
    /// particles from the theme.
    /// </summary>
    public static readonly StyledProperty<IBrush?> ParticleColorProperty =
        AvaloniaProperty.Register<SpoilerDust, IBrush?>(nameof(ParticleColor));

    /// <summary>
    /// Background tint (<see cref="SpoilerDustMode.Text"/>) or frosted veil fill (<see cref="SpoilerDustMode.Media"/>)
    /// covering concealed content. When <c>null</c>, uses the active theme's <c>SpoilerDust</c> veil tokens.
    /// </summary>
    public static readonly StyledProperty<IBrush?> MaskTintProperty =
        AvaloniaProperty.Register<SpoilerDust, IBrush?>(nameof(MaskTint));

    /// <summary>
    /// Blur radius in pixels applied to concealed <see cref="SpoilerDustMode.Media"/> content and peak unblur radius
    /// during <see cref="SpoilerDustMode.Text"/> reveals (10 by default).
    /// </summary>
    public static readonly StyledProperty<double> BlurRadiusProperty =
        AvaloniaProperty.Register<SpoilerDust, double>(nameof(BlurRadius), 10.0);

    /// <summary>
    /// Short description of what is hidden (for example <c>"door code"</c> or <c>"ending"</c>), used as
    /// <c>"Reveal &lt;label&gt;"</c> for the concealed accessible name and in polite live-region announcements.
    /// </summary>
    public static readonly StyledProperty<string> LabelProperty =
        AvaloniaProperty.Register<SpoilerDust, string>(nameof(Label), "spoiler");

    /// <summary>
    /// Optional quiet hint caption (for example <c>"Tap to reveal"</c>) shown as a frosted pill over concealed dust and
    /// exposed as assistive help text. <c>null</c> by default for pure dust.
    /// </summary>
    public static readonly StyledProperty<string?> HintProperty =
        AvaloniaProperty.Register<SpoilerDust, string?>(nameof(Hint));

    /// <summary>Raised whenever <see cref="IsRevealed"/> changes.</summary>
    public static readonly RoutedEvent<SpoilerDustRevealedChangedEventArgs> RevealedChangedEvent =
        RoutedEvent.Register<SpoilerDust, SpoilerDustRevealedChangedEventArgs>(nameof(RevealedChanged), RoutingStrategies.Bubble);

    private Panel? _root;
    private Border? _contentHost;
    private Border? _veil;
    private SpoilerDustOverlay? _dust;
    private TextBlock? _status;
    private LazyFocusRing? _focusRing;
    private object? _focusRingRadiusKey;
    private SpoilerDustAutomationPeer? _peer;
    private bool? _contentProtected;
    private bool _statusFlip;

    // Pending wave origin supplied by pointer activation or Reveal(origin)/Hide(origin).
    private Point? _pendingOrigin;
    private bool _hasPendingOrigin;

    // Pointer tracking for tap detection and mouse/pen velocity stirring.
    private bool _pointerPressed;
    private int _pointerPressId;
    private Point _pointerPressPoint;
    private Point _lastPointerPos;
    private ulong _lastPointerTimestamp;
    private bool _hasLastPointer;

    static SpoilerDust()
    {
        FocusableProperty.OverrideDefaultValue<SpoilerDust>(true);
        ClipToBoundsProperty.OverrideDefaultValue<SpoilerDust>(false);
    }

    /// <summary>Initializes a new <see cref="SpoilerDust"/> control.</summary>
    public SpoilerDust()
    {
        // Dust drift, twinkle, pointer parting and radial shockwave dispersion are per-frame particle physics that no
        // declarative ControlTheme transition can express.
        _loop = new LiveLoop(this, Step) { MinimumLevel = ArcMotionLevel.Full };
        _loop.RunningChanged += OnLoopRunningChanged;
        ActualThemeVariantChanged += OnActualThemeVariantChanged;
        ResourcesChanged += OnResourcesChanged;
        UpdatePseudoClasses();
    }

    /// <inheritdoc cref="IsRevealedProperty"/>
    public bool IsRevealed
    {
        get => GetValue(IsRevealedProperty);
        set => SetValue(IsRevealedProperty, value);
    }

    /// <inheritdoc cref="IsToggleableProperty"/>
    public bool IsToggleable
    {
        get => GetValue(IsToggleableProperty);
        set => SetValue(IsToggleableProperty, value);
    }

    /// <inheritdoc cref="ModeProperty"/>
    public SpoilerDustMode Mode
    {
        get => GetValue(ModeProperty);
        set => SetValue(ModeProperty, value);
    }

    /// <inheritdoc cref="DensityProperty"/>
    public double Density
    {
        get => GetValue(DensityProperty);
        set => SetValue(DensityProperty, value);
    }

    /// <inheritdoc cref="SpeedProperty"/>
    public double Speed
    {
        get => GetValue(SpeedProperty);
        set => SetValue(SpeedProperty, value);
    }

    /// <inheritdoc cref="IsPausedProperty"/>
    public bool IsPaused
    {
        get => GetValue(IsPausedProperty);
        set => SetValue(IsPausedProperty, value);
    }

    /// <inheritdoc cref="ParticleColorProperty"/>
    public IBrush? ParticleColor
    {
        get => GetValue(ParticleColorProperty);
        set => SetValue(ParticleColorProperty, value);
    }

    /// <inheritdoc cref="MaskTintProperty"/>
    public IBrush? MaskTint
    {
        get => GetValue(MaskTintProperty);
        set => SetValue(MaskTintProperty, value);
    }

    /// <inheritdoc cref="BlurRadiusProperty"/>
    public double BlurRadius
    {
        get => GetValue(BlurRadiusProperty);
        set => SetValue(BlurRadiusProperty, value);
    }

    /// <inheritdoc cref="LabelProperty"/>
    public string Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <inheritdoc cref="HintProperty"/>
    public string? Hint
    {
        get => GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    /// <inheritdoc cref="RevealedChangedEvent"/>
    public event EventHandler<SpoilerDustRevealedChangedEventArgs>? RevealedChanged
    {
        add => AddHandler(RevealedChangedEvent, value);
        remove => RemoveHandler(RevealedChangedEvent, value);
    }

    internal string EffectiveLabel => string.IsNullOrWhiteSpace(Label) ? "spoiler" : Label.Trim();

    internal TextBlock? StatusPartElement => _status;

    /// <summary>
    /// Reveals the concealed content, launching the radial dust shockwave from <paramref name="origin"/> in control
    /// coordinates, or from the center when <paramref name="origin"/> is <c>null</c>.
    /// </summary>
    public void Reveal(Point? origin = null)
    {
        if (IsRevealed)
        {
            return;
        }
        SetRevealedWithOrigin(true, origin);
    }

    /// <summary>
    /// Conceals the content again, settling fresh dust outward from <paramref name="origin"/> in control coordinates,
    /// or from the center when <paramref name="origin"/> is <c>null</c>.
    /// </summary>
    public void Hide(Point? origin = null)
    {
        if (!IsRevealed)
        {
            return;
        }
        SetRevealedWithOrigin(false, origin);
    }

    /// <summary>
    /// Toggles between concealed and revealed states, originating the radial wave from <paramref name="origin"/> or
    /// from the center when <paramref name="origin"/> is <c>null</c>.
    /// </summary>
    public void Toggle(Point? origin = null)
    {
        if (IsRevealed)
        {
            Hide(origin);
        }
        else
        {
            Reveal(origin);
        }
    }

    internal void ActivateByUser(Point? origin)
    {
        if (IsRevealed)
        {
            if (IsToggleable)
            {
                Hide(origin);
            }
        }
        else
        {
            Reveal(origin);
        }
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (_dust is not null)
        {
            _dust.Owner = null;
            _dust.DisposeResources();
        }

        _root = e.NameScope.Find<Panel>(RootPart);
        _contentHost = e.NameScope.Find<Border>(ContentHostPart);
        _veil = e.NameScope.Find<Border>(VeilPart);
        _dust = e.NameScope.Find<SpoilerDustOverlay>(DustPart);
        _status = e.NameScope.Find<TextBlock>(StatusPart);
        _contentProtected = null;

        if (_dust is not null)
        {
            _dust.Owner = this;
        }

        AttachFocusRing();

        _field.IsMedia = Mode == SpoilerDustMode.Media;
        _field.Density = Density;
        _field.Speed = Speed;
        _field.IsPaused = IsPaused;

        if (Bounds.Width >= 1 && Bounds.Height >= 1)
        {
            _field.Configure(Bounds.Width, Bounds.Height, CornerRadius);
        }
        if (!_field.IsTransitioning && (_field.Phase == SpoilerDustPhase.Revealed) != IsRevealed)
        {
            _field.Snap(IsRevealed);
        }

        RefreshAppearance();
        SyncVisuals();
        EnsureLoop();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        RefreshAppearance();
        SyncVisuals();
        EnsureLoop();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _pointerPressed = false;
        _hasLastPointer = false;
        _field.ClearPointer();
        _dust?.DisposeResources();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        _field.Configure(e.NewSize.Width, e.NewSize.Height, CornerRadius);
        SyncVisuals();
        _dust?.InvalidateVisual();
        EnsureLoop();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        var property = change.Property;
        if (property == IsRevealedProperty)
        {
            var revealed = IsRevealed;
            var origin = _hasPendingOrigin ? _pendingOrigin : null;
            UpdatePseudoClasses();

            var ox = (float)(origin?.X ?? Bounds.Width * 0.5);
            var oy = (float)(origin?.Y ?? Bounds.Height * 0.5);
            var animate = CanAnimate();

            if (revealed)
            {
                _field.TriggerReveal(ox, oy, animate);
            }
            else
            {
                _field.TriggerHide(ox, oy, animate);
            }

            SyncVisuals();
            _dust?.InvalidateVisual();
            EnsureLoop();
            AnnounceState(revealed);
            _peer?.NotifyRevealedChanged(!revealed, revealed);
            RaiseEvent(new SpoilerDustRevealedChangedEventArgs(RevealedChangedEvent, this, revealed, origin));
        }
        else if (property == IsToggleableProperty)
        {
            UpdatePseudoClasses();
        }
        else if (property == ModeProperty)
        {
            UpdatePseudoClasses();
            _field.IsMedia = Mode == SpoilerDustMode.Media;
            AttachFocusRing();
            RefreshAppearance();
            SyncVisuals();
            EnsureLoop();
        }
        else if (property == DensityProperty)
        {
            _field.Density = Density;
            _dust?.InvalidateVisual();
            EnsureLoop();
        }
        else if (property == SpeedProperty)
        {
            _field.Speed = Speed;
            EnsureLoop();
        }
        else if (property == IsPausedProperty)
        {
            UpdatePseudoClasses();
            _field.IsPaused = IsPaused;
            EnsureLoop();
        }
        else if (property == BlurRadiusProperty)
        {
            SyncVisuals();
        }
        else if (property == ParticleColorProperty || property == ForegroundProperty
                 || property == FontFamilyProperty)
        {
            RefreshAppearance();
        }
        else if (property == HintProperty)
        {
            RefreshAppearance();
            _peer?.NotifyHelpTextChanged();
        }
        else if (property == LabelProperty)
        {
            _peer?.NotifyNameChanged();
        }
        else if (property == MaskTintProperty)
        {
            SyncVeilTint();
        }
        else if (property == CornerRadiusProperty)
        {
            if (Bounds.Width >= 1 && Bounds.Height >= 1)
            {
                _field.Configure(Bounds.Width, Bounds.Height, CornerRadius);
            }
            _dust?.InvalidateVisual();
        }
        else if (property == ArcMotion.LevelProperty)
        {
            if (!ArcMotion.IsFull(this) && (_field.IsTransitioning || _field.HasStir))
            {
                _field.SnapToTarget();
                SyncVisuals();
                _dust?.InvalidateVisual();
            }
            EnsureLoop();
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _focusRing?.Update();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _focusRing?.Update();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        if (IsRevealed && !IsToggleable)
        {
            return;
        }

        _pointerPressed = true;
        _pointerPressId = e.Pointer.Id;
        _pointerPressPoint = e.GetPosition(this);

        if (e.Pointer.Type != PointerType.Touch)
        {
            Focus(NavigationMethod.Pointer);
            if (!IsRevealed)
            {
                // Intercept concealed presses so hidden text cannot be selected or dragged.
                e.Handled = true;
            }
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        // Touch gestures belong to scrolling; only mouse and pen stir the resting dust.
        if (e.Pointer.Type == PointerType.Touch)
        {
            return;
        }
        if (IsRevealed || _field.IsTransitioning || !ArcMotion.IsFull(this))
        {
            return;
        }

        var pos = e.GetPosition(this);
        var vx = 0.0;
        var vy = 0.0;
        if (_hasLastPointer && e.Timestamp > _lastPointerTimestamp
            && e.Timestamp - _lastPointerTimestamp <= PointerVelocityWindowMs)
        {
            var dtSeconds = (e.Timestamp - _lastPointerTimestamp) / 1000.0;
            vx = (pos.X - _lastPointerPos.X) / dtSeconds;
            vy = (pos.Y - _lastPointerPos.Y) / dtSeconds;
        }
        _lastPointerPos = pos;
        _lastPointerTimestamp = e.Timestamp;
        _hasLastPointer = true;

        _field.Stir((float)pos.X, (float)pos.Y, (float)vx, (float)vy);
        EnsureLoop();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_pointerPressed || e.Pointer.Id != _pointerPressId)
        {
            return;
        }
        _pointerPressed = false;

        if (IsRevealed && !IsToggleable)
        {
            return;
        }

        var pos = e.GetPosition(this);
        var dx = pos.X - _pointerPressPoint.X;
        var dy = pos.Y - _pointerPressPoint.Y;
        var inside = new Rect(Bounds.Size).Contains(pos);
        if (inside && dx * dx + dy * dy <= TapMoveTolerance * TapMoveTolerance)
        {
            if (e.Pointer.Type == PointerType.Touch)
            {
                Focus(NavigationMethod.Pointer);
            }
            ActivateByUser(pos);
            e.Handled = true;
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hasLastPointer = false;
        _field.ClearPointer();
        _dust?.InvalidateVisual();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _pointerPressed = false;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }
        if (e.Key is Key.Enter or Key.Space)
        {
            if (!IsRevealed || IsToggleable)
            {
                ActivateByUser(origin: null);
                e.Handled = true;
            }
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer()
    {
        _peer = new SpoilerDustAutomationPeer(this);
        return _peer;
    }

    private void SetRevealedWithOrigin(bool revealed, Point? origin)
    {
        _pendingOrigin = origin;
        _hasPendingOrigin = true;
        try
        {
            SetCurrentValue(IsRevealedProperty, revealed);
        }
        finally
        {
            _pendingOrigin = null;
            _hasPendingOrigin = false;
        }
    }

    private void UpdatePseudoClasses()
    {
        var revealed = IsRevealed;
        PseudoClasses.Set(RevealedPseudoClass, revealed);
        PseudoClasses.Set(ConcealedPseudoClass, !revealed);
        PseudoClasses.Set(MediaPseudoClass, Mode == SpoilerDustMode.Media);
        PseudoClasses.Set(PausedPseudoClass, IsPaused);
        PseudoClasses.Set(ToggleablePseudoClass, IsToggleable);
    }

    private void AttachFocusRing()
    {
        var radiusKey = Mode == SpoilerDustMode.Media
            ? ArcDesignTokens.Key(ArcDesignTokenKind.RadiusStep21)
            : ArcDesignTokens.Key(ArcDesignTokenKind.RadiusStep9);
        if (_focusRing is not null && ReferenceEquals(_focusRingRadiusKey, radiusKey))
        {
            _focusRing.Attach(_root);
            return;
        }

        _focusRing?.Attach((Panel?)null);
        _focusRingRadiusKey = radiusKey;
        _focusRing = new LazyFocusRing(this, SpoilerDustTokens.Key(SpoilerDustTokenKind.FocusRingMargin), radiusKey);
        _focusRing.Attach(_root);
    }

    private void ApplyContentProtection(Border host, bool concealed)
    {
        if (_contentProtected == concealed)
        {
            return;
        }
        _contentProtected = concealed;
        host.IsHitTestVisible = !concealed;
        KeyboardNavigation.SetTabNavigation(host, concealed ? KeyboardNavigationMode.None : KeyboardNavigationMode.Continue);
        AutomationProperties.SetAccessibilityView(host, concealed ? AccessibilityView.Raw : AccessibilityView.Content);
    }

    private void AnnounceState(bool revealed)
    {
        if (_status is null)
        {
            return;
        }
        var label = EffectiveLabel;
        var capitalized = label.Length > 1
            ? char.ToUpperInvariant(label[0]) + label[1..]
            : char.ToUpperInvariant(label[0]).ToString();
        var message = revealed ? capitalized + " revealed" : capitalized + " hidden";
        // Toggle a trailing space so identical consecutive announcements still register as live-region changes.
        _statusFlip = !_statusFlip;
        _status.Text = _statusFlip ? message : message + " ";
    }

    private void OnLoopRunningChanged(bool running)
    {
        if (!running && !ArcMotion.IsFull(this) && (_field.IsTransitioning || _field.HasStir))
        {
            _field.SnapToTarget();
            SyncVisuals();
            _dust?.InvalidateVisual();
        }
    }

    private void OnActualThemeVariantChanged(object? sender, EventArgs e)
    {
        RefreshAppearance();
    }

    private void OnResourcesChanged(object? sender, ResourcesChangedEventArgs e)
    {
        RefreshAppearance();
    }

    private sealed class SpoilerDustAutomationPeer(SpoilerDust owner) : ContentControlAutomationPeer(owner), IToggleProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

        protected override string? GetNameCore()
        {
            var explicitName = AutomationProperties.GetName(owner);
            if (!string.IsNullOrWhiteSpace(explicitName))
            {
                return explicitName;
            }
            if (!owner.IsRevealed)
            {
                return "Reveal " + owner.EffectiveLabel;
            }
            if (owner.Content is string text && !string.IsNullOrWhiteSpace(text))
            {
                return text;
            }
            if (owner.Content is StyledElement contentObj
                && AutomationProperties.GetName(contentObj) is { Length: > 0 } contentName)
            {
                return contentName;
            }
            if (owner.Content is TextBlock textBlock && !string.IsNullOrWhiteSpace(textBlock.Text))
            {
                return textBlock.Text;
            }
            var baseName = base.GetNameCore();
            return !string.IsNullOrWhiteSpace(baseName) ? baseName : owner.EffectiveLabel;
        }

        protected override IReadOnlyList<AutomationPeer>? GetChildrenCore()
            => owner.IsRevealed ? base.GetChildrenCore() : null;

        protected override string? GetHelpTextCore()
        {
            var explicitHelp = AutomationProperties.GetHelpText(owner);
            if (!string.IsNullOrWhiteSpace(explicitHelp))
            {
                return explicitHelp;
            }
            if (!string.IsNullOrWhiteSpace(owner.Hint))
            {
                return owner.Hint;
            }
            return base.GetHelpTextCore();
        }

        public ToggleState ToggleState => owner.IsRevealed ? ToggleState.On : ToggleState.Off;

        public void Toggle() => owner.ActivateByUser(origin: null);

        public void NotifyRevealedChanged(bool oldRevealed, bool newRevealed)
        {
            InvalidateChildren();
            RaisePropertyChangedEvent(
                TogglePatternIdentifiers.ToggleStateProperty,
                oldRevealed ? ToggleState.On : ToggleState.Off,
                newRevealed ? ToggleState.On : ToggleState.Off);
            RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, null, GetNameCore());
        }

        public void NotifyNameChanged()
        {
            RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, null, GetNameCore());
        }

        public void NotifyHelpTextChanged()
        {
            RaisePropertyChangedEvent(AutomationElementIdentifiers.HelpTextProperty, null, GetHelpTextCore());
        }
    }
}
