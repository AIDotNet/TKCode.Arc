using Avalonia;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>
/// One customer brand displayed in a <see cref="LogoField"/> wall: its visual mark, brand color,
/// and optional case study details (headline metric, quote, author, summary and link).
/// </summary>
public class LogoFieldItem : AvaloniaObject
{
    /// <summary>Stable identifier for this brand.</summary>
    public static readonly StyledProperty<string> IdProperty =
        AvaloniaProperty.Register<LogoFieldItem, string>(nameof(Id), string.Empty);

    /// <summary>Visible brand or company name.</summary>
    public static readonly StyledProperty<string> NameProperty =
        AvaloniaProperty.Register<LogoFieldItem, string>(nameof(Name), string.Empty);

    /// <summary>
    /// Brand accent color used for the geometric mark and hover highlight when
    /// <see cref="LogoField.ShowBrandColors"/> is <see langword="true"/>. Leave transparent to follow the theme ink.
    /// </summary>
    public static readonly StyledProperty<Color> BrandColorProperty =
        AvaloniaProperty.Register<LogoFieldItem, Color>(nameof(BrandColor), Colors.Transparent);

    /// <summary>SVG path data describing the geometric brand emblem, scaled cleanly to fit the mark box.</summary>
    public static readonly StyledProperty<string?> IconPathProperty =
        AvaloniaProperty.Register<LogoFieldItem, string?>(nameof(IconPath));

    /// <summary>Headline result figure shown in the case study card (for example <c>"3.4×"</c> or <c>"-64%"</c>).</summary>
    public static readonly StyledProperty<string?> MetricValueProperty =
        AvaloniaProperty.Register<LogoFieldItem, string?>(nameof(MetricValue));

    /// <summary>Short caption describing <see cref="MetricValue"/> (for example <c>"faster release cadence"</c>).</summary>
    public static readonly StyledProperty<string?> MetricLabelProperty =
        AvaloniaProperty.Register<LogoFieldItem, string?>(nameof(MetricLabel));

    /// <summary>Customer testimonial shown in the case study card, without surrounding quotation marks.</summary>
    public static readonly StyledProperty<string?> QuoteProperty =
        AvaloniaProperty.Register<LogoFieldItem, string?>(nameof(Quote));

    /// <summary>Name of the customer spokesperson credited for <see cref="Quote"/>.</summary>
    public static readonly StyledProperty<string?> AuthorNameProperty =
        AvaloniaProperty.Register<LogoFieldItem, string?>(nameof(AuthorName));

    /// <summary>Title or role of <see cref="AuthorName"/>.</summary>
    public static readonly StyledProperty<string?> AuthorRoleProperty =
        AvaloniaProperty.Register<LogoFieldItem, string?>(nameof(AuthorRole));

    /// <summary>Brief case study overview shown beneath the quote.</summary>
    public static readonly StyledProperty<string?> SummaryProperty =
        AvaloniaProperty.Register<LogoFieldItem, string?>(nameof(Summary));

    /// <summary>Optional URL to the full customer story.</summary>
    public static readonly StyledProperty<string?> UrlProperty =
        AvaloniaProperty.Register<LogoFieldItem, string?>(nameof(Url));

    /// <summary>Whether the tile can be focused and activated (default <see langword="true"/>).</summary>
    public static readonly StyledProperty<bool> IsEnabledProperty =
        AvaloniaProperty.Register<LogoFieldItem, bool>(nameof(IsEnabled), true);

    /// <summary>Whether the tile is shown in the grid (default <see langword="true"/>).</summary>
    public static readonly StyledProperty<bool> IsVisibleProperty =
        AvaloniaProperty.Register<LogoFieldItem, bool>(nameof(IsVisible), true);

    /// <inheritdoc cref="IdProperty"/>
    public string Id
    {
        get => GetValue(IdProperty);
        set => SetValue(IdProperty, value);
    }

    /// <inheritdoc cref="NameProperty"/>
    public string Name
    {
        get => GetValue(NameProperty);
        set => SetValue(NameProperty, value);
    }

    /// <inheritdoc cref="BrandColorProperty"/>
    public Color BrandColor
    {
        get => GetValue(BrandColorProperty);
        set => SetValue(BrandColorProperty, value);
    }

    /// <inheritdoc cref="IconPathProperty"/>
    public string? IconPath
    {
        get => GetValue(IconPathProperty);
        set => SetValue(IconPathProperty, value);
    }

    /// <inheritdoc cref="MetricValueProperty"/>
    public string? MetricValue
    {
        get => GetValue(MetricValueProperty);
        set => SetValue(MetricValueProperty, value);
    }

    /// <inheritdoc cref="MetricLabelProperty"/>
    public string? MetricLabel
    {
        get => GetValue(MetricLabelProperty);
        set => SetValue(MetricLabelProperty, value);
    }

    /// <inheritdoc cref="QuoteProperty"/>
    public string? Quote
    {
        get => GetValue(QuoteProperty);
        set => SetValue(QuoteProperty, value);
    }

    /// <inheritdoc cref="AuthorNameProperty"/>
    public string? AuthorName
    {
        get => GetValue(AuthorNameProperty);
        set => SetValue(AuthorNameProperty, value);
    }

    /// <inheritdoc cref="AuthorRoleProperty"/>
    public string? AuthorRole
    {
        get => GetValue(AuthorRoleProperty);
        set => SetValue(AuthorRoleProperty, value);
    }

    /// <inheritdoc cref="SummaryProperty"/>
    public string? Summary
    {
        get => GetValue(SummaryProperty);
        set => SetValue(SummaryProperty, value);
    }

    /// <inheritdoc cref="UrlProperty"/>
    public string? Url
    {
        get => GetValue(UrlProperty);
        set => SetValue(UrlProperty, value);
    }

    /// <inheritdoc cref="IsEnabledProperty"/>
    public bool IsEnabled
    {
        get => GetValue(IsEnabledProperty);
        set => SetValue(IsEnabledProperty, value);
    }

    /// <inheritdoc cref="IsVisibleProperty"/>
    public bool IsVisible
    {
        get => GetValue(IsVisibleProperty);
        set => SetValue(IsVisibleProperty, value);
    }

    /// <summary>
    /// True when the item carries case study content (<see cref="Quote"/>, <see cref="MetricValue"/>,
    /// or <see cref="Summary"/>) and should behave as an interactive case study trigger.
    /// </summary>
    public bool HasCaseStudy =>
        !string.IsNullOrWhiteSpace(Quote)
        || !string.IsNullOrWhiteSpace(MetricValue)
        || !string.IsNullOrWhiteSpace(Summary);
}

/// <summary>Event arguments for <see cref="LogoField.SelectionChanged"/>.</summary>
public sealed class LogoFieldSelectionChangedEventArgs : RoutedEventArgs
{
    /// <summary>Creates the event arguments.</summary>
    /// <param name="routedEvent">The routed event identifier.</param>
    /// <param name="oldItem">The previously selected brand, or <see langword="null"/>.</param>
    /// <param name="newItem">The newly selected brand, or <see langword="null"/>.</param>
    public LogoFieldSelectionChangedEventArgs(RoutedEvent routedEvent, LogoFieldItem? oldItem, LogoFieldItem? newItem)
        : base(routedEvent)
    {
        OldItem = oldItem;
        NewItem = newItem;
    }

    /// <summary>The brand that was previously selected, or <see langword="null"/> when no case study was open.</summary>
    public LogoFieldItem? OldItem { get; }

    /// <summary>The brand that is now selected, or <see langword="null"/> when the case study closed.</summary>
    public LogoFieldItem? NewItem { get; }
}

/// <summary>Event arguments for <see cref="LogoField.ItemInvoked"/>.</summary>
public sealed class LogoFieldItemInvokedEventArgs : RoutedEventArgs
{
    /// <summary>Creates the event arguments.</summary>
    /// <param name="routedEvent">The routed event identifier.</param>
    /// <param name="item">The brand tile that the user invoked.</param>
    /// <param name="index">The zero-based index of <paramref name="item"/> among visible tiles.</param>
    public LogoFieldItemInvokedEventArgs(RoutedEvent routedEvent, LogoFieldItem item, int index)
        : base(routedEvent)
    {
        Item = item;
        Index = index;
    }

    /// <summary>The brand tile that was invoked.</summary>
    public LogoFieldItem Item { get; }

    /// <summary>Zero-based index of <see cref="Item"/> among the visible tiles.</summary>
    public int Index { get; }

    /// <summary>
    /// Set to <see langword="true"/> to handle navigation yourself (for example routing to a dedicated page)
    /// and prevent the built-in case study card from opening.
    /// </summary>
    public bool Cancel { get; set; }
}

/// <summary>Event arguments for <see cref="LogoField.CaseStudyClosed"/>.</summary>
public sealed class LogoFieldCaseStudyClosedEventArgs : RoutedEventArgs
{
    /// <summary>Creates the event arguments.</summary>
    /// <param name="routedEvent">The routed event identifier.</param>
    /// <param name="item">The brand whose case study was closed.</param>
    public LogoFieldCaseStudyClosedEventArgs(RoutedEvent routedEvent, LogoFieldItem? item)
        : base(routedEvent)
    {
        Item = item;
    }

    /// <summary>The brand whose case study was just closed.</summary>
    public LogoFieldItem? Item { get; }
}
