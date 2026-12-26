namespace MemOptimizer.Core;

/// <summary>One physical DIMM/SODIMM as reported by Win32_PhysicalMemory.</summary>
public sealed record MemoryModule(
    string BankLabel,
    string DeviceLocator,
    ulong CapacityBytes,
    uint RatedSpeedMts,
    uint ConfiguredSpeedMts,
    uint SmbiosMemoryType,
    string Manufacturer,
    string PartNumber);

public sealed record HardwareInfo(
    IReadOnlyList<MemoryModule> Modules,
    int TotalSlots,          // physical slots on the board; 0 = unknown
    ulong MaxCapacityBytes,  // maximum supported RAM; 0 = unknown
    ulong VisibleBytes,      // RAM visible to Windows (installed minus hardware-reserved)
    bool IsLaptop)
{
    public ulong InstalledBytes => Modules.Aggregate(0UL, (sum, m) => sum + m.CapacityBytes);
}

public sealed record MemoryStatus(
    ulong TotalBytes,
    ulong AvailableBytes,
    ulong CommittedBytes,
    ulong CommitLimitBytes,
    ulong CommitPeakBytes,
    ulong StandbyBytes,
    ulong FreeAndZeroBytes,
    ulong ModifiedBytes,
    ulong PagedPoolBytes,
    ulong NonPagedPoolBytes)
{
    public ulong UsedBytes => TotalBytes - AvailableBytes;
}

/// <summary>One configured entry of the PagingFiles registry value.</summary>
/// <param name="InitialMb">0 together with <paramref name="MaximumMb"/> 0 means size managed by Windows.</param>
public sealed record PagefileSetting(string Path, uint InitialMb, uint MaximumMb)
{
    public bool SystemManagedSize => InitialMb == 0 && MaximumMb == 0;
}

public sealed record PagefileUsage(string Path, ulong AllocatedBytes, ulong CurrentUsageBytes, ulong PeakUsageBytes);

public sealed record PagefileInfo(
    bool AutomaticManaged, // "Automatically manage paging file size for all drives"
    IReadOnlyList<PagefileSetting> Settings,
    IReadOnlyList<PagefileUsage> Files);

public enum CompressionState { Unknown, Enabled, Disabled }

public sealed record ProcessInfo(int Pid, string Name, ulong PrivateBytes, ulong WorkingSetBytes);

public enum StartupScope { User, Machine }

/// <summary>Where the entry lives: HKxx\...\Run, HKLM\WOW6432Node\...\Run, or a Startup folder.</summary>
public enum StartupSource { Run, Run32, Folder }

public sealed record StartupEntry(
    string Name,
    string Command,
    StartupScope Scope,
    StartupSource Source,
    bool Enabled,
    string ExecutableName,      // process name without .exe, used to match running processes
    ulong RunningPrivateBytes); // memory of matching processes right now; 0 if not running

public enum ServiceState { Unknown, Missing, Running, Stopped, Disabled }

/// <summary>Latest Windows Memory Diagnostic result from the System event log.</summary>
public sealed record MemoryTestResult(DateTimeOffset When, bool ErrorsFound);

/// <param name="MaxHz">Highest refresh rate available at the current resolution.</param>
public sealed record DisplayInfo(string Name, int Width, int Height, int CurrentHz, int MaxHz);

/// <param name="CpuMaxPercent">Processor limit of the active power plan when plugged in; null if unknown.</param>
public sealed record GamingInfo(
    IReadOnlyList<DisplayInfo> Displays,
    bool PowerSaver,
    int? CpuMaxPercent,
    bool GameMode,
    bool BackgroundRecording);

public sealed record SystemSnapshot(
    DateTimeOffset Timestamp,
    string OsVersion,
    bool IsElevated,
    HardwareInfo Hardware,
    MemoryStatus Memory,
    PagefileInfo Pagefile,
    CompressionState Compression,
    IReadOnlyList<ProcessInfo> Processes, // sorted by private bytes, descending
    IReadOnlyList<StartupEntry> Startup,
    ServiceState SysMain,
    MemoryTestResult? LastMemoryTest,
    GamingInfo Gaming);

public enum Severity { Ok, Info, Warning, Critical }

/// <summary>Automatic, reversible fix a finding can offer.</summary>
public enum FixAction { None, PagefileSystemManaged, EnableCompression, EnableSysMain }

public sealed record Finding(
    string Id,
    Severity Severity,
    string Title,
    string Detail,
    string Recommendation,
    FixAction Fix = FixAction.None);

public sealed record LeakSuspect(
    int Pid,
    string Name,
    ulong StartPrivateBytes,
    ulong EndPrivateBytes,
    TimeSpan Duration)
{
    public double GrowthMbPerMinute =>
        Duration.TotalMinutes <= 0 ? 0 : (EndPrivateBytes - (double)StartPrivateBytes) / (1024 * 1024) / Duration.TotalMinutes;
}

public sealed record ActionResult(bool Success, string Message, bool RebootRequired = false);
