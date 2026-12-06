using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// Content parsing, balanced editorial typography layout, cached <see cref="TextLayout"/> management and flattened
/// signature path geometry for <see cref="ManifestoScroll"/>.
/// </summary>
public partial class ManifestoScroll
{
    private const double DefaultTextEnd = 0.76;
    private const double DefaultSignatureStart = 0.76;
    private const double DefaultSignatureEnd = 0.94;
    private const double DefaultBylineStart = 0.86;
    private const double DefaultBylineEnd = 0.98;

    internal readonly record struct SentenceSlice(
        int SentenceIndex,
        ManifestoSentence Sentence,
        string CleanText,
        double Start,
        double End,
        int WordStart,
        int WordCount);

    private sealed class WordEntry : IDisposable
    {
        public required string Text { get; init; }
        public required int SentenceIndex { get; init; }
        public required int WordInSentence { get; init; }
        public required bool IsGlued { get; init; }
        public required bool IsEmphasized { get; init; }
        public required double TiltFactor { get; init; }
        public double Width { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public TextLayout? GhostLayout { get; set; }
        public TextLayout? HighlightLayout { get; set; }
        public TextLayout? InkLayout { get; set; }

        public void DisposeLayouts()
        {
            GhostLayout?.Dispose();
            GhostLayout = null;
            HighlightLayout?.Dispose();
            HighlightLayout = null;
            InkLayout?.Dispose();
            InkLayout = null;
        }

        public void Dispose() => DisposeLayouts();
    }

    private sealed class FlattenedContour
    {
        public required Point[] Points { get; init; }
        public required double[] Cumulative { get; init; }
        public required double Length { get; init; }
    }

    private readonly record struct TypographyKey(
        double TextWidth,
        double FontSize,
        double LineHeight,
        FontFamily DisplayFamily,
        FontWeight Weight,
        Color Foreground,
        Color Highlight,
        Color Muted,
        double GhostOpacity,
        int ContentVersion);

    private readonly record struct ParsedToken(string Text, bool IsGlued, bool IsEmphasized);

    private readonly List<ManifestoSentence> _effectiveSentences = new();
    private readonly List<SentenceSlice> _slices = new();
    private readonly List<WordEntry> _words = new();

    private double _textEnd = DefaultTextEnd;
    private double _signatureStart = DefaultSignatureStart;
    private double _signatureEnd = DefaultSignatureEnd;
    private double _bylineStart = DefaultBylineStart;
    private double _bylineEnd = DefaultBylineEnd;
    private int _contentVersion;

    // Cached typography layouts (disposed & rebuilt only when text, size or colors change).
    private TypographyKey? _typographyKey;
    private double _currentDisplayFontSize = 48;
    private double _currentDisplayLineHeight = 56;
    private Size _wordsBlockSize;
    private TextLayout? _labelLayout;
    private TextLayout? _authorNameLayout;
    private TextLayout? _authorRoleLayout;
    private double _metaLayoutsWidth = -1;
    private TextLayout? _counterLayout;
    private int _cachedCounterActive = int.MinValue;
    private int _cachedCounterTotal = int.MinValue;
    private Color _cachedCounterColor;
    private FontFamily? _cachedCounterFont;
    private double _cachedCounterSize;

    // Cached flattened signature contours and progressive StreamGeometry.
    private FlattenedContour[] _signatureContours = [];
    private Rect _signatureSourceBounds;
    private double _signatureTotalLength;
    private StreamGeometry? _fullSignatureGeometry;
    private StreamGeometry? _partialSignatureGeometry;
    private double _cachedPartialSigProgress = -1;
    private Point _cachedSigTip;

    private bool HasSignatureSection
        => _signatureTotalLength > 0.0
           || !string.IsNullOrWhiteSpace(AuthorName)
           || !string.IsNullOrWhiteSpace(AuthorRole);

    /// <summary>Current computed display font size in px (exposed internally for responsive verification).</summary>
    internal double ComputedDisplayFontSize => _currentDisplayFontSize;

    /// <summary>Total parsed word count across all visible sentences (exposed internally for tests).</summary>
    internal int WordCount => _words.Count;

    /// <summary>Total arc length of the parsed signature path (exposed internally for tests).</summary>
    internal double SignaturePathLength => _signatureTotalLength;

    /// <summary>Returns whether word <paramref name="wordIndex"/> in sentence <paramref name="sentenceIndex"/> is marked as emphasized.</summary>
    internal bool IsWordEmphasized(int sentenceIndex, int wordIndex)
    {
        if (sentenceIndex < 0 || sentenceIndex >= _slices.Count)
        {
            return false;
        }
        var slice = _slices[sentenceIndex];
        if (wordIndex < 0 || wordIndex >= slice.WordCount)
        {
            return false;
        }
        return _words[slice.WordStart + wordIndex].IsEmphasized;
    }

    /// <summary>Returns the current visual state of word <paramref name="wordIndex"/> in sentence <paramref name="sentenceIndex"/>.</summary>
    internal WordVisualState GetWordVisualState(int sentenceIndex, int wordIndex)
    {
        if (sentenceIndex < 0 || sentenceIndex >= _slices.Count)
        {
            return new WordVisualState(0, false, 0, 0, 0, 1);
        }
        var slice = _slices[sentenceIndex];
        if (wordIndex < 0 || wordIndex >= slice.WordCount)
        {
            return new WordVisualState(0, false, 0, 0, 0, 1);
        }
        var entry = _words[slice.WordStart + wordIndex];
        return ComputeWordState(slice, entry.WordInSentence, entry.TiltFactor);
    }

    /// <summary>Returns the parsed words of visible sentence <paramref name="sentenceIndex"/> (used by tests).</summary>
    internal string[] GetSentenceWords(int sentenceIndex)
    {
        if (sentenceIndex < 0 || sentenceIndex >= _slices.Count)
        {
            return [];
        }
        var slice = _slices[sentenceIndex];
        var result = new string[slice.WordCount];
        for (var i = 0; i < slice.WordCount; i++)
        {
            result[i] = _words[slice.WordStart + i].Text;
        }
        return result;
    }

    private void RebuildContent(bool raiseEvents)
    {
        DisposeWordLayouts();
        _effectiveSentences.Clear();
        _slices.Clear();
        _words.Clear();

        var candidates = new List<ManifestoSentence>();
        if (Sentences is { } custom)
        {
            for (var i = 0; i < custom.Count; i++)
            {
                var sentence = custom[i];
                if (sentence is not null && sentence.IsVisible && !string.IsNullOrWhiteSpace(sentence.Text))
                {
                    candidates.Add(sentence);
                }
            }
        }
        else
        {
            var defaults = ManifestoScrollDefaults.DefaultSentences;
            for (var i = 0; i < defaults.Count; i++)
            {
                var sentence = defaults[i];
                if (sentence.IsVisible && !string.IsNullOrWhiteSpace(sentence.Text))
                {
                    candidates.Add(sentence);
                }
            }
        }

        var globalWordIndex = 0;

        for (var i = 0; i < candidates.Count; i++)
        {
            var sentence = candidates[i];
            var (cleanText, tokens) = ParseSentenceTokens(sentence);
            if (tokens.Count == 0)
            {
                continue;
            }

            var sentenceIndex = _effectiveSentences.Count;
            _effectiveSentences.Add(sentence);
            var wordStart = _words.Count;

            for (var t = 0; t < tokens.Count; t++)
            {
                var token = tokens[t];
                // Subtle deterministic editorial tilt factor in [-1, 1] so loose words feel hand-set before settling.
                var tiltFactor = ((globalWordIndex % 2 == 0) ? 1.0 : -1.0) * (0.65 + 0.35 * ((globalWordIndex * 7) % 5) / 4.0);
                _words.Add(new WordEntry
                {
                    Text = token.Text,
                    SentenceIndex = sentenceIndex,
                    WordInSentence = t,
                    IsGlued = token.IsGlued,
                    IsEmphasized = token.IsEmphasized,
                    TiltFactor = tiltFactor
                });
                globalWordIndex++;
            }

            _slices.Add(new SentenceSlice(sentenceIndex, sentence, cleanText, 0.0, 0.0, wordStart, tokens.Count));
        }

        _contentVersion++;
        _typographyKey = null;
        RecalculateTimelines();
        ResizeSentenceLockBuffers(_slices.Count);
        SyncDerivedState(raiseEvents);
        UpdateAccessibility();
    }

    private void RecalculateTimelines()
    {
        if (HasSignatureSection)
        {
            _textEnd = DefaultTextEnd;
            _signatureStart = DefaultSignatureStart;
            _signatureEnd = DefaultSignatureEnd;
            _bylineStart = DefaultBylineStart;
            _bylineEnd = DefaultBylineEnd;
        }
        else
        {
            _textEnd = 1.0;
            _signatureStart = 1.0;
            _signatureEnd = 1.0;
            _bylineStart = 1.0;
            _bylineEnd = 1.0;
        }

        if (_slices.Count == 0)
        {
            return;
        }

        var totalWeight = 0.0;
        for (var i = 0; i < _slices.Count; i++)
        {
            totalWeight += _slices[i].WordCount + 2.0;
        }

        var cumulative = 0.0;
        for (var i = 0; i < _slices.Count; i++)
        {
            var weight = _slices[i].WordCount + 2.0;
            var start = _textEnd * (cumulative / totalWeight);
            cumulative += weight;
            var end = i == _slices.Count - 1 ? _textEnd : _textEnd * (cumulative / totalWeight);
            _slices[i] = _slices[i] with { Start = start, End = end };
        }
    }

    private void RebuildSignatureGeometry()
    {
        _fullSignatureGeometry = null;
        _partialSignatureGeometry = null;
        _cachedPartialSigProgress = -1;
        _signatureContours = [];
        _signatureSourceBounds = default;
        _signatureTotalLength = 0.0;

        var pathData = SignaturePath;
        if (string.IsNullOrWhiteSpace(pathData))
        {
            return;
        }

        PathMorphShape shape;
        try
        {
            shape = PathMorphShape.Parse(pathData, flatness: 0.45);
        }
        catch (FormatException)
        {
            return;
        }

        if (shape.Contours.Count == 0)
        {
            return;
        }

        var contours = new List<FlattenedContour>(shape.Contours.Count);
        var minX = double.PositiveInfinity;
        var minY = double.PositiveInfinity;
        var maxX = double.NegativeInfinity;
        var maxY = double.NegativeInfinity;
        var totalLength = 0.0;

        for (var c = 0; c < shape.Contours.Count; c++)
        {
            var contour = shape.Contours[c];
            if (contour.Points.Count < 2)
            {
                continue;
            }
            var pts = new Point[contour.Points.Count];
            var cum = new double[contour.Points.Count];
            pts[0] = contour.Points[0];
            UpdateBounds(pts[0], ref minX, ref minY, ref maxX, ref maxY);

            for (var i = 1; i < pts.Length; i++)
            {
                var p = contour.Points[i];
                pts[i] = p;
                UpdateBounds(p, ref minX, ref minY, ref maxX, ref maxY);
                var dx = p.X - pts[i - 1].X;
                var dy = p.Y - pts[i - 1].Y;
                cum[i] = cum[i - 1] + Math.Sqrt(dx * dx + dy * dy);
            }

            var length = cum[^1];
            if (length > 1e-6)
            {
                contours.Add(new FlattenedContour { Points = pts, Cumulative = cum, Length = length });
                totalLength += length;
            }
        }

        if (contours.Count == 0 || !double.IsFinite(minX))
        {
            return;
        }

        _signatureContours = contours.ToArray();
        _signatureSourceBounds = new Rect(minX, minY, Math.Max(1.0, maxX - minX), Math.Max(1.0, maxY - minY));
        _signatureTotalLength = totalLength;
        _fullSignatureGeometry = BuildSignatureGeometry(1.0, out _cachedSigTip);
    }

    private static void UpdateBounds(Point p, ref double minX, ref double minY, ref double maxX, ref double maxY)
    {
        if (p.X < minX)
        {
            minX = p.X;
        }
        if (p.Y < minY)
        {
            minY = p.Y;
        }
        if (p.X > maxX)
        {
            maxX = p.X;
        }
        if (p.Y > maxY)
        {
            maxY = p.Y;
        }
    }

    private StreamGeometry BuildSignatureGeometry(double fraction, out Point tip)
    {
        var geometry = new StreamGeometry();
        tip = default;
        if (_signatureContours.Length == 0 || fraction <= 0.0)
        {
            return geometry;
        }

        var budget = fraction >= 0.9995 ? double.PositiveInfinity : _signatureTotalLength * Math.Clamp(fraction, 0.0, 1.0);
        using var ctx = geometry.Open();

        for (var c = 0; c < _signatureContours.Length && budget > 0.0; c++)
        {
            var contour = _signatureContours[c];
            var pts = contour.Points;
            var cum = contour.Cumulative;
            ctx.BeginFigure(pts[0], isFilled: false);
            tip = pts[0];

            if (budget >= contour.Length)
            {
                for (var i = 1; i < pts.Length; i++)
                {
                    ctx.LineTo(pts[i]);
                }
                tip = pts[^1];
                budget -= contour.Length;
            }
            else
            {
                for (var i = 1; i < pts.Length; i++)
                {
                    if (cum[i] <= budget)
                    {
                        ctx.LineTo(pts[i]);
                        tip = pts[i];
                    }
                    else
                    {
                        var segLen = cum[i] - cum[i - 1];
                        var local = segLen > 1e-9 ? Math.Clamp((budget - cum[i - 1]) / segLen, 0.0, 1.0) : 0.0;
                        var a = pts[i - 1];
                        var b = pts[i];
                        tip = new Point(a.X + (b.X - a.X) * local, a.Y + (b.Y - a.Y) * local);
                        ctx.LineTo(tip);
                        break;
                    }
                }
                budget = 0.0;
            }

            ctx.EndFigure(isClosed: false);
        }

        return geometry;
    }

    internal Size MeasureManifesto(Size availableSize)
    {
        var rawWidth = availableSize.Width;
        var hasFiniteWidth = !double.IsInfinity(rawWidth) && !double.IsNaN(rawWidth);
        var width = hasFiniteWidth ? Math.Max(0.0, rawWidth) : Math.Min(ContentMaxWidth, 880.0);

        if (width <= 1.0)
        {
            var clampedH = !double.IsInfinity(availableSize.Height) && !double.IsNaN(availableSize.Height)
                ? Math.Max(0.0, availableSize.Height)
                : 0.0;
            return new Size(width, clampedH);
        }

        EnsureDrawingResources();
        var contentWidth = Math.Min(width, ContentMaxWidth);
        var reserveRail = ShowProgressRail && _slices.Count > 0 ? Math.Min(RailWidth, contentWidth * 0.16) : 0.0;
        var textWidth = Math.Max(80.0, contentWidth - reserveRail);

        EnsureTypographyLayout(textWidth);
        EnsureMetaLayouts(textWidth);

        var naturalHeight = ComputeEditorialBlockHeight();
        var padVertical = Padding.Top + Padding.Bottom;
        var minInnerHeight = Math.Max(0.0, FrameMinHeight - padVertical);
        var desiredHeight = Math.Max(naturalHeight, minInnerHeight);

        if (!double.IsInfinity(availableSize.Height) && !double.IsNaN(availableSize.Height) && availableSize.Height < 120.0)
        {
            desiredHeight = Math.Min(desiredHeight, Math.Max(0.0, availableSize.Height));
        }

        return new Size(width, Math.Max(0.0, Math.Ceiling(desiredHeight)));
    }

    private double ComputeEditorialBlockHeight()
    {
        var height = 0.0;
        if (_labelLayout is not null)
        {
            height += _labelLayout.Height + 20.0;
        }
        height += _wordsBlockSize.Height;
        if (HasSignatureSection && _slices.Count > 0)
        {
            height += SignatureTopGap + 20.0;
            if (_signatureTotalLength > 0.0)
            {
                height += SignatureHeight + 12.0;
            }
            if (_authorNameLayout is not null)
            {
                height += _authorNameLayout.Height + 2.0;
            }
            if (_authorRoleLayout is not null)
            {
                height += _authorRoleLayout.Height;
            }
        }
        return height;
    }

    private void EnsureTypographyLayout(double textWidth)
    {
        var minSize = Math.Max(14.0, MinDisplayFontSize);
        var maxSize = Math.Max(minSize, MaxDisplayFontSize);
        var fluidSize = Math.Round(Math.Clamp(textWidth * 0.068, minSize, maxSize), 1);
        var lineHeight = Math.Round(fluidSize * Math.Clamp(DisplayLineHeightFactor, 1.0, 2.0), 1);
        var roundedWidth = Math.Round(textWidth, 1);

        var key = new TypographyKey(
            roundedWidth,
            fluidSize,
            lineHeight,
            DisplayFontFamily,
            FontWeight,
            _foregroundColor,
            _highlightColor,
            _mutedColor,
            Math.Round(GhostOpacity, 3),
            _contentVersion);

        if (_typographyKey is { } current && current == key)
        {
            return;
        }

        _typographyKey = key;
        _currentDisplayFontSize = fluidSize;
        _currentDisplayLineHeight = lineHeight;

        DisposeWordLayouts();

        if (_words.Count == 0)
        {
            _wordsBlockSize = default;
            return;
        }

        var typeface = new Typeface(DisplayFontFamily, FontStyle.Normal, FontWeight);
        var letterSpacing = -0.025 * fluidSize;
        using var spaceLayout = new TextLayout(" ", typeface, fluidSize, _inkBrush, textWrapping: TextWrapping.NoWrap, lineHeight: lineHeight, letterSpacing: letterSpacing);
        var spaceWidth = Math.Max(fluidSize * 0.26, spaceLayout.WidthIncludingTrailingWhitespace);

        // Shape all words once across the three cached ink states (ghost, highlight, ink).
        var widths = new double[_words.Count];
        var glued = new bool[_words.Count];
        var allowBreakBefore = new bool[_words.Count];
        for (var i = 0; i < _words.Count; i++)
        {
            var word = _words[i];
            word.GhostLayout = new TextLayout(word.Text, typeface, fluidSize, _ghostBrush, textWrapping: TextWrapping.NoWrap, lineHeight: lineHeight, letterSpacing: letterSpacing);
            word.HighlightLayout = new TextLayout(word.Text, typeface, fluidSize, _highlightBrush, textWrapping: TextWrapping.NoWrap, lineHeight: lineHeight, letterSpacing: letterSpacing);
            word.InkLayout = new TextLayout(word.Text, typeface, fluidSize, _inkBrush, textWrapping: TextWrapping.NoWrap, lineHeight: lineHeight, letterSpacing: letterSpacing);
            word.Width = word.InkLayout.WidthIncludingTrailingWhitespace;
            widths[i] = word.Width;
            glued[i] = word.IsGlued;
            allowBreakBefore[i] = !word.IsGlued || (word.Text.Length > 0 && IsCjk(word.Text[0]));
        }

        // Balanced editorial line wrapping: narrowest width that keeps the greedy line count.
        var wrapWidth = ComputeBalancedWidth(widths, glued, allowBreakBefore, spaceWidth, roundedWidth);

        var x = 0.0;
        var y = 0.0;
        var widest = 0.0;
        var firstOnLine = true;

        for (var i = 0; i < _words.Count; i++)
        {
            var word = _words[i];
            var gap = word.IsGlued ? 0.0 : spaceWidth;
            if (!firstOnLine && allowBreakBefore[i] && x + gap + word.Width > wrapWidth + 0.5)
            {
                widest = Math.Max(widest, x);
                x = 0.0;
                y += lineHeight;
                firstOnLine = true;
            }
            if (!firstOnLine)
            {
                x += gap;
            }
            word.X = x;
            word.Y = y;
            x += word.Width;
            firstOnLine = false;
        }

        widest = Math.Max(widest, x);
        _wordsBlockSize = new Size(Math.Ceiling(widest), Math.Ceiling(y + lineHeight));
    }

    private void EnsureMetaLayouts(double maxWidth)
    {
        var widthLimit = Math.Round(Math.Max(80.0, maxWidth), 1);
        if (Math.Abs(widthLimit - _metaLayoutsWidth) > 0.5)
        {
            InvalidateMetaLayouts();
            _metaLayoutsWidth = widthLimit;
        }

        if (!string.IsNullOrWhiteSpace(Label))
        {
            if (_labelLayout is null)
            {
                var eyebrowText = Label.Trim().ToUpperInvariant();
                var typeface = new Typeface(FontFamily, FontStyle.Normal, FontWeight.Medium);
                _labelLayout = new TextLayout(
                    eyebrowText,
                    typeface,
                    Math.Max(11.0, EyebrowFontSize * 0.86),
                    _highlightBrush,
                    textWrapping: TextWrapping.Wrap,
                    maxWidth: widthLimit,
                    letterSpacing: 1.4);
            }
        }
        else if (_labelLayout is not null)
        {
            _labelLayout.Dispose();
            _labelLayout = null;
        }

        if (!string.IsNullOrWhiteSpace(AuthorName))
        {
            if (_authorNameLayout is null)
            {
                var typeface = new Typeface(FontFamily, FontStyle.Normal, FontWeight.Medium);
                _authorNameLayout = new TextLayout(
                    AuthorName.Trim(),
                    typeface,
                    Math.Max(12.0, AuthorNameFontSize),
                    _inkBrush,
                    textWrapping: TextWrapping.Wrap,
                    maxWidth: widthLimit);
            }
        }
        else if (_authorNameLayout is not null)
        {
            _authorNameLayout.Dispose();
            _authorNameLayout = null;
        }

        if (!string.IsNullOrWhiteSpace(AuthorRole))
        {
            if (_authorRoleLayout is null)
            {
                var typeface = new Typeface(FontFamily, FontStyle.Normal, FontWeight.Normal);
                _authorRoleLayout = new TextLayout(
                    AuthorRole.Trim(),
                    typeface,
                    Math.Max(11.0, AuthorRoleFontSize),
                    _secondaryBrush,
                    textWrapping: TextWrapping.Wrap,
                    maxWidth: widthLimit);
            }
        }
        else if (_authorRoleLayout is not null)
        {
            _authorRoleLayout.Dispose();
            _authorRoleLayout = null;
        }
    }

    private void EnsureCounterLayout()
    {
        var activeDisplay = Math.Clamp(ActiveSentenceIndex + 1, 1, Math.Max(1, _slices.Count));
        var total = _slices.Count;
        var size = Math.Max(10.0, CounterFontSize);

        if (_counterLayout is not null
            && _cachedCounterActive == activeDisplay
            && _cachedCounterTotal == total
            && _cachedCounterColor == _mutedColor
            && Equals(_cachedCounterFont, MonoFontFamily)
            && Math.Abs(_cachedCounterSize - size) < 0.05)
        {
            return;
        }

        _counterLayout?.Dispose();
        var text = string.Format(CultureInfo.InvariantCulture, "{0:00}/{1:00}", activeDisplay, total);
        var typeface = new Typeface(MonoFontFamily, FontStyle.Normal, FontWeight.Medium);
        _counterLayout = new TextLayout(text, typeface, size, _mutedBrush, textWrapping: TextWrapping.NoWrap);
        _cachedCounterActive = activeDisplay;
        _cachedCounterTotal = total;
        _cachedCounterColor = _mutedColor;
        _cachedCounterFont = MonoFontFamily;
        _cachedCounterSize = size;
    }

    private void InvalidateMetaLayouts()
    {
        _metaLayoutsWidth = -1;
        _labelLayout?.Dispose();
        _labelLayout = null;
        _authorNameLayout?.Dispose();
        _authorNameLayout = null;
        _authorRoleLayout?.Dispose();
        _authorRoleLayout = null;
    }

    private void InvalidateTextLayouts()
    {
        _typographyKey = null;
        InvalidateMetaLayouts();
        _counterLayout?.Dispose();
        _counterLayout = null;
    }

    private void DisposeWordLayouts()
    {
        for (var i = 0; i < _words.Count; i++)
        {
            _words[i].DisposeLayouts();
        }
    }

    private void DisposeTextLayouts()
    {
        DisposeWordLayouts();
        InvalidateTextLayouts();
    }

    private static double ComputeBalancedWidth(double[] widths, bool[] glued, bool[] allowBreakBefore, double spaceWidth, double maxWidth)
    {
        var targetLines = CountGreedyLines(widths, glued, allowBreakBefore, spaceWidth, maxWidth);
        if (targetLines <= 1)
        {
            return maxWidth;
        }
        var lo = 0.0;
        for (var i = 0; i < widths.Length; i++)
        {
            if (widths[i] > lo)
            {
                lo = widths[i];
            }
        }
        var hi = maxWidth;
        for (var iter = 0; iter < 14 && hi - lo > 0.5; iter++)
        {
            var mid = (lo + hi) * 0.5;
            if (CountGreedyLines(widths, glued, allowBreakBefore, spaceWidth, mid) <= targetLines)
            {
                hi = mid;
            }
            else
            {
                lo = mid;
            }
        }
        return hi;
    }

    private static int CountGreedyLines(double[] widths, bool[] glued, bool[] allowBreakBefore, double spaceWidth, double limit)
    {
        var lines = 1;
        var x = 0.0;
        var first = true;
        for (var i = 0; i < widths.Length; i++)
        {
            var w = widths[i];
            var gap = glued[i] ? 0.0 : spaceWidth;
            if (!first && allowBreakBefore[i] && x + gap + w > limit + 0.5)
            {
                lines++;
                x = 0.0;
                first = true;
            }
            x += (first ? 0.0 : gap) + w;
            first = false;
        }
        return lines;
    }

    private static (string CleanText, List<ParsedToken> Tokens) ParseSentenceTokens(ManifestoSentence sentence)
    {
        var raw = sentence.Text ?? string.Empty;
        var cleanBuilder = new StringBuilder(raw.Length);
        var charEmphasis = new List<bool>(raw.Length);

        // Pass 1: parse balanced *highlighted phrase* spans cleanly without dropping unmatched asterisks.
        var i = 0;
        while (i < raw.Length)
        {
            if (raw[i] == '*')
            {
                var close = raw.IndexOf('*', i + 1);
                if (close > i + 1)
                {
                    for (var j = i + 1; j < close; j++)
                    {
                        cleanBuilder.Append(raw[j]);
                        charEmphasis.Add(true);
                    }
                    i = close + 1;
                    continue;
                }
            }
            cleanBuilder.Append(raw[i]);
            charEmphasis.Add(false);
            i++;
        }

        var clean = cleanBuilder.ToString();

        // Pass 2: apply explicit ManifestoSentence.Highlight phrase substring (case-insensitive).
        if (!string.IsNullOrWhiteSpace(sentence.Highlight))
        {
            var phrase = sentence.Highlight.Trim();
            var searchFrom = 0;
            while (searchFrom < clean.Length)
            {
                var found = clean.IndexOf(phrase, searchFrom, StringComparison.OrdinalIgnoreCase);
                if (found < 0)
                {
                    break;
                }
                for (var k = found; k < found + phrase.Length; k++)
                {
                    charEmphasis[k] = true;
                }
                searchFrom = found + phrase.Length;
            }
        }

        // Pass 3: tokenize whitespace-separated Latin runs, CJK characters and emphasis boundaries.
        var tokens = new List<ParsedToken>();
        var idx = 0;
        while (idx < clean.Length)
        {
            while (idx < clean.Length && char.IsWhiteSpace(clean[idx]))
            {
                idx++;
            }
            if (idx >= clean.Length)
            {
                break;
            }

            var runStart = idx;
            while (idx < clean.Length && !char.IsWhiteSpace(clean[idx]))
            {
                idx++;
            }
            var runEnd = idx;

            var segStart = runStart;
            var isFirstInRun = true;
            for (var p = runStart + 1; p <= runEnd; p++)
            {
                var split = p == runEnd
                            || charEmphasis[p] != charEmphasis[p - 1]
                            || BreaksBeforeCjk(clean, p);
                if (!split)
                {
                    continue;
                }
                var text = clean[segStart..p];
                var emphasized = charEmphasis[segStart];
                tokens.Add(new ParsedToken(text, !isFirstInRun, emphasized));
                isFirstInRun = false;
                segStart = p;
            }
        }

        // Pass 4: apply ManifestoSentence.EmphasisWords (punctuation-insensitive word match).
        if (sentence.EmphasisWords is { Count: > 0 } emphasisWords)
        {
            for (var w = 0; w < tokens.Count; w++)
            {
                if (tokens[w].IsEmphasized)
                {
                    continue;
                }
                var normalizedWord = TrimTokenPunctuation(tokens[w].Text);
                if (normalizedWord.Length == 0)
                {
                    continue;
                }
                for (var e = 0; e < emphasisWords.Count; e++)
                {
                    var candidate = emphasisWords[e];
                    if (string.IsNullOrWhiteSpace(candidate))
                    {
                        continue;
                    }
                    var normalizedCandidate = TrimTokenPunctuation(candidate.Trim());
                    if (string.Equals(normalizedWord, normalizedCandidate, StringComparison.OrdinalIgnoreCase))
                    {
                        tokens[w] = tokens[w] with { IsEmphasized = true };
                        break;
                    }
                }
            }
        }

        return (clean, tokens);
    }

    private static string TrimTokenPunctuation(string text)
        => text.Trim('.', ',', '!', '?', ';', ':', '"', '\'', '(', ')', '[', ']', '“', '”', '‘', '’', '—', '–');

    private static bool BreaksBeforeCjk(string text, int index)
    {
        var previous = text[index - 1];
        var next = text[index];
        if (char.IsSurrogate(next) || IsOpeningPunctuation(previous) || IsClosingPunctuation(next))
        {
            return false;
        }
        return IsCjk(previous) || IsCjk(next);
    }

    private static bool IsCjk(char c)
        => c is >= '\u3000' and <= '\u30FF'
           or >= '\u3400' and <= '\u4DBF'
           or >= '\u4E00' and <= '\u9FFF'
           or >= '\uAC00' and <= '\uD7AF'
           or >= '\uF900' and <= '\uFAFF'
           or >= '\uFF00' and <= '\uFFEF';

    private static bool IsOpeningPunctuation(char c) => "（《〈「『【〔［｛“‘".Contains(c);

    private static bool IsClosingPunctuation(char c) => "，。、！？；：）》〉」』】〕］｝”’…·".Contains(c);
}
