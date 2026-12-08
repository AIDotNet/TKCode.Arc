using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;

namespace TKCode.Arc.Tests.Overlays;

public class SplashScreenTests
{
    [AvaloniaFact]
    public void SplashScreen_Starts_Open_And_Closes_With_Events_And_Progress()
    {
        var splash = new SplashScreen
        {
            Title = "Arc Studio",
            Subtitle = "Design workspace",
            StatusText = "Loading plugins...",
            Content = new TextBlock { Text = "Logo" }
        };
        var closing = 0;
        var closed = 0;
        splash.Closing += (_, _) => closing++;
        splash.Closed += (_, _) => closed++;

        var window = TestHelpers.Show(splash);
        try
        {
            splash.IsOpen.ShouldBeTrue();
            splash.IsVisible.ShouldBeTrue();
            splash.IsHitTestVisible.ShouldBeTrue();
            splash.IsIndeterminate.ShouldBeTrue();
            splash.Classes.ShouldContain(SplashScreen.OpenPseudoClass);

            splash.Progress = 65;
            Dispatcher.UIThread.RunJobs();
            splash.IsIndeterminate.ShouldBeFalse();
            splash.NormalizedProgress.ShouldBe(0.65, 1e-6);
            splash.Classes.ShouldContain(SplashScreen.DeterminatePseudoClass);

            splash.Close();
            Dispatcher.UIThread.RunJobs();

            splash.IsOpen.ShouldBeFalse();
            splash.IsVisible.ShouldBeFalse();
            splash.IsHitTestVisible.ShouldBeFalse();
            closing.ShouldBe(1);
            closed.ShouldBe(1);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task SplashScreen_DismissWhenAsync_Closes_After_Task_Completes()
    {
        var splash = new SplashScreen { Title = "Arc" };
        var tcs = new TaskCompletionSource();
        var window = TestHelpers.Show(splash);
        try
        {
            var dismiss = splash.DismissWhenAsync(tcs.Task);
            Dispatcher.UIThread.RunJobs();
            splash.IsOpen.ShouldBeTrue();

            tcs.SetResult();
            await dismiss;
            Dispatcher.UIThread.RunJobs();

            splash.IsOpen.ShouldBeFalse();
            splash.IsVisible.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SplashScreen_StartingClosed_ShowsVisiblyWhenOpened()
    {
        var closing = 0;
        var closed = 0;
        var splash = new SplashScreen
        {
            IsOpen = false,
            Title = "Arc Studio",
            Subtitle = "Component workspace",
            StatusText = "Loading workspace...",
            EnterTransition = SplashTransition.Fade
        };
        splash.Closing += (_, _) => closing++;
        splash.Closed += (_, _) => closed++;

        // Starting closed before attach must not raise Closing/Closed prematurely.
        closing.ShouldBe(0);
        closed.ShouldBe(0);

        var window = TestHelpers.Show(splash, TKCode.Arc.Motion.ArcMotionLevel.Full);
        try
        {
            Dispatcher.UIThread.RunJobs();
            splash.IsOpen.ShouldBeFalse();
            splash.IsVisible.ShouldBeFalse();

            // Calling Show() applies the template for the first time and must restore control Opacity to 1.
            splash.Show();
            Dispatcher.UIThread.RunJobs();

            splash.IsOpen.ShouldBeTrue();
            splash.IsVisible.ShouldBeTrue();
            splash.IsHitTestVisible.ShouldBeTrue();
            splash.Opacity.ShouldBe(1.0, 1e-6);

            // Closing and re-opening a second time also keeps control Opacity at 1.
            splash.Close();
            Dispatcher.UIThread.RunJobs();
            splash.Show();
            Dispatcher.UIThread.RunJobs();

            splash.IsOpen.ShouldBeTrue();
            splash.IsVisible.ShouldBeTrue();
            splash.Opacity.ShouldBe(1.0, 1e-6);
        }
        finally
        {
            window.Close();
        }
    }
}
