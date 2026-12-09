namespace TKCode.Arc;

/// <summary>One row of the thread's virtualized list: a day separator, a message, or the typing indicator.</summary>
internal abstract class ChatThreadRow
{
    /// <summary>Stable key (row models are kept across rebuilds so containers are not recreated).</summary>
    public abstract string Key { get; }

    /// <summary>Set for rows added after the thread was shown: their first realization plays the arrival.</summary>
    public bool Fresh { get; set; }

    /// <summary>Bumped whenever a rebuild changes this row's derived state, so unchanged realized containers skip Refresh.</summary>
    public int Version { get; set; }
}

/// <summary>A day separator ("Today", "Yesterday", "Monday", "Mon, Oct 12").</summary>
internal sealed class ChatThreadDayRow(DateOnly day) : ChatThreadRow
{
    private DateOnly _labelToday;
    private TimeZoneInfo? _labelZone;
    private System.Globalization.CultureInfo? _labelCulture;
    private ChatThreadLabels? _labelSource;
    private bool _hasCachedLabel;

    public DateOnly Day { get; } = day;

    /// <summary>A moment of that day (for formatting the label).</summary>
    public DateTimeOffset Sample { get; set; }

    public string Label { get; set; } = string.Empty;

    /// <summary>The first row of the list (4px on top instead of 20px).</summary>
    public bool IsFirst { get; set; }

    public override string Key { get; } = "day-" + day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    public bool HasLabelFor(DateOnly today, TimeZoneInfo zone, System.Globalization.CultureInfo culture, ChatThreadLabels labels) =>
        _hasCachedLabel && _labelToday == today && ReferenceEquals(_labelZone, zone) && ReferenceEquals(_labelCulture, culture) && ReferenceEquals(_labelSource, labels);

    public void CacheLabel(string label, DateOnly today, TimeZoneInfo zone, System.Globalization.CultureInfo culture, ChatThreadLabels labels)
    {
        Label = label;
        _labelToday = today;
        _labelZone = zone;
        _labelCulture = culture;
        _labelSource = labels;
        _hasCachedLabel = true;
    }
}

/// <summary>A message with its place in its group.</summary>
internal sealed class ChatThreadMessageRow(ChatMessage message) : ChatThreadRow
{
    private DateTimeOffset _dayAt;
    private TimeZoneInfo? _dayZone;
    private DateOnly _day;
    private string? _sniffedText;
    private bool _sniffedMarkdown;

    public ChatMessage Message { get; } = message;

    /// <summary>
    /// Whether the message's text has Markdown syntax (<see cref="ChatThreadMarkdownSniffer"/>), decided once per text:
    /// the sniff splits the text into lines, and every refresh of the row asks.
    /// </summary>
    public bool HasMarkdown(string? text)
    {
        if (!ReferenceEquals(text, _sniffedText))
        {
            _sniffedText = text;
            _sniffedMarkdown = ChatThreadMarkdownSniffer.HasMarkdown(text);
        }
        return _sniffedMarkdown;
    }

    /// <summary>
    /// The calendar day of the message in <paramref name="zone"/>, converted once per (time, zone): a rebuild asks for
    /// every message's day several times (its own and as its neighbors'), and the conversion is the costly part.
    /// </summary>
    public DateOnly DayIn(TimeZoneInfo zone)
    {
        var at = Message.CreatedAt;
        if (_dayZone is null || !ReferenceEquals(zone, _dayZone) || at != _dayAt)
        {
            _dayAt = at;
            _dayZone = zone;
            _day = ActivityTime.DayOf(at, zone);
        }
        return _day;
    }

    public ChatParticipant Author { get; set; } = new();

    /// <summary>Written by the current user (right side, accent bubble).</summary>
    public bool Mine { get; set; }

    /// <summary>Opens a group (meta line, 14px above).</summary>
    public bool First { get; set; }

    /// <summary>Closes a group (portrait in the gutter).</summary>
    public bool Last { get; set; }

    /// <summary>Directly under a day separator (10px above).</summary>
    public bool AfterDay { get; set; }

    /// <summary>Index of the message in the thread.</summary>
    public int Index { get; set; }

    /// <summary>Participants whose last read message this is (their receipts sit under it).</summary>
    public IReadOnlyList<ChatParticipant> Readers { get; set; } = Array.Empty<ChatParticipant>();

    /// <summary>The current user's last message: shows its delivery status.</summary>
    public bool ShowsStatus { get; set; }

    /// <summary>The status shown (failed and sending win; a receipt on or after it reads as read).</summary>
    public ChatMessageStatus Status { get; set; }

    public override string Key => Message.Id;
}

/// <summary>The typing indicator row (the first typer's portrait and breathing dots).</summary>
internal sealed class ChatThreadTypingRow : ChatThreadRow
{
    public const string RowKey = "\u0001typing";

    public ChatParticipant Typer { get; set; } = new();

    /// <summary>True while it plays its exit before it is removed.</summary>
    public bool Leaving { get; set; }

    public override string Key => RowKey;
}
