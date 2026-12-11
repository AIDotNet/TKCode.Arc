using Avalonia;
using Avalonia.Headless.XUnit;
using TKCode.Arc.Localization;

namespace TKCode.Arc.Tests.Pickers;

public sealed class PickerSelectiveRegistrationTests
{
    [AvaloniaTheory]
    [InlineData("Calendar")]
    [InlineData("DatePicker")]
    [InlineData("DateRangePicker")]
    [InlineData("TimePicker")]
    [InlineData("DateTimePicker")]
    [InlineData("Pickers")]
    public void Selective_Picker_Registration_Includes_Picker_Localization_Catalog(string selection)
    {
        var builder = new ArcBuilder()
            .UseArcControls(controls =>
            {
                switch (selection)
                {
                    case "Calendar":
                        controls.UseCalendar();
                        break;
                    case "DatePicker":
                        controls.UseDatePicker();
                        break;
                    case "DateRangePicker":
                        controls.UseDateRangePicker();
                        break;
                    case "TimePicker":
                        controls.UseTimePicker();
                        break;
                    case "DateTimePicker":
                        controls.UseDateTimePicker();
                        break;
                    case "Pickers":
                        controls.UsePickers();
                        break;
                }
            })
            .UseLanguages(LanguageTags.ZhCN, new[] { LanguageTags.EnUS, LanguageTags.ZhCN });

        var runtime = ArcRuntime.Install(new Application(), builder);

        runtime.Languages.Catalogs.ShouldContain(PickerLangResources.Catalog);
        runtime.Languages.Resources.TryGetResource(PickerLangResources.Key(PickerLangResourceKind.Clear), null, out var clear).ShouldBeTrue();
        clear.ShouldBe("清除");
        runtime.Languages.Resources.TryGetResource(PickerLangResources.Key(PickerLangResourceKind.DatePlaceholder), null, out var placeholder).ShouldBeTrue();
        placeholder.ShouldBe("请选择日期");
        runtime.Languages.Resources.TryGetResource(PickerLangResources.Key(PickerLangResourceKind.Today), null, out var today).ShouldBeTrue();
        today.ShouldBe("今天");
        runtime.Languages.Resources.TryGetResource(PickerLangResources.Key(PickerLangResourceKind.TimePlaceholder), null, out var timePlaceholder).ShouldBeTrue();
        timePlaceholder.ShouldBe("请选择时间");
        runtime.Languages.Resources.TryGetResource(PickerLangResources.Key(PickerLangResourceKind.DateTimePlaceholder), null, out var dateTimePlaceholder).ShouldBeTrue();
        dateTimePlaceholder.ShouldBe("请选择日期时间");
    }

    [AvaloniaFact]
    public void Selective_Unrelated_Control_Does_Not_Pull_In_Picker_Localization_Catalog()
    {
        var builder = new ArcBuilder()
            .UseArcControls(static controls => controls.UseButton())
            .UseLanguages(LanguageTags.ZhCN, new[] { LanguageTags.EnUS, LanguageTags.ZhCN });

        var runtime = ArcRuntime.Install(new Application(), builder);

        runtime.Languages.Catalogs.ShouldNotContain(PickerLangResources.Catalog);
    }
}
