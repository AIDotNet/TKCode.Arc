using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Standalone.Monarch;
using static TKCode.Arc.Editor.Standalone.Monarch.MonarchBuilder;

namespace TKCode.Arc;

/// <summary>
/// BibTeX: entry types (<c>@article</c>) as keywords, citation keys as types, field names as properties, field values
/// (braced or quoted) as strings; the text outside entries, which BibTeX ignores, as comments.
/// </summary>
internal static class MonarchBibtexLanguage
{
    public const string Id = "bibtex";

    public static BuiltInLanguage Definition { get; } = new(
        new LanguageExtensionPoint(Id)
        {
            Extensions = [".bib"],
            Aliases = ["BibTeX", "bibtex", "bib"],
        },
        static () => new LanguageConfiguration
        {
            Comments = new CommentRule { LineComment = "%" },
            Brackets = [("{", "}"), ("(", ")")],
        },
        CreateMonarchLanguage);

    private static MonarchLanguage CreateMonarchLanguage() =>
        new()
        {
            DefaultToken = "",
            TokenPostfix = ".bibtex",
            Tokenizer = new MonarchStates
            {
                ["root"] =
                [
                    R("%.*$", "comment"),
                    R("(@)([A-Za-z]+)(\\s*)([{(])", Groups("keyword", "keyword", "", Token("delimiter.curly", next: "@entryKey"))),
                    R("[^@%]+", "comment"),
                    R("@", "comment"),
                ],
                // Right after "@type{": the citation key (none for @string and @preamble), then the fields.
                ["entryKey"] =
                [
                    R("\\s+", ""),
                    R("[^,\\s{}()=\"#%]+(?=\\s*,)", Token("type", switchTo: "@entry")),
                    R("", Token("", switchTo: "@entry")),
                ],
                ["entry"] =
                [
                    R("\\s+", ""),
                    R("%.*$", "comment"),
                    R("([A-Za-z][\\w\\-:.]*)(\\s*)(=)", Groups("attribute.name", "", "delimiter")),
                    R("\\{", "string", "@braced"),
                    R("\"", "string", "@quoted"),
                    R("\\d+", "number"),
                    R("[A-Za-z][\\w\\-:.]*", "variable"),
                    R("[,#]", "delimiter"),
                    R("[})]", "delimiter.curly", "@pop"),
                ],
                ["braced"] =
                [
                    R("\\{", "string", "@braced"),
                    R("\\}", "string", "@pop"),
                    R("[^{}]+", "string"),
                ],
                ["quoted"] =
                [
                    R("\\{", "string", "@braced"),
                    R("\"", "string", "@pop"),
                    R("[^\"{]+", "string"),
                ],
            },
        };
}
