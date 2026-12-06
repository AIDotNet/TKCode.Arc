using System.Globalization;
using Avalonia;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>
/// A named reference stop on a <see cref="LensRange"/> scale. A dragged thumb is magnetically drawn into the preset
/// within <see cref="LensRange.MagnetRadius"/> and takes its <see cref="Value"/> exactly (even when it sits between
/// <see cref="LensRange.Step"/> increments). Clicking or activating its label under the scale moves the nearest thumb
/// directly to the preset.
/// </summary>
public sealed class LensRangePreset : AvaloniaObject
{
    /// <summary>Identifies the <see cref="Value"/> styled property.</summary>
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<LensRangePreset, double>(nameof(Value));

    /// <summary>Identifies the <see cref="Label"/> styled property.</summary>
    public static readonly StyledProperty<string> LabelProperty =
        AvaloniaProperty.Register<LensRangePreset, string>(nameof(Label), string.Empty);

    /// <summary>Initializes a new instance of <see cref="LensRangePreset"/>.</summary>
    public LensRangePreset()
    {
    }

    /// <summary>Initializes a new instance of <see cref="LensRangePreset"/> with the given value and label.</summary>
    /// <param name="value">The position of the preset on the scale.</param>
    /// <param name="label">The visible and accessible label printed under the scale.</param>
    public LensRangePreset(double value, string label)
    {
        Value = value;
        Label = label ?? string.Empty;
    }

    /// <summary>Gets or sets the exact numeric value of the preset stop on the scale.</summary>
    public double Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>Gets or sets the short label displayed beneath the stop and announced to assistive technology.</summary>
    public string Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <inheritdoc />
    public override string ToString()
        => string.IsNullOrEmpty(Label) ? Value.ToString(CultureInfo.InvariantCulture) : Label;
}

/// <summary>
/// Event arguments for <see cref="LensRange.ValueChanged"/>, carrying the previous and updated range bounds.
/// </summary>
public sealed class LensRangeValueChangedEventArgs : RoutedEventArgs
{
    /// <summary>Initializes a new instance of <see cref="LensRangeValueChangedEventArgs"/>.</summary>
    /// <param name="routedEvent">The routed event identifier.</param>
    /// <param name="oldStart">The previous start value.</param>
    /// <param name="oldEnd">The previous end value.</param>
    /// <param name="newStart">The new start value.</param>
    /// <param name="newEnd">The new end value.</param>
    public LensRangeValueChangedEventArgs(RoutedEvent routedEvent, double oldStart, double oldEnd, double newStart, double newEnd)
        : base(routedEvent)
    {
        OldStart = oldStart;
        OldEnd = oldEnd;
        NewStart = newStart;
        NewEnd = newEnd;
    }

    /// <summary>Gets the previous lower bound of the range.</summary>
    public double OldStart { get; }

    /// <summary>Gets the previous upper bound of the range.</summary>
    public double OldEnd { get; }

    /// <summary>Gets the updated lower bound of the range.</summary>
    public double NewStart { get; }

    /// <summary>Gets the updated upper bound of the range.</summary>
    public double NewEnd { get; }
}

/// <summary>
/// Event arguments for <see cref="LensRange.ValueCommitted"/>, raised when a drag completes, a key changes the range,
/// or a preset is activated.
/// </summary>
public sealed class LensRangeValueCommittedEventArgs : RoutedEventArgs
{
    /// <summary>Initializes a new instance of <see cref="LensRangeValueCommittedEventArgs"/>.</summary>
    /// <param name="routedEvent">The routed event identifier.</param>
    /// <param name="rangeStart">The committed lower bound of the range.</param>
    /// <param name="rangeEnd">The committed upper bound of the range.</param>
    public LensRangeValueCommittedEventArgs(RoutedEvent routedEvent, double rangeStart, double rangeEnd)
        : base(routedEvent)
    {
        RangeStart = rangeStart;
        RangeEnd = rangeEnd;
    }

    /// <summary>Gets the committed lower bound of the range.</summary>
    public double RangeStart { get; }

    /// <summary>Gets the committed upper bound of the range.</summary>
    public double RangeEnd { get; }
}

/// <summary>Shared text settings for <see cref="LensRange"/> bubbles and readouts.</summary>
internal static class LensRangeText
{
    /// <summary>Tabular figures so changing digits inside value bubbles do not jitter horizontally.</summary>
    public static readonly FontFeatureCollection Tabular = new() { FontFeature.Parse("tnum") };
}
