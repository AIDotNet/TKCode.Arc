using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using Avalonia.Threading;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

/// <summary>
/// Real-time mesh gradient rendering surface owned by <see cref="GradientMesh"/>. Runs one shared <see cref="LiveLoop"/>
/// stepping critically damped springs, OKLab color chases, bloom/shrink animations, and seamless 20-second Lissajous
/// drift, writing into double-buffered reusable <see cref="WriteableBitmap"/> instances with zero per-frame allocations.
/// </summary>
internal sealed class GradientMeshCanvas : Control
{
    private const int BaseRenderLongSide = 256;
    private const double StiffOmega = 24.0;
    private const double SoftOmega = 11.5;
    private const double BloomOmega = 13.0;
    private const double ColorRate = 10.0;
    private const double DriftEaseRate = 3.2;
    private const double ReleaseDriftRate = 1.1;
    private const double HoldDriftRate = 12.0;
    private const double IdleDriftInterval = 1.0 / 30.0;
    private const int GrainOpacitySteps = 32;

    private sealed class SimPoint
    {
        public string Id = string.Empty;
        public int OrbitIndex;
        public int ActiveIndex = -1;
        public bool Removing;
        public bool IsHeld;

        public double X;
        public double Y;
        public double Spread;
        public double VelX;
        public double VelY;
        public double VelSpread;
        public double TargetX;
        public double TargetY;
        public double TargetSpread;

        public double Bloom;
        public double VelBloom;
        public double TargetBloom;
        public double PointDrift = 1.0;

        public double ColorR;
        public double ColorG;
        public double ColorB;
        public double TargetR;
        public double TargetG;
        public double TargetB;
        public Color CurrentColor;
        public Color TargetColor;

        public double RenderedX;
        public double RenderedY;
        public double RenderedSpread;
    }

    private readonly LiveLoop _loop;
    private readonly DispatcherTimer _resizeTimer;
    private readonly List<SimPoint> _sim = new(16);
    private readonly List<SimPoint> _unmatchedScratch = new(16);
    private readonly List<SimPoint> _nextActiveScratch = new(16);
    private readonly List<SimPoint> _keptRemovingScratch = new(8);
    private GradientMeshRenderPoint[] _renderScratch = new GradientMeshRenderPoint[16];
    private int _renderCount;

    private GradientMesh? _owner;
    private WriteableBitmap? _front;
    private WriteableBitmap? _back;
    private WriteableBitmap? _grainTile;
    private readonly IImmutableBrush?[] _grainBrushes = new IImmutableBrush?[GrainOpacitySteps + 1];
    private int[] _pixels = [];
    private int _bufferWidth;
    private int _bufferHeight;
    private Size _builtSize;
    private bool _bitmapFailed;

    private Color _currentBaseColor = GradientMeshDefaults.DefaultBaseColor;
    private Color _targetBaseColor = GradientMeshDefaults.DefaultBaseColor;
    private double _baseR;
    private double _baseG;
    private double _baseB;
    private double _targetBaseR;
    private double _targetBaseG;
    private double _targetBaseB;

    private double _currentGrain = GradientMeshDefaults.DefaultGrain;
    private double _targetGrain = GradientMeshDefaults.DefaultGrain;

    private double _phase;
    private double _driftWeight;
    private double _idleDriftAccum;
    private bool _wantsAnimated = true;
    private bool _isPaused;
    private double _speed = GradientMeshDefaults.DefaultSpeed;
    private int _selectedIndex = -1;
    private int _hoveredIndex = -1;
    private int _nextOrbitSeed;
    private bool _initialized;

    private IBrush? _reachBrush;
    private IBrush? _reachOuterBrush;
    private ImmutablePen? _reachPen;
    private ImmutablePen? _reachOuterPen;

    public GradientMeshCanvas()
    {
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.LowQuality);
        _loop = new LiveLoop(this, Step) { MinimumLevel = ArcMotionLevel.Full };
        _loop.RunningChanged += OnLoopRunningChanged;
        _resizeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
        _resizeTimer.Tick += (_, _) =>
        {
            _resizeTimer.Stop();
            RebuildBuffers(force: false);
        };
    }

    internal LiveLoop Loop => _loop;

    internal double Phase => _phase;

    internal int BufferWidth => _bufferWidth;

    internal int BufferHeight => _bufferHeight;

    internal Bitmap? Picture => _front;

    internal void AttachOwner(GradientMesh? owner)
    {
        _owner = owner;
        if (owner is null)
        {
            _loop.Stop();
        }
    }

    internal void SetReachBrushes(IBrush? inner, IBrush? outer)
    {
        if (ReferenceEquals(_reachBrush, inner) && ReferenceEquals(_reachOuterBrush, outer))
        {
            return;
        }
        _reachBrush = inner;
        _reachOuterBrush = outer;
        _reachPen = inner is not null
            ? new ImmutablePen(inner.ToImmutable(), 1.25, new ImmutableDashStyle([4.0, 4.0], 0.0))
            : null;
        _reachOuterPen = outer is not null
            ? new ImmutablePen(outer.ToImmutable(), 2.5, new ImmutableDashStyle([4.0, 4.0], 0.0))
            : null;
        InvalidateVisual();
    }

    internal void SetSelection(int selectedIndex, int hoveredIndex)
    {
        if (_selectedIndex == selectedIndex && _hoveredIndex == hoveredIndex)
        {
            return;
        }
        _selectedIndex = selectedIndex;
        _hoveredIndex = hoveredIndex;
        InvalidateVisual();
    }

    internal void SetMotionState(bool isAnimated, bool isPaused, double speed)
    {
        _wantsAnimated = isAnimated;
        _isPaused = isPaused;
        _speed = double.IsFinite(speed) ? Math.Max(0.0, speed) : 0.0;
        if (!CanAnimate())
        {
            SnapAll();
            Publish();
            _loop.Stop();
            return;
        }
        EnsureRunningOrPublish();
    }

    internal void SetPointHeld(int index, bool held)
    {
        for (var i = 0; i < _sim.Count; i++)
        {
            var sp = _sim[i];
            if (!sp.Removing && sp.ActiveIndex == index)
            {
                sp.IsHeld = held;
                break;
            }
        }
        if (CanAnimate())
        {
            _idleDriftAccum = 0.0;
            _loop.Start();
        }
    }

    /// <summary>
    /// Synchronizes target design into the simulation, matching existing points by Id (or slot when morphing a
    /// fresh scheme), blooming new points from nothing, and shrinking removed points away smoothly.
    /// </summary>
    internal void SyncTargets(
        Color baseColor,
        double grain,
        IReadOnlyList<GradientMeshPoint> points,
        bool instant,
        bool morphBySlot = false)
    {
        var snap = instant || !_initialized || !CanAnimate();
        _targetBaseColor = baseColor;
        _targetBaseR = baseColor.R;
        _targetBaseG = baseColor.G;
        _targetBaseB = baseColor.B;
        _targetGrain = Math.Clamp(grain, 0.0, 1.0);

        if (snap)
        {
            _currentBaseColor = baseColor;
            _baseR = _targetBaseR;
            _baseG = _targetBaseG;
            _baseB = _targetBaseB;
            _currentGrain = _targetGrain;
            _driftWeight = _wantsAnimated && !_isPaused && _speed > 0 && CanAnimate() ? 1.0 : 0.0;
        }

        var unmatched = _unmatchedScratch;
        unmatched.Clear();
        for (var i = 0; i < _sim.Count; i++)
        {
            if (!_sim[i].Removing)
            {
                unmatched.Add(_sim[i]);
            }
        }

        var nextActive = _nextActiveScratch;
        nextActive.Clear();
        for (var i = 0; i < points.Count; i++)
        {
            var pt = points[i];
            SimPoint? found = null;

            for (var j = 0; j < unmatched.Count; j++)
            {
                if (string.Equals(unmatched[j].Id, pt.Id, StringComparison.Ordinal))
                {
                    found = unmatched[j];
                    unmatched.RemoveAt(j);
                    break;
                }
            }

            if (found is null && morphBySlot && unmatched.Count > 0)
            {
                found = unmatched[0];
                unmatched.RemoveAt(0);
                found.Id = pt.Id;
            }

            var cx = GradientMeshPoint.ClampCoordinate(pt.X);
            var cy = GradientMeshPoint.ClampCoordinate(pt.Y);
            var sp = GradientMeshPoint.ClampSpread(pt.Spread);

            if (found is not null)
            {
                found.ActiveIndex = i;
                found.Removing = false;
                found.TargetX = cx;
                found.TargetY = cy;
                found.TargetSpread = sp;
                found.TargetBloom = 1.0;
                found.TargetColor = pt.Color;
                found.TargetR = pt.Color.R;
                found.TargetG = pt.Color.G;
                found.TargetB = pt.Color.B;
                if (snap)
                {
                    found.X = cx;
                    found.Y = cy;
                    found.Spread = sp;
                    found.VelX = 0;
                    found.VelY = 0;
                    found.VelSpread = 0;
                    found.Bloom = 1.0;
                    found.VelBloom = 0;
                    found.CurrentColor = pt.Color;
                    found.ColorR = pt.Color.R;
                    found.ColorG = pt.Color.G;
                    found.ColorB = pt.Color.B;
                }
                nextActive.Add(found);
            }
            else
            {
                var created = new SimPoint
                {
                    Id = pt.Id,
                    OrbitIndex = _nextOrbitSeed++,
                    ActiveIndex = i,
                    Removing = false,
                    X = cx,
                    Y = cy,
                    Spread = sp,
                    TargetX = cx,
                    TargetY = cy,
                    TargetSpread = sp,
                    Bloom = snap ? 1.0 : 0.0,
                    TargetBloom = 1.0,
                    PointDrift = 1.0,
                    CurrentColor = pt.Color,
                    TargetColor = pt.Color,
                    ColorR = pt.Color.R,
                    ColorG = pt.Color.G,
                    ColorB = pt.Color.B,
                    TargetR = pt.Color.R,
                    TargetG = pt.Color.G,
                    TargetB = pt.Color.B
                };
                nextActive.Add(created);
            }
        }

        var keptRemoving = _keptRemovingScratch;
        keptRemoving.Clear();
        if (!snap)
        {
            for (var i = 0; i < _sim.Count; i++)
            {
                if (_sim[i].Removing && _sim[i].Bloom > 0.005)
                {
                    keptRemoving.Add(_sim[i]);
                }
            }
            for (var i = 0; i < unmatched.Count; i++)
            {
                var removed = unmatched[i];
                removed.Removing = true;
                removed.ActiveIndex = -1;
                removed.IsHeld = false;
                removed.TargetBloom = 0.0;
                keptRemoving.Add(removed);
            }
        }

        _sim.Clear();
        for (var i = 0; i < keptRemoving.Count; i++)
        {
            _sim.Add(keptRemoving[i]);
        }
        for (var i = 0; i < nextActive.Count; i++)
        {
            _sim.Add(nextActive[i]);
        }
        unmatched.Clear();
        nextActive.Clear();
        keptRemoving.Clear();

        _initialized = true;
        UpdateRenderedCoordinates();
        Publish();
        EnsureRunningOrPublish();
    }

    /// <summary>Captures current rendered lobes (including active drift phase) for PNG export.</summary>
    internal int CaptureRenderSnapshot(Span<GradientMeshRenderPoint> destination, out Color baseColor, out float grain)
    {
        UpdateRenderedCoordinates();
        baseColor = _currentBaseColor;
        grain = (float)_currentGrain;
        var count = Math.Min(_renderCount, destination.Length);
        for (var i = 0; i < count; i++)
        {
            destination[i] = _renderScratch[i];
        }
        return count;
    }

    internal bool TryGetRenderedPoint(int activeIndex, out double x, out double y, out double spread)
    {
        for (var i = 0; i < _sim.Count; i++)
        {
            var sp = _sim[i];
            if (!sp.Removing && sp.ActiveIndex == activeIndex)
            {
                x = sp.RenderedX;
                y = sp.RenderedY;
                spread = sp.RenderedSpread;
                return true;
            }
        }
        x = 0.5;
        y = 0.5;
        spread = 0.65;
        return false;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        RebuildBuffers(force: false);
        EnsureRunningOrPublish();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _resizeTimer.Stop();
        _loop.Stop();
        _idleDriftAccum = 0.0;
        DisposeBitmaps();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (_bufferWidth == 0)
        {
            RebuildBuffers(force: false);
        }
        else
        {
            _resizeTimer.Stop();
            _resizeTimer.Start();
        }
        PushHandlesLayout();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ArcMotion.LevelProperty)
        {
            if (!CanAnimate())
            {
                SnapAll();
                Publish();
                _loop.Stop();
            }
            else
            {
                EnsureRunningOrPublish();
            }
            _owner?.OnMotionLevelChanged();
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new GradientMeshCanvasAutomationPeer(this);

    private bool CanAnimate() => ArcMotion.IsFull(this);

    private void OnLoopRunningChanged(bool running)
    {
        if (!running && !CanAnimate())
        {
            SnapAll();
            Publish();
        }
    }

    private void EnsureRunningOrPublish()
    {
        if (!CanAnimate())
        {
            SnapAll();
            Publish();
            _loop.Stop();
            return;
        }
        if (NeedsStep())
        {
            _loop.Start();
        }
        else
        {
            Publish();
            _loop.Stop();
        }
    }

    private bool NeedsStep()
    {
        if (_wantsAnimated && !_isPaused && _speed > 0.0)
        {
            return true;
        }
        return HasActiveInteractionOrTransition();
    }

    private bool HasActiveInteractionOrTransition()
    {
        var activeDrift = _wantsAnimated && !_isPaused && _speed > 0.0;
        var targetDriftWeight = activeDrift ? 1.0 : 0.0;
        if (Math.Abs(_driftWeight - targetDriftWeight) > 0.001)
        {
            return true;
        }
        if (Math.Abs(_currentGrain - _targetGrain) > 0.0005)
        {
            return true;
        }
        if (Math.Abs(_baseR - _targetBaseR) > 0.25 ||
            Math.Abs(_baseG - _targetBaseG) > 0.25 ||
            Math.Abs(_baseB - _targetBaseB) > 0.25)
        {
            return true;
        }
        for (var i = 0; i < _sim.Count; i++)
        {
            var sp = _sim[i];
            if (sp.IsHeld || sp.Removing)
            {
                return true;
            }
            if (Math.Abs(sp.X - sp.TargetX) > 0.0004 || Math.Abs(sp.VelX) > 0.001 ||
                Math.Abs(sp.Y - sp.TargetY) > 0.0004 || Math.Abs(sp.VelY) > 0.001 ||
                Math.Abs(sp.Spread - sp.TargetSpread) > 0.0004 || Math.Abs(sp.VelSpread) > 0.001 ||
                Math.Abs(sp.Bloom - sp.TargetBloom) > 0.001 || Math.Abs(sp.VelBloom) > 0.002 ||
                Math.Abs(sp.ColorR - sp.TargetR) > 0.25 ||
                Math.Abs(sp.ColorG - sp.TargetG) > 0.25 ||
                Math.Abs(sp.ColorB - sp.TargetB) > 0.25 ||
                Math.Abs(sp.PointDrift - (sp.IsHeld ? 0.0 : 1.0)) > 0.002)
            {
                return true;
            }
        }
        return false;
    }

    private void SnapAll()
    {
        _currentBaseColor = _targetBaseColor;
        _baseR = _targetBaseR;
        _baseG = _targetBaseG;
        _baseB = _targetBaseB;
        _currentGrain = _targetGrain;
        _driftWeight = 0.0;

        for (var i = _sim.Count - 1; i >= 0; i--)
        {
            var sp = _sim[i];
            if (sp.Removing)
            {
                _sim.RemoveAt(i);
                continue;
            }
            sp.X = sp.TargetX;
            sp.Y = sp.TargetY;
            sp.Spread = sp.TargetSpread;
            sp.VelX = 0;
            sp.VelY = 0;
            sp.VelSpread = 0;
            sp.Bloom = 1.0;
            sp.VelBloom = 0;
            sp.PointDrift = sp.IsHeld ? 0.0 : 1.0;
            sp.CurrentColor = sp.TargetColor;
            sp.ColorR = sp.TargetR;
            sp.ColorG = sp.TargetG;
            sp.ColorB = sp.TargetB;
        }
        UpdateRenderedCoordinates();
    }

    private bool Step(double dt)
    {
        if (dt <= 0.0)
        {
            return true;
        }
        // Pace gentle 20-second idle Lissajous drift to 30fps while keeping pointer drags and spring/color morphs at 60fps.
        if (!HasActiveInteractionOrTransition())
        {
            _idleDriftAccum += dt;
            if (_idleDriftAccum < IdleDriftInterval * 0.9)
            {
                return NeedsStep();
            }
            dt = _idleDriftAccum;
            _idleDriftAccum = 0.0;
        }
        else
        {
            _idleDriftAccum = 0.0;
        }
        dt = Math.Min(dt, 0.05);

        var activeDrift = _wantsAnimated && !_isPaused && _speed > 0.0;
        var targetDriftWeight = activeDrift ? 1.0 : 0.0;
        _driftWeight += (targetDriftWeight - _driftWeight) * (1.0 - Math.Exp(-DriftEaseRate * dt));
        if (Math.Abs(_driftWeight - targetDriftWeight) < 0.0008)
        {
            _driftWeight = targetDriftWeight;
        }

        if (activeDrift && _driftWeight > 0.0005)
        {
            _phase = (_phase + dt * _speed / GradientMeshDefaults.LoopSeconds) % 1.0;
        }

        var colorAlpha = 1.0 - Math.Exp(-ColorRate * dt);
        _baseR += (_targetBaseR - _baseR) * colorAlpha;
        _baseG += (_targetBaseG - _baseG) * colorAlpha;
        _baseB += (_targetBaseB - _baseB) * colorAlpha;
        if (Math.Abs(_baseR - _targetBaseR) < 0.2 &&
            Math.Abs(_baseG - _targetBaseG) < 0.2 &&
            Math.Abs(_baseB - _targetBaseB) < 0.2)
        {
            _baseR = _targetBaseR;
            _baseG = _targetBaseG;
            _baseB = _targetBaseB;
            _currentBaseColor = _targetBaseColor;
        }
        else
        {
            _currentBaseColor = Color.FromRgb(
                (byte)Math.Clamp(Math.Round(_baseR), 0, 255),
                (byte)Math.Clamp(Math.Round(_baseG), 0, 255),
                (byte)Math.Clamp(Math.Round(_baseB), 0, 255));
        }

        _currentGrain += (_targetGrain - _currentGrain) * colorAlpha;
        if (Math.Abs(_currentGrain - _targetGrain) < 0.0005)
        {
            _currentGrain = _targetGrain;
        }

        for (var i = _sim.Count - 1; i >= 0; i--)
        {
            var sp = _sim[i];
            var omega = sp.IsHeld ? StiffOmega : SoftOmega;
            GradientMeshMath.CriticallyDampedStep(ref sp.X, ref sp.VelX, sp.TargetX, omega, dt);
            GradientMeshMath.CriticallyDampedStep(ref sp.Y, ref sp.VelY, sp.TargetY, omega, dt);
            GradientMeshMath.CriticallyDampedStep(ref sp.Spread, ref sp.VelSpread, sp.TargetSpread, SoftOmega, dt);
            GradientMeshMath.CriticallyDampedStep(ref sp.Bloom, ref sp.VelBloom, sp.TargetBloom, BloomOmega, dt);

            if (Math.Abs(sp.X - sp.TargetX) < 0.0002 && Math.Abs(sp.VelX) < 0.0005)
            {
                sp.X = sp.TargetX;
                sp.VelX = 0;
            }
            if (Math.Abs(sp.Y - sp.TargetY) < 0.0002 && Math.Abs(sp.VelY) < 0.0005)
            {
                sp.Y = sp.TargetY;
                sp.VelY = 0;
            }
            if (Math.Abs(sp.Spread - sp.TargetSpread) < 0.0002 && Math.Abs(sp.VelSpread) < 0.0005)
            {
                sp.Spread = sp.TargetSpread;
                sp.VelSpread = 0;
            }
            if (Math.Abs(sp.Bloom - sp.TargetBloom) < 0.001 && Math.Abs(sp.VelBloom) < 0.002)
            {
                sp.Bloom = sp.TargetBloom;
                sp.VelBloom = 0;
            }

            var targetPointDrift = sp.IsHeld ? 0.0 : 1.0;
            var driftRate = sp.IsHeld ? HoldDriftRate : ReleaseDriftRate;
            sp.PointDrift += (targetPointDrift - sp.PointDrift) * (1.0 - Math.Exp(-driftRate * dt));
            if (Math.Abs(sp.PointDrift - targetPointDrift) < 0.002)
            {
                sp.PointDrift = targetPointDrift;
            }

            var rDiff = Math.Abs(sp.ColorR - sp.TargetR);
            var gDiff = Math.Abs(sp.ColorG - sp.TargetG);
            var bDiff = Math.Abs(sp.ColorB - sp.TargetB);
            if (rDiff > 0.25 || gDiff > 0.25 || bDiff > 0.25)
            {
                var mixed = ArcColor.LerpOklab(sp.CurrentColor, sp.TargetColor, colorAlpha);
                sp.ColorR += (sp.TargetR - sp.ColorR) * colorAlpha;
                sp.ColorG += (sp.TargetG - sp.ColorG) * colorAlpha;
                sp.ColorB += (sp.TargetB - sp.ColorB) * colorAlpha;
                sp.CurrentColor = GradientMeshDefaults.SameRgb(mixed, sp.CurrentColor)
                    ? Color.FromRgb(
                        (byte)Math.Clamp(Math.Round(sp.ColorR), 0, 255),
                        (byte)Math.Clamp(Math.Round(sp.ColorG), 0, 255),
                        (byte)Math.Clamp(Math.Round(sp.ColorB), 0, 255))
                    : mixed;
            }
            else
            {
                sp.ColorR = sp.TargetR;
                sp.ColorG = sp.TargetG;
                sp.ColorB = sp.TargetB;
                sp.CurrentColor = sp.TargetColor;
            }

            if (sp.Removing && sp.Bloom <= 0.005)
            {
                _sim.RemoveAt(i);
            }
        }

        UpdateRenderedCoordinates();
        Publish();
        return NeedsStep();
    }

    private void UpdateRenderedCoordinates()
    {
        if (_renderScratch.Length < _sim.Count)
        {
            _renderScratch = new GradientMeshRenderPoint[_sim.Count];
        }
        var count = 0;
        for (var i = 0; i < _sim.Count; i++)
        {
            var sp = _sim[i];
            var bloom = Math.Clamp(sp.Bloom, 0.0, 1.0);
            if (bloom <= 0.001)
            {
                continue;
            }
            GradientMeshMath.EvaluateOrbit(sp.OrbitIndex, _phase, _driftWeight * sp.PointDrift, out var ox, out var oy, out var scale);
            var rx = sp.X + ox;
            var ry = sp.Y + oy;
            var spread = Math.Max(0.001, sp.Spread * scale * (0.25 + 0.75 * bloom));
            var opacity = Math.Clamp(bloom * 1.4, 0.0, 1.0);
            sp.RenderedX = rx;
            sp.RenderedY = ry;
            sp.RenderedSpread = spread;
            _renderScratch[count++] = GradientMeshRenderPoint.Create(rx, ry, spread, opacity, sp.CurrentColor);
        }
        _renderCount = count;
        PushHandlesLayout();
    }

    private void PushHandlesLayout()
    {
        if (_owner is null || _owner.Mode != GradientMeshMode.Editor)
        {
            return;
        }
        var size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }
        for (var i = 0; i < _sim.Count; i++)
        {
            var sp = _sim[i];
            if (!sp.Removing && sp.ActiveIndex >= 0)
            {
                _owner.UpdateHandleVisual(sp.ActiveIndex, sp.RenderedX, sp.RenderedY, sp.CurrentColor, size);
            }
        }
    }

    private void RebuildBuffers(bool force)
    {
        var size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }
        if (!force && _bufferWidth > 0 && Math.Abs(size.Width - _builtSize.Width) < 24 && Math.Abs(size.Height - _builtSize.Height) < 24)
        {
            return;
        }
        _builtSize = size;
        var aspect = size.Width / size.Height;
        int targetW;
        int targetH;
        if (aspect >= 1.0)
        {
            targetW = BaseRenderLongSide;
            targetH = Math.Clamp((int)Math.Round(BaseRenderLongSide / aspect), 64, BaseRenderLongSide);
        }
        else
        {
            targetH = BaseRenderLongSide;
            targetW = Math.Clamp((int)Math.Round(BaseRenderLongSide * aspect), 64, BaseRenderLongSide);
        }
        if (targetW == _bufferWidth && targetH == _bufferHeight && _front is not null)
        {
            return;
        }
        _bufferWidth = targetW;
        _bufferHeight = targetH;
        _pixels = new int[targetW * targetH];
        _front?.Dispose();
        _back?.Dispose();
        _front = null;
        _back = null;
        _bitmapFailed = false;
        Publish();
    }

    private void EnsureGrainBrush()
    {
        if (_grainTile is not null || _bitmapFailed)
        {
            return;
        }
        try
        {
            const int tile = GradientMeshMath.GrainTileSize;
            var bitmap = new WriteableBitmap(new PixelSize(tile, tile), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            using (var locked = bitmap.Lock())
            {
                var data = GradientMeshMath.GrainTilePixels;
                if (locked.RowBytes == tile * 4)
                {
                    Marshal.Copy(data, 0, locked.Address, data.Length);
                }
                else
                {
                    for (var y = 0; y < tile; y++)
                    {
                        Marshal.Copy(data, y * tile, locked.Address + y * locked.RowBytes, tile);
                    }
                }
            }
            _grainTile = bitmap;
        }
        catch (Exception)
        {
            _grainTile?.Dispose();
            _grainTile = null;
            Array.Clear(_grainBrushes);
        }
    }

    private IImmutableBrush? GetGrainBrush(double opacity)
    {
        if (_grainTile is null)
        {
            return null;
        }
        var step = Math.Clamp((int)Math.Round(opacity / 0.30 * GrainOpacitySteps), 1, GrainOpacitySteps);
        var brush = _grainBrushes[step];
        if (brush is null)
        {
            const int tile = GradientMeshMath.GrainTileSize;
            brush = new ImageBrush(_grainTile)
            {
                TileMode = TileMode.Tile,
                Stretch = Stretch.None,
                SourceRect = new RelativeRect(0, 0, tile, tile, RelativeUnit.Absolute),
                DestinationRect = new RelativeRect(0, 0, tile, tile, RelativeUnit.Absolute),
                Opacity = step / (double)GrainOpacitySteps * 0.30
            }.ToImmutable();
            _grainBrushes[step] = brush;
        }
        return brush;
    }

    private void DisposeBitmaps()
    {
        _front?.Dispose();
        _back?.Dispose();
        _grainTile?.Dispose();
        _front = null;
        _back = null;
        _grainTile = null;
        Array.Clear(_grainBrushes);
        _pixels = [];
        _bufferWidth = 0;
        _bufferHeight = 0;
    }

    private void Publish()
    {
        if (_bufferWidth <= 0 || _bufferHeight <= 0)
        {
            InvalidateVisual();
            return;
        }

        GradientMeshMath.RenderMeshBgra32(
            _pixels,
            _bufferWidth,
            _bufferHeight,
            _currentBaseColor,
            _renderScratch.AsSpan(0, _renderCount),
            grain: 0f);

        if (!_bitmapFailed)
        {
            try
            {
                var pixelSize = new PixelSize(_bufferWidth, _bufferHeight);
                _back ??= new WriteableBitmap(pixelSize, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
                using (var locked = _back.Lock())
                {
                    if (locked.RowBytes == _bufferWidth * 4)
                    {
                        Marshal.Copy(_pixels, 0, locked.Address, _pixels.Length);
                    }
                    else
                    {
                        for (var y = 0; y < _bufferHeight; y++)
                        {
                            Marshal.Copy(_pixels, y * _bufferWidth, locked.Address + y * locked.RowBytes, _bufferWidth);
                        }
                    }
                }
                (_front, _back) = (_back, _front);
                EnsureGrainBrush();
            }
            catch (Exception)
            {
                _bitmapFailed = true;
                _back?.Dispose();
                _back = null;
                _front?.Dispose();
                _front = null;
            }
        }
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        if (_front is { } picture)
        {
            var px = picture.PixelSize;
            context.DrawImage(picture, new Rect(0, 0, px.Width, px.Height), bounds);
        }
        else
        {
            RenderFallbackVector(context, bounds);
        }

        if (_currentGrain > 0.002 && GetGrainBrush(Math.Clamp(_currentGrain * 0.22, 0.0, 0.30)) is { } grainBrush)
        {
            context.FillRectangle(grainBrush, bounds);
        }

        if (_owner is { Mode: GradientMeshMode.Editor })
        {
            var focusIndex = _hoveredIndex >= 0 ? _hoveredIndex : _selectedIndex;
            if (focusIndex >= 0 && TryGetRenderedPoint(focusIndex, out var rx, out var ry, out var spread))
            {
                var center = new Point(rx * bounds.Width, ry * bounds.Height);
                var radiusX = spread * bounds.Width;
                var radiusY = spread * bounds.Height;
                if (_reachOuterPen is not null)
                {
                    context.DrawEllipse(null, _reachOuterPen, center, radiusX, radiusY);
                }
                if (_reachPen is not null)
                {
                    context.DrawEllipse(null, _reachPen, center, radiusX, radiusY);
                }
            }
        }
    }

    private void RenderFallbackVector(DrawingContext context, Rect bounds)
    {
        context.FillRectangle(new ImmutableSolidColorBrush(_currentBaseColor), bounds);
        for (var i = 0; i < _renderCount; i++)
        {
            ref readonly var pt = ref _renderScratch[i];
            var center = new RelativePoint(pt.X, pt.Y, RelativeUnit.Relative);
            var brush = new RadialGradientBrush
            {
                Center = center,
                GradientOrigin = center,
                RadiusX = new RelativeScalar(pt.Spread, RelativeUnit.Relative),
                RadiusY = new RelativeScalar(pt.Spread, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(ArcColor.WithOpacity(pt.Color, pt.Opacity), 0.0),
                    new GradientStop(ArcColor.WithOpacity(pt.Color, pt.Opacity * 0.648), 0.4),
                    new GradientStop(ArcColor.WithOpacity(pt.Color, pt.Opacity * 0.104), 0.8),
                    new GradientStop(ArcColor.WithOpacity(pt.Color, 0.0), 1.0)
                }
            };
            context.FillRectangle(brush, bounds);
        }
    }

    private sealed class GradientMeshCanvasAutomationPeer : ControlAutomationPeer
    {
        private readonly GradientMeshCanvas _canvas;

        public GradientMeshCanvasAutomationPeer(GradientMeshCanvas owner) : base(owner)
        {
            _canvas = owner;
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

        protected override bool IsControlElementCore() => _canvas._owner?.Mode == GradientMeshMode.Editor;

        protected override bool IsContentElementCore() => _canvas._owner?.Mode == GradientMeshMode.Editor;
    }
}
