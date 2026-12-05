using TKCode.Arc.Generated.TKCodeArcRichTextEditor;

namespace TKCode.Arc;

public static class ArcRichTextEditorBuilderExtensions
{
    private const string PackageId = "TKCode.Arc.RichTextEditor";

    /// <summary>
    /// Enables the Arc <see cref="RichTextEditor"/> and its built-in localization in en-US, zh-CN and zh-TW.
    /// Depends on <see cref="ArcBuilderExtensions.UseArcControls(ArcBuilder)"/>. Code blocks inside the editor are syntax-highlighted
    /// when the app also calls <c>UseArcHighlighting()</c>.
    /// </summary>
    public static ArcBuilder UseArcRichTextEditor(this ArcBuilder builder)
        => builder.UsePackage(ArcGeneratedAssets.PackageId, static package => ArcGeneratedAssets.AddTo(package
            .DependsOn(static b => b.UseArcControls())));

    /// <summary>
    /// Enables selected components from <c>TKCode.Arc.RichTextEditor</c> in a trim-safe and NativeAOT-friendly manner.
    /// Depends on <see cref="ArcBuilderExtensions.UseArcControls(ArcBuilder)"/>.
    /// </summary>
    public static ArcBuilder UseArcRichTextEditor(this ArcBuilder builder, Action<ArcRichTextEditorBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);
        return builder.ConfigurePackage(PackageId, package =>
        {
            package.DependsOn(static b => b.UseArcCore());
            configure(new ArcRichTextEditorBuilder(package));
        });
    }
}

/// <summary>
/// Trim-safe selective registration builder for <c>TKCode.Arc.RichTextEditor</c>; component methods are source-generated.
/// </summary>
[ArcComponentRegistry("UseArcRichTextEditor", AllDependencies = new[] { "UseArcControls" })]
public sealed partial class ArcRichTextEditorBuilder
{
    private readonly ArcPackageBuilder _package;
    private readonly HashSet<string> _registered = new(StringComparer.Ordinal);
    private bool _all;

    internal ArcRichTextEditorBuilder(ArcPackageBuilder package)
    {
        _package = package;
    }
}
