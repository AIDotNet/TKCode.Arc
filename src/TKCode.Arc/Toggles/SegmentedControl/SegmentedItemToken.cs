using Avalonia;

namespace TKCode.Arc;

/// <summary>
/// Tokens of a <see cref="SegmentedItem"/> of its own. The segment's insets, radius, accessory gap and focus ring stay in
/// <c>SegmentedControlToken</c>, where theme overrides already address them. The identity differs from the class name
/// because TKCode.Arc.Mobile already has a <c>SegmentedItem</c> token.
/// </summary>
[ControlDesignToken(Identity = "SegmentedControlItem")]
internal sealed class SegmentedItemToken : AbstractControlDesignToken
{
    /// <summary>The segment's smallest height.</summary>
    public double SegmentMinHeight { get; set; }

    public override void CalculateTokenValues(bool isDarkMode)
    {
        base.CalculateTokenValues(isDarkMode);
        SegmentMinHeight = 36;
    }

    public override void ApplyCompact(bool isDarkMode)
    {
        base.ApplyCompact(isDarkMode);
        SegmentMinHeight = 28;
    }
}
