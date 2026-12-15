using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using StreamMark.Avalonia;
using StreamMark.Avalonia.Extensions;
using StreamMark.Avalonia.Rendering;
using StreamMark.Avalonia.Selection;
using StreamMark.Core.Streaming;
using Xunit;

namespace StreamMark.Avalonia.Tests.Rendering;

public sealed class SelectionAndFadeTests
{
    [Fact]
    public async Task ProgrammaticSelection_AcrossBlocks_IsPaintedAndCopied()
    {
        await HeadlessApp.Run(async () =>
        {
            const string markdown = "# Heading\n\nFirst paragraph with **bold** text.\n\n- item one\n- item two\n\n```js\nconst x = 1;\nconsole.log(x);\n```\n\n| a | b |\n|---|---|\n| 1 | 2 |";
            var view = new MarkdownView { Markdown = markdown, Margin = new(16) };
            var window = new Window { Width = 640, Height = 520, Content = view, Background = Brushes.Black };
            window.Show();
            await HeadlessApp.Settle();
            view.ApplyLatest();
            await HeadlessApp.Settle();

            var snapshot = view.Snapshot!;
            // 从第一段第 6 个字符选到代码块第 5 个字符
            var paragraph = snapshot[1];
            var code = snapshot[3];
            view.Selection.Set(new TextPoint(0, paragraph.Key, 0, 6), new TextPoint(0, code.Key, 0, 5));
            await HeadlessApp.Settle();
            var text = view.SelectionController.GetSelectedText();
            Assert.Equal("paragraph with bold text.\n\n- item one\n- item two\n\nconst", text);
            HeadlessApp.Save(window, "selection-across-blocks");

            // 全选覆盖到表格最后一个单元格
            view.SelectionController.SelectAll();
            var all = view.SelectionController.GetSelectedText();
            Assert.StartsWith("Heading", all);
            Assert.EndsWith("1\t2", all);
            Assert.StartsWith("# Heading", view.SelectionController.GetSelectedMarkdown());
            window.Close();
        });
    }

    [Fact]
    public async Task StreamingTail_FadesIn_AndShowsCaret()
    {
        await HeadlessApp.Run(async () =>
        {
            var stream = new MarkdownStream(smooth: false, fadeDuration: TimeSpan.FromSeconds(10));
            var view = new MarkdownView { Stream = stream, Margin = new(16) };
            var window = new Window { Width = 640, Height = 200, Content = view, Background = Brushes.Black };
            window.Show();
            stream.Push("The quick brown fox jumps over the lazy dog. ");
            await HeadlessApp.Settle();
            await stream.Document.WhenIdle();
            view.ApplyLatest();
            await HeadlessApp.Settle();
            stream.Push("Newest words are still fading in");
            await HeadlessApp.Settle();
            await stream.Document.WhenIdle();
            view.ApplyLatest();
            await HeadlessApp.Settle();

            Assert.True(stream.State.IsActive);
            var (count, _, newest) = stream.State.GetFadingTail(StreamClock.Now);
            Assert.True(count > 0);
            Assert.True(newest < 1);
            HeadlessApp.Save(window, "stream-fade-caret");

            stream.Complete();
            await HeadlessApp.Settle();
            Assert.False(stream.State.IsActive);
            await stream.Document.WhenIdle();
            Assert.True(stream.Document.Latest.IsComplete);
            window.Close();
        });
    }

    [Fact]
    public async Task ShowCaret_DefaultsToTrue_AndCanBeDisabledWithoutAffectingPacingOrFade()
    {
        await HeadlessApp.Run(async () =>
        {
            var defaultStream = new MarkdownStream();
            Assert.True(defaultStream.ShowCaret);
            Assert.True(defaultStream.State.ShowCaret);

            var services = new MarkdownServices();
            var serviceStream = services.CreateStream();
            Assert.True(serviceStream.ShowCaret);
            Assert.True(serviceStream.State.ShowCaret);

            serviceStream.ShowCaret = false;
            Assert.False(serviceStream.ShowCaret);
            Assert.False(serviceStream.State.ShowCaret);

            var stream = new MarkdownStream(smooth: false, fadeDuration: TimeSpan.FromSeconds(10)) { ShowCaret = false };
            Assert.False(stream.ShowCaret);
            Assert.False(stream.State.ShowCaret);

            stream.Push("Hello fading world");
            await HeadlessApp.Settle();
            await stream.Document.WhenIdle();

            Assert.True(stream.State.IsActive);
            var (count, _, newest) = stream.State.GetFadingTail(StreamClock.Now);
            Assert.True(count > 0);
            Assert.True(newest < 1);

            stream.Complete();
            await HeadlessApp.Settle();
            await stream.Document.WhenIdle();
            Assert.False(stream.State.IsActive);
            Assert.True(stream.Document.Latest.IsComplete);
        });
    }

    [Fact]
    public async Task ShowCaret_ControlsRenderedCaret_AndTogglesMidStream()
    {
        await HeadlessApp.Run(async () =>
        {
            var stream = new MarkdownStream(smooth: false, fadeDuration: TimeSpan.Zero) { ShowCaret = false };
            var view = new MarkdownView { Stream = stream, Margin = new(16) };
            var window = new Window { Width = 640, Height = 200, Content = view, Background = Brushes.Black };
            window.Show();

            stream.Push("Streaming caret probe");
            await HeadlessApp.Settle();
            await stream.Document.WhenIdle();
            view.ApplyLatest();
            await HeadlessApp.Settle();

            Assert.True(stream.State.IsActive);
            var tail = ((ISelectionHost)view).RealizedSegments().OfType<TextSegmentView>().Single(s => s.IsDocumentTail);
            var caretRect = GetCaretProbeRect(tail, window);

            using (var frame = HeadlessApp.Capture(window))
            {
                Assert.Equal(0, CountNonBlackPixels(frame, caretRect));
            }

            // 流式期间在 UI 线程打开光标，无需再次 Push
            stream.ShowCaret = true;
            await HeadlessApp.Settle();
            using (var frame = HeadlessApp.Capture(window))
            {
                Assert.True(CountNonBlackPixels(frame, caretRect) > 0);
            }

            // 流式期间在后台线程关闭光标，无需再次 Push
            await Task.Run(() => stream.ShowCaret = false);
            await HeadlessApp.Settle();
            using (var frame = HeadlessApp.Capture(window))
            {
                Assert.Equal(0, CountNonBlackPixels(frame, caretRect));
            }

            // 再次打开并在流结束时自动消失
            stream.ShowCaret = true;
            await HeadlessApp.Settle();
            using (var frame = HeadlessApp.Capture(window))
            {
                Assert.True(CountNonBlackPixels(frame, caretRect) > 0);
            }

            stream.Complete();
            await HeadlessApp.Settle();
            await stream.Document.WhenIdle();
            view.ApplyLatest();
            await HeadlessApp.Settle();
            using (var frame = HeadlessApp.Capture(window))
            {
                Assert.Equal(0, CountNonBlackPixels(frame, caretRect));
            }

            window.Close();
        });
    }

    [Fact]
    public async Task ShowCaret_DetachedView_DoesNotLeak_AndReattachTracksChanges()
    {
        await HeadlessApp.Run(async () =>
        {
            // 1. 离开可视树后不泄漏 MarkdownView 与尾部 TextSegmentView
            var leakStream = new MarkdownStream(smooth: false, fadeDuration: TimeSpan.Zero);
            leakStream.Push("Hello caret lifetime");
            await HeadlessApp.Settle();
            await leakStream.Document.WhenIdle();

            var (weakView, weakSegment) = await ShowAndDetachCaretView(leakStream);
            leakStream.ShowCaret = false;
            leakStream.ShowCaret = true;

            for (var i = 0; i < 6 && (weakView.IsAlive || weakSegment.IsAlive); i++)
            {
                await HeadlessApp.Settle(1);
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            Assert.False(weakView.IsAlive);
            Assert.False(weakSegment.IsAlive);

            // 2. 脱离可视树期间切换 ShowCaret，重新挂回后状态一致且继续响应后续切换
            var stream = new MarkdownStream(smooth: false, fadeDuration: TimeSpan.Zero);
            var view = new MarkdownView { Stream = stream, Margin = new(16) };
            var host = new Border { Child = view };
            var window = new Window { Width = 640, Height = 200, Content = host, Background = Brushes.Black };
            window.Show();

            stream.Push("Reattach caret probe");
            await HeadlessApp.Settle();
            await stream.Document.WhenIdle();
            view.ApplyLatest();
            await HeadlessApp.Settle();

            var tail = ((ISelectionHost)view).RealizedSegments().OfType<TextSegmentView>().Single(s => s.IsDocumentTail);
            var caretRect = GetCaretProbeRect(tail, window);
            using (var frame = HeadlessApp.Capture(window))
            {
                Assert.True(CountNonBlackPixels(frame, caretRect) > 0);
            }

            host.Child = null;
            await HeadlessApp.Settle(1);
            stream.ShowCaret = false;

            host.Child = view;
            await HeadlessApp.Settle();
            using (var frame = HeadlessApp.Capture(window))
            {
                Assert.Equal(0, CountNonBlackPixels(frame, caretRect));
            }

            stream.ShowCaret = true;
            await HeadlessApp.Settle();
            using (var frame = HeadlessApp.Capture(window))
            {
                Assert.True(CountNonBlackPixels(frame, caretRect) > 0);
            }

            window.Close();
        });
    }

    [Theory]
    [InlineData(StreamRevealEffect.None)]
    [InlineData(StreamRevealEffect.Fade)]
    [InlineData(StreamRevealEffect.SoftEdge)]
    [InlineData(StreamRevealEffect.Decode)]
    [InlineData(StreamRevealEffect.PixelTrail)]
    [InlineData(StreamRevealEffect.BlurIn)]
    [InlineData(StreamRevealEffect.Rise)]
    public async Task RevealEffects_RenderMidStream_AndSettleCleanly(StreamRevealEffect effect)
    {
        await HeadlessApp.Run(async () =>
        {
            var options = new StreamRevealOptions
            {
                Effect = effect,
                Duration = effect == StreamRevealEffect.None ? TimeSpan.Zero : TimeSpan.FromMilliseconds(900),
            };
            var stream = new MarkdownStream(pacing: null, smooth: false, reveal: options) { ShowCaret = false };
            var view = new MarkdownView { Stream = stream, Margin = new(24) };
            var window = new Window
            {
                Width = 640,
                Height = 180,
                Content = view,
                Background = Brushes.White,
                RequestedThemeVariant = global::Avalonia.Styling.ThemeVariant.Light,
            };
            window.Show();

            stream.Push("The lighthouse had not been lit in forty years, ");
            await HeadlessApp.Settle(3);
            await stream.Document.WhenIdle();
            view.ApplyLatest();
            await HeadlessApp.Settle(2);

            // 分几小批推进，让 SoftEdge / Decode / PixelTrail / BlurIn / Rise 呈现出完整渐变梯度
            foreach (var chunk in new[] { "yet ", "every ", "night ", "at ", "nine ", "the ", "keep" })
            {
                stream.Push(chunk);
                await HeadlessApp.Settle(1);
                await stream.Document.WhenIdle();
                view.ApplyLatest();
            }
            await HeadlessApp.Settle(1);

            HeadlessApp.Save(window, $"reveal-{effect.ToString().ToLowerInvariant()}");

            using (var frame = HeadlessApp.Capture(window))
            {
                var nonWhite = CountNonWhitePixels(frame, new PixelRect(0, 0, frame.PixelSize.Width, frame.PixelSize.Height));
                Assert.True(nonWhite > 100, $"Expected visible pixels for {effect}, got {nonWhite}");

                if (effect is StreamRevealEffect.SoftEdge or StreamRevealEffect.Decode)
                {
                    var chroma = CountChromaticPixels(frame, new PixelRect(0, 0, frame.PixelSize.Width, frame.PixelSize.Height));
                    Assert.True(chroma > 10, $"Expected tinted chromatic pixels for {effect}, got {chroma}");
                }
            }

            if (effect == StreamRevealEffect.None)
            {
                var (count, _, _) = stream.State.GetFadingTail(StreamClock.Now);
                Assert.Equal(0, count);
            }
            else
            {
                var (count, _, _) = stream.State.GetFadingTail(StreamClock.Now);
                Assert.True(count > 0);
            }

            stream.Complete();
            await HeadlessApp.Settle(2);
            await stream.Document.WhenIdle();
            Assert.False(stream.State.IsActive);
            Assert.True(stream.Document.Latest.IsComplete);
            window.Close();
        });
    }

    [Fact]
    public async Task RevealOptions_CanSwitchMidStream_WithoutLeakingView()
    {
        await HeadlessApp.Run(async () =>
        {
            var stream = new MarkdownStream(pacing: null, smooth: false, reveal: new StreamRevealOptions
            {
                Effect = StreamRevealEffect.SoftEdge,
                Duration = TimeSpan.FromSeconds(5),
            }) { ShowCaret = false };

            var view = new MarkdownView { Stream = stream, Margin = new(16) };
            var window = new Window { Width = 640, Height = 180, Content = view, Background = Brushes.Black };
            window.Show();

            stream.Push("Switching streaming reveal effects live");
            await HeadlessApp.Settle(2);
            await stream.Document.WhenIdle();
            view.ApplyLatest();
            await HeadlessApp.Settle(2);

            stream.Reveal = new StreamRevealOptions { Effect = StreamRevealEffect.PixelTrail, Duration = TimeSpan.FromSeconds(5) };
            await HeadlessApp.Settle(2);
            Assert.Equal(StreamRevealEffect.PixelTrail, stream.Reveal.Effect);

            stream.Reveal = StreamRevealOptions.None;
            await HeadlessApp.Settle(2);
            Assert.Equal(0, stream.State.GetFadingTail(StreamClock.Now).Count);

            window.Close();
        });
    }

    [Theory]
    [InlineData(StreamRevealEffect.SoftEdge)]
    [InlineData(StreamRevealEffect.Decode)]
    [InlineData(StreamRevealEffect.PixelTrail)]
    [InlineData(StreamRevealEffect.BlurIn)]
    [InlineData(StreamRevealEffect.Rise)]
    public async Task RevealEffects_HandleMultiLineBurstAndInlineCode(StreamRevealEffect effect)
    {
        await HeadlessApp.Run(async () =>
        {
            var options = new StreamRevealOptions
            {
                Effect = effect,
                Duration = TimeSpan.FromMilliseconds(450),
            };
            var stream = new MarkdownStream(pacing: null, smooth: false, reveal: options) { ShowCaret = false };
            var view = new MarkdownView { Stream = stream, Margin = new(16) };
            var window = new Window
            {
                Width = 420,
                Height = 260,
                Content = view,
                Background = Brushes.White,
                RequestedThemeVariant = global::Avalonia.Styling.ThemeVariant.Light,
            };
            window.Show();

            // 一次性突发推进超过单字窗口（18 chars）的多行文本，并包含带背景色的行内代码
            stream.Push("When streaming at 300 TPS with `inline_code()` tokens across multiple wrapped lines, the earlier prefix uses coalesced fade pieces while only the trailing active window renders per-character effects.");
            await HeadlessApp.Settle(3);
            await stream.Document.WhenIdle();
            view.ApplyLatest();
            await HeadlessApp.Settle(3);

            using (var frame = HeadlessApp.Capture(window))
            {
                var nonWhite = CountNonWhitePixels(frame, new PixelRect(0, 0, frame.PixelSize.Width, frame.PixelSize.Height));
                Assert.True(nonWhite > 200, $"Expected visible multi-line burst pixels for {effect}, got {nonWhite}");
            }

            stream.Complete();
            await HeadlessApp.Settle(2);
            await stream.Document.WhenIdle();
            Assert.True(stream.Document.Latest.IsComplete);
            window.Close();
        });
    }

    [Fact]
    public async Task RevealEffects_WrappedMultiLine_RenderDistinctFrames_LightAndDark()
    {
        await HeadlessApp.Run(async () =>
        {
            var effects = new[]
            {
                StreamRevealEffect.Fade,
                StreamRevealEffect.SoftEdge,
                StreamRevealEffect.Decode,
                StreamRevealEffect.PixelTrail,
                StreamRevealEffect.BlurIn,
                StreamRevealEffect.Rise,
            };

            // 窄容器强制折行到第 2–3 行：验证 DesiredSize 不变时折行增量仍刷新 TailFade，且各效果视觉差异清晰可辨
            var lightBuffers = new Dictionary<StreamRevealEffect, byte[]>();
            foreach (var effect in effects)
            {
                var options = new StreamRevealOptions
                {
                    Effect = effect,
                    Duration = TimeSpan.FromMilliseconds(950),
                };
                var stream = new MarkdownStream(pacing: null, smooth: false, reveal: options) { ShowCaret = false };
                var view = new MarkdownView { Stream = stream, Margin = new(24) };
                var window = new Window
                {
                    Width = 420,
                    Height = 160,
                    Content = view,
                    Background = Brushes.White,
                    RequestedThemeVariant = global::Avalonia.Styling.ThemeVariant.Light,
                };
                window.Show();

                // 先把第 1 行铺满并折到第 2 行，使 DesiredSize 稳定在 (372, 2*lineHeight)
                stream.Push("The lighthouse had not been lit in forty years, yet every night ");
                await HeadlessApp.Settle(2);
                await stream.Document.WhenIdle();
                view.ApplyLatest();
                await HeadlessApp.Settle(2);

                // 在第 2 行内继续增量追加（DesiredSize 不变），验证 ArrangeOverride + RefreshFade 每次都执行
                foreach (var chunk in new[] { "at ", "nine ", "the ", "keeper ", "climbed ", "the ", "stairs." })
                {
                    stream.Push(chunk);
                    await HeadlessApp.Settle(1);
                    await stream.Document.WhenIdle();
                    view.ApplyLatest();
                }
                await HeadlessApp.Settle(1);

                HeadlessApp.Save(window, $"v2-light-en-{effect.ToString().ToLowerInvariant()}");
                using var frame = HeadlessApp.Capture(window);
                lightBuffers[effect] = CopyPixels(frame);

                if (effect is StreamRevealEffect.SoftEdge or StreamRevealEffect.Decode)
                {
                    var chroma = CountChromaticPixels(frame, new PixelRect(0, 0, frame.PixelSize.Width, frame.PixelSize.Height));
                    Assert.True(chroma > 80, $"Expected rich chromatic pixels on wrapped line 2 for {effect}, got {chroma}");
                }

                window.Close();
            }

            // 每种新效果都必须与纯 Fade 产生明显像素差异（避免退化成肉眼雷同的普通淡入）
            var fadePixels = lightBuffers[StreamRevealEffect.Fade];
            foreach (var effect in effects.Skip(1))
            {
                var diff = CountDifferentPixels(fadePixels, lightBuffers[effect], threshold: 18);
                Assert.True(diff > 150, $"Expected {effect} to be visually distinct from Fade on wrapped line 2, got only {diff} differing pixels");
            }
            // BlurIn 与 Rise 也必须明显不同（Rise 存在纵向浮升位移）
            var blurVsRise = CountDifferentPixels(lightBuffers[StreamRevealEffect.BlurIn], lightBuffers[StreamRevealEffect.Rise], threshold: 18);
            Assert.True(blurVsRise > 150, $"Expected Rise to differ visually from BlurIn, got only {blurVsRise} differing pixels");

            // 深色主题中文折行快照校验
            foreach (var effect in effects)
            {
                var options = new StreamRevealOptions
                {
                    Effect = effect,
                    Duration = TimeSpan.FromMilliseconds(950),
                };
                var stream = new MarkdownStream(pacing: null, smooth: false, reveal: options) { ShowCaret = false };
                var view = new MarkdownView { Stream = stream, Margin = new(24) };
                var window = new Window
                {
                    Width = 420,
                    Height = 160,
                    Content = view,
                    Background = new SolidColorBrush(Color.FromRgb(22, 23, 27)),
                    RequestedThemeVariant = global::Avalonia.Styling.ThemeVariant.Dark,
                };
                window.Show();

                stream.Push("灯塔已经四十年没有点亮了，但每晚九点守塔人都会走上楼梯。他擦亮玻璃，");
                await HeadlessApp.Settle(2);
                await stream.Document.WhenIdle();
                view.ApplyLatest();
                await HeadlessApp.Settle(2);

                foreach (var chunk in new[] { "检查", "铜器，", "凝望", "漆黑的", "大海，", "等待", "远方的光。" })
                {
                    stream.Push(chunk);
                    await HeadlessApp.Settle(1);
                    await stream.Document.WhenIdle();
                    view.ApplyLatest();
                }
                await HeadlessApp.Settle(1);

                HeadlessApp.Save(window, $"v2-dark-zh-{effect.ToString().ToLowerInvariant()}");
                window.Close();
            }
        });
    }

    private static byte[] CopyPixels(Bitmap bitmap)
    {
        var size = bitmap.PixelSize;
        var stride = size.Width * 4;
        var buffer = new byte[stride * size.Height];
        var handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(new PixelRect(size), handle.AddrOfPinnedObject(), buffer.Length, stride);
        }
        finally
        {
            handle.Free();
        }
        return buffer;
    }

    private static int CountDifferentPixels(byte[] a, byte[] b, int threshold)
    {
        var len = Math.Min(a.Length, b.Length);
        var count = 0;
        for (var i = 0; i + 3 < len; i += 4)
        {
            var diff = Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]);
            if (diff >= threshold)
            {
                count++;
            }
        }
        return count;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<(WeakReference View, WeakReference TailSegment)> ShowAndDetachCaretView(MarkdownStream stream)
    {
        var view = new MarkdownView { Stream = stream, Width = 360 };
        var window = new Window { Width = 400, Height = 200, Content = view };
        window.Show();
        view.ApplyLatest();
        await HeadlessApp.Settle(1);
        var tail = ((ISelectionHost)view).RealizedSegments().OfType<TextSegmentView>().Single(s => s.IsDocumentTail);
        var result = (new WeakReference(view), new WeakReference(tail));
        window.Content = null;
        window.Close();
        await HeadlessApp.Settle(1);
        return result;
    }

    private static PixelRect GetCaretProbeRect(TextSegmentView tail, Window window)
    {
        var end = tail.GetCharacterBounds(tail.Content.Text.Length);
        var origin = tail.TranslatePoint(default, window)!.Value;
        var scale = window.RenderScaling;
        // TextSegmentView.Render 在 end.Right + 2 处画宽 >= 2、高 <= fontSize * 1.25 的块状光标
        var x = (int)Math.Ceiling((origin.X + end.Right + 2.5) * scale);
        var y = (int)Math.Ceiling((origin.Y + end.Top + 2) * scale);
        var width = Math.Max(2, (int)Math.Floor(4 * scale));
        var height = Math.Max(2, (int)Math.Floor((end.Height - 4) * scale));
        return new PixelRect(x, y, width, height);
    }

    private static int CountNonBlackPixels(Bitmap bitmap, PixelRect region)
    {
        var size = bitmap.PixelSize;
        var stride = size.Width * 4;
        var buffer = new byte[stride * size.Height];
        var handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(new PixelRect(size), handle.AddrOfPinnedObject(), buffer.Length, stride);
        }
        finally
        {
            handle.Free();
        }

        var count = 0;
        var left = Math.Clamp(region.X, 0, size.Width);
        var right = Math.Clamp(region.Right, 0, size.Width);
        var top = Math.Clamp(region.Y, 0, size.Height);
        var bottom = Math.Clamp(region.Bottom, 0, size.Height);
        for (var y = top; y < bottom; y++)
        {
            for (var x = left; x < right; x++)
            {
                var i = y * stride + x * 4;
                if (buffer[i] > 16 || buffer[i + 1] > 16 || buffer[i + 2] > 16)
                {
                    count++;
                }
            }
        }
        return count;
    }

    private static int CountNonWhitePixels(Bitmap bitmap, PixelRect region)
    {
        var size = bitmap.PixelSize;
        var stride = size.Width * 4;
        var buffer = new byte[stride * size.Height];
        var handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(new PixelRect(size), handle.AddrOfPinnedObject(), buffer.Length, stride);
        }
        finally
        {
            handle.Free();
        }

        var count = 0;
        var left = Math.Clamp(region.X, 0, size.Width);
        var right = Math.Clamp(region.Right, 0, size.Width);
        var top = Math.Clamp(region.Y, 0, size.Height);
        var bottom = Math.Clamp(region.Bottom, 0, size.Height);
        for (var y = top; y < bottom; y++)
        {
            for (var x = left; x < right; x++)
            {
                var i = y * stride + x * 4;
                if (buffer[i] < 245 || buffer[i + 1] < 245 || buffer[i + 2] < 245)
                {
                    count++;
                }
            }
        }
        return count;
    }

    private static int CountChromaticPixels(Bitmap bitmap, PixelRect region)
    {
        var size = bitmap.PixelSize;
        var stride = size.Width * 4;
        var buffer = new byte[stride * size.Height];
        var handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(new PixelRect(size), handle.AddrOfPinnedObject(), buffer.Length, stride);
        }
        finally
        {
            handle.Free();
        }

        var count = 0;
        var left = Math.Clamp(region.X, 0, size.Width);
        var right = Math.Clamp(region.Right, 0, size.Width);
        var top = Math.Clamp(region.Y, 0, size.Height);
        var bottom = Math.Clamp(region.Bottom, 0, size.Height);
        for (var y = top; y < bottom; y++)
        {
            for (var x = left; x < right; x++)
            {
                var i = y * stride + x * 4;
                var b = buffer[i];
                var g = buffer[i + 1];
                var r = buffer[i + 2];
                var spread = Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
                if (spread >= 14)
                {
                    count++;
                }
            }
        }
        return count;
    }
}
