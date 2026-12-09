using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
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

        context.FillRectangle(Brushes.Transparent, bounds);

        if (_ordered.Count == 0 || _rackWidth <= 0)
        {
            return;
        }

        var cache = _cache ??= ServerRackRenderCache.Build(_palette);
        var textures = cache.Textures;
        var reduced = !ArcMotion.IsFull(this);
        var restartSec = Math.Max(0.8, _owner.RestartDuration.TotalSeconds);

        var rackTop = StagePadTop;
        var rackHeight = RackTopPad + _wellHeight + PlinthMarginTop + PlinthHeight;
        var rackRect = new Rect(_rackLeft, rackTop, _rackWidth, rackHeight);

        EnsureLayoutGeometries(rackRect);

        var camY = _cam + _bump;
        var hasRackTransform = Math.Abs(_sway) > 1e-4 || Math.Abs(camY) > 1e-3;
        var rackMatrix = Matrix.Identity;
        if (hasRackTransform)
        {
            if (Math.Abs(_sway) > 1e-4)
            {
                var pivotX = rackRect.X + rackRect.Width * 0.5;
                var pivotY = rackRect.Bottom;
                rackMatrix *= Matrix.CreateTranslation(-pivotX, -pivotY)
                    * Matrix.CreateRotation(_sway * Math.PI / 180.0)
                    * Matrix.CreateTranslation(pivotX, pivotY);
            }
            if (Math.Abs(camY) > 1e-3)
            {
                rackMatrix *= Matrix.CreateTranslation(0, camY);
            }
        }

        using (hasRackTransform ? context.PushTransform(rackMatrix) : default)
        {
            if (EnsureChassisLayer(rackRect, cache, out var chassisBounds) is { } chassisLayer)
            {
                var px = chassisLayer.PixelSize;
                context.DrawImage(chassisLayer, new Rect(0, 0, px.Width, px.Height), chassisBounds);
            }
            else
            {
                DrawFloorShadow(context, rackRect, cache);
                DrawChassisFrame(context, rackRect, cache);
                DrawPlinthAndFeet(context, rackRect, cache);
                DrawWellAndMountHoles(context, cache);
            }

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
                    DrawUnit(context, st, cache, textures, reduced, restartSec);
                }
            }

            // Dimming veil over resting units when any drawer is pulled out (z-index 2)
            var veilStep = ServerRackRenderCache.QuantizeOpacity(maxExtend);
            if (veilStep > 0)
            {
                var wellRect = new Rect(_wellLeft, _wellTop, _wellWidth, _wellHeight);
                context.DrawRectangle(cache.VeilSteps[veilStep], null, wellRect, 2.0, 2.0);
            }

            // Pass 2: hovered/lifted units (z-index 2)
            for (var i = 0; i < _ordered.Count; i++)
            {
                var st = _ordered[i];
                if (GetUnitZLayer(st) == 2)
                {
                    DrawUnit(context, st, cache, textures, reduced, restartSec);
                }
            }

            // Pass 3: extended / open drawer (z-index 3)
            for (var i = 0; i < _ordered.Count; i++)
            {
                var st = _ordered[i];
                if (GetUnitZLayer(st) == 3)
                {
                    DrawUnit(context, st, cache, textures, reduced, restartSec);
                }
            }
        }

        // Top 14px & bottom 10px edge fade overlays (replaces expensive full-stage OpacityMask SaveLayer!)
        context.FillRectangle(cache.StageFadeTopGrad, new Rect(0, 0, bounds.Width, 14.0));
        context.FillRectangle(cache.StageFadeBottomGrad, new Rect(0, Math.Max(0, bounds.Height - 10.0), bounds.Width, 10.0));
    }

    private void EnsureLayoutGeometries(Rect rackRect)
    {
        if (!_layoutGeometriesDirty)
        {
            return;
        }
        _layoutGeometriesDirty = false;

        // Top chassis vent dots (single batched StreamGeometry)
        var topDots = new StreamGeometry();
        using (var gc = topDots.Open())
        {
            var ventLeft = rackRect.X + rackRect.Width * 0.24;
            var ventRight = rackRect.X + rackRect.Width * 0.76;
            var ventCy = rackRect.Y + 6.0;
            for (var dx = ventLeft + 1.5; dx <= ventRight - 1.5; dx += 6.0)
            {
                AddTinyRect(gc, dx - 1.1, ventCy - 1.1, 2.2, 2.2);
            }
        }
        _topVentDotsGeo = topDots;

        // Standard EIA 1/3-U cage-nut mounting holes along left & right frame posts (2 batched StreamGeometries)
        var holes = new StreamGeometry();
        var rims = new StreamGeometry();
        using (var hc = holes.Open())
        using (var rc = rims.Open())
        {
            var step = _uHeight / 3.0;
            var leftX = _wellLeft - _frameWidth * 0.5 - 2.0;
            var rightX = _wellLeft + _wellWidth + _frameWidth * 0.5 - 2.0;
            for (var y = 0.0; y + step <= _wellHeight + 0.5; y += step)
            {
                var holeY = _wellTop + y + (step - 3.5);
                AddTinyRect(hc, leftX, holeY, 4.0, 3.0);
                AddTinyRect(hc, rightX, holeY, 4.0, 3.0);
                AddTinyRect(rc, leftX, holeY + 3.0, 4.0, 0.5);
                AddTinyRect(rc, rightX, holeY + 3.0, 4.0, 0.5);
            }
        }
        _mountHolesGeo = holes;
        _mountHoleRimsGeo = rims;
        _lidVentDotsGeo = null;
        _lidVentDotsWidth = -1.0;
    }

    private static void AddTinyRect(StreamGeometryContext gc, double x, double y, double w, double h)
    {
        gc.BeginFigure(new Point(x, y), isFilled: true);
        gc.LineTo(new Point(x + w, y));
        gc.LineTo(new Point(x + w, y + h));
        gc.LineTo(new Point(x, y + h));
        gc.EndFigure(isClosed: true);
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

    private double GetRenderScaling()
    {
        var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
        return double.IsFinite(scaling) && scaling > 0.0 ? Math.Clamp(scaling, 0.5, 4.0) : 1.0;
    }

    private static void DrawSpriteWithOpacity(
        DrawingContext context,
        WriteableBitmap bitmap,
        IImmutableBrush[] opacitySteps,
        Rect dst,
        double opacity)
    {
        var step = ServerRackRenderCache.QuantizeOpacity(opacity);
        if (step <= 0)
        {
            return;
        }
        if (step >= ServerRackRenderCache.OpacitySteps)
        {
            var src = new Rect(0, 0, bitmap.PixelSize.Width, bitmap.PixelSize.Height);
            context.DrawImage(bitmap, src, dst);
            return;
        }
        using (context.PushTransform(Matrix.CreateTranslation(dst.X, dst.Y)))
        {
            context.FillRectangle(opacitySteps[step], new Rect(0, 0, dst.Width, dst.Height));
        }
    }

    private RenderTargetBitmap? EnsureChassisLayer(Rect rackRect, ServerRackRenderCache cache, out Rect chassisBounds)
    {
        chassisBounds = new Rect(rackRect.X - 2.0, rackRect.Y - 2.0, rackRect.Width + 4.0, rackRect.Height + 22.0);
        if (_rtbUnsupported || chassisBounds.Width <= 0 || chassisBounds.Height <= 0)
        {
            return null;
        }

        var scaling = GetRenderScaling();
        var pixelW = Math.Max(1, (int)Math.Ceiling(chassisBounds.Width * scaling));
        var pixelH = Math.Max(1, (int)Math.Ceiling(chassisBounds.Height * scaling));
        var key = new ChassisCacheKey(
            pixelW,
            pixelH,
            (int)Math.Round(scaling * 100.0),
            _paletteVersion,
            (int)Math.Round(_rackLeft * 2.0),
            (int)Math.Round(_rackWidth * 2.0),
            (int)Math.Round(_wellHeight * 2.0));

        if (_chassisLayer is not null && _chassisCacheKey == key)
        {
            return _chassisLayer;
        }

        RenderTargetBitmap bitmap;
        try
        {
            // Use 96 DPI with explicit scale transform to avoid Avalonia.Skia's non-96-DPI _postTransform quirk.
            bitmap = new RenderTargetBitmap(new PixelSize(pixelW, pixelH), new Vector(96, 96));
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or NotImplementedException)
        {
            _rtbUnsupported = true;
            return null;
        }

        using (var ctx = bitmap.CreateDrawingContext())
        using (ctx.PushTransform(Matrix.CreateTranslation(-chassisBounds.X, -chassisBounds.Y) * Matrix.CreateScale(scaling, scaling)))
        {
            DrawFloorShadow(ctx, rackRect, cache);
            DrawChassisFrame(ctx, rackRect, cache);
            DrawPlinthAndFeet(ctx, rackRect, cache);
            DrawWellAndMountHoles(ctx, cache);
        }

        _chassisLayer?.Dispose();
        _chassisLayer = bitmap;
        _chassisCacheKey = key;
        return bitmap;
    }

    private void DrawFloorShadow(DrawingContext context, Rect rackRect, ServerRackRenderCache cache)
    {
        var shadowRect = new Rect(
            rackRect.X + rackRect.Width * 0.06,
            rackRect.Bottom,
            rackRect.Width * 0.88,
            18.0);
        var alpha = _palette.Floor.A / 255.0;
        if (alpha <= 0.005)
        {
            return;
        }
        DrawSpriteWithOpacity(context, cache.Textures.SoftShadowTop, cache.Textures.SoftShadowTopSteps, shadowRect, alpha);
    }

    private void DrawChassisFrame(DrawingContext context, Rect rackRect, ServerRackRenderCache cache)
    {
        var rounded = new RoundedRect(rackRect, new CornerRadius(12, 12, 5, 5));
        context.DrawRectangle(cache.ChassisBaseGrad, null, rounded);

        using (context.PushClip(rounded))
        {
            context.FillRectangle(cache.Textures.PowderTileBrush, rackRect);
            context.FillRectangle(cache.ChassisSideGrad, rackRect);
            context.FillRectangle(cache.ChassisTopLineBrush, new Rect(rackRect.X, rackRect.Y, rackRect.Width, 1.0));
        }

        context.DrawRectangle(null, cache.ChassisBorderPen, rounded);

        if (_topVentDotsGeo is not null)
        {
            context.DrawGeometry(cache.TopVentDotBrush, null, _topVentDotsGeo);
        }
    }

    private void DrawPlinthAndFeet(DrawingContext context, Rect rackRect, ServerRackRenderCache cache)
    {
        var footRadii = new CornerRadius(0, 0, 3, 3);
        context.DrawRectangle(cache.FootBrush, null, new RoundedRect(new Rect(rackRect.X + 18.0, rackRect.Bottom - 1.0, 26.0, 6.0), footRadii));
        context.DrawRectangle(cache.FootBrush, null, new RoundedRect(new Rect(rackRect.Right - 18.0 - 26.0, rackRect.Bottom - 1.0, 26.0, 6.0), footRadii));

        var plinthRect = new Rect(rackRect.X, rackRect.Bottom - PlinthHeight, rackRect.Width, PlinthHeight);
        var plinthRounded = new RoundedRect(plinthRect, new CornerRadius(0, 0, 5, 5));
        context.DrawRectangle(cache.FrameLoBrush, null, plinthRounded);

        using (context.PushClip(plinthRounded))
        {
            context.FillRectangle(cache.PlinthTopShadowGrad, plinthRect);
            context.FillRectangle(cache.PlinthTopLineBrush, new Rect(plinthRect.X, plinthRect.Y, plinthRect.Width, 1.0));
        }
    }

    private void DrawWellAndMountHoles(DrawingContext context, ServerRackRenderCache cache)
    {
        var wellRect = new Rect(_wellLeft, _wellTop, _wellWidth, _wellHeight);
        var wellRounded = new RoundedRect(wellRect, 2.0);
        context.DrawRectangle(cache.CavityBrush, cache.WellBorderPen, wellRounded);

        using (context.PushClip(wellRounded))
        {
            context.FillRectangle(cache.CavityTopShadowGrad, new Rect(wellRect.X, wellRect.Y, wellRect.Width, 6.0));
        }

        if (_mountHolesGeo is not null)
        {
            context.DrawGeometry(cache.MountHoleBrush, null, _mountHolesGeo);
        }
        if (_mountHoleRimsGeo is not null)
        {
            context.DrawGeometry(cache.MountHoleRimBrush, null, _mountHoleRimsGeo);
        }
    }

    private void DrawUnit(DrawingContext context, ServerRackUnitState st, ServerRackRenderCache cache, ServerRackTextureSet textures, bool reduced, double restartSec)
    {
        var d = st.S;
        var u = ServerRackMath.Clamp(d, 0.0, 1.4);
        var dy = d * _lidDepth + 2.2 * st.Hover * (1.0 - 0.6 * u) + 2.0 * st.Pop;
        var scale = 1.0 + 0.026 * u + 0.005 * st.Hover - 0.008 * st.Press + 0.014 * st.Pop;
        var unitAlpha = st.Fade < 1.0 ? 0.3 + 0.7 * st.Fade : 1.0;

        using var opacityPush = unitAlpha < 0.995 ? context.PushOpacity(unitAlpha) : default;

        // 1. Slot: telescopic rails + sliding lid + telemetry glass display
        if (d > 0.0005 || dy > 0.25)
        {
            DrawSlotAndLid(context, st, cache, textures, dy, u, reduced, restartSec);
        }

        // 2. Drawer faceplate
        var restFace = new Rect(_wellLeft, _wellTop + st.Top, _wellWidth, Math.Max(0, st.Height - 1.0));
        var hasTransform = Math.Abs(dy) > 1e-3 || Math.Abs(scale - 1.0) > 1e-4;
        var drawerMatrix = Matrix.Identity;
        if (hasTransform)
        {
            var cx = restFace.X + restFace.Width * 0.5;
            var cy = restFace.Y + restFace.Height * 0.5;
            drawerMatrix = Matrix.CreateTranslation(-cx, -cy)
                * Matrix.CreateScale(scale, scale)
                * Matrix.CreateTranslation(cx, cy + dy);
        }

        using (hasTransform ? context.PushTransform(drawerMatrix) : default)
        {
            if (u > 0.005)
            {
                var dropRect = new Rect(
                    restFace.X + restFace.Width * 0.03,
                    restFace.Bottom - 5.0 + 5.0 * u,
                    restFace.Width * 0.94,
                    24.0 * (0.45 + u));
                var dropAlpha = (_palette.Drop.A / 255.0) * ServerRackMath.Clamp(u);
                if (dropAlpha > 0.005)
                {
                    DrawSpriteWithOpacity(context, textures.SoftShadowTop, textures.SoftShadowTopSteps, dropRect, dropAlpha);
                }
            }

            DrawFaceplate(context, st, restFace, cache, textures, u, reduced, restartSec);
        }

        // 3. Keyboard focus ring (only when :focus-visible)
        if (_focusedVisible && _focusedTarget is not null && string.Equals(_focusedTarget.UnitId, st.Id, StringComparison.Ordinal))
        {
            if (_focusedTarget.Kind == ServerRackTargetKind.Unit)
            {
                using (hasTransform ? context.PushTransform(drawerMatrix) : default)
                {
                    context.DrawRectangle(null, cache.FocusRingPen, new RoundedRect(restFace.Inflate(2.0), 5.0));
                }
            }
            else if (_focusedTarget.Kind == ServerRackTargetKind.PowerButton)
            {
                using (hasTransform ? context.PushTransform(drawerMatrix) : default)
                {
                    var pw = st.Size == 2 ? 20.0 : 16.0;
                    var px = restFace.X + _earWidth + _colGap + pw * 0.5;
                    var py = restFace.Y + restFace.Height * 0.5;
                    context.DrawEllipse(null, cache.FocusRingPen, new Point(px, py), pw * 0.5 + 3.0, pw * 0.5 + 3.0);
                }
            }
        }
    }

    private RenderTargetBitmap? EnsureUnitFaceplateBase(
        ServerRackUnitState st,
        Size faceSize,
        ServerRackRenderCache cache,
        ServerRackTextureSet textures,
        double readoutW,
        bool compact480,
        bool compact380,
        double labelStartX,
        double labelW,
        double nameFontSize,
        bool showRole,
        double midX,
        double midW,
        double healthLedX,
        double actLedX)
    {
        if (_rtbUnsupported || faceSize.Width <= 0 || faceSize.Height <= 0)
        {
            return null;
        }

        var scaling = GetRenderScaling();
        var pixelW = Math.Max(1, (int)Math.Ceiling(faceSize.Width * scaling));
        var pixelH = Math.Max(1, (int)Math.Ceiling(faceSize.Height * scaling));
        var key = new FaceplateCacheKey(
            pixelW,
            pixelH,
            (int)Math.Round(scaling * 100.0),
            _paletteVersion,
            _fontVersion,
            (int)Math.Round(readoutW * 2.0),
            st.Unit.Name,
            st.Unit.Role,
            st.Kind,
            st.Size,
            compact480,
            compact380,
            (int)Math.Round(st.ScrewBase * 10.0));

        if (_faceplateCache.TryGetValue(st.Id, out var existing) && existing.Key == key)
        {
            return existing.Bitmap;
        }

        RenderTargetBitmap bitmap;
        try
        {
            bitmap = new RenderTargetBitmap(new PixelSize(pixelW, pixelH), new Vector(96, 96));
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or NotImplementedException)
        {
            _rtbUnsupported = true;
            return null;
        }

        var localFace = new Rect(0, 0, faceSize.Width, faceSize.Height);
        var localRounded = new RoundedRect(localFace, 3.0);
        var srcBrushed = new Rect(0, 0, textures.BrushedMetal.PixelSize.Width, textures.BrushedMetal.PixelSize.Height);
        var sockSrc = new Rect(0, 0, textures.LedSocket.PixelSize.Width, textures.LedSocket.PixelSize.Height);
        var cy = localFace.Height * 0.5;

        using (var ctx = bitmap.CreateDrawingContext())
        using (ctx.PushTransform(Matrix.CreateScale(scaling, scaling)))
        using (ctx.PushClip(localRounded))
        {
            ctx.DrawImage(textures.BrushedMetal, srcBrushed, localFace);
            DrawRackEar(ctx, st, new Rect(0, 0, _earWidth, localFace.Height), isEnd: false, cache, textures, screwDeltaOverride: 0.0);
            DrawRackEar(ctx, st, new Rect(localFace.Width - _earWidth, 0, _earWidth, localFace.Height), isEnd: true, cache, textures, screwDeltaOverride: 0.0);

            ctx.DrawImage(textures.LedSocket, sockSrc, new Rect(healthLedX - 3.6, cy - 3.6, 7.2, 7.2));
            ctx.DrawImage(textures.LedSocket, sockSrc, new Rect(actLedX - 3.6, cy - 3.6, 7.2, 7.2));

            DrawFaceLabel(ctx, st, labelStartX, 0, localFace.Height, labelW, nameFontSize, showRole);

            if (midW > 10.0)
            {
                if (st.Kind == ServerRackUnitKind.Switch)
                {
                    DrawSwitchPortSockets(ctx, new Rect(midX, localFace.Height * 0.16, midW, localFace.Height * 0.68), cache);
                }
                else if (st.Kind == ServerRackUnitKind.Storage)
                {
                    DrawStorageDriveBays(ctx, new Rect(midX, localFace.Height * 0.10, midW, localFace.Height * 0.80), cache);
                }
                else if (st.Size != 2 && !compact380)
                {
                    DrawVentSlots(ctx, new Rect(midX, localFace.Height * 0.22, midW, localFace.Height * 0.56), cache);
                }
            }

            ctx.FillRectangle(cache.BevelHiBrush, new Rect(0, 0, localFace.Width, 1.0));
            ctx.FillRectangle(cache.BevelLoBrush, new Rect(0, localFace.Height - 1.0, localFace.Width, 1.0));
            ctx.FillRectangle(cache.BevelSideBrush, new Rect(0, 0, 1.0, localFace.Height));
            ctx.FillRectangle(cache.BevelLoBrush, new Rect(localFace.Width - 1.0, 0, 1.0, localFace.Height));
        }

        if (existing is not null)
        {
            existing.Bitmap.Dispose();
            existing.Key = key;
            existing.Bitmap = bitmap;
        }
        else
        {
            _faceplateCache[st.Id] = new CachedUnitFaceplate { Key = key, Bitmap = bitmap };
        }
        return bitmap;
    }

    private void DrawFaceplate(
        DrawingContext context,
        ServerRackUnitState st,
        Rect face,
        ServerRackRenderCache cache,
        ServerRackTextureSet textures,
        double u,
        bool reduced,
        double restartSec)
    {
        var faceRounded = new RoundedRect(face, 3.0);
        var phase = st.GetRestartPhase(restartSec);
        var bootElapsed = phase == ServerRackRestartPhase.Boot ? st.RestartElapsed - 0.30 * restartSec : -1.0;
        var cpuNow = ServerRackMath.Clamp(ServerRackMath.SampleHead(st.Cpu, st.Phase));

        var compact480 = _containerWidth <= 480.0;
        var compact380 = _containerWidth <= 380.0;
        var pw = st.Size == 2 ? 20.0 : 16.0;
        var ctrlGap = compact380 ? 4.0 : 5.0;

        // Horizontal layout offsets relative to face.X
        var powerLocalX = _earWidth + _colGap;
        var healthLocalX = powerLocalX + pw + 3.0 + ctrlGap + 3.0;
        var actLocalX = healthLocalX + 3.0 + ctrlGap + 3.0;
        var labelLocalX = actLocalX + 3.0 + _colGap;

        var readoutMinW = compact480 ? 34.0 : (st.Size == 2 ? 46.0 : 40.0);
        var readoutPadX = compact480 ? 4.0 : 6.0;
        var (readoutText, readoutToneKind, readoutColor) = ComputeReadout(st, phase, cpuNow);
        var readoutTextLayout = string.IsNullOrEmpty(readoutText)
            ? null
            : GetTextLayout(readoutText, _typeXS, FontWeight.Medium, readoutColor, tabular: true);
        var readoutW = Math.Max(readoutMinW, (readoutTextLayout?.WidthIncludingTrailingWhitespace ?? 0) + 2.0 * readoutPadX);
        var readoutH = ServerRackMath.Clamp(face.Height * 0.55, 16.0, 22.0);
        var readoutX = face.Right - _earWidth - _colGap - readoutW;
        var readoutRect = new Rect(readoutX, face.Y + (face.Height - readoutH) * 0.5, readoutW, readoutH);

        var showRole = !string.IsNullOrWhiteSpace(st.Unit.Role) && (st.Size == 2 || !compact480);
        var nameFontSize = st.Size == 2 ? _typeSM : _typeXS;
        var nameFull = GetTextLayout(st.Unit.Name, nameFontSize, FontWeight.Medium, _palette.Ink);
        var roleFull = showRole ? GetTextLayout(st.Unit.Role!, _typeXS, FontWeight.Normal, _palette.InkSoft) : null;

        var rightBoundLocal = face.Width - _earWidth - _colGap - readoutW - _colGap;
        var availableForLabelAndMid = Math.Max(0, rightBoundLocal - labelLocalX);
        var desiredLabelW = Math.Max(nameFull.WidthIncludingTrailingWhitespace, roleFull?.WidthIncludingTrailingWhitespace ?? 0);
        var maxLabelW = compact380 && st.Kind == ServerRackUnitKind.Server && st.Size == 1
            ? availableForLabelAndMid
            : Math.Min(desiredLabelW, Math.Max(56.0, availableForLabelAndMid * 0.42));
        var labelW = Math.Min(desiredLabelW, maxLabelW);

        var midLocalX = labelLocalX + labelW + _colGap;
        var midW = rightBoundLocal - midLocalX;

        var faceBase = EnsureUnitFaceplateBase(
            st,
            face.Size,
            cache,
            textures,
            readoutW,
            compact480,
            compact380,
            labelLocalX,
            labelW,
            nameFontSize,
            showRole,
            midLocalX,
            midW,
            healthLocalX,
            actLocalX);

        if (faceBase is not null)
        {
            var basePx = faceBase.PixelSize;
            context.DrawImage(faceBase, new Rect(0, 0, basePx.Width, basePx.Height), face);
        }

        using (context.PushClip(faceRounded))
        {
            if (faceBase is null)
            {
                var srcBrushed = new Rect(0, 0, textures.BrushedMetal.PixelSize.Width, textures.BrushedMetal.PixelSize.Height);
                context.DrawImage(textures.BrushedMetal, srcBrushed, face);
            }

            // Moving vertical specular sheen (quantized ImmutableLinearGradientBrush, zero SaveLayer)
            var rowFrac = _wellHeight > 0 ? (st.Top + st.Height * 0.5) / _wellHeight : 0.5;
            var sheenW = 0.46 * face.Width;
            var sheenX = _light * face.Width * 1.25 - 0.125 * face.Width - sheenW * 0.5
                + (rowFrac - 0.5) * face.Width * 0.09
                + u * face.Width * 0.06;
            var sheenOpacity = ServerRackMath.Clamp(0.5 + (1.0 - rowFrac) * 0.22 + 0.3 * u + 0.25 * st.Hover + 0.5 * st.Pop);
            var sheenStep = ServerRackRenderCache.QuantizeOpacity(sheenOpacity);
            if (sheenStep > 0)
            {
                context.FillRectangle(cache.SpecularSheenGradSteps[sheenStep], new Rect(face.X + sheenX, face.Y, sheenW, face.Height));
            }

            // Redraw rack ears only on fallback or when thumbscrews are actively turned (open/opening drawer)
            if (faceBase is null || Math.Abs(st.Screw) > 0.05)
            {
                DrawRackEar(context, st, new Rect(face.X, face.Y, _earWidth, face.Height), isEnd: false, cache, textures);
                DrawRackEar(context, st, new Rect(face.Right - _earWidth, face.Y, _earWidth, face.Height), isEnd: true, cache, textures);
            }

            var powerCx = face.X + powerLocalX + pw * 0.5;
            var powerCy = face.Y + face.Height * 0.5;
            var ringLamp = bootElapsed >= 0.0 && !reduced ? ServerRackMath.SinPulse(bootElapsed / 0.20) : 0.0;
            var ringOpacity = ServerRackMath.Clamp(Math.Max(Math.Max(0.85 * st.Power, st.Ring), ringLamp));
            DrawPowerButton(context, st, powerCx, powerCy, pw, ringOpacity, cache, textures);

            // Health LED
            var (healthKind, healthOpacity) = ComputeHealthLed(st, phase, reduced);
            var healthLamp = bootElapsed >= 0.0 && !reduced ? ServerRackMath.SinPulse((bootElapsed - 0.035) / 0.20) : 0.0;
            var healthFinal = ServerRackMath.Clamp(Math.Max(healthOpacity, healthLamp));
            var waveBoost = 0.0;
            if (_waveActive && !reduced)
            {
                var dist = Math.Abs(st.Index - _waveOrigin);
                waveBoost = ServerRackMath.SinPulse((_waveTime - 0.07 * dist) / 0.45) * (dist == 0 ? 1.0 : 0.7);
            }
            var (healthSprite, healthSteps) = healthKind switch
            {
                1 => (textures.LedGlowWarn, textures.LedGlowWarnSteps),
                2 => (textures.LedGlowAct, textures.LedGlowActSteps),
                _ => (textures.LedGlowOk, textures.LedGlowOkSteps)
            };
            DrawLed(context, face.X + healthLocalX, powerCy, healthSprite, healthSteps, healthFinal, 1.0 + 0.9 * waveBoost, st.BloomElapsed, cache, textures, includeSocket: faceBase is null);

            // Activity LED
            var actBase = reduced
                ? (phase == ServerRackRestartPhase.Off ? 0.0 : (0.3 + 0.6 * cpuNow) * st.Power)
                : st.Act * st.Power;
            var actLamp = bootElapsed >= 0.0 && !reduced ? ServerRackMath.SinPulse((bootElapsed - 0.070) / 0.20) : 0.0;
            var actOpacity = ServerRackMath.Clamp(Math.Max(actBase, actLamp));
            DrawLed(context, face.X + actLocalX, powerCy, textures.LedGlowAct, textures.LedGlowActSteps, actOpacity, 1.0, -1.0, cache, textures, includeSocket: faceBase is null);

            // Right-aligned recessed LCD readout
            DrawReadout(context, readoutRect, readoutTextLayout, readoutToneKind, ServerRackMath.Clamp(0.2 + 0.8 * st.Power), cache);

            if (faceBase is null)
            {
                DrawFaceLabel(context, st, face.X + labelLocalX, face.Y, face.Height, labelW, nameFontSize, showRole);
            }

            // Middle hardware graphic (dynamic parts only when faceBase is cached)
            var midX = face.X + midLocalX;
            if (midW > 10.0)
            {
                if (st.Kind == ServerRackUnitKind.Switch)
                {
                    var switchRect = new Rect(midX, face.Y + face.Height * 0.16, midW, face.Height * 0.68);
                    if (faceBase is null)
                    {
                        DrawSwitchPortSockets(context, switchRect, cache);
                    }
                    DrawSwitchPortLeds(context, st, switchRect, reduced, bootElapsed, cache);
                }
                else if (st.Kind == ServerRackUnitKind.Storage)
                {
                    var storageRect = new Rect(midX, face.Y + face.Height * 0.10, midW, face.Height * 0.80);
                    if (faceBase is null)
                    {
                        DrawStorageDriveBays(context, storageRect, cache);
                    }
                    DrawStorageDriveLeds(context, st, storageRect, reduced, bootElapsed, cache);
                }
                else if (st.Size == 2)
                {
                    DrawFanGrille(context, st, new Rect(midX, face.Y + face.Height * 0.12, midW, face.Height * 0.76), cache, textures, reduced);
                }
                else if (faceBase is null && !compact380)
                {
                    DrawVentSlots(context, new Rect(midX, face.Y + face.Height * 0.22, midW, face.Height * 0.56), cache);
                }
            }

            if (faceBase is null)
            {
                // Inset faceplate bevels
                context.FillRectangle(cache.BevelHiBrush, new Rect(face.X, face.Y, face.Width, 1.0));
                context.FillRectangle(cache.BevelLoBrush, new Rect(face.X, face.Bottom - 1.0, face.Width, 1.0));
                context.FillRectangle(cache.BevelSideBrush, new Rect(face.X, face.Y, 1.0, face.Height));
                context.FillRectangle(cache.BevelLoBrush, new Rect(face.Right - 1.0, face.Y, 1.0, face.Height));
            }

            // Recovery celebration light sweep glint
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

                var gStep = ServerRackRenderCache.QuantizeOpacity(gAlpha);
                if (gStep > 0)
                {
                    var glintW = face.Width * 0.38;
                    var tx = (-1.10 + 3.90 * gp) * glintW;
                    var glintH = face.Height * 1.4;
                    var skewRad = -18.0 * Math.PI / 180.0;
                    var skewMatrix = new Matrix(1, 0, Math.Tan(skewRad), 1, face.X + tx, face.Y - face.Height * 0.2);

                    using (context.PushTransform(skewMatrix))
                    {
                        context.FillRectangle(cache.GlintSweepGradSteps[gStep], new Rect(0, 0, glintW, glintH));
                    }
                }
            }
        }
    }

    private void DrawRackEar(
        DrawingContext context,
        ServerRackUnitState st,
        Rect earRect,
        bool isEnd,
        ServerRackRenderCache cache,
        ServerRackTextureSet textures,
        double? screwDeltaOverride = null)
    {
        context.FillRectangle(isEnd ? cache.EarEndGrad : cache.EarStartGrad, earRect);

        if (!isEnd)
        {
            context.FillRectangle(cache.CreaseLoBrush, new Rect(earRect.Right - 1.0, earRect.Y, 1.0, earRect.Height));
            context.FillRectangle(cache.CreaseHiBrush, new Rect(earRect.Right - 2.0, earRect.Y, 1.0, earRect.Height));
        }
        else
        {
            context.FillRectangle(cache.CreaseLoBrush, new Rect(earRect.X, earRect.Y, 1.0, earRect.Height));
            context.FillRectangle(cache.CreaseHiBrush, new Rect(earRect.X + 1.0, earRect.Y, 1.0, earRect.Height));
        }

        var cx = earRect.X + earRect.Width * 0.5;
        if (st.Size == 2)
        {
            var handleH = earRect.Height * 0.36;
            var freeSpace = Math.Max(0, earRect.Height - 2.0 * _screwSize - handleH);
            var gap = freeSpace / 4.0;
            var topScrewCy = earRect.Y + gap + _screwSize * 0.5;
            var handleTop = earRect.Y + 2.0 * gap + _screwSize;
            var botScrewCy = handleTop + handleH + gap + _screwSize * 0.5;

            DrawThumbscrew(context, st, isEnd ? 2 : 0, cx, topScrewCy, cache, textures, screwDeltaOverride);
            DrawPullHandle(context, new Rect(cx - _handleWidth * 0.5, handleTop, _handleWidth, handleH), cache);
            DrawThumbscrew(context, st, isEnd ? 3 : 1, cx, botScrewCy, cache, textures, screwDeltaOverride);
        }
        else
        {
            DrawThumbscrew(context, st, isEnd ? 1 : 0, cx, earRect.Y + earRect.Height * 0.5, cache, textures, screwDeltaOverride);
        }
    }

    private void DrawThumbscrew(
        DrawingContext context,
        ServerRackUnitState st,
        int screwIndex,
        double cx,
        double cy,
        ServerRackRenderCache cache,
        ServerRackTextureSet textures,
        double? screwDeltaOverride = null)
    {
        var r = _screwSize * 0.5;
        var dst = new Rect(cx - r, cy - r, _screwSize, _screwSize);
        context.DrawEllipse(cache.DropBlackBrush, null, new Point(cx, cy + 1.0), r + 0.5, r + 0.5);

        var angleDeg = st.ScrewBase + 67.0 * screwIndex + (screwDeltaOverride ?? st.Screw);
        var rot = Matrix.CreateTranslation(-cx, -cy) * Matrix.CreateRotation(angleDeg * Math.PI / 180.0) * Matrix.CreateTranslation(cx, cy);
        var headSrc = new Rect(0, 0, textures.ScrewHead.PixelSize.Width, textures.ScrewHead.PixelSize.Height);
        using (context.PushTransform(rot))
        {
            context.DrawImage(textures.ScrewHead, headSrc, dst);
        }

        // Fixed specular dome overlay (single pre-baked sprite instead of 2 RadialGradientBrushes!)
        var domeSrc = new Rect(0, 0, textures.ScrewDomeOverlay.PixelSize.Width, textures.ScrewDomeOverlay.PixelSize.Height);
        context.DrawImage(textures.ScrewDomeOverlay, domeSrc, dst);
    }

    private void DrawPullHandle(DrawingContext context, Rect rect, ServerRackRenderCache cache)
    {
        context.DrawRectangle(cache.HandleShadowBrush, null, new RoundedRect(rect.Translate(new Vector(0.8, 1.0)), 3.0));
        context.DrawRectangle(cache.HandleGrad, null, new RoundedRect(rect, 3.0));
    }

    private void DrawPowerButton(
        DrawingContext context,
        ServerRackUnitState st,
        double cx,
        double cy,
        double pw,
        double ringOpacity,
        ServerRackRenderCache cache,
        ServerRackTextureSet textures)
    {
        var r = pw * 0.5;
        var scale = st.PowerScale;
        var scaled = Math.Abs(scale - 1.0) > 0.002;
        var mat = scaled
            ? Matrix.CreateTranslation(-cx, -cy) * Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(cx, cy)
            : Matrix.Identity;

        using (scaled ? context.PushTransform(mat) : default)
        {
            if (ringOpacity > 0.01)
            {
                var ringHalf = (r + 3.5) / 0.68;
                DrawSpriteWithOpacity(
                    context,
                    textures.PowerRingGlow,
                    textures.PowerRingGlowSteps,
                    new Rect(cx - ringHalf, cy - ringHalf, ringHalf * 2.0, ringHalf * 2.0),
                    ringOpacity);
            }

            var capHalf = r / 0.80;
            var capSrc = new Rect(0, 0, textures.PowerButtonCap.PixelSize.Width, textures.PowerButtonCap.PixelSize.Height);
            context.DrawImage(textures.PowerButtonCap, capSrc, new Rect(cx - capHalf, cy - capHalf, capHalf * 2.0, capHalf * 2.0));

            var is2U = st.Size == 2;
            var iconSize = is2U ? 11.0 : 9.0;
            var iconScale = iconSize / 24.0;
            var iconPen = is2U
                ? (st.PowerHovered ? cache.PowerIcon2UHoverPen : cache.PowerIcon2UNormalPen)
                : (st.PowerHovered ? cache.PowerIcon1UHoverPen : cache.PowerIcon1UNormalPen);
            var iconMat = Matrix.CreateScale(iconScale, iconScale) * Matrix.CreateTranslation(cx - iconSize * 0.5, cy - iconSize * 0.5);
            using (context.PushTransform(iconMat))
            {
                context.DrawGeometry(null, iconPen, s_powerGlyph);
            }
        }
    }

    // Tone kind: 0 = ok, 1 = warn, 2 = boot/act
    private (int ToneKind, double Opacity) ComputeHealthLed(ServerRackUnitState st, ServerRackRestartPhase phase, bool reduced)
    {
        int toneKind;
        double opacity;
        if (phase == ServerRackRestartPhase.Shutdown)
        {
            toneKind = st.RestartWasError ? 1 : 0;
            opacity = st.Power;
        }
        else if (phase == ServerRackRestartPhase.Off)
        {
            toneKind = 0;
            opacity = 0.0;
        }
        else if (phase == ServerRackRestartPhase.Boot)
        {
            toneKind = 2;
            opacity = reduced || Math.Sin(st.RestartElapsed * Math.PI * 6.4) > 0.0 ? 1.0 : 0.12;
        }
        else if (st.Status == ServerRackUnitStatus.Error)
        {
            toneKind = 1;
            var pulse = 0.5 + 0.5 * Math.Cos(_simTime * Math.PI * 2.4);
            opacity = reduced ? 1.0 : 0.1 + 0.9 * pulse * pulse;
        }
        else
        {
            toneKind = 0;
            opacity = reduced ? 1.0 : 0.8 + 0.2 * (0.5 + 0.5 * Math.Sin(1.4 * _simTime + st.Index));
        }

        if (st.Jolt > 0.0 && !reduced)
        {
            opacity *= st.NextRandom() > 0.5 ? 1.0 : 0.15;
        }
        return (toneKind, opacity);
    }

    private void DrawLed(
        DrawingContext context,
        double cx,
        double cy,
        WriteableBitmap glowSprite,
        IImmutableBrush[] glowSteps,
        double opacity,
        double scale,
        double bloomElapsed,
        ServerRackRenderCache cache,
        ServerRackTextureSet textures,
        bool includeSocket = true)
    {
        if (includeSocket)
        {
            // Pre-baked dark socket sprite (single DrawImage)
            var sockSrc = new Rect(0, 0, textures.LedSocket.PixelSize.Width, textures.LedSocket.PixelSize.Height);
            context.DrawImage(textures.LedSocket, sockSrc, new Rect(cx - 3.6, cy - 3.6, 7.2, 7.2));
        }

        // Pre-baked 3-layer glow + dome sprite (quantized ImageBrush opacity, zero SaveLayer)
        if (opacity > 0.01)
        {
            var half = 13.0 * scale;
            DrawSpriteWithOpacity(context, glowSprite, glowSteps, new Rect(cx - half, cy - half, half * 2.0, half * 2.0), opacity);
        }

        // Recovery celebration bloom ring (quantized ImmutablePen opacity, zero SaveLayer)
        if (bloomElapsed >= 0.0 && bloomElapsed < 0.82)
        {
            var bp = ServerRackMath.CubicBezier(0.16, 1.0, 0.3, 1.0, bloomElapsed / 0.82);
            var br = 4.0 * (0.6 + 4.0 * bp);
            var ba = 0.95 * (1.0 - bp);
            var bStep = ServerRackRenderCache.QuantizeOpacity(ba);
            if (bStep > 0)
            {
                context.DrawEllipse(null, cache.BloomOuterPens[bStep], new Point(cx, cy), br, br);
                context.DrawEllipse(null, cache.BloomInnerPens[bStep], new Point(cx, cy), br, br);
            }
        }
    }

    private (string Text, int ToneKind, Color Color) ComputeReadout(ServerRackUnitState st, ServerRackRestartPhase phase, double cpuNow)
    {
        if (phase == ServerRackRestartPhase.Off || (phase == ServerRackRestartPhase.Shutdown && st.Power < 0.3))
        {
            return (string.Empty, 0, _palette.LcdOk);
        }
        if (phase == ServerRackRestartPhase.Boot)
        {
            return ("Boot", 2, _palette.LcdBoot);
        }
        if (st.Status == ServerRackUnitStatus.Error || (phase == ServerRackRestartPhase.Shutdown && st.RestartWasError))
        {
            return ("Fault", 1, _palette.LedWarn);
        }
        return (ServerRackMath.FormatPercent(cpuNow), 0, _palette.LcdOk);
    }

    private void DrawReadout(DrawingContext context, Rect rect, TextLayout? layout, int toneKind, double textOpacity, ServerRackRenderCache cache)
    {
        var rounded = new RoundedRect(rect, 4.0);
        context.DrawRectangle(null, cache.BevelHiPen075, new RoundedRect(rect.Translate(new Vector(0, 0.5)), 4.0));
        context.DrawRectangle(cache.ReadoutBgGrad, cache.ReadoutBorderPen, rounded);

        if (layout is not null && textOpacity > 0.01)
        {
            var tx = rect.X + (rect.Width - layout.WidthIncludingTrailingWhitespace) * 0.5;
            var ty = rect.Y + (rect.Height - layout.Height) * 0.5;
            var glow = toneKind switch
            {
                1 => cache.ReadoutGlowWarn,
                2 => cache.ReadoutGlowBoot,
                _ => cache.ReadoutGlowOk
            };
            using (context.PushClip(rounded))
            using (textOpacity < 0.995 ? context.PushOpacity(textOpacity) : default)
            {
                context.FillRectangle(glow, rect);
                layout.Draw(context, new Point(tx, ty));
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

    private void DrawVentSlots(DrawingContext context, Rect rect, ServerRackRenderCache cache)
    {
        if (rect.Width < 12.0)
        {
            return;
        }
        var key = ((int)Math.Round(rect.Width), (int)Math.Round(rect.Height));
        if (!_ventGeoCache.TryGetValue(key, out var pair))
        {
            var rowH = rect.Height * 0.42;
            var row2Y = rect.Height - rowH;
            var innerLeft = 4.0;
            var innerRight = rect.Width - 4.0;
            var holes = new StreamGeometry();
            var edges = new StreamGeometry();
            using (var hc = holes.Open())
            using (var ec = edges.Open())
            {
                for (var x = innerLeft; x + 3.2 <= innerRight; x += 6.0)
                {
                    AddTinyRect(hc, x, 0.0, 2.5, rowH);
                    AddTinyRect(ec, x + 2.5, 0.0, 0.7, rowH);
                }
                for (var x = innerLeft + 3.0; x + 3.2 <= innerRight; x += 6.0)
                {
                    AddTinyRect(hc, x, row2Y, 2.5, rowH);
                    AddTinyRect(ec, x + 2.5, row2Y, 0.7, rowH);
                }
            }
            pair = (holes, edges);
            _ventGeoCache[key] = pair;
        }

        using (context.PushTransform(Matrix.CreateTranslation(rect.X, rect.Y)))
        {
            context.DrawGeometry(cache.VentHoleBrush, null, pair.Holes);
            context.DrawGeometry(cache.VentEdgeBrush, null, pair.Edges);
        }
    }

    private void DrawFanGrille(
        DrawingContext context,
        ServerRackUnitState st,
        Rect rect,
        ServerRackRenderCache cache,
        ServerRackTextureSet textures,
        bool reduced)
    {
        var rounded = new RoundedRect(rect, 3.0);
        context.DrawRectangle(null, cache.BevelHiPen06, new RoundedRect(rect.Translate(new Vector(0, 0.5)), 3.0));
        context.DrawRectangle(cache.FanRecessGrad, null, rounded);

        using (context.PushClip(rounded))
        {
            var fanDia = rect.Height * 0.94;
            var fanR = fanDia * 0.5;
            var fanBmp = reduced ? textures.FanRotorCrisp : textures.FanRotorBlurred;
            var fanSrc = new Rect(0, 0, fanBmp.PixelSize.Width, fanBmp.PixelSize.Height);
            var cy = rect.Y + rect.Height * 0.5;
            var c1 = rect.X + rect.Width * 0.25;
            var c2 = rect.X + rect.Width * 0.75;
            var angleRad = st.FanAngle * Math.PI / 180.0;

            for (var f = 0; f < 2; f++)
            {
                var fcx = f == 0 ? c1 : c2;
                var rot = Matrix.CreateTranslation(-fcx, -cy)
                    * Matrix.CreateRotation(angleRad)
                    * Matrix.CreateTranslation(fcx, cy);
                using (context.PushTransform(rot))
                {
                    context.DrawImage(fanBmp, fanSrc, new Rect(fcx - fanR, cy - fanR, fanDia, fanDia));
                }
            }

            // Single tiled ImageBrush fill for hex mesh overlay
            context.FillRectangle(textures.HexGrilleTileBrush, rect);
        }

        context.DrawRectangle(null, cache.FanBorderPen, rounded);
    }

    private static void DrawSwitchPortSockets(DrawingContext context, Rect rect, ServerRackRenderCache cache)
    {
        const double gap = 3.0;
        var cols = Math.Max(1, (int)Math.Floor((rect.Width + gap) / (10.0 + gap)));
        cols = Math.Min(12, cols);
        var cellW = (rect.Width - (cols - 1) * gap) / cols;
        var cellH = (rect.Height - gap) * 0.5;
        if (cellW <= 2.0 || cellH <= 2.0)
        {
            return;
        }

        var totalVisible = Math.Min(ServerRackMath.SwitchPortCount, cols * 2);
        for (var i = 0; i < totalVisible; i++)
        {
            var r = i / cols;
            var c = i % cols;
            var px = rect.X + c * (cellW + gap);
            var py = rect.Y + r * (cellH + gap);

            context.FillRectangle(cache.BevelHiBrush, new Rect(px, py + cellH, cellW, 0.5));
            context.DrawRectangle(cache.SwitchPortBgGrad, null, new RoundedRect(new Rect(px, py, cellW, cellH), 1.5));
            context.FillRectangle(cache.SwitchTabBrush, new Rect(px + cellW * 0.30, py + cellH * 0.70, cellW * 0.40, cellH * 0.30));
        }
    }

    private static void DrawSwitchPortLeds(DrawingContext context, ServerRackUnitState st, Rect rect, bool reduced, double bootElapsed, ServerRackRenderCache cache)
    {
        const double gap = 3.0;
        var cols = Math.Max(1, (int)Math.Floor((rect.Width + gap) / (10.0 + gap)));
        cols = Math.Min(12, cols);
        var cellW = (rect.Width - (cols - 1) * gap) / cols;
        var cellH = (rect.Height - gap) * 0.5;
        if (cellW <= 2.0 || cellH <= 2.0)
        {
            return;
        }

        var totalVisible = Math.Min(ServerRackMath.SwitchPortCount, cols * 2);
        for (var i = 0; i < totalVisible; i++)
        {
            var plugged = !ServerRackMath.IsUnpluggedSwitchPort(i);
            var baseOp = plugged
                ? (reduced ? 0.6 : 0.26 + 0.74 * (i < st.Leds.Length ? st.Leds[i] : 0)) * st.Power
                : 0.0;
            var lampVal = bootElapsed >= 0.0 && !reduced ? ServerRackMath.SinPulse((bootElapsed - 0.035 * (3.0 + 0.35 * i)) / 0.20) : 0.0;
            var op = ServerRackMath.Clamp(Math.Max(baseOp, lampVal));
            var step = ServerRackRenderCache.QuantizeOpacity(op);
            if (step > 0)
            {
                var r = i / cols;
                var c = i % cols;
                var px = rect.X + c * (cellW + gap);
                var py = rect.Y + r * (cellH + gap);
                var ledRect = new Rect(px + 1.5, py + 1.5, 3.0, 2.0);
                context.DrawRectangle(cache.LedActHaloSteps[step], null, new RoundedRect(ledRect.Inflate(1.5), 2.0));
                context.DrawRectangle(cache.LedActSteps[step], null, new RoundedRect(ledRect, 1.0));
            }
        }
    }

    private void DrawStorageDriveBays(DrawingContext context, Rect rect, ServerRackRenderCache cache)
    {
        const int cols = 6;
        const int rows = 2;
        const double gap = 3.0;
        var cellW = (rect.Width - (cols - 1) * gap) / cols;
        var cellH = (rect.Height - (rows - 1) * gap) / rows;
        if (cellW <= 6.0 || cellH <= 6.0)
        {
            return;
        }

        // Batched mini-vent stripes across all 12 drives (1 DrawGeometry instead of ~60 FillRectangle calls!)
        var ventKey = ((int)Math.Round(rect.Width), (int)Math.Round(rect.Height));
        if (!_driveVentGeoCache.TryGetValue(ventKey, out var driveVents))
        {
            driveVents = new StreamGeometry();
            using (var gc = driveVents.Open())
            {
                for (var i = 0; i < ServerRackMath.StorageDriveCount; i++)
                {
                    var r = i / cols;
                    var c = i % cols;
                    var dx = c * (cellW + gap);
                    var dy = r * (cellH + gap);
                    var vx0 = dx + cellW * 0.16;
                    var vx1 = dx + cellW * 0.66;
                    var vy = dy + cellH * 0.5 - 1.5;
                    for (var vx = vx0; vx + 1.0 <= vx1; vx += 3.0)
                    {
                        AddTinyRect(gc, vx, vy, 1.0, 3.0);
                    }
                }
            }
            _driveVentGeoCache[ventKey] = driveVents;
        }

        for (var i = 0; i < ServerRackMath.StorageDriveCount; i++)
        {
            var r = i / cols;
            var c = i % cols;
            var dx = rect.X + c * (cellW + gap);
            var dy = rect.Y + r * (cellH + gap);

            context.FillRectangle(cache.BevelHiBrush, new Rect(dx, dy + cellH, cellW, 0.5));
            context.DrawRectangle(cache.DriveBgGrad, cache.DriveBorderPen, new RoundedRect(new Rect(dx, dy, cellW, cellH), 2.0));
            context.FillRectangle(cache.DriveTopHiliteBrush, new Rect(dx + 1.0, dy + 0.75, Math.Max(0, cellW - 2.0), 0.75));

            var lcx = dx + cellW * 0.88 - 1.5;
            var lcy = dy + cellH * 0.5;
            context.DrawEllipse(cache.DriveDarkSocketBrush, null, new Point(lcx, lcy), 1.5, 1.5);
        }

        using (context.PushTransform(Matrix.CreateTranslation(rect.X, rect.Y)))
        {
            context.DrawGeometry(cache.DriveVentDarkBrush, null, driveVents);
        }
    }

    private static void DrawStorageDriveLeds(DrawingContext context, ServerRackUnitState st, Rect rect, bool reduced, double bootElapsed, ServerRackRenderCache cache)
    {
        const int cols = 6;
        const int rows = 2;
        const double gap = 3.0;
        var cellW = (rect.Width - (cols - 1) * gap) / cols;
        var cellH = (rect.Height - (rows - 1) * gap) / rows;
        if (cellW <= 6.0 || cellH <= 6.0)
        {
            return;
        }

        for (var i = 0; i < ServerRackMath.StorageDriveCount; i++)
        {
            var baseOp = (reduced ? 0.6 : 0.16 + 0.84 * (i < st.Leds.Length ? st.Leds[i] : 0)) * st.Power;
            var lampVal = bootElapsed >= 0.0 && !reduced ? ServerRackMath.SinPulse((bootElapsed - 0.035 * (3.0 + 0.35 * i)) / 0.20) : 0.0;
            var op = ServerRackMath.Clamp(Math.Max(baseOp, lampVal));
            var step = ServerRackRenderCache.QuantizeOpacity(op);
            if (step > 0)
            {
                var r = i / cols;
                var c = i % cols;
                var dx = rect.X + c * (cellW + gap);
                var dy = rect.Y + r * (cellH + gap);
                var lcx = dx + cellW * 0.88 - 1.5;
                var lcy = dy + cellH * 0.5;
                context.DrawEllipse(cache.LedActHaloSteps[step], null, new Point(lcx, lcy), 3.2, 3.2);
                context.DrawEllipse(cache.LedActSteps[step], null, new Point(lcx, lcy), 1.5, 1.5);
            }
        }
    }

    private void DrawSlotAndLid(
        DrawingContext context,
        ServerRackUnitState st,
        ServerRackRenderCache cache,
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

            DrawTelescopicRailSide(context, slotRect, isEnd: false, lidOffsetY, midRailOffsetY, lidH, st.Click, cache);
            DrawTelescopicRailSide(context, slotRect, isEnd: true, lidOffsetY, midRailOffsetY, lidH, st.Click, cache);

            var lidX = slotRect.X + _earWidth - 1.0;
            var lidW = Math.Max(0, slotRect.Width - 2.0 * (_earWidth - 1.0));
            var lidRect = new Rect(lidX, slotRect.Y + lidOffsetY, lidW, lidH);
            DrawLid(context, st, lidRect, cache, textures, lidOffsetY, u, reduced, restartSec);

            var mouthOp = ServerRackMath.Clamp(5.0 * st.S);
            var mouthStep = ServerRackRenderCache.QuantizeOpacity(mouthOp);
            if (mouthStep > 0)
            {
                context.FillRectangle(cache.MouthShadowGradSteps[mouthStep], new Rect(slotRect.X, slotRect.Y, slotRect.Width, 18.0));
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
        double latchFlash,
        ServerRackRenderCache cache)
    {
        var chX = isEnd ? slotRect.Right - _earWidth : slotRect.X;
        context.FillRectangle(isEnd ? cache.RailChannelEndGrad : cache.RailChannelStartGrad, new Rect(chX, slotRect.Y + lidOffsetY, _earWidth, railH));

        var midW = _earWidth * 0.66;
        var midX = isEnd ? slotRect.Right - _earWidth * 0.10 - midW : slotRect.X + _earWidth * 0.10;
        var midRect = new Rect(midX, slotRect.Y + midRailOffsetY, midW, railH);
        context.DrawRectangle(cache.RailMiddleGrad, cache.RailMidBorderPen, new RoundedRect(midRect, 1.0));

        // Ball bearings every 7px down middle rail (only visible portion)
        var ballCx = midRect.X + midRect.Width * 0.5;
        var visTop = Math.Max(midRect.Y + 3.5, slotRect.Y - 4.0);
        var visBot = Math.Min(midRect.Bottom - 6.0, slotRect.Bottom);
        var startBall = midRect.Y + Math.Ceiling((visTop - midRect.Y) / 7.0) * 7.0;
        for (var by = startBall; by <= visBot; by += 7.0)
        {
            context.FillRectangle(cache.RailBallRingBrush, new Rect(ballCx - 1.5, by - 1.5, 3.0, 3.0));
            context.FillRectangle(cache.RailBallCoreBrush, new Rect(ballCx - 1.0, by - 1.0, 2.0, 2.0));
        }

        context.FillRectangle(cache.RailBumperBrush, new Rect(midRect.X, midRect.Bottom - 4.0, midRect.Width, 4.0));
        var latchStep = ServerRackRenderCache.QuantizeOpacity(latchFlash);
        if (latchStep > 0)
        {
            var capRect = new Rect(midRect.X - 1.0, midRect.Bottom - 5.0, midRect.Width + 2.0, 5.0);
            context.DrawRectangle(cache.RailLatchGlowSteps[latchStep], null, new RoundedRect(capRect.Inflate(2.5), 2.5));
            context.DrawRectangle(cache.RailLatchSteps[latchStep], null, new RoundedRect(capRect, 1.0));
        }

        var inW = _earWidth * 0.32;
        var inX = isEnd ? slotRect.Right - _earWidth * 0.62 - inW : slotRect.X + _earWidth * 0.62;
        context.DrawRectangle(cache.RailInnerGrad, cache.RailInBorderPen, new RoundedRect(new Rect(inX, slotRect.Y + lidOffsetY, inW, railH), 1.0));
    }

    private void DrawLid(
        DrawingContext context,
        ServerRackUnitState st,
        Rect lidRect,
        ServerRackRenderCache cache,
        ServerRackTextureSet textures,
        double lidOffsetY,
        double u,
        bool reduced,
        double restartSec)
    {
        var lidRounded = new RoundedRect(lidRect, new CornerRadius(3, 3, 0, 0));
        var srcBrushed = new Rect(0, 0, textures.BrushedMetal.PixelSize.Width, textures.BrushedMetal.PixelSize.Height);

        using (context.PushClip(lidRounded))
        {
            context.DrawImage(textures.BrushedMetal, srcBrushed, lidRect);
            context.FillRectangle(cache.LidDepthShadeGrad, lidRect);

            var lidSheenY = 0.3 * _lidDepth - lidOffsetY - 40.0;
            var lidSheenOp = ServerRackMath.Clamp(0.45 + Math.Min(0.55, 0.25 * Math.Abs(st.V)));
            var lidSheenStep = ServerRackRenderCache.QuantizeOpacity(lidSheenOp);
            if (lidSheenStep > 0)
            {
                context.FillRectangle(cache.LidSheenGradSteps[lidSheenStep], new Rect(lidRect.X, lidRect.Y + lidSheenY, lidRect.Width, 80.0));
            }

            // Cached lid vent perforations (1 DrawGeometry instead of ~30 DrawEllipse calls!)
            var panelH = _lidDepth - 22.0;
            if (_lidVentDotsGeo is null || Math.Abs(_lidVentDotsWidth - lidRect.Width) > 0.5)
            {
                _lidVentDotsWidth = lidRect.Width;
                var dots = new StreamGeometry();
                using (var gc = dots.Open())
                {
                    for (var dx = lidRect.Width * 0.24 + 1.5; dx <= lidRect.Width * 0.76 - 1.5; dx += 7.0)
                    {
                        AddTinyRect(gc, dx - 1.2, -1.2, 2.4, 2.4);
                    }
                }
                _lidVentDotsGeo = dots;
            }
            var dotCy = lidRect.Bottom - panelH - 13.5;
            using (context.PushTransform(Matrix.CreateTranslation(lidRect.X, dotCy)))
            {
                context.DrawGeometry(cache.LidVentDotBrush, null, _lidVentDotsGeo);
            }

            context.FillRectangle(cache.BevelHiBrush, new Rect(lidRect.X, lidRect.Y, 1.0, lidRect.Height));
            context.FillRectangle(cache.BevelLoBrush, new Rect(lidRect.Right - 1.0, lidRect.Y, 1.0, lidRect.Height));

            var panelRect = new Rect(lidRect.X + 6.0, lidRect.Bottom - 6.0 - panelH, Math.Max(0, lidRect.Width - 12.0), panelH);
            DrawLidDisplayPanel(context, st, panelRect, u, reduced, restartSec, cache);
        }
    }

    private void DrawLidDisplayPanel(
        DrawingContext context,
        ServerRackUnitState st,
        Rect panelRect,
        double u,
        bool reduced,
        double restartSec,
        ServerRackRenderCache cache)
    {
        if (panelRect.Width <= 16.0 || panelRect.Height <= 16.0)
        {
            return;
        }

        var panelRounded = new RoundedRect(panelRect, 10.0);
        context.DrawRectangle(null, cache.BevelHiPen10, new RoundedRect(panelRect.Translate(new Vector(0, 1.0)), 10.0));
        context.DrawRectangle(cache.PanelBgGrad, cache.PanelBorderPen, panelRounded);

        var glassInk = Oklch.ToColor(0.96, 0, 0);
        var glassMuted = Oklch.ToColor(0.72, 0, 0);
        var isError = st.Status == ServerRackUnitStatus.Error;
        var isRestarting = st.Status == ServerRackUnitStatus.Restarting;
        var compact480 = _containerWidth <= 480.0;
        var wide640 = _containerWidth >= 640.0;

        using (context.PushClip(panelRounded))
        {
            context.FillRectangle(cache.GlassRimBrush, new Rect(panelRect.X, panelRect.Y, panelRect.Width, 1.0));

            var glassRect = new Rect(
                panelRect.X - panelRect.Width * 0.10,
                panelRect.Y - panelRect.Height * 0.30 - 26.0 * u,
                panelRect.Width * 1.20,
                panelRect.Height * 1.20);
            context.FillRectangle(cache.GlassReflectionGrad, glassRect);

            if (st.IsRestarting)
            {
                var prog = ServerRackMath.Clamp(st.RestartElapsed / restartSec);
                var barW = Math.Max(0, panelRect.Width - 24.0) * prog;
                context.DrawRectangle(
                    cache.SparkBrush,
                    null,
                    new RoundedRect(new Rect(panelRect.X + 12.0, panelRect.Y, barW, 2.0), new CornerRadius(0, 0, 2, 2)));
            }

            var padX = compact480 ? 10.0 : 12.0;
            var padY = compact480 ? 8.0 : 10.0;
            var rowGap = compact480 ? 6.0 : 8.0;

            var wake = reduced ? 1.0 : ServerRackMath.EaseOutCubic(2.2 * st.Chart);
            var wakeOp = 0.15 + 0.85 * wake;
            var wakeDy = wake >= 1.0 ? 0.0 : (1.0 - wake) * 5.0;
            var topRowRect = new Rect(panelRect.X + padX, panelRect.Y + padY, Math.Max(0, panelRect.Width - 2.0 * padX), 28.0);

            using (wakeOp < 0.995 ? context.PushOpacity(wakeOp) : default)
            using (Math.Abs(wakeDy) > 0.01 ? context.PushTransform(Matrix.CreateTranslation(0, wakeDy)) : default)
            {
                var btnW = compact480 ? 96.0 : 108.0;
                var btnRect = new Rect(topRowRect.Right - btnW, topRowRect.Y, btnW, 28.0);
                DrawLidCycleButton(context, st, btnRect, isError, isRestarting, glassInk, glassMuted, reduced, cache);

                var noteMaxW = Math.Max(0, btnRect.X - topRowRect.X - 10.0);
                var phase = st.GetRestartPhase(restartSec);
                var noteText = phase == ServerRackRestartPhase.Boot
                    ? "Booting"
                    : phase != ServerRackRestartPhase.None
                        ? "Shutting down"
                        : isError
                            ? st.Issue
                            : st.GetCachedUptime(_clock - st.UpStart);

                var noteTextColor = isError ? glassInk : glassMuted;
                var noteGlyph = isError ? s_warnGlyph : isRestarting ? s_cycleGlyph : s_okGlyph;
                var iconPen = isError ? cache.NoteWarnIconPen : isRestarting ? cache.NoteBusyIconPen : cache.NoteOkIconPen;

                var iconY = topRowRect.Y + (28.0 - 16.0) * 0.5;
                const double iconScale = 16.0 / 24.0;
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

            var metricsTop = topRowRect.Bottom + rowGap;
            var metricsH = Math.Max(0, panelRect.Bottom - padY - metricsTop);
            var metricsRect = new Rect(panelRect.X + padX, metricsTop, Math.Max(0, panelRect.Width - 2.0 * padX), metricsH);
            DrawMetricsGrid(context, st, metricsRect, isError, glassInk, glassMuted, compact480, wide640, reduced, cache);
        }

        if (_focusedVisible && _focusedTarget is not null &&
            _focusedTarget.Kind == ServerRackTargetKind.LidCycleButton &&
            string.Equals(_focusedTarget.UnitId, st.Id, StringComparison.Ordinal))
        {
            var padX = compact480 ? 10.0 : 12.0;
            var padY = compact480 ? 8.0 : 10.0;
            var btnW = compact480 ? 96.0 : 108.0;
            var btnRect = new Rect(panelRect.Right - padX - btnW, panelRect.Y + padY, btnW, 28.0).Inflate(2.0);
            context.DrawRectangle(null, cache.FocusRingPen, new RoundedRect(btnRect, 16.0));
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
        bool reduced,
        ServerRackRenderCache cache)
    {
        var scale = st.CycleScale;
        var scaled = Math.Abs(scale - 1.0) > 0.002;
        var mat = scaled
            ? Matrix.CreateTranslation(-(btnRect.X + btnRect.Width * 0.5), -(btnRect.Y + btnRect.Height * 0.5))
              * Matrix.CreateScale(scale, scale)
              * Matrix.CreateTranslation(btnRect.X + btnRect.Width * 0.5, btnRect.Y + btnRect.Height * 0.5)
            : Matrix.Identity;

        using (scaled ? context.PushTransform(mat) : default)
        {
            var rounded = new RoundedRect(btnRect, 14.0);
            IBrush bg;
            Color fg;
            IPen? border;
            IPen iconPen;
            if (isError)
            {
                bg = st.CycleHovered ? cache.CycleBgWarnHover : cache.CycleBgWarn;
                fg = Oklch.ToColor(0.18, 0, 0);
                border = null;
                iconPen = cache.CycleWarnIconPen;
            }
            else
            {
                bg = !isRestarting && st.CycleHovered ? cache.CycleBgHover : cache.CycleBgNormal;
                fg = isRestarting ? glassMuted : glassInk;
                border = cache.CycleBorderPen;
                iconPen = isRestarting ? cache.CycleBusyIconPen : cache.CycleNormalIconPen;
            }

            context.DrawRectangle(bg, border, rounded);

            var padL = _containerWidth <= 480.0 ? 8.0 : 10.0;
            var iconX = btnRect.X + padL;
            var iconY = btnRect.Y + (btnRect.Height - 14.0) * 0.5;
            const double iconScale = 14.0 / 24.0;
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

            var labelX = iconX + 20.0;
            for (var l = 0; l < 3; l++)
            {
                var p = st.CycleLabelProgress[l];
                if (p < 0.01)
                {
                    continue;
                }
                var layout = GetTextLayout(s_cycleLabels[l], _typeXS, FontWeight.Medium, fg);
                var ly = btnRect.Y + (btnRect.Height - layout.Height) * 0.5 + (1.0 - p) * 4.0;
                using (p < 0.995 ? context.PushOpacity(p) : default)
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
        bool compact480,
        bool wide640,
        bool reduced,
        ServerRackRenderCache cache)
    {
        if (rect.Width <= 30.0 || rect.Height <= 24.0)
        {
            return;
        }

        var colW = rect.Width / 3.0;
        var padInline = compact480 ? 7.0 : 10.0;
        var valFontSize = wide640 ? _typeBase : _typeSM;
        var phase = reduced ? 1.0 : st.Phase;

        var linePen = isError ? cache.SparkLineWarnPen : cache.SparkLineOkPen;
        var areaFill = isError ? cache.SparkAreaWarnGrad : cache.SparkAreaOkGrad;
        var dotFill = isError ? cache.SparkWarnBrush : cache.SparkBrush;
        var dotGlow = isError ? cache.DotGlowWarnGrad : cache.DotGlowOkGrad;

        var needRebuildGeometry = st.SparkDirty;
        var lastSparkH = st.LastSparkHeight;

        for (var i = 0; i < 3; i++)
        {
            var colX = rect.X + i * colW;
            if (i > 0)
            {
                context.FillRectangle(cache.GlassLineBrush, new Rect(colX, rect.Y, 1.0, rect.Height));
            }

            var leftPad = i == 0 ? 0.0 : padInline;
            var rightPad = i == 2 ? 0.0 : padInline;
            var innerX = colX + leftPad;
            var innerW = Math.Max(0, colW - leftPad - rightPad);

            var series = i == 0 ? st.Cpu : i == 1 ? st.Mem : st.Net;
            var maxVal = i == 2 ? st.Base.NetMax : 1.0;
            var reveal = reduced ? 1.0 : ServerRackMath.EaseOutCubic((st.Chart - 0.14 * i) / 0.72);
            var headVal = Math.Max(0.0, ServerRackMath.SampleHead(series, phase));
            var displayedText = i == 2
                ? st.GetCachedNetwork(headVal * reveal)
                : ServerRackMath.FormatPercent(headVal * reveal);

            var nameLay = GetTextLayout(s_metricLabels[i], _typeXS, FontWeight.Normal, glassMuted);
            var valLay = GetTextLayout(displayedText, valFontSize, FontWeight.Medium, glassInk, tabular: true);
            var headH = Math.Max(nameLay.Height, valLay.Height);
            nameLay.Draw(context, new Point(innerX, rect.Y + headH - nameLay.Height));
            valLay.Draw(context, new Point(innerX + Math.Max(nameLay.WidthIncludingTrailingWhitespace + 4.0, innerW - valLay.WidthIncludingTrailingWhitespace), rect.Y + headH - valLay.Height));

            var sparkY = rect.Y + headH + 6.0;
            var sparkH = Math.Max(22.0, rect.Bottom - sparkY);
            var sparkRect = new Rect(innerX, sparkY, innerW, sparkH);

            context.FillRectangle(cache.GlassLineBrush, new Rect(sparkRect.X, sparkRect.Bottom - 3.0, sparkRect.Width, 1.0));

            var revealW = Math.Max(0, sparkRect.Width - 5.0);
            var trackW = revealW * 35.0 / 34.0;
            if (trackW > 4.0)
            {
                if (needRebuildGeometry || st.SparkLines[i] is null || Math.Abs(st.LastSparkWidths[i] - trackW) > 0.5 || Math.Abs(st.LastSparkHeight - sparkH) > 0.5)
                {
                    ServerRackMath.BuildSparklineGeometries(series, maxVal, trackW, sparkH, out st.SparkLines[i], out st.SparkAreas[i]);
                    st.LastSparkWidths[i] = trackW;
                    lastSparkH = sparkH;
                }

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

                var dotScale = Math.Max(0.0, st.Dots[i]);
                if (dotScale > 0.01)
                {
                    var dotX = sparkRect.Right - 5.0;
                    var dotY = sparkRect.Y + (37.0 - 33.0 * ServerRackMath.Clamp(headVal / maxVal)) / 40.0 * sparkH;
                    var dr = 3.5 * dotScale;
                    context.DrawEllipse(dotGlow, null, new Point(dotX, dotY), dr + 6.5 * dotScale, dr + 6.5 * dotScale);
                    context.DrawEllipse(dotFill, cache.DotRimPen, new Point(dotX, dotY), dr, dr);
                }
            }
        }

        st.LastSparkHeight = lastSparkH;
        st.SparkDirty = false;
    }
}
