namespace TKCode.Arc.Tests.Tables;

/// <summary>
/// The Monarch engine of TKCode.Arc.Highlighting (the code editor's tokenizers read as Arc roles), which
/// <c>UseArcHighlighting()</c> installs for CodeBlock, the rich text editor and Markdown fenced code.
/// </summary>
public class MonarchCodeHighlighterTests
{
    private static readonly MonarchCodeHighlighter Monarch = MonarchCodeHighlighter.Shared;

    private static Highlighted Highlight(string code, string language)
    {
        Monarch.SupportsLanguage(language).ShouldBeTrue(language);
        using var session = Monarch.CreateSession(language);
        var spans = new List<CodeBlockSyntaxSpan>();
        CodeBlockHighlighter.AppendSpans(code, session.Update(code), spans);
        return new Highlighted(code, spans);
    }

    private sealed record Highlighted(string Code, List<CodeBlockSyntaxSpan> Spans)
    {
        /// <summary>The role of the <paramref name="occurrence"/>-th <paramref name="text"/>; every character must share it.</summary>
        public CodeBlockSyntaxKind this[string text, int occurrence = 0]
        {
            get
            {
                var index = -1;
                for (var i = 0; i <= occurrence; i++)
                {
                    index = Code.IndexOf(text, index + 1, StringComparison.Ordinal);
                    index.ShouldBeGreaterThanOrEqualTo(0, text);
                }
                var kinds = Enumerable.Range(index, text.Length).Select(At).Distinct().ToList();
                kinds.Count.ShouldBe(1, $"'{text}' spans {string.Join(", ", kinds)}");
                return kinds[0];
            }
        }

        private CodeBlockSyntaxKind At(int offset)
        {
            foreach (var span in Spans)
            {
                if (offset >= span.Start && offset < span.Start + span.Length)
                {
                    return span.Kind;
                }
            }
            return CodeBlockSyntaxKind.None;
        }
    }

    [Fact]
    public void CSharp_Roles()
    {
        var cs = Highlight("""
            using System.Text;
            public sealed class Cart : Control
            {
                // Totals update when an item changes.
                private int _count = 0x2A;
                public string Name { get; set; } = "Arc\n";
                public Task<int> RunAsync(string name) => Task.FromResult(name.Length + 1);
            }
            """, "cs");
        cs["using"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        cs["System"].ShouldBe(CodeBlockSyntaxKind.Type);
        cs["public"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        cs["sealed"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        cs["// Totals update when an item changes."].ShouldBe(CodeBlockSyntaxKind.Comment);
        cs["0x2A"].ShouldBe(CodeBlockSyntaxKind.Number);
        cs["\"Arc\\n\""].ShouldBe(CodeBlockSyntaxKind.String);
        cs["RunAsync"].ShouldBe(CodeBlockSyntaxKind.Function);
        cs["FromResult"].ShouldBe(CodeBlockSyntaxKind.Function);
        cs["{"].ShouldBe(CodeBlockSyntaxKind.Punctuation);
        cs["=>"].ShouldBe(CodeBlockSyntaxKind.Punctuation);
        cs["_count"].ShouldBe(CodeBlockSyntaxKind.None);
        cs["Cart"].ShouldBe(CodeBlockSyntaxKind.Type);
        cs["Control"].ShouldBe(CodeBlockSyntaxKind.Type);
        // A property's name is not a type, and neither is an argument.
        cs["Name"].ShouldBe(CodeBlockSyntaxKind.None);
    }

    [Fact]
    public void CSharp_Type_Names_After_New_Is_And_TypeOf()
    {
        var cs = Highlight("""
            record Person(string Name);
            var p = new Person("a");
            var ok = p is Person;
            var t = typeof(List<int>);
            var u = Console.WriteLine(p);
            """, "cs");
        cs["record"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        cs["Person"].ShouldBe(CodeBlockSyntaxKind.Type);
        cs["Person", 1].ShouldBe(CodeBlockSyntaxKind.Type);
        cs["Person", 2].ShouldBe(CodeBlockSyntaxKind.Type);
        cs["typeof"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        cs["List"].ShouldBe(CodeBlockSyntaxKind.Type);
        cs["Console"].ShouldBe(CodeBlockSyntaxKind.Type);
        cs["WriteLine"].ShouldBe(CodeBlockSyntaxKind.Function);
        cs["p", 1].ShouldBe(CodeBlockSyntaxKind.None);
    }

    [Fact]
    public void TypeScript_Roles()
    {
        var ts = Highlight("export function greet(name: string): Greeting { return `Hi ${name}` + 42; } // done", "ts");
        ts["export"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        ts["function"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        ts["greet"].ShouldBe(CodeBlockSyntaxKind.Function);
        ts["Greeting"].ShouldBe(CodeBlockSyntaxKind.Type);
        ts["`Hi "].ShouldBe(CodeBlockSyntaxKind.String);
        ts["42"].ShouldBe(CodeBlockSyntaxKind.Number);
        ts["// done"].ShouldBe(CodeBlockSyntaxKind.Comment);
        ts["("].ShouldBe(CodeBlockSyntaxKind.Punctuation);
        ts["+"].ShouldBe(CodeBlockSyntaxKind.Punctuation);
    }

    [Fact]
    public void Json_Keys_Are_Properties()
    {
        var json = Highlight("{\n  // settings\n  \"name\": \"Arc\", \"stars\": -12.5e3,\n  \"tags\": [\"a\", true, null]\n}", "jsonc");
        json["\"name\""].ShouldBe(CodeBlockSyntaxKind.Property);
        json["\"Arc\""].ShouldBe(CodeBlockSyntaxKind.String);
        json["-12.5e3"].ShouldBe(CodeBlockSyntaxKind.Number);
        json["\"a\""].ShouldBe(CodeBlockSyntaxKind.String);
        json["true"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        json["null"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        json["// settings"].ShouldBe(CodeBlockSyntaxKind.Comment);
        json["["].ShouldBe(CodeBlockSyntaxKind.Punctuation);
        json[":"].ShouldBe(CodeBlockSyntaxKind.Punctuation);
    }

    [Fact]
    public void Markup_Roles()
    {
        var xaml = Highlight("<!-- note -->\n<arc:Button Variant=\"Ghost\" Content=\"Save\" />\n<!--\n  two lines\n-->", "axaml");
        xaml["<!-- note -->"].ShouldBe(CodeBlockSyntaxKind.Comment);
        xaml["two lines"].ShouldBe(CodeBlockSyntaxKind.Comment);
        xaml["Button"].ShouldBe(CodeBlockSyntaxKind.Tag);
        xaml["Variant"].ShouldBe(CodeBlockSyntaxKind.Property);
        xaml["\"Ghost\""].ShouldBe(CodeBlockSyntaxKind.String);
        xaml["/>"].ShouldBe(CodeBlockSyntaxKind.Punctuation);

        var html = Highlight("""
            <div class="card">Hi</div>
            <style>.card { color: rgba(0, 0, 0, 0.5); padding: 4px; }</style>
            <script>const n = count(1);</script>
            """, "html");
        html["div"].ShouldBe(CodeBlockSyntaxKind.Tag);
        html["class"].ShouldBe(CodeBlockSyntaxKind.Property);
        html["\"card\""].ShouldBe(CodeBlockSyntaxKind.String);
        html["Hi"].ShouldBe(CodeBlockSyntaxKind.None);
        // Embedded style sheet and script take their own languages' roles.
        html["color"].ShouldBe(CodeBlockSyntaxKind.Property);
        html["rgba"].ShouldBe(CodeBlockSyntaxKind.Function);
        html["4px"].ShouldBe(CodeBlockSyntaxKind.Number);
        html["const"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        html["count"].ShouldBe(CodeBlockSyntaxKind.Function);
    }

    [Fact]
    public void Css_Yaml_Python_And_Shell_Roles()
    {
        var css = Highlight(".card:hover { color: #fff; padding: 4px 8px; background: var(--bg); }", "css");
        css["color"].ShouldBe(CodeBlockSyntaxKind.Property);
        css[":", 1].ShouldBe(CodeBlockSyntaxKind.Punctuation);
        css["#fff"].ShouldBe(CodeBlockSyntaxKind.None);
        css["4px"].ShouldBe(CodeBlockSyntaxKind.Number);
        css["var"].ShouldBe(CodeBlockSyntaxKind.Function);

        var yaml = Highlight("name: ci\njobs:\n  build:\n    runs-on: ubuntu-latest # pinned\n    timeout-minutes: 30", "yml");
        yaml["name"].ShouldBe(CodeBlockSyntaxKind.Property);
        yaml["runs-on"].ShouldBe(CodeBlockSyntaxKind.Property);
        yaml["# pinned"].ShouldBe(CodeBlockSyntaxKind.Comment);
        yaml["30"].ShouldBe(CodeBlockSyntaxKind.Number);

        var python = Highlight("def greet(name):\n    # say hi\n    return \"Hi \" + name * 2", "py");
        python["def"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        python["greet"].ShouldBe(CodeBlockSyntaxKind.Function);
        python["# say hi"].ShouldBe(CodeBlockSyntaxKind.Comment);
        python["\"Hi \""].ShouldBe(CodeBlockSyntaxKind.String);
        python["2"].ShouldBe(CodeBlockSyntaxKind.Number);

        var bash = Highlight("# build\nif [ -d \"$OUT\" ]; then echo done; fi", "bash");
        bash["# build"].ShouldBe(CodeBlockSyntaxKind.Comment);
        bash["if"].ShouldBe(CodeBlockSyntaxKind.Keyword);
    }

    [Fact]
    public void Python_F_Strings_And_Decorators()
    {
        var python = Highlight("@dataclass\nclass Item:\n    text = f'''\nHello {name!r}\n'''", "py");
        python["dataclass"].ShouldBe(CodeBlockSyntaxKind.Function);
        python["class", 1].ShouldBe(CodeBlockSyntaxKind.Keyword);
        python["Item"].ShouldBe(CodeBlockSyntaxKind.Type);
        // The text of a triple-quoted f-string spans lines; its braces hold an expression, not string text.
        python["Hello "].ShouldBe(CodeBlockSyntaxKind.String);
        python["name"].ShouldBe(CodeBlockSyntaxKind.None);
        python["'''", 1].ShouldBe(CodeBlockSyntaxKind.String);
    }

    [Fact]
    public void Bash_Nested_Quotes_In_Substitutions()
    {
        var bash = Highlight("root=\"$(dirname \"$0\")/lib\"; echo ok", "bash");
        bash["/lib\""].ShouldBe(CodeBlockSyntaxKind.String);
        bash["echo"].ShouldBe(CodeBlockSyntaxKind.Function);
    }

    [Fact]
    public void Yaml_Block_Scalar_Keeps_Deeper_Hash_Lines_As_Text()
    {
        var yaml = Highlight("run: |\n  echo one\n    # deeper\n  echo two\nnext: 1", "yml");
        yaml["# deeper"].ShouldBe(CodeBlockSyntaxKind.String);
        yaml["next"].ShouldBe(CodeBlockSyntaxKind.Property);
    }

    [Fact]
    public void TypeScript_Primitive_Types_Are_Types()
    {
        var ts = Highlight("const x: string = \"a\"; let stringify = 1;", "ts");
        ts["string"].ShouldBe(CodeBlockSyntaxKind.Type);
        ts["stringify"].ShouldBe(CodeBlockSyntaxKind.None);
    }

    [Fact]
    public void Diff_Lines_Take_The_Inserted_And_Deleted_Roles()
    {
        const string code = "--- a/app.cs\n+++ b/app.cs\n@@ -1,3 +1,3 @@\n using System;\n-var count = 1;\n+var count = 2;\n";
        var diff = Highlight(code, "patch");
        diff["+var count = 2;"].ShouldBe(CodeBlockSyntaxKind.Inserted);
        diff["-var count = 1;"].ShouldBe(CodeBlockSyntaxKind.Deleted);
        diff["--- a/app.cs"].ShouldBe(CodeBlockSyntaxKind.Punctuation);
        diff["@@ -1,3 +1,3 @@"].ShouldBe(CodeBlockSyntaxKind.Punctuation);
        diff[" using System;"].ShouldBe(CodeBlockSyntaxKind.None);
    }

    [Fact]
    public void Fence_Names_Resolve_To_Monarch_Languages()
    {
        foreach (var (name, id) in new[]
                 {
                     ("C#", "csharp"), ("cs", "csharp"), ("language-python", "python"), ("{.AXAML}", "xml"), ("python title=a.py", "python"),
                     ("golang", "go"), ("rs", "rust"), ("kt", "kotlin"), ("Dockerfile", "dockerfile"), ("toml", "toml"), ("zsh", "shell"),
                     ("ps1", "powershell"), ("vue", "html"), ("json5", "json"), ("tsx", "typescriptreact"), ("jsx", "javascriptreact"), ("mk", "makefile"), ("tex", "latex"), ("sql", "sql"), ("swift", "swift"),
                 })
        {
            Monarch.Resolve(name).ShouldBe(id, name);
        }
        foreach (var plain in new[] { "text", "plaintext", "txt", "no-such-language", "", " " })
        {
            Monarch.SupportsLanguage(plain).ShouldBeFalse(plain);
        }
    }

    [Fact]
    public void Every_Language_Resolves_To_A_Monarch_Session()
    {
        // TextMate used to take these; every one now has a Monarch grammar.
        foreach (var name in new[]
                 {
                     "tsx", "jsx", "makefile", "Makefile", "latex", "tex", "bibtex", "groovy", "gradle", "hlsl", "shaderlab",
                     "toml", "x86asm", "nasm", "log", "gitignore", "asciidoc", "typst", "cs", "rust",
                 })
        {
            Monarch.SupportsLanguage(name).ShouldBeTrue(name);
            using var session = Monarch.CreateSession(name);
            session.ShouldBeOfType<MonarchCodeHighlighter.Session>(name);
        }
        Monarch.SupportsLanguage("text").ShouldBeFalse();
        Monarch.SupportsLanguage("no-such-language").ShouldBeFalse();
    }

    [Fact]
    public void Jsx_And_Tsx_Roles()
    {
        var tsx = Highlight("""
            export function App({ title }: Props) {
              const [count, setCount] = useState<number>(0);
              return (
                <div className="app" onClick={() => setCount(count + 1)}>
                  <Header title={title} />
                  {count > 1 ? <b>many</b> : null}
                </div>
              );
            }
            """, "tsx");
        tsx["div"].ShouldBe(CodeBlockSyntaxKind.Tag);
        tsx["div", 1].ShouldBe(CodeBlockSyntaxKind.Tag);
        tsx["className"].ShouldBe(CodeBlockSyntaxKind.Property);
        tsx["onClick"].ShouldBe(CodeBlockSyntaxKind.Property);
        tsx["\"app\""].ShouldBe(CodeBlockSyntaxKind.String);
        tsx["Header"].ShouldBe(CodeBlockSyntaxKind.Type);
        tsx["useState"].ShouldBe(CodeBlockSyntaxKind.Function);
        tsx["number"].ShouldBe(CodeBlockSyntaxKind.Type);
        tsx["const"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        tsx["many"].ShouldBe(CodeBlockSyntaxKind.None);
        // A comparison is not a tag.
        tsx["1", 1].ShouldBe(CodeBlockSyntaxKind.Number);

        var jsx = Highlight("const el = <Button kind=\"primary\">Save {label}</Button>;\nconst ok = a < b;", "jsx");
        jsx["Button"].ShouldBe(CodeBlockSyntaxKind.Type);
        jsx["kind"].ShouldBe(CodeBlockSyntaxKind.Property);
        jsx["\"primary\""].ShouldBe(CodeBlockSyntaxKind.String);
        jsx["Save"].ShouldBe(CodeBlockSyntaxKind.None);
        Highlight("const ok = a < b;\nconst n = list.length<count ? 1 : 2;", "jsx").Spans
            .ShouldNotContain(span => span.Kind == CodeBlockSyntaxKind.Tag);
    }

    [Fact]
    public void Build_And_Config_Grammar_Roles()
    {
        var make = Highlight("# Build\nCC := gcc\n.PHONY: all\napp: $(OBJ)\n\t@echo \"linking $@\"\nifdef DEBUG\nendif\nSRC = $(wildcard src/*.c)\n", "makefile");
        make["# Build"].ShouldBe(CodeBlockSyntaxKind.Comment);
        make["app"].ShouldBe(CodeBlockSyntaxKind.Function);
        make["$(OBJ)"].ShouldBe(CodeBlockSyntaxKind.String);
        make["ifdef"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        make["wildcard"].ShouldBe(CodeBlockSyntaxKind.Function);

        var toml = Highlight("# Settings\n[package]\nname = \"arc\"\nedition = 2021\nenabled = true\nreleased = 2024-05-01\n", "toml");
        toml["# Settings"].ShouldBe(CodeBlockSyntaxKind.Comment);
        toml["package"].ShouldBe(CodeBlockSyntaxKind.Tag);
        toml["name"].ShouldBe(CodeBlockSyntaxKind.Property);
        toml["\"arc\""].ShouldBe(CodeBlockSyntaxKind.String);
        toml["2021"].ShouldBe(CodeBlockSyntaxKind.Number);
        toml["true"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        toml["2024-05-01"].ShouldBe(CodeBlockSyntaxKind.Number);

        var ignore = Highlight("# Build output\nbin/\n!keep.txt\n*.log\n", "gitignore");
        ignore["# Build output"].ShouldBe(CodeBlockSyntaxKind.Comment);
        // Negation and glob characters stand out (as punctuation, like every symbol in a keyword run).
        ignore["!"].ShouldBe(CodeBlockSyntaxKind.Punctuation);
        ignore["*"].ShouldBe(CodeBlockSyntaxKind.Punctuation);
        ignore["keep"].ShouldBe(CodeBlockSyntaxKind.None);

        var log = Highlight("2024-05-01 10:00:00 ERROR Failed: \"disk\" NullReferenceException\n2024-05-01 10:00:01 INFO started\n", "log");
        log["2024-05-01"].ShouldBe(CodeBlockSyntaxKind.Number);
        log["ERROR"].ShouldBe(CodeBlockSyntaxKind.Tag);
        log["INFO"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        log["\"disk\""].ShouldBe(CodeBlockSyntaxKind.String);
        log["NullReferenceException"].ShouldBe(CodeBlockSyntaxKind.Type);
    }

    [Fact]
    public void Document_Grammar_Roles()
    {
        var latex = Highlight("""
            \documentclass{article}
            % A comment
            \begin{document}
            We study $f(x) = \alpha$ and \textbf{prove} it~\ref{sec:a}.
            \begin{verbatim}
            \textbf{as is}
            \end{verbatim}
            \end{document}
            """, "latex");
        latex["\\documentclass"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        latex["article"].ShouldBe(CodeBlockSyntaxKind.Type);
        latex["% A comment"].ShouldBe(CodeBlockSyntaxKind.Comment);
        latex["\\begin"].ShouldBe(CodeBlockSyntaxKind.Function);
        latex["document", 1].ShouldBe(CodeBlockSyntaxKind.Type);
        latex["f(x) = "].ShouldBe(CodeBlockSyntaxKind.String);
        latex["\\alpha"].ShouldBe(CodeBlockSyntaxKind.Function);
        latex["\\textbf"].ShouldBe(CodeBlockSyntaxKind.Function);
        latex["\\ref"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        // Verbatim text stays as it is.
        latex["\\textbf", 1].ShouldBe(CodeBlockSyntaxKind.None);
        latex["\\end", 1].ShouldBe(CodeBlockSyntaxKind.Function);

        var bib = Highlight("@article{knuth84,\n  author = {Donald Knuth},\n  year = \"1984\"\n}\n", "bibtex");
        bib["@article"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        bib["knuth84"].ShouldBe(CodeBlockSyntaxKind.Type);
        bib["author"].ShouldBe(CodeBlockSyntaxKind.Property);
        bib["Donald Knuth"].ShouldBe(CodeBlockSyntaxKind.String);

        var adoc = Highlight("= Title\n:toc: left\n\n* item with `code`\n\n----\nraw *text*\n----\n", "asciidoc");
        adoc["Title"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        adoc["toc"].ShouldBe(CodeBlockSyntaxKind.Property);
        adoc["`code`"].ShouldBe(CodeBlockSyntaxKind.String);
        adoc["raw *text*"].ShouldBe(CodeBlockSyntaxKind.String);

        var typst = Highlight("= Intro\n#let size = 12pt\n#text(fill: red)[Hello *world*] <intro>\n// note\n", "typst");
        typst["Intro"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        typst["#let"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        typst["12pt"].ShouldBe(CodeBlockSyntaxKind.Number);
        typst["#text"].ShouldBe(CodeBlockSyntaxKind.Function);
        typst["fill"].ShouldBe(CodeBlockSyntaxKind.Property);
        typst["intro"].ShouldBe(CodeBlockSyntaxKind.Tag);
        typst["// note"].ShouldBe(CodeBlockSyntaxKind.Comment);
    }

    [Fact]
    public void Derived_And_Shader_Grammar_Roles()
    {
        var groovy = Highlight("def name = \"Arc ${version}\"\nclass Greeter {\n    String name\n}\nprintln new Greeter().greet()\n", "groovy");
        groovy["def"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        groovy["\"Arc "].ShouldBe(CodeBlockSyntaxKind.String);
        groovy["Greeter"].ShouldBe(CodeBlockSyntaxKind.Type);
        groovy["String"].ShouldBe(CodeBlockSyntaxKind.Type);
        groovy["Greeter", 1].ShouldBe(CodeBlockSyntaxKind.Type);
        groovy["greet"].ShouldBe(CodeBlockSyntaxKind.Function);

        var hlsl = Highlight("Texture2D albedo : register(t0);\nfloat4 PSMain(float2 uv : TEXCOORD0) : SV_Target\n{\n    return albedo.Sample(s, uv);\n}\n", "hlsl");
        hlsl["Texture2D"].ShouldBe(CodeBlockSyntaxKind.Type);
        hlsl["float4"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        hlsl["PSMain"].ShouldBe(CodeBlockSyntaxKind.Function);
        hlsl["SV_Target"].ShouldBe(CodeBlockSyntaxKind.Function);
        hlsl["return"].ShouldBe(CodeBlockSyntaxKind.Keyword);

        var shader = Highlight("""
            Shader "Arc/Unlit"
            {
                Properties { _Color ("Tint", Color) = (1,1,1,1) }
                SubShader
                {
                    Pass
                    {
                        HLSLPROGRAM
                        float4 frag() : SV_Target { return 1; }
                        ENDHLSL
                    }
                }
            }
            """, "shaderlab");
        shader["Shader"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        shader["\"Arc/Unlit\""].ShouldBe(CodeBlockSyntaxKind.String);
        shader["_Color"].ShouldBe(CodeBlockSyntaxKind.Property);
        shader["Color", 1].ShouldBe(CodeBlockSyntaxKind.Type);
        shader["HLSLPROGRAM"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        // The program between HLSLPROGRAM and ENDHLSL is HLSL.
        shader["float4"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        shader["frag"].ShouldBe(CodeBlockSyntaxKind.Function);
        shader["ENDHLSL"].ShouldBe(CodeBlockSyntaxKind.Keyword);

        var asm = Highlight("section .text\n_start:\n    mov rax, 0x3C   ; exit\n    xor edi, edi\n    syscall\n", "x86asm");
        asm["section"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        asm["_start"].ShouldBe(CodeBlockSyntaxKind.Function);
        asm["mov"].ShouldBe(CodeBlockSyntaxKind.Keyword);
        asm["rax"].ShouldBe(CodeBlockSyntaxKind.Type);
        asm["0x3C"].ShouldBe(CodeBlockSyntaxKind.Number);
        asm["; exit"].ShouldBe(CodeBlockSyntaxKind.Comment);
        asm["syscall"].ShouldBe(CodeBlockSyntaxKind.Keyword);
    }

    [Fact]
    public void Streaming_Tokenizes_Only_The_Lines_That_Grew()
    {
        using var session = (MonarchCodeHighlighter.Session)Monarch.CreateSession("cs");
        var lines = Enumerable.Range(0, 40).Select(i => $"var x{i} = \"{i}\"; // line {i}").ToArray();
        var code = string.Empty;
        IReadOnlyList<System.Collections.Immutable.ImmutableArray<CodeBlockSyntaxSpan>>? previous = null;
        foreach (var line in lines)
        {
            // Two steps per line: half the line, then the rest and its newline.
            foreach (var part in new[] { line[..(line.Length / 2)], line[(line.Length / 2)..] + "\n" })
            {
                code += part;
                var result = session.Update(code);
                if (previous is not null)
                {
                    // Every line that was complete before keeps its span array.
                    for (var i = 0; i < previous.Count - 1; i++)
                    {
                        (result[i] == previous[i]).ShouldBeTrue($"line {i}");
                    }
                }
                previous = result;
            }
        }
        // Each step tokenizes the open line and the line it completed: about two per step, not the whole block.
        session.TokenizedLineCount.ShouldBeLessThan(lines.Length * 4);
    }

    [Fact]
    public void An_Edit_Carries_Its_State_Down_And_Stops_Where_The_Old_State_Returns()
    {
        var body = string.Join("\n", Enumerable.Range(0, 60).Select(i => $"int a{i} = {i};"));
        using var session = (MonarchCodeHighlighter.Session)Monarch.CreateSession("cs");
        var plain = session.Update(body);
        var before = session.TokenizedLineCount;

        // Opening a block comment on line 10 turns every later line into comment.
        var opened = body.Replace("int a10 = 10;", "/* int a10 = 10;", StringComparison.Ordinal);
        var commented = session.Update(opened);
        Roles(opened, commented, 30).ShouldBe([CodeBlockSyntaxKind.Comment]);
        (commented[5] == plain[5]).ShouldBeTrue();

        // Typing inside one line touches only that line: the state after it is the old one again.
        var counted = session.TokenizedLineCount;
        var edited = opened.Replace("int a20 = 20;", "int a20 = 200;", StringComparison.Ordinal);
        session.Update(edited);
        (session.TokenizedLineCount - counted).ShouldBeLessThanOrEqualTo(2);

        // Closing it brings the old roles back.
        var restored = session.Update(body);
        Roles(body, restored, 30).ShouldContain(CodeBlockSyntaxKind.Keyword);
        (session.TokenizedLineCount - before).ShouldBeLessThan(200);
    }

    [Fact]
    public void Crlf_And_Long_Lines()
    {
        var crlf = Highlight("var a = 1; // one\r\nvar b = 2;\r\n", "cs");
        crlf["// one"].ShouldBe(CodeBlockSyntaxKind.Comment);
        crlf["\r"].ShouldBe(CodeBlockSyntaxKind.None);
        crlf["var", 1].ShouldBe(CodeBlockSyntaxKind.Keyword);

        var longLine = "var s = \"" + new string('x', MonarchCodeHighlighter.MaxLineLength) + "\";";
        var spans = Highlight(longLine + "\nvar t = 1;", "cs");
        spans["var"].ShouldBe(CodeBlockSyntaxKind.None); // too long: plain
        spans["var", 1].ShouldBe(CodeBlockSyntaxKind.Keyword);
    }

    [Fact]
    public async Task Sessions_On_Several_Threads_Agree()
    {
        var code = string.Join("\n", Enumerable.Range(0, 200).Select(i => $"public int P{i} {{ get; }} = {i}; // p{i}"));
        var expected = Highlight(code, "cs").Spans;
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => Highlight(code, "cs").Spans)));
        foreach (var result in results)
        {
            result.ShouldBe(expected);
        }
    }

    [Fact]
    public async Task Prewarm_Accepts_Every_Kind_Of_Name()
    {
        await MonarchCodeHighlighter.Shared.PrewarmAsync(["cs", "makefile", "diff", "no-such-language", "yaml"]);
    }

    /// <summary>The distinct roles of the non-blank characters from line <paramref name="fromLine"/> on.</summary>
    private static CodeBlockSyntaxKind[] Roles(string code, IReadOnlyList<System.Collections.Immutable.ImmutableArray<CodeBlockSyntaxSpan>> lines, int fromLine)
    {
        var spans = new List<CodeBlockSyntaxSpan>();
        CodeBlockHighlighter.AppendSpans(code, lines, spans);
        var start = 0;
        for (var i = 0; i < fromLine; i++)
        {
            start = code.IndexOf('\n', start) + 1;
        }
        var kinds = new HashSet<CodeBlockSyntaxKind>();
        for (var p = start; p < code.Length; p++)
        {
            if (char.IsWhiteSpace(code[p]))
            {
                continue;
            }
            var kind = spans.FirstOrDefault(s => p >= s.Start && p < s.Start + s.Length).Kind;
            kinds.Add(kind);
        }
        return [.. kinds];
    }
}
