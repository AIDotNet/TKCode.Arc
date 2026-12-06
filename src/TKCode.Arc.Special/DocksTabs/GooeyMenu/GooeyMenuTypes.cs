using System.Windows.Input;
using Avalonia;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>The direction in which a <see cref="GooeyMenu"/>'s action bubbles bud out from the trigger.</summary>
public enum GooeyMenuDirection
{
    /// <summary>Bubbles bud upward from the trigger (the first sits just above it).</summary>
    Up,

    /// <summary>Bubbles bud downward from the trigger (the first sits just below it).</summary>
    Down,

    /// <summary>Bubbles bud to the left of the trigger (the first sits just to its left).</summary>
    Left,

    /// <summary>Bubbles bud to the right of the trigger (the first sits just to its right).</summary>
    Right
}

/// <summary>
/// Which side of the bubbles a vertical <see cref="GooeyMenu"/> (<see cref="GooeyMenuDirection.Up"/> or
/// <see cref="GooeyMenuDirection.Down"/>) places its label pills on. Horizontal menus always place the active label
/// above the hovered or focused bubble.
/// </summary>
public enum GooeyMenuLabelSide
{
    /// <summary>Before the bubbles in reading direction (left in left-to-right layouts).</summary>
    Start,

    /// <summary>After the bubbles in reading direction (right in left-to-right layouts).</summary>
    End
}

/// <summary>
/// One action bubble of a <see cref="GooeyMenu"/>: a stroked glyph, a label pill (also its accessible name), an
/// optional shortcut key and command. Set <see cref="IsVisible"/> to <c>false</c> to remove it from layout and
/// navigation; set <see cref="IsEnabled"/> to <c>false</c> to keep its slot but make it inert.
/// </summary>
public class GooeyMenuItem : AvaloniaObject
{
    /// <summary>Application-defined identifier for this action; the menu does not read it.</summary>
    public static readonly StyledProperty<string?> IdProperty =
        AvaloniaProperty.Register<GooeyMenuItem, string?>(nameof(Id));

    /// <summary>Visible label shown in the floating pill and used as the action's accessible name.</summary>
    public static readonly StyledProperty<string?> LabelProperty =
        AvaloniaProperty.Register<GooeyMenuItem, string?>(nameof(Label));

    /// <summary>A 24 × 24 stroked Lucide glyph drawn inside the bubble (for example <c>ArcIcons.FileText</c>).</summary>
    public static readonly StyledProperty<Geometry?> GlyphProperty =
        AvaloniaProperty.Register<GooeyMenuItem, Geometry?>(nameof(Glyph));

    /// <summary>
    /// Optional single-character keyboard shortcut shown beside the label and active while the menu is open (for
    /// example <c>"N"</c>).
    /// </summary>
    public static readonly StyledProperty<string?> ShortcutProperty =
        AvaloniaProperty.Register<GooeyMenuItem, string?>(nameof(Shortcut));

    /// <summary>Marks a destructive action (delete, remove): once emerged, its bubble takes the theme's danger color.</summary>
    public static readonly StyledProperty<bool> IsDangerProperty =
        AvaloniaProperty.Register<GooeyMenuItem, bool>(nameof(IsDanger));

    /// <summary>Command executed when the action is invoked.</summary>
    public static readonly StyledProperty<ICommand?> CommandProperty =
        AvaloniaProperty.Register<GooeyMenuItem, ICommand?>(nameof(Command));

    /// <summary>Parameter passed to <see cref="Command"/>.</summary>
    public static readonly StyledProperty<object?> CommandParameterProperty =
        AvaloniaProperty.Register<GooeyMenuItem, object?>(nameof(CommandParameter));

    /// <summary>Whether the action can be invoked and focused by keyboard (default <c>true</c>).</summary>
    public static readonly StyledProperty<bool> IsEnabledProperty =
        AvaloniaProperty.Register<GooeyMenuItem, bool>(nameof(IsEnabled), true);

    /// <summary>Whether the action occupies a bubble slot (default <c>true</c>); hidden items take no slot.</summary>
    public static readonly StyledProperty<bool> IsVisibleProperty =
        AvaloniaProperty.Register<GooeyMenuItem, bool>(nameof(IsVisible), true);

    /// <summary>Arbitrary data attached to the action; the menu does not read it.</summary>
    public static readonly StyledProperty<object?> TagProperty =
        AvaloniaProperty.Register<GooeyMenuItem, object?>(nameof(Tag));

    /// <inheritdoc cref="IdProperty"/>
    public string? Id
    {
        get => GetValue(IdProperty);
        set => SetValue(IdProperty, value);
    }

    /// <inheritdoc cref="LabelProperty"/>
    public string? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <inheritdoc cref="GlyphProperty"/>
    public Geometry? Glyph
    {
        get => GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    /// <inheritdoc cref="ShortcutProperty"/>
    public string? Shortcut
    {
        get => GetValue(ShortcutProperty);
        set => SetValue(ShortcutProperty, value);
    }

    /// <inheritdoc cref="IsDangerProperty"/>
    public bool IsDanger
    {
        get => GetValue(IsDangerProperty);
        set => SetValue(IsDangerProperty, value);
    }

    /// <inheritdoc cref="CommandProperty"/>
    public ICommand? Command
    {
        get => GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    /// <inheritdoc cref="CommandParameterProperty"/>
    public object? CommandParameter
    {
        get => GetValue(CommandParameterProperty);
        set => SetValue(CommandParameterProperty, value);
    }

    /// <inheritdoc cref="IsEnabledProperty"/>
    public bool IsEnabled
    {
        get => GetValue(IsEnabledProperty);
        set => SetValue(IsEnabledProperty, value);
    }

    /// <inheritdoc cref="IsVisibleProperty"/>
    public bool IsVisible
    {
        get => GetValue(IsVisibleProperty);
        set => SetValue(IsVisibleProperty, value);
    }

    /// <inheritdoc cref="TagProperty"/>
    public object? Tag
    {
        get => GetValue(TagProperty);
        set => SetValue(TagProperty, value);
    }

    internal GooeyMenu? Owner { get; set; }

    internal bool MatchesShortcut(string? symbol) =>
        Shortcut is { Length: > 0 } shortcut
        && symbol is { Length: > 0 }
        && string.Equals(shortcut.Trim(), symbol.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != TagProperty && change.Property != CommandParameterProperty)
        {
            Owner?.OnItemPropertyChanged(this, change.Property);
        }
    }

    /// <inheritdoc />
    public override string ToString() => Label ?? Id ?? string.Empty;
}

/// <summary>Event arguments for <see cref="GooeyMenu.ItemInvoked"/>.</summary>
public sealed class GooeyMenuItemInvokedEventArgs : RoutedEventArgs
{
    /// <summary>Creates the arguments for the invoked <paramref name="item"/> at <paramref name="index"/>.</summary>
    /// <param name="routedEvent">The routed event being raised.</param>
    /// <param name="item">The action item that was invoked.</param>
    /// <param name="index">The zero-based index of <paramref name="item"/> in the menu's item list.</param>
    public GooeyMenuItemInvokedEventArgs(RoutedEvent routedEvent, GooeyMenuItem item, int index) : base(routedEvent)
    {
        Item = item;
        Index = index;
    }

    /// <summary>The action item that was invoked.</summary>
    public GooeyMenuItem Item { get; }

    /// <summary>Zero-based index of <see cref="Item"/> in the menu's source items.</summary>
    public int Index { get; }
}

/// <summary>Event arguments for <see cref="GooeyMenu.IsOpenChanged"/>.</summary>
public sealed class GooeyMenuOpenChangedEventArgs : RoutedEventArgs
{
    /// <summary>Creates the arguments reporting the new open state.</summary>
    /// <param name="routedEvent">The routed event being raised.</param>
    /// <param name="isOpen">Whether the menu is now open.</param>
    public GooeyMenuOpenChangedEventArgs(RoutedEvent routedEvent, bool isOpen) : base(routedEvent)
    {
        IsOpen = isOpen;
    }

    /// <summary>Whether the menu is now open.</summary>
    public bool IsOpen { get; }
}

/// <summary>
/// Analytical tangent-continuous cubic-Bezier liquid neck connecting two circles, emitted clockwise for union with
/// clockwise circles under <see cref="FillRule.NonZero"/>.
/// </summary>
internal readonly record struct MetaballBridge(
    Point P1B,
    Point H1B,
    Point H2B,
    Point P2B,
    Point P2A,
    Point H2A,
    Point H1A,
    Point P1A,
    double WaistHalfWidth,
    double SeparationRatio);

/// <summary>
/// Analytical metaball bridge geometry based on Hiroyuki Sato's tangent-circle cubic-Bezier formulation, extended with
/// smooth continuous waist pinching so liquid necks thin smoothly down to surface-tension snap-off with zero abrupt
/// pop and guaranteed non-crossing curves for arbitrary unequal radii.
/// </summary>
internal static class GooeyMenuMetaball
{
    private const double BaseSpread = 0.52;
    private const double HandleLenRate = 2.4;

    /// <summary>
    /// Maximum edge-to-edge gap over which a liquid neck bridges two circles of radii <paramref name="r1"/> and
    /// <paramref name="r2"/> for a menu with resting bubble gap <paramref name="gap"/>. At default sizing (56 px
    /// trigger, 44.8 px bubble, 14 px gap) this snaps cleanly before the 14 px rest gap while allowing a hovered bubble
    /// (+12% swell, 11.3 px edge gap) to bulge organically toward its neighbours.
    /// </summary>
    public static double BridgeReach(double r1, double r2, double gap)
    {
        var minR = Math.Min(r1, r2);
        var maxByRadius = 0.65 * minR;
        if (maxByRadius <= 0)
        {
            return 0;
        }
        var target = gap > 0 ? gap * 0.92 : 6.0;
        return Math.Clamp(target, Math.Min(6.0, maxByRadius), maxByRadius);
    }

    /// <summary>
    /// Computes the exact tangent-continuous liquid neck between circle (<paramref name="c1"/>, <paramref name="r1"/>)
    /// and circle (<paramref name="c2"/>, <paramref name="r2"/>) when their edge gap is within <paramref name="maxGap"/>.
    /// Returns <c>false</c> when either circle is degenerate, one contains the other, or the circles have snapped apart.
    /// </summary>
    public static bool TryComputeBridge(
        Point c1,
        double r1,
        Point c2,
        double r2,
        double maxGap,
        out MetaballBridge bridge)
    {
        bridge = default;
        if (r1 <= 0.5 || r2 <= 0.5 || maxGap <= 0)
        {
            return false;
        }

        var dx = c2.X - c1.X;
        var dy = c2.Y - c1.Y;
        var d = Math.Sqrt(dx * dx + dy * dy);
        if (!double.IsFinite(d) || d <= Math.Abs(r1 - r2) + 1e-3)
        {
            return false;
        }

        var sumR = r1 + r2;
        var maxDist = sumR + maxGap;
        if (d >= maxDist)
        {
            return false;
        }

        var baseAngle = Math.Atan2(dy, dx);
        var u1 = 0.0;
        var u2 = 0.0;
        if (d < sumR)
        {
            u1 = Math.Acos(Math.Clamp((r1 * r1 + d * d - r2 * r2) / (2.0 * r1 * d), -1.0, 1.0));
            u2 = Math.Acos(Math.Clamp((r2 * r2 + d * d - r1 * r1) / (2.0 * r2 * d), -1.0, 1.0));
        }

        // External common tangent angle relative to the c1 -> c2 axis.
        var extAngle = Math.Acos(Math.Clamp((r1 - r2) / d, -1.0, 1.0));

        // Separation ratio: 0 while overlapping or touching, rising to 1 at snap-off.
        var s = d <= sumR ? 0.0 : Math.Clamp((d - sumR) / maxGap, 0.0, 1.0);
        var spread = s <= 0.0 ? BaseSpread : BaseSpread * (1.0 - 0.80 * Math.Pow(s, 1.4));

        var alpha1 = u1 + (extAngle - u1) * spread;
        var beta2 = u2 + (Math.PI - extAngle - u2) * spread;

        var angle1A = baseAngle + alpha1;
        var angle1B = baseAngle - alpha1;
        var angle2A = baseAngle + Math.PI - beta2;
        var angle2B = baseAngle - Math.PI + beta2;

        var p1A = new Point(c1.X + Math.Cos(angle1A) * r1, c1.Y + Math.Sin(angle1A) * r1);
        var p1B = new Point(c1.X + Math.Cos(angle1B) * r1, c1.Y + Math.Sin(angle1B) * r1);
        var p2A = new Point(c2.X + Math.Cos(angle2A) * r2, c2.Y + Math.Sin(angle2A) * r2);
        var p2B = new Point(c2.X + Math.Cos(angle2B) * r2, c2.Y + Math.Sin(angle2B) * r2);

        var cdx = p2A.X - p1A.X;
        var cdy = p2A.Y - p1A.Y;
        var chord = Math.Sqrt(cdx * cdx + cdy * cdy);
        if (chord <= 1e-4)
        {
            return false;
        }

        var d2Base = Math.Min(spread * HandleLenRate, chord / sumR) * Math.Min(1.0, (2.0 * d) / sumR);
        var h1 = r1 * d2Base;
        var h2 = r2 * d2Base;

        // Perpendicular heights of the attachment anchors from the center axis.
        var y1 = r1 * Math.Sin(alpha1);
        var y2 = r2 * Math.Sin(beta2);
        var cosA1 = Math.Cos(alpha1);
        var cosB2 = Math.Cos(beta2);

        // Concavity ceiling proven to keep both cubic Bezier flanks strictly non-crossing for arbitrary radii.
        var cMax = (y1 + y2) > 1e-6 ? (8.0 * Math.Sqrt(Math.Max(0, y1 * y2))) / (3.0 * (y1 + y2)) * 0.97 : 0.0;
        var pinchH1 = cosA1 > 0.02 ? (cMax * y1) / cosA1 : double.PositiveInfinity;
        var pinchH2 = cosB2 > 0.02 ? (cMax * y2) / cosB2 : double.PositiveInfinity;

        if (s > 0.0)
        {
            var pinchBlend = Math.Pow(s, 1.25);
            if (double.IsFinite(pinchH1) && pinchH1 > h1)
            {
                h1 += (pinchH1 - h1) * pinchBlend;
            }
            if (double.IsFinite(pinchH2) && pinchH2 > h2)
            {
                h2 += (pinchH2 - h2) * pinchBlend;
            }
        }

        // Enforce axis non-crossing cap.
        if (double.IsFinite(pinchH1))
        {
            h1 = Math.Min(h1, pinchH1);
        }
        if (double.IsFinite(pinchH2))
        {
            h2 = Math.Min(h2, pinchH2);
        }

        // Enforce axial monotonicity cap so handles never loop past each other.
        var axialSpan = d - r1 * cosA1 - r2 * cosB2;
        var projSum = h1 * Math.Sin(alpha1) + h2 * Math.Sin(beta2);
        if (axialSpan > 0.5 && projSum > 0.95 * axialSpan)
        {
            var scale = (0.95 * axialSpan) / projSum;
            h1 *= scale;
            h2 *= scale;
        }

        h1 = Math.Clamp(h1, 0.0, 0.55 * chord);
        h2 = Math.Clamp(h2, 0.0, 0.55 * chord);

        var t1A = angle1A - Math.PI / 2.0;
        var t2A = angle2A + Math.PI / 2.0;
        var t1B = angle1B + Math.PI / 2.0;
        var t2B = angle2B - Math.PI / 2.0;

        var h1A = new Point(p1A.X + Math.Cos(t1A) * h1, p1A.Y + Math.Sin(t1A) * h1);
        var h2A = new Point(p2A.X + Math.Cos(t2A) * h2, p2A.Y + Math.Sin(t2A) * h2);
        var h1B = new Point(p1B.X + Math.Cos(t1B) * h1, p1B.Y + Math.Sin(t1B) * h1);
        var h2B = new Point(p2B.X + Math.Cos(t2B) * h2, p2B.Y + Math.Sin(t2B) * h2);

        // Exact half-width of the liquid waist at t = 0.5 along the cubic flank.
        var waist = 0.5 * (y1 + y2) - 0.375 * (h1 * cosA1 + h2 * cosB2);
        if (waist <= 1e-4)
        {
            return false;
        }

        bridge = new MetaballBridge(p1B, h1B, h2B, p2B, p2A, h2A, h1A, p1A, waist, s);
        return true;
    }

    /// <summary>Appends <paramref name="bridge"/> to <paramref name="ctx"/> as a closed clockwise figure.</summary>
    public static void AddTo(StreamGeometryContext ctx, in MetaballBridge bridge)
    {
        ctx.BeginFigure(bridge.P1B, isFilled: true);
        ctx.CubicBezierTo(bridge.H1B, bridge.H2B, bridge.P2B);
        ctx.LineTo(bridge.P2A);
        ctx.CubicBezierTo(bridge.H2A, bridge.H1A, bridge.P1A);
        ctx.EndFigure(isClosed: true);
    }
}
