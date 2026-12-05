using TKCode.Arc.Generated.TKCodeArcDataGrid;

namespace TKCode.Arc;

public static class ArcDataGridBuilderExtensions
{
    private const string PackageId = "TKCode.Arc.DataGrid";

    /// <summary>
    /// Enables the Arc <see cref="DataGrid"/> and its built-in localization in en-US, zh-CN and zh-TW.
    /// Depends on <see cref="ArcBuilderExtensions.UseArcControls(ArcBuilder)"/>.
    /// </summary>
    public static ArcBuilder UseArcDataGrid(this ArcBuilder builder)
        => builder.UsePackage(ArcGeneratedAssets.PackageId, static package => ArcGeneratedAssets.AddTo(package
            .DependsOn(static b => b.UseArcControls())));

    /// <summary>
    /// Enables selected components from <c>TKCode.Arc.DataGrid</c> in a trim-safe and NativeAOT-friendly manner.
    /// Depends on <see cref="ArcBuilderExtensions.UseArcControls(ArcBuilder)"/>.
    /// </summary>
    public static ArcBuilder UseArcDataGrid(this ArcBuilder builder, Action<ArcDataGridBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);
        return builder.ConfigurePackage(PackageId, package =>
        {
            package.DependsOn(static b => b.UseArcCore());
            configure(new ArcDataGridBuilder(package));
        });
    }
}

/// <summary>
/// Trim-safe selective registration builder for <c>TKCode.Arc.DataGrid</c>; component methods are source-generated.
/// </summary>
[ArcComponentRegistry("UseArcDataGrid", AllDependencies = new[] { "UseArcControls" })]
public sealed partial class ArcDataGridBuilder
{
    private readonly ArcPackageBuilder _package;
    private readonly HashSet<string> _registered = new(StringComparer.Ordinal);
    private bool _all;

    internal ArcDataGridBuilder(ArcPackageBuilder package)
    {
        _package = package;
    }
}
