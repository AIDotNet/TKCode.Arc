using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using TKCode.Arc.Motion;

namespace TKCode.Arc.Tests.Blocks.SocialProof;

public class LogoFieldTests
{
    private static Window Show(Control control, double width = 1050, ArcMotionLevel level = ArcMotionLevel.Off)
    {
        var window = TestHelpers.Show(control, level);
        window.Width = width;
        window.Height = 820;
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    [AvaloniaFact]
    public void Defaults_Render_Curated_Fictional_Brands_With_Case_Studies()
    {
        var field = new LogoField();
        var window = Show(field);
        try
        {
            field.EffectiveItems.Count.ShouldBe(12);
            field.FieldCanvas.ShouldNotBeNull().Tiles.Count.ShouldBe(12);
            field.ShowBrandColors.ShouldBeTrue();
            field.RepelRadius.ShouldBe(220.0);
            field.RepelStrength.ShouldBe(34.0);
            field.SelectedItem.ShouldBeNull();
            field.IsCaseStudyOpen.ShouldBeFalse();
            AutomationProperties.GetName(field).ShouldBe("Customer logos");

            string[] realBrands = ["Figma", "Linear", "Notion", "Slack", "GitHub", "Stripe", "Vercel", "Raycast"];
            field.EffectiveItems.ShouldAllBe(item => !realBrands.Contains(item.Name));
            field.EffectiveItems.ShouldAllBe(item => item.BrandColor.A > 0);
            field.EffectiveItems.ShouldAllBe(item => !string.IsNullOrWhiteSpace(item.IconPath));
            field.EffectiveItems.ShouldAllBe(item => item.HasCaseStudy);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(1050, 6, false, false)]
    [InlineData(640, 4, true, false)]
    [InlineData(420, 3, true, true)]
    public void Responsive_Columns_Adapt_To_Container_Width(double width, int expectedColumns, bool compact, bool narrow)
    {
        var field = new LogoField();
        var window = Show(field, width: width);
        try
        {
            field.EffectiveColumns.ShouldBe(expectedColumns);
            field.FieldCanvas!.Columns.ShouldBe(expectedColumns);
            field.Classes.Contains(LogoField.CompactPseudoClass).ShouldBe(compact);
            field.Classes.Contains(LogoField.NarrowPseudoClass).ShouldBe(narrow);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Explicit_Columns_Override_Responsive_Defaults_And_Coerce_Minimum()
    {
        var field = new LogoField { Columns = 4 };
        var window = Show(field, width: 1100);
        try
        {
            field.EffectiveColumns.ShouldBe(4);
            field.FieldCanvas!.Columns.ShouldBe(4);

            field.Columns = 0;
            Dispatcher.UIThread.RunJobs();
            field.Columns.ShouldBe(1);
            field.EffectiveColumns.ShouldBe(1);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Magnetic_Repulsion_Parts_Neighbors_Anchors_Hovered_Tile_And_Springs_Home()
    {
        var field = new LogoField();
        var window = Show(field, width: 1050, level: ArcMotionLevel.Full);
        try
        {
            var tiles = field.FieldCanvas!.Tiles;
            tiles.Count.ShouldBe(12);
            tiles[0].Slot.Width.ShouldBeGreaterThan(0);

            // Hover directly over tile 0 (top-left of 6x2 grid).
            field.SimulatePointerMove(tiles[0].Slot.Center);
            for (var i = 0; i < 60; i++)
            {
                field.StepPhysics(1.0 / 60.0);
            }

            // Directly hovered tile stays anchored at (0, 0) and elevates.
            tiles[0].OffsetX.ShouldBe(0.0, 0.15);
            tiles[0].OffsetY.ShouldBe(0.0, 0.15);
            tiles[0].Scale.ShouldBeGreaterThan(1.04);

            // Immediate right neighbor (tile 1) pushes radially right (+X).
            tiles[1].OffsetX.ShouldBeGreaterThan(1.0);
            Math.Abs(tiles[1].OffsetY).ShouldBeLessThan(0.25);
            tiles[1].Scale.ShouldBeLessThan(1.0);

            // Immediate lower neighbor (tile 6) pushes radially downward (+Y).
            tiles[6].OffsetY.ShouldBeGreaterThan(1.0);
            Math.Abs(tiles[6].OffsetX).ShouldBeLessThan(0.25);

            // Far right tile (tile 5) sits outside RepelRadius and stays undisturbed.
            tiles[5].OffsetX.ShouldBe(0.0, 0.01);
            tiles[5].OffsetY.ShouldBe(0.0, 0.01);
            tiles[5].Scale.ShouldBe(1.0, 0.001);

            // Faster swipe speed boost pushes neighbors harder.
            var baselineTargetY = field.GetBodyState(6).TargetY;
            field.SimulatePointerMove(tiles[0].Slot.Center, speedBoost: 1.8);
            field.GetBodyState(6).TargetY.ShouldBeGreaterThan(baselineTargetY * 1.4);

            // Leaving the field springs every tile smoothly back to (0, 0, 1.0) and stops the loop.
            field.SimulatePointerExit();
            for (var i = 0; i < 180; i++)
            {
                field.StepPhysics(1.0 / 60.0);
            }

            for (var i = 0; i < tiles.Count; i++)
            {
                tiles[i].OffsetX.ShouldBe(0.0, 0.01);
                tiles[i].OffsetY.ShouldBe(0.0, 0.01);
                tiles[i].Scale.ShouldBe(1.0, 0.001);
            }
            field.IsPhysicsRunning.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(ArcMotionLevel.Reduced)]
    [InlineData(ArcMotionLevel.Off)]
    public void Reduced_And_Off_Motion_Disable_Repulsion_While_Keeping_Case_Study(ArcMotionLevel level)
    {
        var field = new LogoField();
        var window = Show(field, width: 1050, level: level);
        try
        {
            field.Classes.Contains(LogoField.StaticPseudoClass).ShouldBeTrue();
            var tiles = field.FieldCanvas!.Tiles;

            field.SimulatePointerMove(tiles[0].Slot.Center, speedBoost: 1.8);
            field.StepPhysics(1.0 / 60.0).ShouldBeFalse();
            field.IsPhysicsRunning.ShouldBeFalse();

            for (var i = 0; i < tiles.Count; i++)
            {
                tiles[i].OffsetX.ShouldBe(0.0);
                tiles[i].OffsetY.ShouldBe(0.0);
                tiles[i].Scale.ShouldBe(1.0);
            }

            // Case study opening and closing still works cleanly without spatial motion.
            var first = field.EffectiveItems[0];
            field.OpenCaseStudy(first);
            Dispatcher.UIThread.RunJobs();
            field.SelectedItem.ShouldBe(first);
            field.IsCaseStudyOpen.ShouldBeTrue();

            field.CloseCaseStudy();
            Dispatcher.UIThread.RunJobs();
            field.SelectedItem.ShouldBeNull();
            field.IsCaseStudyOpen.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void OpenCaseStudy_And_CloseCaseStudy_Raise_Events_And_Update_Card()
    {
        var field = new LogoField();
        var selectionEvents = new List<LogoFieldSelectionChangedEventArgs>();
        var closeEvents = new List<LogoFieldCaseStudyClosedEventArgs>();
        field.SelectionChanged += (_, e) => selectionEvents.Add(e);
        field.CaseStudyClosed += (_, e) => closeEvents.Add(e);

        var window = Show(field);
        try
        {
            var first = field.EffectiveItems[0];
            var second = field.EffectiveItems[1];

            field.OpenCaseStudy(first);
            Dispatcher.UIThread.RunJobs();
            field.SelectedItem.ShouldBe(first);
            field.IsCaseStudyOpen.ShouldBeTrue();
            field.Classes.Contains(LogoField.CaseStudyOpenPseudoClass).ShouldBeTrue();
            TestHelpers.Descendant<TextBlock>(field, "PART_CaseStudyCompany").Text.ShouldBe(first.Name);
            TestHelpers.Descendant<TextBlock>(field, "PART_CaseStudyMetricValue").Text.ShouldBe(first.MetricValue);
            field.Announcer!.Announcement.ShouldNotBeNull().ShouldContain(first.Name);
            selectionEvents.Count.ShouldBe(1);
            selectionEvents[0].OldItem.ShouldBeNull();
            selectionEvents[0].NewItem.ShouldBe(first);
            closeEvents.ShouldBeEmpty();

            field.OpenCaseStudy(second);
            Dispatcher.UIThread.RunJobs();
            selectionEvents.Count.ShouldBe(2);
            selectionEvents[1].OldItem.ShouldBe(first);
            selectionEvents[1].NewItem.ShouldBe(second);
            closeEvents.ShouldBeEmpty();

            field.CloseCaseStudy();
            Dispatcher.UIThread.RunJobs();
            field.SelectedItem.ShouldBeNull();
            field.IsCaseStudyOpen.ShouldBeFalse();
            field.Classes.Contains(LogoField.CaseStudyOpenPseudoClass).ShouldBeFalse();
            selectionEvents.Count.ShouldBe(3);
            selectionEvents[2].OldItem.ShouldBe(second);
            selectionEvents[2].NewItem.ShouldBeNull();
            closeEvents.Count.ShouldBe(1);
            closeEvents[0].Item.ShouldBe(second);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Cancelling_ItemInvoked_Prevents_Opening_Inline_Case_Study_Card()
    {
        var field = new LogoField();
        LogoFieldItemInvokedEventArgs? received = null;
        field.ItemInvoked += (_, e) =>
        {
            received = e;
            e.Cancel = true;
        };

        var window = Show(field);
        try
        {
            var tile = field.FieldCanvas!.Tiles[2];
            tile.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();

            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            var invoked = received.ShouldNotBeNull();
            invoked.Item.ShouldBe(field.EffectiveItems[2]);
            invoked.Index.ShouldBe(2);
            field.SelectedItem.ShouldBeNull();
            field.IsCaseStudyOpen.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Keyboard_Grid_Navigation_Focus_Ring_And_Escape_Restore_Focus()
    {
        var field = new LogoField();
        var window = Show(field, width: 1050);
        try
        {
            var tiles = field.FieldCanvas!.Tiles;
            tiles.Count(t => t.IsTabStop).ShouldBe(1);

            tiles[0].Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            tiles[0].IsFocused.ShouldBeTrue();
            TestHelpers.IsFocusRingVisible(tiles[0]).ShouldBeTrue();

            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            tiles[1].IsFocused.ShouldBeTrue();

            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            tiles[7].IsFocused.ShouldBeTrue();

            window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            tiles[6].IsFocused.ShouldBeTrue();

            window.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            tiles[0].IsFocused.ShouldBeTrue();

            window.KeyPressQwerty(PhysicalKey.End, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            tiles[11].IsFocused.ShouldBeTrue();

            window.KeyPressQwerty(PhysicalKey.Home, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            tiles[0].IsFocused.ShouldBeTrue();

            // Space opens case study and moves focus to the close button.
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            field.SelectedItem.ShouldBe(field.EffectiveItems[0]);
            field.IsCaseStudyOpen.ShouldBeTrue();
            field.CloseButton!.IsFocused.ShouldBeTrue();

            // Escape closes the case study and restores focus to the originating tile.
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            field.SelectedItem.ShouldBeNull();
            field.IsCaseStudyOpen.ShouldBeFalse();
            tiles[0].IsFocused.ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Case_Study_Previous_And_Next_Navigation_Wraps_Across_Stories()
    {
        var field = new LogoField();
        var window = Show(field);
        try
        {
            var items = field.EffectiveItems;
            field.OpenCaseStudy(items[0]);
            Dispatcher.UIThread.RunJobs();

            field.PreviousButton!.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            field.SelectedItem.ShouldBe(items[^1]);

            field.NextButton!.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            field.SelectedItem.ShouldBe(items[0]);

            // Keyboard Right/Left while open also advances stories.
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            field.SelectedItem.ShouldBe(items[1]);

            window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            field.SelectedItem.ShouldBe(items[0]);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Hidden_Disabled_And_Plain_Items_Are_Handled_Correctly()
    {
        var first = new LogoFieldItem { Id = "a", Name = "Alpha", BrandColor = Color.Parse("#4F6BED"), Quote = "Fast." };
        var hidden = new LogoFieldItem { Id = "b", Name = "Hidden", Quote = "Should not show.", IsVisible = false };
        var disabled = new LogoFieldItem { Id = "c", Name = "Disabled", Quote = "Disabled.", IsEnabled = false };
        var plain = new LogoFieldItem { Id = "d", Name = "Plain Co", BrandColor = Color.Parse("#10B981") };
        var last = new LogoFieldItem { Id = "e", Name = "Omega", BrandColor = Color.Parse("#8B5CF6"), MetricValue = "2×" };

        var field = new LogoField { Items = new AvaloniaList<LogoFieldItem> { first, hidden, disabled, plain, last } };
        var window = Show(field);
        try
        {
            var tiles = field.FieldCanvas!.Tiles;
            tiles.Count.ShouldBe(4);
            tiles.Select(t => t.BrandName).ShouldBe(["Alpha", "Disabled", "Plain Co", "Omega"]);

            // Plain logo without case study is non-interactive and named plainly.
            tiles[2].Focusable.ShouldBeFalse();
            AutomationProperties.GetName(tiles[2]).ShouldBe("Plain Co");
            AutomationProperties.GetName(tiles[0]).ShouldBe("Alpha: read case study");

            // Disabled item cannot open case study.
            field.OpenCaseStudy(disabled);
            field.SelectedItem.ShouldBeNull();

            // ArrowRight skips disabled and plain tiles to reach Omega.
            tiles[0].Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            tiles[3].IsFocused.ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Monochrome_Mode_And_Dynamic_Collection_Removal_Update_Cleanly()
    {
        var items = new AvaloniaList<LogoFieldItem>
        {
            new() { Id = "one", Name = "One", BrandColor = Color.Parse("#4F6BED"), Quote = "First quote." },
            new() { Id = "two", Name = "Two", BrandColor = Color.Parse("#10B981"), Quote = "Second quote." }
        };

        var field = new LogoField { Items = items, ShowBrandColors = false };
        var window = Show(field);
        try
        {
            field.Classes.Contains(LogoField.MonochromePseudoClass).ShouldBeTrue();
            field.FieldCanvas!.Tiles.ShouldAllBe(t => t.Classes.Contains(LogoFieldTile.MonochromePseudoClass));

            field.OpenCaseStudy(items[0]);
            Dispatcher.UIThread.RunJobs();
            field.IsCaseStudyOpen.ShouldBeTrue();

            // Removing the open item closes the case study cleanly.
            items.RemoveAt(0);
            Dispatcher.UIThread.RunJobs();
            field.IsCaseStudyOpen.ShouldBeFalse();
            field.SelectedItem.ShouldBeNull();
            field.FieldCanvas.Tiles.Count.ShouldBe(1);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Detaching_Releases_External_Items_Subscriptions()
    {
        var externalItems = new AvaloniaList<LogoFieldItem>
        {
            new() { Id = "ext", Name = "External", BrandColor = Color.Parse("#4F6BED"), Quote = "Clean teardown." }
        };

        var weakRef = TestHelpers.ShowAndClose(() => new LogoField { Items = externalItems });
        TestHelpers.Collect(weakRef);
        weakRef.IsAlive.ShouldBeFalse();
        GC.KeepAlive(externalItems);
    }
}
