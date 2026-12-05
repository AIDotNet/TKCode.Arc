using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using TKCode.Arc;
using Xunit;

namespace TKCode.Arc.Special.Tests;

public sealed class SpecialSelectiveRegistrationTests
{
    [AvaloniaFact]
    public void UseArcSpecial_Selective_Registers_Only_Chosen_Tokens_And_Themes()
    {
        var fullBaseRuntime = ArcRuntime.Install(new Application(), new ArcBuilder().UseArcControls());

        var builder = new ArcBuilder()
            .UseArcSpecial(special => special
                .UseEmojiPicker()
                .UseEmojiPicker()); // idempotent duplicate
        var runtime = ArcRuntime.Install(new Application(), builder);

        Assert.Contains("TKCode.Arc.Special", runtime.Packages);
        Assert.Contains("TKCode.Arc.Core", runtime.Packages);

        Assert.True(runtime.Theme.Descriptors.Count < fullBaseRuntime.Theme.Descriptors.Count);
        Assert.Contains(runtime.Theme.Descriptors, t => t.Identity == "EmojiPicker");
        Assert.DoesNotContain(runtime.Theme.Descriptors, t => t.Identity == "GlassCard");
        Assert.DoesNotContain(runtime.Theme.Descriptors, t => t.Identity == "ColorPicker");

        Assert.True(runtime.Themes.AssetCount < fullBaseRuntime.Themes.AssetCount);
        Assert.True(runtime.Themes.Defines(typeof(EmojiPicker)));
        Assert.False(runtime.Themes.Defines(typeof(GlassCard)));
        Assert.False(runtime.Themes.Defines(typeof(ColorPicker)));

        Assert.True(runtime.Themes.TryGetResource(typeof(EmojiPicker), null, out var pickerTheme));
        Assert.IsType<ControlTheme>(pickerTheme);
    }

    [AvaloniaFact]
    public void UseArcSpecialAi_Selective_Registers_Only_Chosen_Tokens_And_Themes()
    {
        var fullBaseRuntime = ArcRuntime.Install(new Application(), new ArcBuilder().UseArcControls());

        var builder = new ArcBuilder()
            .UseArcSpecialAi(ai => ai
                .UseImageReveal()
                .UseImageReveal()); // idempotent duplicate
        var runtime = ArcRuntime.Install(new Application(), builder);

        Assert.Contains("TKCode.Arc.Special.Ai", runtime.Packages);
        Assert.DoesNotContain("TKCode.Arc.Special", runtime.Packages);
        Assert.Contains("TKCode.Arc.Core", runtime.Packages);

        Assert.True(runtime.Theme.Descriptors.Count < fullBaseRuntime.Theme.Descriptors.Count);
        Assert.Contains(runtime.Theme.Descriptors, t => t.Identity == "ImageReveal");
        Assert.DoesNotContain(runtime.Theme.Descriptors, t => t.Identity == "ReasoningBlock");
        Assert.DoesNotContain(runtime.Theme.Descriptors, t => t.Identity == "ColorPicker");

        Assert.True(runtime.Themes.AssetCount < fullBaseRuntime.Themes.AssetCount);
        Assert.True(runtime.Themes.Defines(typeof(ImageReveal)));
        Assert.False(runtime.Themes.Defines(typeof(ReasoningBlock)));
        Assert.False(runtime.Themes.Defines(typeof(ColorPicker)));

        Assert.True(runtime.Themes.TryGetResource(typeof(ImageReveal), null, out var revealTheme));
        Assert.IsType<ControlTheme>(revealTheme);
    }

    [Fact]
    public void UseArcSpecial_UseAll_Cannot_Be_Mixed_With_Individual_Selections()
    {
        Assert.Throws<InvalidOperationException>(() =>
            new ArcBuilder().UseArcSpecial(special => special.UseEmojiPicker().UseAll()));
    }
}
