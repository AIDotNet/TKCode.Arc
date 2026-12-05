using TKCode.Arc.Generated.TKCodeArcBlocksScreens;

namespace TKCode.Arc;

public static class ArcBlocksScreensBuilderExtensions
{
    private const string PackageId = "TKCode.Arc.Blocks.Screens";

    /// <summary>Enables all blocks in <c>TKCode.Arc.Blocks.Screens</c>.</summary>
    public static ArcBuilder UseArcBlocksScreens(this ArcBuilder builder)
        => builder.UsePackage(ArcGeneratedAssets.PackageId, static package => ArcGeneratedAssets.AddTo(package
            .DependsOn(static b => b.UseArcControls().UseArcBlocksCore().UseArcMarkdown())));

    /// <summary>Enables only the blocks selected in <paramref name="configure"/> from <c>TKCode.Arc.Blocks.Screens</c> without rooting unused blocks, tokens or compiled themes.</summary>
    public static ArcBuilder UseArcBlocksScreens(this ArcBuilder builder, Action<ArcBlocksScreensBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);
        return builder.ConfigurePackage(PackageId, package =>
        {
            package.DependsOn(static b => b.UseArcBlocksCore());
            configure(new ArcBlocksScreensBuilder(package));
        });
    }
}

/// <summary>Trim-safe selective registration builder for <c>TKCode.Arc.Blocks.Screens</c>; component and category methods are source-generated.</summary>
[ArcComponentRegistry("UseArcBlocksScreens", AllDependencies = new[] { "UseArcControls", "UseArcMarkdown" })]
public sealed partial class ArcBlocksScreensBuilder
{
    private readonly ArcPackageBuilder _package;
    private readonly HashSet<string> _registered = new(StringComparer.Ordinal);
    private bool _all;

    internal ArcBlocksScreensBuilder(ArcPackageBuilder package)
    {
        _package = package;
    }
}
