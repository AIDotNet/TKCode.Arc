using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using TKCode.Arc.Localization;

namespace TKCode.Arc.Tests.Pickers;

public class DateTimePickerTests
{
    private static readonly CultureInfo EnUs = CultureInfo.GetCultureInfo("en-US");

    private sealed class TestDateTimePicker : DateTimePicker
    {
        public bool Parse(string text, out DateTime dateTime) => TryParseDateTime(text, out dateTime);
    }

    private static Window Show(Control content)
    {
        var window = TestHelpers.Show(content);
        window.Width = 760;
        window.Height = 680;
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static void Click(Avalonia.Controls.Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    private static string ButtonText(Avalonia.Controls.Button button) =>
        button.Content as string ?? TestHelpers.Descendant<TextBlock>(button).Text ?? string.Empty;

    private static void FocusColumn(TimePickerColumn column, TimePickerColumnsPanel columnsPanel, DateTimePickerPanel panel)
    {
        if (!column.List.Focus(NavigationMethod.Tab)
            && !column.Scroll.Focus(NavigationMethod.Tab)
            && !columnsPanel.Focus(NavigationMethod.Tab))
        {
            panel.Focus(NavigationMethod.Tab);
        }

        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Defaults_Match_Arc()
    {
        var picker = new DateTimePicker { Label = "Event time", Culture = EnUs };
        var window = Show(picker);
        try
        {
            picker.Precision.ShouldBe(TimePickerPrecision.Second);
            picker.ClockFormat.ShouldBe(TimePickerClockFormat.Auto);
            picker.MinuteStep.ShouldBe(1);
            picker.SecondStep.ShouldBe(1);
            picker.ShowNow.ShouldBeTrue();
            picker.SelectedDateTime.ShouldBeNull();
            picker.IsDropDownOpen.ShouldBeFalse();
            picker.Placeholder.ShouldBe("Select date and time");

            var value = TestHelpers.Descendant<PickerRollText>(picker, "PART_Value");
            value.IsPlaceholder.ShouldBeTrue();
            value.Text.ShouldBe("Select date and time");
            picker.Bounds.Height.ShouldBeGreaterThan(44);

            var prefix = picker.Prefix.ShouldBeOfType<ArcGlyph>();
            prefix.Data.ShouldBeSameAs(ArcIcons.CalendarDays);
            prefix.IsEffectivelyVisible.ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Typed_DateTime_Parses_Formats_And_Invalid_Or_Disallowed_Reverts()
    {
        var changes = new List<DateTime?>();
        var picker = new TestDateTimePicker
        {
            Culture = EnUs,
            SelectedDateTime = new DateTime(2026, 10, 20, 14, 30, 15)
        };
        picker.SelectedDateTimeChanged += (_, e) => changes.Add(e.NewDateTime);
        var window = Show(picker);
        try
        {
            picker.Parse("2026-10-21 09:15:45", out var parsed).ShouldBeTrue();
            parsed.ShouldBe(new DateTime(2026, 10, 21, 9, 15, 45));

            picker.Focus();
            picker.Text = "2026-10-21 09:15:45";
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            picker.SelectedDateTime.ShouldBe(new DateTime(2026, 10, 21, 9, 15, 45));
            picker.Text.ShouldBe(picker.FormattedValue);

            picker.Text = "Oct 22, 2026 11:05:30 AM";
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            picker.SelectedDateTime.ShouldBe(new DateTime(2026, 10, 22, 11, 5, 30));

            picker.Text = "not a datetime";
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            picker.SelectedDateTime.ShouldBe(new DateTime(2026, 10, 22, 11, 5, 30));
            picker.Text.ShouldBe(picker.FormattedValue);

            // Disallowed by MinDateTime / MaxDateTime / DisabledDates reverts.
            picker.MinDateTime = new DateTime(2026, 10, 10, 9, 0, 0);
            picker.MaxDateTime = new DateTime(2026, 10, 25, 18, 0, 0);
            picker.DisabledDates = d => d.DayOfWeek == DayOfWeek.Sunday;

            picker.Text = "2026-10-10 08:59:59";
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            picker.SelectedDateTime.ShouldBe(new DateTime(2026, 10, 22, 11, 5, 30));

            picker.Text = "2026-10-25 18:00:01";
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            picker.SelectedDateTime.ShouldBe(new DateTime(2026, 10, 22, 11, 5, 30));

            picker.Text = "2026-10-18 12:00:00"; // Sunday
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            picker.SelectedDateTime.ShouldBe(new DateTime(2026, 10, 22, 11, 5, 30));

            // Custom DisplayFormat + Minute precision.
            picker.MinDateTime = null;
            picker.MaxDateTime = null;
            picker.DisabledDates = null;
            picker.Precision = TimePickerPrecision.Minute;
            picker.DisplayFormat = "yyyy/MM/dd HH:mm";
            Dispatcher.UIThread.RunJobs();

            picker.Text = "2026/11/03 16:40";
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            picker.SelectedDateTime.ShouldBe(new DateTime(2026, 11, 3, 16, 40, 0));
            picker.FormattedValue.ShouldBe("2026/11/03 16:40");

            picker.Text = string.Empty;
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            picker.SelectedDateTime.ShouldBeNull();
            changes.ShouldBe([
                new DateTime(2026, 10, 21, 9, 15, 45),
                new DateTime(2026, 10, 22, 11, 5, 30),
                new DateTime(2026, 11, 3, 16, 40, 0),
                null
            ]);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Popup_Selects_Date_And_Time_Draft_And_Confirm_Commits()
    {
        var events = new List<(DateTime? Old, DateTime? New)>();
        var picker = new DateTimePicker
        {
            Culture = EnUs,
            ClockFormat = TimePickerClockFormat.TwentyFourHour,
            SelectedDateTime = new DateTime(2026, 10, 20, 10, 15, 30)
        };
        picker.SelectedDateTimeChanged += (_, e) => events.Add((e.OldDateTime, e.NewDateTime));
        var window = Show(picker);
        try
        {
            picker.IsDropDownOpen = true;
            Dispatcher.UIThread.RunJobs();

            var panel = picker.Panel!;
            var calendar = panel.Calendar!;
            var readout = panel.TimeReadout!;
            var columnsPanel = panel.ColumnsPanel!;
            var columns = panel.VisibleColumns;
            var confirm = panel.ConfirmButton!;

            confirm.IsEnabled.ShouldBeTrue();
            readout.Text.ShouldBe("10:15:30");

            // Select Oct 21 in the calendar: updates draft only, keeps popup open.
            calendar.FocusTabbableDay().ShouldBeTrue();
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            picker.IsDropDownOpen.ShouldBeTrue();
            picker.SelectedDateTime.ShouldBe(new DateTime(2026, 10, 20, 10, 15, 30));
            events.ShouldBeEmpty();

            // Step Hour (10 -> 11), Minute (15 -> 16), Second (30 -> 31) via keyboard.
            FocusColumn(columns[0], columnsPanel, panel);
            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            if (columns[1].List.ActiveIndex < 0)
            {
                FocusColumn(columns[1], columnsPanel, panel);
            }

            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            if (columns[2].List.ActiveIndex < 0)
            {
                FocusColumn(columns[2], columnsPanel, panel);
            }

            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            readout.Text.ShouldBe("11:16:31");
            picker.IsDropDownOpen.ShouldBeTrue();
            picker.SelectedDateTime.ShouldBe(new DateTime(2026, 10, 20, 10, 15, 30));
            events.ShouldBeEmpty();

            Click(confirm);
            picker.IsDropDownOpen.ShouldBeFalse();
            picker.SelectedDateTime.ShouldBe(new DateTime(2026, 10, 21, 11, 16, 31));
            events.ShouldBe([(new DateTime(2026, 10, 20, 10, 15, 30), new DateTime(2026, 10, 21, 11, 16, 31))]);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Now_Clear_And_Escape_Handle_Commit_Reset_And_Discard()
    {
        var picker = new DateTimePicker
        {
            Culture = EnUs,
            Precision = TimePickerPrecision.Minute
        };
        var window = Show(picker);
        try
        {
            picker.IsDropDownOpen = true;
            Dispatcher.UIThread.RunJobs();

            var panel = picker.Panel!;
            var nowButton = panel.NowButton!;
            var clearButton = panel.ClearButton!;
            var calendar = panel.Calendar!;

            nowButton.IsVisible.ShouldBeTrue();
            nowButton.IsEnabled.ShouldBeTrue();

            var beforeNow = DateTime.Now;
            Click(nowButton);
            var afterNow = DateTime.Now;
            picker.IsDropDownOpen.ShouldBeFalse();
            picker.SelectedDateTime.ShouldNotBeNull();
            var committed = picker.SelectedDateTime.Value;
            committed.Second.ShouldBe(0);
            committed.ShouldBeGreaterThanOrEqualTo(new DateTime(beforeNow.Year, beforeNow.Month, beforeNow.Day, beforeNow.Hour, beforeNow.Minute, 0).AddMinutes(-1));
            committed.ShouldBeLessThanOrEqualTo(afterNow.AddMinutes(1));

            // ShowNow = false hides PART_Now.
            picker.ShowNow = false;
            picker.IsDropDownOpen = true;
            Dispatcher.UIThread.RunJobs();
            nowButton.IsVisible.ShouldBeFalse();

            // Clear resets to null and closes.
            Click(clearButton);
            picker.SelectedDateTime.ShouldBeNull();
            picker.IsDropDownOpen.ShouldBeFalse();
            picker.Text.ShouldBe(string.Empty);

            // Escape discards draft edits and closes when in Day view.
            var baseline = new DateTime(2026, 10, 20, 10, 30, 0);
            picker.SelectedDateTime = baseline;
            picker.IsDropDownOpen = true;
            Dispatcher.UIThread.RunJobs();

            calendar.FocusTabbableDay().ShouldBeTrue();
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            picker.IsDropDownOpen.ShouldBeTrue();

            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            picker.IsDropDownOpen.ShouldBeFalse();
            picker.SelectedDateTime.ShouldBe(baseline);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ClockFormat_Precision_And_Steps_Control_Columns_And_Formatting()
    {
        var picker = new DateTimePicker
        {
            Culture = EnUs,
            ClockFormat = TimePickerClockFormat.TwelveHour,
            Precision = TimePickerPrecision.Second,
            MinuteStep = 15,
            SecondStep = 15,
            SelectedDateTime = new DateTime(2026, 10, 20, 18, 45, 30)
        };
        var window = Show(picker);
        try
        {
            picker.FormattedValue.ShouldBe("Oct 20, 2026 6:45:30 PM");

            picker.IsDropDownOpen = true;
            Dispatcher.UIThread.RunJobs();

            var panel = picker.Panel!;
            var columns = panel.VisibleColumns;
            columns.Select(c => c.Kind).ShouldBe([
                TimePickerColumnKind.Hour,
                TimePickerColumnKind.Minute,
                TimePickerColumnKind.Second,
                TimePickerColumnKind.Meridiem
            ]);
            columns[0].List.Count.ShouldBe(12);
            columns[1].List.Count.ShouldBe(4);
            columns[2].List.Count.ShouldBe(4);
            columns[3].List.Count.ShouldBe(2);
            columns[0].List.SelectedIndex.ShouldBe(6);
            columns[1].List.SelectedIndex.ShouldBe(3);
            columns[2].List.SelectedIndex.ShouldBe(2);
            columns[3].List.SelectedIndex.ShouldBe(1);

            picker.IsDropDownOpen = false;
            Dispatcher.UIThread.RunJobs();

            // Switch to 24h + Minute precision.
            picker.ClockFormat = TimePickerClockFormat.TwentyFourHour;
            picker.Precision = TimePickerPrecision.Minute;
            Dispatcher.UIThread.RunJobs();
            picker.FormattedValue.ShouldBe("Oct 20, 2026 18:45");

            picker.IsDropDownOpen = true;
            Dispatcher.UIThread.RunJobs();
            columns = panel.VisibleColumns;
            columns.Select(c => c.Kind).ShouldBe([
                TimePickerColumnKind.Hour,
                TimePickerColumnKind.Minute
            ]);
            columns[0].List.Count.ShouldBe(24);
            columns[1].List.Count.ShouldBe(4);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void MinMax_And_DisabledDates_Enforce_Allowed_Range_And_Clamp_Boundary_Time()
    {
        var min = new DateTime(2026, 10, 10, 9, 30, 0);
        var max = new DateTime(2026, 10, 20, 18, 15, 0);
        var picker = new DateTimePicker
        {
            Culture = EnUs,
            ClockFormat = TimePickerClockFormat.TwentyFourHour,
            MinDateTime = min,
            MaxDateTime = max,
            DisabledDates = d => d.DayOfWeek == DayOfWeek.Wednesday,
            SelectedDateTime = new DateTime(2026, 10, 15, 6, 0, 0)
        };
        var window = Show(picker);
        try
        {
            picker.IsDateTimeAllowed(min).ShouldBeTrue();
            picker.IsDateTimeAllowed(min.AddSeconds(-1)).ShouldBeFalse();
            picker.IsDateTimeAllowed(max).ShouldBeTrue();
            picker.IsDateTimeAllowed(max.AddSeconds(1)).ShouldBeFalse();
            picker.IsDateTimeAllowed(new DateTime(2026, 10, 14, 12, 0, 0)).ShouldBeFalse(); // Wednesday
            picker.IsDateTimeAllowed(new DateTime(2026, 10, 15, 12, 0, 0)).ShouldBeTrue();

            picker.DisabledDates = d => d.DayOfWeek == DayOfWeek.Thursday;
            picker.RefreshDays();
            picker.IsDateTimeAllowed(new DateTime(2026, 10, 14, 12, 0, 0)).ShouldBeTrue();
            picker.IsDateTimeAllowed(new DateTime(2026, 10, 15, 12, 0, 0)).ShouldBeFalse();

            // Select MinDate boundary (2026-10-10) when draft time 06:00:00 < 09:30:00 -> clamps to 09:30:00.
            picker.DisabledDates = null;
            picker.RefreshDays();
            picker.IsDropDownOpen = true;
            Dispatcher.UIThread.RunJobs();

            var panel = picker.Panel!;
            var calendar = panel.Calendar!;
            var confirm = panel.ConfirmButton!;

            calendar.MinDate.ShouldBe(new DateOnly(2026, 10, 10));
            calendar.MaxDate.ShouldBe(new DateOnly(2026, 10, 20));

            calendar.FocusTabbableDay().ShouldBeTrue();
            // Oct 15 -> Oct 10 is 5 days left.
            for (var i = 0; i < 5; i++)
            {
                window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
            }

            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            Click(confirm);
            picker.SelectedDateTime.ShouldBe(new DateTime(2026, 10, 10, 9, 30, 0));

            // Select MaxDate boundary (2026-10-20) when draft time 22:00:00 > 18:15:00 -> clamps to 18:15:00.
            picker.SelectedDateTime = new DateTime(2026, 10, 15, 22, 0, 0);
            picker.IsDropDownOpen = true;
            Dispatcher.UIThread.RunJobs();

            var maxCell = TestHelpers.Descendant<CalendarMonthStrip>(calendar).PresentPane!.FindCell(new DateOnly(2026, 10, 20))!;
            maxCell.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            Click(confirm);
            picker.SelectedDateTime.ShouldBe(new DateTime(2026, 10, 20, 18, 15, 0));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Language_Changes_Update_Placeholder_And_Action_Button_Texts()
    {
        var picker = new DateTimePicker { Culture = EnUs };
        var previousLanguage = ArcLanguage.Current;
        Window? window = null;
        try
        {
            ArcLanguage.Set(LanguageTags.EnUS);
            window = Show(picker);
            picker.IsDropDownOpen = true;
            Dispatcher.UIThread.RunJobs();

            var panel = picker.Panel!;
            var clearBtn = panel.ClearButton!;
            var nowBtn = panel.NowButton!;
            var confirmBtn = panel.ConfirmButton!;

            picker.Placeholder.ShouldBe("Select date and time");
            picker.ClearText.ShouldBe("Clear");
            picker.NowText.ShouldBe("Now");
            picker.ConfirmText.ShouldBe("Confirm");
            ButtonText(clearBtn).ShouldBe("Clear");
            ButtonText(nowBtn).ShouldBe("Now");
            ButtonText(confirmBtn).ShouldBe("Confirm");

            ArcLanguage.Set(LanguageTags.ZhCN);
            Dispatcher.UIThread.RunJobs();
            picker.Placeholder.ShouldBe("请选择日期时间");
            picker.ClearText.ShouldBe("清除");
            picker.NowText.ShouldBe("此刻");
            picker.ConfirmText.ShouldBe("确定");
            ButtonText(clearBtn).ShouldBe("清除");
            ButtonText(nowBtn).ShouldBe("此刻");
            ButtonText(confirmBtn).ShouldBe("确定");

            ArcLanguage.Set(LanguageTags.ZhTW);
            Dispatcher.UIThread.RunJobs();
            picker.Placeholder.ShouldBe("請選擇日期時間");
            picker.ClearText.ShouldBe("清除");
            picker.NowText.ShouldBe("此刻");
            picker.ConfirmText.ShouldBe("確定");
            ButtonText(clearBtn).ShouldBe("清除");
            ButtonText(nowBtn).ShouldBe("此刻");
            ButtonText(confirmBtn).ShouldBe("確定");
        }
        finally
        {
            window?.Close();
            ArcLanguage.Set(previousLanguage);
        }
    }

    [AvaloniaFact]
    public void Opening_With_Null_Selection_Initializes_Columns_To_Current_Time_Without_Confirm()
    {
        var picker = new DateTimePicker
        {
            Culture = EnUs,
            ClockFormat = TimePickerClockFormat.TwentyFourHour,
            Precision = TimePickerPrecision.Second,
            MinuteStep = 5,
            SecondStep = 5
        };
        var window = Show(picker);
        try
        {
            var before = DateTime.Now;
            picker.IsDropDownOpen = true;
            Dispatcher.UIThread.RunJobs();
            var after = DateTime.Now;

            picker.SelectedDateTime.ShouldBeNull();
            var panel = picker.Panel!;
            panel.ConfirmButton!.IsEnabled.ShouldBeFalse();

            var columns = panel.VisibleColumns;
            columns.Count.ShouldBe(3);
            var hourIdx = columns[0].List.SelectedIndex;
            var minuteIdx = columns[1].List.SelectedIndex;
            var secondIdx = columns[2].List.SelectedIndex;
            hourIdx.ShouldBeGreaterThanOrEqualTo(0);
            minuteIdx.ShouldBeGreaterThanOrEqualTo(0);
            secondIdx.ShouldBeGreaterThanOrEqualTo(0);

            var actual = new TimeOnly(hourIdx, minuteIdx * 5, secondIdx * 5);
            var expectedBefore = new TimeOnly(before.Hour, (before.Minute / 5) * 5, (before.Second / 5) * 5);
            var expectedAfter = new TimeOnly(after.Hour, (after.Minute / 5) * 5, (after.Second / 5) * 5);
            (actual == expectedBefore || actual == expectedAfter).ShouldBeTrue();
            panel.TimeReadout!.Text.ShouldBe(actual.ToString("HH:mm:ss", EnUs));

            panel.Calendar!.FocusTabbableDay().ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            picker.IsDropDownOpen.ShouldBeFalse();
            picker.SelectedDateTime.ShouldBeNull();

            // Minute precision also initializes to current snapped time with Confirm disabled.
            picker.Precision = TimePickerPrecision.Minute;
            before = DateTime.Now;
            picker.IsDropDownOpen = true;
            Dispatcher.UIThread.RunJobs();
            after = DateTime.Now;

            picker.SelectedDateTime.ShouldBeNull();
            panel.ConfirmButton!.IsEnabled.ShouldBeFalse();
            columns = panel.VisibleColumns;
            columns.Count.ShouldBe(2);
            columns[0].List.SelectedIndex.ShouldBeGreaterThanOrEqualTo(0);
            columns[1].List.SelectedIndex.ShouldBeGreaterThanOrEqualTo(0);

            var actualMin = new TimeOnly(columns[0].List.SelectedIndex, columns[1].List.SelectedIndex * 5);
            var expectedMinBefore = new TimeOnly(before.Hour, (before.Minute / 5) * 5);
            var expectedMinAfter = new TimeOnly(after.Hour, (after.Minute / 5) * 5);
            (actualMin == expectedMinBefore || actualMin == expectedMinAfter).ShouldBeTrue();
            panel.TimeReadout!.Text.ShouldBe(actualMin.ToString("HH:mm", EnUs));

            panel.Calendar!.FocusTabbableDay().ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            picker.IsDropDownOpen.ShouldBeFalse();
            picker.SelectedDateTime.ShouldBeNull();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SubSecond_MinDateTime_Clamping_Keeps_Confirm_Enabled_And_EndOfDay_Advances_Calendar_MinDate()
    {
        var picker = new DateTimePicker
        {
            Culture = EnUs,
            ClockFormat = TimePickerClockFormat.TwentyFourHour,
            Precision = TimePickerPrecision.Second,
            MinDateTime = new DateTime(2026, 10, 10, 14, 30, 15, 427),
            SelectedDateTime = new DateTime(2026, 10, 11, 9, 0, 0),
            Width = 320
        };
        var window = TestHelpers.Show(picker);
        try
        {
            picker.IsDropDownOpen = true;
            Dispatcher.UIThread.RunJobs();

            var panel = picker.Panel!;
            // Pick the MinDateTime boundary day; earlier time 09:00:00 must clamp up to 14:30:16 (not 14:30:15) so Confirm stays enabled.
            panel.Calendar!.OnDayActivated(new DateOnly(2026, 10, 10));
            Dispatcher.UIThread.RunJobs();

            panel.ConfirmButton!.IsEnabled.ShouldBeTrue();
            panel.ConfirmButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();

            picker.SelectedDateTime.ShouldBe(new DateTime(2026, 10, 10, 14, 30, 16));

            // Minute precision with 23:59:30 has no valid minute left on 2026-10-10, so Calendar.MinDate advances to 2026-10-11.
            picker.Precision = TimePickerPrecision.Minute;
            picker.MinDateTime = new DateTime(2026, 10, 10, 23, 59, 30);
            picker.IsDropDownOpen = true;
            Dispatcher.UIThread.RunJobs();

            panel.Calendar.MinDate.ShouldBe(new DateOnly(2026, 10, 11));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Escape_From_Footer_Or_Columns_Steps_Back_ViewMode_And_AltUp_Closes()
    {
        var picker = new DateTimePicker
        {
            Culture = EnUs,
            SelectedDateTime = new DateTime(2026, 10, 10, 14, 30, 0),
            Width = 320
        };
        var window = TestHelpers.Show(picker);
        try
        {
            picker.IsDropDownOpen = true;
            Dispatcher.UIThread.RunJobs();

            var panel = picker.Panel!;
            var calendar = panel.Calendar!;
            calendar.ViewMode = CalendarViewMode.Year;
            Dispatcher.UIThread.RunJobs();

            // Focus the footer Confirm button; Escape must still step back Year -> Month -> Day -> Close.
            panel.ConfirmButton!.Focus();
            Dispatcher.UIThread.RunJobs();

            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            calendar.ViewMode.ShouldBe(CalendarViewMode.Month);
            picker.IsDropDownOpen.ShouldBeTrue();

            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            calendar.ViewMode.ShouldBe(CalendarViewMode.Day);
            picker.IsDropDownOpen.ShouldBeTrue();

            // Alt+Up closes even while Calendar is in Year view.
            calendar.ViewMode = CalendarViewMode.Year;
            panel.ConfirmButton.Focus();
            Dispatcher.UIThread.RunJobs();

            window.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.Alt);
            Dispatcher.UIThread.RunJobs();
            picker.IsDropDownOpen.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Confirm_Preserves_SelectedDateTime_Kind()
    {
        var initial = new DateTime(2026, 10, 10, 14, 30, 0, DateTimeKind.Local);
        var picker = new DateTimePicker
        {
            Culture = EnUs,
            SelectedDateTime = initial,
            Width = 320
        };
        var window = TestHelpers.Show(picker);
        try
        {
            picker.IsDropDownOpen = true;
            Dispatcher.UIThread.RunJobs();

            var panel = picker.Panel!;
            panel.Calendar!.OnDayActivated(new DateOnly(2026, 10, 12));
            Dispatcher.UIThread.RunJobs();
            panel.ConfirmButton!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();

            picker.SelectedDateTime.ShouldNotBeNull();
            picker.SelectedDateTime!.Value.Kind.ShouldBe(DateTimeKind.Local);
            picker.SelectedDateTime!.Value.ShouldBe(new DateTime(2026, 10, 12, 14, 30, 0, DateTimeKind.Local));
        }
        finally
        {
            window.Close();
        }
    }
}
