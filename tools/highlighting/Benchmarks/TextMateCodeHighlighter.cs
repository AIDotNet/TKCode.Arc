using System.Collections.Frozen;
using System.Collections.Immutable;
using StreamMark.Core.Highlighting;
using StreamMark.Highlighting.TextMate;
using TextMateSharp.Grammars;

namespace TKCode.Arc;

/// <summary>
/// The TextMate highlighter that <c>UseArcHighlighting()</c> installed before 1.3.3, kept here only as the reference the
/// benchmarks compare the Monarch engine with (speed, and the role of every character). Sources are tokenized with
/// VS Code's Light+ theme and each Light+ token color is read back as one of Arc's nine roles. The role table was built
/// from <c>light_plus.json</c> + <c>light_vs.json</c> in TextMateSharp.Grammars 2.0.4; a few colors mean different roles
/// per language family. Arc's punctuation role is restored by character class inside uncolored, keyword, type, function
/// and tag runs, as the Monarch engine does.
/// </summary>
internal sealed class TextMateCodeHighlighter : ICodeSyntaxHighlighter
{
    /// <summary>The process-wide instance.</summary>
    public static TextMateCodeHighlighter Shared { get; } = new();

    private TextMateCodeHighlighter()
    {
    }

    /// <inheritdoc />
    public bool SupportsLanguage(string language) => !string.IsNullOrWhiteSpace(language) && Engine.SupportsLanguage(language);

    /// <inheritdoc />
    public ICodeSyntaxSession CreateSession(string language)
        => new Session(Engine.CreateSession(language, SessionTheme), FamilyOf(language));

    /// <inheritdoc />
    public Task PrewarmAsync(IEnumerable<string> languages)
        // Sessions always use the Light+ context (the role table), so only that one is warmed.
        => Engine.PrewarmAsync(SessionTheme, languages);

    // Light+ token colors (0xAARRGGBB), see light_plus.json / light_vs.json.
    private const uint LpComment = 0xFF008000;      // comment
    private const uint LpString = 0xFFA31515;       // string
    private const uint LpRegex = 0xFF811F3F;        // string.regexp, constant.regexp, regex character classes
    private const uint LpRegexGroup = 0xFFD16969;   // regex groups
    private const uint LpEscape = 0xFFEE0000;       // constant.character.escape, regex anchors
    private const uint LpNumber = 0xFF098658;       // constant.numeric, keyword.other.unit
    private const uint LpKeyword = 0xFF0000FF;      // keyword, storage, constant.language; attribute values in markup
    private const uint LpControl = 0xFFAF00DB;      // keyword.control
    private const uint LpType = 0xFF267F99;         // entity.name.type, support.class/type; JSON keys, CSS properties
    private const uint LpFunction = 0xFF795E26;     // entity.name.function, support.function
    private const uint LpAttribute = 0xFFFF0000;    // entity.other.attribute-name, support.type.property-name
    private const uint LpTag = 0xFF800000;          // entity.name.tag, punctuation.definition.tag; YAML keys, CSS selectors
    private const uint LpValue = 0xFF0451A5;        // CSS property values, JSON keys (light_vs)

    private static readonly FrozenDictionary<uint, CodeBlockSyntaxKind> s_roles = new Dictionary<uint, CodeBlockSyntaxKind>
    {
        [LpComment] = CodeBlockSyntaxKind.Comment,
        [LpString] = CodeBlockSyntaxKind.String,
        [LpRegex] = CodeBlockSyntaxKind.String,
        [LpRegexGroup] = CodeBlockSyntaxKind.String,
        [LpEscape] = CodeBlockSyntaxKind.String,
        [LpNumber] = CodeBlockSyntaxKind.Number,
        [LpKeyword] = CodeBlockSyntaxKind.Keyword,
        [LpControl] = CodeBlockSyntaxKind.Keyword,
        [LpType] = CodeBlockSyntaxKind.Type,
        [LpFunction] = CodeBlockSyntaxKind.Function,
        [LpAttribute] = CodeBlockSyntaxKind.Property,
        [LpTag] = CodeBlockSyntaxKind.Tag,
        // Variables (#001080), constants (#0070C1), CSS values (#0451A5), diff headers and invalid text stay plain.
    }.ToFrozenDictionary();

    private static readonly Lazy<TextMateSyntaxHighlighter> s_engine = new(
        static () => new TextMateSyntaxHighlighter(ThemeName.LightPlus, ThemeName.LightPlus), LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The shared TextMate highlighter (grammars load once per process, lazily, on first use).</summary>
    public static TextMateSyntaxHighlighter Engine => s_engine.Value;

    /// <summary>The theme every session is created with: the role table belongs to Light+.</summary>
    public const HighlightThemeKind SessionTheme = HighlightThemeKind.Light;

    /// <summary>The language family of a fence or <see cref="CodeBlock.Language"/> name (<see cref="CodeSyntaxSpans.FamilyOf"/>).</summary>
    public static CodeBlockLanguageFamily FamilyOf(string? language) => CodeSyntaxSpans.FamilyOf(language);

    /// <summary>The Arc role of a Light+ token color in <paramref name="family"/>; 0 (editor foreground) is plain.</summary>
    public static CodeBlockSyntaxKind RoleOf(uint foreground, CodeBlockLanguageFamily family)
    {
        if (foreground == 0)
        {
            return CodeBlockSyntaxKind.None;
        }
        switch (family)
        {
            case CodeBlockLanguageFamily.Markup when foreground == LpKeyword:
                return CodeBlockSyntaxKind.String; // attribute values
            case CodeBlockLanguageFamily.Json when foreground is LpType or LpValue:
                return CodeBlockSyntaxKind.Property; // keys
            case CodeBlockLanguageFamily.Yaml when foreground == LpTag:
                return CodeBlockSyntaxKind.Property; // keys
            case CodeBlockLanguageFamily.Yaml when foreground == LpKeyword:
                return CodeBlockSyntaxKind.String; // unquoted scalars
            case CodeBlockLanguageFamily.Css when foreground == LpType:
                return CodeBlockSyntaxKind.Property; // property names
        }
        return s_roles.GetValueOrDefault(foreground);
    }

    /// <summary>
    /// Appends the role spans of one line (absolute offsets, adjacent equal roles merged). Plain text is not added.
    /// <paramref name="inMarkupComment"/> carries an open <c>&lt;!--</c> from line to line.
    /// </summary>
    public static void AppendLine(string code, int lineStart, int lineEnd, ImmutableArray<HighlightToken> tokens, CodeBlockLanguageFamily family,
                                  ref bool inMarkupComment, List<CodeBlockSyntaxSpan> output)
    {
        if (family == CodeBlockLanguageFamily.Diff)
        {
            CodeSyntaxSpans.AppendDiffLine(code, lineStart, lineEnd, output);
            return;
        }
        var first = output.Count;
        var position = lineStart;
        if (!tokens.IsDefault)
        {
            foreach (var token in tokens)
            {
                var start = lineStart + token.Start;
                if (start >= lineEnd)
                {
                    break;
                }
                var end = Math.Min(lineEnd, start + token.Length);
                if (start > position)
                {
                    CodeSyntaxSpans.EmitRun(code, position, start, CodeBlockSyntaxKind.None, output);
                }
                if (end > start && start >= position)
                {
                    CodeSyntaxSpans.EmitRun(code, start, end, RoleOf(token.Foreground, family), output);
                    position = end;
                }
            }
        }
        if (lineEnd > position)
        {
            CodeSyntaxSpans.EmitRun(code, position, lineEnd, CodeBlockSyntaxKind.None, output);
        }
        if (family == CodeBlockLanguageFamily.Markup)
        {
            MarkMarkupComments(code, lineStart, lineEnd, ref inMarkupComment, output, first);
        }
    }

    /// <summary>
    /// TextMateSharp's XML grammar scopes only the delimiters of <c>&lt;!-- … --&gt;</c>; the whole comment becomes
    /// the comment role here (HTML is already right and stays unchanged).
    /// </summary>
    private static void MarkMarkupComments(string code, int lineStart, int lineEnd, ref bool inComment, List<CodeBlockSyntaxSpan> output, int first)
    {
        var position = lineStart;
        while (position < lineEnd)
        {
            int start;
            int searchFrom;
            if (inComment)
            {
                start = position;
                searchFrom = position;
            }
            else
            {
                start = code.IndexOf("<!--", position, lineEnd - position, StringComparison.Ordinal);
                if (start < 0)
                {
                    return;
                }
                inComment = true;
                searchFrom = start + 4;
            }
            var close = code.IndexOf("-->", searchFrom, lineEnd - searchFrom, StringComparison.Ordinal);
            var end = close < 0 ? lineEnd : close + 3;
            if (close >= 0)
            {
                inComment = false;
            }
            Override(output, first, start, end, CodeBlockSyntaxKind.Comment);
            position = end;
        }
    }

    /// <summary>Replaces whatever covers [<paramref name="start"/>, <paramref name="end"/>) in output[first..] with one span.</summary>
    private static void Override(List<CodeBlockSyntaxSpan> output, int first, int start, int end, CodeBlockSyntaxKind kind)
    {
        for (var i = first; i < output.Count; i++)
        {
            var span = output[i];
            var spanEnd = span.Start + span.Length;
            if (spanEnd <= start || span.Start >= end)
            {
                continue;
            }
            if (span.Start < start && spanEnd > end)
            {
                output[i] = span with { Length = start - span.Start };
                output.Insert(i + 1, new CodeBlockSyntaxSpan(end, spanEnd - end, span.Kind));
                break;
            }
            if (span.Start < start)
            {
                output[i] = span with { Length = start - span.Start };
            }
            else if (spanEnd > end)
            {
                output[i] = new CodeBlockSyntaxSpan(end, spanEnd - end, span.Kind);
            }
            else
            {
                output.RemoveAt(i);
                i--;
            }
        }
        var at = first;
        while (at < output.Count && output[at].Start < start)
        {
            at++;
        }
        output.Insert(at, new CodeBlockSyntaxSpan(start, end - start, kind));
    }

    /// <summary>
    /// One TextMate session mapped to Arc roles line by line. A line whose text, TextMate tokens and open markup
    /// comment are unchanged keeps its previous span array, so streaming and edits only map the lines that changed.
    /// </summary>
    private sealed class Session(IHighlightSession inner, CodeBlockLanguageFamily family) : ICodeSyntaxSession
    {
        private readonly List<CodeBlockSyntaxSpan> _scratch = new();
        private Line[] _lines = [];
        private ImmutableArray<CodeBlockSyntaxSpan>[] _result = [];
        private string _code = string.Empty;

        public IReadOnlyList<ImmutableArray<CodeBlockSyntaxSpan>> Update(string code)
        {
            code ??= string.Empty;
            if (ReferenceEquals(code, _code) && _result.Length > 0)
            {
                return _result;
            }
            var source = inner.Update(code);
            if (family != CodeBlockLanguageFamily.Diff && !HasTokens(source) && code.Length > 0 && !string.IsNullOrWhiteSpace(code))
            {
                // A grammar gives every non-empty line at least one token, so none at all means it did not load (an app
                // trimmed without that grammar): plain text, without the punctuation role either.
                _lines = [];
                _code = string.Empty;
                var plain = new ImmutableArray<CodeBlockSyntaxSpan>[source.Count];
                Array.Fill(plain, ImmutableArray<CodeBlockSyntaxSpan>.Empty);
                _result = plain;
                return plain;
            }
            var commonPrefix = _code.AsSpan().CommonPrefixLength(code.AsSpan());
            var lines = new Line[source.Count];
            var result = new ImmutableArray<CodeBlockSyntaxSpan>[source.Count];
            var lineStart = 0;
            var inComment = false;
            for (var i = 0; i < source.Count; i++)
            {
                if (i < _lines.Length)
                {
                    var prev = _lines[i];
                    if (prev.Start == lineStart && prev.Start + prev.Length < commonPrefix
                        && prev.Source == source[i] && prev.StartsInComment == inComment)
                    {
                        // Both the line contents and its terminating '\n' fall strictly inside the unchanged prefix.
                        lines[i] = prev;
                        inComment = prev.EndsInComment;
                        result[i] = prev.Spans;
                        lineStart = prev.Start + prev.Length + 1;
                        continue;
                    }
                }
                var newline = lineStart <= code.Length ? code.IndexOf('\n', lineStart) : -1;
                var lineEnd = newline < 0 ? code.Length : newline;
                var startsInComment = inComment;
                if (i < _lines.Length && _lines[i].Source == source[i] && _lines[i].StartsInComment == startsInComment
                    && SameText(code, lineStart, lineEnd, _lines[i]))
                {
                    lines[i] = _lines[i] with { Start = lineStart };
                    inComment = _lines[i].EndsInComment;
                }
                else
                {
                    _scratch.Clear();
                    AppendLine(code, lineStart, Math.Max(lineStart, lineEnd), source[i], family, ref inComment, _scratch);
                    lines[i] = new Line(source[i], ToLineSpans(lineStart), lineStart, Math.Max(0, lineEnd - lineStart), startsInComment, inComment);
                }
                result[i] = lines[i].Spans;
                lineStart = newline < 0 ? code.Length + 1 : newline + 1;
            }
            _lines = lines;
            _result = result;
            _code = code;
            return result;
        }

        private static bool HasTokens(IReadOnlyList<ImmutableArray<HighlightToken>> source)
        {
            foreach (var line in source)
            {
                if (!line.IsDefaultOrEmpty)
                {
                    return true;
                }
            }
            return false;
        }

        private bool SameText(string code, int start, int end, Line previous)
            => end - start == previous.Length && previous.Start + previous.Length <= _code.Length
               && code.AsSpan(start, end - start).SequenceEqual(_code.AsSpan(previous.Start, previous.Length));

        private ImmutableArray<CodeBlockSyntaxSpan> ToLineSpans(int lineStart)
        {
            if (_scratch.Count == 0)
            {
                return ImmutableArray<CodeBlockSyntaxSpan>.Empty;
            }
            var builder = ImmutableArray.CreateBuilder<CodeBlockSyntaxSpan>(_scratch.Count);
            foreach (var span in _scratch)
            {
                builder.Add(span with { Start = span.Start - lineStart });
            }
            return builder.MoveToImmutable();
        }

        public void Dispose()
        {
            inner.Dispose();
            _lines = [];
            _result = [];
            _code = string.Empty;
        }

        private readonly record struct Line(
            ImmutableArray<HighlightToken> Source,
            ImmutableArray<CodeBlockSyntaxSpan> Spans,
            int Start,
            int Length,
            bool StartsInComment,
            bool EndsInComment);
    }
}
