using System.Text;
using BenchmarkDotNet.Attributes;
using TKCode.Arc.Editor.Config;
using TKCode.Arc.Editor.Cursor;
using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Model;
using TKCode.Arc.Editor.ViewLayout;
using TKCode.Arc.Editor.ViewModel;
using EditorViewModel = TKCode.Arc.Editor.ViewModel.ViewModel;

namespace TKCode.Arc.Editor.Benchmarks;

/// <summary>
/// ViewModel benchmarks: projected model build with/without word wrap, folding hidden areas, viewport scrolling
/// projection queries, and multi-cursor typing.
/// </summary>
[MemoryDiagnoser]
public class ViewModelBenchmarks
{
    private TextModel _model = null!;
    private LanguageConfigurationService _langConfig = null!;
    private EditorViewModel _unwrappedVm = null!;
    private EditorViewModel _wrappedVm = null!;
    private List<TextRange> _foldRanges = null!;

    [Params(20_000)]
    public int LineCount { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _langConfig = new LanguageConfigurationService();
        var sb = new StringBuilder(LineCount * 96);
        for (var i = 1; i <= LineCount; i++)
        {
            if (i > 1)
            {
                sb.Append('\n');
            }

            sb.Append("    var item").Append(i).Append(" = ComputeSomethingWithLongIdentifierName(alpha, beta, gamma, \"segment_")
                .Append(i).Append("_padding_for_word_wrap_benchmark\");");
        }

        _model = new TextModel(sb.ToString(), "plaintext", TextModel.DefaultCreationOptions, Documents.CreateUndoRedoService());
        _unwrappedVm = CreateViewModel(_model, wrappingColumn: -1);
        _wrappedVm = CreateViewModel(_model, wrappingColumn: 80);

        _foldRanges = new List<TextRange>(500);
        for (var i = 10; i < Math.Min(LineCount - 10, 10_000); i += 20)
        {
            _foldRanges.Add(new TextRange(i, 1, i + 8, 1));
        }
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _unwrappedVm.Dispose();
        _wrappedVm.Dispose();
        _model.Dispose();
        _langConfig.Dispose();
    }

    [Benchmark]
    public int BuildViewModel_WordWrapOn()
    {
        using var vm = CreateViewModel(_model, wrappingColumn: 80);
        return vm.GetLineCount();
    }

    [Benchmark]
    public int Fold500Regions_And_Unfold()
    {
        _unwrappedVm.SetHiddenAreas(_foldRanges, "bench");
        var folded = _unwrappedVm.GetLineCount();
        _unwrappedVm.SetHiddenAreas([], "bench");
        return folded + _unwrappedVm.GetLineCount();
    }

    [Benchmark]
    public long Scroll_200Frames_ViewportRenderData()
    {
        long total = 0;
        var maxLine = _wrappedVm.GetLineCount();
        for (var frame = 0; frame < 200; frame++)
        {
            var top = (frame * 19.0 * 15) % (maxLine * 19.0);
            _wrappedVm.ViewLayout.SetScrollPosition(new NewScrollPosition(ScrollTop: top), ScrollType.Immediate);
            var viewport = _wrappedVm.ViewLayout.GetLinesViewportData();
            var start = Math.Max(1, viewport.StartLineNumber);
            var end = Math.Min(maxLine, viewport.EndLineNumber);
            var visibleRange = new TextRange(start, 1, end, _wrappedVm.GetLineMaxColumn(end));
            for (var line = start; line <= end; line++)
            {
                total += _wrappedVm.GetViewportViewLineRenderingData(visibleRange, line).Content.Length;
            }
        }

        return total;
    }

    [Benchmark]
    public int MultiCursor_100Cursors_TypeAndUndo()
    {
        using var model = new TextModel(
            string.Join('\n', Enumerable.Range(1, 500).Select(i => $"    var x{i} = {i};")),
            "plaintext",
            TextModel.DefaultCreationOptions,
            Documents.CreateUndoRedoService());
        using var vm = CreateViewModel(model, wrappingColumn: -1);

        var selections = new TextSelection[100];
        for (var i = 0; i < 100; i++)
        {
            selections[i] = new TextSelection(i + 1, 5, i + 1, 5);
        }

        vm.SetSelections("bench", selections, CursorChangeReason.Explicit);
        vm.Type("a", "bench");
        vm.Type("b", "bench");
        model.Undo();
        return vm.GetCursorStates().Count;
    }

    private EditorViewModel CreateViewModel(TextModel model, int wrappingColumn)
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
            _langConfig);
    }

    private sealed class NoOpDisposable : IDisposable
    {
        public static readonly NoOpDisposable Instance = new();

        public void Dispose()
        {
        }
    }
}
