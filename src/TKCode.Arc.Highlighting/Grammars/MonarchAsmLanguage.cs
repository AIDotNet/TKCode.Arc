using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Standalone.Monarch;
using static TKCode.Arc.Editor.Standalone.Monarch.MonarchBuilder;

namespace TKCode.Arc;

/// <summary>
/// x86 and x86-64 assembly in Intel (NASM, MASM) and AT&amp;T (GAS) syntax: the first word of a line (or after its
/// label) is the mnemonic or directive, as a keyword; labels are functions, registers types, numbers in every radix
/// notation, strings and comments.
/// </summary>
internal static class MonarchAsmLanguage
{
    public const string Id = "x86asm";

    private const string DataDirectives =
        "db|dw|dd|dq|dt|do|dy|dz|resb|resw|resd|resq|rest|reso|resy|resz|equ|times|byte|word|dword|qword|proc|endp|macro|struc|segment|ends";

    public static BuiltInLanguage Definition { get; } = new(
        new LanguageExtensionPoint(Id)
        {
            Extensions = [".asm", ".nasm", ".s", ".S", ".inc"],
            Aliases = ["x86 Assembly", "x86asm", "asm", "nasm", "x86", "assembly"],
        },
        static () => new LanguageConfiguration
        {
            Comments = new CommentRule { LineComment = ";" },
            Brackets = [("[", "]"), ("(", ")")],
        },
        CreateMonarchLanguage);

    private static MonarchLanguage CreateMonarchLanguage() =>
        new()
        {
            DefaultToken = "",
            TokenPostfix = ".asm",
            IgnoreCase = true,
            Attributes = new MonarchAttributes
            {
                ["registers"] = MonarchValue.StringArray(Registers()),
                ["directives"] = Words(
                    "section segment global globl extern bits use16 use32 use64 org align alignb times equ db dw dd dq " +
                    "dt do dy dz resb resw resd resq rest reso resy resz incbin default cpu struc endstruc istruc iend at " +
                    "macro endmacro proc endp end ends assume byte word dword qword tword oword yword zword ptr offset " +
                    "near far short rel abs .text .data .bss .rodata .section .globl .global .extern .byte .word .short " +
                    ".long .int .quad .octa .ascii .asciz .string .align .balign .p2align .equ .set .type .size .file " +
                    ".intel_syntax .att_syntax .code16 .code32 .code64 .zero .skip .space .fill .comm .lcomm .macro .endm " +
                    ".if .ifdef .ifndef .else .endif .include .weak .hidden .local .ident .cfi_startproc .cfi_endproc"),
            },
            Tokenizer = new MonarchStates
            {
                ["root"] =
                [
                    Include("@comments"),
                    R("^\\s*%\\w+", "keyword"),
                    R("^(\\s*)([A-Za-z_.$@?][\\w.$@?]*)(:)", Groups("", "function", Token("delimiter", next: "@mnemonic"))),
                    R("^(\\s*)([A-Za-z_.$@?][\\w.$@?]*)(?=\\s+(?:" + DataDirectives + ")\\b)", Groups("", "function")),
                    R("^(\\s*)([A-Za-z.][\\w.]*)", Groups("", Cases(
                        ("@registers", "type"),
                        ("@default", "keyword")))),
                    Include("@operands"),
                ],
                // The word after a label on the same line.
                ["mnemonic"] =
                [
                    R("[ \\t]+", ""),
                    R("[A-Za-z.][\\w.]*", Cases(
                        ("@registers", Token("type", next: "@pop")),
                        ("@default", Token("keyword", next: "@pop")))),
                    R("", "", "@pop"),
                ],
                ["operands"] =
                [
                    R("\\s+", ""),
                    Include("@comments"),
                    R("(%)([A-Za-z]\\w*)", Groups("type", Cases(("@registers", "type"), ("@default", "")))),
                    R("\\$?0[xX][0-9a-fA-F_]+", "number"),
                    R("\\$?[0-9][0-9a-fA-F_]*[hH](?![\\w])", "number"),
                    R("[01_]+[bB](?![\\w])", "number"),
                    R("\\$?-?\\d+(?:\\.\\d+)?", "number"),
                    R("\"(?:[^\"\\\\]|\\\\.)*\"|'(?:[^'\\\\]|\\\\.)*'|`[^`]*`", "string"),
                    R("[A-Za-z_.$@?][\\w.$@?]*", Cases(
                        ("@registers", "type"),
                        ("@directives", "keyword"),
                        ("@default", "identifier"))),
                    R("[\\[\\](),:+\\-*/<>&|^~!=]+", "delimiter"),
                ],
                ["comments"] =
                [
                    R(";.*$", "comment"),
                    R("#.*$", "comment"),
                    R("//.*$", "comment"),
                    R("/\\*", "comment", "@blockComment"),
                ],
                ["blockComment"] =
                [
                    R("[^*/]+", "comment"),
                    R("\\*/", "comment", "@pop"),
                    R("[*/]", "comment"),
                ],
            },
        };

    private static string[] Registers()
    {
        var registers = new List<string>
        {
            "rax", "rbx", "rcx", "rdx", "rsi", "rdi", "rbp", "rsp", "rip", "eax", "ebx", "ecx", "edx", "esi", "edi", "ebp",
            "esp", "eip", "ax", "bx", "cx", "dx", "si", "di", "bp", "sp", "ip", "al", "ah", "bl", "bh", "cl", "ch", "dl",
            "dh", "sil", "dil", "bpl", "spl", "cs", "ds", "es", "fs", "gs", "ss", "rflags", "eflags", "flags",
        };
        for (var i = 8; i < 16; i++)
        {
            registers.AddRange([$"r{i}", $"r{i}d", $"r{i}w", $"r{i}b"]);
        }
        for (var i = 0; i < 8; i++)
        {
            registers.AddRange([$"st{i}", $"mm{i}", $"cr{i}", $"dr{i}", $"k{i}"]);
        }
        for (var i = 0; i < 32; i++)
        {
            registers.AddRange([$"xmm{i}", $"ymm{i}", $"zmm{i}"]);
        }
        return [.. registers];
    }
}
