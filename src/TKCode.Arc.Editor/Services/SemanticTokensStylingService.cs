// Ported from vscode (src/vs/editor/common/services/semanticTokensStylingService.ts and the getTokenStyleMetadata /
// semanticHighlighting members of StandaloneTheme in src/vs/editor/standalone/browser/standaloneThemeService.ts, commit
// b57d5c9e), MIT license.
//
// Differences:
//  - the cache is a ConditionalWeakTable per provider (upstream's WeakMap), cleared when the theme changes;
//  - the service is an instance per editor (upstream: a singleton), told the model's language id codec when styling is
//    created;
//  - the standalone theme's semantic rules are its token rules: a semantic token "type.modifier1.modifier2" is matched
//    against the theme's trie as upstream's tokenTheme._match does, so a rule such as { token: "variable.readonly" }
//    styles readonly variables; the adapter is StandaloneSemanticTokensThemeService. Upstream's standalone theme never
//    asks for semantic highlighting (semanticHighlighting = false); the adapter takes it as an option.

using System.Runtime.CompilerServices;
using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Standalone;
using TKCode.Arc.Editor.Tokens;

namespace TKCode.Arc.Editor.Services;

/// <summary>Creates and caches the styling of each semantic tokens provider (upstream's ISemanticTokensStylingService).</summary>
internal sealed class SemanticTokensStylingService : IDisposable
{
    private readonly ISemanticTokensThemeService _themeService;
    private readonly Action<string>? _log;
    private ConditionalWeakTable<object, SemanticTokensProviderStyling> _caches = new();

    public SemanticTokensStylingService(ISemanticTokensThemeService themeService, Action<string>? log = null)
    {
        _themeService = themeService;
        _log = log;
        _themeService.DidColorThemeChange += OnThemeChanged;
    }

    /// <summary>The theme the stylings read.</summary>
    public ISemanticTokensThemeService ThemeService => _themeService;

    private void OnThemeChanged() => _caches = new ConditionalWeakTable<object, SemanticTokensProviderStyling>();

    public SemanticTokensProviderStyling GetStyling(IDocumentSemanticTokensProvider provider, ILanguageIdCodec languageIdCodec) =>
        GetStyling(provider, provider.GetLegend, languageIdCodec);

    public SemanticTokensProviderStyling GetStyling(IDocumentRangeSemanticTokensProvider provider, ILanguageIdCodec languageIdCodec) =>
        GetStyling(provider, provider.GetLegend, languageIdCodec);

    private SemanticTokensProviderStyling GetStyling(object provider, Func<SemanticTokensLegend> getLegend, ILanguageIdCodec languageIdCodec)
    {
        if (!_caches.TryGetValue(provider, out var styling))
        {
            styling = new SemanticTokensProviderStyling(getLegend(), _themeService, languageIdCodec, _log);
            _caches.AddOrUpdate(provider, styling);
        }

        return styling;
    }

    public void Dispose() => _themeService.DidColorThemeChange -= OnThemeChanged;
}

/// <summary>A standalone theme as semantic tokens see it (upstream: StandaloneTheme's getTokenStyleMetadata).</summary>
internal sealed class StandaloneSemanticTokensTheme(IStandaloneTheme theme, bool semanticHighlighting) : ISemanticTokensColorTheme
{
    public bool SemanticHighlighting { get; } = semanticHighlighting;

    public TokenStyle? GetTokenStyleMetadata(string type, IReadOnlyList<string> modifiers, string modelLanguage)
    {
        var tokenTheme = theme.TokenTheme;
        var defaultRule = tokenTheme.DefaultRule;

        var typeMatch = ResolveTypeStyle(tokenTheme, defaultRule, type, modifiers, modelLanguage);

        // Apply standalone wildcard modifier rules (e.g. `*.deprecated`), which can style any token even if the base
        // token type has no rule of its own.
        var hasWildcardModifier = false;
        var wildcardForeground = ColorId.None;
        var wildcardFontStyle = FontStyle.None;
        for (var i = 0; i < modifiers.Count; i++)
        {
            if (TryMatchModifierRule(tokenTheme, "*", modifiers[i], modelLanguage, out var modRule))
            {
                hasWildcardModifier = true;
                if (modRule.Foreground != defaultRule.Foreground)
                {
                    wildcardForeground = modRule.Foreground;
                }

                wildcardFontStyle |= modRule.FontStyle;
            }
        }

        if (typeMatch is null && !hasWildcardModifier)
        {
            return null;
        }

        if (typeMatch is null)
        {
            return new TokenStyle(
                wildcardForeground != ColorId.None ? (int)wildcardForeground : null,
                Bold: (wildcardFontStyle & FontStyle.Bold) != 0 ? true : null,
                Italic: (wildcardFontStyle & FontStyle.Italic) != 0 ? true : null,
                Underline: (wildcardFontStyle & FontStyle.Underline) != 0 ? true : null,
                Strikethrough: (wildcardFontStyle & FontStyle.Strikethrough) != 0 ? true : null);
        }

        var (baseForeground, baseFontStyle, hasExplicitForeground) = typeMatch.Value;
        var foreground = wildcardForeground != ColorId.None
            ? (int?)wildcardForeground
            : hasExplicitForeground
                ? (int)baseForeground
                : null;
        var fontStyle = baseFontStyle | wildcardFontStyle;
        if (!hasExplicitForeground && wildcardForeground == ColorId.None)
        {
            return new TokenStyle(
                null,
                Bold: (fontStyle & FontStyle.Bold) != 0 ? true : null,
                Italic: (fontStyle & FontStyle.Italic) != 0 ? true : null,
                Underline: (fontStyle & FontStyle.Underline) != 0 ? true : null,
                Strikethrough: (fontStyle & FontStyle.Strikethrough) != 0 ? true : null);
        }

        return new TokenStyle(
            foreground,
            Bold: (fontStyle & FontStyle.Bold) != 0,
            Italic: (fontStyle & FontStyle.Italic) != 0,
            Underline: (fontStyle & FontStyle.Underline) != 0,
            Strikethrough: (fontStyle & FontStyle.Strikethrough) != 0);
    }

    private static (ColorId Foreground, FontStyle FontStyle, bool HasExplicitForeground)? ResolveTypeStyle(
        TokenTheme tokenTheme,
        ThemeTrieElementRule defaultRule,
        string type,
        IReadOnlyList<string> modifiers,
        string modelLanguage)
    {
        var candidate = type;
        while (candidate is not null)
        {
            if (TryResolveForCandidate(tokenTheme, defaultRule, candidate, modifiers, modelLanguage, out var resolved))
            {
                return resolved;
            }

            candidate = TryGetSuperType(candidate);
        }

        return null;
    }

    private static bool TryResolveForCandidate(
        TokenTheme tokenTheme,
        ThemeTrieElementRule defaultRule,
        string candidateType,
        IReadOnlyList<string> modifiers,
        string modelLanguage,
        out (ColorId Foreground, FontStyle FontStyle, bool HasExplicitForeground) resolved)
    {
        var typeSegments = CountSegments(candidateType);

        // First check if the full `type.mod1.mod2...` chain has an exact compound rule (most specific).
        if (modifiers.Count > 1)
        {
            var compound = candidateType + "." + string.Join('.', modifiers);
            var minCompoundDepth = typeSegments + modifiers.Count;
            if (TryMatchExact(tokenTheme, compound, modelLanguage, minCompoundDepth, out var compoundRule))
            {
                resolved = (compoundRule.Foreground, compoundRule.FontStyle, true);
                return true;
            }
        }

        // Check the base type rule (`type` or `type.<language>`).
        var hasBare = TryMatchExact(tokenTheme, candidateType, modelLanguage, typeSegments, out var bareRule);
        var inheritedForeground = hasBare ? bareRule.Foreground : defaultRule.Foreground;

        // Check individual modifier rules (`type.<mod>` or `type.<mod>.<language>`) regardless of modifier order.
        var hasModifier = false;
        var foreground = hasBare ? bareRule.Foreground : ColorId.None;
        var fontStyle = hasBare ? bareRule.FontStyle : FontStyle.None;
        for (var i = 0; i < modifiers.Count; i++)
        {
            if (TryMatchModifierRule(tokenTheme, candidateType, modifiers[i], modelLanguage, out var modRule))
            {
                hasModifier = true;
                if (modRule.Foreground != inheritedForeground)
                {
                    foreground = modRule.Foreground;
                }

                fontStyle |= modRule.FontStyle;
            }
        }

        if (!hasBare && !hasModifier)
        {
            resolved = default;
            return false;
        }

        if (hasBare)
        {
            resolved = (foreground, fontStyle, true);
            return true;
        }

        // Only `type.<mod>` matched (no bare `type` rule): preserve syntax foreground if the modifier only sets font style.
        resolved = (foreground, fontStyle, foreground != ColorId.None);
        return true;
    }

    private static bool TryMatchModifierRule(
        TokenTheme tokenTheme,
        string prefix,
        string modifier,
        string modelLanguage,
        out ThemeTrieElementRule rule)
    {
        var key = prefix + "." + modifier;
        var minDepth = CountSegments(prefix) + 1;
        return TryMatchExact(tokenTheme, key, modelLanguage, minDepth, out rule);
    }

    private static bool TryMatchExact(
        TokenTheme tokenTheme,
        string token,
        string modelLanguage,
        int minDepth,
        out ThemeTrieElementRule rule)
    {
        if (!string.IsNullOrEmpty(modelLanguage)
            && tokenTheme.TryMatchRule(token + "." + modelLanguage, out var langRule, out var langDepth)
            && langDepth >= minDepth + 1)
        {
            rule = langRule;
            return true;
        }

        if (tokenTheme.TryMatchRule(token, out var directRule, out var directDepth) && directDepth >= minDepth)
        {
            rule = directRule;
            return true;
        }

        rule = default!;
        return false;
    }

    private static int CountSegments(string token)
    {
        var count = 1;
        for (var i = 0; i < token.Length; i++)
        {
            if (token[i] == '.')
            {
                count++;
            }
        }

        return count;
    }

    // Standard LSP + common language-server super-type fallback chain (after VS Code's tokenClassificationRegistry):
    // used only when the active theme has no explicit rule for the more specific token type.
    private static string? TryGetSuperType(string type) => type switch
    {
        "recordClass" => "class",
        "recordStruct" => "struct",
        "class" or "struct" or "interface" or "enum" or "typeParameter" or "delegate" or "typeAlias" or "union" or "builtinType" or "concept" or "selfTypeKeyword" => "type",
        "extensionMethod" => "method",
        "method" or "macro" => "function",
        "field" => "property",
        "property" or "parameter" or "local" or "selfParameter" or "clsParameter" or "selfKeyword" or "constParameter" => "variable",
        "enumMember" => "constant",
        "controlKeyword" => "keyword.flow",
        "keyword.flow" or "modifier" or "preprocessorKeyword" => "keyword",
        "decorator" or "attribute" or "builtinAttribute" => "annotation",
        "stringVerbatim" or "stringEscapeCharacter" or "escapeSequence" => "string",
        "xmlDocCommentName" => "tag",
        _ => null,
    };
}

/// <summary>The standalone theme service as semantic tokens see it.</summary>
internal sealed class StandaloneSemanticTokensThemeService : ISemanticTokensThemeService, IDisposable
{
    private readonly StandaloneThemeService _themeService;

    public StandaloneSemanticTokensThemeService(StandaloneThemeService themeService)
    {
        _themeService = themeService;
        _themeService.DidColorThemeChange += OnThemeChanged;
    }

    public event Action? DidColorThemeChange;

    /// <summary>
    /// Upstream's standalone theme answers false; an editor may ask for semantic highlighting by theme here. A change
    /// is announced as a theme change.
    /// </summary>
    public bool ThemeSemanticHighlighting
    {
        get => _themeSemanticHighlighting;
        set
        {
            if (_themeSemanticHighlighting != value)
            {
                _themeSemanticHighlighting = value;
                DidColorThemeChange?.Invoke();
            }
        }
    }

    private bool _themeSemanticHighlighting;

    public ISemanticTokensColorTheme GetColorTheme() => new StandaloneSemanticTokensTheme(_themeService.GetColorTheme(), ThemeSemanticHighlighting);

    private void OnThemeChanged(StandaloneTheme theme) => DidColorThemeChange?.Invoke();

    public void Dispose() => _themeService.DidColorThemeChange -= OnThemeChanged;
}
