using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using TKCode.Arc.Motion;

namespace TKCode.Arc.Tests.Special.Galleries;

/// <summary>
/// Tests for <see cref="GradientMesh"/>: seamless 20s orbit math, smoothstep pixel renderer, CSS export, pure-managed
/// PNG encoding, default configuration, Editor &amp; Background modes, draggable point handles, keyboard navigation,
/// floating glass inspector, responsive docking, reduced motion, and accessibility peers.
/// </summary>
public class GradientMeshTests
{
    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static Window ShowSized(GradientMesh mesh, double width = 800, double height = 520, ArcMotionLevel level = ArcMotionLevel.Off)
    {
        var window = new Window { Content = mesh, Width = width, Height = height };
        ArcMotion.SetLevel(window, level);
        window.Show();
        Settle();
        return window;
    }

    // --- math, pixel renderer & export ----------------------------------------------------------------------------------

    [Fact]
    public void Lissajous_orbits_loop_seamlessly_across_the_20_second_cycle()
    {
        for (var i = 0; i < GradientMeshMath.Orbits.Length; i++)
        {
            GradientMeshMath.EvaluateOrbit(i, 0.0, 1.0, out var x0, out var y0, out var s0);
            GradientMeshMath.EvaluateOrbit(i, 1.0, 1.0, out var x1, out var y1, out var s1);
            x1.ShouldBe(x0, 1e-12);
            y1.ShouldBe(y0, 1e-12);
            s1.ShouldBe(s0, 1e-12);

            GradientMeshMath.EvaluateOrbit(i, 0.25, 1.0, out var xm, out var ym, out _);
            var moved = Math.Abs(xm - x0) + Math.Abs(ym - y0);
            moved.ShouldBeGreaterThan(0.01);
        }
    }

    [Fact]
    public void Pixel_renderer_blends_smoothstep_lobes_over_base_and_applies_deterministic_grain()
    {
        const int w = 64;
        const int h = 64;
        var baseColor = Color.FromRgb(20, 30, 40);
        var lobeColor = Color.FromRgb(240, 80, 40);
        var pixels = new int[w * h];
        var points = new[] { GradientMeshRenderPoint.Create(0.5, 0.5, 0.3, 1.0, lobeColor) };

        GradientMeshMath.RenderMeshBgra32(pixels, w, h, baseColor, points, grain: 0f);

        // Far corner lies outside the 0.3 spread radius and stays equal to the base color.
        var corner = pixels[0];
        ((corner >> 24) & 0xFF).ShouldBe(255);
        ((corner >> 16) & 0xFF).ShouldBe(baseColor.R);
        ((corner >> 8) & 0xFF).ShouldBe(baseColor.G);
        (corner & 0xFF).ShouldBe(baseColor.B);

        // Center pixel sits at the lobe center and matches the lobe color closely.
        var center = pixels[(h / 2) * w + (w / 2)];
        ((center >> 16) & 0xFF).ShouldBeInRange(lobeColor.R - 3, lobeColor.R + 3);
        ((center >> 8) & 0xFF).ShouldBeInRange(lobeColor.G - 3, lobeColor.G + 3);
        (center & 0xFF).ShouldBeInRange(lobeColor.B - 3, lobeColor.B + 3);

        // Deterministic film grain perturbs pixels identically across repeated renders.
        var grainedA = new int[w * h];
        var grainedB = new int[w * h];
        GradientMeshMath.RenderMeshBgra32(grainedA, w, h, baseColor, points, grain: 0.6f);
        GradientMeshMath.RenderMeshBgra32(grainedB, w, h, baseColor, points, grain: 0.6f);
        grainedA.ShouldBe(grainedB);
        grainedA.ShouldNotBe(pixels);
    }

    [Fact]
    public void Css_export_matches_mesh_layers_drift_duration_and_grain()
    {
        var mesh = new GradientMesh
        {
            BaseColor = Color.Parse("#F8EFE4"),
            Grain = 0.3,
            IsAnimated = true,
            Speed = 2.0
        };

        var animatedCss = mesh.ExportCss();
        animatedCss.ShouldContain("background-color: #F8EFE4;");
        animatedCss.ShouldContain("radial-gradient(ellipse ");
        animatedCss.ShouldContain("@property --gm-x-0");
        animatedCss.ShouldContain("@keyframes gradient-mesh-drift");
        animatedCss.ShouldContain("animation: gradient-mesh-drift 10s linear infinite;");
        animatedCss.ShouldContain("@media (prefers-reduced-motion: reduce)");
        animatedCss.ShouldContain("feTurbulence");
        animatedCss.ShouldContain("mix-blend-mode: overlay;");

        // Topmost point (Rose #F472B6, last in list) must appear before bottommost point (Ink #1B2150) in CSS background-image.
        var rosePos = animatedCss.IndexOf("#F472B6", StringComparison.OrdinalIgnoreCase);
        var inkPos = animatedCss.IndexOf("#1B2150", StringComparison.OrdinalIgnoreCase);
        rosePos.ShouldBeGreaterThan(0);
        inkPos.ShouldBeGreaterThan(rosePos);

        mesh.IsAnimated = false;
        mesh.Grain = 0.0;
        var staticCss = mesh.ExportCss();
        staticCss.ShouldContain("background-color: #F8EFE4;");
        staticCss.ShouldContain("radial-gradient(ellipse ");
        staticCss.ShouldNotContain("@keyframes");
        staticCss.ShouldNotContain("@property");
        staticCss.ShouldNotContain("feTurbulence");
    }

    [Fact]
    public void Png_export_produces_valid_decodable_png_with_exact_signature_ihdr_idat_and_iend()
    {
        var mesh = new GradientMesh
        {
            BaseColor = Color.FromRgb(16, 24, 48),
            Grain = 0.0,
            Points =
            [
                new GradientMeshPoint(Color.FromRgb(255, 95, 58), 0.5, 0.5, 0.3, "Vermillion"),
                new GradientMeshPoint(Color.FromRgb(91, 108, 255), 0.1, 0.1, 0.2, "Iris")
            ]
        };

        const int width = 80;
        const int height = 48;
        var png = mesh.ExportPngBytes(width, height);

        // 1. Exact 8-byte PNG signature.
        png.Length.ShouldBeGreaterThan(64);
        png[0..8].ShouldBe(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });

        // 2. Parse chunks and verify every CRC32, IHDR, IDAT, and IEND.
        var offset = 8;
        int? ihdrW = null;
        int? ihdrH = null;
        byte ihdrBitDepth = 0;
        byte ihdrColorType = 0;
        using var idatCompressed = new MemoryStream();
        var sawIend = false;
        uint iendCrc = 0;

        while (offset < png.Length)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(offset, 4));
            var type = Encoding.ASCII.GetString(png, offset + 4, 4);
            var payload = png.AsSpan(offset + 8, length);
            var storedCrc = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(offset + 8 + length, 4));
            var computedCrc = GradientMeshExporter.ComputeCrc32(png.AsSpan(offset + 4, 4 + length));
            storedCrc.ShouldBe(computedCrc);

            if (type == "IHDR")
            {
                length.ShouldBe(13);
                ihdrW = (int)BinaryPrimitives.ReadUInt32BigEndian(payload[0..4]);
                ihdrH = (int)BinaryPrimitives.ReadUInt32BigEndian(payload[4..8]);
                ihdrBitDepth = payload[8];
                ihdrColorType = payload[9];
            }
            else if (type == "IDAT")
            {
                idatCompressed.Write(payload);
            }
            else if (type == "IEND")
            {
                length.ShouldBe(0);
                sawIend = true;
                iendCrc = storedCrc;
            }

            offset += 12 + length;
        }

        offset.ShouldBe(png.Length);
        ihdrW.ShouldBe(width);
        ihdrH.ShouldBe(height);
        ihdrBitDepth.ShouldBe((byte)8);
        ihdrColorType.ShouldBe((byte)2);
        sawIend.ShouldBeTrue();
        iendCrc.ShouldBe(0xAE426082u);

        // 3. Decompress zlib IDAT payload, undo Sub filter, and verify decoded RGB pixels.
        idatCompressed.Position = 0;
        using var zlib = new ZLibStream(idatCompressed, CompressionMode.Decompress);
        using var rawStream = new MemoryStream();
        zlib.CopyTo(rawStream);
        var raw = rawStream.ToArray();
        var stride = 1 + width * 3;
        raw.Length.ShouldBe(height * stride);

        // Reconstruct center row and bottom-right corner row.
        byte[] ReconstructRow(int row)
        {
            var rowStart = row * stride;
            raw[rowStart].ShouldBe((byte)1); // Sub filter
            var rgb = new byte[width * 3];
            rgb[0] = raw[rowStart + 1];
            rgb[1] = raw[rowStart + 2];
            rgb[2] = raw[rowStart + 3];
            for (var i = 3; i < rgb.Length; i++)
            {
                rgb[i] = unchecked((byte)(raw[rowStart + 1 + i] + rgb[i - 3]));
            }
            return rgb;
        }

        // Bottom-right corner is outside both point spreads -> matches base RGB(16, 24, 48).
        var bottomRow = ReconstructRow(height - 1);
        var lastPx = (width - 1) * 3;
        bottomRow[lastPx].ShouldBe((byte)16);
        bottomRow[lastPx + 1].ShouldBe((byte)24);
        bottomRow[lastPx + 2].ShouldBe((byte)48);

        // Center pixel sits at the Vermillion lobe (255, 95, 58).
        var midRow = ReconstructRow(height / 2);
        var midPx = (width / 2) * 3;
        midRow[midPx].ShouldBeInRange((byte)250, (byte)255);
        midRow[midPx + 1].ShouldBeInRange((byte)90, (byte)100);
        midRow[midPx + 2].ShouldBeInRange((byte)53, (byte)63);
    }

    [Fact]
    public void Default_png_export_produces_2400_by_1600_png_header()
    {
        var mesh = new GradientMesh();
        var png = mesh.ExportPngBytes();
        png[0..8].ShouldBe(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        var width = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16, 4));
        var height = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(20, 4));
        width.ShouldBe(2400);
        height.ShouldBe(1600);
    }

    [Fact]
    public void Hex_parser_accepts_short_and_full_hex_and_rejects_invalid_strings()
    {
        GradientMeshDefaults.TryParseHex("#FF5F3A", out var full).ShouldBeTrue();
        full.ShouldBe(Color.FromRgb(0xFF, 0x5F, 0x3A));

        GradientMeshDefaults.TryParseHex("f0a", out var shortHex).ShouldBeTrue();
        shortHex.ShouldBe(Color.FromRgb(0xFF, 0x00, 0xAA));

        GradientMeshDefaults.TryParseHex("not-a-color", out _).ShouldBeFalse();
        GradientMeshDefaults.TryParseHex("#12345", out _).ShouldBeFalse();
    }

    // --- control, interaction, inspector & accessibility ---------------------------------------------------------------

    [AvaloniaFact]
    public void Default_editor_mounts_five_curated_points_nine_swatches_and_visible_hint()
    {
        var mesh = new GradientMesh();
        var window = ShowSized(mesh, width: 820, height: 520);
        try
        {
            mesh.Mode.ShouldBe(GradientMeshMode.Editor);
            mesh.BaseColor.ShouldBe(Color.Parse("#F8EFE4"));
            mesh.Grain.ShouldBe(0.3, 1e-6);
            mesh.IsAnimated.ShouldBeTrue();
            mesh.Speed.ShouldBe(1.0, 1e-6);
            mesh.IsPaused.ShouldBeFalse();
            mesh.MaxPoints.ShouldBe(8);

            mesh.Points.ShouldNotBeNull();
            mesh.Points!.Count.ShouldBe(5);
            mesh.Points[0].Color.ShouldBe(Color.Parse("#1B2150"));
            mesh.Points[1].Color.ShouldBe(Color.Parse("#5B6CFF"));
            mesh.Points[2].Color.ShouldBe(Color.Parse("#FF5F3A"));
            mesh.Points[3].Color.ShouldBe(Color.Parse("#FFB259"));
            mesh.Points[4].Color.ShouldBe(Color.Parse("#F472B6"));

            mesh.Palette.ShouldNotBeNull();
            mesh.Palette!.Count.ShouldBe(9);
            mesh.Palette[0].Name.ShouldBe("Vermillion");
            mesh.Palette[8].Name.ShouldBe("Cream");

            mesh.HandlesLayer.ShouldNotBeNull();
            mesh.HandlesLayer!.Handles.Count.ShouldBe(5);
            mesh.Inspector.ShouldNotBeNull();
            mesh.Inspector!.SwatchBar!.Buttons.Count.ShouldBe(9);
            mesh.HasEdited.ShouldBeFalse();

            var hint = TestHelpers.Descendant<Border>(mesh, GradientMesh.HintPart);
            hint.IsVisible.ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void AddPoint_and_RemovePoint_enforce_bounds_hide_hint_and_raise_Changed()
    {
        var mesh = new GradientMesh { MaxPoints = 6 };
        var changes = new List<GradientMeshValue>();
        mesh.Changed += (_, e) => changes.Add(e.Value);

        var window = ShowSized(mesh);
        try
        {
            var added = mesh.AddPoint(0.45, 0.35, Color.Parse("#14B8A6"), 0.55, "Teal");
            added.ShouldNotBeNull();
            mesh.Points!.Count.ShouldBe(6);
            mesh.HasEdited.ShouldBeTrue();
            mesh.Classes.Contains(GradientMesh.HintHiddenPseudoClass).ShouldBeTrue();
            changes.Count.ShouldBe(1);
            changes[^1].Points.Count.ShouldBe(6);

            // At MaxPoints (6), adding another point returns null without firing Changed.
            mesh.AddPoint(0.2, 0.2).ShouldBeNull();
            mesh.Points!.Count.ShouldBe(6);
            changes.Count.ShouldBe(1);

            // Remove down to minimum of 2 points.
            while (mesh.Points!.Count > 2)
            {
                mesh.RemovePoint(mesh.Points.Count - 1).ShouldBeTrue();
            }
            mesh.Points.Count.ShouldBe(2);
            mesh.RemovePoint(0).ShouldBeFalse();
            mesh.Points.Count.ShouldBe(2);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Randomize_creates_new_valid_design_and_raises_Changed()
    {
        var mesh = new GradientMesh { MaxPoints = 7 };
        GradientMeshValue? lastValue = null;
        mesh.Changed += (_, e) => lastValue = e.Value;

        var window = ShowSized(mesh);
        try
        {
            mesh.Randomize();
            lastValue.ShouldNotBeNull();
            lastValue!.Points.Count.ShouldBeInRange(2, 7);
            mesh.Points!.Count.ShouldBe(lastValue.Points.Count);
            mesh.HasEdited.ShouldBeTrue();
            mesh.LiveRegion!.Message.ShouldContain("Randomized mesh");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Keyboard_on_handle_nudges_resizes_deletes_and_escapes_to_base()
    {
        var mesh = new GradientMesh();
        var window = ShowSized(mesh);
        try
        {
            var handle = mesh.HandlesLayer!.Handles[2];
            handle.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            mesh.SelectedPointIndex.ShouldBe(2);

            var startX = mesh.Points![2].X;
            var startY = mesh.Points[2].Y;
            var startSpread = mesh.Points[2].Spread;

            // Plain arrow moves 1%.
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            mesh.Points[2].X.ShouldBe(startX + 0.01, 1e-6);

            // Shift+Arrow moves 10%.
            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.Shift);
            mesh.Points[2].Y.ShouldBe(startY + 0.10, 1e-6);

            // Alt+Arrow moves 0.25%.
            window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
            mesh.Points[2].X.ShouldBe(startX + 0.01 - 0.0025, 1e-6);

            // Plus and minus resize spread.
            window.KeyPress(Key.OemPlus, RawInputModifiers.None, PhysicalKey.Equal, "+");
            mesh.Points[2].Spread.ShouldBe(startSpread + 0.05, 1e-6);

            window.KeyPress(Key.OemMinus, RawInputModifiers.None, PhysicalKey.Minus, "-");
            mesh.Points[2].Spread.ShouldBe(startSpread, 1e-6);

            // Delete removes point and focuses neighbor handle.
            var countBefore = mesh.Points.Count;
            window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
            mesh.Points.Count.ShouldBe(countBefore - 1);
            mesh.HandlesLayer.Handles[mesh.SelectedPointIndex].IsFocused.ShouldBeTrue();

            // Escape selects Base (-1).
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            mesh.SelectedPointIndex.ShouldBe(-1);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Pointer_wheel_and_drag_on_handle_update_spread_and_position()
    {
        var mesh = new GradientMesh();
        var changes = new List<GradientMeshValue>();
        mesh.Changed += (_, e) => changes.Add(e.Value);

        var window = ShowSized(mesh, width: 800, height: 500);
        try
        {
            var handle = mesh.HandlesLayer!.Handles[2];
            var initialSpread = mesh.Points![2].Spread;
            var initialX = mesh.Points[2].X;

            var handleCenter = handle.TranslatePoint(new Point(handle.Bounds.Width * 0.5, handle.Bounds.Height * 0.5), window)!.Value;
            window.MouseWheel(handleCenter, new Vector(0, 1));
            Dispatcher.UIThread.RunJobs();
            mesh.Points[2].Spread.ShouldBeGreaterThan(initialSpread);

            var changesAfterWheel = changes.Count;
            var dragTarget = new Point(handleCenter.X + 80, handleCenter.Y + 40);
            window.MouseDown(handleCenter, MouseButton.Left);
            window.MouseMove(dragTarget, RawInputModifiers.LeftMouseButton);
            window.MouseUp(dragTarget, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            mesh.Points[2].X.ShouldBeGreaterThan(initialX);
            changes.Count.ShouldBe(changesAfterWheel + 1);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Swatch_radiogroup_supports_roving_arrow_home_and_end_focus_for_point_and_base()
    {
        var mesh = new GradientMesh();
        var window = ShowSized(mesh, width: 820, height: 520);
        try
        {
            var swatches = mesh.Inspector!.SwatchBar!.Buttons;
            swatches.Count.ShouldBe(9);
            swatches.Count(b => b.IsTabStop).ShouldBe(1);

            // Recolor selected point 0 (initially Ink, index 7) with Home (Vermillion, index 0) then ArrowRight (Apricot, index 1).
            mesh.SelectedPointIndex = 0;
            Dispatcher.UIThread.RunJobs();
            AutomationProperties.GetName(mesh.Inspector.SwatchBar).ShouldBe("Point 1 color");

            swatches[7].Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Home, RawInputModifiers.None);
            mesh.Points![0].Color.ShouldBe(GradientMesh.DefaultPalette[0].Color);
            swatches[0].IsFocused.ShouldBeTrue();
            swatches[0].IsTabStop.ShouldBeTrue();
            swatches.Count(b => b.IsTabStop).ShouldBe(1);

            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            mesh.Points[0].Color.ShouldBe(GradientMesh.DefaultPalette[1].Color);
            swatches[1].IsFocused.ShouldBeTrue();

            // Select Base (-1) and press End to pick Cream.
            mesh.SelectedPointIndex = -1;
            Dispatcher.UIThread.RunJobs();
            AutomationProperties.GetName(mesh.Inspector.SwatchBar).ShouldBe("Base color");
            swatches[0].Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Home, RawInputModifiers.None);
            mesh.BaseColor.ShouldBe(GradientMesh.DefaultPalette[0].Color);
            window.KeyPressQwerty(PhysicalKey.End, RawInputModifiers.None);
            mesh.BaseColor.ShouldBe(GradientMesh.DefaultPalette[8].Color);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Background_mode_hides_chrome_ignores_pointer_and_hides_from_assistive_tech()
    {
        var mesh = new GradientMesh { Mode = GradientMeshMode.Background };
        var window = ShowSized(mesh, width: 600, height: 320);
        try
        {
            mesh.Classes.Contains(GradientMesh.BackgroundPseudoClass).ShouldBeTrue();
            mesh.IsHitTestVisible.ShouldBeFalse();
            mesh.BorderThickness.ShouldBe(new Thickness(0));
            mesh.CornerRadius.ShouldBe(new CornerRadius(0));
            mesh.HandlesLayer!.Handles.Count.ShouldBe(0);
            mesh.Inspector.ShouldBeNull();

            var rootPeer = ControlAutomationPeer.CreatePeerForElement(mesh);
            rootPeer.IsControlElement().ShouldBeFalse();
            rootPeer.IsContentElement().ShouldBeFalse();

            var canvasPeer = ControlAutomationPeer.CreatePeerForElement(mesh.Canvas!);
            canvasPeer.IsControlElement().ShouldBeFalse();

            // Live property updates work cleanly in Background mode.
            mesh.BaseColor = Color.Parse("#0B1026");
            mesh.Grain = 0.15;
            mesh.Points =
            [
                new GradientMeshPoint(Color.Parse("#14B8A6"), 0.2, 0.3, 0.7),
                new GradientMeshPoint(Color.Parse("#8B5CF6"), 0.8, 0.7, 0.7)
            ];
            Dispatcher.UIThread.RunJobs();
            mesh.Points!.Count.ShouldBe(2);
            mesh.Inspector.ShouldBeNull();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Narrow_width_enters_compact_mode_and_docks_inspector_under_canvas()
    {
        var mesh = new GradientMesh();
        var window = ShowSized(mesh, width: 820, height: 520);
        try
        {
            mesh.IsCompact.ShouldBeFalse();
            var floatingHost = TestHelpers.Descendant<Panel>(mesh, GradientMesh.FloatingInspectorHostPart);
            var dockedHost = TestHelpers.Descendant<Panel>(mesh, GradientMesh.DockedInspectorHostPart);
            floatingHost.Children.Contains(mesh.Inspector!).ShouldBeTrue();
            dockedHost.IsVisible.ShouldBeFalse();

            window.Width = 480;
            Settle();

            mesh.IsCompact.ShouldBeTrue();
            mesh.Classes.Contains(GradientMesh.CompactPseudoClass).ShouldBeTrue();
            dockedHost.Children.Contains(mesh.Inspector!).ShouldBeTrue();
            dockedHost.IsVisible.ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Reduced_motion_disables_drift_switch_and_stops_loop()
    {
        var mesh = new GradientMesh { IsAnimated = true };
        var window = ShowSized(mesh, width: 800, height: 520, level: ArcMotionLevel.Reduced);
        try
        {
            mesh.Classes.Contains(GradientMesh.ReducedMotionPseudoClass).ShouldBeTrue();
            mesh.Inspector!.AnimateSwitch!.IsEnabled.ShouldBeFalse();
            mesh.Inspector.AnimateSwitch.IsChecked.ShouldBe(false);
            mesh.Canvas!.Loop.IsRunning.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task CopyCssAsync_and_SavePngAsync_raise_Exported_and_confirm_in_place()
    {
        var mesh = new GradientMesh();
        var exports = new List<GradientMeshExportedEventArgs>();
        mesh.Exported += (_, e) =>
        {
            exports.Add(e);
            e.Handled = true;
        };

        var window = ShowSized(mesh);
        try
        {
            var cssOk = await mesh.CopyCssAsync();
            cssOk.ShouldBeTrue();
            exports.Count.ShouldBe(1);
            exports[0].Format.ShouldBe(GradientMeshExportFormat.Css);
            exports[0].Css.ShouldNotBeNull();
            exports[0].Css!.ShouldContain("background-color: #F8EFE4;");
            mesh.Inspector!.CopyCssLabel!.Text.ShouldBe("Copied");

            var pngOk = await mesh.SavePngAsync(64, 40);
            pngOk.ShouldBeTrue();
            exports.Count.ShouldBe(2);
            exports[1].Format.ShouldBe(GradientMeshExportFormat.Png);
            exports[1].PngBytes.ShouldNotBeNull();
            exports[1].PngBytes![0..8].ShouldBe(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
            mesh.Inspector.SavePngLabel!.Text.ShouldBe("Saved");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Accessibility_peers_expose_group_image_toggle_handles_and_radio_swatches()
    {
        var mesh = new GradientMesh { Label = "Hero mesh" };
        var window = ShowSized(mesh);
        try
        {
            AutomationProperties.GetName(mesh).ShouldBe("Hero mesh");
            var rootPeer = ControlAutomationPeer.CreatePeerForElement(mesh);
            rootPeer.GetAutomationControlType().ShouldBe(AutomationControlType.Group);

            var canvasPeer = ControlAutomationPeer.CreatePeerForElement(mesh.Canvas!);
            canvasPeer.GetAutomationControlType().ShouldBe(AutomationControlType.Image);
            var description = AutomationProperties.GetName(mesh.Canvas!).ShouldNotBeNull();
            description.ShouldContain("Ink");
            description.ShouldContain("Cream");
            description.ShouldContain("30%");

            var handlePeer = ControlAutomationPeer.CreatePeerForElement(mesh.HandlesLayer!.Handles[0]);
            handlePeer.GetAutomationControlType().ShouldBe(AutomationControlType.Button);
            var toggle = handlePeer.GetProvider<IToggleProvider>().ShouldNotBeNull();
            toggle.ToggleState.ShouldBe(ToggleState.On);

            var swatchPeer = ControlAutomationPeer.CreatePeerForElement(mesh.Inspector!.SwatchBar!.Buttons[0]);
            swatchPeer.GetAutomationControlType().ShouldBe(AutomationControlType.RadioButton);
            swatchPeer.GetProvider<ISelectionItemProvider>().ShouldNotBeNull();
        }
        finally
        {
            window.Close();
        }
    }
}
