using Avalonia;
using Avalonia.Media;
using TKCode.Arc.Motion;

namespace TKCode.Arc;

public partial class Beeswarm
{
    private const double WaveDuration = 0.16;
    private const double EntranceWaveDuration = 0.28;

    private static readonly SpringSpec s_flowSpring = SpringSpec.FromVisual(0.44, 0.08);
    private static readonly SpringSpec s_entranceSpring = SpringSpec.FromVisual(0.38, 0.1);

    private sealed class DotVisual
    {
        public required string StableKey;
        public int PlacementIndex;
        public int CategoryIndex;
        public Color? FixedColor;
        public double X;
        public double Y;
        public double R;
        public double Alpha;
        public double Vx;
        public double Vy;
        public double Vr;
        public double Va;
        public double StartX;
        public double StartY;
        public double StartR;
        public double StartAlpha;
        public double StartVx;
        public double StartVy;
        public double StartVr;
        public double StartVa;
        public double TargetX;
        public double TargetY;
        public double TargetR;
        public double TargetAlpha;
        public double Delay;
        public double Elapsed;
        public bool Settled;
    }

    private void OnRevealed(bool animate)
    {
        if (_placement is { } placement && !placement.IsEmpty)
        {
            if (animate)
            {
                StartEntrance(placement);
            }
            else
            {
                SnapSpringsToTarget();
            }
        }
        Repaint();
    }

    private void RetargetSprings(BeeswarmPlacement placement, bool dataChanged)
    {
        var fullMotion = ArcMotion.IsFull(this) && IsLoaded;
        var plotSpan = Math.Max(1, placement.PlotRight - placement.PlotLeft);

        if (!dataChanged && _dots.Count > 0)
        {
            // Width or geometry resize: update targets cleanly without wave stagger.
            for (var i = 0; i < _dots.Count; i++)
            {
                var dot = _dots[i];
                if (dot.PlacementIndex >= 0 && dot.PlacementIndex < placement.Dots.Length)
                {
                    var p = placement.Dots[dot.PlacementIndex];
                    dot.TargetX = p.X;
                    dot.TargetY = p.Y;
                    dot.TargetR = p.Radius;
                    dot.TargetAlpha = 1;
                    if (dot.Settled || !fullMotion)
                    {
                        dot.X = p.X;
                        dot.Y = p.Y;
                        dot.R = p.Radius;
                        dot.Alpha = 1;
                        dot.Vx = dot.Vy = dot.Vr = dot.Va = 0;
                        dot.Settled = true;
                    }
                    else
                    {
                        dot.StartX = dot.X;
                        dot.StartY = dot.Y;
                        dot.StartR = dot.R;
                        dot.StartAlpha = dot.Alpha;
                        dot.StartVx = dot.Vx;
                        dot.StartVy = dot.Vy;
                        dot.StartVr = dot.Vr;
                        dot.StartVa = dot.Va;
                        dot.Delay = 0;
                        dot.Elapsed = 0;
                    }
                }
            }
            return;
        }

        _dotLookup.Clear();
        for (var i = 0; i < _dots.Count; i++)
        {
            var prev = _dots[i];
            if (prev.PlacementIndex >= 0 || prev.Alpha > 0.02)
            {
                _dotLookup[prev.StableKey] = prev;
            }
        }

        var isFirstEntrance = !_played && !placement.IsEmpty;
        var shouldAnimate = fullMotion && _reveal.IsRevealed;
        var waveSpan = isFirstEntrance ? EntranceWaveDuration : WaveDuration;
        _activeSpring = isFirstEntrance ? s_entranceSpring : s_flowSpring;

        _dots.Clear();
        var anyMoving = false;

        for (var i = 0; i < placement.Dots.Length; i++)
        {
            var target = placement.Dots[i];
            var rowCenterY = placement.Rows[target.RowIndex].CenterY;
            var fixedColor = placement.Categories[target.CategoryIndex].FixedColor;
            var normX = ChartsBMath.Clamp((target.X - placement.PlotLeft) / plotSpan, 0, 1);

            if (_dotLookup.Remove(target.StableKey, out var existing) && !isFirstEntrance)
            {
                existing.PlacementIndex = i;
                existing.CategoryIndex = target.CategoryIndex;
                existing.FixedColor = fixedColor;
                existing.TargetX = target.X;
                existing.TargetY = target.Y;
                existing.TargetR = target.Radius;
                existing.TargetAlpha = 1;

                if (shouldAnimate)
                {
                    var alreadyMoving = Math.Abs(existing.Vx) > 0.5 || Math.Abs(existing.Vy) > 0.5;
                    existing.StartX = existing.X;
                    existing.StartY = existing.Y;
                    existing.StartR = existing.R;
                    existing.StartAlpha = existing.Alpha;
                    existing.StartVx = existing.Vx;
                    existing.StartVy = existing.Vy;
                    existing.StartVr = existing.Vr;
                    existing.StartVa = existing.Va;
                    existing.Delay = alreadyMoving ? 0 : normX * waveSpan;
                    existing.Elapsed = 0;
                    existing.Settled = false;
                    anyMoving = true;
                }
                else
                {
                    SnapDot(existing);
                }
                _dots.Add(existing);
            }
            else
            {
                var dot = new DotVisual
                {
                    StableKey = target.StableKey,
                    PlacementIndex = i,
                    CategoryIndex = target.CategoryIndex,
                    FixedColor = fixedColor,
                    TargetX = target.X,
                    TargetY = target.Y,
                    TargetR = target.Radius,
                    TargetAlpha = 1
                };
                if (shouldAnimate || (!_reveal.IsRevealed && ArcMotion.IsFull(this)))
                {
                    // Unfurl from the row's centerline, left to right.
                    dot.X = dot.StartX = target.X;
                    dot.Y = dot.StartY = rowCenterY;
                    dot.R = dot.StartR = 0;
                    dot.Alpha = dot.StartAlpha = 0;
                    dot.Delay = normX * waveSpan;
                    dot.Elapsed = 0;
                    dot.Settled = false;
                    if (shouldAnimate)
                    {
                        anyMoving = true;
                    }
                }
                else
                {
                    SnapDot(dot);
                }
                _dots.Add(dot);
            }
        }

        // Removed or hidden-category dots shrink away in place while remaining dots re-pack.
        if (shouldAnimate)
        {
            foreach (var ghost in _dotLookup.Values)
            {
                ghost.PlacementIndex = -1;
                ghost.StartX = ghost.X;
                ghost.StartY = ghost.Y;
                ghost.StartR = ghost.R;
                ghost.StartAlpha = ghost.Alpha;
                ghost.StartVx = ghost.Vx;
                ghost.StartVy = ghost.Vy;
                ghost.StartVr = ghost.Vr;
                ghost.StartVa = ghost.Va;
                ghost.TargetX = ghost.X;
                ghost.TargetY = ghost.Y;
                ghost.TargetR = 0;
                ghost.TargetAlpha = 0;
                ghost.Delay = 0;
                ghost.Elapsed = 0;
                ghost.Settled = false;
                _dots.Add(ghost);
                anyMoving = true;
            }
        }
        _dotLookup.Clear();

        if (!placement.IsEmpty && _reveal.IsRevealed)
        {
            _played = true;
        }

        if (anyMoving)
        {
            _springLoop.Start();
        }
        else
        {
            _springLoop.Stop();
        }
    }

    private void StartEntrance(BeeswarmPlacement placement)
    {
        var plotSpan = Math.Max(1, placement.PlotRight - placement.PlotLeft);
        _activeSpring = s_entranceSpring;
        _played = true;
        var anyMoving = false;

        for (var i = 0; i < _dots.Count; i++)
        {
            var dot = _dots[i];
            if (dot.PlacementIndex < 0 || dot.PlacementIndex >= placement.Dots.Length)
            {
                continue;
            }
            var target = placement.Dots[dot.PlacementIndex];
            var rowCenterY = placement.Rows[target.RowIndex].CenterY;
            var normX = ChartsBMath.Clamp((target.X - placement.PlotLeft) / plotSpan, 0, 1);

            dot.X = dot.StartX = target.X;
            dot.Y = dot.StartY = rowCenterY;
            dot.R = dot.StartR = 0;
            dot.Alpha = dot.StartAlpha = 0;
            dot.Vx = dot.Vy = dot.Vr = dot.Va = 0;
            dot.StartVx = dot.StartVy = dot.StartVr = dot.StartVa = 0;
            dot.TargetX = target.X;
            dot.TargetY = target.Y;
            dot.TargetR = target.Radius;
            dot.TargetAlpha = 1;
            dot.Delay = normX * EntranceWaveDuration;
            dot.Elapsed = 0;
            dot.Settled = false;
            anyMoving = true;
        }

        if (anyMoving)
        {
            _springLoop.Start();
        }
    }

    private void SnapSpringsToTarget()
    {
        _springLoop.Stop();
        var write = 0;
        for (var i = 0; i < _dots.Count; i++)
        {
            var dot = _dots[i];
            if (dot.PlacementIndex < 0)
            {
                continue;
            }
            SnapDot(dot);
            _dots[write++] = dot;
        }
        if (write < _dots.Count)
        {
            _dots.RemoveRange(write, _dots.Count - write);
        }
        Repaint();
    }

    private static void SnapDot(DotVisual dot)
    {
        dot.X = dot.StartX = dot.TargetX;
        dot.Y = dot.StartY = dot.TargetY;
        dot.R = dot.StartR = dot.TargetR;
        dot.Alpha = dot.StartAlpha = dot.TargetAlpha;
        dot.Vx = dot.Vy = dot.Vr = dot.Va = 0;
        dot.StartVx = dot.StartVy = dot.StartVr = dot.StartVa = 0;
        dot.Delay = 0;
        dot.Elapsed = 0;
        dot.Settled = true;
    }

    private bool StepSprings(double dt)
    {
        var anyUnsettled = AdvanceSprings(dt);
        InvalidateVisual();
        if (EffectiveActiveIndex >= 0)
        {
            SyncTooltipPositionOnly();
        }
        return anyUnsettled;
    }

    /// <summary>Advances every dot's interruptible spring in one zero-allocation math pass.</summary>
    internal bool AdvanceSprings(double dt)
    {
        var step = ChartsBMath.Clamp(dt, 0.0, 0.05);
        var spec = _activeSpring;
        var anyUnsettled = false;
        var anyGhostsSettled = false;

        for (var i = 0; i < _dots.Count; i++)
        {
            var dot = _dots[i];
            if (dot.Settled)
            {
                continue;
            }
            dot.Elapsed += step;
            var localT = dot.Elapsed - dot.Delay;
            if (localT <= 0)
            {
                anyUnsettled = true;
                continue;
            }

            // Closed-form basis solutions evaluated once per dot for all four channels.
            var (a1, c1) = SpringSolver.Evaluate(spec, 1, 0, localT);
            var (a2, c2) = SpringSolver.Evaluate(spec, 0, 1, localT);

            var dx0 = dot.StartX - dot.TargetX;
            var dy0 = dot.StartY - dot.TargetY;
            var dr0 = dot.StartR - dot.TargetR;
            var da0 = dot.StartAlpha - dot.TargetAlpha;

            var xOff = a1 * dx0 + a2 * dot.StartVx;
            var yOff = a1 * dy0 + a2 * dot.StartVy;
            var rOff = a1 * dr0 + a2 * dot.StartVr;
            var aOff = a1 * da0 + a2 * dot.StartVa;

            dot.X = dot.TargetX + xOff;
            dot.Y = dot.TargetY + yOff;
            dot.R = Math.Max(0, dot.TargetR + rOff);
            dot.Alpha = ChartsBMath.Clamp(dot.TargetAlpha + aOff, 0, 1);

            dot.Vx = c1 * dx0 + c2 * dot.StartVx;
            dot.Vy = c1 * dy0 + c2 * dot.StartVy;
            dot.Vr = c1 * dr0 + c2 * dot.StartVr;
            dot.Va = c1 * da0 + c2 * dot.StartVa;

            var settled = localT > 3.5 || (
                Math.Abs(xOff) < 0.05 && Math.Abs(dot.Vx) < 0.5 &&
                Math.Abs(yOff) < 0.05 && Math.Abs(dot.Vy) < 0.5 &&
                Math.Abs(rOff) < 0.02 && Math.Abs(dot.Vr) < 0.2 &&
                Math.Abs(aOff) < 0.005 && Math.Abs(dot.Va) < 0.05);

            if (settled)
            {
                SnapDot(dot);
                if (dot.PlacementIndex < 0)
                {
                    anyGhostsSettled = true;
                }
            }
            else
            {
                anyUnsettled = true;
            }
        }

        if (anyGhostsSettled)
        {
            var write = 0;
            for (var i = 0; i < _dots.Count; i++)
            {
                var dot = _dots[i];
                if (dot.PlacementIndex < 0 && dot.Settled)
                {
                    continue;
                }
                _dots[write++] = dot;
            }
            if (write < _dots.Count)
            {
                _dots.RemoveRange(write, _dots.Count - write);
            }
        }

        return anyUnsettled;
    }

    internal Point DrawnDotCenter(string stableKey)
    {
        for (var i = 0; i < _dots.Count; i++)
        {
            if (_dots[i].StableKey == stableKey)
            {
                return new Point(_dots[i].X, _dots[i].Y);
            }
        }
        return default;
    }

    internal double DrawnDotRadius(string stableKey)
    {
        for (var i = 0; i < _dots.Count; i++)
        {
            if (_dots[i].StableKey == stableKey)
            {
                return _dots[i].R;
            }
        }
        return 0;
    }
}
