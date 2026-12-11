using System.Globalization;
using TKCode.Arc.Localization;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaButton = Avalonia.Controls.Button;

namespace TKCode.Arc;

/// <summary>Raised when <see cref="DateTimePicker.SelectedDateTime"/> changes.</summary>
public sealed class DateTimePickerSelectedDateTimeChangedEventArgs : RoutedEventArgs
{
    /// <summary>Initializes a new instance of <see cref="DateTimePickerSelectedDateTimeChangedEventArgs"/>.</summary>
    public DateTimePickerSelectedDateTimeChangedEventArgs(RoutedEvent routedEvent, DateTime? oldDateTime, DateTime? newDateTime)
        : base(routedEvent)
    {
        OldDateTime = oldDateTime;
        NewDateTime = newDateTime;
    }

    /// <summary>The previous date and time (null when there was none).</summary>
    public DateTime? OldDateTime { get; }

    /// <summary>The new date and time (null after Clear or an emptied field).</summary>
    public DateTime? NewDateTime { get; }
}

/// <summary>
/// Arc date-and-time field: type a date and time (parsed with <see cref="Culture"/>) or open the combined calendar
/// and multi-column time selector popup. Selecting a day or adjusting a time column updates the draft live without
/// closing the popup; Confirm commits the draft, Now commits the current local time, and Clear resets to null.
/// </summary>
[TemplatePart(PopupPart, typeof(ArcPopup))]
[TemplatePart(DropDownButtonPart, typeof(AvaloniaButton))]
[TemplatePart(ValuePart, typeof(Control))]
[TemplatePart(PlaceholderPart, typeof(TextBlock))]
[TemplatePart(TextPresenterPart, typeof(Control))]
[PseudoClasses(OpenPseudoClass)]
public partial class DateTimePicker : FieldTextBox
{
    /// <summary>Template part name of the popup host.</summary>
    public const string PopupPart = "PART_Popup";

    /// <summary>Template part name of the drop-down toggle button.</summary>
    public const string DropDownButtonPart = "PART_DropDownButton";

    /// <summary>Template part name of the rolling value presenter.</summary>
    public const string ValuePart = "PART_Value";

    /// <summary>Template part name of the placeholder text block.</summary>
    public const string PlaceholderPart = "PART_Placeholder";

    /// <summary>Template part name of the text presenter.</summary>
    public const string TextPresenterPart = "PART_TextPresenter";

    /// <summary>Set while the date-time popup is open.</summary>
    public const string OpenPseudoClass = ":open";

    #region Properties

    /// <summary>The picked date and time (two-way). Null shows the placeholder.</summary>
    public static readonly StyledProperty<DateTime?> SelectedDateTimeProperty =
        AvaloniaProperty.Register<DateTimePicker, DateTime?>(nameof(SelectedDateTime), defaultBindingMode: BindingMode.TwoWay, enableDataValidation: true);

    /// <summary>Whether the date-time popup is open (two-way).</summary>
    public static readonly StyledProperty<bool> IsDropDownOpenProperty =
        AvaloniaProperty.Register<DateTimePicker, bool>(nameof(IsDropDownOpen), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Earliest selectable date and time.</summary>
    public static readonly StyledProperty<DateTime?> MinDateTimeProperty =
        AvaloniaProperty.Register<DateTimePicker, DateTime?>(nameof(MinDateTime));

    /// <summary>Latest selectable date and time.</summary>
    public static readonly StyledProperty<DateTime?> MaxDateTimeProperty =
        AvaloniaProperty.Register<DateTimePicker, DateTime?>(nameof(MaxDateTime));

    /// <summary>Extra disabled days (weekends, booked dates...), passed to the calendar.</summary>
    public static readonly StyledProperty<Func<DateOnly, bool>?> DisabledDatesProperty =
        Calendar.DisabledDatesProperty.AddOwner<DateTimePicker>();

    /// <summary>Optional per-day decoration provider (lunar dates, solar terms, holiday/workday badges), passed to the calendar.</summary>
    public static readonly StyledProperty<Func<DateOnly, CalendarDayDecoration?>?> DayDecorationProviderProperty =
        Calendar.DayDecorationProviderProperty.AddOwner<DateTimePicker>();

    /// <summary>Culture for formatting, parsing and the calendar (null = current UI culture).</summary>
    public static readonly StyledProperty<CultureInfo?> CultureProperty =
        Calendar.CultureProperty.AddOwner<DateTimePicker>();

    /// <summary>.NET date-time pattern of the shown value. Null uses the culture's medium date with the active clock format and precision.</summary>
    public static readonly StyledProperty<string?> DisplayFormatProperty =
        AvaloniaProperty.Register<DateTimePicker, string?>(nameof(DisplayFormat));

    /// <summary>Adds a Today button to the calendar header.</summary>
    public static readonly StyledProperty<bool> ShowTodayProperty =
        Calendar.ShowTodayProperty.AddOwner<DateTimePicker>();

    /// <summary>First column of the calendar.</summary>
    public static readonly StyledProperty<DayOfWeek> FirstDayOfWeekProperty =
        Calendar.FirstDayOfWeekProperty.AddOwner<DateTimePicker>();

    /// <summary>Whether seconds are shown and editable in the time columns (default: <see cref="TimePickerPrecision.Second"/>).</summary>
    public static readonly StyledProperty<TimePickerPrecision> PrecisionProperty =
        AvaloniaProperty.Register<DateTimePicker, TimePickerPrecision>(nameof(Precision), TimePickerPrecision.Second);

    /// <summary>12-hour, 24-hour, or automatic clock format based on <see cref="Culture"/>.</summary>
    public static readonly StyledProperty<TimePickerClockFormat> ClockFormatProperty =
        AvaloniaProperty.Register<DateTimePicker, TimePickerClockFormat>(nameof(ClockFormat), TimePickerClockFormat.Auto);

    /// <summary>Step in minutes between minute column entries (clamped to 1..60).</summary>
    public static readonly StyledProperty<int> MinuteStepProperty =
        AvaloniaProperty.Register<DateTimePicker, int>(nameof(MinuteStep), 1, coerce: (_, v) => Math.Clamp(v, 1, 60));

    /// <summary>Step in seconds between second column entries (clamped to 1..30).</summary>
    public static readonly StyledProperty<int> SecondStepProperty =
        AvaloniaProperty.Register<DateTimePicker, int>(nameof(SecondStep), 1, coerce: (_, v) => Math.Clamp(v, 1, 30));

    /// <summary>Whether the Now action button is shown in the popup footer.</summary>
    public static readonly StyledProperty<bool> ShowNowProperty =
        AvaloniaProperty.Register<DateTimePicker, bool>(nameof(ShowNow), true);

    /// <summary>Footer button text that clears the value (Arc: "Clear").</summary>
    public static readonly StyledProperty<string> ClearTextProperty =
        AvaloniaProperty.Register<DateTimePicker, string>(nameof(ClearText), "Clear");

    /// <summary>Footer button text that commits the current local date and time (Arc: "Now").</summary>
    public static readonly StyledProperty<string> NowTextProperty =
        AvaloniaProperty.Register<DateTimePicker, string>(nameof(NowText), "Now");

    /// <summary>Footer button text that confirms the draft selection (Arc: "Confirm").</summary>
    public static readonly StyledProperty<string> ConfirmTextProperty =
        AvaloniaProperty.Register<DateTimePicker, string>(nameof(ConfirmText), "Confirm");

    /// <summary>Raised when <see cref="SelectedDateTime"/> changes.</summary>
    public static readonly RoutedEvent<DateTimePickerSelectedDateTimeChangedEventArgs> SelectedDateTimeChangedEvent =
        RoutedEvent.Register<DateTimePicker, DateTimePickerSelectedDateTimeChangedEventArgs>(nameof(SelectedDateTimeChanged), RoutingStrategies.Bubble);

    /// <summary>The picked date and time.</summary>
    public DateTime? SelectedDateTime { get => GetValue(SelectedDateTimeProperty); set => SetValue(SelectedDateTimeProperty, value); }

    /// <summary>Whether the date-time popup is open.</summary>
    public bool IsDropDownOpen { get => GetValue(IsDropDownOpenProperty); set => SetValue(IsDropDownOpenProperty, value); }

    /// <summary>Earliest selectable date and time.</summary>
    public DateTime? MinDateTime { get => GetValue(MinDateTimeProperty); set => SetValue(MinDateTimeProperty, value); }

    /// <summary>Latest selectable date and time.</summary>
    public DateTime? MaxDateTime { get => GetValue(MaxDateTimeProperty); set => SetValue(MaxDateTimeProperty, value); }

    /// <summary>Extra disabled days.</summary>
    public Func<DateOnly, bool>? DisabledDates { get => GetValue(DisabledDatesProperty); set => SetValue(DisabledDatesProperty, value); }

    /// <inheritdoc cref="DayDecorationProviderProperty"/>
    public Func<DateOnly, CalendarDayDecoration?>? DayDecorationProvider { get => GetValue(DayDecorationProviderProperty); set => SetValue(DayDecorationProviderProperty, value); }

    /// <summary>Culture for formatting, parsing and the calendar.</summary>
    public CultureInfo? Culture { get => GetValue(CultureProperty); set => SetValue(CultureProperty, value); }

    /// <summary>.NET date-time pattern of the shown value.</summary>
    public string? DisplayFormat { get => GetValue(DisplayFormatProperty); set => SetValue(DisplayFormatProperty, value); }

    /// <summary>Adds a Today button to the calendar header.</summary>
    public bool ShowToday { get => GetValue(ShowTodayProperty); set => SetValue(ShowTodayProperty, value); }

    /// <summary>First column of the calendar.</summary>
    public DayOfWeek FirstDayOfWeek { get => GetValue(FirstDayOfWeekProperty); set => SetValue(FirstDayOfWeekProperty, value); }

    /// <summary>Time precision of the picker (<see cref="TimePickerPrecision.Minute"/> or <see cref="TimePickerPrecision.Second"/>).</summary>
    public TimePickerPrecision Precision { get => GetValue(PrecisionProperty); set => SetValue(PrecisionProperty, value); }

    /// <summary>12-hour, 24-hour, or automatic clock format.</summary>
    public TimePickerClockFormat ClockFormat { get => GetValue(ClockFormatProperty); set => SetValue(ClockFormatProperty, value); }

    /// <summary>Step in minutes between minute column entries (1..60).</summary>
    public int MinuteStep { get => GetValue(MinuteStepProperty); set => SetValue(MinuteStepProperty, value); }

    /// <summary>Step in seconds between second column entries (1..30).</summary>
    public int SecondStep { get => GetValue(SecondStepProperty); set => SetValue(SecondStepProperty, value); }

    /// <summary>Whether the Now action button is shown in the popup footer.</summary>
    public bool ShowNow { get => GetValue(ShowNowProperty); set => SetValue(ShowNowProperty, value); }

    /// <summary>Footer clear button text.</summary>
    public string ClearText { get => GetValue(ClearTextProperty); set => SetValue(ClearTextProperty, value); }

    /// <summary>Footer Now button text.</summary>
    public string NowText { get => GetValue(NowTextProperty); set => SetValue(NowTextProperty, value); }

    /// <summary>Footer Confirm button text.</summary>
    public string ConfirmText { get => GetValue(ConfirmTextProperty); set => SetValue(ConfirmTextProperty, value); }

    /// <summary>Raised when <see cref="SelectedDateTime"/> changes.</summary>
    public event EventHandler<DateTimePickerSelectedDateTimeChangedEventArgs>? SelectedDateTimeChanged
    {
        add => AddHandler(SelectedDateTimeChangedEvent, value);
        remove => RemoveHandler(SelectedDateTimeChangedEvent, value);
    }

    #endregion

    /// <summary>Close delay after picking Now in full motion so the visual confirmation settles first.</summary>
    internal static readonly TimeSpan CloseDelay = TimeSpan.FromMilliseconds(300);

    private ArcPopup? _popup;
    private AvaloniaButton? _dropDownButton;
    private PickerRollText? _value;
    private TextBlock? _placeholder;
    private Control? _textPresenter;
    private DateTimePickerPanel? _panel;
    private PickerShake? _shake;
    private readonly List<PickerRollSegment> _parts = new();
    private readonly List<PickerRollSegment> _timeParts = new();
    private string _formatted = string.Empty;
    private bool _dirty;
    private bool _syncingText;
    private bool _keyboardOpen;
    private bool _centerPending;
    private DateOnly? _draftDate;
    private TimeOnly _draftTime;
    private TimeOnly _lastShownDraftTime;
    private IDisposable? _closeTimer;
    private DateTimePickerAutomationPeer? _peer;
    private Field? _field;
    private MotionValue<double>? _hintFade;

    static DateTimePicker()
    {
        PlaceholderProperty.OverrideDefaultValue<DateTimePicker>("Select date and time");
        PlaceholderTextProperty.OverrideDefaultValue<DateTimePicker>("Select date and time");
        AcceptsReturnProperty.OverrideDefaultValue<DateTimePicker>(false);
    }

    /// <summary>Initializes a new <see cref="DateTimePicker"/>.</summary>
    public DateTimePicker()
    {
        AttachedToVisualTree += (_, _) =>
        {
            ArcLanguage.Changed -= OnLanguageChanged;
            ArcLanguage.Changed += OnLanguageChanged;
            UpdateValueAutomation();
        };
    }

    internal CultureInfo EffectiveCulture => Culture ?? CultureInfo.CurrentUICulture;

    internal string EffectivePattern => PickerDateTimeFormat.Effective(DisplayFormat, ClockFormat, Precision, EffectiveCulture);

    internal DateTimePickerPanel? Panel => _panel;

    internal Calendar? PopupCalendar => _panel?.Calendar;

    internal ArcPopup? Popup => _popup;

    /// <summary>Re-evaluates <see cref="DisabledDates"/> and <see cref="DayDecorationProvider"/> on the popup calendar.</summary>
    public void RefreshDays()
    {
        _panel?.Calendar?.RefreshDays();
    }

    /// <summary>The value as shown (empty without a value).</summary>
    public string FormattedValue => _formatted;

    /// <summary>True when the date and time may be picked (inside <see cref="MinDateTime"/>/<see cref="MaxDateTime"/> and not excluded by <see cref="DisabledDates"/>).</summary>
    public bool IsDateTimeAllowed(DateTime dateTime) =>
        !(MinDateTime is { } min && dateTime < min) &&
        !(MaxDateTime is { } max && dateTime > max) &&
        DisabledDates?.Invoke(DateOnly.FromDateTime(dateTime)) != true;

    /// <summary>Reads typed text. Override to accept other notations; the default tries the display pattern, ISO formats, the culture's patterns, then a lenient parse.</summary>
    protected virtual bool TryParseDateTime(string text, out DateTime dateTime) =>
        PickerDateTimeFormat.TryParse(text, EffectivePattern, ClockFormat, Precision, EffectiveCulture, out dateTime);

    #region Template

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        _dropDownButton?.Click -= OnDropDownButtonClick;
        if (_popup is not null)
        {
            _popup.Closed -= OnPopupClosed;
            _popup.Opened -= OnPopupOpened;
            _popup.Child = null;
        }
        if (Frame is not null)
        {
            Frame.RemoveHandler(PointerPressedEvent, OnFramePressed);
        }
        _value?.Settled -= OnValueSettled;

        base.OnApplyTemplate(e);

        _popup = e.NameScope.Find<ArcPopup>(PopupPart);
        _dropDownButton = e.NameScope.Find<AvaloniaButton>(DropDownButtonPart);
        _value = e.NameScope.Find<PickerRollText>(ValuePart);
        _placeholder = e.NameScope.Find<TextBlock>(PlaceholderPart);
        _textPresenter = e.NameScope.Find<Control>(TextPresenterPart);
        _field = e.NameScope.Find<Field>("PART_Field");
        _hintFade = null;

        _dropDownButton?.Click += OnDropDownButtonClick;
        if (Frame is not null)
        {
            Frame.AddHandler(PointerPressedEvent, OnFramePressed, RoutingStrategies.Tunnel, handledEventsToo: true);
            _shake = new PickerShake(Frame);
        }
        _value?.Settled += OnValueSettled;

        if (_popup is not null)
        {
            _popup.PlacementTarget = Frame;
            _popup.OverlayInputPassThroughElement = Frame;
            _popup.Closed += OnPopupClosed;
            _popup.Opened += OnPopupOpened;
            if (_panel is not null)
            {
                _popup.Child = _panel;
            }
        }
        _panel ??= _popup?.Surface as DateTimePickerPanel;

        SyncText();
        UpdateValue(animate: false, direction: 1);
        UpdateFrame();
        if (IsDropDownOpen)
        {
            OpenPopup();
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => _peer = new DateTimePickerAutomationPeer(this);

    #endregion

    #region Value

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == PlaceholderProperty)
        {
            // FieldTextBox copies Placeholder at PlaceholderText's current priority. The theme supplies this
            // fallback as a binding so an app value on PlaceholderText remains in control.
            return;
        }
        base.OnPropertyChanged(change);
        if (change.Property == SelectedDateTimeProperty)
        {
            var oldDateTime = change.GetOldValue<DateTime?>();
            var newDateTime = change.GetNewValue<DateTime?>();
            var direction = oldDateTime is { } o && newDateTime is { } n && n < o ? -1 : 1;
            SyncText();
            UpdateValue(animate: true, direction);
            if (IsDropDownOpen && _panel is not null && !_committingNow)
            {
                InitializeDraftFromSelection();
                SyncPanel();
            }
            RaiseEvent(new DateTimePickerSelectedDateTimeChangedEventArgs(SelectedDateTimeChangedEvent, oldDateTime, newDateTime));
        }
        else if (change.Property == TextProperty)
        {
            if (!_syncingText)
            {
                _dirty = (Text ?? string.Empty) != _formatted;
                PreviewTypedDate();
                UpdateOverlay();
            }
        }
        else if (change.Property == IsDropDownOpenProperty)
        {
            if (change.GetNewValue<bool>())
            {
                OpenPopup();
            }
            else
            {
                ClosePopup();
            }
        }
        else if (change.Property == CultureProperty || change.Property == DisplayFormatProperty ||
                 change.Property == PrecisionProperty || change.Property == ClockFormatProperty)
        {
            if (change.Property == PrecisionProperty)
            {
                _draftTime = NormalizeTime(_draftTime);
            }
            if (!_dirty)
            {
                SyncText();
            }
            UpdateValue(animate: false, direction: 1);
            if (_panel is not null)
            {
                SyncPanel();
            }
        }
        else if (change.Property == MinuteStepProperty || change.Property == SecondStepProperty)
        {
            if (_panel is not null)
            {
                ConfigureColumns();
                UpdateColumnSelection();
                CenterColumns();
            }
        }
        else if (change.Property == MinDateTimeProperty || change.Property == MaxDateTimeProperty ||
                 change.Property == DisabledDatesProperty || change.Property == DayDecorationProviderProperty ||
                 change.Property == ShowTodayProperty || change.Property == FirstDayOfWeekProperty)
        {
            if (change.Property == MinDateTimeProperty || change.Property == MaxDateTimeProperty)
            {
                ClampDraftTimeToBounds(animateColumns: false);
            }
            if (_panel is not null)
            {
                SyncPanel();
            }
        }
        else if (change.Property == ShowNowProperty || change.Property == ClearTextProperty ||
                 change.Property == NowTextProperty || change.Property == ConfirmTextProperty)
        {
            UpdatePanelControls(animate: false);
        }
        else if (change.Property == PlaceholderTextProperty)
        {
            UpdateValue(animate: false, direction: 1);
        }
        else if (change.Property == LabelProperty || change.Property == DescriptionProperty ||
                 change.Property == EffectiveErrorMessageProperty)
        {
            UpdateValueAutomation();
        }
        else if (change.Property == IsFocusedProperty)
        {
            UpdateFrame();
            UpdateOverlay();
        }
    }

    private void SyncText()
    {
        _formatted = SelectedDateTime is { } dt ? PickerDateTimeFormat.Format(dt, EffectivePattern, EffectiveCulture) : string.Empty;
        _syncingText = true;
        try
        {
            SetCurrentValue(TextProperty, _formatted);
            if (IsFocused)
            {
                SetCurrentValue(CaretIndexProperty, _formatted.Length);
            }
        }
        finally
        {
            _syncingText = false;
        }
        _dirty = false;
        UpdateOverlay();
    }

    private void UpdateValue(bool animate, int direction)
    {
        if (_value is not null)
        {
            if (SelectedDateTime is { } dt)
            {
                PickerDateTimeFormat.FormatParts(dt, EffectivePattern, EffectiveCulture, _parts);
                _value.Show(_parts, placeholder: false, direction, animate, exitDirection: 1);
            }
            else
            {
                _value.Show(PlaceholderText ?? string.Empty, placeholder: true, direction: -1, animate, exitDirection: 1);
            }
            UpdateOverlay();
        }
        UpdateValueAutomation();
    }

    private void OnValueSettled(object? sender, EventArgs e) => UpdateOverlay();

    private void UpdateOverlay()
    {
        if (_value is null)
        {
            return;
        }
        var rolling = _value.IsRolling;
        var overlay = !_dirty && (!IsFocused || rolling || SelectedDateTime is null);
        _value.IsVisible = overlay;
        _textPresenter?.Opacity = overlay && SelectedDateTime is not null ? 0 : 1;
        _placeholder?.IsVisible = !overlay && string.IsNullOrEmpty(Text);
    }

    private void PreviewTypedDate()
    {
        if (!IsDropDownOpen || PopupCalendar is not { } calendar || string.IsNullOrWhiteSpace(Text))
        {
            return;
        }
        if (TryParseDateTime(Text!, out var dt))
        {
            calendar.GoToMonth(DateOnly.FromDateTime(dt), raise: true);
        }
    }

    /// <summary>Commits typed text: empty clears, a valid allowed date-time is picked, anything else shakes and reverts.</summary>
    internal bool CommitText()
    {
        if (!_dirty)
        {
            return true;
        }
        var text = Text ?? string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            SetCurrentValue(SelectedDateTimeProperty, null);
            SyncText();
            return true;
        }
        if (TryParseDateTime(text, out var dateTime))
        {
            var normalized = DateTime.SpecifyKind(
                PickerDateTimeFormat.Normalize(dateTime, Precision),
                SelectedDateTime?.Kind ?? dateTime.Kind);
            if (IsDateTimeAllowed(normalized))
            {
                if (SelectedDateTime == normalized)
                {
                    SyncText();
                }
                else
                {
                    SetCurrentValue(SelectedDateTimeProperty, normalized);
                }
                return true;
            }
        }
        SyncText();
        _shake?.Play();
        return false;
    }

    private void UpdateValueAutomation()
    {
        var shown = SelectedDateTime is null ? PlaceholderText : _formatted;
        FormFieldHost.SetHelpText(this, FieldText.HelpText(string.IsNullOrEmpty(Description) ? shown : $"{shown}. {Description}", EffectiveErrorMessage));
        if (_panel is not null)
        {
            var name = string.IsNullOrWhiteSpace(Label)
                ? PickerLangResources.Get(PickerLangResourceKind.DateTimePicker)
                : PickerLangResources.Format(PickerLangResourceKind.DateTimePickerFor, Label);
            AutomationProperties.SetName(_panel, name.Trim());
        }
    }

    #endregion

    #region Popup & Draft

    private void OnDropDownButtonClick(object? sender, RoutedEventArgs e)
    {
        _keyboardOpen = false;
        SetCurrentValue(IsDropDownOpenProperty, !IsDropDownOpen);
        if (!IsFocused && !(_panel?.IsKeyboardFocusWithin ?? false))
        {
            Focus(NavigationMethod.Pointer);
        }
    }

    private void OnFramePressed(object? sender, PointerPressedEventArgs e)
    {
        if (!IsEffectivelyEnabled || IsDropDownOpen || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        if (e.Source is Visual source && _dropDownButton is not null &&
            (ReferenceEquals(source, _dropDownButton) || _dropDownButton.IsVisualAncestorOf(source)))
        {
            return;
        }
        _keyboardOpen = false;
        SetCurrentValue(IsDropDownOpenProperty, true);
    }

    private void EnsurePanel()
    {
        if (_panel is not null || _popup is null)
        {
            return;
        }
        _panel = new DateTimePickerPanel();
        _popup.Child = _panel;
        _panel.ApplyTemplate();

        if (_panel.Calendar is { } calendar)
        {
            calendar.DateSelected += OnCalendarDateSelected;
        }
        if (_panel.ClearButton is { } clear)
        {
            clear.Click += OnClearClick;
        }
        if (_panel.NowButton is { } now)
        {
            now.Click += OnNowClick;
        }
        if (_panel.ConfirmButton is { } confirm)
        {
            confirm.Click += OnConfirmClick;
        }

        HookColumns(_panel);
        _panel.KeyDown += OnPanelKeyDown;
        _panel.LostFocus += OnPanelLostFocus;
        UpdateValueAutomation();
    }

    private void InitializeDraftFromSelection()
    {
        if (SelectedDateTime is { } dt)
        {
            _draftDate = DateOnly.FromDateTime(dt);
            _draftTime = NormalizeTime(TimeOnly.FromDateTime(dt));
            _lastShownDraftTime = _draftTime;
            ClampDraftTimeToBounds(animateColumns: false);
        }
        else
        {
            _draftDate = null;
            _draftTime = ResolveDefaultDraftTime();
            _lastShownDraftTime = _draftTime;
        }
    }

    private TimeOnly NormalizeTime(TimeOnly time) =>
        Precision == TimePickerPrecision.Second
            ? new TimeOnly(time.Hour, time.Minute, time.Second)
            : new TimeOnly(time.Hour, time.Minute, 0);

    private void SyncPanel()
    {
        if (_panel is null)
        {
            return;
        }
        if (_panel.Calendar is { } calendar)
        {
            calendar.MinDate = EffectiveCalendarMinDate();
            calendar.MaxDate = MaxDateTime is { } max ? DateOnly.FromDateTime(max) : null;
            calendar.DisabledDates = DisabledDates;
            calendar.DayDecorationProvider = DayDecorationProvider;
            calendar.ShowToday = ShowToday;
            calendar.FirstDayOfWeek = FirstDayOfWeek;
            calendar.Culture = Culture;
            if (calendar.SelectedDate != _draftDate)
            {
                calendar.SelectedDate = _draftDate;
            }
        }
        ConfigureColumns();
        ActivateColumns();
        _centerPending = true;
        CenterColumns();
        UpdatePanelControls(animate: _popup?.IsOpen == true);
    }

    private void UpdatePanelControls(bool animate)
    {
        if (_panel is null)
        {
            return;
        }
        UpdateTimeReadout(animate);

        if (_panel.ClearButton is { } clear)
        {
            clear.Content = ClearText;
            clear.IsEnabled = SelectedDateTime is not null || _draftDate is not null;
        }
        if (_panel.NowButton is { } now)
        {
            now.Content = NowText;
            now.IsVisible = ShowNow;
            var currentNow = PickerDateTimeFormat.Normalize(CurrentNow(), Precision);
            now.IsEnabled = IsDateTimeAllowed(currentNow);
        }
        if (_panel.ConfirmButton is { } confirm)
        {
            confirm.Content = ConfirmText;
            confirm.IsEnabled = _draftDate is { } d &&
                IsDateTimeAllowed(PickerDateTimeFormat.Normalize(d.ToDateTime(_draftTime, SelectedDateTime?.Kind ?? DateTimeKind.Unspecified), Precision));
        }
    }

    private void UpdateTimeReadout(bool animate)
    {
        if (_panel?.TimeReadout is not { } readout)
        {
            return;
        }
        var pattern = PickerDateTimeFormat.Uses24Hour(ClockFormat, EffectiveCulture)
            ? (Precision == TimePickerPrecision.Second ? "HH:mm:ss" : "HH:mm")
            : (Precision == TimePickerPrecision.Second ? "h:mm:ss tt" : "h:mm tt");
        var date = _draftDate ?? ArcToday.Today;
        PickerDateTimeFormat.FormatParts(date.ToDateTime(_draftTime), pattern, EffectiveCulture, _timeParts);
        var direction = _draftTime < _lastShownDraftTime ? -1 : 1;
        _lastShownDraftTime = _draftTime;
        readout.Show(_timeParts, placeholder: _draftDate is null, direction, animate);
    }

    private void OpenPopup()
    {
        _closeTimer?.Dispose();
        _closeTimer = null;
        if (_popup is null || !IsEffectivelyEnabled)
        {
            if (!IsEffectivelyEnabled)
            {
                SetCurrentValue(IsDropDownOpenProperty, false);
            }
            return;
        }
        EnsurePanel();
        if (_panel?.Calendar is { } cal)
        {
            cal.ViewMode = CalendarViewMode.Day;
        }
        InitializeDraftFromSelection();
        SyncPanel();
        PopupCalendar?.GoToMonth(_draftDate ?? ArcToday.Today, raise: true);
        SizePanel();
        PseudoClasses.Set(OpenPseudoClass, true);
        UpdateFrame();
        FadeHint(hidden: true);
        if (!_popup.IsOpen)
        {
            _popup.IsOpen = true;
        }
        _peer?.RaiseExpandChanged(true);
    }

    private void SizePanel()
    {
        if (_panel is null || _popup is null)
        {
            return;
        }
        var viewport = ArcViewport.GetSize(this)?.Width ?? double.PositiveInfinity;
        var stacked = viewport <= 620;
        var compact = viewport <= 360;
        _panel.IsStacked = stacked;
        _panel.IsCompact = compact;
        if (double.IsFinite(viewport))
        {
            _panel.MaxWidth = Math.Max(0, viewport - 32);
            _panel.Width = compact && Frame is not null && Frame.Bounds.Width > 0 ? Frame.Bounds.Width : double.NaN;
        }
        else
        {
            _panel.MaxWidth = double.PositiveInfinity;
            _panel.Width = double.NaN;
        }
    }

    private void OnPopupOpened(object? sender, EventArgs e)
    {
        if (_centerPending)
        {
            CenterColumns();
        }
        if (!_keyboardOpen)
        {
            return;
        }
        _keyboardOpen = false;
        Dispatcher.UIThread.Post(FocusCalendar, DispatcherPriority.Loaded);
    }

    internal void FocusCalendar()
    {
        if (IsDropDownOpen)
        {
            PopupCalendar?.FocusTabbableDay();
        }
    }

    private void ClosePopup()
    {
        _closeTimer?.Dispose();
        _closeTimer = null;
        StopColumnMotions();
        PseudoClasses.Set(OpenPseudoClass, false);
        UpdateFrame();
        FadeHint(hidden: false);
        if (_popup is null)
        {
            return;
        }
        var focusInside = _panel?.IsKeyboardFocusWithin == true;
        if (_popup.IsOpen)
        {
            _popup.IsOpen = false;
        }
        if (focusInside)
        {
            Focus(NavigationMethod.Unspecified);
        }
        _peer?.RaiseExpandChanged(false);
    }

    private void OnPopupClosed(object? sender, EventArgs e)
    {
        if (IsDropDownOpen)
        {
            SetCurrentValue(IsDropDownOpenProperty, false);
        }
    }

    private void OnCalendarDateSelected(object? sender, CalendarDateSelectedEventArgs e)
    {
        _draftDate = e.Date;
        ClampDraftTimeToBounds(animateColumns: true);
        UpdateColumnSelection();
        UpdatePanelControls(animate: true);
    }

    private void OnClearClick(object? sender, RoutedEventArgs e)
    {
        _draftDate = null;
        _draftTime = new TimeOnly(0, 0, 0);
        SetCurrentValue(SelectedDateTimeProperty, null);
        Close();
    }

    private bool _committingNow;

    private DateTime CurrentNow() =>
        SelectedDateTime?.Kind == DateTimeKind.Utc ? DateTime.UtcNow : DateTime.Now;

    private void OnNowClick(object? sender, RoutedEventArgs e)
    {
        var now = PickerDateTimeFormat.Normalize(CurrentNow(), Precision);
        if (!IsDateTimeAllowed(now))
        {
            UpdatePanelControls(animate: true);
            return;
        }
        _draftDate = DateOnly.FromDateTime(now);
        _draftTime = TimeOnly.FromDateTime(now);
        if (_panel?.Calendar is { } cal)
        {
            cal.ViewMode = CalendarViewMode.Day;
            cal.SelectedDate = _draftDate;
            cal.GoToMonth(_draftDate.Value, raise: true);
        }
        UpdateColumnSelection();
        CenterColumns();
        UpdatePanelControls(animate: true);
        _committingNow = true;
        try
        {
            SetCurrentValue(SelectedDateTimeProperty, now);
        }
        finally
        {
            _committingNow = false;
        }
        ScheduleClose();
    }

    private void OnConfirmClick(object? sender, RoutedEventArgs e)
    {
        if (_draftDate is not { } d)
        {
            return;
        }
        ClampDraftTimeToBounds(animateColumns: false);
        var kind = SelectedDateTime?.Kind ?? DateTimeKind.Unspecified;
        var candidate = PickerDateTimeFormat.Normalize(d.ToDateTime(_draftTime, kind), Precision);
        if (!IsDateTimeAllowed(candidate))
        {
            UpdatePanelControls(animate: true);
            return;
        }
        SetCurrentValue(SelectedDateTimeProperty, candidate);
        Close();
    }

    private void ScheduleClose()
    {
        _closeTimer?.Dispose();
        _closeTimer = null;
        if (!IsLoaded || ArcMotion.GetEffectiveLevel(this) != ArcMotionLevel.Full)
        {
            Close();
            return;
        }
        _closeTimer = DispatcherTimer.RunOnce(Close, CloseDelay);
    }

    private void Close()
    {
        _closeTimer?.Dispose();
        _closeTimer = null;
        var focusInside = _panel?.IsKeyboardFocusWithin == true;
        SetCurrentValue(IsDropDownOpenProperty, false);
        if (focusInside)
        {
            Focus(NavigationMethod.Unspecified);
        }
    }

    private void OnPanelKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled)
        {
            return;
        }
        if (e.Key == Key.Up && e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            e.Handled = true;
            Close();
            return;
        }
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (_panel?.Calendar is { } cal && cal.ViewMode != CalendarViewMode.Day)
            {
                cal.StepBackViewMode();
            }
            else
            {
                Close();
            }
            return;
        }
        if (FromColumns(e.Source) && HandleColumnKey(e))
        {
            e.Handled = true;
        }
    }

    private void OnPanelLostFocus(object? sender, RoutedEventArgs e) =>
        Dispatcher.UIThread.Post(CheckFocusLeft, DispatcherPriority.Input);

    private void CheckFocusLeft()
    {
        if (IsFocused || _panel?.IsKeyboardFocusWithin == true)
        {
            return;
        }
        CommitText();
        if (IsDropDownOpen && TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is not null)
        {
            SetCurrentValue(IsDropDownOpenProperty, false);
        }
    }

    private void FadeHint(bool hidden)
    {
        if (_hintFade is null)
        {
            var hint = _field?.GetVisualDescendants().OfType<FieldMessage>().FirstOrDefault(m => m.Name == Field.DescriptionPart);
            if (hint is null)
            {
                return;
            }
            _hintFade = new MotionValue<double>(hint, 1, MotionVectors.Double);
            _hintFade.Changed += v => hint.Opacity = v;
        }
        // Code-driven motion: targets the sibling FieldMessage inside the nested Field template when the popup opens.
        _hintFade.Start(hidden ? 0 : 1, MotionSpec.Tween(ArcMotionPresets.Fast, ArcEasings.Standard));
    }

    private void UpdateFrame()
    {
        Frame?.IsFocusActive = IsFocused;
    }

    #endregion

    #region Input routing

    private bool FromPopup(object? source) =>
        source is Visual visual && _panel is not null && (ReferenceEquals(visual, _panel) || _panel.IsVisualAncestorOf(visual));

    private bool FromColumns(object? source) =>
        source is Visual visual && _panel?.ColumnsPanel is { } columns &&
        (ReferenceEquals(visual, columns) || columns.IsVisualAncestorOf(visual));

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (FromPopup(e.Source))
        {
            return;
        }
        var alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        switch (e.Key)
        {
            case Key.Down when alt || !IsDropDownOpen:
                e.Handled = true;
                CommitText();
                if (IsDropDownOpen)
                {
                    FocusCalendar();
                }
                else
                {
                    _keyboardOpen = true;
                    SetCurrentValue(IsDropDownOpenProperty, true);
                }
                return;
            case Key.Down:
                e.Handled = true;
                CommitText();
                FocusCalendar();
                return;
            case Key.Up when alt && IsDropDownOpen:
                e.Handled = true;
                Close();
                return;
            case Key.Escape when IsDropDownOpen:
                e.Handled = true;
                if (_panel?.Calendar is { } cal && cal.ViewMode != CalendarViewMode.Day)
                {
                    cal.StepBackViewMode();
                }
                else
                {
                    Close();
                }
                return;
            case Key.Escape when _dirty:
                e.Handled = true;
                SyncText();
                return;
            case Key.Enter:
                e.Handled = true;
                if (_dirty)
                {
                    CommitText();
                }
                else
                {
                    _keyboardOpen = !IsDropDownOpen;
                    SetCurrentValue(IsDropDownOpenProperty, !IsDropDownOpen);
                }
                return;
            case Key.Tab when IsDropDownOpen && !e.KeyModifiers.HasFlag(KeyModifiers.Shift):
                e.Handled = true;
                CommitText();
                FocusCalendar();
                return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (FromPopup(e.Source))
        {
            return;
        }
        base.OnKeyUp(e);
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        if (FromPopup(e.Source))
        {
            if (FromColumns(e.Source))
            {
                HandleColumnTextInput(e);
            }
            return;
        }
        base.OnTextInput(e);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (FromPopup(e.Source))
        {
            return;
        }
        base.OnPointerPressed(e);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (FromPopup(e.Source))
        {
            return;
        }
        base.OnPointerMoved(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (FromPopup(e.Source))
        {
            return;
        }
        base.OnPointerReleased(e);
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        if (FromPopup(e.Source))
        {
            return;
        }
        base.OnGotFocus(e);
        UpdateOverlay();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        if (FromPopup(e.Source))
        {
            return;
        }
        base.OnLostFocus(e);
        Dispatcher.UIThread.Post(CheckFocusLeft, DispatcherPriority.Input);
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        if (!_dirty)
        {
            SyncText();
        }
        UpdateValue(animate: false, direction: 1);
        if (_panel is not null)
        {
            ConfigureColumns();
            UpdateColumnSelection();
            UpdatePanelControls(animate: false);
        }
        UpdateValueAutomation();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ArcLanguage.Changed -= OnLanguageChanged;
        base.OnDetachedFromVisualTree(e);
        _closeTimer?.Dispose();
        _closeTimer = null;
        StopColumnMotions();
        if (IsDropDownOpen)
        {
            SetCurrentValue(IsDropDownOpenProperty, false);
        }
    }

    #endregion

    /// <summary>Text box peer plus expand / collapse for the date-time popup (Arc: aria-haspopup="dialog", aria-expanded).</summary>
    private sealed class DateTimePickerAutomationPeer : TextBoxAutomationPeer, IExpandCollapseProvider
    {
        public DateTimePickerAutomationPeer(DateTimePicker owner) : base(owner)
        {
        }

        private DateTimePicker Picker => (DateTimePicker)Owner;

        public ExpandCollapseState ExpandCollapseState =>
            Picker.IsDropDownOpen ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

        public bool ShowsMenu => false;

        public void Expand() => Picker.SetCurrentValue(IsDropDownOpenProperty, true);

        public void Collapse() => Picker.SetCurrentValue(IsDropDownOpenProperty, false);

        internal void RaiseExpandChanged(bool open) => RaisePropertyChangedEvent(
            ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty,
            open ? ExpandCollapseState.Collapsed : ExpandCollapseState.Expanded,
            open ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed);
    }
}
