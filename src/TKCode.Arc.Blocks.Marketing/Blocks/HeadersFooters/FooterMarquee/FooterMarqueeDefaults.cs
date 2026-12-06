namespace TKCode.Arc;

/// <summary>
/// Built-in editorial sample data for <see cref="FooterMarquee"/> so a zero-configuration footer renders with balanced
/// columns, legal links, headquarters clock and copyright line.
/// </summary>
internal static class FooterMarqueeDefaults
{
    /// <summary>Default display wordmark shown beside the brand star and across the marquee strip.</summary>
    public const string Wordmark = "Northwind";

    /// <summary>Default short positioning line shown beneath the brand mark.</summary>
    public const string Tagline = "Operations software for teams that move physical things.";

    /// <summary>Default company name used in the copyright line.</summary>
    public const string Company = "Northwind Labs";

    /// <summary>Default separator between wordmark copies (rendered as a rotating editorial 4-point star).</summary>
    public const string SeparatorText = "✦";

    /// <summary>Default copyright line computed for the current year.</summary>
    public static string Copyright => $"© {DateTime.Now.Year} {Company}";

    /// <summary>Creates the default headquarters location (Zurich, Europe/Zurich).</summary>
    public static FooterMarqueeLocation CreateLocation() => new("Zurich", "Europe/Zurich");

    /// <summary>Default four navigation columns displayed when <see cref="FooterMarquee.Columns"/> is null.</summary>
    public static readonly FooterMarqueeColumn[] Columns =
    [
        new(
            "Product",
            new("Dispatch", "/dispatch"),
            new("Inventory", "/inventory"),
            new("Routes", "/routes", badge: "New"),
            new("Integrations", "/integrations"),
            new("Changelog", "/changelog")),
        new(
            "Solutions",
            new("Warehousing", "/solutions/warehousing"),
            new("Cold chain", "/solutions/cold-chain"),
            new("Field fleet", "/solutions/field-fleet"),
            new("Customs", "/solutions/customs")),
        new(
            "Resources",
            new("Documentation", "/docs"),
            new("API reference", "/docs/api"),
            new("System guides", "/guides"),
            new("Status", "https://status.northwind.example", isExternal: true)),
        new(
            "Company",
            new("About", "/about"),
            new("Customers", "/customers"),
            new("Careers", "/careers", badge: "Hiring"),
            new("Partner portal", "https://partners.northwind.example", isExternal: true),
            new("Contact", "/contact"))
    ];

    /// <summary>Default legal links displayed beside the copyright when <see cref="FooterMarquee.LegalLinks"/> is null.</summary>
    public static readonly FooterMarqueeLink[] LegalLinks =
    [
        new("Privacy", "/privacy"),
        new("Terms", "/terms"),
        new("Security", "/security"),
        new("Cookies", "/cookies")
    ];
}
