using TKCode.Arc.Qr;

namespace TKCode.Arc;

/// <summary>Container appearance of a <see cref="QrCode"/>.</summary>
public enum QrCodeVariant
{
    /// <summary>Framed inside an Arc card surface with border, padding, corner radius, and resting shadow (default).</summary>
    Bordered = 0,

    /// <summary>Draws only the QR code and its quiet zone without outer frame chrome.</summary>
    Borderless = 1
}

/// <summary>Operational lifecycle status of a <see cref="QrCode"/>.</summary>
public enum QrCodeStatus
{
    /// <summary>Normal scannable QR code (default).</summary>
    Active = 0,

    /// <summary>Shows a loading overlay with a spinner while a code or session token is being fetched.</summary>
    Loading = 1,

    /// <summary>Shows an expired overlay with a refresh action.</summary>
    Expired = 2,

    /// <summary>Shows a scanned confirmation overlay with a checkmark.</summary>
    Scanned = 3,

    /// <summary>Shows an error overlay with a retry action.</summary>
    Error = 4
}

/// <summary>How a <see cref="QrCode"/> chooses default module and surface colors across light and dark themes.</summary>
public enum QrColorScheme
{
    /// <summary>
    /// Keeps dark modules on a high-contrast light surface in both light and dark themes so every hardware and mobile
    /// scanner reads the symbol reliably (default).
    /// </summary>
    Scannable = 0,

    /// <summary>
    /// Follows the active theme's <c>Foreground</c> and <c>Surface</c> tokens (producing inverted light-on-dark modules
    /// in dark themes; some legacy scanners may take longer to recognize inverted symbols).
    /// </summary>
    Adaptive = 1
}

/// <summary>Event data for <see cref="QrCode.Encoded"/>.</summary>
public sealed class QrCodeEncodedEventArgs : EventArgs
{
    public QrCodeEncodedEventArgs(QrMatrix? matrix, QrEncodeError error)
    {
        Matrix = matrix;
        Error = error;
    }

    /// <summary>The newly encoded QR matrix, or <see langword="null"/> if encoding failed or the value was empty.</summary>
    public QrMatrix? Matrix { get; }

    /// <summary>The encoding error, or <see cref="QrEncodeError.None"/> when <see cref="IsSuccess"/> is true.</summary>
    public QrEncodeError Error { get; }

    /// <summary>True when <see cref="Matrix"/> was generated cleanly.</summary>
    public bool IsSuccess => Error == QrEncodeError.None && Matrix is not null;
}
