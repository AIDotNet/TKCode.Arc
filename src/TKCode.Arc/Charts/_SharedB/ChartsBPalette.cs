using TKCode.Arc.DesignTokens;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;

namespace TKCode.Arc;

/// <summary>
/// ArcDesign colors, shadows and type for the self-drawn charts of team B. Every value follows its token through
/// <see cref="ResourceNodeExtensions.GetResourceObservable(IResourceHost, object, Func{object?, object?}?)"/>, so a theme,
/// accent or dark-mode change repaints the owner. Small on purpose: swap for the chart foundation later.
/// </summary>
internal sealed class ChartsBPalette
{
    private static readonly ArcDesignTokenKind[] s_colorKinds =
    [
        ArcDesignTokenKind.Foreground, ArcDesignTokenKind.TextSecondary, ArcDesignTokenKind.TextMuted, ArcDesignTokenKind.Background,
        ArcDesignTokenKind.Border, ArcDesignTokenKind.BorderSubtle, ArcDesignTokenKind.BorderStrong, ArcDesignTokenKind.Surface,
        ArcDesignTokenKind.SurfaceRaised, ArcDesignTokenKind.Accent, ArcDesignTokenKind.AccentStrong, ArcDesignTokenKind.Success,
        ArcDesignTokenKind.Warning, ArcDesignTokenKind.Danger, ArcDesignTokenKind.Series1, ArcDesignTokenKind.Series2,
        ArcDesignTokenKind.Series3, ArcDesignTokenKind.Series4, ArcDesignTokenKind.FocusRing
    ];

    private readonly Control _owner;
    private readonly Color[] _colors = new Color[s_colorKinds.Length];
    private readonly Dictionary<Color, IImmutableSolidColorBrush> _brushes = new();
    private readonly Dictionary<(Color, double, PenLineCap), IPen> _pens = new();
    private readonly List<IDisposable> _subscriptions = new();
    private readonly Action _changed;
    private readonly Action _notify;
    private bool _notifyPending;
    private bool _subscribing;

    public ChartsBPalette(Control owner, Action changed)
    {
        _owner = owner;
        _changed = changed;
        _notify = NotifyChanged;
        _colors[0] = Colors.Black;
        _colors[7] = Colors.White;
        Subscribe();
        owner.AttachedToVisualTree += OnAttached;
        owner.DetachedFromVisualTree += OnDetached;
    }

    private void OnAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (_subscriptions.Count == 0)
        {
            Subscribe();
        }
    }

    private void OnDetached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        for (var i = 0; i < _subscriptions.Count; i++)
        {
            _subscriptions[i].Dispose();
        }
        _subscriptions.Clear();
        _brushes.Clear();
        _fadedBrushes.Clear();
        _pens.Clear();
        _fadedPens.Clear();
    }

    private void Subscribe()
    {
        var owner = _owner;
        var before = Version;
        _subscribing = true;
        try
        {
            for (var i = 0; i < s_colorKinds.Length; i++)
            {
                var index = i;
                Watch(owner, s_colorKinds[i], value =>
                {
                    if (ToColor(value) is { } color && _colors[index] != color)
                    {
                        _colors[index] = color;
                        return true;
                    }
                    return false;
                });
            }
            Watch(owner, ArcDesignTokenKind.ShadowFloating, value =>
            {
                var next = value is BoxShadows s ? s : default;
                if (ShadowFloating.Equals(next))
                {
                    return false;
                }
                ShadowFloating = next;
                return true;
            });
            Watch(owner, ArcDesignTokenKind.ShadowRaised, value =>
            {
                var next = value is BoxShadows s ? s : default;
                if (ShadowRaised.Equals(next))
                {
                    return false;
                }
                ShadowRaised = next;
                return true;
            });
            Watch(owner, ArcDesignTokenKind.BodyFontFamily, value =>
            {
                var next = value as FontFamily ?? FontFamily.Default;
                if (Equals(BodyFont, next))
                {
                    return false;
                }
                BodyFont = next;
                return true;
            });
            Watch(owner, ArcDesignTokenKind.DisplayFontFamily, value =>
            {
                var next = value as FontFamily ?? FontFamily.Default;
                if (Equals(DisplayFont, next))
                {
                    return false;
                }
                DisplayFont = next;
                return true;
            });
            Watch(owner, ArcDesignTokenKind.TypeXS, value =>
            {
                var next = value is double d ? d : 12;
                if (TypeXS == next)
                {
                    return false;
                }
                TypeXS = next;
                return true;
            });
            Watch(owner, ArcDesignTokenKind.TypeSM, value =>
            {
                var next = value is double d ? d : 14;
                if (TypeSM == next)
                {
                    return false;
                }
                TypeSM = next;
                return true;
            });
            Watch(owner, ArcDesignTokenKind.TypeBase, value =>
            {
                var next = value is double d ? d : 16;
                if (TypeBase == next)
                {
                    return false;
                }
                TypeBase = next;
                return true;
            });
            Watch(owner, ArcDesignTokenKind.RadiusControl, value =>
            {
                var next = value is CornerRadius r ? r.TopLeft : 18;
                if (RadiusControl == next)
                {
                    return false;
                }
                RadiusControl = next;
                return true;
            });
        }
        finally
        {
            _subscribing = false;
        }
        if (Version != before)
        {
            ScheduleChanged();
        }
    }

    /// <summary>Incremented on every token change; text and geometry caches compare against it.</summary>
    public int Version { get; private set; }

    public Color Foreground => _colors[0];
    public Color TextSecondary => _colors[1];
    public Color TextMuted => _colors[2];
    public Color Background => _colors[3];
    public Color Border => _colors[4];
    public Color BorderSubtle => _colors[5];
    public Color BorderStrong => _colors[6];
    public Color Surface => _colors[7];
    public Color SurfaceRaised => _colors[8];
    public Color Accent => _colors[9];
    public Color AccentStrong => _colors[10];
    public Color Success => _colors[11];
    public Color Warning => _colors[12];
    public Color Danger => _colors[13];
    public Color FocusRing => _colors[18];

    /// <summary>Series1..4 by zero-based index.</summary>
    public Color Series(int index) => _colors[14 + Math.Clamp(index, 0, 3)];

    public BoxShadows ShadowFloating { get; private set; }
    public BoxShadows ShadowRaised { get; private set; }
    public FontFamily BodyFont { get; private set; } = FontFamily.Default;
    public FontFamily DisplayFont { get; private set; } = FontFamily.Default;
    public double TypeXS { get; private set; } = 12;
    public double TypeSM { get; private set; } = 14;
    public double TypeBase { get; private set; } = 16;
    public double RadiusControl { get; private set; } = 18;

    /// <summary>A cached brush for a resting color (animated colors should use a fresh immutable brush instead).</summary>
    public IImmutableSolidColorBrush Brush(Color color)
    {
        if (!_brushes.TryGetValue(color, out var brush))
        {
            if (_brushes.Count > 512)
            {
                _brushes.Clear();
            }
            brush = new ImmutableSolidColorBrush(color);
            _brushes[color] = brush;
        }
        return brush;
    }

    /// <summary>
    /// A cached brush for a resting color drawn at <paramref name="opacity"/>: what the color looks like under a
    /// <c>PushOpacity</c> of that value (the renderer multiplies a brush's opacity into the paint the same way), without
    /// the opacity push. For flat single fills only; overlapping draws need the push.
    /// </summary>
    public IImmutableSolidColorBrush Brush(Color color, double opacity)
    {
        if (opacity >= 1)
        {
            return Brush(color);
        }
        var key = (color, opacity);
        if (!_fadedBrushes.TryGetValue(key, out var brush))
        {
            if (_fadedBrushes.Count > 512)
            {
                _fadedBrushes.Clear();
            }
            brush = new ImmutableSolidColorBrush(color, opacity);
            _fadedBrushes[key] = brush;
        }
        return brush;
    }

    private readonly Dictionary<(Color, double), IImmutableSolidColorBrush> _fadedBrushes = new();
    private readonly Dictionary<(Color, double, double, PenLineCap), IPen> _fadedPens = new();

    /// <summary>A cached pen for a resting color.</summary>
    public IPen Pen(Color color, double thickness, PenLineCap cap = PenLineCap.Flat)
    {
        var key = (color, thickness, cap);
        if (!_pens.TryGetValue(key, out var pen))
        {
            if (_pens.Count > 256)
            {
                _pens.Clear();
            }
            pen = new ImmutablePen(Brush(color), thickness, null, cap, PenLineJoin.Round);
            _pens[key] = pen;
        }
        return pen;
    }

    /// <summary>A cached pen whose brush carries <paramref name="opacity"/> (see <see cref="Brush(Color, double)"/>).</summary>
    public IPen Pen(Color color, double thickness, double opacity, PenLineCap cap = PenLineCap.Flat)
    {
        if (opacity >= 1)
        {
            return Pen(color, thickness, cap);
        }
        var key = (color, thickness, opacity, cap);
        if (!_fadedPens.TryGetValue(key, out var pen))
        {
            if (_fadedPens.Count > 256)
            {
                _fadedPens.Clear();
            }
            pen = new ImmutablePen(Brush(color, opacity), thickness, null, cap, PenLineJoin.Round);
            _fadedPens[key] = pen;
        }
        return pen;
    }

    public Typeface Body(FontWeight weight = FontWeight.Normal) => new(BodyFont, FontStyle.Normal, weight);

    private void Watch(Control owner, ArcDesignTokenKind kind, Func<object?, bool> apply)
        => _subscriptions.Add(owner.GetResourceObservable(ArcDesignTokens.Key(kind)).Subscribe(new Observer(value =>
        {
            if (value == AvaloniaProperty.UnsetValue)
            {
                return;
            }
            if (!apply(value))
            {
                return;
            }
            Version++;
            if (!_subscribing)
            {
                ScheduleChanged();
            }
        })));

    private void ScheduleChanged()
    {
        if (_notifyPending)
        {
            return;
        }
        _notifyPending = true;
        Dispatcher.UIThread.Post(_notify, DispatcherPriority.Render);
    }

    private void NotifyChanged()
    {
        _notifyPending = false;
        if (_subscriptions.Count == 0)
        {
            return;
        }
        _changed();
    }

    private static Color? ToColor(object? value) => value switch
    {
        ISolidColorBrush brush => brush.Color,
        Color color => color,
        _ => null
    };

    private sealed class Observer(Action<object?> next) : IObserver<object?>
    {
        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }

        public void OnNext(object? value) => next(value);
    }
}
