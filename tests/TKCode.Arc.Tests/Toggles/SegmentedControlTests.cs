using Avalonia.Media;
using Avalonia.Markup.Xaml;
using TKCode.Arc.Primitives;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;

namespace TKCode.Arc.Tests.Toggles;

public class SegmentedControlTests
{
    private static SegmentedControl Views() => new()
    {
        ItemsSource = new[]
        {
            new SegmentedOption("day", "Day"),
            new SegmentedOption("week", "Week"),
            new SegmentedOption("month", "Month")
        },
        SelectedValue = "week"
    };

    [AvaloniaFact]
    public void Arrows_Wrap_And_Home_End_Jump()
    {
        var control = Views();
        var window = TestHelpers.Show(control);
        try
        {
            control.ContainerFromIndex(1)!.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            control.SelectedValue.ShouldBe("day");
            window.KeyPressQwerty(PhysicalKey.End, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            control.SelectedValue.ShouldBe("month");
            window.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            control.SelectedValue.ShouldBe("week");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_Hidden_Control_Places_Its_Pill_When_Shown_Again()
    {
        var control = Views();
        var host = new Avalonia.Controls.Border { Child = control };
        var window = TestHelpers.Show(host);
        try
        {
            host.IsVisible = false;
            Dispatcher.UIThread.RunJobs();
            control.SelectedValue = "month";
            Dispatcher.UIThread.RunJobs();
            host.IsVisible = true;
            Dispatcher.UIThread.RunJobs();
            var pill = TestHelpers.Descendant<GlidingIndicator>(control);
            var segment = control.ContainerFromIndex(2)!;
            pill.CurrentRect.X.ShouldBe(segment.Bounds.X + 0.5, 0.01);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Pill_Sits_Under_The_Selected_Segment()
    {
        var control = Views();
        var window = TestHelpers.Show(control);
        try
        {
            var pill = TestHelpers.Descendant<GlidingIndicator>(control);
            var segment = control.ContainerFromIndex(1)!;
            segment.Bounds.Height.ShouldBe(36);
            pill.CurrentRect.X.ShouldBe(segment.Bounds.X + 0.5, 0.01);
            pill.CurrentRect.Width.ShouldBe(segment.Bounds.Width - 1, 0.01);
            control.Bounds.Height.ShouldBe(36 + 6 + 2);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Focus_Raises_ItemIntent_With_The_Value()
    {
        var control = Views();
        var intents = new List<object?>();
        control.ItemIntent += (_, e) => intents.Add(e.Value);
        var window = TestHelpers.Show(control);
        try
        {
            control.ContainerFromIndex(1)!.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            intents.ShouldBe(["week", "day"]);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Plain_Strings_Report_Themselves()
    {
        var control = new SegmentedControl { ItemsSource = new[] { "List", "Board" } };
        var window = TestHelpers.Show(control);
        try
        {
            control.SelectedIndex = 1;
            control.SelectedValue.ShouldBe("Board");
            control.ContainerFromIndex(0).ShouldBeOfType<SegmentedItem>().Content.ShouldBe("List");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SelectedItemBackground_Fills_The_Pill_And_Clearing_It_Returns_To_The_Theme()
    {
        var control = Views();
        var window = TestHelpers.Show(control);
        try
        {
            var pill = TestHelpers.Descendant<GlidingIndicator>(control);
            var themed = control.SelectedItemBackground;
            themed.ShouldBeAssignableTo<ISolidColorBrush>();
            pill.Fill.ShouldBe(themed);

            var custom = new SolidColorBrush(Color.Parse("#5B6B8C"));
            control.SelectedItemBackground = custom;
            Dispatcher.UIThread.RunJobs();
            pill.Fill.ShouldBeSameAs(custom);

            control.ClearValue(SegmentedControl.SelectedItemBackgroundProperty);
            Dispatcher.UIThread.RunJobs();
            TestHelpers.ColorOf(pill.Fill).ShouldBe(TestHelpers.ColorOf(themed));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SelectedItemForeground_Colors_Only_The_Selected_Segment()
    {
        var control = Views();
        var window = TestHelpers.Show(control);
        try
        {
            var other = (SegmentedItem)control.ContainerFromIndex(0)!;
            var selected = (SegmentedItem)control.ContainerFromIndex(1)!;
            var themedOther = other.Foreground;
            var custom = new SolidColorBrush(Color.Parse("#FFD166"));
            control.SelectedItemForeground = custom;
            Dispatcher.UIThread.RunJobs();
            selected.Foreground.ShouldBeSameAs(custom);
            other.Foreground.ShouldBeSameAs(themedOther);

            control.SelectedValue = "day";
            Dispatcher.UIThread.RunJobs();
            other.Foreground.ShouldBeSameAs(custom);
            selected.Foreground.ShouldNotBeSameAs(custom);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SegmentedItem_Is_Public_And_A_Xaml_Style_Selector_Applies_To_It()
    {
        typeof(SegmentedItem).IsPublic.ShouldBeTrue();
        var control = AvaloniaRuntimeXamlLoader.Parse<SegmentedControl>("""
            <arc:SegmentedControl xmlns="https://github.com/avaloniaui" xmlns:arc="https://github.com/AIDotNet/TKCode.Arc"
                                  SelectedValue="b">
                <arc:SegmentedControl.Styles>
                    <Style Selector="arc|SegmentedItem:selected">
                        <Setter Property="Opacity" Value="0.5" />
                    </Style>
                    <Style Selector="arc|SegmentedItem">
                        <Setter Property="Tag" Value="styled" />
                    </Style>
                </arc:SegmentedControl.Styles>
                <arc:SegmentedOption Value="a" Label="A" />
                <arc:SegmentedOption Value="b" Label="B" />
            </arc:SegmentedControl>
            """);
        var window = TestHelpers.Show(control);
        try
        {
            var first = (SegmentedItem)control.ContainerFromIndex(0)!;
            var second = (SegmentedItem)control.ContainerFromIndex(1)!;
            first.Tag.ShouldBe("styled");
            second.Tag.ShouldBe("styled");
            second.Opacity.ShouldBe(0.5);
            first.Opacity.ShouldBe(1);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_Selected_Brushes_Can_Be_Set_In_Xaml()
    {
        var control = AvaloniaRuntimeXamlLoader.Parse<SegmentedControl>("""
            <arc:SegmentedControl xmlns="https://github.com/avaloniaui" xmlns:arc="https://github.com/AIDotNet/TKCode.Arc"
                                  SelectedItemBackground="#5B6B8C" SelectedItemForeground="#FFD166" SelectedValue="a">
                <arc:SegmentedOption Value="a" Label="A" />
                <arc:SegmentedOption Value="b" Label="B" />
            </arc:SegmentedControl>
            """);
        var window = TestHelpers.Show(control);
        try
        {
            TestHelpers.ColorOf(TestHelpers.Descendant<GlidingIndicator>(control).Fill).ShouldBe(Color.Parse("#5B6B8C"));
            TestHelpers.ColorOf(((SegmentedItem)control.ContainerFromIndex(0)!).Foreground).ShouldBe(Color.Parse("#FFD166"));
        }
        finally
        {
            window.Close();
        }
    }
}
