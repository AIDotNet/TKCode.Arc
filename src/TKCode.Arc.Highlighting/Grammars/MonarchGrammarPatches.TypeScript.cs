using TKCode.Arc.Editor.Standalone.Monarch;
using static TKCode.Arc.Editor.Standalone.Monarch.MonarchBuilder;

namespace TKCode.Arc;

internal static partial class MonarchGrammarPatches
{
    // TypeScript: the Monaco grammar lists the primitive types (string, number, boolean, ...) as keywords, where a
    // type annotation (`name: string`) reads as a type, as in TextMate. The patch gives them the type role wherever
    // they are a whole word. JSX stays out of this grammar: the highlighter gives tsx and jsx to TextMate.
    private static void TypeScript(MonarchLanguage language)
    {
        var common = language.Tokenizer["common"];
        var rules = new List<MonarchLanguageRule>(common.Count + 1)
        {
            R("(?:string|number|boolean|bigint|symbol|any|unknown|never|void|object)(?![\\w$])", "type.identifier"),
        };
        rules.AddRange(common);
        language.Tokenizer["common"] = rules;
    }
}
