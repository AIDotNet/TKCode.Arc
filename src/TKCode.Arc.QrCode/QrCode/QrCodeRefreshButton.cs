using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

/// <summary>
/// Action button rendered inside <see cref="QrCode"/>'s expired and error overlays. Styled directly from
/// <see cref="ArcDesign"/> tokens with a <see cref="LazyFocusRing"/> so <c>TKCode.Arc.QrCode</c> depends only on
/// <c>TKCode.Arc.Core</c> and works in both desktop and mobile applications.
/// </summary>
[TemplatePart(RootPart, typeof(Panel))]
internal sealed class QrCodeRefreshButton : Avalonia.Controls.Button
{
    public const string RootPart = "PART_Root";

    private readonly LazyFocusRing _focusRing;

    public QrCodeRefreshButton()
    {
        _focusRing = new LazyFocusRing(this, QrCodeTokenKind.RefreshButtonFocusRingMargin, ArcDesignTokenKind.RadiusControl);
    }

    protected override Type StyleKeyOverride => typeof(QrCodeRefreshButton);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _focusRing.Attach(e.NameScope.Find<Panel>(RootPart));
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _focusRing.Update();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _focusRing.Update();
    }
}
