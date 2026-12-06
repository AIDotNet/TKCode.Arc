using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using TKCode.Arc.Gestures;

namespace TKCode.Arc;

public partial class InfiniteMoodboard
{
    private const double DismissDragThreshold = 88d;
    private const double DismissFlickVelocity = 480d;

    private DragTracker? _boardDrag;
    private DragTracker? _dismissDrag;
    private readonly VelocityTracker _liveVelocity = new(TimeSpan.FromMilliseconds(90), TimeSpan.FromMilliseconds(60));
    private readonly Stopwatch _dragClock = Stopwatch.StartNew();
    private readonly WheelRouter _wheelRouter = new() { Mode = WheelMode.Pan, PixelsPerWheelUnit = 56d };
    private Vector _dragStartPan;
    private bool _isDraggingBoard;
    private bool _isDraggingDismiss;
    private bool _suppressFocusBringIntoView;

    /// <summary>True while the user is dragging the infinite canvas.</summary>
    internal bool IsDraggingBoard => _isDraggingBoard;

    /// <summary>True while the user is dragging the expanded photo downward to dismiss.</summary>
    internal bool IsDraggingDismiss => _isDraggingDismiss;

    private bool IsFromOverlay(object? source)
    {
        if (source is not Visual visual)
        {
            return false;
        }
        for (Visual? current = visual; current is not null && !ReferenceEquals(current, _frame); current = current.GetVisualParent())
        {
            if (ReferenceEquals(current, _backdrop) || ReferenceEquals(current, _overlayHost))
            {
                return true;
            }
        }
        return false;
    }

    private void AttachInputHandlers()
    {
        if (_frame is not null)
        {
            _boardDrag = new DragTracker(_frame, new DragOptions
            {
                Threshold = 5,
                Axis = DragAxis.Both,
                CapturePointer = true,
                HandledEventsToo = false,
                LeftButtonOnly = true,
                VelocityWindow = TimeSpan.FromMilliseconds(90),
                VelocityStaleAfter = TimeSpan.FromMilliseconds(60)
            })
            {
                CanBegin = e => SelectedItem is null && !IsFromOverlay(e.Source)
            };
            _boardDrag.Pressed += OnBoardDragPressed;
            _boardDrag.Started += OnBoardDragStarted;
            _boardDrag.Moved += OnBoardDragMoved;
            _boardDrag.Completed += OnBoardDragCompleted;
            _boardDrag.Cancelled += OnBoardDragCancelled;
            _boardDrag.Released += OnBoardTapReleased;
        }

        if (_expandedPhoto is not null)
        {
            _dismissDrag = new DragTracker(_expandedPhoto, new DragOptions
            {
                Threshold = 6,
                Axis = DragAxis.Vertical,
                CapturePointer = true,
                HandledEventsToo = false,
                LeftButtonOnly = true,
                VelocityWindow = TimeSpan.FromMilliseconds(90),
                VelocityStaleAfter = TimeSpan.FromMilliseconds(60)
            })
            {
                CanBegin = _ => SelectedItem is not null
            };
            _dismissDrag.Pressed += OnDismissDragPressed;
            _dismissDrag.Started += OnDismissDragStarted;
            _dismissDrag.Moved += OnDismissDragMoved;
            _dismissDrag.Completed += OnDismissDragCompleted;
            _dismissDrag.Cancelled += OnDismissDragCancelled;
            _dismissDrag.Released += OnExpandedCardTapReleased;
        }
    }

    private void DetachInputHandlers()
    {
        if (_boardDrag is not null)
        {
            _boardDrag.Pressed -= OnBoardDragPressed;
            _boardDrag.Started -= OnBoardDragStarted;
            _boardDrag.Moved -= OnBoardDragMoved;
            _boardDrag.Completed -= OnBoardDragCompleted;
            _boardDrag.Cancelled -= OnBoardDragCancelled;
            _boardDrag.Released -= OnBoardTapReleased;
            _boardDrag.Dispose();
            _boardDrag = null;
        }
        if (_dismissDrag is not null)
        {
            _dismissDrag.Pressed -= OnDismissDragPressed;
            _dismissDrag.Started -= OnDismissDragStarted;
            _dismissDrag.Moved -= OnDismissDragMoved;
            _dismissDrag.Completed -= OnDismissDragCompleted;
            _dismissDrag.Cancelled -= OnDismissDragCancelled;
            _dismissDrag.Released -= OnExpandedCardTapReleased;
            _dismissDrag.Dispose();
            _dismissDrag = null;
        }
        _isDraggingBoard = false;
        _isDraggingDismiss = false;
        PseudoClasses.Set(DraggingPseudoClass, false);
    }

    // Board drag & tap ----------------------------------------------------------------------------------------------------

    private void OnBoardDragPressed(object? sender, DragGestureEventArgs e)
    {
        StopMomentum();
        _dragClock.Restart();
        _liveVelocity.Reset();
        _liveVelocity.AddSample(e.Start, TimeSpan.Zero);
    }

    private void OnBoardDragStarted(object? sender, DragGestureEventArgs e)
    {
        _dragStartPan = _panOffset;
        _isDraggingBoard = true;
        PseudoClasses.Set(DraggingPseudoClass, true);
    }

    private void OnBoardDragMoved(object? sender, DragGestureEventArgs e)
    {
        _panOffset = _dragStartPan + e.Offset;
        var elapsed = _dragClock.Elapsed;
        _liveVelocity.AddSample(e.Position, elapsed);
        var liveSpeed = e.Velocity != default ? e.Velocity : _liveVelocity.Velocity;
        SetDragTrailFromVelocity(liveSpeed);
        UpdateTilePool();
    }

    private void OnBoardDragCompleted(object? sender, DragGestureEventArgs e)
    {
        _isDraggingBoard = false;
        PseudoClasses.Set(DraggingPseudoClass, false);
        var releaseVelocity = e.Velocity != default ? e.Velocity : _liveVelocity.GetVelocity(_dragClock.Elapsed);
        StartMomentum(releaseVelocity);
    }

    private void OnBoardDragCancelled(object? sender, DragGestureEventArgs e)
    {
        _isDraggingBoard = false;
        PseudoClasses.Set(DraggingPseudoClass, false);
        SettleTrailToRest();
    }

    private void OnBoardTapReleased(object? sender, DragGestureEventArgs e)
    {
        if (SelectedItem is not null || _frame is null || TopLevel.GetTopLevel(this) is not { } topLevel)
        {
            return;
        }
        var framePoint = topLevel.TranslatePoint(e.Position, _frame);
        if (!framePoint.HasValue)
        {
            return;
        }
        var tile = HitTestSlot(framePoint.Value);
        if (tile is null || tile.Item is not { IsEnabled: true })
        {
            return;
        }
        tile.Focus(NavigationMethod.Pointer);
        InvokeTile(tile);
    }

    // Expanded drag-down dismiss & tap-to-close ---------------------------------------------------------------------------

    private void OnDismissDragPressed(object? sender, DragGestureEventArgs e)
    {
        _pullReturn?.Stop();
    }

    private void OnDismissDragStarted(object? sender, DragGestureEventArgs e)
    {
        _isDraggingDismiss = true;
    }

    private void OnDismissDragMoved(object? sender, DragGestureEventArgs e)
    {
        var offset = e.Offset.Y >= 0 ? e.Offset.Y : RubberBand.Apply(e.Offset.Y, 48d);
        SetPullOffset(offset);
    }

    private void OnDismissDragCompleted(object? sender, DragGestureEventArgs e)
    {
        _isDraggingDismiss = false;
        ReleasePullOffset(e.Velocity.Y);
    }

    private void OnDismissDragCancelled(object? sender, DragGestureEventArgs e)
    {
        _isDraggingDismiss = false;
        ReleasePullOffset(0);
    }

    private void OnExpandedCardTapReleased(object? sender, DragGestureEventArgs e)
    {
        if (SelectedItem is not null)
        {
            Close();
        }
    }

    private void OnBackdropPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (SelectedItem is null)
        {
            return;
        }
        if (e.Pointer.Type == PointerType.Mouse && !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        e.Handled = true;
        Close();
    }

    private void OnCloseButtonClick(object? sender, RoutedEventArgs e) => Close();

    private void OnPreviousButtonClick(object? sender, RoutedEventArgs e) => NavigateExpanded(-1);

    private void OnNextButtonClick(object? sender, RoutedEventArgs e) => NavigateExpanded(1);

    // Wheel and trackpad panning ------------------------------------------------------------------------------------------

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (e.Handled)
        {
            return;
        }
        if (SelectedItem is not null)
        {
            e.Handled = true;
            return;
        }
        if (_visibleItems.Count == 0 || _isDraggingBoard)
        {
            return;
        }
        var action = _wheelRouter.Route(e.Delta, e.KeyModifiers, TimeSpan.FromMilliseconds(e.Timestamp));
        if (action.Kind != WheelActionKind.Pan || action.Pan == default)
        {
            return;
        }
        StopMomentum();
        _panOffset += action.Pan;
        SetDragTrailFromVelocity(action.Pan * 14d);
        UpdateTilePool();
        SettleTrailToRest();
        e.Handled = true;
    }

    // Tile invocation, focus and keyboard navigation ----------------------------------------------------------------------

    internal void InvokeTile(MoodboardTile tile)
    {
        if (tile.Item is not { IsEnabled: true, IsVisible: true } item)
        {
            return;
        }
        var index = IndexInItems(item);
        RaiseEvent(new InfiniteMoodboardItemInvokedEventArgs(ItemInvokedEvent, item, index));
        if (IsZoomEnabled)
        {
            OpenFromCell(item, tile.Geometry.Cell);
        }
    }

    internal void OnTileFocused(MoodboardTile tile)
    {
        if (SelectedItem is not null || _suppressFocusBringIntoView)
        {
            return;
        }
        if (SpecialFocusModality.LastWasPointer(this) != true)
        {
            EnsureTileInView(tile);
        }
    }

    internal void FocusWithoutAutoPan(Control target, NavigationMethod method)
    {
        _suppressFocusBringIntoView = true;
        try
        {
            target.Focus(method);
        }
        finally
        {
            _suppressFocusBringIntoView = false;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
        {
            return;
        }

        if (SelectedItem is not null)
        {
            HandleExpandedKeyDown(e);
            return;
        }

        if (e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        var focusedTile = e.Source as MoodboardTile;
        switch (e.Key)
        {
            case Key.Left:
                StepBoardKey(focusedTile, -1, 0);
                e.Handled = true;
                break;
            case Key.Right:
                StepBoardKey(focusedTile, 1, 0);
                e.Handled = true;
                break;
            case Key.Up:
                StepBoardKey(focusedTile, 0, -1);
                e.Handled = true;
                break;
            case Key.Down:
                StepBoardKey(focusedTile, 0, 1);
                e.Handled = true;
                break;
            case Key.Home:
                ResetView();
                if (focusedTile is not null && FindBestTileToFocus() is { } homeTile)
                {
                    FocusWithoutAutoPan(homeTile, NavigationMethod.Directional);
                }
                e.Handled = true;
                break;
            case Key.End:
                FocusLastVisibleItem(focusedTile is not null);
                e.Handled = true;
                break;
            case Key.Enter or Key.Space:
            {
                var target = focusedTile ?? FindBestTileToFocus();
                if (target is not null)
                {
                    InvokeTile(target);
                    e.Handled = true;
                }
                break;
            }
        }
    }

    private void HandleExpandedKeyDown(KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }
        switch (e.Key)
        {
            case Key.Escape:
                _closedByEscape = true;
                SetCurrentValue(SelectedItemProperty, null);
                e.Handled = true;
                break;
            case Key.Left:
                NavigateExpanded(-1);
                e.Handled = true;
                break;
            case Key.Right:
                NavigateExpanded(1);
                e.Handled = true;
                break;
            case Key.Home:
                NavigateExpandedEdge(toFirst: true);
                e.Handled = true;
                break;
            case Key.End:
                NavigateExpandedEdge(toFirst: false);
                e.Handled = true;
                break;
            case Key.Enter or Key.Space when e.Source is MoodboardExpandedCard:
                _closedByEscape = false;
                Close();
                e.Handled = true;
                break;
        }
    }

    private void StepBoardKey(MoodboardTile? focusedTile, int dxCells, int dyCells)
    {
        if (_visibleItems.Count == 0)
        {
            return;
        }
        var pitchX = CellWidth + Gap;
        var pitchY = CellHeight + Gap;
        var origin = _glideTarget ?? _panOffset;
        StartGlideTo(origin + new Vector(-dxCells * pitchX, -dyCells * pitchY));

        if (focusedTile is null)
        {
            return;
        }
        var startCell = focusedTile.Geometry.Cell;
        for (var step = 1; step <= 4; step++)
        {
            var nextKey = new MoodboardCellKey(startCell.X + dxCells * step, startCell.Y + dyCells * step);
            if (_activeSlots.TryGetValue(nextKey, out var neighbor) && neighbor.Item is { IsEnabled: true })
            {
                FocusWithoutAutoPan(neighbor, NavigationMethod.Directional);
                return;
            }
        }
    }

    private void FocusLastVisibleItem(bool moveFocus)
    {
        if (_visibleItems.Count == 0)
        {
            return;
        }
        var lastIndex = -1;
        for (var i = _visibleItems.Count - 1; i >= 0; i--)
        {
            if (_visibleItems[i].IsEnabled)
            {
                lastIndex = i;
                break;
            }
        }
        if (lastIndex < 0)
        {
            return;
        }
        var item = _visibleItems[lastIndex];
        var cell = FindBestCellForItem(item);
        var ratio = ResolveItemAspectRatio(item, lastIndex);
        var geom = InfiniteMoodboardTiling.ComputeCell(cell.X, cell.Y, _visibleItems.Count, _rowStride, CellWidth, CellHeight, Gap, ratio);
        var viewportW = _viewportSize.Width > 0 ? _viewportSize.Width : (_boardLayer?.Bounds.Width ?? 400);
        var viewportH = _viewportSize.Height > 0 ? _viewportSize.Height : (_boardLayer?.Bounds.Height ?? 300);
        var targetPan = new Vector(viewportW * 0.5 - geom.WorldRect.Center.X, viewportH * 0.5 - geom.WorldRect.Center.Y);
        StartGlideTo(targetPan);

        if (moveFocus && _activeSlots.TryGetValue(cell, out var targetTile) && targetTile.Item is { IsEnabled: true })
        {
            FocusWithoutAutoPan(targetTile, NavigationMethod.Directional);
        }
    }
}
