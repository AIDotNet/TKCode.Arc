using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace TKCode.Arc;

/// <summary>
/// The Avalonia stand-in for Arc's View Transition: a snapshot of the old window sits in the overlay layer while the
/// new theme is applied underneath, then its clip opens by variant (circle from the trigger, an eclipsing disc, a
/// centre seam, a rising edge) and the snapshot is removed. Skipped under reduced motion and Off.
/// </summary>
internal static class ThemeSwitcherTransition
{
    /// <summary>Duration and easing of the reveal (Arc's transition CSS is not part of the free source).</summary>
    private static readonly TimeSpan Duration = ArcMotionPresets.Considered;

    public static async Task RunAsync(Visual trigger, ThemeSwitcherVariant variant, Func<Task> apply)
    {
        var topLevel = TopLevel.GetTopLevel(trigger);
        var layer = OverlayLayer.GetOverlayLayer(trigger);
        if (topLevel is not null && layer is not null && layer.Bounds.Width <= 0)
        {
            // A layer manager creates its overlay layer the first time it is asked for (here, when nothing has opened a
            // popup yet); one layout pass sizes it.
            topLevel.UpdateLayout();
        }
        var modalStack = topLevel is not null ? ModalStack.Find(topLevel) : null;
        if (topLevel is null || layer is null || !ArcMotion.IsFull(trigger) || layer.Bounds.Width <= 0 || layer.Bounds.Height <= 0)
        {
            var before = modalStack?.BackdropGeneration ?? 0;
            await apply();
            modalStack?.EnsureBackdropRefreshedSince(before);
            return;
        }
        var offset = layer.TranslatePoint(default, topLevel) ?? default;
        var origin = trigger.TranslatePoint(new Point(trigger.Bounds.Width / 2, trigger.Bounds.Height / 2), layer) ?? default;
        RenderTargetBitmap? snapshot = null;
        Rect sourceRect;
        try
        {
            snapshot = CaptureSnapshot(topLevel, topLevel.RenderScaling, out sourceRect);
        }
        catch (Exception)
        {
            // No snapshot (for example a platform without render targets): switch without the transition.
            snapshot?.Dispose();
            var before = modalStack?.BackdropGeneration ?? 0;
            await apply();
            modalStack?.EnsureBackdropRefreshedSince(before);
            return;
        }
        var overlay = new ThemeSwitcherSnapshot(snapshot, variant, origin, offset, topLevel.Bounds.Size, sourceRect)
        {
            Width = layer.Bounds.Width,
            Height = layer.Bounds.Height,
            ZIndex = int.MaxValue
        };
        // Before it can be drawn: the theme is applied beneath it from here on, and a frame may be painted at any point.
        overlay.CoverWindow();
        layer.Children.Add(overlay);
        var backdropGeneration = modalStack?.BackdropGeneration ?? 0;
        try
        {
            await apply();
            // Let the new theme lay out and paint once under the snapshot before revealing it.
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            modalStack?.EnsureBackdropRefreshedSince(backdropGeneration);
            await overlay.PlayAsync(Duration);
        }
        finally
        {
            layer.Children.Remove(overlay);
            snapshot.Dispose();
        }
    }

    /// <summary>
    /// Captures <paramref name="topLevel"/> into a 96-DPI bitmap sized to physical pixels.
    /// Avalonia.Skia applies a hidden <c>_postTransform</c> whenever a <see cref="RenderTargetBitmap"/> has DPI != 96;
    /// any <c>RestoreCanvas()</c> (e.g. after <see cref="BoxShadows"/> on the hovered switcher button or a clip) clears
    /// its cached transform so the next <c>PushTransform</c> reads the already-scaled canvas matrix and applies the DPI
    /// scale a second time, shifting and enlarging child text (#232). Keeping the target at 96 DPI avoids
    /// <c>_postTransform</c> completely while a <see cref="VisualBrush"/> rasterizes scaled displays at full resolution.
    /// </summary>
    internal static RenderTargetBitmap CaptureSnapshot(TopLevel topLevel, double scaling, out Rect sourceRect)
    {
        var effectiveScaling = double.IsFinite(scaling) && scaling > 0 ? scaling : 1.0;
        var size = topLevel.Bounds.Size;
        var pixelWidth = Math.Max(1, (int)Math.Ceiling(size.Width * effectiveScaling));
        var pixelHeight = Math.Max(1, (int)Math.Ceiling(size.Height * effectiveScaling));
        var snapshot = new RenderTargetBitmap(new PixelSize(pixelWidth, pixelHeight), new Vector(96, 96));
        try
        {
            if (Math.Abs(effectiveScaling - 1.0) <= 0.001)
            {
                snapshot.Render(topLevel);
                sourceRect = new Rect(0, 0, pixelWidth, pixelHeight);
            }
            else
            {
                using (var context = snapshot.CreateDrawingContext())
                {
                    var brush = new VisualBrush(topLevel)
                    {
                        Stretch = Stretch.None,
                        AlignmentX = AlignmentX.Left,
                        AlignmentY = AlignmentY.Top,
                        SourceRect = new RelativeRect(0, 0, size.Width, size.Height, RelativeUnit.Absolute),
                        DestinationRect = new RelativeRect(0, 0, size.Width, size.Height, RelativeUnit.Absolute)
                    };
                    using (context.PushTransform(Matrix.CreateScale(effectiveScaling, effectiveScaling)))
                    {
                        context.FillRectangle(brush, new Rect(size));
                    }
                }
                sourceRect = new Rect(
                    0,
                    0,
                    Math.Min(pixelWidth, size.Width * effectiveScaling),
                    Math.Min(pixelHeight, size.Height * effectiveScaling));
            }
            return snapshot;
        }
        catch
        {
            snapshot.Dispose();
            throw;
        }
    }
}

/// <summary>The old window, drawn over the new one and clipped to the part not yet revealed.</summary>
internal sealed class ThemeSwitcherSnapshot : Control
{
    private readonly Bitmap _image;
    private readonly ThemeSwitcherVariant _variant;
    private readonly Point _origin;
    private readonly Point _offset;
    private readonly Size _imageSize;
    private readonly Rect _sourceRect;
    private readonly RectangleGeometry _bounds = new();
    private readonly EllipseGeometry _disc = new();
    private readonly RectangleGeometry _seam = new();
    private readonly CombinedGeometry _clip;
    private MotionValue<double>? _progress;

    public ThemeSwitcherSnapshot(Bitmap image, ThemeSwitcherVariant variant, Point origin, Point offset, Size imageSize, Rect? sourceRect = null)
    {
        _image = image;
        _variant = variant;
        _origin = origin;
        _offset = offset;
        _imageSize = imageSize;
        _sourceRect = sourceRect ?? SourceRect(image);
        IsHitTestVisible = true;
        _clip = new CombinedGeometry(GeometryCombineMode.Exclude, _bounds, variant == ThemeSwitcherVariant.Split ? _seam : _disc);
    }

    /// <summary>
    /// Sets the clip to the start of the reveal, the whole old window. Until then the clip is empty and nothing is drawn,
    /// which would show the new theme for as long as it takes to apply (issue #74).
    /// </summary>
    public void CoverWindow() => Update(0);

    /// <summary>The area the old window can be drawn in.</summary>
    internal Rect DrawnArea => _variant == ThemeSwitcherVariant.Rise ? new Rect(0, 0, _bounds.Rect.Width, _riseTop) : _bounds.Rect;

    public Task PlayAsync(TimeSpan duration)
    {
        _progress = new MotionValue<double>(this, 0, MotionVectors.Double);
        _progress.Changed += Update;
        Update(0);
        return _progress.AnimateTo(1, MotionSpec.Tween(duration, ArcEasings.InOut));
    }

    /// <summary>Moves the reveal shape (outside Render) and re-attaches it to the combined clip.</summary>
    private void Update(double p)
    {
        var w = Bounds.Width > 0 ? Bounds.Width : Width;
        var h = Bounds.Height > 0 ? Bounds.Height : Height;
        _bounds.Rect = new Rect(0, 0, w, h);
        switch (_variant)
        {
            case ThemeSwitcherVariant.Reveal:
            {
                // A circle from the trigger to the farthest corner.
                var reach = Math.Max(Math.Max(Distance(_origin, new Point(0, 0)), Distance(_origin, new Point(w, 0))),
                    Math.Max(Distance(_origin, new Point(0, h)), Distance(_origin, new Point(w, h))));
                SetDisc(_origin, reach * p);
                break;
            }
            case ThemeSwitcherVariant.Eclipse:
            {
                // A disc as wide as the diagonal crosses from the right and settles over the page.
                var radius = Math.Sqrt(w * w + h * h);
                SetDisc(new Point(w / 2 + (w / 2 + radius) * (1 - p), h / 2), radius);
                break;
            }
            case ThemeSwitcherVariant.Split:
                _seam.Rect = new Rect(w / 2 * (1 - p), 0, w * p, h);
                break;
        }
        _clip.Geometry2 = null;
        _clip.Geometry2 = _variant == ThemeSwitcherVariant.Split ? _seam : _disc;
        _riseTop = h * (1 - p);
        InvalidateVisual();
    }

    private double _riseTop;

    private void SetDisc(Point center, double radius)
    {
        _disc.Center = center;
        _disc.RadiusX = radius;
        _disc.RadiusY = radius;
    }

    private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>
    /// The whole bitmap as a draw source. <c>DrawImage</c> reads the source rectangle in pixels, while
    /// <see cref="Bitmap.Size"/> is in DIPs: on a scaled display (the snapshot is taken at the top level's render
    /// scaling) <c>new Rect(image.Size)</c> would cover only the top-left <c>1/scaling²</c> of the window and stretch it.
    /// </summary>
    internal static Rect SourceRect(Bitmap image) => new(0, 0, image.PixelSize.Width, image.PixelSize.Height);

    public override void Render(DrawingContext context)
    {
        var dest = new Rect(-_offset.X, -_offset.Y, _imageSize.Width, _imageSize.Height);
        var source = _sourceRect;
        if (_variant == ThemeSwitcherVariant.Rise)
        {
            if (_riseTop <= 0.5)
            {
                return;
            }
            using (context.PushClip(new Rect(0, 0, Bounds.Width, _riseTop)))
            {
                context.DrawImage(_image, source, dest);
            }
            return;
        }
        using (context.PushGeometryClip(_clip))
        {
            context.DrawImage(_image, source, dest);
        }
    }
}

/// <summary>
/// Applies light or dark through the application's <see cref="ArcThemeManager"/>: only the appearance changes, the rest of
/// the theme state (accent, token overrides, motion level) is kept by the manager. The switcher's own appearance follows
/// <c>ActualThemeVariant</c>, which the manager sets when it publishes.
/// </summary>
internal static class ThemeSwitcherThemeApplier
{
    public static Task ApplyAsync(Control context, bool dark)
    {
        var manager = ArcThemeManager.Current;
        if (manager is null)
        {
            return Task.CompletedTask;
        }
        return manager.ApplyAsync(t => t.Appearance(dark ? ArcAppearance.Dark : ArcAppearance.Light));
    }
}
