using System.Text;
using BenchmarkDotNet.Attributes;
using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Languages.BuiltIn;
using TKCode.Arc.Editor.Model;
using TKCode.Arc.Editor.Standalone;

namespace TKCode.Arc.Editor.Benchmarks;

/// <summary>
/// Monarch syntax tokenization: full-file tokenization of C#, TypeScript and embedded HTML (JS + CSS), and
/// incremental single-line re-tokenization after an edit.
/// </summary>
[MemoryDiagnoser]
public class TokenizationBenchmarks
{
    private LanguageServices _services = null!;
    private ITokenizationSupport _csharpTokenizer = null!;
    private ITokenizationSupport _tsTokenizer = null!;
    private ITokenizationSupport _htmlTokenizer = null!;
    private string[] _csharpLines = null!;
    private string[] _tsLines = null!;
    private string[] _htmlLines = null!;
    private TextModel _incrementalModel = null!;
    private int _editLine;

    [Params(2_000)]
    public int LineCount { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _services = new LanguageServices();
        CsharpLanguage.Definition.Register(_services);
        TypescriptLanguage.Definition.Register(_services);
        HtmlLanguage.Definition.Register(_services);
        JavascriptLanguage.Definition.Register(_services);
        CssLanguage.Definition.Register(_services);
        _services.ThemeService.SetTheme(StandaloneTheme.VsDarkThemeName);

        _csharpTokenizer = _services.TokenizationRegistry.GetOrCreateAsync("csharp").GetAwaiter().GetResult()!;
        _tsTokenizer = _services.TokenizationRegistry.GetOrCreateAsync("typescript").GetAwaiter().GetResult()!;
        _htmlTokenizer = _services.TokenizationRegistry.GetOrCreateAsync("html").GetAwaiter().GetResult()!;

        _csharpLines = CreateLines(s_csharpSample, LineCount);
        _tsLines = CreateLines(s_tsSample, LineCount);
        _htmlLines = CreateLines(s_htmlSample, LineCount);

        _incrementalModel = CreateTokenizedModel(_csharpLines, "csharp");
        _incrementalModel.Tokenization.ForceTokenization(_incrementalModel.GetLineCount());
        _editLine = _incrementalModel.GetLineCount() / 2;
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _incrementalModel.Dispose();
        _services.Dispose();
    }

    [Benchmark]
    public long Tokenize_CSharp_Full() => TokenizeAll(_csharpTokenizer, _csharpLines);

    [Benchmark]
    public long Tokenize_TypeScript_Full() => TokenizeAll(_tsTokenizer, _tsLines);

    [Benchmark]
    public long Tokenize_HtmlEmbedded_Full() => TokenizeAll(_htmlTokenizer, _htmlLines);

    [Benchmark]
    public int Tokenize_CSharp_IncrementalEdit()
    {
        var col = _incrementalModel.GetLineMaxColumn(_editLine);
        _incrementalModel.ApplyEdits([EditOperation.Insert(new TextPosition(_editLine, col), " ")]);
        _incrementalModel.Tokenization.ForceTokenization(_editLine + 1);
        _incrementalModel.ApplyEdits([EditOperation.Delete(new TextRange(_editLine, col, _editLine, col + 1))]);
        _incrementalModel.Tokenization.ForceTokenization(_editLine + 1);
        return _incrementalModel.Tokenization.GetLineTokens(_editLine).GetCount();
    }

    private TextModel CreateTokenizedModel(string[] lines, string languageId)
    {
        var sb = new StringBuilder(lines.Length * 48);
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                sb.Append('\n');
            }

            sb.Append(lines[i]);
        }

        _services.LanguageService.Codec.Register(languageId);
        return new TextModel(
            sb.ToString(),
            languageId,
            TextModel.DefaultCreationOptions,
            Documents.CreateUndoRedoService(),
            languageIdCodec: _services.LanguageService.Codec,
            tokenizationRegistry: _services.TokenizationRegistry);
    }

    private static long TokenizeAll(ITokenizationSupport tokenizer, string[] lines)
    {
        var state = tokenizer.GetInitialState();
        long total = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            var result = tokenizer.TokenizeEncoded(lines[i], hasEOL: true, state);
            total += result.Tokens.Length;
            state = result.EndState;
        }

        return total;
    }

    private static string[] CreateLines(string[] template, int count)
    {
        var result = new string[count];
        for (var i = 0; i < count; i++)
        {
            result[i] = template[i % template.Length];
        }

        return result;
    }

    private static readonly string[] s_csharpSample =
    [
        "using System.Collections.Generic;",
        "namespace Sample.Editor;",
        "/// <summary>Computes a weighted score for a range.</summary>",
        "public sealed class Scorer<T> where T : notnull",
        "{",
        "    private readonly Dictionary<string, int> _weights = new();",
        "    public double Compute(ReadOnlySpan<char> input, int offset = 0)",
        "    {",
        "        // scan identifiers, strings and numeric literals",
        "        var text = \"hello \\\"world\\\" 12345\";",
        "        if (input.Length > 0 && _weights.TryGetValue(text, out var w))",
        "        {",
        "            return (w * 3.14159) + offset;",
        "        }",
        "        return 0d;",
        "    }",
        "}",
    ];

    private static readonly string[] s_tsSample =
    [
        "export interface EditorRange { readonly startLine: number; readonly endLine: number; }",
        "export class DocumentIndexer<T extends EditorRange> {",
        "    private readonly items = new Map<string, T[]>();",
        "    public query(key: string, limit = 100): readonly T[] {",
        "        const list = this.items.get(key) ?? [];",
        "        /* filter visible ranges and keep the top slice */",
        "        return list.filter(r => r.endLine >= r.startLine).slice(0, limit);",
        "    }",
        "}",
    ];

    private static readonly string[] s_htmlSample =
    [
        "<div class=\"editor-panel\" data-id=\"42\">",
        "  <style>.editor-panel { color: #1e1e1e; font-size: 14px; padding: 4px 8px; }</style>",
        "  <script>const sum = (a, b) => a + b; console.log('value:', sum(1, 2));</script>",
        "  <span class=\"label\">Hello &amp; World</span>",
        "</div>",
    ];
}
