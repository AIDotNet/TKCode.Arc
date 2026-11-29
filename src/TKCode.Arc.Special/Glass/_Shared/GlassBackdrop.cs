using Avalonia;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>
/// Controls how glass surfaces (<see cref="GlassCard"/>, <see cref="GlassMenu"/>, <see cref="GlassSegmented"/>,
/// <see cref="GlassTabBar"/>) blur what lies behind them.
/// </summary>
/// <remarks>
/// <para>By default (<see cref="GlassBackdropMode.Native"/>), glass uses the compositor's backdrop effect (Avalonia 12.2):
/// it blurs whatever is already drawn behind the glass, needs no <see cref="SourceProperty"/> and draws nothing twice.
/// See <see cref="GlassBackdropMode"/> for where it cannot work.</para>
/// <para>With <see cref="ModeProperty"/> set to <see cref="GlassBackdropMode.Brush"/>, set <c>arc:GlassBackdrop.Source</c>
/// once on a container and every glass surface inside it paints a blurred, tinted copy of that visual (a <c>VisualBrush</c>
/// aligned to the glass with a <c>BlurEffect</c>, clipped to its corners). The source must be a layer behind the glass, not
/// one of its ancestors: a page's background image, an illustration, a map or a list scrolled under a bar. The copy is drawn
/// again when the glass moves or resizes relative to the source and when the theme changes; set <see cref="IsLiveProperty"/>
/// when the source animates or changes on its own (a video, a live chart). Without a source in brush mode, or when the
/// ArcDesign <c>ReduceTransparency</c> token is on, glass is a tinted or an opaque surface instead.</para>
/// </remarks>
public sealed class GlassBackdrop
{
    /// <summary>
    /// The visual seen blurred through the glass surfaces inside this element in <see cref="GlassBackdropMode.Brush"/> mode
    /// (inherited). Null: in brush mode the glass is a tinted translucent surface without blur. Ignored in
    /// <see cref="GlassBackdropMode.Native"/> mode.
    /// </summary>
    public static readonly AttachedProperty<Visual?> SourceProperty =
        AvaloniaProperty.RegisterAttached<GlassBackdrop, Visual, Visual?>("Source", inherits: true);

    /// <summary>
    /// Whether the glass redraws its copy of <see cref="SourceProperty"/> every frame while it is on screen (inherited;
    /// false by default). Turn it on for a source that changes on its own; a still source only needs the copy drawn when
    /// the glass moves. In the <see cref="GlassBackdropMode.Native"/> mode nothing is redrawn by the glass (the compositor
    /// sees the change); there it selects the volatile backdrop cache unless <see cref="CacheProperty"/> is set.
    /// </summary>
    public static readonly AttachedProperty<bool> IsLiveProperty =
        AvaloniaProperty.RegisterAttached<GlassBackdrop, Visual, bool>("IsLive", inherits: true);

    /// <summary>
    /// How the glass surfaces inside this element blur what is behind them (inherited): <see cref="GlassBackdropMode.Native"/>
    /// (the default) lets the compositor blur what is drawn behind the glass, with or without a source;
    /// <see cref="GlassBackdropMode.Brush"/> paints a blurred copy of <see cref="SourceProperty"/>.
    /// </summary>
    public static readonly AttachedProperty<GlassBackdropMode> ModeProperty =
        AvaloniaProperty.RegisterAttached<GlassBackdrop, Visual, GlassBackdropMode>("Mode", GlassBackdropMode.Native, inherits: true);

    /// <summary>
    /// The backdrop cache of the native mode (inherited; null by default). <see cref="RetainedBackdropEffectCache"/> keeps a
    /// snapshot of what is behind the glass and refreshes only its changed parts, so the pointer sheen or a sliding lens do
    /// not read the backdrop again; <see cref="VolatileBackdropEffectCache"/> reads the backdrop again on every draw and
    /// keeps no texture. Null: volatile when <see cref="IsLiveProperty"/> is set, otherwise the compositor's choice
    /// (retained for a blur). Ignored by the brush mode.
    /// </summary>
    public static readonly AttachedProperty<BackdropEffectCache?> CacheProperty =
        AvaloniaProperty.RegisterAttached<GlassBackdrop, Visual, BackdropEffectCache?>("Cache", inherits: true);

    private GlassBackdrop()
    {
    }

    /// <summary>Reads <see cref="SourceProperty"/>.</summary>
    public static Visual? GetSource(Visual element) => element.GetValue(SourceProperty);

    /// <summary>Sets <see cref="SourceProperty"/>.</summary>
    public static void SetSource(Visual element, Visual? value) => element.SetValue(SourceProperty, value);

    /// <summary>Reads <see cref="IsLiveProperty"/>.</summary>
    public static bool GetIsLive(Visual element) => element.GetValue(IsLiveProperty);

    /// <summary>Sets <see cref="IsLiveProperty"/>.</summary>
    public static void SetIsLive(Visual element, bool value) => element.SetValue(IsLiveProperty, value);

    /// <summary>Reads <see cref="ModeProperty"/>.</summary>
    public static GlassBackdropMode GetMode(Visual element) => element.GetValue(ModeProperty);

    /// <summary>Sets <see cref="ModeProperty"/>.</summary>
    public static void SetMode(Visual element, GlassBackdropMode value) => element.SetValue(ModeProperty, value);

    /// <summary>Reads <see cref="CacheProperty"/>.</summary>
    public static BackdropEffectCache? GetCache(Visual element) => element.GetValue(CacheProperty);

    /// <summary>Sets <see cref="CacheProperty"/>.</summary>
    public static void SetCache(Visual element, BackdropEffectCache? value) => element.SetValue(CacheProperty, value);
}
