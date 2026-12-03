using TKCode.Arc.Editor.Standalone.Monarch;
using static TKCode.Arc.Editor.Standalone.Monarch.MonarchBuilder;

namespace TKCode.Arc;

internal static partial class MonarchGrammarPatches
{
    // Shell: the Monaco grammar ends a double-quoted string at its first "popall" and treats "$(...)" inside it as a
    // variable, so a nested quote (the "$(dirname "$0")" of a common script line) breaks the coloring of the rest. The
    // patch makes the substitutions and the backticks code again (their states include the root rules), pops one
    // literal at a time, and colors the shebang as a comment, the builtins as functions, and "name() {" as a function.
    private static void Shell(MonarchLanguage language)
    {
        language.Tokenizer["root"] =
        [
            R("@identifiersWithDashes", ""),
            R("(\\s)((?:@startingWithDash)+)", Groups("white", "attribute.name")),
            R("[a-zA-Z_][\\w.-]*(?=\\s*\\(\\s*\\))", "function"),
            R("[a-zA-Z]\\w*", Cases(
                ("@keywords", "keyword"),
                ("@builtins", "function"),
                ("@default", ""))),
            Include("@whitespace"),
            Include("@strings"),
            Include("@parameters"),
            Include("@heredoc"),
            R("[{}\\[\\]()]", "@brackets"),
            R("@symbols", "delimiter"),
            Include("@numbers"),
            R("[,;]", "delimiter"),
        ];

        language.Tokenizer["whitespace"] =
        [
            R("\\s+", "white"),
            R("(^#!.*$)", "comment"),
            R("#.*$", "comment"),
        ];

        language.Tokenizer["strings"] =
        [
            R("'", "string", "@stringBody"),
            R("\"", "string", "@dblStringBody"),
        ];

        language.Tokenizer["stringBody"] =
        [
            R("'", "string", "@pop"),
            R("[^']+", "string"),
        ];

        language.Tokenizer["dblStringBody"] =
        [
            R("\"", "string", "@pop"),
            R("\\$\\(", "variable", "@substitution"),
            R("\\$\\{[^}\"]*\\}", "variable"),
            R("\\$\\w+", "variable"),
            R("\\$[*@#?\\-$!0]", "variable"),
            R("`", "variable", "@backtick"),
            R("\\\\.", "string"),
            R("[^\"\\\\$`]+", "string"),
            R("\\$", "string"),
        ];

        language.Tokenizer["parameters"] =
        [
            R("\\$\\d+", "variable.predefined"),
            R("\\$\\w+", "variable"),
            R("\\$[*@#?\\-$!0_]", "variable"),
            R("\\$'", "string", "@stringBody"),
            R("\\$\"", "string", "@dblStringBody"),
            R("\\$\\(", "variable", "@substitution"),
            R("\\$\\{", "variable", "@parameterBodyCurlyBrace"),
            R("`", "variable", "@backtick"),
        ];

        // Inside $( ... ): code, up to the closing paren.
        language.Tokenizer["substitution"] =
        [
            R("\\)", "variable", "@pop"),
            Include("@root"),
        ];

        language.Tokenizer["backtick"] =
        [
            R("`", "variable", "@pop"),
            Include("@root"),
        ];
    }
}
