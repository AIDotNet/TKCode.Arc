using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using TKCode.Arc.Motion;

namespace TKCode.Arc.Tests.Layout;

public class ArcSmoothScrollTests
{
    private static PointerWheelEventArgs CreateWheelArgs(Control source, Vector delta, ulong timestamp = 1000, KeyModifiers modifiers = KeyModifiers.None)
    {
        var pointer = new Pointer(1, PointerType.Mouse, true);
        return new PointerWheelEventArgs(source, pointer, source, new Point(10, 10), timestamp,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.Other), modifiers, delta)
        {
            RoutedEvent = InputElement.PointerWheelChangedEvent,
            Source = source
        };
    }

    [AvaloniaFact]
    public void Effective_Policy_Follows_Local_Override_Global_Default_And_ArcMotionLevel()
    {
        var originalDefault = ArcSmoothScroll.DefaultEnabled;
        try
        {
            var outer = new Border();
            var viewer = new ScrollViewer();
            outer.Child = viewer;
            ArcMotion.SetLevel(outer, ArcMotionLevel.Full);

            ArcSmoothScroll.DefaultEnabled = false;
            ArcSmoothScroll.IsEffectivelyEnabled(viewer).ShouldBeFalse();

            ArcSmoothScroll.DefaultEnabled = true;
            ArcSmoothScroll.IsEffectivelyEnabled(viewer).ShouldBeTrue();

            // Local false overrides global true.
            ArcSmoothScroll.SetIsEnabled(outer, false);
            ArcSmoothScroll.IsEffectivelyEnabled(viewer).ShouldBeFalse();

            // Local true overrides global false.
            ArcSmoothScroll.DefaultEnabled = false;
            ArcSmoothScroll.SetIsEnabled(outer, true);
            ArcSmoothScroll.IsEffectivelyEnabled(viewer).ShouldBeTrue();

            // Reduced and Off motion levels degrade to immediate scrolling.
            ArcMotion.SetLevel(outer, ArcMotionLevel.Reduced);
            ArcSmoothScroll.IsEffectivelyEnabled(viewer).ShouldBeFalse();

            ArcMotion.SetLevel(outer, ArcMotionLevel.Off);
            ArcSmoothScroll.IsEffectivelyEnabled(viewer).ShouldBeFalse();
        }
        finally
        {
            ArcSmoothScroll.DefaultEnabled = originalDefault;
        }
    }

    [AvaloniaFact]
    public void Notched_Wheel_Smoothly_Scrolls_While_Trackpad_Passes_Through_And_Boundary_Chains()
    {
        var content = new Border { Height = 1200, Width = 200 };
        var viewer = new ScrollViewer
        {
            Width = 200,
            Height = 200,
            Content = content,
            IsScrollChainingEnabled = true
        };
        ArcMotion.SetLevel(viewer, ArcMotionLevel.Full);
        ArcSmoothScroll.SetIsEnabled(viewer, true);

        var window = TestHelpers.Show(viewer);
        try
        {
            var presenter = TestHelpers.Descendant<ScrollContentPresenter>(viewer);
            ArcSmoothScroll.Attach(presenter);
            Dispatcher.UIThread.RunJobs();

            // At top boundary, scrolling up with IsScrollChainingEnabled = true must not be swallowed.
            var upAtTop = CreateWheelArgs(content, new Vector(0, 1), timestamp: 1000);
            content.RaiseEvent(upAtTop);
            upAtTop.Handled.ShouldBeFalse();

            // Notched mouse wheel scrolling down is handled by ArcSmoothScroll.
            var notchedDown = CreateWheelArgs(content, new Vector(0, -1), timestamp: 1500);
            content.RaiseEvent(notchedDown);
            notchedDown.Handled.ShouldBeTrue();

            // Trackpad fractional delta passes straight through to native scrolling (not intercepted by smooth wheel).
            var trackpad = CreateWheelArgs(content, new Vector(0, -0.35), timestamp: 2000);
            var offsetBefore = viewer.Offset.Y;
            content.RaiseEvent(trackpad);
            // Native ScrollContentPresenter handles the fractional wheel directly.
            viewer.Offset.Y.ShouldNotBe(offsetBefore);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Inner_Control_Handling_Wheel_Is_Not_Preempted_By_ArcSmoothScroll()
    {
        var innerHandled = 0;
        var inner = new Border { Height = 1200, Width = 200 };
        inner.PointerWheelChanged += (_, e) =>
        {
            innerHandled++;
            e.Handled = true;
        };
        var viewer = new ScrollViewer
        {
            Width = 200,
            Height = 200,
            Content = inner
        };
        ArcMotion.SetLevel(viewer, ArcMotionLevel.Full);
        ArcSmoothScroll.SetIsEnabled(viewer, true);

        var window = TestHelpers.Show(viewer);
        try
        {
            var presenter = TestHelpers.Descendant<ScrollContentPresenter>(viewer);
            ArcSmoothScroll.Attach(presenter);
            Dispatcher.UIThread.RunJobs();

            var wheel = CreateWheelArgs(inner, new Vector(0, -1), timestamp: 1000);
            inner.RaiseEvent(wheel);

            innerHandled.ShouldBe(1);
            viewer.Offset.Y.ShouldBe(0);
        }
        finally
        {
            window.Close();
        }
    }
}
