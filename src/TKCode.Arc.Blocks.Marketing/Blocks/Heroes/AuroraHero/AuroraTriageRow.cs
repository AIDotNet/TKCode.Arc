using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// One row in the live triage inbox of <see cref="AuroraHero"/>.
/// Acts as a keyboard-accessible button with <see cref="LazyFocusRing"/> when the detail pane is visible,
/// and degrades to a static non-focusable row in narrow layouts so keyboard users never focus an inert item.
/// </summary>
[TemplatePart(RootPart, typeof(Panel))]
[PseudoClasses(SelectedPseudoClass, RoutingPseudoClass, CompactPseudoClass, InteractivePseudoClass)]
internal sealed class AuroraTriageRow : TemplatedControl
{
    public const string RootPart = "PART_Root";
    public const string SelectedPseudoClass = ":selected";
    public const string RoutingPseudoClass = ":routing";
    public const string CompactPseudoClass = ":compact";
    public const string InteractivePseudoClass = ":interactive";

    public static readonly StyledProperty<string?> IssueKeyProperty =
        AvaloniaProperty.Register<AuroraTriageRow, string?>(nameof(IssueKey));

    public static readonly StyledProperty<string?> IssueTitleProperty =
        AvaloniaProperty.Register<AuroraTriageRow, string?>(nameof(IssueTitle));

    public static readonly StyledProperty<string?> TeamNameProperty =
        AvaloniaProperty.Register<AuroraTriageRow, string?>(nameof(TeamName));

    public static readonly StyledProperty<IBrush?> TeamDotBrushProperty =
        AvaloniaProperty.Register<AuroraTriageRow, IBrush?>(nameof(TeamDotBrush));

    public static readonly StyledProperty<string?> PriorityLabelProperty =
        AvaloniaProperty.Register<AuroraTriageRow, string?>(nameof(PriorityLabel));

    public static readonly StyledProperty<BadgeTone> PriorityToneProperty =
        AvaloniaProperty.Register<AuroraTriageRow, BadgeTone>(nameof(PriorityTone));

    public static readonly StyledProperty<string?> TimestampProperty =
        AvaloniaProperty.Register<AuroraTriageRow, string?>(nameof(Timestamp));

    public static readonly StyledProperty<string?> AssigneeDisplayNameProperty =
        AvaloniaProperty.Register<AuroraTriageRow, string?>(nameof(AssigneeDisplayName));

    public static readonly StyledProperty<bool> IsSelectedProperty =
        AvaloniaProperty.Register<AuroraTriageRow, bool>(nameof(IsSelected));

    public static readonly StyledProperty<bool> IsRoutingProperty =
        AvaloniaProperty.Register<AuroraTriageRow, bool>(nameof(IsRouting));

    public static readonly StyledProperty<bool> IsCompactProperty =
        AvaloniaProperty.Register<AuroraTriageRow, bool>(nameof(IsCompact));

    public static readonly StyledProperty<bool> IsInteractiveProperty =
        AvaloniaProperty.Register<AuroraTriageRow, bool>(nameof(IsInteractive), true);

    private static readonly Cursor s_handCursor = new(StandardCursorType.Hand);

    private readonly LazyFocusRing _focusRing;
    private readonly TranslateTransform _dropTranslate = new();
    private MotionValue<double>? _dropProgress;
    private bool _dropFull;

    static AuroraTriageRow()
    {
        ClipToBoundsProperty.OverrideDefaultValue<AuroraTriageRow>(false);
        FocusAdornerProperty.OverrideDefaultValue<AuroraTriageRow>(null);
    }

    public AuroraTriageRow()
    {
        _focusRing = new LazyFocusRing(
            this,
            AuroraHeroTokens.Key(AuroraHeroTokenKind.RowFocusRingMargin),
            AuroraHeroTokens.Key(AuroraHeroTokenKind.RowFocusRingRadius));
        UpdateInteractivity();
    }

    public string? IssueKey { get => GetValue(IssueKeyProperty); set => SetValue(IssueKeyProperty, value); }
    public string? IssueTitle { get => GetValue(IssueTitleProperty); set => SetValue(IssueTitleProperty, value); }
    public string? TeamName { get => GetValue(TeamNameProperty); set => SetValue(TeamNameProperty, value); }
    public IBrush? TeamDotBrush { get => GetValue(TeamDotBrushProperty); set => SetValue(TeamDotBrushProperty, value); }
    public string? PriorityLabel { get => GetValue(PriorityLabelProperty); set => SetValue(PriorityLabelProperty, value); }
    public BadgeTone PriorityTone { get => GetValue(PriorityToneProperty); set => SetValue(PriorityToneProperty, value); }
    public string? Timestamp { get => GetValue(TimestampProperty); set => SetValue(TimestampProperty, value); }
    public string? AssigneeDisplayName { get => GetValue(AssigneeDisplayNameProperty); set => SetValue(AssigneeDisplayNameProperty, value); }
    public bool IsSelected { get => GetValue(IsSelectedProperty); set => SetValue(IsSelectedProperty, value); }
    public bool IsRouting { get => GetValue(IsRoutingProperty); set => SetValue(IsRoutingProperty, value); }
    public bool IsCompact { get => GetValue(IsCompactProperty); set => SetValue(IsCompactProperty, value); }
    public bool IsInteractive { get => GetValue(IsInteractiveProperty); set => SetValue(IsInteractiveProperty, value); }

    /// <summary>Backing triage item represented by this row.</summary>
    internal AuroraHeroTriageItem? Item { get; private set; }

    /// <summary>Raised when the user clicks or presses Enter/Space on this row.</summary>
    internal event Action<AuroraTriageRow>? Activated;

    /// <summary>Raised when arrow/Home/End navigation keys are pressed while this row has focus.</summary>
    internal event Action<AuroraTriageRow, Key>? NavigationRequested;

    /// <summary>Applies item data and current layout flags to this row.</summary>
    internal void BindItem(AuroraHeroTriageItem item, bool isSelected, bool isCompact, bool isInteractive, bool isDark)
    {
        Item = item;
        IssueKey = item.IsRouted ? item.Key : "Routing";
        IssueTitle = item.Title;
        TeamName = item.IsRouted ? item.Team : "Analyzing";
        var hue = AuroraHeroDefaults.ResolveTeamHue(item.Team);
        TeamDotBrush = new ImmutableSolidColorBrush(AuroraHeroDefaults.TeamDotColor(hue, isDark));
        PriorityLabel = item.Priority;
        PriorityTone = AuroraHeroDefaults.PriorityTone(item.Priority);
        Timestamp = item.IsRouted ? item.Timestamp : "Now";
        AssigneeDisplayName = AuroraHeroDefaults.FormatAvatarDisplayName(item);
        IsRouting = !item.IsRouted;
        IsSelected = isSelected && isInteractive;
        IsCompact = isCompact;
        IsInteractive = isInteractive;
        UpdateAutomation();
    }

    /// <summary>Plays a smooth spring drop-in when a newly filed report arrives at the top of the list.</summary>
    internal void PlayDropIn()
    {
        var level = ArcMotion.GetEffectiveLevel(this);
        if (level == ArcMotionLevel.Off || VisualRoot is null)
        {
            Opacity = 1;
            RenderTransform = null;
            return;
        }
        _dropFull = level == ArcMotionLevel.Full;
        if (_dropProgress is null)
        {
            _dropProgress = new MotionValue<double>(this, 0, MotionVectors.Double);
            _dropProgress.Changed += p =>
            {
                var clamped = Math.Clamp(p, 0, 1);
                Opacity = clamped;
                if (_dropFull)
                {
                    if (clamped >= 0.995)
                    {
                        RenderTransform = null;
                    }
                    else
                    {
                        _dropTranslate.Y = -16.0 * (1.0 - clamped);
                        RenderTransform = _dropTranslate;
                    }
                }
            };
        }
        Opacity = 0;
        if (_dropFull)
        {
            _dropTranslate.Y = -16;
            RenderTransform = _dropTranslate;
            _dropProgress.Jump(0);
            _ = _dropProgress.AnimateTo(1, MotionSpec.Spring(SpringSpec.FromVisual(0.36, 0.08)));
        }
        else
        {
            RenderTransform = null;
            _dropProgress.Jump(0);
            _ = _dropProgress.AnimateTo(1, MotionSpec.Tween(ArcMotionPresets.Fast, ArcEasings.Standard));
        }
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        var root = e.NameScope.Find<Panel>(RootPart);
        _focusRing.Attach(root);
        _focusRing.Update();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsSelectedProperty)
        {
            PseudoClasses.Set(SelectedPseudoClass, IsSelected);
            UpdateAutomation();
        }
        else if (change.Property == IsRoutingProperty)
        {
            PseudoClasses.Set(RoutingPseudoClass, IsRouting);
            UpdateAutomation();
        }
        else if (change.Property == IsCompactProperty)
        {
            PseudoClasses.Set(CompactPseudoClass, IsCompact);
        }
        else if (change.Property == IsInteractiveProperty)
        {
            UpdateInteractivity();
            UpdateAutomation();
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _focusRing.Update();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _focusRing.Update();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!IsInteractive || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        e.Handled = true;
        Focus(NavigationMethod.Pointer);
        Activated?.Invoke(this);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!IsInteractive)
        {
            return;
        }
        if (e.Key is Key.Enter or Key.Space)
        {
            e.Handled = true;
            Activated?.Invoke(this);
            return;
        }
        if (e.Key is Key.Up or Key.Down or Key.Home or Key.End)
        {
            e.Handled = true;
            NavigationRequested?.Invoke(this, e.Key);
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _dropProgress?.Stop();
    }

    private void UpdateInteractivity()
    {
        var interactive = IsInteractive;
        PseudoClasses.Set(InteractivePseudoClass, interactive);
        Focusable = interactive;
        IsTabStop = interactive;
        _focusRing.IsAllowed = interactive;
        _focusRing.Update();
        Cursor = interactive ? s_handCursor : Cursor.Default;
        AutomationProperties.SetControlTypeOverride(this, interactive ? AutomationControlType.Button : AutomationControlType.Text);
    }

    private void UpdateAutomation()
    {
        var state = IsRouting ? "Routing" : $"Routed to {TeamName}";
        var key = IsRouting ? "Incoming report" : IssueKey;
        AutomationProperties.SetName(this, $"{key}: {IssueTitle}, {state}, {PriorityLabel} priority");
        AutomationProperties.SetItemStatus(this, IsInteractive && IsSelected ? "Selected" : string.Empty);
    }
}
