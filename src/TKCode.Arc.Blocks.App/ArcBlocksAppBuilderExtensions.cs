using TKCode.Arc.Generated.TKCodeArcBlocksApp;

namespace TKCode.Arc;

public static class ArcBlocksAppBuilderExtensions
{
    private const string PackageId = "TKCode.Arc.Blocks.App";

    /// <summary>Enables all blocks in <c>TKCode.Arc.Blocks.App</c>.</summary>
    public static ArcBuilder UseArcBlocksApp(this ArcBuilder builder)
        => builder.UsePackage(ArcGeneratedAssets.PackageId, static package => ArcGeneratedAssets.AddTo(package
            .DependsOn(static b => b.UseArcControls().UseArcBlocksCore().UseArcMarkdown())));

    /// <summary>Enables only the blocks selected in <paramref name="configure"/> from <c>TKCode.Arc.Blocks.App</c> without rooting unused blocks, tokens or compiled themes.</summary>
    public static ArcBuilder UseArcBlocksApp(this ArcBuilder builder, Action<ArcBlocksAppBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);
        return builder.ConfigurePackage(PackageId, package =>
        {
            package.DependsOn(static b => b.UseArcBlocksCore());
            configure(new ArcBlocksAppBuilder(package));
        });
    }
}

/// <summary>Trim-safe selective registration builder for <c>TKCode.Arc.Blocks.App</c>; component and category methods are source-generated.</summary>
[ArcComponentRegistry("UseArcBlocksApp", AllDependencies = new[] { "UseArcControls", "UseArcMarkdown" })]
public sealed partial class ArcBlocksAppBuilder
{
    private readonly ArcPackageBuilder _package;
    private readonly HashSet<string> _registered = new(StringComparer.Ordinal);
    private bool _all;

    internal ArcBlocksAppBuilder(ArcPackageBuilder package)
    {
        _package = package;
    }
}
