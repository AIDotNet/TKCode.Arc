using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using TKCode.Arc.DesignTokens;

namespace TKCode.Arc.Tests.TextFields;

/// <summary>Verifies lazy optional template parts and minimal visual-tree overhead for Input and Field (#256).</summary>
public class FieldPerformanceTests
{
    [AvaloniaFact]
    public void Plain_Input_Omits_Optional_Template_Parts_And_Keeps_Visual_Tree_Minimal()
    {
        var input = new Input { Width = 320 };
        var window = TestHelpers.Show(input);
        try
        {
            var descendants = input.GetVisualDescendants().ToList();
            // FieldLayout -> FieldFrame -> Border -> DockPanel -> ContentPresenter -> ScrollViewer -> ScrollContentPresenter -> Panel -> TextPresenter.
            descendants.Count.ShouldBeLessThanOrEqualTo(9);
            descendants.OfType<FieldLabel>().ShouldBeEmpty();
            descendants.OfType<FieldMessage>().ShouldBeEmpty();
            descendants.OfType<TextBlock>().ShouldBeEmpty();
            descendants.OfType<ContentPresenter>()
                .Where(p => p.Name is FieldFrame.PrefixPart or FieldFrame.SuffixPart)
                .ShouldBeEmpty();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Plain_Field_Omits_Label_And_Message_Rows_At_Rest()
    {
        var field = new Field { Content = new Border { Height = 32 }, Width = 320 };
        var window = TestHelpers.Show(field);
        try
        {
            var descendants = field.GetVisualDescendants().ToList();
            descendants.OfType<FieldLabel>().ShouldBeEmpty();
            descendants.OfType<FieldMessage>().ShouldBeEmpty();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Setting_Optional_Properties_After_Mount_Lazily_Materializes_And_Updates_Parts()
    {
        var input = new Input { Width = 320 };
        var window = TestHelpers.Show(input);
        try
        {
            input.GetVisualDescendants().OfType<FieldLabel>().ShouldBeEmpty();
            input.GetVisualDescendants().OfType<FieldMessage>().ShouldBeEmpty();
            input.GetVisualDescendants().OfType<TextBlock>().ShouldBeEmpty();

            // Label materializes lazily and responds to Size changes.
            input.Label = "Email";
            Dispatcher.UIThread.RunJobs();
            var label = input.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == Field.LabelPart);
            label.Text.ShouldBe("Email");
            label.IsEffectivelyVisible.ShouldBeTrue();
            label.FontSize.ShouldBe(ArcTokens.Get<double>(input, ArcDesignTokenKind.TypeSM), 0.01);

            input.Size = ControlSize.Small;
            Dispatcher.UIThread.RunJobs();
            label.FontSize.ShouldBe(ArcTokens.Get<double>(input, ArcDesignTokenKind.TypeXS), 0.01);

            input.Size = ControlSize.Large;
            Dispatcher.UIThread.RunJobs();
            label.FontSize.ShouldBe(ArcTokens.Get<double>(input, ArcDesignTokenKind.TypeSM), 0.01);
            input.FontSize.ShouldBe(ArcTokens.Get<double>(input, ArcDesignTokenKind.TypeBase), 0.01);

            // Placeholder materializes lazily and hides while Text is non-empty.
            input.PlaceholderText = "you@example.com";
            Dispatcher.UIThread.RunJobs();
            var placeholder = input.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PART_Placeholder");
            placeholder.Text.ShouldBe("you@example.com");
            placeholder.IsVisible.ShouldBeTrue();
            TestHelpers.ColorOf(placeholder.Foreground).ShouldBe(ArcTokens.GetColor(input, ArcDesignTokenKind.TextMuted));

            input.Text = "ada@example.com";
            Dispatcher.UIThread.RunJobs();
            placeholder.IsVisible.ShouldBeFalse();

            input.Text = string.Empty;
            Dispatcher.UIThread.RunJobs();
            placeholder.IsVisible.ShouldBeTrue();

            // Description and ErrorMessage materialize lazily on demand.
            input.Description = "Work email address.";
            Dispatcher.UIThread.RunJobs();
            var description = input.GetVisualDescendants().OfType<FieldMessage>().Single(m => m.Name == Field.DescriptionPart);
            description.IsOpen.ShouldBeTrue();
            description.Bounds.Height.ShouldBeGreaterThan(8);

            input.ErrorMessage = "Enter a valid address.";
            Dispatcher.UIThread.RunJobs();
            var error = input.GetVisualDescendants().OfType<FieldMessage>().Single(m => m.Name == Field.ErrorPart);
            error.IsOpen.ShouldBeTrue();
            error.Bounds.Height.ShouldBeGreaterThan(8);
            input.IsInvalid.ShouldBeTrue();

            // Prefix and Suffix materialize lazily with frame spacing and hide cleanly when cleared.
            var prefix = new TextBlock { Text = "@" };
            var suffix = new TextBlock { Text = ".com" };
            input.Prefix = prefix;
            input.Suffix = suffix;
            Dispatcher.UIThread.RunJobs();
            var frame = TestHelpers.Descendant<FieldFrame>(input);
            var prefixPresenter = TestHelpers.Descendant<ContentPresenter>(frame, FieldFrame.PrefixPart);
            var suffixPresenter = TestHelpers.Descendant<ContentPresenter>(frame, FieldFrame.SuffixPart);
            prefixPresenter.IsVisible.ShouldBeTrue();
            suffixPresenter.IsVisible.ShouldBeTrue();
            prefixPresenter.Margin.Right.ShouldBe(8, 0.01);
            suffixPresenter.Margin.Left.ShouldBe(8, 0.01);

            input.Prefix = null;
            input.Suffix = null;
            Dispatcher.UIThread.RunJobs();
            prefixPresenter.IsVisible.ShouldBeFalse();
            suffixPresenter.IsVisible.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Lazy_Label_Materialization_Joins_And_Updates_Left_Label_Column()
    {
        var labelled = new Input { Label = "Email" };
        var bare = new Input();
        var panel = new StackPanel { Width = 480, Spacing = 12, Children = { labelled, bare } };
        Field.SetLabelPlacement(panel, FormLabelPlacement.Left);
        var window = TestHelpers.Show(panel);
        try
        {
            bare.GetVisualDescendants().OfType<FieldLabel>().ShouldBeEmpty();
            var labelledFrame = TestHelpers.Descendant<FieldFrame>(labelled);
            var bareFrame = TestHelpers.Descendant<FieldFrame>(bare);
            var initialX = labelledFrame.TranslatePoint(default, labelled)!.Value.X;
            initialX.ShouldBeGreaterThan(16);
            bareFrame.TranslatePoint(default, bare)!.Value.X.ShouldBe(initialX, 0.5);

            // Setting a longer label on the previously bare input lazily creates PART_Label and widens both columns.
            bare.Label = "Preferred notification address";
            Dispatcher.UIThread.RunJobs();
            var bareLabel = bare.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == Field.LabelPart);
            bareLabel.IsEffectivelyVisible.ShouldBeTrue();
            var widerX = bareFrame.TranslatePoint(default, bare)!.Value.X;
            widerX.ShouldBeGreaterThan(initialX);
            labelledFrame.TranslatePoint(default, labelled)!.Value.X.ShouldBe(widerX, 0.5);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Lazy_Parts_And_Synced_Brushes_Follow_Light_Dark_Theme_Switching()
    {
        var previousAppearance = ArcTheme.State.Appearance;
        var input = new Input { Width = 320 };
        var window = TestHelpers.Show(input);
        try
        {
            ArcTheme.Apply(t => t.Appearance(ArcAppearance.Light));
            Dispatcher.UIThread.RunJobs();

            input.Label = "Workspace";
            input.PlaceholderText = "acme-corp";
            input.Description = "Lowercase letters and hyphens.";
            input.ErrorMessage = "Name is already taken.";
            input.Focus();
            Dispatcher.UIThread.RunJobs();

            var label = input.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == Field.LabelPart);
            var placeholder = input.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PART_Placeholder");
            var description = input.GetVisualDescendants().OfType<FieldMessage>().Single(m => m.Name == Field.DescriptionPart);
            var error = input.GetVisualDescendants().OfType<FieldMessage>().Single(m => m.Name == Field.ErrorPart);
            var presenter = TestHelpers.Descendant<TextPresenter>(input);
            var frame = TestHelpers.Descendant<FieldFrame>(input);

            var lightForeground = ArcTokens.GetColor(input, ArcDesignTokenKind.Foreground);
            var lightMuted = ArcTokens.GetColor(input, ArcDesignTokenKind.TextMuted);
            var lightDanger = ArcTokens.GetColor(input, ArcDesignTokenKind.Danger);
            var lightSurface = ArcTokens.GetColor(input, ArcDesignTokenKind.Surface);

            TestHelpers.ColorOf(label.Foreground).ShouldBe(lightForeground);
            TestHelpers.ColorOf(placeholder.Foreground).ShouldBe(lightMuted);
            TestHelpers.ColorOf(description.Foreground).ShouldBe(lightMuted);
            TestHelpers.ColorOf(error.Foreground).ShouldBe(lightDanger);
            TestHelpers.ColorOf(presenter.CaretBrush).ShouldBe(lightForeground);
            TestHelpers.ColorOf(presenter.SelectionForegroundBrush).ShouldBe(lightForeground);
            presenter.SelectionBrush.ShouldNotBeNull();
            TestHelpers.ColorOf(frame.Background).ShouldBe(lightSurface);

            ArcTheme.Apply(t => t.Appearance(ArcAppearance.Dark));
            Dispatcher.UIThread.RunJobs();

            var darkForeground = ArcTokens.GetColor(input, ArcDesignTokenKind.Foreground);
            var darkMuted = ArcTokens.GetColor(input, ArcDesignTokenKind.TextMuted);
            var darkDanger = ArcTokens.GetColor(input, ArcDesignTokenKind.Danger);
            var darkSurface = ArcTokens.GetColor(input, ArcDesignTokenKind.Surface);

            darkForeground.ShouldNotBe(lightForeground);
            TestHelpers.ColorOf(label.Foreground).ShouldBe(darkForeground);
            TestHelpers.ColorOf(placeholder.Foreground).ShouldBe(darkMuted);
            TestHelpers.ColorOf(description.Foreground).ShouldBe(darkMuted);
            TestHelpers.ColorOf(error.Foreground).ShouldBe(darkDanger);
            TestHelpers.ColorOf(presenter.CaretBrush).ShouldBe(darkForeground);
            TestHelpers.ColorOf(presenter.SelectionForegroundBrush).ShouldBe(darkForeground);
            TestHelpers.ColorOf(frame.Background).ShouldBe(darkSurface);
        }
        finally
        {
            ArcTheme.Apply(t => t.Appearance(previousAppearance));
            window.Close();
        }
    }
}
