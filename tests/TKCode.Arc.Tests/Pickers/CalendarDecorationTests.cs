using Avalonia.Headless.XUnit;
using Avalonia.Threading;

namespace TKCode.Arc.Tests.Pickers;

public class CalendarDecorationTests
{
    [Fact]
    public void ChineseLunar_Provider_Computes_Lunar_Dates_And_24_Solar_Terms()
    {
        var provider = CalendarDayProviders.ChineseLunar(includeSolarTerms: true);

        // 2026 known Chinese solar terms
        CalendarDayProviders.GetSolarTerm(new DateOnly(2026, 1, 5)).ShouldBe("小寒");
        CalendarDayProviders.GetSolarTerm(new DateOnly(2026, 2, 4)).ShouldBe("立春");
        CalendarDayProviders.GetSolarTerm(new DateOnly(2026, 4, 5)).ShouldBe("清明");
        CalendarDayProviders.GetSolarTerm(new DateOnly(2026, 12, 22)).ShouldBe("冬至");

        var qingming = provider(new DateOnly(2026, 4, 5));
        qingming.ShouldNotBeNull();
        qingming!.Value.Subtext.ShouldBe("清明");
        qingming.Value.SubtextTone.ShouldBe(CalendarDayTone.Accent);

        // 2026-02-17 is Chinese New Year (正月初一) -> shows month name "正月".
        var cny = provider(new DateOnly(2026, 2, 17));
        cny.ShouldNotBeNull();
        cny!.Value.Subtext.ShouldBe("正月");
        cny.Value.SubtextTone.ShouldBe(CalendarDayTone.Neutral);
    }

    [Fact]
    public void WorkdaysAndHolidays_Composes_With_ChineseLunar()
    {
        var holidays = new HashSet<DateOnly> { new(2026, 4, 5) };
        var workdays = new HashSet<DateOnly> { new(2026, 5, 9) };
        var composed = CalendarDayProviders.Compose(
            CalendarDayProviders.ChineseLunar(includeSolarTerms: true),
            CalendarDayProviders.WorkdaysAndHolidays(holidays, workdays));

        var holiday = composed(new DateOnly(2026, 4, 5));
        holiday.ShouldNotBeNull();
        holiday!.Value.Subtext.ShouldBe("清明");
        holiday.Value.SubtextTone.ShouldBe(CalendarDayTone.Accent);
        holiday.Value.Badge.ShouldBe("休");
        holiday.Value.BadgeTone.ShouldBe(CalendarDayTone.Success);

        var workday = composed(new DateOnly(2026, 5, 9));
        workday.ShouldNotBeNull();
        workday!.Value.Badge.ShouldBe("班");
        workday.Value.BadgeTone.ShouldBe(CalendarDayTone.Danger);
        workday.Value.Subtext.ShouldNotBeNullOrEmpty();
    }

    [AvaloniaFact]
    public void Calendar_Applies_Decorations_Grows_Cell_Height_And_Refreshes()
    {
        var holidays = new HashSet<DateOnly> { new(2026, 4, 5) };
        var calendar = new Calendar
        {
            DisplayMonth = new DateOnly(2026, 4, 1)
        };
        var window = TestHelpers.Show(calendar);
        try
        {
            var strip = TestHelpers.Descendant<CalendarMonthStrip>(calendar);
            var plainHeight = strip.Bounds.Height;
            plainHeight.ShouldBeGreaterThan(0);

            calendar.DayDecorationProvider = CalendarDayProviders.Compose(
                CalendarDayProviders.ChineseLunar(),
                CalendarDayProviders.WorkdaysAndHolidays(holidays));
            Dispatcher.UIThread.RunJobs();

            strip.Bounds.Height.ShouldBeGreaterThan(plainHeight);
            var cell = strip.PresentPane!.FindCell(new DateOnly(2026, 4, 5))!;
            cell.Decoration.ShouldNotBeNull();
            cell.Decoration!.Value.Subtext.ShouldBe("清明");
            cell.Decoration.Value.Badge.ShouldBe("休");

            // Async data arrival: mutate set and call RefreshDays().
            holidays.Add(new DateOnly(2026, 4, 6));
            calendar.RefreshDays();
            Dispatcher.UIThread.RunJobs();

            var nextCell = strip.PresentPane.FindCell(new DateOnly(2026, 4, 6))!;
            nextCell.Decoration.ShouldNotBeNull();
            nextCell.Decoration!.Value.Badge.ShouldBe("休");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void DatePicker_Forwards_DayDecorationProvider_To_Calendar()
    {
        var provider = CalendarDayProviders.ChineseLunar();
        var picker = new DatePicker { DayDecorationProvider = provider };
        var window = TestHelpers.Show(picker);
        try
        {
            picker.IsDropDownOpen = true;
            Dispatcher.UIThread.RunJobs();
            picker.PopupCalendar.ShouldNotBeNull();
            picker.PopupCalendar!.DayDecorationProvider.ShouldBe(provider);
        }
        finally
        {
            window.Close();
        }
    }
}
