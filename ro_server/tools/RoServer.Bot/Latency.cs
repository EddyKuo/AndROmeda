// Latency samples per kind (login, enter, move, chat, time, attack) and the
// counters the report prints. Thread-safe; percentiles are nearest-rank.
using System.Collections.Concurrent;

namespace RoServer.Bot;

public sealed record LatencySummary(string Kind, int Count, double P50Ms, double P95Ms, double P99Ms, double MaxMs, double MeanMs);

public sealed class Latency
{
    private readonly ConcurrentDictionary<string, List<double>> _samples = new();
    private readonly ConcurrentDictionary<string, long> _counters = new();

    /// <summary>When false, round trips are not recorded (ramp-up); counters always are.</summary>
    public volatile bool Recording = true;

    public void Add(string kind, double ms, bool always = false)
    {
        if (!Recording && !always) return;
        var list = _samples.GetOrAdd(kind, _ => []);
        lock (list) list.Add(ms);
    }

    public void Count(string counter, long by = 1) => _counters.AddOrUpdate(counter, by, (_, v) => v + by);

    public long Counter(string counter) => _counters.GetValueOrDefault(counter);

    public IReadOnlyDictionary<string, long> Counters => _counters.ToDictionary(kv => kv.Key, kv => kv.Value);

    public List<LatencySummary> Summaries()
    {
        var result = new List<LatencySummary>();
        foreach (var (kind, list) in _samples.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            double[] sorted;
            lock (list) sorted = [.. list];
            Array.Sort(sorted);
            result.Add(new LatencySummary(kind, sorted.Length, Percentile(sorted, 0.50), Percentile(sorted, 0.95), Percentile(sorted, 0.99),
                sorted.Length == 0 ? 0 : Math.Round(sorted[^1], 2), sorted.Length == 0 ? 0 : Math.Round(sorted.Average(), 2)));
        }
        return result;
    }

    public static double Percentile(double[] sorted, double p)
    {
        if (sorted.Length == 0) return 0;
        var rank = (int)Math.Ceiling(p * sorted.Length) - 1;
        return Math.Round(sorted[Math.Clamp(rank, 0, sorted.Length - 1)], 2);
    }
}
