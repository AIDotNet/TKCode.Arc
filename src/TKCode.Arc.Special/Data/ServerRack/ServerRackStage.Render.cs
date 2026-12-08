using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

internal sealed partial class ServerRackStage
{
    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        // Transparent hit surface across entire stage
        context.FillRectangle(Brushes.Transparent, bounds);

        if (_ordered.Count == 0 || _rackWidth <= 0)
        {
            return;
        }

        var textures = ServerRackTextures.Get(_palette);
        var reduced = !ArcMotion.IsFull(this);
        var restartSec = Math.Max(0.8, _owner.RestartDuration.TotalSeconds);

        var rackTop = StagePadTop;
        var rackHeight = RackTopPad + _wellHeight + PlinthMarginTop + PlinthHeight;
        var rackRect = new Rect(_rackLeft, rackTop, _rackWidth, rackHeight);

        // Whole-rack transform: camera pan + vertical impact bump + bottom-pivoted sway
        var pivotX = rackRect.X + rackRect.Width * 0.5;
        var pivotY = rackRect.Bottom;
        var rackMatrix = Matrix.Identity;
        if (Math.Abs(_sway) > 1e-4)
        {
            rackMatrix *= Matrix.CreateTranslation(-pivotX, -pivotY)
                * Matrix.CreateRotation(_sway * Math.PI / 180.0)
                * Matrix.CreateTranslation(pivotX, pivotY);
        }
        var camY = _cam + _bump;
        if (Math.Abs(camY) > 1e-3)
        {
            rackMatrix *= Matrix.CreateTranslation(0, camY);
        }

        using (context.PushTransform(rackMatrix))
        {
            DrawFloorShadow(context, rackRect);
            DrawChassisFrame(context, rackRect, textures);
            DrawPlinthAndFeet(context, rackRect);
            DrawWellAndMountHoles(context);

            // Compute max extension for veil dimming and classify z-order passes
            var maxExtend = 0.0;
            for (var i = 0; i < _ordered.Count; i++)
            {
                maxExtend = Math.Max(maxExtend, ServerRackMath.Clamp(_ordered[i].S));
            }

            // Pass 1: resting units (z-index 1)
            for (var i = 0; i < _ordered.Count; i++)
            {
                var st = _ordered[i];
                if (GetUnitZLayer(st) == 1)
                {
                    DrawUnit(context, st, textures, reduced, restartSec);
                }
            }

            // Dimming veil over resting units when any drawer is pulled out (z-index 2)
            if (maxExtend > 0.004)
            {
                var wellRect = new Rect(_wellLeft, _wellTop, _wellWidth, _wellHeight);
                context.DrawRectangle(
                    new SolidColorBrush(Oklch.WithAlpha(_palette.Veil, (_palette.Veil.A / 255.0) * maxExtend)),
                    null,
                    wellRect,
                    2.0, 2.0);
            }

            // Pass 2: hovered/lifted units (z-index 2)
            for (var i = 0; i < _ordered.Count; i++)
            {
                var st = _ordered[i];
                if (GetUnitZLayer(st) == 2)
                {
                    DrawUnit(context, st, textures, reduced, restartSec);
                }
            }

            // Pass 3: extended / open drawer (z-index 3, on top of veil and all other units)
            for (var i = 0; i < _ordered.Count; i++)
            {
                var st = _ordered[i];
                if (GetUnitZLayer(st) == 3)
                {
                    DrawUnit(context, st, textures, reduced, restartSec);
                }
            }
        }
    }

    private int GetUnitZLayer(ServerRackUnitState st)
    {
        if (st.S > 0.0005 || st.Target >= 0.5)
        {
            return 3;
        }
        var u = ServerRackMath.Clamp(st.S, 0.0, 1.4);
        var dy = st.S * _lidDepth + 2.2 * st.Hover * (1.0 - 0.6 * u) + 2.0 * st.Pop;
        return dy > 0.05 ? 2 : 1;
    }

    private void DrawFloorShadow(DrawingContext context, Rect rackRect)
    {
        var shadowRect = new Rect(
            rackRect.X + rackRect.Width * 0.06,
            rackRect.Bottom,
            rackRect.Width * 0.88,
            18.0);
        var brush = new RadialGradientBrush
        {
            Center = new RelativePoint(0.5, 0.0, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0.5, 0.0, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(0.50, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(0.55, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(_palette.Floor, 0.0),
                new GradientStop(Color.FromArgb(0, 0, 0, 0), 1.0)
            ]
        };
        context.FillRectangle(brush, shadowRect);
    }

    private void DrawChassisFrame(DrawingContext context, Rect rackRect, ServerRackTextureSet textures)
    {
        var radii = new CornerRadius(12, 12, 5, 5);
        var rounded = new RoundedRect(rackRect, radii);

        // Vertical powder-coat base gradient
        var baseGrad = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(_palette.FrameHi, 0.0),
                new GradientStop(_palette.Frame, 0.10),
                new GradientStop(_palette.FrameLo, 1.0)
            ]
        };
        context.DrawRectangle(baseGrad, null, rounded);

        // Clipped powder-coat texture tile + edge specular sheen + inset bevel
        using (context.PushClip(rounded))
        {
            // Tile 160x160 powder grain
            var tile = textures.PowderGrain;
            var srcRect = new Rect(0, 0, tile.PixelSize.Width, tile.PixelSize.Height);
            for (var ty = rackRect.Y; ty < rackRect.Bottom; ty += 160.0)
            {
                for (var tx = rackRect.X; tx < rackRect.Right; tx += 160.0)
                {
                    context.DrawImage(tile, srcRect, new Rect(tx, ty, 160.0, 160.0));
                }
            }

            // Edge vertical sheen
            var sideGrad = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops =
                [
                    new GradientStop(Oklch.ToColor(1.0, 0, 0, 0.06), 0.0),
                    new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.025),
                    new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.975),
                    new GradientStop(Oklch.ToColor(1.0, 0, 0, 0.04), 1.0)
                ]
            };
            context.FillRectangle(sideGrad, rackRect);

            // Top inset highlight line
            context.FillRectangle(new SolidColorBrush(Oklch.ToColor(1.0, 0, 0, 0.12)), new Rect(rackRect.X, rackRect.Y, rackRect.Width, 1.0));
        }

        // Outer inset border (1px dark)
        context.DrawRectangle(null, new Pen(new SolidColorBrush(Oklch.ToColor(0, 0, 0, 0.45)), 1.0), rounded);

        // Top chassis vent dot strip (left 24%..76%, y = +6, 6px pitch, 1px radius)
        var ventLeft = rackRect.X + rackRect.Width * 0.24;
        var ventRight = rackRect.X + rackRect.Width * 0.76;
        var ventCy = rackRect.Y + 6.0;
        var dotBrush = new SolidColorBrush(Oklch.ToColor(0, 0, 0, 0.75));
        for (var dx = ventLeft + 1.5; dx <= ventRight - 1.5; dx += 6.0)
        {
            context.DrawEllipse(dotBrush, null, new Point(dx, ventCy), 1.15, 1.15);
        }
    }

    private void DrawPlinthAndFeet(DrawingContext context, Rect rackRect)
    {
        // Rubber feet sticking 5px below plinth
        var footBrush = new SolidColorBrush(Oklch.ToColor(0.14, 0, 0));
        var footRadii = new CornerRadius(0, 0, 3, 3);
        context.DrawRectangle(footBrush, null, new RoundedRect(new Rect(rackRect.X + 18.0, rackRect.Bottom - 1.0, 26.0, 6.0), footRadii));
        context.DrawRectangle(footBrush, null, new RoundedRect(new Rect(rackRect.Right - 18.0 - 26.0, rackRect.Bottom - 1.0, 26.0, 6.0), footRadii));

        // Plinth bar
        var plinthRect = new Rect(rackRect.X, rackRect.Bottom - PlinthHeight, rackRect.Width, PlinthHeight);
        var plinthRadii = new CornerRadius(0, 0, 5, 5);
        var plinthRounded = new RoundedRect(plinthRect, plinthRadii);
        context.DrawRectangle(new SolidColorBrush(_palette.FrameLo), null, plinthRounded);

        using (context.PushClip(plinthRounded))
        {
            var topShadow = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                [
                    new GradientStop(Oklch.ToColor(0, 0, 0, 0.35), 0.0),
                    new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.35)
                ]
            };
            context.FillRectangle(topShadow, plinthRect);
            context.FillRectangle(new SolidColorBrush(Oklch.ToColor(1.0, 0, 0, 0.06)), new Rect(plinthRect.X, plinthRect.Y, plinthRect.Width, 1.0));
        }
    }

    private void DrawWellAndMountHoles(DrawingContext context)
    {
        var wellRect = new Rect(_wellLeft, _wellTop, _wellWidth, _wellHeight);
        var wellRounded = new RoundedRect(wellRect, 2.0);
        context.DrawRectangle(new SolidColorBrush(_palette.Cavity), new Pen(new SolidColorBrush(Oklch.ToColor(0, 0, 0, 0.55)), 1.0), wellRounded);

        // Top inset shadow inside cavity
        using (context.PushClip(wellRounded))
        {
            var insetTop = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                [
                    new GradientStop(Oklch.ToColor(0, 0, 0, 0.60), 0.0),
                    new GradientStop(Color.FromArgb(0, 0, 0, 0), 1.0)
                ]
            };
            context.FillRectangle(insetTop, new Rect(wellRect.X, wellRect.Y, wellRect.Width, 6.0));
        }

        // Standard EIA 1/3-U cage-nut mounting holes along left & right frame posts
        var step = _uHeight / 3.0;
        var leftX = _wellLeft - _frameWidth * 0.5 - 2.0;
        var rightX = _wellLeft + _wellWidth + _frameWidth * 0.5 - 2.0;
        var holeBrush = new SolidColorBrush(Oklch.ToColor(0, 0, 0, 0.85));
        var rimBrush = new SolidColorBrush(Oklch.ToColor(1.0, 0, 0, 0.10));

        for (var y = 0.0; y + step <= _wellHeight + 0.5; y += step)
        {
            var holeY = _wellTop + y + (step - 3.5);
            context.FillRectangle(holeBrush, new Rect(leftX, holeY, 4.0, 3.0));
            context.FillRectangle(rimBrush, new Rect(leftX, holeY + 3.0, 4.0, 0.5));
            context.FillRectangle(holeBrush, new Rect(rightX, holeY, 4.0, 3.0));
            context.FillRectangle(rimBrush, new Rect(rightX, holeY + 3.0, 4.0, 0.5));
        }
    }

    private void DrawUnit(DrawingContext context, ServerRackUnitState st, ServerRackTextureSet textures, bool reduced, double restartSec)
    {
        var d = st.S;
        var u = ServerRackMath.Clamp(d, 0.0, 1.4);
        var dy = d * _lidDepth + 2.2 * st.Hover * (1.0 - 0.6 * u) + 2.0 * st.Pop;
        var scale = 1.0 + 0.026 * u + 0.005 * st.Hover - 0.008 * st.Press + 0.014 * st.Pop;
        var unitAlpha = st.Fade < 1.0 ? 0.3 + 0.7 * st.Fade : 1.0;

        using var opacityPush = unitAlpha < 0.999 ? context.PushOpacity(unitAlpha) : default;

        // 1. Slot: telescopic rails + sliding lid + telemetry glass display (behind drawer faceplate)
        var slotVisible = d > 0.0005 || dy > 0.25;
        if (slotVisible)
        {
            DrawSlotAndLid(context, st, textures, dy, u, reduced, restartSec);
        }

        // 2. Drawer faceplate (translated & scaled around its own center)
        var restFace = new Rect(_wellLeft, _wellTop + st.Top, _wellWidth, Math.Max(0, st.Height - 1.0));
        var cx = restFace.X + restFace.Width * 0.5;
        var cy = restFace.Y + restFace.Height * 0.5;
        var drawerMatrix = Matrix.CreateTranslation(-cx, -cy)
            * Matrix.CreateScale(scale, scale)
            * Matrix.CreateTranslation(cx, cy + dy);

        using (context.PushTransform(drawerMatrix))
        {
            // Drop shadow cast beneath extended drawer
            if (u > 0.005)
            {
                var dropRect = new Rect(
                    restFace.X + restFace.Width * 0.03,
                    restFace.Bottom - 5.0 + 5.0 * u,
                    restFace.Width * 0.94,
                    24.0 * (0.45 + u));
                var dropBrush = new RadialGradientBrush
                {
                    Center = new RelativePoint(0.5, 0.0, RelativeUnit.Relative),
                    GradientOrigin = new RelativePoint(0.5, 0.0, RelativeUnit.Relative),
                    RadiusX = new RelativeScalar(0.50, RelativeUnit.Relative),
                    RadiusY = new RelativeScalar(0.60, RelativeUnit.Relative),
                    GradientStops =
                    [
                        new GradientStop(Oklch.WithAlpha(_palette.Drop, (_palette.Drop.A / 255.0) * ServerRackMath.Clamp(u)), 0.0),
                        new GradientStop(Color.FromArgb(0, 0, 0, 0), 1.0)
                    ]
                };
                context.FillRectangle(dropBrush, dropRect);
            }

            DrawFaceplate(context, st, restFace, textures, u, reduced, restartSec);
        }

        // 3. Keyboard focus ring (drawn outside clip, only when :focus-visible)
        if (_focusedVisible && _focusedTarget is not null && string.Equals(_focusedTarget.UnitId, st.Id, StringComparison.Ordinal))
        {
            if (_focusedTarget.Kind == ServerRackTargetKind.Unit)
            {
                using (context.PushTransform(drawerMatrix))
                {
                    var ringRect = restFace.Inflate(2.0);
                    context.DrawRectangle(null, new Pen(new SolidColorBrush(_palette.FocusRing), 2.0), new RoundedRect(ringRect, 5.0));
                }
            }
            else if (_focusedTarget.Kind == ServerRackTargetKind.PowerButton)
            {
                using (context.PushTransform(drawerMatrix))
                {
                    var pw = st.Size == 2 ? 20.0 : 16.0;
                    var px = restFace.X + _earWidth + _colGap + pw * 0.5;
                    var py = restFace.Y + restFace.Height * 0.5;
                    context.DrawEllipse(null, new Pen(new SolidColorBrush(_palette.FocusRing), 2.0), new Point(px, py), pw * 0.5 + 3.0, pw * 0.5 + 3.0);
                }
            }
        }
    }

    private void DrawFaceplate(
        DrawingContext context,
        ServerRackUnitState st,
        Rect face,
        ServerRackTextureSet textures,
        double u,
        bool reduced,
        double restartSec)
    {
        var faceRounded = new RoundedRect(face, 3.0);
        var srcBrushed = new Rect(0, 0, textures.BrushedMetal.PixelSize.Width, textures.BrushedMetal.PixelSize.Height);

        using (context.PushClip(faceRounded))
        {
            // Brushed aluminum base
            context.DrawImage(textures.BrushedMetal, srcBrushed, face);

            // Moving vertical specular sheen
            var rowFrac = _wellHeight > 0 ? (st.Top + st.Height * 0.5) / _wellHeight : 0.5;
            var sheenW = 0.46 * face.Width;
            var sheenX = _light * face.Width * 1.25 - 0.125 * face.Width - sheenW * 0.5
                + (rowFrac - 0.5) * face.Width * 0.09
                + u * face.Width * 0.06;
            var sheenOpacity = ServerRackMath.Clamp(0.5 + (1.0 - rowFrac) * 0.22 + 0.3 * u + 0.25 * st.Hover + 0.5 * st.Pop);
            if (sheenOpacity > 0.01)
            {
                var sheenGrad = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                    GradientStops =
                    [
                        new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.0),
                        new GradientStop(Oklch.WithAlpha(_palette.SpecSoft, (_palette.SpecSoft.A / 255.0) * sheenOpacity), 0.30),
                        new GradientStop(Oklch.WithAlpha(_palette.Spec, (_palette.Spec.A / 255.0) * sheenOpacity), 0.50),
                        new GradientStop(Oklch.WithAlpha(_palette.SpecSoft, (_palette.SpecSoft.A / 255.0) * sheenOpacity), 0.70),
                        new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0)
                    ]
                };
                context.FillRectangle(sheenGrad, new Rect(face.X + sheenX, face.Y, sheenW, face.Height));
            }

            // Left & right rack ears (with crease grooves, thumbscrews and 2U handles)
            DrawRackEar(context, st, new Rect(face.X, face.Y, _earWidth, face.Height), isEnd: false, textures);
            DrawRackEar(context, st, new Rect(face.Right - _earWidth, face.Y, _earWidth, face.Height), isEnd: true, textures);

            // Compute restart phase & lamp test helper
            var phase = st.GetRestartPhase(restartSec);
            var bootElapsed = phase == ServerRackRestartPhase.Boot ? st.RestartElapsed - 0.30 * restartSec : -1.0;
            double Lamp(double idx) => bootElapsed >= 0.0 && !reduced
                ? ServerRackMath.SinPulse((bootElapsed - 0.035 * idx) / 0.20)
                : 0.0;

            var cpuNow = ServerRackMath.Clamp(ServerRackMath.SampleHead(st.Cpu, st.Phase));

            // Layout inner faceplate columns:
            // [ear] [gap] [controls: power + health LED + act LED] [gap] [label] [gap] [middle: vent/grille/ports/drives] [gap] [readout] [gap] [ear]
            var compact480 = _containerWidth <= 480.0;
            var compact380 = _containerWidth <= 380.0;
            var pw = st.Size == 2 ? 20.0 : 16.0;
            var ctrlGap = compact380 ? 4.0 : 5.0;

            var x = face.X + _earWidth + _colGap;
            // Power button + glowing ring
            var powerCx = x + pw * 0.5;
            var powerCy = face.Y + face.Height * 0.5;
            var ringOpacity = ServerRackMath.Clamp(Math.Max(Math.Max(0.85 * st.Power, st.Ring), Lamp(0)));
            DrawPowerButton(context, st, powerCx, powerCy, pw, ringOpacity);
            x += pw + 3.0 + ctrlGap;

            // Health LED + recovery bloom + green wave scale
            var (healthTone, healthOpacity) = ComputeHealthLed(st, phase, reduced);
            var healthFinal = ServerRackMath.Clamp(Math.Max(healthOpacity, Lamp(1)));
            var waveBoost = 0.0;
            if (_waveActive && !reduced)
            {
                var dist = Math.Abs(st.Index - _waveOrigin);
                waveBoost = ServerRackMath.SinPulse((_waveTime - 0.07 * dist) / 0.45) * (dist == 0 ? 1.0 : 0.7);
            }
            DrawLed(context, x + 3.0, powerCy, healthTone, healthFinal, 1.0 + 0.9 * waveBoost, st.BloomElapsed);
            x += 6.0 + ctrlGap;

            // Activity LED
            var actBase = reduced
                ? (phase == ServerRackRestartPhase.Off ? 0.0 : (0.3 + 0.6 * cpuNow) * st.Power)
                : st.Act * st.Power;
            var actOpacity = ServerRackMath.Clamp(Math.Max(actBase, Lamp(2)));
            DrawLed(context, x + 3.0, powerCy, _palette.LedAct, actOpacity, 1.0, -1.0);
            x += 6.0 + _colGap;

            // Right-aligned recessed LCD readout
            var readoutMinW = compact480 ? 34.0 : (st.Size == 2 ? 46.0 : 40.0);
            var readoutPadX = compact480 ? 4.0 : 6.0;
            var (readoutText, readoutColor) = ComputeReadout(st, phase, cpuNow);
            var readoutTextLayout = string.IsNullOrEmpty(readoutText)
                ? null
                : GetTextLayout(readoutText, _typeXS, FontWeight.Medium, readoutColor, tabular: true);
            var readoutW = Math.Max(readoutMinW, (readoutTextLayout?.WidthIncludingTrailingWhitespace ?? 0) + 2.0 * readoutPadX);
            var readoutH = ServerRackMath.Clamp(face.Height * 0.55, 16.0, 22.0);
            var readoutX = face.Right - _earWidth - _colGap - readoutW;
            var readoutRect = new Rect(readoutX, face.Y + (face.Height - readoutH) * 0.5, readoutW, readoutH);
            DrawReadout(context, readoutRect, readoutTextLayout, readoutColor, ServerRackMath.Clamp(0.2 + 0.8 * st.Power));

            // Label (Name + optional Role)
            var showRole = !string.IsNullOrWhiteSpace(st.Unit.Role) && (st.Size == 2 || !compact480);
            var nameFontSize = st.Size == 2 ? _typeSM : _typeXS;
            var nameFull = GetTextLayout(st.Unit.Name, nameFontSize, FontWeight.Medium, _palette.Ink);
            var roleFull = showRole ? GetTextLayout(st.Unit.Role!, _typeXS, FontWeight.Normal, _palette.InkSoft) : null;

            var rightBound = readoutRect.X - _colGap;
            var availableForLabelAndMid = Math.Max(0, rightBound - x);
            var desiredLabelW = Math.Max(nameFull.WidthIncludingTrailingWhitespace, roleFull?.WidthIncludingTrailingWhitespace ?? 0);
            // Keep label readable while leaving room for hardware detail
            var maxLabelW = compact380 && st.Kind == ServerRackUnitKind.Server && st.Size == 1
                ? availableForLabelAndMid
                : Math.Min(desiredLabelW, Math.Max(56.0, availableForLabelAndMid * 0.42));
            var labelW = Math.Min(desiredLabelW, maxLabelW);

            DrawFaceLabel(context, st, x, face.Y, face.Height, labelW, nameFontSize, showRole);

            // Middle hardware graphic (vents / 2U fans + hex grille / 24 switch ports / 12 drive bays)
            var midX = x + labelW + _colGap;
            var midW = rightBound - midX;
            if (midW > 10.0)
            {
                if (st.Kind == ServerRackUnitKind.Switch)
                {
                    DrawSwitchPorts(context, st, new Rect(midX, face.Y + face.Height * 0.16, midW, face.Height * 0.68), reduced, Lamp);
                }
                else if (st.Kind == ServerRackUnitKind.Storage)
                {
                    DrawStorageDrives(context, st, new Rect(midX, face.Y + face.Height * 0.10, midW, face.Height * 0.80), reduced, Lamp);
                }
                else if (st.Size == 2)
                {
                    DrawFanGrille(context, st, new Rect(midX, face.Y + face.Height * 0.12, midW, face.Height * 0.76), textures, reduced);
                }
                else if (!compact380)
                {
                    DrawVentSlots(context, new Rect(midX, face.Y + face.Height * 0.22, midW, face.Height * 0.56));
                }
            }

            // Inset faceplate bevels (top hi, bottom lo, left side, right lo)
            context.FillRectangle(new SolidColorBrush(_palette.BevelHi), new Rect(face.X, face.Y, face.Width, 1.0));
            context.FillRectangle(new SolidColorBrush(_palette.BevelLo), new Rect(face.X, face.Bottom - 1.0, face.Width, 1.0));
            context.FillRectangle(new SolidColorBrush(_palette.BevelSide), new Rect(face.X, face.Y, 1.0, face.Height));
            context.FillRectangle(new SolidColorBrush(_palette.BevelLo), new Rect(face.Right - 1.0, face.Y, 1.0, face.Height));

            // Recovery celebration light sweep glint (skewX(-18deg), -110% -> +280% over 1s)
            if (st.GlintElapsed >= 0.0 && st.GlintElapsed < 1.0)
            {
                var gp = ServerRackMath.CubicBezier(0.3, 0.6, 0.2, 1.0, st.GlintElapsed);
                double gAlpha;
                if (st.GlintElapsed < 0.22)
                {
                    gAlpha = st.GlintElapsed / 0.22;
                }
                else if (st.GlintElapsed < 0.72)
                {
                    gAlpha = 1.0 - 0.1 * ((st.GlintElapsed - 0.22) / 0.50);
                }
                else
                {
                    gAlpha = 0.9 * (1.0 - (st.GlintElapsed - 0.72) / 0.28);
                }

                var glintW = face.Width * 0.38;
                var tx = (-1.10 + 3.90 * gp) * glintW;
                var glintH = face.Height * 1.4;
                var skewRad = -18.0 * Math.PI / 180.0;
                var skewMatrix = new Matrix(1, 0, Math.Tan(skewRad), 1, face.X + tx, face.Y - face.Height * 0.2);

                using (context.PushTransform(skewMatrix))
                {
                    var tint = Oklch.WithAlpha(_palette.GlintTint, (_palette.GlintTint.A / 255.0) * ServerRackMath.Clamp(gAlpha));
                    var glintGrad = new LinearGradientBrush
                    {
                        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                        EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                        GradientStops =
                        [
                            new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.0),
                            new GradientStop(tint, 0.50),
                            new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0)
                        ]
                    };
                    context.FillRectangle(glintGrad, new Rect(0, 0, glintW, glintH));
                }
            }
        }
    }

    private void DrawRackEar(DrawingContext context, ServerRackUnitState st, Rect earRect, bool isEnd, ServerRackTextureSet textures)
    {
        var earShade = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(isEnd ? 1 : 0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(isEnd ? 0 : 1, 0, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(Oklch.ToColor(0, 0, 0, 0.05), 0.0),
                new GradientStop(Color.FromArgb(0, 0, 0, 0), 1.0)
            ]
        };
        context.FillRectangle(earShade, earRect);

        // Crease line separating ear from main faceplate
        if (!isEnd)
        {
            context.FillRectangle(new SolidColorBrush(_palette.CreaseLo), new Rect(earRect.Right - 1.0, earRect.Y, 1.0, earRect.Height));
            context.FillRectangle(new SolidColorBrush(_palette.CreaseHi), new Rect(earRect.Right - 2.0, earRect.Y, 1.0, earRect.Height));
        }
        else
        {
            context.FillRectangle(new SolidColorBrush(_palette.CreaseLo), new Rect(earRect.X, earRect.Y, 1.0, earRect.Height));
            context.FillRectangle(new SolidColorBrush(_palette.CreaseHi), new Rect(earRect.X + 1.0, earRect.Y, 1.0, earRect.Height));
        }

        var cx = earRect.X + earRect.Width * 0.5;
        if (st.Size == 2)
        {
            // Top screw, central pull handle, bottom screw (space-evenly)
            var handleH = earRect.Height * 0.36;
            var freeSpace = Math.Max(0, earRect.Height - 2.0 * _screwSize - handleH);
            var gap = freeSpace / 4.0;
            var topScrewCy = earRect.Y + gap + _screwSize * 0.5;
            var handleTop = earRect.Y + 2.0 * gap + _screwSize;
            var botScrewCy = handleTop + handleH + gap + _screwSize * 0.5;

            var sIdx0 = isEnd ? 2 : 0;
            var sIdx1 = isEnd ? 3 : 1;
            DrawThumbscrew(context, st, sIdx0, cx, topScrewCy, textures);
            DrawPullHandle(context, new Rect(cx - _handleWidth * 0.5, handleTop, _handleWidth, handleH));
            DrawThumbscrew(context, st, sIdx1, cx, botScrewCy, textures);
        }
        else
        {
            DrawThumbscrew(context, st, isEnd ? 1 : 0, cx, earRect.Y + earRect.Height * 0.5, textures);
        }
    }

    private void DrawThumbscrew(DrawingContext context, ServerRackUnitState st, int screwIndex, double cx, double cy, ServerRackTextureSet textures)
    {
        var r = _screwSize * 0.5;
        // Shadow & rim beneath screw
        context.DrawEllipse(new SolidColorBrush(Oklch.ToColor(0, 0, 0, 0.30)), null, new Point(cx, cy + 1.0), r + 0.5, r + 0.5);
        context.DrawEllipse(null, new Pen(new SolidColorBrush(Oklch.ToColor(0, 0, 0, 0.35)), 0.75), new Point(cx, cy), r + 0.25, r + 0.25);

        // Rotating knurled screw head
        var angleDeg = st.ScrewBase + 67.0 * screwIndex + st.Screw;
        var rot = Matrix.CreateTranslation(-cx, -cy) * Matrix.CreateRotation(angleDeg * Math.PI / 180.0) * Matrix.CreateTranslation(cx, cy);
        using (context.PushTransform(rot))
        {
            var src = new Rect(0, 0, textures.ScrewHead.PixelSize.Width, textures.ScrewHead.PixelSize.Height);
            context.DrawImage(textures.ScrewHead, src, new Rect(cx - r, cy - r, _screwSize, _screwSize));
        }

        // Fixed directional specular dome overlay (light stays fixed as screw spins)
        var domeHi = new RadialGradientBrush
        {
            Center = new RelativePoint(0.34, 0.28, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0.34, 0.28, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(0.46, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(0.46, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(Oklch.ToColor(1.0, 0, 0, 0.75), 0.0),
                new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0)
            ]
        };
        context.DrawEllipse(domeHi, null, new Point(cx, cy), r, r);

        var domeLo = new RadialGradientBrush
        {
            Center = new RelativePoint(0.68, 0.78, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0.68, 0.78, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(0.52, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(0.52, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(Oklch.ToColor(0, 0, 0, 0.28), 0.0),
                new GradientStop(Color.FromArgb(0, 0, 0, 0), 1.0)
            ]
        };
        context.DrawEllipse(domeLo, null, new Point(cx, cy), r, r);
    }

    private void DrawPullHandle(DrawingContext context, Rect rect)
    {
        // Drop shadow
        context.DrawRectangle(new SolidColorBrush(Oklch.ToColor(0, 0, 0, 0.30)), null, new RoundedRect(rect.Translate(new Vector(0.8, 1.0)), 3.0));
        var grad = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(_palette.ScrewLo, 0.0),
                new GradientStop(_palette.ScrewHi, 0.38),
                new GradientStop(_palette.Screw, 0.62),
                new GradientStop(_palette.ScrewLo, 1.0)
            ]
        };
        context.DrawRectangle(grad, null, new RoundedRect(rect, 3.0));
    }

    private void DrawPowerButton(DrawingContext context, ServerRackUnitState st, double cx, double cy, double pw, double ringOpacity)
    {
        var r = pw * 0.5;
        var scale = st.PowerScale;
        var mat = Math.Abs(scale - 1.0) > 0.002
            ? Matrix.CreateTranslation(-cx, -cy) * Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(cx, cy)
            : Matrix.Identity;

        using (context.PushTransform(mat))
        {
            // Glowing green ring around power button (inset -3.5px)
            if (ringOpacity > 0.01)
            {
                var rr = r + 3.5;
                var ledOk = _palette.LedOk;
                context.DrawEllipse(null, new Pen(new SolidColorBrush(Oklch.WithAlpha(ledOk, 0.25 * ringOpacity)), 5.0), new Point(cx, cy), rr, rr);
                context.DrawEllipse(null, new Pen(new SolidColorBrush(Oklch.WithAlpha(ledOk, ringOpacity)), 1.5), new Point(cx, cy), rr, rr);
            }

            // Outer bevel highlight + bezel ring
            context.DrawEllipse(null, new Pen(new SolidColorBrush(_palette.BevelHi), 1.5), new Point(cx, cy + 1.0), r + 1.0, r + 1.0);
            context.DrawEllipse(null, new Pen(new SolidColorBrush(_palette.Bezel), 1.5), new Point(cx, cy), r + 0.75, r + 0.75);

            // Metallic radial button cap
            var capGrad = new RadialGradientBrush
            {
                Center = new RelativePoint(0.42, 0.34, RelativeUnit.Relative),
                GradientOrigin = new RelativePoint(0.42, 0.34, RelativeUnit.Relative),
                RadiusX = new RelativeScalar(0.70, RelativeUnit.Relative),
                RadiusY = new RelativeScalar(0.70, RelativeUnit.Relative),
                GradientStops =
                [
                    new GradientStop(_palette.ScrewHi, 0.0),
                    new GradientStop(_palette.Screw, 0.55),
                    new GradientStop(_palette.ScrewLo, 1.0)
                ]
            };
            context.DrawEllipse(capGrad, null, new Point(cx, cy), r, r);

            // Lucide Power glyph (11px for 2U, 9px for 1U, strokeWidth 2.25)
            var iconSize = st.Size == 2 ? 11.0 : 9.0;
            var iconScale = iconSize / 24.0;
            var iconColor = st.PowerHovered ? _palette.Ink : _palette.InkSoft;
            var iconPen = new Pen(new SolidColorBrush(iconColor), 2.25 / iconScale, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            var iconMat = Matrix.CreateScale(iconScale, iconScale) * Matrix.CreateTranslation(cx - iconSize * 0.5, cy - iconSize * 0.5);
            using (context.PushTransform(iconMat))
            {
                context.DrawGeometry(null, iconPen, s_powerGlyph);
            }
        }
    }

    private (Color Tone, double Opacity) ComputeHealthLed(ServerRackUnitState st, ServerRackRestartPhase phase, bool reduced)
    {
        Color tone;
        double opacity;
        if (phase == ServerRackRestartPhase.Shutdown)
        {
            tone = st.RestartWasError ? _palette.LedWarn : _palette.LedOk;
            opacity = st.Power;
        }
        else if (phase == ServerRackRestartPhase.Off)
        {
            tone = _palette.LedOk;
            opacity = 0.0;
        }
        else if (phase == ServerRackRestartPhase.Boot)
        {
            tone = _palette.LedAct;
            opacity = reduced || Math.Sin(st.RestartElapsed * Math.PI * 6.4) > 0.0 ? 1.0 : 0.12;
        }
        else if (st.Status == ServerRackUnitStatus.Error)
        {
            tone = _palette.LedWarn;
            var pulse = 0.5 + 0.5 * Math.Cos(_simTime * Math.PI * 2.4);
            opacity = reduced ? 1.0 : 0.1 + 0.9 * pulse * pulse;
        }
        else
        {
            tone = _palette.LedOk;
            opacity = reduced ? 1.0 : 0.8 + 0.2 * (0.5 + 0.5 * Math.Sin(1.4 * _simTime + st.Index));
        }

        if (st.Jolt > 0.0 && !reduced)
        {
            opacity *= st.NextRandom() > 0.5 ? 1.0 : 0.15;
        }
        return (tone, opacity);
    }

    private void DrawLed(DrawingContext context, double cx, double cy, Color tone, double opacity, double scale, double bloomElapsed)
    {
        const double r = 3.0;
        // Dark LED socket with bottom bevel highlight
        context.DrawEllipse(null, new Pen(new SolidColorBrush(_palette.BevelHi), 0.6), new Point(cx, cy + 0.5), r, r);
        var socketBrush = new RadialGradientBrush
        {
            Center = new RelativePoint(0.40, 0.35, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0.40, 0.35, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(0.65, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(0.65, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(Oklch.ToColor(0.42, 0, 0), 0.0),
                new GradientStop(Oklch.ToColor(0.16, 0, 0), 1.0)
            ]
        };
        context.DrawEllipse(socketBrush, new Pen(new SolidColorBrush(Oklch.ToColor(0, 0, 0, 0.60)), 0.5), new Point(cx, cy), r, r);

        // Lit LED core + dual radial glow
        if (opacity > 0.01)
        {
            var litR = r * scale;
            // Wide soft bloom (12px)
            var wideGlow = new RadialGradientBrush
            {
                Center = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                GradientOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                RadiusX = new RelativeScalar(0.5, RelativeUnit.Relative),
                RadiusY = new RelativeScalar(0.5, RelativeUnit.Relative),
                GradientStops =
                [
                    new GradientStop(Oklch.WithAlpha(tone, 0.32 * opacity), 0.0),
                    new GradientStop(Oklch.WithAlpha(tone, 0.0), 1.0)
                ]
            };
            context.DrawEllipse(wideGlow, null, new Point(cx, cy), litR + 10.0, litR + 10.0);

            // Tight halo (4px)
            var tightGlow = new RadialGradientBrush
            {
                Center = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                GradientOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                RadiusX = new RelativeScalar(0.5, RelativeUnit.Relative),
                RadiusY = new RelativeScalar(0.5, RelativeUnit.Relative),
                GradientStops =
                [
                    new GradientStop(Oklch.WithAlpha(tone, 0.85 * opacity), 0.0),
                    new GradientStop(Oklch.WithAlpha(tone, 0.0), 1.0)
                ]
            };
            context.DrawEllipse(tightGlow, null, new Point(cx, cy), litR + 4.0, litR + 4.0);

            // Bright hot-center LED dome
            var dome = new RadialGradientBrush
            {
                Center = new RelativePoint(0.42, 0.38, RelativeUnit.Relative),
                GradientOrigin = new RelativePoint(0.42, 0.38, RelativeUnit.Relative),
                RadiusX = new RelativeScalar(0.60, RelativeUnit.Relative),
                RadiusY = new RelativeScalar(0.60, RelativeUnit.Relative),
                GradientStops =
                [
                    new GradientStop(Oklch.WithAlpha(Colors.White, opacity), 0.0),
                    new GradientStop(Oklch.WithAlpha(tone, opacity), 0.58),
                    new GradientStop(Oklch.WithAlpha(tone, opacity), 1.0)
                ]
            };
            context.DrawEllipse(dome, null, new Point(cx, cy), litR, litR);
        }

        // Recovery celebration bloom ring (scale 0.6 -> 4.6, opacity 0.95 -> 0 over 820ms)
        if (bloomElapsed >= 0.0 && bloomElapsed < 0.82)
        {
            var bp = ServerRackMath.CubicBezier(0.16, 1.0, 0.3, 1.0, bloomElapsed / 0.82);
            var br = (r + 1.0) * (0.6 + 4.0 * bp);
            var ba = 0.95 * (1.0 - bp);
            if (ba > 0.01)
            {
                var ledOk = _palette.LedOk;
                context.DrawEllipse(null, new Pen(new SolidColorBrush(Oklch.WithAlpha(ledOk, 0.35 * ba)), 4.5), new Point(cx, cy), br, br);
                context.DrawEllipse(null, new Pen(new SolidColorBrush(Oklch.WithAlpha(ledOk, ba)), 1.5), new Point(cx, cy), br, br);
            }
        }
    }

    private (string Text, Color Color) ComputeReadout(ServerRackUnitState st, ServerRackRestartPhase phase, double cpuNow)
    {
        if (phase == ServerRackRestartPhase.Off || (phase == ServerRackRestartPhase.Shutdown && st.Power < 0.3))
        {
            return (string.Empty, _palette.LcdOk);
        }
        if (phase == ServerRackRestartPhase.Boot)
        {
            return ("Boot", _palette.LcdBoot);
        }
        if (st.Status == ServerRackUnitStatus.Error || (phase == ServerRackRestartPhase.Shutdown && st.RestartWasError))
        {
            return ("Fault", _palette.LedWarn);
        }
        return (ServerRackMath.FormatPercent(cpuNow), _palette.LcdOk);
    }

    private void DrawReadout(DrawingContext context, Rect rect, TextLayout? layout, Color lcdColor, double textOpacity)
    {
        var rounded = new RoundedRect(rect, 4.0);
        // Bottom bevel highlight
        context.DrawRectangle(null, new Pen(new SolidColorBrush(_palette.BevelHi), 0.75), new RoundedRect(rect.Translate(new Vector(0, 0.5)), 4.0));

        var bg = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(Oklch.ToColor(0.22, 0, 0), 0.0),
                new GradientStop(Oklch.ToColor(0.13, 0, 0), 1.0)
            ]
        };
        context.DrawRectangle(bg, new Pen(new SolidColorBrush(Oklch.ToColor(0, 0, 0, 0.80)), 0.75), rounded);

        if (layout is not null && textOpacity > 0.01)
        {
            var tx = rect.X + (rect.Width - layout.WidthIncludingTrailingWhitespace) * 0.5;
            var ty = rect.Y + (rect.Height - layout.Height) * 0.5;
            // Subtle LCD glow behind digits
            var glowBrush = new RadialGradientBrush
            {
                Center = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                GradientOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                RadiusX = new RelativeScalar(0.5, RelativeUnit.Relative),
                RadiusY = new RelativeScalar(0.5, RelativeUnit.Relative),
                GradientStops =
                [
                    new GradientStop(Oklch.WithAlpha(lcdColor, 0.22 * textOpacity), 0.0),
                    new GradientStop(Oklch.WithAlpha(lcdColor, 0.0), 1.0)
                ]
            };
            using (context.PushClip(rounded))
            {
                context.FillRectangle(glowBrush, rect);
                using (context.PushOpacity(textOpacity))
                {
                    layout.Draw(context, new Point(tx, ty));
                }
            }
        }
    }

    private void DrawFaceLabel(
        DrawingContext context,
        ServerRackUnitState st,
        double x,
        double faceTop,
        double faceH,
        double maxWidth,
        double nameFontSize,
        bool showRole)
    {
        if (maxWidth <= 4.0)
        {
            return;
        }
        var nameEmb = GetTextLayout(st.Unit.Name, nameFontSize, FontWeight.Medium, _palette.Emboss, maxWidth: maxWidth);
        var nameLay = GetTextLayout(st.Unit.Name, nameFontSize, FontWeight.Medium, _palette.Ink, maxWidth: maxWidth);

        if (showRole && !string.IsNullOrWhiteSpace(st.Unit.Role))
        {
            var roleEmb = GetTextLayout(st.Unit.Role!, _typeXS, FontWeight.Normal, _palette.Emboss, maxWidth: maxWidth);
            var roleLay = GetTextLayout(st.Unit.Role!, _typeXS, FontWeight.Normal, _palette.InkSoft, maxWidth: maxWidth);
            var gap = st.Size == 2 ? 2.0 : 0.0;
            var totalH = nameLay.Height + gap + roleLay.Height;
            var topY = faceTop + (faceH - totalH) * 0.5;

            nameEmb.Draw(context, new Point(x, topY + _palette.EmbossOffsetY));
            nameLay.Draw(context, new Point(x, topY));
            roleEmb.Draw(context, new Point(x, topY + nameLay.Height + gap + _palette.EmbossOffsetY));
            roleLay.Draw(context, new Point(x, topY + nameLay.Height + gap));
        }
        else
        {
            var topY = faceTop + (faceH - nameLay.Height) * 0.5;
            nameEmb.Draw(context, new Point(x, topY + _palette.EmbossOffsetY));
            nameLay.Draw(context, new Point(x, topY));
        }
    }

    private void DrawVentSlots(DrawingContext context, Rect rect)
    {
        if (rect.Width < 12.0)
        {
            return;
        }
        var rowH = rect.Height * 0.42;
        var row1Y = rect.Y;
        var row2Y = rect.Bottom - rowH;
        var holeBrush = new SolidColorBrush(_palette.Hole);
        var edgeBrush = new SolidColorBrush(_palette.SlotEdge);

        // Soft edge fade by skipping outer 5px
        var innerLeft = rect.X + 4.0;
        var innerRight = rect.Right - 4.0;
        for (var x = innerLeft; x + 3.2 <= innerRight; x += 6.0)
        {
            context.FillRectangle(holeBrush, new Rect(x, row1Y, 2.5, rowH));
            context.FillRectangle(edgeBrush, new Rect(x + 2.5, row1Y, 0.7, rowH));
        }
        for (var x = innerLeft + 3.0; x + 3.2 <= innerRight; x += 6.0)
        {
            context.FillRectangle(holeBrush, new Rect(x, row2Y, 2.5, rowH));
            context.FillRectangle(edgeBrush, new Rect(x + 2.5, row2Y, 0.7, rowH));
        }
    }

    private void DrawFanGrille(DrawingContext context, ServerRackUnitState st, Rect rect, ServerRackTextureSet textures, bool reduced)
    {
        var rounded = new RoundedRect(rect, 3.0);
        // Bottom bevel highlight
        context.DrawRectangle(null, new Pen(new SolidColorBrush(_palette.BevelHi), 0.6), new RoundedRect(rect.Translate(new Vector(0, 0.5)), 3.0));

        // Dark radial recess behind fans
        var bg = new RadialGradientBrush
        {
            Center = new RelativePoint(0.5, 0.45, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0.5, 0.45, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(0.65, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(0.75, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(Oklch.ToColor(0.25, 0, 0), 0.0),
                new GradientStop(Oklch.ToColor(0.09, 0, 0), 0.75),
                new GradientStop(Oklch.ToColor(0.09, 0, 0), 1.0)
            ]
        };
        context.DrawRectangle(bg, null, rounded);

        using (context.PushClip(rounded))
        {
            // Two spinning 5-blade fan rotors (justify-content: space-around, height 94%)
            var fanDia = rect.Height * 0.94;
            var fanR = fanDia * 0.5;
            var fanBmp = reduced ? textures.FanRotorCrisp : textures.FanRotorBlurred;
            var fanSrc = new Rect(0, 0, fanBmp.PixelSize.Width, fanBmp.PixelSize.Height);
            var cy = rect.Y + rect.Height * 0.5;
            var c1 = rect.X + rect.Width * 0.25;
            var c2 = rect.X + rect.Width * 0.75;

            for (var f = 0; f < 2; f++)
            {
                var fcx = f == 0 ? c1 : c2;
                var rot = Matrix.CreateTranslation(-fcx, -cy)
                    * Matrix.CreateRotation(st.FanAngle * Math.PI / 180.0)
                    * Matrix.CreateTranslation(fcx, cy);
                using (context.PushTransform(rot))
                {
                    context.DrawImage(fanBmp, fanSrc, new Rect(fcx - fanR, cy - fanR, fanDia, fanDia));
                }
            }

            // Brushed aluminum perforated hex mesh overlay (drawn at 0.5x scale for exact 6x5.2px cells)
            var mesh = textures.HexGrilleMask;
            var meshTileW = mesh.PixelSize.Width * 0.5;
            var meshTileH = mesh.PixelSize.Height * 0.5;
            var meshSrc = new Rect(0, 0, mesh.PixelSize.Width, mesh.PixelSize.Height);
            for (var mx = rect.X; mx < rect.Right; mx += meshTileW)
            {
                context.DrawImage(mesh, meshSrc, new Rect(mx, rect.Y, meshTileW, meshTileH));
            }
        }

        context.DrawRectangle(null, new Pen(new SolidColorBrush(Oklch.ToColor(0, 0, 0, 0.50)), 0.75), rounded);
    }

    private void DrawSwitchPorts(DrawingContext context, ServerRackUnitState st, Rect rect, bool reduced, Func<double, double> lamp)
    {
        // grid-template-columns: repeat(auto-fill, minmax(10px, 1fr)), 2 rows, 3px gap
        const double gap = 3.0;
        var cols = Math.Max(1, (int)Math.Floor((rect.Width + gap) / (10.0 + gap)));
        cols = Math.Min(12, cols);
        var cellW = (rect.Width - (cols - 1) * gap) / cols;
        var cellH = (rect.Height - gap) * 0.5;
        if (cellW <= 2.0 || cellH <= 2.0)
        {
            return;
        }

        var portBg = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(Oklch.ToColor(0.10, 0, 0), 0.0),
                new GradientStop(Oklch.ToColor(0.19, 0, 0), 1.0)
            ]
        };
        var tabBrush = new SolidColorBrush(Oklch.ToColor(0.06, 0, 0));
        var bevelBrush = new SolidColorBrush(_palette.BevelHi);
        var ledAct = _palette.LedAct;

        var totalVisible = Math.Min(ServerRackMath.SwitchPortCount, cols * 2);
        for (var i = 0; i < totalVisible; i++)
        {
            var r = i / cols;
            var c = i % cols;
            var px = rect.X + c * (cellW + gap);
            var py = rect.Y + r * (cellH + gap);
            var pRect = new Rect(px, py, cellW, cellH);

            context.FillRectangle(bevelBrush, new Rect(px, py + cellH, cellW, 0.5));
            context.DrawRectangle(portBg, null, new RoundedRect(pRect, 1.5));
            context.FillRectangle(tabBrush, new Rect(px + cellW * 0.30, py + cellH * 0.70, cellW * 0.40, cellH * 0.30));

            var plugged = !ServerRackMath.IsUnpluggedSwitchPort(i);
            var baseOp = plugged
                ? (reduced ? 0.6 : 0.26 + 0.74 * (i < st.Leds.Length ? st.Leds[i] : 0)) * st.Power
                : 0.0;
            var op = ServerRackMath.Clamp(Math.Max(baseOp, lamp(3.0 + 0.35 * i)));
            if (op > 0.01)
            {
                var ledRect = new Rect(px + 1.5, py + 1.5, 3.0, 2.0);
                context.DrawRectangle(new SolidColorBrush(Oklch.WithAlpha(ledAct, 0.45 * op)), null, new RoundedRect(ledRect.Inflate(1.5), 2.0));
                context.DrawRectangle(new SolidColorBrush(Oklch.WithAlpha(ledAct, op)), null, new RoundedRect(ledRect, 1.0));
            }
        }
    }

    private void DrawStorageDrives(DrawingContext context, ServerRackUnitState st, Rect rect, bool reduced, Func<double, double> lamp)
    {
        // 6x2 grid of hot-swap drive caddies, 3px gap
        const int cols = 6;
        const int rows = 2;
        const double gap = 3.0;
        var cellW = (rect.Width - (cols - 1) * gap) / cols;
        var cellH = (rect.Height - (rows - 1) * gap) / rows;
        if (cellW <= 6.0 || cellH <= 6.0)
        {
            return;
        }

        var driveBg = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(Oklch.ToColor(0.32, 0, 0), 0.0),
                new GradientStop(Oklch.ToColor(0.20, 0, 0), 1.0)
            ]
        };
        var borderPen = new Pen(new SolidColorBrush(Oklch.ToColor(0, 0, 0, 0.65)), 0.75);
        var topHilite = new SolidColorBrush(Oklch.ToColor(1.0, 0, 0, 0.12));
        var bevelBrush = new SolidColorBrush(_palette.BevelHi);
        var darkSocket = new SolidColorBrush(Oklch.ToColor(0.12, 0, 0));
        var ventDark = new SolidColorBrush(Oklch.ToColor(0, 0, 0, 0.55));
        var ledAct = _palette.LedAct;

        for (var i = 0; i < ServerRackMath.StorageDriveCount; i++)
        {
            var r = i / cols;
            var c = i % cols;
            var dx = rect.X + c * (cellW + gap);
            var dy = rect.Y + r * (cellH + gap);
            var dRect = new Rect(dx, dy, cellW, cellH);

            context.FillRectangle(bevelBrush, new Rect(dx, dy + cellH, cellW, 0.5));
            context.DrawRectangle(driveBg, borderPen, new RoundedRect(dRect, 2.0));
            context.FillRectangle(topHilite, new Rect(dx + 1.0, dy + 0.75, Math.Max(0, cellW - 2.0), 0.75));

            // Mini vent grille stripes in middle-left
            var vx0 = dx + cellW * 0.16;
            var vx1 = dx + cellW * 0.66;
            var vy = dy + cellH * 0.5 - 1.5;
            for (var vx = vx0; vx + 1.0 <= vx1; vx += 3.0)
            {
                context.FillRectangle(ventDark, new Rect(vx, vy, 1.0, 3.0));
            }

            // Drive activity LED dot at right 12%
            var lcx = dx + cellW * 0.88 - 1.5;
            var lcy = dy + cellH * 0.5;
            context.DrawEllipse(darkSocket, null, new Point(lcx, lcy), 1.5, 1.5);

            var baseOp = (reduced ? 0.6 : 0.16 + 0.84 * (i < st.Leds.Length ? st.Leds[i] : 0)) * st.Power;
            var op = ServerRackMath.Clamp(Math.Max(baseOp, lamp(3.0 + 0.35 * i)));
            if (op > 0.01)
            {
                context.DrawEllipse(new SolidColorBrush(Oklch.WithAlpha(ledAct, 0.45 * op)), null, new Point(lcx, lcy), 3.2, 3.2);
                context.DrawEllipse(new SolidColorBrush(Oklch.WithAlpha(ledAct, op)), null, new Point(lcx, lcy), 1.5, 1.5);
            }
        }
    }

    private void DrawSlotAndLid(
        DrawingContext context,
        ServerRackUnitState st,
        ServerRackTextureSet textures,
        double dy,
        double u,
        bool reduced,
        double restartSec)
    {
        var slotRect = new Rect(_wellLeft + 1.0, _wellTop + st.Top, Math.Max(0, _wellWidth - 2.0), _lidDepth + 40.0);
        using (context.PushClip(slotRect))
        {
            var lidH = _lidDepth + LidOverhang;
            var lidOffsetY = dy - _lidDepth - LidOverhang;
            var midRailOffsetY = 0.55 * dy - _lidDepth - LidOverhang;

            // Telescopic 3-layer rails on left and right sides
            DrawTelescopicRailSide(context, slotRect, isEnd: false, lidOffsetY, midRailOffsetY, lidH, st.Click);
            DrawTelescopicRailSide(context, slotRect, isEnd: true, lidOffsetY, midRailOffsetY, lidH, st.Click);

            // Sliding brushed-metal lid
            var lidX = slotRect.X + _earWidth - 1.0;
            var lidW = Math.Max(0, slotRect.Width - 2.0 * (_earWidth - 1.0));
            var lidRect = new Rect(lidX, slotRect.Y + lidOffsetY, lidW, lidH);
            DrawLid(context, st, lidRect, textures, lidOffsetY, u, reduced, restartSec);

            // Dark mouth shadow at top of bay opening
            var mouthOp = ServerRackMath.Clamp(5.0 * st.S);
            if (mouthOp > 0.01)
            {
                var mouthGrad = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                    GradientStops =
                    [
                        new GradientStop(Oklch.ToColor(0, 0, 0, 0.60 * mouthOp), 0.0),
                        new GradientStop(Oklch.ToColor(0, 0, 0, 0.20 * mouthOp), 0.45),
                        new GradientStop(Color.FromArgb(0, 0, 0, 0), 1.0)
                    ]
                };
                context.FillRectangle(mouthGrad, new Rect(slotRect.X, slotRect.Y, slotRect.Width, 18.0));
            }
        }
    }

    private void DrawTelescopicRailSide(
        DrawingContext context,
        Rect slotRect,
        bool isEnd,
        double lidOffsetY,
        double midRailOffsetY,
        double railH,
        double latchFlash)
    {
        // 1. Dark outer channel (moves with lid)
        var chX = isEnd ? slotRect.Right - _earWidth : slotRect.X;
        var chRect = new Rect(chX, slotRect.Y + lidOffsetY, _earWidth, railH);
        var chGrad = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(isEnd ? 1 : 0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(isEnd ? 0 : 1, 0, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(Oklch.ToColor(0.07, 0, 0), 0.0),
                new GradientStop(Oklch.ToColor(0.15, 0, 0), 0.70),
                new GradientStop(Oklch.ToColor(0.10, 0, 0), 1.0)
            ]
        };
        context.FillRectangle(chGrad, chRect);

        // 2. Ball-bearing middle rail (telescopes at 0.55x speed!)
        var midW = _earWidth * 0.66;
        var midX = isEnd ? slotRect.Right - _earWidth * 0.10 - midW : slotRect.X + _earWidth * 0.10;
        var midRect = new Rect(midX, slotRect.Y + midRailOffsetY, midW, railH);
        var midGrad = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(Oklch.ToColor(0.32, 0, 0), 0.0),
                new GradientStop(Oklch.ToColor(0.58, 0, 0), 0.40),
                new GradientStop(Oklch.ToColor(0.46, 0, 0), 0.60),
                new GradientStop(Oklch.ToColor(0.28, 0, 0), 1.0)
            ]
        };
        context.DrawRectangle(midGrad, new Pen(new SolidColorBrush(Oklch.ToColor(0, 0, 0, 0.60)), 0.75), new RoundedRect(midRect, 1.0));

        // Ball bearings every 7px down middle rail
        var ballCx = midRect.X + midRect.Width * 0.5;
        var ballRing = new SolidColorBrush(Oklch.ToColor(0.42, 0, 0));
        var ballCore = new SolidColorBrush(Oklch.ToColor(0.82, 0, 0));
        var visTop = Math.Max(midRect.Y + 3.5, slotRect.Y - 4.0);
        var visBot = Math.Min(midRect.Bottom - 6.0, slotRect.Bottom);
        var startBall = midRect.Y + Math.Ceiling((visTop - midRect.Y) / 7.0) * 7.0;
        for (var by = startBall; by <= visBot; by += 7.0)
        {
            context.DrawEllipse(ballRing, null, new Point(ballCx, by), 1.6, 1.6);
            context.DrawEllipse(ballCore, null, new Point(ballCx, by), 1.1, 1.1);
        }

        // Dark bottom bumper cap + white latch flash on hard-stop hit
        context.FillRectangle(new SolidColorBrush(Oklch.ToColor(0.22, 0, 0)), new Rect(midRect.X, midRect.Bottom - 4.0, midRect.Width, 4.0));
        if (latchFlash > 0.01)
        {
            var capRect = new Rect(midRect.X - 1.0, midRect.Bottom - 5.0, midRect.Width + 2.0, 5.0);
            context.DrawRectangle(new SolidColorBrush(Oklch.ToColor(1.0, 0, 0, 0.45 * latchFlash)), null, new RoundedRect(capRect.Inflate(2.5), 2.5));
            context.DrawRectangle(new SolidColorBrush(Oklch.ToColor(0.95, 0, 0, latchFlash)), null, new RoundedRect(capRect, 1.0));
        }

        // 3. Bright inner rail (moves at 1x speed with lid)
        var inW = _earWidth * 0.32;
        var inX = isEnd ? slotRect.Right - _earWidth * 0.62 - inW : slotRect.X + _earWidth * 0.62;
        var inRect = new Rect(inX, slotRect.Y + lidOffsetY, inW, railH);
        var inGrad = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(Oklch.ToColor(0.56, 0, 0), 0.0),
                new GradientStop(Oklch.ToColor(0.88, 0, 0), 0.45),
                new GradientStop(Oklch.ToColor(0.70, 0, 0), 0.65),
                new GradientStop(Oklch.ToColor(0.48, 0, 0), 1.0)
            ]
        };
        context.DrawRectangle(inGrad, new Pen(new SolidColorBrush(Oklch.ToColor(0, 0, 0, 0.50)), 0.75), new RoundedRect(inRect, 1.0));
    }

    private void DrawLid(
        DrawingContext context,
        ServerRackUnitState st,
        Rect lidRect,
        ServerRackTextureSet textures,
        double lidOffsetY,
        double u,
        bool reduced,
        double restartSec)
    {
        var lidRadii = new CornerRadius(3, 3, 0, 0);
        var lidRounded = new RoundedRect(lidRect, lidRadii);
        var srcBrushed = new Rect(0, 0, textures.BrushedMetal.PixelSize.Width, textures.BrushedMetal.PixelSize.Height);

        using (context.PushClip(lidRounded))
        {
            // Brushed aluminum lid surface + top depth shadow
            context.DrawImage(textures.BrushedMetal, srcBrushed, lidRect);
            var depthShade = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                [
                    new GradientStop(Oklch.ToColor(0, 0, 0, 0.16), 0.0),
                    new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.34)
                ]
            };
            context.FillRectangle(depthShade, lidRect);

            // Moving vertical light band gliding across lid as drawer slides
            var lidSheenY = 0.3 * _lidDepth - lidOffsetY - 40.0;
            var lidSheenOp = ServerRackMath.Clamp(0.45 + Math.Min(0.55, 0.25 * Math.Abs(st.V)));
            var lidSheenGrad = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                [
                    new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.0),
                    new GradientStop(Oklch.WithAlpha(_palette.SpecSoft, (_palette.SpecSoft.A / 255.0) * lidSheenOp), 0.50),
                    new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0)
                ]
            };
            context.FillRectangle(lidSheenGrad, new Rect(lidRect.X, lidRect.Y + lidSheenY, lidRect.Width, 80.0));

            // Row of vent dot perforations just above the recessed display panel
            var panelH = _lidDepth - 22.0;
            var dotCy = lidRect.Bottom - panelH - 11.0 - 2.5;
            var dotBrush = new SolidColorBrush(Oklch.ToColor(0, 0, 0, 0.55));
            for (var dx = lidRect.X + lidRect.Width * 0.24 + 1.5; dx <= lidRect.X + lidRect.Width * 0.76 - 1.5; dx += 7.0)
            {
                context.DrawEllipse(dotBrush, null, new Point(dx, dotCy), 1.25, 1.25);
            }

            // Left/right inset bevels on lid
            context.FillRectangle(new SolidColorBrush(_palette.BevelHi), new Rect(lidRect.X, lidRect.Y, 1.0, lidRect.Height));
            context.FillRectangle(new SolidColorBrush(_palette.BevelLo), new Rect(lidRect.Right - 1.0, lidRect.Y, 1.0, lidRect.Height));

            // Recessed dark glass display panel
            var panelRect = new Rect(lidRect.X + 6.0, lidRect.Bottom - 6.0 - panelH, Math.Max(0, lidRect.Width - 12.0), panelH);
            DrawLidDisplayPanel(context, st, panelRect, u, reduced, restartSec);
        }
    }

    private void DrawLidDisplayPanel(
        DrawingContext context,
        ServerRackUnitState st,
        Rect panelRect,
        double u,
        bool reduced,
        double restartSec)
    {
        if (panelRect.Width <= 16.0 || panelRect.Height <= 16.0)
        {
            return;
        }

        var panelRounded = new RoundedRect(panelRect, 10.0);
        // Bottom bevel highlight around display cutout
        context.DrawRectangle(null, new Pen(new SolidColorBrush(_palette.BevelHi), 1.0), new RoundedRect(panelRect.Translate(new Vector(0, 1.0)), 10.0));

        // Dark glass display background
        var panelBg = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(Oklch.ToColor(0.225, 0, 0), 0.0),
                new GradientStop(Oklch.ToColor(0.16, 0, 0), 1.0)
            ]
        };
        context.DrawRectangle(panelBg, new Pen(new SolidColorBrush(Oklch.ToColor(0, 0, 0, 0.55)), 1.0), panelRounded);

        var glassInk = Oklch.ToColor(0.96, 0, 0);
        var glassMuted = Oklch.ToColor(0.72, 0, 0);
        var glassLine = Oklch.ToColor(1.0, 0, 0, 0.08);
        var isError = st.Status == ServerRackUnitStatus.Error;
        var isRestarting = st.Status == ServerRackUnitStatus.Restarting;
        var isBackOnline = st.BackOnlineRemaining > 0.0 && st.Status == ServerRackUnitStatus.Healthy;
        var compact480 = _containerWidth <= 480.0;
        var wide640 = _containerWidth >= 640.0;

        using (context.PushClip(panelRounded))
        {
            // Top subtle inset glass rim
            context.FillRectangle(new SolidColorBrush(Oklch.ToColor(1.0, 0, 0, 0.09)), new Rect(panelRect.X, panelRect.Y, panelRect.Width, 1.0));

            // Tilted glass reflection shifting with drawer extension (-26 * u)
            var glassRect = new Rect(
                panelRect.X - panelRect.Width * 0.10,
                panelRect.Y - panelRect.Height * 0.30 - 26.0 * u,
                panelRect.Width * 1.20,
                panelRect.Height * 1.20);
            var glassGrad = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.2, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
                GradientStops =
                [
                    new GradientStop(Oklch.ToColor(1.0, 0, 0, 0.09), 0.0),
                    new GradientStop(Oklch.ToColor(1.0, 0, 0, 0.03), 0.38),
                    new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.40)
                ]
            };
            context.FillRectangle(glassGrad, glassRect);

            // Top restart progress bar
            if (st.IsRestarting)
            {
                var prog = ServerRackMath.Clamp(st.RestartElapsed / restartSec);
                var barW = Math.Max(0, panelRect.Width - 24.0) * prog;
                context.DrawRectangle(
                    new SolidColorBrush(_palette.Spark),
                    null,
                    new RoundedRect(new Rect(panelRect.X + 12.0, panelRect.Y, barW, 2.0), new CornerRadius(0, 0, 2, 2)));
            }

            var padX = compact480 ? 10.0 : 12.0;
            var padY = compact480 ? 8.0 : 10.0;
            var rowGap = compact480 ? 6.0 : 8.0;

            // Top row (status note + Power cycle button) with wake animation
            var wake = reduced ? 1.0 : ServerRackMath.EaseOutCubic(2.2 * st.Chart);
            var wakeOp = 0.15 + 0.85 * wake;
            var wakeDy = wake >= 1.0 ? 0.0 : (1.0 - wake) * 5.0;
            var topRowRect = new Rect(panelRect.X + padX, panelRect.Y + padY, Math.Max(0, panelRect.Width - 2.0 * padX), 28.0);

            using (context.PushOpacity(wakeOp))
            using (context.PushTransform(Matrix.CreateTranslation(0, wakeDy)))
            {
                // Power cycle pill button on right
                var btnW = compact480 ? 96.0 : 108.0;
                var btnRect = new Rect(topRowRect.Right - btnW, topRowRect.Y, btnW, 28.0);
                DrawLidCycleButton(context, st, btnRect, isError, isRestarting, glassInk, glassMuted, reduced);

                // Status icon + note text on left
                var noteMaxW = Math.Max(0, btnRect.X - topRowRect.X - 10.0);
                var phase = st.GetRestartPhase(restartSec);
                var noteText = phase == ServerRackRestartPhase.Boot
                    ? "Booting"
                    : phase != ServerRackRestartPhase.None
                        ? "Shutting down"
                        : isError
                            ? st.Issue
                            : ServerRackMath.FormatUptime(_clock - st.UpStart);

                var noteIconColor = isError ? _palette.LedWarn : isRestarting ? _palette.Spark : _palette.LedOk;
                var noteTextColor = isError ? glassInk : glassMuted;
                var noteGlyph = isError ? s_warnGlyph : isRestarting ? s_cycleGlyph : s_okGlyph;

                var iconY = topRowRect.Y + (28.0 - 16.0) * 0.5;
                var iconScale = 16.0 / 24.0;
                var iconPen = new Pen(new SolidColorBrush(noteIconColor), 1.75 / iconScale, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
                var iconMat = Matrix.CreateScale(iconScale, iconScale) * Matrix.CreateTranslation(topRowRect.X, iconY);
                if (isRestarting && !reduced)
                {
                    var icx = topRowRect.X + 8.0;
                    var icy = iconY + 8.0;
                    iconMat *= Matrix.CreateTranslation(-icx, -icy) * Matrix.CreateRotation((_clock * 360.0 % 360.0) * Math.PI / 180.0) * Matrix.CreateTranslation(icx, icy);
                }
                using (context.PushTransform(iconMat))
                {
                    context.DrawGeometry(null, iconPen, noteGlyph);
                }

                if (noteMaxW > 24.0)
                {
                    var noteLayout = GetTextLayout(noteText, _typeXS, FontWeight.Normal, noteTextColor, maxWidth: noteMaxW - 22.0);
                    noteLayout.Draw(context, new Point(topRowRect.X + 22.0, topRowRect.Y + (28.0 - noteLayout.Height) * 0.5));
                }
            }

            // Bottom row: 3 equal-column live metric sparklines (CPU, Memory, Network)
            var metricsTop = topRowRect.Bottom + rowGap;
            var metricsH = Math.Max(0, panelRect.Bottom - padY - metricsTop);
            var metricsRect = new Rect(panelRect.X + padX, metricsTop, Math.Max(0, panelRect.Width - 2.0 * padX), metricsH);
            DrawMetricsGrid(context, st, metricsRect, isError, glassInk, glassMuted, glassLine, compact480, wide640, reduced);
        }

        // Keyboard focus ring on lid Power cycle button
        if (_focusedVisible && _focusedTarget is not null &&
            _focusedTarget.Kind == ServerRackTargetKind.LidCycleButton &&
            string.Equals(_focusedTarget.UnitId, st.Id, StringComparison.Ordinal))
        {
            var padX = compact480 ? 10.0 : 12.0;
            var padY = compact480 ? 8.0 : 10.0;
            var btnW = compact480 ? 96.0 : 108.0;
            var btnRect = new Rect(panelRect.Right - padX - btnW, panelRect.Y + padY, btnW, 28.0).Inflate(2.0);
            context.DrawRectangle(null, new Pen(new SolidColorBrush(_palette.FocusRing), 2.0), new RoundedRect(btnRect, 16.0));
        }
    }

    private void DrawLidCycleButton(
        DrawingContext context,
        ServerRackUnitState st,
        Rect btnRect,
        bool isError,
        bool isRestarting,
        Color glassInk,
        Color glassMuted,
        bool reduced)
    {
        var cx = btnRect.X + btnRect.Width * 0.5;
        var cy = btnRect.Y + btnRect.Height * 0.5;
        var scale = st.CycleScale;
        var mat = Math.Abs(scale - 1.0) > 0.002
            ? Matrix.CreateTranslation(-cx, -cy) * Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(cx, cy)
            : Matrix.Identity;

        using (context.PushTransform(mat))
        {
            var rounded = new RoundedRect(btnRect, 14.0);
            Color bg, fg, border;
            if (isError)
            {
                bg = st.CycleHovered ? Colors.White : Oklch.ToColor(0.96, 0, 0);
                fg = Oklch.ToColor(0.18, 0, 0);
                border = Color.FromArgb(0, 0, 0, 0);
            }
            else
            {
                bg = Oklch.ToColor(1.0, 0, 0, !isRestarting && st.CycleHovered ? 0.13 : 0.07);
                fg = isRestarting ? glassMuted : glassInk;
                border = Oklch.ToColor(1.0, 0, 0, 0.14);
            }

            context.DrawRectangle(
                new SolidColorBrush(bg),
                border.A > 0 ? new Pen(new SolidColorBrush(border), 1.0) : null,
                rounded);

            var padL = _containerWidth <= 480.0 ? 8.0 : 10.0;
            var iconX = btnRect.X + padL;
            var iconY = btnRect.Y + (btnRect.Height - 14.0) * 0.5;
            var iconScale = 14.0 / 24.0;
            var iconPen = new Pen(new SolidColorBrush(fg), 1.75 / iconScale, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            var iconMat = Matrix.CreateScale(iconScale, iconScale) * Matrix.CreateTranslation(iconX, iconY);
            if (isRestarting && !reduced)
            {
                var icx = iconX + 7.0;
                var icy = iconY + 7.0;
                iconMat *= Matrix.CreateTranslation(-icx, -icy) * Matrix.CreateRotation((_clock * 360.0 % 360.0) * Math.PI / 180.0) * Matrix.CreateTranslation(icx, icy);
            }
            using (context.PushTransform(iconMat))
            {
                context.DrawGeometry(null, iconPen, s_cycleGlyph);
            }

            // Sliding crossfade between ["Power cycle", "Restarting", "Back online"]
            var labelX = iconX + 14.0 + 6.0;
            for (var l = 0; l < 3; l++)
            {
                var p = st.CycleLabelProgress[l];
                if (p < 0.01)
                {
                    continue;
                }
                var layout = GetTextLayout(s_cycleLabels[l], _typeXS, FontWeight.Medium, fg);
                var ly = btnRect.Y + (btnRect.Height - layout.Height) * 0.5 + (1.0 - p) * 4.0;
                using (context.PushOpacity(p))
                {
                    layout.Draw(context, new Point(labelX, ly));
                }
            }
        }
    }

    private void DrawMetricsGrid(
        DrawingContext context,
        ServerRackUnitState st,
        Rect rect,
        bool isError,
        Color glassInk,
        Color glassMuted,
        Color glassLine,
        bool compact480,
        bool wide640,
        bool reduced)
    {
        if (rect.Width <= 30.0 || rect.Height <= 24.0)
        {
            return;
        }

        var colW = rect.Width / 3.0;
        var padInline = compact480 ? 7.0 : 10.0;
        var valFontSize = wide640 ? _typeBase : _typeSM;
        var sparkColor = isError ? _palette.SparkWarn : _palette.Spark;
        var phase = reduced ? 1.0 : st.Phase;
        var linePen = new Pen(new SolidColorBrush(sparkColor), 1.75, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        var areaFill = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(Oklch.WithAlpha(sparkColor, 0.32), 0.0),
                new GradientStop(Oklch.WithAlpha(sparkColor, 0.0), 1.0)
            ]
        };
        var dividerBrush = new SolidColorBrush(glassLine);
        var dotRimPen = new Pen(new SolidColorBrush(Oklch.ToColor(0.175, 0, 0)), 2.0);
        var dotFillBrush = new SolidColorBrush(sparkColor);
        var dotGlowBrush = new RadialGradientBrush
        {
            Center = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(0.5, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(0.5, RelativeUnit.Relative),
            GradientStops =
            [
                new GradientStop(Oklch.WithAlpha(sparkColor, 0.60), 0.0),
                new GradientStop(Oklch.WithAlpha(sparkColor, 0.0), 1.0)
            ]
        };

        float[][] seriesList = [st.Cpu, st.Mem, st.Net];
        var needRebuildGeometry = st.SparkDirty;
        var lastSparkH = st.LastSparkHeight;

        for (var i = 0; i < 3; i++)
        {
            var colX = rect.X + i * colW;
            if (i > 0)
            {
                context.FillRectangle(dividerBrush, new Rect(colX, rect.Y, 1.0, rect.Height));
            }

            var leftPad = i == 0 ? 0.0 : padInline;
            var rightPad = i == 2 ? 0.0 : padInline;
            var innerX = colX + leftPad;
            var innerW = Math.Max(0, colW - leftPad - rightPad);

            var maxVal = i == 2 ? st.Base.NetMax : 1.0;
            var reveal = reduced ? 1.0 : ServerRackMath.EaseOutCubic((st.Chart - 0.14 * i) / 0.72);
            var headVal = Math.Max(0.0, ServerRackMath.SampleHead(seriesList[i], phase));
            var displayedText = i == 2
                ? ServerRackMath.FormatNetwork(headVal * reveal)
                : ServerRackMath.FormatPercent(headVal * reveal);

            // Metric header (Name left, Tabular Value right)
            var nameLay = GetTextLayout(s_metricLabels[i], _typeXS, FontWeight.Normal, glassMuted);
            var valLay = GetTextLayout(displayedText, valFontSize, FontWeight.Medium, glassInk, tabular: true);
            var headH = Math.Max(nameLay.Height, valLay.Height);
            nameLay.Draw(context, new Point(innerX, rect.Y + headH - nameLay.Height));
            valLay.Draw(context, new Point(innerX + Math.Max(nameLay.WidthIncludingTrailingWhitespace + 4.0, innerW - valLay.WidthIncludingTrailingWhitespace), rect.Y + headH - valLay.Height));

            // Sparkline box
            var sparkY = rect.Y + headH + 6.0;
            var sparkH = Math.Max(22.0, rect.Bottom - sparkY);
            var sparkRect = new Rect(innerX, sparkY, innerW, sparkH);

            // Baseline rule 3px above bottom
            context.FillRectangle(dividerBrush, new Rect(sparkRect.X, sparkRect.Bottom - 3.0, sparkRect.Width, 1.0));

            var revealW = Math.Max(0, sparkRect.Width - 5.0);
            var trackW = revealW * 35.0 / 34.0;
            if (trackW > 4.0)
            {
                if (needRebuildGeometry || st.SparkLines[i] is null || Math.Abs(st.LastSparkWidths[i] - trackW) > 0.5 || Math.Abs(st.LastSparkHeight - sparkH) > 0.5)
                {
                    ServerRackMath.BuildSparklineGeometries(seriesList[i], maxVal, trackW, sparkH, out st.SparkLines[i], out st.SparkAreas[i]);
                    st.LastSparkWidths[i] = trackW;
                    lastSparkH = sparkH;
                }

                // Reveal clip sweeps from left to right (0 -> revealW) while track scrolls smoothly by -phase/35
                var clipW = revealW * reveal;
                if (clipW > 0.5)
                {
                    var revealClip = new Rect(sparkRect.X, sparkRect.Y - 2.0, clipW, sparkH + 4.0);
                    using (context.PushClip(revealClip))
                    {
                        var scrollX = -(phase / 35.0) * trackW;
                        using (context.PushTransform(Matrix.CreateTranslation(sparkRect.X + scrollX, sparkRect.Y)))
                        {
                            if (st.SparkAreas[i] is { } area)
                            {
                                context.DrawGeometry(areaFill, null, area);
                            }
                            if (st.SparkLines[i] is { } line)
                            {
                                context.DrawGeometry(null, linePen, line);
                            }
                        }
                    }
                }

                // Live glowing dot at right edge (pops in on spring once reveal completes)
                var dotScale = Math.Max(0.0, st.Dots[i]);
                if (dotScale > 0.01)
                {
                    var dotX = sparkRect.Right - 5.0;
                    var dotY = sparkRect.Y + (37.0 - 33.0 * ServerRackMath.Clamp(headVal / maxVal)) / 40.0 * sparkH;
                    var dr = 3.5 * dotScale;
                    context.DrawEllipse(dotGlowBrush, null, new Point(dotX, dotY), dr + 6.5 * dotScale, dr + 6.5 * dotScale);
                    context.DrawEllipse(dotFillBrush, dotRimPen, new Point(dotX, dotY), dr, dr);
                }
            }
        }

        st.LastSparkHeight = lastSparkH;
        st.SparkDirty = false;
    }
}
