using System.Numerics;
using TKCode.Arc.Graphics3D.Rhi;

namespace TKCode.Arc.Graphics3D;

/// <summary>Procedural studio softbox <see cref="CubeTexture"/> environments for image-based lighting of metallic and
/// glossy PBR surfaces without external HDR assets. Uses sRGB RGBA8 so it runs identically on desktop OpenGL, OpenGL ES
/// and WebGL 2.</summary>
public static class StudioEnvironment
{
    private const int SrgbLutSize = 1024;
    private static readonly byte[] s_linearToSrgb = BuildLinearToSrgbLut();

    /// <summary>Creates a studio softbox cube environment tuned for anodized and brushed metallic surfaces (warm
    /// overhead champagne softbox, amber side kicker, cool sky rim and soft floor bounce on a deep studio backdrop).</summary>
    /// <param name="size">Texels per cube face edge (clamped to 16..256; default 64).</param>
    public static CubeTexture Create(int size = 64)
    {
        size = Math.Clamp(size, 16, 256);
        var faces = new TextureImage[6];
        var keyDir = Vector3.Normalize(new Vector3(0.32f, 0.72f, 0.61f));
        var amberRimDir = Vector3.Normalize(new Vector3(-0.86f, 0.38f, 0.34f));
        var coolRimDir = Vector3.Normalize(new Vector3(0.75f, 0.30f, -0.58f));
        var bottomFillDir = Vector3.Normalize(new Vector3(0.0f, -0.83f, 0.55f));
        var invSize = 1f / size;

        for (var face = 0; face < 6; face++)
        {
            var rgba = new byte[size * size * 4];
            for (var y = 0; y < size; y++)
            {
                var t = (y + 0.5f) * invSize;
                for (var x = 0; x < size; x++)
                {
                    var s = (x + 0.5f) * invSize;
                    var d = Vector3.Normalize(FaceDirection(face, s, t));

                    // Deep studio room base (#0c0c10) so dark anodized obsidian stays rich velvet black.
                    var up = Math.Clamp((d.Y * 0.5f) + 0.5f, 0f, 1f);
                    var up2 = up * up;
                    var cx = 0.012f + (0.042f * up2);
                    var cy = 0.013f + (0.044f * up2);
                    var cz = 0.020f + (0.056f * up2);

                    // Overhead rectangular champagne softbox for crisp specular sweeps across metal faces & beveled rims.
                    if (d.Y > 0.32f)
                    {
                        var invY = 1f / d.Y;
                        var px = MathF.Abs(d.X * invY);
                        var pz = MathF.Abs(d.Z * invY);
                        var softbox = SmoothBox(px, 0.82f, 0.28f) * SmoothBox(pz, 0.54f, 0.24f);
                        if (softbox > 0f)
                        {
                            cx += 1.45f * softbox;
                            cy += 1.32f * softbox;
                            cz += 1.16f * softbox;
                        }
                    }

                    // Broad overhead warm key lobe (d^8 via squaring — zero MathF.Pow in interpreter).
                    var kDot = Vector3.Dot(d, keyDir);
                    if (kDot > 0f)
                    {
                        var k2 = kDot * kDot;
                        var k4 = k2 * k2;
                        var k8 = k4 * k4;
                        cx += 1.10f * k8;
                        cy += 0.99f * k8;
                        cz += 0.85f * k8;
                    }

                    // Left warm amber-orange strip light (gives obsidian edges & amber cards rich warmth).
                    var aDot = Vector3.Dot(d, amberRimDir);
                    if (aDot > 0f)
                    {
                        var a2 = aDot * aDot;
                        var a4 = a2 * a2;
                        var a8 = a4 * a4;
                        var a12 = a8 * a4;
                        cx += 1.25f * a12;
                        cy += 0.72f * a12;
                        cz += 0.34f * a12;
                    }

                    // Back-right cool sky rim strip (separates titanium silver & chamfered rims).
                    var cDot = Vector3.Dot(d, coolRimDir);
                    if (cDot > 0f)
                    {
                        var c2 = cDot * cDot;
                        var c4 = c2 * c2;
                        var c8 = c4 * c4;
                        var c12 = c8 * c4;
                        cx += 0.68f * c12;
                        cy += 0.82f * c12;
                        cz += 1.10f * c12;
                    }

                    // Subtle lower front bounce so tilted faces never crush completely black.
                    var bDot = Vector3.Dot(d, bottomFillDir);
                    if (bDot > 0f)
                    {
                        var b2 = bDot * bDot;
                        var b6 = b2 * b2 * b2;
                        cx += 0.38f * b6;
                        cy += 0.38f * b6;
                        cz += 0.42f * b6;
                    }

                    var o = ((y * size) + x) * 4;
                    rgba[o] = LinearToSrgbByte(cx);
                    rgba[o + 1] = LinearToSrgbByte(cy);
                    rgba[o + 2] = LinearToSrgbByte(cz);
                    rgba[o + 3] = 255;
                }
            }

            faces[face] = new TextureImage(size, size, TextureFormat.RGBA8, rgba);
        }

        return new CubeTexture(faces, TextureColorSpace.Srgb) { Name = "studioEnvironment" };
    }

    private static Vector3 FaceDirection(int face, float s, float t)
    {
        var x = (s * 2f) - 1f;
        var y = (t * 2f) - 1f;
        return face switch
        {
            0 => new Vector3(1f, -y, -x),
            1 => new Vector3(-1f, -y, x),
            2 => new Vector3(x, 1f, y),
            3 => new Vector3(x, -1f, -y),
            4 => new Vector3(x, -y, 1f),
            _ => new Vector3(-x, -y, -1f),
        };
    }

    private static float SmoothBox(float absCoord, float halfExtent, float feather)
    {
        var t = Math.Clamp((absCoord - halfExtent) / MathF.Max(feather, 1e-4f), 0f, 1f);
        return 1f - (t * t * (3f - (2f * t)));
    }

    private static byte LinearToSrgbByte(float linear)
    {
        if (linear <= 0f)
        {
            return 0;
        }

        // Soft shoulder compression mapped into precomputed sRGB LUT.
        var c = linear / (1f + (linear * 0.35f));
        if (c >= 1f)
        {
            return 255;
        }

        return s_linearToSrgb[(int)(c * (SrgbLutSize - 1))];
    }

    private static byte[] BuildLinearToSrgbLut()
    {
        var lut = new byte[SrgbLutSize];
        for (var i = 0; i < SrgbLutSize; i++)
        {
            var c = (float)i / (SrgbLutSize - 1);
            var srgb = c <= 0.0031308f ? c * 12.92f : (1.055f * MathF.Pow(c, 1f / 2.4f)) - 0.055f;
            lut[i] = (byte)Math.Clamp((int)MathF.Round(srgb * 255f), 0, 255);
        }

        return lut;
    }
}
