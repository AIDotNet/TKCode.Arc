using System.Collections.ObjectModel;
using TKCode.Arc.Motion;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia;

namespace TKCode.Arc.Tests.Tables;

public class TreeViewTests
{
    private sealed record Node(string Name, List<Node>? Children = null)
    {
        public override string ToString() => Name;
    }

    private sealed class LiveNode(string name)
    {
        public ObservableCollection<LiveNode> Children { get; } = new();

        public override string ToString() => name;
    }

    private static System.Collections.IEnumerable LiveChildren(object node) => ((LiveNode)node).Children;

    private static TreeViewItem Folder(string name, bool open, params TreeViewItem[] children)
    {
        var folder = new TreeViewItem { Header = name, IsExpanded = open };
        folder.Items.AddRange(children);
        return folder;
    }

    private static TreeView Sample(out TreeViewItem src, out TreeViewItem components, out TreeViewItem readme)
    {
        var tree = new TreeView();
        components = Folder("components", false, new TreeViewItem { Header = "button.tsx" }, new TreeViewItem { Header = "card.tsx" });
        src = Folder("src", true, components, new TreeViewItem { Header = "index.ts" });
        readme = new TreeViewItem { Header = "README.md" };
        tree.Items.Add(src);
        tree.Items.Add(readme);
        return tree;
    }

    private static Window Show(Control control, ArcMotionLevel level = ArcMotionLevel.Off)
    {
        var window = TestHelpers.Show(control, level);
        window.Width = 600;
        window.Height = 700;
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static string[] Labels(TreeView tree) => tree.VisibleRows.Cast<TreeViewNode>().Select(n => n.Label).ToArray();

    private static TreeViewRow Row(TreeView tree, object item) => (TreeViewRow)tree.RowsPanel!.RowFor(item)!;

    [AvaloniaFact]
    public void Inline_Items_Flatten_To_Visible_Rows()
    {
        var tree = Sample(out _, out var components, out _);
        var window = Show(tree);
        try
        {
            Labels(tree).ShouldBe(["src", "components", "index.ts", "README.md"]);
            var node = (TreeViewNode)tree.VisibleRows[1];
            node.Depth.ShouldBe(2);
            node.HasChildren.ShouldBeTrue();
            node.Position.ShouldBe(1);
            node.SetSize.ShouldBe(2);
            var row = Row(tree, components);
            row.Bounds.Height.ShouldBe(38);
            row.Bounds.Top.ShouldBe(38);
            Avalonia.Automation.AutomationProperties.GetName(tree).ShouldBe("File tree");
            tree.CornerRadius.TopLeft.ShouldBe(16);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Keyboard_Follows_The_Tree_Pattern()
    {
        var tree = Sample(out var src, out var components, out var readme);
        var expanded = new List<object>();
        var collapsed = new List<object>();
        tree.ItemExpanded += (_, e) => expanded.Add(e.Item);
        tree.ItemCollapsed += (_, e) => collapsed.Add(e.Item);
        var window = Show(tree);
        try
        {
            Row(tree, src).IsTabStop.ShouldBeTrue();
            Row(tree, components).IsTabStop.ShouldBeFalse();
            Row(tree, src).Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            tree.FocusKey.ShouldBe(components);
            Row(tree, components).IsFocused.ShouldBeTrue();

            // → opens a closed folder, then enters it.
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            components.IsExpanded.ShouldBeTrue();
            expanded.ShouldBe([components]);
            Labels(tree).ShouldBe(["src", "components", "button.tsx", "card.tsx", "index.ts", "README.md"]);
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            ((TreeViewNode)tree.VisibleRows[2]).Label.ShouldBe("button.tsx");
            tree.FocusKey.ShouldBe(((TreeViewNode)tree.VisibleRows[2]).Item);

            // ← goes to the parent, then closes it.
            window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            tree.FocusKey.ShouldBe(components);
            window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            components.IsExpanded.ShouldBeFalse();
            collapsed.ShouldBe([components]);

            window.KeyPressQwerty(PhysicalKey.End, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            tree.FocusKey.ShouldBe(readme);
            window.KeyPressQwerty(PhysicalKey.Home, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            tree.FocusKey.ShouldBe(src);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Enter_Selects_And_Toggles_And_Typeahead_Jumps()
    {
        var tree = Sample(out var src, out var components, out var readme);
        var invoked = new List<object>();
        TreeViewSelectionChangedEventArgs? change = null;
        tree.ItemInvoked += (_, e) => invoked.Add(e.Item);
        tree.SelectionChanged += (_, e) => change = e;
        var window = Show(tree);
        try
        {
            Row(tree, src).Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            tree.SelectedItem.ShouldBe(components);
            components.IsExpanded.ShouldBeTrue();
            invoked.ShouldBe([components]);
            change!.NewItem.ShouldBe(components);
            tree.RowsPanel!.HighlightKey.ShouldBe(components);

            // Space on the same row: invoked again, folder closes.
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            components.IsExpanded.ShouldBeFalse();
            invoked.Count.ShouldBe(2);

            window.KeyTextInput("r");
            Dispatcher.UIThread.RunJobs();
            tree.FocusKey.ShouldBe(readme);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Data_Source_With_Children_Selector()
    {
        var page = new Node("page.tsx");
        var app = new Node("app", [new Node("layout.tsx"), page]);
        var data = new List<Node> { app, new("package.json") };
        var tree = new TreeView { ItemsSource = data, ChildrenSelector = n => ((Node)n).Children };
        var window = Show(tree);
        try
        {
            Labels(tree).ShouldBe(["app", "package.json"]);
            tree.Expand(app);
            Labels(tree).ShouldBe(["app", "layout.tsx", "page.tsx", "package.json"]);
            tree.IsItemExpanded(app).ShouldBeTrue();
            tree.CollapseAll();
            Labels(tree).ShouldBe(["app", "package.json"]);

            // Selecting a hidden node opens its ancestors and highlights it.
            tree.SelectedItem = page;
            Dispatcher.UIThread.RunJobs();
            tree.IsItemExpanded(app).ShouldBeTrue();
            tree.RowsPanel!.HighlightKey.ShouldBe(page);
            tree.ExpandAll();
            Labels(tree).Length.ShouldBe(4);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Thousands_Of_Nodes_Realize_Only_A_Screenful()
    {
        var data = Enumerable.Range(1, 20).Select(f => new Node($"folder-{f}",
            Enumerable.Range(1, 500).Select(i => new Node($"file-{f}-{i}.ts")).ToList())).ToList();
        var tree = new TreeView { ItemsSource = data, ChildrenSelector = n => ((Node)n).Children, MaxHeight = 400 };
        var window = Show(tree);
        try
        {
            tree.ExpandAll();
            Dispatcher.UIThread.RunJobs();
            tree.VisibleRows.Count.ShouldBe(20 + 20 * 500);
            tree.RowsPanel!.RealizedRows.Count().ShouldBeLessThan(40);
            tree.RowsPanel.Bounds.Height.ShouldBe(10020 * 38, 1);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Opening_A_Folder_Grows_Its_Space_On_A_Spring()
    {
        var frames = new ManualFrameClock();
        using var install = frames.Install();
        var tree = Sample(out _, out var components, out var readme);
        var window = Show(tree, ArcMotionLevel.Full);
        try
        {
            var panel = tree.RowsPanel!;
            var before = Row(tree, readme).Bounds.Top;
            tree.Expand(components);
            Dispatcher.UIThread.RunJobs();
            panel.HasRowMotion.ShouldBeTrue();
            frames.Advance(TimeSpan.FromMilliseconds(80));
            Dispatcher.UIThread.RunJobs();
            var moving = Row(tree, readme).Bounds.Top;
            moving.ShouldBeGreaterThan(before);
            moving.ShouldBeLessThan(before + 2 * 38);
            frames.Advance(TimeSpan.FromSeconds(1.5));
            Dispatcher.UIThread.RunJobs();
            Row(tree, readme).Bounds.Top.ShouldBe(before + 2 * 38, 0.5);
            panel.HasRowMotion.ShouldBeFalse();

            // Closing shrinks the space back while the rows fade.
            tree.Collapse(components);
            Dispatcher.UIThread.RunJobs();
            frames.Advance(TimeSpan.FromMilliseconds(80));
            Dispatcher.UIThread.RunJobs();
            Row(tree, readme).Bounds.Top.ShouldBeGreaterThan(before);
            frames.Advance(TimeSpan.FromSeconds(1.5));
            Dispatcher.UIThread.RunJobs();
            Row(tree, readme).Bounds.Top.ShouldBe(before, 0.5);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Changes_Before_The_Next_Layout_Pass_Diff_Against_Rows_Still_Closing()
    {
        var frames = new ManualFrameClock();
        using var install = frames.Install();
        var tree = Sample(out var src, out var components, out var readme);
        var window = Show(tree, ArcMotionLevel.Full);
        try
        {
            tree.Expand(components);
            frames.Advance(TimeSpan.FromSeconds(1.5));
            Dispatcher.UIThread.RunJobs();

            // Both closes land in one dispatcher job: the second diffs while the first one's space is still open.
            tree.Collapse(components);
            tree.Collapse(src);
            Labels(tree).ShouldBe(["src", "README.md"]);
            // components and index.ts still hold their space (button.tsx and card.tsx left with index.ts, their anchor).
            tree.RowsPanel!.RowTop(1).ShouldBe(38 + 2 * 38, 0.5);
            frames.Advance(TimeSpan.FromSeconds(1.5));
            Dispatcher.UIThread.RunJobs();
            Row(tree, readme).Bounds.Top.ShouldBe(38, 0.5);
            tree.RowsPanel.HasRowMotion.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Clicking_A_Folder_Selects_And_Toggles_It()
    {
        var tree = Sample(out _, out var components, out _);
        var invoked = new List<object>();
        tree.ItemInvoked += (_, e) => invoked.Add(e.Item);
        var window = Show(tree);
        try
        {
            var row = Row(tree, components);
            var point = row.TranslatePoint(new Avalonia.Point(60, 20), window)!.Value;
            window.MouseMove(point);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            tree.SelectedItem.ShouldBe(components);
            components.IsExpanded.ShouldBeTrue();
            invoked.ShouldBe([components]);
            tree.FocusKey.ShouldBe(components);
            row.IsFocused.ShouldBeTrue();
            row.Classes.ShouldNotContain(":focus-visible");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Reduced_Motion_Opens_Folders_At_Once()
    {
        var frames = new ManualFrameClock();
        using var install = frames.Install();
        var tree = Sample(out _, out var components, out var readme);
        var window = Show(tree, ArcMotionLevel.Reduced);
        try
        {
            var before = Row(tree, readme).Bounds.Top;
            tree.Expand(components);
            Dispatcher.UIThread.RunJobs();
            tree.RowsPanel!.HasRowMotion.ShouldBeFalse();
            Row(tree, readme).Bounds.Top.ShouldBe(before + 2 * 38, 0.5);
            Row(tree, components).ChevronAngle.ShouldBe(90);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_Tree_Is_Collected_While_Its_Data_Lives_On()
    {
        var docs = new LiveNode("docs");
        docs.Children.Add(new LiveNode("guide.md"));
        var roots = new ObservableCollection<LiveNode> { docs, new("package.json") };
        // One tree listens to the roots, the other only to an open folder's children.
        var rootsTree = TestHelpers.ShowAndClose(() => new TreeView { ItemsSource = roots, ChildrenSelector = LiveChildren });
        var folderTree = TestHelpers.ShowAndClose(() => new TreeView { ItemsSource = new List<LiveNode> { docs }, ChildrenSelector = LiveChildren },
            tree => tree.Expand(docs));
        TestHelpers.Collect(rootsTree, folderTree);
        rootsTree.IsAlive.ShouldBeFalse();
        folderTree.IsAlive.ShouldBeFalse();
        roots.Add(new LiveNode("README.md"));
        docs.Children.Add(new LiveNode("api.md"));
        roots.Count.ShouldBe(3);
    }

    [AvaloniaFact]
    public void A_Tree_Taken_Out_And_Put_Back_Shows_What_Changed_Meanwhile()
    {
        var docs = new LiveNode("docs");
        docs.Children.Add(new LiveNode("guide.md"));
        var roots = new ObservableCollection<LiveNode> { docs, new("package.json") };
        var tree = new TreeView { ItemsSource = roots, ChildrenSelector = LiveChildren };
        var host = new Border { Child = tree };
        var window = Show(host);
        try
        {
            tree.Expand(docs);
            Labels(tree).ShouldBe(["docs", "guide.md", "package.json"]);

            host.Child = null;
            Dispatcher.UIThread.RunJobs();
            roots.Add(new LiveNode("README.md"));
            docs.Children.Add(new LiveNode("api.md"));
            Dispatcher.UIThread.RunJobs();
            // Away from the window the tree does not follow its data.
            Labels(tree).ShouldBe(["docs", "guide.md", "package.json"]);

            host.Child = tree;
            Dispatcher.UIThread.RunJobs();
            Labels(tree).ShouldBe(["docs", "guide.md", "api.md", "package.json", "README.md"]);

            roots.RemoveAt(1);
            docs.Children.RemoveAt(0);
            Dispatcher.UIThread.RunJobs();
            Labels(tree).ShouldBe(["docs", "api.md", "README.md"]);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SelectedItemBackground_Fills_The_Highlight_And_Clearing_Or_Theme_Switch_Returns_To_Theme()
    {
        var previousAppearance = ArcTheme.State.Appearance;
        var tree = Sample(out _, out var components, out _);
        tree.SelectedItem = components;
        var window = Show(tree);
        try
        {
            ArcTheme.Apply(t => t.Appearance(ArcAppearance.Light));
            Dispatcher.UIThread.RunJobs();

            var highlight = tree.RowsPanel!.Highlight;
            var lightThemed = tree.SelectedItemBackground;
            lightThemed.ShouldBeAssignableTo<ISolidColorBrush>();
            TestHelpers.ColorOf(highlight.Fill).ShouldBe(TestHelpers.ColorOf(lightThemed));

            var custom = new SolidColorBrush(Color.Parse("#5B6B8C"));
            tree.SelectedItemBackground = custom;
            Dispatcher.UIThread.RunJobs();
            highlight.Fill.ShouldBeSameAs(custom);

            // Clearing returns to the theme's brush.
            tree.ClearValue(TreeView.SelectedItemBackgroundProperty);
            Dispatcher.UIThread.RunJobs();
            TestHelpers.ColorOf(highlight.Fill).ShouldBe(TestHelpers.ColorOf(lightThemed));

            // Setting null explicitly also falls back to the theme's SelectionFill.
            tree.SelectedItemBackground = custom;
            Dispatcher.UIThread.RunJobs();
            highlight.Fill.ShouldBeSameAs(custom);
            tree.SelectedItemBackground = null;
            Dispatcher.UIThread.RunJobs();
            TestHelpers.ColorOf(highlight.Fill).ShouldBe(TestHelpers.ColorOf(lightThemed));

            // Theme switching updates the selection fill when not locally overridden.
            tree.ClearValue(TreeView.SelectedItemBackgroundProperty);
            Dispatcher.UIThread.RunJobs();
            ArcTheme.Apply(t => t.Appearance(ArcAppearance.Dark));
            Dispatcher.UIThread.RunJobs();
            TestHelpers.ColorOf(highlight.Fill).ShouldNotBe(TestHelpers.ColorOf(lightThemed));
            TestHelpers.ColorOf(highlight.Fill).ShouldBe(TestHelpers.ColorOf(tree.SelectedItemBackground));
        }
        finally
        {
            ArcTheme.Apply(t => t.Appearance(previousAppearance));
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SelectedItemForeground_Colors_Selected_Row_And_Does_Not_Affect_Hovered_Unselected_Rows()
    {
        var tree = Sample(out _, out var components, out var readme);
        tree.SelectedItem = components;
        var window = Show(tree);
        try
        {
            var selectedRow = Row(tree, components);
            var otherRow = Row(tree, readme);
            var themedRest = TestHelpers.ColorOf(tree.RowForeground);
            var themedActive = TestHelpers.ColorOf(tree.RowActiveForeground);

            TestHelpers.ColorOf(selectedRow.LabelForeground).ShouldBe(themedActive);
            TestHelpers.ColorOf(otherRow.LabelForeground).ShouldBe(themedRest);

            var custom = new SolidColorBrush(Color.Parse("#FFD166"));
            tree.SelectedItemForeground = custom;
            Dispatcher.UIThread.RunJobs();
            selectedRow.LabelForeground.ShouldBeSameAs(custom);
            selectedRow.IconForeground.ShouldBeSameAs(custom);
            TestHelpers.ColorOf(otherRow.LabelForeground).ShouldBe(themedRest);

            // Hovering an unselected row must use RowActiveForeground, NOT SelectedItemForeground.
            var otherCenter = otherRow.TranslatePoint(new Point(60, 20), window)!.Value;
            window.MouseMove(otherCenter);
            Dispatcher.UIThread.RunJobs();
            otherRow.IsPointerOver.ShouldBeTrue();
            otherRow.LabelForeground.ShouldNotBeSameAs(custom);
            TestHelpers.ColorOf(otherRow.LabelForeground).ShouldBe(themedActive);

            // Hovering and pressing the selected row must keep SelectedItemForeground.
            var selectedCenter = selectedRow.TranslatePoint(new Point(60, 20), window)!.Value;
            window.MouseMove(selectedCenter);
            Dispatcher.UIThread.RunJobs();
            selectedRow.IsPointerOver.ShouldBeTrue();
            selectedRow.LabelForeground.ShouldBeSameAs(custom);
            window.MouseDown(selectedCenter, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            selectedRow.LabelForeground.ShouldBeSameAs(custom);
            window.MouseUp(selectedCenter, MouseButton.Left);
            window.MouseMove(new Point(0, 0));
            Dispatcher.UIThread.RunJobs();

            // Moving selection moves the custom foreground to the newly selected row.
            tree.SelectedItem = readme;
            Dispatcher.UIThread.RunJobs();
            otherRow.LabelForeground.ShouldBeSameAs(custom);
            otherRow.IconForeground.ShouldBeSameAs(custom);
            selectedRow.LabelForeground.ShouldNotBeSameAs(custom);
            TestHelpers.ColorOf(selectedRow.LabelForeground).ShouldBe(themedRest);

            // Clearing returns to the theme's active foreground.
            tree.ClearValue(TreeView.SelectedItemForegroundProperty);
            Dispatcher.UIThread.RunJobs();
            otherRow.LabelForeground.ShouldNotBeSameAs(custom);
            TestHelpers.ColorOf(otherRow.LabelForeground).ShouldBe(themedActive);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SelectedItemForeground_Applies_To_Templated_Rows_And_Isolates_Hover()
    {
        var tree = Sample(out _, out var components, out var readme);
        tree.ItemTemplate = new FuncDataTemplate<TreeViewItem>((item, _) => new TextBlock { Text = item.Header });
        tree.SelectedItem = components;
        var window = Show(tree);
        try
        {
            var selectedRow = Row(tree, components);
            var otherRow = Row(tree, readme);
            var selectedText = selectedRow.ContentPresenter!.Child.ShouldBeAssignableTo<TextBlock>()!;
            var otherText = otherRow.ContentPresenter!.Child.ShouldBeAssignableTo<TextBlock>()!;
            var themedRest = TestHelpers.ColorOf(tree.RowForeground);
            var themedActive = TestHelpers.ColorOf(tree.RowActiveForeground);

            var custom = new SolidColorBrush(Color.Parse("#FFD166"));
            tree.SelectedItemForeground = custom;
            Dispatcher.UIThread.RunJobs();
            selectedText.Foreground.ShouldBeSameAs(custom);
            TestHelpers.ColorOf(otherText.Foreground).ShouldBe(themedRest);

            // Hovering the unselected templated row uses RowActiveForeground, not SelectedItemForeground.
            var otherCenter = otherRow.TranslatePoint(new Point(60, 20), window)!.Value;
            window.MouseMove(otherCenter);
            Dispatcher.UIThread.RunJobs();
            otherText.Foreground.ShouldNotBeSameAs(custom);
            TestHelpers.ColorOf(otherText.Foreground).ShouldBe(themedActive);

            // Hovering the selected templated row keeps SelectedItemForeground.
            var selectedCenter = selectedRow.TranslatePoint(new Point(60, 20), window)!.Value;
            window.MouseMove(selectedCenter);
            Dispatcher.UIThread.RunJobs();
            selectedText.Foreground.ShouldBeSameAs(custom);

            tree.ClearValue(TreeView.SelectedItemForegroundProperty);
            Dispatcher.UIThread.RunJobs();
            selectedText.Foreground.ShouldNotBeSameAs(custom);
            TestHelpers.ColorOf(selectedText.Foreground).ShouldBe(themedActive);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_Selected_Brushes_Can_Be_Set_In_Xaml()
    {
        var tree = AvaloniaRuntimeXamlLoader.Parse<TreeView>("""
            <arc:TreeView xmlns="https://github.com/avaloniaui" xmlns:arc="https://github.com/AIDotNet/TKCode.Arc"
                          SelectedItemBackground="#5B6B8C" SelectedItemForeground="#FFD166">
                <arc:TreeViewItem Header="src" />
                <arc:TreeViewItem Header="README.md" />
            </arc:TreeView>
            """);
        tree.SelectedItem = tree.Items[0];
        var window = Show(tree);
        try
        {
            TestHelpers.ColorOf(tree.RowsPanel!.Highlight.Fill).ShouldBe(Color.Parse("#5B6B8C"));
            TestHelpers.ColorOf(Row(tree, tree.Items[0]).LabelForeground).ShouldBe(Color.Parse("#FFD166"));
            TestHelpers.ColorOf(Row(tree, tree.Items[1]).LabelForeground).ShouldNotBe(Color.Parse("#FFD166"));
        }
        finally
        {
            window.Close();
        }
    }
}
