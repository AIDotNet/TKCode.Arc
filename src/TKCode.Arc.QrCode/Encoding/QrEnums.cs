namespace TKCode.Arc.Qr;

/// <summary>
/// Error correction level of a QR Code symbol (ISO/IEC 18004). Higher levels withstand more damage or a larger
/// centered logo at the cost of a denser matrix.
/// </summary>
public enum QrErrorCorrectionLevel
{
    /// <summary>Recovers approximately 7% of codewords.</summary>
    Low = 0,

    /// <summary>Recovers approximately 15% of codewords (the default).</summary>
    Medium = 1,

    /// <summary>Recovers approximately 25% of codewords.</summary>
    Quartile = 2,

    /// <summary>Recovers approximately 30% of codewords; recommended when displaying a centered icon.</summary>
    High = 3
}

/// <summary>Reason why QR code encoding did not produce a matrix.</summary>
public enum QrEncodeError
{
    /// <summary>Encoding succeeded.</summary>
    None = 0,

    /// <summary>The input text or byte payload was null or empty.</summary>
    Empty = 1,

    /// <summary>The input exceeds the capacity of the requested maximum version and error correction level.</summary>
    DataTooLong = 2,

    /// <summary>The requested minimum or maximum version is outside the valid range 1–40, or minimum exceeds maximum.</summary>
    InvalidVersionRange = 3,

    /// <summary>The requested mask pattern is outside the valid range 0–7.</summary>
    InvalidMaskPattern = 4
}

/// <summary>Functional role of a module in a <see cref="QrMatrix"/>.</summary>
public enum QrModuleRole : byte
{
    /// <summary>Encoded data, error correction, or remainder module.</summary>
    Data = 0,

    /// <summary>Outer 7×7 ring (and 1-module white separator) of a finder pattern.</summary>
    FinderOuter = 1,

    /// <summary>Inner 3×3 solid eye of a finder pattern.</summary>
    FinderInner = 2,

    /// <summary>Alignment pattern (5×5, versions 2–40).</summary>
    Alignment = 3,

    /// <summary>Horizontal or vertical timing pattern (row 6 or column 6).</summary>
    Timing = 4,

    /// <summary>Format information bits or the always-dark module.</summary>
    Format = 5,

    /// <summary>Version information bits (versions 7–40).</summary>
    Version = 6
}
