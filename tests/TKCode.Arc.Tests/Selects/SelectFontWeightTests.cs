using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace TKCode.Arc.Tests.Selects;

/// <summary>#218: FontWeight set on select fields applies to their dropdown menu items and width measurement.</summary>
public class SelectFontWeightTests
{
    private static readonly string[] s_items = ["select1", "select2", "A wider option label for width checks"];

    private static Window Show(Control control)
    {
        var window = TestHelpers.Show(new StackPanel { Margin = new Thickness(20), Children = { control } });
        window.Width = 900;
        window.Height = 700;
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static SelectOptionView Options(Window window) => TestHelpers.Descendant<SelectOptionView>(window);

    private static Border Surface(Window window) =>
        Options(window).GetVisualAncestors().OfType<Border>().First(b => b.Name == "PART_Surface");

    [AvaloniaFact]
    public void Select_FontWeight_Applies_To_Options_And_Updates_Dynamically()
    {
        var select = new Select
        {
            MinWidth = 100,
            Width = 100,
            FontWeight = FontWeight.SemiBold,
            Items =
            {
                new SelectItem { Content = "select1", Value = "0" },
                new SelectItem { Content = "select2", Value = "1" },
                new SelectItem { Content = "A wider option label for width checks", Value = "2" }
            },
            SelectedIndex = 1
        };
        var window = Show(select);
        try
        {
            select.IsOpen = true;
            Dispatcher.UIThread.RunJobs();

            var options = Options(window);
            options.LabelFontWeight.ShouldBe(FontWeight.SemiBold);
            options.EffectiveLabelFontWeight.ShouldBe(FontWeight.SemiBold);

            select.FontWeight = FontWeight.Normal;
            Dispatcher.UIThread.RunJobs();
            options.EffectiveLabelFontWeight.ShouldBe(FontWeight.Normal);
            var normalWidth = Surface(window).Width;

            select.FontWeight = FontWeight.Black;
            Dispatcher.UIThread.RunJobs();
            options.EffectiveLabelFontWeight.ShouldBe(FontWeight.Black);
            Surface(window).Width.ShouldBeGreaterThanOrEqualTo(normalWidth);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Select_Inherited_FontWeight_From_Ancestor_Applies_To_Options()
    {
        var select = new Select { Width = 140, ItemsSource = s_items, SelectedIndex = 0 };
        var host = new StackPanel { Children = { select } };
        TextElement.SetFontWeight(host, FontWeight.SemiBold);
        var window = Show(host);
        try
        {
            select.IsOpen = true;
            Dispatcher.UIThread.RunJobs();
            Options(window).EffectiveLabelFontWeight.ShouldBe(FontWeight.SemiBold);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Combobox_And_MultiSelect_FontWeight_Apply_To_Options()
    {
        var combo = new Combobox { Width = 140, FontWeight = FontWeight.SemiBold, ItemsSource = s_items };
        var comboWindow = Show(combo);
        try
        {
            combo.IsOpen = true;
            Dispatcher.UIThread.RunJobs();
            var options = Options(comboWindow);
            options.EffectiveLabelFontWeight.ShouldBe(FontWeight.SemiBold);

            combo.FontWeight = FontWeight.Bold;
            Dispatcher.UIThread.RunJobs();
            options.EffectiveLabelFontWeight.ShouldBe(FontWeight.Bold);
        }
        finally
        {
            comboWindow.Close();
        }

        var multi = new MultiSelect { Width = 140, FontWeight = FontWeight.SemiBold, ItemsSource = s_items };
        var multiWindow = Show(multi);
        try
        {
            multi.IsOpen = true;
            Dispatcher.UIThread.RunJobs();
            var options = Options(multiWindow);
            options.EffectiveLabelFontWeight.ShouldBe(FontWeight.SemiBold);

            multi.FontWeight = FontWeight.Bold;
            Dispatcher.UIThread.RunJobs();
            options.EffectiveLabelFontWeight.ShouldBe(FontWeight.Bold);
        }
        finally
        {
            multiWindow.Close();
        }
    }

    private sealed record Node(string Name, IReadOnlyList<Node>? Children = null);

    [AvaloniaFact]
    public void Cascader_And_TreeSelect_FontWeight_Apply_To_Menu_Items()
    {
        var roots = new[] { new Node("Root", [new Node("Child")]) };
        var cascader = new Cascader
        {
            Width = 140,
            FontWeight = FontWeight.SemiBold,
            ItemsSource = roots,
            ChildrenSelector = n => ((Node)n).Children,
            TextSelector = n => ((Node)n).Name,
            ValueSelector = n => ((Node)n).Name
        };
        var cascaderWindow = Show(cascader);
        try
        {
            cascader.IsOpen = true;
            Dispatcher.UIThread.RunJobs();
            var options = Options(cascaderWindow);
            options.EffectiveLabelFontWeight.ShouldBe(FontWeight.SemiBold);

            cascader.FontWeight = FontWeight.Bold;
            Dispatcher.UIThread.RunJobs();
            options.EffectiveLabelFontWeight.ShouldBe(FontWeight.Bold);
        }
        finally
        {
            cascaderWindow.Close();
        }

        var tree = new TreeSelect
        {
            Width = 140,
            FontWeight = FontWeight.SemiBold,
            ItemsSource = roots,
            ChildrenSelector = n => ((Node)n).Children,
            TextSelector = n => ((Node)n).Name,
            ValueSelector = n => ((Node)n).Name
        };
        var treeWindow = Show(tree);
        try
        {
            tree.IsOpen = true;
            Dispatcher.UIThread.RunJobs();
            tree.Palette.FontWeight.ShouldBe(FontWeight.SemiBold);

            tree.FontWeight = FontWeight.Bold;
            Dispatcher.UIThread.RunJobs();
            tree.Palette.FontWeight.ShouldBe(FontWeight.Bold);
        }
        finally
        {
            treeWindow.Close();
        }
    }

    [AvaloniaFact]
    public void MorphSelect_Keeps_Its_Medium_Option_FontWeight_By_Default()
    {
        var morph = new MorphSelect { Width = 180, ItemsSource = s_items, SelectedIndex = 0 };
        var window = Show(morph);
        try
        {
            morph.IsOpen = true;
            Dispatcher.UIThread.RunJobs();
            morph.OptionView!.EffectiveLabelFontWeight.ShouldBe(FontWeight.Medium);
        }
        finally
        {
            window.Close();
        }
    }
}
