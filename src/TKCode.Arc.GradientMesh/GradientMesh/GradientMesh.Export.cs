using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// Pure-managed CSS generator and RFC 2083 PNG encoder for <see cref="GradientMesh"/>. Runs identically across
/// desktop, mobile, browser/WASM, and headless environments with zero native image codec dependencies.
/// </summary>
internal static class GradientMeshExporter
{
    private static readonly byte[] s_pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] s_chunkIhdr = [(byte)'I', (byte)'H', (byte)'D', (byte)'R'];
    private static readonly byte[] s_chunkIdat = [(byte)'I', (byte)'D', (byte)'A', (byte)'T'];
    private static readonly byte[] s_chunkIend = [(byte)'I', (byte)'E', (byte)'N', (byte)'D'];
    private static readonly uint[] s_crcTable = BuildCrcTable();

    /// <summary>
    /// Generates CSS reproducing the exact base color, ordered smoothstep elliptical radial gradients, optional
    /// seamless Lissajous drift keyframes, and optional SVG film grain overlay.
    /// </summary>
    public static string GenerateCss(
        Color baseColor,
        IReadOnlyList<GradientMeshPoint> points,
        double grain,
        bool isAnimated,
        double speed)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder(1024);
        var clampedGrain = double.IsFinite(grain) ? Math.Clamp(grain, 0.0, 1.0) : 0.0;
        var clampedSpeed = double.IsFinite(speed) ? Math.Max(0.0, speed) : 0.0;
        var animate = isAnimated && clampedSpeed > 0.0 && points.Count > 0;

        if (animate)
        {
            for (var i = 0; i < points.Count; i++)
            {
                var pt = points[i];
                var xPct = FormatPercent(GradientMeshPoint.ClampCoordinate(pt.X));
                var yPct = FormatPercent(GradientMeshPoint.ClampCoordinate(pt.Y));
                var sPct = FormatPercent(GradientMeshPoint.ClampSpread(pt.Spread));
                AppendProperty(sb, $"--gm-x-{i}", xPct);
                AppendProperty(sb, $"--gm-y-{i}", yPct);
                AppendProperty(sb, $"--gm-s-{i}", sPct);
            }
            sb.Append('\n');
        }

        sb.Append(".gradient-mesh {\n");
        if (clampedGrain > 0.001)
        {
            sb.Append("  position: relative;\n");
            sb.Append("  overflow: hidden;\n");
        }
        sb.Append("  background-color: ");
        sb.Append(GradientMeshDefaults.ToHex(baseColor));
        sb.Append(";\n");

        if (points.Count > 0)
        {
            sb.Append("  background-image:\n");
            // CSS paints the first listed gradient on top; points are ordered bottom to top, so emit in reverse order.
            for (var i = points.Count - 1; i >= 0; i--)
            {
                var pt = points[i];
                var c = pt.Color;
                var hex = GradientMeshDefaults.ToHex(c);
                var rx = animate ? $"var(--gm-s-{i})" : FormatPercent(GradientMeshPoint.ClampSpread(pt.Spread));
                var ry = rx;
                var px = animate ? $"var(--gm-x-{i})" : FormatPercent(GradientMeshPoint.ClampCoordinate(pt.X));
                var py = animate ? $"var(--gm-y-{i})" : FormatPercent(GradientMeshPoint.ClampCoordinate(pt.Y));

                sb.Append("    radial-gradient(ellipse ");
                sb.Append(rx);
                sb.Append(' ');
                sb.Append(ry);
                sb.Append(" at ");
                sb.Append(px);
                sb.Append(' ');
                sb.Append(py);
                sb.Append(", ");
                sb.Append(hex);
                sb.Append(" 0%, rgb(");
                sb.Append(c.R.ToString(inv)).Append(' ').Append(c.G.ToString(inv)).Append(' ').Append(c.B.ToString(inv));
                sb.Append(" / 89.6%) 20%, rgb(");
                sb.Append(c.R.ToString(inv)).Append(' ').Append(c.G.ToString(inv)).Append(' ').Append(c.B.ToString(inv));
                sb.Append(" / 64.8%) 40%, rgb(");
                sb.Append(c.R.ToString(inv)).Append(' ').Append(c.G.ToString(inv)).Append(' ').Append(c.B.ToString(inv));
                sb.Append(" / 35.2%) 60%, rgb(");
                sb.Append(c.R.ToString(inv)).Append(' ').Append(c.G.ToString(inv)).Append(' ').Append(c.B.ToString(inv));
                sb.Append(" / 10.4%) 80%, rgb(");
                sb.Append(c.R.ToString(inv)).Append(' ').Append(c.G.ToString(inv)).Append(' ').Append(c.B.ToString(inv));
                sb.Append(" / 0%) 100%)");
                sb.Append(i > 0 ? ",\n" : ";\n");
            }
        }

        if (animate)
        {
            var duration = GradientMeshDefaults.LoopSeconds / clampedSpeed;
            sb.Append("  animation: gradient-mesh-drift ");
            sb.Append(duration.ToString("0.##", inv));
            sb.Append("s linear infinite;\n");
        }
        sb.Append("}\n");

        if (clampedGrain > 0.001)
        {
            var opacity = (clampedGrain * 0.35).ToString("0.###", inv);
            sb.Append("\n.gradient-mesh::after {\n");
            sb.Append("  content: \"\";\n");
            sb.Append("  position: absolute;\n");
            sb.Append("  inset: 0;\n");
            sb.Append("  pointer-events: none;\n");
            sb.Append("  mix-blend-mode: overlay;\n");
            sb.Append("  opacity: ");
            sb.Append(opacity);
            sb.Append(";\n");
            sb.Append("  background-image: url(\"data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='180' height='180'%3E%3Cfilter id='n'%3E%3CfeTurbulence type='fractalNoise' baseFrequency='0.8' numOctaves='3' stitchTiles='stitch'/%3E%3C/filter%3E%3Crect width='100%25' height='100%25' filter='url(%23n)'/%3E%3C/svg%3E\");\n");
            sb.Append("}\n");
        }

        if (animate)
        {
            sb.Append("\n@keyframes gradient-mesh-drift {\n");
            double[] stops = [0.0, 0.25, 0.5, 0.75, 1.0];
            for (var s = 0; s < stops.Length; s++)
            {
                var phase = stops[s];
                var pct = (int)Math.Round(phase * 100.0);
                sb.Append("  ");
                sb.Append(pct.ToString(inv));
                sb.Append("% {\n");
                for (var i = 0; i < points.Count; i++)
                {
                    var pt = points[i];
                    GradientMeshMath.EvaluateOrbit(i, phase, 1.0, out var ox, out var oy, out var scale);
                    var x = GradientMeshPoint.ClampCoordinate(pt.X) + ox;
                    var y = GradientMeshPoint.ClampCoordinate(pt.Y) + oy;
                    var spread = GradientMeshPoint.ClampSpread(pt.Spread) * scale;
                    sb.Append("    --gm-x-").Append(i.ToString(inv)).Append(": ").Append(FormatPercent(x)).Append(";\n");
                    sb.Append("    --gm-y-").Append(i.ToString(inv)).Append(": ").Append(FormatPercent(y)).Append(";\n");
                    sb.Append("    --gm-s-").Append(i.ToString(inv)).Append(": ").Append(FormatPercent(spread)).Append(";\n");
                }
                sb.Append("  }\n");
            }
            sb.Append("}\n");

            sb.Append("\n@media (prefers-reduced-motion: reduce) {\n");
            sb.Append("  .gradient-mesh {\n");
            sb.Append("    animation: none;\n");
            sb.Append("  }\n");
            sb.Append("}\n");
        }

        return sb.ToString();
    }

    /// <summary>
    /// Renders the mesh gradient and film grain at <paramref name="width"/> x <paramref name="height"/> and encodes
    /// a valid 24-bit RGB PNG using pure managed CRC32 + <see cref="ZLibStream"/>.
    /// </summary>
    public static byte[] EncodePng(
        int width,
        int height,
        Color baseColor,
        ReadOnlySpan<GradientMeshRenderPoint> points,
        float grain)
    {
        if (width <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "PNG width must be positive.");
        }
        if (height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(height), "PNG height must be positive.");
        }
        if ((long)width * height > 64_000_000L)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Requested PNG dimensions exceed 64 megapixels.");
        }

        var baseLinR = GradientMeshMath.ToLinear(baseColor.R);
        var baseLinG = GradientMeshMath.ToLinear(baseColor.G);
        var baseLinB = GradientMeshMath.ToLinear(baseColor.B);
        var count = points.Length;

        var invSpreadsArr = new float[count];
        for (var i = 0; i < count; i++)
        {
            invSpreadsArr[i] = 1f / MathF.Max(0.001f, points[i].Spread);
        }

        var rowBytes = width * 3;
        var filteredStride = 1 + rowBytes;
        var estimatedIdat = (int)Math.Min(
            Math.Max(4096L, grain > 0.001f ? ((long)width * height * 5L) / 2L : (long)width * height),
            12 * 1024 * 1024);

        using var idatStream = new MemoryStream(estimatedIdat);
        using (var zlib = new ZLibStream(idatStream, CompressionLevel.Fastest, leaveOpen: true))
        {
            var useParallel = !OperatingSystem.IsBrowser()
                && Environment.ProcessorCount > 1
                && (long)width * height >= 65_536L
                && height >= 32;

            if (useParallel)
            {
                const int bandRows = 32;
                var ptsArr = points.ToArray();
                var rawBand = ArrayPool<byte>.Shared.Rent(bandRows * rowBytes);
                var filteredBand = ArrayPool<byte>.Shared.Rent(bandRows * filteredStride);
                try
                {
                    for (var bandY = 0; bandY < height; bandY += bandRows)
                    {
                        var rowsInBand = Math.Min(bandRows, height - bandY);
                        var startY = bandY;
                        Parallel.For(0, rowsInBand, localY =>
                        {
                            var rawOff = localY * rowBytes;
                            GradientMeshMath.RenderRowRgb24(
                                rawBand,
                                rawOff,
                                startY + localY,
                                width,
                                height,
                                baseLinR,
                                baseLinG,
                                baseLinB,
                                ptsArr,
                                invSpreadsArr,
                                grain);

                            var filtOff = localY * filteredStride;
                            filteredBand[filtOff] = 1; // PNG Filter Type 1 (Sub)
                            filteredBand[filtOff + 1] = rawBand[rawOff];
                            filteredBand[filtOff + 2] = rawBand[rawOff + 1];
                            filteredBand[filtOff + 3] = rawBand[rawOff + 2];
                            for (var i = 3; i < rowBytes; i++)
                            {
                                filteredBand[filtOff + 1 + i] = unchecked((byte)(rawBand[rawOff + i] - rawBand[rawOff + i - 3]));
                            }
                        });

                        zlib.Write(filteredBand, 0, rowsInBand * filteredStride);
                    }
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(rawBand);
                    ArrayPool<byte>.Shared.Return(filteredBand);
                }
            }
            else
            {
                var rawRow = ArrayPool<byte>.Shared.Rent(rowBytes);
                var filteredRow = ArrayPool<byte>.Shared.Rent(filteredStride);
                try
                {
                    filteredRow[0] = 1; // PNG Filter Type 1 (Sub): compresses smooth gradients 3x-5x tighter.
                    for (var y = 0; y < height; y++)
                    {
                        GradientMeshMath.RenderRowRgb24(
                            rawRow,
                            0,
                            y,
                            width,
                            height,
                            baseLinR,
                            baseLinG,
                            baseLinB,
                            points,
                            invSpreadsArr,
                            grain);

                        // First pixel has no left neighbor.
                        filteredRow[1] = rawRow[0];
                        filteredRow[2] = rawRow[1];
                        filteredRow[3] = rawRow[2];

                        for (var i = 3; i < rowBytes; i++)
                        {
                            filteredRow[1 + i] = unchecked((byte)(rawRow[i] - rawRow[i - 3]));
                        }

                        zlib.Write(filteredRow, 0, filteredStride);
                    }
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(rawRow);
                    ArrayPool<byte>.Shared.Return(filteredRow);
                }
            }
        }

        var idatLen = (int)idatStream.Length;
        var totalLen = s_pngSignature.Length + 25 + 12 + idatLen + 12;
        var result = new byte[totalLen];
        using (var output = new MemoryStream(result, writable: true))
        {
            output.Write(s_pngSignature, 0, s_pngSignature.Length);

            Span<byte> ihdr = stackalloc byte[13];
            BinaryPrimitives.WriteUInt32BigEndian(ihdr[0..4], (uint)width);
            BinaryPrimitives.WriteUInt32BigEndian(ihdr[4..8], (uint)height);
            ihdr[8] = 8;  // Bit depth: 8 bits per channel
            ihdr[9] = 2;  // Color type: 2 (Truecolor RGB)
            ihdr[10] = 0; // Compression: deflate/inflate
            ihdr[11] = 0; // Filter: adaptive
            ihdr[12] = 0; // Interlace: none
            WriteChunk(output, s_chunkIhdr, ihdr);

            if (idatStream.TryGetBuffer(out var idatSegment) && idatSegment.Array is not null)
            {
                WriteChunk(output, s_chunkIdat, idatSegment.Array.AsSpan(idatSegment.Offset, idatSegment.Count));
            }
            else
            {
                WriteChunk(output, s_chunkIdat, idatStream.ToArray());
            }

            WriteChunk(output, s_chunkIend, ReadOnlySpan<byte>.Empty);
        }
        return result;
    }

    private static void WriteChunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> header = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)data.Length);
        output.Write(header);
        output.Write(type);
        if (data.Length > 0)
        {
            output.Write(data);
        }

        var crc = UpdateCrc(0xFFFFFFFFu, type);
        if (data.Length > 0)
        {
            crc = UpdateCrc(crc, data);
        }
        crc ^= 0xFFFFFFFFu;
        BinaryPrimitives.WriteUInt32BigEndian(header, crc);
        output.Write(header);
    }

    internal static uint ComputeCrc32(ReadOnlySpan<byte> data) => UpdateCrc(0xFFFFFFFFu, data) ^ 0xFFFFFFFFu;

    private static uint UpdateCrc(uint crc, ReadOnlySpan<byte> data)
    {
        var table = s_crcTable;
        for (var i = 0; i < data.Length; i++)
        {
            crc = table[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
        }
        return crc;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }
            table[n] = c;
        }
        return table;
    }

    private static void AppendProperty(StringBuilder sb, string name, string initialValue)
    {
        sb.Append("@property ");
        sb.Append(name);
        sb.Append(" { syntax: '<percentage>'; inherits: false; initial-value: ");
        sb.Append(initialValue);
        sb.Append("; }\n");
    }

    private static string FormatPercent(double fraction)
        => string.Create(CultureInfo.InvariantCulture, $"{fraction * 100.0:0.##}%");
}

public partial class GradientMesh
{
    /// <summary>
    /// Generates CSS reproducing the current mesh gradient, optional seamless drift keyframes at
    /// <c>20 / Speed</c> seconds, and optional SVG noise grain layer.
    /// </summary>
    public string ExportCss()
    {
        return GradientMeshExporter.GenerateCss(BaseColor, _workingPoints, Grain, IsAnimated, Speed);
    }

    /// <summary>
    /// Renders the current mesh gradient and film grain into a valid 24-bit RGB PNG byte array at the requested
    /// resolution (defaults to 2400 × 1600).
    /// </summary>
    /// <param name="width">Image width in pixels (default 2400).</param>
    /// <param name="height">Image height in pixels (default 1600).</param>
    public byte[] ExportPngBytes(int width = 2400, int height = 1600)
    {
        Span<GradientMeshRenderPoint> snapshot = stackalloc GradientMeshRenderPoint[16];
        int count;
        Color baseColor;
        float grain;
        if (_canvas is not null)
        {
            count = _canvas.CaptureRenderSnapshot(snapshot, out baseColor, out grain);
        }
        else
        {
            baseColor = BaseColor;
            grain = (float)Math.Clamp(Grain, 0.0, 1.0);
            count = Math.Min(_workingPoints.Count, snapshot.Length);
            for (var i = 0; i < count; i++)
            {
                var pt = _workingPoints[i];
                snapshot[i] = GradientMeshRenderPoint.Create(
                    GradientMeshPoint.ClampCoordinate(pt.X),
                    GradientMeshPoint.ClampCoordinate(pt.Y),
                    GradientMeshPoint.ClampSpread(pt.Spread),
                    1.0,
                    pt.Color);
            }
        }
        return GradientMeshExporter.EncodePng(width, height, baseColor, snapshot[..count], grain);
    }

    private GradientMeshRenderPoint[] CaptureRenderSnapshotArray(out Color baseColor, out float grain)
    {
        Span<GradientMeshRenderPoint> snapshot = stackalloc GradientMeshRenderPoint[16];
        int count;
        if (_canvas is not null)
        {
            count = _canvas.CaptureRenderSnapshot(snapshot, out baseColor, out grain);
        }
        else
        {
            baseColor = BaseColor;
            grain = (float)Math.Clamp(Grain, 0.0, 1.0);
            count = Math.Min(_workingPoints.Count, snapshot.Length);
            for (var i = 0; i < count; i++)
            {
                var pt = _workingPoints[i];
                snapshot[i] = GradientMeshRenderPoint.Create(
                    GradientMeshPoint.ClampCoordinate(pt.X),
                    GradientMeshPoint.ClampCoordinate(pt.Y),
                    GradientMeshPoint.ClampSpread(pt.Spread),
                    1.0,
                    pt.Color);
            }
        }
        return snapshot[..count].ToArray();
    }

    /// <summary>
    /// Generates CSS, copies it to the system clipboard via <see cref="ArcClipboard"/>, raises
    /// <see cref="Exported"/>, updates in-place confirmation on the inspector button, and announces the result.
    /// </summary>
    public async Task<bool> CopyCssAsync()
    {
        var css = ExportCss();
        var copied = await ArcClipboard.CopyTextAsync(this, css);
        var args = new GradientMeshExportedEventArgs(ExportedEvent, GradientMeshExportFormat.Css, css, null);
        RaiseEvent(args);
        var succeeded = copied || args.Handled;
        _inspector?.ShowCopyFeedback(succeeded);
        Announce(succeeded ? "CSS copied to clipboard." : "Could not copy CSS.");
        return succeeded;
    }

    /// <summary>
    /// Encodes a high-resolution PNG, raises <see cref="Exported"/>, prompts the platform file save picker when
    /// unhandled and supported by <see cref="TopLevel.StorageProvider"/>, updates in-place button confirmation, and
    /// announces the result.
    /// </summary>
    /// <param name="width">Image width in pixels (default 2400).</param>
    /// <param name="height">Image height in pixels (default 1600).</param>
    public async Task<bool> SavePngAsync(int width = 2400, int height = 1600)
    {
        byte[] pngBytes;
        try
        {
            if (!OperatingSystem.IsBrowser() && (long)width * height >= 65_536L)
            {
                var snapshot = CaptureRenderSnapshotArray(out var baseColor, out var grain);
                pngBytes = await Task.Run(() => GradientMeshExporter.EncodePng(width, height, baseColor, snapshot, grain));
            }
            else
            {
                pngBytes = ExportPngBytes(width, height);
            }
        }
        catch (Exception)
        {
            _inspector?.ShowSaveFeedback(false);
            Announce("Could not render PNG.");
            return false;
        }

        var args = new GradientMeshExportedEventArgs(ExportedEvent, GradientMeshExportFormat.Png, null, pngBytes);
        RaiseEvent(args);

        var saved = args.Handled;
        if (!saved)
        {
            try
            {
                var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
                if (storage is { CanSave: true })
                {
                    var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
                    {
                        SuggestedFileName = "gradient-mesh.png",
                        DefaultExtension = "png",
                        ShowOverwritePrompt = true,
                        FileTypeChoices = [FilePickerFileTypes.ImagePng]
                    });
                    if (file is null)
                    {
                        return false;
                    }
                    await using var stream = await file.OpenWriteAsync();
                    await stream.WriteAsync(pngBytes);
                    await stream.FlushAsync();
                    saved = true;
                }
            }
            catch (Exception)
            {
                saved = false;
            }
        }

        _inspector?.ShowSaveFeedback(saved);
        Announce(saved ? "PNG image saved." : "Could not save PNG image.");
        return saved;
    }
}
