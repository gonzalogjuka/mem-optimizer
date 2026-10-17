using MemOptimizer.Core;
using MemOptimizer.Core.Analysis;
using static MemOptimizer.Tests.Fixtures;

namespace MemOptimizer.Tests;

public class AnalyzerTests
{
    private static IReadOnlyList<Finding> Analyze(SystemSnapshot s) => Analyzer.Analyze(s);

    // --- RAM speed ---------------------------------------------------------------------------

    [Fact]
    public void XmpKitRunningAtJedecSpeedOnDesktopIsWarning()
    {
        var hw = Hardware([
            Module("ChannelA-DIMM2", rated: 2666, configured: 2666, part: "BLS8G4D32AESEK.M8FE1"),
            Module("ChannelB-DIMM2", rated: 2666, configured: 2666, part: "BLS8G4D32AESEK.M8FE1")]);

        var f = Analyze(Snapshot(hw)).ById("ram.speed");

        Assert.Equal(Severity.Warning, f.Severity);
        Assert.Contains("3200", f.Detail);
    }

    [Fact]
    public void SlowRamOnLaptopIsOnlyInfo()
    {
        var hw = Hardware([Module(rated: 3200, configured: 2666), Module("ChannelB-DIMM1", rated: 3200, configured: 2666)], laptop: true);

        Assert.Equal(Severity.Info, Analyze(Snapshot(hw)).ById("ram.speed").Severity);
    }

    [Fact]
    public void JedecModuleAtRatedSpeedIsOk()
    {
        Assert.Equal(Severity.Ok, Analyze(Snapshot()).ById("ram.speed").Severity);
    }

    [Fact]
    public void FirmwareReportingClockInMhzIsNotMistakenForSlowRam()
    {
        var hw = Hardware([Module(rated: 3200, configured: 1600), Module("ChannelB-DIMM1", rated: 3200, configured: 1600)]);

        Assert.Equal(Severity.Ok, Analyze(Snapshot(hw)).ById("ram.speed").Severity);
    }

    [Fact]
    public void NoSmbiosModulesReportsUnknownInsteadOfChannelOrSpeedFindings()
    {
        var findings = Analyze(Snapshot(Hardware([], visible: 16 * GB)));

        Assert.Equal(Severity.Info, findings.ById("ram.unknown").Severity);
        Assert.DoesNotContain(findings, f => f.Id is "ram.speed" or "ram.channels");
    }

    // --- Channels ----------------------------------------------------------------------------

    [Fact]
    public void SingleModuleIsSingleChannelWarning()
    {
        var hw = Hardware([Module("ChannelA-DIMM1", capacity: 16 * GB)]);

        Assert.Equal(Severity.Warning, Analyze(Snapshot(hw)).ById("ram.channels").Severity);
    }

    [Fact]
    public void TwoModulesOnTheSameChannelIsWarning()
    {
        var hw = Hardware([Module("ChannelA-DIMM1"), Module("ChannelA-DIMM2")]);

        var f = Analyze(Snapshot(hw)).ById("ram.channels");

        Assert.Equal(Severity.Warning, f.Severity);
        Assert.Contains("(A)", f.Detail);
    }

    [Fact]
    public void ModulesOnDifferentChannelsIsOk()
    {
        Assert.Equal(Severity.Ok, Analyze(Snapshot()).ById("ram.channels").Severity);
    }

    [Fact]
    public void UnlabeledSlotsWithSeveralModulesIsInfoNotWarning()
    {
        var hw = Hardware([Module("DIMM1", bank: "BANK 0"), Module("DIMM2", bank: "BANK 1")]);

        Assert.Equal(Severity.Info, Analyze(Snapshot(hw)).ById("ram.channels").Severity);
    }

    [Fact]
    public void SingleModuleOnSingleSlotBoardIsNotReported()
    {
        var hw = Hardware([Module("ChannelA-DIMM0", capacity: 16 * GB)], slots: 1);

        Assert.DoesNotContain(Analyze(Snapshot(hw)), f => f.Id == "ram.channels");
    }

    [Fact]
    public void MixedModulesAreReported()
    {
        var hw = Hardware([Module(capacity: 8 * GB), Module("ChannelB-DIMM1", capacity: 16 * GB, part: "OTHER")]);

        Assert.Equal(Severity.Info, Analyze(Snapshot(hw)).ById("ram.mixed").Severity);
    }

    [Fact]
    public void IdenticalModulesAreNotReportedAsMixed()
    {
        Assert.DoesNotContain(Analyze(Snapshot()), f => f.Id == "ram.mixed");
    }

    // --- Hardware reserved -------------------------------------------------------------------

    [Fact]
    public void LargeHardwareReservationIsReported()
    {
        var f = Analyze(Snapshot(Hardware(visible: 14 * GB))).ById("ram.reserved");

        Assert.Equal(Severity.Info, f.Severity);
    }

    [Fact]
    public void TypicalIntegratedGpuReservationIsIgnored()
    {
        Assert.DoesNotContain(Analyze(Snapshot(Hardware(visible: 16 * GB - 512 * ByteSize.MiB))), f => f.Id == "ram.reserved");
    }

    // --- Available memory boundaries ---------------------------------------------------------

    [Theory]
    [InlineData(99, Severity.Critical)]
    [InlineData(100, Severity.Warning)]
    [InlineData(199, Severity.Warning)]
    [InlineData(200, Severity.Ok)]
    public void AvailableMemoryThresholds(int permille, Severity expected)
    {
        ulong total = 1000 * ByteSize.MiB;
        var memory = Memory(total: total, available: (ulong)permille * ByteSize.MiB);

        Assert.Equal(expected, Analyze(Snapshot(memory: memory)).ById("mem.available").Severity);
    }

    // --- Commit ------------------------------------------------------------------------------

    [Theory]
    [InlineData(79, Severity.Ok)]
    [InlineData(80, Severity.Warning)]
    [InlineData(90, Severity.Critical)]
    public void CommitThresholds(int percent, Severity expected)
    {
        var memory = Memory(committed: (ulong)percent * GB, limit: 100 * GB, peak: 0);

        Assert.Equal(expected, Analyze(Snapshot(memory: memory)).ById("mem.commit").Severity);
    }

    [Fact]
    public void HighCommitWithManualPagefileOffersSystemManagedFix()
    {
        var memory = Memory(committed: 85 * GB, limit: 100 * GB, peak: 0);
        var pagefile = new PagefileInfo(false, [new PagefileSetting(@"c:\pagefile.sys", 2048, 4096)], []);

        Assert.Equal(FixAction.PagefileSystemManaged, Analyze(Snapshot(memory: memory, pagefile: pagefile)).ById("mem.commit").Fix);
    }

    [Fact]
    public void HighCommitWithSystemManagedPagefileOffersNoFix()
    {
        var memory = Memory(committed: 85 * GB, limit: 100 * GB);

        Assert.Equal(FixAction.None, Analyze(Snapshot(memory: memory)).ById("mem.commit").Fix);
    }

    // --- Pagefile ----------------------------------------------------------------------------

    [Fact]
    public void DisabledPagefileIsWarningWithFix()
    {
        var f = Analyze(Snapshot(pagefile: new PagefileInfo(false, [], []))).ById("pagefile");

        Assert.Equal(Severity.Warning, f.Severity);
        Assert.Equal(FixAction.PagefileSystemManaged, f.Fix);
    }

    [Fact]
    public void ManualPagefileWhosePeakNearedTheLimitIsWarning()
    {
        var memory = Memory(committed: 10 * GB, limit: 20 * GB, peak: 17 * GB);
        var pagefile = new PagefileInfo(false, [new PagefileSetting(@"c:\pagefile.sys", 4096, 4096)], []);

        var f = Analyze(Snapshot(memory: memory, pagefile: pagefile)).ById("pagefile");

        Assert.Equal(Severity.Warning, f.Severity);
        Assert.Equal(FixAction.PagefileSystemManaged, f.Fix);
    }

    [Fact]
    public void ManualPagefileWithHeadroomIsOk()
    {
        var pagefile = new PagefileInfo(false, [new PagefileSetting(@"c:\pagefile.sys", 24576, 49152)], []);

        var f = Analyze(Snapshot(pagefile: pagefile)).ById("pagefile");

        Assert.Equal(Severity.Ok, f.Severity);
        Assert.Equal(FixAction.None, f.Fix);
    }

    // --- Compression, pool -------------------------------------------------------------------

    [Fact]
    public void DisabledCompressionOffersEnableFix()
    {
        var f = Analyze(Snapshot(compression: CompressionState.Disabled)).ById("compression");

        Assert.Equal(Severity.Info, f.Severity);
        Assert.Equal(FixAction.EnableCompression, f.Fix);
    }

    [Fact]
    public void UnknownCompressionStateIsNotReported()
    {
        Assert.DoesNotContain(Analyze(Snapshot(compression: CompressionState.Unknown)), f => f.Id == "compression");
    }

    [Fact]
    public void NonPagedPoolAboveTenPercentOfRamIsWarning()
    {
        var memory = Memory(total: 16 * GB, nonPaged: 2 * GB);

        Assert.Equal(Severity.Warning, Analyze(Snapshot(memory: memory)).ById("pool.nonpaged").Severity);
    }

    [Fact]
    public void NormalNonPagedPoolIsNotReported()
    {
        Assert.DoesNotContain(Analyze(Snapshot(memory: Memory(nonPaged: 600 * ByteSize.MiB))), f => f.Id == "pool.nonpaged");
    }

    // --- Upgrade -----------------------------------------------------------------------------

    [Fact]
    public void OvercommittedSystemWithFreeSlotsSuggestsUpgrade()
    {
        var memory = Memory(total: 16 * GB, committed: 20 * GB, limit: 40 * GB);

        var f = Analyze(Snapshot(memory: memory)).ById("ram.upgrade");

        Assert.Contains("2 de 4", f.Detail);
    }

    [Fact]
    public void FullBoardAtMaximumCapacityDoesNotSuggestUpgrade()
    {
        var hw = Hardware(slots: 2, max: 16 * GB);
        var memory = Memory(total: 16 * GB, committed: 20 * GB, limit: 40 * GB);

        Assert.DoesNotContain(Analyze(Snapshot(hw, memory)), f => f.Id == "ram.upgrade");
    }

    [Fact]
    public void HealthySystemDoesNotSuggestUpgrade()
    {
        Assert.DoesNotContain(Analyze(Snapshot()), f => f.Id == "ram.upgrade");
    }

    // --- Processes ---------------------------------------------------------------------------

    [Fact]
    public void TopProcessesAreGroupedByNameAndExcludeCompressionStore()
    {
        var processes = new List<ProcessInfo>
        {
            new(4000, "Memory Compression", 5 * GB, 5 * GB),
            new(10, "chrome", GB, GB),
            new(11, "chrome", GB, GB),
            new(20, "game", 1536 * ByteSize.MiB, GB),
        };

        var f = Analyze(Snapshot(processes: processes)).ById("proc.top");

        Assert.Equal(Severity.Info, f.Severity);
        Assert.StartsWith("chrome (×2): 2", f.Detail);
        Assert.DoesNotContain("Memory Compression", f.Detail);
    }

    [Fact]
    public void ProcessUsingMoreThanHalfOfRamIsWarning()
    {
        var processes = new List<ProcessInfo> { new(10, "leaky", 9 * GB, 8 * GB) };

        Assert.Equal(Severity.Warning, Analyze(Snapshot(processes: processes)).ById("proc.top").Severity);
    }

    // --- Leaks and ordering ------------------------------------------------------------------

    [Fact]
    public void LeakSuspectsBecomeWarningsAndFindingsAreOrderedBySeverity()
    {
        var memory = Memory(total: 1000 * ByteSize.MiB, available: 50 * ByteSize.MiB);
        var leaks = new[] { new LeakSuspect(42, "app", 100 * ByteSize.MiB, 400 * ByteSize.MiB, TimeSpan.FromMinutes(1)) };

        var findings = Analyzer.Analyze(Snapshot(memory: memory), leaks);

        Assert.Equal(Severity.Warning, findings.ById("proc.leak.42").Severity);
        Assert.Equal(Severity.Critical, findings[0].Severity);
        Assert.Equal(findings.OrderByDescending(f => f.Severity).Select(f => f.Id), findings.Select(f => f.Id));
    }
}
