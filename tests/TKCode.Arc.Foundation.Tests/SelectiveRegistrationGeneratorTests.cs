using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using TKCode.Arc.Foundation.Generators;

namespace TKCode.Arc.Foundation.Tests;

public class SelectiveRegistrationGeneratorTests
{
    [Fact]
    public void Library_registry_generates_component_category_shared_dependencies_and_maps()
    {
        var buttonSource = """
            using Avalonia.Media;
            using TKCode.Arc;
            [assembly: Avalonia.Metadata.XmlnsDefinition("https://example.com/demo", "Demo.Controls")]
            namespace Demo.Controls
            {
                public class DemoButton : Avalonia.Controls.Button { }

                [ControlDesignToken]
                internal sealed class DemoButtonToken : AbstractControlDesignToken
                {
                    public Color Fill { get; set; }
                }
            }
            """;

        var sharedSource = """
            using Avalonia.Media;
            using TKCode.Arc;
            namespace Demo.Controls
            {
                internal class SharedChip : Avalonia.Controls.Control { }

                [ControlDesignToken]
                internal sealed class SharedChipToken : AbstractControlDesignToken
                {
                    public double Height { get; set; }
                }
            }
            """;

        var cardSource = """
            using Avalonia.Media;
            using TKCode.Arc;
            namespace Demo.Controls
            {
                public class DemoCard : Avalonia.Controls.Control
                {
                    private SharedChip CreateChip() => new SharedChip();
                }

                [ControlDesignToken]
                internal sealed class DemoCardToken : AbstractControlDesignToken
                {
                    public double Padding { get; set; }
                }
            }
            """;

        var builderSource = """
            using System;
            using System.Collections.Generic;
            using TKCode.Arc;
            namespace Demo.Controls
            {
                [ArcComponentRegistry("UseDemoControls")]
                public sealed partial class DemoControlsBuilder
                {
                    private readonly ArcPackageBuilder _package;
                    private readonly HashSet<string> _registered = new(StringComparer.Ordinal);
                    private bool _all;
                    internal DemoControlsBuilder(ArcPackageBuilder package) { _package = package; }
                }
            }
            """;

        var buttonTheme = """
            <ResourceDictionary xmlns="https://github.com/avaloniaui"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                                xmlns:demo="https://example.com/demo"
                                x:Class="Demo.Controls.DemoButtonTheme"
                                x:ClassModifier="internal">
                <ControlTheme x:Key="{x:Type demo:DemoButton}" TargetType="demo:DemoButton" />
            </ResourceDictionary>
            """;

        var sharedTheme = """
            <ResourceDictionary xmlns="https://github.com/avaloniaui"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                                xmlns:demo="https://example.com/demo"
                                x:Class="Demo.Controls.SharedChipTheme"
                                x:ClassModifier="internal">
                <ControlTheme x:Key="{x:Type demo:SharedChip}" TargetType="demo:SharedChip" />
            </ResourceDictionary>
            """;

        var cardTheme = """
            <ResourceDictionary xmlns="https://github.com/avaloniaui"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                                xmlns:demo="https://example.com/demo"
                                x:Class="Demo.Controls.DemoCardTheme"
                                x:ClassModifier="internal">
                <ControlTheme x:Key="{x:Type demo:DemoCard}" TargetType="demo:DemoCard">
                    <Setter Property="Template">
                        <ControlTemplate>
                            <demo:DemoButton />
                        </ControlTemplate>
                    </Setter>
                </ControlTheme>
            </ResourceDictionary>
            """;

        var ct = TestContext.Current.CancellationToken;
        var trees = new[]
        {
            CSharpSyntaxTree.ParseText(buttonSource, path: "/proj/Buttons/DemoButton/DemoButton.cs", cancellationToken: ct),
            CSharpSyntaxTree.ParseText(sharedSource, path: "/proj/Cards/_Shared/SharedChip.cs", cancellationToken: ct),
            CSharpSyntaxTree.ParseText(cardSource, path: "/proj/Cards/DemoCard/DemoCard.cs", cancellationToken: ct),
            CSharpSyntaxTree.ParseText(builderSource, path: "/proj/DemoControlsBuilder.cs", cancellationToken: ct)
        };

        var additional = new AdditionalText[]
        {
            new InMemoryText("/proj/Buttons/DemoButton/Themes/DemoButtonTheme.axaml", buttonTheme),
            new InMemoryText("/proj/Cards/_Shared/Themes/SharedChipTheme.axaml", sharedTheme),
            new InMemoryText("/proj/Cards/DemoCard/Themes/DemoCardTheme.axaml", cardTheme)
        };

        var compilation = CSharpCompilation.Create("Demo.Controls", trees, References(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            new[] { new ArcFoundationGenerator().AsSourceGenerator() },
            additional,
            (CSharpParseOptions)trees[0].Options,
            new ProjectOptions("/proj/", "Demo.Controls", autoRegister: false));
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out _, ct);

        var result = driver.GetRunResult().Results.Single();
        result.Diagnostics.ShouldBeEmpty();
        output.GetDiagnostics(ct).Where(d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

        var reg = result.GeneratedSources.Single(s => s.HintName == "DemoControlsBuilder.Registry.g.cs").SourceText.ToString();
        reg.ShouldContain("public DemoControlsBuilder UseDemoButton()");
        reg.ShouldContain("public DemoControlsBuilder UseDemoCard()");
        reg.ShouldContain("public DemoControlsBuilder UseButtons()");
        reg.ShouldContain("public DemoControlsBuilder UseCards()");
        reg.ShouldContain("private void RegisterShared_Cards_Shared()");
        // DemoCard references DemoButton in XAML and SharedChip in C#: both must be pulled in transitively.
        var cardMethodStart = reg.IndexOf("public DemoControlsBuilder UseDemoCard()", StringComparison.Ordinal);
        var cardMethodEnd = reg.IndexOf("return this;", cardMethodStart, StringComparison.Ordinal);
        var cardMethod = reg.Substring(cardMethodStart, cardMethodEnd - cardMethodStart);
        cardMethod.ShouldContain("UseDemoButton();");
        cardMethod.ShouldContain("RegisterShared_Cards_Shared();");
        cardMethod.ShouldNotContain("ArcGeneratedAssets");
        // Assembly metadata emitted for public controls only (not internal SharedChip).
        reg.ShouldContain("ArcComponentMap(\"Demo.Controls.DemoButton\", \"UseDemoButton\", \"UseDemoControls\", \"UseButtons\")");
        reg.ShouldContain("ArcComponentMap(\"Demo.Controls.DemoCard\", \"UseDemoCard\", \"UseDemoControls\", \"UseCards\")");
        reg.ShouldNotContain("SharedChip\",");
    }

    [Fact]
    public void Consumer_auto_register_scans_xaml_csharp_and_declared_items()
    {
        var libCode = """
            using System;
            using TKCode.Arc;
            [assembly: Avalonia.Metadata.XmlnsDefinition("https://example.com/demo", "Demo.Lib")]
            [assembly: ArcComponentMap("Demo.Lib.AlphaControl", "UseAlpha", "UseDemoLib", "UseBasics")]
            [assembly: ArcComponentMap("Demo.Lib.BetaControl", "UseBeta", "UseDemoLib", "UseBasics")]
            [assembly: ArcComponentMap("Demo.Lib.GammaControl", "UseGamma", "UseDemoLib", "UseExtras")]
            namespace Demo.Lib
            {
                public class AlphaControl : Avalonia.Controls.Control { }
                public class BetaControl : Avalonia.Controls.Control { }
                public class GammaControl : Avalonia.Controls.Control { }
                public sealed class DemoLibBuilder
                {
                    public DemoLibBuilder UseAlpha() => this;
                    public DemoLibBuilder UseBeta() => this;
                    public DemoLibBuilder UseGamma() => this;
                }
            }
            namespace TKCode.Arc
            {
                public static class DemoLibExtensions
                {
                    public static ArcBuilder UseDemoLib(this ArcBuilder builder, Action<Demo.Lib.DemoLibBuilder> configure) => builder;
                }
            }
            """;

        var ct = TestContext.Current.CancellationToken;
        var libComp = CSharpCompilation.Create("Demo.Lib",
            new[] { CSharpSyntaxTree.ParseText(libCode, cancellationToken: ct) },
            References(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var libMs = new MemoryStream();
        libComp.Emit(libMs, cancellationToken: ct).Success.ShouldBeTrue();
        var libRef = MetadataReference.CreateFromImage(libMs.ToArray());

        var appCode = """
            using Demo.Lib;
            using TKCode.Arc;
            namespace Demo.App
            {
                public class MainView
                {
                    public object Make() => new BetaControl();
                    public void Init(ArcBuilder b) => b.UseArcAuto();
                }
            }
            """;

        var appXaml = """
            <UserControl xmlns="https://github.com/avaloniaui"
                         xmlns:demo="https://example.com/demo">
                <demo:AlphaControl />
            </UserControl>
            """;

        var refs = References();
        refs.Add(libRef);
        var appComp = CSharpCompilation.Create("Demo.App",
            new[] { CSharpSyntaxTree.ParseText(appCode, path: "/app/MainView.cs", cancellationToken: ct) },
            refs,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            new[] { new ArcFoundationGenerator().AsSourceGenerator() },
            new AdditionalText[] { new InMemoryText("/app/MainView.axaml", appXaml) },
            (CSharpParseOptions)appComp.SyntaxTrees[0].Options,
            new ProjectOptions("/app/", "Demo.App", autoRegister: true, declared: "GammaControl"));
        driver = driver.RunGeneratorsAndUpdateCompilation(appComp, out var output, out _, ct);

        var result = driver.GetRunResult().Results.Single();
        result.Diagnostics.ShouldBeEmpty();
        output.GetDiagnostics(ct).Where(d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

        var auto = result.GeneratedSources.Single(s => s.HintName == "ArcAutoRegistration.g.cs").SourceText.ToString();
        auto.ShouldContain("builder.UseDemoLib(static b => b.UseAlpha().UseBeta().UseGamma());");
    }

    [Fact]
    public void Semantic_scanning_ignores_namespaces_methods_and_unrelated_types()
    {
        var ct = TestContext.Current.CancellationToken;
        var inputSource = """
            using TKCode.Arc;
            [assembly: Avalonia.Metadata.XmlnsDefinition("https://example.com/demo", "Demo.Controls")]
            namespace Demo.Controls
            {
                public class Input : Avalonia.Controls.Control { }
                [ControlDesignToken]
                internal sealed class InputToken : AbstractControlDesignToken { public double Height { get; set; } }
            }
            """;
        var selectSource = """
            using TKCode.Arc;
            namespace Demo.Controls
            {
                public class Select : Avalonia.Controls.Control { }
                [ControlDesignToken]
                internal sealed class SelectToken : AbstractControlDesignToken { public double Height { get; set; } }
            }
            """;
        var buttonSource = """
            using System.Linq;
            using Avalonia.Input;
            using TKCode.Arc;
            namespace Demo.Controls
            {
                public class DemoButton : Avalonia.Controls.Button
                {
                    public int Count(int[] xs) => xs.Select(x => x + 1).Count();
                    public Key LastKey { get; set; }
                }
                [ControlDesignToken]
                internal sealed class DemoButtonToken : AbstractControlDesignToken { public double Height { get; set; } }
            }
            """;
        var builderSource = """
            using System;
            using System.Collections.Generic;
            using TKCode.Arc;
            namespace Demo.Controls
            {
                [ArcComponentRegistry("UseDemoControls")]
                public sealed partial class DemoControlsBuilder
                {
                    private readonly ArcPackageBuilder _package;
                    private readonly HashSet<string> _registered = new(StringComparer.Ordinal);
                    private bool _all;
                    internal DemoControlsBuilder(ArcPackageBuilder package) { _package = package; }
                }
            }
            """;
        static string SimpleTheme(string name) => $$"""
            <ResourceDictionary xmlns="https://github.com/avaloniaui"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                                xmlns:demo="https://example.com/demo"
                                x:Class="Demo.Controls.{{name}}Theme"
                                x:ClassModifier="internal">
                <ControlTheme x:Key="{x:Type demo:{{name}}}" TargetType="demo:{{name}}" />
            </ResourceDictionary>
            """;

        var trees = new[]
        {
            CSharpSyntaxTree.ParseText(inputSource, path: "/proj/Fields/Input/Input.cs", cancellationToken: ct),
            CSharpSyntaxTree.ParseText(selectSource, path: "/proj/Fields/Select/Select.cs", cancellationToken: ct),
            CSharpSyntaxTree.ParseText(buttonSource, path: "/proj/Buttons/DemoButton/DemoButton.cs", cancellationToken: ct),
            CSharpSyntaxTree.ParseText(builderSource, path: "/proj/DemoControlsBuilder.cs", cancellationToken: ct)
        };
        var additional = new AdditionalText[]
        {
            new InMemoryText("/proj/Fields/Input/Themes/InputTheme.axaml", SimpleTheme("Input")),
            new InMemoryText("/proj/Fields/Select/Themes/SelectTheme.axaml", SimpleTheme("Select")),
            new InMemoryText("/proj/Buttons/DemoButton/Themes/DemoButtonTheme.axaml", SimpleTheme("DemoButton"))
        };
        var compilation = CSharpCompilation.Create("Demo.Controls", trees, References(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            new[] { new ArcFoundationGenerator().AsSourceGenerator() },
            additional,
            (CSharpParseOptions)trees[0].Options,
            new ProjectOptions("/proj/", "Demo.Controls", autoRegister: false));
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out _, ct);

        output.GetDiagnostics(ct).Where(d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        var reg = driver.GetRunResult().Results.Single().GeneratedSources
            .Single(s => s.HintName == "DemoControlsBuilder.Registry.g.cs").SourceText.ToString();
        var btnStart = reg.IndexOf("public DemoControlsBuilder UseDemoButton()", StringComparison.Ordinal);
        var btnEnd = reg.IndexOf("return this;", btnStart, StringComparison.Ordinal);
        var btnBody = reg.Substring(btnStart, btnEnd - btnStart);
        // `using Avalonia.Input;` and `Enumerable.Select(...)` must NOT pull in Input or Select controls.
        btnBody.ShouldNotContain("UseInput()");
        btnBody.ShouldNotContain("UseSelect()");
    }

    private static List<MetadataReference> References()
    {
        var paths = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p).StartsWith("System.", StringComparison.Ordinal)
                        || Path.GetFileName(p) is "netstandard.dll" or "mscorlib.dll")
            .ToList();
        paths.AddRange(Directory.GetFiles(AppContext.BaseDirectory, "Avalonia*.dll"));
        paths.Add(typeof(ArcTokenDescriptor).Assembly.Location);
        return paths.Distinct().Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
    }

    private sealed class InMemoryText(string path, string text) : AdditionalText
    {
        public override string Path { get; } = path;
        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(text, Encoding.UTF8);
    }

    private sealed class ProjectOptions(string projectDirectory, string rootNamespace, bool autoRegister, string? declared = null)
        : AnalyzerConfigOptionsProvider
    {
        private readonly Options _global = new(new Dictionary<string, string>
        {
            ["build_property.projectdir"] = projectDirectory,
            ["build_property.rootnamespace"] = rootNamespace,
            ["build_property.arcautoregister"] = autoRegister ? "true" : "false",
            ["build_property._arccomponentsdeclared"] = declared ?? string.Empty
        });

        public override AnalyzerConfigOptions GlobalOptions => _global;
        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => Options.Empty;
        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => Options.Empty;

        private sealed class Options(Dictionary<string, string> values) : AnalyzerConfigOptions
        {
            public static readonly Options Empty = new(new Dictionary<string, string>());
            public override bool TryGetValue(string key, out string value)
            {
                var found = values.TryGetValue(key, out var text);
                value = text ?? string.Empty;
                return found;
            }
        }
    }
}
