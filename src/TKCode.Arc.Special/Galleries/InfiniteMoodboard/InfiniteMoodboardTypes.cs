using Avalonia;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>
/// One photo or visual card placed on an <see cref="InfiniteMoodboard"/>.
/// </summary>
public sealed class MoodboardItem : AvaloniaObject
{
    /// <summary>An optional stable identifier for the item.</summary>
    public static readonly StyledProperty<string?> IdProperty =
        AvaloniaProperty.Register<MoodboardItem, string?>(nameof(Id));

    /// <summary>The item's title, shown in the expanded caption bar and announced by assistive technology.</summary>
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<MoodboardItem, string?>(nameof(Title));

    /// <summary>An optional secondary caption or description shown in the expanded view.</summary>
    public static readonly StyledProperty<string?> CaptionProperty =
        AvaloniaProperty.Register<MoodboardItem, string?>(nameof(Caption));

    /// <summary>
    /// The picture to display. When null or while loading, the moodboard renders an editorial gradient composition derived
    /// from <see cref="AccentColor"/> and the active theme.
    /// </summary>
    public static readonly StyledProperty<ImageSource?> ImageSourceProperty =
        AvaloniaProperty.Register<MoodboardItem, ImageSource?>(nameof(ImageSource));

    /// <summary>
    /// An optional accent color used for the built-in procedural placeholder artwork when <see cref="ImageSource"/> is null
    /// or has not finished loading.
    /// </summary>
    public static readonly StyledProperty<Color?> AccentColorProperty =
        AvaloniaProperty.Register<MoodboardItem, Color?>(nameof(AccentColor));

    /// <summary>
    /// The item's width divided by its height. Giving the real aspect ratio keeps tiles true to the photo before it loads so
    /// opening is a pure scale. 0 (the default) uses the loaded picture's natural ratio or a deterministic editorial ratio.
    /// </summary>
    public static readonly StyledProperty<double> AspectRatioProperty =
        AvaloniaProperty.Register<MoodboardItem, double>(nameof(AspectRatio), 0d,
            coerce: static (_, value) => double.IsFinite(value) && value > 0 ? value : 0d);

    /// <summary>Whether the item can be focused, invoked and expanded (default true).</summary>
    public static readonly StyledProperty<bool> IsEnabledProperty =
        AvaloniaProperty.Register<MoodboardItem, bool>(nameof(IsEnabled), true);

    /// <summary>Whether the item is tiled onto the board and included in keyboard navigation (default true).</summary>
    public static readonly StyledProperty<bool> IsVisibleProperty =
        AvaloniaProperty.Register<MoodboardItem, bool>(nameof(IsVisible), true);

    /// <inheritdoc cref="IdProperty"/>
    public string? Id
    {
        get => GetValue(IdProperty);
        set => SetValue(IdProperty, value);
    }

    /// <inheritdoc cref="TitleProperty"/>
    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <inheritdoc cref="CaptionProperty"/>
    public string? Caption
    {
        get => GetValue(CaptionProperty);
        set => SetValue(CaptionProperty, value);
    }

    /// <inheritdoc cref="ImageSourceProperty"/>
    public ImageSource? ImageSource
    {
        get => GetValue(ImageSourceProperty);
        set => SetValue(ImageSourceProperty, value);
    }

    /// <inheritdoc cref="AccentColorProperty"/>
    public Color? AccentColor
    {
        get => GetValue(AccentColorProperty);
        set => SetValue(AccentColorProperty, value);
    }

    /// <inheritdoc cref="AspectRatioProperty"/>
    public double AspectRatio
    {
        get => GetValue(AspectRatioProperty);
        set => SetValue(AspectRatioProperty, value);
    }

    /// <inheritdoc cref="IsEnabledProperty"/>
    public bool IsEnabled
    {
        get => GetValue(IsEnabledProperty);
        set => SetValue(IsEnabledProperty, value);
    }

    /// <inheritdoc cref="IsVisibleProperty"/>
    public bool IsVisible
    {
        get => GetValue(IsVisibleProperty);
        set => SetValue(IsVisibleProperty, value);
    }

    /// <summary>Accessible name for this item.</summary>
    internal string AccessibleName(int fallbackIndex)
    {
        if (!string.IsNullOrWhiteSpace(Title))
        {
            return Title!;
        }
        if (!string.IsNullOrWhiteSpace(Caption))
        {
            return Caption!;
        }
        if (!string.IsNullOrWhiteSpace(Id))
        {
            return Id!;
        }
        return $"Photo {fallbackIndex + 1}";
    }

    /// <summary>A deterministic hash seed for procedural placeholder art and default aspect ratios.</summary>
    internal int StableSeed(int fallbackIndex)
    {
        var key = Id ?? Title ?? Caption;
        if (!string.IsNullOrEmpty(key))
        {
            unchecked
            {
                var hash = (int)2166136261;
                foreach (var c in key)
                {
                    hash = (hash ^ c) * 16777619;
                }
                return hash & 0x7fffffff;
            }
        }
        unchecked
        {
            var x = (uint)(fallbackIndex + 1) * 2654435761u;
            x ^= x >> 16;
            x *= 2246822519u;
            x ^= x >> 13;
            return (int)(x & 0x7fffffff);
        }
    }
}

/// <summary>
/// Event data for <see cref="InfiniteMoodboard.SelectionChanged"/>: the expanded item before and after the change.
/// </summary>
public sealed class InfiniteMoodboardSelectionChangedEventArgs : RoutedEventArgs
{
    /// <summary>Creates the arguments for a selection change from <paramref name="oldItem"/> to <paramref name="newItem"/>.</summary>
    public InfiniteMoodboardSelectionChangedEventArgs(RoutedEvent routedEvent, MoodboardItem? oldItem, MoodboardItem? newItem)
        : base(routedEvent)
    {
        OldItem = oldItem;
        NewItem = newItem;
    }

    /// <summary>The item that was selected before the change, or null when nothing was expanded.</summary>
    public MoodboardItem? OldItem { get; }

    /// <summary>The item that is selected now, or null when the expanded view closed.</summary>
    public MoodboardItem? NewItem { get; }
}

/// <summary>
/// Event data for <see cref="InfiniteMoodboard.ItemInvoked"/>: the item activated by click, tap, Enter or Space.
/// </summary>
public sealed class InfiniteMoodboardItemInvokedEventArgs : RoutedEventArgs
{
    /// <summary>Creates the arguments for invoking <paramref name="item"/> at <paramref name="index"/>.</summary>
    public InfiniteMoodboardItemInvokedEventArgs(RoutedEvent routedEvent, MoodboardItem item, int index)
        : base(routedEvent)
    {
        Item = item ?? throw new ArgumentNullException(nameof(item));
        Index = index;
    }

    /// <summary>The moodboard item the user activated.</summary>
    public MoodboardItem Item { get; }

    /// <summary>The item's index in <see cref="InfiniteMoodboard.Items"/>.</summary>
    public int Index { get; }
}

/// <summary>Integer cell coordinates on the infinite moodboard plane.</summary>
internal readonly record struct MoodboardCellKey(int X, int Y);

/// <summary>Resolved deterministic placement of one infinite cell in world coordinates.</summary>
internal readonly record struct MoodboardCellGeometry(
    MoodboardCellKey Cell,
    int VisibleIndex,
    Rect WorldRect,
    double Depth,
    double AspectRatio);
