using System.Collections.Concurrent;
using Avalonia.Media;

namespace TKCode.Arc;

public static partial class ArcIcons
{
    private static readonly ConcurrentDictionary<string, Geometry> s_builtIn = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, Geometry> s_parsed = new(StringComparer.Ordinal);
    private static int s_parsedCount;
    private const int MaxParsedCache = 1024;

    private static Geometry Get(string name, string data) => s_builtIn.GetOrAdd(name, static (_, d) => StreamGeometry.Parse(d), data);

    /// <summary>Parses arbitrary 24x24 SVG path data (cached by content, bounded to prevent unbounded growth).</summary>
    public static Geometry Parse(string data)
    {
        if (s_parsed.TryGetValue(data, out var cached))
        {
            return cached;
        }
        var geometry = StreamGeometry.Parse(data);
        if (Volatile.Read(ref s_parsedCount) < MaxParsedCache)
        {
            if (s_parsed.TryAdd(data, geometry))
            {
                Interlocked.Increment(ref s_parsedCount);
                return geometry;
            }
            if (s_parsed.TryGetValue(data, out var existing))
            {
                return existing;
            }
        }
        return geometry;
    }
}
