// The base protocol of the Language Server Protocol (specification 3.17, "Base Protocol"): a message is a header part
// (ASCII lines "Name: value" ended by CRLF, the last one empty) and a UTF-8 JSON body whose length in bytes
// Content-Length gives. Written for this package; vscode's src/vs has no language client.

using System.Buffers;
using System.Buffers.Text;
using System.Text;

namespace TKCode.Arc.Editor.Lsp.JsonRpc;

/// <summary>Reads framed messages from a stream (the server's output).</summary>
internal sealed class MessageReader
{
    // Header lines longer than this are a protocol error (a stream that is not LSP, a binary file).
    private const int MaxHeaderLength = 8 * 1024;
    private static ReadOnlySpan<byte> ContentLengthHeader => "Content-Length"u8;

    private readonly Stream _input;
    private byte[] _buffer = new byte[16 * 1024];
    private int _start;
    private int _end;

    public MessageReader(Stream input)
    {
        _input = input;
    }

    /// <summary>The body of the next message; null at the end of the stream.</summary>
    /// <exception cref="InvalidDataException">The header is malformed or has no Content-Length.</exception>
    public async ValueTask<byte[]?> ReadAsync(CancellationToken cancellationToken)
    {
        var contentLength = -1;
        var headerBytes = 0;
        while (true)
        {
            if (!TryFindHeaderLineSpanLength(out var lineLength))
            {
                lineLength = await ReadHeaderLineSpanLengthSlowAsync(cancellationToken).ConfigureAwait(false);
                if (lineLength < 0)
                {
                    if (headerBytes == 0)
                    {
                        return null;
                    }

                    throw new InvalidDataException("The stream ended inside a message header.");
                }
            }

            var lineStart = _start;
            _start = lineStart + lineLength + 2;
            headerBytes += lineLength + 2;
            if (headerBytes > MaxHeaderLength)
            {
                throw new InvalidDataException("The message header is too long.");
            }

            if (lineLength == 0)
            {
                if (headerBytes == 2)
                {
                    // Tolerate blank lines between messages.
                    headerBytes = 0;
                    continue;
                }

                break;
            }

            ParseHeaderLine(_buffer.AsSpan(lineStart, lineLength), ref contentLength);
        }

        if (contentLength < 0)
        {
            throw new InvalidDataException("The message header has no Content-Length.");
        }

        var body = new byte[contentLength];
        var copied = 0;
        var buffered = Math.Min(_end - _start, contentLength);
        if (buffered > 0)
        {
            Buffer.BlockCopy(_buffer, _start, body, 0, buffered);
            _start += buffered;
            copied = buffered;
        }

        while (copied < contentLength)
        {
            var read = await _input.ReadAsync(body.AsMemory(copied, contentLength - copied), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                throw new InvalidDataException("The stream ended inside a message body.");
            }

            copied += read;
        }

        return body;
    }

    private static void ParseHeaderLine(ReadOnlySpan<byte> line, ref int contentLength)
    {
        var colon = line.IndexOf((byte)':');
        if (colon <= 0)
        {
            throw new InvalidDataException($"Malformed header line '{Encoding.ASCII.GetString(line)}'.");
        }

        var name = TrimAsciiWhitespace(line[..colon]);
        var value = TrimAsciiWhitespace(line[(colon + 1)..]);
        if (AsciiEqualsIgnoreCase(name, ContentLengthHeader))
        {
            if (!Utf8Parser.TryParse(value, out int parsed, out var consumed) || consumed != value.Length || parsed < 0)
            {
                throw new InvalidDataException($"Invalid Content-Length '{Encoding.ASCII.GetString(value)}'.");
            }

            contentLength = parsed;
        }

        // Content-Type is allowed and ignored: the specification only knows utf-8 (utf8 is accepted for compatibility).
    }

    private static ReadOnlySpan<byte> TrimAsciiWhitespace(ReadOnlySpan<byte> span)
    {
        var start = 0;
        var end = span.Length;
        while (start < end && span[start] is (byte)' ' or (byte)'\t')
        {
            start++;
        }

        while (end > start && span[end - 1] is (byte)' ' or (byte)'\t')
        {
            end--;
        }

        return span.Slice(start, end - start);
    }

    private static bool AsciiEqualsIgnoreCase(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        if (a.Length != b.Length)
        {
            return false;
        }

        for (var i = 0; i < a.Length; i++)
        {
            var ca = a[i];
            var cb = b[i];
            if (ca == cb)
            {
                continue;
            }

            if ((ca | 0x20) != (cb | 0x20) || (uint)((ca | 0x20) - 'a') > ('z' - 'a'))
            {
                return false;
            }
        }

        return true;
    }

    // Synchronous fast path: scans the buffered bytes for CRLF without allocating an async state machine.
    private bool TryFindHeaderLineSpanLength(out int lineLength)
    {
        var scanFrom = _start;
        while (scanFrom < _end)
        {
            var span = _buffer.AsSpan(scanFrom, _end - scanFrom);
            var cr = span.IndexOf((byte)'\r');
            if (cr < 0)
            {
                break;
            }

            var idx = scanFrom + cr;
            if (idx + 1 >= _end)
            {
                break;
            }

            if (_buffer[idx + 1] == (byte)'\n')
            {
                lineLength = idx - _start;
                return true;
            }

            scanFrom = idx + 1;
        }

        lineLength = -1;
        return false;
    }

    // Finds the next CRLF in _buffer starting at _start, refilling from _input as needed; -1 at clean EOF.
    private async ValueTask<int> ReadHeaderLineSpanLengthSlowAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            if (TryFindHeaderLineSpanLength(out var lineLength))
            {
                return lineLength;
            }

            if (_end - _start > MaxHeaderLength)
            {
                throw new InvalidDataException("The message header is too long.");
            }

            if (!await FillAsync(cancellationToken).ConfigureAwait(false))
            {
                if (_end > _start)
                {
                    throw new InvalidDataException("The stream ended inside a message header.");
                }

                return -1;
            }
        }
    }

    private async ValueTask<bool> FillAsync(CancellationToken cancellationToken)
    {
        if (_start > 0)
        {
            var length = _end - _start;
            Buffer.BlockCopy(_buffer, _start, _buffer, 0, length);
            _start = 0;
            _end = length;
        }

        if (_end == _buffer.Length)
        {
            Array.Resize(ref _buffer, _buffer.Length * 2);
        }

        var read = await _input.ReadAsync(_buffer.AsMemory(_end), cancellationToken).ConfigureAwait(false);
        if (read == 0)
        {
            return false;
        }

        _end += read;
        return true;
    }
}

/// <summary>Writes framed messages to a stream (the server's input).</summary>
internal static class MessageWriter
{
    private static ReadOnlySpan<byte> Prefix => "Content-Length: "u8;
    private static ReadOnlySpan<byte> Suffix => "\r\n\r\n"u8;

    /// <summary>The header and the body of one message, in one buffer.</summary>
    public static byte[] Frame(ReadOnlySpan<byte> body)
    {
        Span<byte> header = stackalloc byte[48];
        Prefix.CopyTo(header);
        Utf8Formatter.TryFormat(body.Length, header[Prefix.Length..], out var digits);
        Suffix.CopyTo(header[(Prefix.Length + digits)..]);
        var headerLength = Prefix.Length + digits + Suffix.Length;

        var message = new byte[headerLength + body.Length];
        header[..headerLength].CopyTo(message);
        body.CopyTo(message.AsSpan(headerLength));
        return message;
    }

    /// <summary>The body of a message as a writer produces it.</summary>
    public static byte[] Frame(ArrayBufferWriter<byte> body) => Frame(body.WrittenSpan);
}
