// How long each map actor's loop takes (PRD §8 容量 / 可觀測性, §3.2 #14:
// map loop p95 ≤ 50 ms at 200 players). One sample is one MapActor.Pump that
// ran at least one job or timer: the time from its first job to its last,
// i.e. how long other work on this map had to wait. Samples go to the
// System.Diagnostics.Metrics histogram "ro_server.map.loop" (dotnet-counters,
// OpenTelemetry) and to a window kept here for the server MCP tool map_loop.
// The window grows with the samples (a quiet map or a short-lived instance map keeps a small one) and Take sorts
// in a pooled buffer: a full window is 512 KB, on the large object heap, and every map actor has one (the b12
// gcdump held 240 of them, and each instance map made a new one).
using System.Buffers;
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace RoServer.Core.World;

public sealed record MapLoopSnapshot(
    string Map, long Pumps, long Jobs, double P50Ms, double P95Ms, double P99Ms, double MaxMs, double MeanMs, double WindowSeconds);

public sealed class MapLoopStats
{
    public const string MeterName = "RoServer.Map";
    /// <summary>The newest samples kept for percentiles; older ones only count in Pumps.</summary>
    public const int Window = 1 << 16;

    private static readonly Meter Meter = new(MeterName);
    private static readonly Histogram<double> LoopMs =
        Meter.CreateHistogram<double>("ro_server.map.loop", "ms", "Time one map actor pump took (jobs and due timers).");

    private readonly Lock _lock = new();
    /// <summary>The first window size; it doubles up to Window while the ring has not wrapped.</summary>
    private const int FirstWindow = 256;
    private double[] _samples = [];
    private readonly string _map;
    private long _pumps, _jobs;
    private double _max, _sum;
    private long _since = Stopwatch.GetTimestamp();

    public MapLoopStats(string map) => _map = map;

    public void Record(double ms, int ran)
    {
        LoopMs.Record(ms, new KeyValuePair<string, object?>("map", _map));
        lock (_lock)
        {
            if (_pumps < Window && _pumps >= _samples.Length) Array.Resize(ref _samples, Math.Min(Math.Max(_samples.Length * 2, FirstWindow), Window));
            _samples[_pumps % Window] = ms;
            _pumps++;
            _jobs += ran;
            _sum += ms;
            if (ms > _max) _max = ms;
        }
    }

    /// <summary>Percentiles over the samples since the last reset (the newest Window of them).</summary>
    public MapLoopSnapshot Take(bool reset)
    {
        double[] buffer;
        int n;
        long pumps, jobs;
        double max, sum, seconds;
        lock (_lock)
        {
            pumps = _pumps;
            jobs = _jobs;
            max = _max;
            sum = _sum;
            seconds = Stopwatch.GetElapsedTime(_since).TotalSeconds;
            n = (int)Math.Min(pumps, Window);
            buffer = ArrayPool<double>.Shared.Rent(Math.Max(n, 1));
            _samples.AsSpan(0, n).CopyTo(buffer);
            if (reset)
            {
                _pumps = _jobs = 0;
                _max = _sum = 0;
                _since = Stopwatch.GetTimestamp();
            }
        }
        try
        {
            var sorted = buffer.AsSpan(0, n);
            sorted.Sort();
            return new MapLoopSnapshot(_map, pumps, jobs, Percentile(sorted, 0.50), Percentile(sorted, 0.95), Percentile(sorted, 0.99),
                Math.Round(max, 3), pumps == 0 ? 0 : Math.Round(sum / pumps, 3), Math.Round(seconds, 1));
        }
        finally { ArrayPool<double>.Shared.Return(buffer); }
    }

    /// <summary>Samples kept now (tests: the window grows with the samples).</summary>
    public int WindowLength { get { lock (_lock) return _samples.Length; } }

    /// <summary>Nearest-rank percentile of sorted samples; 0 when there are none.</summary>
    public static double Percentile(ReadOnlySpan<double> sorted, double p)
    {
        if (sorted.Length == 0) return 0;
        var rank = (int)Math.Ceiling(p * sorted.Length) - 1;
        return Math.Round(sorted[Math.Clamp(rank, 0, sorted.Length - 1)], 3);
    }

    /// <summary>Every loaded map that pumped since the last reset.</summary>
    public static List<MapLoopSnapshot> Report(IEnumerable<MapInstance> maps, bool reset) =>
        maps.Select(m => m.Actor.LoopStats.Take(reset)).Where(s => s.Pumps > 0).OrderBy(s => s.Map, StringComparer.Ordinal).ToList();
}
