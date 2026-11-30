// Ported from vscode (src/vs/editor/common/diff/defaultLinesDiffComputer/algorithms/dynamicProgrammingDiffing.ts and
// the Array2D of defaultLinesDiffComputer/utils.ts, commit b57d5c9e), MIT license.
// Differences: the three tables are flat arrays (double scores, byte directions, int lengths) instead of Array2D.

using System.Buffers;

namespace TKCode.Arc.Editor.Diff.Algorithms;

/// <summary>An O(MN) diffing algorithm that supports a score function.</summary>
internal sealed class DynamicProgrammingDiffing : IDiffAlgorithm
{
    public DiffAlgorithmResult Compute(ISequence sequence1, ISequence sequence2, ITimeout? timeout = null) =>
        Compute(sequence1, sequence2, timeout, null);

    public DiffAlgorithmResult Compute(ISequence sequence1, ISequence sequence2, ITimeout? timeout, Func<int, int, double>? equalityScore)
    {
        timeout ??= InfiniteTimeout.Instance;
        if (sequence1.Length == 0 || sequence2.Length == 0)
        {
            return DiffAlgorithmResult.Trivial(sequence1, sequence2);
        }

        var width = sequence1.Length;
        var height = sequence2.Length;
        var cellCount = width * height;
        // Row-major by s1 (index = s1 * height + s2) so the inner s2 loop accesses memory sequentially.
        var lcsLengths = ArrayPool<double>.Shared.Rent(cellCount);
        var directions = ArrayPool<byte>.Shared.Rent(cellCount);
        var lengths = ArrayPool<int>.Shared.Rent(cellCount);

        try
        {
            // ==== Initializing lcsLengths ====
            for (var s1 = 0; s1 < width; s1++)
            {
                if (!timeout.IsValid())
                {
                    return DiffAlgorithmResult.TrivialTimedOut(sequence1, sequence2);
                }

                var e1 = sequence1.GetElement(s1);
                var rowOffset = s1 * height;
                var prevRowOffset = rowOffset - height;

                for (var s2 = 0; s2 < height; s2++)
                {
                    var index = rowOffset + s2;
                    var horizontalLen = s1 == 0 ? 0 : lcsLengths[prevRowOffset + s2];
                    var verticalLen = s2 == 0 ? 0 : lcsLengths[index - 1];

                    double extendedSeqScore;
                    if (e1 == sequence2.GetElement(s2))
                    {
                        if (s1 == 0 || s2 == 0)
                        {
                            extendedSeqScore = 0;
                        }
                        else
                        {
                            var diagIdx = prevRowOffset + s2 - 1;
                            extendedSeqScore = lcsLengths[diagIdx];
                            if (directions[diagIdx] == 3)
                            {
                                // Prefer consecutive diagonals
                                extendedSeqScore += lengths[diagIdx];
                            }
                        }

                        extendedSeqScore += equalityScore is not null ? equalityScore(s1, s2) : 1;
                    }
                    else
                    {
                        extendedSeqScore = -1;
                    }

                    var newValue = Math.Max(Math.Max(horizontalLen, verticalLen), extendedSeqScore);

                    if (newValue == extendedSeqScore)
                    {
                        // Prefer diagonals
                        var prevLen = s1 > 0 && s2 > 0 ? lengths[prevRowOffset + s2 - 1] : 0;
                        lengths[index] = prevLen + 1;
                        directions[index] = 3;
                    }
                    else if (newValue == horizontalLen)
                    {
                        lengths[index] = 0;
                        directions[index] = 1;
                    }
                    else if (newValue == verticalLen)
                    {
                        lengths[index] = 0;
                        directions[index] = 2;
                    }

                    lcsLengths[index] = newValue;
                }
            }

            // ==== Backtracking ====
            var result = new List<SequenceDiff>();
            var lastAligningPosS1 = width;
            var lastAligningPosS2 = height;

            void ReportDecreasingAligningPositions(int s1, int s2)
            {
                if (s1 + 1 != lastAligningPosS1 || s2 + 1 != lastAligningPosS2)
                {
                    result.Add(new SequenceDiff(new OffsetRange(s1 + 1, lastAligningPosS1), new OffsetRange(s2 + 1, lastAligningPosS2)));
                }

                lastAligningPosS1 = s1;
                lastAligningPosS2 = s2;
            }

            var i1 = width - 1;
            var i2 = height - 1;
            while (i1 >= 0 && i2 >= 0)
            {
                var direction = directions[(i1 * height) + i2];
                if (direction == 3)
                {
                    ReportDecreasingAligningPositions(i1, i2);
                    i1--;
                    i2--;
                }
                else if (direction == 1)
                {
                    i1--;
                }
                else
                {
                    i2--;
                }
            }

            ReportDecreasingAligningPositions(-1, -1);
            result.Reverse();
            return new DiffAlgorithmResult(result, false);
        }
        finally
        {
            ArrayPool<double>.Shared.Return(lcsLengths);
            ArrayPool<byte>.Shared.Return(directions);
            ArrayPool<int>.Shared.Return(lengths);
        }
    }
}
