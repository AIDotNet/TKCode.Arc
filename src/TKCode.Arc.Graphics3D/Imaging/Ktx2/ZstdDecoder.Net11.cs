#if NET11_0_OR_GREATER
using System.Buffers;
using System.IO.Compression;

namespace TKCode.Arc.Graphics3D;

/// <summary>
/// .NET 11 native Zstandard decompressor backed by <see cref="ZstandardDecoder"/> (replaces the pure-C# educational
/// decoder compiled on net8.0/net10.0 for faster KTX2 decoding and smaller assembly size).
/// </summary>
internal sealed class ZstdDecoder
{
    public static byte[] Decompress(ReadOnlySpan<byte> source, int maxOutputSize)
    {
        if (maxOutputSize < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxOutputSize));
        }
        if (source.IsEmpty)
        {
            return Array.Empty<byte>();
        }

        using var decoder = new ZstandardDecoder();
        int initial = (int)Math.Min(Math.Max(4096L, (long)source.Length * 4), Math.Max(1, maxOutputSize));
        byte[] buffer = new byte[initial];
        int written = 0;
        ReadOnlySpan<byte> remaining = source;
        Span<byte> probe = stackalloc byte[1];

        while (!remaining.IsEmpty)
        {
            if (written == buffer.Length)
            {
                if (buffer.Length >= maxOutputSize)
                {
                    // Probe with a 1-byte stack buffer: if anything more is produced, maxOutputSize was exceeded.
                    var probeStatus = decoder.Decompress(remaining, probe, out int pc, out int pw);
                    if (pw > 0 || probeStatus == OperationStatus.DestinationTooSmall)
                    {
                        throw new InvalidDataException($"Zstandard output exceeds the {maxOutputSize}-byte limit.");
                    }
                    if (probeStatus != OperationStatus.Done)
                    {
                        throw new InvalidDataException("Corrupt or truncated Zstandard stream.");
                    }
                    remaining = remaining.Slice(pc);
                    continue;
                }
                int nextSize = (int)Math.Min((long)buffer.Length * 2, maxOutputSize);
                Array.Resize(ref buffer, nextSize);
            }

            var status = decoder.Decompress(remaining, buffer.AsSpan(written), out int consumed, out int produced);
            written += produced;
            remaining = remaining.Slice(consumed);

            if (status == OperationStatus.Done)
            {
                if (!remaining.IsEmpty)
                {
                    // Multi-frame stream: reset decoder for the next frame.
                    decoder.Reset();
                }
                continue;
            }
            if (status == OperationStatus.DestinationTooSmall)
            {
                if (consumed == 0 && produced == 0 && written >= maxOutputSize)
                {
                    throw new InvalidDataException($"Zstandard output exceeds the {maxOutputSize}-byte limit.");
                }
                continue;
            }
            throw new InvalidDataException("Corrupt or truncated Zstandard stream.");
        }

        if (written == buffer.Length)
        {
            return buffer;
        }
        Array.Resize(ref buffer, written);
        return buffer;
    }
}
#endif
