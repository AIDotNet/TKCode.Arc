using TKCode.Arc.Generated.TKCodeArcBlocksCore;

namespace TKCode.Arc;

public static class ArcBlocksCoreBuilderExtensions
{
    /// <summary>Enables the shared building blocks of <c>TKCode.Arc.Blocks.Core</c>. Depends on <see cref="ArcCoreBuilderExtensions.UseArcCore"/>.</summary>
    public static ArcBuilder UseArcBlocksCore(this ArcBuilder builder)
        => builder.UsePackage(ArcGeneratedAssets.PackageId, static package => ArcGeneratedAssets.AddTo(package
            .DependsOn(static b => b.UseArcCore())));
}
