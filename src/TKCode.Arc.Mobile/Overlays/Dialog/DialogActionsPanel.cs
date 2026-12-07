using Avalonia;
using Avalonia.Controls;

namespace TKCode.Arc.Mobile;

/// <summary>
/// Lays out a <see cref="Dialog"/>'s actions: up to two in one row of equal columns when each fits its column, otherwise
/// stacked one above the other at the full width (the layout for three actions and for narrow widths).
/// </summary>
internal sealed class DialogActionsPanel : Panel
{
    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<DialogActionsPanel, double>(nameof(Spacing), 8);

    static DialogActionsPanel()
    {
        AffectsMeasure<DialogActionsPanel>(SpacingProperty);
    }

    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    /// <summary>Whether the actions are stacked (true) or share one row (false) after the last layout.</summary>
    public bool IsStacked { get; private set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        var children = Children;
        var count = 0;
        var spacing = Spacing;
        double naturalSum = 0;
        double maxNaturalWidth = 0;
        var naturalConstraint = new Size(double.PositiveInfinity, availableSize.Height);
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            if (!child.IsVisible)
            {
                continue;
            }
            count++;
            child.Measure(naturalConstraint);
            var w = child.DesiredSize.Width;
            naturalSum += w;
            if (w > maxNaturalWidth)
            {
                maxNaturalWidth = w;
            }
        }
        if (count == 0)
        {
            IsStacked = false;
            return default;
        }
        var column = double.IsInfinity(availableSize.Width) ? double.PositiveInfinity : (availableSize.Width - spacing * (count - 1)) / count;
        IsStacked = count > 2 || maxNaturalWidth > column;
        if (IsStacked)
        {
            double width = 0;
            double height = 0;
            var stackConstraint = new Size(availableSize.Width, double.PositiveInfinity);
            for (var i = 0; i < children.Count; i++)
            {
                var child = children[i];
                if (!child.IsVisible)
                {
                    continue;
                }
                child.Measure(stackConstraint);
                width = Math.Max(width, child.DesiredSize.Width);
                height += child.DesiredSize.Height;
            }
            return new Size(width, height + spacing * (count - 1));
        }
        double rowHeight = 0;
        var colConstraint = new Size(column, availableSize.Height);
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            if (!child.IsVisible)
            {
                continue;
            }
            child.Measure(colConstraint);
            rowHeight = Math.Max(rowHeight, child.DesiredSize.Height);
        }
        return new Size(double.IsInfinity(column) ? naturalSum + spacing * (count - 1) : availableSize.Width, rowHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var children = Children;
        var count = 0;
        for (var i = 0; i < children.Count; i++)
        {
            if (children[i].IsVisible)
            {
                count++;
            }
        }
        if (count == 0)
        {
            return finalSize;
        }
        var spacing = Spacing;
        if (IsStacked)
        {
            double y = 0;
            for (var i = 0; i < children.Count; i++)
            {
                var child = children[i];
                if (!child.IsVisible)
                {
                    continue;
                }
                child.Arrange(new Rect(0, y, finalSize.Width, child.DesiredSize.Height));
                y += child.DesiredSize.Height + spacing;
            }
            return finalSize;
        }
        var column = (finalSize.Width - spacing * (count - 1)) / count;
        var index = 0;
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            if (!child.IsVisible)
            {
                continue;
            }
            child.Arrange(new Rect(index * (column + spacing), 0, column, finalSize.Height));
            index++;
        }
        return finalSize;
    }
}
