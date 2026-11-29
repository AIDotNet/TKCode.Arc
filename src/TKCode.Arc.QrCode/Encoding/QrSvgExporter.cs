using System.Globalization;
using System.Text;

namespace TKCode.Arc.Qr;

/// <summary>Shape of individual data modules when rendering or exporting a QR code.</summary>
public enum QrModuleShape
{
    /// <summary>Crisp contiguous squares (default, highest scanner compatibility).</summary>
    Square = 0,

    /// <summary>Slightly rounded square modules.</summary>
    Rounded = 1,

    /// <summary>Circular dot modules.</summary>
    Dots = 2
}

/// <summary>Shape of the three 7×7 finder patterns (corner eyes).</summary>
public enum QrFinderShape
{
    /// <summary>Follows <see cref="QrModuleShape"/>.</summary>
    Auto = 0,

    /// <summary>Sharp rectangular finder rings and inner squares.</summary>
    Square = 1,

    /// <summary>Rounded rectangular finder rings and inner eyes.</summary>
    Rounded = 2,

    /// <summary>Circular finder rings and circular inner dots.</summary>
    Circle = 3
}

/// <summary>Options for <see cref="QrSvgExporter.ToSvg"/>.</summary>
public sealed record QrSvgOptions
{
    /// <summary>Default SVG export options (4-module quiet zone, black on white, square modules).</summary>
    public static QrSvgOptions Default { get; } = new();

    /// <summary>Quiet zone width around the symbol in modules (ISO standard: 4).</summary>
    public int QuietZoneModules { get; init; } = 4;

    /// <summary>CSS color for dark modules (default <c>#000000</c>).</summary>
    public string ForegroundColor { get; init; } = "#000000";

    /// <summary>Optional CSS color for the three finder patterns; when null, uses <see cref="ForegroundColor"/>.</summary>
    public string? FinderColor { get; init; }

    /// <summary>CSS color for the background and quiet zone (default <c>#FFFFFF</c>); null omits the background rect.</summary>
    public string? BackgroundColor { get; init; } = "#FFFFFF";

    /// <summary>Data module shape.</summary>
    public QrModuleShape ModuleShape { get; init; } = QrModuleShape.Square;

    /// <summary>Finder pattern shape.</summary>
    public QrFinderShape FinderShape { get; init; } = QrFinderShape.Auto;
}

/// <summary>
/// Pure .NET vector SVG exporter for <see cref="QrMatrix"/> (zero UI or Skia dependency).
/// Streams directly into a single pre-sized <see cref="StringBuilder"/> with integer/relative path literals to avoid
/// floating-point formatting and intermediate string copies.
/// </summary>
public static class QrSvgExporter
{
    /// <summary>Generates a self-contained SVG document string for <paramref name="matrix"/>.</summary>
    public static string ToSvg(QrMatrix matrix, QrSvgOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        var opts = options ?? QrSvgOptions.Default;
        int quiet = Math.Clamp(opts.QuietZoneModules, 0, 16);
        int size = matrix.Size;
        int total = size + quiet * 2;
        var finderShape = ResolveFinderShape(opts.FinderShape, opts.ModuleShape);
        bool separateFinder = !string.IsNullOrEmpty(opts.FinderColor)
                              && !string.Equals(opts.FinderColor, opts.ForegroundColor, StringComparison.OrdinalIgnoreCase);

        // Pre-size StringBuilder close to final length to avoid repeated buffer doublings.
        int perCellEstimate = opts.ModuleShape switch
        {
            QrModuleShape.Square => 4,
            QrModuleShape.Dots => 28,
            _ => 64
        };
        int estimatedCapacity = 512 + size * size * perCellEstimate;
        var sb = new StringBuilder(estimatedCapacity);

        sb.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 ")
          .Append(total).Append(' ').Append(total)
          .Append("\" shape-rendering=\"")
          .Append(opts.ModuleShape == QrModuleShape.Square && finderShape == QrFinderShape.Square ? "crispEdges" : "geometricPrecision")
          .AppendLine("\">");

        if (!string.IsNullOrEmpty(opts.BackgroundColor))
        {
            sb.Append("  <rect width=\"100%\" height=\"100%\" fill=\"");
            AppendXmlAttribute(sb, opts.BackgroundColor);
            sb.AppendLine("\"/>");
        }

        sb.Append("  <path fill=\"");
        AppendXmlAttribute(sb, opts.ForegroundColor);
        sb.Append("\" fill-rule=\"evenodd\" d=\"");

        AppendDataModules(sb, matrix, quiet, opts.ModuleShape);

        if (!separateFinder)
        {
            AppendFinders(sb, size, quiet, finderShape);
            sb.AppendLine("\"/>");
        }
        else
        {
            sb.AppendLine("\"/>");
            sb.Append("  <path fill=\"");
            AppendXmlAttribute(sb, opts.FinderColor!);
            sb.Append("\" fill-rule=\"evenodd\" d=\"");
            AppendFinders(sb, size, quiet, finderShape);
            sb.AppendLine("\"/>");
        }

        sb.Append("</svg>");
        return sb.ToString();
    }

    internal static QrFinderShape ResolveFinderShape(QrFinderShape finderShape, QrModuleShape moduleShape)
    {
        if (finderShape != QrFinderShape.Auto)
        {
            return finderShape;
        }
        return moduleShape switch
        {
            QrModuleShape.Rounded => QrFinderShape.Rounded,
            QrModuleShape.Dots => QrFinderShape.Circle,
            _ => QrFinderShape.Square
        };
    }

    private static void AppendDataModules(StringBuilder path, QrMatrix matrix, int quiet, QrModuleShape shape)
    {
        int size = matrix.Size;
        var cells = matrix.RawCells;

        if (shape == QrModuleShape.Square)
        {
            for (int y = 0; y < size; y++)
            {
                int row = y * size;
                int iy = y + quiet;
                int x = 0;
                while (x < size)
                {
                    byte cell = cells[row + x];
                    if (!QrMatrix.IsDarkCell(cell) || QrMatrix.IsFinderCell(cell))
                    {
                        x++;
                        continue;
                    }
                    int runStart = x;
                    x++;
                    while (x < size)
                    {
                        byte next = cells[row + x];
                        if (!QrMatrix.IsDarkCell(next) || QrMatrix.IsFinderCell(next))
                        {
                            break;
                        }
                        x++;
                    }
                    int runLen = x - runStart;
                    path.Append('M').Append(runStart + quiet).Append(',').Append(iy)
                        .Append('h').Append(runLen).Append("v1h-").Append(runLen).Append('z');
                }
            }
            return;
        }

        if (shape == QrModuleShape.Dots)
        {
            for (int y = 0; y < size; y++)
            {
                int row = y * size;
                int iy = y + quiet;
                for (int x = 0; x < size; x++)
                {
                    byte cell = cells[row + x];
                    if (!QrMatrix.IsDarkCell(cell) || QrMatrix.IsFinderCell(cell))
                    {
                        continue;
                    }
                    // Center (ix + 0.5, iy + 0.5), radius 0.42 -> left edge (ix + 0.08, iy + 0.5).
                    path.Append('M').Append(x + quiet).Append(".08,").Append(iy)
                        .Append(".5a.42,.42 0 1,0 .84,0a.42,.42 0 1,0 -.84,0z");
                }
            }
            return;
        }

        // Rounded square modules: 0.90 x 0.90 inset 0.05 with corner radius 0.26.
        for (int y = 0; y < size; y++)
        {
            int row = y * size;
            int iy = y + quiet;
            for (int x = 0; x < size; x++)
            {
                byte cell = cells[row + x];
                if (!QrMatrix.IsDarkCell(cell) || QrMatrix.IsFinderCell(cell))
                {
                    continue;
                }
                path.Append('M').Append(x + quiet).Append(".31,").Append(iy)
                    .Append(".05h.38a.26,.26 0 0,1 .26,.26v.38a.26,.26 0 0,1 -.26,.26h-.38a.26,.26 0 0,1 -.26-.26v-.38a.26,.26 0 0,1 .26-.26z");
            }
        }
    }

    private static void AppendFinders(StringBuilder path, int size, int quiet, QrFinderShape shape)
    {
        AppendFinderPattern(path, quiet, quiet, shape);
        AppendFinderPattern(path, quiet + size - 7, quiet, shape);
        AppendFinderPattern(path, quiet, quiet + size - 7, shape);
    }

    private static void AppendFinderPattern(StringBuilder path, int x, int y, QrFinderShape shape)
    {
        switch (shape)
        {
            case QrFinderShape.Circle:
                AppendCircle(path, x + 3.5, y + 3.5, 3.5);
                AppendCircle(path, x + 3.5, y + 3.5, 2.5);
                AppendCircle(path, x + 3.5, y + 3.5, 1.5);
                break;
            case QrFinderShape.Rounded:
                AppendRoundedRect(path, x, y, 7, 7, 1.6);
                AppendRoundedRect(path, x + 1, y + 1, 5, 5, 1.0);
                AppendRoundedRect(path, x + 2, y + 2, 3, 3, 0.8);
                break;
            default:
                path.Append('M').Append(x).Append(',').Append(y).Append("h7v7h-7z");
                path.Append('M').Append(x + 1).Append(',').Append(y + 1).Append("h5v5h-5z");
                path.Append('M').Append(x + 2).Append(',').Append(y + 2).Append("h3v3h-3z");
                break;
        }
    }

    private static void AppendCircle(StringBuilder path, double cx, double cy, double r)
    {
        path.Append(CultureInfo.InvariantCulture,
            $"M{cx - r:0.##},{cy:0.##}a{r:0.##},{r:0.##} 0 1,0 {r * 2:0.##},0a{r:0.##},{r:0.##} 0 1,0 -{r * 2:0.##},0z");
    }

    private static void AppendRoundedRect(StringBuilder path, double x, double y, double w, double h, double r)
    {
        double rx = Math.Min(r, Math.Min(w, h) * 0.5);
        double x1 = x + rx;
        double x2 = x + w - rx;
        double y1 = y + rx;
        double y2 = y + h - rx;
        path.Append(CultureInfo.InvariantCulture,
            $"M{x1:0.##},{y:0.##}H{x2:0.##}A{rx:0.##},{rx:0.##} 0 0,1 {x + w:0.##},{y1:0.##}V{y2:0.##}A{rx:0.##},{rx:0.##} 0 0,1 {x2:0.##},{y + h:0.##}H{x1:0.##}A{rx:0.##},{rx:0.##} 0 0,1 {x:0.##},{y2:0.##}V{y1:0.##}A{rx:0.##},{rx:0.##} 0 0,1 {x1:0.##},{y:0.##}Z");
    }

    private static void AppendXmlAttribute(StringBuilder sb, string value)
    {
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            switch (c)
            {
                case '&': sb.Append("&amp;"); break;
                case '"': sb.Append("&quot;"); break;
                case '<': sb.Append("&lt;"); break;
                case '>': sb.Append("&gt;"); break;
                default: sb.Append(c); break;
            }
        }
    }
}
