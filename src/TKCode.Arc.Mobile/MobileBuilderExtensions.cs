using TKCode.Arc;
using TKCode.Arc.Generated.TKCodeArcMobile;

namespace TKCode.Arc.Mobile;

public static class ArcMobileBuilderExtensions
{
    private const string PackageId = "TKCode.Arc.Mobile";

    /// <summary>
    /// Enables the Arc mobile controls (shell, overlays, lists, actions, selection and text fields). Depends on
    /// <see cref="ArcCoreBuilderExtensions.UseArcCore"/> and does not enable the desktop Arc controls.
    /// </summary>
    public static ArcBuilder UseArcMobile(this ArcBuilder builder)
        => builder.UsePackage(ArcGeneratedAssets.PackageId, static package => ArcGeneratedAssets.AddTo(package
            .DependsOn(static b => b.UseArcCore())));

    /// <summary>
    /// Enables only the Arc mobile controls selected in <paramref name="configure"/> without rooting unused controls,
    /// tokens or compiled themes. Depends on <see cref="ArcCoreBuilderExtensions.UseArcCore"/>.
    /// </summary>
    public static ArcBuilder UseArcMobile(this ArcBuilder builder, Action<ArcMobileBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);
        return builder.ConfigurePackage(PackageId, package =>
        {
            package.DependsOn(static b => b.UseArcCore());
            configure(new ArcMobileBuilder(package));
        });
    }
}

/// <summary>
/// Trim-safe selective registration builder for <c>TKCode.Arc.Mobile</c>; component and category methods are source-generated.
/// </summary>
[ArcComponentRegistry("UseArcMobile")]
public sealed partial class ArcMobileBuilder
{
    private readonly ArcPackageBuilder _package;
    private readonly HashSet<string> _registered = new(StringComparer.Ordinal);
    private bool _all;

    internal ArcMobileBuilder(ArcPackageBuilder package)
    {
        _package = package;
    }
}
