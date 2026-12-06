using System.Collections.Specialized;
using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

/// <summary>
/// A closing editorial marketing footer featuring a brand intro (small star mark, wordmark heading, tagline and optional
/// headquarters live local clock), responsive navigation link columns, a bottom legal and utility bar (pause toggle and
/// back-to-top button), and a full-bleed oversized wordmark marquee strip that continuously drifts, speeds up and leans
/// dynamically with page scroll velocity, scrubs and flings under a horizontal pointer drag, and slows smoothly to a
/// crawl on hover. Below full motion the marquee settles into a single centered upright wordmark and hides the pause
/// control.
/// </summary>
/// <remarks>
/// Breakpoints follow the footer's own width: at most 880 px stacks the intro above the columns (<see cref="StackedPseudoClass"/>),
/// and at most 560 px switches the link grid to two columns and wraps the legal/utility row (<see cref="NarrowPseudoClass"/>).
/// </remarks>
[TemplatePart(ColumnsPart, typeof(Panel))]
[TemplatePart(LegalPart, typeof(Panel))]
[TemplatePart(StripPart, typeof(FooterMarqueeStrip))]
[TemplatePart(PauseButtonPart, typeof(FooterMarqueePauseButton))]
[TemplatePart(BackToTopButtonPart, typeof(FooterMarqueeBackToTopButton))]
[TemplatePart(AnnouncerPart, typeof(SiteAnnouncer))]
[PseudoClasses(NarrowPseudoClass, StackedPseudoClass, PausedPseudoClass, StaticPseudoClass)]
public partial class FooterMarquee : TemplatedControl
{
    /// <summary>Template part name of the link-column panel.</summary>
    public const string ColumnsPart = "PART_Columns";

    /// <summary>Template part name of the legal-links panel.</summary>
    public const string LegalPart = "PART_Legal";

    /// <summary>Template part name of the kinetic wordmark marquee strip.</summary>
    public const string StripPart = "PART_Strip";

    /// <summary>Template part name of the Pause/Play motion toggle button.</summary>
    public const string PauseButtonPart = "PART_PauseButton";

    /// <summary>Template part name of the Back to top action button.</summary>
    public const string BackToTopButtonPart = "PART_BackToTopButton";

    /// <summary>Template part name of the polite screen-reader announcer.</summary>
    public const string AnnouncerPart = "PART_Announcer";

    /// <summary>Set while the footer width is at most 560 px: two link columns and a stacked legal/utility row.</summary>
    public const string NarrowPseudoClass = ":narrow";

    /// <summary>Set while the footer width is at most 880 px: brand intro stacks above the link columns.</summary>
    public const string StackedPseudoClass = ":stacked";

    /// <summary>Set while <see cref="IsPaused"/> is true.</summary>
    public const string PausedPseudoClass = ":paused";

    /// <summary>Set below full motion: the marquee renders once, still and upright, and the pause toggle is hidden.</summary>
    public const string StaticPseudoClass = ":static";

    internal const double StackedWidth = 880;
    internal const double NarrowWidth = 560;

    #region Public properties & events

    /// <summary>The brand wordmark displayed beside the small brand star and across the giant marquee strip.</summary>
    public static readonly StyledProperty<string> WordmarkProperty =
        AvaloniaProperty.Register<FooterMarquee, string>(nameof(Wordmark), FooterMarqueeDefaults.Wordmark);

    /// <summary>Short positioning line rendered beneath the brand heading; null or empty hides it.</summary>
    public static readonly StyledProperty<string?> TaglineProperty =
        AvaloniaProperty.Register<FooterMarquee, string?>(nameof(Tagline), FooterMarqueeDefaults.Tagline);

    /// <summary>Company name used when composing the default copyright line.</summary>
    public static readonly StyledProperty<string?> CompanyProperty =
        AvaloniaProperty.Register<FooterMarquee, string?>(nameof(Company), FooterMarqueeDefaults.Company);

    /// <summary>Optional copyright year override; null uses the current calendar year.</summary>
    public static readonly StyledProperty<int?> YearProperty =
        AvaloniaProperty.Register<FooterMarquee, int?>(nameof(Year));

    /// <summary>Copyright notice shown at the start of the legal row; set to empty string or null to hide it.</summary>
    public static readonly StyledProperty<string?> CopyrightProperty =
        AvaloniaProperty.Register<FooterMarquee, string?>(nameof(Copyright), FooterMarqueeDefaults.Copyright);

    /// <summary>Headquarters city and time zone shown with a live local clock; set to null to hide it.</summary>
    public static readonly StyledProperty<FooterMarqueeLocation?> LocationProperty =
        AvaloniaProperty.Register<FooterMarquee, FooterMarqueeLocation?>(nameof(Location));

    /// <summary>Navigation link columns; null displays the built-in four-column editorial sample set.</summary>
    public static readonly StyledProperty<IList<FooterMarqueeColumn>?> ColumnsProperty =
        AvaloniaProperty.Register<FooterMarquee, IList<FooterMarqueeColumn>?>(nameof(Columns));

    /// <summary>Legal links displayed beside the copyright; null displays the built-in legal sample links.</summary>
    public static readonly StyledProperty<IList<FooterMarqueeLink>?> LegalLinksProperty =
        AvaloniaProperty.Register<FooterMarquee, IList<FooterMarqueeLink>?>(nameof(LegalLinks));

    /// <summary>Resting cruise speed of the wordmark marquee in pixels per second (default 68).</summary>
    public static readonly StyledProperty<double> BaseSpeedProperty =
        AvaloniaProperty.Register<FooterMarquee, double>(nameof(BaseSpeed), 68.0);

    /// <summary>Cruise speed multiplier applied while a pointer hovers the marquee strip (0..1, default 0.18).</summary>
    public static readonly StyledProperty<double> HoverSpeedFactorProperty =
        AvaloniaProperty.Register<FooterMarquee, double>(nameof(HoverSpeedFactor), 0.18);

    /// <summary>Maximum horizontal skew angle in degrees when leaning with scroll or fling speed (default 12).</summary>
    public static readonly StyledProperty<double> MaxSkewDegreesProperty =
        AvaloniaProperty.Register<FooterMarquee, double>(nameof(MaxSkewDegrees), 12.0);

    /// <summary>Strength of vertical scroll-velocity coupling into marquee acceleration and skew (default 1.8; 0 disables).</summary>
    public static readonly StyledProperty<double> ScrollBoostProperty =
        AvaloniaProperty.Register<FooterMarquee, double>(nameof(ScrollBoost), 1.8);

    /// <summary>Whether the user can grab, scrub and fling the marquee strip horizontally (default true).</summary>
    public static readonly StyledProperty<bool> IsDraggableProperty =
        AvaloniaProperty.Register<FooterMarquee, bool>(nameof(IsDraggable), true);

    /// <summary>Whether continuous marquee cruise motion is paused (two-way binding, default false).</summary>
    public static readonly StyledProperty<bool> IsPausedProperty =
        AvaloniaProperty.Register<FooterMarquee, bool>(nameof(IsPaused), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>
    /// Separator rendered between repeated wordmark copies. The default <c>"✦"</c> draws a rotating 4-point editorial
    /// star; custom strings (such as <c>" · "</c> or <c>" — "</c>) render as cached typographic separators.
    /// </summary>
    public static readonly StyledProperty<string?> SeparatorTextProperty =
        AvaloniaProperty.Register<FooterMarquee, string?>(nameof(SeparatorText), FooterMarqueeDefaults.SeparatorText);

    /// <summary>Accessible landmark name of the footer (<c>ContentInfo</c>).</summary>
    public static readonly StyledProperty<string> LabelProperty =
        AvaloniaProperty.Register<FooterMarquee, string>(nameof(Label), "Site footer");

    /// <summary>Accessible name of the link columns navigation group.</summary>
    public static readonly StyledProperty<string> NavigationLabelProperty =
        AvaloniaProperty.Register<FooterMarquee, string>(nameof(NavigationLabel), "Footer navigation");

    /// <summary>Accessible name of the legal links group.</summary>
    public static readonly StyledProperty<string> LegalLabelProperty =
        AvaloniaProperty.Register<FooterMarquee, string>(nameof(LegalLabel), "Legal");

    /// <summary>Visible label of the motion toggle while the marquee is running.</summary>
    public static readonly StyledProperty<string> PauseLabelProperty =
        AvaloniaProperty.Register<FooterMarquee, string>(nameof(PauseLabel), "Pause");

    /// <summary>Visible label of the motion toggle while the marquee is paused.</summary>
    public static readonly StyledProperty<string> PlayLabelProperty =
        AvaloniaProperty.Register<FooterMarquee, string>(nameof(PlayLabel), "Play");

    /// <summary>Accessible name of the motion toggle while running.</summary>
    public static readonly StyledProperty<string> PauseActionNameProperty =
        AvaloniaProperty.Register<FooterMarquee, string>(nameof(PauseActionName), "Pause wordmark motion");

    /// <summary>Accessible name of the motion toggle while paused.</summary>
    public static readonly StyledProperty<string> PlayActionNameProperty =
        AvaloniaProperty.Register<FooterMarquee, string>(nameof(PlayActionName), "Resume wordmark motion");

    /// <summary>Polite screen-reader announcement made when the marquee is paused.</summary>
    public static readonly StyledProperty<string> PausedAnnouncementProperty =
        AvaloniaProperty.Register<FooterMarquee, string>(nameof(PausedAnnouncement), "Motion paused");

    /// <summary>Polite screen-reader announcement made when the marquee resumes.</summary>
    public static readonly StyledProperty<string> ResumedAnnouncementProperty =
        AvaloniaProperty.Register<FooterMarquee, string>(nameof(ResumedAnnouncement), "Motion resumed");

    /// <summary>Visible label of the Back to top button.</summary>
    public static readonly StyledProperty<string> BackToTopLabelProperty =
        AvaloniaProperty.Register<FooterMarquee, string>(nameof(BackToTopLabel), "Back to top");

    /// <summary>Whether the Back to top button is shown in the bottom utility bar (default true).</summary>
    public static readonly StyledProperty<bool> IsBackToTopVisibleProperty =
        AvaloniaProperty.Register<FooterMarquee, bool>(nameof(IsBackToTopVisible), true);

    /// <summary>
    /// Optional explicit <see cref="ScrollViewer"/> whose vertical scroll drives marquee velocity and receives Back to
    /// top scrolling. When null, the nearest ancestor <see cref="ScrollViewer"/> is hooked automatically on attach.
    /// </summary>
    public static readonly StyledProperty<ScrollViewer?> ScrollContainerProperty =
        AvaloniaProperty.Register<FooterMarquee, ScrollViewer?>(nameof(ScrollContainer));

    /// <summary>Optional command executed after <see cref="LinkInvoked"/> for any activated link; receives the event arguments.</summary>
    public static readonly StyledProperty<ICommand?> LinkCommandProperty =
        AvaloniaProperty.Register<FooterMarquee, ICommand?>(nameof(LinkCommand));

    /// <summary>Raised when a column link or legal link is activated. Mark handled to suppress launching <see cref="FooterMarqueeLink.Href"/>.</summary>
    public static readonly RoutedEvent<FooterMarqueeLinkInvokedEventArgs> LinkInvokedEvent =
        RoutedEvent.Register<FooterMarquee, FooterMarqueeLinkInvokedEventArgs>(nameof(LinkInvoked), RoutingStrategies.Bubble);

    /// <summary>Raised when the Back to top button is activated. Mark handled to override the default smooth scroll to top.</summary>
    public static readonly RoutedEvent<RoutedEventArgs> BackToTopRequestedEvent =
        RoutedEvent.Register<FooterMarquee, RoutedEventArgs>(nameof(BackToTopRequested), RoutingStrategies.Bubble);

    /// <inheritdoc cref="WordmarkProperty"/>
    public string Wordmark { get => GetValue(WordmarkProperty); set => SetValue(WordmarkProperty, value); }

    /// <inheritdoc cref="TaglineProperty"/>
    public string? Tagline { get => GetValue(TaglineProperty); set => SetValue(TaglineProperty, value); }

    /// <inheritdoc cref="CompanyProperty"/>
    public string? Company { get => GetValue(CompanyProperty); set => SetValue(CompanyProperty, value); }

    /// <inheritdoc cref="YearProperty"/>
    public int? Year { get => GetValue(YearProperty); set => SetValue(YearProperty, value); }

    /// <inheritdoc cref="CopyrightProperty"/>
    public string? Copyright { get => GetValue(CopyrightProperty); set => SetValue(CopyrightProperty, value); }

    /// <inheritdoc cref="LocationProperty"/>
    public FooterMarqueeLocation? Location { get => GetValue(LocationProperty); set => SetValue(LocationProperty, value); }

    /// <inheritdoc cref="ColumnsProperty"/>
    public IList<FooterMarqueeColumn>? Columns { get => GetValue(ColumnsProperty); set => SetValue(ColumnsProperty, value); }

    /// <inheritdoc cref="LegalLinksProperty"/>
    public IList<FooterMarqueeLink>? LegalLinks { get => GetValue(LegalLinksProperty); set => SetValue(LegalLinksProperty, value); }

    /// <inheritdoc cref="BaseSpeedProperty"/>
    public double BaseSpeed { get => GetValue(BaseSpeedProperty); set => SetValue(BaseSpeedProperty, value); }

    /// <inheritdoc cref="HoverSpeedFactorProperty"/>
    public double HoverSpeedFactor { get => GetValue(HoverSpeedFactorProperty); set => SetValue(HoverSpeedFactorProperty, value); }

    /// <inheritdoc cref="MaxSkewDegreesProperty"/>
    public double MaxSkewDegrees { get => GetValue(MaxSkewDegreesProperty); set => SetValue(MaxSkewDegreesProperty, value); }

    /// <inheritdoc cref="ScrollBoostProperty"/>
    public double ScrollBoost { get => GetValue(ScrollBoostProperty); set => SetValue(ScrollBoostProperty, value); }

    /// <inheritdoc cref="IsDraggableProperty"/>
    public bool IsDraggable { get => GetValue(IsDraggableProperty); set => SetValue(IsDraggableProperty, value); }

    /// <inheritdoc cref="IsPausedProperty"/>
    public bool IsPaused { get => GetValue(IsPausedProperty); set => SetValue(IsPausedProperty, value); }

    /// <inheritdoc cref="SeparatorTextProperty"/>
    public string? SeparatorText { get => GetValue(SeparatorTextProperty); set => SetValue(SeparatorTextProperty, value); }

    /// <inheritdoc cref="LabelProperty"/>
    public string Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    /// <inheritdoc cref="NavigationLabelProperty"/>
    public string NavigationLabel { get => GetValue(NavigationLabelProperty); set => SetValue(NavigationLabelProperty, value); }

    /// <inheritdoc cref="LegalLabelProperty"/>
    public string LegalLabel { get => GetValue(LegalLabelProperty); set => SetValue(LegalLabelProperty, value); }

    /// <inheritdoc cref="PauseLabelProperty"/>
    public string PauseLabel { get => GetValue(PauseLabelProperty); set => SetValue(PauseLabelProperty, value); }

    /// <inheritdoc cref="PlayLabelProperty"/>
    public string PlayLabel { get => GetValue(PlayLabelProperty); set => SetValue(PlayLabelProperty, value); }

    /// <inheritdoc cref="PauseActionNameProperty"/>
    public string PauseActionName { get => GetValue(PauseActionNameProperty); set => SetValue(PauseActionNameProperty, value); }

    /// <inheritdoc cref="PlayActionNameProperty"/>
    public string PlayActionName { get => GetValue(PlayActionNameProperty); set => SetValue(PlayActionNameProperty, value); }

    /// <inheritdoc cref="PausedAnnouncementProperty"/>
    public string PausedAnnouncement { get => GetValue(PausedAnnouncementProperty); set => SetValue(PausedAnnouncementProperty, value); }

    /// <inheritdoc cref="ResumedAnnouncementProperty"/>
    public string ResumedAnnouncement { get => GetValue(ResumedAnnouncementProperty); set => SetValue(ResumedAnnouncementProperty, value); }

    /// <inheritdoc cref="BackToTopLabelProperty"/>
    public string BackToTopLabel { get => GetValue(BackToTopLabelProperty); set => SetValue(BackToTopLabelProperty, value); }

    /// <inheritdoc cref="IsBackToTopVisibleProperty"/>
    public bool IsBackToTopVisible { get => GetValue(IsBackToTopVisibleProperty); set => SetValue(IsBackToTopVisibleProperty, value); }

    /// <inheritdoc cref="ScrollContainerProperty"/>
    public ScrollViewer? ScrollContainer { get => GetValue(ScrollContainerProperty); set => SetValue(ScrollContainerProperty, value); }

    /// <inheritdoc cref="LinkCommandProperty"/>
    public ICommand? LinkCommand { get => GetValue(LinkCommandProperty); set => SetValue(LinkCommandProperty, value); }

    /// <inheritdoc cref="LinkInvokedEvent"/>
    public event EventHandler<FooterMarqueeLinkInvokedEventArgs>? LinkInvoked
    {
        add => AddHandler(LinkInvokedEvent, value);
        remove => RemoveHandler(LinkInvokedEvent, value);
    }

    /// <inheritdoc cref="BackToTopRequestedEvent"/>
    public event EventHandler<RoutedEventArgs>? BackToTopRequested
    {
        add => AddHandler(BackToTopRequestedEvent, value);
        remove => RemoveHandler(BackToTopRequestedEvent, value);
    }

    #endregion

    #region Template properties

    internal static readonly DirectProperty<FooterMarquee, bool> IsNarrowProperty =
        AvaloniaProperty.RegisterDirect<FooterMarquee, bool>(nameof(IsNarrow), o => o.IsNarrow);

    internal static readonly DirectProperty<FooterMarquee, bool> IsStackedProperty =
        AvaloniaProperty.RegisterDirect<FooterMarquee, bool>(nameof(IsStacked), o => o.IsStacked);

    internal static readonly DirectProperty<FooterMarquee, bool> IsStaticProperty =
        AvaloniaProperty.RegisterDirect<FooterMarquee, bool>(nameof(IsStatic), o => o.IsStatic);

    internal static readonly DirectProperty<FooterMarquee, bool> IsPauseButtonVisibleProperty =
        AvaloniaProperty.RegisterDirect<FooterMarquee, bool>(nameof(IsPauseButtonVisible), o => o.IsPauseButtonVisible);

    internal static readonly DirectProperty<FooterMarquee, bool> HasTaglineProperty =
        AvaloniaProperty.RegisterDirect<FooterMarquee, bool>(nameof(HasTagline), o => o.HasTagline);

    internal static readonly DirectProperty<FooterMarquee, bool> HasLocationProperty =
        AvaloniaProperty.RegisterDirect<FooterMarquee, bool>(nameof(HasLocation), o => o.HasLocation);

    internal static readonly DirectProperty<FooterMarquee, string> LocationSummaryProperty =
        AvaloniaProperty.RegisterDirect<FooterMarquee, string>(nameof(LocationSummary), o => o.LocationSummary);

    internal static readonly DirectProperty<FooterMarquee, bool> HasCopyrightProperty =
        AvaloniaProperty.RegisterDirect<FooterMarquee, bool>(nameof(HasCopyright), o => o.HasCopyright);

    internal static readonly DirectProperty<FooterMarquee, string> EffectiveCopyrightProperty =
        AvaloniaProperty.RegisterDirect<FooterMarquee, string>(nameof(EffectiveCopyright), o => o.EffectiveCopyright);

    internal static readonly DirectProperty<FooterMarquee, bool> HasLegalProperty =
        AvaloniaProperty.RegisterDirect<FooterMarquee, bool>(nameof(HasLegal), o => o.HasLegal);

    internal static readonly DirectProperty<FooterMarquee, int> ColumnCountProperty =
        AvaloniaProperty.RegisterDirect<FooterMarquee, int>(nameof(ColumnCount), o => o.ColumnCount);

    private bool _isNarrow;
    private bool _isStacked;
    private bool _isStatic;
    private bool _isPauseButtonVisible = true;
    private bool _hasTagline = true;
    private bool _hasLocation = true;
    private string _locationSummary = string.Empty;
    private bool _hasCopyright = true;
    private string _effectiveCopyright = string.Empty;
    private bool _hasLegal = true;
    private int _columnCount = 4;

    internal bool IsNarrow { get => _isNarrow; private set => SetAndRaise(IsNarrowProperty, ref _isNarrow, value); }

    internal bool IsStacked { get => _isStacked; private set => SetAndRaise(IsStackedProperty, ref _isStacked, value); }

    internal bool IsStatic { get => _isStatic; private set => SetAndRaise(IsStaticProperty, ref _isStatic, value); }

    internal bool IsPauseButtonVisible { get => _isPauseButtonVisible; private set => SetAndRaise(IsPauseButtonVisibleProperty, ref _isPauseButtonVisible, value); }

    internal bool HasTagline { get => _hasTagline; private set => SetAndRaise(HasTaglineProperty, ref _hasTagline, value); }

    internal bool HasLocation { get => _hasLocation; private set => SetAndRaise(HasLocationProperty, ref _hasLocation, value); }

    internal string LocationSummary { get => _locationSummary; private set => SetAndRaise(LocationSummaryProperty, ref _locationSummary, value); }

    internal bool HasCopyright { get => _hasCopyright; private set => SetAndRaise(HasCopyrightProperty, ref _hasCopyright, value); }

    internal string EffectiveCopyright { get => _effectiveCopyright; private set => SetAndRaise(EffectiveCopyrightProperty, ref _effectiveCopyright, value); }

    internal bool HasLegal { get => _hasLegal; private set => SetAndRaise(HasLegalProperty, ref _hasLegal, value); }

    internal int ColumnCount { get => _columnCount; private set => SetAndRaise(ColumnCountProperty, ref _columnCount, value); }

    #endregion

    private readonly List<FooterMarqueeColumn> _watchedColumns = new();
    private readonly List<INotifyCollectionChanged> _watchedColumnLinkLists = new();
    private INotifyCollectionChanged? _watchedColumnsSource;
    private INotifyCollectionChanged? _watchedLegalSource;
    private FooterMarqueeLocation? _watchedLocation;
    private ScrollViewer? _scrollViewer;
    private MotionValue<double>? _scrollAnimation;
    private double _writtenScrollY;
    private DispatcherTimer? _clockTimer;

    private Panel? _columnsPanel;
    private Panel? _legalPanel;
    private FooterMarqueeStrip? _strip;
    private FooterMarqueePauseButton? _pauseButton;
    private FooterMarqueeBackToTopButton? _backToTopButton;
    private SiteAnnouncer? _announcer;

    private bool _watching;
    private bool _templateApplied;
    private bool _rebuildQueued;
    private int _visibleColumnCount = 4;

    static FooterMarquee()
    {
        FocusableProperty.OverrideDefaultValue<FooterMarquee>(false);
        AutomationProperties.LandmarkTypeProperty.OverrideDefaultValue<FooterMarquee>(AutomationLandmarkType.ContentInfo);
    }

    /// <summary>Creates a <see cref="FooterMarquee"/> initialized with editorial sample content.</summary>
    public FooterMarquee()
    {
        SetCurrentValue(LocationProperty, FooterMarqueeDefaults.CreateLocation());
        AutomationProperties.SetName(this, Label);
        UpdateDerived();
    }

    /// <summary>The kinetic wordmark marquee strip template part, exposed for tests.</summary>
    internal FooterMarqueeStrip? Strip => _strip;

    /// <summary>The Pause/Play button template part, exposed for tests.</summary>
    internal FooterMarqueePauseButton? PauseButton => _pauseButton;

    /// <summary>The Back to top button template part, exposed for tests.</summary>
    internal FooterMarqueeBackToTopButton? BackToTopButton => _backToTopButton;

    /// <summary>The polite live announcer template part, exposed for tests.</summary>
    internal SiteAnnouncer? Announcer => _announcer;

    /// <summary>
    /// Injects a vertical scroll delta (in pixels; positive = scrolling down, negative = scrolling up) into the marquee
    /// strip's velocity and skew springs. Useful when driving scroll coupling from custom scrollers or deterministic tests.
    /// </summary>
    public void ApplyScrollImpulse(double deltaY) => _strip?.OnScrollDelta(deltaY);

    /// <summary>
    /// Imparts a horizontal fling velocity (in pixels per second; positive = rightward, negative = leftward) to the
    /// marquee strip, decaying smoothly back to cruise speed while leaning proportionally.
    /// </summary>
    public void Fling(double velocityX) => _strip?.ApplyFling(velocityX);

    /// <summary>Toggles <see cref="IsPaused"/>, pausing or resuming continuous marquee drift.</summary>
    public void TogglePause() => SetCurrentValue(IsPausedProperty, !IsPaused);

    internal IList<FooterMarqueeColumn> EffectiveColumns() => Columns ?? FooterMarqueeDefaults.Columns;

    internal IList<FooterMarqueeLink> EffectiveLegalLinks() => LegalLinks ?? FooterMarqueeDefaults.LegalLinks;

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (_pauseButton is not null)
        {
            _pauseButton.Click -= OnPauseClick;
        }
        if (_backToTopButton is not null)
        {
            _backToTopButton.Click -= OnBackToTopClick;
        }

        _columnsPanel = e.NameScope.Find<Panel>(ColumnsPart);
        _legalPanel = e.NameScope.Find<Panel>(LegalPart);
        _strip = e.NameScope.Find<FooterMarqueeStrip>(StripPart);
        _pauseButton = e.NameScope.Find<FooterMarqueePauseButton>(PauseButtonPart);
        _backToTopButton = e.NameScope.Find<FooterMarqueeBackToTopButton>(BackToTopButtonPart);
        _announcer = e.NameScope.Find<SiteAnnouncer>(AnnouncerPart);

        if (_pauseButton is not null)
        {
            _pauseButton.Click += OnPauseClick;
        }
        if (_backToTopButton is not null)
        {
            _backToTopButton.Click += OnBackToTopClick;
        }

        _templateApplied = true;
        ApplyPauseVisuals();
        RefreshLevel();
        Rebuild();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _watching = true;
        ResourcesChanged += OnResourcesChanged;
        WatchColumnsSource(Columns);
        WatchLegalSource(LegalLinks);
        WatchLocation(Location);
        HookScrollViewer();
        SyncClockTimer();
        RefreshLevel();
        QueueRebuild();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _watching = false;
        ResourcesChanged -= OnResourcesChanged;
        WatchColumnsSource(null);
        WatchLegalSource(null);
        WatchLocation(null);
        UnwatchColumns();
        UnhookScrollViewer();
        StopClockTimer();
        _scrollAnimation?.Stop();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        var property = change.Property;
        if (property == ColumnsProperty)
        {
            WatchColumnsSource(change.GetNewValue<IList<FooterMarqueeColumn>?>());
            QueueRebuild();
        }
        else if (property == LegalLinksProperty)
        {
            WatchLegalSource(change.GetNewValue<IList<FooterMarqueeLink>?>());
            QueueRebuild();
        }
        else if (property == LocationProperty)
        {
            WatchLocation(change.GetNewValue<FooterMarqueeLocation?>());
            UpdateDerived();
            SyncClockTimer();
        }
        else if (property == WordmarkProperty || property == TaglineProperty || property == CompanyProperty
                 || property == YearProperty || property == CopyrightProperty)
        {
            UpdateDerived();
        }
        else if (property == LabelProperty)
        {
            AutomationProperties.SetName(this, Label);
        }
        else if (property == LegalLabelProperty && _legalPanel is not null)
        {
            AutomationProperties.SetName(_legalPanel, LegalLabel);
        }
        else if (property == IsPausedProperty)
        {
            PseudoClasses.Set(PausedPseudoClass, IsPaused);
            ApplyPauseVisuals();
            if (_templateApplied && _watching)
            {
                _announcer?.Announce(IsPaused ? PausedAnnouncement : ResumedAnnouncement);
            }
        }
        else if (property == PauseLabelProperty || property == PlayLabelProperty
                 || property == PauseActionNameProperty || property == PlayActionNameProperty)
        {
            ApplyPauseVisuals();
        }
        else if (property == ScrollContainerProperty)
        {
            if (_watching)
            {
                HookScrollViewer();
            }
        }
        else if (property == ArcMotion.LevelProperty)
        {
            RefreshLevel();
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var result = base.ArrangeOverride(finalSize);
        var width = result.Width;
        var narrow = width > 0 && width <= NarrowWidth;
        var stacked = width > 0 && width <= StackedWidth;
        var targetColumns = ComputeColumnCount(narrow, _visibleColumnCount);
        if (narrow != IsNarrow || stacked != IsStacked || targetColumns != ColumnCount)
        {
            IsNarrow = narrow;
            IsStacked = stacked;
            ColumnCount = targetColumns;
            PseudoClasses.Set(NarrowPseudoClass, narrow);
            PseudoClasses.Set(StackedPseudoClass, stacked);
            InvalidateMeasure();
        }
        return result;
    }

    private static int ComputeColumnCount(bool narrow, int visibleColumns)
    {
        var count = Math.Max(1, visibleColumns);
        return narrow ? Math.Min(count, 2) : Math.Min(count, 4);
    }

    private void OnResourcesChanged(object? sender, ResourcesChangedEventArgs e) => RefreshLevel();

    private void RefreshLevel()
    {
        var isStatic = !ArcMotion.IsFull(this);
        IsStatic = isStatic;
        IsPauseButtonVisible = !isStatic;
        PseudoClasses.Set(StaticPseudoClass, isStatic);
        _strip?.RefreshLevel();
    }

    private void UpdateDerived()
    {
        HasTagline = !string.IsNullOrEmpty(Tagline);
        if (IsSet(CopyrightProperty))
        {
            EffectiveCopyright = Copyright ?? string.Empty;
        }
        else if (IsSet(CompanyProperty) || IsSet(YearProperty))
        {
            var year = Year ?? DateTime.Now.Year;
            var owner = !string.IsNullOrWhiteSpace(Company) ? Company : Wordmark;
            EffectiveCopyright = string.IsNullOrWhiteSpace(owner) ? string.Empty : $"© {year} {owner}";
        }
        else
        {
            EffectiveCopyright = Copyright ?? FooterMarqueeDefaults.Copyright;
        }
        HasCopyright = !string.IsNullOrEmpty(EffectiveCopyright);

        if (Location is { } location)
        {
            HasLocation = true;
            LocationSummary = location.FormatDisplay(DateTime.UtcNow);
        }
        else
        {
            HasLocation = false;
            LocationSummary = string.Empty;
        }
    }

    private void ApplyPauseVisuals()
    {
        if (_pauseButton is null)
        {
            return;
        }
        _pauseButton.IsPaused = IsPaused;
        _pauseButton.Label = IsPaused ? PlayLabel : PauseLabel;
        _pauseButton.Glyph = IsPaused ? ArcIcons.Play : ArcIcons.Pause;
        AutomationProperties.SetName(_pauseButton, IsPaused ? PlayActionName : PauseActionName);
    }

    private void OnPauseClick(object? sender, RoutedEventArgs e) => TogglePause();

    private void OnBackToTopClick(object? sender, RoutedEventArgs e)
    {
        var args = new RoutedEventArgs(BackToTopRequestedEvent, this);
        RaiseEvent(args);
        if (!args.Handled)
        {
            _ = ScrollToTopAsync();
        }
    }

    private async Task ScrollToTopAsync()
    {
        if (_scrollViewer is null && _watching)
        {
            HookScrollViewer();
        }
        var viewer = _scrollViewer ?? ScrollContainer ?? this.FindAncestorOfType<ScrollViewer>();
        if (viewer is null)
        {
            return;
        }
        var from = viewer.Offset.Y;
        if (from <= 0.5 || !ArcMotion.IsFull(this))
        {
            _scrollAnimation?.Stop();
            viewer.Offset = new Vector(viewer.Offset.X, 0);
            return;
        }
        // Code-driven: ScrollViewer.Offset is not a ControlTheme-transitionable property.
        if (_scrollAnimation is null)
        {
            _scrollAnimation = new MotionValue<double>(this, from, MotionVectors.Double);
            _scrollAnimation.Changed += y =>
            {
                if ((_scrollViewer ?? ScrollContainer) is { } current)
                {
                    _writtenScrollY = y;
                    current.Offset = new Vector(current.Offset.X, Math.Max(0, y));
                }
            };
        }
        _writtenScrollY = from;
        _scrollAnimation.Jump(from);
        await _scrollAnimation.AnimateTo(0, MotionSpec.Tween(ArcMotionPresets.Considered, ArcEasings.InOut));
    }

    private void HookScrollViewer()
    {
        var target = ScrollContainer ?? this.FindAncestorOfType<ScrollViewer>();
        if (ReferenceEquals(target, _scrollViewer))
        {
            return;
        }
        UnhookScrollViewer();
        _scrollViewer = target;
        if (_scrollViewer is not null)
        {
            _scrollViewer.ScrollChanged += OnScrollViewerChanged;
        }
    }

    private void UnhookScrollViewer()
    {
        if (_scrollViewer is not null)
        {
            _scrollViewer.ScrollChanged -= OnScrollViewerChanged;
            _scrollViewer = null;
        }
    }

    private void OnScrollViewerChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (_scrollAnimation is { IsAnimating: true }
            && sender is ScrollViewer viewer
            && Math.Abs(viewer.Offset.Y - _writtenScrollY) > 0.5)
        {
            _scrollAnimation.Stop();
        }
        if (Math.Abs(e.OffsetDelta.Y) > 0.01)
        {
            _strip?.OnScrollDelta(e.OffsetDelta.Y);
        }
    }

    private void SyncClockTimer()
    {
        if (_watching && Location is not null)
        {
            if (_clockTimer is null)
            {
                _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
                _clockTimer.Tick += OnClockTick;
            }
            if (!_clockTimer.IsEnabled)
            {
                _clockTimer.Start();
            }
        }
        else
        {
            StopClockTimer();
        }
    }

    private void StopClockTimer()
    {
        if (_clockTimer is not null)
        {
            _clockTimer.Stop();
            _clockTimer.Tick -= OnClockTick;
            _clockTimer = null;
        }
    }

    private void OnClockTick(object? sender, EventArgs e)
    {
        if (Location is { } location)
        {
            LocationSummary = location.FormatDisplay(DateTime.UtcNow);
        }
    }

    private void WatchColumnsSource(IList<FooterMarqueeColumn>? source)
    {
        if (_watchedColumnsSource is not null)
        {
            _watchedColumnsSource.CollectionChanged -= OnCollectionChanged;
            _watchedColumnsSource = null;
        }
        if (_watching && source is INotifyCollectionChanged observable)
        {
            _watchedColumnsSource = observable;
            _watchedColumnsSource.CollectionChanged += OnCollectionChanged;
        }
    }

    private void WatchLegalSource(IList<FooterMarqueeLink>? source)
    {
        if (_watchedLegalSource is not null)
        {
            _watchedLegalSource.CollectionChanged -= OnCollectionChanged;
            _watchedLegalSource = null;
        }
        if (_watching && source is INotifyCollectionChanged observable)
        {
            _watchedLegalSource = observable;
            _watchedLegalSource.CollectionChanged += OnCollectionChanged;
        }
    }

    private void WatchLocation(FooterMarqueeLocation? location)
    {
        if (_watchedLocation is not null)
        {
            _watchedLocation.PropertyChanged -= OnLocationPropertyChanged;
            _watchedLocation = null;
        }
        if (_watching && location is not null)
        {
            _watchedLocation = location;
            _watchedLocation.PropertyChanged += OnLocationPropertyChanged;
        }
    }

    private void OnLocationPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e) => UpdateDerived();

    private void UnwatchColumns()
    {
        foreach (var column in _watchedColumns)
        {
            column.PropertyChanged -= OnColumnPropertyChanged;
        }
        _watchedColumns.Clear();
        foreach (var list in _watchedColumnLinkLists)
        {
            list.CollectionChanged -= OnCollectionChanged;
        }
        _watchedColumnLinkLists.Clear();
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => QueueRebuild();

    private void OnColumnPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == FooterMarqueeColumn.IsVisibleProperty
            || e.Property == FooterMarqueeColumn.IsEnabledProperty
            || e.Property == FooterMarqueeColumn.LinksProperty
            || e.Property == FooterMarqueeColumn.TitleProperty)
        {
            QueueRebuild();
        }
    }

    private void QueueRebuild()
    {
        if (!_templateApplied || _rebuildQueued)
        {
            return;
        }
        _rebuildQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _rebuildQueued = false;
            Rebuild();
        }, DispatcherPriority.Normal);
    }

    internal void Rebuild()
    {
        if (!_templateApplied)
        {
            return;
        }
        var columns = EffectiveColumns();
        UnwatchColumns();
        if (_watching && !ReferenceEquals(columns, FooterMarqueeDefaults.Columns))
        {
            foreach (var column in columns)
            {
                column.PropertyChanged += OnColumnPropertyChanged;
                _watchedColumns.Add(column);
                if (column.Links is INotifyCollectionChanged observableLinks)
                {
                    observableLinks.CollectionChanged += OnCollectionChanged;
                    _watchedColumnLinkLists.Add(observableLinks);
                }
            }
        }

        var visibleColumns = 0;
        if (_columnsPanel is not null)
        {
            _columnsPanel.Children.Clear();
            foreach (var column in columns)
            {
                if (!column.IsVisible)
                {
                    continue;
                }
                visibleColumns++;
                _columnsPanel.Children.Add(new FooterMarqueeColumnView { Column = column });
            }
        }
        _visibleColumnCount = visibleColumns;
        ColumnCount = ComputeColumnCount(IsNarrow, visibleColumns);

        var legal = EffectiveLegalLinks();
        var visibleLegal = 0;
        if (_legalPanel is not null)
        {
            _legalPanel.Children.Clear();
            foreach (var link in legal)
            {
                if (link.IsVisible)
                {
                    visibleLegal++;
                }
                _legalPanel.Children.Add(new FooterMarqueeLinkButton
                {
                    Link = link,
                    Kind = FooterMarqueeLinkKind.Legal
                });
            }
            AutomationProperties.SetName(_legalPanel, LegalLabel);
        }
        HasLegal = visibleLegal > 0;
    }

    /// <summary>
    /// Raises <see cref="LinkInvokedEvent"/>, executes <see cref="FooterMarqueeLink.Command"/> and
    /// <see cref="LinkCommand"/>, and opens launchable URLs when unhandled.
    /// </summary>
    internal void RaiseLinkInvoked(FooterMarqueeLink link, FooterMarqueeColumn? column, FooterMarqueeLinkKind kind)
    {
        if (!link.IsEnabled || (column is not null && !column.IsEnabled))
        {
            return;
        }
        var args = new FooterMarqueeLinkInvokedEventArgs(LinkInvokedEvent, this, link, column, kind);
        RaiseEvent(args);

        if (link.Command is { } itemCommand)
        {
            var parameter = link.CommandParameter ?? link;
            if (itemCommand.CanExecute(parameter))
            {
                itemCommand.Execute(parameter);
            }
        }

        if (LinkCommand is { } command && command.CanExecute(args))
        {
            command.Execute(args);
        }

        if (!args.Handled)
        {
            SiteLinks.TryLaunch(this, link.Href);
        }
    }
}
