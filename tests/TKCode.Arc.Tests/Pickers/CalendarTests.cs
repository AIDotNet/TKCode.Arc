using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace TKCode.Arc.Tests.Pickers;

public class CalendarTests
{
    private static readonly CultureInfo EnUs = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo ZhCn = CultureInfo.GetCultureInfo("zh-CN");
    private static (Calendar Calendar, Avalonia.Controls.Window Window) Show(Calendar calendar)
    {
        var window = TestHelpers.Show(calendar);
        window.Width = 500;
        window.Height = 600;
        Dispatcher.UIThread.RunJobs();
        return (calendar, window);
    }

    private static CalendarMonthStrip Strip(Calendar calendar) =>
        TestHelpers.Descendant<CalendarMonthStrip>(calendar);

    private static Avalonia.Controls.Button PartButton(Calendar calendar, string name) =>
        TestHelpers.Descendant<Avalonia.Controls.Button>(calendar, name);

    private static CalendarQuickPickView QuickPick(Calendar calendar) =>
        TestHelpers.Descendant<CalendarQuickPickView>(calendar, "PART_QuickPick");

    private static void Click(Avalonia.Controls.Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    private static void ClickQuickPickCell(Calendar calendar, Avalonia.Controls.Window window, int index)
    {
        var quickPick = QuickPick(calendar);
        var col = index % 3;
        var row = index / 3;
        var local = new Point(
            (col + 0.5) / 3.0 * quickPick.Bounds.Width,
            (row + 0.5) / 4.0 * quickPick.Bounds.Height);
        var point = quickPick.TranslatePoint(local, window)!.Value;
        window.MouseDown(point, MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(point, MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    private static string ButtonText(Avalonia.Controls.Button button) =>
        button.Content as string ?? TestHelpers.Descendant<TextBlock>(button).Text ?? string.Empty;

    [AvaloniaFact]
    public void Every_Month_Shows_Six_Weeks()
    {
        var (calendar, window) = Show(new Calendar { DisplayMonth = new DateOnly(2026, 2, 1) });
        try
        {
            var pane = Strip(calendar).PresentPane!;
            pane.DayCells.Count.ShouldBe(42);
            pane.DayCells[0].Date.ShouldBe(new DateOnly(2026, 2, 1)); // Feb 1 2026 is a Sunday
            pane.DayCells[41].Date.ShouldBe(new DateOnly(2026, 3, 14));
            pane.DayCells[30].IsOutside.ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void FocusTabbableDay_Focuses_The_Selected_Day_Or_The_First_Open_One()
    {
        var calendar = new Calendar { SelectedDate = new DateOnly(2026, 10, 14) };
        var (_, window) = Show(calendar);
        try
        {
            calendar.FocusTabbableDay().ShouldBeTrue();
            var focused = Strip(calendar).PresentPane!.FindCell(new DateOnly(2026, 10, 14))!;
            focused.IsFocused.ShouldBeTrue();

            // Nothing selected and today outside the month: the first day that is not disabled.
            calendar.SelectedDate = null;
            calendar.DisplayMonth = new DateOnly(2030, 3, 1);
            calendar.DisabledDates = d => d.Day < 3;
            Dispatcher.UIThread.RunJobs();
            calendar.FocusTabbableDay().ShouldBeTrue();
            Strip(calendar).PresentPane!.FindCell(new DateOnly(2030, 3, 3))!.IsFocused.ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Keyboard_Moves_Focus_Across_Months_And_Selects()
    {
        var selected = new List<DateOnly>();
        var calendar = new Calendar { SelectedDate = new DateOnly(2026, 10, 31) };
        calendar.DateSelected += (_, e) => selected.Add(e.Date);
        var (_, window) = Show(calendar);
        try
        {
            var cell = Strip(calendar).PresentPane!.FindCell(new DateOnly(2026, 10, 31))!;
            cell.IsTabStop.ShouldBeTrue();
            cell.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            calendar.DisplayMonth.ShouldBe(new DateOnly(2026, 11, 1));
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            calendar.SelectedDate.ShouldBe(new DateOnly(2026, 11, 1));
            selected.ShouldBe([new DateOnly(2026, 11, 1)]);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Disabled_Days_Are_Skipped_In_The_Direction_Of_Travel()
    {
        var calendar = new Calendar
        {
            SelectedDate = new DateOnly(2026, 10, 16), // Friday
            DisabledDates = d => d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday
        };
        var (_, window) = Show(calendar);
        try
        {
            Strip(calendar).PresentPane!.FindCell(new DateOnly(2026, 10, 16))!.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            calendar.SelectedDate.ShouldBe(new DateOnly(2026, 10, 19));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Shift_PageDown_Moves_A_Year_And_Clamps_The_Day()
    {
        var calendar = new Calendar { SelectedDate = new DateOnly(2028, 2, 29) };
        var (_, window) = Show(calendar);
        try
        {
            Strip(calendar).PresentPane!.FindCell(new DateOnly(2028, 2, 29))!.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.PageDown, RawInputModifiers.Shift);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            calendar.SelectedDate.ShouldBe(new DateOnly(2029, 2, 28));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Header_Buttons_Switch_ViewMode_Between_Day_Month_And_Year()
    {
        var calendar = new Calendar { DisplayMonth = new DateOnly(2026, 10, 1), Culture = EnUs };
        var (_, window) = Show(calendar);
        try
        {
            var monthBtn = PartButton(calendar, "PART_MonthButton");
            var yearBtn = PartButton(calendar, "PART_YearButton");
            var decadeTitle = TestHelpers.Descendant<TextBlock>(calendar, "PART_DecadeTitle");

            calendar.ViewMode.ShouldBe(CalendarViewMode.Day);
            monthBtn.IsVisible.ShouldBeTrue();
            yearBtn.IsVisible.ShouldBeTrue();
            decadeTitle.IsVisible.ShouldBeFalse();

            Click(monthBtn);
            calendar.ViewMode.ShouldBe(CalendarViewMode.Month);
            monthBtn.IsVisible.ShouldBeFalse();
            yearBtn.IsVisible.ShouldBeTrue();
            decadeTitle.IsVisible.ShouldBeFalse();

            Click(yearBtn);
            calendar.ViewMode.ShouldBe(CalendarViewMode.Year);
            monthBtn.IsVisible.ShouldBeFalse();
            yearBtn.IsVisible.ShouldBeFalse();
            decadeTitle.IsVisible.ShouldBeTrue();
            decadeTitle.Text.ShouldBe("2020 – 2029");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Header_Order_And_Text_Follow_Culture()
    {
        var oct = new DateOnly(2026, 10, 1);
        var enParts = PickerDateFormat.GetYearMonthHeaderParts(oct, EnUs);
        enParts.YearFirst.ShouldBeFalse();
        enParts.MonthText.ShouldBe("October");
        enParts.YearText.ShouldBe("2026");

        var zhParts = PickerDateFormat.GetYearMonthHeaderParts(oct, ZhCn);
        zhParts.YearFirst.ShouldBeTrue();
        zhParts.YearText.ShouldBe("2026年");
        zhParts.MonthText.ShouldBe("10月");

        var enCal = new Calendar { DisplayMonth = oct, Culture = EnUs };
        var zhCal = new Calendar { DisplayMonth = oct, Culture = ZhCn };
        var window = TestHelpers.Show(new StackPanel { Children = { enCal, zhCal } });
        window.Width = 500;
        window.Height = 800;
        Dispatcher.UIThread.RunJobs();
        try
        {
            var enMonth = PartButton(enCal, "PART_MonthButton");
            var enYear = PartButton(enCal, "PART_YearButton");
            ButtonText(enMonth).ShouldBe("October");
            ButtonText(enYear).ShouldBe("2026");
            enMonth.TranslatePoint(default, enCal)!.Value.X
                .ShouldBeLessThan(enYear.TranslatePoint(default, enCal)!.Value.X);

            var zhMonth = PartButton(zhCal, "PART_MonthButton");
            var zhYear = PartButton(zhCal, "PART_YearButton");
            ButtonText(zhYear).ShouldBe("2026年");
            ButtonText(zhMonth).ShouldBe("10月");
            zhYear.TranslatePoint(default, zhCal)!.Value.X
                .ShouldBeLessThan(zhMonth.TranslatePoint(default, zhCal)!.Value.X);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void QuickPick_Year_To_Month_To_Day_Updates_DisplayMonth_Without_Firing_DateSelected()
    {
        var selected = new List<DateOnly>();
        var calendar = new Calendar { DisplayMonth = new DateOnly(2026, 10, 1), Culture = EnUs };
        calendar.DateSelected += (_, e) => selected.Add(e.Date);
        var (_, window) = Show(calendar);
        try
        {
            Click(PartButton(calendar, "PART_YearButton"));
            calendar.ViewMode.ShouldBe(CalendarViewMode.Year);

            // Decade 2020..2029 has cells 2019..2030, so 2025 is at index 6.
            ClickQuickPickCell(calendar, window, 6);
            calendar.ViewMode.ShouldBe(CalendarViewMode.Month);
            calendar.DisplayMonth!.Value.Year.ShouldBe(2025);
            ButtonText(PartButton(calendar, "PART_YearButton")).ShouldBe("2025");

            // Month cells 0..11 map to Jan..Dec, so April (month 4) is index 3.
            ClickQuickPickCell(calendar, window, 3);
            calendar.ViewMode.ShouldBe(CalendarViewMode.Day);
            calendar.DisplayMonth.ShouldBe(new DateOnly(2025, 4, 1));
            selected.ShouldBeEmpty();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void QuickPick_Decade_And_Year_Navigation_Respects_MinDate_And_MaxDate()
    {
        var calendar = new Calendar
        {
            DisplayMonth = new DateOnly(2026, 6, 1),
            MinDate = new DateOnly(2015, 3, 10),
            MaxDate = new DateOnly(2032, 8, 20),
            Culture = EnUs
        };
        var (_, window) = Show(calendar);
        try
        {
            var prev = PartButton(calendar, "PART_Previous");
            var next = PartButton(calendar, "PART_Next");
            var decadeTitle = TestHelpers.Descendant<TextBlock>(calendar, "PART_DecadeTitle");

            // Year view: ±10 years and MinDate/MaxDate decade bounds.
            Click(PartButton(calendar, "PART_YearButton"));
            decadeTitle.Text.ShouldBe("2020 – 2029");
            prev.IsEnabled.ShouldBeTrue();
            next.IsEnabled.ShouldBeTrue();

            Click(next);
            decadeTitle.Text.ShouldBe("2030 – 2039");
            next.IsEnabled.ShouldBeFalse();
            prev.IsEnabled.ShouldBeTrue();

            Click(prev);
            Click(prev);
            decadeTitle.Text.ShouldBe("2010 – 2019");
            prev.IsEnabled.ShouldBeFalse();
            next.IsEnabled.ShouldBeTrue();

            // Year 2012 (index 3 in 2009..2020) is < MinDate.Year (2015): stays in Year view.
            ClickQuickPickCell(calendar, window, 3);
            calendar.ViewMode.ShouldBe(CalendarViewMode.Year);

            // Year 2016 (index 7) is allowed: enters Month view.
            ClickQuickPickCell(calendar, window, 7);
            calendar.ViewMode.ShouldBe(CalendarViewMode.Month);
            calendar.DisplayMonth!.Value.Year.ShouldBe(2016);

            // Month view: ±1 year and MinDate/MaxDate bounds.
            calendar.MinDate = new DateOnly(2025, 3, 10);
            calendar.MaxDate = new DateOnly(2027, 8, 20);
            calendar.DisplayMonth = new DateOnly(2026, 6, 1);
            Dispatcher.UIThread.RunJobs();

            Click(prev);
            calendar.DisplayMonth!.Value.Year.ShouldBe(2025);
            prev.IsEnabled.ShouldBeFalse();

            // January (index 0) < MinDate (2025-03-10): stays in Month view.
            ClickQuickPickCell(calendar, window, 0);
            calendar.ViewMode.ShouldBe(CalendarViewMode.Month);

            Click(next);
            Click(next);
            calendar.DisplayMonth!.Value.Year.ShouldBe(2027);
            next.IsEnabled.ShouldBeFalse();

            // September (index 8) > MaxDate (2027-08-20): stays in Month view.
            ClickQuickPickCell(calendar, window, 8);
            calendar.ViewMode.ShouldBe(CalendarViewMode.Month);

            // August (index 7) is allowed: returns to Day view.
            ClickQuickPickCell(calendar, window, 7);
            calendar.ViewMode.ShouldBe(CalendarViewMode.Day);
            calendar.DisplayMonth.ShouldBe(new DateOnly(2027, 8, 1));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Today_Button_From_Month_Or_Year_View_Returns_To_Day_And_Selects_Today()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var expectedMonth = new DateOnly(today.Year, today.Month, 1);
        var calendar = new Calendar { DisplayMonth = new DateOnly(2020, 1, 1), Culture = EnUs };
        var (_, window) = Show(calendar);
        try
        {
            var todayBtn = PartButton(calendar, "PART_Today");

            Click(PartButton(calendar, "PART_MonthButton"));
            calendar.ViewMode.ShouldBe(CalendarViewMode.Month);
            Click(todayBtn);
            calendar.ViewMode.ShouldBe(CalendarViewMode.Day);
            calendar.DisplayMonth.ShouldBe(expectedMonth);
            calendar.SelectedDate.ShouldBe(today);

            calendar.SelectedDate = null;
            calendar.DisplayMonth = new DateOnly(2030, 5, 1);
            Dispatcher.UIThread.RunJobs();
            Click(PartButton(calendar, "PART_YearButton"));
            calendar.ViewMode.ShouldBe(CalendarViewMode.Year);
            Click(todayBtn);
            calendar.ViewMode.ShouldBe(CalendarViewMode.Day);
            calendar.DisplayMonth.ShouldBe(expectedMonth);
            calendar.SelectedDate.ShouldBe(today);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void QuickPick_Keyboard_Navigation_And_Escape_StepBack()
    {
        var selected = new List<DateOnly>();
        var calendar = new Calendar { DisplayMonth = new DateOnly(2026, 10, 1), Culture = EnUs };
        calendar.DateSelected += (_, e) => selected.Add(e.Date);
        var (_, window) = Show(calendar);
        try
        {
            var quickPick = QuickPick(calendar);
            var decadeTitle = TestHelpers.Descendant<TextBlock>(calendar, "PART_DecadeTitle");

            Click(PartButton(calendar, "PART_YearButton"));
            calendar.ViewMode.ShouldBe(CalendarViewMode.Year);
            quickPick.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();

            // Focused year starts at 2026 (index 7); ArrowLeft -> 2025.
            window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.PageDown, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            decadeTitle.Text.ShouldBe("2030 – 2039");

            window.KeyPressQwerty(PhysicalKey.PageUp, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            decadeTitle.Text.ShouldBe("2020 – 2029");

            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            calendar.ViewMode.ShouldBe(CalendarViewMode.Month);
            calendar.DisplayMonth!.Value.Year.ShouldBe(2025);

            // Month view: Home -> Jan, ArrowRight -> Feb, PageDown -> 2026, PageUp -> 2025, Space -> Day.
            quickPick.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            window.KeyPressQwerty(PhysicalKey.Home, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.PageDown, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            ButtonText(PartButton(calendar, "PART_YearButton")).ShouldBe("2026");

            window.KeyPressQwerty(PhysicalKey.PageUp, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            ButtonText(PartButton(calendar, "PART_YearButton")).ShouldBe("2025");

            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            calendar.ViewMode.ShouldBe(CalendarViewMode.Day);
            calendar.DisplayMonth.ShouldBe(new DateOnly(2025, 2, 1));
            selected.ShouldBeEmpty();

            // Escape steps back Year -> Month -> Day.
            Click(PartButton(calendar, "PART_YearButton"));
            calendar.ViewMode.ShouldBe(CalendarViewMode.Year);
            quickPick.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();

            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            calendar.ViewMode.ShouldBe(CalendarViewMode.Month);

            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            calendar.ViewMode.ShouldBe(CalendarViewMode.Day);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Year_View_Keyboard_Wrap_Moves_Forward_And_Year1_Decade_Starts_At_One()
    {
        var calendar = new Calendar
        {
            Culture = EnUs,
            DisplayMonth = new DateOnly(2026, 6, 1)
        };
        var window = TestHelpers.Show(calendar);
        try
        {
            calendar.ViewMode = CalendarViewMode.Year;
            Dispatcher.UIThread.RunJobs();

            var quickPick = TestHelpers.Descendant<CalendarQuickPickView>(calendar);
            quickPick.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();

            // End focuses cell 11 (2030 in 2020-2029); ArrowRight must advance to 2031 in 2030-2039, not jump backward to 2029.
            window.KeyPressQwerty(PhysicalKey.End, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            calendar.ViewMode.ShouldBe(CalendarViewMode.Month);
            calendar.DisplayMonth!.Value.Year.ShouldBe(2031);

            // Year 1 decade label starts at 1, not 0.
            calendar.DisplayMonth = new DateOnly(1, 1, 1);
            calendar.ViewMode = CalendarViewMode.Year;
            Dispatcher.UIThread.RunJobs();

            calendar.DecadeLabel.ShouldBe("1 \u2013 9");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Non_Day_View_Removes_DayBody_From_Tab_Navigation()
    {
        var calendar = new Calendar
        {
            Culture = EnUs,
            DisplayMonth = new DateOnly(2026, 6, 1)
        };
        var window = TestHelpers.Show(calendar);
        try
        {
            var dayBody = TestHelpers.Descendant<Control>(calendar, "PART_DayBody");
            KeyboardNavigation.GetTabNavigation(dayBody).ShouldBe(KeyboardNavigationMode.Continue);

            calendar.ViewMode = CalendarViewMode.Month;
            Dispatcher.UIThread.RunJobs();
            KeyboardNavigation.GetTabNavigation(dayBody).ShouldBe(KeyboardNavigationMode.None);

            calendar.ViewMode = CalendarViewMode.Day;
            Dispatcher.UIThread.RunJobs();
            KeyboardNavigation.GetTabNavigation(dayBody).ShouldBe(KeyboardNavigationMode.Continue);
        }
        finally
        {
            window.Close();
        }
    }
}
