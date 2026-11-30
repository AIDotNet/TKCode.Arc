namespace StreamMark.Avalonia.Selection;

/// <summary>
/// 在文档 / 会话中查找文字。在块模型上按片段搜索（与视图无关，被虚拟化移出屏幕的内容也能找到；
/// 会话中尚未解析的按需条目会被解析），结果以选区坐标表示，由视图绘制高亮。
/// <see cref="Next"/> / <see cref="Previous"/> 移动当前结果并滚动到它。
/// </summary>
public sealed class SearchModel
{
    private readonly ISelectionHost _host;
    private readonly List<(TextPoint Start, TextPoint End)> _matches = [];

    internal SearchModel(ISelectionHost host)
    {
        _host = host;
    }

    public string Query { get; private set; } = "";

    public bool MatchCase { get; private set; }

    public IReadOnlyList<(TextPoint Start, TextPoint End)> Matches => _matches;

    public int Count => _matches.Count;

    /// <summary>当前结果序号（0 起），没有结果时为 -1。</summary>
    public int CurrentIndex { get; private set; } = -1;

    /// <summary>结果或当前结果变化。</summary>
    public event Action? Changed;

    /// <summary>查找并高亮全部结果，当前结果设为第一个（不滚动）。返回结果数。</summary>
    public int Find(string query, bool matchCase = false)
    {
        Query = query;
        MatchCase = matchCase;
        _matches.Clear();
        if (!string.IsNullOrEmpty(query))
        {
            var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            var transcript = _host as Transcript.TranscriptPanel;
            for (var entry = 0; entry < _host.EntryCount; entry++)
            {
                if (transcript is not null && !transcript.MightContainForSearch(entry, query, comparison))
                {
                    continue;
                }
                if (_host.GetSnapshot(entry) is not { } snapshot)
                {
                    continue;
                }
                foreach (var block in snapshot.Blocks)
                {
                    var segments = BlockText.Segments(block, _host.Plugins);
                    for (var s = 0; s < segments.Count; s++)
                    {
                        var text = segments[s].Content?.Text ?? segments[s].Raw ?? "";
                        for (var i = text.IndexOf(query, comparison); i >= 0; i = text.IndexOf(query, i + query.Length, comparison))
                        {
                            _matches.Add((new TextPoint(entry, block.Key, s, i), new TextPoint(entry, block.Key, s, i + query.Length)));
                        }
                    }
                }
            }
        }
        CurrentIndex = _matches.Count > 0 ? 0 : -1;
        Publish();
        return _matches.Count;
    }

    /// <summary>移动到下一个结果（循环）并滚动到它。</summary>
    public void Next() => MoveTo(_matches.Count == 0 ? -1 : (CurrentIndex + 1) % _matches.Count);

    /// <summary>移动到上一个结果（循环）并滚动到它。</summary>
    public void Previous() => MoveTo(_matches.Count == 0 ? -1 : (CurrentIndex - 1 + _matches.Count) % _matches.Count);

    /// <summary>移动到指定结果并滚动到它。</summary>
    public void MoveTo(int index)
    {
        if (index < 0 || index >= _matches.Count)
        {
            return;
        }
        CurrentIndex = index;
        Publish();
        _host.ScrollToPoint(_matches[index].Start);
    }

    /// <summary>清除查找结果与高亮。</summary>
    public void Clear()
    {
        Query = "";
        _matches.Clear();
        CurrentIndex = -1;
        _host.Selection.ClearHighlights();
        Changed?.Invoke();
    }

    private void Publish()
    {
        if (_matches.Count == 0)
        {
            _host.Selection.ClearHighlights();
        }
        else
        {
            _host.Selection.SetHighlights(_matches, CurrentIndex);
        }
        Changed?.Invoke();
    }

    /// <summary>
    /// 零分配保守判断一段原始 Markdown 是否在渲染后可能包含 <paramref name="query"/>（零假阴性）。
    /// 跳过内联格式定界符与简单标签、允许空白折叠；若原文含 HTML 实体或查询含非 ASCII 且原文含冒号（潜在 emoji 短码），保守返回 true。
    /// </summary>
    internal static bool RawMarkdownMightContain(ReadOnlySpan<char> raw, ReadOnlySpan<char> query, StringComparison comparison)
    {
        if (query.IsEmpty)
        {
            return true;
        }
        if (raw.IsEmpty)
        {
            return false;
        }
        if (raw.IndexOf(query, comparison) >= 0)
        {
            return true;
        }
        // HTML 实体（&amp; / &#x..;）或 emoji 短码（:rocket:）可能生成原文中不存在的字符，保守回退解析
        if (raw.IndexOf('&') >= 0)
        {
            return true;
        }
        var hasNonAscii = false;
        for (var i = 0; i < query.Length; i++)
        {
            if (query[i] > 0x7F)
            {
                hasNonAscii = true;
                break;
            }
        }
        if (hasNonAscii && raw.IndexOf(':') >= 0)
        {
            return true;
        }

        // 若查询首字符是空白，回退解析（结构空白较难保守跳过）
        var first = query[0];
        if (char.IsWhiteSpace(first))
        {
            return true;
        }
        var ignoreCase = comparison == StringComparison.OrdinalIgnoreCase;
        var firstLower = ignoreCase ? char.ToLowerInvariant(first) : first;
        var firstUpper = ignoreCase ? char.ToUpperInvariant(first) : first;

        var pos = 0;
        while (pos < raw.Length)
        {
            var found = ignoreCase && firstLower != firstUpper
                ? raw[pos..].IndexOfAny(firstLower, firstUpper)
                : raw[pos..].IndexOf(first);
            if (found < 0)
            {
                return false;
            }
            var start = pos + found;
            if (MatchesSkippingMarkup(raw, start, query, ignoreCase))
            {
                return true;
            }
            pos = start + 1;
        }
        return false;
    }

    private static bool MatchesSkippingMarkup(ReadOnlySpan<char> raw, int rawPos, ReadOnlySpan<char> query, bool ignoreCase)
    {
        var r = rawPos;
        var q = 0;
        while (q < query.Length)
        {
            if (r >= raw.Length)
            {
                return false;
            }
            var qc = query[q];
            var rc = raw[r];
            if (CharsMatch(rc, qc, ignoreCase))
            {
                r++;
                q++;
                continue;
            }
            if (char.IsWhiteSpace(qc) && char.IsWhiteSpace(rc))
            {
                while (r < raw.Length && char.IsWhiteSpace(raw[r]))
                {
                    r++;
                }
                q++;
                continue;
            }
            // 允许跨过常见行内 Markdown 标记、转义符及简单行内 HTML 标签
            if (rc is '*' or '_' or '~' or '`' or '\\' or '[' or ']' or '$')
            {
                r++;
                continue;
            }
            if (rc == '<')
            {
                var close = raw[r..].IndexOf('>');
                if (close > 0 && close <= 128)
                {
                    r += close + 1;
                    continue;
                }
            }
            // 链接目标 ](url) 后面紧跟下一段文字的情况
            if (rc == '(' && r > 0 && raw[r - 1] == ']')
            {
                var close = raw[r..].IndexOf(')');
                if (close > 0 && close <= 512)
                {
                    r += close + 1;
                    continue;
                }
            }
            return false;
        }
        return true;
    }

    private static bool CharsMatch(char a, char b, bool ignoreCase) =>
        a == b || (ignoreCase && char.ToUpperInvariant(a) == char.ToUpperInvariant(b));
}
