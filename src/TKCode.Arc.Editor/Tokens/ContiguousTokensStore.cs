// Ported from vscode (src/vs/editor/common/tokens/contiguousTokensStore.ts, commit b57d5c9e), MIT license.
// Differences from upstream:
//  - lines are stored compactly as 64-bit descriptors: single-token lines inline (zero extra bytes), normal lines
//    (<= 255 chars, <= 256 distinct metadatas) packed as 2 bytes per token (endOffset, paletteIndex) inside 64 KB
//    non-LOH slabs, and long/wide lines in a sparse fallback array; LineTokens reads slabs directly with zero copies;
//  - setMultilineTokens takes the TextModel (upstream's ITextModel) and returns the changed ranges as
//    ModelTokensChangedRange values;
//  - getDefaultMetadata is a static member (TokenizationTextModelPart used it while it was a stand-in).

using System.Runtime.InteropServices;
using TKCode.Arc.Editor.Languages;
using TKCode.Arc.Editor.Model;

namespace TKCode.Arc.Editor.Tokens;

/// <summary>Represents contiguous tokens in a text model.</summary>
internal sealed class ContiguousTokensStore
{
    private const ulong DescNull = 0UL;
    private const ulong DescEmptyLine = 1UL;
    private const ulong TagMask = 3UL << 62;
    private const ulong TagInline = 1UL << 62;
    private const ulong TagCompactSlab = 2UL << 62;
    private const ulong TagWide = 3UL << 62;

    private const int SlabSize = 64 * 1024;
    private const int MaxPaletteSize = 256;

    private readonly ILanguageIdCodec _languageIdCodec;
    private List<ulong> _lineDescriptors;

    // Metadata palette (at most 256 distinct uint metadata values for 1-byte indexing in compact slabs).
    private uint[] _palette = [];
    private int _paletteCount;
    private Dictionary<uint, byte>? _paletteLookup;

    // 64 KB byte slabs for compact 2-byte-per-token lines: [byte endOffset, byte paletteIdx]...
    private List<byte[]>? _slabs;
    private int _currentSlabOffset;
    private long _liveSlabBytes;
    private long _allocatedSlabBytes;

    // Sparse fallback storage for lines > 255 chars with >= 2 tokens or when palette is full.
    private List<uint[]?>? _wideLines;
    private Stack<int>? _freeWideSlots;

    public ContiguousTokensStore(ILanguageIdCodec languageIdCodec)
    {
        _lineDescriptors = new List<ulong>();
        _languageIdCodec = languageIdCodec;
    }

    public bool HasTokens => _lineDescriptors.Count > 0;

    private int Len => _lineDescriptors.Count;

    public void Flush()
    {
        _lineDescriptors = new List<ulong>();
        _palette = [];
        _paletteCount = 0;
        _paletteLookup = null;
        _slabs = null;
        _currentSlabOffset = 0;
        _liveSlabBytes = 0;
        _allocatedSlabBytes = 0;
        _wideLines = null;
        _freeWideSlots = null;
    }

    public LineTokens GetTokens(string topLevelLanguageId, int lineIndex, string lineText)
    {
        var desc = (uint)lineIndex < (uint)Len ? _lineDescriptors[lineIndex] : DescNull;
        var tag = desc & TagMask;
        if (tag == TagInline)
        {
            var endOffset = (int)((desc >> 32) & 0x3FFF_FFFFUL);
            var metadata = (uint)desc;
            return new LineTokens(endOffset, metadata, lineText, _languageIdCodec);
        }

        if (tag == TagCompactSlab)
        {
            var slabIndex = (int)((desc >> 32) & 0x3FFF_FFFFUL);
            var tokenCount = (int)((desc >> 16) & 0xFFFFUL);
            var byteOffset = (int)(desc & 0xFFFFUL);
            return new LineTokens(_slabs![slabIndex], byteOffset, tokenCount, _palette, lineText, _languageIdCodec);
        }

        if (tag == TagWide)
        {
            var wideIndex = (int)desc;
            return new LineTokens(_wideLines![wideIndex]!, lineText, _languageIdCodec);
        }

        return new LineTokens(
            lineText.Length,
            GetDefaultMetadata(_languageIdCodec.EncodeLanguageId(topLevelLanguageId)),
            lineText,
            _languageIdCodec);
    }

    internal void EnsureCapacity(int lineCount)
    {
        if (_lineDescriptors.Capacity < lineCount)
        {
            _lineDescriptors.Capacity = lineCount;
        }
    }

    private void EnsureLine(int lineIndex)
    {
        if (lineIndex < Len)
        {
            return;
        }

        var oldCount = _lineDescriptors.Count;
        var newCount = lineIndex + 1;
        CollectionsMarshal.SetCount(_lineDescriptors, newCount);
        CollectionsMarshal.AsSpan(_lineDescriptors).Slice(oldCount, newCount - oldCount).Clear();
    }

    private void ReleaseDescriptor(ulong desc)
    {
        var tag = desc & TagMask;
        if (tag == TagCompactSlab)
        {
            var tokenCount = (int)((desc >> 16) & 0xFFFFUL);
            _liveSlabBytes -= tokenCount * 2;
        }
        else if (tag == TagWide)
        {
            var wideIndex = (int)desc;
            _wideLines![wideIndex] = null;
            (_freeWideSlots ??= new Stack<int>()).Push(wideIndex);
        }
    }

    private void DeleteLines(int start, int deleteCount)
    {
        if (deleteCount == 0)
        {
            return;
        }

        if (start + deleteCount > Len)
        {
            deleteCount = Len - start;
        }

        // Upstream's splice: a start past the end deletes nothing.
        if (deleteCount <= 0 || start >= Len)
        {
            return;
        }

        var span = CollectionsMarshal.AsSpan(_lineDescriptors);
        for (var i = start; i < start + deleteCount; i++)
        {
            ReleaseDescriptor(span[i]);
        }

        _lineDescriptors.RemoveRange(start, deleteCount);
        MaybeCompactSlabs();
    }

    private void InsertLines(int insertIndex, int insertCount)
    {
        if (insertCount == 0)
        {
            return;
        }

        var idx = Math.Min(insertIndex, Len);
        var oldCount = _lineDescriptors.Count;
        CollectionsMarshal.SetCount(_lineDescriptors, oldCount + insertCount);
        var span = CollectionsMarshal.AsSpan(_lineDescriptors);
        if (idx < oldCount)
        {
            span.Slice(idx, oldCount - idx).CopyTo(span.Slice(idx + insertCount));
        }

        span.Slice(idx, insertCount).Clear();
    }

    public bool SetTokens(string topLevelLanguageId, int lineIndex, int lineTextLength, uint[]? tokens, bool checkEquality)
    {
        var encodedLanguageId = _languageIdCodec.EncodeLanguageId(topLevelLanguageId);
        return SetTokensSpan(encodedLanguageId, lineIndex, lineTextLength, tokens is null ? ReadOnlySpan<uint>.Empty : tokens.AsSpan(), checkEquality);
    }

    /// <summary>
    /// Stores the tokens of one line from a span of <c>[endOffset, metadata]</c> pairs without requiring a heap-allocated
    /// <see cref="uint"/>[] per line.
    /// </summary>
    internal bool SetTokensSpan(LanguageId topLevelLanguageId, int lineIndex, int lineTextLength, ReadOnlySpan<uint> tokens, bool checkEquality)
    {
        EnsureLine(lineIndex);
        var oldDesc = _lineDescriptors[lineIndex];

        // Case 1: empty line with default top-level language -> DescEmptyLine
        if (lineTextLength == 0)
        {
            var hasDifferentLanguageId = tokens.Length > 1 && TokenMetadata.GetLanguageId(tokens[1]) != topLevelLanguageId;
            if (!hasDifferentLanguageId)
            {
                if (oldDesc == DescEmptyLine)
                {
                    return false;
                }

                ReleaseDescriptor(oldDesc);
                _lineDescriptors[lineIndex] = DescEmptyLine;
                return checkEquality;
            }
        }

        // Case 2: no tokens -> single default token covering the line
        if (tokens.Length < 2)
        {
            var defaultMeta = GetDefaultMetadata(topLevelLanguageId);
            var newInline = PackInline(lineTextLength, defaultMeta);
            if (oldDesc == newInline)
            {
                return false;
            }

            var changed = checkEquality && !DescriptorEqualsSingle(oldDesc, lineTextLength, defaultMeta);
            ReleaseDescriptor(oldDesc);
            _lineDescriptors[lineIndex] = newInline;
            return changed;
        }

        var tokenCount = tokens.Length >> 1;

        // Case 3: single-token line -> inline in 64-bit descriptor (zero slab allocation)
        if (tokenCount == 1 && (uint)lineTextLength <= 0x3FFF_FFFFu)
        {
            var metadata = tokens[1];
            var newInline = PackInline(lineTextLength, metadata);
            if (oldDesc == newInline)
            {
                return false;
            }

            var changed = checkEquality && !DescriptorEqualsSingle(oldDesc, lineTextLength, metadata);
            ReleaseDescriptor(oldDesc);
            _lineDescriptors[lineIndex] = newInline;
            return changed;
        }

        // Check equality against old descriptor before replacing.
        var equal = checkEquality && DescriptorEqualsSpan(oldDesc, tokens, lineTextLength);
        if (equal)
        {
            return false;
        }

        ReleaseDescriptor(oldDesc);
        _lineDescriptors[lineIndex] = StoreMultiTokenLine(tokens, lineTextLength);
        MaybeCompactSlabs();
        return checkEquality;
    }

    private static ulong PackInline(int endOffset, uint metadata) =>
        TagInline | ((ulong)(uint)endOffset << 32) | metadata;

    private static ulong PackCompact(int slabIndex, int tokenCount, int byteOffset) =>
        TagCompactSlab | ((ulong)(uint)slabIndex << 32) | ((ulong)(ushort)tokenCount << 16) | (ushort)byteOffset;

    private static ulong PackWide(int wideIndex) =>
        TagWide | (uint)wideIndex;

    private ulong StoreMultiTokenLine(ReadOnlySpan<uint> tokens, int lineTextLength)
    {
        var tokenCount = tokens.Length >> 1;
        var byteLen = tokenCount * 2;

        // Compact slab fast path: all endOffsets fit in byte (lineTextLength <= 255) and all metadatas fit in 256-entry palette.
        if (lineTextLength <= 255 && byteLen <= SlabSize)
        {
            var canPack = true;
            for (var i = 0; i < tokenCount; i++)
            {
                var end = i == tokenCount - 1 ? (uint)lineTextLength : tokens[i << 1];
                if (end > 255 || !TryGetOrAddPaletteIndex(tokens[(i << 1) + 1], out _))
                {
                    canPack = false;
                    break;
                }
            }

            if (canPack)
            {
                var (slabIndex, byteOffset, slab) = AllocateSlabSpace(byteLen);
                var dest = byteOffset;
                for (var i = 0; i < tokenCount; i++)
                {
                    var end = i == tokenCount - 1 ? (byte)lineTextLength : (byte)tokens[i << 1];
                    TryGetOrAddPaletteIndex(tokens[(i << 1) + 1], out var paletteIdx);
                    slab[dest++] = end;
                    slab[dest++] = paletteIdx;
                }

                _liveSlabBytes += byteLen;
                return PackCompact(slabIndex, tokenCount, byteOffset);
            }
        }

        // Wide fallback: store exact uint[] with massaged final endOffset.
        var copy = new uint[tokenCount * 2];
        tokens.Slice(0, copy.Length).CopyTo(copy);
        copy[^2] = (uint)lineTextLength;
        return StoreWideArray(copy);
    }

    private ulong StoreWideArray(uint[] array)
    {
        _wideLines ??= new List<uint[]?>();
        if (_freeWideSlots is { Count: > 0 } free)
        {
            var slot = free.Pop();
            _wideLines[slot] = array;
            return PackWide(slot);
        }

        var index = _wideLines.Count;
        _wideLines.Add(array);
        return PackWide(index);
    }

    private (int SlabIndex, int ByteOffset, byte[] Slab) AllocateSlabSpace(int byteLen)
    {
        _slabs ??= new List<byte[]>();
        if (_slabs.Count == 0 || _currentSlabOffset + byteLen > SlabSize)
        {
            var newSlab = new byte[SlabSize];
            _slabs.Add(newSlab);
            _allocatedSlabBytes += SlabSize;
            _currentSlabOffset = byteLen;
            return (_slabs.Count - 1, 0, newSlab);
        }

        var offset = _currentSlabOffset;
        _currentSlabOffset += byteLen;
        return (_slabs.Count - 1, offset, _slabs[^1]);
    }

    private bool TryGetOrAddPaletteIndex(uint metadata, out byte index)
    {
        // Fast scan for tiny palettes (common case: <= 8 entries).
        var palette = _palette;
        var count = _paletteCount;
        if (count <= 8)
        {
            for (var i = 0; i < count; i++)
            {
                if (palette[i] == metadata)
                {
                    index = (byte)i;
                    return true;
                }
            }
        }
        else if (_paletteLookup is not null && _paletteLookup.TryGetValue(metadata, out index))
        {
            return true;
        }

        if (count >= MaxPaletteSize)
        {
            index = 0;
            return false;
        }

        if (count == palette.Length)
        {
            var newSize = count == 0 ? 16 : Math.Min(MaxPaletteSize, count * 2);
            Array.Resize(ref _palette, newSize);
        }

        index = (byte)count;
        _palette[count] = metadata;
        _paletteCount = count + 1;

        if (_paletteCount > 8)
        {
            if (_paletteLookup is null)
            {
                _paletteLookup = new Dictionary<uint, byte>(32);
                for (var i = 0; i < _paletteCount; i++)
                {
                    _paletteLookup[_palette[i]] = (byte)i;
                }
            }
            else
            {
                _paletteLookup[metadata] = index;
            }
        }

        return true;
    }

    private void MaybeCompactSlabs()
    {
        if (_slabs is null || _allocatedSlabBytes <= 256 * 1024 || (_liveSlabBytes * 2) >= _allocatedSlabBytes)
        {
            return;
        }

        var oldSlabs = _slabs;
        var newSlabs = new List<byte[]>();
        var currentSlab = new byte[SlabSize];
        newSlabs.Add(currentSlab);
        var currentOffset = 0;
        var liveBytes = 0L;

        var span = CollectionsMarshal.AsSpan(_lineDescriptors);
        for (var i = 0; i < span.Length; i++)
        {
            var desc = span[i];
            if ((desc & TagMask) != TagCompactSlab)
            {
                continue;
            }

            var oldSlabIdx = (int)((desc >> 32) & 0x3FFF_FFFFUL);
            var tokenCount = (int)((desc >> 16) & 0xFFFFUL);
            var oldByteOffset = (int)(desc & 0xFFFFUL);
            var byteLen = tokenCount * 2;

            if (currentOffset + byteLen > SlabSize)
            {
                currentSlab = new byte[SlabSize];
                newSlabs.Add(currentSlab);
                currentOffset = 0;
            }

            Buffer.BlockCopy(oldSlabs[oldSlabIdx], oldByteOffset, currentSlab, currentOffset, byteLen);
            span[i] = PackCompact(newSlabs.Count - 1, tokenCount, currentOffset);
            currentOffset += byteLen;
            liveBytes += byteLen;
        }

        _slabs = newSlabs;
        _currentSlabOffset = currentOffset;
        _liveSlabBytes = liveBytes;
        _allocatedSlabBytes = (long)newSlabs.Count * SlabSize;
    }

    private bool DescriptorEqualsSingle(ulong desc, int endOffset, uint metadata)
    {
        var tag = desc & TagMask;
        if (tag == TagInline)
        {
            return (int)((desc >> 32) & 0x3FFF_FFFFUL) == endOffset && (uint)desc == metadata;
        }

        if (tag == TagWide)
        {
            var arr = _wideLines![(int)desc]!;
            return arr.Length == 2 && arr[0] == (uint)endOffset && arr[1] == metadata;
        }

        return false;
    }

    private bool DescriptorEqualsSpan(ulong desc, ReadOnlySpan<uint> tokens, int lineTextLength)
    {
        var tokenCount = tokens.Length >> 1;
        var tag = desc & TagMask;
        if (tag == TagCompactSlab)
        {
            var oldCount = (int)((desc >> 16) & 0xFFFFUL);
            if (oldCount != tokenCount)
            {
                return false;
            }

            var slab = _slabs![(int)((desc >> 32) & 0x3FFF_FFFFUL)];
            var pos = (int)(desc & 0xFFFFUL);
            var palette = _palette;
            for (var i = 0; i < tokenCount; i++)
            {
                var expectedEnd = i == tokenCount - 1 ? (uint)lineTextLength : tokens[i << 1];
                if (slab[pos++] != expectedEnd || palette[slab[pos++]] != tokens[(i << 1) + 1])
                {
                    return false;
                }
            }

            return true;
        }

        if (tag == TagWide)
        {
            var arr = _wideLines![(int)desc]!;
            if (arr.Length != tokenCount * 2)
            {
                return false;
            }

            for (var i = 0; i < tokenCount; i++)
            {
                var expectedEnd = i == tokenCount - 1 ? (uint)lineTextLength : tokens[i << 1];
                if (arr[i << 1] != expectedEnd || arr[(i << 1) + 1] != tokens[(i << 1) + 1])
                {
                    return false;
                }
            }

            return true;
        }

        if (tag == TagInline && tokenCount == 1)
        {
            return (int)((desc >> 32) & 0x3FFF_FFFFUL) == lineTextLength && (uint)desc == tokens[1];
        }

        return false;
    }

    private uint[]? MaterializeLineForEdit(int lineIndex)
    {
        if ((uint)lineIndex >= (uint)Len)
        {
            return null;
        }

        var desc = _lineDescriptors[lineIndex];
        if (desc == DescNull)
        {
            return null;
        }

        if (desc == DescEmptyLine)
        {
            return ContiguousTokensEditing.EmptyLineTokens;
        }

        var tag = desc & TagMask;
        if (tag == TagInline)
        {
            return [(uint)((desc >> 32) & 0x3FFF_FFFFUL), (uint)desc];
        }

        if (tag == TagCompactSlab)
        {
            var slab = _slabs![(int)((desc >> 32) & 0x3FFF_FFFFUL)];
            var tokenCount = (int)((desc >> 16) & 0xFFFFUL);
            var pos = (int)(desc & 0xFFFFUL);
            var arr = new uint[tokenCount * 2];
            var palette = _palette;
            for (var i = 0; i < tokenCount; i++)
            {
                arr[i << 1] = slab[pos++];
                arr[(i << 1) + 1] = palette[slab[pos++]];
            }

            return arr;
        }

        // TagWide: return existing array (caller may mutate in-place).
        return _wideLines![(int)desc];
    }

    private void StoreEditedLine(int lineIndex, uint[]? tokens)
    {
        var oldDesc = _lineDescriptors[lineIndex];
        if (tokens is null)
        {
            ReleaseDescriptor(oldDesc);
            _lineDescriptors[lineIndex] = DescNull;
            return;
        }

        if (ReferenceEquals(tokens, ContiguousTokensEditing.EmptyLineTokens))
        {
            ReleaseDescriptor(oldDesc);
            _lineDescriptors[lineIndex] = DescEmptyLine;
            return;
        }

        if ((oldDesc & TagMask) == TagWide && ReferenceEquals(_wideLines![(int)oldDesc], tokens))
        {
            // Mutated in-place on the existing wide array.
            return;
        }

        var lineLen = tokens.Length >= 2 ? (int)tokens[^2] : 0;
        if (tokens.Length == 2 && (uint)lineLen <= 0x3FFF_FFFFu)
        {
            ReleaseDescriptor(oldDesc);
            _lineDescriptors[lineIndex] = PackInline(lineLen, tokens[1]);
            return;
        }

        ReleaseDescriptor(oldDesc);
        _lineDescriptors[lineIndex] = StoreMultiTokenLine(tokens.AsSpan(), lineLen);
    }

    #region Editing

    public void AcceptEdit(TextRange range, int eolCount, int firstLineLength)
    {
        AcceptDeleteRange(range);
        AcceptInsertText(new TextPosition(range.StartLineNumber, range.StartColumn), eolCount, firstLineLength);
    }

    private void AcceptDeleteRange(TextRange range)
    {
        var firstLineIndex = range.StartLineNumber - 1;
        if (firstLineIndex >= Len)
        {
            return;
        }

        if (range.StartLineNumber == range.EndLineNumber)
        {
            if (range.StartColumn == range.EndColumn)
            {
                // Nothing to delete
                return;
            }

            var edited = ContiguousTokensEditing.Delete(MaterializeLineForEdit(firstLineIndex), range.StartColumn - 1, range.EndColumn - 1);
            StoreEditedLine(firstLineIndex, edited);
            return;
        }

        var firstEdited = ContiguousTokensEditing.DeleteEnding(MaterializeLineForEdit(firstLineIndex), range.StartColumn - 1);

        var lastLineIndex = range.EndLineNumber - 1;
        uint[]? lastLineTokens = null;
        if (lastLineIndex < Len)
        {
            lastLineTokens = ContiguousTokensEditing.DeleteBeginning(MaterializeLineForEdit(lastLineIndex), range.EndColumn - 1);
        }

        // Take remaining text on last line and append it to remaining text on first line
        StoreEditedLine(firstLineIndex, ContiguousTokensEditing.Append(firstEdited, lastLineTokens));

        // Delete middle lines
        DeleteLines(range.StartLineNumber, range.EndLineNumber - range.StartLineNumber);
    }

    private void AcceptInsertText(TextPosition position, int eolCount, int firstLineLength)
    {
        if (eolCount == 0 && firstLineLength == 0)
        {
            // Nothing to insert
            return;
        }

        var lineIndex = position.LineNumber - 1;
        if (lineIndex >= Len)
        {
            return;
        }

        if (eolCount == 0)
        {
            // Fast path: inserting inside a single-token inline line updates only the endOffset in the descriptor!
            var desc = _lineDescriptors[lineIndex];
            if ((desc & TagMask) == TagInline)
            {
                var oldLen = (int)((desc >> 32) & 0x3FFF_FFFFUL);
                var newLen = oldLen + firstLineLength;
                if ((uint)newLen <= 0x3FFF_FFFFu)
                {
                    _lineDescriptors[lineIndex] = PackInline(newLen, (uint)desc);
                    return;
                }
            }

            var edited = ContiguousTokensEditing.Insert(MaterializeLineForEdit(lineIndex), position.Column - 1, firstLineLength);
            StoreEditedLine(lineIndex, edited);
            return;
        }

        var split = ContiguousTokensEditing.DeleteEnding(MaterializeLineForEdit(lineIndex), position.Column - 1);
        split = ContiguousTokensEditing.Insert(split, position.Column - 1, firstLineLength);
        StoreEditedLine(lineIndex, split);

        InsertLines(position.LineNumber, eolCount);
    }

    #endregion

    /// <summary>Stores the tokens of several blocks of lines; returns the ranges of lines whose tokens changed.</summary>
    public List<ModelTokensChangedRange> SetMultilineTokens(IReadOnlyList<ContiguousMultilineTokens> tokens, TextModel textModel)
    {
        var ranges = new List<ModelTokensChangedRange>();
        if (tokens.Count == 0)
        {
            return ranges;
        }

        var encodedLanguageId = _languageIdCodec.EncodeLanguageId(textModel.GetLanguageId());
        for (int i = 0, len = tokens.Count; i < len; i++)
        {
            var element = tokens[i];
            var minChangedLineNumber = 0;
            var maxChangedLineNumber = 0;
            var hasChange = false;
            for (var lineNumber = element.StartLineNumber; lineNumber <= element.EndLineNumber; lineNumber++)
            {
                var raw = element.GetLineTokens(lineNumber);
                var span = raw is null ? ReadOnlySpan<uint>.Empty : raw.AsSpan();
                if (hasChange)
                {
                    SetTokensSpan(encodedLanguageId, lineNumber - 1, textModel.GetLineLength(lineNumber), span, false);
                    maxChangedLineNumber = lineNumber;
                }
                else
                {
                    var lineHasChange = SetTokensSpan(encodedLanguageId, lineNumber - 1, textModel.GetLineLength(lineNumber), span, true);
                    if (lineHasChange)
                    {
                        hasChange = true;
                        minChangedLineNumber = lineNumber;
                        maxChangedLineNumber = lineNumber;
                    }
                }
            }

            if (hasChange)
            {
                ranges.Add(new ModelTokensChangedRange(minChangedLineNumber, maxChangedLineNumber));
            }
        }

        return ranges;
    }

    /// <summary>The metadata of a line's token when the language has no tokenizer.</summary>
    public static uint GetDefaultMetadata(LanguageId topLevelLanguageId) =>
        ((uint)topLevelLanguageId << MetadataConsts.LanguageIdOffset)
        | ((uint)StandardTokenType.Other << MetadataConsts.TokenTypeOffset)
        | ((uint)FontStyle.None << MetadataConsts.FontStyleOffset)
        | ((uint)ColorId.DefaultForeground << MetadataConsts.ForegroundOffset)
        | ((uint)ColorId.DefaultBackground << MetadataConsts.BackgroundOffset)
        // If there is no grammar, we just take a guess and try to match brackets.
        | MetadataConsts.BalancedBracketsMask;
}
