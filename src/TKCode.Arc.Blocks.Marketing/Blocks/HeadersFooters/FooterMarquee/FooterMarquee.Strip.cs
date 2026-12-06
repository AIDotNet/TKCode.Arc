using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Metadata;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using TKCode.Arc.Gestures;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

/// <summary>
/// Oversized edge-to-edge editorial wordmark marquee for <see cref="FooterMarquee"/>. Driven by a single
/// <see cref="LiveLoop"/>, it seamlessly wraps cached <see cref="TextLayout"/> copies and rotating 4-point star
/// separators (or custom <see cref="SeparatorText"/>) across any viewport width with zero per-frame allocations.
/// Vertical page scroll accelerates and leans the strip through Core springs, pointer drag scrubs 1:1 with realistic
/// momentum fling via <see cref="DragTracker"/> and <see cref="VelocityTracker"/>, and fine-pointer hover smoothly
/// slows cruise velocity to a gentle crawl. Below full motion it displays one centered, upright wordmark fitted to the
/// width with the loop stopped.
/// </summary>
/// <remarks>
/// Code-driven motion is required because continuous velocity integration, spring-smoothed scroll velocity coupling,
/// drag momentum decay and dynamic skew cannot be expressed as declarative ControlTheme transitions.
/// </remarks>
[PseudoClasses(DraggingPseudoClass, HoveredPseudoClass, StaticPseudoClass)]
internal sealed class FooterMarqueeStrip : Control
{
    public const string DraggingPseudoClass = ":dragging";
    public const string HoveredPseudoClass = ":hovered";
    public const string StaticPseudoClass = ":static";

    private const double MaxSubStep = 1.0 / 60.0;
    private const double MaxLiveFrameStep = 0.05;
    private const double HoverEnterTau = 0.16;
    private const double HoverExitTau = 0.22;
    private const double ScrollTargetDecayTau = 0.14;
    private const double FlingDecayTau = 0.55;
    private const double DragVelocityDecayTau = 0.08;
    private const double ScrollImpulseGain = 6.0;
    private const double MaxScrollVelocity = 2600.0;
    private const double MaxFlingVelocity = 3600.0;
    private const double SkewPerPixelPerSecond = 0.012;
    private const double StarRotationPerPixel = 0.008;
    private const double MinDisplayFontSize = 56.0;
    private const double MinStaticFontSize = 36.0;
    private const double MaxDisplayFontSize = 210.0;
    private const double StaticHorizontalInset = 48.0;

    // Critically/near-critically damped springs from Core's closed-form SpringSolver.
    private static readonly SpringSpec s_scrollSpring = SpringSpec.FromPhysical(180, 26);
    private static readonly SpringSpec s_skewSpring = SpringSpec.FromPhysical(220, 26);

    private static StreamGeometry? s_starGeometry;
    private static Cursor? s_grabCursor;
    private static Cursor? s_grabbingCursor;

    public static readonly StyledProperty<string> WordmarkProperty =
        AvaloniaProperty.Register<FooterMarqueeStrip, string>(nameof(Wordmark), FooterMarqueeDefaults.Wordmark);

    public static readonly StyledProperty<string?> SeparatorTextProperty =
        AvaloniaProperty.Register<FooterMarqueeStrip, string?>(nameof(SeparatorText), FooterMarqueeDefaults.SeparatorText);

    public static readonly StyledProperty<double> BaseSpeedProperty =
        AvaloniaProperty.Register<FooterMarqueeStrip, double>(nameof(BaseSpeed), 68.0);

    public static readonly StyledProperty<double> HoverSpeedFactorProperty =
        AvaloniaProperty.Register<FooterMarqueeStrip, double>(nameof(HoverSpeedFactor), 0.18);

    public static readonly StyledProperty<double> MaxSkewDegreesProperty =
        AvaloniaProperty.Register<FooterMarqueeStrip, double>(nameof(MaxSkewDegrees), 12.0);

    public static readonly StyledProperty<double> ScrollBoostProperty =
        AvaloniaProperty.Register<FooterMarqueeStrip, double>(nameof(ScrollBoost), 1.8);

    public static readonly StyledProperty<bool> IsDraggableProperty =
        AvaloniaProperty.Register<FooterMarqueeStrip, bool>(nameof(IsDraggable), true);

    public static readonly StyledProperty<bool> IsPausedProperty =
        AvaloniaProperty.Register<FooterMarqueeStrip, bool>(nameof(IsPaused));

    public static readonly StyledProperty<FontFamily> FontFamilyProperty =
        TextElement.FontFamilyProperty.AddOwner<FooterMarqueeStrip>();

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<FooterMarqueeStrip>();

    public static readonly StyledProperty<IBrush?> SeparatorBrushProperty =
        AvaloniaProperty.Register<FooterMarqueeStrip, IBrush?>(nameof(SeparatorBrush));

    private readonly SkewTransform _skewTransform = new();
    private readonly LiveLoop _loop;
    private readonly DragTracker _drag;

    private TextLayout? _wordLayout;
    private TextLayout? _separatorLayout;
    private double _builtWidth = -1;
    private double _builtFontSize = 96;
    private double _wordWidth;
    private double _wordHeight;
    private double _separatorGap;
    private double _starSize;
    private double _unitWidth;
    private bool _useStarSeparator;
    private bool _layoutDirty = true;

    private double _position;
    private double _travel;
    private double _cruiseDirection = -1.0;
    private double _hoverFactor = 1.0;
    private double _scrollTargetVelocity;
    private double _scrollVelocity;
    private double _scrollAccel;
    private double _flingVelocity;
    private double _dragVelocity;
    private double _currentVelocity;
    private double _skewDegrees;
    private double _skewVelocity;
    private double _starAngleRadians;

    private bool _isStatic = true;
    private bool _isHovered;
    private bool _isDragging;

    static FooterMarqueeStrip()
    {
        FocusableProperty.OverrideDefaultValue<FooterMarqueeStrip>(false);
        ClipToBoundsProperty.OverrideDefaultValue<FooterMarqueeStrip>(false);
        AffectsMeasure<FooterMarqueeStrip>(WordmarkProperty, SeparatorTextProperty, FontFamilyProperty);
        AffectsRender<FooterMarqueeStrip>(ForegroundProperty, SeparatorBrushProperty, MaxSkewDegreesProperty);
    }

    public FooterMarqueeStrip()
    {
        // Decorative display band: screen readers read the brand heading above instead.
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        RenderTransform = _skewTransform;
        RenderTransformOrigin = RelativePoint.Center;

        _loop = new LiveLoop(this, OnLoopStep);
        _drag = new DragTracker(this, new DragOptions
        {
            Axis = DragAxis.Horizontal,
            RejectCrossAxis = true,
            Threshold = 4,
            CapturePointer = true
        });
        _drag.Started += OnDragStarted;
        _drag.Moved += OnDragMoved;
        _drag.Completed += OnDragCompleted;
        _drag.Cancelled += OnDragCancelled;
    }

    /// <summary>Unit-radius 4-point concave editorial star centered at the origin.</summary>
    internal static StreamGeometry StarGeometry => s_starGeometry ??= CreateStarGeometry();

    public string Wordmark
    {
        get => GetValue(WordmarkProperty);
        set => SetValue(WordmarkProperty, value);
    }

    public string? SeparatorText
    {
        get => GetValue(SeparatorTextProperty);
        set => SetValue(SeparatorTextProperty, value);
    }

    public double BaseSpeed
    {
        get => GetValue(BaseSpeedProperty);
        set => SetValue(BaseSpeedProperty, value);
    }

    public double HoverSpeedFactor
    {
        get => GetValue(HoverSpeedFactorProperty);
        set => SetValue(HoverSpeedFactorProperty, value);
    }

    public double MaxSkewDegrees
    {
        get => GetValue(MaxSkewDegreesProperty);
        set => SetValue(MaxSkewDegreesProperty, value);
    }

    public double ScrollBoost
    {
        get => GetValue(ScrollBoostProperty);
        set => SetValue(ScrollBoostProperty, value);
    }

    public bool IsDraggable
    {
        get => GetValue(IsDraggableProperty);
        set => SetValue(IsDraggableProperty, value);
    }

    public bool IsPaused
    {
        get => GetValue(IsPausedProperty);
        set => SetValue(IsPausedProperty, value);
    }

    public FontFamily FontFamily
    {
        get => GetValue(FontFamilyProperty);
        set => SetValue(FontFamilyProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public IBrush? SeparatorBrush
    {
        get => GetValue(SeparatorBrushProperty);
        set => SetValue(SeparatorBrushProperty, value);
    }

    /// <summary>Wrapped horizontal phase offset in pixels within <c>[0, UnitWidth)</c>.</summary>
    internal double Offset => _unitWidth > 0 ? Wrap(_position, _unitWidth) : _position;

    /// <summary>Unwrapped continuous signed distance travelled in pixels.</summary>
    internal double Travel => _travel;

    /// <summary>Width of one repeating wordmark + separator pitch in pixels.</summary>
    internal double UnitWidth => _unitWidth;

    /// <summary>Number of copies covering the viewport width (1 in static mode, at least 3 in motion mode).</summary>
    internal int CopyCount { get; private set; } = 1;

    /// <summary>Current signed instantaneous horizontal velocity in px/s.</summary>
    internal double CurrentVelocity => _currentVelocity;

    /// <summary>Current horizontal skew angle in degrees applied to <see cref="SkewTransform.AngleX"/>.</summary>
    internal double CurrentSkewDegrees => _skewDegrees;

    /// <summary>Current cruise direction: <c>-1</c> drifting left (default / scroll down), <c>+1</c> drifting right (scroll up).</summary>
    internal double CruiseDirection => _cruiseDirection;

    /// <summary>Current hover slowdown multiplier (approaches <see cref="HoverSpeedFactor"/> on hover, <c>1</c> at rest).</summary>
    internal double HoverFactor => _hoverFactor;

    /// <summary>Current rotation angle of the 4-point star separators in radians.</summary>
    internal double StarAngleRadians => _starAngleRadians;

    /// <summary>True when the rotating geometric star separator is active (default <c>"✦"</c>).</summary>
    internal bool UsesStarSeparator => _useStarSeparator;

    /// <summary>True when a cached custom <see cref="SeparatorText"/> <see cref="TextLayout"/> is active.</summary>
    internal bool HasSeparatorLayout => _separatorLayout is not null;

    /// <summary>Current responsive font size in px computed for the viewport width.</summary>
    internal double DisplayFontSize => _builtFontSize;

    /// <summary>True when reduced or off motion is active: single centered wordmark with no loop or skew.</summary>
    internal bool IsStatic => _isStatic;

    /// <summary>True while a fine pointer hovers over the strip.</summary>
    internal bool IsHovered => _isHovered;

    /// <summary>True while the pointer is actively dragging the strip.</summary>
    internal bool IsDragging => _isDragging;

    /// <summary>The live animation loop, exposed for deterministic stepping in tests.</summary>
    internal LiveLoop Loop => _loop;

    protected override AutomationPeer OnCreateAutomationPeer() => new NoneAutomationPeer(this);

    /// <summary>
    /// Feeds a vertical page scroll delta (positive = scrolling down, negative = scrolling up) into the spring-coupled
    /// scroll velocity accumulator, accelerating and leaning the wordmark in the scroll direction.
    /// </summary>
    internal void OnScrollDelta(double deltaY)
    {
        if (_isStatic || !double.IsFinite(deltaY) || Math.Abs(deltaY) < 0.01)
        {
            return;
        }
        var boost = double.IsFinite(ScrollBoost) ? Math.Max(0, ScrollBoost) : 0;
        if (boost <= 0)
        {
            return;
        }
        _cruiseDirection = deltaY > 0 ? -1.0 : 1.0;
        var impulse = -deltaY * boost * ScrollImpulseGain;
        _scrollTargetVelocity = Math.Clamp(_scrollTargetVelocity + impulse, -MaxScrollVelocity, MaxScrollVelocity);
        EnsureLoopRunning();
    }

    /// <summary>Imparts a horizontal momentum fling velocity in px/s (positive = right, negative = left).</summary>
    internal void ApplyFling(double velocityX)
    {
        if (_isStatic || !double.IsFinite(velocityX) || Math.Abs(velocityX) < 0.5)
        {
            return;
        }
        _flingVelocity = Math.Clamp(velocityX, -MaxFlingVelocity, MaxFlingVelocity);
        EnsureLoopRunning();
    }

    /// <summary>Re-evaluates the effective motion level and switches cleanly between kinetic and static rendering.</summary>
    internal void RefreshLevel()
    {
        var isStatic = !ArcMotion.IsFull(this);
        if (isStatic != _isStatic)
        {
            _isStatic = isStatic;
            _layoutDirty = true;
            PseudoClasses.Set(StaticPseudoClass, isStatic);
            if (isStatic)
            {
                ResetMotionState();
                _drag.Cancel();
                _drag.IsEnabled = false;
                _loop.Stop();
            }
            else
            {
                _drag.IsEnabled = IsDraggable;
                SyncLoopState();
            }
            UpdateCursor();
            InvalidateMeasure();
            InvalidateVisual();
            return;
        }

        if (_isStatic)
        {
            PseudoClasses.Set(StaticPseudoClass, true);
            _drag.IsEnabled = false;
            _loop.Stop();
        }
        else
        {
            PseudoClasses.Set(StaticPseudoClass, false);
            _drag.IsEnabled = IsDraggable;
            SyncLoopState();
        }
        UpdateCursor();
    }

    /// <summary>
    /// Advances marquee physics by <paramref name="seconds"/> using fixed substeps (max 1/60 s) so both real frames
    /// and deterministic test calls behave identically. Returns true while the loop should keep ticking.
    /// </summary>
    internal bool Step(double seconds)
    {
        if (_isStatic || !double.IsFinite(seconds) || seconds <= 0)
        {
            return false;
        }

        var prevPosition = _position;
        var prevSkew = _skewDegrees;
        var prevStar = _starAngleRadians;

        var remaining = seconds;
        while (remaining > 0)
        {
            var dt = Math.Min(remaining, MaxSubStep);
            remaining -= dt;
            StepSingle(dt);
        }

        if (_skewTransform.AngleX != _skewDegrees)
        {
            _skewTransform.AngleX = _skewDegrees;
        }

        if (Math.Abs(_position - prevPosition) > 1e-4
            || Math.Abs(_skewDegrees - prevSkew) > 1e-4
            || Math.Abs(_starAngleRadians - prevStar) > 1e-4)
        {
            InvalidateVisual();
        }

        return ShouldKeepLoopRunning();
    }

    private bool OnLoopStep(double dt) => Step(Math.Clamp(dt, 0, MaxLiveFrameStep));

    private void StepSingle(double dt)
    {
        var baseSpeed = double.IsFinite(BaseSpeed) ? Math.Max(0, BaseSpeed) : 0;
        var hoverMin = double.IsFinite(HoverSpeedFactor) ? Math.Clamp(HoverSpeedFactor, 0, 1) : 0.18;
        var targetHover = _isHovered ? hoverMin : 1.0;
        var hoverTau = _isHovered ? HoverEnterTau : HoverExitTau;
        _hoverFactor += (targetHover - _hoverFactor) * (1.0 - Math.Exp(-dt / hoverTau));
        if (Math.Abs(_hoverFactor - targetHover) < 0.0005)
        {
            _hoverFactor = targetHover;
        }

        // Scroll burst decays rapidly while Core's SpringSolver smoothly tracks it.
        if (_scrollTargetVelocity != 0)
        {
            _scrollTargetVelocity *= Math.Exp(-dt / ScrollTargetDecayTau);
            if (Math.Abs(_scrollTargetVelocity) < 0.25)
            {
                _scrollTargetVelocity = 0;
            }
        }
        if (_scrollTargetVelocity != 0 || _scrollVelocity != 0 || _scrollAccel != 0)
        {
            var (scrollDx, scrollDv) = SpringSolver.Evaluate(
                s_scrollSpring,
                _scrollVelocity - _scrollTargetVelocity,
                _scrollAccel,
                dt);
            _scrollVelocity = _scrollTargetVelocity + scrollDx;
            _scrollAccel = scrollDv;
            if (_scrollTargetVelocity == 0 && Math.Abs(_scrollVelocity) < 0.25 && Math.Abs(_scrollAccel) < 1.0)
            {
                _scrollVelocity = 0;
                _scrollAccel = 0;
            }
        }

        if (!_isDragging && _flingVelocity != 0)
        {
            _flingVelocity *= Math.Exp(-dt / FlingDecayTau);
            if (Math.Abs(_flingVelocity) < 0.5)
            {
                _flingVelocity = 0;
            }
        }

        double dynamicSpeed;
        if (_isDragging)
        {
            if (_dragVelocity != 0)
            {
                _dragVelocity *= Math.Exp(-dt / DragVelocityDecayTau);
                if (Math.Abs(_dragVelocity) < 0.5)
                {
                    _dragVelocity = 0;
                }
            }
            _currentVelocity = _dragVelocity;
            dynamicSpeed = _dragVelocity;
        }
        else
        {
            var cruise = IsPaused ? 0.0 : _cruiseDirection * baseSpeed * _hoverFactor;
            _currentVelocity = cruise + _scrollVelocity + _flingVelocity;
            dynamicSpeed = _scrollVelocity + _flingVelocity;

            var deltaX = _currentVelocity * dt;
            if (deltaX != 0)
            {
                _position += deltaX;
                _travel += deltaX;
                if (_unitWidth > 0)
                {
                    _position = Wrap(_position, _unitWidth);
                }
                _starAngleRadians = _travel * StarRotationPerPixel;
            }
        }

        var maxSkew = double.IsFinite(MaxSkewDegrees) ? Math.Clamp(MaxSkewDegrees, 0, 45) : 0;
        var targetSkew = maxSkew > 0
            ? Math.Clamp(dynamicSpeed * SkewPerPixelPerSecond, -maxSkew, maxSkew)
            : 0.0;
        if (maxSkew <= 0)
        {
            _skewDegrees = 0;
            _skewVelocity = 0;
        }
        else if (targetSkew != 0 || _skewDegrees != 0 || _skewVelocity != 0)
        {
            var (skewDx, skewDv) = SpringSolver.Evaluate(
                s_skewSpring,
                _skewDegrees - targetSkew,
                _skewVelocity,
                dt);
            _skewDegrees = Math.Clamp(targetSkew + skewDx, -maxSkew, maxSkew);
            _skewVelocity = skewDv;
            if (Math.Abs(targetSkew) < 0.01 && Math.Abs(_skewDegrees) < 0.01 && Math.Abs(_skewVelocity) < 0.05)
            {
                _skewDegrees = 0;
                _skewVelocity = 0;
            }
        }
    }

    private bool ShouldKeepLoopRunning()
    {
        if (_isStatic)
        {
            return false;
        }
        if (!IsPaused || _isDragging)
        {
            return true;
        }
        return _scrollTargetVelocity != 0
               || _scrollVelocity != 0
               || _scrollAccel != 0
               || _flingVelocity != 0
               || _skewDegrees != 0
               || _skewVelocity != 0;
    }

    private void SyncLoopState()
    {
        if (ShouldKeepLoopRunning())
        {
            _loop.Start();
        }
        else
        {
            _loop.Stop();
        }
    }

    private void EnsureLoopRunning()
    {
        if (!_isStatic)
        {
            _loop.Start();
        }
    }

    private void ResetMotionState()
    {
        _position = 0;
        _travel = 0;
        _hoverFactor = 1.0;
        _scrollTargetVelocity = 0;
        _scrollVelocity = 0;
        _scrollAccel = 0;
        _flingVelocity = 0;
        _dragVelocity = 0;
        _currentVelocity = 0;
        _skewDegrees = 0;
        _skewVelocity = 0;
        _starAngleRadians = 0;
        _skewTransform.AngleX = 0;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        RefreshLevel();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _drag.Cancel();
        _isDragging = false;
        _isHovered = false;
        PseudoClasses.Set(DraggingPseudoClass, false);
        PseudoClasses.Set(HoveredPseudoClass, false);
        _loop.Stop();
        DisposeLayouts();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        var property = change.Property;
        if (property == WordmarkProperty || property == SeparatorTextProperty || property == FontFamilyProperty)
        {
            _layoutDirty = true;
        }
        else if (property == ForegroundProperty || property == SeparatorBrushProperty)
        {
            _layoutDirty = true;
            InvalidateVisual();
        }
        else if (property == IsDraggableProperty)
        {
            var canDrag = IsDraggable && !_isStatic;
            _drag.IsEnabled = canDrag;
            if (!canDrag)
            {
                _drag.Cancel();
            }
            UpdateCursor();
        }
        else if (property == IsPausedProperty)
        {
            if (IsPaused)
            {
                _scrollTargetVelocity = 0;
            }
            SyncLoopState();
        }
        else if (property == MaxSkewDegreesProperty)
        {
            var maxSkew = double.IsFinite(MaxSkewDegrees) ? Math.Clamp(MaxSkewDegrees, 0, 45) : 0;
            if (Math.Abs(_skewDegrees) > maxSkew)
            {
                _skewDegrees = Math.Clamp(_skewDegrees, -maxSkew, maxSkew);
                _skewTransform.AngleX = _skewDegrees;
            }
        }
        else if (property == ArcMotion.LevelProperty)
        {
            RefreshLevel();
        }
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        // Hover slowdown is a fine-pointer interaction; touch has no hover state.
        if (e.Pointer.Type != PointerType.Touch)
        {
            _isHovered = true;
            PseudoClasses.Set(HoveredPseudoClass, true);
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _isHovered = false;
        PseudoClasses.Set(HoveredPseudoClass, false);
    }

    private void OnDragStarted(object? sender, DragGestureEventArgs e)
    {
        if (_isStatic || !IsDraggable)
        {
            return;
        }
        _isDragging = true;
        _flingVelocity = 0;
        _scrollTargetVelocity = 0;
        _scrollVelocity = 0;
        _scrollAccel = 0;
        _dragVelocity = e.Velocity.X;
        PseudoClasses.Set(DraggingPseudoClass, true);
        UpdateCursor();
        EnsureLoopRunning();
    }

    private void OnDragMoved(object? sender, DragGestureEventArgs e)
    {
        if (!_isDragging || _isStatic)
        {
            return;
        }
        var dx = e.Delta.X;
        if (dx != 0)
        {
            _position += dx;
            _travel += dx;
            if (_unitWidth > 0)
            {
                _position = Wrap(_position, _unitWidth);
            }
            _starAngleRadians = _travel * StarRotationPerPixel;
            InvalidateVisual();
        }
        _dragVelocity = e.Velocity.X;
    }

    private void OnDragCompleted(object? sender, DragGestureEventArgs e)
    {
        if (!_isDragging)
        {
            return;
        }
        _isDragging = false;
        _dragVelocity = 0;
        PseudoClasses.Set(DraggingPseudoClass, false);
        UpdateCursor();
        if (Math.Abs(e.Velocity.X) >= 20.0)
        {
            ApplyFling(e.Velocity.X);
        }
        SyncLoopState();
    }

    private void OnDragCancelled(object? sender, DragGestureEventArgs e)
    {
        if (!_isDragging)
        {
            return;
        }
        _isDragging = false;
        _dragVelocity = 0;
        PseudoClasses.Set(DraggingPseudoClass, false);
        UpdateCursor();
        SyncLoopState();
    }

    private void UpdateCursor()
    {
        if (_isStatic || !IsDraggable)
        {
            Cursor = Cursor.Default;
        }
        else if (_isDragging)
        {
            Cursor = s_grabbingCursor ??= new Cursor(StandardCursorType.DragMove);
        }
        else
        {
            Cursor = s_grabCursor ??= new Cursor(StandardCursorType.Hand);
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 960.0 : Math.Max(0, availableSize.Width);
        EnsureLayouts(width);
        var padY = Math.Clamp(_builtFontSize * 0.14, 12.0, 28.0);
        var height = _wordHeight > 0 ? Math.Ceiling(_wordHeight + padY * 2) : 96.0;
        return new Size(width, height);
    }

    private void EnsureLayouts(double viewportWidth)
    {
        var effectiveWidth = viewportWidth > 0 ? viewportWidth : 960.0;
        if (!_layoutDirty && Math.Abs(effectiveWidth - _builtWidth) < 2.0)
        {
            return;
        }

        DisposeLayouts();
        _builtWidth = effectiveWidth;
        _layoutDirty = false;

        var text = Wordmark;
        if (string.IsNullOrWhiteSpace(text))
        {
            _wordWidth = 0;
            _wordHeight = 0;
            _unitWidth = 0;
            _useStarSeparator = false;
            CopyCount = 0;
            return;
        }

        var typeface = new Typeface(FontFamily, FontStyle.Normal, FontWeight.Bold);
        var foreground = Foreground;
        double fontSize;

        if (_isStatic)
        {
            // Fit the single upright wordmark comfortably inside the viewport width.
            const double probeSize = 100.0;
            using var probe = new TextLayout(text, typeface, probeSize, foreground, letterSpacing: -probeSize * 0.035);
            var probeWidth = Math.Max(1.0, probe.WidthIncludingTrailingWhitespace);
            var targetWidth = Math.Max(120.0, effectiveWidth - StaticHorizontalInset);
            fontSize = Math.Clamp(targetWidth / probeWidth * probeSize, MinStaticFontSize, MaxDisplayFontSize);
        }
        else
        {
            fontSize = Math.Clamp(effectiveWidth * 0.145, MinDisplayFontSize, MaxDisplayFontSize);
        }

        _builtFontSize = fontSize;
        _wordLayout = new TextLayout(text, typeface, fontSize, foreground, letterSpacing: -fontSize * 0.035);
        _wordWidth = _wordLayout.WidthIncludingTrailingWhitespace;
        _wordHeight = _wordLayout.Height;

        if (_isStatic)
        {
            _useStarSeparator = false;
            _separatorGap = 0;
            _starSize = 0;
            _unitWidth = _wordWidth;
            CopyCount = 1;
            return;
        }

        var sep = SeparatorText;
        if (sep == FooterMarqueeDefaults.SeparatorText)
        {
            _useStarSeparator = true;
            _starSize = fontSize * 0.28;
            _separatorGap = fontSize * 0.30;
            _unitWidth = _wordWidth + _separatorGap * 2 + _starSize;
        }
        else if (!string.IsNullOrWhiteSpace(sep))
        {
            _useStarSeparator = false;
            _starSize = 0;
            var trimmed = sep.Trim();
            var sepTypeface = new Typeface(FontFamily, FontStyle.Normal, FontWeight.Medium);
            _separatorLayout = new TextLayout(trimmed, sepTypeface, fontSize * 0.72, SeparatorBrush ?? foreground);
            _separatorGap = fontSize * 0.24;
            _unitWidth = _wordWidth + _separatorGap * 2 + _separatorLayout.WidthIncludingTrailingWhitespace;
        }
        else
        {
            _useStarSeparator = false;
            _starSize = 0;
            _separatorGap = fontSize * 0.45;
            _unitWidth = _wordWidth + _separatorGap;
        }

        var maxSkewRad = (double.IsFinite(MaxSkewDegrees) ? Math.Clamp(MaxSkewDegrees, 0, 45) : 0) * (Math.PI / 180.0);
        var estimatedHeight = Math.Max(72.0, _wordHeight + Math.Clamp(fontSize * 0.14, 12.0, 28.0) * 2);
        var skewOverdraw = estimatedHeight * 0.5 * Math.Tan(maxSkewRad) + 16.0;
        CopyCount = _unitWidth > 0
            ? Math.Max(3, (int)Math.Ceiling((effectiveWidth + skewOverdraw * 2) / _unitWidth) + 2)
            : 0;
        if (_unitWidth > 0)
        {
            _position = Wrap(_position, _unitWidth);
        }
    }

    private void DisposeLayouts()
    {
        _wordLayout?.Dispose();
        _wordLayout = null;
        _separatorLayout?.Dispose();
        _separatorLayout = null;
        _layoutDirty = true;
    }

    public override void Render(DrawingContext context)
    {
        var bounds = Bounds;
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        // Transparent fill keeps the entire marquee band hit-testable for hover and drag scrubbing.
        context.FillRectangle(Brushes.Transparent, new Rect(bounds.Size));

        EnsureLayouts(bounds.Width);
        if (_wordLayout is null || _wordWidth <= 0)
        {
            return;
        }

        var centerY = bounds.Height * 0.5;
        var wordY = centerY - _wordHeight * 0.5;

        if (_isStatic)
        {
            var staticX = (bounds.Width - _wordWidth) * 0.5;
            _wordLayout.Draw(context, new Point(staticX, wordY));
            return;
        }

        if (_unitWidth <= 0)
        {
            return;
        }

        var maxSkewRad = (double.IsFinite(MaxSkewDegrees) ? Math.Clamp(MaxSkewDegrees, 0, 45) : 0) * (Math.PI / 180.0);
        var skewOverdraw = bounds.Height * 0.5 * Math.Tan(maxSkewRad) + 16.0;

        var phase = Wrap(_position, _unitWidth);
        var startX = phase - _unitWidth;
        while (startX > -skewOverdraw)
        {
            startX -= _unitWidth;
        }

        var endX = bounds.Width + skewOverdraw;
        var separatorBrush = SeparatorBrush ?? Foreground;
        var sepLayout = _separatorLayout;
        var useStar = _useStarSeparator;
        var starRadius = _starSize * 0.5;
        var starGeometry = useStar ? StarGeometry : null;

        for (var x = startX; x < endX; x += _unitWidth)
        {
            _wordLayout.Draw(context, new Point(x, wordY));

            if (starGeometry is not null && separatorBrush is not null && starRadius > 0.5)
            {
                var starCenterX = x + _wordWidth + _separatorGap + starRadius;
                var transform = Matrix.CreateScale(starRadius, starRadius)
                                * Matrix.CreateRotation(_starAngleRadians)
                                * Matrix.CreateTranslation(starCenterX, centerY);
                using (context.PushTransform(transform))
                {
                    context.DrawGeometry(separatorBrush, null, starGeometry);
                }
            }
            else if (sepLayout is not null)
            {
                var sepX = x + _wordWidth + _separatorGap;
                var sepY = centerY - sepLayout.Height * 0.5;
                sepLayout.Draw(context, new Point(sepX, sepY));
            }
        }
    }

    private static double Wrap(double value, double period)
    {
        if (period <= 0)
        {
            return 0;
        }
        var wrapped = value % period;
        return wrapped < 0 ? wrapped + period : wrapped;
    }

    private static StreamGeometry CreateStarGeometry()
    {
        var geometry = new StreamGeometry();
        using var ctx = geometry.Open();
        ctx.BeginFigure(new Point(0, -1), isFilled: true);
        ctx.QuadraticBezierTo(new Point(0, 0), new Point(1, 0));
        ctx.QuadraticBezierTo(new Point(0, 0), new Point(0, 1));
        ctx.QuadraticBezierTo(new Point(0, 0), new Point(-1, 0));
        ctx.QuadraticBezierTo(new Point(0, 0), new Point(0, -1));
        ctx.EndFigure(isClosed: true);
        return geometry;
    }
}

/// <summary>Small decorative 4-point editorial brand star paired beside the wordmark heading.</summary>
internal sealed class FooterMarqueeStarMark : Control
{
    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<FooterMarqueeStarMark>();

    static FooterMarqueeStarMark()
    {
        FocusableProperty.OverrideDefaultValue<FooterMarqueeStarMark>(false);
        IsHitTestVisibleProperty.OverrideDefaultValue<FooterMarqueeStarMark>(false);
        AffectsRender<FooterMarqueeStarMark>(ForegroundProperty);
    }

    public FooterMarqueeStarMark()
    {
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new NoneAutomationPeer(this);

    public override void Render(DrawingContext context)
    {
        var brush = Foreground;
        var radius = Math.Min(Bounds.Width, Bounds.Height) * 0.5;
        if (brush is null || radius <= 0.5)
        {
            return;
        }
        var transform = Matrix.CreateScale(radius, radius)
                        * Matrix.CreateTranslation(Bounds.Width * 0.5, Bounds.Height * 0.5);
        using (context.PushTransform(transform))
        {
            context.DrawGeometry(brush, null, FooterMarqueeStrip.StarGeometry);
        }
    }
}
