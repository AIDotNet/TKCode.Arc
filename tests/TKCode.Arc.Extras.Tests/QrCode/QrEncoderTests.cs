using System.Text;
using TKCode.Arc.Qr;

namespace TKCode.Arc.Tests.QrCodes;

/// <summary>
/// Pure .NET tests for <see cref="QrEncoder"/>, <see cref="QrMatrix"/>, <see cref="QrPayload"/>, and
/// <see cref="QrSvgExporter"/>, including an independent ISO/IEC 18004 format/version/Reed-Solomon/bitstream decoder
/// that verifies generated symbols round-trip back to the exact original payload across versions 1–40.
/// </summary>
public class QrEncoderTests
{
    [Theory]
    [InlineData("0123456789", QrErrorCorrectionLevel.Low)]
    [InlineData("012345678901234567890123456789", QrErrorCorrectionLevel.High)]
    [InlineData("HELLO WORLD", QrErrorCorrectionLevel.Medium)]
    [InlineData("HTTPS://TKCODE.SI/ARC:42/DOCS?A=1", QrErrorCorrectionLevel.Quartile)]
    [InlineData("https://github.com/AIDotNet/TKCode.Arc", QrErrorCorrectionLevel.Medium)]
    [InlineData("https://example.com/order/99887766554433221100", QrErrorCorrectionLevel.Medium)]
    [InlineData("你好，TKCode.Arc 二维码测试！", QrErrorCorrectionLevel.High)]
    [InlineData("Emoji check 🚀✨🎉 + 日本語 + 한국어", QrErrorCorrectionLevel.Medium)]
    public void Encoded_Symbol_Decodes_Back_To_Exact_Text_With_Valid_ReedSolomon(string text, QrErrorCorrectionLevel ecc)
    {
        var matrix = QrEncoder.Encode(text, ecc);
        var decoded = DecodeAndVerifySymbol(matrix);
        decoded.ShouldBe(text);
    }

    [Theory]
    [InlineData(1, QrErrorCorrectionLevel.Low)]
    [InlineData(1, QrErrorCorrectionLevel.High)]
    [InlineData(2, QrErrorCorrectionLevel.Medium)]
    [InlineData(6, QrErrorCorrectionLevel.Quartile)]
    [InlineData(7, QrErrorCorrectionLevel.Low)]
    [InlineData(7, QrErrorCorrectionLevel.High)]
    [InlineData(10, QrErrorCorrectionLevel.Medium)]
    [InlineData(20, QrErrorCorrectionLevel.Quartile)]
    [InlineData(27, QrErrorCorrectionLevel.Medium)]
    [InlineData(32, QrErrorCorrectionLevel.Low)]
    [InlineData(40, QrErrorCorrectionLevel.Low)]
    [InlineData(40, QrErrorCorrectionLevel.High)]
    public void Specific_Versions_Including_V7_V32_And_V40_Verify_And_RoundTrip(int version, QrErrorCorrectionLevel ecc)
    {
        var payload = version == 1
            ? "ARC-V1"
            : $"TKCode.Arc-V{version}-{ecc}-" + new string('A', Math.Min(60, version * 2));
        var options = new QrEncodeOptions
        {
            MinVersion = version,
            MaxVersion = version,
            BoostErrorCorrection = false
        };

        var matrix = QrEncoder.Encode(payload, ecc, options);
        matrix.Version.ShouldBe(version);
        matrix.Size.ShouldBe(version * 4 + 17);
        matrix.ErrorCorrectionLevel.ShouldBe(ecc);

        DecodeAndVerifySymbol(matrix).ShouldBe(payload);
    }

    [Fact]
    public void Every_Mask_Pattern_Zero_Through_Seven_RoundTrips()
    {
        const string payload = "https://uiarc.dev/components/qrcode?mask=test";
        for (int mask = 0; mask < 8; mask++)
        {
            var matrix = QrEncoder.Encode(payload, QrErrorCorrectionLevel.Medium, new QrEncodeOptions { MaskPattern = mask });
            matrix.MaskPattern.ShouldBe(mask);
            DecodeAndVerifySymbol(matrix).ShouldBe(payload);
        }
    }

    [Fact]
    public void BoostErrorCorrection_Upgrades_Level_Without_Increasing_Version()
    {
        const string payload = "ARC";
        var boosted = QrEncoder.Encode(payload, QrErrorCorrectionLevel.Low, new QrEncodeOptions { BoostErrorCorrection = true });
        var unboosted = QrEncoder.Encode(payload, QrErrorCorrectionLevel.Low, new QrEncodeOptions { BoostErrorCorrection = false });

        boosted.Version.ShouldBe(1);
        boosted.ErrorCorrectionLevel.ShouldBe(QrErrorCorrectionLevel.High);
        unboosted.Version.ShouldBe(1);
        unboosted.ErrorCorrectionLevel.ShouldBe(QrErrorCorrectionLevel.Low);

        DecodeAndVerifySymbol(boosted).ShouldBe(payload);
        DecodeAndVerifySymbol(unboosted).ShouldBe(payload);
    }

    [Fact]
    public void IncludeUtf8Eci_Emits_Eci_Header_And_RoundTrips()
    {
        const string payload = "中文 ECI 26 测试";
        var matrix = QrEncoder.Encode(payload, QrErrorCorrectionLevel.Medium, new QrEncodeOptions { IncludeUtf8Eci = true });
        DecodeAndVerifySymbol(matrix, out bool sawUtf8Eci).ShouldBe(payload);
        sawUtf8Eci.ShouldBeTrue();
    }

    [Fact]
    public void EncodeBytes_RoundTrips_All_Byte_Values()
    {
        var raw = new byte[256];
        for (int i = 0; i < raw.Length; i++)
        {
            raw[i] = (byte)i;
        }

        var matrix = QrEncoder.EncodeBytes(raw, QrErrorCorrectionLevel.Quartile);
        DecodeRawBytesAndVerify(matrix).ShouldBe(raw);
    }

    [Fact]
    public void TryEncode_Reports_Structured_Errors_Without_Throwing()
    {
        QrEncoder.TryEncode(null).Error.ShouldBe(QrEncodeError.Empty);
        QrEncoder.TryEncode(string.Empty).Error.ShouldBe(QrEncodeError.Empty);
        QrEncoder.TryEncodeBytes([]).Error.ShouldBe(QrEncodeError.Empty);

        QrEncoder.TryEncode("ok", options: new QrEncodeOptions { MinVersion = 0 }).Error.ShouldBe(QrEncodeError.InvalidVersionRange);
        QrEncoder.TryEncode("ok", options: new QrEncodeOptions { MaxVersion = 41 }).Error.ShouldBe(QrEncodeError.InvalidVersionRange);
        QrEncoder.TryEncode("ok", options: new QrEncodeOptions { MinVersion = 5, MaxVersion = 3 }).Error.ShouldBe(QrEncodeError.InvalidVersionRange);
        QrEncoder.TryEncode("ok", options: new QrEncodeOptions { MaskPattern = 8 }).Error.ShouldBe(QrEncodeError.InvalidMaskPattern);

        var tooLong = new string('x', 4000);
        var result = QrEncoder.TryEncode(tooLong, QrErrorCorrectionLevel.High);
        result.IsSuccess.ShouldBeFalse();
        result.Matrix.ShouldBeNull();
        result.Error.ShouldBe(QrEncodeError.DataTooLong);
    }

    [Fact]
    public void Matrix_Reports_Finder_And_Function_Module_Roles()
    {
        var matrix = QrEncoder.Encode("TKCode.Arc", QrErrorCorrectionLevel.Medium);

        // Top-left 7x7 finder outer ring and 3x3 inner eye.
        matrix.GetModuleRole(0, 0).ShouldBe(QrModuleRole.FinderOuter);
        matrix.GetModule(0, 0).ShouldBeTrue();
        matrix.GetModuleRole(3, 3).ShouldBe(QrModuleRole.FinderInner);
        matrix.GetModule(3, 3).ShouldBeTrue();
        matrix.IsFinderPattern(3, 3).ShouldBeTrue();
        matrix.IsFunctionModule(3, 3).ShouldBeTrue();

        // Dark module at (8, size - 8).
        matrix.GetModule(8, matrix.Size - 8).ShouldBeTrue();
        matrix.GetModuleRole(8, matrix.Size - 8).ShouldBe(QrModuleRole.Format);

        // Out-of-bounds reads safely return false.
        matrix.GetModule(-1, 0).ShouldBeFalse();
        matrix.GetModule(matrix.Size, matrix.Size).ShouldBeFalse();
    }

    [Fact]
    public void Payload_Helpers_Format_And_Escape_Standard_Schemes()
    {
        QrPayload.WiFi("My;Net:1", "p@ss\\word;1", QrWifiAuthentication.Wpa, isHidden: true)
            .ShouldBe("WIFI:T:WPA;S:My\\;Net\\:1;P:p@ss\\\\word\\;1;H:true;;");
        QrPayload.WiFi("Guest", authentication: QrWifiAuthentication.None)
            .ShouldBe("WIFI:T:nopass;S:Guest;;");
        QrPayload.Totp("TKCode", "user@example.com", "JBSW Y3DP EHPK 3PXP", digits: 8, periodSeconds: 60, algorithm: "SHA256")
            .ShouldBe("otpauth://totp/TKCode:user%40example.com?secret=JBSWY3DPEHPK3PXP&issuer=TKCode&algorithm=SHA256&digits=8&period=60");
        QrPayload.MailTo("hi@example.com", "Hello World", "Line 1")
            .ShouldBe("mailto:hi@example.com?subject=Hello%20World&body=Line%201");
        QrPayload.Phone(" +1-555-0100 ").ShouldBe("tel:+1-555-0100");
        QrPayload.Sms("+15550100", "Hi").ShouldBe("SMSTO:+15550100:Hi");
        QrPayload.Geo(31.230416, 121.473701).ShouldBe("geo:31.230416,121.473701");

        var vcard = QrPayload.VCard("Ada; Lovelace", phone: "+123", email: "ada@example.com", organization: "Analytical, Inc");
        vcard.ShouldContain("BEGIN:VCARD");
        vcard.ShouldContain("FN:Ada\\; Lovelace");
        vcard.ShouldContain("ORG:Analytical\\, Inc");
        vcard.ShouldContain("END:VCARD");
    }

    [Fact]
    public void SvgExporter_Emits_Valid_Vector_Markup_For_All_Shapes_And_Options()
    {
        var matrix = QrEncoder.Encode("https://tkcode.si", QrErrorCorrectionLevel.Medium);

        var squareSvg = matrix.ToSvg();
        int expectedViewBox = matrix.Size + 8;
        squareSvg.ShouldContain($"viewBox=\"0 0 {expectedViewBox} {expectedViewBox}\"");
        squareSvg.ShouldContain("shape-rendering=\"crispEdges\"");
        squareSvg.ShouldContain("fill=\"#FFFFFF\"");
        squareSvg.ShouldContain("fill=\"#000000\"");

        var styledSvg = QrSvgExporter.ToSvg(matrix, new QrSvgOptions
        {
            QuietZoneModules = 2,
            ForegroundColor = "#111827",
            FinderColor = "#2563EB",
            BackgroundColor = null,
            ModuleShape = QrModuleShape.Dots,
            FinderShape = QrFinderShape.Circle
        });
        int compactViewBox = matrix.Size + 4;
        styledSvg.ShouldContain($"viewBox=\"0 0 {compactViewBox} {compactViewBox}\"");
        styledSvg.ShouldNotContain("<rect ");
        styledSvg.ShouldContain("fill=\"#111827\"");
        styledSvg.ShouldContain("fill=\"#2563EB\"");
    }

    // -------------------------------------------------------------------------
    // Independent ISO/IEC 18004 verifier & decoder (test-only oracle)
    // -------------------------------------------------------------------------

    private static string DecodeAndVerifySymbol(QrMatrix matrix)
        => DecodeAndVerifySymbol(matrix, out _);

    private static string DecodeAndVerifySymbol(QrMatrix matrix, out bool sawUtf8Eci)
    {
        var dataCodewords = ExtractAndVerifyDataCodewords(matrix);
        return DecodeSegmentsToString(dataCodewords, matrix.Version, out sawUtf8Eci);
    }

    private static byte[] DecodeRawBytesAndVerify(QrMatrix matrix)
    {
        var dataCodewords = ExtractAndVerifyDataCodewords(matrix);
        int bitPos = 0;
        int ReadBits(int count)
        {
            int val = 0;
            for (int i = 0; i < count; i++)
            {
                val = (val << 1) | ((dataCodewords[bitPos >> 3] >> (7 - (bitPos & 7))) & 1);
                bitPos++;
            }
            return val;
        }

        int mode = ReadBits(4);
        mode.ShouldBe(0x4);
        int ccBits = matrix.Version <= 9 ? 8 : 16;
        int length = ReadBits(ccBits);
        var bytes = new byte[length];
        for (int i = 0; i < length; i++)
        {
            bytes[i] = (byte)ReadBits(8);
        }
        return bytes;
    }

    private static byte[] ExtractAndVerifyDataCodewords(QrMatrix matrix)
    {
        int size = matrix.Size;
        int version = matrix.Version;

        // 1. Read both format information copies and verify BCH(15,5) & exact match.
        int fmt1 = 0;
        for (int i = 0; i <= 5; i++)
        {
            if (matrix.GetModule(8, i)) fmt1 |= 1 << i;
        }
        if (matrix.GetModule(8, 7)) fmt1 |= 1 << 6;
        if (matrix.GetModule(8, 8)) fmt1 |= 1 << 7;
        if (matrix.GetModule(7, 8)) fmt1 |= 1 << 8;
        for (int i = 9; i < 15; i++)
        {
            if (matrix.GetModule(14 - i, 8)) fmt1 |= 1 << i;
        }

        int fmt2 = 0;
        for (int i = 0; i < 8; i++)
        {
            if (matrix.GetModule(size - 1 - i, 8)) fmt2 |= 1 << i;
        }
        for (int i = 8; i < 15; i++)
        {
            if (matrix.GetModule(8, size - 15 + i)) fmt2 |= 1 << i;
        }

        fmt1.ShouldBe(fmt2, "Both format info copies must be identical");
        int unmaskedFmt = fmt1 ^ 0x5412;
        int fmtData = unmaskedFmt >> 10;
        int fmtRem = fmtData;
        for (int i = 0; i < 10; i++)
        {
            fmtRem = (fmtRem << 1) ^ ((fmtRem >> 9) * 0x537);
        }
        ((fmtData << 10) | fmtRem).ShouldBe(unmaskedFmt, "Format BCH(15,5) check failed");

        int mask = fmtData & 0x7;
        mask.ShouldBe(matrix.MaskPattern);
        var ecc = (fmtData >> 3) switch
        {
            1 => QrErrorCorrectionLevel.Low,
            0 => QrErrorCorrectionLevel.Medium,
            3 => QrErrorCorrectionLevel.Quartile,
            2 => QrErrorCorrectionLevel.High,
            _ => throw new InvalidOperationException("Invalid ECC indicator")
        };
        ecc.ShouldBe(matrix.ErrorCorrectionLevel);

        // 2. Verify version info bits for V7..V40.
        if (version >= 7)
        {
            int verA = 0;
            int verB = 0;
            for (int i = 0; i < 18; i++)
            {
                int a = size - 11 + i % 3;
                int b = i / 3;
                if (matrix.GetModule(a, b)) verA |= 1 << i;
                if (matrix.GetModule(b, a)) verB |= 1 << i;
            }
            verA.ShouldBe(verB, "Both version info copies must match");
            (verA >> 12).ShouldBe(version);
            int verRem = version;
            for (int i = 0; i < 12; i++)
            {
                verRem = (verRem << 1) ^ ((verRem >> 11) * 0x1F25);
            }
            ((version << 12) | verRem).ShouldBe(verA, "Version BCH(18,6) check failed");
        }

        // 3. Read raw zigzag bits after unmasking.
        int rawCodewords = QrEncoder.GetNumRawDataModules(version) / 8;
        var allCodewords = new byte[rawCodewords];
        int bitIdx = 0;
        int totalBits = rawCodewords * 8;
        for (int right = size - 1; right >= 1; right -= 2)
        {
            if (right == 6)
            {
                right = 5;
            }
            for (int vert = 0; vert < size; vert++)
            {
                for (int j = 0; j < 2; j++)
                {
                    int x = right - j;
                    bool upward = ((right + 1) & 2) == 0;
                    int y = upward ? size - 1 - vert : vert;
                    if (!matrix.IsFunctionModule(x, y) && bitIdx < totalBits)
                    {
                        bool invert = mask switch
                        {
                            0 => ((x + y) & 1) == 0,
                            1 => (y & 1) == 0,
                            2 => x % 3 == 0,
                            3 => (x + y) % 3 == 0,
                            4 => ((x / 3 + y / 2) & 1) == 0,
                            5 => ((x * y) & 1) + (x * y) % 3 == 0,
                            6 => ((((x * y) & 1) + (x * y) % 3) & 1) == 0,
                            7 => ((((x + y) & 1) + (x * y) % 3) & 1) == 0,
                            _ => false
                        };
                        bool bit = matrix.GetModule(x, y) ^ invert;
                        if (bit)
                        {
                            allCodewords[bitIdx >> 3] |= (byte)(1 << (7 - (bitIdx & 7)));
                        }
                        bitIdx++;
                    }
                }
            }
        }
        bitIdx.ShouldBe(totalBits);

        // 4. De-interleave blocks and verify Reed-Solomon remainder for EVERY block.
        int numBlocks = QrEncoder.GetNumErrorCorrectionBlocks(version, ecc);
        int blockEccLen = QrEncoder.GetEccCodewordsPerBlock(version, ecc);
        int numShortBlocks = numBlocks - rawCodewords % numBlocks;
        int shortBlockLen = rawCodewords / numBlocks;
        int shortDataLen = shortBlockLen - blockEccLen;
        int maxDataLen = shortDataLen + 1;

        var blockData = new byte[numBlocks][];
        var blockEcc = new byte[numBlocks][];
        for (int b = 0; b < numBlocks; b++)
        {
            blockData[b] = new byte[b < numShortBlocks ? shortDataLen : maxDataLen];
            blockEcc[b] = new byte[blockEccLen];
        }

        int idx = 0;
        for (int i = 0; i < maxDataLen; i++)
        {
            for (int b = 0; b < numBlocks; b++)
            {
                if (i == shortDataLen && b < numShortBlocks)
                {
                    continue;
                }
                blockData[b][i] = allCodewords[idx++];
            }
        }
        for (int i = 0; i < blockEccLen; i++)
        {
            for (int b = 0; b < numBlocks; b++)
            {
                blockEcc[b][i] = allCodewords[idx++];
            }
        }
        idx.ShouldBe(rawCodewords);

        var divisor = ReedSolomon.ComputeDivisor(blockEccLen);
        var dataOut = new List<byte>(QrEncoder.GetNumDataCodewords(version, ecc));
        for (int b = 0; b < numBlocks; b++)
        {
            var expectedEcc = ReedSolomon.ComputeRemainder(blockData[b], divisor);
            blockEcc[b].ShouldBe(expectedEcc, $"Reed-Solomon ECC mismatch in block {b} (V{version} {ecc})");
            dataOut.AddRange(blockData[b]);
        }
        return dataOut.ToArray();
    }

    private static string DecodeSegmentsToString(byte[] dataCodewords, int version, out bool sawUtf8Eci)
    {
        const string alnumCharset = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:";
        sawUtf8Eci = false;
        int totalBits = dataCodewords.Length * 8;
        int bitPos = 0;
        int bucket = version <= 9 ? 0 : version <= 26 ? 1 : 2;

        int ReadBits(int count)
        {
            int val = 0;
            for (int i = 0; i < count; i++)
            {
                val = (val << 1) | ((dataCodewords[bitPos >> 3] >> (7 - (bitPos & 7))) & 1);
                bitPos++;
            }
            return val;
        }

        var sb = new StringBuilder();
        while (bitPos + 4 <= totalBits)
        {
            int mode = ReadBits(4);
            if (mode == 0)
            {
                break; // Terminator
            }
            if (mode == 0x7)
            {
                int first = ReadBits(8);
                if (first == 26)
                {
                    sawUtf8Eci = true;
                }
                continue;
            }
            if (mode == 0x1)
            {
                int ccBits = bucket switch { 0 => 10, 1 => 12, _ => 14 };
                int count = ReadBits(ccBits);
                while (count >= 3)
                {
                    sb.Append(ReadBits(10).ToString("D3"));
                    count -= 3;
                }
                if (count == 2)
                {
                    sb.Append(ReadBits(7).ToString("D2"));
                }
                else if (count == 1)
                {
                    sb.Append(ReadBits(4).ToString("D1"));
                }
            }
            else if (mode == 0x2)
            {
                int ccBits = bucket switch { 0 => 9, 1 => 11, _ => 13 };
                int count = ReadBits(ccBits);
                while (count >= 2)
                {
                    int val = ReadBits(11);
                    sb.Append(alnumCharset[val / 45]);
                    sb.Append(alnumCharset[val % 45]);
                    count -= 2;
                }
                if (count == 1)
                {
                    sb.Append(alnumCharset[ReadBits(6)]);
                }
            }
            else if (mode == 0x4)
            {
                int ccBits = bucket == 0 ? 8 : 16;
                int count = ReadBits(ccBits);
                var bytes = new byte[count];
                for (int i = 0; i < count; i++)
                {
                    bytes[i] = (byte)ReadBits(8);
                }
                sb.Append(Encoding.UTF8.GetString(bytes));
            }
            else
            {
                throw new InvalidOperationException($"Unexpected QR mode indicator: 0x{mode:X}");
            }
        }
        return sb.ToString();
    }
}
