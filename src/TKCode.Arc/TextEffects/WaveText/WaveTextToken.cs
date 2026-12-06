namespace TKCode.Arc;

[ControlDesignToken]
internal sealed class WaveTextToken : AbstractControlDesignToken
{
    /// <summary>Line height of headings (leading-display).</summary>
    public double HeadingLeading { get; set; }

    /// <summary>Line height of paragraphs (leading-body).</summary>
    public double ParagraphLeading { get; set; }

    /// <summary>Default peak lift as a fraction of the font size (Arc: 0.4em).</summary>
    public double DefaultAmplitude { get; set; }

    /// <summary>Default delay between neighbouring letters (Arc: 32ms).</summary>
    public TimeSpan DefaultStagger { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        HeadingLeading = 1.1;
        ParagraphLeading = 1.4;
        DefaultAmplitude = 0.4;
        DefaultStagger = TimeSpan.FromMilliseconds(32);
    }
}
