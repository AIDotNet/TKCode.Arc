using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Metadata;
using Avalonia.Media;
using Avalonia.VisualTree;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

/// <summary>
/// A dot-grid loader (7 by 7 by default) that plays one of six animated patterns while work is indeterminate, fills
/// strictly along the active pattern's order as determinate <see cref="Progress"/> arrives, and resolves into a check
/// (<see cref="DotMatrixLoaderStatus.Success"/>) or cross (<see cref="DotMatrixLoaderStatus.Error"/>) drawn in dots
/// (Arc dot matrix loader, design reference).
/// </summary>
/// <remarks>
/// Every transition continues from wherever each dot currently sits: the loading pattern hands off into the progress
/// fill on a critically damped spring, displayed progress sweeps through the fill order on its own spring, resolution
/// fades non-glyph dots out from the center while drawing the check or cross along its stroke with subtle landing
/// overshoot (and a short damped horizontal shake on error), and returning to loading releases the glyph back into the
/// pattern. Under reduced motion the pattern holds a representative pose while breathing gently in opacity, and
/// progress fills and glyphs update without stagger, overshoot or shake; with motion off the grid is completely still.
/// Driven by <see cref="LiveLoop"/> so it pauses offscreen, when hidden, when idle and once a resolution settles.
/// </remarks>
[PseudoClasses(LoadingPseudoClass, SuccessPseudoClass, ErrorPseudoClass, IdlePseudoClass,
    SizeSmallPseudoClass, SizeLargePseudoClass, SizeExtraLargePseudoClass)]
public partial class DotMatrixLoader : Control
{
    internal const string LoadingPseudoClass = ":loading";
    internal const string SuccessPseudoClass = ":success";
    internal const string ErrorPseudoClass = ":error";
    internal const string IdlePseudoClass = ":idle";
    internal const string SizeSmallPseudoClass = ":size-sm";
    internal const string SizeLargePseudoClass = ":size-lg";
    internal const string SizeExtraLargePseudoClass = ":size-xl";

    #region Public properties

    /// <summary>
    /// Pattern played while indeterminate and the fill order used once <see cref="Progress"/> arrives
    /// (<see cref="DotMatrixLoaderVariant.Wave"/> by default). Changing it while loading blends smoothly from the
    /// current dots.
    /// </summary>
    public static readonly StyledProperty<DotMatrixLoaderVariant> VariantProperty =
        AvaloniaProperty.Register<DotMatrixLoader, DotMatrixLoaderVariant>(nameof(Variant));

    /// <summary>
    /// Current state of the loader: <see cref="DotMatrixLoaderStatus.Loading"/> (default) plays the pattern or
    /// progress fill, <see cref="DotMatrixLoaderStatus.Success"/> draws a dot check, <see cref="DotMatrixLoaderStatus.Error"/>
    /// draws a dot cross with a damped shake, and <see cref="DotMatrixLoaderStatus.Idle"/> rests quietly.
    /// </summary>
    public static readonly StyledProperty<DotMatrixLoaderStatus> StatusProperty =
        AvaloniaProperty.Register<DotMatrixLoader, DotMatrixLoaderStatus>(nameof(Status));

    /// <summary>
    /// Determinate progress from 0 to 1. Leave <c>null</c> (the default) while the total amount of work is unknown;
    /// once provided, dots hand off smoothly into the active <see cref="Variant"/>'s fill order.
    /// </summary>
    public static readonly StyledProperty<double?> ProgressProperty =
        AvaloniaProperty.Register<DotMatrixLoader, double?>(nameof(Progress),
            coerce: static (_, v) => v is double d && double.IsFinite(d) ? Math.Clamp(d, 0, 1) : null);

    /// <summary>
    /// Rendered width and height of the square dot grid in px (48 by default; 32 to 96 px read best).
    /// Setting this explicitly overrides <see cref="SizePreset"/>.
    /// </summary>
    public static readonly StyledProperty<double> SizeProperty =
        AvaloniaProperty.Register<DotMatrixLoader, double>(nameof(Size), 48,
            validate: static v => v >= 0 && double.IsFinite(v));

    /// <summary>
    /// Named size preset (<see cref="DotMatrixLoaderSize.Medium"/> = 48 px by default). Overridden whenever
    /// <see cref="Size"/> is set explicitly.
    /// </summary>
    public static readonly StyledProperty<DotMatrixLoaderSize> SizePresetProperty =
        AvaloniaProperty.Register<DotMatrixLoader, DotMatrixLoaderSize>(nameof(SizePreset), DotMatrixLoaderSize.Medium);

    /// <summary>
    /// Number of dots per row and column (7 by default for a 7 by 7 = 49 dot grid; clamped to 5..15).
    /// </summary>
    public static readonly StyledProperty<int> GridSizeProperty =
        AvaloniaProperty.Register<DotMatrixLoader, int>(nameof(GridSize), DotMatrixPatterns.DefaultGridSize,
            coerce: static (_, v) => Math.Clamp(v, DotMatrixPatterns.MinGridSize, DotMatrixPatterns.MaxGridSize));

    /// <summary>
    /// Color of the dots while loading and idle. Defaults to the theme's <c>Accent</c> design token (falling back to
    /// <see cref="Foreground"/> if unset).
    /// </summary>
    public static readonly StyledProperty<IBrush?> AccentBrushProperty =
        AvaloniaProperty.Register<DotMatrixLoader, IBrush?>(nameof(AccentBrush));

    /// <summary>
    /// Color of the check glyph when <see cref="Status"/> is <see cref="DotMatrixLoaderStatus.Success"/>.
    /// Defaults to the theme's <c>Success</c> design token.
    /// </summary>
    public static readonly StyledProperty<IBrush?> SuccessBrushProperty =
        AvaloniaProperty.Register<DotMatrixLoader, IBrush?>(nameof(SuccessBrush));

    /// <summary>
    /// Color of the cross glyph when <see cref="Status"/> is <see cref="DotMatrixLoaderStatus.Error"/>.
    /// Defaults to the theme's <c>Danger</c> design token.
    /// </summary>
    public static readonly StyledProperty<IBrush?> ErrorBrushProperty =
        AvaloniaProperty.Register<DotMatrixLoader, IBrush?>(nameof(ErrorBrush));

    /// <summary>
    /// Optional color for inactive track dots behind the active pattern. When <c>null</c> (the default), inactive
    /// dots use <see cref="AccentBrush"/> at subtle track opacity so the matrix stays cohesive.
    /// </summary>
    public static readonly StyledProperty<IBrush?> InactiveBrushProperty =
        AvaloniaProperty.Register<DotMatrixLoader, IBrush?>(nameof(InactiveBrush));

    /// <summary>Accessible name while loading ("Loading" by default), and visible text when <see cref="ShowLabel"/> is true.</summary>
    public static readonly StyledProperty<string> LabelProperty =
        AvaloniaProperty.Register<DotMatrixLoader, string>(nameof(Label), "Loading");

    /// <summary>
    /// Accessible name and polite live announcement when <see cref="Status"/> becomes
    /// <see cref="DotMatrixLoaderStatus.Success"/> ("Done" by default).
    /// </summary>
    public static readonly StyledProperty<string> SuccessLabelProperty =
        AvaloniaProperty.Register<DotMatrixLoader, string>(nameof(SuccessLabel), "Done");

    /// <summary>
    /// Accessible name and polite live announcement when <see cref="Status"/> becomes
    /// <see cref="DotMatrixLoaderStatus.Error"/> ("Failed" by default).
    /// </summary>
    public static readonly StyledProperty<string> ErrorLabelProperty =
        AvaloniaProperty.Register<DotMatrixLoader, string>(nameof(ErrorLabel), "Failed");

    /// <summary>Accessible name when <see cref="Status"/> is <see cref="DotMatrixLoaderStatus.Idle"/> ("Idle" by default).</summary>
    public static readonly StyledProperty<string> IdleLabelProperty =
        AvaloniaProperty.Register<DotMatrixLoader, string>(nameof(IdleLabel), "Idle");

    /// <summary>
    /// When true, renders the current status label (<see cref="Label"/>, <see cref="SuccessLabel"/>,
    /// <see cref="ErrorLabel"/> or <see cref="IdleLabel"/>) according to <see cref="LabelPlacement"/>. False by
    /// default so the loader stays a pure fixed-size square.
    /// </summary>
    public static readonly StyledProperty<bool> ShowLabelProperty =
        AvaloniaProperty.Register<DotMatrixLoader, bool>(nameof(ShowLabel));

    /// <summary>Where the optional visible status label sits when <see cref="ShowLabel"/> is true.</summary>
    public static readonly StyledProperty<DotMatrixLabelPlacement> LabelPlacementProperty =
        AvaloniaProperty.Register<DotMatrixLoader, DotMatrixLabelPlacement>(nameof(LabelPlacement), DotMatrixLabelPlacement.Bottom);

    /// <summary>
    /// Hides the loader from assistive technology and suppresses live status announcements, for loaders inside a
    /// control or region that already announces its own state.
    /// </summary>
    public static readonly StyledProperty<bool> IsDecorativeProperty =
        AvaloniaProperty.Register<DotMatrixLoader, bool>(nameof(IsDecorative));

    /// <summary>Text brush for the optional visible label (and fallback dot color if <see cref="AccentBrush"/> is null).</summary>
    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<DotMatrixLoader>();

    /// <summary>Font family for the optional visible status label.</summary>
    public static readonly StyledProperty<FontFamily> FontFamilyProperty =
        TextElement.FontFamilyProperty.AddOwner<DotMatrixLoader>();

    /// <summary>Font size for the optional visible status label.</summary>
    public static readonly StyledProperty<double> FontSizeProperty =
        TextElement.FontSizeProperty.AddOwner<DotMatrixLoader>();

    /// <summary>Font weight for the optional visible status label.</summary>
    public static readonly StyledProperty<FontWeight> FontWeightProperty =
        TextElement.FontWeightProperty.AddOwner<DotMatrixLoader>();

    /// <inheritdoc cref="VariantProperty"/>
    public DotMatrixLoaderVariant Variant { get => GetValue(VariantProperty); set => SetValue(VariantProperty, value); }

    /// <inheritdoc cref="StatusProperty"/>
    public DotMatrixLoaderStatus Status { get => GetValue(StatusProperty); set => SetValue(StatusProperty, value); }

    /// <inheritdoc cref="ProgressProperty"/>
    public double? Progress { get => GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }

    /// <inheritdoc cref="SizeProperty"/>
    public double Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    /// <inheritdoc cref="SizePresetProperty"/>
    public DotMatrixLoaderSize SizePreset { get => GetValue(SizePresetProperty); set => SetValue(SizePresetProperty, value); }

    /// <inheritdoc cref="GridSizeProperty"/>
    public int GridSize { get => GetValue(GridSizeProperty); set => SetValue(GridSizeProperty, value); }

    /// <inheritdoc cref="AccentBrushProperty"/>
    public IBrush? AccentBrush { get => GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }

    /// <inheritdoc cref="SuccessBrushProperty"/>
    public IBrush? SuccessBrush { get => GetValue(SuccessBrushProperty); set => SetValue(SuccessBrushProperty, value); }

    /// <inheritdoc cref="ErrorBrushProperty"/>
    public IBrush? ErrorBrush { get => GetValue(ErrorBrushProperty); set => SetValue(ErrorBrushProperty, value); }

    /// <inheritdoc cref="InactiveBrushProperty"/>
    public IBrush? InactiveBrush { get => GetValue(InactiveBrushProperty); set => SetValue(InactiveBrushProperty, value); }

    /// <inheritdoc cref="LabelProperty"/>
    public string Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    /// <inheritdoc cref="SuccessLabelProperty"/>
    public string SuccessLabel { get => GetValue(SuccessLabelProperty); set => SetValue(SuccessLabelProperty, value); }

    /// <inheritdoc cref="ErrorLabelProperty"/>
    public string ErrorLabel { get => GetValue(ErrorLabelProperty); set => SetValue(ErrorLabelProperty, value); }

    /// <inheritdoc cref="IdleLabelProperty"/>
    public string IdleLabel { get => GetValue(IdleLabelProperty); set => SetValue(IdleLabelProperty, value); }

    /// <inheritdoc cref="ShowLabelProperty"/>
    public bool ShowLabel { get => GetValue(ShowLabelProperty); set => SetValue(ShowLabelProperty, value); }

    /// <inheritdoc cref="LabelPlacementProperty"/>
    public DotMatrixLabelPlacement LabelPlacement { get => GetValue(LabelPlacementProperty); set => SetValue(LabelPlacementProperty, value); }

    /// <inheritdoc cref="IsDecorativeProperty"/>
    public bool IsDecorative { get => GetValue(IsDecorativeProperty); set => SetValue(IsDecorativeProperty, value); }

    /// <inheritdoc cref="ForegroundProperty"/>
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    /// <inheritdoc cref="FontFamilyProperty"/>
    public FontFamily FontFamily { get => GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }

    /// <inheritdoc cref="FontSizeProperty"/>
    public double FontSize { get => GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }

    /// <inheritdoc cref="FontWeightProperty"/>
    public FontWeight FontWeight { get => GetValue(FontWeightProperty); set => SetValue(FontWeightProperty, value); }

    #endregion

    #region Events

    /// <summary>
    /// Raised once a resolved state (<see cref="DotMatrixLoaderStatus.Success"/> or
    /// <see cref="DotMatrixLoaderStatus.Error"/>) has finished drawing its glyph, shaking (on error) and taking its tone.
    /// </summary>
    public event EventHandler<DotMatrixLoaderSettledEventArgs>? Settled;

    /// <summary>Raised whenever <see cref="Status"/> changes.</summary>
    public event EventHandler<DotMatrixLoaderStatusChangedEventArgs>? StatusChanged;

    #endregion

    #region Internal token properties

    internal static readonly StyledProperty<double> MinDotRadiusRatioProperty =
        AvaloniaProperty.Register<DotMatrixLoader, double>(nameof(MinDotRadiusRatio), 0.15);

    internal static readonly StyledProperty<double> MaxDotRadiusRatioProperty =
        AvaloniaProperty.Register<DotMatrixLoader, double>(nameof(MaxDotRadiusRatio), 0.34);

    internal static readonly StyledProperty<double> GlyphDotRadiusRatioProperty =
        AvaloniaProperty.Register<DotMatrixLoader, double>(nameof(GlyphDotRadiusRatio), 0.36);

    internal static readonly StyledProperty<double> TrackOpacityProperty =
        AvaloniaProperty.Register<DotMatrixLoader, double>(nameof(TrackOpacity), 0.13);

    internal static readonly StyledProperty<double> LabelGapProperty =
        AvaloniaProperty.Register<DotMatrixLoader, double>(nameof(LabelGap), 8);

    internal double MinDotRadiusRatio { get => GetValue(MinDotRadiusRatioProperty); set => SetValue(MinDotRadiusRatioProperty, value); }
    internal double MaxDotRadiusRatio { get => GetValue(MaxDotRadiusRatioProperty); set => SetValue(MaxDotRadiusRatioProperty, value); }
    internal double GlyphDotRadiusRatio { get => GetValue(GlyphDotRadiusRatioProperty); set => SetValue(GlyphDotRadiusRatioProperty, value); }
    internal double TrackOpacity { get => GetValue(TrackOpacityProperty); set => SetValue(TrackOpacityProperty, value); }
    internal double LabelGap { get => GetValue(LabelGapProperty); set => SetValue(LabelGapProperty, value); }

    #endregion

    private readonly DotMatrixLoaderEngine _engine = new();
    private readonly LiveLoop _loop;
    private LiveLoop? _pulseLoop;
    private double _pulse;

    private ArcMotionLevel _level = ArcMotionLevel.Off;
    private Color _inkColor = Colors.Black;
    private Color _toneFrom = Colors.Black;
    private bool _toneTweening;
    private bool _settledPending;
    private string? _lastAnnouncedName;
    private int? _lastReportedPercent;

    static DotMatrixLoader()
    {
        AffectsMeasure<DotMatrixLoader>(SizeProperty, SizePresetProperty, ShowLabelProperty, LabelPlacementProperty,
            LabelProperty, SuccessLabelProperty, ErrorLabelProperty, IdleLabelProperty,
            LabelGapProperty, FontFamilyProperty, FontSizeProperty, FontWeightProperty);
        AffectsRender<DotMatrixLoader>(ForegroundProperty, AccentBrushProperty, SuccessBrushProperty,
            ErrorBrushProperty, InactiveBrushProperty, GridSizeProperty);
        FocusableProperty.OverrideDefaultValue<DotMatrixLoader>(false);
        IsHitTestVisibleProperty.OverrideDefaultValue<DotMatrixLoader>(false);
        ClipToBoundsProperty.OverrideDefaultValue<DotMatrixLoader>(false);
        AutomationProperties.ControlTypeOverrideProperty.OverrideDefaultValue<DotMatrixLoader>(AutomationControlType.ProgressBar);
    }

    /// <summary>Creates a 7 by 7 dot-matrix loader playing the <see cref="DotMatrixLoaderVariant.Wave"/> pattern.</summary>
    public DotMatrixLoader()
    {
        _loop = new LiveLoop(this, OnFrame);
        ResourcesChanged += (_, _) => RefreshLevel();
        UpdatePseudoClasses();
        UpdateAccessibility(statusChanged: false);
    }

    // Test hooks.
    internal DotMatrixLoaderEngine Engine => _engine;
    internal bool IsLooping => _loop.IsRunning;
    internal bool IsPulsing => _pulseLoop?.IsRunning == true;
    internal double PulseOpacity => IsPulsing ? ArcBusyPulse.Opacity(_pulse) : 1.0;
    internal Color InkColor => _inkColor;

    internal int? ProgressPercent => Progress is double p && double.IsFinite(p)
        ? (int)Math.Round(Math.Clamp(p, 0, 1) * 100.0, MidpointRounding.AwayFromZero)
        : null;

    internal string CurrentStatusText => Status switch
    {
        DotMatrixLoaderStatus.Success => SuccessLabel ?? "Done",
        DotMatrixLoaderStatus.Error => ErrorLabel ?? "Failed",
        DotMatrixLoaderStatus.Idle => IdleLabel ?? "Idle",
        _ => Label ?? "Loading"
    };

    internal string SpokenName => CurrentStatusText;

    internal double EffectiveGridSize
    {
        get
        {
            if (this.IsSet(SizeProperty))
            {
                return Size;
            }
            return SizePreset switch
            {
                DotMatrixLoaderSize.Small => 32,
                DotMatrixLoaderSize.Large => 64,
                DotMatrixLoaderSize.ExtraLarge => 96,
                _ => Size
            };
        }
    }

    /// <summary>Advances the animation engine by <paramref name="seconds"/> as one frame would (for deterministic tests).</summary>
    internal bool Advance(double seconds) => OnFrame(seconds);

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var side = EffectiveGridSize;
        if (!ShowLabel)
        {
            return new Size(side, side);
        }
        EnsureLabelLayout();
        if (_labelLayout is null || _labelLayout.Width <= 0)
        {
            return new Size(side, side);
        }
        var gap = Math.Max(0, LabelGap);
        if (LabelPlacement == DotMatrixLabelPlacement.Right)
        {
            return new Size(side + gap + _labelLayout.Width, Math.Max(side, _labelLayout.Height));
        }
        return new Size(Math.Max(side, _labelLayout.Width), side + gap + _labelLayout.Height);
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        var property = change.Property;

        if (property == VariantProperty || property == StatusProperty || property == ProgressProperty)
        {
            var statusChanged = property == StatusProperty;
            if (statusChanged)
            {
                BeginTone();
                InvalidateLabelLayout();
            }
            if (Animates)
            {
                _engine.TransitionTo(Variant, Status, Progress);
            }
            else
            {
                _engine.Jump(Variant, Status, Progress, false);
            }
            var isResolved = Status is DotMatrixLoaderStatus.Success or DotMatrixLoaderStatus.Error;
            _settledPending = isResolved && (statusChanged || _settledPending);
            if (statusChanged)
            {
                UpdatePseudoClasses();
            }
            if (statusChanged || property == ProgressProperty)
            {
                UpdateAccessibility(statusChanged);
            }
            AfterChange();
            if (statusChanged)
            {
                StatusChanged?.Invoke(this, new DotMatrixLoaderStatusChangedEventArgs(
                    change.GetOldValue<DotMatrixLoaderStatus>(),
                    change.GetNewValue<DotMatrixLoaderStatus>()));
            }
        }
        else if (property == SizePresetProperty)
        {
            UpdatePseudoClasses();
            InvalidateMeasure();
            InvalidateVisual();
        }
        else if (property == GridSizeProperty || property == MinDotRadiusRatioProperty ||
                 property == MaxDotRadiusRatioProperty || property == GlyphDotRadiusRatioProperty ||
                 property == TrackOpacityProperty)
        {
            _engine.SetGeometry(GridSize, MinDotRadiusRatio, MaxDotRadiusRatio, GlyphDotRadiusRatio, TrackOpacity);
            InvalidateVisual();
        }
        else if (property == AccentBrushProperty || property == SuccessBrushProperty ||
                 property == ErrorBrushProperty || property == InactiveBrushProperty ||
                 property == ForegroundProperty)
        {
            UpdateInk();
            InvalidateLabelLayout();
            InvalidateVisual();
        }
        else if (property == LabelProperty || property == SuccessLabelProperty ||
                 property == ErrorLabelProperty || property == IdleLabelProperty ||
                 property == IsDecorativeProperty)
        {
            InvalidateLabelLayout();
            UpdateAccessibility(statusChanged: false);
        }
        else if (property == ShowLabelProperty || property == LabelPlacementProperty ||
                 property == FontFamilyProperty || property == FontSizeProperty ||
                 property == FontWeightProperty || property == LabelGapProperty)
        {
            InvalidateLabelLayout();
            InvalidateMeasure();
            InvalidateVisual();
        }
        else if (property == ArcMotion.LevelProperty)
        {
            RefreshLevel();
        }
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _engine.SetGeometry(GridSize, MinDotRadiusRatio, MaxDotRadiusRatio, GlyphDotRadiusRatio, TrackOpacity);
        RefreshLevel();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _level = ArcMotionLevel.Off;
        _toneTweening = false;
        _engine.Jump(Variant, Status, Progress, false);
        FlushSettled();
        DisposeLabelLayout();
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new DotMatrixLoaderAutomationPeer(this);

    private bool Animates => _level == ArcMotionLevel.Full && this.IsAttachedToVisualTree();

    private void BeginTone()
    {
        _toneFrom = _inkColor;
        _toneTweening = Animates;
    }

    private void RefreshLevel()
    {
        var level = this.IsAttachedToVisualTree() ? ArcMotion.GetEffectiveLevel(this) : ArcMotionLevel.Off;
        if (level == _level)
        {
            UpdateInk();
            UpdateLoop();
            return;
        }
        var wasFull = _level == ArcMotionLevel.Full;
        _level = level;
        if (level == ArcMotionLevel.Full)
        {
            if (!wasFull)
            {
                _engine.Jump(Variant, Status, Progress, true);
            }
        }
        else
        {
            _toneTweening = false;
            _engine.Jump(Variant, Status, Progress, false);
        }
        AfterChange();
    }

    private void AfterChange()
    {
        UpdateInk();
        UpdateLoop();
        if (!Animates)
        {
            FlushSettled();
        }
        InvalidateVisual();
    }

    private void UpdateLoop()
    {
        if (Animates && _engine.NeedsFrames)
        {
            _loop.Start();
        }
        else
        {
            _loop.Stop();
        }

        if (_level == ArcMotionLevel.Reduced && Status == DotMatrixLoaderStatus.Loading)
        {
            if (_pulseLoop is null)
            {
                // Reduced motion freezes the pattern at its representative pose and breathes grid opacity smoothly
                // so ongoing work stays visible; LiveLoop pauses automatically offscreen and when hidden.
                _pulseLoop = new LiveLoop(this, OnPulseFrame) { MinimumLevel = ArcMotionLevel.Reduced };
                _pulseLoop.RunningChanged += _ => InvalidateVisual();
            }
            _pulseLoop.Start();
        }
        else
        {
            _pulseLoop?.Stop();
        }
    }

    private bool OnPulseFrame(double seconds)
    {
        _pulse = ArcBusyPulse.Advance(_pulse, seconds);
        InvalidateVisual();
        return true;
    }

    private bool OnFrame(double seconds)
    {
        var running = _engine.Step(seconds);
        UpdateInk();
        InvalidateVisual();
        if (!_engine.IsSettling)
        {
            FlushSettled();
        }
        return running || _toneTweening;
    }

    private void FlushSettled()
    {
        if (!_settledPending || Status is not (DotMatrixLoaderStatus.Success or DotMatrixLoaderStatus.Error))
        {
            _settledPending = false;
            return;
        }
        _settledPending = false;
        Settled?.Invoke(this, new DotMatrixLoaderSettledEventArgs(Status));
    }

    private void UpdatePseudoClasses()
    {
        var status = Status;
        PseudoClasses.Set(LoadingPseudoClass, status == DotMatrixLoaderStatus.Loading);
        PseudoClasses.Set(SuccessPseudoClass, status == DotMatrixLoaderStatus.Success);
        PseudoClasses.Set(ErrorPseudoClass, status == DotMatrixLoaderStatus.Error);
        PseudoClasses.Set(IdlePseudoClass, status == DotMatrixLoaderStatus.Idle);

        var preset = SizePreset;
        PseudoClasses.Set(SizeSmallPseudoClass, preset == DotMatrixLoaderSize.Small);
        PseudoClasses.Set(SizeLargePseudoClass, preset == DotMatrixLoaderSize.Large);
        PseudoClasses.Set(SizeExtraLargePseudoClass, preset == DotMatrixLoaderSize.ExtraLarge);
    }

    private void UpdateAccessibility(bool statusChanged)
    {
        var decorative = IsDecorative;
        if (decorative)
        {
            AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
            AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Off);
            AutomationProperties.SetName(this, string.Empty);
            AutomationProperties.SetHelpText(this, string.Empty);
            AutomationProperties.SetItemStatus(this, string.Empty);
            _lastAnnouncedName = null;
            _lastReportedPercent = null;
            return;
        }

        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Content);
        var status = Status;
        var isResolved = status is DotMatrixLoaderStatus.Success or DotMatrixLoaderStatus.Error;
        var name = SpokenName;
        var percent = status == DotMatrixLoaderStatus.Loading ? ProgressPercent : null;

        // Loading exposes a ProgressBar role (quiet so pages of loaders stay silent); resolved states switch to
        // an Image role named by SuccessLabel/ErrorLabel with a polite live announcement.
        AutomationProperties.SetControlTypeOverride(this, isResolved ? AutomationControlType.Image : AutomationControlType.ProgressBar);
        AutomationProperties.SetLiveSetting(this, isResolved ? AutomationLiveSetting.Polite : AutomationLiveSetting.Off);
        AutomationProperties.SetName(this, name);

        var helpText = isResolved
            ? name
            : percent.HasValue
                ? $"{percent.Value}%"
                : string.Empty;
        AutomationProperties.SetHelpText(this, helpText);
        AutomationProperties.SetItemStatus(this, helpText);

        if (ControlAutomationPeer.FromElement(this) is DotMatrixLoaderAutomationPeer peer)
        {
            if (isResolved && (statusChanged || !string.Equals(_lastAnnouncedName, name, StringComparison.Ordinal)))
            {
                var oldName = _lastAnnouncedName ?? string.Empty;
                _lastAnnouncedName = name;
                peer.NotifyResolved(oldName, name);
            }
            else if (!isResolved)
            {
                _lastAnnouncedName = null;
            }

            if (percent != _lastReportedPercent)
            {
                var oldPercent = _lastReportedPercent ?? 0;
                _lastReportedPercent = percent;
                if (percent.HasValue)
                {
                    peer.NotifyProgress(oldPercent, percent.Value);
                }
            }
        }
        else
        {
            _lastAnnouncedName = isResolved ? name : null;
            _lastReportedPercent = percent;
        }
    }

    private sealed class DotMatrixLoaderAutomationPeer : ControlAutomationPeer, IRangeValueProvider
    {
        public DotMatrixLoaderAutomationPeer(DotMatrixLoader owner)
            : base(owner)
        {
        }

        private DotMatrixLoader Loader => (DotMatrixLoader)Owner;

        bool IRangeValueProvider.IsReadOnly => true;

        double IRangeValueProvider.Minimum => 0;

        double IRangeValueProvider.Maximum => 100;

        double IRangeValueProvider.Value => Loader.ProgressPercent ?? 0;

        double IRangeValueProvider.SmallChange => 1;

        double IRangeValueProvider.LargeChange => 10;

        void IRangeValueProvider.SetValue(double value)
        {
        }

        protected override AutomationControlType GetAutomationControlTypeCore() =>
            Loader.Status is DotMatrixLoaderStatus.Success or DotMatrixLoaderStatus.Error
                ? AutomationControlType.Image
                : AutomationControlType.ProgressBar;

        protected override bool IsContentElementCore() => !Loader.IsDecorative;

        protected override bool IsControlElementCore() => !Loader.IsDecorative;

        protected override bool IsKeyboardFocusableCore() => false;

        public void NotifyResolved(string oldName, string newName)
        {
            RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, oldName, newName);
            RaisePropertyChangedEvent(AutomationElementIdentifiers.HelpTextProperty, oldName, newName);
        }

        public void NotifyProgress(int oldPercent, int newPercent)
        {
            RaisePropertyChangedEvent(RangeValuePatternIdentifiers.ValueProperty, (double)oldPercent, (double)newPercent);
        }
    }
}
