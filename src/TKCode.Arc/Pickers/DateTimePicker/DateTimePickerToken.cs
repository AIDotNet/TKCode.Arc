using Avalonia;

namespace TKCode.Arc;

[ControlDesignToken]
internal sealed class DateTimePickerToken : AbstractControlDesignToken
{
    /// <summary>Gap between the calendar icon, the value and the chevron (Arc: <c>gap: 9px</c>).</summary>
    public double AffixGap { get; set; }

    /// <summary>Square of the chevron toggle; its negative right margin keeps the glyph 12px from the border.</summary>
    public double DropDownButtonSize { get; set; }
    public Thickness DropDownButtonMargin { get; set; }

    /// <summary>Popup spacing from the trigger and panel insets.</summary>
    public double PopupGap { get; set; }
    public Thickness PopupInset { get; set; }
    public Thickness PopupCompactInset { get; set; }

    /// <summary>Spacing on either side of the divider between Calendar and the time pane.</summary>
    public double DividerSpacing { get; set; }
    public double StackedSpacing { get; set; }
    public double StackedColumnsMaxHeight { get; set; }

    /// <summary>Time readout header spacing and margins above the columns.</summary>
    public double TimeHeaderSpacing { get; set; }
    public Thickness TimeHeaderMargin { get; set; }
    public Thickness TimeHeaderPadding { get; set; }

    /// <summary>Column dimensions reused with <see cref="TimePickerList"/> and <see cref="TimePickerColumnsPanel"/>.</summary>
    public double ColumnMinWidth { get; set; }
    public double ColumnGap { get; set; }
    public double ColumnOptionInset { get; set; }
    public double OptionHeight { get; set; }
    public double OptionRadius { get; set; }
    public double DotDiameter { get; set; }

    /// <summary>Footer layout and action button metrics.</summary>
    public Thickness FooterMargin { get; set; }
    public Thickness FooterInset { get; set; }
    public Thickness FooterButtonInset { get; set; }
    public double FooterButtonSpacing { get; set; }
    public double FooterButtonDisabledOpacity { get; set; }

    /// <summary>Line height of the value copy (14px × 1.4).</summary>
    public double ValueLineHeight { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        AffixGap = 9;
        DropDownButtonSize = 28;
        DropDownButtonMargin = new Thickness(0, 0, -6, 0);
        PopupGap = 8;
        PopupInset = new Thickness(16);
        PopupCompactInset = new Thickness(12);
        DividerSpacing = 14;
        StackedSpacing = 12;
        StackedColumnsMaxHeight = 180;
        TimeHeaderSpacing = 6;
        TimeHeaderMargin = new Thickness(0, 0, 0, 8);
        TimeHeaderPadding = new Thickness(4, 2, 4, 8);
        ColumnMinWidth = 52;
        ColumnGap = 4;
        ColumnOptionInset = 8;
        OptionHeight = 36;
        OptionRadius = 18;
        DotDiameter = 6;
        FooterMargin = new Thickness(0, 14, 0, 0);
        FooterInset = new Thickness(0, 11, 0, 0);
        FooterButtonInset = new Thickness(8, 4);
        FooterButtonSpacing = 6;
        FooterButtonDisabledOpacity = 0.4;
        ValueLineHeight = 14 * 1.4;
    }

    public override void ApplyCompact(bool isDarkMode)
    {
        base.ApplyCompact(isDarkMode);
        AffixGap = 6;
        DropDownButtonSize = 24;
        PopupGap = 6;
        PopupInset = new Thickness(12);
        PopupCompactInset = new Thickness(10);
        DividerSpacing = 10;
        StackedSpacing = 8;
        StackedColumnsMaxHeight = 160;
        TimeHeaderSpacing = 4;
        TimeHeaderMargin = new Thickness(0, 0, 0, 6);
        TimeHeaderPadding = new Thickness(2, 2, 2, 6);
        ColumnMinWidth = 44;
        ColumnGap = 2;
        ColumnOptionInset = 6;
        OptionHeight = 28;
        OptionRadius = 10;
        FooterMargin = new Thickness(0, 10, 0, 0);
        FooterInset = new Thickness(0, 8, 0, 0);
        FooterButtonSpacing = 4;
        ValueLineHeight = 13 * 1.38;
    }
}
