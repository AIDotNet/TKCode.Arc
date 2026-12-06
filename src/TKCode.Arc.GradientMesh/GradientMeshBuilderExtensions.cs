using TKCode.Arc.Generated.TKCodeArcGradientMesh;

namespace TKCode.Arc;

public static class ArcGradientMeshBuilderExtensions
{
    private const string PackageId = "TKCode.Arc.GradientMesh";

    /// <summary>
    /// Enables the Arc <see cref="GradientMesh"/> editor and live background renderer.
    /// Depends on <see cref="ArcBuilderExtensions.UseArcControls(ArcBuilder)"/>.
    /// </summary>
    public static ArcBuilder UseArcGradientMesh(this ArcBuilder builder)
        => builder.UsePackage(ArcGeneratedAssets.PackageId, static package => ArcGeneratedAssets.AddTo(package
            .DependsOn(static b => b.UseArcControls())));

    /// <summary>
    /// Enables selected components from <c>TKCode.Arc.GradientMesh</c> in a trim-safe and NativeAOT-friendly manner.
    /// Depends on <see cref="ArcBuilderExtensions.UseArcControls(ArcBuilder)"/>.
    /// </summary>
    public static ArcBuilder UseArcGradientMesh(this ArcBuilder builder, Action<ArcGradientMeshBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);
        return builder.ConfigurePackage(PackageId, package =>
        {
            package.DependsOn(static b => b.UseArcCore());
            configure(new ArcGradientMeshBuilder(package));
        });
    }
}

/// <summary>
/// Trim-safe selective registration builder for <c>TKCode.Arc.GradientMesh</c>; component methods are source-generated.
/// </summary>
[ArcComponentRegistry("UseArcGradientMesh", AllDependencies = new[] { "UseArcControls" })]
public sealed partial class ArcGradientMeshBuilder
{
    private readonly ArcPackageBuilder _package;
    private readonly HashSet<string> _registered = new(StringComparer.Ordinal);
    private bool _all;

    internal ArcGradientMeshBuilder(ArcPackageBuilder package)
    {
        _package = package;
    }
}
