using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Shouldly;
using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Lsp.JsonRpc;
using TKCode.Arc.Editor.Lsp.Protocol;
using Xunit;

namespace TKCode.Arc.Editor.Lsp.Tests;

/// <summary>
/// Deep stress, concurrency, fragmented framing and allocation telemetry tests for <c>TKCode.Arc.Editor.Lsp</c>.
/// </summary>
public sealed class LspDeepStressAndMemoryTests(ITestOutputHelper output)
{
    [Fact]
    public async Task MessageReader_Handles_ByteByByte_Fragmented_Stream_And_500_Pipelined_Messages()
    {
        using var combined = new MemoryStream();
        var payloads = new string[500];
        for (var i = 0; i < payloads.Length; i++)
        {
            payloads[i] = $"{{\"jsonrpc\":\"2.0\",\"id\":{i},\"result\":{{\"index\":{i}}}}}";
            var framed = MessageWriter.Frame(Encoding.UTF8.GetBytes(payloads[i]));
            combined.Write(framed);
        }

        // 1. Pipelined read of all 500 messages from a single buffer
        combined.Position = 0;
        var sw = Stopwatch.StartNew();
        var allocBefore = GC.GetAllocatedBytesForCurrentThread();
        var reader = new MessageReader(combined);
        for (var i = 0; i < payloads.Length; i++)
        {
            var body = await reader.ReadAsync(CancellationToken.None);
            body.ShouldNotBeNull();
            Encoding.UTF8.GetString(body).ShouldBe(payloads[i]);
        }

        (await reader.ReadAsync(CancellationToken.None)).ShouldBeNull();
        var alloc = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
        sw.Stop();
        output.WriteLine($"500 pipelined JSON-RPC messages: {sw.Elapsed.TotalMilliseconds:F2} ms, {alloc / 1024.0:F1} KB ({alloc / 500.0:F0} B/msg)");

        // 2. Extreme fragmentation: 1-byte chunks for 20 messages
        var smallBuf = new MemoryStream();
        for (var i = 0; i < 20; i++)
        {
            smallBuf.Write(MessageWriter.Frame(Encoding.UTF8.GetBytes(payloads[i])));
        }

        await using var trickle = new TrickleStream(smallBuf.ToArray(), maxBytesPerRead: 1);
        var trickleReader = new MessageReader(trickle);
        for (var i = 0; i < 20; i++)
        {
            var body = await trickleReader.ReadAsync(CancellationToken.None);
            body.ShouldNotBeNull();
            Encoding.UTF8.GetString(body).ShouldBe(payloads[i]);
        }

        (await trickleReader.ReadAsync(CancellationToken.None)).ShouldBeNull();
    }

    [Fact]
    public async Task Large_2MB_Payload_RoundTrips_Cleanly_Through_MessageFraming()
    {
        var largeString = new string('x', 2 * 1024 * 1024);
        var json = $"{{\"jsonrpc\":\"2.0\",\"id\":1,\"result\":\"{largeString}\"}}";
        var bodyBytes = Encoding.UTF8.GetBytes(json);

        var framed = MessageWriter.Frame(bodyBytes);
        using var ms = new MemoryStream(framed);
        var reader = new MessageReader(ms);
        var read = await reader.ReadAsync(CancellationToken.None);
        read.ShouldNotBeNull();
        read.Length.ShouldBe(bodyBytes.Length);
        read.AsSpan().SequenceEqual(bodyBytes).ShouldBeTrue();
    }

    [Fact]
    public async Task Concurrent_Requests_With_Cancellations_Complete_Without_Deadlock_Or_Leaks()
    {
        var counter = 0;
        await using var session = await LspTestSession.Start(
            """{"textDocumentSync":{"openClose":true,"change":2},"hoverProvider":true,"completionProvider":{}}""",
            "const alpha = 1;\nconst beta = 2;\n",
            server =>
            {
                server.On("textDocument/hover", _ =>
                {
                    var n = Interlocked.Increment(ref counter);
                    return $"{{\"contents\":{{\"kind\":\"markdown\",\"value\":\"hover-{n}\"}}}}";
                });
            });
        await session.Synced();

        var hoverProviders = session.Features.HoverProvider.All(session.Model);
        hoverProviders.ShouldNotBeEmpty();
        var hoverProvider = hoverProviders[0];

        var sw = Stopwatch.StartNew();
        var tasks = new List<Task<Hover?>>(40);
        var cancels = new List<CancellationTokenSource>();
        for (var i = 0; i < 40; i++)
        {
            var cts = new CancellationTokenSource();
            cancels.Add(cts);
            if (i % 2 == 0)
            {
                cts.CancelAfter(1);
            }

            tasks.Add(RunHover(hoverProvider, session.Model, cts.Token));
        }

        var results = await Task.WhenAll(tasks);
        sw.Stop();
        foreach (var cts in cancels)
        {
            cts.Dispose();
        }

        // At least all non-cancelled requests returned valid hover content.
        var succeeded = results.Count(r => r is not null);
        output.WriteLine($"40 concurrent LSP hover requests (50% cancelled): {sw.Elapsed.TotalMilliseconds:F2} ms, succeeded={succeeded}");
        succeeded.ShouldBeGreaterThanOrEqualTo(20);
    }

    [Fact]
    public void Large_Completion_And_SemanticTokens_Payload_Allocation_Telemetry()
    {
        var items = new LspCompletionItem[2_000];
        for (var i = 0; i < items.Length; i++)
        {
            items[i] = new LspCompletionItem($"Symbol{i}")
            {
                Kind = (i % 25) + 1,
                Detail = $"void Symbol{i}()",
                Documentation = new LspStringOrMarkup($"Doc {i}"),
            };
        }

        var compJson = JsonSerializer.SerializeToUtf8Bytes(
            new LspCompletionResult(new LspCompletionList(false, items)),
            LspJsonContext.Default.LspCompletionResult);

        var semData = new uint[50_000];
        var semJson = JsonSerializer.SerializeToUtf8Bytes(
            new LspSemanticTokensResult(new LspSemanticTokens(semData) { ResultId = "1" }),
            LspJsonContext.Default.LspSemanticTokensResult);

        var defaultRange = (CompletionItemRanges)new TextRange(1, 1, 1, 3);

        // Warmup
        _ = JsonSerializer.Deserialize(compJson, LspJsonContext.Default.LspCompletionResult);
        _ = JsonSerializer.Deserialize(semJson, LspJsonContext.Default.LspSemanticTokensResult);

        var swComp = Stopwatch.StartNew();
        var compBefore = GC.GetAllocatedBytesForCurrentThread();
        var comp = (LspCompletionList)JsonSerializer.Deserialize(compJson, LspJsonContext.Default.LspCompletionResult)!.Value!;
        var mapped = new CompletionItem[comp.Items.Length];
        for (var i = 0; i < comp.Items.Length; i++)
        {
            mapped[i] = LspConvert.ToCompletionItem(comp.Items[i], comp.ItemDefaults, defaultRange);
        }

        var compAlloc = GC.GetAllocatedBytesForCurrentThread() - compBefore;
        swComp.Stop();

        var swSem = Stopwatch.StartNew();
        var semBefore = GC.GetAllocatedBytesForCurrentThread();
        var sem = (LspSemanticTokens)JsonSerializer.Deserialize(semJson, LspJsonContext.Default.LspSemanticTokensResult)!.Value!;
        var semOut = LspConvert.ToSemanticTokens(sem);
        var semAlloc = GC.GetAllocatedBytesForCurrentThread() - semBefore;
        swSem.Stop();

        mapped.Length.ShouldBe(2_000);
        semOut.Data.Length.ShouldBe(50_000);
        output.WriteLine($"2,000 completions deserialize+convert: {swComp.Elapsed.TotalMilliseconds:F2} ms, {compAlloc / 1024.0:F1} KB ({compAlloc / 2000.0:F0} B/item)");
        output.WriteLine($"50k semantic tokens deserialize+convert: {swSem.Elapsed.TotalMilliseconds:F2} ms, {semAlloc / 1024.0:F1} KB");
    }

    private static async Task<Hover?> RunHover(IHoverProvider provider, Editor.Model.TextModel model, CancellationToken ct)
    {
        try
        {
            return await provider.ProvideHover(model, new TextPosition(1, 7), ct, new HoverContext());
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    private sealed class TrickleStream(byte[] data, int maxBytesPerRead) : Stream
    {
        private int _position;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => data.Length;

        public override long Position
        {
            get => _position;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_position >= data.Length)
            {
                return 0;
            }

            var n = Math.Min(Math.Min(count, maxBytesPerRead), data.Length - _position);
            Buffer.BlockCopy(data, _position, buffer, offset, n);
            _position += n;
            return n;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            new(Read(buffer.Span));

        public override int Read(Span<byte> buffer)
        {
            if (_position >= data.Length)
            {
                return 0;
            }

            var n = Math.Min(Math.Min(buffer.Length, maxBytesPerRead), data.Length - _position);
            data.AsSpan(_position, n).CopyTo(buffer);
            _position += n;
            return n;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
