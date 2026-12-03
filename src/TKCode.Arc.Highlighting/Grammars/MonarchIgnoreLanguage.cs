using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Standalone.Monarch;
using static TKCode.Arc.Editor.Standalone.Monarch.MonarchBuilder;

namespace TKCode.Arc;

/// <summary>Ignore files (.gitignore, .dockerignore, ...): comments, negated patterns and the glob characters.</summary>
internal static class MonarchIgnoreLanguage
{
    public const string Id = "ignore";

    public static BuiltInLanguage Definition { get; } = new(
        new LanguageExtensionPoint(Id)
        {
            Extensions = [".gitignore", ".dockerignore", ".npmignore", ".eslintignore", ".prettierignore"],
            Aliases = ["Ignore", "ignore", "gitignore"],
        },
        static () => new LanguageConfiguration { Comments = new CommentRule { LineComment = "#" } },
        CreateMonarchLanguage);

    private static MonarchLanguage CreateMonarchLanguage() =>
        new()
        {
            DefaultToken = "",
            TokenPostfix = ".ignore",
            Tokenizer = new MonarchStates
            {
                ["root"] =
                [
                    R("^\\s*#.*$", "comment"),
                    R("^!", "keyword"),
                    R("\\\\.", ""),
                    R("\\*\\*|[*?]", "keyword"),
                    R("\\[[^\\]]*\\]", "keyword"),
                    R("[^*?\\[\\\\]+", ""),
                ],
            },
        };
}
