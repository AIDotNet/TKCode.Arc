using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Standalone.Monarch;
using static TKCode.Arc.Editor.Standalone.Monarch.MonarchBuilder;

namespace TKCode.Arc;

/// <summary>
/// Typst: markup (headings and list markers as keywords, labels and references as tags, raw text and math as strings)
/// and the code it embeds after <c>#</c> (keywords, calls, named arguments as properties, numbers with units), with
/// content blocks (<c>[...]</c>) and code blocks (<c>{...}</c>) nested to any depth.
/// </summary>
internal static class MonarchTypstLanguage
{
    public const string Id = "typst";

    public static BuiltInLanguage Definition { get; } = new(
        new LanguageExtensionPoint(Id)
        {
            Extensions = [".typ"],
            Aliases = ["Typst", "typst", "typ"],
        },
        static () => new LanguageConfiguration
        {
            Comments = new CommentRule { LineComment = "//", BlockComment = ("/*", "*/") },
            Brackets = [("{", "}"), ("[", "]"), ("(", ")")],
        },
        CreateMonarchLanguage);

    private static MonarchLanguage CreateMonarchLanguage() =>
        new()
        {
            DefaultToken = "",
            TokenPostfix = ".typst",
            Attributes = new MonarchAttributes
            {
                ["keywords"] = Words(
                    "let set show if else for in while return import include as none auto true false break continue " +
                    "context and or not"),
            },
            Tokenizer = new MonarchStates
            {
                ["root"] =
                [
                    Include("@markup"),
                ],
                ["markup"] =
                [
                    R("(?:https?|ftp)://[^\\s\\])>]+", "string"),
                    Include("@comments"),
                    R("^\\s*=+\\s.*$", "keyword"),
                    R("^\\s*(?:[\\-+]|\\d+\\.)(?=\\s)", "keyword"),
                    R("^\\s*/\\s[^:]*:", "attribute.name"),
                    R("```", "string", "@rawBlock"),
                    R("`[^`]*`", "string"),
                    R("\\$", "string", "@math"),
                    R("#(?:let|set|show|import|include|if|for|while|return|context|break|continue)\\b", "keyword", "@codeLine"),
                    R("#[A-Za-z_][\\w\\-]*(?=[(\\[])", "function", "@codeCall"),
                    R("#[A-Za-z_][\\w\\-]*", "identifier", "@codeCall"),
                    R("#\\{", "delimiter.curly", "@codeBlock"),
                    R("<[\\w:.\\-]+>", "tag"),
                    R("@[\\w:.\\-]+", "tag"),
                    R("\\\\.", ""),
                    R("\\[", "", "@content"),
                    R("[^#$`/<@\\\\\\[\\]=\\-+h]+", ""),
                    R(".", ""),
                ],
                // A content block: markup up to the matching "]".
                ["content"] =
                [
                    R("\\]", "delimiter.bracket", "@pop"),
                    Include("@markup"),
                ],
                // After #let, #set, #show, #import, ...: code to the end of the line.
                ["codeLine"] =
                [
                    R("^", "", "@pop"),
                    Include("@code"),
                ],
                // After #name: its fields, call arguments and trailing content blocks, then back to markup.
                ["codeCall"] =
                [
                    R("\\.[A-Za-z_][\\w\\-]*", "identifier"),
                    R("\\(", "delimiter.parenthesis", "@arguments"),
                    R("\\[", "delimiter.bracket", "@content"),
                    R("", "", "@pop"),
                ],
                ["arguments"] =
                [
                    R("\\)", "delimiter.parenthesis", "@pop"),
                    Include("@code"),
                ],
                ["codeBlock"] =
                [
                    R("\\}", "delimiter.curly", "@pop"),
                    Include("@code"),
                ],
                ["code"] =
                [
                    Include("@comments"),
                    R("\\s+", ""),
                    R("\"(?:[^\"\\\\]|\\\\.)*\"", "string"),
                    R("\\d+(?:\\.\\d+)?(?:e[+\\-]?\\d+)?(?:pt|mm|cm|in|em|fr|deg|rad|%)?", "number"),
                    R("[A-Za-z_][\\w\\-]*(?=\\s*:(?!:))", Cases(
                        ("@keywords", "keyword"),
                        ("@default", "attribute.name"))),
                    R("[A-Za-z_][\\w\\-]*", Cases(
                        ("@keywords", "keyword"),
                        ("@default", "identifier"))),
                    R("\\(", "delimiter.parenthesis", "@arguments"),
                    R("\\[", "delimiter.bracket", "@content"),
                    R("\\{", "delimiter.curly", "@codeBlock"),
                    R("\\$", "string", "@math"),
                    R("<[\\w:.\\-]+>", "tag"),
                    R("[=><!+\\-*/.,:;|&]+", "delimiter"),
                ],
                ["comments"] =
                [
                    R("//.*$", "comment"),
                    R("/\\*", "comment", "@blockComment"),
                ],
                ["blockComment"] =
                [
                    R("[^*/]+", "comment"),
                    R("\\*/", "comment", "@pop"),
                    R("[*/]", "comment"),
                ],
                ["math"] =
                [
                    R("\\$", "string", "@pop"),
                    R("\\\\.", "string"),
                    R("[^$\\\\]+", "string"),
                ],
                ["rawBlock"] =
                [
                    R("```", "string", "@pop"),
                    R("[^`]+", "string"),
                    R("`", "string"),
                ],
            },
        };
}
