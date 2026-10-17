using MemOptimizer.Core.Probes;

namespace MemOptimizer.Core.Analysis;

/// <summary>Flags processes whose private bytes grow steadily across samples.</summary>
public static class LeakDetector
{
    public const ulong DefaultMinGrowthBytes = 32 * ByteSize.MiB;
    public const double DefaultMinGrowthFraction = 0.05;
    public const double DefaultMinNonDecreasingRatio = 0.8;

    public static IReadOnlyList<LeakSuspect> Detect(
        IReadOnlyList<ProcessSampleSet> samples,
        ulong minGrowthBytes = DefaultMinGrowthBytes,
        double minGrowthFraction = DefaultMinGrowthFraction,
        double minNonDecreasingRatio = DefaultMinNonDecreasingRatio)
    {
        if (samples.Count < 3)
            return [];

        // Key on (pid, name) so a recycled PID is not mistaken for the same process.
        var series = samples[0].Processes.ToDictionary(p => (p.Pid, p.Name), p => new List<ulong> { p.PrivateBytes });
        foreach (var sample in samples.Skip(1))
        {
            var current = sample.Processes.ToDictionary(p => (p.Pid, p.Name), p => p.PrivateBytes);
            foreach (var key in series.Keys.ToList())
            {
                if (current.TryGetValue(key, out var bytes))
                    series[key].Add(bytes);
                else
                    series.Remove(key); // exited or restarted: no continuous series
            }
        }

        var duration = samples[^1].Time - samples[0].Time;
        var suspects = new List<LeakSuspect>();
        foreach (var ((pid, name), values) in series)
        {
            ulong first = values[0], last = values[^1];
            if (last <= first)
                continue;
            ulong growth = last - first;
            if (growth < minGrowthBytes || growth < first * minGrowthFraction)
                continue;

            int nonDecreasing = 0;
            for (int i = 1; i < values.Count; i++)
            {
                if (values[i] >= values[i - 1])
                    nonDecreasing++;
            }
            if (nonDecreasing < minNonDecreasingRatio * (values.Count - 1))
                continue;

            suspects.Add(new LeakSuspect(pid, name, first, last, duration));
        }
        return suspects.OrderByDescending(s => s.EndPrivateBytes - s.StartPrivateBytes).ToList();
    }
}
