using TKCode.Arc.Generated.TKCodeArcQrCode;

namespace TKCode.Arc;

public static class ArcQrCodeBuilderExtensions
{
    /// <summary>
    /// Enables the Arc <see cref="QrCode"/> control and its built-in text in en-US, zh-CN and zh-TW.
    /// Depends only on <see cref="ArcCoreBuilderExtensions.UseArcCore"/>, so it works with both desktop
    /// (<c>TKCode.Arc</c>) and mobile (<c>TKCode.Arc.Mobile</c>) apps.
    /// </summary>
    public static ArcBuilder UseArcQrCode(this ArcBuilder builder)
        => builder.UsePackage(ArcGeneratedAssets.PackageId, static package => ArcGeneratedAssets.AddTo(package
            .DependsOn(static b => b.UseArcCore())));
}
