// Ported from vscode (src/vs/editor/common/model/textModelTokens.ts, commit b57d5c9e), MIT license.
//
// Differences from upstream:
//  - the states are IState throughout (upstream is generic in TState extends IState, and always uses IState);
//  - the text model is the TextModel (upstream's ITextModel);
//  - DefaultBackgroundTokenizer runs through the model's IdleScheduler (Core/IdleScheduler.cs) where upstream calls
//    runWhenGlobalIdle, setTimeout0, Date.now and StopWatch; like upstream it runs on the model's owning thread;
//  - getFirstInvalidEndStateLineNumberOrMax answers int.MaxValue where upstream answers Number.MAX_SAFE_INTEGER;
//  - safeTokenize reports a tokenizer's exception to UnexpectedErrors (upstream's onUnexpectedError) and falls back to
//    the null tokenizer, as upstream; a tokenizer that returns null tokens gets the null tokenizer's as well (upstream
//    would fail in convertToEndOffset).

using System.Runtime.InteropServices;
using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Standalone.Monarch;
using TKCode.Arc.Editor.Tokens;

namespace TKCode.Arc.Editor.Model;

/// <summary>A tokenizer with the end state of each line.</summary>
internal class TokenizerWithStateStore
{
    private readonly IState _initialState;

    public TokenizerWithStateStore(int lineCount, ITokenizationSupport tokenizationSupport)
    {
        TokenizationSupport = tokenizationSupport;
        _initialState = TokenizationSupport.GetInitialState();
        Store = new TrackingTokenizationStateStore(lineCount);
    }

    public ITokenizationSupport TokenizationSupport { get; }

    public TrackingTokenizationStateStore Store { get; }

    public IState? GetStartState(int lineNumber) => Store.GetStartState(lineNumber, _initialState);

    public (int LineNumber, IState StartState)? GetFirstInvalidLine() => Store.GetFirstInvalidLine(_initialState);
}

/// <summary>A tokenizer with the end state of each line, for the lines of a text model.</summary>
internal sealed class TokenizerWithStateStoreAndTextModel : TokenizerWithStateStore
{
    private const int CheapTokenizationLengthLimit = 2048;

    public TokenizerWithStateStoreAndTextModel(
        int lineCount,
        ITokenizationSupport tokenizationSupport,
        TextModel textModel,
        ILanguageIdCodec languageIdCodec)
        : base(lineCount, tokenizationSupport)
    {
        TextModel = textModel;
        LanguageIdCodec = languageIdCodec;
    }

    public TextModel TextModel { get; }

    public ILanguageIdCodec LanguageIdCodec { get; }

    /// <summary>
    /// Direct zero-array-allocation fast path for <see cref="MonarchTokenizer"/>: tokenizes invalid lines up to
    /// <paramref name="lineNumber"/> straight into <paramref name="tokenStore"/> and returns the changed line ranges.
    /// </summary>
    internal List<ModelTokensChangedRange> UpdateTokensUntilLineDirect(ContiguousTokensStore tokenStore, int lineNumber)
    {
        var changedRanges = new List<ModelTokensChangedRange>();
        if (TokenizationSupport is not MonarchTokenizer monarch)
        {
            var builder = new ContiguousMultilineTokensBuilder();
            UpdateTokensUntilLine(builder, lineNumber);
            return tokenStore.SetMultilineTokens(builder.FinalizeTokens(), TextModel);
        }

        var encodedLanguageId = LanguageIdCodec.EncodeLanguageId(TextModel.GetLanguageId());
        var lineCount = TextModel.GetLineCount();
        var limit = Math.Min(lineNumber, lineCount);
        tokenStore.EnsureCapacity(limit);
        Store.EnsureCapacity(limit + 1);
        var scratch = new List<uint>(64);

        while (true)
        {
            var first = GetFirstInvalidLine();
            if (first is not { } line || line.LineNumber > limit)
            {
                break;
            }

            var curLine = line.LineNumber;
            var startState = line.StartState;
            var minChanged = 0;
            var maxChanged = 0;
            var hasChange = false;

            while (curLine <= limit)
            {
                var text = TextModel.GetLineContent(curLine);
                IState endState;
                try
                {
                    endState = monarch.TokenizeEncodedInto(text, true, startState, scratch);
                }
                catch (Exception e)
                {
                    UnexpectedErrors.Report(e);
                    scratch.Clear();
                    var fallback = NullTokenize.TokenizeEncoded(encodedLanguageId, startState);
                    scratch.AddRange(fallback.Tokens);
                    endState = fallback.EndState;
                }

                var span = CollectionsMarshal.AsSpan(scratch);
                ConvertToEndOffsetInPlace(span, text.Length);

                if (hasChange)
                {
                    tokenStore.SetTokensSpan(encodedLanguageId, curLine - 1, text.Length, span, checkEquality: false);
                    maxChanged = curLine;
                }
                else if (tokenStore.SetTokensSpan(encodedLanguageId, curLine - 1, text.Length, span, checkEquality: true))
                {
                    hasChange = true;
                    minChanged = curLine;
                    maxChanged = curLine;
                }

                Store.SetEndState(curLine, endState);

                if (curLine >= limit)
                {
                    break;
                }

                var nextInvalid = Store.GetFirstInvalidEndStateLineNumber();
                if (nextInvalid != curLine + 1)
                {
                    break;
                }

                curLine++;
                startState = endState;
            }

            if (hasChange)
            {
                changedRanges.Add(new ModelTokensChangedRange(minChanged, maxChanged));
            }
        }

        return changedRanges;
    }

    /// <summary>
    /// Direct zero-array-allocation budget tokenization for <see cref="MonarchTokenizer"/> straight into
    /// <paramref name="tokenStore"/>.
    /// </summary>
    internal List<ModelTokensChangedRange> UpdateTokensForBudgetDirect(ContiguousTokensStore tokenStore, IdleStopWatch sw, double budgetMs)
    {
        var changedRanges = new List<ModelTokensChangedRange>();
        if (TokenizationSupport is not MonarchTokenizer monarch)
        {
            var builder = new ContiguousMultilineTokensBuilder();
            UpdateTokensForBudget(builder, sw, budgetMs);
            return tokenStore.SetMultilineTokens(builder.FinalizeTokens(), TextModel);
        }

        var encodedLanguageId = LanguageIdCodec.EncodeLanguageId(TextModel.GetLanguageId());
        var lineCount = TextModel.GetLineCount();
        var scratch = new List<uint>(64);

        while (!Store.AllStatesValid() && sw.Elapsed() <= budgetMs)
        {
            var first = GetFirstInvalidLine();
            if (first is not { } line)
            {
                break;
            }

            var curLine = line.LineNumber;
            var startState = line.StartState;
            var minChanged = 0;
            var maxChanged = 0;
            var hasChange = false;

            while (curLine <= lineCount)
            {
                var text = TextModel.GetLineContent(curLine);
                IState endState;
                try
                {
                    endState = monarch.TokenizeEncodedInto(text, true, startState, scratch);
                }
                catch (Exception e)
                {
                    UnexpectedErrors.Report(e);
                    scratch.Clear();
                    var fallback = NullTokenize.TokenizeEncoded(encodedLanguageId, startState);
                    scratch.AddRange(fallback.Tokens);
                    endState = fallback.EndState;
                }

                var span = CollectionsMarshal.AsSpan(scratch);
                ConvertToEndOffsetInPlace(span, text.Length);

                if (hasChange)
                {
                    tokenStore.SetTokensSpan(encodedLanguageId, curLine - 1, text.Length, span, checkEquality: false);
                    maxChanged = curLine;
                }
                else if (tokenStore.SetTokensSpan(encodedLanguageId, curLine - 1, text.Length, span, checkEquality: true))
                {
                    hasChange = true;
                    minChanged = curLine;
                    maxChanged = curLine;
                }

                Store.SetEndState(curLine, endState);

                if (curLine >= lineCount || sw.Elapsed() > budgetMs)
                {
                    break;
                }

                var nextInvalid = Store.GetFirstInvalidEndStateLineNumber();
                if (nextInvalid != curLine + 1)
                {
                    break;
                }

                curLine++;
                startState = endState;
            }

            if (hasChange)
            {
                changedRanges.Add(new ModelTokensChangedRange(minChanged, maxChanged));
            }
        }

        return changedRanges;
    }

    private static void ConvertToEndOffsetInPlace(Span<uint> tokens, int lineTextLength)
    {
        var tokenCount = tokens.Length >> 1;
        if (tokenCount == 0)
        {
            return;
        }

        var lastTokenIndex = tokenCount - 1;
        for (var tokenIndex = 0; tokenIndex < lastTokenIndex; tokenIndex++)
        {
            tokens[tokenIndex << 1] = tokens[(tokenIndex + 1) << 1];
        }

        tokens[lastTokenIndex << 1] = (uint)lineTextLength;
    }

    /// <summary>Tokenizes the invalid lines up to <paramref name="lineNumber"/>, adding their tokens to the builder.</summary>
    public void UpdateTokensUntilLine(ContiguousMultilineTokensBuilder builder, int lineNumber)
    {
        var languageId = TextModel.GetLanguageId();

        while (true)
        {
            var lineToTokenize = GetFirstInvalidLine();
            if (lineToTokenize is not { } line || line.LineNumber > lineNumber)
            {
                break;
            }

            var text = TextModel.GetLineContent(line.LineNumber);

            var r = SafeTokenize(LanguageIdCodec, languageId, TokenizationSupport, text, true, line.StartState);
            builder.Add(line.LineNumber, r.Tokens);
            Store.SetEndState(line.LineNumber, r.EndState);
        }
    }

    /// <summary>
    /// Tokenizes contiguous invalid lines until <paramref name="budgetMs"/> expires, keeping the current state in a
    /// local variable instead of re-querying the invalid-range queue on every line.
    /// </summary>
    internal int UpdateTokensForBudget(ContiguousMultilineTokensBuilder builder, IdleStopWatch sw, double budgetMs)
    {
        var languageId = TextModel.GetLanguageId();
        var lineCount = TextModel.GetLineCount();
        var lastTokenizedLine = 0;

        while (!Store.AllStatesValid() && sw.Elapsed() <= budgetMs)
        {
            var first = GetFirstInvalidLine();
            if (first is not { } line)
            {
                break;
            }

            var curLine = line.LineNumber;
            var startState = line.StartState;
            while (curLine <= lineCount)
            {
                var text = TextModel.GetLineContent(curLine);
                var r = SafeTokenize(LanguageIdCodec, languageId, TokenizationSupport, text, true, startState);
                builder.Add(curLine, r.Tokens);
                Store.SetEndState(curLine, r.EndState);
                lastTokenizedLine = curLine;

                if (curLine >= lineCount || sw.Elapsed() > budgetMs)
                {
                    break;
                }

                var nextInvalid = Store.GetFirstInvalidEndStateLineNumber();
                if (nextInvalid != curLine + 1)
                {
                    break;
                }

                curLine++;
                startState = r.EndState;
            }
        }

        return lastTokenizedLine;
    }

    /// <summary>Assumes state is up to date.</summary>
    public StandardTokenType GetTokenTypeIfInsertingCharacter(TextPosition position, string character)
    {
        // TODO@hediet: use tokenizeLineWithEdit
        var lineStartState = GetStartState(position.LineNumber);
        if (lineStartState is null)
        {
            return StandardTokenType.Other;
        }

        var languageId = TextModel.GetLanguageId();
        var lineContent = TextModel.GetLineContent(position.LineNumber);

        // Create the text as if `character` was inserted
        var text = lineContent.Substring(0, position.Column - 1) + character + lineContent.Substring(position.Column - 1);

        var r = SafeTokenize(LanguageIdCodec, languageId, TokenizationSupport, text, true, lineStartState);
        var lineTokens = new LineTokens(r.Tokens, text, LanguageIdCodec);
        if (lineTokens.GetCount() == 0)
        {
            return StandardTokenType.Other;
        }

        var tokenIndex = lineTokens.FindTokenIndexAtOffset(position.Column - 1);
        return lineTokens.GetStandardTokenType(tokenIndex);
    }

    /// <summary>Assumes state is up to date.</summary>
    public IReadOnlyList<LineTokens>? TokenizeLinesAt(int lineNumber, IReadOnlyList<string> lines)
    {
        var lineStartState = GetStartState(lineNumber);
        if (lineStartState is null)
        {
            return null;
        }

        var languageId = TextModel.GetLanguageId();
        var result = new List<LineTokens>();

        var state = lineStartState;
        foreach (var line in lines)
        {
            var r = SafeTokenize(LanguageIdCodec, languageId, TokenizationSupport, line, true, state);
            result.Add(new LineTokens(r.Tokens, line, LanguageIdCodec));
            state = r.EndState;
        }

        return result;
    }

    public bool HasAccurateTokensForLine(int lineNumber)
    {
        var firstInvalidLineNumber = Store.GetFirstInvalidEndStateLineNumberOrMax();
        return lineNumber < firstInvalidLineNumber;
    }

    public bool IsCheapToTokenize(int lineNumber)
    {
        var firstInvalidLineNumber = Store.GetFirstInvalidEndStateLineNumberOrMax();
        if (lineNumber < firstInvalidLineNumber)
        {
            return true;
        }

        if (lineNumber == firstInvalidLineNumber && TextModel.GetLineLength(lineNumber) < CheapTokenizationLengthLimit)
        {
            return true;
        }

        return false;
    }

    /// <summary>The result is not cached.</summary>
    public bool TokenizeHeuristically(ContiguousMultilineTokensBuilder builder, int startLineNumber, int endLineNumber)
    {
        if (endLineNumber <= Store.GetFirstInvalidEndStateLineNumberOrMax())
        {
            // nothing to do
            return false;
        }

        if (startLineNumber <= Store.GetFirstInvalidEndStateLineNumberOrMax())
        {
            // tokenization has reached the viewport start...
            UpdateTokensUntilLine(builder, endLineNumber);
            return false;
        }

        var state = GuessStartState(startLineNumber);
        var languageId = TextModel.GetLanguageId();

        for (var lineNumber = startLineNumber; lineNumber <= endLineNumber; lineNumber++)
        {
            var text = TextModel.GetLineContent(lineNumber);
            var r = SafeTokenize(LanguageIdCodec, languageId, TokenizationSupport, text, true, state);
            builder.Add(lineNumber, r.Tokens);
            state = r.EndState;
        }

        return true;
    }

    private IState GuessStartState(int lineNumber)
    {
        var (likelyRelevantLines, initialState) = FindLikelyRelevantLines(TextModel, lineNumber, this);

        initialState ??= TokenizationSupport.GetInitialState();

        var languageId = TextModel.GetLanguageId();
        var state = initialState;
        foreach (var line in likelyRelevantLines)
        {
            var r = SafeTokenize(LanguageIdCodec, languageId, TokenizationSupport, line, false, state);
            state = r.EndState;
        }

        return state;
    }

    /// <summary>The lines above whose indentation is smaller (the likely enclosing blocks), and a state to start them in.</summary>
    public static (List<string> LikelyRelevantLines, IState? InitialState) FindLikelyRelevantLines(
        TextModel model,
        int lineNumber,
        TokenizerWithStateStore? store = null)
    {
        var nonWhitespaceColumn = model.GetLineFirstNonWhitespaceColumn(lineNumber);
        var likelyRelevantLines = new List<string>();
        IState? initialState = null;
        for (var i = lineNumber - 1; nonWhitespaceColumn > 1 && i >= 1; i--)
        {
            var newNonWhitespaceIndex = model.GetLineFirstNonWhitespaceColumn(i);
            // Ignore lines full of whitespace
            if (newNonWhitespaceIndex == 0)
            {
                continue;
            }

            if (newNonWhitespaceIndex < nonWhitespaceColumn)
            {
                likelyRelevantLines.Add(model.GetLineContent(i));
                nonWhitespaceColumn = newNonWhitespaceIndex;
                initialState = store?.GetStartState(i);
                if (initialState is not null)
                {
                    break;
                }
            }
        }

        likelyRelevantLines.Reverse();
        return (likelyRelevantLines, initialState);
    }

    internal static EncodedTokenizationResult SafeTokenize(
        ILanguageIdCodec languageIdCodec,
        string languageId,
        ITokenizationSupport? tokenizationSupport,
        string text,
        bool hasEOL,
        IState state)
    {
        EncodedTokenizationResult? r = null;

        if (tokenizationSupport is not null)
        {
            try
            {
                r = tokenizationSupport.TokenizeEncoded(text, hasEOL, state.Clone());
            }
            catch (Exception e)
            {
                UnexpectedErrors.Report(e);
            }
        }

        if (r?.Tokens is null)
        {
            r = NullTokenize.TokenizeEncoded(languageIdCodec.EncodeLanguageId(languageId), state);
        }

        LineTokens.ConvertToEndOffset(r.Tokens, text.Length);
        return r;
    }
}

/// <summary>
/// The end states of the lines and which of them are invalid. Invariant: if the text model is retokenized from line 1 to
/// <see cref="GetFirstInvalidEndStateLineNumber"/>() - 1, then the recomputed end state for line l will be equal to
/// <see cref="GetEndState"/>(l).
/// </summary>
internal sealed class TrackingTokenizationStateStore
{
    private readonly TokenizationStateStore _tokenizationStateStore = new();
    private readonly RangePriorityQueueImpl _invalidEndStatesLineNumbers = new();
    private int _lineCount;

    public TrackingTokenizationStateStore(int lineCount)
    {
        _lineCount = lineCount;
        _invalidEndStatesLineNumbers.AddRange(new OffsetRange(1, lineCount + 1));
    }

    public void EnsureCapacity(int lineCount) => _tokenizationStateStore.EnsureCapacity(lineCount);

    public IState? GetEndState(int lineNumber) => _tokenizationStateStore.GetEndState(lineNumber);

    /// <returns>If the end state has changed.</returns>
    public bool SetEndState(int lineNumber, IState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        _invalidEndStatesLineNumbers.Delete(lineNumber);
        var r = _tokenizationStateStore.SetEndState(lineNumber, state);
        if (r && lineNumber < _lineCount)
        {
            // because the state changed, we cannot trust the next state anymore and have to invalidate it.
            _invalidEndStatesLineNumbers.AddRange(new OffsetRange(lineNumber + 1, lineNumber + 2));
        }

        return r;
    }

    public void AcceptChange(LineRange range, int newLineCount)
    {
        _lineCount += newLineCount - range.Length;
        _tokenizationStateStore.AcceptChange(range, newLineCount);
        _invalidEndStatesLineNumbers.AddRangeAndResize(new OffsetRange(range.StartLineNumber, range.EndLineNumberExclusive), newLineCount);
    }

    public void AcceptChanges(IReadOnlyList<ModelContentChange> changes)
    {
        foreach (var c in changes)
        {
            var eolCount = EolCounter.CountEOL(c.Text).Count;
            AcceptChange(new LineRange(c.Range.StartLineNumber, c.Range.EndLineNumber + 1), eolCount + 1);
        }
    }

    public void InvalidateEndStateRange(LineRange range) =>
        _invalidEndStatesLineNumbers.AddRange(new OffsetRange(range.StartLineNumber, range.EndLineNumberExclusive));

    public int? GetFirstInvalidEndStateLineNumber() => _invalidEndStatesLineNumbers.Min;

    public int GetFirstInvalidEndStateLineNumberOrMax()
    {
        // Upstream's `|| Number.MAX_SAFE_INTEGER` also turns a 0 into the maximum.
        var lineNumber = GetFirstInvalidEndStateLineNumber();
        return lineNumber is null or 0 ? int.MaxValue : lineNumber.Value;
    }

    public bool AllStatesValid() => _invalidEndStatesLineNumbers.Min is null;

    public IState? GetStartState(int lineNumber, IState initialState)
    {
        if (lineNumber == 1)
        {
            return initialState;
        }

        return GetEndState(lineNumber - 1);
    }

    public (int LineNumber, IState StartState)? GetFirstInvalidLine(IState initialState)
    {
        var lineNumber = GetFirstInvalidEndStateLineNumber();
        if (lineNumber is not { } invalidLineNumber)
        {
            return null;
        }

        var startState = GetStartState(invalidLineNumber, initialState)
            ?? throw new InvalidOperationException("Start state must be defined");

        return (invalidLineNumber, startState);
    }
}

/// <summary>
/// The end state of each line. Interns distinct states in a small palette and stores 2-byte palette indices per line
/// (zero GC references per line, 4x smaller than a reference array); falls back to <see cref="FixedArray{T}"/> only if
/// a document produces more than 65,534 distinct end states.
/// </summary>
internal sealed class TokenizationStateStore
{
    private const int MaxPaletteSize = ushort.MaxValue;

    private readonly List<IState> _palette = new(8);
    private readonly List<ushort> _lineIndices = new();
    private FixedArray<IState?>? _fallback;

    public void EnsureCapacity(int capacity)
    {
        if (_fallback is null && _lineIndices.Capacity < capacity)
        {
            _lineIndices.Capacity = capacity;
        }
    }

    public IState? GetEndState(int lineNumber)
    {
        if (_fallback is not null)
        {
            return _fallback.Get(lineNumber);
        }

        if ((uint)lineNumber >= (uint)_lineIndices.Count)
        {
            return null;
        }

        var idx = _lineIndices[lineNumber];
        return idx == 0 ? null : _palette[idx - 1];
    }

    public bool SetEndState(int lineNumber, IState state)
    {
        if (_fallback is not null)
        {
            var oldFallback = _fallback.Get(lineNumber);
            if (oldFallback is not null && oldFallback.Equals(state))
            {
                return false;
            }

            _fallback.Set(lineNumber, state);
            return true;
        }

        var stateIdx = InternState(state);
        if (stateIdx == 0)
        {
            // Palette full: migrate to FixedArray fallback.
            MigrateToFallback();
            return SetEndState(lineNumber, state);
        }

        if (lineNumber < _lineIndices.Count)
        {
            var oldIdx = _lineIndices[lineNumber];
            if (oldIdx == stateIdx)
            {
                return false;
            }

            if (oldIdx != 0 && _palette[oldIdx - 1].Equals(state))
            {
                return false;
            }

            _lineIndices[lineNumber] = stateIdx;
            return true;
        }

        var oldCount = _lineIndices.Count;
        var newCount = lineNumber + 1;
        CollectionsMarshal.SetCount(_lineIndices, newCount);
        CollectionsMarshal.AsSpan(_lineIndices).Slice(oldCount, newCount - oldCount).Clear();
        _lineIndices[lineNumber] = stateIdx;
        return true;
    }

    public void AcceptChange(LineRange range, int newLineCount)
    {
        var length = range.Length;
        if (newLineCount > 0 && length > 0)
        {
            // Keep the last state, even though it is unrelated.
            // But if the new state happens to agree with this last state, then we know we can stop tokenizing.
            length--;
            newLineCount--;
        }

        if (_fallback is not null)
        {
            _fallback.Replace(range.StartLineNumber, length, newLineCount);
            return;
        }

        var index = range.StartLineNumber;
        if (index >= _lineIndices.Count)
        {
            return;
        }

        var clampedDelete = Math.Min(length, _lineIndices.Count - index);
        if (clampedDelete == newLineCount)
        {
            CollectionsMarshal.AsSpan(_lineIndices).Slice(index, newLineCount).Clear();
            return;
        }

        if (newLineCount == 0)
        {
            _lineIndices.RemoveRange(index, clampedDelete);
            return;
        }

        var delta = newLineCount - clampedDelete;
        if (delta > 0)
        {
            var oldCount = _lineIndices.Count;
            CollectionsMarshal.SetCount(_lineIndices, oldCount + delta);
            var span = CollectionsMarshal.AsSpan(_lineIndices);
            var tailStart = index + clampedDelete;
            if (tailStart < oldCount)
            {
                span.Slice(tailStart, oldCount - tailStart).CopyTo(span.Slice(index + newLineCount));
            }

            span.Slice(index, newLineCount).Clear();
        }
        else
        {
            _lineIndices.RemoveRange(index + newLineCount, clampedDelete - newLineCount);
            CollectionsMarshal.AsSpan(_lineIndices).Slice(index, newLineCount).Clear();
        }
    }

    public void AcceptChanges(IReadOnlyList<ModelContentChange> changes)
    {
        foreach (var c in changes)
        {
            var eolCount = EolCounter.CountEOL(c.Text).Count;
            AcceptChange(new LineRange(c.Range.StartLineNumber, c.Range.EndLineNumber + 1), eolCount + 1);
        }
    }

    private ushort InternState(IState state)
    {
        var count = _palette.Count;
        // Pass 1: reference equality (hits index 0 on ~99% of lines with interned MonarchLineState).
        for (var i = 0; i < count; i++)
        {
            if (ReferenceEquals(_palette[i], state))
            {
                return (ushort)(i + 1);
            }
        }

        // Pass 2: structural equality for non-interned states (e.g. embedded languages or custom tokenizers).
        for (var i = 0; i < count; i++)
        {
            if (_palette[i].Equals(state))
            {
                return (ushort)(i + 1);
            }
        }

        if (count >= MaxPaletteSize)
        {
            return 0;
        }

        _palette.Add(state);
        return (ushort)_palette.Count;
    }

    private void MigrateToFallback()
    {
        var fallback = new FixedArray<IState?>(null);
        for (var i = 0; i < _lineIndices.Count; i++)
        {
            var idx = _lineIndices[i];
            if (idx != 0)
            {
                fallback.Set(i, _palette[idx - 1]);
            }
        }

        _fallback = fallback;
        _lineIndices.Clear();
        _palette.Clear();
    }
}

/// <summary>A set of numbers kept as sorted disjoint ranges, which hands out its smallest member first.</summary>
internal sealed class RangePriorityQueueImpl
{
    private readonly List<OffsetRange> _ranges = new();

    public IReadOnlyList<OffsetRange> GetRanges() => _ranges;

    public int? Min => _ranges.Count == 0 ? null : _ranges[0].Start;

    public int? RemoveMin()
    {
        if (_ranges.Count == 0)
        {
            return null;
        }

        var range = _ranges[0];
        if (range.Start + 1 == range.EndExclusive)
        {
            _ranges.RemoveAt(0);
        }
        else
        {
            _ranges[0] = new OffsetRange(range.Start + 1, range.EndExclusive);
        }

        return range.Start;
    }

    public void Delete(int value)
    {
        if (_ranges.Count > 0 && _ranges[0].Contains(value))
        {
            var first = _ranges[0];
            if (first.Start == value)
            {
                if (first.EndExclusive == value + 1)
                {
                    _ranges.RemoveAt(0);
                }
                else
                {
                    _ranges[0] = new OffsetRange(value + 1, first.EndExclusive);
                }

                return;
            }
        }

        var idx = _ranges.FindIndex(r => r.Contains(value));
        if (idx != -1)
        {
            var range = _ranges[idx];
            if (range.Start == value)
            {
                if (range.EndExclusive == value + 1)
                {
                    _ranges.RemoveAt(idx);
                }
                else
                {
                    _ranges[idx] = new OffsetRange(value + 1, range.EndExclusive);
                }
            }
            else
            {
                if (range.EndExclusive == value + 1)
                {
                    _ranges[idx] = new OffsetRange(range.Start, value);
                }
                else
                {
                    _ranges[idx] = new OffsetRange(range.Start, value);
                    _ranges.Insert(idx + 1, new OffsetRange(value + 1, range.EndExclusive));
                }
            }
        }
    }

    public void AddRange(OffsetRange range) => OffsetRange.AddRange(range, _ranges);

    public void AddRangeAndResize(OffsetRange range, int newLength)
    {
        var idxFirstMightBeIntersecting = 0;
        while (!(idxFirstMightBeIntersecting >= _ranges.Count || range.Start <= _ranges[idxFirstMightBeIntersecting].EndExclusive))
        {
            idxFirstMightBeIntersecting++;
        }

        var idxFirstIsAfter = idxFirstMightBeIntersecting;
        while (!(idxFirstIsAfter >= _ranges.Count || range.EndExclusive < _ranges[idxFirstIsAfter].Start))
        {
            idxFirstIsAfter++;
        }

        var delta = newLength - range.Length;

        for (var i = idxFirstIsAfter; i < _ranges.Count; i++)
        {
            _ranges[i] = _ranges[i].Delta(delta);
        }

        if (idxFirstMightBeIntersecting == idxFirstIsAfter)
        {
            var newRange = new OffsetRange(range.Start, range.Start + newLength);
            if (!newRange.IsEmpty)
            {
                _ranges.Insert(idxFirstMightBeIntersecting, newRange);
            }
        }
        else
        {
            var start = Math.Min(range.Start, _ranges[idxFirstMightBeIntersecting].Start);
            var endEx = Math.Max(range.EndExclusive, _ranges[idxFirstIsAfter - 1].EndExclusive);

            var newRange = new OffsetRange(start, endEx + delta);
            _ranges.RemoveRange(idxFirstMightBeIntersecting, idxFirstIsAfter - idxFirstMightBeIntersecting);
            if (!newRange.IsEmpty)
            {
                _ranges.Insert(idxFirstMightBeIntersecting, newRange);
            }
        }
    }

    public override string ToString() => string.Join(" + ", _ranges.Select(r => r.ToString()));
}

/// <summary>
/// Tokenizes a model's invalid lines in idle time slices on the model's owning thread (upstream's
/// DefaultBackgroundTokenizer), while the model is attached to an editor.
/// </summary>
internal sealed class DefaultBackgroundTokenizer : IBackgroundTokenizer
{
    private readonly TokenizerWithStateStoreAndTextModel _tokenizerWithStateStore;
    private readonly IBackgroundTokenizationStore _backgroundTokenStore;
    private readonly IdleScheduler _scheduler;
    private bool _isDisposed;
    private bool _isScheduled;
    private IDisposable? _pending;

    public DefaultBackgroundTokenizer(
        TokenizerWithStateStoreAndTextModel tokenizerWithStateStore,
        IBackgroundTokenizationStore backgroundTokenStore,
        IdleScheduler scheduler)
    {
        _tokenizerWithStateStore = tokenizerWithStateStore;
        _backgroundTokenStore = backgroundTokenStore;
        _scheduler = scheduler;
    }

    public void Dispose()
    {
        _isDisposed = true;
        // Upstream lets a pending idle callback run and return early; cancelling it releases the model sooner.
        _pending?.Dispose();
        _pending = null;
    }

    public void HandleChanges() => BeginBackgroundTokenization();

    private void BeginBackgroundTokenization()
    {
        if (_isScheduled || !_tokenizerWithStateStore.TextModel.IsAttachedToEditor() || !HasLinesToTokenize())
        {
            return;
        }

        _isScheduled = true;
        _pending = _scheduler.RunWhenIdle(deadline =>
        {
            _isScheduled = false;
            _pending = null;

            BackgroundTokenizeWithDeadline(deadline);
        });
    }

    /// <summary>Tokenize until the deadline occurs, but try to yield every 1-2ms.</summary>
    private void BackgroundTokenizeWithDeadline(IdleDeadline deadline)
    {
        // Read the time remaining from the `deadline` immediately because it is unclear
        // if the `deadline` object will be valid after execution leaves this function.
        var endTime = _scheduler.Now() + deadline.TimeRemaining();

        void Execute()
        {
            _pending = null;
            if (_isDisposed || !_tokenizerWithStateStore.TextModel.IsAttachedToEditor() || !HasLinesToTokenize())
            {
                // disposed in the meantime or detached or finished
                return;
            }

            BackgroundTokenizeForAtLeast1ms();

            if (_scheduler.Now() < endTime)
            {
                // There is still time before reaching the deadline, so yield to the browser and then
                // continue execution
                _pending = _scheduler.SetTimeout0(Execute);
            }
            else
            {
                // The deadline has been reached, so schedule a new idle callback if necessary
                BeginBackgroundTokenization();
            }
        }

        Execute();
    }

    /// <summary>Tokenize for a short idle slice without starving input or flooding token events.</summary>
    private void BackgroundTokenizeForAtLeast1ms()
    {
        var sw = new IdleStopWatch(_scheduler);
        if (_backgroundTokenStore is TokenizerSyntaxTokenBackend backend)
        {
            backend.TokenizeForBudgetDirect(_tokenizerWithStateStore, sw, budgetMs: 4.0);
        }
        else
        {
            var builder = new ContiguousMultilineTokensBuilder();
            _tokenizerWithStateStore.UpdateTokensForBudget(builder, sw, budgetMs: 4.0);
            _backgroundTokenStore.SetTokens(builder.FinalizeTokens());
        }

        CheckFinished();
    }

    private bool HasLinesToTokenize() => !_tokenizerWithStateStore.Store.AllStatesValid();

    public void CheckFinished()
    {
        if (_isDisposed)
        {
            return;
        }

        if (_tokenizerWithStateStore.Store.AllStatesValid())
        {
            _backgroundTokenStore.BackgroundTokenizationFinished();
        }
    }

    public void RequestTokens(int startLineNumber, int endLineNumberExclusive) =>
        _tokenizerWithStateStore.Store.InvalidateEndStateRange(new LineRange(startLineNumber, endLineNumberExclusive));
}
