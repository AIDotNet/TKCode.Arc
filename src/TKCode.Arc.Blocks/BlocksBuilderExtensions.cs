using TKCode.Arc.DesignTokens;
using TKCode.Arc.Generated.TKCodeArcBlocksApp;
using TKCode.Arc.Localization;

namespace TKCode.Arc;

public static class ArcBlocksBuilderExtensions
{
    private const string PackageId = "TKCode.Arc.Blocks";

    /// <summary>
    /// Enables all Arc blocks and screens across every domain package (<c>App</c>, <c>Ai</c>, <c>Analytics</c>,
    /// <c>Screens</c> and <c>Marketing</c>). For a smaller footprint, reference and call individual
    /// <c>UseArcBlocksApp</c> / <c>UseArcBlocksAi</c> / <c>UseArcBlocksAnalytics</c> / <c>UseArcBlocksScreens</c> /
    /// <c>UseArcBlocksMarketing</c> packages directly.
    /// </summary>
    public static ArcBuilder UseArcBlocks(this ArcBuilder builder)
        => builder
            .UseArcBlocksApp()
            .UseArcBlocksAi()
            .UseArcBlocksAnalytics()
            .UseArcBlocksScreens()
            .UseArcBlocksMarketing();

    /// <summary>
    /// Enables only the Arc blocks selected in <paramref name="configure"/> without rooting unused blocks, tokens or
    /// compiled XAML theme dictionaries.
    /// </summary>
    /// <param name="builder">The Arc builder.</param>
    /// <param name="configure">Selects the blocks to register.</param>
    public static ArcBuilder UseArcBlocks(this ArcBuilder builder, Action<ArcBlocksBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);
        return builder.UsePackage(PackageId, package =>
        {
            package.DependsOn(static b => b.UseArcControls());
            configure(new ArcBlocksBuilder(builder, package));
        });
    }
}

/// <summary>
/// Selects individual blocks from <c>TKCode.Arc.Blocks</c> for trim-safe and NativeAOT-friendly registration through
/// <see cref="ArcBlocksBuilderExtensions.UseArcBlocks(ArcBuilder, Action{ArcBlocksBuilder})"/>.
/// </summary>
public sealed class ArcBlocksBuilder
{
    private readonly ArcBuilder _root;
    private readonly ArcPackageBuilder _package;
    private readonly ArcBlocksAppBuilder _app;
    private readonly HashSet<string> _registered = new(StringComparer.Ordinal);
    private bool _all;

    internal ArcBlocksBuilder(ArcBuilder root, ArcPackageBuilder package)
    {
        _root = root;
        _package = package;
        _app = new ArcBlocksAppBuilder(package);
    }

    /// <summary>Registers <see cref="SettingsPage"/>, <see cref="SettingsSection"/>, <see cref="SettingsPageNavItem"/>, <see cref="SettingsGroup"/> and <see cref="SettingsRow"/>.</summary>
    public ArcBlocksBuilder UseSettings()
        => UseSettingsPage().UseSettingsGroup().UseSettingsRow();

    /// <summary>Registers <see cref="SettingsPage"/>, <see cref="SettingsSection"/> and <see cref="SettingsPageNavItem"/>.</summary>
    public ArcBlocksBuilder UseSettingsPage()
    {
        if (!_all && _registered.Add(nameof(SettingsPage)))
        {
            _app.UseSettingsPage();
        }
        return this;
    }

    /// <summary>Registers <see cref="SettingsGroup"/>.</summary>
    public ArcBlocksBuilder UseSettingsGroup()
    {
        if (!_all && _registered.Add(nameof(SettingsGroup)))
        {
            _package.AddTokens([SettingsGroupTokens.Descriptor])
                .AddThemes([ArcGeneratedThemeAssets.SettingsGroupTheme()]);
        }
        return this;
    }

    /// <summary>Registers <see cref="SettingsRow"/>.</summary>
    public ArcBlocksBuilder UseSettingsRow()
    {
        if (!_all && _registered.Add(nameof(SettingsRow)))
        {
            _package.AddTokens([SettingsRowTokens.Descriptor])
                .AddThemes([ArcGeneratedThemeAssets.SettingsRowTheme()]);
        }
        return this;
    }

    /// <summary>Registers <see cref="Sidebar"/> (including its design tokens, theme and built-in localization catalog).</summary>
    public ArcBlocksBuilder UseSidebar()
    {
        if (!_all && _registered.Add(nameof(Sidebar)))
        {
            _app.UseSidebar();
        }
        return this;
    }

    /// <summary>Registers <see cref="CommandPalette"/> and <see cref="CommandPaletteDialog"/>.</summary>
    public ArcBlocksBuilder UseCommandPalette()
    {
        if (!_all && _registered.Add(nameof(CommandPalette)))
        {
            _app.UseCommandPalette();
        }
        return this;
    }

    /// <summary>Registers <see cref="PageHeader"/> and <see cref="PageHeaderTab"/>.</summary>
    public ArcBlocksBuilder UsePageHeader()
    {
        if (!_all && _registered.Add(nameof(PageHeader)))
        {
            _app.UsePageHeader();
        }
        return this;
    }

    /// <summary>Registers <see cref="NotificationCenter"/>.</summary>
    public ArcBlocksBuilder UseNotificationCenter()
    {
        if (!_all && _registered.Add(nameof(NotificationCenter)))
        {
            _app.UseNotificationCenter();
        }
        return this;
    }

    /// <summary>Registers <see cref="EmptyStates"/>.</summary>
    public ArcBlocksBuilder UseEmptyStates()
    {
        if (!_all && _registered.Add(nameof(EmptyStates)))
        {
            _app.UseEmptyStates();
        }
        return this;
    }

    /// <summary>Registers <see cref="SelectionToolbar"/>.</summary>
    public ArcBlocksBuilder UseSelectionToolbar()
    {
        if (!_all && _registered.Add(nameof(SelectionToolbar)))
        {
            _app.UseSelectionToolbar();
        }
        return this;
    }

    /// <summary>Registers every block across all <c>TKCode.Arc.Blocks.*</c> domain packages.</summary>
    public ArcBlocksBuilder UseAll()
    {
        if (_all)
        {
            return this;
        }
        if (_registered.Count > 0)
        {
            throw new InvalidOperationException("Call UseAll() on its own rather than mixing it with individual block selections.");
        }
        _all = true;
        _package.DependsOn(static b => b.UseArcBlocks());
        return this;
    }
}
