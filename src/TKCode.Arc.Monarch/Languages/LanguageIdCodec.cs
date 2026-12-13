// Ported from vscode (src/vs/editor/common/services/languagesRegistry.ts: LanguageIdCodec and NULL_LANGUAGE_ID,
// src/vs/editor/common/languages.ts: ILanguageIdCodec, src/vs/editor/common/languages/modesRegistry.ts:
// PLAINTEXT_LANGUAGE_ID, commit b57d5c9e), MIT license.
// Differences from upstream: the two module constants live in the static class LanguageIds.

using TKCode.Arc.Editor.Tokens;

namespace TKCode.Arc.Editor.Languages;

/// <summary>The language ids every codec knows.</summary>
internal static class LanguageIds
{
    /// <summary>The language of a model whose language is unknown.</summary>
    public const string NullLanguageId = "vs.editor.nullLanguage";

    /// <summary>Plain text.</summary>
    public const string PlaintextLanguageId = "plaintext";
}

/// <summary>Maps language id strings to the small numbers stored in token metadata and back.</summary>
internal interface ILanguageIdCodec
{
    LanguageId EncodeLanguageId(string languageId);

    string DecodeLanguageId(LanguageId languageId);
}

/// <summary>
/// Assigns a number to each registered language. It belongs to one language registry; nothing is shared between
/// instances.
/// </summary>
internal sealed class LanguageIdCodec : ILanguageIdCodec
{
    private int _nextLanguageId;
    private readonly List<string?> _languageIdToLanguage = new(4);
    private readonly Dictionary<string, int> _languageToLanguageId = new(4, StringComparer.Ordinal);
    private BuiltInLanguageCatalog? _builtInCatalog;

    public LanguageIdCodec()
    {
        Register(LanguageIds.NullLanguageId, (int)LanguageId.Null);
        Register(LanguageIds.PlaintextLanguageId, (int)LanguageId.PlainText);
        _nextLanguageId = 2;
    }

    /// <summary>
    /// Attaches the shared immutable built-in catalog so all built-in language ids encode/decode in O(1) without
    /// populating per-instance dictionaries. Must be called before custom languages are registered.
    /// </summary>
    internal void AttachBuiltInCatalog(BuiltInLanguageCatalog catalog)
    {
        if (_builtInCatalog is not null)
        {
            return;
        }

        if (_nextLanguageId == BuiltInLanguageCatalog.BaseCodecId)
        {
            _builtInCatalog = catalog;
            _nextLanguageId = catalog.NextCodecIdAfterBuiltIns;
            return;
        }

        foreach (var id in catalog.AllIds)
        {
            Register(id);
        }
    }

    private void Register(string language, int languageId)
    {
        while (_languageIdToLanguage.Count <= languageId)
        {
            _languageIdToLanguage.Add(null);
        }
        _languageIdToLanguage[languageId] = language;
        _languageToLanguageId[language] = languageId;
    }

    public void Register(string language)
    {
        if (_languageToLanguageId.ContainsKey(language))
        {
            return;
        }

        if (_builtInCatalog is not null && _builtInCatalog.ContainsId(language))
        {
            return;
        }

        var languageId = _nextLanguageId++;
        Register(language, languageId);
    }

    public LanguageId EncodeLanguageId(string languageId)
    {
        if (_languageToLanguageId.TryGetValue(languageId, out var result))
        {
            return (LanguageId)result;
        }

        if (_builtInCatalog is not null && _builtInCatalog.TryEncodeLanguageId(languageId, out var builtIn))
        {
            return builtIn;
        }

        return LanguageId.Null;
    }

    public string DecodeLanguageId(LanguageId languageId)
    {
        if (_builtInCatalog is not null && _builtInCatalog.TryDecodeLanguageId(languageId) is { } builtIn)
        {
            return builtIn;
        }

        var index = (int)languageId;
        if (index >= 0 && index < _languageIdToLanguage.Count && _languageIdToLanguage[index] is { Length: > 0 } language)
        {
            return language;
        }
        return LanguageIds.NullLanguageId;
    }
}
