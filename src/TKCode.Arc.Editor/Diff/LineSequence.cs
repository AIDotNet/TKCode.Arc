// Ported from vscode (src/vs/editor/common/diff/defaultLinesDiffComputer/lineSequence.ts and the isSpace /
// LineRangeFragment of defaultLinesDiffComputer/utils.ts, commit b57d5c9e), MIT license.
// Differences: LineRangeFragment counts characters per instance in a dictionary keyed by the character instead of
// upstream's static map from characters to histogram slots (shared mutable state); the similarity is the same.

using TKCode.Arc.Editor.Diff.Algorithms;

namespace TKCode.Arc.Editor.Diff;

/// <summary>Lines as a sequence of hashes of their trimmed text.</summary>
internal sealed class LineSequence(int[] trimmedHash, IReadOnlyList<string> lines) : ISequence
{
    public int GetElement(int offset) => trimmedHash[offset];

    public int Length => trimmedHash.Length;

    public bool HasBoundaryScore => true;

    public int GetBoundaryScore(int length)
    {
        var indentationBefore = length == 0 ? 0 : GetIndentation(lines[length - 1]);
        var indentationAfter = length == lines.Count ? 0 : GetIndentation(lines[length]);
        return 1000 - (indentationBefore + indentationAfter);
    }

    public string GetText(OffsetRange range)
    {
        var parts = new string[range.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            parts[i] = lines[range.Start + i];
        }

        return string.Join('\n', parts);
    }

    /// <summary>Returns whether the lines in <paramref name="range"/> contain at most <paramref name="maxCount"/> non-whitespace characters, without allocating.</summary>
    public bool HasAtMostNonWhitespaceChars(OffsetRange range, int maxCount)
    {
        var count = 0;
        for (var i = range.Start; i < range.EndExclusive; i++)
        {
            var line = lines[i];
            for (var j = 0; j < line.Length; j++)
            {
                if (!DiffUtils.IsJsWhitespace(line[j]))
                {
                    if (++count > maxCount)
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    public bool IsStronglyEqual(int offset1, int offset2) => string.Equals(lines[offset1], lines[offset2], StringComparison.Ordinal);

    private static int GetIndentation(string str)
    {
        var i = 0;
        while (i < str.Length && (str[i] == ' ' || str[i] == '\t'))
        {
            i++;
        }

        return i;
    }
}

/// <summary>The diff's helpers of utils.ts.</summary>
internal static class DiffUtils
{
    public static bool IsSpace(int charCode) => charCode == ' ' || charCode == '\t';

    /// <summary>JavaScript's whitespace (String.prototype.trim, \s): .NET's plus the byte order mark.</summary>
    public static bool IsJsWhitespace(char c) => char.IsWhiteSpace(c) || c == '﻿';

    /// <summary>JavaScript's String.prototype.trim as a zero-allocation span slice.</summary>
    public static ReadOnlySpan<char> JsTrimSpan(ReadOnlySpan<char> s)
    {
        var start = 0;
        var end = s.Length;
        while (start < end && IsJsWhitespace(s[start]))
        {
            start++;
        }

        while (end > start && IsJsWhitespace(s[end - 1]))
        {
            end--;
        }

        return s.Slice(start, end - start);
    }

    /// <summary>JavaScript's String.prototype.trimStart as a zero-allocation span slice.</summary>
    public static ReadOnlySpan<char> JsTrimStartSpan(ReadOnlySpan<char> s)
    {
        var start = 0;
        while (start < s.Length && IsJsWhitespace(s[start]))
        {
            start++;
        }

        return s.Slice(start);
    }

    /// <summary>JavaScript's String.prototype.trimEnd as a zero-allocation span slice.</summary>
    public static ReadOnlySpan<char> JsTrimEndSpan(ReadOnlySpan<char> s)
    {
        var end = s.Length;
        while (end > 0 && IsJsWhitespace(s[end - 1]))
        {
            end--;
        }

        return s.Slice(0, end);
    }

    /// <summary>JavaScript's String.prototype.trim.</summary>
    public static string JsTrim(string s)
    {
        var span = JsTrimSpan(s.AsSpan());
        return span.Length == s.Length ? s : span.ToString();
    }

    /// <summary>JavaScript's String.prototype.trimStart.</summary>
    public static string JsTrimStart(string s)
    {
        var start = 0;
        while (start < s.Length && IsJsWhitespace(s[start]))
        {
            start++;
        }

        return start == 0 ? s : s.Substring(start);
    }

    /// <summary>JavaScript's String.prototype.trimEnd.</summary>
    public static string JsTrimEnd(string s)
    {
        var end = s.Length;
        while (end > 0 && IsJsWhitespace(s[end - 1]))
        {
            end--;
        }

        return end == s.Length ? s : s.Substring(0, end);
    }
}

/// <summary>The lines of a change with a histogram of their characters, to compare changes for move detection.</summary>
internal sealed class LineRangeFragment
{
    private readonly int _totalCount;
    private readonly int[] _asciiHistogram = new int[128];
    private readonly Dictionary<char, int>? _nonAsciiHistogram;

    public LineRangeFragment(LineRange range, IReadOnlyList<string> lines, DetailedLineRangeMapping source)
    {
        Range = range;
        Lines = lines;
        Source = source;
        var counter = 0;
        Dictionary<char, int>? nonAscii = null;
        for (var i = range.StartLineNumber - 1; i < range.EndLineNumberExclusive - 1; i++)
        {
            var line = lines[i];
            for (var j = 0; j < line.Length; j++)
            {
                var chr = line[j];
                counter++;
                if (chr < 128)
                {
                    _asciiHistogram[chr]++;
                }
                else
                {
                    nonAscii ??= [];
                    nonAscii[chr] = nonAscii.GetValueOrDefault(chr) + 1;
                }
            }

            counter++;
            _asciiHistogram['\n']++;
        }

        _nonAsciiHistogram = nonAscii;
        _totalCount = counter;
    }

    public LineRange Range { get; }

    public IReadOnlyList<string> Lines { get; }

    public DetailedLineRangeMapping Source { get; }

    public double ComputeSimilarity(LineRangeFragment other)
    {
        var sumDifferences = 0;
        var a = _asciiHistogram;
        var b = other._asciiHistogram;
        for (var i = 0; i < 128; i++)
        {
            var diff = a[i] - b[i];
            sumDifferences += diff >= 0 ? diff : -diff;
        }

        if (_nonAsciiHistogram is not null)
        {
            foreach (var (chr, count) in _nonAsciiHistogram)
            {
                var otherCount = other._nonAsciiHistogram is not null ? other._nonAsciiHistogram.GetValueOrDefault(chr) : 0;
                sumDifferences += Math.Abs(count - otherCount);
            }
        }

        if (other._nonAsciiHistogram is not null)
        {
            foreach (var (chr, count) in other._nonAsciiHistogram)
            {
                if (_nonAsciiHistogram is null || !_nonAsciiHistogram.ContainsKey(chr))
                {
                    sumDifferences += count;
                }
            }
        }

        return 1 - (sumDifferences / (double)(_totalCount + other._totalCount));
    }
}
