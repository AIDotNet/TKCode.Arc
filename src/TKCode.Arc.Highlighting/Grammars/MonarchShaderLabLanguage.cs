using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Standalone.Monarch;
using static TKCode.Arc.Editor.Standalone.Monarch.MonarchBuilder;

namespace TKCode.Arc;

/// <summary>
/// Unity ShaderLab: its commands and values as keywords, property types as types, property names (<c>_Color</c>) as
/// properties, attribute drawers as annotations, and the HLSL between CGPROGRAM / HLSLPROGRAM and ENDCG / ENDHLSL
/// highlighted as HLSL.
/// </summary>
internal static class MonarchShaderLabLanguage
{
    public const string Id = "shaderlab";

    public static BuiltInLanguage Definition { get; } = new(
        new LanguageExtensionPoint(Id)
        {
            Extensions = [".shader"],
            Aliases = ["ShaderLab", "shaderlab", "shader"],
        },
        static () => new LanguageConfiguration
        {
            Comments = new CommentRule { LineComment = "//", BlockComment = ("/*", "*/") },
            Brackets = [("{", "}"), ("[", "]"), ("(", ")")],
        },
        CreateMonarchLanguage);

    private static MonarchLanguage CreateMonarchLanguage() =>
        new()
        {
            DefaultToken = "",
            TokenPostfix = ".shaderlab",
            Attributes = new MonarchAttributes
            {
                ["keywords"] = Words(
                    "Shader Properties SubShader Pass Tags LOD Name UsePass GrabPass Fallback FallBack CustomEditor " +
                    "Dependency Category Cull ZWrite ZTest ZClip Blend BlendOp ColorMask Conservative Offset AlphaToMask " +
                    "Stencil Ref ReadMask WriteMask Comp CompFront CompBack PassFront PassBack Fail FailFront FailBack " +
                    "ZFail ZFailFront ZFailBack Lighting Material Diffuse Ambient Specular Emission Shininess " +
                    "SeparateSpecular SetTexture Combine ConstantColor Fog Mode Density BindChannels Bind AlphaTest " +
                    "ColorMaterial PackageRequirements On Off Back Front Always Never Less Greater LEqual GEqual Equal " +
                    "NotEqual Keep Zero Replace IncrSat DecrSat Invert IncrWrap DecrWrap One SrcColor SrcAlpha DstColor " +
                    "DstAlpha OneMinusSrcColor OneMinusSrcAlpha OneMinusDstColor OneMinusDstAlpha Add Sub RevSub Min Max " +
                    "Global True False ENDCG ENDHLSL ENDGLSL"),
                ["propertyTypes"] = Words("Color Vector Float Int Integer Range Any"),
            },
            Tokenizer = new MonarchStates
            {
                ["root"] =
                [
                    Include("@whitespace"),
                    R("(?:CGPROGRAM|CGINCLUDE|HLSLPROGRAM|HLSLINCLUDE)\\b", Token("keyword", next: "@hlsl", nextEmbedded: "hlsl")),
                    R("GLSLPROGRAM\\b", Token("keyword", next: "@glsl", nextEmbedded: "cpp")),
                    R("\"(?:[^\"\\\\]|\\\\.)*\"", "string"),
                    R("\\[(?:[A-Za-z_]\\w*)(?:\\([^)]*\\))?\\](?=\\s*_)", "annotation"),
                    R("_[A-Za-z]\\w*", "attribute.name"),
                    R("(?:2D|3D|2DArray|Cube|CubeArray)\\b", "type.identifier"),
                    R("[A-Za-z_]\\w*", Cases(
                        ("@propertyTypes", "type.identifier"),
                        ("@keywords", "keyword"),
                        ("@default", "identifier"))),
                    R("-?\\d+(?:\\.\\d+)?", "number"),
                    R("[{}()\\[\\]]", "delimiter.bracket"),
                    R("[=,]", "delimiter"),
                ],
                ["whitespace"] =
                [
                    R("\\s+", ""),
                    R("//.*$", "comment"),
                    R("/\\*", "comment", "@comment"),
                ],
                ["comment"] =
                [
                    R("[^*/]+", "comment"),
                    R("\\*/", "comment", "@pop"),
                    R("[*/]", "comment"),
                ],
                // The embedded program, up to its end word (the root colors that as a keyword).
                ["hlsl"] =
                [
                    R("(?:ENDCG|ENDHLSL)\\b", Token("@rematch", next: "@pop", nextEmbedded: "@pop")),
                ],
                ["glsl"] =
                [
                    R("ENDGLSL\\b", Token("@rematch", next: "@pop", nextEmbedded: "@pop")),
                ],
            },
        };
}
