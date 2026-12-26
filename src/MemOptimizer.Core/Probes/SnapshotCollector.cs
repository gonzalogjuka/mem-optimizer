using System.Runtime.InteropServices;
using MemOptimizer.Core.Native;

namespace MemOptimizer.Core.Probes;

public static class SnapshotCollector
{
    public static SystemSnapshot Collect()
    {
        var processes = ProcessProbe.Collect();
        return new SystemSnapshot(
            Timestamp: DateTimeOffset.Now,
            OsVersion: $"{RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})",
            IsElevated: Elevation.IsElevated,
            Hardware: HardwareProbe.Collect(),
            Memory: MemoryProbe.Collect(),
            Pagefile: PagefileProbe.Collect(),
            Compression: CompressionProbe.Collect(),
            Processes: processes,
            Startup: StartupProbe.Collect(processes),
            SysMain: SysMainProbe.Collect(),
            LastMemoryTest: MemoryTestProbe.Collect(),
            Gaming: GamingProbe.Collect());
    }
}
