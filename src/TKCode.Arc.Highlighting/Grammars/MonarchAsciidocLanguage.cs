using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Standalone.Monarch;
using static TKCode.Arc.Editor.Standalone.Monarch.MonarchBuilder;

namespace TKCode.Arc;

/// <summary>
/// AsciiDoc: titles, block titles, list markers and block macros as keywords (as Markdown's headings), attribute lists
/// as tags, document attributes and definition terms as properties, comments, and listing, literal and passthrough
/// blocks, links and monospace text as strings.
/// </summary>
internal static class MonarchAsciidocLanguage
{
    public const string Id = "asciidoc";

    public static BuiltInLanguage Definition { get; } = new(
        new LanguageExtensionPoint(Id)
        {
            Extensions = [".adoc", ".asciidoc", ".asc", ".ad"],
            Aliases = ["AsciiDoc", "asciidoc", "adoc"],
        },
        static () => new LanguageConfiguration
        {
            Comments = new CommentRule { LineComment = "//" },
            Brackets = [("[", "]")],
        },
        CreateMonarchLanguage);

    private static MonarchLanguage CreateMonarchLanguage() =>
        new()
        {
            DefaultToken = "",
            TokenPostfix = ".asciidoc",
            Tokenizer = new MonarchStates
            {
                ["root"] =
                [
                    R("^/{4,}\\s*$", "comment", "@blockComment"),
                    R("^//(?!/).*$", "comment"),
                    R("^(-{4,})\\s*$", Token("keyword", next: "@delimited.$1")),
                    R("^(\\.{4,})\\s*$", Token("keyword", next: "@delimited.$1")),
                    R("^(\\+{4,})\\s*$", Token("keyword", next: "@delimited.$1")),
                    R("^`{3}.*$", "keyword", "@fenced"),
                    R("^[=#]{1,6}\\s.*$", "keyword"),
                    R("^\\.(?=[^\\s.]).*$", "keyword"),
                    R("^\\[[^\\]]*\\]\\s*$", "tag"),
                    R("^(:!?)([\\w\\-]+)(!?:)(.*)$", Groups("delimiter", "attribute.name", "delimiter", "")),
                    R("^\\s*(?:[*.\\-]+|\\d+\\.)(?=\\s)", "keyword"),
                    R("^(?:image|include|video|audio|toc|ifdef|ifndef|ifeval|endif)::", "keyword"),
                    R("^(.*?)(:{2,4}|;;)(?=\\s|$)", Groups("attribute.name", "delimiter")),
                    Include("@inline"),
                ],
                ["inline"] =
                [
                    R("(?:https?|ftp|mailto|irc|file):[^\\s\\[]+", "string"),
                    R("`[^`]+`", "string"),
                    R("<<[^>]*>>", "tag"),
                    R("\\{[\\w\\-]+\\}", "attribute.name"),
                    R("[A-Za-z]+:[^\\s\\[]*(?=\\[)", "keyword"),
                    R("[^`<{:hfmiA-Za-z]+", ""),
                    R("[A-Za-z]+", ""),
                ],
                // A listing (----), literal (....) or passthrough (++++) block, closed by the same delimiter.
                ["delimited"] =
                [
                    R("^([\\-.+]{4,})\\s*$", Cases(
                        ("$1==$S2", Token("keyword", next: "@pop")),
                        ("@default", "string"))),
                    R(".+", "string"),
                ],
                ["fenced"] =
                [
                    R("^`{3}\\s*$", "keyword", "@pop"),
                    R(".+", "string"),
                ],
                ["blockComment"] =
                [
                    R("^/{4,}\\s*$", "comment", "@pop"),
                    R(".+", "comment"),
                ],
            },
        };
}
