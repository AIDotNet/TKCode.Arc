using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>
/// Flagship defaults and sample triage data for <see cref="AuroraHero"/> so zero-config renders a complete
/// dark/dawn launch screen with an active auto-routing triage workspace.
/// </summary>
internal static class AuroraHeroDefaults
{
    public const string Title = "Every issue finds its owner";
    public const string Description = "Incoming reports read the stack, trace code ownership and route to the right team before anyone opens the queue.";
    public const string BadgeText = "Auto-triage · Live code ownership";
    public const string PrimaryActionLabel = "Start free";
    public const string PrimaryDoneLabel = "Workspace ready";
    public const string SecondaryActionLabel = "File a test issue";
    public const string Footnote = "Free for teams up to 10. No card needed.";
    public const string SimulatedConfirmation = "Preview workspace ready — simulated in this demo.";
    public const string WindowTitle = "Halyard";
    public const string WorkspaceName = "Tidewater";
    public const string ShortcutKey = "C";
    public const string Label = "Aurora hero";
    public const int InitialRoutedToday = 37;
    public const int MaxVisibleRows = 9;

    public static readonly TimeSpan DefaultTriageInterval = TimeSpan.FromMilliseconds(3800);
    public static readonly TimeSpan DefaultRouteDelay = TimeSpan.FromMilliseconds(1800);
    public static readonly TimeSpan ReducedRouteDelay = TimeSpan.FromMilliseconds(600);
    public static readonly TimeSpan MinTriageInterval = TimeSpan.FromMilliseconds(200);

    /// <summary>Already-routed issues visible in the triage inbox on initial render (newest first).</summary>
    public static List<AuroraHeroTriageItem> CreateInitialRouted()
    {
        return
        [
            new AuroraHeroTriageItem
            {
                Id = "init-web-411",
                Key = "WEB-411",
                Title = "Command palette loses scroll lock after nested drawer closes",
                Team = "Web",
                TeamKey = "WEB",
                Priority = "High",
                Status = "Routed",
                Timestamp = "3m",
                AssigneeInitials = "MK",
                AssigneeName = "Maya Kim",
                IsRouted = true,
                Reasons =
                [
                    "Stack trace enters packages/ui/overlay/scroll-lock.ts",
                    "Web owns overlay focus traps in CODEOWNERS",
                    "Matches 2 recent regressions from release 2.14"
                ]
            },
            new AuroraHeroTriageItem
            {
                Id = "init-api-208",
                Key = "API-208",
                Title = "Webhook retries duplicate idempotency key under burst traffic",
                Team = "API",
                TeamKey = "API",
                Priority = "Urgent",
                Status = "Routed",
                Timestamp = "11m",
                AssigneeInitials = "SR",
                AssigneeName = "Soren Patel",
                IsRouted = true,
                Reasons =
                [
                    "Trace spans services/webhooks/dispatcher.go:142",
                    "Elevated 409 rate detected on eu-west delivery workers",
                    "Soren touched retry-key hashing 6 days ago"
                ]
            },
            new AuroraHeroTriageItem
            {
                Id = "init-inf-117",
                Key = "INF-117",
                Title = "Cold-start latency climbs on edge workers after region drain",
                Team = "Infra",
                TeamKey = "INF",
                Priority = "High",
                Status = "Routed",
                Timestamp = "24m",
                AssigneeInitials = "AL",
                AssigneeName = "Amara Lin",
                IsRouted = true,
                Reasons =
                [
                    "Telemetry spikes correlate with fra-02 failover window",
                    "Worker pool autoscaler belongs to Infra on-call",
                    "p99 exceeded 450 ms threshold for 4 minutes"
                ]
            },
            new AuroraHeroTriageItem
            {
                Id = "init-mob-086",
                Key = "MOB-086",
                Title = "Offline drafts drop inline attachments when session resumes",
                Team = "Mobile",
                TeamKey = "MOB",
                Priority = "Medium",
                Status = "Routed",
                Timestamp = "42m",
                AssigneeInitials = "DC",
                AssigneeName = "Devon Cruz",
                IsRouted = true,
                Reasons =
                [
                    "Crash log originates in sync/DraftStore.swift",
                    "Affects iOS 18 background reconnect queue",
                    "Mobile team owns local blob reconciliation"
                ]
            },
            new AuroraHeroTriageItem
            {
                Id = "init-web-410",
                Key = "WEB-410",
                Title = "Keyboard focus skips pinned filter chips in narrow split view",
                Team = "Web",
                TeamKey = "WEB",
                Priority = "Low",
                Status = "Routed",
                Timestamp = "1h",
                AssigneeInitials = "EL",
                AssigneeName = "Elin Strand",
                IsRouted = true,
                Reasons =
                [
                    "Component path matches src/filters/ChipRail.tsx",
                    "Tagged accessibility regression by automated audit",
                    "Routed to Web design-systems rotation"
                ]
            }
        ];
    }

    /// <summary>Incoming reports cycled through automatically or whenever a test issue is filed.</summary>
    public static List<AuroraHeroTriageItem> CreateIncomingQueue()
    {
        return
        [
            new AuroraHeroTriageItem
            {
                Id = "rep-web-token",
                Key = string.Empty,
                Title = "OAuth callback stalls when workspace slug contains uppercase letters",
                Team = "Web",
                TeamKey = "WEB",
                Priority = "Urgent",
                Status = "Queued",
                Timestamp = "Just now",
                AssigneeInitials = "MK",
                AssigneeName = "Maya Kim",
                IsRouted = false,
                Reasons =
                [
                    "Redirect guard fails in apps/web/auth/callback.ts",
                    "Workspace slug normalization owned by Web",
                    "14 affected sign-ins detected in last 5 minutes"
                ]
            },
            new AuroraHeroTriageItem
            {
                Id = "rep-api-cursor",
                Key = string.Empty,
                Title = "GraphQL pagination cursor skips boundary row on concurrent insert",
                Team = "API",
                TeamKey = "API",
                Priority = "High",
                Status = "Queued",
                Timestamp = "Just now",
                AssigneeInitials = "SR",
                AssigneeName = "Soren Patel",
                IsRouted = false,
                Reasons =
                [
                    "Query plan references cursor_encode in api/graph/issues.go",
                    "Tie-breaker column omitted on created_at index",
                    "Soren is primary reviewer for pagination resolvers"
                ]
            },
            new AuroraHeroTriageItem
            {
                Id = "rep-inf-tls",
                Key = string.Empty,
                Title = "Custom domain TLS renewal retries stall behind stale CNAME cache",
                Team = "Infra",
                TeamKey = "INF",
                Priority = "High",
                Status = "Queued",
                Timestamp = "Just now",
                AssigneeInitials = "AL",
                AssigneeName = "Amara Lin",
                IsRouted = false,
                Reasons =
                [
                    "Certificate controller logged ACME challenge timeout",
                    "DNS edge verifier owned by Infra reliability",
                    "Auto-escalated with 36h renewal headroom remaining"
                ]
            },
            new AuroraHeroTriageItem
            {
                Id = "rep-mob-push",
                Key = string.Empty,
                Title = "Push notifications open stale thread after switching accounts",
                Team = "Mobile",
                TeamKey = "MOB",
                Priority = "Medium",
                Status = "Queued",
                Timestamp = "Just now",
                AssigneeInitials = "DC",
                AssigneeName = "Devon Cruz",
                IsRouted = false,
                Reasons =
                [
                    "Deep-link router binds previous workspace token",
                    "Matches Mobile notification handoff module",
                    "Reproduced on Android 15 and iOS 18 builds"
                ]
            },
            new AuroraHeroTriageItem
            {
                Id = "rep-api-export",
                Key = string.Empty,
                Title = "CSV export truncates multi-line descriptions containing quotes",
                Team = "API",
                TeamKey = "API",
                Priority = "Medium",
                Status = "Queued",
                Timestamp = "Just now",
                AssigneeInitials = "NR",
                AssigneeName = "Nadia Rao",
                IsRouted = false,
                Reasons =
                [
                    "Serializer path points to services/export/csv_writer.go",
                    "RFC 4180 quote escaping missing on streamed chunks",
                    "Nadia owns reporting & bulk export pipelines"
                ]
            },
            new AuroraHeroTriageItem
            {
                Id = "rep-web-table",
                Key = string.Empty,
                Title = "Column resize handle drifts at 125% browser zoom on wide monitors",
                Team = "Web",
                TeamKey = "WEB",
                Priority = "Low",
                Status = "Queued",
                Timestamp = "Just now",
                AssigneeInitials = "EL",
                AssigneeName = "Elin Strand",
                IsRouted = false,
                Reasons =
                [
                    "Pointer offset read in packages/table/resize-bar.tsx",
                    "Sub-pixel DPR rounding mismatch under fractional scale",
                    "Assigned to Web table interactions owner"
                ]
            }
        ];
    }

    /// <summary>Derives a short 3-letter team key from an explicit team key, issue key prefix, or team name.</summary>
    public static string ResolveTeamKey(AuroraHeroTriageItem item)
    {
        if (!string.IsNullOrWhiteSpace(item.TeamKey))
        {
            return item.TeamKey.Trim().ToUpperInvariant();
        }
        if (!string.IsNullOrWhiteSpace(item.Key))
        {
            var dash = item.Key.IndexOf('-');
            if (dash > 0)
            {
                return item.Key[..dash].Trim().ToUpperInvariant();
            }
        }
        var team = (item.Team ?? string.Empty).Trim();
        if (team.Length == 0)
        {
            return "TRI";
        }
        Span<char> chars = stackalloc char[3];
        var len = 0;
        for (var i = 0; i < team.Length && len < 3; i++)
        {
            if (char.IsLetterOrDigit(team[i]))
            {
                chars[len++] = char.ToUpperInvariant(team[i]);
            }
        }
        return len > 0 ? new string(chars[..len]) : "TRI";
    }

    /// <summary>Deterministic OKLCH hue for a team dot so every team keeps a distinctive, harmonious jewel color.</summary>
    public static double ResolveTeamHue(string? team)
    {
        var normalized = (team ?? string.Empty).Trim();
        if (normalized.Equals("Web", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("Frontend", StringComparison.OrdinalIgnoreCase))
        {
            return 225;
        }
        if (normalized.Equals("API", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("Platform", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("Backend", StringComparison.OrdinalIgnoreCase))
        {
            return 288;
        }
        if (normalized.Equals("Infra", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("Infrastructure", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("SRE", StringComparison.OrdinalIgnoreCase))
        {
            return 162;
        }
        if (normalized.Equals("Mobile", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("iOS", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("Android", StringComparison.OrdinalIgnoreCase))
        {
            return 42;
        }
        // FNV-1a hash into a clean set of high-legibility hues.
        var h = 2166136261u;
        foreach (var ch in normalized.ToUpperInvariant())
        {
            h ^= ch;
            h = unchecked(h * 16777619u);
        }
        double[] palette = [195, 265, 148, 325, 48, 225];
        return palette[h % (uint)palette.Length];
    }

    /// <summary>Computes a readable team dot color from its OKLCH hue for dark or light appearance.</summary>
    public static Color TeamDotColor(double hue, bool isDark)
        => Oklch.ToColor(isDark ? 0.76 : 0.56, isDark ? 0.16 : 0.17, hue);

    /// <summary>Maps priority text to an Arc <see cref="BadgeTone"/>.</summary>
    public static BadgeTone PriorityTone(string? priority)
    {
        if (string.IsNullOrWhiteSpace(priority))
        {
            return BadgeTone.Neutral;
        }
        if (priority.Equals("Urgent", StringComparison.OrdinalIgnoreCase)
            || priority.Equals("Critical", StringComparison.OrdinalIgnoreCase)
            || priority.Equals("P0", StringComparison.OrdinalIgnoreCase))
        {
            return BadgeTone.Danger;
        }
        if (priority.Equals("High", StringComparison.OrdinalIgnoreCase)
            || priority.Equals("P1", StringComparison.OrdinalIgnoreCase))
        {
            return BadgeTone.Warning;
        }
        if (priority.Equals("Medium", StringComparison.OrdinalIgnoreCase)
            || priority.Equals("Normal", StringComparison.OrdinalIgnoreCase)
            || priority.Equals("P2", StringComparison.OrdinalIgnoreCase))
        {
            return BadgeTone.Info;
        }
        return BadgeTone.Neutral;
    }

    /// <summary>Formats a display name so <see cref="Avatar.ComputeInitials"/> preserves explicit 2-letter initials.</summary>
    public static string FormatAvatarDisplayName(AuroraHeroTriageItem item)
    {
        if (!string.IsNullOrWhiteSpace(item.AssigneeName))
        {
            return item.AssigneeName.Trim();
        }
        var initials = (item.AssigneeInitials ?? string.Empty).Trim();
        if (initials.Length >= 2 && !initials.Contains(' '))
        {
            return $"{initials[0]} {initials[1]}";
        }
        return initials.Length > 0 ? initials : "A T";
    }

    /// <summary>Builds concise fallback routing reasons when a custom item did not specify explicit reasons.</summary>
    public static IReadOnlyList<string> ResolveReasons(AuroraHeroTriageItem item)
    {
        if (item.Reasons is { Count: > 0 } reasons)
        {
            var list = new List<string>(reasons.Count);
            foreach (var r in reasons)
            {
                if (!string.IsNullOrWhiteSpace(r))
                {
                    list.Add(r);
                }
            }
            if (list.Count > 0)
            {
                return list;
            }
        }
        var team = string.IsNullOrWhiteSpace(item.Team) ? "Core" : item.Team;
        var priority = string.IsNullOrWhiteSpace(item.Priority) ? "Medium" : item.Priority;
        var owner = !string.IsNullOrWhiteSpace(item.AssigneeName)
            ? item.AssigneeName
            : !string.IsNullOrWhiteSpace(item.AssigneeInitials) ? item.AssigneeInitials : "on-call owner";
        return
        [
            $"Code ownership matched {team} repository rules",
            $"Classified {priority} priority from impact signals",
            $"Assigned directly to {owner} in active rotation"
        ];
    }
}
