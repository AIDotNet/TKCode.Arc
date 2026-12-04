using System.Numerics;

namespace TKCode.Arc.Graphics3D.Tests;

public class RoundedCardGeometryTests
{
    [Fact]
    public void Rounded_Card_Has_Three_Material_Groups_Tangents_And_Mirrored_Back_Uvs()
    {
        using var geometry = new RoundedCardGeometry(width: 3.4f, height: 2.14f, thickness: 0.05f, cornerRadius: 0.16f);

        geometry.Groups.Count.ShouldBe(3);
        geometry.Groups[0].MaterialIndex.ShouldBe(0);
        geometry.Groups[1].MaterialIndex.ShouldBe(1);
        geometry.Groups[2].MaterialIndex.ShouldBe(2);
        geometry.HasAttribute(BufferGeometry.Tangent).ShouldBeTrue();

        var box = geometry.BoundingBox;
        box.Size.X.ShouldBe(3.4f, 0.01f);
        box.Size.Y.ShouldBe(2.14f, 0.01f);
        box.Size.Z.ShouldBe(0.05f, 0.005f);

        // Group 0 (Front) vertices at +X should map near U=1; Group 1 (Back) vertices at +X should map near U=0 so flipping reads left-to-right.
        var pos = geometry.GetAttribute(BufferGeometry.Position)!;
        var uv = geometry.GetAttribute(BufferGeometry.Uv)!;
        var checkedFront = false;
        var checkedBack = false;
        var frontGroup = geometry.Groups[0];
        for (var k = frontGroup.Start; k < frontGroup.Start + frontGroup.Count; k++)
        {
            var idx = geometry.GetIndex(k);
            if (pos.GetVector3(idx).X > 1.0f)
            {
                uv.GetVector2(idx).X.ShouldBeGreaterThan(0.75f);
                checkedFront = true;
            }
        }

        var backGroup = geometry.Groups[1];
        for (var k = backGroup.Start; k < backGroup.Start + backGroup.Count; k++)
        {
            var idx = geometry.GetIndex(k);
            if (pos.GetVector3(idx).X > 1.0f)
            {
                uv.GetVector2(idx).X.ShouldBeLessThan(0.25f);
                checkedBack = true;
            }
        }

        checkedFront.ShouldBeTrue();
        checkedBack.ShouldBeTrue();
    }

    [Fact]
    public void Studio_Environment_Produces_Six_Srgb_Faces_With_Overhead_Key_Light()
    {
        using var env = StudioEnvironment.Create(32);

        env.Faces.Length.ShouldBe(6);
        env.ColorSpace.ShouldBe(TextureColorSpace.Srgb);
        env.Width.ShouldBe(32);
        env.Height.ShouldBe(32);

        // Face 2 is +Y (ceiling softbox) and should be noticeably brighter than face 3 (-Y, studio floor).
        var ceiling = AverageLuma(env.Faces[2]);
        var floor = AverageLuma(env.Faces[3]);
        ceiling.ShouldBeGreaterThan(floor * 2.5f);
    }

    [Fact]
    public void Rounded_Card_Renders_With_Studio_Environment_And_Physical_Material()
    {
        using var gl = GlTestContext.CreateOrSkip();
        using var renderer = new Renderer(gl.Device) { ToneMapping = ToneMapping.AcesFilmic, Exposure = 1.1f };
        using var env = StudioEnvironment.Create(48);
        using var geometry = new RoundedCardGeometry(3.4f, 2.14f, 0.05f, 0.16f);
        using var front = new PhysicalMaterial
        {
            Color = ColorF.FromHex(0x282420),
            Metalness = 0.78f,
            Roughness = 0.28f,
            Clearcoat = 0.45f,
            Anisotropy = 0.5f,
            Iridescence = 0.35f,
            EnvMapIntensity = 1.6f,
        };
        using var back = new PhysicalMaterial
        {
            Color = ColorF.FromHex(0x1f2228),
            Metalness = 0.72f,
            Roughness = 0.32f,
            EnvMapIntensity = 1.4f,
        };
        using var rim = new PhysicalMaterial
        {
            Color = ColorF.FromHex(0xd4a964),
            Metalness = 0.94f,
            Roughness = 0.18f,
            EnvMapIntensity = 1.8f,
        };

        var scene = new Scene { Background = ColorF.FromHex(0x090a0e), Environment = env, EnvironmentIntensity = 1.6f };
        var card = new Mesh(geometry, front) { Materials = [front, back, rim] };
        card.RotateY(0.28f);
        card.RotateX(-0.12f);
        scene.Add(card, new DirectionalLight(ColorF.FromHex(0xfff1dc), 2.4f) { Position = new Vector3(2.5f, 3.8f, 4.5f) });

        var camera = new PerspectiveCamera(40f, 16f / 9f, 0.1f, 50f) { Position = new Vector3(0f, 0f, 5.2f) };
        camera.LookAt(Vector3.Zero);

        var image = RenderHarness.Render(renderer, scene, camera, 640, 360, "rounded-card-studio");

        gl.Device.DrainErrors().ShouldBeEmpty();
        var center = RenderHarness.Pixel(image, 320, 180);
        (center.R + center.G + center.B).ShouldBeGreaterThan(25);
    }

    private static float AverageLuma(TextureImage face)
    {
        var bytes = face.AsBytes();
        double sum = 0;
        var count = face.Width * face.Height;
        for (var i = 0; i < count; i++)
        {
            var o = i * 4;
            sum += (0.299 * bytes[o]) + (0.587 * bytes[o + 1]) + (0.114 * bytes[o + 2]);
        }

        return (float)(sum / count);
    }
}
