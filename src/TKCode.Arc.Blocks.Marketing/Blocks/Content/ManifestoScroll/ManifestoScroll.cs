using System.Collections.Specialized;
using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// A large-type editorial manifesto whose words glide into place and illuminate sentence by sentence as the user
/// scrolls or scrubs <see cref="Progress"/>, locking completed sentences into crisp ink while preserving marked accent
/// phrases, and culminating in a calligraphic handwritten signature that draws itself along its stroke length.
/// <para>
/// Place inside an ancestor <see cref="ScrollViewer"/> with <see cref="TracksScroll"/> enabled to drive progress
/// automatically from scroll position (pinning the stage smoothly when the block is taller than the viewport), or use
/// standalone with mouse wheel, keyboard arrows, interactive progress rail scrubbing, or two-way <see cref="Progress"/>
/// binding.
/// </para>
/// <code>
/// &lt;arc:ManifestoScroll Label="Manifesto" AuthorName="Elena Vance" AuthorRole="Founder" /&gt;
/// </code>
/// </summary>
[TemplatePart(RootPart, typeof(Panel))]
[TemplatePart(SurfacePart, typeof(ManifestoScrollSurface))]
[PseudoClasses(CompactPseudoClass, CompletePseudoClass, NoRailPseudoClass)]
public partial class ManifestoScroll : TemplatedControl
{
    /// <summary>Template part name for the unclipped root panel that hosts the focus ring.</summary>
    public const string RootPart = "PART_Root";

    /// <summary>Template part name for the custom-drawn editorial typography and signature surface.</summary>
    public const string SurfacePart = "PART_Surface";

    /// <summary>Applied while the block width is narrower than the compact threshold.</summary>
    public const string CompactPseudoClass = ":compact";

    /// <summary>Applied once the signature stroke has completed drawing.</summary>
    public const string CompletePseudoClass = ":complete";

    /// <summary>Applied while <see cref="ShowProgressRail"/> is <c>false</c>.</summary>
    public const string NoRailPseudoClass = ":no-rail";

    /// <summary>
    /// The sentences of the manifesto in reading order. When <c>null</c>, built-in sample editorial sentences are shown;
    /// an explicitly empty list renders an empty state.
    /// </summary>
    public static readonly StyledProperty<IList<ManifestoSentence>?> SentencesProperty =
        AvaloniaProperty.Register<ManifestoScroll, IList<ManifestoSentence>?>(nameof(Sentences));

    /// <summary>
    /// Reading progress from <c>0</c> (beginning) to <c>1</c> (all sentences locked and signature fully drawn).
    /// Supports two-way binding and can be driven either automatically by an ancestor <see cref="ScrollViewer"/> or
    /// controlled directly in previews, sliders and tests.
    /// </summary>
    public static readonly StyledProperty<double> ProgressProperty =
        AvaloniaProperty.Register<ManifestoScroll, double>(
            nameof(Progress),
            0.0,
            defaultBindingMode: BindingMode.TwoWay,
            coerce: static (_, value) => double.IsFinite(value) ? Math.Clamp(value, 0.0, 1.0) : 0.0);

    /// <summary>
    /// Whether an ancestor <see cref="ScrollViewer"/>'s scroll offset automatically drives <see cref="Progress"/>
    /// (default <c>true</c>). Set to <c>false</c> to drive <see cref="Progress"/> strictly via binding, rail or keyboard.
    /// </summary>
    public static readonly StyledProperty<bool> TracksScrollProperty =
        AvaloniaProperty.Register<ManifestoScroll, bool>(nameof(TracksScroll), true);

    /// <summary>The signatory's name displayed beneath the drawn signature.</summary>
    public static readonly StyledProperty<string?> AuthorNameProperty =
        AvaloniaProperty.Register<ManifestoScroll, string?>(nameof(AuthorName), ManifestoScrollDefaults.DefaultAuthorName);

    /// <summary>The signatory's role or organization displayed beneath <see cref="AuthorName"/>.</summary>
    public static readonly StyledProperty<string?> AuthorRoleProperty =
        AvaloniaProperty.Register<ManifestoScroll, string?>(nameof(AuthorRole), ManifestoScrollDefaults.DefaultAuthorRole);

    /// <summary>
    /// SVG path data (<c>M</c>, <c>L</c>, <c>C</c>, <c>S</c>, <c>Q</c>, <c>T</c>, <c>A</c>, <c>Z</c>) for the
    /// handwritten signature that draws progressively once the final sentence locks.
    /// </summary>
    public static readonly StyledProperty<string?> SignaturePathProperty =
        AvaloniaProperty.Register<ManifestoScroll, string?>(nameof(SignaturePath), ManifestoScrollDefaults.DefaultSignaturePath);

    /// <summary>Whether the interactive vertical sentence progress rail is shown on the trailing edge (default <c>true</c>).</summary>
    public static readonly StyledProperty<bool> ShowProgressRailProperty =
        AvaloniaProperty.Register<ManifestoScroll, bool>(nameof(ShowProgressRail), true);

    /// <summary>Optional eyebrow label shown above the manifesto (default <c>"Manifesto"</c>); null or empty hides it.</summary>
    public static readonly StyledProperty<string?> LabelProperty =
        AvaloniaProperty.Register<ManifestoScroll, string?>(nameof(Label), ManifestoScrollDefaults.DefaultLabel);

    /// <summary>The zero-based index of the currently active visible sentence, or <c>-1</c> when no sentences are visible.</summary>
    public static readonly DirectProperty<ManifestoScroll, int> ActiveSentenceIndexProperty =
        AvaloniaProperty.RegisterDirect<ManifestoScroll, int>(nameof(ActiveSentenceIndex), o => o.ActiveSentenceIndex);

    /// <summary>The number of visible sentences currently locked at full contrast.</summary>
    public static readonly DirectProperty<ManifestoScroll, int> LockedSentenceCountProperty =
        AvaloniaProperty.RegisterDirect<ManifestoScroll, int>(nameof(LockedSentenceCount), o => o.LockedSentenceCount);

    /// <summary>Whether the handwritten signature stroke has finished drawing.</summary>
    public static readonly DirectProperty<ManifestoScroll, bool> IsSignatureCompleteProperty =
        AvaloniaProperty.RegisterDirect<ManifestoScroll, bool>(nameof(IsSignatureComplete), o => o.IsSignatureComplete);

    /// <summary>Raised when <see cref="ActiveSentenceIndex"/> changes as the reader advances or jumps between sentences.</summary>
    public static readonly RoutedEvent<ManifestoSentenceChangedEventArgs> ActiveSentenceChangedEvent =
        RoutedEvent.Register<ManifestoScroll, ManifestoSentenceChangedEventArgs>(nameof(ActiveSentenceChanged), RoutingStrategies.Bubble);

    /// <summary>Raised when the handwritten signature completes drawing (<see cref="IsSignatureComplete"/> becomes <c>true</c>).</summary>
    public static readonly RoutedEvent<ManifestoSignatureCompletedEventArgs> SignatureCompletedEvent =
        RoutedEvent.Register<ManifestoScroll, ManifestoSignatureCompletedEventArgs>(nameof(SignatureCompleted), RoutingStrategies.Bubble);

    // Theme-bound ArcDesign inks and token geometry (populated by ManifestoScrollTheme.axaml).
    internal static readonly StyledProperty<IBrush?> HighlightInkProperty =
        AvaloniaProperty.Register<ManifestoScroll, IBrush?>(nameof(HighlightInk));

    internal static readonly StyledProperty<IBrush?> MutedInkProperty =
        AvaloniaProperty.Register<ManifestoScroll, IBrush?>(nameof(MutedInk));

    internal static readonly StyledProperty<IBrush?> SecondaryInkProperty =
        AvaloniaProperty.Register<ManifestoScroll, IBrush?>(nameof(SecondaryInk));

    internal static readonly StyledProperty<IBrush?> RailTrackInkProperty =
        AvaloniaProperty.Register<ManifestoScroll, IBrush?>(nameof(RailTrackInk));

    internal static readonly StyledProperty<IBrush?> RuleInkProperty =
        AvaloniaProperty.Register<ManifestoScroll, IBrush?>(nameof(RuleInk));

    internal static readonly StyledProperty<FontFamily> DisplayFontFamilyProperty =
        AvaloniaProperty.Register<ManifestoScroll, FontFamily>(nameof(DisplayFontFamily), ArcFonts.Display);

    internal static readonly StyledProperty<FontFamily> MonoFontFamilyProperty =
        AvaloniaProperty.Register<ManifestoScroll, FontFamily>(nameof(MonoFontFamily), ArcFonts.Mono);

    internal static readonly StyledProperty<double> EyebrowFontSizeProperty =
        AvaloniaProperty.Register<ManifestoScroll, double>(nameof(EyebrowFontSize), 14);

    internal static readonly StyledProperty<double> AuthorNameFontSizeProperty =
        AvaloniaProperty.Register<ManifestoScroll, double>(nameof(AuthorNameFontSize), 16);

    internal static readonly StyledProperty<double> AuthorRoleFontSizeProperty =
        AvaloniaProperty.Register<ManifestoScroll, double>(nameof(AuthorRoleFontSize), 14);

    internal static readonly StyledProperty<double> CounterFontSizeProperty =
        AvaloniaProperty.Register<ManifestoScroll, double>(nameof(CounterFontSize), 12);

    internal static readonly StyledProperty<double> ContentMaxWidthProperty =
        AvaloniaProperty.Register<ManifestoScroll, double>(nameof(ContentMaxWidth), 920);

    internal static readonly StyledProperty<double> CompactWidthProperty =
        AvaloniaProperty.Register<ManifestoScroll, double>(nameof(CompactWidth), 640);

    internal static readonly StyledProperty<double> FrameMinHeightProperty =
        AvaloniaProperty.Register<ManifestoScroll, double>(nameof(FrameMinHeight), 480);

    internal static readonly StyledProperty<double> FrameMaxHeightProperty =
        AvaloniaProperty.Register<ManifestoScroll, double>(nameof(FrameMaxHeight), 760);

    internal static readonly StyledProperty<double> MinDisplayFontSizeProperty =
        AvaloniaProperty.Register<ManifestoScroll, double>(nameof(MinDisplayFontSize), 30);

    internal static readonly StyledProperty<double> MaxDisplayFontSizeProperty =
        AvaloniaProperty.Register<ManifestoScroll, double>(nameof(MaxDisplayFontSize), 64);

    internal static readonly StyledProperty<double> DisplayLineHeightFactorProperty =
        AvaloniaProperty.Register<ManifestoScroll, double>(nameof(DisplayLineHeightFactor), 1.18);

    internal static readonly StyledProperty<double> GhostOpacityProperty =
        AvaloniaProperty.Register<ManifestoScroll, double>(nameof(GhostOpacity), 0.24);

    internal static readonly StyledProperty<double> WordOffsetYProperty =
        AvaloniaProperty.Register<ManifestoScroll, double>(nameof(WordOffsetY), 14);

    internal static readonly StyledProperty<double> WordTiltDegreesProperty =
        AvaloniaProperty.Register<ManifestoScroll, double>(nameof(WordTiltDegrees), 2.2);

    internal static readonly StyledProperty<double> SignatureWidthProperty =
        AvaloniaProperty.Register<ManifestoScroll, double>(nameof(SignatureWidth), 220);

    internal static readonly StyledProperty<double> SignatureHeightProperty =
        AvaloniaProperty.Register<ManifestoScroll, double>(nameof(SignatureHeight), 60);

    internal static readonly StyledProperty<double> SignatureStrokeWidthProperty =
        AvaloniaProperty.Register<ManifestoScroll, double>(nameof(SignatureStrokeWidth), 2.2);

    internal static readonly StyledProperty<double> SignatureTopGapProperty =
        AvaloniaProperty.Register<ManifestoScroll, double>(nameof(SignatureTopGap), 36);

    internal static readonly StyledProperty<double> RailWidthProperty =
        AvaloniaProperty.Register<ManifestoScroll, double>(nameof(RailWidth), 44);

    internal static readonly StyledProperty<double> RailMaxHeightProperty =
        AvaloniaProperty.Register<ManifestoScroll, double>(nameof(RailMaxHeight), 220);

    internal static readonly StyledProperty<double> CompactRailMaxHeightProperty =
        AvaloniaProperty.Register<ManifestoScroll, double>(nameof(CompactRailMaxHeight), 132);

    private Panel? _root;
    private ManifestoScrollSurface? _surface;
    private LazyFocusRing? _focusRing;
    private ScrollViewer? _scrollViewer;
    private INotifyCollectionChanged? _observedSentences;
    private bool _isAttached;
    private bool _updatingProgressFromScroll;
    private double _lastScrollOffsetY = double.NaN;
    private double _pinOffsetY;
    private double _stageViewportHeight;
    private int _activeSentenceIndex = -1;
    private int _lockedSentenceCount;
    private bool _isSignatureComplete;

    static ManifestoScroll()
    {
        FocusableProperty.OverrideDefaultValue<ManifestoScroll>(true);
        ClipToBoundsProperty.OverrideDefaultValue<ManifestoScroll>(false);
    }

    /// <summary>Creates a manifesto scroll block initialized with the built-in sample manifesto and signature.</summary>
    public ManifestoScroll()
    {
        InitializeMotion();
        RebuildSignatureGeometry();
        RebuildContent(raiseEvents: false);
        UpdateAccessibility();
    }

    /// <inheritdoc cref="SentencesProperty"/>
    public IList<ManifestoSentence>? Sentences
    {
        get => GetValue(SentencesProperty);
        set => SetValue(SentencesProperty, value);
    }

    /// <summary>The currently visible sentences in reading order (defaults when <see cref="Sentences"/> is <c>null</c>).</summary>
    public IReadOnlyList<ManifestoSentence> EffectiveSentences => _effectiveSentences;

    /// <inheritdoc cref="ProgressProperty"/>
    public double Progress
    {
        get => GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    /// <inheritdoc cref="TracksScrollProperty"/>
    public bool TracksScroll
    {
        get => GetValue(TracksScrollProperty);
        set => SetValue(TracksScrollProperty, value);
    }

    /// <inheritdoc cref="AuthorNameProperty"/>
    public string? AuthorName
    {
        get => GetValue(AuthorNameProperty);
        set => SetValue(AuthorNameProperty, value);
    }

    /// <inheritdoc cref="AuthorRoleProperty"/>
    public string? AuthorRole
    {
        get => GetValue(AuthorRoleProperty);
        set => SetValue(AuthorRoleProperty, value);
    }

    /// <inheritdoc cref="SignaturePathProperty"/>
    public string? SignaturePath
    {
        get => GetValue(SignaturePathProperty);
        set => SetValue(SignaturePathProperty, value);
    }

    /// <inheritdoc cref="ShowProgressRailProperty"/>
    public bool ShowProgressRail
    {
        get => GetValue(ShowProgressRailProperty);
        set => SetValue(ShowProgressRailProperty, value);
    }

    /// <inheritdoc cref="LabelProperty"/>
    public string? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <inheritdoc cref="ActiveSentenceIndexProperty"/>
    public int ActiveSentenceIndex
    {
        get => _activeSentenceIndex;
        private set => SetAndRaise(ActiveSentenceIndexProperty, ref _activeSentenceIndex, value);
    }

    /// <inheritdoc cref="LockedSentenceCountProperty"/>
    public int LockedSentenceCount
    {
        get => _lockedSentenceCount;
        private set => SetAndRaise(LockedSentenceCountProperty, ref _lockedSentenceCount, value);
    }

    /// <inheritdoc cref="IsSignatureCompleteProperty"/>
    public bool IsSignatureComplete
    {
        get => _isSignatureComplete;
        private set => SetAndRaise(IsSignatureCompleteProperty, ref _isSignatureComplete, value);
    }

    /// <inheritdoc cref="ActiveSentenceChangedEvent"/>
    public event EventHandler<ManifestoSentenceChangedEventArgs>? ActiveSentenceChanged
    {
        add => AddHandler(ActiveSentenceChangedEvent, value);
        remove => RemoveHandler(ActiveSentenceChangedEvent, value);
    }

    /// <inheritdoc cref="SignatureCompletedEvent"/>
    public event EventHandler<ManifestoSignatureCompletedEventArgs>? SignatureCompleted
    {
        add => AddHandler(SignatureCompletedEvent, value);
        remove => RemoveHandler(SignatureCompletedEvent, value);
    }

    internal IBrush? HighlightInk { get => GetValue(HighlightInkProperty); set => SetValue(HighlightInkProperty, value); }
    internal IBrush? MutedInk { get => GetValue(MutedInkProperty); set => SetValue(MutedInkProperty, value); }
    internal IBrush? SecondaryInk { get => GetValue(SecondaryInkProperty); set => SetValue(SecondaryInkProperty, value); }
    internal IBrush? RailTrackInk { get => GetValue(RailTrackInkProperty); set => SetValue(RailTrackInkProperty, value); }
    internal IBrush? RuleInk { get => GetValue(RuleInkProperty); set => SetValue(RuleInkProperty, value); }
    internal FontFamily DisplayFontFamily { get => GetValue(DisplayFontFamilyProperty); set => SetValue(DisplayFontFamilyProperty, value); }
    internal FontFamily MonoFontFamily { get => GetValue(MonoFontFamilyProperty); set => SetValue(MonoFontFamilyProperty, value); }
    internal double EyebrowFontSize { get => GetValue(EyebrowFontSizeProperty); set => SetValue(EyebrowFontSizeProperty, value); }
    internal double AuthorNameFontSize { get => GetValue(AuthorNameFontSizeProperty); set => SetValue(AuthorNameFontSizeProperty, value); }
    internal double AuthorRoleFontSize { get => GetValue(AuthorRoleFontSizeProperty); set => SetValue(AuthorRoleFontSizeProperty, value); }
    internal double CounterFontSize { get => GetValue(CounterFontSizeProperty); set => SetValue(CounterFontSizeProperty, value); }
    internal double ContentMaxWidth { get => GetValue(ContentMaxWidthProperty); set => SetValue(ContentMaxWidthProperty, value); }
    internal double CompactWidth { get => GetValue(CompactWidthProperty); set => SetValue(CompactWidthProperty, value); }
    internal double FrameMinHeight { get => GetValue(FrameMinHeightProperty); set => SetValue(FrameMinHeightProperty, value); }
    internal double FrameMaxHeight { get => GetValue(FrameMaxHeightProperty); set => SetValue(FrameMaxHeightProperty, value); }
    internal double MinDisplayFontSize { get => GetValue(MinDisplayFontSizeProperty); set => SetValue(MinDisplayFontSizeProperty, value); }
    internal double MaxDisplayFontSize { get => GetValue(MaxDisplayFontSizeProperty); set => SetValue(MaxDisplayFontSizeProperty, value); }
    internal double DisplayLineHeightFactor { get => GetValue(DisplayLineHeightFactorProperty); set => SetValue(DisplayLineHeightFactorProperty, value); }
    internal double GhostOpacity { get => GetValue(GhostOpacityProperty); set => SetValue(GhostOpacityProperty, value); }
    internal double WordOffsetY { get => GetValue(WordOffsetYProperty); set => SetValue(WordOffsetYProperty, value); }
    internal double WordTiltDegrees { get => GetValue(WordTiltDegreesProperty); set => SetValue(WordTiltDegreesProperty, value); }
    internal double SignatureWidth { get => GetValue(SignatureWidthProperty); set => SetValue(SignatureWidthProperty, value); }
    internal double SignatureHeight { get => GetValue(SignatureHeightProperty); set => SetValue(SignatureHeightProperty, value); }
    internal double SignatureStrokeWidth { get => GetValue(SignatureStrokeWidthProperty); set => SetValue(SignatureStrokeWidthProperty, value); }
    internal double SignatureTopGap { get => GetValue(SignatureTopGapProperty); set => SetValue(SignatureTopGapProperty, value); }
    internal double RailWidth { get => GetValue(RailWidthProperty); set => SetValue(RailWidthProperty, value); }
    internal double RailMaxHeight { get => GetValue(RailMaxHeightProperty); set => SetValue(RailMaxHeightProperty, value); }
    internal double CompactRailMaxHeight { get => GetValue(CompactRailMaxHeightProperty); set => SetValue(CompactRailMaxHeightProperty, value); }

    internal double PinOffsetY => _pinOffsetY;

    internal ManifestoScrollSurface? Surface => _surface;

    /// <summary>
    /// Advances or rewinds <see cref="Progress"/> directly to the focal reading point of sentence <paramref name="index"/>.
    /// Clamps <paramref name="index"/> to the range of visible sentences; does nothing when no sentences are visible.
    /// </summary>
    /// <param name="index">Zero-based index into <see cref="EffectiveSentences"/>.</param>
    public void JumpToSentence(int index)
    {
        if (_slices.Count == 0)
        {
            return;
        }
        var clamped = Math.Clamp(index, 0, _slices.Count - 1);
        var slice = _slices[clamped];
        var target = slice.Start + (slice.End - slice.Start) * 0.72;
        SetCurrentValue(ProgressProperty, Math.Clamp(target, 0.0, 1.0));
    }

    /// <summary>
    /// Resets reading <see cref="Progress"/> to <c>0</c>, unlocks all sentences and clears the signature stroke so the
    /// manifesto can be read again from the beginning.
    /// </summary>
    public void Replay()
    {
        ResetMotionToZero();
        SetCurrentValue(ProgressProperty, 0.0);
        SyncDerivedState(raiseEvents: _isAttached);
        InvalidateSurface();
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (_surface is not null)
        {
            _surface.Owner = null;
        }
        _root = e.NameScope.Find<Panel>(RootPart);
        _surface = e.NameScope.Find<ManifestoScrollSurface>(SurfacePart);
        if (_surface is not null)
        {
            _surface.Owner = this;
        }
        _focusRing ??= new LazyFocusRing(
            this,
            ManifestoScrollTokens.Key(ManifestoScrollTokenKind.FocusRingMargin),
            ArcDesignTokens.Key(ArcDesignTokenKind.RadiusPanel));
        _focusRing.Attach(_root);
        PseudoClasses.Set(NoRailPseudoClass, !ShowProgressRail);
        UpdateCompactState();
        InvalidateSurfaceLayout();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isAttached = true;
        AttachSentencesCollection(Sentences);
        AttachScrollHost();
        EffectiveViewportChanged += OnEffectiveViewportChanged;
        ActualThemeVariantChanged += OnThemeVariantChanged;
        RefreshMotionLevel();
        UpdateCompactState();
        if (TracksScroll)
        {
            UpdateScrollFromHost(forceProgress: true);
        }
        else
        {
            SnapMotionIfNeeded();
        }
        InvalidateSurfaceLayout();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _isAttached = false;
        EffectiveViewportChanged -= OnEffectiveViewportChanged;
        ActualThemeVariantChanged -= OnThemeVariantChanged;
        DetachScrollHost();
        DetachSentencesCollection();
        StopMotionOnDetach();
        DisposeTextLayouts();
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _focusRing?.Update();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _focusRing?.Update();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.KeyModifiers != KeyModifiers.None || _slices.Count == 0)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Down:
            case Key.PageDown:
            case Key.Space:
            {
                if (ActiveSentenceIndex < _slices.Count - 1)
                {
                    JumpToSentence(Math.Max(0, ActiveSentenceIndex + 1));
                }
                else
                {
                    SetCurrentValue(ProgressProperty, 1.0);
                }
                e.Handled = true;
                break;
            }
            case Key.Up:
            case Key.PageUp:
            {
                if (ActiveSentenceIndex > 0)
                {
                    JumpToSentence(ActiveSentenceIndex - 1);
                }
                else
                {
                    SetCurrentValue(ProgressProperty, 0.0);
                }
                e.Handled = true;
                break;
            }
            case Key.Home:
            {
                SetCurrentValue(ProgressProperty, 0.0);
                e.Handled = true;
                break;
            }
            case Key.End:
            {
                SetCurrentValue(ProgressProperty, 1.0);
                e.Handled = true;
                break;
            }
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (e.Handled || _slices.Count == 0)
        {
            return;
        }
        // When an ancestor ScrollViewer has scroll room and TracksScroll is active, let the page scroll naturally.
        if (TracksScroll && HasScrollableAncestor())
        {
            return;
        }
        var deltaY = e.Delta.Y;
        if (Math.Abs(deltaY) < 1e-6)
        {
            return;
        }
        var current = Progress;
        var next = Math.Clamp(current - deltaY * 0.085, 0.0, 1.0);
        if (Math.Abs(next - current) > 1e-5)
        {
            SetCurrentValue(ProgressProperty, next);
            e.Handled = true;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        var property = change.Property;

        if (property == SentencesProperty)
        {
            if (_isAttached)
            {
                AttachSentencesCollection(Sentences);
            }
            RebuildContent(raiseEvents: _isAttached);
            InvalidateSurfaceLayout();
        }
        else if (property == ProgressProperty)
        {
            OnTargetProgressChanged(Progress);
        }
        else if (property == TracksScrollProperty)
        {
            if (TracksScroll)
            {
                if (_isAttached)
                {
                    AttachScrollHost();
                    UpdateScrollFromHost(forceProgress: true);
                }
            }
            else
            {
                _pinOffsetY = 0;
                _stageViewportHeight = 0;
                DetachScrollHost();
                InvalidateSurface();
            }
        }
        else if (property == SignaturePathProperty)
        {
            RebuildSignatureGeometry();
            RecalculateTimelines();
            SyncDerivedState(raiseEvents: _isAttached);
            InvalidateSurfaceLayout();
        }
        else if (property == AuthorNameProperty || property == AuthorRoleProperty || property == LabelProperty)
        {
            RecalculateTimelines();
            InvalidateMetaLayouts();
            SyncDerivedState(raiseEvents: _isAttached);
            UpdateAccessibility();
            InvalidateSurfaceLayout();
        }
        else if (property == ShowProgressRailProperty)
        {
            PseudoClasses.Set(NoRailPseudoClass, !ShowProgressRail);
            InvalidateSurfaceLayout();
        }
        else if (property == BoundsProperty || property == CompactWidthProperty)
        {
            UpdateCompactState();
            if (_isAttached && TracksScroll)
            {
                UpdateScrollFromHost(forceProgress: false);
            }
        }
        else if (property == ForegroundProperty
                 || property == HighlightInkProperty
                 || property == MutedInkProperty
                 || property == SecondaryInkProperty
                 || property == RailTrackInkProperty
                 || property == RuleInkProperty
                 || property == GhostOpacityProperty
                 || property == SignatureStrokeWidthProperty)
        {
            InvalidateDrawingResources();
            InvalidateTextLayouts();
            InvalidateSurface();
        }
        else if (property == DisplayFontFamilyProperty
                 || property == FontFamilyProperty
                 || property == MonoFontFamilyProperty
                 || property == FontSizeProperty
                 || property == FontWeightProperty
                 || property == EyebrowFontSizeProperty
                 || property == AuthorNameFontSizeProperty
                 || property == AuthorRoleFontSizeProperty
                 || property == CounterFontSizeProperty
                 || property == MinDisplayFontSizeProperty
                 || property == MaxDisplayFontSizeProperty
                 || property == DisplayLineHeightFactorProperty
                 || property == ContentMaxWidthProperty
                 || property == FrameMinHeightProperty
                 || property == FrameMaxHeightProperty
                 || property == SignatureWidthProperty
                 || property == SignatureHeightProperty
                 || property == SignatureTopGapProperty
                 || property == RailWidthProperty
                 || property == RailMaxHeightProperty
                 || property == CompactRailMaxHeightProperty)
        {
            InvalidateTextLayouts();
            InvalidateSurfaceLayout();
        }
        else if (property == WordOffsetYProperty || property == WordTiltDegreesProperty)
        {
            InvalidateSurface();
        }
        else if (property == ArcMotion.LevelProperty)
        {
            RefreshMotionLevel();
        }
    }

    private void OnThemeVariantChanged(object? sender, EventArgs e)
    {
        InvalidateDrawingResources();
        InvalidateTextLayouts();
        InvalidateSurface();
    }

    private void UpdateCompactState()
    {
        var compact = Bounds.Width > 0 && Bounds.Width < CompactWidth;
        if (compact != PseudoClasses.Contains(CompactPseudoClass))
        {
            PseudoClasses.Set(CompactPseudoClass, compact);
            InvalidateSurfaceLayout();
        }
    }

    private void AttachSentencesCollection(IList<ManifestoSentence>? list)
    {
        DetachSentencesCollection();
        if (list is INotifyCollectionChanged observable)
        {
            _observedSentences = observable;
            _observedSentences.CollectionChanged += OnSentencesCollectionChanged;
        }
    }

    private void DetachSentencesCollection()
    {
        if (_observedSentences is not null)
        {
            _observedSentences.CollectionChanged -= OnSentencesCollectionChanged;
            _observedSentences = null;
        }
    }

    private void OnSentencesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        RebuildContent(raiseEvents: _isAttached);
        InvalidateSurfaceLayout();
    }

    private void AttachScrollHost()
    {
        DetachScrollHost();
        if (!TracksScroll)
        {
            return;
        }
        _scrollViewer = this.FindAncestorOfType<ScrollViewer>();
        if (_scrollViewer is not null)
        {
            _lastScrollOffsetY = double.NaN;
            _scrollViewer.ScrollChanged += OnAncestorScrollChanged;
        }
    }

    private void DetachScrollHost()
    {
        if (_scrollViewer is not null)
        {
            _scrollViewer.ScrollChanged -= OnAncestorScrollChanged;
            _scrollViewer = null;
        }
        _lastScrollOffsetY = double.NaN;
    }

    private bool HasScrollableAncestor()
        => _scrollViewer is not null && _scrollViewer.Extent.Height - _scrollViewer.Viewport.Height > 1.0;

    private void OnAncestorScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (!_isAttached || !TracksScroll)
        {
            return;
        }
        UpdateScrollFromHost(forceProgress: false);
    }

    private void OnEffectiveViewportChanged(object? sender, EffectiveViewportChangedEventArgs e)
    {
        if (!_isAttached || !TracksScroll)
        {
            return;
        }
        if (_scrollViewer is not null)
        {
            UpdateScrollFromHost(forceProgress: false);
            return;
        }
        UpdateViewport(e.EffectiveViewport);
    }

    private void UpdateScrollFromHost(bool forceProgress)
    {
        if (_scrollViewer is null || !TracksScroll)
        {
            return;
        }
        var svViewportH = _scrollViewer.Viewport.Height;
        var svExtentH = _scrollViewer.Extent.Height;
        var maxScrollY = svExtentH - svViewportH;
        var currentOffsetY = _scrollViewer.Offset.Y;

        if (maxScrollY <= 1.0 || svViewportH <= 1.0 || Bounds.Height <= 1.0)
        {
            if (_pinOffsetY != 0 || _stageViewportHeight != 0)
            {
                _pinOffsetY = 0;
                _stageViewportHeight = 0;
                InvalidateSurface();
            }
            _lastScrollOffsetY = double.NaN;
            return;
        }

        var offsetChanged = double.IsNaN(_lastScrollOffsetY) || Math.Abs(currentOffsetY - _lastScrollOffsetY) > 0.01;
        _lastScrollOffsetY = currentOffsetY;

        var topInScrollViewer = this.TranslatePoint(default, _scrollViewer)?.Y ?? -currentOffsetY;
        var viewportY = -topInScrollViewer;
        var pinRoom = Bounds.Height - svViewportH;

        double computedProgress;
        if (pinRoom > 1.0)
        {
            // Tall sticky runway: pin the manifesto stage cleanly in view and map runway travel 0..1.
            var newPin = Math.Clamp(viewportY, 0.0, pinRoom);
            var changedPin = Math.Abs(newPin - _pinOffsetY) > 0.25 || Math.Abs(svViewportH - _stageViewportHeight) > 0.25;
            _stageViewportHeight = svViewportH;
            _pinOffsetY = newPin;
            computedProgress = Math.Clamp(viewportY / pinRoom, 0.0, 1.0);
            if (changedPin)
            {
                InvalidateSurface();
            }
        }
        else
        {
            // Standard section height inside a scrolling page: map passage through the viewport 0..1.
            if (_pinOffsetY != 0 || _stageViewportHeight != 0)
            {
                _pinOffsetY = 0;
                _stageViewportHeight = 0;
                InvalidateSurface();
            }
            var topInContent = topInScrollViewer + currentOffsetY;
            var startScroll = Math.Max(0.0, topInContent - svViewportH * 0.75);
            var endScroll = Math.Min(maxScrollY, topInContent + Math.Max(1.0, Bounds.Height - svViewportH * 0.25));
            if (endScroll <= startScroll + 1.0)
            {
                startScroll = 0.0;
                endScroll = maxScrollY;
            }
            computedProgress = Math.Clamp((currentOffsetY - startScroll) / Math.Max(1.0, endScroll - startScroll), 0.0, 1.0);
        }

        if (offsetChanged || forceProgress)
        {
            SetProgressFromScroll(computedProgress);
        }
    }

    /// <summary>
    /// Updates the pinned stage offset and scroll-derived <see cref="Progress"/> from a viewport rectangle expressed in
    /// this control's local coordinate space.
    /// </summary>
    internal void UpdateViewport(Rect viewport)
    {
        if (!TracksScroll || viewport.Height <= 0 || double.IsInfinity(viewport.Height) || Bounds.Height <= 0)
        {
            return;
        }
        var pinRoom = Bounds.Height - viewport.Height;
        if (pinRoom <= 1.0)
        {
            if (_pinOffsetY != 0 || _stageViewportHeight != 0)
            {
                _pinOffsetY = 0;
                _stageViewportHeight = 0;
                InvalidateSurface();
            }
            return;
        }
        var newPin = Math.Clamp(viewport.Y, 0.0, pinRoom);
        var changedPin = Math.Abs(newPin - _pinOffsetY) > 0.25 || Math.Abs(viewport.Height - _stageViewportHeight) > 0.25;
        _stageViewportHeight = viewport.Height;
        _pinOffsetY = newPin;
        SetProgressFromScroll(Math.Clamp(viewport.Y / pinRoom, 0.0, 1.0));
        if (changedPin)
        {
            InvalidateSurface();
        }
    }

    private void SetProgressFromScroll(double progress)
    {
        if (_updatingProgressFromScroll)
        {
            return;
        }
        _updatingProgressFromScroll = true;
        try
        {
            SetCurrentValue(ProgressProperty, Math.Clamp(progress, 0.0, 1.0));
        }
        finally
        {
            _updatingProgressFromScroll = false;
        }
    }

    private void UpdateAccessibility()
    {
        var label = string.IsNullOrWhiteSpace(Label) ? "Manifesto" : Label.Trim();
        AutomationProperties.SetName(this, $"{label}, scroll to read");

        var sb = new StringBuilder();
        for (var i = 0; i < _slices.Count; i++)
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }
            sb.Append(_slices[i].CleanText);
        }
        if (!string.IsNullOrWhiteSpace(AuthorName))
        {
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }
            sb.Append("Signed, ");
            sb.Append(AuthorName.Trim());
            if (!string.IsNullOrWhiteSpace(AuthorRole))
            {
                sb.Append(", ");
                sb.Append(AuthorRole.Trim());
            }
            sb.Append('.');
        }
        AutomationProperties.SetHelpText(this, sb.ToString());
    }

    private void InvalidateSurface() => _surface?.InvalidateVisual();

    private void InvalidateSurfaceLayout()
    {
        if (_surface is not null)
        {
            _surface.InvalidateMeasure();
            _surface.InvalidateVisual();
        }
        else
        {
            InvalidateMeasure();
            InvalidateVisual();
        }
    }
}
