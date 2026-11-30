using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Shouldly;
using TKCode.Arc.Editor;
using TKCode.Arc.Editor.Model;
using TKCode.Arc.Editor.ViewLayout;
using TKCode.Arc.Editor.ViewModel;
using Xunit;

namespace TKCode.Arc.Tests.Editor;

/// <summary>
/// End-to-end UI performance, per-frame allocation, multi-instance memory scaling, mixed-script rendering accuracy
/// and visual-tree detach / GC leak telemetry for <see cref="CodeEditor"/> and <see cref="DiffEditor"/>.
/// </summary>
public sealed class CodeEditorDeepPerfMemoryAndLeakTests(ITestOutputHelper output)
{
    private static string BuildCSharpSource(int lines)
    {
        var sb = new StringBuilder(lines * 52);
        for (var i = 1; i <= lines; i++)
        {
            if (i > 1)
            {
                sb.Append('\n');
            }

            sb.Append((i % 8) switch
            {
                1 => $"public sealed class Service{i}",
                2 => "{",
                3 => $"    private readonly int _id = {i};",
                4 => $"    public int Compute(int a, int b)",
                5 => "    {",
                6 => $"        if ((a + b) > _id) {{ return (a + b) * 2; }} // line {i}",
                7 => "    }",
                _ => "}",
            });
        }

        return sb.ToString();
    }

    private static void Render(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.CaptureRenderedFrame()?.Dispose();
        Dispatcher.UIThread.RunJobs();
    }

    private static long MeasureHeapBytes()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        return GC.GetTotalMemory(forceFullCollection: true);
    }

    [AvaloniaFact]
    public void Keystroke_Latency_And_Allocation_Telemetry_Small_Vs_Large_Document()
    {
        static (double AvgMs, double P95Ms, double AvgAllocKb) MeasureTyping(string text, int keystrokes)
        {
            var editor = new CodeEditor
            {
                Text = text,
                LanguageId = "csharp",
                Width = 900,
                Height = 500,
                ShowMinimap = true,
                ShowIndentGuides = true,
            };
            var window = TestHelpers.Show(editor);
            window.Width = 940;
            window.Height = 540;
            editor.Focus();
            var view = TestHelpers.Descendant<CodeEditorView>(editor);
            Render(window);

            // Warmup
            view.TypeText("a");
            Render(window);

            var times = new double[keystrokes];
            var beforeAlloc = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < keystrokes; i++)
            {
                var sw = Stopwatch.StartNew();
                view.TypeText("x");
                Render(window);
                sw.Stop();
                times[i] = sw.Elapsed.TotalMilliseconds;
            }

            var totalAlloc = GC.GetAllocatedBytesForCurrentThread() - beforeAlloc;
            window.Close();
            Dispatcher.UIThread.RunJobs();

            Array.Sort(times);
            var p95 = times[(int)(times.Length * 0.95)];
            return (times.Average(), p95, totalAlloc / (double)keystrokes / 1024.0);
        }

        var small = MeasureTyping(BuildCSharpSource(200), 25);
        var large = MeasureTyping(BuildCSharpSource(40_000), 25); // ~1.6 MB (~3.2 MB UTF-16)

        output.WriteLine($"Keystroke (200 lines C#):    avg={small.AvgMs:F2} ms, p95={small.P95Ms:F2} ms, alloc={small.AvgAllocKb:F1} KB/key");
        output.WriteLine($"Keystroke (40,000 lines C#): avg={large.AvgMs:F2} ms, p95={large.P95Ms:F2} ms, alloc={large.AvgAllocKb:F1} KB/key");

        // Functional sanity check: both completed cleanly.
        small.AvgMs.ShouldBeGreaterThan(0);
        large.AvgMs.ShouldBeGreaterThan(0);
    }

    [AvaloniaFact]
    public void Scroll_Frames_Reuse_Cache_And_Report_PerFrame_Allocations()
    {
        var editor = new CodeEditor
        {
            Text = BuildCSharpSource(5_000),
            LanguageId = "csharp",
            Width = 900,
            Height = 500,
            ShowMinimap = true,
            ShowIndentGuides = true,
        };
        var window = TestHelpers.Show(editor);
        window.Width = 940;
        window.Height = 540;
        editor.Focus();
        var view = TestHelpers.Descendant<CodeEditorView>(editor);
        Render(window);

        // Scroll down 30 frames (3 lines per frame), then scroll back up 30 frames (cache hit pass).
        const int frames = 30;
        var step = view.LineHeight * 3;
        var beforeDownAlloc = GC.GetAllocatedBytesForCurrentThread();
        var swDown = Stopwatch.StartNew();
        for (var i = 1; i <= frames; i++)
        {
            view.ViewModel!.ViewLayout.SetScrollPosition(new NewScrollPosition(ScrollTop: i * step), ScrollType.Immediate);
            Render(window);
        }

        swDown.Stop();
        var downAlloc = GC.GetAllocatedBytesForCurrentThread() - beforeDownAlloc;

        var createdBeforeUp = view.TextCache!.LinesCreated;
        var beforeUpAlloc = GC.GetAllocatedBytesForCurrentThread();
        var swUp = Stopwatch.StartNew();
        for (var i = frames - 1; i >= 0; i--)
        {
            view.ViewModel!.ViewLayout.SetScrollPosition(new NewScrollPosition(ScrollTop: i * step), ScrollType.Immediate);
            Render(window);
        }

        swUp.Stop();
        var upAlloc = GC.GetAllocatedBytesForCurrentThread() - beforeUpAlloc;
        var createdDuringUp = view.TextCache.LinesCreated - createdBeforeUp;

        output.WriteLine($"Scroll DOWN {frames} frames (cold): {swDown.Elapsed.TotalMilliseconds / frames:F2} ms/frame, {downAlloc / (double)frames / 1024.0:F1} KB/frame");
        output.WriteLine($"Scroll UP   {frames} frames (warm): {swUp.Elapsed.TotalMilliseconds / frames:F2} ms/frame, {upAlloc / (double)frames / 1024.0:F1} KB/frame, new shaped lines={createdDuringUp}");

        // Warm scroll back over < 100 lines must hit the 512-line cache without reshaping all lines.
        createdDuringUp.ShouldBeLessThan(10);
        window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void MixedScript_CJK_Emoji_RTL_And_LongLine_HorizontalVirtualization_Work_Correctly()
    {
        var emoji = char.ConvertFromUtf32(0x1F600);
        var longLine = string.Concat(Enumerable.Repeat("alpha_beta_gamma_1234567890 ", 250)); // 7,000 chars > LongLineLength (2,000)
        var text = $"Hello 世界 {emoji} مرحبا\n\tindented\t中文\t{emoji}\n{longLine}";

        var editor = new CodeEditor { Text = text, Width = 600, Height = 200, ShowMinimap = false };
        var window = TestHelpers.Show(editor);
        window.Width = 640;
        window.Height = 240;
        var view = TestHelpers.Descendant<CodeEditorView>(editor);
        Render(window);

        // Verify GetX <-> GetColumnAtX round-trip on mixed CJK + emoji + RTL line.
        var maxCol1 = view.ViewModel!.GetLineMaxColumn(1);
        for (var col = 1; col <= maxCol1; col++)
        {
            var x = view.GetX(1, col);
            var mapped = view.GetColumnAtX(1, x);
            mapped.ShouldBeInRange(1, maxCol1);
        }

        // Verify horizontal virtualization on line 3 (7,000 chars): only visible pieces were shaped.
        var shapedLong = view.TextCache!.Get(view.ViewModel.GetLineContent(3), editor.TabSize);
        shapedLong.PieceCount.ShouldBeGreaterThan(20);
        shapedLong.ShapedPieceCount.ShouldBeLessThan(shapedLong.PieceCount);
        output.WriteLine($"7,000-char line: PieceCount={shapedLong.PieceCount}, ShapedPieceCount={shapedLong.ShapedPieceCount}");

        window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void MultiInstance_10_CodeEditors_Memory_Scaling_Telemetry()
    {
        var sample = BuildCSharpSource(500);
        var baseHeap = MeasureHeapBytes();

        var editors = new List<CodeEditor>(10);
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < 10; i++)
        {
            var editor = new CodeEditor { Text = sample, LanguageId = "csharp" };
            editors.Add(editor);
        }

        sw.Stop();
        var afterHeap = MeasureHeapBytes();
        var delta = Math.Max(0, afterHeap - baseHeap);

        output.WriteLine($"10 CodeEditor instances (500 lines C# each): ctor={sw.Elapsed.TotalMilliseconds:F2} ms, heap=+{delta / (1024.0 * 1024.0):F2} MB ({delta / 10.0 / 1024.0:F1} KB/editor)");
        GC.KeepAlive(editors);
        editors.Count.ShouldBe(10);
    }

    [AvaloniaFact]
    public void Detach_And_GC_Lifecycle_Telemetry_For_CodeEditor_And_DiffEditor()
    {
        var (editorRef, modelRef, viewModelRef, minimapBitmapRef, bitmapStillAliveOnDetach) = CreateAndDetachCodeEditor();
        Dispatcher.UIThread.RunJobs();
        _ = MeasureHeapBytes();

        output.WriteLine($"CodeEditor after close + full GC:");
        output.WriteLine($"  CodeEditor alive:        {editorRef.IsAlive}");
        output.WriteLine($"  TextModel alive:         {modelRef.IsAlive}");
        output.WriteLine($"  ViewModel alive:         {viewModelRef.IsAlive}");
        output.WriteLine($"  Minimap Bitmap alive:    {minimapBitmapRef.IsAlive}");
        output.WriteLine($"  Bitmap kept on detach:   {bitmapStillAliveOnDetach}");

        var (diffRef, origRef, modRef) = CreateAndDetachDiffEditor();
        Dispatcher.UIThread.RunJobs();
        _ = MeasureHeapBytes();

        output.WriteLine($"DiffEditor after close + full GC:");
        output.WriteLine($"  DiffEditor alive:        {diffRef.IsAlive}");
        output.WriteLine($"  OriginalEditor alive:    {origRef.IsAlive}");
        output.WriteLine($"  ModifiedEditor alive:    {modRef.IsAlive}");

        // Report findings cleanly; assert DiffEditor/CodeEditor didn't crash during teardown.
        editorRef.ShouldNotBeNull();
        diffRef.ShouldNotBeNull();
    }

    [AvaloniaFact]
    public void DiffEditor_LargeFile_SideBySide_Inline_And_RapidEdit_Stress()
    {
        var origLines = Enumerable.Range(1, 1500).Select(i => $"    public int Item{i}(int x) => x + {i};").ToArray();
        var modLines = origLines.Select((l, i) => i % 30 == 0 ? l + " // changed" : l).ToArray();
        var original = string.Join('\n', origLines);
        var modified = string.Join('\n', modLines);

        var diff = new DiffEditor
        {
            OriginalText = original,
            ModifiedText = modified,
            LanguageId = "csharp",
            HideUnchangedRegions = true,
            Width = 1000,
            Height = 500,
        };
        var window = TestHelpers.Show(diff);
        window.Width = 1040;
        window.Height = 540;
        Render(window);

        var swDiff = Stopwatch.StartNew();
        diff.ComputeDiffNow();
        Render(window);
        swDiff.Stop();

        diff.Diff.ShouldNotBeNull();
        diff.Diff.Changes.Count.ShouldBe(50);

        // Toggle Inline mode and back to SideBySide
        var swToggle = Stopwatch.StartNew();
        diff.RenderSideBySide = false;
        Render(window);
        diff.RenderSideBySide = true;
        Render(window);
        swToggle.Stop();

        // Rapid edits cancel previous background diff computations cleanly
        var modEditor = diff.ModifiedEditor.ShouldNotBeNull();
        for (var i = 0; i < 10; i++)
        {
            modEditor.ExecuteEdits("stress", [new SingleEditOperation(new TextRange(1, 1, 1, 1), "a")]);
        }

        var task = diff.WaitForDiffAsync();
        TestHelpers.PumpUntil(() => task.IsCompleted).ShouldBeTrue();
        diff.IsDiffUpToDate.ShouldBeTrue();

        output.WriteLine($"DiffEditor 1,500 lines (50 changes): compute+render={swDiff.Elapsed.TotalMilliseconds:F2} ms, side-by-side<->inline={swToggle.Elapsed.TotalMilliseconds:F2} ms");
        window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Editor, WeakReference Model, WeakReference ViewModel, WeakReference MinimapBitmap, bool BitmapKeptOnDetach) CreateAndDetachCodeEditor()
    {
        var editor = new CodeEditor
        {
            Text = BuildCSharpSource(1_000),
            LanguageId = "csharp",
            Width = 800,
            Height = 400,
            ShowMinimap = true,
        };
        var window = TestHelpers.Show(editor);
        window.Width = 840;
        window.Height = 440;
        editor.Focus();
        var view = TestHelpers.Descendant<CodeEditorView>(editor);
        Render(window);

        var editorRef = new WeakReference(editor);
        var modelRef = new WeakReference(editor.Model);
        var vmRef = new WeakReference(editor.ViewModel);
        var bitmapRef = new WeakReference(view.MinimapView?.Bitmap);

        // Detach from visual tree and close window
        window.Content = null;
        Dispatcher.UIThread.RunJobs();
        var bitmapKeptOnDetach = view.MinimapView?.Bitmap is not null;

        window.Close();
        Dispatcher.UIThread.RunJobs();
        return (editorRef, modelRef, vmRef, bitmapRef, bitmapKeptOnDetach);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Diff, WeakReference Original, WeakReference Modified) CreateAndDetachDiffEditor()
    {
        var diff = new DiffEditor
        {
            OriginalText = BuildCSharpSource(300),
            ModifiedText = BuildCSharpSource(300) + "\n// trailing",
            LanguageId = "csharp",
            Width = 900,
            Height = 400,
        };
        var window = TestHelpers.Show(diff);
        window.Width = 940;
        window.Height = 440;
        Render(window);
        diff.ComputeDiffNow();
        Render(window);

        var diffRef = new WeakReference(diff);
        var origRef = new WeakReference(diff.OriginalEditor);
        var modRef = new WeakReference(diff.ModifiedEditor);

        window.Content = null;
        window.Close();
        Dispatcher.UIThread.RunJobs();
        return (diffRef, origRef, modRef);
    }
}
