using MemOptimizer.Core;
using MemOptimizer.Core.Analysis;
using MemOptimizer.Core.Probes;

namespace MemOptimizer.Tests;

public class LeakDetectorTests
{
    private const ulong MB = ByteSize.MiB;

    /// <summary>One sample per 10 s; each row is (pid, name, private MB) per sample.</summary>
    private static List<ProcessSampleSet> Samples(params (int Pid, string Name, ulong[] Mb)[] series)
    {
        int count = series.Max(s => s.Mb.Length);
        var samples = new List<ProcessSampleSet>();
        for (int i = 0; i < count; i++)
        {
            var processes = series
                .Where(s => i < s.Mb.Length && s.Mb[i] != 0)
                .Select(s => new ProcessInfo(s.Pid, s.Name, s.Mb[i] * MB, s.Mb[i] * MB))
                .ToList();
            samples.Add(new ProcessSampleSet(DateTimeOffset.UnixEpoch.AddSeconds(10 * i), processes));
        }
        return samples;
    }

    [Fact]
    public void SteadyGrowthIsFlaggedWithRate()
    {
        var samples = Samples((1, "leaky", [100, 120, 140, 160, 180, 200, 220]), (2, "stable", [500, 500, 501, 500, 500, 500, 500]));

        var suspect = Assert.Single(LeakDetector.Detect(samples));

        Assert.Equal("leaky", suspect.Name);
        Assert.Equal(120 * MB, suspect.EndPrivateBytes - suspect.StartPrivateBytes);
        Assert.Equal(120, suspect.GrowthMbPerMinute, precision: 6); // 120 MB over 60 s
    }

    [Fact]
    public void SawtoothAllocationIsNotALeak()
    {
        // Ends higher than it started but frees memory repeatedly (GC-style).
        var samples = Samples((1, "gc", [100, 300, 120, 320, 140, 340, 160]));

        Assert.Empty(LeakDetector.Detect(samples));
    }

    [Fact]
    public void GrowthBelowAbsoluteThresholdIsIgnored()
    {
        var samples = Samples((1, "small", [10, 15, 20, 25, 30, 35, 40]));

        Assert.Empty(LeakDetector.Detect(samples));
    }

    [Fact]
    public void GrowthBelowRelativeThresholdIsIgnoredForLargeProcesses()
    {
        // +40 MB on 4 GB is 1%: normal fluctuation for a big process.
        var samples = Samples((1, "big", [4000, 4010, 4020, 4030, 4040]));

        Assert.Empty(LeakDetector.Detect(samples));
    }

    [Fact]
    public void RecycledPidWithDifferentNameIsNotOneSeries()
    {
        var samples = Samples((7, "old", [100, 150, 0, 0]), (7, "new", [0, 0, 300, 400]));

        Assert.Empty(LeakDetector.Detect(samples));
    }

    [Fact]
    public void ProcessMissingFromAnySampleIsExcluded()
    {
        var samples = Samples((1, "restarted", [100, 200, 0, 400, 500]));

        Assert.Empty(LeakDetector.Detect(samples));
    }

    [Fact]
    public void FewerThanThreeSamplesYieldsNothing()
    {
        var samples = Samples((1, "leaky", [100, 900]));

        Assert.Empty(LeakDetector.Detect(samples));
    }

    [Fact]
    public void SuspectsAreOrderedByGrowth()
    {
        var samples = Samples((1, "slow", [100, 140, 180, 220]), (2, "fast", [100, 300, 500, 700]));

        Assert.Equal(["fast", "slow"], LeakDetector.Detect(samples).Select(s => s.Name));
    }
}
