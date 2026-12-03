using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Languages.BuiltIn;
using TKCode.Arc.Editor.Standalone.Monarch;
using static TKCode.Arc.Editor.Standalone.Monarch.MonarchBuilder;

namespace TKCode.Arc;

internal static partial class MonarchGrammarPatches
{
    /// <summary>Groovy (and Gradle, Jenkinsfile, Nextflow): Monaco's Java grammar with Groovy's keywords and strings.</summary>
    public static BuiltInLanguage Groovy { get; } = Derive(
        JavaLanguage.Definition,
        new LanguageExtensionPoint("groovy")
        {
            Extensions = [".groovy", ".gvy", ".gy", ".gsh", ".gradle", ".nf"],
            Filenames = ["Jenkinsfile"],
            Aliases = ["Groovy", "groovy", "gradle", "jenkinsfile", "nextflow"],
        },
        GroovyGrammar);

    /// <summary>HLSL: Monaco's C++ grammar with HLSL's keywords, vector and matrix types, resource types and semantics.</summary>
    public static BuiltInLanguage Hlsl { get; } = Derive(
        CppLanguage.Definition,
        new LanguageExtensionPoint("hlsl")
        {
            Extensions = [".hlsl", ".hlsli", ".fx", ".fxh", ".vsh", ".psh", ".cginc", ".compute"],
            Aliases = ["HLSL", "hlsl"],
        },
        HlslGrammar);

    // Groovy: def, traits and the rest of its keywords; single-quoted and triple-quoted strings; GStrings with $name and
    // ${expression}; ~/pattern/; a shebang line.
    private static void GroovyGrammar(MonarchLanguage language)
    {
        var keywords = new List<string>(language.Attributes["keywords"]?.Words ?? []);
        keywords.AddRange(["def", "as", "in", "trait", "threadsafe", "var", "it"]);
        language.Attributes["keywords"] = MonarchValue.StringArray(keywords);

        var root = new List<MonarchLanguageRule>
        {
            R("^#!.*$", "comment"),
            R("'''", "string", "@tripleSingle"),
            R("\"\"\"", "string", "@tripleDouble"),
            R("'", "string", "@single"),
            R("\"", "string", "@double"),
            R("~/(?:[^/\\\\]|\\\\.)*/", "regexp"),
            // Type names where a type is written: after class, trait, new, ..., and a capitalized name that is generic, a
            // static member's owner (`Math.`), or the type of a declaration (`String name`).
            R("(class|interface|enum|trait|extends|implements|new|as|instanceof)(\\s+)([A-Za-z_][\\w]*)",
                Groups("keyword", "", "type.identifier")),
            R("[A-Z][\\w]*(?=\\s*[<\\[.]|\\s+[a-z_][\\w]*\\s*(?:[=;,)]|$))", "type.identifier"),
        };
        root.AddRange(language.Tokenizer["root"]);
        language.Tokenizer["root"] = root;

        language.Tokenizer["single"] =
        [
            R("[^'\\\\]+", "string"),
            R("\\\\.", "string.escape"),
            R("'", "string", "@pop"),
        ];
        language.Tokenizer["tripleSingle"] =
        [
            R("'''", "string", "@pop"),
            R("[^'\\\\]+", "string"),
            R("\\\\.", "string.escape"),
            R("'", "string"),
        ];
        language.Tokenizer["double"] =
        [
            Include("@interpolation"),
            R("[^\"\\\\$]+", "string"),
            R("\\\\.", "string.escape"),
            R("\"", "string", "@pop"),
            R("\\$", "string"),
        ];
        language.Tokenizer["tripleDouble"] =
        [
            R("\"\"\"", "string", "@pop"),
            Include("@interpolation"),
            R("[^\"\\\\$]+", "string"),
            R("\\\\.", "string.escape"),
            R("[\"$]", "string"),
        ];
        language.Tokenizer["interpolation"] =
        [
            R("\\$\\{", "delimiter.bracket", "@interpolationExpression"),
            R("\\$[A-Za-z_][\\w]*(?:\\.[A-Za-z_][\\w]*)*", "variable"),
        ];
        language.Tokenizer["interpolationExpression"] =
        [
            R("\\}", "delimiter.bracket", "@pop"),
            R("\\{", "delimiter.bracket", "@interpolationExpression"),
            Include("@root"),
        ];
    }

    // HLSL: the scalar, vector and matrix types and storage words as keywords (as C++'s int and const), the resource
    // types (Texture2D, StructuredBuffer, ...) as types, and the semantics (SV_Position, TEXCOORD0) as annotations.
    private static void HlslGrammar(MonarchLanguage language)
    {
        var keywords = new List<string>(language.Attributes["keywords"]?.Words ?? [])
        {
            "cbuffer", "tbuffer", "register", "packoffset", "uniform", "in", "out", "inout", "groupshared", "shared",
            "nointerpolation", "linear", "centroid", "noperspective", "sample", "precise", "row_major", "column_major",
            "snorm", "unorm", "discard", "technique", "technique10", "technique11", "pass", "compile", "matrix", "vector",
            "string", "sampler", "dword", "point", "line", "triangle", "lineadj", "triangleadj", "globallycoherent",
        };
        foreach (var scalar in new[] { "bool", "int", "uint", "dword", "half", "float", "double", "min16float", "min10float", "min16int", "min12int", "min16uint", "int16_t", "uint16_t", "int64_t", "uint64_t", "float16_t" })
        {
            keywords.Add(scalar);
            for (var rows = 1; rows <= 4; rows++)
            {
                keywords.Add($"{scalar}{rows}");
                for (var columns = 1; columns <= 4; columns++)
                {
                    keywords.Add($"{scalar}{rows}x{columns}");
                }
            }
        }
        language.Attributes["keywords"] = MonarchValue.StringArray(keywords);
        language.Attributes["resourceTypes"] = Words(
            "SamplerState SamplerComparisonState sampler1D sampler2D sampler3D samplerCUBE Texture1D Texture1DArray " +
            "Texture2D Texture2DArray Texture2DMS Texture2DMSArray Texture3D TextureCube TextureCubeArray Buffer " +
            "RWBuffer StructuredBuffer RWStructuredBuffer ByteAddressBuffer RWByteAddressBuffer AppendStructuredBuffer " +
            "ConsumeStructuredBuffer RWTexture1D RWTexture1DArray RWTexture2D RWTexture2DArray RWTexture3D " +
            "ConstantBuffer InputPatch OutputPatch PointStream LineStream TriangleStream RaytracingAccelerationStructure");

        var root = new List<MonarchLanguageRule>
        {
            R("(:)(\\s*)((?:SV_\\w+|(?:POSITION|TEXCOORD|COLOR|NORMAL|TANGENT|BINORMAL|BLENDINDICES|BLENDWEIGHT|DEPTH|PSIZE|FOG|VFACE|VPOS|TESSFACTOR)\\d*))\\b",
                Groups("delimiter", "", "annotation")),
            R("[a-zA-Z_]\\w*", Cases(
                ("@resourceTypes", "type.identifier"),
                ("@keywords", Token("keyword.$0")),
                ("@default", "identifier"))),
        };
        root.AddRange(language.Tokenizer["root"]);
        language.Tokenizer["root"] = root;
    }
}
