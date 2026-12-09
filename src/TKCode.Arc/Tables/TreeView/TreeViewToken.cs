using Avalonia;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>TreeView geometry and the accent-independent file-type tints.</summary>
[ControlDesignToken]
internal sealed class TreeViewToken : AbstractControlDesignToken
{
    /// <summary>A row is 36px plus the 2px gap above it; both collapse together.</summary>
    public double RowSlotHeight { get; set; }
    public double RowGap { get; set; }
    public double RowRadius { get; set; }
    public double IndentWidth { get; set; }
    public double RowInlinePadding { get; set; }
    public double ContentGap { get; set; }
    public Thickness TreePadding { get; set; }
    public CornerRadius TreeCornerRadius { get; set; }

    public Color TypeScriptTint { get; set; }
    public Color StylesheetTint { get; set; }
    public Color MarkdownTint { get; set; }
    public Color JsonTint { get; set; }

    // color-mix(in oklab, <hue> N%, var(--foreground))
    private static readonly Color s_typeScriptHue = Color.Parse("#3178C6");
    private static readonly Color s_stylesheetHue = Color.Parse("#8B6ACE");
    private static readonly Color s_markdownHue = Color.Parse("#38896B");
    private static readonly Color s_jsonHue = Color.Parse("#C48637");

    private static readonly Color s_typeScriptTintLight = Oklch.MixOklab(s_typeScriptHue, ArcPalette.Neutrals(false).Foreground, 0.22);
    private static readonly Color s_typeScriptTintDark = Oklch.MixOklab(s_typeScriptHue, ArcPalette.Neutrals(true).Foreground, 0.22);
    private static readonly Color s_stylesheetTintLight = Oklch.MixOklab(s_stylesheetHue, ArcPalette.Neutrals(false).Foreground, 0.27);
    private static readonly Color s_stylesheetTintDark = Oklch.MixOklab(s_stylesheetHue, ArcPalette.Neutrals(true).Foreground, 0.27);
    private static readonly Color s_markdownTintLight = Oklch.MixOklab(s_markdownHue, ArcPalette.Neutrals(false).Foreground, 0.26);
    private static readonly Color s_markdownTintDark = Oklch.MixOklab(s_markdownHue, ArcPalette.Neutrals(true).Foreground, 0.26);
    private static readonly Color s_jsonTintLight = Oklch.MixOklab(s_jsonHue, ArcPalette.Neutrals(false).Foreground, 0.22);
    private static readonly Color s_jsonTintDark = Oklch.MixOklab(s_jsonHue, ArcPalette.Neutrals(true).Foreground, 0.22);

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        RowSlotHeight = 38;
        RowGap = 2;
        RowRadius = 10;
        IndentWidth = 18;
        RowInlinePadding = 10;
        ContentGap = 8;
        TreePadding = new Thickness(8, 6, 8, 8);
        TreeCornerRadius = new CornerRadius(16);

        TypeScriptTint = isDarkMode ? s_typeScriptTintDark : s_typeScriptTintLight;
        StylesheetTint = isDarkMode ? s_stylesheetTintDark : s_stylesheetTintLight;
        MarkdownTint = isDarkMode ? s_markdownTintDark : s_markdownTintLight;
        JsonTint = isDarkMode ? s_jsonTintDark : s_jsonTintLight;
    }

    public override void ApplyCompact(bool isDarkMode)
    {
        base.ApplyCompact(isDarkMode);
        RowSlotHeight = 28;
        RowRadius = 8;
        IndentWidth = 16;
        RowInlinePadding = 8;
        ContentGap = 6;
        TreePadding = new Thickness(6, 4, 6, 6);
        TreeCornerRadius = new CornerRadius(12);
    }
}
