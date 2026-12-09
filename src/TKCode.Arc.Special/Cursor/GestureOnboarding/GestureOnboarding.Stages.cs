using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Gestures;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// The 10:9 interactive practice stage of <see cref="GestureOnboarding"/>. Coordinates all four live mini-interfaces
/// (inbox swipe, photo album press-and-hold peek, post double-tap heart burst, activity pull-to-refresh), the summary
/// celebration slide, and the translucent animated coach overlay through one shared <see cref="LiveLoop"/> with zero
/// per-frame allocations.
/// </summary>
/// <remarks>
/// Code-driven motion: the carousel depth slide, velocity-preserving swipe throw and gap collapse, radial hold fill and
/// underdamped peek lift, tap-anchored heart burst, rubber-band feed pull with spinning refresh arc, and the seamless
/// coach timeline all run continuously from physics state, which no ControlTheme transition can express.
/// </remarks>
internal sealed partial class GestureOnboardingStageSurface : Control
{
    public static readonly StyledProperty<double> AspectProperty =
        AvaloniaProperty.Register<GestureOnboardingStageSurface, double>(nameof(Aspect), 10.0 / 9.0);

    public static readonly StyledProperty<IBrush?> AccentBrushProperty =
        AvaloniaProperty.Register<GestureOnboardingStageSurface, IBrush?>(nameof(AccentBrush));

    public static readonly StyledProperty<IBrush?> AccentForegroundBrushProperty =
        AvaloniaProperty.Register<GestureOnboardingStageSurface, IBrush?>(nameof(AccentForegroundBrush));

    public static readonly StyledProperty<IBrush?> CardBrushProperty =
        AvaloniaProperty.Register<GestureOnboardingStageSurface, IBrush?>(nameof(CardBrush));

    public static readonly StyledProperty<BoxShadows> CardShadowProperty =
        AvaloniaProperty.Register<GestureOnboardingStageSurface, BoxShadows>(nameof(CardShadow));

    public static readonly StyledProperty<IBrush?> CoachSurfaceBrushProperty =
        AvaloniaProperty.Register<GestureOnboardingStageSurface, IBrush?>(nameof(CoachSurfaceBrush));

    public static readonly StyledProperty<IBrush?> CoachBorderBrushProperty =
        AvaloniaProperty.Register<GestureOnboardingStageSurface, IBrush?>(nameof(CoachBorderBrush));

    public static readonly StyledProperty<IBrush?> BorderBrushProperty =
        AvaloniaProperty.Register<GestureOnboardingStageSurface, IBrush?>(nameof(BorderBrush));

    public static readonly StyledProperty<IBrush?> BorderSubtleBrushProperty =
        AvaloniaProperty.Register<GestureOnboardingStageSurface, IBrush?>(nameof(BorderSubtleBrush));

    public static readonly StyledProperty<IBrush?> SurfaceMutedBrushProperty =
        AvaloniaProperty.Register<GestureOnboardingStageSurface, IBrush?>(nameof(SurfaceMutedBrush));

    public static readonly StyledProperty<IBrush?> ForegroundBrushProperty =
        AvaloniaProperty.Register<GestureOnboardingStageSurface, IBrush?>(nameof(ForegroundBrush));

    public static readonly StyledProperty<IBrush?> TextSecondaryBrushProperty =
        AvaloniaProperty.Register<GestureOnboardingStageSurface, IBrush?>(nameof(TextSecondaryBrush));

    public static readonly StyledProperty<IBrush?> TextMutedBrushProperty =
        AvaloniaProperty.Register<GestureOnboardingStageSurface, IBrush?>(nameof(TextMutedBrush));

    public static readonly StyledProperty<IBrush?> SuccessBrushProperty =
        AvaloniaProperty.Register<GestureOnboardingStageSurface, IBrush?>(nameof(SuccessBrush));

    public static readonly StyledProperty<FontFamily> FontFamilyProperty =
        TextElement.FontFamilyProperty.AddOwner<GestureOnboardingStageSurface>();

    internal const double DesignWidth = 400;
    internal const double DesignHeight = 360;
    internal const double SwipeThreshold = 96;
    internal const double SwipeFlickVelocity = -420;
    internal const double HoldDurationSeconds = 0.60;
    internal const double DoubleTapWindowSeconds = 0.45;
    internal const double DoubleTapKeyboardWindowSeconds = 0.65;
    internal const double DoubleTapMaxDistance = 44;
    internal const double PullRubberDimension = 128;
    internal const double PullThreshold = 52;
    internal const double PullRefreshDuration = 0.68;

    private static readonly SpringSpec s_carouselSpring = ArcMotionPresets.Smooth;
    private static readonly SpringSpec s_snappySpring = ArcMotionPresets.Snappy;
    private static readonly SpringSpec s_peekSpring = SpringSpec.FromVisual(0.38, 0.14);
    private static readonly SpringSpec s_heartSpring = SpringSpec.FromVisual(0.36, 0.28);
    private static readonly SpringSpec s_coachVisSpring = SpringSpec.FromVisual(0.22, 0);
    private static readonly SpringSpec s_returnSpring = SpringSpec.FromPhysical(420, 32);

    private sealed class SlideState
    {
        public GestureKind Gesture;

        // Swipe stage
        public double SwipeX;
        public double SwipeVel;
        public bool SwipeArchived;
        public double SwipeGap;
        public double SwipeGapVel;
        public double SwipeIconPop;
        public double SwipeIconPopVel;
        public bool SwipeWasArmed;

        // Press and hold stage
        public double HoldProgress;
        public double HoldPress;
        public double HoldPressVel;
        public double HoldPeek;
        public double HoldPeekVel;
        public double HoldCheckPop;
        public double HoldCheckPopVel;
        public bool HoldIsPeekOpen;
        public bool HoldCompletedOnce;

        // Double tap stage
        public bool TapLiked;
        public Point TapPoint = new(200, 172);
        public double TapHeartScale;
        public double TapHeartScaleVel;
        public double TapHeartOpacity;
        public double TapHeartFloat;
        public double TapHeartClock = -1;
        public double TapPulse;
        public double TapPulseVel;
        public double TapRipple;
        public double TapRippleClock = -1;

        // Pull to refresh stage
        public double PullY;
        public double PullVel;
        public bool PullRefreshing;
        public double PullRefreshClock;
        public double PullSpinAngle;
        public bool PullRefreshed;
        public double PullNewRow;
        public double PullNewRowVel;
        public double PullArmedPop;
        public double PullArmedPopVel;
        public bool PullWasArmed;

        public void Reset()
        {
            SwipeX = 0;
            SwipeVel = 0;
            SwipeArchived = false;
            SwipeGap = 0;
            SwipeGapVel = 0;
            SwipeIconPop = 0;
            SwipeIconPopVel = 0;
            SwipeWasArmed = false;

            HoldProgress = 0;
            HoldPress = 0;
            HoldPressVel = 0;
            HoldPeek = 0;
            HoldPeekVel = 0;
            HoldCheckPop = 0;
            HoldCheckPopVel = 0;
            HoldIsPeekOpen = false;
            HoldCompletedOnce = false;

            TapLiked = false;
            TapPoint = new Point(200, 172);
            TapHeartScale = 0;
            TapHeartScaleVel = 0;
            TapHeartOpacity = 0;
            TapHeartFloat = 0;
            TapHeartClock = -1;
            TapPulse = 0;
            TapPulseVel = 0;
            TapRipple = 0;
            TapRippleClock = -1;

            PullY = 0;
            PullVel = 0;
            PullRefreshing = false;
            PullRefreshClock = 0;
            PullSpinAngle = 0;
            PullRefreshed = false;
            PullNewRow = 0;
            PullNewRowVel = 0;
            PullArmedPop = 0;
            PullArmedPopVel = 0;
            PullWasArmed = false;
        }
    }

    private readonly LiveLoop _loop;
    private readonly DragTracker _swipeDrag;
    private readonly DragTracker _pullDrag;
    private readonly List<SlideState> _slides = new();
    private readonly LazyFocusRing _focusRing;

    // Reusable arc geometries updated in StepFrame / SyncGeometries (never inside Render).
    private readonly PathGeometry _holdArcGeometry = new();
    private readonly PathFigure _holdArcFigure = new() { IsClosed = false, IsFilled = false };
    private readonly ArcSegment _holdArcSegment = new() { SweepDirection = SweepDirection.Clockwise };
    private double _holdArcValue = double.NaN;
    private double _holdArcStart = -90;

    private readonly PathGeometry _pullArcGeometry = new();
    private readonly PathFigure _pullArcFigure = new() { IsClosed = false, IsFilled = false };
    private readonly ArcSegment _pullArcSegment = new() { SweepDirection = SweepDirection.Clockwise };
    private double _pullArcValue = double.NaN;
    private double _pullArcStart = double.NaN;

    private readonly StagePalette _palette = new();
    private StageTexts? _texts;
    private bool _paletteDirty = true;
    private bool _textsDirty = true;
    private bool _attached;

    // Carousel motion & coach loop state.
    private double _carouselPos;
    private double _carouselVel;
    private int _targetSlideIndex;
    private double _clock;
    private double _coachClock;
    private double _coachVis = 1;
    private double _coachVisVel;
    private double _coachIdleSeconds;
    private bool _coachSuppressed;
    private CoachPose _activeCoachPose = CoachPose.Hidden;
    private double _coachRenderElapsed;

    // Summary celebration state.
    private double _summaryReveal;
    private double _summaryRevealVel;
    private double _summaryCheck;

    // Active gesture tracking.
    private bool _swipeDragging;
    private double _swipeStartOffset;
    private bool _pullDragging;
    private double _pullStartRaw;
    private IPointer? _holdPointer;
    private Key? _holdKey;
    private bool _holdActive;
    private bool _hasLastTap;
    private Point _lastTapPoint;
    private double _lastTapClock;
    private long _lastTapTicks;
    private bool _hasLastKeyTap;
    private double _lastKeyTapClock;
    private long _lastKeyTapTicks;

    static GestureOnboardingStageSurface()
    {
        FocusableProperty.OverrideDefaultValue<GestureOnboardingStageSurface>(true);
        ClipToBoundsProperty.OverrideDefaultValue<GestureOnboardingStageSurface>(false);
        AffectsMeasure<GestureOnboardingStageSurface>(AspectProperty);
        AffectsRender<GestureOnboardingStageSurface>(
            AccentBrushProperty, AccentForegroundBrushProperty, CardBrushProperty, CardShadowProperty,
            CoachSurfaceBrushProperty, CoachBorderBrushProperty, BorderBrushProperty, BorderSubtleBrushProperty,
            SurfaceMutedBrushProperty, ForegroundBrushProperty, TextSecondaryBrushProperty, TextMutedBrushProperty,
            SuccessBrushProperty, FontFamilyProperty);
    }

    public GestureOnboardingStageSurface()
    {
        RenderOptions.SetBitmapInterpolationMode(this, Avalonia.Media.Imaging.BitmapInterpolationMode.LowQuality);
        _holdArcFigure.Segments!.Add(_holdArcSegment);
        _holdArcGeometry.Figures!.Add(_holdArcFigure);
        _pullArcFigure.Segments!.Add(_pullArcSegment);
        _pullArcGeometry.Figures!.Add(_pullArcFigure);

        _focusRing = new LazyFocusRing(
            this,
            GestureOnboardingTokens.Key(GestureOnboardingTokenKind.FocusRingMargin),
            ArcDesignTokenKind.RadiusStep16);
        _focusRing.Attach(AddExtra, RemoveExtra);

        _loop = new LiveLoop(this, StepFrame) { MinimumLevel = ArcMotionLevel.Off, TracksViewport = true };

        _swipeDrag = new DragTracker(this, new DragOptions
        {
            Axis = DragAxis.Horizontal,
            Threshold = 5,
            RejectCrossAxis = true,
            CapturePointer = true
        });
        _swipeDrag.CanBegin = CanBeginSwipe;
        _swipeDrag.Pressed += OnSwipePressed;
        _swipeDrag.Started += OnSwipeStarted;
        _swipeDrag.Moved += OnSwipeMoved;
        _swipeDrag.Completed += OnSwipeCompleted;
        _swipeDrag.Cancelled += OnSwipeCancelled;
        _swipeDrag.Released += OnSwipeReleased;

        _pullDrag = new DragTracker(this, new DragOptions
        {
            Axis = DragAxis.Vertical,
            Threshold = 5,
            RejectCrossAxis = true,
            CapturePointer = true
        });
        _pullDrag.CanBegin = CanBeginPull;
        _pullDrag.Pressed += OnPullPressed;
        _pullDrag.Started += OnPullStarted;
        _pullDrag.Moved += OnPullMoved;
        _pullDrag.Completed += OnPullCompleted;
        _pullDrag.Cancelled += OnPullCancelled;
        _pullDrag.Released += OnPullReleased;
    }

    internal GestureOnboarding? Owner { get; set; }

    public double Aspect { get => GetValue(AspectProperty); set => SetValue(AspectProperty, value); }
    public IBrush? AccentBrush { get => GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }
    public IBrush? AccentForegroundBrush { get => GetValue(AccentForegroundBrushProperty); set => SetValue(AccentForegroundBrushProperty, value); }
    public IBrush? CardBrush { get => GetValue(CardBrushProperty); set => SetValue(CardBrushProperty, value); }
    public BoxShadows CardShadow { get => GetValue(CardShadowProperty); set => SetValue(CardShadowProperty, value); }
    public IBrush? CoachSurfaceBrush { get => GetValue(CoachSurfaceBrushProperty); set => SetValue(CoachSurfaceBrushProperty, value); }
    public IBrush? CoachBorderBrush { get => GetValue(CoachBorderBrushProperty); set => SetValue(CoachBorderBrushProperty, value); }
    public IBrush? BorderBrush { get => GetValue(BorderBrushProperty); set => SetValue(BorderBrushProperty, value); }
    public IBrush? BorderSubtleBrush { get => GetValue(BorderSubtleBrushProperty); set => SetValue(BorderSubtleBrushProperty, value); }
    public IBrush? SurfaceMutedBrush { get => GetValue(SurfaceMutedBrushProperty); set => SetValue(SurfaceMutedBrushProperty, value); }
    public IBrush? ForegroundBrush { get => GetValue(ForegroundBrushProperty); set => SetValue(ForegroundBrushProperty, value); }
    public IBrush? TextSecondaryBrush { get => GetValue(TextSecondaryBrushProperty); set => SetValue(TextSecondaryBrushProperty, value); }
    public IBrush? TextMutedBrush { get => GetValue(TextMutedBrushProperty); set => SetValue(TextMutedBrushProperty, value); }
    public IBrush? SuccessBrush { get => GetValue(SuccessBrushProperty); set => SetValue(SuccessBrushProperty, value); }
    public FontFamily FontFamily { get => GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }

    internal double CarouselPosition => _carouselPos;
    internal double CoachVisibility => _coachVis;
    internal bool IsCoachSuppressed => _coachSuppressed;
    internal bool IsPeekOpen => CurrentSlide() is { Gesture: GestureKind.PressAndHold, HoldIsPeekOpen: true };
    internal double CurrentHoldProgress => CurrentSlide()?.HoldProgress ?? 0;
    internal double CurrentSwipeOffset => CurrentSlide()?.SwipeX ?? 0;
    internal double CurrentPullOffset => CurrentSlide()?.PullY ?? 0;
    internal bool CurrentTapLiked => CurrentSlide()?.TapLiked ?? false;
    internal bool CurrentPullRefreshed => CurrentSlide()?.PullRefreshed ?? false;
    internal bool CurrentSwipeArchived => CurrentSlide()?.SwipeArchived ?? false;

    private bool IsFullMotion => Owner is not null && !Owner.IsPaused && ArcMotion.IsFull(Owner);
    private bool CoachAnimates => IsFullMotion && Owner is { Speed: > 0 };

    private SlideState? CurrentSlide()
    {
        if (Owner is null || Owner.IsCompleted)
        {
            return null;
        }
        var idx = _targetSlideIndex;
        return idx >= 0 && idx < _slides.Count ? _slides[idx] : null;
    }

    internal void SyncSlides(IReadOnlyList<GestureOnboardingStep> visibleSteps, int activeVisibleIndex, bool isCompleted, bool snap)
    {
        while (_slides.Count < visibleSteps.Count)
        {
            _slides.Add(new SlideState());
        }
        if (_slides.Count > visibleSteps.Count)
        {
            _slides.RemoveRange(visibleSteps.Count, _slides.Count - visibleSteps.Count);
        }
        for (var i = 0; i < visibleSteps.Count; i++)
        {
            var slide = _slides[i];
            if (slide.Gesture != visibleSteps[i].Gesture)
            {
                slide.Reset();
                slide.Gesture = visibleSteps[i].Gesture;
            }
            if (visibleSteps[i].IsCompleted)
            {
                EnsureCompletedVisual(slide, snap: true);
            }
        }

        var nextTarget = isCompleted ? visibleSteps.Count : Math.Clamp(activeVisibleIndex, 0, Math.Max(0, visibleSteps.Count - 1));
        var changed = nextTarget != _targetSlideIndex;
        _targetSlideIndex = nextTarget;
        if (snap || !IsFullMotion)
        {
            _carouselPos = _targetSlideIndex;
            _carouselVel = 0;
        }
        if (changed)
        {
            CancelActiveInteraction();
            _coachClock = 0;
            _coachSuppressed = false;
            _coachIdleSeconds = 0;
            if (!isCompleted && nextTarget >= 0 && nextTarget < visibleSteps.Count && !visibleSteps[nextTarget].IsCompleted)
            {
                _coachVis = IsFullMotion ? 0 : 1;
                _coachVisVel = 0;
            }
            else
            {
                _coachVis = 0;
                _coachVisVel = 0;
            }
        }
        if (isCompleted)
        {
            if (snap || !IsFullMotion)
            {
                _summaryReveal = 1;
                _summaryRevealVel = 0;
                _summaryCheck = 1;
            }
            else if (changed)
            {
                _summaryReveal = 0;
                _summaryRevealVel = 0;
                _summaryCheck = 0;
            }
        }
        else
        {
            _summaryReveal = 0;
            _summaryRevealVel = 0;
            _summaryCheck = 0;
        }

        UpdateDragEnablement();
        UpdateActiveCoachPose();
        UpdateArcGeometries();
        Kick();
    }

    internal void ResetAll()
    {
        CancelActiveInteraction();
        for (var i = 0; i < _slides.Count; i++)
        {
            _slides[i].Reset();
        }
        _coachClock = 0;
        _coachSuppressed = false;
        _coachIdleSeconds = 0;
        _coachVis = 1;
        _coachVisVel = 0;
        _summaryReveal = 0;
        _summaryRevealVel = 0;
        _summaryCheck = 0;
        UpdateActiveCoachPose();
        UpdateArcGeometries();
        Kick();
    }

    internal void TriggerCurrentStepSuccess()
    {
        if (CurrentSlide() is not { } slide)
        {
            return;
        }
        CancelActiveInteraction();
        SuppressCoach();
        EnsureCompletedVisual(slide, snap: !IsFullMotion);
        UpdateArcGeometries();
        Kick();
    }

    internal bool ClosePeekIfOpen()
    {
        if (CurrentSlide() is { Gesture: GestureKind.PressAndHold, HoldIsPeekOpen: true } slide)
        {
            slide.HoldIsPeekOpen = false;
            if (!IsFullMotion)
            {
                slide.HoldPeek = 0;
                slide.HoldPeekVel = 0;
            }
            Kick();
            return true;
        }
        return false;
    }

    internal void RefreshAppearance()
    {
        _paletteDirty = true;
        _textsDirty = true;
        UpdateDragEnablement();
        UpdateActiveCoachPose();
        UpdateArcGeometries();
        Kick();
    }

    internal void Step(double seconds)
    {
        if (seconds <= 0 || double.IsNaN(seconds))
        {
            return;
        }
        var remaining = seconds;
        while (remaining > 0)
        {
            var chunk = Math.Min(remaining, 0.05);
            StepFrame(chunk);
            remaining -= chunk;
        }
    }

    private void EnsureCompletedVisual(SlideState slide, bool snap)
    {
        switch (slide.Gesture)
        {
            case GestureKind.Swipe:
                slide.SwipeArchived = true;
                if (snap)
                {
                    slide.SwipeX = -440;
                    slide.SwipeVel = 0;
                    slide.SwipeGap = 1;
                    slide.SwipeGapVel = 0;
                }
                else if (slide.SwipeX > -300)
                {
                    slide.SwipeVel = Math.Min(slide.SwipeVel, -760);
                }
                break;

            case GestureKind.PressAndHold:
                slide.HoldCompletedOnce = true;
                slide.HoldProgress = 1;
                slide.HoldIsPeekOpen = true;
                if (snap)
                {
                    slide.HoldPress = 0;
                    slide.HoldPressVel = 0;
                    slide.HoldPeek = 1;
                    slide.HoldPeekVel = 0;
                    slide.HoldCheckPop = 1;
                    slide.HoldCheckPopVel = 0;
                }
                else
                {
                    slide.HoldCheckPopVel = 3.2;
                }
                break;

            case GestureKind.DoubleTap:
                slide.TapLiked = true;
                slide.TapPoint = new Point(200, 172);
                if (snap)
                {
                    slide.TapHeartScale = 0;
                    slide.TapHeartOpacity = 0;
                    slide.TapHeartClock = -1;
                    slide.TapPulse = 0;
                }
                else
                {
                    StartHeartBurst(slide, slide.TapPoint);
                }
                break;

            case GestureKind.PullToRefresh:
                if (snap)
                {
                    slide.PullRefreshing = false;
                    slide.PullRefreshed = true;
                    slide.PullY = 0;
                    slide.PullVel = 0;
                    slide.PullNewRow = 1;
                    slide.PullNewRowVel = 0;
                }
                else if (!slide.PullRefreshing && !slide.PullRefreshed)
                {
                    slide.PullRefreshing = true;
                    slide.PullRefreshClock = 0;
                    slide.PullY = Math.Max(slide.PullY, 54);
                }
                break;
        }
    }

    private void UpdateDragEnablement()
    {
        var current = CurrentSlide();
        var enabled = Owner is { IsEffectivelyEnabled: true, IsCompleted: false } && current is not null;
        _swipeDrag.IsEnabled = enabled && current is { Gesture: GestureKind.Swipe, SwipeArchived: false };
        _pullDrag.IsEnabled = enabled && current is { Gesture: GestureKind.PullToRefresh, PullRefreshing: false };
    }

    private void CancelActiveInteraction()
    {
        _swipeDrag.Cancel();
        _pullDrag.Cancel();
        _swipeDragging = false;
        _pullDragging = false;
        if (_holdPointer is not null)
        {
            if (ReferenceEquals(_holdPointer.Captured, this))
            {
                _holdPointer.Capture(null);
            }
            _holdPointer = null;
        }
        _holdKey = null;
        _holdActive = false;
    }

    private void SuppressCoach()
    {
        _coachSuppressed = true;
        _coachIdleSeconds = 0;
        if (!IsFullMotion)
        {
            _coachVis = 0;
            _coachVisVel = 0;
        }
    }

    private void BeginCoachCooldown()
    {
        _coachSuppressed = true;
        _coachIdleSeconds = 0;
    }

    private void Kick()
    {
        if (_attached && NeedsLoop())
        {
            _loop.Start();
        }
        InvalidateVisual();
    }

    private bool NeedsLoop()
    {
        if (_holdActive || _swipeDragging || _pullDragging)
        {
            return true;
        }
        if (CurrentSlide() is { PullRefreshing: true })
        {
            return true;
        }
        if (!IsFullMotion)
        {
            return false;
        }
        if (Math.Abs(_carouselPos - _targetSlideIndex) > 0.001 || Math.Abs(_carouselVel) > 0.01)
        {
            return true;
        }
        if (Owner is { IsCompleted: true } && (_summaryCheck < 0.999 || Math.Abs(_summaryReveal - 1) > 0.001))
        {
            return true;
        }
        if (Owner is { IsCompleted: false } && CurrentSlide() is { } slide)
        {
            var stepDone = Owner.IsCurrentStepCompleted;
            if (!stepDone && (CoachAnimates || _coachSuppressed || _coachVis > 0.005))
            {
                return true;
            }
            if (stepDone && _coachVis > 0.005)
            {
                return true;
            }
            if (IsSlideAnimating(slide))
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsSlideAnimating(SlideState slide)
    {
        if (Math.Abs(slide.SwipeVel) > 0.05 || Math.Abs(slide.SwipeGapVel) > 0.01 || Math.Abs(slide.SwipeIconPopVel) > 0.01)
        {
            return true;
        }
        if (slide.SwipeArchived && (slide.SwipeX > -438 || slide.SwipeGap < 0.995))
        {
            return true;
        }
        if (!slide.SwipeArchived && Math.Abs(slide.SwipeX) > 0.2)
        {
            return true;
        }
        if (Math.Abs(slide.HoldPressVel) > 0.01 || Math.Abs(slide.HoldPeekVel) > 0.01 || Math.Abs(slide.HoldCheckPopVel) > 0.01)
        {
            return true;
        }
        if (slide.HoldProgress > 0.001 && !slide.HoldCompletedOnce)
        {
            return true;
        }
        if (slide.TapHeartClock >= 0 || slide.TapRippleClock >= 0 || Math.Abs(slide.TapPulse) > 0.002 || Math.Abs(slide.TapPulseVel) > 0.01)
        {
            return true;
        }
        if (slide.PullRefreshing || Math.Abs(slide.PullY) > 0.2 || Math.Abs(slide.PullVel) > 0.05 ||
            Math.Abs(slide.PullNewRowVel) > 0.01 || Math.Abs(slide.PullArmedPopVel) > 0.01)
        {
            return true;
        }
        if (slide.PullRefreshed && slide.PullNewRow < 0.995)
        {
            return true;
        }
        return false;
    }

    private bool StepFrame(double seconds)
    {
        var dt = Math.Min(seconds, 0.05);
        var full = IsFullMotion;
        _clock += dt;

        // 1. Carousel slide spring.
        StepSpring(in s_carouselSpring, ref _carouselPos, ref _carouselVel, _targetSlideIndex, dt, full);

        // 2. Summary celebration reveal.
        if (Owner is { IsCompleted: true })
        {
            StepSpring(in s_peekSpring, ref _summaryReveal, ref _summaryRevealVel, 1, dt, full);
            _summaryCheck = full ? Math.Min(1, _summaryCheck + (dt * 2.4)) : 1;
        }

        // 3. Coach loop clock & visibility spring.
        var prevPose = _activeCoachPose;
        var prevCoachVis = _coachVis;
        var currentSlide = CurrentSlide();
        var stepDone = Owner?.IsCurrentStepCompleted ?? true;
        var userInteracting = _swipeDragging || _pullDragging || _holdActive || (currentSlide?.PullRefreshing ?? false);

        if (_coachSuppressed && !userInteracting && !stepDone && Owner is { IsCompleted: false })
        {
            _coachIdleSeconds += dt;
            var delay = Math.Max(0, Owner.CoachDelay.TotalSeconds);
            if (_coachIdleSeconds >= delay)
            {
                _coachSuppressed = false;
                _coachClock = 0;
            }
        }

        var coachTargetVis = (!stepDone && !_coachSuppressed && Owner is { IsCompleted: false }) ? 1.0 : 0.0;
        StepSpring(in s_coachVisSpring, ref _coachVis, ref _coachVisVel, coachTargetVis, dt, full);

        if (currentSlide is not null && !stepDone && !_coachSuppressed)
        {
            if (CoachAnimates)
            {
                var speed = Math.Max(0, Owner?.Speed ?? 1);
                _coachClock += dt * speed;
                var dur = LoopDuration(currentSlide.Gesture);
                if (_coachClock >= dur)
                {
                    _coachClock %= dur;
                }
            }
            else
            {
                _coachClock = KeyPoseTime(currentSlide.Gesture);
            }
        }

        UpdateActiveCoachPose();

        // 4. Step physics for every slide (drives swipe, hold, double tap, pull).
        for (var i = 0; i < _slides.Count; i++)
        {
            StepSlide(_slides[i], i, dt, full);
        }

        UpdateArcGeometries();
        var keepRunning = NeedsLoop();
        var idleCoachOnly = keepRunning
            && !userInteracting
            && Math.Abs(_carouselPos - _targetSlideIndex) <= 0.001
            && Math.Abs(_carouselVel) <= 0.01
            && Owner is { IsCompleted: false }
            && !stepDone
            && !_coachSuppressed
            && currentSlide is { SwipeArchived: false, HoldIsPeekOpen: false, TapHeartClock: < 0, TapRippleClock: < 0, PullRefreshing: false, PullRefreshed: false };
        if (idleCoachOnly)
        {
            var poseChanged = _activeCoachPose != prevPose || Math.Abs(_coachVis - prevCoachVis) > 1e-4;
            if (!poseChanged && !IsSlideAnimating(currentSlide!))
            {
                _coachRenderElapsed = 0;
            }
            else
            {
                _coachRenderElapsed += dt;
                var visibilityBoundary = (prevPose.Opacity > 0.005) != (_activeCoachPose.Opacity > 0.005);
                if (visibilityBoundary || _coachRenderElapsed >= 1.0 / 28.0)
                {
                    _coachRenderElapsed = 0;
                    InvalidateVisual();
                }
            }
        }
        else
        {
            _coachRenderElapsed = 0;
            InvalidateVisual();
        }
        return keepRunning;
    }

    private void UpdateActiveCoachPose()
    {
        if (Owner is { IsCompleted: false } && CurrentSlide() is { } slide && _coachVis > 0.005)
        {
            var sampleTime = CoachAnimates ? _coachClock : KeyPoseTime(slide.Gesture);
            _activeCoachPose = SampleCoach(slide.Gesture, sampleTime);
        }
        else
        {
            _activeCoachPose = CoachPose.Hidden;
        }
    }

    private void StepSlide(SlideState slide, int slideIndex, double dt, bool full)
    {
        var isCurrent = Owner is { IsCompleted: false } && slideIndex == _targetSlideIndex;
        switch (slide.Gesture)
        {
            case GestureKind.Swipe:
                StepSwipeSlide(slide, isCurrent, dt, full);
                break;
            case GestureKind.PressAndHold:
                StepHoldSlide(slide, slideIndex, isCurrent, dt, full);
                break;
            case GestureKind.DoubleTap:
                StepDoubleTapSlide(slide, dt, full);
                break;
            case GestureKind.PullToRefresh:
                StepPullSlide(slide, slideIndex, isCurrent, dt, full);
                break;
        }
    }

    private void StepSwipeSlide(SlideState slide, bool isCurrent, double dt, bool full)
    {
        if (slide.SwipeArchived)
        {
            StepSpring(in s_carouselSpring, ref slide.SwipeX, ref slide.SwipeVel, -440, dt, full);
            StepSpring(in s_carouselSpring, ref slide.SwipeGap, ref slide.SwipeGapVel, 1, dt, full);
        }
        else if (!isCurrent || !_swipeDragging)
        {
            var coachX = isCurrent && _coachVis > 0.01 ? _activeCoachPose.SwipeOffset * _coachVis : 0;
            if (isCurrent && _coachVis > 0.01 && Math.Abs(_activeCoachPose.SwipeOffset) > 0.1)
            {
                slide.SwipeX = coachX;
                slide.SwipeVel = 0;
            }
            else
            {
                StepSpring(in s_returnSpring, ref slide.SwipeX, ref slide.SwipeVel, 0, dt, full);
            }
            StepSpring(in s_carouselSpring, ref slide.SwipeGap, ref slide.SwipeGapVel, 0, dt, full);
        }

        var armed = !slide.SwipeArchived && slide.SwipeX <= -SwipeThreshold;
        if (armed && !slide.SwipeWasArmed && full)
        {
            slide.SwipeIconPopVel = 4.2;
        }
        slide.SwipeWasArmed = armed;
        StepSpring(in s_snappySpring, ref slide.SwipeIconPop, ref slide.SwipeIconPopVel, armed ? 1 : 0, dt, full);
    }

    private void StepHoldSlide(SlideState slide, int slideIndex, bool isCurrent, double dt, bool full)
    {
        if (isCurrent && _holdActive && !slide.HoldIsPeekOpen)
        {
            slide.HoldProgress = Math.Min(1, slide.HoldProgress + (dt / HoldDurationSeconds));
            StepSpring(in s_snappySpring, ref slide.HoldPress, ref slide.HoldPressVel, 1, dt, full);
            if (slide.HoldProgress >= 1)
            {
                _holdActive = false;
                if (_holdPointer is not null && ReferenceEquals(_holdPointer.Captured, this))
                {
                    _holdPointer.Capture(null);
                }
                _holdPointer = null;
                _holdKey = null;
                slide.HoldIsPeekOpen = true;
                slide.HoldCompletedOnce = true;
                slide.HoldCheckPopVel = full ? 3.5 : 0;
                SuppressCoach();
                Owner?.NotifyGestureCompleted(slideIndex);
            }
        }
        else
        {
            var coachHold = isCurrent && !slide.HoldCompletedOnce && _coachVis > 0.01 ? _activeCoachPose.HoldProgress * _coachVis : 0;
            var coachPress = isCurrent && !slide.HoldCompletedOnce && _coachVis > 0.01 ? _activeCoachPose.Press * _coachVis : 0;
            if (coachHold > 0.001)
            {
                slide.HoldProgress = coachHold;
            }
            else if (!slide.HoldIsPeekOpen)
            {
                slide.HoldProgress = full ? Math.Max(0, slide.HoldProgress - (dt * 3.6)) : 0;
            }
            StepSpring(in s_snappySpring, ref slide.HoldPress, ref slide.HoldPressVel, coachPress, dt, full);
        }

        var peekTarget = slide.HoldIsPeekOpen ? 1.0 : 0.0;
        StepSpring(in s_peekSpring, ref slide.HoldPeek, ref slide.HoldPeekVel, peekTarget, dt, full);
        var checkTarget = slide.HoldIsPeekOpen ? 1.0 : 0.0;
        StepSpring(in s_snappySpring, ref slide.HoldCheckPop, ref slide.HoldCheckPopVel, checkTarget, dt, full);
    }

    private void StepDoubleTapSlide(SlideState slide, double dt, bool full)
    {
        if (slide.TapHeartClock >= 0)
        {
            slide.TapHeartClock += dt;
            if (full)
            {
                StepSpring(in s_heartSpring, ref slide.TapHeartScale, ref slide.TapHeartScaleVel, 1, dt, true);
                if (slide.TapHeartClock > 0.28)
                {
                    var u = Math.Clamp((slide.TapHeartClock - 0.28) / 0.56, 0, 1);
                    slide.TapHeartFloat = 34 * u * u;
                    slide.TapHeartOpacity = 1 - u;
                    if (u >= 1)
                    {
                        slide.TapHeartClock = -1;
                        slide.TapHeartOpacity = 0;
                    }
                }
                else
                {
                    slide.TapHeartOpacity = 1;
                    slide.TapHeartFloat = 0;
                }
            }
            else
            {
                slide.TapHeartClock = -1;
                slide.TapHeartOpacity = 0;
                slide.TapHeartScale = 0;
            }
        }

        if (slide.TapRippleClock >= 0)
        {
            slide.TapRippleClock += dt;
            slide.TapRipple = Math.Clamp(slide.TapRippleClock / 0.48, 0, 1);
            if (!full || slide.TapRipple >= 1)
            {
                slide.TapRippleClock = -1;
                slide.TapRipple = 0;
            }
        }

        StepSpring(in s_snappySpring, ref slide.TapPulse, ref slide.TapPulseVel, 0, dt, full);
    }

    private void StepPullSlide(SlideState slide, int slideIndex, bool isCurrent, double dt, bool full)
    {
        if (slide.PullRefreshing)
        {
            slide.PullRefreshClock += dt;
            slide.PullSpinAngle = (slide.PullSpinAngle + (360 * 1.45 * dt)) % 360;
            StepSpring(in s_carouselSpring, ref slide.PullY, ref slide.PullVel, 48, dt, full);
            if (!full || slide.PullRefreshClock >= PullRefreshDuration)
            {
                slide.PullRefreshing = false;
                slide.PullRefreshed = true;
                UpdateDragEnablement();
                Owner?.NotifyGestureCompleted(slideIndex);
            }
        }
        else if (!isCurrent || !_pullDragging)
        {
            var coachRaw = isCurrent && !slide.PullRefreshed && _coachVis > 0.01 ? _activeCoachPose.PullRaw * _coachVis : 0;
            if (coachRaw > 0.5)
            {
                slide.PullY = RubberBand.Apply(coachRaw, PullRubberDimension, RubberBand.DefaultFactor);
                slide.PullVel = 0;
            }
            else
            {
                StepSpring(in s_returnSpring, ref slide.PullY, ref slide.PullVel, 0, dt, full);
            }
        }

        var armed = !slide.PullRefreshing && slide.PullY >= PullThreshold;
        if (armed && !slide.PullWasArmed && full)
        {
            slide.PullArmedPopVel = 3.8;
        }
        slide.PullWasArmed = armed;
        StepSpring(in s_snappySpring, ref slide.PullArmedPop, ref slide.PullArmedPopVel, armed ? 1 : 0, dt, full);

        var rowTarget = slide.PullRefreshed ? 1.0 : 0.0;
        StepSpring(in s_carouselSpring, ref slide.PullNewRow, ref slide.PullNewRowVel, rowTarget, dt, full);
    }

    private static void StepSpring(in SpringSpec spec, ref double pos, ref double vel, double target, double dt, bool full)
    {
        if (!full)
        {
            pos = target;
            vel = 0;
            return;
        }
        var (dx, nv) = SpringSolver.Evaluate(in spec, pos - target, vel, dt);
        pos = target + dx;
        vel = nv;
        if (Math.Abs(pos - target) < 0.001 && Math.Abs(vel) < 0.01)
        {
            pos = target;
            vel = 0;
        }
    }

    private void UpdateArcGeometries()
    {
        double holdVal = 0;
        double pullVal = 0;
        double pullStart = -90;
        if (CurrentSlide() is { } slide)
        {
            if (slide.Gesture == GestureKind.PressAndHold)
            {
                holdVal = Math.Clamp(slide.HoldProgress, 0, 1);
            }
            else if (slide.Gesture == GestureKind.PullToRefresh)
            {
                if (slide.PullRefreshing)
                {
                    pullVal = 0.72;
                    pullStart = -90 + slide.PullSpinAngle;
                }
                else
                {
                    pullVal = Math.Clamp(slide.PullY / PullThreshold, 0, 1);
                    pullStart = -90 + (pullVal * 90);
                }
            }
        }
        UpdateUnitArc(_holdArcFigure, _holdArcSegment, 23, holdVal, -90, ref _holdArcValue, ref _holdArcStart);
        UpdateUnitArc(_pullArcFigure, _pullArcSegment, 10, pullVal, pullStart, ref _pullArcValue, ref _pullArcStart);
    }

    private static void UpdateUnitArc(
        PathFigure figure,
        ArcSegment segment,
        double radius,
        double value,
        double startDeg,
        ref double cachedValue,
        ref double cachedStart)
    {
        var clamped = Math.Clamp(value, 0, 0.999);
        if (Math.Abs(clamped - cachedValue) < 0.0005 && Math.Abs(startDeg - cachedStart) < 0.1)
        {
            return;
        }
        cachedValue = clamped;
        cachedStart = startDeg;
        if (clamped <= 0.001)
        {
            return;
        }
        var from = startDeg * Math.PI / 180.0;
        var to = (startDeg + (clamped * 360.0)) * Math.PI / 180.0;
        figure.StartPoint = new Point(radius * Math.Cos(from), radius * Math.Sin(from));
        segment.Point = new Point(radius * Math.Cos(to), radius * Math.Sin(to));
        segment.Size = new Size(radius, radius);
        segment.IsLargeArc = clamped > 0.5;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        _paletteDirty = true;
        _textsDirty = true;
        UpdateActiveCoachPose();
        UpdateArcGeometries();
        Kick();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        CancelActiveInteraction();
        _loop.Stop();
        _texts?.Dispose();
        _texts = null;
        _textsDirty = true;
        DisposeCardShadowCache();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        var p = change.Property;
        if (p == AccentBrushProperty || p == AccentForegroundBrushProperty || p == CardBrushProperty ||
            p == CoachSurfaceBrushProperty || p == CoachBorderBrushProperty || p == BorderBrushProperty ||
            p == BorderSubtleBrushProperty || p == SurfaceMutedBrushProperty || p == ForegroundBrushProperty ||
            p == TextSecondaryBrushProperty || p == TextMutedBrushProperty || p == SuccessBrushProperty ||
            p == ThemeVariantScope.ActualThemeVariantProperty)
        {
            _paletteDirty = true;
            _textsDirty = true;
        }
        else if (p == CardShadowProperty)
        {
            _cardShadowVersion++;
        }
        else if (p == FontFamilyProperty)
        {
            _textsDirty = true;
        }
    }
}
