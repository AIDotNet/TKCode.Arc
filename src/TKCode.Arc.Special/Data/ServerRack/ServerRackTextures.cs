using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Platform;

namespace TKCode.Arc;

/// <summary>
/// Cached procedural hardware textures and pre-baked glow/shading sprites for <see cref="ServerRack"/>.
/// Built once per palette key and reused across every faceplate and frame so rendering allocates nothing and avoids
/// per-frame Skia radial-gradient shaders (critical on WebAssembly).
/// </summary>
internal sealed class ServerRackTextureSet
{
    public required WriteableBitmap BrushedMetal { get; init; }
    public required WriteableBitmap PowderGrain { get; init; }
    public required IImmutableBrush PowderTileBrush { get; init; }
    public required WriteableBitmap ScrewHead { get; init; }
    public required WriteableBitmap ScrewDomeOverlay { get; init; }
    public required WriteableBitmap HexGrilleMask { get; init; }
    public required IImmutableBrush HexGrilleTileBrush { get; init; }
    public required WriteableBitmap FanRotorBlurred { get; init; }
    public required WriteableBitmap FanRotorCrisp { get; init; }
    public required WriteableBitmap LedSocket { get; init; }
    public required WriteableBitmap LedGlowOk { get; init; }
    public required IImmutableBrush[] LedGlowOkSteps { get; init; }
    public required WriteableBitmap LedGlowWarn { get; init; }
    public required IImmutableBrush[] LedGlowWarnSteps { get; init; }
    public required WriteableBitmap LedGlowAct { get; init; }
    public required IImmutableBrush[] LedGlowActSteps { get; init; }
    public required WriteableBitmap PowerButtonCap { get; init; }
    public required WriteableBitmap PowerRingGlow { get; init; }
    public required IImmutableBrush[] PowerRingGlowSteps { get; init; }
    public required WriteableBitmap SoftShadowTop { get; init; }
    public required IImmutableBrush[] SoftShadowTopSteps { get; init; }
}

/// <summary>
/// Immutable brush and pen table built once per theme/palette change so <see cref="ServerRackStage.Render"/> performs
/// zero managed allocations per frame.
/// </summary>
internal sealed class ServerRackRenderCache
{
    public const int OpacitySteps = 16;

    public static int QuantizeOpacity(double opacity)
        => Math.Clamp((int)Math.Round(opacity * OpacitySteps), 0, OpacitySteps);

    public required ServerRackPalette Palette { get; init; }
    public required ServerRackTextureSet Textures { get; init; }

    // Solid brushes
    public required ImmutableSolidColorBrush CavityBrush { get; init; }
    public required ImmutableSolidColorBrush FrameLoBrush { get; init; }
    public required ImmutableSolidColorBrush FootBrush { get; init; }
    public required ImmutableSolidColorBrush TopVentDotBrush { get; init; }
    public required ImmutableSolidColorBrush LidVentDotBrush { get; init; }
    public required ImmutableSolidColorBrush MountHoleBrush { get; init; }
    public required ImmutableSolidColorBrush MountHoleRimBrush { get; init; }
    public required ImmutableSolidColorBrush ChassisTopLineBrush { get; init; }
    public required ImmutableSolidColorBrush PlinthTopLineBrush { get; init; }
    public required ImmutableSolidColorBrush BevelHiBrush { get; init; }
    public required ImmutableSolidColorBrush BevelLoBrush { get; init; }
    public required ImmutableSolidColorBrush BevelSideBrush { get; init; }
    public required ImmutableSolidColorBrush CreaseHiBrush { get; init; }
    public required ImmutableSolidColorBrush CreaseLoBrush { get; init; }
    public required ImmutableSolidColorBrush VentHoleBrush { get; init; }
    public required ImmutableSolidColorBrush VentEdgeBrush { get; init; }
    public required ImmutableSolidColorBrush SwitchTabBrush { get; init; }
    public required ImmutableSolidColorBrush DriveTopHiliteBrush { get; init; }
    public required ImmutableSolidColorBrush DriveDarkSocketBrush { get; init; }
    public required ImmutableSolidColorBrush DriveVentDarkBrush { get; init; }
    public required ImmutableSolidColorBrush LedActBrush { get; init; }
    public required ImmutableSolidColorBrush LedActHaloBrush { get; init; }
    public required ImmutableSolidColorBrush RailBallRingBrush { get; init; }
    public required ImmutableSolidColorBrush RailBallCoreBrush { get; init; }
    public required ImmutableSolidColorBrush RailBumperBrush { get; init; }
    public required ImmutableSolidColorBrush RailLatchBrush { get; init; }
    public required ImmutableSolidColorBrush RailLatchGlowBrush { get; init; }
    public required ImmutableSolidColorBrush GlassRimBrush { get; init; }
    public required ImmutableSolidColorBrush GlassLineBrush { get; init; }
    public required ImmutableSolidColorBrush SparkBrush { get; init; }
    public required ImmutableSolidColorBrush SparkWarnBrush { get; init; }
    public required ImmutableSolidColorBrush VeilBrush { get; init; }
    public required ImmutableSolidColorBrush DropBlackBrush { get; init; }
    public required ImmutableSolidColorBrush HandleShadowBrush { get; init; }
    public required ImmutableSolidColorBrush CycleBgNormal { get; init; }
    public required ImmutableSolidColorBrush CycleBgHover { get; init; }
    public required ImmutableSolidColorBrush CycleBgWarn { get; init; }
    public required ImmutableSolidColorBrush CycleBgWarnHover { get; init; }

    // Quantized opacity brush/pen tables (17 steps: 0..16, eliminates per-frame PushOpacity SaveLayers)
    public required ImmutableSolidColorBrush[] VeilSteps { get; init; }
    public required ImmutableSolidColorBrush[] LedActSteps { get; init; }
    public required ImmutableSolidColorBrush[] LedActHaloSteps { get; init; }
    public required ImmutableSolidColorBrush[] RailLatchSteps { get; init; }
    public required ImmutableSolidColorBrush[] RailLatchGlowSteps { get; init; }
    public required IImmutableBrush[] SpecularSheenGradSteps { get; init; }
    public required IImmutableBrush[] GlintSweepGradSteps { get; init; }
    public required IImmutableBrush[] MouthShadowGradSteps { get; init; }
    public required IImmutableBrush[] LidSheenGradSteps { get; init; }
    public required ImmutablePen[] BloomInnerPens { get; init; }
    public required ImmutablePen[] BloomOuterPens { get; init; }

    // Gradient brushes (pre-converted to ImmutableLinearGradientBrush / ImmutableRadialGradientBrush)
    public required IImmutableBrush ChassisBaseGrad { get; init; }
    public required IImmutableBrush ChassisSideGrad { get; init; }
    public required IImmutableBrush PlinthTopShadowGrad { get; init; }
    public required IImmutableBrush CavityTopShadowGrad { get; init; }
    public required IImmutableBrush EarStartGrad { get; init; }
    public required IImmutableBrush EarEndGrad { get; init; }
    public required IImmutableBrush HandleGrad { get; init; }
    public required IImmutableBrush ReadoutBgGrad { get; init; }
    public required IImmutableBrush ReadoutGlowOk { get; init; }
    public required IImmutableBrush ReadoutGlowWarn { get; init; }
    public required IImmutableBrush ReadoutGlowBoot { get; init; }
    public required IImmutableBrush FanRecessGrad { get; init; }
    public required IImmutableBrush SwitchPortBgGrad { get; init; }
    public required IImmutableBrush DriveBgGrad { get; init; }
    public required IImmutableBrush SpecularSheenGrad { get; init; }
    public required IImmutableBrush GlintSweepGrad { get; init; }
    public required IImmutableBrush RailChannelStartGrad { get; init; }
    public required IImmutableBrush RailChannelEndGrad { get; init; }
    public required IImmutableBrush RailMiddleGrad { get; init; }
    public required IImmutableBrush RailInnerGrad { get; init; }
    public required IImmutableBrush LidDepthShadeGrad { get; init; }
    public required IImmutableBrush LidSheenGrad { get; init; }
    public required IImmutableBrush MouthShadowGrad { get; init; }
    public required IImmutableBrush PanelBgGrad { get; init; }
    public required IImmutableBrush GlassReflectionGrad { get; init; }
    public required IImmutableBrush SparkAreaOkGrad { get; init; }
    public required IImmutableBrush SparkAreaWarnGrad { get; init; }
    public required IImmutableBrush DotGlowOkGrad { get; init; }
    public required IImmutableBrush DotGlowWarnGrad { get; init; }
    public required IImmutableBrush StageFadeTopGrad { get; init; }
    public required IImmutableBrush StageFadeBottomGrad { get; init; }

    // Pens
    public required ImmutablePen ChassisBorderPen { get; init; }
    public required ImmutablePen WellBorderPen { get; init; }
    public required ImmutablePen FocusRingPen { get; init; }
    public required ImmutablePen BevelHiPen06 { get; init; }
    public required ImmutablePen BevelHiPen075 { get; init; }
    public required ImmutablePen BevelHiPen10 { get; init; }
    public required ImmutablePen ReadoutBorderPen { get; init; }
    public required ImmutablePen FanBorderPen { get; init; }
    public required ImmutablePen DriveBorderPen { get; init; }
    public required ImmutablePen RailMidBorderPen { get; init; }
    public required ImmutablePen RailInBorderPen { get; init; }
    public required ImmutablePen PanelBorderPen { get; init; }
    public required ImmutablePen CycleBorderPen { get; init; }
    public required ImmutablePen SparkLineOkPen { get; init; }
    public required ImmutablePen SparkLineWarnPen { get; init; }
    public required ImmutablePen DotRimPen { get; init; }
    public required ImmutablePen BloomInnerPen { get; init; }
    public required ImmutablePen BloomOuterPen { get; init; }
    public required ImmutablePen PowerIcon1UNormalPen { get; init; }
    public required ImmutablePen PowerIcon1UHoverPen { get; init; }
    public required ImmutablePen PowerIcon2UNormalPen { get; init; }
    public required ImmutablePen PowerIcon2UHoverPen { get; init; }
    public required ImmutablePen NoteOkIconPen { get; init; }
    public required ImmutablePen NoteWarnIconPen { get; init; }
    public required ImmutablePen NoteBusyIconPen { get; init; }
    public required ImmutablePen CycleNormalIconPen { get; init; }
    public required ImmutablePen CycleWarnIconPen { get; init; }
    public required ImmutablePen CycleBusyIconPen { get; init; }

    public static ServerRackRenderCache Build(ServerRackPalette p)
    {
        var textures = ServerRackTextures.Get(p);
        var glassInk = Oklch.ToColor(0.96, 0, 0);
        var glassMuted = Oklch.ToColor(0.72, 0, 0);
        var glassLine = Oklch.ToColor(1.0, 0, 0, 0.08);
        var clearWhite = Color.FromArgb(0, 255, 255, 255);
        var clearBlack = Color.FromArgb(0, 0, 0, 0);

        static IImmutableBrush Linear(Point start, Point end, params GradientStop[] stops)
        {
            var b = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(start, RelativeUnit.Relative),
                EndPoint = new RelativePoint(end, RelativeUnit.Relative)
            };
            foreach (var s in stops)
            {
                b.GradientStops.Add(s);
            }
            return b.ToImmutable();
        }

        static ImmutableSolidColorBrush[] SolidOpacitySteps(Color color)
        {
            var arr = new ImmutableSolidColorBrush[OpacitySteps + 1];
            for (var i = 0; i <= OpacitySteps; i++)
            {
                arr[i] = new ImmutableSolidColorBrush(color, i / (double)OpacitySteps);
            }
            return arr;
        }

        static ImmutablePen[] PenOpacitySteps(Color color, double thickness)
        {
            var arr = new ImmutablePen[OpacitySteps + 1];
            for (var i = 0; i <= OpacitySteps; i++)
            {
                arr[i] = new ImmutablePen(new ImmutableSolidColorBrush(color, i / (double)OpacitySteps), thickness);
            }
            return arr;
        }

        static IImmutableBrush[] LinearOpacitySteps(Point start, Point end, params GradientStop[] stops)
        {
            var arr = new IImmutableBrush[OpacitySteps + 1];
            for (var i = 0; i <= OpacitySteps; i++)
            {
                var factor = i / (double)OpacitySteps;
                var b = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(start, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(end, RelativeUnit.Relative)
                };
                foreach (var s in stops)
                {
                    var c = s.Color;
                    var a = (byte)Math.Clamp((int)Math.Round(c.A * factor), 0, 255);
                    b.GradientStops.Add(new GradientStop(Color.FromArgb(a, c.R, c.G, c.B), s.Offset));
                }
                arr[i] = b.ToImmutable();
            }
            return arr;
        }

        static IImmutableBrush Radial(Point center, double rx, double ry, params GradientStop[] stops)
        {
            var b = new RadialGradientBrush
            {
                Center = new RelativePoint(center, RelativeUnit.Relative),
                GradientOrigin = new RelativePoint(center, RelativeUnit.Relative),
                RadiusX = new RelativeScalar(rx, RelativeUnit.Relative),
                RadiusY = new RelativeScalar(ry, RelativeUnit.Relative)
            };
            foreach (var s in stops)
            {
                b.GradientStops.Add(s);
            }
            return b.ToImmutable();
        }

        var ledOk = p.LedOk;
        var ledWarn = p.LedWarn;
        var ledAct = p.LedAct;
        var sparkOk = p.Spark;
        var sparkWarn = p.SparkWarn;
        var surfaceOpaque = Color.FromArgb(255, p.Surface.R, p.Surface.G, p.Surface.B);
        var surfaceClear = Color.FromArgb(0, p.Surface.R, p.Surface.G, p.Surface.B);

        const double scale1U = 9.0 / 24.0;
        const double scale2U = 11.0 / 24.0;
        const double noteScale = 16.0 / 24.0;
        const double cycleScale = 14.0 / 24.0;

        return new ServerRackRenderCache
        {
            Palette = p,
            Textures = textures,
            CavityBrush = new ImmutableSolidColorBrush(p.Cavity),
            FrameLoBrush = new ImmutableSolidColorBrush(p.FrameLo),
            FootBrush = new ImmutableSolidColorBrush(Oklch.ToColor(0.14, 0, 0)),
            TopVentDotBrush = new ImmutableSolidColorBrush(Oklch.ToColor(0, 0, 0, 0.75)),
            LidVentDotBrush = new ImmutableSolidColorBrush(Oklch.ToColor(0, 0, 0, 0.55)),
            MountHoleBrush = new ImmutableSolidColorBrush(Oklch.ToColor(0, 0, 0, 0.85)),
            MountHoleRimBrush = new ImmutableSolidColorBrush(Oklch.ToColor(1.0, 0, 0, 0.10)),
            ChassisTopLineBrush = new ImmutableSolidColorBrush(Oklch.ToColor(1.0, 0, 0, 0.12)),
            PlinthTopLineBrush = new ImmutableSolidColorBrush(Oklch.ToColor(1.0, 0, 0, 0.06)),
            BevelHiBrush = new ImmutableSolidColorBrush(p.BevelHi),
            BevelLoBrush = new ImmutableSolidColorBrush(p.BevelLo),
            BevelSideBrush = new ImmutableSolidColorBrush(p.BevelSide),
            CreaseHiBrush = new ImmutableSolidColorBrush(p.CreaseHi),
            CreaseLoBrush = new ImmutableSolidColorBrush(p.CreaseLo),
            VentHoleBrush = new ImmutableSolidColorBrush(p.Hole),
            VentEdgeBrush = new ImmutableSolidColorBrush(p.SlotEdge),
            SwitchTabBrush = new ImmutableSolidColorBrush(Oklch.ToColor(0.06, 0, 0)),
            DriveTopHiliteBrush = new ImmutableSolidColorBrush(Oklch.ToColor(1.0, 0, 0, 0.12)),
            DriveDarkSocketBrush = new ImmutableSolidColorBrush(Oklch.ToColor(0.12, 0, 0)),
            DriveVentDarkBrush = new ImmutableSolidColorBrush(Oklch.ToColor(0, 0, 0, 0.55)),
            LedActBrush = new ImmutableSolidColorBrush(ledAct),
            LedActHaloBrush = new ImmutableSolidColorBrush(Oklch.WithAlpha(ledAct, 0.45)),
            RailBallRingBrush = new ImmutableSolidColorBrush(Oklch.ToColor(0.42, 0, 0)),
            RailBallCoreBrush = new ImmutableSolidColorBrush(Oklch.ToColor(0.82, 0, 0)),
            RailBumperBrush = new ImmutableSolidColorBrush(Oklch.ToColor(0.22, 0, 0)),
            RailLatchBrush = new ImmutableSolidColorBrush(Oklch.ToColor(0.95, 0, 0)),
            RailLatchGlowBrush = new ImmutableSolidColorBrush(Oklch.ToColor(1.0, 0, 0, 0.45)),
            GlassRimBrush = new ImmutableSolidColorBrush(Oklch.ToColor(1.0, 0, 0, 0.09)),
            GlassLineBrush = new ImmutableSolidColorBrush(glassLine),
            SparkBrush = new ImmutableSolidColorBrush(sparkOk),
            SparkWarnBrush = new ImmutableSolidColorBrush(sparkWarn),
            VeilBrush = new ImmutableSolidColorBrush(p.Veil),
            DropBlackBrush = new ImmutableSolidColorBrush(Oklch.ToColor(0, 0, 0, 0.30)),
            HandleShadowBrush = new ImmutableSolidColorBrush(Oklch.ToColor(0, 0, 0, 0.30)),
            CycleBgNormal = new ImmutableSolidColorBrush(Oklch.ToColor(1.0, 0, 0, 0.07)),
            CycleBgHover = new ImmutableSolidColorBrush(Oklch.ToColor(1.0, 0, 0, 0.13)),
            CycleBgWarn = new ImmutableSolidColorBrush(Oklch.ToColor(0.96, 0, 0)),
            CycleBgWarnHover = new ImmutableSolidColorBrush(Colors.White),

            VeilSteps = SolidOpacitySteps(p.Veil),
            LedActSteps = SolidOpacitySteps(ledAct),
            LedActHaloSteps = SolidOpacitySteps(Oklch.WithAlpha(ledAct, 0.45)),
            RailLatchSteps = SolidOpacitySteps(Oklch.ToColor(0.95, 0, 0)),
            RailLatchGlowSteps = SolidOpacitySteps(Oklch.ToColor(1.0, 0, 0, 0.45)),
            SpecularSheenGradSteps = LinearOpacitySteps(new Point(0, 0), new Point(1, 0),
                new GradientStop(clearWhite, 0.0),
                new GradientStop(p.SpecSoft, 0.30),
                new GradientStop(p.Spec, 0.50),
                new GradientStop(p.SpecSoft, 0.70),
                new GradientStop(clearWhite, 1.0)),
            GlintSweepGradSteps = LinearOpacitySteps(new Point(0, 0), new Point(1, 0),
                new GradientStop(clearWhite, 0.0),
                new GradientStop(p.GlintTint, 0.50),
                new GradientStop(clearWhite, 1.0)),
            MouthShadowGradSteps = LinearOpacitySteps(new Point(0, 0), new Point(0, 1),
                new GradientStop(Oklch.ToColor(0, 0, 0, 0.60), 0.0),
                new GradientStop(Oklch.ToColor(0, 0, 0, 0.20), 0.45),
                new GradientStop(clearBlack, 1.0)),
            LidSheenGradSteps = LinearOpacitySteps(new Point(0, 0), new Point(0, 1),
                new GradientStop(clearWhite, 0.0),
                new GradientStop(p.SpecSoft, 0.50),
                new GradientStop(clearWhite, 1.0)),
            BloomInnerPens = PenOpacitySteps(ledOk, 1.5),
            BloomOuterPens = PenOpacitySteps(Oklch.WithAlpha(ledOk, 0.35), 4.5),

            ChassisBaseGrad = Linear(new Point(0, 0), new Point(0, 1),
                new GradientStop(p.FrameHi, 0.0),
                new GradientStop(p.Frame, 0.10),
                new GradientStop(p.FrameLo, 1.0)),
            ChassisSideGrad = Linear(new Point(0, 0), new Point(1, 0),
                new GradientStop(Oklch.ToColor(1.0, 0, 0, 0.06), 0.0),
                new GradientStop(clearWhite, 0.025),
                new GradientStop(clearWhite, 0.975),
                new GradientStop(Oklch.ToColor(1.0, 0, 0, 0.04), 1.0)),
            PlinthTopShadowGrad = Linear(new Point(0, 0), new Point(0, 1),
                new GradientStop(Oklch.ToColor(0, 0, 0, 0.35), 0.0),
                new GradientStop(clearBlack, 0.35)),
            CavityTopShadowGrad = Linear(new Point(0, 0), new Point(0, 1),
                new GradientStop(Oklch.ToColor(0, 0, 0, 0.60), 0.0),
                new GradientStop(clearBlack, 1.0)),
            EarStartGrad = Linear(new Point(0, 0), new Point(1, 0),
                new GradientStop(Oklch.ToColor(0, 0, 0, 0.05), 0.0),
                new GradientStop(clearBlack, 1.0)),
            EarEndGrad = Linear(new Point(1, 0), new Point(0, 0),
                new GradientStop(Oklch.ToColor(0, 0, 0, 0.05), 0.0),
                new GradientStop(clearBlack, 1.0)),
            HandleGrad = Linear(new Point(0, 0), new Point(1, 0),
                new GradientStop(p.ScrewLo, 0.0),
                new GradientStop(p.ScrewHi, 0.38),
                new GradientStop(p.Screw, 0.62),
                new GradientStop(p.ScrewLo, 1.0)),
            ReadoutBgGrad = Linear(new Point(0, 0), new Point(0, 1),
                new GradientStop(Oklch.ToColor(0.22, 0, 0), 0.0),
                new GradientStop(Oklch.ToColor(0.13, 0, 0), 1.0)),
            ReadoutGlowOk = Radial(new Point(0.5, 0.5), 0.5, 0.5,
                new GradientStop(Oklch.WithAlpha(p.LcdOk, 0.22), 0.0),
                new GradientStop(Oklch.WithAlpha(p.LcdOk, 0.0), 1.0)),
            ReadoutGlowWarn = Radial(new Point(0.5, 0.5), 0.5, 0.5,
                new GradientStop(Oklch.WithAlpha(ledWarn, 0.22), 0.0),
                new GradientStop(Oklch.WithAlpha(ledWarn, 0.0), 1.0)),
            ReadoutGlowBoot = Radial(new Point(0.5, 0.5), 0.5, 0.5,
                new GradientStop(Oklch.WithAlpha(p.LcdBoot, 0.22), 0.0),
                new GradientStop(Oklch.WithAlpha(p.LcdBoot, 0.0), 1.0)),
            FanRecessGrad = Radial(new Point(0.5, 0.45), 0.65, 0.75,
                new GradientStop(Oklch.ToColor(0.25, 0, 0), 0.0),
                new GradientStop(Oklch.ToColor(0.09, 0, 0), 0.75),
                new GradientStop(Oklch.ToColor(0.09, 0, 0), 1.0)),
            SwitchPortBgGrad = Linear(new Point(0, 0), new Point(0, 1),
                new GradientStop(Oklch.ToColor(0.10, 0, 0), 0.0),
                new GradientStop(Oklch.ToColor(0.19, 0, 0), 1.0)),
            DriveBgGrad = Linear(new Point(0, 0), new Point(0, 1),
                new GradientStop(Oklch.ToColor(0.32, 0, 0), 0.0),
                new GradientStop(Oklch.ToColor(0.20, 0, 0), 1.0)),
            SpecularSheenGrad = Linear(new Point(0, 0), new Point(1, 0),
                new GradientStop(clearWhite, 0.0),
                new GradientStop(p.SpecSoft, 0.30),
                new GradientStop(p.Spec, 0.50),
                new GradientStop(p.SpecSoft, 0.70),
                new GradientStop(clearWhite, 1.0)),
            GlintSweepGrad = Linear(new Point(0, 0), new Point(1, 0),
                new GradientStop(clearWhite, 0.0),
                new GradientStop(p.GlintTint, 0.50),
                new GradientStop(clearWhite, 1.0)),
            RailChannelStartGrad = Linear(new Point(0, 0), new Point(1, 0),
                new GradientStop(Oklch.ToColor(0.07, 0, 0), 0.0),
                new GradientStop(Oklch.ToColor(0.15, 0, 0), 0.70),
                new GradientStop(Oklch.ToColor(0.10, 0, 0), 1.0)),
            RailChannelEndGrad = Linear(new Point(1, 0), new Point(0, 0),
                new GradientStop(Oklch.ToColor(0.07, 0, 0), 0.0),
                new GradientStop(Oklch.ToColor(0.15, 0, 0), 0.70),
                new GradientStop(Oklch.ToColor(0.10, 0, 0), 1.0)),
            RailMiddleGrad = Linear(new Point(0, 0), new Point(1, 0),
                new GradientStop(Oklch.ToColor(0.32, 0, 0), 0.0),
                new GradientStop(Oklch.ToColor(0.58, 0, 0), 0.40),
                new GradientStop(Oklch.ToColor(0.46, 0, 0), 0.60),
                new GradientStop(Oklch.ToColor(0.28, 0, 0), 1.0)),
            RailInnerGrad = Linear(new Point(0, 0), new Point(1, 0),
                new GradientStop(Oklch.ToColor(0.56, 0, 0), 0.0),
                new GradientStop(Oklch.ToColor(0.88, 0, 0), 0.45),
                new GradientStop(Oklch.ToColor(0.70, 0, 0), 0.65),
                new GradientStop(Oklch.ToColor(0.48, 0, 0), 1.0)),
            LidDepthShadeGrad = Linear(new Point(0, 0), new Point(0, 1),
                new GradientStop(Oklch.ToColor(0, 0, 0, 0.16), 0.0),
                new GradientStop(clearBlack, 0.34)),
            LidSheenGrad = Linear(new Point(0, 0), new Point(0, 1),
                new GradientStop(clearWhite, 0.0),
                new GradientStop(p.SpecSoft, 0.50),
                new GradientStop(clearWhite, 1.0)),
            MouthShadowGrad = Linear(new Point(0, 0), new Point(0, 1),
                new GradientStop(Oklch.ToColor(0, 0, 0, 0.60), 0.0),
                new GradientStop(Oklch.ToColor(0, 0, 0, 0.20), 0.45),
                new GradientStop(clearBlack, 1.0)),
            PanelBgGrad = Linear(new Point(0, 0), new Point(0, 1),
                new GradientStop(Oklch.ToColor(0.225, 0, 0), 0.0),
                new GradientStop(Oklch.ToColor(0.16, 0, 0), 1.0)),
            GlassReflectionGrad = Linear(new Point(0.2, 0), new Point(0.5, 1),
                new GradientStop(Oklch.ToColor(1.0, 0, 0, 0.09), 0.0),
                new GradientStop(Oklch.ToColor(1.0, 0, 0, 0.03), 0.38),
                new GradientStop(clearWhite, 0.40)),
            SparkAreaOkGrad = Linear(new Point(0, 0), new Point(0, 1),
                new GradientStop(Oklch.WithAlpha(sparkOk, 0.32), 0.0),
                new GradientStop(Oklch.WithAlpha(sparkOk, 0.0), 1.0)),
            SparkAreaWarnGrad = Linear(new Point(0, 0), new Point(0, 1),
                new GradientStop(Oklch.WithAlpha(sparkWarn, 0.32), 0.0),
                new GradientStop(Oklch.WithAlpha(sparkWarn, 0.0), 1.0)),
            DotGlowOkGrad = Radial(new Point(0.5, 0.5), 0.5, 0.5,
                new GradientStop(Oklch.WithAlpha(sparkOk, 0.60), 0.0),
                new GradientStop(Oklch.WithAlpha(sparkOk, 0.0), 1.0)),
            DotGlowWarnGrad = Radial(new Point(0.5, 0.5), 0.5, 0.5,
                new GradientStop(Oklch.WithAlpha(sparkWarn, 0.60), 0.0),
                new GradientStop(Oklch.WithAlpha(sparkWarn, 0.0), 1.0)),
            StageFadeTopGrad = Linear(new Point(0, 0), new Point(0, 1),
                new GradientStop(surfaceOpaque, 0.0),
                new GradientStop(surfaceClear, 1.0)),
            StageFadeBottomGrad = Linear(new Point(0, 0), new Point(0, 1),
                new GradientStop(surfaceClear, 0.0),
                new GradientStop(surfaceOpaque, 1.0)),

            ChassisBorderPen = new ImmutablePen(new ImmutableSolidColorBrush(Oklch.ToColor(0, 0, 0, 0.45)), 1.0),
            WellBorderPen = new ImmutablePen(new ImmutableSolidColorBrush(Oklch.ToColor(0, 0, 0, 0.55)), 1.0),
            FocusRingPen = new ImmutablePen(new ImmutableSolidColorBrush(p.FocusRing), 2.0),
            BevelHiPen06 = new ImmutablePen(new ImmutableSolidColorBrush(p.BevelHi), 0.6),
            BevelHiPen075 = new ImmutablePen(new ImmutableSolidColorBrush(p.BevelHi), 0.75),
            BevelHiPen10 = new ImmutablePen(new ImmutableSolidColorBrush(p.BevelHi), 1.0),
            ReadoutBorderPen = new ImmutablePen(new ImmutableSolidColorBrush(Oklch.ToColor(0, 0, 0, 0.80)), 0.75),
            FanBorderPen = new ImmutablePen(new ImmutableSolidColorBrush(Oklch.ToColor(0, 0, 0, 0.50)), 0.75),
            DriveBorderPen = new ImmutablePen(new ImmutableSolidColorBrush(Oklch.ToColor(0, 0, 0, 0.65)), 0.75),
            RailMidBorderPen = new ImmutablePen(new ImmutableSolidColorBrush(Oklch.ToColor(0, 0, 0, 0.60)), 0.75),
            RailInBorderPen = new ImmutablePen(new ImmutableSolidColorBrush(Oklch.ToColor(0, 0, 0, 0.50)), 0.75),
            PanelBorderPen = new ImmutablePen(new ImmutableSolidColorBrush(Oklch.ToColor(0, 0, 0, 0.55)), 1.0),
            CycleBorderPen = new ImmutablePen(new ImmutableSolidColorBrush(Oklch.ToColor(1.0, 0, 0, 0.14)), 1.0),
            SparkLineOkPen = new ImmutablePen(new ImmutableSolidColorBrush(sparkOk), 1.75, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round),
            SparkLineWarnPen = new ImmutablePen(new ImmutableSolidColorBrush(sparkWarn), 1.75, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round),
            DotRimPen = new ImmutablePen(new ImmutableSolidColorBrush(Oklch.ToColor(0.175, 0, 0)), 2.0),
            BloomInnerPen = new ImmutablePen(new ImmutableSolidColorBrush(ledOk), 1.5),
            BloomOuterPen = new ImmutablePen(new ImmutableSolidColorBrush(Oklch.WithAlpha(ledOk, 0.35)), 4.5),
            PowerIcon1UNormalPen = new ImmutablePen(new ImmutableSolidColorBrush(p.InkSoft), 2.25 / scale1U, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round),
            PowerIcon1UHoverPen = new ImmutablePen(new ImmutableSolidColorBrush(p.Ink), 2.25 / scale1U, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round),
            PowerIcon2UNormalPen = new ImmutablePen(new ImmutableSolidColorBrush(p.InkSoft), 2.25 / scale2U, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round),
            PowerIcon2UHoverPen = new ImmutablePen(new ImmutableSolidColorBrush(p.Ink), 2.25 / scale2U, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round),
            NoteOkIconPen = new ImmutablePen(new ImmutableSolidColorBrush(ledOk), 1.75 / noteScale, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round),
            NoteWarnIconPen = new ImmutablePen(new ImmutableSolidColorBrush(ledWarn), 1.75 / noteScale, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round),
            NoteBusyIconPen = new ImmutablePen(new ImmutableSolidColorBrush(sparkOk), 1.75 / noteScale, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round),
            CycleNormalIconPen = new ImmutablePen(new ImmutableSolidColorBrush(glassInk), 1.75 / cycleScale, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round),
            CycleWarnIconPen = new ImmutablePen(new ImmutableSolidColorBrush(Oklch.ToColor(0.18, 0, 0)), 1.75 / cycleScale, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round),
            CycleBusyIconPen = new ImmutablePen(new ImmutableSolidColorBrush(glassMuted), 1.75 / cycleScale, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round)
        };
    }
}

internal static class ServerRackTextures
{
    private readonly record struct PaletteKey(
        Color MetalHi,
        Color Metal,
        Color MetalLo,
        Color Top,
        Color Bottom,
        Color EnvHi,
        Color EnvLo,
        Color ScrewHi,
        Color Screw,
        Color ScrewLo,
        Color Slot,
        Color Bezel,
        Color BevelHi,
        Color LedOk,
        Color LedWarn,
        Color LedAct);

    private static readonly object s_gate = new();
    private static PaletteKey? s_lastKey;
    private static ServerRackTextureSet? s_lastSet;
    private static WriteableBitmap? s_powderGrain;
    private static IImmutableBrush? s_powderTileBrush;
    private static WriteableBitmap? s_fanBlurred;
    private static WriteableBitmap? s_fanCrisp;
    private static WriteableBitmap? s_screwDome;
    private static WriteableBitmap? s_softShadowTop;
    private static IImmutableBrush[]? s_softShadowTopSteps;

    public static ServerRackTextureSet Get(ServerRackPalette p)
    {
        var ledOk = p.LedOk;
        var ledWarn = p.LedWarn;
        var ledAct = p.LedAct;

        var key = new PaletteKey(
            p.MetalHi, p.Metal, p.MetalLo,
            p.Top, p.Bottom, p.EnvHi, p.EnvLo,
            p.ScrewHi, p.Screw, p.ScrewLo, p.Slot,
            p.Bezel, p.BevelHi, ledOk, ledWarn, ledAct);

        lock (s_gate)
        {
            if (s_lastKey == key && s_lastSet is not null)
            {
                return s_lastSet;
            }

            if (s_powderGrain is null || s_powderTileBrush is null)
            {
                s_powderGrain = BuildPowderGrain(96, 96);
                s_powderTileBrush = new ImageBrush(s_powderGrain)
                {
                    TileMode = TileMode.Tile,
                    Stretch = Stretch.None,
                    SourceRect = new RelativeRect(0, 0, 96, 96, RelativeUnit.Absolute),
                    DestinationRect = new RelativeRect(0, 0, 96, 96, RelativeUnit.Absolute)
                }.ToImmutable();
            }

            if (s_fanCrisp is null || s_fanBlurred is null)
            {
                s_fanCrisp = BuildFanRotor(64, blur: false);
                s_fanBlurred = BuildFanRotor(64, blur: true);
            }

            s_screwDome ??= BuildScrewDomeOverlay(40);
            if (s_softShadowTop is null || s_softShadowTopSteps is null)
            {
                s_softShadowTop = BuildSoftShadowTop(96, 32);
                s_softShadowTopSteps = BuildImageOpacitySteps(s_softShadowTop);
            }

            // Compact dimensions keep startup texture generation ~4x faster on Mono WASM while staying visually identical.
            var brushed = BuildBrushedMetal(256, 64, p);
            var screw = BuildScrewHead(40, p);
            var hexMesh = BuildHexGrilleMesh(96, 52, p);
            var hexTileBrush = new ImageBrush(hexMesh)
            {
                TileMode = TileMode.Tile,
                Stretch = Stretch.Fill,
                SourceRect = new RelativeRect(0, 0, 96, 52, RelativeUnit.Absolute),
                DestinationRect = new RelativeRect(0, 0, 48, 26, RelativeUnit.Absolute)
            }.ToImmutable();

            var ledGlowOk = BuildLedGlowSprite(48, ledOk);
            var ledGlowWarn = BuildLedGlowSprite(48, ledWarn);
            var ledGlowAct = BuildLedGlowSprite(48, ledAct);
            var powerRingGlow = BuildPowerRingGlow(64, ledOk);

            var set = new ServerRackTextureSet
            {
                BrushedMetal = brushed,
                PowderGrain = s_powderGrain,
                PowderTileBrush = s_powderTileBrush,
                ScrewHead = screw,
                ScrewDomeOverlay = s_screwDome,
                HexGrilleMask = hexMesh,
                HexGrilleTileBrush = hexTileBrush,
                FanRotorBlurred = s_fanBlurred,
                FanRotorCrisp = s_fanCrisp,
                LedSocket = BuildLedSocket(16, p.BevelHi),
                LedGlowOk = ledGlowOk,
                LedGlowOkSteps = BuildImageOpacitySteps(ledGlowOk),
                LedGlowWarn = ledGlowWarn,
                LedGlowWarnSteps = BuildImageOpacitySteps(ledGlowWarn),
                LedGlowAct = ledGlowAct,
                LedGlowActSteps = BuildImageOpacitySteps(ledGlowAct),
                PowerButtonCap = BuildPowerButtonCap(40, p),
                PowerRingGlow = powerRingGlow,
                PowerRingGlowSteps = BuildImageOpacitySteps(powerRingGlow),
                SoftShadowTop = s_softShadowTop,
                SoftShadowTopSteps = s_softShadowTopSteps
            };

            s_lastKey = key;
            s_lastSet = set;
            return set;
        }
    }

    private static IImmutableBrush[] BuildImageOpacitySteps(WriteableBitmap bitmap)
    {
        var arr = new IImmutableBrush[ServerRackRenderCache.OpacitySteps + 1];
        var src = new RelativeRect(0, 0, bitmap.PixelSize.Width, bitmap.PixelSize.Height, RelativeUnit.Absolute);
        for (var i = 0; i <= ServerRackRenderCache.OpacitySteps; i++)
        {
            arr[i] = new ImageBrush(bitmap)
            {
                TileMode = TileMode.None,
                Stretch = Stretch.Fill,
                SourceRect = src,
                DestinationRect = RelativeRect.Fill,
                Opacity = i / (double)ServerRackRenderCache.OpacitySteps
            }.ToImmutable();
        }
        return arr;
    }

    // --- Noise helpers (deterministic tileable fractal value noise matching SVG feTurbulence) ---

    private static double Hash2(int x, int y, int seed)
    {
        uint h = unchecked((uint)(x * 374761393 + y * 668265263 + seed * 1442695041));
        h = unchecked((h ^ (h >> 13)) * 1274126177u);
        h ^= h >> 16;
        return (h & 0xFFFFFFu) / 16777216.0;
    }

    private static double SmoothValueNoise(double x, double y, int periodX, int periodY, int seed)
    {
        var xi = (int)Math.Floor(x);
        var yi = (int)Math.Floor(y);
        var tx = x - xi;
        var ty = y - yi;
        tx = tx * tx * (3.0 - 2.0 * tx);
        ty = ty * ty * (3.0 - 2.0 * ty);

        var x0 = ((xi % periodX) + periodX) % periodX;
        var x1 = (x0 + 1) % periodX;
        var y0 = ((yi % periodY) + periodY) % periodY;
        var y1 = (y0 + 1) % periodY;

        var a = Hash2(x0, y0, seed);
        var b = Hash2(x1, y0, seed);
        var c = Hash2(x0, y1, seed);
        var d = Hash2(x1, y1, seed);

        var top = a + (b - a) * tx;
        var bot = c + (d - c) * tx;
        return top + (bot - top) * ty;
    }

    private static double FractalNoise(double x, double y, double freqX, double freqY, int octaves, int width, int height, int seed)
    {
        double sum = 0;
        double amp = 0.5;
        double norm = 0;
        double fx = freqX;
        double fy = freqY;
        for (var o = 0; o < octaves; o++)
        {
            var px = Math.Max(1, (int)Math.Round(width * fx));
            var py = Math.Max(1, (int)Math.Round(height * fy));
            sum += amp * SmoothValueNoise(x * px / width, y * py / height, px, py, seed + o * 17);
            norm += amp;
            amp *= 0.5;
            fx *= 2.0;
            fy *= 2.0;
        }
        return sum / norm;
    }

    private static double SoftLight(double b, double s)
    {
        if (s <= 0.5)
        {
            return b - (1.0 - 2.0 * s) * b * (1.0 - b);
        }
        var d = b <= 0.25 ? ((16.0 * b - 12.0) * b + 4.0) * b : Math.Sqrt(b);
        return b + (2.0 * s - 1.0) * (d - b);
    }

    private static double Over(double dst, double src, double srcA)
        => dst * (1.0 - srcA) + src * srcA;

    private static byte ToByte(double v)
        => (byte)Math.Clamp((int)Math.Round(v * 255.0), 0, 255);

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static (double R, double G, double B) EvalBrushedBase(double u, double v, ServerRackPalette p, double grain)
    {
        double br, bg, bb;
        if (v <= 0.42)
        {
            var t = v / 0.42;
            br = Lerp(p.MetalHi.R, p.Metal.R, t) / 255.0;
            bg = Lerp(p.MetalHi.G, p.Metal.G, t) / 255.0;
            bb = Lerp(p.MetalHi.B, p.Metal.B, t) / 255.0;
        }
        else
        {
            var t = (v - 0.42) / 0.58;
            br = Lerp(p.Metal.R, p.MetalLo.R, t) / 255.0;
            bg = Lerp(p.Metal.G, p.MetalLo.G, t) / 255.0;
            bb = Lerp(p.Metal.B, p.MetalLo.B, t) / 255.0;
        }

        br = SoftLight(br, grain);
        bg = SoftLight(bg, grain);
        bb = SoftLight(bb, grain);

        var (er, eg, eb, ea) = EvalHorizontalEnv(u, p);
        br = Over(br, er, ea);
        bg = Over(bg, eg, ea);
        bb = Over(bb, eb, ea);

        if (v < 0.38)
        {
            var a = (1.0 - v / 0.38) * (p.Top.A / 255.0);
            br = Over(br, p.Top.R / 255.0, a);
            bg = Over(bg, p.Top.G / 255.0, a);
            bb = Over(bb, p.Top.B / 255.0, a);
        }
        else if (v > 0.70)
        {
            var a = ((v - 0.70) / 0.30) * (p.Bottom.A / 255.0);
            br = Over(br, p.Bottom.R / 255.0, a);
            bg = Over(bg, p.Bottom.G / 255.0, a);
            bb = Over(bb, p.Bottom.B / 255.0, a);
        }

        return (br, bg, bb);
    }

    private static (double R, double G, double B, double A) EvalHorizontalEnv(double u, ServerRackPalette p)
    {
        Color c0, c1;
        double t;
        var clear = Color.FromArgb(0, 0, 0, 0);
        if (u < 0.16)
        {
            c0 = p.EnvLo; c1 = clear; t = u / 0.16;
        }
        else if (u < 0.33)
        {
            c0 = clear; c1 = p.EnvHi; t = (u - 0.16) / 0.17;
        }
        else if (u < 0.50)
        {
            c0 = p.EnvHi; c1 = clear; t = (u - 0.33) / 0.17;
        }
        else if (u < 0.68)
        {
            c0 = clear; c1 = p.EnvLo; t = (u - 0.50) / 0.18;
        }
        else if (u < 0.85)
        {
            c0 = p.EnvLo; c1 = p.EnvHi; t = (u - 0.68) / 0.17;
        }
        else
        {
            c0 = p.EnvHi; c1 = p.EnvLo; t = (u - 0.85) / 0.15;
        }

        var a = (c0.A + (c1.A - c0.A) * t) / 255.0;
        if (a <= 1e-4)
        {
            return (0, 0, 0, 0);
        }
        var a0 = c0.A / 255.0;
        var a1 = c1.A / 255.0;
        var pr = (c0.R / 255.0) * a0 * (1.0 - t) + (c1.R / 255.0) * a1 * t;
        var pg = (c0.G / 255.0) * a0 * (1.0 - t) + (c1.G / 255.0) * a1 * t;
        var pb = (c0.B / 255.0) * a0 * (1.0 - t) + (c1.B / 255.0) * a1 * t;
        return (pr / a, pg / a, pb / a, a);
    }

    private static WriteableBitmap BuildBrushedMetal(int width, int height, ServerRackPalette p)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            var v = y / (double)(height - 1);
            for (var x = 0; x < width; x++)
            {
                var u = x / (double)(width - 1);
                var n = FractalNoise(x, y, 0.004, 0.70, 3, width, height, 5);
                var grain = ServerRackMath.Clamp(1.7 * n - 0.35);
                var (r, g, b) = EvalBrushedBase(u, v, p, grain);
                var idx = (y * width + x) * 4;
                pixels[idx + 0] = ToByte(b);
                pixels[idx + 1] = ToByte(g);
                pixels[idx + 2] = ToByte(r);
                pixels[idx + 3] = 255;
            }
        }
        return CreateBitmap(width, height, pixels);
    }

    private static WriteableBitmap BuildHexGrilleMesh(int width, int height, ServerRackPalette p)
    {
        // Exact 2x resolution tile of 6x5.2px honeycomb cells (cell 12 x 10.4, width=96=8 cells, height=52=5 cells)
        const double cellW = 12.0;
        const double cellH = 10.4;
        const double holeR = 4.0;
        const double holeOuter = 5.0;

        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            var v = y / (double)(height - 1);
            for (var x = 0; x < width; x++)
            {
                var d1 = GridHoleDistance(x, y, 0.0, 0.0, cellW, cellH);
                var d2 = GridHoleDistance(x, y, cellW * 0.5, cellH * 0.5, cellW, cellH);
                var d = Math.Min(d1, d2);
                var alpha = ServerRackMath.Clamp((d - holeR) / (holeOuter - holeR));
                var idx = (y * width + x) * 4;
                if (alpha <= 0.004)
                {
                    continue;
                }

                var u = x / (double)(width - 1);
                var n = FractalNoise(x, y, 0.01, 0.50, 2, width, height, 5);
                var grain = ServerRackMath.Clamp(1.7 * n - 0.35);
                var (r, g, b) = EvalBrushedBase(u, v, p, grain);
                pixels[idx + 0] = ToByte(b * alpha);
                pixels[idx + 1] = ToByte(g * alpha);
                pixels[idx + 2] = ToByte(r * alpha);
                pixels[idx + 3] = ToByte(alpha);
            }
        }
        return CreateBitmap(width, height, pixels);
    }

    private static double GridHoleDistance(double x, double y, double ox, double oy, double cw, double ch)
    {
        var gx = ((x - ox) % cw + cw) % cw;
        var gy = ((y - oy) % ch + ch) % ch;
        var dx = gx - cw * 0.5;
        var dy = gy - ch * 0.5;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static WriteableBitmap BuildPowderGrain(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var n = FractalNoise(x, y, 0.85, 0.85, 2, width, height, 9);
                var v = ServerRackMath.Clamp(1.3 * n - 0.15);
                var delta = v - 0.5;
                var alpha = Math.Abs(delta) * 0.22;
                var lum = delta >= 0 ? 1.0 : 0.0;
                var idx = (y * width + x) * 4;
                pixels[idx + 0] = ToByte(lum * alpha);
                pixels[idx + 1] = ToByte(lum * alpha);
                pixels[idx + 2] = ToByte(lum * alpha);
                pixels[idx + 3] = ToByte(alpha);
            }
        }
        return CreateBitmap(width, height, pixels);
    }

    private static WriteableBitmap BuildScrewHead(int size, ServerRackPalette p)
    {
        var pixels = new byte[size * size * 4];
        var half = (size - 1) * 0.5;
        var radius = size * 0.5;

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var dx = (x - half) / radius;
                var dy = (y - half) / radius;
                var r = Math.Sqrt(dx * dx + dy * dy);
                var edgeAlpha = ServerRackMath.Clamp((1.0 - r) * radius);
                var idx = (y * size + x) * 4;
                if (edgeAlpha <= 0.004)
                {
                    continue;
                }

                var angleDeg = (Math.Atan2(dy, dx) * 180.0 / Math.PI + 360.0) % 18.0;
                var rimColor = angleDeg < 9.0 ? p.ScrewLo : p.ScrewHi;
                double cr = rimColor.R / 255.0;
                double cg = rimColor.G / 255.0;
                double cb = rimColor.B / 255.0;

                if (r < 0.66)
                {
                    Color cap;
                    double capA;
                    if (r <= 0.58)
                    {
                        cap = p.Screw;
                        capA = 1.0;
                    }
                    else if (r <= 0.63)
                    {
                        var t = (r - 0.58) / 0.05;
                        cap = Color.FromRgb(
                            ToByte(Lerp(p.Screw.R, p.ScrewLo.R, t) / 255.0),
                            ToByte(Lerp(p.Screw.G, p.ScrewLo.G, t) / 255.0),
                            ToByte(Lerp(p.Screw.B, p.ScrewLo.B, t) / 255.0));
                        capA = 1.0;
                    }
                    else
                    {
                        cap = p.ScrewLo;
                        capA = 1.0 - (r - 0.63) / 0.03;
                    }
                    cr = Over(cr, cap.R / 255.0, capA);
                    cg = Over(cg, cap.G / 255.0, capA);
                    cb = Over(cb, cap.B / 255.0, capA);
                }

                var inH = Math.Abs(dx) <= 0.56 && Math.Abs(dy) <= 0.15;
                var inV = Math.Abs(dx) <= 0.15 && Math.Abs(dy) <= 0.56;
                if (inH || inV)
                {
                    var sa = p.Slot.A / 255.0;
                    cr = Over(cr, p.Slot.R / 255.0, sa);
                    cg = Over(cg, p.Slot.G / 255.0, sa);
                    cb = Over(cb, p.Slot.B / 255.0, sa);
                }

                pixels[idx + 0] = ToByte(cb * edgeAlpha);
                pixels[idx + 1] = ToByte(cg * edgeAlpha);
                pixels[idx + 2] = ToByte(cr * edgeAlpha);
                pixels[idx + 3] = ToByte(edgeAlpha);
            }
        }
        return CreateBitmap(size, size, pixels);
    }

    private static WriteableBitmap BuildScrewDomeOverlay(int size)
    {
        var pixels = new byte[size * size * 4];
        var half = (size - 1) * 0.5;
        var radius = size * 0.5;

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var u = x / (double)(size - 1);
                var v = y / (double)(size - 1);
                var dx = (x - half) / radius;
                var dy = (y - half) / radius;
                var r = Math.Sqrt(dx * dx + dy * dy);
                var clip = ServerRackMath.Clamp((1.0 - r) * radius);
                if (clip <= 0.004)
                {
                    continue;
                }

                // Top-left specular highlight at (0.34, 0.28), radius 0.46
                var dHi = Math.Sqrt((u - 0.34) * (u - 0.34) + (v - 0.28) * (v - 0.28)) / 0.46;
                var aHi = Math.Max(0.0, 1.0 - dHi) * 0.75;

                // Bottom-right shade at (0.68, 0.78), radius 0.52
                var dLo = Math.Sqrt((u - 0.68) * (u - 0.68) + (v - 0.78) * (v - 0.78)) / 0.52;
                var aLo = Math.Max(0.0, 1.0 - dLo) * 0.28;

                // Combine white(aHi) over black(aLo)
                var outA = aHi + aLo * (1.0 - aHi);
                var lum = outA > 1e-4 ? aHi / outA : 0.0;
                var finalA = outA * clip;
                var idx = (y * size + x) * 4;
                pixels[idx + 0] = ToByte(lum * finalA);
                pixels[idx + 1] = ToByte(lum * finalA);
                pixels[idx + 2] = ToByte(lum * finalA);
                pixels[idx + 3] = ToByte(finalA);
            }
        }
        return CreateBitmap(size, size, pixels);
    }

    private static WriteableBitmap BuildLedSocket(int size, Color bevelHi)
    {
        var pixels = new byte[size * size * 4];
        var half = (size - 1) * 0.5;
        var r = size * 0.42;
        var cHi = Oklch.ToColor(0.42, 0, 0);
        var cLo = Oklch.ToColor(0.16, 0, 0);

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var dx = x - half;
                var dy = y - half;
                var dist = Math.Sqrt(dx * dx + dy * dy);
                var idx = (y * size + x) * 4;

                if (dist <= r + 0.5)
                {
                    var alpha = ServerRackMath.Clamp(r + 0.5 - dist);
                    var gx = (dx / r + 1.0) * 0.5 - 0.40;
                    var gy = (dy / r + 1.0) * 0.5 - 0.35;
                    var gt = ServerRackMath.Clamp(Math.Sqrt(gx * gx + gy * gy) / 0.65);
                    var lum = Lerp(cHi.R, cLo.R, gt) / 255.0;
                    if (dist > r - 0.7)
                    {
                        lum *= 0.45;
                    }
                    pixels[idx + 0] = ToByte(lum * alpha);
                    pixels[idx + 1] = ToByte(lum * alpha);
                    pixels[idx + 2] = ToByte(lum * alpha);
                    pixels[idx + 3] = ToByte(alpha);
                }
                else
                {
                    var dy2 = y - (half + 1.0);
                    var dist2 = Math.Sqrt(dx * dx + dy2 * dy2);
                    if (dist2 <= r + 0.7)
                    {
                        var ba = ServerRackMath.Clamp(r + 0.7 - dist2) * (bevelHi.A / 255.0);
                        pixels[idx + 0] = ToByte((bevelHi.B / 255.0) * ba);
                        pixels[idx + 1] = ToByte((bevelHi.G / 255.0) * ba);
                        pixels[idx + 2] = ToByte((bevelHi.R / 255.0) * ba);
                        pixels[idx + 3] = ToByte(ba);
                    }
                }
            }
        }
        return CreateBitmap(size, size, pixels);
    }

    /// <summary>
    /// Pre-bakes the complete 3-layer LED glow (10px wide bloom + 4px tight halo + 3px hot-center dome) into a single
    /// 48x48 sprite covering radius 13px around center (drawn at 26x26 logical px).
    /// </summary>
    private static WriteableBitmap BuildLedGlowSprite(int size, Color tone)
    {
        var pixels = new byte[size * size * 4];
        var half = (size - 1) * 0.5;
        const double maxLogicalR = 13.0; // core 3px + 10px wide glow
        var pxPerUnit = half / maxLogicalR;

        var tr = tone.R / 255.0;
        var tg = tone.G / 255.0;
        var tb = tone.B / 255.0;

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var lx = (x - half) / pxPerUnit;
                var ly = (y - half) / pxPerUnit;
                var d = Math.Sqrt(lx * lx + ly * ly);
                if (d >= maxLogicalR)
                {
                    continue;
                }

                // Wide bloom (radius 13px, 0.32 -> 0)
                var wideA = 0.32 * (1.0 - d / 13.0);
                // Tight halo (radius 7px, 0.85 -> 0)
                var tightA = d < 7.0 ? 0.85 * (1.0 - d / 7.0) : 0.0;
                var glowA = 1.0 - (1.0 - wideA) * (1.0 - tightA);
                double r = tr, g = tg, b = tb, a = glowA;

                // Hot-center LED dome (radius 3px, white center at (-0.48, -0.72) -> tone at 58%)
                if (d < 3.4)
                {
                    var domeClip = ServerRackMath.Clamp((3.15 - d) * pxPerUnit);
                    if (domeClip > 0.001)
                    {
                        var cx = lx + 0.48;
                        var cy = ly + 0.72;
                        var ct = ServerRackMath.Clamp(Math.Sqrt(cx * cx + cy * cy) / (3.0 * 0.58));
                        var dr = Lerp(1.0, tr, ct);
                        var dg = Lerp(1.0, tg, ct);
                        var db = Lerp(1.0, tb, ct);
                        var outA = domeClip + a * (1.0 - domeClip);
                        if (outA > 1e-4)
                        {
                            r = (dr * domeClip + r * a * (1.0 - domeClip)) / outA;
                            g = (dg * domeClip + g * a * (1.0 - domeClip)) / outA;
                            b = (db * domeClip + b * a * (1.0 - domeClip)) / outA;
                            a = outA;
                        }
                    }
                }

                var idx = (y * size + x) * 4;
                pixels[idx + 0] = ToByte(b * a);
                pixels[idx + 1] = ToByte(g * a);
                pixels[idx + 2] = ToByte(r * a);
                pixels[idx + 3] = ToByte(a);
            }
        }
        return CreateBitmap(size, size, pixels);
    }

    private static WriteableBitmap BuildPowerButtonCap(int size, ServerRackPalette p)
    {
        // Covers radius (r + 2.5px) around center; button cap radius = 0.80 of half-size
        var pixels = new byte[size * size * 4];
        var half = (size - 1) * 0.5;
        var capR = half * 0.80;
        var bezelOuter = capR + half * 0.14;

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var dx = x - half;
                var dy = y - half;
                var d = Math.Sqrt(dx * dx + dy * dy);
                var idx = (y * size + x) * 4;

                if (d <= capR + 0.5)
                {
                    var alpha = ServerRackMath.Clamp(capR + 0.5 - d);
                    var gx = (dx / capR + 1.0) * 0.5 - 0.42;
                    var gy = (dy / capR + 1.0) * 0.5 - 0.34;
                    var gt = ServerRackMath.Clamp(Math.Sqrt(gx * gx + gy * gy) / 0.70);
                    double cr, cg, cb;
                    if (gt <= 0.55)
                    {
                        var t = gt / 0.55;
                        cr = Lerp(p.ScrewHi.R, p.Screw.R, t) / 255.0;
                        cg = Lerp(p.ScrewHi.G, p.Screw.G, t) / 255.0;
                        cb = Lerp(p.ScrewHi.B, p.Screw.B, t) / 255.0;
                    }
                    else
                    {
                        var t = (gt - 0.55) / 0.45;
                        cr = Lerp(p.Screw.R, p.ScrewLo.R, t) / 255.0;
                        cg = Lerp(p.Screw.G, p.ScrewLo.G, t) / 255.0;
                        cb = Lerp(p.Screw.B, p.ScrewLo.B, t) / 255.0;
                    }
                    // Blend bezel at outer rim
                    if (d > capR - 0.5)
                    {
                        var bz = ServerRackMath.Clamp(d - (capR - 0.5));
                        cr = Lerp(cr, p.Bezel.R / 255.0, bz);
                        cg = Lerp(cg, p.Bezel.G / 255.0, bz);
                        cb = Lerp(cb, p.Bezel.B / 255.0, bz);
                    }
                    pixels[idx + 0] = ToByte(cb * alpha);
                    pixels[idx + 1] = ToByte(cg * alpha);
                    pixels[idx + 2] = ToByte(cr * alpha);
                    pixels[idx + 3] = ToByte(alpha);
                }
                else if (d <= bezelOuter + 0.5)
                {
                    var a = ServerRackMath.Clamp(bezelOuter + 0.5 - d);
                    pixels[idx + 0] = ToByte((p.Bezel.B / 255.0) * a);
                    pixels[idx + 1] = ToByte((p.Bezel.G / 255.0) * a);
                    pixels[idx + 2] = ToByte((p.Bezel.R / 255.0) * a);
                    pixels[idx + 3] = ToByte(a);
                }
                else
                {
                    var dy2 = y - (half + 1.5);
                    var d2 = Math.Sqrt(dx * dx + dy2 * dy2);
                    if (d2 <= bezelOuter + 0.5)
                    {
                        var a = ServerRackMath.Clamp(bezelOuter + 0.5 - d2) * (p.BevelHi.A / 255.0);
                        pixels[idx + 0] = ToByte((p.BevelHi.B / 255.0) * a);
                        pixels[idx + 1] = ToByte((p.BevelHi.G / 255.0) * a);
                        pixels[idx + 2] = ToByte((p.BevelHi.R / 255.0) * a);
                        pixels[idx + 3] = ToByte(a);
                    }
                }
            }
        }
        return CreateBitmap(size, size, pixels);
    }

    private static WriteableBitmap BuildPowerRingGlow(int size, Color ledOk)
    {
        var pixels = new byte[size * size * 4];
        var half = (size - 1) * 0.5;
        var ringR = half * 0.68;
        var tr = ledOk.R / 255.0;
        var tg = ledOk.G / 255.0;
        var tb = ledOk.B / 255.0;

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var dx = x - half;
                var dy = y - half;
                var d = Math.Sqrt(dx * dx + dy * dy);
                var delta = Math.Abs(d - ringR);
                if (delta > half * 0.32)
                {
                    continue;
                }

                var crisp = ServerRackMath.Clamp((1.8 - delta) / 0.9);
                var halo = Math.Max(0.0, 1.0 - delta / (half * 0.30)) * 0.42;
                var a = Math.Max(crisp, halo);
                var idx = (y * size + x) * 4;
                pixels[idx + 0] = ToByte(tb * a);
                pixels[idx + 1] = ToByte(tg * a);
                pixels[idx + 2] = ToByte(tr * a);
                pixels[idx + 3] = ToByte(a);
            }
        }
        return CreateBitmap(size, size, pixels);
    }

    private static WriteableBitmap BuildSoftShadowTop(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            var v = y / (double)(height - 1);
            for (var x = 0; x < width; x++)
            {
                var u = (x / (double)(width - 1) - 0.5) * 2.0; // -1..1
                var d = Math.Sqrt(u * u + (v / 0.60) * (v / 0.60));
                var a = Math.Max(0.0, 1.0 - d);
                a *= a; // smooth Gaussian-like falloff
                var idx = (y * width + x) * 4;
                pixels[idx + 0] = 0;
                pixels[idx + 1] = 0;
                pixels[idx + 2] = 0;
                pixels[idx + 3] = ToByte(a);
            }
        }
        return CreateBitmap(width, height, pixels);
    }

    private static WriteableBitmap BuildFanRotor(int size, bool blur)
    {
        var c40 = Oklch.ToColor(0.40, 0, 0);
        var c27 = Oklch.ToColor(0.27, 0, 0);
        var c12 = Oklch.ToColor(0.12, 0, 0);
        var hubHi = Oklch.ToColor(0.32, 0, 0);
        var hubLo = Oklch.ToColor(0.14, 0, 0);

        var pixels = new byte[size * size * 4];
        var half = (size - 1) * 0.5;
        var radius = size * 0.5 - 1.5;

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var dx = (x - half) / radius;
                var dy = (y - half) / radius;
                var r = Math.Sqrt(dx * dx + dy * dy);
                var edgeAlpha = ServerRackMath.Clamp((1.0 - r) * radius * (blur ? 0.5 : 1.0));
                var idx = (y * size + x) * 4;
                if (edgeAlpha <= 0.004)
                {
                    continue;
                }

                double cr, cg, cb;
                if (r < 0.32)
                {
                    var hr = r / 0.32;
                    var t = hr <= 0.40 ? 0.0 : ServerRackMath.Clamp((hr - 0.40) / 0.32);
                    cr = Lerp(hubHi.R, hubLo.R, t) / 255.0;
                    cg = Lerp(hubHi.G, hubLo.G, t) / 255.0;
                    cb = Lerp(hubHi.B, hubLo.B, t) / 255.0;
                }
                else
                {
                    var deg = (Math.Atan2(dy, dx) * 180.0 / Math.PI + 360.0) % 72.0;
                    Color blade;
                    if (deg < 20.0)
                    {
                        var t = deg / 20.0;
                        blade = Color.FromRgb(ToByte(Lerp(c40.R, c27.R, t) / 255.0), ToByte(Lerp(c40.G, c27.G, t) / 255.0), ToByte(Lerp(c40.B, c27.B, t) / 255.0));
                    }
                    else if (deg < 34.0)
                    {
                        var t = (deg - 20.0) / 14.0;
                        blade = Color.FromRgb(ToByte(Lerp(c27.R, c12.R, t) / 255.0), ToByte(Lerp(c27.G, c12.G, t) / 255.0), ToByte(Lerp(c27.B, c12.B, t) / 255.0));
                    }
                    else if (deg < 64.0)
                    {
                        blade = c12;
                    }
                    else
                    {
                        var t = (deg - 64.0) / 8.0;
                        blade = Color.FromRgb(ToByte(Lerp(c12.R, c40.R, t) / 255.0), ToByte(Lerp(c12.G, c40.G, t) / 255.0), ToByte(Lerp(c12.B, c40.B, t) / 255.0));
                    }
                    cr = blade.R / 255.0;
                    cg = blade.G / 255.0;
                    cb = blade.B / 255.0;
                }

                pixels[idx + 0] = ToByte(cb * edgeAlpha);
                pixels[idx + 1] = ToByte(cg * edgeAlpha);
                pixels[idx + 2] = ToByte(cr * edgeAlpha);
                pixels[idx + 3] = ToByte(edgeAlpha);
            }
        }

        if (blur)
        {
            pixels = BoxBlur3x3(pixels, size, size);
        }
        return CreateBitmap(size, size, pixels);
    }

    private static byte[] BoxBlur3x3(byte[] src, int width, int height)
    {
        var dst = new byte[src.Length];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                int b = 0, g = 0, r = 0, a = 0, count = 0;
                for (var oy = -1; oy <= 1; oy++)
                {
                    var yy = y + oy;
                    if (yy < 0 || yy >= height)
                    {
                        continue;
                    }
                    for (var ox = -1; ox <= 1; ox++)
                    {
                        var xx = x + ox;
                        if (xx < 0 || xx >= width)
                        {
                            continue;
                        }
                        var si = (yy * width + xx) * 4;
                        b += src[si + 0];
                        g += src[si + 1];
                        r += src[si + 2];
                        a += src[si + 3];
                        count++;
                    }
                }
                var di = (y * width + x) * 4;
                dst[di + 0] = (byte)(b / count);
                dst[di + 1] = (byte)(g / count);
                dst[di + 2] = (byte)(r / count);
                dst[di + 3] = (byte)(a / count);
            }
        }
        return dst;
    }

    private static WriteableBitmap CreateBitmap(int width, int height, byte[] bgraPixels)
    {
        var bitmap = new WriteableBitmap(
            new PixelSize(width, height),
            new Vector(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Premul);
        using var fb = bitmap.Lock();
        var rowBytes = width * 4;
        if (fb.RowBytes == rowBytes)
        {
            Marshal.Copy(bgraPixels, 0, fb.Address, bgraPixels.Length);
        }
        else
        {
            for (var y = 0; y < height; y++)
            {
                Marshal.Copy(bgraPixels, y * rowBytes, fb.Address + y * fb.RowBytes, rowBytes);
            }
        }
        return bitmap;
    }
}

internal readonly record struct ServerRackPalette(
    Color FrameHi,
    Color Frame,
    Color FrameLo,
    Color Cavity,
    Color MetalHi,
    Color Metal,
    Color MetalLo,
    Color Top,
    Color Bottom,
    Color EnvHi,
    Color EnvLo,
    Color BevelHi,
    Color BevelLo,
    Color BevelSide,
    Color CreaseHi,
    Color CreaseLo,
    Color Ink,
    Color InkSoft,
    Color Emboss,
    double EmbossOffsetY,
    Color Hole,
    Color SlotEdge,
    Color Spec,
    Color SpecSoft,
    Color ScrewHi,
    Color Screw,
    Color ScrewLo,
    Color Slot,
    Color Bezel,
    Color Drop,
    Color Veil,
    Color Floor,
    Color Accent,
    Color Success,
    Color Warning,
    Color FocusRing,
    Color Surface)
{
    public Color LedOk => Oklch.MixOklab(Success, Colors.White, 0.30);
    public Color LedWarn => Oklch.MixOklab(Warning, Colors.White, 0.18);
    public Color LedAct => Oklch.MixOklab(Accent, Colors.White, 0.28);
    public Color Spark => Oklch.MixOklab(Accent, Colors.White, 0.22);
    public Color SparkWarn => Oklch.MixOklab(Warning, Colors.White, 0.20);
    public Color LcdOk => Oklch.MixOklab(Accent, Colors.White, 0.48);
    public Color LcdBoot => Oklch.ToColor(0.93, 0, 0);
    public Color GlintTint => Oklch.MixOklab(Oklch.ToColor(1.0, 0, 0, 0.85), LedOk, 0.25);
}
