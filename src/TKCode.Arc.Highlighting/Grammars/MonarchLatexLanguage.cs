using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Standalone.Monarch;
using static TKCode.Arc.Editor.Standalone.Monarch.MonarchBuilder;

namespace TKCode.Arc;

/// <summary>
/// LaTeX and TeX: comments, control words as functions (preamble, definitions, conditionals and cross-references as
/// keywords), the class and package names of <c>\documentclass</c> and <c>\usepackage</c> and environment names as
/// types, math (<c>$...$</c>, <c>$$...$$</c>, <c>\(...\)</c>, <c>\[...\]</c>) as strings with its commands as functions, and
/// verbatim environments left as they are.
/// </summary>
internal static class MonarchLatexLanguage
{
    public const string Id = "latex";

    public static BuiltInLanguage Definition { get; } = new(
        new LanguageExtensionPoint(Id)
        {
            Extensions = [".tex", ".ltx", ".sty", ".cls", ".dtx", ".ins", ".bbx", ".cbx", ".ctx"],
            Aliases = ["LaTeX", "latex", "tex", "TeX"],
        },
        static () => new LanguageConfiguration
        {
            Comments = new CommentRule { LineComment = "%" },
            Brackets = [("{", "}"), ("[", "]")],
        },
        CreateMonarchLanguage);

    private static MonarchLanguage CreateMonarchLanguage() =>
        new()
        {
            DefaultToken = "",
            TokenPostfix = ".latex",
            Attributes = new MonarchAttributes
            {
                ["keywords"] = Words(
                    "\\newcommand \\renewcommand \\providecommand \\DeclareRobustCommand \\newenvironment " +
                    "\\renewenvironment \\def \\edef \\gdef \\xdef \\let \\if \\ifx \\ifnum \\ifdim \\ifcase \\else \\fi " +
                    "\\or \\newif \\makeatletter \\makeatother \\documentclass \\usepackage \\RequirePackage " +
                    "\\ProvidesPackage \\ProvidesClass \\input \\include \\includeonly \\label \\ref \\eqref " +
                    "\\pageref \\autoref \\cref \\cite \\citep \\citet \\nocite"),
            },
            Tokenizer = new MonarchStates
            {
                ["root"] =
                [
                    R("%.*$", "comment"),
                    R("(\\\\begin)(\\s*)(\\{)(verbatim|Verbatim|lstlisting|minted|comment)(\\})", Groups(
                        "function", "", "delimiter.curly", "type", Token("delimiter.curly", next: "@verbatim.$4"))),
                    R("(\\\\(?:begin|end))(\\s*)(\\{)([^}]*)(\\})", Groups("function", "", "delimiter.curly", "type", "delimiter.curly")),
                    R("(\\\\(?:documentclass|usepackage|RequirePackage))(\\s*)(\\[[^\\]]*\\])?(\\s*)(\\{)([^}]*)(\\})", Groups(
                        "keyword", "", "", "", "delimiter.curly", "type", "delimiter.curly")),
                    R("\\\\[A-Za-z@]+\\*?", Cases(
                        ("@keywords", "keyword"),
                        ("@default", "function"))),
                    R("\\\\\\[", "string", "@displayMathBracket"),
                    R("\\\\\\(", "string", "@inlineMathParen"),
                    R("\\\\.", "keyword"),
                    R("\\$\\$", "string", "@displayMath"),
                    R("\\$", "string", "@inlineMath"),
                    R("[{}\\[\\]]", "delimiter.bracket"),
                    R("[&~^_]", "delimiter"),
                    R("[^\\\\%${}\\[\\]&~^_]+", ""),
                ],
                ["inlineMath"] =
                [
                    R("\\$", "string", "@pop"),
                    Include("@math"),
                    R("[^$\\\\%]+", "string"),
                ],
                ["displayMath"] =
                [
                    R("\\$\\$", "string", "@pop"),
                    Include("@math"),
                    R("[^$\\\\%]+", "string"),
                    R("\\$", "string"),
                ],
                ["displayMathBracket"] =
                [
                    R("\\\\\\]", "string", "@pop"),
                    Include("@math"),
                    R("[^\\\\%]+", "string"),
                ],
                ["inlineMathParen"] =
                [
                    R("\\\\\\)", "string", "@pop"),
                    Include("@math"),
                    R("[^\\\\%]+", "string"),
                ],
                ["math"] =
                [
                    R("%.*$", "comment"),
                    R("\\\\[A-Za-z]+", "function"),
                    R("\\\\.", "string"),
                ],
                // The text of a verbatim environment, up to its \end (the environment's name is in the state).
                ["verbatim"] =
                [
                    R("\\\\end\\s*\\{$S2\\}", Token("@rematch", next: "@pop")),
                    R("[^\\\\]+", ""),
                    R("\\\\", ""),
                ],
            },
        };
}
