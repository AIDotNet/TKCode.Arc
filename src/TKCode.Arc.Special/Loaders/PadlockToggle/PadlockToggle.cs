using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Media;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// A skeuomorphic brushed-steel privacy switch drawn as a polished padlock (Arc Padlock toggle, design reference).
/// Click, tap, press Space or Enter, use ArrowDown/ArrowUp, or drag the shackle vertically: locking swings the open
/// shackle back into alignment with its hole until the latch catches and slams it into the body, bouncing and squashing
/// the steel block, igniting the keyhole in the accent (or clear sapphire blue when the theme accent is neutral), sending
/// an accent ring and metallic glint across the face, and rolling the label from <see cref="UnlockedLabel"/> ("Public")
/// to <see cref="LockedLabel"/> ("Private"). Unlocking releases the spring so the shackle pops against its collar and
/// swivels open on its long leg.
/// </summary>
/// <remarks>
/// The entire padlock, its 3D-projected swiveling shackle, metallic light streak, impact bounce, shockwave ring, glint
/// and clipped rolling caption are drawn in <see cref="Render"/> and driven by one 240 Hz sub-stepped
/// <see cref="LiveLoop"/>, which no ControlTheme transition can express. Under reduced motion or motion off the loop
/// never runs and state changes settle immediately.
/// </remarks>
[PseudoClasses(LockedPseudoClass, UnlockedPseudoClass, DraggingPseudoClass, PressedPseudoClass, ReadOnlyPseudoClass)]
public partial class PadlockToggle : TemplatedControl
{
    private const string LockedPseudoClass = ":locked";
    private const string UnlockedPseudoClass = ":unlocked";
    private const string DraggingPseudoClass = ":dragging";
    private const string PressedPseudoClass = ":pressed";
    private const string ReadOnlyPseudoClass = ":readonly";

    /// <summary>Whether the padlock is currently locked (<c>true</c> = Private, <c>false</c> = Public). Two-way bindable.</summary>
    public static readonly StyledProperty<bool> IsLockedProperty =
        AvaloniaProperty.Register<PadlockToggle, bool>(
            nameof(IsLocked),
            defaultValue: false,
            defaultBindingMode: BindingMode.TwoWay,
            enableDataValidation: true);

    /// <summary>Prevents user interaction from changing <see cref="IsLocked"/> while keeping the control focusable; attempts rattle the padlock.</summary>
    public static readonly StyledProperty<bool> IsReadOnlyProperty =
        AvaloniaProperty.Register<PadlockToggle, bool>(nameof(IsReadOnly));

    /// <summary>The state word shown under the padlock while locked (default <c>"Private"</c>).</summary>
    public static readonly StyledProperty<string> LockedLabelProperty =
        AvaloniaProperty.Register<PadlockToggle, string>(nameof(LockedLabel), "Private");

    /// <summary>The state word shown under the padlock while unlocked (default <c>"Public"</c>).</summary>
    public static readonly StyledProperty<string> UnlockedLabelProperty =
        AvaloniaProperty.Register<PadlockToggle, string>(nameof(UnlockedLabel), "Public");

    /// <summary>The description line shown under <see cref="LockedLabel"/> while locked. Set to an empty string to hide it.</summary>
    public static readonly StyledProperty<string> LockedDescriptionProperty =
        AvaloniaProperty.Register<PadlockToggle, string>(nameof(LockedDescription), "Only you and invited members can open it");

    /// <summary>The description line shown under <see cref="UnlockedLabel"/> while unlocked. Set to an empty string to hide it.</summary>
    public static readonly StyledProperty<string> UnlockedDescriptionProperty =
        AvaloniaProperty.Register<PadlockToggle, string>(nameof(UnlockedDescription), "Anyone with the link can view");

    /// <summary>Whether the rolling state word and description line are displayed below the padlock (default <c>true</c>).</summary>
    public static readonly StyledProperty<bool> ShowLabelProperty =
        AvaloniaProperty.Register<PadlockToggle, bool>(nameof(ShowLabel), true);

    /// <summary>The accessible name of the switch. When null or empty, defaults to <see cref="LockedLabel"/> so screen readers announce it as "Private, switch, on/off".</summary>
    public static readonly StyledProperty<string?> LabelProperty =
        AvaloniaProperty.Register<PadlockToggle, string?>(nameof(Label));

    /// <summary>Width of the padlock body in pixels (default 132, clamped to 48..360). Automatically shrinks to at most 56% of narrow containers.</summary>
    public static readonly StyledProperty<double> SizeProperty =
        AvaloniaProperty.Register<PadlockToggle, double>(nameof(Size), 132, coerce: CoerceSize);

    /// <summary>Color of the illuminated keyhole light and lock-impact ring. When null, uses the theme's accent (or a clear blue when the accent is neutral).</summary>
    public static readonly StyledProperty<IBrush?> AccentBrushProperty =
        AvaloniaProperty.Register<PadlockToggle, IBrush?>(nameof(AccentBrush));

    /// <summary>Raised whenever <see cref="IsLocked"/> changes.</summary>
    public static readonly RoutedEvent<PadlockToggleChangedEventArgs> LockedChangedEvent =
        RoutedEvent.Register<PadlockToggle, PadlockToggleChangedEventArgs>(nameof(LockedChanged), RoutingStrategies.Bubble);

    /// <summary>Raised whenever <see cref="IsLocked"/> changes (Arc standard value-change event).</summary>
    public static readonly RoutedEvent<PadlockToggleChangedEventArgs> ValueChangedEvent =
        RoutedEvent.Register<PadlockToggle, PadlockToggleChangedEventArgs>(nameof(ValueChanged), RoutingStrategies.Bubble);

    /// <summary>
    /// Raised at the physical snap moment: when the shackle lands inside the body (<c>IsLocked = true</c>) or strikes
    /// its collar on the way out (<c>IsLocked = false</c>). Ideal for synchronizing click audio or haptics.
    /// </summary>
    public static readonly RoutedEvent<PadlockToggleSnapEventArgs> SnappedEvent =
        RoutedEvent.Register<PadlockToggle, PadlockToggleSnapEventArgs>(nameof(Snapped), RoutingStrategies.Bubble);

    // Theme-bound inks and opacity.
    internal static readonly StyledProperty<IBrush?> SecondaryForegroundProperty =
        AvaloniaProperty.Register<PadlockToggle, IBrush?>(nameof(SecondaryForeground));

    internal static readonly StyledProperty<IBrush?> AccentInkProperty =
        AvaloniaProperty.Register<PadlockToggle, IBrush?>(nameof(AccentInk));

    internal static readonly StyledProperty<double> DisabledOpacityProperty =
        AvaloniaProperty.Register<PadlockToggle, double>(nameof(DisabledOpacity), 0.52);

    private readonly ExplainerAnnouncer _announcer = new();
    private readonly LazyFocusRing _focusRing;
    private bool _attached;
    private bool _fromUserGesture;
    private double _lockW = 132;
    private double _captionWrapWidth = 260;
    private double _labelSlotHeight;
    private double _descSlotHeight;
    private double _captionWidth;
    private Rect _focusRect;

    static PadlockToggle()
    {
        FocusableProperty.OverrideDefaultValue<PadlockToggle>(true);
        ClipToBoundsProperty.OverrideDefaultValue<PadlockToggle>(false);
        AffectsMeasure<PadlockToggle>(
            SizeProperty,
            ShowLabelProperty,
            LockedLabelProperty,
            UnlockedLabelProperty,
            LockedDescriptionProperty,
            UnlockedDescriptionProperty,
            FontFamilyProperty);
        AffectsRender<PadlockToggle>(
            ForegroundProperty,
            SecondaryForegroundProperty,
            AccentBrushProperty,
            AccentInkProperty,
            DisabledOpacityProperty,
            IsEnabledProperty);
    }

    /// <summary>Initializes a new <see cref="PadlockToggle"/> in the unlocked ("Public") state.</summary>
    public PadlockToggle()
    {
        LogicalChildren.Add(_announcer);
        VisualChildren.Add(_announcer);

        _focusRing = new LazyFocusRing(
            this,
            PadlockToggleTokens.Key(PadlockToggleTokenKind.FocusRingMargin),
            PadlockToggleTokens.Key(PadlockToggleTokenKind.FocusRingRadius));
        _focusRing.Attach(AddExtra, RemoveExtra);

        _loop = new LiveLoop(this, OnFrame) { MinimumLevel = ArcMotionLevel.Full };
        InitMotion();
        InitInput();

        PseudoClasses.Set(LockedPseudoClass, false);
        PseudoClasses.Set(UnlockedPseudoClass, true);
        SnapToState(fireSnap: false);

        ResourcesChanged += OnResourcesChanged;
    }

    /// <inheritdoc cref="IsLockedProperty"/>
    public bool IsLocked
    {
        get => GetValue(IsLockedProperty);
        set => SetValue(IsLockedProperty, value);
    }

    /// <inheritdoc cref="IsReadOnlyProperty"/>
    public bool IsReadOnly
    {
        get => GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    /// <inheritdoc cref="LockedLabelProperty"/>
    public string LockedLabel
    {
        get => GetValue(LockedLabelProperty);
        set => SetValue(LockedLabelProperty, value);
    }

    /// <inheritdoc cref="UnlockedLabelProperty"/>
    public string UnlockedLabel
    {
        get => GetValue(UnlockedLabelProperty);
        set => SetValue(UnlockedLabelProperty, value);
    }

    /// <inheritdoc cref="LockedDescriptionProperty"/>
    public string LockedDescription
    {
        get => GetValue(LockedDescriptionProperty);
        set => SetValue(LockedDescriptionProperty, value);
    }

    /// <inheritdoc cref="UnlockedDescriptionProperty"/>
    public string UnlockedDescription
    {
        get => GetValue(UnlockedDescriptionProperty);
        set => SetValue(UnlockedDescriptionProperty, value);
    }

    /// <inheritdoc cref="ShowLabelProperty"/>
    public bool ShowLabel
    {
        get => GetValue(ShowLabelProperty);
        set => SetValue(ShowLabelProperty, value);
    }

    /// <inheritdoc cref="LabelProperty"/>
    public string? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <inheritdoc cref="SizeProperty"/>
    public double Size
    {
        get => GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    /// <inheritdoc cref="AccentBrushProperty"/>
    public IBrush? AccentBrush
    {
        get => GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    /// <inheritdoc cref="LockedChangedEvent"/>
    public event EventHandler<PadlockToggleChangedEventArgs>? LockedChanged
    {
        add => AddHandler(LockedChangedEvent, value);
        remove => RemoveHandler(LockedChangedEvent, value);
    }

    /// <inheritdoc cref="ValueChangedEvent"/>
    public event EventHandler<PadlockToggleChangedEventArgs>? ValueChanged
    {
        add => AddHandler(ValueChangedEvent, value);
        remove => RemoveHandler(ValueChangedEvent, value);
    }

    /// <inheritdoc cref="SnappedEvent"/>
    public event EventHandler<PadlockToggleSnapEventArgs>? Snapped
    {
        add => AddHandler(SnappedEvent, value);
        remove => RemoveHandler(SnappedEvent, value);
    }

    internal IBrush? SecondaryForeground
    {
        get => GetValue(SecondaryForegroundProperty);
        set => SetValue(SecondaryForegroundProperty, value);
    }

    internal IBrush? AccentInk
    {
        get => GetValue(AccentInkProperty);
        set => SetValue(AccentInkProperty, value);
    }

    internal double DisabledOpacity
    {
        get => GetValue(DisabledOpacityProperty);
        set => SetValue(DisabledOpacityProperty, value);
    }

    /// <summary>The hidden polite live region (tests read its history).</summary>
    internal ExplainerAnnouncer Announcer => _announcer;

    /// <summary>Effective padlock body width after responsive shrinking.</summary>
    internal double LockWidth => _lockW;

    /// <summary>The state word currently represented by <see cref="IsLocked"/>.</summary>
    internal string CurrentLabel => IsLocked ? (LockedLabel ?? string.Empty) : (UnlockedLabel ?? string.Empty);

    /// <summary>The description line currently represented by <see cref="IsLocked"/>.</summary>
    internal string CurrentDescription => IsLocked ? (LockedDescription ?? string.Empty) : (UnlockedDescription ?? string.Empty);

    /// <summary>The accessible name announced to assistive technology.</summary>
    internal string AccessibleName => !string.IsNullOrEmpty(Label) ? Label! : (LockedLabel ?? string.Empty);

    private bool IsFocusVisible => IsFocused && Classes.Contains(":focus-visible");

    private bool AcceptsUserInput => IsEffectivelyEnabled && !IsReadOnly;

    /// <summary>Toggles <see cref="IsLocked"/>. Ignored while disabled or read-only (read-only plays a subtle rattle).</summary>
    public void Toggle() => SetLockedFromAction(!IsLocked);

    /// <summary>Locks the padlock (<see cref="IsLocked"/> = <c>true</c>). Ignored when already locked, disabled or read-only.</summary>
    public void Lock() => SetLockedFromAction(true);

    /// <summary>Unlocks the padlock (<see cref="IsLocked"/> = <c>false</c>). Ignored when already unlocked, disabled or read-only.</summary>
    public void Unlock() => SetLockedFromAction(false);

    private void SetLockedFromAction(bool next)
    {
        if (!IsEffectivelyEnabled)
        {
            return;
        }
        if (IsReadOnly)
        {
            PlayRattle();
            return;
        }
        if (next == IsLocked)
        {
            return;
        }
        CommitToggleFromUser(next);
    }

    private void CommitToggleFromUser(bool next)
    {
        if (!AcceptsUserInput || next == IsLocked)
        {
            return;
        }
        var previous = _fromUserGesture;
        _fromUserGesture = true;
        try
        {
            SetCurrentValue(IsLockedProperty, next);
        }
        finally
        {
            _fromUserGesture = previous;
        }
        if (IsLocked == next)
        {
            var desc = CurrentDescription;
            _announcer.Announce(string.IsNullOrEmpty(desc) ? CurrentLabel : CurrentLabel + ". " + desc);
        }
    }

    private void RaiseSnapped(bool isLocked)
    {
        RaiseEvent(new PadlockToggleSnapEventArgs(SnappedEvent, isLocked));
    }

    private static double CoerceSize(AvaloniaObject _, double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return 132;
        }
        return Math.Clamp(value, 48, 360);
    }

    private void OnResourcesChanged(object? sender, ResourcesChangedEventArgs e)
    {
        InvalidateLook();
        InvalidateText();
    }

    private void AddExtra(Control part)
    {
        LogicalChildren.Add(part);
        VisualChildren.Add(part);
        InvalidateMeasure();
    }

    private void RemoveExtra(Control? part)
    {
        if (part is null)
        {
            return;
        }
        LogicalChildren.Remove(part);
        VisualChildren.Remove(part);
    }

    private int _dataContextUpdateDepth;

    protected override void OnDataContextBeginUpdate()
    {
        base.OnDataContextBeginUpdate();
        _dataContextUpdateDepth++;
    }

    protected override void OnDataContextEndUpdate()
    {
        base.OnDataContextEndUpdate();
        if (_dataContextUpdateDepth > 0)
        {
            _dataContextUpdateDepth--;
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        InvalidateLook();
        InvalidateText();
        SnapToState(fireSnap: false);
        if (IsFullMotion)
        {
            Kick();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        CancelInteraction();
        _loop.Stop();
        SnapToState(fireSnap: false);
        DisposeTextLayouts();
        DisposeRenderBitmaps();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        var p = change.Property;
        if (p == IsLockedProperty)
        {
            var oldVal = change.GetOldValue<bool>();
            var newVal = change.GetNewValue<bool>();
            PseudoClasses.Set(LockedPseudoClass, newVal);
            PseudoClasses.Set(UnlockedPseudoClass, !newVal);
            NotifyAutomationToggleChanged(oldVal, newVal);
            RaiseEvent(new PadlockToggleChangedEventArgs(LockedChangedEvent, oldVal, newVal));
            RaiseEvent(new PadlockToggleChangedEventArgs(ValueChangedEvent, oldVal, newVal));
            if (IsLocked == newVal)
            {
                OnLockedStateChanged(newVal, _fromUserGesture);
            }
        }
        else if (p == IsReadOnlyProperty)
        {
            var ro = IsReadOnly;
            PseudoClasses.Set(ReadOnlyPseudoClass, ro);
            if (ro)
            {
                CancelInteraction();
            }
        }
        else if (p == IsEffectivelyEnabledProperty)
        {
            if (!IsEffectivelyEnabled)
            {
                CancelInteraction();
            }
            InvalidateVisual();
        }
        else if (p == ThemeVariantScope.ActualThemeVariantProperty
                 || p == AccentBrushProperty
                 || p == AccentInkProperty)
        {
            InvalidateLook();
        }
        else if (p == LockedLabelProperty
                 || p == UnlockedLabelProperty
                 || p == LockedDescriptionProperty
                 || p == UnlockedDescriptionProperty
                 || p == ShowLabelProperty
                 || p == FontFamilyProperty
                 || p == ForegroundProperty
                 || p == SecondaryForegroundProperty
                 || p == SizeProperty)
        {
            InvalidateText();
        }
        else if (p == ArcMotion.LevelProperty)
        {
            if (!IsFullMotion)
            {
                SnapToState(fireSnap: false);
            }
            else
            {
                Kick();
            }
        }
    }

    private double ComputeLockWidth(double availableWidth)
    {
        var requested = Size;
        if (double.IsInfinity(availableWidth) || availableWidth <= 0)
        {
            return requested;
        }
        var maxFit = availableWidth * ContainerWidthFraction;
        return Math.Clamp(Math.Min(requested, maxFit), Math.Min(24, maxFit), requested);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _announcer.Measure(default);
        _focusRing.Ring?.Measure(availableSize);

        var lockW = ComputeLockWidth(availableSize.Width);
        var stageW = Math.Ceiling(lockW / ContainerWidthFraction);
        var stageH = lockW * StageHeightRatio;
        var descMaxW = ReadTokenDouble(PadlockToggleTokenKind.DescriptionMaxWidth, 260);
        var captionGap = ReadTokenDouble(PadlockToggleTokenKind.CaptionGap, 14);

        double captionW = 0;
        double captionH = 0;
        if (ShowLabel)
        {
            var wrapW = double.IsInfinity(availableSize.Width)
                ? Math.Max(stageW, descMaxW)
                : Math.Max(lockW, Math.Min(availableSize.Width, Math.Max(stageW, descMaxW)));
            var caption = MeasureCaption(lockW, wrapW, out _, out _);
            captionW = caption.Width;
            captionH = caption.Height;
        }

        var desiredW = Math.Ceiling(Math.Max(stageW, captionW));
        if (!double.IsInfinity(availableSize.Width))
        {
            desiredW = Math.Min(availableSize.Width, desiredW);
        }
        var desiredH = Math.Ceiling(stageH + (ShowLabel && captionH > 0 ? captionGap + captionH : 0));
        return new Size(desiredW, desiredH);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _announcer.Arrange(default);

        var lockW = ComputeLockWidth(finalSize.Width);
        if (Math.Abs(lockW - _lockW) > 0.01)
        {
            _lockW = lockW;
            InvalidateLook();
            InvalidateText();
        }

        var descMaxW = ReadTokenDouble(PadlockToggleTokenKind.DescriptionMaxWidth, 260);
        var stageW = Math.Ceiling(_lockW / ContainerWidthFraction);
        var wrapW = Math.Max(_lockW, Math.Min(finalSize.Width, Math.Max(stageW, descMaxW)));
        if (Math.Abs(wrapW - _captionWrapWidth) > 0.5)
        {
            _captionWrapWidth = wrapW;
            InvalidateText();
        }

        if (ShowLabel)
        {
            var cap = MeasureCaption(_lockW, _captionWrapWidth, out _labelSlotHeight, out _descSlotHeight);
            _captionWidth = cap.Width;
        }
        else
        {
            _labelSlotHeight = 0;
            _descSlotHeight = 0;
            _captionWidth = 0;
        }

        var cx = finalSize.Width / 2;
        var focusW = Math.Min(finalSize.Width, Math.Max(_lockW * 1.48, _captionWidth + 24));
        _focusRect = new Rect(cx - (focusW / 2), 0, focusW, finalSize.Height);
        _focusRing.Ring?.Arrange(_focusRect);
        return finalSize;
    }

    private double ReadTokenDouble(PadlockToggleTokenKind kind, double fallback)
        => this.TryFindResource(PadlockToggleTokens.Key(kind), ActualThemeVariant, out var value) && value is double d
            ? d
            : fallback;

    private Color ReadTokenColor(PadlockToggleTokenKind kind, Color fallback)
    {
        if (!this.TryFindResource(PadlockToggleTokens.Key(kind), ActualThemeVariant, out var value))
        {
            return fallback;
        }
        return value switch
        {
            Color c => c,
            ISolidColorBrush b => b.Color,
            _ => fallback
        };
    }

    private BoxShadows ReadTokenShadows(PadlockToggleTokenKind kind, BoxShadows fallback)
        => this.TryFindResource(PadlockToggleTokens.Key(kind), ActualThemeVariant, out var value) && value is BoxShadows s
            ? s
            : fallback;

    // --- accessibility ---

    protected override AutomationPeer OnCreateAutomationPeer() => new PadlockToggleAutomationPeer(this);

    private void NotifyAutomationToggleChanged(bool oldValue, bool newValue)
    {
        if (ControlAutomationPeer.FromElement(this) is { } peer)
        {
            peer.RaisePropertyChangedEvent(
                TogglePatternIdentifiers.ToggleStateProperty,
                oldValue ? ToggleState.On : ToggleState.Off,
                newValue ? ToggleState.On : ToggleState.Off);
        }
    }

    private sealed class PadlockToggleAutomationPeer : ControlAutomationPeer, IToggleProvider
    {
        public PadlockToggleAutomationPeer(PadlockToggle owner)
            : base(owner)
        {
        }

        private PadlockToggle Padlock => (PadlockToggle)Owner;

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

        protected override string GetLocalizedControlTypeCore() => "switch";

        protected override string? GetNameCore()
        {
            var explicitName = AutomationProperties.GetName(Owner);
            if (!string.IsNullOrEmpty(explicitName))
            {
                return explicitName;
            }
            return Padlock.AccessibleName;
        }

        protected override string? GetHelpTextCore()
        {
            var explicitHelp = AutomationProperties.GetHelpText(Owner);
            if (!string.IsNullOrEmpty(explicitHelp))
            {
                return explicitHelp;
            }
            return Padlock.CurrentDescription;
        }

        protected override bool IsControlElementCore() => true;

        protected override bool IsContentElementCore() => true;

        public ToggleState ToggleState => Padlock.IsLocked ? ToggleState.On : ToggleState.Off;

        public void Toggle()
        {
            EnsureEnabled();
            Padlock.Toggle();
        }
    }
}
