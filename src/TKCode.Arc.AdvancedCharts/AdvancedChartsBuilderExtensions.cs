using TKCode.Arc.Generated.TKCodeArcAdvancedCharts;

namespace TKCode.Arc;

public static class ArcAdvancedChartsBuilderExtensions
{
    private const string PackageId = "TKCode.Arc.AdvancedCharts";

    /// <summary>
    /// Enables the Arc advanced charts (<see cref="Sunburst"/>, <see cref="SankeyFlow"/>, <see cref="FunnelChart"/>, <see cref="RadarChart"/>, <see cref="RealtimeStream"/>, <see cref="RaceBarChart"/> and <see cref="WindRoseChart"/>) and their built-in text in en-US, zh-CN and zh-TW.
    /// Depends on <see cref="ArcBuilderExtensions.UseArcControls(ArcBuilder)"/>.
    /// </summary>
    public static ArcBuilder UseArcAdvancedCharts(this ArcBuilder builder)
        => builder.UsePackage(ArcGeneratedAssets.PackageId, static package => ArcGeneratedAssets.AddTo(package
            .DependsOn(static b => b.UseArcControls())));

    /// <summary>
    /// Enables only the Arc advanced charts selected in <paramref name="configure"/> without rooting unused charts,
    /// tokens or compiled themes. Depends on <see cref="ArcBuilderExtensions.UseArcControls(ArcBuilder)"/>.
    /// </summary>
    public static ArcBuilder UseArcAdvancedCharts(this ArcBuilder builder, Action<ArcAdvancedChartsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);
        return builder.ConfigurePackage(PackageId, package =>
        {
            package.DependsOn(static b => b.UseArcCore());
            configure(new ArcAdvancedChartsBuilder(package));
        });
    }
}

/// <summary>
/// Trim-safe selective registration builder for <c>TKCode.Arc.AdvancedCharts</c>; per-chart methods are source-generated.
/// </summary>
[ArcComponentRegistry("UseArcAdvancedCharts", AllDependencies = new[] { "UseArcControls" })]
public sealed partial class ArcAdvancedChartsBuilder
{
    private readonly ArcPackageBuilder _package;
    private readonly HashSet<string> _registered = new(StringComparer.Ordinal);
    private bool _all;

    internal ArcAdvancedChartsBuilder(ArcPackageBuilder package)
    {
        _package = package;
    }
}
