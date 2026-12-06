using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Input;
using Avalonia.Media;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

public partial class ChordDiagram
{
    private const double TapSlop = 10;
    private const double TooltipPointerOffset = 14;

    /// <summary>What a pointer point hit: an outer arc (<see cref="Group"/> &gt;= 0), a ribbon (<see cref="Ribbon"/> &gt;= 0), or nothing.</summary>
    internal readonly record struct ChordHitTarget(int Group, int Ribbon)
    {
        public bool IsNone => Group < 0 && Ribbon < 0;
    }

    private int _hoverGroup = -1;
    private int _hoverRibbon = -1;
    private int _legendHoverGroup = -1;
    private int _legendFocusGroup = -1;
    private int _keyGroup = -1;
    private int _keyRibbon = -1;
    private bool _focusVisible;
    private Point? _pointerAt;
    private Point _pressedAt;
    private ChordHitTarget _pressedTarget = new(-1, -1);
    private bool _hasPressed;
    private bool _handCursor;
    private string? _tipSignature;
    private readonly List<string> _tipLines = new();
    private Rect _tooltipRect;
    private ChartsBAutomationPeer? _peer;

    private string Title => string.IsNullOrEmpty(Label) ? "Chord diagram" : Label;

    /// <summary>Index of the locked <see cref="ActiveGroupId"/> in the current model, or -1.</summary>
    internal int EffectiveLockedGroupIndex
        => !_model.IsEmpty && ActiveGroupId is { Length: > 0 } id && _model.GroupById.TryGetValue(id, out var index) ? index : -1;

    /// <summary>Index of the keyboard-focused group, or -1.</summary>
    internal int KeyGroup => _keyGroup;

    /// <summary>Index of the keyboard-focused ribbon, or -1.</summary>
    internal int KeyRibbon => _keyRibbon;

    /// <summary>Index of the hovered ribbon, or -1.</summary>
    internal int HoveredRibbon => _hoverRibbon;

    /// <summary>Index of the group currently isolated visually (hover, legend, keyboard, or locked), or -1.</summary>
    internal int EffectiveHighlightedGroup
    {
        get
        {
            ResolveVisualIsolation(out var isolatedGroup, out _);
            return isolatedGroup;
        }
    }

    /// <summary>Whether the gliding in-ring tooltip is open.</summary>
    internal bool IsTooltipOpen => _tooltip.IsOpen;

    /// <summary>Current lines displayed in the tooltip.</summary>
    internal IReadOnlyList<string> TooltipLines => _tipLines;

    /// <summary>Most recently placed tooltip rectangle in control coordinates.</summary>
    internal Rect TooltipRect => _tooltipRect;

    /// <summary>Tab-separated flow matrix from each row group to each column group.</summary>
    internal string FlowTable => ChordLayoutModel.BuildFlowTable(_model, Format);

    internal void ResolveVisualIsolation(out int isolatedGroup, out int focusedRibbon)
    {
        var locked = EffectiveLockedGroupIndex;
        if (_hoverRibbon >= 0 && _hoverRibbon < _model.Ribbons.Count)
        {
            focusedRibbon = _hoverRibbon;
            isolatedGroup = locked >= 0 && _model.Ribbons[_hoverRibbon].Connects(locked) ? locked : -1;
            return;
        }
        if (_hoverGroup >= 0 && _hoverGroup < _model.Groups.Count)
        {
            isolatedGroup = _hoverGroup;
            focusedRibbon = -1;
            return;
        }
        if (_legendHoverGroup >= 0 && _legendHoverGroup < _model.Groups.Count)
        {
            isolatedGroup = _legendHoverGroup;
            focusedRibbon = -1;
            return;
        }
        if (_legendFocusGroup >= 0 && _legendFocusGroup < _model.Groups.Count)
        {
            isolatedGroup = _legendFocusGroup;
            focusedRibbon = -1;
            return;
        }
        if (_keyRibbon >= 0 && _keyRibbon < _model.Ribbons.Count)
        {
            isolatedGroup = _keyGroup >= 0 && _keyGroup < _model.Groups.Count ? _keyGroup : -1;
            focusedRibbon = _keyRibbon;
            return;
        }
        if (_keyGroup >= 0 && _keyGroup < _model.Groups.Count)
        {
            isolatedGroup = _keyGroup;
            focusedRibbon = -1;
            return;
        }
        if (locked >= 0)
        {
            isolatedGroup = locked;
            focusedRibbon = -1;
            return;
        }
        isolatedGroup = -1;
        focusedRibbon = -1;
    }

    // ---- isolation state changes ------------------------------------------------------------------------------

    private void SetActiveGroup(string? groupId, ChordActiveGroupChangeSource source)
    {
        if (string.Equals(ActiveGroupId, groupId, StringComparison.Ordinal))
        {
            return;
        }
        _changeSource = source;
        SetCurrentValue(ActiveGroupIdProperty, groupId);
        _changeSource = ChordActiveGroupChangeSource.Code;
    }

    private void OnActiveGroupIdChanged(string? previousId, string? newId)
    {
        ChordGroup? resolved = null;
        if (!string.IsNullOrEmpty(newId) && _model.GroupById.TryGetValue(newId, out var idx))
        {
            resolved = _model.Groups[idx].Source;
        }
        SyncDim();
        _legendPanel.RefreshAll();
        SyncTooltip();
        UpdateAccessibility();
        InvalidateVisual();
        ActiveGroupChanged?.Invoke(this, new ChordActiveGroupChangedEventArgs(newId, previousId, resolved, _changeSource));
    }

    internal void ToggleFromLegend(int groupIndex)
    {
        if (groupIndex < 0 || groupIndex >= _model.Groups.Count)
        {
            return;
        }
        var id = _model.Groups[groupIndex].Id;
        var next = string.Equals(ActiveGroupId, id, StringComparison.Ordinal) ? null : id;
        SetActiveGroup(next, ChordActiveGroupChangeSource.Legend);
    }

    internal void SetLegendHover(int groupIndex, bool entered)
    {
        var next = entered ? groupIndex : (_legendHoverGroup == groupIndex ? -1 : _legendHoverGroup);
        if (_legendHoverGroup == next)
        {
            return;
        }
        _legendHoverGroup = next;
        SyncDim();
        _legendPanel.RefreshAll();
        InvalidateVisual();
    }

    internal void SetLegendFocus(int groupIndex, bool focused)
    {
        var next = focused ? groupIndex : (_legendFocusGroup == groupIndex ? -1 : _legendFocusGroup);
        if (_legendFocusGroup == next)
        {
            return;
        }
        _legendFocusGroup = next;
        SyncDim();
        _legendPanel.RefreshAll();
        InvalidateVisual();
    }

    internal void ClearIsolationFromKeyboard()
    {
        _keyRibbon = -1;
        _keyGroup = -1;
        SetActiveGroup(null, ChordActiveGroupChangeSource.Keyboard);
        SyncDim();
        _legendPanel.RefreshAll();
        SyncTooltip();
        UpdateAccessibility();
        InvalidateVisual();
    }

    private void SyncDim()
    {
        ResolveVisualIsolation(out var isolatedGroup, out var focusedRibbon);
        var target = isolatedGroup >= 0 || focusedRibbon >= 0 ? 1.0 : 0.0;
        if (ArcMotion.IsFull(this) && IsLoaded)
        {
            if (Math.Abs(_dim.Target - target) > 1e-9)
            {
                _ = _dim.AnimateTo(target, MotionSpec.Tween(ArcMotionPresets.Fast, ArcEasings.Standard));
            }
        }
        else
        {
            _dim.Jump(target);
        }
    }

    // ---- hit testing and geometry queries ---------------------------------------------------------------------

    /// <summary>A point on the midpoint of a group's outer arc in control coordinates (for tooltips and tests).</summary>
    internal Point ArcMidpoint(int groupIndex)
    {
        var (start, end, _) = ArcValuesOf(groupIndex);
        return ChordLayoutModel.Polar(_ringCenter, (_innerRadius + _outerRadius) * 0.5, (start + end) * 0.5);
    }

    /// <summary>The visual midpoint of a ribbon along its center Bezier in control coordinates (for tooltips and tests).</summary>
    internal Point RibbonCenterPoint(int ribbonIndex)
    {
        var (sa0, sa1, ta0, ta1, _) = RibbonValuesOf(ribbonIndex);
        return ChordLayoutModel.RibbonMidpoint(_ringCenter, _ribbonRadius, sa0, sa1, ta0, ta1);
    }

    /// <summary>Picks the outer arc or chord ribbon under <paramref name="point"/>.</summary>
    internal ChordHitTarget Pick(Point point)
    {
        if (_model.IsEmpty || _outerRadius <= 0)
        {
            return new ChordHitTarget(-1, -1);
        }
        var dx = point.X - _ringCenter.X;
        var dy = point.Y - _ringCenter.Y;
        var distance = Math.Sqrt(dx * dx + dy * dy);
        if (distance > _outerRadius + 4)
        {
            return new ChordHitTarget(-1, -1);
        }

        var angle = Math.Atan2(dx, -dy);
        if (angle < 0)
        {
            angle += ChordLayoutModel.Tau;
        }

        var values = _springs.Values;
        var liveGroups = Math.Min(_arcItems.Count, _model.Groups.Count);
        if (distance >= _innerRadius - 2 && distance <= _outerRadius + 4)
        {
            for (var i = 0; i < liveGroups; i++)
            {
                var at = i * ChordLayoutModel.ArcSlots;
                if (at + 2 < values.Length && values[at + 2] > 0.5 && angle >= values[at] && angle <= values[at + 1])
                {
                    return new ChordHitTarget(i, -1);
                }
            }
        }

        if (distance <= _ribbonRadius + 2)
        {
            var arcBase = _arcItems.Count * ChordLayoutModel.ArcSlots;
            var liveRibbons = Math.Min(_ribbonItems.Count, _model.Ribbons.Count);
            var locked = EffectiveLockedGroupIndex;
            var bestRibbon = -1;
            var bestConnected = false;
            var bestTotal = double.PositiveInfinity;

            for (var i = 0; i < liveRibbons; i++)
            {
                var at = arcBase + i * ChordLayoutModel.RibbonSlots;
                if (at + 4 >= values.Length || values[at + 4] <= 0.5)
                {
                    continue;
                }
                if (!ChordLayoutModel.ContainsRibbonPoint(point, _ringCenter, _ribbonRadius, values[at], values[at + 1], values[at + 2], values[at + 3]))
                {
                    continue;
                }
                var ribbon = _model.Ribbons[i];
                var connected = locked >= 0 && ribbon.Connects(locked);
                if (bestRibbon < 0 || (connected && !bestConnected) || (connected == bestConnected && ribbon.Total < bestTotal))
                {
                    bestRibbon = i;
                    bestConnected = connected;
                    bestTotal = ribbon.Total;
                }
            }
            if (bestRibbon >= 0)
            {
                return new ChordHitTarget(-1, bestRibbon);
            }
        }

        return new ChordHitTarget(-1, -1);
    }

    private void SetHandCursor(bool hand)
    {
        if (_handCursor != hand)
        {
            _handCursor = hand;
            Cursor = hand ? ChartsBMath.HandCursor : Cursor.Default;
        }
    }

    // ---- pointer interaction ----------------------------------------------------------------------------------

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_model.IsEmpty || e.Pointer.Type != PointerType.Mouse)
        {
            return;
        }
        var point = e.GetPosition(this);
        var hit = Pick(point);
        _pointerAt = hit.IsNone ? null : point;
        SetHandCursor(!hit.IsNone);
        if (_hoverGroup != hit.Group || _hoverRibbon != hit.Ribbon)
        {
            _hoverGroup = hit.Group;
            _hoverRibbon = hit.Ribbon;
            SyncDim();
            _legendPanel.RefreshAll();
            SyncTooltip();
            UpdateAccessibility();
            InvalidateVisual();
        }
        else if (!hit.IsNone)
        {
            SyncTooltip();
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (e.Pointer.Type != PointerType.Mouse)
        {
            return;
        }
        SetHandCursor(false);
        _pointerAt = null;
        if (_hoverGroup >= 0 || _hoverRibbon >= 0)
        {
            _hoverGroup = -1;
            _hoverRibbon = -1;
            SyncDim();
            _legendPanel.RefreshAll();
            SyncTooltip();
            UpdateAccessibility();
            InvalidateVisual();
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_model.IsEmpty || e.Handled)
        {
            return;
        }
        if (e.Pointer.Type == PointerType.Mouse && !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        _pressedAt = e.GetPosition(this);
        _pressedTarget = Pick(_pressedAt);
        _hasPressed = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_hasPressed || _model.IsEmpty)
        {
            _hasPressed = false;
            return;
        }
        _hasPressed = false;
        if (e.Handled)
        {
            return;
        }
        var point = e.GetPosition(this);
        var delta = point - _pressedAt;
        if (Math.Abs(delta.X) > TapSlop || Math.Abs(delta.Y) > TapSlop)
        {
            return;
        }
        var hit = Pick(point);
        if (hit != _pressedTarget)
        {
            return;
        }

        if (hit.Group >= 0 && hit.Group < _model.Groups.Count)
        {
            e.Handled = true;
            var id = _model.Groups[hit.Group].Id;
            var next = string.Equals(ActiveGroupId, id, StringComparison.Ordinal) ? null : id;
            SetActiveGroup(next, ChordActiveGroupChangeSource.Arc);
        }
        else if (hit.Ribbon >= 0 && hit.Ribbon < _model.Ribbons.Count)
        {
            e.Handled = true;
            var ribbon = _model.Ribbons[hit.Ribbon];
            var dominantId = _model.Groups[ribbon.DominantGroup].Id;
            var otherId = _model.Groups[ribbon.Other(ribbon.DominantGroup)].Id;
            string? next;
            if (string.Equals(ActiveGroupId, dominantId, StringComparison.Ordinal))
            {
                next = otherId;
            }
            else if (string.Equals(ActiveGroupId, otherId, StringComparison.Ordinal))
            {
                next = null;
            }
            else
            {
                next = dominantId;
            }
            SetActiveGroup(next, ChordActiveGroupChangeSource.Ribbon);
        }
        else if (_ringRect.Contains(point) && ActiveGroupId is not null)
        {
            e.Handled = true;
            SetActiveGroup(null, ChordActiveGroupChangeSource.Arc);
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _hasPressed = false;
    }

    // ---- keyboard interaction ---------------------------------------------------------------------------------

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        // Legend rows are focusable descendants; only react when the ring itself receives focus.
        if (!ReferenceEquals(e.Source, this) || _model.IsEmpty)
        {
            return;
        }
        if (e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional)
        {
            _focusVisible = true;
            if (_keyGroup < 0)
            {
                var initial = EffectiveLockedGroupIndex >= 0 ? EffectiveLockedGroupIndex : FirstVisibleGroup();
                SetKeyTarget(initial, -1);
            }
            else
            {
                InvalidateVisual();
            }
        }
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        if (!ReferenceEquals(e.Source, this))
        {
            return;
        }
        _focusVisible = false;
        SetKeyTarget(-1, -1);
    }

    /// <summary>
    /// Left/Right move between groups and isolate the focused one; Down/Up walk the focused group's ribbons largest first;
    /// Enter/Space lock or release isolation; Escape steps back from a ribbon to its group, then clears isolation.
    /// </summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || _model.IsEmpty || !ReferenceEquals(e.Source, this))
        {
            return;
        }
        var count = _model.Groups.Count;
        if (count == 0)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Right:
            case Key.Left:
            {
                e.Handled = true;
                _focusVisible = true;
                var step = e.Key == Key.Right ? 1 : -1;
                var next = _keyGroup < 0
                    ? (e.Key == Key.Right ? FirstVisibleGroup() : count - 1)
                    : ((_keyGroup + step) % count + count) % count;
                SetKeyTarget(next, -1);
                break;
            }
            case Key.Home:
            case Key.End:
            {
                e.Handled = true;
                _focusVisible = true;
                SetKeyTarget(e.Key == Key.Home ? 0 : count - 1, -1);
                break;
            }
            case Key.Down:
            case Key.Up:
            {
                e.Handled = true;
                _focusVisible = true;
                var groupIndex = _keyGroup >= 0 ? _keyGroup : (EffectiveLockedGroupIndex >= 0 ? EffectiveLockedGroupIndex : FirstVisibleGroup());
                if (groupIndex < 0 || groupIndex >= count)
                {
                    break;
                }
                var ribbons = _model.Groups[groupIndex].RibbonIndices;
                if (ribbons.Length == 0)
                {
                    SetKeyTarget(groupIndex, -1);
                    break;
                }
                int nextRibbon;
                if (_keyRibbon < 0)
                {
                    nextRibbon = e.Key == Key.Down ? ribbons[0] : ribbons[^1];
                }
                else
                {
                    var pos = Array.IndexOf(ribbons, _keyRibbon);
                    if (pos < 0)
                    {
                        nextRibbon = ribbons[0];
                    }
                    else
                    {
                        var delta = e.Key == Key.Down ? 1 : ribbons.Length - 1;
                        nextRibbon = ribbons[(pos + delta) % ribbons.Length];
                    }
                }
                SetKeyTarget(groupIndex, nextRibbon);
                break;
            }
            case Key.Enter:
            case Key.Space:
            {
                e.Handled = true;
                _focusVisible = true;
                var groupIndex = _keyGroup >= 0 ? _keyGroup : FirstVisibleGroup();
                if (groupIndex >= 0 && groupIndex < count)
                {
                    var id = _model.Groups[groupIndex].Id;
                    var next = string.Equals(ActiveGroupId, id, StringComparison.Ordinal) ? null : id;
                    SetActiveGroup(next, ChordActiveGroupChangeSource.Keyboard);
                }
                break;
            }
            case Key.Escape:
            {
                if (_keyRibbon >= 0)
                {
                    e.Handled = true;
                    SetKeyTarget(_keyGroup, -1);
                }
                else if (ActiveGroupId is not null || _keyGroup >= 0 || _hoverGroup >= 0 || _hoverRibbon >= 0)
                {
                    e.Handled = true;
                    _hoverGroup = -1;
                    _hoverRibbon = -1;
                    _keyGroup = -1;
                    _keyRibbon = -1;
                    SetActiveGroup(null, ChordActiveGroupChangeSource.Keyboard);
                    SyncDim();
                    _legendPanel.RefreshAll();
                    SyncTooltip();
                    UpdateAccessibility();
                    InvalidateVisual();
                }
                break;
            }
        }
    }

    private int FirstVisibleGroup()
    {
        for (var i = 0; i < _model.Groups.Count; i++)
        {
            if (_model.Groups[i].Sent > 0 || _model.Groups[i].Received > 0)
            {
                return i;
            }
        }
        return _model.Groups.Count > 0 ? 0 : -1;
    }

    private void SetKeyTarget(int groupIndex, int ribbonIndex)
    {
        if (_keyGroup == groupIndex && _keyRibbon == ribbonIndex)
        {
            InvalidateVisual();
            return;
        }
        _keyGroup = groupIndex;
        _keyRibbon = ribbonIndex;
        SyncDim();
        _legendPanel.RefreshAll();
        SyncTooltip();
        UpdateAccessibility();
        InvalidateVisual();
    }

    // ---- gliding in-ring tooltip ------------------------------------------------------------------------------

    private void SyncTooltip()
    {
        if (_model.IsEmpty || _outerRadius <= 0 || Bounds.Width <= 0)
        {
            _tooltip.Hide();
            _tipLines.Clear();
            _tooltipRect = default;
            _overlay.InvalidateVisual();
            return;
        }

        int tipGroup = -1;
        int tipRibbon = -1;
        int perspective = -1;
        Point? pointer = null;

        if (_hoverRibbon >= 0 && _hoverRibbon < _model.Ribbons.Count)
        {
            tipRibbon = _hoverRibbon;
            perspective = EffectiveLockedGroupIndex;
            pointer = _pointerAt;
        }
        else if (_hoverGroup >= 0 && _hoverGroup < _model.Groups.Count)
        {
            tipGroup = _hoverGroup;
            pointer = _pointerAt;
        }
        else if (_keyRibbon >= 0 && _keyRibbon < _model.Ribbons.Count)
        {
            tipRibbon = _keyRibbon;
            perspective = _keyGroup;
        }
        else if (_keyGroup >= 0 && _keyGroup < _model.Groups.Count)
        {
            tipGroup = _keyGroup;
        }
        else
        {
            _tooltip.Hide();
            _tipLines.Clear();
            _tooltipRect = default;
            _overlay.InvalidateVisual();
            return;
        }

        if (tipRibbon >= 0)
        {
            BuildRibbonTooltip(tipRibbon, perspective);
        }
        else
        {
            BuildGroupTooltip(tipGroup);
        }

        var tipSize = _tooltip.Size;
        var anchor = ComputeTooltipAnchor(tipGroup, tipRibbon, pointer, tipSize);
        var placed = ClampTooltipInsideRing(anchor, tipSize);
        _tooltipRect = new Rect(placed, tipSize);
        _tooltip.Show(placed);
        _overlay.InvalidateVisual();
    }

    private void BuildGroupTooltip(int groupIndex)
    {
        var group = _model.Groups[groupIndex];
        var sentText = Format(group.Sent);
        var recvText = Format(group.Received);
        var shareText = $"{ChartsBMath.Percent(group.SentShare, 1)} of all flows";
        var categoryLabel = group.CategoryIndex >= 0 && group.CategoryIndex < _model.Categories.Count
            ? _model.Categories[group.CategoryIndex].Label
            : null;
        var signature = $"G|{groupIndex}|{group.Label}|{sentText}|{recvText}|{categoryLabel}";
        if (signature == _tipSignature)
        {
            return;
        }
        _tipSignature = signature;
        _tipLines.Clear();
        _tipLines.Add(group.Label);
        _tipLines.Add($"Sends: {sentText}");
        _tipLines.Add($"Receives: {recvText}");
        _tipLines.Add(shareText);

        var p = _palette;
        var xs = p.TypeXS;
        var sm = p.TypeSM;
        _tooltip.SetRows(
        [
            new ChartsBTipRow
            {
                Swatch = GroupColor(groupIndex),
                Shape = ChartsBSwatchShape.Round,
                MinHeight = sm * 1.35,
                Left = ChartsBText.Run(group.Label, p, sm, p.Foreground, FontWeight.Medium),
                Right = categoryLabel is null ? null : ChartsBText.Run(categoryLabel, p, xs, p.TextMuted)
            },
            new ChartsBTipRow
            {
                MarginTop = 3,
                MinHeight = xs * 1.45,
                Left = ChartsBText.Run("Sends", p, xs, p.TextMuted),
                Right = ChartsBText.Run(sentText, p, sm, p.Foreground, FontWeight.Medium)
            },
            new ChartsBTipRow
            {
                MinHeight = xs * 1.45,
                Left = ChartsBText.Run("Receives", p, xs, p.TextMuted),
                Right = ChartsBText.Run(recvText, p, sm, p.Foreground, FontWeight.Medium)
            },
            new ChartsBTipRow
            {
                MarginTop = 2,
                MinHeight = xs * 1.4,
                Left = ChartsBText.Run(shareText, p, xs, p.TextMuted)
            }
        ]);
    }

    private void BuildRibbonTooltip(int ribbonIndex, int perspectiveGroup)
    {
        var ribbon = _model.Ribbons[ribbonIndex];
        var first = perspectiveGroup == ribbon.GroupA || perspectiveGroup == ribbon.GroupB
            ? perspectiveGroup
            : ribbon.DominantGroup;
        var second = ribbon.Other(first);
        var g1 = _model.Groups[first];
        var g2 = _model.Groups[second];
        var val1 = ribbon.OutboundFrom(first);
        var val2 = ribbon.OutboundFrom(second);
        var text1 = Format(val1);
        var text2 = Format(val2);
        var combined = Format(ribbon.Total);
        var signature = $"R|{ribbonIndex}|{first}|{text1}|{text2}";
        if (signature == _tipSignature)
        {
            return;
        }
        _tipSignature = signature;
        _tipLines.Clear();
        _tipLines.Add($"{g1.Label} ↔ {g2.Label}");
        _tipLines.Add($"{g1.Label} → {g2.Label}: {text1}");
        _tipLines.Add($"{g2.Label} → {g1.Label}: {text2}");
        _tipLines.Add($"Combined {combined}");

        var p = _palette;
        var xs = p.TypeXS;
        var sm = p.TypeSM;
        _tooltip.SetRows(
        [
            new ChartsBTipRow
            {
                MinHeight = xs * 1.45,
                Left = ChartsBText.Run($"{g1.Label} ↔ {g2.Label}", p, xs, p.TextSecondary)
            },
            new ChartsBTipRow
            {
                MarginTop = 3,
                MinHeight = sm * 1.35,
                Swatch = GroupColor(first),
                Shape = ChartsBSwatchShape.Round,
                Left = ChartsBText.Run($"{g1.Label} → {g2.Label}", p, xs, p.Foreground),
                Right = ChartsBText.Run(text1, p, sm, p.Foreground, FontWeight.Medium)
            },
            new ChartsBTipRow
            {
                MinHeight = sm * 1.35,
                Swatch = GroupColor(second),
                Shape = ChartsBSwatchShape.Round,
                Left = ChartsBText.Run($"{g2.Label} → {g1.Label}", p, xs, p.Foreground),
                Right = ChartsBText.Run(text2, p, sm, p.Foreground, FontWeight.Medium)
            },
            new ChartsBTipRow
            {
                MarginTop = 2,
                MinHeight = xs * 1.4,
                Left = ChartsBText.Run($"Combined {combined}", p, xs, p.TextMuted)
            }
        ]);
    }

    private Point ComputeTooltipAnchor(int groupIndex, int ribbonIndex, Point? pointer, Size tipSize)
    {
        if (pointer is { } pt)
        {
            // Nudge toward the ring center so the cursor does not obscure the readout while gliding inside the ring.
            var dx = _ringCenter.X - pt.X;
            var dy = _ringCenter.Y - pt.Y;
            var len = Math.Sqrt(dx * dx + dy * dy);
            if (len > 1)
            {
                return new Point(pt.X + dx / len * (TooltipPointerOffset + tipSize.Width * 0.25),
                    pt.Y + dy / len * (TooltipPointerOffset + tipSize.Height * 0.25));
            }
            return _ringCenter;
        }
        if (ribbonIndex >= 0)
        {
            return RibbonCenterPoint(ribbonIndex);
        }
        if (groupIndex >= 0)
        {
            var (start, end, _) = ArcValuesOf(groupIndex);
            var mid = (start + end) * 0.5;
            return ChordLayoutModel.Polar(_ringCenter, _ribbonRadius * 0.34, mid);
        }
        return _ringCenter;
    }

    /// <summary>Keeps the tooltip box inside the ring interior (and inside the control bounds on tiny sizes).</summary>
    private Point ClampTooltipInsideRing(Point targetCenter, Size tipSize)
    {
        var halfW = tipSize.Width * 0.5;
        var halfH = tipSize.Height * 0.5;
        var maxDx = Math.Max(0, _outerRadius - halfW - 4);
        var maxDy = Math.Max(0, _outerRadius - halfH - 4);
        var dx = targetCenter.X - _ringCenter.X;
        var dy = targetCenter.Y - _ringCenter.Y;

        if (maxDx <= 0)
        {
            dx = 0;
        }
        if (maxDy <= 0)
        {
            dy = 0;
        }
        if (maxDx > 0 && maxDy > 0)
        {
            var nx = dx / maxDx;
            var ny = dy / maxDy;
            var norm = Math.Sqrt(nx * nx + ny * ny);
            if (norm > 1)
            {
                dx /= norm;
                dy /= norm;
            }
        }
        else
        {
            dx = ChartsBMath.Clamp(dx, -maxDx, maxDx);
            dy = ChartsBMath.Clamp(dy, -maxDy, maxDy);
        }

        var left = _ringCenter.X + dx - halfW;
        var top = _ringCenter.Y + dy - halfH;
        var clampedX = ChartsBMath.Clamp(left, 0, Math.Max(0, Bounds.Width - tipSize.Width));
        var clampedY = ChartsBMath.Clamp(top, 0, Math.Max(0, Bounds.Height - tipSize.Height));
        return new Point(clampedX, clampedY);
    }

    // ---- formatting and accessibility -------------------------------------------------------------------------

    internal string Format(double value)
    {
        if (ValueFormatter is { } formatter)
        {
            return formatter(value);
        }
        return ChartsBMath.Grouped(value).Replace("-", "−");
    }

    /// <summary>Spoken reading of a group: outbound total, inbound total, and share of all flows.</summary>
    internal string DescribeGroup(int groupIndex)
    {
        var group = _model.Groups[groupIndex];
        return $"{group.Label}: sends {Format(group.Sent)}, receives {Format(group.Received)}, {ChartsBMath.Percent(group.SentShare, 1)} of all flows";
    }

    /// <summary>Spoken reading of a chord ribbon announcing both directions of flow.</summary>
    internal string DescribeRibbon(int ribbonIndex, int perspectiveGroup = -1)
    {
        var ribbon = _model.Ribbons[ribbonIndex];
        var first = perspectiveGroup == ribbon.GroupA || perspectiveGroup == ribbon.GroupB
            ? perspectiveGroup
            : ribbon.DominantGroup;
        var second = ribbon.Other(first);
        var g1 = _model.Groups[first];
        var g2 = _model.Groups[second];
        return $"{g1.Label} to {g2.Label}: {Format(ribbon.OutboundFrom(first))}; {g2.Label} to {g1.Label}: {Format(ribbon.OutboundFrom(second))}";
    }

    /// <summary>Live reading for the currently hovered, focused, or isolated group or ribbon, or null at rest.</summary>
    internal string? Reading
    {
        get
        {
            if (_model.IsEmpty)
            {
                return null;
            }
            if (_hoverRibbon >= 0 && _hoverRibbon < _model.Ribbons.Count)
            {
                return DescribeRibbon(_hoverRibbon, EffectiveLockedGroupIndex);
            }
            if (_hoverGroup >= 0 && _hoverGroup < _model.Groups.Count)
            {
                return DescribeGroup(_hoverGroup);
            }
            if (_keyRibbon >= 0 && _keyRibbon < _model.Ribbons.Count)
            {
                return DescribeRibbon(_keyRibbon, _keyGroup);
            }
            if (_keyGroup >= 0 && _keyGroup < _model.Groups.Count)
            {
                return DescribeGroup(_keyGroup);
            }
            var locked = EffectiveLockedGroupIndex;
            return locked >= 0 ? DescribeGroup(locked) : null;
        }
    }

    /// <summary>Accessible summary listing every group's outbound and inbound flows and every non-zero flow pair, or the empty message.</summary>
    public string Summary
    {
        get
        {
            if (_model.IsEmpty)
            {
                return $"{Title}. {EmptyLabel}.";
            }
            var builder = new StringBuilder();
            builder.Append(Title).Append(". ")
                .Append(_model.Groups.Count).Append(" groups, ")
                .Append(_model.Ribbons.Count).Append(" ribbons, ")
                .Append(Format(_model.Total)).Append(" total. ");
            for (var i = 0; i < _model.Groups.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append("; ");
                }
                var g = _model.Groups[i];
                builder.Append(g.Label).Append(" sends ").Append(Format(g.Sent))
                    .Append(", receives ").Append(Format(g.Received));
            }
            builder.Append('.');
            return builder.ToString();
        }
    }

    private void UpdateAccessibility()
    {
        AutomationProperties.SetName(this, Reading ?? ((IChartsBAccessible)this).ChartName);
        _peer?.Announce();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => _peer = new ChartsBAutomationPeer(this, this);

    string IChartsBAccessible.ChartRoleDescription => "chord diagram";

    string IChartsBAccessible.ChartName => IsEmpty
        ? $"{Title}. {EmptyLabel}."
        : $"{Title}. Left and Right move between groups, Down and Up walk ribbons largest first, Enter or Space locks isolation, Escape steps back and clears.";

    string IChartsBAccessible.ChartHelp => Reading ?? $"{Summary}\n{FlowTable}";
}
