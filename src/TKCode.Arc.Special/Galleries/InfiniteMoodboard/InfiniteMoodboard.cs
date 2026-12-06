using System.Collections.Specialized;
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
using Avalonia.Metadata;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// An endless two-dimensional photo moodboard that pans infinitely in every direction with momentum physics, depth-driven
/// parallax trailing, subtle velocity tilt, and a smooth shared-element spring morph that expands any photo to fill the
/// frame and flies it back to its exact live slot on close.
/// </summary>
/// <remarks>
/// <para>Items tile toroidally modulo a deterministic non-repeating period so only the visible cells (plus a small overscan
/// ring) are mounted in a recycled pool of tiles; panning arbitrary distances allocates no new visual controls.</para>
/// <para>Under reduced motion, fling coasting, velocity lean and depth trailing are disabled and opening or closing
/// crossfades in place; with motion off every transition completes immediately.</para>
/// </remarks>
[TemplatePart(RootPart, typeof(Panel))]
[TemplatePart(FramePart, typeof(Border))]
[TemplatePart(BoardLayerPart, typeof(MoodboardCanvasPanel))]
[TemplatePart(BackdropPart, typeof(Border))]
[TemplatePart(OverlayHostPart, typeof(MoodboardOverlayPanel))]
[TemplatePart(ExpandedPhotoPart, typeof(MoodboardExpandedCard))]
[TemplatePart(ChromePart, typeof(Panel))]
[TemplatePart(CloseButtonPart, typeof(PhotosIconButton))]
[TemplatePart(PreviousButtonPart, typeof(PhotosIconButton))]
[TemplatePart(NextButtonPart, typeof(PhotosIconButton))]
[TemplatePart(CaptionBarPart, typeof(Border))]
[TemplatePart(CaptionTitlePart, typeof(TextBlock))]
[TemplatePart(CaptionTextPart, typeof(TextBlock))]
[TemplatePart(StatusPart, typeof(TextBlock))]
[PseudoClasses(OpenPseudoClass, DraggingPseudoClass)]
public partial class InfiniteMoodboard : TemplatedControl
{
    internal const string RootPart = "PART_Root";
    internal const string FramePart = "PART_Frame";
    internal const string BoardLayerPart = "PART_BoardLayer";
    internal const string BackdropPart = "PART_Backdrop";
    internal const string OverlayHostPart = "PART_OverlayHost";
    internal const string ExpandedPhotoPart = "PART_ExpandedPhoto";
    internal const string ChromePart = "PART_Chrome";
    internal const string CloseButtonPart = "PART_CloseButton";
    internal const string PreviousButtonPart = "PART_PreviousButton";
    internal const string NextButtonPart = "PART_NextButton";
    internal const string CaptionBarPart = "PART_CaptionBar";
    internal const string CaptionTitlePart = "PART_CaptionTitle";
    internal const string CaptionTextPart = "PART_CaptionText";
    internal const string StatusPart = "PART_Status";

    /// <summary>Pseudo-class applied while a photo is expanded to fill the frame.</summary>
    public const string OpenPseudoClass = ":open";

    /// <summary>Pseudo-class applied while the user is actively dragging the canvas.</summary>
    public const string DraggingPseudoClass = ":dragging";

    /// <summary>The collection of <see cref="MoodboardItem"/> entries tiled infinitely across the canvas.</summary>
    public static readonly StyledProperty<IList<MoodboardItem>?> ItemsProperty =
        AvaloniaProperty.Register<InfiniteMoodboard, IList<MoodboardItem>?>(nameof(Items));

    /// <summary>The currently expanded item, or null when viewing the board. Supports two-way binding.</summary>
    public static readonly StyledProperty<MoodboardItem?> SelectedItemProperty =
        AvaloniaProperty.Register<InfiniteMoodboard, MoodboardItem?>(nameof(SelectedItem), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Width of one cell slot in the infinite tiling grid, in pixels (default 200).</summary>
    public static readonly StyledProperty<double> CellWidthProperty =
        AvaloniaProperty.Register<InfiniteMoodboard, double>(nameof(CellWidth), 200d,
            coerce: static (_, value) => double.IsFinite(value) ? Math.Clamp(value, 48d, 800d) : 200d);

    /// <summary>Height of one cell slot in the infinite tiling grid, in pixels (default 220).</summary>
    public static readonly StyledProperty<double> CellHeightProperty =
        AvaloniaProperty.Register<InfiniteMoodboard, double>(nameof(CellHeight), 220d,
            coerce: static (_, value) => double.IsFinite(value) ? Math.Clamp(value, 48d, 800d) : 220d);

    /// <summary>Minimum spacing between adjacent cells in both axes, in pixels (default 18).</summary>
    public static readonly StyledProperty<double> GapProperty =
        AvaloniaProperty.Register<InfiniteMoodboard, double>(nameof(Gap), 18d,
            coerce: static (_, value) => double.IsFinite(value) ? Math.Clamp(value, 0d, 160d) : 18d);

    /// <summary>
    /// Per-60Hz-frame momentum retention factor while coasting after a drag fling (default 0.94; clamped to 0.5–0.995).
    /// Higher values glide farther before coming to rest.
    /// </summary>
    public static readonly StyledProperty<double> FrictionProperty =
        AvaloniaProperty.Register<InfiniteMoodboard, double>(nameof(Friction), 0.94d,
            coerce: static (_, value) => double.IsFinite(value) ? Math.Clamp(value, 0.5d, 0.995d) : 0.94d);

    /// <summary>Whether clicking or activating a photo expands it to fill the frame (default true).</summary>
    public static readonly StyledProperty<bool> IsZoomEnabledProperty =
        AvaloniaProperty.Register<InfiniteMoodboard, bool>(nameof(IsZoomEnabled), true);

    /// <summary>Whether the title and caption bar is displayed for the expanded photo (default true).</summary>
    public static readonly StyledProperty<bool> ShowCaptionsProperty =
        AvaloniaProperty.Register<InfiniteMoodboard, bool>(nameof(ShowCaptions), true);

    /// <summary>Accessible name of the moodboard region (default "Moodboard").</summary>
    public static readonly StyledProperty<string> LabelProperty =
        AvaloniaProperty.Register<InfiniteMoodboard, string>(nameof(Label), "Moodboard");

    /// <summary>Raised whenever <see cref="SelectedItem"/> changes, whether opened, switched or closed.</summary>
    public static readonly RoutedEvent<InfiniteMoodboardSelectionChangedEventArgs> SelectionChangedEvent =
        RoutedEvent.Register<InfiniteMoodboard, InfiniteMoodboardSelectionChangedEventArgs>(nameof(SelectionChanged), RoutingStrategies.Bubble);

    /// <summary>Raised when the user activates an enabled photo tile via click, tap, Enter or Space.</summary>
    public static readonly RoutedEvent<InfiniteMoodboardItemInvokedEventArgs> ItemInvokedEvent =
        RoutedEvent.Register<InfiniteMoodboard, InfiniteMoodboardItemInvokedEventArgs>(nameof(ItemInvoked), RoutingStrategies.Bubble);

    private readonly List<MoodboardItem> _visibleItems = new();
    private readonly Dictionary<MoodboardItem, double> _discoveredRatios = new(ReferenceEqualityComparer.Instance);
    private readonly List<MoodboardItem> _observedItems = new();
    private INotifyCollectionChanged? _observedCollection;
    private int _rowStride;
    private bool _attached;
    private bool _syncingSelection;
    private bool _ratioRefreshPending;

    private Panel? _root;
    private Border? _frame;
    private MoodboardCanvasPanel? _boardLayer;
    private Border? _backdrop;
    private MoodboardOverlayPanel? _overlayHost;
    private MoodboardExpandedCard? _expandedPhoto;
    private Panel? _chrome;
    private PhotosIconButton? _closeButton;
    private PhotosIconButton? _previousButton;
    private PhotosIconButton? _nextButton;
    private Border? _captionBar;
    private TextBlock? _captionTitle;
    private TextBlock? _captionText;
    private TextBlock? _status;
    private LazyFocusRing? _focusRing;

    private MoodboardItem? _shownExpandedItem;
    private MoodboardCellKey? _expandedCell;
    private Rect _expandedTargetRect;
    private bool _fliesOnExpansion;
    private bool _closedByEscape;

    static InfiniteMoodboard()
    {
        FocusableProperty.OverrideDefaultValue<InfiniteMoodboard>(true);
        ClipToBoundsProperty.OverrideDefaultValue<InfiniteMoodboard>(false);
        FocusAdornerProperty.OverrideDefaultValue<InfiniteMoodboard>(null);
        AutomationProperties.AccessibilityViewProperty.OverrideDefaultValue<InfiniteMoodboard>(AccessibilityView.Content);
    }

    /// <summary>Creates a new <see cref="InfiniteMoodboard"/>.</summary>
    public InfiniteMoodboard()
    {
        SpecialFocusModality.Watch();
        SetCurrentValue(ItemsProperty, new AvaloniaList<MoodboardItem>());
    }

    /// <inheritdoc cref="ItemsProperty"/>
    [Content]
    public IList<MoodboardItem>? Items
    {
        get => GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    /// <inheritdoc cref="SelectedItemProperty"/>
    public MoodboardItem? SelectedItem
    {
        get => GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    /// <inheritdoc cref="CellWidthProperty"/>
    public double CellWidth
    {
        get => GetValue(CellWidthProperty);
        set => SetValue(CellWidthProperty, value);
    }

    /// <inheritdoc cref="CellHeightProperty"/>
    public double CellHeight
    {
        get => GetValue(CellHeightProperty);
        set => SetValue(CellHeightProperty, value);
    }

    /// <inheritdoc cref="GapProperty"/>
    public double Gap
    {
        get => GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    /// <inheritdoc cref="FrictionProperty"/>
    public double Friction
    {
        get => GetValue(FrictionProperty);
        set => SetValue(FrictionProperty, value);
    }

    /// <inheritdoc cref="IsZoomEnabledProperty"/>
    public bool IsZoomEnabled
    {
        get => GetValue(IsZoomEnabledProperty);
        set => SetValue(IsZoomEnabledProperty, value);
    }

    /// <inheritdoc cref="ShowCaptionsProperty"/>
    public bool ShowCaptions
    {
        get => GetValue(ShowCaptionsProperty);
        set => SetValue(ShowCaptionsProperty, value);
    }

    /// <inheritdoc cref="LabelProperty"/>
    public string Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <inheritdoc cref="SelectionChangedEvent"/>
    public event EventHandler<InfiniteMoodboardSelectionChangedEventArgs>? SelectionChanged
    {
        add => AddHandler(SelectionChangedEvent, value);
        remove => RemoveHandler(SelectionChangedEvent, value);
    }

    /// <inheritdoc cref="ItemInvokedEvent"/>
    public event EventHandler<InfiniteMoodboardItemInvokedEventArgs>? ItemInvoked
    {
        add => AddHandler(ItemInvokedEvent, value);
        remove => RemoveHandler(ItemInvokedEvent, value);
    }

    /// <summary>Current visible items in collection order.</summary>
    internal IReadOnlyList<MoodboardItem> VisibleItems => _visibleItems;

    /// <summary>True while an item is expanded or animating open.</summary>
    internal bool IsExpanded => SelectedItem is not null;

    /// <summary>The item currently displayed in the expanded overlay (including while flying closed).</summary>
    internal MoodboardItem? ShownExpandedItem => _shownExpandedItem;

    /// <summary>The exact grid cell associated with the expanded item.</summary>
    internal MoodboardCellKey? ExpandedCell => _expandedCell;

    /// <summary>The target layout rectangle of the expanded photo inside the frame.</summary>
    internal Rect ExpandedTargetRect => _expandedTargetRect;

    internal MoodboardCanvasPanel? BoardLayer => _boardLayer;

    internal Border? Frame => _frame;

    internal Border? Backdrop => _backdrop;

    internal MoodboardOverlayPanel? OverlayHost => _overlayHost;

    internal MoodboardExpandedCard? ExpandedPhoto => _expandedPhoto;

    internal PhotosIconButton? CloseButton => _closeButton;

    internal PhotosIconButton? PreviousButton => _previousButton;

    internal PhotosIconButton? NextButton => _nextButton;

    internal Border? CaptionBar => _captionBar;

    internal TextBlock? CaptionTitle => _captionTitle;

    internal TextBlock? CaptionText => _captionText;

    /// <summary>
    /// Expands <paramref name="item"/> to fill the frame when <see cref="IsZoomEnabled"/> is true and the item is visible
    /// and enabled in <see cref="Items"/>.
    /// </summary>
    public void Open(MoodboardItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!IsZoomEnabled || !CanSelect(item))
        {
            return;
        }
        if (ReferenceEquals(SelectedItem, item))
        {
            return;
        }
        _pendingOpenCell = null;
        SetCurrentValue(SelectedItemProperty, item);
    }

    /// <summary>Closes the expanded photo and returns it smoothly to its tile on the board.</summary>
    public void Close()
    {
        if (SelectedItem is null)
        {
            return;
        }
        _closedByEscape = false;
        SetCurrentValue(SelectedItemProperty, null);
    }

    /// <summary>Returns the board camera to the origin <c>(0, 0)</c> and stops any coasting momentum.</summary>
    public void ResetView()
    {
        StopMomentum();
        if (ArcMotion.IsFull(this) && TopLevel.GetTopLevel(this) is not null)
        {
            StartGlideTo(default);
        }
        else
        {
            _panOffset = default;
            _trailOffset = default;
            _trailTarget = default;
            _tiltRadians = 0;
            UpdateTilePool();
            ApplyExpansionVisuals();
        }
    }

    /// <summary>Pans the infinite board by <paramref name="delta"/> pixels immediately.</summary>
    public void PanBy(Vector delta)
    {
        if (!double.IsFinite(delta.X) || !double.IsFinite(delta.Y))
        {
            return;
        }
        if (delta == default)
        {
            return;
        }
        _glideTarget = null;
        _panOffset += delta;
        UpdateTilePool();
        ApplyExpansionVisuals();
    }

    internal void OpenFromCell(MoodboardItem item, MoodboardCellKey cell)
    {
        if (!IsZoomEnabled || !CanSelect(item))
        {
            return;
        }
        if (ReferenceEquals(SelectedItem, item))
        {
            return;
        }
        _pendingOpenCell = cell;
        SetCurrentValue(SelectedItemProperty, item);
        _pendingOpenCell = null;
    }

    private MoodboardCellKey? _pendingOpenCell;

    internal bool CanSelect(MoodboardItem? item)
    {
        if (item is null || !item.IsEnabled || !item.IsVisible)
        {
            return false;
        }
        if (!_attached)
        {
            SyncVisibleItemsOnly();
        }
        return _visibleItems.IndexOf(item) >= 0;
    }

    internal int IndexInItems(MoodboardItem item)
    {
        var items = Items;
        if (items is null)
        {
            return -1;
        }
        for (var i = 0; i < items.Count; i++)
        {
            if (ReferenceEquals(items[i], item))
            {
                return i;
            }
        }
        return -1;
    }

    internal bool NavigateExpanded(int direction)
    {
        if (SelectedItem is not { } current || _visibleItems.Count == 0)
        {
            return false;
        }
        var currentIndex = _visibleItems.IndexOf(current);
        if (currentIndex < 0)
        {
            return false;
        }
        for (var i = currentIndex + direction; i >= 0 && i < _visibleItems.Count; i += direction)
        {
            var candidate = _visibleItems[i];
            if (candidate.IsEnabled)
            {
                SetCurrentValue(SelectedItemProperty, candidate);
                return true;
            }
        }
        return false;
    }

    internal bool NavigateExpandedEdge(bool toFirst)
    {
        if (SelectedItem is null || _visibleItems.Count == 0)
        {
            return false;
        }
        if (toFirst)
        {
            for (var i = 0; i < _visibleItems.Count; i++)
            {
                if (_visibleItems[i].IsEnabled)
                {
                    if (!ReferenceEquals(SelectedItem, _visibleItems[i]))
                    {
                        SetCurrentValue(SelectedItemProperty, _visibleItems[i]);
                        return true;
                    }
                    return false;
                }
            }
        }
        else
        {
            for (var i = _visibleItems.Count - 1; i >= 0; i--)
            {
                if (_visibleItems[i].IsEnabled)
                {
                    if (!ReferenceEquals(SelectedItem, _visibleItems[i]))
                    {
                        SetCurrentValue(SelectedItemProperty, _visibleItems[i]);
                        return true;
                    }
                    return false;
                }
            }
        }
        return false;
    }

    // Template and visual tree lifecycle ----------------------------------------------------------------------------------

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        DetachTemplateParts();

        _root = e.NameScope.Find<Panel>(RootPart);
        _frame = e.NameScope.Find<Border>(FramePart);
        _boardLayer = e.NameScope.Find<MoodboardCanvasPanel>(BoardLayerPart);
        _backdrop = e.NameScope.Find<Border>(BackdropPart);
        _overlayHost = e.NameScope.Find<MoodboardOverlayPanel>(OverlayHostPart);
        _expandedPhoto = e.NameScope.Find<MoodboardExpandedCard>(ExpandedPhotoPart);
        _chrome = e.NameScope.Find<Panel>(ChromePart);
        _closeButton = e.NameScope.Find<PhotosIconButton>(CloseButtonPart);
        _previousButton = e.NameScope.Find<PhotosIconButton>(PreviousButtonPart);
        _nextButton = e.NameScope.Find<PhotosIconButton>(NextButtonPart);
        _captionBar = e.NameScope.Find<Border>(CaptionBarPart);
        _captionTitle = e.NameScope.Find<TextBlock>(CaptionTitlePart);
        _captionText = e.NameScope.Find<TextBlock>(CaptionTextPart);
        _status = e.NameScope.Find<TextBlock>(StatusPart);

        if (_boardLayer is not null)
        {
            _boardLayer.Owner = this;
            _boardLayer.RenderTransform = _boardScale;
        }
        if (_overlayHost is not null)
        {
            _overlayHost.Owner = this;
        }
        if (_expandedPhoto is not null)
        {
            _expandedPhoto.Owner = this;
        }
        if (_backdrop is not null)
        {
            _backdrop.PointerPressed += OnBackdropPointerPressed;
        }
        if (_closeButton is not null)
        {
            _closeButton.Click += OnCloseButtonClick;
        }
        if (_previousButton is not null)
        {
            _previousButton.Click += OnPreviousButtonClick;
        }
        if (_nextButton is not null)
        {
            _nextButton.Click += OnNextButtonClick;
        }

        _focusRing ??= new LazyFocusRing(
            this,
            InfiniteMoodboardTokens.Key(InfiniteMoodboardTokenKind.FocusRingMargin),
            ArcDesignTokens.Key(ArcDesignTokenKind.RadiusPanel));
        _focusRing.Attach(_root);

        AttachInputHandlers();
        RebuildVisibleItems();
        InvalidatePool();

        if (SelectedItem is { } selected && CanSelect(selected) && IsZoomEnabled)
        {
            var cell = _expandedCell ?? FindBestCellForItem(selected);
            _shownExpandedItem = selected;
            _expandedCell = cell;
            _expansionValue = 1;
            _expansion?.Jump(1);
            PseudoClasses.Set(OpenPseudoClass, true);
            SyncExpandedContent();
            UpdateExpandedSourceTileVisibility();
            ApplyExpansionVisuals();
        }
        else
        {
            ApplyExpansionVisuals();
        }
    }

    private void DetachTemplateParts()
    {
        DetachInputHandlers();
        if (_backdrop is not null)
        {
            _backdrop.PointerPressed -= OnBackdropPointerPressed;
        }
        if (_closeButton is not null)
        {
            _closeButton.Click -= OnCloseButtonClick;
        }
        if (_previousButton is not null)
        {
            _previousButton.Click -= OnPreviousButtonClick;
        }
        if (_nextButton is not null)
        {
            _nextButton.Click -= OnNextButtonClick;
        }
        if (_boardLayer is not null)
        {
            _boardLayer.ClearTiles();
            _boardLayer.Owner = null;
        }
        if (_overlayHost is not null)
        {
            _overlayHost.Owner = null;
        }
        if (_expandedPhoto is not null)
        {
            _expandedPhoto.Owner = null;
        }
        _activeSlots.Clear();
        _freePool.Clear();
        _allPooledTiles.Clear();
        _poolDirty = true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        ActualThemeVariantChanged += OnMoodboardThemeVariantChanged;
        AutomationProperties.SetName(this, Label);
        AutomationProperties.SetHelpText(this, "Pannable board");
        ObserveCollection(Items);
        RebuildVisibleItems();
        InvalidatePool();
        if (SelectedItem is { } selected && _shownExpandedItem is null && CanSelect(selected) && IsZoomEnabled)
        {
            var cell = _expandedCell ?? FindBestCellForItem(selected);
            _shownExpandedItem = selected;
            _expandedCell = cell;
            _expansionValue = 1;
            _expansion?.Jump(1);
            PseudoClasses.Set(OpenPseudoClass, true);
            SyncExpandedContent();
            UpdateExpandedSourceTileVisibility();
            ApplyExpansionVisuals();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        ActualThemeVariantChanged -= OnMoodboardThemeVariantChanged;
        UnobserveCollection();
        StopPhysicsLoop();
        _boardDrag?.Cancel();
        _dismissDrag?.Cancel();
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

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        var property = change.Property;
        if (property == ItemsProperty)
        {
            _discoveredRatios.Clear();
            if (_attached)
            {
                ObserveCollection(change.GetNewValue<IList<MoodboardItem>?>());
            }
            RebuildVisibleItems();
            InvalidatePool();
        }
        else if (property == SelectedItemProperty && !_syncingSelection)
        {
            HandleSelectedItemChanged(change.GetOldValue<MoodboardItem?>(), change.GetNewValue<MoodboardItem?>());
        }
        else if (property == CellWidthProperty || property == CellHeightProperty || property == GapProperty)
        {
            InvalidatePool();
            ApplyExpansionVisuals();
        }
        else if (property == IsZoomEnabledProperty)
        {
            if (!change.GetNewValue<bool>() && SelectedItem is not null)
            {
                Close();
            }
        }
        else if (property == ShowCaptionsProperty)
        {
            UpdateCaptionChrome();
            _overlayHost?.InvalidateMeasure();
        }
        else if (property == LabelProperty)
        {
            AutomationProperties.SetName(this, change.GetNewValue<string>());
        }
    }

    private void OnMoodboardThemeVariantChanged(object? sender, EventArgs e)
    {
        RefreshThemeVisuals();
    }

    // Collection and item observation -------------------------------------------------------------------------------------

    private void ObserveCollection(IList<MoodboardItem>? items)
    {
        UnobserveCollection();
        if (!_attached || items is null)
        {
            return;
        }
        if (items is INotifyCollectionChanged notify)
        {
            _observedCollection = notify;
            notify.CollectionChanged += OnItemsCollectionChanged;
        }
        ObserveIndividualItems(items);
    }

    private void ObserveIndividualItems(IList<MoodboardItem> items)
    {
        UnobserveIndividualItems();
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item is not null)
            {
                item.PropertyChanged += OnItemPropertyChanged;
                _observedItems.Add(item);
            }
        }
    }

    private void UnobserveCollection()
    {
        if (_observedCollection is not null)
        {
            _observedCollection.CollectionChanged -= OnItemsCollectionChanged;
            _observedCollection = null;
        }
        UnobserveIndividualItems();
    }

    private void UnobserveIndividualItems()
    {
        for (var i = 0; i < _observedItems.Count; i++)
        {
            _observedItems[i].PropertyChanged -= OnItemPropertyChanged;
        }
        _observedItems.Clear();
    }

    private void OnItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_attached && Items is { } items)
        {
            ObserveIndividualItems(items);
        }
        RebuildVisibleItems();
        InvalidatePool();
    }

    private void OnItemPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == MoodboardItem.IsVisibleProperty)
        {
            RebuildVisibleItems();
            InvalidatePool();
            return;
        }
        if (sender is MoodboardItem item)
        {
            if (e.Property == MoodboardItem.IsEnabledProperty && !item.IsEnabled && ReferenceEquals(SelectedItem, item))
            {
                Close();
            }
            if (e.Property == MoodboardItem.AspectRatioProperty)
            {
                InvalidatePool();
                _overlayHost?.InvalidateMeasure();
            }
            else
            {
                RefreshActiveSlotsForItem(item);
            }
            if (ReferenceEquals(_shownExpandedItem, item))
            {
                SyncExpandedContent();
                _overlayHost?.InvalidateMeasure();
            }
            UpdateNavigationButtonStates();
        }
    }

    private void SyncVisibleItemsOnly()
    {
        _visibleItems.Clear();
        var items = Items;
        if (items is not null)
        {
            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item is not null && item.IsVisible)
                {
                    _visibleItems.Add(item);
                }
            }
        }
        _rowStride = InfiniteMoodboardTiling.ChooseRowStride(_visibleItems.Count);
    }

    private void RebuildVisibleItems()
    {
        SyncVisibleItemsOnly();
        if (SelectedItem is { } selected && !CanSelect(selected))
        {
            var old = selected;
            _syncingSelection = true;
            SetCurrentValue(SelectedItemProperty, null);
            _syncingSelection = false;
            HandleSelectedItemChanged(old, null);
        }
        else if (_shownExpandedItem is not null)
        {
            if (CanSelect(_shownExpandedItem))
            {
                _expandedCell = FindBestCellForItem(_shownExpandedItem);
            }
            SyncExpandedContent();
            UpdateExpandedSourceTileVisibility();
        }
    }

    // Selection and expanded chrome synchronization -----------------------------------------------------------------------

    private void HandleSelectedItemChanged(MoodboardItem? oldItem, MoodboardItem? newItem)
    {
        if (newItem is not null && (!IsZoomEnabled || !CanSelect(newItem)))
        {
            _syncingSelection = true;
            SetCurrentValue(SelectedItemProperty, oldItem);
            _syncingSelection = false;
            return;
        }

        if (ReferenceEquals(oldItem, newItem))
        {
            return;
        }

        if (newItem is null)
        {
            BeginExpansionClose();
        }
        else if (oldItem is null || _shownExpandedItem is null)
        {
            var cell = _pendingOpenCell ?? FindBestCellForItem(newItem);
            BeginExpansionOpen(newItem, cell);
        }
        else
        {
            SwitchExpandedItem(newItem);
        }

        RaiseEvent(new InfiniteMoodboardSelectionChangedEventArgs(SelectionChangedEvent, oldItem, newItem));
    }

    internal void SyncExpandedContent()
    {
        var item = _shownExpandedItem;
        if (item is null)
        {
            return;
        }
        var visibleIndex = Math.Max(0, _visibleItems.IndexOf(item));
        var name = item.AccessibleName(visibleIndex);
        if (_expandedPhoto is not null)
        {
            _expandedPhoto.BindItem(item, visibleIndex);
            AutomationProperties.SetName(_expandedPhoto, name);
            AutomationProperties.SetHelpText(_expandedPhoto, "Close photo");
        }
        UpdateCaptionChrome();
        UpdateNavigationButtonStates();
        if (_status is not null)
        {
            _status.Text = name;
        }
    }

    private void UpdateCaptionChrome()
    {
        if (_captionBar is null)
        {
            return;
        }
        var item = _shownExpandedItem;
        var title = item?.Title;
        var caption = item?.Caption;
        var hasTitle = !string.IsNullOrWhiteSpace(title);
        var hasCaption = !string.IsNullOrWhiteSpace(caption);
        var show = ShowCaptions && item is not null && (hasTitle || hasCaption);
        _captionBar.IsVisible = show;
        if (_captionTitle is not null)
        {
            _captionTitle.Text = hasTitle ? title : string.Empty;
            _captionTitle.IsVisible = hasTitle;
        }
        if (_captionText is not null)
        {
            _captionText.Text = hasCaption ? caption : string.Empty;
            _captionText.IsVisible = hasCaption;
        }
    }

    private void UpdateNavigationButtonStates()
    {
        var item = _shownExpandedItem;
        var currentIndex = item is null ? -1 : _visibleItems.IndexOf(item);
        var enabledCount = 0;
        var hasPrev = false;
        var hasNext = false;
        for (var i = 0; i < _visibleItems.Count; i++)
        {
            if (!_visibleItems[i].IsEnabled)
            {
                continue;
            }
            enabledCount++;
            if (currentIndex >= 0)
            {
                if (i < currentIndex)
                {
                    hasPrev = true;
                }
                else if (i > currentIndex)
                {
                    hasNext = true;
                }
            }
        }
        if (_closeButton is not null)
        {
            AutomationProperties.SetName(_closeButton, "Close");
        }
        if (_previousButton is not null)
        {
            AutomationProperties.SetName(_previousButton, "Previous photo");
            _previousButton.IsVisible = enabledCount > 1;
            _previousButton.IsEnabled = hasPrev;
        }
        if (_nextButton is not null)
        {
            AutomationProperties.SetName(_nextButton, "Next photo");
            _nextButton.IsVisible = enabledCount > 1;
            _nextButton.IsEnabled = hasNext;
        }
    }

    private void RefreshThemeVisuals()
    {
        _boardLayer?.InvalidateThemeCache();
        for (var i = 0; i < _allPooledTiles.Count; i++)
        {
            _allPooledTiles[i].InvalidateArtwork();
        }
        _expandedPhoto?.InvalidateArtwork();
    }

    internal double ReadTokenDouble(InfiniteMoodboardTokenKind kind, double fallback)
    {
        if (this.TryFindResource(InfiniteMoodboardTokens.Key(kind), ActualThemeVariant, out var value) && value is double number && double.IsFinite(number))
        {
            return number;
        }
        return fallback;
    }

    internal Thickness ReadTokenThickness(InfiniteMoodboardTokenKind kind, Thickness fallback)
    {
        if (this.TryFindResource(InfiniteMoodboardTokens.Key(kind), ActualThemeVariant, out var value) && value is Thickness thickness)
        {
            return thickness;
        }
        return fallback;
    }

    internal Color ReadTokenColor(InfiniteMoodboardTokenKind kind, Color fallback)
    {
        if (this.TryFindResource(InfiniteMoodboardTokens.Key(kind), ActualThemeVariant, out var value))
        {
            return value switch
            {
                ISolidColorBrush brush => brush.Color,
                Color color => color,
                _ => fallback
            };
        }
        return fallback;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new InfiniteMoodboardAutomationPeer(this);

    private sealed class InfiniteMoodboardAutomationPeer(InfiniteMoodboard owner) : ControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

        protected override string? GetNameCore() => owner.Label;
    }
}
