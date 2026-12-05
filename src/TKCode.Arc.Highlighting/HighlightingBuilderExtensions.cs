namespace TKCode.Arc;

public static class ArcHighlightingBuilderExtensions
{
    /// <summary>The package id of TKCode.Arc.Highlighting.</summary>
    internal const string PackageId = "TKCode.Arc.Highlighting";

    /// <summary>
    /// Enables syntax highlighting: <see cref="CodeBlock"/>, the rich text editor's code blocks and the fenced code of
    /// TKCode.Arc.Markdown are tokenized by the code editor's Monarch tokenizers (TKCode.Arc.Editor, the ones
    /// <c>CodeEditor</c> uses, pure .NET) and painted in Arc's role palette. Besides Monaco's languages it knows JSX and
    /// TSX, JSON, TOML, Makefile, LaTeX, BibTeX, Groovy, HLSL, ShaderLab, x86 assembly, AsciiDoc, Typst, ignore files and
    /// logs. Without it code shows as plain text. Depends on <see cref="ArcBuilderExtensions.UseArcControls(ArcBuilder)"/>.
    /// </summary>
    public static ArcBuilder UseArcHighlighting(this ArcBuilder builder)
        => builder.UsePackage(PackageId, static package =>
        {
            package.DependsOn(static b => b.UseArcControls());
            // A process-wide service with no Avalonia state, so it is installed while the package is declared: code
            // blocks built before the application starts already highlight.
            CodeBlockHighlighter.Provider = MonarchCodeHighlighter.Shared;
        });
}
