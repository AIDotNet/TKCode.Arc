using System.Globalization;
using TKCode.Arc.Localization;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using AvaloniaButton = Avalonia.Controls.Button;

namespace TKCode.Arc;

/// <summary>Raised when the user picks a day.</summary>
public sealed class CalendarDateSelectedEventArgs : RoutedEventArgs
{
    public CalendarDateSelectedEventArgs(RoutedEvent routedEvent, DateOnly date) : base(routedEvent) => Date = date;

    public DateOnly Date { get; }
}

/// <summary>
/// A single-date month calendar. Months slide on one spring-driven strip (arrows, PageUp/PageDown, Today and
/// a bound <see cref="DisplayMonth"/> all travel the same way), the title slides with them, and the selected
/// disc glides between days while each number flips color as the disc passes it. Every month shows six
/// weeks, so the height never changes. Full keyboard model: arrows, Home/End, PageUp/PageDown (Shift = year),
/// Enter/Space; disabled days are skipped in the direction of travel.
/// </summary>
[TemplatePart(StripPart, typeof(CalendarMonthStrip))]
[TemplatePart(TitlePart, typeof(ArcContentSwap))]
[TemplatePart(MonthButtonPart, typeof(AvaloniaButton))]
[TemplatePart(YearButtonPart, typeof(AvaloniaButton))]
[TemplatePart(DecadeTitlePart, typeof(TextBlock))]
[TemplatePart(QuickPickPart, typeof(CalendarQuickPickView))]
[TemplatePart(PreviousPart, typeof(AvaloniaButton))]
[TemplatePart(NextPart, typeof(AvaloniaButton))]
[TemplatePart(TodayPart, typeof(AvaloniaButton))]
[TemplatePart(WeekdaysPart, typeof(CalendarWeekdayRow))]
[PseudoClasses(":year-first")]
public class Calendar : TemplatedControl
{
    public const string StripPart = "PART_Strip";
    public const string TitlePart = "PART_Title";
    /// <summary>Template part name for the month header button.</summary>
    public const string MonthButtonPart = "PART_MonthButton";
    /// <summary>Template part name for the year header button.</summary>
    public const string YearButtonPart = "PART_YearButton";
    /// <summary>Template part name for the decade title text.</summary>
    public const string DecadeTitlePart = "PART_DecadeTitle";
    /// <summary>Template part name for the 3×4 month/year quick-pick grid.</summary>
    public const string QuickPickPart = "PART_QuickPick";
    public const string PreviousPart = "PART_Previous";
    public const string NextPart = "PART_Next";
    public const string TodayPart = "PART_Today";
    public const string WeekdaysPart = "PART_Weekdays";

    /// <summary>Arc renders the calendar at min(100%, 328px).</summary>
    public const double DefaultWidth = 328;

    #region Properties

    /// <summary>The selected date, or null when nothing is selected. Two-way.</summary>
    public static readonly StyledProperty<DateOnly?> SelectedDateProperty =
        AvaloniaProperty.Register<Calendar, DateOnly?>(nameof(SelectedDate), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Any date in the displayed month (normalized to its first day). Defaults to the selection's month, else today's.</summary>
    public static readonly StyledProperty<DateOnly?> DisplayMonthProperty =
        AvaloniaProperty.Register<Calendar, DateOnly?>(nameof(DisplayMonth), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Earliest selectable date; earlier days are disabled. Null means no lower limit.</summary>
    public static readonly StyledProperty<DateOnly?> MinDateProperty =
        AvaloniaProperty.Register<Calendar, DateOnly?>(nameof(MinDate));

    /// <summary>Latest selectable date; later days are disabled. Null means no upper limit.</summary>
    public static readonly StyledProperty<DateOnly?> MaxDateProperty =
        AvaloniaProperty.Register<Calendar, DateOnly?>(nameof(MaxDate));

    /// <summary>Extra disabled days (weekends, booked dates...).</summary>
    public static readonly StyledProperty<Func<DateOnly, bool>?> DisabledDatesProperty =
        AvaloniaProperty.Register<Calendar, Func<DateOnly, bool>?>(nameof(DisabledDates));

    /// <summary>
    /// Optional provider that supplies a <see cref="CalendarDayDecoration"/> (subtext such as lunar date or solar term,
    /// corner badge such as workday/holiday, dot indicator) for any date. Use <see cref="CalendarDayProviders"/> for
    /// built-in Chinese lunar, workday/holiday and composition helpers, and call <see cref="RefreshDays"/> when backing
    /// data updates asynchronously.
    /// </summary>
    public static readonly StyledProperty<Func<DateOnly, CalendarDayDecoration?>?> DayDecorationProviderProperty =
        AvaloniaProperty.Register<Calendar, Func<DateOnly, CalendarDayDecoration?>?>(nameof(DayDecorationProvider));

    /// <summary>Adds a Today button that slides back to the current month and selects today when it is available.</summary>
    public static readonly StyledProperty<bool> ShowTodayProperty =
        AvaloniaProperty.Register<Calendar, bool>(nameof(ShowToday));

    /// <summary>The first day of each week row (default Sunday).</summary>
    public static readonly StyledProperty<DayOfWeek> FirstDayOfWeekProperty =
        AvaloniaProperty.Register<Calendar, DayOfWeek>(nameof(FirstDayOfWeek), DayOfWeek.Sunday);

    /// <summary>Culture for month and weekday names (null = current UI culture).</summary>
    public static readonly StyledProperty<CultureInfo?> CultureProperty =
        AvaloniaProperty.Register<Calendar, CultureInfo?>(nameof(Culture));

    /// <summary>Text of the Today button (default "Today").</summary>
    public static readonly StyledProperty<string> TodayLabelProperty =
        AvaloniaProperty.Register<Calendar, string>(nameof(TodayLabel), "Today");

    /// <summary>The active view mode (Day, Month, or Year). Two-way.</summary>
    public static readonly StyledProperty<CalendarViewMode> ViewModeProperty =
        AvaloniaProperty.Register<Calendar, CalendarViewMode>(nameof(ViewMode), CalendarViewMode.Day, defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Label of the previous-month button (default "Previous month").</summary>
    public static readonly StyledProperty<string> PreviousMonthLabelProperty =
        AvaloniaProperty.Register<Calendar, string>(nameof(PreviousMonthLabel), "Previous month");

    /// <summary>Label of the next-month button (default "Next month").</summary>
    public static readonly StyledProperty<string> NextMonthLabelProperty =
        AvaloniaProperty.Register<Calendar, string>(nameof(NextMonthLabel), "Next month");

    /// <summary>Label of the previous-year button (default "Previous year").</summary>
    public static readonly StyledProperty<string> PreviousYearLabelProperty =
        AvaloniaProperty.Register<Calendar, string>(nameof(PreviousYearLabel), "Previous year");

    /// <summary>Label of the next-year button (default "Next year").</summary>
    public static readonly StyledProperty<string> NextYearLabelProperty =
        AvaloniaProperty.Register<Calendar, string>(nameof(NextYearLabel), "Next year");

    /// <summary>Label of the previous-decade button (default "Previous decade").</summary>
    public static readonly StyledProperty<string> PreviousDecadeLabelProperty =
        AvaloniaProperty.Register<Calendar, string>(nameof(PreviousDecadeLabel), "Previous decade");

    /// <summary>Label of the next-decade button (default "Next decade").</summary>
    public static readonly StyledProperty<string> NextDecadeLabelProperty =
        AvaloniaProperty.Register<Calendar, string>(nameof(NextDecadeLabel), "Next decade");

    /// <summary>Accessible label of the month header button (default "Choose month").</summary>
    public static readonly StyledProperty<string> ChooseMonthLabelProperty =
        AvaloniaProperty.Register<Calendar, string>(nameof(ChooseMonthLabel), "Choose month");

    /// <summary>Accessible label of the year header button (default "Choose year").</summary>
    public static readonly StyledProperty<string> ChooseYearLabelProperty =
        AvaloniaProperty.Register<Calendar, string>(nameof(ChooseYearLabel), "Choose year");

    public static readonly RoutedEvent<CalendarDateSelectedEventArgs> DateSelectedEvent =
        RoutedEvent.Register<Calendar, CalendarDateSelectedEventArgs>(nameof(DateSelected), RoutingStrategies.Bubble);

    // Day colors and font, set by the theme from Arc tokens.
    internal static readonly StyledProperty<IBrush?> DayForegroundProperty =
        AvaloniaProperty.Register<Calendar, IBrush?>(nameof(DayForeground));
    internal static readonly StyledProperty<IBrush?> DayMutedForegroundProperty =
        AvaloniaProperty.Register<Calendar, IBrush?>(nameof(DayMutedForeground));
    internal static readonly StyledProperty<IBrush?> DaySelectedForegroundProperty =
        AvaloniaProperty.Register<Calendar, IBrush?>(nameof(DaySelectedForeground));
    internal static readonly StyledProperty<IBrush?> DayHoverFillProperty =
        AvaloniaProperty.Register<Calendar, IBrush?>(nameof(DayHoverFill));
    internal static readonly StyledProperty<IBrush?> SelectionFillProperty =
        AvaloniaProperty.Register<Calendar, IBrush?>(nameof(SelectionFill));
    internal static readonly StyledProperty<IBrush?> SelectionHoverFillProperty =
        AvaloniaProperty.Register<Calendar, IBrush?>(nameof(SelectionHoverFill));
    internal static readonly StyledProperty<IBrush?> FocusRingBrushProperty =
        AvaloniaProperty.Register<Calendar, IBrush?>(nameof(FocusRingBrush));
    internal static readonly StyledProperty<double> DayFontSizeProperty =
        AvaloniaProperty.Register<Calendar, double>(nameof(DayFontSize), 14);
    internal static readonly StyledProperty<IBrush?> AccentToneBrushProperty =
        AvaloniaProperty.Register<Calendar, IBrush?>(nameof(AccentToneBrush));
    internal static readonly StyledProperty<IBrush?> SuccessToneBrushProperty =
        AvaloniaProperty.Register<Calendar, IBrush?>(nameof(SuccessToneBrush));
    internal static readonly StyledProperty<IBrush?> WarningToneBrushProperty =
        AvaloniaProperty.Register<Calendar, IBrush?>(nameof(WarningToneBrush));
    internal static readonly StyledProperty<IBrush?> DangerToneBrushProperty =
        AvaloniaProperty.Register<Calendar, IBrush?>(nameof(DangerToneBrush));
    internal static readonly StyledProperty<double> SubtextFontSizeProperty =
        AvaloniaProperty.Register<Calendar, double>(nameof(SubtextFontSize), 10);
    internal static readonly StyledProperty<double> BadgeFontSizeProperty =
        AvaloniaProperty.Register<Calendar, double>(nameof(BadgeFontSize), 9);
    internal static readonly StyledProperty<double> DecoratedCellHeightProperty =
        AvaloniaProperty.Register<Calendar, double>(nameof(DecoratedCellHeight), 50);
    internal static readonly StyledProperty<double> DecoratedCornerRadiusProperty =
        AvaloniaProperty.Register<Calendar, double>(nameof(DecoratedCornerRadius), 10);
    internal static readonly StyledProperty<double> QuickPickGapProperty =
        AvaloniaProperty.Register<Calendar, double>(nameof(QuickPickGap), 8);
    internal static readonly StyledProperty<double> QuickPickCornerRadiusProperty =
        AvaloniaProperty.Register<Calendar, double>(nameof(QuickPickCornerRadius), 10);

    internal static readonly DirectProperty<Calendar, string> MonthTitleProperty =
        AvaloniaProperty.RegisterDirect<Calendar, string>(nameof(MonthTitle), o => o.MonthTitle);

    internal static readonly DirectProperty<Calendar, int> TitleDirectionProperty =
        AvaloniaProperty.RegisterDirect<Calendar, int>(nameof(TitleDirection), o => o.TitleDirection);

    internal static readonly DirectProperty<Calendar, string> MonthLabelProperty =
        AvaloniaProperty.RegisterDirect<Calendar, string>(nameof(MonthLabel), o => o.MonthLabel);

    internal static readonly DirectProperty<Calendar, string> YearLabelProperty =
        AvaloniaProperty.RegisterDirect<Calendar, string>(nameof(YearLabel), o => o.YearLabel);

    internal static readonly DirectProperty<Calendar, string> DecadeLabelProperty =
        AvaloniaProperty.RegisterDirect<Calendar, string>(nameof(DecadeLabel), o => o.DecadeLabel);

    internal static readonly DirectProperty<Calendar, bool> IsYearFirstProperty =
        AvaloniaProperty.RegisterDirect<Calendar, bool>(nameof(IsYearFirst), o => o.IsYearFirst);

    internal static readonly DirectProperty<Calendar, bool> IsDayViewProperty =
        AvaloniaProperty.RegisterDirect<Calendar, bool>(nameof(IsDayView), o => o.IsDayView);

    internal static readonly DirectProperty<Calendar, bool> IsMonthViewProperty =
        AvaloniaProperty.RegisterDirect<Calendar, bool>(nameof(IsMonthView), o => o.IsMonthView);

    internal static readonly DirectProperty<Calendar, bool> IsYearViewProperty =
        AvaloniaProperty.RegisterDirect<Calendar, bool>(nameof(IsYearView), o => o.IsYearView);

    internal static readonly DirectProperty<Calendar, bool> IsQuickPickViewProperty =
        AvaloniaProperty.RegisterDirect<Calendar, bool>(nameof(IsQuickPickView), o => o.IsQuickPickView);

    internal static readonly DirectProperty<Calendar, bool> IsYearButtonVisibleProperty =
        AvaloniaProperty.RegisterDirect<Calendar, bool>(nameof(IsYearButtonVisible), o => o.IsYearButtonVisible);

    /// <inheritdoc cref="SelectedDateProperty"/>
    public DateOnly? SelectedDate { get => GetValue(SelectedDateProperty); set => SetValue(SelectedDateProperty, value); }
    public DateOnly? DisplayMonth { get => GetValue(DisplayMonthProperty); set => SetValue(DisplayMonthProperty, value); }
    /// <inheritdoc cref="MinDateProperty"/>
    public DateOnly? MinDate { get => GetValue(MinDateProperty); set => SetValue(MinDateProperty, value); }
    /// <inheritdoc cref="MaxDateProperty"/>
    public DateOnly? MaxDate { get => GetValue(MaxDateProperty); set => SetValue(MaxDateProperty, value); }
    public Func<DateOnly, bool>? DisabledDates { get => GetValue(DisabledDatesProperty); set => SetValue(DisabledDatesProperty, value); }
    /// <inheritdoc cref="DayDecorationProviderProperty"/>
    public Func<DateOnly, CalendarDayDecoration?>? DayDecorationProvider { get => GetValue(DayDecorationProviderProperty); set => SetValue(DayDecorationProviderProperty, value); }
    public bool ShowToday { get => GetValue(ShowTodayProperty); set => SetValue(ShowTodayProperty, value); }
    /// <inheritdoc cref="FirstDayOfWeekProperty"/>
    public DayOfWeek FirstDayOfWeek { get => GetValue(FirstDayOfWeekProperty); set => SetValue(FirstDayOfWeekProperty, value); }
    public CultureInfo? Culture { get => GetValue(CultureProperty); set => SetValue(CultureProperty, value); }
    /// <inheritdoc cref="TodayLabelProperty"/>
    public string TodayLabel { get => GetValue(TodayLabelProperty); set => SetValue(TodayLabelProperty, value); }
    /// <inheritdoc cref="ViewModeProperty"/>
    public CalendarViewMode ViewMode { get => GetValue(ViewModeProperty); set => SetValue(ViewModeProperty, value); }
    /// <inheritdoc cref="PreviousMonthLabelProperty"/>
    public string PreviousMonthLabel { get => GetValue(PreviousMonthLabelProperty); set => SetValue(PreviousMonthLabelProperty, value); }
    /// <inheritdoc cref="NextMonthLabelProperty"/>
    public string NextMonthLabel { get => GetValue(NextMonthLabelProperty); set => SetValue(NextMonthLabelProperty, value); }
    /// <inheritdoc cref="PreviousYearLabelProperty"/>
    public string PreviousYearLabel { get => GetValue(PreviousYearLabelProperty); set => SetValue(PreviousYearLabelProperty, value); }
    /// <inheritdoc cref="NextYearLabelProperty"/>
    public string NextYearLabel { get => GetValue(NextYearLabelProperty); set => SetValue(NextYearLabelProperty, value); }
    /// <inheritdoc cref="PreviousDecadeLabelProperty"/>
    public string PreviousDecadeLabel { get => GetValue(PreviousDecadeLabelProperty); set => SetValue(PreviousDecadeLabelProperty, value); }
    /// <inheritdoc cref="NextDecadeLabelProperty"/>
    public string NextDecadeLabel { get => GetValue(NextDecadeLabelProperty); set => SetValue(NextDecadeLabelProperty, value); }
    /// <inheritdoc cref="ChooseMonthLabelProperty"/>
    public string ChooseMonthLabel { get => GetValue(ChooseMonthLabelProperty); set => SetValue(ChooseMonthLabelProperty, value); }
    /// <inheritdoc cref="ChooseYearLabelProperty"/>
    public string ChooseYearLabel { get => GetValue(ChooseYearLabelProperty); set => SetValue(ChooseYearLabelProperty, value); }

    /// <summary>Raised when the user picks a day (click, Enter / Space, or Today).</summary>
    public event EventHandler<CalendarDateSelectedEventArgs>? DateSelected
    {
        add => AddHandler(DateSelectedEvent, value);
        remove => RemoveHandler(DateSelectedEvent, value);
    }

    internal IBrush? DayForeground { get => GetValue(DayForegroundProperty); set => SetValue(DayForegroundProperty, value); }
    internal IBrush? DayMutedForeground { get => GetValue(DayMutedForegroundProperty); set => SetValue(DayMutedForegroundProperty, value); }
    internal IBrush? DaySelectedForeground { get => GetValue(DaySelectedForegroundProperty); set => SetValue(DaySelectedForegroundProperty, value); }
    internal IBrush? DayHoverFill { get => GetValue(DayHoverFillProperty); set => SetValue(DayHoverFillProperty, value); }
    internal IBrush? SelectionFill { get => GetValue(SelectionFillProperty); set => SetValue(SelectionFillProperty, value); }
    internal IBrush? SelectionHoverFill { get => GetValue(SelectionHoverFillProperty); set => SetValue(SelectionHoverFillProperty, value); }
    internal IBrush? FocusRingBrush { get => GetValue(FocusRingBrushProperty); set => SetValue(FocusRingBrushProperty, value); }
    internal double DayFontSize { get => GetValue(DayFontSizeProperty); set => SetValue(DayFontSizeProperty, value); }
    internal IBrush? AccentToneBrush { get => GetValue(AccentToneBrushProperty); set => SetValue(AccentToneBrushProperty, value); }
    internal IBrush? SuccessToneBrush { get => GetValue(SuccessToneBrushProperty); set => SetValue(SuccessToneBrushProperty, value); }
    internal IBrush? WarningToneBrush { get => GetValue(WarningToneBrushProperty); set => SetValue(WarningToneBrushProperty, value); }
    internal IBrush? DangerToneBrush { get => GetValue(DangerToneBrushProperty); set => SetValue(DangerToneBrushProperty, value); }
    internal double SubtextFontSize { get => GetValue(SubtextFontSizeProperty); set => SetValue(SubtextFontSizeProperty, value); }
    internal double BadgeFontSize { get => GetValue(BadgeFontSizeProperty); set => SetValue(BadgeFontSizeProperty, value); }
    internal double DecoratedCellHeight { get => GetValue(DecoratedCellHeightProperty); set => SetValue(DecoratedCellHeightProperty, value); }
    internal double DecoratedCornerRadius { get => GetValue(DecoratedCornerRadiusProperty); set => SetValue(DecoratedCornerRadiusProperty, value); }
    internal double QuickPickGap { get => GetValue(QuickPickGapProperty); set => SetValue(QuickPickGapProperty, value); }
    internal double QuickPickCornerRadius { get => GetValue(QuickPickCornerRadiusProperty); set => SetValue(QuickPickCornerRadiusProperty, value); }

    private string _monthTitle = string.Empty;
    internal string MonthTitle { get => _monthTitle; private set => SetAndRaise(MonthTitleProperty, ref _monthTitle, value); }

    private int _titleDirection = 1;
    internal int TitleDirection { get => _titleDirection; private set => SetAndRaise(TitleDirectionProperty, ref _titleDirection, value); }

    private string _monthLabel = string.Empty;
    internal string MonthLabel { get => _monthLabel; private set => SetAndRaise(MonthLabelProperty, ref _monthLabel, value); }

    private string _yearLabel = string.Empty;
    internal string YearLabel { get => _yearLabel; private set => SetAndRaise(YearLabelProperty, ref _yearLabel, value); }

    private string _decadeLabel = string.Empty;
    internal string DecadeLabel { get => _decadeLabel; private set => SetAndRaise(DecadeLabelProperty, ref _decadeLabel, value); }

    private bool _isYearFirst;
    internal bool IsYearFirst { get => _isYearFirst; private set => SetAndRaise(IsYearFirstProperty, ref _isYearFirst, value); }

    private bool _isDayView = true;
    internal bool IsDayView { get => _isDayView; private set => SetAndRaise(IsDayViewProperty, ref _isDayView, value); }

    private bool _isMonthView;
    internal bool IsMonthView { get => _isMonthView; private set => SetAndRaise(IsMonthViewProperty, ref _isMonthView, value); }

    private bool _isYearView;
    internal bool IsYearView { get => _isYearView; private set => SetAndRaise(IsYearViewProperty, ref _isYearView, value); }

    private bool _isQuickPickView;
    internal bool IsQuickPickView { get => _isQuickPickView; private set => SetAndRaise(IsQuickPickViewProperty, ref _isQuickPickView, value); }

    private bool _isYearButtonVisible = true;
    internal bool IsYearButtonVisible { get => _isYearButtonVisible; private set => SetAndRaise(IsYearButtonVisibleProperty, ref _isYearButtonVisible, value); }

    #endregion

    private CalendarMonthStrip? _strip;
    private AvaloniaButton? _previous;
    private AvaloniaButton? _next;
    private AvaloniaButton? _todayButton;
    private AvaloniaButton? _monthButton;
    private AvaloniaButton? _yearButton;
    private CalendarWeekdayRow? _weekdays;
    private CalendarQuickPickView? _quickPick;
    private Control? _dayBody;
    private MotionValue<double>? _viewTransition;
    private DateOnly _month;
    private int _decadeStart;
    private DateOnly? _focusedDate;
    private bool _syncingMonth;

    internal CalendarPalette Palette { get; } = new();

    internal DateOnly Today { get; private set; } = ArcToday.Today;

    internal DateOnly ActiveMonth => _month;

    internal int DecadeStart => _decadeStart;

    internal CultureInfo EffectiveCulture => Culture ?? CultureInfo.CurrentUICulture;

    public Calendar()
    {
        _month = CalendarMath.MonthStart(Today);
        _decadeStart = (_month.Year / 10) * 10;
    }

    internal bool IsDateDisabled(DateOnly date) =>
        (MinDate is { } min && date < min) || (MaxDate is { } max && date > max) || DisabledDates?.Invoke(date) == true;

    internal CalendarDayDecoration? GetDayDecoration(DateOnly date)
    {
        var decoration = DayDecorationProvider?.Invoke(date);
        return decoration is { IsEmpty: false } d ? d : null;
    }

    /// <summary>
    /// Re-evaluates <see cref="DisabledDates"/> and <see cref="DayDecorationProvider"/> for all visible month panes
    /// and redraws them (for example after holiday data finishes loading asynchronously).
    /// </summary>
    public void RefreshDays()
    {
        _strip?.Refresh(null);
        _strip?.InvalidateMeasure();
        UpdateHeader(direction: 0);
    }

    /// <summary>Roving tab stop: the day last focused, else the selection, else today, else the first open day.</summary>
    internal DateOnly? TabbableDate(DateOnly month)
    {
        DateOnly? Open(DateOnly? date) => date is { } d && CalendarMath.SameMonth(d, month) && !IsDateDisabled(d) ? d : null;
        var result = Open(_focusedDate) ?? Open(SelectedDate) ?? Open(Today);
        if (result is not null)
        {
            return result;
        }
        var days = DateTime.DaysInMonth(month.Year, month.Month);
        for (var day = 1; day <= days; day++)
        {
            var date = new DateOnly(month.Year, month.Month, day);
            if (!IsDateDisabled(date))
            {
                return date;
            }
        }
        return null;
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _previous?.Click -= OnPreviousClick;
        _next?.Click -= OnNextClick;
        _todayButton?.Click -= OnTodayClick;
        _monthButton?.Click -= OnMonthButtonClick;
        _yearButton?.Click -= OnYearButtonClick;
        _strip = e.NameScope.Find<CalendarMonthStrip>(StripPart);
        _previous = e.NameScope.Find<AvaloniaButton>(PreviousPart);
        _next = e.NameScope.Find<AvaloniaButton>(NextPart);
        _todayButton = e.NameScope.Find<AvaloniaButton>(TodayPart);
        _monthButton = e.NameScope.Find<AvaloniaButton>(MonthButtonPart);
        _yearButton = e.NameScope.Find<AvaloniaButton>(YearButtonPart);
        _weekdays = e.NameScope.Find<CalendarWeekdayRow>(WeekdaysPart);
        _quickPick = e.NameScope.Find<CalendarQuickPickView>(QuickPickPart);
        _dayBody = e.NameScope.Find<Control>("PART_DayBody");
        _previous?.Click += OnPreviousClick;
        _next?.Click += OnNextClick;
        _todayButton?.Click += OnTodayClick;
        _monthButton?.Click += OnMonthButtonClick;
        _yearButton?.Click += OnYearButtonClick;
        UpdatePalette();
        if (_strip is not null)
        {
            _strip.Owner = this;
            _strip.NavigateTo(CalendarMath.MonthIndex(_month), animate: false);
        }
        if (_quickPick is not null)
        {
            _quickPick.Owner = this;
            _quickPick.SyncFromOwner(ViewMode);
        }
        UpdateHeader(direction: 0);
        ApplyViewTransition(1);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ArcToday.Changed += OnTodayChanged;
        ArcLanguage.Changed += OnLanguageChanged;
        OnTodayChanged(null, EventArgs.Empty);
        OnLanguageChanged(null, EventArgs.Empty);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ArcToday.Changed -= OnTodayChanged;
        ArcLanguage.Changed -= OnLanguageChanged;
        _viewTransition?.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        _strip?.Refresh(null);
        UpdateHeader(direction: 0);
        _quickPick?.InvalidateVisual();
    }

    private void OnTodayChanged(object? sender, EventArgs e)
    {
        var today = ArcToday.Today;
        if (today == Today)
        {
            return;
        }
        Today = today;
        _strip?.Refresh(null);
        UpdateHeader(direction: 0);
        _quickPick?.InvalidateVisual();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SelectedDateProperty)
        {
            var oldValue = change.GetOldValue<DateOnly?>();
            var newValue = change.GetNewValue<DateOnly?>();
            if (newValue is { } date && DisplayMonth is null && _strip is null)
            {
                _month = CalendarMath.MonthStart(date);
                _decadeStart = (_month.Year / 10) * 10;
            }
            _strip?.Refresh(CalendarSelectionHandoff.Create(oldValue, newValue, FirstDayOfWeek));
            UpdateHeader(direction: 0);
            _quickPick?.InvalidateVisual();
        }
        else if (change.Property == ViewModeProperty)
        {
            var oldMode = change.GetOldValue<CalendarViewMode>();
            var newMode = change.GetNewValue<CalendarViewMode>();
            if (newMode == CalendarViewMode.Year)
            {
                _decadeStart = (_month.Year / 10) * 10;
            }
            var hadFocus = IsKeyboardFocusWithin;
            var focusVisible = _quickPick?.Classes.Contains(":focus-visible") == true ||
                               _monthButton?.Classes.Contains(":focus-visible") == true ||
                               _yearButton?.Classes.Contains(":focus-visible") == true;
            UpdateHeader(direction: 0);
            _quickPick?.SyncFromOwner(newMode);
            StartViewTransition(oldMode, newMode);
            if (hadFocus)
            {
                var method = focusVisible ? NavigationMethod.Directional : NavigationMethod.Pointer;
                if (newMode == CalendarViewMode.Day)
                {
                    FocusTabbableDay(method);
                }
                else
                {
                    _quickPick?.Focus(method);
                }
            }
        }
        else if (change.Property == DisplayMonthProperty)
        {
            if (!_syncingMonth && change.GetNewValue<DateOnly?>() is { } month)
            {
                GoToMonth(month, raise: false);
            }
        }
        else if (change.Property == MinDateProperty || change.Property == MaxDateProperty ||
                 change.Property == DisabledDatesProperty || change.Property == ShowTodayProperty)
        {
            _strip?.Refresh(null);
            UpdateHeader(direction: 0);
            _quickPick?.InvalidateVisual();
        }
        else if (change.Property == DayDecorationProviderProperty)
        {
            RefreshDays();
        }
        else if (change.Property == FirstDayOfWeekProperty || change.Property == CultureProperty)
        {
            _strip?.Refresh(null);
            UpdateHeader(direction: 0);
            _quickPick?.InvalidateVisual();
        }
        else if (change.Property == TodayLabelProperty || change.Property == PreviousMonthLabelProperty ||
                 change.Property == NextMonthLabelProperty || change.Property == PreviousYearLabelProperty ||
                 change.Property == NextYearLabelProperty || change.Property == PreviousDecadeLabelProperty ||
                 change.Property == NextDecadeLabelProperty || change.Property == ChooseMonthLabelProperty ||
                 change.Property == ChooseYearLabelProperty)
        {
            UpdateHeader(direction: 0);
        }
        else if (change.Property == QuickPickGapProperty || change.Property == QuickPickCornerRadiusProperty)
        {
            _quickPick?.InvalidateVisual();
        }
        else if (change.Property == DayForegroundProperty || change.Property == DayMutedForegroundProperty ||
                 change.Property == DaySelectedForegroundProperty || change.Property == DayHoverFillProperty ||
                 change.Property == SelectionFillProperty || change.Property == SelectionHoverFillProperty ||
                 change.Property == FocusRingBrushProperty || change.Property == DayFontSizeProperty ||
                 change.Property == AccentToneBrushProperty || change.Property == SuccessToneBrushProperty ||
                 change.Property == WarningToneBrushProperty || change.Property == DangerToneBrushProperty ||
                 change.Property == SubtextFontSizeProperty || change.Property == BadgeFontSizeProperty ||
                 change.Property == DecoratedCellHeightProperty || change.Property == DecoratedCornerRadiusProperty ||
                 change.Property == FontFamilyProperty || change.Property == FontWeightProperty)
        {
            UpdatePalette();
            if (change.Property == DecoratedCellHeightProperty)
            {
                _strip?.InvalidateMeasure();
            }
        }
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();
        _month = CalendarMath.MonthStart(DisplayMonth ?? SelectedDate ?? Today);
        _decadeStart = (_month.Year / 10) * 10;
    }

    private void UpdatePalette()
    {
        static Color ColorOf(IBrush? brush) => brush is ISolidColorBrush solid ? solid.Color : Colors.Transparent;
        Palette.ForegroundColor = ColorOf(DayForeground);
        Palette.MutedColor = ColorOf(DayMutedForeground);
        Palette.SelectedForegroundColor = ColorOf(DaySelectedForeground);
        Palette.HoverFill = DayHoverFill ?? Brushes.Transparent;
        Palette.SelectionFill = SelectionFill ?? Brushes.Transparent;
        Palette.SelectionHoverFill = SelectionHoverFill ?? Brushes.Transparent;
        Palette.FocusRing = FocusRingBrush is { } ring ? new Pen(ring, 2) : null;
        Palette.AccentColor = ColorOf(AccentToneBrush);
        Palette.SuccessColor = ColorOf(SuccessToneBrush);
        Palette.WarningColor = ColorOf(WarningToneBrush);
        Palette.DangerColor = ColorOf(DangerToneBrush);
        Palette.FontFamily = FontFamily;
        Palette.FontSize = DayFontSize;
        Palette.SubtextFontSize = SubtextFontSize;
        Palette.BadgeFontSize = BadgeFontSize;
        Palette.DecoratedCellHeight = DecoratedCellHeight;
        Palette.DecoratedCornerRadius = DecoratedCornerRadius;
        Palette.Version++;
        if (_strip is not null)
        {
            foreach (var pane in _strip.Panes)
            {
                pane.InvalidateVisual();
                foreach (var cell in pane.DayCells)
                {
                    cell.InvalidateVisual();
                }
            }
        }
        _quickPick?.InvalidateVisual();
    }

    private void UpdateHeader(int direction)
    {
        var culture = EffectiveCulture;
        if (direction != 0)
        {
            TitleDirection = direction;
        }
        var mode = ViewMode;
        IsDayView = mode == CalendarViewMode.Day;
        IsMonthView = mode == CalendarViewMode.Month;
        IsYearView = mode == CalendarViewMode.Year;
        IsQuickPickView = mode != CalendarViewMode.Day;
        IsYearButtonVisible = mode != CalendarViewMode.Year;

        MonthTitle = _month.ToString(culture.DateTimeFormat.YearMonthPattern, culture);
        var parts = PickerDateFormat.GetYearMonthHeaderParts(_month, culture);
        MonthLabel = parts.MonthText;
        YearLabel = parts.YearText;
        IsYearFirst = parts.YearFirst;
        PseudoClasses.Set(":year-first", parts.YearFirst);
        DecadeLabel = $"{Math.Max(1, _decadeStart)} \u2013 {_decadeStart + 9}";

        _weekdays?.Update(culture, FirstDayOfWeek);

        if (_dayBody is not null)
        {
            KeyboardNavigation.SetTabNavigation(_dayBody, mode == CalendarViewMode.Day
                ? KeyboardNavigationMode.Continue
                : KeyboardNavigationMode.None);
        }
        if (_monthButton is not null)
        {
            AutomationProperties.SetName(_monthButton, $"{MonthLabel}, {ChooseMonthLabel}");
        }
        if (_yearButton is not null)
        {
            AutomationProperties.SetName(_yearButton, $"{YearLabel}, {ChooseYearLabel}");
        }

        bool previousDisabled;
        bool nextDisabled;
        string previousName;
        string nextName;

        if (mode == CalendarViewMode.Month)
        {
            previousDisabled = _month.Year <= 1 || (MinDate is { } min && _month.Year - 1 < min.Year);
            nextDisabled = _month.Year >= 9999 || (MaxDate is { } max && _month.Year + 1 > max.Year);
            previousName = PreviousYearLabel;
            nextName = NextYearLabel;
        }
        else if (mode == CalendarViewMode.Year)
        {
            var prevDecadeEnd = _decadeStart - 1;
            var nextDecadeStart = _decadeStart + 10;
            previousDisabled = prevDecadeEnd < 1 || (MinDate is { } min && prevDecadeEnd < min.Year);
            nextDisabled = nextDecadeStart > 9999 || (MaxDate is { } max && nextDecadeStart > max.Year);
            previousName = PreviousDecadeLabel;
            nextName = NextDecadeLabel;
        }
        else
        {
            previousDisabled = (_month.Year == 1 && _month.Month == 1) ||
                               (MinDate is { } min && CalendarMath.AddMonths(_month, -1) < CalendarMath.MonthStart(min));
            nextDisabled = (_month.Year == 9999 && _month.Month == 12) ||
                           (MaxDate is { } max && CalendarMath.AddMonths(_month, 1) > CalendarMath.MonthStart(max));
            previousName = PreviousMonthLabel;
            nextName = NextMonthLabel;
        }

        if (_previous is not null)
        {
            _previous.IsEnabled = !previousDisabled;
            AutomationProperties.SetName(_previous, previousName);
        }
        if (_next is not null)
        {
            _next.IsEnabled = !nextDisabled;
            AutomationProperties.SetName(_next, nextName);
        }
        if (_todayButton is not null)
        {
            _todayButton.IsEnabled = !IsTodayIdle();
            AutomationProperties.SetName(_todayButton, $"{TodayLabel}, {Today.ToString("D", culture)}");
        }
    }

    private bool TodaySelectable => !IsDateDisabled(Today);

    private bool IsTodayIdle() =>
        ViewMode == CalendarViewMode.Day && CalendarMath.SameMonth(_month, Today) && (!TodaySelectable || SelectedDate == Today);

    private void OnMonthButtonClick(object? sender, RoutedEventArgs e) => SetCurrentValue(ViewModeProperty, CalendarViewMode.Month);

    private void OnYearButtonClick(object? sender, RoutedEventArgs e) => SetCurrentValue(ViewModeProperty, CalendarViewMode.Year);

    private void OnPreviousClick(object? sender, RoutedEventArgs e)
    {
        if (ViewMode == CalendarViewMode.Day)
        {
            if (_month.Year == 1 && _month.Month == 1)
            {
                return;
            }
            GoToMonth(CalendarMath.AddMonths(_month, -1), raise: true);
        }
        else
        {
            StepQuickPickScope(-1);
        }
    }

    private void OnNextClick(object? sender, RoutedEventArgs e)
    {
        if (ViewMode == CalendarViewMode.Day)
        {
            if (_month.Year == 9999 && _month.Month == 12)
            {
                return;
            }
            GoToMonth(CalendarMath.AddMonths(_month, 1), raise: true);
        }
        else
        {
            StepQuickPickScope(1);
        }
    }

    private void OnTodayClick(object? sender, RoutedEventArgs e)
    {
        if (IsTodayIdle())
        {
            return;
        }
        _focusedDate = Today;
        if (ViewMode != CalendarViewMode.Day)
        {
            SetCurrentValue(ViewModeProperty, CalendarViewMode.Day);
        }
        if (!CalendarMath.SameMonth(Today, _month))
        {
            GoToMonth(Today, raise: true);
        }
        if (TodaySelectable && SelectedDate != Today)
        {
            Select(Today);
        }
    }

    internal bool StepQuickPickScope(int direction)
    {
        if (ViewMode == CalendarViewMode.Month)
        {
            var targetYear = _month.Year + direction;
            if (targetYear < 1 || targetYear > 9999)
            {
                return false;
            }
            if (direction < 0 && MinDate is { } min && targetYear < min.Year)
            {
                return false;
            }
            if (direction > 0 && MaxDate is { } max && targetYear > max.Year)
            {
                return false;
            }
            var target = ClampMonthToLimits(new DateOnly(targetYear, _month.Month, 1));
            GoToMonth(target, raise: true);
            return true;
        }
        if (ViewMode == CalendarViewMode.Year)
        {
            var targetDecade = _decadeStart + direction * 10;
            if (direction < 0 && (targetDecade + 9 < 1 || (MinDate is { } min && targetDecade + 9 < min.Year)))
            {
                return false;
            }
            if (direction > 0 && (targetDecade > 9999 || (MaxDate is { } max && targetDecade > max.Year)))
            {
                return false;
            }
            _decadeStart = targetDecade;
            UpdateHeader(direction);
            _quickPick?.InvalidateVisual();
            return true;
        }
        return false;
    }

    internal void CommitYearPick(int year)
    {
        var target = ClampMonthToLimits(new DateOnly(year, _month.Month, 1));
        GoToMonth(target, raise: true);
        SetCurrentValue(ViewModeProperty, CalendarViewMode.Month);
    }

    internal void CommitMonthPick(int month)
    {
        var target = ClampMonthToLimits(new DateOnly(_month.Year, month, 1));
        GoToMonth(target, raise: true);
        SetCurrentValue(ViewModeProperty, CalendarViewMode.Day);
    }

    internal void StepBackViewMode()
    {
        if (ViewMode == CalendarViewMode.Year)
        {
            SetCurrentValue(ViewModeProperty, CalendarViewMode.Month);
        }
        else if (ViewMode == CalendarViewMode.Month)
        {
            SetCurrentValue(ViewModeProperty, CalendarViewMode.Day);
        }
    }

    private DateOnly ClampMonthToLimits(DateOnly month)
    {
        var result = CalendarMath.MonthStart(month);
        if (MinDate is { } min)
        {
            var minMonth = CalendarMath.MonthStart(min);
            if (result < minMonth)
            {
                result = minMonth;
            }
        }
        if (MaxDate is { } max)
        {
            var maxMonth = CalendarMath.MonthStart(max);
            if (result > maxMonth)
            {
                result = maxMonth;
            }
        }
        return result;
    }

    private void StartViewTransition(CalendarViewMode oldMode, CalendarViewMode newMode)
    {
        if (oldMode == newMode)
        {
            return;
        }
        var level = IsLoaded ? ArcMotion.GetEffectiveLevel(this) : ArcMotionLevel.Off;
        if (level == ArcMotionLevel.Off)
        {
            _viewTransition?.Jump(1);
            ApplyViewTransition(1);
            return;
        }
        if (_viewTransition is null)
        {
            _viewTransition = new MotionValue<double>(this, 0, MotionVectors.Double);
            _viewTransition.Changed += ApplyViewTransition;
        }
        else
        {
            _viewTransition.Jump(0);
        }
        ApplyViewTransition(0);
        // Code-driven motion: coordinates opacity and scale across day-body and quick-pick overlays on one progress curve.
        _viewTransition.Start(1, MotionSpec.Tween(ArcMotionPresets.Fast, ArcEasings.Standard));
    }

    private void ApplyViewTransition(double progress)
    {
        var t = Math.Clamp(progress, 0, 1);
        var isFull = ArcMotion.GetEffectiveLevel(this) == ArcMotionLevel.Full;
        var scale = isFull ? 0.96 + 0.04 * t : 1.0;

        if (_dayBody is not null)
        {
            if (IsDayView)
            {
                _dayBody.Opacity = Math.Max(0.01, t);
                SetScale(_dayBody, scale);
            }
            else
            {
                _dayBody.Opacity = 0;
                SetScale(_dayBody, 1.0);
            }
        }

        if (_quickPick is not null)
        {
            if (IsQuickPickView)
            {
                _quickPick.Opacity = Math.Max(0.01, t);
                SetScale(_quickPick, scale);
            }
            else
            {
                _quickPick.Opacity = 0;
                SetScale(_quickPick, 1.0);
            }
        }
    }

    private static void SetScale(Control control, double scale)
    {
        if (Math.Abs(scale - 1.0) < 0.0001)
        {
            if (control.RenderTransform is ScaleTransform existing)
            {
                existing.ScaleX = 1.0;
                existing.ScaleY = 1.0;
            }
            return;
        }
        if (control.RenderTransform is not ScaleTransform transform)
        {
            transform = new ScaleTransform();
            control.RenderTransform = transform;
            control.RenderTransformOrigin = RelativePoint.Center;
        }
        transform.ScaleX = scale;
        transform.ScaleY = scale;
    }

    /// <summary>
    /// Moves keyboard focus to the day that owns the roving tab stop: the day last focused, else the selection, else
    /// today, else the first open day of the shown month. Hosts such as a date picker popup call this so arrow keys work
    /// at once. Returns false when no day can take focus (the calendar is not shown yet, or every day is disabled).
    /// </summary>
    public bool FocusTabbableDay(NavigationMethod method = NavigationMethod.Directional) =>
        TabbableDate(_month) is { } date && _strip?.PresentPane?.FindCell(date) is { } cell && cell.Focus(method);

    /// <summary>Slides to the month containing <paramref name="date"/>.</summary>
    public void GoToMonth(DateOnly date, bool raise = true)
    {
        var month = CalendarMath.MonthStart(date);
        if (month == _month && _strip?.PresentPane is not null)
        {
            return;
        }
        var direction = month > _month ? 1 : -1;
        _month = month;
        _decadeStart = (month.Year / 10) * 10;
        _strip?.NavigateTo(CalendarMath.MonthIndex(month), animate: true);
        UpdateHeader(direction);
        _quickPick?.InvalidateVisual();
        if (raise)
        {
            _syncingMonth = true;
            try
            {
                SetCurrentValue(DisplayMonthProperty, month);
            }
            finally
            {
                _syncingMonth = false;
            }
        }
    }

    private void Select(DateOnly date)
    {
        if (IsDateDisabled(date))
        {
            return;
        }
        _focusedDate = date;
        SetCurrentValue(SelectedDateProperty, date);
        RaiseEvent(new CalendarDateSelectedEventArgs(DateSelectedEvent, date));
    }

    internal void OnDayActivated(DateOnly date) => Select(date);

    internal void OnDayFocused(DateOnly date) => _focusedDate = date;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
        {
            return;
        }
        if (e.Key == Key.Escape && ViewMode != CalendarViewMode.Day)
        {
            e.Handled = true;
            StepBackViewMode();
            return;
        }
        if (ViewMode != CalendarViewMode.Day || e.Source is not CalendarDayCell cell)
        {
            return;
        }
        var date = cell.Date;
        if (e.Key is Key.Enter or Key.Space)
        {
            e.Handled = true;
            Select(date);
            return;
        }
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var firstDay = FirstDayOfWeek;
        (DateOnly Target, int Step)? move = e.Key switch
        {
            Key.Left => (date.AddDays(-1), -1),
            Key.Right => (date.AddDays(1), 1),
            Key.Up => (date.AddDays(-7), -1),
            Key.Down => (date.AddDays(7), 1),
            Key.Home => (date.AddDays(-CalendarMath.Column(date, firstDay)), 1),
            Key.End => (date.AddDays(6 - CalendarMath.Column(date, firstDay)), -1),
            Key.PageUp => (CalendarMath.ShiftMonths(date, shift ? -12 : -1), -1),
            Key.PageDown => (CalendarMath.ShiftMonths(date, shift ? 12 : 1), 1),
            _ => null
        };
        if (move is not { } m)
        {
            return;
        }
        e.Handled = true;
        MoveFocus(date, m.Target, m.Step);
    }

    /// <summary>Clamps a keyboard move to the allowed range and steps past blocked days in the direction of travel.</summary>
    private void MoveFocus(DateOnly from, DateOnly target, int step)
    {
        var next = MinDate is { } min && target < min ? min : MaxDate is { } max && target > max ? max : target;
        for (var tries = 0; tries < 42 && IsDateDisabled(next); tries++)
        {
            next = next.AddDays(step);
        }
        if (IsDateDisabled(next) || next == from)
        {
            return;
        }
        _focusedDate = next;
        if (!CalendarMath.SameMonth(next, _month))
        {
            GoToMonth(next, raise: true);
        }
        else
        {
            _strip?.Refresh(null);
        }
        // Keyboard focus lands on the new day in the same frame the month starts to slide.
        _strip?.PresentPane?.FindCell(next)?.Focus(NavigationMethod.Directional);
    }
}
