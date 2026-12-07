using Avalonia.Input;

namespace TKCode.Arc;

public partial class FolderStack
{
    internal void OnTriggerPointerEntered(PointerType pointerType)
    {
        if (OpenOnHover && pointerType == PointerType.Mouse && !_suppressHoverUntilLeave && !IsOpen)
        {
            SetCurrentValue(IsOpenProperty, true);
        }
    }

    internal void OnTriggerActivated(bool byPointer)
    {
        if (IsOpen && _pinnedByClick)
        {
            SetCurrentValue(IsOpenProperty, false);
            if (byPointer)
            {
                _suppressHoverUntilLeave = true;
            }
            return;
        }
        if (IsOpen)
        {
            // Opened via hover; clicking pins it open so leaving the stage keeps the fan open.
            _pinnedByClick = true;
            return;
        }
        _pinnedByClick = true;
        SetCurrentValue(IsOpenProperty, true);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (e.Pointer.Type != PointerType.Mouse)
        {
            return;
        }
        _suppressHoverUntilLeave = false;
        if (OpenOnHover && !_pinnedByClick && SelectedItem is null && IsOpen)
        {
            SetCurrentValue(IsOpenProperty, false);
        }
    }

    internal void OnCardPointerEntered(int index)
    {
        if (!IsOpen || _previewIndex >= 0 || index < 0 || index >= _fannedItems.Count)
        {
            return;
        }
        if (!_fannedItems[index].IsEnabled)
        {
            return;
        }
        if (_activeIndex != index)
        {
            _activeIndex = index;
            UpdateMotionTargets(MotionTrigger.Hover);
        }
    }

    internal void OnCardPointerExited(int index)
    {
        if (_activeIndex == index)
        {
            _activeIndex = -1;
            UpdateMotionTargets(MotionTrigger.Hover);
        }
    }

    internal void OnCardFocused(int index)
    {
        if (!IsOpen || _previewIndex >= 0 || index < 0 || index >= _fannedItems.Count)
        {
            return;
        }
        if (!_fannedItems[index].IsEnabled)
        {
            return;
        }
        if (_activeIndex != index)
        {
            _activeIndex = index;
            UpdateMotionTargets(MotionTrigger.Hover);
        }
    }

    internal void OnCardBlurred(int index)
    {
        if (_activeIndex == index)
        {
            _activeIndex = -1;
            UpdateMotionTargets(MotionTrigger.Hover);
        }
    }

    internal void OnCardActivated(int index, bool byKeyboard)
    {
        if (!IsOpen || index < 0 || index >= _fannedItems.Count)
        {
            return;
        }
        var item = _fannedItems[index];
        if (!item.IsEnabled)
        {
            return;
        }

        RaiseEvent(new FolderStackItemInvokedEventArgs(ItemInvokedEvent, item, index));

        if (_previewIndex == index)
        {
            ClosePreview(restoreFocus: true, byKeyboard: byKeyboard);
        }
        else
        {
            _pinnedByClick = true;
            SetCurrentValue(SelectedItemProperty, item);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (_previewIndex >= 0)
            {
                e.Handled = true;
                ClosePreview(restoreFocus: true, byKeyboard: true);
                return;
            }
            if (IsOpen)
            {
                e.Handled = true;
                SetCurrentValue(IsOpenProperty, false);
                _trigger?.Focus(NavigationMethod.Tab);
                return;
            }
            return;
        }

        if (_previewIndex >= 0 || !IsOpen || _fannedItems.Count == 0)
        {
            return;
        }

        var focusedIndex = FindFocusedCardIndex();
        if (focusedIndex < 0)
        {
            return;
        }

        var step = e.Key switch
        {
            Key.Right or Key.Down => 1,
            Key.Left or Key.Up => -1,
            _ => 0
        };
        if (step == 0)
        {
            return;
        }

        e.Handled = true;
        var next = FindNextEnabledCard(focusedIndex, step);
        if (next >= 0 && next < _cardPool.Count)
        {
            _cardPool[next].Focus(NavigationMethod.Directional);
        }
    }

    private int FindFocusedCardIndex()
    {
        var count = Math.Min(_fannedItems.Count, _cardPool.Count);
        for (var i = 0; i < count; i++)
        {
            if (_cardPool[i].IsFocused)
            {
                return i;
            }
        }
        return -1;
    }

    private int FindNextEnabledCard(int fromIndex, int step)
    {
        var count = _fannedItems.Count;
        if (count == 0)
        {
            return -1;
        }
        for (var offset = 1; offset <= count; offset++)
        {
            var candidate = ((fromIndex + step * offset) % count + count) % count;
            if (_fannedItems[candidate].IsEnabled && candidate < _cardPool.Count && _cardPool[candidate].Focusable)
            {
                return candidate;
            }
        }
        return fromIndex;
    }
}
