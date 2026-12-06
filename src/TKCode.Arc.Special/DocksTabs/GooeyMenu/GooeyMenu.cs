using System.Collections.Specialized;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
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
/// A floating action button whose actions bud off it like liquid droplets with analytical metaball bridges, pinch off
/// cleanly as surface tension breaks, and merge back in as one pull on close. Labels fade in beside vertical menus and
/// appear above the hovered or focused bubble on horizontal menus.
/// </summary>
/// <remarks>
/// Put <see cref="GooeyMenuItem"/> entries in <see cref="Items"/> or bind a collection to <see cref="ItemsSource"/>;
/// the first item sits nearest the trigger button. The menu takes only the trigger's square (<see cref="Size"/> ×
/// <see cref="Size"/>) in the layout so it fits any corner; bubbles and labels extend past it without clipping. Motion
/// is code-driven (one <see cref="LiveLoop"/> stepping closed-form springs for staggered bud-out, reverse-order merge,
/// hover swell, press dip and trigger rotation) because per-frame metaball bridge geometry cannot be expressed with
/// ControlTheme transitions. Reduced motion drops the liquid bridges and travel, fading bubbles in place; motion Off
/// jumps immediately.
/// </remarks>
[TemplatePart(StagePart, typeof(GooeyMenuStage))]
[TemplatePart(SurfacePart, typeof(GooeyMenuSurface))]
[TemplatePart(StatusPart, typeof(TextBlock))]
[PseudoClasses(OpenPseudoClass, HoverPseudoClass, PressedPseudoClass)]
public partial class GooeyMenu : TemplatedControl
{
    internal const string StagePart = "PART_Stage";
    internal const string SurfacePart = "PART_Surface";
    internal const string StatusPart = "PART_Status";
    internal const string OpenPseudoClass = ":open";
    internal const string HoverPseudoClass = ":hover";
    internal const string PressedPseudoClass = ":pressed";

    internal const int HitNone = -1;
    internal const int HitTrigger = -2;

    /// <summary>Whether the menu is open (two-way).</summary>
    public static readonly StyledProperty<bool> IsOpenProperty =
        AvaloniaProperty.Register<GooeyMenu, bool>(nameof(IsOpen), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Actions bound from a view model; when non-null, replaces <see cref="Items"/>.</summary>
    public static readonly StyledProperty<IEnumerable<GooeyMenuItem>?> ItemsSourceProperty =
        AvaloniaProperty.Register<GooeyMenu, IEnumerable<GooeyMenuItem>?>(nameof(ItemsSource));

    /// <summary>Direction in which action bubbles bud out from the trigger (default <see cref="GooeyMenuDirection.Up"/>).</summary>
    public static readonly StyledProperty<GooeyMenuDirection> DirectionProperty =
        AvaloniaProperty.Register<GooeyMenu, GooeyMenuDirection>(nameof(Direction), GooeyMenuDirection.Up);

    /// <summary>
    /// Side on which floating labels appear for vertical menus (<see cref="GooeyMenuDirection.Up"/> or
    /// <see cref="GooeyMenuDirection.Down"/>); default <see cref="GooeyMenuLabelSide.Start"/>.
    /// </summary>
    public static readonly StyledProperty<GooeyMenuLabelSide> LabelSideProperty =
        AvaloniaProperty.Register<GooeyMenu, GooeyMenuLabelSide>(nameof(LabelSide), GooeyMenuLabelSide.Start);

    /// <summary>Accessible name of the trigger button and menu (default <c>"Create"</c>).</summary>
    public static readonly StyledProperty<string> LabelProperty =
        AvaloniaProperty.Register<GooeyMenu, string>(nameof(Label), "Create");

    /// <summary>
    /// Optional 24 × 24 stroked glyph drawn on the trigger button; defaults to <see cref="ArcIcons.Plus"/> and turns
    /// 45 degrees when open so a plus becomes a close mark.
    /// </summary>
    public static readonly StyledProperty<Geometry?> TriggerGlyphProperty =
        AvaloniaProperty.Register<GooeyMenu, Geometry?>(nameof(TriggerGlyph));

    /// <summary>Diameter of the trigger button in px (default 56). Action bubbles are 80% of this size.</summary>
    public static readonly StyledProperty<double> SizeProperty =
        AvaloniaProperty.Register<GooeyMenu, double>(nameof(Size), 56, validate: static v => v > 0 && double.IsFinite(v));

    /// <summary>Edge-to-edge gap between resting bubbles in px (default 14).</summary>
    public static readonly StyledProperty<double> GapProperty =
        AvaloniaProperty.Register<GooeyMenu, double>(nameof(Gap), 14, validate: static v => v >= 0 && double.IsFinite(v));

    /// <summary>Whether pressing outside the menu closes it when open (default <c>true</c>).</summary>
    public static readonly StyledProperty<bool> CloseOnOutsideClickProperty =
        AvaloniaProperty.Register<GooeyMenu, bool>(nameof(CloseOnOutsideClick), true);

    /// <summary>Whether invoking an action closes the menu automatically (default <c>true</c>).</summary>
    public static readonly StyledProperty<bool> CloseOnInvokeProperty =
        AvaloniaProperty.Register<GooeyMenu, bool>(nameof(CloseOnInvoke), true);

    /// <summary>Fill brush of the liquid trigger, action bubbles and metaball bridges (defaults to the theme accent).</summary>
    public static readonly StyledProperty<IBrush?> LiquidBrushProperty =
        AvaloniaProperty.Register<GooeyMenu, IBrush?>(nameof(LiquidBrush));

    /// <summary>Stroke brush of icons drawn inside the liquid bubbles (defaults to the theme accent foreground).</summary>
    public static readonly StyledProperty<IBrush?> LiquidForegroundProperty =
        AvaloniaProperty.Register<GooeyMenu, IBrush?>(nameof(LiquidForeground));

    internal static readonly StyledProperty<IBrush?> LiquidHoverBrushProperty =
        AvaloniaProperty.Register<GooeyMenu, IBrush?>(nameof(LiquidHoverBrush));

    internal static readonly StyledProperty<IBrush?> DangerBrushProperty =
        AvaloniaProperty.Register<GooeyMenu, IBrush?>(nameof(DangerBrush));

    internal static readonly StyledProperty<IBrush?> DangerForegroundProperty =
        AvaloniaProperty.Register<GooeyMenu, IBrush?>(nameof(DangerForeground));

    internal static readonly StyledProperty<IBrush?> LabelBackgroundProperty =
        AvaloniaProperty.Register<GooeyMenu, IBrush?>(nameof(LabelBackground));

    internal static readonly StyledProperty<IBrush?> LabelBorderBrushProperty =
        AvaloniaProperty.Register<GooeyMenu, IBrush?>(nameof(LabelBorderBrush));

    internal static readonly StyledProperty<IBrush?> ShortcutBackgroundProperty =
        AvaloniaProperty.Register<GooeyMenu, IBrush?>(nameof(ShortcutBackground));

    internal static readonly StyledProperty<IBrush?> ShortcutForegroundProperty =
        AvaloniaProperty.Register<GooeyMenu, IBrush?>(nameof(ShortcutForeground));

    internal static readonly StyledProperty<IBrush?> FocusRingBrushProperty =
        AvaloniaProperty.Register<GooeyMenu, IBrush?>(nameof(FocusRingBrush));

    internal static readonly StyledProperty<BoxShadows> BubbleShadowProperty =
        AvaloniaProperty.Register<GooeyMenu, BoxShadows>(nameof(BubbleShadow));

    internal static readonly StyledProperty<BoxShadows> LabelShadowProperty =
        AvaloniaProperty.Register<GooeyMenu, BoxShadows>(nameof(LabelShadow));

    internal static readonly StyledProperty<CornerRadius> LabelCornerRadiusProperty =
        AvaloniaProperty.Register<GooeyMenu, CornerRadius>(nameof(LabelCornerRadius));

    /// <summary>Raised when an action is invoked by pointer, keyboard, shortcut or assistive technology. Bubbles.</summary>
    public static readonly RoutedEvent<GooeyMenuItemInvokedEventArgs> ItemInvokedEvent =
        RoutedEvent.Register<GooeyMenu, GooeyMenuItemInvokedEventArgs>(nameof(ItemInvoked), RoutingStrategies.Bubble);

    /// <summary>Raised whenever <see cref="IsOpen"/> changes. Bubbles.</summary>
    public static readonly RoutedEvent<GooeyMenuOpenChangedEventArgs> IsOpenChangedEvent =
        RoutedEvent.Register<GooeyMenu, GooeyMenuOpenChangedEventArgs>(nameof(IsOpenChanged), RoutingStrategies.Bubble);

    private readonly List<GooeyMenuItem> _allItems = [];
    private readonly List<BubbleSlot> _slots = [];
    private readonly Dictionary<GooeyMenuItem, BubbleSlot> _slotScratch = new(ReferenceEqualityComparer.Instance);
    private readonly LiveLoop _loop;

    private GooeyMenuStage? _stage;
    private GooeyMenuSurface? _surface;
    private TextBlock? _status;
    private LazyFocusRing? _focusRing;
    private INotifyCollectionChanged? _observedSource;
    private TopLevel? _pressRoot;
    private IPointer? _pressedPointer;
    private GooeyMenuAutomationPeer? _peer;

    private int _hoveredTarget = HitNone;
    private int _pressedTarget = HitNone;
    private int _focusedIndex = -1;
    private bool _pendingKeyboardFocusFirst;
    private bool _isAttached;
    private bool _hasActiveBridge;

    static GooeyMenu()
    {
        FocusableProperty.OverrideDefaultValue<GooeyMenu>(true);
        ClipToBoundsProperty.OverrideDefaultValue<GooeyMenu>(false);
        AffectsMeasure<GooeyMenu>(SizeProperty);
        SpecialFocusModality.Watch();
    }

    /// <summary>Creates a new <see cref="GooeyMenu"/>.</summary>
    public GooeyMenu()
    {
        _loop = new LiveLoop(this, StepMotion) { MinimumLevel = ArcMotionLevel.Reduced };
        Items.CollectionChanged += OnInlineItemsChanged;
        UpdateAutomationState();
    }

    /// <summary>Inline action items declared in XAML or added in code; the first item sits nearest the trigger.</summary>
    [Content]
    public AvaloniaList<GooeyMenuItem> Items { get; } = new();

    /// <inheritdoc cref="IsOpenProperty"/>
    public bool IsOpen
    {
        get => GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    /// <inheritdoc cref="ItemsSourceProperty"/>
    public IEnumerable<GooeyMenuItem>? ItemsSource
    {
        get => GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    /// <inheritdoc cref="DirectionProperty"/>
    public GooeyMenuDirection Direction
    {
        get => GetValue(DirectionProperty);
        set => SetValue(DirectionProperty, value);
    }

    /// <inheritdoc cref="LabelSideProperty"/>
    public GooeyMenuLabelSide LabelSide
    {
        get => GetValue(LabelSideProperty);
        set => SetValue(LabelSideProperty, value);
    }

    /// <inheritdoc cref="LabelProperty"/>
    public string Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <inheritdoc cref="TriggerGlyphProperty"/>
    public Geometry? TriggerGlyph
    {
        get => GetValue(TriggerGlyphProperty);
        set => SetValue(TriggerGlyphProperty, value);
    }

    /// <inheritdoc cref="SizeProperty"/>
    public double Size
    {
        get => GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    /// <inheritdoc cref="GapProperty"/>
    public double Gap
    {
        get => GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    /// <inheritdoc cref="CloseOnOutsideClickProperty"/>
    public bool CloseOnOutsideClick
    {
        get => GetValue(CloseOnOutsideClickProperty);
        set => SetValue(CloseOnOutsideClickProperty, value);
    }

    /// <inheritdoc cref="CloseOnInvokeProperty"/>
    public bool CloseOnInvoke
    {
        get => GetValue(CloseOnInvokeProperty);
        set => SetValue(CloseOnInvokeProperty, value);
    }

    /// <inheritdoc cref="LiquidBrushProperty"/>
    public IBrush? LiquidBrush
    {
        get => GetValue(LiquidBrushProperty);
        set => SetValue(LiquidBrushProperty, value);
    }

    /// <inheritdoc cref="LiquidForegroundProperty"/>
    public IBrush? LiquidForeground
    {
        get => GetValue(LiquidForegroundProperty);
        set => SetValue(LiquidForegroundProperty, value);
    }

    internal IBrush? LiquidHoverBrush { get => GetValue(LiquidHoverBrushProperty); set => SetValue(LiquidHoverBrushProperty, value); }

    internal IBrush? DangerBrush { get => GetValue(DangerBrushProperty); set => SetValue(DangerBrushProperty, value); }

    internal IBrush? DangerForeground { get => GetValue(DangerForegroundProperty); set => SetValue(DangerForegroundProperty, value); }

    internal IBrush? LabelBackground { get => GetValue(LabelBackgroundProperty); set => SetValue(LabelBackgroundProperty, value); }

    internal IBrush? LabelBorderBrush { get => GetValue(LabelBorderBrushProperty); set => SetValue(LabelBorderBrushProperty, value); }

    internal IBrush? ShortcutBackground { get => GetValue(ShortcutBackgroundProperty); set => SetValue(ShortcutBackgroundProperty, value); }

    internal IBrush? ShortcutForeground { get => GetValue(ShortcutForegroundProperty); set => SetValue(ShortcutForegroundProperty, value); }

    internal IBrush? FocusRingBrush { get => GetValue(FocusRingBrushProperty); set => SetValue(FocusRingBrushProperty, value); }

    internal BoxShadows BubbleShadow { get => GetValue(BubbleShadowProperty); set => SetValue(BubbleShadowProperty, value); }

    internal BoxShadows LabelShadow { get => GetValue(LabelShadowProperty); set => SetValue(LabelShadowProperty, value); }

    internal CornerRadius LabelCornerRadius { get => GetValue(LabelCornerRadiusProperty); set => SetValue(LabelCornerRadiusProperty, value); }

    /// <inheritdoc cref="ItemInvokedEvent"/>
    public event EventHandler<GooeyMenuItemInvokedEventArgs>? ItemInvoked
    {
        add => AddHandler(ItemInvokedEvent, value);
        remove => RemoveHandler(ItemInvokedEvent, value);
    }

    /// <inheritdoc cref="IsOpenChangedEvent"/>
    public event EventHandler<GooeyMenuOpenChangedEventArgs>? IsOpenChanged
    {
        add => AddHandler(IsOpenChangedEvent, value);
        remove => RemoveHandler(IsOpenChangedEvent, value);
    }

    /// <summary>Opens the menu so its action bubbles bud out from the trigger.</summary>
    public void Open() => SetCurrentValue(IsOpenProperty, true);

    /// <summary>Closes the menu so its action bubbles merge back into the trigger.</summary>
    public void Close() => SetCurrentValue(IsOpenProperty, false);

    /// <summary>Opens the menu when closed, or closes it when open.</summary>
    public void Toggle() => SetCurrentValue(IsOpenProperty, !IsOpen);

    // Internal inspection hooks for tests.
    internal int VisibleCount => _slots.Count;

    internal double TriggerRotation => _triggerRotation.Value;

    internal double TriggerScale => _triggerScale.Value;

    internal int FocusedVisibleIndex => _focusedIndex;

    internal int HoveredTarget => _hoveredTarget;

    internal int PressedTarget => _pressedTarget;

    internal bool HasActiveBridge
    {
        get
        {
            EnsureLiquidGeometry();
            return _hasActiveBridge;
        }
    }

    internal bool IsMotionRunning => _loop.IsRunning;

    internal string? Announcement => _status?.Text;

    internal GooeyMenuSurface? Surface => _surface;

    internal Point BubbleCenter(int visibleIndex)
    {
        if (visibleIndex < 0 || visibleIndex >= _slots.Count)
        {
            return TriggerCenter;
        }
        return ComputeBubbleCenter(visibleIndex, _slots[visibleIndex].Travel.Value);
    }

    internal double BubbleRadius(int visibleIndex)
    {
        if (visibleIndex < 0 || visibleIndex >= _slots.Count)
        {
            return 0;
        }
        return ComputeBubbleRadius(_slots[visibleIndex]);
    }

    internal double BubbleTravel(int visibleIndex) =>
        visibleIndex >= 0 && visibleIndex < _slots.Count ? _slots[visibleIndex].Travel.Value : 0;

    internal double BubbleOpacity(int visibleIndex) =>
        visibleIndex >= 0 && visibleIndex < _slots.Count ? _slots[visibleIndex].FadeOpacity : 0;

    internal double LabelOpacity(int visibleIndex) =>
        visibleIndex >= 0 && visibleIndex < _slots.Count ? _slots[visibleIndex].LabelOpacity : 0;

    internal bool Advance(double seconds) => StepMotion(seconds);

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var diameter = Size;
        var triggerSize = new Size(diameter, diameter);
        base.MeasureOverride(triggerSize);
        return triggerSize;
    }

    /// <inheritdoc />
    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (_stage is not null)
        {
            _stage.Owner = null;
        }
        if (_surface is not null)
        {
            _surface.Owner = null;
        }
        _stage = e.NameScope.Find<GooeyMenuStage>(StagePart);
        _surface = e.NameScope.Find<GooeyMenuSurface>(SurfacePart);
        _status = e.NameScope.Find<TextBlock>(StatusPart);
        if (_stage is not null)
        {
            _stage.Owner = this;
        }
        if (_surface is not null)
        {
            _surface.Owner = this;
        }
        _focusRing ??= new LazyFocusRing(
            this,
            GooeyMenuTokens.Key(GooeyMenuTokenKind.TriggerFocusRingMargin),
            ArcDesignTokens.Key(ArcDesignTokenKind.RadiusPill));
        _focusRing.IsAllowed = _focusedIndex < 0;
        _focusRing.Attach(_stage, below: true);
        MarkGeometryDirty();
        MarkTextLayoutsDirty();
        _stage?.InvalidateArrange();
        _surface?.InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isAttached = true;
        InvalidateTokenCache();
        ResourcesChanged += OnResourcesChanged;
        ActualThemeVariantChanged += OnThemeVariantChanged;
        ObserveSource(ItemsSource);
        SyncItems();
        if (IsOpen && CloseOnOutsideClick)
        {
            WatchOutsidePresses(true);
        }
        SnapMotionIfOff();
        _stage?.InvalidateArrange();
        _surface?.InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _isAttached = false;
        ResourcesChanged -= OnResourcesChanged;
        ActualThemeVariantChanged -= OnThemeVariantChanged;
        InvalidateTokenCache();
        _loop.Stop();
        WatchOutsidePresses(false);
        CancelPress();
        ObserveSource(null);
        DetachItemOwners();
        DisposeTextLayouts();
    }

    private void OnResourcesChanged(object? sender, ResourcesChangedEventArgs e)
    {
        InvalidateTokenCache();
        MarkGeometryDirty();
        MarkTextLayoutsDirty();
        InvalidateSurface();
    }

    private void OnThemeVariantChanged(object? sender, EventArgs e)
    {
        InvalidateTokenCache();
        MarkGeometryDirty();
        MarkTextLayoutsDirty();
        InvalidateSurface();
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        var property = change.Property;
        if (property == IsOpenProperty)
        {
            OnOpenStateChanged(change.GetNewValue<bool>());
        }
        else if (property == ItemsSourceProperty)
        {
            if (_isAttached)
            {
                ObserveSource(ItemsSource);
            }
            SyncItems();
        }
        else if (property == DirectionProperty || property == LabelSideProperty || property == SizeProperty || property == GapProperty || property == FlowDirectionProperty)
        {
            MarkGeometryDirty();
            UpdateInteractionSprings();
            _stage?.InvalidateArrange();
            InvalidateSurface();
        }
        else if (property == LabelProperty)
        {
            UpdateAutomationState();
        }
        else if (property == CloseOnOutsideClickProperty)
        {
            WatchOutsidePresses(_isAttached && IsOpen && CloseOnOutsideClick);
        }
        else if (property == TriggerGlyphProperty
                 || property == LiquidBrushProperty
                 || property == LiquidHoverBrushProperty
                 || property == LiquidForegroundProperty
                 || property == DangerBrushProperty
                 || property == DangerForegroundProperty
                 || property == LabelBackgroundProperty
                 || property == LabelBorderBrushProperty
                 || property == ShortcutBackgroundProperty
                 || property == ShortcutForegroundProperty
                 || property == FocusRingBrushProperty
                 || property == BubbleShadowProperty
                 || property == LabelShadowProperty
                 || property == LabelCornerRadiusProperty)
        {
            if (property == ShortcutForegroundProperty)
            {
                MarkTextLayoutsDirty();
            }
            InvalidateSurface();
        }
        else if (property == ForegroundProperty || property == FontFamilyProperty || property == FontSizeProperty || property == FontWeightProperty)
        {
            MarkTextLayoutsDirty();
            _stage?.InvalidateArrange();
            InvalidateSurface();
        }
        else if (property == ArcMotion.LevelProperty)
        {
            OnMotionLevelChanged();
        }
        else if (property == IsEffectivelyEnabledProperty && !change.GetNewValue<bool>())
        {
            CancelPress();
            _hoveredTarget = HitNone;
            _focusedIndex = -1;
            PseudoClasses.Set(HoverPseudoClass, false);
            UpdateFocusRing();
            if (IsOpen)
            {
                Close();
            }
            InvalidateSurface();
        }
    }

    internal void OnItemPropertyChanged(GooeyMenuItem item, AvaloniaProperty property)
    {
        if (property == GooeyMenuItem.IsVisibleProperty)
        {
            SyncItems();
            return;
        }
        if (property == GooeyMenuItem.IsEnabledProperty)
        {
            if (!item.IsEnabled)
            {
                if (_focusedIndex >= 0 && _focusedIndex < _slots.Count && ReferenceEquals(_slots[_focusedIndex].Item, item))
                {
                    _focusedIndex = StepEnabledVisible(_focusedIndex, 1);
                    if (_focusedIndex >= 0 && ReferenceEquals(_slots[_focusedIndex].Item, item))
                    {
                        _focusedIndex = -1;
                    }
                    UpdateFocusRing();
                }
                if (_hoveredTarget >= 0 && _hoveredTarget < _slots.Count && ReferenceEquals(_slots[_hoveredTarget].Item, item))
                {
                    _hoveredTarget = HitNone;
                }
                if (_pressedTarget >= 0 && _pressedTarget < _slots.Count && ReferenceEquals(_slots[_pressedTarget].Item, item))
                {
                    CancelPress();
                }
                UpdateInteractionSprings();
            }
            InvalidateSurface();
            _peer?.NotifyChildrenChanged();
            return;
        }
        if (property == GooeyMenuItem.LabelProperty || property == GooeyMenuItem.ShortcutProperty)
        {
            MarkTextLayoutsDirty();
            _stage?.InvalidateArrange();
            InvalidateSurface();
            _peer?.NotifyChildrenChanged();
            return;
        }
        if (property == GooeyMenuItem.GlyphProperty || property == GooeyMenuItem.IsDangerProperty)
        {
            InvalidateSurface();
        }
    }

    private void OnInlineItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (ItemsSource is null)
        {
            SyncItems();
        }
    }

    private void OnSourceCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => SyncItems();

    private void ObserveSource(IEnumerable<GooeyMenuItem>? source)
    {
        if (_observedSource is not null)
        {
            _observedSource.CollectionChanged -= OnSourceCollectionChanged;
            _observedSource = null;
        }
        if (source is INotifyCollectionChanged notify)
        {
            _observedSource = notify;
            notify.CollectionChanged += OnSourceCollectionChanged;
        }
    }

    private void DetachItemOwners()
    {
        for (var i = 0; i < _allItems.Count; i++)
        {
            if (ReferenceEquals(_allItems[i].Owner, this))
            {
                _allItems[i].Owner = null;
            }
        }
    }

    private void SyncItems()
    {
        var focusedItem = _focusedIndex >= 0 && _focusedIndex < _slots.Count ? _slots[_focusedIndex].Item : null;
        var hoveredItem = _hoveredTarget >= 0 && _hoveredTarget < _slots.Count ? _slots[_hoveredTarget].Item : null;
        var pressedItem = _pressedTarget >= 0 && _pressedTarget < _slots.Count ? _slots[_pressedTarget].Item : null;

        DetachItemOwners();
        _allItems.Clear();

        if (ItemsSource is { } source)
        {
            foreach (var item in source)
            {
                if (item is not null)
                {
                    _allItems.Add(item);
                }
            }
        }
        else
        {
            for (var i = 0; i < Items.Count; i++)
            {
                var item = Items[i];
                if (item is not null)
                {
                    _allItems.Add(item);
                }
            }
        }

        _slotScratch.Clear();
        for (var i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            _slotScratch[slot.Item] = slot;
        }
        _slots.Clear();

        var open = IsOpen;
        for (var i = 0; i < _allItems.Count; i++)
        {
            var item = _allItems[i];
            if (ItemsSource is null || _isAttached)
            {
                item.Owner = this;
            }
            if (!item.IsVisible)
            {
                continue;
            }
            if (_slotScratch.Remove(item, out var existing))
            {
                existing.SourceIndex = i;
                _slots.Add(existing);
            }
            else
            {
                var slot = new BubbleSlot(item, i);
                if (open)
                {
                    slot.Travel.Jump(1);
                    slot.FadeOpacity = 1;
                    slot.LabelOpacity = IsVerticalDirection ? 1 : 0;
                }
                else
                {
                    slot.Travel.Jump(0);
                    slot.FadeOpacity = 0;
                    slot.LabelOpacity = 0;
                }
                _slots.Add(slot);
            }
        }

        foreach (var stale in _slotScratch.Values)
        {
            stale.DisposeLayouts();
        }
        _slotScratch.Clear();

        // Remap tracked indices to their new visible positions.
        _focusedIndex = focusedItem is not null && focusedItem.IsEnabled ? FindVisibleIndex(focusedItem) : -1;
        if (_hoveredTarget >= 0)
        {
            _hoveredTarget = hoveredItem is not null && hoveredItem.IsEnabled ? FindVisibleIndex(hoveredItem) : HitNone;
        }
        if (_pressedTarget >= 0)
        {
            var mapped = pressedItem is not null && pressedItem.IsEnabled ? FindVisibleIndex(pressedItem) : HitNone;
            if (mapped == HitNone)
            {
                CancelPress();
            }
            else
            {
                _pressedTarget = mapped;
            }
        }

        UpdateFocusRing();
        MarkGeometryDirty();
        MarkTextLayoutsDirty();
        UpdateInteractionSprings();
        _stage?.InvalidateArrange();
        InvalidateSurface();
        _peer?.NotifyChildrenChanged();
    }

    private int FindVisibleIndex(GooeyMenuItem item)
    {
        for (var i = 0; i < _slots.Count; i++)
        {
            if (ReferenceEquals(_slots[i].Item, item))
            {
                return i;
            }
        }
        return -1;
    }

    private void OnOpenStateChanged(bool open)
    {
        PseudoClasses.Set(OpenPseudoClass, open);
        if (open)
        {
            if (_pendingKeyboardFocusFirst)
            {
                _pendingKeyboardFocusFirst = false;
                _focusedIndex = FirstEnabledVisibleIndex();
            }
        }
        else
        {
            _pendingKeyboardFocusFirst = false;
            _focusedIndex = -1;
            if (_hoveredTarget >= 0)
            {
                _hoveredTarget = HitNone;
            }
            if (_pressedTarget >= 0)
            {
                CancelPress();
            }
        }

        UpdateFocusRing();
        UpdateAutomationState();
        WatchOutsidePresses(_isAttached && open && CloseOnOutsideClick);
        RetargetOpenClose(open);
        _stage?.InvalidateArrange();
        InvalidateSurface();
        RaiseEvent(new GooeyMenuOpenChangedEventArgs(IsOpenChangedEvent, open));
        _peer?.NotifyOpenChanged(open);
    }

    private void UpdateFocusRing()
    {
        if (_focusRing is not null)
        {
            _focusRing.IsAllowed = _focusedIndex < 0;
            _focusRing.Update();
        }
    }

    private void UpdateAutomationState()
    {
        AutomationProperties.SetName(this, Label);
        AutomationProperties.SetItemStatus(this, IsOpen ? "Expanded" : "Collapsed");
    }

    private void Announce(string? text)
    {
        if (_status is null || string.IsNullOrWhiteSpace(text))
        {
            return;
        }
        _status.Text = string.Empty;
        _status.Text = text;
        AutomationProperties.SetName(_status, text);
    }

    private bool _tokensValid;
    private double _bubbleScale = 0.8;
    private double _glyphStrokeThickness = 1.9;
    private double _triggerGlyphSize = 22.0;
    private double _itemGlyphSize = 18.0;
    private double _labelOffset = 12.0;
    private double _labelHeight = 28.0;
    private double _labelMaxWidth = 160.0;
    private Thickness _labelPadding = new(11, 5);
    private double _shortcutGap = 6.0;
    private double _focusRingThickness = 2.0;
    private double _focusRingOffset = 3.0;

    private void InvalidateTokenCache() => _tokensValid = false;

    private void EnsureTokenCache()
    {
        if (_tokensValid)
        {
            return;
        }
        _tokensValid = true;
        _bubbleScale = ReadTokenDouble(GooeyMenuTokenKind.BubbleScale, 0.8);
        _glyphStrokeThickness = ReadTokenDouble(GooeyMenuTokenKind.GlyphStrokeThickness, 1.9);
        _triggerGlyphSize = ReadTokenDouble(GooeyMenuTokenKind.TriggerGlyphSize, 22);
        _itemGlyphSize = ReadTokenDouble(GooeyMenuTokenKind.ItemGlyphSize, 18);
        _labelOffset = ReadTokenDouble(GooeyMenuTokenKind.LabelOffset, 12);
        _labelHeight = ReadTokenDouble(GooeyMenuTokenKind.LabelHeight, 28);
        _labelMaxWidth = ReadTokenDouble(GooeyMenuTokenKind.LabelMaxWidth, 160);
        _labelPadding = ReadTokenThickness(GooeyMenuTokenKind.LabelPadding, new Thickness(11, 5));
        _shortcutGap = ReadTokenDouble(GooeyMenuTokenKind.ShortcutGap, 6);
        _focusRingThickness = ReadTokenDouble(GooeyMenuTokenKind.FocusRingThickness, 2);
        _focusRingOffset = ReadTokenDouble(GooeyMenuTokenKind.FocusRingOffset, 3);
    }

    private double ReadTokenDouble(GooeyMenuTokenKind kind, double fallback) =>
        this.TryFindResource(GooeyMenuTokens.Key(kind), ActualThemeVariant, out var value) && value is double d ? d : fallback;

    private Thickness ReadTokenThickness(GooeyMenuTokenKind kind, Thickness fallback) =>
        this.TryFindResource(GooeyMenuTokens.Key(kind), ActualThemeVariant, out var value) && value is Thickness t ? t : fallback;

    private double TokenDouble(GooeyMenuTokenKind kind, double fallback)
    {
        EnsureTokenCache();
        return kind switch
        {
            GooeyMenuTokenKind.BubbleScale => _bubbleScale,
            GooeyMenuTokenKind.GlyphStrokeThickness => _glyphStrokeThickness,
            GooeyMenuTokenKind.TriggerGlyphSize => _triggerGlyphSize,
            GooeyMenuTokenKind.ItemGlyphSize => _itemGlyphSize,
            GooeyMenuTokenKind.LabelOffset => _labelOffset,
            GooeyMenuTokenKind.LabelHeight => _labelHeight,
            GooeyMenuTokenKind.LabelMaxWidth => _labelMaxWidth,
            GooeyMenuTokenKind.ShortcutGap => _shortcutGap,
            GooeyMenuTokenKind.FocusRingThickness => _focusRingThickness,
            GooeyMenuTokenKind.FocusRingOffset => _focusRingOffset,
            _ => ReadTokenDouble(kind, fallback)
        };
    }

    private Thickness TokenThickness(GooeyMenuTokenKind kind, Thickness fallback)
    {
        EnsureTokenCache();
        return kind == GooeyMenuTokenKind.LabelPadding ? _labelPadding : ReadTokenThickness(kind, fallback);
    }

    private bool IsVerticalDirection => Direction is GooeyMenuDirection.Up or GooeyMenuDirection.Down;

    private Point TriggerCenter => new(Size / 2.0, Size / 2.0);

    private double TriggerBaseRadius => Size / 2.0;

    private double BubbleBaseRadius => Size * TokenDouble(GooeyMenuTokenKind.BubbleScale, 0.8) / 2.0;

    private Vector DirectionUnit => Direction switch
    {
        GooeyMenuDirection.Down => new Vector(0, 1),
        GooeyMenuDirection.Left => new Vector(-1, 0),
        GooeyMenuDirection.Right => new Vector(1, 0),
        _ => new Vector(0, -1)
    };

    private double RestDistance(int visibleIndex)
    {
        var triggerR = TriggerBaseRadius;
        var bubbleR = BubbleBaseRadius;
        var gap = Gap;
        return triggerR + gap + bubbleR + visibleIndex * (2.0 * bubbleR + gap);
    }

    private Point ComputeBubbleCenter(int visibleIndex, double travel)
    {
        var dir = DirectionUnit;
        var distance = RestDistance(visibleIndex) * travel;
        var center = TriggerCenter;
        return new Point(center.X + dir.X * distance, center.Y + dir.Y * distance);
    }

    private double ComputeBubbleRadius(BubbleSlot slot)
    {
        var baseR = BubbleBaseRadius;
        if (!ArcMotion.IsFull(this))
        {
            return baseR;
        }
        var travel = Math.Clamp(slot.Travel.Value, 0.0, 1.15);
        var travelScale = 0.56 + 0.44 * travel;
        return baseR * travelScale * slot.Scale.Value;
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer()
    {
        _peer = new GooeyMenuAutomationPeer(this);
        return _peer;
    }

    private sealed class GooeyMenuAutomationPeer(GooeyMenu owner) : ControlAutomationPeer(owner), IExpandCollapseProvider
    {
        private List<AutomationPeer>? _itemPeers;

        public ExpandCollapseState ExpandCollapseState =>
            owner.IsOpen ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

        public bool ShowsMenu => true;

        public void Expand() => owner.Open();

        public void Collapse() => owner.Close();

        internal void NotifyOpenChanged(bool open)
        {
            _itemPeers = null;
            InvalidateChildren();
            RaisePropertyChangedEvent(
                ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty,
                open ? ExpandCollapseState.Collapsed : ExpandCollapseState.Expanded,
                open ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed);
        }

        internal void NotifyChildrenChanged()
        {
            _itemPeers = null;
            InvalidateChildren();
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

        protected override string? GetNameCore() => base.GetNameCore() ?? owner.Label;

        protected override IReadOnlyList<AutomationPeer> GetChildrenCore()
        {
            // Closed actions are inert and omitted from the automation tree.
            if (!owner.IsOpen || owner._slots.Count == 0)
            {
                return [];
            }
            if (_itemPeers is null)
            {
                _itemPeers = new List<AutomationPeer>(owner._slots.Count);
                for (var i = 0; i < owner._slots.Count; i++)
                {
                    _itemPeers.Add(new GooeyMenuItemAutomationPeer(this, owner, owner._slots[i].Item, i));
                }
            }
            return _itemPeers;
        }
    }

    private sealed class GooeyMenuItemAutomationPeer(
        AutomationPeer parent,
        GooeyMenu owner,
        GooeyMenuItem item,
        int visibleIndex) : AutomationPeer, IInvokeProvider
    {
        public void Invoke()
        {
            if (owner.IsOpen && item.IsVisible && item.IsEnabled && owner.IsEffectivelyEnabled)
            {
                var idx = owner.FindVisibleIndex(item);
                if (idx >= 0)
                {
                    owner.InvokeVisibleAt(idx);
                }
            }
        }

        protected override void BringIntoViewCore()
        {
        }

        protected override string? GetAcceleratorKeyCore() => item.Shortcut;

        protected override string? GetAccessKeyCore() => item.Shortcut;

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.MenuItem;

        protected override string? GetAutomationIdCore() => item.Id;

        protected override Rect GetBoundingRectangleCore()
        {
            if (!owner.IsOpen)
            {
                return default;
            }
            var idx = owner.FindVisibleIndex(item);
            if (idx < 0)
            {
                return default;
            }
            var center = owner.BubbleCenter(idx);
            var radius = owner.BubbleRadius(idx);
            return new Rect(center.X - radius, center.Y - radius, radius * 2, radius * 2);
        }

        protected override IReadOnlyList<AutomationPeer> GetOrCreateChildrenCore() => [];

        protected override string GetClassNameCore() => nameof(GooeyMenuItem);

        protected override AutomationPeer? GetLabeledByCore() => null;

        protected override string? GetNameCore() => item.Label ?? item.Id;

        protected override AutomationPeer? GetParentCore() => parent;

        protected override bool HasKeyboardFocusCore() =>
            owner.IsOpen && owner.IsFocused && owner._focusedIndex == visibleIndex;

        protected override bool IsContentElementCore() => true;

        protected override bool IsControlElementCore() => true;

        protected override bool IsEnabledCore() => owner.IsEffectivelyEnabled && item.IsEnabled;

        protected override bool IsKeyboardFocusableCore() => owner.IsOpen && item.IsEnabled && owner.IsEffectivelyEnabled;

        protected override void SetFocusCore()
        {
            if (!owner.IsOpen || !item.IsEnabled || !owner.IsEffectivelyEnabled)
            {
                return;
            }
            var idx = owner.FindVisibleIndex(item);
            if (idx >= 0)
            {
                owner.FocusVisibleIndex(idx, NavigationMethod.Directional);
            }
        }

        protected override bool ShowContextMenuCore() => false;

        protected override bool TrySetParent(AutomationPeer? parentPeer) => false;
    }
}
