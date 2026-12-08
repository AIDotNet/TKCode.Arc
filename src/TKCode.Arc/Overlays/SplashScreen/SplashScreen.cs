using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Media;
using Avalonia.Threading;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

/// <summary>Visual transition played when a <see cref="SplashScreen"/> enters or exits.</summary>
public enum SplashTransition
{
    /// <summary>Instant show or hide with no animation.</summary>
    None,

    /// <summary>Opacity crossfade only.</summary>
    Fade,

    /// <summary>Opacity fade combined with a subtle scale reveal (degrades to Fade under Reduced motion).</summary>
    ScaleFade,

    /// <summary>Opacity fade combined with a gentle upward lift (degrades to Fade under Reduced motion).</summary>
    SlideUp
}

/// <summary>
/// A launch screen overlay shown while an application initializes, supporting brand content, title, subtitle, live
/// status text, determinate or indeterminate progress, minimum display duration, optional auto-close timer, and
/// configurable enter/exit transitions that honor <see cref="ArcMotionLevel"/>.
/// <para>
/// Place it above the main content inside a root <see cref="Panel"/> (or beside <see cref="TKCode.Arc.Primitives.ArcOverlayHost"/>)
/// for a cross-platform, flicker-free launch reveal across desktop, mobile and browser.
/// </para>
/// </summary>
[TemplatePart(SurfacePart, typeof(Border))]
[PseudoClasses(OpenPseudoClass, ClosingPseudoClass, DeterminatePseudoClass)]
public class SplashScreen : ContentControl
{
    public const string SurfacePart = "PART_Surface";

    /// <summary>Set while <see cref="IsOpen"/> is true.</summary>
    public const string OpenPseudoClass = ":open";

    /// <summary>Set while the exit transition is playing.</summary>
    public const string ClosingPseudoClass = ":closing";

    /// <summary>Set when <see cref="Progress"/> has a numeric value (determinate mode).</summary>
    public const string DeterminatePseudoClass = ":determinate";

    /// <summary>Whether the splash screen is open (two-way, default true).</summary>
    public static readonly StyledProperty<bool> IsOpenProperty =
        AvaloniaProperty.Register<SplashScreen, bool>(nameof(IsOpen), true, defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Primary product or application title shown beneath <c>Content</c>.</summary>
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<SplashScreen, string?>(nameof(Title));

    /// <summary>Secondary tagline shown beneath <see cref="Title"/>.</summary>
    public static readonly StyledProperty<string?> SubtitleProperty =
        AvaloniaProperty.Register<SplashScreen, string?>(nameof(Subtitle));

    /// <summary>Live loading status text (for example "Loading workspace...").</summary>
    public static readonly StyledProperty<string?> StatusTextProperty =
        AvaloniaProperty.Register<SplashScreen, string?>(nameof(StatusText));

    /// <summary>Optional footer anchored at the bottom of the splash screen (version, copyright).</summary>
    public static readonly StyledProperty<object?> FooterProperty =
        AvaloniaProperty.Register<SplashScreen, object?>(nameof(Footer));

    /// <summary>
    /// Optional completion percentage in the range 0–100. Null (default) shows an indeterminate spinner when
    /// <see cref="ShowProgress"/> is true.
    /// </summary>
    public static readonly StyledProperty<double?> ProgressProperty =
        AvaloniaProperty.Register<SplashScreen, double?>(nameof(Progress));

    /// <summary>Whether the progress indicator (spinner or ring) is visible (default true).</summary>
    public static readonly StyledProperty<bool> ShowProgressProperty =
        AvaloniaProperty.Register<SplashScreen, bool>(nameof(ShowProgress), true);

    /// <summary>Transition used when the splash screen enters (default <see cref="SplashTransition.Fade"/>).</summary>
    public static readonly StyledProperty<SplashTransition> EnterTransitionProperty =
        AvaloniaProperty.Register<SplashScreen, SplashTransition>(nameof(EnterTransition), SplashTransition.Fade);

    /// <summary>Transition used when the splash screen exits (default <see cref="SplashTransition.ScaleFade"/>).</summary>
    public static readonly StyledProperty<SplashTransition> ExitTransitionProperty =
        AvaloniaProperty.Register<SplashScreen, SplashTransition>(nameof(ExitTransition), SplashTransition.ScaleFade);

    /// <summary>Duration of the entrance transition (default 240 ms).</summary>
    public static readonly StyledProperty<TimeSpan> EnterDurationProperty =
        AvaloniaProperty.Register<SplashScreen, TimeSpan>(nameof(EnterDuration), ArcMotionPresets.Standard);

    /// <summary>Duration of the exit transition (default 320 ms).</summary>
    public static readonly StyledProperty<TimeSpan> ExitDurationProperty =
        AvaloniaProperty.Register<SplashScreen, TimeSpan>(nameof(ExitDuration), TimeSpan.FromMilliseconds(320));

    /// <summary>
    /// Minimum time the splash screen remains open before playing its exit transition (default 0). Prevents a brief
    /// flash when startup completes almost instantaneously.
    /// </summary>
    public static readonly StyledProperty<TimeSpan> MinimumDurationProperty =
        AvaloniaProperty.Register<SplashScreen, TimeSpan>(nameof(MinimumDuration), TimeSpan.Zero);

    /// <summary>Optional duration after which the splash screen closes automatically (null disables auto-close).</summary>
    public static readonly StyledProperty<TimeSpan?> AutoCloseAfterProperty =
        AvaloniaProperty.Register<SplashScreen, TimeSpan?>(nameof(AutoCloseAfter));

    /// <summary>
    /// When true (default), blocks pointer hit-testing to underlying content while open; immediately releases input
    /// once closing begins so the revealed application feels responsive.
    /// </summary>
    public static readonly StyledProperty<bool> BlocksInputProperty =
        AvaloniaProperty.Register<SplashScreen, bool>(nameof(BlocksInput), true);

    internal static readonly DirectProperty<SplashScreen, double> NormalizedProgressProperty =
        AvaloniaProperty.RegisterDirect<SplashScreen, double>(nameof(NormalizedProgress), o => o.NormalizedProgress);

    internal static readonly DirectProperty<SplashScreen, bool> IsIndeterminateProperty =
        AvaloniaProperty.RegisterDirect<SplashScreen, bool>(nameof(IsIndeterminate), o => o.IsIndeterminate);

    internal static readonly StyledProperty<double> EnterScaleProperty =
        AvaloniaProperty.Register<SplashScreen, double>(nameof(EnterScale), 0.96);

    internal static readonly StyledProperty<double> ExitScaleProperty =
        AvaloniaProperty.Register<SplashScreen, double>(nameof(ExitScale), 1.04);

    internal static readonly StyledProperty<double> SlideOffsetProperty =
        AvaloniaProperty.Register<SplashScreen, double>(nameof(SlideOffset), 24);

    /// <inheritdoc cref="IsOpenProperty"/>
    public bool IsOpen
    {
        get => GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    /// <inheritdoc cref="TitleProperty"/>
    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <inheritdoc cref="SubtitleProperty"/>
    public string? Subtitle
    {
        get => GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    /// <inheritdoc cref="StatusTextProperty"/>
    public string? StatusText
    {
        get => GetValue(StatusTextProperty);
        set => SetValue(StatusTextProperty, value);
    }

    /// <inheritdoc cref="FooterProperty"/>
    public object? Footer
    {
        get => GetValue(FooterProperty);
        set => SetValue(FooterProperty, value);
    }

    /// <inheritdoc cref="ProgressProperty"/>
    public double? Progress
    {
        get => GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    /// <inheritdoc cref="ShowProgressProperty"/>
    public bool ShowProgress
    {
        get => GetValue(ShowProgressProperty);
        set => SetValue(ShowProgressProperty, value);
    }

    /// <inheritdoc cref="EnterTransitionProperty"/>
    public SplashTransition EnterTransition
    {
        get => GetValue(EnterTransitionProperty);
        set => SetValue(EnterTransitionProperty, value);
    }

    /// <inheritdoc cref="ExitTransitionProperty"/>
    public SplashTransition ExitTransition
    {
        get => GetValue(ExitTransitionProperty);
        set => SetValue(ExitTransitionProperty, value);
    }

    /// <inheritdoc cref="EnterDurationProperty"/>
    public TimeSpan EnterDuration
    {
        get => GetValue(EnterDurationProperty);
        set => SetValue(EnterDurationProperty, value);
    }

    /// <inheritdoc cref="ExitDurationProperty"/>
    public TimeSpan ExitDuration
    {
        get => GetValue(ExitDurationProperty);
        set => SetValue(ExitDurationProperty, value);
    }

    /// <inheritdoc cref="MinimumDurationProperty"/>
    public TimeSpan MinimumDuration
    {
        get => GetValue(MinimumDurationProperty);
        set => SetValue(MinimumDurationProperty, value);
    }

    /// <inheritdoc cref="AutoCloseAfterProperty"/>
    public TimeSpan? AutoCloseAfter
    {
        get => GetValue(AutoCloseAfterProperty);
        set => SetValue(AutoCloseAfterProperty, value);
    }

    /// <inheritdoc cref="BlocksInputProperty"/>
    public bool BlocksInput
    {
        get => GetValue(BlocksInputProperty);
        set => SetValue(BlocksInputProperty, value);
    }

    private double _normalizedProgress;
    internal double NormalizedProgress
    {
        get => _normalizedProgress;
        private set => SetAndRaise(NormalizedProgressProperty, ref _normalizedProgress, value);
    }

    private bool _isIndeterminate = true;
    internal bool IsIndeterminate
    {
        get => _isIndeterminate;
        private set => SetAndRaise(IsIndeterminateProperty, ref _isIndeterminate, value);
    }

    internal double EnterScale { get => GetValue(EnterScaleProperty); set => SetValue(EnterScaleProperty, value); }
    internal double ExitScale { get => GetValue(ExitScaleProperty); set => SetValue(ExitScaleProperty, value); }
    internal double SlideOffset { get => GetValue(SlideOffsetProperty); set => SetValue(SlideOffsetProperty, value); }

    /// <summary>Raised when the splash screen becomes open.</summary>
    public event EventHandler? Opened;

    /// <summary>Raised when the splash screen begins closing.</summary>
    public event EventHandler? Closing;

    /// <summary>Raised after the exit transition finishes and the splash screen is hidden.</summary>
    public event EventHandler? Closed;

    /// <summary>Monotonic millisecond clock (overridable in tests).</summary>
    internal Func<long> Clock { get; set; } = static () => Environment.TickCount64;

    private Border? _surface;
    // Code-driven motion: exit must wait for MinimumDuration, choose transform by SplashTransition enum,
    // and hide the overlay / raise Closed only after the exit animation completes.
    private MotionValue<double>? _opacity;
    private MotionValue<double>? _motionProgress;
    private readonly MatrixTransform _transform = new();
    private DispatcherTimer? _autoCloseTimer;
    private DispatcherTimer? _minDurationTimer;
    private SplashTransition _activeTransition = SplashTransition.None;
    private bool _activeIsEnter;
    private long _openedAt;
    private int _generation;
    private int _minDurationGeneration;
    private bool _isClosing;
    private bool _usingControlOpacityFallback;

    public SplashScreen()
    {
        PseudoClasses.Set(OpenPseudoClass, true);
        SyncProgress();
    }

    /// <summary>Opens the splash screen.</summary>
    public void Show() => SetCurrentValue(IsOpenProperty, true);

    /// <summary>Closes the splash screen (honoring <see cref="MinimumDuration"/> and <see cref="ExitTransition"/>).</summary>
    public void Close() => SetCurrentValue(IsOpenProperty, false);

    /// <summary>
    /// Keeps the splash screen open until <paramref name="initializationTask"/> completes, then closes it
    /// (still honoring <see cref="MinimumDuration"/>).
    /// </summary>
    public async Task DismissWhenAsync(Task initializationTask)
    {
        ArgumentNullException.ThrowIfNull(initializationTask);
        try
        {
            await initializationTask;
        }
        finally
        {
            if (Dispatcher.UIThread.CheckAccess())
            {
                Close();
            }
            else
            {
                await Dispatcher.UIThread.InvokeAsync(Close);
            }
        }
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _surface = e.NameScope.Find<Border>(SurfacePart);
        if (_surface is not null)
        {
            _surface.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
            _surface.RenderTransform = _transform;
        }
        if (IsOpen)
        {
            if (_opacity is not null)
            {
                // EnterCore already ran (e.g. Show() was called before the template first applied); sync the surface
                // without cancelling the running enter animation or resetting AutoCloseAfter.
                ApplyVisualState();
            }
            else
            {
                EnterCore(animate: false);
            }
        }
        else
        {
            HideImmediate();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (IsOpen)
        {
            _openedAt = Clock();
            ScheduleAutoClose();
            EnterCore(animate: EnterTransition != SplashTransition.None);
        }
        else
        {
            HideImmediate();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        StopTimers();
        _generation++;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsOpenProperty)
        {
            var open = change.GetNewValue<bool>();
            PseudoClasses.Set(OpenPseudoClass, open);
            if (open)
            {
                _openedAt = Clock();
                ScheduleAutoClose();
                EnterCore(animate: IsLoaded && EnterTransition != SplashTransition.None);
                Opened?.Invoke(this, EventArgs.Empty);
            }
            else if (!this.IsAttachedToVisualTree() && _surface is null)
            {
                HideImmediate();
            }
            else
            {
                BeginClose();
            }
        }
        else if (change.Property == ProgressProperty)
        {
            SyncProgress();
        }
        else if (change.Property == AutoCloseAfterProperty)
        {
            if (IsOpen && this.IsAttachedToVisualTree())
            {
                ScheduleAutoClose();
            }
        }
        else if (change.Property == BlocksInputProperty && IsOpen && !_isClosing)
        {
            IsHitTestVisible = BlocksInput;
        }
    }

    private void SyncProgress()
    {
        var value = Progress;
        IsIndeterminate = value is null;
        NormalizedProgress = value is { } v ? Math.Clamp(v, 0, 100) / 100.0 : 0;
        PseudoClasses.Set(DeterminatePseudoClass, value is not null);
    }

    private void ScheduleAutoClose()
    {
        _autoCloseTimer?.Stop();
        if (AutoCloseAfter is not { } delay)
        {
            return;
        }
        if (delay <= TimeSpan.Zero)
        {
            Close();
            return;
        }
        _autoCloseTimer ??= CreateOneShotTimer(Close);
        _autoCloseTimer.Interval = delay;
        _autoCloseTimer.Start();
    }

    private void EnterCore(bool animate)
    {
        StopTimers();
        _generation++;
        _isClosing = false;
        PseudoClasses.Set(ClosingPseudoClass, false);
        IsVisible = true;
        IsHitTestVisible = BlocksInput;
        if (this.IsAttachedToVisualTree())
        {
            ScheduleAutoClose();
        }
        var level = ArcMotion.GetEffectiveLevel(this);
        var transition = EnterTransition;
        var shouldAnimate = animate && transition != SplashTransition.None && level != ArcMotionLevel.Off && EnterDuration > TimeSpan.Zero;
        _activeTransition = transition;
        _activeIsEnter = true;
        EnsureMotionValues();
        if (!shouldAnimate)
        {
            _opacity!.Jump(1);
            _motionProgress!.Jump(1);
            ApplyVisualState();
            return;
        }
        var duration = level == ArcMotionLevel.Reduced ? MinDuration(EnterDuration, ArcMotionPresets.Fast) : EnterDuration;
        _opacity!.Jump(0);
        _motionProgress!.Jump(0);
        ApplyVisualState();
        var spec = MotionSpec.Tween(duration, ArcEasings.Enter);
        _ = _opacity.AnimateTo(1, spec);
        _ = _motionProgress.AnimateTo(1, spec);
    }

    private void BeginClose()
    {
        _autoCloseTimer?.Stop();
        _minDurationTimer?.Stop();
        if (!IsVisible)
        {
            return;
        }
        var remaining = RemainingMinimumDuration();
        if (remaining > TimeSpan.Zero && this.IsAttachedToVisualTree() && ArcMotion.GetEffectiveLevel(this) != ArcMotionLevel.Off)
        {
            _minDurationGeneration = ++_generation;
            _minDurationTimer ??= CreateOneShotTimer(() =>
            {
                if (_minDurationGeneration == _generation && !IsOpen)
                {
                    StartExitAnimation();
                }
            });
            _minDurationTimer.Interval = remaining;
            _minDurationTimer.Start();
            return;
        }
        StartExitAnimation();
    }

    private void StartExitAnimation()
    {
        if (!IsVisible)
        {
            return;
        }
        _isClosing = true;
        PseudoClasses.Set(ClosingPseudoClass, true);
        // Release input immediately so the revealed application can respond during the fade.
        IsHitTestVisible = false;
        Closing?.Invoke(this, EventArgs.Empty);

        var level = ArcMotion.GetEffectiveLevel(this);
        var transition = ExitTransition;
        if (transition == SplashTransition.None || level == ArcMotionLevel.Off || ExitDuration <= TimeSpan.Zero || !this.IsAttachedToVisualTree())
        {
            FinishExit();
            return;
        }
        var generation = ++_generation;
        _activeTransition = transition;
        _activeIsEnter = false;
        EnsureMotionValues();
        var duration = level == ArcMotionLevel.Reduced ? MinDuration(ExitDuration, ArcMotionPresets.Fast) : ExitDuration;
        var spec = MotionSpec.Tween(duration, ArcEasings.Exit);
        _motionProgress!.Jump(0);
        _ = _motionProgress.AnimateTo(1, spec);
        var task = _opacity!.AnimateTo(0, spec);
        if (task.IsCompleted)
        {
            FinishExit();
        }
        else
        {
            _ = FinishWhenDoneAsync(task, generation);
        }
    }

    private async Task FinishWhenDoneAsync(Task<bool> task, int generation)
    {
        var completed = await task;
        if (completed && generation == _generation && _isClosing)
        {
            FinishExit();
        }
    }

    private void FinishExit()
    {
        StopTimers();
        _generation++;
        _isClosing = false;
        PseudoClasses.Set(ClosingPseudoClass, false);
        IsHitTestVisible = false;
        IsVisible = false;
        _opacity?.Jump(0);
        _motionProgress?.Jump(1);
        ApplyVisualState();
        Closed?.Invoke(this, EventArgs.Empty);
    }

    private void HideImmediate()
    {
        StopTimers();
        _generation++;
        _isClosing = false;
        PseudoClasses.Set(ClosingPseudoClass, false);
        IsHitTestVisible = false;
        IsVisible = false;
        _opacity?.Jump(0);
        _motionProgress?.Jump(1);
        ApplyVisualState();
    }

    private TimeSpan RemainingMinimumDuration()
    {
        if (MinimumDuration <= TimeSpan.Zero || _openedAt <= 0)
        {
            return TimeSpan.Zero;
        }
        var elapsed = TimeSpan.FromMilliseconds(Math.Max(0, Clock() - _openedAt));
        var remaining = MinimumDuration - elapsed;
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    private void EnsureMotionValues()
    {
        if (_opacity is null)
        {
            _opacity = new MotionValue<double>(this, 1, MotionVectors.Double);
            _opacity.Changed += _ => ApplyVisualState();
        }
        if (_motionProgress is null)
        {
            _motionProgress = new MotionValue<double>(this, 1, MotionVectors.Double);
            _motionProgress.Changed += _ => ApplyVisualState();
        }
    }

    private void ApplyVisualState()
    {
        var opacity = Math.Clamp(_opacity?.Value ?? (IsOpen ? 1 : 0), 0, 1);
        var t = Math.Clamp(_motionProgress?.Value ?? 1, 0, 1);
        var allowSpatial = ArcMotion.GetEffectiveLevel(this) == ArcMotionLevel.Full;
        if (_surface is null)
        {
            _usingControlOpacityFallback = true;
            Opacity = opacity;
            return;
        }
        if (_usingControlOpacityFallback)
        {
            _usingControlOpacityFallback = false;
            Opacity = 1;
        }
        _surface.Opacity = opacity;
        if (!allowSpatial || _activeTransition is SplashTransition.None or SplashTransition.Fade)
        {
            _transform.Matrix = Matrix.Identity;
            return;
        }
        if (_activeTransition == SplashTransition.ScaleFade)
        {
            var scale = _activeIsEnter
                ? EnterScale + (1.0 - EnterScale) * t
                : 1.0 + (ExitScale - 1.0) * t;
            _transform.Matrix = Matrix.CreateScale(scale, scale);
        }
        else if (_activeTransition == SplashTransition.SlideUp)
        {
            var dy = _activeIsEnter
                ? SlideOffset * (1.0 - t)
                : -SlideOffset * t;
            _transform.Matrix = Matrix.CreateTranslation(0, dy);
        }
    }

    private void StopTimers()
    {
        _autoCloseTimer?.Stop();
        _minDurationTimer?.Stop();
    }

    private static TimeSpan MinDuration(TimeSpan a, TimeSpan b) => a < b ? a : b;

    private static DispatcherTimer CreateOneShotTimer(Action callback)
    {
        var timer = new DispatcherTimer(DispatcherPriority.Normal);
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            callback();
        };
        return timer;
    }
}
