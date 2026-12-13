// Ported from vscode (src/vs/editor/common/model/bracketPairsTextModelPart/bracketPairsTree/tokenizer.ts, commit
// b57d5c9e), MIT license.
//
// Differences: the bracket regular expressions are .NET Regex (ECMAScript, IgnoreCase), matched on the token's slice of
// the line with Regex.Match(line, start, length) instead of on a substring; Token is the tokenizer's token (code that
// also imports TKCode.Arc.Editor.Languages, which has a Token of its own, aliases it); ITokenizerSource.tokenization
// is the GetLineTokens method.

using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Tokens;
using static TKCode.Arc.Editor.Model.BracketPairs.LengthHelpers;

namespace TKCode.Arc.Editor.Model.BracketPairs;

/// <summary>Immutable flyweight pool of short <see cref="Token"/> / <see cref="TextAstNode"/> leaves.</summary>
internal static class TextTokenCache
{
    private static readonly Token[] s_line0 = CreateTable(0, 128);
    private static readonly Token[] s_line1 = CreateTable(1, 128);
    private static readonly Token[] s_line2 = CreateTable(2, 64);
    private static readonly Token[] s_line3 = CreateTable(3, 32);

    private static Token[] CreateTable(int lineCount, int count)
    {
        var empty = SmallImmutableSet<int>.GetEmpty();
        var arr = new Token[count];
        for (var col = 0; col < count; col++)
        {
            var len = ToLength(lineCount, col);
            arr[col] = new Token(len, TokenKind.Text, -1, empty, new TextAstNode(len));
        }

        return arr;
    }

    public static Token Get(int lineCount, int columnCount)
    {
        if (lineCount == 0 && (uint)columnCount < (uint)s_line0.Length)
        {
            return s_line0[columnCount];
        }

        if (lineCount == 1 && (uint)columnCount < (uint)s_line1.Length)
        {
            return s_line1[columnCount];
        }

        if (lineCount == 2 && (uint)columnCount < (uint)s_line2.Length)
        {
            return s_line2[columnCount];
        }

        if (lineCount == 3 && (uint)columnCount < (uint)s_line3.Length)
        {
            return s_line3[columnCount];
        }

        var len = ToLength(lineCount, columnCount);
        return new Token(len, TokenKind.Text, -1, SmallImmutableSet<int>.GetEmpty(), new TextAstNode(len));
    }
}

internal interface ITokenizer
{
    Length Offset { get; }

    Length Length { get; }

    Token? Read();

    Token? Peek();

    void Skip(Length length);

    string GetText();
}

internal enum TokenKind
{
    Text = 0,
    OpeningBracket = 1,
    ClosingBracket = 2,
}

/// <summary>A token of the bracket pair tokenizer: text or a bracket.</summary>
internal sealed class Token(Length length, TokenKind kind, int bracketId, SmallImmutableSet<int> bracketIds, AstNode? astNode)
{
    public Length Length { get; } = length;

    public TokenKind Kind { get; } = kind;

    /// <summary>
    /// If this token is an opening bracket, this is the id of the opening bracket. If this token is a closing bracket,
    /// this is the id of the first opening bracket that is closed by this bracket. Otherwise, it is -1.
    /// </summary>
    public int BracketId { get; } = bracketId;

    /// <summary>
    /// If this token is an opening bracket, this just contains <c>bracketId</c>. If this token is a closing bracket,
    /// this lists all opening bracket ids, that it closes. Otherwise, it is empty.
    /// </summary>
    public SmallImmutableSet<int> BracketIds { get; } = bracketIds;

    /// <summary>A <see cref="BracketAstNode"/> or a <see cref="TextAstNode"/>.</summary>
    public AstNode? AstNode { get; } = astNode;
}

/// <summary>What the tokenizer reads: a model's text and tokens.</summary>
internal interface ITokenizerSource
{
    string GetValue();

    int GetLineCount();

    int GetLineLength(int lineNumber);

    LineTokens GetLineTokens(int lineNumber);
}

internal sealed class TextBufferTokenizer : ITokenizer
{
    private readonly ITokenizerSource _textModel;
    private readonly int _textBufferLineCount;
    private readonly int _textBufferLastLineLength;
    private readonly NonPeekableTextBufferTokenizer _reader;
    private bool _didPeek;
    private Token? _peeked;

    public TextBufferTokenizer(ITokenizerSource textModel, LanguageAgnosticBracketTokens bracketTokens)
    {
        _textModel = textModel;
        _reader = new NonPeekableTextBufferTokenizer(textModel, bracketTokens);
        Offset = Length.Zero;
        _textBufferLineCount = textModel.GetLineCount();
        _textBufferLastLineLength = textModel.GetLineLength(_textBufferLineCount);
    }

    public Length Offset { get; private set; }

    public Length Length => ToLength(_textBufferLineCount - 1, _textBufferLastLineLength);

    public string GetText() => _textModel.GetValue();

    public void Skip(Length length)
    {
        _didPeek = false;
        Offset = LengthAdd(Offset, length);
        var obj = LengthToObj(Offset);
        _reader.SetPosition(obj.LineCount, obj.ColumnCount);
    }

    public Token? Read()
    {
        Token? token;
        if (_peeked is not null)
        {
            _didPeek = false;
            token = _peeked;
        }
        else
        {
            token = _reader.Read();
        }

        if (token is not null)
        {
            Offset = LengthAdd(Offset, token.Length);
        }

        return token;
    }

    public Token? Peek()
    {
        if (!_didPeek)
        {
            _peeked = _reader.Read();
            _didPeek = true;
        }

        return _peeked;
    }
}

/// <summary>Does not support peek.</summary>
internal sealed class NonPeekableTextBufferTokenizer(ITokenizerSource textModel, LanguageAgnosticBracketTokens bracketTokens)
{
    private readonly int _textBufferLineCount = textModel.GetLineCount();
    private readonly int _textBufferLastLineLength = textModel.GetLineLength(textModel.GetLineCount());

    private int _lineIdx;
    private string? _line;
    private int _lineCharOffset;
    private LineTokens? _lineTokens;
    private int _lineTokenOffset;
    private LanguageId _cachedLanguageId = LanguageId.Null;
    private BracketTokens? _cachedBracketTokens;

    /// <summary>Must be a zero line token. The end of the document cannot be peeked.</summary>
    private Token? _peekedToken;

    public void SetPosition(int lineIdx, int column)
    {
        // We must not jump into a token!
        if (lineIdx == _lineIdx)
        {
            _lineCharOffset = column;
            if (_line is not null)
            {
                _lineTokenOffset = _lineCharOffset == 0 ? 0 : _lineTokens!.FindTokenIndexAtOffset(_lineCharOffset);
            }
        }
        else
        {
            _lineIdx = lineIdx;
            _lineCharOffset = column;
            _line = null;
        }

        _peekedToken = null;
    }

    public Token? Read()
    {
        if (_peekedToken is not null)
        {
            var token = _peekedToken;
            _peekedToken = null;
            _lineCharOffset += LengthGetColumnCountIfZeroLineCount(token.Length);
            return token;
        }

        if (_lineIdx > _textBufferLineCount - 1 || (_lineIdx == _textBufferLineCount - 1 && _lineCharOffset >= _textBufferLastLineLength))
        {
            // We are after the end
            return null;
        }

        if (_line is null)
        {
            _lineTokens = textModel.GetLineTokens(_lineIdx + 1);
            _line = _lineTokens.GetLineContent();
            _lineTokenOffset = _lineCharOffset == 0 ? 0 : _lineTokens.FindTokenIndexAtOffset(_lineCharOffset);
        }

        var startLineIdx = _lineIdx;
        var startLineCharOffset = _lineCharOffset;

        // limits the length of text tokens.
        // If text tokens get too long, incremental updates will be slow
        var lengthHeuristic = 0;
        while (true)
        {
            var lineTokens = _lineTokens!;
            var tokenCount = lineTokens.GetCount();

            Token? peekedBracketToken = null;

            if (_lineTokenOffset < tokenCount)
            {
                var tokenMetadata = lineTokens.GetMetadata(_lineTokenOffset);
                while (_lineTokenOffset + 1 < tokenCount && tokenMetadata == lineTokens.GetMetadata(_lineTokenOffset + 1))
                {
                    // Skip tokens that are identical.
                    // Sometimes, (bracket) identifiers are split up into multiple tokens.
                    _lineTokenOffset++;
                }

                var isOther = TokenMetadata.GetTokenType(tokenMetadata) == StandardTokenType.Other;
                var containsBracketType = TokenMetadata.ContainsBalancedBrackets(tokenMetadata);

                var endOffset = lineTokens.GetEndOffset(_lineTokenOffset);
                // Is there a bracket token next? Only consume text.
                if (containsBracketType && isOther && _lineCharOffset < endOffset)
                {
                    var encodedLanguageId = TokenMetadata.GetLanguageId(tokenMetadata);
                    var brackets = _cachedBracketTokens;
                    if (brackets is null || encodedLanguageId != _cachedLanguageId)
                    {
                        var languageId = lineTokens.LanguageIdCodec.DecodeLanguageId(encodedLanguageId);
                        brackets = bracketTokens.GetSingleLanguageBracketTokens(languageId);
                        _cachedLanguageId = encodedLanguageId;
                        _cachedBracketTokens = brackets;
                    }

                    if (brackets.TryFindNextBracket(_line!.AsSpan(_lineCharOffset, endOffset - _lineCharOffset), out var relativeIndex, out var foundToken))
                    {
                        peekedBracketToken = foundToken;
                        // Consume leading text of the token
                        _lineCharOffset += relativeIndex;
                    }
                }

                lengthHeuristic += endOffset - _lineCharOffset;

                if (peekedBracketToken is not null)
                {
                    // Don't skip the entire token, as a single token could contain multiple brackets.

                    if (startLineIdx != _lineIdx || startLineCharOffset != _lineCharOffset)
                    {
                        // There is text before the bracket
                        _peekedToken = peekedBracketToken;
                        break;
                    }

                    // Consume the peeked token
                    _lineCharOffset += LengthGetColumnCountIfZeroLineCount(peekedBracketToken.Length);
                    return peekedBracketToken;
                }

                // Skip the entire token, as the token contains no brackets at all.
                _lineTokenOffset++;
                _lineCharOffset = endOffset;
            }
            else
            {
                if (_lineIdx == _textBufferLineCount - 1)
                {
                    break;
                }

                _lineIdx++;
                _lineTokens = textModel.GetLineTokens(_lineIdx + 1);
                _lineTokenOffset = 0;
                _line = _lineTokens.GetLineContent();
                _lineCharOffset = 0;

                lengthHeuristic += 33; // max 1000/33 = 30 lines
                // This limits the amount of work to recompute min-indentation

                if (lengthHeuristic > 1000)
                {
                    // only break (automatically) at the end of line.
                    break;
                }
            }

            if (lengthHeuristic > 1500)
            {
                // Eventually break regardless of the line length so that
                // very long lines do not cause bad performance.
                // This effective limits max indentation to 500, as
                // indentation is not computed across multiple text nodes.
                break;
            }
        }

        // If a token contains some proper indentation, it also contains \n{INDENTATION+}(?!{INDENTATION}),
        // unless the line is too long.
        // Thus, the min indentation of the document is the minimum min indentation of every text node.
        var deltaLines = _lineIdx - startLineIdx;
        var colCount = deltaLines != 0 ? _lineCharOffset : _lineCharOffset - startLineCharOffset;
        return TextTokenCache.Get(deltaLines, colCount);
    }
}

internal sealed class FastTokenizer : ITokenizer
{
    private readonly TextModel? _textModel;
    private readonly string? _text;
    private readonly List<Token> _tokens;
    private int _idx;

    public FastTokenizer(TextModel textModel, BracketTokens brackets)
    {
        _textModel = textModel;
        var tokens = new List<Token>();
        var lineCount = textModel.GetLineCount();
        var lastTokenEndLine = 0;
        var lastTokenEndOffset = 0;

        if (!brackets.IsEmpty)
        {
            for (var lineNumber = 1; lineNumber <= lineCount; lineNumber++)
            {
                var lineSpan = textModel.GetLineContentSpan(lineNumber);
                var curLine = lineNumber - 1;
                var pos = 0;
                while (pos < lineSpan.Length && brackets.TryFindNextBracket(lineSpan.Slice(pos), out var relativeIndex, out var foundToken))
                {
                    var curOffset = pos + relativeIndex;
                    if (lastTokenEndLine != curLine || lastTokenEndOffset != curOffset)
                    {
                        var deltaLines = curLine - lastTokenEndLine;
                        var colCount = deltaLines == 0 ? curOffset - lastTokenEndOffset : curOffset;
                        tokens.Add(TextTokenCache.Get(deltaLines, colCount));
                    }

                    tokens.Add(foundToken!);
                    pos = curOffset + LengthGetColumnCountIfZeroLineCount(foundToken!.Length);
                    lastTokenEndOffset = pos;
                    lastTokenEndLine = curLine;
                }
            }
        }

        var lastLine = lineCount - 1;
        var lastLineLength = textModel.GetLineLength(lineCount);
        if (lastTokenEndLine != lastLine || lastTokenEndOffset != lastLineLength)
        {
            var deltaLines = lastLine - lastTokenEndLine;
            var colCount = deltaLines == 0 ? lastLineLength - lastTokenEndOffset : lastLineLength;
            tokens.Add(TextTokenCache.Get(deltaLines, colCount));
        }

        Length = ToLength(lastLine, lastLineLength);
        _tokens = tokens;
    }

    public FastTokenizer(string text, BracketTokens brackets)
    {
        _text = text;
        var regExpStr = brackets.GetRegExpStr();
        var regexp = regExpStr is not null ? BracketTokens.CreateRegex(regExpStr + "|\n") : null;

        var tokens = new List<Token>();

        var curLineCount = 0;
        var lastLineBreakOffset = 0;

        var lastTokenEndOffset = 0;
        var lastTokenEndLine = 0;

        if (regexp is not null)
        {
            // If a token contains indentation, it also contains \n{INDENTATION+}(?!{INDENTATION})
            var span = text.AsSpan();
            foreach (var match in regexp.EnumerateMatches(span))
            {
                var curOffset = match.Index;
                var valueSpan = span.Slice(curOffset, match.Length);
                if (valueSpan.Length == 1 && valueSpan[0] == '\n')
                {
                    curLineCount++;
                    lastLineBreakOffset = curOffset + 1;
                }
                else
                {
                    if (lastTokenEndOffset != curOffset)
                    {
                        var deltaLines = curLineCount - lastTokenEndLine;
                        var colCount = deltaLines == 0 ? curOffset - lastTokenEndOffset : curOffset - lastLineBreakOffset;
                        tokens.Add(TextTokenCache.Get(deltaLines, colCount));
                    }

                    // value is matched by regexp, so the token must exist
                    tokens.Add(brackets.GetToken(valueSpan)!);

                    lastTokenEndOffset = curOffset + valueSpan.Length;
                    lastTokenEndLine = curLineCount;
                }
            }
        }

        var offset = text.Length;

        if (lastTokenEndOffset != offset)
        {
            var deltaLines = curLineCount - lastTokenEndLine;
            var colCount = deltaLines == 0 ? offset - lastTokenEndOffset : offset - lastLineBreakOffset;
            tokens.Add(TextTokenCache.Get(deltaLines, colCount));
        }

        Length = ToLength(curLineCount, offset - lastLineBreakOffset);
        _tokens = tokens;
    }

    public Length Offset => Length.Zero;

    public Length Length { get; }

    public Token? Read() => _idx < _tokens.Count ? _tokens[_idx++] : null;

    public Token? Peek() => _idx < _tokens.Count ? _tokens[_idx] : null;

    public void Skip(Length length) => throw new NotSupportedException();

    public string GetText() => _text ?? _textModel!.GetValue();
}
