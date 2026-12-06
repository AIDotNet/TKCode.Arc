using System.Globalization;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Interactivity;

namespace TKCode.Arc;

/// <summary>Preferred side for an office's city and time label on <see cref="OfficesMap"/>.</summary>
public enum OfficeLabelSide
{
    /// <summary>Places the label automatically based on horizontal position on the map.</summary>
    Auto,

    /// <summary>Places the label to the left of the office beacon.</summary>
    Left,

    /// <summary>Places the label to the right of the office beacon.</summary>
    Right,

    /// <summary>Places the label above the office beacon.</summary>
    Top,

    /// <summary>Places the label below the office beacon.</summary>
    Bottom
}

/// <summary>One team member displayed in an <see cref="OfficeLocation"/>'s detail card avatar stack.</summary>
public sealed class OfficeTeamMember
{
    /// <summary>Creates an empty team member entry.</summary>
    public OfficeTeamMember()
    {
    }

    /// <summary>Creates a team member with a name and optional role and avatar picture.</summary>
    /// <param name="name">The person's display name.</param>
    /// <param name="role">Optional role or title.</param>
    /// <param name="source">Optional avatar image source; initials show when omitted.</param>
    public OfficeTeamMember(string name, string? role = null, ImageSource? source = null)
    {
        Name = name;
        Role = role;
        Source = source;
    }

    /// <summary>The person's display name, used for avatar initials and tooltips.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Optional role or job title for this team member.</summary>
    public string? Role { get; set; }

    /// <summary>Optional portrait image; initials show while loading or when omitted.</summary>
    public ImageSource? Source { get; set; }
}

/// <summary>
/// One office plotted on <see cref="OfficesMap"/>: geographic coordinates, time zone for live local time and open
/// status, street address, headcount, highlighted team members, and display metadata.
/// </summary>
public sealed class OfficeLocation : AvaloniaObject
{
    /// <summary>Creates an office location with an empty <see cref="Members"/> list.</summary>
    public OfficeLocation()
    {
        Members = new AvaloniaList<OfficeTeamMember>();
    }

    /// <summary>Stable unique identifier used by <see cref="OfficesMap.SelectedOfficeId"/> and <see cref="OfficesMap.SelectOffice"/>.</summary>
    public static readonly StyledProperty<string> IdProperty =
        AvaloniaProperty.Register<OfficeLocation, string>(nameof(Id), string.Empty);

    /// <summary>City name displayed on the map marker and detail card.</summary>
    public static readonly StyledProperty<string> CityProperty =
        AvaloniaProperty.Register<OfficeLocation, string>(nameof(City), string.Empty);

    /// <summary>Country or region name displayed alongside the city in the detail card.</summary>
    public static readonly StyledProperty<string> CountryProperty =
        AvaloniaProperty.Register<OfficeLocation, string>(nameof(Country), string.Empty);

    /// <summary>Street address shown in the office detail card.</summary>
    public static readonly StyledProperty<string?> AddressProperty =
        AvaloniaProperty.Register<OfficeLocation, string?>(nameof(Address));

    /// <summary>Geographic latitude in decimal degrees (−90 to +90, north positive).</summary>
    public static readonly StyledProperty<double> LatitudeProperty =
        AvaloniaProperty.Register<OfficeLocation, double>(nameof(Latitude));

    /// <summary>Geographic longitude in decimal degrees (−180 to +180, east positive).</summary>
    public static readonly StyledProperty<double> LongitudeProperty =
        AvaloniaProperty.Register<OfficeLocation, double>(nameof(Longitude));

    /// <summary>IANA or system time zone identifier (for example <c>"America/Los_Angeles"</c> or <c>"Europe/London"</c>).</summary>
    public static readonly StyledProperty<string?> TimeZoneIdProperty =
        AvaloniaProperty.Register<OfficeLocation, string?>(nameof(TimeZoneId));

    /// <summary>Optional fixed UTC offset fallback used when <see cref="TimeZoneId"/> is omitted or unavailable on the host system.</summary>
    public static readonly StyledProperty<TimeSpan?> UtcOffsetProperty =
        AvaloniaProperty.Register<OfficeLocation, TimeSpan?>(nameof(UtcOffset));

    /// <summary>Total team headcount working out of this office.</summary>
    public static readonly StyledProperty<int> HeadcountProperty =
        AvaloniaProperty.Register<OfficeLocation, int>(nameof(Headcount));

    /// <summary>Highlighted team members displayed as an <see cref="AvatarGroup"/> on the detail card.</summary>
    public static readonly StyledProperty<IList<OfficeTeamMember>?> MembersProperty =
        AvaloniaProperty.Register<OfficeLocation, IList<OfficeTeamMember>?>(nameof(Members));

    /// <summary>Optional short note describing the teams or focus of this office.</summary>
    public static readonly StyledProperty<string?> NoteProperty =
        AvaloniaProperty.Register<OfficeLocation, string?>(nameof(Note));

    /// <summary>Optional custom text for the detail card's action link (defaults to <c>"Explore office"</c>).</summary>
    public static readonly StyledProperty<string?> ActionLabelProperty =
        AvaloniaProperty.Register<OfficeLocation, string?>(nameof(ActionLabel));

    /// <summary>Marks this location as the company headquarters, adding an HQ badge and emphasis ring.</summary>
    public static readonly StyledProperty<bool> IsHeadquartersProperty =
        AvaloniaProperty.Register<OfficeLocation, bool>(nameof(IsHeadquarters));

    /// <summary>Preferred placement for the city label on desktop so nearby offices do not overlap.</summary>
    public static readonly StyledProperty<OfficeLabelSide> LabelSideProperty =
        AvaloniaProperty.Register<OfficeLocation, OfficeLabelSide>(nameof(LabelSide), OfficeLabelSide.Auto);

    /// <summary>Whether this office can be selected and invoked (default <c>true</c>).</summary>
    public static readonly StyledProperty<bool> IsEnabledProperty =
        AvaloniaProperty.Register<OfficeLocation, bool>(nameof(IsEnabled), true);

    /// <summary>Whether this office is visible on the map and included in keyboard navigation (default <c>true</c>).</summary>
    public static readonly StyledProperty<bool> IsVisibleProperty =
        AvaloniaProperty.Register<OfficeLocation, bool>(nameof(IsVisible), true);

    /// <summary>Arbitrary application data associated with this office (for example a careers URL or office code).</summary>
    public static readonly StyledProperty<object?> TagProperty =
        AvaloniaProperty.Register<OfficeLocation, object?>(nameof(Tag));

    /// <inheritdoc cref="IdProperty"/>
    public string Id { get => GetValue(IdProperty); set => SetValue(IdProperty, value); }

    /// <inheritdoc cref="CityProperty"/>
    public string City { get => GetValue(CityProperty); set => SetValue(CityProperty, value); }

    /// <inheritdoc cref="CountryProperty"/>
    public string Country { get => GetValue(CountryProperty); set => SetValue(CountryProperty, value); }

    /// <inheritdoc cref="AddressProperty"/>
    public string? Address { get => GetValue(AddressProperty); set => SetValue(AddressProperty, value); }

    /// <inheritdoc cref="LatitudeProperty"/>
    public double Latitude { get => GetValue(LatitudeProperty); set => SetValue(LatitudeProperty, value); }

    /// <inheritdoc cref="LongitudeProperty"/>
    public double Longitude { get => GetValue(LongitudeProperty); set => SetValue(LongitudeProperty, value); }

    /// <inheritdoc cref="TimeZoneIdProperty"/>
    public string? TimeZoneId { get => GetValue(TimeZoneIdProperty); set => SetValue(TimeZoneIdProperty, value); }

    /// <inheritdoc cref="UtcOffsetProperty"/>
    public TimeSpan? UtcOffset { get => GetValue(UtcOffsetProperty); set => SetValue(UtcOffsetProperty, value); }

    /// <inheritdoc cref="HeadcountProperty"/>
    public int Headcount { get => GetValue(HeadcountProperty); set => SetValue(HeadcountProperty, value); }

    /// <inheritdoc cref="MembersProperty"/>
    public IList<OfficeTeamMember>? Members { get => GetValue(MembersProperty); set => SetValue(MembersProperty, value); }

    /// <inheritdoc cref="NoteProperty"/>
    public string? Note { get => GetValue(NoteProperty); set => SetValue(NoteProperty, value); }

    /// <inheritdoc cref="ActionLabelProperty"/>
    public string? ActionLabel { get => GetValue(ActionLabelProperty); set => SetValue(ActionLabelProperty, value); }

    /// <inheritdoc cref="IsHeadquartersProperty"/>
    public bool IsHeadquarters { get => GetValue(IsHeadquartersProperty); set => SetValue(IsHeadquartersProperty, value); }

    /// <inheritdoc cref="LabelSideProperty"/>
    public OfficeLabelSide LabelSide { get => GetValue(LabelSideProperty); set => SetValue(LabelSideProperty, value); }

    /// <inheritdoc cref="IsEnabledProperty"/>
    public bool IsEnabled { get => GetValue(IsEnabledProperty); set => SetValue(IsEnabledProperty, value); }

    /// <inheritdoc cref="IsVisibleProperty"/>
    public bool IsVisible { get => GetValue(IsVisibleProperty); set => SetValue(IsVisibleProperty, value); }

    /// <inheritdoc cref="TagProperty"/>
    public object? Tag { get => GetValue(TagProperty); set => SetValue(TagProperty, value); }
}

/// <summary>Arguments for <see cref="OfficesMap.SelectionChanged"/>.</summary>
public sealed class OfficeSelectionChangedEventArgs : RoutedEventArgs
{
    /// <summary>Creates selection-change arguments describing the previous and newly selected office.</summary>
    public OfficeSelectionChangedEventArgs(
        RoutedEvent routedEvent,
        OfficeLocation? oldOffice,
        OfficeLocation? newOffice,
        string? oldOfficeId,
        string? newOfficeId) : base(routedEvent)
    {
        OldOffice = oldOffice;
        NewOffice = newOffice;
        OldOfficeId = oldOfficeId;
        NewOfficeId = newOfficeId;
    }

    /// <summary>The previously selected office, or <c>null</c> when nothing was selected.</summary>
    public OfficeLocation? OldOffice { get; }

    /// <summary>The newly selected office, or <c>null</c> when selection was cleared.</summary>
    public OfficeLocation? NewOffice { get; }

    /// <summary>Identifier of the previously selected office, or <c>null</c>.</summary>
    public string? OldOfficeId { get; }

    /// <summary>Identifier of the newly selected office, or <c>null</c>.</summary>
    public string? NewOfficeId { get; }
}

/// <summary>Arguments for <see cref="OfficesMap.OfficeInvoked"/>.</summary>
public sealed class OfficeInvokedEventArgs : RoutedEventArgs
{
    /// <summary>Creates invocation arguments for <paramref name="office"/>.</summary>
    public OfficeInvokedEventArgs(RoutedEvent routedEvent, OfficeLocation office) : base(routedEvent)
    {
        Office = office;
    }

    /// <summary>The office the user activated.</summary>
    public OfficeLocation Office { get; }
}

/// <summary>Computed local clock, open-hours status, and daylight state for one office at an instant.</summary>
internal readonly record struct OfficeClockSnapshot(
    DateTimeOffset? LocalTime,
    string FormattedTime,
    string UtcOffsetLabel,
    bool IsOpen,
    bool IsWeekend,
    bool IsDaylight,
    string StatusText);

/// <summary>Resolves time zones, local times, and open-hours state for <see cref="OfficeLocation"/> items.</summary>
internal static class OfficeClock
{
    /// <summary>Evaluates local time, open status, and daylight for <paramref name="office"/> at <paramref name="utcNow"/>.</summary>
    public static OfficeClockSnapshot Evaluate(
        OfficeLocation office,
        DateTimeOffset utcNow,
        int openHourStart,
        int openHourEnd,
        in SolarState sun)
    {
        var sinAlt = OfficesMapWorldData.SolarAltitudeSin(office.Latitude, office.Longitude, in sun);
        var isDaylight = sinAlt > -0.0145; // geometric sunrise/sunset refraction ~ -0.83°

        var utc = utcNow.ToUniversalTime();
        var local = ResolveLocalTime(office, utc);
        if (local is not { } localTime)
        {
            return new OfficeClockSnapshot(
                LocalTime: null,
                FormattedTime: "--:--",
                UtcOffsetLabel: string.Empty,
                IsOpen: false,
                IsWeekend: false,
                IsDaylight: isDaylight,
                StatusText: "Hours unavailable");
        }

        var weekend = localTime.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
        var hour = localTime.Hour;
        var open = false;
        if (!weekend)
        {
            if (openHourStart < openHourEnd)
            {
                open = hour >= openHourStart && hour < openHourEnd;
            }
            else if (openHourStart > openHourEnd)
            {
                open = hour >= openHourStart || hour < openHourEnd;
            }
        }

        var formattedTime = localTime.ToString("h:mm tt", CultureInfo.InvariantCulture);
        var offsetLabel = FormatUtcOffset(localTime.Offset);
        string statusText;
        if (open)
        {
            statusText = $"Open · until {FormatHour(openHourEnd)}";
        }
        else if (weekend)
        {
            statusText = "Weekend · after hours";
        }
        else
        {
            statusText = $"After hours · opens {FormatHour(openHourStart)}";
        }

        return new OfficeClockSnapshot(localTime, formattedTime, offsetLabel, open, weekend, isDaylight, statusText);
    }

    /// <summary>Converts <paramref name="utc"/> to the office's local time via <see cref="OfficeLocation.TimeZoneId"/> or <see cref="OfficeLocation.UtcOffset"/>.</summary>
    public static DateTimeOffset? ResolveLocalTime(OfficeLocation office, DateTimeOffset utc)
    {
        if (!string.IsNullOrWhiteSpace(office.TimeZoneId))
        {
            var zone = TryFindTimeZone(office.TimeZoneId);
            if (zone is not null)
            {
                return TimeZoneInfo.ConvertTime(utc, zone);
            }
        }

        if (office.UtcOffset is { } offset)
        {
            return utc.ToOffset(offset);
        }

        return null;
    }

    /// <summary>Resolves an IANA or Windows time zone identifier across platforms.</summary>
    public static TimeZoneInfo? TryFindTimeZone(string timeZoneId)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException or System.Security.SecurityException)
        {
            if (TimeZoneInfo.TryConvertIanaIdToWindowsId(timeZoneId, out var windowsId))
            {
                try
                {
                    return TimeZoneInfo.FindSystemTimeZoneById(windowsId);
                }
                catch (Exception inner) when (inner is TimeZoneNotFoundException or InvalidTimeZoneException or System.Security.SecurityException)
                {
                    return null;
                }
            }
            if (TimeZoneInfo.TryConvertWindowsIdToIanaId(timeZoneId, out var ianaId))
            {
                try
                {
                    return TimeZoneInfo.FindSystemTimeZoneById(ianaId);
                }
                catch (Exception inner) when (inner is TimeZoneNotFoundException or InvalidTimeZoneException or System.Security.SecurityException)
                {
                    return null;
                }
            }
            return null;
        }
    }

    /// <summary>Formats a 24-hour boundary like <c>9</c> → <c>"9am"</c> or <c>18</c> → <c>"6pm"</c>.</summary>
    public static string FormatHour(int hour)
    {
        var normalized = ((hour % 24) + 24) % 24;
        var twelve = normalized % 12 == 0 ? 12 : normalized % 12;
        var suffix = normalized < 12 ? "am" : "pm";
        return $"{twelve}{suffix}";
    }

    /// <summary>Formats a UTC offset cleanly (<c>"UTC"</c>, <c>"UTC-8"</c>, <c>"UTC+5:30"</c>).</summary>
    public static string FormatUtcOffset(TimeSpan offset)
    {
        if (offset == TimeSpan.Zero)
        {
            return "UTC";
        }
        var sign = offset < TimeSpan.Zero ? "-" : "+";
        var abs = offset.Duration();
        if (abs.Minutes == 0)
        {
            return string.Create(CultureInfo.InvariantCulture, $"UTC{sign}{(int)abs.TotalHours}");
        }
        return string.Create(CultureInfo.InvariantCulture, $"UTC{sign}{(int)abs.TotalHours}:{abs.Minutes:D2}");
    }
}
