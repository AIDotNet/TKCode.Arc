using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Styling;

namespace TKCode.Arc;

/// <summary>
/// Gives a subtree its own theme: the tokens are computed for the scope's state and published into the element's
/// <see cref="StyledElement.Resources"/>, which resource lookups inside the subtree reach before the application's.
/// Used for side-by-side light and dark previews and for screenshots.
/// </summary>
/// <remarks>
/// <see cref="AppearanceProperty"/> keeps following the application's state (accent, overrides, motion) and only fixes
/// light or dark. <see cref="StateProperty"/> fixes the whole state. When the element is a
/// <see cref="ThemeVariantScope"/> or a <see cref="TopLevel"/>, its requested theme variant is set to match.
/// </remarks>
public static class ArcThemeScope
{
    /// <summary>Fixes light or dark for the subtree; everything else follows the application's theme.</summary>
    public static readonly AttachedProperty<ArcAppearance?> AppearanceProperty =
        AvaloniaProperty.RegisterAttached<StyledElement, ArcAppearance?>("Appearance", typeof(ArcThemeScope));

    /// <summary>Fixes the layout density for the subtree; everything else follows the application's theme.</summary>
    public static readonly AttachedProperty<ArcDensity?> DensityProperty =
        AvaloniaProperty.RegisterAttached<StyledElement, ArcDensity?>("Density", typeof(ArcThemeScope));

    /// <summary>Fixes the whole theme state of the subtree.</summary>
    public static readonly AttachedProperty<ArcThemeState?> StateProperty =
        AvaloniaProperty.RegisterAttached<StyledElement, ArcThemeState?>("State", typeof(ArcThemeScope));

    private static readonly AttachedProperty<ScopeHost?> HostProperty =
        AvaloniaProperty.RegisterAttached<StyledElement, ScopeHost?>("Host", typeof(ArcThemeScope));

    /// <summary>
    /// The element whose scope an element is inside (inherited; null outside every scope). Token readers that cache a
    /// value per resource root (Core's motion level) key their cache by this element instead of the window, so a
    /// subtree with its own tokens is read from its scope.
    /// </summary>
    public static readonly AttachedProperty<StyledElement?> RootProperty =
        AvaloniaProperty.RegisterAttached<StyledElement, StyledElement?>("Root", typeof(ArcThemeScope), inherits: true);

    static ArcThemeScope()
    {
        AppearanceProperty.Changed.AddClassHandler<StyledElement>((element, _) => Update(element));
        DensityProperty.Changed.AddClassHandler<StyledElement>((element, _) => Update(element));
        StateProperty.Changed.AddClassHandler<StyledElement>((element, _) => Update(element));
    }

    /// <summary>Gets the fixed appearance of <paramref name="element"/>'s scope.</summary>
    public static ArcAppearance? GetAppearance(StyledElement element) => element.GetValue(AppearanceProperty);

    /// <summary>Fixes light or dark for <paramref name="element"/>'s subtree; null removes the scope.</summary>
    public static void SetAppearance(StyledElement element, ArcAppearance? value) => element.SetValue(AppearanceProperty, value);

    /// <summary>Gets the fixed layout density of <paramref name="element"/>'s scope.</summary>
    public static ArcDensity? GetDensity(StyledElement element) => element.GetValue(DensityProperty);

    /// <summary>Fixes the layout density for <paramref name="element"/>'s subtree; null removes the density override.</summary>
    public static void SetDensity(StyledElement element, ArcDensity? value) => element.SetValue(DensityProperty, value);

    /// <summary>Gets the fixed state of <paramref name="element"/>'s scope.</summary>
    public static ArcThemeState? GetState(StyledElement element) => element.GetValue(StateProperty);

    /// <summary>Fixes the whole theme state of <paramref name="element"/>'s subtree; null removes the scope.</summary>
    public static void SetState(StyledElement element, ArcThemeState? value) => element.SetValue(StateProperty, value);

    /// <summary>The element whose scope <paramref name="element"/> is inside, or null outside every scope.</summary>
    public static StyledElement? GetRoot(StyledElement element) => element.GetValue(RootProperty);

    private static void Update(StyledElement element)
    {
        var host = element.GetValue(HostProperty);
        if (GetAppearance(element) is null && GetDensity(element) is null && GetState(element) is null)
        {
            if (host is not null)
            {
                host.Dispose();
                element.ClearValue(HostProperty);
                element.ClearValue(RootProperty);
            }
            return;
        }
        if (host is null)
        {
            host = new ScopeHost(element);
            element.SetValue(HostProperty, host);
            element.SetValue(RootProperty, element);
        }
        host.Refresh();
    }

    private sealed class ScopeResourceProvider : ResourceProvider
    {
        private IResourceProvider? _target;

        public override bool HasResources => _target is { HasResources: true };

        public bool SetTarget(IResourceProvider? target)
        {
            if (ReferenceEquals(_target, target))
            {
                return false;
            }
            _target = target;
            RaiseResourcesChanged();
            return true;
        }

        public void NotifyChanged() => RaiseResourcesChanged();

        public override bool TryGetResource(object key, ThemeVariant? theme, out object? value)
        {
            if (_target is not null)
            {
                return _target.TryGetResource(key, theme, out value);
            }
            value = null;
            return false;
        }
    }

    private sealed class ScopeHost : IDisposable
    {
        private readonly StyledElement _element;
        private readonly ScopeResourceProvider _provider = new();
        private ResourceDictionary? _fixedTokens;
        private ArcThemeManager? _manager;

        public ScopeHost(StyledElement element)
        {
            _element = element;
            element.Resources.MergedDictionaries.Add(_provider);
            element.AttachedToLogicalTree += OnAttached;
            element.DetachedFromLogicalTree += OnDetached;
            if (((ILogical)element).IsAttachedToLogicalTree)
            {
                Subscribe();
            }
        }

        public void Refresh()
        {
            var manager = ArcThemeManager.Current;
            if (manager is null)
            {
                // Not set up yet: refreshed when the element joins the tree.
                return;
            }
            var fixedState = GetState(_element);
            var appearance = GetAppearance(_element);
            var density = GetDensity(_element);
            var state = fixedState ?? manager.State;
            if (appearance is { } fixedAppearance)
            {
                state = state.With(t => t.Appearance(fixedAppearance));
            }
            if (density is { } fixedDensity)
            {
                state = state.With(t => t.Density(fixedDensity));
            }
            var isDark = state.ResolveIsDark(manager.SystemIsDark);
            if (fixedState is null)
            {
                // Shares the manager's active Resources (zero extra memory) or its single cached ResourceDictionary
                // for that (isDark, density) pair instead of cloning the full token set per scope.
                _fixedTokens = null;
                _provider.SetTarget(manager.GetScopeResources(isDark, state.Density));
            }
            else
            {
                _fixedTokens ??= new ResourceDictionary();
                var published = ArcTokenCalculator.Publish(_fixedTokens, manager.Compute(state, isDark));
                if (!_provider.SetTarget(_fixedTokens) && published > 0)
                {
                    _provider.NotifyChanged();
                }
            }
            var variant = isDark ? ThemeVariant.Dark : ThemeVariant.Light;
            if (_element is ThemeVariantScope scope && scope.RequestedThemeVariant != variant)
            {
                scope.RequestedThemeVariant = variant;
            }
            else if (_element is TopLevel topLevel && topLevel.RequestedThemeVariant != variant)
            {
                topLevel.RequestedThemeVariant = variant;
            }
        }

        public void Dispose()
        {
            Unsubscribe();
            _element.AttachedToLogicalTree -= OnAttached;
            _element.DetachedFromLogicalTree -= OnDetached;
            _element.Resources.MergedDictionaries.Remove(_provider);
            _provider.SetTarget(null);
            _fixedTokens = null;
        }

        private void OnAttached(object? sender, LogicalTreeAttachmentEventArgs e)
        {
            Subscribe();
            Refresh();
        }

        private void OnDetached(object? sender, LogicalTreeAttachmentEventArgs e) => Unsubscribe();

        private void Subscribe()
        {
            if (_manager is null && ArcThemeManager.Current is { } manager)
            {
                _manager = manager;
                manager.StateChanged += OnStateChanged;
                manager.DescriptorsAdded += OnDescriptorsAdded;
            }
        }

        private void Unsubscribe()
        {
            if (_manager is not null)
            {
                _manager.StateChanged -= OnStateChanged;
                _manager.DescriptorsAdded -= OnDescriptorsAdded;
                _manager = null;
            }
        }

        // A package enabled after startup: the scope publishes its tokens for the scope's own state as well.
        private void OnDescriptorsAdded(object? sender, EventArgs e) => Refresh();

        private void OnStateChanged(object? sender, ArcThemeChangedEventArgs e)
        {
            if (GetState(_element) is null || GetState(_element)!.Appearance == ArcAppearance.System)
            {
                Refresh();
            }
        }
    }
}
