using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Avalonia.Platform;
using TKCode.Arc.DesignTokens;

namespace TKCode.Arc;

// Drawing: grounded shadow, 3D-projected hardened brushed-steel shackle with swivel and exposed short-leg chamfered tip,
// machined collar & recessed latch socket, brushed-steel body with horizontal micro-grain, diagonal studio chamfer,
// wandering/hover/focus light streak, milled keyhole with accent ignition bloom & ambient spill, lock-impact shockwave
// ring and sweeping metallic glint, plus the clipped rolling state word and description below.
public partial class PadlockToggle
{
    private const double ContainerWidthFraction = 0.56;
    private const double TopRoomRatio = 0.76;
    private const double BodyHeightRatio = 0.84;
    private const double BottomRoomRatio = 0.10;
    private const double StageHeightRatio = TopRoomRatio + BodyHeightRatio + BottomRoomRatio;
    private const double BodyRadiusRatio = 0.21;
    private const double ShackleHalfSpan = 0.255;
    private const double ShackleThickness = 0.142;
    private const double ShackleLockedStraight = 0.17;
    private const double ShackleLift = 0.23;
    private const double PerspectiveDepth = 3.6;

    private const int ShackleArchSteps = 22;
    private const int GrainSide = 256;

    // Pure-managed deterministic brushed-steel grain pixels computed once per process; each attached instance
    // uploads them into its own WriteableBitmap and disposes that bitmap cleanly on detach.
    private static readonly Lazy<int[]> s_brushedGrainPixels = new(BuildBrushedGrainPixels, LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly (double Cos, double Sin)[] s_shackleArchUnit = BuildShackleArchUnit();

    // Lazily created per instance (never static, so non-Avalonia unit tests and per-test platform isolation never share
    // platform render handles across test lifetimes; built once in EnsureLook for zero per-frame allocations).
    private Geometry? _keyholeGeometry;
    private WriteableBitmap? _grainBitmap;
    private IBrush? _grainBrush;

    // Cached look resources (rebuilt only on theme, accent, or padlock width change; zero per-frame allocations).
    private bool _lookDirty = true;
    private double _sizedForW = -1;
    private double _brushOpacity = 0.32;
    private double _captionGap = 14.0;
    private double _descGap = 4.0;

    // Body brushes & pens.
    private IImmutableBrush? _bodyFill;
    private IImmutableBrush? _bodyCurveSheen;
    private IImmutableBrush? _bodySideChamfer;
    private IImmutableBrush? _bodyDiagChamfer;
    private IImmutableBrush? _streakBrush;
    private IImmutableBrush? _streakFocusBrush;
    private IImmutableBrush? _glintBrush;
    private IImmutableBrush? _contactShadowBrush;
    private IImmutableBrush? _ambientShadowBrush;
    private IPen? _bodyEdgePen;
    private IPen? _bevelHiPen;
    private IPen? _bevelLoPen;
    private BoxShadows _bodyShadowPx;

    // Shackle, collar & socket brushes & pens.
    private IPen? _shackleShadowPen;
    private IPen? _shackleEdgePen;
    private IPen? _shackleBodyPen;
    private IPen? _shackleShadePen;
    private IPen? _shackleSpecPen;
    private IPen? _shackleGlintPen;
    private IImmutableBrush? _shackleTipFill;
    private IPen? _shackleTipRimPen;
    private IImmutableBrush? _collarFill;
    private IImmutableBrush? _collarShadowBrush;
    private IPen? _collarHiPen;
    private IPen? _collarEdgePen;
    private IImmutableBrush? _socketWellBrush;
    private IPen? _socketRimPen;

    // Keyhole & accent light brushes & pens.
    private Color _resolvedAccent;
    private IImmutableBrush? _keyholeRecessBrush;
    private IImmutableBrush? _keyholeRimHiBrush;
    private IImmutableBrush? _keyholeRimLoBrush;
    private IPen? _keyholeInnerShadowPen;
    private IImmutableBrush? _keyholeLitBrush;
    private IImmutableBrush? _keyholeHotCoreBrush;
    private IImmutableBrush? _keyholeBloomBrush;
    private IImmutableBrush? _keyholeSpillBrush;
    private IPen? _shockwavePen;

    // Cached shackle geometry (rebuilt only while shackle moves; zero allocations at rest).
    private StreamGeometry? _shackleGeometry;
    private double _cachedShackleW = -1;
    private double _cachedShackleTravel = double.NaN;
    private double _cachedShackleSwivel = double.NaN;
    private Point _cachedTipPoint;
    private double _cachedTipPersp = 1.0;

    // Cached caption TextLayouts (rebuilt only on text, font, brush, or wrap-width change).
    private bool _textDirty = true;
    private double _textLayoutLockW = -1;
    private double _textLayoutWrapW = -1;
    private TextLayout? _lockedLabelLayout;
    private TextLayout? _unlockedLabelLayout;
    private TextLayout? _lockedDescLayout;
    private TextLayout? _unlockedDescLayout;

    /// <summary>The resolved keyhole accent color (tests inspect neutral-accent fallback).</summary>
    internal Color ResolvedKeyholeAccent
    {
        get
        {
            EnsureLook();
            return _resolvedAccent;
        }
    }

    private void InvalidateLook()
    {
        _lookDirty = true;
        InvalidateVisual();
    }

    private void InvalidateText()
    {
        _textDirty = true;
        InvalidateVisual();
    }

    private void DisposeTextLayouts()
    {
        _lockedLabelLayout?.Dispose();
        _lockedLabelLayout = null;
        _unlockedLabelLayout?.Dispose();
        _unlockedLabelLayout = null;
        _lockedDescLayout?.Dispose();
        _lockedDescLayout = null;
        _unlockedDescLayout?.Dispose();
        _unlockedDescLayout = null;
        _textDirty = true;
    }

    private void DisposeRenderBitmaps()
    {
        _grainBitmap?.Dispose();
        _grainBitmap = null;
        _grainBrush = null;
        _lookDirty = true;
    }

    private Size MeasureCaption(double lockW, double wrapWidth, out double labelSlotHeight, out double descSlotHeight)
    {
        EnsureText(lockW, wrapWidth);
        var labelW = Math.Max(
            _lockedLabelLayout?.WidthIncludingTrailingWhitespace ?? 0,
            _unlockedLabelLayout?.WidthIncludingTrailingWhitespace ?? 0);
        var descW = Math.Max(
            _lockedDescLayout?.WidthIncludingTrailingWhitespace ?? 0,
            _unlockedDescLayout?.WidthIncludingTrailingWhitespace ?? 0);

        labelSlotHeight = Math.Ceiling(Math.Max(
            _lockedLabelLayout?.Height ?? 0,
            _unlockedLabelLayout?.Height ?? 0));
        descSlotHeight = Math.Ceiling(Math.Max(
            _lockedDescLayout?.Height ?? 0,
            _unlockedDescLayout?.Height ?? 0));

        var hasDesc = descSlotHeight > 0;
        var descGap = hasDesc ? ReadTokenDouble(PadlockToggleTokenKind.DescriptionGap, 4) : 0;
        var totalHeight = labelSlotHeight + descGap + descSlotHeight;
        var totalWidth = Math.Ceiling(Math.Max(labelW, descW));
        return new Size(totalWidth, totalHeight);
    }

    private void EnsureText(double lockW, double wrapWidth)
    {
        wrapWidth = Math.Max(48, wrapWidth);
        if (!_textDirty
            && Math.Abs(lockW - _textLayoutLockW) < 0.05
            && Math.Abs(wrapWidth - _textLayoutWrapW) < 0.5)
        {
            return;
        }

        _textDirty = false;
        _textLayoutLockW = lockW;
        _textLayoutWrapW = wrapWidth;

        _lockedLabelLayout?.Dispose();
        _unlockedLabelLayout?.Dispose();
        _lockedDescLayout?.Dispose();
        _unlockedDescLayout?.Dispose();

        var scale = Math.Clamp(lockW / 132.0, 0.78, 1.15);
        var labelFontSize = Math.Round(ReadTokenDouble(PadlockToggleTokenKind.LabelFontSize, 15) * scale, 1);
        var descFontSize = Math.Round(ReadTokenDouble(PadlockToggleTokenKind.DescriptionFontSize, 13) * scale, 1);

        var labelTypeface = new Typeface(FontFamily, FontStyle.Normal, FontWeight.SemiBold);
        var descTypeface = new Typeface(FontFamily, FontStyle.Normal, FontWeight.Normal);
        var primaryInk = Foreground ?? Brushes.White;
        var secondaryInk = SecondaryForeground ?? primaryInk;

        _lockedLabelLayout = BuildTextLayout(
            LockedLabel ?? string.Empty,
            labelTypeface,
            labelFontSize,
            primaryInk,
            wrapWidth,
            TextWrapping.NoWrap,
            TextTrimming.CharacterEllipsis,
            labelFontSize * 1.32,
            -0.015 * labelFontSize,
            maxLines: 1);

        _unlockedLabelLayout = BuildTextLayout(
            UnlockedLabel ?? string.Empty,
            labelTypeface,
            labelFontSize,
            primaryInk,
            wrapWidth,
            TextWrapping.NoWrap,
            TextTrimming.CharacterEllipsis,
            labelFontSize * 1.32,
            -0.015 * labelFontSize,
            maxLines: 1);

        var lockedDesc = LockedDescription ?? string.Empty;
        var unlockedDesc = UnlockedDescription ?? string.Empty;

        _lockedDescLayout = lockedDesc.Length > 0
            ? BuildTextLayout(
                lockedDesc,
                descTypeface,
                descFontSize,
                secondaryInk,
                wrapWidth,
                TextWrapping.Wrap,
                TextTrimming.None,
                descFontSize * 1.38,
                -0.005 * descFontSize,
                maxLines: 4)
            : null;

        _unlockedDescLayout = unlockedDesc.Length > 0
            ? BuildTextLayout(
                unlockedDesc,
                descTypeface,
                descFontSize,
                secondaryInk,
                wrapWidth,
                TextWrapping.Wrap,
                TextTrimming.None,
                descFontSize * 1.38,
                -0.005 * descFontSize,
                maxLines: 4)
            : null;
    }

    private static TextLayout BuildTextLayout(
        string text,
        Typeface typeface,
        double fontSize,
        IBrush brush,
        double maxWidth,
        TextWrapping wrapping,
        TextTrimming trimming,
        double lineHeight,
        double letterSpacing,
        int maxLines)
    {
        return new TextLayout(
            text,
            typeface,
            fontSize,
            brush,
            TextAlignment.Center,
            wrapping,
            trimming,
            null,
            FlowDirection.LeftToRight,
            maxWidth,
            double.PositiveInfinity,
            lineHeight,
            letterSpacing,
            maxLines);
    }

    private Color ResolveKeyholeAccent(Color defaultBlue)
    {
        if (AccentBrush is ISolidColorBrush explicitBrush)
        {
            return explicitBrush.Color;
        }
        if (AccentInk is ISolidColorBrush themeAccent)
        {
            var (_, chroma, _) = Oklch.FromColor(themeAccent.Color);
            if (chroma > 0.025)
            {
                return themeAccent.Color;
            }
        }
        return defaultBlue;
    }

    private void EnsureLook()
    {
        var w = Math.Max(24, _lockW);
        if (!_lookDirty && Math.Abs(_sizedForW - w) < 0.05)
        {
            return;
        }
        _lookDirty = false;
        _sizedForW = w;

        var transparent = Colors.Transparent;
        _brushOpacity = ReadTokenDouble(PadlockToggleTokenKind.BrushOpacity, 0.32);
        _captionGap = ReadTokenDouble(PadlockToggleTokenKind.CaptionGap, 14);
        _descGap = ReadTokenDouble(PadlockToggleTokenKind.DescriptionGap, 4);

        // Body brushed-steel tones.
        var bodyLight = ReadTokenColor(PadlockToggleTokenKind.BodyLight, Oklch.ToColor(0.955, 0.003, 250));
        var bodyMid = ReadTokenColor(PadlockToggleTokenKind.BodyMid, Oklch.ToColor(0.885, 0.004, 250));
        var bodyDark = ReadTokenColor(PadlockToggleTokenKind.BodyDark, Oklch.ToColor(0.795, 0.005, 250));
        var bodyEdge = ReadTokenColor(PadlockToggleTokenKind.BodyEdge, Oklch.ToColor(0.30, 0.009, 250, 0.22));
        var bevelHi = ReadTokenColor(PadlockToggleTokenKind.BevelHighlight, Oklch.ToColor(1, 0, 0, 0.92));
        var bevelLo = ReadTokenColor(PadlockToggleTokenKind.BevelShadow, Oklch.ToColor(0.24, 0.01, 250, 0.24));
        var chamferHi = ReadTokenColor(PadlockToggleTokenKind.ChamferLight, Oklch.ToColor(1, 0, 0, 0.80));
        var chamferLo = ReadTokenColor(PadlockToggleTokenKind.ChamferShadow, Oklch.ToColor(0.42, 0.007, 250, 0.28));
        var streak = ReadTokenColor(PadlockToggleTokenKind.Streak, Oklch.ToColor(1, 0, 0, 0.62));
        var streakFocus = ReadTokenColor(PadlockToggleTokenKind.StreakFocus, Oklch.ToColor(1, 0, 0, 0.90));
        var glint = ReadTokenColor(PadlockToggleTokenKind.Glint, Oklch.ToColor(1, 0, 0, 0.94));
        var contactShadow = ReadTokenColor(PadlockToggleTokenKind.ContactShadow, Color.FromArgb(64, 0, 0, 0));

        var bodyH = BodyHeightRatio;
        _bodyFill = Linear(
            102, 1, bodyH,
            (0.0, bodyMid),
            (0.18, bodyLight),
            (0.45, bodyMid),
            (0.72, bodyLight),
            (0.90, bodyMid),
            (1.0, bodyDark));

        _bodyCurveSheen = Linear(
            180, 1, bodyH,
            (0.0, ArcColor.WithOpacity(bevelHi, 0.38)),
            (0.14, transparent),
            (0.76, transparent),
            (1.0, ArcColor.WithOpacity(bevelLo, 0.42)));

        _bodySideChamfer = Linear(
            90, 1, bodyH,
            (0.0, ArcColor.WithOpacity(bevelLo, 0.28)),
            (0.09, ArcColor.WithOpacity(bevelHi, 0.22)),
            (0.20, transparent),
            (0.80, transparent),
            (0.91, ArcColor.WithOpacity(bevelHi, 0.18)),
            (1.0, ArcColor.WithOpacity(bevelLo, 0.30)));

        _bodyDiagChamfer = Linear(
            156, 1, bodyH,
            (0.0, chamferHi),
            (0.34, transparent),
            (0.66, transparent),
            (1.0, chamferLo));

        _streakBrush = Linear(
            90, 0.44, bodyH * 1.45,
            (0.0, transparent),
            (0.28, ArcColor.WithOpacity(streak, 0.38)),
            (0.50, streak),
            (0.72, ArcColor.WithOpacity(streak, 0.38)),
            (1.0, transparent));

        _streakFocusBrush = Linear(
            90, 0.50, bodyH * 1.45,
            (0.0, transparent),
            (0.24, ArcColor.WithOpacity(streakFocus, 0.46)),
            (0.50, streakFocus),
            (0.76, ArcColor.WithOpacity(streakFocus, 0.46)),
            (1.0, transparent));

        _glintBrush = Linear(
            106, 0.40, bodyH * 1.4,
            (0.0, transparent),
            (0.25, transparent),
            (0.48, glint),
            (0.57, ArcColor.WithOpacity(glint, 0.32)),
            (0.78, transparent),
            (1.0, transparent));

        _contactShadowBrush = Radial(
            0.5, 0.5, 0.5, 0.5,
            (0.0, contactShadow),
            (0.58, ArcColor.WithOpacity(contactShadow, 0.48)),
            (1.0, transparent));

        _ambientShadowBrush = Radial(
            0.5, 0.5, 0.5, 0.5,
            (0.0, ArcColor.WithOpacity(contactShadow, 0.55)),
            (0.55, ArcColor.WithOpacity(contactShadow, 0.22)),
            (1.0, transparent));

        var pxScale = w / 132.0;
        _bodyEdgePen = new ImmutablePen(new ImmutableSolidColorBrush(bodyEdge), Math.Max(1.0, 1.05 * pxScale));
        _bevelHiPen = new ImmutablePen(new ImmutableSolidColorBrush(bevelHi), Math.Max(1.0, 1.35 * pxScale), lineCap: PenLineCap.Round);
        _bevelLoPen = new ImmutablePen(new ImmutableSolidColorBrush(bevelLo), Math.Max(1.0, 1.25 * pxScale), lineCap: PenLineCap.Round);
        _bodyShadowPx = ScaleShadows(
            ReadTokenShadows(PadlockToggleTokenKind.BodyShadow, BoxShadows.Parse("0 10 24 -4 #33101520, 0 2 7 -1 #24101520")),
            pxScale);

        // Hardened chrome/steel shackle, collar & socket.
        var shackleHi = ReadTokenColor(PadlockToggleTokenKind.ShackleHigh, Oklch.ToColor(0.992, 0.001, 250));
        var shackleMid = ReadTokenColor(PadlockToggleTokenKind.ShackleMid, Oklch.ToColor(0.81, 0.004, 250));
        var shackleLo = ReadTokenColor(PadlockToggleTokenKind.ShackleLow, Oklch.ToColor(0.54, 0.006, 250));
        var shackleEdge = ReadTokenColor(PadlockToggleTokenKind.ShackleEdge, Oklch.ToColor(0.32, 0.008, 250, 0.52));
        var shackleSpec = ReadTokenColor(PadlockToggleTokenKind.ShackleSpecular, Oklch.ToColor(1, 0, 0, 0.90));
        var collarLight = ReadTokenColor(PadlockToggleTokenKind.CollarLight, Oklch.ToColor(0.95, 0.002, 250));
        var collarDark = ReadTokenColor(PadlockToggleTokenKind.CollarDark, Oklch.ToColor(0.55, 0.006, 250));
        var socketWell = ReadTokenColor(PadlockToggleTokenKind.SocketWell, Oklch.ToColor(0.20, 0.008, 250));
        var socketRim = ReadTokenColor(PadlockToggleTokenKind.SocketRim, Oklch.ToColor(1, 0, 0, 0.76));

        var rod = ShackleThickness * w;
        var shackleGrad = Linear(
            112, 1, 1,
            (0.0, shackleLo),
            (0.22, shackleHi),
            (0.48, shackleMid),
            (0.74, shackleHi),
            (1.0, shackleLo));

        _shackleShadowPen = new ImmutablePen(
            new ImmutableSolidColorBrush(ArcColor.WithOpacity(contactShadow, 0.36)),
            rod * 1.12,
            lineCap: PenLineCap.Flat,
            lineJoin: PenLineJoin.Round);
        _shackleEdgePen = new ImmutablePen(
            new ImmutableSolidColorBrush(shackleEdge),
            rod + Math.Max(1.6, 2.0 * pxScale),
            lineCap: PenLineCap.Flat,
            lineJoin: PenLineJoin.Round);
        _shackleBodyPen = new ImmutablePen(
            shackleGrad,
            rod,
            lineCap: PenLineCap.Flat,
            lineJoin: PenLineJoin.Round);
        _shackleShadePen = new ImmutablePen(
            new ImmutableSolidColorBrush(ArcColor.WithOpacity(shackleLo, 0.42)),
            rod * 0.58,
            lineCap: PenLineCap.Flat,
            lineJoin: PenLineJoin.Round);
        _shackleSpecPen = new ImmutablePen(
            new ImmutableSolidColorBrush(ArcColor.WithOpacity(shackleSpec, 0.62)),
            rod * 0.30,
            lineCap: PenLineCap.Round,
            lineJoin: PenLineJoin.Round);
        _shackleGlintPen = new ImmutablePen(
            new ImmutableSolidColorBrush(ArcColor.WithOpacity(shackleSpec, 0.85)),
            rod * 0.11,
            lineCap: PenLineCap.Round,
            lineJoin: PenLineJoin.Round);

        _shackleTipFill = Linear(
            90, 1, 1,
            (0.0, shackleLo),
            (0.45, shackleMid),
            (1.0, shackleLo));
        _shackleTipRimPen = new ImmutablePen(new ImmutableSolidColorBrush(shackleHi), Math.Max(1.0, 1.2 * pxScale));

        _collarFill = Linear(
            90, 1, 0.3,
            (0.0, collarDark),
            (0.28, collarLight),
            (0.52, shackleHi),
            (0.78, collarLight),
            (1.0, collarDark));
        _collarShadowBrush = new ImmutableSolidColorBrush(ArcColor.WithOpacity(contactShadow, 0.55));
        _collarHiPen = new ImmutablePen(new ImmutableSolidColorBrush(bevelHi), Math.Max(1.0, 1.1 * pxScale), lineCap: PenLineCap.Round);
        _collarEdgePen = new ImmutablePen(new ImmutableSolidColorBrush(shackleEdge), Math.Max(0.9, 1.0 * pxScale));

        _socketWellBrush = Linear(
            180, 1, 0.3,
            (0.0, socketWell),
            (1.0, ArcColor.LerpOklab(socketWell, bodyDark, 0.35)));
        _socketRimPen = new ImmutablePen(new ImmutableSolidColorBrush(socketRim), Math.Max(1.0, 1.1 * pxScale));

        // Keyhole recess & vivid accent illumination.
        var recessTop = ReadTokenColor(PadlockToggleTokenKind.KeyholeRecessTop, Oklch.ToColor(0.20, 0.007, 250));
        var recessBottom = ReadTokenColor(PadlockToggleTokenKind.KeyholeRecessBottom, Oklch.ToColor(0.33, 0.008, 250));
        var rimLo = ReadTokenColor(PadlockToggleTokenKind.KeyholeRimShadow, Oklch.ToColor(0.16, 0.01, 250, 0.44));
        var rimHi = ReadTokenColor(PadlockToggleTokenKind.KeyholeRimHighlight, Oklch.ToColor(1, 0, 0, 0.88));
        var defaultBlue = ReadTokenColor(PadlockToggleTokenKind.DefaultKeyholeAccent, Oklch.ToColor(0.58, 0.21, 256));

        _resolvedAccent = ResolveKeyholeAccent(defaultBlue);
        var accentHot = Oklch.MixOklab(_resolvedAccent, Colors.White, 0.72);
        var accentDeep = Oklch.MixOklab(_resolvedAccent, Colors.Black, 0.24);

        _keyholeRecessBrush = Linear(180, 0.2, 0.34, (0.0, recessTop), (1.0, recessBottom));
        _keyholeRimHiBrush = new ImmutableSolidColorBrush(rimHi);
        _keyholeRimLoBrush = new ImmutableSolidColorBrush(rimLo);
        _keyholeInnerShadowPen = new ImmutablePen(new ImmutableSolidColorBrush(rimLo), 0.014);

        _keyholeLitBrush = Radial(
            0.5, 0.29, 0.65, 0.78,
            (0.0, accentHot),
            (0.28, _resolvedAccent),
            (1.0, accentDeep));

        _keyholeHotCoreBrush = Radial(
            0.5, 0.28, 0.55, 0.62,
            (0.0, Colors.White),
            (0.32, accentHot),
            (1.0, Oklch.WithAlpha(_resolvedAccent, 0)));

        _keyholeBloomBrush = Radial(
            0.5, 0.5, 0.5, 0.5,
            (0.0, Oklch.WithAlpha(_resolvedAccent, 0.72)),
            (0.38, Oklch.WithAlpha(_resolvedAccent, 0.30)),
            (1.0, Oklch.WithAlpha(_resolvedAccent, 0)));

        _keyholeSpillBrush = Radial(
            0.5, 0.5, 0.5, 0.5,
            (0.0, Oklch.WithAlpha(_resolvedAccent, 0.34)),
            (0.50, Oklch.WithAlpha(_resolvedAccent, 0.12)),
            (1.0, Oklch.WithAlpha(_resolvedAccent, 0)));

        _shockwavePen = new ImmutablePen(
            new ImmutableSolidColorBrush(Oklch.MixOklab(_resolvedAccent, Colors.White, 0.25)),
            Math.Max(1.6, 2.2 * pxScale));

        _keyholeGeometry ??= BuildKeyholeGeometry();
        if (_grainBrush is null)
        {
            _grainBrush = MakeBrushedGrain(out _grainBitmap);
        }
    }

    private static BoxShadows ScaleShadows(BoxShadows shadows, double scale)
    {
        if (shadows.Count == 0 || Math.Abs(scale - 1.0) < 0.02)
        {
            return shadows;
        }
        var first = ScaleShadow(shadows[0], scale);
        if (shadows.Count == 1)
        {
            return new BoxShadows(first);
        }
        var rest = new BoxShadow[shadows.Count - 1];
        for (var i = 1; i < shadows.Count; i++)
        {
            rest[i - 1] = ScaleShadow(shadows[i], scale);
        }
        return new BoxShadows(first, rest);
    }

    private static BoxShadow ScaleShadow(BoxShadow s, double scale) => new()
    {
        OffsetX = s.OffsetX * scale,
        OffsetY = s.OffsetY * scale,
        Blur = s.Blur * scale,
        Spread = s.Spread * scale,
        Color = s.Color,
        IsInset = s.IsInset
    };

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var bounds = Bounds;
        if (bounds.Width <= 0 || bounds.Height <= 0 || _lockW <= 0)
        {
            return;
        }

        EnsureLook();
        if (ShowLabel)
        {
            EnsureText(_lockW, _captionWrapWidth);
        }

        // Transparent hit-test surface covering the control bounds.
        context.FillRectangle(Brushes.Transparent, new Rect(bounds.Size));

        if (IsEffectivelyEnabled)
        {
            RenderPadlockAndCaption(context, bounds);
        }
        else
        {
            using (context.PushOpacity(DisabledOpacity))
            {
                RenderPadlockAndCaption(context, bounds);
            }
        }
    }

    private void RenderPadlockAndCaption(DrawingContext context, Rect bounds)
    {
        var w = _lockW;
        var cx = bounds.Width / 2.0;
        var bodyTop = w * TopRoomRatio;
        var bodyH = w * BodyHeightRatio;
        var bodyRadius = w * BodyRadiusRatio;
        var bodyRect = new Rect(cx - (w / 2.0), bodyTop, w, bodyH);
        var bodyRound = new RoundedRect(bodyRect, bodyRadius);

        var dipY = _bodyY * w;
        var pressScale = 1.0 - (0.024 * _press);
        var scaleX = pressScale * (1.0 + (_squash * 0.055));
        var scaleY = pressScale * (1.0 - (_squash * 0.075));
        var rollRad = EffectiveRoll() * Math.PI / 180.0;
        var tiltShiftX = _tiltY * 0.008 * w;
        var tiltShiftY = -_tiltX * 0.008 * w;

        // 1. Grounded ambient and contact shadows beneath the padlock (tighten subtly when body dips on impact).
        DrawGroundShadow(context, cx, bodyTop + bodyH, w, _bodyY);

        // 2. Whole-padlock transform (dip, squash, open-shackle lean, hover tilt, press).
        var pivotX = cx;
        var pivotY = bodyTop + (bodyH * 0.56);
        var lockTransform =
            Matrix.CreateTranslation(-pivotX, -pivotY)
            * Matrix.CreateScale(scaleX, scaleY)
            * Matrix.CreateRotation(rollRad)
            * Matrix.CreateTranslation(pivotX + tiltShiftX, pivotY + tiltShiftY + dipY);

        using (context.PushTransform(lockTransform))
        {
            // 3. 3D-projected hardened steel shackle (drawn behind the body so seated legs disappear into sockets).
            DrawShackle(context, cx, bodyTop, w);

            // 4. Polished brushed-steel padlock body.
            DrawBody(context, bodyRect, bodyRound, cx, bodyTop, w, bodyH);

            // 5. Machined collar on the long leg and recessed latch socket on the top shoulder.
            DrawTopHardware(context, cx, bodyTop, w);
        }

        // 6. Clipped rolling state label and description (drawn crisp and level outside the lock tilt).
        if (ShowLabel)
        {
            var captionTop = (w * StageHeightRatio) + _captionGap;
            DrawCaption(context, cx, captionTop, bounds.Width);
        }
    }

    private void DrawGroundShadow(DrawingContext context, double cx, double baseY, double w, double dipRatio)
    {
        var dipFactor = Math.Clamp(1.0 + (dipRatio * 3.5), 0.72, 1.35);
        var shadowY = baseY + (0.035 * w);
        using (context.PushOpacity(Math.Clamp(0.65 * dipFactor, 0.3, 1.0)))
        {
            context.DrawEllipse(_ambientShadowBrush, null, new Point(cx, shadowY + (0.02 * w)), 0.54 * w, 0.085 * w);
        }
        using (context.PushOpacity(Math.Clamp(0.85 * dipFactor, 0.4, 1.0)))
        {
            context.DrawEllipse(_contactShadowBrush, null, new Point(cx, shadowY), 0.42 * w / Math.Sqrt(dipFactor), 0.042 * w);
        }
    }

    private void EnsureShackleGeometry(double w, double travel, double swivelDeg)
    {
        if (_shackleGeometry is not null
            && Math.Abs(_cachedShackleW - w) < 0.05
            && Math.Abs(_cachedShackleTravel - travel) < 0.0004
            && Math.Abs(_cachedShackleSwivel - swivelDeg) < 0.03)
        {
            return;
        }

        _cachedShackleW = w;
        _cachedShackleTravel = travel;
        _cachedShackleSwivel = swivelDeg;

        // Build centerline in body-local coordinates where (0, 0) is (cx, bodyTop).
        var r = ShackleHalfSpan * w;
        var lift = ShackleLift * w * travel;
        var archSpringY = -((ShackleLockedStraight * w) + lift);
        var longBottomY = 0.16 * w;
        var shortBottomY = (0.09 * w) - lift;

        var phi = swivelDeg * Math.PI / 180.0;
        var cosPhi = Math.Cos(phi);
        var sinPhi = Math.Sin(phi);
        var depth = PerspectiveDepth * w;

        Point Project(double u, double y, out double persp)
        {
            // Pivot vertical axis is the long leg at x = -r (u = 0); short leg sits at u = 2r.
            var x3 = -r + (u * cosPhi);
            var z3 = u * sinPhi;
            persp = depth / (depth - z3);
            return new Point(x3 * persp, y * persp);
        }

        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(Project(0, longBottomY, out _), false);
            ctx.LineTo(Project(0, archSpringY, out _));

            var arch = s_shackleArchUnit;
            for (var i = 0; i < arch.Length; i++)
            {
                var u = r + (r * arch[i].Cos);
                var y = archSpringY - (r * arch[i].Sin);
                ctx.LineTo(Project(u, y, out _));
            }

            _cachedTipPoint = Project(2.0 * r, shortBottomY, out _cachedTipPersp);
            ctx.LineTo(_cachedTipPoint);
            ctx.EndFigure(false);
        }

        _shackleGeometry = g;
    }

    private void DrawShackle(DrawingContext context, double cx, double bodyTop, double w)
    {
        var swivel = EffectiveSwivel();
        EnsureShackleGeometry(w, _shackleTravel, swivel);
        var geometry = _shackleGeometry;
        if (geometry is null)
        {
            return;
        }

        using (context.PushTransform(Matrix.CreateTranslation(cx, bodyTop)))
        {
            // Soft cast shadow behind the shackle rod.
            using (context.PushTransform(Matrix.CreateTranslation(0.014 * w, 0.022 * w)))
            {
                context.DrawGeometry(null, _shackleShadowPen, geometry);
            }

            // Outer steel contour, primary brushed cylindrical fill, lower shade, specular ridge, razor glint.
            context.DrawGeometry(null, _shackleEdgePen, geometry);
            context.DrawGeometry(null, _shackleBodyPen, geometry);

            using (context.PushTransform(Matrix.CreateTranslation(0.008 * w, 0.018 * w)))
            {
                context.DrawGeometry(null, _shackleShadePen, geometry);
            }

            using (context.PushTransform(Matrix.CreateTranslation(-0.016 * w, -0.020 * w)))
            {
                context.DrawGeometry(null, _shackleSpecPen, geometry);
                context.DrawGeometry(null, _shackleGlintPen, geometry);
            }

            // Machined beveled end-cap on the exposed short leg when lifted clear of the body.
            if (_shackleTravel > 0.34)
            {
                var capOpacity = Math.Clamp((_shackleTravel - 0.34) / 0.16, 0, 1);
                var rx = ShackleThickness * w * 0.50 * _cachedTipPersp;
                var ry = rx * 0.34;
                using (context.PushOpacity(capOpacity))
                {
                    context.DrawEllipse(_shackleTipFill, _shackleTipRimPen, _cachedTipPoint, rx, ry);
                }
            }
        }
    }

    private void DrawTopHardware(DrawingContext context, double cx, double bodyTop, double w)
    {
        // Right latch socket opening (milled oval well on the top shoulder, revealed as short leg lifts/swivels).
        var rightX = cx + (ShackleHalfSpan * w);
        var socketReveal = Math.Clamp((_shackleTravel - 0.12) / 0.32, 0, 1);
        if (socketReveal > 0.02)
        {
            using (context.PushOpacity(socketReveal))
            {
                var rx = 0.088 * w;
                var ry = 0.022 * w;
                context.DrawEllipse(_socketWellBrush, _socketRimPen, new Point(rightX, bodyTop + (0.012 * w)), rx, ry);
            }
        }

        // Left machined steel collar / sleeve where the anchored long leg enters the body.
        var leftX = cx - (ShackleHalfSpan * w);
        var collarW = 0.215 * w;
        var collarH = 0.056 * w;
        var collarRect = new Rect(leftX - (collarW / 2.0), bodyTop - (collarH * 0.58), collarW, collarH);
        var collarRound = new RoundedRect(collarRect, 0.018 * w);

        // Contact shadow beneath collar onto the steel shoulder.
        context.DrawEllipse(_collarShadowBrush, null, new Point(leftX, bodyTop + (0.026 * w)), collarW * 0.56, 0.022 * w);
        context.DrawRectangle(_collarFill, _collarEdgePen, collarRound);
        context.DrawLine(
            _collarHiPen!,
            new Point(collarRect.X + (0.025 * w), collarRect.Y + (0.008 * w)),
            new Point(collarRect.Right - (0.025 * w), collarRect.Y + (0.008 * w)));
    }

    private void DrawBody(DrawingContext context, Rect bodyRect, RoundedRect bodyRound, double cx, double bodyTop, double w, double bodyH)
    {
        // Base brushed-steel block with ambient + contact drop shadows.
        context.DrawRectangle(_bodyFill, null, bodyRound, _bodyShadowPx);

        using (context.PushClip(bodyRound))
        {
            // Curvature sheen, side chamfer reflections, diagonal studio key-light chamfer.
            context.DrawRectangle(_bodyCurveSheen, null, bodyRect);
            context.DrawRectangle(_bodySideChamfer, null, bodyRect);
            context.DrawRectangle(_bodyDiagChamfer, null, bodyRect);

            // Horizontal brushed-steel micro-grain texture (built once per instance).
            if (_grainBrush is not null)
            {
                using (context.PushOpacity(_brushOpacity))
                {
                    context.DrawRectangle(_grainBrush, null, bodyRect);
                }
            }

            // Wandering / pointer-tracking / keyboard-focus-brightened light streak across the grain.
            DrawLightStreak(context, bodyRect, w, bodyH);

            // Milled keyhole cut-out with accent illumination, ambient spill and bloom.
            var keyholeCenter = new Point(cx, bodyTop + (bodyH * 0.50));
            DrawKeyhole(context, keyholeCenter, w);

            // Lock-impact expanding accent shockwave ring from the keyhole.
            DrawShockwaveRing(context, keyholeCenter, w);

            // Lock-impact sweeping specular metallic glint across the steel body.
            DrawImpactGlint(context, bodyRect, w, bodyH);

            // Crisp top catch-light bevel and bottom grounding bevel.
            var inset = bodyRect.Width * 0.16;
            context.DrawLine(_bevelHiPen!, new Point(bodyRect.X + inset, bodyRect.Y + 1.0), new Point(bodyRect.Right - inset, bodyRect.Y + 1.0));
            context.DrawLine(_bevelLoPen!, new Point(bodyRect.X + inset, bodyRect.Bottom - 1.0), new Point(bodyRect.Right - inset, bodyRect.Bottom - 1.0));
        }

        // Crisp 1 px metallic outer rim.
        context.DrawRectangle(null, _bodyEdgePen, bodyRound);
    }

    private void DrawLightStreak(DrawingContext context, Rect bodyRect, double w, double bodyH)
    {
        var streakW = 0.44 * w;
        var streakH = bodyH * 1.45;
        var sx = bodyRect.X + (_streakX * w);
        var sy = bodyRect.Y + (bodyH * 0.5);
        var angle = 18.0 * Math.PI / 180.0;

        var m = Matrix.CreateTranslation(-streakW / 2.0, -streakH / 2.0)
                * Matrix.CreateRotation(angle)
                * Matrix.CreateTranslation(sx, sy);

        using (context.PushTransform(m))
        {
            context.DrawRectangle(_streakBrush, null, new Rect(0, 0, streakW, streakH));
            if (_streakBoost > 0.01)
            {
                using (context.PushOpacity(Math.Clamp(_streakBoost, 0, 1)))
                {
                    context.DrawRectangle(_streakFocusBrush, null, new Rect(0, 0, streakW, streakH));
                }
            }
        }
    }

    private void DrawKeyhole(DrawingContext context, Point center, double w)
    {
        var glow = EffectiveGlow();

        // 1. Ambient accent spill across the brushed steel face around the keyhole.
        if (glow > 0.002)
        {
            var spillRadius = w * (0.40 + (0.06 * Math.Min(glow, 1.35)));
            using (context.PushOpacity(Math.Clamp(glow, 0, 1.25) / 1.25))
            {
                context.DrawEllipse(_keyholeSpillBrush, null, center, spillRadius, spillRadius);
            }
        }

        var keyhole = _keyholeGeometry;
        if (keyhole is null)
        {
            return;
        }

        // 2. Keyhole milled bevel (catch-light on lower lip, dark milled shadow on upper edge) and deep recess.
        var toKeyhole = Matrix.CreateScale(w, w) * Matrix.CreateTranslation(center.X, center.Y);
        using (context.PushTransform(Matrix.CreateScale(w, w) * Matrix.CreateTranslation(center.X, center.Y + (0.012 * w))))
        {
            context.DrawGeometry(_keyholeRimHiBrush, null, keyhole);
        }
        using (context.PushTransform(Matrix.CreateScale(w, w) * Matrix.CreateTranslation(center.X, center.Y - (0.008 * w))))
        {
            context.DrawGeometry(_keyholeRimLoBrush, null, keyhole);
        }

        using (context.PushTransform(toKeyhole))
        {
            context.DrawGeometry(_keyholeRecessBrush, null, keyhole);

            if (glow > 0.002)
            {
                using (context.PushOpacity(Math.Clamp(glow, 0, 1)))
                {
                    context.DrawGeometry(_keyholeLitBrush, null, keyhole);
                }

                // Hot filament flare (intensifies when keyhole ignites past full on lock impact).
                var coreOpacity = Math.Clamp((glow - 0.15) * 0.95, 0, 1);
                if (coreOpacity > 0.002)
                {
                    using (context.PushOpacity(coreOpacity))
                    {
                        context.DrawGeometry(_keyholeHotCoreBrush, null, keyhole);
                    }
                }
            }

            // Inner wall milled edge shadow (fades slightly as keyhole illuminates brightly).
            var innerShadowOp = Math.Clamp(1.0 - (glow * 0.55), 0.35, 1.0);
            using (context.PushOpacity(innerShadowOp))
            {
                context.DrawGeometry(null, _keyholeInnerShadowPen, keyhole);
            }
        }

        // 3. Soft accent bloom halo radiating directly over the lit keyhole.
        if (glow > 0.002)
        {
            var bloomRadius = w * (0.23 + (0.055 * Math.Min(glow, 1.4)));
            using (context.PushOpacity(Math.Clamp(glow * 0.85, 0, 1)))
            {
                context.DrawEllipse(_keyholeBloomBrush, null, center, bloomRadius, bloomRadius);
            }
        }
    }

    private void DrawShockwaveRing(DrawingContext context, Point center, double w)
    {
        if (_ringClock < 0)
        {
            return;
        }
        var u = Math.Clamp(_ringClock / RingDuration, 0, 1);
        var eased = 1.0 - Math.Pow(1.0 - u, 2.8);
        var radius = (0.11 + (0.56 * eased)) * w;
        var opacity = 0.88 * Math.Pow(1.0 - u, 1.45);
        if (opacity <= 0.002)
        {
            return;
        }
        using (context.PushOpacity(opacity))
        {
            context.DrawEllipse(null, _shockwavePen, center, radius, radius);
        }
    }

    private void DrawImpactGlint(DrawingContext context, Rect bodyRect, double w, double bodyH)
    {
        if (_glintClock < 0)
        {
            return;
        }
        var u = Math.Clamp(_glintClock / GlintDuration, 0, 1);
        var eased = u < 0.5 ? 4 * u * u * u : 1 - (Math.Pow((-2 * u) + 2, 3) / 2);
        var gx = bodyRect.X - (0.38 * w) + (1.76 * w * eased);
        var opacity = 0.92 * Math.Sin(Math.PI * u);
        if (opacity <= 0.002)
        {
            return;
        }
        var glintW = 0.40 * w;
        var glintH = bodyH * 1.4;
        var m = Matrix.CreateTranslation(-glintW / 2.0, -glintH / 2.0)
                * Matrix.CreateRotation(16.0 * Math.PI / 180.0)
                * Matrix.CreateTranslation(gx, bodyRect.Y + (bodyH * 0.5));
        using (context.PushOpacity(opacity))
        using (context.PushTransform(m))
        {
            context.DrawRectangle(_glintBrush, null, new Rect(0, 0, glintW, glintH));
        }
    }

    private void DrawCaption(DrawingContext context, double cx, double captionTop, double totalWidth)
    {
        var wrapW = _textLayoutWrapW > 0 ? _textLayoutWrapW : _captionWrapWidth;
        var originX = cx - (wrapW / 2.0);
        var p = Math.Clamp(_labelProgress, 0, 1);
        var full = IsFullMotion;

        // 1. Clipped rolling state word ("Public" <-> "Private").
        if (_labelSlotHeight > 0)
        {
            var clipRect = new Rect(0, captionTop - 2, totalWidth, _labelSlotHeight + 4);
            using (context.PushClip(clipRect))
            {
                if (p >= 0.999)
                {
                    var current = _labelToLocked ? _lockedLabelLayout : _unlockedLabelLayout;
                    if (current is not null)
                    {
                        var y = captionTop + ((_labelSlotHeight - current.Height) / 2.0);
                        current.Draw(context, new Point(originX, y));
                    }
                }
                else
                {
                    var eased = 1.0 - Math.Pow(1.0 - p, 3);
                    var travel = full ? _labelSlotHeight * 0.92 : 0.0;
                    var dir = _labelRollDirection;

                    var outgoing = _labelFromLocked ? _lockedLabelLayout : _unlockedLabelLayout;
                    var incoming = _labelToLocked ? _lockedLabelLayout : _unlockedLabelLayout;

                    var outOpacity = Math.Clamp(1.0 - (p * 1.55), 0, 1);
                    if (outgoing is not null && outOpacity > 0.002)
                    {
                        var y = captionTop + ((_labelSlotHeight - outgoing.Height) / 2.0) + (dir * travel * eased);
                        using (context.PushOpacity(outOpacity))
                        {
                            outgoing.Draw(context, new Point(originX, y));
                        }
                    }

                    var inOpacity = Math.Clamp((p - 0.12) / 0.88, 0, 1);
                    if (incoming is not null && inOpacity > 0.002)
                    {
                        var y = captionTop + ((_labelSlotHeight - incoming.Height) / 2.0) - (dir * travel * (1.0 - eased));
                        using (context.PushOpacity(inOpacity))
                        {
                            incoming.Draw(context, new Point(originX, y));
                        }
                    }
                }
            }
        }

        // 2. Description line underneath (stable fixed-height cell; wraps long text; crossfades smoothly).
        if (_descSlotHeight > 0)
        {
            var descTop = captionTop + _labelSlotHeight + _descGap;
            if (p >= 0.999)
            {
                var currentDesc = _labelToLocked ? _lockedDescLayout : _unlockedDescLayout;
                currentDesc?.Draw(context, new Point(originX, descTop));
            }
            else
            {
                var eased = 1.0 - Math.Pow(1.0 - p, 3);
                var drift = full ? 4.0 : 0.0;
                var dir = _labelRollDirection;

                var outgoingDesc = _labelFromLocked ? _lockedDescLayout : _unlockedDescLayout;
                var incomingDesc = _labelToLocked ? _lockedDescLayout : _unlockedDescLayout;

                var outOpacity = Math.Clamp(1.0 - (p * 1.5), 0, 1);
                if (outgoingDesc is not null && outOpacity > 0.002)
                {
                    using (context.PushOpacity(outOpacity))
                    {
                        outgoingDesc.Draw(context, new Point(originX, descTop + (dir * drift * eased)));
                    }
                }

                var inOpacity = Math.Clamp((p - 0.18) / 0.82, 0, 1);
                if (incomingDesc is not null && inOpacity > 0.002)
                {
                    using (context.PushOpacity(inOpacity))
                    {
                        incomingDesc.Draw(context, new Point(originX, descTop - (dir * drift * (1.0 - eased))));
                    }
                }
            }
        }
    }

    // --- static geometry & brushed grain tile ---

    private static Geometry BuildKeyholeGeometry()
    {
        // Classic precision-milled keyhole silhouette normalized to W = 1 around (0, 0).
        const double boreR = 0.092;
        const double boreCy = -0.056;
        const double slotTopX = 0.044;
        var joinY = boreCy + Math.Sqrt((boreR * boreR) - (slotTopX * slotTopX));
        const double slotBottomX = 0.060;
        const double slotBottomY = 0.172;
        const double cornerR = 0.017;

        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new Point(slotTopX, joinY), true);
            ctx.LineTo(new Point(slotBottomX, slotBottomY - cornerR));
            ctx.ArcTo(new Point(slotBottomX - cornerR, slotBottomY), new Size(cornerR, cornerR), 0, false, SweepDirection.Clockwise);
            ctx.LineTo(new Point(-(slotBottomX - cornerR), slotBottomY));
            ctx.ArcTo(new Point(-slotBottomX, slotBottomY - cornerR), new Size(cornerR, cornerR), 0, false, SweepDirection.Clockwise);
            ctx.LineTo(new Point(-slotTopX, joinY));
            ctx.ArcTo(new Point(slotTopX, joinY), new Size(boreR, boreR), 0, true, SweepDirection.Clockwise);
            ctx.EndFigure(true);
        }
        return g;
    }

    private static (double Cos, double Sin)[] BuildShackleArchUnit()
    {
        var table = new (double Cos, double Sin)[ShackleArchSteps];
        for (var i = 1; i <= ShackleArchSteps; i++)
        {
            var a = Math.PI * (1.0 - ((double)i / ShackleArchSteps));
            table[i - 1] = (Math.Cos(a), Math.Sin(a));
        }
        return table;
    }

    private static int[] BuildBrushedGrainPixels()
    {
        const int side = GrainSide;
        var pixels = new int[side * side];
        var random = new Random(19);
        var rows = new double[side];
        for (var y = 0; y < side; y++)
        {
            rows[y] = random.NextDouble();
        }
        var knots = new double[side * 5];
        for (var i = 0; i < knots.Length; i++)
        {
            knots[i] = random.NextDouble();
        }
        for (var y = 0; y < side; y++)
        {
            var y2 = (y + 1) % side;
            var rowMix = 0.58 * ((rows[y] * 0.72) + (rows[y2] * 0.28));
            for (var x = 0; x < side; x++)
            {
                var fx = x / (double)side * 4.0;
                var k = (int)fx;
                var t = fx - k;
                t = t * t * (3.0 - (2.0 * t));
                var a = knots[(y * 5) + k];
                var b = knots[(y * 5) + ((k + 1) % 4)];
                var slow = a + ((b - a) * t);
                var v = rowMix + (0.42 * slow);
                var d = (v - 0.5) * 2.0;
                var alpha = (int)Math.Clamp(Math.Abs(d) * 78, 0, 255);
                var c = d > 0 ? alpha : 0;
                pixels[(y * side) + x] = (alpha << 24) | (c << 16) | (c << 8) | c;
            }
        }
        return pixels;
    }

    /// <summary>
    /// Horizontal brushed-steel micro-grain tile uploaded from cached deterministic pixels, baked as premultiplied
    /// white and black so it subtly lightens and darkens the steel body without animating any filter.
    /// </summary>
    private static IBrush? MakeBrushedGrain(out WriteableBitmap? bitmapOut)
    {
        WriteableBitmap? bitmap = null;
        try
        {
            const int side = GrainSide;
            var pixels = s_brushedGrainPixels.Value;
            bitmap = new WriteableBitmap(new PixelSize(side, side), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            using (var locked = bitmap.Lock())
            {
                if (locked.RowBytes == side * 4)
                {
                    Marshal.Copy(pixels, 0, locked.Address, pixels.Length);
                }
                else
                {
                    for (var y = 0; y < side; y++)
                    {
                        Marshal.Copy(pixels, y * side, locked.Address + (y * locked.RowBytes), side);
                    }
                }
            }
            bitmapOut = bitmap;
            return new ImageBrush(bitmap)
            {
                TileMode = TileMode.Tile,
                Stretch = Stretch.Fill,
                DestinationRect = new RelativeRect(0, 0, side, side, RelativeUnit.Absolute)
            }.ToImmutable();
        }
        catch (Exception)
        {
            bitmap?.Dispose();
            bitmapOut = null;
            return null;
        }
    }

    // --- immutable gradient helpers (zero per-frame allocations) ---

    private static IImmutableBrush Linear(double angle, double width, double height, params (double Offset, Color Color)[] stops)
    {
        var rad = angle * Math.PI / 180.0;
        var dx = Math.Sin(rad);
        var dy = -Math.Cos(rad);
        var length = (Math.Abs(width * dx) + Math.Abs(height * dy)) / 2.0;
        var cx = width / 2.0;
        var cy = height / 2.0;
        var start = new RelativePoint((cx - (dx * length)) / width, (cy - (dy * length)) / height, RelativeUnit.Relative);
        var end = new RelativePoint((cx + (dx * length)) / width, (cy + (dy * length)) / height, RelativeUnit.Relative);
        return new ImmutableLinearGradientBrush(BuildStops(stops), 1, null, null, GradientSpreadMethod.Pad, start, end);
    }

    private static IImmutableBrush Radial(double cx, double cy, double rx, double ry, params (double Offset, Color Color)[] stops)
    {
        var center = new RelativePoint(cx, cy, RelativeUnit.Relative);
        return new ImmutableRadialGradientBrush(
            BuildStops(stops),
            1,
            null,
            null,
            GradientSpreadMethod.Pad,
            center,
            center,
            new RelativeScalar(rx, RelativeUnit.Relative),
            new RelativeScalar(ry, RelativeUnit.Relative));
    }

    private static IReadOnlyList<ImmutableGradientStop> BuildStops((double Offset, Color Color)[] stops)
    {
        var list = new ImmutableGradientStop[stops.Length];
        for (var i = 0; i < stops.Length; i++)
        {
            list[i] = new ImmutableGradientStop(stops[i].Offset, stops[i].Color);
        }
        return list;
    }
}
