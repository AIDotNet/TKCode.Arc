using System.Globalization;

namespace TKCode.Arc;

/// <summary>Semantic color role for a <see cref="CalendarDayDecoration"/> subtext or corner badge.</summary>
public enum CalendarDayTone
{
    /// <summary>Muted secondary ink (default for everyday annotations such as ordinary lunar dates).</summary>
    Neutral,

    /// <summary>Accent ink (e.g. solar terms, festivals, highlighted dates).</summary>
    Accent,

    /// <summary>Success ink (e.g. statutory holidays / rest days).</summary>
    Success,

    /// <summary>Warning ink (e.g. tentative / special schedule dates).</summary>
    Warning,

    /// <summary>Danger ink (e.g. makeup workdays / deadlines).</summary>
    Danger
}

/// <summary>
/// Optional visual annotations drawn on a <see cref="Calendar"/> day cell: a secondary label below the day number
/// (such as a lunar date, solar term or price), a short top-right corner badge (such as a holiday or workday marker),
/// an optional event dot, and an accessible description.
/// </summary>
/// <param name="Subtext">Secondary label rendered below the day number (for example "初一", "清明", "$99").</param>
/// <param name="Badge">Short corner marker rendered at the top-right of the cell (for example "休", "班").</param>
/// <param name="BadgeTone">Semantic tone of <paramref name="Badge"/>.</param>
/// <param name="SubtextTone">Semantic tone of <paramref name="Subtext"/>.</param>
/// <param name="HasDot">When true, renders a small indicator dot under the day content.</param>
/// <param name="Description">Optional accessible description appended to the day cell's screen-reader help text.</param>
public readonly record struct CalendarDayDecoration(
    string? Subtext = null,
    string? Badge = null,
    CalendarDayTone BadgeTone = CalendarDayTone.Neutral,
    CalendarDayTone SubtextTone = CalendarDayTone.Neutral,
    bool HasDot = false,
    string? Description = null)
{
    /// <summary>True when no visual or accessible decoration is present.</summary>
    public bool IsEmpty =>
        string.IsNullOrEmpty(Subtext) && string.IsNullOrEmpty(Badge) && !HasDot && string.IsNullOrEmpty(Description);
}

/// <summary>
/// Built-in <see cref="Calendar.DayDecorationProvider"/> factories and combinators: Chinese lunar calendar dates
/// and 24 solar terms (zero external data tables, powered by <see cref="ChineseLunisolarCalendar"/>), custom workday
/// and holiday badges, and multi-provider composition.
/// </summary>
public static class CalendarDayProviders
{
    private static readonly ChineseLunisolarCalendar s_chineseLunar = new();
    private static readonly DateTime s_solarTermEpochUtc = new(1900, 1, 6, 2, 5, 0, DateTimeKind.Utc);

    private static readonly string[] s_lunarMonths =
    [
        "正月", "二月", "三月", "四月", "五月", "六月",
        "七月", "八月", "九月", "十月", "冬月", "腊月"
    ];

    private static readonly string[] s_lunarDays =
    [
        "初一", "初二", "初三", "初四", "初五", "初六", "初七", "初八", "初九", "初十",
        "十一", "十二", "十三", "十四", "十五", "十六", "十七", "十八", "十九", "二十",
        "廿一", "廿二", "廿三", "廿四", "廿五", "廿六", "廿七", "廿八", "廿九", "三十"
    ];

    private static readonly string[] s_solarTerms =
    [
        "小寒", "大寒", "立春", "雨水", "惊蛰", "春分",
        "清明", "谷雨", "立夏", "小满", "芒种", "夏至",
        "小暑", "大暑", "立秋", "处暑", "白露", "秋分",
        "寒露", "霜降", "立冬", "小雪", "大雪", "冬至"
    ];

    private static readonly int[] s_solarTermOffsetsMinutes =
    [
        0, 21208, 42467, 63836, 85337, 107014,
        128867, 150921, 173149, 195551, 218072, 240693,
        263343, 285989, 308563, 331033, 353350, 375494,
        397447, 419210, 440795, 462224, 483532, 504758
    ];

    /// <summary>
    /// Creates a provider that annotates each Gregorian date (1901–2100) with its Chinese lunar day (showing the lunar
    /// month name on the first day of each lunar month) and optionally highlights the 24 solar terms with
    /// <see cref="CalendarDayTone.Accent"/>.
    /// </summary>
    public static Func<DateOnly, CalendarDayDecoration?> ChineseLunar(bool includeSolarTerms = true) =>
        date => FormatChineseLunar(date, includeSolarTerms);

    /// <summary>
    /// Creates a provider that marks statutory holidays and adjusted makeup workdays supplied by the application.
    /// Statutory holiday schedules change every year by jurisdiction and are intentionally supplied by the caller
    /// rather than hardcoded into the UI library.
    /// </summary>
    public static Func<DateOnly, CalendarDayDecoration?> WorkdaysAndHolidays(
        IReadOnlySet<DateOnly>? holidays = null,
        IReadOnlySet<DateOnly>? workdays = null,
        string holidayBadge = "休",
        string workdayBadge = "班",
        CalendarDayTone holidayTone = CalendarDayTone.Success,
        CalendarDayTone workdayTone = CalendarDayTone.Danger)
    {
        return date =>
        {
            if (holidays is not null && holidays.Contains(date))
            {
                return new CalendarDayDecoration(Badge: holidayBadge, BadgeTone: holidayTone, Description: holidayBadge);
            }
            if (workdays is not null && workdays.Contains(date))
            {
                return new CalendarDayDecoration(Badge: workdayBadge, BadgeTone: workdayTone, Description: workdayBadge);
            }
            return null;
        };
    }

    /// <summary>
    /// Composes multiple decoration providers in order: later providers override non-null <see cref="CalendarDayDecoration.Subtext"/>
    /// and <see cref="CalendarDayDecoration.Badge"/> values while preserving earlier fields that they leave null.
    /// </summary>
    public static Func<DateOnly, CalendarDayDecoration?> Compose(params Func<DateOnly, CalendarDayDecoration?>[] providers)
    {
        ArgumentNullException.ThrowIfNull(providers);
        var copy = (Func<DateOnly, CalendarDayDecoration?>[])providers.Clone();
        return date =>
        {
            CalendarDayDecoration? merged = null;
            for (var i = 0; i < copy.Length; i++)
            {
                var provider = copy[i];
                if (provider is null)
                {
                    continue;
                }
                var next = provider(date);
                if (next is not { } d || d.IsEmpty)
                {
                    continue;
                }
                if (merged is not { } current)
                {
                    merged = d;
                    continue;
                }
                var description = string.IsNullOrEmpty(current.Description) ? d.Description
                    : string.IsNullOrEmpty(d.Description) ? current.Description
                    : $"{current.Description}, {d.Description}";
                merged = new CalendarDayDecoration(
                    Subtext: string.IsNullOrEmpty(d.Subtext) ? current.Subtext : d.Subtext,
                    Badge: string.IsNullOrEmpty(d.Badge) ? current.Badge : d.Badge,
                    BadgeTone: string.IsNullOrEmpty(d.Badge) ? current.BadgeTone : d.BadgeTone,
                    SubtextTone: string.IsNullOrEmpty(d.Subtext) ? current.SubtextTone : d.SubtextTone,
                    HasDot: current.HasDot || d.HasDot,
                    Description: description);
            }
            return merged;
        };
    }

    /// <summary>Returns the Chinese solar term name for <paramref name="date"/> (1900–2100), or null if none falls on that day.</summary>
    public static string? GetSolarTerm(DateOnly date)
    {
        if (date.Year < 1900 || date.Year > 2100)
        {
            return null;
        }
        var firstIndex = (date.Month - 1) * 2;
        if (SolarTermDate(date.Year, firstIndex) == date)
        {
            return s_solarTerms[firstIndex];
        }
        var secondIndex = firstIndex + 1;
        if (SolarTermDate(date.Year, secondIndex) == date)
        {
            return s_solarTerms[secondIndex];
        }
        return null;
    }

    private static DateOnly SolarTermDate(int year, int termIndex)
    {
        var ms = 31556925974.7 * (year - 1900) + s_solarTermOffsetsMinutes[termIndex] * 60000.0;
        // Chinese solar terms are defined in China Standard Time (UTC+8).
        var cst = s_solarTermEpochUtc.AddMilliseconds(ms).AddHours(8);
        return DateOnly.FromDateTime(cst);
    }

    private static CalendarDayDecoration? FormatChineseLunar(DateOnly date, bool includeSolarTerms)
    {
        var dt = date.ToDateTime(TimeOnly.MinValue);
        if (dt < s_chineseLunar.MinSupportedDateTime || dt > s_chineseLunar.MaxSupportedDateTime)
        {
            return null;
        }
        if (includeSolarTerms && GetSolarTerm(date) is { } term)
        {
            return new CalendarDayDecoration(Subtext: term, SubtextTone: CalendarDayTone.Accent, Description: term);
        }
        var lunarYear = s_chineseLunar.GetYear(dt);
        var rawMonth = s_chineseLunar.GetMonth(dt);
        var lunarDay = s_chineseLunar.GetDayOfMonth(dt);
        var leapMonth = s_chineseLunar.GetLeapMonth(lunarYear);
        string text;
        if (lunarDay == 1)
        {
            var isLeap = leapMonth > 0 && rawMonth == leapMonth;
            var monthNumber = leapMonth > 0 && rawMonth >= leapMonth ? rawMonth - 1 : rawMonth;
            var monthName = monthNumber is >= 1 and <= 12 ? s_lunarMonths[monthNumber - 1] : string.Empty;
            text = isLeap ? $"闰{monthName}" : monthName;
        }
        else
        {
            text = lunarDay is >= 1 and <= 30 ? s_lunarDays[lunarDay - 1] : string.Empty;
        }
        return string.IsNullOrEmpty(text)
            ? null
            : new CalendarDayDecoration(Subtext: text, SubtextTone: CalendarDayTone.Neutral, Description: text);
    }
}
