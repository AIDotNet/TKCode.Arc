using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;

namespace StreamMark.Avalonia.Rendering;

/// <summary>
/// 文档末尾片段的逐字/逐批入场渲染，在渲染线程上完成：界面线程只在排版变化时计算一次「哪些字形、各批何时出现」，
/// 交给合成层的自定义视觉；之后每帧的透明度、渐色、解码闪烁、像素粒子、模糊与位移变化全部由渲染线程绘制，界面线程不做任何工作。
/// </summary>
/// <remarks>
/// 入场中的文字总是文本末尾的一段。所在的行视觉只绘制起点左侧（矩形裁剪），右侧由本层按当前 <see cref="StreamRevealOptions"/>
/// 绘制同一批字形，两者在同一个合成批次中提交，因此没有闪烁。本层只处理普通字形与矩形：含装饰线（链接下划线）、RTL
/// 或内嵌对象（公式、图片、复选框）的部分不参与入场动画，直接显示。全部结束后再恢复行视觉的完整绘制。
/// </remarks>
internal sealed class TailFade(TextSegmentView owner)
{
    // 高 TPS（如 300 TPS / 120Hz）下把同一时间窗内的批次合并成少量桶，限制每帧离屏层数量
    private const int MaxFadeBuckets = 8;
    private const int MaxEffectBuckets = 12;
    private const string DecodeAlphabet = "abcdefhkmnrstvwxz0123456789*#+~:/";

    private readonly List<(long FromEnd, int Length, TimeSpan Time)> _batches = [];
    private readonly List<(long FromEnd, int Length, TimeSpan Time)> _merged = [];
    private readonly List<FadeRun> _runs = [];
    private readonly List<FadePiece> _pieces = [];
    private readonly List<CharSlot> _charSlots = [];
    private readonly List<SegmentLineVisual> _clipped = [];
    private readonly List<SegmentLineVisual> _nextClipped = [];
    private DecodeGlyphPool? _decodePool;
    private GlyphTypeface? _decodeTypeface;
    private double _decodeEmSize;
    private CompositionCustomVisual? _visual;
    private bool _hasFrame;
    private DispatcherTimer? _settleTimer;
    private TimeSpan _settleDeadline;

    /// <summary>按当前排版与显示记录更新末尾入场效果（排版、末尾状态或效果配置变化后调用）。</summary>
    public void Update(SegmentLayout? layout, IReadOnlyList<SegmentLineVisual> lines, StreamingState? state, string text, double fontSize, Size bounds)
    {
        var textLength = text.Length;
        if (layout is null || state is null || !owner.IsDocumentTail || textLength == 0)
        {
            Clear();
            return;
        }
        var reveal = state.Reveal;
        var duration = reveal.EffectiveDuration;
        if (reveal.Effect == StreamRevealEffect.None || duration <= TimeSpan.Zero)
        {
            Clear();
            return;
        }
        var now = StreamClock.Now;
        state.GetFadingBatches(now, _batches);
        if (_batches.Count == 0 || EnsureVisual(bounds, fontSize) is not { } visual)
        {
            Clear();
            return;
        }

        var maxBuckets = reveal.Effect is StreamRevealEffect.BlurIn or StreamRevealEffect.Rise
            ? MaxEffectBuckets
            : MaxFadeBuckets;
        CoalesceBatches(_batches, duration, maxBuckets, _merged);
        var fadeStart = (int)Math.Clamp(textLength - _merged[0].FromEnd, 0, textLength);
        fadeStart = SkipUnfadeable(layout, fadeStart, textLength);
        if (fadeStart >= textLength)
        {
            Clear();
            return;
        }

        var newest = _batches[^1].Time;
        var isDecode = reveal.Effect == StreamRevealEffect.Decode;

        // 收集入场范围内各行的已整形字形 run
        var firstLine = layout.LineIndexOf(fadeStart);
        _runs.Clear();
        GlyphTypeface? decodeTypeface = null;
        double decodeEmSize = fontSize;
        for (var i = firstLine; i < layout.LineCount; i++)
        {
            if (layout.IsEmptyLine(i))
            {
                continue;
            }
            var line = layout.LineAt(i);
            var position = line.FirstTextSourceIndex;
            var x = line.Start;
            foreach (var run in line.TextRuns)
            {
                var end = position + run.Length;
                if (run is ShapedTextRun shaped && end > fadeStart && shaped.Properties.ForegroundBrush is { } foreground)
                {
                    var origin = new Point(x, layout.LineTop(i) + BaselineOffset(line, shaped));
                    if (shaped.GlyphRun.TryCreateImmutableGlyphRunReference() is { } reference)
                    {
                        var glyphBounds = shaped.GlyphRun.Bounds;
                        var immFg = foreground.ToImmutable();
                        var immBg = shaped.Properties.BackgroundBrush?.ToImmutable();
                        var fgColor = TrySolidColor(immFg);
                        _runs.Add(new FadeRun(reference, immFg, fgColor, immBg, glyphBounds,
                            origin, i, glyphBounds.Translate(origin)));
                        if (isDecode && decodeTypeface is null && shaped.GlyphRun.GlyphTypeface.CharacterToGlyphMap.ContainsGlyph('a'))
                        {
                            decodeTypeface = shaped.GlyphRun.GlyphTypeface;
                            decodeEmSize = shaped.GlyphRun.FontRenderingEmSize;
                        }
                    }
                }
                if (run is DrawableTextRun drawable)
                {
                    x += drawable.Size.Width;
                }
                position = end;
            }
        }

        if (_runs.Count == 0)
        {
            Clear();
            return;
        }

        // 逐字类效果（SoftEdge / Decode / PixelTrail）只对末尾窗口（7–18 字符）建字符槽，
        // 窗口之前（如 300 TPS 突发）的已入场字符归并到少量 _pieces 做普通渐显，避免 O(N) 字符槽爆炸
        _pieces.Clear();
        _charSlots.Clear();
        DecodeGlyphPool? decodePool = null;
        var charWindow = reveal.Effect switch
        {
            StreamRevealEffect.SoftEdge => Math.Max(1, reveal.SoftEdgeChars),
            StreamRevealEffect.Decode => Math.Max(1, reveal.DecodeTailChars),
            StreamRevealEffect.PixelTrail => Math.Max(1, reveal.PixelTrailChars),
            _ => 0,
        };

        var piecesEnd = textLength;
        if (charWindow > 0)
        {
            var charWindowStart = FindCharWindowStart(text, fadeStart, textLength, charWindow);
            piecesEnd = charWindowStart;
            BuildCharSlots(layout, text, charWindowStart, textLength, fontSize, _batches, _runs);
            if (isDecode)
            {
                decodeTypeface ??= Typeface.Default.GlyphTypeface;
                decodePool = AcquireDecodePool(decodeTypeface, decodeEmSize);
            }
        }

        if (piecesEnd > fadeStart)
        {
            BuildPieces(layout, fadeStart, piecesEnd, textLength, _merged);
        }

        if (_pieces.Count == 0 && _charSlots.Count == 0)
        {
            DisposeRuns(_runs);
            decodePool?.Release();
            _runs.Clear();
            Clear();
            return;
        }

        // 每行最右侧的片段或字符槽向右放宽裁剪区，容纳斜体与字形右侧溢出；
        // 注意当同一行既有 _pieces 又有 _charSlots 时，只放宽该行真正的最后一个元素，避免双绘重叠
        ExtendLineTrailingClips(_pieces, _charSlots, fontSize);

        // 行视觉：入场起点所在行只画起点左侧，之后的行全部交给本层
        _nextClipped.Clear();
        for (var i = firstLine; i < layout.LineCount && i < lines.Count; i++)
        {
            if (layout.IsEmptyLine(i))
            {
                continue;
            }
            var line = layout.LineAt(i);
            lines[i].ClipRight = i == firstLine ? line.GetDistanceFromCharacterHit(new CharacterHit(fadeStart)) : line.Start;
            _nextClipped.Add(lines[i]);
        }
        foreach (var line in _clipped)
        {
            if (!_nextClipped.Contains(line))
            {
                line.ClipRight = null;
            }
        }
        _clipped.Clear();
        _clipped.AddRange(_nextClipped);

        var area = ComputeDirtyArea(_pieces, _charSlots, reveal, fontSize);
        visual.SendHandlerMessage(new FadeFrame(
            _runs.ToArray(),
            _pieces.Count > 0 ? _pieces.ToArray() : [],
            _charSlots.Count > 0 ? _charSlots.ToArray() : [],
            decodePool,
            newest,
            duration,
            area,
            fontSize,
            reveal));
        _runs.Clear();
        _pieces.Clear();
        _charSlots.Clear();
        _hasFrame = true;
        ScheduleSettle(newest + duration, now);
    }

    private void BuildPieces(SegmentLayout layout, int fadeStart, int piecesEnd, int textLength,
        List<(long FromEnd, int Length, TimeSpan Time)> merged)
    {
        foreach (var (fromEnd, length, time) in merged)
        {
            var start = (int)Math.Clamp(textLength - fromEnd, 0, textLength);
            var end = Math.Min(piecesEnd, start + length);
            start = Math.Max(start, fadeStart);
            if (end <= start)
            {
                continue;
            }
            foreach (var rect in layout.HitTestTextRange(start, end - start))
            {
                var line = layout.LineIndexAtY(rect.Center.Y);
                // 竖直方向放宽到整行上下（只绘制同一行的字形，不会画到相邻行）
                _pieces.Add(new FadePiece(new Rect(rect.X, rect.Y - rect.Height, rect.Width, rect.Height * 3), time, line));
            }
        }
    }

    private static int FindCharWindowStart(string text, int fadeStart, int textLength, int windowChars)
    {
        var rawStart = textLength - windowChars;
        if (rawStart <= fadeStart)
        {
            return fadeStart;
        }
        // 对齐到字素簇起点，避免把代理对或组合字符切在窗口边界
        var span = text.AsSpan();
        var pos = fadeStart;
        while (pos < rawStart)
        {
            var step = NextGraphemeLength(span, pos, textLength);
            if (pos + step > rawStart)
            {
                break;
            }
            pos += step;
        }
        return pos;
    }

    private void BuildCharSlots(SegmentLayout layout, string text, int windowStart, int textLength, double fontSize,
        List<(long FromEnd, int Length, TimeSpan Time)> batches, List<FadeRun> runs)
    {
        // 直接按行顺扫并用 GetDistanceFromCharacterHit 计算相邻字素坐标，避免逐字 HitTestTextRange 的 List 分配与二分查找
        var span = text.AsSpan();
        var batchIdx = 0;
        var pos = windowStart;
        var lineIndex = layout.LineIndexOf(pos);
        var defaultColor = FindDefaultColor(runs);

        while (pos < textLength && lineIndex < layout.LineCount)
        {
            if (layout.IsEmptyLine(lineIndex))
            {
                lineIndex++;
                continue;
            }
            var line = layout.LineAt(lineIndex);
            var lineStart = line.FirstTextSourceIndex;
            var lineEnd = Math.Min(textLength, lineStart + line.Length);
            if (pos >= lineEnd)
            {
                lineIndex++;
                continue;
            }

            var lineTop = layout.LineTop(lineIndex);
            var lineHeight = line.Height;
            var baselineY = lineTop + line.Baseline;
            var prevX = line.GetDistanceFromCharacterHit(new CharacterHit(pos));

            while (pos < lineEnd)
            {
                var gLen = NextGraphemeLength(span, pos, lineEnd);
                var nextPos = pos + gLen;
                // 用 CharacterHit(pos, gLen) 取该字素右缘，保证软换行末字与行末标点也能精确拿到右边界
                var nextX = line.GetDistanceFromCharacterHit(new CharacterHit(pos, gLen));

                // 定位包含 pos 的原始批次时间
                var time = batches[^1].Time;
                while (batchIdx < batches.Count)
                {
                    var bStart = (int)Math.Clamp(textLength - batches[batchIdx].FromEnd, 0, textLength);
                    var bEnd = Math.Min(textLength, bStart + batches[batchIdx].Length);
                    if (pos < bEnd)
                    {
                        time = batches[batchIdx].Time;
                        break;
                    }
                    batchIdx++;
                }

                var isWhitespace = true;
                for (var k = 0; k < gLen; k++)
                {
                    if (!char.IsWhiteSpace(span[pos + k]))
                    {
                        isWhitespace = false;
                        break;
                    }
                }

                var x0 = Math.Min(prevX, nextX);
                var width = Math.Abs(nextX - prevX);
                if (width > 0 || !isWhitespace)
                {
                    var cell = new Rect(x0, lineTop, width, lineHeight);
                    var clip = new Rect(x0, lineTop - lineHeight, width, lineHeight * 3);
                    var baseColor = ResolveSlotColor(runs, lineIndex, cell, defaultColor);
                    var isLightInk = RelativeLuminance(baseColor) >= 0.5;
                    _charSlots.Add(new CharSlot(cell, clip, time, lineIndex, pos, textLength - pos, baselineY, isWhitespace, baseColor, isLightInk));
                }

                prevX = nextX;
                pos = nextPos;
            }
            lineIndex++;
        }
    }

    private static void ExtendLineTrailingClips(List<FadePiece> pieces, List<CharSlot> charSlots, double fontSize)
    {
        var pad = fontSize * 2;
        var firstSlotLine = charSlots.Count > 0 ? charSlots[0].Line : int.MaxValue;

        for (var i = 0; i < pieces.Count; i++)
        {
            var line = pieces[i].Line;
            var isLastPieceOnLine = i == pieces.Count - 1 || pieces[i + 1].Line != line;
            // 若该行后面紧接同一行的字符槽，不能把 piece 裁剪框向右扩，否则会与首个字符槽重叠双绘
            if (isLastPieceOnLine && line < firstSlotLine)
            {
                pieces[i] = pieces[i] with { Clip = pieces[i].Clip.WithWidth(pieces[i].Clip.Width + pad) };
            }
        }

        for (var i = 0; i < charSlots.Count; i++)
        {
            if (i == charSlots.Count - 1 || charSlots[i + 1].Line != charSlots[i].Line)
            {
                var slot = charSlots[i];
                charSlots[i] = slot with { Clip = slot.Clip.WithWidth(slot.Clip.Width + pad) };
            }
        }
    }

    private static int NextGraphemeLength(ReadOnlySpan<char> span, int pos, int limit)
    {
        var ch = span[pos];
        if (ch < 0x80 && (pos + 1 >= limit || span[pos + 1] < 0x300 && !(ch == '\r' && span[pos + 1] == '\n')))
        {
            return 1;
        }
        var len = StringInfo.GetNextTextElementLength(span.Slice(pos, limit - pos));
        return len > 0 ? Math.Min(len, limit - pos) : 1;
    }

    private static Color FindDefaultColor(List<FadeRun> runs)
    {
        for (var i = 0; i < runs.Count; i++)
        {
            if (runs[i].ForegroundColor is { } color)
            {
                return color;
            }
        }
        return Colors.Gray;
    }

    private static Color ResolveSlotColor(List<FadeRun> runs, int line, Rect cell, Color fallback)
    {
        var centerX = cell.X + cell.Width * 0.5;
        for (var i = 0; i < runs.Count; i++)
        {
            var run = runs[i];
            if (run.Line == line && run.ForegroundColor is { } color && centerX >= run.Bounds.Left - 0.5 && centerX <= run.Bounds.Right + 0.5)
            {
                return color;
            }
        }
        for (var i = 0; i < runs.Count; i++)
        {
            var run = runs[i];
            if (run.Line == line && run.ForegroundColor is { } color)
            {
                return color;
            }
        }
        return fallback;
    }

    private DecodeGlyphPool? AcquireDecodePool(GlyphTypeface? typeface, double emSize)
    {
        if (typeface is null || emSize <= 0)
        {
            return null;
        }
        if (_decodePool is null || !ReferenceEquals(_decodeTypeface, typeface) || Math.Abs(_decodeEmSize - emSize) > 0.05)
        {
            ReleaseDecodePool();
            _decodeTypeface = typeface;
            _decodeEmSize = emSize;
            var map = typeface.CharacterToGlyphMap;
            var entries = new List<DecodeGlyphEntry>(DecodeAlphabet.Length);
            for (var i = 0; i < DecodeAlphabet.Length; i++)
            {
                var ch = DecodeAlphabet[i];
                if (!map.TryGetGlyph(ch, out var glyphId) || glyphId == 0)
                {
                    continue;
                }
                using var run = new GlyphRun(typeface, emSize, new[] { ch }, new[] { glyphId }, baselineOrigin: new Point(0, 0));
                if (run.TryCreateImmutableGlyphRunReference() is { } reference)
                {
                    var width = run.Bounds.Width;
                    if (width <= 0)
                    {
                        width = emSize * 0.55;
                    }
                    entries.Add(new DecodeGlyphEntry(reference, width));
                }
            }
            if (entries.Count > 0)
            {
                _decodePool = new DecodeGlyphPool(entries.ToArray());
            }
        }
        return _decodePool?.AddRef();
    }

    private void ReleaseDecodePool()
    {
        _decodePool?.Release();
        _decodePool = null;
        _decodeTypeface = null;
        _decodeEmSize = 0;
    }

    private static void DisposeRuns(List<FadeRun> runs)
    {
        foreach (var run in runs)
        {
            run.Reference.Dispose();
        }
    }

    private static Rect ComputeDirtyArea(List<FadePiece> pieces, List<CharSlot> charSlots, StreamRevealOptions reveal, double fontSize)
    {
        Rect area = default;
        var hasArea = false;
        foreach (var piece in pieces)
        {
            area = hasArea ? area.Union(piece.Clip) : piece.Clip;
            hasArea = true;
        }
        foreach (var slot in charSlots)
        {
            area = hasArea ? area.Union(slot.Clip) : slot.Clip;
            hasArea = true;
        }
        if (!hasArea)
        {
            return default;
        }
        var padX = 2.0;
        var padTop = 2.0;
        var padBottom = 2.0;
        switch (reveal.Effect)
        {
            case StreamRevealEffect.BlurIn:
            {
                var blurPad = Math.Ceiling(Math.Clamp(reveal.BlurRadius, 0, 8) * 3.5) + 4;
                padX = blurPad;
                padTop = blurPad;
                padBottom = blurPad;
                break;
            }
            case StreamRevealEffect.Rise:
            {
                var blurPad = Math.Ceiling(Math.Clamp(reveal.BlurRadius, 0, 8) * 3.5) + 4;
                var risePad = Math.Ceiling(Math.Clamp(reveal.RiseDistance, 0, 24)) + 2;
                padX = blurPad;
                padTop = blurPad;
                padBottom = blurPad + risePad;
                break;
            }
            case StreamRevealEffect.PixelTrail:
            {
                var particlePad = Math.Ceiling(Math.Max(fontSize * 1.6, 24) + Math.Clamp(reveal.PixelSize, 1, 12) * 2);
                padX = Math.Ceiling(Math.Max(10, reveal.PixelSize * 3.5));
                padTop = particlePad;
                padBottom = Math.Ceiling(Math.Max(6, reveal.PixelSize * 2));
                break;
            }
        }
        return new Rect(area.X - padX, area.Y - padTop, area.Width + padX * 2, area.Height + padTop + padBottom);
    }

    private static void CoalesceBatches(List<(long FromEnd, int Length, TimeSpan Time)> source, TimeSpan fadeDuration, int maxBuckets,
        List<(long FromEnd, int Length, TimeSpan Time)> output)
    {
        output.Clear();
        if (source.Count <= maxBuckets)
        {
            output.AddRange(source);
            return;
        }
        var bucketTicks = Math.Max(TimeSpan.FromMilliseconds(24).Ticks, fadeDuration.Ticks / maxBuckets);
        var current = source[0];
        for (var i = 1; i < source.Count; i++)
        {
            var next = source[i];
            // 仅合并紧邻且时间差在同一个桶内的批次，保持各行裁剪区间连续且每帧 SaveLayer 数量受控
            if (current.FromEnd - current.Length == next.FromEnd && (next.Time - current.Time).Ticks < bucketTicks)
            {
                current = (current.FromEnd, current.Length + next.Length, next.Time);
            }
            else
            {
                output.Add(current);
                current = next;
            }
        }
        output.Add(current);
    }

    /// <summary>结束渐显：行视觉恢复完整绘制，渐显层清空。</summary>
    public void Clear()
    {
        _settleDeadline = default;
        _settleTimer?.Stop();
        foreach (var line in _clipped)
        {
            line.ClipRight = null;
        }
        _clipped.Clear();
        if (_hasFrame)
        {
            _visual?.SendHandlerMessage(FadeHandler.ClearMessage);
            _hasFrame = false;
        }
    }

    /// <summary>离开可视树：合成视觉随之失效，下次挂载时重建。</summary>
    public void Detach()
    {
        Clear();
        ReleaseDecodePool();
        if (_visual is not null)
        {
            ElementComposition.SetElementChildVisual(owner, null);
            _visual = null;
        }
    }

    private CompositionCustomVisual? EnsureVisual(Size bounds, double fontSize)
    {
        if (_visual is null)
        {
            if (ElementComposition.GetElementVisual(owner)?.Compositor is not { } compositor)
            {
                return null;
            }
            _visual = compositor.CreateCustomVisual(new FadeHandler());
            ElementComposition.SetElementChildVisual(owner, _visual);
        }
        // 光标、字形溢出、模糊光晕与微升位移可能略超出片段原边界
        _visual.Size = new Vector(bounds.Width + fontSize * 4, bounds.Height + fontSize * 2);
        return _visual;
    }

    // 渐显起点之后若有不能由渐显层绘制的内容（内嵌对象、带装饰线的文字），起点移到其后
    private static int SkipUnfadeable(SegmentLayout layout, int fadeStart, int textLength)
    {
        for (var i = layout.LineIndexOf(fadeStart); i < layout.LineCount; i++)
        {
            if (layout.IsEmptyLine(i))
            {
                continue;
            }
            var line = layout.LineAt(i);
            var position = line.FirstTextSourceIndex;
            foreach (var run in line.TextRuns)
            {
                var end = position + run.Length;
                if (end > fadeStart && !Fadeable(run))
                {
                    fadeStart = Math.Min(textLength, end);
                }
                position = end;
            }
        }
        return fadeStart;
    }

    private static bool Fadeable(TextRun run) => run switch
    {
        ShapedTextRun shaped => shaped.Properties.TextDecorations is not { Count: > 0 } && (shaped.BidiLevel & 1) == 0,
        DrawableTextRun drawable => drawable.Size.Width <= 0,
        _ => true,
    };

    // 与 TextLine 绘制各段时的基线偏移一致
    private static double BaselineOffset(TextLine line, DrawableTextRun run)
    {
        var baseline = run.Baseline;
        var offset = -baseline;
        switch (run.Properties?.BaselineAlignment ?? BaselineAlignment.Baseline)
        {
            case BaselineAlignment.Top:
            case BaselineAlignment.TextTop:
                offset += line.Height - line.Extent + run.Size.Height / 2;
                break;
            case BaselineAlignment.Center:
                offset += line.Height / 2 + baseline - run.Size.Height / 2;
                break;
            case BaselineAlignment.Subscript:
            case BaselineAlignment.Bottom:
            case BaselineAlignment.TextBottom:
                offset += line.Height - run.Size.Height + baseline;
                break;
            case BaselineAlignment.Superscript:
                offset += baseline;
                break;
            default:
                offset += line.Baseline;
                break;
        }
        return offset;
    }

    private static Color? TrySolidColor(IImmutableBrush brush)
    {
        if (brush is ISolidColorBrush solid)
        {
            var alpha = (byte)Math.Clamp(Math.Round(solid.Color.A * solid.Opacity), 0, 255);
            return Color.FromArgb(alpha, solid.Color.R, solid.Color.G, solid.Color.B);
        }
        return null;
    }

    private static double RelativeLuminance(Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;

    private void ScheduleSettle(TimeSpan deadline, TimeSpan now)
    {
        _settleDeadline = deadline;
        // 定时器已在跑时只推后截止时间，避免 300 TPS / 120Hz 流式期间每帧 Stop/Start 重注册系统定时器
        if (_settleTimer is { IsEnabled: true })
        {
            return;
        }
        var delay = deadline - now;
        var interval = delay < TimeSpan.Zero ? TimeSpan.FromMilliseconds(16) : delay + TimeSpan.FromMilliseconds(16);
        if (_settleTimer is null)
        {
            _settleTimer = new DispatcherTimer(interval, DispatcherPriority.Normal, (_, _) =>
            {
                var remaining = _settleDeadline - StreamClock.Now;
                if (remaining > TimeSpan.FromMilliseconds(4))
                {
                    _settleTimer!.Interval = remaining + TimeSpan.FromMilliseconds(16);
                    return;
                }
                _settleTimer?.Stop();
                owner.RefreshFade();
            });
            _settleTimer.Start();
            return;
        }
        _settleTimer.Interval = interval;
        _settleTimer.Start();
    }

    private readonly record struct DecodeGlyphEntry(IImmutableGlyphRunReference Reference, double Width);

    /// <summary>
    /// 跨 UI 线程缓存与渲染线程 <see cref="FadeFrame"/> 共享的解码占位字形池，
    /// 稳态流式期间只做原子引用计数增减，避免每帧重复创建/释放 33 个不可变字形句柄。
    /// </summary>
    private sealed class DecodeGlyphPool(DecodeGlyphEntry[] entries)
    {
        private int _refCount = 1;

        public DecodeGlyphEntry[] Entries { get; } = entries;

        public DecodeGlyphPool AddRef()
        {
            Interlocked.Increment(ref _refCount);
            return this;
        }

        public void Release()
        {
            if (Interlocked.Decrement(ref _refCount) == 0)
            {
                foreach (var entry in Entries)
                {
                    entry.Reference.Dispose();
                }
            }
        }
    }

    private sealed record FadeRun(IImmutableGlyphRunReference Reference, IImmutableBrush Foreground, Color? ForegroundColor, IImmutableBrush? Background, Rect GlyphBounds,
        Point Origin, int Line, Rect Bounds);

    private readonly record struct FadePiece(Rect Clip, TimeSpan Time, int Line);

    private readonly record struct CharSlot(Rect Cell, Rect Clip, TimeSpan Time, int Line, int CharIndex, int FromEnd, double BaselineY,
        bool IsWhitespace, Color BaseColor, bool IsLightInk);

    private sealed record FadeFrame(
        FadeRun[] Runs,
        FadePiece[] Pieces,
        CharSlot[] CharSlots,
        DecodeGlyphPool? DecodePool,
        TimeSpan Newest,
        TimeSpan Duration,
        Rect Area,
        double FontSize,
        StreamRevealOptions Reveal) : IDisposable
    {
        public void Dispose()
        {
            foreach (var run in Runs)
            {
                run.Reference.Dispose();
            }
            DecodePool?.Release();
        }
    }

    /// <summary>渲染线程：按当前效果绘制入场中的字形与粒子，入场期间每帧只重绘这一小块区域。</summary>
    private sealed class FadeHandler : CompositionCustomVisualHandler
    {
        public static readonly object ClearMessage = new();

        // 9 点轻度柔焦核（0.15 <= blur < 0.65）与 13 点双环二维高斯核（blur >= 0.65，覆盖 ±2.15σ 贴合 CSS filter: blur(σ)），权重和均为 1.0
        private static readonly (double Dx, double Dy, double Weight)[] s_gaussianKernel9 =
        [
            (0.0, 0.0, 0.16),
            (1.35, 0.0, 0.105),
            (-1.35, 0.0, 0.105),
            (0.0, 1.35, 0.105),
            (0.0, -1.35, 0.105),
            (0.955, 0.955, 0.105),
            (-0.955, 0.955, 0.105),
            (0.955, -0.955, 0.105),
            (-0.955, -0.955, 0.105),
        ];

        private static readonly (double Dx, double Dy, double Weight)[] s_gaussianKernel13 =
        [
            (0.0, 0.0, 0.10),
            (1.05, 0.0, 0.095),
            (-1.05, 0.0, 0.095),
            (0.0, 1.05, 0.095),
            (0.0, -1.05, 0.095),
            (0.75, 0.75, 0.075),
            (-0.75, 0.75, 0.075),
            (0.75, -0.75, 0.075),
            (-0.75, -0.75, 0.075),
            (2.15, 0.0, 0.055),
            (-2.15, 0.0, 0.055),
            (0.0, 2.15, 0.055),
            (0.0, -2.15, 0.055),
        ];

        private const double MaxBlurRadius = 8.0;

        private FadeFrame? _frame;
        private readonly Dictionary<uint, IImmutableSolidColorBrush> _brushes = [];

        public override void OnMessage(object message)
        {
            var previous = _frame;
            _frame = message as FadeFrame;
            Invalidate();
            previous?.Dispose();
            if (_frame is not null)
            {
                RegisterForNextAnimationFrameUpdate();
            }
        }

        public override void OnAnimationFrameUpdate()
        {
            if (_frame is not { } frame)
            {
                return;
            }
            Invalidate(frame.Area);
            if (StreamClock.Now - frame.Newest < frame.Duration)
            {
                RegisterForNextAnimationFrameUpdate();
            }
        }

        public override void OnRender(ImmediateDrawingContext context)
        {
            if (_frame is not { } frame)
            {
                return;
            }
            var now = StreamClock.Now;
            switch (frame.Reveal.Effect)
            {
                case StreamRevealEffect.SoftEdge:
                    RenderSoftEdge(context, frame, now);
                    break;
                case StreamRevealEffect.Decode:
                    RenderDecode(context, frame, now);
                    break;
                case StreamRevealEffect.PixelTrail:
                    RenderPixelTrail(context, frame, now);
                    break;
                case StreamRevealEffect.BlurIn:
                    RenderBlurOrRise(context, frame, now, applyRise: false);
                    break;
                case StreamRevealEffect.Rise:
                    RenderBlurOrRise(context, frame, now, applyRise: true);
                    break;
                default:
                    RenderFade(context, frame, now);
                    break;
            }
        }

        private void RenderFade(ImmediateDrawingContext context, FadeFrame frame, TimeSpan now, bool easedCurve = false)
        {
            var duration = frame.Duration.TotalMilliseconds;
            foreach (var piece in frame.Pieces)
            {
                var linear = duration <= 0 ? 1 : Math.Clamp((now - piece.Time).TotalMilliseconds / duration, 0, 1);
                var opacity = easedCurve ? EaseOutCubic(linear) : linear;
                if (opacity <= 0.004)
                {
                    continue;
                }
                DrawClippedRuns(context, frame.Runs, piece.Line, piece.Clip, opacity, tintWeight: 0, tintHue: null);
            }
        }

        private void RenderBlurOrRise(ImmediateDrawingContext context, FadeFrame frame, TimeSpan now, bool applyRise)
        {
            var duration = frame.Duration.TotalMilliseconds;
            var maxBlur = Math.Clamp(frame.Reveal.BlurRadius, 0, MaxBlurRadius);
            var maxRise = applyRise ? Math.Clamp(frame.Reveal.RiseDistance, 0, 24) : 0;

            foreach (var piece in frame.Pieces)
            {
                var linear = duration <= 0 ? 1 : Math.Clamp((now - piece.Time).TotalMilliseconds / duration, 0, 1);
                var opacity = EaseOutQuad(linear);
                if (opacity <= 0.004)
                {
                    continue;
                }
                // 使用舒缓衰减曲线，让柔焦和微升在前半程清晰可见而非在首 100ms 内瞬间消失
                var remain = 1.0 - linear;
                var blur = (applyRise ? maxBlur * 0.72 : maxBlur) * Math.Pow(remain, 1.35);
                var dy = maxRise * Math.Pow(remain, 1.8);
                if (dy > 0.05)
                {
                    using (context.PushPreTransform(Matrix.CreateTranslation(0, dy)))
                    {
                        DrawClippedRunsBlurred(context, frame.Runs, piece.Line, piece.Clip, opacity, blur);
                    }
                }
                else
                {
                    DrawClippedRunsBlurred(context, frame.Runs, piece.Line, piece.Clip, opacity, blur);
                }
            }
        }

        private void RenderSoftEdge(ImmediateDrawingContext context, FadeFrame frame, TimeSpan now)
        {
            if (frame.Pieces.Length > 0)
            {
                RenderFade(context, frame, now, easedCurve: true);
            }
            var duration = frame.Duration.TotalMilliseconds;
            var edgeChars = Math.Max(1, frame.Reveal.SoftEdgeChars);
            var tintStrength = Math.Clamp(frame.Reveal.SoftEdgeTint, 0, 1);
            var hueSpan = frame.Reveal.SoftEdgeHueSpan;
            var baseHue = frame.Reveal.SoftEdgeBaseHue;

            foreach (var slot in frame.CharSlots)
            {
                var linear = duration <= 0 ? 1 : Math.Clamp((now - slot.Time).TotalMilliseconds / duration, 0, 1);
                var opacityBase = EaseOutQuad(linear);
                if (opacityBase <= 0.004)
                {
                    continue;
                }

                // 前沿色带由空间位置主导：中段保持高饱和度与清晰可读性，仅在最前端几个字符柔和淡出，停止后平滑回到正文色
                var inEdge = slot.FromEnd <= edgeChars;
                var posFactor = inEdge ? Math.Clamp(1.0 - (slot.FromEnd - 1) / (double)edgeChars, 0, 1) : 0;
                var decay = 1.0 - linear * linear;
                var spatial = Math.Pow(posFactor, 0.55);
                var entry = EaseOutQuad(Math.Min(1.0, linear * 2.8));
                var edgeAlpha = 1.0 - 0.82 * posFactor * posFactor * decay;
                var opacity = Math.Clamp(entry * edgeAlpha, 0, 1);
                var weight = inEdge ? Math.Clamp(tintStrength * decay * (0.45 + 0.55 * spatial), 0, 1) : 0;
                var hue = NormalizeHue(baseHue + hueSpan * posFactor);

                DrawClippedRuns(context, frame.Runs, slot.Line, slot.Clip, opacity, tintWeight: weight, tintHue: hue);
            }
        }

        private void RenderDecode(ImmediateDrawingContext context, FadeFrame frame, TimeSpan now)
        {
            if (frame.Pieces.Length > 0)
            {
                RenderFade(context, frame, now, easedCurve: true);
            }
            var duration = frame.Duration.TotalMilliseconds;
            var tailChars = Math.Max(1, frame.Reveal.DecodeTailChars);
            var flickerMs = Math.Max(16, frame.Reveal.DecodeFlickerInterval.TotalMilliseconds);
            var strength = Math.Clamp(frame.Reveal.DecodeStrength, 0, 1);
            var step = (uint)(long)(now.TotalMilliseconds / flickerMs);
            var decodeEntries = frame.DecodePool?.Entries;

            foreach (var slot in frame.CharSlots)
            {
                var linear = duration <= 0 ? 1 : Math.Clamp((now - slot.Time).TotalMilliseconds / duration, 0, 1);
                if (linear <= 0.004)
                {
                    continue;
                }

                // 落在解码尾窗内且尚未锁定的非空白字符：渲染闪烁的淡彩占位字形
                if (!slot.IsWhitespace && slot.FromEnd <= tailChars && linear < 0.74 && decodeEntries is { Length: > 0 })
                {
                    var hash = Hash((uint)slot.CharIndex, step);
                    var glyph = decodeEntries[(int)(hash % (uint)decodeEntries.Length)];
                    var hue = NormalizeHue(170 + ((hash >> 8) % 180)); // 青绿、蓝紫到玫红淡彩，贴合 Agent/代码质感
                    var chroma = HslToColor(hue, slot.IsLightInk ? 0.78 : 0.74, slot.IsLightInk ? 0.74 : 0.52);
                    var mixed = LerpColor(slot.BaseColor, chroma, Math.Clamp(0.35 + strength * 0.65, 0, 1));
                    var alpha = Math.Clamp((0.38 + 0.44 * (linear / 0.74)) * (0.60 + 0.40 * strength), 0.18, 0.86);
                    var brush = GetBrush(mixed, alpha, quantizeTinted: true);

                    var offsetX = slot.Cell.X + (slot.Cell.Width - glyph.Width) * 0.5;
                    using (context.PushClip(slot.Clip))
                    using (context.PushPreTransform(Matrix.CreateTranslation(offsetX, slot.BaselineY)))
                    {
                        context.DrawGlyphRun(brush, glyph.Reference);
                    }
                    continue;
                }

                // 锁定阶段或尾窗之后的字符：干脆利落地恢复真实字形
                var resolve = slot.FromEnd <= tailChars
                    ? EaseOutCubic(Math.Clamp((linear - 0.70) / 0.30, 0, 1))
                    : EaseOutCubic(linear);
                var residualHue = NormalizeHue(190 + (Hash((uint)slot.CharIndex, 7u) % 140));
                var residualWeight = slot.FromEnd <= tailChars ? (1 - resolve) * strength * 0.42 : 0;
                DrawClippedRuns(context, frame.Runs, slot.Line, slot.Clip, Math.Max(0.25, resolve), tintWeight: residualWeight, tintHue: residualHue);
            }
        }

        private void RenderPixelTrail(ImmediateDrawingContext context, FadeFrame frame, TimeSpan now)
        {
            if (frame.Pieces.Length > 0)
            {
                RenderFade(context, frame, now, easedCurve: true);
            }
            var duration = frame.Duration.TotalMilliseconds;
            var trailChars = Math.Max(1, frame.Reveal.PixelTrailChars);
            var pixelSize = Math.Clamp(frame.Reveal.PixelSize, 1.5, 10);
            var tone = Math.Clamp(frame.Reveal.PixelTone, 0.05, 1);
            var particleCount = Math.Clamp(frame.Reveal.ParticlesPerChar, 0, 6);

            foreach (var slot in frame.CharSlots)
            {
                var linear = duration <= 0 ? 1 : Math.Clamp((now - slot.Time).TotalMilliseconds / duration, 0, 1);
                if (linear <= 0.004)
                {
                    continue;
                }

                if (slot.IsWhitespace || slot.FromEnd > trailChars)
                {
                    DrawClippedRuns(context, frame.Runs, slot.Line, slot.Clip, EaseOutCubic(linear), tintWeight: 0, tintHue: null);
                    continue;
                }

                var baseColor = slot.BaseColor;
                var inkTop = slot.BaselineY - frame.FontSize * 0.78;
                var inkBottom = slot.BaselineY + frame.FontSize * 0.08;
                var inkHeight = Math.Max(pixelSize, inkBottom - inkTop);
                var inkWidth = Math.Max(pixelSize, slot.Cell.Width);

                // 阶段 1：前沿字符先呈现清晰的像素方格集群，随后随真字显现而消融
                if (linear < 0.68)
                {
                    var blockFade = linear < 0.14
                        ? linear / 0.14
                        : linear < 0.42
                            ? 1.0
                            : 1.0 - SmoothStep((linear - 0.42) / 0.26);
                    var blockAlpha = Math.Clamp(tone * 1.45 * blockFade, 0, 0.86);
                    if (blockAlpha > 0.015)
                    {
                        var cols = Math.Max(1, (int)Math.Ceiling(inkWidth / pixelSize));
                        var rows = Math.Max(1, (int)Math.Ceiling(inkHeight / pixelSize));
                        var gap = pixelSize >= 2.2 ? 0.55 : 0.25;
                        var drawSize = Math.Max(1.2, pixelSize - gap);
                        for (var r = 0; r < rows; r++)
                        {
                            var rowNorm = rows > 1 ? r / (double)(rows - 1) : 0.5;
                            var threshold = rowNorm is > 0.15 and < 0.85 ? 64u : 32u;
                            for (var c = 0; c < cols; c++)
                            {
                                var h = Hash((uint)(slot.CharIndex * 31 + r), (uint)(c * 17 + 3));
                                if ((h % 100u) >= threshold)
                                {
                                    continue;
                                }
                                var shade = 0.62 + ((h >> 8) % 38) / 100.0;
                                var cellBrush = GetBrush(baseColor, blockAlpha * shade, quantizeTinted: true);
                                var x = slot.Cell.X + c * pixelSize;
                                var y = inkTop + r * pixelSize;
                                context.FillRectangle(cellBrush, new Rect(x, y, drawSize, drawSize));
                            }
                        }
                    }
                }

                // 阶段 2：从字符上缘向上飘散的清晰像素粒子（避免压在已落定字形笔画上造成杂点）
                if (particleCount > 0 && linear < 0.78)
                {
                    for (var p = 0; p < particleCount; p++)
                    {
                        var h = Hash((uint)slot.CharIndex, (uint)(p * 97 + 13));
                        var life = 0.58 + (h % 20) / 100.0;
                        var pt = linear / life;
                        if (pt >= 1)
                        {
                            continue;
                        }
                        var ease = EaseOutQuad(pt);
                        var startX = slot.Cell.X + (((h >> 6) % 100) / 100.0) * inkWidth;
                        var startY = inkTop + (((h >> 13) % 25) / 100.0) * inkHeight;
                        var vx = ((((h >> 19) % 100) / 100.0) - 0.5) * (pixelSize * 3.0);
                        var vy = -(frame.FontSize * 0.52 + (((h >> 25) % 100) / 100.0) * (frame.FontSize * 0.62));
                        var px = startX + vx * ease;
                        var py = startY + vy * ease;
                        var sz = Math.Max(1.5, pixelSize * (1.0 - 0.35 * ease));
                        var pAlpha = Math.Clamp(tone * 1.25 * Math.Sin(pt * Math.PI), 0, 0.78);
                        if (pAlpha > 0.015)
                        {
                            context.FillRectangle(GetBrush(baseColor, pAlpha, quantizeTinted: true), new Rect(px, py, sz, sz));
                        }
                    }
                }

                // 阶段 3：留出纯像素前沿窗口（0..0.36）后，真实字形柔和锐化落位
                if (linear > 0.36)
                {
                    var sharp = SmoothStep((linear - 0.36) / 0.64);
                    var blur = (1.0 - sharp) * 1.05;
                    DrawClippedRunsBlurred(context, frame.Runs, slot.Line, slot.Clip, sharp, blur);
                }
            }
        }

        private void DrawClippedRunsBlurred(ImmediateDrawingContext context, FadeRun[] runs, int line, Rect clip, double opacity, double blur)
        {
            if (blur < 0.08)
            {
                DrawClippedRuns(context, runs, line, clip, opacity, tintWeight: 0, tintHue: null);
                return;
            }

            // 带底色的行内代码先一次性画底色，只对前景字形做高斯多点卷积，避免重复 SaveLayer 与底色重影
            var hasBackground = false;
            for (var i = 0; i < runs.Length; i++)
            {
                var run = runs[i];
                if (run.Line == line && run.Background is not null && run.Bounds.Intersects(clip))
                {
                    hasBackground = true;
                    break;
                }
            }
            if (hasBackground)
            {
                using (context.PushClip(clip))
                using (context.PushOpacity(opacity, clip))
                {
                    for (var i = 0; i < runs.Length; i++)
                    {
                        var run = runs[i];
                        if (run.Line != line || run.Background is null || !run.Bounds.Intersects(clip))
                        {
                            continue;
                        }
                        using (context.PushPreTransform(Matrix.CreateTranslation(run.Origin)))
                        {
                            context.FillRectangle(run.Background, run.GlyphBounds);
                        }
                    }
                }
            }

            var kernel = blur < 0.65 ? s_gaussianKernel9 : s_gaussianKernel13;
            foreach (var (dx, dy, weight) in kernel)
            {
                var tapOpacity = opacity * weight;
                if (tapOpacity <= 0.004)
                {
                    continue;
                }
                using (context.PushPreTransform(Matrix.CreateTranslation(dx * blur, dy * blur)))
                {
                    DrawClippedRuns(context, runs, line, clip, tapOpacity, tintWeight: 0, tintHue: null, drawBackgrounds: false);
                }
            }
        }

        private void DrawClippedRuns(ImmediateDrawingContext context, FadeRun[] runs, int line, Rect clip, double opacity,
            double tintWeight, double? tintHue, bool drawBackgrounds = true)
        {
            var needsLayer = false;
            for (var i = 0; i < runs.Length; i++)
            {
                var run = runs[i];
                if (run.Line != line || !run.Bounds.Intersects(clip))
                {
                    continue;
                }
                if ((drawBackgrounds && run.Background is not null) || run.ForegroundColor is null)
                {
                    needsLayer = true;
                    break;
                }
            }

            var hasTint = tintWeight > 0.005 && tintHue.HasValue;
            using (context.PushClip(clip))
            {
                if (needsLayer)
                {
                    using (context.PushOpacity(opacity, clip))
                    {
                        for (var i = 0; i < runs.Length; i++)
                        {
                            var run = runs[i];
                            if (run.Line != line || !run.Bounds.Intersects(clip))
                            {
                                continue;
                            }
                            using (context.PushPreTransform(Matrix.CreateTranslation(run.Origin)))
                            {
                                if (drawBackgrounds && run.Background is { } background)
                                {
                                    context.FillRectangle(background, run.GlyphBounds);
                                }
                                var fg = run.ForegroundColor is { } fc && hasTint
                                    ? GetBrush(ApplyTint(fc, tintHue!.Value, tintWeight), 1, quantizeTinted: true)
                                    : run.Foreground;
                                context.DrawGlyphRun(fg, run.Reference);
                            }
                        }
                    }
                }
                else
                {
                    for (var i = 0; i < runs.Length; i++)
                    {
                        var run = runs[i];
                        if (run.Line != line || !run.Bounds.Intersects(clip))
                        {
                            continue;
                        }
                        var color = run.ForegroundColor!.Value;
                        if (hasTint)
                        {
                            color = ApplyTint(color, tintHue!.Value, tintWeight);
                        }
                        var brush = GetBrush(color, opacity, quantizeTinted: hasTint);
                        using (context.PushPreTransform(Matrix.CreateTranslation(run.Origin)))
                        {
                            context.DrawGlyphRun(brush, run.Reference);
                        }
                    }
                }
            }
        }

        private static Color ApplyTint(Color baseColor, double hue, double weight)
        {
            var isLightInk = RelativeLuminance(baseColor) >= 0.5;
            var target = HslToColor(hue, isLightInk ? 0.90 : 0.92, isLightInk ? 0.74 : 0.48);
            return LerpColor(baseColor, target, weight);
        }

        private IImmutableSolidColorBrush GetBrush(Color baseColor, double opacity, bool quantizeTinted = false)
        {
            var alpha = (byte)Math.Clamp(Math.Round(baseColor.A * opacity), 0, 255);
            var r = baseColor.R;
            var g = baseColor.G;
            var b = baseColor.B;
            if (quantizeTinted)
            {
                // 过渡期柔彩按 4 级步进量化，视觉无感知但把 120Hz 下的画刷字典缓存命中率提升约 20 倍
                alpha = (byte)(alpha & 0xFE);
                r = (byte)(r & 0xFC);
                g = (byte)(g & 0xFC);
                b = (byte)(b & 0xFC);
            }
            var key = ((uint)alpha << 24) | ((uint)r << 16) | ((uint)g << 8) | b;
            if (!_brushes.TryGetValue(key, out var brush))
            {
                if (_brushes.Count >= 1024)
                {
                    _brushes.Clear();
                }
                brush = new ImmutableSolidColorBrush(Color.FromArgb(alpha, r, g, b));
                _brushes[key] = brush;
            }
            return brush;
        }

        private static double EaseOutQuad(double t)
        {
            var inv = 1.0 - Math.Clamp(t, 0, 1);
            return 1.0 - inv * inv;
        }

        private static double EaseOutCubic(double t)
        {
            var inv = 1.0 - Math.Clamp(t, 0, 1);
            return 1.0 - inv * inv * inv;
        }

        private static double SmoothStep(double t)
        {
            var x = Math.Clamp(t, 0, 1);
            return x * x * (3.0 - 2.0 * x);
        }

        private static uint Hash(uint a, uint b)
        {
            var x = a * 0x9E3779B1u ^ b * 0x85EBCA77u;
            x ^= x >> 16;
            x *= 0x7FEB352Du;
            x ^= x >> 15;
            x *= 0x846CA68Bu;
            x ^= x >> 16;
            return x;
        }

        private static double NormalizeHue(double hue)
        {
            var h = hue % 360.0;
            return h < 0 ? h + 360.0 : h;
        }

        private static Color LerpColor(Color a, Color b, double t)
        {
            var k = Math.Clamp(t, 0, 1);
            return Color.FromArgb(
                a.A,
                (byte)Math.Clamp(Math.Round(a.R + (b.R - a.R) * k), 0, 255),
                (byte)Math.Clamp(Math.Round(a.G + (b.G - a.G) * k), 0, 255),
                (byte)Math.Clamp(Math.Round(a.B + (b.B - a.B) * k), 0, 255));
        }

        private static Color HslToColor(double hue, double saturation, double lightness)
        {
            var c = (1.0 - Math.Abs(2.0 * lightness - 1.0)) * saturation;
            var h = NormalizeHue(hue) / 60.0;
            var x = c * (1.0 - Math.Abs(h % 2.0 - 1.0));
            double r1, g1, b1;
            if (h < 1) { r1 = c; g1 = x; b1 = 0; }
            else if (h < 2) { r1 = x; g1 = c; b1 = 0; }
            else if (h < 3) { r1 = 0; g1 = c; b1 = x; }
            else if (h < 4) { r1 = 0; g1 = x; b1 = c; }
            else if (h < 5) { r1 = x; g1 = 0; b1 = c; }
            else { r1 = c; g1 = 0; b1 = x; }
            var m = lightness - c * 0.5;
            return Color.FromArgb(
                255,
                (byte)Math.Clamp(Math.Round((r1 + m) * 255.0), 0, 255),
                (byte)Math.Clamp(Math.Round((g1 + m) * 255.0), 0, 255),
                (byte)Math.Clamp(Math.Round((b1 + m) * 255.0), 0, 255));
        }
    }
}
