namespace TKCode.Arc.Qr;

/// <summary>
/// Evaluates the four ISO/IEC 18004 section 7.8.3.1 mask penalty rules (N1–N4) directly on the packed cell array
/// (combining dark-module counting for N4 into the row pass and avoiding multiplications in the column pass).
/// </summary>
internal static class QrMaskEvaluator
{
    private const int PenaltyN1 = 3;
    private const int PenaltyN2 = 3;
    private const int PenaltyN3 = 40;
    private const int PenaltyN4 = 10;

    public static int ComputePenaltyScore(byte[] cells, int size)
    {
        int result = 0;
        int dark = 0;
        Span<int> runHistory = stackalloc int[7];

        // Rule N1 + N3 on rows, plus dark count for Rule N4.
        for (int y = 0; y < size; y++)
        {
            int runColor = 0;
            int runX = 0;
            runHistory.Clear();
            int rowOffset = y * size;
            for (int x = 0; x < size; x++)
            {
                int color = cells[rowOffset + x] & QrMatrix.DarkBit;
                dark += color;
                if (color == runColor)
                {
                    runX++;
                    if (runX == 5)
                    {
                        result += PenaltyN1;
                    }
                    else if (runX > 5)
                    {
                        result++;
                    }
                }
                else
                {
                    FinderPenaltyAddHistory(runX, runHistory, size);
                    if (runColor == 0)
                    {
                        result += FinderPenaltyCountPatterns(runHistory) * PenaltyN3;
                    }
                    runColor = color;
                    runX = 1;
                }
            }
            result += FinderPenaltyTerminateAndCount(runColor != 0, runX, runHistory, size) * PenaltyN3;
        }

        // Rule N1 + N3 on columns (stride addition avoids inner multiplication).
        for (int x = 0; x < size; x++)
        {
            int runColor = 0;
            int runY = 0;
            runHistory.Clear();
            int idx = x;
            for (int y = 0; y < size; y++, idx += size)
            {
                int color = cells[idx] & QrMatrix.DarkBit;
                if (color == runColor)
                {
                    runY++;
                    if (runY == 5)
                    {
                        result += PenaltyN1;
                    }
                    else if (runY > 5)
                    {
                        result++;
                    }
                }
                else
                {
                    FinderPenaltyAddHistory(runY, runHistory, size);
                    if (runColor == 0)
                    {
                        result += FinderPenaltyCountPatterns(runHistory) * PenaltyN3;
                    }
                    runColor = color;
                    runY = 1;
                }
            }
            result += FinderPenaltyTerminateAndCount(runColor != 0, runY, runHistory, size) * PenaltyN3;
        }

        // Rule N2: 2×2 blocks of modules having the same color.
        for (int y = 0; y < size - 1; y++)
        {
            int row0 = y * size;
            int row1 = row0 + size;
            for (int x = 0; x < size - 1; x++)
            {
                int color = cells[row0 + x] & QrMatrix.DarkBit;
                if (color == (cells[row0 + x + 1] & QrMatrix.DarkBit)
                    && color == (cells[row1 + x] & QrMatrix.DarkBit)
                    && color == (cells[row1 + x + 1] & QrMatrix.DarkBit))
                {
                    result += PenaltyN2;
                }
            }
        }

        // Rule N4: balance of dark and light modules.
        int total = size * size;
        int k = (Math.Abs(dark * 20 - total * 10) + total - 1) / total - 1;
        if (k > 0)
        {
            result += k * PenaltyN4;
        }

        return result;
    }

    private static int FinderPenaltyCountPatterns(ReadOnlySpan<int> runHistory)
    {
        int n = runHistory[1];
        if (n <= 0)
        {
            return 0;
        }
        if (runHistory[2] != n || runHistory[3] != n * 3 || runHistory[4] != n || runHistory[5] != n)
        {
            return 0;
        }
        return (runHistory[0] >= n * 4 && runHistory[6] >= n ? 1 : 0)
             + (runHistory[6] >= n * 4 && runHistory[0] >= n ? 1 : 0);
    }

    private static int FinderPenaltyTerminateAndCount(bool currentRunColor, int currentRunLength, Span<int> runHistory, int size)
    {
        if (currentRunColor)
        {
            FinderPenaltyAddHistory(currentRunLength, runHistory, size);
            currentRunLength = 0;
        }
        currentRunLength += size;
        FinderPenaltyAddHistory(currentRunLength, runHistory, size);
        return FinderPenaltyCountPatterns(runHistory);
    }

    private static void FinderPenaltyAddHistory(int currentRunLength, Span<int> runHistory, int size)
    {
        if (runHistory[0] == 0)
        {
            currentRunLength += size;
        }
        runHistory[6] = runHistory[5];
        runHistory[5] = runHistory[4];
        runHistory[4] = runHistory[3];
        runHistory[3] = runHistory[2];
        runHistory[2] = runHistory[1];
        runHistory[1] = runHistory[0];
        runHistory[0] = currentRunLength;
    }
}
