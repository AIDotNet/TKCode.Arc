// Editor-side language services and registration extensions over TKCode.Arc.Monarch's BuiltInLanguage.

using TKCode.Arc.Editor.Standalone;
using TKCode.Arc.Editor.Standalone.Monarch;

namespace TKCode.Arc.Editor.Languages;

/// <summary>The services a language registers with; one set per host (an app, or one editor).</summary>
internal sealed class LanguageServices : IDisposable
{
    public LanguageServices(bool initializeDefaultTheme = true)
    {
        LanguageService = new LanguageService();
        LanguageConfigurationService = new LanguageConfigurationService();
        TokenizationRegistry = new TokenizationRegistry<ITokenizationSupport>();
        ThemeService = new StandaloneThemeService(TokenizationRegistry, initializeDefaultTheme);
        LanguageFeatures = new LanguageFeatures();
    }

    public LanguageService LanguageService { get; }

    public LanguageConfigurationService LanguageConfigurationService { get; }

    public TokenizationRegistry<ITokenizationSupport> TokenizationRegistry { get; }

    public StandaloneThemeService ThemeService { get; }

    /// <summary>The language feature providers (hover, completion, definitions, ...; upstream's ILanguageFeaturesService).</summary>
    public LanguageFeatures LanguageFeatures { get; }

    public void Dispose() => LanguageConfigurationService.Dispose();
}

/// <summary>Registers <see cref="BuiltInLanguage"/> instances into a full editor <see cref="LanguageServices"/> host.</summary>
internal static class BuiltInLanguageEditorExtensions
{
    /// <summary>
    /// Attaches all built-in languages to <paramref name="services"/> via the shared immutable catalog and an on-demand
    /// tokenizer factory resolver, avoiding eager per-language allocations on editor construction.
    /// </summary>
    public static void RegisterBuiltInsPermanent(LanguageServices services,
                                                 int maxTokenizationLineLength = MonarchTokenizer.DefaultMaxTokenizationLineLength)
    {
        var catalog = BuiltInLanguageCatalog.Instance;
        services.LanguageService.AttachBuiltInCatalog(catalog);
        services.TokenizationRegistry.RegisterFallbackFactoryResolver(
            catalog.ContainsId,
            languageId =>
            {
                if (!catalog.TryGetLanguage(languageId, out var language))
                {
                    return null;
                }

                var registeredConfig = 0;
                return new LazyTokenizationSupport<ITokenizationSupport>(() =>
                {
                    if (Interlocked.Exchange(ref registeredConfig, 1) == 0)
                    {
                        services.LanguageConfigurationService.Register(language.Id, language.CreateConfiguration());
                    }

                    ITokenizationSupport tokenizer = new MonarchTokenizer(
                        services.LanguageService, services.ThemeService, services.TokenizationRegistry, language.Id, language.GetCompiledLexer(), maxTokenizationLineLength);
                    return Task.FromResult<ITokenizationSupport?>(tokenizer);
                });
            });
    }
    /// <summary>
    /// Registers the language permanently with <paramref name="services"/> (for an editor's own service set), without
    /// allocating per-language teardown lists or disposable wrappers.
    /// </summary>
    public static void RegisterPermanent(this BuiltInLanguage language, LanguageServices services,
                                         int maxTokenizationLineLength = MonarchTokenizer.DefaultMaxTokenizationLineLength)
    {
        services.LanguageService.RegisterLanguage(language.Registration);
        var registeredConfig = 0;
        var factory = new LazyTokenizationSupport<ITokenizationSupport>(() =>
        {
            if (Interlocked.Exchange(ref registeredConfig, 1) == 0)
            {
                services.LanguageConfigurationService.Register(language.Id, language.CreateConfiguration());
            }

            ITokenizationSupport tokenizer = new MonarchTokenizer(
                services.LanguageService, services.ThemeService, services.TokenizationRegistry, language.Id, language.GetCompiledLexer(), maxTokenizationLineLength);
            return Task.FromResult<ITokenizationSupport?>(tokenizer);
        });
        services.TokenizationRegistry.RegisterFactory(language.Id, factory);
    }

    /// <summary>
    /// Registers the language with <paramref name="services"/>: its id, extensions and names at once; its configuration
    /// and its tokenizer when a model first uses it (a lazy tokenization support, which the model resolves).
    /// </summary>
    public static IDisposable Register(this BuiltInLanguage language, LanguageServices services,
                                       int maxTokenizationLineLength = MonarchTokenizer.DefaultMaxTokenizationLineLength)
    {
        var registrations = new List<IDisposable>(3) { services.LanguageService.RegisterLanguage(language.Registration) };
        var gate = new SyncLock();
        IDisposable? configurationRegistration = null;
        var factory = new LazyTokenizationSupport<ITokenizationSupport>(() =>
        {
            lock (gate)
            {
                configurationRegistration ??= services.LanguageConfigurationService.Register(language.Id, language.CreateConfiguration());
            }

            ITokenizationSupport tokenizer = new MonarchTokenizer(
                services.LanguageService, services.ThemeService, services.TokenizationRegistry, language.Id, language.GetCompiledLexer(), maxTokenizationLineLength);
            return Task.FromResult<ITokenizationSupport?>(tokenizer);
        });
        registrations.Add(services.TokenizationRegistry.RegisterFactory(language.Id, factory));
        registrations.Add(factory);
        return Platform.RegistrationDisposable.ToDisposable(() =>
        {
            foreach (var registration in registrations)
            {
                registration.Dispose();
            }

            lock (gate)
            {
                configurationRegistration?.Dispose();
            }
        });
    }
}
