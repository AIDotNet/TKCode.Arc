using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using TKCode.Arc.Qr;

namespace TKCode.Arc;

/// <summary>
/// Vector self-drawn QR code surface (<c>PART_Canvas</c>). Builds and caches device-pixel-snapped
/// <see cref="StreamGeometry"/> instances for data modules (with horizontal run merging in Square mode to eliminate
/// sub-pixel seams at 125%/150% DPI) and finder patterns, using stack-allocated edge tables and direct packed cell
/// reads so geometry rebuilds allocate no closures and <see cref="Render"/> allocates nothing per frame.
/// </summary>
internal sealed class QrCodeCanvas : Control
{
    private const double MinIconScale = 0.10;
    private const double MaxIconScale = 0.30;

    private QrMatrix? _matrix;
    private int _quietZoneModules = 4;
    private QrModuleShape _moduleShape = QrModuleShape.Square;
    private QrFinderShape _finderShape = QrFinderShape.Auto;
    private IBrush? _moduleBrush;
    private IBrush? _finderBrush;
    private IBrush? _canvasBackground;
    private bool _excavateIcon;
    private double _iconScale = 0.22;
    private double _iconPadding = 4;

    private StreamGeometry? _dataGeometry;
    private StreamGeometry? _finderGeometry;
    private Size _builtSize;
    private double _builtScaling;
    private bool _geometryDirty = true;

    public QrCodeCanvas()
    {
        IsHitTestVisible = false;
    }

    public QrMatrix? Matrix
    {
        get => _matrix;
        set
        {
            if (ReferenceEquals(_matrix, value))
            {
                return;
            }
            _matrix = value;
            InvalidateGeometry();
        }
    }

    public int QuietZoneModules
    {
        get => _quietZoneModules;
        set
        {
            int clamped = Math.Clamp(value, 0, 8);
            if (_quietZoneModules == clamped)
            {
                return;
            }
            _quietZoneModules = clamped;
            InvalidateGeometry();
        }
    }

    public QrModuleShape ModuleShape
    {
        get => _moduleShape;
        set
        {
            if (_moduleShape == value)
            {
                return;
            }
            _moduleShape = value;
            InvalidateGeometry();
        }
    }

    public QrFinderShape FinderShape
    {
        get => _finderShape;
        set
        {
            if (_finderShape == value)
            {
                return;
            }
            _finderShape = value;
            InvalidateGeometry();
        }
    }

    public IBrush? ModuleBrush
    {
        get => _moduleBrush;
        set
        {
            if (ReferenceEquals(_moduleBrush, value))
            {
                return;
            }
            _moduleBrush = value;
            InvalidateVisual();
        }
    }

    public IBrush? FinderBrush
    {
        get => _finderBrush;
        set
        {
            if (ReferenceEquals(_finderBrush, value))
            {
                return;
            }
            _finderBrush = value;
            InvalidateVisual();
        }
    }

    public IBrush? CanvasBackground
    {
        get => _canvasBackground;
        set
        {
            if (ReferenceEquals(_canvasBackground, value))
            {
                return;
            }
            _canvasBackground = value;
            InvalidateVisual();
        }
    }

    /// <summary>Updates centered icon excavation parameters without causing a layout pass.</summary>
    public void SetIconExcavation(bool enabled, double iconScale, double iconPadding)
    {
        double clampedScale = Math.Clamp(iconScale, MinIconScale, MaxIconScale);
        double clampedPadding = Math.Max(0, iconPadding);
        if (_excavateIcon == enabled
            && Math.Abs(_iconScale - clampedScale) < 0.0001
            && Math.Abs(_iconPadding - clampedPadding) < 0.0001)
        {
            return;
        }
        _excavateIcon = enabled;
        _iconScale = clampedScale;
        _iconPadding = clampedPadding;
        InvalidateGeometry();
    }

    /// <summary>Effective fraction of the symbol side length excavated at the center (0 when no icon is active).</summary>
    public double ExcavationFraction => ComputeExcavationFraction(Bounds.Size);

    /// <summary>Computes the symbol rect (excluding quiet zone) inside <paramref name="bounds"/> for centering icons.</summary>
    public Rect GetSymbolRect(Size bounds)
    {
        if (_matrix is null || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return default;
        }
        double side = Math.Min(bounds.Width, bounds.Height);
        double offsetX = (bounds.Width - side) * 0.5;
        double offsetY = (bounds.Height - side) * 0.5;
        int totalModules = _matrix.Size + _quietZoneModules * 2;
        double moduleSize = side / totalModules;
        double q = _quietZoneModules * moduleSize;
        double symSide = _matrix.Size * moduleSize;
        return new Rect(offsetX + q, offsetY + q, symSide, symSide);
    }

    private double ComputeExcavationFraction(Size bounds)
    {
        if (!_excavateIcon || _matrix is null)
        {
            return 0;
        }
        double symbolSide = GetSymbolRect(bounds).Width;
        double padRatio = symbolSide > 0 ? _iconPadding * 2 / symbolSide : 0.04;
        return Math.Clamp(_iconScale + padRatio, _iconScale, 0.34);
    }

    private void InvalidateGeometry()
    {
        _geometryDirty = true;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        if (_canvasBackground is not null)
        {
            context.FillRectangle(_canvasBackground, bounds);
        }

        if (_matrix is null)
        {
            return;
        }

        var moduleBrush = _moduleBrush;
        if (moduleBrush is null)
        {
            return;
        }

        double scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
        if (scaling <= 0)
        {
            scaling = 1.0;
        }

        if (_geometryDirty || _builtSize != Bounds.Size || Math.Abs(_builtScaling - scaling) > 0.001)
        {
            RebuildGeometries(Bounds.Size, scaling);
        }

        if (_dataGeometry is not null)
        {
            context.DrawGeometry(moduleBrush, null, _dataGeometry);
        }

        if (_finderGeometry is not null)
        {
            context.DrawGeometry(_finderBrush ?? moduleBrush, null, _finderGeometry);
        }
    }

    private void RebuildGeometries(Size size, double scaling)
    {
        _builtSize = size;
        _builtScaling = scaling;
        _geometryDirty = false;
        _dataGeometry = null;
        _finderGeometry = null;

        var matrix = _matrix;
        if (matrix is null)
        {
            return;
        }

        double side = Math.Min(size.Width, size.Height);
        if (side <= 0)
        {
            return;
        }

        int matrixSize = matrix.Size;
        int quiet = _quietZoneModules;
        int totalModules = matrixSize + quiet * 2;
        double originX = (size.Width - side) * 0.5;
        double originY = (size.Height - side) * 0.5;
        double moduleSize = side / totalModules;

        // Compute integer module excavation range from the real layout size, keeping finder/format/timing intact.
        int exMin = int.MaxValue;
        int exMax = int.MinValue;
        double excavation = ComputeExcavationFraction(size);
        if (excavation > 0 && matrixSize >= 21)
        {
            double halfSpan = matrixSize * excavation * 0.5;
            double center = matrixSize * 0.5;
            exMin = Math.Max(8, (int)Math.Floor(center - halfSpan));
            exMax = Math.Min(matrixSize - 9, (int)Math.Ceiling(center + halfSpan) - 1);
            if (exMin > exMax)
            {
                exMin = int.MaxValue;
                exMax = int.MinValue;
            }
        }

        var finderShape = QrSvgExporter.ResolveFinderShape(_finderShape, _moduleShape);
        bool needSnappedEdges = _moduleShape == QrModuleShape.Square || finderShape == QrFinderShape.Square;
        // Max QR size is 177 -> 178 * 8 bytes = 1.4 KB on the stack (zero heap allocation).
        Span<double> edgeX = needSnappedEdges ? stackalloc double[matrixSize + 1] : Span<double>.Empty;
        Span<double> edgeY = needSnappedEdges ? stackalloc double[matrixSize + 1] : Span<double>.Empty;
        if (needSnappedEdges)
        {
            double invScale = 1.0 / scaling;
            for (int i = 0; i <= matrixSize; i++)
            {
                double offset = (quiet + i) * moduleSize;
                edgeX[i] = Math.Round((originX + offset) * scaling) * invScale;
                edgeY[i] = Math.Round((originY + offset) * scaling) * invScale;
            }
        }

        var cells = matrix.RawCells;
        var dataGeom = new StreamGeometry();
        using (var ctx = dataGeom.Open())
        {
            if (_moduleShape == QrModuleShape.Square)
            {
                for (int y = 0; y < matrixSize; y++)
                {
                    double y0 = edgeY[y];
                    double y1 = edgeY[y + 1];
                    int row = y * matrixSize;
                    bool inExRow = y >= exMin && y <= exMax;
                    int x = 0;
                    while (x < matrixSize)
                    {
                        if (!ShouldDrawCell(cells[row + x], inExRow && x >= exMin && x <= exMax))
                        {
                            x++;
                            continue;
                        }
                        int runStart = x;
                        x++;
                        while (x < matrixSize && ShouldDrawCell(cells[row + x], inExRow && x >= exMin && x <= exMax))
                        {
                            x++;
                        }
                        AddRect(ctx, edgeX[runStart], y0, edgeX[x], y1);
                    }
                }
            }
            else if (_moduleShape == QrModuleShape.Dots)
            {
                double radius = moduleSize * 0.42;
                var arcSize = new Size(radius, radius);
                for (int y = 0; y < matrixSize; y++)
                {
                    double cy = originY + (quiet + y + 0.5) * moduleSize;
                    int row = y * matrixSize;
                    bool inExRow = y >= exMin && y <= exMax;
                    for (int x = 0; x < matrixSize; x++)
                    {
                        if (!ShouldDrawCell(cells[row + x], inExRow && x >= exMin && x <= exMax))
                        {
                            continue;
                        }
                        double cx = originX + (quiet + x + 0.5) * moduleSize;
                        AddCircle(ctx, cx, cy, radius, arcSize);
                    }
                }
            }
            else
            {
                double inset = moduleSize * 0.05;
                double box = moduleSize - inset * 2;
                double radius = Math.Min(moduleSize * 0.26, box * 0.5);
                var arcSize = new Size(radius, radius);
                for (int y = 0; y < matrixSize; y++)
                {
                    double top = originY + (quiet + y) * moduleSize + inset;
                    int row = y * matrixSize;
                    bool inExRow = y >= exMin && y <= exMax;
                    for (int x = 0; x < matrixSize; x++)
                    {
                        if (!ShouldDrawCell(cells[row + x], inExRow && x >= exMin && x <= exMax))
                        {
                            continue;
                        }
                        double left = originX + (quiet + x) * moduleSize + inset;
                        AddRoundedRect(ctx, left, top, box, box, radius, arcSize);
                    }
                }
            }
        }
        _dataGeometry = dataGeom;

        var finderGeom = new StreamGeometry();
        using (var ctx = finderGeom.Open())
        {
            ctx.SetFillRule(FillRule.EvenOdd);
            DrawFinder(ctx, 0, 0, originX, originY, quiet, moduleSize, finderShape, edgeX, edgeY);
            DrawFinder(ctx, matrixSize - 7, 0, originX, originY, quiet, moduleSize, finderShape, edgeX, edgeY);
            DrawFinder(ctx, 0, matrixSize - 7, originX, originY, quiet, moduleSize, finderShape, edgeX, edgeY);
        }
        _finderGeometry = finderGeom;
    }

    private static bool ShouldDrawCell(byte cell, bool inExcavationBox)
    {
        if (!QrMatrix.IsDarkCell(cell))
        {
            return false;
        }
        var role = QrMatrix.RoleOf(cell);
        if (role is QrModuleRole.FinderOuter or QrModuleRole.FinderInner)
        {
            return false;
        }
        if (inExcavationBox && role is QrModuleRole.Data or QrModuleRole.Alignment)
        {
            return false;
        }
        return true;
    }

    private static void DrawFinder(
        StreamGeometryContext ctx,
        int col,
        int row,
        double originX,
        double originY,
        int quiet,
        double moduleSize,
        QrFinderShape shape,
        ReadOnlySpan<double> edgeX,
        ReadOnlySpan<double> edgeY)
    {
        if (shape == QrFinderShape.Square)
        {
            AddRect(ctx, edgeX[col], edgeY[row], edgeX[col + 7], edgeY[row + 7]);
            AddRect(ctx, edgeX[col + 1], edgeY[row + 1], edgeX[col + 6], edgeY[row + 6]);
            AddRect(ctx, edgeX[col + 2], edgeY[row + 2], edgeX[col + 5], edgeY[row + 5]);
            return;
        }

        double x = originX + (quiet + col) * moduleSize;
        double y = originY + (quiet + row) * moduleSize;

        if (shape == QrFinderShape.Circle)
        {
            double cx = x + 3.5 * moduleSize;
            double cy = y + 3.5 * moduleSize;
            double r0 = 3.5 * moduleSize;
            double r1 = 2.5 * moduleSize;
            double r2 = 1.5 * moduleSize;
            AddCircle(ctx, cx, cy, r0, new Size(r0, r0));
            AddCircle(ctx, cx, cy, r1, new Size(r1, r1));
            AddCircle(ctx, cx, cy, r2, new Size(r2, r2));
            return;
        }

        double rad0 = Math.Min(1.6 * moduleSize, 3.5 * moduleSize);
        double rad1 = Math.Min(1.0 * moduleSize, 2.5 * moduleSize);
        double rad2 = Math.Min(0.8 * moduleSize, 1.5 * moduleSize);
        AddRoundedRect(ctx, x, y, 7 * moduleSize, 7 * moduleSize, rad0, new Size(rad0, rad0));
        AddRoundedRect(ctx, x + moduleSize, y + moduleSize, 5 * moduleSize, 5 * moduleSize, rad1, new Size(rad1, rad1));
        AddRoundedRect(ctx, x + 2 * moduleSize, y + 2 * moduleSize, 3 * moduleSize, 3 * moduleSize, rad2, new Size(rad2, rad2));
    }

    private static void AddRect(StreamGeometryContext ctx, double x0, double y0, double x1, double y1)
    {
        ctx.BeginFigure(new Point(x0, y0), true);
        ctx.LineTo(new Point(x1, y0));
        ctx.LineTo(new Point(x1, y1));
        ctx.LineTo(new Point(x0, y1));
        ctx.EndFigure(true);
    }

    private static void AddCircle(StreamGeometryContext ctx, double cx, double cy, double r, Size arcSize)
    {
        if (r <= 0)
        {
            return;
        }
        ctx.BeginFigure(new Point(cx - r, cy), true);
        ctx.ArcTo(new Point(cx + r, cy), arcSize, 0, false, SweepDirection.Clockwise);
        ctx.ArcTo(new Point(cx - r, cy), arcSize, 0, false, SweepDirection.Clockwise);
        ctx.EndFigure(true);
    }

    private static void AddRoundedRect(StreamGeometryContext ctx, double x, double y, double w, double h, double radius, Size arcSize)
    {
        if (radius <= 0.01)
        {
            AddRect(ctx, x, y, x + w, y + h);
            return;
        }
        ctx.BeginFigure(new Point(x + radius, y), true);
        ctx.LineTo(new Point(x + w - radius, y));
        ctx.ArcTo(new Point(x + w, y + radius), arcSize, 0, false, SweepDirection.Clockwise);
        ctx.LineTo(new Point(x + w, y + h - radius));
        ctx.ArcTo(new Point(x + w - radius, y + h), arcSize, 0, false, SweepDirection.Clockwise);
        ctx.LineTo(new Point(x + radius, y + h));
        ctx.ArcTo(new Point(x, y + h - radius), arcSize, 0, false, SweepDirection.Clockwise);
        ctx.LineTo(new Point(x, y + radius));
        ctx.ArcTo(new Point(x + radius, y), arcSize, 0, false, SweepDirection.Clockwise);
        ctx.EndFigure(true);
    }
}
