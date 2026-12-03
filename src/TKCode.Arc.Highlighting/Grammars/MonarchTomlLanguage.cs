using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Standalone.Monarch;
using static TKCode.Arc.Editor.Standalone.Monarch.MonarchBuilder;

namespace TKCode.Arc;

/// <summary>
/// TOML: tables as tags (as INI sections), keys (bare, quoted and dotted) as properties, the four kinds of strings,
/// numbers, dates and times, booleans. Inline tables and arrays need no state of their own.
/// </summary>
internal static class MonarchTomlLanguage
{
    public const string Id = "toml";

    private const string Key = "(?:[A-Za-z0-9_\\-]+|\"(?:[^\"\\\\]|\\\\.)*\"|'[^']*')";

    public static BuiltInLanguage Definition { get; } = new(
        new LanguageExtensionPoint(Id)
        {
            Extensions = [".toml"],
            Filenames = ["Cargo.lock", "Pipfile", "poetry.lock", "uv.lock"],
            Aliases = ["TOML", "toml"],
        },
        static () => new LanguageConfiguration
        {
            Comments = new CommentRule { LineComment = "#" },
            Brackets = [("{", "}"), ("[", "]")],
        },
        CreateMonarchLanguage);

    private static MonarchLanguage CreateMonarchLanguage() =>
        new()
        {
            DefaultToken = "",
            TokenPostfix = ".toml",
            Tokenizer = new MonarchStates
            {
                ["root"] =
                [
                    R("\\s+", ""),
                    R("#.*$", "comment"),
                    R("^\\s*\\[\\[[^\\]]*\\]\\]", "metatag"),
                    R("^\\s*\\[[^\\]]*\\]", "metatag"),
                    // A key: followed, maybe through more dotted parts, by "=".
                    R(Key + "(?=\\s*(?:\\.\\s*" + Key + "\\s*)*=)", "key"),
                    R("\"\"\"", "string", "@basicMultiline"),
                    R("'''", "string", "@literalMultiline"),
                    R("\"(?:[^\"\\\\]|\\\\.)*\"?", "string"),
                    R("'[^']*'?", "string"),
                    R("\\d{4}-\\d{2}-\\d{2}(?:[T ]\\d{2}:\\d{2}(?::\\d{2}(?:\\.\\d+)?)?(?:Z|[+\\-]\\d{2}:\\d{2})?)?", "number"),
                    R("\\d{2}:\\d{2}(?::\\d{2}(?:\\.\\d+)?)?", "number"),
                    R("[+\\-]?(?:0x[0-9A-Fa-f_]+|0o[0-7_]+|0b[01_]+|inf|nan)", "number"),
                    R("[+\\-]?\\d[\\d_]*(?:\\.\\d[\\d_]*)?(?:[eE][+\\-]?\\d[\\d_]*)?", "number"),
                    R("(?:true|false)(?![\\w\\-])", "keyword"),
                    R("[{}\\[\\]]", "delimiter.bracket"),
                    R("[=,.]", "delimiter"),
                    R("[A-Za-z_][\\w\\-]*", ""),
                ],
                ["basicMultiline"] =
                [
                    R("\"\"\"", "string", "@pop"),
                    R("[^\"\\\\]+", "string"),
                    R("\\\\.", "string"),
                    R("\\\\$", "string"),
                    R("\"", "string"),
                ],
                ["literalMultiline"] =
                [
                    R("'''", "string", "@pop"),
                    R("[^']+", "string"),
                    R("'", "string"),
                ],
            },
        };
}
