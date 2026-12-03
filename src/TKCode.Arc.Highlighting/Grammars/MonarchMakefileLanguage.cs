using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Standalone.Monarch;
using static TKCode.Arc.Editor.Standalone.Monarch.MonarchBuilder;

namespace TKCode.Arc;

/// <summary>
/// Makefiles (GNU make), colored as TextMate's grammar does: directives as keywords, targets as functions, <c>$(...)</c>
/// and <c>$@</c> references as strings with make's own functions as functions, and recipe lines (the tab-indented
/// lines under a target) read as shell commands.
/// </summary>
internal static class MonarchMakefileLanguage
{
    public const string Id = "makefile";

    public static BuiltInLanguage Definition { get; } = new(
        new LanguageExtensionPoint(Id)
        {
            Extensions = [".mk", ".mak", ".make"],
            Filenames = ["Makefile", "makefile", "GNUmakefile", "OCamlMakefile"],
            Aliases = ["Makefile", "makefile", "make", "mk"],
        },
        static () => new LanguageConfiguration
        {
            Comments = new CommentRule { LineComment = "#" },
            Brackets = [("(", ")"), ("{", "}")],
        },
        CreateMonarchLanguage);

    private static MonarchLanguage CreateMonarchLanguage() =>
        new()
        {
            DefaultToken = "",
            TokenPostfix = ".makefile",
            Attributes = new MonarchAttributes
            {
                ["functions"] = Words(
                    "subst patsubst strip findstring filter filter-out sort word wordlist words firstword lastword dir " +
                    "notdir suffix basename addsuffix addprefix join wildcard realpath abspath error warning info shell " +
                    "origin flavor foreach if or and call eval file value let intcmp guile"),
                ["shellKeywords"] = Words(
                    "if then else elif fi for while until do done case esac in function return exit set export"),
            },
            Tokenizer = new MonarchStates
            {
                ["root"] =
                [
                    R("^\\t", "", "@recipe"),
                    R("#.*$", "comment"),
                    R("^\\s*(?:-?include|sinclude|ifeq|ifneq|ifdef|ifndef|else|endif|define|endef|export|unexport|override|private|vpath|undefine)(?=\\s|$)", "keyword"),
                    R("^(\\s*)([\\w.\\-/]+)(\\s*)(:::=|::=|:=|[?+!]?=)", Groups("", "variable", "", "delimiter")),
                    R("^([^\\s:#=][^:#=]*?)(\\s*)(::?)(?!=)", Groups("function", "", "delimiter")),
                    Include("@references"),
                    R("[A-Za-z_][\\w\\-]*", ""),
                    R("[^$#A-Za-z_]+", ""),
                ],
                // The tab-indented lines under a target: shell commands, up to the first line that is not one.
                ["recipe"] =
                [
                    R("^(?!\\t)", "", "@pop"),
                    R("^(\\t)([@+\\-]*)", Groups("", "keyword")),
                    R("#.*$", "comment"),
                    Include("@references"),
                    R("\"(?:[^\"\\\\]|\\\\.)*\"?", "string"),
                    R("'[^']*'?", "string"),
                    R("[A-Za-z_][\\w.\\-]*", Cases(
                        ("@shellKeywords", "keyword"),
                        ("@default", ""))),
                    R("[^$#\"'A-Za-z_]+", ""),
                ],
                ["references"] =
                [
                    R("\\$[@<^?*%+|$]", "string"),
                    R("\\$[({]", "string", "@reference"),
                    R("\\$\\w", "string"),
                ],
                // Inside $( ... ) or ${ ... }: a variable name, or one of make's functions and its arguments.
                ["reference"] =
                [
                    R("[)}]", "string", "@pop"),
                    R("[({]", "string", "@reference"),
                    Include("@references"),
                    R("[A-Za-z_][\\w\\-]*", Cases(
                        ("@functions", "function"),
                        ("@default", "string"))),
                    R("[^$(){}A-Za-z_]+", "string"),
                ],
            },
        };
}
