using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Languages.BuiltIn;

namespace TKCode.Arc;

/// <summary>
/// The languages the highlighter registers: the code editor's built-in Monarch languages (with the patches of
/// <see cref="MonarchGrammarPatches"/>), and the ones Monaco has no grammar for, defined in this package.
/// </summary>
internal static class MonarchLanguages
{
    public static IReadOnlyList<BuiltInLanguage> All { get; } = Build();

    private static BuiltInLanguage[] Build()
    {
        var languages = BuiltInLanguages.All.Select(static language => MonarchGrammarPatches.Apply(language)).ToList();
        languages.AddRange(
        [
            MonarchJsonLanguage.Definition,
            MonarchGrammarPatches.TypeScriptReact,
            MonarchGrammarPatches.JavaScriptReact,
            MonarchGrammarPatches.Groovy,
            MonarchGrammarPatches.Hlsl,
            MonarchShaderLabLanguage.Definition,
            MonarchMakefileLanguage.Definition,
            MonarchTomlLanguage.Definition,
            MonarchIgnoreLanguage.Definition,
            MonarchLogLanguage.Definition,
            MonarchLatexLanguage.Definition,
            MonarchBibtexLanguage.Definition,
            MonarchAsciidocLanguage.Definition,
            MonarchTypstLanguage.Definition,
            MonarchAsmLanguage.Definition,
        ]);
        return [.. languages];
    }
}
