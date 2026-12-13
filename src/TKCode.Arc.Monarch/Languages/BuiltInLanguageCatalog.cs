using System.Text.RegularExpressions;
using TKCode.Arc.Editor.Languages.BuiltIn;
using TKCode.Arc.Editor.Tokens;

namespace TKCode.Arc.Editor.Languages;

/// <summary>
/// Immutable, read-only catalog of all built-in Monarch languages, shared safely across editor instances so each
/// <see cref="LanguageService"/> and <see cref="LanguageIdCodec"/> does not allocate per-language metadata tables or
/// rebuild alias/mime maps on construction.
/// </summary>
internal sealed class BuiltInLanguageCatalog
{
    private static readonly Lazy<BuiltInLanguageCatalog> s_instance = new(
        static () => new BuiltInLanguageCatalog(BuiltInLanguages.All),
        LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly Dictionary<string, BuiltInLanguage> _byId;
    private readonly Dictionary<string, int> _idToCodecNumber;
    private readonly string[] _codecNumberToId;
    private readonly Dictionary<string, string?> _displayNames;
    private readonly Dictionary<string, string> _aliasToId;
    private readonly Dictionary<string, string> _mimeToId;
    private readonly Dictionary<string, string> _filenameToId;
    private readonly (string Extension, string LanguageId)[] _extensions;
    private readonly (string Pattern, string LanguageId)[] _firstLinePatterns;
    private readonly SyncLock _firstLineGate = new();
    private (Regex Regex, string LanguageId)[]? _compiledFirstLines;

    private BuiltInLanguageCatalog(IReadOnlyList<BuiltInLanguage> languages)
    {
        var count = languages.Count;
        _byId = new Dictionary<string, BuiltInLanguage>(count, StringComparer.Ordinal);
        _idToCodecNumber = new Dictionary<string, int>(count, StringComparer.Ordinal);
        _codecNumberToId = new string[count];
        _displayNames = new Dictionary<string, string?>(count, StringComparer.Ordinal);
        _aliasToId = new Dictionary<string, string>(count * 3, StringComparer.OrdinalIgnoreCase);
        _mimeToId = new Dictionary<string, string>(count * 2, StringComparer.Ordinal);
        _filenameToId = new Dictionary<string, string>(32, StringComparer.OrdinalIgnoreCase);

        var extensions = new List<(string Extension, string LanguageId)>(count * 2);
        var firstLines = new List<(string Pattern, string LanguageId)>(16);

        for (var i = 0; i < count; i++)
        {
            var lang = languages[i];
            var reg = lang.Registration;
            var langId = reg.Id;

            _byId[langId] = lang;
            _idToCodecNumber[langId] = BaseCodecId + i;
            _codecNumberToId[i] = langId;

            if (reg.Mimetypes is { Count: > 0 } mimetypes)
            {
                for (var m = 0; m < mimetypes.Count; m++)
                {
                    _mimeToId[mimetypes[m]] = langId;
                }
            }
            else
            {
                _mimeToId["text/x-" + langId] = langId;
            }

            if (reg.Extensions is { Count: > 0 } exts)
            {
                for (var e = 0; e < exts.Count; e++)
                {
                    extensions.Add((exts[e], langId));
                }
            }

            if (reg.Filenames is { Count: > 0 } filenames)
            {
                for (var f = 0; f < filenames.Count; f++)
                {
                    _filenameToId[filenames[f]] = langId;
                }
            }

            if (!string.IsNullOrEmpty(reg.FirstLine))
            {
                firstLines.Add((reg.FirstLine, langId));
            }

            _aliasToId[langId] = langId;
            if (reg.Aliases is { } aliases)
            {
                if (aliases.Count == 0)
                {
                    _displayNames[langId] = null;
                }
                else
                {
                    string? firstNonEmpty = null;
                    for (var a = 0; a < aliases.Count; a++)
                    {
                        var alias = aliases[a];
                        if (!string.IsNullOrEmpty(alias))
                        {
                            _aliasToId[alias] = langId;
                            firstNonEmpty ??= alias;
                        }
                    }

                    _displayNames[langId] = firstNonEmpty ?? langId;
                }
            }
            else
            {
                _displayNames[langId] = langId;
            }
        }

        _extensions = extensions.ToArray();
        _firstLinePatterns = firstLines.ToArray();
    }

    /// <summary>First numeric language id assigned to built-in languages (0 = Null, 1 = PlainText).</summary>
    public const int BaseCodecId = 2;

    /// <summary>The shared immutable catalog of all built-in Monarch languages.</summary>
    public static BuiltInLanguageCatalog Instance => s_instance.Value;

    public int Count => _codecNumberToId.Length;

    public int NextCodecIdAfterBuiltIns => BaseCodecId + _codecNumberToId.Length;

    public IReadOnlyList<string> AllIds => _codecNumberToId;

    public bool ContainsId(string languageId) => _byId.ContainsKey(languageId);

    public bool TryGetLanguage(string languageId, out BuiltInLanguage language) =>
        _byId.TryGetValue(languageId, out language!);

    public bool TryEncodeLanguageId(string languageId, out LanguageId encoded)
    {
        if (_idToCodecNumber.TryGetValue(languageId, out var number))
        {
            encoded = (LanguageId)number;
            return true;
        }

        encoded = LanguageId.Null;
        return false;
    }

    public string? TryDecodeLanguageId(LanguageId languageId)
    {
        var index = (int)languageId - BaseCodecId;
        if ((uint)index < (uint)_codecNumberToId.Length)
        {
            return _codecNumberToId[index];
        }

        return null;
    }

    public string? GetLanguageName(string languageId) =>
        _displayNames.TryGetValue(languageId, out var name) ? name : null;

    public IReadOnlyList<string> GetExtensions(string languageId)
    {
        if (_byId.TryGetValue(languageId, out var lang) && lang.Registration.Extensions is { Count: > 0 } exts)
        {
            return [.. exts];
        }

        return [];
    }

    public string? GetLanguageIdByLanguageName(string languageName) =>
        _aliasToId.GetValueOrDefault(languageName);

    public string? GetLanguageIdByMimeType(string mimeType) =>
        _mimeToId.GetValueOrDefault(mimeType);

    public string? GuessByFilename(string fileName) =>
        _filenameToId.GetValueOrDefault(fileName);

    public (string? LanguageId, int BestLength) GuessByExtension(string fileName)
    {
        string? best = null;
        var bestLength = 0;
        var exts = _extensions;
        for (var i = 0; i < exts.Length; i++)
        {
            var (extension, languageId) = exts[i];
            if (extension.Length > bestLength && fileName.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                best = languageId;
                bestLength = extension.Length;
            }
        }

        return (best, bestLength);
    }

    public string? GuessByFirstLine(string firstLine)
    {
        var compiled = GetCompiledFirstLines();
        for (var i = 0; i < compiled.Length; i++)
        {
            if (compiled[i].Regex.IsMatch(firstLine))
            {
                return compiled[i].LanguageId;
            }
        }

        return null;
    }

    private (Regex Regex, string LanguageId)[] GetCompiledFirstLines()
    {
        if (_compiledFirstLines is { } cached)
        {
            return cached;
        }

        lock (_firstLineGate)
        {
            if (_compiledFirstLines is { } already)
            {
                return already;
            }

            var list = new List<(Regex, string)>(_firstLinePatterns.Length);
            for (var i = 0; i < _firstLinePatterns.Length; i++)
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

            _compiledFirstLines = list.ToArray();
            return _compiledFirstLines;
        }
    }
}
