using System.Collections;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Metadata;
using Avalonia.Styling;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

/// <summary>
/// A tactile folder with photos peeking over its frosted glass rim. Hovering or clicking swings the front flap open
/// in 3D perspective while files fan out into an arc like a hand of cards; hovering or focusing a card lifts it and
/// nudges its neighbours apart; clicking a card flies it to the centre into a blurred preview while the remaining
/// cards tuck back into the folder.
/// </summary>
/// <remarks>
/// <para>Files come from <see cref="Items"/> (written inline in XAML) or <see cref="ItemsSource"/>, whose elements
/// may be <see cref="FolderStackItem"/>s, <see cref="ImageSource"/>s, <see cref="Uri"/>s or string paths. Up to
/// <see cref="MaxVisible"/> visible files fan out at once while the label counts all visible files.</para>
/// <para>All cards, the back plate and the glass flap are arranged once and moved solely via transform matrices in a
/// single shared spring loop that sleeps when settled, avoiding per-frame layout work and heap allocations. Under
/// reduced motion poses swap immediately and only the scrim fade runs; under <c>ReduceTransparency</c> the frosted
/// flap and scrim render as opaque surfaces with no backdrop blur.</para>
/// </remarks>
[TemplatePart(StagePart, typeof(FolderStackStage))]
[TemplatePart(BackPart, typeof(FolderStackBack))]
[TemplatePart(FlapPart, typeof(FolderStackFlap))]
[TemplatePart(TriggerPart, typeof(FolderStackTrigger))]
[TemplatePart(NameTextPart, typeof(TextBlock))]
[TemplatePart(CountTextPart, typeof(TextBlock))]
[TemplatePart(ScrimPart, typeof(FolderStackScrim))]
[TemplatePart(PreviewChromePart, typeof(Panel))]
[TemplatePart(PreviewTitlePart, typeof(TextBlock))]
[TemplatePart(CloseButtonPart, typeof(PhotosIconButton))]
[PseudoClasses(OpenPseudoClass, PreviewPseudoClass)]
public partial class FolderStack : TemplatedControl
{
    internal const string StagePart = "PART_Stage";
    internal const string BackPart = "PART_Back";
    internal const string FlapPart = "PART_Flap";
    internal const string TriggerPart = "PART_Trigger";
    internal const string NameTextPart = "PART_Name";
    internal const string CountTextPart = "PART_Count";
    internal const string ScrimPart = "PART_Scrim";
    internal const string PreviewChromePart = "PART_PreviewChrome";
    internal const string PreviewTitlePart = "PART_PreviewTitle";
    internal const string CloseButtonPart = "PART_CloseButton";

    /// <summary>Pseudo-class applied while the folder is open and files are fanned out.</summary>
    public const string OpenPseudoClass = ":open";

    /// <summary>Pseudo-class applied while a file card is open in the fly-out preview.</summary>
    public const string PreviewPseudoClass = ":preview";

    /// <summary>The files written inline in XAML, used while <see cref="ItemsSource"/> is null.</summary>
    public static readonly DirectProperty<FolderStack, AvaloniaList<FolderStackItem>> ItemsProperty =
        AvaloniaProperty.RegisterDirect<FolderStack, AvaloniaList<FolderStackItem>>(nameof(Items), o => o.Items);

    /// <summary>
    /// Bound collection of files (<see cref="FolderStackItem"/>s, <see cref="ImageSource"/>s, <see cref="Uri"/>s or
    /// strings). Takes precedence over <see cref="Items"/> and follows <c>INotifyCollectionChanged</c> while attached.
    /// </summary>
    public static readonly StyledProperty<IEnumerable?> ItemsSourceProperty =
        AvaloniaProperty.Register<FolderStack, IEnumerable?>(nameof(ItemsSource));

    /// <summary>Folder name displayed under the folder and used for its accessible name (default "Folder").</summary>
    public static readonly StyledProperty<string> LabelProperty =
        AvaloniaProperty.Register<FolderStack, string>(nameof(Label), "Folder");

    /// <summary>Format string for the total file count shown under the folder (default "{0} files").</summary>
    public static readonly StyledProperty<string> CountFormatProperty =
        AvaloniaProperty.Register<FolderStack, string>(nameof(CountFormat), "{0} files");

    /// <summary>Accessible name format for each file card button; {0} is the file title (default "Preview {0}").</summary>
    public static readonly StyledProperty<string> PreviewLabelFormatProperty =
        AvaloniaProperty.Register<FolderStack, string>(nameof(PreviewLabelFormat), "Preview {0}");

    /// <summary>Accessible label for the preview close button (default "Close preview").</summary>
    public static readonly StyledProperty<string> CloseLabelProperty =
        AvaloniaProperty.Register<FolderStack, string>(nameof(CloseLabel), "Close preview");

    /// <summary>Whether the folder flap is open and its files are fanned out. Supports two-way binding.</summary>
    public static readonly StyledProperty<bool> IsOpenProperty =
        AvaloniaProperty.Register<FolderStack, bool>(nameof(IsOpen), false, defaultBindingMode: BindingMode.TwoWay);

    /// <summary>
    /// Whether hovering a mouse pointer over the folder opens it and leaving the stage closes it, unless pinned open by
    /// a click (default true). Touch and keyboard always toggle via click/activation.
    /// </summary>
    public static readonly StyledProperty<bool> OpenOnHoverProperty =
        AvaloniaProperty.Register<FolderStack, bool>(nameof(OpenOnHover), true);

    /// <summary>Maximum number of visible files fanned at once (default 5; clamped to 1–12). The label counts all visible files.</summary>
    public static readonly StyledProperty<int> MaxVisibleProperty =
        AvaloniaProperty.Register<FolderStack, int>(nameof(MaxVisible), 5,
            coerce: static (_, value) => Math.Clamp(value, 1, 12));

    /// <summary>The file currently open in the fly-out preview, or null. Supports two-way binding.</summary>
    public static readonly StyledProperty<FolderStackItem?> SelectedItemProperty =
        AvaloniaProperty.Register<FolderStack, FolderStackItem?>(nameof(SelectedItem), null, defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Internal token-bound reduced transparency state forwarded to the frosted flap and scrim.</summary>
    internal static readonly StyledProperty<bool> ReduceTransparencyProperty =
        AvaloniaProperty.Register<FolderStack, bool>(nameof(ReduceTransparency));

    /// <summary>Raised whenever <see cref="IsOpen"/> changes, whether by hover, click, keyboard or code.</summary>
    public static readonly RoutedEvent<FolderStackOpenChangedEventArgs> OpenChangedEvent =
        RoutedEvent.Register<FolderStack, FolderStackOpenChangedEventArgs>(nameof(OpenChanged), RoutingStrategies.Bubble);

    /// <summary>Raised whenever <see cref="SelectedItem"/> changes (a file opens in preview or the preview closes).</summary>
    public static readonly RoutedEvent<FolderStackSelectionChangedEventArgs> SelectionChangedEvent =
        RoutedEvent.Register<FolderStack, FolderStackSelectionChangedEventArgs>(nameof(SelectionChanged), RoutingStrategies.Bubble);

    /// <summary>Raised when the user activates an enabled file card via click, tap, Enter or Space.</summary>
    public static readonly RoutedEvent<FolderStackItemInvokedEventArgs> ItemInvokedEvent =
        RoutedEvent.Register<FolderStack, FolderStackItemInvokedEventArgs>(nameof(ItemInvoked), RoutingStrategies.Bubble);

    private readonly PhotosItemFeed<FolderStackItem> _feed;
    private readonly List<FolderStackItem> _observedItems = new();
    private readonly List<FolderStackItem> _visibleItems = new();
    private readonly List<FolderStackItem> _fannedItems = new();
    private readonly List<FolderStackCard> _cardPool = new();

    private FolderStackStage? _stage;
    private FolderStackBack? _back;
    private FolderStackFlap? _flap;
    private FolderStackTrigger? _trigger;
    private TextBlock? _nameText;
    private TextBlock? _countText;
    private FolderStackScrim? _scrim;
    private Panel? _previewChrome;
    private TextBlock? _previewTitle;
    private PhotosIconButton? _closeButton;

    private Size _stageSize = new(FolderStackGeometry.DefaultStageWidth, FolderStackGeometry.DefaultStageHeight);
    private double _cachedFlapPerspective = FolderStackGeometry.FlapPerspective;
    private ImmutablePen? _sharedCardEdgePen;
    private BoxShadows _sharedCardShadow;
    private Thickness _sharedCardShadowPadding = new(2);
    private CornerRadius _sharedCardCornerRadius = FolderStackSharedResources.DefaultCardRadius;
    private StreamGeometry? _sharedCardClipGeometry = FolderStackSharedResources.DefaultCardClip;
    private Color _sharedCardSurfaceColor = Color.FromRgb(0xEC, 0xEC, 0xEF);
    private bool _sharedCardAppearanceValid;
    private string? _lastLabelText;
    private string? _lastCountFormat;
    private int _lastVisibleCount = -1;
    private double _lastPreviewTitleTop = double.NaN;
    private int _activeIndex = -1;
    private int _previewIndex = -1;
    private int _returningPreviewIndex = -1;
    private bool _attached;
    private bool _pinnedByClick;
    private bool _suppressHoverUntilLeave;
    private bool _syncingSelection;

    static FolderStack()
    {
        ClipToBoundsProperty.OverrideDefaultValue<FolderStack>(true);
        FocusAdornerProperty.OverrideDefaultValue<FolderStack>(null);
        AutomationProperties.AccessibilityViewProperty.OverrideDefaultValue<FolderStack>(AccessibilityView.Content);
    }

    /// <summary>Creates a new <see cref="FolderStack"/>.</summary>
    public FolderStack()
    {
        _feed = new PhotosItemFeed<FolderStackItem>(ConvertItem, OnFeedChanged);
    }

    /// <inheritdoc cref="ItemsProperty"/>
    [Content]
    public AvaloniaList<FolderStackItem> Items => _feed.Items;

    /// <inheritdoc cref="ItemsSourceProperty"/>
    public IEnumerable? ItemsSource
    {
        get => GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    /// <inheritdoc cref="LabelProperty"/>
    public string Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <inheritdoc cref="CountFormatProperty"/>
    public string CountFormat
    {
        get => GetValue(CountFormatProperty);
        set => SetValue(CountFormatProperty, value);
    }

    /// <inheritdoc cref="PreviewLabelFormatProperty"/>
    public string PreviewLabelFormat
    {
        get => GetValue(PreviewLabelFormatProperty);
        set => SetValue(PreviewLabelFormatProperty, value);
    }

    /// <inheritdoc cref="CloseLabelProperty"/>
    public string CloseLabel
    {
        get => GetValue(CloseLabelProperty);
        set => SetValue(CloseLabelProperty, value);
    }

    /// <inheritdoc cref="IsOpenProperty"/>
    public bool IsOpen
    {
        get => GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    /// <inheritdoc cref="OpenOnHoverProperty"/>
    public bool OpenOnHover
    {
        get => GetValue(OpenOnHoverProperty);
        set => SetValue(OpenOnHoverProperty, value);
    }

    /// <inheritdoc cref="MaxVisibleProperty"/>
    public int MaxVisible
    {
        get => GetValue(MaxVisibleProperty);
        set => SetValue(MaxVisibleProperty, value);
    }

    /// <inheritdoc cref="SelectedItemProperty"/>
    public FolderStackItem? SelectedItem
    {
        get => GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    internal bool ReduceTransparency
    {
        get => GetValue(ReduceTransparencyProperty);
        set => SetValue(ReduceTransparencyProperty, value);
    }

    /// <inheritdoc cref="OpenChangedEvent"/>
    public event EventHandler<FolderStackOpenChangedEventArgs>? OpenChanged
    {
        add => AddHandler(OpenChangedEvent, value);
        remove => RemoveHandler(OpenChangedEvent, value);
    }

    /// <inheritdoc cref="SelectionChangedEvent"/>
    public event EventHandler<FolderStackSelectionChangedEventArgs>? SelectionChanged
    {
        add => AddHandler(SelectionChangedEvent, value);
        remove => RemoveHandler(SelectionChangedEvent, value);
    }

    /// <inheritdoc cref="ItemInvokedEvent"/>
    public event EventHandler<FolderStackItemInvokedEventArgs>? ItemInvoked
    {
        add => AddHandler(ItemInvokedEvent, value);
        remove => RemoveHandler(ItemInvokedEvent, value);
    }

    /// <summary>Visible items currently counted by the folder label.</summary>
    internal IReadOnlyList<FolderStackItem> VisibleItems => _visibleItems;

    /// <summary>Visible items currently fanned in the hand (at most <see cref="MaxVisible"/>).</summary>
    internal IReadOnlyList<FolderStackItem> FannedItems => _fannedItems;

    /// <summary>Pooled card controls (inspected by unit and performance tests).</summary>
    internal IReadOnlyList<FolderStackCard> CardPool => _cardPool;

    /// <summary>Currently hovered or keyboard-focused card index, or -1.</summary>
    internal int ActiveCardIndex => _activeIndex;

    /// <summary>Index of the currently previewed card in <see cref="FannedItems"/>, or -1.</summary>
    internal int PreviewCardIndex => _previewIndex;

    /// <summary>True when the active theme variant is Dark.</summary>
    internal bool IsDarkTheme => ActualThemeVariant == ThemeVariant.Dark;

    /// <summary>Shared card rim pen cached once per theme for all pooled cards.</summary>
    internal ImmutablePen? SharedCardEdgePen
    {
        get
        {
            EnsureSharedCardAppearance();
            return _sharedCardEdgePen;
        }
    }

    /// <summary>Shared card drop shadow cached once per theme for all pooled cards.</summary>
    internal BoxShadows SharedCardShadow
    {
        get
        {
            EnsureSharedCardAppearance();
            return _sharedCardShadow;
        }
    }

    /// <summary>Shared outer padding around each card's cached shadow/rim layer so shadows never clip.</summary>
    internal Thickness SharedCardShadowPadding
    {
        get
        {
            EnsureSharedCardAppearance();
            return _sharedCardShadowPadding;
        }
    }

    /// <summary>Shared card corner radius (<c>RadiusStep22</c>) cached once per theme for all pooled cards.</summary>
    internal CornerRadius SharedCardCornerRadius
    {
        get
        {
            EnsureSharedCardAppearance();
            return _sharedCardCornerRadius;
        }
    }

    /// <summary>Shared rounded clip geometry for each card's photo, or null when the theme zeroes radii.</summary>
    internal StreamGeometry? SharedCardClipGeometry
    {
        get
        {
            EnsureSharedCardAppearance();
            return _sharedCardClipGeometry;
        }
    }

    /// <summary>Shared muted card surface color cached once per theme for placeholder blends.</summary>
    internal Color SharedCardSurfaceColor
    {
        get
        {
            EnsureSharedCardAppearance();
            return _sharedCardSurfaceColor;
        }
    }

    /// <summary>Opens the folder and pins it open until closed.</summary>
    public void Open()
    {
        _pinnedByClick = true;
        SetCurrentValue(IsOpenProperty, true);
    }

    /// <summary>Closes any active preview and tucks all files back into the folder.</summary>
    public void Close()
    {
        if (SelectedItem is not null)
        {
            ClosePreview(restoreFocus: false, byKeyboard: false);
        }
        _pinnedByClick = false;
        SetCurrentValue(IsOpenProperty, false);
    }

    /// <summary>Toggles the folder between open and closed.</summary>
    public void Toggle()
    {
        if (IsOpen)
        {
            Close();
        }
        else
        {
            Open();
        }
    }

    /// <summary>Opens <paramref name="item"/> in the fly-out preview (opening the folder first if needed).</summary>
    public void OpenPreview(FolderStackItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!item.IsEnabled || !item.IsVisible)
        {
            return;
        }
        if (!_fannedItems.Contains(item))
        {
            return;
        }
        if (!IsOpen)
        {
            _pinnedByClick = true;
            SetCurrentValue(IsOpenProperty, true);
        }
        SetCurrentValue(SelectedItemProperty, item);
    }

    /// <summary>Closes the fly-out preview if one is open.</summary>
    public void ClosePreview() => ClosePreview(restoreFocus: false, byKeyboard: false);

    internal void ClosePreview(bool restoreFocus, bool byKeyboard)
    {
        var previousIndex = _previewIndex;
        if (SelectedItem is null && previousIndex < 0)
        {
            return;
        }
        _returningPreviewIndex = previousIndex;
        SetCurrentValue(SelectedItemProperty, null);

        if (restoreFocus && previousIndex >= 0 && previousIndex < _fannedItems.Count && previousIndex < _cardPool.Count)
        {
            var card = _cardPool[previousIndex];
            if (card.Focusable)
            {
                card.Focus(byKeyboard ? NavigationMethod.Tab : NavigationMethod.Pointer);
            }
        }
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        if (_closeButton is not null)
        {
            _closeButton.Click -= OnCloseButtonClick;
        }
        if (_stage is not null)
        {
            _stage.Owner = null;
        }
        if (_back is not null)
        {
            _back.Owner = null;
        }
        if (_flap is not null)
        {
            _flap.Owner = null;
        }
        if (_trigger is not null)
        {
            _trigger.Owner = null;
        }
        if (_scrim is not null)
        {
            _scrim.Owner = null;
        }

        _stage = e.NameScope.Find<FolderStackStage>(StagePart);
        _back = e.NameScope.Find<FolderStackBack>(BackPart);
        _flap = e.NameScope.Find<FolderStackFlap>(FlapPart);
        _trigger = e.NameScope.Find<FolderStackTrigger>(TriggerPart);
        _nameText = e.NameScope.Find<TextBlock>(NameTextPart);
        _countText = e.NameScope.Find<TextBlock>(CountTextPart);
        _scrim = e.NameScope.Find<FolderStackScrim>(ScrimPart);
        _previewChrome = e.NameScope.Find<Panel>(PreviewChromePart);
        _previewTitle = e.NameScope.Find<TextBlock>(PreviewTitlePart);
        _closeButton = e.NameScope.Find<PhotosIconButton>(CloseButtonPart);

        if (_stage is not null)
        {
            _stage.Owner = this;
            // Re-attach any already-pooled cards into the new stage.
            for (var i = 0; i < _cardPool.Count; i++)
            {
                var card = _cardPool[i];
                if (card.Parent is Panel oldParent)
                {
                    oldParent.Children.Remove(card);
                }
                _stage.Children.Add(card);
            }
        }
        if (_back is not null)
        {
            _back.Owner = this;
        }
        if (_flap is not null)
        {
            _flap.Owner = this;
            _flap.ReduceTransparency = ReduceTransparency;
        }
        if (_trigger is not null)
        {
            _trigger.Owner = this;
        }
        if (_scrim is not null)
        {
            _scrim.Owner = this;
            _scrim.ReduceTransparency = ReduceTransparency;
        }
        if (_closeButton is not null)
        {
            _closeButton.Click += OnCloseButtonClick;
            AutomationProperties.SetName(_closeButton, CloseLabel);
        }

        _lastPreviewTitleTop = double.NaN;
        _lastVisibleCount = -1;
        RefreshCachedMetrics();
        RebuildItems(immediate: true);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        ActualThemeVariantChanged += OnThemeVariantChanged;
        ResourcesChanged += OnResourcesChanged;
        // _feed.Attach() invokes OnFeedChanged -> ObserveItems + RebuildItems cleanly without duplicate work.
        _feed.Attach();
        InvalidateAllAppearance();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        ActualThemeVariantChanged -= OnThemeVariantChanged;
        ResourcesChanged -= OnResourcesChanged;
        StopMotionLoop();
        UnobserveItems();
        _feed.Detach();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ItemsSourceProperty)
        {
            _feed.ItemsSource = change.GetNewValue<IEnumerable?>();
        }
        else if (change.Property == MaxVisibleProperty)
        {
            RebuildItems(immediate: false);
        }
        else if (change.Property == LabelProperty || change.Property == CountFormatProperty)
        {
            UpdateLabels();
        }
        else if (change.Property == PreviewLabelFormatProperty)
        {
            UpdateCardLabels();
        }
        else if (change.Property == CloseLabelProperty)
        {
            if (_closeButton is not null)
            {
                AutomationProperties.SetName(_closeButton, CloseLabel);
            }
        }
        else if (change.Property == ReduceTransparencyProperty)
        {
            var reduce = change.GetNewValue<bool>();
            if (_flap is not null)
            {
                _flap.ReduceTransparency = reduce;
            }
            if (_scrim is not null)
            {
                _scrim.ReduceTransparency = reduce;
            }
        }
        else if (change.Property == IsOpenProperty)
        {
            var isOpen = change.GetNewValue<bool>();
            if (!isOpen)
            {
                _activeIndex = -1;
                _pinnedByClick = false;
                if (SelectedItem is not null)
                {
                    _returningPreviewIndex = _previewIndex;
                    SetCurrentValue(SelectedItemProperty, null);
                }
            }
            UpdatePseudoClasses();
            UpdateCardInteractivity();
            UpdateMotionTargets(MotionTrigger.OpenState);
            RaiseEvent(new FolderStackOpenChangedEventArgs(OpenChangedEvent, isOpen));
        }
        else if (change.Property == SelectedItemProperty)
        {
            OnSelectedItemChanged(
                change.GetOldValue<FolderStackItem?>(),
                change.GetNewValue<FolderStackItem?>());
        }
    }

    private void OnSelectedItemChanged(FolderStackItem? oldItem, FolderStackItem? newItem)
    {
        if (_syncingSelection)
        {
            return;
        }

        var oldIndex = _previewIndex;
        var resolvedIndex = newItem is not null && newItem.IsVisible && newItem.IsEnabled
            ? _fannedItems.IndexOf(newItem)
            : -1;

        if (newItem is not null && resolvedIndex < 0)
        {
            // Non-fanned or disabled item cannot be previewed.
            _syncingSelection = true;
            try
            {
                SetCurrentValue(SelectedItemProperty, null);
            }
            finally
            {
                _syncingSelection = false;
            }
            return;
        }

        if (resolvedIndex < 0 && oldIndex >= 0 && _returningPreviewIndex < 0)
        {
            _returningPreviewIndex = oldIndex;
        }
        else if (resolvedIndex >= 0)
        {
            _returningPreviewIndex = -1;
        }

        _previewIndex = resolvedIndex;
        UpdatePseudoClasses();
        UpdateCardZIndices();
        UpdateCardInteractivity();
        UpdatePreviewChrome();
        UpdateMotionTargets(MotionTrigger.Preview);

        if (resolvedIndex >= 0 && _closeButton is not null)
        {
            _closeButton.Focus(NavigationMethod.Tab);
        }

        RaiseEvent(new FolderStackSelectionChangedEventArgs(SelectionChangedEvent, oldItem, newItem));
    }

    internal void OnStageViewportChanged(Size size)
    {
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }
        if (Math.Abs(size.Width - _stageSize.Width) < 0.25 && Math.Abs(size.Height - _stageSize.Height) < 0.25)
        {
            return;
        }
        _stageSize = size;
        UpdatePreviewTitlePosition();
        UpdateMotionTargets(MotionTrigger.Layout, immediate: true);
    }

    private void OnFeedChanged()
    {
        if (_attached)
        {
            ObserveItems();
        }
        RebuildItems(immediate: !_motionInitialized);
    }

    private void ObserveItems()
    {
        UnobserveItems();
        var current = _feed.Current;
        for (var i = 0; i < current.Count; i++)
        {
            var item = current[i];
            item.PropertyChanged += OnItemPropertyChanged;
            _observedItems.Add(item);
        }
    }

    private void UnobserveItems()
    {
        for (var i = 0; i < _observedItems.Count; i++)
        {
            _observedItems[i].PropertyChanged -= OnItemPropertyChanged;
        }
        _observedItems.Clear();
    }

    private void OnItemPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        var prop = e.Property;
        if (prop == FolderStackItem.IsVisibleProperty)
        {
            RebuildItems(immediate: false);
            return;
        }

        if (sender is not FolderStackItem item)
        {
            return;
        }

        // Non-fanned items only affect count (via IsVisible above); ignore their visual/label changes in O(1).
        var fannedIndex = _fannedItems.IndexOf(item);
        if (fannedIndex < 0 || fannedIndex >= _cardPool.Count)
        {
            return;
        }

        var card = _cardPool[fannedIndex];
        if (prop == FolderStackItem.ImageSourceProperty)
        {
            card.UpdateImageSource(item.ImageSource);
        }
        else if (prop == FolderStackItem.AccentColorProperty)
        {
            card.InvalidatePlaceholder();
        }
        else if (prop == FolderStackItem.TitleProperty || prop == FolderStackItem.AltProperty)
        {
            var title = item.DisplayTitle(fannedIndex);
            card.UpdateTitle(title, FormatPreviewLabel(title));
            if (fannedIndex == _previewIndex && _previewTitle is not null)
            {
                _previewTitle.Text = title;
            }
        }
        else if (prop == FolderStackItem.IsEnabledProperty)
        {
            var enabled = item.IsEnabled;
            card.UpdateEnabled(enabled);
            if (!enabled)
            {
                if (_activeIndex == fannedIndex)
                {
                    _activeIndex = -1;
                    UpdateMotionTargets(MotionTrigger.Hover);
                }
                if (_previewIndex == fannedIndex && ReferenceEquals(SelectedItem, item))
                {
                    _returningPreviewIndex = -1;
                    SetCurrentValue(SelectedItemProperty, null);
                }
            }
            card.SetInteractive(IsOpen, _previewIndex >= 0, fannedIndex == _previewIndex);
        }
    }

    private void RebuildItems(bool immediate)
    {
        _visibleItems.Clear();
        _fannedItems.Clear();

        var source = _feed.Current;
        var max = MaxVisible;
        for (var i = 0; i < source.Count; i++)
        {
            var item = source[i];
            if (!item.IsVisible)
            {
                continue;
            }
            _visibleItems.Add(item);
            if (_fannedItems.Count < max)
            {
                _fannedItems.Add(item);
            }
        }

        // Grow the reusable card pool only when needed; extra pooled cards stay hidden and unbound.
        EnsureCardPool(_fannedItems.Count);
        for (var i = 0; i < _fannedItems.Count; i++)
        {
            var item = _fannedItems[i];
            var card = _cardPool[i];
            if (!card.IsVisible)
            {
                card.IsVisible = true;
            }
            var title = item.DisplayTitle(i);
            var needsBind = !ReferenceEquals(card.Item, item)
                || card.SlotIndex != i
                || !string.Equals(card.BoundTitle, title, StringComparison.Ordinal);
            if (needsBind)
            {
                card.Bind(item, i, title, FormatPreviewLabel(title));
            }
            else
            {
                card.UpdateImageSource(item.ImageSource);
                card.UpdateEnabled(item.IsEnabled);
            }
        }
        for (var i = _fannedItems.Count; i < _cardPool.Count; i++)
        {
            _cardPool[i].Unbind();
        }

        if (_activeIndex >= _fannedItems.Count || (_activeIndex >= 0 && !_fannedItems[_activeIndex].IsEnabled))
        {
            _activeIndex = -1;
        }

        // Keep SelectedItem in sync if the previewed item was removed, hidden or disabled.
        var selected = SelectedItem;
        if (selected is not null)
        {
            var newIndex = selected.IsVisible && selected.IsEnabled ? _fannedItems.IndexOf(selected) : -1;
            if (newIndex < 0)
            {
                _previewIndex = -1;
                _returningPreviewIndex = -1;
                _syncingSelection = true;
                try
                {
                    SetCurrentValue(SelectedItemProperty, null);
                }
                finally
                {
                    _syncingSelection = false;
                }
                RaiseEvent(new FolderStackSelectionChangedEventArgs(SelectionChangedEvent, selected, null));
            }
            else
            {
                _previewIndex = newIndex;
            }
        }
        else
        {
            _previewIndex = -1;
        }

        if (_returningPreviewIndex >= _fannedItems.Count)
        {
            _returningPreviewIndex = -1;
        }

        UpdateLabels();
        UpdateCardZIndices();
        UpdateCardInteractivity();
        UpdatePreviewChrome();
        UpdatePseudoClasses();
        UpdateMotionTargets(MotionTrigger.Layout, immediate: immediate);
    }

    private void EnsureCardPool(int needed)
    {
        while (_cardPool.Count < needed)
        {
            var card = new FolderStackCard { Owner = this };
            _cardPool.Add(card);
            _stage?.Children.Add(card);
        }
    }

    private void UpdateLabels()
    {
        var label = Label ?? string.Empty;
        var countFormat = CountFormat;
        var visibleCount = _visibleItems.Count;
        if (_lastVisibleCount == visibleCount &&
            string.Equals(_lastLabelText, label, StringComparison.Ordinal) &&
            string.Equals(_lastCountFormat, countFormat, StringComparison.Ordinal))
        {
            return;
        }
        _lastVisibleCount = visibleCount;
        _lastLabelText = label;
        _lastCountFormat = countFormat;

        var countText = FormatCount(visibleCount);
        if (_nameText is not null)
        {
            _nameText.Text = label;
        }
        if (_countText is not null)
        {
            _countText.Text = countText;
        }
        if (_trigger is not null)
        {
            AutomationProperties.SetName(_trigger, string.IsNullOrWhiteSpace(label)
                ? countText
                : $"{label}, {countText}");
        }
        AutomationProperties.SetName(this, string.IsNullOrWhiteSpace(label) ? "Folder" : label);
    }

    private void UpdateCardLabels()
    {
        for (var i = 0; i < _fannedItems.Count && i < _cardPool.Count; i++)
        {
            _cardPool[i].UpdateAccessibleName(FormatPreviewLabel(_fannedItems[i].DisplayTitle(i)));
        }
    }

    private void UpdateCardZIndices()
    {
        for (var i = 0; i < _fannedItems.Count && i < _cardPool.Count; i++)
        {
            var z = i == _previewIndex || i == _returningPreviewIndex ? 61 : 1 + i;
            if (_cardPool[i].ZIndex != z)
            {
                _cardPool[i].ZIndex = z;
            }
        }
    }

    private void UpdateCardInteractivity()
    {
        var isOpen = IsOpen;
        var hasPreview = _previewIndex >= 0;
        for (var i = 0; i < _fannedItems.Count && i < _cardPool.Count; i++)
        {
            _cardPool[i].SetInteractive(isOpen, hasPreview, i == _previewIndex);
        }
    }

    private void UpdatePreviewChrome()
    {
        if (_previewTitle is not null)
        {
            if (_previewIndex >= 0 && _previewIndex < _fannedItems.Count)
            {
                _previewTitle.Text = _fannedItems[_previewIndex].DisplayTitle(_previewIndex);
            }
        }
        UpdatePreviewTitlePosition();
    }

    private void UpdatePreviewTitlePosition()
    {
        if (_previewTitle is null)
        {
            return;
        }
        var previewScale = FolderStackGeometry.PreviewScale(_stageSize.Width, _stageSize.Height);
        var top = Math.Max(0, FolderStackGeometry.PreviewTitleTop(_stageSize.Height, previewScale));
        if (Math.Abs(top - _lastPreviewTitleTop) < 0.25)
        {
            return;
        }
        _lastPreviewTitleTop = top;
        _previewTitle.Margin = new Thickness(16, top, 16, 0);
    }

    private void UpdatePseudoClasses()
    {
        PseudoClasses.Set(OpenPseudoClass, IsOpen);
        PseudoClasses.Set(PreviewPseudoClass, _previewIndex >= 0);
    }

    private void OnCloseButtonClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        ClosePreview(restoreFocus: true, byKeyboard: false);
    }

    private void OnThemeVariantChanged(object? sender, EventArgs e) => InvalidateAllAppearance();

    private void OnResourcesChanged(object? sender, ResourcesChangedEventArgs e) => InvalidateAllAppearance();

    private void RefreshCachedMetrics()
    {
        _cachedFlapPerspective = ReadTokenDouble(FolderStackTokenKind.FlapPerspective, FolderStackGeometry.FlapPerspective);
    }

    private void EnsureSharedCardAppearance()
    {
        if (_sharedCardAppearanceValid)
        {
            return;
        }
        _sharedCardAppearanceValid = true;
        var isDark = IsDarkTheme;
        var edgeColor = ReadTokenColor(FolderStackTokenKind.CardEdgeColor,
            isDark ? Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x0F, 0x00, 0x00, 0x00));
        _sharedCardEdgePen = edgeColor.A > 0 ? new ImmutablePen(new ImmutableSolidColorBrush(edgeColor), 1.0) : null;
        _sharedCardShadow = ReadTokenBoxShadows(FolderStackTokenKind.CardShadow);
        _sharedCardShadowPadding = FolderStackSharedResources.ComputeShadowPadding(_sharedCardShadow, minMargin: 2);
        _sharedCardCornerRadius = ArcTokens.GetCornerRadius(this, ArcDesignTokenKind.RadiusStep22, FolderStackSharedResources.DefaultCardRadius);
        _sharedCardClipGeometry = _sharedCardCornerRadius == default
            ? null
            : _sharedCardCornerRadius == FolderStackSharedResources.DefaultCardRadius
                ? FolderStackSharedResources.DefaultCardClip
                : FolderStackFlap.BuildRoundedRectGeometry(FolderStackSharedResources.DefaultCardSize, _sharedCardCornerRadius);
        _sharedCardSurfaceColor = ArcTokens.GetColor(this, ArcDesignTokenKind.SurfaceMuted);
    }

    private void InvalidateAllAppearance()
    {
        RefreshCachedMetrics();
        _sharedCardAppearanceValid = false;
        _back?.InvalidateAppearance();
        _flap?.InvalidateAppearance();
        _scrim?.InvalidateAppearance();
        for (var i = 0; i < _cardPool.Count; i++)
        {
            _cardPool[i].InvalidateAppearance();
        }
    }

    private string FormatCount(int count)
    {
        var fmt = string.IsNullOrEmpty(CountFormat) ? "{0} files" : CountFormat;
        try
        {
            return string.Format(CultureInfo.CurrentCulture, fmt, count);
        }
        catch (FormatException)
        {
            return $"{count} files";
        }
    }

    private string FormatPreviewLabel(string title)
    {
        var fmt = string.IsNullOrEmpty(PreviewLabelFormat) ? "Preview {0}" : PreviewLabelFormat;
        try
        {
            return string.Format(CultureInfo.CurrentCulture, fmt, title);
        }
        catch (FormatException)
        {
            return $"Preview {title}";
        }
    }

    private static FolderStackItem? ConvertItem(object? element) => element switch
    {
        FolderStackItem item => item,
        _ when PhotosItemFeed<FolderStackItem>.SourceOf(element) is { } source => new FolderStackItem { ImageSource = source },
        _ => null
    };

    internal Color ReadTokenColor(FolderStackTokenKind kind, Color fallback)
    {
        var key = FolderStackTokens.Key(kind);
        if (this.TryFindResource(key, ActualThemeVariant, out var value))
        {
            if (value is Color color)
            {
                return color;
            }
            if (value is ISolidColorBrush solid)
            {
                return solid.Color;
            }
        }
        return fallback;
    }

    internal double ReadTokenDouble(FolderStackTokenKind kind, double fallback)
    {
        var key = FolderStackTokens.Key(kind);
        if (this.TryFindResource(key, ActualThemeVariant, out var value) && value is double d && double.IsFinite(d))
        {
            return d;
        }
        return fallback;
    }

    internal BoxShadows ReadTokenBoxShadows(FolderStackTokenKind kind)
    {
        var key = FolderStackTokens.Key(kind);
        if (this.TryFindResource(key, ActualThemeVariant, out var value) && value is BoxShadows shadows)
        {
            return shadows;
        }
        return default;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FolderStackAutomationPeer(this);

    private sealed class FolderStackAutomationPeer(FolderStack owner) : ControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;
    }
}
