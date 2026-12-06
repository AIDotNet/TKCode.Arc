using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;

namespace TKCode.Arc.Tests.TextFields;

public class SearchBoxTests
{
    [AvaloniaFact]
    public void Popover_KeepAnchor_FocusPolicy_Does_Not_Steal_Focus_From_Input()
    {
        var input = new SearchField { Width = 280 };
        var popover = new Popover
        {
            Trigger = input,
            TriggerMode = PopoverTriggerMode.Manual,
            FocusPolicy = PopoverFocusPolicy.KeepAnchor,
            MatchAnchorWidth = true,
            Content = new StackPanel
            {
                Children = { new TextBlock { Text = "Recent searches" }, new Button { Content = "Open" } }
            }
        };
        var window = TestHelpers.Show(popover);
        try
        {
            input.Focus();
            Dispatcher.UIThread.RunJobs();
            input.IsFocused.ShouldBeTrue();

            popover.IsOpen = true;
            Dispatcher.UIThread.RunJobs();

            input.IsFocused.ShouldBeTrue();
            popover.Surface.ShouldNotBeNull();
            popover.Surface!.Focusable.ShouldBeFalse();
            popover.Surface.MinWidth.ShouldBeGreaterThanOrEqualTo(input.Bounds.Width);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SearchBox_Opens_Custom_Popup_Without_Stealing_Focus_And_Allows_Continued_Typing()
    {
        var opened = 0;
        var closed = 0;
        var box = new SearchBox
        {
            Width = 320,
            PlaceholderText = "Search workspace",
            PopupContent = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = "Workspace results" },
                    new Button { Content = "Filter" }
                }
            }
        };
        box.PopupOpened += (_, _) => opened++;
        box.PopupClosed += (_, _) => closed++;

        var window = TestHelpers.Show(box);
        try
        {
            box.Focus();
            Dispatcher.UIThread.RunJobs();
            box.IsFocused.ShouldBeTrue();

            box.OpenPopup();
            Dispatcher.UIThread.RunJobs();

            box.IsPopupOpen.ShouldBeTrue();
            box.Classes.ShouldContain(":open");
            box.IsFocused.ShouldBeTrue();
            opened.ShouldBe(1);
            box.Surface.ShouldNotBeNull();
            box.Surface!.Focusable.ShouldBeFalse();

            // Typing continues uninterrupted while the popup is open.
            window.KeyTextInput("arc");
            Dispatcher.UIThread.RunJobs();
            box.Text.ShouldBe("arc");
            box.IsFocused.ShouldBeTrue();

            // First Escape closes the popup without clearing Text; second Escape clears Text.
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            box.IsPopupOpen.ShouldBeFalse();
            box.Text.ShouldBe("arc");
            closed.ShouldBe(1);

            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            box.Text.ShouldBe(string.Empty);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SearchBox_OpenOnFocus_Opens_Popup_Automatically_And_Matches_Width()
    {
        var box = new SearchBox
        {
            Width = 300,
            OpenOnFocus = true,
            MatchAnchorWidth = true,
            PopupContent = new TextBlock { Text = "Empty state" }
        };
        var window = TestHelpers.Show(box);
        try
        {
            box.Focus();
            Dispatcher.UIThread.RunJobs();

            box.IsPopupOpen.ShouldBeTrue();
            box.IsFocused.ShouldBeTrue();
            box.Surface.ShouldNotBeNull();
            box.Surface!.MinWidth.ShouldBeGreaterThanOrEqualTo(290);
        }
        finally
        {
            window.Close();
        }
    }
}
