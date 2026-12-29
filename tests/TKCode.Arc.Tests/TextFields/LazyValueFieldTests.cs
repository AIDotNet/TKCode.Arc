using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using TKCode.Arc.Primitives;

namespace TKCode.Arc.Tests.TextFields;

/// <summary>
/// LazyValueField: zero-editor-at-rest visual tree, read-only fast path, lazy editor mounting and unmounting,
/// keyboard & pointer editing, live 1Hz telemetry protection, deferred batch commit/revert & :dirty state,
/// custom EditorTemplate, validation, focus ring, theme switch, and virtualized 500-card integration.
/// </summary>
public class LazyValueFieldTests
{
    private static int CountVisuals<T>(Visual root) where T : Visual
        => root.GetVisualDescendants().OfType<T>().Count();

    [AvaloniaFact]
    public void At_Rest_Contains_Zero_Editors_And_Only_Minimal_Display_Nodes()
    {
        var field = new LazyValueField { Value = "42.5" };
        var window = TestHelpers.Show(field);
        try
        {
            field.IsEditing.ShouldBeFalse();
            field.DisplayText.ShouldBe("42.5");

            // Zero editor, zero ScrollViewer, zero ContentPresenter, zero ArcContentSwap, zero focus ring at rest!
            CountVisuals<TextBox>(field).ShouldBe(0);
            CountVisuals<ScrollViewer>(field).ShouldBe(0);
            CountVisuals<ContentPresenter>(field).ShouldBe(0);
            CountVisuals<ArcContentSwap>(field).ShouldBe(0);
            TestHelpers.IsFocusRingVisible(field).ShouldBeFalse();

            // Optional label/unit TextBlocks are not created when null/empty.
            field.GetVisualDescendants().OfType<TextBlock>().Count().ShouldBe(1);

            // Setting Label and Unit lazily materializes only those lightweight TextBlocks.
            field.Label = "Temp";
            field.Unit = "°C";
            Dispatcher.UIThread.RunJobs();
            field.GetVisualDescendants().OfType<TextBlock>().Count().ShouldBe(3);
            CountVisuals<TextBox>(field).ShouldBe(0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ReadOnly_Never_Mounts_Editor_On_Click_Keyboard_Or_BeginEdit()
    {
        var field = new LazyValueField
        {
            Value = "101.3",
            Unit = "kPa",
            IsReadOnly = true
        };
        var window = TestHelpers.Show(field);
        try
        {
            field.Classes.Contains(LazyValueField.ReadOnlyPseudoClass).ShouldBeTrue();

            field.BeginEdit().ShouldBeFalse();
            CountVisuals<TextBox>(field).ShouldBe(0);

            field.Focus();
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.F2, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            field.IsEditing.ShouldBeFalse();
            CountVisuals<TextBox>(field).ShouldBe(0);

            var center = field.Bounds.Center;
            window.MouseDown(center, MouseButton.Left);
            window.MouseUp(center, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            field.IsEditing.ShouldBeFalse();
            CountVisuals<TextBox>(field).ShouldBe(0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Enter_Mounts_Editor_Commits_And_Unmounts_Back_To_Zero_Editor()
    {
        var field = new LazyValueField { Label = "Setpoint", Value = "25.0", Unit = "°C" };
        var window = TestHelpers.Show(field);
        try
        {
            LazyValueCommittedEventArgs? committed = null;
            LazyValueChangedEventArgs? changed = null;
            var editStarted = false;
            field.EditStarted += (_, _) => editStarted = true;
            field.ValueCommitted += (_, e) => committed = e;
            field.ValueChanged += (_, e) => changed = e;

            field.Focus();
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            editStarted.ShouldBeTrue();
            field.IsEditing.ShouldBeTrue();
            field.Classes.Contains(LazyValueField.EditingPseudoClass).ShouldBeTrue();
            CountVisuals<TextBox>(field).ShouldBe(1);

            var editor = TestHelpers.Descendant<TextBox>(field);
            editor.IsFocused.ShouldBeTrue();
            editor.SelectedText.ShouldBe("25.0");

            window.KeyTextInput("31.5");
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            field.IsEditing.ShouldBeFalse();
            field.Classes.Contains(LazyValueField.EditingPseudoClass).ShouldBeFalse();
            field.Value.ShouldBe("31.5");
            field.DisplayText.ShouldBe("31.5");
            committed.ShouldNotBeNull();
            committed!.OldValue.ShouldBe("25.0");
            committed.NewValue.ShouldBe("31.5");
            changed.ShouldNotBeNull();
            changed!.NewValue.ShouldBe("31.5");

            // Back to zero-editor at rest!
            CountVisuals<TextBox>(field).ShouldBe(0);
            CountVisuals<ScrollViewer>(field).ShouldBe(0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Pointer_Click_Starts_Edit_And_Escape_Cancels_Without_Mutating_Value()
    {
        var field = new LazyValueField { Value = "1200", Unit = "RPM" };
        var window = TestHelpers.Show(field);
        try
        {
            var canceled = false;
            field.EditCanceled += (_, _) => canceled = true;

            var center = field.Bounds.Center;
            window.MouseDown(center, MouseButton.Left);
            window.MouseUp(center, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            field.IsEditing.ShouldBeTrue();
            CountVisuals<TextBox>(field).ShouldBe(1);

            window.KeyTextInput("9999");
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            canceled.ShouldBeTrue();
            field.IsEditing.ShouldBeFalse();
            field.Value.ShouldBe("1200");
            field.DisplayText.ShouldBe("1200");
            CountVisuals<TextBox>(field).ShouldBe(0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void External_Live_Updates_Refresh_Idle_Display_And_Do_Not_Clobber_Active_Edit()
    {
        var field = new LazyValueField { Value = "10.0" };
        var window = TestHelpers.Show(field);
        try
        {
            field.AnimateExternalUpdates.ShouldBeFalse();

            // Simulate 1Hz live polling while idle.
            field.Value = "10.2";
            field.Value = "10.4";
            field.DisplayText.ShouldBe("10.4");
            CountVisuals<TextBox>(field).ShouldBe(0);

            // Enter edit mode and type a draft.
            field.BeginEdit().ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            var editor = TestHelpers.Descendant<TextBox>(field);
            editor.Text = "55.0";

            // External telemetry arrives while the user is typing!
            field.Value = "10.8";
            field.Value = "11.1";
            Dispatcher.UIThread.RunJobs();

            // User's active draft MUST NOT be overwritten!
            editor.Text.ShouldBe("55.0");

            // Canceling reveals the latest live value.
            field.CancelEdit();
            Dispatcher.UIThread.RunJobs();
            field.IsEditing.ShouldBeFalse();
            field.DisplayText.ShouldBe("11.1");
            CountVisuals<TextBox>(field).ShouldBe(0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Deferred_Mode_Stages_Dirty_Draft_Protects_Against_Polling_And_Supports_Commit_And_Revert()
    {
        var field = new LazyValueField
        {
            Value = "20.0",
            CommitMode = LazyValueCommitMode.Deferred,
            PreserveDirtyOnExternalUpdate = true
        };
        var window = TestHelpers.Show(field);
        try
        {
            LazyValueCommittedEventArgs? committed = null;
            field.ValueCommitted += (_, e) => committed = e;

            // Edit and press Enter: unmounts editor, marks dirty, does NOT mutate Value yet.
            field.BeginEdit().ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            var editor = TestHelpers.Descendant<TextBox>(field);
            editor.Text = "28.5";
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            field.IsEditing.ShouldBeFalse();
            CountVisuals<TextBox>(field).ShouldBe(0);
            field.IsDirty.ShouldBeTrue();
            field.Classes.Contains(LazyValueField.DirtyPseudoClass).ShouldBeTrue();
            field.DraftValue.ShouldBe("28.5");
            field.DisplayText.ShouldBe("28.5");
            field.Value.ShouldBe("20.0");
            committed.ShouldBeNull();

            // External 1Hz telemetry updates Value while dirty: draft is preserved!
            field.Value = "20.4";
            Dispatcher.UIThread.RunJobs();
            field.IsDirty.ShouldBeTrue();
            field.DraftValue.ShouldBe("28.5");
            field.DisplayText.ShouldBe("28.5");

            // Batch Commit() pushes draft to Value and clears dirty.
            field.Commit().ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            field.Value.ShouldBe("28.5");
            field.IsDirty.ShouldBeFalse();
            field.Classes.Contains(LazyValueField.DirtyPseudoClass).ShouldBeFalse();
            field.DraftValue.ShouldBeNull();
            field.DisplayText.ShouldBe("28.5");
            committed.ShouldNotBeNull();
            committed!.OldValue.ShouldBe("20.4");
            committed.NewValue.ShouldBe("28.5");

            // Stage another draft and test Revert().
            field.BeginEdit().ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            TestHelpers.Descendant<TextBox>(field).Text = "99.9";
            field.CommitEdit().ShouldBeTrue();
            field.IsDirty.ShouldBeTrue();
            field.DisplayText.ShouldBe("99.9");

            field.Value = "29.0";
            field.Revert();
            field.IsDirty.ShouldBeFalse();
            field.DraftValue.ShouldBeNull();
            field.DisplayText.ShouldBe("29.0");
            field.Value.ShouldBe("29.0");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Custom_EditorTemplate_Mounts_Lazily_And_Unmounts_Cleanly()
    {
        var templateBuilds = 0;
        var field = new LazyValueField
        {
            Value = "50",
            EditorTemplate = new FuncDataTemplate<LazyValueFieldEditContext>((ctx, _) =>
            {
                templateBuilds++;
                var tb = new TextBox { Name = "CustomEditor" };
                tb.Bind(TextBox.TextProperty, new Binding(nameof(LazyValueFieldEditContext.Value)) { Mode = BindingMode.TwoWay });
                return tb;
            })
        };
        var window = TestHelpers.Show(field);
        try
        {
            // Zero builds and zero ContentPresenter at rest.
            templateBuilds.ShouldBe(0);
            CountVisuals<ContentPresenter>(field).ShouldBe(0);
            CountVisuals<TextBox>(field).ShouldBe(0);

            field.BeginEdit().ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();

            templateBuilds.ShouldBe(1);
            CountVisuals<ContentPresenter>(field).ShouldBe(1);
            var custom = TestHelpers.Descendant<TextBox>(field, "CustomEditor");
            custom.Text.ShouldBe("50");
            custom.Text = "75";
            Dispatcher.UIThread.RunJobs();

            field.CommitEdit().ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();

            field.Value.ShouldBe("75");
            field.DisplayText.ShouldBe("75");
            CountVisuals<ContentPresenter>(field).ShouldBe(0);
            CountVisuals<TextBox>(field).ShouldBe(0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Validator_Rejects_Invalid_Input_And_Keeps_Editor_Open()
    {
        var field = new LazyValueField
        {
            Value = "10",
            Validator = text => double.TryParse(text, out var v) && v >= 0 && v <= 100
        };
        var window = TestHelpers.Show(field);
        try
        {
            field.BeginEdit().ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            var editor = TestHelpers.Descendant<TextBox>(field);
            editor.Text = "999";

            field.CommitEdit().ShouldBeFalse();
            field.IsEditing.ShouldBeTrue();
            field.IsInvalid.ShouldBeTrue();
            field.Classes.Contains(LazyValueField.InvalidPseudoClass).ShouldBeTrue();
            field.Value.ShouldBe("10");

            editor.Text = "42";
            field.CommitEdit().ShouldBeTrue();
            field.IsEditing.ShouldBeFalse();
            field.IsInvalid.ShouldBeFalse();
            field.Value.ShouldBe("42");
            CountVisuals<TextBox>(field).ShouldBe(0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Sizes_FocusRing_And_Light_Dark_Theme_Switch_Work_Cleanly()
    {
        var field = new LazyValueField
        {
            Value = "3.14",
            Size = ControlSize.Small,
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = 180
        };
        var window = TestHelpers.Show(field);
        try
        {
            field.Classes.Contains(LazyValueField.SmallPseudoClass).ShouldBeTrue();
            var smallHeight = field.Bounds.Height;

            field.Size = ControlSize.Large;
            Dispatcher.UIThread.RunJobs();
            field.Classes.Contains(LazyValueField.LargePseudoClass).ShouldBeTrue();
            field.Bounds.Height.ShouldBeGreaterThan(smallHeight);

            // LazyFocusRing only builds on keyboard focus.
            TestHelpers.IsFocusRingVisible(field).ShouldBeFalse();
            field.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            TestHelpers.IsFocusRingVisible(field).ShouldBeTrue();

            var lightBg = TestHelpers.ColorOf(field.Background);
            await TestHelpers.ApplyAsync(TestHelpers.Dark);
            var darkBg = TestHelpers.ColorOf(field.Background);
            darkBg.ShouldNotBe(lightBg);
        }
        finally
        {
            await TestHelpers.ApplyAsync(null);
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Virtualized_Grid_With_500_LazyValueFields_Has_Zero_Editors_At_Rest_And_One_While_Editing()
    {
        var items = new ObservableCollection<string>(Enumerable.Range(0, 500).Select(i => $"{i * 1.5:F1}"));
        var list = new ItemsControl
        {
            ItemsSource = items,
            ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingUniformWrapPanel
            {
                MinItemWidth = 180,
                MaxColumns = 4,
                ItemHeight = 48,
                ColumnSpacing = 8,
                RowSpacing = 8,
                OverscanRows = 1
            }),
            ItemTemplate = new FuncDataTemplate<string>((val, _) => new LazyValueField
            {
                Value = val,
                Unit = "bar",
                Size = ControlSize.Small
            })
        };

        var scroller = new ScrollViewer
        {
            Width = 800,
            Height = 320,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Content = list
        };

        var window = TestHelpers.Show(scroller);
        window.Width = 900;
        window.Height = 500;
        Dispatcher.UIThread.RunJobs();
        try
        {
            var panel = scroller.GetVisualDescendants().OfType<VirtualizingUniformWrapPanel>().First();
            panel.RealizedCount.ShouldBeGreaterThan(0);
            panel.RealizedCount.ShouldBeLessThan(60);

            // ZERO TextBox editors across the entire 500-item HMI grid at rest!
            CountVisuals<TextBox>(list).ShouldBe(0);

            // Enter edit mode on card 0: mounts exactly ONE TextBox.
            var firstField = list.GetVisualDescendants().OfType<LazyValueField>().First();
            firstField.BeginEdit().ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            CountVisuals<TextBox>(list).ShouldBe(1);

            // Commit edit: returns immediately to ZERO TextBox editors!
            TestHelpers.Descendant<TextBox>(firstField).Text = "88.8";
            firstField.CommitEdit().ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            firstField.Value.ShouldBe("88.8");
            CountVisuals<TextBox>(list).ShouldBe(0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void LostFocus_Commits_Or_Cancels_Based_On_CommitOnLostFocus()
    {
        var field = new LazyValueField { Value = "10", CommitOnLostFocus = true };
        var other = new Button { Content = "Other" };
        var stack = new StackPanel { Children = { field, other } };
        var window = TestHelpers.Show(stack);
        try
        {
            field.BeginEdit().ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            TestHelpers.Descendant<TextBox>(field).Text = "20";

            other.Focus();
            Dispatcher.UIThread.RunJobs();

            field.IsEditing.ShouldBeFalse();
            field.Value.ShouldBe("20");
            CountVisuals<TextBox>(field).ShouldBe(0);

            field.CommitOnLostFocus = false;
            field.BeginEdit().ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            TestHelpers.Descendant<TextBox>(field).Text = "99";

            other.Focus();
            Dispatcher.UIThread.RunJobs();

            field.IsEditing.ShouldBeFalse();
            field.Value.ShouldBe("20");
            CountVisuals<TextBox>(field).ShouldBe(0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void OriginalValue_Tracks_Dirty_In_Immediate_Mode_And_Supports_Revert_And_ResetDirty()
    {
        var field = new LazyValueField
        {
            Value = "5.0",
            OriginalValue = "5.0",
            CommitMode = LazyValueCommitMode.Immediate
        };
        var window = TestHelpers.Show(field);
        try
        {
            field.IsDirty.ShouldBeFalse();

            field.BeginEdit().ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            TestHelpers.Descendant<TextBox>(field).Text = "7.5";
            field.CommitEdit().ShouldBeTrue();

            field.Value.ShouldBe("7.5");
            field.IsDirty.ShouldBeTrue();
            field.Classes.Contains(LazyValueField.DirtyPseudoClass).ShouldBeTrue();

            field.Revert();
            field.Value.ShouldBe("5.0");
            field.IsDirty.ShouldBeFalse();

            field.BeginEdit().ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            TestHelpers.Descendant<TextBox>(field).Text = "8.0";
            field.CommitEdit().ShouldBeTrue();
            field.IsDirty.ShouldBeTrue();

            field.ResetDirty();
            field.IsDirty.ShouldBeFalse();
            field.OriginalValue.ShouldBe("8.0");
            field.Value.ShouldBe("8.0");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Recycling_DataContext_Change_Clears_Stale_Deferred_Draft()
    {
        var field = new LazyValueField
        {
            DataContext = new object(),
            Value = "10",
            CommitMode = LazyValueCommitMode.Deferred
        };
        var window = TestHelpers.Show(field);
        try
        {
            field.BeginEdit().ShouldBeTrue();
            Dispatcher.UIThread.RunJobs();
            TestHelpers.Descendant<TextBox>(field).Text = "99";
            field.CommitEdit().ShouldBeTrue();
            field.IsDirty.ShouldBeTrue();
            field.DraftValue.ShouldBe("99");

            // Simulate container reuse for a different item in a virtualized grid.
            field.DataContext = new object();
            field.Value = "42";
            Dispatcher.UIThread.RunJobs();

            field.IsDirty.ShouldBeFalse();
            field.DraftValue.ShouldBeNull();
            field.DisplayText.ShouldBe("42");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task FocusRing_Radius_Stays_Concentric_With_Custom_RadiusControl_And_Zero_Radius()
    {
        var field = new LazyValueField { Value = "0", OriginalValue = "0", Size = ControlSize.Small };
        var window = TestHelpers.Show(field);
        try
        {
            field.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();

            var ring = TestHelpers.Descendant<Border>(field, LazyFocusRing.PartName);
            ring.IsVisible.ShouldBeTrue();
            ring.CornerRadius.ShouldBe(new CornerRadius(22));

            await TestHelpers.ApplyAsync(t => t.Token("RadiusControl", "6"));
            Dispatcher.UIThread.RunJobs();
            field.CornerRadius.ShouldBe(new CornerRadius(6));
            ring.CornerRadius.ShouldBe(new CornerRadius(10));

            await TestHelpers.ApplyAsync(t => t.Token("RadiusControl", "0"));
            Dispatcher.UIThread.RunJobs();
            field.CornerRadius.ShouldBe(new CornerRadius(0));
            ring.CornerRadius.ShouldBe(new CornerRadius(0));

            field.CornerRadius = new CornerRadius(4, 4, 0, 0);
            Dispatcher.UIThread.RunJobs();
            ring.CornerRadius.ShouldBe(new CornerRadius(8, 8, 0, 0));
        }
        finally
        {
            await TestHelpers.ApplyAsync(null);
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Pointer_Initiated_Edit_Commit_Does_Not_Show_FocusRing_While_Keyboard_Edit_Does()
    {
        var field = new LazyValueField
        {
            Value = "0",
            OriginalValue = "0",
            CommitMode = LazyValueCommitMode.Immediate
        };
        var other = new Button { Content = "Other" };
        var window = TestHelpers.Show(new StackPanel { Children = { field, other } });
        try
        {
            // Pointer-initiated edit: pressing Enter commits and restores focus without showing :focus-visible ring.
            var center = field.TranslatePoint(field.Bounds.Center, window)!.Value;
            window.MouseDown(center, MouseButton.Left);
            window.MouseUp(center, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            field.IsEditing.ShouldBeTrue();

            window.KeyTextInput("1");
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            field.IsEditing.ShouldBeFalse();
            field.Value.ShouldBe("1");
            field.IsFocused.ShouldBeTrue();
            field.Classes.Contains(":focus-visible").ShouldBeFalse();
            TestHelpers.IsFocusRingVisible(field).ShouldBeFalse();

            // Keyboard-initiated edit: move focus away first, then Tab into field and edit via Enter.
            other.Focus(NavigationMethod.Pointer);
            Dispatcher.UIThread.RunJobs();
            field.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            TestHelpers.IsFocusRingVisible(field).ShouldBeTrue();

            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            field.IsEditing.ShouldBeTrue();

            window.KeyTextInput("2");
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            field.IsEditing.ShouldBeFalse();
            field.Value.ShouldBe("2");
            field.IsFocused.ShouldBeTrue();
            field.Classes.Contains(":focus-visible").ShouldBeTrue();
            TestHelpers.IsFocusRingVisible(field).ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }
}
