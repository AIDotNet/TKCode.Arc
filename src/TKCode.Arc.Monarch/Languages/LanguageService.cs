// Ported from vscode (src/vs/editor/common/services/languagesRegistry.ts and languageService.ts, the parts a host and the
// Monarch tokenizer use; commit b57d5c9e), MIT license.
//
// Differences:
// - The file associations (extensions, file names, first lines) are this registry's own tables; upstream registers them
//   in the process-wide languagesAssociations module. The lookup follows its order: an exact file name, then the
//   longest matching extension, then the first line.
// - No configuration files, icons, file name patterns (globs) or the language name sorting for the UI.
// - RequestBasicLanguageFeatures raises an event the host answers by loading the language's configuration (upstream:
//   onDidRequestBasicLanguageFeatures, which the standalone languages contribution handles).

using System.Text.RegularExpressions;
using TKCode.Arc.Editor.Platform;
using TKCode.Arc.Editor.Standalone.Monarch;

namespace TKCode.Arc.Editor.Languages;

/// <summary>A language to register (upstream's ILanguageExtensionPoint).</summary>
internal sealed record LanguageExtensionPoint(string Id)
{
    public IReadOnlyList<string>? Extensions { get; init; }

    public IReadOnlyList<string>? Filenames { get; init; }

    /// <summary>The names people know the language by; the first is its display name. Empty: no name.</summary>
    public IReadOnlyList<string>? Aliases { get; init; }

    public IReadOnlyList<string>? Mimetypes { get; init; }

    /// <summary>A JavaScript regular expression for the first line of a file in this language.</summary>
    public string? FirstLine { get; init; }
}

/// <summary>The registered languages: ids, names, mime types and file associations (upstream's LanguagesRegistry).</summary>
internal sealed class LanguageService : IMonarchLanguageService
{
    private readonly SyncLock _gate = new();
    private readonly Dictionary<string, ResolvedLanguage> _languages = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _lowercaseNameMap = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _mimeTypesMap = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _filenames = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string Extension, string LanguageId)> _extensions = new();
    private readonly List<(string Pattern, string LanguageId)> _firstLinePatterns = new();
    private List<(Regex FirstLine, string LanguageId)>? _compiledFirstLines;
    private readonly Emitter<string> _onDidRequestBasicLanguageFeatures = new();
    private readonly HashSet<string> _requestedBasicLanguageFeatures = new(StringComparer.Ordinal);
    private BuiltInLanguageCatalog? _builtInCatalog;
    private bool _mapsDirty;

    public LanguageService(LanguageIdCodec? languageIdCodec = null)
    {
        Codec = languageIdCodec ?? new LanguageIdCodec();
        RegisterLanguage(new LanguageExtensionPoint(LanguageIds.PlaintextLanguageId)
        {
            Extensions = [".txt"],
            Aliases = ["Plain Text", "text"],
            Mimetypes = ["text/plain"],
        });
    }

    /// <summary>Attaches the shared immutable built-in language catalog without allocating per-language entries.</summary>
    internal void AttachBuiltInCatalog(BuiltInLanguageCatalog catalog)
    {
        lock (_gate)
        {
            _builtInCatalog = catalog;
            Codec.AttachBuiltInCatalog(catalog);
        }
    }

    /// <summary>The codec that numbers the registered languages for token metadata.</summary>
    public LanguageIdCodec Codec { get; }

    ILanguageIdCodec IMonarchLanguageService.LanguageIdCodec => Codec;

    /// <summary>A language was asked for its basic features (configuration, tokenizer) the first time.</summary>
    public event Action<string> DidRequestBasicLanguageFeatures
    {
        add => _onDidRequestBasicLanguageFeatures.Add(value);
        remove => _onDidRequestBasicLanguageFeatures.Remove(value);
    }

    private sealed class ResolvedLanguage(string identifier)
    {
        public string Identifier { get; } = identifier;

        public string? Name { get; set; }

        public List<string> Mimetypes { get; } = new(2);

        public List<string> Aliases { get; } = new(3);

        public List<string>? Extensions { get; set; }

        public List<string>? Filenames { get; set; }
    }

    /// <summary>Registers a language, or adds to one that is registered.</summary>
    public IDisposable RegisterLanguage(LanguageExtensionPoint lang)
    {
        lock (_gate)
        {
            if (!_languages.TryGetValue(lang.Id, out var resolvedLanguage))
            {
                Codec.Register(lang.Id);
                resolvedLanguage = new ResolvedLanguage(lang.Id);
                _languages[lang.Id] = resolvedLanguage;
                if (_builtInCatalog is not null && _builtInCatalog.TryGetLanguage(lang.Id, out var builtIn))
                {
                    MergeLanguage(resolvedLanguage, builtIn.Registration);
                }
            }

            MergeLanguage(resolvedLanguage, lang);
            _mapsDirty = true;
        }

        // Upstream unregisters by re-registering the remaining definitions; a registered id stays known to the codec.
        return RegistrationDisposable.ToDisposable(() => { });
    }

    private void MergeLanguage(ResolvedLanguage resolvedLanguage, LanguageExtensionPoint lang)
    {
        var langId = lang.Id;

        string? primaryMime = null;
        if (lang.Mimetypes is { Count: > 0 } mimetypes)
        {
            resolvedLanguage.Mimetypes.AddRange(mimetypes);
            primaryMime = mimetypes[0];
        }

        if (primaryMime is null)
        {
            primaryMime = "text/x-" + langId;
            resolvedLanguage.Mimetypes.Add(primaryMime);
        }

        if (lang.Extensions is { Count: > 0 } extensions)
        {
            var resolvedExts = resolvedLanguage.Extensions ??= new List<string>(extensions.Count);
            resolvedExts.AddRange(extensions);
            for (var i = 0; i < extensions.Count; i++)
            {
                _extensions.Add((extensions[i], langId));
            }
        }

        if (lang.Filenames is { Count: > 0 } filenames)
        {
            var resolvedFiles = resolvedLanguage.Filenames ??= new List<string>(filenames.Count);
            for (var i = 0; i < filenames.Count; i++)
            {
                var filename = filenames[i];
                _filenames[filename] = langId;
                resolvedFiles.Add(filename);
            }
        }

        if (!string.IsNullOrEmpty(lang.FirstLine))
        {
            _firstLinePatterns.Add((lang.FirstLine, langId));
            _compiledFirstLines = null;
        }

        resolvedLanguage.Aliases.Add(langId);

        if (lang.Aliases is { } aliases)
        {
            if (aliases.Count == 0)
            {
                // empty list signals that this language should not get a name
            }
            else
            {
                string? firstAlias = null;
                for (var i = 0; i < aliases.Count; i++)
                {
                    var langAlias = aliases[i];
                    if (!string.IsNullOrEmpty(langAlias))
                    {
                        resolvedLanguage.Aliases.Add(langAlias);
                        firstAlias ??= langAlias;
                    }
                }

                resolvedLanguage.Name = firstAlias ?? langId;
            }
        }
        else if (resolvedLanguage.Name is null)
        {
            resolvedLanguage.Name = langId;
        }
    }

    private void EnsureMaps()
    {
        if (!_mapsDirty)
        {
            return;
        }

        _mapsDirty = false;
        _lowercaseNameMap.Clear();
        _mimeTypesMap.Clear();
        foreach (var language in _languages.Values)
        {
            var aliases = language.Aliases;
            for (var i = 0; i < aliases.Count; i++)
            {
                _lowercaseNameMap[aliases[i]] = language.Identifier;
            }

            var mimetypes = language.Mimetypes;
            for (var i = 0; i < mimetypes.Count; i++)
            {
                _mimeTypesMap[mimetypes[i]] = language.Identifier;
            }
        }
    }

    public bool IsRegisteredLanguageId(string? languageId)
    {
        if (string.IsNullOrEmpty(languageId))
        {
            return false;
        }

        lock (_gate)
        {
            return _languages.ContainsKey(languageId)
                || (_builtInCatalog is not null && _builtInCatalog.ContainsId(languageId));
        }
    }

    public IReadOnlyList<string> GetRegisteredLanguageIds()
    {
        lock (_gate)
        {
            if (_builtInCatalog is null)
            {
                return [.. _languages.Keys];
            }

            var result = new List<string>(_languages.Count + _builtInCatalog.Count);
            foreach (var key in _languages.Keys)
            {
                result.Add(key);
            }

            var builtInIds = _builtInCatalog.AllIds;
            for (var i = 0; i < builtInIds.Count; i++)
            {
                var id = builtInIds[i];
                if (!_languages.ContainsKey(id))
                {
                    result.Add(id);
                }
            }

            return result;
        }
    }

    /// <summary>The display name of a language (its first alias), or null.</summary>
    public string? GetLanguageName(string languageId)
    {
        lock (_gate)
        {
            if (_languages.TryGetValue(languageId, out var language))
            {
                return language.Name;
            }

            return _builtInCatalog?.GetLanguageName(languageId);
        }
    }

    public IReadOnlyList<string> GetExtensions(string languageId)
    {
        lock (_gate)
        {
            if (_languages.TryGetValue(languageId, out var language))
            {
                return language.Extensions is { Count: > 0 } exts ? [.. exts] : [];
            }

            return _builtInCatalog is not null ? _builtInCatalog.GetExtensions(languageId) : [];
        }
    }

    public string? GetLanguageIdByLanguageName(string languageName)
    {
        lock (_gate)
        {
            EnsureMaps();
            if (_lowercaseNameMap.TryGetValue(languageName, out var found))
            {
                return found;
            }

            return _builtInCatalog?.GetLanguageIdByLanguageName(languageName);
        }
    }

    public string? GetLanguageIdByMimeType(string? mimeType)
    {
        if (string.IsNullOrEmpty(mimeType))
        {
            return null;
        }

        lock (_gate)
        {
            EnsureMaps();
            if (_mimeTypesMap.TryGetValue(mimeType, out var found))
            {
                return found;
            }

            return _builtInCatalog?.GetLanguageIdByMimeType(mimeType);
        }
    }

    /// <summary>
    /// The language of a file by its name (an exact file name first, then the longest extension that ends the name, case
    /// insensitive) or else by its first line; null when nothing matches.
    /// </summary>
    public string? GuessLanguageIdByFilepathOrFirstLine(string? path, string? firstLine = null)
    {
        lock (_gate)
        {
            if (!string.IsNullOrEmpty(path))
            {
                var name = System.IO.Path.GetFileName(path);
                if (_filenames.TryGetValue(name, out var byName))
                {
                    return byName;
                }

                if (_builtInCatalog?.GuessByFilename(name) is { } builtInByName)
                {
                    return builtInByName;
                }

                string? best = null;
                var bestLength = 0;
                for (var i = 0; i < _extensions.Count; i++)
                {
                    var (extension, languageId) = _extensions[i];
                    if (extension.Length > bestLength && name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                    {
                        best = languageId;
                        bestLength = extension.Length;
                    }
                }

                if (_builtInCatalog is not null)
                {
                    var (builtInBest, builtInLen) = _builtInCatalog.GuessByExtension(name);
                    if (builtInBest is not null && builtInLen > bestLength)
                    {
                        best = builtInBest;
                    }
                }

                if (best is not null)
                {
                    return best;
                }
            }

            if (!string.IsNullOrEmpty(firstLine))
            {
                if (_firstLinePatterns.Count > 0)
                {
                    var compiled = EnsureCompiledFirstLines();
                    for (var i = 0; i < compiled.Count; i++)
                    {
                        if (compiled[i].FirstLine.IsMatch(firstLine))
                        {
                            return compiled[i].LanguageId;
                        }
                    }
                }

                if (_builtInCatalog?.GuessByFirstLine(firstLine) is { } builtInFirstLine)
                {
                    return builtInFirstLine;
                }
            }

            return null;
        }
    }

    private List<(Regex FirstLine, string LanguageId)> EnsureCompiledFirstLines()
    {
        if (_compiledFirstLines is not null)
        {
            return _compiledFirstLines;
        }

        var list = new List<(Regex, string)>(_firstLinePatterns.Count);
        for (var i = 0; i < _firstLinePatterns.Count; i++)
        {
            var (pattern, langId) = _firstLinePatterns[i];
            var firstLineRegexStr = pattern[0] == '^' ? pattern : "^" + pattern;
            try
            {
                var regex = new Regex(
                    Model.JsRegex.TranslateMonarch(firstLineRegexStr, unicode: false),
                    RegexOptions.ECMAScript | RegexOptions.CultureInvariant,
                    Model.JsRegex.MatchTimeout);
                list.Add((regex, langId));
            }
            catch (ArgumentException)
            {
                // Most likely, the regex was bad
            }
        }

        _compiledFirstLines = list;
        return list;
    }

    public void RequestBasicLanguageFeatures(string languageId)
    {
        bool first;
        lock (_gate)
        {
            first = _requestedBasicLanguageFeatures.Add(languageId);
        }

        if (first)
        {
            _onDidRequestBasicLanguageFeatures.Fire(languageId);
        }
    }
}
