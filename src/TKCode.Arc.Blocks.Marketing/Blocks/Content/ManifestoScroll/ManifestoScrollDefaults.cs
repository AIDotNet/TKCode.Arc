namespace TKCode.Arc;

/// <summary>
/// Built-in original editorial copy and calligraphic signature SVG path used by <see cref="ManifestoScroll"/> when no
/// custom content is configured.
/// </summary>
internal static class ManifestoScrollDefaults
{
    /// <summary>Default eyebrow label above the manifesto.</summary>
    public const string DefaultLabel = "Manifesto";

    /// <summary>Default signatory name shown under the drawn signature.</summary>
    public const string DefaultAuthorName = "Elena Vance";

    /// <summary>Default signatory role shown alongside or beneath the name.</summary>
    public const string DefaultAuthorRole = "Founder, Northstar Studio";

    /// <summary>
    /// Flowing three-stroke calligraphic signature in a 220x64 coordinate space: capital flourish into cursive first
    /// name, lifted pen into surname sweep, and a decisive trailing underline flourish.
    /// </summary>
    public const string DefaultSignaturePath =
        "M 14 44 C 12 24, 24 10, 38 11 C 46 12, 46 21, 35 26 C 24 31, 18 33, 30 33 " +
        "C 38 33, 42 36, 36 42 C 28 49, 14 49, 20 42 C 28 33, 44 18, 52 14 " +
        "C 55 12, 53 26, 48 39 C 46 44, 52 45, 58 37 C 63 31, 67 30, 65 36 " +
        "C 63 42, 69 42, 75 35 C 80 29, 85 29, 84 36 C 83 41, 88 42, 95 35 " +
        "C 101 29, 108 30, 105 37 C 103 42, 110 42, 118 34 " +
        "M 124 20 C 128 31, 132 43, 136 44 C 141 44, 150 25, 160 14 " +
        "C 156 26, 151 39, 156 41 C 161 43, 168 32, 174 32 C 179 32, 177 40, 183 40 " +
        "C 189 40, 196 31, 206 32 C 212 33, 214 36, 208 39 " +
        "M 24 54 C 76 50, 146 49, 198 52";

    /// <summary>Cached read-only default sentences (~38 words across four balanced editorial beats).</summary>
    public static readonly IReadOnlyList<ManifestoSentence> DefaultSentences = CreateSentences();

    /// <summary>Creates a fresh array of the default sample manifesto sentences.</summary>
    public static ManifestoSentence[] CreateSentences() =>
    [
        new("Software should feel *considered,* never merely assembled.", label: "Craft"),
        new("Every millisecond of hesitation is a *quiet tax* on attention.", label: "Speed"),
        new("We build small, sharp tools for teams who *care about the work.*", label: "Focus"),
        new("Less noise, clearer defaults, and *nothing in the way.*", label: "Clarity")
    ];
}
