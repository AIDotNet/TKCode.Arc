using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Avalonia.Styling;
using TKCode.Arc.DesignTokens;

namespace TKCode.Arc;

internal sealed partial class GestureOnboardingStageSurface
{
    // Pre-parsed decorative vector shapes for procedural artwork.
    private static readonly Geometry s_postMountainBack = StreamGeometry.Parse("M 0 112 L 58 64 L 116 98 L 178 46 L 256 108 L 256 146 L 0 146 Z");
    private static readonly Geometry s_postMountainFront = StreamGeometry.Parse("M 0 128 L 76 86 L 146 116 L 210 76 L 256 118 L 256 146 L 0 146 Z");
    private static readonly Geometry s_albumWaveA = StreamGeometry.Parse("M 0 54 Q 26 32 52 46 T 94 42 L 94 74 L 0 74 Z");
    private static readonly Geometry s_albumWaveB = StreamGeometry.Parse("M 0 60 L 28 36 L 58 54 L 80 30 L 94 44 L 94 74 L 0 74 Z");

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0)
        {
            return;
        }
        EnsurePalette();
        EnsureTexts();

        // Hit-test the entire stage area cleanly.
        context.FillRectangle(Brushes.Transparent, new Rect(0, 0, w, h));

        var (scale, ox, oy) = ViewportTransform();
        var radiusFactor = _cornerFactor;

        using (context.PushClip(new Rect(0, 0, w, h)))
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(ox, oy)))
        {
            // Render visible slides within 1 position of _carouselPos (slides further away are skipped).
            for (var i = 0; i < _slides.Count; i++)
            {
                var dist = i - _carouselPos;
                var absDist = Math.Abs(dist);
                if (absDist > 1.08)
                {
                    continue;
                }
                if (absDist < 1e-4)
                {
                    RenderSlide(context, _slides[i], radiusFactor);
                    continue;
                }
                var slideOpacity = Math.Clamp(1 - (absDist * 0.65), 0, 1);
                var slideScale = 1 - (0.045 * Math.Min(1, absDist));
                var tx = dist * DesignWidth;
                var m = Matrix.CreateTranslation(-DesignWidth * 0.5, -DesignHeight * 0.5) *
                        Matrix.CreateScale(slideScale, slideScale) *
                        Matrix.CreateTranslation((DesignWidth * 0.5) + tx, DesignHeight * 0.5);

                using (slideOpacity < 0.999 ? context.PushOpacity(slideOpacity) : default(DrawingContext.PushedState?))
                using (context.PushTransform(m))
                {
                    RenderSlide(context, _slides[i], radiusFactor);
                }
            }

            // Render summary slide at index _slides.Count when near it.
            var summaryDist = _slides.Count - _carouselPos;
            var absSummaryDist = Math.Abs(summaryDist);
            if (absSummaryDist <= 1.08)
            {
                if (absSummaryDist < 1e-4)
                {
                    RenderSummaryStage(context, radiusFactor);
                }
                else
                {
                    var summaryOpacity = Math.Clamp(1 - (absSummaryDist * 0.65), 0, 1);
                    var summaryScale = 1 - (0.045 * Math.Min(1, absSummaryDist));
                    var tx = summaryDist * DesignWidth;
                    var m = Matrix.CreateTranslation(-DesignWidth * 0.5, -DesignHeight * 0.5) *
                            Matrix.CreateScale(summaryScale, summaryScale) *
                            Matrix.CreateTranslation((DesignWidth * 0.5) + tx, DesignHeight * 0.5);

                    using (summaryOpacity < 0.999 ? context.PushOpacity(summaryOpacity) : default(DrawingContext.PushedState?))
                    using (context.PushTransform(m))
                    {
                        RenderSummaryStage(context, radiusFactor);
                    }
                }
            }

            // Translucent animated coach overlay on the active slide.
            if (Owner is { IsCompleted: false } && _coachVis > 0.005 && Math.Abs(_targetSlideIndex - _carouselPos) < 0.35)
            {
                var settleFade = 1 - (Math.Abs(_targetSlideIndex - _carouselPos) / 0.35);
                RenderCoachOverlay(context, in _activeCoachPose, _coachVis * settleFade);
            }
        }
    }

    private double _cornerFactor = 1.0;
    private bool _rtbUnsupported;
    private int _cardShadowVersion;
    private readonly List<CachedCardShadow> _cardShadows = new(4);

    private readonly record struct CardShadowCacheKey(int WidthKey, int HeightKey, int RadiusKey, int ScaleKey, int ShadowVersion);

    private sealed class CachedCardShadow
    {
        public CardShadowCacheKey Key;
        public Rect LocalBounds;
        public required RenderTargetBitmap Bitmap;
    }

    private void DisposeCardShadowCache()
    {
        for (var i = 0; i < _cardShadows.Count; i++)
        {
            _cardShadows[i].Bitmap.Dispose();
        }
        _cardShadows.Clear();
    }

    private double GetRenderScaling()
    {
        var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
        return double.IsFinite(scaling) && scaling > 0.0 ? Math.Clamp(scaling, 0.5, 4.0) : 1.0;
    }

    private void DrawStageCardFrame(DrawingContext context, Rect cardRect, double cardR)
    {
        var shadows = CardShadow;
        if (shadows.Count > 0)
        {
            if (EnsureCardShadowLayer(cardRect.Size, cardR, shadows, out var localBounds) is { } layer)
            {
                var px = layer.PixelSize;
                var dst = new Rect(cardRect.X + localBounds.X, cardRect.Y + localBounds.Y, localBounds.Width, localBounds.Height);
                context.DrawImage(layer, new Rect(0, 0, px.Width, px.Height), dst);
                context.DrawRectangle(_palette.CardBrush, _palette.BorderPen, new RoundedRect(cardRect, cardR));
                return;
            }
            context.DrawRectangle(_palette.CardBrush, _palette.BorderPen, new RoundedRect(cardRect, cardR), shadows);
            return;
        }
        context.DrawRectangle(_palette.CardBrush, _palette.BorderPen, new RoundedRect(cardRect, cardR));
    }

    private RenderTargetBitmap? EnsureCardShadowLayer(Size cardSize, double cardR, BoxShadows shadows, out Rect localBounds)
    {
        var shapeRect = new Rect(0, 0, cardSize.Width, cardSize.Height);
        localBounds = shadows.TransformBounds(shapeRect).Inflate(4);
        if (_rtbUnsupported || localBounds.Width <= 0 || localBounds.Height <= 0)
        {
            return null;
        }
        var maxBlur = 0.0;
        for (var i = 0; i < shadows.Count; i++)
        {
            if (shadows[i].Blur > maxBlur)
            {
                maxBlur = shadows[i].Blur;
            }
        }
        var shadowScale = maxBlur >= 16 ? 0.5 : Math.Min(GetRenderScaling(), 1.0);
        var key = new CardShadowCacheKey(
            (int)Math.Round(cardSize.Width * 2.0),
            (int)Math.Round(cardSize.Height * 2.0),
            (int)Math.Round(cardR * 2.0),
            (int)Math.Round(shadowScale * 100.0),
            _cardShadowVersion);

        for (var i = 0; i < _cardShadows.Count; i++)
        {
            if (_cardShadows[i].Key == key)
            {
                localBounds = _cardShadows[i].LocalBounds;
                return _cardShadows[i].Bitmap;
            }
        }

        var pixelW = Math.Max(1, (int)Math.Ceiling(localBounds.Width * shadowScale));
        var pixelH = Math.Max(1, (int)Math.Ceiling(localBounds.Height * shadowScale));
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
        using (var ctx = bitmap.CreateDrawingContext())
        using (ctx.PushTransform(Matrix.CreateTranslation(-localBounds.X, -localBounds.Y) * Matrix.CreateScale(shadowScale, shadowScale)))
        {
            ctx.DrawRectangle(Brushes.Transparent, null, new RoundedRect(shapeRect, cardR), shadows);
        }
        if (_cardShadows.Count >= 4)
        {
            _cardShadows[0].Bitmap.Dispose();
            _cardShadows.RemoveAt(0);
        }
        _cardShadows.Add(new CachedCardShadow { Key = key, LocalBounds = localBounds, Bitmap = bitmap });
        return bitmap;
    }

    private double ComputeCornerFactor()
    {
        var r = ArcTokens.GetCornerRadius(this, ArcDesignTokenKind.RadiusStep16, new CornerRadius(16));
        return r.TopLeft <= 0.01 ? 0 : 1;
    }

    private void RenderSlide(DrawingContext context, SlideState slide, double cf)
    {
        switch (slide.Gesture)
        {
            case GestureKind.Swipe:
                RenderSwipeStage(context, slide, cf);
                break;
            case GestureKind.PressAndHold:
                RenderPressAndHoldStage(context, slide, cf);
                break;
            case GestureKind.DoubleTap:
                RenderDoubleTapStage(context, slide, cf);
                break;
            case GestureKind.PullToRefresh:
                RenderPullToRefreshStage(context, slide, cf);
                break;
        }
    }

    // --- Stage 1: Swipe to Archive (Inbox) -------------------------------------------------------------------------

    private void RenderSwipeStage(DrawingContext context, SlideState slide, double cf)
    {
        var texts = _texts!;
        var cardRect = new Rect(36, 36, 328, 288);
        var cardR = 18 * cf;
        DrawStageCardFrame(context, cardRect, cardR);

        using (context.PushClip(new RoundedRect(cardRect, cardR)))
        {
            texts.InboxTitle.Draw(context, new Point(56, 54));
            var badgeText = slide.SwipeArchived ? texts.InboxTwoUnread : texts.InboxThreeUnread;
            var badgeW = badgeText.Width + 16;
            var badgeRect = new Rect(344 - badgeW, 53, badgeW, 22);
            context.DrawRectangle(_palette.AccentSubtleBrush, null, new RoundedRect(badgeRect, 11 * cf));
            badgeText.Draw(context, new Point(badgeRect.X + 8, badgeRect.Y + ((22 - badgeText.Height) * 0.5)));

            context.DrawLine(_palette.DividerPen, new Point(52, 86), new Point(348, 86));

            const double rowH = 68;
            const double rowGap = 8;
            const double topY = 98.0;
            var collapse = Math.Clamp(slide.SwipeGap, 0, 1);
            var row0Slot = new Rect(50, topY, 300, rowH * (1 - collapse));
            var rowR = 12 * cf;

            if (row0Slot.Height > 1)
            {
                using (context.PushClip(new RoundedRect(row0Slot, rowR)))
                {
                    var reveal = Math.Clamp(-slide.SwipeX / SwipeThreshold, 0, 1);
                    if (reveal > 0.01)
                    {
                        var trayBrush = slide.SwipeX <= -SwipeThreshold ? _palette.AccentBrush : _palette.AccentSoftFillBrush;
                        context.DrawRectangle(trayBrush, null, new RoundedRect(new Rect(50, topY, 300, rowH), rowR));
                        var iconScale = 0.85 + (0.15 * reveal) + (0.16 * slide.SwipeIconPop);
                        const double iconCenterX = 312.0;
                        var iconCenterY = topY + 24;
                        var iconOpacity = Math.Clamp(reveal * 1.4, 0, 1);
                        using (iconOpacity < 0.995 ? context.PushOpacity(iconOpacity) : default(DrawingContext.PushedState?))
                        {
                            DrawScaledGlyph(context, ArcIcons.Archive, iconCenterX, iconCenterY, 18 * iconScale, _palette.OnAccentGlyphPen);
                            texts.ArchiveLabel.Draw(context, new Point(iconCenterX - (texts.ArchiveLabel.Width * 0.5), topY + 41));
                        }
                    }

                    var row0Rect = new Rect(50 + slide.SwipeX, topY, 300, rowH);
                    var row0Opacity = slide.SwipeArchived ? Math.Clamp(1 - (Math.Abs(slide.SwipeX) / 360.0), 0, 1) : 1;
                    using (row0Opacity < 0.999 ? context.PushOpacity(row0Opacity) : default(DrawingContext.PushedState?))
                    {
                        context.DrawRectangle(_palette.CardBrush, _palette.BorderSubtlePen, new RoundedRect(row0Rect, rowR));
                        context.DrawEllipse(_palette.AccentBrush, null, new Point(row0Rect.X + 12, row0Rect.Y + 34), 3.5, 3.5);
                        context.DrawEllipse(_palette.AccentSubtleBrush, null, new Point(row0Rect.X + 36, row0Rect.Y + 34), 14, 14);
                        texts.AvatarEl.Draw(context, new Point(row0Rect.X + 36 - (texts.AvatarEl.Width * 0.5), row0Rect.Y + 34 - (texts.AvatarEl.Height * 0.5)));
                        texts.Msg0Sender.Draw(context, new Point(row0Rect.X + 58, row0Rect.Y + 11));
                        texts.Msg0Time.Draw(context, new Point(row0Rect.Right - 14 - texts.Msg0Time.Width, row0Rect.Y + 12));
                        texts.Msg0Subject.Draw(context, new Point(row0Rect.X + 58, row0Rect.Y + 28));
                        texts.Msg0Preview.Draw(context, new Point(row0Rect.X + 58, row0Rect.Y + 45));
                    }
                }
            }

            var shiftY = topY + ((rowH + rowGap) * (1 - collapse));
            DrawStaticInboxRow(context, new Rect(50, shiftY, 300, rowH), rowR, texts.AvatarDp, texts.Msg1Sender, texts.Msg1Time, texts.Msg1Subject, texts.Msg1Preview);
            DrawStaticInboxRow(context, new Rect(50, shiftY + rowH + rowGap, 300, rowH), rowR, texts.AvatarMp, texts.Msg2Sender, texts.Msg2Time, texts.Msg2Subject, texts.Msg2Preview);
        }
    }

    private void DrawStaticInboxRow(
        DrawingContext context,
        Rect rect,
        double r,
        TextLayout avatar,
        TextLayout sender,
        TextLayout time,
        TextLayout subject,
        TextLayout preview)
    {
        context.DrawRectangle(_palette.SurfaceMutedBrush, _palette.BorderSubtlePen, new RoundedRect(rect, r));
        context.DrawEllipse(_palette.AvatarNeutralBrush, null, new Point(rect.X + 26, rect.Y + 34), 14, 14);
        avatar.Draw(context, new Point(rect.X + 26 - (avatar.Width * 0.5), rect.Y + 34 - (avatar.Height * 0.5)));
        sender.Draw(context, new Point(rect.X + 48, rect.Y + 11));
        time.Draw(context, new Point(rect.Right - 14 - time.Width, rect.Y + 12));
        subject.Draw(context, new Point(rect.X + 48, rect.Y + 28));
        preview.Draw(context, new Point(rect.X + 48, rect.Y + 45));
    }

    // --- Stage 2: Press and Hold (Photo Album Peek & Quick Menu) ---------------------------------------------------

    private void RenderPressAndHoldStage(DrawingContext context, SlideState slide, double cf)
    {
        var texts = _texts!;
        var cardRect = new Rect(36, 32, 328, 296);
        var cardR = 18 * cf;
        DrawStageCardFrame(context, cardRect, cardR);

        using (context.PushClip(new RoundedRect(cardRect, cardR)))
        {
            var peek = Math.Clamp(slide.HoldPeek, 0, 1);
            var bgOpacity = 1 - (0.64 * peek);
            var bgScale = 1 - (0.03 * peek);
            var hasBgTransform = peek > 0.001;
            var bgMatrix = hasBgTransform
                ? Matrix.CreateTranslation(-200, -180) *
                  Matrix.CreateScale(bgScale, bgScale) *
                  Matrix.CreateTranslation(200, 180)
                : Matrix.Identity;

            using (bgOpacity < 0.999 ? context.PushOpacity(bgOpacity) : default(DrawingContext.PushedState?))
            using (hasBgTransform ? context.PushTransform(bgMatrix) : default(DrawingContext.PushedState?))
            {
                texts.AlbumTitle.Draw(context, new Point(56, 48));
                texts.AlbumCount.Draw(context, new Point(344 - texts.AlbumCount.Width, 50));

                for (var row = 0; row < 2; row++)
                {
                    for (var col = 0; col < 3; col++)
                    {
                        var idx = (row * 3) + col;
                        if (idx == 1)
                        {
                            continue;
                        }
                        DrawAlbumTile(context, AlbumTileRect(col, row), idx, 10 * cf);
                    }
                }
            }

            if (peek > 0.01)
            {
                var scrimStep = StagePalette.QuantizeOpacity(0.28 * peek);
                if (scrimStep > 0)
                {
                    context.FillRectangle(_palette.ScrimSteps[scrimStep], cardRect);
                }
            }

            var baseRect = AlbumTileRect(1, 0);
            var peekRect = new Rect(78, 56, 244, 152);
            var curRect = new Rect(
                baseRect.X + ((peekRect.X - baseRect.X) * peek),
                baseRect.Y + ((peekRect.Y - baseRect.Y) * peek),
                baseRect.Width + ((peekRect.Width - baseRect.Width) * peek),
                baseRect.Height + ((peekRect.Height - baseRect.Height) * peek));

            var pressSink = 1 - (0.06 * slide.HoldPress * (1 - peek));
            var tileCx = curRect.Center.X;
            var tileCy = curRect.Center.Y;
            var tileMatrix =
                Matrix.CreateTranslation(-tileCx, -tileCy) *
                Matrix.CreateScale(pressSink, pressSink) *
                Matrix.CreateTranslation(tileCx, tileCy);

            using (context.PushTransform(tileMatrix))
            {
                var tileR = (10 + (6 * peek)) * cf;
                if (peek > 0.05)
                {
                    context.DrawRectangle(_palette.CardBrush, null, new RoundedRect(curRect, tileR), CardShadow);
                }
                DrawAlbumTile(context, curRect, 1, tileR);

                var capText = peek > 0.4 ? texts.AlpineTitle : texts.HoldPromptChip;
                var capW = capText.Width + 14;
                var capRect = new Rect(curRect.X + ((curRect.Width - capW) * 0.5), curRect.Bottom - 26, capW, 19);
                context.DrawRectangle(_palette.PhotoChipBrush, null, new RoundedRect(capRect, 9.5 * cf));
                capText.Draw(context, new Point(capRect.X + 7, capRect.Y + ((19 - capText.Height) * 0.5)));

                if (slide.HoldProgress > 0.01 && peek < 0.85)
                {
                    var ringOpacity = Math.Clamp(1 - (peek * 1.4), 0, 1);
                    using (ringOpacity < 0.995 ? context.PushOpacity(ringOpacity) : default(DrawingContext.PushedState?))
                    using (context.PushTransform(Matrix.CreateTranslation(tileCx, tileCy - 6)))
                    {
                        context.DrawEllipse(_palette.RingBackdropBrush, null, default, 27, 27);
                        context.DrawEllipse(null, _palette.RingTrackPen, default, 23, 23);
                        if (_holdArcValue > 0.001)
                        {
                            context.DrawGeometry(null, _palette.HoldArcPen, _holdArcGeometry);
                        }
                    }
                }

                if (slide.HoldCheckPop > 0.01)
                {
                    var badgeS = Math.Max(0.01, slide.HoldCheckPop);
                    var badgeAlpha = Math.Clamp(slide.HoldCheckPop, 0, 1);
                    var bm = Matrix.CreateScale(badgeS, badgeS) * Matrix.CreateTranslation(curRect.Right - 18, curRect.Y + 18);
                    using (badgeAlpha < 0.995 ? context.PushOpacity(badgeAlpha) : default(DrawingContext.PushedState?))
                    using (context.PushTransform(bm))
                    {
                        context.DrawEllipse(_palette.AccentBrush, null, default, 12, 12);
                        DrawScaledGlyph(context, ArcIcons.Check, 0, 0, 13, _palette.OnAccentGlyphPen);
                    }
                }
            }

            if (peek > 0.02)
            {
                var menuY = 220 + ((1 - peek) * 18);
                var menuRect = new Rect(92, menuY, 216, 84);
                var menuR = 14 * cf;
                using (peek < 0.995 ? context.PushOpacity(peek) : default(DrawingContext.PushedState?))
                {
                    DrawStageCardFrame(context, menuRect, menuR);
                    DrawPeekMenuItem(context, menuRect.X + 12, menuRect.Y + 6, menuRect.Width - 24, ArcIcons.Share, texts.MenuShare, drawDivider: true);
                    DrawPeekMenuItem(context, menuRect.X + 12, menuRect.Y + 32, menuRect.Width - 24, ArcIcons.Heart, texts.MenuFavorite, drawDivider: true);
                    DrawPeekMenuItem(context, menuRect.X + 12, menuRect.Y + 58, menuRect.Width - 24, ArcIcons.Copy, texts.MenuCopy, drawDivider: false);
                }
            }
        }
    }

    private static Rect AlbumTileRect(int col, int row)
    {
        const double startX = 52;
        const double startY = 82;
        const double tileW = 94;
        const double tileH = 104;
        const double gap = 7;
        return new Rect(startX + (col * (tileW + gap)), startY + (row * (tileH + gap)), tileW, tileH);
    }

    private void DrawAlbumTile(DrawingContext context, Rect rect, int tileIndex, double radius)
    {
        var rrect = new RoundedRect(rect, radius);
        context.DrawRectangle(_palette.AlbumTiles[tileIndex], null, rrect);
        using (context.PushClip(rrect))
        {
            var sx = rect.Width / 94.0;
            var sy = rect.Height / 74.0;
            var orbR = 11 * Math.Min(sx, sy);
            context.DrawEllipse(_palette.PhotoOrbBrush, null, new Point(rect.X + (rect.Width * (0.28 + ((tileIndex % 3) * 0.22))), rect.Y + (rect.Height * 0.30)), orbR, orbR);
            var geom = tileIndex % 2 == 0 ? s_albumWaveA : s_albumWaveB;
            using (context.PushTransform(Matrix.CreateScale(sx, sy) * Matrix.CreateTranslation(rect.X, rect.Y)))
            {
                context.DrawGeometry(_palette.PhotoHorizonBrush, null, geom);
            }
        }
        context.DrawRectangle(null, _palette.BorderSubtlePen, rrect);
    }

    private void DrawPeekMenuItem(DrawingContext context, double x, double y, double w, Geometry icon, TextLayout label, bool drawDivider)
    {
        DrawScaledGlyph(context, icon, x + 10, y + 11, 13, _palette.SecondaryGlyphPen);
        label.Draw(context, new Point(x + 26, y + ((22 - label.Height) * 0.5)));
        if (drawDivider)
        {
            context.DrawLine(_palette.DividerPen, new Point(x, y + 24), new Point(x + w, y + 24));
        }
    }

    // --- Stage 3: Double Tap to Like (Post Card) -------------------------------------------------------------------

    private void RenderDoubleTapStage(DrawingContext context, SlideState slide, double cf)
    {
        var texts = _texts!;
        var cardRect = new Rect(52, 28, 296, 304);
        var cardR = 18 * cf;
        DrawStageCardFrame(context, cardRect, cardR);

        using (context.PushClip(new RoundedRect(cardRect, cardR)))
        {
            context.DrawEllipse(_palette.AccentSubtleBrush, null, new Point(80, 58), 14, 14);
            texts.AvatarMk.Draw(context, new Point(80 - (texts.AvatarMk.Width * 0.5), 58 - (texts.AvatarMk.Height * 0.5)));
            texts.PostAuthor.Draw(context, new Point(102, 44));
            texts.PostMeta.Draw(context, new Point(102, 60));
            DrawScaledGlyph(context, ArcIcons.Ellipsis, 322, 58, 16, _palette.MutedGlyphPen);

            var mediaRect = new Rect(68, 86, 264, 178);
            var mediaR = 14 * cf;
            var mediaRRect = new RoundedRect(mediaRect, mediaR);
            context.DrawRectangle(_palette.PostMediaBrush, null, mediaRRect);
            using (context.PushClip(mediaRRect))
            {
                context.DrawEllipse(_palette.PostSunHaloBrush, null, new Point(mediaRect.X + 186, mediaRect.Y + 54), 38, 38);
                context.DrawEllipse(_palette.PhotoOrbBrush, null, new Point(mediaRect.X + 186, mediaRect.Y + 54), 17, 17);
                using (context.PushTransform(Matrix.CreateScale(mediaRect.Width / 256.0, mediaRect.Height / 146.0) * Matrix.CreateTranslation(mediaRect.X, mediaRect.Y)))
                {
                    context.DrawGeometry(_palette.PostMountainBackBrush, null, s_postMountainBack);
                    context.DrawGeometry(_palette.PostMountainFrontBrush, null, s_postMountainFront);
                }

                if (slide.TapRippleClock >= 0 && slide.TapRipple > 0.001)
                {
                    var r = 8 + (34 * (1 - Math.Pow(1 - slide.TapRipple, 2)));
                    var rippleStep = StagePalette.QuantizeOpacity((1 - slide.TapRipple) * 0.6);
                    if (rippleStep > 0)
                    {
                        context.DrawEllipse(null, _palette.WhiteRipplePenSteps[rippleStep], slide.TapPoint, r, r);
                    }
                }

                if (!slide.TapLiked && _coachVis > 0.05 && _activeCoachPose.PreviewHeart > 0.01)
                {
                    var ps = 0.65 + (0.35 * _activeCoachPose.PreviewHeart);
                    var previewStep = StagePalette.QuantizeOpacity(0.45 * _activeCoachPose.PreviewHeart * _coachVis);
                    if (previewStep > 0)
                    {
                        DrawFilledHeart(context, _activeCoachPose.X, _activeCoachPose.Y - 12, 34 * ps, _palette.WhiteFillSteps[previewStep]);
                    }
                }

                if (slide.TapHeartOpacity > 0.005 && slide.TapHeartScale > 0.01)
                {
                    var hx = slide.TapPoint.X;
                    var hy = slide.TapPoint.Y - slide.TapHeartFloat;
                    if (slide.TapRippleClock >= 0)
                    {
                        var burstDist = 18 + (28 * slide.TapRipple);
                        var dotStep = StagePalette.QuantizeOpacity(Math.Max(0, 1 - (slide.TapRipple * 1.25)) * slide.TapHeartOpacity);
                        if (dotStep > 0)
                        {
                            var dotBrush = _palette.WhiteFillSteps[dotStep];
                            for (var k = 0; k < 6; k++)
                            {
                                var ang = (k * Math.PI / 3.0) + 0.3;
                                context.DrawEllipse(dotBrush, null, new Point(hx + (Math.Cos(ang) * burstDist), hy + (Math.Sin(ang) * burstDist)), 2.8, 2.8);
                            }
                        }
                    }
                    var heartStep = StagePalette.QuantizeOpacity(slide.TapHeartOpacity);
                    if (heartStep > 0)
                    {
                        DrawFilledHeart(context, hx, hy, 54 * slide.TapHeartScale, _palette.WhiteFillSteps[heartStep]);
                    }
                }
            }
            context.DrawRectangle(null, _palette.BorderSubtlePen, mediaRRect);

            const double footerY = 294;
            var smallHeartScale = 1 + (0.28 * slide.TapPulse);
            if (slide.TapLiked)
            {
                DrawFilledHeart(context, 84, footerY, 19 * smallHeartScale, _palette.AccentBrush);
            }
            else
            {
                DrawScaledGlyph(context, ArcIcons.Heart, 84, footerY, 19 * smallHeartScale, _palette.ForegroundGlyphPen);
            }

            var likeCount = slide.TapLiked ? texts.LikeCount129 : texts.LikeCount128;
            likeCount.Draw(context, new Point(99, footerY - (likeCount.Height * 0.5)));

            DrawScaledGlyph(context, ArcIcons.MessageCircle, 146, footerY, 18, _palette.SecondaryGlyphPen);
            texts.CommentCount.Draw(context, new Point(160, footerY - (texts.CommentCount.Height * 0.5)));
            DrawScaledGlyph(context, ArcIcons.Bookmark, 318, footerY, 18, _palette.SecondaryGlyphPen);
        }
    }

    private static void DrawFilledHeart(DrawingContext context, double cx, double cy, double size, IBrush brush)
    {
        var s = size / 24.0;
        var m = Matrix.CreateTranslation(-12, -12) * Matrix.CreateScale(s, s) * Matrix.CreateTranslation(cx, cy);
        using (context.PushTransform(m))
        {
            context.DrawGeometry(brush, null, ArcIcons.Heart);
        }
    }

    // --- Stage 4: Pull to Refresh (Activity Feed) ------------------------------------------------------------------

    private void RenderPullToRefreshStage(DrawingContext context, SlideState slide, double cf)
    {
        var texts = _texts!;
        var cardRect = new Rect(36, 32, 328, 296);
        var cardR = 18 * cf;
        DrawStageCardFrame(context, cardRect, cardR);

        using (context.PushClip(new RoundedRect(cardRect, cardR)))
        {
            texts.FeedTitle.Draw(context, new Point(56, 48));
            var sub = slide.PullRefreshed ? texts.FeedJustNow : texts.FeedUpdatedAgo;
            sub.Draw(context, new Point(344 - sub.Width, 51));
            context.DrawLine(_palette.DividerPen, new Point(52, 80), new Point(348, 80));

            using (context.PushClip(new Rect(46, 82, 308, 236)))
            {
                var pull = Math.Max(0, slide.PullY);
                if (pull > 3)
                {
                    var indicatorY = 86 + (Math.Min(pull, 60) * 0.45);
                    var wellOpacity = Math.Clamp((pull - 4) / 28.0, 0, 1);
                    var armed = slide.PullRefreshing || pull >= PullThreshold;
                    var ringScale = 1 + (0.14 * slide.PullArmedPop);
                    var caption = slide.PullRefreshing
                        ? texts.PullRefreshingLabel
                        : (armed ? texts.PullReleaseLabel : texts.PullHintLabel);

                    using (wellOpacity < 0.995 ? context.PushOpacity(wellOpacity) : default(DrawingContext.PushedState?))
                    {
                        var totalW = 24 + 8 + caption.Width;
                        var startX = 200 - (totalW * 0.5);
                        var rm = Matrix.CreateScale(ringScale, ringScale) * Matrix.CreateTranslation(startX + 12, indicatorY);
                        using (context.PushTransform(rm))
                        {
                            context.DrawEllipse(null, _palette.RingTrackPen, default, 10, 10);
                            if (_pullArcValue > 0.001)
                            {
                                context.DrawGeometry(null, armed ? _palette.PullArcAccentPen : _palette.PullArcMutedPen, _pullArcGeometry);
                            }
                        }
                        caption.Draw(context, new Point(startX + 28, indicatorY - (caption.Height * 0.5)));
                    }
                }

                var listTop = 92 + pull;
                var rowR = 11 * cf;
                const double rowH = 54;
                const double gap = 8;

                var newRowP = Math.Clamp(slide.PullNewRow, 0, 1);
                if (newRowP > 0.01)
                {
                    var newRect = new Rect(54, listTop - ((1 - newRowP) * 26), 292, rowH);
                    using (newRowP < 0.995 ? context.PushOpacity(newRowP) : default(DrawingContext.PushedState?))
                    {
                        context.DrawRectangle(_palette.AccentSubtleBrush, _palette.AccentBorderPen, new RoundedRect(newRect, rowR));
                        context.DrawEllipse(_palette.AccentBrush, null, new Point(newRect.X + 16, newRect.Y + 27), 4, 4);
                        texts.FeedNewTitle.Draw(context, new Point(newRect.X + 30, newRect.Y + 11));
                        texts.FeedJustNow.Draw(context, new Point(newRect.X + 30, newRect.Y + 30));

                        var pillW = texts.NewBadge.Width + 14;
                        var pillRect = new Rect(newRect.Right - 12 - pillW, newRect.Y + 17, pillW, 20);
                        context.DrawRectangle(_palette.AccentBrush, null, new RoundedRect(pillRect, 10 * cf));
                        texts.NewBadge.Draw(context, new Point(pillRect.X + 7, pillRect.Y + ((20 - texts.NewBadge.Height) * 0.5)));
                    }
                }

                var baseOffset = listTop + (newRowP * (rowH + gap));
                DrawActivityRow(context, new Rect(54, baseOffset, 292, rowH), rowR, texts.FeedRow0Title, texts.FeedRow0Time);
                DrawActivityRow(context, new Rect(54, baseOffset + rowH + gap, 292, rowH), rowR, texts.FeedRow1Title, texts.FeedRow1Time);
                DrawActivityRow(context, new Rect(54, baseOffset + ((rowH + gap) * 2), 292, rowH), rowR, texts.FeedRow2Title, texts.FeedRow2Time);
            }
        }
    }

    private void DrawActivityRow(DrawingContext context, Rect rect, double r, TextLayout title, TextLayout time)
    {
        context.DrawRectangle(_palette.SurfaceMutedBrush, _palette.BorderSubtlePen, new RoundedRect(rect, r));
        context.DrawEllipse(_palette.AvatarNeutralBrush, null, new Point(rect.X + 16, rect.Y + 27), 3.5, 3.5);
        title.Draw(context, new Point(rect.X + 30, rect.Y + 11));
        time.Draw(context, new Point(rect.X + 30, rect.Y + 30));
    }

    // --- Summary Celebration Stage (Slide N) -----------------------------------------------------------------------

    private void RenderSummaryStage(DrawingContext context, double cf)
    {
        var texts = _texts!;
        var reveal = Math.Clamp(_summaryReveal, 0, 1);
        var center = new Point(200, 152);

        var step1 = StagePalette.QuantizeOpacity(0.14 * reveal);
        if (step1 > 0)
        {
            var r1 = 72 * (0.8 + (0.2 * reveal));
            context.DrawEllipse(_palette.AccentFillSteps[step1], null, center, r1, r1);
        }
        var step2 = StagePalette.QuantizeOpacity(0.22 * reveal);
        if (step2 > 0)
        {
            var r2 = 50 * (0.8 + (0.2 * reveal));
            context.DrawEllipse(_palette.AccentFillSteps[step2], null, center, r2, r2);
        }

        var badgeScale = 0.65 + (0.35 * reveal);
        var bm = Matrix.CreateScale(badgeScale, badgeScale) * Matrix.CreateTranslation(center.X, center.Y);
        using (context.PushTransform(bm))
        {
            context.DrawEllipse(_palette.AccentBrush, null, default, 34, 34);
            var checkAlpha = Math.Clamp(_summaryCheck, 0, 1);
            using (checkAlpha < 0.995 ? context.PushOpacity(checkAlpha) : default(DrawingContext.PushedState?))
            {
                DrawScaledGlyph(context, ArcIcons.Check, 0, 0, 32, _palette.OnAccentCheckPen);
            }
        }

        var chipY = 236.0 + ((1 - reveal) * 14);
        using (reveal < 0.995 ? context.PushOpacity(reveal) : default(DrawingContext.PushedState?))
        {
            texts.SummaryHeading.Draw(context, new Point(200 - (texts.SummaryHeading.Width * 0.5), chipY));
            texts.SummarySub.Draw(context, new Point(200 - (texts.SummarySub.Width * 0.5), chipY + 26));

            const double pillW = 36;
            const double pillGap = 10;
            const double total = (4 * pillW) + (3 * pillGap);
            const double startX = 200 - (total * 0.5);
            DrawSummaryIconChip(context, startX + (0 * (pillW + pillGap)), chipY + 54, pillW, 28, 14 * cf, ArcIcons.Archive);
            DrawSummaryIconChip(context, startX + (1 * (pillW + pillGap)), chipY + 54, pillW, 28, 14 * cf, ArcIcons.Eye);
            DrawSummaryIconChip(context, startX + (2 * (pillW + pillGap)), chipY + 54, pillW, 28, 14 * cf, ArcIcons.Heart);
            DrawSummaryIconChip(context, startX + (3 * (pillW + pillGap)), chipY + 54, pillW, 28, 14 * cf, ArcIcons.RefreshCw);
        }
    }

    private void DrawSummaryIconChip(DrawingContext context, double x, double y, double w, double h, double r, Geometry icon)
    {
        context.DrawRectangle(_palette.CardBrush, _palette.BorderPen, new RoundedRect(new Rect(x, y, w, h), r));
        DrawScaledGlyph(context, icon, x + (w * 0.5), y + (h * 0.5), 14, _palette.AccentGlyphPen);
    }

    private static void DrawScaledGlyph(DrawingContext context, Geometry glyph, double cx, double cy, double size, IPen pen)
    {
        var s = size / 24.0;
        var m = Matrix.CreateTranslation(-12, -12) * Matrix.CreateScale(s, s) * Matrix.CreateTranslation(cx, cy);
        using (context.PushTransform(m))
        {
            context.DrawGeometry(null, pen, glyph);
        }
    }

    // --- Cached Palette & TextLayouts (rebuilt only on theme/font change) ------------------------------------------

    private void EnsurePalette()
    {
        if (!_paletteDirty)
        {
            return;
        }
        _paletteDirty = false;
        var isDark = ActualThemeVariant == ThemeVariant.Dark;
        var n = ArcPalette.Neutrals(isDark);
        var accent = ResolveColor(Owner?.AccentBrush ?? AccentBrush, ArcDesignTokenKind.Accent, isDark ? Color.Parse("#BEBEBE") : Color.Parse("#353535"));
        var onAccent = Owner?.AccentBrush is not null
            ? (Oklch.Contrast(Colors.White, accent) >= 4.5 ? Colors.White : Color.Parse("#141414"))
            : ResolveColor(AccentForegroundBrush, ArcDesignTokenKind.AccentForeground, isDark ? Color.Parse("#141414") : Colors.White);
        var card = ResolveColor(CardBrush, ArcDesignTokenKind.Surface, isDark ? n.SurfaceRaised : n.Surface);
        var muted = ResolveColor(SurfaceMutedBrush, ArcDesignTokenKind.SurfaceMuted, n.SurfaceMuted);
        var border = ResolveColor(BorderBrush, ArcDesignTokenKind.Border, n.Border);
        var borderSubtle = ResolveColor(BorderSubtleBrush, ArcDesignTokenKind.BorderSubtle, n.BorderSubtle);
        var fg = ResolveColor(ForegroundBrush, ArcDesignTokenKind.Foreground, n.Foreground);
        var secondary = ResolveColor(TextSecondaryBrush, ArcDesignTokenKind.TextSecondary, n.TextSecondary);
        var textMuted = ResolveColor(TextMutedBrush, ArcDesignTokenKind.TextMuted, n.TextMuted);
        var coachFill = ColorOf(CoachSurfaceBrush, isDark ? ArcColor.WithOpacity(fg, 0.22) : ArcColor.WithOpacity(Colors.White, 0.84));
        var coachBorder = ColorOf(CoachBorderBrush, ArcColor.WithOpacity(fg, isDark ? 0.56 : 0.28));

        _palette.Rebuild(isDark, accent, onAccent, card, muted, border, borderSubtle, fg, secondary, textMuted, coachFill, coachBorder);
        _cornerFactor = ComputeCornerFactor();
    }

    private Color ResolveColor(IBrush? brush, ArcDesignTokenKind tokenKind, Color fallback)
    {
        if (brush is ISolidColorBrush solid)
        {
            return solid.Color;
        }
        var token = ArcTokens.GetColor(this, tokenKind);
        return token.A > 0 ? token : fallback;
    }

    private static Color ColorOf(IBrush? brush, Color fallback) => brush is ISolidColorBrush solid ? solid.Color : fallback;

    private void EnsureTexts()
    {
        if (!_textsDirty && _texts is not null)
        {
            return;
        }
        _textsDirty = false;
        _texts?.Dispose();
        _texts = new StageTexts(FontFamily, _palette);
    }

    private sealed class StagePalette
    {
        public const int OpacitySteps = 16;

        public static int QuantizeOpacity(double opacity) =>
            Math.Clamp((int)Math.Round(opacity * OpacitySteps), 0, OpacitySteps);

        public IBrush CardBrush { get; private set; } = Brushes.White;
        public IBrush SurfaceMutedBrush { get; private set; } = Brushes.WhiteSmoke;
        public IBrush AvatarNeutralBrush { get; private set; } = Brushes.LightGray;
        public IBrush AccentBrush { get; private set; } = Brushes.DodgerBlue;
        public IBrush AccentSubtleBrush { get; private set; } = Brushes.AliceBlue;
        public IBrush AccentSoftFillBrush { get; private set; } = Brushes.LightSkyBlue;
        public IBrush OnAccentBrush { get; private set; } = Brushes.White;
        public IBrush ForegroundBrush { get; private set; } = Brushes.Black;
        public IBrush TextSecondaryBrush { get; private set; } = Brushes.DimGray;
        public IBrush TextMutedBrush { get; private set; } = Brushes.Gray;
        public IBrush ScrimBrush { get; private set; } = Brushes.Black;
        public IBrush WhiteBrush { get; private set; } = Brushes.White;
        public IBrush PhotoChipBrush { get; private set; } = Brushes.Black;
        public IBrush PhotoOrbBrush { get; private set; } = Brushes.White;
        public IBrush PhotoHorizonBrush { get; private set; } = Brushes.Black;
        public IBrush RingBackdropBrush { get; private set; } = Brushes.Black;
        public IBrush PostMediaBrush { get; private set; } = Brushes.SlateBlue;
        public IBrush PostSunHaloBrush { get; private set; } = Brushes.White;
        public IBrush PostMountainBackBrush { get; private set; } = Brushes.DarkSlateBlue;
        public IBrush PostMountainFrontBrush { get; private set; } = Brushes.MidnightBlue;
        public IBrush CoachFillBrush { get; private set; } = Brushes.White;
        public IBrush CoachShadowBrush { get; private set; } = Brushes.Black;
        public IBrush[] AlbumTiles { get; } = new IBrush[6];

        public IPen BorderPen { get; private set; } = new ImmutablePen(Brushes.LightGray, 1);
        public IPen BorderSubtlePen { get; private set; } = new ImmutablePen(Brushes.LightGray, 1);
        public IPen AccentBorderPen { get; private set; } = new ImmutablePen(Brushes.DodgerBlue, 1);
        public IPen DividerPen { get; private set; } = new ImmutablePen(Brushes.LightGray, 1);
        public IPen CoachBorderPen { get; private set; } = new ImmutablePen(Brushes.Gray, 1.4);
        public IPen CoachHighlightPen { get; private set; } = new ImmutablePen(Brushes.White, 1.5);
        public IPen RipplePen { get; private set; } = new ImmutablePen(Brushes.DodgerBlue, 2);
        public IPen WhiteRipplePen { get; private set; } = new ImmutablePen(Brushes.White, 2);
        public IPen RingTrackPen { get; private set; } = new ImmutablePen(Brushes.LightGray, 2.5);
        public IPen HoldArcPen { get; private set; } = new ImmutablePen(Brushes.DodgerBlue, 3);
        public IPen PullArcAccentPen { get; private set; } = new ImmutablePen(Brushes.DodgerBlue, 2.4);
        public IPen PullArcMutedPen { get; private set; } = new ImmutablePen(Brushes.Gray, 2.2);
        public IPen OnAccentGlyphPen { get; private set; } = new ImmutablePen(Brushes.White, 2);
        public IPen OnAccentCheckPen { get; private set; } = new ImmutablePen(Brushes.White, 2.6);
        public IPen AccentGlyphPen { get; private set; } = new ImmutablePen(Brushes.DodgerBlue, 1.9);
        public IPen ForegroundGlyphPen { get; private set; } = new ImmutablePen(Brushes.Black, 1.9);
        public IPen SecondaryGlyphPen { get; private set; } = new ImmutablePen(Brushes.Gray, 1.85);
        public IPen MutedGlyphPen { get; private set; } = new ImmutablePen(Brushes.Gray, 1.85);
        public IPen[] TrailPens { get; } = new IPen[8];
        public ImmutableSolidColorBrush[] AccentFillSteps { get; } = new ImmutableSolidColorBrush[OpacitySteps + 1];
        public ImmutableSolidColorBrush[] WhiteFillSteps { get; } = new ImmutableSolidColorBrush[OpacitySteps + 1];
        public ImmutableSolidColorBrush[] ScrimSteps { get; } = new ImmutableSolidColorBrush[OpacitySteps + 1];
        public ImmutablePen[] RipplePenSteps { get; } = new ImmutablePen[OpacitySteps + 1];
        public ImmutablePen[] WhiteRipplePenSteps { get; } = new ImmutablePen[OpacitySteps + 1];
        public ImmutablePen[][] TrailPenSteps { get; } = new ImmutablePen[8][];

        public void Rebuild(
            bool isDark,
            Color accent,
            Color onAccent,
            Color card,
            Color muted,
            Color border,
            Color borderSubtle,
            Color fg,
            Color secondary,
            Color textMuted,
            Color coachFill,
            Color coachBorder)
        {
            var borderBrush = new ImmutableSolidColorBrush(border);
            var borderSubtleBrush = new ImmutableSolidColorBrush(borderSubtle);
            var accentBrush = new ImmutableSolidColorBrush(accent);
            var onAccentBrush = new ImmutableSolidColorBrush(onAccent);
            var fgBrush = new ImmutableSolidColorBrush(fg);
            var secondaryBrush = new ImmutableSolidColorBrush(secondary);
            var textMutedBrush = new ImmutableSolidColorBrush(textMuted);
            var whiteBrush = new ImmutableSolidColorBrush(Colors.White);

            CardBrush = new ImmutableSolidColorBrush(card);
            SurfaceMutedBrush = new ImmutableSolidColorBrush(muted);
            AvatarNeutralBrush = new ImmutableSolidColorBrush(ArcColor.WithOpacity(fg, isDark ? 0.14 : 0.08));
            AccentBrush = accentBrush;
            AccentSubtleBrush = new ImmutableSolidColorBrush(ArcColor.WithOpacity(accent, isDark ? 0.22 : 0.13));
            AccentSoftFillBrush = new ImmutableSolidColorBrush(ArcColor.LerpOklab(muted, accent, 0.72));
            OnAccentBrush = onAccentBrush;
            ForegroundBrush = fgBrush;
            TextSecondaryBrush = secondaryBrush;
            TextMutedBrush = textMutedBrush;
            ScrimBrush = new ImmutableSolidColorBrush(isDark ? Colors.Black : ArcColor.Lerp(Colors.Black, fg, 0.2));
            WhiteBrush = whiteBrush;
            PhotoChipBrush = new ImmutableSolidColorBrush(Color.FromArgb(165, 16, 18, 24));
            PhotoOrbBrush = new ImmutableSolidColorBrush(Color.FromArgb(228, 255, 250, 240));
            PhotoHorizonBrush = new ImmutableSolidColorBrush(Color.FromArgb(isDark ? (byte)96 : (byte)76, 15, 23, 42));
            RingBackdropBrush = new ImmutableSolidColorBrush(Color.FromArgb(148, 14, 16, 22));
            CoachFillBrush = new ImmutableSolidColorBrush(coachFill);
            CoachShadowBrush = new ImmutableSolidColorBrush(Color.FromArgb(isDark ? (byte)110 : (byte)42, 0, 0, 0));

            BorderPen = new ImmutablePen(borderBrush, 1);
            BorderSubtlePen = new ImmutablePen(borderSubtleBrush, 1);
            AccentBorderPen = new ImmutablePen(new ImmutableSolidColorBrush(ArcColor.WithOpacity(accent, 0.35)), 1);
            DividerPen = new ImmutablePen(borderSubtleBrush, 1);
            CoachBorderPen = new ImmutablePen(new ImmutableSolidColorBrush(coachBorder), 1.4, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            CoachHighlightPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(isDark ? (byte)80 : (byte)155, 255, 255, 255)), 1.4, lineCap: PenLineCap.Round);
            RipplePen = new ImmutablePen(accentBrush, 2.0);
            WhiteRipplePen = new ImmutablePen(whiteBrush, 2.0);
            RingTrackPen = new ImmutablePen(new ImmutableSolidColorBrush(ArcColor.WithOpacity(Colors.White, 0.34)), 2.6);
            HoldArcPen = new ImmutablePen(accentBrush, 3.2, lineCap: PenLineCap.Round);
            PullArcAccentPen = new ImmutablePen(accentBrush, 2.4, lineCap: PenLineCap.Round);
            PullArcMutedPen = new ImmutablePen(secondaryBrush, 2.2, lineCap: PenLineCap.Round);
            OnAccentGlyphPen = new ImmutablePen(onAccentBrush, 2.1, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            OnAccentCheckPen = new ImmutablePen(onAccentBrush, 2.8, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            AccentGlyphPen = new ImmutablePen(accentBrush, 1.9, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            ForegroundGlyphPen = new ImmutablePen(fgBrush, 1.9, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            SecondaryGlyphPen = new ImmutablePen(secondaryBrush, 1.85, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            MutedGlyphPen = new ImmutablePen(textMutedBrush, 1.85, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

            var scrimColor = isDark ? Colors.Black : ArcColor.Lerp(Colors.Black, fg, 0.2);
            for (var s = 0; s <= OpacitySteps; s++)
            {
                var factor = s / (double)OpacitySteps;
                var accentStep = new ImmutableSolidColorBrush(accent, factor);
                var whiteStep = new ImmutableSolidColorBrush(Colors.White, factor);
                AccentFillSteps[s] = accentStep;
                WhiteFillSteps[s] = whiteStep;
                ScrimSteps[s] = new ImmutableSolidColorBrush(scrimColor, factor);
                RipplePenSteps[s] = new ImmutablePen(accentStep, 2.0);
                WhiteRipplePenSteps[s] = new ImmutablePen(whiteStep, 2.0);
            }

            for (var i = 0; i < TrailPens.Length; i++)
            {
                var width = 2.0 + (4.5 * ((i + 1) / (double)TrailPens.Length));
                TrailPens[i] = new ImmutablePen(accentBrush, width, lineCap: PenLineCap.Round);
                var steps = TrailPenSteps[i] ??= new ImmutablePen[OpacitySteps + 1];
                for (var s = 0; s <= OpacitySteps; s++)
                {
                    steps[s] = new ImmutablePen(AccentFillSteps[s], width, lineCap: PenLineCap.Round);
                }
            }

            AlbumTiles[0] = Gradient(isDark ? "#2A364F" : "#7E9CC6", isDark ? "#4D3B5E" : "#C9A8CE");
            AlbumTiles[1] = Gradient(isDark ? "#234663" : "#4E89B8", isDark ? "#6B4E5C" : "#E4A88B");
            AlbumTiles[2] = Gradient(isDark ? "#22463E" : "#6AA896", isDark ? "#385266" : "#A6CBE0");
            AlbumTiles[3] = Gradient(isDark ? "#5A3832" : "#D68A6E", isDark ? "#352C4E" : "#8E7BB3");
            AlbumTiles[4] = Gradient(isDark ? "#2C4552" : "#6D9EB3", isDark ? "#2D3D4A" : "#B5CBD4");
            AlbumTiles[5] = Gradient(isDark ? "#4A3F32" : "#C9AE86", isDark ? "#3E323D" : "#B88C9E");

            PostMediaBrush = Gradient(isDark ? "#2B3258" : "#5D78B8", isDark ? "#7A4554" : "#E89F7B");
            PostSunHaloBrush = new ImmutableSolidColorBrush(Color.FromArgb(62, 255, 224, 182));
            PostMountainBackBrush = new ImmutableSolidColorBrush(Color.FromArgb(isDark ? (byte)135 : (byte)112, 28, 36, 66));
            PostMountainFrontBrush = new ImmutableSolidColorBrush(Color.FromArgb(isDark ? (byte)185 : (byte)150, 18, 24, 44));
        }

        private static ImmutableLinearGradientBrush Gradient(string fromHex, string toHex) =>
            new(
                [
                    new ImmutableGradientStop(0, Color.Parse(fromHex)),
                    new ImmutableGradientStop(1, Color.Parse(toHex))
                ],
                startPoint: new RelativePoint(0, 0, RelativeUnit.Relative),
                endPoint: new RelativePoint(1, 1, RelativeUnit.Relative));
    }

    private sealed class StageTexts : IDisposable
    {
        private readonly List<TextLayout> _all = new();

        public StageTexts(FontFamily family, StagePalette p)
        {
            var regular = new Typeface(family, FontStyle.Normal, FontWeight.Normal);
            var medium = new Typeface(family, FontStyle.Normal, FontWeight.Medium);
            var semi = new Typeface(family, FontStyle.Normal, FontWeight.SemiBold);

            InboxTitle = Make("Inbox", semi, 14, p.ForegroundBrush);
            InboxThreeUnread = Make("3 unread", medium, 11, p.AccentBrush);
            InboxTwoUnread = Make("2 unread", medium, 11, p.AccentBrush);
            ArchiveLabel = Make("Archive", medium, 11, p.OnAccentBrush);
            AvatarEl = Make("EL", semi, 11, p.AccentBrush);
            AvatarDp = Make("DP", semi, 11, p.TextSecondaryBrush);
            AvatarMp = Make("MP", semi, 11, p.TextSecondaryBrush);
            Msg0Sender = Make("Elena Lin", semi, 12, p.ForegroundBrush);
            Msg0Time = Make("2m", regular, 11, p.TextMutedBrush);
            Msg0Subject = Make("Release 2.4 notes", medium, 11.5, p.ForegroundBrush);
            Msg0Preview = Make("Ready for final QA pass before ship", regular, 11, p.TextMutedBrush);
            Msg1Sender = Make("David Park", medium, 12, p.ForegroundBrush);
            Msg1Time = Make("18m", regular, 11, p.TextMutedBrush);
            Msg1Subject = Make("Design tokens sync", regular, 11.5, p.TextSecondaryBrush);
            Msg1Preview = Make("Updated the spacing scale for cards", regular, 11, p.TextMutedBrush);
            Msg2Sender = Make("Maya Patel", medium, 12, p.ForegroundBrush);
            Msg2Time = Make("1h", regular, 11, p.TextMutedBrush);
            Msg2Subject = Make("Weekly metrics", regular, 11.5, p.TextSecondaryBrush);
            Msg2Preview = Make("Retention climbed 4.2% this sprint", regular, 11, p.TextMutedBrush);

            AlbumTitle = Make("Photos", semi, 14, p.ForegroundBrush);
            AlbumCount = Make("6 items", regular, 11, p.TextMutedBrush);
            AlpineTitle = Make("Alpine dawn", medium, 11, p.WhiteBrush);
            HoldPromptChip = Make("Hold", medium, 10.5, p.WhiteBrush);
            MenuShare = Make("Share photo", medium, 12, p.ForegroundBrush);
            MenuFavorite = Make("Add to favorites", medium, 12, p.ForegroundBrush);
            MenuCopy = Make("Copy link", medium, 12, p.ForegroundBrush);

            AvatarMk = Make("MK", semi, 11, p.AccentBrush);
            PostAuthor = Make("Mina Kim", semi, 12.5, p.ForegroundBrush);
            PostMeta = Make("Kyoto · 12m", regular, 11, p.TextMutedBrush);
            LikeCount128 = Make("128", medium, 12.5, p.ForegroundBrush);
            LikeCount129 = Make("129", semi, 12.5, p.AccentBrush);
            CommentCount = Make("14", regular, 12, p.TextSecondaryBrush);

            FeedTitle = Make("Activity", semi, 14, p.ForegroundBrush);
            FeedUpdatedAgo = Make("Updated 4m ago", regular, 11, p.TextMutedBrush);
            FeedJustNow = Make("Just now", medium, 11, p.AccentBrush);
            PullHintLabel = Make("Pull to refresh", medium, 11.5, p.TextSecondaryBrush);
            PullReleaseLabel = Make("Release to refresh", medium, 11.5, p.AccentBrush);
            PullRefreshingLabel = Make("Refreshing…", medium, 11.5, p.AccentBrush);
            NewBadge = Make("New", semi, 10.5, p.OnAccentBrush);
            FeedNewTitle = Make("Deploy #412 succeeded", semi, 12, p.ForegroundBrush);
            FeedRow0Title = Make("API latency dropped 18%", medium, 12, p.ForegroundBrush);
            FeedRow0Time = Make("4m ago", regular, 11, p.TextMutedBrush);
            FeedRow1Title = Make("PR #209 merged to main", medium, 12, p.ForegroundBrush);
            FeedRow1Time = Make("21m ago", regular, 11, p.TextMutedBrush);
            FeedRow2Title = Make("Nightly backup verified", medium, 12, p.ForegroundBrush);
            FeedRow2Time = Make("1h ago", regular, 11, p.TextMutedBrush);

            SummaryHeading = Make("All set", semi, 16, p.ForegroundBrush);
            SummarySub = Make("Every gesture ready to use", regular, 12.5, p.TextSecondaryBrush);
        }

        public TextLayout InboxTitle { get; }
        public TextLayout InboxThreeUnread { get; }
        public TextLayout InboxTwoUnread { get; }
        public TextLayout ArchiveLabel { get; }
        public TextLayout AvatarEl { get; }
        public TextLayout AvatarDp { get; }
        public TextLayout AvatarMp { get; }
        public TextLayout Msg0Sender { get; }
        public TextLayout Msg0Time { get; }
        public TextLayout Msg0Subject { get; }
        public TextLayout Msg0Preview { get; }
        public TextLayout Msg1Sender { get; }
        public TextLayout Msg1Time { get; }
        public TextLayout Msg1Subject { get; }
        public TextLayout Msg1Preview { get; }
        public TextLayout Msg2Sender { get; }
        public TextLayout Msg2Time { get; }
        public TextLayout Msg2Subject { get; }
        public TextLayout Msg2Preview { get; }
        public TextLayout AlbumTitle { get; }
        public TextLayout AlbumCount { get; }
        public TextLayout AlpineTitle { get; }
        public TextLayout HoldPromptChip { get; }
        public TextLayout MenuShare { get; }
        public TextLayout MenuFavorite { get; }
        public TextLayout MenuCopy { get; }
        public TextLayout AvatarMk { get; }
        public TextLayout PostAuthor { get; }
        public TextLayout PostMeta { get; }
        public TextLayout LikeCount128 { get; }
        public TextLayout LikeCount129 { get; }
        public TextLayout CommentCount { get; }
        public TextLayout FeedTitle { get; }
        public TextLayout FeedUpdatedAgo { get; }
        public TextLayout FeedJustNow { get; }
        public TextLayout PullHintLabel { get; }
        public TextLayout PullReleaseLabel { get; }
        public TextLayout PullRefreshingLabel { get; }
        public TextLayout NewBadge { get; }
        public TextLayout FeedNewTitle { get; }
        public TextLayout FeedRow0Title { get; }
        public TextLayout FeedRow0Time { get; }
        public TextLayout FeedRow1Title { get; }
        public TextLayout FeedRow1Time { get; }
        public TextLayout FeedRow2Title { get; }
        public TextLayout FeedRow2Time { get; }
        public TextLayout SummaryHeading { get; }
        public TextLayout SummarySub { get; }

        private TextLayout Make(string text, Typeface typeface, double size, IBrush brush)
        {
            var layout = new TextLayout(
                text,
                typeface,
                size,
                brush,
                TextAlignment.Left,
                TextWrapping.NoWrap,
                TextTrimming.None,
                null,
                FlowDirection.LeftToRight,
                double.PositiveInfinity,
                double.PositiveInfinity,
                double.NaN,
                -0.01 * size,
                1);
            _all.Add(layout);
            return layout;
        }

        public void Dispose()
        {
            for (var i = 0; i < _all.Count; i++)
            {
                _all[i].Dispose();
            }
            _all.Clear();
        }
    }
}
