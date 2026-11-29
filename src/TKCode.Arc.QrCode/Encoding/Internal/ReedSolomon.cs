namespace TKCode.Arc.Qr;

/// <summary>
/// Reed-Solomon error correction over GF(256) with primitive polynomial x^8 + x^4 + x^3 + x^2 + 1 (0x11D),
/// per ISO/IEC 18004 section 7.5.2. Uses static log/antilog lookup tables and cached generator polynomials
/// for O(1) Galois multiplication and zero per-block heap allocation.
/// </summary>
internal static class ReedSolomon
{
    private const int PrimitivePolynomial = 0x11D;
    private const int MaxQrEccDegree = 30;

    // 512-entry exp table avoids modulo on (log[x] + log[y]); 256-entry log table maps 1..255 -> 0..254.
    private static readonly byte[] s_exp = BuildExpTable();
    private static readonly byte[] s_log = BuildLogTable(s_exp);
    private static readonly byte[]?[] s_cachedDivisors = new byte[MaxQrEccDegree + 1][];

    private static byte[] BuildExpTable()
    {
        var exp = new byte[512];
        int v = 1;
        for (int i = 0; i < 255; i++)
        {
            exp[i] = (byte)v;
            exp[i + 255] = (byte)v;
            v <<= 1;
            if ((v & 0x100) != 0)
            {
                v ^= PrimitivePolynomial;
            }
        }
        exp[510] = exp[0];
        exp[511] = exp[1];
        return exp;
    }

    private static byte[] BuildLogTable(byte[] exp)
    {
        var log = new byte[256];
        for (int i = 0; i < 255; i++)
        {
            log[exp[i]] = (byte)i;
        }
        return log;
    }

    /// <summary>
    /// Returns the monic Reed-Solomon generator polynomial coefficients of <paramref name="degree"/>,
    /// omitting the implicit leading coefficient 1. Cached for standard QR degrees (1–30).
    /// </summary>
    public static byte[] ComputeDivisor(int degree)
    {
        if (degree < 1 || degree > 255)
        {
            throw new ArgumentOutOfRangeException(nameof(degree));
        }

        if (degree <= MaxQrEccDegree && s_cachedDivisors[degree] is { } cached)
        {
            return cached;
        }

        var result = new byte[degree];
        result[degree - 1] = 1;
        byte root = 1;
        for (int i = 0; i < degree; i++)
        {
            for (int j = 0; j < degree; j++)
            {
                result[j] = Multiply(result[j], root);
                if (j + 1 < degree)
                {
                    result[j] ^= result[j + 1];
                }
            }
            root = Multiply(root, 0x02);
        }

        if (degree <= MaxQrEccDegree)
        {
            s_cachedDivisors[degree] = result;
        }
        return result;
    }

    /// <summary>
    /// Computes the Reed-Solomon remainder of <paramref name="data"/> divided by <paramref name="divisor"/>
    /// directly into <paramref name="remainder"/> (which must have length <c>divisor.Length</c>). Zero heap allocation.
    /// </summary>
    public static void ComputeRemainder(ReadOnlySpan<byte> data, ReadOnlySpan<byte> divisor, Span<byte> remainder)
    {
        int degree = divisor.Length;
        remainder.Clear();
        var exp = s_exp;
        var log = s_log;

        for (int i = 0; i < data.Length; i++)
        {
            byte factor = (byte)(data[i] ^ remainder[0]);
            for (int j = 0; j < degree - 1; j++)
            {
                remainder[j] = remainder[j + 1];
            }
            remainder[degree - 1] = 0;

            if (factor != 0)
            {
                int logFactor = log[factor];
                for (int j = 0; j < degree; j++)
                {
                    byte d = divisor[j];
                    if (d != 0)
                    {
                        remainder[j] ^= exp[log[d] + logFactor];
                    }
                }
            }
        }
    }

    /// <summary>Allocating convenience overload used by tests.</summary>
    public static byte[] ComputeRemainder(ReadOnlySpan<byte> data, ReadOnlySpan<byte> divisor)
    {
        var result = new byte[divisor.Length];
        ComputeRemainder(data, divisor, result);
        return result;
    }

    /// <summary>Multiplies two elements in GF(256) modulo 0x11D in O(1).</summary>
    public static byte Multiply(byte x, byte y)
        => (x == 0 || y == 0) ? (byte)0 : s_exp[s_log[x] + s_log[y]];
}
