using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// Wraps <see cref="LazyFocusRing"/> for controls whose frame corner radius comes from a dynamic token or property
/// (such as <see cref="ArcDesignTokenKind.RadiusControl"/>), keeping the outer focus ring concentric with the inner
/// frame across theme overrides, compact density, and zero-radius presets.
/// </summary>
internal sealed class ConcentricFocusRing
{
    private readonly LazyFocusRing _ring;
    private readonly Func<CornerRadius> _innerRadius;
    private Border? _appliedRing;

    public ConcentricFocusRing(Control owner, object marginKey, Func<CornerRadius> innerRadius)
    {
        _innerRadius = innerRadius;
        _ring = new LazyFocusRing(owner, marginKey, ArcDesignTokens.Key(ArcDesignTokenKind.RadiusControl));
    }

    public Border? Ring => _ring.Ring;

    public bool IsAllowed
    {
        get => _ring.IsAllowed;
        set => _ring.IsAllowed = value;
    }

    public void Attach(Panel? host, bool below = false)
    {
        DetachAppliedRing();
        _ring.Attach(host, below);
        SyncAppliedRing();
    }

    public void Update()
    {
        _ring.Update();
        SyncAppliedRing();
    }

    public void SyncRadius()
    {
        if (_ring.Ring is not { } ring)
        {
            return;
        }
        ring.CornerRadius = Concentric(_innerRadius(), ring.Margin);
    }

    internal static CornerRadius Concentric(CornerRadius inner, Thickness margin)
    {
        var left = Math.Max(0, -margin.Left);
        var top = Math.Max(0, -margin.Top);
        var right = Math.Max(0, -margin.Right);
        var bottom = Math.Max(0, -margin.Bottom);
        return new CornerRadius(
            inner.TopLeft > 0 ? inner.TopLeft + Math.Max(left, top) : 0,
            inner.TopRight > 0 ? inner.TopRight + Math.Max(right, top) : 0,
            inner.BottomRight > 0 ? inner.BottomRight + Math.Max(right, bottom) : 0,
            inner.BottomLeft > 0 ? inner.BottomLeft + Math.Max(left, bottom) : 0);
    }

    private void SyncAppliedRing()
    {
        var ring = _ring.Ring;
        if (!ReferenceEquals(ring, _appliedRing))
        {
            DetachAppliedRing();
            if (ring is not null)
            {
                _appliedRing = ring;
                ring.PropertyChanged += OnRingPropertyChanged;
            }
        }
        SyncRadius();
    }

    private void DetachAppliedRing()
    {
        if (_appliedRing is not null)
        {
            _appliedRing.PropertyChanged -= OnRingPropertyChanged;
            _appliedRing = null;
        }
    }

    private void OnRingPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Layoutable.MarginProperty)
        {
            SyncRadius();
        }
    }
}
