using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Avalonia.Rendering;

namespace TKCode.Arc;

/// <summary>
/// One focusable range thumb (role slider) of a <see cref="LensRange"/>. Drawn as a crisp vertical capsule that swells
/// smoothly with the dock lens and shows Arc's keyboard focus ring on <c>:focus-visible</c>. Placed solely by a
/// <see cref="MatrixTransform"/> so dragging never relayouts.
/// </summary>
internal sealed class LensRangeThumb : Control
{
    private readonly MatrixTransform _transform = new();
    private IBrush? _fill;
    private IBrush? _borderBrush;
    private IPen? _borderPen;
    private BoxShadows _shadow;
    private IBrush? _ringBrush;
    private IPen? _ringPen;
    private CornerRadius _pillRadius;
    private double _currentWidth = 7.0;
    private double _currentHeight = 28.0;
    private bool _showRing;

    static LensRangeThumb()
    {
        FocusableProperty.OverrideDefaultValue<LensRangeThumb>(true);
        IsHitTestVisibleProperty.OverrideDefaultValue<LensRangeThumb>(false);
        FocusAdornerProperty.OverrideDefaultValue<LensRangeThumb>(null);
        ClipToBoundsProperty.OverrideDefaultValue<LensRangeThumb>(false);
    }

    public LensRangeThumb(LensRange owner, int index)
    {
        Owner = owner;
        Index = index;
        RenderTransform = _transform;
        RenderTransformOrigin = new RelativePoint(0.0, 0.0, RelativeUnit.Absolute);
    }

    public LensRange Owner { get; }

    public int Index { get; }

    public IBrush? Fill
    {
        get => _fill;
        set
        {
            if (!ReferenceEquals(_fill, value))
            {
                _fill = value;
                InvalidateVisual();
            }
        }
    }

    public IBrush? BorderBrush
    {
        get => _borderBrush;
        set
        {
            if (!ReferenceEquals(_borderBrush, value))
            {
                _borderBrush = value;
                _borderPen = value is not null ? new ImmutablePen(value.ToImmutable(), 1.0) : null;
                InvalidateVisual();
            }
        }
    }

    public BoxShadows Shadow
    {
        get => _shadow;
        set
        {
            _shadow = value;
            InvalidateVisual();
        }
    }

    public IBrush? RingBrush
    {
        get => _ringBrush;
        set
        {
            if (!ReferenceEquals(_ringBrush, value))
            {
                _ringBrush = value;
                _ringPen = value is not null ? new ImmutablePen(value.ToImmutable(), 2.0) : null;
                InvalidateVisual();
            }
        }
    }

    public CornerRadius PillRadius
    {
        get => _pillRadius;
        set
        {
            if (_pillRadius != value)
            {
                _pillRadius = value;
                InvalidateVisual();
            }
        }
    }

    /// <summary>Forces the keyboard focus ring visible after arrow-key input even if focus started from a pointer press.</summary>
    public bool ShowRing
    {
        get => _showRing;
        set
        {
            if (_showRing != value)
            {
                _showRing = value;
                InvalidateVisual();
            }
        }
    }

    public void UpdateVisual(double x, double width, double height)
    {
        var matrix = Matrix.CreateTranslation(x, 0.0);
        if (_transform.Matrix != matrix)
        {
            _transform.Matrix = matrix;
        }
        if (Math.Abs(_currentWidth - width) > 0.01 || Math.Abs(_currentHeight - height) > 0.01)
        {
            _currentWidth = width;
            _currentHeight = height;
            InvalidateVisual();
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        Owner.OnThumbFocusChanged(Index, true);
        InvalidateVisual();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _showRing = false;
        Owner.OnThumbFocusChanged(Index, false);
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var w = Math.Max(2.0, _currentWidth);
        var h = Math.Max(4.0, _currentHeight);
        var left = (Bounds.Width - w) * 0.5;
        var top = Bounds.Height - h;
        var rect = new Rect(left, top, w, h);
        var r = Math.Min(_pillRadius.TopLeft, w * 0.5);
        context.DrawRectangle(_fill, _borderPen, new RoundedRect(rect, r), _shadow);

        if (IsFocused && (_showRing || Classes.Contains(":focus-visible")) && _ringPen is { } ringPen)
        {
            var ringRect = rect.Inflate(3.0);
            var ringR = r > 0.05 ? r + 3.0 : 0.0;
            context.DrawRectangle(null, ringPen, ringRect, ringR, ringR);
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new LensRangeThumbPeer(this);

    private sealed class LensRangeThumbPeer : ControlAutomationPeer, IRangeValueProvider
    {
        public LensRangeThumbPeer(LensRangeThumb owner)
            : base(owner)
        {
        }

        private LensRangeThumb Thumb => (LensRangeThumb)Owner;

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;

        protected override bool IsContentElementCore() => true;

        protected override bool IsControlElementCore() => true;

        public bool IsReadOnly => !Thumb.Owner.IsEffectivelyEnabled;

        public double Minimum => Thumb.Owner.LowOf(Thumb.Index);

        public double Maximum => Thumb.Owner.HighOf(Thumb.Index);

        public double Value => Thumb.Owner.ValueOf(Thumb.Index);

        public double SmallChange => Thumb.Owner.EffectiveStep;

        public double LargeChange => Thumb.Owner.EffectiveLargeStep;

        public void SetValue(double value) => Thumb.Owner.SetThumbValueFromAutomation(Thumb.Index, value);
    }
}

/// <summary>
/// A real focusable button for one magnetic preset label below a <see cref="LensRange"/> scale. Reachable by Tab,
/// activatable by click, Enter, or Space, and exposed to screen readers as a button named with its label and formatted value.
/// </summary>
internal sealed class LensRangePresetButton : Control, ICustomHitTest
{
    private const int RestSlot = 0;
    private const int ActiveSlot = 1;
    private const int HoverSlot = 2;
    private const int HeldSlot = 3;
    private const double PadX = 5.0;
    private const double PadY = 2.0;

    private static Cursor? s_handCursor;

    private readonly LensRange _owner;
    private readonly MatrixTransform _transform = new();
    private readonly TextLayout?[] _layouts = new TextLayout?[4];
    private readonly IBrush?[] _brushes = new IBrush?[4];
    private IBrush? _restForeground;
    private IBrush? _activeForeground;
    private IBrush? _hoverForeground;
    private IBrush? _heldForeground;
    private IBrush? _ringBrush;
    private IPen? _ringPen;
    private CornerRadius _ringRadius;
    private FontFamily _fontFamily = FontFamily.Default;
    private double _fontSize = 12.0;
    private double _pulseScale = 1.0;
    private bool _isHovered;
    private bool _isPressed;
    private bool _isHeld;
    private bool _isInRange;

    static LensRangePresetButton()
    {
        FocusableProperty.OverrideDefaultValue<LensRangePresetButton>(true);
        FocusAdornerProperty.OverrideDefaultValue<LensRangePresetButton>(null);
        ClipToBoundsProperty.OverrideDefaultValue<LensRangePresetButton>(false);
    }

    public LensRangePresetButton(LensRange owner, int resolvedIndex, string label, double value)
    {
        _owner = owner;
        ResolvedIndex = resolvedIndex;
        LabelText = label;
        PresetValue = value;
        Cursor = s_handCursor ??= new Cursor(StandardCursorType.Hand);
        RenderTransform = _transform;
        RenderTransformOrigin = RelativePoint.Center;
    }

    public int ResolvedIndex { get; }

    public string LabelText { get; }

    public double PresetValue { get; }

    public IBrush? RestForeground
    {
        get => _restForeground;
        set
        {
            if (!ReferenceEquals(_restForeground, value))
            {
                _restForeground = value;
                InvalidateSlot(RestSlot);
            }
        }
    }

    public IBrush? ActiveForeground
    {
        get => _activeForeground;
        set
        {
            if (!ReferenceEquals(_activeForeground, value))
            {
                _activeForeground = value;
                InvalidateSlot(ActiveSlot);
            }
        }
    }

    public IBrush? HoverForeground
    {
        get => _hoverForeground;
        set
        {
            if (!ReferenceEquals(_hoverForeground, value))
            {
                _hoverForeground = value;
                InvalidateSlot(HoverSlot);
            }
        }
    }

    public IBrush? HeldForeground
    {
        get => _heldForeground;
        set
        {
            if (!ReferenceEquals(_heldForeground, value))
            {
                _heldForeground = value;
                InvalidateSlot(HeldSlot);
            }
        }
    }

    public IBrush? RingBrush
    {
        get => _ringBrush;
        set
        {
            if (!ReferenceEquals(_ringBrush, value))
            {
                _ringBrush = value;
                _ringPen = value is not null ? new ImmutablePen(value.ToImmutable(), 2.0) : null;
                InvalidateVisual();
            }
        }
    }

    public CornerRadius RingRadius
    {
        get => _ringRadius;
        set
        {
            if (_ringRadius != value)
            {
                _ringRadius = value;
                InvalidateVisual();
            }
        }
    }

    public FontFamily LabelFontFamily
    {
        get => _fontFamily;
        set
        {
            if (!Equals(_fontFamily, value))
            {
                _fontFamily = value ?? FontFamily.Default;
                ReleaseCachedLayouts();
                InvalidateMeasure();
            }
        }
    }

    public void UpdateEnabledCursor(bool enabled)
    {
        Cursor = enabled ? s_handCursor ??= new Cursor(StandardCursorType.Hand) : null;
    }

    public double LabelFontSize
    {
        get => _fontSize;
        set
        {
            if (Math.Abs(_fontSize - value) > 0.001)
            {
                _fontSize = value;
                ReleaseCachedLayouts();
                InvalidateMeasure();
            }
        }
    }

    public void SetVisualState(bool held, bool inRange, double pulseScale)
    {
        var visualDirty = _isHeld != held || _isInRange != inRange;
        _isHeld = held;
        _isInRange = inRange;
        if (Math.Abs(_pulseScale - pulseScale) > 0.001)
        {
            _pulseScale = pulseScale;
            var matrix = Math.Abs(pulseScale - 1.0) <= 0.001 ? Matrix.Identity : Matrix.CreateScale(pulseScale, pulseScale);
            if (_transform.Matrix != matrix)
            {
                _transform.Matrix = matrix;
            }
        }
        if (visualDirty)
        {
            InvalidateVisual();
        }
    }

    public void ReleaseCachedLayouts()
    {
        for (var i = 0; i < _layouts.Length; i++)
        {
            _layouts[i]?.Dispose();
            _layouts[i] = null;
            _brushes[i] = null;
        }
    }

    private void InvalidateSlot(int slot)
    {
        _layouts[slot]?.Dispose();
        _layouts[slot] = null;
        _brushes[slot] = null;
        InvalidateVisual();
    }

    private TextLayout GetLayout(int slot, IBrush? brush)
    {
        var effective = brush ?? _restForeground;
        var layout = _layouts[slot];
        if (layout is null || !ReferenceEquals(_brushes[slot], effective))
        {
            layout?.Dispose();
            var weight = slot == HeldSlot ? FontWeight.Medium : FontWeight.Normal;
            layout = new TextLayout(LabelText, new Typeface(_fontFamily, FontStyle.Normal, weight), _fontSize, effective);
            _layouts[slot] = layout;
            _brushes[slot] = effective;
        }
        return layout;
    }

    private TextLayout MeasureLayout()
    {
        for (var i = 0; i < _layouts.Length; i++)
        {
            if (_layouts[i] is { } existing)
            {
                return existing;
            }
        }
        return GetLayout(RestSlot, _restForeground);
    }

    public bool HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

    protected override Size MeasureOverride(Size availableSize)
    {
        var layout = MeasureLayout();
        return new Size(Math.Ceiling(layout.WidthIncludingTrailingWhitespace + PadX * 2.0),
            Math.Ceiling(layout.Height + PadY * 2.0));
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(Brushes.Transparent, bounds);

        int slot;
        IBrush? brush;
        if (_isHeld)
        {
            slot = HeldSlot;
            brush = _heldForeground;
        }
        else if (_isHovered || IsFocused)
        {
            slot = HoverSlot;
            brush = _hoverForeground;
        }
        else if (_isInRange)
        {
            slot = ActiveSlot;
            brush = _activeForeground;
        }
        else
        {
            slot = RestSlot;
            brush = _restForeground;
        }

        var layout = GetLayout(slot, brush);
        var x = (bounds.Width - layout.WidthIncludingTrailingWhitespace) * 0.5;
        var y = (bounds.Height - layout.Height) * 0.5;
        layout.Draw(context, new Point(x, y));

        if (IsFocused && Classes.Contains(":focus-visible") && _ringPen is { } ringPen)
        {
            var ringRect = bounds.Inflate(1.0);
            var r = Math.Min(_ringRadius.TopLeft, ringRect.Height * 0.5);
            context.DrawRectangle(null, ringPen, ringRect, r, r);
        }
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        if (e.Pointer.Type != PointerType.Touch && IsEffectivelyEnabled)
        {
            _isHovered = true;
            InvalidateVisual();
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _isHovered = false;
        _isPressed = false;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!IsEffectivelyEnabled || !e.Pointer.IsPrimary || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        _isPressed = true;
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_isPressed)
        {
            return;
        }
        _isPressed = false;
        if (IsEffectivelyEnabled && new Rect(Bounds.Size).Contains(e.GetPosition(this)))
        {
            e.Handled = true;
            _owner.ActivatePreset(ResolvedIndex);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || !IsEffectivelyEnabled)
        {
            return;
        }
        if (e.Key == Key.Enter || e.Key == Key.Space)
        {
            e.Handled = true;
            _owner.ActivatePreset(ResolvedIndex);
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        InvalidateVisual();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        InvalidateVisual();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new LensRangePresetButtonPeer(this);

    private sealed class LensRangePresetButtonPeer : ControlAutomationPeer, IInvokeProvider
    {
        public LensRangePresetButtonPeer(LensRangePresetButton owner)
            : base(owner)
        {
        }

        private LensRangePresetButton Button => (LensRangePresetButton)Owner;

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

        protected override bool IsContentElementCore() => true;

        protected override bool IsControlElementCore() => true;

        public void Invoke() => Button._owner.ActivatePreset(Button.ResolvedIndex);
    }
}
