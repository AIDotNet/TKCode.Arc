using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Model;
using TKCode.Arc.Editor.Standalone.Monarch;
using static TKCode.Arc.Editor.Standalone.Monarch.MonarchBuilder;

namespace TKCode.Arc;

/// <summary>
/// JSON (with JSONC comments) as a Monarch language. Monaco tokenizes JSON in its JSON language service, not with
/// Monarch, so the editor's built-in languages have none; this one gives keys their own token (<c>string.key</c>).
/// </summary>
internal static class MonarchJsonLanguage
{
    public const string Id = "json";

    public static BuiltInLanguage Definition { get; } = new(
        new LanguageExtensionPoint(Id)
        {
            Extensions = [".json", ".jsonc", ".json5", ".jsonl", ".ndjson", ".geojson"],
            Aliases = ["JSON", "json", "jsonc"],
            Mimetypes = ["application/json"],
        },
        static () => new LanguageConfiguration
        {
            Comments = new CommentRule { LineComment = "//", BlockComment = ("/*", "*/") },
            Brackets = [("{", "}"), ("[", "]")],
        },
        CreateMonarchLanguage);

    // Keys are told from values by where they stand, not by looking ahead for the colon: an object expects a key, the
    // colon switches it to a value, and a comma back to a key. Each string is read once, so a long line (streamed one
    // piece at a time, or with an unterminated string) costs time in proportion to its length.
    private static MonarchLanguage CreateMonarchLanguage() =>
        new()
        {
            DefaultToken = "",
            TokenPostfix = ".json",
            Tokenizer = new MonarchStates
            {
                ["root"] =
                [
                    Include("@values"),
                    R("[:,]", "delimiter"),
                    R("[}\\]]", "delimiter.bracket"),
                ],
                // In an object, before a key.
                ["object"] =
                [
                    Include("@whitespace"),
                    R("\"", "string.key", "@keyString"),
                    R(":", "delimiter", "@member"),
                    R(",", "delimiter"),
                    R("}", "delimiter.bracket", "@pop"),
                    R("[^\\s\"/:,}]+", ""),
                ],
                // In an object, after the colon: the member's value, up to the comma or the closing brace.
                ["member"] =
                [
                    Include("@values"),
                    R(",", "delimiter", "@pop"),
                    R("}", Token("delimiter.bracket", next: "@pop", goBack: 1)),
                    R("\\]", "delimiter.bracket"),
                    R(":", "delimiter"),
                ],
                ["array"] =
                [
                    Include("@values"),
                    R(",", "delimiter"),
                    R("\\]", "delimiter.bracket", "@pop"),
                    R("[}:]", "delimiter"),
                ],
                ["values"] =
                [
                    Include("@whitespace"),
                    R("{", "delimiter.bracket", "@object"),
                    R("\\[", "delimiter.bracket", "@array"),
                    R("\"", "string.value", "@valueString"),
                    R("-?(?:0|[1-9]\\d*)(?:\\.\\d+)?(?:[eE][+\\-]?\\d+)?", "number"),
                    R("(?:true|false|null)\\b", "keyword"),
                ],
                ["whitespace"] =
                [
                    R("[ \\t\\r\\n]+", ""),
                    R("//.*$", "comment"),
                    R("/\\*", "comment", "@comment"),
                ],
                ["keyString"] =
                [
                    R("[^\"\\\\]+", "string.key"),
                    R("\\\\.?", "string.key"),
                    R("\"", "string.key", "@pop"),
                ],
                ["valueString"] =
                [
                    R("[^\"\\\\]+", "string.value"),
                    R("\\\\.?", "string.value"),
                    R("\"", "string.value", "@pop"),
                ],
                ["comment"] =
                [
                    R("[^*/]+", "comment"),
                    R("\\*/", "comment", "@pop"),
                    R("[*/]", "comment"),
                ],
            },
        };
}
