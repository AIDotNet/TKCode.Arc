using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using TKCode.Arc.Motion;

namespace TKCode.Arc.Tests.Tables;

public class ReorderableListTests
{
    private static ObservableCollection<ReorderableListEntry> Entries() =>
    [
        new("a", "Ship pricing page", "Marketing"),
        new("b", "Review onboarding flow"),
        new("c", "Migrate billing webhooks"),
        new("d", "Write launch notes")
    ];

    private static (ReorderableList List, Window Window) Show(ReorderableList list)
    {
        list.Width = 360;
        var window = TestHelpers.Show(list);
        window.Width = 500;
        window.Height = 500;
        Dispatcher.UIThread.RunJobs();
        return (list, window);
    }

    private static ReorderableListHandle Handle(ReorderableList list, int index) =>
        ((ReorderableListItem)list.ContainerFromIndex(index)!).Handle!;

    private static string Order(IEnumerable<ReorderableListEntry> items) => string.Concat(items.Select(i => i.Id));

    [AvaloniaFact]
    public void Rows_Show_Arc_Geometry_Positions_And_Grip_Names()
    {
        var (list, window) = Show(new ReorderableList { ItemsSource = Entries() });
        try
        {
            var row = (ReorderableListItem)list.ContainerFromIndex(0)!;
            row.Bounds.Height.ShouldBe(56, 0.5);
            row.Bounds.Width.ShouldBe(360, 0.5);
            ((ReorderableListItem)list.ContainerFromIndex(1)!).Bounds.Y.ShouldBe(64, 0.5);
            Handle(list, 0).Bounds.Width.ShouldBe(40);
            row.PositionText.ShouldBe("01");
            ((ReorderableListItem)list.ContainerFromIndex(3)!).PositionText.ShouldBe("04");
            Avalonia.Automation.AutomationProperties.GetName(Handle(list, 0))
                    .ShouldBe("Reorder Ship pricing page. Position 1 of 4. Use arrow keys.");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Arrow_Keys_Move_At_Once_And_Keep_Focus()
    {
        var items = Entries();
        var events = new List<ReorderableListReorderedEventArgs>();
        var (list, window) = Show(new ReorderableList { ItemsSource = items });
        list.Reordered += (_, e) => events.Add(e);
        try
        {
            Handle(list, 0).Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Order(items).ShouldBe("bacd");
            events.Single().OldIndex.ShouldBe(0);
            events.Single().NewIndex.ShouldBe(1);
            Handle(list, 1).IsFocused.ShouldBeTrue();
            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Order(items).ShouldBe("bcad");
            ((ReorderableListItem)list.ContainerFromIndex(2)!).PositionText.ShouldBe("03");
            window.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Order(items).ShouldBe("bacd");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Space_Picks_Up_Arrows_Preview_Space_Drops()
    {
        var items = Entries();
        var (list, window) = Show(new ReorderableList { ItemsSource = items });
        var announcer = list.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == ReorderableList.AnnouncerPart);
        try
        {
            Handle(list, 0).Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            list.IsDragging.ShouldBeTrue();
            ((ReorderableListItem)list.ContainerFromIndex(0)!).Classes.Contains(":lifted").ShouldBeTrue();
            announcer.Text!.ShouldStartWith("Picked up Ship pricing page");
            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Order(items).ShouldBe("abcd");
            ((ReorderableListItem)list.ContainerFromIndex(0)!).PositionText.ShouldBe("03");
            ((ReorderableListItem)list.ContainerFromIndex(0)!).Offset.ShouldBe(128, 0.5);
            ((ReorderableListItem)list.ContainerFromIndex(1)!).Offset.ShouldBe(-64, 0.5);
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Order(items).ShouldBe("bcad");
            list.IsDragging.ShouldBeFalse();
            announcer.Text.ShouldBe("Ship pricing page dropped at position 3 of 4.");
            Handle(list, 2).IsFocused.ShouldBeTrue();
            ((ReorderableListItem)list.ContainerFromIndex(2)!).Offset.ShouldBe(0, 0.5);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Escape_Cancels_A_Pick_Up()
    {
        var items = Entries();
        var (list, window) = Show(new ReorderableList { ItemsSource = items });
        try
        {
            Handle(list, 1).Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.End, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Order(items).ShouldBe("abcd");
            list.IsDragging.ShouldBeFalse();
            ((ReorderableListItem)list.ContainerFromIndex(1)!).Offset.ShouldBe(0, 0.5);
            ((ReorderableListItem)list.ContainerFromIndex(1)!).PositionText.ShouldBe("02");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Pointer_Drag_On_The_Grip_Reorders()
    {
        var items = Entries();
        var (list, window) = Show(new ReorderableList { ItemsSource = items });
        try
        {
            var handle = Handle(list, 0);
            var start = handle.TranslatePoint(new Point(20, 20), window)!.Value;
            window.MouseDown(start, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            list.IsDragging.ShouldBeTrue();
            window.MouseMove(start + new Vector(0, 40));
            window.MouseMove(start + new Vector(0, 100));
            window.MouseMove(start + new Vector(0, 140));
            Dispatcher.UIThread.RunJobs();
            ((ReorderableListItem)list.ContainerFromIndex(0)!).Offset.ShouldBe(140, 0.5);
            ((ReorderableListItem)list.ContainerFromIndex(2)!).PositionText.ShouldBe("02");
            window.MouseUp(start + new Vector(0, 140), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Order(items).ShouldBe("bcad");
            list.IsDragging.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Immutable_Sources_Only_Report_The_Move()
    {
        var items = Entries().ToArray();
        var events = new List<ReorderableListReorderedEventArgs>();
        var (list, window) = Show(new ReorderableList { ItemsSource = items });
        list.Reordered += (_, e) => events.Add(e);
        try
        {
            Handle(list, 3).Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Order(items).ShouldBe("abcd");
            events.Single().NewIndex.ShouldBe(2);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Inline_Items_Are_Reordered()
    {
        var list = new ReorderableList();
        list.Items.Add("One");
        list.Items.Add("Two");
        list.Items.Add("Three");
        var (_, window) = Show(list);
        try
        {
            list.MoveItem(0, 2);
            Dispatcher.UIThread.RunJobs();
            list.Items.Cast<string>().ShouldBe(["Two", "Three", "One"]);
        }
        finally
        {
            window.Close();
        }
    }

    // #193: inside a height-limited ScrollViewer the lifted row and its shadow are drawn in the window's overlay layer, so
    // the scroll viewport does not clip them; the other rows keep clipping, and the reorder itself is unchanged.

    private static ObservableCollection<ReorderableListEntry> ManyEntries() =>
        new("abcdefghijkl".Select(c => new ReorderableListEntry(c.ToString(), $"Task {c}", "Detail")));

    private static (ReorderableList List, ScrollViewer Scroller, Window Window) ShowScrolled(
        ObservableCollection<ReorderableListEntry> items, double offset = 128)
    {
        var list = new ReorderableList { ItemsSource = items, Width = 360 };
        var scroller = new ScrollViewer
        {
            Height = 200,
            Width = 380,
            Margin = new Thickness(40),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            Content = list
        };
        var window = TestHelpers.Show(scroller);
        window.Width = 500;
        window.Height = 500;
        Dispatcher.UIThread.RunJobs();
        scroller.Offset = new Vector(0, offset);
        Dispatcher.UIThread.RunJobs();
        return (list, scroller, window);
    }

    private static Rect InWindow(Visual visual, Window window) =>
        new Rect(visual.Bounds.Size).TransformToAABB(visual.TransformToVisual(window)!.Value);

    private static Visual TemplateRoot(ReorderableListItem row) => row.GetVisualChildren().First();

    [AvaloniaFact]
    public void Dragged_Row_Is_Drawn_Above_The_Scroll_Viewport()
    {
        // Scrolled to the end (760px of rows in a 200px viewport), so holding the row at the bottom edge does not
        // auto-scroll and the geometry stays exact.
        var items = ManyEntries();
        var (list, scroller, window) = ShowScrolled(items, offset: 560);
        try
        {
            var row = (ReorderableListItem)list.ContainerFromIndex(9)!;
            var start = row.Handle!.TranslatePoint(new Point(20, 20), window)!.Value;
            window.MouseDown(start, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            var preview = list.DragPreview.ShouldNotBeNull();
            // The preview lives on the window's overlay layer, outside the scroll viewer; the row in the list is the
            // transparent stand-in that keeps the springs, capture and focus.
            preview.Layer.ShouldBeOfType<OverlayLayer>();
            preview.GetVisualAncestors().ShouldNotContain(scroller);
            preview.GetVisualAncestors().ShouldContain(window);
            preview.IsHitTestVisible.ShouldBeFalse();
            row.Opacity.ShouldBe(0);

            window.MouseMove(start + new Vector(0, 60));
            window.MouseMove(start + new Vector(0, 200));
            Dispatcher.UIThread.RunJobs();
            // Clamped 24px past the list's end, as before.
            row.Offset.ShouldBe(152, 0.5);
            // The preview covers the row exactly (scroll offset included) and reaches past the bottom of the viewport.
            var drawn = InWindow(preview, window);
            var model = InWindow(TemplateRoot(row), window);
            drawn.Top.ShouldBe(model.Top, 0.5);
            drawn.Left.ShouldBe(model.Left, 0.5);
            drawn.Width.ShouldBe(model.Width, 0.5);
            drawn.Height.ShouldBe(model.Height, 0.5);
            var viewport = InWindow(scroller, window);
            drawn.Top.ShouldBe(viewport.Top + 576 - 560 + 152, 0.5);
            drawn.Bottom.ShouldBe(viewport.Bottom + 24, 0.5);

            // Scrolling under a held row: the preview follows the row after the layout pass.
            scroller.Offset = new Vector(0, 500);
            Dispatcher.UIThread.RunJobs();
            InWindow(preview, window).Top.ShouldBe(InWindow(TemplateRoot(row), window).Top, 0.5);
            scroller.Offset = new Vector(0, 560);
            Dispatcher.UIThread.RunJobs();

            window.MouseUp(start + new Vector(0, 200), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Order(items).ShouldBe("abcdefghiklj");
            list.IsDragging.ShouldBeFalse();
            list.DragPreview.ShouldBeNull();
            preview.GetVisualParent().ShouldBeNull();
            preview.Layer.Children.ShouldNotContain(preview);
            for (var i = 0; i < items.Count; i++)
            {
                var container = (ReorderableListItem)list.ContainerFromIndex(i)!;
                container.Opacity.ShouldBe(1);
                container.Preview.ShouldBeNull();
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Preview_Covers_The_Row_In_A_Right_To_Left_Window()
    {
        // The overlay layer undoes its RTL parent's mirror; the preview must still land on the row, unmirrored.
        var items = ManyEntries();
        var (list, _, window) = ShowScrolled(items, offset: 560);
        window.FlowDirection = Avalonia.Media.FlowDirection.RightToLeft;
        Dispatcher.UIThread.RunJobs();
        try
        {
            var row = (ReorderableListItem)list.ContainerFromIndex(9)!;
            var start = row.Handle!.TranslatePoint(new Point(20, 20), window)!.Value;
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(start + new Vector(0, 200));
            Dispatcher.UIThread.RunJobs();
            var preview = list.DragPreview.ShouldNotBeNull();
            preview.FlowDirection.ShouldBe(Avalonia.Media.FlowDirection.LeftToRight);
            var drawn = InWindow(preview, window);
            var model = InWindow(TemplateRoot(row), window);
            drawn.Left.ShouldBe(model.Left, 0.5);
            drawn.Right.ShouldBe(model.Right, 0.5);
            drawn.Top.ShouldBe(model.Top, 0.5);
            // Same orientation: the row's local origin maps to the same window point through both.
            var viaPreview = new Point(0, 0).Transform(preview.TransformToVisual(window)!.Value);
            var viaRow = new Point(0, 0).Transform(TemplateRoot(row).TransformToVisual(window)!.Value);
            viaPreview.X.ShouldBe(viaRow.X, 0.5);
            viaPreview.Y.ShouldBe(viaRow.Y, 0.5);
            window.MouseUp(start + new Vector(0, 200), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Order(items).ShouldBe("abcdefghiklj");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Escape_During_A_Pointer_Drag_Removes_The_Preview()
    {
        var items = ManyEntries();
        var (list, _, window) = ShowScrolled(items);
        try
        {
            var row = (ReorderableListItem)list.ContainerFromIndex(3)!;
            var start = row.Handle!.TranslatePoint(new Point(20, 20), window)!.Value;
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(start + new Vector(0, 100));
            Dispatcher.UIThread.RunJobs();
            var preview = list.DragPreview.ShouldNotBeNull();
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            list.IsDragging.ShouldBeFalse();
            preview.GetVisualParent().ShouldBeNull();
            row.Opacity.ShouldBe(1);
            row.Preview.ShouldBeNull();
            window.MouseUp(start + new Vector(0, 100), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Order(items).ShouldBe("abcdefghijkl");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Keyboard_Pick_Up_Uses_The_Preview_And_Escape_Removes_It()
    {
        var items = ManyEntries();
        var (list, _, window) = ShowScrolled(items);
        try
        {
            var row = (ReorderableListItem)list.ContainerFromIndex(3)!;
            row.Handle!.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            var preview = list.DragPreview.ShouldNotBeNull();
            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            InWindow(preview, window).Top.ShouldBe(InWindow(TemplateRoot(row), window).Top, 0.5);
            row.Handle.IsFocused.ShouldBeTrue();
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            list.DragPreview.ShouldBeNull();
            preview.GetVisualParent().ShouldBeNull();
            row.Opacity.ShouldBe(1);
            Order(items).ShouldBe("abcdefghijkl");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Losing_Pointer_Capture_Ends_The_Drag_And_Removes_The_Preview()
    {
        var items = ManyEntries();
        var (list, _, window) = ShowScrolled(items);
        try
        {
            var row = (ReorderableListItem)list.ContainerFromIndex(3)!;
            IPointer? pointer = null;
            row.Handle!.AddHandler(InputElement.PointerPressedEvent, (_, e) => pointer = e.Pointer,
                Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
            var start = row.Handle.TranslatePoint(new Point(20, 20), window)!.Value;
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(start + new Vector(0, 70));
            Dispatcher.UIThread.RunJobs();
            var preview = list.DragPreview.ShouldNotBeNull();
            pointer.ShouldNotBeNull().Capture(null);
            Dispatcher.UIThread.RunJobs();
            list.IsDragging.ShouldBeFalse();
            preview.GetVisualParent().ShouldBeNull();
            foreach (var container in list.GetRealizedContainers().OfType<ReorderableListItem>())
            {
                container.Opacity.ShouldBe(1);
            }
            window.MouseUp(start + new Vector(0, 70), MouseButton.Left);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Removing_The_List_Mid_Drag_Cancels_And_Removes_The_Preview()
    {
        var items = ManyEntries();
        var (list, scroller, window) = ShowScrolled(items);
        try
        {
            var row = (ReorderableListItem)list.ContainerFromIndex(3)!;
            var start = row.Handle!.TranslatePoint(new Point(20, 20), window)!.Value;
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(start + new Vector(0, 110));
            Dispatcher.UIThread.RunJobs();
            var preview = list.DragPreview.ShouldNotBeNull();
            var layer = preview.Layer;
            window.Content = null;
            Dispatcher.UIThread.RunJobs();
            list.IsDragging.ShouldBeFalse();
            preview.GetVisualParent().ShouldBeNull();
            layer.Children.OfType<ReorderableListDragPreview>().ShouldBeEmpty();
            row.Opacity.ShouldBe(1);
            Order(items).ShouldBe("abcdefghijkl");
            window.MouseUp(start + new Vector(0, 110), MouseButton.Left);
            _ = scroller;
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Dragging_Leaves_Nothing_Behind_On_The_Window()
    {
        // The list itself is not a good probe here: Avalonia's headless mouse keeps the element it last pressed alive (a
        // plain press and release on a grip does that, preview or not). The previews must go: nothing but the drag holds them.
        var clock = new ManualFrameClock();
        using var installed = clock.Install();
        var window = TestHelpers.Show(new Border(), ArcMotionLevel.Full);
        window.Width = 500;
        window.Height = 500;
        try
        {
            var previews = DragTwiceAndRemove(window, clock);
            clock.Advance(TimeSpan.FromSeconds(0.2));
            TestHelpers.Collect(previews);
            previews.ShouldAllBe(p => !p.IsAlive);
            OverlayLayer.GetOverlayLayer(window)?.Children.OfType<ReorderableListDragPreview>().ShouldBeEmpty();
        }
        finally
        {
            window.Close();
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference[] DragTwiceAndRemove(Window window, ManualFrameClock clock)
    {
        var list = new ReorderableList { ItemsSource = ManyEntries(), Width = 360 };
        window.Content = new ScrollViewer { Height = 200, Content = list };
        Dispatcher.UIThread.RunJobs();
        var start = ((ReorderableListItem)list.ContainerFromIndex(1)!).Handle!.TranslatePoint(new Point(20, 20), window)!.Value;
        window.MouseDown(start, MouseButton.Left);
        clock.Advance(TimeSpan.FromSeconds(0.3));
        window.MouseMove(start + new Vector(0, 70));
        clock.Advance(TimeSpan.FromSeconds(0.3));
        Dispatcher.UIThread.RunJobs();
        var first = new WeakReference(list.DragPreview.ShouldNotBeNull());
        window.MouseUp(start + new Vector(0, 70), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        list.DragPreview.ShouldBeNull();
        clock.Advance(TimeSpan.FromSeconds(1.5));
        Dispatcher.UIThread.RunJobs();
        // A second drag, cut short by removing the list.
        start = ((ReorderableListItem)list.ContainerFromIndex(2)!).Handle!.TranslatePoint(new Point(20, 20), window)!.Value;
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + new Vector(0, 30));
        clock.Advance(TimeSpan.FromSeconds(0.3));
        Dispatcher.UIThread.RunJobs();
        var second = new WeakReference(list.DragPreview.ShouldNotBeNull());
        window.Content = null;
        Dispatcher.UIThread.RunJobs();
        list.DragPreview.ShouldBeNull();
        window.MouseUp(start + new Vector(0, 30), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        return [first, second];
    }

    // #250: the drag preview's VisualBrush must not paint PART_Lift's floating shadow (which _shadow already draws) or
    // leak PART_Row's resting shadow into sharp bottom-left / bottom-right corner triangles outside the row's rounded rect.

    [AvaloniaFact]
    public void Drag_Preview_Excludes_Lift_Layer_From_Brush_And_Clips_Image_To_Row_Corners()
    {
        var items = Entries();
        var (list, window) = Show(new ReorderableList { ItemsSource = items });
        try
        {
            var row = (ReorderableListItem)list.ContainerFromIndex(0)!;
            var partRow = TestHelpers.Descendant<Border>(row, "PART_Row");
            var start = row.Handle!.TranslatePoint(new Point(20, 20), window)!.Value;
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(start + new Vector(0, 50));
            Dispatcher.UIThread.RunJobs();

            var preview = list.DragPreview.ShouldNotBeNull();
            var lift = row.LiftLayer.ShouldNotBeNull();
            var shadow = preview.Children[0].ShouldBeOfType<Border>();
            var image = preview.Children[1].ShouldBeOfType<Border>();
            var brush = image.Background.ShouldBeOfType<VisualBrush>();

            // The brush targets PART_Row, never PART_Layers / PART_Lift, so ShadowFloating is neither clipped nor doubled.
            brush.Visual.ShouldBeSameAs(partRow);
            brush.Visual.ShouldNotBeSameAs(lift);
            brush.Visual!.GetVisualDescendants().ShouldNotContain(lift);

            // The image border matches PART_Row's rounded corners (clipping any resting shadow spandrels inside the brush)
            // and draws PART_Row's outer resting shadow unclipped outside those corners.
            partRow.CornerRadius.TopLeft.ShouldBeGreaterThan(0);
            image.CornerRadius.ShouldBe(partRow.CornerRadius);
            image.BoxShadow.ShouldBe(partRow.BoxShadow);

            // The floating shadow border mirrors PART_Lift unclipped at the row's full size.
            shadow.CornerRadius.ShouldBe(lift.CornerRadius);
            shadow.BoxShadow.ShouldBe(lift.BoxShadow);
            shadow.Opacity.ShouldBe(1);
            shadow.Width.ShouldBe(partRow.Bounds.Width, 0.5);
            shadow.Height.ShouldBe(partRow.Bounds.Height, 0.5);
            preview.ClipToBounds.ShouldBeFalse();
            shadow.ClipToBounds.ShouldBeFalse();
            image.ClipToBounds.ShouldBeFalse();

            window.MouseUp(start + new Vector(0, 50), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            list.DragPreview.ShouldBeNull();
            row.Opacity.ShouldBe(1);
            row.ClipToBounds.ShouldBeFalse();
            TestHelpers.Descendant<Panel>(row, "PART_Layers").ClipToBounds.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Drag_Preview_Handles_NonUniform_Square_And_Inset_Shadows()
    {
        var nonUniform = new CornerRadius(4, 12, 20, 8);
        var outer = new BoxShadow { OffsetY = 2, Blur = 6, Color = Color.FromArgb(40, 0, 0, 0) };
        var inset = new BoxShadow { IsInset = true, OffsetY = 1, Blur = 2, Color = Color.FromArgb(30, 0, 0, 0) };
        var combined = new BoxShadows(outer, [inset]);

        // Non-uniform corners + mixed outer/inset shadows on PART_Row.
        var nonUniformList = new ReorderableList
        {
            ItemsSource = Entries(),
            ItemContainerTheme = BuildCustomContainerTheme(useLayers: true, useBorderRoot: true, nonUniform, combined)
        };
        var (_, nonUniformWindow) = Show(nonUniformList);
        try
        {
            var row = (ReorderableListItem)nonUniformList.ContainerFromIndex(0)!;
            var partRow = TestHelpers.Descendant<Border>(row, "PART_Row");
            var start = row.Handle!.TranslatePoint(new Point(20, 20), nonUniformWindow)!.Value;
            nonUniformWindow.MouseDown(start, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            var preview = nonUniformList.DragPreview.ShouldNotBeNull();
            var image = preview.Children[1].ShouldBeOfType<Border>();
            var brush = image.Background.ShouldBeOfType<VisualBrush>();
            brush.Visual.ShouldBeSameAs(partRow);
            image.CornerRadius.ShouldBe(nonUniform);
            // Only the outer shadow is lifted onto _image; the inset shadow stays inside the brush so it is not doubled.
            image.BoxShadow.ShouldBe(new BoxShadows(outer));

            nonUniformWindow.MouseUp(start, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            nonUniformWindow.Close();
        }

        // Square corners (as under ArcCornerStyle.Square).
        var squareList = new ReorderableList
        {
            ItemsSource = Entries(),
            ItemContainerTheme = BuildCustomContainerTheme(useLayers: true, useBorderRoot: true, new CornerRadius(0), default)
        };
        var (_, squareWindow) = Show(squareList);
        try
        {
            var row = (ReorderableListItem)squareList.ContainerFromIndex(0)!;
            var start = row.Handle!.TranslatePoint(new Point(20, 20), squareWindow)!.Value;
            squareWindow.MouseDown(start, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            var preview = squareList.DragPreview.ShouldNotBeNull();
            var image = preview.Children[1].ShouldBeOfType<Border>();
            image.CornerRadius.ShouldBe(new CornerRadius(0));
            image.BoxShadow.ShouldBe(default(BoxShadows));

            squareWindow.MouseUp(start, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            squareWindow.Close();
        }
    }

    [AvaloniaFact]
    public void Drag_Preview_Handles_Custom_Templates_Without_Layers_Or_Row_Border()
    {
        // Root Border without PART_Layers or PART_Lift.
        var radius = new CornerRadius(10);
        var shadow = BoxShadows.Parse("0 2 6 0 #22000000");
        var borderRootList = new ReorderableList
        {
            ItemsSource = Entries(),
            ItemContainerTheme = BuildCustomContainerTheme(useLayers: false, useBorderRoot: true, radius, shadow)
        };
        var (_, borderWindow) = Show(borderRootList);
        try
        {
            var row = (ReorderableListItem)borderRootList.ContainerFromIndex(0)!;
            var rootBorder = row.GetVisualChildren().OfType<Border>().Single();
            var start = row.Handle!.TranslatePoint(new Point(20, 20), borderWindow)!.Value;
            borderWindow.MouseDown(start, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            var preview = borderRootList.DragPreview.ShouldNotBeNull();
            var liftShadow = preview.Children[0].ShouldBeOfType<Border>();
            var image = preview.Children[1].ShouldBeOfType<Border>();
            var brush = image.Background.ShouldBeOfType<VisualBrush>();
            row.LiftLayer.ShouldBeNull();
            liftShadow.Opacity.ShouldBe(0);
            brush.Visual.ShouldBeSameAs(rootBorder);
            image.CornerRadius.ShouldBe(radius);
            image.BoxShadow.ShouldBe(shadow);

            borderWindow.MouseUp(start, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            borderWindow.Close();
        }

        // Root Grid without PART_Layers or any outer Border.
        var items = Entries();
        var gridRootList = new ReorderableList
        {
            ItemsSource = items,
            ItemContainerTheme = BuildCustomContainerTheme(useLayers: false, useBorderRoot: false, default, default)
        };
        var (_, gridWindow) = Show(gridRootList);
        try
        {
            var row = (ReorderableListItem)gridRootList.ContainerFromIndex(0)!;
            var rootGrid = row.GetVisualChildren().OfType<Grid>().Single();
            var start = row.Handle!.TranslatePoint(new Point(20, 20), gridWindow)!.Value;
            gridWindow.MouseDown(start, MouseButton.Left);
            gridWindow.MouseMove(start + new Vector(0, 80));
            Dispatcher.UIThread.RunJobs();

            var preview = gridRootList.DragPreview.ShouldNotBeNull();
            var liftShadow = preview.Children[0].ShouldBeOfType<Border>();
            var image = preview.Children[1].ShouldBeOfType<Border>();
            var brush = image.Background.ShouldBeOfType<VisualBrush>();
            liftShadow.Opacity.ShouldBe(0);
            brush.Visual.ShouldBeSameAs(rootGrid);
            image.CornerRadius.ShouldBe(default(CornerRadius));
            image.BoxShadow.ShouldBe(default(BoxShadows));

            gridWindow.MouseUp(start + new Vector(0, 80), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Order(items).ShouldBe("bacd");
        }
        finally
        {
            gridWindow.Close();
        }
    }

    [AvaloniaFact]
    public void Drag_Preview_Sizes_Lift_Shadow_On_First_Frame_And_Preserves_Settle_Fade_Out()
    {
        var clock = new ManualFrameClock();
        using var installed = clock.Install();
        var list = new ReorderableList { ItemsSource = Entries(), Width = 360 };
        var window = TestHelpers.Show(list, ArcMotionLevel.Full);
        window.Width = 500;
        window.Height = 500;
        Dispatcher.UIThread.RunJobs();
        try
        {
            var row = (ReorderableListItem)list.ContainerFromIndex(0)!;
            var partRow = TestHelpers.Descendant<Border>(row, "PART_Row");
            var start = row.Handle!.TranslatePoint(new Point(20, 20), window)!.Value;
            // First drag ever creates PART_Lift synchronously before a layout pass; _shadow must still have row size immediately.
            window.MouseDown(start, MouseButton.Left);
            var preview = list.DragPreview.ShouldNotBeNull();
            var shadow = preview.Children[0].ShouldBeOfType<Border>();
            var image = preview.Children[1].ShouldBeOfType<Border>();
            var brush = image.Background.ShouldBeOfType<VisualBrush>();
            var lift = row.LiftLayer.ShouldNotBeNull();

            shadow.Width.ShouldBe(partRow.Bounds.Width, 0.5);
            shadow.Height.ShouldBe(partRow.Bounds.Height, 0.5);
            brush.Visual.ShouldBeSameAs(partRow);

            // Let PART_Lift fade in (ArcDoubleTransition runs on Avalonia's render clock) and verify _shadow tracks it while PART_Lift stays out of the brush.
            TestHelpers.PumpUntil(() =>
            {
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                clock.Advance(TimeSpan.FromMilliseconds(16));
                return lift.Opacity > 0.95;
            }).ShouldBeTrue();
            lift.IsVisible.ShouldBeTrue();
            shadow.Opacity.ShouldBe(lift.Opacity, 0.05);
            brush.Visual.ShouldBeSameAs(partRow);

            // Drop: preview closes and real row takes over with PART_Lift fading back out cleanly.
            window.MouseUp(start, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            list.DragPreview.ShouldBeNull();
            row.Opacity.ShouldBe(1);
            lift.IsVisible.ShouldBeTrue();
            TestHelpers.PumpUntil(() =>
            {
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                return lift.Opacity < 0.05;
            }).ShouldBeTrue();
            lift.Opacity.ShouldBe(0, 0.05);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Drag_Preview_Clips_Row_Corners_In_A_Right_To_Left_Window()
    {
        var items = ManyEntries();
        var (list, _, window) = ShowScrolled(items, offset: 560);
        window.FlowDirection = FlowDirection.RightToLeft;
        Dispatcher.UIThread.RunJobs();
        try
        {
            var row = (ReorderableListItem)list.ContainerFromIndex(9)!;
            var partRow = TestHelpers.Descendant<Border>(row, "PART_Row");
            var start = row.Handle!.TranslatePoint(new Point(20, 20), window)!.Value;
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(start + new Vector(0, 120));
            Dispatcher.UIThread.RunJobs();

            var preview = list.DragPreview.ShouldNotBeNull();
            var image = preview.Children[1].ShouldBeOfType<Border>();
            var brush = image.Background.ShouldBeOfType<VisualBrush>();
            brush.Visual.ShouldBeSameAs(partRow);
            image.CornerRadius.ShouldBe(partRow.CornerRadius);
            image.BoxShadow.ShouldBe(partRow.BoxShadow);

            var drawn = InWindow(preview, window);
            var model = InWindow(partRow, window);
            drawn.Left.ShouldBe(model.Left, 0.5);
            drawn.Right.ShouldBe(model.Right, 0.5);
            drawn.Top.ShouldBe(model.Top, 0.5);

            window.MouseUp(start + new Vector(0, 120), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            window.Close();
        }
    }

    private static ControlTheme BuildCustomContainerTheme(bool useLayers, bool useBorderRoot, CornerRadius cornerRadius, BoxShadows boxShadow) =>
        new(typeof(ReorderableListItem))
        {
            Setters =
            {
                new Setter(Visual.ClipToBoundsProperty, false),
                new Setter(TemplatedControl.TemplateProperty, new FuncControlTemplate<ReorderableListItem>((_, scope) =>
                {
                    var grid = new Grid
                    {
                        Height = 56,
                        ColumnDefinitions = new ColumnDefinitions("Auto,*"),
                        Children =
                        {
                            new ReorderableListHandle
                            {
                                Name = ReorderableListItem.HandlePart,
                                Width = 40,
                                Height = 40,
                                Background = Brushes.Transparent
                            }.RegisterInNameScope(scope),
                            new ContentPresenter
                            {
                                [Grid.ColumnProperty] = 1,
                                [!ContentPresenter.ContentProperty] = new TemplateBinding(ContentControl.ContentProperty),
                                [!ContentPresenter.ContentTemplateProperty] = new TemplateBinding(ContentControl.ContentTemplateProperty)
                            }
                        }
                    };
                    Control surface = useBorderRoot
                        ? new Border
                        {
                            Name = "PART_Row",
                            Background = Brushes.White,
                            CornerRadius = cornerRadius,
                            BoxShadow = boxShadow,
                            Child = grid
                        }.RegisterInNameScope(scope)
                        : grid;
                    if (!useLayers)
                    {
                        return surface;
                    }
                    var layers = new Panel { Name = "PART_Layers", Children = { surface } }.RegisterInNameScope(scope);
                    return layers;
                }))
            }
        };
}
