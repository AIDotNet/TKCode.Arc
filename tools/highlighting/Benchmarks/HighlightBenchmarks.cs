using BenchmarkDotNet.Attributes;

namespace TKCode.Arc.Highlighting.Benchmarks;

/// <summary>
/// Steady state (grammars loaded, lexers compiled): what a Markdown code block costs once the language has been used.
/// </summary>
[MemoryDiagnoser]
public class HighlightBenchmarks
{
    private ICodeSyntaxHighlighter _highlighter = null!;
    private Sample _sample = null!;
    private string[] _chunks = [];
    private string _edited = string.Empty;
    private ICodeSyntaxSession? _editSession;
    private bool _editFlip;

    [Params(Engine.TextMate, Engine.Monarch)]
    public Engine Engine { get; set; }

    [ParamsSource(nameof(LanguageNames))]
    public string Language { get; set; } = "cs";

    public static IEnumerable<string> LanguageNames => Corpus.Languages;

    [GlobalSetup]
    public void Setup()
    {
        _highlighter = Corpus.Highlighter(Engine);
        _sample = Corpus.Samples[Language];
        // A streamed block grows by about one LLM token batch at a time.
        var block = _sample.Block;
        var chunks = new List<string>();
        for (var end = Streaming.ChunkLength; end < block.Length; end += Streaming.ChunkLength)
        {
            chunks.Add(block[..end]);
        }
        chunks.Add(block);
        _chunks = [.. chunks];

        // Warm the grammar / lexer so that the measurements are steady state.
        using (var warm = _highlighter.CreateSession(Language))
        {
            warm.Update(_sample.Text);
        }

        // One character typed in the middle of the block, then removed again.
        var middle = _sample.Block.Length / 2;
        _edited = _sample.Block.Insert(middle, "x");
        _editSession = _highlighter.CreateSession(Language);
        _editSession.Update(_sample.Block);
    }

    [GlobalCleanup]
    public void Cleanup() => _editSession?.Dispose();

    /// <summary>A whole file highlighted by a new session (a code block that arrives complete, or is scrolled into view).</summary>
    [Benchmark]
    public int Full()
    {
        using var session = _highlighter.CreateSession(Language);
        return session.Update(_sample.Text).Count;
    }

    /// <summary>A 120-line block streamed in <see cref="Streaming.ChunkLength"/>-character steps, one update per step.</summary>
    [Benchmark]
    public int Stream()
    {
        using var session = _highlighter.CreateSession(Language);
        var lines = 0;
        foreach (var chunk in _chunks)
        {
            lines = session.Update(chunk).Count;
        }
        return lines;
    }

    /// <summary>One character inserted in the middle of a 120-line block (or removed again).</summary>
    [Benchmark]
    public int Edit()
    {
        _editFlip = !_editFlip;
        return _editSession!.Update(_editFlip ? _edited : _sample.Block).Count;
    }
}

public static class Streaming
{
    public const int ChunkLength = 24;
}
