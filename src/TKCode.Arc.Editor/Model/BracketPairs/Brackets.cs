// Ported from vscode (src/vs/editor/common/model/bracketPairsTextModelPart/bracketPairsTree/brackets.ts, commit
// b57d5c9e), MIT license.
//
// Differences: the regular expression is a .NET Regex with ECMAScript (\b is ASCII-based, as in JavaScript) and
// IgnoreCase; it has no global state (upstream resets lastIndex before each use).

using System.Buffers;
using System.Text.RegularExpressions;
using TKCode.Arc.Editor.Languages;
using static TKCode.Arc.Editor.Model.BracketPairs.LengthHelpers;
using Token = TKCode.Arc.Editor.Model.BracketPairs.Token;

namespace TKCode.Arc.Editor.Model.BracketPairs;

/// <summary>The bracket tokens of one language, by their text in lower case.</summary>
internal sealed class BracketTokens
{
    private static readonly Regex s_startsWithWord = new(@"^[\w ]+", RegexOptions.ECMAScript | RegexOptions.CultureInvariant);
    private static readonly Regex s_endsWithWord = new(@"[\w ]+$", RegexOptions.ECMAScript | RegexOptions.CultureInvariant);

    private readonly Dictionary<string, Token> _map;
    private readonly SearchValues<char>? _singleCharSearchValues;
    private readonly Token?[]? _singleCharTokens;
    private bool _hasRegExp;
    private Regex? _regExpGlobal;

    public BracketTokens(Dictionary<string, Token> map)
    {
        if (ReferenceEquals(map.Comparer, StringComparer.OrdinalIgnoreCase))
        {
            _map = map;
        }
        else
        {
            _map = new Dictionary<string, Token>(map.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var (key, token) in map)
            {
                _map[key] = token;
            }
        }

        if (_map.Count > 0)
        {
            var allSingleNonWordAscii = true;
            foreach (var key in _map.Keys)
            {
                if (key.Length != 1 || key[0] >= 128 || s_startsWithWord.IsMatch(key))
                {
                    allSingleNonWordAscii = false;
                    break;
                }
            }

            if (allSingleNonWordAscii)
            {
                var chars = new char[_map.Count];
                var table = new Token?[128];
                var idx = 0;
                foreach (var (key, token) in _map)
                {
                    var c = key[0];
                    chars[idx++] = c;
                    table[c] = token;
                }

                _singleCharSearchValues = SearchValues.Create(chars);
                _singleCharTokens = table;
            }
        }
    }

    public static BracketTokens CreateFromLanguage(ResolvedLanguageConfiguration configuration, DenseKeyProvider<string> denseKeyProvider)
    {
        int GetId(BracketKindBase bracketInfo) => denseKeyProvider.GetKey($"{bracketInfo.LanguageId}:::{bracketInfo.BracketText}");

        var map = new Dictionary<string, Token>(StringComparer.OrdinalIgnoreCase);
        foreach (var openingBracket in configuration.BracketsNew.OpeningBrackets)
        {
            var length = ToLength(0, openingBracket.BracketText.Length);
            var openingTextId = GetId(openingBracket);
            var bracketIds = SmallImmutableSet<int>.GetEmpty().Add(openingTextId, IdentityKeyProvider.Instance);
            map[openingBracket.BracketText] = new Token(
                length,
                TokenKind.OpeningBracket,
                openingTextId,
                bracketIds,
                BracketAstNode.Create(length, openingBracket, bracketIds));
        }

        foreach (var closingBracket in configuration.BracketsNew.ClosingBrackets)
        {
            var length = ToLength(0, closingBracket.BracketText.Length);
            var bracketIds = SmallImmutableSet<int>.GetEmpty();
            var closingBrackets = closingBracket.GetOpeningBrackets();
            foreach (var bracket in closingBrackets)
            {
                bracketIds = bracketIds.Add(GetId(bracket), IdentityKeyProvider.Instance);
            }

            map[closingBracket.BracketText] = new Token(
                length,
                TokenKind.ClosingBracket,
                GetId(closingBrackets[0]),
                bracketIds,
                BracketAstNode.Create(length, closingBracket, bracketIds));
        }

        return new BracketTokens(map);
    }

    internal static Regex CreateRegex(string pattern) =>
        new(pattern, RegexOptions.ECMAScript | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, JsRegex.MatchTimeout);

    public string? GetRegExpStr()
    {
        if (IsEmpty)
        {
            return null;
        }

        var keys = _map.Keys.ToList();
        keys.Sort(StringComparer.Ordinal);
        keys.Reverse();
        return string.Join("|", keys.Select(PrepareBracketForRegExp));
    }

    /// <summary>Returns null if there is no such regexp (because there are no brackets).</summary>
    public Regex? RegExpGlobal
    {
        get
        {
            if (!_hasRegExp)
            {
                var regExpStr = GetRegExpStr();
                _regExpGlobal = regExpStr is not null ? CreateRegex(regExpStr) : null;
                _hasRegExp = true;
            }

            return _regExpGlobal;
        }
    }

    public Token? GetToken(string value) => _map.GetValueOrDefault(value);

    public Token? GetToken(ReadOnlySpan<char> value)
    {
#if NET9_0_OR_GREATER
        return _map.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(value, out var token) ? token : null;
#else
        return _map.GetValueOrDefault(value.ToString());
#endif
    }

    /// <summary>
    /// Finds the first bracket token in <paramref name="span"/> without allocating a <see cref="Match"/> or substring.
    /// Uses SIMD <see cref="SearchValues{T}"/> when all brackets are single non-word ASCII punctuation characters.
    /// </summary>
    public bool TryFindNextBracket(ReadOnlySpan<char> span, out int relativeIndex, out Token? token)
    {
        if (_singleCharSearchValues is { } searchValues)
        {
            var idx = span.IndexOfAny(searchValues);
            if (idx >= 0)
            {
                relativeIndex = idx;
                token = _singleCharTokens![span[idx]];
                return token is not null;
            }

            relativeIndex = -1;
            token = null;
            return false;
        }

        if (RegExpGlobal is { } regexp)
        {
            foreach (var match in regexp.EnumerateMatches(span))
            {
                var found = GetToken(span.Slice(match.Index, match.Length));
                if (found is not null)
                {
                    relativeIndex = match.Index;
                    token = found;
                    return true;
                }
            }
        }

        relativeIndex = -1;
        token = null;
        return false;
    }

    public string? FindClosingTokenText(SmallImmutableSet<int> openingBracketIds)
    {
        foreach (var (closingText, info) in _map)
        {
            if (info.Kind == TokenKind.ClosingBracket && info.BracketIds.Intersects(openingBracketIds))
            {
                return closingText;
            }
        }

        return null;
    }

    public bool IsEmpty => _map.Count == 0;

    private static string PrepareBracketForRegExp(string str)
    {
        var escaped = SearchHelpers.EscapeRegExpCharacters(str);
        // These bracket pair delimiters start or end with letters
        // see https://github.com/microsoft/vscode/issues/132162 https://github.com/microsoft/vscode/issues/150440
        if (s_startsWithWord.IsMatch(str))
        {
            escaped = "\\b" + escaped;
        }

        if (s_endsWithWord.IsMatch(str))
        {
            escaped += "\\b";
        }

        return escaped;
    }
}

/// <summary>The bracket tokens of every language, created on first use.</summary>
internal sealed class LanguageAgnosticBracketTokens(DenseKeyProvider<string> denseKeyProvider, Func<string, ResolvedLanguageConfiguration> getLanguageConfiguration)
{
    private readonly Dictionary<string, BracketTokens> _languageIdToBracketTokens = new(StringComparer.Ordinal);

    public bool DidLanguageChange(string languageId) =>
        // Report a change whenever the language configuration updates.
        _languageIdToBracketTokens.ContainsKey(languageId);

    public BracketTokens GetSingleLanguageBracketTokens(string languageId)
    {
        if (!_languageIdToBracketTokens.TryGetValue(languageId, out var singleLanguageBracketTokens))
        {
            singleLanguageBracketTokens = BracketTokens.CreateFromLanguage(getLanguageConfiguration(languageId), denseKeyProvider);
            _languageIdToBracketTokens[languageId] = singleLanguageBracketTokens;
        }

        return singleLanguageBracketTokens;
    }

    public Token? GetToken(string value, string languageId) => GetSingleLanguageBracketTokens(languageId).GetToken(value);
}
