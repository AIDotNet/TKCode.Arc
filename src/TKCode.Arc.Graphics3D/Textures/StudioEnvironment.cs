using System.Numerics;
using TKCode.Arc.Graphics3D.Rhi;

namespace TKCode.Arc.Graphics3D;

/// <summary>Procedural studio softbox <see cref="CubeTexture"/> environments for image-based lighting of metallic and
/// glossy PBR surfaces without external HDR assets. Uses sRGB RGBA8 so it runs identically on desktop OpenGL, OpenGL ES
/// and WebGL 2.</summary>
public static class StudioEnvironment
{
    /// <summary>Creates a studio softbox cube environment tuned for dark metallic surfaces (warm overhead key, cool
    /// side rim strip, golden kicker and subtle horizon bounce).</summary>
    /// <param name="size">Texels per cube face edge (clamped to 16..256; default 64).</param>
    public static CubeTexture Create(int size = 64)
    {
        size = Math.Clamp(size, 16, 256);
        var faces = new TextureImage[6];
        var keyDir = Vector3.Normalize(new Vector3(0.18f, 0.88f, 0.44f));
        var warmRimDir = Vector3.Normalize(new Vector3(0.84f, 0.36f, -0.40f));
        var coolRimDir = Vector3.Normalize(new Vector3(-0.86f, 0.28f, 0.42f));
        var frontFillDir = Vector3.Normalize(new Vector3(-0.15f, 0.24f, 0.96f));
        var backGlowDir = Vector3.Normalize(new Vector3(0.05f, 0.14f, -0.98f));

        for (var face = 0; face < 6; face++)
        {
            var rgba = new byte[size * size * 4];
            for (var y = 0; y < size; y++)
            {
                var t = (y + 0.5f) / size;
                for (var x = 0; x < size; x++)
                {
                    var s = (x + 0.5f) / size;
                    var d = Vector3.Normalize(FaceDirection(face, s, t));

                    // Base studio gradient: warm-slate ceiling fading to deep charcoal floor.
                    var up = Math.Clamp((d.Y * 0.5f) + 0.5f, 0f, 1f);
                    var color = Vector3.Lerp(new Vector3(0.03f, 0.035f, 0.048f), new Vector3(0.14f, 0.15f, 0.18f), up * up);

                    // Overhead rectangular softbox (warm champagne white) for crisp metallic top reflections.
                    if (d.Y > 0.35f)
                    {
                        var px = MathF.Abs(d.X / MathF.Max(d.Y, 0.001f));
                        var pz = MathF.Abs(d.Z / MathF.Max(d.Y, 0.001f));
                        var softbox = SmoothBox(px, 0.85f, 0.28f) * SmoothBox(pz, 0.52f, 0.22f);
                        color += new Vector3(1.15f, 1.08f, 0.96f) * softbox;
                    }

                    // Broad overhead directional highlight.
                    var key = MathF.Pow(MathF.Max(0f, Vector3.Dot(d, keyDir)), 10f);
                    color += new Vector3(0.95f, 0.86f, 0.72f) * (key * 0.85f);

                    // Left cool indigo-cyan studio strip light (gives brushed titanium & iridescent depth).
                    var cool = MathF.Pow(MathF.Max(0f, Vector3.Dot(d, coolRimDir)), 14f);
                    color += new Vector3(0.42f, 0.68f, 1.05f) * (cool * 0.95f);

                    // Right warm gold rim kicker (catches beveled card edges).
                    var warm = MathF.Pow(MathF.Max(0f, Vector3.Dot(d, warmRimDir)), 16f);
                    color += new Vector3(1.10f, 0.78f, 0.42f) * (warm * 0.90f);

                    // Gentle frontal soft diffuser so faces stay legible even at steep grazing angles.
                    var front = MathF.Pow(MathF.Max(0f, Vector3.Dot(d, frontFillDir)), 6f);
                    color += new Vector3(0.32f, 0.34f, 0.40f) * (front * 0.55f);

                    // Subtle back halo so flipped cards & rims sparkle from behind too.
                    var back = MathF.Pow(MathF.Max(0f, Vector3.Dot(d, backGlowDir)), 10f);
                    color += new Vector3(0.50f, 0.44f, 0.38f) * (back * 0.48f);

                    // Crisp horizon studio bounce ribbon.
                    var horizon = MathF.Exp(-MathF.Pow(d.Y * 5.5f, 2f));
                    color += new Vector3(0.09f, 0.085f, 0.10f) * horizon;

                    var o = ((y * size) + x) * 4;
                    rgba[o] = LinearToSrgbByte(color.X);
                    rgba[o + 1] = LinearToSrgbByte(color.Y);
                    rgba[o + 2] = LinearToSrgbByte(color.Z);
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
        // Soft shoulder compression so bright softboxes stay smooth inside 8-bit sRGB.
        var c = Math.Clamp(linear / (1f + (linear * 0.35f)), 0f, 1f);
        var srgb = c <= 0.0031308f ? c * 12.92f : (1.055f * MathF.Pow(c, 1f / 2.4f)) - 0.055f;
        return (byte)Math.Clamp((int)MathF.Round(srgb * 255f), 0, 255);
    }
}
