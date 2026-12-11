using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using AvaloniaButton = Avalonia.Controls.Button;

namespace TKCode.Arc;

/// <summary>
/// The DateTimePicker popup surface: side-by-side (or stacked on narrow viewports) Calendar + time readout and
/// multi-column time selector over a footer with Clear, Now, and Confirm. Created on first open and reused.
/// </summary>
[TemplatePart(CalendarPart, typeof(Calendar))]
[TemplatePart(TimeReadoutPart, typeof(PickerRollText))]
[TemplatePart(ColumnsPart, typeof(TimePickerColumnsPanel))]
[TemplatePart(ClearPart, typeof(AvaloniaButton))]
[TemplatePart(NowPart, typeof(AvaloniaButton))]
[TemplatePart(ConfirmPart, typeof(AvaloniaButton))]
[PseudoClasses(CompactPseudoClass, StackedPseudoClass)]
internal sealed class DateTimePickerPanel : TemplatedControl
{
    public const string CalendarPart = "PART_Calendar";
    public const string TimeReadoutPart = "PART_TimeReadout";
    public const string ColumnsPart = "PART_Columns";
    public const string HourScrollPart = "PART_HourScroll";
    public const string HourListPart = "PART_HourList";
    public const string MinuteScrollPart = "PART_MinuteScroll";
    public const string MinuteListPart = "PART_MinuteList";
    public const string SecondScrollPart = "PART_SecondScroll";
    public const string SecondListPart = "PART_SecondList";
    public const string MeridiemScrollPart = "PART_MeridiemScroll";
    public const string MeridiemListPart = "PART_MeridiemList";
    public const string ClearPart = "PART_Clear";
    public const string NowPart = "PART_Now";
    public const string ConfirmPart = "PART_Confirm";

    public const string CompactPseudoClass = ":compact";
    public const string StackedPseudoClass = ":stacked";

    public static readonly StyledProperty<bool> IsStackedProperty =
        AvaloniaProperty.Register<DateTimePickerPanel, bool>(nameof(IsStacked));

    private bool _compact;
    private TimePickerColumn[] _columns = [];
    private readonly List<TimePickerColumn> _visible = new(4);

    /// <summary>Phone widths: tighter panel inset.</summary>
    public bool IsCompact
    {
        get => _compact;
        set
        {
            _compact = value;
            PseudoClasses.Set(CompactPseudoClass, value);
        }
    }

    /// <summary>Narrow viewports (&lt;= 540px): stacks Calendar above the time columns.</summary>
    public bool IsStacked
    {
        get => GetValue(IsStackedProperty);
        set => SetValue(IsStackedProperty, value);
    }

    public Calendar? Calendar { get; private set; }
    public PickerRollText? TimeReadout { get; private set; }
    public TimePickerColumnsPanel? ColumnsPanel { get; private set; }
    public AvaloniaButton? ClearButton { get; private set; }
    public AvaloniaButton? NowButton { get; private set; }
    public AvaloniaButton? ConfirmButton { get; private set; }

    public IReadOnlyList<TimePickerColumn> Columns => _columns;

    public IReadOnlyList<TimePickerColumn> VisibleColumns => _visible;

    public void RefreshVisibleColumns()
    {
        _visible.Clear();
        foreach (var column in _columns)
        {
            if (column.Scroll.IsVisible)
            {
                _visible.Add(column);
            }
        }
    }

    public TimePickerColumn? ColumnOf(TimePickerColumnKind kind)
    {
        foreach (var column in _columns)
        {
            if (column.Kind == kind && column.Scroll.IsVisible)
            {
                return column;
            }
        }
        return null;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsStackedProperty)
        {
            PseudoClasses.Set(StackedPseudoClass, change.GetNewValue<bool>());
        }
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        Calendar = e.NameScope.Find<Calendar>(CalendarPart);
        TimeReadout = e.NameScope.Find<PickerRollText>(TimeReadoutPart);
        ColumnsPanel = e.NameScope.Find<TimePickerColumnsPanel>(ColumnsPart);
        ClearButton = e.NameScope.Find<AvaloniaButton>(ClearPart);
        NowButton = e.NameScope.Find<AvaloniaButton>(NowPart);
        ConfirmButton = e.NameScope.Find<AvaloniaButton>(ConfirmPart);

        var columns = new List<TimePickerColumn>(4);
        AddColumn(columns, e.NameScope, TimePickerColumnKind.Hour, HourScrollPart, HourListPart);
        AddColumn(columns, e.NameScope, TimePickerColumnKind.Minute, MinuteScrollPart, MinuteListPart);
        AddColumn(columns, e.NameScope, TimePickerColumnKind.Second, SecondScrollPart, SecondListPart);
        AddColumn(columns, e.NameScope, TimePickerColumnKind.Meridiem, MeridiemScrollPart, MeridiemListPart);
        _columns = columns.ToArray();
        RefreshVisibleColumns();
    }

    private static void AddColumn(List<TimePickerColumn> target, INameScope scope, TimePickerColumnKind kind,
                                  string scrollName, string listName)
    {
        var scroll = scope.Find<ScrollViewer>(scrollName);
        var list = scope.Find<TimePickerList>(listName);
        if (scroll is not null && list is not null)
        {
            target.Add(new TimePickerColumn(kind, scroll, list));
        }
    }
}

/// <summary>
/// Arranges [Calendar | Divider | TimePane] side by side at desktop widths with TimePane constrained to the Calendar's
/// measured height, or stacked vertically when <see cref="IsStacked"/> is true.
/// </summary>
internal sealed class DateTimePickerBodyPanel : Panel
{
    public static readonly StyledProperty<bool> IsStackedProperty =
        AvaloniaProperty.Register<DateTimePickerBodyPanel, bool>(nameof(IsStacked));

    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<DateTimePickerBodyPanel, double>(nameof(Spacing), 14);

    static DateTimePickerBodyPanel()
    {
        AffectsMeasure<DateTimePickerBodyPanel>(IsStackedProperty, SpacingProperty);
    }

    public bool IsStacked
    {
        get => GetValue(IsStackedProperty);
        set => SetValue(IsStackedProperty, value);
    }

    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    private Size _calendarSize;
    private Size _dividerSize;
    private Size _timeSize;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Children.Count < 3)
        {
            return default;
        }

        var calendar = Children[0];
        var divider = Children[1];
        var timePane = Children[2];
        var gap = Spacing;

        if (!IsStacked)
        {
            calendar.Measure(availableSize);
            _calendarSize = calendar.DesiredSize;

            divider.Measure(new Size(1, _calendarSize.Height));
            _dividerSize = new Size(1, _calendarSize.Height);

            var remainingWidth = double.IsInfinity(availableSize.Width)
                ? double.PositiveInfinity
                : Math.Max(0, availableSize.Width - _calendarSize.Width - _dividerSize.Width - gap * 2);

            timePane.Measure(new Size(remainingWidth, _calendarSize.Height));
            _timeSize = timePane.DesiredSize;

            return new Size(
                _calendarSize.Width + gap * 2 + _dividerSize.Width + _timeSize.Width,
                _calendarSize.Height);
        }

        calendar.Measure(availableSize);
        _calendarSize = calendar.DesiredSize;

        var width = _calendarSize.Width;
        timePane.Measure(new Size(availableSize.Width, availableSize.Height));
        _timeSize = timePane.DesiredSize;
        width = Math.Max(width, _timeSize.Width);

        divider.Measure(new Size(width, 1));
        _dividerSize = new Size(width, 1);

        return new Size(width, _calendarSize.Height + gap * 2 + _dividerSize.Height + _timeSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Children.Count < 3)
        {
            return finalSize;
        }

        var calendar = Children[0];
        var divider = Children[1];
        var timePane = Children[2];
        var gap = Spacing;

        if (!IsStacked)
        {
            var calWidth = _calendarSize.Width;
            var divX = calWidth + gap;
            var timeX = divX + _dividerSize.Width + gap;
            var timeWidth = Math.Max(0, finalSize.Width - timeX);

            calendar.Arrange(new Rect(0, 0, calWidth, finalSize.Height));
            divider.Arrange(new Rect(divX, 0, _dividerSize.Width, finalSize.Height));
            timePane.Arrange(new Rect(timeX, 0, timeWidth, finalSize.Height));
            return finalSize;
        }

        var divY = _calendarSize.Height + gap;
        var timeY = divY + _dividerSize.Height + gap;
        var timeHeight = Math.Max(0, finalSize.Height - timeY);

        calendar.Arrange(new Rect(0, 0, finalSize.Width, _calendarSize.Height));
        divider.Arrange(new Rect(0, divY, finalSize.Width, _dividerSize.Height));
        timePane.Arrange(new Rect(0, timeY, finalSize.Width, timeHeight));
        return finalSize;
    }
}
