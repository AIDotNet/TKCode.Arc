// The built-in languages (Languages/BuiltIn/*.g.cs, generated from monaco-editor by tools/editor/monarch-convert) and
// how a host registers them. Modelled on monaco-editor's src/languages/definitions/_.contribution.ts (commit a310cd1,
// MIT license): a language is known at once (id, extensions, aliases), and its configuration and tokenizer are created
// the first time a model uses it (upstream: the lazy loader, run on onLanguage).

using TKCode.Arc.Editor.Standalone;
using TKCode.Arc.Editor.Standalone.Monarch;

namespace TKCode.Arc.Editor.Languages;

/// <summary>Minimal tokenization service set for standalone syntax highlighting without the full editor engine.</summary>
internal sealed class MonarchServices
{
    public MonarchServices()
    {
        LanguageService = new LanguageService();
        TokenizationRegistry = new TokenizationRegistry<ITokenizationSupport>();
        ThemeService = new StandaloneThemeService(TokenizationRegistry);
    }

    public LanguageService LanguageService { get; }

    public TokenizationRegistry<ITokenizationSupport> TokenizationRegistry { get; }

    public StandaloneThemeService ThemeService { get; }
}

/// <summary>A built-in language: its registration, language configuration and Monarch definition.</summary>
internal sealed class BuiltInLanguage(
    LanguageExtensionPoint registration,
    Func<LanguageConfiguration> createConfiguration,
    Func<MonarchLanguage> createMonarchLanguage)
{
    private readonly SyncLock _cacheGate = new();
    private CompiledLexer? _compiledLexer;

    public string Id => Registration.Id;

    public LanguageExtensionPoint Registration { get; } = registration;

    /// <summary>A new copy of the language configuration (brackets, comments, auto-closing pairs, indentation, ...).</summary>
    public LanguageConfiguration CreateConfiguration() => createConfiguration();

    /// <summary>A new copy of the Monarch definition.</summary>
    public MonarchLanguage CreateMonarchLanguage() => createMonarchLanguage();

    /// <summary>The immutable compiled lexer, compiled once and shared across editors and highlighters.</summary>
    internal CompiledLexer GetCompiledLexer()
    {
        if (_compiledLexer is { } cached)
        {
            return cached;
        }

        lock (_cacheGate)
        {
            return _compiledLexer ??= MonarchCompile.Compile(Id, CreateMonarchLanguage());
        }
    }

    /// <summary>
    /// Registers the language's metadata and Monarch tokenizer permanently with <paramref name="services"/> (for
    /// standalone syntax highlighting without language configuration or editor features).
    /// </summary>
    public void RegisterPermanent(MonarchServices services, int maxTokenizationLineLength = MonarchTokenizer.DefaultMaxTokenizationLineLength)
    {
        services.LanguageService.RegisterLanguage(Registration);
        var factory = new LazyTokenizationSupport<ITokenizationSupport>(() =>
        {
            ITokenizationSupport tokenizer = new MonarchTokenizer(
                services.LanguageService, services.ThemeService, services.TokenizationRegistry, Id, GetCompiledLexer(), maxTokenizationLineLength);
            return Task.FromResult<ITokenizationSupport?>(tokenizer);
        });
        services.TokenizationRegistry.RegisterFactory(Id, factory);
    }
}
