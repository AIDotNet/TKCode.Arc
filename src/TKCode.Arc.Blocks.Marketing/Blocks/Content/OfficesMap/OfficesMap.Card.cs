using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// The office detail card of <see cref="OfficesMap"/>: shown floating over the map on desktop (gliding on a spring
/// from city to city) and docked underneath the city tabs below 620px width.
/// </summary>
[TemplatePart(CardContentPart, typeof(Control))]
[TemplatePart(AvatarGroupPart, typeof(AvatarGroup))]
[TemplatePart(CloseButtonPart, typeof(OfficesMapIconButton))]
[TemplatePart(ActionButtonPart, typeof(OfficesMapActionButton))]
[PseudoClasses(OpenPseudoClass, HeadquartersPseudoClass, CompactPseudoClass, HasAddressPseudoClass, HasNotePseudoClass, HasMembersPseudoClass, ShowTimePseudoClass)]
internal sealed class OfficesMapCard : TemplatedControl
{
    public const string CardContentPart = "PART_CardContent";
    public const string AvatarGroupPart = "PART_AvatarGroup";
    public const string CloseButtonPart = "PART_CloseButton";
    public const string ActionButtonPart = "PART_ActionButton";

    public const string OpenPseudoClass = ":open";
    public const string HeadquartersPseudoClass = ":hq";
    public const string CompactPseudoClass = ":compact";
    public const string HasAddressPseudoClass = ":has-address";
    public const string HasNotePseudoClass = ":has-note";
    public const string HasMembersPseudoClass = ":has-members";
    public const string ShowTimePseudoClass = ":show-time";

    public static readonly StyledProperty<string> CityProperty =
        AvaloniaProperty.Register<OfficesMapCard, string>(nameof(City), string.Empty);

    public static readonly StyledProperty<string> CountryProperty =
        AvaloniaProperty.Register<OfficesMapCard, string>(nameof(Country), string.Empty);

    public static readonly StyledProperty<string?> AddressProperty =
        AvaloniaProperty.Register<OfficesMapCard, string?>(nameof(Address));

    public static readonly StyledProperty<string?> NoteProperty =
        AvaloniaProperty.Register<OfficesMapCard, string?>(nameof(Note));

    public static readonly StyledProperty<string> LocalTimeProperty =
        AvaloniaProperty.Register<OfficesMapCard, string>(nameof(LocalTime), string.Empty);

    public static readonly StyledProperty<string> UtcOffsetLabelProperty =
        AvaloniaProperty.Register<OfficesMapCard, string>(nameof(UtcOffsetLabel), string.Empty);

    public static readonly StyledProperty<string> StatusTextProperty =
        AvaloniaProperty.Register<OfficesMapCard, string>(nameof(StatusText), string.Empty);

    public static readonly StyledProperty<string> HeadcountTextProperty =
        AvaloniaProperty.Register<OfficesMapCard, string>(nameof(HeadcountText), string.Empty);

    public static readonly StyledProperty<string> ActionLabelProperty =
        AvaloniaProperty.Register<OfficesMapCard, string>(nameof(ActionLabel), "Explore office");

    public static readonly StyledProperty<bool> IsOpenProperty =
        AvaloniaProperty.Register<OfficesMapCard, bool>(nameof(IsOpen));

    public static readonly StyledProperty<bool> IsHeadquartersProperty =
        AvaloniaProperty.Register<OfficesMapCard, bool>(nameof(IsHeadquarters));

    public static readonly StyledProperty<bool> IsCompactModeProperty =
        AvaloniaProperty.Register<OfficesMapCard, bool>(nameof(IsCompactMode));

    public static readonly StyledProperty<bool> ShowLocalTimeProperty =
        AvaloniaProperty.Register<OfficesMapCard, bool>(nameof(ShowLocalTime), true);

    private readonly TranslateTransform _swapTranslate = new();
    private Control? _cardContent;
    private AvatarGroup? _avatarGroup;
    private OfficesMapIconButton? _closeButton;
    private OfficesMapActionButton? _actionButton;
    private MotionValue<double>? _swapMotion;
    private IReadOnlyList<AvatarGroupMember> _pendingMembers = Array.Empty<AvatarGroupMember>();
    private string? _boundOfficeId;

    static OfficesMapCard()
    {
        ClipToBoundsProperty.OverrideDefaultValue<OfficesMapCard>(false);
    }

    public string City { get => GetValue(CityProperty); set => SetValue(CityProperty, value); }

    public string Country { get => GetValue(CountryProperty); set => SetValue(CountryProperty, value); }

    public string? Address { get => GetValue(AddressProperty); set => SetValue(AddressProperty, value); }

    public string? Note { get => GetValue(NoteProperty); set => SetValue(NoteProperty, value); }

    public string LocalTime { get => GetValue(LocalTimeProperty); set => SetValue(LocalTimeProperty, value); }

    public string UtcOffsetLabel { get => GetValue(UtcOffsetLabelProperty); set => SetValue(UtcOffsetLabelProperty, value); }

    public string StatusText { get => GetValue(StatusTextProperty); set => SetValue(StatusTextProperty, value); }

    public string HeadcountText { get => GetValue(HeadcountTextProperty); set => SetValue(HeadcountTextProperty, value); }

    public string ActionLabel { get => GetValue(ActionLabelProperty); set => SetValue(ActionLabelProperty, value); }

    public bool IsOpen { get => GetValue(IsOpenProperty); set => SetValue(IsOpenProperty, value); }

    public bool IsHeadquarters { get => GetValue(IsHeadquartersProperty); set => SetValue(IsHeadquartersProperty, value); }

    public bool IsCompactMode { get => GetValue(IsCompactModeProperty); set => SetValue(IsCompactModeProperty, value); }

    public bool ShowLocalTime { get => GetValue(ShowLocalTimeProperty); set => SetValue(ShowLocalTimeProperty, value); }

    /// <summary>The office currently bound to this card, or null.</summary>
    public OfficeLocation? BoundOffice { get; private set; }

    /// <summary>The embedded avatar group (for tests).</summary>
    internal AvatarGroup? TeamAvatars => _avatarGroup;

    /// <summary>The close button (for tests).</summary>
    internal OfficesMapIconButton? CloseButton => _closeButton;

    /// <summary>The action link button (for tests).</summary>
    internal OfficesMapActionButton? ActionButton => _actionButton;

    /// <summary>Raised when the user presses the card's close button.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>Raised when the user presses the card's action link.</summary>
    public event EventHandler? ActionRequested;

    /// <summary>Updates the card's displayed office, local time, open status, and team avatars.</summary>
    public void BindOffice(OfficeLocation office, in OfficeClockSnapshot clock, bool showLocalTime, bool animateSwap)
    {
        var officeChanged = !string.Equals(_boundOfficeId, office.Id, StringComparison.Ordinal);
        _boundOfficeId = office.Id;
        BoundOffice = office;

        City = office.City;
        Country = office.Country;
        Address = office.Address;
        Note = office.Note;
        LocalTime = clock.FormattedTime;
        UtcOffsetLabel = clock.UtcOffsetLabel;
        StatusText = clock.StatusText;
        IsOpen = clock.IsOpen;
        IsHeadquarters = office.IsHeadquarters;
        ShowLocalTime = showLocalTime;
        ActionLabel = string.IsNullOrWhiteSpace(office.ActionLabel) ? "Explore office" : office.ActionLabel!;

        var headcount = office.Headcount > 0 ? office.Headcount : (office.Members?.Count ?? 0);
        HeadcountText = headcount switch
        {
            <= 0 => string.Empty,
            1 => "1 person",
            _ => string.Create(CultureInfo.InvariantCulture, $"{headcount} people")
        };

        var members = office.Members;
        if (members is { Count: > 0 })
        {
            var avatars = new List<AvatarGroupMember>(members.Count);
            var status = clock.IsOpen ? AvatarStatus.Online : AvatarStatus.None;
            for (var i = 0; i < members.Count; i++)
            {
                var m = members[i];
                if (!string.IsNullOrWhiteSpace(m.Name))
                {
                    avatars.Add(new AvatarGroupMember(m.Name, m.Source, status));
                }
            }
            _pendingMembers = avatars;
        }
        else
        {
            _pendingMembers = Array.Empty<AvatarGroupMember>();
        }

        if (_avatarGroup is not null)
        {
            _avatarGroup.Label = string.IsNullOrWhiteSpace(office.City) ? "Office team" : $"{office.City} team";
            _avatarGroup.ItemsSource = _pendingMembers;
        }

        PseudoClasses.Set(OpenPseudoClass, clock.IsOpen);
        PseudoClasses.Set(HeadquartersPseudoClass, office.IsHeadquarters);
        PseudoClasses.Set(HasAddressPseudoClass, !string.IsNullOrWhiteSpace(office.Address));
        PseudoClasses.Set(HasNotePseudoClass, !string.IsNullOrWhiteSpace(office.Note));
        PseudoClasses.Set(HasMembersPseudoClass, _pendingMembers.Count > 0);
        PseudoClasses.Set(ShowTimePseudoClass, showLocalTime);

        var regionName = string.IsNullOrWhiteSpace(office.Country)
            ? $"{office.City} office details"
            : $"{office.City}, {office.Country} office details";
        AutomationProperties.SetName(this, regionName);

        if (animateSwap && officeChanged)
        {
            PlayContentCrossfade();
        }
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (_closeButton is not null)
        {
            _closeButton.Click -= OnCloseClick;
        }
        if (_actionButton is not null)
        {
            _actionButton.Click -= OnActionClick;
        }

        _cardContent = e.NameScope.Find<Control>(CardContentPart);
        _avatarGroup = e.NameScope.Find<AvatarGroup>(AvatarGroupPart);
        _closeButton = e.NameScope.Find<OfficesMapIconButton>(CloseButtonPart);
        _actionButton = e.NameScope.Find<OfficesMapActionButton>(ActionButtonPart);

        if (_cardContent is not null)
        {
            _cardContent.RenderTransform = _swapTranslate;
        }
        if (_avatarGroup is not null)
        {
            _avatarGroup.ItemsSource = _pendingMembers;
        }
        if (_closeButton is not null)
        {
            _closeButton.Click += OnCloseClick;
        }
        if (_actionButton is not null)
        {
            _actionButton.Click += OnActionClick;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsCompactModeProperty)
        {
            PseudoClasses.Set(CompactPseudoClass, IsCompactMode);
        }
        else if (change.Property == ShowLocalTimeProperty)
        {
            PseudoClasses.Set(ShowTimePseudoClass, ShowLocalTime);
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _swapMotion?.Jump(1);
        ApplySwapProgress(1);
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => CloseRequested?.Invoke(this, EventArgs.Empty);

    private void OnActionClick(object? sender, RoutedEventArgs e) => ActionRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>
    /// Short blur-pull crossfade when the card switches from one office to another under full motion.
    /// Code-driven via <see cref="MotionValue{T}"/> because a ControlTheme cannot pulse blur/opacity on property change.
    /// </summary>
    private void PlayContentCrossfade()
    {
        if (_cardContent is null || !ArcMotion.IsFull(this) || TopLevel.GetTopLevel(this) is null)
        {
            _swapMotion?.Jump(1);
            ApplySwapProgress(1);
            return;
        }

        if (_swapMotion is null)
        {
            _swapMotion = new MotionValue<double>(this, 1, MotionVectors.Double);
            _swapMotion.Changed += ApplySwapProgress;
        }
        _swapMotion.Jump(0);
        _ = _swapMotion.AnimateTo(1, MotionSpec.Tween(ArcMotionPresets.Fast, ArcEasings.Enter));
    }

    private void ApplySwapProgress(double p)
    {
        if (_cardContent is null)
        {
            return;
        }
        var clamped = Math.Clamp(p, 0, 1);
        _cardContent.Opacity = 0.45 + 0.55 * clamped;
        _swapTranslate.Y = (1 - clamped) * 4.0;
        _cardContent.Effect = clamped >= 0.99 ? null : ArcBlur.Get((1 - clamped) * 2.5);
    }
}

/// <summary>Circular icon button used to dismiss the floating office card, with lazy focus ring.</summary>
internal sealed class OfficesMapIconButton : BlockButton
{
    protected override ArcDesignTokenKind RingRadius => ArcDesignTokenKind.RadiusPill;
}

/// <summary>Subtle action link button inside the office detail card, with lazy focus ring.</summary>
internal sealed class OfficesMapActionButton : BlockButton
{
    protected override ArcDesignTokenKind RingRadius => ArcDesignTokenKind.RadiusStep8;
}

/// <summary>
/// Accessible interactive button positioned over one office beacon on the map, providing roving keyboard focus,
/// screen-reader description, and Arc's lazy focus ring.
/// </summary>
[TemplatePart(RootPart, typeof(Panel))]
[PseudoClasses(SelectedPseudoClass, OpenPseudoClass)]
internal sealed class OfficesMapMarker : TemplatedControl
{
    public const string RootPart = "PART_Root";
    public const string SelectedPseudoClass = ":selected";
    public const string OpenPseudoClass = ":open";

    private LazyFocusRing? _focusRing;

    static OfficesMapMarker()
    {
        FocusableProperty.OverrideDefaultValue<OfficesMapMarker>(true);
        ClipToBoundsProperty.OverrideDefaultValue<OfficesMapMarker>(false);
        AutomationProperties.ControlTypeOverrideProperty.OverrideDefaultValue<OfficesMapMarker>(AutomationControlType.Button);
    }

    public OfficesMapMarker(int index, OfficeLocation office)
    {
        Index = index;
        Office = office;
        UpdateEnabledState();
    }

    /// <summary>Index in the map's west-to-east visible office list.</summary>
    public int Index { get; set; }

    /// <summary>The office represented by this marker.</summary>
    public OfficeLocation Office { get; }

    /// <summary>Raised on fine-pointer hover enter/exit.</summary>
    public event Action<int, bool>? HoverChanged;

    /// <summary>Raised when the marker receives focus.</summary>
    public event Action<int, NavigationMethod>? Focused;

    /// <summary>Raised when the marker is clicked or tapped.</summary>
    public event Action<int>? Clicked;

    /// <summary>Raised when the marker is invoked via Enter or Space.</summary>
    public event Action<int>? KeyInvoked;

    public void UpdateState(in OfficeClockSnapshot clock, bool isSelected, bool isTabStop, bool showLocalTime)
    {
        UpdateEnabledState();
        IsTabStop = Office.IsEnabled && isTabStop;
        PseudoClasses.Set(SelectedPseudoClass, isSelected);
        PseudoClasses.Set(OpenPseudoClass, clock.IsOpen);

        var openWord = clock.IsOpen ? "open" : "after hours";
        var headcountPart = Office.Headcount > 0 ? $", {Office.Headcount} people" : string.Empty;
        var timePart = showLocalTime && !string.IsNullOrEmpty(clock.FormattedTime) ? $", {clock.FormattedTime}" : string.Empty;
        var countryPart = string.IsNullOrWhiteSpace(Office.Country) ? string.Empty : $", {Office.Country}";
        AutomationProperties.SetName(this, $"{Office.City}{countryPart}{timePart}, {openWord}{headcountPart}");
    }

    private void UpdateEnabledState()
    {
        var enabled = Office.IsEnabled;
        IsEnabled = enabled;
        Focusable = enabled;
        Cursor = enabled ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _focusRing?.Attach(null, null);
        if (e.NameScope.Find<Panel>(RootPart) is { } host)
        {
            _focusRing = new LazyFocusRing(this, ArcDesignTokens.Key(ArcDesignTokenKind.FocusEdgeThickness),
                ArcDesignTokens.Key(ArcDesignTokenKind.RadiusPill));
            _focusRing.Attach(ring =>
            {
                ring.Margin = new Thickness(2);
                host.Children.Add(ring);
            }, ring => host.Children.Remove(ring));
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _focusRing?.Update();
        Focused?.Invoke(Index, e.NavigationMethod);
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _focusRing?.Update();
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        if (Office.IsEnabled && e.Pointer.Type != PointerType.Touch)
        {
            HoverChanged?.Invoke(Index, true);
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        HoverChanged?.Invoke(Index, false);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (Office.IsEnabled && e.InitialPressMouseButton == MouseButton.Left && new Rect(Bounds.Size).Contains(e.GetPosition(this)))
        {
            Clicked?.Invoke(Index);
            e.Handled = true;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && Office.IsEnabled && e.KeyModifiers == KeyModifiers.None && e.Key is Key.Enter or Key.Space)
        {
            KeyInvoked?.Invoke(Index);
            e.Handled = true;
        }
    }
}

/// <summary>
/// Stage layout panel hosting <see cref="OfficesMapCanvas"/>, positioned <see cref="OfficesMapMarker"/> buttons, and
/// the floating gliding <see cref="OfficesMapCard"/> (velocity-preserving spring over <see cref="TranslateTransform"/>).
/// </summary>
internal sealed class OfficesMapStagePanel : Panel
{
    public static readonly StyledProperty<double> AspectRatioProperty =
        AvaloniaProperty.Register<OfficesMapStagePanel, double>(nameof(AspectRatio), 2.15);

    public static readonly StyledProperty<double> MinStageHeightProperty =
        AvaloniaProperty.Register<OfficesMapStagePanel, double>(nameof(MinStageHeight), 240);

    public static readonly StyledProperty<double> CardWidthProperty =
        AvaloniaProperty.Register<OfficesMapStagePanel, double>(nameof(CardWidth), 316);

    private readonly OfficesMapCanvas _canvas = new();
    private readonly OfficesMapCard _floatingCard = new() { IsVisible = false, IsHitTestVisible = false };
    private readonly List<OfficesMapMarker> _markers = new();
    private readonly TranslateTransform _cardTranslate = new();
    private readonly ScaleTransform _cardScale = new(1, 1);
    private readonly TransformGroup _cardTransform = new();

    private MotionValue<Point>? _cardPosition;
    private MotionValue<double>? _cardPresence;
    private bool _cardVisible;
    private bool _cardPlaced;
    private bool _isCompact;
    private int _selectedIndex = -1;
    private int _presenceVersion;
    private Point _targetCardOrigin;
    private Size _lastFloatingCardSize;
    private Size _lastStageSize;

    static OfficesMapStagePanel()
    {
        AffectsMeasure<OfficesMapStagePanel>(AspectRatioProperty, MinStageHeightProperty, CardWidthProperty);
        ClipToBoundsProperty.OverrideDefaultValue<OfficesMapStagePanel>(false);
    }

    public OfficesMapStagePanel()
    {
        _cardTransform.Children.Add(_cardScale);
        _cardTransform.Children.Add(_cardTranslate);
        _floatingCard.RenderTransform = _cardTransform;
        _floatingCard.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
        Children.Add(_canvas);
        Children.Add(_floatingCard);
    }

    public double AspectRatio { get => GetValue(AspectRatioProperty); set => SetValue(AspectRatioProperty, value); }

    public double MinStageHeight { get => GetValue(MinStageHeightProperty); set => SetValue(MinStageHeightProperty, value); }

    public double CardWidth { get => GetValue(CardWidthProperty); set => SetValue(CardWidthProperty, value); }

    /// <summary>The decorative dotted-map canvas.</summary>
    public OfficesMapCanvas Canvas => _canvas;

    /// <summary>The floating desktop detail card.</summary>
    public OfficesMapCard FloatingCard => _floatingCard;

    /// <summary>Accessible marker buttons in west-to-east order.</summary>
    public IReadOnlyList<OfficesMapMarker> Markers => _markers;

    /// <summary>Current visual top-left position of the floating card in stage coordinates (for tests).</summary>
    public Point CurrentCardPosition => new(_cardTranslate.X, _cardTranslate.Y);

    /// <summary>Current target top-left position of the floating card in stage coordinates (for tests).</summary>
    public Point TargetCardPosition => _targetCardOrigin;

    /// <summary>Whether the floating card is currently shown on the desktop stage.</summary>
    public bool IsFloatingCardVisible => _cardVisible && !_isCompact;

    /// <summary>Replaces the marker buttons to match the current visible offices.</summary>
    public void SetMarkers(IReadOnlyList<OfficesMapMarker> markers)
    {
        for (var i = 0; i < _markers.Count; i++)
        {
            Children.Remove(_markers[i]);
        }
        _markers.Clear();

        // Keep markers above the canvas and below the floating detail card.
        var cardIdx = Children.IndexOf(_floatingCard);
        for (var i = 0; i < markers.Count; i++)
        {
            _markers.Add(markers[i]);
            Children.Insert(cardIdx + i, markers[i]);
        }
        InvalidateArrange();
    }

    /// <summary>Updates floating card selection visibility, compact state, and spring target.</summary>
    public void UpdateSelection(int selectedIndex, bool isCompact, bool animateGlide)
    {
        var wasVisible = _cardVisible && !_isCompact;
        var selectionChanged = _selectedIndex != selectedIndex;
        _selectedIndex = selectedIndex;
        _isCompact = isCompact;

        var shouldShow = !isCompact && selectedIndex >= 0 && selectedIndex < _markers.Count;
        if (!shouldShow)
        {
            if (wasVisible)
            {
                HideFloatingCard();
            }
            else
            {
                _cardVisible = false;
                _cardPlaced = false;
                _floatingCard.IsVisible = false;
                _floatingCard.IsHitTestVisible = false;
            }
            return;
        }

        _presenceVersion++;
        _cardVisible = true;
        _floatingCard.IsVisible = true;
        _floatingCard.IsHitTestVisible = true;

        var shouldAnimatePosition = animateGlide && wasVisible && _cardPlaced && selectionChanged;
        if (Bounds.Width > 0 && Bounds.Height > 0)
        {
            _canvas.EnsureProjectedLayout(Bounds.Size);
            PositionFloatingCard(Bounds.Size, animate: shouldAnimatePosition);
        }

        if (!wasVisible)
        {
            ShowFloatingCardEntrance();
        }
        InvalidateArrange();
    }

    /// <summary>
    /// Computes the ideal clamped floating-card rectangle beside <paramref name="anchor"/> inside
    /// <paramref name="stageSize"/> so the card never clips off any edge.
    /// </summary>
    public static Rect ComputeFloatingCardRect(
        Point anchor,
        Size stageSize,
        Size cardSize,
        double margin = 12,
        double clearance = 22)
    {
        var cardW = Math.Min(cardSize.Width, Math.Max(0, stageSize.Width - margin * 2));
        var cardH = Math.Min(cardSize.Height, Math.Max(0, stageSize.Height - margin * 2));

        // Place right of western/central offices and left of eastern offices so the card stays well-framed.
        var placeLeft = anchor.X > stageSize.Width * 0.54;
        var preferredX = placeLeft
            ? anchor.X - clearance - cardW
            : anchor.X + clearance;

        // If the preferred side runs out of room, flip to the other side before clamping.
        if (!placeLeft && preferredX + cardW > stageSize.Width - margin)
        {
            preferredX = anchor.X - clearance - cardW;
        }
        else if (placeLeft && preferredX < margin)
        {
            preferredX = anchor.X + clearance;
        }

        var preferredY = anchor.Y - cardH * 0.45;
        var maxX = Math.Max(margin, stageSize.Width - cardW - margin);
        var maxY = Math.Max(margin, stageSize.Height - cardH - margin);
        var x = Math.Clamp(preferredX, margin, maxX);
        var y = Math.Clamp(preferredY, margin, maxY);
        return new Rect(x, y, cardW, cardH);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 960 : availableSize.Width;
        var ratio = AspectRatio > 0.5 ? AspectRatio : 2.15;
        var idealHeight = Math.Max(MinStageHeight, Math.Min(540, width / ratio));
        var height = double.IsInfinity(availableSize.Height)
            ? idealHeight
            : Math.Min(availableSize.Height, idealHeight);

        var stageSize = new Size(Math.Max(0, width), Math.Max(0, height));
        _canvas.Measure(stageSize);

        var markerEdge = _isCompact ? 28.0 : 32.0;
        var markerSize = new Size(markerEdge, markerEdge);
        for (var i = 0; i < _markers.Count; i++)
        {
            _markers[i].Measure(markerSize);
        }

        var maxCardW = Math.Max(200, Math.Min(CardWidth, stageSize.Width - 24));
        var maxCardH = Math.Max(120, stageSize.Height - 24);
        _floatingCard.Measure(new Size(maxCardW, maxCardH));
        _lastFloatingCardSize = new Size(
            Math.Min(maxCardW, Math.Max(200, _floatingCard.DesiredSize.Width)),
            Math.Min(maxCardH, _floatingCard.DesiredSize.Height));

        return stageSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _canvas.Arrange(new Rect(finalSize));
        _canvas.EnsureProjectedLayout(finalSize);

        var markerEdge = _isCompact ? 28.0 : 32.0;
        var half = markerEdge * 0.5;
        for (var i = 0; i < _markers.Count; i++)
        {
            var pt = _canvas.GetScreenPoint(i);
            _markers[i].Arrange(new Rect(pt.X - half, pt.Y - half, markerEdge, markerEdge));
        }

        var maxCardW = Math.Max(200, Math.Min(CardWidth, finalSize.Width - 24));
        var cardW = Math.Min(maxCardW, Math.Max(200, _floatingCard.DesiredSize.Width));
        var cardH = Math.Min(Math.Max(120, finalSize.Height - 24), _floatingCard.DesiredSize.Height);
        _lastFloatingCardSize = new Size(cardW, cardH);
        _floatingCard.Arrange(new Rect(0, 0, cardW, cardH));

        if (_cardVisible && !_isCompact && _selectedIndex >= 0 && _selectedIndex < _markers.Count)
        {
            var stageResized =
                Math.Abs(_lastStageSize.Width - finalSize.Width) > 0.5 ||
                Math.Abs(_lastStageSize.Height - finalSize.Height) > 0.5;
            PositionFloatingCard(finalSize, animate: _cardPlaced && !stageResized);
        }
        _lastStageSize = finalSize;

        return finalSize;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _cardPosition?.Stop();
        _cardPresence?.Stop();
    }

    private void PositionFloatingCard(Size stageSize, bool animate)
    {
        if ((uint)_selectedIndex >= (uint)_canvas.Entries.Count)
        {
            return;
        }
        var anchor = _canvas.GetScreenPoint(_selectedIndex);
        var cardSize = _lastFloatingCardSize.Width > 0 && _lastFloatingCardSize.Height > 0
            ? _lastFloatingCardSize
            : new Size(Math.Min(CardWidth, Math.Max(200, stageSize.Width - 24)), 220);

        var rect = ComputeFloatingCardRect(anchor, stageSize, cardSize);
        _targetCardOrigin = rect.Position;

        if (!_cardPlaced || !animate || !ArcMotion.IsFull(this) || TopLevel.GetTopLevel(this) is null)
        {
            _cardPlaced = true;
            if (_cardPosition is not null)
            {
                _cardPosition.Jump(_targetCardOrigin);
            }
            else
            {
                ApplyCardPosition(_targetCardOrigin);
            }
            return;
        }

        if (_cardPosition is null)
        {
            _cardPosition = new MotionValue<Point>(this, new Point(_cardTranslate.X, _cardTranslate.Y), MotionVectors.Point);
            _cardPosition.Changed += ApplyCardPosition;
        }
        // Velocity-preserving spring glide from city to city.
        _ = _cardPosition.AnimateTo(_targetCardOrigin, MotionSpec.Spring(ArcSpring.Smooth));
    }

    private void ShowFloatingCardEntrance()
    {
        if (!ArcMotion.IsFull(this) || TopLevel.GetTopLevel(this) is null)
        {
            _cardPresence?.Jump(1);
            ApplyCardPresence(1);
            return;
        }

        if (_cardPresence is null)
        {
            _cardPresence = new MotionValue<double>(this, 0, MotionVectors.Double);
            _cardPresence.Changed += ApplyCardPresence;
        }
        _cardPresence.Jump(0);
        _ = _cardPresence.AnimateTo(1, MotionSpec.Tween(ArcMotionPresets.Fast, ArcEasings.Enter));
    }

    private async void HideFloatingCard()
    {
        _cardVisible = false;
        _floatingCard.IsHitTestVisible = false;
        if (!ArcMotion.IsFull(this) || TopLevel.GetTopLevel(this) is null)
        {
            _cardPlaced = false;
            _floatingCard.IsVisible = false;
            _cardPresence?.Jump(0);
            return;
        }

        var version = ++_presenceVersion;
        if (_cardPresence is null)
        {
            _cardPresence = new MotionValue<double>(this, 1, MotionVectors.Double);
            _cardPresence.Changed += ApplyCardPresence;
        }
        var completed = await _cardPresence.AnimateTo(0, MotionSpec.Tween(ArcMotionPresets.Fast, ArcEasings.Exit));
        if (completed && version == _presenceVersion && !_cardVisible)
        {
            _cardPlaced = false;
            _floatingCard.IsVisible = false;
        }
    }

    private void ApplyCardPosition(Point position)
    {
        _cardTranslate.X = position.X;
        _cardTranslate.Y = position.Y;
    }

    private void ApplyCardPresence(double value)
    {
        var p = Math.Clamp(value, 0.0, 1.0);
        _floatingCard.Opacity = p;
        var scale = 0.95 + 0.05 * p;
        _cardScale.ScaleX = scale;
        _cardScale.ScaleY = scale;
    }
}
