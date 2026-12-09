using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Collections.Immutable;
using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Languages.BuiltIn;
using TKCode.Arc.Editor.Standalone;
using TKCode.Arc.Editor.Tokens;

namespace TKCode.Arc;

/// <summary>
/// The highlighter <c>UseArcHighlighting()</c> installs for <see cref="CodeBlock"/>, the rich text editor's code blocks
/// and the Markdown package's fenced code: the Monarch tokenizers of TKCode.Arc.Editor (the ones
/// <c>CodeEditor</c> uses, pure .NET), with each token type read as one of Arc's roles. Token types are matched by a
/// theme whose "colors" are the roles (<c>comment</c> → comment, <c>attribute.name</c> → property, ...), so the
/// tokenizer encodes the role straight into its token metadata. Arc's punctuation role comes from its character class,
/// and an identifier directly followed by <c>(</c> takes the function role (Monaco's grammars do not tell functions
/// apart).
/// </summary>
/// <remarks>
/// The languages are <see cref="MonarchLanguages.All"/>: Monaco's grammars, patched where they color worse than
/// TextMate's, plus grammars of this package for the languages Monaco lacks (JSX and TSX, JSON, Makefile, TOML, LaTeX,
/// ...). One set of tokenizers serves the process; tokenizers and their compiled lexers are immutable and thread safe,
/// and a session is used by one thread at a time.
/// </remarks>
internal sealed class MonarchCodeHighlighter : ICodeSyntaxHighlighter
{
    /// <summary>Lines longer than this are left plain (against minified code).</summary>
    internal const int MaxLineLength = 4000;

    private const int MaxResolveCacheEntries = 1024;

    /// <summary>Marks a diff or patch: no tokenizer, whole-line roles.</summary>
    private const string DiffId = "\0diff";

    private static readonly Lazy<Engine> s_engine = new(static () => new Engine(), LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly FrozenSet<string> s_plainNames = FrozenSet.ToFrozenSet(
        ["text", "txt", "plain", "plaintext", "output", "none", "nohighlight", "raw", "ascii"], StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, string> s_aliases = BuildAliases();

    private readonly ConcurrentDictionary<string, string?> _resolved = new(StringComparer.Ordinal);

    /// <summary>The instance <c>UseArcHighlighting()</c> installs.</summary>
    public static MonarchCodeHighlighter Shared { get; } = new();

    private MonarchCodeHighlighter()
    {
    }

    /// <inheritdoc />
    public bool SupportsLanguage(string language) => Resolve(language) is not null;

    /// <inheritdoc />
    public ICodeSyntaxSession CreateSession(string language)
    {
        var id = Resolve(language);
        var family = CodeSyntaxSpans.FamilyOf(language);
        return id == DiffId || family == CodeBlockLanguageFamily.Diff
            ? new Session(null, CodeBlockLanguageFamily.Diff)
            : new Session(id, family);
    }

    /// <inheritdoc />
    public Task PrewarmAsync(IEnumerable<string> languages)
    {
        ArgumentNullException.ThrowIfNull(languages);
        var ids = new List<string>();
        foreach (var language in languages)
        {
            if (Resolve(language) is { } id && id != DiffId)
            {
                ids.Add(id);
            }
        }
        if (ids.Count == 0)
        {
            return Task.CompletedTask;
        }
        return Task.Run(() =>
            {
                foreach (var id in ids)
                {
                    try
                    {
                        // Compiles the lexer and runs its first rules once.
                        if (s_engine.Value.GetTokenizer(id) is { } tokenizer)
                        {
                            tokenizer.TokenizeEncoded(string.Empty, false, tokenizer.GetInitialState());
                        }
                    }
                    catch (Exception)
                    {
                        // A session tries again on its first update.
                    }
                }
            });
    }

    /// <summary>The Monarch language id of a fence name, <see cref="DiffId"/>, or null (plain).</summary>
    internal string? Resolve(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            return null;
        }
        var span = CodeSyntaxSpans.TrimFence(language);
        if (span.IsEmpty)
        {
            return null;
        }
        var name = span.ToString().ToLowerInvariant();
        if (_resolved.TryGetValue(name, out var cached))
        {
            return cached;
        }
        var id = ResolveCore(name);
        // Known languages are always cached; unknown names only up to a bound, against random streamed fence names.
        if (id is not null || _resolved.Count < MaxResolveCacheEntries)
        {
            _resolved.TryAdd(name, id);
        }
        return id;
    }

    private string? ResolveCore(string name)
    {
        if (s_plainNames.Contains(name))
        {
            return null;
        }
        if (s_aliases.TryGetValue(name, out var alias))
        {
            return alias;
        }
        var languages = s_engine.Value.Services.LanguageService;
        var id = languages.GetLanguageIdByLanguageName(name)
                 ?? (languages.IsRegisteredLanguageId(name) ? name : null)
                 ?? languages.GuessLanguageIdByFilepathOrFirstLine("code." + name);
        return id is not null && id != LanguageIds.PlaintextLanguageId ? id : null;
    }

    /// <summary>
    /// Fence names, file extensions and the names TextMate grammars go by that the registrations do not list, by
    /// Monarch id.
    /// </summary>
    private static FrozenDictionary<string, string> BuildAliases()
    {
        var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
        void Map(string id, params string[] names)
        {
            foreach (var name in names)
            {
                aliases[name] = id;
            }
        }

        Map("csharp", "cs", "c#", "c-sharp", "csx", "cake");
        Map("javascript", "js", "mjs", "cjs", "node", "ecmascript", "es6", "pac");
        Map("javascriptreact", "jsx", "jsx-tags");
        Map("typescript", "ts", "mts", "cts", "typescriptbasics");
        Map("typescriptreact", "tsx");
        Map("python", "py", "python3", "py3", "pyw", "gyp", "ipy", "pyi", "pyt");
        Map("shell", "sh", "bash", "zsh", "ksh", "csh", "console", "shellscript", "shell-session", "shellsession", "terminal",
            "bashrc", "bash_aliases", "bash_login", "bash_logout", "bash_profile", "cshrc", "tcshrc", "zshrc", "zshenv", "zlogin",
            "zlogout", "zprofile", "zsh-theme", "profile", "xprofile", "xsession", "xsessionrc", "yashrc", "yash_profile", "ebuild");
        Map("powershell", "ps1", "pwsh", "ps", "psm1", "psd1", "psrc", "pssc");
        Map("bat", "cmd", "batch", "batchfile");
        Map(MonarchJsonLanguage.Id, "json", "jsonc", "json5", "jsonl", "ndjson", "geojson", "jsonld", "har", "ipynb", "webmanifest",
            "babelrc", "bowerrc", "eslintrc", "hintrc", "jscsrc", "jsfmtrc", "jshintrc", "jslintrc", "swcrc", "js.map", "css.map",
            "ts.map");
        Map("yaml", "yml", "eyaml", "eyml", "dockercompose");
        Map("ini", "cfg", "conf", "properties", "editorconfig", "gitconfig", "gitattributes", "gitmodules", "directory");
        Map("xml", "svg", "xaml", "axaml", "axml", "xsd", "xsl", "xslt", "plist", "csproj", "fsproj", "vbproj", "vcxproj", "shproj",
            "proj", "props", "targets", "msbuild", "nuspec", "resx", "rss", "atom", "wsdl", "manifest", "csproj.user", "vbproj.user",
            "vcxproj.filters", "pubxml", "pubxml.user", "publishsettings", "storyboard", "xib", "xlf", "xliff", "xul", "xbl", "xoml",
            "xpdl", "rdf", "owl", "rng", "tld", "tmx", "opml", "dita", "ditamap", "bpmn", "csl", "dtml", "ent", "fxml", "iml", "isml",
            "jmx", "launch", "menu", "mxml", "rbxlx", "rbxmx", "workbook", "mod", "cpt", "pt");
        Map("html", "htm", "xhtml", "xht", "shtml", "vue", "svelte", "ejs", "erb", "rhtml", "volt");
        Map("dockerfile", "docker", "containerfile");
        Map("markdown", "md", "mkd", "mdown", "markdn", "markdownbasics", "markdown-math", "markdownmath", "juliamarkdown",
            "markdown_latex_combined");
        Map("razor", "cshtml");
        Map("handlebars", "hbs", "hjs");
        Map("pug", "jade");
        Map("rust", "rs");
        Map("go", "golang");
        Map("cpp", "c++", "cc", "cxx", "hpp", "hh", "hxx", "h++", "ino", "arduino", "cuda", "cu", "cuh", "cuda-cpp", "inl", "ipp",
            "ixx", "tpp", "txx", "ii", "h.in", "hpp.in", "cpp_embedded_latex");
        Map("c", "h", "i");
        Map("objective-c", "objc", "objectivec", "objcpp", "objective-cpp", "objectivecpp", "mm");
        Map("fsharp", "fs", "f#", "fsx", "fsi");
        Map("vb", "vbnet", "vb.net", "vbs", "vbscript", "visualbasic", "bas", "brs");
        Map("ruby", "rb", "gemspec", "rake", "podfile", "podspec", "rbi", "ru");
        Map("perl", "pl", "pm", "pod", "psgi", "t", "perl6", "raku", "p6", "pl6", "pm6", "nqp");
        Map("pascal", "delphi", "pas");
        Map("r", "rscript");
        Map("julia", "jl");
        Map("clojure", "clj", "cljs", "cljc", "cljx", "edn");
        Map("coffeescript", "coffee", "cson", "iced");
        Map("pgsql", "postgres", "postgresql", "psql");
        Map("sql", "tsql", "mssql", "sqlserver", "sqlite", "plsql", "dsql");
        Map("groovy", "gradle", "gvy", "jenkinsfile", "nextflow", "nf");
        Map("hlsl", "hlsli", "fx", "fxh", "vsh", "psh", "cginc", "compute");
        Map(MonarchShaderLabLanguage.Id, "shader");
        Map(MonarchMakefileLanguage.Id, "make", "mk", "mak");
        Map(MonarchIgnoreLanguage.Id, "gitignore", "gitignore_global", "dockerignore", "npmignore");
        Map(MonarchLatexLanguage.Id, "tex", "ltx", "sty", "bbx", "cbx", "ctx");
        Map(MonarchBibtexLanguage.Id, "bib");
        Map(MonarchAsciidocLanguage.Id, "adoc");
        Map(MonarchTypstLanguage.Id, "typ", "typc", "typst-code");
        Map(MonarchAsmLanguage.Id, "asm", "nasm", "x86", "assembly", "s");
        Map("kotlin", "kt", "kts");
        Map("elixir", "ex", "exs");
        Map("hcl", "tf", "terraform");
        Map("graphql", "gql");
        Map("sol", "solidity");
        Map("proto", "protobuf");
        Map("restructuredtext", "rst");
        Map(DiffId, "diff", "patch", "udiff", "rej");
        return aliases.ToFrozenDictionary(StringComparer.Ordinal);
    }

    /// <summary>The role a token type is themed with; values up to Tag are <see cref="CodeBlockSyntaxKind"/> values.</summary>
    private enum TokenRole : byte
    {
        Plain = 0,
        Comment = 1,
        String = 2,
        Number = 3,
        Keyword = 4,
        Type = 5,
        Function = 6,
        Property = 7,
        Tag = 8,

        /// <summary>An attribute value: a string in markup, plain in CSS (as with Light+).</summary>
        AttributeValue = 16,

        /// <summary>A name: plain, or a function when <c>(</c> follows.</summary>
        Identifier
    }

    /// <summary>
    /// The token rules, by Monaco's theme matching (a rule matches the types it is a dot-separated prefix of; the
    /// longest wins). Delimiters and operators stay plain: the punctuation role is Arc's character class.
    /// </summary>
    private static readonly (string Token, TokenRole Role)[] s_roleRules =
    [
        ("comment", TokenRole.Comment),
        ("string", TokenRole.String),
        ("string.key", TokenRole.Property),
        ("regexp", TokenRole.String),
        ("number", TokenRole.Number),
        ("keyword", TokenRole.Keyword),
        ("constant", TokenRole.Keyword),
        ("type", TokenRole.Type),
        ("namespace", TokenRole.Type),
        ("tag", TokenRole.Tag),
        ("metatag", TokenRole.Tag),
        ("attribute.name", TokenRole.Property),
        ("attribute.value", TokenRole.AttributeValue),
        ("attribute.value.number", TokenRole.Number),
        ("attribute.value.unit", TokenRole.Number),
        ("key", TokenRole.Property),
        ("predefined", TokenRole.Function),
        ("annotation", TokenRole.Function),
        ("function", TokenRole.Function),
        ("identifier", TokenRole.Identifier),
        ("type.identifier", TokenRole.Type),
    ];

    /// <summary>
    /// The process-wide tokenizers: Monaco's built-in languages (patched), JSON, JSX / TSX and Arc's own grammars,
    /// themed by role.
    /// </summary>
    private sealed class Engine
    {
        private const string RoleThemeName = "arc-roles";

        public Engine()
        {
            Services = new MonarchServices();
            foreach (var language in MonarchLanguages.All)
            {
                language.RegisterPermanent(Services, MaxLineLength);
            }

            // Role r is the color #0000rr, so that the first color ids (1, 2, ...) are the roles in order: id = role + 1.
            var colors = new string[(int)TokenRole.Identifier + 1];
            for (var role = 0; role < colors.Length; role++)
            {
                colors[role] = role.ToString("x6", System.Globalization.CultureInfo.InvariantCulture);
            }
            List<TokenThemeRule> rules = [with(capacity: s_roleRules.Length + 1), new("") { Foreground = colors[0], Background = "ffffff" }];
            foreach (var (token, role) in s_roleRules)
            {
                rules.Add(new TokenThemeRule(token) { Foreground = colors[(int)role] });
            }
            Services.ThemeService.DefineTheme(RoleThemeName, new StandaloneThemeData(
                StandaloneTheme.VsLightThemeName, Inherit: false, rules, new Dictionary<string, string>())
            {
                EncodedTokensColors = colors,
            });
            Services.ThemeService.SetTheme(RoleThemeName);

            var codec = Services.LanguageService.Codec;
            _cssLanguages = [codec.EncodeLanguageId("css"), codec.EncodeLanguageId("scss"), codec.EncodeLanguageId("less")];
        }

        private readonly LanguageId[] _cssLanguages;

        public MonarchServices Services { get; }

        /// <summary>Whether a token's language is a style sheet language (CSS embedded in HTML included).</summary>
        public bool IsStyleSheet(LanguageId language) => Array.IndexOf(_cssLanguages, language) >= 0;

        /// <summary>The tokenizer of a language, created (and its lexer compiled) on first use.</summary>
        public ITokenizationSupport? GetTokenizer(string languageId)
            // The built-in factories complete synchronously, so this does not block on anything.
            => Services.TokenizationRegistry.Get(languageId)
               ?? Services.TokenizationRegistry.GetOrCreateAsync(languageId).GetAwaiter().GetResult();
    }

    /// <summary>
    /// One source tokenized line by line. Every line keeps its tokenizer end state; an update tokenizes again only
    /// from the first changed line, and stops as soon as a line in the unchanged tail ends in the state it ended in
    /// before. Lines that are not tokenized again keep their span arrays.
    /// </summary>
    internal sealed class Session(string? languageId, CodeBlockLanguageFamily family) : ICodeSyntaxSession
    {
        private const int ChunkShift = 5;
        private const int ChunkSize = 1 << ChunkShift;
        private const int ChunkMask = ChunkSize - 1;

        private readonly List<CodeBlockSyntaxSpan> _scratch = new();
        private ITokenizationSupport? _tokenizer;
        private bool _tokenizerResolved = languageId is null;
        private List<LineInfo> _lines = [];
        private ImmutableArray<CodeBlockSyntaxSpan>[][] _sealedChunks = [];
        private IReadOnlyList<ImmutableArray<CodeBlockSyntaxSpan>>? _result;
        private string _code = string.Empty;

        /// <summary>The number of lines tokenized so far (tests: an append does not tokenize earlier lines again).</summary>
        internal int TokenizedLineCount { get; private set; }

        public IReadOnlyList<ImmutableArray<CodeBlockSyntaxSpan>> Update(string code)
        {
            code ??= string.Empty;
            if (_result is not null && string.Equals(code, _code, StringComparison.Ordinal))
            {
                return _result;
            }
            if (!_tokenizerResolved)
            {
                _tokenizerResolved = true;
                try
                {
                    _tokenizer = s_engine.Value.GetTokenizer(languageId!);
                }
                catch (Exception)
                {
                    _tokenizer = null;
                }
            }

            var old = _code;
            var prefix = old.AsSpan().CommonPrefixLength(code);

            // Old lines whose ending '\n' lies inside the common prefix are unchanged, and so is their end state.
            var keep = FindKeptLineCount(_lines, prefix);

            var pureAppend = prefix == old.Length;
            var oldLines = _lines;
            List<LineInfo> lines;
            var suffix = 0;
            if (pureAppend)
            {
                lines = _lines;
                lines.RemoveRange(keep, lines.Count - keep);
            }
            else
            {
                lines = new List<LineInfo>(Math.Max(16, oldLines.Count + 8));
                for (var i = 0; i < keep; i++)
                {
                    lines.Add(oldLines[i]);
                }
                var max = Math.Min(old.Length, code.Length) - prefix;
                while (suffix < max && old[old.Length - 1 - suffix] == code[code.Length - 1 - suffix])
                {
                    suffix++;
                }
            }

            Tokenize(code, lines, keep, pureAppend ? null : oldLines, code.Length - old.Length, code.Length - suffix);
            _code = code;
            _lines = lines;

            var result = BuildSnapshot(lines, keep);
            _result = result;
            return result;
        }

        private static int FindKeptLineCount(List<LineInfo> lines, int prefix)
        {
            var count = lines.Count;
            if (count == 0)
            {
                return 0;
            }
            // Fast path for pure append (only the final open line has Newline < 0).
            if (count >= 2 && lines[count - 1].Newline < 0 && lines[count - 2].Newline >= 0 && lines[count - 2].Newline < prefix)
            {
                return count - 1;
            }
            int lo = 0, hi = count;
            while (lo < hi)
            {
                var mid = (lo + hi) >>> 1;
                var nl = lines[mid].Newline;
                if (nl >= 0 && nl < prefix)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid;
                }
            }
            return lo;
        }

        private IReadOnlyList<ImmutableArray<CodeBlockSyntaxSpan>> BuildSnapshot(List<LineInfo> lines, int keep)
        {
            var count = lines.Count;
            if (count == 0)
            {
                _sealedChunks = [];
                return Array.Empty<ImmutableArray<CodeBlockSyntaxSpan>>();
            }
            if (count <= ChunkSize)
            {
                _sealedChunks = [];
                var small = new ImmutableArray<CodeBlockSyntaxSpan>[count];
                for (var i = 0; i < count; i++)
                {
                    small[i] = lines[i].Spans;
                }
                return small;
            }

            var fullChunks = count >> ChunkShift;
            var tailCount = count & ChunkMask;
            var keepChunks = Math.Min(_sealedChunks.Length, keep >> ChunkShift);
            if (fullChunks != _sealedChunks.Length || keepChunks < _sealedChunks.Length)
            {
                var nextSealed = new ImmutableArray<CodeBlockSyntaxSpan>[fullChunks][];
                for (var c = 0; c < keepChunks; c++)
                {
                    nextSealed[c] = _sealedChunks[c];
                }
                for (var c = keepChunks; c < fullChunks; c++)
                {
                    var chunk = new ImmutableArray<CodeBlockSyntaxSpan>[ChunkSize];
                    var baseIndex = c << ChunkShift;
                    for (var j = 0; j < ChunkSize; j++)
                    {
                        chunk[j] = lines[baseIndex + j].Spans;
                    }
                    nextSealed[c] = chunk;
                }
                _sealedChunks = nextSealed;
            }

            ImmutableArray<CodeBlockSyntaxSpan>[] tail;
            if (tailCount == 0)
            {
                tail = Array.Empty<ImmutableArray<CodeBlockSyntaxSpan>>();
            }
            else
            {
                tail = new ImmutableArray<CodeBlockSyntaxSpan>[tailCount];
                var baseIndex = fullChunks << ChunkShift;
                for (var j = 0; j < tailCount; j++)
                {
                    tail[j] = lines[baseIndex + j].Spans;
                }
            }

            return new LineSpansSnapshot(_sealedChunks, tail);
        }

        private void Tokenize(string code, List<LineInfo> lines, int keep, List<LineInfo>? oldLines, int delta, int suffixStart)
        {
            var position = keep == 0 ? 0 : lines[keep - 1].Newline + 1;
            var state = keep == 0 ? _tokenizer?.GetInitialState() : lines[keep - 1].EndState;
            while (true)
            {
                var newline = code.IndexOf('\n', position);
                var end = newline < 0 ? code.Length : newline;
                var (spans, endState) = TokenizeLine(code, position, end, newline >= 0, state);
                lines.Add(new LineInfo(newline, spans, endState));
                if (newline < 0)
                {
                    return;
                }
                state = endState;
                position = newline + 1;

                // Once the '\n' is in the common suffix, the rest of the text is the old text; if the state is the old
                // one too, so are all the following lines.
                if (oldLines is not null && newline >= suffixStart)
                {
                    var match = FindLineByNewline(oldLines, newline - delta);
                    if (match >= 0 && SameState(endState, oldLines[match].EndState))
                    {
                        for (var k = match + 1; k < oldLines.Count; k++)
                        {
                            var o = oldLines[k];
                            lines.Add(o with { Newline = o.Newline < 0 ? -1 : o.Newline + delta });
                        }
                        return;
                    }
                }
            }
        }

        private static bool SameState(IState? a, IState? b) => a is null ? b is null : b is not null && a.Equals(b);

        private (ImmutableArray<CodeBlockSyntaxSpan> Spans, IState? EndState) TokenizeLine(string code, int start, int end, bool hasEol, IState? state)
        {
            var contentEnd = end > start && code[end - 1] == '\r' ? end - 1 : end;
            var length = contentEnd - start;
            _scratch.Clear();
            if (family == CodeBlockLanguageFamily.Diff)
            {
                CodeSyntaxSpans.AppendDiffLine(code, start, contentEnd, _scratch);
                return (ToLineSpans(start), null);
            }
            if (_tokenizer is null || state is null || length == 0 || length > MaxLineLength)
            {
                return (ImmutableArray<CodeBlockSyntaxSpan>.Empty, state);
            }

            EncodedTokenizationResult result;
            try
            {
                result = _tokenizer.TokenizeEncoded(code.Substring(start, length), hasEol, state);
            }
            catch (Exception)
            {
                // A rule that times out or throws leaves the line plain and the state as it was.
                return (ImmutableArray<CodeBlockSyntaxSpan>.Empty, state);
            }
            TokenizedLineCount++;

            var tokens = result.Tokens;
            var count = tokens.Length >> 1;
            for (var i = 0; i < count; i++)
            {
                var tokenStart = start + Math.Min((int)tokens[2 * i], length);
                var tokenEnd = i + 1 < count ? start + Math.Min((int)tokens[(2 * i) + 2], length) : contentEnd;
                if (tokenEnd <= tokenStart)
                {
                    continue;
                }
                var metadata = tokens[(2 * i) + 1];
                var role = (TokenRole)Math.Max(0, (int)TokenMetadata.GetForeground(metadata) - 1);
                if (role == TokenRole.AttributeValue && IsStyleSheetValue(metadata)
                    && code.IndexOf('(', tokenStart, tokenEnd - tokenStart) is var paren and >= 0)
                {
                    // Monaco's CSS reads a function call with its arguments as one value ("var(--gap)"): its name is a
                    // function, the rest stays plain.
                    var name = paren;
                    while (name > tokenStart && (char.IsAsciiLetterOrDigit(code[name - 1]) || code[name - 1] is '-' or '_'))
                    {
                        name--;
                    }
                    CodeSyntaxSpans.EmitRun(code, tokenStart, name, CodeBlockSyntaxKind.None, _scratch);
                    CodeSyntaxSpans.EmitRun(code, name, paren, CodeBlockSyntaxKind.Function, _scratch);
                    CodeSyntaxSpans.EmitRun(code, paren, tokenEnd, CodeBlockSyntaxKind.None, _scratch);
                    continue;
                }
                var kind = KindOf(role, metadata, code, tokenEnd, contentEnd);
                if (kind == CodeBlockSyntaxKind.Property && tokenEnd - tokenStart > 1 && code[tokenEnd - 1] == ':')
                {
                    // CSS names come with their colon ("color:"); the colon is punctuation.
                    tokenEnd--;
                    CodeSyntaxSpans.EmitRun(code, tokenStart, tokenEnd, kind, _scratch);
                    CodeSyntaxSpans.Add(_scratch, tokenEnd, 1, CodeBlockSyntaxKind.Punctuation);
                    continue;
                }
                CodeSyntaxSpans.EmitRun(code, tokenStart, tokenEnd, kind, _scratch);
            }
            return (ToLineSpans(start), result.EndState);
        }

        private CodeBlockSyntaxKind KindOf(TokenRole role, uint metadata, string code, int tokenEnd, int lineEnd)
        {
            switch (role)
            {
                case TokenRole.AttributeValue:
                    // CSS values stay plain (as with Light+), in a style sheet and in HTML's <style> alike, except for
                    // function names (rgba, var, linear-gradient; see TokenizeLine).
                    if (IsStyleSheetValue(metadata))
                    {
                        return IsCall(code, tokenEnd, lineEnd) ? CodeBlockSyntaxKind.Function : CodeBlockSyntaxKind.None;
                    }
                    return CodeBlockSyntaxKind.String;
                case TokenRole.Identifier:
                    return IsCall(code, tokenEnd, lineEnd) ? CodeBlockSyntaxKind.Function : CodeBlockSyntaxKind.None;
                case TokenRole.Type when family == CodeBlockLanguageFamily.Yaml:
                    return CodeBlockSyntaxKind.Property; // keys
                case <= TokenRole.Tag:
                    return (CodeBlockSyntaxKind)role;
                default:
                    return CodeBlockSyntaxKind.None;
            }
        }

        /// <summary>Whether an attribute value belongs to a style sheet (a CSS file, or CSS in HTML's &lt;style&gt;).</summary>
        private bool IsStyleSheetValue(uint metadata)
            => family == CodeBlockLanguageFamily.Css || s_engine.Value.IsStyleSheet(TokenMetadata.GetLanguageId(metadata));

        /// <summary>
        /// Whether a <c>(</c> follows (after spaces), or ends the token (Monaco's CSS takes it into the function name):
        /// the name is called or declared as a function.
        /// </summary>
        private static bool IsCall(string code, int tokenEnd, int lineEnd)
        {
            if (tokenEnd > 0 && code[tokenEnd - 1] == '(')
            {
                return true;
            }
            var next = tokenEnd;
            while (next < lineEnd && code[next] is ' ' or '\t')
            {
                next++;
            }
            if (next < lineEnd && code[next] == '<')
            {
                // A generic call (useState<number>(0), Register<Foo, int>(...)): skip the type arguments.
                next = SkipTypeArguments(code, next, lineEnd);
            }
            return next < lineEnd && code[next] == '(';
        }

        /// <summary>The index after the balanced <c>&lt;...&gt;</c> at <paramref name="start"/>, or <paramref name="lineEnd"/>.</summary>
        private static int SkipTypeArguments(string code, int start, int lineEnd)
        {
            const int MaxLength = 200;
            var depth = 0;
            var end = Math.Min(lineEnd, start + MaxLength);
            for (var i = start; i < end; i++)
            {
                switch (code[i])
                {
                    case '<':
                        depth++;
                        break;
                    case '>':
                        if (--depth == 0)
                        {
                            return i + 1;
                        }
                        break;
                    case ';' or '{' or '}':
                        // Not a type argument list (a comparison, an expression).
                        return lineEnd;
                    case '=' when i + 1 >= end || code[i + 1] != '>':
                        return lineEnd;
                }
            }
            return lineEnd;
        }

        private ImmutableArray<CodeBlockSyntaxSpan> ToLineSpans(int lineStart)
        {
            if (_scratch.Count == 0)
            {
                return ImmutableArray<CodeBlockSyntaxSpan>.Empty;
            }
            var builder = ImmutableArray.CreateBuilder<CodeBlockSyntaxSpan>(_scratch.Count);
            foreach (var span in _scratch)
            {
                builder.Add(span with { Start = span.Start - lineStart });
            }
            return builder.MoveToImmutable();
        }

        private static int FindLineByNewline(List<LineInfo> lines, int newline)
        {
            int lo = 0, hi = lines.Count - 1;
            while (lo <= hi)
            {
                var mid = (lo + hi) >>> 1;
                var value = lines[mid].Newline;
                if (value < 0 || value > newline)
                {
                    hi = mid - 1; // the last line (no '\n') sorts last
                }
                else if (value < newline)
                {
                    lo = mid + 1;
                }
                else
                {
                    return mid;
                }
            }
            return -1;
        }

        public void Dispose()
        {
            _lines = [];
            _sealedChunks = [];
            _result = null;
            _code = string.Empty;
            _tokenizer = null;
        }

        /// <summary>
        /// Immutable chunked view over per-line syntax spans so streaming appends share sealed prefix chunks
        /// instead of reallocating and copying an O(L) array on every update.
        /// </summary>
        private sealed class LineSpansSnapshot(
            ImmutableArray<CodeBlockSyntaxSpan>[][] sealedChunks,
            ImmutableArray<CodeBlockSyntaxSpan>[] tail) : IReadOnlyList<ImmutableArray<CodeBlockSyntaxSpan>>
        {
            private readonly int _sealedCount = sealedChunks.Length << ChunkShift;

            public int Count => _sealedCount + tail.Length;

            public ImmutableArray<CodeBlockSyntaxSpan> this[int index]
            {
                get
                {
                    if ((uint)index >= (uint)Count)
                    {
                        throw new ArgumentOutOfRangeException(nameof(index));
                    }
                    if (index < _sealedCount)
                    {
                        return sealedChunks[index >> ChunkShift][index & ChunkMask];
                    }
                    return tail[index - _sealedCount];
                }
            }

            public IEnumerator<ImmutableArray<CodeBlockSyntaxSpan>> GetEnumerator()
            {
                for (var c = 0; c < sealedChunks.Length; c++)
                {
                    var chunk = sealedChunks[c];
                    for (var j = 0; j < chunk.Length; j++)
                    {
                        yield return chunk[j];
                    }
                }
                for (var j = 0; j < tail.Length; j++)
                {
                    yield return tail[j];
                }
            }

            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }

        /// <param name="Newline">The offset of the '\n' that ends the line; -1 for the last line.</param>
        /// <param name="Spans">The line's role spans (offsets from the line start).</param>
        /// <param name="EndState">The tokenizer state at the end of the line (null without a tokenizer).</param>
        private readonly record struct LineInfo(int Newline, ImmutableArray<CodeBlockSyntaxSpan> Spans, IState? EndState);
    }
}
