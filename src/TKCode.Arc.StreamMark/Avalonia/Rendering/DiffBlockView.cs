using System.Collections.Immutable;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Avalonia.Utilities;
using StreamMark.Avalonia.Extensions;
using StreamMark.Avalonia.Selection;
using StreamMark.Core.Diff;
using StreamMark.Core.Highlighting;
using StreamMark.Core.Model;

namespace StreamMark.Avalonia.Rendering;

/// <summary>diff 的显示方式。</summary>
public enum DiffViewMode
{
    /// <summary>
    /// 与 GitHub Markdown 中的 <c>```diff</c> 一致（默认）：原样逐行显示，+ 行绿底、- 行红底、<c>@@</c> 行淡蓝底，
    /// 文件头等元数据行为灰色；没有行号、文件标题栏与统计。
    /// </summary>
    Markdown,

    /// <summary>统一视图：旧 / 新两列行号，删除与新增行上下排列。</summary>
    Unified,

    /// <summary>并排视图：左旧右新，删除与新增行配对对齐。</summary>
    Split,
}

/// <summary>
/// <c>```diff</c> / <c>```patch</c> 代码块：解析 unified diff，按文件显示标题与增删统计、区段头、行号、增删背景与行内改动，
/// 支持统一 / 并排两种视图（头部切换，保存在块状态中；宽度不足时并排视图退回统一视图），按文件扩展名语法着色。
/// 整块是一个选区片段，文本为原始 diff；每个显示单元格映射回原始行，复制得到的就是 diff 源码。
/// </summary>
public sealed class DiffBlockView : BlockView
{
    internal const string ModeState = "diff.mode";
    private const double HeaderHeight = 34;

    private readonly IconButton _mode = new();
    private readonly IconButton _copy = new() { Icon = MarkdownIcons.Copy };
    private readonly DiffBodyView _body = new();
    private TextLayout? _title;
    private TextLayout? _stats;
    private string? _titleText;
    private bool _showStats;
    private string? _code;
    private DiffDocument _document = new([]);
    private DispatcherTimer? _copiedTimer;
    private IPen? _framePen;
    private IBrush? _framePenBrush;
    private DiffViewMode _titleMode;
    private string? _titleLanguage;

    public DiffBlockView()
    {
        AddChild(_body);
        AddChild(_mode);
        AddChild(_copy);
        _mode.Click += (_, _) => Mode = Mode == DiffViewMode.Split ? StackedMode : DiffViewMode.Split;
        _copy.Click += async (_, _) => await CopyAsync();
        global::Avalonia.Automation.AutomationProperties.SetName(_copy, "Copy");
    }

    /// <summary>当前选择的显示方式（宽度不足时实际以统一视图显示，见 <see cref="EffectiveMode"/>）。</summary>
    public DiffViewMode Mode
    {
        get => _body.Mode;
        set
        {
            if (_body.Mode == value)
            {
                return;
            }
            _body.Mode = value;
            Context?.State.Set(TopKey, StateKey(ModeState, _body.Key.Segment), value);
            if (Context is not null && Block is not null)
            {
                // 标题随方式变化
                var segment = _body.Key.Segment;
                Update(Context, Block, TopKey, ref segment);
            }
            UpdateModeButton();
            InvalidateMeasure();
        }
    }

    // 从并排视图切回时使用的非并排方式：宿主默认值（默认值本身是并排时用 Markdown 方式）
    private DiffViewMode StackedMode =>
        Context?.Services.CodeBlocks.DiffMode is { } mode && mode != DiffViewMode.Split ? mode : DiffViewMode.Markdown;

    /// <summary>实际使用的显示方式。</summary>
    public DiffViewMode EffectiveMode => _body.EffectiveMode;

    public DiffDocument Document => _document;

    public string Code => _code ?? "";

    private void UpdateModeButton()
    {
        // 图标表示"切换到"的方式
        var target = _body.Mode == DiffViewMode.Split ? StackedMode : DiffViewMode.Split;
        _mode.Icon = target == DiffViewMode.Split ? DiffIcons.Split : DiffIcons.Unified;
        _mode.IsActive = _body.Mode == DiffViewMode.Split;
        if (Context is not null)
        {
            ToolTip.SetTip(_mode, Context.Services.CodeBlocks.DiffModeText(target));
        }
        _mode.InvalidateVisual();
    }

    protected override void OnUpdate(RenderContext context, MarkdownBlock? previous, MarkdownBlock block, int topKey, ref int segment, bool contextChanged)
    {
        var code = (CodeBlock)block;
        var style = context.Style;
        var segmentKey = KeyFor(context, topKey, ref segment);
        var codeChanged = !ReferenceEquals(_code, code.Code) && _code != code.Code;
        if (codeChanged)
        {
            _code = code.Code;
            _document = UnifiedDiff.Parse(code.Code);
        }
        var targetMode = context.State.Get(topKey, StateKey(ModeState, segmentKey.Segment), context.Services.CodeBlocks.DiffMode);
        var modeChanged = _body.Mode != targetMode;
        _body.Mode = targetMode;
        if (contextChanged || previous is null || modeChanged)
        {
            UpdateModeButton();
            _mode.Foreground = style.SecondaryForeground;
            _mode.HoverBackground = style.HoverBackground;
            _copy.Foreground = style.SecondaryForeground;
            _copy.HoverBackground = style.HoverBackground;
        }
        if (contextChanged || previous is null || codeChanged || _titleMode != targetMode || _titleLanguage != code.Language)
        {
            _titleMode = targetMode;
            _titleLanguage = code.Language;
            var files = _document.Files.Length;
            // Markdown 方式与普通代码块一样只显示语言；其它方式显示文件与增删统计
            var plain = _body.Mode == DiffViewMode.Markdown;
            var title = plain ? code.Language ?? "diff" : files switch
            {
                0 => "diff",
                1 when _document.Files[0].DisplayPath is { } path => "diff · " + path,
                _ => $"diff · {files} files",
            };
            _titleText = title;
            _showStats = !plain;
            DisposeHeaderLayouts();
            _title = CreateTitleLayout(title, style);
            _stats = plain ? null : DiffBodyView.StatsLayout(style, _document.Additions, _document.Deletions);
        }
        _body.Set(context, segmentKey, code.Code, _document, topKey, code.IsOpen);
        if (contextChanged || previous is null || codeChanged || modeChanged)
        {
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    private async Task CopyAsync()
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return;
        }
        await global::Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, Code);
        _copy.Icon = MarkdownIcons.Check;
        _copiedTimer?.Stop();
        _copiedTimer = new DispatcherTimer(TimeSpan.FromSeconds(1.5), DispatcherPriority.Normal, (_, _) =>
        {
            _copy.Icon = MarkdownIcons.Copy;
            _copiedTimer?.Stop();
        });
        _copiedTimer.Start();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _mode.Measure(Size.Infinity);
        _copy.Measure(Size.Infinity);
        _body.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : _body.DesiredSize.Width;
        // 底部留出圆角
        return new Size(width, HeaderHeight + _body.DesiredSize.Height + 6);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var x = finalSize.Width - 6;
        x -= _copy.DesiredSize.Width;
        _copy.Arrange(new Rect(x, (HeaderHeight - _copy.DesiredSize.Height) / 2, _copy.DesiredSize.Width, _copy.DesiredSize.Height));
        x -= 2 + _mode.DesiredSize.Width;
        _mode.Arrange(new Rect(x, (HeaderHeight - _mode.DesiredSize.Height) / 2, _mode.DesiredSize.Width, _mode.DesiredSize.Height));
        _body.Arrange(new Rect(0, HeaderHeight, finalSize.Width, _body.DesiredSize.Height));
        return finalSize;
    }

    public override void Render(DrawingContext context)
    {
        if (Context is null)
        {
            return;
        }
        var style = Context.Style;
        var r = style.CornerRadius.TopLeft;
        if (_framePen is null || !ReferenceEquals(_framePenBrush, style.CodeBorderBrush))
        {
            _framePenBrush = style.CodeBorderBrush;
            _framePen = new Pen(style.CodeBorderBrush, 1);
        }
        context.DrawRectangle(style.CodeBackground, _framePen, new Rect(Bounds.Size).Deflate(0.5), r, r);
        if (_title is null && _titleText is not null)
        {
            _title = CreateTitleLayout(_titleText, style);
            _stats = _showStats ? DiffBodyView.StatsLayout(style, _document.Additions, _document.Deletions) : null;
        }
        if (_title is not null)
        {
            _title.Draw(context, new Point(14, (HeaderHeight - _title.Height) / 2));
            if (_stats is not null)
            {
                _stats.Draw(context, new Point(14 + _title.WidthIncludingTrailingWhitespace + 10, (HeaderHeight - _stats.Height) / 2));
            }
        }
    }

    public override IEnumerable<ISelectableSegment> Segments() => [_body];

    private static TextLayout CreateTitleLayout(string title, MarkdownStyle style) =>
        new(title, new Typeface(style.MonospaceFontFamily), style.CodeFontSize * 0.92, style.SecondaryForeground,
            textTrimming: TextTrimming.CharacterEllipsis, maxWidth: 420);

    private void DisposeHeaderLayouts()
    {
        _title?.Dispose();
        _title = null;
        _stats?.Dispose();
        _stats = null;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _copiedTimer?.Stop();
        _copiedTimer = null;
        DisposeHeaderLayouts();
    }
}

internal static class DiffIcons
{
    public static Geometry Split { get; } = Geometry.Parse("M2.5,2.5 L13.5,2.5 L13.5,13.5 L2.5,13.5 Z M8,2.5 L8,13.5");

    public static Geometry Unified { get; } = Geometry.Parse("M2.5,2.5 L13.5,2.5 L13.5,13.5 L2.5,13.5 Z M2.5,8 L13.5,8");
}

/// <summary>diff 的正文：文件标题、区段头与代码行；两种视图共用，负责命中测试与选区绘制。</summary>
public sealed class DiffBodyView : Control, ISelectableSegment
{
    private const int RowsPerStrip = 16;
    private const double MarkerWidth = 16;
    // 标记与正文之间的间距
    private const double TextGap = 4;
    private const double FileRowHeight = 30;
    private static readonly Cursor IbeamCursor = new(StandardCursorType.Ibeam);

    /// <summary>每 16 行共享一个轻量子视觉，流式追加或局部高亮时只重录变化的分条，避免重绘整块长 diff。</summary>
    private sealed class DiffStripVisual(DiffBodyView owner) : Visual
    {
        public int StripIndex { get; set; }

        public bool SetBounds(Rect bounds)
        {
            if (Bounds == bounds)
            {
                return false;
            }
            Bounds = bounds;
            return true;
        }

        public override void Render(DrawingContext context) => owner.RenderStrip(context, StripIndex);
    }

    private enum RowKind : byte
    {
        File,
        Hunk,
        Line,
    }

    /// <summary>Markdown 方式中一行的色调。</summary>
    private enum Tone : byte
    {
        Normal,
        Added,
        Deleted,
        Hunk,
        Meta,
    }

    /// <summary>一个显示单元格：对应原始 diff 中一行的一段（<c>RawStart</c> 起 <c>Text</c> 长）。</summary>
    private sealed class Cell
    {
        public required DiffLine Line;
        public required int RawStart;
        /// <summary>显示的文字（Markdown 方式为整行原文，含 +/- 标记）。</summary>
        public required string Text;
        /// <summary>显示文字相对 <see cref="DiffLine.Text"/> 的偏移（着色与行内改动区间需要右移的列数）。</summary>
        public int Shift;
        public Tone Tone;
        public (int Start, int Length)? Changed;
        public double X;
        public double Width;
    }

    private sealed class Row
    {
        public RowKind Kind;
        public DiffFile? File;
        public DiffHunk? Hunk;
        public Cell? Left;
        public Cell? Right;
        public double Top;
        public double Height;
        public TextLayout? Label;
        public TextLayout? Stats;
        public int RawStart;
    }

    private readonly record struct RowSignature(
        RowKind Kind,
        int RawStart,
        double Top,
        double Height,
        string? LeftText,
        string? RightText,
        (int, int)? LeftChanged,
        (int, int)? RightChanged,
        Tone LeftTone,
        Tone RightTone);

    private static readonly IBrush AddedBackground = new ImmutableSolidColorBrush(Color.FromArgb(0x26, 0x2E, 0xA0, 0x43));
    private static readonly IBrush AddedGutter = new ImmutableSolidColorBrush(Color.FromArgb(0x40, 0x2E, 0xA0, 0x43));
    private static readonly IBrush AddedChange = new ImmutableSolidColorBrush(Color.FromArgb(0x5C, 0x2E, 0xA0, 0x43));
    private static readonly IBrush DeletedBackground = new ImmutableSolidColorBrush(Color.FromArgb(0x26, 0xF8, 0x51, 0x49));
    private static readonly IBrush DeletedGutter = new ImmutableSolidColorBrush(Color.FromArgb(0x40, 0xF8, 0x51, 0x49));
    private static readonly IBrush DeletedChange = new ImmutableSolidColorBrush(Color.FromArgb(0x5C, 0xF8, 0x51, 0x49));
    private static readonly IBrush HunkBackground = new ImmutableSolidColorBrush(Color.FromArgb(0x1F, 0x38, 0x8B, 0xFD));
    private static readonly IBrush EmptySide = new ImmutableSolidColorBrush(Color.FromArgb(0x14, 0x80, 0x80, 0x80));
    internal static readonly IBrush AddedText = new ImmutableSolidColorBrush(Color.FromRgb(0x3F, 0xB9, 0x50));
    internal static readonly IBrush DeletedText = new ImmutableSolidColorBrush(Color.FromRgb(0xF8, 0x51, 0x49));

    private readonly List<Row> _rows = [];
    private readonly List<RowSignature> _rowSignatures = [];
    private readonly List<DiffStripVisual> _strips = [];
    private readonly Dictionary<(int Raw, double Width, int Shift), (string Text, ImmutableArray<HighlightToken> Tokens, (int, int)? Changed, TextLayout Layout)> _layouts = [];
    private readonly Dictionary<(uint Foreground, HighlightFontStyle Style), GenericTextRunProperties> _runProps = [];
    private readonly Dictionary<int, TextLayout> _numberLayouts = [];
    private RenderContext? _context;
    private MarkdownStyle? _cachedStyle;
    private MarkdownStyle? _digitStyle;
    private double _digitWidth;
    private double _cachedNumberWidth;
    private TextLayout? _plusMarker;
    private TextLayout? _minusMarker;
    private IPen? _borderPen;
    private IBrush? _borderPenBrush;
    private DiffDocument _document = new([]);
    private string _text = "";
    private readonly List<int> _lineStarts = [0];
    private DiffHighlightState? _highlight;
    private double _layoutWidth = double.NaN;
    private double _numberWidth;
    private bool _rowsDirty = true;
    private bool _allStripsDirty = true;
    private bool _attached;

    public SegmentKey Key { get; private set; }

    internal DiffHighlightState? HighlightState => _highlight;

    protected override global::Avalonia.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new Automation.TextSegmentAutomationPeer(this, () => _text);

    public string Text => _text;

    public Control View => this;

    public DiffViewMode Mode
    {
        get => field;
        set
        {
            if (field != value)
            {
                field = value;
                _rowsDirty = true;
                _allStripsDirty = true;
                InvalidateMeasure();
                InvalidateVisual();
            }
        }
    }

    public DiffViewMode EffectiveMode { get; private set; }

    internal static TextLayout? StatsLayout(MarkdownStyle style, int additions, int deletions)
    {
        if (additions == 0 && deletions == 0)
        {
            return null;
        }
        var text = $"+{additions} −{deletions}";
        var plus = text.IndexOf(' ');
        var typeface = new Typeface(style.MonospaceFontFamily, FontStyle.Normal, FontWeight.SemiBold);
        var size = style.CodeFontSize * 0.88;
        return new TextLayout(text, typeface, size, AddedText, textStyleOverrides:
        [
            new ValueSpan<TextRunProperties>(plus + 1, text.Length - plus - 1, new GenericTextRunProperties(typeface, size, foregroundBrush: DeletedText)),
        ]);
    }

    internal void Set(RenderContext context, SegmentKey key, string code, DiffDocument document, int blockKey, bool isOpen = false)
    {
        var contextChanged = !ReferenceEquals(_context, context);
        if (_context is not null && contextChanged)
        {
            _context.Selection.Changed -= OnSelectionChanged;
        }
        if (contextChanged && _attached)
        {
            context.Selection.Changed += OnSelectionChanged;
        }
        if (_context is null || !ReferenceEquals(_context.Style, context.Style))
        {
            DisposeLayouts();
            _runProps.Clear();
            _cachedStyle = null;
            _digitStyle = null;
            _allStripsDirty = true;
        }
        _context = context;
        Key = key;
        var docChanged = !ReferenceEquals(_document, document);
        if (docChanged)
        {
            var prevText = _text;
            _document = document;
            _text = code;
            UpdateLineStarts(prevText, code);
            _rowsDirty = true;
        }
        var highlight = DiffHighlightState.For(context, blockKey, key.Segment);
        if (!ReferenceEquals(_highlight, highlight))
        {
            if (_highlight is not null)
            {
                _highlight.Updated -= OnHighlightUpdated;
            }
            _highlight = highlight;
            if (_attached)
            {
                highlight.Updated += OnHighlightUpdated;
            }
        }
        highlight.Request(code, document, isOpen);
        if (contextChanged || docChanged || _rowsDirty)
        {
            InvalidateMeasure();
        }
    }

    private void UpdateLineStarts(string prevText, string code)
    {
        var span = code.AsSpan();
        var from = 0;
        if (prevText.Length > 0 && code.Length >= prevText.Length
            && span[..prevText.Length].SequenceEqual(prevText.AsSpan())
            && _lineStarts.Count > 0)
        {
            from = _lineStarts[^1];
        }
        else
        {
            _lineStarts.Clear();
            _lineStarts.Add(0);
        }
        var rest = span[from..];
        int nl;
        while ((nl = rest.IndexOf('\n')) >= 0)
        {
            from += nl + 1;
            _lineStarts.Add(from);
            rest = span[from..];
        }
    }

    private void OnSelectionChanged()
    {
        InvalidateAllStrips();
    }

    private void OnHighlightUpdated()
    {
        // CellLayout 按每行 Token 对比决定是否重建 TextLayout，未变化的行继续复用缓存
        InvalidateMeasure();
    }

    private int RawLineStart(int raw) => raw >= 0 && raw < _lineStarts.Count ? _lineStarts[raw] : _text.Length;

    // ---- 行结构 ----

    private void BuildRows(double width)
    {
        DisposeRowLabels();
        _rows.Clear();
        if (_context is null)
        {
            return;
        }
        var style = _context.Style;
        var options = _context.Services.CodeBlocks;
        var prevMode = EffectiveMode;
        EffectiveMode = Mode switch
        {
            DiffViewMode.Split when width >= options.DiffSplitMinWidth => DiffViewMode.Split,
            DiffViewMode.Markdown => DiffViewMode.Markdown,
            // 并排视图放不下时退回宿主默认的非并排方式
            DiffViewMode.Split => options.DiffMode == DiffViewMode.Unified ? DiffViewMode.Unified : DiffViewMode.Markdown,
            _ => DiffViewMode.Unified,
        };
        if (prevMode != EffectiveMode)
        {
            _allStripsDirty = true;
        }
        if (EffectiveMode == DiffViewMode.Markdown)
        {
            BuildMarkdownRows();
            _rowsDirty = false;
            return;
        }
        var maxNumber = 1;
        foreach (var file in _document.Files)
        {
            foreach (var hunk in file.Hunks)
            {
                foreach (var line in hunk.Lines)
                {
                    maxNumber = Math.Max(maxNumber, Math.Max(line.OldNumber ?? 0, line.NewNumber ?? 0));
                }
            }
        }
        if (!ReferenceEquals(_digitStyle, style))
        {
            using var digitProbe = new TextLayout("0", new Typeface(style.MonospaceFontFamily), style.CodeFontSize * 0.9, null);
            _digitWidth = digitProbe.WidthIncludingTrailingWhitespace;
            _digitStyle = style;
        }
        var prevNumberWidth = _numberWidth;
        var digits = 1;
        for (var n = maxNumber; n >= 10; n /= 10)
        {
            digits++;
        }
        _numberWidth = Math.Ceiling(_digitWidth * Math.Max(2, digits)) + 16;
        if (!prevNumberWidth.Equals(_numberWidth))
        {
            _allStripsDirty = true;
        }

        var showFiles = _document.Files.Length > 1;
        foreach (var file in _document.Files)
        {
            if (showFiles)
            {
                _rows.Add(new Row { Kind = RowKind.File, File = file, RawStart = RawLineStart(file.RawLine) });
            }
            foreach (var hunk in file.Hunks)
            {
                if (hunk.Header.Length > 0)
                {
                    _rows.Add(new Row { Kind = RowKind.Hunk, Hunk = hunk, RawStart = RawLineStart(hunk.RawLine) });
                }
                var split = DiffLayout.Split(hunk);
                var changed = ChangedRanges(split);
                if (EffectiveMode == DiffViewMode.Split)
                {
                    foreach (var pair in split)
                    {
                        _rows.Add(new Row
                        {
                            Kind = RowKind.Line,
                            Left = pair.Left is { } l ? NewCell(l, changed) : null,
                            Right = pair.Right is { } r ? NewCell(r, changed) : null,
                        });
                    }
                }
                else
                {
                    foreach (var line in hunk.Lines)
                    {
                        _rows.Add(new Row { Kind = RowKind.Line, Left = NewCell(line, changed) });
                    }
                }
            }
        }
        _rowsDirty = false;
    }

    // Markdown 方式：原始 diff 逐行显示（与 GitHub 的 ```diff 代码块相同），解析结果只用于着色与行内改动
    private void BuildMarkdownRows()
    {
        var lines = new Dictionary<int, DiffLine>();
        var hunks = new HashSet<int>();
        var changed = new Dictionary<int, (int, int)>();
        foreach (var file in _document.Files)
        {
            foreach (var hunk in file.Hunks)
            {
                if (hunk.Header.Length > 0)
                {
                    hunks.Add(hunk.RawLine);
                }
                foreach (var line in hunk.Lines)
                {
                    lines[line.RawLine] = line;
                }
                foreach (var pair in ChangedRanges(hunk))
                {
                    changed[pair.Key] = pair.Value;
                }
            }
        }
        var count = _lineStarts.Count;
        // 以换行结尾时最后一个"行"是空的
        if (count > 1 && _lineStarts[^1] == _text.Length)
        {
            count--;
        }
        for (var raw = 0; raw < count; raw++)
        {
            var start = _lineStarts[raw];
            var end = raw + 1 < _lineStarts.Count ? _lineStarts[raw + 1] - 1 : _text.Length;
            var text = _text[start..Math.Max(start, end)].TrimEnd('\r');
            DiffLine line;
            Tone tone;
            if (lines.TryGetValue(raw, out var parsed))
            {
                line = parsed;
                tone = parsed.Kind switch
                {
                    DiffLineKind.Added => Tone.Added,
                    DiffLineKind.Deleted => Tone.Deleted,
                    DiffLineKind.NoNewline => Tone.Meta,
                    _ => Tone.Normal,
                };
            }
            else
            {
                line = new DiffLine(DiffLineKind.Context, null, null, text, raw, 0);
                tone = hunks.Contains(raw) ? Tone.Hunk : Tone.Meta;
            }
            _rows.Add(new Row
            {
                Kind = RowKind.Line,
                Left = new Cell
                {
                    Line = line,
                    Text = text,
                    Shift = line.TextStart,
                    Tone = tone,
                    RawStart = start,
                    Changed = changed.TryGetValue(raw, out var range) ? range : null,
                },
            });
        }
    }

    private Cell NewCell(DiffLine line, Dictionary<int, (int, int)> changed) => new()
    {
        Line = line,
        Text = line.Text,
        RawStart = RawLineStart(line.RawLine) + line.TextStart,
        Changed = changed.TryGetValue(line.RawLine, out var range) ? range : null,
    };

    // 配对的删除 / 新增行之间的行内改动
    private static Dictionary<int, (int, int)> ChangedRanges(DiffHunk hunk) => ChangedRanges(DiffLayout.Split(hunk));

    private static Dictionary<int, (int, int)> ChangedRanges(ImmutableArray<SplitRow> split)
    {
        var result = new Dictionary<int, (int, int)>();
        foreach (var pair in split)
        {
            if (pair is { Left: { Kind: DiffLineKind.Deleted } left, Right: { Kind: DiffLineKind.Added } right }
                && DiffLayout.ChangedRanges(left.Text, right.Text) is { } ranges)
            {
                if (ranges.Old.Length > 0)
                {
                    result[left.RawLine] = ranges.Old;
                }
                if (ranges.New.Length > 0)
                {
                    result[right.RawLine] = ranges.New;
                }
            }
        }
        return result;
    }

    private GenericTextRunProperties RunPropertiesFor(MarkdownStyle style, uint foreground, HighlightFontStyle fontStyle)
    {
        var key = (foreground, fontStyle);
        if (!_runProps.TryGetValue(key, out var props))
        {
            var brush = foreground == 0 ? style.Foreground : BrushCache.Get(foreground);
            var face = new Typeface(style.MonospaceFontFamily,
                fontStyle.HasFlag(HighlightFontStyle.Italic) ? FontStyle.Italic : FontStyle.Normal,
                fontStyle.HasFlag(HighlightFontStyle.Bold) ? FontWeight.Bold : FontWeight.Normal);
            props = new GenericTextRunProperties(face, style.CodeFontSize, foregroundBrush: brush);
            _runProps[key] = props;
        }
        return props;
    }

    private TextLayout CellLayout(Cell cell, double width) => CellLayout(cell, width, out _);

    private TextLayout CellLayout(Cell cell, double width, out bool rebuilt)
    {
        var style = _context!.Style;
        // 元数据行（文件头、区段头）不着色
        var tokens = cell.Tone is Tone.Meta or Tone.Hunk ? default : _highlight?.TokensFor(cell.Line.RawLine) ?? default;
        var key = (cell.Line.RawLine, Math.Round(width, 1), cell.Shift);
        if (_layouts.TryGetValue(key, out var cached))
        {
            if (cached.Text == cell.Text && cached.Changed == cell.Changed && SameTokens(cached.Tokens, tokens))
            {
                rebuilt = false;
                return cached.Layout;
            }
            cached.Layout.Dispose();
        }
        rebuilt = true;
        var typeface = new Typeface(style.MonospaceFontFamily);
        List<ValueSpan<TextRunProperties>>? overrides = null;
        var text = cell.Text;
        var shift = cell.Shift;
        if (!tokens.IsDefaultOrEmpty)
        {
            overrides = new List<ValueSpan<TextRunProperties>>(tokens.Length);
            foreach (var token in tokens)
            {
                var tokenStart = token.Start + shift;
                if (tokenStart >= text.Length)
                {
                    break;
                }
                if (token.Foreground == 0 && token.Style == HighlightFontStyle.None)
                {
                    continue;
                }
                overrides.Add(new ValueSpan<TextRunProperties>(tokenStart, Math.Min(token.Length, text.Length - tokenStart), RunPropertiesFor(style, token.Foreground, token.Style)));
            }
        }
        var foreground = cell.Line.Kind == DiffLineKind.NoNewline || cell.Tone is Tone.Meta or Tone.Hunk ? style.SecondaryForeground : style.Foreground;
        var layout = new TextLayout(text.Length == 0 ? " " : text, typeface, style.CodeFontSize, foreground,
            textWrapping: TextWrapping.Wrap, maxWidth: Math.Max(1, width), lineHeight: style.CodeLineHeight, textStyleOverrides: overrides);
        _layouts[key] = (text, tokens, cell.Changed, layout);
        return layout;
    }

    private static bool SameTokens(ImmutableArray<HighlightToken> a, ImmutableArray<HighlightToken> b)
    {
        if (a == b)
        {
            return true;
        }
        if (a.IsDefault || b.IsDefault || a.Length != b.Length)
        {
            return false;
        }
        for (var i = 0; i < a.Length; i++)
        {
            if (a[i] != b[i])
            {
                return false;
            }
        }
        return true;
    }

    // ---- 布局 ----

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_context is null)
        {
            return default;
        }
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : 720;
        var widthChanged = !width.Equals(_layoutWidth);
        if (_rowsDirty || widthChanged)
        {
            BuildRows(width);
            _layoutWidth = width;
            if (widthChanged)
            {
                _allStripsDirty = true;
            }
        }
        var style = _context.Style;
        double y = 0;
        var dirtyRowStart = int.MaxValue;
        var dirtyRowEnd = -1;
        for (var i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            row.Top = y;
            var cellRebuilt = false;
            switch (row.Kind)
            {
                case RowKind.File:
                    if (row.Label is null || widthChanged)
                    {
                        row.Label?.Dispose();
                        row.Label = new TextLayout(row.File!.DisplayPath ?? "(unknown)", new Typeface(style.MonospaceFontFamily, FontStyle.Normal, FontWeight.SemiBold),
                            style.CodeFontSize * 0.92, style.Foreground, textTrimming: TextTrimming.PathSegmentEllipsis, maxWidth: Math.Max(1, width - 140));
                        row.Stats?.Dispose();
                        row.Stats = StatsLayout(style, row.File!.Additions, row.File.Deletions);
                        cellRebuilt = true;
                    }
                    row.Height = FileRowHeight;
                    break;
                case RowKind.Hunk:
                    if (row.Label is null || widthChanged)
                    {
                        row.Label?.Dispose();
                        row.Label = new TextLayout(row.Hunk!.Header, new Typeface(style.MonospaceFontFamily), style.CodeFontSize * 0.92, style.SecondaryForeground,
                            textWrapping: TextWrapping.Wrap, maxWidth: Math.Max(1, width - 28), lineHeight: style.CodeLineHeight);
                        cellRebuilt = true;
                    }
                    row.Height = row.Label.Height + 4;
                    break;
                default:
                    var height = style.CodeLineHeight;
                    if (EffectiveMode == DiffViewMode.Markdown && row.Left is { } plainCell)
                    {
                        // 与普通代码块相同的左右内边距
                        plainCell.X = 14;
                        plainCell.Width = Math.Max(1, width - 28);
                        height = Math.Max(height, CellLayout(plainCell, plainCell.Width, out var r0).Height);
                        cellRebuilt |= r0;
                    }
                    else if (EffectiveMode == DiffViewMode.Split)
                    {
                        var half = width / 2;
                        var textWidth = half - _numberWidth - MarkerWidth - TextGap - 8;
                        if (row.Left is { } left)
                        {
                            left.X = _numberWidth + MarkerWidth + TextGap;
                            left.Width = textWidth;
                            height = Math.Max(height, CellLayout(left, textWidth, out var rl).Height);
                            cellRebuilt |= rl;
                        }
                        if (row.Right is { } right)
                        {
                            right.X = half + _numberWidth + MarkerWidth + TextGap;
                            right.Width = textWidth;
                            height = Math.Max(height, CellLayout(right, textWidth, out var rr).Height);
                            cellRebuilt |= rr;
                        }
                    }
                    else if (row.Left is { } cell)
                    {
                        var textWidth = width - _numberWidth * 2 - MarkerWidth - TextGap - 8;
                        cell.X = _numberWidth * 2 + MarkerWidth + TextGap;
                        cell.Width = textWidth;
                        height = Math.Max(height, CellLayout(cell, textWidth, out var rc).Height);
                        cellRebuilt |= rc;
                    }
                    row.Height = height;
                    break;
            }
            var sig = new RowSignature(row.Kind, row.RawStart, row.Top, row.Height, row.Left?.Text, row.Right?.Text,
                row.Left?.Changed, row.Right?.Changed, row.Left?.Tone ?? Tone.Normal, row.Right?.Tone ?? Tone.Normal);
            if (cellRebuilt || i >= _rowSignatures.Count || _rowSignatures[i] != sig)
            {
                if (i < dirtyRowStart)
                {
                    dirtyRowStart = i;
                }
                dirtyRowEnd = i;
                if (i < _rowSignatures.Count)
                {
                    _rowSignatures[i] = sig;
                }
                else
                {
                    _rowSignatures.Add(sig);
                }
            }
            y += row.Height;
        }
        if (_rowSignatures.Count > _rows.Count)
        {
            if (_rows.Count < dirtyRowStart)
            {
                dirtyRowStart = _rows.Count;
            }
            dirtyRowEnd = Math.Max(dirtyRowEnd, _rows.Count);
            _rowSignatures.RemoveRange(_rows.Count, _rowSignatures.Count - _rows.Count);
        }
        SyncStrips(Math.Max(1, width), y, dirtyRowStart, dirtyRowEnd);
        return new Size(width, y);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var width = Math.Max(1, finalSize.Width);
        for (var s = 0; s < _strips.Count; s++)
        {
            var b = _strips[s].Bounds;
            if (!b.Width.Equals(width))
            {
                _strips[s].SetBounds(new Rect(b.X, b.Y, width, b.Height));
            }
        }
        return finalSize;
    }

    private void SyncStrips(double width, double totalHeight, int dirtyRowStart, int dirtyRowEnd)
    {
        var stripCount = (_rows.Count + RowsPerStrip - 1) / RowsPerStrip;
        while (_strips.Count > stripCount)
        {
            VisualChildren.Remove(_strips[^1]);
            _strips.RemoveAt(_strips.Count - 1);
        }
        while (_strips.Count < stripCount)
        {
            var strip = new DiffStripVisual(this) { StripIndex = _strips.Count };
            _strips.Add(strip);
            VisualChildren.Add(strip);
        }
        for (var s = 0; s < stripCount; s++)
        {
            var firstRow = s * RowsPerStrip;
            var lastRow = Math.Min(_rows.Count, firstRow + RowsPerStrip) - 1;
            var stripTop = _rows[firstRow].Top;
            var stripBottom = lastRow + 1 < _rows.Count ? _rows[lastRow + 1].Top : totalHeight;
            var strip = _strips[s];
            strip.StripIndex = s;
            var boundsChanged = strip.SetBounds(new Rect(0, stripTop, width, Math.Max(1, stripBottom - stripTop)));
            if (_allStripsDirty || boundsChanged || (dirtyRowStart <= dirtyRowEnd && lastRow >= dirtyRowStart && firstRow <= dirtyRowEnd))
            {
                strip.InvalidateVisual();
            }
        }
        _allStripsDirty = false;
    }

    private void InvalidateAllStrips()
    {
        for (var s = 0; s < _strips.Count; s++)
        {
            _strips[s].InvalidateVisual();
        }
    }

    // ---- 绘制 ----

    public override void Render(DrawingContext context)
    {
        // 行内容由各 DiffStripVisual 分条绘制；自身仅画透明命中区域
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
    }

    internal void RenderStrip(DrawingContext context, int stripIndex)
    {
        if (_context is null)
        {
            return;
        }
        var first = stripIndex * RowsPerStrip;
        if (first >= _rows.Count)
        {
            return;
        }
        var end = Math.Min(_rows.Count, first + RowsPerStrip);
        var stripTop = _rows[first].Top;
        var style = _context.Style;
        var width = Bounds.Width > 0 ? Bounds.Width : _layoutWidth;
        var selected = _context.Selection.GetSegmentRange(Key, _text.Length);
        List<(int Start, int End, bool Current)>? highlights = null;
        if (_context.Selection.HasHighlights)
        {
            foreach (var h in _context.Selection.GetHighlights(Key, _text.Length))
            {
                (highlights ??= []).Add(h);
            }
        }
        if (_borderPen is null || !ReferenceEquals(_borderPenBrush, style.CodeBorderBrush))
        {
            _borderPenBrush = style.CodeBorderBrush;
            _borderPen = new Pen(style.CodeBorderBrush, 1);
        }
        if (!ReferenceEquals(_cachedStyle, style) || !_cachedNumberWidth.Equals(_numberWidth))
        {
            _cachedStyle = style;
            _cachedNumberWidth = _numberWidth;
            DisposeNumberAndMarkerLayouts();
        }
        var numberTypeface = new Typeface(style.MonospaceFontFamily);
        var numberSize = style.CodeFontSize * 0.9;
        for (var i = first; i < end; i++)
        {
            var row = _rows[i];
            var localTop = row.Top - stripTop;
            switch (row.Kind)
            {
                case RowKind.File:
                    context.FillRectangle(style.TableHeaderBackground, new Rect(0, localTop, width, row.Height));
                    context.DrawLine(_borderPen, new Point(0, localTop + 0.5), new Point(width, localTop + 0.5));
                    row.Label!.Draw(context, new Point(14, localTop + (row.Height - row.Label.Height) / 2));
                    row.Stats?.Draw(context, new Point(width - row.Stats.WidthIncludingTrailingWhitespace - 14, localTop + (row.Height - row.Stats.Height) / 2));
                    break;
                case RowKind.Hunk:
                    context.FillRectangle(HunkBackground, new Rect(0, localTop, width, row.Height));
                    row.Label!.Draw(context, new Point(14, localTop + 2));
                    break;
                default:
                    if (EffectiveMode == DiffViewMode.Markdown && row.Left is { } plainCell)
                    {
                        var background = plainCell.Tone switch
                        {
                            Tone.Added => AddedBackground,
                            Tone.Deleted => DeletedBackground,
                            Tone.Hunk => HunkBackground,
                            _ => null,
                        };
                        if (background is not null)
                        {
                            context.FillRectangle(background, new Rect(0, localTop, width, row.Height));
                        }
                        DrawCell(context, plainCell, localTop, selected, highlights);
                    }
                    else if (EffectiveMode == DiffViewMode.Split)
                    {
                        var half = width / 2;
                        DrawSide(context, row.Left, 0, half, localTop, row.Height, numberTypeface, numberSize, selected, highlights, left: true);
                        DrawSide(context, row.Right, half, half, localTop, row.Height, numberTypeface, numberSize, selected, highlights, left: false);
                        context.DrawLine(_borderPen, new Point(Math.Round(half) + 0.5, localTop), new Point(Math.Round(half) + 0.5, localTop + row.Height));
                    }
                    else if (row.Left is { } cell)
                    {
                        var (background, gutter) = Backgrounds(cell.Line.Kind);
                        if (background is not null)
                        {
                            context.FillRectangle(background, new Rect(0, localTop, width, row.Height));
                            context.FillRectangle(gutter!, new Rect(0, localTop, _numberWidth * 2, row.Height));
                        }
                        DrawNumber(context, cell.Line.OldNumber, 0, localTop, numberTypeface, numberSize, style);
                        DrawNumber(context, cell.Line.NewNumber, _numberWidth, localTop, numberTypeface, numberSize, style);
                        DrawMarker(context, cell.Line.Kind, _numberWidth * 2, localTop, style);
                        DrawCell(context, cell, localTop, selected, highlights);
                    }
                    break;
            }
        }
    }

    private void DrawSide(DrawingContext context, Cell? cell, double x, double width, double localTop, double rowHeight, Typeface typeface, double size, (int Start, int End)? selected, List<(int Start, int End, bool Current)>? highlights, bool left)
    {
        var style = _context!.Style;
        if (cell is null)
        {
            // 另一侧没有对应行：浅灰底
            context.FillRectangle(EmptySide, new Rect(x, localTop, width, rowHeight));
            return;
        }
        var (background, gutter) = Backgrounds(cell.Line.Kind);
        if (background is not null)
        {
            context.FillRectangle(background, new Rect(x, localTop, width, rowHeight));
            context.FillRectangle(gutter!, new Rect(x, localTop, _numberWidth, rowHeight));
        }
        DrawNumber(context, left ? cell.Line.OldNumber : cell.Line.NewNumber, x, localTop, typeface, size, style);
        DrawMarker(context, cell.Line.Kind, x + _numberWidth, localTop, style);
        DrawCell(context, cell, localTop, selected, highlights);
    }

    private static (IBrush? Background, IBrush? Gutter) Backgrounds(DiffLineKind kind) => kind switch
    {
        DiffLineKind.Added => (AddedBackground, AddedGutter),
        DiffLineKind.Deleted => (DeletedBackground, DeletedGutter),
        _ => (null, null),
    };

    private void DrawNumber(DrawingContext context, int? number, double x, double top, Typeface typeface, double size, MarkdownStyle style)
    {
        if (number is not { } n)
        {
            return;
        }
        if (!_numberLayouts.TryGetValue(n, out var layout))
        {
            layout = new TextLayout(n.ToString(), typeface, size, style.SecondaryForeground, TextAlignment.Right, maxWidth: _numberWidth - 10, lineHeight: style.CodeLineHeight);
            _numberLayouts[n] = layout;
        }
        layout.Draw(context, new Point(x + 2, top));
    }

    private void DrawMarker(DrawingContext context, DiffLineKind kind, double x, double top, MarkdownStyle style)
    {
        TextLayout? layout;
        if (kind == DiffLineKind.Added)
        {
            layout = _plusMarker ??= new TextLayout("+", new Typeface(style.MonospaceFontFamily), style.CodeFontSize, AddedText, lineHeight: style.CodeLineHeight);
        }
        else if (kind == DiffLineKind.Deleted)
        {
            layout = _minusMarker ??= new TextLayout("−", new Typeface(style.MonospaceFontFamily), style.CodeFontSize, DeletedText, lineHeight: style.CodeLineHeight);
        }
        else
        {
            return;
        }
        layout.Draw(context, new Point(x + (MarkerWidth - layout.WidthIncludingTrailingWhitespace) / 2, top));
    }

    private void DrawCell(DrawingContext context, Cell cell, double top, (int Start, int End)? selected, List<(int Start, int End, bool Current)>? highlights)
    {
        var layout = CellLayout(cell, cell.Width);
        var origin = new Point(cell.X, top);
        // 行内改动：更深的底色
        if (cell.Changed is { } changed && changed.Length > 0)
        {
            var brush = cell.Line.Kind == DiffLineKind.Added ? AddedChange : DeletedChange;
            foreach (var rect in layout.HitTestTextRange(changed.Start + cell.Shift, changed.Length))
            {
                context.FillRectangle(brush, rect.Translate(origin), 2);
            }
        }
        if (highlights is not null)
        {
            foreach (var (hs, he, current) in highlights)
            {
                var s0 = Math.Max(hs, cell.RawStart) - cell.RawStart;
                var e0 = Math.Min(he, cell.RawStart + cell.Text.Length) - cell.RawStart;
                if (e0 > s0)
                {
                    var brush = current ? _context!.Style.SearchCurrentBackground : _context!.Style.SearchHighlightBackground;
                    foreach (var rect in layout.HitTestTextRange(s0, e0 - s0))
                    {
                        context.FillRectangle(brush, rect.Translate(origin), 2);
                    }
                }
            }
        }
        if (selected is { } range)
        {
            var s = Math.Max(range.Start, cell.RawStart) - cell.RawStart;
            var e = Math.Min(range.End, cell.RawStart + cell.Text.Length) - cell.RawStart;
            if (e > s)
            {
                foreach (var rect in layout.HitTestTextRange(s, e - s))
                {
                    context.FillRectangle(_context!.Style.SelectionBackground, rect.Translate(origin));
                }
            }
            else if (range.Start <= cell.RawStart && range.End > cell.RawStart + cell.Text.Length && cell.Text.Length == 0)
            {
                context.FillRectangle(_context!.Style.SelectionBackground, new Rect(origin, new Size(_context.Style.CodeFontSize * 0.5, layout.Height)));
            }
        }
        layout.Draw(context, origin);
    }

    // ---- ISelectableSegment ----

    public int HitTest(Point point)
    {
        if (_rows.Count == 0)
        {
            return 0;
        }
        // 二分查找所在行（O(log N)）
        int lo = 0, hi = _rows.Count - 1, idx = 0;
        while (lo <= hi)
        {
            var mid = (lo + hi) >>> 1;
            if (_rows[mid].Top <= point.Y)
            {
                idx = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }
        var row = _rows[idx];
        if (row.Kind != RowKind.Line)
        {
            return row.RawStart;
        }
        var cell = row.Left;
        if (EffectiveMode == DiffViewMode.Split && (point.X >= Bounds.Width / 2 || cell is null))
        {
            cell = row.Right ?? row.Left;
        }
        if (cell is null)
        {
            return 0;
        }
        var layout = CellLayout(cell, cell.Width);
        var hit = layout.HitTestPoint(new Point(point.X - cell.X, Math.Max(0, point.Y - row.Top)));
        return cell.RawStart + Math.Clamp(hit.TextPosition, 0, cell.Text.Length);
    }

    public Rect GetCharacterBounds(int offset)
    {
        for (var i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            if (row.Left is { } left && offset >= left.RawStart && offset <= left.RawStart + left.Text.Length)
            {
                var rect = CellLayout(left, left.Width).HitTestTextPosition(offset - left.RawStart);
                return rect.Translate(new Vector(left.X, row.Top));
            }
            if (row.Right is { } right && offset >= right.RawStart && offset <= right.RawStart + right.Text.Length)
            {
                var rect = CellLayout(right, right.Width).HitTestTextPosition(offset - right.RawStart);
                return rect.Translate(new Vector(right.X, row.Top));
            }
        }
        return default;
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        Cursor = IbeamCursor;
    }

    private void DisposeRowLabels()
    {
        for (var i = 0; i < _rows.Count; i++)
        {
            _rows[i].Label?.Dispose();
            _rows[i].Label = null;
            _rows[i].Stats?.Dispose();
            _rows[i].Stats = null;
        }
    }

    private void DisposeNumberAndMarkerLayouts()
    {
        foreach (var layout in _numberLayouts.Values)
        {
            layout.Dispose();
        }
        _numberLayouts.Clear();
        _plusMarker?.Dispose();
        _plusMarker = null;
        _minusMarker?.Dispose();
        _minusMarker = null;
    }

    private void DisposeLayouts()
    {
        foreach (var entry in _layouts.Values)
        {
            entry.Layout.Dispose();
        }
        _layouts.Clear();
        DisposeNumberAndMarkerLayouts();
        DisposeRowLabels();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        if (_context is not null)
        {
            _context.Selection.Changed += OnSelectionChanged;
        }
        if (_highlight is not null)
        {
            _highlight.Updated += OnHighlightUpdated;
            _allStripsDirty = true;
            InvalidateMeasure();
        }
        else if (_rowsDirty && _context is not null)
        {
            _allStripsDirty = true;
            InvalidateMeasure();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        if (_context is not null)
        {
            _context.Selection.Changed -= OnSelectionChanged;
        }
        if (_highlight is not null)
        {
            _highlight.Updated -= OnHighlightUpdated;
        }
        DisposeLayouts();
        _rowSignatures.Clear();
        _rowsDirty = true;
        _allStripsDirty = true;
        _layoutWidth = double.NaN;
        InvalidateMeasure();
    }
}

/// <summary>
/// diff 的语法着色（块状态中共享）：每个文件按扩展名选语言，旧侧（上下文 + 删除）与新侧（上下文 + 新增）分别着色，
/// 结果按原始行号保存。后台计算，同一时刻最多一个任务，期间到达的新文本合并为一次；各文件两侧的增量会话跨帧复用。
/// </summary>
internal sealed class DiffHighlightState : IDisposable
{
    private static readonly TimeSpan HighlightThrottle = TimeSpan.FromMilliseconds(40);

    private readonly SyncLock _lock = new();
    private readonly ISyntaxHighlighter? _highlighter;
    private readonly HighlightThemeKind _theme;
    // 仅由后台单工作线程读写：按 (文件标识, 是否旧侧) 复用增量高亮会话与暂存集合
    private readonly Dictionary<(string FileKey, bool IsOld), (string Language, IHighlightSession Session)> _sessions = [];
    private readonly System.Text.StringBuilder _joinBuffer = new();
    private readonly List<DiffLine> _oldSide = [];
    private readonly List<DiffLine> _newSide = [];
    private readonly HashSet<(string, bool)> _activeKeys = [];
    private Dictionary<int, ImmutableArray<HighlightToken>> _tokens = [];
    private (string Code, DiffDocument Document)? _pending;
    private bool _pendingOpen;
    private CancellationTokenSource? _throttleCts;
    private long _lastHighlightTimestamp;
    private bool _running;
    private bool _disposed;
    private string? _requested;

    private DiffHighlightState(ISyntaxHighlighter? highlighter, HighlightThemeKind theme)
    {
        _highlighter = highlighter;
        _theme = theme;
    }

    public event Action? Updated;

    public static DiffHighlightState For(RenderContext context, int blockKey, int segment = 0)
    {
        var highlighter = context.Plugins.Highlighter;
        var theme = context.Style.HighlightTheme;
        var stateKey = BlockView.StateKey("diff.highlight", segment);
        var existing = context.State.Get<DiffHighlightState?>(blockKey, stateKey, null);
        if (existing is not null && ReferenceEquals(existing._highlighter, highlighter) && existing._theme == theme)
        {
            return existing;
        }
        existing?.Dispose();
        var state = new DiffHighlightState(highlighter, theme);
        context.State.Set(blockKey, stateKey, state);
        return state;
    }

    public ImmutableArray<HighlightToken> TokensFor(int rawLine) => _tokens.GetValueOrDefault(rawLine);

    public void Request(string code, DiffDocument document, bool isOpen = false)
    {
        if (_highlighter is null)
        {
            return;
        }
        if (code == _requested)
        {
            if (!isOpen)
            {
                FlushOpenHighlight();
            }
            return;
        }
        _requested = code;
        CancellationTokenSource? cancel = null;
        var start = false;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }
            _pending = (code, document);
            _pendingOpen = isOpen;
            if (!isOpen && _throttleCts is not null)
            {
                cancel = _throttleCts;
                _throttleCts = null;
            }
            if (!_running)
            {
                _running = true;
                start = true;
            }
        }
        if (cancel is not null)
        {
            try
            {
                cancel.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }
        if (start)
        {
            _ = Task.Run(RunAsync);
        }
    }

    private void FlushOpenHighlight()
    {
        CancellationTokenSource? cancel = null;
        lock (_lock)
        {
            if (_pending is not null || _throttleCts is not null)
            {
                _pendingOpen = false;
                cancel = _throttleCts;
                _throttleCts = null;
            }
        }
        if (cancel is not null)
        {
            try
            {
                cancel.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    private async Task RunAsync()
    {
        var waited = false;
        while (true)
        {
            (string Code, DiffDocument Document) work = default;
            var wait = TimeSpan.Zero;
            CancellationTokenSource? delayCts = null;
            lock (_lock)
            {
                if (_disposed)
                {
                    _running = false;
                    DisposeSessionsOnWorker();
                    return;
                }
                if (_pending is not { } pending)
                {
                    _running = false;
                    return;
                }
                if (_pendingOpen && !waited && _lastHighlightTimestamp != 0)
                {
                    var elapsed = Stopwatch.GetElapsedTime(_lastHighlightTimestamp);
                    if (elapsed < HighlightThrottle)
                    {
                        wait = HighlightThrottle - elapsed;
                        delayCts = new CancellationTokenSource();
                        _throttleCts = delayCts;
                    }
                }
                if (wait <= TimeSpan.Zero)
                {
                    work = pending;
                    _pending = null;
                }
            }
            if (wait > TimeSpan.Zero && delayCts is not null)
            {
                try
                {
                    await Task.Delay(wait, delayCts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                }
                finally
                {
                    lock (_lock)
                    {
                        if (ReferenceEquals(_throttleCts, delayCts))
                        {
                            _throttleCts = null;
                        }
                    }
                    delayCts.Dispose();
                }
                waited = true;
                continue;
            }
            if (work.Document is not { } document)
            {
                continue;
            }
            waited = false;
            _lastHighlightTimestamp = Stopwatch.GetTimestamp();
            Dictionary<int, ImmutableArray<HighlightToken>> result;
            try
            {
                result = Compute(document);
            }
            catch (Exception)
            {
                continue;
            }
            Dispatcher.UIThread.Post(() =>
            {
                if (_disposed)
                {
                    return;
                }
                _tokens = result;
                Updated?.Invoke();
            });
        }
    }

    private Dictionary<int, ImmutableArray<HighlightToken>> Compute(DiffDocument document)
    {
        var estimatedLines = 0;
        foreach (var file in document.Files)
        {
            foreach (var hunk in file.Hunks)
            {
                estimatedLines += hunk.Lines.Length;
            }
        }
        var result = new Dictionary<int, ImmutableArray<HighlightToken>>(estimatedLines);
        _activeKeys.Clear();
        var trackActive = _sessions.Count > 0;
        for (var f = 0; f < document.Files.Length; f++)
        {
            var file = document.Files[f];
            var path = file.NewPath ?? file.OldPath;
            var language = path is null ? null : System.IO.Path.GetExtension(path).TrimStart('.');
            if (string.IsNullOrEmpty(language) || !_highlighter!.SupportsLanguage(language))
            {
                continue;
            }
            _oldSide.Clear();
            _newSide.Clear();
            foreach (var hunk in file.Hunks)
            {
                foreach (var line in hunk.Lines)
                {
                    if (line.Kind is DiffLineKind.Context or DiffLineKind.Deleted)
                    {
                        _oldSide.Add(line);
                    }
                    if (line.Kind is DiffLineKind.Context or DiffLineKind.Added)
                    {
                        _newSide.Add(line);
                    }
                }
            }
            var fileKey = $"{f}:{path}";
            Highlight(fileKey, language, _oldSide, result, onlyDeleted: true, trackActive ? _activeKeys : null);
            Highlight(fileKey, language, _newSide, result, onlyDeleted: false, trackActive ? _activeKeys : null);
        }
        if (trackActive && _sessions.Count > _activeKeys.Count)
        {
            List<(string, bool)>? stale = null;
            foreach (var key in _sessions.Keys)
            {
                if (!_activeKeys.Contains(key))
                {
                    (stale ??= []).Add(key);
                }
            }
            if (stale is not null)
            {
                foreach (var key in stale)
                {
                    _sessions[key].Session.Dispose();
                    _sessions.Remove(key);
                }
            }
        }
        return result;
    }

    private void Highlight(string fileKey, string language, List<DiffLine> lines, Dictionary<int, ImmutableArray<HighlightToken>> result, bool onlyDeleted, HashSet<(string, bool)>? activeKeys)
    {
        if (lines.Count == 0)
        {
            return;
        }
        var sessionKey = (fileKey, onlyDeleted);
        activeKeys?.Add(sessionKey);
        IHighlightSession session;
        if (_sessions.TryGetValue(sessionKey, out var cached) && cached.Language == language)
        {
            session = cached.Session;
        }
        else
        {
            cached.Session?.Dispose();
            session = _highlighter!.CreateSession(language, _theme);
            _sessions[sessionKey] = (language, session);
        }
        _joinBuffer.Clear();
        for (var i = 0; i < lines.Count; i++)
        {
            if (i > 0)
            {
                _joinBuffer.Append('\n');
            }
            _joinBuffer.Append(lines[i].Text);
        }
        var tokens = session.Update(_joinBuffer.ToString());
        for (var i = 0; i < lines.Count && i < tokens.Count; i++)
        {
            // 上下文行取新侧的着色
            if (!onlyDeleted || lines[i].Kind == DiffLineKind.Deleted)
            {
                result[lines[i].RawLine] = tokens[i];
            }
        }
    }

    private void DisposeSessionsOnWorker()
    {
        foreach (var entry in _sessions.Values)
        {
            entry.Session.Dispose();
        }
        _sessions.Clear();
    }

    public void Dispose()
    {
        var disposeNow = false;
        CancellationTokenSource? cancel;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            _pending = null;
            cancel = _throttleCts;
            _throttleCts = null;
            if (!_running)
            {
                disposeNow = true;
            }
        }
        if (cancel is not null)
        {
            try
            {
                cancel.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }
        if (disposeNow)
        {
            DisposeSessionsOnWorker();
        }
    }
}
