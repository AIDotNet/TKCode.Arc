using Avalonia.Collections;

namespace TKCode.Arc;

/// <summary>Built-in sample offices shown by <see cref="OfficesMap"/> when <see cref="OfficesMap.Offices"/> is null.</summary>
internal static class OfficesMapDefaults
{
    public static IReadOnlyList<OfficeLocation> Create() =>
    [
        new OfficeLocation
        {
            Id = "san-francisco",
            City = "San Francisco",
            Country = "United States",
            Address = "548 Market St, Suite 410",
            Latitude = 37.7749,
            Longitude = -122.4194,
            TimeZoneId = "America/Los_Angeles",
            UtcOffset = TimeSpan.FromHours(-8),
            Headcount = 42,
            IsHeadquarters = true,
            LabelSide = OfficeLabelSide.Left,
            Note = "Headquarters — core engineering, product & design systems",
            ActionLabel = "Open roles in SF",
            Members = new AvaloniaList<OfficeTeamMember>
            {
                new("Maya Chen", "VP Engineering"),
                new("Devon Brooks", "Staff Designer"),
                new("Arjun Mehta", "Platform Lead"),
                new("Clara Osei", "Product Manager"),
                new("Lucas Meyer", "Security Engineer")
            }
        },
        new OfficeLocation
        {
            Id = "new-york",
            City = "New York",
            Country = "United States",
            Address = "228 Park Ave S, Floor 9",
            Latitude = 40.7128,
            Longitude = -74.0060,
            TimeZoneId = "America/New_York",
            UtcOffset = TimeSpan.FromHours(-5),
            Headcount = 29,
            LabelSide = OfficeLabelSide.Right,
            Note = "Enterprise partnerships, solutions engineering & finance",
            ActionLabel = "Open roles in NYC",
            Members = new AvaloniaList<OfficeTeamMember>
            {
                new("Nadia Al-Mansoor", "Head of Revenue"),
                new("Eliot Park", "Solutions Architect"),
                new("Hannah Reyes", "Enterprise Lead"),
                new("Tomas Novak", "Finance Director")
            }
        },
        new OfficeLocation
        {
            Id = "london",
            City = "London",
            Country = "United Kingdom",
            Address = "14 Clerkenwell Green, EC1R",
            Latitude = 51.5074,
            Longitude = -0.1278,
            TimeZoneId = "Europe/London",
            UtcOffset = TimeSpan.Zero,
            Headcount = 34,
            LabelSide = OfficeLabelSide.Left,
            Note = "EMEA hub — runtime engineering, developer experience & brand",
            ActionLabel = "Open roles in London",
            Members = new AvaloniaList<OfficeTeamMember>
            {
                new("Freya Lindholm", "Engineering Manager"),
                new("Callum Reid", "Brand Director"),
                new("Amara Nwosu", "Developer Advocate"),
                new("Oliver Bennett", "Frontend Engineer")
            }
        },
        new OfficeLocation
        {
            Id = "berlin",
            City = "Berlin",
            Country = "Germany",
            Address = "Torstraße 109, Mitte",
            Latitude = 52.5200,
            Longitude = 13.4050,
            TimeZoneId = "Europe/Berlin",
            UtcOffset = TimeSpan.FromHours(1),
            Headcount = 21,
            LabelSide = OfficeLabelSide.Right,
            Note = "Distributed systems, data infrastructure & developer tools",
            ActionLabel = "Open roles in Berlin",
            Members = new AvaloniaList<OfficeTeamMember>
            {
                new("Jonas Richter", "Systems Architect"),
                new("Mina Kovacs", "Infrastructure Lead"),
                new("Soren Dahl", "Compiler Engineer"),
                new("Leila Farah", "Technical Writer")
            }
        },
        new OfficeLocation
        {
            Id = "tokyo",
            City = "Tokyo",
            Country = "Japan",
            Address = "2-15-1 Shibuya, Shibuya-ku",
            Latitude = 35.6762,
            Longitude = 139.6503,
            TimeZoneId = "Asia/Tokyo",
            UtcOffset = TimeSpan.FromHours(9),
            Headcount = 18,
            LabelSide = OfficeLabelSide.Right,
            Note = "APAC design engineering, localization & partner ecosystem",
            ActionLabel = "Open roles in Tokyo",
            Members = new AvaloniaList<OfficeTeamMember>
            {
                new("Kenji Takahashi", "Principal Engineer"),
                new("Yuki Watanabe", "Interaction Designer"),
                new("Ren Sato", "Partner Engineer")
            }
        },
        new OfficeLocation
        {
            Id = "sydney",
            City = "Sydney",
            Country = "Australia",
            Address = "180 George St, Level 24",
            Latitude = -33.8688,
            Longitude = 151.2093,
            TimeZoneId = "Australia/Sydney",
            UtcOffset = TimeSpan.FromHours(10),
            Headcount = 14,
            LabelSide = OfficeLabelSide.Left,
            Note = "Cloud operations, reliability engineering & APAC support",
            ActionLabel = "Open roles in Sydney",
            Members = new AvaloniaList<OfficeTeamMember>
            {
                new("Tessa Gallagher", "Site Reliability Lead"),
                new("Liam Patel", "Cloud Engineer"),
                new("Chloe Nguyen", "Customer Success")
            }
        }
    ];
}
