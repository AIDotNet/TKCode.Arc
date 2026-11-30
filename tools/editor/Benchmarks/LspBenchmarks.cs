using System.Text;
using System.Text.Json;
using BenchmarkDotNet.Attributes;
using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Lsp;
using TKCode.Arc.Editor.Lsp.JsonRpc;
using TKCode.Arc.Editor.Lsp.Protocol;

namespace TKCode.Arc.Editor.Benchmarks;

/// <summary>
/// LSP protocol benchmarks: JSON-RPC framing (MessageWriter / MessageReader), System.Text.Json deserialization of
/// large completion and semantic-token payloads, and LspConvert mapping to engine types.
/// </summary>
[MemoryDiagnoser]
public class LspBenchmarks
{
    private byte[] _completionJson = null!;
    private byte[] _semanticTokensJson = null!;
    private byte[] _framedBatch = null!;
    private byte[] _singleMessageBody = null!;
    private CompletionItemRanges _defaultRange = null!;

    [GlobalSetup]
    public void Setup()
    {
        var items = new LspCompletionItem[2_000];
        for (var i = 0; i < items.Length; i++)
        {
            items[i] = new LspCompletionItem($"CompletionSymbol{i}")
            {
                Kind = (i % 25) + 1,
                Detail = $"System.String CompletionSymbol{i}(int arg)",
                Documentation = i % 2 == 0
                    ? new LspStringOrMarkup($"Summary documentation for symbol {i}.")
                    : new LspStringOrMarkup(new LspMarkupContent("markdown", $"```csharp\nvoid CompletionSymbol{i}()\n```")),
                InsertText = $"CompletionSymbol{i}($1)",
                InsertTextFormat = 2,
                SortText = $"{i:D5}",
                FilterText = $"CompletionSymbol{i}",
            };
        }

        var list = new LspCompletionList(isIncomplete: false, items);
        _completionJson = JsonSerializer.SerializeToUtf8Bytes(new LspCompletionResult(list), LspJsonContext.Default.LspCompletionResult);

        var data = new uint[50_000];
        for (var i = 0; i < data.Length; i += 5)
        {
            data[i] = 1;
            data[i + 1] = (uint)(i % 60);
            data[i + 2] = 6;
            data[i + 3] = (uint)(i % 12);
            data[i + 4] = 0;
        }

        var tokens = new LspSemanticTokens(data) { ResultId = "v1" };
        _semanticTokensJson = JsonSerializer.SerializeToUtf8Bytes(new LspSemanticTokensResult(tokens), LspJsonContext.Default.LspSemanticTokensResult);

        _singleMessageBody = Encoding.UTF8.GetBytes("""{"jsonrpc":"2.0","id":1,"result":{"contents":{"kind":"markdown","value":"Hello **world**"}}}""");
        using var ms = new MemoryStream();
        var framed = MessageWriter.Frame(_singleMessageBody);
        for (var i = 0; i < 200; i++)
        {
            ms.Write(framed);
        }

        _framedBatch = ms.ToArray();
        _defaultRange = new TextRange(1, 1, 1, 5);
    }

    [Benchmark]
    public int Completion2000_Deserialize_And_Convert()
    {
        var raw = JsonSerializer.Deserialize(_completionJson, LspJsonContext.Default.LspCompletionResult)!;
        var list = (LspCompletionList)raw.Value!;
        var converted = new CompletionItem[list.Items.Length];
        for (var i = 0; i < list.Items.Length; i++)
        {
            converted[i] = LspConvert.ToCompletionItem(list.Items[i], list.ItemDefaults, _defaultRange);
        }

        return converted.Length;
    }

    [Benchmark]
    public int SemanticTokens50k_Deserialize_And_Convert()
    {
        var raw = JsonSerializer.Deserialize(_semanticTokensJson, LspJsonContext.Default.LspSemanticTokensResult)!;
        var tokens = (LspSemanticTokens)raw.Value!;
        return LspConvert.ToSemanticTokens(tokens).Data.Length;
    }

    [Benchmark]
    public int Frame_200Messages_WriteAndRead()
    {
        using var stream = new MemoryStream(_framedBatch, writable: false);
        var reader = new MessageReader(stream);
        var total = 0;
        while (true)
        {
            var body = reader.ReadAsync(CancellationToken.None).GetAwaiter().GetResult();
            if (body is null)
            {
                break;
            }

            total += body.Length;
        }

        return total;
    }

    [Benchmark]
    public int Frame_WriteSingleMessage() => MessageWriter.Frame(_singleMessageBody).Length;
}
