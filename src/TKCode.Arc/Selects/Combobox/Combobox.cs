using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaButton = Avalonia.Controls.Button;

namespace TKCode.Arc;

/// <summary>
/// Arc combobox: a searchable single-choice field. Typing filters the options (label and keywords) and the list
/// springs to its new height; arrow keys move a highlight while focus stays in the field, Enter picks, Escape
/// closes and drops the query. The chosen label settles into the field from below; a clear button pops in while
/// something is selected. Use it for long lists people know by name (time zones, countries).
/// </summary>
[TemplatePart(FramePart, typeof(Border))]
[TemplatePart(InputHostPart, typeof(Decorator))]
[TemplatePart(ClearPart, typeof(AvaloniaButton))]
[TemplatePart(ChevronButtonPart, typeof(AvaloniaButton))]
[TemplatePart(ClearHostPart, typeof(PresenceHost))]
[TemplatePart(PopupPart, typeof(ArcPopup))]
[TemplatePart(SurfacePart, typeof(Border))]
[TemplatePart(ScrollPart, typeof(ScrollViewer))]
[TemplatePart(OptionsPart, typeof(SelectOptionView))]
[TemplatePart(EmptyHostPart, typeof(PresenceHost))]
[TemplatePart(AnnouncerPart, typeof(TextBlock))]
[PseudoClasses(GhostPseudoClass, RaisedPseudoClass, OpenPseudoClass)]
public class Combobox : SelectingItemsControl, ISelectOptionHost, ISelectFieldAutomation
{
    private const string ChevronButtonPart = "PART_ChevronButton";

    public const string FramePart = "PART_Frame";
    public const string InputHostPart = "PART_InputHost";
    public const string ClearPart = "PART_Clear";
    public const string ClearHostPart = "PART_ClearHost";
    public const string PopupPart = "PART_Popup";
    public const string SurfacePart = "PART_Surface";
    public const string ScrollPart = "PART_Scroll";
    public const string OptionsPart = "PART_Options";
    public const string EmptyHostPart = "PART_EmptyHost";
    public const string AnnouncerPart = "PART_Announcer";
    public const string DescriptionPart = "PART_Description";
    public const string OpenPseudoClass = ":open";
    public const string GhostPseudoClass = ":ghost";
    public const string RaisedPseudoClass = ":raised";

    #region 公共属性定义

    public static readonly StyledProperty<string?> LabelProperty = Select.LabelProperty.AddOwner<Combobox>();

    public static readonly StyledProperty<string?> DescriptionProperty = Select.DescriptionProperty.AddOwner<Combobox>();

    public static readonly StyledProperty<string?> PlaceholderProperty =
        Select.PlaceholderProperty.AddOwner<Combobox>(new StyledPropertyMetadata<string?>("Search or select…"));

    public static readonly StyledProperty<string?> EmptyTextProperty =
        AvaloniaProperty.Register<Combobox, string?>(nameof(EmptyText), "No matches found");

    public static readonly StyledProperty<bool> IsOpenProperty = Select.IsOpenProperty.AddOwner<Combobox>();

    public static readonly StyledProperty<double> MenuMinWidthProperty = Select.MenuMinWidthProperty.AddOwner<Combobox>();

    public static readonly StyledProperty<double> MenuMaxWidthProperty = Select.MenuMaxWidthProperty.AddOwner<Combobox>();

    public static readonly StyledProperty<bool> ShowTrimmedOptionToolTipProperty = Select.ShowTrimmedOptionToolTipProperty.AddOwner<Combobox>();

    public static readonly StyledProperty<double> MaxDropDownHeightProperty =
        Select.MaxDropDownHeightProperty.AddOwner<Combobox>(new StyledPropertyMetadata<double>(300));

    /// <summary>Label of a data item (AOT-safe alternative to <c>DisplayMemberBinding</c>).</summary>
    public static readonly StyledProperty<Func<object?, string?>?> TextSelectorProperty = Select.TextSelectorProperty.AddOwner<Combobox>();

    /// <summary>Value of a data item (AOT-safe alternative to <c>SelectedValueBinding</c>).</summary>
    public static readonly StyledProperty<Func<object?, object?>?> ValueSelectorProperty = Select.ValueSelectorProperty.AddOwner<Combobox>();

    /// <summary>Returns true for data items that are shown but cannot be picked.</summary>
    public static readonly StyledProperty<Func<object?, bool>?> DisabledSelectorProperty = Select.DisabledSelectorProperty.AddOwner<Combobox>();

    /// <summary>Defines the <see cref="FilterPredicate"/> property.</summary>
    public static readonly StyledProperty<Func<object?, string, bool>?> FilterPredicateProperty =
        AvaloniaProperty.Register<Combobox, Func<object?, string, bool>?>(nameof(FilterPredicate));

    /// <summary>Defines the <see cref="SearchText"/> property.</summary>
    public static readonly DirectProperty<Combobox, string> SearchTextProperty =
        AvaloniaProperty.RegisterDirect<Combobox, string>(nameof(SearchText), o => o.SearchText);

    public static readonly DirectProperty<Combobox, string?> SelectedTextProperty =
        AvaloniaProperty.RegisterDirect<Combobox, string?>(nameof(SelectedText), o => o.SelectedText);

    /// <inheritdoc cref="Field.LabelPlacementProperty"/>
    public static readonly AttachedProperty<FormLabelPlacement> LabelPlacementProperty =
        Field.LabelPlacementProperty.AddOwner<Combobox>();

    /// <inheritdoc cref="Field.LabelWidthProperty"/>
    public static readonly AttachedProperty<double> LabelWidthProperty =
        Field.LabelWidthProperty.AddOwner<Combobox>();

    /// <inheritdoc cref="Field.LabelFontWeightProperty"/>
    public static readonly AttachedProperty<FontWeight?> LabelFontWeightProperty =
        Field.LabelFontWeightProperty.AddOwner<Combobox>();

    /// <summary>Where the label sits: Top (default) or Left of the editor. Inherited from <c>arc:Field.LabelPlacement</c> on a container.</summary>
    public FormLabelPlacement LabelPlacement { get => GetValue(LabelPlacementProperty); set => SetValue(LabelPlacementProperty, value); }

    /// <summary>Width of the left label column; NaN (default) takes the widest left label of the scope, up to 240 px.</summary>
    public double LabelWidth { get => GetValue(LabelWidthProperty); set => SetValue(LabelWidthProperty, value); }

    /// <summary>
    /// Font weight of the visible field label. Set it on a container to apply it to the Arc field labels inside,
    /// or on a single field. Null uses the label's theme weight. This property only styles the label text.
    /// </summary>
    public FontWeight? LabelFontWeight { get => GetValue(LabelFontWeightProperty); set => SetValue(LabelFontWeightProperty, value); }

    /// <summary>Visible label above the field; also names the field and its list.</summary>
    public string? Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    /// <summary>Muted hint under the field.</summary>
    public string? Description { get => GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }

    /// <summary>Shown while the field is empty (Arc: "Search or select…"). While searching the chosen label takes its place.</summary>
    public string? Placeholder { get => GetValue(PlaceholderProperty); set => SetValue(PlaceholderProperty, value); }

    /// <summary>Status row when nothing matches (Arc: "No matches found").</summary>
    public string? EmptyText { get => GetValue(EmptyTextProperty); set => SetValue(EmptyTextProperty, value); }

    /// <summary>Whether the list is open (two-way).</summary>
    public bool IsOpen { get => GetValue(IsOpenProperty); set => SetValue(IsOpenProperty, value); }

    /// <summary>The narrowest the menu gets (default 0). The menu is as wide as its widest option needs, never narrower than the field or this value, and never wider than <see cref="MenuMaxWidth"/> or the window.</summary>
    public double MenuMinWidth { get => GetValue(MenuMinWidthProperty); set => SetValue(MenuMinWidthProperty, value); }

    /// <summary>The widest the menu gets (default infinity: bounded only by the window). Options wider than this are trimmed.</summary>
    public double MenuMaxWidth { get => GetValue(MenuMaxWidthProperty); set => SetValue(MenuMaxWidthProperty, value); }

    /// <summary>Whether an option whose text is trimmed shows its full text in a tooltip on hover (default true).</summary>
    public bool ShowTrimmedOptionToolTip { get => GetValue(ShowTrimmedOptionToolTipProperty); set => SetValue(ShowTrimmedOptionToolTipProperty, value); }

    /// <summary>Tallest the list gets (Arc: min(300px, 40% of the window)).</summary>
    public double MaxDropDownHeight { get => GetValue(MaxDropDownHeightProperty); set => SetValue(MaxDropDownHeightProperty, value); }

    /// <inheritdoc cref="Select.TextSelector"/>
    public Func<object?, string?>? TextSelector { get => GetValue(TextSelectorProperty); set => SetValue(TextSelectorProperty, value); }

    /// <inheritdoc cref="Select.ValueSelector"/>
    public Func<object?, object?>? ValueSelector { get => GetValue(ValueSelectorProperty); set => SetValue(ValueSelectorProperty, value); }

    /// <inheritdoc cref="Select.DisabledSelector"/>
    public Func<object?, bool>? DisabledSelector { get => GetValue(DisabledSelectorProperty); set => SetValue(DisabledSelectorProperty, value); }

    /// <summary>
    /// Custom match test receiving the source item and the trimmed query. By default the label, meta and keywords
    /// are matched case-insensitively as substrings.
    /// </summary>
    public Func<object?, string, bool>? FilterPredicate { get => GetValue(FilterPredicateProperty); set => SetValue(FilterPredicateProperty, value); }

    /// <summary>The current query (empty when the list is closed).</summary>
    public string SearchText
    {
        get => _query;
        private set => SetAndRaise(SearchTextProperty, ref _query, value);
    }

    /// <summary>Label of the selected option, or null.</summary>
    public string? SelectedText
    {
        get => _selectedText;
        private set => SetAndRaise(SelectedTextProperty, ref _selectedText, value);
    }

    #endregion

    private readonly SelectEntrySource _entries;
    private readonly List<int> _visible = new();
    private string _query = string.Empty;
    private string? _selectedText;
    private Border? _frame;
    private Decorator? _inputHost;
    private TextBox? _input;
    private AvaloniaButton? _clear;
    private AvaloniaButton? _chevronButton;
    private PresenceHost? _clearHost;
    private ArcPopup? _popup;
    private Border? _surface;
    private ScrollViewer? _scroll;
    private SelectOptionView? _options;
    private PresenceHost? _emptyHost;
    private TextBlock? _announcer;
    private TextBlock? _description;
    private bool _syncingText;
    private bool _entriesRefreshPosted;
    private int _lastDynamicVersion = -1;
    private MotionValue<double>? _settle;
    private TranslateTransform? _settleShift;

    /// <summary>Trigger height: Small 36, Medium 44 (default), Large 50, as for the text fields.</summary>
    public static readonly StyledProperty<ControlSize> SizeProperty =
        Field.SizeProperty.AddOwner<Combobox>();

    /// <summary>
    /// Chrome of the box: Outline (default, bordered box) or Ghost (no border or fill at rest, width follows the content,
    /// muted fill on hover, press and open). Shared with <see cref="Select"/> and <see cref="MultiSelect"/>.
    /// </summary>
    public static readonly StyledProperty<FieldVariant> VariantProperty =
        Select.VariantProperty.AddOwner<Combobox>();

    /// <summary>Trigger height: Small 36, Medium 44 (default), Large 50, as for the text fields.</summary>
    public ControlSize Size
    {
        get => GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    /// <inheritdoc cref="VariantProperty"/>
    public FieldVariant Variant
    {
        get => GetValue(VariantProperty);
        set => SetValue(VariantProperty, value);
    }

    static Combobox()
    {
        SelectionDataValidation.Enable<Combobox>();
        FocusableProperty.OverrideDefaultValue<Combobox>(false);
        SelectionModeProperty.OverrideDefaultValue<Combobox>(SelectionMode.Single);
    }

    public Combobox()
    {
        _entries = new SelectEntrySource(this, () => TextSelector, () => DisabledSelector);
        _entries.Changed += (_, _) => OnEntriesChanged();
        SelectedValueBinding = SelectValueConverter.CreateBinding(() => ValueSelector);
    }

    SelectEntrySource ISelectOptionHost.Entries => _entries;
    string? ISelectFieldAutomation.AutomationLabel => Label;
    string? ISelectFieldAutomation.AutomationDescription => Description;
    string? ISelectFieldAutomation.AutomationValue => SelectedText;

    bool ISelectFieldAutomation.AutomationIsOpen
    {
        get => IsOpen;
        set => SetCurrentValue(IsOpenProperty, value);
    }

    /// <summary>The text input (for focus or IME scenarios).</summary>
    public TextBox? InputBox => _input;

    /// <summary>Moves keyboard focus to the field (which opens the list, like Arc).</summary>
    public void FocusInput() => _input?.Focus(NavigationMethod.Tab);

    /// <summary>Clears the selection and the query.</summary>
    public void Clear()
    {
        SetCurrentValue(SelectedIndexProperty, -1);
        SetQuery(string.Empty);
    }

    /// <summary>
    /// Invalidates cached option labels and disabled states and immediately refreshes the displayed selection text
    /// (and the open menu, if shown).
    /// </summary>
    public void RefreshItems()
    {
        _entries.Invalidate();
        RefreshSelectedText();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new SelectFieldAutomationPeer(this, this);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (_input is not null)
        {
            _input.RemoveHandler(KeyDownEvent, OnInputKeyDown);
            _input.RemoveHandler(PointerPressedEvent, OnInputPointerPressed);
            _input.PropertyChanged -= OnInputPropertyChanged;
            _input.GotFocus -= OnInputGotFocus;
            _inputHost!.Child = null;
        }
        _frame?.SizeChanged -= OnFrameSizeChanged;
        _clear?.Click -= OnClearClick;
        _chevronButton?.Click -= OnChevronClick;
        _popup?.Closed -= OnPopupClosed;
        _options?.Host = null;

        _frame = e.NameScope.Find<Border>(FramePart);
        _inputHost = e.NameScope.Find<Decorator>(InputHostPart);
        _clear = e.NameScope.Find<AvaloniaButton>(ClearPart);
        _chevronButton = e.NameScope.Find<AvaloniaButton>(ChevronButtonPart);
        _clearHost = e.NameScope.Find<PresenceHost>(ClearHostPart);
        _popup = e.NameScope.Find<ArcPopup>(PopupPart);
        _surface = e.NameScope.Find<Border>(SurfacePart);
        _scroll = e.NameScope.Find<ScrollViewer>(ScrollPart);
        _options = e.NameScope.Find<SelectOptionView>(OptionsPart);
        _emptyHost = e.NameScope.Find<PresenceHost>(EmptyHostPart);
        _announcer = e.NameScope.Find<TextBlock>(AnnouncerPart);
        _description = e.NameScope.Find<TextBlock>(DescriptionPart);

        if (_inputHost is not null)
        {
            _input = SelectInputBox.Create();
            _input.AddHandler(KeyDownEvent, OnInputKeyDown, RoutingStrategies.Tunnel);
            _input.AddHandler(PointerPressedEvent, OnInputPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
            _input.PropertyChanged += OnInputPropertyChanged;
            _input.GotFocus += OnInputGotFocus;
            _inputHost.Child = _input;
            _settleShift = new TranslateTransform();
            _input.RenderTransform = _settleShift;
        }
        _frame?.SizeChanged += OnFrameSizeChanged;
        _clear?.Click += OnClearClick;
        _chevronButton?.Click += OnChevronClick;
        if (_popup is not null)
        {
            _popup.OverlayInputPassThroughElement = _frame;
            _popup.Closed += OnPopupClosed;
        }
        _options?.Host = this;
        if (_options is not null)
        {
            _options.Bind(SelectOptionView.ShowTrimmedToolTipProperty, this.GetObservable(ShowTrimmedOptionToolTipProperty));
            _options.SetValue(SelectOptionView.LabelFontWeightProperty, FontWeight, BindingPriority.Template);
        }
        SyncInput();
        UpdateClear();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == VariantProperty)
        {
            PseudoClasses.Set(GhostPseudoClass, change.GetNewValue<FieldVariant>() == FieldVariant.Ghost);
        }
        else if (change.Property == ArcSurface.ElevationProperty)
        {
            PseudoClasses.Set(RaisedPseudoClass, change.GetNewValue<ArcSurfaceElevation>() == ArcSurfaceElevation.Raised);
        }
        else if (change.Property == FontWeightProperty)
        {
            _options?.SetValue(SelectOptionView.LabelFontWeightProperty, FontWeight, BindingPriority.Template);
            UpdateSurfaceWidth();
        }
        else if (change.Property == MenuMinWidthProperty || change.Property == MenuMaxWidthProperty ||
                 change.Property == FontSizeProperty || change.Property == FontFamilyProperty)
        {
            UpdateSurfaceWidth();
        }
        else if (change.Property == IsOpenProperty)
        {
            var open = change.GetNewValue<bool>();
            PseudoClasses.Set(OpenPseudoClass, open);
            if (open)
            {
                OpenPopup();
            }
            else
            {
                ClosePopup();
            }
            SyncInput();
            (ControlAutomationPeer.FromElement(this) as SelectFieldAutomationPeer)?.RaiseExpandChanged(open);
        }
        else if (change.Property == SelectedIndexProperty)
        {
            var index = change.GetNewValue<int>();
            RefreshSelectedText();
            UpdateClear();
            _options?.InvalidateRows();
            PlaySettle(index >= 0);
        }
        else if (change.Property == PlaceholderProperty)
        {
            SyncInput();
        }
        else if (change.Property == TextSelectorProperty || change.Property == DisabledSelectorProperty ||
                 change.Property == DisplayMemberBindingProperty)
        {
            _entries.Invalidate();
        }
        else if (change.Property == FilterPredicateProperty)
        {
            if (IsOpen)
            {
                Refilter();
            }
        }
        else if (change.Property == IsKeyboardFocusWithinProperty && !IsKeyboardFocusWithin && IsOpen)
        {
            // Focus left the field (Tab or a click elsewhere that takes focus): fold the list away.
            SetCurrentValue(IsOpenProperty, false);
        }
        else if (change.Property == IsEffectivelyEnabledProperty)
        {
            if (!IsEffectivelyEnabled)
            {
                SetCurrentValue(IsOpenProperty, false);
            }
            UpdateClear();
        }
    }

    private void OnEntriesChanged()
    {
        if (IsOpen)
        {
            Refilter();
            UpdateSurfaceWidth();
        }
        // Coalesce: several entry changes before the queue drains need one refresh, and the post is dropped when the
        // control leaves the tree (a pending closure would root it).
        if (_entriesRefreshPosted)
        {
            return;
        }
        _entriesRefreshPosted = true;
        Dispatcher.UIThread.Post(() =>
        {
            _entriesRefreshPosted = false;
            RefreshSelectedText();
        }, DispatcherPriority.Background);
    }

    /// <summary>Re-reads the chosen label and pushes it into the field.</summary>
    private void RefreshSelectedText()
    {
        SelectedText = SelectedIndex >= 0 ? _entries.TextAt(SelectedIndex) : null;
        SyncInput();
    }

    /// <summary>The field shows the query while open and the chosen label (not the value) while closed.</summary>
    private void SyncInput()
    {
        if (_input is null)
        {
            return;
        }
        var text = IsOpen ? _query : SelectedText ?? string.Empty;
        // While searching, the chosen label stays in place as muted placeholder copy instead of vanishing.
        var placeholder = IsOpen ? SelectedText ?? Placeholder : Placeholder;
        _syncingText = true;
        try
        {
            if (_input.Text != text)
            {
                _input.Text = text;
                _input.CaretIndex = text.Length;
            }
            _input.SetValue(TextBox.PlaceholderTextProperty, placeholder, BindingPriority.Template);
        }
        finally
        {
            _syncingText = false;
        }
    }

    private void UpdateClear()
    {
        _clearHost?.IsPresent = SelectedIndex >= 0 && IsEffectivelyEnabled;
    }

    private void SetQuery(string query)
    {
        SearchText = query;
        if (IsOpen)
        {
            Refilter();
        }
        SyncInput();
    }

    // ---------------------------------------------------------------- popup

    private void OpenMenu()
    {
        if (!IsEffectivelyEnabled)
        {
            return;
        }
        SearchText = string.Empty;
        if (IsOpen)
        {
            Refilter();
            SyncInput();
            return;
        }
        SetCurrentValue(IsOpenProperty, true);
    }

    /// <summary>Builds the menu on the first open (a template that declares its own PART_Options keeps it).</summary>
    private void EnsureMenu()
    {
        if (_options is not null || _popup is null)
        {
            return;
        }
        _options = SelectMenuParts.Options(SelectCheckMode.Static)
            .Token(SelectOptionView.RowHeightProperty, ComboboxTokens.Key(ComboboxTokenKind.OptionHeight))
            .Token(SelectOptionView.RowCornerRadiusProperty, ComboboxTokens.Key(ComboboxTokenKind.OptionCornerRadius))
            .Token(SelectOptionView.RowPaddingProperty, ComboboxTokens.Key(ComboboxTokenKind.OptionPadding))
            .Token(SelectOptionView.DisabledOpacityProperty, ComboboxTokens.Key(ComboboxTokenKind.OptionDisabledOpacity));
        _options.ContentSpacing = 12;
        _scroll = new ScrollViewer
        {
            Name = ScrollPart,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _options
        };
        var empty = new TextBlock { TextWrapping = TextWrapping.Wrap }
            .Token(TextBlock.PaddingProperty, ComboboxTokens.Key(ComboboxTokenKind.EmptyPadding))
            .Token(TextBlock.FontSizeProperty, ArcDesignTokenKind.TypeSM)
            .Token(TextBlock.ForegroundProperty, ArcDesignTokenKind.TextMuted);
        empty.Bind(TextBlock.TextProperty, this.GetObservable(EmptyTextProperty));
        _emptyHost = new PresenceHost { Name = EmptyHostPart, Mode = PresenceMode.Rise, Offset = 4, IsPresent = false, Child = empty };
        _surface = SelectMenuParts.Surface(new SpringSizeDecorator
            {
                Axis = SpringSizeAxis.Height,
                Spring = ArcSpring.Smooth,
                IsExpanded = true,
                Child = new StackPanel { Children = { _scroll, _emptyHost } }
            })
            .Token(Border.PaddingProperty, ComboboxTokens.Key(ComboboxTokenKind.PopoverPadding))
            .Token(Border.CornerRadiusProperty, ArcDesignTokenKind.RadiusPanel);
        _popup.Child = _surface;
        _options.Host = this;
        _options.Bind(SelectOptionView.ShowTrimmedToolTipProperty, this.GetObservable(ShowTrimmedOptionToolTipProperty));
        _options.SetValue(SelectOptionView.LabelFontWeightProperty, FontWeight, BindingPriority.Template);
    }

    private void OpenPopup()
    {
        if (!IsEffectivelyEnabled || _popup is null)
        {
            if (!IsEffectivelyEnabled)
            {
                SetCurrentValue(IsOpenProperty, false);
            }
            return;
        }
        EnsureMenu();
        if (_entries.MarkDirtyIfDynamic())
        {
            var before = _lastDynamicVersion;
            var after = _entries.Version;
            _lastDynamicVersion = after;
            if (after != before)
            {
                RefreshSelectedText();
            }
        }
        // Arc positions the popover 8px under the whole field, so it hangs below the description when there is one.
        _popup.PlacementTarget = _description is { IsVisible: true } ? _description : _frame;
        UpdateSurfaceWidth();
        if (_scroll is not null)
        {
            var window = ArcViewport.GetSize(this)?.Height ?? double.PositiveInfinity;
            _scroll.MaxHeight = Math.Min(MaxDropDownHeight, window * 0.4);
        }
        Refilter();
        if (!_popup.IsOpen)
        {
            _popup.IsOpen = true;
        }
    }

    private void OnFrameSizeChanged(object? sender, SizeChangedEventArgs e) => UpdateSurfaceWidth();

    /// <summary>The menu is as wide as its widest option needs: at least the field, at most <see cref="MenuMaxWidth"/> and the window.</summary>
    private void UpdateSurfaceWidth()
    {
        if (_surface is null || _frame is null || _frame.Bounds.Width <= 0)
        {
            return;
        }
        var content = _options is null ? 0 : _options.MeasureContentWidth(this, SelectMenuSizing.MeasuredOptions)
                                              + SelectMenuSizing.Chrome(_surface, _scroll);
        _surface.Width = SelectMenuSizing.Resolve(_frame.Bounds.Width, MenuMinWidth, MenuMaxWidth, content,
            SelectMenuSizing.Available(this));
    }

    private void ClosePopup()
    {
        if (_popup is { IsOpen: true })
        {
            _popup.IsOpen = false;
        }
        SearchText = string.Empty;
        _options?.SetActive(-1, animate: false);
    }

    private void OnPopupClosed(object? sender, EventArgs e)
    {
        if (IsOpen)
        {
            SetCurrentValue(IsOpenProperty, false);
        }
    }

    private void Refilter()
    {
        if (_options is null)
        {
            return;
        }
        _entries.Filter(_query, FilterPredicate, _visible);
        _options.SetOptions(_visible);
        _scroll?.SetCurrentValue(ScrollViewer.OffsetProperty, default(Vector));
        _emptyHost?.IsPresent = _visible.Count == 0;
        Announce(_query.Trim().Length == 0
            ? string.Empty
            : _visible.Count == 0 ? EmptyText ?? string.Empty : $"{_visible.Count} {(_visible.Count == 1 ? "result" : "results")}");
    }

    private void Announce(string text)
    {
        // An empty live region makes Avalonia.Native raise a macOS accessibility notification with a nil value, which
        // terminates the app (NSInvalidArgumentException), so a clear leaves the last message in place.
        if (_announcer is not null && text.Length > 0)
        {
            _announcer.Text = text;
        }
    }

    // ---------------------------------------------------------------- input

    private void OnChevronClick(object? sender, RoutedEventArgs e)
    {
        if (IsOpen)
        {
            SetCurrentValue(IsOpenProperty, false);
            return;
        }
        OpenMenu();
        _input?.Focus(NavigationMethod.Pointer);
    }

    private void OnInputGotFocus(object? sender, FocusChangedEventArgs e) => OpenMenu();

    private void OnInputPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!IsOpen)
        {
            OpenMenu();
        }
    }

    /// <summary>Typing (synchronous Text changes that did not come from <see cref="SyncInput"/>) searches.</summary>
    private void OnInputPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != TextBox.TextProperty || _syncingText || _input is null)
        {
            return;
        }
        SearchText = _input.Text ?? string.Empty;
        if (!IsOpen)
        {
            SetCurrentValue(IsOpenProperty, true);
        }
        else
        {
            Refilter();
        }
        _options?.SetActive(-1, animate: false);
        SyncInput();
    }

    private void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (!IsEffectivelyEnabled || _options is null)
        {
            return;
        }
        switch (e.Key)
        {
            case Key.Down:
            case Key.Up:
            {
                e.Handled = true;
                if (!IsOpen)
                {
                    OpenMenu();
                    return;
                }
                var next = Step(_options.ActiveOption, e.Key == Key.Down ? 1 : -1);
                if (next >= 0)
                {
                    SetActive(next, animate: false);
                }
                return;
            }
            case Key.Enter when IsOpen && _options.ActiveOption >= 0:
                e.Handled = true;
                Choose(_options.ActiveOption);
                return;
            case Key.Escape when IsOpen:
                e.Handled = true;
                SetCurrentValue(IsOpenProperty, false);
                return;
            case Key.Tab when IsOpen:
                SetCurrentValue(IsOpenProperty, false);
                return;
        }
    }

    /// <summary>Next enabled option in the filtered list, wrapping (Arc's combobox loops).</summary>
    private int Step(int from, int step)
    {
        var count = _visible.Count;
        if (count == 0)
        {
            return -1;
        }
        var index = from;
        for (var i = 0; i < count; i++)
        {
            index = from < 0 && i == 0
                ? (step > 0 ? 0 : count - 1)
                : ((index + step) % count + count) % count;
            if (_entries.IsEnabledAt(_visible[index]))
            {
                return index;
            }
        }
        return -1;
    }

    private void SetActive(int position, bool animate)
    {
        if (_options is null)
        {
            return;
        }
        _options.SetActive(position, animate);
        _options.ScrollIntoView(position);
        Announce(SelectOptionView.Describe(_entries, _options.EntryAt(position), position, _visible.Count));
    }

    private void Choose(int position)
    {
        var entry = _options?.EntryAt(position) ?? -1;
        if (entry < 0 || !_entries.IsEnabledAt(entry))
        {
            return;
        }
        SearchText = string.Empty;
        SetCurrentValue(IsOpenProperty, false);
        SetCurrentValue(SelectedIndexProperty, entry);
        SyncInput();
        _input?.Focus(NavigationMethod.Pointer);
    }

    private void OnClearClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        SetCurrentValue(SelectedIndexProperty, -1);
        SearchText = string.Empty;
        _input?.Focus(NavigationMethod.Pointer);
        if (IsOpen)
        {
            Refilter();
        }
        SyncInput();
    }

    /// <summary>
    /// A chosen label settles into the field: it rises 0.35em out of a soft blur. Clearing fades the placeholder in.
    /// Code-driven because it is a one-shot keyed to the commit, which a ControlTheme transition cannot express.
    /// </summary>
    private void PlaySettle(bool chosen)
    {
        if (_input is null || _settleShift is null || !IsLoaded || IsOpen)
        {
            return;
        }
        var level = ArcMotion.GetEffectiveLevel(this);
        if (level != ArcMotionLevel.Full)
        {
            return;
        }
        _settle ??= CreateSettle();
        var travel = 0.35 * _input.FontSize;
        _settle.Jump(0);
        _settleTravel = chosen ? travel : 0;
        _settleBlurRadius = chosen ? 4 : 0;
        ApplySettle(0);
        _ = _settle.AnimateTo(1, MotionSpec.Tween(chosen ? ArcMotionPresets.Standard : ArcMotionPresets.Fast, ArcEasings.Enter));
    }

    private double _settleTravel;
    private double _settleBlurRadius;

    private MotionValue<double> CreateSettle()
    {
        var value = new MotionValue<double>(this, 1, MotionVectors.Double);
        value.Changed += ApplySettle;
        return value;
    }

    private void ApplySettle(double p)
    {
        if (_input is null || _settleShift is null)
        {
            return;
        }
        _input.Opacity = p;
        _settleShift.Y = _settleTravel * (1 - p);
        var radius = _settleBlurRadius * (1 - p);
        if (radius < 0.05)
        {
            _input.Effect = null;
        }
        else
        {
            _input.Effect = ArcBlur.Get(radius);
        }
    }

    // ---------------------------------------------------------------- focus

    // ---------------------------------------------------------------- ISelectOptionHost

    bool ISelectOptionHost.IsEntrySelected(int entryIndex) => entryIndex == SelectedIndex;

    void ISelectOptionHost.OnOptionHovered(int position) => _options?.SetActive(position, animate: false);

    void ISelectOptionHost.OnOptionInvoked(int position) => Choose(position);

    void ISelectOptionHost.OnOptionsPointerExited()
    {
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        // A pending job must not hold the control; clearing the flag lets a later attach post again.
        _entriesRefreshPosted = false;
        SetCurrentValue(IsOpenProperty, false);
    }
}
