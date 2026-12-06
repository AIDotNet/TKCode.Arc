namespace TKCode.Arc;

/// <summary>One group arranged around the outer ring of a <see cref="ChordDiagram"/>.</summary>
public sealed class ChordGroup
{
    /// <summary>Creates an empty group (for XAML).</summary>
    public ChordGroup()
    {
    }

    /// <summary>Creates a group.</summary>
    public ChordGroup(string id, string label, string? category = null)
    {
        Id = id;
        Label = label;
        Category = category;
    }

    /// <summary>Stable identity: keeps the group's arc and ribbons morphing across datasets and identifies <see cref="ChordDiagram.ActiveGroupId"/>.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Display name drawn along the arc, in the legend, and in tooltips.</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>Optional category id matching an entry in <see cref="ChordDiagram.Categories"/> so related groups share a series hue.</summary>
    public string? Category { get; set; }
}

/// <summary>A named category that maps families of <see cref="ChordGroup"/> items to a shared series hue.</summary>
public sealed class ChordCategory
{
    /// <summary>Creates an empty category (for XAML).</summary>
    public ChordCategory()
    {
    }

    /// <summary>Creates a category.</summary>
    public ChordCategory(string id, string label)
    {
        Id = id;
        Label = label;
    }

    /// <summary>Stable category id referenced by <see cref="ChordGroup.Category"/>.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Display name shown in the category legend.</summary>
    public string Label { get; set; } = string.Empty;
}

/// <summary>What changed the isolated group of a <see cref="ChordDiagram"/>.</summary>
public enum ChordActiveGroupChangeSource
{
    /// <summary><see cref="ChordDiagram.ActiveGroupId"/> was set from code or a binding.</summary>
    Code,

    /// <summary>An outer ring arc was clicked or tapped.</summary>
    Arc,

    /// <summary>A chord ribbon was clicked or tapped.</summary>
    Ribbon,

    /// <summary>A legend row was clicked, tapped, or invoked.</summary>
    Legend,

    /// <summary>The keyboard locked or released isolation.</summary>
    Keyboard
}

/// <summary>Arguments of <see cref="ChordDiagram.ActiveGroupChanged"/>.</summary>
public sealed class ChordActiveGroupChangedEventArgs : EventArgs
{
    internal ChordActiveGroupChangedEventArgs(string? groupId, string? previousGroupId, ChordGroup? group, ChordActiveGroupChangeSource changeSource)
    {
        GroupId = groupId;
        PreviousGroupId = previousGroupId;
        Group = group;
        ChangeSource = changeSource;
    }

    /// <summary>Id of the isolated group, or null when isolation was cleared.</summary>
    public string? GroupId { get; }

    /// <summary>Id of the previously isolated group, or null.</summary>
    public string? PreviousGroupId { get; }

    /// <summary>The isolated group, or null when isolation was cleared or the id does not match a group.</summary>
    public ChordGroup? Group { get; }

    /// <summary>What changed the isolated group.</summary>
    public ChordActiveGroupChangeSource ChangeSource { get; }
}
