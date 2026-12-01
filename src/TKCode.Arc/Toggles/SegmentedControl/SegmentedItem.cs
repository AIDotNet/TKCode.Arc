using TKCode.Arc.DesignTokens;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Input;
using Avalonia.Media;

namespace TKCode.Arc;

/// <summary>
/// One segment of a <see cref="SegmentedControl"/>: a label and an optional <see cref="Accessory"/>. The control creates
/// one for each option; it is public so that a style can address it (<c>Selector="arc|SegmentedItem:selected"</c>) or
/// retemplate it through the control's <c>ItemContainerTheme</c>. Segments never scale or change weight; only the pill moves.
/// </summary>
public sealed class SegmentedItem : TogglesItem
{
    private protected override (object Margin, object Radius)? FocusRingKeys => (SegmentedControlTokens.Key(SegmentedControlTokenKind.FocusRingMargin), SegmentedControlTokens.Key(SegmentedControlTokenKind.FocusRingRadius));

    /// <summary>Content shown after the label, such as a count or a badge.</summary>
    public static readonly StyledProperty<object?> AccessoryProperty =
        AvaloniaProperty.Register<SegmentedItem, object?>(nameof(Accessory));

    internal static readonly StyledProperty<IBrush?> SelectedItemForegroundProperty =
        SegmentedControl.SelectedItemForegroundProperty.AddOwner<SegmentedItem>();

    /// <inheritdoc cref="AccessoryProperty"/>
    public object? Accessory
    {
        get => GetValue(AccessoryProperty);
        set => SetValue(AccessoryProperty, value);
    }

    private protected override IBrush? SelectedForegroundOverride => GetValue(SelectedItemForegroundProperty);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SelectedItemForegroundProperty)
        {
            RefreshForeground();
        }
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        if (e.Pointer.Type == PointerType.Mouse)
        {
            (Owner as SegmentedControl)?.RaiseIntent(this);
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        (Owner as SegmentedControl)?.RaiseIntent(this);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new TogglesPressedAutomationPeer(this);
}
