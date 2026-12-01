using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using AvaloniaButton = Avalonia.Controls.Button;

namespace TKCode.Arc;

/// <summary>
/// Minimize, maximize / restore or close in a <see cref="WindowCaptionButtons"/>: a square, unfocusable ghost button with
/// a glyph. It is its own type so the caption buttons' theme owns its look (close turns danger under the pointer) without
/// restyling Arc's <c>Button</c>. In the Rectangle shape (<see cref="WindowCaptionButtons.CaptionButtonVariant"/>) it is a
/// flat rectangle as tall as its bar, and close turns solid danger.
/// </summary>
[PseudoClasses(WindowCaptionButtons.RectanglePseudoClass)]
internal sealed class WindowCaptionButton : AvaloniaButton
{
    // The template binds it to the owning WindowCaptionButtons, so the button's own theme can style both shapes.
    public static readonly StyledProperty<CaptionButtonVariant> VariantProperty =
        AvaloniaProperty.Register<WindowCaptionButton, CaptionButtonVariant>(nameof(Variant));

    public CaptionButtonVariant Variant
    {
        get => GetValue(VariantProperty);
        set => SetValue(VariantProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == VariantProperty)
        {
            PseudoClasses.Set(WindowCaptionButtons.RectanglePseudoClass,
                change.GetNewValue<CaptionButtonVariant>() == CaptionButtonVariant.Rectangle);
        }
    }
}
