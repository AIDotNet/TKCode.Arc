using System.Numerics;

namespace TKCode.Arc.Graphics3D;

/// <summary>A rounded, chamfered metallic card slab centered on the origin in the XY plane.
/// Material groups: 0 front face (+Z, planar UVs 0..1), 1 back face (-Z, horizontally mirrored UVs so text reads
/// left-to-right after a 180° Y flip), 2 beveled perimeter rim with smooth chamfer normals.</summary>
public class RoundedCardGeometry : BufferGeometry
{
    /// <summary>Creates a rounded, beveled card geometry.</summary>
    /// <param name="width">Total width along X.</param>
    /// <param name="height">Total height along Y.</param>
    /// <param name="thickness">Total thickness along Z (including both bevels).</param>
    /// <param name="cornerRadius">Radius of the four rounded corners.</param>
    /// <param name="cornerSegments">Curve subdivisions per 90° corner.</param>
    /// <param name="bevelSize">In-plane width of the chamfer around the front and back perimeter.</param>
    /// <param name="bevelSegments">Subdivisions along each chamfer arc.</param>
    public RoundedCardGeometry(
        float width = 3.4f,
        float height = 2.14f,
        float thickness = 0.048f,
        float cornerRadius = 0.16f,
        int cornerSegments = 10,
        float bevelSize = 0.018f,
        int bevelSegments = 3)
    {
        Name = "roundedCard";
        width = MathF.Max(0.01f, width);
        height = MathF.Max(0.01f, height);
        thickness = MathF.Max(0.002f, thickness);
        cornerSegments = Math.Max(2, cornerSegments);
        bevelSegments = Math.Max(1, bevelSegments);

        var halfW = width * 0.5f;
        var halfH = height * 0.5f;
        var halfZ = thickness * 0.5f;
        var maxRadius = MathF.Min(halfW, halfH) * 0.49f;
        var radius = Math.Clamp(cornerRadius, 0.002f, maxRadius);
        var bevel = Math.Clamp(bevelSize, 0f, MathF.Min(radius * 0.45f, halfZ * 0.85f));
        var bevelZ = Math.Clamp(bevel, 0f, halfZ * 0.72f);

        // Counter-clockwise perimeter points and analytical outward 2D normals.
        var ring = BuildPerimeter(halfW, halfH, radius, cornerSegments);
        var n = ring.Length;

        var b = new GeometryBuilder();

        // ---- Group 0: Front face (+Z) ----
        var frontStart = b.Indices.Count;
        var frontCenter = b.Add(new Vector3(0f, 0f, halfZ), Vector3.UnitZ, new Vector2(0.5f, 0.5f));
        var frontRingStart = b.VertexCount;
        for (var i = 0; i < n; i++)
        {
            var p = ring[i].Point - (ring[i].Normal * bevel);
            var uv = new Vector2((p.X + halfW) / width, (p.Y + halfH) / height);
            b.Add(new Vector3(p.X, p.Y, halfZ), Vector3.UnitZ, uv);
        }

        for (var i = 0; i < n; i++)
        {
            var next = (i + 1) % n;
            b.Triangle(frontCenter, frontRingStart + i, frontRingStart + next);
        }

        var frontCount = b.Indices.Count - frontStart;

        // ---- Group 1: Back face (-Z) ----
        var backStart = b.Indices.Count;
        var backCenter = b.Add(new Vector3(0f, 0f, -halfZ), -Vector3.UnitZ, new Vector2(0.5f, 0.5f));
        var backRingStart = b.VertexCount;
        for (var i = 0; i < n; i++)
        {
            var p = ring[i].Point - (ring[i].Normal * bevel);
            var uv = new Vector2(1f - ((p.X + halfW) / width), (p.Y + halfH) / height);
            b.Add(new Vector3(p.X, p.Y, -halfZ), -Vector3.UnitZ, uv);
        }

        for (var i = 0; i < n; i++)
        {
            var next = (i + 1) % n;
            // Reversed winding so the back face is counter-clockwise when viewed from -Z.
            b.Triangle(backCenter, backRingStart + next, backRingStart + i);
        }

        var backCount = b.Indices.Count - backStart;

        // ---- Group 2: Beveled metallic rim ----
        var rimStart = b.Indices.Count;
        var profile = BuildBevelProfile(halfZ, bevel, bevelZ, bevelSegments);
        var layers = profile.Length;
        var rimBase = b.VertexCount;
        var totalPerimeter = ComputePerimeterLength(ring);
        var dist = 0f;

        for (var i = 0; i <= n; i++)
        {
            var sample = ring[i % n];
            if (i > 0)
            {
                dist += Vector2.Distance(ring[(i - 1) % n].Point, sample.Point);
            }

            var u = totalPerimeter > 1e-6f ? dist / totalPerimeter : 0f;
            for (var l = 0; l < layers; l++)
            {
                var (inset, z, radialN, zN) = profile[l];
                var xy = sample.Point - (sample.Normal * inset);
                var normal = Vector3.Normalize(new Vector3(sample.Normal.X * radialN, sample.Normal.Y * radialN, zN));
                var v = (float)l / Math.Max(1, layers - 1);
                b.Add(new Vector3(xy.X, xy.Y, z), normal, new Vector2(u, v));
            }
        }

        for (var i = 0; i < n; i++)
        {
            var col0 = rimBase + (i * layers);
            var col1 = rimBase + ((i + 1) * layers);
            for (var l = 0; l < layers - 1; l++)
            {
                // Layer 0 is front (+Z), last layer is back (-Z); counter-clockwise outward winding.
                var a = col0 + l;
                var c = col1 + l;
                var d = col1 + l + 1;
                var e = col0 + l + 1;
                b.Triangle(a, e, c);
                b.Triangle(c, e, d);
            }
        }

        var rimCount = b.Indices.Count - rimStart;

        AddGroup(frontStart, frontCount, 0);
        AddGroup(backStart, backCount, 1);
        AddGroup(rimStart, rimCount, 2);

        b.Apply(this);
        ComputeTangents();
    }

    private readonly record struct PerimeterVertex(Vector2 Point, Vector2 Normal);

    private static PerimeterVertex[] BuildPerimeter(float halfW, float halfH, float r, int segments)
    {
        var list = new List<PerimeterVertex>((segments + 1) * 4);
        var ix = halfW - r;
        var iy = halfH - r;

        // 4 corners in counter-clockwise order: top-right, top-left, bottom-left, bottom-right.
        ReadOnlySpan<(float Cx, float Cy, float StartAngle)> corners =
        [
            (ix, iy, 0f),
            (-ix, iy, MathF.PI * 0.5f),
            (-ix, -iy, MathF.PI),
            (ix, -iy, MathF.PI * 1.5f),
        ];

        for (var c = 0; c < 4; c++)
        {
            var (cx, cy, start) = corners[c];
            for (var s = 0; s <= segments; s++)
            {
                var angle = start + (MathF.PI * 0.5f * s / segments);
                var (sin, cos) = MathF.SinCos(angle);
                var n = new Vector2(cos, sin);
                var p = new Vector2(cx + (cos * r), cy + (sin * r));
                if (list.Count > 0 && Vector2.DistanceSquared(list[^1].Point, p) < 1e-10f)
                {
                    continue;
                }

                list.Add(new PerimeterVertex(p, n));
            }
        }

        if (list.Count > 1 && Vector2.DistanceSquared(list[0].Point, list[^1].Point) < 1e-10f)
        {
            list.RemoveAt(list.Count - 1);
        }

        return [.. list];
    }

    private static (float Inset, float Z, float RadialN, float ZN)[] BuildBevelProfile(float halfZ, float bevel, float bevelZ, int bevelSegments)
    {
        var layers = new List<(float Inset, float Z, float RadialN, float ZN)>((bevelSegments * 2) + 2);
        var flatHalfZ = MathF.Max(0f, halfZ - bevelZ);

        // Front bevel: from front lid edge (angle = PI/2 -> facing +Z) to outer wall (angle = 0 -> facing outward).
        for (var i = 0; i <= bevelSegments; i++)
        {
            var t = (float)i / bevelSegments;
            var angle = MathF.PI * 0.5f * (1f - t);
            var (sin, cos) = MathF.SinCos(angle);
            var inset = bevel * (1f - cos);
            var z = flatHalfZ + (bevelZ * sin);
            layers.Add((inset, z, cos, sin));
        }

        // Back bevel: from outer wall (angle = 0) to back lid edge (angle = -PI/2 -> facing -Z).
        for (var i = 0; i <= bevelSegments; i++)
        {
            var t = (float)i / bevelSegments;
            var angle = -MathF.PI * 0.5f * t;
            var (sin, cos) = MathF.SinCos(angle);
            var inset = bevel * (1f - cos);
            var z = -flatHalfZ + (bevelZ * sin);
            layers.Add((inset, z, cos, sin));
        }

        return [.. layers];
    }

    private static float ComputePerimeterLength(PerimeterVertex[] ring)
    {
        var total = 0f;
        for (var i = 0; i < ring.Length; i++)
        {
            total += Vector2.Distance(ring[i].Point, ring[(i + 1) % ring.Length].Point);
        }

        return total;
    }
}
