namespace TKCode.Arc.Editor.Languages;

internal static class StandardAutoClosingPairConditionalExtensions
{
    public static bool ShouldAutoClose(this StandardAutoClosingPairConditional pair, ScopedLineTokens context, int column)
    {
        // Always complete on empty line
        if (context.GetTokenCount() == 0)
        {
            return true;
        }

        var tokenIndex = context.FindTokenIndexAtOffset(column - 2);
        var standardTokenType = context.GetStandardTokenType(tokenIndex);
        return pair.IsOK(standardTokenType);
    }
}
