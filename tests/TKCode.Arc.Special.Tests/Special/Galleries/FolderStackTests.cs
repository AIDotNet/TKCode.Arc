using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Shouldly;
using TKCode.Arc.Motion;
using TKCode.Arc.Tests.CorePrimitives;

namespace TKCode.Arc.Tests.Special.Photos;

/// <summary>
/// Folder stack: exact closed/fanned/preview geometry and 3D flap perspective projection, hover/click pinning and
/// hover-suppression state machine, fly-out preview with Z-index handoff, keyboard navigation &amp; accessibility,
/// reduced motion &amp; reduced transparency, pooled cards, and zero-allocation motion idle settling.
/// </summary>
public class FolderStackTests
{
    private static List<FolderStackItem> CreateItems(int count, bool withBitmaps = false)
    {
        var names = new[]
        {
            "lounge-chair.jpg", "ceramic-lamp.jpg", "terracotta-waves.jpg",
            "linen-throw.jpg", "stoneware-cups.jpg", "bedroom.jpg", "sunroom.jpg"
        };
        var list = new List<FolderStackItem>(count);
        for (var i = 0; i < count; i++)
        {
            var title = i < names.Length ? names[i] : $"photo-{i + 1}.jpg";
            list.Add(new FolderStackItem
            {
                Id = $"item-{i}",
                Title = title,
                Alt = $"Photo {i + 1}",
                ImageSource = withBitmaps ? PhotosTestPictures.Picture(40, 50) : null,
                AccentColor = Color.FromRgb((byte)(50 + (i * 31) % 160), (byte)(70 + (i * 43) % 140), (byte)(90 + (i * 53) % 130))
            });
        }
        return list;
    }

    private static FolderStack CreateFolder(int count = 7, bool withBitmaps = false)
    {
        var folder = new FolderStack
        {
            Width = 520,
            Height = 400,
            Label = "Moodboard"
        };
        foreach (var item in CreateItems(count, withBitmaps))
        {
            folder.Items.Add(item);
        }
        return folder;
    }

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    // --- Pure geometry & 3D perspective projection math ------------------------------------------------------------------

    [Fact]
    public void Closed_five_card_poses_match_uiarc_reference_exactly()
    {
        var expected = new (double X, double Y, double Rot, double Scale)[]
        {
            (-24, 43, -8, 0.44),
            (-12, 39, -4, 0.44),
            (0, 35, 0, 0.44),
            (12, 39, 4, 0.44),
            (24, 43, 8, 0.44)
        };

        for (var i = 0; i < 5; i++)
        {
            var pose = FolderStackGeometry.ComputeCardPose(i, 5, isOpen: false, activeIndex: -1, previewIndex: -1, 520, 400);
            pose.X.ShouldBe(expected[i].X, 1e-6);
            pose.Y.ShouldBe(expected[i].Y, 1e-6);
            pose.RotateDegrees.ShouldBe(expected[i].Rot, 1e-6);
            pose.Scale.ShouldBe(expected[i].Scale, 1e-6);
        }
    }

    [Fact]
    public void Fanned_hover_lifts_active_card_and_nudges_neighbours_outward()
    {
        var restCenter = FolderStackGeometry.ComputeCardPose(2, 5, isOpen: true, activeIndex: -1, previewIndex: -1, 520, 400);
        var restLeft = FolderStackGeometry.ComputeCardPose(1, 5, isOpen: true, activeIndex: -1, previewIndex: -1, 520, 400);
        var restRight = FolderStackGeometry.ComputeCardPose(3, 5, isOpen: true, activeIndex: -1, previewIndex: -1, 520, 400);

        var hoverCenter = FolderStackGeometry.ComputeCardPose(2, 5, isOpen: true, activeIndex: 2, previewIndex: -1, 520, 400);
        var nudgedLeft = FolderStackGeometry.ComputeCardPose(1, 5, isOpen: true, activeIndex: 2, previewIndex: -1, 520, 400);
        var nudgedRight = FolderStackGeometry.ComputeCardPose(3, 5, isOpen: true, activeIndex: 2, previewIndex: -1, 520, 400);

        hoverCenter.Y.ShouldBe(restCenter.Y - 16.0, 1e-6);
        hoverCenter.Scale.ShouldBe(restCenter.Scale * 1.06, 1e-6);
        nudgedLeft.RotateDegrees.ShouldBe(restLeft.RotateDegrees - 3.5, 1e-6);
        nudgedRight.RotateDegrees.ShouldBe(restRight.RotateDegrees + 3.5, 1e-6);
        nudgedLeft.X.ShouldBeLessThan(restLeft.X);
        nudgedRight.X.ShouldBeGreaterThan(restRight.X);
    }

    [Fact]
    public void Responsive_fan_scale_and_preview_scale_clamp_cleanly_on_narrow_and_short_stages()
    {
        FolderStackGeometry.FanScale(520).ShouldBe(1.0, 1e-6);
        FolderStackGeometry.FanScale(460).ShouldBe(1.0, 1e-6);
        FolderStackGeometry.FanScale(320).ShouldBe(320.0 / 460.0, 1e-6);
        FolderStackGeometry.FanScale(200).ShouldBe(0.55, 1e-6);

        FolderStackGeometry.PreviewScale(520, 400).ShouldBe(1.0, 1e-6);
        FolderStackGeometry.PreviewScale(220, 400).ShouldBe(180.0 / 200.0, 1e-6);
        FolderStackGeometry.PreviewScale(520, 296).ShouldBe(200.0 / 250.0, 1e-6);
    }

    [Fact]
    public void Flap_perspective_matrix_keeps_bottom_hinge_fixed_and_flares_top_rim_forward()
    {
        const double anchorX = 260;
        const double anchorY = 240;
        const double w = FolderStackGeometry.FrontWidth;
        const double h = FolderStackGeometry.FrontHeight;
        var left = anchorX - w * 0.5;

        var m = FolderStackGeometry.FlapPerspectiveMatrix(anchorX, anchorY, w, h, -34, 520);

        // Projective point application (dividing by homogeneous w).
        static Point Project(in Matrix mat, Point p)
        {
            var x = p.X * mat.M11 + p.Y * mat.M21 + mat.M31;
            var y = p.X * mat.M12 + p.Y * mat.M22 + mat.M32;
            var hw = p.X * mat.M13 + p.Y * mat.M23 + mat.M33;
            return new Point(x / hw, y / hw);
        }

        // Bottom hinge corners stay anchored.
        var bl = Project(in m, new Point(0, h));
        var br = Project(in m, new Point(w, h));
        bl.X.ShouldBe(left, 1e-4);
        bl.Y.ShouldBe(anchorY + h, 1e-4);
        br.X.ShouldBe(left + w, 1e-4);
        br.Y.ShouldBe(anchorY + h, 1e-4);

        // Top corners flare outward wider than w and drop slightly down as the flap opens toward the viewer.
        var tl = Project(in m, new Point(0, 0));
        var tr = Project(in m, new Point(w, 0));
        tl.X.ShouldBeLessThan(left - 10);
        tr.X.ShouldBeGreaterThan(left + w + 10);
        tl.Y.ShouldBeGreaterThan(anchorY);
        tr.Y.ShouldBe(tl.Y, 1e-4);
    }

    [Fact]
    public void Stagger_delays_fan_from_middle_outward_and_tuck_from_edges_inward()
    {
        var openMiddle = FolderStackGeometry.StaggerDelaySeconds(2, 5, fanningOpen: true);
        var openInner = FolderStackGeometry.StaggerDelaySeconds(1, 5, fanningOpen: true);
        var openOuter = FolderStackGeometry.StaggerDelaySeconds(0, 5, fanningOpen: true);
        openMiddle.ShouldBe(0, 1e-6);
        openInner.ShouldBe(0.035, 1e-6);
        openOuter.ShouldBe(0.070, 1e-6);

        var closeOuter = FolderStackGeometry.StaggerDelaySeconds(0, 5, fanningOpen: false);
        var closeMiddle = FolderStackGeometry.StaggerDelaySeconds(2, 5, fanningOpen: false);
        closeOuter.ShouldBeLessThan(closeMiddle);
    }

    // --- Component behavior, labels, MaxVisible & state transitions ------------------------------------------------------

    [AvaloniaFact]
    public void Default_state_fans_at_most_MaxVisible_while_label_counts_all_visible_files()
    {
        var folder = CreateFolder(count: 7, withBitmaps: true);
        var window = TestHelpers.Show(folder);
        Settle();

        folder.IsOpen.ShouldBeFalse();
        folder.MaxVisible.ShouldBe(5);
        folder.VisibleItems.Count.ShouldBe(7);
        folder.FannedItems.Count.ShouldBe(5);
        folder.CardPool.Count.ShouldBe(5);

        var nameText = TestHelpers.Descendant<TextBlock>(folder, FolderStack.NameTextPart);
        var countText = TestHelpers.Descendant<TextBlock>(folder, FolderStack.CountTextPart);
        nameText.ShouldNotBeNull();
        countText.ShouldNotBeNull();
        nameText.Text.ShouldBe("Moodboard");
        countText.Text.ShouldBe("7 files");

        // Peeking cards are inert while closed.
        for (var i = 0; i < 5; i++)
        {
            folder.CardPool[i].Focusable.ShouldBeFalse();
            folder.CardPool[i].IsHitTestVisible.ShouldBeFalse();
        }

        window.Close();
    }

    [AvaloniaFact]
    public void Hover_pin_and_suppress_state_machine_matches_uiarc()
    {
        var folder = CreateFolder(count: 5);
        var openChanges = new List<bool>();
        folder.OpenChanged += (_, e) => openChanges.Add(e.IsOpen);
        var window = TestHelpers.Show(folder);
        Settle();

        // Touch hover does not open the folder.
        folder.OnTriggerPointerEntered(PointerType.Touch);
        folder.IsOpen.ShouldBeFalse();

        // Mouse hover opens the folder (unpinned).
        folder.OnTriggerPointerEntered(PointerType.Mouse);
        folder.IsOpen.ShouldBeTrue();
        openChanges.ShouldBe([true]);

        // Clicking trigger while hover-opened pins it open without closing.
        folder.OnTriggerActivated(byPointer: true);
        folder.IsOpen.ShouldBeTrue();

        // Clicking pinned-open trigger closes it and suppresses immediate hover re-open.
        folder.OnTriggerActivated(byPointer: true);
        folder.IsOpen.ShouldBeFalse();
        openChanges.ShouldBe([true, false]);

        folder.OnTriggerPointerEntered(PointerType.Mouse);
        folder.IsOpen.ShouldBeFalse();

        window.Close();
    }

    [AvaloniaFact]
    public void Open_preview_and_close_update_selection_events_pseudoclasses_and_zindex()
    {
        var folder = CreateFolder(count: 5);
        var invoked = new List<(FolderStackItem Item, int Index)>();
        var selections = new List<(FolderStackItem? OldItem, FolderStackItem? NewItem)>();
        folder.ItemInvoked += (_, e) => invoked.Add((e.Item, e.Index));
        folder.SelectionChanged += (_, e) => selections.Add((e.OldItem, e.NewItem));

        var window = TestHelpers.Show(folder);
        Settle();

        folder.Open();
        Settle();
        folder.Classes.Contains(FolderStack.OpenPseudoClass).ShouldBeTrue();
        folder.CurrentFlapAngle.ShouldBe(-34, 1e-4);
        folder.CurrentBackScaleY.ShouldBe(1.04, 1e-4);

        // Cards become interactive when open.
        folder.CardPool[2].Focusable.ShouldBeTrue();
        folder.CardPool[2].IsHitTestVisible.ShouldBeTrue();

        // Activate card 2 -> enters preview.
        folder.OnCardActivated(2, byKeyboard: false);
        Settle();

        folder.SelectedItem.ShouldBe(folder.FannedItems[2]);
        folder.Classes.Contains(FolderStack.PreviewPseudoClass).ShouldBeTrue();
        folder.CardPool[2].ZIndex.ShouldBe(61);
        folder.CardPool[0].ZIndex.ShouldBe(1);
        invoked.Count.ShouldBe(1);
        invoked[0].Index.ShouldBe(2);
        selections.Count.ShouldBe(1);
        selections[0].OldItem.ShouldBeNull();
        selections[0].NewItem.ShouldBe(folder.FannedItems[2]);

        var title = TestHelpers.Descendant<TextBlock>(folder, FolderStack.PreviewTitlePart);
        title.ShouldNotBeNull();
        title.Text.ShouldBe("terracotta-waves.jpg");

        // Close preview -> returns to fan.
        folder.ClosePreview();
        Settle();

        folder.SelectedItem.ShouldBeNull();
        folder.Classes.Contains(FolderStack.PreviewPseudoClass).ShouldBeFalse();
        folder.CardPool[2].ZIndex.ShouldBe(3); // 1 + 2
        selections.Count.ShouldBe(2);
        selections[1].NewItem.ShouldBeNull();

        window.Close();
    }

    // --- Keyboard navigation & accessibility -----------------------------------------------------------------------------

    [AvaloniaFact]
    public void Keyboard_enter_arrows_preview_and_double_escape_restore_focus_cleanly()
    {
        var folder = CreateFolder(count: 4);
        var window = TestHelpers.Show(folder);
        Settle();

        var trigger = TestHelpers.Descendant<FolderStackTrigger>(folder, FolderStack.TriggerPart);
        var closeButton = TestHelpers.Descendant<PhotosIconButton>(folder, FolderStack.CloseButtonPart);
        trigger.ShouldNotBeNull();
        closeButton.ShouldNotBeNull();

        // Trigger automation peer exposes ExpandCollapse.
        var peer = ControlAutomationPeer.CreatePeerForElement(trigger) as IExpandCollapseProvider;
        peer.ShouldNotBeNull();
        peer.ExpandCollapseState.ShouldBe(ExpandCollapseState.Collapsed);
        AutomationProperties.GetName(trigger).ShouldBe("Moodboard, 4 files");

        // Enter on trigger opens folder.
        trigger.Focus(NavigationMethod.Tab);
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Settle();
        folder.IsOpen.ShouldBeTrue();
        peer.ExpandCollapseState.ShouldBe(ExpandCollapseState.Expanded);

        // Focus first card -> ActiveCardIndex lifts card 0.
        folder.CardPool[0].Focus(NavigationMethod.Tab);
        Settle();
        folder.ActiveCardIndex.ShouldBe(0);
        AutomationProperties.GetName(folder.CardPool[0]).ShouldBe("Preview lounge-chair.jpg");

        // ArrowRight moves focus to card 1; ArrowLeft wraps back.
        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        Settle();
        folder.CardPool[1].IsFocused.ShouldBeTrue();
        folder.ActiveCardIndex.ShouldBe(1);

        // Enter on card 1 opens preview and moves focus to close button.
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Settle();
        folder.SelectedItem.ShouldBe(folder.FannedItems[1]);
        closeButton.IsFocused.ShouldBeTrue();

        // First Escape closes preview and returns focus to card 1.
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Settle();
        folder.SelectedItem.ShouldBeNull();
        folder.IsOpen.ShouldBeTrue();
        folder.CardPool[1].IsFocused.ShouldBeTrue();

        // Second Escape closes folder and returns focus to trigger.
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Settle();
        folder.IsOpen.ShouldBeFalse();
        trigger.IsFocused.ShouldBeTrue();

        window.Close();
    }

    [AvaloniaFact]
    public void Hidden_and_disabled_items_are_skipped_by_count_fan_and_keyboard()
    {
        var folder = CreateFolder(count: 4);
        folder.Items[1].IsVisible = false;
        folder.Items[2].IsEnabled = false;

        var window = TestHelpers.Show(folder);
        Settle();

        // 3 visible items remain; item[1] is excluded from both count and fan.
        folder.VisibleItems.Count.ShouldBe(3);
        folder.FannedItems.Count.ShouldBe(3);
        folder.FannedItems[1].IsEnabled.ShouldBeFalse();

        folder.Open();
        Settle();

        // Disabled card cannot be opened in preview and is skipped by ArrowRight.
        folder.OpenPreview(folder.FannedItems[1]);
        folder.SelectedItem.ShouldBeNull();

        folder.CardPool[0].Focus(NavigationMethod.Tab);
        Settle();
        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        Settle();
        folder.CardPool[2].IsFocused.ShouldBeTrue();

        window.Close();
    }

    // --- ItemsSource, ReduceTransparency, Dark theme & selective registration -------------------------------------------

    [AvaloniaFact]
    public void ItemsSource_follows_ObservableCollection_and_reuses_pooled_cards()
    {
        var source = new ObservableCollection<FolderStackItem>(CreateItems(5));
        var folder = new FolderStack { Width = 520, Height = 400, Label = "Assets", ItemsSource = source };
        var window = TestHelpers.Show(folder);
        Settle();

        var initialPool = folder.CardPool.ToArray();
        initialPool.Length.ShouldBe(5);

        // Replace all items: existing pooled FolderStackCard instances must be reused, not recreated.
        source.Clear();
        foreach (var item in CreateItems(5))
        {
            source.Add(item);
        }
        Settle();

        folder.CardPool.Count.ShouldBe(5);
        for (var i = 0; i < 5; i++)
        {
            ReferenceEquals(folder.CardPool[i], initialPool[i]).ShouldBeTrue();
        }

        window.Close();
    }

    [AvaloniaFact]
    public void ReduceTransparency_and_dark_theme_render_cleanly_without_backdrop_blur()
    {
        var folder = CreateFolder(count: 5);
        var window = TestHelpers.Show(folder);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        folder.ReduceTransparency = true;
        folder.Open();
        folder.OpenPreview(folder.FannedItems[0]);
        Settle();

        var scrim = TestHelpers.Descendant<FolderStackScrim>(folder, FolderStack.ScrimPart);
        scrim.ShouldNotBeNull();
        scrim.BackdropEffect.ShouldBeNull();
        scrim.IsVisible.ShouldBeTrue();

        window.Close();
    }

    [AvaloniaFact]
    public void Motion_stops_cleanly_when_settled_and_on_detach()
    {
        var offFolder = CreateFolder(count: 5);
        var offWindow = TestHelpers.Show(offFolder, ArcMotionLevel.Off);
        Settle();

        // Motion Off settles immediately with zero idle loop.
        offFolder.Open();
        offFolder.IsMotionActive.ShouldBeFalse();
        offWindow.Close();

        // Full motion starts the single shared loop on state change and stops cleanly on detach.
        var fullFolder = CreateFolder(count: 5);
        var fullWindow = TestHelpers.Show(fullFolder, ArcMotionLevel.Full);
        Settle();
        fullFolder.IsMotionActive.ShouldBeFalse();

        fullFolder.Open();
        fullFolder.IsMotionActive.ShouldBeTrue();

        fullWindow.Content = null;
        Settle();
        fullFolder.IsMotionActive.ShouldBeFalse();

        fullWindow.Close();
    }

    [AvaloniaFact]
    public void Reduced_motion_snaps_poses_instantly_and_keeps_only_scrim_fade()
    {
        var folder = CreateFolder(count: 5);
        var window = TestHelpers.Show(folder, ArcMotionLevel.Reduced);
        Settle();

        // Opening snaps flap, back, and fanned cards immediately with no spring loop.
        folder.Open();
        folder.CurrentFlapAngle.ShouldBe(-34, 1e-4);
        folder.CurrentBackScaleY.ShouldBe(1.04, 1e-4);
        folder.IsMotionActive.ShouldBeFalse();

        // Opening preview snaps the card pose immediately while running only the scrim/chrome fade.
        folder.OpenPreview(folder.FannedItems[2]);
        folder.CurrentCardPose(2).RotateDegrees.ShouldBe(0, 1e-4);
        folder.IsMotionActive.ShouldBeTrue();
        // Poses did not move behind the flap, so reduced-motion preview must not enable volatile flap blur.
        folder.IsFlapBackdropVolatile.ShouldBeFalse();
        folder.IsScrimBackdropVolatile.ShouldBeTrue();

        for (var i = 0; i < 60 && folder.IsMotionActive; i++)
        {
            folder.StepMotionForTest(1.0 / 60.0);
        }
        folder.IsMotionActive.ShouldBeFalse();
        folder.IsFlapBackdropVolatile.ShouldBeFalse();
        folder.IsScrimBackdropVolatile.ShouldBeFalse();

        window.Close();
    }

    [AvaloniaFact]
    public void Preview_keeps_scrim_volatile_while_background_cards_tuck_and_releases_on_settle()
    {
        var folder = CreateFolder(count: 5);
        var window = TestHelpers.Show(folder, ArcMotionLevel.Full);
        Settle();

        folder.Open();
        for (var i = 0; i < 120 && folder.IsMotionActive; i++)
        {
            folder.StepMotionForTest(1.0 / 60.0);
        }
        folder.IsMotionActive.ShouldBeFalse();

        folder.OpenPreview(folder.FannedItems[2]);
        folder.IsScrimBackdropVolatile.ShouldBeTrue();
        folder.IsFlapBackdropVolatile.ShouldBeTrue();

        // Advance past the 0.20s scrim opacity fade while background cards are still tucking behind the scrim.
        for (var i = 0; i < 14; i++)
        {
            folder.StepMotionForTest(1.0 / 60.0);
        }
        folder.IsMotionActive.ShouldBeTrue();
        folder.IsScrimBackdropVolatile.ShouldBeTrue();

        // Once all springs settle, both backdrop caches relax back to retained/idle.
        for (var i = 0; i < 120 && folder.IsMotionActive; i++)
        {
            folder.StepMotionForTest(1.0 / 60.0);
        }
        folder.IsMotionActive.ShouldBeFalse();
        folder.IsScrimBackdropVolatile.ShouldBeFalse();
        folder.IsFlapBackdropVolatile.ShouldBeFalse();

        window.Close();
    }

    [AvaloniaFact]
    public void Item_property_updates_patch_incrementally_without_rebuilding_or_waking_motion()
    {
        var folder = CreateFolder(count: 7);
        var window = TestHelpers.Show(folder, ArcMotionLevel.Full);
        Settle();

        folder.Open();
        for (var i = 0; i < 120 && folder.IsMotionActive; i++)
        {
            folder.StepMotionForTest(1.0 / 60.0);
        }
        folder.IsMotionActive.ShouldBeFalse();

        // Updating a non-fanned item (index 6 >= MaxVisible 5) must be a no-op with zero motion restart.
        folder.Items[6].Title = "offscreen-renamed.jpg";
        folder.Items[6].AccentColor = Colors.Coral;
        folder.Items[6].IsEnabled = false;
        folder.IsMotionActive.ShouldBeFalse();

        // Updating title/accent on a fanned & previewed item patches in place without waking motion.
        folder.OpenPreview(folder.FannedItems[1]);
        for (var i = 0; i < 120 && folder.IsMotionActive; i++)
        {
            folder.StepMotionForTest(1.0 / 60.0);
        }
        folder.IsMotionActive.ShouldBeFalse();

        folder.FannedItems[1].Title = "updated-lamp.jpg";
        folder.FannedItems[1].AccentColor = Colors.Teal;
        folder.IsMotionActive.ShouldBeFalse();
        AutomationProperties.GetName(folder.CardPool[1]).ShouldBe("Preview updated-lamp.jpg");
        var title = TestHelpers.Descendant<TextBlock>(folder, FolderStack.PreviewTitlePart);
        title.ShouldNotBeNull();
        title.Text.ShouldBe("updated-lamp.jpg");

        // Disabling the currently previewed item closes preview cleanly.
        folder.FannedItems[1].IsEnabled = false;
        folder.SelectedItem.ShouldBeNull();

        window.Close();
    }

    [AvaloniaFact]
    public void Card_shadow_and_flap_surface_use_bitmap_cache_without_extra_border_wrapper()
    {
        var folder = CreateFolder(count: 5, withBitmaps: true);
        var window = TestHelpers.Show(folder);
        Settle();

        var flap = TestHelpers.Descendant<FolderStackFlap>(folder, FolderStack.FlapPart);
        flap.ShouldNotBeNull();
        var flapCached = false;
        foreach (var child in flap.GetVisualChildren())
        {
            if (ReferenceEquals(child.CacheMode, FolderStackSharedResources.StaticSurfaceCache))
            {
                flapCached = true;
            }
        }
        flapCached.ShouldBeTrue();

        var card = folder.CardPool[0];
        var hasCachedShadow = false;
        var hasDirectArcImage = false;
        foreach (var child in card.GetVisualChildren())
        {
            child.ShouldNotBeOfType<Border>();
            if (ReferenceEquals(child.CacheMode, FolderStackSharedResources.StaticSurfaceCache))
            {
                hasCachedShadow = true;
            }
            if (child is TKCode.Arc.Primitives.ArcImage)
            {
                hasDirectArcImage = true;
            }
        }
        hasCachedShadow.ShouldBeTrue();
        hasDirectArcImage.ShouldBeTrue();

        window.Close();
    }

    [AvaloniaFact]
    public void Hover_lift_does_not_enable_volatile_flap_backdrop()
    {
        var folder = CreateFolder(count: 5);
        var window = TestHelpers.Show(folder, ArcMotionLevel.Full);
        Settle();

        // Opening enables volatile flap backdrop until the open animation settles.
        folder.Open();
        folder.IsFlapBackdropVolatile.ShouldBeTrue();
        for (var i = 0; i < 120 && folder.IsMotionActive; i++)
        {
            folder.StepMotionForTest(1.0 / 60.0);
        }
        folder.IsMotionActive.ShouldBeFalse();
        folder.IsFlapBackdropVolatile.ShouldBeFalse();

        // Hovering a card in the already-open fan lifts the card without dirtying the frosted flap backdrop.
        folder.OnCardPointerEntered(2);
        folder.IsMotionActive.ShouldBeTrue();
        folder.IsFlapBackdropVolatile.ShouldBeFalse();

        window.Close();
    }

    [Fact]
    public void Geometry_and_projection_hot_path_allocates_zero_bytes()
    {
        // Warm up JIT.
        _ = FolderStackGeometry.ComputeCardPose(2, 5, true, 1, -1, 520, 400);
        _ = FolderStackGeometry.CardMatrix(260, 240, 10, -80, 12, 0.5);
        _ = FolderStackGeometry.BackMatrix(260, 240, 188, 146, 1.04);
        _ = FolderStackGeometry.FlapPerspectiveMatrix(260, 240, 196, 108, -34, 520);

        var before = GC.GetAllocatedBytesForCurrentThread();
        double checksum = 0;
        for (var frame = 0; frame < 600; frame++)
        {
            var angle = -34.0 * (frame / 600.0);
            var back = FolderStackGeometry.BackMatrix(260, 240, 188, 146, 1.0 + 0.04 * (frame / 600.0));
            var flap = FolderStackGeometry.FlapPerspectiveMatrix(260, 240, 196, 108, angle, 520);
            checksum += back.M32 + flap.M23;
            for (var i = 0; i < 5; i++)
            {
                var pose = FolderStackGeometry.ComputeCardPose(i, 5, true, frame % 5, -1, 520, 400);
                var card = FolderStackGeometry.CardMatrix(260, 240, pose.X, pose.Y, pose.RotateDegrees, pose.Scale);
                checksum += card.M31 + card.M32;
            }
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        double.IsFinite(checksum).ShouldBeTrue();
        allocated.ShouldBe(0);
    }

    [AvaloniaFact]
    public void Motion_ticks_stay_low_allocation_and_zero_allocation_once_settled()
    {
        var folder = CreateFolder(count: 5);
        var window = TestHelpers.Show(folder, ArcMotionLevel.Full);
        Settle();

        // Warm up JIT.
        folder.Open();
        for (var i = 0; i < 120 && folder.IsMotionActive; i++)
        {
            folder.StepMotionForTest(1.0 / 60.0);
        }
        folder.Close();
        for (var i = 0; i < 120 && folder.IsMotionActive; i++)
        {
            folder.StepMotionForTest(1.0 / 60.0);
        }

        // Open + mid-flight hover retarget: must settle cleanly with minimal Avalonia MatrixTransform overhead.
        folder.Open();
        folder.StepMotionForTest(1.0 / 60.0);

        var beforeActive = GC.GetAllocatedBytesForCurrentThread();
        var activeFrames = 0;
        for (var i = 0; i < 120 && folder.IsMotionActive; i++)
        {
            if (i == 10)
            {
                folder.OnCardPointerEntered(2);
            }
            folder.StepMotionForTest(1.0 / 60.0);
            activeFrames++;
        }
        var activeAllocated = GC.GetAllocatedBytesForCurrentThread() - beforeActive;

        folder.IsMotionActive.ShouldBeFalse();
        activeFrames.ShouldBeGreaterThan(15);
        // Only Avalonia's internal MatrixProperty change notifications allocate; keep well under 1.5 KB/frame across all 7 visuals.
        (activeAllocated / Math.Max(1, activeFrames)).ShouldBeLessThan(1536);

        // Once settled, stepping performs zero transform writes and allocates 0 bytes.
        var beforeIdle = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 30; i++)
        {
            folder.StepMotionForTest(1.0 / 60.0).ShouldBeFalse();
        }
        var idleAllocated = GC.GetAllocatedBytesForCurrentThread() - beforeIdle;
        idleAllocated.ShouldBe(0);

        window.Close();
    }

    [AvaloniaFact]
    public void UseArcSpecial_UseFolderStack_registers_only_FolderStack_token_and_theme()
    {
        var builder = new ArcBuilder()
            .UseArcSpecial(special => special
                .UseFolderStack()
                .UseFolderStack());
        var runtime = ArcRuntime.Install(new Application(), builder);

        runtime.Theme.Descriptors.ShouldContain(t => t.Identity == "FolderStack");
        runtime.Theme.Descriptors.ShouldNotContain(t => t.Identity == "CoverFlow");
        runtime.Themes.Defines(typeof(FolderStack)).ShouldBeTrue();
        runtime.Themes.Defines(typeof(CoverFlow)).ShouldBeFalse();
    }
}
