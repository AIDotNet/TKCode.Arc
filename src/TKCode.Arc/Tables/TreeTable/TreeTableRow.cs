using TKCode.Arc.DesignTokens;
using System.Globalization;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;
using Avalonia.Controls.Presenters;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace TKCode.Arc;

internal enum TreeTableLineKind
{
    Row,
    Loading,
    Error
}

/// <summary>Key of the loading / retry line under a parent that is still fetching (Arc: <c>`${id}:pending`</c>).</summary>
internal readonly record struct TreeTablePendingKey(object ParentKey);

/// <summary>One visible line of a <see cref="TreeTable"/>: a row, or the loading or retry line under a parent.</summary>
internal sealed class TreeTableLine
{
    public required TreeTableLineKind Kind { get; init; }
    public required object Key { get; init; }
    public object? Item { get; init; }
    public required int Depth { get; init; }
    public object? ParentKey { get; init; }
    public required IReadOnlyList<object> Ancestors { get; init; }
    public int Position { get; init; } = 1;
    public int Size { get; init; } = 1;
    public bool Expandable { get; init; }
    public bool Expanded { get; init; }

    /// <summary>Index in the table's line list (pre-order), so a branch's descendants are the lines after it with a greater depth.</summary>
    public int Index { get; set; }

    /// <summary>Zero-based index among visible <see cref="TreeTableLineKind.Row"/> lines (used for striping).</summary>
    public int RowIndex { get; set; }
}

/// <summary>Draws the indent guides of a tree cell: one hairline through each ancestor's chevron column.</summary>
internal sealed class TreeTableGuides : Control
{
    private readonly TreeTable _owner;
    private IReadOnlyList<object> _ancestors = [];
    private int _levels;
    private object? _active;

    public TreeTableGuides(TreeTable owner)
    {
        _owner = owner;
        IsHitTestVisible = false;
    }

    public void Update(IReadOnlyList<object> ancestors, int depth, object? activeBranch)
    {
        var levels = Math.Max(0, Math.Min(ancestors.Count, depth - 1));
        if (levels == _levels && ReferenceEquals(ancestors, _ancestors) && Equals(activeBranch, _active))
        {
            return;
        }
        _ancestors = ancestors;
        _levels = levels;
        _active = activeBranch;
        InvalidateVisual();
    }

    internal int Levels => _levels;

    internal bool IsLevelActive(int level) => level < _ancestors.Count && Equals(_ancestors[level], _active);

    public override void Render(DrawingContext context)
    {
        var palette = _owner.Palette;
        for (var level = 0; level < _levels; level++)
        {
            var pen = Equals(_ancestors[level], _active) ? palette.GuideActivePen : palette.GuidePen;
            var x = Math.Round(level * _owner.IndentWidth + _owner.ChevronExtent / 2) + 0.5;
            context.DrawLine(pen, new Point(x, 0), new Point(x, Bounds.Height));
        }
    }
}

/// <summary>
/// A visible row of a <see cref="TreeTable"/>: an optional checkbox cell, the tree cell (indent guides, chevron and
/// content) and one cell per other shown column on the table's shared tracks. Rows grow from zero height on a smooth
/// spring while their opacity fades in, and shrink away on exit; cells keep their full height so nothing re-centers
/// while a row opens.
/// </summary>
internal sealed class TreeTableRow : Grid
{
    internal const string SelectedPseudoClass = ":selected";
    internal const string PendingPseudoClass = ":pending";
    internal const string ExpandablePseudoClass = ":expandable";
    internal const string StripedPseudoClass = ":striped";

    private readonly TreeTable _owner;
    private Border? _divider;
    private TextBlock?[] _texts = [];
    private TreeTableGuides? _guides;
    private TreeTableGlyphButton? _chevron;
    private DockPanel? _treeInner;
    private ArcSpinner? _spinner;
    private TextBlock? _pendingText;
    private List<Border>? _skeletons;
    private ContentPresenter? _treePresenter;
    private Checkbox? _check;
    private bool _syncingCheck;
    private MotionValue<double>? _height;
    private MotionValue<double>? _fade;
    private MotionValue<double>? _shift;
    private TranslateTransform? _slide;
    private object? _item;
    private bool _selected;
    private bool _loading;
    private TreeTableLineKind _kind;
    private bool _exiting;
    private int _builtVersion = -1;
    private int _paletteVersion = -1;
    private string? _lastAutomationName;
    private int _lastPosition = -1;
    private int _lastSize = -1;
    private string? _lastItemStatus;
    private string? _lastCheckName;

    public TreeTableRow(TreeTable owner, object key)
    {
        _owner = owner;
        Key = key;
        ClipToBounds = true;
        Focusable = true;
        IsTabStop = false;
        FocusAdorner = null;
        Cursor = Cursor.Default;
        RowDefinitions.Add(new RowDefinition(owner.RowHeight, GridUnitType.Pixel));
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
    }

    public object Key { get; private set; }

    public TreeTableLine Line { get; private set; } = null!;

    internal TreeTableLineKind LineKind => _kind;

    public bool IsExiting => _exiting;

    /// <summary>The presence height factor, 0 (gone) to 1 (full), as drawn now.</summary>
    internal double Presence => _height?.Value ?? 1;

    internal double Opacity01 => _fade?.Value ?? 1;

    internal TreeTableGuides? Guides => _guides;

    internal TreeTableGlyphButton? Chevron => _chevron;

    internal Checkbox? Check => _check;

    internal object? Item => _item;

    internal Button? RetryButton { get; private set; }

    // Layout: the row's own height follows the presence value; the single grid row stays at its full height.
    protected override Size MeasureOverride(Size availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        return new Size(size.Width, Math.Max(0, Math.Round(_owner.RowHeight * Presence * 100) / 100));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        base.ArrangeOverride(new Size(finalSize.Width, _owner.RowHeight));
        return finalSize;
    }

    /// <summary>Sets the content for a line. Cells are rebuilt only when the column set changed.</summary>
    public void Bind(TreeTableLine line, bool rebuild)
    {
        Line = line;
        _kind = line.Kind;
        _exiting = false;
        var item = line.Item;
        var itemChanged = !ReferenceEquals(item, _item);
        _item = item;
        if (rebuild || _builtVersion != _owner.ColumnVersion)
        {
            BuildCells();
        }
        else
        {
            if (itemChanged)
            {
                RefreshValues();
            }
            if (_paletteVersion != _owner.Palette.Version)
            {
                RefreshPalette();
            }
        }
        PseudoClasses.Set(PendingPseudoClass, line.Kind != TreeTableLineKind.Row);
        PseudoClasses.Set(ExpandablePseudoClass, line.Expandable);
        UpdateTreeCell();
        var name = line.Kind == TreeTableLineKind.Row
            ? _owner.LabelOf(line.Item!)
            : line.Kind == TreeTableLineKind.Loading ? "Loading" : "Couldn't load";
        if (!string.Equals(_lastAutomationName, name, StringComparison.Ordinal))
        {
            _lastAutomationName = name;
            AutomationProperties.SetName(this, name);
        }
        if (line.Kind == TreeTableLineKind.Row)
        {
            if (_lastPosition != line.Position)
            {
                _lastPosition = line.Position;
                AutomationProperties.SetPositionInSet(this, line.Position);
            }
            if (_lastSize != line.Size)
            {
                _lastSize = line.Size;
                AutomationProperties.SetSizeOfSet(this, line.Size);
            }
            var status = line.Expandable ? line.Expanded ? "expanded" : "collapsed" : string.Empty;
            if (!string.Equals(_lastItemStatus, status, StringComparison.Ordinal))
            {
                _lastItemStatus = status;
                AutomationProperties.SetItemStatus(this, status);
            }
        }
        // The checkbox label depends on the item, position and size only, all set here; Sync no longer formats it per call.
        if (_check is not null)
        {
            var checkName = _owner.RowLabelFor(this);
            if (!string.Equals(_lastCheckName, checkName, StringComparison.Ordinal))
            {
                _lastCheckName = checkName;
                AutomationProperties.SetName(_check, checkName);
            }
        }
    }

    /// <summary>True for the odd rows of a table with <see cref="TreeTable.IsStriped"/> (by visible order).</summary>
    internal bool IsStriped => PseudoClasses.Contains(StripedPseudoClass);

    internal void SetStriped(bool striped) => PseudoClasses.Set(StripedPseudoClass, striped);

    /// <summary>Updates selection, check state, guides and the chevron without touching the cells.</summary>
    public void Sync(bool selected, CheckboxState check, object? activeBranch, bool loading, bool animate)
    {
        if (_selected != selected)
        {
            _selected = selected;
        }
        PseudoClasses.Set(SelectedPseudoClass, selected);
        if (_check is not null)
        {
            _syncingCheck = true;
            _check.CheckedState = check;
            _syncingCheck = false;
        }
        _guides?.Update(Line.Ancestors, Line.Depth, activeBranch);
        if (_chevron is not null && Line.Kind == TreeTableLineKind.Row)
        {
            _chevron.IsVisible = Line.Expandable && !loading;
            _chevron.SetAngle(Line.Expanded ? 90 : 0, animate);
            _chevron.GlyphBrush = Line.Expanded ? _owner.Palette.Foreground : null;
        }
        if (loading)
        {
            if (_spinner is null && _treeInner is not null)
            {
                var extent = _owner.ChevronExtent;
                var pad = Math.Max(0, (extent - 16) / 2);
                _spinner = new ArcSpinner
                {
                    Width = 16,
                    Height = 16,
                    Margin = new Thickness(pad, 0, pad + 4, 0),
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
                };
                DockPanel.SetDock(_spinner, Dock.Left);
                _treeInner.Children.Insert(0, _spinner);
            }
            if (_spinner is not null)
            {
                _spinner.IsVisible = true;
            }
        }
        else if (_spinner is not null)
        {
            _spinner.IsVisible = false;
        }
        if (_loading != loading)
        {
            _loading = loading;
            UpdateTreeCell();
        }
        PseudoClasses.Set(":busy", loading);
    }

    private void BuildCells()
    {
        _builtVersion = _owner.ColumnVersion;
        _paletteVersion = _owner.Palette.Version;
        Children.Clear();
        ColumnDefinitions.Clear();
        _presenters.Clear();
        _divider = null;
        _guides = null;
        _chevron = null;
        _treeInner = null;
        _spinner = null;
        _loading = false;
        _pendingText = null;
        _skeletons?.Clear();
        _treePresenter = null;
        _check = null;
        _lastCheckName = null;
        RetryButton = null;
        var shown = _owner.ShownColumns;
        _texts = new TextBlock?[shown.Count];
        var column = 0;
        if (_owner.IsSelectable)
        {
            ColumnDefinitions.Add(new ColumnDefinition(_owner.CheckColumnWidth, GridUnitType.Pixel));
            if (_kind == TreeTableLineKind.Row)
            {
                _check = new Checkbox
                {
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                    Margin = new Thickness(6, 0, 0, 0),
                    IsTabStop = false,
                    Focusable = false
                };
                _check.CheckedStateChanged += OnCheckChanged;
                _check.PointerPressed += (_, e) => e.Handled = true;
                SetColumn(_check, 0);
                Children.Add(_check);
            }
            column = 1;
        }
        for (var i = 0; i < shown.Count; i++)
        {
            ColumnDefinitions.Add(new ColumnDefinition(shown[i].Width) { MinWidth = 0 });
            Control cell = i == 0 ? BuildTreeCell(shown[i]) : BuildCell(i, shown[i]);
            SetColumn(cell, column + i);
            Children.Add(cell);
        }
        _divider = new Border
        {
            Height = 1,
            Background = _owner.Palette.Divider,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom,
            IsHitTestVisible = false
        };
        if (ColumnDefinitions.Count > 0)
        {
            SetColumnSpan(_divider, ColumnDefinitions.Count);
        }
        Children.Add(_divider);
        RefreshValues();
    }

    private Control BuildTreeCell(TreeTableColumn column)
    {
        var host = new Grid { Margin = new Thickness(_owner.TreeCellMargin, 0, 0, 0), Height = _owner.RowHeight, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
        _guides = new TreeTableGuides(_owner);
        host.Children.Add(_guides);
        var inner = new DockPanel
        {
            LastChildFill = true,
            Margin = new Thickness((Line.Depth - 1) * _owner.IndentWidth, 0, 12, 0)
        };
        _treeInner = inner;
        if (_kind == TreeTableLineKind.Row)
        {
            _chevron = new TreeTableGlyphButton(_owner, _owner.ChevronExtent, 8, isTabStop: false)
            {
                Margin = new Thickness(0, 0, 4, 0),
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
            };
            _chevron.SetGlyph(ArcIcons.ChevronRight, animate: false);
            _chevron.Clicked += () => _owner.ToggleFromChevron(this);
            DockPanel.SetDock(_chevron, Dock.Left);
            inner.Children.Add(_chevron);
            _treePresenter = null;
            inner.Children.Add(BuildContent(0, column, treeColumn: true));
        }
        else
        {
            inner.Children.Add(BuildPending());
        }
        host.Children.Add(inner);
        return host;
    }

    private Control BuildPending()
    {
        var pad = _owner.ChevronExtent + 4;
        var stack = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Margin = new Thickness(pad, 0, 0, 0)
        };
        if (_kind == TreeTableLineKind.Loading)
        {
            stack.Children.Add(new ArcSpinner { Width = 16, Height = 16, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center });
            _pendingText = Text("Loading", _owner.Palette.TextMuted);
            stack.Children.Add(_pendingText);
        }
        else
        {
            _pendingText = Text("Couldn't load", _owner.Palette.Danger);
            stack.Children.Add(_pendingText);
            var retry = new Button
            {
                Content = "Retry",
                Variant = ButtonVariant.Secondary,
                Size = ControlSize.Small,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
            };
            retry.Click += (_, _) => _owner.Retry(this);
            RetryButton = retry;
            AutomationProperties.SetName(retry, "Retry");
            stack.Children.Add(retry);
        }
        return stack;
    }

    private TextBlock Text(string text, IBrush? brush) => new()
    {
        Text = text,
        Foreground = brush,
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
        TextWrapping = TextWrapping.NoWrap
    };

    private Control BuildCell(int index, TreeTableColumn column)
    {
        if (_kind != TreeTableLineKind.Row)
        {
            // A quiet skeleton bar stands in for the values that are still loading.
            if (_kind == TreeTableLineKind.Loading)
            {
                var skeleton = new Border
                {
                    Height = 10,
                    Width = 72,
                    Background = _owner.Palette.Skeleton,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                    HorizontalAlignment = column.IsEndAligned ? Avalonia.Layout.HorizontalAlignment.Right : Avalonia.Layout.HorizontalAlignment.Left,
                    Margin = new Thickness(_owner.CellInlinePadding, 0)
                }.BindCornerRadius(ArcDesignTokenKind.RadiusStep5);
                _skeletons ??= new List<Border>();
                _skeletons.Add(skeleton);
                return skeleton;
            }
            return new Border();
        }
        var content = BuildContent(index, column, treeColumn: false);
        content.Margin = new Thickness(_owner.CellInlinePadding, 0);
        content.HorizontalAlignment = column.IsEndAligned ? Avalonia.Layout.HorizontalAlignment.Right : Avalonia.Layout.HorizontalAlignment.Left;
        return content;
    }

    private Control BuildContent(int index, TreeTableColumn column, bool treeColumn)
    {
        if (column.CellTemplate is { } template)
        {
            var presenter = new ContentPresenter
            {
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                HorizontalAlignment = treeColumn ? Avalonia.Layout.HorizontalAlignment.Stretch : Avalonia.Layout.HorizontalAlignment.Left,
                Content = _item,
                ContentTemplate = template
            };
            if (treeColumn)
            {
                _treePresenter = presenter;
            }
            else
            {
                _presenters[index] = presenter;
            }
            return presenter;
        }
        var text = new TextBlock
        {
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            Foreground = treeColumn ? _owner.Palette.Foreground : _owner.Palette.TextSecondary
        };
        if (column.IsEndAligned)
        {
            text.FontFeatures = TreeTablePalette.TabularNumbers;
            text.TextAlignment = TextAlignment.Right;
        }
        _texts[index] = text;
        return text;
    }

    private readonly Dictionary<int, ContentPresenter> _presenters = new();

    private void RefreshValues()
    {
        if (_kind != TreeTableLineKind.Row || _item is null)
        {
            return;
        }
        var shown = _owner.ShownColumns;
        for (var i = 0; i < shown.Count; i++)
        {
            if (shown[i].CellTemplate is not null)
            {
                var presenter = i == 0 ? _treePresenter : _presenters.GetValueOrDefault(i);
                if (presenter is not null)
                {
                    // Setting the same item again must still rebuild the template's content for a changed value.
                    presenter.Content = null;
                    presenter.Content = _item;
                }
            }
            else if (i < _texts.Length && _texts[i] is { } text)
            {
                text.Text = _owner.CellText(shown[i], _item);
            }
        }
    }

    private void UpdateTreeCell()
    {
        if (_treeInner is not null)
        {
            var left = (Line.Depth - 1) * _owner.IndentWidth;
            if (_kind == TreeTableLineKind.Row && !Line.Expandable && !_loading)
            {
                left += _owner.ChevronExtent + 4;
            }
            var margin = new Thickness(left, 0, 12, 0);
            if (_treeInner.Margin != margin)
            {
                _treeInner.Margin = margin;
            }
        }
    }

    private void OnCheckChanged(object? sender, CheckboxStateChangedEventArgs e)
    {
        if (!_syncingCheck && Line.Kind == TreeTableLineKind.Row)
        {
            _owner.ToggleSelect(Key);
        }
    }

    internal void Reassign(object key)
    {
        Key = key;
        _exiting = false;
        IsHitTestVisible = true;
    }

    internal void PrepareForPool()
    {
        _item = null;
        _exiting = false;
        _loading = false;
        IsHitTestVisible = true;
        IsTabStop = false;
        Opacity = 1;
        _height?.Jump(1);
        _fade?.Jump(1);
        _shift?.Jump(0);
        if (_slide is not null)
        {
            _slide.Y = 0;
        }
        if (_spinner is not null)
        {
            _spinner.IsVisible = false;
        }
        if (_treePresenter is not null)
        {
            _treePresenter.Content = null;
        }
        foreach (var presenter in _presenters.Values)
        {
            presenter.Content = null;
        }
        PseudoClasses.Set(SelectedPseudoClass, false);
        PseudoClasses.Set(StripedPseudoClass, false);
        PseudoClasses.Set(":busy", false);
    }

    internal void RefreshPalette()
    {
        var palette = _owner.Palette;
        _paletteVersion = palette.Version;
        if (_divider is not null)
        {
            _divider.Background = palette.Divider;
        }
        for (var i = 0; i < _texts.Length; i++)
        {
            if (_texts[i] is { } text)
            {
                text.Foreground = i == 0 ? palette.Foreground : palette.TextSecondary;
            }
        }
        if (_chevron is not null && Line is not null && Line.Kind == TreeTableLineKind.Row)
        {
            _chevron.GlyphBrush = Line.Expanded ? palette.Foreground : null;
            _chevron.InvalidateVisual();
        }
        _guides?.InvalidateVisual();
        if (_pendingText is not null)
        {
            _pendingText.Foreground = _kind == TreeTableLineKind.Loading ? palette.TextMuted : palette.Danger;
        }
        if (_skeletons is not null)
        {
            var skeletonBrush = palette.Skeleton;
            for (var i = 0; i < _skeletons.Count; i++)
            {
                _skeletons[i].Background = skeletonBrush;
            }
        }
    }

    #region Presence

    /// <summary>Starts the row's enter: height from zero (or full when it takes over a loading line) and a fade, staggered by position.</summary>
    public void Enter(bool animate, bool takeOver, int position)
    {
        _exiting = false;
        var full = ArcMotion.IsFull(this);
        if (!animate || !this.IsAttachedToVisualTree() || ArcMotion.GetEffectiveLevel(this) == ArcMotionLevel.Off)
        {
            _height?.Jump(1);
            _fade?.Jump(1);
            Opacity = 1;
            InvalidateMeasure();
            return;
        }
        var delay = full ? TimeSpan.FromMilliseconds(Math.Min(position - 1, 8) * 18) : TimeSpan.Zero;
        EnsureMotion(full ? takeOver ? 1 : 0 : 1, 0);
        Opacity = _fade!.Value;
        if (full)
        {
            _ = _height!.AnimateTo(1, MotionSpec.Spring(ArcMotionPresets.Smooth));
            _ = _fade.AnimateTo(1, MotionSpec.Tween(ArcMotionPresets.Standard, ArcEasings.Enter, delay));
        }
        else
        {
            // Reduced motion: no height spring, no stagger; rows appear with a short fade.
            _height!.Jump(1);
            _ = _fade.AnimateTo(1, MotionSpec.Tween(ArcMotionPresets.Instant, ArcEasings.Standard));
        }
    }

    /// <summary>A row that was leaving comes back (its parent opened again): it grows from where it is.</summary>
    public void Revive(bool animate)
    {
        _exiting = false;
        IsHitTestVisible = true;
        if (_height is null || !animate || !ArcMotion.IsFull(this))
        {
            _height?.Jump(1);
            _fade?.Jump(1);
            Opacity = 1;
            InvalidateMeasure();
            return;
        }
        _ = _height.AnimateTo(1, MotionSpec.Spring(ArcMotionPresets.Smooth));
        _ = _fade!.AnimateTo(1, MotionSpec.Tween(ArcMotionPresets.Standard, ArcEasings.Enter));
    }

    /// <summary>Starts the row's exit; <paramref name="removed"/> runs when it is gone.</summary>
    public void Exit(bool immediate, Action<TreeTableRow> removed)
    {
        _exiting = true;
        IsHitTestVisible = false;
        if (immediate || !this.IsAttachedToVisualTree() || ArcMotion.GetEffectiveLevel(this) == ArcMotionLevel.Off)
        {
            removed(this);
            return;
        }
        EnsureMotion(_height?.Value ?? 1, _fade?.Value ?? 1);
        if (ArcMotion.IsFull(this))
        {
            _ = _fade!.AnimateTo(0, MotionSpec.Tween(ArcMotionPresets.Fast, ArcEasings.Standard));
            var done = _height!.AnimateTo(0, MotionSpec.Spring(ArcMotionPresets.Smooth));
            done.ContinueWith(task =>
            {
                if (task.Result && _exiting)
                {
                    removed(this);
                }
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }
        else
        {
            _height!.Jump(1);
            _ = _fade!.AnimateTo(0, MotionSpec.Tween(ArcMotionPresets.Instant, ArcEasings.Standard))
                .ContinueWith(task =>
                {
                    if (task.Result && _exiting)
                    {
                        removed(this);
                    }
                }, TaskScheduler.FromCurrentSynchronizationContext());
        }
    }

    private void EnsureMotion(double height, double fade)
    {
        if (_height is null)
        {
            _height = new MotionValue<double>(this, height, MotionVectors.Double);
            _height.Changed += _ => InvalidateMeasure();
            _fade = new MotionValue<double>(this, fade, MotionVectors.Double);
            _fade.Changed += value => Opacity = Math.Clamp(value, 0, 1);
        }
        else
        {
            _height.Jump(height);
            _fade!.Jump(fade);
        }
        Opacity = Math.Clamp(_fade!.Value, 0, 1);
    }

    /// <summary>FLIP after a sort: the row starts <paramref name="delta"/> px away from its new place and springs home.</summary>
    public void Slide(double delta)
    {
        if (Math.Abs(delta) < 0.5 || !ArcMotion.IsFull(this) || !this.IsAttachedToVisualTree())
        {
            return;
        }
        if (_shift is null)
        {
            // One transform per row, moved in place: a new TranslateTransform per frame would re-publish the render transform.
            _slide = new TranslateTransform();
            RenderTransform = _slide;
            _shift = new MotionValue<double>(this, 0, MotionVectors.Double);
            _shift.Changed += value => _slide.Y = value;
        }
        _shift.Jump(delta);
        _slide!.Y = delta;
        _ = _shift.AnimateTo(0, MotionSpec.Spring(ArcMotionPresets.Morph));
    }

    #endregion

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.Handled && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && Line.Kind == TreeTableLineKind.Row)
        {
            Focus(NavigationMethod.Pointer);
            _owner.OnRowClicked(this);
            e.Handled = true;
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        if (ReferenceEquals(e.Source, this))
        {
            _owner.OnRowFocused(this);
        }
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        if (e.Pointer.Type != PointerType.Touch)
        {
            _owner.OnRowHover(this, true);
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _owner.OnRowHover(this, false);
    }
}
