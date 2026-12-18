using TKCode.Arc.Motion;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace TKCode.Arc;

/// <summary>
/// One realized body row of a <see cref="Table"/>. Cells are drawn as text, wrapped for columns that wrap (custom
/// <see cref="DataTableColumn.CellTemplate"/> content is hosted as children); the fill follows hover and
/// selection on Arc's 240ms background transition, and the row's vertical offset is a spring-driven render
/// transform so a re-sort slides rows from their old places (FLIP) without any layout.
/// Rows are recycled by the presenter; the row is the keyboard target of its checkbox.
/// </summary>
internal sealed class TableRow : Control
{
    private readonly Table _table;
    private readonly TableCheckbox _checkbox;
    private readonly TranslateTransform _shift = new();
    private MotionValue<double>? _offset;
    private MotionValue<double>? _hover;
    private MotionValue<double>? _selected;
    // Cell text shaped once per width and brush (TablesBText); a cached FormattedText re-shaped on every Draw.
    private TablesBText?[] _texts = [];
    private string?[] _textValues = [];
    private IBrush?[] _textBrushes = [];
    private double[] _maxWidths = [];
    private bool[] _emptyTexts = [];
    private int _textVersion = -1;
    private bool _textCompact;
    private Control?[] _cells = [];
    private Control? _details;
    private double _mainHeight;
    private bool _pressed;
    private bool _pressInSelect;
    private bool _pressedExpander;
    private bool _hoverSelect;
    private bool _hoverExpander;
    private IPen? _chevronPen;
    private IBrush? _chevronBrush;
    private IPen? _chevronHoverPen;
    private IBrush? _chevronHoverBrush;
    private ImmutableSolidColorBrush? _fillA;
    private ImmutableSolidColorBrush? _fillB;
    private Task<bool>? _settle;
    private int _dataVersion = -1;
    private bool _templatesPending = true;

    public TableRow(Table table)
    {
        _table = table;
        _checkbox = new TableCheckbox(this);
        RenderTransform = _shift;
        Focusable = true;
        IsTabStop = false;
        ClipToBounds = false;
        FocusAdorner = null;
    }

    public int SourceIndex { get; private set; } = -1;
    public object? Key { get; private set; }
    public int Stamp { get; set; }
    public bool HasLayout { get; set; }
    public int DisplayIndex { get; set; } = -1;
    public object? Item { get; private set; }
    public bool IsSelected { get; private set; }
    public bool IsExpanded { get; private set; }
    public bool CanExpand { get; private set; }
    public double DetailsHeight { get; private set; }
    internal Control? DetailsControl => _details;
    public bool IsLast { get; set; }

    /// <summary>True for the odd rows (by shown order) of a table with <see cref="Table.IsStriped"/>.</summary>
    public bool IsStriped => _table.IsStriped && DisplayIndex >= 0 && (DisplayIndex & 1) == 1;

    /// <summary>The idle fill of the row body as drawn now (stripe, hover and selection included).</summary>
    internal Color BodyFill => _table.Palette.RowFill(0, _hover?.Value ?? 0, _selected?.Value ?? (IsSelected ? 1 : 0), IsStriped);

    /// <summary>Kept realized only to finish a slide out of the viewport.</summary>
    public bool IsLeaving { get; set; }

    /// <summary>Arranged top in presenter coordinates.</summary>
    public double LayoutY { get; set; }

    /// <summary>Arranged height (rows grow for wrapped cells).</summary>
    public double LayoutHeight { get; set; }

    public double Offset => _offset?.Value ?? 0;

    public double VisualY => LayoutY + Offset;

    public bool IsSettling => _offset is { IsAnimating: true };

    /// <summary>Binds the row to a source item. Recycled rows snap all state; the same item keeps its motion.</summary>
    public void Configure(object key, int sourceIndex, int displayIndex, object item, bool selected, bool expanded = false, bool canExpand = false)
    {
        var newItem = !ReferenceEquals(item, Item);
        var stale = newItem || _dataVersion != _table.DataVersion;
        _dataVersion = _table.DataVersion;
        var wasStriped = IsStriped;
        Key = key;
        SourceIndex = sourceIndex;
        DisplayIndex = displayIndex;
        if (wasStriped != IsStriped)
        {
            InvalidateVisual();
        }
        if (newItem)
        {
            Item = item;
            if (_templatesPending)
            {
                _templatesPending = false;
                SyncTemplates();
            }
            IsSelected = selected;
            _checkbox.Reset(selected, false);
            _selected?.Jump(selected ? 1 : 0);
            _hover?.Jump(0);
            _hoverSelect = false;
            _hoverExpander = false;
            _pressedExpander = false;
            for (var i = 0; i < _cells.Length; i++)
            {
                if (_cells[i] is { } cell)
                {
                    cell.DataContext = item;
                }
            }
        }
        else if (selected != IsSelected)
        {
            SetSelected(selected, true);
        }
        SyncExpansion(expanded, canExpand);
        if (stale)
        {
            _textVersion = -1;
            UpdateAutomation();
            InvalidateVisual();
            if (_table.Layout.Compact)
            {
                InvalidateArrange();
            }
        }
    }

    /// <summary>Updates expansion state and lazily builds or hides the inline row details control (#273).</summary>
    public void SyncExpansion(bool expanded, bool canExpand)
    {
        var changed = IsExpanded != expanded || CanExpand != canExpand;
        IsExpanded = expanded;
        CanExpand = canExpand;
        if (expanded && Item is not null && _table.RowDetailsTemplate is { } template)
        {
            if (_details is null)
            {
                if (template.Build(Item) is { } built)
                {
                    built.DataContext = Item;
                    _details = built;
                    LogicalChildren.Add(built);
                    VisualChildren.Add(built);
                }
            }
            else
            {
                if (!ReferenceEquals(_details.DataContext, Item))
                {
                    _details.DataContext = Item;
                }
                if (!_details.IsVisible)
                {
                    _details.IsVisible = true;
                }
            }
        }
        else if (_details is not null)
        {
            _details.IsVisible = false;
            _details.DataContext = null;
            DetailsHeight = 0;
        }
        if (changed)
        {
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>Removes any hosted row details control (called when <see cref="Table.RowDetailsTemplate"/> changes).</summary>
    public void ResetDetails()
    {
        if (_details is not null)
        {
            _details.DataContext = null;
            VisualChildren.Remove(_details);
            LogicalChildren.Remove(_details);
            _details = null;
        }
        DetailsHeight = 0;
        if (IsExpanded && Item is not null)
        {
            SyncExpansion(IsExpanded, CanExpand);
        }
    }

    /// <summary>
    /// True when the source changed since the row was last configured: its <see cref="SourceIndex"/> may point past the
    /// new items, so it must not read values until the next layout configures it again.
    /// </summary>
    public bool IsStale => Item is null || _dataVersion != _table.DataVersion;

    /// <summary>Drops cached cell text (values or columns changed).</summary>
    public void InvalidateTexts()
    {
        _textVersion = -1;
        // A stale row (the source changed while the table had no layout, issue #103) gets its name on its next Configure.
        if (!IsStale)
        {
            UpdateAutomation();
        }
        InvalidateVisual();
    }

    public void Detach()
    {
        Item = null;
        Key = null;
        SourceIndex = -1;
        DisplayIndex = -1;
        IsLeaving = false;
        IsExpanded = false;
        CanExpand = false;
        DetailsHeight = 0;
        _pressedExpander = false;
        _hoverExpander = false;
        HasLayout = false;
        _settle = null;
        _offset?.Jump(0);
        DisposeTexts();
        for (var i = 0; i < _cells.Length; i++)
        {
            if (_cells[i] is { } cell)
            {
                cell.DataContext = null;
            }
        }
        if (_details is not null)
        {
            _details.IsVisible = false;
            _details.DataContext = null;
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        DisposeTexts();
    }

    private void DisposeTexts()
    {
        for (var i = 0; i < _texts.Length; i++)
        {
            _texts[i]?.Dispose();
            _texts[i] = null;
        }
        _textVersion = -1;
    }

    public void SetSelected(bool selected, bool animate)
    {
        if (selected == IsSelected)
        {
            return;
        }
        IsSelected = selected;
        _checkbox.Set(selected, false, animate);
        var level = ArcMotion.GetEffectiveLevel(this);
        if (!animate || level == ArcMotionLevel.Off)
        {
            _selected?.Jump(selected ? 1 : 0);
        }
        else
        {
            _selected ??= Create(selected ? 0 : 1);
            _ = _selected.AnimateTo(selected ? 1 : 0, MotionSpec.Tween(ArcMotionPresets.Standard, ArcEasings.Standard));
        }
        UpdateAutomation();
        InvalidateVisual();
    }

    /// <summary>FLIP: starts at <paramref name="from"/> (relative to the layout slot) and springs home.</summary>
    public void SlideFrom(double from, bool animate)
    {
        _offset ??= CreateOffset();
        if (!animate || Math.Abs(from) < 0.5)
        {
            _offset.Jump(0);
            _settle = null;
            return;
        }
        _offset.Jump(from);
        _settle = _offset.AnimateTo(0, MotionSpec.Spring(ArcSpring.Smooth));
    }

    /// <summary>Keeps the current visual position while the layout slot moves by <paramref name="slotDelta"/>.</summary>
    public void Rebase(double slotDelta)
    {
        if (_offset is null || Math.Abs(slotDelta) < 0.01)
        {
            return;
        }
        var velocity = _offset.Velocity;
        var current = _offset.Value - slotDelta;
        _offset.Jump(current);
        _settle = _offset.AnimateTo(0, MotionSpec.Spring(ArcSpring.Smooth), velocity);
    }

    public Task<bool>? Settle => _settle;

    private MotionValue<double> CreateOffset()
    {
        var value = new MotionValue<double>(this, 0, MotionVectors.Double);
        value.Changed += v => _shift.Y = v;
        return value;
    }

    private MotionValue<double> Create(double initial)
    {
        var value = new MotionValue<double>(this, initial, MotionVectors.Double);
        value.Changed += _ => InvalidateVisual();
        return value;
    }

    public void UpdateAutomation()
    {
        var name = _table.RowName(this);
        AutomationProperties.SetName(this, _table.IsSelectable ? $"Select {name}" : name);
        AutomationProperties.SetItemStatus(this, IsSelected ? "selected" : string.Empty);
    }

    #region Templated cells

    /// <summary>Creates hosted controls for columns with a <see cref="DataTableColumn.CellTemplate"/>.</summary>
    public void SyncTemplates()
    {
        if (Item is null)
        {
            // Built with the first item, so templates that read their data at build time start right.
            _templatesPending = true;
            return;
        }
        var count = _table.ColumnCount;
        if (_cells.Length == count)
        {
            var same = true;
            for (var i = 0; i < count && same; i++)
            {
                same = (_cells[i] is not null) == (_table.ColumnAt(i)?.CellTemplate is not null);
            }
            if (same)
            {
                return;
            }
        }
        foreach (var old in _cells)
        {
            if (old is not null)
            {
                VisualChildren.Remove(old);
                LogicalChildren.Remove(old);
            }
        }
        _cells = new Control?[count];
        for (var i = 0; i < count; i++)
        {
            if (_table.ColumnAt(i)?.CellTemplate is { } template && template.Build(Item) is { } cell)
            {
                cell.DataContext = Item;
                _cells[i] = cell;
                LogicalChildren.Add(cell);
                VisualChildren.Add(cell);
            }
        }
        _textVersion = -1;
    }

    /// <summary>Desired size of a hosted cell (zero for text cells); wrapping columns measure without a height limit.</summary>
    public Size CellSize(int column) => column >= 0 && column < _cells.Length && _cells[column] is { } cell ? cell.DesiredSize : default;

    protected override Size MeasureOverride(Size availableSize)
    {
        var layout = _table.Layout;
        for (var i = 0; i < _cells.Length; i++)
        {
            if (_cells[i] is { } cell)
            {
                var wraps = _table.WrapsAt(i, layout.Compact);
                double width;
                if (layout.Compact)
                {
                    width = wraps ? Math.Max(0, layout.Width - 16 - _table.CompactLeft) : double.PositiveInfinity;
                }
                else
                {
                    width = Math.Max(0, layout.ColumnWidth(i) - _table.LeadingPadding(i) - _table.CellInlinePadding);
                }
                cell.Measure(new Size(width, wraps ? double.PositiveInfinity : layout.RowHeight));
            }
        }
        _mainHeight = _table.MeasureBaseRowHeight(SourceIndex, this, layout);
        if (IsExpanded && _details is { IsVisible: true } details)
        {
            details.Measure(new Size(layout.Width, double.PositiveInfinity));
            DetailsHeight = double.IsFinite(details.DesiredSize.Height) && details.DesiredSize.Height > 0
                ? Math.Ceiling(details.DesiredSize.Height)
                : 0;
        }
        else
        {
            DetailsHeight = 0;
        }
        return new Size(layout.Width, _mainHeight + DetailsHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var layout = _table.Layout;
        var mainHeight = Math.Min(_mainHeight > 0 ? _mainHeight : layout.RowHeight, finalSize.Height);
        var mainSize = new Size(finalSize.Width, mainHeight);
        if (layout.Compact && Item is not null)
        {
            LayoutCompact(mainSize);
        }
        for (var i = 0; i < _cells.Length; i++)
        {
            if (_cells[i] is { } cell)
            {
                cell.Arrange(CellContentRect(i, cell.DesiredSize, mainSize));
            }
        }
        if (IsExpanded && _details is { IsVisible: true } details)
        {
            var detailsHeight = Math.Max(0, finalSize.Height - mainHeight);
            details.Arrange(new Rect(0, mainHeight, finalSize.Width, detailsHeight));
        }
        return finalSize;
    }

    private Rect CellContentRect(int column, Size desired, Size size)
    {
        var layout = _table.Layout;
        if (layout.Compact)
        {
            var slot = _compactSlots.Length > column ? _compactSlots[column] : default;
            var slotHeight = Math.Min(desired.Height, size.Height);
            return slot.Visible
                ? new Rect(slot.X, slot.Y + (slot.Height - slotHeight) / 2, slot.Width, slotHeight)
                : default;
        }
        var x = layout.ColumnX(column) + _table.LeadingPadding(column);
        var width = Math.Max(0, layout.ColumnWidth(column) - _table.LeadingPadding(column) - _table.CellInlinePadding);
        var height = Math.Min(desired.Height, size.Height);
        return new Rect(x, (size.Height - height) / 2, width, height);
    }

    #endregion

    #region Input

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        if (e.Pointer.Type == PointerType.Touch)
        {
            return;
        }
        AnimateHover(true);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (e.Pointer.Type == PointerType.Touch)
        {
            return;
        }
        var point = e.GetPosition(this);
        if (_table.IsSelectable)
        {
            var inSelect = InSelectCell(point);
            if (inSelect != _hoverSelect)
            {
                _hoverSelect = inSelect;
                _checkbox.SetHover(inSelect);
            }
        }
        if (_table.HasExpanderColumn && CanExpand)
        {
            var inExpander = InExpanderCell(point);
            if (inExpander != _hoverExpander)
            {
                _hoverExpander = inExpander;
                InvalidateVisual();
            }
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        AnimateHover(false);
        if (_hoverSelect)
        {
            _hoverSelect = false;
            _checkbox.SetHover(false);
        }
        if (_hoverExpander)
        {
            _hoverExpander = false;
            InvalidateVisual();
        }
        _pressedExpander = false;
        if (_pressed)
        {
            _pressed = false;
            _checkbox.SetPressed(false);
        }
    }

    private double EffectiveMainHeight()
    {
        var height = _mainHeight > 0 ? _mainHeight : _table.Layout.RowHeight;
        return Bounds.Height > 0 ? Math.Min(height, Bounds.Height) : height;
    }

    private bool InSelectCell(Point point)
    {
        if (!_table.IsSelectable || point.Y >= EffectiveMainHeight())
        {
            return false;
        }
        var layout = _table.Layout;
        return layout.Compact ? point.X < 44 : point.X < layout.SelectWidth;
    }

    private bool InExpanderCell(Point point)
    {
        if (!_table.HasExpanderColumn || !CanExpand || point.Y >= EffectiveMainHeight())
        {
            return false;
        }
        var layout = _table.Layout;
        if (layout.Compact)
        {
            var left = _table.IsSelectable ? 44.0 : 8.0;
            return point.X >= left && point.X < left + 32.0;
        }
        return point.X >= layout.SelectWidth && point.X < layout.SelectWidth + layout.ExpanderWidth;
    }

    private void AnimateHover(bool hover)
    {
        var level = ArcMotion.GetEffectiveLevel(this);
        if (level == ArcMotionLevel.Off)
        {
            _hover?.Jump(hover ? 1 : 0);
            InvalidateVisual();
            return;
        }
        _hover ??= Create(0);
        _ = _hover.AnimateTo(hover ? 1 : 0, level == ArcMotionLevel.Reduced
            ? MotionSpec.Instant
            : MotionSpec.Tween(ArcMotionPresets.Standard, ArcEasings.Standard));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.Handled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        var point = e.GetPosition(this);
        if (InExpanderCell(point))
        {
            _pressedExpander = true;
            e.Handled = true;
            return;
        }
        // Clicks inside the expanded details area belong to the details template and never toggle selection.
        if (IsExpanded && point.Y >= EffectiveMainHeight())
        {
            return;
        }
        if (!_table.IsSelectable)
        {
            return;
        }
        var inSelect = InSelectCell(point);
        if (!inSelect && !_table.SelectsOnRowClick)
        {
            // Only the checkbox cell selects: the press is left to the app (opening a detail view, for example).
            return;
        }
        _pressed = true;
        _pressInSelect = inSelect;
        if (_pressInSelect)
        {
            _checkbox.SetPressed(true);
        }
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_pressedExpander)
        {
            _pressedExpander = false;
            if (InExpanderCell(e.GetPosition(this)) && Key is { } key && Item is { } item)
            {
                e.Handled = true;
                _table.ToggleRowDetailsByKey(key, item);
            }
            return;
        }
        if (!_pressed)
        {
            return;
        }
        _pressed = false;
        if (_pressInSelect)
        {
            _checkbox.SetPressed(false);
        }
        var point = e.GetPosition(this);
        if (new Rect(0, 0, Bounds.Width, EffectiveMainHeight()).Contains(point))
        {
            e.Handled = true;
            _table.OnRowClicked(this, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled)
        {
            e.Handled = _table.NavigateFromRow(this, e.Key, e.KeyModifiers);
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _table.OnRowFocused(this);
        InvalidateVisual();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        InvalidateVisual();
    }

    #endregion

    #region Rendering

    private struct CompactSlot
    {
        public double X;
        public double Y;
        public double Width;
        public double Height;
        public bool Visible;
    }

    private CompactSlot[] _compactSlots = [];

    private void EnsureTexts()
    {
        var palette = _table.Palette;
        var layout = _table.Layout;
        var count = _table.ColumnCount;
        if (_texts.Length != count)
        {
            DisposeTexts();
            _texts = new TablesBText?[count];
            _textValues = new string?[count];
            _textBrushes = new IBrush?[count];
            _maxWidths = new double[count];
            _emptyTexts = new bool[count];
            _textVersion = -1;
        }
        if (_textVersion == palette.Version && _textCompact == layout.Compact && Item is not null)
        {
            return;
        }
        _textVersion = palette.Version;
        _textCompact = layout.Compact;
        _compactSize = default;
        for (var i = 0; i < count; i++)
        {
            _texts[i]?.Dispose();
            _texts[i] = null;
            if (Item is null || i < _cells.Length && _cells[i] is not null)
            {
                _textValues[i] = null;
                continue;
            }
            var text = _table.CellText(SourceIndex, i);
            _textValues[i] = text;
            _emptyTexts[i] = text.Length == 0;
            _maxWidths[i] = -1;
        }
    }

    /// <summary>The shaped text of a cell at <paramref name="maxWidth"/> with <paramref name="brush"/>; rebuilt only when either changes.</summary>
    private TablesBText? TextAt(int column, double maxWidth, IBrush brush)
    {
        var value = _textValues[column];
        if (value is null)
        {
            return null;
        }
        maxWidth = Math.Max(1, maxWidth);
        var text = _texts[column];
        if (text is null || Math.Abs(_maxWidths[column] - maxWidth) > 0.5 || !ReferenceEquals(_textBrushes[column], brush))
        {
            text?.Dispose();
            _maxWidths[column] = maxWidth;
            _textBrushes[column] = brush;
            text = _table.CreateCellLayout(value, column, _textCompact, brush, maxWidth);
            _texts[column] = text;
        }
        return text;
    }

    /// <summary>Compact rows: the first column, the lead number and the sorted value at full contrast, the rest secondary.</summary>
    private IBrush CompactBrush(int column, TablePalette palette) =>
        column == 0 || _table.IsCompactLeadNumeric(column) || column == _table.SortedColumnIndex
            ? palette.ForegroundBrush
            : palette.TextSecondaryBrush;

    public override void Render(DrawingContext context)
    {
        if (Item is null)
        {
            return;
        }
        var palette = _table.Palette;
        var layout = _table.Layout;
        var size = Bounds.Size;
        var mainHeight = EffectiveMainHeight();
        var mainSize = new Size(size.Width, mainHeight);
        EnsureTexts();
        var hover = _hover?.Value ?? 0;
        var selected = _selected?.Value ?? (IsSelected ? 1 : 0);
        var sorted = layout.Compact ? -1 : _table.SortedColumnIndex;
        var striped = IsStriped;
        var fill = Brush(ref _fillA, palette.RowFill(0, hover, selected, striped));
        if (sorted < 0)
        {
            context.FillRectangle(fill, new Rect(mainSize));
        }
        else
        {
            var x = layout.ColumnX(sorted);
            var width = layout.ColumnWidth(sorted);
            context.FillRectangle(fill, new Rect(0, 0, x, mainHeight));
            context.FillRectangle(fill, new Rect(x + width, 0, Math.Max(0, size.Width - x - width), mainHeight));
            context.FillRectangle(Brush(ref _fillB, palette.RowFill(1, hover, selected, striped)), new Rect(x, 0, width, mainHeight));
        }
        if (IsExpanded && size.Height > mainHeight)
        {
            context.FillRectangle(palette.SurfaceBrush, new Rect(0, mainHeight, size.Width, size.Height - mainHeight));
            context.DrawLine(palette.DividerPen, new Point(0, mainHeight - 0.5), new Point(size.Width, mainHeight - 0.5));
        }
        if (!IsLast)
        {
            context.DrawLine(palette.DividerPen, new Point(0, size.Height - 0.5), new Point(size.Width, size.Height - 0.5));
        }
        var focusVisible = IsFocused && Classes.Contains(":focus-visible");
        if (layout.Compact)
        {
            RenderCompact(context, palette, mainSize);
        }
        else
        {
            for (var i = 0; i < _texts.Length; i++)
            {
                var lead = _table.LeadingPadding(i);
                var inner = layout.ColumnWidth(i) - lead - _table.CellInlinePadding;
                if (TextAt(i, inner, palette.ForegroundBrush) is not { } text)
                {
                    continue;
                }
                // Wrapped numbers are right-aligned inside the cell width by the text itself.
                var x = _table.IsNumericColumn(i) && !_table.WrapsAt(i, compact: false)
                    ? layout.ColumnX(i) + layout.ColumnWidth(i) - _table.CellInlinePadding - Math.Min(text.WidthIncludingTrailingWhitespace, inner)
                    : layout.ColumnX(i) + lead;
                text.Draw(context, new Point(x, Math.Round((mainHeight - text.Height) / 2)));
            }
        }
        if (_table.IsSelectable)
        {
            var boxX = layout.Compact ? 4 + (36 - TableCheckbox.Extent) / 2 : _table.CellInlinePadding;
            var boxY = Math.Round((mainHeight - TableCheckbox.Extent) / 2);
            _checkbox.Render(context, new Point(boxX, boxY), palette, focusVisible);
        }
        else if (focusVisible && palette.FocusPen is { } focus)
        {
            context.DrawRectangle(null, focus, new Rect(mainSize).Deflate(2), 4, 4);
        }
        if (_table.HasExpanderColumn && CanExpand)
        {
            RenderExpander(context, palette, layout, mainHeight);
        }
    }

    private void RenderExpander(DrawingContext context, TablePalette palette, TableLayout layout, double mainHeight)
    {
        var brush = _hoverExpander ? palette.ForegroundBrush : palette.TextMutedBrush;
        IPen pen;
        if (_hoverExpander)
        {
            if (!ReferenceEquals(brush, _chevronHoverBrush) || _chevronHoverPen is null)
            {
                _chevronHoverBrush = brush;
                _chevronHoverPen = new Pen(brush, 1.5, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            }
            pen = _chevronHoverPen;
        }
        else
        {
            if (!ReferenceEquals(brush, _chevronBrush) || _chevronPen is null)
            {
                _chevronBrush = brush;
                _chevronPen = new Pen(brush, 1.5, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            }
            pen = _chevronPen;
        }
        var cx = layout.Compact
            ? (_table.IsSelectable ? 44.0 : 8.0) + 16.0
            : layout.SelectWidth + layout.ExpanderWidth / 2.0;
        var cy = mainHeight / 2.0;
        const double half = 3.5;
        if (IsExpanded)
        {
            // Down chevron (v).
            context.DrawLine(pen, new Point(cx - half, cy - half * 0.5), new Point(cx, cy + half * 0.5));
            context.DrawLine(pen, new Point(cx, cy + half * 0.5), new Point(cx + half, cy - half * 0.5));
        }
        else
        {
            // Right chevron (>).
            context.DrawLine(pen, new Point(cx - half * 0.5, cy - half), new Point(cx + half * 0.5, cy));
            context.DrawLine(pen, new Point(cx + half * 0.5, cy), new Point(cx - half * 0.5, cy + half));
        }
    }

    /// <summary>
    /// Phone layout: the first column with its first numeric column on one line, the remaining details below
    /// (12px secondary text; the sorted value at full contrast), then one full-width block per wrapping column.
    /// A wrapping first column grows the first line. Computed at arrange so hosted cells land in place; the row
    /// height comes from the same rules (<c>Table.MeasureCompactRowHeight</c>).
    /// </summary>
    private void LayoutCompact(Size size)
    {
        EnsureTexts();
        var palette = _table.Palette;
        var count = _texts.Length;
        if (_compactSlots.Length != count)
        {
            _compactSlots = new CompactSlot[count];
        }
        _compactSize = size;
        var left = _table.CompactLeft;
        // A row narrower than its own insets has no room: keep every slot at zero width rather than negative.
        var right = Math.Max(left, size.Width - 16);
        var lead = _table.CompactLeadNumericIndex;
        var line1 = _table.CompactLine1;
        var line2 = _table.CompactLine2;
        var hasSecond = _table.HasCompactDetails();
        var leadWidth = 0.0;
        for (var i = 0; i < count; i++)
        {
            _compactSlots[i] = default;
        }
        var leadSlot = default(CompactSlot);
        if (lead > 0 && lead < count)
        {
            var room = (right - left) / 2;
            var width = Width(lead, room);
            leadSlot = new CompactSlot { X = right - width, Width = width, Height = line1, Visible = true };
            leadWidth = width + 8;
        }
        var primaryWidth = Math.Max(1, right - left - leadWidth);
        var primaryHeight = line1;
        if (count > 0 && _table.WrapsAt(0, compact: true))
        {
            primaryHeight = Math.Max(line1, Block(0, primaryWidth));
        }
        var blockWidth = Math.Max(1, right - left);
        var content = primaryHeight + (hasSecond ? 2 + line2 : 0);
        for (var i = 1; i < count; i++)
        {
            if (_table.WrapsAt(i, compact: true) && Block(i, blockWidth) is var block and > 0)
            {
                content += 2 + block;
            }
        }
        var top = Math.Round((size.Height - content) / 2);
        if (leadSlot.Visible)
        {
            leadSlot.Y = top;
            _compactSlots[lead] = leadSlot;
        }
        if (count > 0)
        {
            _compactSlots[0] = new CompactSlot { X = left, Y = top, Width = primaryWidth, Height = primaryHeight, Visible = true };
            TextAt(0, primaryWidth, CompactBrush(0, palette));
        }
        var x = left;
        var y = top + primaryHeight + 2;
        for (var i = 1; i < count; i++)
        {
            if (i == lead || _table.WrapsAt(i, compact: true))
            {
                continue;
            }
            var room = right - x;
            if (room < 8)
            {
                break;
            }
            var width = Width(i, room);
            _compactSlots[i] = new CompactSlot { X = x, Y = y, Width = width, Height = line2, Visible = true };
            x += width + 8;
        }
        y = top + primaryHeight + (hasSecond ? 2 + line2 : 0);
        for (var i = 1; i < count; i++)
        {
            if (!_table.WrapsAt(i, compact: true) || Block(i, blockWidth) is not (var block and > 0))
            {
                continue;
            }
            y += 2;
            _compactSlots[i] = new CompactSlot { X = left, Y = y, Width = blockWidth, Height = block, Visible = true };
            y += block;
        }

        double Width(int column, double room)
        {
            if (column < _cells.Length && _cells[column] is { } cell)
            {
                return Math.Max(0, Math.Min(cell.DesiredSize.Width, room));
            }
            return TextAt(column, room, CompactBrush(column, palette)) is { } text ? Math.Max(0, Math.Min(text.WidthIncludingTrailingWhitespace, room)) : 0;
        }

        // Height of a wrapped cell at the given width (empty detail text takes no block).
        double Block(int column, double width)
        {
            if (column < _cells.Length && _cells[column] is { } cell)
            {
                return cell.DesiredSize.Height;
            }
            if (TextAt(column, width, CompactBrush(column, palette)) is not { } text || (column > 0 && _emptyTexts[column]))
            {
                return 0;
            }
            return text.Height;
        }
    }

    private Size _compactSize;

    private void RenderCompact(DrawingContext context, TablePalette palette, Size size)
    {
        if (_compactSize != size || _compactSlots.Length != _texts.Length)
        {
            LayoutCompact(size);
        }
        for (var i = 0; i < _texts.Length; i++)
        {
            var slot = _compactSlots[i];
            // Same width as the slot was laid out with; the brush follows the sorted column.
            if (!slot.Visible || _maxWidths[i] < 0 || TextAt(i, _maxWidths[i], CompactBrush(i, palette)) is not { } text)
            {
                continue;
            }
            text.Draw(context, new Point(slot.X, slot.Y + (slot.Height - text.Height) / 2));
        }
    }

    private static ImmutableSolidColorBrush Brush(ref ImmutableSolidColorBrush? cache, Color color)
    {
        if (cache is null || cache.Color != color)
        {
            cache = new ImmutableSolidColorBrush(color);
        }
        return cache;
    }

    #endregion

    protected override AutomationPeer OnCreateAutomationPeer() => new RowPeer(this);

    private sealed class RowPeer : ControlAutomationPeer, IToggleProvider
    {
        public RowPeer(TableRow owner) : base(owner)
        {
        }

        private TableRow Row => (TableRow)Owner;

        protected override AutomationControlType GetAutomationControlTypeCore() =>
            Row._table.IsSelectable ? AutomationControlType.CheckBox : AutomationControlType.DataItem;

        protected override bool IsContentElementCore() => true;

        protected override bool IsControlElementCore() => true;

        public ToggleState ToggleState => Row.IsSelected ? ToggleState.On : ToggleState.Off;

        public void Toggle() => Row._table.OnRowClicked(Row, false);
    }
}
