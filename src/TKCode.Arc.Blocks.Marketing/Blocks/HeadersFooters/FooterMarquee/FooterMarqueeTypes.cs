using System.Globalization;
using System.Windows.Input;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Interactivity;
using Avalonia.Metadata;

namespace TKCode.Arc;

/// <summary>Where in a <see cref="FooterMarquee"/> an invoked link belongs.</summary>
public enum FooterMarqueeLinkKind
{
    /// <summary>A link inside one of the footer's navigation columns.</summary>
    Column,

    /// <summary>A legal or policy link in the bottom meta row.</summary>
    Legal
}

/// <summary>
/// Headquarters city and IANA/system time zone displayed with a live local clock in the intro of a
/// <see cref="FooterMarquee"/>.
/// </summary>
public sealed class FooterMarqueeLocation : AvaloniaObject
{
    /// <summary>The city name shown beside the live time (for example <c>"Zurich"</c>).</summary>
    public static readonly StyledProperty<string> CityProperty =
        AvaloniaProperty.Register<FooterMarqueeLocation, string>(nameof(City), string.Empty);

    /// <summary>The IANA or system time zone identifier (for example <c>"Europe/Zurich"</c>).</summary>
    public static readonly StyledProperty<string> TimeZoneIdProperty =
        AvaloniaProperty.Register<FooterMarqueeLocation, string>(nameof(TimeZoneId), "UTC");

    /// <summary>Creates an empty location.</summary>
    public FooterMarqueeLocation()
    {
    }

    /// <summary>Creates a location with a city name and time zone identifier.</summary>
    public FooterMarqueeLocation(string city, string timeZoneId)
    {
        City = city;
        TimeZoneId = timeZoneId;
    }

    /// <inheritdoc cref="CityProperty"/>
    public string City
    {
        get => GetValue(CityProperty);
        set => SetValue(CityProperty, value);
    }

    /// <inheritdoc cref="TimeZoneIdProperty"/>
    public string TimeZoneId
    {
        get => GetValue(TimeZoneIdProperty);
        set => SetValue(TimeZoneIdProperty, value);
    }

    /// <summary>Formats <paramref name="utcNow"/> in <see cref="TimeZoneId"/> as <c>"City · HH:mm"</c>.</summary>
    internal string FormatDisplay(DateTime utcNow)
    {
        var zone = ResolveTimeZone(TimeZoneId);
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), zone);
        var clock = local.ToString("HH:mm", CultureInfo.InvariantCulture);
        return string.IsNullOrWhiteSpace(City) ? clock : $"{City} · {clock}";
    }

    private static TimeZoneInfo ResolveTimeZone(string? id)
    {
        if (!string.IsNullOrWhiteSpace(id) && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var found))
        {
            return found;
        }
        return TimeZoneInfo.Utc;
    }
}

/// <summary>
/// One link inside a <see cref="FooterMarquee"/> column or legal row. A link without <see cref="Href"/> behaves as a
/// button and only invokes <see cref="FooterMarquee.LinkInvoked"/> and commands.
/// </summary>
public sealed class FooterMarqueeLink : AvaloniaObject
{
    /// <summary>The visible text of the link.</summary>
    public static readonly StyledProperty<string> LabelProperty =
        AvaloniaProperty.Register<FooterMarqueeLink, string>(nameof(Label), string.Empty);

    /// <summary>
    /// Optional destination URL. Absolute <c>http</c>, <c>https</c> or <c>mailto</c> addresses open through the platform
    /// launcher when <see cref="FooterMarquee.LinkInvoked"/> is not marked handled.
    /// </summary>
    public static readonly StyledProperty<string?> HrefProperty =
        AvaloniaProperty.Register<FooterMarqueeLink, string?>(nameof(Href));

    /// <summary>Optional short inline badge displayed beside the link label (for example <c>"New"</c> or <c>"Hiring"</c>).</summary>
    public static readonly StyledProperty<string?> BadgeProperty =
        AvaloniaProperty.Register<FooterMarqueeLink, string?>(nameof(Badge));

    /// <summary>Whether the link points outside the site; displays an outward arrow glyph.</summary>
    public static readonly StyledProperty<bool> IsExternalProperty =
        AvaloniaProperty.Register<FooterMarqueeLink, bool>(nameof(IsExternal));

    /// <summary>Optional command executed when the link is activated.</summary>
    public static readonly StyledProperty<ICommand?> CommandProperty =
        AvaloniaProperty.Register<FooterMarqueeLink, ICommand?>(nameof(Command));

    /// <summary>Optional parameter passed to <see cref="Command"/>; defaults to this link instance when null.</summary>
    public static readonly StyledProperty<object?> CommandParameterProperty =
        AvaloniaProperty.Register<FooterMarqueeLink, object?>(nameof(CommandParameter));

    /// <summary>Whether the link can be activated (default <c>true</c>).</summary>
    public static readonly StyledProperty<bool> IsEnabledProperty =
        AvaloniaProperty.Register<FooterMarqueeLink, bool>(nameof(IsEnabled), true);

    /// <summary>Whether the link is shown in the footer (default <c>true</c>).</summary>
    public static readonly StyledProperty<bool> IsVisibleProperty =
        AvaloniaProperty.Register<FooterMarqueeLink, bool>(nameof(IsVisible), true);

    /// <summary>Creates an empty footer link.</summary>
    public FooterMarqueeLink()
    {
    }

    /// <summary>Creates a footer link with a label and optional destination, external flag, and badge.</summary>
    public FooterMarqueeLink(string label, string? href = null, bool isExternal = false, string? badge = null)
    {
        Label = label;
        Href = href;
        IsExternal = isExternal;
        Badge = badge;
    }

    /// <inheritdoc cref="LabelProperty"/>
    public string Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <inheritdoc cref="HrefProperty"/>
    public string? Href
    {
        get => GetValue(HrefProperty);
        set => SetValue(HrefProperty, value);
    }

    /// <inheritdoc cref="BadgeProperty"/>
    public string? Badge
    {
        get => GetValue(BadgeProperty);
        set => SetValue(BadgeProperty, value);
    }

    /// <inheritdoc cref="IsExternalProperty"/>
    public bool IsExternal
    {
        get => GetValue(IsExternalProperty);
        set => SetValue(IsExternalProperty, value);
    }

    /// <inheritdoc cref="CommandProperty"/>
    public ICommand? Command
    {
        get => GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    /// <inheritdoc cref="CommandParameterProperty"/>
    public object? CommandParameter
    {
        get => GetValue(CommandParameterProperty);
        set => SetValue(CommandParameterProperty, value);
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
}

/// <summary>A titled column of links in a <see cref="FooterMarquee"/>.</summary>
public sealed class FooterMarqueeColumn : AvaloniaObject
{
    /// <summary>The heading shown above the column's links.</summary>
    public static readonly StyledProperty<string> TitleProperty =
        AvaloniaProperty.Register<FooterMarqueeColumn, string>(nameof(Title), string.Empty);

    /// <summary>Whether the column is shown in the footer (default <c>true</c>).</summary>
    public static readonly StyledProperty<bool> IsVisibleProperty =
        AvaloniaProperty.Register<FooterMarqueeColumn, bool>(nameof(IsVisible), true);

    /// <summary>Whether links in the column are interactive (default <c>true</c>).</summary>
    public static readonly StyledProperty<bool> IsEnabledProperty =
        AvaloniaProperty.Register<FooterMarqueeColumn, bool>(nameof(IsEnabled), true);

    /// <summary>The links displayed top to bottom inside the column.</summary>
    public static readonly DirectProperty<FooterMarqueeColumn, IList<FooterMarqueeLink>> LinksProperty =
        AvaloniaProperty.RegisterDirect<FooterMarqueeColumn, IList<FooterMarqueeLink>>(
            nameof(Links),
            o => o.Links,
            (o, v) => o.Links = v);

    private IList<FooterMarqueeLink> _links = new AvaloniaList<FooterMarqueeLink>();

    /// <summary>Creates an empty column.</summary>
    public FooterMarqueeColumn()
    {
    }

    /// <summary>Creates a column with a title and links.</summary>
    public FooterMarqueeColumn(string title, params FooterMarqueeLink[] links)
    {
        Title = title;
        foreach (var link in links)
        {
            _links.Add(link);
        }
    }

    /// <inheritdoc cref="TitleProperty"/>
    public string Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <inheritdoc cref="IsVisibleProperty"/>
    public bool IsVisible
    {
        get => GetValue(IsVisibleProperty);
        set => SetValue(IsVisibleProperty, value);
    }

    /// <inheritdoc cref="IsEnabledProperty"/>
    public bool IsEnabled
    {
        get => GetValue(IsEnabledProperty);
        set => SetValue(IsEnabledProperty, value);
    }

    /// <inheritdoc cref="LinksProperty"/>
    [Content]
    public IList<FooterMarqueeLink> Links
    {
        get => _links;
        set => SetAndRaise(LinksProperty, ref _links, value ?? new AvaloniaList<FooterMarqueeLink>());
    }
}

/// <summary>Arguments for <see cref="FooterMarquee.LinkInvokedEvent"/> when a footer link is activated.</summary>
public sealed class FooterMarqueeLinkInvokedEventArgs : RoutedEventArgs
{
    /// <summary>Creates the event arguments.</summary>
    public FooterMarqueeLinkInvokedEventArgs(
        RoutedEvent routedEvent,
        object? source,
        FooterMarqueeLink link,
        FooterMarqueeColumn? column = null,
        FooterMarqueeLinkKind kind = FooterMarqueeLinkKind.Column)
        : base(routedEvent, source)
    {
        Link = link;
        Column = column;
        Kind = kind;
    }

    /// <summary>The link that was activated.</summary>
    public FooterMarqueeLink Link { get; }

    /// <summary>The owning column when <see cref="Kind"/> is <see cref="FooterMarqueeLinkKind.Column"/>; otherwise null.</summary>
    public FooterMarqueeColumn? Column { get; }

    /// <summary>Whether the activated link came from a navigation column or the legal row.</summary>
    public FooterMarqueeLinkKind Kind { get; }
}
