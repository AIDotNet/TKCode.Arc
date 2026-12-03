using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Shouldly;
using TKCode.Arc.Editor;
using TKCode.Arc.Editor.Lsp;
using TKCode.Arc.Editor.Lsp.Tests;
using TKCode.Arc.Editor.Platform.Markers;
using TokenFontStyle = TKCode.Arc.Editor.Tokens.FontStyle;

namespace TKCode.Arc.Tests.Editor;

/// <summary>A CodeEditor connected to a language server (the in-process fake over pipes): sync, diagnostics, providers.</summary>
public class CodeEditorLspTests
{
    private const string Capabilities = """{"textDocumentSync":{"openClose":true,"change":2},"hoverProvider":true,"completionProvider":{"triggerCharacters":["."]}}""";

    private static async Task Until(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The condition did not hold in time.");
            }
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }
    }

    [AvaloniaFact]
    public async Task Diagnostics_show_as_squiggles_and_edits_reach_the_server()
    {
        var editor = new CodeEditor { Text = "let a = b;", LanguageId = "typescript", Width = 400, Height = 200 };
        var window = TestHelpers.Show(editor);
        Dispatcher.UIThread.RunJobs();
        window.CaptureRenderedFrame()?.Dispose();

        await using var server = new FakeLanguageServer(Capabilities).Start();
        await using var client = new LanguageClient();
        await client.StartAsync(server.ClientInput, server.ClientOutput);
        const string uri = "file:///work/main.ts";
        using var attachment = editor.AttachLanguageClient(client, new Uri(uri));
        await Until(() => server.Document(uri) == "let a = b;");

        editor.LanguageFeatures.HoverProvider.Has(editor.Model).ShouldBeTrue();
        editor.LanguageFeatures.CompletionProvider.Has(editor.Model).ShouldBeTrue();

        server.Notify("textDocument/publishDiagnostics", """
            {"uri":"file:///work/main.ts","diagnostics":[{"range":{"start":{"line":0,"character":8},"end":{"line":0,"character":9}},"severity":1,"message":"Cannot find name 'b'."}]}
            """);
        await Until(() => editor.MarkerDecorationsService.GetLiveMarkers(editor.Model.Uri).Count == 1);
        var (range, marker) = editor.MarkerDecorationsService.GetLiveMarkers(editor.Model.Uri).Single();
        marker.Severity.ShouldBe(MarkerSeverity.Error);
        range.ShouldBe(new TextRange(1, 9, 1, 10));

        editor.ExecuteEdits("test", [EditOperation.Insert(new TextPosition(1, 1), "const x = 1;\n")]).ShouldBeTrue();
        await Until(() => server.Document(uri) == "const x = 1;\nlet a = b;");
        // The squiggle follows the edit until the server publishes again.
        editor.MarkerDecorationsService.GetLiveMarkers(editor.Model.Uri).Single().Range.ShouldBe(new TextRange(2, 9, 2, 10));

        await client.StopAsync();
        editor.MarkerService.Read().ShouldBeEmpty();
        editor.LanguageFeatures.HoverProvider.Has(editor.Model).ShouldBeFalse();
    }

    [AvaloniaFact]
    public async Task Lsp_semantic_tokens_highlight_classes_methods_and_modifiers_by_default()
    {
        const string semanticCapabilities = """
            {
              "textDocumentSync": {"openClose": true, "change": 2},
              "semanticTokensProvider": {
                "legend": {
                  "tokenTypes": ["class", "method", "variable", "operator"],
                  "tokenModifiers": ["declaration", "readonly", "deprecated"]
                },
                "full": true
              }
            }
            """;

        // Line 1: "class Foo { readonly int Bar = 1; void Run() {} }"
        //          0123456789012345678901234567890123456789012345678
        // Foo: col 6, len 3 (class + declaration)
        // Bar: col 25, len 3 (variable + declaration|readonly)
        // =:   col 29, len 1 (operator - unstyled by theme, must keep syntax color)
        // Run: col 39, len 3 (method + declaration|deprecated)
        const string source = "class Foo { readonly int Bar = 1; void Run() {} }";
        var editor = new CodeEditor { Text = source, LanguageId = "csharp", Width = 600, Height = 200 };
        var window = TestHelpers.Show(editor);
        Dispatcher.UIThread.RunJobs();
        window.CaptureRenderedFrame()?.Dispose();

        await using var server = new FakeLanguageServer(semanticCapabilities);
        server.On("textDocument/semanticTokens/full", _ => """
            {"data":[0,6,3,0,1, 0,19,3,2,3, 0,4,1,3,0, 0,10,3,1,5]}
            """);
        server.Start();

        await using var client = new LanguageClient();
        await client.StartAsync(server.ClientInput, server.ClientOutput);
        const string uri = "file:///work/Foo.cs";
        using var attachment = editor.AttachLanguageClient(client, new Uri(uri));

        await Until(() => editor.Model.Tokenization.HasCompleteSemanticTokens());
        window.CaptureRenderedFrame()?.Dispose();

        var view = editor.View.ShouldNotBeNull();
        var colors = view.GetLineColors(1, new TextRange(1, 1, 1, source.Length + 1)).ShouldNotBeNull();
        var fallback = Brushes.Black;

        // Light theme (default in headless tests): class=#267F99, variable.readonly=#0070C1, method=#795E26 + strikethrough.
        view.TextCache!.GetBrush(colors.GetForegroundAt(6), fallback).ShouldBeAssignableTo<ISolidColorBrush>()!.Color.ShouldBe(Color.Parse("#267F99"));
        view.TextCache.GetBrush(colors.GetForegroundAt(25), fallback).ShouldBeAssignableTo<ISolidColorBrush>()!.Color.ShouldBe(Color.Parse("#0070C1"));
        view.TextCache.GetBrush(colors.GetForegroundAt(39), fallback).ShouldBeAssignableTo<ISolidColorBrush>()!.Color.ShouldBe(Color.Parse("#795E26"));

        // `Run` has `deprecated` modifier -> strikethrough.
        var runFontStyle = TokenFontStyle.None;
        for (var i = 0; i < colors.Count; i++)
        {
            if (39 < colors.GetEndOffset(i))
            {
                runFontStyle = colors.GetFontStyle(i);
                break;
            }
        }

        (runFontStyle & TokenFontStyle.Strikethrough).ShouldBe(TokenFontStyle.Strikethrough);

        // Turning SemanticHighlighting off clears semantic tokens; turning back on restores them.
        editor.SemanticHighlighting = false;
        editor.Model.Tokenization.HasSomeSemanticTokens().ShouldBeFalse();

        editor.SemanticHighlighting = true;
        await Until(() => editor.Model.Tokenization.HasCompleteSemanticTokens());
        editor.Model.Tokenization.HasCompleteSemanticTokens().ShouldBeTrue();
    }
}
