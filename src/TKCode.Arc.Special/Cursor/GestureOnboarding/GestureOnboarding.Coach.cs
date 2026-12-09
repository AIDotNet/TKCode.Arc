using Avalonia;
using Avalonia.Media;
using TKCode.Arc.Gestures;

namespace TKCode.Arc;

internal sealed partial class GestureOnboardingStageSurface
{
    /// <summary>Pure-function snapshot of the animated coach hand and its visual cues at a point in its loop.</summary>
    internal readonly record struct CoachPose(
        double X,
        double Y,
        double Opacity,
        double Scale,
        double Press,
        double TiltDeg,
        double SwipeOffset,
        double HoldProgress,
        double PullRaw,
        double Ripple1,
        double Ripple2,
        double TrailProgress,
        Point TrailStart,
        Point TrailEnd,
        double PreviewHeart)
    {
        public static readonly CoachPose Hidden = new(
            X: 200,
            Y: 180,
            Opacity: 0,
            Scale: 1,
            Press: 0,
            TiltDeg: 0,
            SwipeOffset: 0,
            HoldProgress: 0,
            PullRaw: 0,
            Ripple1: 0,
            Ripple2: 0,
            TrailProgress: 0,
            TrailStart: default,
            TrailEnd: default,
            PreviewHeart: 0);
    }

    // Minimalist pointing hand silhouette anchored with its index fingertip at (0, 0).
    private static readonly Geometry s_handGeometry = StreamGeometry.Parse(
        "M -3.4 3.4 A 3.4 3.4 0 0 1 3.4 3.4 L 3.4 13.8 " +
        "A 3.1 3.1 0 0 1 9.4 14.4 L 9.4 16.0 " +
        "A 2.9 2.9 0 0 1 15.0 16.8 L 15.0 18.8 " +
        "A 2.7 2.7 0 0 1 20.0 20.0 L 20.0 25.5 " +
        "C 20.0 32.5 15.0 36.5 8.0 36.5 L 2.0 36.5 " +
        "C -3.8 36.5 -7.5 33.0 -10.5 28.0 L -14.2 21.8 " +
        "A 3.1 3.1 0 0 1 -9.2 18.0 L -3.4 22.8 L -3.4 3.4 Z");

    private static readonly Geometry s_handHighlight = StreamGeometry.Parse(
        "M -0.8 5.4 L -0.8 17.5");

    private const double SwipeLoopDuration = 2.85;
    private const double HoldLoopDuration = 3.0;
    private const double DoubleTapLoopDuration = 2.65;
    private const double PullLoopDuration = 3.05;

    // Canonical static key poses used for reduced motion, paused state, or Speed == 0.
    internal static double KeyPoseTime(GestureKind gesture) => gesture switch
    {
        GestureKind.Swipe => 1.18,
        GestureKind.PressAndHold => 1.24,
        GestureKind.DoubleTap => 0.72,
        GestureKind.PullToRefresh => 1.22,
        _ => 1.0
    };

    internal static double LoopDuration(GestureKind gesture) => gesture switch
    {
        GestureKind.Swipe => SwipeLoopDuration,
        GestureKind.PressAndHold => HoldLoopDuration,
        GestureKind.DoubleTap => DoubleTapLoopDuration,
        GestureKind.PullToRefresh => PullLoopDuration,
        _ => SwipeLoopDuration
    };

    /// <summary>Evaluates a seamless, rest-to-rest coach pose at time <paramref name="time"/> in seconds.</summary>
    internal static CoachPose SampleCoach(GestureKind gesture, double time)
    {
        var duration = LoopDuration(gesture);
        var t = time % duration;
        if (t < 0)
        {
            t += duration;
        }
        return gesture switch
        {
            GestureKind.Swipe => SampleSwipeCoach(t),
            GestureKind.PressAndHold => SampleHoldCoach(t),
            GestureKind.DoubleTap => SampleDoubleTapCoach(t),
            GestureKind.PullToRefresh => SamplePullCoach(t),
            _ => CoachPose.Hidden
        };
    }

    private static CoachPose SampleSwipeCoach(double t)
    {
        const double startX = 304;
        const double endX = 148;
        const double y = 136;

        // 0.00-0.28: fade in slightly large; 0.28-0.44: press down; 0.44-1.36: swipe left;
        // 1.36-1.66: hold peak; 1.66-1.98: lift & fade out; 1.98-2.85: rest.
        if (t >= 2.02)
        {
            return CoachPose.Hidden;
        }

        double opacity;
        double scale;
        double press;
        double move = 0;
        double ripple1 = 0;

        if (t < 0.28)
        {
            var u = SmoothStep(t / 0.28);
            opacity = u;
            scale = 1.12 - (0.12 * u);
            press = 0;
        }
        else if (t < 0.44)
        {
            var u = SmoothStep((t - 0.28) / 0.16);
            opacity = 1;
            scale = 1.0 - (0.06 * u);
            press = u;
            ripple1 = Math.Clamp((t - 0.30) / 0.52, 0, 1);
        }
        else if (t < 1.36)
        {
            var u = EaseInOutCubic((t - 0.44) / 0.92);
            opacity = 1;
            scale = 0.94;
            press = 1;
            move = u;
            ripple1 = Math.Clamp((t - 0.30) / 0.52, 0, 1);
        }
        else if (t < 1.66)
        {
            opacity = 1;
            scale = 0.94;
            press = 1;
            move = 1;
        }
        else
        {
            var u = SmoothStep((t - 1.66) / 0.36);
            opacity = 1 - u;
            scale = 0.94 + (0.14 * u);
            press = 1 - u;
            move = 1 - (0.18 * u);
        }

        var x = startX + ((endX - startX) * move);
        var swipeOffset = (x - startX) * (t < 1.66 ? 1.0 : Math.Max(0, 1.0 - SmoothStep((t - 1.66) / 0.28)));
        var trailProgress = t >= 0.44 && t < 1.92
            ? (t < 1.66 ? Math.Min(1, move * 1.1) : Math.Max(0, 1 - ((t - 1.66) / 0.26)))
            : 0;

        return new CoachPose(
            X: x,
            Y: y,
            Opacity: opacity,
            Scale: scale,
            Press: press,
            TiltDeg: -6 + (6 * press) - (5 * move),
            SwipeOffset: swipeOffset,
            HoldProgress: 0,
            PullRaw: 0,
            Ripple1: ripple1,
            Ripple2: 0,
            TrailProgress: trailProgress,
            TrailStart: new Point(startX, y),
            TrailEnd: new Point(x, y),
            PreviewHeart: 0);
    }

    private static CoachPose SampleHoldCoach(double t)
    {
        const double x = 200;
        const double y = 148;

        // 0.00-0.28: fade in; 0.28-0.44: press down; 0.44-1.54: steady hold filling ring to ~0.82;
        // 1.54-1.92: lift & fade out; 1.92-3.00: rest.
        if (t >= 1.96)
        {
            return CoachPose.Hidden;
        }

        double opacity;
        double scale;
        double press;
        double holdProgress = 0;
        double ripple1 = 0;
        double ripple2 = 0;

        if (t < 0.28)
        {
            var u = SmoothStep(t / 0.28);
            opacity = u;
            scale = 1.12 - (0.12 * u);
            press = 0;
        }
        else if (t < 0.44)
        {
            var u = SmoothStep((t - 0.28) / 0.16);
            opacity = 1;
            scale = 1.0 - (0.07 * u);
            press = u;
            ripple1 = Math.Clamp((t - 0.30) / 0.65, 0, 1);
        }
        else if (t < 1.54)
        {
            var u = (t - 0.44) / 1.10;
            opacity = 1;
            scale = 0.93;
            press = 1;
            holdProgress = Math.Clamp(u * 0.84, 0, 0.84);
            ripple1 = Math.Clamp((t - 0.30) / 0.65, 0, 1);
            ripple2 = t >= 0.82 ? Math.Clamp((t - 0.82) / 0.72, 0, 1) : 0;
        }
        else
        {
            var u = SmoothStep((t - 1.54) / 0.42);
            opacity = 1 - u;
            scale = 0.93 + (0.14 * u);
            press = 1 - u;
            holdProgress = 0.84 * (1 - u);
        }

        return new CoachPose(
            X: x,
            Y: y,
            Opacity: opacity,
            Scale: scale,
            Press: press,
            TiltDeg: -4 + (4 * press),
            SwipeOffset: 0,
            HoldProgress: holdProgress,
            PullRaw: 0,
            Ripple1: ripple1,
            Ripple2: ripple2,
            TrailProgress: 0,
            TrailStart: default,
            TrailEnd: default,
            PreviewHeart: 0);
    }

    private static CoachPose SampleDoubleTapCoach(double t)
    {
        const double x = 212;
        const double y = 172;

        // 0.00-0.26: fade in; 0.26-0.46: tap 1; 0.46-0.56: hover gap;
        // 0.56-0.78: tap 2; 0.78-1.28: float & fade out; 1.28-2.65: rest.
        if (t >= 1.32)
        {
            return CoachPose.Hidden;
        }

        double opacity;
        double scale;
        double press = 0;

        if (t < 0.26)
        {
            var u = SmoothStep(t / 0.26);
            opacity = u;
            scale = 1.12 - (0.12 * u);
        }
        else if (t < 0.46)
        {
            var u = (t - 0.26) / 0.20;
            press = Math.Sin(u * Math.PI);
            opacity = 1;
            scale = 1.0 - (0.09 * press);
        }
        else if (t < 0.56)
        {
            opacity = 1;
            scale = 1.0;
        }
        else if (t < 0.78)
        {
            var u = (t - 0.56) / 0.22;
            press = Math.Sin(u * Math.PI);
            opacity = 1;
            scale = 1.0 - (0.09 * press);
        }
        else
        {
            var u = SmoothStep((t - 0.78) / 0.54);
            opacity = 1 - u;
            scale = 1.0 + (0.08 * u);
        }

        var ripple1 = t >= 0.30 && t < 0.96 ? (t - 0.30) / 0.66 : 0;
        var ripple2 = t >= 0.60 && t < 1.28 ? (t - 0.60) / 0.68 : 0;
        var previewHeart = t >= 0.66 && t < 1.30 ? Math.Sin(Math.Clamp((t - 0.66) / 0.64, 0, 1) * Math.PI) : 0;

        return new CoachPose(
            X: x,
            Y: y - (2.5 * (1 - press)),
            Opacity: opacity,
            Scale: scale,
            Press: press,
            TiltDeg: -6 + (6 * press),
            SwipeOffset: 0,
            HoldProgress: 0,
            PullRaw: 0,
            Ripple1: ripple1,
            Ripple2: ripple2,
            TrailProgress: 0,
            TrailStart: default,
            TrailEnd: default,
            PreviewHeart: previewHeart);
    }

    private static CoachPose SamplePullCoach(double t)
    {
        const double x = 200;
        const double startY = 122;
        const double endY = 238;

        // 0.00-0.28: fade in; 0.28-0.44: press down; 0.44-1.42: pull down;
        // 1.42-1.72: hold armed; 1.72-2.08: lift & fade out; 2.08-3.05: rest.
        if (t >= 2.12)
        {
            return CoachPose.Hidden;
        }

        double opacity;
        double scale;
        double press;
        double move = 0;
        double ripple1 = 0;

        if (t < 0.28)
        {
            var u = SmoothStep(t / 0.28);
            opacity = u;
            scale = 1.12 - (0.12 * u);
            press = 0;
        }
        else if (t < 0.44)
        {
            var u = SmoothStep((t - 0.28) / 0.16);
            opacity = 1;
            scale = 1.0 - (0.06 * u);
            press = u;
            ripple1 = Math.Clamp((t - 0.30) / 0.52, 0, 1);
        }
        else if (t < 1.42)
        {
            var u = EaseInOutCubic((t - 0.44) / 0.98);
            opacity = 1;
            scale = 0.94;
            press = 1;
            move = u;
            ripple1 = Math.Clamp((t - 0.30) / 0.52, 0, 1);
        }
        else if (t < 1.72)
        {
            opacity = 1;
            scale = 0.94;
            press = 1;
            move = 1;
        }
        else
        {
            var u = SmoothStep((t - 1.72) / 0.40);
            opacity = 1 - u;
            scale = 0.94 + (0.14 * u);
            press = 1 - u;
            move = 1 - (0.20 * u);
        }

        var rawPull = (endY - startY) * move;
        var stretchedY = startY + RubberBand.Apply(rawPull, PullRubberDimension, RubberBand.DefaultFactor);
        var pullRawOut = t < 1.72 ? rawPull : rawPull * Math.Max(0, 1 - SmoothStep((t - 1.72) / 0.28));
        var trailProgress = t >= 0.44 && t < 1.98
            ? (t < 1.72 ? Math.Min(1, move * 1.1) : Math.Max(0, 1 - ((t - 1.72) / 0.26)))
            : 0;

        return new CoachPose(
            X: x,
            Y: stretchedY,
            Opacity: opacity,
            Scale: scale,
            Press: press,
            TiltDeg: -4 + (4 * press),
            SwipeOffset: 0,
            HoldProgress: 0,
            PullRaw: pullRawOut,
            Ripple1: ripple1,
            Ripple2: 0,
            TrailProgress: trailProgress,
            TrailStart: new Point(x, startY),
            TrailEnd: new Point(x, stretchedY),
            PreviewHeart: 0);
    }

    private void RenderCoachOverlay(DrawingContext context, in CoachPose pose, double visibility)
    {
        var alpha = pose.Opacity * visibility;
        if (alpha <= 0.005)
        {
            return;
        }

        // 1. Fading segmented motion trail for Swipe and PullToRefresh (quantized pens, zero SaveLayers).
        if (pose.TrailProgress > 0.01)
        {
            var dx = pose.TrailEnd.X - pose.TrailStart.X;
            var dy = pose.TrailEnd.Y - pose.TrailStart.Y;
            if ((dx * dx) + (dy * dy) > 4)
            {
                const int segments = 8;
                for (var i = 0; i < segments; i++)
                {
                    var u0 = i / (double)segments;
                    var u1 = (i + 1) / (double)segments;
                    var p0 = new Point(pose.TrailStart.X + (dx * u0), pose.TrailStart.Y + (dy * u0));
                    var p1 = new Point(pose.TrailStart.X + (dx * u1), pose.TrailStart.Y + (dy * u1));
                    var segOpacity = (0.06 + (0.42 * u1)) * pose.TrailProgress * visibility;
                    var segStep = StagePalette.QuantizeOpacity(segOpacity);
                    if (segStep > 0)
                    {
                        context.DrawLine(_palette.TrailPenSteps[i][segStep], p0, p1);
                    }
                }
            }
        }

        // 2. Concentric expanding touch ripples centered on the fingertip contact point.
        DrawCoachRipple(context, pose.X, pose.Y, pose.Ripple1, visibility);
        DrawCoachRipple(context, pose.X, pose.Y, pose.Ripple2, visibility);

        // 3. Soft contact halo when pressing down (quantized brush, zero SaveLayer).
        if (pose.Press > 0.05)
        {
            var haloStep = StagePalette.QuantizeOpacity(0.24 * pose.Press * alpha);
            if (haloStep > 0)
            {
                var haloRadius = 8 + (4 * pose.Press);
                context.DrawEllipse(_palette.AccentFillSteps[haloStep], null, new Point(pose.X, pose.Y), haloRadius, haloRadius);
            }
        }

        // 4. Sculpted glassy hand anchored at fingertip (pose.X, pose.Y).
        var rad = pose.TiltDeg * Math.PI / 180.0;
        var handTransform =
            Matrix.CreateRotation(rad) *
            Matrix.CreateScale(pose.Scale, pose.Scale) *
            Matrix.CreateTranslation(pose.X, pose.Y);

        using (alpha < 0.995 ? context.PushOpacity(alpha) : default(DrawingContext.PushedState?))
        {
            // Soft drop shadow offset below the glassy hand.
            var shadowTransform =
                Matrix.CreateRotation(rad) *
                Matrix.CreateScale(pose.Scale, pose.Scale) *
                Matrix.CreateTranslation(pose.X, pose.Y + 4.5);
            using (context.PushTransform(shadowTransform))
            {
                context.DrawGeometry(_palette.CoachShadowBrush, null, s_handGeometry);
            }

            using (context.PushTransform(handTransform))
            {
                context.DrawGeometry(_palette.CoachFillBrush, _palette.CoachBorderPen, s_handGeometry);
                context.DrawGeometry(null, _palette.CoachHighlightPen, s_handHighlight);

                if (pose.Press > 0.08)
                {
                    var dotStep = StagePalette.QuantizeOpacity(0.85 * pose.Press);
                    if (dotStep > 0)
                    {
                        context.DrawEllipse(_palette.AccentFillSteps[dotStep], null, new Point(0, 3.2), 2.3, 2.3);
                    }
                }
            }
        }
    }

    private void DrawCoachRipple(DrawingContext context, double x, double y, double progress, double visibility)
    {
        if (progress <= 0.001 || progress >= 0.999)
        {
            return;
        }
        var eased = 1 - Math.Pow(1 - progress, 2.2);
        var radius = 7 + (25 * eased);
        var strokeStep = StagePalette.QuantizeOpacity((1 - progress) * 0.72 * visibility);
        if (strokeStep <= 0)
        {
            return;
        }
        var fillStep = StagePalette.QuantizeOpacity((1 - progress) * 0.14 * visibility);
        var center = new Point(x, y);
        if (fillStep > 0)
        {
            context.DrawEllipse(_palette.AccentFillSteps[fillStep], null, center, radius, radius);
        }
        context.DrawEllipse(null, _palette.RipplePenSteps[strokeStep], center, radius, radius);
    }

    private static double SmoothStep(double u)
    {
        var c = Math.Clamp(u, 0, 1);
        return c * c * (3 - (2 * c));
    }

    private static double EaseInOutCubic(double u)
    {
        var c = Math.Clamp(u, 0, 1);
        return c < 0.5 ? 4 * c * c * c : 1 - (Math.Pow((-2 * c) + 2, 3) / 2);
    }
}
