namespace StreamMark.Avalonia;

/// <summary>流式输出末尾文字的入场视觉效果。</summary>
public enum StreamRevealEffect
{
    /// <summary>无入场动画，文字到达即完整显示。</summary>
    None,

    /// <summary>纯透明度渐显（StreamMark 默认）。</summary>
    Fade,

    /// <summary>柔边渐色：前沿带彩色色相渐变并软化透明度，平滑过渡回正文色。</summary>
    SoftEdge,

    /// <summary>解码闪烁：末尾若干字符以淡色占位字形快速闪烁后锁定为真字。</summary>
    Decode,

    /// <summary>像素拖尾：新字符以淡色像素块出现、飘散少量像素粒子后再锐化为清晰字形。</summary>
    PixelTrail,

    /// <summary>柔和聚焦：新入场文字在原地从透明与轻度高斯模糊聚焦到清晰。</summary>
    BlurIn,

    /// <summary>微升浮现：在轻度模糊淡入的同时向上轻微位移落位。</summary>
    Rise,
}

/// <summary>
/// 流式末尾文字入场效果及其参数。默认值与交互式调参基线一致：
/// SoftEdge（18 chars / 85% / 140°）、Decode（7 chars / 55ms / 55%）、
/// PixelTrail（8 chars / 3px / 45% / 2 particles）、BlurIn（400ms / 1.5px）、Rise（500ms / 2px）。
/// </summary>
public sealed record StreamRevealOptions
{
    /// <summary>默认选项：纯透明度渐显（220ms）。</summary>
    public static StreamRevealOptions Default { get; } = new();

    /// <summary>无动画。</summary>
    public static StreamRevealOptions None { get; } = new() { Effect = StreamRevealEffect.None };

    /// <summary>入场视觉效果（默认 <see cref="StreamRevealEffect.Fade"/>）。</summary>
    public StreamRevealEffect Effect { get; init; } = StreamRevealEffect.Fade;

    /// <summary>
    /// 单批文字入场持续时间；为 null 时按 <see cref="Effect"/> 选用推荐默认值
    /// （Fade 220ms、SoftEdge 380ms、Decode 380ms、PixelTrail 420ms、BlurIn 420ms、Rise 500ms）。
    /// </summary>
    public TimeSpan? Duration { get; init; }

    /// <summary>SoftEdge 前沿渐变覆盖的字符宽度（默认 18）。</summary>
    public int SoftEdgeChars { get; init; } = 18;

    /// <summary>SoftEdge 色相染色强度，0–1（默认 0.85）。</summary>
    public double SoftEdgeTint { get; init; } = 0.85;

    /// <summary>SoftEdge 渐变跨越的色相角度，0–360（默认 140）。</summary>
    public double SoftEdgeHueSpan { get; init; } = 140;

    /// <summary>SoftEdge 起始色相角度，0–360（默认 248，靛紫→玫红→珊瑚粉过渡）。</summary>
    public double SoftEdgeBaseHue { get; init; } = 248;

    /// <summary>Decode 末尾参与闪烁解码的字符数（默认 7）。</summary>
    public int DecodeTailChars { get; init; } = 7;

    /// <summary>Decode 占位字符闪烁周期（默认 55ms）。</summary>
    public TimeSpan DecodeFlickerInterval { get; init; } = TimeSpan.FromMilliseconds(55);

    /// <summary>Decode 占位字符的淡色染色强度，0–1（默认 0.55）。</summary>
    public double DecodeStrength { get; init; } = 0.55;

    /// <summary>PixelTrail 尾部像素化区域覆盖的字符数（默认 8）。</summary>
    public int PixelTrailChars { get; init; } = 8;

    /// <summary>PixelTrail 像素块边长，单位逻辑像素（默认 3）。</summary>
    public double PixelSize { get; init; } = 3;

    /// <summary>PixelTrail 像素块与粒子着色深度，0–1（默认 0.45）。</summary>
    public double PixelTone { get; init; } = 0.45;

    /// <summary>PixelTrail 每个尾部字符飘散的粒子数（默认 2）。</summary>
    public int ParticlesPerChar { get; init; } = 2;

    /// <summary>BlurIn 与 Rise 的起始高斯模糊半径，单位逻辑像素（默认 2.0）。</summary>
    public double BlurRadius { get; init; } = 2.0;

    /// <summary>Rise 的起始纵向位移，单位逻辑像素（默认 6）。</summary>
    public double RiseDistance { get; init; } = 6;

    /// <summary>实际生效的动画持续时间。</summary>
    public TimeSpan EffectiveDuration => Effect switch
    {
        StreamRevealEffect.None => TimeSpan.Zero,
        _ when Duration is { } d => d < TimeSpan.Zero ? TimeSpan.Zero : d,
        StreamRevealEffect.SoftEdge => TimeSpan.FromMilliseconds(380),
        StreamRevealEffect.Decode => TimeSpan.FromMilliseconds(380),
        StreamRevealEffect.PixelTrail => TimeSpan.FromMilliseconds(420),
        StreamRevealEffect.BlurIn => TimeSpan.FromMilliseconds(420),
        StreamRevealEffect.Rise => TimeSpan.FromMilliseconds(500),
        _ => TimeSpan.FromMilliseconds(220),
    };
}
