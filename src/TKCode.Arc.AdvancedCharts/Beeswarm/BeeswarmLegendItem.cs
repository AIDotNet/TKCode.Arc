using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace TKCode.Arc;

/// <summary>
/// One interactive legend toggle of a <see cref="Beeswarm"/> chart: category swatch, name, and item count.
/// Acts as an accessible toggle button (<see cref="IToggleProvider"/>); hovering or focusing isolates its dots.
/// </summary>
internal sealed class BeeswarmLegendItem : Control, Avalonia.Rendering.ICustomHitTest
{
    private const double PadX = 8;
    private const double SwatchSize = 9;
    private const double SwatchGap = 6;
    private const double CountGap = 5;

    private readonly Beeswarm _owner;
    private TextLayout? _labelLayout;
    private TextLayout? _countLayout;
    private int _textVersion = -1;
    private string _label = string.Empty;
    private string _countText = string.Empty;
    private bool _hover;
    private LegendItemPeer? _peer;

    public BeeswarmLegendItem(Beeswarm owner)
    {
        _owner = owner;
        Focusable = true;
        FocusAdorner = null;
        Cursor = ChartsBMath.HandCursor;
    }

    /// <summary>Category key represented by this legend toggle.</summary>
    public string CategoryKey { get; private set; } = string.Empty;

    /// <summary>Index into the resolved category list.</summary>
    public int CategoryIndex { get; private set; } = -1;

    /// <summary>True when this category is currently visible (not hidden).</summary>
    public bool IsShown { get; private set; } = true;

    /// <summary>Display label of this category.</summary>
    public string Text => _label;

    bool Avalonia.Rendering.ICustomHitTest.HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

    public void Configure(int index, string key, string label, int count, bool isShown)
    {
        var countText = count.ToString(ChartsBMath.EnUs);
        var wasShown = IsShown;
        var changed = CategoryIndex != index || CategoryKey != key || _label != label || _countText != countText || IsShown != isShown;
        CategoryIndex = index;
        CategoryKey = key;
        _label = label;
        _countText = countText;
        IsShown = isShown;

        var stateText = isShown ? "shown" : "hidden";
        var itemWord = count == 1 ? "item" : "items";
        AutomationProperties.SetName(this, $"{label}, {count} {itemWord}, {stateText}");

        if (wasShown != isShown)
        {
            _peer?.NotifyToggleChanged(wasShown, isShown);
        }

        if (changed)
        {
            _textVersion = -1;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public void InvalidateInk()
    {
        _textVersion = -1;
        InvalidateMeasure();
        InvalidateVisual();
    }

    internal void Toggle()
    {
        if (!string.IsNullOrEmpty(CategoryKey) || CategoryIndex >= 0)
        {
            _owner.ToggleCategory(CategoryKey);
        }
    }

    private void EnsureText()
    {
        var palette = _owner.Palette;
        if (_labelLayout is not null && _countLayout is not null && _textVersion == palette.Version)
        {
            return;
        }
        DisposeText();
        var labelColor = IsShown ? palette.TextSecondary : palette.TextMuted;
        _labelLayout = new TextLayout(
            _label,
            palette.Body(IsShown ? FontWeight.Medium : FontWeight.Normal),
            palette.TypeXS,
            palette.Brush(labelColor),
            TextAlignment.Left,
            TextWrapping.NoWrap,
            null,
            textDecorations: null,
            FlowDirection.LeftToRight,
            double.PositiveInfinity,
            double.PositiveInfinity,
            double.NaN,
            0,
            1);
        _countLayout = new TextLayout(
            _countText,
            palette.Body(),
            palette.TypeXS,
            palette.Brush(palette.TextMuted),
            TextAlignment.Left,
            TextWrapping.NoWrap,
            null,
            textDecorations: null,
            FlowDirection.LeftToRight,
            double.PositiveInfinity,
            double.PositiveInfinity,
            double.NaN,
            0,
            1,
            AdvancedChartTypography.TabularNumbers);
        _textVersion = palette.Version;
    }

    private void DisposeText()
    {
        _labelLayout?.Dispose();
        _labelLayout = null;
        _countLayout?.Dispose();
        _countLayout = null;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        EnsureText();
        var labelWidth = _labelLayout?.WidthIncludingTrailingWhitespace ?? 0;
        var countWidth = _countLayout?.WidthIncludingTrailingWhitespace ?? 0;
        var textHeight = Math.Max(_labelLayout?.Height ?? 14, _countLayout?.Height ?? 14);
        var width = PadX * 2 + SwatchSize + SwatchGap + labelWidth + CountGap + countWidth;
        return new Size(Math.Ceiling(width), Math.Max(26, Math.Ceiling(textHeight + 10)));
    }

    public override void Render(DrawingContext context)
    {
        if (CategoryIndex < 0)
        {
            return;
        }
        EnsureText();
        var palette = _owner.Palette;
        var rect = new Rect(Bounds.Size);
        var y = rect.Height * 0.5;
        var isolated = _owner.IsCategoryIsolated(CategoryKey);

        if (_hover || isolated)
        {
            context.DrawRectangle(
                palette.Brush(ChartsBMath.Alpha(palette.Foreground, isolated ? 0.07 : 0.045)),
                null,
                new RoundedRect(rect, 8));
        }

        var hue = _owner.CategoryColor(CategoryIndex);
        var swatchCenter = new Point(PadX + SwatchSize * 0.5, y);
        var r = SwatchSize * 0.5;

        using (context.PushOpacity(IsShown ? 1.0 : 0.45))
        {
            if (IsShown)
            {
                context.DrawEllipse(palette.Brush(hue), null, swatchCenter, r, r);
            }
            else
            {
                context.DrawEllipse(null, palette.Pen(hue, 1.5), swatchCenter, r - 0.5, r - 0.5);
            }

            var labelX = PadX + SwatchSize + SwatchGap;
            if (_labelLayout is not null)
            {
                _labelLayout.Draw(context, new Point(labelX, y - _labelLayout.Height * 0.5));
                labelX += _labelLayout.WidthIncludingTrailingWhitespace + CountGap;
            }
            if (_countLayout is not null)
            {
                _countLayout.Draw(context, new Point(labelX, y - _countLayout.Height * 0.5));
            }
        }

        if (IsFocused && Classes.Contains(":focus-visible"))
        {
            context.DrawRectangle(null, palette.Pen(palette.FocusRing, 2), new RoundedRect(rect.Deflate(1), 8));
        }
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        if (e.Pointer.Type == PointerType.Touch)
        {
            return;
        }
        _hover = true;
        _owner.IsolateCategory(CategoryKey, true);
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hover = false;
        if (!IsFocused)
        {
            _owner.IsolateCategory(CategoryKey, false);
        }
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.Pointer.Type == PointerType.Mouse && !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        Toggle();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
        {
            return;
        }
        if (e.Key is Key.Enter or Key.Space)
        {
            Toggle();
            e.Handled = true;
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _owner.IsolateCategory(CategoryKey, true);
        InvalidateVisual();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        if (!_hover)
        {
            _owner.IsolateCategory(CategoryKey, false);
        }
        InvalidateVisual();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        DisposeText();
        _textVersion = -1;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => _peer = new LegendItemPeer(this);

    private sealed class LegendItemPeer(BeeswarmLegendItem owner) : ControlAutomationPeer(owner), IToggleProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

        protected override bool IsContentElementCore() => true;

        protected override bool IsControlElementCore() => true;

        public ToggleState ToggleState => owner.IsShown ? ToggleState.On : ToggleState.Off;

        public void Toggle() => owner.Toggle();

        public void NotifyToggleChanged(bool wasShown, bool isShown)
        {
            RaisePropertyChangedEvent(
                TogglePatternIdentifiers.ToggleStateProperty,
                wasShown ? ToggleState.On : ToggleState.Off,
                isShown ? ToggleState.On : ToggleState.Off);
        }
    }
}
