using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace TKCode.Arc;

public partial class WaveText
{
    private readonly record struct GlyphEntry(
        string Grapheme,
        TextLayout Layout,
        double X,
        double Y,
        double Width,
        double BaselineOffset,
        double HitLeft,
        double HitRight);

    private readonly record struct LineToken(
        string Text,
        bool IsWhitespace,
        bool IsGlued,
        string[] Graphemes);

    private readonly record struct LayoutStyle(
        Typeface Typeface,
        double FontSize,
        double LetterSpacing,
        double LineHeight);

    private readonly record struct LayoutBuildKey(
        string Text,
        LayoutStyle Style,
        double MaxWidth);

    private readonly record struct ShapedUnit(
        double Width,
        TextLayout[] Layouts,
        double[] LocalX,
        double[] BaselineOffsets,
        double[] GlyphWidths);

    private readonly List<GlyphEntry> _glyphs = new();
    private List<List<LineToken>> _parsedLines = new();
    private string? _parsedText;
    private int _letterCount;
    private double _lineHeight;
    private int _lineCount;
    private Size _measuredSize;
    private bool _layoutDirty = true;
    private LayoutBuildKey? _layoutKey;
    private Typeface _chTypeface;
    private double _chSize;
    private double _chWidth;

    /// <summary>Splits <paramref name="text"/> into Unicode grapheme clusters (combining marks and surrogate pairs stay intact).</summary>
    internal static List<string> SegmentGraphemes(string text)
    {
        var result = new List<string>(text.Length);
        if (string.IsNullOrEmpty(text))
        {
            return result;
        }
        var enumerator = StringInfo.GetTextElementEnumerator(text);
        while (enumerator.MoveNext())
        {
            result.Add(enumerator.GetTextElement());
        }
        return result;
    }

    private static (List<List<LineToken>> Lines, int LetterCount) TokenizeText(string text)
    {
        var lines = new List<List<LineToken>>();
        if (string.IsNullOrEmpty(text))
        {
            return (lines, 0);
        }

        var normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        var rawLines = normalized.Split('\n');
        var totalLetters = 0;

        for (var l = 0; l < rawLines.Length; l++)
        {
            var rawLine = rawLines[l];
            var tokens = new List<LineToken>();
            var pos = 0;
            while (pos < rawLine.Length)
            {
                if (char.IsWhiteSpace(rawLine[pos]))
                {
                    var end = pos + 1;
                    while (end < rawLine.Length && char.IsWhiteSpace(rawLine[end]))
                    {
                        end++;
                    }
                    tokens.Add(new LineToken(rawLine[pos..end], IsWhitespace: true, IsGlued: false, Array.Empty<string>()));
                    pos = end;
                    continue;
                }

                var runEnd = pos + 1;
                while (runEnd < rawLine.Length && !char.IsWhiteSpace(rawLine[runEnd]))
                {
                    runEnd++;
                }

                var graphemes = SegmentGraphemes(rawLine[pos..runEnd]);
                var start = 0;
                var firstInRun = true;
                for (var g = 1; g <= graphemes.Count; g++)
                {
                    if (g < graphemes.Count && !BreaksBefore(graphemes[g - 1], graphemes[g]))
                    {
                        continue;
                    }
                    var sliceCount = g - start;
                    var slice = new string[sliceCount];
                    for (var k = 0; k < sliceCount; k++)
                    {
                        slice[k] = graphemes[start + k];
                    }
                    var unitText = sliceCount == 1 ? slice[0] : string.Concat(slice);
                    tokens.Add(new LineToken(unitText, IsWhitespace: false, IsGlued: !firstInRun, slice));
                    totalLetters += sliceCount;
                    firstInRun = false;
                    start = g;
                }
                pos = runEnd;
            }
            lines.Add(tokens);
        }

        return (lines, totalLetters);
    }

    private static bool BreaksBefore(string previous, string next)
    {
        if (previous.Length == 1 && IsOpeningPunctuation(previous[0]))
        {
            return false;
        }
        if (next.Length == 1 && IsClosingPunctuation(next[0]))
        {
            return false;
        }
        return IsCjkGrapheme(previous) || IsCjkGrapheme(next);
    }

    private static bool IsCjkGrapheme(string grapheme)
    {
        if (grapheme.Length == 0)
        {
            return false;
        }
        var c = grapheme[0];
        return c is >= '\u3000' and <= '\u30FF'
            or >= '\u3400' and <= '\u4DBF'
            or >= '\u4E00' and <= '\u9FFF'
            or >= '\uAC00' and <= '\uD7AF'
            or >= '\uF900' and <= '\uFAFF'
            or >= '\uFF00' and <= '\uFFEF';
    }

    private static bool IsOpeningPunctuation(char c) => "（《〈「『【〔［｛“‘".Contains(c);

    private static bool IsClosingPunctuation(char c) => "，。、！？；：）》〉」』】〕］｝”’…·".Contains(c);

    private void SyncParsedTextAndReset(string text)
    {
        var (lines, count) = TokenizeText(text);
        _parsedText = text;
        _parsedLines = lines;
        _letterCount = count;
        _bodies = count > 0 ? new LetterBody[count] : Array.Empty<LetterBody>();
        _hovered = -1;
        ResetMotion(stopLoop: true);
        _layoutDirty = true;
        _layoutKey = null;
    }

    private void EnsureParsedText(string text)
    {
        if (string.Equals(_parsedText, text, StringComparison.Ordinal))
        {
            return;
        }
        SyncParsedTextAndReset(text);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var fontSize = FontSize > 0 && double.IsFinite(FontSize) ? FontSize : 16.0;
        var leading = Leading > 0 && double.IsFinite(Leading) ? Leading : 1.1;
        var tracking = double.IsFinite(Tracking) ? Tracking : 0.0;
        var typeface = new Typeface(FontFamily, FontStyle.Normal, FontWeight);
        var limit = availableSize.Width;

        if (MaxWidthInChars > 0 && double.IsFinite(MaxWidthInChars))
        {
            if (_chWidth <= 0 || _chTypeface != typeface || Math.Abs(_chSize - fontSize) > 1e-6)
            {
                _chTypeface = typeface;
                _chSize = fontSize;
                using var zero = new TextLayout("0", typeface, fontSize, Brushes.Black);
                _chWidth = zero.WidthIncludingTrailingWhitespace;
            }
            limit = Math.Min(limit, MaxWidthInChars * _chWidth);
        }

        var style = new LayoutStyle(typeface, fontSize, tracking * fontSize, leading * fontSize);
        BuildLayout(Text ?? string.Empty, style, limit);
        return _measuredSize;
    }

    private void BuildLayout(string text, in LayoutStyle style, double maxWidth)
    {
        EnsureParsedText(text);

        var roundedWidth = double.IsInfinity(maxWidth) || double.IsNaN(maxWidth)
            ? double.PositiveInfinity
            : Math.Round(Math.Max(0.0, maxWidth), 1);
        var key = new LayoutBuildKey(text, style, roundedWidth);
        if (!_layoutDirty && _layoutKey is { } previous && previous == key)
        {
            return;
        }

        DisposeLayouts();
        _layoutKey = key;
        _lineHeight = style.LineHeight;

        if (_parsedLines.Count == 0)
        {
            _lineCount = 0;
            _measuredSize = default;
            _layoutDirty = false;
            return;
        }

        var y = 0.0;
        var widest = 0.0;
        var lineCount = 0;

        for (var l = 0; l < _parsedLines.Count; l++)
        {
            var tokens = _parsedLines[l];
            if (tokens.Count == 0)
            {
                y += style.LineHeight;
                lineCount++;
                continue;
            }

            var x = 0.0;
            var pendingSpace = 0.0;
            var hasContentOnLine = false;

            for (var t = 0; t < tokens.Count; t++)
            {
                var token = tokens[t];
                if (token.IsWhitespace)
                {
                    var wsWidth = MeasureWhitespace(token.Text, style);
                    if (!hasContentOnLine)
                    {
                        x += wsWidth;
                    }
                    else
                    {
                        pendingSpace += wsWidth;
                    }
                    continue;
                }

                var unit = ShapeUnit(token, style);
                var gap = token.IsGlued ? 0.0 : pendingSpace;
                if (hasContentOnLine && !double.IsInfinity(roundedWidth) && x + gap + unit.Width > roundedWidth + 0.5)
                {
                    widest = Math.Max(widest, x);
                    x = 0.0;
                    pendingSpace = 0.0;
                    y += style.LineHeight;
                    lineCount++;
                    hasContentOnLine = false;
                    gap = 0.0;
                }

                x += gap;
                pendingSpace = 0.0;
                PlaceUnitGlyphs(token, unit, x, y);
                x += unit.Width;
                hasContentOnLine = true;
            }

            x += pendingSpace;
            widest = Math.Max(widest, x);
            y += style.LineHeight;
            lineCount++;
        }

        _lineCount = lineCount;
        _measuredSize = new Size(Math.Ceiling(widest), y);
        _layoutDirty = false;
    }

    private static TextLayout CreateTextLayout(string text, in LayoutStyle style) =>
        new(text, style.Typeface, style.FontSize, Brushes.Black,
            textWrapping: TextWrapping.NoWrap,
            maxWidth: double.PositiveInfinity,
            lineHeight: style.LineHeight,
            letterSpacing: style.LetterSpacing);

    private static double MeasureWhitespace(string whitespace, in LayoutStyle style)
    {
        using var layout = CreateTextLayout(whitespace, style);
        return layout.WidthIncludingTrailingWhitespace;
    }

    private static ShapedUnit ShapeUnit(in LineToken token, in LayoutStyle style)
    {
        var graphemes = token.Graphemes;
        var count = graphemes.Length;
        if (count == 1)
        {
            var single = CreateTextLayout(graphemes[0], style);
            var singleWidth = single.WidthIncludingTrailingWhitespace;
            return new ShapedUnit(singleWidth, [single], [0.0], [0.0], [singleWidth]);
        }

        using var wordLayout = CreateTextLayout(token.Text, style);
        var unitWidth = wordLayout.WidthIncludingTrailingWhitespace;
        var wordBaseline = wordLayout.TextLines.Count > 0 ? wordLayout.TextLines[0].Baseline : 0.0;

        var layouts = new TextLayout[count];
        var localX = new double[count];
        var baselineOffsets = new double[count];
        var glyphWidths = new double[count];
        var prefixLen = 0;

        for (var i = 0; i < count; i++)
        {
            if (i == 0)
            {
                localX[0] = 0.0;
            }
            else
            {
                prefixLen += graphemes[i - 1].Length;
                using var prefix = CreateTextLayout(token.Text[..prefixLen], style);
                localX[i] = prefix.WidthIncludingTrailingWhitespace;
            }

            var glyphLayout = CreateTextLayout(graphemes[i], style);
            layouts[i] = glyphLayout;
            glyphWidths[i] = glyphLayout.WidthIncludingTrailingWhitespace;
            var glyphBaseline = glyphLayout.TextLines.Count > 0 ? glyphLayout.TextLines[0].Baseline : wordBaseline;
            baselineOffsets[i] = wordBaseline - glyphBaseline;
        }

        return new ShapedUnit(unitWidth, layouts, localX, baselineOffsets, glyphWidths);
    }

    private void PlaceUnitGlyphs(in LineToken token, in ShapedUnit unit, double wordX, double wordY)
    {
        var count = unit.Layouts.Length;
        for (var i = 0; i < count; i++)
        {
            var gx = wordX + unit.LocalX[i];
            var gw = unit.GlyphWidths[i];
            var hitLeft = gx;
            var hitRight = i + 1 < count
                ? wordX + unit.LocalX[i + 1]
                : wordX + unit.Width;
            if (hitRight < hitLeft + 1.0)
            {
                hitRight = hitLeft + Math.Max(gw, 1.0);
            }
            _glyphs.Add(new GlyphEntry(
                token.Graphemes[i],
                unit.Layouts[i],
                gx,
                wordY,
                gw,
                unit.BaselineOffsets[i],
                hitLeft,
                hitRight));
        }
    }

    internal int HitTestLetter(Point point)
    {
        if (_layoutDirty || _glyphs.Count == 0)
        {
            return -1;
        }
        var lineHeight = _lineHeight;
        for (var i = 0; i < _glyphs.Count; i++)
        {
            var glyph = _glyphs[i];
            if (point.Y >= glyph.Y && point.Y < glyph.Y + lineHeight &&
                point.X >= glyph.HitLeft && point.X < glyph.HitRight)
            {
                return i;
            }
        }
        return -1;
    }

    private void DisposeLayouts()
    {
        for (var i = 0; i < _glyphs.Count; i++)
        {
            _glyphs[i].Layout.Dispose();
        }
        _glyphs.Clear();
        _layoutDirty = true;
        _layoutKey = null;
    }
}
