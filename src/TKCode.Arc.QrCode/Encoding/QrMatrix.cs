namespace TKCode.Arc.Qr;

/// <summary>
/// Immutable grid of dark and light modules produced by <see cref="QrEncoder"/>, together with each module's
/// structural role (finder, alignment, timing, format, version, or data). Zero UI dependencies; safe to share across
/// threads and export directly to SVG.
/// </summary>
public sealed class QrMatrix
{
    // Bit 0: dark (1) / light (0). Bits 1..3: QrModuleRole (0..6). Bit 4: isFunction (1).
    internal const byte DarkBit = 1 << 0;
    internal const int RoleShift = 1;
    internal const byte RoleMask = 0x07;
    internal const byte FunctionBit = 1 << 4;

    private readonly byte[] _cells;

    internal QrMatrix(int version, QrErrorCorrectionLevel errorCorrectionLevel, int maskPattern, int size, byte[] cells)
    {
        Version = version;
        ErrorCorrectionLevel = errorCorrectionLevel;
        MaskPattern = maskPattern;
        Size = size;
        _cells = cells;
    }

    /// <summary>QR Code symbol version (1–40).</summary>
    public int Version { get; }

    /// <summary>Actual error correction level encoded in the symbol (may be higher than requested when boosted).</summary>
    public QrErrorCorrectionLevel ErrorCorrectionLevel { get; }

    /// <summary>Selected mask pattern (0–7).</summary>
    public int MaskPattern { get; }

    /// <summary>Width and height of the symbol in modules (excluding any quiet zone): <c>Version * 4 + 17</c>.</summary>
    public int Size { get; }

    /// <summary>Direct read-only access to the packed cell array for fast internal renderers and exporters.</summary>
    internal ReadOnlySpan<byte> RawCells => _cells;

    /// <summary>Returns true when the module at (<paramref name="x"/>, <paramref name="y"/>) is dark; false if light or out of bounds.</summary>
    public bool this[int x, int y] => GetModule(x, y);

    /// <summary>Returns true when the module at (<paramref name="x"/>, <paramref name="y"/>) is dark; false if light or out of bounds.</summary>
    public bool GetModule(int x, int y)
    {
        if ((uint)x >= (uint)Size || (uint)y >= (uint)Size)
        {
            return false;
        }
        return (_cells[y * Size + x] & DarkBit) != 0;
    }

    /// <summary>Returns the functional role of the module at (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public QrModuleRole GetModuleRole(int x, int y)
    {
        if ((uint)x >= (uint)Size || (uint)y >= (uint)Size)
        {
            return QrModuleRole.Data;
        }
        return (QrModuleRole)((_cells[y * Size + x] >> RoleShift) & RoleMask);
    }

    /// <summary>Returns true when the module at (<paramref name="x"/>, <paramref name="y"/>) belongs to a fixed function pattern.</summary>
    public bool IsFunctionModule(int x, int y)
    {
        if ((uint)x >= (uint)Size || (uint)y >= (uint)Size)
        {
            return false;
        }
        return (_cells[y * Size + x] & FunctionBit) != 0;
    }

    /// <summary>Returns true when the module is part of one of the three 7×7 finder patterns (outer ring or inner eye).</summary>
    public bool IsFinderPattern(int x, int y)
    {
        var role = GetModuleRole(x, y);
        return role is QrModuleRole.FinderOuter or QrModuleRole.FinderInner;
    }

    internal static bool IsDarkCell(byte cell) => (cell & DarkBit) != 0;

    internal static bool IsFunctionCell(byte cell) => (cell & FunctionBit) != 0;

    internal static QrModuleRole RoleOf(byte cell) => (QrModuleRole)((cell >> RoleShift) & RoleMask);

    internal static bool IsFinderCell(byte cell)
    {
        var role = RoleOf(cell);
        return role is QrModuleRole.FinderOuter or QrModuleRole.FinderInner;
    }

    /// <summary>Packs cell flags into a single byte for internal builder use.</summary>
    internal static byte Pack(bool isDark, QrModuleRole role, bool isFunction)
        => (byte)((isDark ? DarkBit : 0) | (((byte)role & RoleMask) << RoleShift) | (isFunction ? FunctionBit : 0));

    /// <summary>Exports this matrix to a standalone vector SVG string.</summary>
    public string ToSvg(QrSvgOptions? options = null) => QrSvgExporter.ToSvg(this, options);
}
