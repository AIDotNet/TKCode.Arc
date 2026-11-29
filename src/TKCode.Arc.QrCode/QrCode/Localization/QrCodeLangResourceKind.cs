namespace TKCode.Arc.Localization;

/// <summary>Built-in text of <see cref="TKCode.Arc.QrCode"/> (Localization/*.xlf).</summary>
[LanguageCatalog]
public enum QrCodeLangResourceKind
{
    /// <summary>Default accessible name when <see cref="TKCode.Arc.QrCode.AccessibleLabel"/> is not set.</summary>
    DefaultAccessibleName,

    /// <summary>Status text shown while <see cref="TKCode.Arc.QrCode.Status"/> is <see cref="TKCode.Arc.QrCodeStatus.Loading"/>.</summary>
    LoadingText,

    /// <summary>Status text shown while <see cref="TKCode.Arc.QrCode.Status"/> is <see cref="TKCode.Arc.QrCodeStatus.Expired"/>.</summary>
    ExpiredText,

    /// <summary>Label of the refresh button in the expired or error overlay.</summary>
    RefreshAction,

    /// <summary>Status text shown while <see cref="TKCode.Arc.QrCode.Status"/> is <see cref="TKCode.Arc.QrCodeStatus.Scanned"/>.</summary>
    ScannedText,

    /// <summary>Status text shown when the payload exceeds the QR code version capacity.</summary>
    ErrorDataTooLong,

    /// <summary>Fallback error text shown when encoding fails or <see cref="TKCode.Arc.QrCode.Status"/> is <see cref="TKCode.Arc.QrCodeStatus.Error"/>.</summary>
    ErrorGeneric
}
