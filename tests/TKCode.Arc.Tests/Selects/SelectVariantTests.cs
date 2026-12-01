using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Primitives;
using static TKCode.Arc.Tests.FocusRingInput;
using AvaloniaButton = Avalonia.Controls.Button;

namespace TKCode.Arc.Tests.Selects;

/// <summary>
/// <c>Variant</c> of the select-like triggers (issue #229): Outline keeps today's look, Ghost drops the border, the fill and the
/// minimum width at rest and fills on hover, press and open. <c>DropdownMenu</c> adds <c>Variant</c> and <c>Size</c> (default Small).
/// </summary>
public class SelectVariantTests
{
    public static TheoryData<string> Fields => ["Select", "Combobox", "MultiSelect"];

    private static SelectOption[] Options() => [new SelectOption("a", "Alpha"), new SelectOption("b", "Beta")];

    private static Control Create(string name, FieldVariant variant) => name switch
    {
        "Select" => new Select { Variant = variant, ItemsSource = Options() },
        "Combobox" => new Combobox { Variant = variant, ItemsSource = Options() },
        _ => new MultiSelect { Variant = variant, ItemsSource = Options() },
    };

    /// <summary>Picks the first option, so the trigger is as wide as a short value needs (a placeholder can be wider).</summary>
    private static void Pick(Control field)
    {
        switch (field)
        {
            case Select s: s.SelectedValue = "a"; break;
            case Combobox c: c.SelectedValue = "a"; break;
            case MultiSelect m: m.SelectedItems!.Add(m.ItemsSource!.Cast<object>().First()); break;
        }
    }

    private static Border Trigger(Control field) =>
        field.GetVisualDescendants().OfType<Border>().First(b => b.Name is "PART_Trigger" or "PART_Frame");

    private static Window Show(Control field, double width = 400)
    {
        var window = TestHelpers.Show(new StackPanel { Margin = new Thickness(20), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, Children = { field } });
        window.Width = width;
        Pump();
        return window;
    }

    private static Color Muted(Control c) => ArcTokens.GetColor(c, ArcDesignTokenKind.SurfaceMuted);

    private static Color BrushColor(IBrush? brush) => TestHelpers.ColorOf(brush);

    [AvaloniaTheory]
    [MemberData(nameof(Fields))]
    public void Default_Is_Outline_With_Border_Surface_And_MinWidth(string name)
    {
        var field = Create(name, FieldVariant.Outline);
        var fresh = name switch { "Select" => (Control)new Select(), "Combobox" => new Combobox(), _ => new MultiSelect() };
        fresh.GetValue(Select.VariantProperty).ShouldBe(FieldVariant.Outline);
        var window = Show(field);
        try
        {
            field.Classes.Contains(":ghost").ShouldBeFalse();
            field.MinWidth.ShouldBe(name == "Select" ? 180 : 200);
            var trigger = Trigger(field);
            BrushColor(trigger.Background).ShouldBe(ArcTokens.GetColor(field, ArcDesignTokenKind.Surface));
            BrushColor(trigger.BorderBrush).ShouldBe(ArcTokens.GetColor(field, ArcDesignTokenKind.Border));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(Fields))]
    public void Ghost_Is_Transparent_At_Rest_Keeps_The_Border_Thickness_And_Has_No_MinWidth(string name)
    {
        var outline = Create(name, FieldVariant.Outline);
        var outlineWindow = Show(outline);
        var outlineThickness = Trigger(outline).BorderThickness;
        var outlineHeight = Trigger(outline).Bounds.Height;
        outlineWindow.Close();

        var field = Create(name, FieldVariant.Ghost);
        Pick(field);
        var window = Show(field);
        try
        {
            field.Classes.Contains(":ghost").ShouldBeTrue();
            field.MinWidth.ShouldBe(0);
            var trigger = Trigger(field);
            BrushColor(trigger.Background).A.ShouldBe((byte)0);
            BrushColor(trigger.BorderBrush).A.ShouldBe((byte)0);
            trigger.BorderThickness.ShouldBe(outlineThickness);
            trigger.Bounds.Height.ShouldBe(outlineHeight);
            trigger.Bounds.Width.ShouldBeLessThan(180);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(Fields))]
    public void Ghost_Fills_With_SurfaceMuted_On_Pointer_Over_And_Keeps_The_Border_Clear(string name)
    {
        var field = Create(name, FieldVariant.Ghost);
        var window = Show(field);
        try
        {
            var trigger = Trigger(field);
            var point = Center(trigger, window);
            window.MouseMove(point);
            Pump();
            WaitUntilOver(window, trigger, point);
            Pump();
            trigger.IsPointerOver.ShouldBeTrue();
            BrushColor(trigger.Background).ShouldBe(Muted(field));
            BrushColor(trigger.BorderBrush).A.ShouldBe((byte)0);

            window.MouseMove(new Point(390, 290));
            Pump();
            BrushColor(trigger.Background).A.ShouldBe((byte)0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(Fields))]
    public void Ghost_Fills_While_Open(string name)
    {
        var field = Create(name, FieldVariant.Ghost);
        var window = Show(field);
        try
        {
            field.SetValue(name == "Select" ? Select.IsOpenProperty : name == "Combobox" ? Combobox.IsOpenProperty : MultiSelect.IsOpenProperty, true);
            Pump();
            BrushColor(Trigger(field).Background).ShouldBe(Muted(field));
            BrushColor(Trigger(field).BorderBrush).A.ShouldBe((byte)0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(Fields))]
    public void Ghost_Hover_On_A_Raised_Surface_Uses_The_Stronger_Ghost_Fill(string name)
    {
        var field = Create(name, FieldVariant.Ghost);
        ArcSurface.SetElevation(field, ArcSurfaceElevation.Raised);
        var window = Show(field);
        try
        {
            field.Classes.Contains(":raised").ShouldBeTrue();
            var trigger = Trigger(field);
            var point = Center(trigger, window);
            window.MouseMove(point);
            Pump();
            WaitUntilOver(window, trigger, point);
            Pump();
            var raised = BrushColor(trigger.Background);
            raised.ShouldNotBe(Muted(field));
            raised.A.ShouldBe((byte)255);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(Fields))]
    public void Ghost_Uses_The_Compact_Padding_Under_Compact_Density_And_8_By_Default(string name)
    {
        var field = Create(name, FieldVariant.Ghost);
        var window = Show(field);
        try
        {
            Trigger(field).Padding.Left.ShouldBe(8);
            Trigger(field).Padding.Right.ShouldBe(8);
            ArcTheme.Apply(t => t.Compact());
            Pump();
            window.UpdateLayout();
            Trigger(field).Padding.Left.ShouldBe(6);
            Trigger(field).Padding.Right.ShouldBe(6);
        }
        finally
        {
            ArcTheme.Apply(t => t.Density(ArcDensity.Default));
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Ghost_Select_Shows_The_Keyboard_Focus_Ring()
    {
        var select = new Select { Variant = FieldVariant.Ghost, ItemsSource = Options() };
        var window = Show(select);
        try
        {
            select.Focus(NavigationMethod.Tab);
            Pump();
            Press(window, PhysicalKey.ArrowDown);
            Press(window, PhysicalKey.Escape);
            select.IsFocused.ShouldBeTrue();
            HasRing(select).ShouldBeTrue();
            var ring = select.GetVisualDescendants().OfType<Border>().First(b => b.Name == LazyFocusRing.PartName);
            ring.IsVisible.ShouldBeTrue();
            ring.Bounds.Width.ShouldBeGreaterThan(Trigger(select).Bounds.Width);
            ring.BorderBrush.ShouldNotBeNull();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Variant_Is_Settable_At_Runtime()
    {
        var select = new Select { ItemsSource = Options() };
        var window = Show(select);
        try
        {
            select.Variant = FieldVariant.Ghost;
            Pump();
            select.Classes.Contains(":ghost").ShouldBeTrue();
            select.Variant = FieldVariant.Outline;
            Pump();
            select.Classes.Contains(":ghost").ShouldBeFalse();
            select.MinWidth.ShouldBe(180);
        }
        finally
        {
            window.Close();
        }
    }

    private static DropdownMenu Menu(Action<DropdownMenu>? init = null)
    {
        var menu = new DropdownMenu { Label = "Actions" };
        menu.Items.Add(new MenuEntry { Header = "Rename" });
        init?.Invoke(menu);
        return menu;
    }

    private static Button MenuTrigger(DropdownMenu menu) =>
        menu.GetVisualDescendants().OfType<Button>().First(b => b.Name == DropdownMenu.TriggerPart);

    [AvaloniaFact]
    public void DropdownMenu_Defaults_To_Small_Secondary_And_Keeps_Its_Trigger_Height()
    {
        var menu = Menu();
        menu.Size.ShouldBe(ControlSize.Small);
        menu.Variant.ShouldBe(FieldVariant.Outline);
        var window = TestHelpers.Show(new StackPanel { Children = { menu } });
        try
        {
            var trigger = MenuTrigger(menu);
            trigger.Size.ShouldBe(ControlSize.Small);
            trigger.Variant.ShouldBe(ButtonVariant.Secondary);
            trigger.Bounds.Height.ShouldBe(36);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(ControlSize.Small, 36)]
    [InlineData(ControlSize.Medium, 44)]
    [InlineData(ControlSize.Large, 50)]
    public void DropdownMenu_Size_Sets_The_Trigger_Height(ControlSize size, double height)
    {
        var menu = Menu(m => m.Size = size);
        var window = TestHelpers.Show(new StackPanel { Children = { menu } });
        try
        {
            MenuTrigger(menu).Bounds.Height.ShouldBe(height);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void DropdownMenu_Ghost_Uses_The_Ghost_Button_And_Switches_Back()
    {
        var menu = Menu(m => m.Variant = FieldVariant.Ghost);
        var window = TestHelpers.Show(new StackPanel { Children = { menu } });
        try
        {
            var trigger = MenuTrigger(menu);
            trigger.Variant.ShouldBe(ButtonVariant.Ghost);
            menu.Classes.Contains(":ghost").ShouldBeTrue();
            BrushColor(trigger.Background).A.ShouldBe((byte)0);
            BrushColor(trigger.BorderBrush).A.ShouldBe((byte)0);

            menu.Variant = FieldVariant.Outline;
            Dispatcher.UIThread.RunJobs();
            trigger.Variant.ShouldBe(ButtonVariant.Secondary);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void DropdownMenu_Ghost_Open_Keeps_The_Border_Clear()
    {
        var menu = Menu(m => m.Variant = FieldVariant.Ghost);
        var window = TestHelpers.Show(new StackPanel { Children = { menu } });
        try
        {
            menu.IsOpen = true;
            Dispatcher.UIThread.RunJobs();
            var trigger = MenuTrigger(menu);
            BrushColor(trigger.Background).ShouldBe(Muted(menu));
            BrushColor(trigger.BorderBrush).A.ShouldBe((byte)0);
        }
        finally
        {
            window.Close();
        }
    }
}
