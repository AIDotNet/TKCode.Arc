using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

namespace TKCode.Arc;

public partial class GooeyMenu
{
    private const double MinTouchTargetRadius = 22.0;

    private static readonly Cursor s_handCursor = new(StandardCursorType.Hand);
    private static readonly Cursor s_defaultCursor = new(StandardCursorType.Arrow);

    internal bool HitTestSurface(Point surfacePoint)
    {
        var menuPoint = new Point(surfacePoint.X + _surfaceBounds.X, surfacePoint.Y + _surfaceBounds.Y);
        return HitTestAt(menuPoint) != HitNone;
    }

    internal int HitTestAt(Point menuPoint)
    {
        var triggerCenter = TriggerCenter;
        var triggerHitR = Math.Max(MinTouchTargetRadius, TriggerBaseRadius * _triggerScale.Value) + 1.0;
        var triggerDist = Distance(menuPoint, triggerCenter);

        var bestTarget = triggerDist <= triggerHitR ? HitTrigger : HitNone;
        var bestDist = triggerDist <= triggerHitR ? triggerDist : double.PositiveInfinity;

        if (!IsOpen)
        {
            return bestTarget;
        }

        // Open bubbles are hit-testable; nearest center wins if circles briefly overlap mid-flight.
        var vertical = IsVerticalDirection;
        for (var i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            if (slot.Travel.Value <= 0.15 && slot.FadeOpacity <= 0.15)
            {
                continue;
            }
            var c = ComputeBubbleCenter(i, slot.Travel.Value);
            var r = ComputeBubbleRadius(slot);
            var hitR = Math.Max(MinTouchTargetRadius, r) + 1.0;
            var dist = Distance(menuPoint, c);
            if (dist <= hitR && dist < bestDist)
            {
                bestDist = dist;
                bestTarget = i;
            }
        }

        if (bestTarget != HitNone || !vertical)
        {
            return bestTarget;
        }

        // For vertical menus, visible floating label pills also activate their paired bubble.
        EnsureTextLayouts();
        for (var i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            if (slot.LabelOpacity <= 0.25 || slot.LabelLayout is null)
            {
                continue;
            }
            var c = ComputeBubbleCenter(i, slot.Travel.Value);
            var r = ComputeBubbleRadius(slot);
            var pillRect = ComputeLabelPillRect(slot, c, r, applySlide: false);
            if (pillRect.Contains(menuPoint))
            {
                return i;
            }
        }

        return HitNone;
    }

    private static double Distance(Point a, Point b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (e.Pointer.Type == PointerType.Touch)
        {
            return;
        }
        var hit = IsEffectivelyEnabled ? HitTestAt(e.GetPosition(this)) : HitNone;
        if (hit >= 0 && hit < _slots.Count && !_slots[hit].Item.IsEnabled)
        {
            UpdateCursor(HitNone);
            SetHoveredTarget(HitNone);
            return;
        }
        UpdateCursor(hit);
        SetHoveredTarget(hit);
    }

    /// <inheritdoc />
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        UpdateCursor(HitNone);
        SetHoveredTarget(HitNone);
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.Handled || !IsEffectivelyEnabled)
        {
            return;
        }
        var point = e.GetCurrentPoint(this);
        if (e.Pointer.Type == PointerType.Mouse && !point.Properties.IsLeftButtonPressed)
        {
            return;
        }
        var hit = HitTestAt(point.Position);
        if (hit == HitNone)
        {
            return;
        }
        if (hit >= 0 && hit < _slots.Count && !_slots[hit].Item.IsEnabled)
        {
            e.Handled = true;
            return;
        }
        Focus(NavigationMethod.Pointer);
        _pressedTarget = hit;
        _pressedPointer = e.Pointer;
        e.Pointer.Capture(this);
        e.Handled = true;
        PseudoClasses.Set(PressedPseudoClass, hit == HitTrigger);
        UpdateInteractionSprings();
        InvalidateSurface();
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_pressedTarget == HitNone || !ReferenceEquals(e.Pointer, _pressedPointer))
        {
            return;
        }
        var pressed = _pressedTarget;
        _pressedTarget = HitNone;
        _pressedPointer = null;
        if (ReferenceEquals(e.Pointer.Captured, this))
        {
            e.Pointer.Capture(null);
        }
        PseudoClasses.Set(PressedPseudoClass, false);
        e.Handled = true;

        var releasedOn = HitTestAt(e.GetPosition(this));
        if (releasedOn == pressed)
        {
            if (pressed == HitTrigger)
            {
                Toggle();
            }
            else if (pressed >= 0 && pressed < _slots.Count)
            {
                InvokeVisibleAt(pressed);
            }
        }

        if (e.Pointer.Type == PointerType.Touch)
        {
            SetHoveredTarget(HitNone);
        }
        UpdateInteractionSprings();
        InvalidateSurface();
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (ReferenceEquals(e.Pointer, _pressedPointer))
        {
            CancelPress();
            UpdateInteractionSprings();
            InvalidateSurface();
        }
    }

    private void CancelPress()
    {
        if (_pressedPointer is { } pointer && ReferenceEquals(pointer.Captured, this))
        {
            pointer.Capture(null);
        }
        _pressedTarget = HitNone;
        _pressedPointer = null;
        PseudoClasses.Set(PressedPseudoClass, false);
    }

    private void SetHoveredTarget(int target)
    {
        if (target == _hoveredTarget)
        {
            return;
        }
        _hoveredTarget = target;
        PseudoClasses.Set(HoverPseudoClass, target != HitNone);
        UpdateInteractionSprings();
        InvalidateSurface();
    }

    private void UpdateCursor(int hit)
    {
        var interactive = IsEffectivelyEnabled && (hit == HitTrigger || (hit >= 0 && hit < _slots.Count && _slots[hit].Item.IsEnabled));
        var desired = interactive ? s_handCursor : s_defaultCursor;
        if (!ReferenceEquals(Cursor, desired))
        {
            Cursor = desired;
        }
    }

    /// <inheritdoc />
    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        UpdateFocusRing();
        InvalidateSurface();
    }

    /// <inheritdoc />
    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _focusedIndex = -1;
        UpdateFocusRing();
        if (IsOpen)
        {
            Close();
        }
        InvalidateSurface();
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || !IsEffectivelyEnabled)
        {
            return;
        }

        if (e.Key == Key.Tab)
        {
            // Tab closes the open menu and lets focus move on naturally.
            if (IsOpen)
            {
                _focusedIndex = -1;
                Close();
            }
            return;
        }

        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            if (IsOpen)
            {
                e.Handled = true;
                _focusedIndex = -1;
                Close();
                Focus(NavigationMethod.Tab);
                UpdateFocusRing();
                InvalidateSurface();
            }
            return;
        }

        if (e.Key is Key.Enter or Key.Space && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            if (!IsOpen)
            {
                if (!Classes.Contains(":focus-visible"))
                {
                    Focus(NavigationMethod.Tab);
                }
                _pendingKeyboardFocusFirst = true;
                Open();
                UpdateInteractionSprings();
            }
            else if (_focusedIndex >= 0 && _focusedIndex < _slots.Count)
            {
                InvokeVisibleAt(_focusedIndex);
            }
            else
            {
                Close();
            }
            return;
        }

        if (e.Key is Key.Up or Key.Down or Key.Left or Key.Right)
        {
            if (!IsOpen)
            {
                var opensWithKey = e.Key is Key.Up or Key.Down
                    || (!IsVerticalDirection && e.Key is Key.Left or Key.Right);
                if (opensWithKey)
                {
                    e.Handled = true;
                    if (!Classes.Contains(":focus-visible"))
                    {
                        Focus(NavigationMethod.Directional);
                    }
                    _pendingKeyboardFocusFirst = true;
                    Open();
                    UpdateInteractionSprings();
                }
                return;
            }

            e.Handled = true;
            var step = ArrowStep(e.Key);
            var next = _focusedIndex < 0
                ? (step > 0 ? FirstEnabledVisibleIndex() : LastEnabledVisibleIndex())
                : StepEnabledVisible(_focusedIndex, step);
            if (next >= 0)
            {
                FocusVisibleIndex(next, NavigationMethod.Directional);
            }
            return;
        }

        if (IsOpen && e.Key == Key.Home)
        {
            e.Handled = true;
            var first = FirstEnabledVisibleIndex();
            if (first >= 0)
            {
                FocusVisibleIndex(first, NavigationMethod.Directional);
            }
            return;
        }

        if (IsOpen && e.Key == Key.End)
        {
            e.Handled = true;
            var last = LastEnabledVisibleIndex();
            if (last >= 0)
            {
                FocusVisibleIndex(last, NavigationMethod.Directional);
            }
            return;
        }

        if (IsOpen
            && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) == 0
            && ShortcutSymbolOf(e) is { } symbol)
        {
            for (var i = 0; i < _slots.Count; i++)
            {
                var item = _slots[i].Item;
                if (item.IsEnabled && item.MatchesShortcut(symbol))
                {
                    e.Handled = true;
                    InvokeVisibleAt(i);
                    return;
                }
            }
        }
    }

    private int ArrowStep(Key key) => Direction switch
    {
        GooeyMenuDirection.Up => key is Key.Up or Key.Right ? 1 : -1,
        GooeyMenuDirection.Down => key is Key.Down or Key.Right ? 1 : -1,
        GooeyMenuDirection.Right => key is Key.Right or Key.Down ? 1 : -1,
        GooeyMenuDirection.Left => key is Key.Left or Key.Down ? 1 : -1,
        _ => 1
    };

    private static string? ShortcutSymbolOf(KeyEventArgs e)
    {
        if (e.KeySymbol is { Length: 1 } symbol && char.IsLetterOrDigit(symbol[0]))
        {
            return symbol;
        }
        if (e.Key is >= Key.A and <= Key.Z)
        {
            return ((char)('a' + (e.Key - Key.A))).ToString();
        }
        if (e.Key is >= Key.D0 and <= Key.D9)
        {
            return ((char)('0' + (e.Key - Key.D0))).ToString();
        }
        return null;
    }

    internal void FocusVisibleIndex(int visibleIndex, NavigationMethod method)
    {
        if (visibleIndex < 0 || visibleIndex >= _slots.Count || !_slots[visibleIndex].Item.IsEnabled)
        {
            return;
        }
        if (!IsFocused || (method != NavigationMethod.Pointer && !Classes.Contains(":focus-visible")))
        {
            Focus(method);
        }
        _focusedIndex = visibleIndex;
        UpdateFocusRing();
        UpdateInteractionSprings();
        InvalidateSurface();
    }

    private int FirstEnabledVisibleIndex()
    {
        for (var i = 0; i < _slots.Count; i++)
        {
            if (_slots[i].Item.IsEnabled)
            {
                return i;
            }
        }
        return -1;
    }

    private int LastEnabledVisibleIndex()
    {
        for (var i = _slots.Count - 1; i >= 0; i--)
        {
            if (_slots[i].Item.IsEnabled)
            {
                return i;
            }
        }
        return -1;
    }

    private int StepEnabledVisible(int from, int direction)
    {
        var count = _slots.Count;
        if (count == 0)
        {
            return -1;
        }
        for (var i = 1; i <= count; i++)
        {
            var index = ((from + direction * i) % count + count) % count;
            if (_slots[index].Item.IsEnabled)
            {
                return index;
            }
        }
        return -1;
    }

    internal void InvokeVisibleAt(int visibleIndex)
    {
        if (visibleIndex < 0 || visibleIndex >= _slots.Count || !IsEffectivelyEnabled)
        {
            return;
        }
        var slot = _slots[visibleIndex];
        var item = slot.Item;
        if (!item.IsEnabled || !item.IsVisible)
        {
            return;
        }
        var hadFocus = IsFocused;
        var keyboard = SpecialFocusModality.LastWasPointer(this) != true;

        RaiseEvent(new GooeyMenuItemInvokedEventArgs(ItemInvokedEvent, item, slot.SourceIndex));
        var command = item.Command;
        var parameter = item.CommandParameter;
        if (command?.CanExecute(parameter) == true)
        {
            command.Execute(parameter);
        }
        Announce(item.Label);

        if (CloseOnInvoke)
        {
            _focusedIndex = -1;
            Close();
            if (hadFocus)
            {
                Focus(keyboard ? NavigationMethod.Tab : NavigationMethod.Pointer);
                UpdateFocusRing();
            }
        }
    }

    private void WatchOutsidePresses(bool watch)
    {
        if (_pressRoot is not null)
        {
            _pressRoot.RemoveHandler(PointerPressedEvent, OnRootPointerPressed);
            _pressRoot = null;
        }
        if (watch && TopLevel.GetTopLevel(this) is { } root)
        {
            _pressRoot = root;
            root.AddHandler(PointerPressedEvent, OnRootPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        }
    }

    private void OnRootPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!IsOpen || !CloseOnOutsideClick || e.Source is not Visual source)
        {
            return;
        }
        if (ReferenceEquals(source, this)
            || this.IsVisualAncestorOf(source)
            || (source is ILogical logical && this.IsLogicalAncestorOf(logical)))
        {
            return;
        }
        Close();
    }
}
