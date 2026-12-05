using TKCode.Arc.DesignTokens;
using TKCode.Arc.Generated.TKCodeArcSpecialAi;

namespace TKCode.Arc;

public static class ArcSpecialAiBuilderExtensions
{
    private const string PackageId = "TKCode.Arc.Special.Ai";

    /// <summary>
    /// Enables all Arc AI special components (such as <see cref="ToolCall"/>, <see cref="ReasoningBlock"/>,
    /// <see cref="AgentPlan"/> and <see cref="AiCommandPalette"/>). Depends on
    /// <see cref="ArcBuilderExtensions.UseArcControls(ArcBuilder)"/>. Components that show code color it when the app
    /// also calls <c>UseArcHighlighting()</c>; without it their code is plain text.
    /// </summary>
    public static ArcBuilder UseArcSpecialAi(this ArcBuilder builder)
        => builder.UsePackage(ArcGeneratedAssets.PackageId, static package => ArcGeneratedAssets.AddTo(package
            .DependsOn(static b => b.UseArcControls())));

    /// <summary>
    /// Enables only the Arc AI special components selected in <paramref name="configure"/> without rooting unused
    /// controls, tokens or compiled XAML themes. Depends on <see cref="ArcBuilderExtensions.UseArcControls(ArcBuilder)"/>.
    /// </summary>
    public static ArcBuilder UseArcSpecialAi(this ArcBuilder builder, Action<ArcSpecialAiBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);
        return builder.ConfigurePackage(PackageId, package =>
        {
            package.DependsOn(static b => b.UseArcCore());
            configure(new ArcSpecialAiBuilder(package));
        });
    }
}

/// <summary>
/// Selects individual AI special components from <c>TKCode.Arc.Special.Ai</c> for trim-safe and NativeAOT-friendly
/// registration through <see cref="ArcSpecialAiBuilderExtensions.UseArcSpecialAi(ArcBuilder, Action{ArcSpecialAiBuilder})"/>.
/// Component and category methods are source-generated.
/// </summary>
[ArcComponentRegistry("UseArcSpecialAi", AllDependencies = new[] { "UseArcControls" })]
public sealed partial class ArcSpecialAiBuilder
{
    private readonly ArcPackageBuilder _package;
    private readonly HashSet<string> _registered = new(StringComparer.Ordinal);
    private bool _all;

    internal ArcSpecialAiBuilder(ArcPackageBuilder package)
    {
        _package = package;
    }
}
