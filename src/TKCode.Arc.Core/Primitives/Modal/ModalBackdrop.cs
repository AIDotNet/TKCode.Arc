using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.VisualTree;
using TKCode.Arc.DesignTokens;

namespace TKCode.Arc.Primitives;

/// <summary>
/// The blurred backdrop behind the modals of a window: a snapshot of the content under the overlay layer, taken at half
/// size, blurred once and drawn scaled up over that content (at the bottom of the overlay layer, under every modal).
/// <see cref="ModalStack"/> fades it in and out with the scrim through <see cref="Visual.Opacity"/>.
/// </summary>
/// <remarks>
/// A blur set as the content's <see cref="Visual.Effect"/> re-blurs the whole window on every frame: on a Retina Metal
/// window each frame takes several window-sized scratch textures (3072x2048, about 24 MB each), and the driver keeps
/// them after the modal closes. The snapshot costs one half-size render and one small blur when the modal opens,
/// about 1.5 MB that is released when it closes, and nothing per frame. The content behind the modal is frozen while
/// it is blurred; <see cref="ModalStack"/> takes a new snapshot when the content is resized or the theme changes.
/// </remarks>
internal sealed class ModalBackdrop : Control
{
    /// <summary>Snapshot size relative to the content size in DIPs (a quarter of the pixels on a Retina display).</summary>
    internal const double SnapshotScale = 0.5;

    private readonly RenderTargetBitmap _blurred;
    private readonly Rect _sourceRect;

    private ModalBackdrop(RenderTargetBitmap blurred, Rect sourceRect)
    {
        _blurred = blurred;
        _sourceRect = sourceRect;
        IsHitTestVisible = false;
        Focusable = false;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.MediumQuality);
    }

    /// <summary>The size of the content the snapshot was taken from.</summary>
    public Size ContentSize { get; private init; }

    /// <summary>The blur radius (content DIPs) the snapshot was blurred with.</summary>
    public double Radius { get; private init; }

    /// <summary>The source rectangle drawn from <see cref="BlurredBitmap"/>.</summary>
    internal Rect SourceRect => _sourceRect;

    /// <summary>The 96-DPI blurred bitmap drawn over the content.</summary>
    internal RenderTargetBitmap BlurredBitmap => _blurred;

    /// <summary>Opaque/tinted background fills painted beneath the content snapshot (outermost to innermost).</summary>
    internal IReadOnlyList<IBrush> BackdropFills { get; private init; } = Array.Empty<IBrush>();

    /// <summary>
    /// Snapshots <paramref name="content"/> and blurs it by <paramref name="radius"/> DIPs; null when the content has no
    /// size or the platform cannot render to a bitmap (the modal then opens without a blur).
    /// </summary>
    public static ModalBackdrop? Capture(Visual content, double radius)
    {
        var size = content.Bounds.Size;
        if (size.Width < 1 || size.Height < 1 || radius <= 0)
        {
            return null;
        }
        var width = Math.Max(1, (int)Math.Ceiling(size.Width * SnapshotScale));
        var height = Math.Max(1, (int)Math.Ceiling(size.Height * SnapshotScale));
        var blurRadius = radius * SnapshotScale;
        // Room for the blur kernel on every side, filled by stretching the edge pixels outward: a blur fades to
        // transparent past its input, which would let the sharp content show through along the window edges.
        var margin = (int)Math.Ceiling(blurRadius * 2) + 2;
        var fills = ResolveBackdropFills(content);
        RenderTargetBitmap? blurred = null;
        try
        {
            using var snapshot = CaptureSnapshot(content, size, width, height, fills);

            var source = new EdgeExtendedImage(snapshot, width, height, margin) { Effect = ArcBlur.Get(blurRadius) };
            var full = new Size(width + 2 * margin, height + 2 * margin);
            source.Measure(full);
            source.Arrange(new Rect(full));
            blurred = new RenderTargetBitmap(new PixelSize(width + 2 * margin, height + 2 * margin), new Vector(96, 96));
            blurred.Render(source);
        }
        catch (Exception)
        {
            blurred?.Dispose();
            return null;
        }
        var scaledWidth = Math.Min(width, size.Width * SnapshotScale);
        var scaledHeight = Math.Min(height, size.Height * SnapshotScale);
        return new ModalBackdrop(blurred, new Rect(margin, margin, scaledWidth, scaledHeight))
        {
            ContentSize = size,
            Radius = radius,
            BackdropFills = fills
        };
    }

    /// <summary>
    /// Captures <paramref name="content"/> into a 96-DPI bitmap at <see cref="SnapshotScale"/> size.
    /// Avalonia.Skia applies a hidden <c>_postTransform</c> whenever a <see cref="RenderTargetBitmap"/> has DPI != 96;
    /// any <c>RestoreCanvas()</c> (after clips or <see cref="BoxShadows"/>) clears its cached transform so the next
    /// <c>PushTransform</c> re-applies the DPI scale a second time, doubling/shifting child text and icons (#232, #265).
    /// Keeping the target at 96 DPI avoids <c>_postTransform</c> completely while <see cref="VisualBrush"/> renders the
    /// content at half scale over the resolved opaque background fills so sharp underlying text never bleeds through.
    /// </summary>
    internal static RenderTargetBitmap CaptureSnapshot(Visual content, Size size, int width, int height, IReadOnlyList<IBrush> backdropFills)
    {
        var snapshot = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
        try
        {
            using (var context = snapshot.CreateDrawingContext())
            {
                var fullRect = new Rect(0, 0, width, height);
                for (var i = 0; i < backdropFills.Count; i++)
                {
                    context.FillRectangle(backdropFills[i], fullRect);
                }
                var brush = new VisualBrush(content)
                {
                    Stretch = Stretch.None,
                    AlignmentX = AlignmentX.Left,
                    AlignmentY = AlignmentY.Top,
                    SourceRect = new RelativeRect(0, 0, size.Width, size.Height, RelativeUnit.Absolute),
                    DestinationRect = new RelativeRect(0, 0, size.Width, size.Height, RelativeUnit.Absolute)
                };
                using (context.PushTransform(Matrix.CreateScale(SnapshotScale, SnapshotScale)))
                {
                    context.FillRectangle(brush, new Rect(size));
                }
            }
            return snapshot;
        }
        catch
        {
            snapshot.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Resolves the background brush(es) behind <paramref name="content"/> from outermost to innermost so transparent
    /// regions of <paramref name="content"/> (such as <c>PART_ContentPresenter</c>, whose window background sits on an
    /// ancestor <c>Border</c>) are filled opaquely before blurring.
    /// </summary>
    internal static IReadOnlyList<IBrush> ResolveBackdropFills(Visual content)
    {
        List<IBrush>? fills = null;
        var hasOpaque = false;
        Visual? previousVisual = null;
        IBrush? previousBrush = null;

        foreach (var ancestor in content.GetVisualAncestors())
        {
            var brush = GetBackground(ancestor);
            if (brush is null || IsFullyTransparent(brush))
            {
                continue;
            }
            // Skip a TemplatedControl's Background when its template child (e.g. Window's root Border) already
            // contributed the same brush via TemplateBinding, avoiding double-painting a semi-transparent tint.
            if (ancestor is TemplatedControl
                && ReferenceEquals(previousBrush, brush)
                && previousVisual is StyledElement styledPrevious
                && ReferenceEquals(styledPrevious.TemplatedParent, ancestor))
            {
                continue;
            }
            fills ??= new List<IBrush>(2);
            fills.Add(brush);
            previousVisual = ancestor;
            previousBrush = brush;
            if (IsOpaque(brush))
            {
                hasOpaque = true;
                break;
            }
        }

        if (!hasOpaque && TryFindBackgroundToken(content) is { } tokenBrush)
        {
            fills ??= new List<IBrush>(1);
            fills.Add(tokenBrush);
        }

        if (fills is null || fills.Count == 0)
        {
            return Array.Empty<IBrush>();
        }

        // Ancestors were collected innermost-first; reverse so we paint outermost-first.
        if (fills.Count > 1)
        {
            fills.Reverse();
        }
        return fills;
    }

    private static IBrush? GetBackground(Visual visual) => visual switch
    {
        Border border => border.Background,
        Panel panel => panel.Background,
        ContentPresenter presenter => presenter.Background,
        TemplatedControl templated => templated.Background,
        _ => null
    };

    private static bool IsFullyTransparent(IBrush brush)
        => brush.Opacity <= 0 || (brush is ISolidColorBrush solid && solid.Color.A == 0);

    private static bool IsOpaque(IBrush brush)
        => brush is ISolidColorBrush solid && solid.Color.A == 255 && solid.Opacity >= 1;

    private static IBrush? TryFindBackgroundToken(Visual content)
    {
        if (content is StyledElement styled
            && styled.TryFindResource(ArcDesignTokens.Key(ArcDesignTokenKind.Background), styled.ActualThemeVariant, out var value))
        {
            if (value is IBrush brush && !IsFullyTransparent(brush))
            {
                return brush;
            }
            if (value is Color color && color.A > 0)
            {
                return new ImmutableSolidColorBrush(color);
            }
        }
        return null;
    }

    public override void Render(DrawingContext context)
    {
        if (Bounds.Width > 0 && Bounds.Height > 0)
        {
            context.DrawImage(_blurred, _sourceRect, new Rect(Bounds.Size));
        }
    }

    /// <summary>Releases the blurred bitmap (its GPU surface).</summary>
    public void Release() => _blurred.Dispose();

    /// <summary>
    /// The snapshot drawn at its pixel size inside a margin that repeats its edge pixels: the input of the one-time
    /// blur. Rendered into a bitmap only, never mounted.
    /// </summary>
    private sealed class EdgeExtendedImage(Bitmap snapshot, int width, int height, int margin) : Control
    {
        public override void Render(DrawingContext context)
        {
            // Both snapshot and the blurred target are 96 DPI, so DIPs and pixels match 1:1.
            static Rect Src(double x, double y, double w, double h) => new(x, y, w, h);
            double m = margin, w = width, h = height;

            context.DrawImage(snapshot, Src(0, 0, w, h), new Rect(m, m, w, h));
            // Edges: the outermost row or column stretched across the margin.
            context.DrawImage(snapshot, Src(0, 0, w, 1), new Rect(m, 0, w, m));
            context.DrawImage(snapshot, Src(0, h - 1, w, 1), new Rect(m, m + h, w, m));
            context.DrawImage(snapshot, Src(0, 0, 1, h), new Rect(0, m, m, h));
            context.DrawImage(snapshot, Src(w - 1, 0, 1, h), new Rect(m + w, m, m, h));
            // Corners: the corner pixel.
            context.DrawImage(snapshot, Src(0, 0, 1, 1), new Rect(0, 0, m, m));
            context.DrawImage(snapshot, Src(w - 1, 0, 1, 1), new Rect(m + w, 0, m, m));
            context.DrawImage(snapshot, Src(0, h - 1, 1, 1), new Rect(0, m + h, m, m));
            context.DrawImage(snapshot, Src(w - 1, h - 1, 1, 1), new Rect(m + w, m + h, m, m));
        }
    }
}
