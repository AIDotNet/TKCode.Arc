using TKCode.Arc.Generated.TKCodeArc;

namespace TKCode.Arc;

public static class ArcBuilderExtensions
{
    private const string PackageId = "TKCode.Arc";

    /// <summary>
    /// Enables all Arc controls. Depends on <see cref="ArcCoreBuilderExtensions.UseArcCore"/>.
    /// </summary>
    public static ArcBuilder UseArcControls(this ArcBuilder builder)
        => builder.UsePackage(ArcGeneratedAssets.PackageId, static package => ArcGeneratedAssets.AddTo(package
            .DependsOn(static b => b.UseArcCore()))
            .OnCommit(static _ => TextContextMenu.Register()));

    /// <summary>
    /// Enables only the Arc controls selected in <paramref name="configure"/> without rooting unused controls, tokens,
    /// localization catalogs or compiled XAML themes, allowing NativeAOT and ILLink trimming to drop unused components.
    /// Depends on <see cref="ArcCoreBuilderExtensions.UseArcCore"/>.
    /// </summary>
    public static ArcBuilder UseArcControls(this ArcBuilder builder, Action<ArcControlsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);
        return builder.ConfigurePackage(PackageId, package =>
        {
            package.DependsOn(static b => b.UseArcCore());
            configure(new ArcControlsBuilder(package));
        });
    }
}

/// <summary>
/// Selects individual controls or categories from <c>TKCode.Arc</c> for trim-safe and NativeAOT-friendly registration
/// through <see cref="ArcBuilderExtensions.UseArcControls(ArcBuilder, Action{ArcControlsBuilder})"/>.
/// Component and category methods are source-generated with automatic same-package dependency resolution.
/// </summary>
[ArcComponentRegistry("UseArcControls")]
public sealed partial class ArcControlsBuilder
{
    private readonly ArcPackageBuilder _package;
    private readonly HashSet<string> _registered = new(StringComparer.Ordinal);
    private bool _all;

    internal ArcControlsBuilder(ArcPackageBuilder package)
    {
        _package = package;
    }
}
