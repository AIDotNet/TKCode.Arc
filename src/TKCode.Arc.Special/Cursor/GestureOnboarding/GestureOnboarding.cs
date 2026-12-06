using System.Collections.Specialized;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// An interactive gesture-teaching onboarding carousel (Arc Gesture onboarding). Each slide puts a live mini-interface
/// on a 10:9 stage (an inbox row to swipe, a photo album tile to press and hold, a media post to double tap, and an
/// activity feed to pull to refresh) while a translucent animated hand coach demonstrates the gesture in a seamless loop.
/// Performing the gesture physically answers the scene, checks off the step, and optionally glides to the next slide
/// until a celebratory completion summary closes the tour.
/// </summary>
/// <remarks>
/// Zero-configuration instances ship with four curated slides covering <see cref="GestureKind.Swipe"/>,
/// <see cref="GestureKind.PressAndHold"/>, <see cref="GestureKind.DoubleTap"/> and
/// <see cref="GestureKind.PullToRefresh"/>. Every slide is keyboard-accessible (Left/Delete/Backspace to archive, held
/// Space/Enter to peek and Escape to close, double Enter/Space to like, Down/Enter/Space to refresh, Arrow/Home/End on
/// the step list, Left/Right between slides, and Escape to skip). Under reduced motion or when <see cref="IsPaused"/>
/// is set, the coach freezes in each gesture's canonical key pose and completions land immediately while every
/// interaction continues to work.
/// </remarks>
[TemplatePart(StageFramePart, typeof(Border))]
[TemplatePart(StagePart, typeof(GestureOnboardingStageSurface))]
[TemplatePart(DonePillPart, typeof(Border))]
[TemplatePart(DonePillTextPart, typeof(TextBlock))]
[TemplatePart(EyebrowPart, typeof(TextBlock))]
[TemplatePart(ProgressRingPart, typeof(ArcRing))]
[TemplatePart(TitlePart, typeof(TextBlock))]
[TemplatePart(DescriptionPart, typeof(TextBlock))]
[TemplatePart(PromptBadgePart, typeof(Border))]
[TemplatePart(PromptGlyphPart, typeof(ArcGlyph))]
[TemplatePart(PromptTextPart, typeof(TextBlock))]
[TemplatePart(StepListPart, typeof(Panel))]
[TemplatePart(StepDotsPart, typeof(Panel))]
[TemplatePart(PreviousPart, typeof(Avalonia.Controls.Button))]
[TemplatePart(SkipPart, typeof(Avalonia.Controls.Button))]
[TemplatePart(NextPart, typeof(Avalonia.Controls.Button))]
[TemplatePart(NextTextPart, typeof(TextBlock))]
[TemplatePart(NextGlyphPart, typeof(ArcGlyph))]
[TemplatePart(ReplayPart, typeof(Avalonia.Controls.Button))]
[TemplatePart(SummaryGlyphPart, typeof(StrokeDrawGlyph))]
[TemplatePart(StatusPart, typeof(TextBlock))]
[PseudoClasses(CompactPseudoClass, CompletedPseudoClass, StepDonePseudoClass, NoProgressPseudoClass)]
public partial class GestureOnboarding : TemplatedControl
{
    /// <summary>Template part name of the rounded stage frame.</summary>
    public const string StageFramePart = "PART_StageFrame";
    /// <summary>Template part name of the interactive stage surface.</summary>
    public const string StagePart = "PART_Stage";
    /// <summary>Template part name of the floating completion pill shown over the stage.</summary>
    public const string DonePillPart = "PART_DonePill";
    /// <summary>Template part name of the floating completion pill text.</summary>
    public const string DonePillTextPart = "PART_DonePillText";
    /// <summary>Template part name of the step counter eyebrow.</summary>
    public const string EyebrowPart = "PART_Eyebrow";
    /// <summary>Template part name of the overall completion progress ring.</summary>
    public const string ProgressRingPart = "PART_ProgressRing";
    /// <summary>Template part name of the active slide or summary heading.</summary>
    public const string TitlePart = "PART_Title";
    /// <summary>Template part name of the active slide or summary description.</summary>
    public const string DescriptionPart = "PART_Description";
    /// <summary>Template part name of the prompt / completed status badge.</summary>
    public const string PromptBadgePart = "PART_PromptBadge";
    /// <summary>Template part name of the prompt / completed status icon.</summary>
    public const string PromptGlyphPart = "PART_PromptGlyph";
    /// <summary>Template part name of the prompt / completed status text.</summary>
    public const string PromptTextPart = "PART_PromptText";
    /// <summary>Template part name of the wide-layout labelled step list.</summary>
    public const string StepListPart = "PART_StepList";
    /// <summary>Template part name of the compact-layout dot indicator strip.</summary>
    public const string StepDotsPart = "PART_StepDots";
    /// <summary>Template part name of the Previous slide button.</summary>
    public const string PreviousPart = "PART_Previous";
    /// <summary>Template part name of the Skip button.</summary>
    public const string SkipPart = "PART_Skip";
    /// <summary>Template part name of the Next / Finish primary button.</summary>
    public const string NextPart = "PART_Next";
    /// <summary>Template part name of the Next / Finish button label.</summary>
    public const string NextTextPart = "PART_NextText";
    /// <summary>Template part name of the Next / Finish button icon.</summary>
    public const string NextGlyphPart = "PART_NextGlyph";
    /// <summary>Template part name of the Replay tour button on the completion summary.</summary>
    public const string ReplayPart = "PART_Replay";
    /// <summary>Template part name of the animated summary checkmark glyph.</summary>
    public const string SummaryGlyphPart = "PART_SummaryGlyph";
    /// <summary>Template part name of the polite assistive live region.</summary>
    public const string StatusPart = "PART_Status";
    /// <summary>Pseudo-class active when the control is narrower than <c>CompactWidth</c> (600 px).</summary>
    public const string CompactPseudoClass = ":compact";
    /// <summary>Pseudo-class active while <see cref="IsCompleted"/> is <see langword="true"/>.</summary>
    public const string CompletedPseudoClass = ":completed";
    /// <summary>Pseudo-class active while the current slide's gesture has been completed.</summary>
    public const string StepDonePseudoClass = ":step-done";
    /// <summary>Pseudo-class active while <see cref="ShowProgress"/> is <see langword="false"/>.</summary>
    public const string NoProgressPseudoClass = ":no-progress";

    /// <summary>
    /// The onboarding slides in order. When <see langword="null"/> or empty, the control uses the four default slides
    /// created by <see cref="CreateDefaultSteps"/>.
    /// </summary>
    public static readonly StyledProperty<IList<GestureOnboardingStep>?> StepsProperty =
        AvaloniaProperty.Register<GestureOnboarding, IList<GestureOnboardingStep>?>(nameof(Steps));

    /// <summary>Zero-based index of the active slide within the active steps list.</summary>
    public static readonly StyledProperty<int> CurrentIndexProperty =
        AvaloniaProperty.Register<GestureOnboarding, int>(nameof(CurrentIndex), 0, defaultBindingMode: BindingMode.TwoWay, coerce: CoerceCurrentIndex);

    /// <summary>Whether the tour has reached its final completion celebration summary.</summary>
    public static readonly StyledProperty<bool> IsCompletedProperty =
        AvaloniaProperty.Register<GestureOnboarding, bool>(nameof(IsCompleted), false, defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Whether completing a step automatically advances to the next slide after a short pause (default <see langword="true"/>).</summary>
    public static readonly StyledProperty<bool> AutoAdvanceProperty =
        AvaloniaProperty.Register<GestureOnboarding, bool>(nameof(AutoAdvance), true);

    /// <summary>Whether the Skip control is shown on incomplete slides (default <see langword="true"/>).</summary>
    public static readonly StyledProperty<bool> ShowSkipProperty =
        AvaloniaProperty.Register<GestureOnboarding, bool>(nameof(ShowSkip), true);

    /// <summary>Whether the step list / progress dots and completion ring are shown (default <see langword="true"/>).</summary>
    public static readonly StyledProperty<bool> ShowProgressProperty =
        AvaloniaProperty.Register<GestureOnboarding, bool>(nameof(ShowProgress), true);

    /// <summary>How long the animated coach waits before reappearing after user interaction stops (default 2.4 seconds).</summary>
    public static readonly StyledProperty<TimeSpan> CoachDelayProperty =
        AvaloniaProperty.Register<GestureOnboarding, TimeSpan>(nameof(CoachDelay), TimeSpan.FromMilliseconds(2400), coerce: CoerceCoachDelay);

    /// <summary>Accessible name of the onboarding carousel (default "Gesture onboarding").</summary>
    public static readonly StyledProperty<string> LabelProperty =
        AvaloniaProperty.Register<GestureOnboarding, string>(nameof(Label), "Gesture onboarding");

    /// <summary>Speed multiplier of the animated coach hint; 0 holds the coach in its canonical key pose.</summary>
    public static readonly StyledProperty<double> SpeedProperty =
        AvaloniaProperty.Register<GestureOnboarding, double>(nameof(Speed), 1.0, coerce: CoerceSpeed);

    /// <summary>Holds the animated coach in its key pose mid-gesture while keeping all interactive gestures active.</summary>
    public static readonly StyledProperty<bool> IsPausedProperty =
        AvaloniaProperty.Register<GestureOnboarding, bool>(nameof(IsPaused));

    /// <summary>Optional accent brush overriding ripples, trail, rings, archive tray, heart burst and completion marks.</summary>
    public static readonly StyledProperty<IBrush?> AccentBrushProperty =
        AvaloniaProperty.Register<GestureOnboarding, IBrush?>(nameof(AccentBrush));

    /// <summary>Raised once when a step's gesture is performed or completed.</summary>
    public static readonly RoutedEvent<GestureOnboardingStepCompletedEventArgs> StepCompletedEvent =
        RoutedEvent.Register<GestureOnboarding, GestureOnboardingStepCompletedEventArgs>(nameof(StepCompleted), RoutingStrategies.Bubble);

    /// <summary>Raised when the onboarding tour completes and the summary celebration view appears.</summary>
    public static readonly RoutedEvent<RoutedEventArgs> CompletedEvent =
        RoutedEvent.Register<GestureOnboarding, RoutedEventArgs>(nameof(Completed), RoutingStrategies.Bubble);

    /// <summary>Raised when the user skips a step via the Skip button or Escape key.</summary>
    public static readonly RoutedEvent<RoutedEventArgs> SkippedEvent =
        RoutedEvent.Register<GestureOnboarding, RoutedEventArgs>(nameof(Skipped), RoutingStrategies.Bubble);

    /// <summary>Raised whenever <see cref="CurrentIndex"/> changes.</summary>
    public static readonly RoutedEvent<GestureOnboardingSelectionChangedEventArgs> SelectionChangedEvent =
        RoutedEvent.Register<GestureOnboarding, GestureOnboardingSelectionChangedEventArgs>(nameof(SelectionChanged), RoutingStrategies.Bubble);

    private readonly List<GestureOnboardingStep> _defaultSteps;
    private readonly List<GestureOnboardingStep> _subscribedSteps = new();
    private readonly List<GestureOnboardingStepTab> _listTabs = new();
    private readonly List<GestureOnboardingStepTab> _dotTabs = new();
    private INotifyCollectionChanged? _subscribedCollection;

    private GestureOnboardingStageSurface? _stage;
    private Border? _donePill;
    private TextBlock? _donePillText;
    private TextBlock? _eyebrow;
    private ArcRing? _progressRing;
    private TextBlock? _title;
    private TextBlock? _description;
    private ArcGlyph? _promptGlyph;
    private TextBlock? _promptText;
    private Panel? _stepList;
    private Panel? _stepDots;
    private Avalonia.Controls.Button? _previousButton;
    private Avalonia.Controls.Button? _skipButton;
    private Avalonia.Controls.Button? _nextButton;
    private TextBlock? _nextText;
    private ArcGlyph? _nextGlyph;
    private Avalonia.Controls.Button? _replayButton;
    private StrokeDrawGlyph? _summaryGlyph;
    private TextBlock? _status;

    private DispatcherTimer? _autoAdvanceTimer;
    private int _announceCount;
    private bool _suppressSelectionEvent;
    private bool _templateApplied;

    static GestureOnboarding()
    {
        FocusableProperty.OverrideDefaultValue<GestureOnboarding>(false);
    }

    /// <summary>Creates a <see cref="GestureOnboarding"/> carousel initialized with the four default gesture slides.</summary>
    public GestureOnboarding()
    {
        _defaultSteps = new List<GestureOnboardingStep>(CreateDefaultSteps());
        SubscribeStepList(_defaultSteps);
        AddHandler(KeyDownEvent, OnCarouselKeyDown, RoutingStrategies.Bubble);
    }

    /// <inheritdoc cref="StepCompletedEvent"/>
    public event EventHandler<GestureOnboardingStepCompletedEventArgs>? StepCompleted
    {
        add => AddHandler(StepCompletedEvent, value);
        remove => RemoveHandler(StepCompletedEvent, value);
    }

    /// <inheritdoc cref="CompletedEvent"/>
    public event EventHandler<RoutedEventArgs>? Completed
    {
        add => AddHandler(CompletedEvent, value);
        remove => RemoveHandler(CompletedEvent, value);
    }

    /// <inheritdoc cref="SkippedEvent"/>
    public event EventHandler<RoutedEventArgs>? Skipped
    {
        add => AddHandler(SkippedEvent, value);
        remove => RemoveHandler(SkippedEvent, value);
    }

    /// <inheritdoc cref="SelectionChangedEvent"/>
    public event EventHandler<GestureOnboardingSelectionChangedEventArgs>? SelectionChanged
    {
        add => AddHandler(SelectionChangedEvent, value);
        remove => RemoveHandler(SelectionChangedEvent, value);
    }

    /// <inheritdoc cref="StepsProperty"/>
    public IList<GestureOnboardingStep>? Steps { get => GetValue(StepsProperty); set => SetValue(StepsProperty, value); }

    /// <inheritdoc cref="CurrentIndexProperty"/>
    public int CurrentIndex { get => GetValue(CurrentIndexProperty); set => SetValue(CurrentIndexProperty, value); }

    /// <inheritdoc cref="IsCompletedProperty"/>
    public bool IsCompleted { get => GetValue(IsCompletedProperty); set => SetValue(IsCompletedProperty, value); }

    /// <inheritdoc cref="AutoAdvanceProperty"/>
    public bool AutoAdvance { get => GetValue(AutoAdvanceProperty); set => SetValue(AutoAdvanceProperty, value); }

    /// <inheritdoc cref="ShowSkipProperty"/>
    public bool ShowSkip { get => GetValue(ShowSkipProperty); set => SetValue(ShowSkipProperty, value); }

    /// <inheritdoc cref="ShowProgressProperty"/>
    public bool ShowProgress { get => GetValue(ShowProgressProperty); set => SetValue(ShowProgressProperty, value); }

    /// <inheritdoc cref="CoachDelayProperty"/>
    public TimeSpan CoachDelay { get => GetValue(CoachDelayProperty); set => SetValue(CoachDelayProperty, value); }

    /// <inheritdoc cref="LabelProperty"/>
    public string Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    /// <inheritdoc cref="SpeedProperty"/>
    public double Speed { get => GetValue(SpeedProperty); set => SetValue(SpeedProperty, value); }

    /// <inheritdoc cref="IsPausedProperty"/>
    public bool IsPaused { get => GetValue(IsPausedProperty); set => SetValue(IsPausedProperty, value); }

    /// <inheritdoc cref="AccentBrushProperty"/>
    public IBrush? AccentBrush { get => GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }

    /// <summary>Creates a fresh copy of the four default gesture onboarding slides.</summary>
    public static IReadOnlyList<GestureOnboardingStep> CreateDefaultSteps() =>
    [
        new("swipe", GestureKind.Swipe, "Swipe to archive",
            "Drag a message left past the threshold to tuck it out of your inbox and let the list close up cleanly.",
            "Swipe the unread message left", "Archived", "Swipe"),
        new("press-and-hold", GestureKind.PressAndHold, "Press and hold to peek",
            "Hold down on an item until the ring fills to lift a quick preview and reveal contextual actions.",
            "Press and hold the highlighted photo", "Peek opened", "Press & hold"),
        new("double-tap", GestureKind.DoubleTap, "Double tap to like",
            "Tap twice anywhere on a post to drop a quick reaction without reaching for the toolbar.",
            "Double tap the photo card", "Liked", "Double tap"),
        new("pull-to-refresh", GestureKind.PullToRefresh, "Pull to refresh",
            "Drag the feed downward until the indicator turns active, then release to pull in the latest updates.",
            "Pull the activity feed down", "Refreshed", "Pull to refresh")
    ];

    internal IReadOnlyList<GestureOnboardingStep> EffectiveSteps =>
        Steps is { Count: > 0 } custom ? (IReadOnlyList<GestureOnboardingStep>)custom : _defaultSteps;

    internal GestureOnboardingStageSurface? Stage => _stage;

    internal string LastAnnouncement { get; private set; } = string.Empty;

    internal bool IsCurrentStepCompleted => CurrentStep?.IsCompleted ?? false;

    internal GestureOnboardingStep? CurrentStep
    {
        get
        {
            var steps = EffectiveSteps;
            var idx = CurrentIndex;
            return idx >= 0 && idx < steps.Count ? steps[idx] : null;
        }
    }

    /// <summary>Advances to the next visible enabled slide, or enters the completion summary after the final slide.</summary>
    public void Next()
    {
        StopAutoAdvance();
        var steps = EffectiveSteps;
        if (steps.Count == 0)
        {
            CompleteTour();
            return;
        }
        if (IsCompleted)
        {
            return;
        }
        var nextIndex = FindNextStepIndex(CurrentIndex, direction: 1);
        if (nextIndex >= 0)
        {
            SetCurrentValue(CurrentIndexProperty, nextIndex);
        }
        else
        {
            CompleteTour();
        }
    }

    /// <summary>Moves to the previous visible enabled slide, or returns from the completion summary to the last slide.</summary>
    public void Previous()
    {
        StopAutoAdvance();
        var steps = EffectiveSteps;
        if (steps.Count == 0)
        {
            return;
        }
        if (IsCompleted)
        {
            var last = FindLastStepIndex();
            SetCurrentValue(IsCompletedProperty, false);
            if (last >= 0 && last != CurrentIndex)
            {
                SetCurrentValue(CurrentIndexProperty, last);
            }
            else
            {
                SyncAll(snap: false);
            }
            return;
        }
        var prevIndex = FindNextStepIndex(CurrentIndex, direction: -1);
        if (prevIndex >= 0)
        {
            SetCurrentValue(CurrentIndexProperty, prevIndex);
        }
    }

    /// <summary>Navigates directly to the slide at <paramref name="index"/>.</summary>
    /// <param name="index">Zero-based index in the active steps list.</param>
    public void GoTo(int index)
    {
        StopAutoAdvance();
        var steps = EffectiveSteps;
        if (steps.Count == 0)
        {
            return;
        }
        var clamped = Math.Clamp(index, 0, steps.Count - 1);
        if (!steps[clamped].IsEnabled)
        {
            return;
        }
        if (IsCompleted)
        {
            SetCurrentValue(IsCompletedProperty, false);
        }
        if (clamped != CurrentIndex)
        {
            SetCurrentValue(CurrentIndexProperty, clamped);
        }
        else
        {
            SyncAll(snap: false);
        }
    }

    /// <summary>Completes the currently active step, plays its success state, and triggers auto-advance when enabled.</summary>
    public void CompleteCurrentStep()
    {
        if (IsCompleted || CurrentStep is not { IsEnabled: true } step)
        {
            return;
        }
        _stage?.TriggerCurrentStepSuccess();
        MarkStepCompleted(CurrentIndex, step);
    }

    /// <summary>Resets all steps, live practice stages and completion state, returning to the first slide.</summary>
    public void Reset()
    {
        StopAutoAdvance();
        var steps = EffectiveSteps;
        for (var i = 0; i < steps.Count; i++)
        {
            steps[i].IsCompleted = false;
        }
        _stage?.ResetAll();

        var first = FindFirstStepIndex();
        var targetIndex = first >= 0 ? first : 0;
        if (IsCompleted)
        {
            SetCurrentValue(IsCompletedProperty, false);
        }
        if (CurrentIndex != targetIndex)
        {
            SetCurrentValue(CurrentIndexProperty, targetIndex);
        }
        SyncAll(snap: false);
        AnnounceCurrentSlide();
    }

    internal void Skip()
    {
        if (IsCompleted)
        {
            return;
        }
        StopAutoAdvance();
        RaiseEvent(new RoutedEventArgs(SkippedEvent, this));
        var nextIndex = FindNextStepIndex(CurrentIndex, direction: 1);
        if (nextIndex >= 0)
        {
            SetCurrentValue(CurrentIndexProperty, nextIndex);
        }
        else
        {
            CompleteTour();
        }
    }

    internal void StepSimulation(double seconds)
    {
        _stage?.Step(seconds);
    }

    internal void NotifyGestureCompleted(int visibleSlideIndex)
    {
        var visible = VisibleStepsWithIndices();
        if (visibleSlideIndex < 0 || visibleSlideIndex >= visible.Count)
        {
            return;
        }
        var (stepIndex, step) = visible[visibleSlideIndex];
        MarkStepCompleted(stepIndex, step);
    }

    private void MarkStepCompleted(int stepIndex, GestureOnboardingStep step)
    {
        var newlyCompleted = !step.IsCompleted;
        if (newlyCompleted)
        {
            step.IsCompleted = true;
        }
        SyncAll(snap: false);

        if (!newlyCompleted)
        {
            return;
        }

        Announce(string.Format(CultureInfo.InvariantCulture, "{0}. Step done.", step.EffectiveCompletedLabel));
        RaiseEvent(new GestureOnboardingStepCompletedEventArgs(StepCompletedEvent, this, step, stepIndex));

        if (AutoAdvance && !IsCompleted && stepIndex == CurrentIndex)
        {
            ScheduleAutoAdvance();
        }
    }

    private void CompleteTour()
    {
        StopAutoAdvance();
        if (!IsCompleted)
        {
            SetCurrentValue(IsCompletedProperty, true);
        }
    }

    private void ScheduleAutoAdvance()
    {
        StopAutoAdvance();
        var delay = ReadToken(GestureOnboardingTokenKind.AutoAdvanceDelay, TimeSpan.FromMilliseconds(1300));
        _autoAdvanceTimer ??= new DispatcherTimer();
        _autoAdvanceTimer.Tick -= OnAutoAdvanceTick;
        _autoAdvanceTimer.Tick += OnAutoAdvanceTick;
        _autoAdvanceTimer.Interval = delay;
        _autoAdvanceTimer.Start();
    }

    private void StopAutoAdvance()
    {
        if (_autoAdvanceTimer is not null)
        {
            _autoAdvanceTimer.Stop();
        }
    }

    private void OnAutoAdvanceTick(object? sender, EventArgs e)
    {
        StopAutoAdvance();
        if (AutoAdvance && !IsCompleted)
        {
            Next();
        }
    }

    // --- Template & lifecycle --------------------------------------------------------------------------------------

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        DetachTemplateParts();

        _stage = e.NameScope.Find<GestureOnboardingStageSurface>(StagePart);
        _donePill = e.NameScope.Find<Border>(DonePillPart);
        _donePillText = e.NameScope.Find<TextBlock>(DonePillTextPart);
        _eyebrow = e.NameScope.Find<TextBlock>(EyebrowPart);
        _progressRing = e.NameScope.Find<ArcRing>(ProgressRingPart);
        _title = e.NameScope.Find<TextBlock>(TitlePart);
        _description = e.NameScope.Find<TextBlock>(DescriptionPart);
        _promptGlyph = e.NameScope.Find<ArcGlyph>(PromptGlyphPart);
        _promptText = e.NameScope.Find<TextBlock>(PromptTextPart);
        _stepList = e.NameScope.Find<Panel>(StepListPart);
        _stepDots = e.NameScope.Find<Panel>(StepDotsPart);
        _previousButton = e.NameScope.Find<Avalonia.Controls.Button>(PreviousPart);
        _skipButton = e.NameScope.Find<Avalonia.Controls.Button>(SkipPart);
        _nextButton = e.NameScope.Find<Avalonia.Controls.Button>(NextPart);
        _nextText = e.NameScope.Find<TextBlock>(NextTextPart);
        _nextGlyph = e.NameScope.Find<ArcGlyph>(NextGlyphPart);
        _replayButton = e.NameScope.Find<Avalonia.Controls.Button>(ReplayPart);
        _summaryGlyph = e.NameScope.Find<StrokeDrawGlyph>(SummaryGlyphPart);
        _status = e.NameScope.Find<TextBlock>(StatusPart);

        if (_stage is not null)
        {
            _stage.Owner = this;
        }
        if (_status is not null)
        {
            AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        }
        if (_stepList is GestureOnboardingStepStrip listStrip)
        {
            listStrip.Activated = OnStepTabActivated;
        }
        if (_stepDots is GestureOnboardingStepStrip dotStrip)
        {
            dotStrip.Activated = OnStepTabActivated;
        }
        HookButton(_previousButton, OnPreviousClick, primary: false, ghost: false, iconOnly: true);
        HookButton(_skipButton, OnSkipClick, primary: false, ghost: true, iconOnly: false);
        HookButton(_nextButton, OnNextClick, primary: false, ghost: false, iconOnly: false);
        HookButton(_replayButton, OnReplayClick, primary: true, ghost: false, iconOnly: false);

        _templateApplied = true;
        AutomationProperties.SetName(this, Label);
        RebuildStepTabs();
        SyncAll(snap: true);
    }

    private static void HookButton(Avalonia.Controls.Button? button, EventHandler<RoutedEventArgs> handler, bool primary, bool ghost, bool iconOnly)
    {
        if (button is null)
        {
            return;
        }
        if (button is GestureOnboardingActionButton action)
        {
            action.SetTone(primary, ghost, iconOnly);
        }
        button.Click += handler;
    }

    private void DetachTemplateParts()
    {
        if (_stage is not null)
        {
            _stage.Owner = null;
        }
        if (_stepList is GestureOnboardingStepStrip listStrip)
        {
            listStrip.Activated = null;
        }
        if (_stepDots is GestureOnboardingStepStrip dotStrip)
        {
            dotStrip.Activated = null;
        }
        UnhookButton(_previousButton, OnPreviousClick);
        UnhookButton(_skipButton, OnSkipClick);
        UnhookButton(_nextButton, OnNextClick);
        UnhookButton(_replayButton, OnReplayClick);
        ClearStepTabHandlers(_listTabs);
        ClearStepTabHandlers(_dotTabs);
    }

    private static void UnhookButton(Avalonia.Controls.Button? button, EventHandler<RoutedEventArgs> handler)
    {
        if (button is not null)
        {
            button.Click -= handler;
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        StopAutoAdvance();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        var property = change.Property;
        if (property == StepsProperty)
        {
            StopAutoAdvance();
            SubscribeStepList(EffectiveSteps);
            var steps = EffectiveSteps;
            var clamped = steps.Count == 0 ? 0 : Math.Clamp(CurrentIndex, 0, steps.Count - 1);
            if (clamped != CurrentIndex)
            {
                _suppressSelectionEvent = true;
                SetCurrentValue(CurrentIndexProperty, clamped);
                _suppressSelectionEvent = false;
            }
            RebuildStepTabs();
            SyncAll(snap: true);
        }
        else if (property == CurrentIndexProperty)
        {
            StopAutoAdvance();
            var oldIdx = change.GetOldValue<int>();
            var newIdx = change.GetNewValue<int>();
            if (oldIdx != newIdx)
            {
                if (IsCompleted)
                {
                    SetCurrentValue(IsCompletedProperty, false);
                }
                SyncAll(snap: false);
                if (!_suppressSelectionEvent)
                {
                    var steps = EffectiveSteps;
                    var oldStep = oldIdx >= 0 && oldIdx < steps.Count ? steps[oldIdx] : null;
                    var newStep = newIdx >= 0 && newIdx < steps.Count ? steps[newIdx] : null;
                    AnnounceCurrentSlide();
                    RaiseEvent(new GestureOnboardingSelectionChangedEventArgs(
                        SelectionChangedEvent, this, oldIdx, newIdx, oldStep, newStep));
                }
            }
        }
        else if (property == IsCompletedProperty)
        {
            StopAutoAdvance();
            var completed = change.GetNewValue<bool>();
            PseudoClasses.Set(CompletedPseudoClass, completed);
            SyncAll(snap: false);
            if (completed)
            {
                if (_summaryGlyph is not null)
                {
                    if (ArcMotion.IsFull(this) && !IsPaused)
                    {
                        _summaryGlyph.Progress = 0;
                        _ = _summaryGlyph.Play(TimeSpan.FromMilliseconds(420), ArcEasings.Standard);
                    }
                    else
                    {
                        _summaryGlyph.Progress = 1;
                    }
                }
                var (done, total) = CompletionCounts();
                Announce(string.Format(CultureInfo.InvariantCulture, "Onboarding complete. {0} of {1} gestures practiced.", done, total));
                RaiseEvent(new RoutedEventArgs(CompletedEvent, this));
            }
        }
        else if (property == ShowSkipProperty || property == ShowProgressProperty || property == AutoAdvanceProperty)
        {
            if (property == AutoAdvanceProperty && !AutoAdvance)
            {
                StopAutoAdvance();
            }
            PseudoClasses.Set(NoProgressPseudoClass, !ShowProgress);
            SyncAll(snap: false);
        }
        else if (property == LabelProperty)
        {
            AutomationProperties.SetName(this, Label);
        }
        else if (property == SpeedProperty || property == IsPausedProperty || property == AccentBrushProperty ||
                 property == CoachDelayProperty || property == ArcMotion.LevelProperty)
        {
            _stage?.RefreshAppearance();
            ApplyAccentOverrides();
        }
        else if (property == BoundsProperty)
        {
            var width = change.GetNewValue<Rect>().Width;
            var compact = ReadToken(GestureOnboardingTokenKind.CompactWidth, 600.0);
            PseudoClasses.Set(CompactPseudoClass, width > 0 && width < compact);
        }
    }

    // --- Collection & step observation -----------------------------------------------------------------------------

    private void SubscribeStepList(IReadOnlyList<GestureOnboardingStep> list)
    {
        if (_subscribedCollection is not null)
        {
            _subscribedCollection.CollectionChanged -= OnStepsCollectionChanged;
            _subscribedCollection = null;
        }
        for (var i = 0; i < _subscribedSteps.Count; i++)
        {
            _subscribedSteps[i].PropertyChanged -= OnStepPropertyChanged;
        }
        _subscribedSteps.Clear();

        if (list is INotifyCollectionChanged notify)
        {
            _subscribedCollection = notify;
            _subscribedCollection.CollectionChanged += OnStepsCollectionChanged;
        }
        for (var i = 0; i < list.Count; i++)
        {
            var step = list[i];
            step.PropertyChanged += OnStepPropertyChanged;
            _subscribedSteps.Add(step);
        }
    }

    private void OnStepsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        SubscribeStepList(EffectiveSteps);
        var steps = EffectiveSteps;
        if (steps.Count > 0 && CurrentIndex >= steps.Count)
        {
            SetCurrentValue(CurrentIndexProperty, steps.Count - 1);
        }
        RebuildStepTabs();
        SyncAll(snap: true);
    }

    private void OnStepPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == GestureOnboardingStep.IsVisibleProperty ||
            e.Property == GestureOnboardingStep.IsEnabledProperty ||
            e.Property == GestureOnboardingStep.LabelProperty ||
            e.Property == GestureOnboardingStep.TitleProperty)
        {
            RebuildStepTabs();
        }
        SyncAll(snap: false);
    }

    // --- Step tabs & UI sync ---------------------------------------------------------------------------------------

    private void RebuildStepTabs()
    {
        if (!_templateApplied)
        {
            return;
        }
        RebuildTabStrip(_stepList, _listTabs, isDot: false);
        RebuildTabStrip(_stepDots, _dotTabs, isDot: true);
    }

    private void RebuildTabStrip(Panel? strip, List<GestureOnboardingStepTab> cache, bool isDot)
    {
        if (strip is null)
        {
            return;
        }
        ClearStepTabHandlers(cache);
        strip.Children.Clear();

        var visible = VisibleStepsWithIndices();
        for (var i = 0; i < visible.Count; i++)
        {
            var (stepIndex, step) = visible[i];
            var tab = new GestureOnboardingStepTab
            {
                IsDot = isDot,
                StepIndex = stepIndex,
                StepNumber = (i + 1).ToString(CultureInfo.InvariantCulture),
                StepLabel = step.EffectiveLabel,
                IsEnabled = step.IsEnabled,
                SelectAction = OnStepTabActivated
            };
            tab.Click += OnStepTabClick;
            cache.Add(tab);
            strip.Children.Add(tab);
        }
    }

    private void ClearStepTabHandlers(List<GestureOnboardingStepTab> cache)
    {
        for (var i = 0; i < cache.Count; i++)
        {
            cache[i].Click -= OnStepTabClick;
            cache[i].SelectAction = null;
        }
        cache.Clear();
    }

    private void OnStepTabClick(object? sender, RoutedEventArgs e)
    {
        if (sender is GestureOnboardingStepTab tab)
        {
            GoTo(tab.StepIndex);
        }
    }

    private void OnStepTabActivated(int stepIndex)
    {
        GoTo(stepIndex);
    }

    private void OnPreviousClick(object? sender, RoutedEventArgs e) => Previous();

    private void OnSkipClick(object? sender, RoutedEventArgs e) => Skip();

    private void OnNextClick(object? sender, RoutedEventArgs e) => Next();

    private void OnReplayClick(object? sender, RoutedEventArgs e) => Reset();

    private void OnCarouselKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }
        switch (e.Key)
        {
            case Key.Right:
                e.Handled = true;
                Next();
                break;
            case Key.Left:
                e.Handled = true;
                Previous();
                break;
            case Key.Escape:
                if (_stage?.ClosePeekIfOpen() == true)
                {
                    e.Handled = true;
                }
                else if (ShowSkip && !IsCompleted)
                {
                    e.Handled = true;
                    Skip();
                }
                break;
        }
    }

    private void SyncAll(bool snap)
    {
        var visible = VisibleStepsWithIndices();
        var visibleSteps = new List<GestureOnboardingStep>(visible.Count);
        var activeVisibleIndex = -1;
        for (var i = 0; i < visible.Count; i++)
        {
            visibleSteps.Add(visible[i].Step);
            if (visible[i].Index == CurrentIndex)
            {
                activeVisibleIndex = i;
            }
        }
        if (activeVisibleIndex < 0 && visible.Count > 0)
        {
            activeVisibleIndex = 0;
        }

        var completed = IsCompleted;
        var currentStep = activeVisibleIndex >= 0 && activeVisibleIndex < visible.Count
            ? visible[activeVisibleIndex].Step
            : null;
        var stepDone = !completed && (currentStep?.IsCompleted ?? false);

        PseudoClasses.Set(CompletedPseudoClass, completed);
        PseudoClasses.Set(StepDonePseudoClass, stepDone);
        PseudoClasses.Set(NoProgressPseudoClass, !ShowProgress);

        _stage?.SyncSlides(visibleSteps, Math.Max(0, activeVisibleIndex), completed, snap);

        if (!_templateApplied)
        {
            return;
        }

        var (doneCount, totalCount) = CompletionCounts();
        if (_progressRing is not null)
        {
            _progressRing.Value = totalCount > 0 ? doneCount / (double)totalCount : 0;
            _progressRing.IsVisible = ShowProgress;
        }

        if (completed)
        {
            SetText(_eyebrow, "COMPLETE");
            SetText(_title, "You're all set");
            SetText(_description, string.Format(
                CultureInfo.InvariantCulture,
                "You practiced {0} of {1} gestures. Jump to any slide or replay the tour anytime.",
                doneCount,
                totalCount));
            SetVisible(_donePill, false);
        }
        else if (currentStep is not null)
        {
            SetText(_eyebrow, string.Format(CultureInfo.InvariantCulture, "STEP {0} OF {1}", activeVisibleIndex + 1, visible.Count));
            SetText(_title, currentStep.Title);
            SetText(_description, currentStep.Description);
            if (_promptGlyph is not null)
            {
                _promptGlyph.Data = stepDone ? ArcIcons.Check : GlyphFor(currentStep.Gesture);
            }
            SetText(_promptText, stepDone ? currentStep.EffectiveCompletedLabel : currentStep.Hint);
            SetVisible(_donePill, stepDone);
            SetText(_donePillText, currentStep.EffectiveCompletedLabel);
        }

        // Action buttons.
        var hasPrev = completed ? visible.Count > 0 : FindNextStepIndex(CurrentIndex, -1) >= 0;
        var hasNext = FindNextStepIndex(CurrentIndex, 1) >= 0;
        if (_previousButton is not null)
        {
            _previousButton.IsEnabled = hasPrev;
        }
        SetVisible(_skipButton, ShowSkip && !completed && !stepDone);
        if (_nextButton is not null)
        {
            _nextButton.IsVisible = !completed;
            if (_nextButton is GestureOnboardingActionButton nextAction)
            {
                nextAction.SetTone(primary: stepDone || !ShowSkip, ghost: false, iconOnly: false);
            }
            AutomationProperties.SetName(_nextButton, hasNext ? "Next step" : "Finish onboarding");
        }
        SetText(_nextText, hasNext ? "Next" : "Finish");
        if (_nextGlyph is not null)
        {
            _nextGlyph.Data = hasNext ? ArcIcons.ChevronRight : ArcIcons.Check;
        }
        SetVisible(_replayButton, completed);

        SyncTabCache(_listTabs, visible, completed);
        SyncTabCache(_dotTabs, visible, completed);
        UpdateStageAutomation(currentStep, activeVisibleIndex, visible.Count, completed);
        ApplyAccentOverrides();
    }

    private static void SetText(TextBlock? block, string text)
    {
        if (block is not null)
        {
            block.Text = text;
        }
    }

    private static void SetVisible(Control? control, bool visible)
    {
        if (control is not null)
        {
            control.IsVisible = visible;
        }
    }

    private void SyncTabCache(List<GestureOnboardingStepTab> tabs, List<(int Index, GestureOnboardingStep Step)> visible, bool completed)
    {
        var count = Math.Min(tabs.Count, visible.Count);
        for (var i = 0; i < count; i++)
        {
            var (stepIndex, step) = visible[i];
            var tab = tabs[i];
            tab.StepIndex = stepIndex;
            tab.StepNumber = (i + 1).ToString(CultureInfo.InvariantCulture);
            tab.StepLabel = step.EffectiveLabel;
            tab.IsEnabled = step.IsEnabled;
            tab.IsActive = !completed && stepIndex == CurrentIndex;
            tab.IsDone = step.IsCompleted;

            var name = step.IsCompleted
                ? string.Format(CultureInfo.InvariantCulture, "{0} of {1}: {2}, done", i + 1, visible.Count, step.EffectiveLabel)
                : string.Format(CultureInfo.InvariantCulture, "{0} of {1}: {2}", i + 1, visible.Count, step.EffectiveLabel);
            AutomationProperties.SetName(tab, name);
        }
    }

    private void UpdateStageAutomation(GestureOnboardingStep? step, int visibleIndex, int total, bool completed)
    {
        if (_stage is null)
        {
            return;
        }
        if (completed || step is null)
        {
            AutomationProperties.SetName(_stage, "Onboarding complete summary");
            AutomationProperties.SetHelpText(_stage, "Use Replay to practice the gestures again.");
            return;
        }
        var (targetName, help) = step.Gesture switch
        {
            GestureKind.Swipe => (
                "Unread message from Elena Lin: Release 2.4 notes",
                string.Format(CultureInfo.InvariantCulture, "{0}. Keyboard: Left Arrow, Delete, or Backspace.", step.Hint)),
            GestureKind.PressAndHold => (
                "Photo album tile: Alpine dawn",
                string.Format(CultureInfo.InvariantCulture, "{0}. Keyboard: hold Space or Enter, Escape to close.", step.Hint)),
            GestureKind.DoubleTap => (
                "Post by Mina Kim: Kyoto sunset",
                string.Format(CultureInfo.InvariantCulture, "{0}. Keyboard: press Enter or Space twice.", step.Hint)),
            GestureKind.PullToRefresh => (
                "Activity feed",
                string.Format(CultureInfo.InvariantCulture, "{0}. Keyboard: Down Arrow, Enter, or Space.", step.Hint)),
            _ => (step.Title, step.Hint)
        };
        var slidePrefix = string.Format(CultureInfo.InvariantCulture, "{0} of {1}: ", visibleIndex + 1, total);
        AutomationProperties.SetName(_stage, slidePrefix + targetName);
        AutomationProperties.SetHelpText(_stage, help);
    }

    private void ApplyAccentOverrides()
    {
        if (_progressRing is not null)
        {
            if (AccentBrush is { } accent)
            {
                _progressRing.Foreground = accent;
            }
            else
            {
                _progressRing.ClearValue(ArcRing.ForegroundProperty);
            }
        }
    }

    private static Geometry GlyphFor(GestureKind gesture) => gesture switch
    {
        GestureKind.Swipe => ArcIcons.ArrowLeft,
        GestureKind.PressAndHold => ArcIcons.Eye,
        GestureKind.DoubleTap => ArcIcons.Heart,
        GestureKind.PullToRefresh => ArcIcons.ArrowDown,
        _ => ArcIcons.Sparkles
    };

    private void AnnounceCurrentSlide()
    {
        var visible = VisibleStepsWithIndices();
        for (var i = 0; i < visible.Count; i++)
        {
            if (visible[i].Index == CurrentIndex)
            {
                var step = visible[i].Step;
                Announce(string.Format(
                    CultureInfo.InvariantCulture,
                    "Step {0} of {1}: {2}. {3}",
                    i + 1,
                    visible.Count,
                    step.Title,
                    step.IsCompleted ? step.EffectiveCompletedLabel : step.Hint));
                return;
            }
        }
    }

    internal void Announce(string message)
    {
        LastAnnouncement = message;
        if (_status is null)
        {
            return;
        }
        _announceCount++;
        _status.Text = _announceCount % 2 == 0 ? message + "\u200B" : message;
    }

    private List<(int Index, GestureOnboardingStep Step)> VisibleStepsWithIndices()
    {
        var steps = EffectiveSteps;
        var result = new List<(int, GestureOnboardingStep)>(steps.Count);
        for (var i = 0; i < steps.Count; i++)
        {
            if (steps[i].IsVisible)
            {
                result.Add((i, steps[i]));
            }
        }
        return result;
    }

    private (int Done, int Total) CompletionCounts()
    {
        var visible = VisibleStepsWithIndices();
        var done = 0;
        for (var i = 0; i < visible.Count; i++)
        {
            if (visible[i].Step.IsCompleted)
            {
                done++;
            }
        }
        return (done, visible.Count);
    }

    private int FindNextStepIndex(int fromIndex, int direction)
    {
        var steps = EffectiveSteps;
        for (var i = fromIndex + direction; i >= 0 && i < steps.Count; i += direction)
        {
            if (steps[i].IsVisible && steps[i].IsEnabled)
            {
                return i;
            }
        }
        return -1;
    }

    private int FindFirstStepIndex() => FindNextStepIndex(-1, 1);

    private int FindLastStepIndex() => FindNextStepIndex(EffectiveSteps.Count, -1);

    private T ReadToken<T>(GestureOnboardingTokenKind kind, T fallback) =>
        this.TryFindResource(GestureOnboardingTokens.Key(kind), ActualThemeVariant, out var value) && value is T typed
            ? typed
            : fallback;

    private static int CoerceCurrentIndex(AvaloniaObject sender, int value)
    {
        if (sender is GestureOnboarding onboarding)
        {
            var count = onboarding.EffectiveSteps.Count;
            if (count == 0)
            {
                return 0;
            }
            return Math.Clamp(value, 0, count - 1);
        }
        return Math.Max(0, value);
    }

    private static TimeSpan CoerceCoachDelay(AvaloniaObject sender, TimeSpan value) =>
        value < TimeSpan.Zero ? TimeSpan.Zero : value;

    private static double CoerceSpeed(AvaloniaObject sender, double value) =>
        double.IsNaN(value) || value < 0 ? 0 : value;

    protected override AutomationPeer OnCreateAutomationPeer() => new GestureOnboardingAutomationPeer(this);

    private sealed class GestureOnboardingAutomationPeer : ControlAutomationPeer
    {
        public GestureOnboardingAutomationPeer(GestureOnboarding owner) : base(owner)
        {
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

        protected override bool IsContentElementCore() => true;

        protected override bool IsControlElementCore() => true;
    }
}
