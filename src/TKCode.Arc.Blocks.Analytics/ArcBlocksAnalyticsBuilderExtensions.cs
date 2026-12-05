using TKCode.Arc.Generated.TKCodeArcBlocksAnalytics;

namespace TKCode.Arc;

public static class ArcBlocksAnalyticsBuilderExtensions
{
    private const string PackageId = "TKCode.Arc.Blocks.Analytics";

    /// <summary>Enables all blocks in <c>TKCode.Arc.Blocks.Analytics</c>.</summary>
    public static ArcBuilder UseArcBlocksAnalytics(this ArcBuilder builder)
        => builder.UsePackage(ArcGeneratedAssets.PackageId, static package => ArcGeneratedAssets.AddTo(package
            .DependsOn(static b => b.UseArcControls().UseArcBlocksCore())));

    /// <summary>Enables only the blocks selected in <paramref name="configure"/> from <c>TKCode.Arc.Blocks.Analytics</c> without rooting unused blocks, tokens or compiled themes.</summary>
    public static ArcBuilder UseArcBlocksAnalytics(this ArcBuilder builder, Action<ArcBlocksAnalyticsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);
        return builder.ConfigurePackage(PackageId, package =>
        {
            package.DependsOn(static b => b.UseArcBlocksCore());
            configure(new ArcBlocksAnalyticsBuilder(package));
        });
    }
}

/// <summary>Trim-safe selective registration builder for <c>TKCode.Arc.Blocks.Analytics</c>; component and category methods are source-generated.</summary>
[ArcComponentRegistry("UseArcBlocksAnalytics", AllDependencies = new[] { "UseArcControls" })]
public sealed partial class ArcBlocksAnalyticsBuilder
{
    private readonly ArcPackageBuilder _package;
    private readonly HashSet<string> _registered = new(StringComparer.Ordinal);
    private bool _all;

    internal ArcBlocksAnalyticsBuilder(ArcPackageBuilder package)
    {
        _package = package;
    }
}
