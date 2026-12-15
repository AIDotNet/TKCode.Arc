using System.Globalization;
using System.Text;

namespace StreamMark.Core.Pacing;

/// <summary>节奏预设：目标落后时间越短，显示越贴近网络到达，越长越平滑。</summary>
public enum PacingPreset
{
    /// <summary>目标落后约 40ms。</summary>
    Responsive,
    /// <summary>目标落后约 120ms（默认）。</summary>
    Balanced,
    /// <summary>目标落后约 200ms。</summary>
    Smooth,
}

/// <summary>流式放出的文本粒度：决定每批释放对齐到字素、词还是短语边界。</summary>
public enum RevealUnit
{
    /// <summary>按字素簇（逐字/逐字母，默认）。</summary>
    Character,
    /// <summary>按词边界（英文按空白与标点，中日韩按短词）。</summary>
    Word,
    /// <summary>按短语/分句边界（逗号、句号、分号、冒号、问号、感叹号或换行）。</summary>
    Phrase,
}

public sealed record StreamPacerOptions
{
    public static StreamPacerOptions Default { get; } = new();

    public PacingPreset Preset { get; init; } = PacingPreset.Balanced;

    /// <summary>每批放出的文本粒度（默认 <see cref="RevealUnit.Character"/>）。</summary>
    public RevealUnit Unit { get; init; } = RevealUnit.Character;

    /// <summary>任何字符从到达到显示的最长等待时间。</summary>
    public TimeSpan MaxLag { get; init; } = TimeSpan.FromMilliseconds(400);

    /// <summary>流结束后放完剩余积压的时间范围。</summary>
    public TimeSpan MinDrain { get; init; } = TimeSpan.FromMilliseconds(180);

    public TimeSpan MaxDrain { get; init; } = TimeSpan.FromMilliseconds(520);

    /// <summary>
    /// 积压中已经包含完整的块（遇到空行）时，直接放出到最后一个空行，只对最后一个未完成的块做逐字平滑。
    /// 适合网络突发很大的情况（例如恢复连接后一次到达多个段落）。默认关闭。
    /// </summary>
    public bool SkipCompletedBlocks { get; init; }

    /// <summary>积压超过这个字符数时直接放出（例如一次性粘贴的大段文本）。</summary>
    public int BypassThreshold { get; init; } = 4096;

    /// <summary>记录显示时间的最近批次数（每次 <see cref="StreamPacer.Tick"/> 放出的一批文本为一个批次，供渐显动画使用）。</summary>
    public int RevealHistory { get; init; } = 256;

    internal TimeSpan TargetLag => Preset switch
    {
        PacingPreset.Responsive => TimeSpan.FromMilliseconds(40),
        PacingPreset.Smooth => TimeSpan.FromMilliseconds(200),
        _ => TimeSpan.FromMilliseconds(120),
    };
}

/// <summary>
/// 把突发的网络分片整理成平滑的显示节奏。纯算法、无计时器：调用方在到达文本时调用 <see cref="Push"/>，
/// 在每个动画帧调用 <see cref="Tick"/> 取出本帧应显示的文本。时间由调用方传入，便于测试。
/// </summary>
/// <remarks>
/// 速率 = max(到达速率的滑动平均, 积压 / 目标落后时间)，并保证任何字符的等待不超过 <see cref="StreamPacerOptions.MaxLag"/>；
/// 流结束后在 180–520ms 内放完剩余积压。只在字素簇边界切分，中日韩文字逐字显示。
/// 非线程安全：Push 与 Tick 应在同一线程（通常是界面线程）调用。
/// </remarks>
public sealed class StreamPacer
{
    private readonly StreamPacerOptions _options;
    // 滑动头指针的字符缓冲：释放前缀只推进 _head，避免每帧 StringBuilder.ToString() 与 Remove(0, cut) 搬移
    private char[] _buffer = [];
    private int _head;
    private int _tail;
    private readonly Queue<(long End, TimeSpan Time)> _arrivals = new();
    private readonly long[] _revealOffsets;
    private readonly TimeSpan[] _revealTimes;
    private int _revealHead;
    private int _revealCount;

    private long _arrived;
    private long _revealed;
    private double _carry;
    private double _rate;
    private TimeSpan? _lastPush;
    private TimeSpan? _lastTick;
    private bool _finished;
    private double _drainRate;

    public StreamPacer(StreamPacerOptions? options = null)
    {
        _options = options ?? StreamPacerOptions.Default;
        _revealOffsets = new long[Math.Max(1, _options.RevealHistory)];
        _revealTimes = new TimeSpan[_revealOffsets.Length];
    }

    /// <summary>已到达的总字符数。</summary>
    public long Arrived => _arrived;

    /// <summary>已显示的总字符数。</summary>
    public long Revealed => _revealed;

    public long Backlog => _arrived - _revealed;

    public bool IsFinished => _finished;

    /// <summary>已结束且积压全部放完。</summary>
    public bool IsDrained => _finished && Backlog == 0;

    /// <summary>当前平滑后的到达速率（字符/秒）。</summary>
    public double ArrivalRate => _rate;

    public void Push(ReadOnlySpan<char> text, TimeSpan now)
    {
        if (text.IsEmpty)
        {
            return;
        }
        if (_finished)
        {
            throw new InvalidOperationException("The stream has finished.");
        }
        if (_lastPush is { } last && now > last)
        {
            var instant = text.Length / Math.Max((now - last).TotalSeconds, 0.001);
            _rate = _rate == 0 ? instant : _rate * 0.8 + instant * 0.2;
        }
        _lastPush = now;
        if (Backlog == 0)
        {
            // 空闲之后的第一帧：不能把空闲时长当作这一帧的间隔（否则会一次放出全部积压）
            _lastTick = null;
        }
        AppendPending(text);
        _arrived += text.Length;
        _arrivals.Enqueue((_arrived, now));
    }

    private int PendingLength => _tail - _head;

    private void AppendPending(ReadOnlySpan<char> text)
    {
        var pending = PendingLength;
        var needed = _tail + text.Length;
        if (needed > _buffer.Length)
        {
            if (_head > 0 && pending + text.Length <= _buffer.Length)
            {
                Array.Copy(_buffer, _head, _buffer, 0, pending);
                _head = 0;
                _tail = pending;
            }
            else
            {
                var nextSize = Math.Max(256, Math.Max(pending + text.Length, _buffer.Length * 2));
                var next = new char[nextSize];
                if (pending > 0)
                {
                    Array.Copy(_buffer, _head, next, 0, pending);
                }
                _buffer = next;
                _head = 0;
                _tail = pending;
            }
        }
        text.CopyTo(_buffer.AsSpan(_tail));
        _tail += text.Length;
    }

    /// <summary>流结束：剩余积压在 MinDrain–MaxDrain 内放完。</summary>
    public void Finish(TimeSpan now)
    {
        if (_finished)
        {
            return;
        }
        _finished = true;
        var backlog = Backlog;
        var natural = _rate > 0 ? TimeSpan.FromSeconds(backlog / _rate) : _options.MinDrain;
        var drain = natural < _options.MinDrain ? _options.MinDrain : natural > _options.MaxDrain ? _options.MaxDrain : natural;
        _drainRate = backlog / Math.Max(drain.TotalSeconds, 0.001);
    }

    /// <summary>放出全部积压（例如窗口不可见、用户点击"跳到结尾"）。</summary>
    public string Flush(TimeSpan now) => Release((int)Backlog, now, bypassUnit: true, forceLag: true, forcePhraseLag: true);

    /// <summary>推进到 <paramref name="now"/>，返回本帧新显示的文本（可能为空）。</summary>
    public string Tick(TimeSpan now)
    {
        var dt = _lastTick is { } last ? Math.Max((now - last).TotalSeconds, 0) : 1.0 / 60;
        _lastTick = now;
        var backlog = Backlog;
        if (backlog == 0)
        {
            _carry = 0;
            return "";
        }
        if (backlog > _options.BypassThreshold)
        {
            return Release((int)backlog, now, bypassUnit: true, forceLag: true, forcePhraseLag: true);
        }

        var rate = Math.Max(_rate, backlog / _options.TargetLag.TotalSeconds);
        if (_finished)
        {
            rate = Math.Max(rate, _drainRate);
        }
        _carry += rate * dt;
        var count = (int)Math.Min(_carry, backlog);

        // 最大等待：到达时间早于 now - MaxLag 的字符必须显示
        var deadline = now - _options.MaxLag;
        var lagCount = 0;
        foreach (var (end, time) in _arrivals)
        {
            if (time > deadline)
            {
                break;
            }
            lagCount = (int)Math.Max(lagCount, end - _revealed);
        }
        var forceLag = lagCount > 0;
        count = Math.Max(count, lagCount);

        var forcePhraseLag = false;
        if (_options.Unit == RevealUnit.Phrase && forceLag && _arrivals.Count > 0)
        {
            var phraseMaxLag = _options.MaxLag > TimeSpan.FromMilliseconds(1200)
                ? _options.MaxLag
                : TimeSpan.FromMilliseconds(1200);
            forcePhraseLag = _arrivals.Peek().Time <= now - phraseMaxLag;
        }

        var bypassUnit = false;
        if (_options.SkipCompletedBlocks && backlog > count)
        {
            var boundary = _buffer.AsSpan(_head, PendingLength).LastIndexOf("\n\n");
            if (boundary >= 0)
            {
                count = Math.Max(count, boundary + 2);
                bypassUnit = true;
            }
        }

        if (count <= 0)
        {
            return "";
        }
        var text = Release(count, now, bypassUnit, forceLag, forcePhraseLag);
        _carry = Math.Max(_carry - text.Length, 0);
        return text;
    }

    /// <summary>
    /// 已显示文本中第 <paramref name="offset"/> 个字符的显示时间；早于记录窗口的字符返回 null（视为早已完全显示）。
    /// </summary>
    public TimeSpan? GetRevealTime(long offset)
    {
        if (offset < 0 || offset >= _revealed || _revealCount == 0)
        {
            return null;
        }
        // 环形缓冲按显示顺序记录 (该批次起点, 时间)，从新到旧找第一个起点不大于 offset 的批次
        for (var i = 0; i < _revealCount; i++)
        {
            var slot = (_revealHead - 1 - i + _revealOffsets.Length) % _revealOffsets.Length;
            if (_revealOffsets[slot] <= offset)
            {
                return _revealTimes[slot];
            }
        }
        return null;
    }

    private const int MaxWordUnitLength = 24;
    private const int MaxPhraseUnitLength = 96;

    private string Release(int count, TimeSpan now, bool bypassUnit, bool forceLag, bool forcePhraseLag)
    {
        count = (int)Math.Min(count, Backlog);
        if (count <= 0)
        {
            return "";
        }
        var pending = _buffer.AsSpan(_head, PendingLength);
        var cut = bypassUnit || _options.Unit == RevealUnit.Character
            ? AlignGrapheme(pending, count)
            : AlignUnit(pending, count, _options.Unit, forceLag, forcePhraseLag);
        if (cut > pending.Length)
        {
            cut = pending.Length;
        }
        // 流未结束时，末尾不完整的代理对留到下一帧
        if (!_finished && cut == pending.Length && cut > 0 && char.IsHighSurrogate(pending[cut - 1]))
        {
            cut--;
        }
        if (cut == 0)
        {
            return "";
        }
        var text = new string(pending[..cut]);
        _head += cut;
        if (_head == _tail)
        {
            _head = 0;
            _tail = 0;
            if (_buffer.Length > 64 * 1024)
            {
                _buffer = [];
            }
        }

        _revealOffsets[_revealHead] = _revealed;
        _revealTimes[_revealHead] = now;
        _revealHead = (_revealHead + 1) % _revealOffsets.Length;
        _revealCount = Math.Min(_revealCount + 1, _revealOffsets.Length);

        _revealed += cut;
        while (_arrivals.Count > 0 && _arrivals.Peek().End <= _revealed)
        {
            _arrivals.Dequeue();
        }
        return text;
    }

    private static int AlignGrapheme(ReadOnlySpan<char> pending, int count)
    {
        // 对齐到字素簇边界，避免拆开代理对、组合字符或 emoji 序列（直接在 Span 上扫描，零中间字符串分配）
        var cut = 0;
        while (cut < count && cut < pending.Length)
        {
            cut += StringInfo.GetNextTextElementLength(pending[cut..]);
        }
        return Math.Min(cut, pending.Length);
    }

    private int AlignUnit(ReadOnlySpan<char> pending, int budget, RevealUnit unit, bool forceLag, bool forcePhraseLag)
    {
        if (unit == RevealUnit.Word)
        {
            var cut = 0;
            var firstWord = -1;
            while (cut < pending.Length)
            {
                var next = FindNextWordEnd(pending, cut);
                if (next < 0)
                {
                    break;
                }
                if (firstWord < 0)
                {
                    firstWord = next;
                }
                if (next <= budget)
                {
                    cut = next;
                }
                else
                {
                    break;
                }
            }
            if (cut > 0)
            {
                return cut;
            }
            if (firstWord > 0)
            {
                return forceLag ? firstWord : 0;
            }
            if (forceLag || pending.Length >= MaxWordUnitLength)
            {
                return AlignGrapheme(pending, budget);
            }
            return 0;
        }

        // RevealUnit.Phrase
        var phraseCut = 0;
        var firstPhrase = -1;
        while (phraseCut < pending.Length)
        {
            var next = FindNextPhraseEnd(pending, phraseCut);
            if (next < 0)
            {
                break;
            }
            if (firstPhrase < 0)
            {
                firstPhrase = next;
            }
            if (next <= budget)
            {
                phraseCut = next;
            }
            else
            {
                break;
            }
        }
        if (phraseCut > 0)
        {
            return phraseCut;
        }
        if (firstPhrase > 0)
        {
            return forceLag ? firstPhrase : 0;
        }
        if (forcePhraseLag || pending.Length >= MaxPhraseUnitLength)
        {
            var wordFallback = AlignUnit(pending, budget, RevealUnit.Word, forceLag: true, forcePhraseLag: false);
            return wordFallback > 0 ? wordFallback : AlignGrapheme(pending, budget);
        }
        return 0;
    }

    private int FindNextWordEnd(ReadOnlySpan<char> pending, int start)
    {
        if (start >= pending.Length)
        {
            return -1;
        }
        var i = start;
        if (pending[i] == '\r')
        {
            return i + 1 < pending.Length && pending[i + 1] == '\n' ? i + 2 : i + 1;
        }
        if (pending[i] == '\n')
        {
            return i + 1;
        }

        while (i < pending.Length && IsHorizontalSpace(pending[i]))
        {
            i++;
        }
        if (i >= pending.Length)
        {
            return _finished ? pending.Length : -1;
        }
        if (pending[i] is '\r' or '\n')
        {
            return i;
        }

        if (IsCjkAt(pending, i))
        {
            var cjkCount = 0;
            while (i < pending.Length && cjkCount < 2 && IsCjkAt(pending, i))
            {
                i += StringInfo.GetNextTextElementLength(pending[i..]);
                cjkCount++;
            }
            if (!_finished && i == pending.Length && cjkCount < 2)
            {
                return -1;
            }
            i = ConsumeTrailingWordPunctuationAndSpace(pending, i);
            return i;
        }

        while (i < pending.Length)
        {
            var ch = pending[i];
            if (ch < 0x80)
            {
                if (ch is '\r' or '\n' || IsHorizontalSpace(ch) || IsWordBreakPunctuation(pending, i))
                {
                    break;
                }
                i += NextGraphemeLength(pending, i);
                continue;
            }
            if (IsHorizontalSpace(ch) || IsCjkAt(pending, i) || IsWordBreakPunctuation(pending, i))
            {
                break;
            }
            i += NextGraphemeLength(pending, i);
        }

        if (i >= pending.Length)
        {
            return _finished ? pending.Length : -1;
        }

        // 若紧跟的是标点，把它及后面的水平空白并入当前词
        i = ConsumeTrailingWordPunctuationAndSpace(pending, i);
        return i > start ? i : -1;
    }

    private int FindNextPhraseEnd(ReadOnlySpan<char> pending, int start)
    {
        if (start >= pending.Length)
        {
            return -1;
        }
        var i = start;
        while (i < pending.Length)
        {
            var ch = pending[i];
            if (ch == '\r')
            {
                return i + 1 < pending.Length && pending[i + 1] == '\n' ? i + 2 : i + 1;
            }
            if (ch == '\n')
            {
                return i + 1;
            }
            if (IsCjkPhrasePunctuation(ch))
            {
                i += StringInfo.GetNextTextElementLength(pending[i..]);
                i = ConsumePhraseTail(pending, i);
                return i;
            }
            if (IsAsciiPhrasePunctuation(ch))
            {
                var nextIdx = i + 1;
                if (nextIdx >= pending.Length)
                {
                    return _finished ? pending.Length : -1;
                }
                var nextCh = pending[nextIdx];
                if (char.IsWhiteSpace(nextCh) || IsClosingWrapper(nextCh))
                {
                    i = ConsumePhraseTail(pending, nextIdx);
                    return i;
                }
            }
            i += NextGraphemeLength(pending, i);
        }
        return _finished ? pending.Length : -1;
    }

    private static int NextGraphemeLength(ReadOnlySpan<char> span, int index)
    {
        var ch = span[index];
        if (ch < 0x80 && (index + 1 >= span.Length || span[index + 1] < 0x300 && !(ch == '\r' && span[index + 1] == '\n')))
        {
            return 1;
        }
        return StringInfo.GetNextTextElementLength(span[index..]);
    }

    private static int ConsumeTrailingWordPunctuationAndSpace(ReadOnlySpan<char> pending, int i)
    {
        while (i < pending.Length && (IsWordBreakPunctuation(pending, i) || IsClosingWrapper(pending[i])))
        {
            i += StringInfo.GetNextTextElementLength(pending[i..]);
        }
        while (i < pending.Length && IsHorizontalSpace(pending[i]))
        {
            i++;
        }
        return i;
    }

    private static int ConsumePhraseTail(ReadOnlySpan<char> pending, int i)
    {
        while (i < pending.Length && (IsCjkPhrasePunctuation(pending[i]) || IsAsciiPhrasePunctuation(pending[i]) || IsClosingWrapper(pending[i])))
        {
            i += StringInfo.GetNextTextElementLength(pending[i..]);
        }
        while (i < pending.Length && IsHorizontalSpace(pending[i]))
        {
            i++;
        }
        return i;
    }

    private static bool IsHorizontalSpace(char ch) => ch is ' ' or '\t' or '\u00A0' or '\u3000';

    private static bool IsClosingWrapper(char ch) => ch is '"' or '\'' or ')' or ']' or '}' or '”' or '’' or '）' or '】' or '」' or '》';

    private static bool IsCjkPhrasePunctuation(char ch) => ch is '，' or '。' or '、' or '；' or '：' or '！' or '？' or '…';

    private static bool IsAsciiPhrasePunctuation(char ch) => ch is ',' or '.' or ';' or ':' or '!' or '?' or '—' or '–';

    private static bool IsWordBreakPunctuation(ReadOnlySpan<char> pending, int i)
    {
        var ch = pending[i];
        if (IsCjkPhrasePunctuation(ch))
        {
            return true;
        }
        if (ch is ',' or '.' or ';' or ':' or '!' or '?' or '—' or '–')
        {
            // 小数点 / 标识符内的 . : ,（如 3.14、foo.bar、1,000）不在此处拆词
            if (ch is '.' or ',' or ':' && i + 1 < pending.Length && char.IsLetterOrDigit(pending[i + 1]))
            {
                return false;
            }
            return true;
        }
        return false;
    }

    private static bool IsCjkAt(ReadOnlySpan<char> span, int index)
    {
        if (span[index] < 0x3000)
        {
            return false;
        }
        if (Rune.DecodeFromUtf16(span[index..], out var rune, out _) != System.Buffers.OperationStatus.Done)
        {
            return false;
        }
        var v = rune.Value;
        return v is (>= 0x3040 and <= 0x30FF)
            or (>= 0x3400 and <= 0x4DBF)
            or (>= 0x4E00 and <= 0x9FFF)
            or (>= 0xAC00 and <= 0xD7AF)
            or (>= 0xF900 and <= 0xFAFF)
            or (>= 0x20000 and <= 0x2CEAF);
    }
}
