using Avalonia;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>
/// One file card inside a <see cref="FolderStack"/>.
/// </summary>
public sealed class FolderStackItem : AvaloniaObject
{
    /// <summary>Optional stable identifier for the file.</summary>
    public static readonly StyledProperty<string?> IdProperty =
        AvaloniaProperty.Register<FolderStackItem, string?>(nameof(Id));

    /// <summary>
    /// The image displayed on the card. When null or while loading, a soft editorial gradient derived from
    /// <see cref="AccentColor"/> and the active theme is shown.
    /// </summary>
    public static readonly StyledProperty<ImageSource?> ImageSourceProperty =
        AvaloniaProperty.Register<FolderStackItem, ImageSource?>(nameof(ImageSource));

    /// <summary>Accessible description of the image, also used as fallback caption when <see cref="Title"/> is null.</summary>
    public static readonly StyledProperty<string?> AltProperty =
        AvaloniaProperty.Register<FolderStackItem, string?>(nameof(Alt));

    /// <summary>Short file name or title shown under the fly-out preview and announced by assistive technology.</summary>
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<FolderStackItem, string?>(nameof(Title));

    /// <summary>
    /// Optional accent tint for the built-in placeholder artwork shown when <see cref="ImageSource"/> is null or loading.
    /// </summary>
    public static readonly StyledProperty<Color?> AccentColorProperty =
        AvaloniaProperty.Register<FolderStackItem, Color?>(nameof(AccentColor));

    /// <summary>Whether the file card can be focused, hovered for lift, and opened in preview (default true).</summary>
    public static readonly StyledProperty<bool> IsEnabledProperty =
        AvaloniaProperty.Register<FolderStackItem, bool>(nameof(IsEnabled), true);

    /// <summary>Whether the file is counted and eligible to be fanned from the folder (default true).</summary>
    public static readonly StyledProperty<bool> IsVisibleProperty =
        AvaloniaProperty.Register<FolderStackItem, bool>(nameof(IsVisible), true);

    /// <inheritdoc cref="IdProperty"/>
    public string? Id
    {
        get => GetValue(IdProperty);
        set => SetValue(IdProperty, value);
    }

    /// <inheritdoc cref="ImageSourceProperty"/>
    public ImageSource? ImageSource
    {
        get => GetValue(ImageSourceProperty);
        set => SetValue(ImageSourceProperty, value);
    }

    /// <inheritdoc cref="AltProperty"/>
    public string? Alt
    {
        get => GetValue(AltProperty);
        set => SetValue(AltProperty, value);
    }

    /// <inheritdoc cref="TitleProperty"/>
    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <inheritdoc cref="AccentColorProperty"/>
    public Color? AccentColor
    {
        get => GetValue(AccentColorProperty);
        set => SetValue(AccentColorProperty, value);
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

    /// <summary>Display label used for the preview caption and button accessible name.</summary>
    internal string DisplayTitle(int fallbackIndex)
    {
        if (!string.IsNullOrWhiteSpace(Title))
        {
            return Title!;
        }
        if (!string.IsNullOrWhiteSpace(Alt))
        {
            return Alt!;
        }
        if (!string.IsNullOrWhiteSpace(Id))
        {
            return Id!;
        }
        return $"File {fallbackIndex + 1}";
    }

    /// <summary>Deterministic hash seed used for placeholder artwork when <see cref="ImageSource"/> is omitted.</summary>
    internal int StableSeed(int fallbackIndex)
    {
        var key = Id ?? Title ?? Alt;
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
/// Event data for <see cref="FolderStack.OpenChanged"/>: whether the folder opened or closed.
/// </summary>
public sealed class FolderStackOpenChangedEventArgs : RoutedEventArgs
{
    /// <summary>Creates the arguments for an open-state transition.</summary>
    public FolderStackOpenChangedEventArgs(RoutedEvent routedEvent, bool isOpen)
        : base(routedEvent)
    {
        IsOpen = isOpen;
    }

    /// <summary>The new open state of the folder.</summary>
    public bool IsOpen { get; }
}

/// <summary>
/// Event data for <see cref="FolderStack.SelectionChanged"/>: the previewed file before and after the change.
/// </summary>
public sealed class FolderStackSelectionChangedEventArgs : RoutedEventArgs
{
    /// <summary>Creates the arguments for a preview selection change.</summary>
    public FolderStackSelectionChangedEventArgs(RoutedEvent routedEvent, FolderStackItem? oldItem, FolderStackItem? newItem)
        : base(routedEvent)
    {
        OldItem = oldItem;
        NewItem = newItem;
    }

    /// <summary>The file that was previewed before the change, or null.</summary>
    public FolderStackItem? OldItem { get; }

    /// <summary>The file that is previewed now, or null when the preview closed.</summary>
    public FolderStackItem? NewItem { get; }
}

/// <summary>
/// Event data for <see cref="FolderStack.ItemInvoked"/>: the file card activated by click, tap, Enter or Space.
/// </summary>
public sealed class FolderStackItemInvokedEventArgs : RoutedEventArgs
{
    /// <summary>Creates the arguments for invoking <paramref name="item"/> at <paramref name="index"/>.</summary>
    public FolderStackItemInvokedEventArgs(RoutedEvent routedEvent, FolderStackItem item, int index)
        : base(routedEvent)
    {
        Item = item ?? throw new ArgumentNullException(nameof(item));
        Index = index;
    }

    /// <summary>The file card the user activated.</summary>
    public FolderStackItem Item { get; }

    /// <summary>The file's zero-based index among visible fanned files.</summary>
    public int Index { get; }
}

/// <summary>Target pose of one card relative to the folder anchor.</summary>
internal readonly record struct FolderCardPose(double X, double Y, double RotateDegrees, double Scale);
