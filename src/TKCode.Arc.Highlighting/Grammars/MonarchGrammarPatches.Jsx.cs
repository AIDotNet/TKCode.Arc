using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Languages.BuiltIn;
using TKCode.Arc.Editor.Standalone.Monarch;
using static TKCode.Arc.Editor.Standalone.Monarch.MonarchBuilder;

namespace TKCode.Arc;

internal static partial class MonarchGrammarPatches
{
    /// <summary>TypeScript with JSX elements (<c>tsx</c>): Monaco's TypeScript grammar plus the JSX states.</summary>
    public static BuiltInLanguage TypeScriptReact { get; } = Derive(
        TypescriptLanguage.Definition,
        new LanguageExtensionPoint("typescriptreact")
        {
            Extensions = [".tsx"],
            Aliases = ["TypeScript JSX", "typescriptreact", "tsx"],
            Mimetypes = ["text/typescript-jsx"],
        },
        static language =>
        {
            TypeScript(language);
            Jsx(language);
        });

    /// <summary>JavaScript with JSX elements (<c>jsx</c>): Monaco's JavaScript grammar plus the JSX states.</summary>
    public static BuiltInLanguage JavaScriptReact { get; } = Derive(
        JavascriptLanguage.Definition,
        new LanguageExtensionPoint("javascriptreact")
        {
            Extensions = [".jsx"],
            Aliases = ["JavaScript JSX", "javascriptreact", "jsx"],
            Mimetypes = ["text/javascript-jsx"],
        },
        Jsx);

    // JSX: an element starts where "<" is followed by a name or by ">" (a fragment) and is not glued to a name before
    // it, which opens type arguments instead (useState<string>(...)). Inside an element: the tag name (a component,
    // capitalized, is a type, as TextMate's support.class.component), its attributes, then the children up to the
    // closing tag; "{...}" goes back to code, which can hold elements again.
    private static void Jsx(MonarchLanguage language)
    {
        var common = language.Tokenizer["common"];
        var rules = new List<MonarchLanguageRule>(common.Count + 3)
        {
            R("(#?[a-z_$][\\w$]*)(<)", Groups(
                Cases(("@keywords", "keyword"), ("@default", "identifier")),
                "delimiter.angle")),
            R("([A-Z][\\w$]*)(<)", Groups("type.identifier", "delimiter.angle")),
            R("<(?=[A-Za-z_$>])", "delimiter.tag", "@jsxOpen"),
        };
        rules.AddRange(common);
        language.Tokenizer["common"] = rules;

        language.Tokenizer["jsxOpen"] =
        [
            R(">", Token("delimiter.tag", switchTo: "@jsxChildren")),
            R("[A-Za-z_$][\\w$.:\\-]*", Cases(
                ("~[A-Z].*", Token("type.identifier", switchTo: "@jsxAttributes")),
                ("@default", Token("tag", switchTo: "@jsxAttributes")))),
            R("", "", "@pop"),
        ];

        language.Tokenizer["jsxAttributes"] =
        [
            Include("@whitespace"),
            R("\\{", "delimiter.bracket", "@jsxExpression"),
            R("[A-Za-z_$][\\w$:\\-]*", "attribute.name"),
            R("=", "delimiter"),
            R("\"[^\"]*\"|'[^']*'", "attribute.value"),
            R("/>", "delimiter.tag", "@pop"),
            R(">", Token("delimiter.tag", switchTo: "@jsxChildren")),
            R("", "", "@pop"),
        ];

        language.Tokenizer["jsxChildren"] =
        [
            R("[^<{]+", ""),
            R("\\{", "delimiter.bracket", "@jsxExpression"),
            R("(<\\/)(\\s*)([A-Za-z_$][\\w$.:\\-]*)?(\\s*)(>)", Groups(
                "delimiter.tag",
                "",
                Cases(("~[A-Z].*", "type.identifier"), ("@default", "tag")),
                "",
                Token("delimiter.tag", next: "@pop"))),
            R("<(?=[A-Za-z_$>])", "delimiter.tag", "@jsxOpen"),
            R("<", ""),
        ];

        language.Tokenizer["jsxExpression"] =
        [
            R("\\}", "delimiter.bracket", "@pop"),
            R("\\{", "delimiter.bracket", "@jsxExpression"),
            Include("common"),
        ];
    }
}
