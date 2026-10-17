using System.ComponentModel;
using System.Runtime.InteropServices;
using static MemOptimizer.Core.Native.NativeMethods;

namespace MemOptimizer.Core.Probes;

public static class MemoryProbe
{
    public static MemoryStatus Collect()
    {
        var ms = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref ms))
            throw new Win32Exception(Marshal.GetLastWin32Error());

        if (!GetPerformanceInfo(out var pi, (uint)Marshal.SizeOf<PERFORMANCE_INFORMATION>()))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        ulong page = pi.PageSize;

        // Page-list sizes are only exposed through performance data; the WMI class names are not localized.
        var perf = Wmi.Query(
            "SELECT StandbyCacheCoreBytes, StandbyCacheNormalPriorityBytes, StandbyCacheReserveBytes, " +
            "FreeAndZeroPageListBytes, ModifiedPageListBytes FROM Win32_PerfFormattedData_PerfOS_Memory").FirstOrDefault();

        ulong standby = perf is null ? 0
            : perf.U64("StandbyCacheCoreBytes") + perf.U64("StandbyCacheNormalPriorityBytes") + perf.U64("StandbyCacheReserveBytes");

        return new MemoryStatus(
            TotalBytes: ms.ullTotalPhys,
            AvailableBytes: ms.ullAvailPhys,
            CommittedBytes: pi.CommitTotal * page,
            CommitLimitBytes: pi.CommitLimit * page,
            CommitPeakBytes: pi.CommitPeak * page,
            StandbyBytes: standby,
            FreeAndZeroBytes: perf?.U64("FreeAndZeroPageListBytes") ?? 0,
            ModifiedBytes: perf?.U64("ModifiedPageListBytes") ?? 0,
            PagedPoolBytes: pi.KernelPaged * page,
            NonPagedPoolBytes: pi.KernelNonpaged * page);
    }
}
