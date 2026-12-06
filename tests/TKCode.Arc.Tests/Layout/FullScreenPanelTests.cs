using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;

namespace TKCode.Arc.Tests.Layout;

public class FullScreenPanelTests
{
    [AvaloniaFact]
    public void ArcWindow_And_TitleBar_ToggleFullScreen_Restores_Previous_WindowState()
    {
        var window = new ArcWindow
        {
            Width = 640,
            Height = 400,
            TitleBar = new TitleBar
            {
                CaptionButtons = TitleBarCaptionButtons.Drawn,
                ShowFullScreenButton = true
            }
        };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var buttons = TestHelpers.Descendant<WindowCaptionButtons>(window.TitleBar!);
            buttons.ShowFullScreenButton.ShouldBeTrue();
            var fsButton = TestHelpers.Descendant<WindowCaptionButton>(buttons, WindowCaptionButtons.FullScreenButtonPart);
            fsButton.IsVisible.ShouldBeTrue();

            window.WindowState = WindowState.Maximized;
            Dispatcher.UIThread.RunJobs();

            window.ToggleFullScreen();
            Dispatcher.UIThread.RunJobs();
            window.WindowState.ShouldBe(WindowState.FullScreen);
            buttons.Classes.ShouldContain(WindowCaptionButtons.FullScreenPseudoClass);

            window.TitleBar!.ToggleFullScreen();
            Dispatcher.UIThread.RunJobs();
            window.WindowState.ShouldBe(WindowState.Maximized);
            buttons.Classes.ShouldNotContain(WindowCaptionButtons.FullScreenPseudoClass);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void FullScreenPanel_Expands_Without_Recreating_Content_And_Exits_On_Escape()
    {
        var inner = new TextBox { Text = "keep-state", DataContext = "bound-vm" };
        var panel = new FullScreenPanel
        {
            Width = 300,
            Height = 180,
            Content = inner
        };
        var changes = 0;
        panel.FullScreenChanged += (_, _) => changes++;

        var window = TestHelpers.Show(panel);
        try
        {
            panel.EnterFullScreen();
            Dispatcher.UIThread.RunJobs();

            panel.IsFullScreen.ShouldBeTrue();
            panel.Classes.ShouldContain(FullScreenPanel.FullScreenPseudoClass);
            panel.OverlayHost.ShouldNotBeNull();
            ReferenceEquals(panel.Content, inner).ShouldBeTrue();
            inner.Text.ShouldBe("keep-state");
            inner.DataContext.ShouldBe("bound-vm");
            FullScreenPanel.FindAncestor(inner).ShouldBe(panel);
            changes.ShouldBe(1);

            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            panel.IsFullScreen.ShouldBeFalse();
            panel.OverlayHost.ShouldBeNull();
            panel.Classes.ShouldNotContain(FullScreenPanel.FullScreenPseudoClass);
            ReferenceEquals(panel.Content, inner).ShouldBeTrue();
            changes.ShouldBe(2);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void FullScreenPanel_System_Mode_Toggles_And_Restores_Host_WindowState()
    {
        var panel = new FullScreenPanel
        {
            Mode = FullScreenMode.System,
            Width = 240,
            Height = 160,
            Content = new TextBlock { Text = "Chart" }
        };
        var window = TestHelpers.Show(panel);
        try
        {
            var initial = window.WindowState;
            panel.EnterFullScreen();
            Dispatcher.UIThread.RunJobs();

            window.WindowState.ShouldBe(WindowState.FullScreen);
            panel.IsFullScreen.ShouldBeTrue();

            panel.ExitFullScreen();
            Dispatcher.UIThread.RunJobs();

            window.WindowState.ShouldBe(initial);
            panel.IsFullScreen.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }
}
