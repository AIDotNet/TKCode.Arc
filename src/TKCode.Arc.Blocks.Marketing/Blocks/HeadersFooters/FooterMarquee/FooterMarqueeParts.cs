using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Primitives;
using AvaloniaButton = Avalonia.Controls.Button;

namespace TKCode.Arc;

/// <summary>One titled column of links inside a <see cref="FooterMarquee"/>.</summary>
[TemplatePart(LinksPart, typeof(StackPanel))]
internal sealed class FooterMarqueeColumnView : TemplatedControl
{
    public const string LinksPart = "PART_Links";

    public static readonly StyledProperty<FooterMarqueeColumn?> ColumnProperty =
        AvaloniaProperty.Register<FooterMarqueeColumnView, FooterMarqueeColumn?>(nameof(Column));

    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<FooterMarqueeColumnView, string?>(nameof(Title));

    private StackPanel? _links;

    static FooterMarqueeColumnView()
    {
        FocusableProperty.OverrideDefaultValue<FooterMarqueeColumnView>(false);
    }

    public FooterMarqueeColumn? Column
    {
        get => GetValue(ColumnProperty);
        set => SetValue(ColumnProperty, value);
    }

    public string? Title
    {
        get => GetValue(TitleProperty);
        private set => SetValue(TitleProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(FooterMarqueeColumnView);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ColumnProperty)
        {
            var column = change.GetNewValue<FooterMarqueeColumn?>();
            Title = column?.Title;
            IsEnabled = column?.IsEnabled ?? true;
            PopulateLinks();
        }
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _links = e.NameScope.Find<StackPanel>(LinksPart);
        PopulateLinks();
    }

    private void PopulateLinks()
    {
        if (_links is null)
        {
            return;
        }
        _links.Children.Clear();
        AutomationProperties.SetControlTypeOverride(_links, AutomationControlType.List);
        AutomationProperties.SetName(_links, Title ?? string.Empty);
        if (Column is { } column)
        {
            foreach (var link in column.Links)
            {
                _links.Children.Add(new FooterMarqueeLinkButton
                {
                    Link = link,
                    Column = column,
                    Kind = FooterMarqueeLinkKind.Column
                });
            }
        }
    }
}

/// <summary>Interactive footer link button supporting inline badges, external arrow glyph, and keyboard focus ring.</summary>
[PseudoClasses(HoverPseudoClass)]
internal sealed class FooterMarqueeLinkButton : AvaloniaButton
{
    public const string HoverPseudoClass = ":hover";

    public static readonly StyledProperty<FooterMarqueeLink?> LinkProperty =
        AvaloniaProperty.Register<FooterMarqueeLinkButton, FooterMarqueeLink?>(nameof(Link));

    public static readonly StyledProperty<FooterMarqueeColumn?> ColumnProperty =
        AvaloniaProperty.Register<FooterMarqueeLinkButton, FooterMarqueeColumn?>(nameof(Column));

    public static readonly StyledProperty<FooterMarqueeLinkKind> KindProperty =
        AvaloniaProperty.Register<FooterMarqueeLinkButton, FooterMarqueeLinkKind>(nameof(Kind), FooterMarqueeLinkKind.Column);

    public static readonly DirectProperty<FooterMarqueeLinkButton, string> LabelProperty =
        AvaloniaProperty.RegisterDirect<FooterMarqueeLinkButton, string>(nameof(Label), o => o.Label);

    public static readonly DirectProperty<FooterMarqueeLinkButton, string?> BadgeProperty =
        AvaloniaProperty.RegisterDirect<FooterMarqueeLinkButton, string?>(nameof(Badge), o => o.Badge);

    public static readonly DirectProperty<FooterMarqueeLinkButton, bool> HasBadgeProperty =
        AvaloniaProperty.RegisterDirect<FooterMarqueeLinkButton, bool>(nameof(HasBadge), o => o.HasBadge);

    public static readonly DirectProperty<FooterMarqueeLinkButton, bool> IsExternalProperty =
        AvaloniaProperty.RegisterDirect<FooterMarqueeLinkButton, bool>(nameof(IsExternal), o => o.IsExternal);

    private string _label = string.Empty;
    private string? _badge;
    private bool _hasBadge;
    private bool _isExternal;
    private FooterMarqueeLink? _watched;
    private LazyFocusRing? _focusRing;

    public FooterMarqueeLink? Link { get => GetValue(LinkProperty); set => SetValue(LinkProperty, value); }

    public FooterMarqueeColumn? Column { get => GetValue(ColumnProperty); set => SetValue(ColumnProperty, value); }

    public FooterMarqueeLinkKind Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }

    public string Label { get => _label; private set => SetAndRaise(LabelProperty, ref _label, value); }

    public string? Badge { get => _badge; private set => SetAndRaise(BadgeProperty, ref _badge, value); }

    public bool HasBadge { get => _hasBadge; private set => SetAndRaise(HasBadgeProperty, ref _hasBadge, value); }

    public bool IsExternal { get => _isExternal; private set => SetAndRaise(IsExternalProperty, ref _isExternal, value); }

    protected override Type StyleKeyOverride => typeof(FooterMarqueeLinkButton);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _focusRing ??= new LazyFocusRing(
            this,
            FooterMarqueeTokens.Key(FooterMarqueeTokenKind.FocusRingMargin),
            ArcDesignTokens.Key(ArcDesignTokenKind.RadiusStep6));
        _focusRing.Attach(VisualChildren.Count > 0 ? VisualChildren[0] as Panel : null);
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
        if (change.Property == LinkProperty)
        {
            Watch(change.GetNewValue<FooterMarqueeLink?>());
        }
        else if (change.Property == ColumnProperty)
        {
            Sync(Link);
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Watch(Link);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Unwatch();
        PseudoClasses.Set(HoverPseudoClass, false);
    }

    private void Watch(FooterMarqueeLink? link)
    {
        Unwatch();
        Sync(link);
        if (link is not null && this.IsAttachedToVisualTree())
        {
            link.PropertyChanged += OnLinkChanged;
            _watched = link;
        }
    }

    private void Unwatch()
    {
        if (_watched is not null)
        {
            _watched.PropertyChanged -= OnLinkChanged;
            _watched = null;
        }
    }

    private void OnLinkChanged(object? sender, AvaloniaPropertyChangedEventArgs e) => Sync(Link);

    private void Sync(FooterMarqueeLink? link)
    {
        Label = link?.Label ?? string.Empty;
        Badge = link?.Badge;
        HasBadge = !string.IsNullOrWhiteSpace(Badge);
        IsExternal = link?.IsExternal == true;
        IsVisible = link?.IsVisible ?? false;
        IsEnabled = (link?.IsEnabled ?? false) && (Column?.IsEnabled ?? true);
        var accessibleName = HasBadge ? $"{Label}, {Badge}" : Label;
        AutomationProperties.SetName(this, accessibleName);
    }

    protected override void OnClick()
    {
        base.OnClick();
        if (Link is { } link && this.FindAncestorOfType<FooterMarquee>() is { } footer)
        {
            footer.RaiseLinkInvoked(link, Column, Kind);
        }
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        PseudoClasses.Set(HoverPseudoClass, e.Pointer.Type != PointerType.Touch);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        PseudoClasses.Set(HoverPseudoClass, false);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new LinkPeer(this);

    private sealed class LinkPeer(FooterMarqueeLinkButton owner) : ButtonAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() =>
            string.IsNullOrEmpty(((FooterMarqueeLinkButton)Owner).Link?.Href)
                ? AutomationControlType.Button
                : AutomationControlType.Hyperlink;
    }
}

/// <summary>Accessible Pause/Play motion toggle button exposing <see cref="IToggleProvider"/> (aria-pressed).</summary>
[PseudoClasses(HoverPseudoClass, PressedStatePseudoClass)]
internal sealed class FooterMarqueePauseButton : AvaloniaButton
{
    public const string HoverPseudoClass = ":hover";
    public const string PressedStatePseudoClass = ":checked";

    public static readonly StyledProperty<bool> IsPausedProperty =
        AvaloniaProperty.Register<FooterMarqueePauseButton, bool>(nameof(IsPaused));

    public static readonly StyledProperty<string> LabelProperty =
        AvaloniaProperty.Register<FooterMarqueePauseButton, string>(nameof(Label), "Pause");

    public static readonly StyledProperty<Geometry?> GlyphProperty =
        AvaloniaProperty.Register<FooterMarqueePauseButton, Geometry?>(nameof(Glyph));

    private LazyFocusRing? _focusRing;

    public bool IsPaused
    {
        get => GetValue(IsPausedProperty);
        set => SetValue(IsPausedProperty, value);
    }

    public string Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public Geometry? Glyph
    {
        get => GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(FooterMarqueePauseButton);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _focusRing ??= new LazyFocusRing(
            this,
            FooterMarqueeTokens.Key(FooterMarqueeTokenKind.FocusRingMargin),
            ArcDesignTokens.Key(ArcDesignTokenKind.RadiusPill));
        _focusRing.Attach(VisualChildren.Count > 0 ? VisualChildren[0] as Panel : null);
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
        if (change.Property == IsPausedProperty)
        {
            var paused = change.GetNewValue<bool>();
            PseudoClasses.Set(PressedStatePseudoClass, paused);
            if (ControlAutomationPeer.FromElement(this) is { } peer)
            {
                var oldState = change.GetOldValue<bool>() ? ToggleState.On : ToggleState.Off;
                var newState = paused ? ToggleState.On : ToggleState.Off;
                peer.RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty, oldState, newState);
            }
        }
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        PseudoClasses.Set(HoverPseudoClass, e.Pointer.Type != PointerType.Touch);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        PseudoClasses.Set(HoverPseudoClass, false);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        PseudoClasses.Set(HoverPseudoClass, false);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new PauseTogglePeer(this);

    private sealed class PauseTogglePeer(FooterMarqueePauseButton owner) : ButtonAutomationPeer(owner), IToggleProvider
    {
        public ToggleState ToggleState => ((FooterMarqueePauseButton)Owner).IsPaused ? ToggleState.On : ToggleState.Off;

        public void Toggle() => Invoke();
    }
}

/// <summary>Quiet Back to top button in the footer utility bar with an upward arrow that nudges on hover.</summary>
[PseudoClasses(HoverPseudoClass)]
internal sealed class FooterMarqueeBackToTopButton : AvaloniaButton
{
    public const string HoverPseudoClass = ":hover";

    public static readonly StyledProperty<string> LabelProperty =
        AvaloniaProperty.Register<FooterMarqueeBackToTopButton, string>(nameof(Label), "Back to top");

    private LazyFocusRing? _focusRing;

    public string Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(FooterMarqueeBackToTopButton);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _focusRing ??= new LazyFocusRing(
            this,
            FooterMarqueeTokens.Key(FooterMarqueeTokenKind.FocusRingMargin),
            ArcDesignTokens.Key(ArcDesignTokenKind.RadiusPill));
        _focusRing.Attach(VisualChildren.Count > 0 ? VisualChildren[0] as Panel : null);
        AutomationProperties.SetName(this, Label);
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
        if (change.Property == LabelProperty)
        {
            AutomationProperties.SetName(this, Label);
        }
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        PseudoClasses.Set(HoverPseudoClass, e.Pointer.Type != PointerType.Touch);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        PseudoClasses.Set(HoverPseudoClass, false);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        PseudoClasses.Set(HoverPseudoClass, false);
    }
}

/// <summary>Equal-width responsive link column grid (up to 4 columns wide, 2 columns narrow).</summary>
internal sealed class FooterMarqueeColumnGrid : Panel
{
    public static readonly StyledProperty<int> ColumnsProperty =
        AvaloniaProperty.Register<FooterMarqueeColumnGrid, int>(nameof(Columns), 4);

    public static readonly StyledProperty<double> ColumnGapProperty =
        AvaloniaProperty.Register<FooterMarqueeColumnGrid, double>(nameof(ColumnGap), 24);

    public static readonly StyledProperty<double> RowGapProperty =
        AvaloniaProperty.Register<FooterMarqueeColumnGrid, double>(nameof(RowGap), 24);

    private double[] _rowHeights = [];

    static FooterMarqueeColumnGrid()
    {
        AffectsMeasure<FooterMarqueeColumnGrid>(ColumnsProperty, ColumnGapProperty, RowGapProperty);
    }

    public int Columns { get => GetValue(ColumnsProperty); set => SetValue(ColumnsProperty, value); }

    public double ColumnGap { get => GetValue(ColumnGapProperty); set => SetValue(ColumnGapProperty, value); }

    public double RowGap { get => GetValue(RowGapProperty); set => SetValue(RowGapProperty, value); }

    private double CellWidth(double width)
    {
        var columns = Math.Max(1, Columns);
        return double.IsInfinity(width) ? double.PositiveInfinity : Math.Max(0, (width - ColumnGap * (columns - 1)) / columns);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var columns = Math.Max(1, Columns);
        var cell = CellWidth(availableSize.Width);
        var rows = (Children.Count + columns - 1) / columns;
        _rowHeights = new double[rows];
        var widest = 0.0;
        for (var i = 0; i < Children.Count; i++)
        {
            Children[i].Measure(new Size(cell, double.PositiveInfinity));
            _rowHeights[i / columns] = Math.Max(_rowHeights[i / columns], Children[i].DesiredSize.Height);
            widest = Math.Max(widest, Children[i].DesiredSize.Width);
        }
        var height = 0.0;
        for (var r = 0; r < _rowHeights.Length; r++)
        {
            height += _rowHeights[r];
        }
        height += Math.Max(0, rows - 1) * RowGap;
        var width = double.IsInfinity(availableSize.Width) ? widest * columns + ColumnGap * (columns - 1) : availableSize.Width;
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var columns = Math.Max(1, Columns);
        var cell = CellWidth(finalSize.Width);
        var y = 0.0;
        for (var i = 0; i < Children.Count; i++)
        {
            var row = i / columns;
            if (i > 0 && i % columns == 0)
            {
                y += _rowHeights[row - 1] + RowGap;
            }
            Children[i].Arrange(new Rect((i % columns) * (cell + ColumnGap), y, cell, _rowHeights[row]));
        }
        return finalSize;
    }
}

/// <summary>
/// Responsive split row for the bottom legal and utility bar: aligns start and end groups on a single line while they
/// fit with <see cref="MinimumGap"/>, and stacks them cleanly on narrow viewports.
/// </summary>
internal sealed class FooterMarqueeSplitRow : Panel
{
    public static readonly StyledProperty<double> MinimumGapProperty =
        AvaloniaProperty.Register<FooterMarqueeSplitRow, double>(nameof(MinimumGap), 24);

    public static readonly StyledProperty<double> LineGapProperty =
        AvaloniaProperty.Register<FooterMarqueeSplitRow, double>(nameof(LineGap), 12);

    public static readonly StyledProperty<bool> IsStackedProperty =
        AvaloniaProperty.Register<FooterMarqueeSplitRow, bool>(nameof(IsStacked));

    private bool _single;

    static FooterMarqueeSplitRow()
    {
        AffectsMeasure<FooterMarqueeSplitRow>(MinimumGapProperty, LineGapProperty, IsStackedProperty);
    }

    public double MinimumGap { get => GetValue(MinimumGapProperty); set => SetValue(MinimumGapProperty, value); }

    public double LineGap { get => GetValue(LineGapProperty); set => SetValue(LineGapProperty, value); }

    public bool IsStacked { get => GetValue(IsStackedProperty); set => SetValue(IsStackedProperty, value); }

    internal bool IsSingleLine => _single;

    protected override Size MeasureOverride(Size availableSize)
    {
        var visible = new List<Control>(Children.Count);
        foreach (var child in Children)
        {
            if (child.IsVisible)
            {
                visible.Add(child);
            }
        }
        var natural = 0.0;
        foreach (var child in visible)
        {
            child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            natural += child.DesiredSize.Width;
        }
        natural += Math.Max(0, visible.Count - 1) * MinimumGap;
        _single = !IsStacked && natural <= availableSize.Width + 0.01;
        var width = 0.0;
        var height = 0.0;
        if (_single)
        {
            foreach (var child in visible)
            {
                height = Math.Max(height, child.DesiredSize.Height);
            }
            return new Size(double.IsInfinity(availableSize.Width) ? natural : availableSize.Width, height);
        }
        for (var i = 0; i < visible.Count; i++)
        {
            visible[i].Measure(new Size(availableSize.Width, availableSize.Height));
            width = Math.Max(width, visible[i].DesiredSize.Width);
            height += visible[i].DesiredSize.Height + (i > 0 ? LineGap : 0);
        }
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var visible = new List<Control>(Children.Count);
        foreach (var child in Children)
        {
            if (child.IsVisible)
            {
                visible.Add(child);
            }
        }
        if (_single)
        {
            for (var i = 0; i < visible.Count; i++)
            {
                var size = visible[i].DesiredSize;
                var x = i == 0
                    ? 0
                    : i == visible.Count - 1
                        ? finalSize.Width - size.Width
                        : (finalSize.Width - size.Width) / 2;
                visible[i].Arrange(new Rect(x, (finalSize.Height - size.Height) / 2, size.Width, size.Height));
            }
            return finalSize;
        }
        var y = 0.0;
        foreach (var child in visible)
        {
            child.Arrange(new Rect(0, y, Math.Min(child.DesiredSize.Width, finalSize.Width), child.DesiredSize.Height));
            y += child.DesiredSize.Height + LineGap;
        }
        return finalSize;
    }
}
