// Ported from vscode (src/vs/editor/browser/editorExtensions.ts: EditorCommand.runCommand and registerEditorCommand,
// Command.register; src/vs/editor/browser/services/codeEditorService.ts: getFocusedCodeEditor/getActiveCodeEditor;
// commit b57d5c9e), MIT license.
//
// Differences from upstream:
//  - upstream registers the core commands into process-wide registries as a side effect of loading coreCommands.ts;
//    here Register puts them into the registries an application or editor owns, and returns what removes them;
//  - the editor service is the small ICodeEditorService below; an editor that has a scoped context key service
//    (IContextKeyServiceProvider) gets its precondition checked, as upstream's invokeWithinContext does, and one without
//    runs the command;
//  - a keybinding's `args` (JSON text in CoreCommandsTable) is passed as a JsonElement, which the commands that take
//    keybinding arguments convert (ICoreCommand / CoreEditorCommand.ConvertArgs).

using System.Text.Json;
using TKCode.Arc.Editor.Platform;
using PlatformCommand = TKCode.Arc.Editor.Platform.Command;

namespace TKCode.Arc.Editor.Commands;

/// <summary>Finds the editor a command applies to (the part of upstream's ICodeEditorService the commands use).</summary>
internal interface ICodeEditorService
{
    /// <summary>The editor that has keyboard focus, if any.</summary>
    ICoreCommandsCodeEditor? GetFocusedCodeEditor();

    /// <summary>The editor that was focused last, if any.</summary>
    ICoreCommandsCodeEditor? GetActiveCodeEditor();
}

/// <summary>An editor that has its own scoped context key service, against which command preconditions are checked.</summary>
internal interface IContextKeyServiceProvider
{
    IContextKeyService ContextKeyService { get; }
}

/// <summary>Registers the core commands and their keybindings.</summary>
internal static class CoreCommandsRegistration
{
    /// <summary>Every core command, by id.</summary>
    public static IReadOnlyDictionary<string, ICoreCommand> All { get; } = CreateAll();

    private static Dictionary<string, ICoreCommand> CreateAll()
    {
        ICoreCommand[] commands =
        [
            CoreNavigationCommands.MoveTo, CoreNavigationCommands.MoveToSelect, CoreNavigationCommands.ColumnSelect,
            CoreNavigationCommands.CursorColumnSelectLeft, CoreNavigationCommands.CursorColumnSelectRight,
            CoreNavigationCommands.CursorColumnSelectUp, CoreNavigationCommands.CursorColumnSelectPageUp,
            CoreNavigationCommands.CursorColumnSelectDown, CoreNavigationCommands.CursorColumnSelectPageDown,
            CoreNavigationCommands.CursorMove,
            CoreNavigationCommands.CursorLeft, CoreNavigationCommands.CursorLeftSelect,
            CoreNavigationCommands.CursorRight, CoreNavigationCommands.CursorRightSelect,
            CoreNavigationCommands.CursorUp, CoreNavigationCommands.CursorUpSelect,
            CoreNavigationCommands.CursorPageUp, CoreNavigationCommands.CursorPageUpSelect,
            CoreNavigationCommands.CursorDown, CoreNavigationCommands.CursorDownSelect,
            CoreNavigationCommands.CursorPageDown, CoreNavigationCommands.CursorPageDownSelect,
            CoreNavigationCommands.CreateCursor, CoreNavigationCommands.LastCursorMoveToSelect,
            CoreNavigationCommands.CursorHome, CoreNavigationCommands.CursorHomeSelect,
            CoreNavigationCommands.CursorLineStart, CoreNavigationCommands.CursorLineStartSelect,
            CoreNavigationCommands.CursorEnd, CoreNavigationCommands.CursorEndSelect,
            CoreNavigationCommands.CursorLineEnd, CoreNavigationCommands.CursorLineEndSelect,
            CoreNavigationCommands.CursorTop, CoreNavigationCommands.CursorTopSelect,
            CoreNavigationCommands.CursorBottom, CoreNavigationCommands.CursorBottomSelect,
            CoreNavigationCommands.WordSelect, CoreNavigationCommands.WordSelectDrag, CoreNavigationCommands.LastCursorWordSelect,
            CoreNavigationCommands.LineSelect, CoreNavigationCommands.LineSelectDrag,
            CoreNavigationCommands.LastCursorLineSelect, CoreNavigationCommands.LastCursorLineSelectDrag,
            CoreNavigationCommands.CancelSelection, CoreNavigationCommands.RemoveSecondaryCursors,
            CoreNavigationCommands.SelectAll, CoreNavigationCommands.SetSelection,
            CoreNavigationCommands.EditorScroll, CoreNavigationCommands.ScrollLineUp, CoreNavigationCommands.ScrollPageUp,
            CoreNavigationCommands.ScrollEditorTop, CoreNavigationCommands.ScrollLineDown, CoreNavigationCommands.ScrollPageDown,
            CoreNavigationCommands.ScrollEditorBottom, CoreNavigationCommands.ScrollLeft, CoreNavigationCommands.ScrollRight,
            CoreNavigationCommands.RevealLine,
            CoreEditingCommands.LineBreakInsert, CoreEditingCommands.Outdent, CoreEditingCommands.Tab,
            CoreEditingCommands.DeleteLeft, CoreEditingCommands.DeleteRight,
            CoreEditingCommands.Undo, CoreEditingCommands.Redo,
        ];

        var result = new Dictionary<string, ICoreCommand>(StringComparer.Ordinal);
        foreach (var command in commands)
        {
            result.Add(command.Id, command);
        }

        return result;
    }

    private static readonly Lazy<PrebuiltCoreTable> s_prebuilt = new(BuildPrebuilt, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// Registers every command of <see cref="CoreCommandsTable"/> with its handler, and its keybindings, permanently
    /// into the given registries using pre-parsed immutable commands, rules and decoded keybindings.
    /// </summary>
    public static void RegisterPermanent(CommandsRegistry commands, KeybindingsRegistry keybindings)
    {
        var prebuilt = s_prebuilt.Value;
        var cmds = prebuilt.Commands;
        for (var i = 0; i < cmds.Length; i++)
        {
            commands.RegisterCommandPermanent(cmds[i]);
        }

        keybindings.RegisterPermanentPrebuilt(prebuilt.Rules, prebuilt.GetItemsForOS(keybindings.OS));
    }

    /// <summary>
    /// Registers every command of <see cref="CoreCommandsTable"/> with its handler, and its keybindings, into the given
    /// registries. Disposing the result removes them again.
    /// </summary>
    public static IDisposable Register(CommandsRegistry commands, KeybindingsRegistry keybindings)
    {
        var prebuilt = s_prebuilt.Value;
        var registrations = new List<IDisposable>(prebuilt.Commands.Length + prebuilt.Rules.Length);
        for (var i = 0; i < prebuilt.Commands.Length; i++)
        {
            registrations.Add(commands.RegisterCommand(prebuilt.Commands[i]));
        }

        for (var i = 0; i < prebuilt.Rules.Length; i++)
        {
            registrations.Add(keybindings.RegisterKeybindingRule(prebuilt.Rules[i]));
        }

        return new Registrations(registrations);
    }

    private static PrebuiltCoreTable BuildPrebuilt()
    {
        var cmds = new List<PlatformCommand>(CoreCommandsTable.Commands.Length);
        var rules = new List<KeybindingRule>(CoreCommandsTable.Commands.Length * 2);

        foreach (var descriptor in CoreCommandsTable.Commands)
        {
            if (!All.TryGetValue(descriptor.Id, out var command))
            {
                throw new InvalidOperationException($"Core command '{descriptor.Id}' has no implementation.");
            }

            var precondition = ContextKeyExpr.Deserialize(descriptor.Precondition);
            var capturedCommand = command;
            cmds.Add(new PlatformCommand(
                descriptor.Id,
                (accessor, args) => RunCommand(accessor, capturedCommand, precondition, args.Length > 0 ? args[0] : null)));

            foreach (var kb in descriptor.Keybindings)
            {
                rules.Add(new KeybindingRule
                {
                    Id = descriptor.Id,
                    Weight = kb.Weight,
                    When = ContextKeyExpr.Deserialize(kb.When),
                    Primary = kb.Primary,
                    Secondary = kb.Secondary,
                    Mac = ToPlatform(kb.Mac),
                    Win = ToPlatform(kb.Win),
                    Linux = ToPlatform(kb.Linux),
                    Args = kb.Args is null ? null : ParseArgs(kb.Args),
                });
            }
        }

        return new PrebuiltCoreTable(cmds.ToArray(), rules.ToArray());
    }

    private sealed class PrebuiltCoreTable(PlatformCommand[] commands, KeybindingRule[] rules)
    {
        private readonly SyncLock _gate = new();
        private readonly KeybindingItem[]?[] _itemsByOs = new KeybindingItem[]?[3];

        public PlatformCommand[] Commands { get; } = commands;

        public KeybindingRule[] Rules { get; } = rules;

        public KeybindingItem[] GetItemsForOS(OperatingSystemKind os)
        {
            var idx = os switch
            {
                OperatingSystemKind.Windows => 0,
                OperatingSystemKind.Macintosh => 1,
                _ => 2,
            };

            if (Volatile.Read(ref _itemsByOs[idx]) is { } cached)
            {
                return cached;
            }

            lock (_gate)
            {
                if (_itemsByOs[idx] is { } already)
                {
                    return already;
                }

                var items = new List<KeybindingItem>(Rules.Length);
                for (var i = 0; i < Rules.Length; i++)
                {
                    var rule = Rules[i];
                    var actualKb = KeybindingsRegistry.BindToPlatform(rule, os);
                    if (actualKb.Primary != 0)
                    {
                        var kk = Keybindings.DecodeKeybinding(actualKb.Primary, os);
                        if (kk is not null)
                        {
                            items.Add(new KeybindingItem
                            {
                                Keybinding = kk,
                                Command = rule.Id,
                                CommandArgs = rule.Args,
                                When = rule.When,
                                Weight1 = rule.Weight,
                                Weight2 = 0,
                                ExtensionId = null,
                                IsBuiltinExtension = false,
                                SystemWide = rule.SystemWide,
                            });
                        }
                    }

                    if (actualKb.Secondary is { } secondary)
                    {
                        for (var s = 0; s < secondary.Count; s++)
                        {
                            var kk = Keybindings.DecodeKeybinding(secondary[s], os);
                            if (kk is not null)
                            {
                                items.Add(new KeybindingItem
                                {
                                    Keybinding = kk,
                                    Command = rule.Id,
                                    CommandArgs = rule.Args,
                                    When = rule.When,
                                    Weight1 = rule.Weight,
                                    Weight2 = -s - 1,
                                    ExtensionId = null,
                                    IsBuiltinExtension = false,
                                    SystemWide = rule.SystemWide,
                                });
                            }
                        }
                    }
                }

                var built = items.ToArray();
                Volatile.Write(ref _itemsByOs[idx], built);
                return built;
            }
        }
    }

    // EditorCommand.runCommand: the focused editor, else the active one; nothing when there is none.
    private static object? RunCommand(IServicesAccessor accessor, ICoreCommand command, ContextKeyExpression? precondition, object? args)
    {
        var codeEditorService = accessor.Get<ICodeEditorService>();
        var editor = codeEditorService.GetFocusedCodeEditor() ?? codeEditorService.GetActiveCodeEditor();
        if (editor is null)
        {
            // well, at least we tried...
            return null;
        }

        if (editor is IContextKeyServiceProvider provider && !provider.ContextKeyService.ContextMatchesRules(precondition))
        {
            // precondition does not hold
            return null;
        }

        return command.Run(editor, args);
    }

    private static PlatformKeybindings? ToPlatform(CoreCommandPlatformKeybinding? keybinding) =>
        keybinding is null ? null : new PlatformKeybindings { Primary = keybinding.Primary, Secondary = keybinding.Secondary };

    private static JsonElement ParseArgs(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private sealed class Registrations(List<IDisposable> registrations) : IDisposable
    {
        public void Dispose()
        {
            for (var i = registrations.Count - 1; i >= 0; i--)
            {
                registrations[i].Dispose();
            }

            registrations.Clear();
        }
    }
}
