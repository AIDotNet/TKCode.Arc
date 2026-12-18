using System.Collections.Specialized;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace TKCode.Arc;

/// <summary>
/// Virtualizing stack panel for <see cref="ChatThreadList"/> that remembers every realized row's measured height
/// (keyed by row identity) and maintains an exact prefix-sum table (<c>_tops</c>) shared by both the reported
/// <c>Extent</c> and offset-to-index mapping (#272). Unmeasured rows use a lightweight height estimate derived from
/// <see cref="ChatThreadRow"/> metadata and text metrics rather than recomputing <c>mean × count</c> from the
/// currently realized window, preventing the scrollbar thumb from jumping when scrolling across mixed-height histories.
/// </summary>
internal sealed class ChatThreadStackPanel : VirtualizingPanel
{
    private const double DefaultEstimatedItemHeight = 56;
    private const double FallbackViewportHeight = 600;
    private const int MinPoolLimit = 48;

    private static readonly object s_ownContainer = new();

    private static readonly AttachedProperty<object?> RecycleKeyProperty =
        AvaloniaProperty.RegisterAttached<ChatThreadStackPanel, Control, object?>("RecycleKey");

    /// <summary>Fraction of the viewport realized above and below the visible band (matches Avalonia's default 0.5).</summary>
    public static readonly StyledProperty<double> CacheLengthProperty =
        AvaloniaProperty.Register<ChatThreadStackPanel, double>(nameof(CacheLength), 0.5, coerce: CoerceCacheLength);

    public double CacheLength
    {
        get => GetValue(CacheLengthProperty);
        set => SetValue(CacheLengthProperty, value);
    }

    private readonly SortedDictionary<int, Control> _realized = new();
    private readonly Dictionary<object, double> _measuredHeights = new(ReferenceEqualityComparer.Instance);
    private readonly List<int> _scratchIndices = new();
    private readonly List<(int OldIndex, int NewIndex, Control Container)> _shiftScratch = new();
    private Dictionary<object, Stack<Control>>? _pool;

    private double[] _heights = [];
    private double[] _tops = [0];
    private Rect _viewport;
    private bool _hasViewport;
    private bool _hasArranged;
    private double _measuredWidth = double.NaN;
    private int _firstRealized;
    private int _lastRealized = -1;
    private FontFamily? _metricFontFamily;
    private double _metricFontSize = double.NaN;
    private double _asciiCharWidth = 8.0;
    private double _cjkCharWidth = 14.0;

    static ChatThreadStackPanel()
    {
        AffectsMeasure<ChatThreadStackPanel>(CacheLengthProperty);
    }

    public ChatThreadStackPanel()
    {
        EffectiveViewportChanged += OnEffectiveViewportChanged;
    }

    internal int RealizedCount => _realized.Count;

    internal int CachedHeightCount => _measuredHeights.Count;

    internal bool TryGetCachedHeight(object item, out double height) => _measuredHeights.TryGetValue(item, out height);

    private static double CoerceCacheLength(AvaloniaObject sender, double value)
        => double.IsNaN(value) || double.IsInfinity(value) ? 0.5 : Math.Clamp(value, 0, 2);

    private void OnEffectiveViewportChanged(object? sender, EffectiveViewportChangedEventArgs e)
    {
        var viewport = e.EffectiveViewport;
        if (double.IsNaN(viewport.X) || double.IsNaN(viewport.Y) ||
            double.IsNaN(viewport.Width) || double.IsNaN(viewport.Height) ||
            double.IsInfinity(viewport.Width) || double.IsInfinity(viewport.Height))
        {
            return;
        }

        _viewport = viewport;
        _hasViewport = true;

        var count = Items.Count;
        if (ItemsControl is null || count <= 0 || _tops.Length != count + 1)
        {
            return;
        }

        var (first, last) = ComputeIndexRange(count, double.PositiveInfinity);
        if (first != _firstRealized || last != _lastRealized ||
            (first <= last && _realized.Count == 0) ||
            (first > last && _realized.Count > 0))
        {
            InvalidateMeasure();
        }
    }

    private (double Top, double Bottom) ResolveWindow(double availableHeight)
    {
        double top;
        double bottom;
        if (_hasViewport)
        {
            if (_viewport.Width <= 0 || _viewport.Height <= 0)
            {
                if (_hasArranged && Bounds.Height > 0)
                {
                    return (0, -1);
                }
                top = 0;
                bottom = EstimateInitialViewportHeight(availableHeight);
            }
            else
            {
                top = _viewport.Top;
                bottom = _viewport.Bottom;
            }
        }
        else
        {
            top = 0;
            bottom = EstimateInitialViewportHeight(availableHeight);
        }

        var height = Math.Max(0, bottom - top);
        var buffer = height * CacheLength;
        return (Math.Max(0, top - buffer), bottom + buffer);
    }

    private (int First, int Last) ComputeIndexRange(int count, double availableHeight)
    {
        if (count <= 0)
        {
            return (0, -1);
        }
        var (top, bottom) = ResolveWindow(availableHeight);
        if (bottom < top)
        {
            return (0, -1);
        }
        var first = IndexAtOffset(top, count);
        var last = IndexAtOffset(Math.Max(0, bottom - 1e-6), count);
        return (Math.Clamp(first, 0, count - 1), Math.Clamp(last, 0, count - 1));
    }

    /// <summary>Binary searches <c>_tops</c> for the item containing vertical coordinate <paramref name="y"/>.</summary>
    private int IndexAtOffset(double y, int count)
    {
        if (count <= 0 || y <= 0)
        {
            return 0;
        }
        var total = _tops[count];
        if (y >= total)
        {
            return count - 1;
        }
        var lo = 0;
        var hi = count - 1;
        while (lo <= hi)
        {
            var mid = lo + ((hi - lo) >> 1);
            if (_tops[mid + 1] <= y)
            {
                lo = mid + 1;
            }
            else if (_tops[mid] > y)
            {
                hi = mid - 1;
            }
            else
            {
                return mid;
            }
        }
        return Math.Clamp(lo, 0, count - 1);
    }

    private double EstimateInitialViewportHeight(double availableHeight)
    {
        if (double.IsFinite(availableHeight) && availableHeight > 0)
        {
            return availableHeight;
        }
        for (Visual? current = this.GetVisualParent(); current is not null; current = current.GetVisualParent())
        {
            if (current is ScrollViewer sv)
            {
                if (sv.Viewport.Height > 0)
                {
                    return sv.Viewport.Height;
                }
                if (sv.Bounds.Height > 0)
                {
                    return sv.Bounds.Height;
                }
                if (double.IsFinite(sv.Height) && sv.Height > 0)
                {
                    return sv.Height;
                }
            }
        }
        return FallbackViewportHeight;
    }

    private void EnsureFontMetrics(ChatThread? owner)
    {
        var family = owner?.FontFamily ?? FontFamily.Default;
        var size = owner is not null && double.IsFinite(owner.FontSize) && owner.FontSize > 0 ? owner.FontSize : 14.0;
        if (Equals(family, _metricFontFamily) && Math.Abs(size - _metricFontSize) < 0.01)
        {
            return;
        }
        _metricFontFamily = family;
        _metricFontSize = size;
        var typeface = new Typeface(family);
        const string asciiSample = "The quick brown fox jumps over 0123456789.";
        var asciiText = new FormattedText(asciiSample, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, Brushes.Transparent);
        _asciiCharWidth = asciiText.Width > 0 ? asciiText.Width / asciiSample.Length : size * 0.57;
        const string cjkSample = "中文字符宽度测试";
        var cjkText = new FormattedText(cjkSample, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, Brushes.Transparent);
        _cjkCharWidth = cjkText.Width > 0 ? cjkText.Width / cjkSample.Length : size;
    }

    private void RebuildTable(IReadOnlyList<object?> items, double width)
    {
        var count = items.Count;
        if (_heights.Length != count)
        {
            _heights = new double[count];
        }
        if (_tops.Length != count + 1)
        {
            _tops = new double[count + 1];
        }
        var owner = (ItemsControl as ChatThreadList)?.Owner;
        EnsureFontMetrics(owner);
        var sum = 0.0;
        _tops[0] = 0;
        for (var i = 0; i < count; i++)
        {
            var item = items[i];
            double h;
            if (item is not null && _measuredHeights.TryGetValue(item, out var cached))
            {
                h = cached;
            }
            else
            {
                h = EstimateItemHeight(item, width, owner, _asciiCharWidth, _cjkCharWidth);
            }
            _heights[i] = h;
            sum += h;
            _tops[i + 1] = sum;
        }
    }

    private void RecomputePrefixSums(int count)
    {
        var sum = 0.0;
        _tops[0] = 0;
        for (var i = 0; i < count; i++)
        {
            sum += _heights[i];
            _tops[i + 1] = sum;
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : Bounds.Width;
        if (ItemsControl is null)
        {
            return MeasureDirectChildren(availableSize);
        }

        var items = Items;
        var count = items.Count;

        if (double.IsFinite(width) && width > 0 &&
            (!double.IsFinite(_measuredWidth) || Math.Abs(width - _measuredWidth) > 0.5))
        {
            _measuredHeights.Clear();
            _measuredWidth = width;
        }

        if (count == 0)
        {
            RecycleAll(removingFromItems: false);
            _measuredHeights.Clear();
            _heights = [];
            _tops = [0];
            _firstRealized = 0;
            _lastRealized = -1;
            return new Size(double.IsFinite(availableSize.Width) ? availableSize.Width : 0, 0);
        }

        RebuildTable(items, width > 0 ? width : 520);

        var (first, last) = ComputeIndexRange(count, availableSize.Height);
        var (windowTop, windowBottom) = ResolveWindow(availableSize.Height);

        // Recycle out-of-range containers first so entering rows reuse pooled containers immediately.
        _scratchIndices.Clear();
        foreach (var pair in _realized)
        {
            var idx = pair.Key;
            if (idx >= count)
            {
                _scratchIndices.Add(idx);
            }
            else if (idx < first || idx > last)
            {
                if (!ShouldKeepRealized(pair.Value))
                {
                    _scratchIndices.Add(idx);
                }
            }
        }
        foreach (var idx in _scratchIndices)
        {
            Recycle(idx, removingFromItems: false);
        }

        var itemConstraint = new Size(double.IsFinite(availableSize.Width) ? availableSize.Width : double.PositiveInfinity, double.PositiveInfinity);
        var heightsDirty = false;
        var maxWidth = double.IsFinite(availableSize.Width) ? availableSize.Width : 0.0;

        for (var i = first; i <= last; i++)
        {
            var container = Realize(i);
            if (container is null)
            {
                continue;
            }
            container.Measure(itemConstraint);
            maxWidth = Math.Max(maxWidth, container.DesiredSize.Width);
            if (!IsPendingMeasurement(container) && RecordMeasuredHeight(items[i], i, container.DesiredSize.Height))
            {
                heightsDirty = true;
            }
        }

        // Measure any pinned containers kept outside [first, last] (focused, open picker, leaving typing row).
        foreach (var pair in _realized)
        {
            var idx = pair.Key;
            if ((idx < first || idx > last) && idx >= 0 && idx < count)
            {
                pair.Value.Measure(itemConstraint);
                maxWidth = Math.Max(maxWidth, pair.Value.DesiredSize.Width);
                if (!IsPendingMeasurement(pair.Value) && RecordMeasuredHeight(items[idx], idx, pair.Value.DesiredSize.Height))
                {
                    heightsDirty = true;
                }
            }
        }

        if (heightsDirty)
        {
            RecomputePrefixSums(count);
        }

        // If measured heights were shorter than initial estimates, expand realization downward so the viewport never shows a blank gap.
        if (first <= last && windowBottom >= windowTop)
        {
            var expanded = false;
            while (last + 1 < count && _tops[last + 1] < windowBottom)
            {
                last++;
                var container = Realize(last);
                if (container is null)
                {
                    break;
                }
                container.Measure(itemConstraint);
                maxWidth = Math.Max(maxWidth, container.DesiredSize.Width);
                if (!IsPendingMeasurement(container) && RecordMeasuredHeight(items[last], last, container.DesiredSize.Height))
                {
                    expanded = true;
                }
                else
                {
                    // Still advance _tops if we need to check next iteration.
                    expanded = true;
                }
            }
            if (expanded)
            {
                RecomputePrefixSums(count);
            }
        }

        TrimPool();

        _firstRealized = first;
        _lastRealized = last;

        var totalWidth = double.IsFinite(availableSize.Width) ? availableSize.Width : maxWidth;
        var totalHeight = _tops[count];
        return new Size(Math.Max(0, totalWidth), Math.Max(0, totalHeight));
    }

    private static bool IsPendingMeasurement(Control container) =>
        container is ChatThreadMessageView { IsBodyPending: true };

    private bool RecordMeasuredHeight(object? item, int index, double measured)
    {
        var height = double.IsFinite(measured) && measured >= 0 ? measured : 0;
        if (item is not null)
        {
            _measuredHeights[item] = height;
        }
        if (Math.Abs(_heights[index] - height) > 0.01)
        {
            _heights[index] = height;
            return true;
        }
        return false;
    }

    private static bool ShouldKeepRealized(Control control)
    {
        if (control.IsKeyboardFocusWithin)
        {
            return true;
        }
        if (control is ChatThreadMessageView view && view.Classes.Contains(ChatThreadMessageView.PickerOpenPseudoClass))
        {
            return true;
        }
        if (control is ChatThreadTypingView { Row.Leaving: true })
        {
            return true;
        }
        return false;
    }

    private Size MeasureDirectChildren(Size availableSize)
    {
        var width = 0.0;
        var height = 0.0;
        var constraint = new Size(double.IsFinite(availableSize.Width) ? availableSize.Width : double.PositiveInfinity, double.PositiveInfinity);
        foreach (var child in Children)
        {
            if (!child.IsVisible)
            {
                continue;
            }
            child.Measure(constraint);
            width = Math.Max(width, child.DesiredSize.Width);
            height += child.DesiredSize.Height;
        }
        return new Size(double.IsFinite(availableSize.Width) ? availableSize.Width : width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _hasArranged = true;
        if (ItemsControl is null)
        {
            var y = 0.0;
            foreach (var child in Children)
            {
                if (!child.IsVisible)
                {
                    child.Arrange(default);
                    continue;
                }
                var h = child.DesiredSize.Height;
                child.Arrange(new Rect(0, y, finalSize.Width, h));
                y += h;
            }
            return finalSize;
        }

        var count = _heights.Length;
        foreach (var pair in _realized)
        {
            var index = pair.Key;
            if (index >= 0 && index < count)
            {
                pair.Value.Arrange(new Rect(0, _tops[index], finalSize.Width, _heights[index]));
            }
        }
        return finalSize;
    }

    /// <summary>
    /// Cheap, allocation-free height estimate for an unmeasured <see cref="ChatThreadRow"/> matching
    /// <see cref="ChatThreadToken"/> metrics. Once the row is realized, its exact measured height replaces this estimate.
    /// </summary>
    internal static double EstimateItemHeight(object? item, double availableWidth, ChatThread? owner,
        double asciiCharWidth = 8.0, double cjkCharWidth = 14.0)
    {
        switch (item)
        {
            case ChatThreadDayRow day:
                // DayPadding (20 top / 4 bottom, or 4/4 for first) + TypeXS (~16px) label.
                return (day.IsFirst ? 8.0 : 24.0) + 16.0;

            case ChatThreadTypingRow:
                // GroupMargin.Top (14) + TypingHeight (36).
                return 50.0;

            case ChatThreadMessageRow row:
                return EstimateMessageRowHeight(row, availableWidth, owner, asciiCharWidth, cjkCharWidth);

            default:
                return DefaultEstimatedItemHeight;
        }
    }

    private static double EstimateMessageRowHeight(ChatThreadMessageRow row, double availableWidth, ChatThread? owner,
        double asciiCharWidth, double cjkCharWidth)
    {
        var marginTop = row.AfterDay ? 10.0 : row.First ? 14.0 : 2.0;
        var lineHeight = owner?.BubbleLineHeight ?? 19.6;
        var blockSpacing = owner?.BubbleBlockSpacing ?? 8.0;
        var narrowWidth = owner?.NarrowWidth ?? 420.0;
        var maxRatio = availableWidth < narrowWidth
            ? (owner?.StackMaxRatioNarrow ?? 0.84)
            : (owner?.StackMaxRatioWide ?? 0.78);

        var stackLimit = Math.Min(availableWidth * maxRatio, 544.0);
        stackLimit = row.Mine ? Math.Min(stackLimit, availableWidth) : Math.Max(0, Math.Min(stackLimit, availableWidth - 36.0));
        // Reserve 28px react button + 6px line gap + 26px bubble horizontal padding.
        var textWidth = Math.Max(60.0, stackLimit - 60.0);

        var stackHeight = 0.0;
        // PART_ReactionsHost is always IsVisible=true in PART_Stack (even when collapsed to height 0),
        // so PART_Stack always includes one extra StackGap (4px) for it.
        var parts = 1;

        if (row.First)
        {
            // Meta line: TypeXS (~15px) + MetaMargin.Bottom (2px).
            stackHeight += 17.0;
            parts++;
        }

        var linePartsHeight = 0.0;
        var linePartCount = 0;

        var attachments = row.Message.Attachments;
        if (attachments is { Count: > 0 })
        {
            var images = 0;
            var files = 0;
            for (var i = 0; i < attachments.Count; i++)
            {
                if (attachments[i].Kind == ChatAttachmentKind.Image)
                {
                    images++;
                }
                else
                {
                    files++;
                }
            }
            if (images > 0)
            {
                var galleryW = Math.Min(240.0, Math.Max(60.0, stackLimit - 34.0));
                var shown = Math.Min(images, 4);
                var galleryH = shown switch
                {
                    1 => galleryW * 0.75,
                    2 => (galleryW - 3.0) / 2.0,
                    3 => galleryW / 2.0 + 3.0 + (galleryW - 3.0) / 2.0,
                    _ => galleryW
                };
                linePartsHeight += galleryH;
                linePartCount++;
            }
            if (files > 0)
            {
                linePartsHeight += files * 44.0 + Math.Max(0, files - 1) * 4.0;
                linePartCount += files;
            }
        }

        var text = row.Message.Text;
        if (!string.IsNullOrEmpty(text))
        {
            var textHeight = EstimateTextContentHeight(text, textWidth, lineHeight, blockSpacing, asciiCharWidth, cjkCharWidth);
            // BubblePadding: 8px top + 9px bottom = 17px.
            var bubbleHeight = 17.0 + textHeight;
            linePartsHeight += bubbleHeight;
            linePartCount++;
        }

        if (linePartCount > 1)
        {
            linePartsHeight += (linePartCount - 1) * 4.0;
        }

        // Line height is at least the 28px add-reaction button.
        stackHeight += Math.Max(linePartsHeight, 28.0);
        parts++;

        if (row.Message.Reactions is { Count: > 0 })
        {
            stackHeight += 28.0;
        }

        if (row.ShowsStatus || row.Readers.Count > 0)
        {
            // ReceiptsPadding top (1) + MinHeight (16).
            stackHeight += 17.0;
            parts++;
        }

        if (parts > 1)
        {
            stackHeight += (parts - 1) * 4.0;
        }

        return marginTop + stackHeight;
    }

    private static double EstimateTextContentHeight(string text, double textWidth, double lineHeight, double blockSpacing,
        double asciiCharWidth, double cjkCharWidth)
    {
        var span = text.AsSpan();
        var visualLines = 0;
        var blockBreaks = 0;
        var inCodeFence = false;
        var codeFenceLines = 0;
        var codeBlockChrome = 0.0;
        var prevEmpty = false;
        var hasContent = false;
        // Word wrapping leaves trailing slack on each wrapped line.
        var effectiveWidth = Math.Max(40.0, textWidth * 0.90);

        var pos = 0;
        while (pos <= span.Length)
        {
            var nextNl = pos < span.Length ? span[pos..].IndexOf('\n') : -1;
            ReadOnlySpan<char> line;
            if (nextNl < 0)
            {
                line = pos < span.Length ? span[pos..] : ReadOnlySpan<char>.Empty;
                pos = span.Length + 1;
            }
            else
            {
                line = span.Slice(pos, nextNl);
                pos += nextNl + 1;
            }

            if (line.Length > 0 && line[^1] == '\r')
            {
                line = line[..^1];
            }

            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("```".AsSpan(), StringComparison.Ordinal))
            {
                if (!inCodeFence)
                {
                    if (hasContent && !prevEmpty)
                    {
                        blockBreaks++;
                    }
                    inCodeFence = true;
                    codeFenceLines = 0;
                    // Header + code block vertical padding (~48px).
                    codeBlockChrome += 48.0;
                    hasContent = true;
                    prevEmpty = false;
                }
                else
                {
                    inCodeFence = false;
                }
                continue;
            }

            if (inCodeFence)
            {
                // ChatThread defaults to CollapsedLines = 12 for code blocks.
                if (codeFenceLines < 12)
                {
                    codeFenceLines++;
                    visualLines++;
                }
                continue;
            }

            if (trimmed.IsEmpty)
            {
                if (hasContent && !prevEmpty)
                {
                    blockBreaks++;
                }
                prevEmpty = true;
                continue;
            }

            prevEmpty = false;
            hasContent = true;

            // Count visible characters (skip simple Markdown emphasis/code delimiters when estimating width).
            var estimatedPx = 0.0;
            for (var i = 0; i < line.Length; i++)
            {
                var c = line[i];
                if (c is '*' or '`')
                {
                    continue;
                }
                estimatedPx += c > 0x2E7F ? cjkCharWidth : asciiCharWidth;
            }
            var wrapped = Math.Max(1, (int)Math.Ceiling(estimatedPx / effectiveWidth));
            visualLines += wrapped;
        }

        if (visualLines == 0)
        {
            visualLines = 1;
        }
        return visualLines * lineHeight + blockBreaks * blockSpacing + codeBlockChrome;
    }

    private Control? Realize(int index)
    {
        if (_realized.TryGetValue(index, out var existing))
        {
            return existing;
        }
        var generator = ItemContainerGenerator;
        var items = Items;
        if (generator is null || index < 0 || index >= items.Count)
        {
            return null;
        }
        var item = items[index];
        Control control;
        if (!generator.NeedsContainer(item, index, out var recycleKey))
        {
            control = (Control)item!;
            if (!control.IsSet(RecycleKeyProperty))
            {
                generator.PrepareItemContainer(control, control, index);
                AddInternalChild(control);
                control.SetValue(RecycleKeyProperty, s_ownContainer);
                generator.ItemContainerPrepared(control, item, index);
            }
            control.IsVisible = true;
        }
        else if (recycleKey is not null &&
                 _pool is not null &&
                 _pool.TryGetValue(recycleKey, out var stack) &&
                 stack.Count > 0)
        {
            control = stack.Pop();
            control.IsVisible = true;
            generator.PrepareItemContainer(control, item, index);
            generator.ItemContainerPrepared(control, item, index);
            control.InvalidateMeasure();
        }
        else
        {
            control = generator.CreateContainer(item, index, recycleKey);
            control.SetValue(RecycleKeyProperty, recycleKey);
            generator.PrepareItemContainer(control, item, index);
            AddInternalChild(control);
            generator.ItemContainerPrepared(control, item, index);
        }
        _realized[index] = control;
        return control;
    }

    private void Recycle(int index, bool removingFromItems)
    {
        if (!_realized.Remove(index, out var control))
        {
            return;
        }
        control.IsVisible = false;
        var key = control.GetValue(RecycleKeyProperty);
        if (ReferenceEquals(key, s_ownContainer))
        {
            if (removingFromItems)
            {
                control.ClearValue(RecycleKeyProperty);
                RemoveInternalChild(control);
            }
            return;
        }
        ItemContainerGenerator?.ClearItemContainer(control);
        if (key is null)
        {
            RemoveInternalChild(control);
            return;
        }
        _pool ??= new Dictionary<object, Stack<Control>>();
        if (!_pool.TryGetValue(key, out var stack))
        {
            stack = new Stack<Control>();
            _pool.Add(key, stack);
        }
        stack.Push(control);
    }

    private void RecycleAll(bool removingFromItems)
    {
        _scratchIndices.Clear();
        _scratchIndices.AddRange(_realized.Keys);
        foreach (var index in _scratchIndices)
        {
            Recycle(index, removingFromItems);
        }
    }

    private void TrimPool()
    {
        if (_pool is null)
        {
            return;
        }
        var limit = Math.Max(MinPoolLimit, _realized.Count * 2);
        var pooled = 0;
        foreach (var stack in _pool.Values)
        {
            pooled += stack.Count;
        }
        if (pooled <= limit)
        {
            return;
        }
        var toDrop = pooled - limit;
        foreach (var stack in _pool.Values)
        {
            while (toDrop > 0 && stack.Count > 0)
            {
                var control = stack.Pop();
                control.ClearValue(RecycleKeyProperty);
                RemoveInternalChild(control);
                toDrop--;
            }
            if (toDrop <= 0)
            {
                break;
            }
        }
    }

    protected override void OnItemsChanged(IReadOnlyList<object?> items, NotifyCollectionChangedEventArgs e)
    {
        base.OnItemsChanged(items, e);

        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add when e.NewItems is { Count: > 0 } && e.NewStartingIndex >= 0:
            {
                ShiftRealizedKeys(e.NewStartingIndex, e.NewItems.Count);
                break;
            }
            case NotifyCollectionChangedAction.Remove when e.OldItems is { Count: > 0 } && e.OldStartingIndex >= 0:
            {
                var start = e.OldStartingIndex;
                var count = e.OldItems.Count;
                for (var i = 0; i < count; i++)
                {
                    if (e.OldItems[i] is { } oldItem)
                    {
                        _measuredHeights.Remove(oldItem);
                    }
                    Recycle(start + i, removingFromItems: true);
                }
                ShiftRealizedKeys(start + count, -count);
                break;
            }
            case NotifyCollectionChangedAction.Replace when e.OldItems is { Count: > 0 } && e.OldStartingIndex >= 0:
            {
                var start = e.OldStartingIndex;
                var count = e.OldItems.Count;
                for (var i = 0; i < count; i++)
                {
                    if (e.OldItems[i] is { } oldItem)
                    {
                        _measuredHeights.Remove(oldItem);
                    }
                    Recycle(start + i, removingFromItems: true);
                }
                break;
            }
            case NotifyCollectionChangedAction.Move when e.OldItems is { Count: 1 } && e.OldStartingIndex >= 0 && e.NewStartingIndex >= 0:
            {
                MoveRealizedKey(e.OldStartingIndex, e.NewStartingIndex);
                break;
            }
            default:
            {
                _measuredHeights.Clear();
                RecycleAll(removingFromItems: true);
                break;
            }
        }

        InvalidateMeasure();
    }

    private void ShiftRealizedKeys(int fromIndex, int delta)
    {
        if (delta == 0 || _realized.Count == 0)
        {
            return;
        }
        var generator = ItemContainerGenerator;
        _shiftScratch.Clear();
        foreach (var pair in _realized)
        {
            if (pair.Key >= fromIndex)
            {
                _shiftScratch.Add((pair.Key, pair.Key + delta, pair.Value));
            }
        }
        if (_shiftScratch.Count == 0)
        {
            return;
        }
        foreach (var entry in _shiftScratch)
        {
            _realized.Remove(entry.OldIndex);
        }
        foreach (var entry in _shiftScratch)
        {
            _realized[entry.NewIndex] = entry.Container;
            generator?.ItemContainerIndexChanged(entry.Container, entry.OldIndex, entry.NewIndex);
        }
    }

    private void MoveRealizedKey(int oldIndex, int newIndex)
    {
        if (oldIndex == newIndex || _realized.Count == 0)
        {
            return;
        }
        var generator = ItemContainerGenerator;
        _shiftScratch.Clear();
        var min = Math.Min(oldIndex, newIndex);
        var max = Math.Max(oldIndex, newIndex);
        foreach (var pair in _realized)
        {
            var idx = pair.Key;
            if (idx < min || idx > max)
            {
                continue;
            }
            int next;
            if (idx == oldIndex)
            {
                next = newIndex;
            }
            else if (oldIndex < newIndex)
            {
                next = idx - 1;
            }
            else
            {
                next = idx + 1;
            }
            _shiftScratch.Add((idx, next, pair.Value));
        }
        if (_shiftScratch.Count == 0)
        {
            return;
        }
        foreach (var entry in _shiftScratch)
        {
            _realized.Remove(entry.OldIndex);
        }
        foreach (var entry in _shiftScratch)
        {
            _realized[entry.NewIndex] = entry.Container;
            generator?.ItemContainerIndexChanged(entry.Container, entry.OldIndex, entry.NewIndex);
        }
    }

    protected override Control? ScrollIntoView(int index)
    {
        var items = Items;
        if (index < 0 || index >= items.Count)
        {
            return null;
        }
        if (_tops.Length != items.Count + 1)
        {
            RebuildTable(items, Bounds.Width > 0 ? Bounds.Width : 520);
        }
        var container = Realize(index);
        if (container is null)
        {
            return null;
        }
        var width = Bounds.Width > 0 ? Bounds.Width : 520;
        container.Measure(new Size(width, double.PositiveInfinity));
        if (RecordMeasuredHeight(items[index], index, container.DesiredSize.Height))
        {
            RecomputePrefixSums(items.Count);
        }
        container.Arrange(new Rect(0, _tops[index], width, _heights[index]));
        container.BringIntoView();
        return container;
    }

    protected override Control? ContainerFromIndex(int index)
        => _realized.TryGetValue(index, out var control) ? control : null;

    protected override int IndexFromContainer(Control container)
    {
        foreach (var pair in _realized)
        {
            if (ReferenceEquals(pair.Value, container))
            {
                return pair.Key;
            }
        }
        return -1;
    }

    protected override IEnumerable<Control>? GetRealizedContainers() => _realized.Values;

    protected override IInputElement? GetControl(NavigationDirection direction, IInputElement? from, bool wrap)
    {
        var count = Items.Count;
        if (count == 0)
        {
            return null;
        }
        var fromIndex = from is Control control ? IndexFromContainer(control) : -1;
        var target = direction switch
        {
            NavigationDirection.First => 0,
            NavigationDirection.Last => count - 1,
            NavigationDirection.Next or NavigationDirection.Down =>
                fromIndex < 0 ? 0 : fromIndex + 1 < count ? fromIndex + 1 : wrap ? 0 : -1,
            NavigationDirection.Previous or NavigationDirection.Up =>
                fromIndex < 0 ? count - 1 : fromIndex - 1 >= 0 ? fromIndex - 1 : wrap ? count - 1 : -1,
            NavigationDirection.PageDown =>
                fromIndex < 0 ? 0 : Math.Min(count - 1, fromIndex + Math.Max(1, _lastRealized - _firstRealized)),
            NavigationDirection.PageUp =>
                fromIndex < 0 ? count - 1 : Math.Max(0, fromIndex - Math.Max(1, _lastRealized - _firstRealized)),
            _ => -1
        };
        if (target < 0 || target >= count)
        {
            return null;
        }
        return ScrollIntoView(target);
    }
}
