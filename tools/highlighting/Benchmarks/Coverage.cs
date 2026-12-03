using TextMateSharp.Grammars;
using TKCode.Arc;

namespace TKCode.Arc.Highlighting.Benchmarks;

/// <summary>
/// Every name the TextMate engine highlights (StreamMark's fence aliases, and each TextMateSharp grammar's id, aliases
/// and extensions) that the Monarch engine does not.
/// </summary>
internal static class Coverage
{
    // StreamMark.TextMate's LanguageAliases keys (internal there).
    private static readonly string[] s_fenceNames =
    [
        "cs", "csharp", "c#", "c-sharp", "csx", "cake", "js", "javascript", "mjs", "cjs", "node", "ecmascript", "es6", "jsx",
        "javascriptreact", "ts", "typescript", "mts", "cts", "tsx", "typescriptreact", "py", "python", "python3", "py3", "pyw",
        "gyp", "sh", "bash", "shell", "zsh", "ksh", "console", "shellscript", "shell-session", "shellsession", "terminal", "ps1",
        "powershell", "pwsh", "ps", "psm1", "psd1", "bat", "cmd", "batch", "batchfile", "json", "json5", "jsonc", "jsonl", "ndjson",
        "geojson", "yaml", "yml", "toml", "ini", "cfg", "conf", "properties", "editorconfig", "gitconfig", "xml", "svg", "xaml",
        "axaml", "xsd", "plist", "csproj", "fsproj", "vbproj", "props", "targets", "msbuild", "nuspec", "resx", "rss", "atom",
        "wsdl", "manifest", "xsl", "xslt", "dockerfile", "docker", "containerfile", "makefile", "make", "mk", "mak", "diff",
        "patch", "udiff", "gitignore", "ignore", "dockerignore", "log", "md", "markdown", "mkd", "mdown", "html", "htm", "xhtml",
        "shtml", "vue", "svelte", "css", "scss", "less", "tex", "latex", "bibtex", "bib", "adoc", "asciidoc", "typ", "typst",
        "razor", "cshtml", "hbs", "handlebars", "pug", "jade", "rs", "rust", "go", "golang", "java", "swift", "cpp", "c++", "cc",
        "cxx", "hpp", "hh", "hxx", "h++", "ino", "arduino", "c", "h", "cuda", "cu", "objc", "objective-c", "objectivec", "objcpp",
        "objective-cpp", "objectivecpp", "fs", "fsharp", "f#", "fsx", "fsi", "vb", "vbnet", "vb.net", "vbs", "vbscript",
        "visualbasic", "dart", "asm", "x86asm", "nasm", "x86", "assembly", "hlsl", "shaderlab", "pascal", "delphi", "pas", "rb",
        "ruby", "gemspec", "rake", "podfile", "php", "lua", "r", "rscript", "pl", "perl", "pm", "raku", "perl6", "jl", "julia",
        "groovy", "gradle", "jenkinsfile", "nextflow", "clj", "clojure", "cljs", "cljc", "edn", "coffee", "coffeescript", "sql",
        "mysql", "postgres", "postgresql", "psql", "pgsql", "sqlite", "tsql", "plsql", "mssql", "sqlserver",
    ];

    public static int Run()
    {
        var names = new SortedSet<string>(s_fenceNames, StringComparer.Ordinal);
        var owner = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var language in new RegistryOptions(ThemeName.LightPlus).GetAvailableLanguages())
        {
            var all = new List<string> { language.Id };
            all.AddRange(language.Aliases ?? []);
            all.AddRange((language.Extensions ?? []).Select(e => e.TrimStart('.')));
            foreach (var name in all.Select(n => n.ToLowerInvariant()))
            {
                names.Add(name);
                owner.TryAdd(name, language.Id);
            }
        }

        var textMate = TextMateCodeHighlighter.Shared;
        var monarch = MonarchCodeHighlighter.Shared;
        var missing = names.Where(n => n.Length > 0 && !n.Contains(' ') && textMate.SupportsLanguage(n) && !monarch.SupportsLanguage(n)).ToList();
        var known = names.Count(n => textMate.SupportsLanguage(n));
        Console.WriteLine($"{known - missing.Count}/{known} names the TextMate engine highlights resolve to Monarch.");
        Console.WriteLine("Missing: " + string.Join(' ', missing.Select(n => owner.TryGetValue(n, out var id) && id != n ? n + "=" + id : n)));
        return missing.Count == 0 ? 0 : 1;
    }
}
