using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// A cinematic full-screen hero block where slow rising aurora light ribbons illuminate behind the headline and catch
/// the translucent rim of a frosted glass product window whose live triage inbox routes incoming issues to teams
/// automatically as you watch. Dark mode renders a deep midnight aurora atmosphere; light mode swaps to a luminous
/// dawn palette.
/// </summary>
[TemplatePart(BackdropPart, typeof(AuroraHeroBackdrop))]
[TemplatePart(HeadlinePart, typeof(AuroraHeadlineView))]
[TemplatePart(DescriptionPart, typeof(TextBlock))]
[TemplatePart(ActionsPart, typeof(Panel))]
[TemplatePart(PrimaryActionPart, typeof(Button))]
[TemplatePart(SecondaryActionPart, typeof(Button))]
[TemplatePart(FootnoteSwapPart, typeof(ArcContentSwap))]
[TemplatePart(WindowStagePart, typeof(AuroraHeroWindowStage))]
[TemplatePart(AnnouncerPart, typeof(SiteAnnouncer))]
[PseudoClasses(CompactPseudoClass, NarrowPseudoClass, StackActionsPseudoClass, PrimaryDonePseudoClass, TriagePausedPseudoClass)]
public partial class AuroraHero : TemplatedControl
{
    /// <summary>Template part name for the rising aurora backdrop canvas.</summary>
    public const string BackdropPart = "PART_Backdrop";

    /// <summary>Template part name for the word-by-word revealing display headline.</summary>
    public const string HeadlinePart = "PART_Headline";

    /// <summary>Template part name for the supporting description text block.</summary>
    public const string DescriptionPart = "PART_Description";

    /// <summary>Template part name for the primary and secondary action container.</summary>
    public const string ActionsPart = "PART_Actions";

    /// <summary>Template part name for the primary call-to-action button.</summary>
    public const string PrimaryActionPart = "PART_PrimaryAction";

    /// <summary>Template part name for the secondary call-to-action button.</summary>
    public const string SecondaryActionPart = "PART_SecondaryAction";

    /// <summary>Template part name for the quiet footnote and in-place confirmation swapper.</summary>
    public const string FootnoteSwapPart = "PART_FootnoteSwap";

    /// <summary>Template part name for the frosted glass product window stage.</summary>
    public const string WindowStagePart = "PART_WindowStage";

    /// <summary>Template part name for the polite assistive technology live announcer.</summary>
    public const string AnnouncerPart = "PART_Announcer";

    /// <summary>Set when the hero width is narrower than 760 px.</summary>
    public const string CompactPseudoClass = ":compact";

    /// <summary>Set when the hero width is narrower than 560 px.</summary>
    public const string NarrowPseudoClass = ":narrow";

    /// <summary>Set when the hero width is narrower than 360 px and the action buttons stack full width.</summary>
    public const string StackActionsPseudoClass = ":stack-actions";

    /// <summary>Set once the primary action has settled into its completed confirmation state.</summary>
    public const string PrimaryDonePseudoClass = ":primary-done";

    /// <summary>Set while the automated live triage loop is paused (hover, hidden, off-screen, reduced/off motion, or disabled).</summary>
    public const string TriagePausedPseudoClass = ":triage-paused";

    /// <summary>Headline displayed above the aurora horizon; reveals word by word on load.</summary>
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<AuroraHero, string?>(nameof(Title), AuroraHeroDefaults.Title);

    /// <summary>One supporting sentence displayed under the headline; null hides it.</summary>
    public static readonly StyledProperty<string?> DescriptionProperty =
        AvaloniaProperty.Register<AuroraHero, string?>(nameof(Description), AuroraHeroDefaults.Description);

    /// <summary>Optional frosted eyebrow pill shown above the headline; null or empty hides it.</summary>
    public static readonly StyledProperty<string?> BadgeTextProperty =
        AvaloniaProperty.Register<AuroraHero, string?>(nameof(BadgeText), AuroraHeroDefaults.BadgeText);

    /// <summary>Label of the primary call-to-action button.</summary>
    public static readonly StyledProperty<string?> PrimaryActionLabelProperty =
        AvaloniaProperty.Register<AuroraHero, string?>(nameof(PrimaryActionLabel), AuroraHeroDefaults.PrimaryActionLabel);

    /// <summary>Label the primary action button settles into, with a check glyph, after invocation.</summary>
    public static readonly StyledProperty<string?> PrimaryDoneLabelProperty =
        AvaloniaProperty.Register<AuroraHero, string?>(nameof(PrimaryDoneLabel), AuroraHeroDefaults.PrimaryDoneLabel);

    /// <summary>Label of the secondary action button that files a sample report into the live triage inbox.</summary>
    public static readonly StyledProperty<string?> SecondaryActionLabelProperty =
        AvaloniaProperty.Register<AuroraHero, string?>(nameof(SecondaryActionLabel), AuroraHeroDefaults.SecondaryActionLabel);

    /// <summary>Quiet helper line shown under the actions; replaced in place by confirmation once the primary action runs.</summary>
    public static readonly StyledProperty<string?> FootnoteProperty =
        AvaloniaProperty.Register<AuroraHero, string?>(nameof(Footnote), AuroraHeroDefaults.Footnote);

    /// <summary>Command executed when the primary call-to-action button is pressed.</summary>
    public static readonly StyledProperty<ICommand?> PrimaryActionCommandProperty =
        AvaloniaProperty.Register<AuroraHero, ICommand?>(nameof(PrimaryActionCommand));

    /// <summary>Command executed when the secondary action is pressed or invoked via <see cref="ShortcutKey"/>.</summary>
    public static readonly StyledProperty<ICommand?> SecondaryActionCommandProperty =
        AvaloniaProperty.Register<AuroraHero, ICommand?>(nameof(SecondaryActionCommand));

    /// <summary>Product title shown in the frosted glass window chrome and exposed as the window's accessible name.</summary>
    public static readonly StyledProperty<string?> WindowTitleProperty =
        AvaloniaProperty.Register<AuroraHero, string?>(nameof(WindowTitle), AuroraHeroDefaults.WindowTitle);

    /// <summary>Workspace name shown at the top of the product window sidebar.</summary>
    public static readonly StyledProperty<string?> WorkspaceNameProperty =
        AvaloniaProperty.Register<AuroraHero, string?>(nameof(WorkspaceName), AuroraHeroDefaults.WorkspaceName);

    /// <summary>
    /// Single shortcut key that files a test issue while the hero is visible and focus is not inside a text field.
    /// Set to null or empty to disable the shortcut and hide the keycap hint.
    /// </summary>
    public static readonly StyledProperty<string?> ShortcutKeyProperty =
        AvaloniaProperty.Register<AuroraHero, string?>(nameof(ShortcutKey), AuroraHeroDefaults.ShortcutKey);

    /// <summary>
    /// Custom triage items for the live product window. Items with <see cref="AuroraHeroTriageItem.IsRouted"/> true
    /// populate the inbox immediately; items with <see cref="AuroraHeroTriageItem.IsRouted"/> false form the incoming
    /// report queue. When null or empty, flagship sample issues and incoming reports are used.
    /// </summary>
    public static readonly StyledProperty<IList<AuroraHeroTriageItem>?> TriageItemsProperty =
        AvaloniaProperty.Register<AuroraHero, IList<AuroraHeroTriageItem>?>(nameof(TriageItems));

    /// <summary>Starting count for the product window's routed-today animated counter.</summary>
    public static readonly StyledProperty<int> RoutedTodayProperty =
        AvaloniaProperty.Register<AuroraHero, int>(nameof(RoutedToday), AuroraHeroDefaults.InitialRoutedToday,
            coerce: static (_, v) => Math.Max(0, v));

    /// <summary>Whether the rising aurora light ribbons and specular rim highlight animate continuously.</summary>
    public static readonly StyledProperty<bool> IsAuroraAnimatedProperty =
        AvaloniaProperty.Register<AuroraHero, bool>(nameof(IsAuroraAnimated), true);

    /// <summary>Whether incoming triage reports arrive and route automatically on <see cref="TriageInterval"/>.</summary>
    public static readonly StyledProperty<bool> IsTriageLiveProperty =
        AvaloniaProperty.Register<AuroraHero, bool>(nameof(IsTriageLive), true);

    /// <summary>Delay between automatic incoming triage arrivals when <see cref="IsTriageLive"/> is enabled.</summary>
    public static readonly StyledProperty<TimeSpan> TriageIntervalProperty =
        AvaloniaProperty.Register<AuroraHero, TimeSpan>(nameof(TriageInterval), AuroraHeroDefaults.DefaultTriageInterval,
            coerce: static (_, v) => v < AuroraHeroDefaults.MinTriageInterval ? AuroraHeroDefaults.MinTriageInterval : v);

    /// <summary>Time a newly filed report spends in the shimmering analysis state before routing to its team.</summary>
    public static readonly StyledProperty<TimeSpan> RouteDelayProperty =
        AvaloniaProperty.Register<AuroraHero, TimeSpan>(nameof(RouteDelay), AuroraHeroDefaults.DefaultRouteDelay,
            coerce: static (_, v) => v < TimeSpan.Zero ? TimeSpan.Zero : v);

    /// <summary>Luminous intensity of the aurora curtains and frosted glass rim catch, clamped to 0..1.</summary>
    public static readonly StyledProperty<double> AuroraIntensityProperty =
        AvaloniaProperty.Register<AuroraHero, double>(nameof(AuroraIntensity), 0.85,
            coerce: static (_, v) => double.IsNaN(v) ? 0.85 : Math.Clamp(v, 0, 1));

    /// <summary>Accessible name of the hero landmark when <see cref="Title"/> is not set.</summary>
    public static readonly StyledProperty<string?> LabelProperty =
        AvaloniaProperty.Register<AuroraHero, string?>(nameof(Label), AuroraHeroDefaults.Label);

    /// <summary>Current cumulative count of routed issues shown in the product window header (read-only).</summary>
    public static readonly DirectProperty<AuroraHero, int> RoutedCountProperty =
        AvaloniaProperty.RegisterDirect<AuroraHero, int>(nameof(RoutedCount), o => o.RoutedCount);

    /// <summary>Currently selected triage item displayed in the product window detail pane (read-only).</summary>
    public static readonly DirectProperty<AuroraHero, AuroraHeroTriageItem?> SelectedItemProperty =
        AvaloniaProperty.RegisterDirect<AuroraHero, AuroraHeroTriageItem?>(nameof(SelectedItem), o => o.SelectedItem);

    /// <summary>True once the primary action button has settled into its completed confirmation state (read-only).</summary>
    public static readonly DirectProperty<AuroraHero, bool> IsPrimaryCompletedProperty =
        AvaloniaProperty.RegisterDirect<AuroraHero, bool>(nameof(IsPrimaryCompleted), o => o.IsPrimaryCompleted);

    /// <summary>True while the live automatic triage loop is paused (read-only).</summary>
    public static readonly DirectProperty<AuroraHero, bool> IsTriagePausedProperty =
        AvaloniaProperty.RegisterDirect<AuroraHero, bool>(nameof(IsTriagePaused), o => o.IsTriagePaused);

    /// <summary>Raised when the primary call-to-action button is pressed.</summary>
    public static readonly RoutedEvent<RoutedEventArgs> PrimaryActionInvokedEvent =
        RoutedEvent.Register<AuroraHero, RoutedEventArgs>(nameof(PrimaryActionInvoked), RoutingStrategies.Bubble);

    /// <summary>Raised when the secondary action button is pressed or triggered by <see cref="ShortcutKey"/>.</summary>
    public static readonly RoutedEvent<RoutedEventArgs> SecondaryActionInvokedEvent =
        RoutedEvent.Register<AuroraHero, RoutedEventArgs>(nameof(SecondaryActionInvoked), RoutingStrategies.Bubble);

    /// <summary>Raised whenever an incoming triage report finishes routing to its destination team.</summary>
    public static readonly RoutedEvent<AuroraHeroRoutedEventArgs> TriageItemRoutedEvent =
        RoutedEvent.Register<AuroraHero, AuroraHeroRoutedEventArgs>(nameof(TriageItemRouted), RoutingStrategies.Bubble);

    private AuroraHeroTriageItem? _selectedItem;
    private int _routedCount = AuroraHeroDefaults.InitialRoutedToday;
    private bool _isPrimaryCompleted;
    private bool _isTriagePaused = true;

    static AuroraHero()
    {
        ClipToBoundsProperty.OverrideDefaultValue<AuroraHero>(true);
    }

    /// <summary>Initializes a new <see cref="AuroraHero"/> with default triage items.</summary>
    public AuroraHero()
    {
        InitializeTriageState();
    }

    /// <inheritdoc cref="TitleProperty"/>
    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    /// <inheritdoc cref="DescriptionProperty"/>
    public string? Description { get => GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }

    /// <inheritdoc cref="BadgeTextProperty"/>
    public string? BadgeText { get => GetValue(BadgeTextProperty); set => SetValue(BadgeTextProperty, value); }

    /// <inheritdoc cref="PrimaryActionLabelProperty"/>
    public string? PrimaryActionLabel { get => GetValue(PrimaryActionLabelProperty); set => SetValue(PrimaryActionLabelProperty, value); }

    /// <inheritdoc cref="PrimaryDoneLabelProperty"/>
    public string? PrimaryDoneLabel { get => GetValue(PrimaryDoneLabelProperty); set => SetValue(PrimaryDoneLabelProperty, value); }

    /// <inheritdoc cref="SecondaryActionLabelProperty"/>
    public string? SecondaryActionLabel { get => GetValue(SecondaryActionLabelProperty); set => SetValue(SecondaryActionLabelProperty, value); }

    /// <inheritdoc cref="FootnoteProperty"/>
    public string? Footnote { get => GetValue(FootnoteProperty); set => SetValue(FootnoteProperty, value); }

    /// <inheritdoc cref="PrimaryActionCommandProperty"/>
    public ICommand? PrimaryActionCommand { get => GetValue(PrimaryActionCommandProperty); set => SetValue(PrimaryActionCommandProperty, value); }

    /// <inheritdoc cref="SecondaryActionCommandProperty"/>
    public ICommand? SecondaryActionCommand { get => GetValue(SecondaryActionCommandProperty); set => SetValue(SecondaryActionCommandProperty, value); }

    /// <inheritdoc cref="WindowTitleProperty"/>
    public string? WindowTitle { get => GetValue(WindowTitleProperty); set => SetValue(WindowTitleProperty, value); }

    /// <inheritdoc cref="WorkspaceNameProperty"/>
    public string? WorkspaceName { get => GetValue(WorkspaceNameProperty); set => SetValue(WorkspaceNameProperty, value); }

    /// <inheritdoc cref="ShortcutKeyProperty"/>
    public string? ShortcutKey { get => GetValue(ShortcutKeyProperty); set => SetValue(ShortcutKeyProperty, value); }

    /// <inheritdoc cref="TriageItemsProperty"/>
    public IList<AuroraHeroTriageItem>? TriageItems { get => GetValue(TriageItemsProperty); set => SetValue(TriageItemsProperty, value); }

    /// <inheritdoc cref="RoutedTodayProperty"/>
    public int RoutedToday { get => GetValue(RoutedTodayProperty); set => SetValue(RoutedTodayProperty, value); }

    /// <inheritdoc cref="IsAuroraAnimatedProperty"/>
    public bool IsAuroraAnimated { get => GetValue(IsAuroraAnimatedProperty); set => SetValue(IsAuroraAnimatedProperty, value); }

    /// <inheritdoc cref="IsTriageLiveProperty"/>
    public bool IsTriageLive { get => GetValue(IsTriageLiveProperty); set => SetValue(IsTriageLiveProperty, value); }

    /// <inheritdoc cref="TriageIntervalProperty"/>
    public TimeSpan TriageInterval { get => GetValue(TriageIntervalProperty); set => SetValue(TriageIntervalProperty, value); }

    /// <inheritdoc cref="RouteDelayProperty"/>
    public TimeSpan RouteDelay { get => GetValue(RouteDelayProperty); set => SetValue(RouteDelayProperty, value); }

    /// <inheritdoc cref="AuroraIntensityProperty"/>
    public double AuroraIntensity { get => GetValue(AuroraIntensityProperty); set => SetValue(AuroraIntensityProperty, value); }

    /// <inheritdoc cref="LabelProperty"/>
    public string? Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    /// <inheritdoc cref="RoutedCountProperty"/>
    public int RoutedCount
    {
        get => _routedCount;
        private set => SetAndRaise(RoutedCountProperty, ref _routedCount, value);
    }

    /// <inheritdoc cref="SelectedItemProperty"/>
    public AuroraHeroTriageItem? SelectedItem
    {
        get => _selectedItem;
        private set => SetAndRaise(SelectedItemProperty, ref _selectedItem, value);
    }

    /// <inheritdoc cref="IsPrimaryCompletedProperty"/>
    public bool IsPrimaryCompleted
    {
        get => _isPrimaryCompleted;
        private set
        {
            if (SetAndRaise(IsPrimaryCompletedProperty, ref _isPrimaryCompleted, value))
            {
                PseudoClasses.Set(PrimaryDonePseudoClass, value);
            }
        }
    }

    /// <inheritdoc cref="IsTriagePausedProperty"/>
    public bool IsTriagePaused
    {
        get => _isTriagePaused;
        private set
        {
            if (SetAndRaise(IsTriagePausedProperty, ref _isTriagePaused, value))
            {
                PseudoClasses.Set(TriagePausedPseudoClass, value);
            }
        }
    }

    /// <inheritdoc cref="PrimaryActionInvokedEvent"/>
    public event EventHandler<RoutedEventArgs>? PrimaryActionInvoked
    {
        add => AddHandler(PrimaryActionInvokedEvent, value);
        remove => RemoveHandler(PrimaryActionInvokedEvent, value);
    }

    /// <inheritdoc cref="SecondaryActionInvokedEvent"/>
    public event EventHandler<RoutedEventArgs>? SecondaryActionInvoked
    {
        add => AddHandler(SecondaryActionInvokedEvent, value);
        remove => RemoveHandler(SecondaryActionInvokedEvent, value);
    }

    /// <inheritdoc cref="TriageItemRoutedEvent"/>
    public event EventHandler<AuroraHeroRoutedEventArgs>? TriageItemRouted
    {
        add => AddHandler(TriageItemRoutedEvent, value);
        remove => RemoveHandler(TriageItemRoutedEvent, value);
    }
}
