// Compares the TextMate and Monarch code highlighting engines of TKCode.Arc.Highlighting on the path Markdown fenced
// code and CodeBlock take (ICodeSyntaxHighlighter sessions that return Arc role spans).
//
// Build:                    dotnet build -c Release tools/highlighting/Benchmarks
// Steady state (BDN):       <exe> bdn --filter '*' [--job short]
// First highlight (cold):   <exe> coldall [repetitions]   (fresh process per engine and language)
// Role agreement:           <exe> fidelity
// CodeBlockTests' roles:    <exe> check
// where <exe> is tools/highlighting/Benchmarks/bin/Release/net10.0/TKCode.Arc.Highlighting.Benchmarks

using System.Diagnostics;
using System.Globalization;
using BenchmarkDotNet.Running;
using TKCode.Arc;
using TKCode.Arc.Highlighting.Benchmarks;

var mode = args.Length > 0 ? args[0] : "help";
switch (mode)
{
    case "bdn":
        BenchmarkSwitcher.FromAssembly(typeof(HighlightBenchmarks).Assembly).Run(args[1..]);
        break;
    case "cold":
        Cold.RunOne(Enum.Parse<Engine>(args[1]), args[2]);
        break;
    case "coldall":
        Cold.RunAll(args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 5);
        break;
    case "fidelity":
        Fidelity.Run();
        break;
    case "check":
        return RoleCheck.Run();
    case "coverage":
        return Coverage.Run();
    case "tokens":
        {
            // Raw Monarch token types of one line (debugging the role table).
            var services = new TKCode.Arc.Editor.Languages.LanguageServices();
            foreach (var language in TKCode.Arc.Editor.Languages.BuiltIn.BuiltInLanguages.All)
            {
                language.RegisterPermanent(services);
            }
            var tokenizer = services.TokenizationRegistry.GetOrCreateAsync(args[1]).GetAwaiter().GetResult()!;
            var result = tokenizer.Tokenize(args[2], true, tokenizer.GetInitialState());
            foreach (var token in result.Tokens)
            {
                Console.WriteLine($"{token.Offset,4} {token.Type}");
            }
            break;
        }
    case "diff":
        Fidelity.Dump(args[1], args.Length > 2 ? int.Parse(args[2], CultureInfo.InvariantCulture) : 20);
        break;
    default:
        Console.WriteLine("Modes: bdn, cold <engine> <language|all>, coldall [n], fidelity, check (see Program.cs).");
        break;
}
return 0;

internal static class Cold
{
    /// <summary>In a fresh process: the first highlight of a 120-line block, then a second one with a new session.</summary>
    public static void RunOne(Engine engine, string language)
    {
        var languages = language == "all" ? Corpus.Languages : [language];
        var blocks = languages.Select(l => Corpus.Samples[l].Block).ToArray();
        var workingSet = Environment.WorkingSet;
        var allocated = GC.GetTotalAllocatedBytes(precise: true);
        var started = Stopwatch.GetTimestamp();
        var highlighter = Corpus.Highlighter(engine);
        for (var i = 0; i < languages.Length; i++)
        {
            using var session = highlighter.CreateSession(languages[i]);
            session.Update(blocks[i]);
        }
        var first = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        var firstAllocated = GC.GetTotalAllocatedBytes(precise: true) - allocated;

        started = Stopwatch.GetTimestamp();
        for (var i = 0; i < languages.Length; i++)
        {
            using var session = highlighter.CreateSession(languages[i]);
            session.Update(blocks[i]);
        }
        var second = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var retained = GC.GetTotalMemory(forceFullCollection: true);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{first:F2} {second:F2} {firstAllocated} {retained} {Environment.WorkingSet - workingSet}"));
    }

    public static void RunAll(int repetitions)
    {
        var exe = Environment.ProcessPath!;
        Console.WriteLine($"First highlight of a {Sample.BlockLines}-line block in a fresh process (median of {repetitions}).");
        Console.WriteLine("first = grammar/lexer load + tokenize; second = a new session after that; alloc = bytes allocated by the first;");
        Console.WriteLine("heap = managed heap after a full GC; ws = working set growth (native code, Oniguruma, mapped files).");
        Console.WriteLine();
        Console.WriteLine($"{"language",-8} | {"engine",-8} | {"first ms",9} | {"second ms",9} | {"alloc MB",8} | {"heap MB",7} | {"ws MB",6}");
        Console.WriteLine(new string('-', 74));
        foreach (var language in Corpus.Languages.Append("all"))
        {
            foreach (var engine in Enum.GetValues<Engine>())
            {
                var runs = new List<double[]>();
                for (var i = 0; i < repetitions; i++)
                {
                    var info = new ProcessStartInfo(exe, ["cold", engine.ToString(), language]) { RedirectStandardOutput = true };
                    using var process = Process.Start(info)!;
                    var line = process.StandardOutput.ReadToEnd().Trim().Split('\n')[^1];
                    process.WaitForExit();
                    runs.Add(line.Split(' ').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray());
                }
                double Median(int column)
                {
                    var values = runs.Select(r => r[column]).Order().ToArray();
                    return values[values.Length / 2];
                }
                const double mb = 1024 * 1024;
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{language,-8} | {engine,-8} | {Median(0),9:F1} | {Median(1),9:F2} | {Median(2) / mb,8:F1} | {Median(3) / mb,7:F1} | {Median(4) / mb,6:F1}"));
            }
        }
    }
}

internal static class Fidelity
{
    /// <summary>For each sample: the share of non-blank characters both engines give the same role, and where they differ.</summary>
    public static void Run()
    {
        Console.WriteLine("Share of non-blank characters with the same Arc role (TextMate vs Monarch), whole files.");
        Console.WriteLine();
        foreach (var (language, text) in Corpus.Languages.Select(l => (l, Corpus.Samples[l].Text)).Concat(ExtraSamples.Texts.Select(e => (e.Key, e.Value))))
        {
            var textMate = Roles(Engine.TextMate, language, text);
            var monarch = Roles(Engine.Monarch, language, text);
            var total = 0;
            var same = 0;
            var confusion = new Dictionary<(CodeBlockSyntaxKind, CodeBlockSyntaxKind), int>();
            for (var i = 0; i < text.Length; i++)
            {
                if (char.IsWhiteSpace(text[i]))
                {
                    continue;
                }
                total++;
                if (textMate[i] == monarch[i])
                {
                    same++;
                }
                else
                {
                    var key = (textMate[i], monarch[i]);
                    confusion[key] = confusion.GetValueOrDefault(key) + 1;
                }
            }
            var top = string.Join(", ", confusion.OrderByDescending(p => p.Value).Take(4)
                .Select(p => $"{p.Key.Item1}->{p.Key.Item2} {100.0 * p.Value / total:F1}%"));
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{language,-7} {100.0 * same / total,5:F1}%   TextMate->Monarch: {top}"));
        }
    }

    /// <summary>Lines where the engines differ: the text, then one letter per character for each engine.</summary>
    public static void Dump(string language, int maxLines)
    {
        const string letters = ".csnktfpgu+-"; // None comment string number keyword type function property tag punctuation
        var text = ExtraSamples.Texts.TryGetValue(language, out var extra) ? extra : Corpus.Samples[language].Text;
        var textMate = Roles(Engine.TextMate, language, text);
        var monarch = Roles(Engine.Monarch, language, text);
        var start = 0;
        var shown = 0;
        while (start <= text.Length && shown < maxLines)
        {
            var newline = text.IndexOf('\n', start);
            var end = newline < 0 ? text.Length : newline;
            var differs = false;
            for (var i = start; i < end; i++)
            {
                differs |= !char.IsWhiteSpace(text[i]) && textMate[i] != monarch[i];
            }
            if (differs)
            {
                shown++;
                Console.WriteLine("   " + text[start..end]);
                Console.WriteLine("TM " + new string(textMate[start..end].Select(k => letters[(int)k]).ToArray()));
                Console.WriteLine("MO " + new string(monarch[start..end].Select(k => letters[(int)k]).ToArray()));
            }
            if (newline < 0)
            {
                break;
            }
            start = newline + 1;
        }
    }

    public static CodeBlockSyntaxKind[] Roles(Engine engine, string language, string text)
    {
        using var session = Corpus.Highlighter(engine).CreateSession(language);
        var spans = new List<CodeBlockSyntaxSpan>();
        CodeBlockHighlighter.AppendSpans(text, session.Update(text), spans);
        var roles = new CodeBlockSyntaxKind[text.Length];
        foreach (var span in spans)
        {
            Array.Fill(roles, span.Kind, span.Start, Math.Min(span.Length, text.Length - span.Start));
        }
        return roles;
    }
}

/// <summary>The role expectations of tests/TKCode.Arc.Tests/Tables/CodeBlockTests.cs, against the Monarch engine.</summary>
internal static class RoleCheck
{
    private static int s_failed;
    private static int s_total;

    public static int Run()
    {
        Expect("cs", """
            public sealed class Cart : Control
            {
                // Totals update when an item changes.
                private int _count = 42;
                public string Name { get; set; } = "Arc";
                public Task<int> RunAsync(string name) => Task.FromResult(name.Length + 1);
            }
            """,
            ("public", CodeBlockSyntaxKind.Keyword), ("sealed", CodeBlockSyntaxKind.Keyword), ("Cart", CodeBlockSyntaxKind.Type),
            ("Control", CodeBlockSyntaxKind.Type), ("// Totals update when an item changes.", CodeBlockSyntaxKind.Comment),
            ("42", CodeBlockSyntaxKind.Number), ("\"Arc\"", CodeBlockSyntaxKind.String), ("RunAsync", CodeBlockSyntaxKind.Function),
            ("FromResult", CodeBlockSyntaxKind.Function), ("{", CodeBlockSyntaxKind.Punctuation), ("=>", CodeBlockSyntaxKind.Punctuation),
            ("_count", CodeBlockSyntaxKind.None));
        Expect("ts", "export function greet(name: string): string { return `Hi ${name}` + 42; } // done",
            ("export", CodeBlockSyntaxKind.Keyword), ("function", CodeBlockSyntaxKind.Keyword), ("return", CodeBlockSyntaxKind.Keyword),
            ("greet", CodeBlockSyntaxKind.Function), ("string", CodeBlockSyntaxKind.Type), ("`Hi ", CodeBlockSyntaxKind.String),
            ("42", CodeBlockSyntaxKind.Number), ("// done", CodeBlockSyntaxKind.Comment), ("(", CodeBlockSyntaxKind.Punctuation),
            ("+", CodeBlockSyntaxKind.Punctuation));
        Expect("tsx", "<Button onClick={go} variant=\"primary\">Save</Button>",
            ("Button", CodeBlockSyntaxKind.Type), ("onClick", CodeBlockSyntaxKind.Property), ("\"primary\"", CodeBlockSyntaxKind.String),
            ("<", CodeBlockSyntaxKind.Punctuation));
        Expect("tsx", "<div className=\"a\" />", ("div", CodeBlockSyntaxKind.Tag));
        Expect("json", "{ \"name\": \"Arc\", \"stars\": 12.5, \"private\": true, \"license\": null }",
            ("\"name\"", CodeBlockSyntaxKind.Property), ("\"Arc\"", CodeBlockSyntaxKind.String), ("12.5", CodeBlockSyntaxKind.Number),
            ("true", CodeBlockSyntaxKind.Keyword), ("null", CodeBlockSyntaxKind.Keyword), ("{", CodeBlockSyntaxKind.Punctuation),
            (":", CodeBlockSyntaxKind.Punctuation));
        Expect("axaml", "<!-- note -->\n<arc:Button Variant=\"Ghost\" Content=\"Save\" />\n<!--\n  two lines\n-->",
            ("<!-- note -->", CodeBlockSyntaxKind.Comment), ("two lines", CodeBlockSyntaxKind.Comment), ("Button", CodeBlockSyntaxKind.Tag),
            ("Variant", CodeBlockSyntaxKind.Property), ("\"Ghost\"", CodeBlockSyntaxKind.String), ("/>", CodeBlockSyntaxKind.Punctuation));
        Expect("html", "<div class=\"card\">Hi</div>",
            ("div", CodeBlockSyntaxKind.Tag), ("class", CodeBlockSyntaxKind.Property), ("\"card\"", CodeBlockSyntaxKind.String),
            ("Hi", CodeBlockSyntaxKind.None));
        Expect("diff", "diff --git a/app.cs b/app.cs\n--- a/app.cs\n+++ b/app.cs\n@@ -1,3 +1,3 @@\n using System;\n-var count = 1;\n+var count = 2;\n",
            ("+var count = 2;", CodeBlockSyntaxKind.Inserted), ("-var count = 1;", CodeBlockSyntaxKind.Deleted),
            ("--- a/app.cs", CodeBlockSyntaxKind.Punctuation), ("@@ -1,3 +1,3 @@", CodeBlockSyntaxKind.Punctuation),
            (" using System;", CodeBlockSyntaxKind.None));
        Expect("yaml", "name: ci\non:\n  push:\n    branches: [main] # only main\njobs:\n  build:\n    runs-on: ubuntu-latest\n    timeout-minutes: 30",
            ("name", CodeBlockSyntaxKind.Property), ("runs-on", CodeBlockSyntaxKind.Property), ("# only main", CodeBlockSyntaxKind.Comment),
            ("30", CodeBlockSyntaxKind.Number));
        Expect("css", ".card:hover { color: #fff; padding: 4px 8px; }",
            ("color", CodeBlockSyntaxKind.Property), ("4px", CodeBlockSyntaxKind.Number), ("{", CodeBlockSyntaxKind.Punctuation));
        Expect("python", "def greet(name: str) -> str:\n    # say hi\n    return f\"Hi {name}\" + str(42)",
            ("def", CodeBlockSyntaxKind.Keyword), ("greet", CodeBlockSyntaxKind.Function), ("# say hi", CodeBlockSyntaxKind.Comment),
            ("return", CodeBlockSyntaxKind.Keyword), ("42", CodeBlockSyntaxKind.Number));
        Expect("bash", "# build\nexport OUT=\"$HOME/out\"\nif [ -d \"$OUT\" ]; then echo done; fi",
            ("# build", CodeBlockSyntaxKind.Comment), ("if", CodeBlockSyntaxKind.Keyword), ("/out\"", CodeBlockSyntaxKind.String));
        Expect("bash", "root=\"$(dirname \"$0\")/lib\"; echo ok",
            ("/lib\"", CodeBlockSyntaxKind.String), ("echo", CodeBlockSyntaxKind.Function));

        foreach (var plain in new[] { "text", "plaintext", "txt", "no-such-language" })
        {
            Check(!MonarchCodeHighlighter.Shared.SupportsLanguage(plain), $"{plain} is plain");
        }
        foreach (var name in new[] { "C#", "language-python", "{.AXAML}", "golang", "rs", "kt", "sql", "dockerfile", "toml" })
        {
            Check(MonarchCodeHighlighter.Shared.SupportsLanguage(name), $"{name} is supported");
        }
        Console.WriteLine($"{s_total - s_failed}/{s_total} expectations hold.");
        return s_failed == 0 ? 0 : 1;
    }

    private static void Expect(string language, string code, params (string Text, CodeBlockSyntaxKind Kind)[] expectations)
    {
        var roles = Fidelity.Roles(Engine.Monarch, language, code);
        foreach (var (text, kind) in expectations)
        {
            var index = code.IndexOf(text, StringComparison.Ordinal);
            var kinds = Enumerable.Range(index, text.Length).Select(i => roles[i]).Distinct().ToList();
            Check(kinds.Count == 1 && kinds[0] == kind, $"{language}: '{text}' is {kind} (got {string.Join("/", kinds)})");
        }
    }

    private static void Check(bool condition, string what)
    {
        s_total++;
        if (!condition)
        {
            s_failed++;
            Console.WriteLine("FAIL " + what);
        }
    }
}
