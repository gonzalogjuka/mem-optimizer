using System.Diagnostics;

namespace MemOptimizer.Core.Probes;

public sealed record ProcessSampleSet(DateTimeOffset Time, IReadOnlyList<ProcessInfo> Processes);

public static class ProcessProbe
{
    /// <summary>Name of the kernel process that holds the compressed store.</summary>
    public const string MemoryCompressionProcess = "Memory Compression";

    /// <summary>All readable processes, sorted by private bytes descending.</summary>
    public static List<ProcessInfo> Collect()
    {
        var list = new List<ProcessInfo>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                if (p.Id == 0)
                    continue;
                try
                {
                    list.Add(new ProcessInfo(p.Id, p.ProcessName, (ulong)p.PrivateMemorySize64, (ulong)p.WorkingSet64));
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    // Exited during enumeration or not readable.
                }
            }
        }
        list.Sort((a, b) => b.PrivateBytes.CompareTo(a.PrivateBytes));
        return list;
    }

    /// <summary>Samples every process at a fixed interval; the input for <see cref="Analysis.LeakDetector"/>.</summary>
    public static async Task<List<ProcessSampleSet>> SampleAsync(
        TimeSpan duration, TimeSpan interval, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (interval <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(interval));

        var samples = new List<ProcessSampleSet>();
        var start = DateTimeOffset.Now;
        while (true)
        {
            samples.Add(new ProcessSampleSet(DateTimeOffset.Now, Collect()));
            var elapsed = DateTimeOffset.Now - start;
            progress?.Report(Math.Min(1, elapsed / duration));
            if (elapsed >= duration)
                break;
            await Task.Delay(interval, ct).ConfigureAwait(false);
        }
        return samples;
    }
}

public static class CompressionProbe
{
    /// <summary>The "Memory Compression" process exists only while the store manager compresses pages.</summary>
    public static CompressionState Collect()
    {
        var procs = Process.GetProcessesByName(ProcessProbe.MemoryCompressionProcess);
        foreach (var p in procs)
            p.Dispose();
        return procs.Length > 0 ? CompressionState.Enabled : CompressionState.Disabled;
    }
}
