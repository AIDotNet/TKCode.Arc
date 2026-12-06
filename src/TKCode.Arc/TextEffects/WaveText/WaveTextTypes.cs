namespace TKCode.Arc;

/// <summary>Physics style of the travelling letter wave in <see cref="WaveText"/>.</summary>
public enum WaveTextVariant
{
    /// <summary>Smooth springy vertical wave with a subtle tilt in the direction of travel (default).</summary>
    Wave,

    /// <summary>Gravity-driven hop that stretches in flight and lands with a damped squash on the baseline.</summary>
    Bounce,

    /// <summary>Playful deterministic upward scatter with rotation that springs each letter back home.</summary>
    Scatter
}

/// <summary>What starts the wave motion of a <see cref="WaveText"/>.</summary>
public enum WaveTextTrigger
{
    /// <summary>Sweeps once when entering the viewport and ripples on pointer hover or drag (default).</summary>
    Both,

    /// <summary>Ripples on pointer hover and drag only.</summary>
    Hover,

    /// <summary>Sweeps once when entering the viewport.</summary>
    InView,

    /// <summary>Runs only when <see cref="WaveText.Play()"/> or <see cref="WaveText.Play(int)"/> is called programmatically.</summary>
    Manual
}
