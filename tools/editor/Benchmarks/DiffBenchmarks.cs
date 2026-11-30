using BenchmarkDotNet.Attributes;
using TKCode.Arc.Editor.Diff;

namespace TKCode.Arc.Editor.Benchmarks;

/// <summary>
/// Diff engine benchmarks: DefaultLinesDiffComputer on realistic source files with edits and moved blocks.
/// </summary>
[MemoryDiagnoser]
public class DiffBenchmarks
{
    private readonly ILinesDiffComputer _computer = LinesDiffComputers.GetDefault();
    private string[] _original = null!;
    private string[] _modified5Pct = null!;
    private string[] _modifiedWithMoves = null!;

    [Params(2_000, 10_000)]
    public int LineCount { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _original = new string[LineCount];
        _modified5Pct = new string[LineCount];
        for (var i = 0; i < LineCount; i++)
        {
            var line = $"    public int Method{i % 200}(int a, int b) => (a + b) * {(i % 17) + 1}; // line {i}";
            _original[i] = line;
            _modified5Pct[i] = (i % 20 == 0)
                ? $"    public long Method{i % 200}(long a, long b) => (a + b) * {(i % 17) + 2}; // edited {i}"
                : line;
        }

        // Move a 100-line block from near the start to near the end, plus scattered edits.
        var moved = new List<string>(_modified5Pct);
        var block = moved.GetRange(100, 100);
        moved.RemoveRange(100, 100);
        moved.InsertRange(moved.Count - 150, block);
        _modifiedWithMoves = [.. moved];
    }

    [Benchmark]
    public int Diff_5PercentChanged() =>
        _computer.ComputeDiff(_original, _modified5Pct, new LinesDiffComputerOptions { IgnoreTrimWhitespace = true, MaxComputationTimeMs = 5000 }).Changes.Count;

    [Benchmark]
    public int Diff_WithMoveDetection()
    {
        var result = _computer.ComputeDiff(
            _original,
            _modifiedWithMoves,
            new LinesDiffComputerOptions { IgnoreTrimWhitespace = true, ComputeMoves = true, MaxComputationTimeMs = 5000 });
        return result.Changes.Count + result.Moves.Count;
    }
}
