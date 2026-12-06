using Avalonia.Interactivity;

namespace TKCode.Arc;

/// <summary>
/// A triage item shown in the live product inbox of an <see cref="AuroraHero"/>.
/// Items with <see cref="IsRouted"/> set to <c>true</c> populate the inbox immediately; items with
/// <see cref="IsRouted"/> set to <c>false</c> form the incoming report queue routed automatically or on demand.
/// </summary>
public sealed class AuroraHeroTriageItem
{
    /// <summary>Stable identifier of the triage item.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Issue key assigned after routing, such as <c>WEB-412</c> or <c>API-209</c>.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Short summary of the incoming report or issue.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Destination team that owns the affected code, such as <c>Web</c> or <c>Platform</c>.</summary>
    public string Team { get; set; } = string.Empty;

    /// <summary>Priority label shown as a badge, such as <c>Urgent</c>, <c>High</c>, <c>Medium</c> or <c>Low</c>.</summary>
    public string Priority { get; set; } = "Medium";

    /// <summary>Current triage state, such as <c>Queued</c>, <c>Routing</c> or <c>Routed</c>.</summary>
    public string Status { get; set; } = "Queued";

    /// <summary>Relative arrival age displayed in the row, such as <c>Just now</c>, <c>4m</c> or <c>18m</c>.</summary>
    public string Timestamp { get; set; } = "Just now";

    /// <summary>Two-letter initials of the assigned owner, such as <c>MK</c>.</summary>
    public string AssigneeInitials { get; set; } = string.Empty;

    /// <summary>Optional full display name of the assigned owner shown in the detail pane and avatar.</summary>
    public string? AssigneeName { get; set; }

    /// <summary>Optional short team identifier prefix such as <c>WEB</c> or <c>API</c>; inferred when omitted.</summary>
    public string? TeamKey { get; set; }

    /// <summary>Optional two or three short reasons explaining why the report routed to its team.</summary>
    public IList<string>? Reasons { get; set; }

    /// <summary>Whether this item has already been analyzed and routed to a team.</summary>
    public bool IsRouted { get; set; }

    /// <summary>Creates a working copy so routing and resetting never mutate the caller's collection items.</summary>
    internal AuroraHeroTriageItem Clone()
    {
        return new AuroraHeroTriageItem
        {
            Id = Id,
            Key = Key,
            Title = Title,
            Team = Team,
            Priority = Priority,
            Status = Status,
            Timestamp = Timestamp,
            AssigneeInitials = AssigneeInitials,
            AssigneeName = AssigneeName,
            TeamKey = TeamKey,
            Reasons = Reasons is { Count: > 0 } reasons ? new List<string>(reasons) : null,
            IsRouted = IsRouted
        };
    }
}

/// <summary>Event arguments raised when an <see cref="AuroraHero"/> finishes routing an incoming report to a team.</summary>
public sealed class AuroraHeroRoutedEventArgs : RoutedEventArgs
{
    /// <summary>Creates arguments for a routed triage item.</summary>
    /// <param name="routedEvent">The <see cref="AuroraHero.TriageItemRoutedEvent"/> identifier.</param>
    /// <param name="item">The triage item after routing completed.</param>
    /// <param name="routedCount">The updated cumulative count of routed issues.</param>
    public AuroraHeroRoutedEventArgs(RoutedEvent routedEvent, AuroraHeroTriageItem item, int routedCount)
        : base(routedEvent)
    {
        Item = item;
        RoutedCount = routedCount;
    }

    /// <summary>The triage item that was routed, with its assigned key, team, status and owner populated.</summary>
    public AuroraHeroTriageItem Item { get; }

    /// <summary>Total routed count displayed by the product window counter after this item completed.</summary>
    public int RoutedCount { get; }
}

/// <summary>Team entry rendered in the product window sidebar with its identifier key, hue and live routed count.</summary>
internal sealed class AuroraTeamSummary
{
    public required string Name { get; init; }

    public required string Key { get; init; }

    public required double Hue { get; init; }

    public int Count { get; set; }
}
