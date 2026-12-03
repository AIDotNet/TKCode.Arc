using System.Collections.Frozen;

namespace TKCode.Arc;

/// <summary>
/// Language groups whose tokens mean different roles (an attribute value in XML and a keyword in C# share Light+'s
/// blue; a YAML key is a "type" token in Monarch).
/// </summary>
internal enum CodeBlockLanguageFamily : byte
{
    Code,
    Markup,
    Json,
    Yaml,
    Css,

    /// <summary>Unified diffs and patches: whole lines take a role from their first character.</summary>
    Diff
}

/// <summary>
/// The engine-independent part of turning tokens into Arc role spans, shared by the TextMate and Monarch highlighters:
/// language families, Arc's punctuation character class, diff lines and the merging of adjacent equal roles.
/// </summary>
internal static class CodeSyntaxSpans
{
    // Arc's punctuation class: [{}[\]();,.<>:=+*/!?|&-]
    private const string PunctuationCharacters = "{}[]();,.<>:=+*/!?|&-";

    private static readonly FrozenDictionary<string, CodeBlockLanguageFamily> s_families = BuildFamilies();

    /// <summary>
    /// The language family of a fence or <see cref="CodeBlock.Language"/> name, normalized the way StreamMark's
    /// alias table reads it ("{.xml}", "language-xml", "xml title=a" all mean xml).
    /// </summary>
    public static CodeBlockLanguageFamily FamilyOf(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            return CodeBlockLanguageFamily.Code;
        }
        var span = TrimFence(language);
        if (span.IsEmpty || span.Length > 32)
        {
            return CodeBlockLanguageFamily.Code;
        }
        Span<char> lower = stackalloc char[span.Length];
        span.ToLowerInvariant(lower);
#if NET9_0_OR_GREATER
        return s_families.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(lower, out var family) ? family : CodeBlockLanguageFamily.Code;
#else
        return s_families.TryGetValue(lower.ToString(), out var family) ? family : CodeBlockLanguageFamily.Code;
#endif
    }

    /// <summary>
    /// The language name inside a fence info string: "{.python}", "python{1,3}", "python title=x" and
    /// "language-python" all give "python" (not lower-cased).
    /// </summary>
    public static ReadOnlySpan<char> TrimFence(string language)
    {
        var span = language.AsSpan().Trim().TrimStart('{').TrimStart('.');
        var cut = span.IndexOfAny(" \t{},:;");
        if (cut >= 0)
        {
            span = span[..cut];
        }
        if (span.StartsWith("language-", StringComparison.OrdinalIgnoreCase))
        {
            span = span["language-".Length..];
        }
        return span;
    }

    /// <summary>
    /// A diff line is one role: <c>+</c> added, <c>-</c> removed, the file and hunk headers (<c>+++</c>, <c>---</c>,
    /// <c>@@</c>, <c>diff</c>, <c>index</c>) in the punctuation role, context lines plain. Grammars color these by
    /// colors that mean other roles (an added line read as a number), so their tokens are not used.
    /// </summary>
    public static void AppendDiffLine(string code, int lineStart, int lineEnd, List<CodeBlockSyntaxSpan> output)
    {
        if (lineEnd <= lineStart)
        {
            return;
        }
        var line = code.AsSpan(lineStart, lineEnd - lineStart);
        var kind = CodeBlockSyntaxKind.None;
        if (line.StartsWith("+++") || line.StartsWith("---") || line.StartsWith("@@") || line.StartsWith("diff ") ||
            line.StartsWith("index ") || line.StartsWith("\\ "))
        {
            kind = CodeBlockSyntaxKind.Punctuation;
        }
        else if (line[0] == '+')
        {
            kind = CodeBlockSyntaxKind.Inserted;
        }
        else if (line[0] == '-')
        {
            kind = CodeBlockSyntaxKind.Deleted;
        }
        if (kind != CodeBlockSyntaxKind.None)
        {
            Add(output, lineStart, lineEnd - lineStart, kind);
        }
    }

    /// <summary>
    /// Adds [<paramref name="start"/>, <paramref name="end"/>) in <paramref name="kind"/>. Comments, strings, numbers and
    /// properties are kept whole; in other runs Arc's punctuation characters take the punctuation role (grammars leave
    /// operators and brackets in the editor foreground), and plain text is not added.
    /// </summary>
    public static void EmitRun(string code, int start, int end, CodeBlockSyntaxKind kind, List<CodeBlockSyntaxSpan> output)
    {
        if (kind is CodeBlockSyntaxKind.Comment or CodeBlockSyntaxKind.String or CodeBlockSyntaxKind.Number or CodeBlockSyntaxKind.Property)
        {
            Add(output, start, end - start, kind);
            return;
        }
        var runStart = start;
        for (var p = start; p < end; p++)
        {
            if (!IsPunctuation(code, p))
            {
                continue;
            }
            if (p > runStart && kind != CodeBlockSyntaxKind.None)
            {
                Add(output, runStart, p - runStart, kind);
            }
            Add(output, p, 1, CodeBlockSyntaxKind.Punctuation);
            runStart = p + 1;
        }
        if (end > runStart && kind != CodeBlockSyntaxKind.None)
        {
            Add(output, runStart, end - runStart, kind);
        }
    }

    /// <summary>Arc's punctuation characters; a hyphen inside a word (<c>ease-out</c>, <c>my-element</c>) is not one.</summary>
    public static bool IsPunctuation(string code, int index)
    {
        var c = code[index];
        if (PunctuationCharacters.IndexOf(c) < 0)
        {
            return false;
        }
        if (c == '-' && index > 0 && index + 1 < code.Length && char.IsLetterOrDigit(code[index - 1]) && char.IsLetterOrDigit(code[index + 1]))
        {
            return false;
        }
        return true;
    }

    /// <summary>Appends a span, extending the last one when it has the same role and ends where this one starts.</summary>
    public static void Add(List<CodeBlockSyntaxSpan> output, int start, int length, CodeBlockSyntaxKind kind)
    {
        if (output.Count > 0)
        {
            var last = output[^1];
            if (last.Kind == kind && last.Start + last.Length == start)
            {
                output[^1] = last with { Length = last.Length + length };
                return;
            }
        }
        output.Add(new CodeBlockSyntaxSpan(start, length, kind));
    }

    private static FrozenDictionary<string, CodeBlockLanguageFamily> BuildFamilies()
    {
        var families = new Dictionary<string, CodeBlockLanguageFamily>(StringComparer.Ordinal);
        foreach (var name in new[]
                 {
                     "xml", "svg", "xaml", "axaml", "xsd", "xsl", "xslt", "plist", "csproj", "fsproj", "vbproj", "props", "targets",
                     "msbuild", "nuspec", "resx", "rss", "atom", "wsdl", "manifest", "html", "htm", "xhtml", "shtml", "vue", "svelte"
                 })
        {
            families[name] = CodeBlockLanguageFamily.Markup;
        }
        foreach (var name in new[] { "json", "jsonc", "json5", "jsonl", "ndjson", "geojson" })
        {
            families[name] = CodeBlockLanguageFamily.Json;
        }
        foreach (var name in new[] { "yaml", "yml" })
        {
            families[name] = CodeBlockLanguageFamily.Yaml;
        }
        foreach (var name in new[] { "css", "scss", "less" })
        {
            families[name] = CodeBlockLanguageFamily.Css;
        }
        foreach (var name in new[] { "diff", "patch" })
        {
            families[name] = CodeBlockLanguageFamily.Diff;
        }
        return families.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
