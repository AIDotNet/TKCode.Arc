using System.Globalization;
using TKCode.Arc.Motion;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;

namespace TKCode.Arc;

/// <summary>
/// 3×4 quick-pick grid for selecting a month or year inside <see cref="Calendar"/>.
/// Rendered directly using <see cref="Calendar.Palette"/> and token dimensions so it overlays the day body
/// without layout jitter.
/// </summary>
internal sealed class CalendarQuickPickView : Control
{
    private const int CellCount = 12;
    private const int Columns = 3;
    private const int Rows = 4;

    private static Cursor? s_hand;

    private readonly MotionValue<double>?[] _hovers = new MotionValue<double>?[CellCount];
    private readonly MotionValue<double>?[] _presses = new MotionValue<double>?[CellCount];
    private readonly TextLayout?[] _layouts = new TextLayout?[CellCount];
    private readonly string?[] _layoutTexts = new string?[CellCount];
    private readonly bool[] _layoutBolds = new bool[CellCount];
    private readonly Color[] _layoutColors = new Color[CellCount];
    private readonly int[] _layoutVersions = new int[CellCount];
    private readonly ImmutableSolidColorBrush?[] _textBrushes = new ImmutableSolidColorBrush?[CellCount];

    private int _hoverIndex = -1;
    private int _pressedIndex = -1;
    private int _focusedIndex;

    public CalendarQuickPickView()
    {
        Focusable = true;
        IsTabStop = true;
        Array.Fill(_layoutVersions, -1);
    }

    private static Cursor Hand => s_hand ??= new Cursor(StandardCursorType.Hand);

    internal Calendar? Owner { get; set; }

    internal void SyncFromOwner(CalendarViewMode mode)
    {
        SetHover(-1);
        if (_pressedIndex >= 0)
        {
            _presses[_pressedIndex]?.Jump(1);
            _pressedIndex = -1;
        }
        if (Owner is not null)
        {
            var preferred = FindPreferredFocusIndex(mode);
            if (preferred >= 0)
            {
                _focusedIndex = preferred;
            }
        }
        UpdateAccessibleFocus();
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) => default;

    public override void Render(DrawingContext context)
    {
        if (Owner is null || Owner.ViewMode == CalendarViewMode.Day)
        {
            return;
        }
        var size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }
        var palette = Owner.Palette;
        var gap = Owner.QuickPickGap;
        var corner = Owner.QuickPickCornerRadius;
        var mode = Owner.ViewMode;
        context.DrawRectangle(Brushes.Transparent, null, new Rect(size));

        for (var i = 0; i < CellCount; i++)
        {
            var rect = CellRect(i, size, gap);
            if (rect.Width <= 0 || rect.Height <= 0)
            {
                continue;
            }
            var info = GetCellInfo(i, mode);
            var center = rect.Center;
            var scale = _presses[i]?.Value ?? 1;
            using var transform = Math.Abs(scale - 1) > 0.0001
                ? context.PushTransform(
                    Matrix.CreateTranslation(-center.X, -center.Y) *
                    Matrix.CreateScale(scale, scale) *
                    Matrix.CreateTranslation(center.X, center.Y))
                : default;

            var hover = _hovers[i]?.Value ?? 0;
            if (info.IsSelected)
            {
                context.DrawRectangle(palette.SelectionFill, null, rect, corner, corner);
                if (hover > 0.001)
                {
                    using (context.PushOpacity(hover))
                    {
                        context.DrawRectangle(palette.SelectionHoverFill, null, rect, corner, corner);
                    }
                }
            }
            else if (hover > 0.001 && !info.IsDisabled)
            {
                using (context.PushOpacity(hover))
                {
                    context.DrawRectangle(palette.HoverFill, null, rect, corner, corner);
                }
            }

            if (!string.IsNullOrEmpty(info.Label))
            {
                var bold = info.IsSelected || info.IsToday;
                var opacity = info.IsDisabled
                    ? (info.IsOutside ? 0.3 : 0.42)
                    : (info.IsOutside && !info.IsSelected ? 0.8 : 1);
                var color = info.IsSelected
                    ? palette.SelectedForegroundColor
                    : (info.IsOutside || info.IsDisabled ? palette.MutedColor : palette.ForegroundColor);
                if (opacity < 0.999)
                {
                    color = ArcColor.WithOpacity(color, opacity);
                }
                var brush = PickerDrawing.Brush(ref _textBrushes[i], color);
                EnsureText(i, palette, info.Label, bold, brush);
                if (_layouts[i] is { } layout)
                {
                    layout.Draw(context, new Point(center.X - layout.Width / 2, center.Y - layout.Height / 2));
                }
                if (info.IsToday)
                {
                    var dotY = Math.Min(rect.Bottom - 4, center.Y + palette.FontSize / 2 + 6);
                    context.DrawEllipse(brush, null, new Point(center.X, dotY), 2, 2);
                }
            }

            if (IsFocused && i == _focusedIndex && Classes.Contains(":focus-visible") && palette.FocusRing is { } ring)
            {
                context.DrawRectangle(null, ring, rect.Inflate(2), corner + 2, corner + 2);
            }
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (e.Pointer.Type == PointerType.Touch)
        {
            return;
        }
        var hit = HitTest(e.GetPosition(this));
        if (hit >= 0 && IsCellDisabled(hit))
        {
            hit = -1;
        }
        SetHover(hit);
        Cursor = hit >= 0 ? Hand : Cursor.Default;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        SetHover(-1);
        Cursor = Cursor.Default;
        if (_pressedIndex >= 0)
        {
            var index = _pressedIndex;
            _pressedIndex = -1;
            AnimatePress(index, false);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        var hit = HitTest(e.GetPosition(this));
        if (hit < 0 || IsCellDisabled(hit))
        {
            return;
        }
        _pressedIndex = hit;
        _focusedIndex = hit;
        UpdateAccessibleFocus();
        e.Handled = true;
        AnimatePress(hit, true);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_pressedIndex >= 0)
        {
            var index = _pressedIndex;
            _pressedIndex = -1;
            AnimatePress(index, false);
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_pressedIndex < 0)
        {
            return;
        }
        var index = _pressedIndex;
        _pressedIndex = -1;
        AnimatePress(index, false);
        if (HitTest(e.GetPosition(this)) == index && !IsCellDisabled(index))
        {
            e.Handled = true;
            ActivateCell(index);
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        if (Owner is not null && IsCellDisabled(_focusedIndex))
        {
            var preferred = FindPreferredFocusIndex(Owner.ViewMode);
            if (preferred >= 0)
            {
                _focusedIndex = preferred;
            }
        }
        UpdateAccessibleFocus();
        InvalidateVisual();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || Owner is null || Owner.ViewMode == CalendarViewMode.Day)
        {
            return;
        }
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Owner.StepBackViewMode();
            return;
        }
        if (e.Key is Key.Enter or Key.Space)
        {
            e.Handled = true;
            if (!IsCellDisabled(_focusedIndex))
            {
                ActivateCell(_focusedIndex);
            }
            return;
        }
        if (e.Key is Key.PageUp or Key.PageDown)
        {
            e.Handled = true;
            if (Owner.StepQuickPickScope(e.Key == Key.PageUp ? -1 : 1))
            {
                ClampFocusedIndex();
                InvalidateVisual();
            }
            return;
        }

        var handled = e.Key switch
        {
            Key.Left => MoveFocus(-1),
            Key.Right => MoveFocus(1),
            Key.Up => MoveFocus(-Columns),
            Key.Down => MoveFocus(Columns),
            Key.Home => MoveToBoundary(fromEnd: false),
            Key.End => MoveToBoundary(fromEnd: true),
            _ => false
        };
        if (handled)
        {
            e.Handled = true;
            InvalidateVisual();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        for (var i = 0; i < CellCount; i++)
        {
            _hovers[i]?.Stop();
            _presses[i]?.Stop();
            _layouts[i]?.Dispose();
            _layouts[i] = null;
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new CalendarQuickPickAutomationPeer(this);

    private void UpdateAccessibleFocus()
    {
        if (Owner is null || Owner.ViewMode == CalendarViewMode.Day)
        {
            return;
        }
        var info = GetCellInfo(_focusedIndex, Owner.ViewMode);
        AutomationProperties.SetName(this, info.Label);
    }

    private sealed class CalendarQuickPickAutomationPeer : ControlAutomationPeer
    {
        public CalendarQuickPickAutomationPeer(CalendarQuickPickView owner) : base(owner)
        {
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.List;
    }

    private bool MoveFocus(int delta)
    {
        if (Owner is null)
        {
            return false;
        }
        var step = Math.Sign(delta);
        var next = _focusedIndex + delta;
        while (next >= 0 && next < CellCount)
        {
            if (!IsCellDisabled(next))
            {
                _focusedIndex = next;
                UpdateAccessibleFocus();
                return true;
            }
            next += step;
        }
        var isYear = Owner.ViewMode == CalendarViewMode.Year;
        var targetYear = isYear ? Owner.DecadeStart - 1 + _focusedIndex + delta : 0;
        if (Owner.StepQuickPickScope(step))
        {
            var wrapped = isYear
                ? targetYear - (Owner.DecadeStart - 1)
                : (next < 0 ? next + CellCount : next - CellCount);
            wrapped = Math.Clamp(wrapped, 0, CellCount - 1);
            var candidate = FindNearestEnabled(wrapped, step);
            if (candidate < 0)
            {
                candidate = FindNearestEnabled(wrapped, -step);
            }
            if (candidate >= 0)
            {
                _focusedIndex = candidate;
                UpdateAccessibleFocus();
            }
            return true;
        }
        return true;
    }

    private bool MoveToBoundary(bool fromEnd)
    {
        var start = fromEnd ? CellCount - 1 : 0;
        var step = fromEnd ? -1 : 1;
        var candidate = FindNearestEnabled(start, step);
        if (candidate >= 0)
        {
            _focusedIndex = candidate;
            UpdateAccessibleFocus();
        }
        return true;
    }

    private void ClampFocusedIndex()
    {
        if (!IsCellDisabled(_focusedIndex))
        {
            UpdateAccessibleFocus();
            return;
        }
        var candidate = FindNearestEnabled(_focusedIndex, 1);
        if (candidate < 0)
        {
            candidate = FindNearestEnabled(_focusedIndex, -1);
        }
        if (candidate >= 0)
        {
            _focusedIndex = candidate;
        }
        UpdateAccessibleFocus();
    }

    private int FindNearestEnabled(int start, int step)
    {
        for (var i = start; i >= 0 && i < CellCount; i += step)
        {
            if (!IsCellDisabled(i))
            {
                return i;
            }
        }
        return -1;
    }

    private int FindPreferredFocusIndex(CalendarViewMode mode)
    {
        if (Owner is null)
        {
            return -1;
        }
        for (var i = 0; i < CellCount; i++)
        {
            var info = GetCellInfo(i, mode);
            if (info.IsSelected && !info.IsDisabled)
            {
                return i;
            }
        }
        return FindNearestEnabled(mode == CalendarViewMode.Year ? 1 : 0, 1);
    }

    private bool IsCellDisabled(int index)
    {
        if (Owner is null || index < 0 || index >= CellCount)
        {
            return true;
        }
        return GetCellInfo(index, Owner.ViewMode).IsDisabled;
    }

    private void ActivateCell(int index)
    {
        if (Owner is null)
        {
            return;
        }
        if (Owner.ViewMode == CalendarViewMode.Month)
        {
            Owner.CommitMonthPick(index + 1);
        }
        else if (Owner.ViewMode == CalendarViewMode.Year)
        {
            var year = Owner.DecadeStart - 1 + index;
            if (year >= 1 && year <= 9999)
            {
                Owner.CommitYearPick(year);
            }
        }
    }

    private CellInfo GetCellInfo(int index, CalendarViewMode mode)
    {
        var owner = Owner!;
        var active = owner.ActiveMonth;
        if (mode == CalendarViewMode.Month)
        {
            var month = index + 1;
            var year = active.Year;
            var names = owner.EffectiveCulture.DateTimeFormat.AbbreviatedMonthNames;
            var label = index < names.Length && !string.IsNullOrEmpty(names[index])
                ? names[index]
                : month.ToString(CultureInfo.InvariantCulture);
            var firstDay = new DateOnly(year, month, 1);
            var lastDay = new DateOnly(year, month, DateTime.DaysInMonth(year, month));
            var disabled = (owner.MinDate is { } min && lastDay < min) || (owner.MaxDate is { } max && firstDay > max);
            var isSelected = active.Year == year && active.Month == month;
            var isToday = owner.Today.Year == year && owner.Today.Month == month;
            return new CellInfo(label, IsOutside: false, disabled, isToday, isSelected);
        }
        else
        {
            var year = owner.DecadeStart - 1 + index;
            var isOutside = index == 0 || index == CellCount - 1;
            if (year < 1 || year > 9999)
            {
                return new CellInfo(string.Empty, isOutside, IsDisabled: true, IsToday: false, IsSelected: false);
            }
            var label = year.ToString(CultureInfo.InvariantCulture);
            var jan1 = new DateOnly(year, 1, 1);
            var dec31 = new DateOnly(year, 12, 31);
            var disabled = (owner.MinDate is { } min && dec31 < min) || (owner.MaxDate is { } max && jan1 > max);
            var isSelected = active.Year == year;
            var isToday = owner.Today.Year == year;
            return new CellInfo(label, isOutside, disabled, isToday, isSelected);
        }
    }

    private int HitTest(Point point)
    {
        if (Owner is null)
        {
            return -1;
        }
        var size = Bounds.Size;
        var gap = Owner.QuickPickGap;
        for (var i = 0; i < CellCount; i++)
        {
            if (CellRect(i, size, gap).Contains(point))
            {
                return i;
            }
        }
        return -1;
    }

    private static Rect CellRect(int index, Size size, double gap)
    {
        var col = index % Columns;
        var row = index / Columns;
        var cellW = Math.Max(0, (size.Width - gap * (Columns - 1)) / Columns);
        var cellH = Math.Max(0, (size.Height - gap * (Rows - 1)) / Rows);
        return new Rect(col * (cellW + gap), row * (cellH + gap), cellW, cellH);
    }

    private void SetHover(int index)
    {
        if (_hoverIndex == index)
        {
            return;
        }
        var previous = _hoverIndex;
        _hoverIndex = index;
        if (previous >= 0)
        {
            AnimateHover(previous, 0);
        }
        if (index >= 0)
        {
            AnimateHover(index, 1);
        }
    }

    private void AnimateHover(int index, double target)
    {
        // Code-driven motion: cells are pure-drawn inside Render, so ControlTheme transitions cannot target individual cells.
        var value = _hovers[index] ??= CreateValue(0);
        var spec = ArcMotion.GetEffectiveLevel(this) == ArcMotionLevel.Off
            ? MotionSpec.Instant
            : MotionSpec.Tween(ArcMotionPresets.Fast, ArcEasings.Standard);
        value.Start(target, spec);
    }

    private void AnimatePress(int index, bool pressed)
    {
        if (!ArcMotion.IsFull(this))
        {
            return;
        }
        // Code-driven motion: per-cell press scale is drawn directly in Render.
        var value = _presses[index] ??= CreateValue(1);
        value.Start(pressed ? 0.94 : 1, pressed
            ? MotionSpec.Tween(TimeSpan.FromMilliseconds(100), ArcEasings.Standard)
            : MotionSpec.Tween(TimeSpan.FromMilliseconds(580), ArcEasings.CssSpring));
    }

    private MotionValue<double> CreateValue(double initial)
    {
        var value = new MotionValue<double>(this, initial, MotionVectors.Double);
        value.Changed += _ => InvalidateVisual();
        return value;
    }

    private void EnsureText(int index, CalendarPalette palette, string text, bool bold, ImmutableSolidColorBrush brush)
    {
        if (_layouts[index] is not null &&
            _layoutTexts[index] == text &&
            _layoutBolds[index] == bold &&
            _layoutVersions[index] == palette.Version &&
            _layoutColors[index] == brush.Color)
        {
            return;
        }
        _layoutTexts[index] = text;
        _layoutBolds[index] = bold;
        _layoutVersions[index] = palette.Version;
        _layoutColors[index] = brush.Color;
        var typeface = new Typeface(palette.FontFamily, FontStyle.Normal, bold ? palette.BoldWeight : palette.RegularWeight);
        _layouts[index]?.Dispose();
        _layouts[index] = new TextLayout(text, typeface, palette.FontSize, brush);
    }

    private readonly record struct CellInfo(string Label, bool IsOutside, bool IsDisabled, bool IsToday, bool IsSelected);
}
