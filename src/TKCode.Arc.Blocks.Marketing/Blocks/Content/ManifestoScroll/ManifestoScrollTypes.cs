using Avalonia.Interactivity;

namespace TKCode.Arc;

/// <summary>
/// One sentence in a <see cref="ManifestoScroll"/> editorial manifesto.
/// Wrap any phrase in asterisks inside <see cref="Text"/> (for example <c>"We build for people who *ship.*"</c>),
/// set <see cref="Highlight"/>, or list terms in <see cref="EmphasisWords"/> to keep those words illuminated in the
/// highlight accent color once the sentence locks.
/// </summary>
public sealed class ManifestoSentence
{
    /// <summary>Creates an empty manifesto sentence.</summary>
    public ManifestoSentence()
    {
    }

    /// <summary>Creates a manifesto sentence with text, optional highlight phrase and optional section label.</summary>
    /// <param name="text">The sentence text; phrases wrapped in asterisks (<c>*...*</c>) stay highlighted after lock.</param>
    /// <param name="highlight">Optional phrase within <paramref name="text"/> to keep highlighted after lock.</param>
    /// <param name="label">Optional short label identifying the sentence on the progress rail or for accessibility.</param>
    public ManifestoSentence(string text, string? highlight = null, string? label = null)
    {
        Text = text ?? string.Empty;
        Highlight = highlight;
        Label = label;
    }

    /// <summary>
    /// The sentence text in reading order. Phrases surrounded by single asterisks (for example
    /// <c>"Software should feel *considered,* never merely assembled."</c>) are stripped of their asterisks when rendered
    /// and remain illuminated in the highlight ink after the sentence locks.
    /// </summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Optional phrase within <see cref="Text"/> to keep highlighted in accent ink after the sentence locks, in addition
    /// to any asterisk-marked phrases inside <see cref="Text"/>.
    /// </summary>
    public string? Highlight { get; set; }

    /// <summary>
    /// Optional collection of individual words or short terms within <see cref="Text"/> to keep highlighted in accent ink
    /// after the sentence locks.
    /// </summary>
    public IList<string>? EmphasisWords { get; set; }

    /// <summary>
    /// Optional short label or chapter tag for the sentence (for example <c>"Craft"</c> or <c>"01"</c>), used in
    /// accessibility metadata and rail announcements.
    /// </summary>
    public string? Label { get; set; }

    /// <summary>
    /// Whether this sentence participates in the manifesto reading flow (default <c>true</c>). Hidden sentences are
    /// skipped when laying out words and computing scroll slices.
    /// </summary>
    public bool IsVisible { get; set; } = true;
}

/// <summary>Arguments of <see cref="ManifestoScroll.ActiveSentenceChanged"/>.</summary>
public sealed class ManifestoSentenceChangedEventArgs : RoutedEventArgs
{
    /// <summary>Creates the arguments for an active-sentence change.</summary>
    /// <param name="routedEvent">The routed event identifier.</param>
    /// <param name="oldIndex">The previously active sentence index, or <c>-1</c> if none.</param>
    /// <param name="newIndex">The newly active sentence index, or <c>-1</c> if none.</param>
    /// <param name="sentence">The newly active sentence, or <c>null</c> when no sentences are visible.</param>
    /// <param name="lockedCount">The number of sentences currently locked in full legibility.</param>
    public ManifestoSentenceChangedEventArgs(
        RoutedEvent routedEvent,
        int oldIndex,
        int newIndex,
        ManifestoSentence? sentence,
        int lockedCount)
        : base(routedEvent)
    {
        OldIndex = oldIndex;
        NewIndex = newIndex;
        Sentence = sentence;
        LockedCount = lockedCount;
    }

    /// <summary>The previously active sentence index, or <c>-1</c> if none was active.</summary>
    public int OldIndex { get; }

    /// <summary>The newly active sentence index, or <c>-1</c> when no sentences are visible.</summary>
    public int NewIndex { get; }

    /// <summary>The sentence that became active, or <c>null</c> when no sentences are visible.</summary>
    public ManifestoSentence? Sentence { get; }

    /// <summary>The count of sentences currently locked at full contrast.</summary>
    public int LockedCount { get; }
}

/// <summary>Arguments of <see cref="ManifestoScroll.SignatureCompleted"/>.</summary>
public sealed class ManifestoSignatureCompletedEventArgs : RoutedEventArgs
{
    /// <summary>Creates the arguments for signature completion.</summary>
    /// <param name="routedEvent">The routed event identifier.</param>
    /// <param name="authorName">The signatory's display name.</param>
    /// <param name="authorRole">The signatory's role or title.</param>
    public ManifestoSignatureCompletedEventArgs(RoutedEvent routedEvent, string? authorName, string? authorRole)
        : base(routedEvent)
    {
        AuthorName = authorName;
        AuthorRole = authorRole;
    }

    /// <summary>The signatory's display name shown beneath the signature.</summary>
    public string? AuthorName { get; }

    /// <summary>The signatory's role or organization shown beneath the signature.</summary>
    public string? AuthorRole { get; }
}
