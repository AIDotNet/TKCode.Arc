using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using StreamMark.Avalonia.Rendering;
using StreamMark.Avalonia.Selection;
using StreamMark.Avalonia.Themes;
using StreamMark.Core.Model;
using Xunit;

namespace StreamMark.Avalonia.Tests.Rendering;

/// <summary>
/// 窄宽度流式 Markdown 表格排版回归与压力测试（覆盖 issue #263：CJK + Latin 混排表格在
/// ScrollViewer(HorizontalScrollBarVisibility=Disabled) 窄栏中逐 token 流式渲染与缩放重排）。
/// </summary>
public sealed class TableStreamingLayoutTests
{
    private const string RichCjkLatinTable = """
        下面是对系统各模块的对比分析：

        | 模块 / Module | 状态 | 关键配置 `Config` | 详细说明（中英混排与标点） |
        | :--- | :---: | :--- | ---: |
        | **渲染引擎** `SegmentLayout` | ✅ 正常 | `UseRunCache=true` | 流式排版时逐行更新，避免 `ShapedBuffer.SplitAscending` 在窄列换行时出现越界或缓存失效。 |
        | **表格视图** `TableBlockView` | ⚠️ 关注 | `MinColumn=64` | 先以 `Size.Infinity` 测自然宽度，再按可用宽度 `280px`~`360px` 收缩列宽并重新测量每格高度。 |
        | 字体回退 *Fallback* | 🚀 优化 | `Inter, $Default` | 混合中文、英文 internationalization、数字 `123.45`、全角标点“引号”（括号）与行内<br>换行段落。 |
        | 链接与样式 | 📊 统计 | `MarkdownStream` | 参考 [Avalonia 文档](https://docs.avaloniaui.net) 与 `TextRunCache` 增量失效策略，支持 **粗体** 与 ~~删除线~~。 |

        表格之后的总结段落，确认末尾状态切换后表格缓存已正确释放。
        """;

    [Theory]
    [InlineData(true, 240)]
    [InlineData(true, 280)]
    [InlineData(true, 320)]
    [InlineData(true, 360)]
    [InlineData(false, 240)]
    [InlineData(false, 280)]
    [InlineData(false, 320)]
    [InlineData(false, 360)]
    public async Task StreamingNarrowCjkLatinTable_InScrollViewer_SucceedsAndMatchesReference(bool useRunCache, double width)
    {
        await HeadlessApp.Run(async () =>
        {
            TextSegmentView.UseRunCache = useRunCache;
            try
            {
                var streamed = await StreamTableAndCaptureBreaks(RichCjkLatinTable, width, resizeMidStream: true);
                var reference = await RenderFullTableAndCaptureBreaks(RichCjkLatinTable, width);

                Assert.Equal(reference.Count, streamed.Count);
                Assert.True(streamed.Count >= 20, $"expected at least 20 table cells, got {streamed.Count}");
                for (var i = 0; i < reference.Count; i++)
                {
                    Assert.Equal(reference[i].Text, streamed[i].Text);
                    Assert.Equal(reference[i].Breaks, streamed[i].Breaks);
                }
            }
            finally
            {
                TextSegmentView.UseRunCache = true;
            }
        });
    }

    [Theory]
    [InlineData(280)]
    [InlineData(360)]
    public async Task StreamingNarrowTable_WithAndWithoutRunCache_ProduceIdenticalLayout(double width)
    {
        await HeadlessApp.Run(async () =>
        {
            try
            {
                TextSegmentView.UseRunCache = true;
                var withCache = await StreamTableAndCaptureBreaks(RichCjkLatinTable, width, resizeMidStream: true);

                TextSegmentView.UseRunCache = false;
                var withoutCache = await StreamTableAndCaptureBreaks(RichCjkLatinTable, width, resizeMidStream: true);

                Assert.Equal(withoutCache.Count, withCache.Count);
                for (var i = 0; i < withoutCache.Count; i++)
                {
                    Assert.Equal(withoutCache[i].Text, withCache[i].Text);
                    Assert.Equal(withoutCache[i].Breaks, withCache[i].Breaks);
                    Assert.Equal(withoutCache[i].Height, withCache[i].Height, precision: 3);
                }
            }
            finally
            {
                TextSegmentView.UseRunCache = true;
            }
        });
    }

    [Fact]
    public async Task StreamingNarrowTable_SmoothPaced_InScrollViewer_Succeeds()
    {
        await HeadlessApp.Run(async () =>
        {
            var stream = new MarkdownStream(smooth: true, fadeDuration: TimeSpan.FromMilliseconds(120));
            var view = CreateViewWithInterFallback(stream: stream);
            var scroll = new ScrollViewer
            {
                Width = 280,
                Height = 600,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = view,
            };
            var window = new Window { Width = 280, Height = 600, Content = scroll };
            window.Show();

            int[] steps = [2, 3, 5, 4, 3];
            var stepIndex = 0;
            var offset = 0;
            while (offset < RichCjkLatinTable.Length)
            {
                var take = SafeRuneChunkLength(RichCjkLatinTable, offset, steps[stepIndex++ % steps.Length]);
                stream.Push(RichCjkLatinTable.Substring(offset, take));
                offset += take;
                await HeadlessApp.Settle(1);
                if (stepIndex % 25 == 0)
                {
                    scroll.Width = stepIndex % 50 == 0 ? 360 : 280;
                    window.Width = scroll.Width;
                    await HeadlessApp.Settle(1);
                }
            }

            stream.Complete();
            for (var i = 0; i < 60 && !stream.Document.IsComplete; i++)
            {
                await HeadlessApp.Settle(1);
            }
            await stream.Document.WhenIdle();
            view.ApplyLatest();
            await HeadlessApp.Settle(3);

            var table = view.GetVisualDescendants().OfType<TableBlockView>().Single();
            Assert.True(table.DesiredSize.Height > 0);
            Assert.All(table.Segments().Cast<TextSegmentView>(), cell =>
            {
                Assert.NotNull(cell.Layout);
                Assert.True(cell.Layout!.LineCount >= 1);
            });

            window.Close();
        });
    }

    [Fact]
    public async Task NarrowTable_CellMutations_Shrinking_Alignment_BiDi_Justify_And_InlineObjects()
    {
        await HeadlessApp.Run(async () =>
        {
            // 包含对齐变化、行内数学降级（TextObjectRun）、BiDi 混排、多段落 <br>、以及外层 justify 容器
            const string initialMarkdown = """
                <div style="text-align: justify">

                | 列一 Column | 列二 BiDi & Math | 列三 Multi-line |
                | :--- | :---: | ---: |
                | 初始较长内容 **加粗测试** 与 `inline_code_token` | مرحبا بالعالم mixed 中文与 $a+b | 第一行<br>第二行内容很长需要多次折行 |

                </div>
                """;

            const string mutatedMarkdown = """
                <div style="text-align: justify">

                | 列一 | 列二 BiDi & Math | 列三 Multi-line |
                | ---: | :--- | :---: |
                | 缩短 | مرحبا **更新** $x^2+y | 第一行<br>第二行缩短了<br>第三行新增 emoji 🚀 |

                </div>
                """;

            var view = CreateViewWithInterFallback(markdown: initialMarkdown);
            var scroll = new ScrollViewer
            {
                Width = 360,
                Height = 600,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = view,
            };
            var window = new Window { Width = 360, Height = 600, Content = scroll };
            window.Show();
            view.ApplyLatest();
            await HeadlessApp.Settle(2);

            double[] widths = [360, 280, 240, 160, 80, 40, 120, 300];
            foreach (var w in widths)
            {
                scroll.Width = w;
                view.Measure(new Size(w, double.PositiveInfinity));
                view.Arrange(new Rect(0, 0, w, view.DesiredSize.Height));
                await HeadlessApp.Settle(1);
            }

            // RefreshMarkdown 触发原地单元格收缩、对齐变更与样式变更
            view.RefreshMarkdown(mutatedMarkdown);
            await HeadlessApp.Settle(3);
            view.ApplyLatest();
            await HeadlessApp.Settle(2);

            foreach (var w in widths)
            {
                scroll.Width = w;
                view.Measure(new Size(w, double.PositiveInfinity));
                view.Arrange(new Rect(0, 0, w, view.DesiredSize.Height));
                await HeadlessApp.Settle(1);
            }

            var table = view.GetVisualDescendants().OfType<TableBlockView>().Single();
            Assert.True(table.DesiredSize.Height > 0);
            Assert.All(table.Segments().Cast<TextSegmentView>(), cell =>
            {
                Assert.NotNull(cell.Layout);
                Assert.True(cell.Layout!.LineCount >= 1);
            });

            window.Close();
        });
    }

    [Fact]
    public async Task StreamingTable_ChunkSplitMidSurrogateEmoji_DoesNotThrow()
    {
        await HeadlessApp.Run(async () =>
        {
            const string emojiTable = """
                | 项目 | 状态 | 描述 |
                |---|---|---|
                | 发布 🚀 管道 | ✅ 成功 | 支持 🎉 表情与 👨‍👩‍👧‍👦 组合序列在窄列中自动换行测试 |
                """;

            var stream = new MarkdownStream(smooth: false, fadeDuration: TimeSpan.Zero);
            var view = CreateViewWithInterFallback(stream: stream);
            var scroll = new ScrollViewer
            {
                Width = 260,
                Height = 600,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = view,
            };
            var window = new Window { Width = 260, Height = 600, Content = scroll };
            window.Show();

            // 故意按 1 个 UTF-16 char 切分，确保每个代理对（emoji）都会在半个高代理处触发一次流式排版
            for (var i = 0; i < emojiTable.Length; i++)
            {
                stream.Push(emojiTable.Substring(i, 1));
                Dispatcher.UIThread.RunJobs();
                await stream.Document.WhenIdle();
                view.ApplyLatest();
                view.Measure(new Size(260, double.PositiveInfinity));
                view.Arrange(new Rect(0, 0, 260, view.DesiredSize.Height));
            }

            stream.Complete();
            Dispatcher.UIThread.RunJobs();
            await stream.Document.WhenIdle();
            view.ApplyLatest();
            await HeadlessApp.Settle(2);

            var table = view.GetVisualDescendants().OfType<TableBlockView>().Single();
            Assert.True(table.DesiredSize.Height > 0);
            window.Close();
        });
    }

    [Fact]
    public async Task TextRunCache_CrLfSplitAndShrink_DoesNotKeepStaleCachedParagraph()
    {
        await HeadlessApp.Run(async () =>
        {
            TextSegmentView.UseRunCache = true;
            var view = CreateViewWithInterFallback(markdown: "seed");
            var window = new Window { Width = 320, Height = 400, Content = view };
            window.Show();
            view.ApplyLatest();
            await HeadlessApp.Settle(2);

            var context = new RenderContext(MarkdownStyle.Resolve(view), Extensions.MarkdownServices.Default, view.Selection, 0, null);

            var segment = new TextSegmentView { IsDocumentTail = true };
            var segWindow = new Window { Width = 320, Height = 400, Content = segment };
            segWindow.Show();

            // 1. 先写入 "alpha\r\nbeta" 并缓存（含两个段落，key 0 的长度是 7）
            var crlf = new InlineContent("alpha\r\nbeta", [], [], []);
            segment.SetTracked(context, new SegmentKey(0, 0, 0), crlf, 14);
            segment.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            segment.Measure(new Size(200, double.PositiveInfinity));

            // 2. 收缩为 "alpha\r"（总长度 6，差异点恰好在 \r 之后）：必须使 key 0 失效，不能复用长度为 7 的旧行
            var crOnly = new InlineContent("alpha\r", [], [], []);
            segment.SetTracked(context, new SegmentKey(0, 0, 0), crOnly, 14);
            segment.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            segment.Measure(new Size(120, double.PositiveInfinity));

            var totalLengthAfterShrink = segment.Layout!.TextLines.Sum(l => l.Length);
            Assert.Equal(crOnly.Text.Length, totalLengthAfterShrink);

            // 3. 再从 "alpha\r" 追加为 "alpha\r\ngamma"：必须合并为单个 CRLF 换行，而不是两个空行
            var crlfAgain = new InlineContent("alpha\r\ngamma", [], [], []);
            segment.SetTracked(context, new SegmentKey(0, 0, 0), crlfAgain, 14);
            segment.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            segment.Measure(new Size(200, double.PositiveInfinity));

            Assert.Equal(2, segment.Layout!.LineCount);
            Assert.Equal(crlfAgain.Text.Length, segment.Layout!.TextLines.Sum(l => l.Length));

            segWindow.Close();
            window.Close();
        });
    }

    private static MarkdownView CreateViewWithInterFallback(MarkdownStream? stream = null, string? markdown = null)
    {
        var view = new MarkdownView();
        view.Resources[MarkdownResourceKeys.FontFamily] = new FontFamily("Inter, $Default");
        if (stream is not null)
        {
            view.Stream = stream;
        }
        else if (markdown is not null)
        {
            view.Markdown = markdown;
        }
        return view;
    }

    private static async Task<List<CellSnapshot>> StreamTableAndCaptureBreaks(string markdown, double width, bool resizeMidStream)
    {
        var stream = new MarkdownStream(smooth: false, fadeDuration: TimeSpan.Zero);
        var view = CreateViewWithInterFallback(stream: stream);
        var scroll = new ScrollViewer
        {
            Width = width,
            Height = 700,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = view,
        };
        var window = new Window { Width = width, Height = 700, Content = scroll };
        window.Show();

        int[] chunkSizes = [2, 3, 5, 4, 2, 3];
        double[] resizeCycle = [240, 280, 320, 360, width];
        var step = 0;
        var offset = 0;
        while (offset < markdown.Length)
        {
            var len = SafeRuneChunkLength(markdown, offset, chunkSizes[step % chunkSizes.Length]);
            stream.Push(markdown.Substring(offset, len));
            offset += len;
            step++;

            Dispatcher.UIThread.RunJobs();
            await stream.Document.WhenIdle();
            view.ApplyLatest();

            var measureWidth = resizeMidStream && step % 19 == 0
                ? resizeCycle[(step / 19) % resizeCycle.Length]
                : width;
            scroll.Width = measureWidth;
            view.Measure(new Size(measureWidth, double.PositiveInfinity));
            view.Arrange(new Rect(0, 0, measureWidth, view.DesiredSize.Height));
        }

        stream.Complete();
        Dispatcher.UIThread.RunJobs();
        await stream.Document.WhenIdle();
        view.ApplyLatest();

        // 最终回到目标宽度测量与布局
        scroll.Width = width;
        window.Width = width;
        view.Measure(new Size(width, double.PositiveInfinity));
        view.Arrange(new Rect(0, 0, width, view.DesiredSize.Height));
        await HeadlessApp.Settle(2);

        var snapshots = CaptureTableCells(view);
        window.Close();
        return snapshots;
    }

    private static async Task<List<CellSnapshot>> RenderFullTableAndCaptureBreaks(string markdown, double width)
    {
        var view = CreateViewWithInterFallback(markdown: markdown);
        var scroll = new ScrollViewer
        {
            Width = width,
            Height = 700,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = view,
        };
        var window = new Window { Width = width, Height = 700, Content = scroll };
        window.Show();
        await HeadlessApp.Settle(2);
        view.ApplyLatest();
        view.Measure(new Size(width, double.PositiveInfinity));
        view.Arrange(new Rect(0, 0, width, view.DesiredSize.Height));
        await HeadlessApp.Settle(2);

        var snapshots = CaptureTableCells(view);
        window.Close();
        return snapshots;
    }

    private static List<CellSnapshot> CaptureTableCells(MarkdownView view)
    {
        var table = view.GetVisualDescendants().OfType<TableBlockView>().Single();
        var result = new List<CellSnapshot>();
        foreach (var cell in table.Segments().Cast<TextSegmentView>())
        {
            var layout = cell.Layout!;
            var breaks = new List<(int Start, int Length)>(layout.LineCount);
            for (var i = 0; i < layout.LineCount; i++)
            {
                breaks.Add((layout.LineStart(i), layout.LineLength(i)));
            }
            result.Add(new CellSnapshot(cell.Content.Text, breaks, layout.Height));
        }
        return result;
    }

    private static int SafeRuneChunkLength(string text, int offset, int desired)
    {
        var len = Math.Min(desired, text.Length - offset);
        if (len > 0 && offset + len < text.Length && char.IsHighSurrogate(text[offset + len - 1]))
        {
            len++;
        }
        return len;
    }

    private sealed record CellSnapshot(string Text, List<(int Start, int Length)> Breaks, double Height);
}
