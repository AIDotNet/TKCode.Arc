using System.Collections.Specialized;
using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

public partial class AuroraHero
{
    private static readonly Easing s_linear = new LinearEasing();

    private readonly List<AuroraHeroTriageItem> _visibleItems = new();
    private readonly List<AuroraHeroTriageItem> _queue = new();
    private readonly Dictionary<string, int> _teamCounters = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _teamPrefixes = new(StringComparer.OrdinalIgnoreCase);

    private AuroraHeroBackdrop? _backdrop;
    private AuroraHeadlineView? _headline;
    private TextBlock? _descriptionBlock;
    private Panel? _actionsPanel;
    private Button? _primaryButton;
    private Button? _secondaryButton;
    private ArcContentSwap? _footnoteSwap;
    private AuroraHeroWindowStage? _windowStage;
    private SiteAnnouncer? _announcer;

    private TopLevel? _topLevel;
    private IDisposable? _viewportWatch;
    private ViewportVisibility? _visibilityWatch;
    private INotifyCollectionChanged? _itemsNotifier;
    private PausableTimer? _arrivalTimer;
    private PausableTimer? _routeTimer;
    private MotionValue<double>? _entranceClock;

    private AuroraHeroTriageItem? _pendingItem;
    private string? _highlightedTeam;
    private int _queueIndex;
    private bool _isInViewport = true;
    private bool _isWindowHovered;
    private bool _hasPlayedEntrance;
    private bool _hasFiledInitial;
    private double _lastResponsiveWidth = -1;
    private double _lastResponsiveHeight = -1;

    internal AuroraHeroBackdrop? Backdrop => _backdrop;
    internal AuroraHeroWindowStage? WindowStage => _windowStage;
    internal AuroraProductWindow? ProductWindow => _windowStage?.ProductWindow;
    internal AuroraHeadlineView? HeadlineView => _headline;
    internal Button? PrimaryButton => _primaryButton;
    internal Button? SecondaryButton => _secondaryButton;
    internal SiteAnnouncer? Announcer => _announcer;
    internal IReadOnlyList<AuroraHeroTriageItem> VisibleItems => _visibleItems;
    internal AuroraHeroTriageItem? PendingItem => _pendingItem;

    /// <summary>
    /// Deterministically advances triage by one full routing step: completes any currently analyzing report, or files
    /// and routes the next incoming report immediately, updating the inbox, detail pane, counter, and raising
    /// <see cref="TriageItemRouted"/>.
    /// </summary>
    public void RouteNextItem()
    {
        if (_pendingItem is not null)
        {
            CompletePendingRoute();
        }
        else
        {
            FileNextReport(immediate: true);
        }
        ResetArrivalInterval();
    }

    /// <summary>
    /// Resets the triage inbox, routed-today counter, incoming queue cursor, active routing state, and primary action
    /// confirmation back to their initial values.
    /// </summary>
    public void ResetTriage()
    {
        StopTimers();
        _pendingItem = null;
        _highlightedTeam = null;
        _hasFiledInitial = false;
        IsPrimaryCompleted = false;
        InitializeTriageState();
        SyncPrimaryButton();
        SyncFootnote();
        SyncWindow(animateTopDrop: false, animateReasons: false);
        UpdateLiveLoopState();
    }

    /// <summary>Files the next report from the incoming queue into the top of the triage inbox.</summary>
    internal void FileNextReport(bool immediate)
    {
        if (_queue.Count == 0)
        {
            return;
        }
        if (_pendingItem is not null)
        {
            CompletePendingRoute();
        }

        var template = _queue[_queueIndex % _queue.Count];
        _queueIndex++;

        var incoming = template.Clone();
        incoming.IsRouted = false;
        incoming.Status = "Routing";
        incoming.Timestamp = "Just now";

        _visibleItems.Insert(0, incoming);
        if (_visibleItems.Count > AuroraHeroDefaults.MaxVisibleRows)
        {
            _visibleItems.RemoveRange(AuroraHeroDefaults.MaxVisibleRows, _visibleItems.Count - AuroraHeroDefaults.MaxVisibleRows);
        }

        _pendingItem = incoming;
        SelectedItem = incoming;
        _hasFiledInitial = true;

        var level = ArcMotion.GetEffectiveLevel(this);
        var delay = level == ArcMotionLevel.Reduced
            ? TimeSpan.FromMilliseconds(Math.Min(RouteDelay.TotalMilliseconds, AuroraHeroDefaults.ReducedRouteDelay.TotalMilliseconds))
            : RouteDelay;

        if (immediate || level == ArcMotionLevel.Off || VisualRoot is null || delay <= TimeSpan.Zero)
        {
            CompletePendingRoute(animateTopDrop: !immediate);
            return;
        }

        _announcer?.Announce($"Incoming report: {incoming.Title}");
        SyncWindow(animateTopDrop: true, animateReasons: false);

        _routeTimer?.Dispose();
        _routeTimer = new PausableTimer(delay, () => CompletePendingRoute(animateTopDrop: false));
        _routeTimer.Start();
    }

    /// <summary>Completes routing for the currently analyzing report and raises <see cref="TriageItemRouted"/>.</summary>
    internal void CompletePendingRoute(bool animateTopDrop = false)
    {
        _routeTimer?.Stop();
        if (_pendingItem is not { } item)
        {
            return;
        }
        _pendingItem = null;

        item.Key = AssignIssueKey(item);
        item.Team = string.IsNullOrWhiteSpace(item.Team) ? "Core" : item.Team.Trim();
        item.TeamKey = AuroraHeroDefaults.ResolveTeamKey(item);
        item.Status = "Routed";
        item.Timestamp = "Just now";
        item.IsRouted = true;
        if (string.IsNullOrWhiteSpace(item.AssigneeInitials))
        {
            item.AssigneeInitials = Avatar.ComputeInitials(AuroraHeroDefaults.FormatAvatarDisplayName(item));
        }

        _highlightedTeam = item.Team;
        RoutedCount++;
        SelectedItem = item;

        SyncWindow(animateTopDrop, animateReasons: true);
        var owner = !string.IsNullOrWhiteSpace(item.AssigneeName) ? item.AssigneeName : item.AssigneeInitials;
        _announcer?.Announce($"Routed {item.Key} to {item.Team}, assigned to {owner}");
        RaiseEvent(new AuroraHeroRoutedEventArgs(TriageItemRoutedEvent, item, RoutedCount));
    }

    /// <inheritdoc />
    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        DetachTemplateParts();

        _backdrop = e.NameScope.Find<AuroraHeroBackdrop>(BackdropPart);
        _headline = e.NameScope.Find<AuroraHeadlineView>(HeadlinePart);
        _descriptionBlock = e.NameScope.Find<TextBlock>(DescriptionPart);
        _actionsPanel = e.NameScope.Find<Panel>(ActionsPart);
        _primaryButton = e.NameScope.Find<Button>(PrimaryActionPart);
        _secondaryButton = e.NameScope.Find<Button>(SecondaryActionPart);
        _footnoteSwap = e.NameScope.Find<ArcContentSwap>(FootnoteSwapPart);
        _windowStage = e.NameScope.Find<AuroraHeroWindowStage>(WindowStagePart);
        _announcer = e.NameScope.Find<SiteAnnouncer>(AnnouncerPart);

        if (_primaryButton is not null)
        {
            _primaryButton.Click += OnPrimaryClick;
        }
        if (_secondaryButton is not null)
        {
            _secondaryButton.Click += OnSecondaryClick;
        }
        if (_windowStage is not null)
        {
            _windowStage.HoverChanged += OnWindowHoverChanged;
            _windowStage.ProductWindow.ItemSelected += OnProductItemSelected;
            _windowStage.SetIntensity(AuroraIntensity);
            _backdrop?.SetPhaseListener(_windowStage.RimOverlay.SetPhase);
        }

        SyncBackdrop();
        SyncPrimaryButton();
        SyncSecondaryButton();
        SyncFootnote();
        SyncWindow(animateTopDrop: false, animateReasons: false);
        UpdateAutomation();
        _lastResponsiveWidth = -1;
        _lastResponsiveHeight = -1;
        UpdateResponsiveState();
        PlayEntrance();
        UpdateLiveLoopState();
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        AttachItemsNotifier(TriageItems);

        _viewportWatch?.Dispose();
        _viewportWatch = ArcViewport.Observe(this, _ =>
        {
            InvalidateMeasure();
            UpdateResponsiveState();
        });

        _visibilityWatch?.Dispose();
        _visibilityWatch = new ViewportVisibility(this, 0.15, once: false);
        _visibilityWatch.VisibilityChanged += OnViewportVisibilityChanged;
        _isInViewport = true;

        _topLevel = TopLevel.GetTopLevel(this);
        _topLevel?.AddHandler(KeyDownEvent, OnTopLevelKeyDown, RoutingStrategies.Tunnel);
        ResourcesChanged += OnHeroResourcesChanged;

        UpdateResponsiveState();
        PlayEntrance();
        UpdateLiveLoopState();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        StopTimers();
        _entranceClock?.Stop();
        AttachItemsNotifier(null);
        ResourcesChanged -= OnHeroResourcesChanged;

        _viewportWatch?.Dispose();
        _viewportWatch = null;

        if (_visibilityWatch is not null)
        {
            _visibilityWatch.VisibilityChanged -= OnViewportVisibilityChanged;
            _visibilityWatch.Dispose();
            _visibilityWatch = null;
        }

        _topLevel?.RemoveHandler(KeyDownEvent, OnTopLevelKeyDown);
        _topLevel = null;

        IsTriagePaused = true;
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BoundsProperty)
        {
            UpdateResponsiveState();
        }
        else if (change.Property == TitleProperty || change.Property == LabelProperty)
        {
            UpdateAutomation();
        }
        else if (change.Property == PrimaryActionLabelProperty || change.Property == PrimaryDoneLabelProperty)
        {
            SyncPrimaryButton();
        }
        else if (change.Property == SecondaryActionLabelProperty || change.Property == ShortcutKeyProperty)
        {
            SyncSecondaryButton();
        }
        else if (change.Property == FootnoteProperty)
        {
            SyncFootnote();
        }
        else if (change.Property == WindowTitleProperty || change.Property == WorkspaceNameProperty)
        {
            _windowStage?.ProductWindow.SetChromeMetadata(WindowTitle, WorkspaceName);
        }
        else if (change.Property == TriageItemsProperty)
        {
            if (VisualRoot is not null)
            {
                AttachItemsNotifier(TriageItems);
            }
            ResetTriage();
        }
        else if (change.Property == RoutedTodayProperty)
        {
            RoutedCount = RoutedToday;
            _windowStage?.ProductWindow.SetRoutedCount(RoutedCount);
        }
        else if (change.Property == IsAuroraAnimatedProperty || change.Property == AuroraIntensityProperty)
        {
            SyncBackdrop();
        }
        else if (change.Property == TriageIntervalProperty)
        {
            ResetArrivalInterval();
            UpdateLiveLoopState();
        }
        else if (change.Property == IsTriageLiveProperty || change.Property == IsVisibleProperty
                 || change.Property == ArcMotion.LevelProperty)
        {
            UpdateLiveLoopState();
        }
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var viewportHeight = ViewportHeight;
        var hasFiniteHeight = !double.IsInfinity(availableSize.Height);
        var measured = base.MeasureOverride(new Size(availableSize.Width, double.PositiveInfinity));
        if (hasFiniteHeight)
        {
            return new Size(measured.Width, availableSize.Height);
        }
        var targetHeight = Math.Max(640, viewportHeight);
        return new Size(measured.Width, Math.Max(targetHeight, measured.Height));
    }

    private double ViewportHeight => ArcViewport.GetSize(this)?.Height is > 0 and var height ? height : 820;

    private void OnHeroResourcesChanged(object? sender, ResourcesChangedEventArgs e)
    {
        UpdateLiveLoopState();
    }

    private void DetachTemplateParts()
    {
        if (_primaryButton is not null)
        {
            _primaryButton.Click -= OnPrimaryClick;
        }
        if (_secondaryButton is not null)
        {
            _secondaryButton.Click -= OnSecondaryClick;
        }
        if (_windowStage is not null)
        {
            _windowStage.HoverChanged -= OnWindowHoverChanged;
            _windowStage.ProductWindow.ItemSelected -= OnProductItemSelected;
        }
        _backdrop?.SetPhaseListener(null);
    }

    private void AttachItemsNotifier(IList<AuroraHeroTriageItem>? items)
    {
        if (_itemsNotifier is not null)
        {
            _itemsNotifier.CollectionChanged -= OnTriageItemsCollectionChanged;
            _itemsNotifier = null;
        }
        if (items is INotifyCollectionChanged notifier)
        {
            _itemsNotifier = notifier;
            _itemsNotifier.CollectionChanged += OnTriageItemsCollectionChanged;
        }
    }

    private void OnTriageItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        ResetTriage();
    }

    private void InitializeTriageState()
    {
        _visibleItems.Clear();
        _queue.Clear();
        _teamCounters.Clear();
        _teamPrefixes.Clear();
        _queueIndex = 0;

        var source = TriageItems;
        if (source is { Count: > 0 })
        {
            for (var i = 0; i < source.Count; i++)
            {
                var copy = source[i].Clone();
                if (copy.IsRouted)
                {
                    if (_visibleItems.Count < AuroraHeroDefaults.MaxVisibleRows)
                    {
                        _visibleItems.Add(copy);
                    }
                    RegisterExistingKey(copy);
                }
                else
                {
                    _queue.Add(copy);
                }
            }
            if (_queue.Count == 0)
            {
                for (var i = 0; i < source.Count; i++)
                {
                    var template = source[i].Clone();
                    template.IsRouted = false;
                    template.Key = string.Empty;
                    template.Status = "Queued";
                    _queue.Add(template);
                }
            }
        }
        else
        {
            var initial = AuroraHeroDefaults.CreateInitialRouted();
            for (var i = 0; i < initial.Count; i++)
            {
                _visibleItems.Add(initial[i]);
                RegisterExistingKey(initial[i]);
            }
            var incoming = AuroraHeroDefaults.CreateIncomingQueue();
            for (var i = 0; i < incoming.Count; i++)
            {
                _queue.Add(incoming[i]);
            }
        }

        RoutedCount = RoutedToday;
        SelectedItem = _visibleItems.Count > 0 ? _visibleItems[0] : null;
    }

    private void RegisterExistingKey(AuroraHeroTriageItem item)
    {
        if (string.IsNullOrWhiteSpace(item.Key))
        {
            return;
        }
        var dash = item.Key.LastIndexOf('-');
        if (dash <= 0 || dash >= item.Key.Length - 1)
        {
            return;
        }
        var prefix = item.Key[..dash].Trim().ToUpperInvariant();
        if (!string.IsNullOrWhiteSpace(item.Team))
        {
            _teamPrefixes[item.Team.Trim()] = prefix;
        }
        if (int.TryParse(item.Key[(dash + 1)..], out var number))
        {
            if (!_teamCounters.TryGetValue(prefix, out var current) || number > current)
            {
                _teamCounters[prefix] = number;
            }
        }
    }

    private string AssignIssueKey(AuroraHeroTriageItem item)
    {
        if (!string.IsNullOrWhiteSpace(item.Key) && !HasDuplicateVisibleKey(item.Key, item))
        {
            RegisterExistingKey(item);
            return item.Key.Trim().ToUpperInvariant();
        }
        var prefix = !string.IsNullOrWhiteSpace(item.Team) && _teamPrefixes.TryGetValue(item.Team.Trim(), out var mapped)
            ? mapped
            : AuroraHeroDefaults.ResolveTeamKey(item);
        if (!_teamCounters.TryGetValue(prefix, out var current))
        {
            current = 100;
        }
        current++;
        _teamCounters[prefix] = current;
        return $"{prefix}-{current}";
    }

    private bool HasDuplicateVisibleKey(string key, AuroraHeroTriageItem self)
    {
        for (var i = 0; i < _visibleItems.Count; i++)
        {
            var candidate = _visibleItems[i];
            if (!ReferenceEquals(candidate, self)
                && string.Equals(candidate.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private List<AuroraTeamSummary> BuildTeamSummaries()
    {
        var map = new Dictionary<string, AuroraTeamSummary>(StringComparer.OrdinalIgnoreCase);
        var order = new List<AuroraTeamSummary>();

        void EnsureTeam(AuroraHeroTriageItem item, bool increment)
        {
            var name = string.IsNullOrWhiteSpace(item.Team) ? "Core" : item.Team.Trim();
            if (!map.TryGetValue(name, out var summary))
            {
                summary = new AuroraTeamSummary
                {
                    Name = name,
                    Key = AuroraHeroDefaults.ResolveTeamKey(item),
                    Hue = AuroraHeroDefaults.ResolveTeamHue(name),
                    Count = 0
                };
                map[name] = summary;
                order.Add(summary);
            }
            if (increment)
            {
                summary.Count++;
            }
        }

        for (var i = 0; i < _visibleItems.Count; i++)
        {
            EnsureTeam(_visibleItems[i], _visibleItems[i].IsRouted);
        }
        for (var i = 0; i < _queue.Count; i++)
        {
            EnsureTeam(_queue[i], increment: false);
        }
        return order;
    }

    private void SyncBackdrop()
    {
        if (_backdrop is not null)
        {
            _backdrop.IsAnimated = IsAuroraAnimated;
            _backdrop.Intensity = AuroraIntensity;
        }
        _windowStage?.SetIntensity(AuroraIntensity);
    }

    private void SyncPrimaryButton()
    {
        if (_primaryButton is null)
        {
            return;
        }
        var label = IsPrimaryCompleted
            ? (PrimaryDoneLabel ?? AuroraHeroDefaults.PrimaryDoneLabel)
            : (PrimaryActionLabel ?? AuroraHeroDefaults.PrimaryActionLabel);

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (IsPrimaryCompleted)
        {
            row.Children.Add(new ArcGlyph
            {
                Data = ArcIcons.Check,
                Size = 15,
                StrokeThickness = 2,
                VerticalAlignment = VerticalAlignment.Center
            });
        }
        row.Children.Add(new TextBlock
        {
            Text = label,
            VerticalAlignment = VerticalAlignment.Center
        });
        if (!IsPrimaryCompleted)
        {
            row.Children.Add(new ArcGlyph
            {
                Data = ArcIcons.ArrowRight,
                Size = 15,
                StrokeThickness = 1.85,
                VerticalAlignment = VerticalAlignment.Center
            });
        }

        _primaryButton.Content = row;
        AutomationProperties.SetName(_primaryButton, label);
    }

    private void SyncSecondaryButton()
    {
        if (_secondaryButton is null)
        {
            return;
        }
        var label = SecondaryActionLabel ?? AuroraHeroDefaults.SecondaryActionLabel;
        var shortcut = FormatShortcutDisplay(ShortcutKey);

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 9,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }
            }
        };

        if (!string.IsNullOrEmpty(shortcut))
        {
            var keyText = new TextBlock
            {
                Text = shortcut,
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            ArcTokens.Bind(keyText, TextBlock.FontFamilyProperty, ArcDesignTokenKind.MonoFontFamily);
            ArcTokens.Bind(keyText, TextBlock.FontWeightProperty, ArcDesignTokenKind.WeightMedium);
            ArcTokens.Bind(keyText, TextBlock.ForegroundProperty, ArcDesignTokenKind.TextSecondary);

            var keycap = new Border
            {
                MinWidth = 20,
                Height = 20,
                Padding = new Thickness(5, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = keyText
            }.BindCornerRadius(ArcDesignTokenKind.RadiusStep6);
            keycap.Bind(Border.BackgroundProperty, keycap.GetResourceObservable(AuroraHeroTokens.Key(AuroraHeroTokenKind.KeycapFill)));
            keycap.Bind(Border.BorderBrushProperty, keycap.GetResourceObservable(AuroraHeroTokens.Key(AuroraHeroTokenKind.KeycapBorder)));
            ArcTokens.Bind(keycap, Border.BorderThicknessProperty, ArcDesignTokenKind.EdgeThickness);
            AutomationProperties.SetAccessibilityView(keycap, AccessibilityView.Raw);
            row.Children.Add(keycap);
        }

        _secondaryButton.Content = row;
        AutomationProperties.SetName(_secondaryButton, label);
        AutomationProperties.SetHelpText(_secondaryButton, string.IsNullOrEmpty(shortcut) ? string.Empty : $"Keyboard shortcut: {shortcut}");
    }

    private void SyncFootnote()
    {
        if (_footnoteSwap is null)
        {
            return;
        }
        var text = IsPrimaryCompleted
            ? AuroraHeroDefaults.SimulatedConfirmation
            : Footnote;

        if (string.IsNullOrWhiteSpace(text))
        {
            _footnoteSwap.IsVisible = false;
            _footnoteSwap.Content = null;
            return;
        }

        _footnoteSwap.IsVisible = true;
        var line = new TextBlock
        {
            Text = text,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        ArcTokens.Bind(line, TextBlock.FontSizeProperty, ArcDesignTokenKind.TypeXS);
        ArcTokens.Bind(line, TextBlock.ForegroundProperty, IsPrimaryCompleted ? ArcDesignTokenKind.Success : ArcDesignTokenKind.TextMuted);
        _footnoteSwap.Content = line;
    }

    private void SyncWindow(bool animateTopDrop, bool animateReasons)
    {
        if (_windowStage is null)
        {
            return;
        }
        var product = _windowStage.ProductWindow;
        product.SetChromeMetadata(WindowTitle, WorkspaceName);
        product.SetRoutedCount(RoutedCount);
        product.SetItems(_visibleItems, SelectedItem, BuildTeamSummaries(), _highlightedTeam, animateTopDrop, animateReasons);
        product.SetLiveState(CanRunLiveTriage, _isWindowHovered);
    }

    private void UpdateAutomation()
    {
        var name = !string.IsNullOrWhiteSpace(Title)
            ? Title
            : !string.IsNullOrWhiteSpace(Label) ? Label : AuroraHeroDefaults.Label;
        AutomationProperties.SetName(this, name);
    }

    private void UpdateResponsiveState()
    {
        var width = Bounds.Width > 0 ? Bounds.Width : ArcViewport.GetSize(this)?.Width ?? 1280;
        var height = Bounds.Height;
        if (Math.Abs(width - _lastResponsiveWidth) < 0.5 && Math.Abs(height - _lastResponsiveHeight) < 0.5)
        {
            return;
        }
        _lastResponsiveWidth = width;
        _lastResponsiveHeight = height;

        var isCompact = width < 760;
        var isNarrow = width < 560;
        var stackActions = width < 360;

        PseudoClasses.Set(CompactPseudoClass, isCompact);
        PseudoClasses.Set(NarrowPseudoClass, isNarrow);
        PseudoClasses.Set(StackActionsPseudoClass, stackActions);

        if (_headline is not null)
        {
            var titleSize = Math.Clamp(22.0 + 0.04 * width, 30, 56);
            if (Math.Abs(_headline.FontSize - titleSize) > 0.01)
            {
                _headline.FontSize = titleSize;
            }
        }

        if (_windowStage is not null)
        {
            var pad = isNarrow ? 32 : isCompact ? 40 : 64;
            var stageWidth = Math.Min(1120, Math.Max(260, width - pad));
            _windowStage.ProductWindow.UpdateContainerWidth(stageWidth);
            _windowStage.SetBottomFade(height > 0 && height >= 640);
        }

        _backdrop?.SetHorizonRatio(isNarrow ? 0.56 : 0.64);
    }

    private void PlayEntrance()
    {
        if (_hasPlayedEntrance || VisualRoot is null || _windowStage is null)
        {
            return;
        }
        _hasPlayedEntrance = true;

        var level = ArcMotion.GetEffectiveLevel(this);
        if (level == ArcMotionLevel.Off)
        {
            _headline?.Play(animate: false);
            _backdrop?.SetRiseProgress(1);
            SetCopyVisible();
            _windowStage.Opacity = 1;
            _windowStage.SetRise(0);
            _windowStage.SetTilt(0);
            return;
        }

        var full = level == ArcMotionLevel.Full;
        _headline?.Play(animate: true);

        const double totalMs = 1550;
        if (!full)
        {
            _backdrop?.SetRiseProgress(1);
            _windowStage.SetTilt(0);
            _windowStage.SetRise(0);
        }

        var descTranslate = full ? new TranslateTransform(0, 12) : null;
        var actionsTranslate = full ? new TranslateTransform(0, 12) : null;
        var footTranslate = full ? new TranslateTransform(0, 10) : null;

        void Apply(double ms)
        {
            ApplyRise(_descriptionBlock, descTranslate, ms, full ? 140 : 0, full ? 540 : 200, full);
            ApplyRise(_actionsPanel, actionsTranslate, ms, full ? 230 : 40, full ? 560 : 220, full);
            ApplyRise(_footnoteSwap, footTranslate, ms, full ? 310 : 80, full ? 520 : 220, full);

            if (full)
            {
                var aurora = ArcEasings.Enter.Ease(Progress(ms, 40, 1180));
                _backdrop?.SetRiseProgress(aurora);

                var stageOpacity = ArcEasings.Enter.Ease(Progress(ms, 260, 920));
                var stageTilt = 1.0 - ArcEasings.Enter.Ease(Progress(ms, 280, 1270));
                if (_windowStage is not null)
                {
                    _windowStage.Opacity = stageOpacity;
                    _windowStage.SetRise(44.0 * (1.0 - stageOpacity));
                    _windowStage.SetTilt(stageTilt);
                }
            }
            else if (_windowStage is not null)
            {
                _windowStage.Opacity = ArcEasings.Standard.Ease(Progress(ms, 60, 260));
                _windowStage.SetRise(0);
                _windowStage.SetTilt(0);
            }
        }

        Apply(0);
        _entranceClock?.Stop();
        _entranceClock = new MotionValue<double>(this, 0, MotionVectors.Double);
        _entranceClock.Changed += Apply;
        var duration = full ? totalMs : 340;
        _ = _entranceClock.AnimateTo(duration, MotionSpec.Tween(TimeSpan.FromMilliseconds(duration), s_linear));
    }

    private static double Progress(double timeMs, double startMs, double durationMs)
        => durationMs <= 0 ? 1 : Math.Clamp((timeMs - startMs) / durationMs, 0, 1);

    private static void ApplyRise(Control? control, TranslateTransform? translate, double timeMs, double delayMs, double durationMs, bool full)
    {
        if (control is null)
        {
            return;
        }
        var p = ArcEasings.Enter.Ease(Progress(timeMs, delayMs, durationMs));
        control.Opacity = p;
        if (full && translate is not null)
        {
            if (p >= 0.995)
            {
                control.RenderTransform = null;
            }
            else
            {
                translate.Y = 12.0 * (1.0 - p);
                control.RenderTransform = translate;
            }
        }
    }

    private void SetCopyVisible()
    {
        if (_descriptionBlock is not null)
        {
            _descriptionBlock.Opacity = 1;
            _descriptionBlock.RenderTransform = null;
        }
        if (_actionsPanel is not null)
        {
            _actionsPanel.Opacity = 1;
            _actionsPanel.RenderTransform = null;
        }
        if (_footnoteSwap is not null)
        {
            _footnoteSwap.Opacity = 1;
            _footnoteSwap.RenderTransform = null;
        }
    }

    private bool CanRunLiveTriage
        => VisualRoot is not null
           && IsTriageLive
           && IsVisible
           && IsEffectivelyVisible
           && _isInViewport
           && !_isWindowHovered
           && _queue.Count > 0
           && ArcMotion.GetEffectiveLevel(this) == ArcMotionLevel.Full;

    private void UpdateLiveLoopState()
    {
        var canRun = CanRunLiveTriage;
        IsTriagePaused = !canRun;
        _windowStage?.ProductWindow.SetLiveState(canRun, _isWindowHovered);

        if (!canRun)
        {
            _arrivalTimer?.Pause();
            if (VisualRoot is null || !IsVisible || !IsEffectivelyVisible || !_isInViewport)
            {
                _routeTimer?.Pause();
            }
            return;
        }

        _routeTimer?.Resume();
        if (_arrivalTimer is null)
        {
            var initialDelay = _hasFiledInitial
                ? TriageInterval
                : TimeSpan.FromMilliseconds(Math.Min(1200, TriageInterval.TotalMilliseconds));
            _arrivalTimer = new PausableTimer(initialDelay, OnArrivalTick);
            _arrivalTimer.Start();
        }
        else
        {
            _arrivalTimer.Resume();
        }
    }

    private void ResetArrivalInterval()
    {
        if (_arrivalTimer is null)
        {
            return;
        }
        _arrivalTimer.Restart(TriageInterval);
        if (!CanRunLiveTriage)
        {
            _arrivalTimer.Pause();
        }
    }

    private void StopTimers()
    {
        _arrivalTimer?.Dispose();
        _arrivalTimer = null;
        _routeTimer?.Dispose();
        _routeTimer = null;
    }

    private void OnArrivalTick()
    {
        if (!CanRunLiveTriage)
        {
            UpdateLiveLoopState();
            return;
        }
        FileNextReport(immediate: false);
        _arrivalTimer?.Restart(TriageInterval);
    }

    private void OnViewportVisibilityChanged(object? sender, bool visible)
    {
        _isInViewport = visible;
        UpdateLiveLoopState();
    }

    private void OnWindowHoverChanged(bool hovered)
    {
        _isWindowHovered = hovered;
        UpdateLiveLoopState();
    }

    private void OnProductItemSelected(AuroraHeroTriageItem item)
    {
        SelectedItem = item;
        _windowStage?.ProductWindow.UpdateSelection(item, animateReasons: false);
    }

    private void OnPrimaryClick(object? sender, RoutedEventArgs e)
    {
        InvokePrimaryAction();
    }

    private void OnSecondaryClick(object? sender, RoutedEventArgs e)
    {
        InvokeSecondaryAction();
    }

    private void InvokePrimaryAction()
    {
        var args = new RoutedEventArgs(PrimaryActionInvokedEvent, this);
        RaiseEvent(args);
        if (PrimaryActionCommand is { } command && command.CanExecute(null))
        {
            command.Execute(null);
        }
        if (!args.Handled && !IsPrimaryCompleted)
        {
            IsPrimaryCompleted = true;
            SyncPrimaryButton();
            SyncFootnote();
            var doneLabel = PrimaryDoneLabel ?? AuroraHeroDefaults.PrimaryDoneLabel;
            _announcer?.Announce($"{doneLabel}. {AuroraHeroDefaults.SimulatedConfirmation}");
        }
    }

    private void InvokeSecondaryAction()
    {
        var args = new RoutedEventArgs(SecondaryActionInvokedEvent, this);
        RaiseEvent(args);
        if (SecondaryActionCommand is { } command && command.CanExecute(null))
        {
            command.Execute(null);
        }
        if (!args.Handled)
        {
            FileNextReport(immediate: false);
            ResetArrivalInterval();
        }
    }

    private void OnTopLevelKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.KeyModifiers != KeyModifiers.None || !IsVisible || !IsEffectivelyVisible || !_isInViewport)
        {
            return;
        }
        if (!TryMatchShortcutKey(ShortcutKey, e.Key))
        {
            return;
        }
        var focused = _topLevel?.FocusManager?.GetFocusedElement();
        if (focused is TextBox || focused is Input)
        {
            return;
        }
        if (focused is Visual visual && (visual.FindAncestorOfType<TextBox>() is not null || visual.FindAncestorOfType<Input>() is not null))
        {
            return;
        }
        e.Handled = true;
        InvokeSecondaryAction();
    }

    private static string? FormatShortcutDisplay(string? shortcut)
    {
        if (string.IsNullOrWhiteSpace(shortcut))
        {
            return null;
        }
        var trimmed = shortcut.Trim();
        return trimmed.Length == 1 ? char.ToUpperInvariant(trimmed[0]).ToString() : null;
    }

    private static bool TryMatchShortcutKey(string? shortcut, Key key)
    {
        if (string.IsNullOrWhiteSpace(shortcut))
        {
            return false;
        }
        var trimmed = shortcut.Trim();
        if (trimmed.Length != 1)
        {
            return false;
        }
        var expected = char.ToUpperInvariant(trimmed[0]) switch
        {
            'A' => Key.A, 'B' => Key.B, 'C' => Key.C, 'D' => Key.D, 'E' => Key.E,
            'F' => Key.F, 'G' => Key.G, 'H' => Key.H, 'I' => Key.I, 'J' => Key.J,
            'K' => Key.K, 'L' => Key.L, 'M' => Key.M, 'N' => Key.N, 'O' => Key.O,
            'P' => Key.P, 'Q' => Key.Q, 'R' => Key.R, 'S' => Key.S, 'T' => Key.T,
            'U' => Key.U, 'V' => Key.V, 'W' => Key.W, 'X' => Key.X, 'Y' => Key.Y,
            'Z' => Key.Z,
            '0' => Key.D0, '1' => Key.D1, '2' => Key.D2, '3' => Key.D3, '4' => Key.D4,
            '5' => Key.D5, '6' => Key.D6, '7' => Key.D7, '8' => Key.D8, '9' => Key.D9,
            _ => Key.None
        };
        return expected != Key.None && key == expected;
    }
}
