namespace TKCode.Arc.Qr;

/// <summary>
/// Options controlling ISO/IEC 18004 QR Code encoding in <see cref="QrEncoder"/>.
/// </summary>
public sealed record QrEncodeOptions
{
    /// <summary>Default encoding options (versions 1–40, automatic mask, ECC boosting enabled, no ECI prefix).</summary>
    public static QrEncodeOptions Default { get; } = new();

    /// <summary>Smallest allowed QR Code version (1–40, default 1).</summary>
    public int MinVersion { get; init; } = QrEncoder.MinVersion;

    /// <summary>Largest allowed QR Code version (1–40, default 40).</summary>
    public int MaxVersion { get; init; } = QrEncoder.MaxVersion;

    /// <summary>
    /// When true (the default), upgrades the error correction level automatically if a higher level still fits inside
    /// the smallest version that holds the payload.
    /// </summary>
    public bool BoostErrorCorrection { get; init; } = true;

    /// <summary>
    /// Optional forced mask pattern (0–7). Leave <see langword="null"/> (the default) to evaluate all eight masks and
    /// choose the one with the lowest ISO/IEC 18004 penalty score.
    /// </summary>
    public int? MaskPattern { get; init; }

    /// <summary>
    /// When true, prepends an ECI assignment header for UTF-8 (assignment 26) before byte-mode segments containing
    /// non-ASCII bytes. Default is <see langword="false"/> for broad scanner compatibility and smaller symbols.
    /// </summary>
    public bool IncludeUtf8Eci { get; init; }
}

/// <summary>
/// Result of <see cref="QrEncoder.TryEncode(string?, QrErrorCorrectionLevel, QrEncodeOptions?)"/> and
/// <see cref="QrEncoder.TryEncodeBytes(ReadOnlySpan{byte}, QrErrorCorrectionLevel, QrEncodeOptions?)"/>.
/// </summary>
public readonly struct QrEncodeResult
{
    private QrEncodeResult(QrMatrix? matrix, QrEncodeError error)
    {
        Matrix = matrix;
        Error = error;
    }

    /// <summary>The encoded QR matrix when <see cref="IsSuccess"/> is true; otherwise <see langword="null"/>.</summary>
    public QrMatrix? Matrix { get; }

    /// <summary>The error reason when encoding failed, or <see cref="QrEncodeError.None"/> on success.</summary>
    public QrEncodeError Error { get; }

    /// <summary>True when <see cref="Matrix"/> was produced without error.</summary>
    public bool IsSuccess => Error == QrEncodeError.None && Matrix is not null;

    internal static QrEncodeResult Success(QrMatrix matrix) => new(matrix, QrEncodeError.None);

    internal static QrEncodeResult Failure(QrEncodeError error) => new(null, error);
}
