// Ported from vscode (src/vs/editor/standalone/common/monarch/monarchLexer.ts, commit b57d5c9e), MIT license.
//
// Differences:
// - The stack element and line state factories are per tokenizer, not upstream's static instances (AGENTS.md: no static
//   mutable state shared between buffers); they are thread-safe, as tokenizers may run off the UI thread. States from two
//   tokenizers still compare by their stacks, as upstream's equals does.
// - The language service and the tokenization registry are given to the tokenizer (IMonarchLanguageService, a
//   TokenizationRegistry instance); maxTokenizationLineLength is a constructor value (upstream: the configuration
//   service's editor.maxTokenizationLineLength, 20000 by default).
// - A rule matches with Regex.Match(line, pos, length) on the slice from pos (see MonarchCompile.cs), not on a copy of
//   the rest of the line.
// - getLoadStatus / embeddedLoaded are left out: embedded languages are resolved through the registry's factories
//   (GetOrCreateAsync), whose change event retokenizes the model as upstream's does.

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Tokens;

namespace TKCode.Arc.Editor.Standalone.Monarch;

/// <summary>What the Monarch tokenizer needs from the language service.</summary>
internal interface IMonarchLanguageService
{
    ILanguageIdCodec LanguageIdCodec { get; }

    string? GetLanguageIdByLanguageName(string languageName);

    string? GetLanguageIdByMimeType(string mimeType);

    bool IsRegisteredLanguageId(string languageId);

    /// <summary>A language is about to be used (upstream: requestBasicLanguageFeatures, which loads its configuration).</summary>
    void RequestBasicLanguageFeatures(string languageId);
}

/// <summary>An element of the state stack.</summary>
internal sealed class MonarchStackElement
{
    private readonly MonarchStackFactories _factories;

    internal MonarchStackElement(MonarchStackFactories factories, MonarchStackElement? parent, string state)
    {
        _factories = factories;
        Parent = parent;
        State = state;
        Depth = (parent?.Depth ?? 0) + 1;
    }

    public MonarchStackElement? Parent { get; }

    public string State { get; }

    public int Depth { get; }

    public static string GetStackElementId(MonarchStackElement? element)
    {
        var result = string.Empty;
        while (element is not null)
        {
            if (result.Length > 0)
            {
                result += "|";
            }

            result += element.State;
            element = element.Parent;
        }

        return result;
    }

    private static bool EqualsCore(MonarchStackElement? a, MonarchStackElement? b)
    {
        while (a is not null && b is not null)
        {
            if (ReferenceEquals(a, b))
            {
                return true;
            }

            if (a.State != b.State)
            {
                return false;
            }

            a = a.Parent;
            b = b.Parent;
        }

        return a is null && b is null;
    }

    public bool Equals(MonarchStackElement other) => EqualsCore(this, other);

    public MonarchStackElement Push(string state) => _factories.CreateStackElement(this, state);

    public MonarchStackElement? Pop() => Parent;

    public MonarchStackElement PopAll()
    {
        var result = this;
        while (result.Parent is not null)
        {
            result = result.Parent;
        }

        return result;
    }

    public MonarchStackElement SwitchTo(string state) => _factories.CreateStackElement(Parent, state);
}

/// <summary>The state of an embedded language.</summary>
internal sealed class EmbeddedLanguageData(string languageId, IState state)
{
    public string LanguageId { get; } = languageId;

    public IState State { get; } = state;

    public bool Equals(EmbeddedLanguageData other) => LanguageId == other.LanguageId && State.Equals(other.State);

    public EmbeddedLanguageData Clone()
    {
        var stateClone = State.Clone();
        // save an object
        if (ReferenceEquals(stateClone, State))
        {
            return this;
        }

        return new EmbeddedLanguageData(LanguageId, State);
    }
}

/// <summary>A tokenizer's line state: the stack and the embedded language's state.</summary>
internal sealed class MonarchLineState : IState
{
    private readonly MonarchStackFactories _factories;

    internal MonarchLineState(MonarchStackFactories factories, MonarchStackElement stack, EmbeddedLanguageData? embeddedLanguageData)
    {
        _factories = factories;
        Stack = stack;
        EmbeddedLanguageData = embeddedLanguageData;
    }

    public MonarchStackElement Stack { get; }

    public EmbeddedLanguageData? EmbeddedLanguageData { get; }

    public IState Clone()
    {
        var embeddedlanguageDataClone = EmbeddedLanguageData?.Clone();
        // save an object
        if (ReferenceEquals(embeddedlanguageDataClone, EmbeddedLanguageData))
        {
            return this;
        }

        return _factories.CreateLineState(Stack, EmbeddedLanguageData);
    }

    public bool Equals(IState other)
    {
        if (other is not MonarchLineState otherState)
        {
            return false;
        }

        if (!Stack.Equals(otherState.Stack))
        {
            return false;
        }

        if (EmbeddedLanguageData is null && otherState.EmbeddedLanguageData is null)
        {
            return true;
        }

        if (EmbeddedLanguageData is null || otherState.EmbeddedLanguageData is null)
        {
            return false;
        }

        return EmbeddedLanguageData.Equals(otherState.EmbeddedLanguageData);
    }
}

/// <summary>Reuses the same stack elements and line states up to a certain depth (upstream's two factories).</summary>
internal sealed class MonarchStackFactories
{
    private const int CacheStackDepth = 5;
    private const int MaxCachedEntries = 2048;

    private readonly record struct StackKey(MonarchStackElement? Parent, string State);

    private readonly ConcurrentDictionary<StackKey, MonarchStackElement> _stackEntries = new();
    private readonly ConcurrentDictionary<MonarchStackElement, MonarchLineState> _lineStateEntries = new();
    private int _stackCount;
    private int _lineStateCount;

    public MonarchStackElement CreateStackElement(MonarchStackElement? parent, string state)
    {
        if (parent is not null && parent.Depth >= CacheStackDepth)
        {
            // no caching above a certain depth
            return new MonarchStackElement(this, parent, state);
        }

        var key = new StackKey(parent, state);
        if (_stackEntries.TryGetValue(key, out var existing))
        {
            return existing;
        }

        var created = new MonarchStackElement(this, parent, state);
        if (Volatile.Read(ref _stackCount) < MaxCachedEntries)
        {
            if (_stackEntries.TryAdd(key, created))
            {
                Interlocked.Increment(ref _stackCount);
                return created;
            }
            if (_stackEntries.TryGetValue(key, out var raced))
            {
                return raced;
            }
        }
        return created;
    }

    public MonarchLineState CreateLineState(MonarchStackElement stack, EmbeddedLanguageData? embeddedLanguageData)
    {
        if (embeddedLanguageData is not null)
        {
            // no caching when embedding
            return new MonarchLineState(this, stack, embeddedLanguageData);
        }

        if (stack.Depth >= CacheStackDepth)
        {
            // no caching above a certain depth
            return new MonarchLineState(this, stack, embeddedLanguageData);
        }

        if (_lineStateEntries.TryGetValue(stack, out var existing))
        {
            return existing;
        }

        var created = new MonarchLineState(this, stack, null);
        if (Volatile.Read(ref _lineStateCount) < MaxCachedEntries)
        {
            if (_lineStateEntries.TryAdd(stack, created))
            {
                Interlocked.Increment(ref _lineStateCount);
                return created;
            }
            if (_lineStateEntries.TryGetValue(stack, out var raced))
            {
                return raced;
            }
        }
        return created;
    }
}

/// <summary>Collects the tokens of a line, as strings or encoded.</summary>
internal interface IMonarchTokensCollector
{
    void EnterLanguage(string languageId);

    void Emit(int startOffset, string type);

    IState NestedLanguageTokenize(string embeddedLanguageLine, bool hasEOL, EmbeddedLanguageData embeddedLanguageData, int offsetDelta);
}

internal sealed class MonarchClassicTokensCollector(TokenizationRegistry<ITokenizationSupport> registry) : IMonarchTokensCollector
{
    private readonly List<Token> _tokens = new();
    private string? _languageId;
    private string? _lastTokenType;
    private string? _lastTokenLanguage;

    public void EnterLanguage(string languageId) => _languageId = languageId;

    public void Emit(int startOffset, string type)
    {
        if (_lastTokenType == type && _lastTokenLanguage == _languageId)
        {
            return;
        }

        _lastTokenType = type;
        _lastTokenLanguage = _languageId;
        _tokens.Add(new Token(startOffset, type, _languageId!));
    }

    public IState NestedLanguageTokenize(string embeddedLanguageLine, bool hasEOL, EmbeddedLanguageData embeddedLanguageData, int offsetDelta)
    {
        var nestedLanguageId = embeddedLanguageData.LanguageId;
        var embeddedModeState = embeddedLanguageData.State;

        var nestedLanguageTokenizationSupport = registry.Get(nestedLanguageId);
        if (nestedLanguageTokenizationSupport is null)
        {
            EnterLanguage(nestedLanguageId);
            Emit(offsetDelta, string.Empty);
            return embeddedModeState;
        }

        var nestedResult = nestedLanguageTokenizationSupport.Tokenize(embeddedLanguageLine, hasEOL, embeddedModeState);
        foreach (var token in nestedResult.Tokens)
        {
            _tokens.Add(offsetDelta != 0 ? new Token(token.Offset + offsetDelta, token.Type, token.Language) : token);
        }

        _lastTokenType = null;
        _lastTokenLanguage = null;
        _languageId = null;
        return nestedResult.EndState;
    }

    public TokenizationResult Finalize(MonarchLineState endState) => new(_tokens, endState);
}

internal sealed class MonarchModernTokensCollector : IMonarchTokensCollector
{
    private IMonarchLanguageService _languageService;
    private TokenizationRegistry<ITokenizationSupport> _registry;
    private TokenTheme _theme;
    private uint[]? _prependTokens;
    private readonly List<uint> _tokens = new(64);
    private LanguageId _currentLanguageId = LanguageId.Null;
    private uint _lastTokenMetadata;
    private string? _lastMatchedType;
    private LanguageId _lastMatchedLanguageId = LanguageId.Null;
    private uint _lastMatchedMetadata;

    // 32-slot direct-mapped reference cache for (_theme, _currentLanguageId, type) -> metadata; avoids
    // ConcurrentDictionary hashing on every emitted token since compiled rule ResolvedToken strings are stable refs.
    private const int TokenCacheSize = 32;
    private const int TokenCacheMask = TokenCacheSize - 1;
    private TokenTheme? _cacheTheme;
    private readonly string?[] _cacheKeys = new string?[TokenCacheSize];
    private readonly LanguageId[] _cacheLangs = new LanguageId[TokenCacheSize];
    private readonly uint[] _cacheValues = new uint[TokenCacheSize];

    public MonarchModernTokensCollector(
        IMonarchLanguageService languageService,
        TokenizationRegistry<ITokenizationSupport> registry,
        TokenTheme theme)
    {
        _languageService = languageService;
        _registry = registry;
        _theme = theme;
    }

    public void Reset(
        IMonarchLanguageService languageService,
        TokenizationRegistry<ITokenizationSupport> registry,
        TokenTheme theme)
    {
        _languageService = languageService;
        _registry = registry;
        _theme = theme;
        if (!ReferenceEquals(_cacheTheme, theme))
        {
            Array.Clear(_cacheKeys);
            _cacheTheme = theme;
        }

        _prependTokens = null;
        _tokens.Clear();
        _currentLanguageId = LanguageId.Null;
        _lastTokenMetadata = 0;
        _lastMatchedType = null;
        _lastMatchedLanguageId = LanguageId.Null;
        _lastMatchedMetadata = 0;
    }

    public void Release()
    {
        _languageService = null!;
        _registry = null!;
        _theme = null!;
        _prependTokens = null;
        _tokens.Clear();
        _lastMatchedType = null;
    }

    public void EnterLanguage(string languageId) =>
        _currentLanguageId = _languageService.LanguageIdCodec.EncodeLanguageId(languageId);

    public void Emit(int startOffset, string type)
    {
        uint metadata;
        if (ReferenceEquals(type, _lastMatchedType) && _currentLanguageId == _lastMatchedLanguageId)
        {
            metadata = _lastMatchedMetadata;
        }
        else
        {
            var slot = RuntimeHelpers.GetHashCode(type) & TokenCacheMask;
            if (ReferenceEquals(_cacheKeys[slot], type) && _cacheLangs[slot] == _currentLanguageId)
            {
                metadata = _cacheValues[slot];
            }
            else
            {
                metadata = _theme.Match(_currentLanguageId, type) | MetadataConsts.BalancedBracketsMask;
                _cacheKeys[slot] = type;
                _cacheLangs[slot] = _currentLanguageId;
                _cacheValues[slot] = metadata;
            }

            _lastMatchedType = type;
            _lastMatchedLanguageId = _currentLanguageId;
            _lastMatchedMetadata = metadata;
        }

        if (_lastTokenMetadata == metadata)
        {
            return;
        }

        _lastTokenMetadata = metadata;
        _tokens.Add((uint)startOffset);
        _tokens.Add(metadata);
    }

    private static uint[] Merge(uint[]? a, List<uint> b, uint[]? c, int cOffsetDelta = 0)
    {
        var aLen = a?.Length ?? 0;
        var bLen = b.Count;
        var cLen = c?.Length ?? 0;

        if (aLen == 0 && bLen == 0 && cLen == 0)
        {
            return [];
        }

        if (aLen == 0 && bLen == 0 && cOffsetDelta == 0)
        {
            return c!;
        }

        if (bLen == 0 && cLen == 0)
        {
            return a!;
        }

        var result = new uint[aLen + bLen + cLen];
        a?.CopyTo(result, 0);
        b.CopyTo(result, aLen);
        if (cLen > 0)
        {
            var cStart = aLen + bLen;
            c!.CopyTo(result, cStart);
            if (cOffsetDelta != 0)
            {
                var delta = (uint)cOffsetDelta;
                for (var i = cStart; i < result.Length; i += 2)
                {
                    result[i] += delta;
                }
            }
        }

        return result;
    }

    public IState NestedLanguageTokenize(string embeddedLanguageLine, bool hasEOL, EmbeddedLanguageData embeddedLanguageData, int offsetDelta)
    {
        var nestedLanguageId = embeddedLanguageData.LanguageId;
        var embeddedModeState = embeddedLanguageData.State;

        var nestedLanguageTokenizationSupport = _registry.Get(nestedLanguageId);
        if (nestedLanguageTokenizationSupport is null)
        {
            EnterLanguage(nestedLanguageId);
            Emit(offsetDelta, string.Empty);
            return embeddedModeState;
        }

        var nestedResult = nestedLanguageTokenizationSupport.TokenizeEncoded(embeddedLanguageLine, hasEOL, embeddedModeState);
        _prependTokens = Merge(_prependTokens, _tokens, nestedResult.Tokens, offsetDelta);
        _tokens.Clear();
        _currentLanguageId = LanguageId.Null;
        _lastTokenMetadata = 0;
        return nestedResult.EndState;
    }

    public EncodedTokenizationResult Finalize(MonarchLineState endState) => new(Merge(_prependTokens, _tokens, null), endState);

    public void CopyTokensTo(List<uint> destination)
    {
        destination.Clear();
        if (_prependTokens is { Length: > 0 } prepend)
        {
            destination.AddRange(prepend);
        }

        if (_tokens.Count > 0)
        {
            destination.AddRange(_tokens);
        }
    }
}

/// <summary>A tokenizer for a compiled Monarch language (upstream's MonarchTokenizer).</summary>
internal sealed class MonarchTokenizer : ITokenizationSupport, IDisposable
{
    /// <summary>Upstream's default of editor.maxTokenizationLineLength.</summary>
    public const int DefaultMaxTokenizationLineLength = 20_000;

    private readonly IMonarchLanguageService _languageService;
    private readonly IStandaloneThemeService _standaloneThemeService;
    private readonly TokenizationRegistry<ITokenizationSupport> _registry;
    private readonly string _languageId;
    private readonly CompiledLexer _lexer;
    private readonly ConcurrentDictionary<string, bool> _embeddedLanguages = new(StringComparer.Ordinal);
    private readonly MonarchStackFactories _factories = new();
    private readonly int _maxTokenizationLineLength;
    private bool _emitting;

    public MonarchTokenizer(
        IMonarchLanguageService languageService,
        IStandaloneThemeService standaloneThemeService,
        TokenizationRegistry<ITokenizationSupport> registry,
        string languageId,
        CompiledLexer lexer,
        int maxTokenizationLineLength = DefaultMaxTokenizationLineLength)
    {
        _languageService = languageService;
        _standaloneThemeService = standaloneThemeService;
        _registry = registry;
        _languageId = languageId;
        _lexer = lexer;
        _maxTokenizationLineLength = maxTokenizationLineLength;

        // Set up listening for embedded modes
        _registry.OnDidChange += HandleRegistryChange;
    }

    public CompiledLexer Lexer => _lexer;

    private void HandleRegistryChange(TokenizationSupportChangedEvent e)
    {
        if (_emitting)
        {
            return;
        }

        var isOneOfMyEmbeddedModes = false;
        foreach (var language in e.ChangedLanguages)
        {
            if (_embeddedLanguages.ContainsKey(language))
            {
                isOneOfMyEmbeddedModes = true;
                break;
            }
        }

        if (isOneOfMyEmbeddedModes)
        {
            _emitting = true;
            try
            {
                _registry.HandleChange([_languageId]);
            }
            finally
            {
                _emitting = false;
            }
        }
    }

    public void Dispose() => _registry.OnDidChange -= HandleRegistryChange;

    public IState GetInitialState()
    {
        var rootState = _factories.CreateStackElement(null, _lexer.Start!);
        return _factories.CreateLineState(rootState, null);
    }

    public TokenizationResult Tokenize(string line, bool hasEOL, IState lineState)
    {
        if (line.Length >= _maxTokenizationLineLength)
        {
            return NullTokenize.Tokenize(_languageId, lineState);
        }

        var tokensCollector = new MonarchClassicTokensCollector(_registry);
        var endLineState = TokenizeCore(line, hasEOL, (MonarchLineState)lineState, tokensCollector);
        return tokensCollector.Finalize(endLineState);
    }

    [ThreadStatic]
    private static MonarchModernTokensCollector? t_modernCollector;

    [ThreadStatic]
    private static MonarchModernTokensCollector? t_modernCollectorNested;

    public EncodedTokenizationResult TokenizeEncoded(string line, bool hasEOL, IState lineState)
    {
        if (line.Length >= _maxTokenizationLineLength)
        {
            return NullTokenize.TokenizeEncoded(_languageService.LanguageIdCodec.EncodeLanguageId(_languageId), lineState);
        }

        var theme = _standaloneThemeService.GetColorTheme().TokenTheme;
        var tokensCollector = RentModernCollector(theme);
        try
        {
            var endLineState = TokenizeCore(line, hasEOL, (MonarchLineState)lineState, tokensCollector);
            return tokensCollector.Finalize(endLineState);
        }
        finally
        {
            ReturnModernCollector(tokensCollector);
        }
    }

    /// <summary>
    /// Zero-allocation variant of <see cref="TokenizeEncoded"/> that writes <c>[startOffset, metadata]</c> pairs into
    /// <paramref name="outputTokens"/> instead of allocating a per-line <see cref="uint"/>[] and result wrapper.
    /// </summary>
    internal IState TokenizeEncodedInto(string line, bool hasEOL, IState lineState, List<uint> outputTokens)
    {
        if (line.Length >= _maxTokenizationLineLength)
        {
            outputTokens.Clear();
            var nullResult = NullTokenize.TokenizeEncoded(_languageService.LanguageIdCodec.EncodeLanguageId(_languageId), lineState);
            outputTokens.AddRange(nullResult.Tokens);
            return nullResult.EndState;
        }

        var theme = _standaloneThemeService.GetColorTheme().TokenTheme;
        var tokensCollector = RentModernCollector(theme);
        try
        {
            var endLineState = TokenizeCore(line, hasEOL, (MonarchLineState)lineState, tokensCollector);
            tokensCollector.CopyTokensTo(outputTokens);
            return endLineState;
        }
        finally
        {
            ReturnModernCollector(tokensCollector);
        }
    }

    private MonarchModernTokensCollector RentModernCollector(TokenTheme theme)
    {
        var tokensCollector = t_modernCollector;
        if (tokensCollector is not null)
        {
            t_modernCollector = null;
            tokensCollector.Reset(_languageService, _registry, theme);
            return tokensCollector;
        }

        if (t_modernCollectorNested is not null)
        {
            tokensCollector = t_modernCollectorNested;
            t_modernCollectorNested = null;
            tokensCollector.Reset(_languageService, _registry, theme);
            return tokensCollector;
        }

        return new MonarchModernTokensCollector(_languageService, _registry, theme);
    }

    private static void ReturnModernCollector(MonarchModernTokensCollector tokensCollector)
    {
        tokensCollector.Release();
        if (t_modernCollector is null)
        {
            t_modernCollector = tokensCollector;
        }
        else if (t_modernCollectorNested is null)
        {
            t_modernCollectorNested = tokensCollector;
        }
    }

    private MonarchLineState TokenizeCore(string line, bool hasEOL, MonarchLineState lineState, IMonarchTokensCollector collector) =>
        lineState.EmbeddedLanguageData is not null
            ? NestedTokenize(line, hasEOL, lineState, 0, collector)
            : MyTokenize(line, hasEOL, lineState, 0, collector);

    private int FindLeavingNestedLanguageOffset(string line, MonarchLineState state)
    {
        if (!_lexer.Tokenizer.TryGetValue(state.Stack.State, out var rules))
        {
            rules = MonarchCommon.FindRules(_lexer, state.Stack.State) // do parent matching
                ?? throw MonarchCommon.CreateError(_lexer, "tokenizer state is not defined: " + state.Stack.State);
        }

        var popOffset = -1;
        var hasEmbeddedPopRule = false;

        foreach (var rule in rules)
        {
            if (rule.Action.IsString || !(rule.Action.NextEmbedded == "@pop" || rule.Action.HasEmbeddedEndInCases))
            {
                continue;
            }

            hasEmbeddedPopRule = true;

            var result = -1;
            foreach (var match in rule.ResolveSearchRegex(state.Stack.State).EnumerateMatches(line.AsSpan()))
            {
                result = match.Index;
                break;
            }

            if (result == -1 || (result != 0 && rule.MatchOnlyAtLineStart))
            {
                continue;
            }

            if (popOffset == -1 || result < popOffset)
            {
                popOffset = result;
            }
        }

        if (!hasEmbeddedPopRule)
        {
            throw MonarchCommon.CreateError(_lexer, "no rule containing nextEmbedded: \"@pop\" in tokenizer embedded state: " + state.Stack.State);
        }

        return popOffset;
    }

    private MonarchLineState NestedTokenize(string line, bool hasEOL, MonarchLineState lineState, int offsetDelta, IMonarchTokensCollector tokensCollector)
    {
        var popOffset = FindLeavingNestedLanguageOffset(line, lineState);

        if (popOffset == -1)
        {
            // tokenization will not leave nested language
            var nestedEndState = tokensCollector.NestedLanguageTokenize(line, hasEOL, lineState.EmbeddedLanguageData!, offsetDelta);
            if (ReferenceEquals(nestedEndState, lineState.EmbeddedLanguageData!.State))
            {
                return lineState;
            }

            return _factories.CreateLineState(lineState.Stack, new EmbeddedLanguageData(lineState.EmbeddedLanguageData!.LanguageId, nestedEndState));
        }

        var nestedLanguageLine = line[..popOffset];
        if (nestedLanguageLine.Length > 0)
        {
            // tokenize with the nested language
            tokensCollector.NestedLanguageTokenize(nestedLanguageLine, false, lineState.EmbeddedLanguageData!, offsetDelta);
        }

        var restOfTheLine = line[popOffset..];
        return MyTokenize(restOfTheLine, hasEOL, lineState, offsetDelta + popOffset, tokensCollector);
    }

    private static string SafeRuleName(CompiledRule? rule) => rule?.Name ?? "(unknown)";

    /// <summary>Zero-allocation match length at <paramref name="pos"/> for rules that need no capture groups.</summary>
    private static int MatchLengthAt(System.Text.RegularExpressions.Regex regex, string line, int pos)
    {
        foreach (var match in regex.EnumerateMatches(line.AsSpan(pos)))
        {
            return match.Index == 0 ? match.Length : -1;
        }

        return -1;
    }

    /// <summary>A rule's match at <paramref name="pos"/> as upstream's matches array (unmatched groups empty).</summary>
    private static string[]? MatchAt(System.Text.RegularExpressions.Regex regex, string line, int pos)
    {
        var match = regex.Match(line, pos, line.Length - pos);
        if (!match.Success)
        {
            return null;
        }

        var groups = match.Groups;
        var result = new string[groups.Count];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = groups[i].Success ? groups[i].Value : string.Empty;
        }

        return result;
    }

    private sealed class GroupMatching(string[] matches, CompiledRule? rule)
    {
        public string[] Matches { get; } = matches;

        public CompiledRule? Rule { get; } = rule;

        public Queue<(CompiledAction Action, string Matched)> Groups { get; } = new();
    }

    private MonarchLineState MyTokenize(string lineWithoutLF, bool hasEOL, MonarchLineState lineState, int offsetDelta, IMonarchTokensCollector tokensCollector)
    {
        tokensCollector.EnterLanguage(_languageId);

        var lineWithoutLFLength = lineWithoutLF.Length;
        var line = hasEOL && _lexer.IncludeLF ? lineWithoutLF + "\n" : lineWithoutLF;
        var lineLength = line.Length;

        var embeddedLanguageData = lineState.EmbeddedLanguageData;
        var stack = lineState.Stack;
        var pos = 0;

        // regular expression group matching
        // these never need cloning or equality since they are only used within a line match
        GroupMatching? groupMatching = null;
        IReadOnlyList<CompiledAction>? spanGroupActions = null;
        CompiledRule? spanGroupRule = null;
        Span<int> spanGroupLengthsInline = stackalloc int[16];
        int[]? spanGroupLengthsOverflow = null;
        var spanGroupIndex = 0;
        var spanGroupCount = 0;

        // See https://github.com/microsoft/monaco-editor/issues/1235
        // Evaluate rules at least once for an empty line
        var forceEvaluation = true;

        // Cache the resolved rule dispatch table for the current state to avoid a dictionary lookup per token.
        string? cachedState = null;
        CompiledStateDispatch? cachedDispatch = null;
        var lineSpan = line.AsSpan();

        while (forceEvaluation || pos < lineLength)
        {
            var pos0 = pos;
            var stackLen0 = stack.Depth;
            var groupLen0 = (spanGroupCount - spanGroupIndex) + (groupMatching?.Groups.Count ?? 0);
            var state = stack.State;

            string[]? matches = null;
            System.Text.RegularExpressions.Match? regexMatch = null;
            string? matched = null;
            var matchedLength = -1;
            CompiledAction? action = null;
            CompiledRule? rule = null;

            string? enteringEmbeddedLanguage = null;

            // check if we need to process group matches first
            if (spanGroupIndex < spanGroupCount)
            {
                matchedLength = spanGroupLengthsOverflow is not null
                    ? spanGroupLengthsOverflow[spanGroupIndex]
                    : spanGroupLengthsInline[spanGroupIndex];
                action = spanGroupActions![spanGroupIndex];
                rule = spanGroupRule;
                spanGroupIndex++;
                if (spanGroupIndex == spanGroupCount)
                {
                    spanGroupActions = null;
                    spanGroupRule = null;
                    spanGroupLengthsOverflow = null;
                    spanGroupIndex = 0;
                    spanGroupCount = 0;
                }
            }
            else if (groupMatching is not null)
            {
                matches = groupMatching.Matches;
                var groupEntry = groupMatching.Groups.Dequeue();
                matched = groupEntry.Matched;
                matchedLength = matched.Length;
                action = groupEntry.Action;
                rule = groupMatching.Rule;

                // cleanup if necessary
                if (groupMatching.Groups.Count == 0)
                {
                    groupMatching = null;
                }
            }
            else
            {
                // otherwise we match on the token stream

                if (!forceEvaluation && pos >= lineLength)
                {
                    // nothing to do
                    break;
                }

                forceEvaluation = false;

                // get the rules for this state
                if (!ReferenceEquals(state, cachedState))
                {
                    if (!_lexer.StateDispatch.TryGetValue(state, out cachedDispatch))
                    {
                        cachedDispatch = MonarchCommon.FindStateDispatch(_lexer, state) // do parent matching
                            ?? throw MonarchCommon.CreateError(_lexer, "tokenizer state is not defined: " + state);
                    }

                    cachedState = state;
                }

                var dispatch = cachedDispatch!;
                var rules = pos < lineLength && line[pos] < 128
                    ? dispatch.AsciiRules[line[pos]]
                    : dispatch.AllRules;

                // try each rule until we match
                for (var r = 0; r < rules.Length; r++)
                {
                    var candidate = rules[r];
                    if (pos == 0 || !candidate.MatchOnlyAtLineStart)
                    {
                        if (!candidate.Action.NeedsMatches)
                        {
                            var len = candidate.FastMatcher is { } fast
                                ? fast(lineSpan.Slice(pos))
                                : MatchLengthAt(candidate.ResolveRegex(state), line, pos);
                            if (len >= 0)
                            {
                                matchedLength = len;
                                action = candidate.Action;
                                rule = candidate;
                                break;
                            }
                        }
                        else if (candidate.Action.GroupUsesSpan)
                        {
                            var m = candidate.ResolveRegex(state).Match(line, pos, line.Length - pos);
                            if (m.Success)
                            {
                                regexMatch = m;
                                matchedLength = m.Length;
                                action = candidate.Action;
                                rule = candidate;
                                break;
                            }
                        }
                        else
                        {
                            matches = MatchAt(candidate.ResolveRegex(state), line, pos);
                            if (matches is not null)
                            {
                                matched = matches[0];
                                matchedLength = matched.Length;
                                action = candidate.Action;
                                rule = candidate;
                                break;
                            }
                        }
                    }
                }
            }

            // We matched 'rule' with 'matches' (or span slice [pos0, pos0 + matchedLength)) and 'action'
            if (action is null)
            {
                // bad: we didn't match anything, and there is no action to take
                // we need to advance the stream or we get progress trouble
                matchedLength = pos < lineLength ? 1 : 0;
                action = CompiledAction.FromString(_lexer.DefaultToken);
            }

            // advance stream
            pos += matchedLength;

            // maybe call action function (used for 'cases')
            while (!action.IsString && (action.SpanTest is not null || action.Test is not null))
            {
                if (action.SpanTest is { } spanTest)
                {
                    var span = matched is not null ? matched.AsSpan() : line.AsSpan(pos0, matchedLength);
                    action = spanTest(span, state, pos == lineLength);
                }
                else
                {
                    if (matched is null)
                    {
                        matched = matchedLength > 0 ? line.Substring(pos0, matchedLength) : string.Empty;
                    }

                    matches ??= [matched];
                    action = action.Test!(matched, matches, state, pos == lineLength);
                }
            }

            // set the result: either a string or an array of actions
            string? resultString = null;
            string? resolvedToken = action.ResolvedToken;
            IReadOnlyList<CompiledAction>? resultGroup = null;
            if (action.IsString)
            {
                resultString = action.Text;
            }
            else if (action.Group is { } group)
            {
                resultGroup = group;
            }
            else if (action.Token is not null)
            {
                // do $n replacements?
                if (action.SpanTokenResolver is { } spanTokenResolver)
                {
                    var span = matched is not null ? matched.AsSpan() : line.AsSpan(pos0, matchedLength);
                    resolvedToken = spanTokenResolver(span);
                    resultString = resolvedToken;
                }
                else if (action.TokenSubst)
                {
                    if (matched is null)
                    {
                        matched = matchedLength > 0 ? line.Substring(pos0, matchedLength) : string.Empty;
                    }

                    matches ??= [matched];
                    resultString = MonarchCommon.SubstituteMatches(_lexer, action.Token, matched, matches, state);
                }
                else
                {
                    resultString = action.Token;
                }

                // enter embedded language?
                if (!string.IsNullOrEmpty(action.NextEmbedded))
                {
                    if (action.NextEmbedded == "@pop")
                    {
                        if (embeddedLanguageData is null)
                        {
                            throw MonarchCommon.CreateError(_lexer, "cannot pop embedded language if not inside one");
                        }

                        embeddedLanguageData = null;
                    }
                    else if (embeddedLanguageData is not null)
                    {
                        throw MonarchCommon.CreateError(_lexer, "cannot enter embedded language from within an embedded language");
                    }
                    else if (action.NextEmbedded.IndexOf('$') >= 0)
                    {
                        if (matched is null)
                        {
                            matched = matchedLength > 0 ? line.Substring(pos0, matchedLength) : string.Empty;
                        }

                        matches ??= [matched];
                        enteringEmbeddedLanguage = MonarchCommon.SubstituteMatches(_lexer, action.NextEmbedded, matched, matches, state);
                    }
                    else
                    {
                        enteringEmbeddedLanguage = action.NextEmbedded;
                    }
                }

                // state transformations
                if (action.GoBack is { } goBack && goBack != 0)
                {
                    // back up the stream..
                    pos = Math.Max(0, pos - goBack);
                }

                if (!string.IsNullOrEmpty(action.SwitchTo))
                {
                    var nextState = action.SwitchTo.IndexOf('$') >= 0
                        ? MonarchCommon.SubstituteMatches(_lexer, action.SwitchTo, matched ?? (matchedLength > 0 ? line.Substring(pos0, matchedLength) : string.Empty), matches ?? [matched ?? (matchedLength > 0 ? line.Substring(pos0, matchedLength) : string.Empty)], state)
                        : action.SwitchTo; // switch state without a push...
                    if (nextState.Length > 0 && nextState[0] == '@')
                    {
                        nextState = nextState[1..]; // peel off starting '@'
                    }

                    if (MonarchCommon.FindRules(_lexer, nextState) is null)
                    {
                        throw MonarchCommon.CreateError(_lexer, "trying to switch to a state '" + nextState + "' that is undefined in rule: " + SafeRuleName(rule));
                    }

                    stack = stack.SwitchTo(nextState);
                }
                else if (!string.IsNullOrEmpty(action.Next))
                {
                    if (action.Next == "@push")
                    {
                        if (stack.Depth >= _lexer.MaxStack)
                        {
                            throw MonarchCommon.CreateError(_lexer, "maximum tokenizer stack size reached: [" + stack.State + "," + stack.Parent!.State + ",...]");
                        }

                        stack = stack.Push(state);
                    }
                    else if (action.Next == "@pop")
                    {
                        if (stack.Depth <= 1)
                        {
                            throw MonarchCommon.CreateError(_lexer, "trying to pop an empty stack in rule: " + SafeRuleName(rule));
                        }

                        stack = stack.Pop()!;
                    }
                    else if (action.Next == "@popall")
                    {
                        stack = stack.PopAll();
                    }
                    else
                    {
                        var nextState = action.Next.IndexOf('$') >= 0
                            ? MonarchCommon.SubstituteMatches(_lexer, action.Next, matched ?? (matchedLength > 0 ? line.Substring(pos0, matchedLength) : string.Empty), matches ?? [matched ?? (matchedLength > 0 ? line.Substring(pos0, matchedLength) : string.Empty)], state)
                            : action.Next;
                        if (nextState.Length > 0 && nextState[0] == '@')
                        {
                            nextState = nextState[1..]; // peel off starting '@'
                        }

                        if (MonarchCommon.FindRules(_lexer, nextState) is null)
                        {
                            throw MonarchCommon.CreateError(_lexer, "trying to set a next state '" + nextState + "' that is undefined in rule: " + SafeRuleName(rule));
                        }

                        stack = stack.Push(nextState);
                    }
                }

                if (!string.IsNullOrEmpty(action.Log))
                {
                    if (matched is null)
                    {
                        matched = matchedLength > 0 ? line.Substring(pos0, matchedLength) : string.Empty;
                    }

                    matches ??= [matched];
                    MonarchCommon.Log(_lexer, _lexer.LanguageId + ": " + MonarchCommon.SubstituteMatches(_lexer, action.Log, matched, matches, state));
                }
            }

            // check result
            if (resultString is null && resultGroup is null)
            {
                throw MonarchCommon.CreateError(_lexer, "lexer rule has no well-defined action in rule: " + SafeRuleName(rule));
            }

            MonarchLineState ComputeNewStateForEmbeddedLanguage(string entering)
            {
                // support language names, mime types, and language ids
                var languageId =
                    _languageService.GetLanguageIdByLanguageName(entering)
                    ?? _languageService.GetLanguageIdByMimeType(entering)
                    ?? entering;

                var nestedData = GetNestedEmbeddedLanguageData(languageId);

                if (pos < lineLength)
                {
                    // there is content from the embedded language on this line
                    var restOfLine = pos < lineWithoutLF.Length ? lineWithoutLF[pos..] : string.Empty;
                    return NestedTokenize(restOfLine, hasEOL, _factories.CreateLineState(stack, nestedData), offsetDelta + pos, tokensCollector);
                }

                return _factories.CreateLineState(stack, nestedData);
            }

            // is the result a group match?
            if (resultGroup is not null)
            {
                if ((spanGroupIndex < spanGroupCount) || (groupMatching is not null && groupMatching.Groups.Count > 0))
                {
                    throw MonarchCommon.CreateError(_lexer, "groups cannot be nested: " + SafeRuleName(rule));
                }

                if (action.GroupUsesSpan && regexMatch is not null)
                {
                    var groups = regexMatch.Groups;
                    if (groups.Count != resultGroup.Count + 1)
                    {
                        throw MonarchCommon.CreateError(_lexer, "matched number of groups does not match the number of actions in rule: " + SafeRuleName(rule));
                    }

                    var targetLengths = resultGroup.Count <= spanGroupLengthsInline.Length
                        ? spanGroupLengthsInline
                        : (spanGroupLengthsOverflow = new int[resultGroup.Count]).AsSpan();

                    var totalLen = 0;
                    for (var i = 0; i < resultGroup.Count; i++)
                    {
                        var g = groups[i + 1];
                        var gLen = g.Success ? g.Length : 0;
                        targetLengths[i] = gLen;
                        totalLen += gLen;
                    }

                    if (totalLen != matchedLength)
                    {
                        throw MonarchCommon.CreateError(_lexer, "with groups, all characters should be matched in consecutive groups in rule: " + SafeRuleName(rule));
                    }

                    spanGroupActions = resultGroup;
                    spanGroupRule = rule;
                    spanGroupIndex = 0;
                    spanGroupCount = resultGroup.Count;
                    pos -= matchedLength;
                    // call recursively to initiate first result match
                    continue;
                }

                matches ??= [matched ?? string.Empty];
                if (matches.Length != resultGroup.Count + 1)
                {
                    throw MonarchCommon.CreateError(_lexer, "matched number of groups does not match the number of actions in rule: " + SafeRuleName(rule));
                }

                var totalLenLegacy = 0;
                for (var i = 1; i < matches.Length; i++)
                {
                    totalLenLegacy += matches[i].Length;
                }

                if (totalLenLegacy != matchedLength)
                {
                    throw MonarchCommon.CreateError(_lexer, "with groups, all characters should be matched in consecutive groups in rule: " + SafeRuleName(rule));
                }

                groupMatching = new GroupMatching(matches, rule);
                for (var i = 0; i < resultGroup.Count; i++)
                {
                    groupMatching.Groups.Enqueue((resultGroup[i], matches[i + 1]));
                }

                pos -= matchedLength;
                // call recursively to initiate first result match
                continue;
            }

            // regular result
            var result = resultString!;

            // check for '@rematch'
            if (result == "@rematch")
            {
                pos -= matchedLength;
                matched = string.Empty; // better set the next state too..
                matchedLength = 0;
                matches = null;
                result = string.Empty;
                resolvedToken = string.Empty;

                // Even though `@rematch` was specified, if `nextEmbedded` also specified,
                // a state transition should occur.
                if (enteringEmbeddedLanguage is not null)
                {
                    return ComputeNewStateForEmbeddedLanguage(enteringEmbeddedLanguage);
                }
            }

            // check progress
            if (matchedLength == 0)
            {
                var currentGroupLen = (spanGroupCount - spanGroupIndex) + (groupMatching?.Groups.Count ?? 0);
                if (lineLength == 0 || stackLen0 != stack.Depth || state != stack.State || currentGroupLen != groupLen0)
                {
                    continue;
                }

                throw MonarchCommon.CreateError(_lexer, "no progress in tokenizer in rule: " + SafeRuleName(rule));
            }

            // return the result (and check for brace matching)
            string tokenType;
            if (resolvedToken is not null)
            {
                tokenType = resolvedToken;
            }
            else if (result.StartsWith("@brackets", StringComparison.Ordinal))
            {
                var matchedSpan = matched is not null ? matched.AsSpan() : line.AsSpan(pos0, matchedLength);
                var bracket = FindBracket(_lexer, matchedSpan)
                    ?? throw MonarchCommon.CreateError(_lexer, "@brackets token returned but no bracket defined as: " + matchedSpan.ToString());
                if (result.Length == "@brackets".Length)
                {
                    tokenType = MonarchCommon.Sanitize(bracket.Token);
                }
                else
                {
                    tokenType = MonarchCommon.Sanitize(bracket.Token + result["@brackets".Length..]);
                }
            }
            else
            {
                var token = result.Length == 0 ? string.Empty : result + _lexer.TokenPostfix;
                tokenType = MonarchCommon.Sanitize(token);
            }

            if (pos0 < lineWithoutLFLength)
            {
                tokensCollector.Emit(pos0 + offsetDelta, tokenType);
            }

            if (enteringEmbeddedLanguage is not null)
            {
                return ComputeNewStateForEmbeddedLanguage(enteringEmbeddedLanguage);
            }
        }

        if (ReferenceEquals(stack, lineState.Stack) && ReferenceEquals(embeddedLanguageData, lineState.EmbeddedLanguageData))
        {
            return lineState;
        }

        return _factories.CreateLineState(stack, embeddedLanguageData);
    }

    private EmbeddedLanguageData GetNestedEmbeddedLanguageData(string languageId)
    {
        if (!_languageService.IsRegisteredLanguageId(languageId))
        {
            return new EmbeddedLanguageData(languageId, NullState.Instance);
        }

        var tokenizationSupport = _registry.Get(languageId);
        if (tokenizationSupport is null)
        {
            if (languageId != _languageId)
            {
                // Fire language loading event
                _languageService.RequestBasicLanguageFeatures(languageId);
                _ = _registry.GetOrCreateAsync(languageId);
                _embeddedLanguages[languageId] = true;
            }

            tokenizationSupport = _registry.Get(languageId);
        }
        else if (languageId != _languageId && !_embeddedLanguages.ContainsKey(languageId) && _embeddedLanguages.TryAdd(languageId, true))
        {
            _languageService.RequestBasicLanguageFeatures(languageId);
        }

        if (tokenizationSupport is not null)
        {
            return new EmbeddedLanguageData(languageId, tokenizationSupport.GetInitialState());
        }

        return new EmbeddedLanguageData(languageId, NullState.Instance);
    }

    /// <summary>Searches for a bracket in the 'brackets' attribute that matches the input.</summary>
    private static (string Token, MonarchBracket BracketType)? FindBracket(CompiledLexer lexer, ReadOnlySpan<char> matched)
    {
        if (matched.IsEmpty)
        {
            return null;
        }

        var comparison = lexer.IgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var brackets = lexer.Brackets;
        for (var i = 0; i < brackets.Count; i++)
        {
            var bracket = brackets[i];
            if (matched.Equals(bracket.Open, comparison))
            {
                return (bracket.Token, MonarchBracket.Open);
            }

            if (matched.Equals(bracket.Close, comparison))
            {
                return (bracket.Token, MonarchBracket.Close);
            }
        }

        return null;
    }
}
