using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Motion;
using TKCode.Arc.Primitives;

namespace TKCode.Arc;

public partial class InfiniteMoodboard
{
    private const double StopSpeedThreshold = 8d;
    private const double MaxFlingSpeed = 4200d;
    private const double MaxTrailPx = 42d;
    private const double MaxTiltRadians = 2.4 * Math.PI / 180.0;

    /// <summary>Spring that grows a photo out of its canvas tile to fill the frame.</summary>
    internal static readonly SpringSpec OpenSpring = SpringSpec.FromVisual(0.44, 0.04);

    /// <summary>Critically damped spring that returns the expanded photo cleanly into its live tile slot.</summary>
    internal static readonly SpringSpec CloseSpring = SpringSpec.FromVisual(0.38, 0);

    private static readonly MotionSpec s_reducedFade = MotionSpec.Tween(ArcMotionPresets.Fast, ArcEasings.Standard);
    private static readonly SpringSpec s_pullBackSpring = SpringSpec.FromVisual(0.28, 0.06);

    private readonly ScaleTransform _boardScale = new(1, 1);
    private LiveLoop? _physicsLoop;
    private MotionValue<double>? _expansion;
    private MotionValue<double>? _pullReturn;

    private Vector _panOffset;
    private Vector _velocity;
    private Vector _trailOffset;
    private Vector _trailTarget;
    private double _tiltRadians;
    private Vector? _glideTarget;
    private double _pullOffsetY;
    private double _closingPullStart;
    private double _expansionValue;
    private Rect _currentExpandedRect;
    private int _expansionGeneration;

    /// <summary>Current 2D camera pan offset applied to world coordinates, in pixels.</summary>
    internal Vector PanOffset => _panOffset;

    /// <summary>Current momentum velocity in pixels per second.</summary>
    internal Vector Velocity => _velocity;

    /// <summary>Current smoothed depth-trail offset vector driven by motion velocity.</summary>
    internal Vector TrailOffset => _trailOffset;

    /// <summary>Current subtle velocity-driven tile tilt angle in radians.</summary>
    internal double TiltRadians => _tiltRadians;

    /// <summary>Current expansion morph progress (<c>0</c> = on tile, <c>1</c> = full frame).</summary>
    internal double ExpansionProgress => _expansionValue;

    /// <summary>Current on-screen rectangle of the expanded photo card during or after morphing.</summary>
    internal Rect CurrentExpandedRect => _currentExpandedRect;

    /// <summary>True while the 60fps momentum / glide / trail physics loop is active.</summary>
    internal bool IsPhysicsActive => _physicsLoop?.IsActive == true;

    /// <summary>True while the physics loop is actively delivering frames.</summary>
    internal bool IsPhysicsRunning => _physicsLoop?.IsRunning == true;

    /// <summary>True while the expansion spring or fade is actively animating.</summary>
    internal bool IsAnimatingExpansion => _expansion?.IsAnimating == true;

    // 60fps momentum, glide & depth-trail loop ----------------------------------------------------------------------------

    private void EnsurePhysicsLoop()
    {
        if (_physicsLoop is not null)
        {
            return;
        }
        _physicsLoop = new LiveLoop(this, StepPhysics)
        {
            MinimumLevel = ArcMotionLevel.Full,
            TracksViewport = true
        };
    }

    private void StartPhysicsLoop()
    {
        if (!ArcMotion.IsFull(this))
        {
            return;
        }
        EnsurePhysicsLoop();
        _physicsLoop!.Start();
    }

    private void StopPhysicsLoop()
    {
        _physicsLoop?.Stop();
    }

    private void StopMomentum()
    {
        _velocity = default;
        _glideTarget = null;
    }

    internal void StartMomentum(Vector releaseVelocity)
    {
        _glideTarget = null;
        if (!ArcMotion.IsFull(this) || TopLevel.GetTopLevel(this) is null)
        {
            _velocity = default;
            _trailOffset = default;
            _trailTarget = default;
            _tiltRadians = 0;
            UpdateTileTransforms();
            return;
        }

        var speed = releaseVelocity.Length;
        if (speed <= StopSpeedThreshold)
        {
            _velocity = default;
            SettleTrailToRest();
            return;
        }

        if (speed > MaxFlingSpeed)
        {
            releaseVelocity *= MaxFlingSpeed / speed;
        }
        _velocity = releaseVelocity;
        _trailTarget = ComputeTrailTarget(_velocity);
        StartPhysicsLoop();
    }

    private void StartGlideTo(Vector targetPan)
    {
        _velocity = default;
        if (!ArcMotion.IsFull(this) || TopLevel.GetTopLevel(this) is null)
        {
            _glideTarget = null;
            _panOffset = targetPan;
            _trailOffset = default;
            _trailTarget = default;
            _tiltRadians = 0;
            UpdateTilePool();
            ApplyExpansionVisuals();
            return;
        }
        _glideTarget = targetPan;
        StartPhysicsLoop();
    }

    private void SetDragTrailFromVelocity(Vector velocity)
    {
        if (!ArcMotion.IsFull(this))
        {
            _trailOffset = default;
            _trailTarget = default;
            _tiltRadians = 0;
            return;
        }
        _trailTarget = ComputeTrailTarget(velocity);
        StartPhysicsLoop();
    }

    private void SettleTrailToRest()
    {
        _trailTarget = default;
        if (!ArcMotion.IsFull(this))
        {
            _trailOffset = default;
            _tiltRadians = 0;
            UpdateTileTransforms();
            return;
        }
        if (_trailOffset.Length > 0.12 || Math.Abs(_tiltRadians) > 0.0004)
        {
            StartPhysicsLoop();
        }
    }

    /// <summary>Advances momentum, glide, depth-trail and velocity-tilt physics by <paramref name="dt"/> seconds.</summary>
    internal bool StepPhysics(double dt)
    {
        dt = Math.Clamp(dt, 1e-4, 0.1);

        if (_glideTarget.HasValue)
        {
            var target = _glideTarget.Value;
            var delta = target - _panOffset;
            if (delta.Length < 0.35)
            {
                _panOffset = target;
                _glideTarget = null;
                _trailTarget = default;
            }
            else
            {
                var alpha = 1.0 - Math.Exp(-12.5 * dt);
                var step = delta * alpha;
                _panOffset += step;
                _trailTarget = ComputeTrailTarget(step / dt);
            }
        }
        else if (_velocity.Length > StopSpeedThreshold)
        {
            var friction = Math.Clamp(Friction, 0.5, 0.995);
            var lambda = -60.0 * Math.Log(friction);
            var decay = Math.Exp(-lambda * dt);
            // Closed-form integral of v0 * exp(-lambda * t) over [0, dt] for frame-rate-independent coasting.
            var displacement = _velocity * ((1.0 - decay) / lambda);
            _panOffset += displacement;
            _velocity *= decay;
            _trailTarget = ComputeTrailTarget(_velocity);
            if (_velocity.Length <= StopSpeedThreshold)
            {
                _velocity = default;
                _trailTarget = default;
            }
        }
        else if (!_isDraggingBoard)
        {
            _velocity = default;
            _trailTarget = default;
        }

        var trailAlpha = 1.0 - Math.Exp(-14.0 * dt);
        _trailOffset += (_trailTarget - _trailOffset) * trailAlpha;

        var targetTilt = Math.Clamp(_trailTarget.X * 0.0014, -MaxTiltRadians, MaxTiltRadians);
        _tiltRadians += (targetTilt - _tiltRadians) * trailAlpha;

        var settled = !_isDraggingBoard
                      && !_glideTarget.HasValue
                      && _velocity == default
                      && _trailOffset.Length < 0.12
                      && Math.Abs(_tiltRadians) < 0.0004;

        if (settled)
        {
            _trailOffset = default;
            _trailTarget = default;
            _tiltRadians = 0;
            UpdateTilePool();
            ApplyExpansionVisuals();
            return false;
        }

        UpdateTilePool();
        ApplyExpansionVisuals();
        return true;
    }

    private static Vector ComputeTrailTarget(Vector velocity)
    {
        var speed = velocity.Length;
        if (speed <= 1e-3)
        {
            return default;
        }
        var magnitude = MaxTrailPx * (1.0 - Math.Exp(-speed / 1200.0));
        return velocity * (magnitude / speed);
    }

    // Shared-element spring expansion & reverse flight --------------------------------------------------------------------

    private MotionValue<double> EnsureExpansionValue()
    {
        if (_expansion is null)
        {
            _expansion = new MotionValue<double>(this, _expansionValue, MotionVectors.Double);
            _expansion.Changed += value =>
            {
                _expansionValue = value;
                if (SelectedItem is null && _shownExpandedItem is not null && value <= 0d && _expansion.Target <= 0d)
                {
                    FinishExpansionClose();
                    return;
                }
                ApplyExpansionVisuals();
            };
        }
        return _expansion;
    }

    private void BeginExpansionOpen(MoodboardItem item, MoodboardCellKey cell)
    {
        _expansionGeneration++;
        StopMomentum();
        _pullReturn?.Stop();
        _pullOffsetY = 0;
        _closingPullStart = 0;

        _shownExpandedItem = item;
        _expandedCell = cell;
        _fliesOnExpansion = ArcMotion.IsFull(this);
        PseudoClasses.Set(OpenPseudoClass, true);

        if (_overlayHost is not null)
        {
            _overlayHost.IsVisible = true;
            _overlayHost.IsHitTestVisible = true;
            _overlayHost.InvalidateMeasure();
            _overlayHost.InvalidateArrange();
        }
        if (_backdrop is not null)
        {
            _backdrop.IsVisible = true;
            _backdrop.IsHitTestVisible = true;
        }

        SyncExpandedContent();
        if (_expandedTargetRect.Width <= 0 || _expandedTargetRect.Height <= 0)
        {
            var size = _viewportSize.Width > 0 ? _viewportSize : new Size(_boardLayer?.Bounds.Width ?? 400, _boardLayer?.Bounds.Height ?? 300);
            _expandedTargetRect = ComputeExpandedTargetRect(size);
        }

        var expansion = EnsureExpansionValue();
        var level = ArcMotion.GetEffectiveLevel(this);
        if (level == ArcMotionLevel.Off || TopLevel.GetTopLevel(this) is null)
        {
            expansion.Jump(1);
        }
        else
        {
            ApplyExpansionVisuals();
            var spec = _fliesOnExpansion ? MotionSpec.Spring(OpenSpring) : s_reducedFade;
            _ = expansion.AnimateTo(1, spec);
        }

        if (_expandedPhoto is not null && TopLevel.GetTopLevel(this) is not null)
        {
            _expandedPhoto.Focus(SpecialFocusModality.For(this, NavigationMethod.Tab));
        }
    }

    private void SwitchExpandedItem(MoodboardItem item)
    {
        _pullReturn?.Stop();
        _pullOffsetY = 0;
        _closingPullStart = 0;

        _shownExpandedItem = item;
        _expandedCell = FindBestCellForItem(item);
        SyncExpandedContent();
        _overlayHost?.InvalidateMeasure();
        _overlayHost?.InvalidateArrange();
        var size = _viewportSize.Width > 0 ? _viewportSize : new Size(_boardLayer?.Bounds.Width ?? 400, _boardLayer?.Bounds.Height ?? 300);
        _expandedTargetRect = ComputeExpandedTargetRect(size);
        UpdateExpandedSourceTileVisibility();
        ApplyExpansionVisuals();
    }

    private void BeginExpansionClose()
    {
        var generation = ++_expansionGeneration;
        var returnCell = _expandedCell;
        var closedByEscape = _closedByEscape;
        _closedByEscape = false;

        _pullReturn?.Stop();
        _closingPullStart = _pullOffsetY;
        _pullOffsetY = 0;
        PseudoClasses.Set(OpenPseudoClass, false);

        if (_backdrop is not null)
        {
            _backdrop.IsHitTestVisible = false;
        }
        if (_overlayHost is not null)
        {
            _overlayHost.IsHitTestVisible = false;
        }

        RestoreFocusAfterClose(returnCell, closedByEscape);

        var expansion = EnsureExpansionValue();
        var level = ArcMotion.GetEffectiveLevel(this);
        if (level == ArcMotionLevel.Off || TopLevel.GetTopLevel(this) is null)
        {
            expansion.Jump(0);
            FinishExpansionClose();
            return;
        }

        var spec = _fliesOnExpansion ? MotionSpec.Spring(CloseSpring) : s_reducedFade;
        _ = RunCloseAsync(expansion, spec, generation);
    }

    private async Task RunCloseAsync(MotionValue<double> expansion, MotionSpec spec, int generation)
    {
        var landed = await expansion.AnimateTo(0, spec);
        if (landed && generation == _expansionGeneration && SelectedItem is null && _shownExpandedItem is not null)
        {
            FinishExpansionClose();
        }
    }

    private void FinishExpansionClose()
    {
        _shownExpandedItem = null;
        _expandedCell = null;
        _closingPullStart = 0;
        _pullOffsetY = 0;
        _expansionValue = 0;
        _currentExpandedRect = default;

        if (_overlayHost is not null)
        {
            _overlayHost.IsVisible = false;
            _overlayHost.IsHitTestVisible = false;
        }
        if (_backdrop is not null)
        {
            _backdrop.IsVisible = false;
            _backdrop.IsHitTestVisible = false;
            _backdrop.Opacity = 0;
        }
        if (_expandedPhoto is not null)
        {
            _expandedPhoto.MorphTransform.Matrix = Matrix.Identity;
            _expandedPhoto.SetMorphCornerRadius(null);
            _expandedPhoto.Opacity = 1;
        }
        if (_chrome is not null)
        {
            _chrome.Opacity = 0;
            _chrome.IsHitTestVisible = false;
        }
        if (_boardLayer is not null)
        {
            _boardLayer.Effect = null;
            _boardLayer.Opacity = 1;
        }
        _boardScale.ScaleX = 1;
        _boardScale.ScaleY = 1;
        UpdateExpandedSourceTileVisibility();
    }

    private void RestoreFocusAfterClose(MoodboardCellKey? returnCell, bool closedByEscape)
    {
        if (TopLevel.GetTopLevel(this) is null)
        {
            return;
        }
        var method = closedByEscape ? NavigationMethod.Tab : SpecialFocusModality.For(this, NavigationMethod.Tab);
        if (returnCell.HasValue && _activeSlots.TryGetValue(returnCell.Value, out var homeTile) && homeTile.Item is { IsEnabled: true })
        {
            FocusWithoutAutoPan(homeTile, method);
            return;
        }
        if (FindBestTileToFocus() is { } fallbackTile)
        {
            FocusWithoutAutoPan(fallbackTile, method);
            return;
        }
        Focus(method);
    }

    // Pull-down-to-dismiss ------------------------------------------------------------------------------------------------

    private void SetPullOffset(double offsetY)
    {
        _pullOffsetY = offsetY;
        ApplyExpansionVisuals();
    }

    private void ReleasePullOffset(double velocityY)
    {
        if (SelectedItem is null)
        {
            return;
        }
        if (_pullOffsetY >= DismissDragThreshold || velocityY >= DismissFlickVelocity)
        {
            Close();
            return;
        }
        if (Math.Abs(_pullOffsetY) < 0.5)
        {
            _pullOffsetY = 0;
            ApplyExpansionVisuals();
            return;
        }
        if (_pullReturn is null)
        {
            _pullReturn = new MotionValue<double>(this, _pullOffsetY, MotionVectors.Double);
            _pullReturn.Changed += v =>
            {
                _pullOffsetY = v;
                ApplyExpansionVisuals();
            };
        }
        else
        {
            _pullReturn.Jump(_pullOffsetY);
        }
        if (ArcMotion.IsFull(this) && TopLevel.GetTopLevel(this) is not null)
        {
            _ = _pullReturn.AnimateTo(0, MotionSpec.Spring(s_pullBackSpring), velocityY);
        }
        else
        {
            _pullReturn.Jump(0);
        }
    }

    // Visual application --------------------------------------------------------------------------------------------------

    internal void ApplyExpansionVisuals()
    {
        var rawP = _expansionValue;
        var clampedP = Math.Clamp(rawP, 0d, 1d);
        var hasItem = _shownExpandedItem is not null;
        var activePull = SelectedItem is not null ? _pullOffsetY : _closingPullStart * clampedP;
        var pullProgress = Math.Clamp(Math.Max(0, activePull) / 180d, 0d, 1d);

        if (_boardLayer is not null)
        {
            if (hasItem && _fliesOnExpansion && clampedP > 0.001)
            {
                var blurMax = ReadTokenDouble(InfiniteMoodboardTokenKind.BoardBlurRadius, 6d);
                var boardProgress = clampedP * (1.0 - 0.6 * pullProgress);
                _boardLayer.Effect = ArcBlur.Get(blurMax * boardProgress);
                var recede = 1.0 - 0.035 * boardProgress;
                _boardScale.ScaleX = recede;
                _boardScale.ScaleY = recede;
                _boardLayer.Opacity = 1.0 - 0.16 * boardProgress;
            }
            else
            {
                _boardLayer.Effect = null;
                _boardScale.ScaleX = 1;
                _boardScale.ScaleY = 1;
                _boardLayer.Opacity = hasItem ? 1.0 - 0.18 * clampedP : 1.0;
            }
        }

        if (_backdrop is not null)
        {
            var showBackdrop = hasItem && (SelectedItem is not null || clampedP > 0.001);
            _backdrop.IsVisible = showBackdrop;
            _backdrop.IsHitTestVisible = SelectedItem is not null;
            _backdrop.Opacity = showBackdrop ? clampedP * (1.0 - 0.72 * pullProgress) : 0;
        }

        if (_overlayHost is not null)
        {
            var showOverlay = hasItem && (SelectedItem is not null || clampedP > 0.001);
            _overlayHost.IsVisible = showOverlay;
            _overlayHost.IsHitTestVisible = SelectedItem is not null;
        }

        if (_expandedPhoto is not null && hasItem && _expandedTargetRect.Width > 0 && _expandedTargetRect.Height > 0)
        {
            if (_fliesOnExpansion)
            {
                var home = GetLiveHomeRect();
                var pullScale = 1.0 - 0.12 * pullProgress;
                var pulledTarget = ScaleAroundCenter(_expandedTargetRect, pullScale);
                pulledTarget = new Rect(pulledTarget.X, pulledTarget.Y + activePull, pulledTarget.Width, pulledTarget.Height);

                var shown = LerpRect(home, pulledTarget, rawP);
                _currentExpandedRect = shown;

                var sx = Math.Max(0.01, shown.Width / _expandedTargetRect.Width);
                var sy = Math.Max(0.01, shown.Height / _expandedTargetRect.Height);
                _expandedPhoto.MorphTransform.Matrix =
                    Matrix.CreateScale(sx, sy)
                    * Matrix.CreateTranslation(shown.X - _expandedTargetRect.X, shown.Y - _expandedTargetRect.Y);
                _expandedPhoto.Opacity = 1;

                if (clampedP >= 0.999 && Math.Abs(activePull) < 0.5 && Math.Abs(rawP - 1.0) < 0.002)
                {
                    _expandedPhoto.SetMorphCornerRadius(null);
                }
                else
                {
                    var tileRadius = ArcTokens.GetCornerRadius(this, ArcDesignTokenKind.RadiusStep14, new CornerRadius(14)).TopLeft;
                    var expandedRadius = ArcTokens.GetCornerRadius(this, ArcDesignTokenKind.RadiusStep16, new CornerRadius(16)).TopLeft;
                    var desiredVisualRadius = tileRadius + (expandedRadius - tileRadius) * clampedP;
                    var avgScale = Math.Max(0.15, (sx + sy) * 0.5);
                    _expandedPhoto.SetMorphCornerRadius(desiredVisualRadius / avgScale);
                }
            }
            else
            {
                _expandedPhoto.MorphTransform.Matrix = Math.Abs(activePull) > 0.1
                    ? Matrix.CreateTranslation(0, activePull)
                    : Matrix.Identity;
                _expandedPhoto.SetMorphCornerRadius(null);
                _expandedPhoto.Opacity = clampedP;
                _currentExpandedRect = new Rect(
                    _expandedTargetRect.X,
                    _expandedTargetRect.Y + activePull,
                    _expandedTargetRect.Width,
                    _expandedTargetRect.Height);
            }
        }

        if (_chrome is not null)
        {
            var chromeFade = _fliesOnExpansion ? Math.Clamp((clampedP - 0.35) / 0.65, 0d, 1d) : clampedP;
            _chrome.Opacity = hasItem ? chromeFade * (1.0 - pullProgress) : 0;
            _chrome.IsHitTestVisible = SelectedItem is not null && clampedP > 0.5;
        }

        UpdateExpandedSourceTileVisibility();
    }

    private static Rect ScaleAroundCenter(Rect rect, double scale)
    {
        var w = Math.Max(1, rect.Width * scale);
        var h = Math.Max(1, rect.Height * scale);
        return new Rect(rect.Center.X - w * 0.5, rect.Center.Y - h * 0.5, w, h);
    }

    private static Rect LerpRect(Rect from, Rect to, double t)
    {
        var w = Math.Max(1, from.Width + (to.Width - from.Width) * t);
        var h = Math.Max(1, from.Height + (to.Height - from.Height) * t);
        var x = from.X + (to.X - from.X) * t;
        var y = from.Y + (to.Y - from.Y) * t;
        return new Rect(x, y, w, h);
    }
}
