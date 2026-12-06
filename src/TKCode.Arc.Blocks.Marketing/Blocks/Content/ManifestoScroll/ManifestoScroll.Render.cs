using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace TKCode.Arc;

/// <summary>
/// Custom-drawn surface inside <see cref="ManifestoScroll"/> that renders the editorial display typography, progress
/// rail, hairline divider, progressive calligraphic signature and signatory byline, and forwards pointer scrubbing on
/// the progress rail.
/// </summary>
internal sealed class ManifestoScrollSurface : Control
{
    private Cursor? _handCursor;

    internal ManifestoScroll? Owner { get; set; }

    protected override Size MeasureOverride(Size availableSize)
        => Owner is { } owner ? owner.MeasureManifesto(availableSize) : default;

    public override void Render(DrawingContext context)
    {
        if (Owner is { } owner)
        {
            owner.RenderManifesto(context, Bounds.Size);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (Owner is not { } owner)
        {
            return;
        }
        var point = e.GetPosition(this);
        var isTouch = e.Pointer.Type == PointerType.Touch;
        if (owner.HandleRailPointerMoved(point, isTouch))
        {
            e.Handled = true;
        }
        if (!isTouch)
        {
            Cursor = owner.IsPointInRail(point) ? (_handCursor ??= new Cursor(StandardCursorType.Hand)) : null;
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Owner is not { } owner)
        {
            return;
        }
        var point = e.GetPosition(this);
        if (owner.HandleRailPointerPressed(point, e.Pointer, this))
        {
            e.Handled = true;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (Owner is { } owner && owner.HandleRailPointerReleased(e.Pointer))
        {
            e.Handled = true;
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        Owner?.HandleRailPointerExited();
        Cursor = null;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        Owner?.HandleRailCaptureLost();
    }
}

/// <summary>
/// Rendering, cached brush/pen resources and interactive progress-rail hit-testing for <see cref="ManifestoScroll"/>.
/// </summary>
public partial class ManifestoScroll
{
    // Cached brushes and pens (rebuilt only on theme/brush change; zero per-frame allocations).
    private bool _drawingResourcesValid;
    private Color _foregroundColor = Colors.Black;
    private Color _highlightColor = Colors.RoyalBlue;
    private Color _mutedColor = Colors.Gray;
    private Color _secondaryColor = Colors.DimGray;
    private Color _railTrackColor = Colors.LightGray;
    private Color _ruleColor = Colors.LightGray;
    private IBrush? _ghostBrush;
    private IBrush? _highlightBrush;
    private IBrush? _inkBrush;
    private IBrush? _mutedBrush;
    private IBrush? _secondaryBrush;
    private IBrush? _railTrackBrush;
    private IBrush? _haloBrush;
    private IPen? _railTrackPen;
    private IPen? _railFillPen;
    private IPen? _rulePen;
    private IPen? _signaturePen;

    // Cached progress rail geometry for hit-testing & scrubbing (in surface coordinates).
    private Rect _railHitRect;
    private double _railTrackTop;
    private double _railTrackBottom;
    private double[] _railDotY = [];
    private double _railSignatureY;
    private int _hoveredRailIndex = -2; // -2 none, -1 signature dot, >=0 sentence dot
    private bool _draggingRail;

    internal void RenderManifesto(DrawingContext context, Size surfaceSize)
    {
        if (surfaceSize.Width <= 2.0 || surfaceSize.Height <= 2.0)
        {
            return;
        }

        // Transparent hit-test surface so pointer wheel and rail interactions work reliably anywhere over the block.
        context.FillRectangle(Brushes.Transparent, new Rect(surfaceSize));

        EnsureDrawingResources();

        var contentWidth = Math.Min(surfaceSize.Width, ContentMaxWidth);
        var contentLeft = Math.Max(0.0, (surfaceSize.Width - contentWidth) * 0.5);
        var showRail = ShowProgressRail && _slices.Count > 0 && contentWidth >= 180.0;
        var reserveRail = showRail ? Math.Min(RailWidth, contentWidth * 0.16) : 0.0;
        var textWidth = Math.Max(80.0, contentWidth - reserveRail);

        EnsureTypographyLayout(textWidth);
        EnsureMetaLayouts(textWidth);

        var editorialHeight = ComputeEditorialBlockHeight();
        var visibleStageHeight = _stageViewportHeight > 1.0
            ? Math.Min(_stageViewportHeight, surfaceSize.Height)
            : surfaceSize.Height;
        var pinRoom = Math.Max(0.0, surfaceSize.Height - visibleStageHeight);
        var clampedPin = Math.Clamp(_pinOffsetY, 0.0, pinRoom);
        var stageTop = clampedPin + Math.Max(0.0, (visibleStageHeight - editorialHeight) * 0.5);

        var y = stageTop;

        // 1. Optional editorial eyebrow label.
        if (_labelLayout is not null)
        {
            _labelLayout.Draw(context, new Point(contentLeft, y));
            y += _labelLayout.Height + 20.0;
        }

        // 2. Large-type manifesto words with reading-head illumination & sentence lock.
        if (_words.Count > 0)
        {
            DrawWords(context, contentLeft, y);
            y += _wordsBlockSize.Height;
        }

        // 3. Signature hairline rule, self-drawing calligraphic stroke & rising signatory byline.
        if (HasSignatureSection && _slices.Count > 0)
        {
            y += SignatureTopGap;
            DrawSignatureSection(context, contentLeft, y, textWidth);
        }

        // 4. Trailing interactive progress rail.
        if (showRail)
        {
            var railColumnX = contentLeft + textWidth + reserveRail * 0.55;
            DrawProgressRail(context, railColumnX, clampedPin, visibleStageHeight);
        }
        else
        {
            _railHitRect = default;
            _railDotY = [];
        }
    }

    private void DrawWords(DrawingContext context, double originX, double originY)
    {
        var lineHeight = _currentDisplayLineHeight;

        for (var i = 0; i < _words.Count; i++)
        {
            var word = _words[i];
            if (word.GhostLayout is null || word.HighlightLayout is null || word.InkLayout is null)
            {
                continue;
            }
            var slice = _slices[word.SentenceIndex];
            var state = ComputeWordState(slice, word.WordInSentence, word.TiltFactor);

            var drawX = originX + word.X;
            var drawY = originY + word.Y;

            var hasTransform = Math.Abs(state.OffsetY) > 0.05
                               || Math.Abs(state.TiltDegrees) > 0.02
                               || Math.Abs(state.PressScale - 1.0) > 0.001;

            DrawingContext.PushedState? transformState = null;
            if (hasTransform)
            {
                var cx = drawX + word.Width * 0.5;
                var cy = drawY + lineHeight * 0.52;
                var matrix = Matrix.CreateTranslation(-cx, -cy);
                if (Math.Abs(state.PressScale - 1.0) > 0.001)
                {
                    matrix *= Matrix.CreateScale(state.PressScale, state.PressScale);
                }
                if (Math.Abs(state.TiltDegrees) > 0.02)
                {
                    matrix *= Matrix.CreateRotation(state.TiltDegrees * (Math.PI / 180.0));
                }
                matrix *= Matrix.CreateTranslation(cx, cy + state.OffsetY);
                transformState = context.PushTransform(matrix);
            }

            try
            {
                var pt = new Point(drawX, drawY);
                if (state.IsLocked)
                {
                    if (word.IsEmphasized)
                    {
                        word.HighlightLayout.Draw(context, pt);
                    }
                    else if (state.LockSettle >= 0.995)
                    {
                        word.InkLayout.Draw(context, pt);
                    }
                    else if (state.LockSettle <= 0.005)
                    {
                        word.HighlightLayout.Draw(context, pt);
                    }
                    else
                    {
                        using (context.PushOpacity(1.0 - state.LockSettle))
                        {
                            word.HighlightLayout.Draw(context, pt);
                        }
                        using (context.PushOpacity(state.LockSettle))
                        {
                            word.InkLayout.Draw(context, pt);
                        }
                    }
                }
                else if (state.Reveal <= 0.005)
                {
                    // GhostOpacity is baked into _ghostBrush so unrevealed words draw with zero PushOpacity calls.
                    word.GhostLayout.Draw(context, pt);
                }
                else if (state.Reveal >= 0.995)
                {
                    word.HighlightLayout.Draw(context, pt);
                }
                else
                {
                    var ghostFade = 1.0 - state.Reveal * 0.85;
                    if (ghostFade > 0.005)
                    {
                        using (context.PushOpacity(ghostFade))
                        {
                            word.GhostLayout.Draw(context, pt);
                        }
                    }
                    using (context.PushOpacity(state.Reveal))
                    {
                        word.HighlightLayout.Draw(context, pt);
                    }
                }
            }
            finally
            {
                transformState?.Dispose();
            }
        }
    }

    private void DrawSignatureSection(DrawingContext context, double x, double y, double maxWidth)
    {
        var sigProgress = SignatureDrawProgress;
        var bylineReveal = BylineRevealProgress;

        // Subtle horizontal rule expanding smoothly as the final sentence locks.
        var ruleReveal = Math.Clamp(sigProgress * 2.2, 0.0, 1.0);
        if (ruleReveal > 0.005 && _rulePen is not null)
        {
            var ruleWidth = Math.Min(maxWidth, Math.Max(SignatureWidth * 1.15, 220.0)) * EaseOutCubic(ruleReveal);
            context.DrawLine(_rulePen, new Point(x, y), new Point(x + ruleWidth, y));
        }

        var cursorY = y + 20.0;

        // Progressive calligraphic signature curve.
        if (_signatureTotalLength > 0.0 && sigProgress > 0.002 && _signaturePen is not null)
        {
            var boxWidth = Math.Min(maxWidth, SignatureWidth);
            var boxHeight = SignatureHeight;
            var src = _signatureSourceBounds;
            var scale = Math.Min(boxWidth / Math.Max(1.0, src.Width), boxHeight / Math.Max(1.0, src.Height));
            var offsetX = x - src.X * scale;
            var offsetY = cursorY + (boxHeight - src.Height * scale) * 0.5 - src.Y * scale;

            StreamGeometry? geometryToDraw;
            Point tip;
            if (sigProgress >= 0.999)
            {
                geometryToDraw = _fullSignatureGeometry;
                tip = _cachedSigTip;
            }
            else
            {
                if (_partialSignatureGeometry is null || Math.Abs(sigProgress - _cachedPartialSigProgress) > 0.0005)
                {
                    _partialSignatureGeometry = BuildSignatureGeometry(sigProgress, out _cachedSigTip);
                    _cachedPartialSigProgress = sigProgress;
                }
                geometryToDraw = _partialSignatureGeometry;
                tip = _cachedSigTip;
            }

            if (geometryToDraw is not null)
            {
                var matrix = Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(offsetX, offsetY);
                using (context.PushTransform(matrix))
                {
                    context.DrawGeometry(null, _signaturePen, geometryToDraw);
                }

                // Live ink nib glint while actively drawing in full motion.
                if (IsFullMotion && sigProgress > 0.01 && sigProgress < 0.99 && _highlightBrush is not null)
                {
                    var nibPoint = new Point(tip.X * scale + offsetX, tip.Y * scale + offsetY);
                    var nibRadius = Math.Max(2.0, SignatureStrokeWidth * 0.95);
                    if (_haloBrush is not null)
                    {
                        context.DrawEllipse(_haloBrush, null, nibPoint, nibRadius * 2.2, nibRadius * 2.2);
                    }
                    context.DrawEllipse(_highlightBrush, null, nibPoint, nibRadius, nibRadius);
                }
            }

            cursorY += boxHeight + 12.0;
        }

        // Rising signatory name & role.
        if (bylineReveal > 0.005 && (_authorNameLayout is not null || _authorRoleLayout is not null))
        {
            var riseY = IsFullMotion ? (1.0 - bylineReveal) * 12.0 : 0.0;
            using (context.PushOpacity(bylineReveal))
            {
                var textY = cursorY + riseY;
                if (_authorNameLayout is not null)
                {
                    _authorNameLayout.Draw(context, new Point(x, textY));
                    textY += _authorNameLayout.Height + 2.0;
                }
                if (_authorRoleLayout is not null)
                {
                    _authorRoleLayout.Draw(context, new Point(x, textY));
                }
            }
        }
    }

    private void DrawProgressRail(DrawingContext context, double railX, double stageTop, double stageHeight)
    {
        var isCompact = PseudoClasses.Contains(CompactPseudoClass);
        var maxTrackHeight = isCompact ? CompactRailMaxHeight : RailMaxHeight;
        var trackHeight = Math.Clamp(stageHeight * 0.42, 72.0, maxTrackHeight);
        var trackTop = stageTop + Math.Max(16.0, (stageHeight - trackHeight) * 0.5);
        var trackBottom = trackTop + trackHeight;

        _railTrackTop = trackTop;
        _railTrackBottom = trackBottom;
        _railHitRect = new Rect(railX - 18.0, trackTop - 16.0, 36.0, trackHeight + 32.0);

        if (_railDotY.Length != _slices.Count)
        {
            _railDotY = new double[_slices.Count];
        }

        // Background track line.
        if (_railTrackPen is not null)
        {
            context.DrawLine(_railTrackPen, new Point(railX, trackTop), new Point(railX, trackBottom));
        }

        // Active fill bar descending along the track.
        var fillY = trackTop + trackHeight * Math.Clamp(_displayProgress, 0.0, 1.0);
        if (fillY > trackTop + 0.5 && _railFillPen is not null)
        {
            context.DrawLine(_railFillPen, new Point(railX, trackTop), new Point(railX, fillY));
        }

        // Sentence dots.
        for (var i = 0; i < _slices.Count; i++)
        {
            var slice = _slices[i];
            var normalized = slice.Start + (slice.End - slice.Start) * 0.5;
            var dotY = trackTop + trackHeight * Math.Clamp(normalized, 0.0, 1.0);
            _railDotY[i] = dotY;

            var isActive = i == ActiveSentenceIndex && !IsSignatureComplete;
            var isLocked = i < _sentenceLocked.Length && _sentenceLocked[i];
            var isHovered = _hoveredRailIndex == i;

            if ((isActive || isHovered) && _haloBrush is not null)
            {
                context.DrawEllipse(_haloBrush, null, new Point(railX, dotY), 9.0, 9.0);
            }

            var radius = isActive ? 4.5 : (isHovered ? 4.2 : (isLocked ? 3.5 : 3.0));
            var brush = isActive || isHovered ? _highlightBrush : (isLocked ? _inkBrush : _railTrackBrush);
            if (brush is not null)
            {
                context.DrawEllipse(brush, null, new Point(railX, dotY), radius, radius);
            }
        }

        // Signature milestone mark at the bottom of the rail.
        if (HasSignatureSection)
        {
            _railSignatureY = trackBottom;
            var sigDone = IsSignatureComplete;
            var sigHovered = _hoveredRailIndex == -1;
            if ((sigDone || sigHovered) && _haloBrush is not null)
            {
                context.DrawEllipse(_haloBrush, null, new Point(railX, trackBottom), 9.0, 9.0);
            }
            var sigBrush = sigDone || sigHovered ? _highlightBrush : _railTrackBrush;
            var sigRadius = sigDone || sigHovered ? 4.5 : 3.2;
            if (sigBrush is not null)
            {
                context.DrawEllipse(sigBrush, null, new Point(railX, trackBottom), sigRadius, sigRadius);
            }
        }

        // Subtle step counter above the rail on wide screens.
        if (!isCompact && _slices.Count > 0)
        {
            EnsureCounterLayout();
            if (_counterLayout is not null)
            {
                var cx = railX - _counterLayout.WidthIncludingTrailingWhitespace * 0.5;
                var cy = trackTop - _counterLayout.Height - 12.0;
                _counterLayout.Draw(context, new Point(cx, cy));
            }
        }
    }

    internal bool IsPointInRail(Point point)
        => ShowProgressRail && _railHitRect.Width > 0 && _railHitRect.Contains(point);

    internal bool HandleRailPointerMoved(Point point, bool isTouch)
    {
        if (_draggingRail)
        {
            ScrubProgressFromRailY(point.Y);
            return true;
        }
        if (isTouch)
        {
            return false;
        }
        var hit = HitTestRailDot(point);
        if (hit != _hoveredRailIndex)
        {
            _hoveredRailIndex = hit;
            InvalidateSurface();
        }
        return false;
    }

    internal bool HandleRailPointerPressed(Point point, IPointer pointer, IInputElement captureTarget)
    {
        if (!IsPointInRail(point))
        {
            return false;
        }
        Focus(NavigationMethod.Pointer);
        var hit = HitTestRailDot(point);
        if (hit >= 0)
        {
            JumpToSentence(hit);
        }
        else if (hit == -1)
        {
            SetCurrentValue(ProgressProperty, 1.0);
        }
        else
        {
            ScrubProgressFromRailY(point.Y);
        }
        _draggingRail = true;
        pointer.Capture(captureTarget);
        return true;
    }

    internal bool HandleRailPointerReleased(IPointer pointer)
    {
        if (!_draggingRail)
        {
            return false;
        }
        _draggingRail = false;
        if (ReferenceEquals(pointer.Captured, _surface))
        {
            pointer.Capture(null);
        }
        return true;
    }

    internal void HandleRailPointerExited()
    {
        if (_hoveredRailIndex != -2)
        {
            _hoveredRailIndex = -2;
            InvalidateSurface();
        }
    }

    internal void HandleRailCaptureLost()
    {
        _draggingRail = false;
    }

    private int HitTestRailDot(Point point)
    {
        if (!IsPointInRail(point))
        {
            return -2;
        }
        var bestIndex = -2;
        var bestDist = 14.0;
        for (var i = 0; i < _railDotY.Length; i++)
        {
            var dist = Math.Abs(point.Y - _railDotY[i]);
            if (dist < bestDist)
            {
                bestDist = dist;
                bestIndex = i;
            }
        }
        if (HasSignatureSection)
        {
            var sigDist = Math.Abs(point.Y - _railSignatureY);
            if (sigDist < bestDist)
            {
                bestIndex = -1;
            }
        }
        return bestIndex;
    }

    private void ScrubProgressFromRailY(double y)
    {
        var trackHeight = _railTrackBottom - _railTrackTop;
        if (trackHeight <= 1.0)
        {
            return;
        }
        var next = Math.Clamp((y - _railTrackTop) / trackHeight, 0.0, 1.0);
        SetCurrentValue(ProgressProperty, next);
    }

    private void EnsureDrawingResources()
    {
        if (_drawingResourcesValid)
        {
            return;
        }
        _foregroundColor = ResolveColor(Foreground, Colors.Black);
        _highlightColor = ResolveColor(HighlightInk, Colors.RoyalBlue);
        _mutedColor = ResolveColor(MutedInk, Colors.Gray);
        _secondaryColor = ResolveColor(SecondaryInk, _mutedColor);
        _railTrackColor = ResolveColor(RailTrackInk, ArcColor.WithOpacity(_mutedColor, 0.45));
        _ruleColor = ResolveColor(RuleInk, ArcColor.WithOpacity(_railTrackColor, 0.6));

        var ghostOpacity = Math.Clamp(GhostOpacity, 0.05, 0.65);
        var railTrackBrush = new ImmutableSolidColorBrush(_railTrackColor);
        var highlightBrush = new ImmutableSolidColorBrush(_highlightColor);
        var inkBrush = new ImmutableSolidColorBrush(_foregroundColor);
        _ghostBrush = new ImmutableSolidColorBrush(ArcColor.WithOpacity(_mutedColor, ghostOpacity));
        _highlightBrush = highlightBrush;
        _inkBrush = inkBrush;
        _mutedBrush = new ImmutableSolidColorBrush(_mutedColor);
        _secondaryBrush = new ImmutableSolidColorBrush(_secondaryColor);
        _railTrackBrush = railTrackBrush;
        _haloBrush = new ImmutableSolidColorBrush(ArcColor.WithOpacity(_highlightColor, 0.22));

        _railTrackPen = new ImmutablePen(railTrackBrush, 2.0, lineCap: PenLineCap.Round);
        _railFillPen = new ImmutablePen(highlightBrush, 2.0, lineCap: PenLineCap.Round);
        _rulePen = new ImmutablePen(new ImmutableSolidColorBrush(_ruleColor), 1.0, lineCap: PenLineCap.Round);
        _signaturePen = new ImmutablePen(
            inkBrush,
            Math.Max(1.0, SignatureStrokeWidth),
            lineCap: PenLineCap.Round,
            lineJoin: PenLineJoin.Round);

        _drawingResourcesValid = true;
    }

    private void InvalidateDrawingResources()
    {
        _drawingResourcesValid = false;
    }

    private static Color ResolveColor(IBrush? brush, Color fallback)
        => brush is ISolidColorBrush solid ? solid.Color : fallback;
}
