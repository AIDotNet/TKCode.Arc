using Avalonia;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>
/// Geometry and accent-independent glass surface tokens for <see cref="GradientMesh"/>. Accent colors, corner radii,
/// shadows, focus rings, and typography come from <see cref="ArcDesign"/> tokens in the theme.
/// </summary>
[ControlDesignToken]
internal sealed class GradientMeshToken : AbstractControlDesignToken
{
    /// <summary>Minimum height of the mesh canvas in Editor mode, in px.</summary>
    public double CanvasMinHeight { get; set; }

    /// <summary>Container width below which the canvas becomes square and the inspector docks underneath, in px.</summary>
    public double CompactBreakpoint { get; set; }

    /// <summary>Pointer and touch hit area diameter of each draggable point handle, in px (44px accessible target).</summary>
    public double HandleHitSize { get; set; }

    /// <summary>Visual dot diameter of an unselected point handle, in px.</summary>
    public double HandleDiameter { get; set; }

    /// <summary>Visual dot diameter of a hovered or selected point handle, in px.</summary>
    public double HandleSelectedDiameter { get; set; }

    /// <summary>Inner crisp ring color framing every point handle so it stays legible over light and dark regions.</summary>
    public Color HandleRingColor { get; set; }

    /// <summary>Soft shadow color drawn behind point handles.</summary>
    public Color HandleShadowColor { get; set; }

    /// <summary>Primary stroke color of the selected point's reach ellipse drawn on the canvas.</summary>
    public Color ReachRingColor { get; set; }

    /// <summary>Secondary contrast outline of the reach ellipse for bright areas of the gradient.</summary>
    public Color ReachRingOuterColor { get; set; }

    /// <summary>Translucent pill fill behind the canvas hint.</summary>
    public Color HintBackground { get; set; }

    /// <summary>Subtle border color of the canvas hint pill.</summary>
    public Color HintBorder { get; set; }

    /// <summary>Text color inside the canvas hint pill.</summary>
    public Color HintForeground { get; set; }

    /// <summary>Padding inside the canvas hint pill.</summary>
    public Thickness HintPadding { get; set; }

    /// <summary>Backdrop blur radius of the floating frosted-glass inspector, in px.</summary>
    public double InspectorBlurRadius { get; set; }

    /// <summary>Translucent tint of the floating frosted-glass inspector.</summary>
    public Color InspectorTint { get; set; }

    /// <summary>Opaque fallback fill of the inspector when reduced transparency is enabled or docked.</summary>
    public Color InspectorSolidBackground { get; set; }

    /// <summary>Bright top-left specular rim of the glass inspector.</summary>
    public Color InspectorEdgeLight { get; set; }

    /// <summary>Subtle bottom-right edge shade separating the glass inspector from light gradients.</summary>
    public Color InspectorEdgeShade { get; set; }

    /// <summary>Soft top specular glaze fading down across the glass inspector.</summary>
    public Color InspectorGlaze { get; set; }

    /// <summary>Divider line separating groups inside the inspector bar.</summary>
    public Color InspectorDivider { get; set; }

    /// <summary>Internal padding of the floating glass inspector bar.</summary>
    public Thickness InspectorPadding { get; set; }

    /// <summary>Outer margin between the floating inspector and the canvas edge.</summary>
    public Thickness InspectorMargin { get; set; }

    /// <summary>Visual diameter of each palette swatch circle in the inspector, in px.</summary>
    public double SwatchDiameter { get; set; }

    /// <summary>Hit target diameter of each palette swatch button in the inspector, in px.</summary>
    public double SwatchHitSize { get; set; }

    /// <summary>Outset margin of keyboard focus rings inside the inspector.</summary>
    public Thickness FocusRingMargin { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        var n = ArcPalette.Neutrals(isDarkMode);

        CanvasMinHeight = 280;
        CompactBreakpoint = 640;
        HandleHitSize = 44;
        HandleDiameter = 22;
        HandleSelectedDiameter = 26;
        HandleRingColor = Color.FromArgb(245, 255, 255, 255);
        HandleShadowColor = Color.FromArgb(84, 0, 0, 0);
        ReachRingColor = Color.FromArgb(170, 255, 255, 255);
        ReachRingOuterColor = Color.FromArgb(52, 0, 0, 0);

        HintBackground = Oklch.WithAlpha(n.Surface, isDarkMode ? 0.78 : 0.78);
        HintBorder = Color.FromArgb(isDarkMode ? (byte)56 : (byte)205, 255, 255, 255);
        HintForeground = n.Foreground;
        HintPadding = new Thickness(12, 6);

        InspectorBlurRadius = 18;
        InspectorTint = Oklch.WithAlpha(n.Surface, isDarkMode ? 0.68 : 0.68);
        InspectorSolidBackground = n.SurfaceRaised;
        InspectorEdgeLight = Color.FromArgb(isDarkMode ? (byte)64 : (byte)224, 255, 255, 255);
        InspectorEdgeShade = Oklch.WithAlpha(isDarkMode ? n.Background : n.Foreground, isDarkMode ? 0.45 : 0.14);
        InspectorGlaze = Color.FromArgb(isDarkMode ? (byte)20 : (byte)96, 255, 255, 255);
        InspectorDivider = Oklch.WithAlpha(n.Foreground, isDarkMode ? 0.16 : 0.12);
        InspectorPadding = new Thickness(12, 8);
        InspectorMargin = new Thickness(14);

        SwatchDiameter = 20;
        SwatchHitSize = 26;
        FocusRingMargin = new Thickness(-3);
    }

    public override void ApplyCompact(bool isDarkMode)
    {
        base.ApplyCompact(isDarkMode);
        CanvasMinHeight = 220;
        InspectorPadding = new Thickness(10, 7);
        InspectorMargin = new Thickness(10);
        HintPadding = new Thickness(10, 5);
    }
}
