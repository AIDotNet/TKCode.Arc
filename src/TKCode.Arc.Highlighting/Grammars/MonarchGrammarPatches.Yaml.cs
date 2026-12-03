using TKCode.Arc.Editor.Standalone.Monarch;
using static TKCode.Arc.Editor.Standalone.Monarch.MonarchBuilder;

namespace TKCode.Arc;

internal static partial class MonarchGrammarPatches
{
    // YAML: a block scalar (`key: |`) ends at the first line indented less than its content. The Monaco grammar compares
    // the indentation for equality, so a line indented deeper (a "#" in a script, say) leaves the block and is read as
    // a comment. The patch keeps every line that starts with the block's indentation, and the blank lines, as string.
    private static void Yaml(MonarchLanguage language)
    {
        language.Tokenizer["multiStringContinued"] =
        [
            R("^$S2.*$", "string"),
            R("^ *$", "string"),
            R("^.*$", Token("@rematch", next: "@popall")),
        ];
    }
}
