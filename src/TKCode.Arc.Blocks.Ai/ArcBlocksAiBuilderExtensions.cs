using TKCode.Arc.Generated.TKCodeArcBlocksAi;

namespace TKCode.Arc;

public static class ArcBlocksAiBuilderExtensions
{
    private const string PackageId = "TKCode.Arc.Blocks.Ai";

    /// <summary>Enables all blocks in <c>TKCode.Arc.Blocks.Ai</c>.</summary>
    public static ArcBuilder UseArcBlocksAi(this ArcBuilder builder)
        => builder.UsePackage(ArcGeneratedAssets.PackageId, static package => ArcGeneratedAssets.AddTo(package
            .DependsOn(static b => b.UseArcControls().UseArcBlocksCore().UseArcMarkdown())));

    /// <summary>Enables only the blocks selected in <paramref name="configure"/> from <c>TKCode.Arc.Blocks.Ai</c> without rooting unused blocks, tokens or compiled themes.</summary>
    public static ArcBuilder UseArcBlocksAi(this ArcBuilder builder, Action<ArcBlocksAiBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);
        return builder.ConfigurePackage(PackageId, package =>
        {
            package.DependsOn(static b => b.UseArcBlocksCore());
            configure(new ArcBlocksAiBuilder(package));
        });
    }
}

/// <summary>Trim-safe selective registration builder for <c>TKCode.Arc.Blocks.Ai</c>; component and category methods are source-generated.</summary>
[ArcComponentRegistry("UseArcBlocksAi", AllDependencies = new[] { "UseArcControls", "UseArcMarkdown" })]
public sealed partial class ArcBlocksAiBuilder
{
    private readonly ArcPackageBuilder _package;
    private readonly HashSet<string> _registered = new(StringComparer.Ordinal);
    private bool _all;

    internal ArcBlocksAiBuilder(ArcPackageBuilder package)
    {
        _package = package;
    }
}
