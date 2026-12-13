using System.Runtime.CompilerServices;

namespace TKCode.Arc.Editor.Standalone.Monarch;

/// <summary>
/// Fast-path matcher for common anchored Monarch rules: returns the matched length at index 0 of
/// <paramref name="span"/>, or -1 if the rule does not match.
/// </summary>
internal delegate int MonarchFastMatcher(ReadOnlySpan<char> span);

/// <summary>128-bit mask covering ASCII code points 0..127.</summary>
internal readonly struct AsciiCharMask(ulong low, ulong high)
{
    public static readonly AsciiCharMask Empty = new(0, 0);
    public static readonly AsciiCharMask All = new(ulong.MaxValue, ulong.MaxValue);

    public ulong Low { get; } = low;

    public ulong High { get; } = high;

    public bool IsAll => Low == ulong.MaxValue && High == ulong.MaxValue;

    public bool IsEmpty => Low == 0 && High == 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Contains(char c)
    {
        if (c < 64)
        {
            return (Low & (1UL << c)) != 0;
        }

        if (c < 128)
        {
            return (High & (1UL << (c - 64))) != 0;
        }

        return false;
    }

    public AsciiCharMask With(char c, bool ignoreCase = false)
    {
        var result = WithSingle(c);
        if (ignoreCase)
        {
            if (c is >= 'a' and <= 'z')
            {
                result = result.WithSingle((char)(c - 32));
            }
            else if (c is >= 'A' and <= 'Z')
            {
                result = result.WithSingle((char)(c + 32));
            }
        }

        return result;
    }

    private AsciiCharMask WithSingle(char c)
    {
        if (c < 64)
        {
            return new AsciiCharMask(Low | (1UL << c), High);
        }

        if (c < 128)
        {
            return new AsciiCharMask(Low, High | (1UL << (c - 64)));
        }

        return this;
    }

    public AsciiCharMask WithRange(char start, char end, bool ignoreCase = false)
    {
        if (start > end)
        {
            return this;
        }

        var result = this;
        var limit = end < 127 ? end : (char)127;
        for (var c = start; c <= limit; c++)
        {
            result = result.With(c, ignoreCase);
        }

        return result;
    }

    public AsciiCharMask Union(AsciiCharMask other) => new(Low | other.Low, High | other.High);

    public AsciiCharMask Complement() => new(~Low, ~High);
}

/// <summary>Per-state rule table indexed by leading ASCII character to avoid scanning non-matching rules.</summary>
internal sealed class CompiledStateDispatch
{
    public CompiledStateDispatch(IReadOnlyList<CompiledRule> rules)
    {
        var all = new CompiledRule[rules.Count];
        for (var i = 0; i < rules.Count; i++)
        {
            all[i] = rules[i];
        }

        AllRules = all;
        var buckets = new CompiledRule[128][];
        var scratch = new List<CompiledRule>(rules.Count);

        for (var ch = 0; ch < 128; ch++)
        {
            scratch.Clear();
            var c = (char)ch;
            for (var i = 0; i < all.Length; i++)
            {
                var rule = all[i];
                if (rule.CanMatchEmpty || rule.FirstAsciiMask.Contains(c))
                {
                    scratch.Add(rule);
                }
            }

            buckets[ch] = scratch.Count == all.Length ? all : scratch.ToArray();
        }

        AsciiRules = buckets;
    }

    public CompiledRule[] AllRules { get; }

    public CompiledRule[][] AsciiRules { get; }
}

/// <summary>
/// Conservative first-character analysis and zero-allocation span fast-path matchers for compiled Monarch rules.
/// </summary>
internal static class MonarchFastMatch
{
    private static readonly AsciiCharMask s_digitMask = AsciiCharMask.Empty.WithRange('0', '9');
    private static readonly AsciiCharMask s_wordMask = AsciiCharMask.Empty
        .WithRange('0', '9')
        .WithRange('A', 'Z')
        .WithRange('a', 'z')
        .With('_');
    private static readonly AsciiCharMask s_asciiWhitespaceMask = AsciiCharMask.Empty
        .With(' ')
        .With('\t')
        .With('\n')
        .With('\r')
        .With('\v')
        .With('\f');

    /// <summary>
    /// Computes a conservative ASCII first-character mask for a regex pattern body (without the outer <c>^(?:...)</c>).
    /// Never produces false negatives: any unrecognized or lookaround construct returns <see cref="AsciiCharMask.All"/>.
    /// </summary>
    public static (AsciiCharMask Mask, bool CanMatchEmpty) ComputeFirstAsciiMask(string body, bool ignoreCase)
    {
        if (string.IsNullOrEmpty(body))
        {
            return (AsciiCharMask.All, true);
        }

        return AnalyzeAlternation(body.AsSpan(), ignoreCase);
    }

    /// <summary>
    /// Attempts to build a semantically equivalent zero-allocation span matcher for simple anchored Monarch patterns.
    /// Returns null for any pattern that is not strictly covered.
    /// </summary>
    public static MonarchFastMatcher? TryCreateFastMatcher(string body, bool ignoreCase, bool unicode)
    {
        if (body.Length == 0)
        {
            return static _ => 0;
        }

        var span = UnwrapNonCapturingGroup(body.AsSpan());
        if (span.IsEmpty)
        {
            return static _ => 0;
        }

        // 1. \s+ (JS whitespace)
        if (span.SequenceEqual("\\s+".AsSpan()))
        {
            return static input =>
            {
                var i = 0;
                while (i < input.Length && IsJsWhitespace(input[i]))
                {
                    i++;
                }

                return i > 0 ? i : -1;
            };
        }

        // 2. \d+ (ECMAScript ASCII digits)
        if (span.SequenceEqual("\\d+".AsSpan()))
        {
            return static input =>
            {
                var i = 0;
                while (i < input.Length && (uint)(input[i] - '0') <= 9u)
                {
                    i++;
                }

                return i > 0 ? i : -1;
            };
        }

        // 3. Single char class [...] or [...]+
        if (span[0] == '[')
        {
            var pos = 0;
            if (TryParseExactAsciiClass(span, ref pos, ignoreCase, out var mask, out var negated))
            {
                if (pos == span.Length)
                {
                    // Single character class [...]
                    return negated
                        ? input => input.Length > 0 && (input[0] >= 128 || !mask.Contains(input[0])) ? 1 : -1
                        : input => input.Length > 0 && mask.Contains(input[0]) ? 1 : -1;
                }

                if (pos == span.Length - 1 && span[pos] == '+')
                {
                    // One-or-more character class [...]+
                    return negated
                        ? input =>
                        {
                            var i = 0;
                            while (i < input.Length && (input[i] >= 128 || !mask.Contains(input[i])))
                            {
                                i++;
                            }

                            return i > 0 ? i : -1;
                        }
                        : input =>
                        {
                            var i = 0;
                            while (i < input.Length && mask.Contains(input[i]))
                            {
                                i++;
                            }

                            return i > 0 ? i : -1;
                        };
                }

                // Identifier-like: [first][rest]* or [first][rest]+ or [first]\w* or [first]\w+
                if (!negated && TryParseTrailingClassOrWord(span[pos..], ignoreCase, out var restMask, out var oneOrMore))
                {
                    return oneOrMore
                        ? input =>
                        {
                            if (input.Length < 2 || !mask.Contains(input[0]) || !restMask.Contains(input[1]))
                            {
                                return -1;
                            }

                            var i = 2;
                            while (i < input.Length && restMask.Contains(input[i]))
                            {
                                i++;
                            }

                            return i;
                        }
                        : input =>
                        {
                            if (input.Length == 0 || !mask.Contains(input[0]))
                            {
                                return -1;
                            }

                            var i = 1;
                            while (i < input.Length && restMask.Contains(input[i]))
                            {
                                i++;
                            }

                            return i;
                        };
                }
            }
        }

        // 4. Optional single ASCII prefix + identifier: e.g. @?[a-zA-Z_]\w* or \@?[a-zA-Z_]\w*
        if (span.Length > 3)
        {
            var hasOptionalPrefix = false;
            var prefixChar = '\0';
            var restStart = 0;
            if (span[1] == '?' && IsPlainAsciiLiteralChar(span[0]))
            {
                hasOptionalPrefix = true;
                prefixChar = span[0];
                restStart = 2;
            }
            else if (span[0] == '\\' && span[2] == '?' && TryResolveLiteralEscape(span[1], out var escapedPrefix) && escapedPrefix < 128)
            {
                hasOptionalPrefix = true;
                prefixChar = escapedPrefix;
                restStart = 3;
            }

            if (hasOptionalPrefix)
            {
                var rest = span[restStart..];
                if (rest.Length > 0 && rest[0] == '[')
                {
                    var pos = 0;
                    if (TryParseExactAsciiClass(rest, ref pos, ignoreCase, out var firstMask, out var negated)
                        && !negated
                        && TryParseTrailingClassOrWord(rest[pos..], ignoreCase, out var restMask, out var oneOrMore)
                        && !oneOrMore)
                    {
                        var prefixMask = AsciiCharMask.Empty.With(prefixChar, ignoreCase);
                        return input =>
                        {
                            if (input.Length == 0)
                            {
                                return -1;
                            }

                            var idx = 0;
                            if (prefixMask.Contains(input[0]))
                            {
                                idx = 1;
                            }

                            if (idx >= input.Length || !firstMask.Contains(input[idx]))
                            {
                                return -1;
                            }

                            idx++;
                            while (idx < input.Length && restMask.Contains(input[idx]))
                            {
                                idx++;
                            }

                            return idx;
                        };
                    }
                }
            }
        }

        // 5. Literal prefix + ".*$" or ".*" (e.g. //.*$, #.*$, --.*$)
        if (!unicode)
        {
            var endsWithDotStarDollar = span.Length >= 4 && span.EndsWith(".*$".AsSpan());
            var endsWithDotStar = !endsWithDotStarDollar && span.Length >= 3 && span.EndsWith(".*".AsSpan());
            if (endsWithDotStarDollar || endsWithDotStar)
            {
                var prefixBody = span[..(span.Length - (endsWithDotStarDollar ? 3 : 2))];
                if (TryExtractPlainLiteral(prefixBody, out var prefix) && prefix.Length > 0)
                {
                    var comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                    if (endsWithDotStarDollar)
                    {
                        return input =>
                        {
                            if (!input.StartsWith(prefix, comparison))
                            {
                                return -1;
                            }

                            for (var i = prefix.Length; i < input.Length; i++)
                            {
                                var ch = input[i];
                                if (ch is '\n' or '\r' or '\u2028' or '\u2029')
                                {
                                    return -1;
                                }
                            }

                            return input.Length;
                        };
                    }

                    return input =>
                    {
                        if (!input.StartsWith(prefix, comparison))
                        {
                            return -1;
                        }

                        var i = prefix.Length;
                        while (i < input.Length)
                        {
                            var ch = input[i];
                            if (ch is '\n' or '\r' or '\u2028' or '\u2029')
                            {
                                break;
                            }

                            i++;
                        }

                        return i;
                    };
                }
            }
        }

        // 6. Pure literal string (e.g. "/*", "*/", "\"", "'", "\"\"\"")
        if (TryExtractPlainLiteral(span, out var literal) && literal.Length > 0)
        {
            if (literal.Length == 1)
            {
                var single = literal[0];
                if (!ignoreCase)
                {
                    return input => input.Length > 0 && input[0] == single ? 1 : -1;
                }

                var mask = AsciiCharMask.Empty.With(single, ignoreCase: true);
                if (single < 128)
                {
                    return input => input.Length > 0 && mask.Contains(input[0]) ? 1 : -1;
                }
            }

            var comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            var litLen = literal.Length;
            return input => input.StartsWith(literal, comparison) ? litLen : -1;
        }

        return null;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsJsWhitespace(char c)
    {
        if (c <= ' ')
        {
            return c is ' ' or '\t' or '\n' or '\r' or '\v' or '\f';
        }

        if (c < 0x00A0)
        {
            return false;
        }

        return c is '\u00A0' or '\u1680' or (>= '\u2000' and <= '\u200A')
            or '\u2028' or '\u2029' or '\u202F' or '\u205F' or '\u3000' or '\uFEFF';
    }

    private static ReadOnlySpan<char> UnwrapNonCapturingGroup(ReadOnlySpan<char> span)
    {
        while (span.Length >= 4 && span[0] == '(' && span[1] == '?' && span[2] == ':' && span[^1] == ')')
        {
            var depth = 0;
            var inClass = false;
            var wrapsAll = true;
            for (var i = 0; i < span.Length; i++)
            {
                var c = span[i];
                if (c == '\\')
                {
                    i++;
                    continue;
                }

                if (inClass)
                {
                    if (c == ']')
                    {
                        inClass = false;
                    }

                    continue;
                }

                if (c == '[')
                {
                    inClass = true;
                }
                else if (c == '(')
                {
                    depth++;
                }
                else if (c == ')')
                {
                    depth--;
                    if (depth == 0 && i < span.Length - 1)
                    {
                        wrapsAll = false;
                        break;
                    }
                }
            }

            if (!wrapsAll || depth != 0)
            {
                break;
            }

            span = span[3..^1];
        }

        return span;
    }

    private static bool TryParseTrailingClassOrWord(
        ReadOnlySpan<char> tail,
        bool ignoreCase,
        out AsciiCharMask mask,
        out bool oneOrMore)
    {
        mask = AsciiCharMask.Empty;
        oneOrMore = false;
        if (tail.Length < 2)
        {
            return false;
        }

        var quant = tail[^1];
        if (quant is not ('*' or '+'))
        {
            return false;
        }

        oneOrMore = quant == '+';
        var inner = tail[..^1];
        if (inner.SequenceEqual("\\w".AsSpan()))
        {
            mask = s_wordMask;
            return true;
        }

        if (inner.Length >= 3 && inner[0] == '[')
        {
            var pos = 0;
            if (TryParseExactAsciiClass(inner, ref pos, ignoreCase, out mask, out var negated) && !negated && pos == inner.Length)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsPlainAsciiLiteralChar(char c) =>
        c < 128 && c is not ('\\' or '.' or '^' or '$' or '*' or '+' or '?' or '(' or ')' or '[' or ']' or '{' or '}' or '|');

    private static bool TryExtractPlainLiteral(ReadOnlySpan<char> span, out string literal)
    {
        literal = string.Empty;
        if (span.IsEmpty)
        {
            return false;
        }

        Span<char> buffer = span.Length <= 64 ? stackalloc char[span.Length] : new char[span.Length];
        var len = 0;
        for (var i = 0; i < span.Length; i++)
        {
            var c = span[i];
            if (c == '\\')
            {
                if (i + 1 >= span.Length)
                {
                    return false;
                }

                var next = span[++i];
                if (!TryResolveLiteralEscape(next, out var escaped))
                {
                    return false;
                }

                buffer[len++] = escaped;
            }
            else if (IsPlainAsciiLiteralChar(c))
            {
                buffer[len++] = c;
            }
            else
            {
                return false;
            }
        }

        literal = new string(buffer[..len]);
        return true;
    }

    private static bool TryResolveLiteralEscape(char c, out char resolved)
    {
        switch (c)
        {
            case 't':
                resolved = '\t';
                return true;
            case 'n':
                resolved = '\n';
                return true;
            case 'r':
                resolved = '\r';
                return true;
            case 'f':
                resolved = '\f';
                return true;
            case 'v':
                resolved = '\v';
                return true;
            case '/':
            case '.':
            case '+':
            case '*':
            case '?':
            case '(':
            case ')':
            case '[':
            case ']':
            case '{':
            case '}':
            case '^':
            case '$':
            case '|':
            case '\\':
            case '-':
            case '"':
            case '\'':
            case '`':
            case '!':
            case '@':
            case '#':
            case '%':
            case '&':
            case '=':
            case '<':
            case '>':
            case ':':
            case ';':
            case ',':
            case '~':
            case ' ':
                resolved = c;
                return true;
            default:
                resolved = default;
                return false;
        }
    }

    /// <summary>
    /// Parses an exact character class <c>[...]</c> whose contents are purely ASCII characters/ranges/shorthands.
    /// Returns false if the class contains non-ASCII characters, Unicode properties, or unsupported escapes.
    /// </summary>
    private static bool TryParseExactAsciiClass(
        ReadOnlySpan<char> pattern,
        ref int pos,
        bool ignoreCase,
        out AsciiCharMask mask,
        out bool negated)
    {
        mask = AsciiCharMask.Empty;
        negated = false;

        if (pos >= pattern.Length || pattern[pos] != '[')
        {
            return false;
        }

        var i = pos + 1;
        if (i < pattern.Length && pattern[i] == '^')
        {
            negated = true;
            i++;
        }

        if (i >= pattern.Length || pattern[i] == ']')
        {
            // Empty class [] or [^]
            return false;
        }

        var hasPrev = false;
        var prevChar = '\0';

        while (i < pattern.Length && pattern[i] != ']')
        {
            var c = pattern[i];
            if (c == '-' && hasPrev && i + 1 < pattern.Length && pattern[i + 1] != ']')
            {
                i++;
                if (!TryReadClassSingleAsciiChar(pattern, ref i, out var rangeEnd))
                {
                    return false;
                }

                mask = mask.WithRange(prevChar, rangeEnd, ignoreCase);
                hasPrev = false;
                continue;
            }

            if (c == '\\')
            {
                if (i + 1 >= pattern.Length)
                {
                    return false;
                }

                var esc = pattern[i + 1];
                switch (esc)
                {
                    case 'd':
                        mask = mask.Union(s_digitMask);
                        i += 2;
                        hasPrev = false;
                        continue;
                    case 'w':
                        mask = mask.Union(s_wordMask);
                        i += 2;
                        hasPrev = false;
                        continue;
                    case 's':
                        // JS \s includes non-ASCII whitespace, so an exact class cannot treat \s as ASCII-only
                        return false;
                    case 'D':
                    case 'W':
                    case 'S':
                    case 'p':
                    case 'P':
                    case 'u':
                    case 'x':
                    case '0':
                    case '1':
                    case '2':
                    case '3':
                    case '4':
                    case '5':
                    case '6':
                    case '7':
                    case '8':
                    case '9':
                        return false;
                    default:
                        if (!TryResolveLiteralEscape(esc, out var resolved))
                        {
                            return false;
                        }

                        mask = mask.With(resolved, ignoreCase);
                        prevChar = resolved;
                        hasPrev = true;
                        i += 2;
                        continue;
                }
            }

            if (c >= 128)
            {
                return false;
            }

            mask = mask.With(c, ignoreCase);
            prevChar = c;
            hasPrev = true;
            i++;
        }

        if (i >= pattern.Length || pattern[i] != ']')
        {
            return false;
        }

        pos = i + 1;
        return true;
    }

    private static bool TryReadClassSingleAsciiChar(ReadOnlySpan<char> pattern, ref int pos, out char ch)
    {
        ch = '\0';
        if (pos >= pattern.Length)
        {
            return false;
        }

        var c = pattern[pos];
        if (c == '\\')
        {
            if (pos + 1 >= pattern.Length || !TryResolveLiteralEscape(pattern[pos + 1], out ch))
            {
                return false;
            }

            pos += 2;
            return ch < 128;
        }

        if (c >= 128)
        {
            return false;
        }

        ch = c;
        pos++;
        return true;
    }

    // ---- Conservative first-ASCII-char analyzer ----

    private static (AsciiCharMask Mask, bool CanMatchEmpty) AnalyzeAlternation(ReadOnlySpan<char> pattern, bool ignoreCase)
    {
        var totalMask = AsciiCharMask.Empty;
        var anyCanBeEmpty = false;

        var start = 0;
        var depth = 0;
        var inClass = false;
        for (var i = 0; i <= pattern.Length; i++)
        {
            if (i == pattern.Length || (!inClass && depth == 0 && pattern[i] == '|'))
            {
                var (branchMask, branchEmpty) = AnalyzeSequence(pattern[start..i], ignoreCase);
                totalMask = totalMask.Union(branchMask);
                anyCanBeEmpty |= branchEmpty;
                if (totalMask.IsAll && anyCanBeEmpty)
                {
                    return (AsciiCharMask.All, true);
                }

                start = i + 1;
                continue;
            }

            var c = pattern[i];
            if (c == '\\')
            {
                i++;
                continue;
            }

            if (inClass)
            {
                if (c == ']')
                {
                    inClass = false;
                }

                continue;
            }

            if (c == '[')
            {
                inClass = true;
            }
            else if (c == '(')
            {
                depth++;
            }
            else if (c == ')')
            {
                depth--;
            }
        }

        return (totalMask, anyCanBeEmpty);
    }

    private static (AsciiCharMask Mask, bool CanMatchEmpty) AnalyzeSequence(ReadOnlySpan<char> seq, bool ignoreCase)
    {
        if (seq.IsEmpty)
        {
            return (AsciiCharMask.Empty, true);
        }

        var mask = AsciiCharMask.Empty;
        var i = 0;
        while (i < seq.Length)
        {
            var c = seq[i];
            AsciiCharMask atomMask;
            bool atomCanBeEmpty;

            if (c is '^' or '$')
            {
                i++;
                continue;
            }

            if (c == '(')
            {
                // Find matching ')'
                var closeIdx = FindMatchingParen(seq, i);
                if (closeIdx < 0)
                {
                    return (AsciiCharMask.All, true);
                }

                var inner = seq[(i + 1)..closeIdx];
                if (inner.Length >= 2 && inner[0] == '?')
                {
                    if (inner[1] == ':')
                    {
                        (atomMask, atomCanBeEmpty) = AnalyzeAlternation(inner[2..], ignoreCase);
                    }
                    else
                    {
                        // Lookahead / lookbehind / named / flags: conservatively accept all
                        return (AsciiCharMask.All, true);
                    }
                }
                else
                {
                    (atomMask, atomCanBeEmpty) = AnalyzeAlternation(inner, ignoreCase);
                }

                i = closeIdx + 1;
            }
            else if (c == '[')
            {
                var nextPos = i;
                if (TryParseConservativeClassMask(seq, ref nextPos, ignoreCase, out var classMask))
                {
                    atomMask = classMask;
                    atomCanBeEmpty = false;
                    i = nextPos;
                }
                else
                {
                    return (AsciiCharMask.All, true);
                }
            }
            else if (c == '.')
            {
                atomMask = AsciiCharMask.All;
                atomCanBeEmpty = false;
                i++;
            }
            else if (c == '\\')
            {
                if (i + 1 >= seq.Length)
                {
                    return (AsciiCharMask.All, true);
                }

                var esc = seq[i + 1];
                switch (esc)
                {
                    case 'b':
                    case 'B':
                        i += 2;
                        continue;
                    case 'd':
                        atomMask = s_digitMask;
                        atomCanBeEmpty = false;
                        i += 2;
                        break;
                    case 'D':
                        atomMask = s_digitMask.Complement();
                        atomCanBeEmpty = false;
                        i += 2;
                        break;
                    case 'w':
                        atomMask = s_wordMask;
                        atomCanBeEmpty = false;
                        i += 2;
                        break;
                    case 'W':
                        atomMask = s_wordMask.Complement();
                        atomCanBeEmpty = false;
                        i += 2;
                        break;
                    case 's':
                        atomMask = s_asciiWhitespaceMask;
                        atomCanBeEmpty = false;
                        i += 2;
                        break;
                    case 'S':
                        atomMask = s_asciiWhitespaceMask.Complement();
                        atomCanBeEmpty = false;
                        i += 2;
                        break;
                    default:
                        if (TryResolveLiteralEscape(esc, out var resolved))
                        {
                            atomMask = AsciiCharMask.Empty.With(resolved, ignoreCase);
                            atomCanBeEmpty = false;
                            i += 2;
                        }
                        else
                        {
                            return (AsciiCharMask.All, true);
                        }

                        break;
                }
            }
            else if (c is '*' or '+' or '?' or '{' or '}' or ')')
            {
                return (AsciiCharMask.All, true);
            }
            else
            {
                atomMask = c < 128 ? AsciiCharMask.Empty.With(c, ignoreCase) : AsciiCharMask.Empty;
                atomCanBeEmpty = false;
                i++;
            }

            // Check trailing quantifier on this atom
            var quantAllowsZero = ConsumeQuantifier(seq, ref i);
            mask = mask.Union(atomMask);

            if (!atomCanBeEmpty && !quantAllowsZero)
            {
                return (mask, false);
            }
        }

        return (mask, true);
    }

    private static int FindMatchingParen(ReadOnlySpan<char> span, int openIdx)
    {
        var depth = 0;
        var inClass = false;
        for (var i = openIdx; i < span.Length; i++)
        {
            var c = span[i];
            if (c == '\\')
            {
                i++;
                continue;
            }

            if (inClass)
            {
                if (c == ']')
                {
                    inClass = false;
                }

                continue;
            }

            if (c == '[')
            {
                inClass = true;
            }
            else if (c == '(')
            {
                depth++;
            }
            else if (c == ')')
            {
                depth--;
                if (depth == 0)
                {
                    return i;
                }
            }
        }

        return -1;
    }

    private static bool ConsumeQuantifier(ReadOnlySpan<char> seq, ref int pos)
    {
        if (pos >= seq.Length)
        {
            return false;
        }

        var c = seq[pos];
        bool allowsZero;
        if (c == '?')
        {
            allowsZero = true;
            pos++;
        }
        else if (c == '*')
        {
            allowsZero = true;
            pos++;
        }
        else if (c == '+')
        {
            allowsZero = false;
            pos++;
        }
        else if (c == '{')
        {
            var close = seq[pos..].IndexOf('}');
            if (close < 0)
            {
                return true;
            }

            var inner = seq.Slice(pos + 1, close - 1);
            var comma = inner.IndexOf(',');
            var minSlice = comma >= 0 ? inner[..comma] : inner;
            allowsZero = !int.TryParse(minSlice, out var min) || min == 0;
            pos += close + 1;
        }
        else
        {
            return false;
        }

        // Optional lazy '?' or possessive '+' modifier
        if (pos < seq.Length && seq[pos] is '?' or '+')
        {
            pos++;
        }

        return allowsZero;
    }

    private static bool TryParseConservativeClassMask(
        ReadOnlySpan<char> pattern,
        ref int pos,
        bool ignoreCase,
        out AsciiCharMask result)
    {
        result = AsciiCharMask.Empty;
        if (pos >= pattern.Length || pattern[pos] != '[')
        {
            return false;
        }

        var i = pos + 1;
        var negated = false;
        if (i < pattern.Length && pattern[i] == '^')
        {
            negated = true;
            i++;
        }

        if (i >= pattern.Length || pattern[i] == ']')
        {
            return false;
        }

        var innerMask = AsciiCharMask.Empty;
        var hasPrev = false;
        var prevChar = '\0';
        var unknownInNegated = false;

        while (i < pattern.Length && pattern[i] != ']')
        {
            var c = pattern[i];
            if (c == '-' && hasPrev && i + 1 < pattern.Length && pattern[i + 1] != ']')
            {
                i++;
                if (TryReadClassSingleAsciiChar(pattern, ref i, out var rangeEnd))
                {
                    innerMask = innerMask.WithRange(prevChar, rangeEnd, ignoreCase);
                }
                else
                {
                    return false;
                }

                hasPrev = false;
                continue;
            }

            if (c == '\\')
            {
                if (i + 1 >= pattern.Length)
                {
                    return false;
                }

                var esc = pattern[i + 1];
                switch (esc)
                {
                    case 'd':
                        innerMask = innerMask.Union(s_digitMask);
                        i += 2;
                        hasPrev = false;
                        continue;
                    case 'D':
                        innerMask = innerMask.Union(s_digitMask.Complement());
                        i += 2;
                        hasPrev = false;
                        continue;
                    case 'w':
                        innerMask = innerMask.Union(s_wordMask);
                        i += 2;
                        hasPrev = false;
                        continue;
                    case 'W':
                        innerMask = innerMask.Union(s_wordMask.Complement());
                        i += 2;
                        hasPrev = false;
                        continue;
                    case 's':
                        innerMask = innerMask.Union(s_asciiWhitespaceMask);
                        i += 2;
                        hasPrev = false;
                        continue;
                    case 'S':
                        innerMask = innerMask.Union(s_asciiWhitespaceMask.Complement());
                        i += 2;
                        hasPrev = false;
                        continue;
                    default:
                        if (TryResolveLiteralEscape(esc, out var resolved))
                        {
                            innerMask = innerMask.With(resolved, ignoreCase);
                            prevChar = resolved;
                            hasPrev = true;
                            i += 2;
                            continue;
                        }

                        // Unknown escape (like \uXXXX, \xHH, \p{...}): conservative fallback
                        return false;
                }
            }

            if (c < 128)
            {
                innerMask = innerMask.With(c, ignoreCase);
                prevChar = c;
                hasPrev = true;
            }
            else
            {
                unknownInNegated |= negated;
                hasPrev = false;
            }

            i++;
        }

        if (i >= pattern.Length || pattern[i] != ']')
        {
            return false;
        }

        pos = i + 1;
        if (negated)
        {
            result = unknownInNegated ? AsciiCharMask.All : innerMask.Complement();
        }
        else
        {
            result = innerMask;
        }

        return true;
    }
}
