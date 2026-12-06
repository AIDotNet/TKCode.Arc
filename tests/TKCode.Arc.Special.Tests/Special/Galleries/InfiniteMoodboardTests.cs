using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using TKCode.Arc.Motion;
using TKCode.Arc.Tests.CorePrimitives;

namespace TKCode.Arc.Tests.Special.Photos;

/// <summary>
/// Infinite moodboard: toroidal non-overlapping grid math, bounded visual pooling across large pans, drag/fling momentum
/// and friction physics, shared-element morph open/close, keyboard navigation, accessibility and reduced motion.
/// </summary>
public class InfiniteMoodboardTests
{
    private static List<MoodboardItem> CreateItems(int count, bool withBitmaps = false)
    {
        var list = new List<MoodboardItem>(count);
        for (var i = 0; i < count; i++)
        {
            list.Add(new MoodboardItem
            {
                Id = $"photo-{i}",
                Title = $"Study {i + 1}",
                Caption = $"Editorial frame #{i + 1}",
                ImageSource = withBitmaps ? PhotosTestPictures.Picture(30, i % 2 == 0 ? 20 : 40) : null,
                AccentColor = Color.FromRgb((byte)(40 + (i * 29) % 180), (byte)(60 + (i * 47) % 160), (byte)(90 + (i * 61) % 140)),
                AspectRatio = i % 3 == 0 ? 1.5 : (i % 3 == 1 ? 0.75 : 1.0)
            });
        }
        return list;
    }

    private static InfiniteMoodboard CreateBoard(int count = 12, bool withBitmaps = false) => new()
    {
        Width = 400,
        Height = 300,
        CellWidth = 140,
        CellHeight = 150,
        Gap = 16,
        Label = "Inspiration",
        Items = CreateItems(count, withBitmaps)
    };

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    // --- Pure toroidal tiling math ---------------------------------------------------------------------------------------

    [Fact]
    public void Toroidal_grid_has_zero_overlapping_tiles_across_large_negative_and_positive_ranges()
    {
        const int count = 20;
        var stride = InfiniteMoodboardTiling.ChooseRowStride(count);
        const double cellW = 180;
        const double cellH = 200;
        const double gap = 16;

        (int BaseX, int BaseY)[] patches = [(0, 0), (-5000, 3200), (12000, -9000)];
        foreach (var (baseX, baseY) in patches)
        {
            var rects = new List<Rect>(64);
            for (var cy = baseY; cy < baseY + 8; cy++)
            {
                for (var cx = baseX; cx < baseX + 8; cx++)
                {
                    var idx = InfiniteMoodboardTiling.ItemIndexForCell(cx, cy, count, stride);
                    var ratio = idx % 2 == 0 ? 1.5 : 0.72;
                    var cell = InfiniteMoodboardTiling.ComputeCell(cx, cy, count, stride, cellW, cellH, gap, ratio);
                    cell.WorldRect.Width.ShouldBeGreaterThan(0);
                    cell.WorldRect.Height.ShouldBeGreaterThan(0);
                    (cell.WorldRect.Width / cell.WorldRect.Height).ShouldBe(ratio, 0.001);
                    rects.Add(cell.WorldRect);
                }
            }

            for (var i = 0; i < rects.Count; i++)
            {
                for (var j = i + 1; j < rects.Count; j++)
                {
                    var intersection = rects[i].Intersect(rects[j]);
                    (intersection.Width <= 0 || intersection.Height <= 0).ShouldBeTrue();
                }
            }
        }
    }

    [Fact]
    public void Toroidal_tiling_wraps_cleanly_with_exact_period_in_X_and_Y()
    {
        const int count = 12;
        var stride = InfiniteMoodboardTiling.ChooseRowStride(count);
        const double cellW = 160;
        const double cellH = 180;
        const double gap = 20;
        var (periodX, periodY) = InfiniteMoodboardTiling.PeriodCells(count);
        var periodW = periodX * (cellW + gap);
        var periodH = periodY * (cellH + gap);

        var a = InfiniteMoodboardTiling.ComputeCell(-3, 5, count, stride, cellW, cellH, gap, 1.33);
        var shiftedX = InfiniteMoodboardTiling.ComputeCell(-3 + periodX, 5, count, stride, cellW, cellH, gap, 1.33);
        var shiftedY = InfiniteMoodboardTiling.ComputeCell(-3, 5 + periodY, count, stride, cellW, cellH, gap, 1.33);

        shiftedX.VisibleIndex.ShouldBe(a.VisibleIndex);
        shiftedX.Depth.ShouldBe(a.Depth, 1e-9);
        shiftedX.WorldRect.X.ShouldBe(a.WorldRect.X + periodW, 1e-6);
        shiftedX.WorldRect.Y.ShouldBe(a.WorldRect.Y, 1e-6);
        shiftedX.WorldRect.Size.ShouldBe(a.WorldRect.Size);

        shiftedY.VisibleIndex.ShouldBe(a.VisibleIndex);
        shiftedY.Depth.ShouldBe(a.Depth, 1e-9);
        shiftedY.WorldRect.X.ShouldBe(a.WorldRect.X, 1e-6);
        shiftedY.WorldRect.Y.ShouldBe(a.WorldRect.Y + periodH, 1e-6);
        shiftedY.WorldRect.Size.ShouldBe(a.WorldRect.Size);
    }

    [Fact]
    public void Neighboring_cells_never_repeat_the_same_item_for_four_or_more_items()
    {
        int[] counts = [4, 8, 12, 20];
        foreach (var count in counts)
        {
            var stride = InfiniteMoodboardTiling.ChooseRowStride(count);
            for (var cy = -4; cy <= 4; cy++)
            {
                for (var cx = -4; cx <= 4; cx++)
                {
                    var current = InfiniteMoodboardTiling.ItemIndexForCell(cx, cy, count, stride);
                    for (var dy = -1; dy <= 1; dy++)
                    {
                        for (var dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dy == 0)
                            {
                                continue;
                            }
                            var neighbor = InfiniteMoodboardTiling.ItemIndexForCell(cx + dx, cy + dy, count, stride);
                            neighbor.ShouldNotBe(current);
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void FindNearestCell_returns_matching_item_closest_to_viewport_center()
    {
        const int count = 15;
        var stride = InfiniteMoodboardTiling.ChooseRowStride(count);
        var pan = new Vector(-1420, 860);
        var viewport = new Size(800, 600);
        var nearest = InfiniteMoodboardTiling.FindNearestCell(7, count, stride, pan, viewport, 180, 200, 16);
        InfiniteMoodboardTiling.ItemIndexForCell(nearest.X, nearest.Y, count, stride).ShouldBe(7);
    }

    // --- Visual pooling & infinite panning -------------------------------------------------------------------------------

    [AvaloniaFact]
    public void Panning_ten_thousand_pixels_in_every_direction_keeps_tile_pool_strictly_bounded()
    {
        var board = CreateBoard(20);
        var window = TestHelpers.Show(board);
        try
        {
            Settle();
            var initialPool = board.PooledSlotCount;
            initialPool.ShouldBeGreaterThan(0);
            board.ActiveSlotCount.ShouldBeGreaterThan(0);

            Vector[] pans =
            [
                new Vector(10_000, 0),
                new Vector(-20_000, 0),
                new Vector(0, 10_000),
                new Vector(0, -25_000),
                new Vector(12_345, 9_876),
                new Vector(-34_567, -23_456)
            ];
            foreach (var delta in pans)
            {
                board.PanBy(delta);
                board.ActiveSlotCount.ShouldBeGreaterThan(0);
                // Recycled pool never explodes even across tens of thousands of pixels.
                board.PooledSlotCount.ShouldBeLessThanOrEqualTo(initialPool + 16);
            }

            board.ResetView();
            board.PanOffset.ShouldBe(default);
            board.ActiveSlotCount.ShouldBeGreaterThan(0);
        }
        finally
        {
            window.Close();
        }
    }

    // --- Pointer drag, tap-to-open, backdrop click, drag-down dismiss & wheel --------------------------------------------

    [AvaloniaFact]
    public void Dragging_pans_one_to_one_and_tapping_a_tile_opens_it_and_backdrop_closes_it()
    {
        var board = CreateBoard(12);
        var invoked = new List<InfiniteMoodboardItemInvokedEventArgs>();
        var selections = new List<InfiniteMoodboardSelectionChangedEventArgs>();
        board.ItemInvoked += (_, e) => invoked.Add(e);
        board.SelectionChanged += (_, e) => selections.Add(e);

        var window = TestHelpers.Show(board);
        try
        {
            Settle();
            var frame = board.Frame.ShouldNotBeNull();
            var start = frame.TranslatePoint(new Point(120, 120), window)!.Value;
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(start + new Point(80, -40), RawInputModifiers.LeftMouseButton);
            window.MouseUp(start + new Point(80, -40), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            board.PanOffset.X.ShouldBe(80, 1);
            board.PanOffset.Y.ShouldBe(-40, 1);
            board.SelectedItem.ShouldBeNull();
            invoked.Count.ShouldBe(0);

            // Tap directly on an active tile inside the frame.
            var targetTile = board.FindBestTileToFocus().ShouldNotBeNull();
            var tapLocal = targetTile.ScreenRect.Center;
            var tapPoint = frame.TranslatePoint(tapLocal, window)!.Value;
            window.MouseDown(tapPoint, MouseButton.Left);
            window.MouseUp(tapPoint, MouseButton.Left);
            Settle();

            invoked.Count.ShouldBe(1);
            invoked[0].Item.ShouldBeSameAs(targetTile.Item);
            invoked[0].Index.ShouldBe(board.IndexInItems(targetTile.Item!));

            board.SelectedItem.ShouldBeSameAs(targetTile.Item);
            board.IsExpanded.ShouldBeTrue();
            board.ExpandedCell.ShouldBe(targetTile.Geometry.Cell);
            board.OverlayHost!.IsVisible.ShouldBeTrue();
            selections.Count.ShouldBe(1);
            selections[0].OldItem.ShouldBeNull();
            selections[0].NewItem.ShouldBeSameAs(targetTile.Item);

            // Click the dimmed backdrop corner to close.
            var backdropPoint = frame.TranslatePoint(new Point(6, 6), window)!.Value;
            window.MouseDown(backdropPoint, MouseButton.Left);
            window.MouseUp(backdropPoint, MouseButton.Left);
            Settle();

            board.SelectedItem.ShouldBeNull();
            board.IsExpanded.ShouldBeFalse();
            board.OverlayHost.IsVisible.ShouldBeFalse();
            selections.Count.ShouldBe(2);
            selections[1].OldItem.ShouldBeSameAs(targetTile.Item);
            selections[1].NewItem.ShouldBeNull();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Dragging_expanded_photo_down_past_threshold_closes_it()
    {
        var board = CreateBoard(8);
        var window = TestHelpers.Show(board);
        try
        {
            Settle();
            board.Open(board.Items![0]);
            Settle();
            board.IsExpanded.ShouldBeTrue();

            var card = board.ExpandedPhoto.ShouldNotBeNull();
            var start = card.TranslatePoint(new Point(card.Bounds.Width * 0.5, card.Bounds.Height * 0.5), window)!.Value;
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(start + new Point(0, 120), RawInputModifiers.LeftMouseButton);
            window.MouseUp(start + new Point(0, 120), MouseButton.Left);
            Settle();

            board.SelectedItem.ShouldBeNull();
            board.IsExpanded.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Mouse_wheel_and_shift_wheel_pan_the_canvas()
    {
        var board = CreateBoard(10);
        var window = TestHelpers.Show(board);
        try
        {
            Settle();
            var frame = board.Frame.ShouldNotBeNull();
            var center = frame.TranslatePoint(new Point(200, 150), window)!.Value;

            window.MouseWheel(center, new Vector(0, -1), RawInputModifiers.None);
            board.PanOffset.Y.ShouldBeLessThan(0);
            var afterVertical = board.PanOffset;

            window.MouseWheel(center, new Vector(0, 1), RawInputModifiers.Shift);
            board.PanOffset.X.ShouldBeGreaterThan(afterVertical.X);
        }
        finally
        {
            window.Close();
        }
    }

    // --- Full motion physics & shared-element spring morph ---------------------------------------------------------------

    [AvaloniaFact]
    public void Under_full_motion_momentum_fling_coasts_decays_by_friction_and_stops_at_rest()
    {
        var clock = new ManualFrameClock();
        using var _ = clock.Install();

        var highFriction = CreateBoard(12);
        highFriction.Friction = 0.97;
        var lowFriction = CreateBoard(12);
        lowFriction.Friction = 0.80;

        var winHigh = TestHelpers.Show(highFriction, ArcMotionLevel.Full);
        var winLow = TestHelpers.Show(lowFriction, ArcMotionLevel.Full);
        try
        {
            Settle();
            highFriction.StartMomentum(new Vector(1600, -800));
            lowFriction.StartMomentum(new Vector(1600, -800));
            highFriction.IsPhysicsRunning.ShouldBeTrue();

            CoreFrames.Run(clock, 6);
            highFriction.PanOffset.X.ShouldBeGreaterThan(0);
            highFriction.PanOffset.Y.ShouldBeLessThan(0);
            highFriction.TrailOffset.Length.ShouldBeGreaterThan(1);
            Math.Abs(highFriction.TiltRadians).ShouldBeGreaterThan(0.001);
            highFriction.Velocity.Length.ShouldBeLessThan(new Vector(1600, -800).Length);

            // Advance enough frames for both boards to coast completely to rest.
            CoreFrames.Run(clock, 320);

            highFriction.Velocity.ShouldBe(default);
            highFriction.TrailOffset.ShouldBe(default);
            highFriction.TiltRadians.ShouldBe(0);
            highFriction.IsPhysicsRunning.ShouldBeFalse();

            lowFriction.Velocity.ShouldBe(default);
            lowFriction.IsPhysicsRunning.ShouldBeFalse();

            // Higher retention friction coasts significantly farther than lower retention friction.
            highFriction.PanOffset.X.ShouldBeGreaterThan(lowFriction.PanOffset.X * 2);
        }
        finally
        {
            winHigh.Close();
            winLow.Close();
        }
    }

    [AvaloniaFact]
    public void Under_full_motion_expansion_morphs_from_tile_and_reverse_spring_tracks_live_tile_after_pan()
    {
        var clock = new ManualFrameClock();
        using var _ = clock.Install();

        var board = CreateBoard(12);
        var window = TestHelpers.Show(board, ArcMotionLevel.Full);
        try
        {
            Settle();
            var tile = board.FindBestTileToFocus().ShouldNotBeNull();
            var item = tile.Item.ShouldNotBeNull();
            var initialHomeRect = tile.ScreenRect;

            board.OpenFromCell(item, tile.Geometry.Cell);
            board.IsAnimatingExpansion.ShouldBeTrue();

            CoreFrames.Run(clock, 3);
            // Mid-opening: board blurs, source tile is hidden and card grows between home rect and target rect.
            board.BoardLayer!.Effect.ShouldNotBeNull();
            tile.IsHiddenAsExpandedSource.ShouldBeTrue();
            board.ExpansionProgress.ShouldBeGreaterThan(0);
            board.ExpansionProgress.ShouldBeLessThan(1);
            board.CurrentExpandedRect.Width.ShouldBeGreaterThan(initialHomeRect.Width);
            board.CurrentExpandedRect.Width.ShouldBeLessThan(board.ExpandedTargetRect.Width + 20);

            // Settle open.
            CoreFrames.Run(clock, 80);
            board.ExpansionProgress.ShouldBe(1, 0.01);

            // Shift canvas while open so the home tile moves to a brand-new screen coordinate.
            board.PanBy(new Vector(70, -45));
            var shiftedHome = board.GetLiveHomeRect();
            shiftedHome.X.ShouldBe(initialHomeRect.X + 70, 1);
            shiftedHome.Y.ShouldBe(initialHomeRect.Y - 45, 1);

            // Close: the card flies smoothly toward the shifted live tile rect.
            board.Close();
            CoreFrames.Run(clock, 8);
            var midClose = board.CurrentExpandedRect;
            board.ExpansionProgress.ShouldBeLessThan(0.95);
            // Card center lies between ExpandedTargetRect center and shiftedHome center.
            var toShifted = Math.Abs(midClose.Center.X - shiftedHome.Center.X);
            var toOld = Math.Abs(midClose.Center.X - initialHomeRect.Center.X);
            (toShifted < Math.Abs(board.ExpandedTargetRect.Center.X - shiftedHome.Center.X) || toShifted <= toOld + 5).ShouldBeTrue();

            // Finish closing.
            CoreFrames.Run(clock, 80);
            TestHelpers.PumpUntil(() => !board.OverlayHost!.IsVisible, 2000).ShouldBeTrue();
            board.ShownExpandedItem.ShouldBeNull();
            board.BoardLayer.Effect.ShouldBeNull();
            tile.IsHiddenAsExpandedSource.ShouldBeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    // --- Reduced motion --------------------------------------------------------------------------------------------------

    [AvaloniaFact]
    public void Under_reduced_motion_momentum_and_tilt_are_disabled_and_expansion_crossfades_without_flying()
    {
        var clock = new ManualFrameClock();
        using var _ = clock.Install();

        var board = CreateBoard(10);
        var window = TestHelpers.Show(board, ArcMotionLevel.Reduced);
        try
        {
            Settle();
            board.StartMomentum(new Vector(1800, 900));
            board.Velocity.ShouldBe(default);
            board.TrailOffset.ShouldBe(default);
            board.TiltRadians.ShouldBe(0);
            board.IsPhysicsRunning.ShouldBeFalse();

            board.Open(board.Items![0]);
            CoreFrames.Run(clock, 4);
            // Under reduced motion the card crossfades in place with no spatial flight or board blur.
            board.ExpandedPhoto!.MorphTransform.Matrix.ShouldBe(Matrix.Identity);
            board.BoardLayer!.Effect.ShouldBeNull();
            board.ExpandedPhoto.Opacity.ShouldBeGreaterThan(0);

            CoreFrames.Run(clock, 30);
            board.ExpandedPhoto.Opacity.ShouldBe(1, 0.01);
        }
        finally
        {
            window.Close();
        }
    }

    // --- Keyboard, focus ring & accessibility ----------------------------------------------------------------------------

    [AvaloniaFact]
    public void Keyboard_navigates_board_opens_steps_through_expanded_photos_and_Escape_restores_focus()
    {
        var board = CreateBoard(6);
        var window = TestHelpers.Show(board);
        try
        {
            Settle();
            AutomationProperties.GetName(board).ShouldBe("Inspiration");

            var tile = board.FindBestTileToFocus().ShouldNotBeNull();
            tile.Focus(NavigationMethod.Tab);
            TestHelpers.IsFocusRingVisible(tile).ShouldBeTrue();

            var beforePan = board.PanOffset;
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            board.PanOffset.X.ShouldBe(beforePan.X - (board.CellWidth + board.Gap), 1);

            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            board.PanOffset.Y.ShouldBe(beforePan.Y - (board.CellHeight + board.Gap), 1);

            // Open with Enter.
            var focusedTile = board.FindBestTileToFocus().ShouldNotBeNull();
            focusedTile.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Settle();

            board.SelectedItem.ShouldBeSameAs(focusedTile.Item);
            board.ExpandedPhoto!.IsFocused.ShouldBeTrue();

            // Navigate expanded photos via Home, ArrowRight, End, ArrowLeft.
            window.KeyPressQwerty(PhysicalKey.Home, RawInputModifiers.None);
            board.SelectedItem.ShouldBeSameAs(board.Items![0]);
            board.PreviousButton!.IsEnabled.ShouldBeFalse();
            board.NextButton!.IsEnabled.ShouldBeTrue();

            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            board.SelectedItem.ShouldBeSameAs(board.Items[1]);

            window.KeyPressQwerty(PhysicalKey.End, RawInputModifiers.None);
            board.SelectedItem.ShouldBeSameAs(board.Items[^1]);
            board.NextButton.IsEnabled.ShouldBeFalse();

            window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
            board.SelectedItem.ShouldBeSameAs(board.Items[^2]);

            // Escape closes and restores focus to a board tile.
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Settle();
            board.SelectedItem.ShouldBeNull();
            board.ActiveSlots.Values.Any(t => t.IsFocused).ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    // --- Feature toggles, disabled/hidden items, captions, bitmaps & GC --------------------------------------------------

    [AvaloniaFact]
    public void IsZoomEnabled_false_prevents_expansion_but_still_raises_ItemInvoked()
    {
        var board = CreateBoard(6);
        board.IsZoomEnabled = false;
        var invokedCount = 0;
        board.ItemInvoked += (_, _) => invokedCount++;

        var window = TestHelpers.Show(board);
        try
        {
            Settle();
            var tile = board.FindBestTileToFocus().ShouldNotBeNull();
            tile.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);

            invokedCount.ShouldBe(1);
            board.SelectedItem.ShouldBeNull();

            board.Open(board.Items![0]);
            board.SelectedItem.ShouldBeNull();

            // Enabling zoom opens cleanly; disabling zoom while open closes it.
            board.IsZoomEnabled = true;
            board.Open(board.Items[0]);
            board.SelectedItem.ShouldBeSameAs(board.Items[0]);

            board.IsZoomEnabled = false;
            board.SelectedItem.ShouldBeNull();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ShowCaptions_toggles_caption_bar_and_hidden_or_disabled_items_are_skipped()
    {
        var items = new ObservableCollection<MoodboardItem>(CreateItems(5));
        items[1].IsVisible = false;
        items[2].IsEnabled = false;

        var board = new InfiniteMoodboard
        {
            Width = 400,
            Height = 300,
            CellWidth = 140,
            CellHeight = 140,
            Items = items
        };
        var window = TestHelpers.Show(board);
        try
        {
            Settle();
            // Hidden item is never placed in active slots and cannot be opened.
            board.ActiveSlots.Values.ShouldNotContain(t => ReferenceEquals(t.Item, items[1]));
            board.Open(items[1]);
            board.SelectedItem.ShouldBeNull();

            // Disabled item cannot be opened.
            board.Open(items[2]);
            board.SelectedItem.ShouldBeNull();

            // Open first item and verify captions & disabled-item skip on ArrowRight.
            board.Open(items[0]);
            Settle();
            board.CaptionBar!.IsVisible.ShouldBeTrue();
            board.CaptionTitle!.Text.ShouldBe("Study 1");
            board.CaptionText!.Text.ShouldBe("Editorial frame #1");

            board.ShowCaptions = false;
            board.CaptionBar.IsVisible.ShouldBeFalse();
            board.ShowCaptions = true;
            board.CaptionBar.IsVisible.ShouldBeTrue();

            // ArrowRight skips hidden items[1] and disabled items[2], landing on items[3].
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            board.SelectedItem.ShouldBeSameAs(items[3]);

            // Removing the open item from the ObservableCollection closes cleanly.
            items.Remove(items[3]);
            Dispatcher.UIThread.RunJobs();
            board.SelectedItem.ShouldBeNull();

            // Clearing all items recycles every active slot.
            items.Clear();
            Dispatcher.UIThread.RunJobs();
            board.ActiveSlotCount.ShouldBe(0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Real_ImageSource_discovers_natural_aspect_ratio_when_unspecified()
    {
        var item = new MoodboardItem
        {
            Title = "Wide Panorama",
            ImageSource = PhotosTestPictures.Picture(40, 20),
            AspectRatio = 0
        };
        var board = new InfiniteMoodboard
        {
            Width = 400,
            Height = 300,
            CellWidth = 160,
            CellHeight = 160,
            Items = [item]
        };
        var window = TestHelpers.Show(board);
        try
        {
            TestHelpers.PumpUntil(() =>
            {
                var slot = board.ActiveSlots.Values.FirstOrDefault();
                return slot is not null && Math.Abs(slot.SlotSize.Width / slot.SlotSize.Height - 2.0) < 0.02;
            }, 2000).ShouldBeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Closing_window_does_not_leak_board_observed_through_live_collection()
    {
        var sharedItems = new ObservableCollection<MoodboardItem>(CreateItems(6));
        var reference = TestHelpers.ShowAndClose(
            () => new InfiniteMoodboard { Width = 400, Height = 300, Items = sharedItems },
            board =>
            {
                board.PanBy(new Vector(120, -60));
                board.Open(sharedItems[0]);
                board.Close();
            });
        TestHelpers.Collect(reference);
        GC.KeepAlive(sharedItems);
        reference.IsAlive.ShouldBeFalse();
    }
}
