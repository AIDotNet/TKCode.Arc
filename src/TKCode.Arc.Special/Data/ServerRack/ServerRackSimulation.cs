using System.Globalization;
using Avalonia;
using Avalonia.Media;

namespace TKCode.Arc;

internal enum ServerRackRestartPhase
{
    None,
    Shutdown,
    Off,
    Boot
}

internal readonly record struct ServerRackTelemetryBase(
    double Load,
    double Memory,
    double Network,
    double NetMax,
    double IdleKw,
    double PeakKw);

internal static class ServerRackMath
{
    public const int SampleCount = 36;
    public const int SwitchPortCount = 24;
    public const int StorageDriveCount = 12;

    private static readonly string[] s_percentStrings = BuildPercentStrings();

    private static string[] BuildPercentStrings()
    {
        var arr = new string[101];
        for (var i = 0; i <= 100; i++)
        {
            arr[i] = string.Create(CultureInfo.InvariantCulture, $"{i}%");
        }
        return arr;
    }

    // Unplugged switch ports (exact indices from Arc UI).
    public static bool IsUnpluggedSwitchPort(int index)
        => index is 6 or 13 or 19 or 22;

    public static double Clamp(double value, double min = 0.0, double max = 1.0)
        => value < min ? min : value > max ? max : value;

    public static double EaseOutCubic(double t)
    {
        var c = Clamp(t);
        var inv = 1.0 - c;
        return 1.0 - inv * inv * inv;
    }

    public static double SinPulse(double t)
        => t > 0.0 && t < 1.0 ? Math.Sin(Math.PI * t) : 0.0;

    /// <summary>Sub-stepped 240 Hz semi-implicit Euler harmonic spring integrator with zero-cost settled early-out.</summary>
    public static void StepSpring(ref double x, ref double v, double target, double omega, double zeta, double dt)
    {
        if (dt <= 0)
        {
            return;
        }
        if (Math.Abs(x - target) < 1e-5 && Math.Abs(v) < 1e-5)
        {
            x = target;
            v = 0.0;
            return;
        }
        var steps = Math.Max(1, (int)Math.Ceiling(240.0 * dt));
        var h = dt / steps;
        var w2 = omega * omega;
        var damp = 2.0 * zeta * omega;
        for (var i = 0; i < steps; i++)
        {
            v += (-w2 * (x - target) - damp * v) * h;
            x += v * h;
        }
    }

    public static double RubberBand(double distance, double max)
        => (1.0 - 1.0 / (0.55 * distance / max + 1.0)) * max;

    public static string FormatPercent(double value)
        => s_percentStrings[(int)Math.Round(100.0 * Clamp(value))];

    public static string FormatNetwork(double gbps)
        => gbps < 10.0
            ? string.Create(CultureInfo.InvariantCulture, $"{gbps:F1} Gb/s")
            : string.Create(CultureInfo.InvariantCulture, $"{(int)Math.Round(gbps)} Gb/s");

    public static string FormatUptime(double seconds)
    {
        if (seconds < 60.0)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Up {Math.Max(1, (int)Math.Floor(seconds))} s");
        }
        if (seconds < 3600.0)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Up {(int)Math.Floor(seconds / 60.0)} min");
        }
        if (seconds < 86400.0)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Up {(int)Math.Floor(seconds / 3600.0)} h");
        }
        var days = (int)Math.Floor(seconds / 86400.0);
        return string.Create(CultureInfo.InvariantCulture, $"Up {days} day{(days == 1 ? "" : "s")}");
    }

    public static double SampleHead(float[] series, double phase)
    {
        var n = series.Length;
        double a = series[n - 3];
        double b = series[n - 2];
        double c = series[n - 1];
        double d = series[n - 1];
        var t = phase;
        var t2 = t * t;
        var t3 = t2 * t;
        return 0.5 * (2.0 * b + (-a + c) * t + (2.0 * a - 5.0 * b + 4.0 * c - d) * t2 + (-a + 3.0 * b - 3.0 * c + d) * t3);
    }

    public static ServerRackTelemetryBase ComputeBase(ServerRackUnit unit)
    {
        var kind = unit.Kind;
        var size = unit.Size == 2 ? 2 : 1;
        var net = Math.Max(0.05, unit.Network);
        var (idle, peak) = kind switch
        {
            ServerRackUnitKind.Switch => (0.09, 0.07),
            ServerRackUnitKind.Storage => (0.14, 0.12),
            _ when size == 2 => (0.17, 0.38),
            _ => (0.11, 0.24)
        };
        return new ServerRackTelemetryBase(
            Clamp(unit.Load, 0.02, 0.96),
            Clamp(unit.Memory, 0.05, 0.95),
            net,
            2.4 * net,
            idle,
            peak);
    }

    public static uint HashSeed(string id, int index)
    {
        uint h = 0x811c9dc5u;
        for (var i = 0; i < id.Length; i++)
        {
            h ^= id[i];
            h = unchecked(h * 0x01000193u);
        }
        return h ^ unchecked((uint)(index + 1) * 0x9e3779b1u);
    }

    public static double NextRandom(ref uint state)
    {
        state = unchecked(state + 0x6d2b79f5u);
        var t = state;
        t = unchecked((t ^ (t >> 15)) * (1u | t));
        t ^= unchecked(t + ((t ^ (t >> 7)) * (61u | t)));
        return (t ^ (t >> 14)) / 4294967296.0;
    }

    /// <summary>
    /// Cubic-Bezier approximation of cubic-bezier(x1, y1, x2, y2) for glint / bloom / chip animations.
    /// </summary>
    public static double CubicBezier(double x1, double y1, double x2, double y2, double x)
    {
        x = Clamp(x);
        if (x <= 0.0)
        {
            return 0.0;
        }
        if (x >= 1.0)
        {
            return 1.0;
        }
        // Newton-Raphson with bisection fallback
        var t = x;
        for (var i = 0; i < 6; i++)
        {
            var cx = EvalBezier(x1, x2, t) - x;
            if (Math.Abs(cx) < 1e-5)
            {
                break;
            }
            var dx = EvalBezierDeriv(x1, x2, t);
            if (Math.Abs(dx) < 1e-5)
            {
                break;
            }
            t = Clamp(t - cx / dx);
        }
        return EvalBezier(y1, y2, t);
    }

    private static double EvalBezier(double p1, double p2, double t)
    {
        var inv = 1.0 - t;
        return 3.0 * inv * inv * t * p1 + 3.0 * inv * t * t * p2 + t * t * t;
    }

    private static double EvalBezierDeriv(double p1, double p2, double t)
    {
        var inv = 1.0 - t;
        return 3.0 * inv * inv * p1 + 6.0 * inv * t * (p2 - p1) + 3.0 * t * t * (1.0 - p2);
    }

    /// <summary>Builds Catmull-Rom line and area geometries for a 36-sample series in [0..w] x [0..h].</summary>
    public static void BuildSparklineGeometries(
        float[] samples,
        double maxVal,
        double width,
        double height,
        out StreamGeometry lineGeometry,
        out StreamGeometry areaGeometry)
    {
        lineGeometry = new StreamGeometry();
        areaGeometry = new StreamGeometry();
        if (width <= 0 || height <= 0)
        {
            return;
        }

        var dx = width / 35.0;
        var sy = height / 40.0;

        double SampleY(int idx)
        {
            var clamped = idx < 0 ? 0 : idx > 35 ? 35 : idx;
            return (37.0 - 33.0 * Clamp(samples[clamped] / maxVal)) * sy;
        }

        using (var lc = lineGeometry.Open())
        using (var ac = areaGeometry.Open())
        {
            var y0 = SampleY(0);
            lc.BeginFigure(new Point(0, y0), isFilled: false);
            ac.BeginFigure(new Point(0, y0), isFilled: true);

            for (var i = 0; i < 35; i++)
            {
                var ym1 = SampleY(i - 1);
                var yCurr = SampleY(i);
                var yNext = SampleY(i + 1);
                var yNext2 = SampleY(i + 2);
                var x0 = i * dx;
                var x1 = x0 + dx;
                var c1 = new Point(x0 + dx / 3.0, yCurr + (yNext - ym1) / 6.0);
                var c2 = new Point(x1 - dx / 3.0, yNext - (yNext2 - yCurr) / 6.0);
                var end = new Point(x1, yNext);
                lc.CubicBezierTo(c1, c2, end);
                ac.CubicBezierTo(c1, c2, end);
            }

            lc.EndFigure(isClosed: false);
            ac.LineTo(new Point(width, height));
            ac.LineTo(new Point(0, height));
            ac.EndFigure(isClosed: true);
        }
    }
}

internal sealed class ServerRackUnitState
{
    public string Id;
    public int Index;
    public ServerRackUnit Unit;
    public ServerRackUnitKind Kind;
    public int Size;
    public string Issue;
    public ServerRackTelemetryBase Base;
    public uint RandState;

    // Layout (computed on resize / arrange)
    public double Top;
    public double Height;

    // Drawer & interaction springs
    public double S;
    public double V;
    public double Target;
    public bool IsDragging;
    public double Hover;
    public double HoverV;
    public double HoverTarget;
    public double FocusTarget;
    public double Press;
    public double PressV;
    public double PressTarget;
    public double Pop;
    public double PopV;
    public double Screw;
    public double ScrewV;
    public double ScrewBase;
    public double Fade = 1.0;
    public double Click;

    // Lid chart reveal springs
    public double Chart;
    public double ChartV;
    public readonly double[] Dots = new double[3];
    public readonly double[] DotsV = new double[3];

    // Operational status & restart sequence
    public ServerRackUnitStatus Status;
    public bool IsRestarting;
    public double RestartElapsed;
    public bool RestartWasError;
    public double Power = 1.0;
    public double Fan = 1.0;
    public double FanAngle;
    public double Act;
    public float[] Leds;
    public float[] Weights;
    public double Jolt;
    public double Ring;
    public double UpStart;

    // Recovery animations (glint sweep, LED bloom, "Back online" label window)
    public double GlintElapsed = -1.0;
    public double BloomElapsed = -1.0;
    public double BackOnlineRemaining;

    // Lid cycle button label slide animation (0=Power cycle, 1=Restarting, 2=Back online)
    public int ActiveCycleLabel;
    public readonly double[] CycleLabelProgress = [1.0, 0.0, 0.0];
    public bool PowerHovered;
    public bool PowerPressed;
    public double PowerScale = 1.0;
    public double PowerScaleV;
    public bool CycleHovered;
    public bool CyclePressed;
    public double CycleScale = 1.0;
    public double CycleScaleV;

    // Telemetry ring buffers (36 samples)
    public readonly float[] Cpu = new float[ServerRackMath.SampleCount];
    public readonly float[] Mem = new float[ServerRackMath.SampleCount];
    public readonly float[] Net = new float[ServerRackMath.SampleCount];
    public double CpuW;
    public double MemW;
    public double NetW;
    public double Burst;
    public double Phase;
    public bool SparkDirty = true;

    // Cached sparkline geometries (rebuilt only when open and SparkDirty or width/height changed)
    public readonly StreamGeometry?[] SparkLines = new StreamGeometry?[3];
    public readonly StreamGeometry?[] SparkAreas = new StreamGeometry?[3];
    public readonly double[] LastSparkWidths = new double[3];
    public double LastSparkHeight;

    // Hot-path caches to avoid per-frame string/layout/arrange churn
    public double LastArrangedDy = double.NaN;
    public int LastUptimeBucket = int.MinValue;
    public string CachedUptimeText = string.Empty;
    public int LastNetKey = int.MinValue;
    public string CachedNetText = string.Empty;

    public string GetCachedUptime(double seconds)
    {
        int bucket;
        if (seconds < 60.0)
        {
            bucket = Math.Max(1, (int)Math.Floor(seconds));
        }
        else if (seconds < 3600.0)
        {
            bucket = 1000 + (int)Math.Floor(seconds / 60.0);
        }
        else if (seconds < 86400.0)
        {
            bucket = 2000 + (int)Math.Floor(seconds / 3600.0);
        }
        else
        {
            bucket = 3000 + (int)Math.Floor(seconds / 86400.0);
        }

        if (bucket != LastUptimeBucket)
        {
            LastUptimeBucket = bucket;
            CachedUptimeText = ServerRackMath.FormatUptime(seconds);
        }
        return CachedUptimeText;
    }

    public string GetCachedNetwork(double gbps)
    {
        var key = gbps < 10.0 ? (int)Math.Round(gbps * 10.0) : 10000 + (int)Math.Round(gbps);
        if (key != LastNetKey)
        {
            LastNetKey = key;
            CachedNetText = ServerRackMath.FormatNetwork(gbps);
        }
        return CachedNetText;
    }

    public ServerRackUnitState(ServerRackUnit unit, int index, string? openTarget)
    {
        Unit = unit;
        Id = unit.EffectiveId;
        Index = index;
        Kind = unit.Kind;
        Size = unit.Size == 2 ? 2 : 1;
        Issue = string.IsNullOrEmpty(unit.Issue) ? "Fault reported" : unit.Issue;
        Base = ServerRackMath.ComputeBase(unit);
        RandState = ServerRackMath.HashSeed(Id, index);

        var ledCount = Kind == ServerRackUnitKind.Switch
            ? ServerRackMath.SwitchPortCount
            : Kind == ServerRackUnitKind.Storage
                ? ServerRackMath.StorageDriveCount
                : 0;
        Leds = new float[ledCount];
        Weights = new float[ledCount];
        for (var i = 0; i < ledCount; i++)
        {
            Weights[i] = (float)(0.35 + 1.15 * NextRandom());
        }

        ScrewBase = 360.0 * NextRandom();
        FanAngle = 360.0 * NextRandom();

        Status = unit.Status;
        Target = string.Equals(Id, openTarget, StringComparison.Ordinal) ? 1.0 : 0.0;
        UpStart = -(86400.0 * unit.UptimeDays);

        CpuW = Base.Load;
        MemW = Base.Memory;
        NetW = Base.Network;

        // Pre-fill 36 samples; an error unit starts healthy and degrades in the final third.
        var healthySteps = Status == ServerRackUnitStatus.Error ? 22 : ServerRackMath.SampleCount;
        for (var i = 0; i < ServerRackMath.SampleCount; i++)
        {
            Status = i < healthySteps ? ServerRackUnitStatus.Healthy : unit.Status;
            AdvanceSample(ServerRackRestartPhase.None);
        }
        Status = unit.Status;
        SparkDirty = true;
    }

    public double NextRandom() => ServerRackMath.NextRandom(ref RandState);

    public ServerRackRestartPhase GetRestartPhase(double durationSeconds)
    {
        if (!IsRestarting)
        {
            return ServerRackRestartPhase.None;
        }
        if (RestartElapsed < 0.12 * durationSeconds)
        {
            return ServerRackRestartPhase.Shutdown;
        }
        if (RestartElapsed < 0.30 * durationSeconds)
        {
            return ServerRackRestartPhase.Off;
        }
        return ServerRackRestartPhase.Boot;
    }

    public void UpdateFromModel(ServerRackUnit unit, int index)
    {
        Unit = unit;
        Index = index;
        Issue = string.IsNullOrEmpty(unit.Issue) ? "Fault reported" : unit.Issue;
        Base = ServerRackMath.ComputeBase(unit);
        Size = unit.Size == 2 ? 2 : 1;

        if (Kind != unit.Kind)
        {
            Kind = unit.Kind;
            var ledCount = Kind == ServerRackUnitKind.Switch
                ? ServerRackMath.SwitchPortCount
                : Kind == ServerRackUnitKind.Storage
                    ? ServerRackMath.StorageDriveCount
                    : 0;
            Leds = new float[ledCount];
            Weights = new float[ledCount];
            for (var i = 0; i < ledCount; i++)
            {
                Weights[i] = (float)(0.35 + 1.15 * NextRandom());
            }
        }
        SparkDirty = true;
    }

    public void AdvanceSample(ServerRackRestartPhase phase)
    {
        double TriNoise() => (NextRandom() + NextRandom() + NextRandom()) / 1.5 - 1.0;

        if (phase is ServerRackRestartPhase.Shutdown or ServerRackRestartPhase.Off)
        {
            CpuW *= 0.25;
            MemW *= 0.35;
            NetW *= 0.20;
            Burst = 0;
        }
        else if (phase == ServerRackRestartPhase.Boot)
        {
            CpuW += (0.86 - CpuW) * 0.55 + 0.04 * TriNoise();
            MemW += (0.18 - MemW) * 0.50 + 0.01 * TriNoise();
            NetW += (0.30 * Base.Network - NetW) * 0.45 + TriNoise() * Base.Network * 0.06;
        }
        else if (Status == ServerRackUnitStatus.Error)
        {
            CpuW += (0.97 - CpuW) * 0.45 + 0.01 * TriNoise();
            MemW += (0.95 - MemW) * 0.06 + 0.004 * TriNoise();
            NetW += (0.03 * Base.Network - NetW) * 0.45 + TriNoise() * Base.Network * 0.01;
        }
        else
        {
            Burst *= 0.6;
            if (NextRandom() < 0.07)
            {
                Burst = 0.35 + 0.7 * NextRandom();
            }
            CpuW += (Base.Load * (1.0 + 0.6 * Burst) - CpuW) * 0.32 + 0.045 * TriNoise();
            MemW += (Base.Memory - MemW) * 0.035 + 0.006 * TriNoise();
            NetW += (Base.Network * (1.0 + 1.1 * Burst) - NetW) * 0.32 + TriNoise() * Base.Network * 0.10;
        }

        CpuW = ServerRackMath.Clamp(CpuW, 0.01, 0.99);
        MemW = ServerRackMath.Clamp(MemW, 0.01, 0.99);
        NetW = Math.Max(0.0, NetW);

        ShiftAndPush(Cpu, (float)CpuW);
        ShiftAndPush(Mem, (float)MemW);
        ShiftAndPush(Net, (float)NetW);
    }

    private static void ShiftAndPush(float[] buffer, float value)
    {
        Array.Copy(buffer, 1, buffer, 0, buffer.Length - 1);
        buffer[^1] = value;
    }
}
