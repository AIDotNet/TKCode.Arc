using TKCode.Arc.Editor.Standalone.Monarch;
using static TKCode.Arc.Editor.Standalone.Monarch.MonarchBuilder;

namespace TKCode.Arc;

internal static partial class MonarchGrammarPatches
{
    // Prefixes of the string literals: none or the byte/raw/unicode ones, and the format ones (f-strings, with {expr}).
    private const string PlainPrefix = "(?:[rRbBuU]|[rR][bB]|[bB][rR])?";
    private const string FormatPrefix = "(?:[fF][rR]?|[rR][fF])";

    // Python: the Monaco grammar loses f-strings and triple-quoted strings with interpolations, colors "#" comments only
    // at the start of a line, and gives decorators the tag role. The patch rewrites the string states as one state per
    // kind of literal (quote, triple, format) and keeps the rest of the grammar.
    private static void Python(MonarchLanguage language)
    {
        language.Attributes["builtinTypes"] = MonarchValue.StringArray([
            "int", "float", "complex", "bool", "str", "bytes", "bytearray", "list", "dict", "set", "frozenset", "tuple",
            "object", "range", "memoryview",
        ]);

        language.Tokenizer["root"] =
        [
            Include("@whitespace"),
            Include("@numbers"),
            Include("@strings"),
            R("[,:;]", "delimiter"),
            R("[{}\\[\\]()]", "@brackets"),
            R("@[a-zA-Z_][\\w.]*", "annotation"),
            R("class(?=\\s+[A-Za-z_])", "keyword", "@className"),
            R("def(?=\\s+[A-Za-z_])", "keyword", "@funcName"),
            R("[a-zA-Z_]\\w*", Cases(
                ("@builtinTypes", "type.identifier"),
                ("@keywords", "keyword"),
                ("@default", "identifier"))),
        ];

        language.Tokenizer["whitespace"] =
        [
            R("\\s+", "white"),
            R("#.*$", "comment"),
        ];

        // The opening of each literal: the single-line and the triple-quoted kinds, each with or without the format prefix.
        language.Tokenizer["strings"] =
        [
            R(FormatPrefix + "'''", Token("string", next: "@formatTripleSingle")),
            R(FormatPrefix + "\"\"\"", Token("string", next: "@formatTripleDouble")),
            R(PlainPrefix + "'''", Token("string", next: "@tripleSingle")),
            R(PlainPrefix + "\"\"\"", Token("string", next: "@tripleDouble")),
            R(FormatPrefix + "'", Token("string", next: "@formatSingle")),
            R(FormatPrefix + "\"", Token("string", next: "@formatDouble")),
            R(PlainPrefix + "'", Token("string", next: "@single")),
            R(PlainPrefix + "\"", Token("string", next: "@double")),
        ];

        language.Tokenizer["single"] = StringBody("'", triple: false, format: false);
        language.Tokenizer["double"] = StringBody("\"", triple: false, format: false);
        language.Tokenizer["tripleSingle"] = StringBody("'", triple: true, format: false);
        language.Tokenizer["tripleDouble"] = StringBody("\"", triple: true, format: false);
        language.Tokenizer["formatSingle"] = StringBody("'", triple: false, format: true);
        language.Tokenizer["formatDouble"] = StringBody("\"", triple: false, format: true);
        language.Tokenizer["formatTripleSingle"] = StringBody("'", triple: true, format: true);
        language.Tokenizer["formatTripleDouble"] = StringBody("\"", triple: true, format: true);

        // Inside the braces of an f-string: an expression, up to the closing brace.
        language.Tokenizer["formatExpression"] =
        [
            R("\\}", "delimiter.bracket", "@pop"),
            R("\\s+", ""),
            R("\"[^\"]*\"|'[^']*'", "string"),
            R("\\d[\\w.]*", "number"),
            R("[a-zA-Z_]\\w*", Cases(
                ("@builtinTypes", "type.identifier"),
                ("@keywords", "keyword"),
                ("@default", "identifier"))),
            R("[.,()\\[\\]:!=<>+\\-*/%|&^~]+", "delimiter"),
            R("", "", "@pop"),
        ];

        language.Tokenizer["className"] =
        [
            R("\\s+", ""),
            R("[A-Za-z_]\\w*", "type.identifier", "@pop"),
            R("", "", "@pop"),
        ];

        language.Tokenizer["funcName"] =
        [
            R("\\s+", ""),
            R("[A-Za-z_]\\w*", "function", "@pop"),
            R("", "", "@pop"),
        ];
    }

    /// <summary>
    /// The rules inside a string literal. A single-quoted literal ends at its quote or, unterminated, at the end of the
    /// line; a triple-quoted one runs across lines. A format literal's braces start an expression (formatExpression).
    /// </summary>
    private static IReadOnlyList<MonarchLanguageRule> StringBody(string quote, bool triple, bool format)
    {
        var q = quote;
        var rules = new List<MonarchLanguageRule>();
        var content = format ? $"[^\\\\{q}{{}}]+" : $"[^\\\\{q}]+";
        if (triple)
        {
            rules.Add(R(q + q + q, "string", "@pop"));
            if (format)
            {
                rules.Add(R("\\{\\{|\\}\\}", "string"));
                rules.Add(R("\\{", "delimiter.bracket", "@formatExpression"));
                rules.Add(R("[{}]", "string"));
            }
            rules.Add(R(content, "string"));
            rules.Add(R("\\\\.", "string"));
            rules.Add(R(q, "string"));
            rules.Add(R("\\\\$", "string"));
        }
        else
        {
            if (format)
            {
                rules.Add(R("\\{\\{|\\}\\}", "string"));
                rules.Add(R("\\{", "delimiter.bracket", "@formatExpression"));
                rules.Add(R("[{}]", "string"));
            }
            rules.Add(R(content + "$", "string", "@popall"));
            rules.Add(R(content, "string"));
            rules.Add(R("\\\\.", "string"));
            rules.Add(R(q, "string", "@pop"));
            rules.Add(R("\\\\$", "string"));
        }
        return rules;
    }
}
