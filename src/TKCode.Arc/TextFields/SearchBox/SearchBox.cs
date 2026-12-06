using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Metadata;
using Avalonia.VisualTree;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// A search input with an anchored custom popup panel that never steals keyboard focus from the text input when opened.
/// Suitable for workspace search, global search, grouped results with custom empty states, recent history, and inline
/// filter controls. Pressing Escape closes the open popup first without clearing <c>Text</c>; pressing Escape again
/// clears the field.
/// </summary>
[PseudoClasses(OpenPseudoClass)]
public class SearchBox : SearchField
{
    /// <summary>Set while <see cref="IsPopupOpen"/> is true.</summary>
    public const string OpenPseudoClass = ":open";

    /// <summary>Custom content displayed inside the anchored popup panel.</summary>
    public static readonly StyledProperty<object?> PopupContentProperty =
        AvaloniaProperty.Register<SearchBox, object?>(nameof(PopupContent));

    /// <summary>Optional data template used to render <see cref="PopupContent"/>.</summary>
    public static readonly StyledProperty<IDataTemplate?> PopupContentTemplateProperty =
        AvaloniaProperty.Register<SearchBox, IDataTemplate?>(nameof(PopupContentTemplate));

    /// <summary>Whether the anchored popup panel is open (two-way).</summary>
    public static readonly StyledProperty<bool> IsPopupOpenProperty =
        AvaloniaProperty.Register<SearchBox, bool>(nameof(IsPopupOpen), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Preferred side of the search field where the popup opens (flips automatically if needed).</summary>
    public static readonly StyledProperty<PopoverPlacement> PopupPlacementProperty =
        AvaloniaProperty.Register<SearchBox, PopoverPlacement>(nameof(PopupPlacement), PopoverPlacement.Bottom);

    /// <summary>Alignment of the popup along the search field edge (default Start).</summary>
    public static readonly StyledProperty<PopoverAlignment> PopupAlignmentProperty =
        AvaloniaProperty.Register<SearchBox, PopoverAlignment>(nameof(PopupAlignment), PopoverAlignment.Start);

    /// <summary>Gap in pixels between the search field and the popup panel (default 6).</summary>
    public static readonly StyledProperty<double> PopupOffsetProperty =
        AvaloniaProperty.Register<SearchBox, double>(nameof(PopupOffset), 6);

    /// <summary>Explicit width of the popup surface (NaN lets content and <see cref="MatchAnchorWidth"/> decide).</summary>
    public static readonly StyledProperty<double> PopupWidthProperty =
        AvaloniaProperty.Register<SearchBox, double>(nameof(PopupWidth), double.NaN);

    /// <summary>Minimum width of the popup surface (NaN uses the field width when <see cref="MatchAnchorWidth"/> is true).</summary>
    public static readonly StyledProperty<double> PopupMinWidthProperty =
        AvaloniaProperty.Register<SearchBox, double>(nameof(PopupMinWidth), double.NaN);

    /// <summary>Maximum width of the popup surface (default unlimited).</summary>
    public static readonly StyledProperty<double> PopupMaxWidthProperty =
        AvaloniaProperty.Register<SearchBox, double>(nameof(PopupMaxWidth), double.PositiveInfinity);

    /// <summary>Maximum height of the popup surface (default unlimited).</summary>
    public static readonly StyledProperty<double> PopupMaxHeightProperty =
        AvaloniaProperty.Register<SearchBox, double>(nameof(PopupMaxHeight), double.PositiveInfinity);

    /// <summary>Inner padding of the popup surface.</summary>
    public static readonly StyledProperty<Thickness> PopupPaddingProperty =
        AvaloniaProperty.Register<SearchBox, Thickness>(nameof(PopupPadding), new Thickness(14));

    /// <summary>When true (default), the popup surface is at least as wide as the search field.</summary>
    public static readonly StyledProperty<bool> MatchAnchorWidthProperty =
        AvaloniaProperty.Register<SearchBox, bool>(nameof(MatchAnchorWidth), true);

    /// <summary>Whether the popup draws the floating shadow (default true).</summary>
    public static readonly StyledProperty<bool> HasPopupShadowProperty =
        AvaloniaProperty.Register<SearchBox, bool>(nameof(HasPopupShadow), true);

    /// <summary>When true, focusing or clicking the search field opens the popup automatically (default false).</summary>
    public static readonly StyledProperty<bool> OpenOnFocusProperty =
        AvaloniaProperty.Register<SearchBox, bool>(nameof(OpenOnFocus));

    /// <summary>When true, typing non-empty text opens the popup automatically (default false).</summary>
    public static readonly StyledProperty<bool> OpenOnInputProperty =
        AvaloniaProperty.Register<SearchBox, bool>(nameof(OpenOnInput));

    /// <summary>When true (default), pressing outside the search field and popup closes the popup.</summary>
    public static readonly StyledProperty<bool> CloseOnOutsidePressProperty =
        AvaloniaProperty.Register<SearchBox, bool>(nameof(CloseOnOutsidePress), true);

    /// <summary>When true (default), pressing Escape closes the popup without clearing <c>Text</c>.</summary>
    public static readonly StyledProperty<bool> CloseOnEscapeProperty =
        AvaloniaProperty.Register<SearchBox, bool>(nameof(CloseOnEscape), true);

    /// <inheritdoc cref="PopupContentProperty"/>
    [Content]
    public object? PopupContent
    {
        get => GetValue(PopupContentProperty);
        set => SetValue(PopupContentProperty, value);
    }

    /// <inheritdoc cref="PopupContentTemplateProperty"/>
    public IDataTemplate? PopupContentTemplate
    {
        get => GetValue(PopupContentTemplateProperty);
        set => SetValue(PopupContentTemplateProperty, value);
    }

    /// <inheritdoc cref="IsPopupOpenProperty"/>
    public bool IsPopupOpen
    {
        get => GetValue(IsPopupOpenProperty);
        set => SetValue(IsPopupOpenProperty, value);
    }

    /// <inheritdoc cref="PopupPlacementProperty"/>
    public PopoverPlacement PopupPlacement
    {
        get => GetValue(PopupPlacementProperty);
        set => SetValue(PopupPlacementProperty, value);
    }

    /// <inheritdoc cref="PopupAlignmentProperty"/>
    public PopoverAlignment PopupAlignment
    {
        get => GetValue(PopupAlignmentProperty);
        set => SetValue(PopupAlignmentProperty, value);
    }

    /// <inheritdoc cref="PopupOffsetProperty"/>
    public double PopupOffset
    {
        get => GetValue(PopupOffsetProperty);
        set => SetValue(PopupOffsetProperty, value);
    }

    /// <inheritdoc cref="PopupWidthProperty"/>
    public double PopupWidth
    {
        get => GetValue(PopupWidthProperty);
        set => SetValue(PopupWidthProperty, value);
    }

    /// <inheritdoc cref="PopupMinWidthProperty"/>
    public double PopupMinWidth
    {
        get => GetValue(PopupMinWidthProperty);
        set => SetValue(PopupMinWidthProperty, value);
    }

    /// <inheritdoc cref="PopupMaxWidthProperty"/>
    public double PopupMaxWidth
    {
        get => GetValue(PopupMaxWidthProperty);
        set => SetValue(PopupMaxWidthProperty, value);
    }

    /// <inheritdoc cref="PopupMaxHeightProperty"/>
    public double PopupMaxHeight
    {
        get => GetValue(PopupMaxHeightProperty);
        set => SetValue(PopupMaxHeightProperty, value);
    }

    /// <inheritdoc cref="PopupPaddingProperty"/>
    public Thickness PopupPadding
    {
        get => GetValue(PopupPaddingProperty);
        set => SetValue(PopupPaddingProperty, value);
    }

    /// <inheritdoc cref="MatchAnchorWidthProperty"/>
    public bool MatchAnchorWidth
    {
        get => GetValue(MatchAnchorWidthProperty);
        set => SetValue(MatchAnchorWidthProperty, value);
    }

    /// <inheritdoc cref="HasPopupShadowProperty"/>
    public bool HasPopupShadow
    {
        get => GetValue(HasPopupShadowProperty);
        set => SetValue(HasPopupShadowProperty, value);
    }

    /// <inheritdoc cref="OpenOnFocusProperty"/>
    public bool OpenOnFocus
    {
        get => GetValue(OpenOnFocusProperty);
        set => SetValue(OpenOnFocusProperty, value);
    }

    /// <inheritdoc cref="OpenOnInputProperty"/>
    public bool OpenOnInput
    {
        get => GetValue(OpenOnInputProperty);
        set => SetValue(OpenOnInputProperty, value);
    }

    /// <inheritdoc cref="CloseOnOutsidePressProperty"/>
    public bool CloseOnOutsidePress
    {
        get => GetValue(CloseOnOutsidePressProperty);
        set => SetValue(CloseOnOutsidePressProperty, value);
    }

    /// <inheritdoc cref="CloseOnEscapeProperty"/>
    public bool CloseOnEscape
    {
        get => GetValue(CloseOnEscapeProperty);
        set => SetValue(CloseOnEscapeProperty, value);
    }

    /// <summary>Raised when the popup panel opens.</summary>
    public event EventHandler? PopupOpened;

    /// <summary>Raised when the popup panel closes (the exit animation may still be playing).</summary>
    public event EventHandler<OverlayClosedEventArgs>? PopupClosed;

    /// <summary>The floating surface hosting <see cref="PopupContent"/> (created on first open).</summary>
    public PopoverSurface? Surface => _surface;

    /// <summary>The underlying popup hosting <see cref="Surface"/> (created on first open).</summary>
    public ArcPopup? Popup => _presence?.Popup;

    private Control? _frame;
    private OverlayAnchoredPresence? _presence;
    private PopoverSurface? _surface;
    private bool _pendingOpen;
    private DismissReason _pendingReason = DismissReason.Programmatic;

    protected override Type StyleKeyOverride => typeof(SearchBox);

    /// <summary>Opens the anchored popup panel without stealing keyboard focus from the search input.</summary>
    public void OpenPopup() => SetCurrentValue(IsPopupOpenProperty, true);

    /// <summary>Closes the anchored popup panel.</summary>
    public void ClosePopup() => ClosePopup(DismissReason.Programmatic);

    private void ClosePopup(DismissReason reason)
    {
        if (!IsPopupOpen)
        {
            return;
        }
        _pendingReason = reason;
        SetCurrentValue(IsPopupOpenProperty, false);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        if (_frame is not null)
        {
            _frame.SizeChanged -= OnAnchorSizeChanged;
        }
        base.OnApplyTemplate(e);
        _frame = e.NameScope.Find<Control>("PART_Frame");
        if (_frame is not null)
        {
            _frame.SizeChanged += OnAnchorSizeChanged;
        }
        SyncSurfaceSizing();
        if (IsPopupOpen)
        {
            OpenPopupCore();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_pendingOpen && IsPopupOpen)
        {
            OpenPopupCore();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (IsPopupOpen)
        {
            ClosePopup(DismissReason.Programmatic);
            _presence?.Hide(immediate: true);
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        if (OpenOnFocus && IsEffectivelyEnabled && !IsReadOnly && !IsPopupOpen)
        {
            OpenPopup();
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (OpenOnFocus && IsEffectivelyEnabled && !IsReadOnly && !IsPopupOpen &&
            e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            OpenPopup();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && IsPopupOpen && CloseOnEscape)
        {
            ClosePopup(DismissReason.Escape);
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PopupContentProperty)
        {
            if (change.OldValue is ILogical oldLogical)
            {
                LogicalChildren.Remove(oldLogical);
            }
            if (change.NewValue is ILogical newLogical && !LogicalChildren.Contains(newLogical))
            {
                LogicalChildren.Add(newLogical);
            }
        }
        else if (change.Property == IsPopupOpenProperty)
        {
            var open = change.GetNewValue<bool>();
            PseudoClasses.Set(OpenPseudoClass, open);
            AutomationProperties.SetItemStatus(this, open ? "Expanded" : "Collapsed");
            if (open)
            {
                OpenPopupCore();
            }
            else
            {
                ClosePopupCore();
            }
        }
        else if (change.Property == TextProperty)
        {
            if (OpenOnInput && IsFocused && IsEffectivelyEnabled && !IsReadOnly && !string.IsNullOrEmpty(Text) && !IsPopupOpen)
            {
                OpenPopup();
            }
        }
        else if (change.Property == HasPopupShadowProperty)
        {
            ApplyShadow();
        }
        else if (change.Property == PopupWidthProperty || change.Property == PopupMinWidthProperty ||
                 change.Property == PopupMaxWidthProperty || change.Property == PopupMaxHeightProperty ||
                 change.Property == PopupPaddingProperty || change.Property == MatchAnchorWidthProperty ||
                 change.Property == BoundsProperty)
        {
            SyncSurfaceSizing();
        }
        else if (IsPopupOpen && (change.Property == PopupPlacementProperty || change.Property == PopupAlignmentProperty ||
                                 change.Property == PopupOffsetProperty))
        {
            ShowPresence();
        }
        else if (change.Property == IsEffectivelyEnabledProperty && !IsEffectivelyEnabled && IsPopupOpen)
        {
            ClosePopup(DismissReason.Programmatic);
        }
    }

    private Control AnchorElement => _frame ?? this;

    private void EnsurePresence()
    {
        if (_presence is not null)
        {
            return;
        }
        _surface = new PopoverSurface
        {
            Focusable = false
        };
        _surface.Bind(ContentControl.ContentProperty, this.GetObservable(PopupContentProperty));
        _surface.Bind(ContentControl.ContentTemplateProperty, this.GetObservable(PopupContentTemplateProperty));
        _presence = new OverlayAnchoredPresence(_surface, OverlayAnchoredMotion.Popover);
        ApplyShadow();
        SyncSurfaceSizing();
        LogicalChildren.Add(_presence.Popup);
        _presence.OutsidePressed += (_, _) =>
        {
            if (CloseOnOutsidePress)
            {
                ClosePopup(DismissReason.PressOutside);
            }
        };
        _presence.EscapePressed += (_, e) =>
        {
            if (CloseOnEscape)
            {
                e.Handled = true;
                ClosePopup(DismissReason.Escape);
            }
        };
    }

    private void ApplyShadow()
    {
        if (_presence is not { } presence)
        {
            return;
        }
        if (HasPopupShadow)
        {
            presence.Popup.ClearValue(ArcPopup.PopupRootShadowProperty);
            presence.Popup.ClearValue(ArcPopup.OverlayHostShadowProperty);
        }
        else
        {
            presence.Popup.PopupRootShadow = default;
            presence.Popup.OverlayHostShadow = default;
        }
    }

    private void OnAnchorSizeChanged(object? sender, SizeChangedEventArgs e) => SyncSurfaceSizing();

    private void SyncSurfaceSizing()
    {
        if (_surface is null)
        {
            return;
        }
        _surface.Width = PopupWidth;
        _surface.MaxWidth = PopupMaxWidth;
        _surface.MaxHeight = PopupMaxHeight;
        _surface.Padding = PopupPadding;
        if (!double.IsNaN(PopupMinWidth))
        {
            _surface.MinWidth = PopupMinWidth;
        }
        else if (MatchAnchorWidth)
        {
            var width = AnchorElement.Bounds.Width;
            if (width > 0)
            {
                _surface.MinWidth = width;
            }
            else
            {
                _surface.ClearValue(MinWidthProperty);
            }
        }
        else
        {
            _surface.ClearValue(MinWidthProperty);
        }
    }

    private void OpenPopupCore()
    {
        var anchor = AnchorElement;
        if (TopLevel.GetTopLevel(anchor) is null)
        {
            _pendingOpen = true;
            return;
        }
        _pendingOpen = false;
        EnsurePresence();
        SyncSurfaceSizing();
        _pendingReason = DismissReason.Programmatic;
        ShowPresence();
        // Deliberately leave keyboard focus on the search input so typing continues uninterrupted.
        PopupOpened?.Invoke(this, EventArgs.Empty);
    }

    private void ShowPresence()
    {
        if (_presence is null)
        {
            return;
        }
        _presence.Show(AnchorElement, ToSide(PopupPlacement), (OverlayAnchorAlign)(int)PopupAlignment, PopupOffset);
    }

    private static OverlayAnchorSide ToSide(PopoverPlacement placement) => placement switch
    {
        PopoverPlacement.Top => OverlayAnchorSide.Top,
        PopoverPlacement.Left => OverlayAnchorSide.Left,
        PopoverPlacement.Right => OverlayAnchorSide.Right,
        _ => OverlayAnchorSide.Bottom
    };

    private void ClosePopupCore()
    {
        _pendingOpen = false;
        var reason = _pendingReason;
        _pendingReason = DismissReason.Programmatic;
        var focusInside = _surface is not null &&
                          TopLevel.GetTopLevel(_surface)?.FocusManager?.GetFocusedElement() is Visual focused &&
                          (ReferenceEquals(focused, _surface) || _surface.IsLogicalAncestorOf(focused) || _surface.IsVisualAncestorOf(focused));
        if (focusInside)
        {
            Focus(reason == DismissReason.Escape ? NavigationMethod.Tab : NavigationMethod.Unspecified);
        }
        _presence?.Hide();
        PopupClosed?.Invoke(this, new OverlayClosedEventArgs(reason, null));
    }
}
