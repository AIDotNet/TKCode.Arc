using System.Globalization;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace TKCode.Arc;

public partial class DateTimePicker
{
    private const long TypeAheadMilliseconds = 1000;

    private TimePickerColumnKind _activeColumn = TimePickerColumnKind.Hour;
    private string _typed = string.Empty;
    private long _typedAt;

    private bool IsTwelveHour => !PickerDateTimeFormat.Uses24Hour(ClockFormat, EffectiveCulture);

    internal TimePickerColumnKind ActiveColumn => _activeColumn;

    private string Designator(bool isPm)
    {
        var format = EffectiveCulture.DateTimeFormat;
        var value = isPm ? format.PMDesignator : format.AMDesignator;
        return string.IsNullOrEmpty(value) ? (isPm ? "PM" : "AM") : value;
    }

    private int ColumnCount(TimePickerColumnKind kind) => kind switch
    {
        TimePickerColumnKind.Hour => IsTwelveHour ? 12 : 24,
        TimePickerColumnKind.Minute => MinuteStep >= 60 ? 1 : (int)Math.Ceiling(60.0 / MinuteStep),
        TimePickerColumnKind.Second => (int)Math.Ceiling(60.0 / SecondStep),
        _ => 2
    };

    private string ColumnLabel(TimePickerColumnKind kind, int index) => kind switch
    {
        TimePickerColumnKind.Hour => (IsTwelveHour && index == 0 ? 12 : index).ToString("00", CultureInfo.InvariantCulture),
        TimePickerColumnKind.Minute => (index * MinuteStep).ToString("00", CultureInfo.InvariantCulture),
        TimePickerColumnKind.Second => (index * SecondStep).ToString("00", CultureInfo.InvariantCulture),
        _ => Designator(index == 1)
    };

    private int ColumnAnchor(TimePickerColumnKind kind, TimeOnly time) => kind switch
    {
        TimePickerColumnKind.Hour => IsTwelveHour ? time.Hour % 12 : time.Hour,
        TimePickerColumnKind.Minute => Math.Min(ColumnCount(kind) - 1, time.Minute / MinuteStep),
        TimePickerColumnKind.Second => Math.Min(ColumnCount(kind) - 1, time.Second / SecondStep),
        _ => time.Hour < 12 ? 0 : 1
    };

    private int ColumnExact(TimePickerColumnKind kind, TimeOnly time) => kind switch
    {
        TimePickerColumnKind.Minute => time.Minute % MinuteStep == 0 && time.Minute / MinuteStep < ColumnCount(kind)
            ? time.Minute / MinuteStep
            : -1,
        TimePickerColumnKind.Second => time.Second % SecondStep == 0 && time.Second / SecondStep < ColumnCount(kind)
            ? time.Second / SecondStep
            : -1,
        _ => ColumnAnchor(kind, time)
    };

    private int AnchorOf(TimePickerColumnKind kind) => ColumnAnchor(kind, _draftTime);

    private void HookColumns(DateTimePickerPanel panel)
    {
        foreach (var column in panel.Columns)
        {
            var kind = column.Kind;
            column.List.RowHovered += (_, index) => HoverColumnCell(kind, index);
            column.List.RowChosen += (_, index) => ChooseColumnCell(kind, index);
            column.Scroll.LayoutUpdated += OnColumnLayoutUpdated;
        }
    }

    private void ConfigureColumns()
    {
        if (_panel is null)
        {
            return;
        }
        foreach (var column in _panel.Columns)
        {
            var visible = column.Kind switch
            {
                TimePickerColumnKind.Second => Precision == TimePickerPrecision.Second,
                TimePickerColumnKind.Meridiem => IsTwelveHour,
                _ => true
            };
            column.Scroll.IsVisible = visible;
            if (visible)
            {
                var kind = column.Kind;
                column.List.SetOptions(ColumnCount(kind), i => ColumnLabel(kind, i));
            }
        }
        _panel.RefreshVisibleColumns();
        if (_panel.ColumnOf(_activeColumn) is null)
        {
            _activeColumn = TimePickerColumnKind.Hour;
        }
        UpdateColumnSelection();
    }

    private void UpdateColumnSelection()
    {
        if (_panel is null)
        {
            return;
        }
        foreach (var column in _panel.VisibleColumns)
        {
            column.List.SetSelected(ColumnExact(column.Kind, _draftTime));
        }
    }

    private void ActivateColumns()
    {
        if (_panel is null)
        {
            return;
        }
        _activeColumn = TimePickerColumnKind.Hour;
        _typed = string.Empty;
        foreach (var column in _panel.VisibleColumns)
        {
            column.List.SetActive(column.Kind == _activeColumn ? AnchorOf(column.Kind) : -1, animate: false);
        }
    }

    private void OnColumnLayoutUpdated(object? sender, EventArgs e)
    {
        if (_centerPending)
        {
            CenterColumns();
        }
    }

    private void CenterColumns()
    {
        if (_panel is null || _panel.VisibleColumns.Count == 0)
        {
            return;
        }
        foreach (var column in _panel.VisibleColumns)
        {
            if (column.Scroll.Viewport.Height <= 0)
            {
                return;
            }
        }
        _centerPending = false;
        foreach (var column in _panel.VisibleColumns)
        {
            column.ScrollMotion?.Stop();
            CenterRow(column.Scroll, column.List, AnchorOf(column.Kind));
        }
    }

    private void CenterColumnsAnimated()
    {
        if (_panel is null || _panel.VisibleColumns.Count == 0)
        {
            return;
        }
        if (!IsLoaded || !ArcMotion.IsFull(this))
        {
            CenterColumns();
            return;
        }
        foreach (var column in _panel.VisibleColumns)
        {
            if (column.Scroll.Viewport.Height <= 0)
            {
                _centerPending = true;
                return;
            }
        }
        _centerPending = false;
        foreach (var column in _panel.VisibleColumns)
        {
            var target = CenterOffset(column.Scroll, column.List, AnchorOf(column.Kind));
            column.ScrollMotion = ScrollTo(column.Scroll, target, column.ScrollMotion);
        }
    }

    private static double CenterOffset(ScrollViewer scroll, TimePickerList list, int index)
    {
        var row = list.RowRect(index);
        var maxOffset = Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height);
        return Math.Clamp(row.Center.Y - scroll.Viewport.Height / 2, 0, maxOffset);
    }

    private static void CenterRow(ScrollViewer scroll, TimePickerList list, int index)
    {
        var target = CenterOffset(scroll, list, index);
        scroll.Offset = new Vector(scroll.Offset.X, target);
    }

    private MotionValue<double>? ScrollTo(ScrollViewer scroll, double target, MotionValue<double>? motion)
    {
        if (!IsLoaded || !ArcMotion.IsFull(this))
        {
            motion?.Stop();
            scroll.Offset = new Vector(scroll.Offset.X, target);
            return motion;
        }
        // Code-driven motion: ScrollViewer.Offset cannot be animated by ControlTheme transitions and must retarget smoothly.
        if (motion is null)
        {
            motion = new MotionValue<double>(scroll, scroll.Offset.Y, MotionVectors.Double);
            motion.Changed += v => scroll.Offset = new Vector(scroll.Offset.X, v);
        }
        else if (!motion.IsAnimating)
        {
            motion.Jump(scroll.Offset.Y);
        }
        motion.Start(target, MotionSpec.Spring(ArcSpring.Smooth));
        return motion;
    }

    private MotionValue<double>? Reveal(ScrollViewer scroll, TimePickerList list, MotionValue<double>? motion)
    {
        if (list.ActiveIndex < 0 || scroll.Viewport.Height <= 0)
        {
            return motion;
        }
        var row = list.RowRect(list.ActiveIndex);
        var top = motion is { IsAnimating: true } ? motion.Target : scroll.Offset.Y;
        var viewH = scroll.Viewport.Height;
        double target;
        if (row.Top < top)
        {
            target = row.Top;
        }
        else if (row.Bottom > top + viewH)
        {
            target = row.Bottom - viewH;
        }
        else
        {
            return motion;
        }
        var maxOffset = Math.Max(0, scroll.Extent.Height - viewH);
        target = Math.Clamp(target, 0, maxOffset);
        if (Math.Abs(target - scroll.Offset.Y) > viewH * 2)
        {
            motion?.Stop();
            scroll.Offset = new Vector(scroll.Offset.X, target);
            return motion;
        }
        return ScrollTo(scroll, target, motion);
    }

    private void StopColumnMotions()
    {
        if (_panel is null)
        {
            return;
        }
        foreach (var column in _panel.Columns)
        {
            column.ScrollMotion?.Stop();
        }
    }

    private void HoverColumnCell(TimePickerColumnKind kind, int index)
    {
        if (_panel?.ColumnOf(kind) is not { } column)
        {
            return;
        }
        ActivateColumn(kind, index, animate: true);
        column.List.SetActive(index, animate: true);
    }

    /// <summary>Applies row <paramref name="index"/> of a column to the live draft; the popup remains open.</summary>
    internal void ChooseColumnCell(TimePickerColumnKind kind, int index)
    {
        if (index < 0 || index >= ColumnCount(kind))
        {
            return;
        }
        if (_draftDate is null)
        {
            _draftDate = ResolveDefaultDraftDate();
            if (_panel?.Calendar is { } cal)
            {
                cal.SelectedDate = _draftDate;
                cal.GoToMonth(_draftDate.Value, raise: true);
            }
        }

        var hour = _draftTime.Hour;
        var minute = _draftTime.Minute;
        var second = Precision == TimePickerPrecision.Second ? _draftTime.Second : 0;
        switch (kind)
        {
            case TimePickerColumnKind.Hour:
                hour = IsTwelveHour ? index + (_draftTime.Hour >= 12 ? 12 : 0) : index;
                break;
            case TimePickerColumnKind.Minute:
                minute = index * MinuteStep % 60;
                break;
            case TimePickerColumnKind.Second:
                second = index * SecondStep % 60;
                break;
            default:
                hour = _draftTime.Hour % 12 + (index == 1 ? 12 : 0);
                break;
        }

        _draftTime = new TimeOnly(hour, minute, second);
        var clamped = ClampDraftTimeToBounds(animateColumns: true);

        if (_panel?.ColumnOf(kind) is { } column)
        {
            var activeRow = clamped ? AnchorOf(kind) : index;
            ActivateColumn(kind, activeRow, animate: true);
            column.List.SetActive(activeRow, animate: true);
            _panel.ColumnsPanel?.Focus(NavigationMethod.Pointer);
        }

        UpdateColumnSelection();
        UpdatePanelControls(animate: true);
    }

    /// <summary>Rounds <see cref="MinDateTime"/> up to the active <see cref="Precision"/> so boundary clamping always yields an allowed value.</summary>
    private DateTime? EffectiveMinDateTime()
    {
        if (MinDateTime is not { } min)
        {
            return null;
        }
        var unit = Precision == TimePickerPrecision.Second ? TimeSpan.TicksPerSecond : TimeSpan.TicksPerMinute;
        var rem = min.Ticks % unit;
        if (rem == 0)
        {
            return min;
        }
        var add = unit - rem;
        return min.Ticks <= DateTime.MaxValue.Ticks - add
            ? new DateTime(min.Ticks + add, min.Kind)
            : DateTime.MaxValue;
    }

    private DateOnly? EffectiveCalendarMinDate() =>
        EffectiveMinDateTime() is { } min ? DateOnly.FromDateTime(min) : null;

    private DateOnly ResolveDefaultDraftDate()
    {
        var today = ArcToday.Today;
        var minDate = EffectiveCalendarMinDate();
        var maxDate = MaxDateTime is { } max ? DateOnly.FromDateTime(max) : (DateOnly?)null;

        var candidate = today;
        if (minDate is { } minD && candidate < minD)
        {
            candidate = minD;
        }
        else if (maxDate is { } maxD && candidate > maxD)
        {
            candidate = maxD;
        }

        if (DisabledDates?.Invoke(candidate) != true)
        {
            return candidate;
        }

        var baseDay = candidate.DayNumber;
        var minDay = DateOnly.MinValue.DayNumber;
        var maxDay = DateOnly.MaxValue.DayNumber;
        for (var offset = 1; offset <= 366; offset++)
        {
            if (baseDay + offset <= maxDay)
            {
                var forward = candidate.AddDays(offset);
                if ((maxDate is null || forward <= maxDate.Value) &&
                    (minDate is null || forward >= minDate.Value) &&
                    DisabledDates?.Invoke(forward) != true)
                {
                    return forward;
                }
            }
            if (baseDay - offset >= minDay)
            {
                var backward = candidate.AddDays(-offset);
                if ((minDate is null || backward >= minDate.Value) &&
                    (maxDate is null || backward <= maxDate.Value) &&
                    DisabledDates?.Invoke(backward) != true)
                {
                    return backward;
                }
            }
        }
        return candidate;
    }

    private TimeOnly ResolveDefaultDraftTime()
    {
        var now = PickerDateTimeFormat.Normalize(CurrentNow(), Precision);
        var minute = (now.Minute / MinuteStep) * MinuteStep;
        var second = Precision == TimePickerPrecision.Second ? (now.Second / SecondStep) * SecondStep : 0;
        var time = new TimeOnly(now.Hour, minute, second);

        var today = ArcToday.Today;
        var minDate = EffectiveCalendarMinDate();
        var maxDate = MaxDateTime is { } max ? DateOnly.FromDateTime(max) : (DateOnly?)null;
        var todayInRange = (minDate is null || today >= minDate.Value) &&
                           (maxDate is null || today <= maxDate.Value);
        if (!todayInRange)
        {
            return time;
        }

        GetDayTimeBounds(today, out var minBound, out var maxBound);
        if (minBound is { } lo && maxBound is { } hi && lo > hi)
        {
            return lo;
        }
        if (minBound is { } minT && time < minT)
        {
            var snappedUp = SnapUpToStep(minT);
            if (maxBound is { } maxT && snappedUp > maxT)
            {
                var snappedDown = SnapDownToStep(maxT);
                return snappedDown >= minT ? snappedDown : minT;
            }
            return snappedUp;
        }
        if (maxBound is { } maxT2 && time > maxT2)
        {
            var snappedDown = SnapDownToStep(maxT2);
            return minBound is { } minT2 && snappedDown < minT2 ? maxT2 : snappedDown;
        }
        return time;
    }

    private TimeOnly SnapDownToStep(TimeOnly time)
    {
        var minute = (time.Minute / MinuteStep) * MinuteStep;
        if (Precision != TimePickerPrecision.Second)
        {
            return new TimeOnly(time.Hour, minute, 0);
        }
        if (minute == time.Minute)
        {
            return new TimeOnly(time.Hour, minute, (time.Second / SecondStep) * SecondStep);
        }
        var maxSecondStep = (59 / SecondStep) * SecondStep;
        return new TimeOnly(time.Hour, minute, maxSecondStep);
    }

    private TimeOnly SnapUpToStep(TimeOnly time)
    {
        if (Precision != TimePickerPrecision.Second)
        {
            var minute = ((time.Minute + MinuteStep - 1) / MinuteStep) * MinuteStep;
            if (minute < 60)
            {
                return new TimeOnly(time.Hour, minute, 0);
            }
            return time.Hour < 23 ? new TimeOnly(time.Hour + 1, 0, 0) : time;
        }

        if (time.Minute % MinuteStep == 0)
        {
            var second = ((time.Second + SecondStep - 1) / SecondStep) * SecondStep;
            if (second < 60)
            {
                return new TimeOnly(time.Hour, time.Minute, second);
            }
            var nextMinute = ((time.Minute / MinuteStep) + 1) * MinuteStep;
            if (nextMinute < 60)
            {
                return new TimeOnly(time.Hour, nextMinute, 0);
            }
            return time.Hour < 23 ? new TimeOnly(time.Hour + 1, 0, 0) : time;
        }

        var upMinute = ((time.Minute + MinuteStep - 1) / MinuteStep) * MinuteStep;
        if (upMinute < 60)
        {
            return new TimeOnly(time.Hour, upMinute, 0);
        }
        return time.Hour < 23 ? new TimeOnly(time.Hour + 1, 0, 0) : time;
    }

    private void GetDayTimeBounds(DateOnly date, out TimeOnly? minBound, out TimeOnly? maxBound)
    {
        minBound = null;
        maxBound = null;

        if (EffectiveMinDateTime() is { } min && DateOnly.FromDateTime(min) == date)
        {
            var t = TimeOnly.FromDateTime(min);
            minBound = new TimeOnly(t.Hour, t.Minute, Precision == TimePickerPrecision.Second ? t.Second : 0);
        }

        if (MaxDateTime is { } max && DateOnly.FromDateTime(max) == date)
        {
            var t = TimeOnly.FromDateTime(max);
            maxBound = new TimeOnly(t.Hour, t.Minute, Precision == TimePickerPrecision.Second ? t.Second : 0);
        }
    }

    private bool ClampDraftTimeToBounds(bool animateColumns)
    {
        if (_draftDate is not { } date)
        {
            return false;
        }

        var time = NormalizeTime(_draftTime);
        GetDayTimeBounds(date, out var minBound, out var maxBound);

        if (minBound is { } lo && maxBound is { } hi && lo > hi)
        {
            time = lo;
        }
        else
        {
            if (minBound is { } lo2 && time < lo2)
            {
                time = lo2;
            }
            if (maxBound is { } hi2 && time > hi2)
            {
                time = hi2;
            }
        }

        if (time == _draftTime)
        {
            return false;
        }

        _draftTime = time;
        if (animateColumns)
        {
            CenterColumnsAnimated();
        }
        else
        {
            CenterColumns();
        }
        return true;
    }

    private void ActivateColumn(TimePickerColumnKind kind, int index, bool animate)
    {
        if (kind == _activeColumn || _panel is null)
        {
            return;
        }
        _panel.ColumnOf(_activeColumn)?.List.SetActive(-1, animate);
        _activeColumn = kind;
        _typed = string.Empty;
        _panel.ColumnOf(kind)?.List.SetActive(index, animate);
    }

    private void RevealColumn(TimePickerColumn column) =>
        column.ScrollMotion = Reveal(column.Scroll, column.List, column.ScrollMotion);

    private bool HandleColumnKey(KeyEventArgs e)
    {
        if (_panel is null || _panel.ColumnOf(_activeColumn) is not { } column)
        {
            return false;
        }
        var list = column.List;
        var count = list.Count;
        switch (e.Key)
        {
            case Key.Enter or Key.Space:
                if (list.ActiveIndex >= 0)
                {
                    ChooseColumnCell(column.Kind, list.ActiveIndex);
                }
                return true;
            case Key.Down or Key.Up when count > 0:
            {
                var from = list.ActiveIndex >= 0 ? list.ActiveIndex : AnchorOf(column.Kind);
                var next = ((from + (e.Key == Key.Down ? 1 : -1)) % count + count) % count;
                ChooseColumnCell(column.Kind, next);
                RevealColumn(column);
                return true;
            }
            case Key.Home or Key.End when count > 0:
                ChooseColumnCell(column.Kind, e.Key == Key.Home ? 0 : count - 1);
                RevealColumn(column);
                return true;
            case Key.Left or Key.Right:
            {
                var visible = _panel.VisibleColumns;
                if (visible.Count == 0)
                {
                    return false;
                }
                var at = 0;
                for (var i = 0; i < visible.Count; i++)
                {
                    if (visible[i].Kind == _activeColumn)
                    {
                        at = i;
                    }
                }
                var target = visible[Math.Clamp(at + (e.Key == Key.Right ? 1 : -1), 0, visible.Count - 1)];
                if (target.Kind != _activeColumn)
                {
                    ActivateColumn(target.Kind, AnchorOf(target.Kind), animate: true);
                    RevealColumn(target);
                }
                return true;
            }
        }
        return false;
    }

    private void HandleColumnTextInput(TextInputEventArgs e)
    {
        if (e.Handled || string.IsNullOrEmpty(e.Text) || !IsDropDownOpen ||
            _panel?.ColumnOf(_activeColumn) is not { } column)
        {
            return;
        }
        var now = Environment.TickCount64;
        if (now - _typedAt > TypeAheadMilliseconds)
        {
            _typed = string.Empty;
        }
        _typedAt = now;
        var text = _typed + e.Text;
        var index = FindColumnRow(column, text);
        if (index < 0)
        {
            text = e.Text;
            index = FindColumnRow(column, text);
        }
        _typed = index >= 0 ? text : string.Empty;
        if (index < 0)
        {
            return;
        }
        e.Handled = true;
        ChooseColumnCell(column.Kind, index);
        RevealColumn(column);
    }

    private static int FindColumnRow(TimePickerColumn column, string text)
    {
        var list = column.List;
        for (var i = 0; i < list.Count; i++)
        {
            var label = list.LabelAt(i);
            if (label.StartsWith(text, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
            var trimmed = label.TrimStart('0');
            if (trimmed.Length > 0 && trimmed.Length < label.Length && trimmed.StartsWith(text, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }
        return -1;
    }
}
