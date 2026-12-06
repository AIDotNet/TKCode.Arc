using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Primitives;

using AvaloniaButton = Avalonia.Controls.Button;

namespace TKCode.Arc;

/// <summary>The interactive gesture taught by a <see cref="GestureOnboardingStep"/>.</summary>
public enum GestureKind
{
    /// <summary>Swipe an inbox message row horizontally past the threshold to reveal and trigger Archive.</summary>
    Swipe,

    /// <summary>Press and hold a target while a radial ring fills to open a peek preview and quick actions.</summary>
    PressAndHold,

    /// <summary>Double tap a media card to pop a springy heart burst at the tap point and like the post.</summary>
    DoubleTap,

    /// <summary>Pull an activity feed downward with rubber-band resistance to spin the indicator and load a new row.</summary>
    PullToRefresh
}

/// <summary>
/// One slide of a <see cref="GestureOnboarding"/> carousel: identifies the gesture to practice, the copy shown beside
/// the live stage, the prompt and completion labels, and the step's state.
/// </summary>
public class GestureOnboardingStep : AvaloniaObject
{
    /// <summary>A stable identifier for the step, useful for analytics or persisting learned gestures.</summary>
    public static readonly StyledProperty<string> IdProperty =
        AvaloniaProperty.Register<GestureOnboardingStep, string>(nameof(Id), string.Empty);

    /// <summary>The interactive gesture demonstrated and practiced on this slide.</summary>
    public static readonly StyledProperty<GestureKind> GestureProperty =
        AvaloniaProperty.Register<GestureOnboardingStep, GestureKind>(nameof(Gesture), GestureKind.Swipe);

    /// <summary>Short step label shown in the step list and assistive names; falls back to <see cref="Title"/> when empty.</summary>
    public static readonly StyledProperty<string> LabelProperty =
        AvaloniaProperty.Register<GestureOnboardingStep, string>(nameof(Label), string.Empty);

    /// <summary>Heading shown for this step.</summary>
    public static readonly StyledProperty<string> TitleProperty =
        AvaloniaProperty.Register<GestureOnboardingStep, string>(nameof(Title), string.Empty);

    /// <summary>Supporting explanation shown beneath <see cref="Title"/>.</summary>
    public static readonly StyledProperty<string> DescriptionProperty =
        AvaloniaProperty.Register<GestureOnboardingStep, string>(nameof(Description), string.Empty);

    /// <summary>Action prompt shown until the gesture is performed (for example, "Swipe left to archive").</summary>
    public static readonly StyledProperty<string> HintProperty =
        AvaloniaProperty.Register<GestureOnboardingStep, string>(nameof(Hint), string.Empty);

    /// <summary>Success label shown once the gesture is completed (for example, "Archived").</summary>
    public static readonly StyledProperty<string> CompletedLabelProperty =
        AvaloniaProperty.Register<GestureOnboardingStep, string>(nameof(CompletedLabel), string.Empty);

    /// <summary>Whether the user has completed this step's gesture.</summary>
    public static readonly StyledProperty<bool> IsCompletedProperty =
        AvaloniaProperty.Register<GestureOnboardingStep, bool>(nameof(IsCompleted));

    /// <summary>Whether this step can be selected and practiced (default <see langword="true"/>).</summary>
    public static readonly StyledProperty<bool> IsEnabledProperty =
        AvaloniaProperty.Register<GestureOnboardingStep, bool>(nameof(IsEnabled), true);

    /// <summary>Whether this step is shown in the carousel (default <see langword="true"/>).</summary>
    public static readonly StyledProperty<bool> IsVisibleProperty =
        AvaloniaProperty.Register<GestureOnboardingStep, bool>(nameof(IsVisible), true);

    /// <summary>Creates an empty onboarding step.</summary>
    public GestureOnboardingStep()
    {
    }

    /// <summary>Creates an onboarding step with its gesture and copy.</summary>
    /// <param name="id">Stable step identifier.</param>
    /// <param name="gesture">The gesture taught on this slide.</param>
    /// <param name="title">The slide heading.</param>
    /// <param name="description">The slide explanation.</param>
    /// <param name="hint">Prompt shown before completion.</param>
    /// <param name="completedLabel">Success text shown after completion.</param>
    /// <param name="label">Optional concise label for the step list; defaults to <paramref name="title"/>.</param>
    public GestureOnboardingStep(
        string id,
        GestureKind gesture,
        string title,
        string description,
        string hint,
        string completedLabel,
        string? label = null)
    {
        Id = id;
        Gesture = gesture;
        Title = title;
        Description = description;
        Hint = hint;
        CompletedLabel = completedLabel;
        Label = label ?? title;
    }

    /// <inheritdoc cref="IdProperty"/>
    public string Id
    {
        get => GetValue(IdProperty);
        set => SetValue(IdProperty, value);
    }

    /// <inheritdoc cref="GestureProperty"/>
    public GestureKind Gesture
    {
        get => GetValue(GestureProperty);
        set => SetValue(GestureProperty, value);
    }

    /// <inheritdoc cref="LabelProperty"/>
    public string Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <inheritdoc cref="TitleProperty"/>
    public string Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <inheritdoc cref="DescriptionProperty"/>
    public string Description
    {
        get => GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    /// <inheritdoc cref="HintProperty"/>
    public string Hint
    {
        get => GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    /// <inheritdoc cref="CompletedLabelProperty"/>
    public string CompletedLabel
    {
        get => GetValue(CompletedLabelProperty);
        set => SetValue(CompletedLabelProperty, value);
    }

    /// <inheritdoc cref="IsCompletedProperty"/>
    public bool IsCompleted
    {
        get => GetValue(IsCompletedProperty);
        set => SetValue(IsCompletedProperty, value);
    }

    /// <inheritdoc cref="IsEnabledProperty"/>
    public bool IsEnabled
    {
        get => GetValue(IsEnabledProperty);
        set => SetValue(IsEnabledProperty, value);
    }

    /// <inheritdoc cref="IsVisibleProperty"/>
    public bool IsVisible
    {
        get => GetValue(IsVisibleProperty);
        set => SetValue(IsVisibleProperty, value);
    }

    internal string EffectiveLabel => string.IsNullOrWhiteSpace(Label) ? Title : Label;

    internal string EffectiveCompletedLabel => string.IsNullOrWhiteSpace(CompletedLabel) ? "Done" : CompletedLabel;
}

/// <summary>Arguments of <see cref="GestureOnboarding.StepCompleted"/>.</summary>
public sealed class GestureOnboardingStepCompletedEventArgs : RoutedEventArgs
{
    /// <summary>Creates event arguments for a completed onboarding step.</summary>
    public GestureOnboardingStepCompletedEventArgs(RoutedEvent routedEvent, object? source, GestureOnboardingStep step, int index)
        : base(routedEvent, source)
    {
        Step = step;
        Index = index;
    }

    /// <summary>The step whose gesture was completed.</summary>
    public GestureOnboardingStep Step { get; }

    /// <summary>The zero-based index of the completed step among the active steps.</summary>
    public int Index { get; }
}

/// <summary>Arguments of <see cref="GestureOnboarding.SelectionChanged"/>.</summary>
public sealed class GestureOnboardingSelectionChangedEventArgs : RoutedEventArgs
{
    /// <summary>Creates event arguments for a slide selection change.</summary>
    public GestureOnboardingSelectionChangedEventArgs(
        RoutedEvent routedEvent,
        object? source,
        int oldIndex,
        int newIndex,
        GestureOnboardingStep? oldStep,
        GestureOnboardingStep? newStep)
        : base(routedEvent, source)
    {
        OldIndex = oldIndex;
        NewIndex = newIndex;
        OldStep = oldStep;
        NewStep = newStep;
    }

    /// <summary>The previous step index.</summary>
    public int OldIndex { get; }

    /// <summary>The newly selected step index.</summary>
    public int NewIndex { get; }

    /// <summary>The previously selected step, or <see langword="null"/> if none.</summary>
    public GestureOnboardingStep? OldStep { get; }

    /// <summary>The newly selected step, or <see langword="null"/> if none.</summary>
    public GestureOnboardingStep? NewStep { get; }
}

/// <summary>
/// Internal action button for <see cref="GestureOnboarding"/> (Previous, Skip, Next/Finish, Replay) with Arc hover/press
/// polish and a lazily allocated <see cref="LazyFocusRing"/> so selective registration needs no dependency on Arc controls.
/// </summary>
[PseudoClasses(PrimaryPseudoClass, SecondaryPseudoClass, GhostPseudoClass, IconPseudoClass)]
internal sealed class GestureOnboardingActionButton : AvaloniaButton
{
    public const string PrimaryPseudoClass = ":primary";
    public const string SecondaryPseudoClass = ":secondary";
    public const string GhostPseudoClass = ":ghost";
    public const string IconPseudoClass = ":icon";

    private LazyFocusRing? _focusRing;

    protected override Type StyleKeyOverride => typeof(GestureOnboardingActionButton);

    internal void SetTone(bool primary, bool ghost, bool iconOnly)
    {
        PseudoClasses.Set(PrimaryPseudoClass, primary);
        PseudoClasses.Set(SecondaryPseudoClass, !primary && !ghost);
        PseudoClasses.Set(GhostPseudoClass, ghost);
        PseudoClasses.Set(IconPseudoClass, iconOnly);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _focusRing ??= new LazyFocusRing(
            this,
            GestureOnboardingTokens.Key(GestureOnboardingTokenKind.FocusRingMargin),
            ArcDesignTokenKind.RadiusPill);
        _focusRing.Attach(AddExtra, RemoveExtra);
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
        var size = base.MeasureOverride(availableSize);
        _focusRing?.Ring?.Measure(availableSize);
        return size;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var size = base.ArrangeOverride(finalSize);
        _focusRing?.Ring?.Arrange(new Rect(size));
        return size;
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
}

/// <summary>
/// One clickable step indicator tab of <see cref="GestureOnboarding"/>: renders as a labelled row with a number/check
/// badge on wide layouts and as an expanding pill/check dot on compact layouts.
/// </summary>
[PseudoClasses(ActivePseudoClass, DonePseudoClass, DotPseudoClass)]
internal sealed class GestureOnboardingStepTab : AvaloniaButton
{
    public const string ActivePseudoClass = ":active";
    public const string DonePseudoClass = ":done";
    public const string DotPseudoClass = ":dot";

    public static readonly StyledProperty<bool> IsActiveProperty =
        AvaloniaProperty.Register<GestureOnboardingStepTab, bool>(nameof(IsActive));

    public static readonly StyledProperty<bool> IsDoneProperty =
        AvaloniaProperty.Register<GestureOnboardingStepTab, bool>(nameof(IsDone));

    public static readonly StyledProperty<bool> IsDotProperty =
        AvaloniaProperty.Register<GestureOnboardingStepTab, bool>(nameof(IsDot));

    public static readonly StyledProperty<string> StepNumberProperty =
        AvaloniaProperty.Register<GestureOnboardingStepTab, string>(nameof(StepNumber), string.Empty);

    public static readonly StyledProperty<string> StepLabelProperty =
        AvaloniaProperty.Register<GestureOnboardingStepTab, string>(nameof(StepLabel), string.Empty);

    private LazyFocusRing? _focusRing;

    public bool IsActive
    {
        get => GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    public bool IsDone
    {
        get => GetValue(IsDoneProperty);
        set => SetValue(IsDoneProperty, value);
    }

    public bool IsDot
    {
        get => GetValue(IsDotProperty);
        set => SetValue(IsDotProperty, value);
    }

    public string StepNumber
    {
        get => GetValue(StepNumberProperty);
        set => SetValue(StepNumberProperty, value);
    }

    public string StepLabel
    {
        get => GetValue(StepLabelProperty);
        set => SetValue(StepLabelProperty, value);
    }

    internal int StepIndex { get; set; }

    internal Action<int>? SelectAction { get; set; }

    protected override Type StyleKeyOverride => typeof(GestureOnboardingStepTab);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsActiveProperty)
        {
            PseudoClasses.Set(ActivePseudoClass, IsActive);
        }
        else if (change.Property == IsDoneProperty)
        {
            PseudoClasses.Set(DonePseudoClass, IsDone);
        }
        else if (change.Property == IsDotProperty)
        {
            PseudoClasses.Set(DotPseudoClass, IsDot);
        }
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _focusRing ??= new LazyFocusRing(
            this,
            GestureOnboardingTokens.Key(GestureOnboardingTokenKind.FocusRingMargin),
            IsDot ? ArcDesignTokenKind.RadiusPill : ArcDesignTokenKind.RadiusStep12);
        _focusRing.Attach(AddExtra, RemoveExtra);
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
        var size = base.MeasureOverride(availableSize);
        _focusRing?.Ring?.Measure(availableSize);
        return size;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var size = base.ArrangeOverride(finalSize);
        _focusRing?.Ring?.Arrange(new Rect(size));
        return size;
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

    protected override AutomationPeer OnCreateAutomationPeer() => new StepTabAutomationPeer(this);

    private sealed class StepTabAutomationPeer : ButtonAutomationPeer, ISelectionItemProvider
    {
        public StepTabAutomationPeer(GestureOnboardingStepTab owner) : base(owner)
        {
        }

        private GestureOnboardingStepTab Tab => (GestureOnboardingStepTab)Owner;

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.TabItem;

        public bool IsSelected => Tab.IsActive;

        public ISelectionProvider? SelectionContainer => null;

        public void Select()
        {
            if (Tab.IsEffectivelyEnabled)
            {
                Tab.SelectAction?.Invoke(Tab.StepIndex);
            }
        }

        public void AddToSelection() => Select();

        public void RemoveFromSelection()
        {
        }
    }
}

/// <summary>
/// Tablist container for <see cref="GestureOnboarding"/> step tabs with Arrow, Home and End keyboard navigation powered
/// by Core's <see cref="ListKeyboardNavigator"/>.
/// </summary>
internal sealed class GestureOnboardingStepStrip : StackPanel
{
    private readonly ListKeyboardNavigator _navigator;

    public GestureOnboardingStepStrip()
    {
        _navigator = new ListKeyboardNavigator(
            () => Children.Count,
            i => i >= 0 && i < Children.Count && Children[i] is GestureOnboardingStepTab { IsVisible: true, IsEffectivelyEnabled: true },
            i => i >= 0 && i < Children.Count && Children[i] is GestureOnboardingStepTab tab ? tab.StepLabel : null);
        AddHandler(KeyDownEvent, OnStripKeyDown, RoutingStrategies.Bubble);
    }

    internal Action<int>? Activated { get; set; }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == OrientationProperty)
        {
            _navigator.Orientation = Orientation == Orientation.Horizontal
                ? NavigationOrientation.Horizontal
                : NavigationOrientation.Vertical;
        }
    }

    private void OnStripKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }
        var current = -1;
        if (e.Source is Visual source)
        {
            for (var i = 0; i < Children.Count; i++)
            {
                if (ReferenceEquals(Children[i], source) || Avalonia.VisualTree.VisualExtensions.IsVisualAncestorOf(Children[i], source))
                {
                    current = i;
                    break;
                }
            }
        }
        if (current < 0)
        {
            return;
        }
        // In a step strip, both Left/Right and Up/Down can step through tabs intuitively.
        var key = e.Key;
        if (Orientation == Orientation.Vertical && (key == Key.Left || key == Key.Right))
        {
            key = key == Key.Right ? Key.Down : Key.Up;
        }
        else if (Orientation == Orientation.Horizontal && (key == Key.Up || key == Key.Down))
        {
            key = key == Key.Down ? Key.Right : Key.Left;
        }
        var next = _navigator.Navigate(current, key);
        if (next is { } target && target >= 0 && target < Children.Count && Children[target] is GestureOnboardingStepTab tab)
        {
            e.Handled = true;
            tab.Focus(NavigationMethod.Directional);
            Activated?.Invoke(tab.StepIndex);
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new StepStripAutomationPeer(this);

    private sealed class StepStripAutomationPeer : ControlAutomationPeer
    {
        public StepStripAutomationPeer(GestureOnboardingStepStrip owner) : base(owner)
        {
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Tab;

        protected override bool IsContentElementCore() => true;

        protected override bool IsControlElementCore() => true;
    }
}
