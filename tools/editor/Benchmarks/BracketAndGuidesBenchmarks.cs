using System.Text;
using BenchmarkDotNet.Attributes;
using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Languages.BuiltIn;
using TKCode.Arc.Editor.Model;
using TKCode.Arc.Editor.Standalone;

namespace TKCode.Arc.Editor.Benchmarks;

/// <summary>
/// Bracket pair colorization (2,3)-tree AST construction and incremental updates, plus viewport indent guide queries.
/// </summary>
[MemoryDiagnoser]
public class BracketAndGuidesBenchmarks
{
    private LanguageServices _services = null!;
    private string _source = null!;
    private TextModel _model = null!;
    private int _midLine;

    [Params(5_000)]
    public int LineCount { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _services = new LanguageServices();
        CsharpLanguage.Definition.Register(_services);
        _services.ThemeService.SetTheme(StandaloneTheme.VsDarkThemeName);
        _services.TokenizationRegistry.GetOrCreateAsync("csharp").GetAwaiter().GetResult();

        var sb = new StringBuilder(LineCount * 40);
        for (var i = 0; i < LineCount; i += 10)
        {
            sb.Append("public sealed class Block").Append(i).Append('\n');
            sb.Append("{\n");
            sb.Append("    public int Compute(int a, int b)\n");
            sb.Append("    {\n");
            sb.Append("        if ((a + b) > (a * 2))\n");
            sb.Append("        {\n");
            sb.Append("            return Math.Max(a, b + (a & 0xFF));\n");
            sb.Append("        }\n");
            sb.Append("        return b;\n");
            sb.Append("    }\n");
            sb.Append("}\n");
        }

        _source = sb.ToString();
        _model = CreateModel(_source);
        _model.Tokenization.ForceTokenization(_model.GetLineCount());
        _model.GetBracketPairs(_services.LanguageConfigurationService);
        _model.GetGuides(_services.LanguageConfigurationService);
        _midLine = _model.GetLineCount() / 2;
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _model.Dispose();
        _services.Dispose();
    }

    [Benchmark]
    public int BracketPairs_InitialBuild_And_QueryViewport()
    {
        using var model = CreateModel(_source);
        var part = model.GetBracketPairs(_services.LanguageConfigurationService);
        var count = 0;
        part.GetBracketPairsInRange(new TextRange(1, 1, 60, 1)).ForEach(_ => count++);
        return count;
    }

    [Benchmark]
    public int BracketPairs_IncrementalEdit_And_QueryViewport()
    {
        var part = _model.GetBracketPairs(_services.LanguageConfigurationService);
        _model.ApplyEdits([EditOperation.Insert(new TextPosition(_midLine, 1), "({[]})")]);
        var count = 0;
        part.GetBracketPairsInRange(new TextRange(_midLine - 20, 1, _midLine + 40, 1)).ForEach(_ => count++);
        _model.ApplyEdits([EditOperation.Delete(new TextRange(_midLine, 1, _midLine, 7))]);
        return count;
    }

    [Benchmark]
    public int Guides_Viewport60Lines_And_ActiveGuide()
    {
        var guides = _model.GetGuides(_services.LanguageConfigurationService);
        var levels = guides.GetLinesIndentGuides(_midLine, _midLine + 59);
        var active = guides.GetActiveIndentGuide(_midLine + 5, _midLine, _midLine + 59);
        return levels.Count + active.Indent;
    }

    private TextModel CreateModel(string text)
    {
        _services.LanguageService.Codec.Register("csharp");
        return new TextModel(
            text,
            "csharp",
            TextModel.DefaultCreationOptions,
            Documents.CreateUndoRedoService(),
            languageIdCodec: _services.LanguageService.Codec,
            tokenizationRegistry: _services.TokenizationRegistry);
    }
}
