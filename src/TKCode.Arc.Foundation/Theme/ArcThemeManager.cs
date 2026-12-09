using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;

namespace TKCode.Arc;

/// <summary>Event data of <see cref="ArcThemeManager.StateChanged"/>.</summary>
public sealed class ArcThemeChangedEventArgs : EventArgs
{
    internal ArcThemeChangedEventArgs(ArcThemeState oldState, ArcThemeState newState, bool wasDark, bool isDark)
    {
        OldState = oldState;
        NewState = newState;
        WasDark = wasDark;
        IsDark = isDark;
    }

    /// <summary>The state before the change.</summary>
    public ArcThemeState OldState { get; }

    /// <summary>The state now applied.</summary>
    public ArcThemeState NewState { get; }

    /// <summary>Whether the previous state resolved to dark.</summary>
    public bool WasDark { get; }

    /// <summary>Whether the new state resolves to dark.</summary>
    public bool IsDark { get; }
}

/// <summary>
/// Owns the theme of one application: the current <see cref="ArcThemeState"/>, the token dictionary published in
/// <see cref="Application.Resources"/>, and the switch between states. Created by <c>UseArc(...)</c>.
/// </summary>
public sealed class ArcThemeManager
{
    private readonly Application _application;
    private readonly List<ArcTokenDescriptor> _descriptors;
    private int _tokenCount;
    private IPlatformSettings? _platformSettings;

    internal ArcThemeManager(Application application, IReadOnlyList<ArcTokenDescriptor> descriptors)
    {
        _application = application;
        _descriptors = descriptors.ToList();
        foreach (var descriptor in _descriptors)
        {
            _tokenCount += descriptor.Keys.Count;
        }
        State = ArcThemeState.Default;
    }

    /// <summary>The theme manager of <see cref="Application.Current"/>, or null before <c>UseArc(...)</c> set it up.</summary>
    public static ArcThemeManager? Current
        => Application.Current is { } application ? ArcRuntime.Find(application)?.Theme : null;

    /// <summary>The applied state.</summary>
    public ArcThemeState State { get; private set; }

    /// <summary>Whether the applied state resolves to dark.</summary>
    public bool IsDark { get; private set; }

    /// <summary>
    /// The registered token identities, global identity first, then in the order their packages were enabled (packages
    /// enabled after startup with <see cref="ArcRuntime.UsePackages"/> come last).
    /// </summary>
    public IReadOnlyList<ArcTokenDescriptor> Descriptors => _descriptors;

    /// <summary>Total number of published tokens.</summary>
    public int TokenCount => _tokenCount;

    /// <summary>
    /// The dictionary the tokens are published into. It sits in <see cref="Application.Resources"/>' merged
    /// dictionaries for the whole lifetime of the application; a state change rewrites the values that changed.
    /// </summary>
    public ResourceDictionary Resources { get; } = new();

    /// <summary>Time the last <see cref="Apply(ArcThemeState)"/> spent computing tokens.</summary>
    public TimeSpan LastComputeDuration { get; private set; }

    /// <summary>Time the last <see cref="Apply(ArcThemeState)"/> spent writing them (including the change notification).</summary>
    public TimeSpan LastPublishDuration { get; private set; }

    /// <summary>Number of keys the last apply rewrote.</summary>
    public int LastPublishedCount { get; private set; }

    /// <summary>Raised on the UI thread after a new state was published.</summary>
    public event EventHandler<ArcThemeChangedEventArgs>? StateChanged;

    /// <summary>Raised after token identities were added to the running application; theme scopes publish them too.</summary>
    internal event EventHandler? DescriptorsAdded;

    /// <summary>Whether the platform currently reports a dark appearance.</summary>
    public bool SystemIsDark
        => _application.PlatformSettings?.GetColorValues().ThemeVariant == PlatformThemeVariant.Dark;

    /// <summary>Applies a state changed from the current one; what <paramref name="configure"/> does not set is kept.</summary>
    /// <param name="configure">Changes to make.</param>
    public void Apply(Action<ArcThemeBuilder> configure) => Apply(State.With(configure));

    /// <summary>
    /// Computes and publishes <paramref name="state"/>. All or nothing: a bad override throws
    /// <see cref="ArcThemeException"/> and the current theme stays. Must run on the UI thread.
    /// </summary>
    /// <param name="state">The state to apply.</param>
    public void Apply(ArcThemeState state)
    {
        Dispatcher.UIThread.VerifyAccess();
        var isDark = state.ResolveIsDark(SystemIsDark);
        var started = Stopwatch.GetTimestamp();
        var values = Compute(state, isDark);
        LastComputeDuration = Stopwatch.GetElapsedTime(started);
        Commit(state, isDark, values);
    }

    /// <summary>
    /// Like <see cref="Apply(Action{ArcThemeBuilder})"/>, but computes the tokens on a worker thread and only publishes
    /// on the UI thread. Token calculations must then be thread safe (they are pure functions of the state).
    /// </summary>
    /// <remarks>
    /// Await the returned task; never block on it on the UI thread (<c>.Wait()</c>, <c>.Result</c>,
    /// <c>.GetAwaiter().GetResult()</c>): the publish step needs the UI thread, so blocking it deadlocks. Code that must
    /// finish synchronously calls <see cref="Apply(Action{ArcThemeBuilder})"/>, which takes a few milliseconds for Arc's
    /// full token set.
    /// </remarks>
    /// <param name="configure">Changes to make.</param>
    public async Task ApplyAsync(Action<ArcThemeBuilder> configure)
    {
        Dispatcher.UIThread.VerifyAccess();
        var state = State.With(configure);
        var isDark = state.ResolveIsDark(SystemIsDark);
        var started = Stopwatch.GetTimestamp();
        var values = await Task.Run(() => Compute(state, isDark));
        LastComputeDuration = Stopwatch.GetElapsedTime(started);
        Commit(state, isDark, values);
    }

    /// <summary>
    /// Computes the token values of <paramref name="state"/> for one appearance without publishing them: resource key →
    /// value (colors as brushes). Used by scopes and by token snapshot exports.
    /// </summary>
    /// <param name="state">The state.</param>
    /// <param name="isDark">The appearance to compute.</param>
    public Dictionary<object, object?> Compute(ArcThemeState state, bool isDark)
        => ArcTokenCalculator.Compute(_descriptors, _tokenCount, state, isDark);

    /// <summary>
    /// Shared resource provider for <see cref="ArcThemeScope"/> instances that follow the application's state with a
    /// fixed appearance and/or density: delegates straight to <see cref="Resources"/> when matching the active pair, or
    /// lazily computes and shares one <see cref="ResourceDictionary"/> per non-active (isDark, density) pair.
    /// </summary>
    internal IResourceProvider GetScopeResources(bool isDark, ArcDensity density)
    {
        if (isDark == IsDark && density == State.Density)
        {
            return Resources;
        }
        var slot = CacheSlot(isDark, density);
        if (_scopeStates[slot] is not { } cachedState || !cachedState.HasSameScopeInputs(State) || _scopeDictionaries[slot] is null)
        {
            var state = density == State.Density ? State : State.With(t => t.Density(density));
            var values = Compute(state, isDark);
            var dictionary = new ResourceDictionary();
            ArcTokenCalculator.Publish(dictionary, values);
            _scopeDictionaries[slot] = dictionary;
            _scopeStates[slot] = State;
        }
        return _scopeDictionaries[slot]!;
    }

    /// <summary>
    /// Adds the token identities of packages enabled after startup and publishes their values for the applied state.
    /// The state is kept, so <see cref="StateChanged"/> is not raised. Computes before it changes anything: a preset value
    /// the new identities reject throws <see cref="ArcThemeException"/> and nothing is added.
    /// </summary>
    internal void Add(IReadOnlyList<ArcTokenDescriptor> descriptors)
    {
        Dispatcher.UIThread.VerifyAccess();
        var all = new List<ArcTokenDescriptor>(_descriptors.Count + descriptors.Count);
        all.AddRange(_descriptors);
        all.AddRange(descriptors);
        var tokenCount = _tokenCount;
        foreach (var descriptor in descriptors)
        {
            tokenCount += descriptor.Keys.Count;
        }
        var values = ArcTokenCalculator.Compute(all, tokenCount, State, IsDark);
        _descriptors.AddRange(descriptors);
        _tokenCount = tokenCount;
        Array.Clear(_scopeStates);
        Array.Clear(_scopeDictionaries);
        LastPublishedCount = ArcTokenCalculator.Publish(Resources, values);
        DescriptorsAdded?.Invoke(this, EventArgs.Empty);
    }

    private readonly ArcThemeState?[] _scopeStates = new ArcThemeState?[4];
    private readonly ResourceDictionary?[] _scopeDictionaries = new ResourceDictionary?[4];

    private static int CacheSlot(bool isDark, ArcDensity density)
        => (isDark ? 2 : 0) + (density == ArcDensity.Compact ? 1 : 0);

    private void Commit(ArcThemeState state, bool isDark, Dictionary<object, object?> values)
    {
        var started = Stopwatch.GetTimestamp();
        var oldState = State;
        var wasDark = IsDark;
        // Drop cached non-active scope dictionaries when inputs beyond appearance/density changed so stale token sets are not retained.
        if (!state.HasSameScopeInputs(oldState))
        {
            Array.Clear(_scopeStates);
            Array.Clear(_scopeDictionaries);
        }
        State = state;
        IsDark = isDark;
        // The variant first: built-in theme dictionaries keyed by variant and ActualThemeVariant readers agree with the
        // tokens by the time the resource notification goes out.
        var variant = isDark ? ThemeVariant.Dark : ThemeVariant.Light;
        if (_application.RequestedThemeVariant != variant)
        {
            _application.RequestedThemeVariant = variant;
        }
        LastPublishedCount = ArcTokenCalculator.Publish(Resources, values);
        LastPublishDuration = Stopwatch.GetElapsedTime(started);
        FollowSystem(state.Appearance == ArcAppearance.System);
        StateChanged?.Invoke(this, new ArcThemeChangedEventArgs(oldState, state, wasDark, isDark));
    }

    private void FollowSystem(bool follow)
    {
        if (follow && _platformSettings is null)
        {
            _platformSettings = _application.PlatformSettings;
            if (_platformSettings is not null)
            {
                _platformSettings.ColorValuesChanged += OnColorValuesChanged;
            }
        }
        else if (!follow && _platformSettings is not null)
        {
            _platformSettings.ColorValuesChanged -= OnColorValuesChanged;
            _platformSettings = null;
        }
    }

    private void OnColorValuesChanged(object? sender, PlatformColorValues e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (State.Appearance == ArcAppearance.System && State.ResolveIsDark(SystemIsDark) != IsDark)
            {
                Apply(State);
            }
        });
    }

    internal void Detach() => FollowSystem(false);
}
