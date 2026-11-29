using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using TKCode.Arc.Primitives;
using TKCode.Arc.Qr;

namespace TKCode.Arc;

public partial class QrCode
{
    /// <summary>
    /// Exports the current <see cref="Matrix"/> as a standalone vector SVG string. When <paramref name="options"/> is
    /// null, inherits the control's <see cref="QuietZoneModules"/>, <see cref="ModuleShape"/>,
    /// <see cref="FinderShape"/>, and resolved colors. Returns an empty string if no matrix is encoded.
    /// </summary>
    public string ToSvg(QrSvgOptions? options = null)
    {
        var matrix = Matrix;
        if (matrix is null)
        {
            return string.Empty;
        }
        var effective = options ?? new QrSvgOptions
        {
            QuietZoneModules = QuietZoneModules,
            ModuleShape = ModuleShape,
            FinderShape = FinderShape,
            ForegroundColor = FormatBrushColor(Foreground, "#000000"),
            FinderColor = FinderBrush is not null ? FormatBrushColor(FinderBrush, "#000000") : null,
            BackgroundColor = FormatBrushColor(Background, "#FFFFFF")
        };
        return QrSvgExporter.ToSvg(matrix, effective);
    }

    /// <summary>
    /// Renders the current QR code into an off-screen <see cref="RenderTargetBitmap"/> of
    /// <paramref name="pixelSize"/> × <paramref name="pixelSize"/> pixels (caller owns disposal).
    /// </summary>
    public RenderTargetBitmap RenderToBitmap(int pixelSize, double dpi = 96)
    {
        if (pixelSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pixelSize), "Pixel size must be positive.");
        }
        if (dpi <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(dpi), "DPI must be positive.");
        }

        double dipSize = pixelSize * 96.0 / dpi;
        var canvas = new QrCodeCanvas
        {
            Matrix = Matrix,
            QuietZoneModules = QuietZoneModules,
            ModuleShape = ModuleShape,
            FinderShape = FinderShape,
            ModuleBrush = Foreground ?? Brushes.Black,
            FinderBrush = FinderBrush,
            CanvasBackground = Background ?? Brushes.White
        };
        var layoutSize = new Size(dipSize, dipSize);
        canvas.Measure(layoutSize);
        canvas.Arrange(new Rect(layoutSize));

        var bitmap = new RenderTargetBitmap(new PixelSize(pixelSize, pixelSize), new Vector(dpi, dpi));
        bitmap.Render(canvas);
        return bitmap;
    }

    /// <summary>Copies <see cref="Value"/> to the system clipboard; returns false if empty or unavailable.</summary>
    public Task<bool> CopyValueAsync()
    {
        if (string.IsNullOrEmpty(Value))
        {
            return Task.FromResult(false);
        }
        return ArcClipboard.CopyTextAsync(this, Value);
    }

    private static string FormatBrushColor(IBrush? brush, string fallback)
    {
        if (brush is ISolidColorBrush solid)
        {
            var c = solid.Color;
            return c.A == 255
                ? $"#{c.R:X2}{c.G:X2}{c.B:X2}"
                : $"#{c.R:X2}{c.G:X2}{c.B:X2}{c.A:X2}";
        }
        return fallback;
    }
}
