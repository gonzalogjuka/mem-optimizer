using MemOptimizer.Core;

namespace MemOptimizer.Tests;

/// <summary>A healthy 16 GB dual-channel desktop; tests override only what they exercise.</summary>
internal static class Fixtures
{
    public const ulong GB = ByteSize.GiB;

    public static MemoryModule Module(
        string locator = "ChannelA-DIMM1", ulong capacity = 8 * GB, uint rated = 3200, uint configured = 3200,
        string part = "M378A1K43EB2-CWE", string bank = "BANK 0") =>
        new(bank, locator, capacity, rated, configured, 26, "Samsung", part);

    public static HardwareInfo Hardware(IReadOnlyList<MemoryModule>? modules = null, int slots = 4, ulong max = 64 * GB,
        ulong? visible = null, bool laptop = false)
    {
        modules ??= [Module("ChannelA-DIMM1"), Module("ChannelB-DIMM1")];
        ulong installed = modules.Aggregate(0UL, (s, m) => s + m.CapacityBytes);
        return new HardwareInfo(modules, slots, max, visible ?? installed, laptop);
    }

    public static MemoryStatus Memory(ulong total = 16 * GB, ulong available = 8 * GB, ulong committed = 10 * GB,
        ulong limit = 32 * GB, ulong? peak = null, ulong nonPaged = GB / 2) =>
        new(total, available, committed, limit, peak ?? committed, 4 * GB, 2 * GB, GB / 4, GB / 2, nonPaged);

    public static PagefileInfo SystemManagedPagefile() =>
        new(true, [new PagefileSetting(@"?:\pagefile.sys", 0, 0)], []);

    public static SystemSnapshot Snapshot(HardwareInfo? hw = null, MemoryStatus? memory = null, PagefileInfo? pagefile = null,
        CompressionState compression = CompressionState.Enabled, IReadOnlyList<ProcessInfo>? processes = null,
        IReadOnlyList<StartupEntry>? startup = null, ServiceState sysMain = ServiceState.Running, MemoryTestResult? memoryTest = null, GamingInfo? gaming = null) =>
        new(DateTimeOffset.UnixEpoch, "test", false, hw ?? Hardware(), memory ?? Memory(),
            pagefile ?? SystemManagedPagefile(), compression, processes ?? [], startup ?? [], sysMain, memoryTest, gaming ?? Gaming());

    public static GamingInfo Gaming(int currentHz = 144, int maxHz = 144) =>
        new([new DisplayInfo("Monitor 1", 1920, 1080, currentHz, maxHz)], PowerSaver: false, CpuMaxPercent: 100, GameMode: true, BackgroundRecording: false);

    public static StartupEntry Startup(string name, bool enabled = true, ulong memory = 0) =>
        new(name, $"\"C:\\Apps\\{name}.exe\"", StartupScope.User, StartupSource.Run, enabled, name, memory);

    public static Finding ById(this IReadOnlyList<Finding> findings, string id) =>
        Assert.Single(findings, f => f.Id == id);
}
