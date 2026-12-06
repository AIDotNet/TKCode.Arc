using TKCode.Arc.Generated.TKCodeArcCore;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

public static class ArcCoreBuilderExtensions
{
    /// <summary>
    /// Enables the Arc core package (design tokens, motion, primitives). At startup it also registers
    /// <see cref="ArcBaseTheme"/>, the themes of the Avalonia built-in controls Arc's templates use (ScrollViewer,
    /// ItemsControl, popup hosts, ...), unless the application already has a theme for them (FluentTheme, SimpleTheme),
    /// and starts watching whether input is a pointer or keys (focus moved by code shows the keyboard ring after keys only).
    /// </summary>
    public static ArcBuilder UseArcCore(this ArcBuilder builder)
        => builder.UsePackage(ArcGeneratedAssets.PackageId, static package => ArcGeneratedAssets.AddTo(package)
            .OnCommit(static context =>
            {
                ArcBaseTheme.TryRegister(context.Application);
                FocusModality.Watch();
                ArcSmoothScroll.EnsureInitialized();
            }));

    /// <summary>
    /// Configures global smooth mouse-wheel scrolling (<see cref="ArcSmoothScroll.DefaultEnabled"/>) for
    /// <c>ScrollViewer</c> and controls backed by it across all themes. Individual subtrees or viewers can still
    /// override this with <see cref="ArcSmoothScroll.IsEnabledProperty"/>.
    /// </summary>
    public static ArcBuilder UseArcSmoothScrolling(this ArcBuilder builder, bool enabled = true)
    {
        ArcSmoothScroll.DefaultEnabled = enabled;
        return builder;
    }
}
