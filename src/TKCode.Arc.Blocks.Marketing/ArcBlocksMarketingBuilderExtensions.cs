using TKCode.Arc.Generated.TKCodeArcBlocksMarketing;

namespace TKCode.Arc;

public static class ArcBlocksMarketingBuilderExtensions
{
    private const string PackageId = "TKCode.Arc.Blocks.Marketing";

    /// <summary>Enables all blocks in <c>TKCode.Arc.Blocks.Marketing</c>.</summary>
    public static ArcBuilder UseArcBlocksMarketing(this ArcBuilder builder)
        => builder.UsePackage(ArcGeneratedAssets.PackageId, static package => ArcGeneratedAssets.AddTo(package
            .DependsOn(static b => b.UseArcControls().UseArcBlocksCore())));

    /// <summary>Enables only the blocks selected in <paramref name="configure"/> from <c>TKCode.Arc.Blocks.Marketing</c> without rooting unused blocks, tokens or compiled themes.</summary>
    public static ArcBuilder UseArcBlocksMarketing(this ArcBuilder builder, Action<ArcBlocksMarketingBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);
        return builder.ConfigurePackage(PackageId, package =>
        {
            package.DependsOn(static b => b.UseArcBlocksCore());
            configure(new ArcBlocksMarketingBuilder(package));
        });
    }
}

/// <summary>Trim-safe selective registration builder for <c>TKCode.Arc.Blocks.Marketing</c>; component and category methods are source-generated.</summary>
[ArcComponentRegistry("UseArcBlocksMarketing", AllDependencies = new[] { "UseArcControls" })]
public sealed partial class ArcBlocksMarketingBuilder
{
    private readonly ArcPackageBuilder _package;
    private readonly HashSet<string> _registered = new(StringComparer.Ordinal);
    private bool _all;

    internal ArcBlocksMarketingBuilder(ArcPackageBuilder package)
    {
        _package = package;
    }
}
