// Ported from vscode (src/vs/editor/common/diff/defaultLinesDiffComputer/algorithms/myersDiffAlgorithm.ts, commit
// b57d5c9e), MIT license.
// Differences: the negative-index arrays grow by doubling for both value types and paths (upstream's
// FastArrayNegativeIndices relies on JavaScript arrays growing by themselves).

using System.Buffers;

namespace TKCode.Arc.Editor.Diff.Algorithms;

/// <summary>An O(ND) diff algorithm that has a quadratic space worst-case complexity.</summary>
internal sealed class MyersDiffAlgorithm : IDiffAlgorithm
{
    public DiffAlgorithmResult Compute(ISequence seq1, ISequence seq2, ITimeout? timeout = null)
    {
        timeout ??= InfiniteTimeout.Instance;
        // These are common special cases. The early return improves performance dramatically.
        if (seq1.Length == 0 || seq2.Length == 0)
        {
            return DiffAlgorithmResult.Trivial(seq1, seq2);
        }

        var seqX = seq1; // Text on the x axis
        var seqY = seq2; // Text on the y axis
        var seqXLen = seqX.Length;
        var seqYLen = seqY.Length;

        int GetXAfterSnake(int x, int y)
        {
            while (x < seqXLen && y < seqYLen && seqX.GetElement(x) == seqY.GetElement(y))
            {
                x++;
                y++;
            }

            return x;
        }

        var initialX = GetXAfterSnake(0, 0);
        if (initialX == seqXLen && initialX == seqYLen)
        {
            return new DiffAlgorithmResult([], false);
        }

        const int InitialDiagCap = 64;
        var vPos = ArrayPool<int>.Shared.Rent(InitialDiagCap);
        var vNeg = ArrayPool<int>.Shared.Rent(InitialDiagCap);
        var pathPos = ArrayPool<int>.Shared.Rent(InitialDiagCap);
        var pathNeg = ArrayPool<int>.Shared.Rent(InitialDiagCap);
        var snakes = ArrayPool<SnakeNode>.Shared.Rent(256);

        Array.Clear(vPos, 0, vPos.Length);
        Array.Clear(vNeg, 0, vNeg.Length);
        Array.Fill(pathPos, -1, 0, pathPos.Length);
        Array.Fill(pathNeg, -1, 0, pathNeg.Length);

        var snakeCount = 0;

        try
        {
            var d = 0;
            // V[k]: X value of longest d-line that ends in diagonal k.
            // d-line: path from (0,0) to (x,y) that uses exactly d non-diagonals.
            // diagonal k: Set of points (x,y) with x-y = k.
            vPos[0] = initialX;
            pathPos[0] = initialX == 0 ? -1 : AddSnake(ref snakes, ref snakeCount, -1, 0, 0, initialX);

            var k = 0;

            while (true)
            {
                d++;
                if (!timeout.IsValid())
                {
                    return DiffAlgorithmResult.TrivialTimedOut(seqX, seqY);
                }

                // The paper has `for (k = -d; k <= d; k += 2)`, but we can ignore diagonals that cannot influence the result.
                var lowerBound = -Math.Min(d, seqYLen + (d % 2));
                var upperBound = Math.Min(d, seqXLen + (d % 2));
                var found = false;
                for (k = lowerBound; k <= upperBound; k += 2)
                {
                    // We can use the X values of (d-1)-lines to compute X value of the longest d-lines.
                    var maxXofDLineTop = k == upperBound ? -1 : GetDiag(vPos, vNeg, k + 1, 0); // We take a vertical non-diagonal (add a symbol in seqX)
                    var maxXofDLineLeft = k == lowerBound ? -1 : GetDiag(vPos, vNeg, k - 1, 0) + 1; // We take a horizontal non-diagonal (+1 x) (delete a symbol in seqX)
                    var x = Math.Min(Math.Max(maxXofDLineTop, maxXofDLineLeft), seqXLen);
                    var y = x - k;
                    if (x > seqXLen || y > seqYLen)
                    {
                        // This diagonal is irrelevant for the result.
                        continue;
                    }

                    var newMaxX = GetXAfterSnake(x, y);
                    SetDiag(ref vPos, ref vNeg, k, newMaxX, 0);
                    var lastPath = x == maxXofDLineTop ? GetDiag(pathPos, pathNeg, k + 1, -1) : GetDiag(pathPos, pathNeg, k - 1, -1);
                    var nextPath = newMaxX != x ? AddSnake(ref snakes, ref snakeCount, lastPath, x, y, newMaxX - x) : lastPath;
                    SetDiag(ref pathPos, ref pathNeg, k, nextPath, -1);

                    if (newMaxX == seqXLen && newMaxX - k == seqYLen)
                    {
                        found = true;
                        break;
                    }
                }

                if (found)
                {
                    break;
                }
            }

            var pathIdx = GetDiag(pathPos, pathNeg, k, -1);
            var result = new List<SequenceDiff>();
            var lastAligningPosS1 = seqXLen;
            var lastAligningPosS2 = seqYLen;

            while (true)
            {
                int endX;
                int endY;
                if (pathIdx >= 0)
                {
                    var node = snakes[pathIdx];
                    endX = node.X + node.Length;
                    endY = node.Y + node.Length;
                }
                else
                {
                    endX = 0;
                    endY = 0;
                }

                if (endX != lastAligningPosS1 || endY != lastAligningPosS2)
                {
                    result.Add(new SequenceDiff(new OffsetRange(endX, lastAligningPosS1), new OffsetRange(endY, lastAligningPosS2)));
                }

                if (pathIdx < 0)
                {
                    break;
                }

                var cur = snakes[pathIdx];
                lastAligningPosS1 = cur.X;
                lastAligningPosS2 = cur.Y;
                pathIdx = cur.Prev;
            }

            result.Reverse();
            return new DiffAlgorithmResult(result, false);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(vPos);
            ArrayPool<int>.Shared.Return(vNeg);
            ArrayPool<int>.Shared.Return(pathPos);
            ArrayPool<int>.Shared.Return(pathNeg);
            ArrayPool<SnakeNode>.Shared.Return(snakes);
        }
    }

    private readonly struct SnakeNode(int prev, int x, int y, int length)
    {
        public readonly int Prev = prev;
        public readonly int X = x;
        public readonly int Y = y;
        public readonly int Length = length;
    }

    private static int AddSnake(ref SnakeNode[] snakes, ref int count, int prev, int x, int y, int length)
    {
        if (count == snakes.Length)
        {
            var grown = ArrayPool<SnakeNode>.Shared.Rent(snakes.Length * 2);
            Array.Copy(snakes, grown, count);
            ArrayPool<SnakeNode>.Shared.Return(snakes);
            snakes = grown;
        }

        var idx = count++;
        snakes[idx] = new SnakeNode(prev, x, y, length);
        return idx;
    }

    private static int GetDiag(int[] pos, int[] neg, int idx, int defaultValue)
    {
        if (idx < 0)
        {
            var n = -idx - 1;
            return n < neg.Length ? neg[n] : defaultValue;
        }

        return idx < pos.Length ? pos[idx] : defaultValue;
    }

    private static void SetDiag(ref int[] pos, ref int[] neg, int idx, int value, int fillValue)
    {
        if (idx < 0)
        {
            var n = -idx - 1;
            if (n >= neg.Length)
            {
                GrowDiag(ref neg, n, fillValue);
            }

            neg[n] = value;
        }
        else
        {
            if (idx >= pos.Length)
            {
                GrowDiag(ref pos, idx, fillValue);
            }

            pos[idx] = value;
        }
    }

    private static void GrowDiag(ref int[] arr, int requiredIdx, int fillValue)
    {
        var oldLen = arr.Length;
        var grown = ArrayPool<int>.Shared.Rent(Math.Max(oldLen * 2, requiredIdx + 1));
        Array.Copy(arr, grown, oldLen);
        if (fillValue == 0)
        {
            Array.Clear(grown, oldLen, grown.Length - oldLen);
        }
        else
        {
            Array.Fill(grown, fillValue, oldLen, grown.Length - oldLen);
        }

        ArrayPool<int>.Shared.Return(arr);
        arr = grown;
    }
}
