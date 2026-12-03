using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Standalone.Monarch;
using static TKCode.Arc.Editor.Standalone.Monarch.MonarchBuilder;

namespace TKCode.Arc;

/// <summary>
/// Log output: timestamps, numbers and identifiers as numbers, levels by severity (errors as tags, warnings as types,
/// information as keywords, debug and trace as comments), exception names as types, quoted text and URLs as strings.
/// </summary>
internal static class MonarchLogLanguage
{
    public const string Id = "log";

    public static BuiltInLanguage Definition { get; } = new(
        new LanguageExtensionPoint(Id)
        {
            Extensions = [".log"],
            Aliases = ["Log", "log"],
        },
        static () => new LanguageConfiguration(),
        CreateMonarchLanguage);

    private static MonarchLanguage CreateMonarchLanguage() =>
        new()
        {
            DefaultToken = "",
            TokenPostfix = ".log",
            Attributes = new MonarchAttributes
            {
                ["errors"] = Words(
                    "ERROR ERR FATAL FAIL FAILED FAILURE CRITICAL CRIT EMERG EMERGENCY ALERT SEVERE PANIC " +
                    "Error Fatal Fail Failed Failure Critical Severe Panic error fatal fail failed failure critical panic"),
                ["warnings"] = Words("WARN WARNING Warn Warning warn warning"),
                ["infos"] = Words("INFO INFORMATION NOTICE Info Information Notice info notice"),
                ["debugs"] = Words("DEBUG TRACE VERBOSE FINE FINER FINEST Debug Trace Verbose debug trace verbose"),
                ["constants"] = Words("true false null nil none True False None NULL"),
            },
            Tokenizer = new MonarchStates
            {
                ["root"] =
                [
                    R("\\d{4}-\\d{2}-\\d{2}(?:[T ]\\d{2}:\\d{2}(?::\\d{2}(?:[.,]\\d+)?)?(?:Z|[+\\-]\\d{2}:?\\d{2})?)?", "number"),
                    R("\\d{1,2}:\\d{2}:\\d{2}(?:[.,]\\d+)?", "number"),
                    R("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", "number"),
                    R("0[xX][0-9a-fA-F]+", "number"),
                    R("\\d+(?:\\.\\d+)*\\b", "number"),
                    R("(?:https?|ftp|file|wss?)://[^\\s\"'<>()\\[\\]]+", "string"),
                    R("\"[^\"]*\"", "string"),
                    R("[A-Za-z_][\\w$]*(?:\\.[A-Za-z_][\\w$]*)*(?:Exception|Error)\\b", "type"),
                    R("[A-Za-z_][\\w$]*", Cases(
                        ("@errors", "tag"),
                        ("@warnings", "type"),
                        ("@infos", "keyword"),
                        ("@debugs", "comment"),
                        ("@constants", "keyword"),
                        ("@default", ""))),
                    R("[^\\w\"]+", ""),
                ],
            },
        };
}
