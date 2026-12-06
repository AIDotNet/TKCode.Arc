using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using TKCode.Arc.DesignTokens;

namespace TKCode.Arc;

/// <summary>
/// Hosts draggable <see cref="GradientMeshHandle"/> buttons over <see cref="GradientMeshCanvas"/>, updating handle
/// screen positions directly via <see cref="TranslateTransform"/> so drift animation never triggers layout passes.
/// </summary>
internal sealed class GradientMeshHandlesLayer : Control
{
    private readonly List<GradientMeshHandle> _handles = new(8);
    private GradientMesh? _owner;

    public GradientMeshHandlesLayer()
    {
        ClipToBounds = false;
    }

    internal IReadOnlyList<GradientMeshHandle> Handles => _handles;

    internal void AttachOwner(GradientMesh? owner)
    {
        _owner = owner;
        for (var i = 0; i < _handles.Count; i++)
        {
            _handles[i].AttachOwner(owner);
        }
    }

    internal void SyncCount(int count)
    {
        while (_handles.Count < count)
        {
            var handle = new GradientMeshHandle(_handles.Count);
            handle.AttachOwner(_owner);
            _handles.Add(handle);
            LogicalChildren.Add(handle);
            VisualChildren.Add(handle);
        }
        while (_handles.Count > count)
        {
            var lastIndex = _handles.Count - 1;
            var handle = _handles[lastIndex];
            handle.AttachOwner(null);
            _handles.RemoveAt(lastIndex);
            VisualChildren.Remove(handle);
            LogicalChildren.Remove(handle);
        }
        for (var i = 0; i < _handles.Count; i++)
        {
            _handles[i].Index = i;
        }
        InvalidateMeasure();
    }

    internal void UpdateHandleState(
        int index,
        GradientMeshPoint point,
        string resolvedName,
        bool isSelected,
        double hitSize,
        double dotDiameter,
        double selectedDiameter,
        Color ringColor,
        Color shadowColor,
        Color accentColor,
        Color focusRingColor)
    {
        if ((uint)index >= (uint)_handles.Count)
        {
            return;
        }
        _handles[index].UpdateState(
            index,
            point,
            resolvedName,
            isSelected,
            hitSize,
            dotDiameter,
            selectedDiameter,
            ringColor,
            shadowColor,
            accentColor,
            focusRingColor);
    }

    internal void UpdateHandlePosition(int index, double normX, double normY, Color liveColor, Size canvasSize)
    {
        if ((uint)index >= (uint)_handles.Count)
        {
            return;
        }
        _handles[index].UpdatePosition(normX, normY, liveColor, canvasSize);
    }

    internal void FocusHandle(int index, NavigationMethod method)
    {
        if ((uint)index < (uint)_handles.Count)
        {
            _handles[index].Focus(method);
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        for (var i = 0; i < _handles.Count; i++)
        {
            var handle = _handles[i];
            handle.Measure(new Size(handle.HitSize, handle.HitSize));
        }
        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        for (var i = 0; i < _handles.Count; i++)
        {
            var handle = _handles[i];
            handle.Arrange(new Rect(0, 0, handle.HitSize, handle.HitSize));
        }
        _owner?.RefreshHandlePositions(finalSize);
        return finalSize;
    }
}

/// <summary>
/// An interactive 44x44px draggable point handle button on <see cref="GradientMesh"/> with pointer drag, scroll-wheel
/// spread resizing, fine/coarse keyboard nudging, Delete removal, Escape-to-Base, accent selection ring, and
/// keyboard-only focus ring.
/// </summary>
internal sealed class GradientMeshHandle : Control
{
    private const string HelpDescription =
        "Draggable point. Arrow keys move by 1%, Shift for 10%, Alt for 0.25%. Plus or minus changes spread. Delete removes. Escape selects base.";

    private static readonly Cursor s_grabCursor = new(StandardCursorType.Hand);
    private static readonly Cursor s_grabbingCursor = new(StandardCursorType.SizeAll);

    private readonly TranslateTransform _transform = new();
    private GradientMesh? _owner;
    private int _index;
    private bool _isSelected;
    private bool _isHovered;
    private bool _dragging;
    private bool _movedDuringDrag;
    private IPointer? _capturedPointer;
    private Rect _dragCanvasBounds;

    private double _hitSize = 44;
    private double _dotDiameter = 22;
    private double _selectedDiameter = 26;
    private double _lastTx = double.NaN;
    private double _lastTy = double.NaN;

    private Color _liveColor = Colors.White;
    private Color _ringColor = Colors.White;
    private Color _shadowColor = Color.FromArgb(84, 0, 0, 0);
    private Color _accentColor = Colors.DodgerBlue;
    private Color _focusRingColor = Colors.DodgerBlue;

    private IImmutableBrush? _fillBrush;
    private Color _fillBrushColor;
    private IImmutableBrush? _shadowBrush;
    private Color _shadowBrushColor;
    private ImmutablePen? _ringPen;
    private Color _ringPenColor;
    private ImmutablePen? _accentPen;
    private Color _accentPenColor;
    private ImmutablePen? _focusPen;
    private Color _focusPenColor;

    static GradientMeshHandle()
    {
        FocusableProperty.OverrideDefaultValue<GradientMeshHandle>(true);
        ClipToBoundsProperty.OverrideDefaultValue<GradientMeshHandle>(false);
        FocusAdornerProperty.OverrideDefaultValue<GradientMeshHandle>(null);
    }

    public GradientMeshHandle(int index)
    {
        _index = index;
        Width = _hitSize;
        Height = _hitSize;
        Cursor = s_grabCursor;
        RenderTransform = _transform;
        AutomationProperties.SetHelpText(this, HelpDescription);
    }

    internal int Index
    {
        get => _index;
        set => _index = value;
    }

    internal bool IsSelected => _isSelected;

    internal double HitSize => _hitSize;

    internal void AttachOwner(GradientMesh? owner) => _owner = owner;

    internal void UpdateState(
        int index,
        GradientMeshPoint point,
        string resolvedName,
        bool isSelected,
        double hitSize,
        double dotDiameter,
        double selectedDiameter,
        Color ringColor,
        Color shadowColor,
        Color accentColor,
        Color focusRingColor)
    {
        _index = index;
        var changed = _isSelected != isSelected ||
                      Math.Abs(_hitSize - hitSize) > 0.05 ||
                      Math.Abs(_dotDiameter - dotDiameter) > 0.05 ||
                      Math.Abs(_selectedDiameter - selectedDiameter) > 0.05 ||
                      _ringColor != ringColor ||
                      _shadowColor != shadowColor ||
                      _accentColor != accentColor ||
                      _focusRingColor != focusRingColor ||
                      _liveColor != point.Color;

        _isSelected = isSelected;
        _hitSize = hitSize;
        _dotDiameter = dotDiameter;
        _selectedDiameter = selectedDiameter;
        _ringColor = ringColor;
        _shadowColor = shadowColor;
        _accentColor = accentColor;
        _focusRingColor = focusRingColor;
        _liveColor = point.Color;

        if (Math.Abs(Width - hitSize) > 0.05)
        {
            Width = hitSize;
            Height = hitSize;
        }

        var xPct = (int)Math.Round(GradientMeshPoint.ClampCoordinate(point.X) * 100.0);
        var yPct = (int)Math.Round(GradientMeshPoint.ClampCoordinate(point.Y) * 100.0);
        var sPct = (int)Math.Round(GradientMeshPoint.ClampSpread(point.Spread) * 100.0);
        var accessibleName = string.Create(
            CultureInfo.InvariantCulture,
            $"Point {index + 1}, {resolvedName}, {xPct}% across, {yPct}% down, spread {sPct}%");
        if (!string.Equals(AutomationProperties.GetName(this), accessibleName, StringComparison.Ordinal))
        {
            AutomationProperties.SetName(this, accessibleName);
        }

        if (changed)
        {
            InvalidateVisual();
        }
    }

    internal void UpdatePosition(double normX, double normY, Color liveColor, Size canvasSize)
    {
        var half = _hitSize * 0.5;
        var inset = Math.Min(half, Math.Min(canvasSize.Width, canvasSize.Height) * 0.5);
        var cx = Math.Clamp(normX * canvasSize.Width, inset, Math.Max(inset, canvasSize.Width - inset));
        var cy = Math.Clamp(normY * canvasSize.Height, inset, Math.Max(inset, canvasSize.Height - inset));
        var tx = cx - half;
        var ty = cy - half;

        if (double.IsNaN(_lastTx) || Math.Abs(tx - _lastTx) > 0.05 || Math.Abs(ty - _lastTy) > 0.05)
        {
            _lastTx = tx;
            _lastTy = ty;
            _transform.X = tx;
            _transform.Y = ty;
        }

        if (_liveColor != liveColor)
        {
            _liveColor = liveColor;
            InvalidateVisual();
        }
    }

    internal void SelectFromAutomation()
    {
        _owner?.SelectPoint(_index);
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        if (e.Pointer.Type == PointerType.Touch)
        {
            return;
        }
        _isHovered = true;
        _owner?.SetHoveredPoint(_index);
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_isHovered)
        {
            _isHovered = false;
            _owner?.ClearHoveredPoint(_index);
            InvalidateVisual();
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_owner is null || _owner.Mode != GradientMeshMode.Editor)
        {
            return;
        }
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        e.Handled = true;
        _owner.SelectPoint(_index);
        Focus(NavigationMethod.Pointer);

        _dragging = true;
        _movedDuringDrag = false;
        _capturedPointer = e.Pointer;
        _dragCanvasBounds = _owner.GetCanvasBounds();
        e.Pointer.Capture(this);
        Cursor = s_grabbingCursor;
        _owner.BeginPointDrag(_index);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging || _owner is null)
        {
            return;
        }
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            FinishDrag();
            return;
        }
        var canvas = _owner.Canvas;
        if (canvas is null || _dragCanvasBounds.Width <= 0 || _dragCanvasBounds.Height <= 0)
        {
            return;
        }
        e.Handled = true;
        var pos = e.GetPosition(canvas);
        var nx = Math.Clamp(pos.X / _dragCanvasBounds.Width, 0.0, 1.0);
        var ny = Math.Clamp(pos.Y / _dragCanvasBounds.Height, 0.0, 1.0);
        _movedDuringDrag = true;
        _owner.DragPointTo(_index, nx, ny);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragging)
        {
            e.Handled = true;
            FinishDrag();
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_dragging)
        {
            FinishDrag();
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (_owner is null || _owner.Mode != GradientMeshMode.Editor || Math.Abs(e.Delta.Y) < 1e-6)
        {
            return;
        }
        var delta = e.Delta.Y > 0 ? 0.05 : -0.05;
        _owner.SelectPoint(_index);
        _owner.AdjustPointSpread(_index, delta);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_owner is null || _owner.Mode != GradientMeshMode.Editor)
        {
            return;
        }

        var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift)
            ? 0.10
            : e.KeyModifiers.HasFlag(KeyModifiers.Alt)
                ? 0.0025
                : 0.01;

        switch (e.Key)
        {
            case Key.Left:
                _owner.NudgePoint(_index, -step, 0.0);
                e.Handled = true;
                break;
            case Key.Right:
                _owner.NudgePoint(_index, step, 0.0);
                e.Handled = true;
                break;
            case Key.Up:
                _owner.NudgePoint(_index, 0.0, -step);
                e.Handled = true;
                break;
            case Key.Down:
                _owner.NudgePoint(_index, 0.0, step);
                e.Handled = true;
                break;
            case Key.OemPlus:
            case Key.Add:
            case Key.OemCloseBrackets:
                _owner.AdjustPointSpread(_index, 0.05);
                e.Handled = true;
                break;
            case Key.OemMinus:
            case Key.Subtract:
            case Key.OemOpenBrackets:
                _owner.AdjustPointSpread(_index, -0.05);
                e.Handled = true;
                break;
            case Key.Delete:
            case Key.Back:
                _owner.RemovePointFromKeyboard(_index);
                e.Handled = true;
                break;
            case Key.Escape:
                _owner.SelectBaseFromKeyboard();
                e.Handled = true;
                break;
            case Key.Enter:
            case Key.Space:
                _owner.SelectPoint(_index);
                e.Handled = true;
                break;
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        if (e.NavigationMethod != NavigationMethod.Pointer)
        {
            _owner?.SelectPoint(_index);
        }
        InvalidateVisual();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        InvalidateVisual();
    }

    private void FinishDrag()
    {
        if (!_dragging)
        {
            return;
        }
        _dragging = false;
        var moved = _movedDuringDrag;
        _movedDuringDrag = false;
        if (_capturedPointer is not null)
        {
            if (ReferenceEquals(_capturedPointer.Captured, this))
            {
                _capturedPointer.Capture(null);
            }
            _capturedPointer = null;
        }
        Cursor = s_grabCursor;
        _owner?.EndPointDrag(_index, moved);
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        // Fill full 44x44 area transparently so the entire accessible touch/mouse target hit-tests cleanly.
        context.FillRectangle(Brushes.Transparent, bounds);

        var center = new Point(bounds.Width * 0.5, bounds.Height * 0.5);
        var diameter = _dragging || _isSelected || _isHovered ? _selectedDiameter : _dotDiameter;
        var radius = diameter * 0.5;

        EnsureBrushes();

        // Soft ambient drop shadow beneath the handle dot.
        context.DrawEllipse(_shadowBrush, null, new Point(center.X, center.Y + 2.0), radius + 2.0, radius + 2.0);

        // Selection ring in AccentBrush (shown when selected).
        if (_isSelected && _accentPen is not null)
        {
            context.DrawEllipse(null, _accentPen, center, radius + 4.5, radius + 4.5);
        }

        // Keyboard focus ring (shown ONLY on keyboard focus, never pointer focus).
        if (Classes.Contains(":focus-visible") && _focusPen is not null)
        {
            var focusRadius = _isSelected ? radius + 8.0 : radius + 5.5;
            context.DrawEllipse(null, _focusPen, center, focusRadius, focusRadius);
        }

        // Live color disc with crisp white framing ring.
        context.DrawEllipse(_fillBrush, _ringPen, center, radius, radius);
    }

    private void EnsureBrushes()
    {
        if (_fillBrush is null || _fillBrushColor != _liveColor)
        {
            _fillBrushColor = _liveColor;
            _fillBrush = new ImmutableSolidColorBrush(_liveColor);
        }
        if (_shadowBrush is null || _shadowBrushColor != _shadowColor)
        {
            _shadowBrushColor = _shadowColor;
            _shadowBrush = new ImmutableSolidColorBrush(_shadowColor);
        }
        if (_ringPen is null || _ringPenColor != _ringColor)
        {
            _ringPenColor = _ringColor;
            _ringPen = new ImmutablePen(new ImmutableSolidColorBrush(_ringColor), 2.5);
        }
        if (_accentPen is null || _accentPenColor != _accentColor)
        {
            _accentPenColor = _accentColor;
            _accentPen = new ImmutablePen(new ImmutableSolidColorBrush(_accentColor), 2.25);
        }
        if (_focusPen is null || _focusPenColor != _focusRingColor)
        {
            _focusPenColor = _focusRingColor;
            _focusPen = new ImmutablePen(new ImmutableSolidColorBrush(_focusRingColor), 2.0);
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new GradientMeshHandleAutomationPeer(this);

    private sealed class GradientMeshHandleAutomationPeer : ControlAutomationPeer, IToggleProvider
    {
        private readonly GradientMeshHandle _handle;

        public GradientMeshHandleAutomationPeer(GradientMeshHandle owner) : base(owner)
        {
            _handle = owner;
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

        public ToggleState ToggleState => _handle.IsSelected ? ToggleState.On : ToggleState.Off;

        public void Toggle() => _handle.SelectFromAutomation();
    }
}

public partial class GradientMesh
{
    private void OnCanvasPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Mode != GradientMeshMode.Editor || _canvas is null)
        {
            return;
        }
        if (!e.GetCurrentPoint(_canvas).Properties.IsLeftButtonPressed)
        {
            return;
        }
        var bounds = _canvas.Bounds;
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        if (e.ClickCount >= 2)
        {
            var pos = e.GetPosition(_canvas);
            var nx = Math.Clamp(pos.X / bounds.Width, 0.0, 1.0);
            var ny = Math.Clamp(pos.Y / bounds.Height, 0.0, 1.0);
            var added = AddPoint(nx, ny);
            if (added is not null)
            {
                _handlesLayer?.FocusHandle(SelectedPointIndex, NavigationMethod.Pointer);
            }
            e.Handled = true;
            return;
        }

        SelectBase();
        e.Handled = true;
    }

    internal Rect GetCanvasBounds() => _canvas?.Bounds ?? default;

    internal void SelectPoint(int index)
    {
        if ((uint)index < (uint)_workingPoints.Count)
        {
            SetCurrentValue(SelectedPointIndexProperty, index);
        }
    }

    internal void SelectBase()
    {
        SetCurrentValue(SelectedPointIndexProperty, -1);
    }

    internal void SelectBaseFromKeyboard()
    {
        SetCurrentValue(SelectedPointIndexProperty, -1);
        Announce("Selected base color.");
        _inspector?.FocusTarget(NavigationMethod.Tab);
    }

    internal void SetHoveredPoint(int index)
    {
        _hoveredPointIndex = index;
        _canvas?.SetSelection(SelectedPointIndex, _hoveredPointIndex);
    }

    internal void ClearHoveredPoint(int index)
    {
        if (_hoveredPointIndex == index)
        {
            _hoveredPointIndex = -1;
            _canvas?.SetSelection(SelectedPointIndex, _hoveredPointIndex);
        }
    }

    internal void BeginPointDrag(int index)
    {
        PseudoClasses.Set(DraggingPseudoClass, true);
        _canvas?.SetPointHeld(index, true);
    }

    internal void DragPointTo(int index, double x, double y)
    {
        if ((uint)index >= (uint)_workingPoints.Count)
        {
            return;
        }
        var pt = _workingPoints[index];
        pt.X = Math.Clamp(x, 0.0, 1.0);
        pt.Y = Math.Clamp(y, 0.0, 1.0);
        SyncCanvasTargets(instant: false);
        UpdateHandlesAndAccessibility();
    }

    internal void EndPointDrag(int index, bool moved)
    {
        PseudoClasses.Set(DraggingPseudoClass, false);
        _canvas?.SetPointHeld(index, false);
        if (moved && (uint)index < (uint)_workingPoints.Count)
        {
            var pt = _workingPoints[index];
            MarkEdited();
            CommitWorkingPoints();
            RaiseChanged();
            var xPct = (int)Math.Round(pt.X * 100.0);
            var yPct = (int)Math.Round(pt.Y * 100.0);
            Announce(string.Create(CultureInfo.InvariantCulture, $"Moved point {index + 1} to {xPct}%, {yPct}%."));
        }
    }

    internal void NudgePoint(int index, double dx, double dy)
    {
        if ((uint)index >= (uint)_workingPoints.Count)
        {
            return;
        }
        var pt = _workingPoints[index];
        var nx = Math.Clamp(pt.X + dx, 0.0, 1.0);
        var ny = Math.Clamp(pt.Y + dy, 0.0, 1.0);
        if (Math.Abs(nx - pt.X) < 1e-6 && Math.Abs(ny - pt.Y) < 1e-6)
        {
            return;
        }
        pt.X = nx;
        pt.Y = ny;
        MarkEdited();
        CommitWorkingPoints();
        SyncCanvasTargets(instant: false);
        UpdateHandlesAndAccessibility();
        RaiseChanged();
        var xPct = (int)Math.Round(pt.X * 100.0);
        var yPct = (int)Math.Round(pt.Y * 100.0);
        Announce(string.Create(CultureInfo.InvariantCulture, $"Moved point {index + 1} to {xPct}%, {yPct}%."));
    }

    internal void AdjustPointSpread(int index, double delta)
    {
        if ((uint)index >= (uint)_workingPoints.Count)
        {
            return;
        }
        var pt = _workingPoints[index];
        var next = GradientMeshPoint.ClampSpread(pt.Spread + delta);
        if (Math.Abs(next - pt.Spread) < 1e-6)
        {
            return;
        }
        SetPointSpread(index, next);
    }

    internal void SetPointSpread(int index, double spread)
    {
        if ((uint)index >= (uint)_workingPoints.Count)
        {
            return;
        }
        var pt = _workingPoints[index];
        var clamped = GradientMeshPoint.ClampSpread(spread);
        if (Math.Abs(clamped - pt.Spread) < 1e-5)
        {
            return;
        }
        pt.Spread = clamped;
        MarkEdited();
        CommitWorkingPoints();
        SyncCanvasTargets(instant: false);
        UpdateHandlesAndAccessibility();
        SyncInspector();
        RaiseChanged();
        var pct = (int)Math.Round(clamped * 100.0);
        Announce(string.Create(CultureInfo.InvariantCulture, $"Point {index + 1} spread {pct}%."));
    }

    internal void RemovePointFromKeyboard(int index)
    {
        if (!RemovePoint(index))
        {
            Announce("At least two points are required.");
            return;
        }
        if (SelectedPointIndex >= 0)
        {
            _handlesLayer?.FocusHandle(SelectedPointIndex, NavigationMethod.Tab);
        }
    }

    internal void UpdateHandleVisual(int index, double normX, double normY, Color liveColor, Size canvasSize)
    {
        _handlesLayer?.UpdateHandlePosition(index, normX, normY, liveColor, canvasSize);
    }

    internal void RefreshHandlePositions(Size canvasSize)
    {
        if (_canvas is null || _handlesLayer is null || canvasSize.Width <= 0 || canvasSize.Height <= 0)
        {
            return;
        }
        for (var i = 0; i < _workingPoints.Count; i++)
        {
            if (_canvas.TryGetRenderedPoint(i, out var rx, out var ry, out _))
            {
                _handlesLayer.UpdateHandlePosition(i, rx, ry, _workingPoints[i].Color, canvasSize);
            }
            else
            {
                var pt = _workingPoints[i];
                _handlesLayer.UpdateHandlePosition(i, pt.X, pt.Y, pt.Color, canvasSize);
            }
        }
    }
}
