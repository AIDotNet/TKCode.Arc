using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Avalonia.VisualTree;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

internal enum ServerRackTargetKind
{
    Unit,
    PowerButton,
    LidCycleButton
}

/// <summary>
/// Lightweight focusable accessibility peer for each interactive element inside <see cref="ServerRackStage"/>:
/// unit faceplate, faceplate power button, and (when open) lid Power cycle button. Visuals are rendered by the stage.
/// </summary>
internal sealed class ServerRackFocusTarget : Control
{
    public ServerRackFocusTarget(ServerRackStage stage, string unitId, ServerRackTargetKind kind)
    {
        Stage = stage;
        UnitId = unitId;
        Kind = kind;
        Focusable = true;
        IsHitTestVisible = false;
        FocusAdorner = null;
        ClipToBounds = false;
    }

    public ServerRackStage Stage { get; }
    public string UnitId { get; }
    public ServerRackTargetKind Kind { get; }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        Stage.OnTargetFocusChanged(this, focused: true);
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        Stage.OnTargetFocusChanged(this, focused: false);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        Stage.OnTargetKeyDown(this, e);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ServerRackTargetAutomationPeer(this);

    private sealed class ServerRackTargetAutomationPeer : ControlAutomationPeer
    {
        private readonly ServerRackFocusTarget _target;

        public ServerRackTargetAutomationPeer(ServerRackFocusTarget owner) : base(owner)
        {
            _target = owner;
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

        protected override string GetNameCore() => AutomationProperties.GetName(_target) ?? _target.UnitId;
    }
}

/// <summary>
/// Custom-drawn interactive hardware stage of <see cref="ServerRack"/>. Owns the single simulation loop, responsive
/// rack geometry, pointer drag physics, keyboard navigation and zero-allocation per-frame drawing.
/// </summary>
internal sealed partial class ServerRackStage : Control
{
    private const double StagePadTop = 18.0;
    private const double StagePadSide = 12.0;
    private const double StagePadBottom = 22.0;
    private const double RackTopPad = 12.0;
    private const double PlinthMarginTop = 8.0;
    private const double PlinthHeight = 18.0;
    private const double LidOverhang = 48.0;
    private const double IdleFrameInterval = 1.0 / 24.0;

    private static readonly Geometry s_powerGlyph = ArcIcons.Parse("M12 2v10 M18.4 6.6a9 9 0 1 1-12.77.04"); // Lucide "power"
    private static readonly Geometry s_okGlyph = ArcIcons.CircleCheck;
    private static readonly Geometry s_warnGlyph = ArcIcons.TriangleAlert;
    private static readonly Geometry s_cycleGlyph = ArcIcons.RotateCw;

    private static readonly FontFeatureCollection s_tabularNums =
    [
        new FontFeature { Tag = "tnum", Value = 1 }
    ];

    private static readonly string[] s_metricLabels = ["CPU", "Memory", "Network"];
    private static readonly string[] s_cycleLabels = ["Power cycle", "Restarting", "Back online"];

    private readonly ServerRack _owner;
    private readonly LiveLoop _loop;
    private readonly List<ServerRackUnitState> _ordered = [];
    private readonly Dictionary<string, ServerRackUnitState> _states = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (ServerRackFocusTarget Unit, ServerRackFocusTarget Power, ServerRackFocusTarget Cycle)> _targets = new(StringComparer.Ordinal);
    private readonly Dictionary<TextCacheKey, TextLayout> _textCache = [];
    private readonly Dictionary<Color, ImmutableSolidColorBrush> _textBrushCache = [];
    private readonly Dictionary<(int W, int H), (StreamGeometry Holes, StreamGeometry Edges)> _ventGeoCache = [];
    private readonly Dictionary<(int W, int H), StreamGeometry> _driveVentGeoCache = [];

    // Cached layout geometry
    private double _containerWidth = 640.0;
    private double _uHeight = 40.0;
    private double _earWidth = 24.0;
    private double _lidDepth = 168.0;
    private double _colGap = 9.0;
    private double _frameWidth = 11.0;
    private double _screwSize = 11.0;
    private double _handleWidth = 5.0;
    private double _rackLeft;
    private double _rackWidth = 600.0;
    private double _wellLeft;
    private double _wellTop;
    private double _wellWidth = 578.0;
    private double _wellHeight;
    private double _stageHeight;

    // Cached static layout geometries (rebuilt only on resize)
    private bool _layoutGeometriesDirty = true;
    private StreamGeometry? _topVentDotsGeo;
    private StreamGeometry? _mountHolesGeo;
    private StreamGeometry? _mountHoleRimsGeo;
    private StreamGeometry? _lidVentDotsGeo;
    private double _lidVentDotsWidth = -1.0;

    // Dirty tracking for focus target arrangement (avoids arranging 24 controls when drawers are still)
    private bool _focusTargetsDirty = true;
    private double _lastArrangedCamY = double.NaN;

    // Simulation state
    private string? _openTarget;
    private double _simTime;
    private double _clock;
    private double _light = 0.5;
    private double _lightV;
    private double _pointerX = 0.5;
    private bool _pointerIn;
    private double _cam;
    private double _camV;
    private double _camTarget;
    private double _sway;
    private double _swayV;
    private double _bump;
    private double _bumpV;
    private bool _waveActive;
    private double _waveTime;
    private int _waveOrigin;
    private double _powerDraw = -1.0;
    private bool _entered;
    private bool _interacted;
    private bool _dragging;
    private bool _needsRestartLoop;
    private double _idleFrameAccum;

    // Cached static RenderTargetBitmap layers (chassis + per-unit faceplate base)
    private RenderTargetBitmap? _chassisLayer;
    private ChassisCacheKey _chassisCacheKey;
    private readonly Dictionary<string, CachedUnitFaceplate> _faceplateCache = new(StringComparer.Ordinal);
    private bool _rtbUnsupported;
    private int _paletteVersion;
    private int _fontVersion;

    // Focus tracking
    private ServerRackFocusTarget? _focusedTarget;
    private bool _focusedVisible;

    // Active drag tracking
    private DragSession? _drag;
    private double _suppressClickUntil;

    // Theme palette, immutable render cache & font
    private ServerRackPalette _palette;
    private ServerRackRenderCache? _cache;
    private FontFamily _fontFamily = FontFamily.Default;
    private double _typeXS = 12.0;
    private double _typeSM = 14.0;
    private double _typeBase = 16.0;

    private readonly record struct TextCacheKey(
        string Text,
        double FontSize,
        FontWeight Weight,
        Color Color,
        bool Tabular,
        double MaxWidth);

    private readonly record struct ChassisCacheKey(
        int PixelW,
        int PixelH,
        int ScalingKey,
        int PaletteVersion,
        int RackLeftHalf,
        int RackWidthHalf,
        int WellHeightHalf);

    private readonly record struct FaceplateCacheKey(
        int PixelW,
        int PixelH,
        int ScalingKey,
        int PaletteVersion,
        int FontVersion,
        int ReadoutWidthHalf,
        string Name,
        string? Role,
        ServerRackUnitKind Kind,
        int Size,
        bool Compact480,
        bool Compact380,
        int ScrewBaseKey);

    private sealed class CachedUnitFaceplate
    {
        public FaceplateCacheKey Key;
        public required RenderTargetBitmap Bitmap;
    }

    private sealed class DragSession
    {
        public required string UnitId;
        public required IPointer Pointer;
        public double StartY;
        public double StartS;
        public double LastY;
        public double LastClock;
        public double Velocity;
        public bool Moved;
        public bool FromFace;
    }

    public ServerRackStage(ServerRack owner)
    {
        _owner = owner;
        ClipToBounds = true;
        _loop = new LiveLoop(this, OnFrame)
        {
            MinimumLevel = ArcMotionLevel.Reduced,
            TracksViewport = true
        };
        _loop.RunningChanged += _ => InvalidateVisual();
    }

    internal IReadOnlyList<ServerRackUnitState> UnitStates => _ordered;
    internal double CurrentPowerDraw => _powerDraw;
    internal double LidDepth => _lidDepth;
    internal double RackLeft => _rackLeft;
    internal double RackWidth => _rackWidth;
    internal double WellLeft => _wellLeft;
    internal double WellTop => _wellTop;
    internal double WellWidth => _wellWidth;
    internal double WellHeight => _wellHeight;

    public void UpdatePalette(ServerRackPalette palette, FontFamily fontFamily, double typeXS, double typeSM, double typeBase)
    {
        var paletteChanged = _cache is null || _palette != palette;
        var fontChanged = !Equals(_fontFamily, fontFamily) || Math.Abs(_typeXS - typeXS) > 0.01 || Math.Abs(_typeSM - typeSM) > 0.01 || Math.Abs(_typeBase - typeBase) > 0.01;
        _palette = palette;
        _fontFamily = fontFamily;
        _typeXS = typeXS;
        _typeSM = typeSM;
        _typeBase = typeBase;
        if (paletteChanged)
        {
            _cache = ServerRackRenderCache.Build(palette);
            _paletteVersion++;
            DisposeBitmapCaches();
        }
        if (fontChanged)
        {
            ClearTextCache();
            _fontVersion++;
            DisposeFaceplateCaches();
        }
        InvalidateVisual();
    }

    public void SetContainerWidth(double width)
    {
        if (double.IsNaN(width) || width <= 0)
        {
            return;
        }
        if (Math.Abs(_containerWidth - width) > 0.5)
        {
            _containerWidth = width;
            RecomputeMetrics();
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public void SyncUnits(IReadOnlyList<ServerRackUnit> units)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        _ordered.Clear();

        for (var i = 0; i < units.Count; i++)
        {
            var unit = units[i];
            var id = unit.EffectiveId;
            seen.Add(id);

            if (_states.TryGetValue(id, out var existing))
            {
                existing.UpdateFromModel(unit, i);
                _ordered.Add(existing);
            }
            else
            {
                var created = new ServerRackUnitState(unit, i, _openTarget);
                _states[id] = created;
                _ordered.Add(created);
            }
        }

        if (_states.Count != seen.Count)
        {
            var stale = new List<string>();
            foreach (var key in _states.Keys)
            {
                if (!seen.Contains(key))
                {
                    stale.Add(key);
                }
            }
            foreach (var key in stale)
            {
                _states.Remove(key);
                if (_faceplateCache.Remove(key, out var cachedFace))
                {
                    cachedFace.Bitmap.Dispose();
                }
            }
        }

        RebuildFocusTargets();
        RecomputeMetrics();
        RefreshPowerDrawSnapshot();
        InvalidateMeasure();
        InvalidateVisual();
        EnsureLoop();
    }

    public void SyncUnitStatus(string unitId, ServerRackUnitStatus newStatus, bool fromExternalModel)
    {
        if (!_states.TryGetValue(unitId, out var state))
        {
            return;
        }
        if (state.Status == newStatus)
        {
            return;
        }

        var oldStatus = state.Status;
        state.Status = newStatus;
        if (newStatus != ServerRackUnitStatus.Restarting)
        {
            state.IsRestarting = false;
            state.RestartElapsed = 0;
        }
        if (newStatus == ServerRackUnitStatus.Error && oldStatus != ServerRackUnitStatus.Error)
        {
            state.Jolt = 1.0;
        }
        if (newStatus == ServerRackUnitStatus.Healthy && oldStatus == ServerRackUnitStatus.Error)
        {
            state.UpStart = _clock;
        }

        UpdateTargetAccessibility(state);
        UpdateRestartLoopRequirement();
        EnsureLoop();
        InvalidateVisual();
    }

    public void SetOpenTarget(string? unitId, bool markInteracted)
    {
        if (markInteracted)
        {
            _interacted = true;
        }
        _openTarget = unitId;
        var reduced = !ArcMotion.IsFull(this);

        for (var i = 0; i < _ordered.Count; i++)
        {
            var st = _ordered[i];
            var target = string.Equals(st.Id, unitId, StringComparison.Ordinal) ? 1.0 : 0.0;
            if (Math.Abs(st.Target - target) > 0.001)
            {
                st.Target = target;
                if (reduced)
                {
                    st.S = target;
                    st.V = 0;
                    st.Fade = ArcMotion.GetEffectiveLevel(this) == ArcMotionLevel.Off ? 1.0 : 0.0;
                    st.Chart = target > 0.5 ? 1.0 : 0.0;
                    st.ChartV = 0;
                    Array.Fill(st.Dots, target > 0.5 ? 1.0 : 0.0);
                    Array.Fill(st.DotsV, 0.0);
                    st.Screw = target > 0.04 ? -150.0 : 0.0;
                    st.ScrewV = 0;
                }
            }
            UpdateTargetAccessibility(st);
        }

        if (ArcMotion.GetEffectiveLevel(this) == ArcMotionLevel.Off)
        {
            UpdateCameraTarget();
            _cam = _camTarget;
            _camV = 0;
        }

        _focusTargetsDirty = true;
        InvalidateArrange();
        InvalidateVisual();
        EnsureLoop();
    }

    public bool StartPowerCycle(string unitId)
    {
        if (!_states.TryGetValue(unitId, out var state))
        {
            return false;
        }
        if (state.Status == ServerRackUnitStatus.Restarting || state.IsRestarting)
        {
            return false;
        }

        var oldStatus = state.Status;
        state.IsRestarting = true;
        state.RestartElapsed = 0.0;
        state.RestartWasError = oldStatus == ServerRackUnitStatus.Error;
        state.Status = ServerRackUnitStatus.Restarting;
        state.Ring = 1.0;
        state.Jolt = 0.0;
        state.BackOnlineRemaining = 0.0;
        if (ArcMotion.IsFull(this))
        {
            state.PressV += 4.0;
        }

        UpdateTargetAccessibility(state);
        _owner.OnStageRestartStarted(state.Unit, oldStatus);
        UpdateRestartLoopRequirement();
        EnsureLoop();
        InvalidateVisual();
        return true;
    }

    internal void StepSimulationForTest(double dt)
    {
        StepSimulation(dt);
        InvalidateVisual();
    }

    private void UpdateRestartLoopRequirement()
    {
        var any = false;
        for (var i = 0; i < _ordered.Count; i++)
        {
            if (_ordered[i].IsRestarting || _ordered[i].BackOnlineRemaining > 0)
            {
                any = true;
                break;
            }
        }
        _needsRestartLoop = any;
        _loop.MinimumLevel = _needsRestartLoop ? ArcMotionLevel.Off : ArcMotionLevel.Reduced;
    }

    internal void EnsureLoop()
    {
        if (!this.IsAttachedToVisualTree())
        {
            return;
        }
        var level = ArcMotion.GetEffectiveLevel(this);
        if (level == ArcMotionLevel.Off && !_needsRestartLoop)
        {
            _loop.Stop();
            return;
        }
        if (_owner.IsPaused && !HasInteractiveMotion() && (_entered || !_owner.AutoOpenFault))
        {
            _loop.Stop();
            return;
        }
        _loop.Start();
    }

    private void RebuildFocusTargets()
    {
        foreach (var entry in _targets.Values)
        {
            VisualChildren.Remove(entry.Unit);
            VisualChildren.Remove(entry.Power);
            VisualChildren.Remove(entry.Cycle);
            LogicalChildren.Remove(entry.Unit);
            LogicalChildren.Remove(entry.Power);
            LogicalChildren.Remove(entry.Cycle);
        }
        _targets.Clear();

        for (var i = 0; i < _ordered.Count; i++)
        {
            var st = _ordered[i];
            var unitTarget = new ServerRackFocusTarget(this, st.Id, ServerRackTargetKind.Unit);
            var powerTarget = new ServerRackFocusTarget(this, st.Id, ServerRackTargetKind.PowerButton);
            var cycleTarget = new ServerRackFocusTarget(this, st.Id, ServerRackTargetKind.LidCycleButton);

            _targets[st.Id] = (unitTarget, powerTarget, cycleTarget);
            LogicalChildren.Add(unitTarget);
            LogicalChildren.Add(powerTarget);
            LogicalChildren.Add(cycleTarget);
            VisualChildren.Add(unitTarget);
            VisualChildren.Add(powerTarget);
            VisualChildren.Add(cycleTarget);
            UpdateTargetAccessibility(st);
        }
        _focusTargetsDirty = true;
    }

    private void UpdateTargetAccessibility(ServerRackUnitState st)
    {
        if (!_targets.TryGetValue(st.Id, out var pair))
        {
            return;
        }
        var statusWord = st.Status switch
        {
            ServerRackUnitStatus.Error => "fault",
            ServerRackUnitStatus.Restarting => "restarting",
            _ => "healthy"
        };
        var rolePart = string.IsNullOrWhiteSpace(st.Unit.Role) ? string.Empty : $", {st.Unit.Role}";
        AutomationProperties.SetName(pair.Unit, $"{st.Unit.Name}{rolePart}, {statusWord}");
        AutomationProperties.SetName(pair.Power, $"Power cycle {st.Unit.Name}");

        var isOpen = string.Equals(_openTarget, st.Id, StringComparison.Ordinal);
        pair.Cycle.IsVisible = isOpen;
        pair.Cycle.Focusable = isOpen;
        pair.Cycle.IsTabStop = isOpen;
        AutomationProperties.SetName(
            pair.Cycle,
            st.Status == ServerRackUnitStatus.Restarting
                ? $"Restarting {st.Unit.Name}"
                : $"Power cycle {st.Unit.Name}");
    }

    private void RecomputeMetrics()
    {
        var cw = Math.Max(240.0, _containerWidth);
        var cqi = cw / 100.0;

        _uHeight = ServerRackMath.Clamp(4.4 * cqi + 12.0, 30.0, 42.0);
        _earWidth = ServerRackMath.Clamp(2.2 * cqi + 10.0, 17.0, 26.0);
        _lidDepth = ServerRackMath.Clamp(6.0 * cqi + 130.0, 152.0, 172.0);
        _colGap = ServerRackMath.Clamp(1.4 * cqi, 6.0, 12.0);
        _frameWidth = ServerRackMath.Clamp(1.2 * cqi + 4.0, 8.0, 12.0);
        _screwSize = ServerRackMath.Clamp(1.1 * cqi + 5.0, 9.0, 12.0);
        _handleWidth = ServerRackMath.Clamp(0.5 * cqi + 2.0, 4.0, 6.0);

        var y = 0.0;
        for (var i = 0; i < _ordered.Count; i++)
        {
            var st = _ordered[i];
            st.Top = y;
            st.Height = st.Size == 2 ? _uHeight * 2.0 : _uHeight;
            st.SparkDirty = true;
            y += st.Height;
        }
        _wellHeight = y;
        _stageHeight = StagePadTop + RackTopPad + _wellHeight + PlinthMarginTop + PlinthHeight + StagePadBottom;
        _layoutGeometriesDirty = true;
        _focusTargetsDirty = true;
        _ventGeoCache.Clear();
        _driveVentGeoCache.Clear();
    }

    private void UpdateRackHorizontalBounds(double availableWidth)
    {
        var inner = Math.Max(0, availableWidth - 2.0 * StagePadSide);
        var maxRack = _owner.RackMaxWidth > 0 ? _owner.RackMaxWidth : 640.0;
        var nextRackW = Math.Min(inner, maxRack);
        var nextRackL = (availableWidth - nextRackW) * 0.5;
        if (Math.Abs(nextRackW - _rackWidth) > 0.25 || Math.Abs(nextRackL - _rackLeft) > 0.25)
        {
            _layoutGeometriesDirty = true;
            _focusTargetsDirty = true;
        }
        _rackWidth = nextRackW;
        _rackLeft = nextRackL;
        _wellLeft = _rackLeft + _frameWidth;
        _wellTop = StagePadTop + RackTopPad;
        _wellWidth = Math.Max(0, _rackWidth - 2.0 * _frameWidth);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (!double.IsInfinity(availableSize.Width) && availableSize.Width > 0)
        {
            var estContainer = availableSize.Width;
            if (Math.Abs(_containerWidth - estContainer) > 0.5)
            {
                _containerWidth = estContainer;
                RecomputeMetrics();
            }
            UpdateRackHorizontalBounds(availableSize.Width);
        }
        else
        {
            UpdateRackHorizontalBounds(640.0 + 2.0 * StagePadSide);
        }

        foreach (var child in VisualChildren)
        {
            if (child is Layoutable layoutable)
            {
                layoutable.Measure(Size.Infinity);
            }
        }

        var desiredW = double.IsInfinity(availableSize.Width) ? _rackWidth + 2.0 * StagePadSide : availableSize.Width;
        return new Size(desiredW, _stageHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        UpdateRackHorizontalBounds(finalSize.Width);
        _focusTargetsDirty = true;
        ArrangeFocusTargetsIfNeeded();
        return finalSize;
    }

    private void ArrangeFocusTargetsIfNeeded()
    {
        var camY = _cam + _bump;
        var camMoved = _focusTargetsDirty || double.IsNaN(_lastArrangedCamY) || Math.Abs(camY - _lastArrangedCamY) > 0.5;

        for (var i = 0; i < _ordered.Count; i++)
        {
            var st = _ordered[i];
            var u = ServerRackMath.Clamp(st.S, 0.0, 1.4);
            var dy = st.S * _lidDepth + 2.2 * st.Hover * (1.0 - 0.6 * u) + 2.0 * st.Pop;

            if (!camMoved && !double.IsNaN(st.LastArrangedDy) && Math.Abs(dy - st.LastArrangedDy) <= 0.5)
            {
                continue;
            }
            st.LastArrangedDy = dy;

            if (!_targets.TryGetValue(st.Id, out var pair))
            {
                continue;
            }
            var faceRect = new Rect(_wellLeft, _wellTop + st.Top + camY + dy, _wellWidth, Math.Max(0, st.Height - 1.0));
            pair.Unit.Arrange(faceRect);

            var powerRect = GetPowerButtonRect(st, faceRect);
            pair.Power.Arrange(powerRect);

            if (pair.Cycle.IsVisible)
            {
                var cycleRect = GetLidCycleButtonRect(st, camY);
                pair.Cycle.Arrange(cycleRect);
            }
            else
            {
                pair.Cycle.Arrange(default);
            }
        }

        if (camMoved)
        {
            _lastArrangedCamY = camY;
            _focusTargetsDirty = false;
        }
    }

    private Rect GetUnitFaceRect(ServerRackUnitState st, double camY)
    {
        var u = ServerRackMath.Clamp(st.S, 0.0, 1.4);
        var dy = st.S * _lidDepth + 2.2 * st.Hover * (1.0 - 0.6 * u) + 2.0 * st.Pop;
        return new Rect(_wellLeft, _wellTop + st.Top + camY + dy, _wellWidth, Math.Max(0, st.Height - 1.0));
    }

    private Rect GetPowerButtonRect(ServerRackUnitState st, Rect faceRect)
    {
        var pw = st.Size == 2 ? 20.0 : 16.0;
        var cx = faceRect.X + _earWidth + _colGap + pw * 0.5;
        var cy = faceRect.Y + faceRect.Height * 0.5;
        return new Rect(cx - pw * 0.5, cy - pw * 0.5, pw, pw);
    }

    private Rect GetLidCycleButtonRect(ServerRackUnitState st, double camY)
    {
        var u = ServerRackMath.Clamp(st.S, 0.0, 1.4);
        var dy = st.S * _lidDepth + 2.2 * st.Hover * (1.0 - 0.6 * u) + 2.0 * st.Pop;
        var lidTop = _wellTop + st.Top + camY + dy - _lidDepth - LidOverhang;
        var lidH = _lidDepth + LidOverhang;
        var panelH = _lidDepth - 22.0;
        var panelX = _wellLeft + _earWidth + 5.0;
        var panelW = Math.Max(0, _wellWidth - 2.0 * _earWidth - 10.0);
        var panelY = lidTop + lidH - 6.0 - panelH;
        var compact = _containerWidth <= 480.0;
        var padX = compact ? 10.0 : 12.0;
        var padY = compact ? 8.0 : 10.0;
        var btnW = compact ? 96.0 : 108.0;
        const double btnH = 28.0;
        return new Rect(panelX + panelW - padX - btnW, panelY + padY, btnW, btnH);
    }

    private void UpdateCameraTarget()
    {
        ServerRackUnitState? openUnit = null;
        for (var i = 0; i < _ordered.Count; i++)
        {
            if (_ordered[i].Target >= 0.5)
            {
                openUnit = _ordered[i];
            }
        }
        if (!_dragging)
        {
            _camTarget = openUnit is not null
                ? -Math.Max(0.0, _wellTop + openUnit.Top + _lidDepth + 1.026 * openUnit.Height + 22.0 - (_stageHeight - 10.0))
                : 0.0;
        }
    }

    private bool HasInteractiveMotion()
    {
        if (_dragging || _pointerIn || _waveActive || _needsRestartLoop ||
            Math.Abs(_cam - _camTarget) > 0.05 || Math.Abs(_camV) > 0.05 ||
            Math.Abs(_sway) > 1e-4 || Math.Abs(_bump) > 1e-3)
        {
            return true;
        }
        for (var i = 0; i < _ordered.Count; i++)
        {
            var st = _ordered[i];
            if (st.IsDragging || st.IsRestarting || st.GlintElapsed >= 0 || st.BloomElapsed >= 0 ||
                Math.Abs(st.V) > 1e-3 || Math.Abs(st.S - st.Target) > 1e-3 ||
                st.Hover > 1e-3 || Math.Abs(st.HoverV) > 1e-3 ||
                st.Press > 1e-3 || Math.Abs(st.PressV) > 1e-3 ||
                Math.Abs(st.Pop) > 1e-3 || Math.Abs(st.PopV) > 1e-3 ||
                Math.Abs(st.PowerScale - 1.0) > 1e-3 || Math.Abs(st.PowerScaleV) > 1e-3 ||
                Math.Abs(st.CycleScale - 1.0) > 1e-3 || Math.Abs(st.CycleScaleV) > 1e-3 ||
                Math.Abs(st.ScrewV) > 0.05 || Math.Abs(st.ChartV) > 1e-3 ||
                st.Click > 0.01 || st.Ring > 1e-3 || st.Jolt > 1e-3 || st.Fade < 0.995)
            {
                return true;
            }
        }
        return false;
    }

    private bool OnFrame(double dt)
    {
        dt = Math.Min(0.05, Math.Max(0.0, dt));

        var interactive = HasInteractiveMotion();
        if (_owner.IsPaused && !interactive && (_entered || !_owner.AutoOpenFault))
        {
            _idleFrameAccum = 0.0;
            return false;
        }

        // Pace passive idle telemetry to ~24fps on all platforms while keeping interactions and drawer physics at full 60fps.
        if (!interactive)
        {
            _idleFrameAccum += dt;
            if (_idleFrameAccum < IdleFrameInterval * 0.9)
            {
                return ArcMotion.GetEffectiveLevel(this) != ArcMotionLevel.Off || _needsRestartLoop;
            }
            dt = Math.Min(0.05, _idleFrameAccum);
            _idleFrameAccum = 0.0;
        }
        else
        {
            _idleFrameAccum = 0.0;
        }

        StepSimulation(dt);
        ArrangeFocusTargetsIfNeeded();
        InvalidateVisual();
        return ArcMotion.GetEffectiveLevel(this) != ArcMotionLevel.Off || _needsRestartLoop;
    }

    private void StepSimulation(double dt)
    {
        var reduced = !ArcMotion.IsFull(this);
        var simDt = _owner.IsPaused ? 0.0 : dt * Math.Max(0.0, _owner.Speed);
        _simTime += simDt;
        _clock += dt;

        var restartSec = Math.Max(0.8, _owner.RestartDuration.TotalSeconds);

        var lightTarget = reduced
            ? 0.5
            : _pointerIn
                ? _pointerX
                : 0.5 + 0.3 * Math.Sin(0.42 * _clock) + 0.07 * Math.Sin(1.13 * _clock + 1.7);
        if (reduced)
        {
            _light = 0.5;
            _lightV = 0;
        }
        else
        {
            ServerRackMath.StepSpring(ref _light, ref _lightV, lightTarget, 5.5, 1.0, dt);
        }

        UpdateCameraTarget();
        if (reduced)
        {
            _cam = _camTarget;
            _camV = 0;
        }
        else
        {
            ServerRackMath.StepSpring(ref _cam, ref _camV, _camTarget, 8.0, 1.0, dt);
        }

        ServerRackMath.StepSpring(ref _sway, ref _swayV, 0.0, 21.0, 0.14, dt);
        ServerRackMath.StepSpring(ref _bump, ref _bumpV, 0.0, 34.0, 0.30, dt);
        if (Math.Abs(_sway) < 1e-4 && Math.Abs(_swayV) < 1e-3)
        {
            _sway = _swayV = 0.0;
        }
        if (Math.Abs(_bump) < 1e-3 && Math.Abs(_bumpV) < 1e-2)
        {
            _bump = _bumpV = 0.0;
        }

        if (_waveActive)
        {
            _waveTime += dt;
            if (_waveTime > 2.0)
            {
                _waveActive = false;
            }
        }

        var clickDecay = Math.Exp(-dt / 0.14);
        var ringDecay = Math.Exp(-dt / 0.25);
        var powerUpBlend = 1.0 - Math.Exp(-dt / 0.14);
        var powerDownBlend = 1.0 - Math.Exp(-dt / 0.07);
        var labelBlend = 1.0 - Math.Exp(-dt / 0.08);
        var fadeBlend = 1.0 - Math.Exp(-dt / 0.06);

        var totalDraw = 0.0;
        for (var i = 0; i < _ordered.Count; i++)
        {
            var st = _ordered[i];

            if (!st.IsDragging)
            {
                if (reduced)
                {
                    st.S = st.Target;
                    st.V = 0;
                }
                else if (Math.Abs(st.S - st.Target) > 1e-5 || Math.Abs(st.V) > 1e-5)
                {
                    var prevS = st.S;
                    var opening = st.Target >= 0.5;
                    var aim = opening
                        ? (st.S > 1.0001 ? 1.0 : 1.09)
                        : (st.S < -0.0001 ? 0.0 : -0.06);
                    ServerRackMath.StepSpring(ref st.S, ref st.V, aim, opening ? 11.5 : 14.0, opening ? 0.62 : 0.70, dt);

                    if (prevS <= 1.0 && st.S > 1.0 && st.V > 0.0)
                    {
                        var impact = st.V;
                        st.S = 1.0;
                        st.V = impact < 0.3 ? 0.0 : -0.34 * impact;
                        if (impact >= 0.3)
                        {
                            ApplyStopHit(st, impact, closing: false);
                        }
                    }
                    else if (prevS >= 0.0 && st.S < 0.0 && st.V < 0.0)
                    {
                        var impact = -st.V;
                        st.S = 0.0;
                        st.V = impact < 0.3 ? 0.0 : 0.26 * impact;
                        if (impact >= 0.3)
                        {
                            ApplyStopHit(st, impact, closing: true);
                        }
                    }
                }
            }

            if (reduced)
            {
                st.Hover = st.Press = st.Pop = 0.0;
                st.HoverV = st.PressV = st.PopV = 0.0;
                st.Screw = st.S > 0.04 ? -150.0 : 0.0;
                st.ScrewV = 0.0;
                if (st.Fade < 1.0)
                {
                    st.Fade += (1.0 - st.Fade) * fadeBlend;
                    if (1.0 - st.Fade < 0.01)
                    {
                        st.Fade = 1.0;
                    }
                }
            }
            else
            {
                st.Fade = 1.0;
                var liftTarget = (st.HoverTarget > 0.5 || st.FocusTarget > 0.5) && !st.IsDragging ? 1.0 : 0.0;
                ServerRackMath.StepSpring(ref st.Hover, ref st.HoverV, liftTarget, 22.0, 0.68, dt);
                ServerRackMath.StepSpring(ref st.Press, ref st.PressV, st.PressTarget, 34.0, 0.60, dt);
                ServerRackMath.StepSpring(ref st.Pop, ref st.PopV, 0.0, 15.0, 0.30, dt);
                ServerRackMath.StepSpring(ref st.Screw, ref st.ScrewV, st.S > 0.04 ? -150.0 : 0.0, 9.0, 0.50, dt);
            }

            var pwScaleTarget = st.PowerPressed ? 0.84 : 1.0;
            var cycScaleTarget = st.CyclePressed && st.Status != ServerRackUnitStatus.Restarting ? 0.96 : 1.0;
            if (reduced)
            {
                st.PowerScale = pwScaleTarget;
                st.CycleScale = cycScaleTarget;
            }
            else
            {
                ServerRackMath.StepSpring(ref st.PowerScale, ref st.PowerScaleV, pwScaleTarget, st.PowerPressed ? 42.0 : 20.0, 0.65, dt);
                ServerRackMath.StepSpring(ref st.CycleScale, ref st.CycleScaleV, cycScaleTarget, st.CyclePressed ? 42.0 : 20.0, 0.65, dt);
            }

            if (st.Click > 1e-4)
            {
                st.Click *= clickDecay;
                if (st.Click < 1e-4)
                {
                    st.Click = 0.0;
                }
            }

            if (st.S < 0.02 && st.Target < 0.5 && !st.IsDragging)
            {
                st.Chart = 0.0;
                st.ChartV = 0.0;
                st.Dots[0] = st.Dots[1] = st.Dots[2] = 0.0;
                st.DotsV[0] = st.DotsV[1] = st.DotsV[2] = 0.0;
            }
            else if (reduced)
            {
                st.Chart = 1.0;
                st.Dots[0] = st.Dots[1] = st.Dots[2] = 1.0;
            }
            else
            {
                var chartTarget = (st.Target >= 0.5 || st.IsDragging) && st.S > 0.5 ? 1.0 : 0.0;
                ServerRackMath.StepSpring(ref st.Chart, ref st.ChartV, chartTarget, 6.5, 1.0, dt);
                for (var m = 0; m < 3; m++)
                {
                    var dotTarget = ServerRackMath.EaseOutCubic((st.Chart - 0.14 * m) / 0.72) > 0.97 ? 1.0 : 0.0;
                    ServerRackMath.StepSpring(ref st.Dots[m], ref st.DotsV[m], dotTarget, 19.0, 0.42, dt);
                }
            }

            if (st.IsRestarting)
            {
                st.RestartElapsed += dt;
                if (st.RestartElapsed >= restartSec)
                {
                    CompletePowerCycle(st);
                }
            }

            if (st.GlintElapsed >= 0.0)
            {
                st.GlintElapsed += dt;
                if (st.GlintElapsed >= 1.0)
                {
                    st.GlintElapsed = -1.0;
                }
            }
            if (st.BloomElapsed >= 0.0)
            {
                st.BloomElapsed += dt;
                if (st.BloomElapsed >= 0.82)
                {
                    st.BloomElapsed = -1.0;
                }
            }
            if (st.BackOnlineRemaining > 0.0)
            {
                st.BackOnlineRemaining = Math.Max(0.0, st.BackOnlineRemaining - dt);
                if (st.BackOnlineRemaining == 0.0)
                {
                    UpdateRestartLoopRequirement();
                }
            }

            var desiredLabel = st.Status == ServerRackUnitStatus.Restarting
                ? 1
                : st.BackOnlineRemaining > 0.0 && st.Status == ServerRackUnitStatus.Healthy
                    ? 2
                    : 0;
            st.ActiveCycleLabel = desiredLabel;
            for (var l = 0; l < 3; l++)
            {
                var target = l == desiredLabel ? 1.0 : 0.0;
                if (reduced)
                {
                    st.CycleLabelProgress[l] = target;
                }
                else if (Math.Abs(st.CycleLabelProgress[l] - target) > 0.005)
                {
                    st.CycleLabelProgress[l] += (target - st.CycleLabelProgress[l]) * labelBlend;
                    if (Math.Abs(st.CycleLabelProgress[l] - target) < 0.005)
                    {
                        st.CycleLabelProgress[l] = target;
                    }
                }
            }

            var phase = st.GetRestartPhase(restartSec);
            var powered = phase is not (ServerRackRestartPhase.Shutdown or ServerRackRestartPhase.Off) ? 1.0 : 0.0;
            if (Math.Abs(powered - st.Power) > 0.002)
            {
                st.Power += (powered - st.Power) * (powered > 0.5 ? powerUpBlend : powerDownBlend);
                if (Math.Abs(powered - st.Power) < 0.002)
                {
                    st.Power = powered;
                }
            }

            if (st.Ring > 1e-4)
            {
                st.Ring *= ringDecay;
                if (st.Ring < 1e-4)
                {
                    st.Ring = 0.0;
                }
            }

            st.Phase += simDt / 0.5;
            while (st.Phase >= 1.0)
            {
                st.Phase -= 1.0;
                st.AdvanceSample(phase);
                st.SparkDirty = true;
            }

            var cpuNow = ServerRackMath.Clamp(ServerRackMath.SampleHead(st.Cpu, st.Phase));
            var blinkRate = phase == ServerRackRestartPhase.Boot
                ? 18.0
                : phase != ServerRackRestartPhase.None
                    ? 0.0
                    : st.Status == ServerRackUnitStatus.Error
                        ? 0.25
                        : 0.5 + 16.0 * Math.Pow(cpuNow, 1.4);

            if (simDt > 0.0 || phase != ServerRackRestartPhase.None)
            {
                var stepDt = simDt > 0.0 ? simDt : dt;
                st.Act *= Math.Exp(-stepDt / 0.045);
                if (st.NextRandom() < 1.0 - Math.Exp(-blinkRate * stepDt))
                {
                    st.Act = 0.6 + 0.4 * st.NextRandom();
                }

                if (st.Leds.Length > 0)
                {
                    var ledDecay = (float)Math.Exp(-stepDt / 0.05);
                    var rateBase = 0.55 * blinkRate * stepDt;
                    for (var k = 0; k < st.Leds.Length; k++)
                    {
                        st.Leds[k] *= ledDecay;
                        if (st.NextRandom() < 1.0 - Math.Exp(-rateBase * st.Weights[k]))
                        {
                            st.Leds[k] = (float)(0.7 + 0.3 * st.NextRandom());
                        }
                    }
                }
            }

            if (st.Kind == ServerRackUnitKind.Server && st.Size == 2)
            {
                var fanTarget = phase is ServerRackRestartPhase.Shutdown or ServerRackRestartPhase.Off
                    ? 0.0
                    : phase == ServerRackRestartPhase.Boot
                        ? 2.6
                        : 0.7 + 1.5 * cpuNow;
                var fanDt = phase != ServerRackRestartPhase.None ? dt : simDt;
                if (fanDt > 0.0)
                {
                    st.Fan += (fanTarget - st.Fan) * (1.0 - Math.Exp(-fanDt / (fanTarget < st.Fan ? 1.3 : 0.6)));
                    if (!reduced)
                    {
                        st.FanAngle = (st.FanAngle + 360.0 * st.Fan * fanDt) % 360.0;
                    }
                }
            }

            if (st.Jolt > 0.0)
            {
                st.Jolt = Math.Max(0.0, st.Jolt - 2.2 * dt);
            }

            totalDraw += st.Power * (st.Base.IdleKw + st.Base.PeakKw * cpuNow);
        }

        _powerDraw = _powerDraw < 0.0
            ? totalDraw
            : _powerDraw + (totalDraw - _powerDraw) * (1.0 - Math.Exp(-dt / 0.35));
        _owner.UpdatePowerDrawText(_powerDraw);

        if (!_entered && _clock > 0.7)
        {
            _entered = true;
            if (!_interacted)
            {
                _owner.OnStageEntranceReady();
            }
        }
    }

    private void ApplyStopHit(ServerRackUnitState st, double impact, bool closing)
    {
        var k = Math.Min(1.0, impact / 3.0);
        _swayV += (st.Index % 2 == 1 ? 1.0 : -1.0) * k * (closing ? 6.0 : 4.0);
        _bumpV += k * (closing ? 70.0 : 40.0);
        st.Click = Math.Min(1.0, st.Click + 2.2 * k);
        if (closing)
        {
            st.Jolt = Math.Max(st.Jolt, 0.22 * k);
        }
    }

    private void CompletePowerCycle(ServerRackUnitState st)
    {
        st.IsRestarting = false;
        st.RestartElapsed = 0.0;
        st.Status = ServerRackUnitStatus.Healthy;
        st.UpStart = _clock;
        st.BackOnlineRemaining = 2.2;

        if (ArcMotion.IsFull(this))
        {
            _waveActive = true;
            _waveTime = 0.0;
            _waveOrigin = st.Index;
            st.PopV += 7.0;
            st.GlintElapsed = 0.0;
            st.BloomElapsed = 0.0;
        }

        UpdateTargetAccessibility(st);
        _owner.OnStageRestartCompleted(st.Unit);
        UpdateRestartLoopRequirement();
    }

    private void RefreshPowerDrawSnapshot()
    {
        var sum = 0.0;
        for (var i = 0; i < _ordered.Count; i++)
        {
            var b = _ordered[i].Base;
            sum += b.IdleKw + b.PeakKw * b.Load;
        }
        if (_powerDraw < 0)
        {
            _powerDraw = sum;
        }
        _owner.UpdatePowerDrawText(_powerDraw);
    }

    private TextLayout GetTextLayout(string text, double fontSize, FontWeight weight, Color color, bool tabular = false, double maxWidth = double.PositiveInfinity)
    {
        var key = new TextCacheKey(text, Math.Round(fontSize, 2), weight, color, tabular, double.IsPositiveInfinity(maxWidth) ? -1.0 : Math.Round(maxWidth, 1));
        if (_textCache.TryGetValue(key, out var cached))
        {
            return cached;
        }
        if (_textCache.Count > 512)
        {
            ClearTextCache();
        }
        if (!_textBrushCache.TryGetValue(color, out var brush))
        {
            brush = new ImmutableSolidColorBrush(color);
            _textBrushCache[color] = brush;
        }
        var layout = new TextLayout(
            text,
            new Typeface(_fontFamily, FontStyle.Normal, weight),
            fontSize,
            brush,
            TextAlignment.Left,
            TextWrapping.NoWrap,
            double.IsPositiveInfinity(maxWidth) ? TextTrimming.None : TextTrimming.CharacterEllipsis,
            maxWidth: maxWidth,
            fontFeatures: tabular ? s_tabularNums : null);
        _textCache[key] = layout;
        return layout;
    }

    private void ClearTextCache()
    {
        foreach (var layout in _textCache.Values)
        {
            layout.Dispose();
        }
        _textCache.Clear();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        EnsureLoop();
    }

    private void DisposeFaceplateCaches()
    {
        foreach (var entry in _faceplateCache.Values)
        {
            entry.Bitmap.Dispose();
        }
        _faceplateCache.Clear();
    }

    private void DisposeBitmapCaches()
    {
        _chassisLayer?.Dispose();
        _chassisLayer = null;
        _chassisCacheKey = default;
        DisposeFaceplateCaches();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _loop.Stop();
        DisposeBitmapCaches();
        ClearTextCache();
        _textBrushCache.Clear();
        _ventGeoCache.Clear();
        _driveVentGeoCache.Clear();
        _layoutGeometriesDirty = true;
    }
}
