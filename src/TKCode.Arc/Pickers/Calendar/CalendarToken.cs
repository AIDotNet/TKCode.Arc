using Avalonia;

namespace TKCode.Arc;

[ControlDesignToken]
internal sealed class CalendarToken : AbstractControlDesignToken
{
    public double HeaderMinHeight { get; set; }
    public Thickness HeaderMargin { get; set; }
    public Thickness NavigationMargin { get; set; }
    public double NavButtonSize { get; set; }
    public Thickness TodayButtonPadding { get; set; }
    public Thickness WeekdaysMargin { get; set; }
    public double NavDisabledOpacity { get; set; }
    public double SubtextFontSize { get; set; }
    public double BadgeFontSize { get; set; }
    public double DecoratedCellHeight { get; set; }
    public double DecoratedCornerRadius { get; set; }
    public Thickness TitleButtonPadding { get; set; }
    public double QuickPickGap { get; set; }
    public double QuickPickCornerRadius { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        HeaderMinHeight = 34;
        HeaderMargin = new Thickness(0, 0, 0, 14);
        NavigationMargin = new Thickness(0, 0, -6, 0);
        NavButtonSize = 32;
        TodayButtonPadding = new Thickness(11, 0);
        TitleButtonPadding = new Thickness(8, 0);
        WeekdaysMargin = new Thickness(0, 0, 0, 6);
        NavDisabledOpacity = 0.36;
        SubtextFontSize = 10;
        BadgeFontSize = 9;
        DecoratedCellHeight = 50;
        DecoratedCornerRadius = 10;
        QuickPickGap = 8;
        QuickPickCornerRadius = 10;
    }

    public override void ApplyCompact(bool isDarkMode)
    {
        base.ApplyCompact(isDarkMode);
        HeaderMinHeight = 28;
        HeaderMargin = new Thickness(0, 0, 0, 8);
        NavButtonSize = 26;
        TodayButtonPadding = new Thickness(8, 0);
        TitleButtonPadding = new Thickness(6, 0);
        WeekdaysMargin = new Thickness(0, 0, 0, 4);
        SubtextFontSize = 9;
        BadgeFontSize = 8;
        DecoratedCellHeight = 44;
        DecoratedCornerRadius = 8;
        QuickPickGap = 6;
        QuickPickCornerRadius = 8;
    }
}
