using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>
/// Curated sample companies shown by <see cref="LogoField"/> when <see cref="LogoField.Items"/> is <see langword="null"/>.
/// Every company, quote and geometric mark is fictional and must not imply real-world endorsement.
/// </summary>
internal static class LogoFieldDefaults
{
    public static IReadOnlyList<LogoFieldItem> Create() =>
    [
        new()
        {
            Id = "veloce",
            Name = "Veloce",
            BrandColor = Color.Parse("#4F6BED"),
            IconPath = "M12 2a10 10 0 1 0 0 20 10 10 0 0 0 0-20zm0 5a5 5 0 1 1 0 10 5 5 0 0 1 0-10z",
            MetricValue = "3.4×",
            MetricLabel = "faster release cadence",
            Quote = "We moved our entire design system onto one token pipeline and cut weekly UI regression triage to almost zero.",
            AuthorName = "Maya Lindholm",
            AuthorRole = "VP of Engineering, Veloce",
            Summary = "Consolidated 14 frontend repositories into a unified cross-platform component kit in six weeks.",
            Url = "https://example.com/customers/veloce"
        },
        new()
        {
            Id = "kestrel",
            Name = "Kestrel",
            BrandColor = Color.Parse("#10B981"),
            IconPath = "M12 2L22 20H15.5L12 13.2L8.5 20H2L12 2Z",
            MetricValue = "-64%",
            MetricLabel = "median build latency",
            Quote = "Every screen feels instantaneous now. Designers inspect live components instead of static redlines.",
            AuthorName = "Devon Okafor",
            AuthorRole = "Staff Frontend Architect, Kestrel",
            Summary = "Rebuilt their real-time telemetry workspace with zero-allocation rendering and native keyboard navigation.",
            Url = "https://example.com/customers/kestrel"
        },
        new()
        {
            Id = "solstice",
            Name = "Solstice",
            BrandColor = Color.Parse("#F59E0B"),
            IconPath = "M12 1L14.8 9.2L23 12L14.8 14.8L12 23L9.2 14.8L1 12L9.2 9.2Z",
            MetricValue = "99.98%",
            MetricLabel = "accessibility audit score",
            Quote = "Keyboard focus, reduced motion, and dark mode worked out of the box without a single bespoke hack.",
            AuthorName = "Elena Vasquez",
            AuthorRole = "Head of Design Systems, Solstice",
            Summary = "Standardized WCAG AA compliance across more than 40 customer-facing billing and onboarding flows.",
            Url = "https://example.com/customers/solstice"
        },
        new()
        {
            Id = "meridian",
            Name = "Meridian",
            BrandColor = Color.Parse("#8B5CF6"),
            IconPath = "M12 2L22 12L12 22L2 12ZM12 7.5L7.5 12L12 16.5L16.5 12Z",
            MetricValue = "4.2×",
            MetricLabel = "higher trial conversion",
            Quote = "Interactive marketing blocks turned our launch page from a static brochure into a live product tour.",
            AuthorName = "Kenji Takahashi",
            AuthorRole = "Director of Product Growth, Meridian",
            Summary = "Replaced static screenshots on landing pages with interactive pricing and social proof modules.",
            Url = "https://example.com/customers/meridian"
        },
        new()
        {
            Id = "coraline",
            Name = "Coraline",
            BrandColor = Color.Parse("#EF4444"),
            IconPath = "M4 4h7v7H4zM13 4h7v7h-7zM4 13h7v7H4zM16.5 13a3.5 3.5 0 1 0 0 7 3.5 3.5 0 0 0 0-7z",
            MetricValue = "18 hrs",
            MetricLabel = "saved per sprint",
            Quote = "Our product squads ship polished surfaces on day one instead of rewriting modals and tables every quarter.",
            AuthorName = "Claire Beaumont",
            AuthorRole = "Design Lead, Coraline",
            Summary = "Adopted shared semantic tokens across desktop and web clients to keep brand updates single-source.",
            Url = "https://example.com/customers/coraline"
        },
        new()
        {
            Id = "northstar",
            Name = "Northstar",
            BrandColor = Color.Parse("#06B6D4"),
            IconPath = "M12 2L20 7V17L12 22L4 17V7ZM12 6.2L7.5 9V15L12 17.8L16.5 15V9Z",
            MetricValue = "60 fps",
            MetricLabel = "sustained on entry laptops",
            Quote = "Even with dense data grids and live motion on screen, frame pacing stays rock solid.",
            AuthorName = "Soren Halvorsen",
            AuthorRole = "Principal Client Engineer, Northstar",
            Summary = "Migrated a legacy analytics desktop suite to transform-only spring transitions.",
            Url = "https://example.com/customers/northstar"
        },
        new()
        {
            Id = "bramble",
            Name = "Bramble",
            BrandColor = Color.Parse("#EC4899"),
            IconPath = "M4 5H13V10H4ZM11 14H20V19H11ZM8 10H16V14H8Z",
            MetricValue = "-48%",
            MetricLabel = "engineer onboarding time",
            Quote = "New hires read one component guide and ship production UI before their first Friday.",
            AuthorName = "Nadia Benali",
            AuthorRole = "Engineering Manager, Bramble",
            Summary = "Cut frontend onboarding from three weeks to four days with predictable API conventions.",
            Url = "https://example.com/customers/bramble"
        },
        new()
        {
            Id = "cinder",
            Name = "Cinder",
            BrandColor = Color.Parse("#F97316"),
            IconPath = "M12 3L21 11H16L12 7.2L8 11H3ZM12 11L21 19H16L12 15.2L8 19H3Z",
            MetricValue = "2.8M",
            MetricLabel = "daily active workspaces",
            Quote = "Theme switching between light, dark, and high-contrast modes takes milliseconds with zero flicker.",
            AuthorName = "Tomasz Kowalski",
            AuthorRole = "Platform Lead, Cinder",
            Summary = "Rolled out dynamic enterprise brand themes to thousands of customer workspaces.",
            Url = "https://example.com/customers/cinder"
        },
        new()
        {
            Id = "halcyon",
            Name = "Halcyon",
            BrandColor = Color.Parse("#3B82F6"),
            IconPath = "M3 5H21V9H3ZM3 11H15V15H3ZM3 17H21V21H3Z",
            MetricValue = "94%",
            MetricLabel = "developer satisfaction",
            Quote = "Native AOT compatibility without runtime reflection eliminated our startup bottleneck overnight.",
            AuthorName = "Priya Subramanian",
            AuthorRole = "CTO, Halcyon",
            Summary = "Trimmed standalone client bundle size by 41% while adding interactive previews.",
            Url = "https://example.com/customers/halcyon"
        },
        new()
        {
            Id = "trellis",
            Name = "Trellis",
            BrandColor = Color.Parse("#14B8A6"),
            IconPath = "M9 2H15V9H22V15H15V22H9V15H2V9H9Z",
            MetricValue = "5×",
            MetricLabel = "faster theme prototyping",
            Quote = "Adjusting accent hues and corner radius globally lets clients preview white-label builds live.",
            AuthorName = "Hannah Lindstrom",
            AuthorRole = "Creative Director, Trellis",
            Summary = "Built an interactive brand studio on top of OKLCH palette generation and semantic tokens.",
            Url = "https://example.com/customers/trellis"
        },
        new()
        {
            Id = "oakhaven",
            Name = "Oakhaven",
            BrandColor = Color.Parse("#6366F1"),
            IconPath = "M3 4H9V20H3ZM11 9H15V20H11ZM17 4H21V20H17Z",
            MetricValue = "-71%",
            MetricLabel = "UI defect support tickets",
            Quote = "Consistent focus rings, keyboard shortcuts, and screen-reader labels resolved our top enterprise requests.",
            AuthorName = "Marcus Vance",
            AuthorRole = "VP of Customer Engineering, Oakhaven",
            Summary = "Passed enterprise accessibility reviews across all financial operations dashboards.",
            Url = "https://example.com/customers/oakhaven"
        },
        new()
        {
            Id = "loomis",
            Name = "Loomis",
            BrandColor = Color.Parse("#A855F7"),
            IconPath = "M12 2a10 10 0 0 1 10 10h-5a5 5 0 0 0-5-5zM12 22a10 10 0 0 1-10-10h5a5 5 0 0 0 5 5z",
            MetricValue = "12 ms",
            MetricLabel = "p99 interaction response",
            Quote = "Motion feels physically grounded rather than decorative — users notice the craft immediately.",
            AuthorName = "Sofia Alverez",
            AuthorRole = "Founding Designer, Loomis",
            Summary = "Shipped a flagship creative studio application with unified spring physics and crisp vector typography.",
            Url = "https://example.com/customers/loomis"
        }
    ];
}
