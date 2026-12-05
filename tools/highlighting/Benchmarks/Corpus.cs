namespace TKCode.Arc.Highlighting.Benchmarks;

/// <summary>The two engines under comparison.</summary>
public enum Engine
{
    TextMate,
    Monarch
}

/// <summary>A source in one language: the whole file, and its first lines as a typical Markdown code block.</summary>
public sealed record Sample(string Language, string Text)
{
    /// <summary>The lines a chat answer's code block typically has.</summary>
    public const int BlockLines = 120;

    public string Block { get; } = FirstLines(Text, BlockLines);

    public int LineCount { get; } = Text.Count(c => c == '\n') + 1;

    private static string FirstLines(string text, int count)
    {
        var position = 0;
        for (var i = 0; i < count; i++)
        {
            var newline = text.IndexOf('\n', position);
            if (newline < 0)
            {
                return text;
            }
            position = newline + 1;
        }
        return text[..(position - 1)];
    }
}

/// <summary>Real files of this repository (and two written here), one per fence language.</summary>
public static class Corpus
{
    private static readonly Lazy<IReadOnlyDictionary<string, Sample>> s_samples = new(Load);

    public static IReadOnlyDictionary<string, Sample> Samples => s_samples.Value;

    /// <summary>The fence names benchmarked, in order.</summary>
    public static readonly string[] Languages = ["cs", "ts", "js", "python", "json", "xml", "yaml", "bash", "html", "css"];

    internal static ICodeSyntaxHighlighter Highlighter(Engine engine) => engine switch
    {
        Engine.TextMate => TextMateCodeHighlighter.Shared,
        _ => MonarchCodeHighlighter.Shared,
    };

    public static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "build", "Versions.props")))
        {
            directory = directory.Parent;
        }
        return directory?.FullName ?? throw new InvalidOperationException("Run from inside the repository.");
    }

    private static IReadOnlyDictionary<string, Sample> Load()
    {
        var root = RepositoryRoot();
        string Read(string path) => File.ReadAllText(Path.Combine(root, path)).Replace("\r\n", "\n");
        return new Dictionary<string, Sample>(StringComparer.Ordinal)
        {
            ["cs"] = new("cs", Read("src/TKCode.Arc/Tables/CodeBlock/CodeBlock.cs")),
            // arc-pdf.js is also valid TypeScript; read as ts it exercises the TypeScript grammars.
            ["ts"] = new("ts", Read("src/TKCode.Arc.Pdf.Browser/arc-pdf.js")),
            ["js"] = new("js", Read("src/TKCode.Arc.Video.Browser/arc-video.js")),
            ["python"] = new("python", Read("tools/templates/verify_templates.py")),
            ["json"] = new("json", Read("src/TKCode.Arc.A2UI/Protocol/Schemas/basic_catalog.json")),
            ["xml"] = new("xml", Read("src/TKCode.Arc.Blocks.Screens/Screens/Projects/KanbanBoard/Themes/KanbanBoardTheme.axaml")),
            ["yaml"] = new("yaml", Read(".github/workflows/ci.yml")),
            ["bash"] = new("bash", Read("tools/streammark/build-ratex.sh")),
            ["html"] = new("html", Html),
            ["css"] = new("css", Css),
        };
    }

    private const string Css = """
        /* Card layout for the pricing page. */
        @import url("https://fonts.example.com/inter.css");

        :root {
          --radius: 12px;
          --accent: #4f46e5;
          --shadow: 0 1px 2px rgba(0, 0, 0, 0.06), 0 8px 24px -12px rgba(0, 0, 0, 0.25);
        }

        .pricing-grid {
          display: grid;
          grid-template-columns: repeat(auto-fit, minmax(240px, 1fr));
          gap: 1.5rem;
          padding: 2rem 1rem;
        }

        .card {
          position: relative;
          border-radius: var(--radius);
          background: linear-gradient(180deg, #ffffff 0%, #f8fafc 100%);
          box-shadow: var(--shadow);
          transition: transform 160ms ease-out, box-shadow 160ms ease-out;
        }

        .card:hover,
        .card:focus-within {
          transform: translateY(-2px);
          box-shadow: 0 12px 32px -12px rgba(79, 70, 229, 0.45);
        }

        .card > .price::before {
          content: "$";
          font-size: 0.75em;
          vertical-align: super;
        }

        @media (max-width: 640px) {
          .pricing-grid {
            grid-template-columns: 1fr;
          }

          .card .features li:nth-child(n + 4) {
            display: none;
          }
        }

        @keyframes pulse {
          from { opacity: 1; }
          50% { opacity: 0.5; }
          to { opacity: 1; }
        }
        """;

    private const string Html = """
        <!DOCTYPE html>
        <html lang="en">
        <head>
          <meta charset="utf-8" />
          <meta name="viewport" content="width=device-width, initial-scale=1" />
          <title>Arc Gallery</title>
          <!-- Splash shown while the runtime downloads. -->
          <style>
            html, body { margin: 0; height: 100%; background: #0b0b0f; }
            .splash { display: flex; align-items: center; justify-content: center; height: 100%; }
            .splash .bar { width: 160px; height: 3px; border-radius: 2px; background: #27272a; overflow: hidden; }
            .splash .bar > span { display: block; height: 100%; width: 40%; background: #a1a1aa; animation: slide 1.2s ease-in-out infinite; }
            @keyframes slide { from { transform: translateX(-100%); } to { transform: translateX(250%); } }
          </style>
        </head>
        <body>
          <div id="out" class="splash" role="progressbar" aria-label="Loading">
            <div class="bar"><span></span></div>
          </div>
          <noscript>This page needs JavaScript and WebAssembly.</noscript>
          <script type="module">
            import { dotnet } from './_framework/dotnet.js';

            const started = performance.now();
            const { getAssemblyExports, getConfig, runMain } = await dotnet
              .withDiagnosticTracing(false)
              .withApplicationArgumentsFromQuery()
              .create();

            const config = getConfig();
            const exports = await getAssemblyExports(config.mainAssemblyName);
            window.addEventListener('resize', () => exports.Host.Resize(innerWidth, innerHeight));
            console.log(`booted in ${Math.round(performance.now() - started)} ms`);
            await runMain();
          </script>
        </body>
        </html>
        """;
}
