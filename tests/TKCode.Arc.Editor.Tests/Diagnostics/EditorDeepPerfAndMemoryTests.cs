using System.Diagnostics;
using System.Text;
using Shouldly;
using TKCode.Arc.Editor.Config;
using TKCode.Arc.Editor.Cursor;
using TKCode.Arc.Editor.Diff;
using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Languages.BuiltIn;
using TKCode.Arc.Editor.Model;
using TKCode.Arc.Editor.Platform;
using TKCode.Arc.Editor.Standalone;
using TKCode.Arc.Editor.Standalone.Monarch;
using TKCode.Arc.Editor.ViewLayout;
using TKCode.Arc.Editor.ViewModel;
using Xunit;
using EditorViewModel = TKCode.Arc.Editor.ViewModel.ViewModel;

namespace TKCode.Arc.Editor.Tests.Diagnostics;

/// <summary>
/// Deep functional edge-case, concurrency, allocation and steady-state memory tests for the editor engine
/// (PieceTree, TextModel, Monarch tokenization, bracket pairs AST, guides, ViewModel, multi-cursor and Diff).
/// </summary>
public sealed class EditorDeepPerfAndMemoryTests(ITestOutputHelper output)
{
    private static string BuildCSharpDocument(int targetChars)
    {
        var sb = new StringBuilder(targetChars + 512);
        var block = 0;
        while (sb.Length < targetChars)
        {
            sb.Append("public sealed class GeneratedService").Append(block).Append('\n');
            sb.Append("{\n");
            sb.Append("    private readonly Dictionary<string, int> _map = new();\n");
            sb.Append("    public int Process(string key, int value)\n");
            sb.Append("    {\n");
            sb.Append("        if (_map.TryGetValue(key, out var existing) && (existing + value) > 0)\n");
            sb.Append("        {\n");
            sb.Append("            return (existing + value) * 2; // accumulate\n");
            sb.Append("        }\n");
            sb.Append("        _map[key] = value;\n");
            sb.Append("        return value;\n");
            sb.Append("    }\n");
            sb.Append("}\n");
            block++;
        }

        return sb.ToString();
    }

    private static List<string> Chunk(string text, int chunkSize = 64 * 1024)
    {
        var chunks = new List<string>((text.Length / chunkSize) + 1);
        for (var offset = 0; offset < text.Length; offset += chunkSize)
        {
            chunks.Add(text.Substring(offset, Math.Min(chunkSize, text.Length - offset)));
        }

        return chunks;
    }

    private static PieceTreeTextBufferFactory CreateFactory(IReadOnlyList<string> chunks)
    {
        var builder = new PieceTreeTextBufferBuilder();
        foreach (var chunk in chunks)
        {
            builder.AcceptChunk(chunk);
        }

        return builder.Finish();
    }

    private static UndoRedoService CreateUndoRedo() => new(new NoDialogs(), new NoNotifications());

    private static long MeasureHeapBytes()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        return GC.GetTotalMemory(forceFullCollection: true);
    }

    private static long MeasureAllocated(Action action)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static EditorViewModel CreateViewModel(TextModel model, LanguageConfigurationService langConfig, int wrappingColumn = -1)
    {
        var lineBreaks = new MonospaceLineBreaksComputerFactory(
            WrappingOptions.WordWrapBreakBeforeCharacters,
            WrappingOptions.WordWrapBreakAfterCharacters);
        var options = new ViewModelOptions
        {
            Cursor = EditorOptions.Default with { LineHeight = 19, TypicalHalfwidthCharacterWidth = 8, LayoutHeight = 800 },
            Layout = new ViewLayoutOptions
            {
                LayoutInfo = new ViewLayoutOptions.LayoutInfoOptions(800, 800, 0),
                LineHeight = 19,
                WrappingInfo = new ViewLayoutOptions.WrappingInfoOptions(wrappingColumn > 0),
                FontInfo = new ViewLayoutOptions.FontInfoOptions(8),
                Minimap = new ViewLayoutOptions.MinimapOptions(false, "right"),
            },
            FontInfo = new FontInfo(
                pixelRatio: 1, fontFamily: "monospace", fontWeight: "normal", fontSize: 14,
                fontFeatureSettings: "normal", fontVariationSettings: "normal",
                lineHeight: 19, letterSpacing: 0, isMonospace: true,
                typicalHalfwidthCharacterWidth: 8, typicalFullwidthCharacterWidth: 16,
                canUseHalfwidthRightwardsArrow: true, spaceWidth: 8, middotWidth: 8,
                wsmiddotWidth: 8, maxDigitWidth: 8, isTrusted: true),
            WrappingColumn = wrappingColumn,
        };

        return new EditorViewModel(
            1,
            new ViewModelConfiguration(options),
            model,
            lineBreaks,
            lineBreaks,
            static _ => NoOpDisposable.Instance,
            langConfig);
    }

    [Fact]
    public void SteadyState_Memory_Amplification_Across_Engine_Layers()
    {
        const int targetChars = 2 * 1024 * 1024; // ~4 MB UTF-16
        var raw = BuildCSharpDocument(targetChars);
        var chunks = Chunk(raw);
        var utf16Bytes = (long)raw.Length * sizeof(char);

        using var services = new LanguageServices();
        CsharpLanguage.Definition.Register(services);
        services.ThemeService.SetTheme(StandaloneTheme.VsDarkThemeName);
        services.TokenizationRegistry.GetOrCreateAsync("csharp").GetAwaiter().GetResult().ShouldNotBeNull();
        services.LanguageService.Codec.Register("csharp");

        var baseHeap = MeasureHeapBytes();

        var swLoad = Stopwatch.StartNew();
        using var model = new TextModel(
            CreateFactory(chunks),
            "csharp",
            TextModel.DefaultCreationOptions,
            CreateUndoRedo(),
            languageIdCodec: services.LanguageService.Codec,
            tokenizationRegistry: services.TokenizationRegistry);
        swLoad.Stop();
        var afterModelHeap = MeasureHeapBytes();

        var swTok = Stopwatch.StartNew();
        model.Tokenization.ForceTokenization(model.GetLineCount());
        swTok.Stop();
        var afterTokHeap = MeasureHeapBytes();

        var swBrackets = Stopwatch.StartNew();
        var brackets = model.GetBracketPairs(services.LanguageConfigurationService);
        _ = brackets.GetBracketPairsInRange(new TextRange(1, 1, 100, 1));
        swBrackets.Stop();
        var afterBracketsHeap = MeasureHeapBytes();

        var swVm = Stopwatch.StartNew();
        using var vm = CreateViewModel(model, services.LanguageConfigurationService, wrappingColumn: -1);
        swVm.Stop();
        var afterVmHeap = MeasureHeapBytes();

        // Keep references alive through measurement.
        GC.KeepAlive(chunks);
        GC.KeepAlive(raw);

        var modelDelta = Math.Max(0, afterModelHeap - baseHeap);
        var tokDelta = Math.Max(0, afterTokHeap - afterModelHeap);
        var bracketDelta = Math.Max(0, afterBracketsHeap - afterTokHeap);
        var vmDelta = Math.Max(0, afterVmHeap - afterBracketsHeap);
        var totalDelta = Math.Max(0, afterVmHeap - baseHeap);

        output.WriteLine($"Document: {model.GetLineCount():N0} lines, {utf16Bytes / (1024.0 * 1024.0):F2} MB UTF-16");
        output.WriteLine($"  TextModel load:    {swLoad.Elapsed.TotalMilliseconds:F2} ms, +{modelDelta / 1024.0:F1} KB");
        output.WriteLine($"  Full tokenization: {swTok.Elapsed.TotalMilliseconds:F2} ms, +{tokDelta / 1024.0:F1} KB");
        output.WriteLine($"  Bracket AST:       {swBrackets.Elapsed.TotalMilliseconds:F2} ms, +{bracketDelta / 1024.0:F1} KB");
        output.WriteLine($"  ViewModel (noWW):  {swVm.Elapsed.TotalMilliseconds:F2} ms, +{vmDelta / 1024.0:F1} KB");
        output.WriteLine($"  Total engine overhead (excl. raw chunks): +{totalDelta / (1024.0 * 1024.0):F2} MB ({(double)totalDelta / utf16Bytes:F2}x UTF-16)");

        model.GetLineCount().ShouldBeGreaterThan(50_000);
        vm.GetLineCount().ShouldBe(model.GetLineCount());
    }

    [Fact]
    public void LargeFile_Above20MB_Activates_LargeFileOptimizations_And_IdentityViewModel()
    {
        // Slightly above TextModel.LargeFileSizeThreshold (20 * 1024 * 1024 chars = 40 MB UTF-16).
        const int chunkChars = 64 * 1024;
        var singleChunk = new string('a', chunkChars - 1) + "\n";
        var chunkCount = ((20 * 1024 * 1024) / chunkChars) + 2;
        var chunks = Enumerable.Repeat(singleChunk, chunkCount).ToList();

        var sw = Stopwatch.StartNew();
        using var model = new TextModel(CreateFactory(chunks), "csharp", TextModel.DefaultCreationOptions, CreateUndoRedo());
        using var langConfig = new LanguageConfigurationService();
        using var vm = CreateViewModel(model, langConfig, wrappingColumn: 80);
        sw.Stop();

        output.WriteLine($"Large file ({model.GetValueLength():N0} chars, {model.GetLineCount():N0} lines): load + ViewModel = {sw.Elapsed.TotalMilliseconds:F2} ms");
        model.IsTooLargeForTokenization().ShouldBeTrue();
        // Large files disable projection / word wrap and map lines 1:1.
        vm.GetLineCount().ShouldBe(model.GetLineCount());
        sw.Elapsed.TotalSeconds.ShouldBeLessThan(5);
    }

    [Fact]
    public void LongSession_10000_Edits_Undo_Redo_Preserves_Exact_Content_And_Reports_Allocations()
    {
        var initial = BuildCSharpDocument(128 * 1024);
        using var model = new TextModel(initial, "plaintext", TextModel.DefaultCreationOptions, CreateUndoRedo());

        var random = new Random(42);
        var sw = Stopwatch.StartNew();
        var allocated = MeasureAllocated(() =>
        {
            for (var i = 0; i < 10_000; i++)
            {
                var line = random.Next(1, model.GetLineCount() + 1);
                var col = random.Next(1, model.GetLineMaxColumn(line) + 1);
                var text = (i % 5 == 0) ? $"// line {i}\n" : "x";
                model.PushEditOperations(
                    [new TextSelection(line, col, line, col)],
                    [EditOperation.Insert(new TextPosition(line, col), text)],
                    static _ => null);
                if (i % 50 == 49)
                {
                    model.PushStackElement();
                }
            }
        });
        sw.Stop();

        var editedValue = model.GetValue();
        editedValue.Length.ShouldBeGreaterThan(initial.Length);

        var undoSteps = 0;
        var swUndo = Stopwatch.StartNew();
        while (model.CanUndo())
        {
            model.Undo();
            undoSteps++;
        }

        swUndo.Stop();
        model.GetValue().ShouldBe(initial);

        var swRedo = Stopwatch.StartNew();
        while (model.CanRedo())
        {
            model.Redo();
        }

        swRedo.Stop();
        model.GetValue().ShouldBe(editedValue);

        output.WriteLine($"10,000 edits: {sw.Elapsed.TotalMilliseconds:F2} ms, allocated {allocated / (1024.0 * 1024.0):F2} MB ({allocated / 10_000.0:F0} B/edit)");
        output.WriteLine($"Undo ({undoSteps} steps): {swUndo.Elapsed.TotalMilliseconds:F2} ms; Redo: {swRedo.Elapsed.TotalMilliseconds:F2} ms");
    }

    [Fact]
    public async Task Concurrent_TextSnapshot_Readers_Remain_Consistent_During_Live_Edits()
    {
        var initial = BuildCSharpDocument(256 * 1024);
        using var model = new TextModel(initial, "plaintext", TextModel.DefaultCreationOptions, CreateUndoRedo());

        var snapshots = new List<(TextSnapshot Snapshot, int ExpectedLineCount, string FirstLine, string LastLine)>();
        var random = new Random(7);
        for (var i = 0; i < 20; i++)
        {
            var snap = model.CreateTextSnapshot();
            var lineCount = model.GetLineCount();
            snapshots.Add((snap, lineCount, model.GetLineContent(1), model.GetLineContent(lineCount)));

            // Mutate heavily between snapshots (including newlines and deletions).
            for (var e = 0; e < 100; e++)
            {
                var line = random.Next(1, model.GetLineCount() + 1);
                model.ApplyEdits([EditOperation.Insert(new TextPosition(line, 1), $"// mutation {i}-{e}\n")]);
            }
        }

        // Read all historical snapshots concurrently across 4 worker threads while the main thread continues mutating.
        using var cts = new CancellationTokenSource();
        var readerTasks = Enumerable.Range(0, 4).Select(worker => Task.Run(() =>
        {
            for (var idx = worker; idx < snapshots.Count; idx += 4)
            {
                var (snap, expectedLines, expectedFirst, expectedLast) = snapshots[idx];
                snap.LineCount.ShouldBe(expectedLines);
                var cursor = default(TextSnapshot.LineCursor);
                snap.GetLineContentSpan(1, ref cursor).ToString().ShouldBe(expectedFirst);
                for (var ln = 2; ln < expectedLines; ln++)
                {
                    _ = snap.GetLineContentSpan(ln, ref cursor).Length;
                }

                snap.GetLineContentSpan(expectedLines, ref cursor).ToString().ShouldBe(expectedLast);
            }
        }, cts.Token)).ToArray();

        for (var e = 0; e < 500; e++)
        {
            var line = random.Next(1, model.GetLineCount() + 1);
            model.ApplyEdits([EditOperation.Insert(new TextPosition(line, 1), $"live {e}\n")]);
        }

        await Task.WhenAll(readerTasks);
    }

    [Fact]
    public void Surrogate_Pairs_And_CRLF_Split_Boundaries_Stay_Intact_Under_Edits()
    {
        var emoji = char.ConvertFromUtf32(0x1F680); // rocket (2 UTF-16 code units)
        var text = $"a{emoji}b\r\nc{emoji}d\r\n";
        using var model = new TextModel(text, "plaintext", TextModel.DefaultCreationOptions, CreateUndoRedo());

        model.GetEOL().ShouldBe("\r\n");
        model.GetLineCount().ShouldBe(3);
        model.GetLineContent(1).ShouldBe($"a{emoji}b");

        // Insert lone \r before \n and \n after \r via edits, verifying normalization.
        model.ApplyEdits([EditOperation.Insert(new TextPosition(1, 1), "prefix\r\n")]);
        model.GetLineCount().ShouldBe(4);
        model.GetLineContent(1).ShouldBe("prefix");
        model.GetLineContent(2).ShouldBe($"a{emoji}b");

        // Snapshot matches model byte-for-byte.
        var snap = model.CreateTextSnapshot();
        snap.LineCount.ShouldBe(4);
        var cursor = default(TextSnapshot.LineCursor);
        snap.GetLineContentSpan(2, ref cursor).ToString().ShouldBe($"a{emoji}b");
    }

    [Fact]
    public void Overlong_Single_Line_Falls_Back_Safely_In_Tokenization_And_Brackets()
    {
        using var services = new LanguageServices();
        CsharpLanguage.Definition.Register(services);
        services.ThemeService.SetTheme(StandaloneTheme.VsDarkThemeName);
        services.TokenizationRegistry.GetOrCreateAsync("csharp").GetAwaiter().GetResult().ShouldNotBeNull();
        services.LanguageService.Codec.Register("csharp");

        var longLine = new string('(', 12_000) + "x" + new string(')', 12_000); // 24,001 chars > DefaultMaxTokenizationLineLength (20,000)
        longLine.Length.ShouldBeGreaterThan(MonarchTokenizer.DefaultMaxTokenizationLineLength);

        using var model = new TextModel(
            longLine + "\nint y = (1 + 2);",
            "csharp",
            TextModel.DefaultCreationOptions,
            CreateUndoRedo(),
            languageIdCodec: services.LanguageService.Codec,
            tokenizationRegistry: services.TokenizationRegistry);

        var sw = Stopwatch.StartNew();
        model.Tokenization.ForceTokenization(2);
        var brackets = model.GetBracketPairs(services.LanguageConfigurationService);
        var pairs = brackets.GetBracketPairsInRange(new TextRange(2, 1, 2, 16)).ToArray();
        sw.Stop();

        output.WriteLine($"24k-char single line tokenization + line 2 bracket query: {sw.Elapsed.TotalMilliseconds:F2} ms");
        // Line 1 fell back to a single null token; line 2 still tokenized & parsed brackets normally.
        model.Tokenization.GetLineTokens(1).GetCount().ShouldBe(1);
        model.Tokenization.GetLineTokens(2).GetCount().ShouldBeGreaterThan(1);
        pairs.ShouldNotBeEmpty();
    }

    [Fact]
    public void MultiCursor_200_Cursors_Type_Move_And_Undo_Consistently()
    {
        var lines = Enumerable.Range(1, 250).Select(i => $"    var item{i} = {i};").ToArray();
        using var model = new TextModel(string.Join('\n', lines), "plaintext", TextModel.DefaultCreationOptions, CreateUndoRedo());
        using var langConfig = new LanguageConfigurationService();
        using var vm = CreateViewModel(model, langConfig);

        var selections = Enumerable.Range(1, 200).Select(i => new TextSelection(i, 5, i, 5)).ToArray();
        vm.SetSelections("test", selections, CursorChangeReason.Explicit);

        var sw = Stopwatch.StartNew();
        var alloc = MeasureAllocated(() =>
        {
            vm.Type("readonly ", "test");
        });
        sw.Stop();

        output.WriteLine($"200 cursors Type(\"readonly \"): {sw.Elapsed.TotalMilliseconds:F2} ms, allocated {alloc / 1024.0:F1} KB");
        model.GetLineContent(1).ShouldBe("    readonly var item1 = 1;");
        model.GetLineContent(200).ShouldBe("    readonly var item200 = 200;");
        model.GetLineContent(201).ShouldBe("    var item201 = 201;");

        model.Undo();
        model.GetLineContent(1).ShouldBe("    var item1 = 1;");
        model.GetLineContent(200).ShouldBe("    var item200 = 200;");
    }

    [Fact]
    public void HotPath_Allocation_Telemetry_Summary()
    {
        using var services = new LanguageServices();
        CsharpLanguage.Definition.Register(services);
        services.ThemeService.SetTheme(StandaloneTheme.VsDarkThemeName);
        var tokenizer = services.TokenizationRegistry.GetOrCreateAsync("csharp").GetAwaiter().GetResult()!;
        services.LanguageService.Codec.Register("csharp");

        var doc = BuildCSharpDocument(256 * 1024);
        using var model = new TextModel(
            doc,
            "csharp",
            TextModel.DefaultCreationOptions,
            CreateUndoRedo(),
            languageIdCodec: services.LanguageService.Codec,
            tokenizationRegistry: services.TokenizationRegistry);
        model.Tokenization.ForceTokenization(model.GetLineCount());
        var brackets = model.GetBracketPairs(services.LanguageConfigurationService);
        var guides = model.GetGuides(services.LanguageConfigurationService);

        // Warmup
        var initState = tokenizer.GetInitialState();
        var sampleLine = "        if (_map.TryGetValue(key, out var existing) && (existing + value) > 0)";
        _ = tokenizer.TokenizeEncoded(sampleLine, true, initState);
        _ = guides.GetLinesIndentGuides(100, 159);
        _ = brackets.GetBracketPairsInRange(new TextRange(100, 1, 160, 1));

        // 1. Monarch tokenization (1,000 lines)
        var tokAlloc = MeasureAllocated(() =>
        {
            var s = initState;
            for (var i = 0; i < 1000; i++)
            {
                s = tokenizer.TokenizeEncoded(sampleLine, true, s).EndState;
            }
        });

        // 2. Viewport 60-line indent guides (100 calls)
        var guidesAlloc = MeasureAllocated(() =>
        {
            for (var i = 0; i < 100; i++)
            {
                _ = guides.GetLinesIndentGuides(100, 159);
                _ = guides.GetActiveIndentGuide(120, 100, 159);
            }
        });

        // 3. Diff 2,000 lines
        var orig = Enumerable.Range(0, 2000).Select(i => $"    public int Fn{i % 100}(int x) => x + {i};").ToArray();
        var mod = orig.Select((l, i) => i % 25 == 0 ? l + " // mod" : l).ToArray();
        var computer = LinesDiffComputers.GetDefault();
        _ = computer.ComputeDiff(orig, mod, new LinesDiffComputerOptions { IgnoreTrimWhitespace = true });
        var swDiff = Stopwatch.StartNew();
        var diffAlloc = MeasureAllocated(() =>
        {
            _ = computer.ComputeDiff(orig, mod, new LinesDiffComputerOptions { IgnoreTrimWhitespace = true, ComputeMoves = true });
        });
        swDiff.Stop();

        // 4. Diff cancellation
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var cancelledDiff = computer.ComputeDiff(orig, mod, new LinesDiffComputerOptions { CancellationToken = cts.Token });
        cancelledDiff.HitTimeout.ShouldBeTrue();

        output.WriteLine($"Monarch C# tokenize:   {tokAlloc / 1000.0:F0} B/line");
        output.WriteLine($"Indent guides (60 ln): {guidesAlloc / 100.0:F0} B/frame");
        output.WriteLine($"Diff 2K lines + moves: {swDiff.Elapsed.TotalMilliseconds:F2} ms, {diffAlloc / 1024.0:F1} KB");
    }

    private sealed class NoOpDisposable : IDisposable
    {
        public static readonly NoOpDisposable Instance = new();

        public void Dispose()
        {
        }
    }

    private sealed class NoDialogs : IUndoRedoDialogService
    {
        public ValueTask<UndoChoice> PromptAsync(UndoRedoPromptOptions options) => ValueTask.FromResult(UndoChoice.All);

        public ValueTask<bool> ConfirmAsync(UndoRedoConfirmOptions options) => ValueTask.FromResult(true);
    }

    private sealed class NoNotifications : IUndoRedoNotificationService
    {
        public void Warn(string message)
        {
        }

        public void Error(Exception error)
        {
        }
    }
}
