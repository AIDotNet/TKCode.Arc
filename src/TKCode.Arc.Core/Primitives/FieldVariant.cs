namespace TKCode.Arc;

/// <summary>Chrome of a select-like field's trigger (<c>Select</c>, <c>Combobox</c>, <c>MultiSelect</c>, <c>DropdownMenu</c>).</summary>
public enum FieldVariant
{
    /// <summary>A bordered box on the surface color: Arc's look (default).</summary>
    Outline,

    /// <summary>
    /// No border and no fill at rest: the value and the chevron only, as wide as the content needs. Hover, press and open show
    /// a muted fill; the keyboard focus ring stays visible.
    /// </summary>
    Ghost
}
