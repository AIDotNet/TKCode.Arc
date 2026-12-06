using Avalonia;

namespace TKCode.Arc;

[ControlDesignToken]
internal sealed class SplashScreenToken : AbstractControlDesignToken
{
    /// <summary>Outer padding around the splash screen layout.</summary>
    public Thickness Padding { get; set; }

    /// <summary>Vertical spacing between the brand content, titles, status and progress indicator.</summary>
    public double ContentSpacing { get; set; }

    /// <summary>Maximum width of the centered content column.</summary>
    public double MaxContentWidth { get; set; }

    /// <summary>Diameter of the indeterminate spinner and determinate ring.</summary>
    public double IndicatorSize { get; set; }

    /// <summary>Stroke thickness of the determinate progress ring.</summary>
    public double IndicatorThickness { get; set; }

    /// <summary>Scale at the start of a <see cref="SplashTransition.ScaleFade"/> entrance.</summary>
    public double EnterScale { get; set; }

    /// <summary>Scale at the end of a <see cref="SplashTransition.ScaleFade"/> exit.</summary>
    public double ExitScale { get; set; }

    /// <summary>Vertical slide distance in px for <see cref="SplashTransition.SlideUp"/>.</summary>
    public double SlideOffset { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        Padding = new Thickness(32);
        ContentSpacing = 14;
        MaxContentWidth = 380;
        IndicatorSize = 24;
        IndicatorThickness = 2.5;
        EnterScale = 0.96;
        ExitScale = 1.04;
        SlideOffset = 24;
    }

    public override void ApplyCompact(bool isDarkMode)
    {
        base.ApplyCompact(isDarkMode);
        Padding = new Thickness(20);
        ContentSpacing = 10;
        IndicatorSize = 20;
    }
}
