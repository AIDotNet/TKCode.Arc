using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// A dual-thumb range input on a fine tick scale that magnifies like a dock under each thumb, with magnetic preset
/// detents and floating value bubbles that trail on springs and fuse into one pill when they meet.
/// </summary>
[TemplatePart(SurfacePart, typeof(Control))]
[PseudoClasses(DraggingPseudoClass, FusedPseudoClass, PresetsPseudoClass, HeaderlessPseudoClass)]
public partial class LensRange : TemplatedControl
{
    /// <summary>Template part name of the interactive scale, bubbles and presets surface.</summary>
    public const string SurfacePart = "PART_Surface";

    /// <summary>Pseudo-class active while either thumb is being dragged.</summary>
    public const string DraggingPseudoClass = ":dragging";

    /// <summary>Pseudo-class active while the two value bubbles are fused into a single range pill.</summary>
    public const string FusedPseudoClass = ":fused";

    /// <summary>Pseudo-class active while at least one preset within the scale range is configured.</summary>
    public const string PresetsPseudoClass = ":presets";

    /// <summary>Pseudo-class active while <see cref="Label"/> is null or empty so the header row collapses.</summary>
    public const string HeaderlessPseudoClass = ":headerless";

    private static readonly CultureInfo s_culture = CultureInfo.GetCultureInfo("en-US");

    /// <summary>Identifies the <see cref="Label"/> styled property.</summary>
    public static readonly StyledProperty<string?> LabelProperty =
        AvaloniaProperty.Register<LensRange, string?>(nameof(Label), "Range");

    /// <summary>Identifies the <see cref="Minimum"/> styled property.</summary>
    public static readonly StyledProperty<double> MinimumProperty =
        AvaloniaProperty.Register<LensRange, double>(nameof(Minimum), 0.0);

    /// <summary>Identifies the <see cref="Maximum"/> styled property.</summary>
    public static readonly StyledProperty<double> MaximumProperty =
        AvaloniaProperty.Register<LensRange, double>(nameof(Maximum), 100.0);

    /// <summary>Identifies the <see cref="Step"/> styled property.</summary>
    public static readonly StyledProperty<double> StepProperty =
        AvaloniaProperty.Register<LensRange, double>(nameof(Step), 1.0);

    /// <summary>Identifies the <see cref="LargeStep"/> styled property.</summary>
    public static readonly StyledProperty<double?> LargeStepProperty =
        AvaloniaProperty.Register<LensRange, double?>(nameof(LargeStep));

    /// <summary>Identifies the <see cref="MinStepsBetweenThumbs"/> styled property.</summary>
    public static readonly StyledProperty<int> MinStepsBetweenThumbsProperty =
        AvaloniaProperty.Register<LensRange, int>(nameof(MinStepsBetweenThumbs), 0);

    /// <summary>Identifies the <see cref="RangeStart"/> styled property.</summary>
    public static readonly StyledProperty<double> RangeStartProperty =
        AvaloniaProperty.Register<LensRange, double>(nameof(RangeStart), 25.0, defaultBindingMode: BindingMode.TwoWay, enableDataValidation: true);

    /// <summary>Identifies the <see cref="RangeEnd"/> styled property.</summary>
    public static readonly StyledProperty<double> RangeEndProperty =
        AvaloniaProperty.Register<LensRange, double>(nameof(RangeEnd), 75.0, defaultBindingMode: BindingMode.TwoWay, enableDataValidation: true);

    /// <summary>Identifies the <see cref="Presets"/> styled property.</summary>
    public static readonly StyledProperty<IList<LensRangePreset>?> PresetsProperty =
        AvaloniaProperty.Register<LensRange, IList<LensRangePreset>?>(nameof(Presets));

    /// <summary>Identifies the <see cref="MagnetRadius"/> styled property.</summary>
    public static readonly StyledProperty<double> MagnetRadiusProperty =
        AvaloniaProperty.Register<LensRange, double>(nameof(MagnetRadius), 16.0);

    /// <summary>Identifies the <see cref="ValueFormatter"/> styled property.</summary>
    public static readonly StyledProperty<Func<double, string>?> ValueFormatterProperty =
        AvaloniaProperty.Register<LensRange, Func<double, string>?>(nameof(ValueFormatter));

    /// <summary>Identifies the <see cref="MinThumbLabel"/> styled property.</summary>
    public static readonly StyledProperty<string?> MinThumbLabelProperty =
        AvaloniaProperty.Register<LensRange, string?>(nameof(MinThumbLabel));

    /// <summary>Identifies the <see cref="MaxThumbLabel"/> styled property.</summary>
    public static readonly StyledProperty<string?> MaxThumbLabelProperty =
        AvaloniaProperty.Register<LensRange, string?>(nameof(MaxThumbLabel));

    /// <summary>Identifies the <see cref="AccentBrush"/> styled property.</summary>
    public static readonly StyledProperty<IBrush?> AccentBrushProperty =
        AvaloniaProperty.Register<LensRange, IBrush?>(nameof(AccentBrush));

    /// <summary>Identifies the <see cref="ValueChanged"/> routed event.</summary>
    public static readonly RoutedEvent<LensRangeValueChangedEventArgs> ValueChangedEvent =
        RoutedEvent.Register<LensRange, LensRangeValueChangedEventArgs>(nameof(ValueChanged), RoutingStrategies.Bubble);

    /// <summary>Identifies the <see cref="ValueCommitted"/> routed event.</summary>
    public static readonly RoutedEvent<LensRangeValueCommittedEventArgs> ValueCommittedEvent =
        RoutedEvent.Register<LensRange, LensRangeValueCommittedEventArgs>(nameof(ValueCommitted), RoutingStrategies.Bubble);

    private readonly double[] _values = [25.0, 75.0];
    private readonly List<LensRangePreset> _resolvedPresets = new();
    private readonly LiveLoop _loop;
    private LensRangeSurface? _surface;
    private ObservedItems? _observedPresets;
    private int _decimals;
    private string _format = "N0";
    private int _lastActive = 1;
    private bool _isInitializing;
    private bool _internalRangeUpdate;
    private bool _hasExplicitRange;
    private bool _watching;
    private bool _primed;
    private bool _textsPosted;
    private Action? _flushTexts;

    static LensRange()
    {
        FocusableProperty.OverrideDefaultValue<LensRange>(false);
    }

    /// <summary>Initializes a new instance of <see cref="LensRange"/>.</summary>
    public LensRange()
    {
        _loop = new LiveLoop(this, OnMotionFrame);
        _loop.RunningChanged += OnLoopRunningChanged;
        InitializeMotionDefaults();
        RecalculateFormat();
        UpdateHeaderPseudoClass();
    }

    /// <summary>Gets or sets the visible label above the scale. It also names the group and, unless overridden, both thumbs.</summary>
    public string? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <summary>Gets or sets the lowest value on the scale (default 0).</summary>
    public double Minimum
    {
        get => GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    /// <summary>Gets or sets the highest value on the scale (default 100).</summary>
    public double Maximum
    {
        get => GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    /// <summary>Gets or sets the step increment values snap to, counted from <see cref="Minimum"/> (default 1).</summary>
    public double Step
    {
        get => GetValue(StepProperty);
        set => SetValue(StepProperty, value);
    }

    /// <summary>
    /// Gets or sets the distance moved by Shift+Arrow, Page Up, and Page Down. When null, defaults to one tenth of
    /// the scale span rounded to <see cref="Step"/>.
    /// </summary>
    public double? LargeStep
    {
        get => GetValue(LargeStepProperty);
        set => SetValue(LargeStepProperty, value);
    }

    /// <summary>Gets or sets the minimum separation between the two thumbs, expressed in <see cref="Step"/> increments (default 0).</summary>
    public int MinStepsBetweenThumbs
    {
        get => GetValue(MinStepsBetweenThumbsProperty);
        set => SetValue(MinStepsBetweenThumbsProperty, value);
    }

    /// <summary>Gets or sets the lower bound of the selected range (two-way, defaults to the middle half).</summary>
    public double RangeStart
    {
        get => GetValue(RangeStartProperty);
        set => SetValue(RangeStartProperty, value);
    }

    /// <summary>Gets or sets the upper bound of the selected range (two-way, defaults to the middle half).</summary>
    public double RangeEnd
    {
        get => GetValue(RangeEndProperty);
        set => SetValue(RangeEndProperty, value);
    }

    /// <summary>
    /// Gets or sets the magnetic reference stops shown along the track and as clickable labels underneath.
    /// </summary>
    public IList<LensRangePreset>? Presets
    {
        get => GetValue(PresetsProperty);
        set => SetValue(PresetsProperty, value);
    }

    /// <summary>
    /// Gets or sets the horizontal pull radius of each magnetic preset, in device-independent pixels (default 16).
    /// Setting this to 0 or less disables magnetic detents while keeping preset stops and clickable labels.
    /// </summary>
    public double MagnetRadius
    {
        get => GetValue(MagnetRadiusProperty);
        set => SetValue(MagnetRadiusProperty, value);
    }

    /// <summary>Gets or sets an optional formatter for the value bubbles, preset accessible names, and spoken values.</summary>
    public Func<double, string>? ValueFormatter
    {
        get => GetValue(ValueFormatterProperty);
        set => SetValue(ValueFormatterProperty, value);
    }

    /// <summary>Gets or sets the accessible name of the lower thumb; defaults to <c>"{Label}, minimum"</c>.</summary>
    public string? MinThumbLabel
    {
        get => GetValue(MinThumbLabelProperty);
        set => SetValue(MinThumbLabelProperty, value);
    }

    /// <summary>Gets or sets the accessible name of the upper thumb; defaults to <c>"{Label}, maximum"</c>.</summary>
    public string? MaxThumbLabel
    {
        get => GetValue(MaxThumbLabelProperty);
        set => SetValue(MaxThumbLabelProperty, value);
    }

    /// <summary>
    /// Gets or sets an optional brush override for ticks inside the range and the held preset dot. When null, the
    /// theme's <c>ControlOn</c> accent token is used.
    /// </summary>
    public IBrush? AccentBrush
    {
        get => GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    /// <summary>Occurs whenever <see cref="RangeStart"/> or <see cref="RangeEnd"/> changes during drag, keyboard input, preset activation, or programmatic updates.</summary>
    public event EventHandler<LensRangeValueChangedEventArgs>? ValueChanged
    {
        add => AddHandler(ValueChangedEvent, value);
        remove => RemoveHandler(ValueChangedEvent, value);
    }

    /// <summary>Occurs once a drag is released, a key changes the range, or a preset is activated.</summary>
    public event EventHandler<LensRangeValueCommittedEventArgs>? ValueCommitted
    {
        add => AddHandler(ValueCommittedEvent, value);
        remove => RemoveHandler(ValueCommittedEvent, value);
    }

    /// <summary>
    /// Atomically updates both <see cref="RangeStart"/> and <see cref="RangeEnd"/>, ordering and clamping them cleanly
    /// to <c>[Minimum, Maximum]</c> while respecting <see cref="MinStepsBetweenThumbs"/>.
    /// </summary>
    /// <param name="start">The desired lower bound.</param>
    /// <param name="end">The desired upper bound.</param>
    public void SetRange(double start, double end)
    {
        _hasExplicitRange = true;
        if (!double.IsFinite(start))
        {
            start = _values[0];
        }
        if (!double.IsFinite(end))
        {
            end = _values[1];
        }
        if (_isInitializing)
        {
            _internalRangeUpdate = true;
            try
            {
                SetCurrentValue(RangeStartProperty, start);
                SetCurrentValue(RangeEndProperty, end);
            }
            finally
            {
                _internalRangeUpdate = false;
            }
            return;
        }
        NormalizePair(start, end, out var normalizedStart, out var normalizedEnd);
        ApplyNormalizedRange(normalizedStart, normalizedEnd, raiseEvent: true, animate: true);
    }

    #region Scale & Value Math

    internal double EffectiveMin => double.IsFinite(Minimum) ? Minimum : 0.0;

    internal double EffectiveMax
    {
        get
        {
            var min = EffectiveMin;
            var max = double.IsFinite(Maximum) ? Maximum : min;
            return Math.Max(min, max);
        }
    }

    internal double Span => EffectiveMax - EffectiveMin is var span && span > 0 ? span : 1.0;

    internal double EffectiveStep => Step > 0 && double.IsFinite(Step) ? Step : 1.0;

    internal double EffectiveLargeStep
    {
        get
        {
            var step = EffectiveStep;
            if (LargeStep is { } explicitLarge && explicitLarge > 0 && double.IsFinite(explicitLarge))
            {
                var snapped = Math.Round(explicitLarge / step) * step;
                return Math.Max(step, Math.Round(snapped, Math.Clamp(_decimals, 0, 15)));
            }
            return SliderMath.DefaultLargeStep(EffectiveMin, EffectiveMax, step, _decimals);
        }
    }

    internal double Gap => Math.Max(0, MinStepsBetweenThumbs) * EffectiveStep;

    internal IReadOnlyList<LensRangePreset> ResolvedPresets => _resolvedPresets;

    internal double ValueOf(int index) => _values[index];

    internal double ToPosition(double value)
    {
        var min = EffectiveMin;
        var max = EffectiveMax;
        if (max <= min)
        {
            return 0.0;
        }
        return Math.Clamp((value - min) / (max - min), 0.0, 1.0) * SliderMath.Span;
    }

    internal double ValueAt(double position)
    {
        var min = EffectiveMin;
        var max = EffectiveMax;
        if (max <= min)
        {
            return min;
        }
        return min + (position / SliderMath.Span) * (max - min);
    }

    internal double LowOf(int index) => index == 1 ? Math.Min(EffectiveMax, _values[0] + Gap) : EffectiveMin;

    internal double HighOf(int index) => index == 0 ? Math.Max(EffectiveMin, _values[1] - Gap) : EffectiveMax;

    internal double Settle(int index, double input)
    {
        var min = EffectiveMin;
        var max = EffectiveMax;
        var snapped = SliderMath.Snap(Math.Clamp(input, min, max), min, EffectiveStep, _decimals);
        var low = LowOf(index);
        var high = HighOf(index);
        if (high < low)
        {
            return Math.Clamp(low, min, max);
        }
        return Math.Clamp(snapped, low, high);
    }

    internal string FormatValue(double value)
    {
        if (ValueFormatter is { } formatter)
        {
            return formatter(value) ?? string.Empty;
        }
        return value.ToString(_format, s_culture);
    }

    internal string FormatFusedRange() => $"{FormatValue(_values[0])} – {FormatValue(_values[1])}";

    private void RecalculateFormat()
    {
        _decimals = Math.Clamp(Math.Max(SliderMath.DecimalsOf(EffectiveStep), SliderMath.DecimalsOf(EffectiveMin)), 0, 15);
        _format = "N" + _decimals.ToString(CultureInfo.InvariantCulture);
    }

    private void ComputeDefaultMiddleHalf(out double start, out double end)
    {
        var min = EffectiveMin;
        var max = EffectiveMax;
        if (max <= min)
        {
            start = min;
            end = min;
            return;
        }
        var span = max - min;
        var rawStart = SliderMath.Snap(min + span * 0.25, min, EffectiveStep, _decimals);
        var rawEnd = SliderMath.Snap(min + span * 0.75, min, EffectiveStep, _decimals);
        NormalizePair(rawStart, rawEnd, out start, out end);
    }

    private void NormalizePair(double rawStart, double rawEnd, out double start, out double end)
    {
        var min = EffectiveMin;
        var max = EffectiveMax;
        var lo = Math.Clamp(Math.Min(rawStart, rawEnd), min, max);
        var hi = Math.Clamp(Math.Max(rawStart, rawEnd), min, max);
        var gap = Gap;
        if (hi - lo < gap)
        {
            hi = Math.Min(max, lo + gap);
            if (hi - lo < gap)
            {
                lo = Math.Max(min, hi - gap);
            }
        }
        start = lo;
        end = hi;
    }

    private void ApplyNormalizedRange(double start, double end, bool raiseEvent, bool animate)
    {
        var oldStart = _values[0];
        var oldEnd = _values[1];
        var changed = start != oldStart || end != oldEnd;
        _values[0] = start;
        _values[1] = end;
        if (RangeStart != start || RangeEnd != end)
        {
            _internalRangeUpdate = true;
            try
            {
                if (RangeStart != start)
                {
                    SetCurrentValue(RangeStartProperty, start);
                }
                if (RangeEnd != end)
                {
                    SetCurrentValue(RangeEndProperty, end);
                }
            }
            finally
            {
                _internalRangeUpdate = false;
            }
        }
        RetargetThumbs(animate);
        if (_dragActive)
        {
            RequestTextUpdate();
        }
        else
        {
            UpdateTexts();
        }
        if (changed && raiseEvent)
        {
            RaiseEvent(new LensRangeValueChangedEventArgs(ValueChangedEvent, oldStart, oldEnd, start, end));
        }
    }

    private bool CommitThumb(int index, double next)
    {
        _hasExplicitRange = true;
        if (_values[index] == next)
        {
            return false;
        }
        var oldStart = _values[0];
        var oldEnd = _values[1];
        _values[index] = next;
        _internalRangeUpdate = true;
        try
        {
            SetCurrentValue(index == 0 ? RangeStartProperty : RangeEndProperty, next);
        }
        finally
        {
            _internalRangeUpdate = false;
        }
        if (_dragActive)
        {
            RequestTextUpdate();
        }
        else
        {
            UpdateTexts();
        }
        RaiseEvent(new LensRangeValueChangedEventArgs(ValueChangedEvent, oldStart, oldEnd, _values[0], _values[1]));
        return true;
    }

    private void RaiseCommitted()
        => RaiseEvent(new LensRangeValueCommittedEventArgs(ValueCommittedEvent, _values[0], _values[1]));

    private void RequestTextUpdate()
    {
        if (_textsPosted)
        {
            return;
        }
        _textsPosted = true;
        _flushTexts ??= () =>
        {
            _textsPosted = false;
            UpdateTexts();
        };
        Dispatcher.UIThread.Post(_flushTexts, DispatcherPriority.Render);
    }

    private void UpdateTexts()
    {
        SyncSurfaceTexts(instant: !_primed || !CanAnimate);
        if (_surface is { } surface && surface.Thumbs.Count >= 2)
        {
            AutomationProperties.SetItemStatus(surface.Thumbs[0], FormatValue(_values[0]));
            AutomationProperties.SetItemStatus(surface.Thumbs[1], FormatValue(_values[1]));
        }
    }

    #endregion

    #region Lifecycle & Properties

    /// <inheritdoc />
    public override void BeginInit()
    {
        _isInitializing = true;
        base.BeginInit();
    }

    /// <inheritdoc />
    public override void EndInit()
    {
        _isInitializing = false;
        base.EndInit();
        RecalculateFormat();
        if (!_hasExplicitRange)
        {
            ComputeDefaultMiddleHalf(out var defStart, out var defEnd);
            ApplyNormalizedRange(defStart, defEnd, raiseEvent: false, animate: false);
        }
        else
        {
            NormalizePair(RangeStart, RangeEnd, out var start, out var end);
            ApplyNormalizedRange(start, end, raiseEvent: false, animate: false);
        }
        RefreshPresets();
        UpdateHeaderPseudoClass();
        UpdateThumbMetadata();
    }

    /// <inheritdoc />
    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (_surface is not null)
        {
            _surface.Detach();
        }
        _surface = e.NameScope.Find<LensRangeSurface>(SurfacePart);
        if (_surface is { } surface)
        {
            surface.Attach(this);
        }
        _primed = false;
        SnapMotionToTargets();
        RefreshPresets();
        UpdateThumbMetadata();
        UpdateTexts();
        PushVisualStateToSurface();
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _watching = true;
        WatchPresets();
        RefreshPresets();
        UpdateTexts();
        PushVisualStateToSurface();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _watching = false;
        WatchPresets();
        _loop.Stop();
        _surface?.ReleaseCachedTextLayouts();
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ArcMotion.LevelProperty || change.Property == ArcMotion.TokenLevelProperty)
        {
            if (!CanAnimate)
            {
                SnapMotionToTargets();
                PushVisualStateToSurface();
            }
            return;
        }

        if (_isInitializing)
        {
            if ((change.Property == RangeStartProperty || change.Property == RangeEndProperty) && !_internalRangeUpdate)
            {
                _hasExplicitRange = true;
            }
            return;
        }

        if (change.Property == RangeStartProperty && !_internalRangeUpdate)
        {
            _hasExplicitRange = true;
            var min = EffectiveMin;
            var max = EffectiveMax;
            var gap = Gap;
            var rawStart = double.IsFinite(RangeStart) ? Math.Clamp(RangeStart, min, max) : _values[0];
            var newEnd = Math.Clamp(Math.Max(_values[1], rawStart + gap), min, max);
            var newStart = Math.Clamp(Math.Min(rawStart, newEnd - gap), min, max);
            ApplyNormalizedRange(newStart, newEnd, raiseEvent: true, animate: true);
        }
        else if (change.Property == RangeEndProperty && !_internalRangeUpdate)
        {
            _hasExplicitRange = true;
            var min = EffectiveMin;
            var max = EffectiveMax;
            var gap = Gap;
            var rawEnd = double.IsFinite(RangeEnd) ? Math.Clamp(RangeEnd, min, max) : _values[1];
            var newStart = Math.Clamp(Math.Min(_values[0], rawEnd - gap), min, max);
            var newEnd = Math.Clamp(Math.Max(rawEnd, newStart + gap), min, max);
            ApplyNormalizedRange(newStart, newEnd, raiseEvent: true, animate: true);
        }
        else if (change.Property == MinimumProperty || change.Property == MaximumProperty ||
                 change.Property == StepProperty || change.Property == MinStepsBetweenThumbsProperty)
        {
            RecalculateFormat();
            if (!_hasExplicitRange)
            {
                ComputeDefaultMiddleHalf(out var defStart, out var defEnd);
                ApplyNormalizedRange(defStart, defEnd, raiseEvent: false, animate: false);
            }
            else if (Minimum <= Maximum)
            {
                NormalizePair(_values[0], _values[1], out var start, out var end);
                ApplyNormalizedRange(start, end, raiseEvent: true, animate: false);
            }
            RefreshPresets();
            UpdateTexts();
            PushVisualStateToSurface();
        }
        else if (change.Property == PresetsProperty)
        {
            WatchPresets();
            RefreshPresets();
        }
        else if (change.Property == ValueFormatterProperty)
        {
            UpdateTexts();
            _surface?.UpdatePresetNames();
        }
        else if (change.Property == LabelProperty || change.Property == MinThumbLabelProperty ||
                 change.Property == MaxThumbLabelProperty || change.Property == IsEffectivelyEnabledProperty)
        {
            if (change.Property == LabelProperty)
            {
                UpdateHeaderPseudoClass();
            }
            UpdateThumbMetadata();
        }
        else if (change.Property == AccentBrushProperty)
        {
            _surface?.InvalidateVisual();
        }
    }

    private void WatchPresets()
    {
        var observed = _observedPresets ??= new ObservedItems(_ => RefreshPresets());
        observed.Observe(_watching ? Presets : null);
    }

    private void RefreshPresets()
    {
        _resolvedPresets.Clear();
        var min = EffectiveMin;
        var max = EffectiveMax;
        if (Presets is { } list)
        {
            for (var i = 0; i < list.Count; i++)
            {
                var preset = list[i];
                if (preset is not null && double.IsFinite(preset.Value) && preset.Value >= min && preset.Value <= max)
                {
                    _resolvedPresets.Add(preset);
                }
            }
            _resolvedPresets.Sort(static (a, b) => a.Value.CompareTo(b.Value));
        }
        _heldPreset[0] = -1;
        _heldPreset[1] = -1;
        ResizePresetMotion(_resolvedPresets.Count);
        PseudoClasses.Set(PresetsPseudoClass, _resolvedPresets.Count > 0);
        SyncSurfacePresets();
    }

    private void UpdateHeaderPseudoClass()
        => PseudoClasses.Set(HeaderlessPseudoClass, string.IsNullOrEmpty(Label));

    private void UpdateThumbMetadata()
    {
        if (_surface is not { } surface)
        {
            return;
        }
        var enabled = IsEffectivelyEnabled;
        var baseLabel = string.IsNullOrEmpty(Label) ? "Range" : Label;
        if (surface.Thumbs.Count >= 2)
        {
            var t0 = surface.Thumbs[0];
            var t1 = surface.Thumbs[1];
            t0.IsTabStop = enabled;
            t1.IsTabStop = enabled;
            t0.ZIndex = _lastActive == 0 ? 2 : 1;
            t1.ZIndex = _lastActive == 1 ? 2 : 1;
            AutomationProperties.SetName(t0, MinThumbLabel ?? $"{baseLabel}, minimum");
            AutomationProperties.SetName(t1, MaxThumbLabel ?? $"{baseLabel}, maximum");
        }
        surface.SetPresetsEnabled(enabled);
        PushVisualStateToSurface();
    }

    #endregion

    #region Automation & Test Inspection

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new LensRangeGroupPeer(this);

    private sealed class LensRangeGroupPeer : ControlAutomationPeer
    {
        public LensRangeGroupPeer(LensRange owner)
            : base(owner)
        {
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

        protected override string? GetNameCore() => base.GetNameCore() ?? ((LensRange)Owner).Label;
    }

    // Internal accessors for tests and surface rendering.
    internal LensRangeSurface? Surface => _surface;

    #endregion
}
