using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace TKCode.Arc;

/// <summary>Text style used to shape the units of a text effect.</summary>
internal readonly record struct TextEffectsStyle(Typeface Typeface, double FontSize, IBrush Brush, double LetterSpacing, double LineHeight);

/// <summary>
/// Splits a short text into words (or explicit lines) and lays them out for per-unit drawing: every word is shaped
/// once (<see cref="TextLayout"/>), wrapped greedily, optionally balanced (CSS <c>text-wrap: balance</c>), and
/// positioned. Rebuilt only when the text, style or width changes; drawing a frame allocates nothing.
/// </summary>
internal sealed class TextEffectsWordLayout
{
    internal sealed class Word
    {
        public required string Text { get; init; }
        public required TextLayout Layout { get; init; }
        public double Width { get; init; }
        public int Index { get; init; }
        public int ForcedLine { get; init; }

        /// <summary>Follows the previous word with no space: both belong to a run of CJK text.</summary>
        public bool IsGlued { get; init; }
        public int Line { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public TextLayout[]? Letters { get; set; }
        public double[]? LetterX { get; set; }
    }

    internal sealed class Line
    {
        public required string Text { get; init; }
        public required TextLayout Layout { get; init; }
        public double Y { get; init; }
        public double Width { get; init; }
    }

    public List<Word> Words { get; } = new();
    public List<Line> Lines { get; } = new();
    public double LineHeight { get; private set; }
    public Size Size { get; private set; }
    public int LineCount { get; private set; }

    private readonly record struct BuildKey(char Kind, string Text, TextEffectsStyle Style, double Width, bool Balance, bool Letters);

    private BuildKey? _key;

    private bool Unchanged(BuildKey key)
    {
        if (_key is { } last && last == key)
        {
            return true;
        }
        _key = key;
        return false;
    }

    /// <summary>
    /// Splits on <c>\n</c> (forced lines) and spaces (words), dropping empty words. Chinese, Japanese and Korean have no spaces
    /// to wrap at, so each of their characters counts as a word (see <see cref="Tokenize"/>).
    /// </summary>
    public static List<string[]> Split(string text) =>
        Tokenize(text).Select(line => line.Select(token => token.Text).ToArray()).ToList();

    /// <summary>
    /// The words of each forced line, each saying whether it follows the previous one with no space. Inside a CJK run every
    /// character is a word; closing punctuation stays with the character before it and opening punctuation with the one
    /// after it, so neither ends up alone at the wrong end of a line.
    /// </summary>
    internal static List<(string Text, bool IsGlued)[]> Tokenize(string text)
    {
        var lines = new List<(string, bool)[]>();
        foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
        {
            var tokens = new List<(string, bool)>();
            foreach (var part in line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var start = 0;
                var isFirst = true;
                for (var i = 1; i <= part.Length; i++)
                {
                    if (i < part.Length && !BreaksBefore(part, i))
                    {
                        continue;
                    }
                    tokens.Add((part[start..i], !isFirst));
                    isFirst = false;
                    start = i;
                }
            }
            lines.Add(tokens.ToArray());
        }
        return lines;
    }

    /// <summary>Whether a line may break between <c>part[index - 1]</c> and <c>part[index]</c>.</summary>
    private static bool BreaksBefore(string part, int index)
    {
        var previous = part[index - 1];
        var next = part[index];
        if (char.IsSurrogate(next) || IsOpeningPunctuation(previous) || IsClosingPunctuation(next))
        {
            return false;
        }
        return IsCjk(previous) || IsCjk(next);
    }

    private static bool IsCjk(char c) =>
        c is >= '\u3000' and <= '\u30FF' or >= '\u3400' and <= '\u4DBF' or >= '\u4E00' and <= '\u9FFF'
            or >= '\uAC00' and <= '\uD7AF' or >= '\uF900' and <= '\uFAFF' or >= '\uFF00' and <= '\uFFEF';

    private static bool IsOpeningPunctuation(char c) => "（《〈「『【〔［｛“‘".Contains(c);

    private static bool IsClosingPunctuation(char c) => "，。、！？；：）》〉」』】〕］｝”’…·".Contains(c);

    private static TextLayout Shape(string text, in TextEffectsStyle style, double maxWidth = double.PositiveInfinity,
                                    TextWrapping wrapping = TextWrapping.NoWrap) =>
        new(text, style.Typeface, style.FontSize, style.Brush, textWrapping: wrapping, maxWidth: maxWidth,
            lineHeight: style.LineHeight, letterSpacing: style.LetterSpacing);

    /// <summary>Lays out words, wrapping at <paramref name="maxWidth"/>; returns false when nothing changed.</summary>
    public bool BuildWords(string text, in TextEffectsStyle style, double maxWidth, bool balance, bool letters)
    {
        if (Unchanged(new BuildKey('w', text, style, Math.Round(maxWidth, 1), balance, letters)))
        {
            return false;
        }
        DisposeLayouts();
        LineHeight = style.LineHeight;
        double space;
        using (var spaceLayout = Shape(" ", style))
        {
            space = spaceLayout.WidthIncludingTrailingWhitespace;
        }
        var forced = Tokenize(text);
        var index = 0;
        var perLine = new List<List<Word>>();
        for (var f = 0; f < forced.Count; f++)
        {
            var list = new List<Word>();
            foreach (var (part, isGlued) in forced[f])
            {
                var layout = Shape(part, style);
                var word = new Word { Text = part, IsGlued = isGlued, Layout = layout, Width = layout.WidthIncludingTrailingWhitespace, Index = index++, ForcedLine = f };
                if (letters)
                {
                    ShapeLetters(word, style);
                }
                list.Add(word);
            }
            perLine.Add(list);
        }
        var y = 0.0;
        var line = 0;
        var widest = 0.0;
        foreach (var list in perLine)
        {
            if (list.Count == 0)
            {
                y += style.LineHeight;
                line++;
                continue;
            }
            var width = maxWidth;
            if (balance && !double.IsInfinity(maxWidth))
            {
                width = Balance(list, space, maxWidth);
            }
            var x = 0.0;
            var first = true;
            foreach (var word in list)
            {
                var gap = word.IsGlued ? 0 : space;
                if (!first && x + gap + word.Width > width + 0.5)
                {
                    widest = Math.Max(widest, x);
                    x = 0;
                    y += style.LineHeight;
                    line++;
                    first = true;
                }
                if (!first)
                {
                    x += gap;
                }
                word.X = x;
                word.Y = y;
                word.Line = line;
                x += word.Width;
                first = false;
                Words.Add(word);
            }
            widest = Math.Max(widest, x);
            y += style.LineHeight;
            line++;
        }
        LineCount = line;
        Size = new Size(Math.Ceiling(widest), y);
        return true;
    }

    private static void ShapeLetters(Word word, in TextEffectsStyle style)
    {
        var count = word.Text.Length;
        word.Letters = new TextLayout[count];
        word.LetterX = new double[count];
        for (var i = 0; i < count; i++)
        {
            word.Letters[i] = Shape(word.Text[i].ToString(), style);
            if (i == 0)
            {
                word.LetterX[i] = 0;
            }
            else
            {
                using var prefix = Shape(word.Text[..i], style);
                word.LetterX[i] = prefix.WidthIncludingTrailingWhitespace;
            }
        }
    }

    internal void DisposeLayouts()
    {
        for (var i = 0; i < Words.Count; i++)
        {
            var word = Words[i];
            word.Layout.Dispose();
            if (word.Letters is { } letters)
            {
                for (var j = 0; j < letters.Length; j++)
                {
                    letters[j].Dispose();
                }
            }
        }
        Words.Clear();
        for (var i = 0; i < Lines.Count; i++)
        {
            Lines[i].Layout.Dispose();
        }
        Lines.Clear();
    }

    /// <summary>Lines at <paramref name="width"/> with greedy wrapping.</summary>
    internal static int CountLines(IReadOnlyList<double> widths, double space, double width, IReadOnlyList<bool>? glued = null)
    {
        var lines = 1;
        var x = 0.0;
        var first = true;
        for (var i = 0; i < widths.Count; i++)
        {
            var w = widths[i];
            var gap = glued is not null && glued[i] ? 0 : space;
            if (!first && x + gap + w > width + 0.5)
            {
                lines++;
                x = 0;
                first = true;
            }
            x += (first ? 0 : gap) + w;
            first = false;
        }
        return lines;
    }

    /// <summary>The narrowest width that keeps the greedy line count, so lines come out evenly filled.</summary>
    internal static double Balance(IReadOnlyList<Word> words, double space, double maxWidth)
    {
        return BalanceWidths(words.Select(w => w.Width).ToList(), space, maxWidth, words.Select(w => w.IsGlued).ToList());
    }

    internal static double BalanceWidths(IReadOnlyList<double> widths, double space, double maxWidth, IReadOnlyList<bool>? glued = null)
    {
        var target = CountLines(widths, space, maxWidth, glued);
        if (target <= 1)
        {
            return maxWidth;
        }
        var lo = widths.Max();
        var hi = maxWidth;
        for (var i = 0; i < 14 && hi - lo > 0.5; i++)
        {
            var mid = (lo + hi) / 2;
            if (CountLines(widths, space, mid, glued) <= target)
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

    /// <summary>Lays out explicit lines without reflow (InViewTitle line variant).</summary>
    public bool BuildLines(IReadOnlyList<string> lines, in TextEffectsStyle style)
    {
        if (Unchanged(new BuildKey('l', string.Join("\u0001", lines), style, 0, false, false)))
        {
            return false;
        }
        Words.Clear();
        Lines.Clear();
        LineHeight = style.LineHeight;
        var y = 0.0;
        var widest = 0.0;
        foreach (var text in lines)
        {
            var layout = Shape(text, style);
            Lines.Add(new Line { Text = text, Layout = layout, Y = y, Width = layout.WidthIncludingTrailingWhitespace });
            widest = Math.Max(widest, layout.WidthIncludingTrailingWhitespace);
            y += style.LineHeight;
        }
        LineCount = lines.Count;
        Size = new Size(Math.Ceiling(widest), y);
        return true;
    }

    /// <summary>Lays out the whole text as one wrapped block (InViewTitle wipe variant).</summary>
    public bool BuildBlock(string text, in TextEffectsStyle style, double maxWidth)
    {
        if (Unchanged(new BuildKey('b', text, style, Math.Round(maxWidth, 1), false, false)))
        {
            return false;
        }
        Words.Clear();
        Lines.Clear();
        LineHeight = style.LineHeight;
        var layout = Shape(text, style, maxWidth, TextWrapping.Wrap);
        Lines.Add(new Line { Text = text, Layout = layout, Y = 0, Width = layout.Width });
        LineCount = layout.TextLines.Count;
        Size = new Size(Math.Ceiling(layout.Width), layout.Height);
        return true;
    }

    public void Invalidate() => _key = null;
}
