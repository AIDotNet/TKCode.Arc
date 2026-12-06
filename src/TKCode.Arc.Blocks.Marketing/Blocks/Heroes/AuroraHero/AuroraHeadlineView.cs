using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// Centered, balanced display headline that reveals word by word with a soft blur rise on load.
/// Under reduced motion each word fades cleanly in place; under off motion the headline draws immediately at rest.
/// </summary>
internal sealed class AuroraHeadlineView : Control
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<AuroraHeadlineView, string?>(nameof(Text));

    public static readonly StyledProperty<FontFamily> FontFamilyProperty =
        TextElement.FontFamilyProperty.AddOwner<AuroraHeadlineView>();

    public static readonly StyledProperty<double> FontSizeProperty =
        TextElement.FontSizeProperty.AddOwner<AuroraHeadlineView>();

    public static readonly StyledProperty<FontWeight> FontWeightProperty =
        TextElement.FontWeightProperty.AddOwner<AuroraHeadlineView>();

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<AuroraHeadlineView>();

    public static readonly StyledProperty<double> LeadingProperty =
        AvaloniaProperty.Register<AuroraHeadlineView, double>(nameof(Leading), 1.08);

    private const double RiseSeconds = 0.68;
    private const double FadeSeconds = 0.42;
    private const double FocusSeconds = 0.54;
    private const double WordStaggerSeconds = 0.045;
    private const double BlurStartPx = 6.0;
    private static readonly Easing s_linear = new LinearEasing();

    private sealed class WordSlot : IDisposable
    {
        public required string Word { get; init; }
        public required TextLayout Layout { get; init; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; init; }
        public int Index { get; init; }

        public void Dispose() => Layout.Dispose();
    }

    private readonly List<WordSlot> _words = new();
    private string? _builtText;
    private FontFamily? _builtFamily;
    private double _builtFontSize;
    private FontWeight _builtWeight;
    private IBrush? _builtForeground;
    private double _builtWidth = -1;
    private double _builtLeading;
    private Size _measuredSize;
    private MotionValue<double>? _clock;
    private double _totalSeconds;
    private bool _playing;
    private bool _fullMotion;

    static AuroraHeadlineView()
    {
        AffectsMeasure<AuroraHeadlineView>(TextProperty, FontFamilyProperty, FontSizeProperty, FontWeightProperty, LeadingProperty);
        AffectsRender<AuroraHeadlineView>(ForegroundProperty);
        ClipToBoundsProperty.OverrideDefaultValue<AuroraHeadlineView>(false);
        AutomationProperties.ControlTypeOverrideProperty.OverrideDefaultValue<AuroraHeadlineView>(AutomationControlType.Text);
    }

    public AuroraHeadlineView()
    {
        AutomationProperties.SetHeadingLevel(this, 1);
    }

    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public FontFamily FontFamily { get => GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }
    public double FontSize { get => GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public FontWeight FontWeight { get => GetValue(FontWeightProperty); set => SetValue(FontWeightProperty, value); }
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public double Leading { get => GetValue(LeadingProperty); set => SetValue(LeadingProperty, value); }

    /// <summary>True while the word-by-word entrance animation is running.</summary>
    internal bool IsRevealing => _playing;

    /// <summary>Plays the word-by-word rise animation (or settles immediately if motion is off).</summary>
    internal void Play(bool animate)
    {
        var level = ArcMotion.GetEffectiveLevel(this);
        var count = CountWords(Text);
        if (!animate || level == ArcMotionLevel.Off || count == 0 || VisualRoot is null)
        {
            _clock?.Stop();
            _playing = false;
            InvalidateVisual();
            return;
        }
        _fullMotion = level == ArcMotionLevel.Full;
        var stagger = Math.Min(WordStaggerSeconds, 0.36 / Math.Max(1, count));
        var lastDelay = (count - 1) * stagger;
        _totalSeconds = lastDelay + (_fullMotion ? RiseSeconds : ArcMotionPresets.Fast.TotalSeconds);
        if (_clock is null)
        {
            _clock = new MotionValue<double>(this, 0, MotionVectors.Double);
            _clock.Changed += elapsed =>
            {
                if (_playing && elapsed >= _totalSeconds)
                {
                    _playing = false;
                }
                InvalidateVisual();
            };
        }
        _playing = false;
        _clock.Jump(0);
        _playing = true;
        _ = _clock.AnimateTo(_totalSeconds, MotionSpec.Tween(TimeSpan.FromSeconds(_totalSeconds), s_linear));
        InvalidateVisual();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty)
        {
            AutomationProperties.SetName(this, Text ?? string.Empty);
            InvalidateLayouts();
        }
        else if (change.Property == ForegroundProperty || change.Property == FontFamilyProperty
                 || change.Property == FontSizeProperty || change.Property == FontWeightProperty
                 || change.Property == LeadingProperty)
        {
            InvalidateLayouts();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _clock?.Stop();
        _playing = false;
        ClearWords();
    }

    private void InvalidateLayouts()
    {
        _builtWidth = -1;
        InvalidateMeasure();
        InvalidateVisual();
    }

    private void ClearWords()
    {
        for (var i = 0; i < _words.Count; i++)
        {
            _words[i].Dispose();
        }
        _words.Clear();
    }

    private static int CountWords(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return 0;
        }
        var count = 0;
        var inWord = false;
        foreach (var ch in text)
        {
            if (char.IsWhiteSpace(ch))
            {
                inWord = false;
            }
            else if (!inWord)
            {
                inWord = true;
                count++;
            }
        }
        return count;
    }

    private void EnsureWords(double maxWidth)
    {
        var text = Text ?? string.Empty;
        var fontSize = FontSize > 0 ? FontSize : 52;
        var family = FontFamily ?? FontFamily.Default;
        var weight = FontWeight;
        var foreground = Foreground ?? Brushes.White;
        var leading = Leading > 0 ? Leading : 1.08;
        var limit = double.IsInfinity(maxWidth) || maxWidth <= 0 ? 780 : maxWidth;

        if (_builtText == text && ReferenceEquals(_builtFamily, family) && Math.Abs(_builtFontSize - fontSize) < 0.01
            && _builtWeight == weight && ReferenceEquals(_builtForeground, foreground)
            && Math.Abs(_builtLeading - leading) < 0.001 && Math.Abs(_builtWidth - limit) < 0.5)
        {
            return;
        }

        ClearWords();
        _builtText = text;
        _builtFamily = family;
        _builtFontSize = fontSize;
        _builtWeight = weight;
        _builtForeground = foreground;
        _builtLeading = leading;
        _builtWidth = limit;

        if (string.IsNullOrWhiteSpace(text))
        {
            _measuredSize = default;
            return;
        }

        var typeface = new Typeface(family, FontStyle.Normal, weight);
        var spaceWidth = fontSize * 0.28;
        using (var spaceLayout = new TextLayout(" ", typeface, fontSize, foreground))
        {
            if (spaceLayout.WidthIncludingTrailingWhitespace > 0)
            {
                spaceWidth = spaceLayout.WidthIncludingTrailingWhitespace;
            }
        }

        var tokens = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var built = new List<WordSlot>(tokens.Length);
        for (var i = 0; i < tokens.Length; i++)
        {
            var layout = new TextLayout(tokens[i], typeface, fontSize, foreground);
            built.Add(new WordSlot
            {
                Word = tokens[i],
                Layout = layout,
                Width = layout.WidthIncludingTrailingWhitespace,
                Index = i
            });
        }

        var baseLines = WrapLines(built, limit, spaceWidth);
        if (baseLines.Count > 1)
        {
            var lo = limit * 0.52;
            var hi = limit;
            for (var step = 0; step < 8; step++)
            {
                var mid = (lo + hi) * 0.5;
                if (WrapLines(built, mid, spaceWidth).Count <= baseLines.Count)
                {
                    hi = mid;
                }
                else
                {
                    lo = mid;
                }
            }
            baseLines = WrapLines(built, hi, spaceWidth);
        }

        var lineHeight = fontSize * leading;
        var maxLineWidth = 0d;
        for (var lineIdx = 0; lineIdx < baseLines.Count; lineIdx++)
        {
            var line = baseLines[lineIdx];
            var lineWidth = 0d;
            for (var j = 0; j < line.Count; j++)
            {
                lineWidth += line[j].Width;
                if (j > 0)
                {
                    lineWidth += spaceWidth;
                }
            }
            maxLineWidth = Math.Max(maxLineWidth, lineWidth);
        }

        var totalWidth = Math.Min(limit, Math.Ceiling(maxLineWidth));
        for (var lineIdx = 0; lineIdx < baseLines.Count; lineIdx++)
        {
            var line = baseLines[lineIdx];
            var lineWidth = 0d;
            for (var j = 0; j < line.Count; j++)
            {
                lineWidth += line[j].Width;
                if (j > 0)
                {
                    lineWidth += spaceWidth;
                }
            }
            var x = Math.Max(0, (totalWidth - lineWidth) * 0.5);
            var y = lineIdx * lineHeight;
            for (var j = 0; j < line.Count; j++)
            {
                var slot = line[j];
                slot.X = x;
                slot.Y = y;
                _words.Add(slot);
                x += slot.Width + spaceWidth;
            }
        }

        var descenderRoom = fontSize * 0.22;
        _measuredSize = new Size(totalWidth, Math.Max(lineHeight, baseLines.Count * lineHeight + descenderRoom));
    }

    private static List<List<WordSlot>> WrapLines(List<WordSlot> words, double limit, double spaceWidth)
    {
        var lines = new List<List<WordSlot>>();
        var current = new List<WordSlot>();
        var currentWidth = 0d;
        for (var i = 0; i < words.Count; i++)
        {
            var word = words[i];
            var needed = current.Count == 0 ? word.Width : currentWidth + spaceWidth + word.Width;
            if (current.Count > 0 && needed > limit)
            {
                lines.Add(current);
                current = new List<WordSlot> { word };
                currentWidth = word.Width;
            }
            else
            {
                current.Add(word);
                currentWidth = needed;
            }
        }
        if (current.Count > 0)
        {
            lines.Add(current);
        }
        return lines;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        EnsureWords(availableSize.Width);
        return _measuredSize;
    }

    public override void Render(DrawingContext context)
    {
        if (_words.Count == 0)
        {
            return;
        }
        var offsetX = Math.Max(0, (Bounds.Width - _measuredSize.Width) * 0.5);
        var playing = _playing && _clock is not null;
        var elapsed = _clock?.Value ?? double.MaxValue;
        var stagger = Math.Min(WordStaggerSeconds, 0.36 / Math.Max(1, _words.Count));

        for (var i = 0; i < _words.Count; i++)
        {
            var slot = _words[i];
            var x = offsetX + slot.X;
            var y = slot.Y;
            if (!playing)
            {
                slot.Layout.Draw(context, new Point(x, y));
                continue;
            }

            var delay = slot.Index * stagger;
            if (!_fullMotion)
            {
                var t = Math.Clamp((elapsed - delay) / ArcMotionPresets.Fast.TotalSeconds, 0, 1);
                var alpha = ArcEasings.Standard.Ease(t);
                if (alpha <= 0.001)
                {
                    continue;
                }
                using (context.PushOpacity(alpha))
                {
                    slot.Layout.Draw(context, new Point(x, y));
                }
                continue;
            }

            var riseT = Math.Clamp((elapsed - delay) / RiseSeconds, 0, 1);
            var fadeT = Math.Clamp((elapsed - delay) / FadeSeconds, 0, 1);
            var focusT = Math.Clamp((elapsed - delay) / FocusSeconds, 0, 1);
            var rise = ArcEasings.Enter.Ease(riseT);
            var opacity = ArcEasings.Standard.Ease(fadeT);
            var focus = ArcEasings.Enter.Ease(focusT);

            if (rise >= 0.999 && opacity >= 0.999 && focus >= 0.999)
            {
                slot.Layout.Draw(context, new Point(x, y));
                continue;
            }
            if (opacity <= 0.001)
            {
                continue;
            }

            var dy = Math.Max(10, FontSize * 0.32) * (1.0 - rise);
            var blur = BlurStartPx * (1.0 - focus);
            var effect = ArcBlur.Get(blur);
            using (context.PushOpacity(opacity))
            {
                if (effect is null)
                {
                    slot.Layout.Draw(context, new Point(x, y + dy));
                }
                else
                {
                    var bounds = new Rect(x - 10, y + dy - 6, slot.Width + 20, slot.Layout.Height + 14);
                    using (context.PushEffect(effect, bounds))
                    {
                        slot.Layout.Draw(context, new Point(x, y + dy));
                    }
                }
            }
        }
    }
}
