using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Standalone.Monarch;
using static TKCode.Arc.Editor.Standalone.Monarch.MonarchBuilder;

namespace TKCode.Arc;

/// <summary>
/// Changes to the editor's Monaco grammars for Markdown code blocks, where the Monaco grammar gives a worse result than
/// TextMate. Each patch works on a fresh copy of the grammar that the editor builds, so the editor's generated grammars
/// stay as Monaco ships them.
/// </summary>
internal static partial class MonarchGrammarPatches
{
    /// <summary>The language as the highlighter registers it: patched when a patch exists for it, otherwise unchanged.</summary>
    public static BuiltInLanguage Apply(BuiltInLanguage language) => language.Id switch
    {
        "csharp" => Patch(language, CSharp),
        "python" => Patch(language, Python),
        "shell" => Patch(language, Shell),
        "yaml" => Patch(language, Yaml),
        "typescript" => Patch(language, TypeScript),
        _ => language,
    };

    /// <summary>A new language whose grammar is a patched copy of <paramref name="baseLanguage"/>'s.</summary>
    internal static BuiltInLanguage Derive(BuiltInLanguage baseLanguage, LanguageExtensionPoint registration, Action<MonarchLanguage> patch) =>
        new(registration, baseLanguage.CreateConfiguration, () =>
        {
            var monarch = baseLanguage.CreateMonarchLanguage();
            patch(monarch);
            return monarch;
        });

    private static BuiltInLanguage Patch(BuiltInLanguage language, Action<MonarchLanguage> patch) =>
        new(language.Registration, language.CreateConfiguration, () =>
        {
            var monarch = language.CreateMonarchLanguage();
            patch(monarch);
            return monarch;
        });

    // C#: names of types are Type, not plain identifiers. Monaco's root rule only knows keywords and identifiers, so
    // the patch gives a capitalized name the type role, and the words that introduce a type (class, new, is, typeof)
    // hand the next name to a state that marks it. Lower-case names are unchanged.
    private static void CSharp(MonarchLanguage language)
    {
        language.Attributes["contextualKeywords"] = MonarchValue.StringArray([
            "init", "required", "nint", "nuint", "unmanaged", "notnull", "scoped", "with",
        ]);

        var identifier = R("\\@?[a-zA-Z_]\\w*", Cases(
            ("@namespaceFollows", Token("keyword.$0", next: "@namespace")),
            ("@keywords", Token("keyword.$0", next: "@qualified")),
            ("@contextualKeywords", Token("keyword.$0", next: "@qualified")),
            ("@default", Token("identifier", next: "@qualified"))));

        var rules = new List<MonarchLanguageRule>
        {
            R("(?:class|struct|interface|enum|record)(?=\\s+[A-Za-z_@])", "keyword", "@typeName"),
            R("(?:new|is|as)(?=\\s+[A-Za-z_@])", "keyword", "@typeName"),
            R("(?:typeof|default|sizeof)\\s*\\(", "keyword", "@typeArgument"),
            // A capitalized name that is declared or assigned (`Code =`), or called (`Run(`), is a member, not a type.
            R("\\@?[A-Z]\\w*(?=\\s*(?:=(?![=>])|;|\\())", "identifier", "@qualified"),
            // A capitalized name is a type where a type is written: generic or nullable, a static member's owner (`Foo.`),
            // or the type of a declaration (`Foo name`). As an argument (`SetValue(FooProperty, ...)`) it is plain.
            R("\\@?[A-Z]\\w*(?=\\s*[<?\\[.]|\\s*$|\\s+@?[a-zA-Z_])", "type.identifier", "@qualified"),
            identifier,
        };
        var root = language.Tokenizer["root"];
        rules.AddRange(root.Skip(1));
        language.Tokenizer["root"] = rules;

        // The name after a declaring or type-introducing word: one name, then back to the code.
        language.Tokenizer["typeName"] =
        [
            Include("@whitespace"),
            R("(?!(?:null|true|false|not)\\b)\\@?[A-Za-z_]\\w*", "type.identifier", "@pop"),
            R("", "", "@pop"),
        ];

        // The argument of typeof(...), default(...) and sizeof(...): names, generic arguments, then the closing paren.
        language.Tokenizer["typeArgument"] =
        [
            R("\\s+", ""),
            R("\\)", "delimiter.parenthesis", "@pop"),
            R("[A-Za-z_]\\w*", Cases(
                ("@keywords", "keyword"),
                ("@default", "type.identifier"))),
            R("[.<>,\\[\\]?]", "delimiter"),
            R("", "", "@pop"),
        ];
    }
}
