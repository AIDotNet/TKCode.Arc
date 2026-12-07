using System.Globalization;
using TKCode.Arc.Localization;
using TKCode.Arc.Motion;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;

namespace TKCode.Arc;

/// <summary>
/// One day of a calendar month pane. Rendered directly (no template): hover fill, press scale, the number
/// (whose color hands off to the selection color with a delay so it flips as the disc passes), today's dot
/// and the keyboard focus ring. The selected disc itself is drawn by the pane underneath.
/// </summary>
internal sealed class CalendarDayCell : Control
{
    // One platform cursor for every day of every calendar (Configure used to create one per cell per refresh).
    private static Cursor? s_hand;

    private readonly CalendarMonthPane _pane;
    // TextLayout: a cached FormattedText re-shapes on every DrawText; the layout keeps its lines and is rebuilt only
    // when the day, weight, palette or (while the selection fades) the color changes.
    private TextLayout? _text;
    private int _textDay;
    private bool _textBold;
    private Color _textColor;
    private TextLayout? _subtextLayout;
    private string? _subtextValue;
    private Color _subtextColor;
    private int _subtextVersion = -1;
    private ImmutableSolidColorBrush? _subtextBrush;
    private TextLayout? _badgeLayout;
    private string? _badgeValue;
    private Color _badgeColor;
    private int _badgeVersion = -1;
    private ImmutableSolidColorBrush? _badgeBrush;
    private MotionValue<double>? _selectedness;
    private MotionValue<double>? _hover;
    private MotionValue<double>? _press;
    private bool _pressed;
    private bool _configured;

    public CalendarDayCell(CalendarMonthPane pane)
    {
        _pane = pane;
        Focusable = true;
        Cursor = Hand;
    }

    private static Cursor Hand => s_hand ??= new Cursor(StandardCursorType.Hand);

    public DateOnly Date { get; private set; }
    public bool IsOutside { get; private set; }
    public bool IsDisabled { get; private set; }
    public bool IsToday { get; private set; }
    public bool IsSelected { get; private set; }
    public CalendarDayDecoration? Decoration { get; private set; }

    /// <summary>0 = resting number color, 1 = selected number color.</summary>
    private double Selectedness => _selectedness?.Value ?? (IsSelected ? 1 : 0);

    public double HoverProgress => _hover?.Value ?? 0;

    public void Configure(DateOnly date, bool outside, bool disabled, bool today, bool selected, bool tabStop,
                          CultureInfo culture, TimeSpan? selectionDelay, CalendarDayDecoration? decoration = null)
    {
        var dateChanged = date != Date;
        var decorationChanged = !Equals(decoration, Decoration);
        // Only a change of what is drawn redraws the cell: a refresh of the month (selection, focus move) used to
        // redraw all 42 days.
        var changed = !_configured || dateChanged || outside != IsOutside || disabled != IsDisabled || today != IsToday ||
                      selected != IsSelected || decorationChanged;
        _configured = true;
        Date = date;
        IsOutside = outside;
        Decoration = decoration;
        if (disabled != IsDisabled)
        {
            IsDisabled = disabled;
            Cursor = disabled ? Cursor.Default : Hand;
        }
        IsToday = today;
        IsTabStop = tabStop;
        if (dateChanged)
        {
            AutomationProperties.SetName(this, date.ToString("D", culture));
            _selectedness?.Jump(selected ? 1 : 0);
            _hover?.Jump(0);
        }
        if (selected != IsSelected)
        {
            IsSelected = selected;
            if (selectionDelay is { } delay && !dateChanged && IsLoaded && ArcMotion.IsFull(this))
            {
                _selectedness ??= CreateValue(selected ? 0 : 1);
                _ = _selectedness.AnimateTo(selected ? 1 : 0,
                    MotionSpec.Tween(ArcMotionPresets.Fast, ArcEasings.Standard, delay));
            }
            else
            {
                _selectedness?.Jump(selected ? 1 : 0);
            }
        }
        var status = selected ? PickerLangResources.Get(PickerLangResourceKind.SelectedDay)
            : today ? PickerLangResources.Get(PickerLangResourceKind.TodayStatus) : string.Empty;
        var extra = decoration?.Description ?? decoration?.Subtext ?? decoration?.Badge;
        var help = string.IsNullOrEmpty(status) ? extra ?? string.Empty
            : string.IsNullOrEmpty(extra) ? status
            : $"{status}, {extra}";
        AutomationProperties.SetHelpText(this, help);
        if (changed)
        {
            InvalidateVisual();
        }
    }

    private MotionValue<double> CreateValue(double initial)
    {
        var value = new MotionValue<double>(this, initial, MotionVectors.Double);
        value.Changed += _ => InvalidateVisual();
        return value;
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        if (IsDisabled || e.Pointer.Type == PointerType.Touch)
        {
            return;
        }
        AnimateHover(1);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        AnimateHover(0);
        if (_pressed)
        {
            _pressed = false;
            AnimatePress(false);
        }
    }

    private void AnimateHover(double target)
    {
        _hover ??= CreateValue(0);
        var spec = ArcMotion.GetEffectiveLevel(this) == ArcMotionLevel.Off
            ? MotionSpec.Instant
            : MotionSpec.Tween(ArcMotionPresets.Fast, ArcEasings.Standard);
        _ = _hover.AnimateTo(target, spec);
        if (IsSelected)
        {
            _pane.InvalidateVisual();
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (IsDisabled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        _pressed = true;
        e.Handled = true;
        AnimatePress(true);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_pressed)
        {
            return;
        }
        _pressed = false;
        AnimatePress(false);
        if (new Rect(Bounds.Size).Contains(e.GetPosition(this)))
        {
            e.Handled = true;
            _pane.OnDayActivated(this);
        }
    }

    private void AnimatePress(bool pressed)
    {
        if (!ArcMotion.IsFull(this))
        {
            return;
        }
        _press ??= CreateValue(1);
        // Press: 100ms on the standard curve; release: Arc's CSS spring curve.
        _ = _press.AnimateTo(pressed ? 0.94 : 1, pressed
            ? MotionSpec.Tween(TimeSpan.FromMilliseconds(100), ArcEasings.Standard)
            : MotionSpec.Tween(TimeSpan.FromMilliseconds(580), ArcEasings.CssSpring));
        if (IsSelected)
        {
            _pane.SetDiscPressed(pressed);
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _pane.OnDayFocused(this);
        InvalidateVisual();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var palette = _pane.Palette;
        if (palette is null)
        {
            return;
        }
        var size = Bounds.Size;
        var center = new Point(size.Width / 2, size.Height / 2);
        var radius = Math.Min(size.Width, size.Height) / 2;
        var decoratedShape = Math.Abs(size.Height - size.Width) > 0.5 || Decoration is not null;
        var scale = _press?.Value ?? 1;
        using var transform = context.PushTransform(
            Matrix.CreateTranslation(-center.X, -center.Y) * Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(center.X, center.Y));
        var hover = HoverProgress;
        if (hover > 0.001 && !IsSelected)
        {
            using (context.PushOpacity(hover))
            {
                if (decoratedShape)
                {
                    var corner = palette.DecoratedCornerRadius;
                    context.DrawRectangle(palette.HoverFill, null, new Rect(size), corner, corner);
                }
                else
                {
                    context.DrawEllipse(palette.HoverFill, null, center, radius, radius);
                }
            }
        }
        var selectedness = Math.Clamp(Selectedness, 0, 1);
        var bold = IsSelected || IsToday;
        var opacity = IsDisabled ? (IsOutside ? 0.3 : 0.42) : IsOutside && !IsSelected ? 0.8 : 1;
        var rest = IsOutside || IsDisabled ? palette.MutedColor : palette.ForegroundColor;
        var color = Lerp(rest, palette.SelectedForegroundColor, selectedness);
        if (opacity < 0.999)
        {
            color = ArcColor.WithOpacity(color, opacity);
        }
        // The number color only changes while selection fades, so the brush is rebuilt per color, not per frame.
        var brush = PickerDrawing.Brush(ref _brush, color);
        EnsureText(palette, bold, brush);
        if (_text is null)
        {
            return;
        }
        var decoration = Decoration;
        var hasSubtext = decoration is { Subtext.Length: > 0 };
        var hasBadge = decoration is { Badge.Length: > 0 };
        if (hasSubtext && decoration is { } d)
        {
            var subRest = IsOutside || IsDisabled ? palette.MutedColor : palette.ResolveTone(d.SubtextTone);
            var subColor = Lerp(subRest, palette.SelectedForegroundColor, selectedness);
            if (opacity < 0.999)
            {
                subColor = ArcColor.WithOpacity(subColor, opacity);
            }
            var subBrush = PickerDrawing.Brush(ref _subtextBrush, subColor);
            EnsureSubtext(palette, d.Subtext!, subBrush);
            var subHeight = _subtextLayout?.Height ?? 0;
            const double lineGap = 1;
            var totalHeight = _text.Height + lineGap + subHeight;
            var topY = center.Y - totalHeight / 2;
            _text.Draw(context, new Point(center.X - _text.Width / 2, topY));
            if (_subtextLayout is not null)
            {
                _subtextLayout.Draw(context, new Point(center.X - _subtextLayout.Width / 2, topY + _text.Height + lineGap));
            }
            if (IsToday || d.HasDot)
            {
                var dotY = Math.Min(size.Height - 3, topY + totalHeight + 3);
                context.DrawEllipse(IsToday ? brush : subBrush, null, new Point(center.X, dotY), 1.8, 1.8);
            }
        }
        else
        {
            var origin = new Point(center.X - _text.Width / 2, center.Y - _text.Height / 2);
            _text.Draw(context, origin);
            if (IsToday || decoration is { HasDot: true })
            {
                // A 4px dot 4px under the number's line box, in the number's color.
                var lineBottom = center.Y + palette.FontSize / 2;
                var dotColor = Lerp(palette.AccentColor, palette.SelectedForegroundColor, selectedness);
                if (opacity < 0.999)
                {
                    dotColor = ArcColor.WithOpacity(dotColor, opacity);
                }
                var dotBrush = IsToday ? brush : PickerDrawing.Brush(ref _subtextBrush, dotColor);
                context.DrawEllipse(dotBrush, null, new Point(center.X, lineBottom + 4 + 2), 2, 2);
            }
        }

        if (hasBadge && decoration is { } bd)
        {
            var badgeRest = IsOutside || IsDisabled ? palette.MutedColor : palette.ResolveTone(bd.BadgeTone);
            var badgeColor = Lerp(badgeRest, palette.SelectedForegroundColor, selectedness);
            if (opacity < 0.999)
            {
                badgeColor = ArcColor.WithOpacity(badgeColor, opacity);
            }
            var badgeBrush = PickerDrawing.Brush(ref _badgeBrush, badgeColor);
            EnsureBadge(palette, bd.Badge!, badgeBrush);
            if (_badgeLayout is not null)
            {
                var bx = Math.Max(2, size.Width - _badgeLayout.Width - 3);
                _badgeLayout.Draw(context, new Point(bx, 2));
            }
        }
        if (IsFocused && Classes.Contains(":focus-visible") && palette.FocusRing is { } ring)
        {
            if (decoratedShape)
            {
                var corner = palette.DecoratedCornerRadius + 2;
                context.DrawRectangle(null, ring, new Rect(-2, -2, size.Width + 4, size.Height + 4), corner, corner);
            }
            else
            {
                context.DrawEllipse(null, ring, center, radius + 2, radius + 2);
            }
        }
    }

    private void EnsureText(CalendarPalette palette, bool bold, ImmutableSolidColorBrush brush)
    {
        if (_text is not null && _textDay == Date.Day && _textBold == bold && palette.Version == _textVersion && _textColor == brush.Color)
        {
            return;
        }
        _textDay = Date.Day;
        _textBold = bold;
        _textVersion = palette.Version;
        _textColor = brush.Color;
        var typeface = new Typeface(palette.FontFamily, FontStyle.Normal, bold ? palette.BoldWeight : palette.RegularWeight);
        _text?.Dispose();
        _text = new TextLayout(Date.Day.ToString(CultureInfo.InvariantCulture), typeface, palette.FontSize, brush);
    }

    private void EnsureSubtext(CalendarPalette palette, string text, ImmutableSolidColorBrush brush)
    {
        if (_subtextLayout is not null && _subtextValue == text && palette.Version == _subtextVersion && _subtextColor == brush.Color)
        {
            return;
        }
        _subtextValue = text;
        _subtextVersion = palette.Version;
        _subtextColor = brush.Color;
        var typeface = new Typeface(palette.FontFamily, FontStyle.Normal, palette.RegularWeight);
        _subtextLayout?.Dispose();
        _subtextLayout = new TextLayout(text, typeface, palette.SubtextFontSize, brush);
    }

    private void EnsureBadge(CalendarPalette palette, string text, ImmutableSolidColorBrush brush)
    {
        if (_badgeLayout is not null && _badgeValue == text && palette.Version == _badgeVersion && _badgeColor == brush.Color)
        {
            return;
        }
        _badgeValue = text;
        _badgeVersion = palette.Version;
        _badgeColor = brush.Color;
        var typeface = new Typeface(palette.FontFamily, FontStyle.Normal, palette.BoldWeight);
        _badgeLayout?.Dispose();
        _badgeLayout = new TextLayout(text, typeface, palette.BadgeFontSize, brush);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _text?.Dispose();
        _text = null;
        _subtextLayout?.Dispose();
        _subtextLayout = null;
        _badgeLayout?.Dispose();
        _badgeLayout = null;
    }

    private int _textVersion = -1;
    private ImmutableSolidColorBrush? _brush;

    private static Color Lerp(Color a, Color b, double t) => Color.FromArgb(
        (byte)Math.Round(a.A + (b.A - a.A) * t), (byte)Math.Round(a.R + (b.R - a.R) * t),
        (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));
}

/// <summary>Resolved colors and font for drawing day cells (shared by all panes of one calendar).</summary>
internal sealed class CalendarPalette
{
    public int Version { get; set; }
    public IBrush HoverFill { get; set; } = Brushes.Transparent;
    public Color ForegroundColor { get; set; }
    public Color MutedColor { get; set; }
    public Color SelectedForegroundColor { get; set; }
    public Color AccentColor { get; set; }
    public Color SuccessColor { get; set; }
    public Color WarningColor { get; set; }
    public Color DangerColor { get; set; }
    public IBrush SelectionFill { get; set; } = Brushes.Transparent;
    public IBrush SelectionHoverFill { get; set; } = Brushes.Transparent;
    public IPen? FocusRing { get; set; }
    public FontFamily FontFamily { get; set; } = FontFamily.Default;
    public double FontSize { get; set; } = 14;
    public double SubtextFontSize { get; set; } = 10;
    public double BadgeFontSize { get; set; } = 9;
    public double DecoratedCellHeight { get; set; } = 50;
    public double DecoratedCornerRadius { get; set; } = 10;
    public FontWeight RegularWeight { get; set; } = FontWeight.Normal;
    public FontWeight BoldWeight { get; set; } = FontWeight.Medium;

    public Color ResolveTone(CalendarDayTone tone) => tone switch
    {
        CalendarDayTone.Accent => AccentColor.A > 0 ? AccentColor : ForegroundColor,
        CalendarDayTone.Success => SuccessColor.A > 0 ? SuccessColor : ForegroundColor,
        CalendarDayTone.Warning => WarningColor.A > 0 ? WarningColor : ForegroundColor,
        CalendarDayTone.Danger => DangerColor.A > 0 ? DangerColor : ForegroundColor,
        _ => MutedColor.A > 0 ? MutedColor : ForegroundColor
    };
}
