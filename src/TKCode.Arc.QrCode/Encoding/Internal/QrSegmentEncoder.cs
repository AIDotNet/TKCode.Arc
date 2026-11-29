using System.Buffers;
using System.Text;

namespace TKCode.Arc.Qr;

/// <summary>
/// Compact append-only bit buffer and ISO/IEC 18004 segment encoder (Numeric, Alphanumeric, Byte UTF-8, ECI),
/// including optimal multi-segment partitioning for mixed strings. Uses bulk byte appends and pooled scratch memory
/// to minimize allocations.
/// </summary>
internal sealed class QrBitBuffer
{
    private byte[] _bytes;

    public QrBitBuffer(int initialByteCapacity = 64)
    {
        _bytes = new byte[Math.Max(16, initialByteCapacity)];
    }

    internal QrBitBuffer(byte[] backingBytes, int bitLength)
    {
        _bytes = backingBytes;
        BitLength = bitLength;
    }

    public int BitLength { get; private set; }

    public int ByteLength => (BitLength + 7) >> 3;

    public void EnsureCapacityBits(int additionalBits)
    {
        int neededBytes = (BitLength + additionalBits + 7) >> 3;
        if (neededBytes > _bytes.Length)
        {
            Array.Resize(ref _bytes, Math.Max(_bytes.Length * 2, neededBytes));
        }
    }

    public void AppendBits(int value, int length)
    {
        if (length <= 0)
        {
            return;
        }
        if (length > 31)
        {
            throw new ArgumentOutOfRangeException(nameof(length));
        }
        EnsureCapacityBits(length);

        int remaining = length;
        while (remaining > 0)
        {
            int byteIdx = BitLength >> 3;
            int bitOffset = BitLength & 7;
            int room = 8 - bitOffset;
            int take = Math.Min(room, remaining);
            int shift = remaining - take;
            int chunk = (value >> shift) & ((1 << take) - 1);
            _bytes[byteIdx] |= (byte)(chunk << (room - take));
            BitLength += take;
            remaining -= take;
        }
    }

    public void AppendBytes(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
        {
            return;
        }
        EnsureCapacityBits(data.Length * 8);
        int bitOffset = BitLength & 7;
        int byteIdx = BitLength >> 3;
        if (bitOffset == 0)
        {
            data.CopyTo(_bytes.AsSpan(byteIdx));
            BitLength += data.Length * 8;
            return;
        }

        int invOffset = 8 - bitOffset;
        for (int i = 0; i < data.Length; i++)
        {
            byte b = data[i];
            _bytes[byteIdx + i] |= (byte)(b >> bitOffset);
            _bytes[byteIdx + i + 1] = (byte)(b << invOffset);
        }
        BitLength += data.Length * 8;
    }

    public void AppendBuffer(QrBitBuffer other)
    {
        int fullBytes = other.BitLength >> 3;
        int remBits = other.BitLength & 7;
        if (fullBytes > 0)
        {
            AppendBytes(other._bytes.AsSpan(0, fullBytes));
        }
        if (remBits > 0)
        {
            AppendBits(other._bytes[fullBytes] >> (8 - remBits), remBits);
        }
    }

    public ReadOnlySpan<byte> AsByteSpan() => _bytes.AsSpan(0, ByteLength);
}

internal enum QrSegmentMode : byte
{
    Numeric = 0,
    Alphanumeric = 1,
    Byte = 2,
    Eci = 3
}

internal readonly struct QrSegment
{
    public QrSegment(QrSegmentMode mode, int numChars, QrBitBuffer data)
    {
        Mode = mode;
        NumChars = numChars;
        Data = data;
    }

    public QrSegmentMode Mode { get; }

    public int NumChars { get; }

    public QrBitBuffer Data { get; }

    public int ModeBits => Mode switch
    {
        QrSegmentMode.Numeric => 0x1,
        QrSegmentMode.Alphanumeric => 0x2,
        QrSegmentMode.Byte => 0x4,
        QrSegmentMode.Eci => 0x7,
        _ => 0x4
    };

    public int GetCharCountBits(int version)
    {
        int bucket = version <= 9 ? 0 : version <= 26 ? 1 : 2;
        return Mode switch
        {
            QrSegmentMode.Numeric => bucket switch { 0 => 10, 1 => 12, _ => 14 },
            QrSegmentMode.Alphanumeric => bucket switch { 0 => 9, 1 => 11, _ => 13 },
            QrSegmentMode.Byte => bucket == 0 ? 8 : 16,
            QrSegmentMode.Eci => 0,
            _ => 8
        };
    }

    public static QrSegment MakeNumeric(ReadOnlySpan<char> digits)
    {
        var bb = new QrBitBuffer((digits.Length * 10 + 23) / 24);
        int i = 0;
        while (i + 3 <= digits.Length)
        {
            int val = (digits[i] - '0') * 100 + (digits[i + 1] - '0') * 10 + (digits[i + 2] - '0');
            bb.AppendBits(val, 10);
            i += 3;
        }
        int rem = digits.Length - i;
        if (rem == 2)
        {
            bb.AppendBits((digits[i] - '0') * 10 + (digits[i + 1] - '0'), 7);
        }
        else if (rem == 1)
        {
            bb.AppendBits(digits[i] - '0', 4);
        }
        return new QrSegment(QrSegmentMode.Numeric, digits.Length, bb);
    }

    public static QrSegment MakeAlphanumeric(ReadOnlySpan<char> text)
    {
        var bb = new QrBitBuffer((text.Length * 11 + 15) / 16);
        int i = 0;
        while (i + 2 <= text.Length)
        {
            int val = QrSegmentEncoder.AlphanumericValue(text[i]) * 45 + QrSegmentEncoder.AlphanumericValue(text[i + 1]);
            bb.AppendBits(val, 11);
            i += 2;
        }
        if (i < text.Length)
        {
            bb.AppendBits(QrSegmentEncoder.AlphanumericValue(text[i]), 6);
        }
        return new QrSegment(QrSegmentMode.Alphanumeric, text.Length, bb);
    }

    public static QrSegment MakeBytes(ReadOnlySpan<byte> data)
    {
        var copy = new byte[data.Length];
        data.CopyTo(copy);
        return new QrSegment(QrSegmentMode.Byte, data.Length, new QrBitBuffer(copy, data.Length * 8));
    }

    public static QrSegment MakeBytesOwned(byte[] ownedBytes)
        => new(QrSegmentMode.Byte, ownedBytes.Length, new QrBitBuffer(ownedBytes, ownedBytes.Length * 8));

    public static QrSegment MakeEci(int assignmentValue)
    {
        var bb = new QrBitBuffer(4);
        if (assignmentValue < 0 || assignmentValue >= 1_000_000)
        {
            throw new ArgumentOutOfRangeException(nameof(assignmentValue));
        }
        if (assignmentValue < (1 << 7))
        {
            bb.AppendBits(assignmentValue, 8);
        }
        else if (assignmentValue < (1 << 14))
        {
            bb.AppendBits(0b10, 2);
            bb.AppendBits(assignmentValue, 14);
        }
        else
        {
            bb.AppendBits(0b110, 3);
            bb.AppendBits(assignmentValue, 21);
        }
        return new QrSegment(QrSegmentMode.Eci, 0, bb);
    }
}

internal static class QrSegmentEncoder
{
    private const int Utf8EciAssignment = 26;

    private static readonly sbyte[] s_alphanumericTable = BuildAlphanumericTable();

    private static sbyte[] BuildAlphanumericTable()
    {
        const string charset = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:";
        var table = new sbyte[128];
        Array.Fill(table, (sbyte)-1);
        for (int i = 0; i < charset.Length; i++)
        {
            table[charset[i]] = (sbyte)i;
        }
        return table;
    }

    public static bool IsNumeric(char c) => (uint)(c - '0') <= 9;

    public static bool IsAlphanumeric(char c) => c < 128 && s_alphanumericTable[c] >= 0;

    public static int AlphanumericValue(char c) => c < 128 ? s_alphanumericTable[c] : -1;

    /// <summary>
    /// Computes a strict lower bound on encoded payload bits (excluding segment headers) so version buckets that
    /// mathematically cannot hold <paramref name="text"/> are skipped without running segmentation.
    /// </summary>
    public static int EstimateMinBitsLowerBound(string text)
    {
        int n = text.Length;
        int minBitsScaled6 = 0;
        for (int i = 0; i < n; i++)
        {
            char c = text[i];
            if (IsNumeric(c))
            {
                minBitsScaled6 += 20; // 10/3 bits
            }
            else if (IsAlphanumeric(c))
            {
                minBitsScaled6 += 33; // 11/2 bits
            }
            else
            {
                minBitsScaled6 += GetUtf8ByteCost(text, i) * 48;
            }
        }
        return minBitsScaled6 / 6;
    }

    /// <summary>
    /// Computes the total bit length of <paramref name="segments"/> for a given <paramref name="version"/>,
    /// returning -1 if any segment overflows its character count field or total exceeds <see cref="int.MaxValue"/>.
    /// </summary>
    public static int GetTotalBits(IReadOnlyList<QrSegment> segments, int version)
    {
        long result = 0;
        for (int i = 0; i < segments.Count; i++)
        {
            var seg = segments[i];
            int ccBits = seg.GetCharCountBits(version);
            if (seg.NumChars >= (1 << ccBits) && seg.Mode != QrSegmentMode.Eci)
            {
                return -1;
            }
            result += 4L + ccBits + seg.Data.BitLength;
            if (result > int.MaxValue)
            {
                return -1;
            }
        }
        return (int)result;
    }

    /// <summary>
    /// Encodes <paramref name="text"/> into an optimal list of QR segments for the target version bucket
    /// (1–9, 10–26, or 27–40). Uses dynamic programming to combine Numeric, Alphanumeric, and UTF-8 Byte runs when
    /// switching saves bits.
    /// </summary>
    public static List<QrSegment> BuildSegments(string text, int versionBucket, bool includeUtf8Eci)
    {
        int n = text.Length;
        if (n == 0)
        {
            return [];
        }

        // Fast paths for homogeneous inputs (the vast majority of real QR codes).
        bool allNumeric = true;
        bool allAlphanumeric = true;
        bool hasNonAscii = false;
        for (int i = 0; i < n; i++)
        {
            char c = text[i];
            if (!IsNumeric(c))
            {
                allNumeric = false;
            }
            if (!IsAlphanumeric(c))
            {
                allAlphanumeric = false;
            }
            if (c > 0x7F)
            {
                hasNonAscii = true;
            }
        }

        if (allNumeric)
        {
            return [QrSegment.MakeNumeric(text.AsSpan())];
        }
        if (allAlphanumeric)
        {
            return [QrSegment.MakeAlphanumeric(text.AsSpan())];
        }

        // For very long inputs (> 2048 chars), direct UTF-8 byte mode avoids DP overhead while staying near-optimal.
        if (n > 2048)
        {
            return BuildSingleByteSegment(text, hasNonAscii && includeUtf8Eci);
        }

        int headerNumeric = (4 + (versionBucket == 0 ? 10 : versionBucket == 1 ? 12 : 14)) * 6;
        int headerAlnum = (4 + (versionBucket == 0 ? 9 : versionBucket == 1 ? 11 : 13)) * 6;
        int headerByte = (4 + (versionBucket == 0 ? 8 : 16)) * 6;

        const int Inf = int.MaxValue / 4;
        int p0 = headerNumeric;
        int p1 = headerAlnum;
        int p2 = headerByte;

        byte[]? rentedChoice = n > 128 ? ArrayPool<byte>.Shared.Rent(n * 3) : null;
        byte[]? rentedModes = n > 128 ? ArrayPool<byte>.Shared.Rent(n) : null;
        Span<byte> choice = rentedChoice is not null ? rentedChoice.AsSpan(0, n * 3) : stackalloc byte[n * 3];
        Span<byte> modes = rentedModes is not null ? rentedModes.AsSpan(0, n) : stackalloc byte[n];

        try
        {
            for (int i = 0; i < n; i++)
            {
                char c = text[i];
                bool canNum = IsNumeric(c);
                bool canAlnum = IsAlphanumeric(c);
                int byteCost = GetUtf8ByteCost(text, i) * 48;

                int n0 = Inf;
                int n1 = Inf;
                int n2;
                int row = i * 3;

                if (canNum)
                {
                    int c0 = p0 < Inf ? p0 + 20 : Inf;
                    int c1 = p1 < Inf ? p1 + 20 + headerNumeric : Inf;
                    int c2 = p2 + 20 + headerNumeric;
                    if (c0 <= c1 && c0 <= c2)
                    {
                        n0 = c0;
                        choice[row] = 0;
                    }
                    else if (c1 <= c2)
                    {
                        n0 = c1;
                        choice[row] = 1;
                    }
                    else
                    {
                        n0 = c2;
                        choice[row] = 2;
                    }
                }

                if (canAlnum)
                {
                    int c0 = p0 < Inf ? p0 + 33 + headerAlnum : Inf;
                    int c1 = p1 < Inf ? p1 + 33 : Inf;
                    int c2 = p2 + 33 + headerAlnum;
                    if (c1 <= c0 && c1 <= c2)
                    {
                        n1 = c1;
                        choice[row + 1] = 1;
                    }
                    else if (c0 <= c2)
                    {
                        n1 = c0;
                        choice[row + 1] = 0;
                    }
                    else
                    {
                        n1 = c2;
                        choice[row + 1] = 2;
                    }
                }

                {
                    int c0 = p0 < Inf ? p0 + byteCost + headerByte : Inf;
                    int c1 = p1 < Inf ? p1 + byteCost + headerByte : Inf;
                    int c2 = p2 + byteCost;
                    if (c2 <= c0 && c2 <= c1)
                    {
                        n2 = c2;
                        choice[row + 2] = 2;
                    }
                    else if (c0 <= c1)
                    {
                        n2 = c0;
                        choice[row + 2] = 0;
                    }
                    else
                    {
                        n2 = c1;
                        choice[row + 2] = 1;
                    }
                }

                p0 = n0;
                p1 = n1;
                p2 = n2;
            }

            int cur = 2;
            int bestFinal = p2;
            if (p1 < bestFinal)
            {
                bestFinal = p1;
                cur = 1;
            }
            if (p0 < bestFinal)
            {
                cur = 0;
            }

            bool allByte = true;
            for (int i = n - 1; i >= 0; i--)
            {
                modes[i] = (byte)cur;
                if (cur != 2)
                {
                    allByte = false;
                }
                cur = choice[i * 3 + cur];
            }

            // Fast path: DP selected pure Byte mode — avoid building twice.
            if (allByte)
            {
                return BuildSingleByteSegment(text, hasNonAscii && includeUtf8Eci);
            }

            var segments = new List<QrSegment>(4);
            bool eciEmitted = false;
            int start = 0;
            while (start < n)
            {
                byte mode = modes[start];
                int end = start + 1;
                while (end < n && modes[end] == mode)
                {
                    end++;
                }
                var slice = text.AsSpan(start, end - start);
                if (mode == 0)
                {
                    segments.Add(QrSegment.MakeNumeric(slice));
                }
                else if (mode == 1)
                {
                    segments.Add(QrSegment.MakeAlphanumeric(slice));
                }
                else
                {
                    int byteCount = Encoding.UTF8.GetByteCount(slice);
                    var bytes = new byte[byteCount];
                    Encoding.UTF8.GetBytes(slice, bytes);
                    if (includeUtf8Eci && !eciEmitted && ContainsNonAscii(bytes))
                    {
                        segments.Add(QrSegment.MakeEci(Utf8EciAssignment));
                        eciEmitted = true;
                    }
                    segments.Add(QrSegment.MakeBytesOwned(bytes));
                }
                start = end;
            }

            // Verify DP beats a single UTF-8 Byte segment on exact bit count (without allocating pureByte buffers first).
            int representativeVersion = versionBucket == 0 ? 1 : versionBucket == 1 ? 10 : 27;
            int dpBits = GetTotalBits(segments, representativeVersion);
            int utf8BytesTotal = Encoding.UTF8.GetByteCount(text);
            int pureByteCcBits = representativeVersion <= 9 ? 8 : 16;
            int pureByteBits = utf8BytesTotal >= (1 << pureByteCcBits)
                ? -1
                : 4 + pureByteCcBits + utf8BytesTotal * 8 + (hasNonAscii && includeUtf8Eci ? 12 : 0);

            if (dpBits < 0 || (pureByteBits >= 0 && pureByteBits <= dpBits))
            {
                return BuildSingleByteSegment(text, hasNonAscii && includeUtf8Eci);
            }
            return segments;
        }
        finally
        {
            if (rentedChoice is not null)
            {
                ArrayPool<byte>.Shared.Return(rentedChoice);
            }
            if (rentedModes is not null)
            {
                ArrayPool<byte>.Shared.Return(rentedModes);
            }
        }
    }

    private static List<QrSegment> BuildSingleByteSegment(string text, bool emitEci)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        if (emitEci)
        {
            return [QrSegment.MakeEci(Utf8EciAssignment), QrSegment.MakeBytesOwned(bytes)];
        }
        return [QrSegment.MakeBytesOwned(bytes)];
    }

    private static int GetUtf8ByteCost(string text, int index)
    {
        char c = text[index];
        if (c <= 0x7F)
        {
            return 1;
        }
        if (c <= 0x7FF)
        {
            return 2;
        }
        if (char.IsHighSurrogate(c) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
        {
            return 2;
        }
        if (char.IsLowSurrogate(c) && index > 0 && char.IsHighSurrogate(text[index - 1]))
        {
            return 2;
        }
        return 3;
    }

    private static bool ContainsNonAscii(byte[] bytes)
    {
        for (int i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] >= 0x80)
            {
                return true;
            }
        }
        return false;
    }
}
