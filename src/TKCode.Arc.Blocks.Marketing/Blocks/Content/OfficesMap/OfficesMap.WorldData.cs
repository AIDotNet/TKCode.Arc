using System.IO.Compression;

namespace TKCode.Arc;

/// <summary>One pre-projected land dot with its unit Earth-centered normal vector for O(1) solar shading.</summary>
internal readonly record struct WorldDot(float U, float V, float Nx, float Ny, float Nz);

/// <summary>Astronomical subsolar point and unit sun vector for a single UTC instant.</summary>
internal readonly record struct SolarState(
    double DeclinationDeg,
    double SubsolarLongitudeDeg,
    double EquationOfTimeMinutes,
    double Sx,
    double Sy,
    double Sz);

/// <summary>
/// Self-contained world landmass geometry, Robinson map projection, pre-sampled dot grids, and astronomical solar
/// daylight terminator math for <see cref="OfficesMap"/>.
/// </summary>
/// <remarks>
/// Land mask derived from Natural Earth 1:110m Land (public domain) at 0.5° resolution across latitudes +80° to −60°,
/// stored as a compact RFC 1951 raw-deflate bitset (25,200 bytes uncompressed).
/// </remarks>
internal static class OfficesMapWorldData
{
    /// <summary>Number of discrete daylight/twilight alpha batches drawn on the map canvas.</summary>
    public const int DaylightBuckets = 6;

    /// <summary>Latitude crop bounds of the displayed world map (crops polar ice cap and Antarctica).</summary>
    public const double MapLatMax = 75.0;

    /// <inheritdoc cref="MapLatMax"/>
    public const double MapLatMin = -56.0;

    /// <summary>Horizontal Robinson projection span (covers −180° to +180° cleanly with breathing room).</summary>
    private const double MapXMin = -0.985;
    private const double MapXMax = 0.985;

    // Land mask dimensions: 0.5° cells, 720 columns (−180°..+180°), 280 rows (+80°..−60°).
    private const int MaskCellsPerDegree = 2;
    private const double MaskLatMax = 80.0;
    private const double MaskLatMin = -60.0;
    private const int MaskCols = 720;
    private const int MaskRows = 280;
    private const int MaskStride = 90;

    // Arthur H. Robinson (1974) projection lookup table at 5° latitude intervals (0°..90°).
    private static readonly double[] s_robinsonX =
    [
        1.0000, 0.9986, 0.9954, 0.9900, 0.9822, 0.9730, 0.9600, 0.9427, 0.9216, 0.8962,
        0.8679, 0.8350, 0.7986, 0.7597, 0.7186, 0.6732, 0.6213, 0.5722, 0.5322
    ];

    private static readonly double[] s_robinsonY =
    [
        0.0000, 0.0620, 0.1240, 0.1860, 0.2480, 0.3100, 0.3720, 0.4340, 0.4958, 0.5571,
        0.6176, 0.6769, 0.7346, 0.7903, 0.8435, 0.8936, 0.9394, 0.9761, 1.0000
    ];

    private const double RobinsonYScale = 0.5072;

    private static readonly double s_mapYTop = RobinsonY(MapLatMax);
    private static readonly double s_mapYBottom = RobinsonY(MapLatMin);
    private static readonly DateTimeOffset s_j2000 = new(2000, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly Lazy<byte[]> s_landMask = new(DecodeLandMask, LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly Lazy<WorldDot[]> s_desktopDots = new(() => BuildDotGrid(116, 48), LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly Lazy<WorldDot[]> s_compactDots = new(() => BuildDotGrid(78, 34), LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Natural width-to-height aspect ratio of the cropped Robinson projection (~2.45).</summary>
    public static double NaturalAspectRatio => (MapXMax - MapXMin) / (s_mapYTop - s_mapYBottom);

    /// <summary>Cached desktop-density land dots (116 × 48 Robinson lattice, ~1,600 dots).</summary>
    public static ReadOnlySpan<WorldDot> DesktopDots => s_desktopDots.Value;

    /// <summary>Cached compact-density land dots (78 × 34 Robinson lattice, ~720 dots).</summary>
    public static ReadOnlySpan<WorldDot> CompactDots => s_compactDots.Value;

    /// <summary>Returns true when the geographic coordinate lies on land according to the Natural Earth 0.5° mask.</summary>
    public static bool IsLand(double latitude, double longitude)
    {
        if (latitude > MaskLatMax || latitude < MaskLatMin || !double.IsFinite(latitude) || !double.IsFinite(longitude))
        {
            return false;
        }

        var normalizedLon = ((longitude + 180.0) % 360.0 + 360.0) % 360.0;
        var row = Math.Clamp((int)Math.Floor((MaskLatMax - latitude) * MaskCellsPerDegree), 0, MaskRows - 1);
        var col = Math.Clamp((int)Math.Floor(normalizedLon * MaskCellsPerDegree), 0, MaskCols - 1);
        var mask = s_landMask.Value;
        return (mask[row * MaskStride + (col >> 3)] & (1 << (col & 7))) != 0;
    }

    /// <summary>Projects geographic latitude/longitude (degrees) into normalized Robinson map coordinates [0, 1] × [0, 1].</summary>
    public static (double U, double V) Project(double latitude, double longitude)
    {
        var clampedLat = Math.Clamp(latitude, -90.0, 90.0);
        var wrappedLon = NormalizeSignedDegrees(longitude);
        RobinsonForward(clampedLat, wrappedLon, out var rx, out var ry);
        var u = (rx - MapXMin) / (MapXMax - MapXMin);
        var v = (s_mapYTop - ry) / (s_mapYTop - s_mapYBottom);
        return (u, v);
    }

    /// <summary>Unprojects normalized map coordinates [0, 1] × [0, 1] back to geographic latitude/longitude (degrees).</summary>
    public static bool TryUnproject(double u, double v, out double latitude, out double longitude)
    {
        var rx = MapXMin + u * (MapXMax - MapXMin);
        var ry = s_mapYTop - v * (s_mapYTop - s_mapYBottom);
        var ay = Math.Abs(ry) / RobinsonYScale;
        if (ay > 1.0)
        {
            latitude = 0;
            longitude = 0;
            return false;
        }

        for (var i = 0; i < 18; i++)
        {
            if (ay <= s_robinsonY[i + 1] + 1e-9)
            {
                var span = s_robinsonY[i + 1] - s_robinsonY[i];
                var t = span > 0 ? Math.Clamp((ay - s_robinsonY[i]) / span, 0, 1) : 0;
                var absLat = (i + t) * 5.0;
                var xScale = s_robinsonX[i] + (s_robinsonX[i + 1] - s_robinsonX[i]) * t;
                var lon = (rx / xScale) * 180.0;
                if (Math.Abs(lon) > 180.0)
                {
                    latitude = 0;
                    longitude = 0;
                    return false;
                }
                latitude = Math.CopySign(absLat, ry);
                longitude = lon;
                return true;
            }
        }

        latitude = 0;
        longitude = 0;
        return false;
    }

    /// <summary>
    /// Computes the astronomical solar declination, equation of time, subsolar longitude, and 3D unit vector toward the
    /// Sun for <paramref name="utcTime"/> (USNO/NOAA low-precision solar ephemeris, accurate to ~0.01°).
    /// </summary>
    public static SolarState ComputeSolarState(DateTimeOffset utcTime)
    {
        var utc = utcTime.ToUniversalTime();
        var n = (utc - s_j2000).TotalDays;

        // Mean longitude L and mean anomaly g (degrees).
        var meanLongitude = NormalizePositiveDegrees(280.460 + 0.9856474 * n);
        var meanAnomalyRad = NormalizePositiveDegrees(357.528 + 0.9856003 * n) * (Math.PI / 180.0);

        // Ecliptic longitude λ and obliquity ε (radians).
        var eclipticLonDeg = meanLongitude + 1.915 * Math.Sin(meanAnomalyRad) + 0.020 * Math.Sin(2.0 * meanAnomalyRad);
        var eclipticLonRad = eclipticLonDeg * (Math.PI / 180.0);
        var obliquityRad = (23.439 - 0.0000004 * n) * (Math.PI / 180.0);

        // Solar declination δ and right ascension α.
        var sinDecl = Math.Clamp(Math.Sin(obliquityRad) * Math.Sin(eclipticLonRad), -1.0, 1.0);
        var declRad = Math.Asin(sinDecl);
        var declDeg = declRad * (180.0 / Math.PI);

        var raDeg = NormalizePositiveDegrees(
            Math.Atan2(Math.Cos(obliquityRad) * Math.Sin(eclipticLonRad), Math.Cos(eclipticLonRad)) * (180.0 / Math.PI));

        // Equation of time: positive when apparent sun transits ahead of mean sun.
        var eotDeg = NormalizeSignedDegrees(meanLongitude - raDeg);
        var eotMinutes = eotDeg * 4.0;

        var utcHours = utc.Hour + utc.Minute / 60.0 + utc.Second / 3600.0 + utc.Millisecond / 3600000.0;
        var subsolarLonDeg = NormalizeSignedDegrees((12.0 - utcHours) * 15.0 - eotDeg);
        var subsolarLonRad = subsolarLonDeg * (Math.PI / 180.0);

        var cosDecl = Math.Cos(declRad);
        var sx = cosDecl * Math.Cos(subsolarLonRad);
        var sy = cosDecl * Math.Sin(subsolarLonRad);
        var sz = sinDecl;

        return new SolarState(declDeg, subsolarLonDeg, eotMinutes, sx, sy, sz);
    }

    /// <summary>Returns sin(solar altitude) in [−1, +1] for the given location and solar state (> 0 is daylight).</summary>
    public static double SolarAltitudeSin(double latitudeDeg, double longitudeDeg, in SolarState sun)
    {
        var latRad = latitudeDeg * (Math.PI / 180.0);
        var lonRad = longitudeDeg * (Math.PI / 180.0);
        var cosLat = Math.Cos(latRad);
        var nx = cosLat * Math.Cos(lonRad);
        var ny = cosLat * Math.Sin(lonRad);
        var nz = Math.Sin(latRad);
        return Math.Clamp(nx * sun.Sx + ny * sun.Sy + nz * sun.Sz, -1.0, 1.0);
    }

    /// <summary>Maps sin(solar altitude) smoothly from deep night (0) across twilight to full daylight (1).</summary>
    public static double DaylightFactor(double sinAltitude)
    {
        // Smoothstep across ~±10.5° solar elevation around the horizon terminator.
        const double edge0 = -0.18;
        const double edge1 = 0.18;
        var t = Math.Clamp((sinAltitude - edge0) / (edge1 - edge0), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    /// <summary>Quantizes sin(solar altitude) into one of the six discrete shading buckets [0..5].</summary>
    public static int DaylightBucket(double sinAltitude)
    {
        var factor = DaylightFactor(sinAltitude);
        return Math.Clamp((int)Math.Round(factor * (DaylightBuckets - 1)), 0, DaylightBuckets - 1);
    }

    /// <summary>
    /// Samples the solar terminator curve (where solar altitude equals 0°) into normalized map coordinates.
    /// Returns the number of points written to <paramref name="buffer"/>.
    /// </summary>
    public static int SampleTerminatorCurve(in SolarState sun, Span<(double U, double V)> buffer)
    {
        if (buffer.Length < 2)
        {
            return 0;
        }

        var declRad = sun.DeclinationDeg * (Math.PI / 180.0);
        var tanDecl = Math.Tan(declRad);
        // Near exact equinox tan(decl) approaches zero; nudge slightly so the vertical meridian stays numerically smooth.
        if (Math.Abs(tanDecl) < 1e-4)
        {
            tanDecl = tanDecl < 0 ? -1e-4 : 1e-4;
        }

        var count = buffer.Length;
        for (var i = 0; i < count; i++)
        {
            var lon = -180.0 + 360.0 * i / (count - 1);
            var deltaLonRad = (lon - sun.SubsolarLongitudeDeg) * (Math.PI / 180.0);
            var latRad = Math.Atan(-Math.Cos(deltaLonRad) / tanDecl);
            var latDeg = Math.Clamp(latRad * (180.0 / Math.PI), MapLatMin, MapLatMax);
            buffer[i] = Project(latDeg, lon);
        }

        return count;
    }

    /// <summary>Samples a regular Robinson screen-space dot lattice, keeping every cell that falls on land.</summary>
    public static WorldDot[] BuildDotGrid(int columns, int rows)
    {
        var dots = new List<WorldDot>(columns * rows / 3);
        for (var r = 0; r < rows; r++)
        {
            var v = (r + 0.5) / rows;
            for (var c = 0; c < columns; c++)
            {
                var u = (c + 0.5) / columns;
                if (!TryUnproject(u, v, out var lat, out var lon))
                {
                    continue;
                }
                if (!IsLand(lat, lon))
                {
                    continue;
                }
                var latRad = lat * (Math.PI / 180.0);
                var lonRad = lon * (Math.PI / 180.0);
                var cosLat = Math.Cos(latRad);
                dots.Add(new WorldDot(
                    (float)u,
                    (float)v,
                    (float)(cosLat * Math.Cos(lonRad)),
                    (float)(cosLat * Math.Sin(lonRad)),
                    (float)Math.Sin(latRad)));
            }
        }
        return dots.ToArray();
    }

    private static void RobinsonForward(double latDeg, double lonDeg, out double x, out double y)
    {
        var absLat = Math.Abs(latDeg);
        var idx = Math.Min(17, (int)(absLat / 5.0));
        var t = (absLat - idx * 5.0) / 5.0;
        var rx = s_robinsonX[idx] + (s_robinsonX[idx + 1] - s_robinsonX[idx]) * t;
        var ry = s_robinsonY[idx] + (s_robinsonY[idx + 1] - s_robinsonY[idx]) * t;
        x = (lonDeg / 180.0) * rx;
        y = Math.CopySign(ry * RobinsonYScale, latDeg);
    }

    private static double RobinsonY(double latDeg)
    {
        RobinsonForward(latDeg, 0, out _, out var y);
        return y;
    }

    private static double NormalizePositiveDegrees(double degrees)
    {
        var r = degrees % 360.0;
        return r < 0 ? r + 360.0 : r;
    }

    private static double NormalizeSignedDegrees(double degrees)
    {
        var r = ((degrees + 180.0) % 360.0 + 360.0) % 360.0 - 180.0;
        return r;
    }

    private static byte[] DecodeLandMask()
    {
        var compressed = Convert.FromBase64String(CompressedLandMaskBase64);
        var output = new byte[MaskRows * MaskStride];
        using var input = new MemoryStream(compressed, writable: false);
        using var deflate = new DeflateStream(input, CompressionMode.Decompress);
        deflate.ReadExactly(output);
        return output;
    }

    // Natural Earth 1:110m Land (public domain), 0.5° cells from +80° to −60° (720×280 bits, raw-deflate compressed).
    private const string CompressedLandMaskBase64 =
        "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";
}
