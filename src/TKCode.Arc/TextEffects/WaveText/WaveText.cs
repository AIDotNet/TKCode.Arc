using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Metadata;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// Text whose letters ride a springy travelling wave on hover, viewport entry, or programmatic playback (Arc WaveText).
/// Supports three physics variants: <see cref="WaveTextVariant.Wave"/> (smooth travelling spring with directional tilt),
/// <see cref="WaveTextVariant.Bounce"/> (gravity hop with flight stretch and landing squash), and
/// <see cref="WaveTextVariant.Scatter"/> (deterministic upward scatter and spring return).
/// Entering the text ripples across the whole line from the pointer letter; moving along it sends a short swell that
/// follows the pointer or touch drag. Letters in flight tint in OKLab toward <see cref="WaveForeground"/> and settle
/// back to <see cref="Foreground"/>. Drawn directly in one control with cached per-grapheme <see cref="Avalonia.Media.TextFormatting.TextLayout"/>
/// instances and zero per-frame allocations on a Core <see cref="LiveLoop"/>. Screen readers receive the full plain
/// <see cref="Text"/> once; reduced motion and motion off disable all wave motion and show static text at rest.
/// </summary>
[PseudoClasses(H1PseudoClass, H2PseudoClass, H3PseudoClass, ParagraphPseudoClass)]
public partial class WaveText : Control
{
    /// <summary>Set while <see cref="Level"/> is <see cref="TextLevel.H1"/>.</summary>
    public const string H1PseudoClass = ":h1";

    /// <summary>Set while <see cref="Level"/> is <see cref="TextLevel.H2"/>.</summary>
    public const string H2PseudoClass = ":h2";

    /// <summary>Set while <see cref="Level"/> is <see cref="TextLevel.H3"/>.</summary>
    public const string H3PseudoClass = ":h3";

    /// <summary>Set while <see cref="Level"/> is <see cref="TextLevel.Paragraph"/>.</summary>
    public const string ParagraphPseudoClass = ":paragraph";

    /// <summary>The text to display and animate; words wrap as whole words and <c>\n</c> forces a line break.</summary>
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<WaveText, string?>(nameof(Text));

    /// <summary>Typography and heading level (Arc <c>as</c>, default <see cref="TextLevel.H2"/>).</summary>
    public static readonly StyledProperty<TextLevel> LevelProperty =
        AvaloniaProperty.Register<WaveText, TextLevel>(nameof(Level), TextLevel.H2);

    /// <summary>Physics style of the letter wave: <see cref="WaveTextVariant.Wave"/>, <see cref="WaveTextVariant.Bounce"/>, or <see cref="WaveTextVariant.Scatter"/>.</summary>
    public static readonly StyledProperty<WaveTextVariant> VariantProperty =
        AvaloniaProperty.Register<WaveText, WaveTextVariant>(nameof(Variant), WaveTextVariant.Wave);

    /// <summary>What starts the wave motion (default <see cref="WaveTextTrigger.Both"/>: in-view sweep plus hover ripple).</summary>
    public static readonly StyledProperty<WaveTextTrigger> TriggerProperty =
        AvaloniaProperty.Register<WaveText, WaveTextTrigger>(nameof(Trigger), WaveTextTrigger.Both);

    /// <summary>Peak lift of a letter as a fraction of <see cref="FontSize"/> (Arc default: 0.4 em).</summary>
    public static readonly StyledProperty<double> AmplitudeProperty =
        AvaloniaProperty.Register<WaveText, double>(nameof(Amplitude), 0.4);

    /// <summary>Delay between neighbouring letters as the wave travels (Arc default: 32 ms).</summary>
    public static readonly StyledProperty<TimeSpan> StaggerProperty =
        AvaloniaProperty.Register<WaveText, TimeSpan>(nameof(Stagger), TimeSpan.FromMilliseconds(32));

    /// <summary>Wait before the in-view entrance sweep starts.</summary>
    public static readonly StyledProperty<TimeSpan> DelayProperty =
        AvaloniaProperty.Register<WaveText, TimeSpan>(nameof(Delay));

    /// <summary>Line length limit in "0" glyph widths; 0 disables the limit.</summary>
    public static readonly StyledProperty<double> MaxWidthInCharsProperty =
        AvaloniaProperty.Register<WaveText, double>(nameof(MaxWidthInChars));

    /// <summary>Letter spacing in em (display tracking for headings).</summary>
    public static readonly StyledProperty<double> TrackingProperty =
        AvaloniaProperty.Register<WaveText, double>(nameof(Tracking));

    /// <summary>Line height as a multiple of <see cref="FontSize"/>.</summary>
    public static readonly StyledProperty<double> LeadingProperty =
        AvaloniaProperty.Register<WaveText, double>(nameof(Leading), 1.1);

    /// <summary>
    /// Brush a letter tints toward in OKLab at the peak of its travel, fading back to <see cref="Foreground"/> as it settles
    /// (Arc <c>color</c>, accent by default). Set to <c>null</c> or the same brush as <see cref="Foreground"/> to keep one color.
    /// </summary>
    public static readonly StyledProperty<IBrush?> WaveForegroundProperty =
        AvaloniaProperty.Register<WaveText, IBrush?>(nameof(WaveForeground));

    /// <summary>Font family of the text (from TextElement).</summary>
    public static readonly StyledProperty<FontFamily> FontFamilyProperty = TextElement.FontFamilyProperty.AddOwner<WaveText>();

    /// <summary>Font size of the text in device-independent pixels (from TextElement).</summary>
    public static readonly StyledProperty<double> FontSizeProperty = TextElement.FontSizeProperty.AddOwner<WaveText>();

    /// <summary>Font weight of the text (from TextElement).</summary>
    public static readonly StyledProperty<FontWeight> FontWeightProperty = TextElement.FontWeightProperty.AddOwner<WaveText>();

    /// <summary>Resting brush that paints the text (from TextElement).</summary>
    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<WaveText>();

    /// <summary>Defines the <see cref="IsPlaying"/> property.</summary>
    public static readonly DirectProperty<WaveText, bool> IsPlayingProperty =
        AvaloniaProperty.RegisterDirect<WaveText, bool>(nameof(IsPlaying), o => o.IsPlaying);

    /// <inheritdoc cref="TextProperty"/>
    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }

    /// <inheritdoc cref="LevelProperty"/>
    public TextLevel Level { get => GetValue(LevelProperty); set => SetValue(LevelProperty, value); }

    /// <inheritdoc cref="VariantProperty"/>
    public WaveTextVariant Variant { get => GetValue(VariantProperty); set => SetValue(VariantProperty, value); }

    /// <inheritdoc cref="TriggerProperty"/>
    public WaveTextTrigger Trigger { get => GetValue(TriggerProperty); set => SetValue(TriggerProperty, value); }

    /// <inheritdoc cref="AmplitudeProperty"/>
    public double Amplitude { get => GetValue(AmplitudeProperty); set => SetValue(AmplitudeProperty, value); }

    /// <inheritdoc cref="StaggerProperty"/>
    public TimeSpan Stagger { get => GetValue(StaggerProperty); set => SetValue(StaggerProperty, value); }

    /// <inheritdoc cref="DelayProperty"/>
    public TimeSpan Delay { get => GetValue(DelayProperty); set => SetValue(DelayProperty, value); }

    /// <inheritdoc cref="MaxWidthInCharsProperty"/>
    public double MaxWidthInChars { get => GetValue(MaxWidthInCharsProperty); set => SetValue(MaxWidthInCharsProperty, value); }

    /// <inheritdoc cref="TrackingProperty"/>
    public double Tracking { get => GetValue(TrackingProperty); set => SetValue(TrackingProperty, value); }

    /// <inheritdoc cref="LeadingProperty"/>
    public double Leading { get => GetValue(LeadingProperty); set => SetValue(LeadingProperty, value); }

    /// <inheritdoc cref="WaveForegroundProperty"/>
    public IBrush? WaveForeground { get => GetValue(WaveForegroundProperty); set => SetValue(WaveForegroundProperty, value); }

    /// <inheritdoc cref="FontFamilyProperty"/>
    public FontFamily FontFamily { get => GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }

    /// <inheritdoc cref="FontSizeProperty"/>
    public double FontSize { get => GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }

    /// <inheritdoc cref="FontWeightProperty"/>
    public FontWeight FontWeight { get => GetValue(FontWeightProperty); set => SetValue(FontWeightProperty, value); }

    /// <inheritdoc cref="ForegroundProperty"/>
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    /// <summary>True while any letter is in motion or waiting on a scheduled wave kick.</summary>
    public bool IsPlaying
    {
        get;
        private set => SetAndRaise(IsPlayingProperty, ref field, value);
    }

    /// <summary>Visible fraction required before an in-view sweep fires (Arc: 60%).</summary>
    internal const double InViewThreshold = 0.6;

    private const int LiftBrushSteps = 64;

    private readonly LiveLoop _loop;
    private readonly ImmutableSolidColorBrush?[] _liftBrushes = new ImmutableSolidColorBrush?[LiftBrushSteps + 1];
    private Color _cachedFromColor;
    private Color _cachedToColor;
    private bool _liftBrushesValid;
    private ViewportVisibility? _visibility;
    private bool _hasSweptInView;
    private int _hovered = -1;

    static WaveText()
    {
        AffectsMeasure<WaveText>(TextProperty, MaxWidthInCharsProperty, TrackingProperty, LeadingProperty,
            FontFamilyProperty, FontSizeProperty, FontWeightProperty);
        AffectsRender<WaveText>(ForegroundProperty, WaveForegroundProperty, AmplitudeProperty, VariantProperty);
        AutomationProperties.ControlTypeOverrideProperty.OverrideDefaultValue<WaveText>(AutomationControlType.Text);
    }

    /// <summary>Initializes a new <see cref="WaveText"/> control.</summary>
    public WaveText()
    {
        _loop = new LiveLoop(this, Step) { ViewportMargin = 64 };
        _loop.RunningChanged += OnLoopRunningChanged;
        TextEffectsLevel.Apply(PseudoClasses, Level);
        UpdateAutomation();
    }

    private bool IsHoverEnabled => Trigger is WaveTextTrigger.Hover or WaveTextTrigger.Both;

    private bool IsInViewEnabled => Trigger is WaveTextTrigger.InView or WaveTextTrigger.Both;

    /// <summary>Sends a travelling wave through the text starting from the first letter.</summary>
    public void Play() => Play(0);

    /// <summary>
    /// Sends a travelling wave outward through the text starting at letter index <paramref name="from"/>.
    /// Does nothing when motion is reduced or off, when detached from a visual tree, or when the text has no letters.
    /// </summary>
    /// <param name="from">Zero-based index of the letter where the wave originates; clamped to the letter range.</param>
    public void Play(int from)
    {
        if (_letterCount == 0 || TopLevel.GetTopLevel(this) is null || !ArcMotion.IsFull(this))
        {
            return;
        }
        var origin = Math.Clamp(from, 0, _letterCount - 1);
        Ripple(origin, int.MaxValue, falloff: 0.0, initialDelaySeconds: 0.0);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == LevelProperty)
        {
            TextEffectsLevel.Apply(PseudoClasses, Level);
            UpdateAutomation();
        }
        else if (change.Property == TextProperty)
        {
            UpdateAutomation();
            SyncParsedTextAndReset(Text ?? string.Empty);
        }
        else if (change.Property == VariantProperty)
        {
            ResetMotion(stopLoop: true);
        }
        else if (change.Property == TriggerProperty)
        {
            if (!IsHoverEnabled)
            {
                _hovered = -1;
            }
            if (TopLevel.GetTopLevel(this) is not null)
            {
                UpdateViewportObserver();
            }
        }
        else if (change.Property == ArcMotion.LevelProperty)
        {
            if (!ArcMotion.IsFull(this))
            {
                DisposeViewportObserver();
                ResetMotion(stopLoop: true);
            }
            else if (TopLevel.GetTopLevel(this) is not null)
            {
                UpdateViewportObserver();
            }
        }
        else if (change.Property == ForegroundProperty || change.Property == WaveForegroundProperty)
        {
            InvalidateLiftBrushes();
        }
        else if (change.Property == FontFamilyProperty || change.Property == FontSizeProperty ||
                 change.Property == FontWeightProperty || change.Property == TrackingProperty ||
                 change.Property == LeadingProperty || change.Property == MaxWidthInCharsProperty)
        {
            _layoutDirty = true;
        }
    }

    private void UpdateAutomation()
    {
        AutomationProperties.SetName(this, (Text ?? string.Empty).Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' '));
        AutomationProperties.SetHeadingLevel(this, Level switch
        {
            TextLevel.H1 => 1,
            TextLevel.H2 => 2,
            TextLevel.H3 => 3,
            _ => 0
        });
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_layoutDirty)
        {
            InvalidateMeasure();
        }
        UpdateViewportObserver();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        DisposeViewportObserver();
        _hasSweptInView = false;
        _hovered = -1;
        ResetMotion(stopLoop: true);
        DisposeLayouts();
    }

    private void UpdateViewportObserver()
    {
        if (!IsInViewEnabled || _hasSweptInView || !ArcMotion.IsFull(this))
        {
            DisposeViewportObserver();
            return;
        }
        if (_visibility is not null)
        {
            return;
        }
        _visibility = new ViewportVisibility(this, InViewThreshold, once: true);
        _visibility.VisibilityChanged += OnVisibilityChanged;
    }

    private void DisposeViewportObserver()
    {
        if (_visibility is null)
        {
            return;
        }
        _visibility.VisibilityChanged -= OnVisibilityChanged;
        _visibility.Dispose();
        _visibility = null;
    }

    private void OnVisibilityChanged(object? sender, bool visible)
    {
        if (!visible || _hasSweptInView || !IsInViewEnabled)
        {
            return;
        }
        _hasSweptInView = true;
        DisposeViewportObserver();
        if (_letterCount == 0 || !ArcMotion.IsFull(this))
        {
            return;
        }
        var delay = Delay > TimeSpan.Zero ? Delay.TotalSeconds : 0.0;
        Ripple(0, int.MaxValue, falloff: 0.0, initialDelaySeconds: delay);
    }

    private void OnLoopRunningChanged(bool running)
    {
        IsPlaying = running;
        if (!running && !ArcMotion.IsFull(this))
        {
            ResetMotion(stopLoop: false);
        }
        InvalidateVisual();
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        HandlePointerAt(e.GetPosition(this));
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        HandlePointerAt(e.GetPosition(this));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        HandlePointerAt(e.GetPosition(this));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.Pointer.Type == PointerType.Touch)
        {
            _hovered = -1;
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hovered = -1;
    }

    private void HandlePointerAt(Point position)
    {
        if (!IsHoverEnabled || _letterCount == 0 || !ArcMotion.IsFull(this))
        {
            return;
        }
        var index = HitTestLetter(position);
        if (index < 0 || index == _hovered)
        {
            return;
        }
        var entering = _hovered == -1;
        _hovered = index;
        // Entering sends a ripple through the whole line; moving along it pushes a short swell that follows the pointer.
        if (entering)
        {
            Ripple(index, int.MaxValue, falloff: 0.06, initialDelaySeconds: 0.0);
        }
        else
        {
            Ripple(index, reach: 2, falloff: 0.38, initialDelaySeconds: 0.0);
        }
    }

    public override void Render(DrawingContext context)
    {
        if (Bounds.Width > 0 && Bounds.Height > 0)
        {
            // Cover the whole text rectangle so hover hit-testing never drops between glyph strokes.
            context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        }
        if (_layoutDirty || _glyphs.Count == 0)
        {
            return;
        }
        var baseBrush = Foreground ?? Brushes.Black;
        var count = Math.Min(_glyphs.Count, _bodies.Length);
        if (!IsPlaying)
        {
            for (var i = 0; i < count; i++)
            {
                var glyph = _glyphs[i];
                ShapedText.Draw(context, glyph.Layout, baseBrush, new Point(glyph.X, glyph.Y + glyph.BaselineOffset));
            }
            return;
        }

        var waveBrush = WaveForeground;
        var variant = Variant;
        var em = FontSize > 0 && double.IsFinite(FontSize) ? FontSize : 16.0;
        var amplitude = Amplitude > 0 && double.IsFinite(Amplitude) ? Amplitude : 0.0;
        var lineHeight = _lineHeight;

        for (var i = 0; i < count; i++)
        {
            var glyph = _glyphs[i];
            var origin = new Point(glyph.X, glyph.Y + glyph.BaselineOffset);
            ref readonly var body = ref _bodies[i];
            if (!body.Active)
            {
                ShapedText.Draw(context, glyph.Layout, baseBrush, origin);
                continue;
            }

            var dx = body.X * em;
            var dy = body.Y * em;
            var sx = 1.0;
            var sy = 1.0;
            if (variant == WaveTextVariant.Bounce)
            {
                (sx, sy) = ComputeBounceScale(body.Vy, body.Squash);
            }

            // Transform around 50% horizontal, 88% vertical (baseline foot) so bounce squashes cleanly onto the floor.
            var pivotX = glyph.X + glyph.Width * 0.5;
            var pivotY = glyph.Y + lineHeight * 0.88;
            var matrix = Matrix.CreateTranslation(-pivotX, -pivotY);
            if (Math.Abs(sx - 1.0) > 1e-4 || Math.Abs(sy - 1.0) > 1e-4)
            {
                matrix *= Matrix.CreateScale(sx, sy);
            }
            if (Math.Abs(body.Rotation) > 1e-4)
            {
                matrix *= Matrix.CreateRotation(body.Rotation * (Math.PI / 180.0));
            }
            matrix *= Matrix.CreateTranslation(pivotX + dx, pivotY + dy);

            var lift = ComputeLift(body.X, body.Y, amplitude);
            using (context.PushTransform(matrix))
            {
                DrawGlyphWithLift(context, glyph.Layout, origin, baseBrush, waveBrush, lift);
            }
        }
    }

    private void DrawGlyphWithLift(DrawingContext context, Avalonia.Media.TextFormatting.TextLayout layout, Point origin,
                                   IBrush baseBrush, IBrush? waveBrush, double lift)
    {
        if (lift <= 0.0 || waveBrush is null || ReferenceEquals(waveBrush, baseBrush))
        {
            ShapedText.Draw(context, layout, baseBrush, origin);
            return;
        }
        if (baseBrush is ISolidColorBrush solidBase && waveBrush is ISolidColorBrush solidWave)
        {
            if (solidBase.Color == solidWave.Color)
            {
                ShapedText.Draw(context, layout, baseBrush, origin);
                return;
            }
            var blended = GetLiftBrush(solidBase.Color, solidWave.Color, lift);
            ShapedText.Draw(context, layout, blended, origin);
            return;
        }
        if (lift < 0.999)
        {
            using (context.PushOpacity(1.0 - lift))
            {
                ShapedText.Draw(context, layout, baseBrush, origin);
            }
        }
        using (context.PushOpacity(lift))
        {
            ShapedText.Draw(context, layout, waveBrush, origin);
        }
    }

    private IBrush GetLiftBrush(Color from, Color to, double lift)
    {
        if (!_liftBrushesValid || _cachedFromColor != from || _cachedToColor != to)
        {
            Array.Clear(_liftBrushes);
            _cachedFromColor = from;
            _cachedToColor = to;
            _liftBrushesValid = true;
        }
        var bucket = Math.Clamp((int)Math.Round(lift * LiftBrushSteps), 1, LiftBrushSteps);
        var brush = _liftBrushes[bucket];
        if (brush is null)
        {
            var t = (double)bucket / LiftBrushSteps;
            brush = new ImmutableSolidColorBrush(ArcColor.LerpOklab(from, to, t));
            _liftBrushes[bucket] = brush;
        }
        return brush;
    }

    private void InvalidateLiftBrushes()
    {
        if (_liftBrushesValid)
        {
            Array.Clear(_liftBrushes);
            _liftBrushesValid = false;
        }
    }

    /// <summary>Number of animated grapheme letters currently in the text (tests).</summary>
    internal int LetterCount => _letterCount;

    /// <summary>Number of wrapped lines measured in the latest layout pass (tests).</summary>
    internal int LineCount => _lineCount;

    /// <summary>Current letter index under the pointer, or -1 when none (tests).</summary>
    internal int HoveredLetterIndex => _hovered;

    /// <summary>Snapshot of a letter's live physics state (tests).</summary>
    internal LetterBody LetterState(int index) => _bodies[index];

    /// <summary>Resting hit rectangle of a laid-out letter in control coordinates (tests).</summary>
    internal Rect LetterBounds(int index)
    {
        var glyph = _glyphs[index];
        return new Rect(glyph.HitLeft, glyph.Y, glyph.HitRight - glyph.HitLeft, _lineHeight);
    }

    /// <summary>Grapheme text of a laid-out letter (tests).</summary>
    internal string LetterText(int index) => _glyphs[index].Grapheme;
}
